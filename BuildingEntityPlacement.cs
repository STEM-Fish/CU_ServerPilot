using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;

namespace CU_ServerPilot;

// 本模块只生成原版 Resources 里的真实 BuildingEntity 预设（含原脚本），
// 与 DecorSpawner 的「幽灵装饰」（剥交互/挂 DecorTag）是两条不同的路线。
// 服务器放置后走 Together.NetObjectRegistry.SafeNewGO（原版预注册），
// 未装 CU_ServerPilot 的 Together 客户端也能看到。

public sealed class BuildingEntityEntry
{
    public string Prefab;
    public string Display;
    public string Category;   // 照明 / 植被 / 机关 / 设施
    public float Lift;        // 相对光标所在格下边界的 Y 偏移（沿用原版生成偏移）
    public string Aliases;   // 额外搜索词

    public BuildingEntityEntry(string prefab, string display, string category, float lift, string aliases = null)
    {
        Prefab = prefab; Display = display; Category = category; Lift = lift; Aliases = aliases ?? "";
    }
}

public static class BuildingEntityPlacement
{
    private static List<BuildingEntityEntry> _all;

    public static List<BuildingEntityEntry> GetAll()
    {
        if (_all != null) return _all;
        _all = new List<BuildingEntityEntry>
        {
            // 照明：全部保持 prefab 原生旋转（LifePodLight 原始 Z=180°，因此灯罩朝下）
            new BuildingEntityEntry("lifepodlight", "照明灯", "照明", 0.5f, "灯 lamp light"),
            new BuildingEntityEntry("emissivecrystal", "发光水晶", "照明", 0.5f, "晶体 crystal 灯"),
            new BuildingEntityEntry("mushlight", "发光蘑菇", "照明", 1.1f, "蘑菇 灯 shroom"),

            // 植被：Y 偏移沿用原版 WorldGeneration.DistributeEntities 的 spawnYOffset
            new BuildingEntityEntry("glowplant", "发光草", "植被", 1.25f, "发光植物 plant"),
            new BuildingEntityEntry("geotree", "地菱树", "植被", 3.0f, "地生树 树 tree"),
            new BuildingEntityEntry("stoneplant", "石生花", "植被", 1.9f, "stone flower"),
            new BuildingEntityEntry("ceilingrye", "垂麦", "植被", 1.0f, "ceil rye"),
            new BuildingEntityEntry("hydreed", "水芦", "植被", 2.6f, "hydreed reed"),
            new BuildingEntityEntry("bananaplant", "香蕉草", "植被", 0.4f, "banana"),
            new BuildingEntityEntry("brownshroom", "棕蘑菇", "植被", 0.9f, "shroom"),
            new BuildingEntityEntry("crimsonbush", "猩红灌木丛", "植被", 0.5f, "猩红灌木 猩红灌木丛 crimson bush crimsonbush"),
            new BuildingEntityEntry("crimsontree", "猩红树", "植被", 2.5f, "猩红树 猩红树林 crimson tree crimsontree"),
            new BuildingEntityEntry("drybush", "干枯灌木丛", "植被", 0.5f, "干枯灌木丛 干枯灌木 枯灌木 dry bush drybush"),
            new BuildingEntityEntry("frigiant", "寒霜草", "植被", 0.5f, "frigid frost"),
            new BuildingEntityEntry("icestalagmite", "冰笋", "植被", 0.5f, "ice stalagmite"),
            new BuildingEntityEntry("mushroomtree", "蘑菇树", "植被", 2.5f, "shroomtree"),
            new BuildingEntityEntry("mushroomplatform", "蘑菇平台", "植被", 0.5f, "mush platform"),
            new BuildingEntityEntry("mushroomdropper", "落盖菇", "植被", 0.5f, "mushroom drop"),
            new BuildingEntityEntry("sandrose", "沙玫瑰", "植被", 0.5f, "sand rose"),
            new BuildingEntityEntry("wallflower", "壁花", "植被", 0.5f, "wall flower"),
            new BuildingEntityEntry("pop", "炮果草", "植被", 0.5f, "pop plant"),
            new BuildingEntityEntry("stalagmite", "石笋", "植被", 0.5f, "stone spike"),
            new BuildingEntityEntry("stalagmitedark", "暗石笋", "植被", 0.5f, "dark spike"),
            new BuildingEntityEntry("bloodcrystal", "血晶", "植被", 2.0f, "crystal 水晶"),
            new BuildingEntityEntry("corecrystal", "核心水晶", "植被", 2.0f, "crystal 水晶"),
            new BuildingEntityEntry("digestioncrystal", "消化水晶", "植被", 2.0f, "crystal 水晶"),
            new BuildingEntityEntry("oxygencrystal", "氧气水晶", "植被", 2.0f, "crystal 水晶"),
            new BuildingEntityEntry("reliefcrystal", "舒缓水晶", "植被", 2.0f, "crystal 水晶"),
            new BuildingEntityEntry("soothingcrystal", "安抚水晶", "植被", 2.0f, "crystal 水晶"),
            new BuildingEntityEntry("turbulentcrystal", "湍流水晶", "植被", 2.0f, "crystal 水晶"),
            new BuildingEntityEntry("drillpodbroken", "损毁的钻探舱", "植被", 0.5f, "drill pod broken"),
            new BuildingEntityEntry("highpowereddrillpodbroken", "损毁的强化钻探舱", "植被", 0.5f, "high powered drill pod"),

            // 机关：原版脚本会把它们当作真的地雷/铁丝网，注意别在脚下测试。
            new BuildingEntityEntry("landmine", "地雷", "机关", 0.4f, "mine 爆炸 陷阱"),
            new BuildingEntityEntry("barbedwirefence", "铁丝网", "机关", 4.8f, "barbed wire fence"),
            new BuildingEntityEntry("grate", "格栅", "机关", 0.5f, "grating"),

            // 设施：带原版交互脚本，放下去的箱子/终端不是幽灵装饰。
            new BuildingEntityEntry("containercrate", "物资箱", "设施", 0.5f, "container crate 箱子"),
            new BuildingEntityEntry("medcrate", "医疗物资箱", "设施", 0.5f, "med crate 医疗"),
            new BuildingEntityEntry("foodbox", "食物箱", "设施", 0.5f, "food box 食物"),
            new BuildingEntityEntry("dropcapsule", "空投舱", "设施", 0.5f, "drop capsule"),
            new BuildingEntityEntry("lifepodchest", "维生舱箱子", "设施", 0.5f, "lifepod chest"),
            new BuildingEntityEntry("lifepodheater", "维生舱加热器", "设施", 0.5f, "heater 加热"),
            new BuildingEntityEntry("lavalamp", "熔灯草", "设施", 1.1f, "lava lamp heater"),
            new BuildingEntityEntry("lifepodshower", "维生舱淋浴器", "设施", 0.5f, "shower"),
            new BuildingEntityEntry("lifepodpump", "维生舱泵", "设施", 0.5f, "pump"),
            new BuildingEntityEntry("rechargingstation", "充电站", "设施", 0.5f, "recharge station battery"),
            new BuildingEntityEntry("medicalstation", "医疗站", "设施", 0.5f, "medical station"),
            new BuildingEntityEntry("terminal", "终端", "设施", 0.5f, "terminal"),
            new BuildingEntityEntry("bioterminal", "生物识别终端", "设施", 0.5f, "bio terminal"),
            new BuildingEntityEntry("reinforceddoor", "加固门", "设施", 0.5f, "door 门"),
            new BuildingEntityEntry("shuttledoor", "舱门", "设施", 0.5f, "shuttle door"),
            new BuildingEntityEntry("shuttleelevator", "电梯", "设施", 0.5f, "shuttle elevator"),
            // 2026-12-22 补齐：全量 118 个根 BuildingEntity prefab。
            // v0.20: missing 67 covered; display names from Locale where useful, ambiguous official names clarified.
            // Components mark source roles: traps, wildlife, radioactives, climbables and structures.
            new BuildingEntityEntry("animalcorpse", "动物尸体", "尸体", 0.0f, "animal corpse"),
            new BuildingEntityEntry("beartrap", "捕兽夹", "机关", 1.0f, "老旧机械 bear trap"),
            new BuildingEntityEntry("bloodsuckerden", "血蛭巢", "敌人", 8.0f, "blood sucker den"),
            new BuildingEntityEntry("bouncecap", "弹力菇", "植被", 1.5f, "bounce cap"),
            new BuildingEntityEntry("cactus", "仙人掌", "植被", 2.1f, "cactus"),
            new BuildingEntityEntry("cavetick", "洞穴蜱虫", "敌人", 0.5f, "cave tick"),
            new BuildingEntityEntry("ceilingturret", "顶置炮塔", "敌人", 1.25f, "ceiling turret"),
            new BuildingEntityEntry("ceilingturretslim", "轻型顶置炮塔", "敌人", 0.5f, "ceiling turret slim"),
            new BuildingEntityEntry("climbingropeextended", "攀爬绳", "攀援", 0.5f, "rope climbing 攀爬"),
            new BuildingEntityEntry("coil", "线圈", "机关", 2.0f, "coil electric 电"),
            new BuildingEntityEntry("coldpuff", "霜囊菌", "植被", 1.0f, "cold puff"),
            new BuildingEntityEntry("corpse", "尸体", "尸体", 0.0f, "corpse"),
            new BuildingEntityEntry("crystalbig", "大型水晶", "植被", 0.5f, "crystal big 水晶"),
            new BuildingEntityEntry("crystalenemy", "显现体", "敌人", 0.5f, "crystal enemy"),
            new BuildingEntityEntry("crystalmassive", "巨型水晶", "植被", 0.5f, "crystal massive 水晶"),
            new BuildingEntityEntry("crystalmedium", "中型水晶", "植被", 0.5f, "crystal medium 水晶"),
            new BuildingEntityEntry("crystalmini", "迷你水晶", "植被", 0.5f, "crystal mini 水晶"),
            new BuildingEntityEntry("crystalsmall", "小型水晶", "植被", 0.5f, "crystal small 水晶"),
            new BuildingEntityEntry("drillpod", "钻探舱", "设施", 0.0f, "drill pod"),
            new BuildingEntityEntry("fan", "风扇陷阱", "机关", 0.625f, "老旧机械 fan trap"),
            new BuildingEntityEntry("fungalibungali", "辐菌丛", "植被", 0.5f, "fungi 辐射"),
            new BuildingEntityEntry("geyser", "间歇泉", "环境", 0.6f, "geyser"),
            new BuildingEntityEntry("glassshards", "玻璃碎片", "机关", 0.5f, "glass shards"),
            new BuildingEntityEntry("glowshroom", "辐光菇", "植被", 1.0f, "glow shroom 辐射"),
            new BuildingEntityEntry("grabberplant", "抓缠草", "植被", 0.0f, "grabber plant"),
            new BuildingEntityEntry("grabbershroom", "抓缠菇", "植被", 1.8f, "grabber shroom"),
            new BuildingEntityEntry("guard", "员工", "敌人", 0.5f, "guard 守卫"),
            new BuildingEntityEntry("gunmine", "枪地雷", "机关", 0.0f, "gun mine"),
            new BuildingEntityEntry("heatfern", "热蕨", "植被", 1.8f, "heat fern"),
            new BuildingEntityEntry("highpowereddrillpod", "大功率钻探舱", "设施", 0.5f, "powered drill pod"),
            new BuildingEntityEntry("icestalactite", "冰锥", "机关", 0.5f, "ice stalactite"),
            new BuildingEntityEntry("jumppad", "弹射跳板", "机关", 0.0f, "老旧机械 jump pad"),
            new BuildingEntityEntry("ladder", "梯子", "攀援", 0.5f, "ladder climb 攀爬"),
            new BuildingEntityEntry("laserdrone", "激光无人机", "敌人", 2.0f, "laser drone 官方误译物资箱"),
            new BuildingEntityEntry("lavageyser", "熔岩间歇泉", "环境", 0.5f, "lava geyser"),
            new BuildingEntityEntry("leadbush", "铅灌丛", "植被", 0.6f, "lead bush"),
            new BuildingEntityEntry("lorenote", "幸存者笔记", "设施", 0.5f, "lore note 笔记"),
            new BuildingEntityEntry("oilpipe", "废液管", "环境", 0.5f, "oil pipe"),
            new BuildingEntityEntry("overgrowntick", "巨型蜱虫", "敌人", 4.8f, "overgrown tick"),
            new BuildingEntityEntry("piston", "活塞", "机关", 3.125f, "老旧机械 piston"),
            new BuildingEntityEntry("pistonleft", "左向活塞", "机关", 2.0f, "piston"),
            new BuildingEntityEntry("pistonright", "右向活塞", "机关", 2.0f, "piston"),
            new BuildingEntityEntry("pussack", "脓血袋", "植被", 1.0f, "pus sack"),
            new BuildingEntityEntry("radbarrel", "核废料桶", "危险品", 1.5f, "桶 rad barrel 辐射"),
            new BuildingEntityEntry("sawblade", "圆锯片", "机关", 0.0f, "saw blade"),
            new BuildingEntityEntry("scrapeater", "废料吞噬者", "敌人", 0.5f, "scrap eater"),
            new BuildingEntityEntry("shadecrawler", "暗影爬行者", "敌人", 2.0f, "shade crawler"),
            new BuildingEntityEntry("sidestabber", "穿刺菇", "植被", 0.0f, "spike stabber"),
            new BuildingEntityEntry("sidestabberflip", "倒向穿刺菇", "植被", 0.0f, "spike stabber flip"),
            new BuildingEntityEntry("skullcrusher", "碎颅者", "机关", 1.0f, "skull crusher"),
            new BuildingEntityEntry("snowstrider", "雪行者", "敌人", 4.8f, "snow strider"),
            new BuildingEntityEntry("soundcannon", "音波炮", "机关", 1.0f, "sound cannon"),
            new BuildingEntityEntry("spaceheater", "离子加热器", "设施", 0.5f, "space heater 辐射"),
            new BuildingEntityEntry("spentfuel", "废弃燃料", "危险品", 1.875f, "spent fuel 辐射"),
            new BuildingEntityEntry("spicevine", "辛香藤", "攀援", 3.0f, "vine 藤蔓 可爬"),
            new BuildingEntityEntry("spicevineceiling", "顶挂辛香藤", "攀援", 3.0f, "ceiling vine 藤蔓"),
            new BuildingEntityEntry("spikestabber", "尖刺陷阱", "机关", 0.0f, "老旧机械 spike stabber"),
            new BuildingEntityEntry("stalactite", "钟乳石", "机关", 0.5f, "stalactite"),
            new BuildingEntityEntry("techball", "球舱", "机关", 0.5f, "techball"),
            new BuildingEntityEntry("thornbackelder", "棘背兽长老", "敌人", 0.5f, "thornback elder"),
            new BuildingEntityEntry("thornbackyoung", "棘背兽", "敌人", 4.8f, "thornback young"),
            new BuildingEntityEntry("trader1", "商人 1", "设施", 0.5f, "trader 商人"),
            new BuildingEntityEntry("trader2", "商人 2", "设施", 0.5f, "trader 商人"),
            new BuildingEntityEntry("trader3", "商人 3", "设施", 0.5f, "trader 商人"),
            new BuildingEntityEntry("turret", "炮塔", "敌人", 0.5f, "turret"),
            new BuildingEntityEntry("tutorialcraftingbutton", "重置按钮", "设施", 0.5f, "tutorial button"),
            new BuildingEntityEntry("wallbiter", "沙行兽", "敌人", 4.8f, "wall biter"),
        };
        return _all;
    }

