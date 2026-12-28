using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CU_RandomRooms;
using CasualtiesTogetherUtils;
using CUCoreLib.Networking;
using HarmonyLib;
using LiteNetLib.Utils;
using Newtonsoft.Json.Linq;
using Together;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;
using System.Text;

namespace CU_ServerPilot
{
    // 0.27.2: gunshots use Together's native voice pipeline (0.27.1: native chat commands; 0.27.0: Proxy War).
    // Flow: lobby in observation lounge -> chat LP1/LP2 pick loadout -> host START ->
    // class loadout + team spawn -> dynamic down/dead/GG checks -> victory, stats, 5s return.
    public static class ProxyWar
    {
        public enum PhaseKind { Inactive = 0, Lobby = 1, Playing = 2, Ending = 3 }
        public enum ProxyMode { Normal = 0, QuickTdm = 1, Push = 2, Control = 3 }
        private const int Blue = 1, Red = 2;
        private const string StateChannel = "cusp.proxy.state";
        private const string CommandChannel = "cusp.proxy.command";
        private static Harmony _harmony;
        private static bool _installed;
        private static float _nextInstallTry;
        private static bool _active;
        private static PhaseKind Phase = PhaseKind.Inactive;
        private static ArenaPlan _plan;
        private static WorldGeneration _world;
        private static readonly Dictionary<int, Fighter> _fighters = new Dictionary<int, Fighter>();
        private static readonly HashSet<int> _guided = new HashSet<int>();
        private static float _nextStatePush;
        private static float _matchEndAt;
        private static int _winner;
        private static string _lastReport = "";
        private static string _lastMvpName = "";
        private static JObject _clientState;
        private static int _prevMvpId = -1;
        private static int _lobbySeq;
        private static int _spectatorSeq;
        private static float _nextTutorialGuard;
        private static int _tutorialLogs;
        private static int _stateLogs;
        private static bool _singleTeamDebug;
        private static readonly Dictionary<string, float> _nativeChatSeen = new Dictionary<string, float>();
        // 0.27.10: host selects the mode manually. _reinforcement is kept as the Quick TDM flag only.
        private static bool _reinforcement;
        private static ProxyMode _mode = ProxyMode.Normal, _selectedMode = ProxyMode.Normal;
        private const float PushReviveInterval = 60f;
        private const float ControlTickSeconds = 5f, ControlReviveRetry = 1.5f, ControlContestSeconds = 8f, ControlSuppressLinger = 5f;
        private const int ControlTicketGoal = 60, ControlReviveCost = 3;
        private static float _nextPushReviveAt, _nextControlTick, _nextControlRevive;
        private static int _blueTickets, _redTickets;
        private static float _blueSpawnSuppressUntil, _redSpawnSuppressUntil;
        private static bool _blueWasSuppressed, _redWasSuppressed;
        private sealed class ControlPoint { public int RoomId; public int Owner; public float ContestedUntil; }
        private static readonly Dictionary<int, ControlPoint> _controlPoints = new Dictionary<int, ControlPoint>();
        private static int _blueSpawnNext, _redSpawnNext;
        private static float _nextVitals;
        private static float _arenaReadyAt;
        private static int _vitalLogs;
        private static MethodInfo _medicalSendHealth;
        private static readonly Dictionary<int, int> _lpPrefs = new Dictionary<int, int>();
        private sealed class PendingTp { public Vector2 Pos; public float NextAt; public float Expire; public int Attempts; }
        private static readonly Dictionary<int, PendingTp> _pendingTp = new Dictionary<int, PendingTp>();

        // 0.27.8: do not hand out kits until every connected body has finished loading.
        private static bool _startPending;
        private static float _startPendingAt;

        private sealed class Fighter
        {
            public int Id;
            public string Name = "";
            public int Team;
            public int Lp = 1;
            public int Kills;
            public int Deaths;
            public float Damage;
            public int LastHitBy = -1;
            public bool Online = true;
            public bool WasActive;
            public bool GivenUp;
            public bool Dead;
            public float DownAt;
        }

        public static void Init()
        {
            Plugin.Log.LogInfo("[ProxyWar] module registered: manual modes Normal/QuickTdm/Push/Control (CU ServerPilot 0.27.29).");
        }

        public static bool IsArmed { get { return _active && _plan != null; } }

        private static GUIStyle _title, _sub, _row;
        private static Vector2 ToV2(Vector3 v) { return v; }

        private static void EnsureInstalled()
        {
            if (_installed) return;
            Harmony harmony = new Harmony("com.cuserverpilot.proxywar");
            // Native-chat command source: the Host listens to Together's server-side chat event.
            Chat.OnPlayerChatMessage -= OnNativeChatMessage;
            Chat.OnPlayerChatMessage += OnNativeChatMessage;
            MethodInfo dmg = AccessTools.Method(typeof(TurretScript_Shoot_MultiplayerPatch), "Stolen_ShootApplyDamageLimb");
            MethodInfo post = typeof(ProxyWar).GetMethod("DamagePostfix", BindingFlags.NonPublic | BindingFlags.Static);
            bool damageHooked = false;
            if (dmg != null && post != null)
            {
                harmony.Patch(dmg, postfix: new HarmonyMethod(post));
                damageHooked = true;
            }
            else
            {
                Plugin.Log.LogWarning("[ProxyWar] damage hook unavailable: target=" + (dmg != null) + " postfix=" + (post != null));
            }
            // 0.27.5: intercept the native server-side chat receiver so recognized commands never reach
            // OnPlayerChatMessage / the public chat broadcast. The raw packet is rewound and left untouched
            // for ordinary chat. HandleCommand is called exactly once from this Prefix.
            bool chatPrefix = false;
            MethodInfo chatSend = AccessTools.Method(typeof(Chat), "Server_PlayerChatMessageSend", new[] { typeof(knetid), typeof(NetDataReader) });
            MethodInfo chatPre = typeof(ProxyWar).GetMethod("ServerChatSendPrefix", BindingFlags.NonPublic | BindingFlags.Static);
            if (chatSend != null && chatPre != null)
            {
                harmony.Patch(chatSend, prefix: new HarmonyMethod(chatPre));
                chatPrefix = true;
            }
            else Plugin.Log.LogWarning("[ProxyWar] native chat prefix unavailable: method=" + (chatSend != null) + " prefix=" + (chatPre != null));
            MultiplayerBridge.RegisterServerHandler(CommandChannel, (Func<uint, JToken, JToken>)OnCommand);
            MultiplayerBridge.RegisterClientHandler(StateChannel, (Action<JToken>)OnState);
            _harmony = harmony;
            _installed = true; // set only after every step succeeded; earlier builds could poison this flag after an exception
            Plugin.Log.LogInfo("[ProxyWar] installed: nativeChatPrefix=" + chatPrefix + ", damageHook=" + damageHooked + ", state=" + StateChannel + ", legacyCommand=" + CommandChannel);
        }

        private static void ResetModeRuntime()
        {
            _reinforcement = false; _mode = ProxyMode.Normal; _blueSpawnNext = 0; _redSpawnNext = 0;
            _nextPushReviveAt = 0f; _nextControlTick = 0f; _nextControlRevive = 0f;
            _blueTickets = 0; _redTickets = 0; _blueSpawnSuppressUntil = 0f; _redSpawnSuppressUntil = 0f;
            _blueWasSuppressed = false; _redWasSuppressed = false; _controlPoints.Clear();
        }

        private static void InitControlPoints()
        {
            _controlPoints.Clear(); _blueTickets = 0; _redTickets = 0; _blueSpawnSuppressUntil = 0f; _redSpawnSuppressUntil = 0f;
            _blueWasSuppressed = false; _redWasSuppressed = false;
            _nextControlTick = Time.unscaledTime + ControlTickSeconds; _nextControlRevive = Time.unscaledTime + ControlReviveRetry;
            if (_plan != null) foreach (RoomInfo r in _plan.Rooms) if (IsControlRoom(r)) _controlPoints[r.Id] = new ControlPoint { RoomId = r.Id, Owner = 0, ContestedUntil = 0f };
        }

        private static bool IsControlRoom(RoomInfo r) { return r != null && (r.Tier == "Large" || r.Tier == "XL"); }

        private static string ModeName(ProxyMode m)
        {
            switch (m) { case ProxyMode.QuickTdm: return "快速团竞"; case ProxyMode.Push: return "增援推进"; case ProxyMode.Control: return "控制模式"; default: return "正常对战"; }
        }

        private static void SetSelectedMode(ProxyMode m) { if (Phase != PhaseKind.Lobby) { ScavPlayer lp = ScavPlayer.LocalPlayer; if (lp != null) Private((int)lp.playerId.id, "只能在等待开始阶段切换模式；对局中请在停止重置后选择。"); return; } _selectedMode = m; Plugin.Log.LogInfo("[ProxyWar] HOST selected mode=" + ModeName(m)); PushState(); }

        public static void OnArenaReady(ArenaPlan p, WorldGeneration w)
        {
            try { EnsureInstalled(); }
            catch (Exception e) { _installed = false; Plugin.Log.LogError("[ProxyWar] OnArenaReady EnsureInstalled: " + e); }
            _plan = p; _world = w; _active = true; _clientState = null;
            _guided.Clear(); _fighters.Clear(); _nativeChatSeen.Clear();
            // 0.27.6: remembered LP choices survive across maps so LD/LP can be issued at any time.
            _lastReport = ""; _lastMvpName = ""; _winner = 0; _matchEndAt = 0f; _nextStatePush = 0f;
            _lobbySeq = 0; _spectatorSeq = 0; _nextTutorialGuard = 0f; _tutorialLogs = 0; _stateLogs = 0;
            _singleTeamDebug = false;
            ResetModeRuntime(); _selectedMode = ProxyMode.Normal; _arenaReadyAt = Time.unscaledTime;
            _pendingTp.Clear();
            Phase = PhaseKind.Lobby;
            _startPending = false;
            DisarmTutorialOnce();
            if (Net.IsRunning && Net.IsServer)
            {
                Public("<color=#ffcc66><b>【Proxy War】</b></color> 已载入。聊天输入 <color=#66d9ef>HELP</color> 查看指令；<color=#66d9ef>LP1 / LP2</color> 选装备。房主在 F5→代理战争 管理并开始对局。");
                Plugin.Log.LogInfo("[ProxyWar] OnArenaReady seed=" + (p == null ? -1 : p.Seed) + " rooms=" + (p == null ? 0 : p.Rooms.Count) + " prevMvp=" + _prevMvpId);
                HostUpdate();
            }
            else
            {
                Plugin.Log.LogInfo("[ProxyWar] arena ready on client; waiting host state sync.");
            }
        }

        public static void Update()
        {
            if (!_installed)
            {
                if (Time.unscaledTime < _nextInstallTry) return;
                _nextInstallTry = Time.unscaledTime + 2f;
                try { EnsureInstalled(); }
                catch (Exception e) { Plugin.Log.LogError("[ProxyWar] install failed: " + e); _installed = false; }
            }
            try
            {
                if (!_active) return;
                if (!Net.IsRunning || !Util.IsInWorld() || WorldGeneration.world == null || (_world != null && WorldGeneration.world != _world))
                {
                    _active = false; Phase = PhaseKind.Inactive; _clientState = null; _fighters.Clear(); _guided.Clear(); _plan = null; _world = null;
                    ResetModeRuntime(); _pendingTp.Clear();
                    _startPending = false;
                    return;
                }
                if (Time.unscaledTime >= _nextTutorialGuard)
                {
                    _nextTutorialGuard = Time.unscaledTime + 0.35f;
                    DisarmTutorialOnce();
                }
                if (Net.IsServer) HostUpdate();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] Update: " + e.Message); }
        }

        // ---------------- tutorial guard ----------------
        private static void DisarmTutorialOnce()
        {
            try
            {
                TutorialHandler th = TutorialHandler.main;
                if (th == null) return;
                th.forcePlayerAlive = false;
                if (th.enabled)
                {
                    th.enabled = false;
                    if (_tutorialLogs++ < 3) Plugin.Log.LogInfo("[ProxyWar] monitor disabled: TutorialHandler.enabled=false (no SandboxCourse, no PreventFromDying)");
                }
                if (th.activeCourse != null)
                {
                    try { th.EndCourse(); }
                    catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] EndCourse: " + e.Message); }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] tutorial guard: " + e.Message); }
        }

        // ---------------- native chat commands ----------------
        private static string NormalizeCommand(string raw)
        {
            string cmd = (raw ?? "").Trim().ToUpperInvariant();
            if (cmd.Length == 0) return null;
            cmd = new string(cmd.Where(c => !char.IsWhiteSpace(c)).ToArray());
            if (cmd == "LD1") return "LP1";
            if (cmd == "LD2") return "LP2";
            return IsProxyCommand(cmd) ? cmd : null;
        }

        private static bool IsProxyCommand(string cmd)
        {
            return cmd == "LP1" || cmd == "LP2" || cmd == "GG" || cmd == "START" || cmd == "HELP" || cmd == "RE";
        }

        // 0.27.5: Harmony Prefix on Together.Chat.Server_PlayerChatMessageSend(knetid clientId, NetDataReader reader).
        // Commands are consumed here (no native chat broadcast, no automatic responses on public chat).
        // Read the same fields as the original receiver, rewind the reader, and only swallow recognized commands.
        private static bool ServerChatSendPrefix(knetid clientId, NetDataReader reader)
        {
            if (reader == null) return true;
            int start = reader.Position;
            try
            {
                if (!_active || !Net.IsRunning || !Net.IsServer) return true;
                reader.Get(out bool _team);
                reader.Get(out bool _whisper);
                MyLiteNetLibExtensions.Get(reader, out knetid _target);
                reader.Get(out string text);
                reader.SetPosition(start);
                string cmd = NormalizeCommand(text);
                if (cmd == null) return true;
                ScavPlayer speaker;
                if (!ScavPlayer.TryGetPlayerFromClientId(clientId, out speaker) || speaker == null) return true;
                if (speaker.server_mute_tc) return true; // preserve the native server-mute rejection
                Plugin.Log.LogInfo("[ProxyWar] consumed native chat command (not broadcast): " + speaker.playerName + " id=" + (int)speaker.playerId.id + " cmd=" + cmd);
                HandleCommand(speaker, cmd);
                return false;
            }
            catch (Exception e)
            {
                try { reader.SetPosition(start); } catch { }
                Plugin.Log.LogWarning("[ProxyWar] native chat prefix: " + e.Message);
                return true; // fail open to the original chat receiver
            }
        }

