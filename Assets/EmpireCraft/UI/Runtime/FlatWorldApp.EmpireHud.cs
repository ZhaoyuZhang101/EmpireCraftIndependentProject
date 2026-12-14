using System;
using System.Collections.Generic;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // EmpireCraft civilization HUD over the ORBIS flat-world app:
    //   - Clean 12px perimeter layout keeping the center viewport unobstructed;
    //   - 观察 mode combines layer categories with one-click map shortcuts;
    //   - 塑造 / 文明 / 营建 expose 1-click direct rail actions without secondary popups or dead buttons;
    //   - Contextual tile card (auto-hidden until a tile is selected) & bottom-center active-tool bar;
    //   - Every panel and ScrollWindow remains collapsible into a draggable pill and freely draggable.
    public sealed partial class FlatWorldApp
    {
        // The lacquer theme is the house style (docs/design/ui-style.md) and comes first; the
        // key changed with it so an older saved index does not pick another theme.
        // UiTheme3：加了核心像素主题并设为默认(用户 2026-12-10 "先把核心管理页的像素主题搬过来")，旧的选择重置一次
        const string HudThemePref = "EmpireCraft.UiTheme3";
        const int DefaultHudTheme = 4;
        const string HudFontPref = "EmpireCraft.UiFont";
        const string HudFontSizePref = "EmpireCraft.UiFontSize";
        const string HudGlobeLockPref = "EmpireCraft.GlobeSpinLock";
        static readonly string[] HudThemes = { "lacquer", "star", "atlas", "slate", "pixel" };
        static readonly string[] HudThemeNames = { "漆器朱", "星图青铜", "舆图羊皮", "石青白玉", "核心像素" };
        const int HudFeedRows = 5, HudCompactRows = 5;

        VisualElement hud, hudEra, hudModes, hudModesBody, hudViews, hudViewsBody, hudRail, hudRailList,
            hudPop, hudPopGrid, hudPopIcon, hudInfo, hudInfoButtons, hudBrush, hudBrushBody,
            hudTerrainBrushGroup, hudTerrainHeightGroup, hudActiveToolGroup, hudWindows, hudLegend, hudClock, hudInfoIcon,
            hudDemoReturnBtn, hudLegendResetBtn, hudInfoNationBtn, hudInfoRenameBtn, hudInfoRenameBox, hudInfoRenameResetBtn,
            hudTerrainBrushDoneBtn, hudBrushModeCycleBtn;
        TextField hudInfoRenameField;
        Label hudInfoRenameHint;
        int hudInfoRenameProvinceId;
        ScrollView hudInfoRows, hudFeedRows;
        Label hudDate, hudDateSub, hudRailTitle, hudPopTitle, hudPopNote, hudPopHint,
            hudInfoTitle, hudInfoNote, hudLegendTitle, hudLegendText, hudActiveToolName, hudActiveToolHint, hudBrushSculptHint;
        VisualElement hudPause, hudSpeed, hudExpand;
        readonly List<VisualElement> hudModeButtons = new List<VisualElement>(), hudRailButtons = new List<VisualElement>();
        readonly List<(VisualElement el, HudTool tool)> hudToolButtons = new List<(VisualElement, HudTool)>();
        readonly List<(VisualElement el, HudTool tool)> hudDirectRailTools = new List<(VisualElement, HudTool)>();
        readonly List<(VisualElement el, Func<bool> on)> hudViewButtons = new List<(VisualElement, Func<bool>)>();
        readonly List<(VisualElement el, int brush)> hudBrushChips = new List<(VisualElement, int)>();
        readonly List<(VisualElement el, FlatBrushMode mode)> hudBrushModeChips = new List<(VisualElement, FlatBrushMode)>();
        readonly List<(VisualElement row, Label key, Label val)> hudInfoPool = new List<(VisualElement, Label, Label)>();
        readonly List<(VisualElement row, Label key, Label val)> hudFeedPool = new List<(VisualElement, Label, Label)>();
        readonly List<(string when, string text)> hudFeed = new List<(string, string)>();
        readonly List<HudFloatingPanel> hudFloatingPanels = new List<HudFloatingPanel>();
        readonly Dictionary<string, HudFloatingPanel> hudPanelsById = new Dictionary<string, HudFloatingPanel>();
        readonly Dictionary<int, (string name, string hint)> hudToolPrompts = new Dictionary<int, (string, string)>();
        HudFloatingPanel hudEraPanel, hudModesPanel, hudViewsPanel, hudRailPanel, hudPopPanel,
            hudInfoPanel, hudLegendPanel, hudFeedPanel, hudBrushPanel, hudMinimapPanel;
        Label hudHeightLabel;
        Label hudRoadBrushTitle;
        const string ParchmentMapTitle = "羊皮纸地图";
        MapLayer layerBeforeParchment = MapLayer.Natural;
        List<HudMode> hudModeList;
        int hudMode, hudCategory = -1, hudTheme, hudFontSize = HudTypography.DefaultFontSize;
        string hudFontId = HudTypography.DefaultFontId;
        bool hudInfoExpanded, hudGlobeSpinLocked;
        string hudLastStatus, hudInfoSource;
        int hudInfoLastSelected = int.MinValue;
        IHudWindow hudWindow;
        float hudWindowAge;

        void InstallEmpireHud()
        {
            var sheet = Resources.Load<StyleSheet>("EmpireCraft/EmpireHudStyle");
            var tree = Resources.Load<VisualTreeAsset>("EmpireCraft/EmpireHud");
            if (!sheet || !tree) { Debug.LogWarning("EmpireCraft HUD assets missing; keeping the ORBIS sidebar."); return; }
            root.styleSheets.Add(sheet);
            // 核心像素主题(Tools/HudTheme/make_pixel_theme.py 生成)
            var pixelSheet = Resources.Load<StyleSheet>("EmpireCraft/EmpireHudPixelTheme");
            if (pixelSheet) root.styleSheets.Add(pixelSheet);
            hud = tree.Instantiate().Q("ecHud");
            var app = viewport.parent;
            app.Insert(app.IndexOf(viewport) + 1, hud);
            root.AddToClassList("ec-hud-on");
            hudTheme = Mathf.Clamp(PlayerPrefs.GetInt(HudThemePref, DefaultHudTheme), 0, HudThemes.Length - 1);
            hudFontId = HudTypography.FindOrDefault(PlayerPrefs.GetString(HudFontPref, HudTypography.DefaultFontId)).Id;
            hudFontSize = HudTypography.ClampSize(PlayerPrefs.GetInt(HudFontSizePref, HudTypography.DefaultFontSize));
            hudGlobeSpinLocked = PlayerPrefs.GetInt(HudGlobeLockPref, 0) != 0;
            ApplyHudTheme(hudTheme);
            ApplyHudFont(hudFontId, save: false);
            ApplyHudFontSize(hudFontSize, save: false);

            hudEra = hud.Q("ecEra");
            hudModes = hud.Q("ecModes"); hudModesBody = hud.Q("ecModesBody");
            hudViews = hud.Q("ecViews"); hudViewsBody = hud.Q("ecViewsBody");
            hudRail = hud.Q("ecRail"); hudRailList = hud.Q("ecRailList"); hudRailTitle = hud.Q<Label>("ecRailTitle");
            hudPop = hud.Q("ecPop"); hudPopGrid = hud.Q("ecPopGrid"); hudPopIcon = hud.Q("ecPopIcon");
            hudPopTitle = hud.Q<Label>("ecPopTitle"); hudPopNote = hud.Q<Label>("ecPopNote"); hudPopHint = hud.Q<Label>("ecPopHint");
            hudInfo = hud.Q("ecInfo"); hudInfoRows = hud.Q<ScrollView>("ecInfoRows"); hudInfoButtons = hud.Q("ecInfoButtons"); hudInfoIcon = hud.Q("ecInfoIcon");
            hudInfoTitle = hud.Q<Label>("ecInfoTitle"); hudInfoNote = hud.Q<Label>("ecInfoNote");
            hudFeedRows = hud.Q<ScrollView>("ecFeedRows");
            hudBrush = hud.Q("ecBrush"); hudBrushBody = hud.Q("ecBrushBody");
            hudWindows = hud.Q("ecWindows");
            hudLegend = hud.Q("ecLegend"); hudLegendTitle = hud.Q<Label>("ecLegendTitle"); hudLegendText = hud.Q<Label>("ecLegendText");
            hudDate = hud.Q<Label>("ecDate"); hudDateSub = hud.Q<Label>("ecDateSub"); hudClock = hud.Q("ecClock");

            Hud.SetIcon(hud.Q("ecFeedIcon"), "iconHistory");
            Hud.SetIcon(hudInfoIcon, "civ_surface");
            Hud.SetIcon(hud.Q("ecLegendIcon"), "nat_terrain");

            var eraText = hud.Q("ecEraText");
            if (eraText != null)
            {
                eraText.tooltip = "点击查看列国榜";
                eraText.AddManipulator(new Clickable(OpenHudNations));
            }

            hudPause = Hud.Button("ec-ib", null, "暂停", () => { paused = !paused; UpdateHUD(); TickEmpireHud(); });
            hudPause.tooltip = "暂停 / 继续 (Space)";
            hudSpeed = Hud.Button("ec-ib", null, "1×", () => { speed = speed == 1 ? 4 : speed == 4 ? 12 : speed == 12 ? 20 : 1; UpdateHUD(); TickEmpireHud(); });
            hudSpeed.tooltip = "左键加速切换，右键减速";
            hudSpeed.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 1) return;
                speed = speed == 20 ? 12 : speed == 12 ? 4 : speed == 4 ? 1 : 20;
                UpdateHUD(); TickEmpireHud();
                e.StopPropagation();
            });
            hudClock.Add(hudPause); hudClock.Add(hudSpeed);

            BuildHudViews();
            BuildHudInfoButtons();
            BuildHudBrush();
            InstallFloatingPanels();
            InitAW3MapOverlay();

            hudModeList = BuildHudModes();
            for (int i = 0; i < hudModeList.Count; i++)
            {
                int index = i;
                var b = Hud.Button("ec-mode", hudModeList[i].Icon, hudModeList[i].Name, () => SelectHudMode(index));
                hudModeButtons.Add(b); hudModesBody.Add(b);
            }
            InitMapViewBar();
            hudWindows.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == hudWindows && (hudWindow == null || !hudWindow.IsCollapsed)) CloseHudWindow();
            });
            viewport.RegisterCallback<PointerDownEvent>(OnHudViewportPointerDown, TrickleDown.TrickleDown);
            root.RegisterCallback<KeyDownEvent>(HudKeys, TrickleDown.TrickleDown);
            SelectHudMode(0);
            hud.schedule.Execute(TickEmpireHud).Every(250);
        }

        void OnHudViewportPointerDown(PointerDownEvent e)
        {
            if (minimap != null && minimap.Frame != null && minimap.Frame.Contains(e.target as VisualElement)) return;
            // Touching the map automatically closes any open layer popout so it never blocks sightlines.
            if (hudCategory >= 0) ShowHudCategory(-1);
            // Right-clicking on the map cancels any active god power or build/edit tool (except SeaRoute, which resets its origin).
            if (e.button == 1 && corePower != CorePower.None)
            {
                CancelActiveHudTool();
                e.StopPropagation();
                return;
            }
            if (e.button == 1 && toolField != null && toolField.index != 0 && toolField.value != SeaRouteToolName)
            {
                CancelActiveHudTool();
                e.StopImmediatePropagation();
            }
        }

        void CancelActiveHudTool()
        {
            if (corePower != CorePower.None)
            {
                ChooseCorePower(CorePower.None);
                SetStatus("已返回地图浏览模式。");
                UpdateHUD();
                TickEmpireHud();
                return;
            }
            if (toolField == null || toolField.index == 0) return;
            if (toolField.value == SeaRouteToolName) ResetSeaRoute();
            toolField.index = 0;
            navigation?.SetRoute(Array.Empty<int>());
            SetStatus("已返回地图浏览模式。");
            UpdateHUD();
            TickEmpireHud();
        }

        void ClearHudSelection()
        {
            CloseHudInfoProvinceRename();
            selected = -1;
            map?.Select(-1);
            if (toolField != null && toolField.index != 0) toolField.index = 0;
            UpdateHUD();
            TickEmpireHud();
        }

        void InstallFloatingPanels()
        {
            hudFloatingPanels.Clear();
            hudPanelsById.Clear();

            // Perimeter bars: surface drag + double-click reset + unified right-side collapse button.
            hudEraPanel = RegisterBarPanel("era", hudEra, hud.Q("ecEraGrip"), "nat_daynight", "纪年", rightAligned: false, bottomAligned: false);
            hudModesPanel = RegisterBarPanel("modes", hudModes, hud.Q("ecModesGrip"), "civ_observe", "模式", rightAligned: false, bottomAligned: false);
            hudViewsPanel = RegisterBarPanel("views", hudViews, hud.Q("ecViewsGrip"), "civ_globe", "视图", rightAligned: true, bottomAligned: false);
            hudBrushPanel = RegisterBarPanel("brush", hudBrush, hud.Q("ecBrushGrip"), "nat_level", "笔刷", rightAligned: false, bottomAligned: true);

            // Left action/category rail: compact title + right-side collapse button.
            var railHead = hud.Q("ecRailHead");
            railHead.tooltip = "按住拖动侧栏；双击复位";
            hudRailPanel = RegisterPanel(new HudFloatingPanel(
                "rail", hudRail, hud, railHead, "civ_observe", "侧栏",
                rightAligned: false, bottomAligned: false, dragOnPanelSurface: true));
            railHead.Add(hudRailPanel.CreateCollapseButton("折叠侧栏"));

            // Layer popout grid (used only in 观察 mode): header drag + collapse + close.
            var popHead = hud.Q("ecPopHead");
            popHead.tooltip = "按住拖动选单；双击复位";
            var popActions = hud.Q("ecPopActions");
            hudPopPanel = RegisterPanel(new HudFloatingPanel(
                "pop", hudPop, hud, popHead, "nat_terrain", "图层",
                rightAligned: false, bottomAligned: false, dragOnPanelSurface: false));
            popActions.Add(hudPopPanel.CreateCollapseButton("折叠图层选单"));
            popActions.Add(Hud.MiniButton("×", "关闭选单 (Esc)", () => ShowHudCategory(-1)));
            hudPopPanel.SetLogicalVisible(false);

            // Contextual tile info card: hidden until a tile is selected; header has collapse + 1-click close.
            var infoHead = hud.Q("ecInfoHead");
            infoHead.tooltip = "按住拖动地块卡；双击复位";
            var infoActions = hud.Q("ecInfoActions");
            hudInfoPanel = RegisterPanel(new HudFloatingPanel(
                "info", hudInfo, hud, infoHead, "civ_surface", "地块",
                rightAligned: true, bottomAligned: false, dragOnPanelSurface: false));
            infoActions.Add(hudInfoPanel.CreateCollapseButton("折叠地块信息"));
            infoActions.Add(Hud.MiniButton("×", "取消选中并收起 (Esc)", ClearHudSelection));
            hudInfoPanel.SetLogicalVisible(false);

            // Map legend card: includes 1-click reset to Natural terrain + collapse button.
            var legendHead = hud.Q("ecLegendHead");
            legendHead.tooltip = "按住拖动图例；双击复位";
            var legendActions = hud.Q("ecLegendActions");
            hudLegendPanel = RegisterPanel(new HudFloatingPanel(
                "legend", hudLegend, hud, legendHead, "nat_terrain", "图例",
                rightAligned: false, bottomAligned: true, dragOnPanelSurface: true));
            hudLegendResetBtn = Hud.MiniButton("自然", "一键切回自然地表", () => { ChooseLayer(MapLayer.Natural); TickEmpireHud(); });
            legendActions.Add(hudLegendResetBtn);
            legendActions.Add(hudLegendPanel.CreateCollapseButton("折叠图例"));

            // Compact bottom-left chronicle feed.
            var feed = hud.Q("ecFeed");
            var feedHead = hud.Q("ecFeedHead");
            feedHead.tooltip = "按住拖动天下大事；双击复位";
            var feedActions = hud.Q("ecFeedActions");
            hudFeedPanel = RegisterPanel(new HudFloatingPanel(
                "feed", feed, hud, feedHead, "iconHistory", "天下大事",
                rightAligned: false, bottomAligned: true, dragOnPanelSurface: true));
            feedActions.Add(hudFeedPanel.CreateCollapseButton("折叠天下大事"));

            // Minimap inside viewport: compact draggable/collapsible header strip.
            if (minimap != null && minimap.Frame != null)
            {
                var miniFrame = minimap.Frame;
                var miniHead = new VisualElement { name = "ecMinimapHead", tooltip = "按住拖动小地图；双击复位" };
                miniHead.AddToClassList("ec-mini-hd");
                // The camera lives with the minimap: three views of one world, then two camera aids.
                var cameraViews = new VisualElement { name = "ecCameraViews" };
                cameraViews.AddToClassList("ec-camera-views");
                AddCameraView(cameraViews, "星球", Home, () => navigation && navigation.IsGlobe || navigation && navigation.IsTransitioning, "三维星球 (Home)");
                AddCameraView(cameraViews, "展开", ToggleAtlas, () => navigation && navigation.IsAtlas, "展开的全球地图，再点一次回到之前的视图 (M)");
                AddCameraView(cameraViews, "地表", Focus, () => navigation && navigation.IsFlat && !navigation.IsAtlas, "进入局部地表细看 (F)");
                miniHead.Add(cameraViews);
                var miniActions = new VisualElement();
                miniActions.AddToClassList("ec-ch-actions");
                miniHead.Add(miniActions);
                var lockView = Hud.MiniButton("锁定", "锁定星球视角：不再随自转转动，固定在当前地区 (L)", ToggleHudGlobeSpinLock, "ec-camera-aid");
                hudViewButtons.Add((lockView, () => hudGlobeSpinLocked));
                miniActions.Add(lockView);
                miniActions.Add(Hud.MiniButton("城镇", "在地表定位一座城镇，继续滚轮放大查看居民", OpenTownDemo, "ec-camera-aid"));
                miniFrame.Insert(0, miniHead);

                hudMinimapPanel = RegisterPanel(new HudFloatingPanel(
                    "minimap", miniFrame, viewport, miniHead, "civ_atlas", "小地图",
                    rightAligned: true, bottomAligned: true, dragOnPanelSurface: false,
                    onCollapsedChanged: collapsed => minimap?.SetCollapsed(collapsed)));
                miniActions.Add(hudMinimapPanel.CreateCollapseButton("折叠小地图"));
                minimap.SetCollapsed(hudMinimapPanel.IsCollapsed);
                hudMinimapPanel.SetLogicalVisible(World != null);
            }

            hudWindows.BringToFront();
        }

        HudFloatingPanel RegisterBarPanel(string id, VisualElement panel, VisualElement endHost, string icon, string title, bool rightAligned, bool bottomAligned)
        {
            panel.tooltip = "按住空白处拖动「" + title + "」；双击复位";
            var ctrl = RegisterPanel(new HudFloatingPanel(
                id, panel, hud, panel, icon, title,
                rightAligned: rightAligned, bottomAligned: bottomAligned, dragOnPanelSurface: true));
            endHost?.Add(ctrl.CreateCollapseButton("折叠「" + title + "」"));
            return ctrl;
        }

        HudFloatingPanel RegisterPanel(HudFloatingPanel panel)
        {
            hudFloatingPanels.Add(panel);
            hudPanelsById[panel.Id] = panel;
            return panel;
        }

        void SetAllHudPanelsCollapsed(bool collapsed, bool save = true)
        {
            foreach (var p in hudFloatingPanels) p.SetCollapsed(collapsed, save);
            hudWindow?.SetCollapsed(collapsed);
        }

        void ResetHudLayout(bool save = true)
        {
            foreach (var p in hudFloatingPanels) p.ResetLayout(save);
            hudWindow?.Floating?.ResetLayout(save: false);
            hudWindows?.BringToFront();
        }

        void ApplyHudTheme(int theme)
        {
            hudTheme = theme;
            for (int i = 0; i < HudThemes.Length; i++) root.EnableInClassList("theme-" + HudThemes[i], i == theme);
            ApplyHudFont(hudFontId, save: false);
            PlayerPrefs.SetInt(HudThemePref, theme);
        }

        void ApplyHudFont(string fontId, bool save = true)
        {
            var opt = HudTypography.FindOrDefault(fontId);
            hudFontId = opt.Id;
            var def = HudTypography.ResolveDefinition(opt.Id, font);
            root.style.unityFontDefinition = def.font != null || def.fontAsset != null
                ? new StyleFontDefinition(def)
                : new StyleFontDefinition(StyleKeyword.Null);
            root.EnableInClassList("ec-font-pixel", opt.IsPixel);
            if (save) PlayerPrefs.SetString(HudFontPref, hudFontId);
        }

        void ApplyHudFontSize(int sizePx, bool save = true)
        {
            hudFontSize = HudTypography.ClampSize(sizePx);
            for (int s = HudTypography.MinFontSize; s <= HudTypography.MaxFontSize; s++)
                root.EnableInClassList("ec-fs-" + s, s == hudFontSize);
            if (save) PlayerPrefs.SetInt(HudFontSizePref, hudFontSize);
        }

        public void SetHudGlobeSpinLock(bool locked, bool save = true)
        {
            hudGlobeSpinLocked = locked;
            navigation?.SetGlobeSpinLocked(locked, CalendarDay);
            if (save) PlayerPrefs.SetInt(HudGlobeLockPref, locked ? 1 : 0);
            TickEmpireHud();
        }

        void ToggleHudGlobeSpinLock()
        {
            SetHudGlobeSpinLock(!hudGlobeSpinLocked);
            SetStatus(hudGlobeSpinLocked
                ? "已锁定星球视角：不再显示星球自转，镜头固定于当前所看地区（仍可自由拖动旋转，昼夜日照与云系照常流转）。"
                : "已解除星球视角锁定：恢复显示星球自转。");
        }

        void HudKeys(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Escape && (parchmentRenameProvinceId > 0 || hudInfoRenameProvinceId > 0))
            {
                CloseParchmentProvinceRename();
                CloseHudInfoProvinceRename();
                e.StopPropagation();
                return;
            }
            if (e.keyCode == KeyCode.Escape && EmpireRoadToolActive) { CancelActiveHudTool(); e.StopImmediatePropagation(); return; }
            if (e.keyCode == KeyCode.Escape && townDemo && townDemo.HasSelection) { townDemo.ClearSelection(); e.StopPropagation(); return; }
            if (e.keyCode != KeyCode.Escape) return;
            if (hudWindow != null && !hudWindow.IsCollapsed) CloseHudWindow();
            else if (corePower != CorePower.None) ChooseCorePower(CorePower.None);
            else if (hudCategory >= 0) ShowHudCategory(-1);
            else if (toolField.index != 0) CancelActiveHudTool();
            else if (selected >= 0) ClearHudSelection();
            else return;
            e.StopPropagation();
        }

        void EnsureFlatSurfaceForTool()
        {
            if (World == null || Busy || !navigation || screenshotMode) return;
            if (!navigation.IsFlat) Focus();
        }

        // ---------- catalog (zero dead placeholders; 1-click direct rails for 塑造/文明/营建) ----------
        HudTool HudLayer(string name, string icon, MapLayer layer)
        {
            return new HudTool
            {
                Name = name,
                Icon = icon,
                Hint = "切换为「" + name + "」图层。",
                Run = () => ChooseLayer(layer),
                IsOn = () => layerField.index == (int)layer
            };
        }

        HudTool HudEdit(string name, string icon, int tool, string hint, bool autoFocusSurface = true)
        {
            hudToolPrompts[tool] = (name, hint);
            return new HudTool
            {
                Name = name,
                Icon = icon,
                Hint = hint,
                ToolIndex = tool,
                Run = () =>
                {
                    bool enabling = toolField.index != tool;
                    toolField.index = enabling ? tool : 0;
                    if (enabling)
                    {
                        if (autoFocusSurface) EnsureFlatSurfaceForTool();
                        SetStatus(name + "：" + hint);
                    }
                    else
                    {
                        navigation?.SetRoute(Array.Empty<int>());
                        SetStatus("已返回地图浏览模式。");
                    }
                    TickEmpireHud();
                },
                IsOn = () => toolField.index == tool
            };
        }

        HudTool HudSculpt(string name, string icon, FlatBrushMode mode, string hint)
        {
            return new HudTool
            {
                Name = name,
                Icon = icon,
                Hint = hint,
                ToolIndex = 3,
                Run = () =>
                {
                    bool sameActive = toolField.index == 3 && activeBrushMode == mode;
                    if (sameActive)
                    {
                        toolField.index = 0;
                        SetStatus("已返回地图浏览模式。");
                    }
                    else
                    {
                        activeBrushMode = mode;
                        toolField.index = 3;
                        EnsureFlatSurfaceForTool();
                        SetStatus(name + "：" + hint);
                    }
                    editPickValid = false;
                    UpdateHUD();
                    TickEmpireHud();
                },
                IsOn = () => toolField.index == 3 && activeBrushMode == mode
            };
        }

        static HudTool HudAction(string name, string icon, Action run, string hint, bool stayOpen = false)
        {
            return new HudTool { Name = name, Icon = icon, Hint = hint, Run = run, StayOpen = stayOpen };
        }

        static HudTool HudWindow(string name, string icon, Action open, string hint)
        {
            return new HudTool { Name = name, Icon = icon, Hint = hint, Run = open, Opener = true };
        }

        static HudCategory HudCat(string name, string icon, string note, params HudTool[] tools)
        {
            var c = new HudCategory { Name = name, Icon = icon, Note = note };
            c.Tools.AddRange(tools);
            return c;
        }

        List<HudMode> BuildHudModes()
        {
            hudToolPrompts.Clear();

            // 观察: layer groups open a popout; standalone maps switch directly.
            var see = new HudMode { Name = "观察", Icon = "civ_observe", RailTitle = "图层", Legend = true, DirectRail = false };
            see.Categories.Add(HudCat("自然", "nat_terrain", "地貌与生态图层",
                HudLayer("自然地表", "nat_terrain", MapLayer.Natural), HudLayer("自然地理", "civ_atlas", MapLayer.NaturalGeography),
                HudLayer("20 档高度", "nat_relief", MapLayer.Height),
                HudLayer("地貌", "iconTileLoessPlateau", MapLayer.Landforms), HudLayer("地表材料", "iconTileSteppePlateau", MapLayer.Materials),
                HudLayer("生态植被", "nat_plants", MapLayer.Vegetation), HudLayer("土地肥力", "civ_farm", MapLayer.Fertility),
                HudLayer("生态群系", "nat_forest", MapLayer.GlebaBiomes), HudLayer("土壤", "deposit_clear", MapLayer.GlebaSoilFertility),
                HudLayer("基岩", "iconTileAlpinePlateau", MapLayer.GlebaBedrock), HudLayer("板块", "nat_quake", MapLayer.GlebaTectonics)));
            see.Categories.Add(HudCat("气候", "nat_climate", "大气与环流图层",
                HudLayer("柯本气候", "nat_climate", MapLayer.Climate), HudLayer("本月温度", "nat_coldwave", MapLayer.Temperature),
                HudLayer("本月降水", "nat_rainfall", MapLayer.Rain), HudLayer("土壤湿度", "nat_rain", MapLayer.Wetness),
                HudLayer("相对湿度", "nat_rain", MapLayer.RelativeHumidity), HudLayer("风带气压", "nat_cloud", MapLayer.SurfaceWinds),
                HudLayer("洋流海温", "nat_current", MapLayer.OceanCurrents), HudLayer("高空急流", "nat_daynight", MapLayer.RossbyJets),
                HudLayer("雨影", "nat_rainfall", MapLayer.RainShadow), HudLayer("风暴潜势", "nat_cyclone", MapLayer.ExoStormPotential),
                new HudTool
                {
                    Name = "同月对比", Icon = "nat_daynight", StayOpen = true,
                    Hint = "温度、降水图层在今年、明年、后年同月之间切换。",
                    Run = () => { climateYearField.index = (climateYearField.index + 1) % 3; SetStatus("同月对比：" + climateYearField.value + "。"); },
                    IsOn = () => climateYearField.index > 0
                },
                HudWindow("气候统计", "iconHistory", () => ShowClimateStatistics(), "打开气候统计图集。")));
            see.Categories.Add(HudCat("水文", "nat_river", "江河与含水层",
                HudLayer("海水与淡水", "nat_lake", MapLayer.Water), HudLayer("河网", "nat_river", MapLayer.Rivers),
                HudLayer("河口悬沙", "deposit_clear", MapLayer.Sediment), HudLayer("含水层", "nat_lake", MapLayer.GlebaHydroGeo),
                HudAction("寻汇流", "nat_strait", () => FocusRiver(true), "依次定位两条以上河道相汇之处。", stayOpen: true),
                HudAction("寻河口", "nat_find_mouth", () => FocusRiver(false), "依次定位河流入海之处。", stayOpen: true)));
            var humanLayers = HudCat("人文", "iconNationLayer", "政区、宗主附庸与农耕承载",
                new HudTool
                {
                    Name = "文明版图", Icon = "iconNationLayer",
                    Hint = "以各国颜色显示疆域，大字标出国名。再点一次返回先前图层。",
                    Run = () => ToggleAW3PoliticalMode(EmpireCraft.Core.AW3PoliticalMapMode.Standard),
                    IsOn = () => layerField.index == (int)MapLayer.Nations && aw3PoliticalMode == EmpireCraft.Core.AW3PoliticalMapMode.Standard
                },
                new HudTool
                {
                    Name = "宗主双层", Icon = "TabEmpire",
                    Hint = "AW3 双层附庸图：顶层合并宗主与附庸，选中宗主可下钻查看诸侯并高亮交战敌国。",
                    Run = () => ToggleAW3PoliticalMode(EmpireCraft.Core.AW3PoliticalMapMode.VassalHierarchical),
                    IsOn = () => layerField.index == (int)MapLayer.Nations && aw3PoliticalMode == EmpireCraft.Core.AW3PoliticalMapMode.VassalHierarchical
                },
                new HudTool
                {
                    Name = "城市辖区", Icon = "place_city",
                    Hint = "按城池辖区着色并绘制城界与北魏楷书城名。",
                    Run = () => ToggleAW3PoliticalMode(EmpireCraft.Core.AW3PoliticalMapMode.CityDistricts),
                    IsOn = () => layerField.index == (int)MapLayer.Nations && aw3PoliticalMode == EmpireCraft.Core.AW3PoliticalMapMode.CityDistricts
                },
                new HudTool
                {
                    Name = "国旗版图", Icon = "iconKingdom",
                    Hint = "各国领土涂本国国旗的底色，国旗纹样缩小摆在领土中间；帝国取中央国的旗。再点一次返回先前图层。",
                    Run = () => ToggleAW3PoliticalMode(EmpireCraft.Core.AW3PoliticalMapMode.Flags),
                    IsOn = () => layerField.index == (int)MapLayer.Nations && aw3PoliticalMode == EmpireCraft.Core.AW3PoliticalMapMode.Flags
                },
                new HudTool
                {
                    Name = "国名大字", Icon = "iconHistory", StayOpen = true,
                    Hint = "在版图上常驻国名与城名。关闭后可悬停查看国名，下次启动会沿用设置。",
                    Run = ToggleAW3MapLabels,
                    IsOn = () => aw3MapLabelsEnabled
                },
                new HudTool
                {
                    Name = "铭牌字体", Icon = "iconKingdom", StayOpen = true,
                    Hint = "地图国名用哪种书体：自动挑本机传统书体、游戏字体或指定一款；华夏国号可用篆书。",
                    Run = OpenTerritoryFonts,
                    IsOn = () => hudWindowKey == "fonts"
                },
                HudLayer("作物承载", "civ_farm", MapLayer.GlebaCrops));
            if (CoreEnabled) humanLayers.Tools.Insert(4, HudEmpireRoadMap());
            see.Categories.Add(humanLayers);
            see.RailShortcuts.Add(new HudTool
            {
                Name = ParchmentMapTitle, Icon = "civ_atlas",
                Hint = "查看纸图上的山川与疆域，再点一次返回之前的图层。",
                Run = () => ChooseLayer(layerField.index == (int)MapLayer.Ck3Atlas ? layerBeforeParchment : MapLayer.Ck3Atlas),
                IsOn = () => layerField.index == (int)MapLayer.Ck3Atlas
            });

            // 塑造: 1-click direct rail + bottom-center real-time terrain sculpting bar.
            var shape = new HudMode { Name = "塑造", Icon = "nat_raise", RailTitle = "地形", Brush = true, DirectRail = true };
            shape.Categories.Add(HudCat("地形", "nat_terrain", "局部实时地形塑造与重算",
                HudSculpt("定高笔刷", "nat_level", FlatBrushMode.SetHeight, "点击或按住左键连续涂抹目标高度，局部海岸、水深与群系即时刷新（Alt+拖拽平移，右键结束）"),
                HudSculpt("隆起造山", "nat_raise", FlatBrushMode.Raise, "按住左键连续涂抹抬升山脉与海岛，实时生成沟壑侵蚀与高山雪线（Alt+拖拽平移，右键结束）"),
                HudSculpt("下切开海", "nat_lake", FlatBrushMode.Lower, "按住左键连续开挖海峡、海湾或内陆湖盆，海水与岸线即时涌入更新（Alt+拖拽平移，右键结束）"),
                HudSculpt("平滑地貌", "nat_relief", FlatBrushMode.Smooth, "按住左键柔化陡崖与地形阶梯，平滑局部坡面（Alt+拖拽平移，右键结束）"),
                HudAction("重算", "nat_rebuild", RebuildFromHud, "可选手动重算全球大洋环流、长河汇水网络与十二月气候。")));

            hudToolPrompts[1] = ("建立文明", "点击无主可居住陆地建立新文明（右键或 Esc 结束）");

            // 文明: 1-click direct rail — exposes live EmpireCraft archive windows & god powers when Core is active,
            // or classic ORBIS nation tools when Core is disabled (zero dead placeholders).
            var civ = new HudMode { Name = "文明", Icon = "civ_mode", RailTitle = "列国", DirectRail = true };
            if (CoreEnabled)
            {
                civ.Categories.Add(HudCat("列国", "civ_nations", "列国、国务、战争、宗族与神权",
                    HudWindow("列国榜", "empire_list", OpenHudNations, "列国的民族、政体、城池与人口，各民族的时代与制度。"),
                    HudWindow("国务", "TabEmpire", OpenHudState, "选中之国的君主、国势、文明与城池。"),
                    HudWindow("战争", "TabWarfare", OpenHudWar, "列出正在进行的战争与天下战事。"),
                    HudWindow("宗族", "specificClanIcon", OpenHudClans, "各家门第与族人。"),
                    HudWindow("名人", "famous_talents", () => OpenHudClans(1), "按名望排列的人物。"),
                    HudWindow("史书", "iconHistory", OpenCoreAnnals, "天下大事与编年。"),
                    HudWindow("万国史馆", "EmperorQuest", () => OpenNationWiki(-1), "万国史馆：维基式各国全史、君主编年与历史疆域变化图。"),
                    HudCorePower("建立文明", "actor_create_kingdom", CorePower.Found, "点一块无主、能住人的地，按开局的规矩立一个新国。"),
                    HudCorePower("扩张", "wild_develop", CorePower.Expand, "先点本国一座城，再点它旁边的无主地。"),
                    HudCorePower("外交", "diplomacy", CorePower.Diplomacy, "先点本国，再点另一国：宣战、议和、停战、同盟与附庸。"),
                    HudCorePower("结盟", "plot_kingdom_start_join_taken_alliance", CorePower.Ally, "先点本国，再点对方：直接结盟。"),
                    HudCorePower("附庸", "force_vassal", CorePower.Vassal, "先点宗主，再点要立为附庸的国。"),
                    HudCorePower("停战", "plot_force_stop_war", CorePower.Truce, "先点交战的一方，再点它的敌国；同一国点两下，它所有的仗都停。"),
                    HudCorePower("称帝", "create_empire", CorePower.Empire, "点一国，它即称帝；已在别国帝国里的先脱离。"),
                    HudCorePower("立君", "ChineseCrown", CorePower.Crown, "点一国，在名单里挑人立为君主。")));
            }
            else
            {
                civ.Categories.Add(HudCat("列国", "civ_nations", "立国、扩张与总览",
                    HudEdit("建立文明", "actor_create_kingdom", 1, "点击无主可居住陆地建立新文明（右键或 Esc 结束）"),
                    HudEdit("扩张", "wild_develop", 2, "先选本国地块，再点相邻无主区域，耗粮 60（右键结束）"),
                    HudAction("播种文明", "population_add", SeedNationsFromHud, "立即在世界上随机新增 4 个文明。"),
                    HudEdit("路径", "road_connect", 7, "点击目标地块查看从当前国首都出发的陆路"),
                    HudWindow("列国榜", "empire_list", OpenHudNations, "查看全部文明疆域、人口与存粮排行。"),
                    HudWindow("国务", "TabEmpire", OpenHudState, "查看当前选中文明的国土与国事。")));
            }

            // 营建: 1-click direct rail for Age of Empires-style hunting & lumbering, farms, roads, bridges, and sea routes.
            var build = new HudMode { Name = "营建", Icon = "civ_build", RailTitle = "采集营建", DirectRail = true };
            build.Categories.Add(HudCat("建设", "civ_build", "渔猎采伐与水陆交通",
                HudEdit("狩猎", "famous_talents", HuntToolIndex, "点击野鹿、野兔、野禽或所在林草地块打猎收获肉食与兽皮（右键或 Esc 结束）"),
                HudEdit("伐木", "nat_forest", LumberToolIndex, "点击森林或疏林地块采伐木材，树木随储量减少实时稀疏（右键或 Esc 结束）"),
                HudEdit("农田", "civ_farm", 4, "点击本国可居住地块开垦农田，耗粮 15（右键结束）"),
                HudEdit("道路", "road_paint", 5, "点击本国地块修筑道路降低通行成本，耗粮 15"),
                HudEdit("桥梁", "civ_bridge", 6, "点击本国河流或浅湖（≤100m）架桥，耗粮 40"),
                HudEdit("海上航线", "ship_1", 8, "依次点击出发海面与目的海面测算航线；右键重选起点", autoFocusSurface: false)));
            if (CoreEnabled)
            {
                var tools = build.Categories[0].Tools;
                tools.Add(HudEdit(RoadPaintName, "road_paint", RoadPaintTool, "按住左键拖动铺路。无主地铺土路，城内按科技与风格定级。河湖需官道，山地与城墙无法铺设，养护费由所在国按年承担。", autoFocusSurface: false));
                tools.Add(HudEdit(RoadEraseName, "road_erase", RoadEraseTool, "按住左键拖动擦除绘制的道路，保留城际干道。", autoFocusSurface: false));
                tools.Add(HudEdit(RoadConnectName, "road_connect", RoadConnectTool, "在一分钟内依次点击两座城的领地修通干道，再点同一座城取消。", autoFocusSurface: false));
            }

            return new List<HudMode> { see, shape, civ, build };
        }

        void RebuildFromHud()
        {
            if (World == null || Busy) { SetStatus("世界数据正在生成或重建；请稍候。"); return; }
            solarClock.Flush(simulationStep);
            townDemo?.CaptureWork();
            var copy = CopyTerrainForRebuild();
            Queue(c => { FlatGenerator.Rebuild(copy, c); return copy; }, "重新计算排水、月均气候与生物群系…");
        }

        void SeedNationsFromHud()
        {
            if (World == null || Busy || Simulation == null) { SetStatus("世界就绪后可播种文明。"); return; }
            int n = Simulation.SeedNations(4);
            if (activeNation < 0 && World.Nations.Count > 0) activeNation = 0;
            map.Flush();
            UpdateHUD();
            TickEmpireHud();
            SetStatus("新增 " + n + " 个文明（当前共 " + World.Nations.Count + " 国）。");
        }

        // ---------- modes, direct rail & layer popout ----------
        void AddHudRailTool(HudTool tool)
        {
            var button = Hud.Button("ec-cat", tool.Icon, tool.Name, () => RunHudTool(tool));
            button.tooltip = string.IsNullOrEmpty(tool.Hint) ? tool.Name : tool.Name + "：" + tool.Hint;
            if (tool.Opener) button.AddToClassList("ec-opener");
            hudDirectRailTools.Add((button, tool));
            hudRailList.Add(button);
        }

        void SelectHudMode(int mode)
        {
            if (mode != hudMode && toolField.index != 0) toolField.index = 0;
            hudMode = mode;
            for (int i = 0; i < hudModeButtons.Count; i++) Hud.State(hudModeButtons[i], i == mode);

            var currentMode = hudModeList[mode];
            if (hudRailTitle != null) hudRailTitle.text = currentMode.RailTitle ?? currentMode.Name;

            hudRailList.Clear();
            hudRailButtons.Clear();
            hudDirectRailTools.Clear();

            if (currentMode.DirectRail)
            {
                foreach (var cat in currentMode.Categories)
                    foreach (var tool in cat.Tools) AddHudRailTool(tool);
            }
            else
            {
                var cats = currentMode.Categories;
                for (int i = 0; i < cats.Count; i++)
                {
                    int index = i;
                    var b = Hud.Button("ec-cat", cats[i].Icon, cats[i].Name, () => ShowHudCategory(hudCategory == index ? -1 : index));
                    b.tooltip = cats[i].Name + (string.IsNullOrEmpty(cats[i].Note) ? "" : " · " + cats[i].Note);
                    hudRailButtons.Add(b);
                    hudRailList.Add(b);
                }
            }

            foreach (var tool in currentMode.RailShortcuts) AddHudRailTool(tool);
            // Map views live in the switcher above the minimap; the rail only holds tools.
            hudRailPanel?.SetLogicalVisible(currentMode.DirectRail);
            hudRail.EnableInClassList("ec-rail-dense", currentMode.DirectRail && hudDirectRailTools.Count > 5);
            hudModesPanel?.SetPillContent(currentMode.Icon, currentMode.Name);
            hudRailPanel?.SetPillContent(currentMode.Icon, currentMode.Name + "栏");
            ShowHudCategory(-1);
            TickEmpireHud();
        }

        void ShowHudCategory(int category)
        {
            var currentMode = hudModeList[hudMode];
            if (currentMode.DirectRail) category = -1;

            hudCategory = category;
            var cats = currentMode.Categories;
            for (int i = 0; i < hudRailButtons.Count; i++) Hud.State(hudRailButtons[i], i == category, false, !cats[i].AnyPorted);
            hudToolButtons.Clear(); hudPopGrid.Clear();
            if (category < 0 || category >= cats.Count)
            {
                hudCategory = -1;
                hudPopPanel?.SetLogicalVisible(false);
                return;
            }
            var cat = cats[category];
            Hud.SetIcon(hudPopIcon, cat.Icon);
            hudPopTitle.text = cat.Name; hudPopNote.text = cat.Note ?? "";
            hudPopHint.text = "点击即生效；点地图空白处或按 Esc 自动收起。";
            foreach (var tool in cat.Tools)
            {
                var t = tool;
                var b = Hud.Button("ec-tool", t.Icon, t.Name, () => RunHudTool(t), "ec-x2");
                if (t.Opener) b.AddToClassList("ec-opener");
                b.RegisterCallback<PointerEnterEvent>(_ => hudPopHint.text = t.Name + "：" + (t.Hint ?? ""));
                hudToolButtons.Add((b, t)); hudPopGrid.Add(b);
            }
            hudPopPanel?.SetPillContent(cat.Icon, cat.Name);
            hudPopPanel?.SetLogicalVisible(true);
            if (hudPopPanel != null && hudPopPanel.IsCollapsed) hudPopPanel.SetCollapsed(false, save: false);
            hudPop.BringToFront();
            hudWindows?.BringToFront();
            RefreshHudToolStates();
        }

        void RunHudTool(HudTool tool)
        {
            if (tool.Run == null) return;
            try { tool.Run(); }
            catch (Exception e) { SetStatus(e.Message); Debug.LogException(e); }
            if (hudCategory >= 0 && !tool.StayOpen) ShowHudCategory(-1);
            RefreshHudToolStates();
            TickEmpireHud();
        }

        void RefreshHudToolStates()
        {
            foreach (var (el, tool) in hudToolButtons)
            {
                bool on = false;
                if (tool.IsOn != null) { try { on = tool.IsOn(); } catch { on = false; } }
                Hud.State(el, false, on, tool.Run == null);
            }
            foreach (var (el, tool) in hudDirectRailTools)
            {
                bool on = false;
                if (tool.IsOn != null) { try { on = tool.IsOn(); } catch { on = false; } }
                Hud.State(el, false, on, tool.Run == null);
            }
        }

        // ---------- top-right view navigation + settings ----------
        void BuildHudViews()
        {
            hudDemoReturnBtn = Hud.Button("ec-vbtn", "iconHistory", "返回原局", () => { try { ExitIsolatedDemoWorld(); } catch (Exception e) { SetStatus(e.Message); Debug.LogException(e); } });
            hudDemoReturnBtn.AddToClassList("ec-demo-return");
            hudDemoReturnBtn.AddToClassList("ec-on");
            hudDemoReturnBtn.AddToClassList("ec-hidden");
            hudViewsBody.Add(hudDemoReturnBtn);
            if (CoreEnabled) AddHudView("iconHistory", "存档", OpenCoreSaves, () => hudWindow != null && hudWindowKey == "saves", "保存或读取世界与列国存档");
            AddHudView("TabColor", "设置", () => OpenHudWorld(0), () => hudWindow != null && hudWindowKey == "world", "打开世界设置中心");
        }

        void AddCameraView(VisualElement host, string text, Action click, Func<bool> on, string tooltip)
        {
            var b = Hud.MiniButton(text, tooltip, () => { click(); TickEmpireHud(); }, "ec-camera-view");
            host.Add(b);
            hudViewButtons.Add((b, on));
        }

        void AddHudView(string icon, string text, Action click, Func<bool> on, string tooltip = null)
        {
            var b = Hud.Button("ec-vbtn", icon, text, click);
            if (!string.IsNullOrEmpty(tooltip)) b.tooltip = tooltip;
            hudViewsBody.Add(b);
            if (on != null) hudViewButtons.Add((b, on));
        }

        // ---------- contextual tile card ----------
        void BuildHudInfoButtons()
        {
            var focusBtn = Hud.Button("ec-btn", null, "聚焦", Focus);
            focusBtn.tooltip = "将镜头对准此地块 (F)";
            hudInfoButtons.Add(focusBtn);

            hudExpand = Hud.Button("ec-btn", null, "详情", () => { hudInfoExpanded = !hudInfoExpanded; hudInfoSource = null; TickEmpireHud(); });
            hudInfoButtons.Add(hudExpand);

            hudInfoHuntBtn = Hud.Button("ec-btn", null, "打猎", () => { if (selected >= 0) TryHuntAtTile(selected); });
            hudInfoHuntBtn.AddToClassList("ec-opener");
            hudInfoHuntBtn.AddToClassList("ec-hidden");
            hudInfoHuntBtn.tooltip = "狩猎此地块及周边的野鹿、野兔或野禽，获取肉食与兽皮";
            hudInfoButtons.Add(hudInfoHuntBtn);

            hudInfoChopBtn = Hud.Button("ec-btn", null, "伐木", () => { if (selected >= 0) TryChopWoodAtTile(selected); });
            hudInfoChopBtn.AddToClassList("ec-opener");
            hudInfoChopBtn.AddToClassList("ec-hidden");
            hudInfoChopBtn.tooltip = "采伐此地块森林木材（每次最多 +80 木材，林木随之变疏）";
            hudInfoButtons.Add(hudInfoChopBtn);

            hudInfoNationBtn = Hud.Button("ec-btn", null, "国务", () =>
            {
                if (World == null || selected < 0 || selected >= World.Count) return;
                var coreWorld = CoreHere();
                if (coreWorld != null)
                {
                    var realm = SafeValue(() => coreWorld.RealmAt(selected), null);
                    if (realm != null && realm.Alive) { activeRealm = realm; OpenHudState(); }
                    return;
                }
                if (World.Owner[selected] >= 0)
                {
                    activeNation = World.Owner[selected];
                    OpenHudState();
                }
            });
            hudInfoNationBtn.AddToClassList("ec-opener");
            hudInfoNationBtn.AddToClassList("ec-hidden");
            hudInfoNationBtn.tooltip = "打开此地块所属文明的国务总览";
            hudInfoButtons.Add(hudInfoNationBtn);

            hudInfoRenameBtn = Hud.Button("ec-btn", null, "改地块名", BeginHudInfoProvinceRename);
            hudInfoRenameBtn.name = "ecInfoRenameProvince";
            hudInfoRenameBtn.AddToClassList("ec-hidden");
            hudInfoRenameBtn.tooltip = "修改当前拥有者文化下的地块名（不影响其他文化）";
            hudInfoButtons.Add(hudInfoRenameBtn);

            hudInfoRenameBox = BuildProvinceRenameEditor(
                "ecInfoRenameBox",
                out hudInfoRenameHint,
                out hudInfoRenameField,
                out hudInfoRenameResetBtn,
                ConfirmHudInfoProvinceRename,
                ResetHudInfoProvinceRename,
                CloseHudInfoProvinceRename);
            hudInfoRenameBox.AddToClassList("ec-info-rename-box");
            int btnIndex = hudInfo.IndexOf(hudInfoButtons);
            if (btnIndex >= 0) hudInfo.Insert(btnIndex, hudInfoRenameBox);
            else hudInfo.Add(hudInfoRenameBox);
        }

        int SelectedOwnedProvinceId(EmpireCraft.Core.EmpireWorld core)
        {
            if (core == null || World?.NaturalProvinces == null || (uint)selected >= (uint)World.Count)
                return 0;
            if (FlatTerrainAnalysis.AreaWater(World.Water[selected])) return 0;
            return World.NaturalProvinces.ProvinceAt(selected);
        }

        void BeginHudInfoProvinceRename()
        {
            var core = CoreHere();
            int id = SelectedOwnedProvinceId(core);
            if (core == null || id <= 0 ||
                !EmpireCraft.Core.ParchmentProvinceLabels.TryGetOwnerCultureInfo(core, id, out _, out _, out string cultureDisplay))
            {
                SetStatus("无主地块无法改名。");
                return;
            }
            if (hudInfoRenameProvinceId == id)
            {
                CloseHudInfoProvinceRename();
                return;
            }
            CloseParchmentProvinceRename();
            hudInfoRenameProvinceId = id;
            hudInfoRenameHint.text = $"仅修改「{cultureDisplay}」文化下的叫法";
            string current = EmpireCraft.Core.ParchmentProvinceLabels.ProvinceName(core, id);
            hudInfoRenameField.SetValueWithoutNotify(current ?? "");
            hudInfoRenameResetBtn?.EnableInClassList("ec-hidden",
                !EmpireCraft.Core.ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(core, id));
            hudInfoRenameBox?.RemoveFromClassList("ec-hidden");
            hudInfoRenameField?.Focus();
            hudInfoRenameField?.SelectAll();
        }

        void ConfirmHudInfoProvinceRename()
        {
            if (hudInfoRenameProvinceId <= 0 || hudInfoRenameField == null) return;
            ApplyProvinceRename(hudInfoRenameProvinceId, hudInfoRenameField.value, reset: false);
        }

        void ResetHudInfoProvinceRename()
        {
            if (hudInfoRenameProvinceId <= 0) return;
            ApplyProvinceRename(hudInfoRenameProvinceId, "", reset: true);
        }

        void CloseHudInfoProvinceRename()
        {
            hudInfoRenameProvinceId = 0;
            hudInfoRenameField?.Blur();
            hudInfoRenameBox?.AddToClassList("ec-hidden");
        }

        void UpdateHudInfo()
        {
            bool hasSelection = World != null && selected >= 0 && selected < World.Count;
            hudInfoPanel?.SetLogicalVisible(hasSelection);
            if (!hasSelection)
            {
                CloseHudInfoProvinceRename();
                hudInfoLastSelected = -1;
                hudInfoSource = null;
                return;
            }

            var coreWorld = CoreHere();
            string coreNote = coreWorld != null ? CoreTileNote(selected) : null;
            var coreCity = coreWorld?.CityAt(selected);
            var coreRealm = coreCity != null && coreCity.Alive ? coreCity.Realm : null;
            int corePop = coreCity != null && coreCity.Alive ? coreCity.PopulationCount() : -1;
            int provinceNameRev = coreWorld?.ProvinceNameRevision ?? -1;
            string source = info.text + "|" + coreNote + "|" + corePop + "|" + provinceNameRev;
            if (source == hudInfoSource && selected == hudInfoLastSelected) return;
            hudInfoSource = source;
            hudInfoLastSelected = selected;

            int owner = World.Owner[selected];
            bool owned = owner >= 0 && owner < World.Nations.Count;
            bool hasNation = coreWorld != null ? (coreRealm != null && coreRealm.Alive) : owned;
            // The place leads; the grid coordinates are a footnote.
            hudInfoTitle.text = coreNote ?? (owned ? World.Nations[owner].Name : "无主之地");
            hudInfoNote.text = "地块 " + selected % World.Width + ", " + selected / World.Width;
            hudInfoPanel?.SetPillContent("civ_surface", hasNation ? (coreRealm != null ? coreRealm.Name : World.Nations[owner].Name) : "地块");
            hudInfoNationBtn?.EnableInClassList("ec-hidden", !hasNation);
            int selectedPid = SelectedOwnedProvinceId(coreWorld);
            string ownerCultureDisplay = "";
            bool canRenameProvince = coreWorld != null && selectedPid > 0 &&
                EmpireCraft.Core.ParchmentProvinceLabels.TryGetOwnerCultureInfo(coreWorld, selectedPid, out _, out _, out ownerCultureDisplay);
            if (!canRenameProvince || (hudInfoRenameProvinceId > 0 && hudInfoRenameProvinceId != selectedPid))
                CloseHudInfoProvinceRename();
            if (hudInfoRenameBtn != null)
            {
                hudInfoRenameBtn.EnableInClassList("ec-hidden", !canRenameProvince);
                if (canRenameProvince)
                    hudInfoRenameBtn.tooltip = $"修改「{ownerCultureDisplay}」文化下的地块名（不影响其他文化）";
            }
            if (canRenameProvince && hudInfoRenameProvinceId == selectedPid)
            {
                if (hudInfoRenameHint != null)
                    hudInfoRenameHint.text = $"仅修改「{ownerCultureDisplay}」文化下的叫法";
                hudInfoRenameResetBtn?.EnableInClassList("ec-hidden",
                    !EmpireCraft.Core.ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(coreWorld, selectedPid));
            }
            var harvestState = FlatHarvestResources.Of(World);
            bool canHuntHere = FlatHarvestResources.CountHuntableNearTile(World, selected, 1, out _, out _, out _) > 0;
            bool canChopHere = harvestState != null && harvestState.StandingWood[selected] > 0;
            hudInfoHuntBtn?.EnableInClassList("ec-hidden", !canHuntHere);
            hudInfoChopBtn?.EnableInClassList("ec-hidden", !canChopHere);

            hudInfoLines.Clear();
            foreach (var raw in info.text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("TILE") || line.StartsWith("ZONE")) continue;
                int colon = line.IndexOf('：');
                string key = colon > 0 ? line.Substring(0, colon) : null;
                string value = colon > 0 ? line.Substring(colon + 1).Trim() : line;
                // With the core on, ownership and people are the core's: the city's realm and its count.
                if (coreNote != null && key == "归属") value = coreNote;
                else if (coreNote != null && key == "人口") { key = "城中人口"; value = corePop >= 0 ? corePop.ToString("N0") : "—"; }
                else if (key == null && (line.EndsWith("以下") || line.Contains(" m · "))) key = "海拔";
                // The title already names the holder, and open land has no townsfolk to count.
                if (key == "归属" && value == hudInfoTitle.text || key == "城中人口" && corePop < 0) continue;
                hudInfoLines.Add((HudInfoRank(key), hudInfoLines.Count, key ?? "", value));
            }
            // What a player asks first (who holds it, what ground it is) before survey data.
            hudInfoLines.Sort((a, b) => a.rank != b.rank ? a.rank.CompareTo(b.rank) : a.order.CompareTo(b.order));
            int totalRows = hudInfoLines.Count;
            int shown = 0;
            foreach (var line in hudInfoLines)
            {
                if (!hudInfoExpanded && shown >= HudCompactRows) break;
                SetHudInfoRow(shown++, line.key, line.value);
            }

            hudExpand.EnableInClassList("ec-hidden", totalRows <= HudCompactRows);
            Hud.SetText(hudExpand, hudInfoExpanded ? "收起" : "详情 (" + totalRows + ")");
            for (int i = 0; i < hudInfoPool.Count; i++) hudInfoPool[i].row.EnableInClassList("ec-hidden", i >= shown);
        }

        readonly List<(int rank, int order, string key, string value)> hudInfoLines = new List<(int, int, string, string)>();
        static readonly string[] HudInfoFirst = { "归属", "省块", "城中人口", "人口", "地表", "自然地理", "海拔", "水体", "气候" };
        static readonly string[] HudInfoLast = { "选中位置", "地表判定", "柯本", "坐标" };

        static int HudInfoRank(string key)
        {
            if (string.IsNullOrEmpty(key)) return 50;
            int first = Array.IndexOf(HudInfoFirst, key);
            if (first >= 0) return first;
            foreach (var last in HudInfoLast) if (key.StartsWith(last)) return 100;
            return 20;
        }

        void SetHudInfoRow(int index, string key, string value)
        {
            while (hudInfoPool.Count <= index)
            {
                var row = Hud.Row("", "", hudInfoPool.Count % 2 == 1);
                hudInfoPool.Add((row, (Label)row[0], (Label)row[1]));
                hudInfoRows.Add(row);
            }
            var r = hudInfoPool[index];
            if (r.key.text != key) r.key.text = key;
            if (r.val.text != value) r.val.text = value;
        }

        // ---------- compact chronicle ----------
        void UpdateHudFeed()
        {
            bool changed = FeedCoreNews();
            if (status != hudLastStatus)
            {
                hudLastStatus = status;
                if (!string.IsNullOrWhiteSpace(status))
                {
                    string when = "开辟";
                    if (World != null)
                    {
                        FlatSkyCalendar.DecomposeDate(CalendarDay, out long fy, out int fm, out int fd, out _, out _);
                        when = $"第{fy}年{fm}月{fd}日";
                    }
                    hudFeed.Insert(0, (when, status.Trim()));
                    if (hudFeed.Count > HudFeedRows) hudFeed.RemoveAt(hudFeed.Count - 1);
                    changed = true;
                }
            }
            if (!changed) return;
            while (hudFeedPool.Count < HudFeedRows)
            {
                var row = Hud.Row("", "", hudFeedPool.Count % 2 == 1);
                hudFeedPool.Add((row, (Label)row[0], (Label)row[1]));
                hudFeedRows.Add(row);
            }
            for (int i = 0; i < hudFeedPool.Count; i++)
            {
                bool has = i < hudFeed.Count;
                hudFeedPool[i].row.EnableInClassList("ec-hidden", !has);
                if (!has) continue;
                hudFeedPool[i].key.text = hudFeed[i].when;
                hudFeedPool[i].val.text = hudFeed[i].text;
            }
        }

        // ---------- bottom-center contextual brush & active-tool bar ----------
        void BuildHudBrush()
        {
            hudTerrainBrushGroup = new VisualElement();
            hudTerrainBrushGroup.AddToClassList("ec-bar-body");

            hudBrushModeCycleBtn = Hud.Button("ec-chip", null, "定高 ▾", () =>
            {
                activeBrushMode = (FlatBrushMode)(((int)activeBrushMode + 1) & 3);
                if (toolField != null && toolField.index != 3) { toolField.index = 3; EnsureFlatSurfaceForTool(); }
                editPickValid = false;
                UpdateHUD();
                TickEmpireHud();
            });
            hudBrushModeCycleBtn.tooltip = "点击切换笔刷模式（定高 / 隆起 / 下切 / 平滑），也可在左侧地形栏直接点选";
            hudTerrainBrushGroup.Add(hudBrushModeCycleBtn);

            hudRoadBrushTitle = Hud.Text("", "ec-ch-title");
            hudRoadBrushTitle.AddToClassList("ec-hidden");
            hudTerrainBrushGroup.Add(hudRoadBrushTitle);
            hudTerrainBrushGroup.Add(Hud.Text("范围", "ec-brush-lab"));
            string[] names = { "1 格", "1 区", "3×3", "9×9" };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var chip = Hud.Button("ec-chip", null, names[i], () => { brushField.index = index; editPickValid = false; TickEmpireHud(); });
                hudBrushChips.Add((chip, i));
                hudTerrainBrushGroup.Add(chip);
            }

            hudTerrainHeightGroup = new VisualElement();
            hudTerrainHeightGroup.AddToClassList("ec-bar-body");
            hudTerrainHeightGroup.Add(Hud.Text("高度", "ec-brush-lab"));
            hudTerrainHeightGroup.Add(Hud.Button("ec-chip", null, "−", () => { heightField.index = Math.Max(0, heightField.index - 1); TickEmpireHud(); }));
            hudHeightLabel = Hud.Text("", "ec-label");
            hudHeightLabel.style.minWidth = 86;
            hudHeightLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            hudTerrainHeightGroup.Add(hudHeightLabel);
            hudTerrainHeightGroup.Add(Hud.Button("ec-chip", null, "+", () => { heightField.index = Math.Min(heightField.choices.Count - 1, heightField.index + 1); TickEmpireHud(); }));
            hudTerrainBrushGroup.Add(hudTerrainHeightGroup);

            hudBrushSculptHint = Hud.Text("按住左键连续涂抹 · Alt+拖拽平移", "ec-brush-hint");
            hudBrushSculptHint.AddToClassList("ec-hidden");
            hudTerrainBrushGroup.Add(hudBrushSculptHint);

            hudTerrainBrushDoneBtn = Hud.Button("ec-chip", null, "完成", CancelActiveHudTool);
            hudTerrainBrushDoneBtn.tooltip = "退出笔刷 (右键 / Esc)";
            hudTerrainBrushGroup.Add(hudTerrainBrushDoneBtn);
            hudBrushBody.Add(hudTerrainBrushGroup);

            hudActiveToolGroup = new VisualElement();
            hudActiveToolGroup.AddToClassList("ec-bar-body");
            hudActiveToolGroup.AddToClassList("ec-hidden");
            hudActiveToolName = Hud.Text("", "ec-ch-title");
            hudActiveToolHint = Hud.Text("", "ec-brush-hint");
            var done = Hud.Button("ec-chip", null, "完成", CancelActiveHudTool);
            done.tooltip = "结束当前地图操作 (右键 / Esc)";
            hudActiveToolGroup.Add(hudActiveToolName);
            hudActiveToolGroup.Add(hudActiveToolHint);
            hudActiveToolGroup.Add(done);
            hudBrushBody.Add(hudActiveToolGroup);
        }

        void UpdateHudBrushBar()
        {
            ExpireRoadCityPick();
            int activeTool = toolField != null ? toolField.index : 0;
            bool roadBrush = IsEmpireRoadBrush(activeTool);
            bool showBrush = roadBrush || activeTool == 3 || hudModeList[hudMode].Brush && !EmpireRoadToolActive;
            bool showCorePower = !showBrush && corePower != CorePower.None;
            bool showToolBanner = !showBrush && (activeTool != 0 || showCorePower);
            hudBrushPanel?.SetLogicalVisible(showBrush || showToolBanner);
            if (!showBrush && !showToolBanner) return;

            hudTerrainBrushGroup.EnableInClassList("ec-hidden", !showBrush);
            hudActiveToolGroup.EnableInClassList("ec-hidden", !showToolBanner);
            hudActiveToolHint.EnableInClassList("ec-road-feedback", activeTool == RoadConnectTool);
            if (showBrush)
            {
                string shortMode = activeBrushMode switch
                {
                    FlatBrushMode.Raise => "隆起 ▾",
                    FlatBrushMode.Lower => "下切 ▾",
                    FlatBrushMode.Smooth => "平滑 ▾",
                    _ => "定高 ▾"
                };
                if (hudBrushModeCycleBtn != null)
                {
                    hudBrushModeCycleBtn.EnableInClassList("ec-hidden", roadBrush);
                    Hud.SetText(hudBrushModeCycleBtn, shortMode);
                    Hud.State(hudBrushModeCycleBtn, false, activeTool == 3);
                }
                hudRoadBrushTitle.EnableInClassList("ec-hidden", !roadBrush);
                if (roadBrush) hudRoadBrushTitle.text = toolField.value;
                foreach (var (el, brush) in hudBrushChips) Hud.State(el, false, brushField.index == brush);
                bool isSetHeight = !roadBrush && activeBrushMode == FlatBrushMode.SetHeight;
                hudTerrainHeightGroup?.EnableInClassList("ec-hidden", !isSetHeight);
                hudBrushSculptHint?.EnableInClassList("ec-hidden", isSetHeight);
                hudBrushSculptHint.text = roadBrush && roadPowerFeedback != null ? roadPowerFeedback : "按住左键连续涂抹 · Alt+拖拽平移";
                hudBrushSculptHint.EnableInClassList("ec-road-feedback", roadBrush);
                if (isSetHeight && hudHeightLabel != null) hudHeightLabel.text = heightField.value;
                hudTerrainBrushDoneBtn?.EnableInClassList("ec-hidden", activeTool != 3 && !roadBrush);
                if (roadBrush) hudBrushPanel?.SetPillContent(activeTool == RoadPaintTool ? "road_paint" : "road_erase", toolField.value);
                else hudBrushPanel?.SetPillContent("nat_level", FlatLocalTerrainBrush.ModeName(activeBrushMode));
            }
            else if (showCorePower)
            {
                (string name, string hint) = corePower switch
                {
                    CorePower.Diplomacy => ("外交", "先点本国，再点另一国（右键或 Esc 结束）"),
                    CorePower.Truce => ("停战", "先点交战的一方，再点敌国；同国点两下全停"),
                    CorePower.Empire => ("称帝", "点击地图上一国使其称帝（右键或 Esc 结束）"),
                    CorePower.Crown => ("立君", "点击地图上一国挑人立为君主（右键或 Esc 结束）"),
                    _ => ("操作", "")
                };
                hudActiveToolName.text = name;
                hudActiveToolHint.text = hint;
                hudBrushPanel?.SetPillContent("civ_mode", name);
            }
            else if (hudToolPrompts.TryGetValue(activeTool, out var info))
            {
                hudActiveToolName.text = info.name;
                hudActiveToolHint.text = activeTool == RoadConnectTool ? roadPowerFeedback ?? info.hint : info.hint;
                hudBrushPanel?.SetPillContent("civ_build", info.name);
            }
        }

        // ---------- periodic refresh (4 Hz, UI scheduler) ----------
        // 工笔设色 grade stays the last image effect on the world camera, after the atmosphere and clouds the globe adds.
        GongbiGrade worldGrade;

        void SyncMapGrade()
        {
            if (!worldGrade) return;
            GongbiGrade.PoliticalView = map && map.ShowsPoliticalTerrain;
            // The atlas already draws paper on the terrain. Its camera needs no second paper pass.
            bool useGrade = !(map && map.ShowsCk3Atlas);
            if (worldGrade.enabled != useGrade) worldGrade.enabled = useGrade;
        }

        void EnsureGongbiGrade()
        {
            if (!viewCamera) return;
            var all = viewCamera.GetComponents<MonoBehaviour>();
            var grade = viewCamera.GetComponent<GongbiGrade>();
            if (!grade || all[all.Length - 1] != grade)
            {
                if (grade) DestroyImmediate(grade);
                grade = viewCamera.gameObject.AddComponent<GongbiGrade>();
            }
            worldGrade = grade;
            SyncMapGrade();
        }

        void TickEmpireHud()
        {
            EnsureGongbiGrade();
            if (hud == null) return;
            if (World != null)
            {
                double day = CalendarDay;
                FlatSkyCalendar.DecomposeDate(day, out long hudYear, out int hudMonth, out int hudDay, out int hudHour, out int hudMinute);
                hudDate.text = $"第 {hudYear} 年 · {hudMonth} 月 {hudDay} 日";
                var coreHere = CoreHere();
                long totalPop = coreHere != null ? CoreTotalPopulation(coreHere) : (long)Simulation.TotalPopulation();
                string modeLabel = navigation ? (" · " + navigation.ModeName + (hudGlobeSpinLocked && !navigation.IsFlat ? " [定轴]" : "")) : "";
                hudDateSub.text = $"{hudHour:00}:{hudMinute:00} · 人口 {totalPop:N0}{modeLabel}";
                hudEraPanel?.SetPillContent("nat_daynight", hudDate.text);
            }
            else
            {
                hudDate.text = "开辟之初";
                hudDateSub.text = status;
                hudEraPanel?.SetPillContent("nat_daynight", "开辟之初");
            }
            Hud.SetText(hudPause, paused ? "继续" : "暂停");
            Hud.State(hudPause, paused);
            Hud.SetText(hudSpeed, speed + "×");
            if (hudDemoReturnBtn != null) hudDemoReturnBtn.EnableInClassList("ec-hidden", !IsDemoWorldActive);
            foreach (var (el, on) in hudViewButtons) Hud.State(el, false, on());
            RefreshMapViewBar();
            RefreshHudToolStates();
            UpdateHudBrushBar();

            bool legendOn = hudModeList[hudMode].Legend && !string.IsNullOrEmpty(legend.text);
            hudLegendPanel?.SetLogicalVisible(legendOn);
            if (legendOn)
            {
                string layerName = layerField.value;
                hudLegendTitle.text = layerName;
                if (hudLegendText.text != legend.text) hudLegendText.text = legend.text;
                hudLegendResetBtn?.EnableInClassList("ec-hidden", layerField.index == (int)MapLayer.Natural);
                hudBrushPanel?.ClampActiveToContainer();
                hudLegendPanel?.SetPillContent("nat_terrain", string.IsNullOrEmpty(layerName) ? "图例" : layerName);
            }
            hudMinimapPanel?.SetLogicalVisible(World != null && minimap != null && minimap.Bound);

            SyncCoreTerritory();
            SyncAW3LegendControls();
            if (CoreEnabled) TickAutosave();
            FollowCoreSelection();
            UpdateHudInfo();
            UpdateHudFeed();
            hudWindowAge += .25f;
            if (hudWindow != null && !hudWindow.IsCollapsed && hudWindowAge >= 1 && hudWindow.CurrentIsLive)
            {
                hudWindowAge = 0;
                hudWindow.Refresh();
            }
        }
    }
}