    public static BuildingEntityEntry Find(string prefab)
    {
        if (string.IsNullOrEmpty(prefab)) return null;
        foreach (var e in GetAll()) if (e.Prefab == prefab) return e;
        return null;
    }

    // 在光标周围按由近到远的方格环找实心块，找其作 BuildingEntity.blockPlacedOn。
    // 这个字段只用于 requireGround 的 CheckSeating()，并不要求正下方；所以吊灯也可以有锚点。
    private static bool FindAnchor(WorldGeneration world, Vector2Int grid, out Vector2Int anchor)
    {
        anchor = default;
        int ww = (int)world.width, wh = (int)world.height;
        for (int r = 1; r <= 8; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                    int x = grid.x + dx, y = grid.y + dy;
                    if (x < 0 || y < 0 || x >= ww || y >= wh) continue;
                    if (world.GetBlock(new Vector2Int(x, y)) != 0)
                    {
                        anchor = new Vector2Int(x, y);
                        return true;
                    }
                }
            }
        }
        return false;
    }

    // 右键时调用：在鼠标当前空方格放置一个原版建筑实体。
    // Ladder / climbing rope need explicit Climbable geometry before Climbable.Start runs.
    // Without points they have no climb path; without a server announcement Together's
    // client-side ghost sweeper can delete a fresh ladder.
    private static bool IsManagedClimb(string prefab)
    {
        return prefab == "ladder" || prefab == "climbingropeextended";
    }

    private static float ClimbHeight(GameObject prefab, string id)
    {
        if (id == "climbingropeextended") return 25f; // matches the vanilla rope sprite span
        SpriteRenderer sr = prefab.GetComponent<SpriteRenderer>();
        if (sr == null) sr = prefab.GetComponentInChildren<SpriteRenderer>(true);
        float h = sr != null ? sr.size.y : 0f;
        return h >= 1f ? h : 29f;
    }

    private static IEnumerator AnnounceClimbableAfterStart(GameObject go, string prefab)
    {
        // Let Climbable.Start run first so it adds our prepared points exactly once.
        yield return null;
        if (go == null) yield break;
        if (!Together.Net.IsRunning || !Together.Net.IsServer) yield break;
        try
        {
            Together.NetObjectRegistry.SafeNewGO(go);
            var tracker = go.GetComponent<Together.TrackerClimbableEntity>();
            if (tracker == null) tracker = go.AddComponent<Together.TrackerClimbableEntity>();
            tracker.Server_Announce();
            Climbable cl = go.GetComponent<Climbable>();
            Plugin.Log.LogInfo("[CU_ServerPilot] 攀爬物网络公告 " + prefab + ": points=" + (cl != null ? cl.points.Count : 0) + " length=" + (cl != null ? cl.totalLength : 0f).ToString("F1") + " tracker=" + (tracker != null));
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("[CU_ServerPilot] 攀爬物网络注册失败 " + prefab + ": " + ex);
        }
    }

    public static bool PlaceAtCursor(BuildingEntityEntry e)
    {
        if (e == null) return false;
        if (Together.Net.IsRunning && !Together.Net.IsServer)
        {
            ConsoleManager.SendFeedback("实体放置：仅房主可以放置（客户端自行新建的梯子会被 Together 清理）");
            return false;
        }
        var world = WorldGeneration.world;
        if (world == null) return false;
        Vector2Int grid = world.WorldToBlockPos(SpawnTool.GetMouseWorldPos());
        int ww = (int)world.width, wh = (int)world.height;
        if (grid.x < 0 || grid.y < 0 || grid.x >= ww || grid.y >= wh)
        {
            ConsoleManager.SendFeedback("实体放置：鼠标不在地图内");
            return false;
        }
        if (world.GetBlock(grid) != 0)
        {
            ConsoleManager.SendFeedback($"实体放置：目标格 ({grid.x},{grid.y}) 不是空气 — 请对准空气格");
            return false;
        }
        Vector2Int anchor;
        if (!FindAnchor(world, grid, out anchor))
        {
            ConsoleManager.SendFeedback("实体放置：附近 8 格内没有实心方块可作锚点（requireGround 会自毁）");
            return false;
        }
        try
        {
            GameObject prefab = Resources.Load<GameObject>(e.Prefab);
            if (prefab == null)
            {
                ConsoleManager.SendFeedback($"建筑实体预制体不存在: {e.Prefab}");
                return false;
            }
            if (prefab.GetComponent<BuildingEntity>() == null)
            {
                ConsoleManager.SendFeedback($"不是建筑实体（缺 BuildingEntity）: {e.Prefab}");
                return false;
            }
            UndoManager.PushUndo("放置建筑实体");
            float wx = grid.x + 0.5f - 512f;
            bool managedClimb = IsManagedClimb(e.Prefab);
            float climbH = managedClimb ? ClimbHeight(prefab, e.Prefab) : 0f;
            float wy = managedClimb ? grid.y - 512f + climbH * 0.5f : grid.y - 512f + e.Lift;
            GameObject go = UnityEngine.Object.Instantiate(prefab, new Vector3(wx, wy, 0f), prefab.transform.rotation);
            if (go == null) return false;
            BuildingEntity be = go.GetComponent<BuildingEntity>();
            // 必须在 Start/OnBecameVisible/CheckSeating 前写入实心锚点，否则 requireGround 实体会自行销毁。
            be.blockPlacedOn = anchor;
            go.name = "CU_RR_Entity_" + e.Prefab;
            Climbable climb = managedClimb ? go.GetComponent<Climbable>() : null;
            if (climb != null)
            {
                float bottom = grid.y - 512f;
                climb.autoSet = false;
                climb.localPoints = false;
                climb.points = new List<Vector2> { new Vector2(wx, bottom), new Vector2(wx, bottom + climbH) };
                climb.CalculateTotalLength();
                if (e.Prefab == "climbingropeextended" && go.transform.childCount > 0)
                {
                    Transform ch = go.transform.GetChild(0);
                    Vector3 s = ch.localScale; s.y = climbH / 25f; ch.localScale = s;
                }
            }
            bool net = false;
            try
            {
                if (Together.Net.IsRunning && Together.Net.IsServer)
                {
                    if (climb != null)
                    {
                        // Defer the tracker until Climbable.Start has run, then announce to all loaded clients.
                        Plugin.Instance.StartCoroutine(AnnounceClimbableAfterStart(go, e.Prefab));
                        net = true;
                    }
                    else
                    {
                        Together.NetObjectRegistry.SafeNewGO(go);
                        net = true;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[CU_ServerPilot] 实体网络注册失败 {e.Prefab}: {ex.Message}");
            }
            Plugin.Log.LogInfo($"[CU_ServerPilot] 放置实体 {e.Prefab}: pos=({wx:F1},{wy:F1}) grid=({grid.x},{grid.y}) anchor=({anchor.x},{anchor.y}) net={net} climb={managedClimb} climbH={climbH:F1} display={e.Display}");
            ConsoleManager.SendFeedback($"已放置 [{e.Category}] {e.Display} ({e.Prefab}) — 锚点 ({anchor.x},{anchor.y})；右键继续，PgDn 退出");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 放置实体失败 {e.Prefab}: {ex}");
            ConsoleManager.SendFeedback($"放置实体失败 {e.Prefab}: {ex.Message}");
            return false;
        }
    }
}