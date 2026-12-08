using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        const float ParchmentBarGap = 4f;
        readonly Dictionary<ParchmentTheme, Button> parchmentModeButtons = new();
        VisualElement parchmentModeBar, parchmentModeSpacer;
        MapHoverTooltip parchmentModeHint;
        IVisualElementScheduledItem parchmentModeHintDelay;
        bool parchmentModeBarVisible;
        ParchmentTheme? displayedParchmentTheme;

        void InitParchmentModeBar()
        {
            var frame = minimap?.Frame;
            if (frame == null || parchmentModeBar != null) return;

            // The actual floating frame owns hit testing, dragging, reset, collapse and screenshot visibility.
            // Only reserve space inside it when the upper edge of the screen leaves no room above it.
            parchmentModeSpacer = new VisualElement { pickingMode = PickingMode.Ignore };
            parchmentModeSpacer.AddToClassList("ec-parchment-mode-spacer");
            frame.Insert(0, parchmentModeSpacer);

            parchmentModeBar = new VisualElement { name = "ecParchmentModeBar" };
            parchmentModeBar.AddToClassList("ec-frame");
            parchmentModeBar.AddToClassList("ec-parchment-mode-bar");
            parchmentModeBar.AddToClassList("ec-hidden");
            frame.Add(parchmentModeBar);

            parchmentModeHint = new MapHoverTooltip { name = "ecParchmentModeHint" };
            hud.Insert(0, parchmentModeHint);

            AddMode(ParchmentTheme.Terrain, "地形", "nat_terrain", "查看山川地貌与水系");
            AddMode(ParchmentTheme.NaturalProvinces, "省界", "civ_atlas", "查看按山脊、河流和海岸划分的自然省块");
            AddMode(ParchmentTheme.Political, "政治", "civ_crown", "查看疆域、宗主与法理层级");
            AddMode(ParchmentTheme.Religion, "宗教", "iconToolHolyCity", "查看各地信仰的分布");
            AddMode(ParchmentTheme.Culture, "文化", "realm_culture_kingdom", "查看各地的文化归属");
            AddMode(ParchmentTheme.Development, "发展度", "civ_build", "比较各地的发展水平");
            AddMode(ParchmentTheme.Population, "人口", "iconPopulation50", "比较各地的人口规模");
            AddMode(ParchmentTheme.Government, "政体", "governance_layer", "查看各国施行的政体");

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

            void AddMode(ParchmentTheme theme, string label, string icon, string hint)
            {
                var button = new Button(Background.FromTexture2D(Hud.IconTexture(icon)), () => SetParchmentTheme(theme))
                {
                    name = "ecParchmentMode" + theme,
                    text = label,
                    tooltip = hint
                };
                button.AddToClassList("ec-click");
                button.AddToClassList("ec-arc-chip");
                button.AddToClassList("ec-parchment-mode");
                if (label.Length > 2) button.AddToClassList("ec-parchment-mode-long");
                foreach (var child in button.Children())
                {
                    child.pickingMode = PickingMode.Ignore;
                    if (child is TextElement) child.AddToClassList("ec-label");
                }
                var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                mark.AddToClassList("ec-parchment-mode-mark");
                button.Add(mark);
                button.RegisterCallback<PointerEnterEvent>(_ => QueueParchmentModeHint(button));
                button.RegisterCallback<PointerLeaveEvent>(_ => HideParchmentModeHint());
                button.RegisterCallback<FocusInEvent>(_ => QueueParchmentModeHint(button));
                button.RegisterCallback<FocusOutEvent>(_ => HideParchmentModeHint());
                parchmentModeButtons.Add(theme, button);
                parchmentModeBar.Add(button);
            }
        }

        void SyncParchmentModeBar(bool visible)
        {
            if (parchmentModeBar == null) return;
            if (visible && displayedParchmentTheme != parchmentTheme)
            {
                displayedParchmentTheme = parchmentTheme;
                foreach (var entry in parchmentModeButtons)
                    Hud.State(entry.Value, entry.Key == parchmentTheme);
            }
            if (visible == parchmentModeBarVisible) return;
            parchmentModeBarVisible = visible;
            parchmentModeBar.EnableInClassList("ec-hidden", !visible);
            if (visible) LayoutParchmentModeBar();
            else
            {
                parchmentModeSpacer.style.height = 0f;
                HideParchmentModeHint();
            }
        }

        static Rect PlaceParchmentModeBar(Rect viewportBounds, Rect frameBounds, float barHeight)
        {
            float width = Mathf.Clamp(viewportBounds.width - 2f * ParchmentBarGap, 0f, 380f);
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
            if (minimap.Collapsed || frame.resolvedStyle.display == DisplayStyle.None)
            {
                HideParchmentModeHint();
                return;
            }

            var limits = viewport.contentRect;
            var frameBounds = viewport.WorldToLocal(frame.worldBound);
            if (!(limits.width > 1f && frameBounds.width > 1f)) return;
            float height = parchmentModeBar.layout.height;
            var bounds = PlaceParchmentModeBar(limits, frameBounds, height > 0f ? height : 0f);
            parchmentModeBar.EnableInClassList("ec-parchment-mode-compact", bounds.width < 350f);
            parchmentModeBar.style.width = bounds.width;
            var position = frame.WorldToLocal(viewport.LocalToWorld(bounds.position));
            parchmentModeBar.style.left = position.x;
            parchmentModeBar.style.top = position.y;
            parchmentModeSpacer.style.height = Mathf.Max(0f, bounds.yMax + ParchmentBarGap - frameBounds.yMin);
        }

        void QueueParchmentModeHint(Button button)
        {
            HideParchmentModeHint();
            parchmentModeHintDelay = button.schedule.Execute(() =>
            {
                if (!parchmentModeBarVisible || minimap.Collapsed || !minimap.Bound || screenshotMode) return;
                parchmentModeHint.Show(button.tooltip);
                var bounds = button.worldBound;
                parchmentModeHint.PositionAt(new Vector2(bounds.center.x, bounds.yMin));
            }).StartingIn(320);
        }

        void HideParchmentModeHint()
        {
            parchmentModeHintDelay?.Pause();
            parchmentModeHintDelay = null;
            parchmentModeHint.Hide();
        }
    }
}