        private static void OnNativeChatMessage(ScavPlayer speaker, string message)
        {
            try
            {
                if (!_active || !Net.IsRunning || !Net.IsServer || speaker == null) return;
                string cmd = NormalizeCommand(message);
                if (cmd == null) return;
                int id = (int)speaker.playerId.id;
                string key = id + "|" + cmd;
                float now = Time.unscaledTime;
                float last;
                if (_nativeChatSeen.TryGetValue(key, out last) && now - last < 0.35f) return;
                if (_nativeChatSeen.Count > 256) _nativeChatSeen.Clear();
                _nativeChatSeen[key] = now;
                Plugin.Log.LogInfo("[ProxyWar] native chat command: " + speaker.playerName + " id=" + id + " cmd=" + cmd);
                HandleCommand(speaker, cmd);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] native chat: " + e.Message); }
        }

        // F5 buttons and chat shortcuts both use the real native chat path, so the Host sees exactly one command source.
        public static void LocalCommand(string raw)
        {
            if (!_active) return;
            string cmd = NormalizeCommand(raw);
            if (cmd == null) return;
            try { Chat.SendChatMessage(cmd, false); }
            catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] send native chat command: " + e.Message); }
        }

        // Legacy bridge for an already-connected 0.27.0 client; new clients never call this (all commands go via native Chat).
        private static JToken OnCommand(uint sender, JToken payload)
        {
            try
            {
                if (!_active || !Net.IsServer) return null;
                string text = payload == null ? "" : (payload["text"] == null ? "" : payload["text"].ToString());
                ScavPlayer pl = PlayerById((int)(ushort)sender);
                if (pl != null) HandleCommand(pl, text);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] OnCommand: " + e.Message); }
            return null;
        }

        private static void HandleCommand(ScavPlayer pl, string raw)
        {
            if (pl == null || !_active) return;
            string cmd = NormalizeCommand(raw);
            if (cmd == null) return;
            int id = (int)pl.playerId.id;
            if (cmd == "START")
            {
                if (!pl.IsLocal) { Private(id, "只有房主(Host)可以开始对局。"); return; }
                if (Phase != PhaseKind.Lobby) { Private(id, "当前对局不在等待开始阶段。"); return; }
                HostStartMatch();
                return;
            }
            if (cmd == "HELP") { SendGuide(pl); return; }
            Fighter f;
            if (!_fighters.TryGetValue(id, out f)) { SendGuide(pl); return; }
            if (cmd == "RE")
            {
                if (Phase != PhaseKind.Playing) { Private(id, "只有对局进行中才能使用 RE 出生点整备。"); return; }
                if (f.Team != Blue && f.Team != Red) { Private(id, "观战者不能使用 RE 整备。"); return; }
                if (f.GivenUp || f.Dead || !f.WasActive) { Private(id, "只有可行动状态才能在己方出生点 RE 整备；失能请在复活后再用。"); return; }
                if (pl.body == null || !IsFullyInArena(pl)) { Private(id, "角色还没完全载入，请稍后再输入 RE。"); return; }
                if (!InOwnSpawnRoom(pl, f.Team))
                {
                    Private(id, "<color=#ffcc66><b>【整备】</b></color> RE 只能在己方出生点房间内使用。");
                    return;
                }
                try
                {
                    int rp; if (_lpPrefs.TryGetValue(f.Id, out rp) && (rp == 1 || rp == 2)) f.Lp = rp;
                    pl.Server_ReviveCharacter();
                    Body rb = pl.body; if (rb == null) return;
                    rb.forceWalk = false; if (!rb.standing) rb.ForceStand();
                    rb.Heal(); InitSkills(rb);
                    ClearInventory(pl);
                    rb = pl.body; if (rb == null) return;
                    List<Item> rec = new List<Item>();
                    GiveLoadout(pl, f, rec);
                    for (int i = 0; i < rec.Count; i++)
                    {
                        Item gi = rec[i]; if (gi == null) continue;
                        try { NetObjectRegistry.SafeNewGO(gi.gameObject); } catch (Exception ne) { Plugin.Log.LogWarning("[ProxyWar] RE SafeNewGO " + gi.id + ": " + ne.Message); }
                    }
                    f.Dead = false; f.GivenUp = false; f.WasActive = true; f.LastHitBy = -1;
                    Private(id, "<color=#66d9ef><b>【整备】</b></color> 已在己方出生点回满生命并按 " + LoadoutShort(f) + " 重发整套装备；本次整备不计倒地/阵亡。");
                    Plugin.Log.LogInfo("[ProxyWar] RE at spawn " + f.Name + " id=" + id + " team=" + f.Team + " lp=" + f.Lp + " deaths=" + f.Deaths + " (unchanged) created=" + rec.Count);
                    PushState();
                }
                catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] RE " + f.Name + ": " + e.Message); Private(id, "整备失败，请稍后重试。"); }
                return;
            }
            if (cmd == "LP1" || cmd == "LP2")
            {
                // 0.27.6: LD/LP is accepted at ANY time. It only records the preferred kit;
                // equipment is still issued only on (normal) round start or reinforcement respawn.
                f.Lp = cmd == "LP2" ? 2 : 1;
                _lpPrefs[id] = f.Lp;
                string when = Phase == PhaseKind.Lobby ? "开局发装备时生效。" : (Phase == PhaseKind.Playing ? (_mode == ProxyMode.QuickTdm ? "下一次快速团竞复活时会按此装备重新发放。" : (_mode == ProxyMode.Push ? "下一次增援推进自动复活时会按此装备重新发放。" : (_mode == ProxyMode.Control ? "下一次用3票复活时会按此装备重新发放。" : "将在下一局发装备时生效。"))) : "将在下一局发装备时生效。");
                Private(id, "<color=#66d9ef><b>已记录 " + LoadoutName(f) + "</b></color> " + when);
                Plugin.Log.LogInfo("[ProxyWar] LP select " + f.Name + " id=" + id + " -> " + LoadoutShort(f) + " phase=" + Phase);
                PushState();
                return;
            }
            if (cmd == "GG")
            {
                if (Phase != PhaseKind.Playing) { Private(id, "只有对局进行中才能 GG 放弃。"); return; }
                if (!f.Online) return;
                if (f.GivenUp || f.Dead) { Private(id, "你已经在观战。"); return; }
                ScavPlayer vp = PlayerById(id);
                if (_reinforcement)
                {
                    // Reinforcement mode: giving up counts as this life ending and redeploys immediately.
                    f.Deaths++; CreditKill(f); f.WasActive = false;
                    Private(id, "<color=#ffcc66><b>【快速团竞】</b></color> 已放弃本次行动，立即在己方出生点重新部署并重新发放装备。");
                    Plugin.Log.LogInfo("[ProxyWar] GG reinforcement respawn " + f.Name + " id=" + id);
                    RespawnReinforcement(vp, f);
                    PushState();
                    return;
                }
                bool wasActive = f.WasActive;
                f.GivenUp = true;
                if (wasActive)
                {
                    f.WasActive = false; f.Deaths++; f.DownAt = Time.unscaledTime;
                    CreditKill(f);
                }
                if (vp != null) MakeSpectator(vp, f);
                Private(id, _mode == ProxyMode.Push ? "已放弃本次行动；等待己方下一次增援推进自动复活。" : (_mode == ProxyMode.Control ? "已放弃本次行动；若队伍有足够票数且己方出生点未被压制，会自动消耗3票复活一人。" : "已放弃战斗，转入观战区。"));
                Plugin.Log.LogInfo("[ProxyWar] GG " + f.Name + " id=" + id);
                CheckTeamElimination();
                PushState();
            }
        }

                private static void CreditKill(Fighter victim)
        {
            Fighter killer;
            if (victim.LastHitBy >= 0 && victim.LastHitBy != victim.Id && _fighters.TryGetValue(victim.LastHitBy, out killer))
                if (killer.Team != victim.Team)
                {
                    killer.Kills++;
                    if (_mode == ProxyMode.Control && Phase == PhaseKind.Playing)
                    {
                        if (killer.Team == Blue) { _blueTickets += 4; Plugin.Log.LogInfo("[ProxyWar] control kill: blue +4 tickets (killer=" + killer.Name + " victim=" + victim.Name + ")"); }
                        else if (killer.Team == Red) { _redTickets += 2; Plugin.Log.LogInfo("[ProxyWar] control kill: red +2 tickets (killer=" + killer.Name + " victim=" + victim.Name + ")"); }
                    }
                }
        }

