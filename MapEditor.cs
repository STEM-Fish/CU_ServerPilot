using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;

namespace CU_ServerPilot;

// ============================================================================
//  MapEditor - 地图编辑（需求 2，集成 SuperGodFistTool 的方块生成）
//  ---------------------------------------------------------------------------
//  方块列表: 遍历 ID 1~500，WorldGeneration.world.GetBlockInfo(id) 有名字的加入
//            （与 SuperGodFistTool BuildBlockCache 相同逻辑）
//  放置:     鼠标位置 WorldToBlockPos → SetBlock(网格, blockId)，支持刷子半径
//  翻译:     blocks.zh-CN.json（可自定义），未命中的显示 BlockInfo.name
// ============================================================================

public static class MapEditor
{
    public struct BlockEntry
    {
        public ushort Id;
        public string Name;
    }

    private static List<BlockEntry> _blocks;
    private static float _lastTry = -999f;

    public static List<BlockEntry> GetBlocks()
    {
        // 空结果不缓存，2 秒重试（世界未生成时可能为空）
        if (_blocks != null && _blocks.Count > 0) return _blocks;
        if (Time.time - _lastTry < 2f) return _blocks ?? new List<BlockEntry>();
        _lastTry = Time.time;

        _blocks = new List<BlockEntry>();
        try
        {
            var world = WorldGeneration.world;
            if (world == null)
            {
                Plugin.Log.LogWarning("[CU_ServerPilot] WorldGeneration.world 为空（需进入游戏世界后重试）");
                return _blocks;
            }
            for (ushort i = 1; i < 500; i++)
            {
                var info = world.GetBlockInfo(i);
                if (info != null && !string.IsNullOrEmpty(info.name))
                    _blocks.Add(new BlockEntry { Id = i, Name = info.name });
            }
            Plugin.Log.LogInfo($"[CU_ServerPilot] 方块表加载: {_blocks.Count} 个（1~500 GetBlockInfo）");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 读取方块表失败: {e.Message}");
        }
        return _blocks;
    }

    // 在鼠标位置放置方块（刷子半径；quiet=true 时不输出日志，供拖动连续放置）
    public static bool PlaceBlockAtCursor(ushort blockId, int brushRadius, bool quiet = false)
    {
        var world = WorldGeneration.world;
        if (world == null)
        {
            if (!quiet) ConsoleManager.SendFeedback("世界未生成");
            return false;
        }
        Vector2Int bp = world.WorldToBlockPos(SpawnTool.GetMouseWorldPos());
        int r = Mathf.Clamp(brushRadius, 1, 8);
        UndoManager.PushUndo("放置方块");
        for (int dx = -r + 1; dx <= r - 1; dx++)
        for (int dy = -r + 1; dy <= r - 1; dy++)
        {
            world.SetBlock(bp + new Vector2Int(dx, dy), blockId);
        }
        if (!quiet) ConsoleManager.SendFeedback($"已放置方块 ID:{blockId} 于网格 {bp}（刷子 {r}）");
        return true;
    }

    // v0.19: eraser also removes BuildingEntity objects and loose map Item trees (containers + children)
    // inside the same brush square.  Player inventory / held / worn items and DecorTag ghosts are kept.
    // Never writes BuildingEntity.health: that setter runs CheckDamage() and drops loot.
    private static void EraseMapObjectsInTiles(int tileX0, int tileY0, int tileX1, int tileY1, out int buildings, out int items)
    {
        buildings = 0; items = 0;
        float wx0 = tileX0 - 512f, wx1 = (tileX1 + 1) - 512f;
        float wy0 = tileY0 - 512f, wy1 = (tileY1 + 1) - 512f;
        var seen = new HashSet<int>();
        var invRoots = MapSave.GetPlayerInventoryRoots();
        foreach (var be in UnityEngine.Object.FindObjectsOfType<BuildingEntity>())
        {
            if (be == null || be.transform == null) continue;
            Vector3 p = be.transform.position;
            if (p.x < wx0 || p.x >= wx1 || p.y < wy0 || p.y >= wy1) continue;
            if (!seen.Add(be.gameObject.GetInstanceID())) continue;
            UnityEngine.Object.Destroy(be.gameObject);
            buildings++;
        }
        var roots = new List<Item>();
        foreach (var it in Item.allItems.ToArray())
        {
            if (it == null || it.transform == null) continue;
            if (MapSave.IsInventoryOrDecorItem(it, invRoots)) continue;
            Vector3 p = it.transform.position;
            if (p.x < wx0 || p.x >= wx1 || p.y < wy0 || p.y >= wy1) continue;
            Item root = it;
            while (root.transform.parent != null)
            {
                Item parentItem = root.transform.parent.GetComponent<Item>();
                if (parentItem == null) break;
                root = parentItem;
            }
            if (root == null || MapSave.IsInventoryOrDecorItem(root, invRoots)) continue;
            if (root.GetComponent<DecorTag>() != null) continue;
            if (!seen.Add(root.gameObject.GetInstanceID())) continue;
            roots.Add(root);
        }
        foreach (var root in roots)
        {
            if (root == null) continue;
            UnityEngine.Object.Destroy(root.gameObject);
            items++;
        }
    }

