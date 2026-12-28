using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace CU_ServerPilot;

// ============================================================================
//  MapSave - 地图存档/加载 v3（完整复刻 SuperGodFistTool.SaveManager 的全部项目）
//  ---------------------------------------------------------------------------
//  保存内容:
//   1. 方块 worldBlocks（UInt16[width,height] 反射）
//   2. 流体 FluidManager.main.fluid（byte[]，Base64）
//   3. 物品全状态（FindObjectsOfType<Item>）：
//      id(对象名去(Clone))/x/y/rot/condition/favourited
//      + AmmoScript.rounds / GunScript.roundsInMag|magCapacity|hasMag|safe|racked
//      + BatteryItem.maxCharge / WaterContainerItem.stack（液体）
//   4. 建筑 BuildingEntity（id字段/x/y/rot/health）
//   5. 世界元数据 biomeDepth/totalTraveled/lootRarityMultiplier/trapRarityMultiplier/realTimeElapsed
//
//  加载流程（同 SuperGodFistTool.LoadMap + 比它更完整——物品也重建）:
//   反序列化 → 写回元数据 → 写回 worldBlocks → 写回流体 → 刷新区块
//   → 清空现有 Item/Building → 重建物品（含状态） → 重建建筑
// ============================================================================

public static class MapSave
{
    public class SaveData
    {
        public int version = 4;   // v7 writer; v4/v5/v6 nullable fields stay compatible
        public string saveName;
        public string saveDate;
        public int width;
        public int height;
        public int biomeDepth;
        public int totalTraveled;
        public float lootRarityMultiplier;
        public float trapRarityMultiplier;
        public float realTimeElapsed;
        public string fluidsBase64;              // FluidManager.main.fluid
        public ushort[] blocks;                  // 扁平化 worldBlocks
        public List<BuildingSave> buildings;
        public List<ItemSave> items;
        public List<DecorSave> decorations;      // v4: 插件生成的装饰物（无碰撞/无重力/无交互）
    }

    public class DecorSave
    {
        public string id;
        public float x, y, rot;
    }

    public class BuildingSave
    {
        public string id;
        public float x, y, rot, health;
        // v5: required by BuildingEntity.CheckSeating (otherwise rebuilt lamps/chests/ladders vanish).
        public int? blockX, blockY;
        // v5: moving parts of a Climbable (ladders/ropes) are not reproduced by Instantiate alone.
        public bool? hasClimbable;
        public bool? climbAutoSet, climbLocalPoints;
        public float[] climbPointX, climbPointY;
        public float? climbTotalLength;
        public float? climbScaleX, climbScaleY, climbChildScaleX, climbChildScaleY;
    }

    public class ItemSave
    {
        public string id;
        public float x, y, rot;
        public float? condition;
        public bool? favourited;
        public float? ammoRounds;
        public float? gunRoundsInMag, gunMagCapacity, batteryMaxCharge;
        public bool? gunHasMag, gunSafe, gunRacked;
        public List<LiquidSave> liquidStacks;
        public bool? isSuper;              // v4: 超级物品（耐久锁定/无重力）
        public bool? superLockDurability;
        public bool? superNoGravity;
        // v6: container trees. parentIndex points to the containing ItemSave in this list.
        // null = map root. v5 and older files simply have no parentIndex and load as roots.
        public int? parentIndex;
        public bool? containerItemsVisible;
    }

    public class LiquidSave
    {
        public string liquidId;
        public float amount;
    }

    public static string SaveFolder => Path.Combine(Paths.PluginPath, "CU_ServerPilot", "saves");
    public static string ExportFolder => Path.Combine(Paths.PluginPath, "CU_ServerPilot", "exports");

