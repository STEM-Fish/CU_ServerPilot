using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CU_ServerPilot;

// ============================================================================
//  ModUI - IMGUI 控制面板（标签页版，需求 5/6）
//  ---------------------------------------------------------------------------
//  标签页:
//   [初始物资] [Spawn] [地图编辑] [战斗辅助] [存档]
//  现代简约风格：深色半透明面板 + 强调色高亮 + 统一圆角观感
//  存档页为占位（下一版完整实现存档/加载/导出导入）
// ============================================================================

public static class ModUI
{
    private static Rect windowRect = new Rect(0, 0, 760, 900);
    private static bool windowVisible = true;
    private static bool rectInitialized;
    private const int WindowId = 57322;

    private static int activeTab;
    private static readonly string[] TabNames = { "初始物资", "Spawn", "地图编辑", "战斗辅助", "状态", "存档", "随机地图", "建筑地图", "代理战争" };

    // 整体滚动
    private static Vector2 windowScrollPos;

    // Tab1 初始物资
    private static bool editGiftMode;
    private static readonly Dictionary<string, (string count, string param)> editGifts = new Dictionary<string, (string, string)>();
    private static string giftFilter = "";
    private static Vector2 giftScrollPos;
    private static string giftTarget = TargetPicker.AllTarget;

    // Tab2 Spawn
    private static string spawnFilter = "";
    private static string spawnCount = "1";
    private static string spawnParam = "1";
    private static string spawnTarget = TargetPicker.CursorTarget;
    private static Vector2 targetScrollPos;
    private static string liquidFilter = "";
    private static string liquidMl = "100";
    private static Vector2 spawnScrollPos;
    private static Vector2 liquidScrollPos;
    private static string decorFilter = "";
    private static Vector2 decorScrollPos;
    private static bool decorCursorActive;
    private static bool decorEraser;
    private static float lastDecorTime = -999f;
    private static DecorEntry selectedDecor;
    // 生物倍率编辑框（独立字符串，点"应用"才写 cfg）
    private static string biomeMultInput;
    // 光标放置模式（左键选中 / 右键放置 / PgDn 取消）
    private static bool spawnCursorActive;
    private static string selectedSpawnItem;
    private static float lastSpawnTime = -999f;

    // Tab3 地图编辑
    private static string blockFilter = "";
    private static string brushSize = "1";
    private static Vector2 blockScrollPos;
    private static bool mapEditActive;
    private static bool eraserMode;
    private static int selectedBlock = -1;
    private static Vector2Int lastPlacedGrid = new Vector2Int(int.MinValue, int.MinValue);
    // 矩形填充（魔法棒）状态：左键点第一角，再左键点对角 → 用 selectedBlock 批量填充
    private static bool rectFillMode;
    private static bool rectFillHasAnchor;
    private static Vector2Int rectFillAnchor;

    // 原版建筑实体（真实 BuildingEntity；区别于上方 DecorSpawner 的幽灵装饰）
    private static string entityFilter = "";
    private static Vector2 entityScrollPos;
    private static bool entityCursorActive;
    private static BuildingEntityEntry selectedEntity;
    private static float lastEntityTime = -999f;
    private static Vector2Int lastEntityGrid = new Vector2Int(int.MinValue, int.MinValue);

    // Tab4 战斗辅助
    // （直接绑 cfg）

    private static List<string> allItems;
    private static List<string> allLiquids;
    private static List<MapEditor.BlockEntry> allBlocks;

    // 样式
    private static GUIStyle windowStyle;
    private static GUIStyle labelStyle;
    private static GUIStyle smallLabelStyle;
    private static GUIStyle buttonStyle;
    private static GUIStyle accentButtonStyle;
    private static GUIStyle itemButtonStyle;
    private static GUIStyle toggleStyle;
    private static GUIStyle toolbarStyle;
    private static GUIStyle titleStyle;
    private static GUIStyle accentLabelStyle;
    private static GUIStyle previewTextStyle;
    private static Texture2D winBgTex;
    private static GUIStyle captionStyle, badgeStyle, sectionStyle, sectionBarStyle, dividerStyle, itemLabelStyle;
    private static Texture2D accentBarTex, dividerTex;
    private static Color accent = new Color(0.25f, 0.82f, 0.90f);

    internal static void ToggleVisible()
    {
        windowVisible = !windowVisible;
        Plugin.Log.LogInfo($"[CU_ServerPilot] 面板: {(windowVisible ? "显示" : "隐藏")}");
    }

    public static void Draw()
    {
        if (!windowVisible) return;
        EnsureStyles();

        // 进游戏世界后游戏可能改动 GUI 状态，这里强制复位，避免 UI 样式异常
        GUI.color = Color.white;
        GUI.enabled = true;

        if (allItems == null || allItems.Count == 0) allItems = ItemCatalog.GetAllItems();
        if (allLiquids == null) allLiquids = LiquidManager.GetLiquidList();

        if (!rectInitialized)
        {
            rectInitialized = true;
            windowRect.x = Screen.width - windowRect.width - 16;
            windowRect.y = Screen.height - windowRect.height - 40;
        }
        windowRect.x = Mathf.Clamp(windowRect.x, -windowRect.width + 80, Screen.width - 60);
        windowRect.y = Mathf.Clamp(windowRect.y, 0, Screen.height - 40);
        windowRect = GUI.Window(WindowId, windowRect, WindowFunc, "", windowStyle);
    }

    private static void WindowFunc(int id)
    {
        // 窗口底层：纵向渐变（上蓝黑 → 下近黑），无圆角扁平风格
        if (winBgTex != null) GUI.DrawTexture(new Rect(-8, -28, windowRect.width + 16, windowRect.height + 34), winBgTex);
        if (accentBarTex != null) GUI.DrawTexture(new Rect(0, 0, windowRect.width, 3), accentBarTex);
        // 自绘标题区：青色侧条 + 主标题/副标题 + 版本徽章
        GUILayout.BeginHorizontal();
        GUILayout.Box("", sectionBarStyle, GUILayout.Width(4), GUILayout.Height(37));
        GUILayout.BeginVertical();
        GUILayout.Label("CU ServerPilot", titleStyle);
        GUILayout.Label("CONTROL DECK  //  房间 · 装备 · 地图 · 代理战争", captionStyle);
        GUILayout.EndVertical();
        GUILayout.FlexibleSpace();
        GUILayout.Label("v" + VersionCheck.CurrentVersion, badgeStyle, GUILayout.Height(26));
        GUILayout.EndHorizontal();
        GUILayout.Space(5);
        GUILayout.BeginHorizontal();
        if (HoverButton("↶ 撤回上一步", buttonStyle, GUILayout.Width(138))) UndoManager.Undo();
        GUILayout.Label(UndoManager.Count > 0
            ? $"可撤回 {UndoManager.Count}/8 步 · 上一步：{UndoManager.NextLabel}"
            : "撤回栈为空 · 建造、擦除、生成物品/装饰、液体都可撤", smallLabelStyle);
        GUILayout.EndHorizontal();
        if (VersionCheck.HasNew)
            GUILayout.Label($"发现新版本 v{VersionCheck.LatestVersion}（GitHub 可下载）", accentLabelStyle);
        GUILayout.Space(4);
        GUILayout.Box("", dividerStyle, GUILayout.Height(1), GUILayout.ExpandWidth(true));
        GUILayout.Space(4);
        // 标签页：9 个标签排成 5+4 两行，宽度一致；当前页青色高亮
        int tabCols = 5;
        float tabWidth = (windowRect.width - 44f - tabCols * 4f) / tabCols;
        for (int rowStart = 0; rowStart < TabNames.Length; rowStart += tabCols)
        {
            GUILayout.BeginHorizontal();
            int rowEnd = Math.Min(TabNames.Length, rowStart + tabCols);
            for (int i = rowStart; i < rowEnd; i++)
                if (HoverButton(TabNames[i], i == activeTab ? accentButtonStyle : toolbarStyle, GUILayout.Width(tabWidth))) activeTab = i;
            GUILayout.EndHorizontal();
        }
        GUILayout.Space(3);
        windowScrollPos = GUILayout.BeginScrollView(windowScrollPos,
            GUILayout.Width(windowRect.width - 24), GUILayout.Height(windowRect.height - 160));
        switch (activeTab)
        {
            case 0: DrawTabGifts(); break;
            case 1: DrawTabSpawn(); break;
            case 2: DrawTabMap(); break;
            case 3: DrawTabCombat(); break;
            case 4: DrawTabMoodles(); break;
            case 5: DrawTabSave(); break;
            case 6: DrawTabRandomRooms(); break;
            case 7: DrawTabBuildingMap(); break;
            case 8: ProxyWar.DrawTab(); break;
        }
        GUILayout.EndScrollView();
        GUILayout.Box("", dividerStyle, GUILayout.Height(1), GUILayout.ExpandWidth(true));
        GUILayout.Label("F5 显示 / 隐藏    ·    拖动标题栏移动面板    ·    Ctrl+Z 撤销    ·    顶栏右侧为版本号", captionStyle);
        // 0.27.13: restore dragging after the custom-drawn header replaced the old title bar.
        // Reserve the top title/caption strip (not the tabs/buttons) as the drag handle.
        GUI.DragWindow(new Rect(0f, 0f, windowRect.width - 130f, 62f));
    }