// ---------------- roster / lifecycle ----------------
        private static ScavPlayer PlayerById(int id)
        {
            try
            {
                foreach (ScavPlayer p in ScavPlayer.AllPlayers)
                    if (p != null && (int)p.playerId.id == id) return p;
            }
            catch { }
            return null;
        }

        private static List<ScavPlayer> LivePlayers()
        {
            List<ScavPlayer> res = new List<ScavPlayer>();
            try { foreach (ScavPlayer p in ScavPlayer.AllPlayers) if (p != null && p.body != null) res.Add(p); } catch { }
            return res;
        }

        private static int CountTeam(int team)
        {
            int n = 0;
            foreach (Fighter f in _fighters.Values) if (f.Online && f.Team == team) n++;
            return n;
        }

        private static void RefreshRoster()
        {
            // 0.27.8: Together creates a provisional Body before the client is fully in the arena.
            // Giving/clearing kits or teleporting that body silently fails (pick-up returns null / it stays at the default spawn).
            // Only roster fully loaded players; everyone else is picked up on a later RefreshRoster tick.
            List<ScavPlayer> live = LivePlayers().Where(p => IsFullyInArena(p)).ToList();
            HashSet<int> liveIds = new HashSet<int>();
            for (int i = 0; i < live.Count; i++) liveIds.Add((int)live[i].playerId.id);
            foreach (Fighter f in _fighters.Values) f.Online = liveIds.Contains(f.Id);
            if (Phase == PhaseKind.Lobby)
            {
                // A lobby leaver frees their slot; rebalancing uses currently connected players only.
                List<int> gone = new List<int>();
                foreach (Fighter f in _fighters.Values) if (!f.Online) gone.Add(f.Id);
                for (int i = 0; i < gone.Count; i++) _fighters.Remove(gone[i]);
                for (int i = 0; i < live.Count; i++)
                {
                    ScavPlayer pl = live[i]; int id = (int)pl.playerId.id;
                    if (_fighters.ContainsKey(id)) continue;
                    Fighter f = new Fighter { Id = id, Name = pl.playerName ?? ("Player" + id) };
                    f.Team = CountTeam(Blue) <= CountTeam(Red) ? Blue : Red;
                    int pref; if (_lpPrefs.TryGetValue(id, out pref) && (pref == 1 || pref == 2)) f.Lp = pref; else f.Lp = 1;
                    _fighters[id] = f;
                    NewLobbyPlayer(pl, f);
                }
            }
            else if (Phase == PhaseKind.Playing && _mode != ProxyMode.Normal)
            {
                // Reinforcement mode: a late joiner is immediately placed on the smaller team,
                // spawned on that team's point, and given the selected kit. No lobby wait.
                for (int i = 0; i < live.Count; i++)
                {
                    ScavPlayer pl = live[i]; int id = (int)pl.playerId.id;
                    if (_fighters.ContainsKey(id)) continue;
                    Fighter f = new Fighter { Id = id, Name = pl.playerName ?? ("Player" + id), Online = true, Lp = 1 };
                    f.Team = CountTeam(Blue) <= CountTeam(Red) ? Blue : Red;
                    int pref; if (_lpPrefs.TryGetValue(id, out pref) && (pref == 1 || pref == 2)) f.Lp = pref;
                    _fighters[id] = f;
                    try { RespawnReinforcement(pl, f); }
                    catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] reinforcement late join: " + e.Message); }
                }
            }
            else
            {
                for (int i = 0; i < live.Count; i++)
                {
                    ScavPlayer pl = live[i]; int id = (int)pl.playerId.id;
                    if (_fighters.ContainsKey(id)) continue;
                    Fighter f = new Fighter { Id = id, Name = pl.playerName ?? ("Player" + id), Team = 0, Lp = 1 };
                    _fighters[id] = f;
                    try
                    {
                        Color24 gray = new Color24(180, 190, 200);
                        pl.ApplyNameAndColor(pl.playerName, gray);
                        ClearInventory(pl);
                        InitSkills(pl.body);
                        if (pl.body != null) pl.body.Heal();
                        Teleport(pl, LoungeSpawn(_lobbySeq++));
                        Private(id, "<color=#ffcc66><b>【观战】</b></color> 对局正在进行中：你先在观战区观看，下一局重新载入后会分队并发放装备。输入 <color=#66d9ef>HELP</color> 查看指导。");
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] late join: " + e.Message); }
                }
            }
            for (int i = 0; i < live.Count; i++)
            {
                ScavPlayer pl = live[i]; int id = (int)pl.playerId.id;
                if (_guided.Contains(id)) continue;
                if (!IsFullyInArena(pl)) continue;
                _guided.Add(id);
                SendGuide(pl);
            }
        }

        private static bool IsFullyInArena(ScavPlayer pl)
        {
            if (pl == null || pl.body == null) return false;
            if (Time.unscaledTime < _arenaReadyAt + 0.8f) return false;
            try { return pl.IsLocal || (pl.ServerPlayerState != null && pl.ServerPlayerState.is_loaded_in); }
            catch { return false; }
        }

        private static int UnreadyLivePlayers()
        {
            int n = 0;
            try
            {
                List<ScavPlayer> live = LivePlayers();
                for (int i = 0; i < live.Count; i++) if (!IsFullyInArena(live[i])) n++;
            }
            catch { }
            return n;
        }

        private static bool InOwnSpawnRoom(ScavPlayer pl, int team)
        {
            try
            {
                if (_plan == null || pl == null || pl.body == null) return false;
                RoomInfo rm = team == Blue ? _plan.Blue : team == Red ? _plan.Red : null;
                if (rm == null) return false;
                Vector2 wpos = pl.body.transform.position;
                int tx = Mathf.FloorToInt(wpos.x + 512f), ty = Mathf.FloorToInt(wpos.y + 512f);
                return tx >= rm.IX0 && tx < rm.IX1 && ty >= rm.Floor && ty < rm.IY1;
            }
            catch { return false; }
        }

        // Reinforcement mode: same team spawn, a full revive/heal, a clean deterministic kit.
        // The LP chosen with LD/LP at any time is honoured here (it does NOT grant a kit by itself).
        private static bool RespawnReinforcement(ScavPlayer pl, Fighter f)
        {
            if (pl == null || f == null || Phase != PhaseKind.Playing || _mode == ProxyMode.Normal) return false;
            if (f.Team != Blue && f.Team != Red) return false;
            if (!IsFullyInArena(pl)) return false; // only issue items once the player is really in this arena
            try
            {
                int lp; if (_lpPrefs.TryGetValue(f.Id, out lp)) f.Lp = lp;
                f.GivenUp = false; f.Dead = false; f.WasActive = true; f.Online = true; f.DownAt = 0f;
                Color24 col = f.Team == Blue ? new Color24(60, 150, 255) : new Color24(255, 80, 80);
                try { pl.ApplyNameAndColor(pl.playerName, col); } catch { }
                try { pl.Server_ReviveCharacter(); } catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] reinforcement revive: " + e.Message); }
                Body b = pl.body; if (b == null) return false;
                b.forceWalk = false; b.Heal(); InitSkills(b);
                ClearInventory(pl);
                b = pl.body; if (b == null) return false;
                List<Item> created = new List<Item>();
                GiveLoadout(pl, f, created);
                for (int i = 0; i < created.Count; i++)
                {
                    Item it = created[i]; if (it == null) continue;
                    try { NetObjectRegistry.SafeNewGO(it.gameObject); } catch (Exception ne) { Plugin.Log.LogWarning("[ProxyWar] reinforcement SafeNewGO " + it.id + ": " + ne.Message); }
                }
                int idx = f.Team == Blue ? _blueSpawnNext++ : _redSpawnNext++;
                Vector2 sp = TeamSpawn(_plan, f.Team == Blue, idx);
                Teleport(pl, sp); if (pl.body != null) pl.body.forceWalk = false;
                string hex = f.Team == Blue ? "#66d9ef" : "#ff8b7a";
                string tag = _mode == ProxyMode.QuickTdm ? "【快速团竞】" : _mode == ProxyMode.Push ? "【增援推进】" : _mode == ProxyMode.Control ? "【控制模式】" : "【部署】";
                Public("<color=" + hex + "><b>" + tag + "</b></color> " + f.Name + " 已在" + (f.Team == Blue ? "蓝队·守方" : "红队·攻方") + "出生点重新部署（" + LoadoutShort(f) + "）。");
                Plugin.Log.LogInfo("[ProxyWar] reinforcement spawn " + f.Name + " team=" + f.Team + " lp=" + f.Lp + " pos=" + sp.x.ToString("0.0") + "," + sp.y.ToString("0.0") + " items=" + created.Count);
                return true;
            }
            catch (Exception e) { Plugin.Log.LogError("[ProxyWar] reinforcement respawn " + f.Name + ": " + e); return false; }
        }

        private static void NewLobbyPlayer(ScavPlayer pl, Fighter f)
        {
            try
            {
                Color24 col = f.Team == Blue ? new Color24(60, 150, 255) : new Color24(255, 80, 80);
                pl.ApplyNameAndColor(pl.playerName, col);
                ClearInventory(pl);
                InitSkills(pl.body);
                if (pl.body != null) pl.body.Heal();
                Teleport(pl, LoungeSpawn(_lobbySeq++));
                Public("<color=#66d9ef><b>【分队】</b></color> " + f.Name + " → " + TeamName(f.Team) + "（均衡交替，默认 LP1，可随时输入 LP1 / LP2 改偏好）");
                Plugin.Log.LogInfo("[ProxyWar] assign " + f.Name + " id=" + f.Id + " team=" + f.Team + " lobby");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] team assign: " + e.Message); }
        }

        private static Vector2 LoungeSpawn(int index)
        {
            RoomInfo rm = _plan == null ? null : _plan.Hall;
            if (rm == null) return new Vector2(0f, 430f);
            float centre = (rm.X0 + rm.X1 - 1) * 0.5f;
            int row = index / 12;
            int col = index % 12;
            float offset = (col - 5.5f) * 4.0f;
            return new Vector2(centre + offset - 512f, rm.Floor - 512f + 2.0f + row * 2.6f);
        }

        private static Vector2 TeamSpawn(ArenaPlan p, bool blue, int index)
        {
            RoomInfo rm = blue ? p.Blue : p.Red;
            List<int> xs = blue ? p.BlueSpawnXs : p.RedSpawnXs;
            List<int> cols = new List<int>();
            if (xs != null) foreach (int tx in xs) cols.Add(tx);
            if (blue && cols.Count > 0) cols.RemoveAt(cols.Count - 1);
            float centre = (rm.X0 + rm.X1 - 1) * 0.5f;
            cols.Sort((a, b) => { int c = Math.Abs(a - centre).CompareTo(Math.Abs(b - centre)); return c != 0 ? c : a.CompareTo(b); });
            int slots = cols.Count;
            if (slots > 0)
            {
                int col = index % slots;
                int row = index / slots;
                return new Vector2(cols[col] + 0.5f - 512f, rm.Floor - 512f + 2.0f + row * 2.6f);
            }
            int fallbackCols = 10;
            int fc = index % fallbackCols;
            float fx = centre + (fc - (fallbackCols - 1) * 0.5f) * 2.4f;
            float fy = rm.Floor - 512f + 2.0f + (index / fallbackCols) * 2.6f;
            return new Vector2(fx - 512f, fy);
        }

        private static void InitSkills(Body b)
        {
            if (b == null || b.skills == null) return;
            b.skills.STR = 20; b.skills.RES = 20; b.skills.INT = 20;
            b.skills.UpdateExpBoundaries();
        }

        private static void Teleport(ScavPlayer pl, Vector2 pos)
        {
            if (pl == null || pl.body == null) return;
            try
            {
                pl.body.forceWalk = false;
                if (!pl.body.standing) pl.body.ForceStand();
                pl.Server_TeleportCharacter(pos);
                int tid = (int)pl.playerId.id;
                float dist = Vector2.Distance((Vector2)pl.body.transform.position, pos);
                if (dist > 2.5f)
                {
                    _pendingTp[tid] = new PendingTp { Pos = pos, NextAt = Time.unscaledTime + 0.3f, Expire = Time.unscaledTime + 8f, Attempts = 0 };
                }
                else _pendingTp.Remove(tid);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] teleport " + (pl == null ? "?" : pl.playerName) + ": " + e.Message); }
        }

        // A newly joined/revived NetBody can ignore the first SetBodyPosition until its state is applied by the client.
        // Keep asking for a few seconds and confirm against the host-side transform; never clear/reissue a kit while retrying.
        private static void PumpPendingTeleports()
        {
            if (_pendingTp.Count == 0) return;
            float now = Time.unscaledTime;
            foreach (var kv in _pendingTp.ToList())
            {
                int id = kv.Key; PendingTp pt = kv.Value;
                ScavPlayer pl = PlayerById(id); Body b = pl == null ? null : pl.body;
                if (b == null) { _pendingTp.Remove(id); continue; }
                float dist = Vector2.Distance((Vector2)b.transform.position, pt.Pos);
                if (dist <= 2.5f)
                {
                    if (pt.Attempts > 0) Plugin.Log.LogInfo("[ProxyWar] teleport confirmed after retry id=" + id + " attempts=" + pt.Attempts + " pos=" + ((Vector2)b.transform.position).x.ToString("0.0") + "," + ((Vector2)b.transform.position).y.ToString("0.0"));
                    _pendingTp.Remove(id); continue;
                }
                if (now < pt.NextAt) continue;
                if (now > pt.Expire)
                {
                    if (pt.Attempts < 3) Plugin.Log.LogWarning("[ProxyWar] teleport still unconfirmed after retries id=" + id + " attempts=" + pt.Attempts + " dist=" + dist.ToString("0.0"));
                    _pendingTp.Remove(id); continue;
                }
                try { b.forceWalk = false; if (!b.standing) b.ForceStand(); pl.Server_TeleportCharacter(pt.Pos); pt.Attempts++; }
                catch (Exception e) { if (pt.Attempts < 3) Plugin.Log.LogWarning("[ProxyWar] teleport retry id=" + id + ": " + e.Message); }
                pt.NextAt = now + 0.3f;
            }
        }


    private static void HostUpdate()
    {
        if (!Net.IsRunning || !Net.IsServer || _plan == null) return;
        if (_world == null || WorldGeneration.world != _world) return;
        RefreshRoster();
        PumpPendingTeleports();
        if (Phase == PhaseKind.Lobby && _startPending)
        {
            int stillLoading = UnreadyLivePlayers();
            if (stillLoading == 0)
            {
                _startPending = false;
                Plugin.Log.LogInfo("[ProxyWar] pending start: all players loaded, starting now");
                HostStartMatch();
            }
            else if (Time.unscaledTime - _startPendingAt > 20f)
            {
                _startPending = false;
                ScavPlayer hp = ScavPlayer.LocalPlayer;
                if (hp != null) Private((int)hp.playerId.id, "<color=#ff7766><b>【开局已取消】</b></color> 等待 20 秒后仍有 " + stillLoading + " 名玩家未完全进入地图；请稍后重新点击开始。");
                Plugin.Log.LogWarning("[ProxyWar] pending start cancelled: stillLoading=" + stillLoading);
            }
        }
        if (Time.unscaledTime >= _nextVitals)
        {
            _nextVitals = Time.unscaledTime + 1f;
            MaintainVitals();
        }
        if (Phase == PhaseKind.Playing)
        {
            CheckFighterHealth();
            if (Phase == PhaseKind.Playing)
            {
                switch (_mode)
                {
                    case ProxyMode.Normal: CheckTeamElimination(); break;
                    case ProxyMode.Push: UpdatePushMode(); break;
                    case ProxyMode.Control: UpdateControlMode(); break;
                    // QuickTdm: respawn happens immediately from CheckFighterHealth.
                }
            }
        }
        else if (Phase == PhaseKind.Ending && Time.unscaledTime >= _matchEndAt)
        {
            ReturnAllToMainMenu();
        }
        if (Time.unscaledTime >= _nextStatePush)
        {
            _nextStatePush = Time.unscaledTime + 0.35f;
            PushState();
        }
    }


        // 0.27.6: keep everyone fed and hydrated. The host is authoritative; push the native
        // CharacterHealthStateSyncPacket to every remote viewer so vanilla Together clients
        // also get the corrected hunger/thirst values (not just players with this plugin).
        private static void MaintainVitals()
        {
            int fixedN = 0, sent = 0;
            try
            {
                foreach (ScavPlayer pl in LivePlayers())
                {
                    Body b = pl == null ? null : pl.body;
                    if (b == null) continue;
                    if (b.hunger < 100f) { b.hunger = 100f; fixedN++; }
                    if (b.thirst < 100f) { b.thirst = 100f; fixedN++; }
                    try
                    {
                        if (_medicalSendHealth == null)
                        {
                            Type ms = AccessTools.TypeByName("Together.MedicalSync");
                            if (ms != null) _medicalSendHealth = AccessTools.Method(ms, "SendHealth");
                        }
                        if (_medicalSendHealth != null && pl.netBody != null)
                        {
                            _medicalSendHealth.Invoke(null, new object[] { pl.netBody, false, ServerMain.AllClientIdsExceptHost, false });
                            sent++;
                        }
                    }
                    catch (Exception e) { if (_vitalLogs++ < 3) Plugin.Log.LogWarning("[ProxyWar] vitals native sync: " + e.Message); }
                }
                if (fixedN > 0 && _vitalLogs < 3) { _vitalLogs++; Plugin.Log.LogInfo("[ProxyWar] vitals topped up to 100 (players=" + sent + " native sends)"); }
            }
            catch (Exception e) { if (_vitalLogs++ < 3) Plugin.Log.LogWarning("[ProxyWar] maintain vitals: " + e.Message); }
        }

        private static ScavPlayer PlayerForBody(Body b)
        {
            if (b == null) return null;
            try { foreach (ScavPlayer p in ScavPlayer.AllPlayers) if (p != null && ReferenceEquals(p.body, b)) return p; }
            catch { }
            return null;
        }

        // Postfix for Together's server-side PvP limb damage routine. It records damage and last attacker
        // for the current Proxy War round only. CheckFighterHealth sees the resulting state on the next
        // HostUpdate and turns it into down/death/team elimination events.
        private static void DamagePostfix(Limb limb, TrackerGunScript gst, bool use_pvp_damage_model, ref float __result)
        {
            try
            {
                if (!_active || Phase != PhaseKind.Playing || limb == null || gst == null) return;
                Body victim = limb.body; Body attacker = gst.body;
                if (victim == null || attacker == null || ReferenceEquals(victim, attacker)) return;
                ScavPlayer vp = PlayerForBody(victim), ap = PlayerForBody(attacker);
                if (vp == null || ap == null) return;
                int vid = (int)vp.playerId.id, aid = (int)ap.playerId.id;
                Fighter vf, af;
                if (!_fighters.TryGetValue(vid, out vf) || !_fighters.TryGetValue(aid, out af)) return;
                if (vf.Team != Blue && vf.Team != Red) return;
                if (af.Team != Blue && af.Team != Red) return;
                if (vf.Team == af.Team) return;
                if (!vf.Online || !af.Online || !vf.WasActive || !af.WasActive) return;
                float dealt = Mathf.Max(0f, __result);
                if (dealt <= 0f) return;
                af.Damage += dealt;
                vf.LastHitBy = aid;
            }
            catch (Exception e) { if (_stateLogs++ < 4) Plugin.Log.LogWarning("[ProxyWar] damage postfix: " + e.Message); }
        }


    private static bool FighterCombatActive(Fighter f, out ScavPlayer pl)
    {
        pl = null;
        if (f == null || !f.Online || (f.Team != Blue && f.Team != Red) || f.GivenUp || f.Dead || !f.WasActive) return false;
        pl = PlayerById(f.Id);
        if (pl == null || pl.body == null) return false;
        Body b = pl.body;
        return b.alive && b.conscious && b.bloodVolume >= 20f;
    }

    private static int ActiveTeamCount(int team)
    {
        int n = 0;
        foreach (Fighter f in _fighters.Values) { ScavPlayer p; if (f.Team == team && FighterCombatActive(f, out p)) n++; }
        return n;
    }

    private static void CheckFighterHealth()
    {
        foreach (Fighter f in _fighters.Values.ToList())
        {
            if (f.Team != Blue && f.Team != Red) continue;
            if (f.GivenUp || f.Dead) continue;
            ScavPlayer pl = PlayerById(f.Id); if (pl == null || pl.body == null) continue;
            Body b = pl.body;
            bool activeNow = b.alive && b.conscious && b.bloodVolume >= 20f;
            bool deadNow = !b.alive || b.bloodVolume < -20f;
            if (!activeNow && f.WasActive)
            {
                f.WasActive = false; f.Deaths++; f.DownAt = Time.unscaledTime;
                CreditKill(f);
                float litres = 2.5f + b.bloodVolume * 0.025f;
                if (_mode == ProxyMode.QuickTdm)
                {
                    Plugin.Log.LogInfo("[ProxyWar] down -> quick tdm respawn " + f.Name + " blood=" + b.bloodVolume.ToString("0.0") + " conscious=" + b.conscious + " killer=" + f.LastHitBy);
                    RespawnReinforcement(pl, f); PushState(); continue;
                }
                string follow;
                if (_mode == ProxyMode.Push) follow = "将在增援推进的自动复活轮次重返战场。";
                else if (_mode == ProxyMode.Control) follow = "队伍可消耗3票自动复活（票数不足或出生点被压制时无法复活）。";
                else follow = deadNow ? "彻底死亡。" : "可等待救援或输入 <color=#66d9ef>GG</color> 放弃。";
                Public("<color=#ffcc66><b>【倒地】</b></color> " + f.Name + " 丧失行动能力（血量 " + litres.ToString("0.0") + "L），" + follow);
                Plugin.Log.LogInfo("[ProxyWar] down " + f.Name + " mode=" + _mode + " blood=" + b.bloodVolume.ToString("0.0") + " conscious=" + b.conscious + " dead=" + deadNow + " killer=" + f.LastHitBy);
            }
            else if (activeNow && !f.WasActive)
            {
                f.WasActive = true; f.DownAt = 0f;
                Public("<color=#66d9ef><b>【恢复】</b></color> " + f.Name + " 重新恢复行动能力。");
            }
            if (deadNow && !f.Dead)
            {
                f.Dead = true;
                try { MakeSpectator(pl, f); } catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] dead spectator: " + e.Message); }
                if (_mode == ProxyMode.Normal) Public("<color=#ff8b7a><b>【阵亡】</b></color> " + f.Name + " 已彻底死亡，传送至观战区。");
                else if (_mode == ProxyMode.Push || _mode == ProxyMode.Control) Public("<color=#ff8b7a><b>【阵亡】</b></color> " + f.Name + " 已失去战斗能力，等待模式复活。");
            }
        }
    }

    private static void CheckTeamElimination()
    {
        if (Phase != PhaseKind.Playing || _singleTeamDebug || _mode != ProxyMode.Normal) return;
        int blueCount = ActiveTeamCount(Blue), redCount = ActiveTeamCount(Red);
        if (blueCount == 0 || redCount == 0)
        {
            if (blueCount == 0 && redCount == 0)
            {
                float bd = _fighters.Values.Where(f => f.Team == Blue).Sum(f => f.Damage);
                float rd = _fighters.Values.Where(f => f.Team == Red).Sum(f => f.Damage);
                EndMatch(bd >= rd ? Blue : Red, "双方同时全灭，按总伤害判定。");
            }
            else EndMatch(blueCount > 0 ? Blue : Red, "");
        }
    }

    // ---------------- 0.27.10 push / control helpers ----------------
    private static bool BodyInRoom(Body b, RoomInfo rm)
    {
        if (b == null || rm == null) return false;
        Vector2 p = b.transform.position;
        int tx = Mathf.FloorToInt(p.x + 512f), ty = Mathf.FloorToInt(p.y + 512f);
        return tx >= rm.IX0 && tx < rm.IX1 && ty >= rm.Floor && ty < rm.IY1;
    }

    private static RoomInfo FindRoomById(int id)
    {
        if (_plan == null) return null;
        foreach (RoomInfo r in _plan.Rooms) if (r.Id == id) return r;
        return null;
    }

    private static void UpdatePushMode()
    {
        float now = Time.unscaledTime;
        if (!_singleTeamDebug)
        {
            foreach (Fighter f in _fighters.Values.ToList())
            {
                ScavPlayer p;
                if (!FighterCombatActive(f, out p)) continue;
                RoomInfo enemySpawn = f.Team == Blue ? _plan.Red : _plan.Blue;
                if (BodyInRoom(p.body, enemySpawn)) { EndMatch(f.Team, "增援推进：攻入对方出生点"); return; }
            }
            int ba = ActiveTeamCount(Blue), ra = ActiveTeamCount(Red);
            if (ba == 0 || ra == 0)
            {
                if (ba == 0 && ra == 0)
                {
                    float bd = _fighters.Values.Where(f => f.Team == Blue).Sum(f => f.Damage);
                    float rd = _fighters.Values.Where(f => f.Team == Red).Sum(f => f.Damage);
                    EndMatch(bd >= rd ? Blue : Red, "增援推进：双方同时全灭，按总伤害判定");
                }
                else EndMatch(ba > 0 ? Blue : Red, "增援推进：对方全员失去战斗能力");
                return;
            }
        }
        if (now >= _nextPushReviveAt)
        {
            _nextPushReviveAt = now + PushReviveInterval;
            TryPushRevive(Blue); if (Phase != PhaseKind.Playing) return;
            TryPushRevive(Red);
        }
    }

    private static void TryPushRevive(int team)
    {
        if (Phase != PhaseKind.Playing || _mode != ProxyMode.Push) return;
        Fighter pick = null; float old = float.MaxValue;
        foreach (Fighter f in _fighters.Values)
        {
            ScavPlayer p;
            if (f.Team != team || FighterCombatActive(f, out p)) continue;
            if (!f.Online) continue;
            float dt = f.DownAt <= 0f ? float.MaxValue : f.DownAt;
            if (dt < old || (dt == old && (pick == null || f.Id < pick.Id))) { old = dt; pick = f; }
        }
        if (pick == null) return;
        ScavPlayer pl = PlayerById(pick.Id);
        if (pl == null || pl.body == null) return;
        Plugin.Log.LogInfo("[ProxyWar] push auto revive team=" + team + " name=" + pick.Name + " oldest=" + pick.DownAt.ToString("0.0"));
        RespawnReinforcement(pl, pick);
    }

    private static void ControlPresence(RoomInfo rm, out bool blue, out bool red)
    {
        blue = false; red = false;
        foreach (Fighter f in _fighters.Values)
        {
            ScavPlayer p;
            if (!FighterCombatActive(f, out p)) continue;
            if (!BodyInRoom(p.body, rm)) continue;
            if (f.Team == Blue) blue = true; else if (f.Team == Red) red = true;
        }
    }

    private static void OnControlCaptured(ControlPoint cp, RoomInfo rm, int team, string how)
    {
        Plugin.Log.LogInfo("[ProxyWar] control capture room=" + rm.Name + " team=" + team + " how=" + how);
        if (team == Red)
        {
            float bc = (_plan.Blue.X0 + _plan.Blue.X1) * 0.5f - 512f;
            float rc = (_plan.Red.X0 + _plan.Red.X1) * 0.5f - 512f;
            float cx = (rm.IX0 + rm.IX1) * 0.5f - 512f;
            float rel = Mathf.Clamp01((cx - bc) / Mathf.Max(1f, rc - bc));
            int depth = Mathf.RoundToInt(1024f - rm.Floor);
            Public("<color=#ff8b7a><b>【红队夺取大型房间】</b></color> 深度 <b>" + depth + "m</b> · 横向位置 <b>" + rel.ToString("0.00") + "</b>（0=蓝方出生点，1=红方出生点）· 每5秒 +2票。");
        }
        else Public("<color=#66d9ef><b>【蓝队夺取大型房间】</b></color> " + rm.Name + " · 每5秒 +1票。");
    }

    private static void UpdateControlPoints(float now)
    {
        foreach (ControlPoint cp in _controlPoints.Values.ToList())
        {
            RoomInfo rm = FindRoomById(cp.RoomId); if (rm == null) continue;
            bool pb, pr; ControlPresence(rm, out pb, out pr);
            if (cp.Owner == 0)
            {
                if (pb && !pr) { cp.Owner = Blue; cp.ContestedUntil = 0f; OnControlCaptured(cp, rm, Blue, "enter"); }
                else if (pr && !pb) { cp.Owner = Red; cp.ContestedUntil = 0f; OnControlCaptured(cp, rm, Red, "enter"); }
                continue;
            }
            bool ownerHere = cp.Owner == Blue ? pb : pr;
            bool enemyHere = cp.Owner == Blue ? pr : pb;
            if (cp.ContestedUntil <= 0f)
            {
                if (enemyHere)
                {
                    cp.ContestedUntil = now + ControlContestSeconds;
                    Plugin.Log.LogInfo("[ProxyWar] control contest begins room=" + rm.Name + " owner=" + cp.Owner);
                }
            }
            else if (now >= cp.ContestedUntil)
            {
                if (enemyHere && !ownerHere)
                {
                    cp.Owner = cp.Owner == Blue ? Red : Blue; cp.ContestedUntil = 0f;
                    OnControlCaptured(cp, rm, cp.Owner, "contest-timeout");
                }
                else if (enemyHere && ownerHere) cp.ContestedUntil = now + ControlContestSeconds;
                else { cp.ContestedUntil = 0f; Plugin.Log.LogInfo("[ProxyWar] control contest ended room=" + rm.Name + " owner unchanged=" + cp.Owner); }
            }
        }
    }

    private static void UpdateSpawnSuppression(float now)
    {
        bool blueUnder = false, redUnder = false;
        foreach (Fighter f in _fighters.Values)
        {
            ScavPlayer p;
            if (!FighterCombatActive(f, out p)) continue;
            if (f.Team == Red && BodyInRoom(p.body, _plan.Blue)) blueUnder = true;
            if (f.Team == Blue && BodyInRoom(p.body, _plan.Red)) redUnder = true;
        }
        if (blueUnder) _blueSpawnSuppressUntil = now + ControlSuppressLinger;
        if (redUnder) _redSpawnSuppressUntil = now + ControlSuppressLinger;
        if (blueUnder && !_blueWasSuppressed) { _blueWasSuppressed = true; Public("<color=#ff8b7a><b>【出生点被压制】</b></color> 红队进入蓝队出生点，蓝队出生点暂停复活5秒。"); }
        if (redUnder && !_redWasSuppressed) { _redWasSuppressed = true; Public("<color=#66d9ef><b>【出生点被压制】</b></color> 蓝队进入红队出生点，红队出生点暂停复活5秒。"); }
        if (_blueWasSuppressed && !blueUnder && now >= _blueSpawnSuppressUntil) { _blueWasSuppressed = false; Public("<color=#66d9ef><b>【压制解除】</b></color> 蓝队出生点5秒后恢复复活。"); }
        if (_redWasSuppressed && !redUnder && now >= _redSpawnSuppressUntil) { _redWasSuppressed = false; Public("<color=#ff8b7a><b>【压制解除】</b></color> 红队出生点5秒后恢复复活。"); }
    }

    private static bool TryControlRevive(int team, float now)
    {
        if (Phase != PhaseKind.Playing || _mode != ProxyMode.Control) return false;
        float until = team == Blue ? _blueSpawnSuppressUntil : _redSpawnSuppressUntil;
        if (now < until) return false;
        if ((team == Blue ? _blueTickets : _redTickets) < ControlReviveCost) return false;
        Fighter pick = null; float old = float.MaxValue;
        foreach (Fighter f in _fighters.Values)
        {
            ScavPlayer p;
            if (f.Team != team || !f.Online || FighterCombatActive(f, out p)) continue;
            float dt = f.DownAt <= 0f ? float.MaxValue : f.DownAt;
            if (dt < old || (dt == old && (pick == null || f.Id < pick.Id))) { old = dt; pick = f; }
        }
        if (pick == null) return false;
        ScavPlayer pl = PlayerById(pick.Id);
        if (pl == null || pl.body == null) return false;
        if (team == Blue) _blueTickets -= ControlReviveCost; else _redTickets -= ControlReviveCost;
        Plugin.Log.LogInfo("[ProxyWar] control revive team=" + team + " name=" + pick.Name + " cost=3 remaining=" + (team == Blue ? _blueTickets : _redTickets));
        bool ok = RespawnReinforcement(pl, pick);
        if (!ok) { if (team == Blue) _blueTickets += ControlReviveCost; else _redTickets += ControlReviveCost; }
        return ok;
    }

    private static bool AnyControlReviveCandidate(int team)
    {
        foreach (Fighter f in _fighters.Values)
        {
            ScavPlayer p;
            if (f.Team == team && f.Online && !FighterCombatActive(f, out p)) return true;
        }
        return false;
    }

    private static bool CanControlRevive(int team, float now)
    {
        float until = team == Blue ? _blueSpawnSuppressUntil : _redSpawnSuppressUntil;
        if (now < until) return false;
        if ((team == Blue ? _blueTickets : _redTickets) < ControlReviveCost) return false;
        return AnyControlReviveCandidate(team);
    }

    private static bool CheckControlTicketWin()
    {
        if (Phase != PhaseKind.Playing || _mode != ProxyMode.Control) return false;
        if (_blueTickets >= ControlTicketGoal && _redTickets >= ControlTicketGoal)
        {
            if (_blueTickets == _redTickets)
            {
                float bd = _fighters.Values.Where(f => f.Team == Blue).Sum(f => f.Damage);
                float rd = _fighters.Values.Where(f => f.Team == Red).Sum(f => f.Damage);
                EndMatch(bd >= rd ? Blue : Red, "控制模式：双方同时到达目标票数，按伤害判定");
            }
            else EndMatch(_blueTickets > _redTickets ? Blue : Red, "控制模式：票数率先到达目标");
            return true;
        }
        if (_blueTickets >= ControlTicketGoal) { EndMatch(Blue, "控制模式：蓝队票数到达 " + ControlTicketGoal); return true; }
        if (_redTickets >= ControlTicketGoal) { EndMatch(Red, "控制模式：红队票数到达 " + ControlTicketGoal); return true; }
        return false;
    }

    private static void CheckControlElimination(float now)
    {
        if (_singleTeamDebug) return;
        int ba = ActiveTeamCount(Blue), ra = ActiveTeamCount(Red);
        bool bcan = CanControlRevive(Blue, now), rcan = CanControlRevive(Red, now);
        if (ba == 0 && ra == 0)
        {
            if (!bcan && !rcan)
            {
                float bd = _fighters.Values.Where(f => f.Team == Blue).Sum(f => f.Damage);
                float rd = _fighters.Values.Where(f => f.Team == Red).Sum(f => f.Damage);
                EndMatch(bd >= rd ? Blue : Red, "控制模式：双方都无法复活，按伤害判定");
            }
            return;
        }
        if (ba == 0 && !bcan) { EndMatch(Red, "控制模式：蓝队全员失去战斗力且无法复活"); return; }
        if (ra == 0 && !rcan) { EndMatch(Blue, "控制模式：红队全员失去战斗力且无法复活"); return; }
    }

    private static void UpdateControlMode()
    {
        float now = Time.unscaledTime;
        UpdateControlPoints(now);
        UpdateSpawnSuppression(now);
        if (CheckControlTicketWin()) return;
        if (now >= _nextControlTick)
        {
            _nextControlTick = now + ControlTickSeconds;
            int bg = 0, rg = 0;
            foreach (ControlPoint cp in _controlPoints.Values)
            {
                if (cp.ContestedUntil > 0f) continue;
                if (cp.Owner == Blue) bg++;
                else if (cp.Owner == Red) rg++;
            }
            if (bg > 0) _blueTickets += bg;
            if (rg > 0) _redTickets += rg * 2;
            if (bg > 0 || rg > 0) Plugin.Log.LogInfo("[ProxyWar] control tick blueRooms=" + bg + " redRooms=" + rg + " tickets blue=" + _blueTickets + " red=" + _redTickets);
            if (CheckControlTicketWin()) return;
        }
        if (now >= _nextControlRevive)
        {
            _nextControlRevive = now + ControlReviveRetry;
            if (TryControlRevive(Blue, now)) PushState();
            if (TryControlRevive(Red, now)) PushState();
        }
        CheckControlElimination(now);
    }



        private static void MakeSpectator(ScavPlayer pl, Fighter f)
        {
            try { pl.Server_ReviveCharacter(); } catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] revive spectator: " + e.Message); }
            try { if (pl.body != null) pl.body.Heal(); } catch (Exception e) { Plugin.Log.LogWarning("[ProxyWar] heal spectator: " + e.Message); }
            ClearInventory(pl);
            Teleport(pl, LoungeSpawn(40 + _spectatorSeq++));
        }

        

        // ---------------- loadout ----------------
        private static string TeamName(int team) { return team == Blue ? "蓝队·守方 Terra" : team == Red ? "红队·攻方 CIA" : "观战者"; }
        private static string LoadoutName(Fighter f)
        {
            if (f == null || (f.Team != Blue && f.Team != Red)) return "观战";
            if (f.Team == Blue) return f.Lp == 1 ? "LP1 · Terra 突击装备（AS VAL 消音突击步枪）" : "LP2 · Terra 光瞄步枪（AK101SKP 突击步枪）";
            return f.Lp == 1 ? "LP1 · CIA 突击装备（M4CAR 短管卡宾枪）" : "LP2 · CIA 光瞄步枪（M4A1 突击步枪）";
        }
        private static string LoadoutShort(Fighter f)
        {
            if (f == null || (f.Team != Blue && f.Team != Red)) return "观战";
            return f.Team == Blue ? (f.Lp == 1 ? "蓝 LP1 Terra突击 AS VAL" : "蓝 LP2 Terra光瞄 AK101SKP") : (f.Lp == 1 ? "红 LP1 CIA突击 M4CAR" : "红 LP2 CIA光瞄 M4A1");
        }


    private static void HostStartMatch()
    {
        if (Phase != PhaseKind.Lobby) return;
        RefreshRoster();
        int unready = UnreadyLivePlayers();
        if (unready > 0)
        {
            if (!_startPending)
            {
                _startPending = true; _startPendingAt = Time.unscaledTime;
                ScavPlayer lp = ScavPlayer.LocalPlayer;
                if (lp != null) Private((int)lp.playerId.id, "<color=#ffcc66><b>【等待加载】</b></color> 还有 " + unready + " 名玩家正在进入地图。暂时不会发装备；全部加载完成后自动开局。");
                Plugin.Log.LogInfo("[ProxyWar] start pending: waiting for " + unready + " player(s) to finish loading");
            }
            return;
        }
        _startPending = false;
        int blueCount = CountTeam(Blue), redCount = CountTeam(Red);
        if (blueCount + redCount < 1)
        {
            ScavPlayer lp = ScavPlayer.LocalPlayer;
            if (lp != null) Private((int)lp.playerId.id, "【代理战争】当前没有可开局的玩家（蓝 0 / 红 0）。");
            return;
        }
        _singleTeamDebug = blueCount == 0 || redCount == 0;
        // 0.27.10: mode is chosen by host manually. Never auto-select Quick Tdm by player count.
        ResetModeRuntime();
        _mode = _selectedMode;
        _reinforcement = _mode == ProxyMode.QuickTdm;
        _matchEndAt = 0f; _winner = 0; _lastReport = "";
        _nextVitals = 0f; _pendingTp.Clear();
        Phase = PhaseKind.Playing;
        if (_mode == ProxyMode.Control)
        {
            InitControlPoints();
            Plugin.Log.LogInfo("[ProxyWar] control mode start: points=" + _controlPoints.Count + " goal=" + ControlTicketGoal + " reviveCost=" + ControlReviveCost);
        }
        else if (_mode == ProxyMode.Push)
        {
            _nextPushReviveAt = Time.unscaledTime + PushReviveInterval;
        }
        Plugin.Log.LogInfo("[ProxyWar] match start mode=" + _mode + " (" + ModeName(_mode) + ") blue=" + blueCount + " red=" + redCount + " singleTeamDebug=" + _singleTeamDebug);
        Public("<color=#ffcc66><b>【对局开始 · " + ModeName(_mode) + "】</b></color> 蓝队·守方 <color=#66d9ef><b>" + blueCount + "</b></color> 人  vs  红队·攻方 <color=#ff8b7a><b>" + redCount + "</b></color> 人。输入 <color=#66d9ef>HELP</color> 查看指令。");
        switch (_mode)
        {
            case ProxyMode.QuickTdm:
                Public("<color=#ffcc66><b>【快速团竞】</b></color> 失去行动能力或输入 <color=#66d9ef>GG</color> 后立即在己方出生点回满并重发装备；新玩家加入立即自动分队参战。");
                break;
            case ProxyMode.Push:
                Public("<color=#ffcc66><b>【增援推进】</b></color> 每 <b>" + PushReviveInterval.ToString("0") + "</b> 秒自动复活蓝、红各一人（优先最早倒地者）；一方全员失去战斗能力，或有人进入对方出生点房间，另一方落败。");
                break;
            case ProxyMode.Control:
                Public("<color=#ffcc66><b>【控制模式】</b></color> 双方占大型房间攒票：<color=#ff8b7a><b>红队</b></color>每个房间每5秒 <b>+2票</b>，<color=#66d9ef><b>蓝队</b></color> <b>+1票</b>；敌方进入已占房间争夺8秒后重新判定归属。蓝杀红 <b>+4票</b>，红杀蓝 <b>+2票</b>；每 <b>3票</b> 自动复活1人，率先达到 <b>" + ControlTicketGoal + "票</b> 获胜。进入对方出生点会压制该出生点复活5秒。");
                break;
            default:
                Public("<color=#ffcc66><b>【正常对战】</b></color> 一方全员失去行动能力即落败。倒地可等待救援，或输入 <color=#66d9ef>GG</color> 放弃并观战。");
                break;
        }
        if (_singleTeamDebug) Public("【单人调试】当前只有一队，不自动判团灭胜利；可由房主在 F5→代理战争 停止对局或手动判定。");
        int blueSpawnNext = 0, redSpawnNext = 0;
        List<Fighter> started = new List<Fighter>();
        foreach (Fighter f in _fighters.Values.OrderBy(x => x.Id).ToList())
        {
            if (f.Team != Blue && f.Team != Red) continue;
            ScavPlayer pl = PlayerById(f.Id);
            if (pl == null || pl.body == null) continue;
            f.Kills = 0; f.Deaths = 0; f.Damage = 0f; f.LastHitBy = -1;
            f.GivenUp = false; f.Dead = false; f.WasActive = true; f.DownAt = 0f;
            try
            {
                pl.Server_ReviveCharacter(true, false);
                pl.body.Heal(false);
                InitSkills(pl.body);
                ClearInventory(pl);
                List<Item> created = new List<Item>();
                GiveLoadout(pl, f, created);
                bool flag = f.Id == _prevMvpId;
                if (flag)
                {
                    Item scarf = MakeItem("mercscarf", ToV2(pl.body.transform.position), created);
                    if (scarf != null) { pl.body.AutoPickUpItem(scarf); Public("【MVP奖励】" + f.Name + " 上局MVP回归，额外获得 雇佣兵围巾。"); }
                }
                for (int k = 0; k < created.Count; k++)
                {
                    Item ci = created[k];
                    if (ci == null) continue;
                    try { NetObjectRegistry.SafeNewGO(ci.gameObject); }
                    catch (Exception ex) { Plugin.Log.LogWarning("[ProxyWar] SafeNewGO " + ci.id + ": " + ex.Message); }
                }
                Vector2 pos = TeamSpawn(_plan, f.Team == Blue, f.Team == Blue ? blueSpawnNext++ : redSpawnNext++);
                Teleport(pl, pos);
                if (pl.body != null) pl.body.forceWalk = false;
                Plugin.Log.LogInfo("[ProxyWar] spawn " + f.Name + " team=" + f.Team + " lp=" + f.Lp + " pos=" + pos.x.ToString("0.0") + "," + pos.y.ToString("0.0") + " items=" + created.Count + " mvpBonus=" + flag);
                started.Add(f);
            }
            catch (Exception ex2) { Plugin.Log.LogError("[ProxyWar] loadout " + f.Name + ": " + ex2); }
        }
        _blueSpawnNext = blueSpawnNext; _redSpawnNext = redSpawnNext;
        _nextStatePush = 0f;
        PushState();
        // 0.27.12: every mode except the instant-respawn Quick Tdm plays the team entrance music.
        if (_mode != ProxyMode.QuickTdm) { Plugin.Log.LogInfo("[ProxyWar] entrance music requested mode=" + _mode + " started=" + started.Count); StartEntranceMusicForMatch(started); }
        else Plugin.Log.LogInfo("[ProxyWar] entrance music skipped: QuickTdm");
    }


	private static void StartEntranceMusicForMatch(List<Fighter> started)
	{
		try
		{
			List<Fighter> list = (from x in started
				where x.Team == 1
				orderby x.Id
				select x).ToList();
			List<Fighter> list2 = (from x in started
				where x.Team == 2
				orderby x.Id
				select x).ToList();
			if (list.Count > 0)
			{
				Fighter fighter = list[Random.Range(0, list.Count)];
				ScavPlayer val = PlayerById(fighter.Id);
				if ((Object)(object)val != (Object)null && (Object)(object)val.body != (Object)null)
				{
					EntranceMusic.HostPlayForTeam(1, val, fighter.Name);
				}
			}
			if (list2.Count > 0)
			{
				Fighter fighter2 = list2[Random.Range(0, list2.Count)];
				ScavPlayer val2 = PlayerById(fighter2.Id);
				if ((Object)(object)val2 != (Object)null && (Object)(object)val2.body != (Object)null)
				{
					EntranceMusic.HostPlayForTeam(2, val2, fighter2.Name);
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] entrance music: " + ex.Message));
		}
	}

	private static void HostStopAndResetToLobby()
	{
		//IL_0223: Unknown result type (might be due to invalid IL or missing references)
		//IL_0210: Unknown result type (might be due to invalid IL or missing references)
		//IL_0228: Unknown result type (might be due to invalid IL or missing references)
		//IL_0233: Unknown result type (might be due to invalid IL or missing references)
		//IL_0249: Unknown result type (might be due to invalid IL or missing references)
		if (!_active || !Net.IsRunning || !Net.IsServer || _plan == null || (Object)(object)_world == (Object)null || (Object)(object)WorldGeneration.world != (Object)(object)_world)
		{
			return;
		}
		try
		{
			Phase = PhaseKind.Lobby;
			_winner = 0;
			_matchEndAt = 0f;
			_lastReport = "";
			_singleTeamDebug = false;
			ResetModeRuntime();
			_nextVitals = 0f;
			_nextStatePush = 0f;
			_pendingTp.Clear();
			RefreshRoster();
			_startPending = false;
			List<Fighter> list = _fighters.Values.ToList();
			foreach (Fighter item in list)
			{
				if (item.Team != 1 && item.Team != 2)
				{
					item.Team = ((CountTeam(1) <= CountTeam(2)) ? 1 : 2);
				}
				if (!_lpPrefs.TryGetValue(item.Id, out var value))
				{
					value = 1;
				}
				item.Lp = value;
				item.Kills = 0;
				item.Deaths = 0;
				item.Damage = 0f;
				item.LastHitBy = -1;
				item.GivenUp = false;
				item.Dead = false;
				item.WasActive = false;
				item.DownAt = 0f;
				item.Online = true;
			}
			_lobbySeq = 0;
			_spectatorSeq = 0;
			int num = 0;
			foreach (Fighter item2 in list)
			{
				ScavPlayer val = PlayerById(item2.Id);
				if ((Object)(object)val == (Object)null || (Object)(object)val.body == (Object)null)
				{
					continue;
				}
				try
				{
					val.Server_ReviveCharacter(true, false);
					Body body = val.body;
					if ((Object)(object)body != (Object)null)
					{
						body.forceWalk = false;
						if (!body.standing)
						{
							Util.ForceStand(body);
						}
						body.Heal(false);
						InitSkills(body);
					}
					ClearInventory(val);
					Color24 val2 = ((item2.Team == 1) ? new Color24((byte)60, (byte)150, byte.MaxValue) : new Color24(byte.MaxValue, (byte)80, (byte)80));
					val.ApplyNameAndColor(val.playerName, val2);
					Teleport(val, LoungeSpawn(_lobbySeq++));
					num++;
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning((object)("[ProxyWar] host reset " + item2.Name + ": " + ex.Message));
				}
			}
			PushState();
			Plugin.Log.LogInfo((object)("[ProxyWar] HOST reset to lobby: players=" + num + " blue=" + CountTeam(1) + " red=" + CountTeam(2)));
			Public("<color=#ffcc66><b>【房主】</b></color> 对局已停止并重置：全员回观战区，生命/清醒/技能20已初始化，装备清空；随时可输入 <color=#66d9ef>LP1 / LP2</color> 改下次发装偏好。");
		}
		catch (Exception ex2)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] host reset failed: " + ex2.Message));
		}
	}

	private static void HostRebalanceTeams()
	{
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_01bc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0173: Unknown result type (might be due to invalid IL or missing references)
		//IL_0160: Unknown result type (might be due to invalid IL or missing references)
		if (!_active || !Net.IsRunning || !Net.IsServer || Phase != PhaseKind.Lobby)
		{
			return;
		}
		try
		{
			List<ScavPlayer> list = ((IEnumerable<ScavPlayer>)LivePlayers()).OrderBy((Func<ScavPlayer, int>)((ScavPlayer p) =>
			{
				//IL_0001: Unknown result type (might be due to invalid IL or missing references)
				return p.playerId.id;
			})).ToList();
			int num = 0;
			int num2 = 0;
			for (int num3 = 0; num3 < list.Count; num3++)
			{
				ScavPlayer val = list[num3];
				int id = val.playerId.id;
				if (!_fighters.TryGetValue(id, out var value))
				{
					value = new Fighter
					{
						Id = id,
						Name = (val.playerName ?? ("Player" + id))
					};
					_fighters[id] = value;
				}
				if (!_lpPrefs.TryGetValue(id, out var value2))
				{
					value2 = 1;
				}
				value.Team = ((num3 % 2 == 0) ? 1 : 2);
				value.Lp = value2;
				value.Online = true;
				value.Kills = 0;
				value.Deaths = 0;
				value.Damage = 0f;
				value.LastHitBy = -1;
				value.GivenUp = false;
				value.Dead = false;
				value.WasActive = false;
				if (value.Team == 1)
				{
					num++;
				}
				else
				{
					num2++;
				}
				try
				{
					val.ApplyNameAndColor(val.playerName, (value.Team == 1) ? new Color24((byte)60, (byte)150, byte.MaxValue) : new Color24(byte.MaxValue, (byte)80, (byte)80));
				}
				catch
				{
				}
			}
			_lobbySeq = 0;
			_spectatorSeq = 0;
			foreach (ScavPlayer item in list)
			{
				Teleport(item, LoungeSpawn(_lobbySeq++));
			}
			PushState();
			Plugin.Log.LogInfo((object)("[ProxyWar] HOST rebalance teams: blue=" + num + " red=" + num2));
			Public("<color=#ffcc66><b>【房主】</b></color> 已重新均衡分队：蓝 " + num + " 人 / 红 " + num2 + " 人；保留各自已记录的 LP1/LP2 偏好。");
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] host rebalance: " + ex.Message));
		}
	}

	private static void HostSetTeam(int id, int team)
	{
		//IL_00a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		if (!_active || !Net.IsRunning || !Net.IsServer || Phase != PhaseKind.Lobby || (team != 1 && team != 2) || !_fighters.TryGetValue(id, out var value) || value.Team == team)
		{
			return;
		}
		if (!_lpPrefs.TryGetValue(id, out var value2))
		{
			value2 = 1;
		}
		value.Team = team;
		value.Lp = value2;
		try
		{
			ScavPlayer val = PlayerById(id);
			if ((Object)(object)val != (Object)null && (Object)(object)val.body != (Object)null)
			{
				val.ApplyNameAndColor(val.playerName, (team == 1) ? new Color24((byte)60, (byte)150, byte.MaxValue) : new Color24(byte.MaxValue, (byte)80, (byte)80));
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] host set team color: " + ex.Message));
		}
		Public("<color=#ffcc66><b>【房主分队】</b></color> " + value.Name + " → " + TeamName(team) + "（保留已记录的 LP 偏好）。");
		Plugin.Log.LogInfo((object)("[ProxyWar] HOST set team " + value.Name + " id=" + id + " -> " + team));
		PushState();
	}

	private static void HostSendGuideToAll()
	{
		if (!_active || !Net.IsRunning || !Net.IsServer)
		{
			return;
		}
		int num = 0;
		foreach (ScavPlayer item in LivePlayers())
		{
			if (!((Object)(object)item == (Object)null) && !((Object)(object)item.body == (Object)null))
			{
				SendGuide(item);
				num++;
			}
		}
		Plugin.Log.LogInfo((object)("[ProxyWar] HOST resent guide to " + num + " players"));
	}

	private static void HostHealAndResetSkills()
	{
		if (!_active || !Net.IsRunning || !Net.IsServer || _plan == null)
		{
			return;
		}
		int num = 0;
		foreach (Fighter item in _fighters.Values.ToList())
		{
			if ((item.Team != 1 && item.Team != 2) || item.GivenUp || item.Dead)
			{
				continue;
			}
			ScavPlayer val = PlayerById(item.Id);
			if (!((Object)(object)val == (Object)null) && !((Object)(object)val.body == (Object)null))
			{
				try
				{
					val.body.Heal(false);
					InitSkills(val.body);
					num++;
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning((object)("[ProxyWar] host heal " + item.Name + ": " + ex.Message));
				}
			}
		}
		PushState();
		Plugin.Log.LogInfo((object)("[ProxyWar] HOST heal+skills reset: players=" + num));
		Public("<color=#ffcc66><b>【房主】</b></color> 已为 " + num + " 名可行动玩家回满生命/状态（含饮水/饱食），并把 STR/RES/INT 重置为 20。");
	}

	private static void HostForceWin(int team)
	{
		if (Phase == PhaseKind.Playing && (team == 1 || team == 2))
		{
			Plugin.Log.LogInfo((object)("[ProxyWar] HOST force win team=" + team));
			EndMatch(team, "房主手动判定");
		}
	}

	private static Item MakeItem(string id, Vector2 pos, List<Item> created)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			GameObject val = Utils.Create(id, pos, 0f);
			if ((Object)(object)val == (Object)null)
			{
				Plugin.Log.LogWarning((object)("[ProxyWar] missing prefab: " + id));
				return null;
			}
			Item component = val.GetComponent<Item>();
			if ((Object)(object)component == (Object)null)
			{
				Plugin.Log.LogWarning((object)("[ProxyWar] prefab has no Item: " + id));
				Object.Destroy((Object)(object)val);
				return null;
			}
			created?.Add(component);
			return component;
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] create " + id + ": " + ex.Message));
			return null;
		}
	}

	private static void ClearInventory(ScavPlayer pl)
	{
		if ((Object)(object)pl == (Object)null || (Object)(object)pl.body == (Object)null)
		{
			return;
		}
		List<Item> list = (from x in ((Component)pl.body).GetComponentsInChildren<Item>(true)
			where (Object)(object)x != (Object)null
			select x).ToList();
		try
		{
			pl.Server_DropAllInventory();
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] drop inventory: " + ex.Message));
		}
		for (int num = 0; num < list.Count; num++)
		{
			try
			{
				if ((Object)(object)list[num] != (Object)null)
				{
					Object.Destroy((Object)(object)((Component)list[num]).gameObject);
				}
			}
			catch
			{
			}
		}
		try
		{
			TrackerGunScript[] array = Object.FindObjectsOfType<TrackerGunScript>(true);
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				if ((Object)(object)array[num2] != (Object)null && (Object)(object)array[num2].body == (Object)(object)pl.body)
				{
					Object.Destroy((Object)(object)((Component)array[num2]).gameObject);
				}
			}
		}
		catch
		{
		}
	}

	private static void GiveLoadout(ScavPlayer pl, Fighter f, List<Item> created)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_05f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_03a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_02df: Unknown result type (might be due to invalid IL or missing references)
		//IL_0636: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a40: Unknown result type (might be due to invalid IL or missing references)
		//IL_018e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0584: Unknown result type (might be due to invalid IL or missing references)
		//IL_0467: Unknown result type (might be due to invalid IL or missing references)
		//IL_045b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0460: Unknown result type (might be due to invalid IL or missing references)
		//IL_07f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_07fe: Unknown result type (might be due to invalid IL or missing references)
		//IL_0807: Unknown result type (might be due to invalid IL or missing references)
		//IL_080e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0815: Unknown result type (might be due to invalid IL or missing references)
		//IL_081c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0967: Unknown result type (might be due to invalid IL or missing references)
		//IL_096c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0993: Unknown result type (might be due to invalid IL or missing references)
		//IL_0998: Unknown result type (might be due to invalid IL or missing references)
		//IL_09c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_09c9: Unknown result type (might be due to invalid IL or missing references)
		Body body = pl.body;
		Vector2 val = ToV2(((Component)body).transform.position);
		string[] array = new string[6] { "tachelmet", "platecarrier", "blackpack", "liner_full", "tacticalboots", "earmuffs" };
		for (int i = 0; i < array.Length; i++)
		{
			Item val2 = MakeItem(array[i], val, created);
			if (!((Object)(object)val2 == (Object)null))
			{
				try
				{
					body.WearWearable(val2);
				}
				catch (Exception ex)
				{
					Plugin.Log.LogWarning((object)("[ProxyWar] wear " + array[i] + ": " + ex.Message));
				}
			}
		}
		if (f.Lp == 1)
		{
			Item val3 = MakeItem("bellyarmor", val, created);
			if ((Object)(object)val3 != (Object)null)
			{
				try
				{
					body.WearWearable(val3);
				}
				catch (Exception ex2)
				{
					Plugin.Log.LogWarning((object)("[ProxyWar] wear bellyarmor: " + ex2.Message));
				}
			}
		}
		Item wearable = body.GetWearable("platecarrier");
		Item wearable2 = body.GetWearable("blackpack");
		Container val4 = (((Object)(object)wearable == (Object)null) ? null : ((Component)wearable).GetComponent<Container>());
		Container val5 = (((Object)(object)wearable2 == (Object)null) ? null : ((Component)wearable2).GetComponent<Container>());
		if ((Object)(object)val4 == (Object)null)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] missing platecarrier container for " + f.Name));
		}
		if ((Object)(object)val5 == (Object)null)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] missing blackpack container for " + f.Name));
		}
		Item val6 = MakeItem("belt", val, created);
		if ((Object)(object)val6 != (Object)null)
		{
			try
			{
				body.WearWearable(val6);
			}
			catch (Exception ex3)
			{
				Plugin.Log.LogWarning((object)("[ProxyWar] wear belt: " + ex3.Message));
			}
			Container val7 = ((Component)val6).GetComponent<Container>();
			if ((Object)(object)val7 == (Object)null)
			{
				val7 = ((Component)val6).gameObject.AddComponent<Container>();
			}
			if ((Object)(object)val7 != (Object)null)
			{
				val7.maxWeight = Mathf.Max(val7.maxWeight, 10f);
				val7.maxWeightPerItem = Mathf.Max(val7.maxWeightPerItem, 4f);
				val7.itemsVisible = false;
				AddToContainerAt("flimsyknife", val7, val6, created);
				if (f.Lp == 1)
				{
					AddToContainerAt("plasmacutter", val7, val6, created);
				}
			}
		}
		if (f.Team == 1 && f.Lp == 1)
		{
			AddToContainerAt("tourniquet", val5, wearable2, created);
			AddToContainerAt("painkillers", val5, wearable2, created);
			AddToContainerAt("sterilizedbandage", val5, wearable2, created);
			AddToContainerAt("combatpen", val5, wearable2, created);
			Item val8 = MakeItem("turbulentcrystalshard", val, created);
			if ((Object)(object)val8 != (Object)null)
			{
				SuperItem.Restore(val8, lockDur: true, noGrav: false);
				PutOnPerson(body, val8);
			}
			Item val9 = MakeItem("oxygencrystalshard", val, created);
			if ((Object)(object)val9 != (Object)null)
			{
				SuperItem.Restore(val9, lockDur: true, noGrav: false);
				PutOnPerson(body, val9);
			}
		}
		else if (f.Team == 1 && f.Lp == 2)
		{
			AddToContainerAt("tourniquet", val5, wearable2, created);
			AddToContainerAt("tourniquet", val5, wearable2, created);
			AddToContainerAt("painkillers", val5, wearable2, created);
			AddToContainerAt("painkillers", val5, wearable2, created);
			AddToContainerAt("sterilizedbandage", val5, wearable2, created);
			AddToContainerAt("sterilizedbandage", val5, wearable2, created);
			AddToContainerAt("lrd", val5, wearable2, created);
			AddToContainerAt("bloodbag", val5, wearable2, created);
			Item val10 = MakeItem("autozoomgoggles", val, created);
			if ((Object)(object)val10 != (Object)null)
			{
				try
				{
					body.WearWearable(val10);
				}
				catch (Exception ex4)
				{
					Plugin.Log.LogWarning((object)("[ProxyWar] goggles: " + ex4.Message));
				}
			}
		}
		else if (f.Team == 2 && f.Lp == 1)
		{
			AddToContainerAt("tourniquet", val5, wearable2, created);
			AddToContainerAt("morphine", val5, wearable2, created);
			AddToContainerAt("sterilizedbandage", val5, wearable2, created);
			AddToContainerAt("combatpen", val5, wearable2, created);
			Item val11 = MakeItem("syringe", ((Object)(object)val5 == (Object)null) ? val : ToV2(((Component)val5).transform.position), created);
			if ((Object)(object)val11 != (Object)null)
			{
				WaterContainerItem component = ((Component)val11).GetComponent<WaterContainerItem>();
				if ((Object)(object)component != (Object)null)
				{
					try
					{
						component.DrainAll();
						component.AddLiquid("highgradestimulant", 100f);
					}
					catch (Exception ex5)
					{
						Plugin.Log.LogWarning((object)("[ProxyWar] syringe fill: " + ex5.Message));
					}
				}
				AttachToContainer(val11, val5, wearable2);
			}
			AddToContainerAt("dynamite", val5, wearable2, created);
		}
		else if (f.Team == 2 && f.Lp == 2)
		{
			AddToContainerAt("tourniquet", val5, wearable2, created);
			AddToContainerAt("tourniquet", val5, wearable2, created);
			AddToContainerAt("morphine", val5, wearable2, created);
			AddToContainerAt("morphine", val5, wearable2, created);
			AddToContainerAt("sterilizedbandage", val5, wearable2, created);
			AddToContainerAt("sterilizedbandage", val5, wearable2, created);
			AddToContainerAt("lrd", val5, wearable2, created);
			AddToContainerAt("bloodbag", val5, wearable2, created);
			Item val12 = MakeItem("autozoomgoggles", val, created);
			if ((Object)(object)val12 != (Object)null)
			{
				try
				{
					body.WearWearable(val12);
				}
				catch (Exception ex6)
				{
					Plugin.Log.LogWarning((object)("[ProxyWar] goggles: " + ex6.Message));
				}
			}
		}
		string text;
		if (f.Team != 1)
		{
			text = ((f.Lp == 1) ? "m4car" : "m4a1");
		}
		else
		{
			text = ((f.Lp == 1) ? "as_val" : "ak101skp");
		}
		Item val13 = MakeItem(text, val, created);
		if ((Object)(object)val13 != (Object)null)
		{
			GunScript component2 = ((Component)val13).GetComponent<GunScript>();
			if ((Object)(object)component2 != (Object)null)
			{
				component2.hasMag = true;
				component2.roundsInMag = 30;
				component2.roundInChamber = GunScript.RoundInChamber.Round;
				component2.racked = false;
				component2.safe = false;
			}
			int num = body.handSlot;
			if (num < 0 || num >= body.slots.Length)
			{
				num = body.FirstEmptySlot().GetValueOrDefault();
			}
			body.PickUpItem(val13, num, true);
			if ((Object)(object)((Component)val13).transform.parent == (Object)null)
			{
				InventorySlot val14 = ((num >= 0 && num < body.slots.Length) ? body.slots[num] : null);
				Plugin.Log.LogWarning((object)("[ProxyWar] pickup failed " + text + " player=" + f.Name + " gunSlot=" + num + " handSlot=" + body.handSlot + " isHand=" + ((Object)(object)val14 != (Object)null && val14.isHand) + " canPickUp=" + ((Object)(object)val14 != (Object)null && val14.canPickUp) + " slotOccupied=" + body.HoldingItem(num) + " holdingThis=" + body.HoldingItem(val13) + " onlyHold=" + val13.Stats.onlyHoldInHands));
			}
			try
			{
				if (GunGearPack.TryGetHeldOffset(text, out var offset))
				{
					Transform parent = ((Component)val13).transform.parent;
					InventorySlot val15 = (((Object)(object)parent == (Object)null) ? null : ((Component)parent).GetComponent<InventorySlot>());
					Vector3 localPosition = ((Component)val13).transform.localPosition;
					((Component)val13).transform.localPosition = new Vector3(offset.x, offset.y, localPosition.z);
					Plugin.Log.LogInfo((object)("[ProxyWar] grip " + text + " player=" + f.Name + " parent=" + (((Object)(object)parent == (Object)null) ? "null" : ((Object)parent).name) + " slot=" + (((Object)(object)val15 == (Object)null) ? (-1) : val15.slot) + " handSlot=" + body.handSlot + " isHand=" + ((Object)(object)val15 != (Object)null && val15.isHand) + " before=(" + localPosition.x.ToString("0.00") + "," + localPosition.y.ToString("0.00") + ") set=(" + offset.x.ToString("0.00") + "," + offset.y.ToString("0.00") + ") applied=(" + ((Component)val13).transform.localPosition.x.ToString("0.00") + "," + ((Component)val13).transform.localPosition.y.ToString("0.00") + ") parentLossy=" + (((Object)(object)parent == (Object)null) ? "null" : parent.lossyScale.x.ToString("0.00")) + " parentScaleXYZ=" + (((Object)(object)parent == (Object)null) ? "null" : (parent.lossyScale.x.ToString("0.000") + "," + parent.lossyScale.y.ToString("0.000") + "," + parent.lossyScale.z.ToString("0.000"))) + " parentEuler=" + (((Object)(object)parent == (Object)null) ? "null" : parent.eulerAngles.z.ToString("0.0")) + " world=" + (((Object)(object)val13 == (Object)null) ? "null" : ((Component)val13).transform.position.x.ToString("0.00") + "," + ((Component)val13).transform.position.y.ToString("0.00"))));
				}
			}
			catch (Exception ex7)
			{
				Plugin.Log.LogWarning((object)("[ProxyWar] grip offset apply: " + ex7.Message));
			}
		}
		int num2;
		if (f.Team != 1)
		{
			num2 = ((f.Lp == 1) ? 4 : 8);
		}
		else
		{
			num2 = ((f.Lp == 1) ? 4 : 8);
		}
		for (int j = 0; j < num2; j++)
		{
			Item val16 = MakeItem("riflemagazine", val, created);
			if (!((Object)(object)val16 == (Object)null))
			{
				AmmoScript component3 = ((Component)val16).GetComponent<AmmoScript>();
				if ((Object)(object)component3 != (Object)null)
				{
					component3.rounds = 30;
				}
				AttachToContainer(val16, val4, wearable);
			}
		}
		string text2 = string.Join(", ", from x in created
			where (Object)(object)x != (Object)null
			group x by x.id into g
			orderby g.Key
			select g.Key + "x" + g.Count());
		Plugin.Log.LogInfo((object)("[ProxyWar] loadout " + f.Name + " " + LoadoutShort(f) + " created=" + created.Count + " spareMags=" + num2 + " items=[" + text2 + "]"));
	}

	private static void PutOnPerson(Body body, Item item)
	{
		if ((Object)(object)body == (Object)null || (Object)(object)item == (Object)null)
		{
			return;
		}
		try
		{
			for (int i = 0; i < body.slots.Length; i++)
			{
				InventorySlot val = body.slots[i];
				if (i != body.handSlot && !((Object)(object)val == (Object)null) && !val.isHand && val.canPickUp && !body.HoldingItem(i))
				{
					body.PickUpItem(item, i, true);
					if ((Object)(object)((Component)item).transform.parent == (Object)(object)((Component)val).transform)
					{
						return;
					}
				}
			}
			Plugin.Log.LogWarning((object)("[ProxyWar] PutOnPerson: no free non-hand carried slot for " + item.id));
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] put carried item: " + ex.Message));
		}
	}

	private static Item AddToContainerAt(string id, Container cont, Item holder, List<Item> created)
	{
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		if ((Object)(object)cont == (Object)null || (Object)(object)holder == (Object)null)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] container missing for " + id));
			return null;
		}
		Item val = MakeItem(id, ToV2(((Component)cont).transform.position), created);
		if ((Object)(object)val == (Object)null)
		{
			return null;
		}
		AttachToContainer(val, cont, holder);
		return val;
	}

	private static void AttachToContainer(Item child, Container cont, Item holder)
	{
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Unknown result type (might be due to invalid IL or missing references)
		if ((Object)(object)child == (Object)null)
		{
			return;
		}
		if ((Object)(object)cont == (Object)null)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] no container to attach " + child.id));
			return;
		}
		bool flag = false;
		try
		{
			if (cont.CanHoldItem(child) && Vector2.Distance(ToV2(((Component)child).transform.position), ToV2(((Component)cont).transform.position)) < 10f)
			{
				cont.LoadItem(child);
				flag = (Object)(object)((Component)child).transform.parent == (Object)(object)((Component)cont).transform;
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] LoadItem " + child.id + ": " + ex.Message));
		}
		if (!flag)
		{
			try
			{
				ForceAttach(child, cont);
				flag = (Object)(object)((Component)child).transform.parent == (Object)(object)((Component)cont).transform;
			}
			catch (Exception ex2)
			{
				Plugin.Log.LogWarning((object)("[ProxyWar] force attach " + child.id + ": " + ex2.Message));
			}
		}
		if (!flag)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] attach failed " + child.id + " into " + (((Object)(object)holder == (Object)null) ? "?" : holder.id)));
		}
	}

	private static void ForceAttach(Item child, Container cont)
	{
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Unknown result type (might be due to invalid IL or missing references)
		((Component)child).transform.SetParent(((Component)cont).transform);
		if ((Object)(object)child.rb != (Object)null)
		{
			child.rb.simulated = false;
		}
		((Component)child).transform.position = ((Component)cont).transform.position;
		SpriteRenderer component = ((Component)child).GetComponent<SpriteRenderer>();
		if ((Object)(object)component != (Object)null)
		{
			((Renderer)component).enabled = cont.itemsVisible;
		}
		if (cont.itemsVisible)
		{
			if ((Object)(object)component != (Object)null)
			{
				SpriteRenderer component2 = ((Component)cont).GetComponent<SpriteRenderer>();
				if ((Object)(object)component2 != (Object)null)
				{
					((Renderer)component).sortingOrder = ((Renderer)component2).sortingOrder;
				}
			}
			((Component)child).transform.localEulerAngles = new Vector3(0f, 0f, 180f);
		}
		Wearable component3 = ((Component)child).GetComponent<Wearable>();
		if ((Object)(object)component3 != (Object)null)
		{
			component3.ClearSprites();
		}
		Container.UpdateItemLight(((Component)child).gameObject, !cont.itemsVisible);
	}

	private static void EndMatch(int winnerTeam, string note)
	{
		if (Phase != PhaseKind.Playing)
		{
			return;
		}
		_winner = winnerTeam;
		Phase = PhaseKind.Ending;
		_matchEndAt = Time.unscaledTime + 5f;
		Fighter fighter = null;
		double num = double.NegativeInfinity;
		foreach (Fighter item in from x in _fighters.Values
			where x.Team == 1 || x.Team == 2
			orderby x.Id
			select x)
		{
			double num2 = (double)item.Damage + (double)item.Kills * 250.0;
			if (num2 > num)
			{
				num = num2;
				fighter = item;
			}
		}
		_lastMvpName = ((fighter == null) ? "无" : fighter.Name);
		if (fighter != null)
		{
			_prevMvpId = fighter.Id;
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("==========  Proxy War 对局结束  ==========");
		stringBuilder.AppendLine("胜方：" + TeamName(winnerTeam) + (string.IsNullOrEmpty(note) ? "" : ("（" + note + "）")));
		if (fighter != null)
		{
			stringBuilder.AppendLine("MVP：" + fighter.Name + "  —  击倒 " + fighter.Kills + " / 伤害 " + fighter.Damage.ToString("0.0") + "  （评分=伤害+击倒×250）");
		}
		foreach (Fighter item2 in from x in _fighters.Values
			where x.Team == 1 || x.Team == 2
			orderby x.Team, (double)x.Damage + (double)x.Kills * 250.0 descending
			select x)
		{
			string text;
			if (item2.Online)
			{
				if (item2.GivenUp)
				{
					text = "GG观战";
				}
				else if (item2.Dead)
				{
					text = "阵亡";
				}
				else
				{
					text = (item2.WasActive ? "存活" : "失能");
				}
			}
			else
			{
				text = "已离线";
			}
			stringBuilder.AppendLine(TeamName(item2.Team) + " | " + item2.Name + " | " + LoadoutShort(item2) + " | 击倒 " + item2.Kills + " | 倒地/放弃 " + item2.Deaths + " | 伤害 " + item2.Damage.ToString("0.0") + " | " + text);
		}
		stringBuilder.AppendLine("5 秒后返回主菜单；重新载入随机地图即可再开一局。上局 MVP 若还在，下局额外发 雇佣兵围巾。");
		_lastReport = stringBuilder.ToString();
		try
		{
			Chat.Server_ChatAnnouncement("代理战争", "", _lastReport, (IReadOnlyList<knetid>)null);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] report chat: " + ex.Message));
		}
		Plugin.Log.LogInfo((object)("[ProxyWar] END winner=" + winnerTeam + " mvp=" + _lastMvpName + " session=" + ((winnerTeam == 1) ? "Blue" : "Red") + " report:\n" + _lastReport));
		Public("<color=#ffcc66><b>【对局结束】</b></color> 胜方 " + TeamName(winnerTeam) + "，<b>MVP</b> " + _lastMvpName + "。5 秒后返回主菜单。");
		PushState();
	}

	private static void ReturnAllToMainMenu()
	{
		try
		{
			if (!((Object)(object)PlayerCamera.main == (Object)null))
			{
				Public("返回主菜单——重新载入随机地图后，代理战争会自动开始下一局大厅。");
				_active = false;
				Phase = PhaseKind.Inactive;
				_clientState = null;
				_fighters.Clear();
				_guided.Clear();
				_plan = null;
				_world = null;
				ResetModeRuntime();
				_pendingTp.Clear();
				PlayerCamera.main.ToMainMenu();
				_startPending = false;
			}
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] return to main menu: " + ex.Message));
		}
	}

	private static void PushState()
	{
		if (!Net.IsRunning || !Net.IsServer)
		{
			return;
		}
		try
		{
			MultiplayerBridge.Broadcast("cusp.proxy.state", (object)BuildState(), false, true);
		}
		catch (Exception ex)
		{
			if (_stateLogs++ < 4)
			{
				Plugin.Log.LogWarning((object)("[ProxyWar] state broadcast: " + ex.Message));
			}
		}
	}

	private static JObject BuildState()
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Expected Obj, but got Unknown
		//IL_00a3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a9: Expected Obj, but got Unknown
		//IL_00df: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e5: Expected Obj, but got Unknown
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0153: Expected Obj, but got Unknown
		//IL_02de: Unknown result type (might be due to invalid IL or missing references)
		JObject val = new JObject();
		val["phase"] = JToken.FromObject((int)Phase);
		val["winner"] = JToken.FromObject(_winner);
		val["countdown"] = JToken.FromObject((Phase == PhaseKind.Ending) ? Mathf.Max(0f, _matchEndAt - Time.unscaledTime) : 0f);
		val["report"] = JToken.FromObject(_lastReport);
		val["mvp"] = JToken.FromObject(_lastMvpName);
		val["reinforcement"] = JToken.FromObject(_reinforcement);
		val["mode"] = JToken.FromObject((int)_mode);
		val["selectedMode"] = JToken.FromObject((int)_selectedMode);
		val["modeName"] = JToken.FromObject(ModeName(Phase == PhaseKind.Lobby ? _selectedMode : _mode));
		val["blueTickets"] = JToken.FromObject(_blueTickets);
		val["redTickets"] = JToken.FromObject(_redTickets);
		val["ticketGoal"] = JToken.FromObject(ControlTicketGoal);
		val["nextPushRevive"] = JToken.FromObject(_mode == ProxyMode.Push ? Mathf.Max(0f, _nextPushReviveAt - Time.unscaledTime) : 0f);
		val["nextControlTick"] = JToken.FromObject(_mode == ProxyMode.Control ? Mathf.Max(0f, _nextControlTick - Time.unscaledTime) : 0f);
		val["blueSuppressed"] = JToken.FromObject(Time.unscaledTime < _blueSpawnSuppressUntil);
		val["redSuppressed"] = JToken.FromObject(Time.unscaledTime < _redSpawnSuppressUntil);
		JArray cpoints = new JArray();
		foreach (ControlPoint cp in _controlPoints.Values)
		{
			RoomInfo crm = FindRoomById(cp.RoomId);
			JObject cj = new JObject();
			cj["room"] = JToken.FromObject(crm == null ? ("#" + cp.RoomId) : crm.Name);
			cj["owner"] = JToken.FromObject(cp.Owner);
			cj["contested"] = JToken.FromObject(Mathf.Max(0f, cp.ContestedUntil - Time.unscaledTime));
			cpoints.Add((JToken)(object)cj);
		}
		val["controlPoints"] = (JToken)(object)cpoints;
		JObject val2 = new JObject();
		val2["hunger"] = JToken.FromObject(100f);
		val2["thirst"] = JToken.FromObject(100f);
		val["vitals"] = (JToken)(object)val2;
		JArray val3 = new JArray();
		foreach (Fighter item in from x in _fighters.Values
			orderby x.Team, x.Id
			select x)
		{
			JObject val4 = new JObject();
			val4["id"] = JToken.FromObject(item.Id);
			val4["name"] = JToken.FromObject(item.Name);
			val4["team"] = JToken.FromObject(item.Team);
			val4["lp"] = JToken.FromObject(item.Lp);
			val4["kills"] = JToken.FromObject(item.Kills);
			val4["deaths"] = JToken.FromObject(item.Deaths);
			val4["damage"] = JToken.FromObject(item.Damage);
			val4["online"] = JToken.FromObject(item.Online);
			string text = "等待开始";
			if (Phase == PhaseKind.Playing || Phase == PhaseKind.Ending)
			{
				if (item.Online)
				{
					if (item.GivenUp)
					{
						text = "GG观战";
					}
					else if (item.Dead)
					{
						text = "阵亡观战";
					}
					else
					{
						text = (item.WasActive ? "作战" : "失能");
					}
				}
				else
				{
					text = "离线";
				}
			}
			val4["status"] = JToken.FromObject(text);
			val4["loadout"] = JToken.FromObject(LoadoutShort(item));
			val3.Add((JToken)(object)val4);
		}
		val["players"] = (JToken)(object)val3;
		int num = -1;
		try
		{
			if ((Object)(object)ScavPlayer.LocalPlayer != (Object)null)
			{
				num = ScavPlayer.LocalPlayer.playerId.id;
			}
		}
		catch
		{
		}
		val["me"] = JToken.FromObject(num);
		return val;
	}

	private static void OnState(JToken token)
	{
		try
		{
			if (token == null || !Util.IsInWorld())
			{
				return;
			}
			JObject val = (JObject)(object)((token is JObject) ? token : null);
			if (val == null)
			{
				return;
			}
			int valueOrDefault = ((JToken)val).Value<int?>((object)"phase").GetValueOrDefault();
			if (valueOrDefault <= 0)
			{
				return;
			}
			Phase = (PhaseKind)valueOrDefault;
			_clientState = val;
			_active = true;
			try
			{
				if ((Object)(object)ScavPlayer.LocalPlayer != (Object)null && (Object)(object)ScavPlayer.LocalPlayer.body != (Object)null)
				{
					Body body = ScavPlayer.LocalPlayer.body;
					if (body.hunger < 100f)
					{
						body.hunger = 100f;
					}
					if (body.thirst < 100f)
					{
						body.thirst = 100f;
					}
				}
			}
			catch
			{
			}
			DisarmTutorialOnce();
		}
		catch (Exception ex)
		{
			if (_stateLogs++ < 4)
			{
				Plugin.Log.LogWarning((object)("[ProxyWar] OnState: " + ex.Message));
			}
		}
	}

	private static void Public(string msg)
	{
		try
		{
			Chat.Server_ChatAnnouncement("代理战争", "", msg, (IReadOnlyList<knetid>)null);
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] public chat: " + ex.Message));
		}
	}

	private static void Private(int id, string msg)
	{
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			Chat.Server_ChatAnnouncement("代理战争", "", msg, (IReadOnlyList<knetid>)new List<knetid>
			{
				new knetid((ushort)id)
			});
		}
		catch (Exception ex)
		{
			Plugin.Log.LogWarning((object)("[ProxyWar] private chat: " + ex.Message));
		}
	}

    private static void SendGuide(ScavPlayer pl)
    {
        if (pl == null) return;
        Private(pl.playerId.id, "<color=#ffcc66><b>【Proxy War 指令】</b></color> 聊天输入 <color=#66d9ef><b>LP1 / LP2</b></color>（LD1/LD2 同义）选装备，<b>任何时候都能输</b>，只记录发装偏好；实际发装只在正常模式开局、或所选模式的对应复活时。输入 <color=#66d9ef>HELP</color> 重看；对局中输入 <color=#ff8b7a>GG</color> 放弃本次行动。房主用 START 或 F5→代理战争 选模式并开始。");
    }

	private static void MakeStyles()
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Expected Obj, but got Unknown
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0049: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Expected Obj, but got Unknown
		//IL_005f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0064: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_007f: Expected Obj, but got Unknown
		if (_title == null)
		{
			_title = new GUIStyle(GUI.skin.label)
			{
				fontSize = 18,
				fontStyle = (FontStyle)1,
				wordWrap = true
			};
			_sub = new GUIStyle(GUI.skin.label)
			{
				fontSize = 12,
				wordWrap = true
			};
			_row = new GUIStyle(GUI.skin.label)
			{
				fontSize = 13,
				wordWrap = true,
				richText = true
			};
		}
	}

    private static string ModeRulesText(ProxyMode m)
    {
        switch (m)
        {
            case ProxyMode.QuickTdm: return "<color=#ffcc66><b>快速团竞</b></color>：失能/GG 立即在己方出生点回满并重发装备；新玩家自动分队参战；不会因团灭自动结束，房主可手动判胜。";
            case ProxyMode.Push: return "<color=#ffcc66><b>增援推进</b></color>：每 " + PushReviveInterval.ToString("0") + " 秒自动复活蓝、红各 1 人（优先最早倒地）；一方全员失去战斗能力，或有人进入对方出生点即获胜。";
            case ProxyMode.Control: return "<color=#ffcc66><b>控制模式</b></color>：占大型房攒票（红每房/5秒 +2，蓝 +1）；敌入已占房争夺 8 秒后重判归属；蓝杀红 +4票，红杀蓝 +2票；每 3票自动复活1人；先到 60票胜。未满复活票且被压制时团灭即败。进对方出生点压制其复活 5 秒。";
            default: return "<color=#ffcc66><b>正常对战</b></color>：大厅分队 → 房主发装 → 回各自出生点。一方全员失去行动能力即败；倒地可等救援或 GG；结算 5 秒后回主菜单。";
        }
    }

    public static void DrawTab()
    {
        try
        {
            MakeStyles();
            ModUI.SubTitle("代理战争  ·  PROXY WAR  /  房主控制台");
            if (!Net.IsRunning || !Net.IsServer)
            {
                GUILayout.Label("此页仅房主(Host)可用。原版 Together 客机不用装本 MOD：进图后在聊天框输入 LP1 / LP2 / HELP / GG 即可。", _sub, Array.Empty<GUILayoutOption>());
                return;
            }
            if (RandomRoomsPlugin.Instance != null)
            {
                if (ModUI.PrimaryButton("◈  随机生成地图并进入  ·  ProxyWar 独立入口", GUILayout.Height(38f)))
                    RandomRoomsPlugin.Instance.RequestFromProxyWarTab();
            }
            if (!_active || Phase == PhaseKind.Inactive)
            {
                ModUI.Caption("等待新地图：点上面的独立入口，或在 F5 → 随机地图 生成正式地图后，本页会自动变成房主控制台。");
                return;
            }
            GUILayout.Space(8);
            ModUI.SectionTitle("对局状态");
            GUILayout.Label("<color=#9bb7c1>阶段</color>  <b>" + PhaseText(Phase) + "</b>    <color=#9bb7c1>Seed</color>  " + ((_plan == null) ? -1 : _plan.Seed) + "    <color=#9bb7c1>上局 MVP</color>  " + (string.IsNullOrEmpty(_lastMvpName) ? "暂无" : _lastMvpName), _row, Array.Empty<GUILayoutOption>());

            if (Phase == PhaseKind.Lobby)
            {
                GUILayout.Label("<color=#9bb7c1>大厅 · 观战区</color>  <b>" + RosterTeamLine() + "</b>    玩家聊天 LP1 / LP2（LD1 / LD2 / LD 即快捷写法）选装，默认 LP1。", _row, Array.Empty<GUILayoutOption>());
                GUILayout.Space(4);
                GUILayout.Label("选择本局玩法（房主手动切换）", _sub, Array.Empty<GUILayoutOption>());
                GUILayout.BeginHorizontal();
                if (_selectedMode == ProxyMode.Normal) { if (ModUI.PrimaryButton("● 正常对战", GUILayout.Height(32f))) SetSelectedMode(ProxyMode.Normal); } else { if (ModUI.SecondaryButton("正常对战", GUILayout.Height(32f))) SetSelectedMode(ProxyMode.Normal); }
                if (_selectedMode == ProxyMode.QuickTdm) { if (ModUI.PrimaryButton("● 快速团竞", GUILayout.Height(32f))) SetSelectedMode(ProxyMode.QuickTdm); } else { if (ModUI.SecondaryButton("快速团竞", GUILayout.Height(32f))) SetSelectedMode(ProxyMode.QuickTdm); }
                if (_selectedMode == ProxyMode.Push) { if (ModUI.PrimaryButton("● 增援推进", GUILayout.Height(32f))) SetSelectedMode(ProxyMode.Push); } else { if (ModUI.SecondaryButton("增援推进", GUILayout.Height(32f))) SetSelectedMode(ProxyMode.Push); }
                if (_selectedMode == ProxyMode.Control) { if (ModUI.PrimaryButton("● 控制模式", GUILayout.Height(32f))) SetSelectedMode(ProxyMode.Control); } else { if (ModUI.SecondaryButton("控制模式", GUILayout.Height(32f))) SetSelectedMode(ProxyMode.Control); }
                GUILayout.EndHorizontal();
                GUILayout.Label("<color=#67ddea>当前选择 · <b>" + ModeName(_selectedMode) + "</b></color>\n" + ModeRulesText(_selectedMode), _row, Array.Empty<GUILayoutOption>());
                if (ModUI.PrimaryButton("▶  开始对局：" + ModeName(_selectedMode) + "（按当前分队 / 偏好发装）", GUILayout.Height(38f))) HostStartMatch();
            }
            else if (Phase == PhaseKind.Playing)
            {
                GUILayout.Label(ModeRulesText(_mode), _row, Array.Empty<GUILayoutOption>());
                if (_mode == ProxyMode.Push)
                    GUILayout.Label("下一轮自动复活倒计时：<color=#ffd166><b>" + Mathf.Max(0f, _nextPushReviveAt - Time.unscaledTime).ToString("0.0") + " 秒</b></color>（每队优先复活最早倒地者）", _row, Array.Empty<GUILayoutOption>());
                if (_mode == ProxyMode.Control)
                {
                    float now = Time.unscaledTime;
                    GUILayout.Space(5);
                    GUILayout.Label("<size=18><color=#66d9ff><b>蓝票 " + _blueTickets + "</b></color></size>  /  <size=18><color=#ff8b7a><b>红票 " + _redTickets + "</b></color></size>    目标 " + ControlTicketGoal + "    下次产票 " + Mathf.Max(0f, _nextControlTick - now).ToString("0.0") + "s", _row, Array.Empty<GUILayoutOption>());
                    GUILayout.Label("蓝出生点：" + (now < _blueSpawnSuppressUntil ? "<color=#ff8b7a><b>被压制 " + (_blueSpawnSuppressUntil - now).ToString("0.0") + "s</b></color>" : "正常复活") + "    红出生点：" + (now < _redSpawnSuppressUntil ? "<color=#66d9ff><b>被压制 " + (_redSpawnSuppressUntil - now).ToString("0.0") + "s</b></color>" : "正常复活"), _row, Array.Empty<GUILayoutOption>());
                    foreach (ControlPoint cp in _controlPoints.Values)
                    {
                        RoomInfo rm = FindRoomById(cp.RoomId); if (rm == null) continue;
                        string ow = cp.Owner == Blue ? "<color=#66d9ff><b>蓝</b></color>" : cp.Owner == Red ? "<color=#ff8b7a><b>红</b></color>" : "无主";
                        string state = cp.ContestedUntil > now ? "<color=#ffd166>争夺 " + (cp.ContestedUntil - now).ToString("0.0") + "s</color>" : "产票";
                        GUILayout.Label("  " + rm.Name + "    归属：" + ow + "    状态：" + state, _sub, Array.Empty<GUILayoutOption>());
                    }
                }
                GUILayout.Space(5);
                GUILayout.BeginHorizontal();
                if (ModUI.SecondaryButton("房主判定：蓝队 · 守方胜", GUILayout.Height(34f))) HostForceWin(1);
                if (ModUI.SecondaryButton("房主判定：红队 · 攻方胜", GUILayout.Height(34f))) HostForceWin(2);
                GUILayout.EndHorizontal();
            }
            else if (Phase == PhaseKind.Ending)
            {
                GUILayout.Label("对局结束，<color=#ffd166><b>" + Mathf.Max(0f, _matchEndAt - Time.unscaledTime).ToString("0.0") + " 秒</b></color>后自动返回主菜单。", _row, Array.Empty<GUILayoutOption>());
                if (ModUI.PrimaryButton("立即返回主菜单", GUILayout.Height(34f))) ReturnAllToMainMenu();
                GUILayout.Label(_lastReport, _sub, Array.Empty<GUILayoutOption>());
            }

            GUILayout.Space(8);
            ModUI.SectionTitle("房主手动管理");
            if (ModUI.SecondaryButton("■  停止当前对局 / 重置大厅：全员观战区 · 回满生命 · 技能20 · 清空装备", GUILayout.Height(36f))) HostStopAndResetToLobby();
            GUILayout.BeginHorizontal();
            if (Phase == PhaseKind.Lobby && ModUI.SecondaryButton("重新均衡分队（蓝 / 红交替）")) HostRebalanceTeams();
            if (ModUI.SecondaryButton("全员回满生命 / 状态 + 技能20")) HostHealAndResetSkills();
            if (ModUI.SecondaryButton("给全员重发操作指导")) HostSendGuideToAll();
            GUILayout.EndHorizontal();
            ModUI.Caption("停止后回大厅并保留上次模式选择。LP 偏好可随时输入，但只在正常开局或对应模式的复活时发装。");

            GUILayout.Space(8);
            ModUI.SectionTitle("队伍与战绩   /   击倒 · 倒地/放弃 · 伤害");
            foreach (Fighter item in from x in _fighters.Values orderby x.Team, x.Id select x)
            {
                string text = ((item.Team == Blue || item.Team == Red) ? ("击倒 " + item.Kills + " · 倒地/放弃 " + item.Deaths + " · 伤害 " + item.Damage.ToString("0.0")) : "");
                string st;
                if (Phase != PhaseKind.Lobby)
                {
                    if (!item.Online) st = "离线";
                    else if (item.GivenUp) st = "GG/等待复活";
                    else if (item.Dead) st = "阵亡/等待复活";
                    else st = item.WasActive ? "作战" : "失能/等待复活";
                }
                else st = item.Online ? "大厅" : "离线";
                GUILayout.BeginHorizontal();
                GUILayout.Label(((item.Team == Blue) ? "<color=#66d9ff><b>[蓝·守]</b></color> " : ((item.Team == Red) ? "<color=#ff8b7a><b>[红·攻]</b></color> " : "<color=#9bb7c1>[观战]</color> ")) + item.Name + "  |  " + LoadoutShort(item) + "  |  " + st + "  |  " + text, _row, GUILayout.Width(585f));
                if (Phase == PhaseKind.Lobby)
                {
                    if (item.Team != Blue && ModUI.SecondaryButton("→蓝", GUILayout.Width(46f))) HostSetTeam(item.Id, Blue);
                    if (item.Team != Red && ModUI.SecondaryButton("→红", GUILayout.Width(46f))) HostSetTeam(item.Id, Red);
                }
                GUILayout.EndHorizontal();
            }
        }
        catch (Exception ex) { GUILayout.Label("ProxyWar UI: " + ex.Message, Array.Empty<GUILayoutOption>()); }
    }

    private static string PhaseText(PhaseKind p)
    {
        if (p == PhaseKind.Ending) return "结算中 · " + ModeName(_mode);
        if (p == PhaseKind.Playing) return ModeName(_mode) + " · 对战中";
        if (p == PhaseKind.Lobby) return "大厅 · 观战区等待（当前选择：" + ModeName(_selectedMode) + "）";
        return "未激活";
    }

	private static string RosterTeamLine()
	{
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (Fighter value in _fighters.Values)
		{
			if (value.Team == 1)
			{
				num++;
			}
			else if (value.Team == 2)
			{
				num2++;
			}
			else
			{
				num3++;
			}
		}
		return "蓝 " + num + " / 红 " + num2 + ((num3 > 0) ? (" / 观战 " + num3) : "");
	}
}
}