    public static string[] ListSaves()
    {
        if (!Directory.Exists(SaveFolder)) return Array.Empty<string>();
        return Directory.GetFiles(SaveFolder, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    // ==========================================================================
    //  保存
    // ==========================================================================
    public static bool SaveMap(string name)
    {
        var world = WorldGeneration.world;
        if (world == null) return Fail("世界未生成");
        name = Sanitize(name);
        if (name.Length == 0) return Fail("存档名无效");

        var blocks = GetWorldBlocks(world, out int w, out int h);
        if (blocks == null) return Fail("反射 worldBlocks 失败");

        var flat = new ushort[w * h];
        Buffer.BlockCopy(blocks, 0, flat, 0, w * h * sizeof(ushort));

        var data = new SaveData
        {
            version = 7,
            saveName = name,
            saveDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            width = w,
            height = h,
            biomeDepth = world.biomeDepth,
            totalTraveled = world.totalTraveled,
            lootRarityMultiplier = world.lootRarityMultiplier,
            trapRarityMultiplier = world.trapRarityMultiplier,
            realTimeElapsed = world.realTimeElapsed,
            fluidsBase64 = CaptureFluids(),
            blocks = flat,
            buildings = CaptureBuildings(),
            items = CaptureItems(),
            decorations = CaptureDecorations()
        };

        Directory.CreateDirectory(SaveFolder);
        string path = Path.Combine(SaveFolder, name + ".json");
        File.WriteAllText(path, JsonConvert.SerializeObject(data, Formatting.None));
        Plugin.Log.LogInfo($"[CU_ServerPilot] 地图已保存: {name}（{w}x{h}，建筑 {data.buildings?.Count ?? 0}，物品 {data.items?.Count ?? 0}）");
        ConsoleManager.SendFeedback($"地图已保存: {name}（{w}x{h}，建筑 {data.buildings?.Count ?? 0}，物品 {data.items?.Count ?? 0}）");

        // Building-map players normally click this whole-map save. Keep the per-room
        // blueprints (the files random maps actually consume) in sync automatically.
        // SaveAll -> SaveRoom -> CaptureAllNow does not call SaveMap again (no recursion).
        try
        {
            CU_RandomRooms.RandomRoomsPlugin rr = CU_RandomRooms.RandomRoomsPlugin.Instance;
            if (rr != null && rr.BuildingMapActive && rr.CurrentPlan != null && rr.CurrentWorld == world)
            {
                int savedRooms = rr.SaveAllRoomBlueprints();
                Plugin.Log.LogInfo($"[CU_ServerPilot] 整图保存后已同步分房模板: {savedRooms}/{rr.CurrentPlan.Rooms.Count}");
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] 整图保存后同步分房模板失败: " + e.Message); }
        return true;
    }

    /// <summary>Build the same v7 payload as SaveMap without writing a file. Used by room-blueprint saving and Undo.</summary>
    public static SaveData CaptureAllNow()
    {
        var world = WorldGeneration.world;
        if (world == null) return null;
        var blocks = GetWorldBlocks(world, out int w, out int h);
        if (blocks == null) return null;
        var flat = new ushort[w * h];
        Buffer.BlockCopy(blocks, 0, flat, 0, w * h * sizeof(ushort));
        return new SaveData
        {
            version = 7,
            saveName = "",
            saveDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            width = w,
            height = h,
            biomeDepth = world.biomeDepth,
            totalTraveled = world.totalTraveled,
            lootRarityMultiplier = world.lootRarityMultiplier,
            trapRarityMultiplier = world.trapRarityMultiplier,
            realTimeElapsed = world.realTimeElapsed,
            fluidsBase64 = CaptureFluids(),
            blocks = flat,
            buildings = CaptureBuildings(),
            items = CaptureItems(),
            decorations = CaptureDecorations()
        };
    }

    /// <summary>Apply an in-memory v7 snapshot (all world/entity layers), without touching a save file.</summary>
    public static bool ApplySnapshot(SaveData data, string label = "undo")
    {
        var world = WorldGeneration.world;
        if (world == null) return Fail("世界未生成");
        if (data == null || data.blocks == null) return Fail("快照为空");
        var blocks = GetWorldBlocks(world, out int w, out int h);
        if (blocks == null) return Fail("反射 worldBlocks 失败");
        if (data.width != w || data.height != h) return Fail("快照尺寸不匹配");
        Buffer.BlockCopy(data.blocks, 0, blocks, 0, w * h * sizeof(ushort));
        RefreshChunks(world);
        InvalidateServerChunkHashes();
        RestoreFluids(data.fluidsBase64, data.width, data.height);
        ClearWorldEntities();
        RebuildItems(data.items);
        RebuildDecorations(data.decorations);
        RebuildBuildings(data.buildings);
        Plugin.Log.LogInfo($"[CU_ServerPilot] 已恢复快照: {label}（{w}x{h}，建筑 {data.buildings?.Count ?? 0}，物品 {data.items?.Count ?? 0}）");
        ConsoleManager.SendFeedback("已撤回上一步操作");
        return true;
    }

    // CullWorld parks out-of-view buildings/decor with GameObject.SetActive(false).
    // Object.FindObjectsOfType<T>() only sees ACTIVE scene objects, so a load after the
    // camera moved away left those parked entities behind and every reload could stack
    // another copy. Resources.FindObjectsOfTypeAll also returns inactive components and
    // prefab assets, so filter to loaded scene objects (scene.IsValid() && isLoaded).
    private static List<T> AllSceneComponents<T>() where T : UnityEngine.Component
    {
        var list = new List<T>();
        foreach (var c in UnityEngine.Resources.FindObjectsOfTypeAll<T>())
        {
            if (c == null) continue;
            var go = c.gameObject;
            if (go == null || !go.scene.IsValid() || !go.scene.isLoaded) continue;
            list.Add(c);
        }
        return list;
    }

    // Item.allItems normally covers inactive Item components (OnDisable does not remove them),
    // but Start() adds the item only on its first activation. Union with the inactive scene scan
    // so an unstarted Item parked by CullWorld is not lost either.
    private static List<Item> AllSceneItems()
    {
        var set = new HashSet<Item>();
        foreach (var it in Item.allItems) if (it != null) set.Add(it);
        foreach (var it in AllSceneComponents<Item>()) if (it != null) set.Add(it);
        return new List<Item>(set);
    }

    private static string CaptureFluids()
    {
        try
        {
            if (FluidManager.main == null || FluidManager.main.fluid == null) return null;
            var fluid = FluidManager.main.fluid;   // byte[,]
            var flat = new byte[fluid.Length];
            Buffer.BlockCopy(fluid, 0, flat, 0, fluid.Length);
            return Convert.ToBase64String(flat);
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 保存流体失败: {e.Message}");
            return null;
        }
    }

    // 枚举建筑（BuildingEntity.id 字段非空才存）
    private static List<BuildingSave> CaptureBuildings()
    {
        var list = new List<BuildingSave>();
        try
        {
            foreach (var be in AllSceneComponents<BuildingEntity>())
            {
                if (be == null || be.transform == null || string.IsNullOrEmpty(be.id)) continue;
                var p = be.transform.position;
                if (float.IsNaN(p.x) || float.IsInfinity(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.y)) continue;
                var bsave = new BuildingSave
                {
                    id = be.id,
                    x = p.x,
                    y = p.y,
                    rot = be.transform.eulerAngles.z,
                    health = be.health,
                    blockX = be.blockPlacedOn.x,
                    blockY = be.blockPlacedOn.y
                };
                var climb = be.GetComponent<Climbable>();
                if (climb != null)
                {
                    bsave.hasClimbable = true;
                    bsave.climbAutoSet = climb.autoSet;
                    bsave.climbLocalPoints = climb.localPoints;
                    bsave.climbTotalLength = climb.totalLength;
                    bsave.climbScaleX = be.transform.localScale.x;
                    bsave.climbScaleY = be.transform.localScale.y;
                    if (climb.points != null)
                    {
                        bsave.climbPointX = new float[climb.points.Count];
                        bsave.climbPointY = new float[climb.points.Count];
                        for (int i = 0; i < climb.points.Count; i++) { bsave.climbPointX[i] = climb.points[i].x; bsave.climbPointY[i] = climb.points[i].y; }
                    }
                    if (be.transform.childCount > 0)
                    {
                        bsave.climbChildScaleX = be.transform.GetChild(0).localScale.x;
                        bsave.climbChildScaleY = be.transform.GetChild(0).localScale.y;
                    }
                }
                list.Add(bsave);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 保存建筑失败: {e.Message}");
        }
        return list;
    }

    // v6 helpers: a player's inventory tree is everything whose ancestor Item is a body slot/wearable.
    // NOTE: Item.container != null means "this item owns a Container component", NOT "this item is inside a bag".
    internal static HashSet<Item> GetPlayerInventoryRoots()
    {
        var set = new HashSet<Item>();
        foreach (var body in UnityEngine.Object.FindObjectsOfType<Body>())
        {
            if (body == null) continue;
            try { var a = body.GetAllItems(); if (a != null) foreach (var it in a) if (it != null) set.Add(it); } catch { }
            try { var w = body.GetAllWearables(); if (w != null) foreach (var it in w) if (it != null) set.Add(it); } catch { }
        }
        return set;
    }

    internal static bool IsInventoryOrDecorItem(Item it, HashSet<Item> invRoots)
    {
        for (var t = it.transform; t != null; t = t.parent)
        {
            var own = t.GetComponent<Item>();
            if (own != null && invRoots.Contains(own)) return true;
            if (t.GetComponent<DecorTag>() != null) return true;
        }
        return false;
    }

    private static int CaptureItemTree(Item it, int? parentIndex, List<ItemSave> list, HashSet<Item> added, HashSet<Item> invRoots)
    {
        if (it == null || it.transform == null) return 0;
        if (added.Contains(it) || IsInventoryOrDecorItem(it, invRoots)) return 0;
        var p = it.transform.position;
        if (float.IsNaN(p.x) || float.IsInfinity(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.y)) return 0;

        var s = new ItemSave
        {
            // Together's SyncInfoGameObjectTracker rewrites some GameObject names into
            // "SyncInfo(item, id: 144, res: aichip)".  Item.id is the real prefab id.  Fall back
            // to the old name format only for unusual objects that never got an Item.id.
            id = !string.IsNullOrEmpty(it.id) ? it.id : NormalizeItemId(it.name),
            x = p.x,
            y = p.y,
            rot = it.transform.eulerAngles.z,
            parentIndex = parentIndex
        };
        // These properties apply to containers themselves too (a container is also an Item).
        if (Math.Abs(it.condition - 1f) > 0.001f) s.condition = it.condition;
        if (it.favourited) s.favourited = true;
        var wc = it.GetComponent<WaterContainerItem>();
        if (wc != null && wc.stack != null && wc.stack.Count > 0)
            s.liquidStacks = wc.stack.Select(ls => new LiquidSave { liquidId = ls.liquidId, amount = ls.amount }).ToList();
        var ammo = it.GetComponent<AmmoScript>(); if (ammo != null) s.ammoRounds = ammo.rounds;
        var gun = it.GetComponent<GunScript>();
        if (gun != null)
        {
            s.gunRoundsInMag = gun.roundsInMag; s.gunMagCapacity = gun.magCapacity;
            s.gunHasMag = gun.hasMag; s.gunSafe = gun.safe; s.gunRacked = gun.racked;
        }
        var bat = it.GetComponent<BatteryItem>(); if (bat != null) s.batteryMaxCharge = bat.maxCharge;
        var st = it.GetComponent<SuperItemTag>();
        if (st != null) { s.isSuper = true; s.superLockDurability = st.lockDurability; s.superNoGravity = st.noGravity; }
        var cont = it.GetComponent<Container>();
        if (cont != null) s.containerItemsVisible = cont.itemsVisible;

        int myIndex = list.Count;
        list.Add(s);
        added.Add(it);
        int count = 1;
        // Recurse through ALL child Items, with or without another Container (nested storage is preserved).
        for (int i = 0; i < it.transform.childCount; i++)
        {
            var child = it.transform.GetChild(i).GetComponent<Item>();
            if (child != null) count += CaptureItemTree(child, myIndex, list, added, invRoots);
        }
        return count;
    }

    // Old v6 saves can contain Together's renamed GameObject names as ids.  Recover the real prefab id.
    public static string NormalizeItemId(string id)
    {
        if (string.IsNullOrEmpty(id)) return id;
        id = id.Trim();
        int ri = id.LastIndexOf("res:", StringComparison.Ordinal);
        if (ri >= 0)
        {
            string r = id.Substring(ri + 4).Trim();
            int close = r.IndexOf(')');
            if (close >= 0) r = r.Substring(0, close).Trim();
            if (r.Length > 0) id = r;
        }
        if (id.EndsWith("(Clone)", StringComparison.Ordinal)) id = id.Substring(0, id.Length - 7).Trim();
        return id;
    }

    // 枚举全部地图物品（含容器本体、容器内物品的递归子树、枪械/电池/液体/耐久/Super 状态）。
    // 玩家物品栏、手持和穿戴物（及其容器子树）不存；DecorTag 走装饰通道不在此存。
    private static List<ItemSave> CaptureItems()
    {
        var list = new List<ItemSave>();
        try
        {
            var all = AllSceneItems();
            var invRoots = GetPlayerInventoryRoots();
            var added = new HashSet<Item>();
            // 1) 地面上的根物品：容器本体等；全部孩子随其递归入档。
            foreach (var it in all)
            {
                if (it == null || it.transform == null) continue;
                if (it.ParentContainer() != null) continue;
                CaptureItemTree(it, null, list, added, invRoots);
            }
            // 2) 兜底：容器的父 Item 不存在/不是普通物品时，避免漏存。
            foreach (var it in all)
            {
                if (added.Contains(it)) continue;
                CaptureItemTree(it, null, list, added, invRoots);
            }
            Plugin.Log.LogInfo($"[CU_ServerPilot] 捕获物品树: {list.Count} 条（容器内子树 {list.Count(x => x.parentIndex.HasValue)} 条）");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 保存物品失败: {e.Message}");
        }
        return list;
    }

    // 保存插件生成的装饰物（DecorTag 标记：无碰撞/无重力/无交互）
    private static List<DecorSave> CaptureDecorations()
    {
        var list = new List<DecorSave>();
        try
        {
            foreach (var tag in AllSceneComponents<DecorTag>())
            {
                if (tag == null || tag.transform == null) continue;
                var p = tag.transform.position;
                if (float.IsNaN(p.x) || float.IsInfinity(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.y)) continue;
                string id = tag.name.Replace("(Clone)", "").Trim();
                if (id.Length == 0) continue;
                list.Add(new DecorSave { id = id, x = p.x, y = p.y, rot = tag.transform.eulerAngles.z });
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 保存装饰失败: {e.Message}");
        }
        return list;
    }

    // ==========================================================================
    //  加载
    // ==========================================================================
    public static bool LoadMap(string name)
    {
        var world = WorldGeneration.world;
        if (world == null) return Fail("世界未生成");
        name = Sanitize(name);
        if (name.Length == 0) return Fail("存档名无效");

        string path = Path.Combine(SaveFolder, name + ".json");
        if (!File.Exists(path)) return Fail("存档不存在: " + name);

        SaveData data;
        try
        {
            data = JsonConvert.DeserializeObject<SaveData>(File.ReadAllText(path));
        }
        catch (Exception e)
        {
            return Fail($"存档解析失败: {e.Message}");
        }
        if (data == null || data.blocks == null) return Fail("存档数据为空");

        var blocks = GetWorldBlocks(world, out int w, out int h);
        if (blocks == null) return Fail("反射 worldBlocks 失败");
        if (data.width != w || data.height != h)
            return Fail($"存档尺寸 {data.width}x{data.height} 与当前世界 {w}x{h} 不符");

        ConsoleManager.SendFeedback("正在加载地图，请稍候...");

        // 1) 世界元数据
        world.biomeDepth = data.biomeDepth;
        world.totalTraveled = data.totalTraveled;
        world.lootRarityMultiplier = data.lootRarityMultiplier;
        world.trapRarityMultiplier = data.trapRarityMultiplier;
        world.realTimeElapsed = data.realTimeElapsed;

        // 2) 方块
        Buffer.BlockCopy(data.blocks, 0, blocks, 0, w * h * sizeof(ushort));
        RefreshChunks(world);
        InvalidateServerChunkHashes();

        // 3) 流体
        RestoreFluids(data.fluidsBase64, data.width, data.height);

        // 4) 清空现有实体（照 SuperGodFistTool：Item 直接销毁，建筑 health=-100 标记后销毁）
        ClearWorldEntities();

        // 5) 重建物品（含状态）——比 SuperGodFistTool 更完整（它只存不读）
        RebuildItems(data.items);

        // 6) 重建装饰物（v4：无碰撞/无重力/无交互原样恢复）
        RebuildDecorations(data.decorations);

        // 7) 重建建筑
        RebuildBuildings(data.buildings);

        UndoManager.Clear();
        Plugin.Log.LogInfo($"[CU_ServerPilot] 地图已加载: {name}（{w}x{h}，建筑 {data.buildings?.Count ?? 0}，物品 {data.items?.Count ?? 0}，装饰 {data.decorations?.Count ?? 0}）");
        ConsoleManager.SendFeedback($"地图已加载: {name}（{w}x{h}，建筑 {data.buildings?.Count ?? 0}，物品 {data.items?.Count ?? 0}，装饰 {data.decorations?.Count ?? 0}）");
        return true;
    }

    private static void RestoreFluids(string base64, int w, int h)
    {
        try
        {
            if (string.IsNullOrEmpty(base64) || FluidManager.main == null) return;
            var bytes = Convert.FromBase64String(base64);
            var fluid = new byte[w, h];
            Buffer.BlockCopy(bytes, 0, fluid, 0, Math.Min(bytes.Length, w * h));
            FluidManager.main.fluid = fluid;
            // Update() also repaints every 0.1 s, but repaint immediately so the host sees the loaded liquid at once.
            FluidManager.main.RenderFluids();
            Plugin.Log.LogInfo("[CU_ServerPilot] 流体数据已恢复并刷新渲染"); 
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 恢复流体失败: {e.Message}");
        }
    }

    // Together caches each 32x32 chunk hash in Server_ChunkHashes and never recomputes non-zero entries.
    // After LoadMap changes worldBlocks we must invalidate it, otherwise connected clients compare equal
    // old-hashes and never receive the modified terrain. Their next hash report (about 1 s) recalculates
    // the server hashes from the new blocks and queues the changed chunks automatically.
    private static void InvalidateServerChunkHashes()
    {
        try
        {
            Together.WorldChunkSync.Server_ChunkHashes = new uint[32, 32];
            Plugin.Log.LogInfo("[CU_ServerPilot] Together 方块哈希缓存已清零，下次客户端上报时重算");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning("[CU_ServerPilot] 重置方块哈希缓存失败: " + e.Message);
        }
    }

    // Destroy loose map item trees (root + container children) and DecorTag objects,
    // skipping every player-owned item and any DecorTag-owned item.
    private static int DestroyLooseMapObjects(HashSet<Item> invRoots, HashSet<int> seen)
    {
        int removed = 0;
        foreach (var it in AllSceneItems())
        {
            if (it == null || it.transform == null) continue;
            if (IsInventoryOrDecorItem(it, invRoots)) continue;
            if (it.ParentContainer() != null) continue; // disposed with its root container
            Item root = it;
            while (root.transform.parent != null)
            {
                Item parentItem = root.transform.parent.GetComponent<Item>();
                if (parentItem == null) break;
                root = parentItem;
            }
            if (root == null) continue;
            if (!seen.Add(root.GetInstanceID())) continue;
            UnityEngine.Object.Destroy(root.gameObject);
            removed++;
        }
        foreach (var tag in AllSceneComponents<DecorTag>())
        {
            if (tag == null || tag.gameObject == null) continue;
            if (!seen.Add(tag.GetInstanceID())) continue;
            UnityEngine.Object.Destroy(tag.gameObject);
            removed++;
        }
        return removed;
    }

    // 加载前清空现有建筑 + 物品 + 装饰（仿 SuperGodFistTool）
    private static void ClearWorldEntities()
    {
        try
        {
            // 清空地图上的普通物品整棵树（包含容器本体及其内容）；不碰玩家物品栏/手持/穿戴物。
            // Item.container != null 只表示“本体带 Container 组件”，绝不表示它在容器里。
            var seen = new HashSet<int>();
            int firstItems = DestroyLooseMapObjects(GetPlayerInventoryRoots(), seen);

            // v7: NEVER assign be.health to destroy a building.  The health setter calls
            // CheckDamage(), which synchronously instantiates itemsDropOnDestroy/alwaysDrop items.
            // Destroying the GameObject directly does not run that drop logic.
            int firstBuildings = 0, firstInactiveBuildings = 0;
            foreach (var be in AllSceneComponents<BuildingEntity>())
            {
                if (be == null) continue;
                if (!be.gameObject.activeInHierarchy) firstInactiveBuildings++;
                if (!seen.Add(be.GetInstanceID())) continue;
                UnityEngine.Object.Destroy(be.gameObject);
                firstBuildings++;
            }

            // Swallow anything destroyed buildings may have dropped synchronously; with the
            // direct Destroy above this is normally zero, but ChunkUpdated/CheckSeating can
            // still spawn loose items during block changes or other mods' cleanup callbacks.
            int extraItems = DestroyLooseMapObjects(GetPlayerInventoryRoots(), seen);
            int extraBuildings = 0;
            foreach (var be in AllSceneComponents<BuildingEntity>())
            {
                if (be == null) continue;
                if (!seen.Add(be.GetInstanceID())) continue;
                UnityEngine.Object.Destroy(be.gameObject);
                extraBuildings++;
            }
            Plugin.Log.LogInfo($"[CU_ServerPilot] 清空世界实体: 物品子树+装饰 {firstItems + extraItems}（含二次清扫 {extraItems}），建筑 {firstBuildings + extraBuildings}（含失活 {firstInactiveBuildings}、二次清扫 {extraBuildings}）；未触发建筑销毁掉落。");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 清空实体失败: {e.Message}");
        }
    }

    // 重建装饰物：实例化 + 装饰化处理（无碰撞/无重力/无交互 + DecorTag）
    private static void RebuildDecorations(List<DecorSave> decorations)
    {
        if (decorations == null || decorations.Count == 0) return;
        int ok = 0;
        foreach (var d in decorations)
        {
            try
            {
                var prefab = Resources.Load<GameObject>(d.id);
                if (prefab == null)
                {
                    Plugin.Log.LogWarning($"[CU_ServerPilot] 装饰预制体不存在: {d.id}");
                    continue;
                }
                var go = UnityEngine.Object.Instantiate(prefab,
                    new Vector3(d.x, d.y, 0f), Quaternion.Euler(0f, 0f, d.rot));
                if (go == null) continue;
                DecorSpawner.ProcessAsDecor(go);
                ok++;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[CU_ServerPilot] 重建装饰失败 {d.id}: {e.Message}");
            }
        }
        Plugin.Log.LogInfo($"[CU_ServerPilot] 装饰重建: {ok}/{decorations.Count}");
    }

    // v6: forced restore for nested containers / snapshots that normal Container.LoadItem refuses.
    // Mirrors Container.LoadItem's state changes, but skips its distance/weight/alert gates.
    private static void ForceAttachRestoredChild(Item child, Container cont)
    {
        child.transform.SetParent(cont.transform);
        if (child.rb != null) child.rb.simulated = false;
        child.transform.position = cont.transform.position;
        var sr = child.GetComponent<SpriteRenderer>();
        if (sr != null) sr.enabled = cont.itemsVisible;
        if (cont.itemsVisible)
        {
            if (sr != null)
            {
                var psr = cont.GetComponent<SpriteRenderer>();
                if (psr != null) sr.sortingOrder = psr.sortingOrder;
            }
            child.transform.localEulerAngles = new Vector3(0f, 0f, 180f);
        }
        var wear = child.GetComponent<Wearable>();
        if (wear != null) wear.ClearSprites();
        Container.UpdateItemLight(child.gameObject, !cont.itemsVisible);
    }

    // 重建物品（Utils.Create + 恢复枪械/电池/液体/耐久；v6 两阶段恢复容器父子树）
    private static void RebuildItems(List<ItemSave> items)
    {
        if (items == null) return;
        int n = items.Count;
        var gos = new GameObject[n];
        var its = new Item[n];
        int created = 0;
        int instantiateFailed = 0;
        var missingDropIds = new List<string>();

        // Phase 1: instantiate every saved item as an independent object and restore its own state.
        for (int i = 0; i < n; i++)
        {
            var s = items[i];
            if (s == null) continue;
            try
            {
                // v7: v6 saves could store "SyncInfo(item, …, res: aichip)" because Together renamed the GameObject.
                string wantedId = NormalizeItemId(s.id);
                if (!string.IsNullOrEmpty(wantedId) && wantedId != s.id)
                {
                    Plugin.Log.LogInfo($"[CU_ServerPilot] 旧存档物品 id 修复: {s.id} → {wantedId}");
                    s.id = wantedId;
                }
                var go = Utils.Create(s.id, new Vector2(s.x, s.y), s.rot);
                if (go == null) { instantiateFailed++; missingDropIds.Add(s.id ?? "<null>"); Plugin.Log.LogWarning($"[CU_ServerPilot] 物品预制体不存在，跳过: {s.id}"); continue; }
                var item = go.GetComponent<Item>();
                if (item == null) continue;
                gos[i] = go; its[i] = item; created++;

                if (s.isSuper.HasValue && s.isSuper.Value)
                    SuperItem.Restore(item, s.superLockDurability ?? true, s.superNoGravity ?? true);
                if (s.condition.HasValue) item.condition = s.condition.Value;
                if (s.favourited.HasValue) item.favourited = s.favourited.Value;

                var cont = go.GetComponent<Container>();
                if (cont != null && s.containerItemsVisible.HasValue) cont.itemsVisible = s.containerItemsVisible.Value;

                if (s.liquidStacks != null && s.liquidStacks.Count > 0)
                {
                    var wc = go.GetComponent<WaterContainerItem>();
                    if (wc != null)
                    {
                        wc.DrainAll();
                        foreach (var ls in s.liquidStacks)
                            if (!string.IsNullOrEmpty(ls.liquidId)) wc.AddLiquid(ls.liquidId, ls.amount);
                    }
                }
                if (s.ammoRounds.HasValue)
                {
                    var ammo = go.GetComponent<AmmoScript>();
                    if (ammo != null) ammo.rounds = (int)s.ammoRounds.Value;
                }
                if (s.gunRoundsInMag.HasValue)
                {
                    var gun = go.GetComponent<GunScript>();
                    if (gun != null)
                    {
                        if (s.gunRoundsInMag.HasValue) gun.roundsInMag = (int)s.gunRoundsInMag.Value;
                        if (s.gunMagCapacity.HasValue) gun.magCapacity = (int)s.gunMagCapacity.Value;
                        if (s.gunHasMag.HasValue) gun.hasMag = s.gunHasMag.Value;
                        if (s.gunSafe.HasValue) gun.safe = s.gunSafe.Value;
                        if (s.gunRacked.HasValue) gun.racked = s.gunRacked.Value;
                    }
                }
                if (s.batteryMaxCharge.HasValue)
                {
                    var bat = go.GetComponent<BatteryItem>();
                    if (bat != null) bat.maxCharge = s.batteryMaxCharge.Value;
                }
            }
            catch (Exception e)
            {
                instantiateFailed++;
                Plugin.Log.LogWarning($"[CU_ServerPilot] 创建物品 {s.id} 失败: {e.Message}");
            }
        }

        // Phase 2: children always come after their parent in the captured array.
        int linked = 0, forced = 0, failed = 0;
        for (int i = 0; i < n; i++)
        {
            var s = items[i];
            if (s == null || !s.parentIndex.HasValue || gos[i] == null || its[i] == null) continue;
            int pi = s.parentIndex.Value;
            if (pi < 0 || pi >= n || pi == i || gos[pi] == null)
            {
                failed++; Plugin.Log.LogWarning($"[CU_ServerPilot] 容器父索引无效: {s.id} -> {pi}"); continue;
            }
            var cont = gos[pi].GetComponent<Container>();
            if (cont == null)
            {
                failed++; Plugin.Log.LogWarning($"[CU_ServerPilot] 父物品不是容器: {items[pi]?.id} 子物品 {s.id}"); continue;
            }
            var child = its[i];
            try
            {
                bool attached = false;
                var parentItem = its[pi];
                bool parentNested = parentItem != null && parentItem.ParentContainer() != null;
                var childCont = child.GetComponent<Container>();
                bool childHasContents = childCont != null && childCont.GetHoldingWeight() > 0f;
                bool canUseNormal = !parentNested && !childHasContents && parentItem != child
                                    && cont.CanHoldItem(child)
                                    && Vector2.Distance(child.transform.position, cont.transform.position) < 10f;
                if (canUseNormal)
                {
                    cont.LoadItem(child); // game path + Together Harmony prefix
                    attached = child.transform.parent == cont.transform;
                }
                if (!attached)
                {
                    ForceAttachRestoredChild(child, cont);
                    attached = child.transform.parent == cont.transform;
                    if (attached) forced++;
                }
                if (attached) linked++; else failed++;
            }
            catch (Exception e)
            {
                failed++; Plugin.Log.LogWarning($"[CU_ServerPilot] 恢复容器子物品 {s.id} 失败: {e.Message}");
            }
        }

        // Phase 3: after attachment, register the whole map tree with Together (children too, as server LoadItem does).
        int netRegistered = 0;
        if (Together.Net.IsRunning && Together.Net.IsServer)
        {
            for (int i = 0; i < n; i++)
            {
                if (gos[i] == null) continue;
                try { Together.NetObjectRegistry.SafeNewGO(gos[i]); netRegistered++; }
                catch (Exception ne) { Plugin.Log.LogWarning($"[CU_ServerPilot] 重建物品联网注册 {items[i]?.id} 失败: {ne.Message}"); }
            }
        }
        Plugin.Log.LogInfo($"[CU_ServerPilot] 物品树重建: 创建 {created}/{n}，容器内子树 {linked}，强制附着 {forced}，失败 {failed + instantiateFailed}（缺失预制体 {missingDropIds.Count}），联网注册 {netRegistered}");
        if (missingDropIds.Count > 0) Plugin.Log.LogWarning("[CU_ServerPilot] 缺失的物品预制体: " + string.Join(", ", missingDropIds.Distinct().ToArray()));
    }

    // 重建建筑（仿 SuperGodFistTool.FinalizeLoad: Resources.Load(id) → Instantiate → health）
    // v5: also restore the seating anchor and Climbable geometry, then register with Together on a host.
    // A freshly rebuilt ladder/rope must finish Climbable.Start before Together adds its tracker;
    // adding the tracker on the same frame would put the same Climbable in allClimbables twice.
    private static System.Collections.IEnumerator RegisterRebuiltClimbableNextFrame(GameObject go, string id)
    {
        yield return null;
        if (go == null) yield break;
        if (!Together.Net.IsRunning || !Together.Net.IsServer) yield break;
        try
        {
            Together.NetObjectRegistry.SafeNewGO(go);
            var tracker = go.GetComponent<Together.TrackerClimbableEntity>();
            if (tracker == null) tracker = go.AddComponent<Together.TrackerClimbableEntity>();
            if (tracker != null) tracker.Server_Announce();
            Plugin.Log.LogInfo("[CU_ServerPilot] 读档攀爬物已重新公告: " + id);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("[CU_ServerPilot] 读档攀爬物联网注册失败 " + id + ": " + ex.Message);
        }
    }

    private static void RebuildBuildings(List<BuildingSave> buildings)
    {
        if (buildings == null) return;
        int restored = 0, anchored = 0, climbers = 0, networked = 0;
        foreach (var b in buildings)
        {
            try
            {
                var prefab = Resources.Load<GameObject>(b.id);
                if (prefab == null)
                {
                    Plugin.Log.LogWarning($"[CU_ServerPilot] 建筑预制体不存在: {b.id}");
                    continue;
                }
                var go = UnityEngine.Object.Instantiate(prefab, new Vector3(b.x, b.y, 0f), Quaternion.Euler(0f, 0f, b.rot));
                var be = go.GetComponent<BuildingEntity>();
                if (be == null) continue;

                // Must be set immediately: CheckSeating kills a ground-requiring building whose
                // blockPlacedOn points at air. Older v4 saves have no anchor -> keep old behaviour.
                if (b.blockX.HasValue && b.blockY.HasValue)
                {
                    be.blockPlacedOn = new Vector2Int(b.blockX.Value, b.blockY.Value);
                    anchored++;
                }
                be.health = b.health;

                var climb = be.GetComponent<Climbable>();
                if (climb != null && b.hasClimbable == true)
                {
                    climb.autoSet = b.climbAutoSet ?? false;
                    climb.localPoints = b.climbLocalPoints ?? false;
                    if (b.climbPointX != null && b.climbPointY != null && b.climbPointX.Length == b.climbPointY.Length)
                    {
                        var pts = new List<Vector2>(b.climbPointX.Length);
                        for (int i = 0; i < b.climbPointX.Length; i++)
                            pts.Add(new Vector2(b.climbPointX[i], b.climbPointY[i]));
                        climb.points = pts;
                    }
                    if (b.climbScaleX.HasValue && b.climbScaleY.HasValue)
                        be.transform.localScale = new Vector3(b.climbScaleX.Value, b.climbScaleY.Value, be.transform.localScale.z);
                    if (go.transform.childCount > 0 && b.climbChildScaleX.HasValue && b.climbChildScaleY.HasValue)
                        go.transform.GetChild(0).localScale = new Vector3(b.climbChildScaleX.Value, b.climbChildScaleY.Value, go.transform.GetChild(0).localScale.z);
                    try { climb.CalculateTotalLength(); } catch (Exception) { }
                    climbers++;
                }

                if (Together.Net.IsRunning && Together.Net.IsServer)
                {
                    try
                    {
                        if (climb != null)
                        {
                            if (Plugin.Instance != null)
                            {
                                Plugin.Instance.StartCoroutine(RegisterRebuiltClimbableNextFrame(go, b.id));
                                networked++;
                            }
                            else
                            {
                                Together.NetObjectRegistry.SafeNewGO(go);
                                var tracker = go.GetComponent<Together.TrackerClimbableEntity>();
                                if (tracker == null) tracker = go.AddComponent<Together.TrackerClimbableEntity>();
                                if (tracker != null) tracker.Server_Announce();
                                networked++;
                            }
                        }
                        else
                        {
                            Together.NetObjectRegistry.SafeNewGO(go);
                            networked++;
                        }
                    }
                    catch (Exception ne)
                    {
                        Plugin.Log.LogWarning($"[CU_ServerPilot] 重建建筑联网注册 {b.id} 失败: {ne.Message}");
                    }
                }
                restored++;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[CU_ServerPilot] 重建建筑 {b.id} 失败: {e.Message}");
            }
        }
        Plugin.Log.LogInfo($"[CU_ServerPilot] 建筑重建: {restored}/{buildings?.Count ?? 0} (anchored={anchored}, climbable={climbers}, netRegistered={networked})");
    }

    // v8 (RandomRooms templates): rebuild a detached group of saved buildings/items at already-shifted world coordinates.
    // Reuses the same state restoration and host networking path as LoadMap; does NOT touch existing map entities.
    public static void RebuildBlueprintEntities(List<BuildingSave> buildings, List<ItemSave> items)
    {
        try { if (items != null && items.Count > 0) RebuildItems(items); }
        catch (Exception e) { Plugin.Log.LogError("[CU_ServerPilot] blueprint items rebuild failed: " + e); }
        try { if (buildings != null && buildings.Count > 0) RebuildBuildings(buildings); }
        catch (Exception e) { Plugin.Log.LogError("[CU_ServerPilot] blueprint buildings rebuild failed: " + e); }
    }

    // ==========================================================================
    //  导出/导入（saves ↔ exports）
    // ==========================================================================
    public static bool ExportMap(string name)
    {
        name = Sanitize(name);
        string src = Path.Combine(SaveFolder, name + ".json");
        if (!File.Exists(src)) return Fail("存档不存在: " + name);
        Directory.CreateDirectory(ExportFolder);
        string dst = Path.Combine(ExportFolder, name + ".json");
        File.Copy(src, dst, true);
        ConsoleManager.SendFeedback($"已导出到 {dst}");
        return true;
    }

    public static bool ImportMap(string fileName)
    {
        fileName = Sanitize(fileName);
        string src = Path.Combine(ExportFolder, fileName + ".json");
        if (!File.Exists(src)) src = Path.Combine(Paths.PluginPath, fileName + ".json");
        if (!File.Exists(src)) return Fail("导出目录中没有: " + fileName);
        Directory.CreateDirectory(SaveFolder);
        string dst = Path.Combine(SaveFolder, fileName + ".json");
        File.Copy(src, dst, true);
        ConsoleManager.SendFeedback($"已导入 {fileName}（可加载）");
        return true;
    }

    // ==========================================================================
    //  工具
    // ==========================================================================
    private static ushort[,] GetWorldBlocks(WorldGeneration world, out int w, out int h)
    {
        w = h = 0;
        try
        {
            var f = AccessTools.Field(typeof(WorldGeneration), "worldBlocks");
            var blocks = f?.GetValue(world) as ushort[,];
            if (blocks == null) return null;
            w = blocks.GetLength(0);
            h = blocks.GetLength(1);
            return blocks;
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 读取 worldBlocks 失败: {e.Message}");
            return null;
        }
    }

    private static void RefreshChunks(WorldGeneration world)
    {
        try
        {
            var chunksField = AccessTools.Field(typeof(WorldGeneration), "chunks");
            var chunks = chunksField?.GetValue(world) as Tilemap[,];
            var updateChunk = AccessTools.Method(typeof(WorldGeneration), "UpdateChunk");
            if (chunks == null || updateChunk == null)
            {
                Plugin.Log.LogWarning("[CU_ServerPilot] 区块刷新不可用（chunks/UpdateChunk 反射失败）");
                return;
            }
            int cw = chunks.GetLength(0), ch = chunks.GetLength(1);
            for (int x = 0; x < cw; x++)
            for (int y = 0; y < ch; y++)
                updateChunk.Invoke(world, new object[] { new Vector2Int(x, y) });
            Plugin.Log.LogInfo($"[CU_ServerPilot] 区块刷新完成 {cw}x{ch}");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 区块刷新失败: {e.Message}");
        }
    }

    private static string Sanitize(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }

    private static bool Fail(string msg)
    {
        ConsoleManager.SendFeedback(msg);
        return false;
    }
}
