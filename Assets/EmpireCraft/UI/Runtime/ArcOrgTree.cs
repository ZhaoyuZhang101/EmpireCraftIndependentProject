using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // Shared Lacquer ("漆器朱") pixel-sharp visual organization tree widget for all AW3 / EmpireCraft
    // political structures (中枢官制树 / 地方官署树 / 后宫嫡庶树 / 帝国藩属树).
    // Strictly follows docs/design/ui-style.md: hard pixel borders, zero border-radius, zero bold/italic,
    // 2px orthogonal connectors (Gold spine vs Bronze branches), recessed dark lacquer well, clickable cards.
    public static class ArcOrgTree
    {
        static readonly Color32 WellBg = new Color32(22, 17, 15, 255);
        static readonly Color32 WellBorder = new Color32(79, 64, 55, 255);
        static readonly Color32 SpineLine = new Color32(214, 172, 78, 255);
        static readonly Color32 BranchLine = new Color32(122, 104, 92, 255);
        static readonly Color32 NodeSpineBg = new Color32(48, 35, 26, 255);
        static readonly Color32 NodeSpineBorder = new Color32(224, 180, 82, 255);
        static readonly Color32 NodeStdBg = new Color32(36, 28, 24, 255);
        static readonly Color32 NodeStdBorder = new Color32(98, 82, 70, 255);
        static readonly Color32 NodeVacantBg = new Color32(26, 22, 20, 255);
        static readonly Color32 NodeVacantBorder = new Color32(84, 74, 68, 255);
        static readonly Color32 NodeSelBorder = new Color32(246, 218, 128, 255);
        static readonly Color32 TextIvory = new Color32(244, 234, 213, 255);
        static readonly Color32 TextMuted = new Color32(166, 151, 138, 255);
        static readonly Color32 TextGold = new Color32(224, 184, 96, 255);

        public static VisualElement Build(
            AW3OrgTreeModel tree,
            Func<string, string> T,
            string selectedNodeId = null,
            Action<AW3OrgTreeNode> onSelect = null,
            float minHeight = 190f,
            float maxHeight = 320f,
            bool compactFont = false)
        {
            Func<string, string> tr = T ?? (s => s ?? "");
            var scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
            scroll.style.backgroundColor = (Color)WellBg;
            scroll.style.borderTopWidth = 2;
            scroll.style.borderBottomWidth = 2;
            scroll.style.borderLeftWidth = 2;
            scroll.style.borderRightWidth = 2;
            scroll.style.borderTopColor = (Color)WellBorder;
            scroll.style.borderBottomColor = (Color)WellBorder;
            scroll.style.borderLeftColor = (Color)WellBorder;
            scroll.style.borderRightColor = (Color)WellBorder;
            scroll.style.marginBottom = 8;

            if (tree == null || tree.Nodes.Count == 0)
            {
                scroll.style.height = 96f;
                var empty = new Label(tr("暂无政治组织节点。"));
                empty.style.color = (Color)TextMuted;
                empty.style.fontSize = 12;
                empty.style.marginTop = 34;
                empty.style.unityTextAlign = TextAnchor.MiddleCenter;
                scroll.Add(empty);
                return scroll;
            }

            scroll.style.height = Mathf.Clamp(tree.CanvasHeight + 18f, minHeight, maxHeight);
            scroll.style.minHeight = minHeight;

            var canvas = new VisualElement();
            canvas.style.position = Position.Relative;
            canvas.style.width = Mathf.Max(520f, tree.CanvasWidth);
            canvas.style.height = Mathf.Max(150f, tree.CanvasHeight);
            canvas.style.marginLeft = StyleKeyword.Auto;
            canvas.style.marginRight = StyleKeyword.Auto;

            // Auto-center horizontally only when the tree exceeds viewport, never slicing leftmost cards in half.
            float minSpineX = float.MaxValue;
            for (int i = 0; i < tree.Nodes.Count; i++)
                if (tree.Nodes[i].IsPrimarySpine && tree.Nodes[i].X < minSpineX)
                    minSpineX = tree.Nodes[i].X;
            float rootCenterX = tree.Nodes[0].X + tree.Nodes[0].Width * 0.5f;
            bool centeredOnce = false;
            scroll.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (centeredOnce) return;
                float vw = scroll.contentViewport.resolvedStyle.width;
                if (vw > 40f && tree.CanvasWidth > vw)
                {
                    centeredOnce = true;
                    float targetX = Mathf.Clamp(rootCenterX - vw * 0.5f, 0f, Mathf.Max(0f, tree.CanvasWidth - vw));
                    if (minSpineX < float.MaxValue)
                        targetX = Mathf.Min(targetX, Mathf.Max(0f, minSpineX - 14f));
                    // If the tree is only modestly wider than viewport, start at x=0 so leftmost leaf cards stay 100% unclipped.
                    if (tree.CanvasWidth - vw < 180f || targetX < 140f)
                        targetX = 0f;
                    scroll.scrollOffset = new Vector2(targetX, 0f);
                }
            });

            // Layer 1: Crisp 2px orthogonal pixel connectors grouped by parent
            var byParent = new Dictionary<string, List<AW3OrgTreeEdge>>(StringComparer.Ordinal);
            for (int i = 0; i < tree.Edges.Count; i++)
            {
                var e = tree.Edges[i];
                if (!byParent.TryGetValue(e.ParentId, out var list))
                    byParent[e.ParentId] = list = new List<AW3OrgTreeEdge>();
                list.Add(e);
            }

            foreach (var kv in byParent)
            {
                var list = kv.Value;
                if (list.Count == 0) continue;
                var first = list[0];
                bool anySpine = list.Any(x => x.IsPrimarySpine);

                canvas.Add(PixelLine(first.FromX - 1f, first.FromY, 2f, Mathf.Max(2f, first.MidY - first.FromY),
                    anySpine ? (Color)SpineLine : (Color)BranchLine));

                float minX = first.FromX, maxX = first.FromX;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].ToX < minX) minX = list[i].ToX;
                    if (list[i].ToX > maxX) maxX = list[i].ToX;
                }
                if (maxX - minX >= 1f)
                {
                    canvas.Add(PixelLine(minX - 1f, first.MidY - 1f, (maxX - minX) + 2f, 2f, (Color)BranchLine));
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!list[i].IsPrimarySpine) continue;
                        float sx0 = Math.Min(first.FromX, list[i].ToX);
                        float sx1 = Math.Max(first.FromX, list[i].ToX);
                        if (sx1 - sx0 >= 1f)
                            canvas.Add(PixelLine(sx0 - 1f, first.MidY - 1f, (sx1 - sx0) + 2f, 2f, (Color)SpineLine));
                    }
                }

                for (int i = 0; i < list.Count; i++)
                {
                    var e = list[i];
                    Color col = e.IsPrimarySpine ? (Color)SpineLine : (Color)BranchLine;
                    canvas.Add(PixelLine(e.ToX - 1f, e.MidY, 2f, Mathf.Max(2f, e.ToY - e.MidY), col));
                    canvas.Add(PixelLine(e.ToX - 2f, e.ToY - 3f, 4f, 3f, col));
                }
            }

            // Layer 2: Interactive Lacquer Org-Chart Node Cards
            for (int i = 0; i < tree.Nodes.Count; i++)
            {
                var node = tree.Nodes[i];
                bool isSel = !string.IsNullOrEmpty(selectedNodeId) &&
                             string.Equals(selectedNodeId, node.NodeId, StringComparison.Ordinal);

                var card = new VisualElement();
                card.style.position = Position.Absolute;
                card.style.left = node.X;
                card.style.top = node.Y;
                card.style.width = node.Width;
                card.style.height = node.Height;
                card.style.paddingLeft = 6;
                card.style.paddingRight = 4;
                card.style.paddingTop = 4;
                card.style.paddingBottom = 4;
                card.style.flexDirection = FlexDirection.Column;
                card.style.justifyContent = Justify.SpaceBetween;
                card.style.overflow = Overflow.Hidden;

                Color bg = node.IsVacant || node.IsDeceased ? (Color)NodeVacantBg
                    : node.IsPrimarySpine ? (Color)NodeSpineBg
                    : (Color)NodeStdBg;
                Color border = isSel ? (Color)NodeSelBorder
                    : node.IsPrimarySpine ? (Color)NodeSpineBorder
                    : node.IsVacant ? (Color)NodeVacantBorder
                    : (Color)NodeStdBorder;
                int bw = (isSel || node.IsPrimarySpine) ? 2 : 1;

                card.style.backgroundColor = bg;
                card.style.borderTopWidth = bw;
                card.style.borderBottomWidth = bw;
                card.style.borderRightWidth = bw;
                card.style.borderLeftWidth = 4;
                card.style.borderTopColor = border;
                card.style.borderBottomColor = border;
                card.style.borderRightColor = border;
                card.style.borderLeftColor = Hud.Rgb(node.AccentRgb);

                // Row 1: TopLabel + Role Badge
                var row1 = new VisualElement();
                row1.style.flexDirection = FlexDirection.Row;
                row1.style.justifyContent = Justify.SpaceBetween;
                row1.style.alignItems = Align.Center;

                var topLbl = new Label(tr(node.TopLabel));
                topLbl.style.fontSize = 10;
                topLbl.style.color = (Color)TextMuted;
                topLbl.style.overflow = Overflow.Hidden;
                topLbl.style.whiteSpace = WhiteSpace.NoWrap;
                topLbl.style.textOverflow = TextOverflow.Ellipsis;
                topLbl.style.unityTextOverflowPosition = TextOverflowPosition.End;
                topLbl.style.flexShrink = 1;
                topLbl.style.marginLeft = 0; topLbl.style.marginRight = 2;
                topLbl.style.paddingLeft = 0; topLbl.style.paddingRight = 0;
                row1.Add(topLbl);

                if (!string.IsNullOrEmpty(node.BadgeText))
                {
                    var badge = Arc.Badge(tr(node.BadgeText), node.BadgeTone);
                    badge.style.fontSize = 10;
                    badge.style.paddingLeft = 3;
                    badge.style.paddingRight = 3;
                    badge.style.paddingTop = 0;
                    badge.style.paddingBottom = 0;
                    badge.style.flexShrink = 0;
                    row1.Add(badge);
                }
                card.Add(row1);

                // Row 2: Main Title (Officer / Bureau / Consort / Realm Name)
                var titleLbl = new Label(tr(node.Title));
                titleLbl.style.fontSize = compactFont ? 12 : 13;
                titleLbl.style.color = node.IsVacant || node.IsDeceased ? (Color)TextMuted : (Color)TextIvory;
                titleLbl.style.overflow = Overflow.Hidden;
                titleLbl.style.whiteSpace = WhiteSpace.NoWrap;
                titleLbl.style.textOverflow = TextOverflow.Ellipsis;
                titleLbl.style.unityTextOverflowPosition = TextOverflowPosition.End;
                titleLbl.style.marginTop = 1;
                titleLbl.style.marginBottom = 1;
                card.Add(titleLbl);

                // Row 3: SubLeft + Right-aligned SubRight
                var row3 = new VisualElement();
                row3.style.flexDirection = FlexDirection.Row;
                row3.style.justifyContent = Justify.SpaceBetween;
                row3.style.alignItems = Align.Center;

                var leftLbl = new Label(tr(node.SubLeft));
                leftLbl.style.fontSize = 10;
                leftLbl.style.color = (Color)TextMuted;
                leftLbl.style.overflow = Overflow.Hidden;
                leftLbl.style.whiteSpace = WhiteSpace.NoWrap;
                leftLbl.style.textOverflow = TextOverflow.Ellipsis;
                leftLbl.style.unityTextOverflowPosition = TextOverflowPosition.End;
                leftLbl.style.flexShrink = 1;
                leftLbl.style.marginRight = 2;
                row3.Add(leftLbl);

                var rightLbl = new Label(tr(node.SubRight));
                rightLbl.style.fontSize = 10;
                rightLbl.style.color = node.IsVacant ? (Color)TextMuted : (Color)TextGold;
                rightLbl.style.unityTextAlign = TextAnchor.MiddleRight;
                rightLbl.style.flexShrink = 0;
                row3.Add(rightLbl);
                card.Add(row3);

                card.tooltip = tr($"{node.Title}（{node.BadgeText} · {node.TopLabel}）\n{node.SubLeft} {node.SubRight}");
                if (onSelect != null)
                {
                    var captured = node;
                    card.RegisterCallback<ClickEvent>(evt =>
                    {
                        evt.StopPropagation();
                        onSelect(captured);
                    });
                }
                canvas.Add(card);
            }

            scroll.Add(canvas);
            return scroll;
        }

        static VisualElement PixelLine(float x, float y, float w, float h, Color color)
        {
            var el = new VisualElement { pickingMode = PickingMode.Ignore };
            el.style.position = Position.Absolute;
            el.style.left = Mathf.Round(x);
            el.style.top = Mathf.Round(y);
            el.style.width = Mathf.Max(1f, Mathf.Round(w));
            el.style.height = Mathf.Max(1f, Mathf.Round(h));
            el.style.backgroundColor = color;
            return el;
        }
    }
}