    // 在鼠标位置擦除方块（SetBlock 0 = 空；quiet=true 时不输出日志）
    // v0.19: 同一刷子方形内同时擦除原版建筑实体和散落物品根树（含容器内容）；不碰玩家库存与 DecorTag 装饰。
    public static void EraseAtCursor(int brushRadius, bool quiet = false)
    {
        var world = WorldGeneration.world;
        if (world == null)
        {
            if (!quiet) ConsoleManager.SendFeedback("世界未生成");
            return;
        }
        Vector2Int bp = world.WorldToBlockPos(SpawnTool.GetMouseWorldPos());
        int r = Mathf.Clamp(brushRadius, 1, 8);
        UndoManager.PushUndo("擦除方块/实体");
        for (int dx = -r + 1; dx <= r - 1; dx++)
        for (int dy = -r + 1; dy <= r - 1; dy++)
        {
            world.SetBlock(bp + new Vector2Int(dx, dy), 0);
        }
        // Run AFTER the block writes: SetBlock -> ChunkUpdated -> CheckSeating may make an affected
        // building damage/drop synchronously.  Scanning here also removes those fresh drops.
        int nb = 0, ni = 0;
        try
        {
            EraseMapObjectsInTiles(bp.x - r + 1, bp.y - r + 1, bp.x + r - 1, bp.y + r - 1, out nb, out ni);
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning("[CU_ServerPilot] 擦除实体/散落物品失败: " + e.Message);
        }
        if (nb > 0 || ni > 0)
            Plugin.Log.LogInfo($"[CU_ServerPilot] 橡皮擦 {bp} 刷子{r}: 建筑实体 {nb} 个、散落物品根树 {ni} 棵");
        if (!quiet) ConsoleManager.SendFeedback($"已擦除网格 {bp}（刷子 {r}，方块 + 建筑实体 {nb} + 散落物品 {ni}）");
    }

    // 矩形填充（魔法棒）：方块批量直接写入 worldBlocks，避免逐格 SetBlock 的同步队列 (96 格上限)。
    // 只刷新受影响的 64×64 tilemap，并让 Together 下次哈希校正重新发块；Host 本地立即生效。
    public static bool FillRect(ushort blockId, int xa, int ya, int xb, int yb, bool quiet = false)
    {
        var world = WorldGeneration.world;
        if (world == null) { if (!quiet) ConsoleManager.SendFeedback("世界未生成"); return false; }
        try
        {
            int ww = (int)world.width, wh = (int)world.height;
            int x0 = Mathf.Clamp(Mathf.Min(xa, xb), 0, ww - 1);
            int x1 = Mathf.Clamp(Mathf.Max(xa, xb), 0, ww - 1);
            int y0 = Mathf.Clamp(Mathf.Min(ya, yb), 0, wh - 1);
            int y1 = Mathf.Clamp(Mathf.Max(ya, yb), 0, wh - 1);
            int count = (x1 - x0 + 1) * (y1 - y0 + 1);
            if (count > 500000)
            {
                if (!quiet) ConsoleManager.SendFeedback("矩形过大（>500000 格），请缩小范围");
                return false;
            }
            UndoManager.PushUndo("矩形填充");
            var blocks = HarmonyLib.AccessTools.Field(typeof(WorldGeneration), "worldBlocks")?.GetValue(world) as ushort[,];
            if (blocks == null)
            {
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) world.SetBlock(new Vector2Int(x, y), blockId);
            }
            else
            {
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) blocks[x, y] = blockId;
                int cx0 = x0 / 64, cx1 = x1 / 64, cy0 = y0 / 64, cy1 = y1 / 64;
                for (int cx = cx0; cx <= cx1; cx++) for (int cy = cy0; cy <= cy1; cy++) world.UpdateChunk(new Vector2Int(cx, cy));
                try { world.UpdateChunkVisibility(); } catch { }
                if (Together.Net.IsRunning && Together.Net.IsServer)
                {
                    try { Together.WorldChunkSync.Server_ChunkHashes = new uint[32, 32]; } catch { }
                }
            }
            string msg = $"矩形填充 {x0},{y0} → {x1},{y1}：{x1 - x0 + 1}×{y1 - y0 + 1} = {count} 格，方块 ID {blockId}（{GetBlockName(blockId)}）";
            Plugin.Log.LogInfo("[CU_ServerPilot] " + msg);
            if (!quiet) ConsoleManager.SendFeedback("已" + msg);
            return true;
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning("[CU_ServerPilot] FillRect: " + e);
            if (!quiet) ConsoleManager.SendFeedback("矩形填充失败: " + e.Message);
            return false;
        }
    }

    public static string GetBlockName(int id)
    {
        foreach (var b in GetBlocks()) if (b.Id == id) return Translations.BlockName(b.Name);
        return "?" + id;
    }

    // 导出方块表（供翻译文件生成）
    public static void ExportBlocks()
    {
        try
        {
            string dir = Path.Combine(Paths.PluginPath, "CU_ServerPilot");
            Directory.CreateDirectory(dir);
            var lines = new List<string>();
            foreach (var b in GetBlocks())
                lines.Add($"{b.Id}|{b.Name}");
            File.WriteAllLines(Path.Combine(dir, "blocks_full.txt"), lines);
            ConsoleManager.SendFeedback($"已导出 {lines.Count} 个方块 → blocks_full.txt");
        }
        catch (Exception e)
        {
            ConsoleManager.SendFeedback($"导出失败: {e.Message}");
        }
    }
}
