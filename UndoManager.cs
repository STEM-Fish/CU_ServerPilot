using System;
using System.Collections.Generic;
using UnityEngine;

namespace CU_ServerPilot;

// One-level logical undo stack for map building. Each entry is a full v7 in-memory snapshot
// (blocks + fluids + map items + buildings + decorations); player inventories are not included.
// A continuous mouse gesture (brush drag / repeated entity placement) is coalesced into ONE entry.
public static class UndoManager
{
    public sealed class Entry
    {
        public string Label;
        public MapSave.SaveData Data;
        public float CreatedAt;
    }

    private const int MaxDepth = 8;
    private static readonly List<Entry> Stack = new List<Entry>();
    private static bool _gestureActive;
    private static string _gestureLabel;
    private static WorldGeneration _gestureWorld;

    public static int Count => Stack.Count;
    public static string NextLabel => Stack.Count == 0 ? "" : Stack[Stack.Count - 1].Label;

    public static void PushUndo(string label)
    {
        if (WorldGeneration.world == null) return;
        try
        {
            if (Together.Net.IsRunning && !Together.Net.IsServer)
                return; // only the Host edits the real map
            bool mouseHeld = Input.GetMouseButton(0) || Input.GetMouseButton(1);
            if (_gestureActive && mouseHeld && ReferenceEquals(_gestureWorld, WorldGeneration.world) && _gestureLabel == label)
                return; // same continuous drag: keep the snapshot from before the first cell
            var data = MapSave.CaptureAllNow();
            if (data == null) return;
            var e = new Entry { Label = label ?? "建造", Data = data, CreatedAt = Time.unscaledTime };
            Stack.Add(e);
            if (Stack.Count > MaxDepth) Stack.RemoveAt(0);
            _gestureActive = mouseHeld;
            _gestureLabel = label;
            _gestureWorld = WorldGeneration.world;
            Plugin.Log.LogInfo($"[CU_ServerPilot] 撤回点入栈 '{e.Label}' (depth={Stack.Count})");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("[CU_ServerPilot] Undo snapshot failed: " + ex.Message);
        }
    }

    public static bool Undo()
    {
        if (Stack.Count == 0)
        {
            ConsoleManager.SendFeedback("没有可撤回的建造");
            return false;
        }
        Entry e = Stack[Stack.Count - 1];
        if (e.Data == null || WorldGeneration.world == null) { Stack.RemoveAt(Stack.Count - 1); return false; }
        bool ok = false;
        try
        {
            ok = MapSave.ApplySnapshot(e.Data, "撤回：" + e.Label);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("[CU_ServerPilot] Undo failed: " + ex);
            ConsoleManager.SendFeedback("撤回失败: " + ex.Message);
        }
        if (ok)
        {
            Stack.RemoveAt(Stack.Count - 1);
            _gestureActive = false; _gestureLabel = null;
            Plugin.Log.LogInfo($"[CU_ServerPilot] 已撤回 '{e.Label}'，剩余 {Stack.Count} 步");
        }
        return ok;
    }

    public static void Clear()
    {
        Stack.Clear();
        _gestureActive = false;
        _gestureLabel = null;
        _gestureWorld = null;
    }

    // Called every frame from ModUI.Update (works with the panel closed and with a cursor mode active).
    public static void Tick()
    {
        var w = WorldGeneration.world;
        if (!ReferenceEquals(_gestureWorld, w) || w == null)
        {
            if (Stack.Count > 0) Stack.Clear();
            _gestureActive = false; _gestureLabel = null; _gestureWorld = null;
        }
        bool mouseHeld = Input.GetMouseButton(0) || Input.GetMouseButton(1);
        if (!mouseHeld && _gestureActive) { _gestureActive = false; _gestureLabel = null; }

        bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (ctrl && Input.GetKeyDown(KeyCode.Z) && GUIUtility.keyboardControl == 0)
            Undo();
    }
}
