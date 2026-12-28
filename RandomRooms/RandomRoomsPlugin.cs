using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using CasualtiesTogetherUtils;
using HarmonyLib;
using Together;
using UnityEngine;

namespace CU_RandomRooms
{
    /// <summary>
    /// Host-only random-room PVP arena. Replaces the world blocks of the normal Tutorial worldgen
    /// (steel background, no cave), then lets Together's chunk-hash sync deliver it to vanilla clients.
    /// </summary>
    [BepInPlugin(GUID, "CU RandomRooms", "0.9.5")]
    public sealed class RandomRoomsPlugin : BaseUnityPlugin
    {
        public const string GUID = "com.stemfish.randomrooms";
        private const int W = 1024;
        private const int H = 1024;

        internal static ManualLogSource Log;
        public static RandomRoomsPlugin Instance { get; private set; }
        public string Status { get; private set; } = "就绪（尚未生成地图）";

        private ConfigEntry<bool> _enabled;
        private ConfigEntry<bool> _tutorialOnly;
        private ConfigEntry<bool> _autoTeams;
        private ConfigEntry<int> _fixedSeed;
        private ConfigEntry<bool> _useBlueprints;
        private ConfigEntry<string> _blueprintSaveName;

        private ArenaPlan _plan;
        private WorldGeneration _world;
        private float _nextTick;
        private readonly HashSet<int> _teamAssigned = new HashSet<int>();
        private readonly List<TrackerClimbableEntity> _trackers = new List<TrackerClimbableEntity>();
        private int _nextTeam; // 0 = blue, 1 = red
        private int _blueIndex;
        private int _redIndex;
        private bool _testHostRulesPending;
        private bool _autoTutorialAfterHost;
        private float _autoTutorialNotBefore;
        private float _autoTutorialAt;
        private bool _autoConfirmGate;
        private string _autoEntryLabel = "";
        private bool _autoBuildingMap;
        private bool _wantsBuildingMap;
        private bool _currentBuildingMap;
        private bool _sandboxGatePending;
        public bool BuildingMapActive { get { return _currentBuildingMap; } }
        public ArenaPlan CurrentPlan { get { return _plan; } }
        public WorldGeneration CurrentWorld { get { return _world; } }

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            try
            {
                _enabled = Config.Bind("General", "Enabled", true, "Enable generating the hosted Tutorial-world arena.");
                _tutorialOnly = Config.Bind("General", "OnlyTutorialWorld", true, "Only replace Tutorial worlds (the normal Host flow uses Tutorial so the background is steel).");
                _fixedSeed = Config.Bind("Map", "FixedSeed", 0, "0 = new random seed every world generation; otherwise use this seed.");
                _useBlueprints = Config.Bind("Map", "UseBlueprints", true, "Stamp authored room interiors from a CU ServerPilot building-map save into matching random rooms.");
                _blueprintSaveName = Config.Bind("Map", "BlueprintSaveName", "building_map1", "Building-map save name (without .json) in plugins/CU_ServerPilot/saves used as room templates.");
                _autoTeams = Config.Bind("Gameplay", "AutoAssignTeams", true, "Assign alternating blue/red colors and teleport players to the fixed team spawn rooms.");
                WorldMP.OnWorldgenFinish += HandleWorldgenFinish;
                Logger.LogInfo("CU RandomRooms 0.9.5 loaded (inside CU_ServerPilot). Host: F10 = TEST host, F9 = request Tutorial arena.");
            }
            catch (Exception e)
            {
                Logger.LogError("Awake failed: " + e);
            }
        }

        private void OnDestroy()
        {
            try { WorldMP.OnWorldgenFinish -= HandleWorldgenFinish; } catch { }
            if (Instance == this) Instance = null;
        }

        private BlueprintLibrary TryLoadBlueprintsForRun()
        {
            try
            {
                string dir = Path.Combine(Paths.PluginPath, "CU_ServerPilot");
                // v0.9: each authored room is its own small file under room_blueprints/<name>.json.
                // This replaces the old whole-map save dependency for random generation.
                string roomDir = Path.Combine(dir, RoomBlueprintStore.FolderName);
                if (Directory.Exists(roomDir))
                {
                    var roomLib = RoomBlueprintStore.LoadLibrary(roomDir);
                    Logger.LogInfo("[RR] room blueprints loaded: templates=" + roomLib.Templates.Count + " dir=" + roomDir);
                    foreach (string ww in roomLib.Warnings) Logger.LogWarning("[RR] room blueprint warning: " + ww);
                    if (roomLib.Templates.Count > 0) return roomLib;
                }
                string name = _blueprintSaveName == null ? "building_map1" : (_blueprintSaveName.Value ?? "").Trim();
                if (name.Length == 0) name = "building_map1";
                name = Path.GetFileNameWithoutExtension(name);
                string savePath = Path.Combine(dir, "saves", name + ".json");
                string manifestPath = Path.Combine(dir, "building_map_manifest.json");
                if (!File.Exists(savePath) || !File.Exists(manifestPath))
                {
                    Logger.LogWarning("[RR] blueprints unavailable (missing " + savePath + " or " + manifestPath + "); falling back to bare rooms.");
                    return null;
                }
                BlueprintLibrary lib = BlueprintLibrary.Load(savePath, manifestPath);
                Logger.LogInfo("[RR] blueprints loaded: " + lib.Summary());
                if (lib.Templates.Count == 0)
                {
                    Logger.LogWarning("[RR] blueprint save has no authored rooms; falling back to bare rooms.");
                    return null;
                }
                return lib;
            }
            catch (Exception e)
            {
                Logger.LogWarning("[RR] blueprints load failed; falling back to bare rooms: " + e.Message);
                return null;
            }
        }

        private void LogBlueprintPlan(ArenaPlan p, BlueprintLibrary lib)
        {
            Logger.LogInfo("[RR] blueprint stamp: " + (p.BlueprintStampNote ?? "") + " | " + lib.Summary());
            if (p.BlueprintUses == null) return;
            for (int i = 0; i < p.BlueprintUses.Count; i++)
            {
                BlueprintPlacement u = p.BlueprintUses[i];
                Logger.LogInfo("[RR] blueprint room=" + u.RoomName + " tier=" + u.Tier + " tpl=" + (u.Template ?? "?") + " blocks=" + u.BlocksApplied + " skippedBlocks=" + u.BlocksSkippedProtected + " buildings=" + u.Buildings + " skippedB=" + u.BuildingsSkipped + " items=" + u.Items + " skippedI=" + u.ItemsSkipped);
            }
        }

