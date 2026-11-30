using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    internal sealed class MapHoverTooltip : VisualElement
    {
        readonly Label countryName, relation;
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
            countryName.text = name;
            if (relation != null) relation.text = role;
            RemoveFromClassList("ec-hidden");
        }

        public void Hide() => AddToClassList("ec-hidden");

        public void PositionAt(Vector2 panelPoint)
        {
            pointerOnPanel = panelPoint;
            var size = layout.size;
            if (!(size.x > 0f && size.y > 0f)) return;
            var r = parent.contentRect;
            Vector2 cursor = parent.WorldToLocal(panelPoint) - r.min;
            float x = cursor.x + 10f;
            if (x + size.x > r.width - 2f) x = cursor.x - size.x - 10f;
            float y = cursor.y - size.y - 4f;
            if (y < 2f) y = cursor.y + 8f;
            style.left = Mathf.Clamp(x, 2f, Mathf.Max(2f, r.width - size.x - 2f));
            style.top = Mathf.Clamp(y, 2f, Mathf.Max(2f, r.height - size.y - 2f));
        }
    }
}
