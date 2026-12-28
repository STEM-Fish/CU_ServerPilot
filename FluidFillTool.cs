using System;
using Together;
using UnityEngine;

namespace CU_ServerPilot;

/// <summary>
/// World-liquid painting on the Host: original FluidManager.StartFill floodfill, or one raw liquid cell.
/// Single-cell uses SetLiquid only; Together's normal fluid simulation applies falling/spreading afterwards.
/// This is separate from the 'add liquid into an item in hand' list in Spawn.
/// </summary>
public static class FluidFillTool
{
    public readonly struct FluidOption
    {
        public readonly byte Id;
        public readonly string Name;
        public FluidOption(byte id, string name) { Id = id; Name = name; }
    }

    // These are the original byte ids used by FluidManager.LiquidName/FixedUpdate, NOT item-liquid keys.
    public static readonly FluidOption[] Options =
    {
        new FluidOption(1, "水"),
        new FluidOption(2, "荧光藻"),
        new FluidOption(3, "原油"),
        new FluidOption(4, "树汁"),
        new FluidOption(5, "污水"),
        new FluidOption(6, "岩浆"),
        new FluidOption(7, "猩红垢泥")
    };

    public static byte SelectedId = 3;
    public static bool Active { get; private set; }
    public static bool SingleCell { get; private set; }

    public static string SelectedName
    {
        get
        {
            for (int i = 0; i < Options.Length; i++) if (Options[i].Id == SelectedId) return Options[i].Name;
            return "液体 " + SelectedId;
        }
    }

    public static void Activate(bool single)
    {
        Active = true;
        SingleCell = single;
        ConsoleManager.SendFeedback((single ? "单格液体模式" : "原版 Floodfill 模式") + "已开启：选中 " + SelectedName + "，右键点世界放一次，PgDn 取消");
    }

    public static void Deactivate()
    {
        if (!Active) return;
        Active = false;
        ConsoleManager.SendFeedback("已退出世界液体填充模式");
    }

    public static void CancelSilent() { Active = false; }

    public static void Tick()
    {
        if (!Active) return;
        if (Input.GetKeyDown(KeyCode.PageDown)) { Deactivate(); return; }
        if (!Input.GetMouseButtonDown(1)) return;
        FillAtMouse();
    }

    private static void FillAtMouse()
    {
        try
        {
            if (!Net.IsRunning || !Net.IsServer)
            {
                ConsoleManager.SendFeedback("世界液体填充只能由房主(Host)执行");
                return;
            }
            WorldGeneration w = WorldGeneration.world;
            FluidManager fm = FluidManager.main;
            if (w == null || fm == null || fm.fluid == null)
            {
                ConsoleManager.SendFeedback("世界或液体系统尚未加载");
                return;
            }
            Vector2 mouseWorld = SpawnTool.GetMouseWorldPos();
            Vector2Int bp = w.WorldToBlockPos(mouseWorld);
            if (bp.x < 1 || bp.y < 1 || bp.x >= w.width || bp.y >= w.height)
            {
                ConsoleManager.SendFeedback("鼠标在地图范围外");
                return;
            }
            if (w.GetBlock(bp) != 0)
            {
                ConsoleManager.SendFeedback("鼠标处不是空气，不能填液体");
                return;
            }
            if (fm.HasLiquid(bp))
            {
                ConsoleManager.SendFeedback("鼠标处已有液体");
                return;
            }

            UndoManager.PushUndo("液体填充");
            if (SingleCell)
            {
                fm.SetLiquid(bp.x, bp.y, SelectedId);
                try { fm.RenderFluids(); } catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] RenderFluids after single-cell: " + e.Message); }
                ConsoleManager.SendFeedback("已放 1 格 " + SelectedName + " @ " + bp.x + "," + bp.y + "（之后由原版液体物理自由流动）");
                Plugin.Log.LogInfo("[CU_ServerPilot] world-liquid single id=" + SelectedId + " at " + bp.x + "," + bp.y);
            }
            else
            {
                // Original console floodfill: down + sideways only, max 2048 cells; if the area exceeds that, StartFill changes nothing.
                fm.StartFill(bp, SelectedId, 2048);
                try { fm.RenderFluids(); } catch (Exception e) { Plugin.Log.LogWarning("[CU_ServerPilot] RenderFluids after floodfill: " + e.Message); }
                bool landed = fm.GetLiquid(bp.x, bp.y) == SelectedId;
                if (landed) ConsoleManager.SendFeedback("原版 Floodfill 完成：" + SelectedName + " @ " + bp.x + "," + bp.y + "（最多 2048 格；超过则原版整次放弃）");
                else ConsoleManager.SendFeedback("原版 Floodfill 没有填写：可能超过 2048 格上限，水体太大而被原版取消");
                Plugin.Log.LogInfo("[CU_ServerPilot] world-liquid floodfill id=" + SelectedId + " at " + bp.x + "," + bp.y + " landed=" + landed);
            }
        }
        catch (Exception e)
        {
            ConsoleManager.SendFeedback("液体填充失败: " + e.Message);
            Plugin.Log.LogWarning("[CU_ServerPilot] world-liquid fill error: " + e);
        }
    }
}
