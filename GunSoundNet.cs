using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LiteNetLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using CUCoreLib.Networking;
using CasualtiesTogetherUtils;

namespace CU_ServerPilot;

// 0.27.8: Host is the authority for all custom gun sounds.
// - Local FirePostfix plays the shooter's own clip immediately (works even if host missed the packet).
// - Host FirePostfix also starts a native Together voice relay stream for every client.
// - Remote shots are detected on the HOST from Together's own PlayerBodyShoot_VisualsTypeShit call.
//   No client plugin is needed for remote shots; vanilla clients hear the custom clip via the
//   shooter's native vc_output position. A vanilla shooter gets a built-in rifleshot fallback for self.
public static class GunSoundNet
{
    private const string HelloChannel = "cusp.gungear.hello";
    private const string FireReportChannel = "cusp.gungear.fire";
    private const string PlayChannel = "cusp.gungear.play";
    private static readonly Dictionary<uint, float> _modClients = new Dictionary<uint, float>();
    private static readonly HashSet<uint> _helloLogged = new HashSet<uint>();
    private static Harmony _harmony;
    private static bool _installed;
    private static bool _wasInSession;
    private static float _nextHello;
    private static float _nextWarn;
    private static bool _loggedServerPlay;
    private static bool _loggedNativeRelay;
    private static bool _loggedRemoteHook;

