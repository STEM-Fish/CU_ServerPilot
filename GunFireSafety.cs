using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using CUCoreLib.Networking;

namespace CU_ServerPilot;

// 0.27.20: two-layer anti wall-peeking guard.
// 1) Local shooter (host or a client with this plugin): before GunScript.Fire, if the
//    line torso -> barrel.position crosses a Ground tile, temporarily move the barrel
//    back to the wall surface for this shot. Together's postfix then both raycasts and
//    reports from the clamped point. A Finalizer restores the real barrel position.
// 2) Host validates vanilla-client shots: ServerValidateShootHit is a stub in Together
//    5.5.11 that always returns true. We reject a hit if the reported muzzle originates
//    behind Ground relative to the shooter's torso. This prevents a vanilla client from
//    poking the barrel through a wall and damaging someone behind cover.
public static class GunFireSafety
{
    private static Harmony _harmony;
    private static bool _installed;
    private static int _groundMask = -1;
    private static int _clampedCount;
    private static float _nextClampLog;
    private static float _nextRejectLog;
    private static readonly Dictionary<int, float> _nextWallNotice = new Dictionary<int, float>();
    private static readonly Dictionary<GunScript, Vector3> _saved = new Dictionary<GunScript, Vector3>();

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        bool patchedFire = false, patchedValidate = false;
        try
        {
            _groundMask = LayerMask.GetMask("Ground");
            _harmony = new Harmony("com.cuserverpilot.gunfiresafety");
            MethodInfo fire = AccessTools.Method(typeof(GunScript), "Fire");
            if (fire != null)
            {
                try
                {
                    MethodInfo pre = typeof(GunFireSafety).GetMethod("FirePrefix", BindingFlags.Static | BindingFlags.NonPublic);
                    MethodInfo fin = typeof(GunFireSafety).GetMethod("FireFinalizer", BindingFlags.Static | BindingFlags.NonPublic);
                    _harmony.Patch(fire, prefix: new HarmonyMethod(pre), finalizer: new HarmonyMethod(fin));
                    patchedFire = true;
                }
                catch (Exception e) { Plugin.Log.LogWarning("[GunFireSafety] Fire patch: " + e.Message); }
            }
            try
            {
                Type nativePatch = AccessTools.TypeByName("Together.GunScript_Fire_MultiplayerPatch");
                MethodInfo validate = nativePatch != null ? AccessTools.Method(nativePatch, "ServerValidateShootHit") : null;
                if (validate != null)
                {
                    MethodInfo post = typeof(GunFireSafety).GetMethod("ServerValidatePostfix", BindingFlags.Static | BindingFlags.NonPublic);
                    _harmony.Patch(validate, postfix: new HarmonyMethod(post));
                    patchedValidate = true;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[GunFireSafety] ServerValidateShootHit patch: " + e.Message); }
            Plugin.Log.LogInfo("[GunFireSafety] installed localClamp=" + patchedFire + ", hostWallValidation=" + patchedValidate + ", GroundMask=" + _groundMask);
        }
        catch (Exception e) { Plugin.Log.LogError("[GunFireSafety] Install failed: " + e); }
    }

    // Point inside the shooter: use the upper-torso centre when possible, not the feet.
    private static Vector2 ShooterOrigin(Body b)
    {
        try
        {
            if (b != null && b.limbs != null)
            {
                int i = (int)Body.LimbNum.UpTorso;
                if (i >= 0 && i < b.limbs.Length && b.limbs[i] != null) return (Vector2)b.limbs[i].transform.position;
            }
        }
        catch { }
        return b != null ? (Vector2)b.transform.position : Vector2.zero;
    }

    private static bool FirstWallBetween(Vector2 from, Vector2 to, out RaycastHit2D hit)
    {
        hit = default(RaycastHit2D);
        if (_groundMask <= 0) _groundMask = LayerMask.GetMask("Ground");
        if (_groundMask <= 0) return false;
        float dist = Vector2.Distance(from, to);
        if (dist < 0.1f) return false;
        try
        {
            RaycastHit2D[] hs = Physics2D.LinecastAll(from, to, _groundMask);
            float best = float.MaxValue;
            for (int i = 0; i < hs.Length; i++)
            {
                RaycastHit2D h = hs[i];
                if (h.collider == null) continue;
                float d = h.distance;
                if (d > 0.02f && d < dist - 0.08f && d < best) { best = d; hit = h; }
            }
            return best < float.MaxValue;
        }
        catch { return false; }
    }

    // Runs before original Fire, Together's transpiler and Together's postfix all use __instance.barrel.
    private static void FirePrefix(GunScript __instance, bool suicide)
    {
        try
        {
            if (suicide || __instance == null || __instance.barrel == null) return;
            // This local clamp is for the four custom guns; host validation still covers any gun for remote players.
            Item item = __instance.GetComponent<Item>();
            if (item == null || GunGearPack.GunIndex(item.id) < 0) return;
            if (_saved.ContainsKey(__instance)) return; // nested/re-entrant call: keep the first (already safe) position
            // Clients are handled by the HOST validation (so the host can send a private warning).
            // Only the host's own shots bypass ServerValidateShootHit and need this local clamp.
            if (!MultiplayerBridge.IsRunning || !MultiplayerBridge.IsServer) return;
            if (PlayerCamera.main == null || PlayerCamera.main.body == null) return;
            Vector2 from = ShooterOrigin(PlayerCamera.main.body);
            Vector2 to = __instance.barrel.position;
            RaycastHit2D h;
            if (!FirstWallBetween(from, to, out h)) return;
            Vector2 dir = (to - from).normalized;
            Vector2 safe = h.point - dir * 0.12f;
            if (Vector2.Distance(from, safe) < 0.15f) return;
            Vector3 old = __instance.barrel.position;
            _saved[__instance] = old;
            __instance.barrel.position = new Vector3(safe.x, safe.y, old.z);
            _clampedCount++;
            NotifyWallBlocked(Together.ScavPlayer.LocalPlayer);
            if (Time.unscaledTime >= _nextClampLog)
            {
                _nextClampLog = Time.unscaledTime + 1f;
                Plugin.Log.LogInfo("[GunFireSafety] local muzzle clamped gun=" + item.id + " from=" + F2(old) + " to=" + F2(safe) + " wall=" + (h.collider != null ? h.collider.name : "?") + " clampedTotal=" + _clampedCount);
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("[GunFireSafety] FirePrefix: " + e.Message); }
    }

    private static Exception FireFinalizer(GunScript __instance, Exception __exception)
    {
        try
        {
            Vector3 old;
            if (__instance != null && _saved.TryGetValue(__instance, out old))
            {
                _saved.Remove(__instance);
                if (__instance.barrel != null) __instance.barrel.position = old;
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("[GunFireSafety] FireFinalizer: " + e.Message); }
        return __exception;
    }

    // Host-side validation for shots arriving from clients. Together's original method is a
    // return-true stub in 5.5.11, so this postfix is the actual wall-origin gate.
    private static void ServerValidatePostfix(Together.TrackerGunScript gst, Vector2 gun_barrelpos, Vector2 gun_direction,
        List<Limb> limbs_hit, List<Together.SyncInfo> buildings_hit, ref bool __result)
    {
        if (!__result) return;
        try
        {
            int hits = (limbs_hit != null ? limbs_hit.Count : 0) + (buildings_hit != null ? buildings_hit.Count : 0);
            Body b = gst != null ? gst.body : null;
            if (b == null) return;
            Vector2 from = ShooterOrigin(b);
            RaycastHit2D wall;
            if (!FirstWallBetween(from, gun_barrelpos, out wall)) return;
            // This is a wall-behind shot even if it missed. Reject it from the network path and
            // warn only the shooter (the warning itself is a targeted Chat message, not public).
            __result = false;
            NotifyWallBlocked(FindPlayerForBody(b));
            if (Time.unscaledTime >= _nextRejectLog)
            {
                _nextRejectLog = Time.unscaledTime + 1f;
                Plugin.Log.LogWarning("[GunFireSafety] REJECT wall-behind shot: shooter=" + (b.gameObject != null ? b.gameObject.name : "?") + " muzzle=" + F2(gun_barrelpos) + " torso=" + F2(from) + " wall=" + (wall.collider != null ? wall.collider.name : "?") + " hits=" + hits);
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("[GunFireSafety] ServerValidatePostfix: " + e.Message); }
    }

    private static Together.ScavPlayer FindPlayerForBody(Body b)
    {
        try
        {
            foreach (Together.ScavPlayer p in Together.ScavPlayer.AllPlayers)
                if (p != null && p.body == b) return p;
        }
        catch { }
        return null;
    }

    // Private, single-recipient warning only. The target list contains only the shooter's knetid.
    private static void NotifyWallBlocked(Together.ScavPlayer pl)
    {
        if (pl == null) return;
        try
        {
            int id = pl.playerId.id;
            float now = Time.unscaledTime;
            float prev;
            if (_nextWallNotice.TryGetValue(id, out prev) && now < prev) return;
            _nextWallNotice[id] = now + 1.2f;
            var targets = new List<Together.knetid> { pl.playerId };
            Together.Chat.Server_ChatAnnouncement("代理战争", "",
                "<color=#ffcc66><b>【禁穿墙】</b></color> 枪口被掩体挡住了，不能隔墙射击。",
                targets);
        }
        catch (Exception e) { Plugin.Log.LogWarning("[GunFireSafety] notify: " + e.Message); }
    }

    private static string F2(Vector2 v) { return "(" + v.x.ToString("0.00") + "," + v.y.ToString("0.00") + ")"; }
}
