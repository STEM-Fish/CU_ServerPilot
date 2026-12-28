using System;
using UnityEngine;

namespace CU_ServerPilot;

// 0.27.8: normal-mode entrance music. One random player per team acts as the positional
// "speaker": the host plays the clip locally at their body, while the same audio is encoded
// as native Together voice frames and relayed from that speaker's vc_output to all clients.
public static class EntranceMusic
{
    private const float HostVolume = 0.95f;
    private static AudioClip _blueClip;
    private static AudioClip _redClip;
    private static byte[][] _blueFrames;
    private static byte[][] _redFrames;
    private static bool _tried;
    private static bool _warned;

    private static void EnsureClips()
    {
        if (_tried) return;
        _tried = true;
        try
        {
            _blueClip = GunGearPack.LoadClip("blue_music.f32", "cusp_entrance_blue");
            _redClip = GunGearPack.LoadClip("red_music.f32", "cusp_entrance_red");
            Plugin.Log.LogInfo("[CU_ServerPilot] EntranceMusic: clips blue=" + (_blueClip != null ? _blueClip.samples.ToString() + " samples" : "null") + ", red=" + (_redClip != null ? _redClip.samples.ToString() + " samples" : "null"));
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] EntranceMusic load: " + e.Message); }
    }

    // Called ONLY by the host when a normal (non-reinforcement) match starts.
    public static void HostPlayForTeam(int team, Together.ScavPlayer pl, string playerName)
    {
        try
        {
            if (pl == null || pl.body == null) return;
            EnsureClips();
            AudioClip clip = team == 2 ? _redClip : _blueClip;
            byte[][] frames = team == 2 ? _redFrames : _blueFrames;
            if (clip == null) return;
            string teamName = team == 2 ? "红队" : "蓝队";
            if (frames == null)
            {
                frames = GunSoundNet.EncodeFullClipForVoice(clip);
                if (frames == null)
                {
                    if (!_warned) { _warned = true; Plugin.Log.LogWarning("[CU_ServerPilot] EntranceMusic: could not encode " + teamName + " clip (voice format unavailable)"); }
                    return;
                }
                if (team == 2) _redFrames = frames; else _blueFrames = frames;
            }
            ushort speakerId = pl.playerId.id;
            Vector2 pos = (Vector2)pl.body.transform.position;
            // Host self-hearing. Clients receive the same clip via native voice (speaker's vc_output).
            Sound.Play(clip, pos, false, true, null, HostVolume, 1f, false, false);
            bool queued = GunSoundNet.QueueMusicRelay(speakerId, frames, teamName);
            Plugin.Log.LogInfo("[CU_ServerPilot] EntranceMusic: match-mode lucky " + teamName + " player=" + playerName + " id=" + speakerId + " pos=" + pos + " duration=" + ((float)clip.samples / clip.frequency).ToString("0.0") + "s frames=" + frames.Length + " hostLocal=True queued=" + queued);
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] EntranceMusic.HostPlayForTeam: " + e.Message); }
    }
}
