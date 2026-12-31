using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        sealed class ArmyChipSlot
        {
            public Pane Box;
            public VisualElement Flag, Health;
            public Label Glyph, Strength;
            public Action Click;
            public string Description;
        }

        sealed class BattleBadgeSlot
        {
            public Pane Box;
            public VisualElement Icon, Pointer;
            public Label Type, Title, Note;
            public Action Click;
        }

        readonly List<ArmyChipSlot> armyChips = new List<ArmyChipSlot>();
        readonly List<BattleBadgeSlot> battleBadges = new List<BattleBadgeSlot>();
        readonly List<Rect> battlePinRects = new List<Rect>();
        int armyChipCount, battleBadgeCount;
        VisualElement pinLayer;
        Pane hoverTip;
        VisualElement hoverFlag, hoverIcon, hoverHealth, hoverMorale;
        Label hoverName, hoverCount, hoverNote;
        bool hoverTipShownThisFrame;
        Vector2 hoverPoint;
        internal bool IsHoverTooltipVisible => Showing(hoverTip);

        void BuildHoverCard()
        {
            // Pin controls stay behind the report, even when new units appear.
            pinLayer = new VisualElement { name = "battle-pins", pickingMode = PickingMode.Ignore };
            pinLayer.style.position = Position.Absolute;
            pinLayer.style.left = pinLayer.style.right = pinLayer.style.top = pinLayer.style.bottom = 0f;
            ShellFont.Apply(pinLayer);
            Root.Add(pinLayer);

            hoverTip = BattlePane("rtsHoverHealthTooltip", 308f, 80f, ShellStyle.CardOn, false);
            hoverIcon = hoverTip.Picture(null, 10f, 8f, 28f, 28f);
            hoverFlag = Swatch(hoverTip, 44f, 16f, 12f, 10f, ShellColors.Neutral);
            hoverFlag.name = "field-hover-flag";
            hoverName = hoverTip.Text("", 62f, 8f, 128f, 24f, ShellColors.Gold, 15f);
            hoverCount = hoverTip.Text("", 190f, 8f, 106f, 24f, ShellColors.Text, 13f, TextAnchor.MiddleRight);
            hoverNote = hoverTip.Text("", 12f, 32f, 284f, 20f, ShellColors.Muted, 13f);
            hoverTip.Text("生命", 12f, 52f, 30f, 18f, ShellColors.Text, 12f);
            hoverTip.Text("士气", 160f, 52f, 30f, 18f, ShellColors.Text, 12f);
            hoverHealth = Gauge(hoverTip, 44f, 58f, 104f, 6f);
            hoverMorale = Gauge(hoverTip, 192f, 58f, 104f, 6f);
        }

        internal void BeginBattlePins()
        {
            armyChipCount = battleBadgeCount = 0;
            hoverTipShownThisFrame = false;
            battlePinRects.Clear();
            if (!battleHudInitialized) return;
            if (IsCk3BattlePanelVisible) battlePinRects.Add(reportBounds);
            if (IsBottomRtsConsoleVisible) battlePinRects.Add(commandBounds);
            if (OnScreen(newsPanel)) battlePinRects.Add(Root.WorldToLocal(newsPanel.worldBound));
            if (OnScreen(nationPanel)) battlePinRects.Add(Root.WorldToLocal(nationPanel.worldBound));
            if (OnScreen(miniPanel)) battlePinRects.Add(Root.WorldToLocal(miniPanel.worldBound));
        }

        // Keep a marker near its map anchor and choose the least obstructed
        // position in packed groups. No temporary arrays per regiment or tick.
        Rect PlaceBattlePin(float x, float y, float w, float h)
        {
            float farX = Mathf.Max(8f, Root.layout.width - w - 8f);
            float farY = Mathf.Max(BattleTop, Root.layout.height - h - 156f);
            Rect best = default;
            float score = float.PositiveInfinity;
            for (int i = 0; i < 15; i++)
            {
                int lane = i / 5, row = i % 5;
                float dx = lane == 0 ? 0 : (lane == 1 ? -1 : 1) * (w + 4f);
                float dy = ((row + 1) / 2) * (row % 2 == 0 ? h + 4f : -h - 4f);
                var r = new Rect(Mathf.Clamp(x + dx, 8f, farX), Mathf.Clamp(y + dy, BattleTop, farY), w, h);
                float overlap = 0f;
                foreach (var other in battlePinRects)
                {
                    if (!r.Overlaps(other)) continue;
                    overlap += (Mathf.Min(r.xMax, other.xMax) - Mathf.Max(r.x, other.x)) *
                        (Mathf.Min(r.yMax, other.yMax) - Mathf.Max(r.y, other.y));
                }
                if (overlap < score) { score = overlap; best = r; }
                if (score == 0f) break;
            }
            battlePinRects.Add(best);
            return best;
        }

        internal void EndBattlePins()
        {
            for (int i = armyChipCount; i < armyChips.Count; i++)
            {
                armyChips[i].Click = null;
                Visible(armyChips[i].Box.Root, false);
            }
            for (int i = battleBadgeCount; i < battleBadges.Count; i++)
            {
                battleBadges[i].Click = null;
                Visible(battleBadges[i].Box.Root, false);
            }
            if (hoverTip != null)
            {
                Visible(hoverTip.Root, hoverTipShownThisFrame && !IsCityWindowVisible);
                if (Showing(hoverTip)) PlaceHover();
            }
            if (IsCityWindowVisible && wbBackdrop.parent == Root && Root[Root.childCount - 1] != wbBackdrop)
                wbBackdrop.BringToFront();
        }

        void PlaceHover()
        {
            float w = Root.layout.width, h = Root.layout.height, x = Mathf.Clamp(hoverPoint.x - hoverTip.W * .5f, 8f, Mathf.Max(8f, w - hoverTip.W - 8f));
            float low = BattleTop, high = h - 12f;
            bool Across(Rect r) => x + hoverTip.W > r.xMin && x < r.xMax;
            if (bannerBounds.height > 0f && Across(bannerBounds)) low = bannerBounds.yMax + 8f;
            if (planBounds.height > 0f && Across(planBounds)) high = planBounds.y - 8f;
            if (commandBounds.height > 0f && Across(commandBounds)) high = Mathf.Min(high, commandBounds.y - 8f);
            if (IsCk3BattlePanelVisible && Across(reportBounds)) x = Mathf.Max(8f, reportBounds.x - hoverTip.W - 8f);
            float y = Mathf.Clamp(hoverPoint.y - hoverTip.H - 12f, low, Mathf.Max(low, high - hoverTip.H));
            void Clear(VisualElement panel)
            {
                if (!OnScreen(panel)) return;
                var r = Root.WorldToLocal(panel.worldBound);
                if (!new Rect(x, y, hoverTip.W, hoverTip.H).Overlaps(r)) return;
                x = Mathf.Clamp(r.center.x < w * .5f ? r.xMax + 8f : r.x - hoverTip.W - 8f, 8f, Mathf.Max(8f, w - hoverTip.W - 8f));
            }
            Clear(newsPanel);
            Clear(nationPanel);
            Clear(miniPanel);
            PlaceBattle(hoverTip, x, y, 1f);
        }

        internal void PinHoverHealthTooltip(string title, int currentHp, int maxHp, float hpRatio, float moraleRatio,
            uint teamRgb, Vector2 screen, RtsArmType arm = RtsArmType.Infantry, EeDomain domain = EeDomain.Land)
        {
            EnsureBattleHud();
            if (Root.panel == null) return;
            hoverPoint = Local(screen);
            hoverFlag.style.backgroundColor = (Color)Team(teamRgb);
            hoverIcon.style.backgroundImage = new StyleBackground(BattleArtAtlas.ArmIcon(arm, domain));
            int split = title?.IndexOf(" · ", StringComparison.Ordinal) ?? -1;
            hoverName.text = split > 0 ? title.Substring(0, split) : title;
            hoverNote.text = split > 0 ? title.Substring(split + 3) : RtsUnit.ArmLabel(arm);
            hoverCount.text = $"{currentHp:N0}/{maxHp:N0}";
            Level(hoverHealth, hpRatio, ReadinessInk(hpRatio));
            Level(hoverMorale, moraleRatio, moraleRatio < .3f ? ShellColors.Red : ShellColors.Cyan);
            hoverTipShownThisFrame = true;
        }

        internal void PinArmyCompactChip(long corpsId, string armGlyph, int strength, uint realmRgb, bool selected,
            Vector2 screen, Action onClick, RtsArmType arm = RtsArmType.Infantry, float hpRatio = 1f, bool fleet = false)
        {
            EnsureBattleHud();
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float w = 100f, h = 36f;
            var placed = PlaceBattlePin(pos.x - w / 2f, pos.y - h - 8f, w, h);
            int index = armyChipCount++;
            if (index == armyChips.Count)
            {
                var slot = new ArmyChipSlot();
                var box = slot.Box = Pane.Create(pinLayer, 0f, 0f, w, h);
                slot.Flag = Swatch(box, 8f, 10f, 10f, 8f, ShellColors.Neutral);
                slot.Glyph = box.Text("", 22f, 4f, 20f, 20f, ShellColors.Gold, 14f);
                slot.Strength = box.Text("", 42f, 4f, w - 50f, 20f, ShellColors.Text, 14f, TextAnchor.MiddleRight);
                slot.Health = Gauge(box, 8f, 24f, w - 16f, 4f);
                box.Root.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.Root.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); if (e.button == 0) slot.Click?.Invoke(); });
                ShellTip.Attach(box.Root, () => (slot.Description, slot.Click == null ? null : "点选查看部队编制"));
                armyChips.Add(slot);
            }
            var s = armyChips[index];
            s.Click = onClick;
            s.Box.Root.pickingMode = onClick == null ? PickingMode.Ignore : PickingMode.Position;
            s.Box.Root.EnableInClassList("ec-click", onClick != null);
            s.Box.Style(selected ? ShellStyle.CellOn : ShellStyle.Cell);
            s.Flag.style.backgroundColor = (Color)Team(realmRgb);
            s.Glyph.text = fleet ? "舰" : armGlyph;
            s.Strength.text = Arc.Count(strength);
            s.Description = (fleet ? armGlyph : RtsUnit.ArmLabel(arm)) + $" · {strength:N0} 人";
            Level(s.Health, hpRatio, ReadinessInk(hpRatio));
            s.Box.Root.style.left = Mathf.Round(placed.x);
            s.Box.Root.style.top = Mathf.Round(placed.y);
            Visible(s.Box.Root, true);
        }

        internal void PinBattleBadge(string title, string sub, bool isSiege, Vector2 screen, Action onClick,
            EeBattleTheater theater = EeBattleTheater.Land)
        {
            EnsureBattleHud();
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float w = 268f, h = 60f;
            var placed = PlaceBattlePin(pos.x - w / 2f, pos.y + 36f, w, h);
            int index = battleBadgeCount++;
            if (index == battleBadges.Count)
            {
                var slot = new BattleBadgeSlot();
                var box = slot.Box = Pane.Create(pinLayer, 0f, 0f, w, h).Style(ShellStyle.CardOn);
                slot.Pointer = box.Sub(0f, -6f, 12f, 8f).Root;
                var pointer = new ShellPaint(slot.Pointer);
                for (int i = 0; i < 3; i++) pointer.Add(new Rect(4f - 2f * i, 2f * i, 4f + 4f * i, 2f), ShellColors.Brass);
                slot.Icon = box.Picture(null, 10f, 6f, 28f, 28f);
                slot.Type = box.Text("", 4f, 32f, 44f, 20f, ShellColors.Gold, 12f, TextAnchor.MiddleCenter);
                slot.Title = box.Text("", 52f, 6f, w - 64f, 24f, ShellColors.Text, 14f);
                slot.Note = box.Text("", 52f, 30f, w - 64f, 22f, ShellColors.Orange, 13f);
                var hit = box.Hit(0f, 0f, w, h, () => slot.Click?.Invoke());
                hit.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                ShellTip.Attach(hit, () => (slot.Title.text, slot.Note.text));
                battleBadges.Add(slot);
            }
            var badge = battleBadges[index];
            badge.Click = onClick;
            badge.Pointer.style.left = Mathf.Round(Mathf.Clamp(pos.x - placed.x - 6f, 16f, w - 28f));
            badge.Icon.style.backgroundImage = new StyleBackground(ShellArt.Icon(isSiege ? "tower" : BattleArtAtlas.TheaterIcon(theater)));
            badge.Type.text = isSiege ? "攻城" : BattleArtAtlas.TheaterName(theater);
            badge.Title.text = title;
            badge.Note.text = sub;
            badge.Box.Root.style.left = Mathf.Round(placed.x);
            badge.Box.Root.style.top = Mathf.Round(placed.y);
            Visible(badge.Box.Root, true);
        }
    }
}
