using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    internal sealed class MapHoverTooltip : VisualElement
    {
        readonly Label countryName, relation;
        VisualElement head, swatch, rows;
        Label kind, hint;
        Vector2 pointerOnPanel;

        public MapHoverTooltip(bool includeRelation = false)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("ec-wmap-tip");
            Hide();
            countryName = Hud.Text("", "ec-wmap-tip-name");
            Add(countryName);
            if (includeRelation)
            {
                relation = Hud.Text("", "ec-wmap-tip-role");
                Add(relation);
            }
            RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (e.newRect.size != e.oldRect.size && !ClassListContains("ec-hidden"))
                    PositionAt(pointerOnPanel);
            });
        }

        public void Show(string name, string role = null)
        {
            if (head != null) SetCard(false);
            countryName.text = name;
            if (relation != null) relation.text = role;
            RemoveFromClassList("ec-hidden");
        }

        // A richer card: a colour swatch and name, a line saying what the place is, key-value
        // rows and a closing hint. The rows are rebuilt only when the caller passes new content.
        public void ShowCard(string name, string kindText, Color? colour, IReadOnlyList<(string key, string value)> lines, string hintText)
        {
            if (head == null) BuildCard();
            SetCard(true);
            countryName.text = name;
            swatch.EnableInClassList("ec-hidden", colour == null);
            if (colour != null) swatch.style.backgroundColor = colour.Value;
            kind.text = kindText;
            kind.EnableInClassList("ec-hidden", string.IsNullOrEmpty(kindText));
            rows.Clear();
            if (lines != null)
                foreach (var (key, value) in lines)
                {
                    var row = new VisualElement { pickingMode = PickingMode.Ignore };
                    row.AddToClassList("ec-wmap-tip-row");
                    row.Add(Hud.Text(key, "ec-wmap-tip-key"));
                    row.Add(Hud.Text(value, "ec-wmap-tip-val"));
                    rows.Add(row);
                }
            rows.EnableInClassList("ec-hidden", rows.childCount == 0);
            hint.text = hintText;
            hint.EnableInClassList("ec-hidden", string.IsNullOrEmpty(hintText));
            RemoveFromClassList("ec-hidden");
        }

        void BuildCard()
        {
            head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("ec-wmap-tip-head");
            swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            swatch.AddToClassList("ec-wmap-tip-swatch");
            head.Add(swatch);
            Insert(0, head);
            kind = Hud.Text("", "ec-wmap-tip-kind");
            rows = new VisualElement { pickingMode = PickingMode.Ignore };
            rows.AddToClassList("ec-wmap-tip-rows");
            hint = Hud.Text("", "ec-wmap-tip-hint");
            Add(kind);
            Add(rows);
            Add(hint);
        }

        void SetCard(bool card)
        {
            if (ClassListContains("ec-wmap-tip-card") == card) return;
            EnableInClassList("ec-wmap-tip-card", card);
            // The name moves into the card's head beside the swatch, and back out for a plain tip.
            if (card) head.Add(countryName);
            else Insert(1, countryName);
            head.EnableInClassList("ec-hidden", !card);
            kind.EnableInClassList("ec-hidden", !card);
            rows.EnableInClassList("ec-hidden", !card);
            hint.EnableInClassList("ec-hidden", !card);
            if (!card && relation != null) relation.BringToFront();
        }

        public void Hide() => AddToClassList("ec-hidden");

        public void PositionAt(Vector2 panelPoint)
        {
            pointerOnPanel = panelPoint;
            var size = layout.size;
            if (!(size.x > 0f && size.y > 0f)) return;
            var r = parent.contentRect;
            Vector2 cursor = parent.WorldToLocal(panelPoint) - r.min;
            float x = cursor.x + 14f;
            if (x + size.x > r.width - 2f) x = cursor.x - size.x - 14f;
            float y = cursor.y - size.y - 6f;
            if (y < 2f) y = cursor.y + 16f;
            style.left = Mathf.Clamp(x, 2f, Mathf.Max(2f, r.width - size.x - 2f));
            style.top = Mathf.Clamp(y, 2f, Mathf.Max(2f, r.height - size.y - 2f));
        }
    }
}
