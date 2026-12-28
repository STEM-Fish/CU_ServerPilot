using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using Together;
using UnityEngine;

namespace CU_ServerPilot;

// Together 5.5.9 migration: old KrokMP ServerReceiver__ClientCharacterSyncUpdate hook
// is replaced by ScavPlayer.OnPlayerJoined. Gift list and skills stay CU_ServerPilot's own.
public static class MpGifts
{
    private static ConfigEntry<bool> cfgEnabled;
    private static ConfigEntry<bool> cfgSkillEnabled;
    private static ConfigEntry<int> cfgSkillInt;
    private static ConfigEntry<int> cfgSkillRes;
    private static ConfigEntry<int> cfgSkillStr;
    private static ConfigEntry<bool> cfgAnnounce;
    private static readonly HashSet<int> GaveThisSession = new HashSet<int>();
    private static bool _hooked;

    public static void Init(Plugin plugin)
    {
        cfgEnabled = plugin.Config.Bind("MpGifts", "Enabled", true, "联机玩家进服时发放开局道具（与 StartupGifts.GiftItems 共用列表）");
        cfgSkillEnabled = plugin.Config.Bind("Skills", "Enabled", false, "进服时设置玩家初始技能等级");
        cfgSkillInt = plugin.Config.Bind("Skills", "INT", 1, "初始智力等级");
        cfgSkillRes = plugin.Config.Bind("Skills", "RES", 1, "初始抗性等级");
        cfgSkillStr = plugin.Config.Bind("Skills", "STR", 1, "初始力量等级");
        cfgAnnounce = plugin.Config.Bind("MpGifts", "AnnounceGift", true, "发放初始物资时在聊天框广播提示");
        try
        {
            ScavPlayer.OnPlayerJoined += OnPlayerJoined;
            _hooked = true;
            Plugin.Log.LogInfo("[CU_ServerPilot] Together 进服发道具: 已订阅 ScavPlayer.OnPlayerJoined");
        }
        catch (Exception e) { Plugin.Log.LogError("[CU_ServerPilot] Together 进服事件订阅失败: " + e); }
    }

    public static bool GetSkillEnabled() => cfgSkillEnabled?.Value ?? false;
    public static void SetSkillEnabled(bool v) { if (cfgSkillEnabled != null) cfgSkillEnabled.Value = v; }
    public static int GetSkill(string name) => name switch
    {
        "INT" => cfgSkillInt?.Value ?? 1,
        "RES" => cfgSkillRes?.Value ?? 1,
        "STR" => cfgSkillStr?.Value ?? 1,
        _ => 1
    };
    public static void SetSkillValues(int intV, int resV, int strV)
    {
        if (cfgSkillInt != null) cfgSkillInt.Value = intV;
        if (cfgSkillRes != null) cfgSkillRes.Value = resV;
        if (cfgSkillStr != null) cfgSkillStr.Value = strV;
    }
    public static bool GetAnnounce() => cfgAnnounce?.Value ?? true;
    public static void SetAnnounce(bool v) { if (cfgAnnounce != null) cfgAnnounce.Value = v; }

    private static void OnPlayerJoined(ScavPlayer plr)
    {
        try
        {
            if (!cfgEnabled.Value) return;
            if (plr == null || !Net.IsRunning || !Net.IsServer) return;
            if (plr == ScavPlayer.LocalPlayer) return;
            if (!GaveThisSession.Add(plr.GetInstanceID())) return;
            Body body = plr.body;
            if (body == null) { Plugin.Log.LogWarning("[CU_ServerPilot] 进服玩家还没有 Body，跳过发道具: " + plr.playerName); return; }
            if (cfgSkillEnabled.Value) ApplySkills(body);
            CustomMoodles.ApplyJoinMoodles(body);
            var items = StartupGifts.GetGiftItems();
            int ok = 0;
            if (items.Length > 0)
            {
                Plugin.Log.LogInfo("[CU_ServerPilot] 联机玩家进服 (" + plr.playerName + ")，发放开局道具: " + string.Join(", ", items));
                ok = StartupGifts.GiveGiftsToBody(body);
                Plugin.Log.LogInfo("[CU_ServerPilot] 进服发放完成: 成功 " + ok + " / " + items.Length);
            }
            if (cfgAnnounce.Value && items.Length > 0)
            {
                try { Chat.Server_ChatAnnouncement("[服务器] 玩家 " + plr.playerName + " 初始物资已给出"); }
                catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] 广播失败: " + e.Message); }
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] Together 进服发道具失败: " + e); }
    }

    private static void ApplySkills(Body body)
    {
        try
        {
            var skills = body.GetComponent<Skills>();
            if (skills == null) { Plugin.Log.LogWarning("[CU_ServerPilot] 玩家 Body 没有 Skills 组件"); return; }
            skills.INT = cfgSkillInt.Value; skills.RES = cfgSkillRes.Value; skills.STR = cfgSkillStr.Value; skills.UpdateExpBoundaries();
            Plugin.Log.LogInfo("[CU_ServerPilot] 已设置技能 INT=" + skills.INT + " RES=" + skills.RES + " STR=" + skills.STR);
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] 设置技能失败: " + e.Message); }
    }
}