    // 供其他面板（如 ProxyWar）复用的统一样式入口
    public static bool SecondaryButton(string text, params GUILayoutOption[] options) { EnsureStyles(); return HoverButton(text, buttonStyle, options); }
    public static bool PrimaryButton(string text, params GUILayoutOption[] options) { EnsureStyles(); return HoverButton(text, accentButtonStyle, options); }
    public static void SectionTitle(string text)
    {
        EnsureStyles(); GUILayout.Space(7);
        GUILayout.BeginHorizontal();
        GUILayout.Box("", sectionBarStyle, GUILayout.Width(3), GUILayout.Height(22));
        GUILayout.Label(text, sectionStyle);
        GUILayout.EndHorizontal(); GUILayout.Space(2);
    }
    public static void SubTitle(string text) { EnsureStyles(); GUILayout.Label(text, accentLabelStyle); }
    public static void Caption(string text) { EnsureStyles(); GUILayout.Label(text, smallLabelStyle); }

    // ==========================================================================
    //  目标选择器（单选列表）：固定项 + 服务器玩家
    // ==========================================================================
    private static void DrawTargetPicker(ref string selected, bool allowCursor)
    {
        var targets = new List<string>();
        if (allowCursor) targets.Add(TargetPicker.CursorTarget);
        targets.AddRange(TargetPicker.GetTargets());
        if (!targets.Contains(selected)) selected = targets.Count > 0 ? targets[0] : TargetPicker.AllTarget;

        GUILayout.Label("目标:", labelStyle);
        targetScrollPos = GUILayout.BeginScrollView(targetScrollPos, GUILayout.Height(86));
        foreach (var t in targets)
        {
            bool sel = selected == t;
            bool newSel = GUILayout.Toggle(sel, " " + t, toggleStyle);
            if (newSel && !sel) selected = t;
        }
        GUILayout.EndScrollView();
    }