        // ---- UI-facing configuration -------------------------------------------------
        public bool Enabled { get { return _enabled != null && _enabled.Value; } set { if (_enabled != null) _enabled.Value = value; } }
        public bool OnlyTutorialWorld { get { return _tutorialOnly != null && _tutorialOnly.Value; } set { if (_tutorialOnly != null) _tutorialOnly.Value = value; } }
        public bool AutoAssignTeams { get { return _autoTeams != null && _autoTeams.Value; } set { if (_autoTeams != null) _autoTeams.Value = value; } }
        public int FixedSeed { get { return _fixedSeed == null ? 0 : _fixedSeed.Value; } set { if (_fixedSeed != null) _fixedSeed.Value = Math.Max(0, value); } }

        private void HandleWorldgenFinish()
        {
            try
            {
                Logger.LogInfo("[RR] OnWorldgenFinish fired (tutorialOnly=" + (_tutorialOnly == null || _tutorialOnly.Value) + ").");
                if (_enabled == null || !_enabled.Value) return;
                if (!Net.IsRunning || !Net.IsServer)
                {
                    Logger.LogInfo("[RR] skipped: only an active Host generates the arena.");
                    return;
                }
                WorldGeneration w = WorldGeneration.world;
                if (w == null) return;
                if (_tutorialOnly.Value && w.biomeOverride != WorldGeneration.OverrideSceneType.Tutorial)
                {
                    Logger.LogInfo("[RR] skipped: biomeOverride=" + w.biomeOverride + " is not Tutorial. Start it through the Tutorial Host flow (F10 then F9, or the UI button).");
                    return;
                }
                if (w.width != W || w.height != H)
                {
                    Logger.LogWarning("[RR] skipped: map is " + w.width + "x" + w.height + ", generator expects 1024x1024.");
                    return;
                }

                int seed = _fixedSeed.Value > 0 ? _fixedSeed.Value : new System.Random().Next(1, int.MaxValue);
                bool building = _wantsBuildingMap;
                _wantsBuildingMap = false;
                Status = building ? "正在生成建筑地图…" : "生成中 seed=" + seed;
                ArenaPlan p;
                try
                {
                    if (building)
                    {
                        p = BuildingMapGenerator.Generate();
                        string why;
                        if (!BuildingMapGenerator.Verify(p, out why)) { Logger.LogError("[RR] building-map plan invalid: " + why); return; }
                        string roomDir = Path.Combine(Paths.PluginPath, "CU_ServerPilot", RoomBlueprintStore.FolderName);
                        string roomReport;
                        int roomApplied = RoomBlueprintStore.ApplyNamedToBuildingMap(p, roomDir, out roomReport);
                        Logger.LogInfo("[RR] building-map individual rooms auto-loaded: " + roomReport);
                    }
                    else
                    {
                        BlueprintLibrary bpLib = null;
                        if (_useBlueprints == null || _useBlueprints.Value) bpLib = TryLoadBlueprintsForRun();
                        p = ArenaGenerator.Generate(seed, bpLib);
                        string why;
                        if (!ArenaGenerator.VerifyReachability(p, out why))
                        {
                            Logger.LogError("[RR] generator returned an unreachable plan: " + why);
                            return;
                        }
                        if (bpLib != null) LogBlueprintPlan(p, bpLib);
                    }
                }
                catch (Exception e)
                {
                    Logger.LogError("[RR] Generate(" + seed + ") failed: " + e);
                    return;
                }

                _currentBuildingMap = building;

                System.Reflection.FieldInfo fi = AccessTools.Field(typeof(WorldGeneration), "worldBlocks");
                ushort[,] blocks = fi == null ? null : fi.GetValue(w) as ushort[,];
                if (blocks == null)
                {
                    Logger.LogError("[RR] could not access WorldGeneration.worldBlocks (Together API changed?).");
                    return;
                }

                _plan = p;
                _world = w;
                _teamAssigned.Clear();
                _nextTeam = 0;
                _blueIndex = 0;
                _redIndex = 0;
                _trackers.Clear();
                _ropesNow = new List<GameObject>();
                _lootNow = new List<GameObject>();

                bool prevGenerating = w.generatingWorld;
                w.generatingWorld = true;
                try
                {
                    for (int x = 0; x < W; x++)
                    {
                        for (int y = 0; y < H; y++)
                            blocks[x, y] = p.Blocks[x * H + y];
                    }

                    // Rebuild all 16x16 Tilemap chunks from the new block array. Do NOT call SetBlock in a loop:
                    // Together queues block-change packets per call (queue cap 96). Clients instead repair
                    // mismatching 32x32 subchunks via their normal WorldChunkSync hash checks.
                    for (int cx = 0; cx < 16; cx++)
                        for (int cy = 0; cy < 16; cy++)
                            w.UpdateChunk(new Vector2Int(cx, cy));

                    int mismatches = 0;
                    for (int x = 0; x < W; x++)
                        for (int y = 0; y < H; y++)
                            if (blocks[x, y] != p.Blocks[x * H + y]) mismatches++;
                    Logger.LogInfo("[RR] blocks copied: mismatches=" + mismatches + ", rooms=" + p.Rooms.Count + ", vents=" + p.Vents.Count + ", fences=" + p.Fences.Count);

                    // v0.9: copy authored room fluid grids into the live FluidManager grid and repaint at once.
                    try
                    {
                        if (FluidManager.main != null)
                        {
                            byte[,] fluid = FluidManager.main.fluid;
                            if (fluid == null || fluid.GetLength(0) != W || fluid.GetLength(1) != H) fluid = new byte[W, H];
                            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) fluid[x, y] = p.Fluids[x * H + y];
                            FluidManager.main.fluid = fluid;
                            FluidManager.main.RenderFluids();
                        }
                    }
                    catch (Exception fe) { Logger.LogWarning("[RR] fluid stamp failed: " + fe.Message); }

                    SpawnLoot(p);
                    SpawnFences(p);
                    SpawnRopes(p);
                }
                catch (Exception e)
                {
                    Logger.LogError("[RR] world write/spawn failed: " + e);
                }
                finally
                {
                    w.generatingWorld = false;
                }

                try { w.UpdateChunkVisibility(); } catch (Exception e) { Logger.LogWarning("[RR] visibility refresh: " + e.Message); }

                // Keep the real TutorialHandler + SandboxCourse alive: the user builds in sandbox mode.
                // Team spawning is held back until SandboxCourse's opening sequence has finished.
                _sandboxGatePending = true;
                if (building) Logger.LogInfo("[RR] [BuildingMap] 19 rooms (2 spawn + 1 lounge + 6 Small-family + 6 Normal-family + 4 Large; no XXL); automatic lamps/entities=" + p.Loot.Count + " (0 = hand-lit authoring map); per-room saved interiors auto-loaded; no maze links.");
                else Logger.LogInfo("[RR] " + ArenaGenerator.Describe(p));
                Logger.LogInfo("[RR] seed=" + p.Seed + " (requested " + seed + "); hallCol=" + p.HallCol + "; ropes=" + _ropesNow.Count + " spawnedObjects=" + _lootNow.Count + " fences=" + _fencesNow + " vents=" + p.Vents.Count + "; prevGenerating=" + prevGenerating);
                Status = building ? "建筑地图已生成 | 19 间空房 · 仅自动灯" : "已生成 seed=" + p.Seed + " | " + (p.Rooms.Count - 3) + " rooms, " + p.Ropes.Count + " ropes, " + p.Vents.Count + " vents";
                StartCoroutine(AfterWorldSetup(p, w, _lootNow.ToArray(), _ropesNow.ToArray()));
            }
            catch (Exception e)
            {
                Logger.LogError("[RR] OnWorldgenFinish handler failed: " + e);
            }
        }

        private List<GameObject> _ropesNow;
        private List<GameObject> _lootNow;
        private int _fencesNow;

        private void SpawnLoot(ArenaPlan p)
        {
            _fencesNow = 0;
            for (int i = 0; i < p.Loot.Count; i++)
            {
                LootInfo li = p.Loot[i];
                GameObject prefab = Resources.Load<GameObject>(li.Prefab);
                if (prefab == null)
                {
                    Logger.LogWarning("[RR] loot prefab not found: " + li.Prefab);
                    continue;
                }
                try
                {
                    // Keep the prefab's own rotation (LifePodLight is authored pointing up at 180°); add the plan's optional extra rotation.
                    GameObject go = UnityEngine.Object.Instantiate(prefab, new Vector3(li.X, li.Y, 0f), prefab.transform.rotation * Quaternion.Euler(0f, 0f, li.Rotation));
                    go.name = "RR_" + li.Tag + "_" + li.Prefab;
                    if (li.FlipX) { Vector3 ls = go.transform.localScale; go.transform.localScale = new Vector3(-ls.x, ls.y, ls.z); }
                    if (li.BlockY >= 0) { BuildingEntity be = go.GetComponent<BuildingEntity>(); if (be != null) be.blockPlacedOn = new Vector2Int(li.BlockX, li.BlockY); }
                    if (li.Prefab == "ladder") {
                        Climbable c = go.GetComponent<Climbable>();
                        if (c != null) {
                            c.autoSet = false; c.localPoints = false;
                            c.points = new List<Vector2> { new Vector2(li.X, li.Y - 1.5f), new Vector2(li.X, li.Y - 1.5f + li.Span) };
                            try { c.CalculateTotalLength(); } catch (Exception) { }
                            if (li.Span > 0f) { Vector3 ls = go.transform.localScale; float sy = 29f; go.transform.localScale = new Vector3(ls.x, ls.y * li.Span / sy, ls.z); }
                        }
                        _ropesNow.Add(go);
                    } else _lootNow.Add(go);
                }
                catch (Exception e) { Logger.LogWarning("[RR] spawn loot " + li.Prefab + ": " + e.Message); }
            }
        }

        private void SpawnFences(ArenaPlan p)
        {
            if (p.Fences.Count == 0) return;
            GameObject prefab = Resources.Load<GameObject>("barbedwirefence");
            if (prefab == null)
            {
                Logger.LogWarning("[RR] barbedwirefence prefab not found; barbed-wire passages will be empty.");
                return;
            }
            for (int i = 0; i < p.Fences.Count; i++)
            {
                FenceInfo f = p.Fences[i];
                try
                {
                    GameObject go = UnityEngine.Object.Instantiate(prefab, new Vector3(f.X, f.Y, 0f), Quaternion.identity);
                    go.name = "RR_BarbedFence_" + f.LinkIndex;
                    BuildingEntity be = go.GetComponent<BuildingEntity>();
                    if (be != null)
                    {
                        // Together/Checking the copy's blockPlacedOn=(0,0) used to make a fence
                        // delete itself on first visibility. Point it at the floor tile we built.
                        be.blockPlacedOn = new Vector2Int(f.BlockX, f.BlockY);
                    }
                    _lootNow.Add(go);
                    _fencesNow++;
                }
                catch (Exception e) { Logger.LogWarning("[RR] spawn fence: " + e.Message); }
            }
        }

        private void SpawnRopes(ArenaPlan p)
        {
            if (p.Ropes.Count == 0) return;
            GameObject prefab = Resources.Load<GameObject>("climbingropeextended");
            if (prefab == null)
            {
                Logger.LogWarning("[RR] climbingropeextended prefab not found; vertical routes will be unclimbable.");
                return;
            }
            for (int i = 0; i < p.Ropes.Count; i++)
            {
                RopeInfo r = p.Ropes[i];
                try
                {
                    Vector2 top = new Vector2(r.X, r.YTop);
                    Vector2 bottom = new Vector2(r.X, r.YBottom);
                    GameObject go = UnityEngine.Object.Instantiate(prefab, new Vector3(top.x, top.y, 0f), Quaternion.identity);
                    go.name = "RR_Rope_" + r.LowerRoom + "_" + r.UpperRoom;
                    Climbable c = go.GetComponent<Climbable>();
                    if (c == null)
                    {
                        Logger.LogWarning("[RR] rope prefab has no Climbable component.");
                        continue;
                    }
                    c.autoSet = false;
                    c.localPoints = false;
                    c.points = new List<Vector2> { bottom, top };
                    if (go.transform.childCount > 0)
                        go.transform.GetChild(0).localScale = new Vector3(1f, Vector2.Distance(top, bottom) / 25f, 1f);
                    _ropesNow.Add(go);
                }
                catch (Exception e) { Logger.LogWarning("[RR] spawn rope: " + e.Message); }
            }
        }

        private void RebuildBlueprintEntities(ArenaPlan p)
        {
            if (p == null) return;
            int nb = p.BlueprintBuildings == null ? 0 : p.BlueprintBuildings.Count;
            int ni = p.BlueprintItems == null ? 0 : p.BlueprintItems.Count;
            if (nb == 0 && ni == 0) return;
            try
            {
                List<CU_ServerPilot.MapSave.BuildingSave> bs = new List<CU_ServerPilot.MapSave.BuildingSave>(nb);
                for (int k = 0; k < nb; k++)
                {
                    BlueprintBuilding b = p.BlueprintBuildings[k];
                    bs.Add(new CU_ServerPilot.MapSave.BuildingSave {
                        id = b.id, x = b.x, y = b.y, rot = b.rot, health = b.health,
                        blockX = b.blockX, blockY = b.blockY,
                        hasClimbable = b.hasClimbable, climbAutoSet = b.climbAutoSet, climbLocalPoints = b.climbLocalPoints,
                        climbPointX = b.climbPointX, climbPointY = b.climbPointY, climbTotalLength = b.climbTotalLength,
                        climbScaleX = b.climbScaleX, climbScaleY = b.climbScaleY, climbChildScaleX = b.climbChildScaleX, climbChildScaleY = b.climbChildScaleY
                    });
                }
                List<CU_ServerPilot.MapSave.ItemSave> its = new List<CU_ServerPilot.MapSave.ItemSave>(ni);
                for (int k = 0; k < ni; k++)
                {
                    BlueprintItem it = p.BlueprintItems[k];
                    List<CU_ServerPilot.MapSave.LiquidSave> ls = null;
                    if (it.liquidStacks != null)
                    {
                        ls = new List<CU_ServerPilot.MapSave.LiquidSave>(it.liquidStacks.Count);
                        for (int q = 0; q < it.liquidStacks.Count; q++)
                            ls.Add(new CU_ServerPilot.MapSave.LiquidSave { liquidId = it.liquidStacks[q].liquidId, amount = it.liquidStacks[q].amount });
                    }
                    its.Add(new CU_ServerPilot.MapSave.ItemSave {
                        id = it.id, x = it.x, y = it.y, rot = it.rot, condition = it.condition, favourited = it.favourited,
                        ammoRounds = it.ammoRounds, gunRoundsInMag = it.gunRoundsInMag, gunMagCapacity = it.gunMagCapacity,
                        batteryMaxCharge = it.batteryMaxCharge, gunHasMag = it.gunHasMag, gunSafe = it.gunSafe, gunRacked = it.gunRacked,
                        liquidStacks = ls, isSuper = it.isSuper, superLockDurability = it.superLockDurability, superNoGravity = it.superNoGravity,
                        parentIndex = it.parentIndex, containerItemsVisible = it.containerItemsVisible
                    });
                }
                Logger.LogInfo("[RR] blueprint entities spawn: buildings=" + bs.Count + " items=" + its.Count + " (from " + (p.BlueprintUses == null ? 0 : p.BlueprintUses.Count) + " room templates)");
                CU_ServerPilot.MapSave.RebuildBlueprintEntities(bs, its);
            }
            catch (Exception e) { Logger.LogError("[RR] blueprint entities spawn failed: " + e); }
        }

        private IEnumerator AfterWorldSetup(ArenaPlan p, WorldGeneration w, GameObject[] loot, GameObject[] ropes)
        {
            // Let all Start() hooks run first (Climbable.Start fills its points and owner lists; ItemMP/BuildingEntity auto-registration runs as well).
            yield return null;
            yield return null;
            if (w == null || WorldGeneration.world != w || _plan != p) yield break;
            Logger.LogInfo("[RR] post-setup: Net.IsRunning=" + Net.IsRunning + ", Net.IsServer=" + Net.IsServer + ", objects=" + loot.Length + ", ropes=" + ropes.Length);

            for (int i = 0; i < loot.Length; i++)
            {
                GameObject go = loot[i];
                if (go == null) continue;
                try { NetObjectRegistry.SafeNewGO(go); }
                catch (Exception e) { Logger.LogWarning("[RR] SafeNewGO loot: " + e.Message); }
            }

            for (int i = 0; i < ropes.Length; i++)
            {
                GameObject go = ropes[i];
                if (go == null) continue;
                try
                {
                    TrackerClimbableEntity t = go.GetComponent<TrackerClimbableEntity>();
                    if (t == null) t = go.AddComponent<TrackerClimbableEntity>();
                    if (t != null) _trackers.Add(t);
                }
                catch (Exception e) { Logger.LogWarning("[RR] add rope tracker: " + e.Message); }
            }

            // CU ServerPilot blueprints: restore authored blocks (already copied into the plan) and the full entity state
            // through MapSave's v5/v6/v7 rebuild path (anchors, climb points, liquids, container/condition/charge, host registration).
            RebuildBlueprintEntities(p);
            if (p.BlueprintBuildings != null && p.BlueprintBuildings.Count > 0)
            {
                // MapSave announces rebuilt ladder/rope trackers on its own coroutine next frame.
                yield return null;
                yield return null;
                if (w == null || WorldGeneration.world != w || _plan != p) yield break;
                try
                {
                    TrackerClimbableEntity[] all = UnityEngine.Object.FindObjectsOfType<TrackerClimbableEntity>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] == null || _trackers.Contains(all[i])) continue;
                        _trackers.Add(all[i]);
                    }
                }
                catch (Exception e) { Logger.LogWarning("[RR] collect blueprint climb trackers: " + e.Message); }
            }

            Logger.LogInfo("[RR] post-setup trackers=" + _trackers.Count + ", objects registered=" + loot.Length);
            AnnounceRopes();
            if (_currentBuildingMap)
            {
                // Authoring sandbox keeps the tutorial flow: do NOT teleport until SandboxCourse finishes its opening.
                StartCoroutine(WaitForSandboxThenPlace(p, w));
            }
            else
            {
                // Formal random map = Proxy War. Do not run the old auto-team/teleport sandbox flow.
                _sandboxGatePending = false;
                CU_ServerPilot.ProxyWar.OnArenaReady(p, w);
            }

            if (Net.IsRunning && Net.IsServer)
            {
                try
                {
                    if (_currentBuildingMap)
                        Chat.Server_ChatAnnouncement("CU ServerPilot: building map ready | 2 spawns + 1 lounge + 4 Small / Normal / Large / XXL rooms. Saved as " + BuildingMapGenerator.SaveName + ".");
                    else
                        Chat.Server_ChatAnnouncement("RandomRooms: seed " + p.Seed + " | " + (p.Rooms.Count - 3) + " rooms, " + p.Ropes.Count + " rope shafts, " + p.Vents.Count + " vent branches");
                }
                catch (Exception e) { Logger.LogWarning("[RR] chat announcement: " + e.Message); }
            }
            if (_currentBuildingMap && _plan == p) SaveBuildingMapNow(p);
        }

        private static bool IsSandboxOpeningFinished(TutorialHandler th)
        {
            if (th == null || !(th.activeCourse is SandboxCourse)) return false;
            if (th.lastSpawnedObject == null) return false;
            if (th.armSpeedMultiplier > 1.01f) return false;
            if (th.handPos != Vector2.zero) return false;
            if (!string.IsNullOrEmpty(th.objectToCreate)) return false;
            if (th.grabInfo.grabbed != null) return false;
            return true;
        }

        /// <summary>
        /// Keep the genuine Tutorial SandboxCourse alive. Its opening sequence moves the body to y=-106
        /// and creates the tutorial terminal. Only after that sequence is over do we place teams/teleport.
        /// If no course starts within the timeout we log clearly and proceed instead of hanging forever.
        /// </summary>
        private IEnumerator WaitForSandboxThenPlace(ArenaPlan p, WorldGeneration w)
        {
            float start = Time.realtimeSinceStartup;
            TutorialHandler th = null;
            bool sawCourse = false;
            while (Time.realtimeSinceStartup - start < 30f)
            {
                if (w == null || WorldGeneration.world != w || _plan != p) yield break;
                th = TutorialHandler.main;
                if (th != null && th.activeCourse != null) { sawCourse = true; break; }
                yield return null;
            }
            if (!sawCourse)
            {
                Logger.LogWarning("[RR] sandbox gate: no TutorialCourse appeared in 30s; proceeding without stopping tutorial.");
            }
            else
            {
                Logger.LogInfo("[RR] sandbox gate: active course=" + th.activeCourse.GetType().Name + "; waiting for its opening sequence to finish...");
                float t0 = Time.realtimeSinceStartup;
                bool finished = false;
                while (Time.realtimeSinceStartup - t0 < 30f)
                {
                    if (w == null || WorldGeneration.world != w || _plan != p) yield break;
                    if (IsSandboxOpeningFinished(th)) { finished = true; break; }
                    yield return null;
                }
                if (finished) Logger.LogInfo("[RR] sandbox opening sequence finished; TutorialHandler+SandboxCourse are kept alive (real sandbox mode).");
                else Logger.LogWarning("[RR] sandbox gate timeout after 30s: course=" + (th.activeCourse == null ? "null" : th.activeCourse.GetType().Name) + ", terminal=" + (th.lastSpawnedObject != null) + ", arm=" + th.armSpeedMultiplier + ", hand=" + th.handPos + ", grabbed=" + (th.grabInfo.grabbed != null) + "; proceeding.");
            }
            if (w == null || WorldGeneration.world != w || _plan != p) yield break;
            yield return null;
            if (w == null || WorldGeneration.world != w || _plan != p) yield break;

            _sandboxGatePending = false;
            _blueIndex = 0; _redIndex = 0; _nextTeam = 0; _teamAssigned.Clear();
            foreach (ScavPlayer p0 in ScavPlayer.AllPlayers)
                if (p0 != null && p0.body != null) p0.body.forceWalk = false;
            if (_autoTeams != null && _autoTeams.Value) EnsureTeams(p);
            MoveSandboxTerminal(p);
            Status = _currentBuildingMap ? "建筑地图沙盒就绪：可开始设计内饰" : "随机地图沙盒就绪";
            Logger.LogInfo("[RR] sandbox gate open; teams placed; TutorialHandler enabled=" + (TutorialHandler.main != null && TutorialHandler.main.enabled) + "; activeCourse=" + (TutorialHandler.main != null && TutorialHandler.main.activeCourse != null ? TutorialHandler.main.activeCourse.GetType().Name : "null"));
            try { if (Net.IsRunning && Net.IsServer) Chat.Server_ChatAnnouncement("Sandbox ready. Use the console terminal near Blue spawn. Press F5 to teleport / build."); }
            catch (Exception e) { Logger.LogWarning("[RR] sandbox chat: " + e.Message); }
        }

        private static void MoveSandboxTerminal(ArenaPlan p)
        {
            try
            {
                TutorialHandler th = TutorialHandler.main;
                if (th == null || th.lastSpawnedObject == null) { Log.LogWarning("[RR] sandbox terminal: TutorialHandler.lastSpawnedObject is null (no terminal to move)."); return; }
                GameObject term = th.lastSpawnedObject;
                RoomInfo rm = p.Blue;
                int terminalTx = rm.IX0 + 4;
                if (p.BlueSpawnXs != null && p.BlueSpawnXs.Count > 0) terminalTx = p.BlueSpawnXs[p.BlueSpawnXs.Count - 1];
                Vector3 pos = new Vector3(terminalTx + 0.5f - 512f, rm.Floor - 512f + 1.5f, term.transform.position.z);
                Rigidbody2D rb = term.GetComponent<Rigidbody2D>();
                if (rb != null) { rb.position = new Vector2(pos.x, pos.y); rb.velocity = Vector2.zero; rb.angularVelocity = 0f; }
                term.transform.position = pos;
                Log.LogInfo("[RR] sandbox terminal moved to Blue spawn room: " + pos.x.ToString("0.0") + "," + pos.y.ToString("0.0") + " (" + term.name + ")");
            }
            catch (Exception e) { Log.LogWarning("[RR] MoveSandboxTerminal: " + e.Message); }
        }

        private void SaveBuildingMapNow(ArenaPlan p)
        {
            try
            {
                string folder = CU_ServerPilot.MapSave.SaveFolder;
                Directory.CreateDirectory(folder);
                string savePath = Path.Combine(folder, BuildingMapGenerator.SaveName + ".json");
                bool saved = CU_ServerPilot.MapSave.SaveMap(BuildingMapGenerator.SaveName);
                string manifestPath = Path.Combine(Directory.GetParent(folder).FullName, "building_map_manifest.json");
                File.WriteAllText(manifestPath, BuildingMapGenerator.ManifestJson(p), new UTF8Encoding(false));
                Logger.LogInfo("[RR] [BuildingMap] save=" + savePath + " ok=" + saved + "; manifest=" + manifestPath + "; rooms=19; saveName=" + BuildingMapGenerator.SaveName);
                if (saved) Status = "建筑地图已生成并存档 | " + BuildingMapGenerator.SaveName;
            }
            catch (Exception e) { Logger.LogError("[RR] [BuildingMap] save/manifest failed: " + e); }
        }

        private void AnnounceRopes()
        {
            if (_trackers.Count == 0) return;
            if (!Net.IsRunning || !Net.IsServer) return;
            for (int i = 0; i < _trackers.Count; i++)
            {
                TrackerClimbableEntity t = _trackers[i];
                if (t == null) continue;
                try { t.Server_Announce(); }
                catch (Exception e) { Logger.LogWarning("[RR] Server_Announce: " + e.Message); }
            }
        }

        private void Update()
        {
            try
            {
                if (Input.GetKeyDown(KeyCode.F9))
                {
                    Logger.LogInfo("[RR] F9: requesting Tutorial arena from the main menu.");
                    RequestTutorialArena();
                }
                if (Input.GetKeyDown(KeyCode.F10))
                {
                    Logger.LogInfo("[RR] F10: trying TEST host at " + UIMainMenu.USERINPUT_IPPORT + "; running=" + Net.IsRunning + " inWorld=" + Util.IsInWorld());
                    if (!Net.IsRunning && !Util.IsInWorld()) StartTestHost();
                }
                if (_testHostRulesPending && Net.IsRunning && Net.IsServer)
                {
                    _testHostRulesPending = false;
                    ApplyHostCheats();
                }
                if (_autoTutorialAfterHost && Net.IsRunning && Net.IsServer && !Util.IsInWorld())
                {
                    bool hostLocalReady = ScavPlayer.LocalPlayer != null && ScavPlayer.ClientIdToPlayerDict.ContainsKey(ScavPlayer.LocalPlayer.playerId);
                    if (hostLocalReady && Time.unscaledTime >= _autoTutorialNotBefore)
                    {
                        _autoTutorialAfterHost = false;
                        Logger.LogInfo("[RR] " + _autoEntryLabel + " auto-host ready; requesting the Tutorial arena (building=" + _autoBuildingMap + ").");
                        RequestTutorialArena(_autoBuildingMap);
                    }
                }
                if (_autoConfirmGate && Net.IsRunning && Net.IsServer && !Util.IsInWorld())
                {
                    if (!CharacterSelectWait.Waiting) _autoConfirmGate = false;
                    else if (CharacterSelectWait.LocalConfirmed) _autoConfirmGate = false;
                    else if (Time.unscaledTime >= _autoTutorialAt)
                    {
                        _autoTutorialAt = Time.unscaledTime + 0.2f;
                        bool localInLobby = ScavPlayer.LocalPlayer != null && ScavPlayer.ClientIdToPlayerDict.ContainsKey(ScavPlayer.LocalPlayer.playerId);
                        if (localInLobby)
                        {
                            bool was = CharacterSelectWait.LocalConfirmed;
                            CharacterSelectWait.SetLocalReady(true);
                            Logger.LogInfo("[RR] Host auto-confirmed Tutorial gate (waiting=" + CharacterSelectWait.Waiting + ", wasConfirmed=" + was + ", localInLobby=" + localInLobby + ").");
                            if (CharacterSelectWait.LocalConfirmed) _autoConfirmGate = false;
                        }
                        else Logger.LogInfo("[RR] Tutorial gate open; waiting for local host to enter lobby before confirming...");
                    }
                }
                if (_plan == null || _world == null) return;
                if (WorldGeneration.world != _world) return;
                if (Time.unscaledTime < _nextTick) return;
                _nextTick = Time.unscaledTime + 1f;
                if (Net.IsRunning && Net.IsServer)
                {
                    // Tracker keeps a per-player _told set, so new/late players get the rope on the next tick.
                    AnnounceRopes();
                    // Wait until the tutorial's SandboxCourse opening sequence has finished and we placed teams.
                    if (_sandboxGatePending) return;
                    if (_currentBuildingMap && _autoTeams != null && _autoTeams.Value) EnsureTeams(_plan);
                }
            }
            catch (Exception e) { Logger.LogWarning("[RR] Update: " + e.Message); }
        }

        private void ApplyHostCheats()
        {
            Multiplayer.rules.sv_cheats = true;
            Multiplayer.rules.AllowClientCheatCommands = false;
            Multiplayer.ApplyGameRules();
            Logger.LogInfo("[RR] host rules applied: sv_cheats=" + Multiplayer.rules.sv_cheats + ", AllowClientCheatCommands=" + Multiplayer.rules.AllowClientCheatCommands);
        }

        public void StartTestHost()
        {
            // F10 is the test-host entry. Normal Together UI hosting is deliberately not touched.
            try
            {
                if (Net.IsRunning || Util.IsInWorld())
                {
                    Status = "请回到主菜单（当前已有联机或已在世界里）";
                    Logger.LogWarning("[RR] StartTestHost ignored: must be in the main menu with no network running.");
                    return;
                }
                string pwd = "rr" + Guid.NewGuid().ToString("N").Substring(0, 8);
                Multiplayer.INPUT_PASSWORD = pwd;
                Multiplayer.SetServerName("TEST");
                Net.MyServerInfo.haspassword = true;
                Multiplayer.rules.sv_cheats = true;
                Multiplayer.rules.AllowClientCheatCommands = false;
                _testHostRulesPending = true;
                Status = "正在创建 TEST 房…";
                Logger.LogInfo("[RR] TEST host: name=TEST password=" + pwd + " (share with testers); sv_cheats=true; client cheat commands=false");
                TransportLiteNetLib.OnWantToConnect(UIMainMenu.USERINPUT_IPPORT, Net.NetType.Host);
            }
            catch (Exception e) { Logger.LogError("[RR] StartTestHost failed: " + e); }
        }

        /// <summary>
        /// Host-only entry used by F9 and the CU_ServerPilot random-map tab. Together's multiplayer
        /// Tutorial flow first opens CharacterSelectWait; confirming the local Host immediately
        /// finishes that lobby gate and loads the Tutorial world (whose background is steel).
        /// </summary>
        public void RequestTutorialArena(bool buildingMap = false)
        {
            try
            {
                if (_enabled == null || !_enabled.Value)
                {
                    Status = "随机地图已关闭";
                    return;
                }
                if (!Net.IsRunning || !Net.IsServer)
                {
                    Status = "请先做 Host（F10 或「开 TEST 房」按钮）";
                    Logger.LogWarning("[RR] RequestTutorialArena: active Host required.");
                    return;
                }
                if (!Util.IsInMainMenu())
                {
                    Status = "请先回主菜单，再按 F9 / 点击生成";
                    Logger.LogWarning("[RR] RequestTutorialArena: not in main menu.");
                    return;
                }
                PreRunScript pre = PreRunScript.instance;
                if (pre == null)
                {
                    Status = "PreRunScript.instance 尚不可用";
                    Logger.LogWarning("[RR] RequestTutorialArena: PreRunScript.instance is null.");
                    return;
                }

                _plan = null;
                _world = null;
                _sandboxGatePending = false;
                _teamAssigned.Clear();
                _trackers.Clear();
                _autoTutorialAfterHost = false;
                _wantsBuildingMap = buildingMap;
                Status = buildingMap ? "正在请求建筑地图…" : "正在请求 Tutorial 世界…";
                Logger.LogInfo("[RR] RequestTutorialArena: StartTutorial() -> Host select gate.");
                pre.StartTutorial();
                if (CharacterSelectWait.Waiting)
                {
                    _autoConfirmGate = true;
                    _autoTutorialAt = Time.unscaledTime + 0.15f;
                    bool localInLobby = ScavPlayer.LocalPlayer != null && ScavPlayer.ClientIdToPlayerDict.ContainsKey(ScavPlayer.LocalPlayer.playerId);
                    Logger.LogInfo("[RR] Tutorial gate opened; will auto-confirm when local host is in lobby. localInLobby=" + localInLobby + ".");
                    if (localInLobby)
                    {
                        bool was = CharacterSelectWait.LocalConfirmed;
                        CharacterSelectWait.SetLocalReady(true);
                        Logger.LogInfo("[RR] Host auto-confirmed Tutorial gate (Waiting=" + CharacterSelectWait.Waiting + ", wasConfirmed=" + was + ").");
                        if (CharacterSelectWait.LocalConfirmed) _autoConfirmGate = false;
                    }
                }
                else
                {
                    Logger.LogWarning("[RR] RequestTutorialArena: CharacterSelectWait.Waiting is false after StartTutorial; check log for lobby state.");
                    Status = "教程入口未进入等待状态，检查 BepInEx 日志";
                }
            }
            catch (Exception e)
            {
                Status = "Tutorial 请求失败: " + e.Message;
                Logger.LogError("[RR] RequestTutorialArena failed: " + e);
            }
        }

        /// <summary>CU_ServerPilot UI one-click test: create the locked TEST host, then start the Tutorial arena.</summary>
        public void BeginTestArenaSequence()
        {
            BeginModeSequence(false);
        }

        /// <summary>CU_ServerPilot building-map tab: create the host if needed, then generate the 19-room authoring map.</summary>
        public void BeginBuildingMapSequence()
        {
            BeginModeSequence(true);
        }

        /// <summary>Currently active host: request the special disconnected building map using the Tutorial world shell.</summary>
        public void RequestBuildingMap()
        {
            RequestTutorialArena(true);
        }

        private void BeginModeSequence(bool buildingMap)
        {
            try
            {
                if (Net.IsRunning)
                {
                    if (!Net.IsServer) { Status = "当前是客户端；只有 Host 能生成地图"; return; }
                    RequestTutorialArena(buildingMap);
                    return;
                }
                if (!Util.IsInMainMenu())
                {
                    Status = "请先回主菜单，再开 TEST 房";
                    return;
                }
                _autoBuildingMap = buildingMap;
                _autoEntryLabel = buildingMap ? "BuildingMapTab one-click" : "RandomMapTab one-click";
                _autoTutorialAfterHost = true;
                _autoTutorialNotBefore = Time.unscaledTime + 1.2f;
                _autoConfirmGate = false;
                StartTestHost();
            }
            catch (Exception e)
            {
                Status = "一键测试失败: " + e.Message;
                Logger.LogError("[RR] BeginModeSequence failed: " + e);
            }
        }

        // Independent CU_ServerPilot -> ProxyWar tab entry. Logged separately so #10777 crash reports can identify the path.
        public void RequestFromProxyWarTab()
        {
            Logger.LogInfo("[RR] ENTRY ProxyWarTab/random-generate-enter clicked. net=" + Net.IsRunning + " server=" + (Net.IsRunning && Net.IsServer) + " inWorld=" + Util.IsInWorld() + " mainMenu=" + Util.IsInMainMenu());
            try
            {
                if (Util.IsInWorld()) { Status = "已在世界中；请先回主菜单"; Logger.LogWarning("[RR] ProxyWarTab entry ignored: already in a world."); return; }
                if (!Util.IsInMainMenu()) { Status = "请先回主菜单"; Logger.LogWarning("[RR] ProxyWarTab entry ignored: not in main menu."); return; }
                if (Net.IsRunning && !Net.IsServer) { Status = "只有 Host 能生成地图"; Logger.LogWarning("[RR] ProxyWarTab entry ignored: client."); return; }
                _autoBuildingMap = false;
                _autoEntryLabel = "ProxyWarTab entry";
                _autoConfirmGate = false;
                if (Net.IsRunning && Net.IsServer)
                {
                    Logger.LogInfo("[RR] ProxyWarTab entry: using existing Host; requesting normal random map.");
                    RequestTutorialArena(false);
                    return;
                }
                _autoTutorialAfterHost = true;
                _autoTutorialNotBefore = Time.unscaledTime + 1.2f;
                Logger.LogInfo("[RR] ProxyWarTab entry: starting TEST Host, then will request normal random map after host is ready.");
                StartTestHost();
            }
            catch (Exception e) { Status = "代理战入口失败: " + e.Message; Logger.LogError("[RR] ProxyWarTab entry failed: " + e); }
        }

        // v0.9: save ONE authored room as room_blueprints/<name>.json (blocks + fluids + full entity state).
        public bool SaveRoomBlueprint(string roomName)
        {
            if (!_currentBuildingMap || _plan == null || _world == null || WorldGeneration.world != _world)
            { Status = "只能对当前建筑地图里的房间手动保存（不是普通随机图）"; return false; }
            bool ok; string msg = RoomBlueprintRuntime.SaveRoom(_plan, roomName, out ok);
            Status = msg;
            if (!ok) Logger.LogWarning("[RR] save room failed: " + msg);
            else Logger.LogInfo("[RR] saved room blueprint: " + msg);
            return ok;
        }

        public int SaveAllRoomBlueprints()
        {
            if (!_currentBuildingMap || _plan == null || _world == null || WorldGeneration.world != _world)
            { Status = "只能对当前建筑地图保存房间"; return 0; }
            int okCount = 0; string last = "";
            foreach (RoomInfo rm in _plan.Rooms)
            {
                bool ok; last = RoomBlueprintRuntime.SaveRoom(_plan, rm.Name, out ok); if (ok) okCount++;
            }
            Status = "已保存 " + okCount + "/" + _plan.Rooms.Count + " 间到 room_blueprints/ · " + last;
            Logger.LogInfo("[RR] save all room blueprints: " + Status);
            return okCount;
        }

        /// <summary>Teleport the local Host player to a room center (used by the building-map room list).</summary>
        public void TeleportToRoom(int roomId)
        {
            try
            {
                if (_plan == null || _world == null || WorldGeneration.world != _world) { Status = "尚未生成地图"; return; }
                if (_sandboxGatePending) { Status = "沙盒正在初始化…等右下角提示就绪后再传送"; return; }
                if (roomId < 0 || roomId >= _plan.Rooms.Count) return;
                RoomInfo rm = _plan.Rooms[roomId];
                Vector2 pos = new Vector2((rm.IX0 + rm.IX1) * 0.5f - 512f, rm.Floor - 512f + 2.0f);
                bool moved = false;
                foreach (ScavPlayer pl in ScavPlayer.AllPlayers)
                {
                    if (pl == null || !pl.IsLocal) continue;
                    bool wasStanding = pl.body != null && pl.body.standing;
                    if (pl.body != null)
                    {
                        pl.body.forceWalk = false;
                        // Together's SetBodyPosition only writes transform.position while standing.
                        // If the body is ragdolled it moves limbs only and physics pulls it right back.
                        // ForceStand() is synchronous (sets standing=true and moves limbs up by a bit).
                        if (!pl.body.standing) pl.body.ForceStand();
                    }
                    pl.Server_TeleportCharacter(pos);
                    // Fly/noclip keeps its own noClipPos and overwrites body.transform.position every frame.
                    // Teleporting the body without moving noClipPos is undone on the very next Update.
                    bool noClipSynced = SynchronizeNoClipAfterTeleport(pl, pos);
                    _teamAssigned.Add(pl.GetInstanceID());
                    moved = true;
                    bool nowStanding = pl.body != null && pl.body.standing;
                    Status = "已传送到 " + rm.Name + " (" + BuildingMapGenerator.SizeLabel(rm.Tier) + ")" + (rm.Tier == "Small" ? " 小=" + rm.Name : "");
                    Logger.LogInfo("[RR] teleport " + pl.playerName + " -> room " + rm.Id + " " + rm.Name + " " + pos.x.ToString("0.0") + "," + pos.y.ToString("0.0") + " standing=" + wasStanding + "->" + nowStanding + " noclip=" + noClipSynced);
                }
                if (!moved) Status = "找不到本地玩家";
            }
            catch (Exception e) { Logger.LogWarning("[RR] TeleportToRoom: " + e.Message); }
        }

        // ConsoleScript's noclip mode has its own free-fly position. Its Update writes that saved position
        // over body.transform.position every frame, undoing a plain teleport. Keep both in sync for local players.
        private static bool SynchronizeNoClipAfterTeleport(ScavPlayer pl, Vector2 pos)
        {
            try
            {
                // ConsoleScript.noClip/noClipPos is a local singleton; never let a remote team mate's
                // spawn assignment move the local Host's noclip camera.
                if (pl == null || !pl.IsLocal) return false;
                ConsoleScript cs = ConsoleScript.instance;
                if (cs == null || !cs.noClip) return false;
                cs.noClipPos = pos;
                if (pl != null && pl.body != null)
                {
                    if (pl.body.rb != null) pl.body.rb.position = pos;
                    pl.body.transform.position = new Vector3(pos.x, pos.y, pl.body.transform.position.z);
                }
                return true;
            }
            catch (Exception e)
            {
                Log.LogWarning("[RR] SyncNoClipAfterTeleport: " + e.Message);
                return false;
            }
        }

        private void EnsureTeams(ArenaPlan p)
        {
            if (!Net.IsServer) return;
            if (p == null) return;
            foreach (ScavPlayer pl in ScavPlayer.AllPlayers)
            {
                if (pl == null) continue;
                int id = pl.GetInstanceID();
                if (_teamAssigned.Contains(id)) continue;
                bool blue = _nextTeam == 0;
                _nextTeam ^= 1;
                try
                {
                    Color24 col = blue ? new Color24(60, 150, 255) : new Color24(255, 80, 80);
                    pl.ApplyNameAndColor(pl.playerName, col);
                    Vector2 pos = TeamSpawn(p, blue, blue ? _blueIndex++ : _redIndex++);
                    if (pl.body != null) { pl.body.forceWalk = false; if (!pl.body.standing) pl.body.ForceStand(); }
                    pl.Server_TeleportCharacter(pos);
                    bool noClipSynced = SynchronizeNoClipAfterTeleport(pl, pos);
                    _teamAssigned.Add(id);
                    Logger.LogInfo("[RR] team " + (blue ? "blue" : "red") + " " + pl.playerName + " -> " + pos.x.ToString("0.0") + "," + pos.y.ToString("0.0") + " noclip=" + noClipSynced);
                }
                catch (Exception e) { Logger.LogWarning("[RR] team assignment for " + pl.playerName + ": " + e.Message); }
            }
        }

        // v0.9: team members spawn in the MIDDLE of their spawn room, never at the outer edges.
        // BlueprintPlacer verified these columns are clear of authored furniture (3 wide, bottom 6 air).
        // Sort by distance to the room centre and deal columns from the middle outwards; wrap to the
        // next row by adding height. The rightmost Blue column stays reserved for the sandbox terminal.
        private static Vector2 TeamSpawn(ArenaPlan p, bool blue, int index)
        {
            RoomInfo rm = blue ? p.Blue : p.Red;
            List<int> xs = blue ? p.BlueSpawnXs : p.RedSpawnXs;
            var cols = new List<int>();
            if (xs != null) foreach (int tx in xs) cols.Add(tx);
            if (blue && cols.Count > 0) cols.RemoveAt(cols.Count - 1); // terminal column, not a spawn
            float centre = (rm.X0 + rm.X1 - 1) * 0.5f;
            cols.Sort((a, b) => { int c = Math.Abs(a - centre).CompareTo(Math.Abs(b - centre)); return c != 0 ? c : a.CompareTo(b); });
            int slots = cols.Count;
            if (slots > 0)
            {
                int col = index % slots;
                int row = index / slots;
                float sx = cols[col] + 0.5f - 512f;
                float sy = rm.Floor - 512f + 2.0f + row * 2.6f;
                return new Vector2(sx, sy);
            }
            // Bare-room fallback: centre-out spacing (never the old left/right edge formulas).
            int fallbackCols = 10;
            int fc = index % fallbackCols;
            float fx = centre + (fc - (fallbackCols - 1) * 0.5f) * 2.4f;
            float fy = rm.Floor - 512f + 2.0f + (index / fallbackCols) * 2.6f;
            return new Vector2(fx - 512f, fy);
        }
    }
}