    // Native voice relay, constructed on the host and sent with message id CLIENT_VoiceChatBlobRelay.
    private static MethodInfo _encodeVoice;
    private static byte[][][] _voiceOpusFrames;
    private static int _voiceFrameRate;
    private static int _voiceFreqIndex = -1;
    private static int _voiceFrameSamples;
    private sealed class OutVoice
    {
        public ushort Speaker;
        public int Index;
        public int Frame;
        public float NextAt;
        public byte[][] Frames; // non-null for the entrance-music stream (not a gun index)
        public bool IsMusic;
        public string Label;
    }
    private static readonly List<OutVoice> _outVoices = new List<OutVoice>();

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        try
        {
            MultiplayerBridge.RegisterServerHandler(HelloChannel, (Func<uint, JToken, JToken>)OnHello);
            MultiplayerBridge.RegisterServerHandler(FireReportChannel, (Func<uint, JToken, JToken>)OnFireReport);
            MultiplayerBridge.RegisterClientHandler(PlayChannel, (Action<JToken>)OnPlay);
            MethodInfo fire = AccessTools.Method(typeof(GunScript), "Fire");
            MethodInfo visuals = null;
            try
            {
                Type nativePatch = AccessTools.TypeByName("Together.GunScript_Fire_MultiplayerPatch");
                if (nativePatch != null) visuals = AccessTools.Method(nativePatch, "PlayerBodyShoot_VisualsTypeShit");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] GunSoundNet remote hook lookup: " + e.Message); }
            bool patchedFire = false, patchedRemote = false;
            _harmony = new Harmony("com.cuserverpilot.gunsound");
            if (fire != null)
            {
                _harmony.Patch(fire, postfix: new HarmonyMethod(typeof(GunSoundNet).GetMethod("FirePostfix", BindingFlags.NonPublic | BindingFlags.Static)));
                patchedFire = true;
            }
            if (visuals != null)
            {
                try
                {
                    _harmony.Patch(visuals, postfix: new HarmonyMethod(typeof(GunSoundNet).GetMethod("RemoteShootPostfix", BindingFlags.NonPublic | BindingFlags.Static)));
                    patchedRemote = true;
                }
                catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] GunSoundNet remote patch: " + e.Message); }
            }
            try
            {
                Type vc = typeof(Together.Voicechat);
                _encodeVoice = vc.GetMethod("EncodeOffThread", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] GunSoundNet EncodeOffThread lookup: " + e.Message); }
            Plugin.Log.LogInfo("[CU_ServerPilot] GunSoundNet installed: FirePatch=" + patchedFire + ", serverShootHook=" + patchedRemote + ", nativeRelay=" + (_encodeVoice != null) + ", channels=" + HelloChannel + "/" + FireReportChannel + "/" + PlayChannel);
        }
        catch (Exception e) { Plugin.Log.LogError("[CU_ServerPilot] GunSoundNet.Install failed: " + e); }
    }

    public static void Update()
    {
        try
        {
            bool running = MultiplayerBridge.IsAvailable && MultiplayerBridge.IsRunning;
            bool inWorld = Util.IsInWorld() && WorldGeneration.world != null;
            if (!running || !inWorld)
            {
                _outVoices.Clear();
                if (_wasInSession) { _modClients.Clear(); _helloLogged.Clear(); _wasInSession = false; _nextHello = 0f; }
                return;
            }
            _wasInSession = true;
            float now = Time.unscaledTime;
            if (MultiplayerBridge.IsServer)
            {
                if (_modClients.Count > 0)
                {
                    var expired = new List<uint>();
                    foreach (var kv in _modClients) if (now - kv.Value > 6f) expired.Add(kv.Key);
                    for (int i = 0; i < expired.Count; i++) _modClients.Remove(expired[i]);
                }
                PumpOutgoing();
            }
            else if (MultiplayerBridge.IsClient)
            {
                if (Time.unscaledTime >= _nextHello)
                {
                    _nextHello = Time.unscaledTime + 1.5f;
                    MultiplayerBridge.SendToServer(HelloChannel, null, true);
                }
            }
            else _outVoices.Clear();
        }
        catch (Exception e) { WarnLimited("GunSoundNet.Update: " + e.Message); }
    }

    private static float[][] BuildVoiceFrames(AudioClip clip, int rate)
    {
        try
        {
            int channels = Mathf.Max(1, clip.channels);
            float[] raw = new float[clip.samples * channels];
            if (!clip.GetData(raw, 0)) return null;
            float[] mono;
            if (channels == 1) mono = raw;
            else
            {
                mono = new float[clip.samples];
                for (int i = 0; i < mono.Length; i++)
                {
                    float sum = 0f;
                    for (int c = 0; c < channels; c++) sum += raw[i * channels + c];
                    mono[i] = sum / channels;
                }
            }
            float[] res = Together.Voicechat.ResampleVoiceBlob(mono, clip.frequency, rate);
            int frameSize = Together.Voicechat.CalculateFrameSizeForSamplerate(rate);
            if (res == null || res.Length == 0 || frameSize <= 0) return null;
            int count = (res.Length + frameSize - 1) / frameSize;
            float[][] frames = new float[count][];
            for (int i = 0; i < count; i++)
            {
                float[] frame = new float[frameSize];
                Array.Copy(res, i * frameSize, frame, 0, Math.Min(frameSize, res.Length - i * frameSize));
                frames[i] = frame;
            }
            return frames;
        }
        catch (Exception e) { WarnLimited("GunSoundNet.BuildVoiceFrames: " + e.Message); return null; }
    }

    private static bool PrepareVoiceFormat(int rate)
    {
        if (_voiceOpusFrames != null && _voiceFrameRate == rate && _voiceOpusFrames.Length == GunGearPack.GunIds.Length) return _voiceFreqIndex >= 0;
        ushort[] freqs = Together.Voicechat.STANDART_FREQUENCIES;
        int fi = Array.IndexOf(freqs, (ushort)rate);
        if (fi < 0) return false;
        _voiceOpusFrames = new byte[GunGearPack.GunIds.Length][][];
        _voiceFrameRate = rate;
        _voiceFreqIndex = fi;
        _voiceFrameSamples = Together.Voicechat.CalculateFrameSizeForSamplerate(rate);
        return true;
    }

    // 0.27.8: Turn a whole music clip into the same 48k Opus frames used by the native voice relay.
    public static byte[][] EncodeFullClipForVoice(AudioClip clip)
    {
        try
        {
            if (clip == null || _encodeVoice == null) return null;
            int rate = Mathf.Clamp(Together.Voicechat.SAMPLE_RATE, 8000, 48000);
            if (!PrepareVoiceFormat(rate)) return null;
            float[][] raw = BuildVoiceFrames(clip, rate);
            if (raw == null || raw.Length == 0) return null;
            byte[][] encoded = new byte[raw.Length][];
            for (int i = 0; i < raw.Length; i++)
            {
                encoded[i] = _encodeVoice.Invoke(null, new object[] { raw[i] }) as byte[];
                if (encoded[i] == null) return null;
            }
            return encoded;
        }
        catch (Exception e) { WarnLimited("GunSoundNet.EncodeFullClipForVoice: " + e.Message); return null; }
    }

    // Queue an already encoded long clip as a Native Voice stream from speakerId's vc_output.
    public static bool QueueMusicRelay(ushort speakerId, byte[][] frames, string label)
    {
        try
        {
            if (frames == null || frames.Length == 0) return false;
            _outVoices.RemoveAll(v => v.Speaker == speakerId);
            _outVoices.Add(new OutVoice { Speaker = speakerId, Index = -1, Frames = frames, Frame = 0, NextAt = Time.unscaledTime, IsMusic = true, Label = label });
            Plugin.Log.LogInfo("[CU_ServerPilot] EntranceMusic: queue " + label + " speaker=" + speakerId + " frames=" + frames.Length + " rate=" + _voiceFrameRate + " freqIndex=" + _voiceFreqIndex);
            return true;
        }
        catch (Exception e) { WarnLimited("GunSoundNet.QueueMusicRelay: " + e.Message); return false; }
    }

    private static byte[][] GetOpusFrames(int index, int rate)
    {
        if (!PrepareVoiceFormat(rate)) return null;
        if (index < 0 || index >= GunGearPack.GunIds.Length) return null;
        if (_voiceOpusFrames[index] == null)
        {
            AudioClip clip = GunGearPack.FireClip(index);
            if (clip == null) return null;
            float[][] raw = BuildVoiceFrames(clip, rate);
            if (raw == null) return null;
            byte[][] encoded = new byte[raw.Length][];
            for (int i = 0; i < raw.Length; i++)
            {
                encoded[i] = _encodeVoice.Invoke(null, new object[] { raw[i] }) as byte[];
                if (encoded[i] == null) return null;
            }
            _voiceOpusFrames[index] = encoded;
        }
        return _voiceOpusFrames[index];
    }

    private static void SendVoiceFrame(ushort speaker, byte[][] frames, int frame, bool isLast)
    {
        var targetsList = Together.ServerMain.AllClientIdsExceptHost;
        if (targetsList == null || targetsList.Count == 0) return;
        IEnumerable<Together.knetid> targets = targetsList;
        if (frames == null || frame < 0 || frame >= frames.Length) return;
        var writer = Together.Net.CreateWriter((Enum)Together.NetmsgId.CLIENT_VoiceChatBlobRelay);
        writer.Put(speaker);
        writer.Put((byte)_voiceFreqIndex);
        writer.PutBytesWithLength(frames[frame]);
        writer.Put(isLast);
        DeliveryMethod dm = DeliveryMethod.Unreliable;
        if (!_loggedNativeRelay)
        {
            _loggedNativeRelay = true;
            Plugin.Log.LogInfo("[CU_ServerPilot] GunSoundNet: host native relay active; speaker=" + speaker + " rate=" + _voiceFrameRate + " freqIndex=" + _voiceFreqIndex + " frameSamples=" + _voiceFrameSamples + " clients=" + targetsList.Count);
        }
        Together.Net.Server_SendToClients(in dm, in writer, in targets);
    }

    private static void QueueHostRelay(ushort speaker, int index)
    {
        try
        {
            int rate = Mathf.Clamp(Together.Voicechat.SAMPLE_RATE, 8000, 48000);
            if (GetOpusFrames(index, rate) == null) { FallbackModClients(index, Vector2.zero); return; }
            // A new shot from the same speaker replaces their stale tail; rapid automatic fire stays live.
            _outVoices.RemoveAll(v => v.Speaker == speaker);
            _outVoices.Add(new OutVoice { Speaker = speaker, Index = index, Frame = 0, NextAt = Time.unscaledTime });
            PumpOutgoing();
        }
        catch (Exception e) { WarnLimited("GunSoundNet.QueueHostRelay: " + e.Message); }
    }

    private static void PumpOutgoing()
    {
        if (_outVoices.Count == 0) return;
        float now = Time.unscaledTime;
        for (int i = _outVoices.Count - 1; i >= 0; i--)
        {
            OutVoice v = _outVoices[i];
            if (now < v.NextAt) continue;
            byte[][] frames = v.Frames;
            if (frames == null && _voiceOpusFrames != null && v.Index >= 0 && v.Index < _voiceOpusFrames.Length) frames = _voiceOpusFrames[v.Index];
            if (frames == null || v.Frame >= frames.Length) { _outVoices.RemoveAt(i); continue; }
            SendVoiceFrame(v.Speaker, frames, v.Frame, v.Frame == frames.Length - 1);
            v.Frame++;
            float interval = _voiceFrameSamples / (float)_voiceFrameRate;
            v.NextAt += interval;
            if (v.NextAt < now - interval) v.NextAt = now;
            if (v.Frame >= frames.Length) _outVoices.RemoveAt(i);
        }
    }

    private static void FallbackModClients(int index, Vector2 pos)
    {
        try
        {
            if (!MultiplayerBridge.IsAvailable || !MultiplayerBridge.IsRunning) return;
            var snapshot = new List<uint>(_modClients.Keys);
            for (int i = 0; i < snapshot.Count; i++) MultiplayerBridge.SendToClient(snapshot[i], PlayChannel, MakeShot(index, pos), false);
        }
        catch (Exception e) { WarnLimited("GunSoundNet.FallbackModClients: " + e.Message); }
    }

    private static void PlayHostSpatial(int index, Vector2 pos)
    {
        AudioClip clip = GunGearPack.FireClip(index);
        if (clip == null) return;
        Sound.Play(clip, pos, false, true, null, GunGearPack.FireVolume(index), 1f, false, false);
        if (!_loggedServerPlay) { _loggedServerPlay = true; Plugin.Log.LogInfo("[CU_ServerPilot] GunSoundNet: host heard client shot and relayed it. gun=" + GunGearPack.GunIds[index]); }
    }

    // Runs on HOST (and on clients for the vanilla visual relay, but there we do nothing).
    // Together's own ServerReceiver already authenticated the sender and told us the shooter knetid.
    private static void RemoteShootPostfix(Together.knetid shooter_clientid, Together.SyncInfo gun_si, Vector2 gun_barrel_origin, float[] pelletAngles)
    {
        try
        {
            if (!MultiplayerBridge.IsAvailable || !MultiplayerBridge.IsRunning || !MultiplayerBridge.IsServer) return;
            if (gun_si == null) return;
            GunScript gun = gun_si.gun;
            if (gun == null) return;
            Item it = gun.GetComponent<Item>();
            if (it == null) return;
            int index = GunGearPack.GunIndex(it.id);
            if (index < 0) return;
            ushort speaker = shooter_clientid.id;
            PlayHostSpatial(index, gun_barrel_origin);
            QueueHostRelay(speaker, index);
            if (!_loggedRemoteHook) { _loggedRemoteHook = true; Plugin.Log.LogInfo("[CU_ServerPilot] GunSoundNet: host server-hook detected remote gunshot; shooter=" + speaker + " gun=" + it.id); }
            // A vanilla shooter cannot hear their own vc_output (disabled on the local player).
            // Give just that client the built-in rifle sound as a self-only fallback. Modded shooters
            // already hear their own custom clip from their local FirePostfix.
            uint su = speaker;
            if (!_modClients.ContainsKey(su))
            {
                try
                {
                    var only = new List<Together.knetid> { shooter_clientid };
                    Together.ServerMain.Server_AnnounceSound(gun_barrel_origin, "rifleshot", only);
                }
                catch (Exception e) { WarnLimited("GunSoundNet vanilla-self fallback: " + e.Message); }
            }
        }
        catch (Exception e) { WarnLimited("GunSoundNet.RemoteShootPostfix: " + e.Message); }
    }

    private static JToken OnHello(uint sender, JToken payload)
    {
        try
        {
            _modClients[sender] = Time.unscaledTime;
            if (_helloLogged.Add(sender)) Plugin.Log.LogInfo("[CU_ServerPilot] GunSoundNet: client " + sender + " has the gun-audio pack.");
        }
        catch (Exception e) { WarnLimited("GunSoundNet.OnHello: " + e.Message); }
        return null;
    }

    private static JObject MakeShot(int index, Vector2 pos)
    {
        return new JObject { ["g"] = index, ["x"] = pos.x, ["y"] = pos.y };
    }

    private static bool TryReadShot(JToken payload, out int index, out Vector2 pos)
    {
        index = -1; pos = Vector2.zero;
        try
        {
            if (payload == null) return false;
            index = payload.Value<int?>("g") ?? -1;
            if (index < 0 || index >= GunGearPack.GunIds.Length) return false;
            double x = payload.Value<double?>("x") ?? double.NaN;
            double y = payload.Value<double?>("y") ?? double.NaN;
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y)) return false;
            pos = new Vector2(Mathf.Clamp((float)x, -2000f, 2000f), Mathf.Clamp((float)y, -2000f, 2000f));
            return true;
        }
        catch { return false; }
    }

    // Kept only for old same-plugin clients that still send the legacy bridge message.
    private static JToken OnFireReport(uint sender, JToken payload)
    {
        try
        {
            if (!TryReadShot(payload, out int index, out Vector2 pos)) return null;
            _modClients[sender] = Time.unscaledTime;
            PlayHostSpatial(index, pos);
            ushort sp = (ushort)sender;
            _outVoices.RemoveAll(v => v.Speaker == sp);
            QueueHostRelay(sp, index);
        }
        catch (Exception e) { WarnLimited("GunSoundNet.OnFireReport: " + e.Message); }
        return null;
    }

    private static void OnPlay(JToken payload)
    {
        try
        {
            if (!TryReadShot(payload, out int index, out Vector2 pos)) return;
            AudioClip clip = GunGearPack.FireClip(index);
            if (clip == null) return;
            Sound.Play(clip, pos, false, true, null, GunGearPack.FireVolume(index), 1f, false, false);
        }
        catch (Exception e) { WarnLimited("GunSoundNet.OnPlay: " + e.Message); }
    }

    private static void FirePostfix(GunScript __instance)
    {
        try
        {
            if (__instance == null) return;
            Item it = __instance.GetComponent<Item>();
            if (it == null) return;
            int index = GunGearPack.GunIndex(it.id);
            if (index < 0) return;
            AudioClip clip = GunGearPack.FireClip(index);
            if (clip == null) return;
            Vector2 pos = __instance.barrel != null ? (Vector2)__instance.barrel.position : (Vector2)__instance.transform.position;
            // Every plugin-equipped shooter hears their own gun immediately.
            Sound.Play(clip, pos, true, false, null, GunGearPack.FireVolume(index), 1f, false, false);
            if (!MultiplayerBridge.IsAvailable || !MultiplayerBridge.IsRunning) return;
            if (MultiplayerBridge.IsServer)
            {
                // Host's own shot: host played it above, clients receive the same native voice relay.
                var hp = Together.ScavPlayer.LocalPlayer;
                ushort hostSpeaker = hp != null ? hp.playerId.id : (ushort)0;
                QueueHostRelay(hostSpeaker, index);
            }
            // Clients do NOT send their own voice stream anymore: Host detects their Together
            // PlayerBodyShoot server event and relays it for every client, with or without this mod.
        }
        catch (Exception e) { WarnLimited("GunSoundNet.FirePostfix: " + e.Message); }
    }

    private static void WarnLimited(string msg)
    {
        if (Time.unscaledTime < _nextWarn) return;
        _nextWarn = Time.unscaledTime + 5f;
        Plugin.Log.LogWarning("[CU_ServerPilot] " + msg);
    }
}