    // ==========================================================================
    //  Tab1 初始物资（multi-select + 数量 + 参数 + 目标）
    // ==========================================================================
    private static void DrawTabGifts()
    {
        bool ge = StartupGifts.GetGiftEnabled();
        ge = GUILayout.Toggle(ge, " 开局道具（启用/关闭）", toggleStyle);
        StartupGifts.SetGiftEnabled(ge);

        if (editGiftMode)
        {
            GUILayout.Label($"编辑初始物资（已选 {editGifts.Count}）: 名称 | 数量 | 参数(耐久)", labelStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("搜索:", labelStyle, GUILayout.Width(56));
            giftFilter = GUILayout.TextField(giftFilter, 24);
            GUILayout.EndHorizontal();

            var shown = Filter(allItems, giftFilter);
            giftScrollPos = GUILayout.BeginScrollView(giftScrollPos, GUILayout.Height(280));
            foreach (var name in shown)
            {
                GUILayout.BeginHorizontal();
                bool sel = editGifts.ContainsKey(name);
                bool newSel = GUILayout.Toggle(sel, "", toggleStyle, GUILayout.Width(20));
                if (newSel != sel)
                {
                    if (newSel) editGifts[name] = ("1", "0");
                    else editGifts.Remove(name);
                }
                string label = Translations.ItemName(name);
                GUILayout.Label(label == name ? name : $"{label} ({name})", smallLabelStyle, GUILayout.Width(150));
                if (sel)
                {
                    var e = editGifts[name];
                    GUILayout.Label("x", smallLabelStyle, GUILayout.Width(12));
                    e.count = GUILayout.TextField(e.count, 3, GUILayout.Width(32));
                    GUILayout.Label("参", smallLabelStyle, GUILayout.Width(20));
                    e.param = GUILayout.TextField(e.param, 5, GUILayout.Width(48));
                    editGifts[name] = e;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            if (HoverButton("全选", buttonStyle)) foreach (var n in allItems) if (!editGifts.ContainsKey(n)) editGifts[n] = ("1", "0");
            if (HoverButton("清空", buttonStyle)) editGifts.Clear();
            if (HoverButton("保存配置", accentButtonStyle))
            {
                var parts = editGifts
                    .OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(kv => $"{kv.Key}:{kv.Value.count}:{kv.Value.param}");
                StartupGifts.SetGiftItems(string.Join(",", parts));
                editGiftMode = false;
                ConsoleManager.SendFeedback($"初始物资已保存（{editGifts.Count} 项）");
            }
            if (HoverButton("取消", buttonStyle)) editGiftMode = false;
            GUILayout.EndHorizontal();
        }
        else
        {
            GUILayout.Label("当前配置:", labelStyle);
            GUILayout.Label(StartupGifts.GetConfigText(), smallLabelStyle);
            GUILayout.BeginHorizontal();
            if (HoverButton("编辑初始物资", buttonStyle))
                EnterGiftEdit();
            if (HoverButton("立即发放", accentButtonStyle))
                SpawnTool.GiveGiftsToTarget(giftTarget);
            GUILayout.EndHorizontal();
            GUILayout.Space(2);
            DrawTargetPicker(ref giftTarget, allowCursor: false);
        }
    }

    private static void EnterGiftEdit()
    {
        editGiftMode = true;
        editGifts.Clear();
        foreach (var g in StartupGifts.ParseGifts())
            editGifts[g.Name] = (g.Count.ToString(), g.Param.ToString("0.##"));
        giftFilter = "";
    }

    // ==========================================================================
    //  Tab2 Spawn 工具（物品/液体，数量/参数/对象）
    // ==========================================================================
    private static void DrawTabSpawn()
    {
        DrawTargetPicker(ref spawnTarget, allowCursor: true);

        GUILayout.BeginHorizontal();
        GUILayout.Label("数量:", labelStyle, GUILayout.Width(56));
        spawnCount = GUILayout.TextField(spawnCount, 4, GUILayout.Width(50));
        GUILayout.Label("参数:", labelStyle, GUILayout.Width(56));
        spawnParam = GUILayout.TextField(spawnParam, 6, GUILayout.Width(60));
        GUILayout.Label("(0~1 比例,1=满)", smallLabelStyle);
        GUILayout.EndHorizontal();

        // 超级物品开关
        bool si = SuperItem.GetEnabled();
        si = GUILayout.Toggle(si, " 超级物品", toggleStyle);
        SuperItem.SetEnabled(si);
        if (si)
        {
            bool ld = SuperItem.GetLockDurability();
            ld = GUILayout.Toggle(ld, " 耐久100%", toggleStyle);
            SuperItem.SetLockDurability(ld);
            bool ng = SuperItem.GetNoGravity();
            ng = GUILayout.Toggle(ng, " 无重力", toggleStyle);
            SuperItem.SetNoGravity(ng);
        }

        // 光标放置模式状态提示
        if (spawnCursorActive && spawnTarget == TargetPicker.CursorTarget)
        {
            string label = Translations.ItemName(selectedSpawnItem);
            GUILayout.Label($"光标放置: {label} — 右键放置，PgDn 取消", accentLabelStyle);
        }

        GUILayout.Label(spawnTarget == TargetPicker.CursorTarget ? "物品列表（左键选中）:" : "物品列表（点击发放）:", labelStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label("搜索:", labelStyle, GUILayout.Width(56));
        spawnFilter = GUILayout.TextField(spawnFilter, 24);
        GUILayout.EndHorizontal();

        var shown = Filter(allItems, spawnFilter);
        spawnScrollPos = GUILayout.BeginScrollView(spawnScrollPos, GUILayout.Height(220));
        foreach (var name in shown)
        {
            string label = Translations.ItemName(name);
            bool sel = spawnCursorActive && spawnTarget == TargetPicker.CursorTarget && selectedSpawnItem == name;
            if (HoverButton(label == name ? name : $"{label} ({name})", sel ? accentButtonStyle : itemButtonStyle))
                DoSpawn(name);
        }
        GUILayout.EndScrollView();

        GUILayout.Space(4);

        // 生物生成倍率（平衡器）
        bool bb = BiomeBalance.GetEnabled();
        bb = GUILayout.Toggle(bb, " 生物生成倍率（每5秒平衡）", toggleStyle);
        BiomeBalance.SetEnabled(bb);
        if (bb)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("倍率:", labelStyle, GUILayout.Width(56));
            // 独立编辑框：不随 cfg 实时重置输入（避免输入过程被截断），点"应用"才生效
            if (biomeMultInput == null) biomeMultInput = BiomeBalance.GetMultiplier().ToString("0.##");
            biomeMultInput = GUILayout.TextField(biomeMultInput, 4, GUILayout.Width(50));
            if (HoverButton("应用", buttonStyle))
            {
                if (float.TryParse(biomeMultInput, out float bv))
                {
                    BiomeBalance.SetMultiplier(bv);
                    ConsoleManager.SendFeedback($"生物倍率已设为 {BiomeBalance.GetMultiplier():0.##}");
                }
                else ConsoleManager.SendFeedback("倍率无效，请输入数字");
            }
            GUILayout.Label("(0.1~3, 1=原样)", smallLabelStyle);
            GUILayout.EndHorizontal();
        }

        GUILayout.Space(6);

        GUILayout.Label("液体（点击=加入主手容器）:", labelStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label("搜索:", labelStyle, GUILayout.Width(56));
        liquidFilter = GUILayout.TextField(liquidFilter, 16);
        GUILayout.Label("毫升:", labelStyle, GUILayout.Width(56));
        liquidMl = GUILayout.TextField(liquidMl, 6, GUILayout.Width(60));
        GUILayout.EndHorizontal();
        var liqShown = Filter(allLiquids, liquidFilter);
        liquidScrollPos = GUILayout.BeginScrollView(liquidScrollPos, GUILayout.Height(110));
        foreach (var liq in liqShown)
        {
            string label = Translations.LiquidName(liq);
            if (HoverButton(label == liq ? liq : $"{label} ({liq})", itemButtonStyle))
            {
                if (!float.TryParse(liquidMl, out float ml)) ml = 100f;
                LiquidManager.AddToHandContainer(liq, ml);
            }
        }
        GUILayout.EndScrollView();

        GUILayout.Space(10);
        GUILayout.Label("世界液体填充（实体 liquid，Host；右键点世界一次 / PgDn 取消）:", labelStyle);
        GUILayout.Label("当前: " + FluidFillTool.SelectedName + (FluidFillTool.Active ? (FluidFillTool.SingleCell ? "  [单格物理模式 开启]" : "  [Floodfill 模式 开启]") : "  [未开启]"), accentLabelStyle);
        GUILayout.BeginHorizontal();
        for (int i = 0; i < FluidFillTool.Options.Length; i++)
        {
            var op = FluidFillTool.Options[i];
            bool picked = FluidFillTool.SelectedId == op.Id;
            if (HoverButton((picked ? "● " : "") + op.Name, picked ? accentButtonStyle : itemButtonStyle))
            {
                FluidFillTool.SelectedId = op.Id;
                if (!FluidFillTool.Active)
                {
                    ClearOtherCursorsForLiquidFill();
                    FluidFillTool.Activate(false);   // selecting a liquid arms the normal floodfill immediately
                }
            }
        }
        GUILayout.EndHorizontal();
        bool floodOn = FluidFillTool.Active && !FluidFillTool.SingleCell;
        bool floodNew = GUILayout.Toggle(floodOn, " Floodfill：右键点一次，原版向下/向两侧填（上限 2048 格）", toggleStyle);
        if (floodNew != floodOn) { if (floodNew) { ClearOtherCursorsForLiquidFill(); FluidFillTool.Activate(false); } else FluidFillTool.CancelSilent(); }
        bool singleOn = FluidFillTool.Active && FluidFillTool.SingleCell;
        bool singleNew = GUILayout.Toggle(singleOn, " 单格（带物理）：右键点一次只 SetLiquid 1 格，之后由液体物理流动", toggleStyle);
        if (singleNew != singleOn) { if (singleNew) { ClearOtherCursorsForLiquidFill(); FluidFillTool.Activate(true); } else FluidFillTool.CancelSilent(); }
        GUILayout.Label("填的是世界液体（1 水 / 2 荧光藻 / 3 原油 / 4 树汁 / 5 污水 / 6 岩浆 / 7 猩红垢泥）；上方旧列表才是「加入主手容器」。", smallLabelStyle);
    }

    private static void ClearOtherCursorsForLiquidFill()
    {
        entityCursorActive = false;
        selectedEntity = null;
        lastEntityGrid = new Vector2Int(int.MinValue, int.MinValue);
        decorCursorActive = false;
        decorEraser = false;
        spawnCursorActive = false;
        mapEditActive = false;
        eraserMode = false;
        rectFillMode = false;
        rectFillHasAnchor = false;
        lastPlacedGrid = new Vector2Int(int.MinValue, int.MinValue);
    }

    // Keep the three world-cursor modes exclusive: typing a left click for fill selection must not also
    // trigger a spawn/decor/liquid cursor still armed underneath.
    private static void CancelOtherModesForMap()
    {
        entityCursorActive = false;
        selectedEntity = null;
        lastEntityGrid = new Vector2Int(int.MinValue, int.MinValue);
        spawnCursorActive = false;
        selectedSpawnItem = null;
        decorCursorActive = false;
        decorEraser = false;
        FluidFillTool.CancelSilent();
        lastPlacedGrid = new Vector2Int(int.MinValue, int.MinValue);
    }

    private static bool IsMouseOverModWindow()
    {
        if (!windowVisible) return false;
        // Input.mousePosition is bottom-left origin; IMGUI windowRect is top-left origin.
        Vector2 guiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        return windowRect.Contains(guiMouse);
    }

    private static void DoSpawn(string name)
    {
        if (spawnTarget == TargetPicker.CursorTarget)
        {
            // 光标目标：左键选中，进入放置模式（右键放置，PgDn 取消）
            selectedSpawnItem = name;
            spawnCursorActive = true;
            entityCursorActive = false; selectedEntity = null;
            decorCursorActive = false; decorEraser = false;
            mapEditActive = false; rectFillMode = false; rectFillHasAnchor = false; eraserMode = false;
            FluidFillTool.CancelSilent();
            ConsoleManager.SendFeedback($"已选中 {name} — 右键放置到鼠标位置，PgDn 取消");
            return;
        }
        int c = ParseInt(spawnCount, 1);
        float p = ParseFloat(spawnParam, 1f);
        SpawnTool.SpawnToTarget(spawnTarget, name, c, p);
    }

    // ==========================================================================
    //  Tab3 地图编辑（方块放置）
    // ==========================================================================
    private static void DrawTabMap()
    {
        // 每次都从 MapEditor 拿（内部有缓存 + 2 秒重试），避免缓存空结果
        allBlocks = MapEditor.GetBlocks();

        GUILayout.Label("建筑方块工具", accentLabelStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label("刷子半径:", labelStyle, GUILayout.Width(76));
        brushSize = GUILayout.TextField(brushSize, 2, GUILayout.Width(48));
        bool er = GUILayout.Toggle(eraserMode && mapEditActive, " 橡皮擦（方块 + 建筑实体 + 散落物品）", toggleStyle);
        GUILayout.EndHorizontal();
        if (er && !(eraserMode && mapEditActive))
        {
            eraserMode = true; mapEditActive = true; selectedBlock = -1;
            rectFillMode = false; rectFillHasAnchor = false;
            CancelOtherModesForMap();
        }
        else if (!er && eraserMode && mapEditActive) { eraserMode = false; }

        bool rectOn = rectFillMode && mapEditActive;
        bool rectNew = GUILayout.Toggle(rectOn, " 矩形填充（魔法棒）：左键点左上角 → 左键点右下角（对角）→ 用所选方块填满", toggleStyle);
        if (rectNew != rectOn)
        {
            if (rectNew)
            {
                rectFillMode = true; eraserMode = false; mapEditActive = true; rectFillHasAnchor = false;
                CancelOtherModesForMap();
            }
            else { rectFillMode = false; rectFillHasAnchor = false; }
        }

        // 放置模式状态提示
        if (mapEditActive)
        {
            string tip;
            if (rectFillMode)
            {
                tip = rectFillHasAnchor
                    ? $"矩形填充：第一角 ({rectFillAnchor.x},{rectFillAnchor.y}) 已选 — 左键点对角；右键取消当前矩形，PgDn 退出"
                    : $"矩形填充（魔法棒）：在下方选方块 → 左键点左上角；右键取消，PgDn 退出（当前 {GetBlockDisplay(selectedBlock)}）";
            }
            else if (eraserMode) tip = "橡皮擦模式 — 右键按住擦除：方块、原版建筑实体、散落物品（含容器内物品）；红框，PgDn 取消。玩家物品栏不受影响。";
            else tip = $"放置: {GetBlockDisplay(selectedBlock)} — 对准位置会画青色框，右键按住放置，PgDn 取消";
            GUILayout.Label(tip, accentLabelStyle);
        }

        GUILayout.Label("方块列表（左键选中）:", labelStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label("搜索:", labelStyle, GUILayout.Width(56));
        blockFilter = GUILayout.TextField(blockFilter, 24);
        GUILayout.EndHorizontal();

        // 方块搜索：支持中文名（翻译）或原名
        var shown = allBlocks.Where(b =>
            string.IsNullOrWhiteSpace(blockFilter) ||
            b.Name.Contains(blockFilter.Trim().ToLowerInvariant()) ||
            Translations.BlockName(b.Name).Contains(blockFilter.Trim().ToLowerInvariant())
        ).ToList();
        blockScrollPos = GUILayout.BeginScrollView(blockScrollPos, GUILayout.Height(220));
        foreach (var b in shown)
        {
            string label = Translations.BlockName(b.Name);
            string display = label == b.Name ? $"{b.Name} [{b.Id}]" : $"{label} ({b.Name}) [{b.Id}]";
            bool sel = mapEditActive && !eraserMode && selectedBlock == b.Id;
            if (HoverButton(display, sel ? accentButtonStyle : itemButtonStyle))
            {
                selectedBlock = b.Id;
                eraserMode = false;
                mapEditActive = true;
                CancelOtherModesForMap();
            }
        }
        GUILayout.EndScrollView();

        GUILayout.Space(8);

        // ---- 其他建筑实体（原版 BuildingEntity，不是方块也不是幽灵装饰） ----
        GUILayout.Label("其他建筑实体（原版 BuildingEntity — 左键选中，右键放置，PgDn 取消）:", labelStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label("搜索:", labelStyle, GUILayout.Width(56));
        entityFilter = GUILayout.TextField(entityFilter, 24);
        GUILayout.EndHorizontal();
        if (entityCursorActive)
        {
            string etip = selectedEntity == null
                ? "建筑实体：请从下方列表选一项"
                : $"实体放置: [{selectedEntity.Category}] {selectedEntity.Display} ({selectedEntity.Prefab}) — 对准空气格右键放置，PgDn 取消";
            GUILayout.Label(etip, accentLabelStyle);
        }
        GUILayout.Label($"真实原版预置（含原脚本/碰撞/光照，不是幽灵装饰）：共 {BuildingEntityPlacement.GetAll().Count} 种 — 发光草、地生树、照明灯、地雷、铁丝网等。右键放一个，按住拖动可连续放；地雷/铁丝网会真的生效。", smallLabelStyle);
        string ef = (entityFilter ?? "").Trim().ToLowerInvariant();
        var entityShown = BuildingEntityPlacement.GetAll().Where(en =>
            string.IsNullOrEmpty(ef) ||
            en.Prefab.ToLowerInvariant().Contains(ef) ||
            en.Display.ToLowerInvariant().Contains(ef) ||
            en.Category.ToLowerInvariant().Contains(ef) ||
            en.Aliases.ToLowerInvariant().Contains(ef)).ToList();
        GUILayout.Label($"匹配显示 {entityShown.Count} / {BuildingEntityPlacement.GetAll().Count} 种（支持中文名、英文资源ID或别名）", smallLabelStyle);
        entityScrollPos = GUILayout.BeginScrollView(entityScrollPos, GUILayout.Height(170));
        foreach (var en in entityShown)
        {
            bool esel = entityCursorActive && selectedEntity == en;
            string elabel = $"[{en.Category}] {en.Display} ({en.Prefab})";
            if (HoverButton(elabel, esel ? accentButtonStyle : itemButtonStyle))
            {
                selectedEntity = en;
                entityCursorActive = true;
                lastEntityGrid = new Vector2Int(int.MinValue, int.MinValue);
                decorCursorActive = false; decorEraser = false;
                spawnCursorActive = false; selectedSpawnItem = null;
                mapEditActive = false; rectFillMode = false; rectFillHasAnchor = false; eraserMode = false;
                FluidFillTool.CancelSilent();
                ConsoleManager.SendFeedback($"已选中建筑实体 [{en.Category}] {en.Display} ({en.Prefab}) — 对准空气格右键放置，PgDn 取消");
            }
        }
        GUILayout.EndScrollView();

        GUILayout.Space(8);

        // ---- 背景装饰物（装饰/物品；左键选中，右键放置，PgDn 取消） ----
        bool de = GUILayout.Toggle(decorEraser, " 装饰橡皮擦（右键擦除）", toggleStyle);
        if (de != decorEraser) { decorEraser = de; if (de) decorCursorActive = true; }
        GUILayout.Label("背景装饰（装饰/物品 — 左键选中，右键放置，PgDn 取消）:", labelStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label("搜索:", labelStyle, GUILayout.Width(56));
        decorFilter = GUILayout.TextField(decorFilter, 16);
        GUILayout.EndHorizontal();
        if (decorCursorActive)
        {
            string tip = decorEraser
                ? "装饰橡皮擦 — 右键擦除装饰/物品，PgDn 取消"
                : $"装饰放置: [{TypeTag(selectedDecor?.Type)}] {selectedDecor?.Display} — 右键放置，PgDn 取消";
            GUILayout.Label(tip, accentLabelStyle);
        }
        var decorAll = DecorSpawner.GetAll();
        var decorShown = string.IsNullOrWhiteSpace(decorFilter)
            ? decorAll
            : decorAll.Where(x =>
                x.Name.Contains(decorFilter.Trim().ToLowerInvariant()) ||
                x.Display.Contains(decorFilter.Trim().ToLowerInvariant())).ToList();
        decorScrollPos = GUILayout.BeginScrollView(decorScrollPos, GUILayout.Height(150));
        foreach (var dn in decorShown)
        {
            bool sel = decorCursorActive && selectedDecor == dn;
            string display = $"[{TypeTag(dn.Type)}] {dn.Display}";
            if (HoverButton(display, sel ? accentButtonStyle : itemButtonStyle))
            {
                selectedDecor = dn;
                decorCursorActive = true;
                entityCursorActive = false; selectedEntity = null;
                spawnCursorActive = false; selectedSpawnItem = null;
                mapEditActive = false; rectFillMode = false; rectFillHasAnchor = false; eraserMode = false;
                FluidFillTool.CancelSilent();
            }
        }
        GUILayout.EndScrollView();
    }

    private static string TypeTag(string t) => t == "item" ? "物品" : "装饰";

    private static string GetBlockDisplay(int id)
    {
        foreach (var b in allBlocks)
            if (b.Id == id) return Translations.BlockName(b.Name);
        return "?" + id;
    }

    // ==========================================================================
    //  放置模式主循环（插件 Update 每帧调用）
    //  PgDn 取消；按住右键拖动连续放置/擦除（移到新格子才放置，同格去重）
    // ==========================================================================
    public static void Update()
    {
        UndoManager.Tick();
        // World-liquid fill is its own cursor mode. It exists only on Spawn(1); choosing any other
        // placement mode cancels it so two cursor handlers can never consume the same click twice.
        if (FluidFillTool.Active && (activeTab != 1 || decorCursorActive || entityCursorActive || (spawnCursorActive && spawnTarget == TargetPicker.CursorTarget) || mapEditActive))
            FluidFillTool.CancelSilent();
        FluidFillTool.Tick();
        if (FluidFillTool.Active) return;

        // ---- 原版建筑实体放置模式（左键选中 / 右键放置 / PgDn 取消） ----
        if (entityCursorActive)
        {
            if (Input.GetKeyDown(KeyCode.PageDown))
            {
                entityCursorActive = false;
                selectedEntity = null;
                lastEntityGrid = new Vector2Int(int.MinValue, int.MinValue);
                ConsoleManager.SendFeedback("已退出建筑实体放置模式");
                return;
            }
            if (Input.GetMouseButton(1) && !IsMouseOverModWindow())
            {
                Vector2Int eg = CurrentMouseGrid();
                if (eg != lastEntityGrid && Time.time - lastEntityTime > 0.15f)
                {
                    lastEntityTime = Time.time;
                    lastEntityGrid = eg;
                    if (selectedEntity != null) BuildingEntityPlacement.PlaceAtCursor(selectedEntity);
                }
            }
            else
            {
                lastEntityGrid = new Vector2Int(int.MinValue, int.MinValue);
            }
            return;
        }

        // ---- 背景装饰放置模式（左键选中 / 右键放置或擦除 / PgDn 取消） ----
        if (decorCursorActive)
        {
            if (Input.GetKeyDown(KeyCode.PageDown))
            {
                decorCursorActive = false;
                decorEraser = false;
                selectedDecor = null;
                ConsoleManager.SendFeedback("已退出装饰放置模式");
                return;
            }
            if (Input.GetMouseButton(1) && Time.time - lastDecorTime > 0.15f)
            {
                lastDecorTime = Time.time;
                if (decorEraser)
                {
                    int n = DecorSpawner.EraseAtCursor();
                    if (n > 0) ConsoleManager.SendFeedback($"已擦除 {n} 个装饰");
                }
                else if (selectedDecor != null)
                {
                    DecorSpawner.SpawnAtCursor(selectedDecor);
                }
            }
            return;
        }

        // ---- Spawn 光标放置模式（左键选中 / 右键放置 / PgDn 取消） ----
        if (spawnCursorActive && spawnTarget == TargetPicker.CursorTarget)
        {
            if (Input.GetKeyDown(KeyCode.PageDown))
            {
                spawnCursorActive = false;
                selectedSpawnItem = null;
                ConsoleManager.SendFeedback("已退出光标放置模式");
                return;
            }
            if (Input.GetMouseButton(1) && Time.time - lastSpawnTime > 0.15f)   // 按住拖动，节流
            {
                lastSpawnTime = Time.time;
                int c = ParseInt(spawnCount, 1);
                float p = ParseFloat(spawnParam, 1f);
                ConsoleManager.SpawnItemAt(selectedSpawnItem, SpawnTool.GetMouseWorldPos(), c, p);
            }
            return;
        }

        // ---- 地图编辑放置模式 ----
        if (!mapEditActive && !entityCursorActive) return;

        if (Input.GetKeyDown(KeyCode.PageDown))
        {
            mapEditActive = false;
            eraserMode = false;
            rectFillMode = false;
            rectFillHasAnchor = false;
            selectedBlock = -1;
            ConsoleManager.SendFeedback("已退出放置模式");
            return;
        }

        // ---- 矩形填充（魔法棒）：左键选两个对角，立即批量填充 ---
        if (rectFillMode)
        {
            if (Input.GetMouseButtonDown(1))
            {
                rectFillHasAnchor = false;
                ConsoleManager.SendFeedback("已取消当前矩形，仍在矩形填充模式");
                return;
            }
            if (Input.GetMouseButtonDown(0) && !IsMouseOverModWindow())
            {
                var world = WorldGeneration.world;
                if (world == null) return;
                Vector2Int grid = CurrentMouseGrid();
                if (grid.x < 0 || grid.y < 0 || grid.x >= world.width || grid.y >= world.height)
                {
                    ConsoleManager.SendFeedback("矩形填充：鼠标不在地图内");
                    return;
                }
                if (!rectFillHasAnchor)
                {
                    rectFillAnchor = grid;
                    rectFillHasAnchor = true;
                    ConsoleManager.SendFeedback($"矩形填充：第一角 ({grid.x},{grid.y}) 已选 — 左键再点对角；右键取消");
                    return;
                }
                if (selectedBlock < 0)
                {
                    ConsoleManager.SendFeedback("矩形填充：请先在下方方块列表选一个方块");
                    return;
                }
                MapEditor.FillRect((ushort)selectedBlock, rectFillAnchor.x, rectFillAnchor.y, grid.x, grid.y, quiet: false);
                rectFillHasAnchor = false;
                return;
            }
            return;   // 填充模式不进入普通右键刷子
        }

        if (Input.GetMouseButton(1) && !IsMouseOverModWindow())   // 按住右键（含拖动）；点在面板上时不要误放
        {
            int brush = ParseInt(brushSize, 1);
            Vector2Int grid = CurrentMouseGrid();
            if (grid != lastPlacedGrid)   // 移到新格子才放置（画线平滑 + 防同格重复）
            {
                lastPlacedGrid = grid;
                if (eraserMode)
                    MapEditor.EraseAtCursor(brush, quiet: true);
                else if (selectedBlock >= 0)
                    MapEditor.PlaceBlockAtCursor((ushort)selectedBlock, brush, quiet: true);
            }
        }
        else
        {
            lastPlacedGrid = new Vector2Int(int.MinValue, int.MinValue);   // 松开右键，重置去重标记
        }
    }

    private static Vector2Int CurrentMouseGrid()
    {
        var world = WorldGeneration.world;
        if (world == null) return new Vector2Int(int.MinValue, int.MinValue);
        return world.WorldToBlockPos(SpawnTool.GetMouseWorldPos());
    }

    // 世界格描边预览（纯本地，不改世界）
    // 普通放置：青色；橡皮擦：红色；矩形填充：金色，第一角另画橙色框。
    public static void DrawWorldPreview()
    {
        if (!mapEditActive) return;
        if (windowVisible && IsMouseOverModWindow()) return;
        var world = WorldGeneration.world;
        var cam = Camera.main;
        if (world == null || cam == null) return;
        Vector2Int grid = CurrentMouseGrid();
        if (grid.x < 0 || grid.y < 0 || grid.x >= world.width || grid.y >= world.height) return;

        int worldW = (int)world.width, worldH = (int)world.height;
        int x0, y0, x1, y1;
        Color border;
        bool fill = rectFillMode;
        bool anchoredFill = fill && rectFillHasAnchor;
        string caption = null;

        if (entityCursorActive)
        {
            x0 = x1 = grid.x; y0 = y1 = grid.y;
            border = new Color(1f, 0.35f, 0.95f, 1f);   // 亮品红：区别于刷子青色 / 橡皮擦红色 / 魔法棒金色
            caption = selectedEntity == null
                ? "建筑实体：请先选中"
                : $"原版实体 [{selectedEntity.Category}] {selectedEntity.Display} ({selectedEntity.Prefab}) · 右键放置 / PgDn 取消";
        }
        else if (fill)
        {
            if (rectFillHasAnchor)
            {
                x0 = Mathf.Clamp(Mathf.Min(rectFillAnchor.x, grid.x), 0, worldW - 1);
                x1 = Mathf.Clamp(Mathf.Max(rectFillAnchor.x, grid.x), 0, worldW - 1);
                y0 = Mathf.Clamp(Mathf.Min(rectFillAnchor.y, grid.y), 0, worldH - 1);
                y1 = Mathf.Clamp(Mathf.Max(rectFillAnchor.y, grid.y), 0, worldH - 1);
                int w = x1 - x0 + 1, h = y1 - y0 + 1;
                caption = $"矩形填充  {w}×{h} = {w * h} 格  ·  左键确认 / 右键取消  ·  {GetBlockDisplay(selectedBlock)}";
            }
            else
            {
                x0 = x1 = grid.x; y0 = y1 = grid.y;
                caption = "矩形填充：第一角  ·  左键选择  ·  " + GetBlockDisplay(selectedBlock);
            }
            border = new Color(1f, 0.82f, 0.16f, 1f);
        }
        else if (eraserMode)
        {
            int br = Mathf.Clamp(ParseInt(brushSize, 1), 1, 8);
            x0 = grid.x - br + 1; x1 = grid.x + br - 1;
            y0 = grid.y - br + 1; y1 = grid.y + br - 1;
            border = new Color(1f, 0.24f, 0.22f, 1f);
            caption = "橡皮擦：方块 / 原版建筑实体 / 散落物品（含容器内容） · 右键拖动 / PgDn 取消";
        }
        else
        {
            if (selectedBlock < 0) return;
            int br = Mathf.Clamp(ParseInt(brushSize, 1), 1, 8);
            x0 = grid.x - br + 1; x1 = grid.x + br - 1;
            y0 = grid.y - br + 1; y1 = grid.y + br - 1;
            border = new Color(0.18f, 0.96f, 0.88f, 1f);
        }

        Rect rect;
        if (!TryWorldRectOnGui(x0, y0, x1 + 1, y1 + 1, out rect)) return;
        if (!new Rect(-2f, -2f, Screen.width + 4f, Screen.height + 4f).Overlaps(rect)) return;

        Color old = GUI.color;
        if (anchoredFill)
        {
            GUI.color = new Color(border.r, border.g, border.b, 0.14f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }
        DrawGuiOutline(rect, border, fill || entityCursorActive ? 3f : 2f);
        GUI.color = old;

        if (fill && rectFillHasAnchor)
        {
            Rect anchorRect = rect;
            if (TryWorldRectOnGui(rectFillAnchor.x, rectFillAnchor.y, rectFillAnchor.x + 1, rectFillAnchor.y + 1, out anchorRect))
            {
                GUI.color = old;
                DrawGuiOutline(anchorRect, new Color(1f, 0.48f, 0.10f, 1f), 3f);
                GUI.color = old;
            }
            DrawPreviewCaption(anchorRect, caption);
        }
        else if (fill)
        {
            DrawPreviewCaption(rect, caption);
        }
        else if (entityCursorActive || eraserMode)
        {
            DrawPreviewCaption(rect, caption);
        }
    }

    private static void DrawGuiOutline(Rect r, Color color, float t)
    {
        GUI.color = color;
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), Texture2D.whiteTexture);
    }

    private static void DrawPreviewCaption(Rect rect, string caption)
    {
        if (string.IsNullOrEmpty(caption)) return;
        if (previewTextStyle == null) EnsureStyles();
        Vector2 sz = previewTextStyle.CalcSize(new GUIContent(caption));
        float lx = Mathf.Clamp(rect.x, 4f, Mathf.Max(4f, Screen.width - sz.x - 8f));
        float ly = rect.y - sz.y - 8f;
        if (ly < 4f) ly = rect.yMax + 8f;
        ly = Mathf.Clamp(ly, 4f, Mathf.Max(4f, Screen.height - sz.y - 4f));
        Rect box = new Rect(lx - 4f, ly - 1f, sz.x + 8f, sz.y + 2f);
        Color old = GUI.color;
        GUI.color = new Color(0.02f, 0.03f, 0.05f, 0.86f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.95f, 0.75f, 1f);
        GUI.Label(new Rect(lx, ly, sz.x, sz.y), caption, previewTextStyle);
        GUI.color = old;
    }

    private static bool TryWorldRectOnGui(int bx0, int by0, int bx1, int by1, out Rect rect)
    {
        rect = new Rect();
        var cam = Camera.main;
        if (cam == null) return false;
        Vector3 a = cam.WorldToScreenPoint(new Vector3(bx0 - 512f, by0 - 512f, 0f));
        Vector3 b = cam.WorldToScreenPoint(new Vector3(bx1 - 512f, by1 - 512f, 0f));
        if (a.z < 0f || b.z < 0f) return false;
        float l = Mathf.Min(a.x, b.x), rr = Mathf.Max(a.x, b.x);
        float bottom = Mathf.Min(a.y, b.y), top = Mathf.Max(a.y, b.y);
        if (rr <= l || top <= bottom) return false;
        rect = new Rect(l, Screen.height - top, rr - l, top - bottom);
        return true;
    }

    // ==========================================================================
    //  Tab4 战斗辅助
    // ==========================================================================
    private static void DrawTabCombat()
    {
        bool e = CombatAssist.GetEnabled();
        e = GUILayout.Toggle(e, " 战斗辅助：按 R 给主手枪械拉栓", toggleStyle);
        CombatAssist.SetEnabled(e);
        GUILayout.Space(6);

        bool ia = InfiniteAmmo.GetEnabled();
        ia = GUILayout.Toggle(ia, " 无限子弹", toggleStyle);
        InfiniteAmmo.SetEnabled(ia);
        if (ia)
        {
            bool ch = InfiniteAmmo.GetChamber();
            ch = GUILayout.Toggle(ch, " 连枪膛一起补（霰弹枪第二发）", toggleStyle);
            InfiniteAmmo.SetChamber(ch);
        }
        GUILayout.Space(6);

        // ---- 玩家操作（拉取/昏迷/治疗） ----
        GUILayout.Label("玩家操作:", labelStyle);
        DrawTargetPicker(ref playerOpsTarget, allowCursor: false);
        GUILayout.BeginHorizontal();
        if (HoverButton("一键拉取玩家", accentButtonStyle))
            PlayerOps.PullToLocal(playerOpsTarget);
        if (HoverButton("一键昏迷", buttonStyle))
            PlayerOps.Knockout(playerOpsTarget);
        if (HoverButton("一键治疗", buttonStyle))
            PlayerOps.Heal(playerOpsTarget);
        GUILayout.EndHorizontal();
        GUILayout.Space(6);

        GUILayout.Label("说明: 启用后，游戏内按 R 键即可给主手枪械拉栓（替代拖拽鼠标拉栓）", smallLabelStyle);
        GUILayout.Space(8);
        if (HoverButton("一键清除掉落物", buttonStyle))
            ConsoleManager.SendFeedback($"已清除 {ConsoleManager.ClearDrops()} 个掉落物");
    }

    private static string playerOpsTarget = TargetPicker.AllTarget;

    // ==========================================================================
    //  Tab5 自定义状态（Moodle）
    // ==========================================================================
    private static string moodleTarget = TargetPicker.AllTarget;
    private static Vector2 moodleScrollPos;

    private static void DrawTabMoodles()
    {
        bool me = CustomMoodles.GetEnabled();
        me = GUILayout.Toggle(me, " 自定义状态模块（启用/关闭）", toggleStyle);
        CustomMoodles.SetEnabled(me);

        GUILayout.Space(2);
        DrawTargetPicker(ref moodleTarget, allowCursor: false);

        var moods = CustomMoodles.GetMoodles();
        GUILayout.Label($"状态列表（{moods.Count} 个，配置在 plugins/CU_ServerPilot/moodles.json）:", labelStyle);
        moodleScrollPos = GUILayout.BeginScrollView(moodleScrollPos, GUILayout.Height(200));
        foreach (var m in moods)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"[{m.title}]", labelStyle, GUILayout.Width(120));
            GUILayout.Label(m.desc, smallLabelStyle);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (HoverButton("应用给目标", buttonStyle))
                CustomMoodles.ApplyToTarget(moodleTarget, m);
            if (m.applyOnJoin)
                GUILayout.Label("(进服自动)", smallLabelStyle);
            GUILayout.EndHorizontal();
            GUILayout.Space(2);
        }
        GUILayout.EndScrollView();

        if (HoverButton("应用全部状态给目标", accentButtonStyle))
            CustomMoodles.ApplyAllToTarget(moodleTarget);
        if (HoverButton("列出全部可选图标", buttonStyle))
            CustomMoodles.ListIcons();
        GUILayout.Label("提示: 状态图标/文本在 moodles.json 中自定义，支持多个状态、指定玩家、进服自动；「列出图标」可查看可用的内图标 key", smallLabelStyle);
    }

    // ==========================================================================
    //  Tab6 存档（保存/加载/导出/导入）
    // ==========================================================================
    private static string saveName = "map1";
    private static string[] saveList = Array.Empty<string>();
    private static Vector2 saveScrollPos;

    private static void DrawTabSave()
    {
        GUILayout.Label("存档名:", labelStyle);
        saveName = GUILayout.TextField(saveName, 24);

        GUILayout.BeginHorizontal();
        if (HoverButton("保存地图", accentButtonStyle)) MapSave.SaveMap(saveName);
        if (HoverButton("加载地图", accentButtonStyle)) MapSave.LoadMap(saveName);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (HoverButton("导出存档", buttonStyle)) MapSave.ExportMap(saveName);
        if (HoverButton("导入存档", buttonStyle)) MapSave.ImportMap(saveName);
        GUILayout.EndHorizontal();

        GUILayout.Label($"存档目录: {MapSave.SaveFolder}", smallLabelStyle);
        GUILayout.Label($"导出目录: {MapSave.ExportFolder}", smallLabelStyle);

        GUILayout.Space(6);
        GUILayout.Label("已有存档（点击=填入名称）:", labelStyle);
        saveList = MapSave.ListSaves();
        saveScrollPos = GUILayout.BeginScrollView(saveScrollPos, GUILayout.Height(190));
        foreach (var s in saveList)
        {
            if (HoverButton(s, itemButtonStyle))
                saveName = s;
        }
        if (saveList.Length == 0)
            GUILayout.Label("（暂无存档）", smallLabelStyle);
        GUILayout.EndScrollView();
    }

    // ==========================================================================
    //  Tab7 随机地图（CU_RandomRooms，Host 端）
    // ==========================================================================
    private static string rrSeedInput = "";
    private static bool rrSeedInitialized;

    private static void DrawTabRandomRooms()
    {
        var rr = CU_RandomRooms.RandomRoomsPlugin.Instance;
        if (rr == null)
        {
            GUILayout.Label("随机地图组件尚未加载。", labelStyle);
            return;
        }

        GUILayout.Label("随机房间竞技场 · Host 端", accentLabelStyle);
        GUILayout.Label("地图在 Tutorial 世界生成完成后替换；原版 Together 客户端不用装这个 MOD。", smallLabelStyle);

        bool enabled = GUILayout.Toggle(rr.Enabled, " 启用随机地图（仅房主）", toggleStyle);
        if (enabled != rr.Enabled) rr.Enabled = enabled;
        bool tutorialOnly = GUILayout.Toggle(rr.OnlyTutorialWorld, " 只在 Tutorial 世界生成（钢板背景）", toggleStyle);
        if (tutorialOnly != rr.OnlyTutorialWorld) rr.OnlyTutorialWorld = tutorialOnly;
        bool teams = GUILayout.Toggle(rr.AutoAssignTeams, " 自动分队并传送到红/蓝出生房", toggleStyle);
        if (teams != rr.AutoAssignTeams) rr.AutoAssignTeams = teams;

        GUILayout.Space(8);
        GUILayout.Label("固定种子（0 = 每局随机）", labelStyle);
        if (!rrSeedInitialized)
        {
            rrSeedInput = rr.FixedSeed.ToString();
            rrSeedInitialized = true;
        }
        GUILayout.BeginHorizontal();
        rrSeedInput = GUILayout.TextField(rrSeedInput, 12, GUILayout.Width(140));
        if (HoverButton("应用种子", buttonStyle))
        {
            int parsed;
            if (int.TryParse(rrSeedInput, out parsed) && parsed >= 0) rr.FixedSeed = parsed;
        }
        if (HoverButton("恢复随机", buttonStyle))
        {
            rr.FixedSeed = 0;
            rrSeedInput = "0";
        }
        GUILayout.EndHorizontal();
        GUILayout.Label("当前：" + (rr.FixedSeed > 0 ? "seed=" + rr.FixedSeed : "每局随机") + " ｜ " + rr.Status, smallLabelStyle);

        GUILayout.Space(8);
        GUILayout.Label("测试流程（在游戏主菜单操作）：", labelStyle);
        GUILayout.Label("F10 建 TEST 房 → 等待 Host 启动 → F9 请求 Tutorial 并生成地图。", smallLabelStyle);
        if (HoverButton("① 启动 TEST 房（随机密码）", accentButtonStyle)) rr.StartTestHost();
        if (HoverButton("② 请求 Tutorial 并生成地图", accentButtonStyle)) rr.RequestTutorialArena();
        if (HoverButton("一键：启动 TEST 房并生成地图", accentButtonStyle)) rr.BeginTestArenaSequence();
        GUILayout.Label("种子、房间数、队伍和 TEST 密码都写到 BepInEx/LogOutput.log（搜 [RR]）。", smallLabelStyle);
        GUILayout.Label("F5 开关面板 · 客户端不需要本插件 · 房主端才有生成逻辑", smallLabelStyle);
    }

    // ==========================================================================
    //  Tab8 建筑地图（给理鱼手工做房间内饰的空房设计画布）
    // ==========================================================================
    private static void DrawTabBuildingMap()
    {
        var rr = CU_RandomRooms.RandomRoomsPlugin.Instance;
        if (rr == null) { GUILayout.Label("RandomRooms 组件尚未加载。", labelStyle); return; }
        GUILayout.Label("建筑地图 · 房间设计画布（Host 端）", accentLabelStyle);
        GUILayout.Label("19 间 = 2 出生点 + 1 观战区 + 6 小(4旧 + 小·宽 + 小·高) + 6 中(4旧 + 中·宽 + 中·高) + 4 大。已取消特大房；房间排成三排、同排地板对齐。", smallLabelStyle);
        GUILayout.Label("整图存档：building_map_blank.json；房间清单：building_map_manifest.json。", smallLabelStyle);
        GUILayout.Label("★ 独立房间存档：CU_ServerPilot/room_blueprints/<房间名>.json。每次生成建筑地图会自动套回；普通随机图也从这里按同档随机取模板。点下面每间的「保存此房」就会写入/更新该文件，不必保存整张地图。", smallLabelStyle);
        GUILayout.Space(4);
        if (HoverButton("生成建筑地图（必要时自动开 TEST 房）", accentButtonStyle)) rr.BeginBuildingMapSequence();
        if (HoverButton("已有 Host：只请求建筑地图", buttonStyle)) rr.RequestBuildingMap();
        GUILayout.Label("当前：" + rr.Status, smallLabelStyle);
        GUILayout.Space(4);
        var p = rr.CurrentPlan;
        if (p == null || !rr.BuildingMapActive) { GUILayout.Label("当前不是建筑地图。先点上面的「生成建筑地图」；只有建筑地图里才能逐间保存。", smallLabelStyle); return; }
        if (HoverButton("保存全部 19 间（含空的）", accentButtonStyle)) rr.SaveAllRoomBlueprints();
        GUILayout.Space(4);
        GUILayout.Label("出生点 / 观战区", labelStyle);
        for (int i = 0; i < p.Rooms.Count; i++)
        {
            var rm = p.Rooms[i];
            if (i >= 3) break;
            string cn = rm.Name == "BlueSpawn" ? "蓝队出生点" : (rm.Name == "RedSpawn" ? "红队出生点" : "观战区");
            GUILayout.BeginHorizontal();
            GUILayout.Label(cn + "  [" + rm.Name + "]", labelStyle, GUILayout.Width(220));
            if (HoverButton("传送", buttonStyle, GUILayout.Width(55))) rr.TeleportToRoom(rm.Id);
            if (HoverButton("保存此房", buttonStyle, GUILayout.Width(90))) rr.SaveRoomBlueprint(rm.Name);
            GUILayout.EndHorizontal();
        }
        for (int grp = 0; grp < 3; grp++)
        {
            string title = grp == 0 ? "小房 6 间（4旧 + 小·宽 + 小·高，可连管道）" : (grp == 1 ? "中房 6 间（4旧 + 中·宽 + 中·高）" : "大房 4 间");
            GUILayout.Label(title, labelStyle);
            for (int i = 3; i < p.Rooms.Count; i++)
            {
                var rm = p.Rooms[i];
                bool mine = grp == 0 ? (rm.Tier == "Small" || rm.Tier == "SmallWide" || rm.Tier == "SmallTall")
                           : (grp == 1 ? (rm.Tier == "Normal" || rm.Tier == "NormalWide" || rm.Tier == "NormalTall") : (rm.Tier == "Large" || rm.Tier == "XL"));
                if (!mine) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label(rm.Name + " · " + CU_RandomRooms.BuildingMapGenerator.SizeLabel(rm.Tier) + "  " + rm.Width + "×" + rm.Height, labelStyle, GUILayout.Width(220));
                if (HoverButton("传送", buttonStyle, GUILayout.Width(55))) rr.TeleportToRoom(rm.Id);
                if (HoverButton("保存此房", buttonStyle, GUILayout.Width(90))) rr.SaveRoomBlueprint(rm.Name);
                GUILayout.EndHorizontal();
            }
        }
        GUILayout.Space(4);
        GUILayout.Label("已保存过 S1/S2/S3/S4/M1/M2 等旧布局房间的文件会按名字自动套回同尺寸槽位；新 S5/S6/M5/M6 尚未保存，显示为空房。", smallLabelStyle);
        GUILayout.Label("改完后请点「保存此房」。想重新载入所有已保存房间，可重新点「生成建筑地图」；会丢失没保存的修改。", smallLabelStyle);
    }

    // ==========================================================================
    //  工具
    // ==========================================================================
    // 中文/英文混合搜索：匹配翻译名 或 英文 ID
    private static List<string> Filter(List<string> list, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return list;
        string k = key.Trim().ToLowerInvariant();
        return list.Where(x =>
            x.Contains(k) ||
            Translations.ItemName(x).ToLowerInvariant().Contains(k)
        ).ToList();
    }

    private static int ParseInt(string s, int def) => int.TryParse(s, out int v) ? v : def;
    private static float ParseFloat(string s, float def) => float.TryParse(s, out float v) ? v : def;

    // ==========================================================================
    //  手动 hover 检测按钮 + 强制背景绘制：
    //  进游戏世界后 Unity 的 hover 状态机和按钮背景绘制可能失效，
    //  这里背景用 GUI.DrawTexture 强制画、文字用 GUI.Label、点击用无样式按钮，
    //  完全不依赖 GUI.Button 的内部绘制路径
    // ==========================================================================
    private static GUIStyle hoverStyle;
    private static GUIStyle btnLabelStyle;
    private static Texture2D hoverBgTex;

    private static bool HoverButton(string text, GUIStyle style, params GUILayoutOption[] options)
    {
        var content = new GUIContent(text);
        var rect = GUILayoutUtility.GetRect(content, style, options);
        bool hover = rect.Contains(Event.current.mousePosition);

        // 背景：hover 提亮，否则用按钮自身背景（选中=accent 蓝）
        Texture2D bg = hover ? hoverBgTex : style.normal.background;
        if (Event.current.type == EventType.Repaint && bg != null)
            GUI.DrawTexture(rect, bg, ScaleMode.StretchToFill);

        // 文字
        if (Event.current.type == EventType.Repaint)
            GUI.Label(rect, content, style == itemButtonStyle ? itemLabelStyle : btnLabelStyle);

        // 点击检测（透明按钮，只占位接收事件）
        return GUI.Button(rect, GUIContent.none, GUIStyle.none);
    }

    private static void EnsureStyles()
    {
        if (windowStyle != null) return;

        // 半透明黑纯色贴图（方形，无圆角无边框）
        winBgTex = MakeVerticalGradient(new Color(0.060f, 0.082f, 0.110f, 0.97f), new Color(0.020f, 0.027f, 0.038f, 0.97f));
        var winBg = winBgTex;
        var btnBg = MakeTex(0.085f, 0.125f, 0.17f, 0.96f);
        var btnHover = MakeTex(0.13f, 0.28f, 0.34f, 1f);
        var btnActive = MakeTex(0.045f, 0.085f, 0.115f, 1f);
        var itemBg = MakeTex(0.065f, 0.10f, 0.135f, 0.94f);
        var itemHover = MakeTex(0.12f, 0.25f, 0.30f, 1f);
        var accentBg = MakeTex(0.10f, 0.50f, 0.58f, 1f);
        var accentHover = MakeTex(0.16f, 0.66f, 0.73f, 1f);

        windowStyle = new GUIStyle();
        windowStyle.normal.background = winBg;
        windowStyle.normal.textColor = Color.white;
        windowStyle.fontSize = 15;
        windowStyle.border = new RectOffset(0, 0, 0, 0);
        windowStyle.padding = new RectOffset(8, 8, 6, 6);

        labelStyle = new GUIStyle();
        labelStyle.fontSize = 15;
        labelStyle.normal.textColor = Color.white;
        labelStyle.wordWrap = true;
        labelStyle.padding = new RectOffset(2, 2, 1, 1);

        smallLabelStyle = new GUIStyle(labelStyle);
        smallLabelStyle.fontSize = 13;
        smallLabelStyle.normal.textColor = new Color(0.75f, 0.80f, 0.87f);

        buttonStyle = MakeButton(btnBg, btnHover, btnActive);
        itemButtonStyle = MakeButton(itemBg, itemHover, btnActive);
        itemButtonStyle.alignment = TextAnchor.MiddleLeft;
        itemButtonStyle.fontSize = 13;

        accentButtonStyle = MakeButton(accentBg, accentHover, accentBg);

        toggleStyle = new GUIStyle(GUI.skin.toggle);
        toggleStyle.fontSize = 14;
        toggleStyle.normal.textColor = Color.white;
        toggleStyle.hover.textColor = Color.white;

        toolbarStyle = MakeButton(btnBg, btnHover, btnActive);
        toolbarStyle.fontSize = 14;
        toolbarStyle.alignment = TextAnchor.MiddleCenter;

        titleStyle = new GUIStyle(labelStyle);
        titleStyle.fontSize = 25;
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.wordWrap = false;
        titleStyle.normal.textColor = new Color(0.93f, 0.97f, 0.98f);

        accentLabelStyle = new GUIStyle(labelStyle);
        accentLabelStyle.normal.textColor = accent;
        accentLabelStyle.fontStyle = FontStyle.Bold;

        // 按钮文字样式（HoverButton 用）：居中
        btnLabelStyle = new GUIStyle(labelStyle);
        btnLabelStyle.fontSize = 14;
        btnLabelStyle.alignment = TextAnchor.MiddleCenter;

        accentButtonStyle.fontStyle = FontStyle.Bold;
        sectionStyle = new GUIStyle(labelStyle);
        sectionStyle.fontSize = 16;
        sectionStyle.fontStyle = FontStyle.Bold;
        sectionStyle.wordWrap = false;
        sectionStyle.normal.textColor = new Color(0.86f, 0.95f, 0.96f);
        captionStyle = new GUIStyle(labelStyle);
        captionStyle.fontSize = 12;
        captionStyle.wordWrap = false;
        captionStyle.normal.textColor = new Color(0.48f, 0.63f, 0.69f);
        itemLabelStyle = new GUIStyle(btnLabelStyle);
        itemLabelStyle.fontSize = 13;
        itemLabelStyle.alignment = TextAnchor.MiddleLeft;
        itemLabelStyle.normal.textColor = new Color(0.88f, 0.92f, 0.93f);
        badgeStyle = new GUIStyle(labelStyle);
        badgeStyle.fontSize = 12;
        badgeStyle.fontStyle = FontStyle.Bold;
        badgeStyle.alignment = TextAnchor.MiddleCenter;
        badgeStyle.wordWrap = false;
        badgeStyle.normal.background = MakeTex(0.055f, 0.31f, 0.37f, 1f);
        badgeStyle.normal.textColor = new Color(0.77f, 0.97f, 1f);
        badgeStyle.padding = new RectOffset(10, 10, 4, 4);
        accentBarTex = MakeTex(0.25f, 0.82f, 0.90f, 1f);
        dividerTex = MakeTex(0.14f, 0.22f, 0.27f, 0.9f);
        sectionBarStyle = new GUIStyle();
        sectionBarStyle.normal.background = accentBarTex;
        sectionBarStyle.margin = new RectOffset(0, 6, 0, 0);
        sectionBarStyle.padding = new RectOffset(0, 0, 0, 0);
        dividerStyle = new GUIStyle();
        dividerStyle.normal.background = dividerTex;
        dividerStyle.margin = new RectOffset(0, 0, 0, 0);
        dividerStyle.padding = new RectOffset(0, 0, 0, 0);

        previewTextStyle = new GUIStyle(labelStyle);
        previewTextStyle.fontSize = 15;
        previewTextStyle.fontStyle = FontStyle.Bold;
        previewTextStyle.wordWrap = false;
        previewTextStyle.normal.textColor = Color.white;
        previewTextStyle.padding = new RectOffset(0, 0, 0, 0);

        // hover 提亮背景（青蓝边框感）
        hoverBgTex = MakeTex(0.15f, 0.32f, 0.38f, 1f);
    }

    private static GUIStyle MakeButton(Texture2D bg, Texture2D hover, Texture2D active)
    {
        var s = new GUIStyle();
        s.normal.background = bg;
        s.normal.textColor = Color.white;
        s.hover.background = hover;
        s.hover.textColor = Color.white;
        s.active.background = active;
        s.active.textColor = Color.white;
        s.border = new RectOffset(0, 0, 0, 0);
        s.padding = new RectOffset(8, 8, 4, 4);
        s.margin = new RectOffset(2, 2, 2, 2);
        s.fontSize = 14;
        return s;
    }

    private static Texture2D MakeVerticalGradient(Color bottom, Color top)
    {
        var t = new Texture2D(1, 64);
        t.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 64; y++) t.SetPixel(0, y, Color.Lerp(bottom, top, y / 63f));
        t.Apply();
        return t;
    }

    private static Texture2D MakeTex(float r, float g, float b, float a)
    {
        var t = new Texture2D(1, 1);
        t.SetPixel(0, 0, new Color(r, g, b, a));
        t.Apply();
        return t;
    }
}
