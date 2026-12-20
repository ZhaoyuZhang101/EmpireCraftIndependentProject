using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // 换地图上画什么的唯一去处：一排类别(自然 / 气候 / 水文 / 政治 / 社会)，下面是这一类的图。
    // 平时收着，点小案桌围上的图层名、或观察案上的图件时弹在小地图上方
    public sealed partial class FlatWorldApp
    {
        const float ParchmentBarGap = 4f;

        sealed class MapViewGroup
        {
            public string Name, Icon;
            public readonly List<HudTool> Maps = new List<HudTool>();
            public VisualElement Tab, Chips;
        }

        readonly List<MapViewGroup> mapViewGroups = new List<MapViewGroup>();
        readonly List<(VisualElement el, HudTool tool)> mapViewChips = new List<(VisualElement, HudTool)>();
        readonly Dictionary<HudTool, string> mapViewNames = new Dictionary<HudTool, string>();
        VisualElement parchmentModeBar, parchmentModeSpacer, mapViewTabs, mapViewChipRow;
        MapHoverTooltip parchmentModeHint;
        IVisualElementScheduledItem parchmentModeHintDelay;
        bool parchmentModeBarVisible;
        int mapViewGroup = -1, mapViewLayer = -1;
        ParchmentTheme? mapViewTheme;

        // Kept for the parchment initialiser; the switcher is built once the HUD modes exist.
        void InitParchmentModeBar() { }

        void SyncParchmentModeBar(bool visible) => RefreshMapViewBar();

        void InitMapViewBar()
        {
            var frame = minimap?.Frame;
            if (frame == null || parchmentModeBar != null || hudModeList == null || hudModeList.Count == 0) return;

            parchmentModeSpacer = new VisualElement { pickingMode = PickingMode.Ignore };
            parchmentModeSpacer.AddToClassList("ec-parchment-mode-spacer");
            frame.Insert(0, parchmentModeSpacer);

            parchmentModeBar = new VisualElement { name = "ecMapViewBar" };
            parchmentModeBar.AddToClassList("ec-layers");
            parchmentModeBar.AddToClassList("ec-hidden");
            ShellSkin.Frame(parchmentModeBar, ShellStyle.Window);
            ShellFont.Apply(parchmentModeBar);
            // It lives in the HUD layer, not inside the minimap: the HUD sits above the whole map
            // viewport, so a child of the viewport can lose clicks to any HUD panel over it.
            // Below the window layer, so open windows still cover it.
            int windows = hudWindows != null ? hud.IndexOf(hudWindows) : -1;
            if (windows >= 0) hud.Insert(windows, parchmentModeBar); else hud.Add(parchmentModeBar);
            mapViewTabs = new VisualElement();
            mapViewTabs.AddToClassList("ec-mapview-tabs");
            mapViewChipRow = new VisualElement();
            parchmentModeBar.Add(mapViewTabs);
            parchmentModeBar.Add(mapViewChipRow);

            parchmentModeHint = new MapHoverTooltip { name = "ecParchmentModeHint" };
            hud.Insert(0, parchmentModeHint);

            BuildMapViewGroups();
            for (int i = 0; i < mapViewGroups.Count; i++)
            {
                int index = i;
                var group = mapViewGroups[i];
                group.Tab = Hud.Button("ec-mapview-tab", group.Icon, group.Name, () => ShowMapViewGroup(index));
                group.Tab.RemoveFromClassList("ec-frame");
                if (MapGroupArt.TryGetValue(group.Name, out var art)) group.Tab[0].style.backgroundImage = new StyleBackground(ShellArt.Icon(art));
                group.Tab.tooltip = group.Name + "地图";
                mapViewTabs.Add(group.Tab);
                group.Chips = new VisualElement();
                group.Chips.AddToClassList("ec-mapview-chips");
                mapViewChipRow.Add(group.Chips);
                foreach (var tool in group.Maps)
                {
                    var t = tool;
                    var chip = Hud.Button("ec-mapview-chip", null, t.Name, () => { RunHudTool(t); RefreshMapViewBar(); });
                    chip.RemoveFromClassList("ec-frame");
                    chip.tooltip = string.IsNullOrEmpty(t.Hint) ? t.Name : t.Name + "：" + t.Hint;
                    if (t.StayOpen) chip.AddToClassList("ec-mapview-toggle");
                    if (mapViewNames.TryGetValue(t, out var name)) chip.name = name;
                    chip.RegisterCallback<PointerEnterEvent>(_ => QueueParchmentModeHint(chip));
                    chip.RegisterCallback<PointerLeaveEvent>(_ => HideParchmentModeHint());
                    mapViewChips.Add((chip, t));
                    group.Chips.Add(chip);
                }
            }

            // The minimap recenters on release; the viewport pans, edits and zooms on bubbling events.
            parchmentModeBar.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            parchmentModeBar.RegisterCallback<PointerMoveEvent>(e => e.StopPropagation());
            parchmentModeBar.RegisterCallback<PointerUpEvent>(e => e.StopPropagation());
            parchmentModeBar.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            parchmentModeBar.RegisterCallback<WheelEvent>(e => e.StopPropagation());
            parchmentModeBar.RegisterCallback<KeyDownEvent>(e => e.StopPropagation());
            frame.RegisterCallback<GeometryChangedEvent>(_ => LayoutParchmentModeBar());
            viewport.RegisterCallback<GeometryChangedEvent>(_ => LayoutParchmentModeBar());
            parchmentModeBar.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (e.newRect.size != e.oldRect.size) LayoutParchmentModeBar();
            });
            ShowMapViewGroup(Math.Max(0, ActiveMapViewGroup()));
        }

        static readonly Dictionary<string, string> MapGroupArt = new Dictionary<string, string>
        { { "自然", "hud_natural" }, { "气候", "hud_climate" }, { "水文", "hud_water" }, { "政治", "hud_politics" }, { "社会", "hud_social" } };

        void BuildMapViewGroups()
        {
            mapViewGroups.Clear();
            var cats = hudModeList[0].Categories;
            HudCategory Cat(string name) => cats.Find(c => c.Name == name);
            MapViewGroup Group(string name, string icon)
            {
                var g = new MapViewGroup { Name = name, Icon = icon };
                mapViewGroups.Add(g);
                return g;
            }
            bool parchment = CoreEnabled;

            var nature = Group("自然", "nat_terrain");
            if (Cat("自然") is HudCategory n) nature.Maps.AddRange(n.Tools);
            if (parchment) nature.Maps.Add(ParchmentMap(ParchmentTheme.Terrain, "纸图山川", "civ_atlas", "羊皮纸风格的山川地貌与水系"));

            var climate = Group("气候", "nat_climate");
            if (Cat("气候") is HudCategory c) climate.Maps.AddRange(c.Tools);

            var water = Group("水文", "nat_lake");
            if (Cat("水文") is HudCategory h) water.Maps.AddRange(h.Tools);

            var politics = Group("政治", "civ_crown");
            var society = Group("社会", "realm_culture_kingdom");
            if (parchment)
            {
                politics.Maps.Add(ParchmentMap(ParchmentTheme.Political, "政区", "civ_crown", "行政区划：疆域、宗主与帝国/王国各级政区，左下角可切换层级"));
                politics.Maps.Add(ParchmentMap(ParchmentTheme.NaturalProvinces, "省界", "civ_atlas", "按山脊、河流和海岸划分的自然省块"));
                society.Maps.Add(ParchmentMap(ParchmentTheme.Religion, "宗教", "iconToolHolyCity", "各地信仰的分布"));
                society.Maps.Add(ParchmentMap(ParchmentTheme.Culture, "文化", "realm_culture_kingdom", "各地的文化归属"));
                society.Maps.Add(ParchmentMap(ParchmentTheme.Development, "发展度", "civ_build", "各地的发展水平"));
                society.Maps.Add(ParchmentMap(ParchmentTheme.Population, "人口", "iconPopulation50", "各地的人口规模"));
                society.Maps.Add(ParchmentMap(ParchmentTheme.Government, "政体", "governance_layer", "各国施行的政体"));
            }
            if (Cat("人文") is HudCategory human)
                foreach (var tool in human.Tools)
                    (tool.Name == "作物承载" ? society : politics).Maps.Add(tool);
        }

        HudTool ParchmentMap(ParchmentTheme theme, string name, string icon, string hint)
        {
            var tool = new HudTool
            {
                Name = name, Icon = icon, Hint = hint + "。",
                Run = () => ShowParchmentTheme(theme),
                IsOn = () => layerField.index == (int)MapLayer.Ck3Atlas && parchmentTheme == theme
            };
            mapViewNames[tool] = "ecParchmentMode" + theme;
            return tool;
        }

        void ShowParchmentTheme(ParchmentTheme theme)
        {
            if (layerField.index != (int)MapLayer.Ck3Atlas) ChooseLayer(MapLayer.Ck3Atlas);
            SetParchmentTheme(theme);
        }

        void ShowMapViewGroup(int index)
        {
            if (index < 0 || index >= mapViewGroups.Count) return;
            mapViewGroup = index;
            HideParchmentModeHint();
            for (int g = 0; g < mapViewGroups.Count; g++) mapViewGroups[g].Chips.EnableInClassList("ec-hidden", g != index);
            RefreshMapViewBar();
        }

        // Which group holds the map now on screen; switches (国名大字, 同月对比 …) don't count.
        int ActiveMapViewGroup()
        {
            for (int g = 0; g < mapViewGroups.Count; g++)
                foreach (var tool in mapViewGroups[g].Maps)
                    if (!tool.StayOpen && ToolOn(tool)) return g;
            return -1;
        }

        static bool ToolOn(HudTool tool)
        {
            if (tool.IsOn == null) return false;
            try { return tool.IsOn(); } catch { return false; }
        }

        void RefreshMapViewBar()
        {
            if (parchmentModeBar == null) return;
            bool visible = mapViewsOpen && World != null && !Busy;
            if (visible != parchmentModeBarVisible)
            {
                parchmentModeBarVisible = visible;
                parchmentModeBar.EnableInClassList("ec-hidden", !visible);
                if (visible) LayoutParchmentModeBar();
                else { parchmentModeSpacer.style.height = 0f; HideParchmentModeHint(); }
            }
            if (!visible) return;
            // When the map itself changes, the switcher follows it to the group that holds it.
            int layer = layerField.index;
            ParchmentTheme? theme = layer == (int)MapLayer.Ck3Atlas ? parchmentTheme : (ParchmentTheme?)null;
            int active = ActiveMapViewGroup();
            if (layer != mapViewLayer || theme != mapViewTheme)
            {
                mapViewLayer = layer;
                mapViewTheme = theme;
                if (active >= 0 && active != mapViewGroup) { ShowMapViewGroup(active); return; }
            }
            for (int g = 0; g < mapViewGroups.Count; g++)
            {
                var tab = mapViewGroups[g].Tab;
                tab.EnableInClassList("ec-on", g == mapViewGroup);
                tab.EnableInClassList("ec-mapview-live", g == active && g != mapViewGroup);
            }
            foreach (var (el, tool) in mapViewChips)
            {
                bool on = ToolOn(tool);
                el.EnableInClassList("ec-on", on);
                ShellSkin.Frame(el, on ? ShellStyle.ChipOn : ShellStyle.Chip);
                el.EnableInClassList("ec-off", tool.Run == null);
            }
        }

        static Rect PlaceParchmentModeBar(Rect viewportBounds, Rect frameBounds, float barHeight)
        {
            float width = Mathf.Clamp(Mathf.Max(frameBounds.width, 300f), 0f, Mathf.Min(380f, viewportBounds.width - 2f * ParchmentBarGap));
            float leftEdge = viewportBounds.xMin + ParchmentBarGap;
            float left = Mathf.Clamp(frameBounds.xMax - width, leftEdge,
                Mathf.Max(leftEdge, viewportBounds.xMax - ParchmentBarGap - width));
            float top = Mathf.Max(viewportBounds.yMin + ParchmentBarGap, frameBounds.yMin - ParchmentBarGap - barHeight);
            return new Rect(left, top, width, barHeight);
        }

        void LayoutParchmentModeBar()
        {
            if (!parchmentModeBarVisible) return;
            var frame = minimap.Frame;
            bool frameShown = frame.resolvedStyle.display != DisplayStyle.None && !minimap.Collapsed;
            parchmentModeBar.style.display = frameShown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!frameShown)
            {
                HideParchmentModeHint();
                return;
            }

            var limits = viewport.contentRect;
            var frameBounds = viewport.WorldToLocal(frame.worldBound);
            if (!(limits.width > 1f && frameBounds.width > 1f)) return;
            float height = parchmentModeBar.layout.height;
            var bounds = PlaceParchmentModeBar(limits, frameBounds, height > 0f ? height : 0f);
            parchmentModeBar.style.width = bounds.width;
            var position = hud.WorldToLocal(viewport.LocalToWorld(bounds.position));
            parchmentModeBar.style.left = position.x;
            parchmentModeBar.style.top = position.y;
            parchmentModeSpacer.style.height = Mathf.Max(0f, bounds.yMax + ParchmentBarGap - frameBounds.yMin);
        }

        void QueueParchmentModeHint(VisualElement button)
        {
            HideParchmentModeHint();
            parchmentModeHintDelay = button.schedule.Execute(() =>
            {
                if (!parchmentModeBarVisible || screenshotMode) return;
                parchmentModeHint.Show(button.tooltip);
                var bounds = button.worldBound;
                parchmentModeHint.PositionAt(new Vector2(bounds.center.x, bounds.yMin));
            }).StartingIn(320);
        }

        void HideParchmentModeHint()
        {
            parchmentModeHintDelay?.Pause();
            parchmentModeHintDelay = null;
            parchmentModeHint?.Hide();
        }
    }
}
