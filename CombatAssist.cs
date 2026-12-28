using BepInEx.Configuration;
using UnityEngine;

namespace CU_ServerPilot;

// ============================================================================
//  CombatAssist - 战斗辅助
//  ---------------------------------------------------------------------------
//  启用后，按 R 键给主手枪械"拉栓"（GunScript.TryRack()），无需拖拽鼠标。
//
//  v0.10.7: 按一次拉一次（GetKeyDown 只在按下瞬间触发一次，长按不会重复）。
// ============================================================================

public static class CombatAssist
{
    private static ConfigEntry<bool> cfgEnabled;

    public static void Init(Plugin plugin)
    {
        cfgEnabled = plugin.Config.Bind("CombatAssist", "Enabled", false, "启用后按 R 键给主手枪械拉栓");
    }

    public static bool GetEnabled() => cfgEnabled?.Value ?? false;
    public static void SetEnabled(bool v) { if (cfgEnabled != null) cfgEnabled.Value = v; }

    public static void Update()
    {
        if (!GetEnabled()) return;
        // GetKeyDown：只在按下瞬间触发一次，长按不会重复触发
        if (!Input.GetKeyDown(KeyCode.R)) return;

        var body = PlayerCamera.main?.body;
        var gun = GetMainGun();
        if (gun == null) return;

        // The vanilla PlayerCamera.Update already calls GunRack() for charType==1 when its
        // "marksmanrack" bind is R (the user rebound it from E to R). Calling TryRack() here as
        // well would toggle racked=true then immediately false — i.e. two racks per key press.
        // When the vanilla path owns R, leave it alone and let it do exactly one rack.
        if (body != null && body.charType == 1 && KeyBinds.GetBind("marksmanrack") == KeyCode.R)
            return;

        gun.TryRack();
        Plugin.Log.LogInfo("[CU_ServerPilot] R 键：已拉栓（CombatAssist）");
    }

    private static GunScript GetMainGun()
    {
        var body = PlayerCamera.main?.body;
        var item = body?.GetItem(0);
        return item?.GetComponent<GunScript>();
    }
}
