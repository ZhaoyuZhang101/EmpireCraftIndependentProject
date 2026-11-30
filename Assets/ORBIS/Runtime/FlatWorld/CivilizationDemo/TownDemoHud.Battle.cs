using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// Lacquer ("漆器朱") CK3 Grand Map Army Tokens + Battle Badges + Real-Time Total War RTS Battlefield HUD:
    ///   - CK3 Army Banner Tokens (兵牌) with realm color stripe, arm glyph, troop count, HP & Morale dual mini-bars
    ///   - Clickable Map Battle/Siege Badges that seamlessly zoom into live 3D real-time battles
    ///   - Overhead RTS Unit Status Bars (HP, Morale, Reload progress bar, live Action state) for Siege & Field Battles
    ///   - Total War Top Balance-of-Power Bar & Bottom-Right RTS Unit Inspector + Tactical Orders (全军突围 / 冲锋 / 包抄 / 集火炮兵)
    /// </summary>
    internal sealed partial class TownDemoHud
    {
        sealed class ArmyTokenSlot
        {
            public VisualElement Box, Stripe, HpFill, MoraleFill;
            public Label ArmGlyph, Strength, RealmTask;
            public Action OnClick;
        }

        sealed class BattleBadgeSlot
        {
            public VisualElement Box, Tail;
            public Label Tag, Title, Sub;
            public Action OnClick;
        }

        sealed class RtsUnitBarSlot
        {
            public VisualElement Box, Stripe, HpFill, MoraleFill, ReloadTrack, ReloadFill;
            public Label Title, State;
            public Action OnClick;
        }

        readonly List<ArmyTokenSlot> armyTokens = new List<ArmyTokenSlot>();
        readonly List<BattleBadgeSlot> battleBadges = new List<BattleBadgeSlot>();
        readonly List<RtsUnitBarSlot> rtsBars = new List<RtsUnitBarSlot>();
        readonly List<Rect> battlePinRects = new List<Rect>();
        int armyTokenCount, battleBadgeCount, rtsBarCount;

        // Top Total-War Battle Banner & Bottom-Right RTS Unit Inspector + Orders
        VisualElement battleBanner, battleBarA, battleBarB;
        Label battleTitle, battleLeftLbl, battleRightLbl, battleTicker;
        Button battleExitBtn;
        VisualElement rtsCard, rtsOrdersRow, rtsHpFill, rtsMorFill, rtsReloadTrack, rtsReloadFill;
        Label rtsName, rtsMeta, rtsStats, rtsCombatLine, rtsStateTag;
        Action onExitBattleCallback;
        Action<RtsTacticalOrder> onBattleOrderCallback;
        Action onSortieOrderCallback, onRecallOrderCallback;
        bool battleHudInitialized;
        bool lastOrdersWereSiege;
        bool battleOrdersBuilt;

        void EnsureBattleHud()
        {
            if (battleHudInitialized) return;
            battleHudInitialized = true;

            // 1. Top-Center Total War Balance-of-Power Banner (cleanly below top toolbar!)
            battleBanner = new VisualElement { name = "rtsBattleBanner", pickingMode = PickingMode.Position };
            battleBanner.style.position = Position.Absolute;
            battleBanner.style.top = 66;
            battleBanner.style.left = Length.Percent(50);
            battleBanner.style.marginLeft = -245;
            battleBanner.style.width = 490;
            battleBanner.style.backgroundColor = (Color)new Color32(28, 21, 17, 240);
            battleBanner.style.borderTopWidth = 2;
            battleBanner.style.borderBottomWidth = 2;
            battleBanner.style.borderLeftWidth = 2;
            battleBanner.style.borderRightWidth = 2;
            battleBanner.style.borderTopColor = (Color)new Color32(212, 168, 76, 255);
            battleBanner.style.borderBottomColor = (Color)new Color32(154, 62, 48, 255);
            battleBanner.style.borderLeftColor = (Color)new Color32(154, 62, 48, 255);
            battleBanner.style.borderRightColor = (Color)new Color32(154, 62, 48, 255);
            battleBanner.style.paddingLeft = 10;
            battleBanner.style.paddingRight = 10;
            battleBanner.style.paddingTop = 6;
            battleBanner.style.paddingBottom = 6;
            battleBanner.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());

            var topRow = new VisualElement();
            topRow.style.flexDirection = FlexDirection.Row;
            topRow.style.justifyContent = Justify.SpaceBetween;
            topRow.style.alignItems = Align.Center;
            topRow.style.marginBottom = 4;

            battleTitle = new Label("实时战场交锋");
            battleTitle.style.fontSize = 12;
            battleTitle.style.color = (Color)new Color32(246, 212, 128, 255);
            topRow.Add(battleTitle);

            battleExitBtn = new Button(() => onExitBattleCallback?.Invoke()) { text = "返回大地图" };
            battleExitBtn.AddToClassList("town-action");
            battleExitBtn.style.fontSize = 10;
            battleExitBtn.style.paddingLeft = 6;
            battleExitBtn.style.paddingRight = 6;
            battleExitBtn.style.paddingTop = 2;
            battleExitBtn.style.paddingBottom = 2;
            topRow.Add(battleExitBtn);
            battleBanner.Add(topRow);

            var sideRow = new VisualElement();
            sideRow.style.flexDirection = FlexDirection.Row;
            sideRow.style.justifyContent = Justify.SpaceBetween;
            sideRow.style.marginBottom = 3;
            battleLeftLbl = new Label("");
            battleLeftLbl.style.fontSize = 11;
            battleLeftLbl.style.color = (Color)new Color32(246, 237, 218, 255);
            battleRightLbl = new Label("");
            battleRightLbl.style.fontSize = 11;
            battleRightLbl.style.color = (Color)new Color32(246, 237, 218, 255);
            sideRow.Add(battleLeftLbl);
            sideRow.Add(battleRightLbl);
            battleBanner.Add(sideRow);

            var barTrack = new VisualElement();
            barTrack.style.flexDirection = FlexDirection.Row;
            barTrack.style.height = 8;
            barTrack.style.backgroundColor = (Color)new Color32(16, 12, 10, 255);
            barTrack.style.borderTopWidth = 1;
            barTrack.style.borderBottomWidth = 1;
            barTrack.style.borderTopColor = (Color)new Color32(94, 76, 62, 255);
            barTrack.style.borderBottomColor = (Color)new Color32(94, 76, 62, 255);
            barTrack.style.marginBottom = 4;
            battleBarA = new VisualElement();
            battleBarA.style.height = Length.Percent(100);
            battleBarA.style.width = Length.Percent(50);
            battleBarB = new VisualElement();
            battleBarB.style.height = Length.Percent(100);
            battleBarB.style.width = Length.Percent(50);
            barTrack.Add(battleBarA);
            barTrack.Add(battleBarB);
            battleBanner.Add(barTrack);

            battleTicker = new Label("");
            battleTicker.style.fontSize = 10;
            battleTicker.style.color = (Color)new Color32(218, 198, 166, 255);
            battleBanner.Add(battleTicker);
            Visible(battleBanner, false);
            Root.Add(battleBanner);

            // 2. Top-Right RTS Unit Inspector & Tactical Command Card (leaves entire center/south 3D battlefield unobstructed!)
            rtsCard = new VisualElement { name = "rtsUnitInspector", pickingMode = PickingMode.Position };
            rtsCard.style.position = Position.Absolute;
            rtsCard.style.top = 66;
            rtsCard.style.right = 14;
            rtsCard.style.width = 336;
            rtsCard.style.backgroundColor = (Color)new Color32(26, 20, 16, 242);
            rtsCard.style.borderTopWidth = 2;
            rtsCard.style.borderBottomWidth = 2;
            rtsCard.style.borderLeftWidth = 4;
            rtsCard.style.borderRightWidth = 2;
            rtsCard.style.borderTopColor = (Color)new Color32(212, 168, 76, 255);
            rtsCard.style.borderBottomColor = (Color)new Color32(94, 76, 62, 255);
            rtsCard.style.borderRightColor = (Color)new Color32(94, 76, 62, 255);
            rtsCard.style.borderLeftColor = (Color)new Color32(204, 82, 66, 255);
            rtsCard.style.paddingLeft = 10;
            rtsCard.style.paddingRight = 10;
            rtsCard.style.paddingTop = 7;
            rtsCard.style.paddingBottom = 7;
            rtsCard.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());

            var head = new VisualElement();
            head.style.flexDirection = FlexDirection.Row;
            head.style.justifyContent = Justify.SpaceBetween;
            head.style.alignItems = Align.Center;
            head.style.marginBottom = 4;
            rtsName = new Label("");
            rtsName.style.fontSize = 12;
            rtsName.style.color = (Color)new Color32(246, 212, 128, 255);
            rtsStateTag = new Label("");
            rtsStateTag.style.fontSize = 10;
            rtsStateTag.style.color = (Color)new Color32(246, 237, 218, 255);
            rtsStateTag.style.backgroundColor = (Color)new Color32(138, 52, 40, 255);
            rtsStateTag.style.paddingLeft = 5;
            rtsStateTag.style.paddingRight = 5;
            rtsStateTag.style.paddingTop = 1;
            rtsStateTag.style.paddingBottom = 1;
            head.Add(rtsName);
            head.Add(rtsStateTag);
            rtsCard.Add(head);

            rtsMeta = new Label("");
            rtsMeta.style.fontSize = 10;
            rtsMeta.style.color = (Color)new Color32(198, 184, 164, 255);
            rtsMeta.style.marginBottom = 4;
            rtsCard.Add(rtsMeta);

            // Dual HP + Morale + Reload Bars inside RTS Inspector
            var barsRow = new VisualElement();
            barsRow.style.flexDirection = FlexDirection.Row;
            barsRow.style.marginBottom = 4;
            barsRow.Add(MakeStatBar("血量", new Color32(92, 178, 102, 255), out rtsHpFill));
            barsRow.Add(MakeStatBar("士气", new Color32(92, 152, 216, 255), out rtsMorFill));
            rtsReloadTrack = MakeStatBar("装填", new Color32(228, 176, 66, 255), out rtsReloadFill);
            barsRow.Add(rtsReloadTrack);
            rtsCard.Add(barsRow);

            rtsStats = new Label("");
            rtsStats.style.fontSize = 11;
            rtsStats.style.color = (Color)new Color32(242, 232, 212, 255);
            rtsStats.style.whiteSpace = WhiteSpace.Normal;
            rtsStats.style.marginBottom = 2;
            rtsCard.Add(rtsStats);

            rtsCombatLine = new Label("");
            rtsCombatLine.style.fontSize = 10;
            rtsCombatLine.style.color = (Color)new Color32(194, 178, 156, 255);
            rtsCombatLine.style.whiteSpace = WhiteSpace.Normal;
            rtsCombatLine.style.marginBottom = 5;
            rtsCard.Add(rtsCombatLine);

            rtsOrdersRow = new VisualElement();
            rtsOrdersRow.style.flexDirection = FlexDirection.Row;
            rtsOrdersRow.style.flexWrap = Wrap.Wrap;
            rtsCard.Add(rtsOrdersRow);

            Visible(rtsCard, false);
            Root.Add(rtsCard);
        }

        static VisualElement MakeStatBar(string title, Color32 fillCol, out VisualElement fill)
        {
            var col = new VisualElement();
            col.style.flexGrow = 1;
            col.style.marginRight = 6;
            var lbl = new Label(title);
            lbl.style.fontSize = 9;
            lbl.style.color = (Color)new Color32(186, 172, 152, 255);
            lbl.style.marginBottom = 1;
            var track = new VisualElement();
            track.style.height = 6;
            track.style.backgroundColor = (Color)new Color32(16, 12, 10, 255);
            fill = new VisualElement();
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(100);
            fill.style.backgroundColor = (Color)fillCol;
            track.Add(fill);
            col.Add(lbl);
            col.Add(track);
            return col;
        }

        internal void BeginBattlePins()
        {
            armyTokenCount = battleBadgeCount = rtsBarCount = 0;
            battlePinRects.Clear();
        }

        Rect PlaceNonOverlappingPin(float desiredLeft, float desiredTop, float w, float h, float minTop, float maxRightMargin)
        {
            float maxLeft = Mathf.Max(8f, Root.layout.width - w - maxRightMargin);
            float maxTop = Mathf.Max(minTop, Root.layout.height - h - 14f);
            float lx = Mathf.Clamp(desiredLeft, 8f, maxLeft);
            float ty = Mathf.Clamp(desiredTop, minTop, maxTop);
            var candidate = new Rect(lx, ty, w, h);

            // Try clean vertical/horizontal nudges if colliding with an earlier pin so ZERO cards stack!
            float[] dx = { 0f, 0f, 0f, -w * 0.65f, w * 0.65f, 0f, -w * 0.9f, w * 0.9f };
            float[] dy = { 0f, -(h + 6f), (h + 6f), 0f, 0f, -2f * (h + 6f), -(h + 6f), -(h + 6f) };
            for (int attempt = 0; attempt < dx.Length; attempt++)
            {
                var r = new Rect(
                    Mathf.Clamp(lx + dx[attempt], 8f, maxLeft),
                    Mathf.Clamp(ty + dy[attempt], minTop, maxTop), w, h);
                bool hit = false;
                for (int i = 0; i < battlePinRects.Count; i++)
                {
                    if (battlePinRects[i].Overlaps(r)) { hit = true; break; }
                }
                if (!hit) { candidate = r; break; }
            }
            battlePinRects.Add(candidate);
            return candidate;
        }

        internal void EndBattlePins()
        {
            for (int i = armyTokenCount; i < armyTokens.Count; i++) Visible(armyTokens[i].Box, false);
            for (int i = battleBadgeCount; i < battleBadges.Count; i++) Visible(battleBadges[i].Box, false);
            for (int i = rtsBarCount; i < rtsBars.Count; i++) Visible(rtsBars[i].Box, false);
        }

        /// <summary>CK3-style grand map army banner token (兵牌) with troop strength, arm glyph, task, and HP/Morale bars.</summary>
        internal void PinArmyToken(long corpsId, string realm, string armGlyph, int strength, string task,
            float hpRatio, float moraleRatio, uint realmRgb, bool selected, Vector2 screen, Action onClick)
        {
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float width = 128f, height = 38f;
            var placed = PlaceNonOverlappingPin(pos.x - width * 0.5f, pos.y - height - 12f, width, height, 66f, 12f);
            float left = placed.x, top = placed.y;

            int idx = armyTokenCount++;
            if (idx == armyTokens.Count)
            {
                var box = new VisualElement { pickingMode = PickingMode.Position };
                box.style.position = Position.Absolute;
                box.style.width = width;
                box.style.flexDirection = FlexDirection.Row;
                box.style.backgroundColor = (Color)new Color32(28, 21, 17, 238);
                box.style.borderTopWidth = 2;
                box.style.borderBottomWidth = 2;
                box.style.borderLeftWidth = 1;
                box.style.borderRightWidth = 2;

                var stripe = new VisualElement { pickingMode = PickingMode.Ignore };
                stripe.style.width = 5;
                box.Add(stripe);

                var inner = new VisualElement { pickingMode = PickingMode.Ignore };
                inner.style.flexGrow = 1;
                inner.style.paddingLeft = 5;
                inner.style.paddingRight = 5;
                inner.style.paddingTop = 3;
                inner.style.paddingBottom = 3;

                var r1 = new VisualElement { pickingMode = PickingMode.Ignore };
                r1.style.flexDirection = FlexDirection.Row;
                r1.style.alignItems = Align.Center;
                r1.style.justifyContent = Justify.SpaceBetween;

                var glyph = new Label("步") { pickingMode = PickingMode.Ignore };
                glyph.style.fontSize = 10;
                glyph.style.color = (Color)new Color32(246, 212, 128, 255);
                glyph.style.backgroundColor = (Color)new Color32(58, 34, 28, 255);
                glyph.style.paddingLeft = 3;
                glyph.style.paddingRight = 3;
                glyph.style.marginRight = 4;

                var str = new Label("") { pickingMode = PickingMode.Ignore };
                str.style.fontSize = 11;
                str.style.color = (Color)new Color32(248, 240, 224, 255);

                var rt = new Label("") { pickingMode = PickingMode.Ignore };
                rt.style.fontSize = 9;
                rt.style.color = (Color)new Color32(208, 192, 168, 255);
                rt.style.overflow = Overflow.Hidden;
                rt.style.whiteSpace = WhiteSpace.NoWrap;
                rt.style.textOverflow = TextOverflow.Ellipsis;
                rt.style.flexShrink = 1;

                var leftGrp = new VisualElement { pickingMode = PickingMode.Ignore };
                leftGrp.style.flexDirection = FlexDirection.Row;
                leftGrp.style.alignItems = Align.Center;
                leftGrp.Add(glyph);
                leftGrp.Add(str);
                r1.Add(leftGrp);
                r1.Add(rt);
                inner.Add(r1);

                // Dual RTS HP + Morale mini-bars right on the CK3 token!
                var hpTrack = new VisualElement { pickingMode = PickingMode.Ignore };
                hpTrack.style.height = 4;
                hpTrack.style.marginTop = 3;
                hpTrack.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
                var hpFill = new VisualElement { pickingMode = PickingMode.Ignore };
                hpFill.style.height = Length.Percent(100);
                hpTrack.Add(hpFill);
                inner.Add(hpTrack);

                var morTrack = new VisualElement { pickingMode = PickingMode.Ignore };
                morTrack.style.height = 3;
                morTrack.style.marginTop = 2;
                morTrack.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
                var morFill = new VisualElement { pickingMode = PickingMode.Ignore };
                morFill.style.height = Length.Percent(100);
                morFill.style.backgroundColor = (Color)new Color32(94, 156, 218, 255);
                morTrack.Add(morFill);
                inner.Add(morTrack);

                box.Add(inner);

                var slot = new ArmyTokenSlot { Box = box, Stripe = stripe, ArmGlyph = glyph, Strength = str, RealmTask = rt, HpFill = hpFill, MoraleFill = morFill };
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); slot.OnClick?.Invoke(); });
                Root.Add(box);
                armyTokens.Add(slot);
            }

            var s = armyTokens[idx];
            s.OnClick = onClick;
            Color teamCol = RgbColor(realmRgb);
            Color border = selected ? (Color)new Color32(246, 206, 92, 255) : (Color)new Color32(138, 108, 76, 255);
            s.Box.style.borderTopColor = border;
            s.Box.style.borderBottomColor = border;
            s.Box.style.borderRightColor = border;
            s.Box.style.borderLeftColor = teamCol;
            s.Stripe.style.backgroundColor = teamCol;
            s.ArmGlyph.text = armGlyph;
            s.Strength.text = strength.ToString("N0");
            s.RealmTask.text = $"{realm}·{task}";
            s.HpFill.style.width = Length.Percent(Mathf.Clamp01(hpRatio) * 100f);
            s.HpFill.style.backgroundColor = HpBarColor(hpRatio);
            s.MoraleFill.style.width = Length.Percent(Mathf.Clamp01(moraleRatio) * 100f);
            s.Box.style.left = Mathf.Round(left);
            s.Box.style.top = Mathf.Round(top);
            s.Box.tooltip = $"{realm}军团（{strength:N0}人 · {task}）— 点击查看军团RTS属性";
            Visible(s.Box, true);
        }

        /// <summary>Clickable CK3 crossed-swords Battle / Siege badge on the world map.</summary>
        internal void PinBattleBadge(string title, string sub, bool isSiege, Vector2 screen, Action onClick)
        {
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float width = 216f, height = 44f;
            var placed = PlaceNonOverlappingPin(pos.x - width * 0.5f, pos.y + 18f, width, height, 66f, 12f);
            float left = placed.x, top = placed.y;

            int idx = battleBadgeCount++;
            if (idx == battleBadges.Count)
            {
                var box = new VisualElement { pickingMode = PickingMode.Position };
                box.style.position = Position.Absolute;
                box.style.width = width;
                box.style.overflow = Overflow.Visible;
                box.style.backgroundColor = (Color)new Color32(36, 18, 16, 244);
                box.style.borderTopWidth = 2;
                box.style.borderBottomWidth = 2;
                box.style.borderLeftWidth = 4;
                box.style.borderRightWidth = 2;
                box.style.paddingLeft = 7;
                box.style.paddingRight = 7;
                box.style.paddingTop = 4;
                box.style.paddingBottom = 4;

                var r1 = new VisualElement { pickingMode = PickingMode.Ignore };
                r1.style.flexDirection = FlexDirection.Row;
                r1.style.alignItems = Align.Center;
                r1.style.marginBottom = 2;

                var tag = new Label("") { pickingMode = PickingMode.Ignore };
                tag.style.fontSize = 10;
                tag.style.color = (Color)new Color32(252, 244, 226, 255);
                tag.style.paddingLeft = 4;
                tag.style.paddingRight = 4;
                tag.style.marginRight = 5;

                var ttl = new Label("") { pickingMode = PickingMode.Ignore };
                ttl.style.fontSize = 11;
                ttl.style.color = (Color)new Color32(250, 218, 128, 255);
                ttl.style.overflow = Overflow.Hidden;
                ttl.style.whiteSpace = WhiteSpace.NoWrap;
                ttl.style.textOverflow = TextOverflow.Ellipsis;
                ttl.style.flexShrink = 1;
                r1.Add(tag); r1.Add(ttl);
                box.Add(r1);

                var subLbl = new Label("") { pickingMode = PickingMode.Ignore };
                subLbl.style.fontSize = 10;
                subLbl.style.color = (Color)new Color32(226, 206, 184, 255);
                subLbl.style.overflow = Overflow.Hidden;
                subLbl.style.whiteSpace = WhiteSpace.NoWrap;
                subLbl.style.textOverflow = TextOverflow.Ellipsis;
                box.Add(subLbl);

                var tail = new VisualElement { pickingMode = PickingMode.Ignore };
                tail.style.position = Position.Absolute;
                tail.style.width = 8;
                tail.style.height = 8;
                tail.style.top = -5;
                box.Add(tail);

                var slot = new BattleBadgeSlot { Box = box, Tail = tail, Tag = tag, Title = ttl, Sub = subLbl };
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); slot.OnClick?.Invoke(); });
                Root.Add(box);
                battleBadges.Add(slot);
            }

            var b = battleBadges[idx];
            b.OnClick = onClick;
            Color accent = isSiege ? (Color)new Color32(232, 146, 56, 255) : (Color)new Color32(224, 78, 62, 255);
            b.Box.style.borderTopColor = accent;
            b.Box.style.borderBottomColor = accent;
            b.Box.style.borderRightColor = accent;
            b.Box.style.borderLeftColor = accent;
            b.Tail.style.backgroundColor = accent;
            b.Tail.style.left = Mathf.Round(Mathf.Clamp(pos.x - left - 4f, 16f, width - 24f));
            b.Tag.style.backgroundColor = isSiege ? (Color)new Color32(168, 86, 32, 255) : (Color)new Color32(174, 42, 36, 255);
            b.Tag.text = isSiege ? "攻城" : "野战";
            b.Title.text = title;
            b.Sub.text = sub;
            b.Box.style.left = Mathf.Round(left);
            b.Box.style.top = Mathf.Round(top);
            Visible(b.Box, true);
        }

        /// <summary>Overhead RTS Unit Status Bar (HP + Morale + Reload + Live State) in close-up Siege & Field Battles.</summary>
        internal void PinRtsUnitBar(RtsUnit unit, bool selected, bool showReload, Vector2 screen, Action onClick)
        {
            if (Root.panel == null || unit == null) return;
            var pos = Local(screen);
            const float width = 126f;
            float height = showReload ? 54f : 46f;
            var placed = PlaceNonOverlappingPin(pos.x - width * 0.5f, pos.y - height - 8f, width, height, 156f, 360f);
            float left = placed.x, top = placed.y;

            int idx = rtsBarCount++;
            if (idx == rtsBars.Count)
            {
                var box = new VisualElement { pickingMode = PickingMode.Position };
                box.style.position = Position.Absolute;
                box.style.width = width;
                box.style.flexDirection = FlexDirection.Row;
                box.style.backgroundColor = (Color)new Color32(24, 18, 15, 236);
                box.style.borderTopWidth = 1;
                box.style.borderBottomWidth = 2;
                box.style.borderLeftWidth = 1;
                box.style.borderRightWidth = 1;

                var stripe = new VisualElement { pickingMode = PickingMode.Ignore };
                stripe.style.width = 4;
                box.Add(stripe);

                var body = new VisualElement { pickingMode = PickingMode.Ignore };
                body.style.flexGrow = 1;
                body.style.paddingLeft = 5;
                body.style.paddingRight = 5;
                body.style.paddingTop = 2;
                body.style.paddingBottom = 3;

                var ttl = new Label("") { pickingMode = PickingMode.Ignore };
                ttl.style.fontSize = 10;
                ttl.style.color = (Color)new Color32(248, 238, 218, 255);
                ttl.style.overflow = Overflow.Hidden;
                ttl.style.whiteSpace = WhiteSpace.NoWrap;
                ttl.style.textOverflow = TextOverflow.Ellipsis;
                body.Add(ttl);

                var hpT = new VisualElement { pickingMode = PickingMode.Ignore };
                hpT.style.height = 4; hpT.style.marginTop = 2;
                hpT.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
                var hpF = new VisualElement { pickingMode = PickingMode.Ignore };
                hpF.style.height = Length.Percent(100);
                hpT.Add(hpF);
                body.Add(hpT);

                var morT = new VisualElement { pickingMode = PickingMode.Ignore };
                morT.style.height = 3; morT.style.marginTop = 2;
                morT.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
                var morF = new VisualElement { pickingMode = PickingMode.Ignore };
                morF.style.height = Length.Percent(100);
                morF.style.backgroundColor = (Color)new Color32(94, 156, 218, 255);
                morT.Add(morF);
                body.Add(morT);

                var relT = new VisualElement { pickingMode = PickingMode.Ignore };
                relT.style.height = 3; relT.style.marginTop = 2;
                relT.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
                var relF = new VisualElement { pickingMode = PickingMode.Ignore };
                relF.style.height = Length.Percent(100);
                relF.style.backgroundColor = (Color)new Color32(238, 184, 64, 255);
                relT.Add(relF);
                body.Add(relT);

                var st = new Label("") { pickingMode = PickingMode.Ignore };
                st.style.fontSize = 9;
                st.style.marginTop = 2;
                st.style.color = (Color)new Color32(236, 204, 126, 255);
                body.Add(st);

                box.Add(body);

                var slot = new RtsUnitBarSlot
                {
                    Box = box, Stripe = stripe, Title = ttl, State = st,
                    HpFill = hpF, MoraleFill = morF, ReloadTrack = relT, ReloadFill = relF
                };
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); slot.OnClick?.Invoke(); });
                Root.Add(box);
                rtsBars.Add(slot);
            }

            var bar = rtsBars[idx];
            bar.OnClick = onClick;
            Color teamCol = RgbColor(unit.TeamRgb);
            Color border = selected ? (Color)new Color32(246, 208, 92, 255) : (Color)new Color32(104, 84, 66, 255);
            bar.Box.style.borderTopColor = border;
            bar.Box.style.borderBottomColor = border;
            bar.Box.style.borderRightColor = border;
            bar.Box.style.borderLeftColor = teamCol;
            bar.Stripe.style.backgroundColor = teamCol;
            bar.Title.text = $"[{RtsUnit.ArmShortGlyph(unit.Arm)}] {unit.Name} ({unit.SoldiersAlive})";
            bar.HpFill.style.width = Length.Percent(unit.HpRatio * 100f);
            bar.HpFill.style.backgroundColor = HpBarColor(unit.HpRatio);
            bar.MoraleFill.style.width = Length.Percent(unit.MoraleRatio * 100f);
            bar.MoraleFill.style.backgroundColor = unit.Action == RtsUnitAction.Routing
                ? (Color)new Color32(224, 72, 62, 255) : (Color)new Color32(94, 156, 218, 255);
            Visible(bar.ReloadTrack, showReload);
            if (showReload) bar.ReloadFill.style.width = Length.Percent(unit.ReloadProgress * 100f);
            bar.State.text = $"{RtsUnit.ActionLabel(unit.Action, unit.ReloadProgress)} · 血 {(int)unit.Hp}/{(int)unit.MaxHp}";
            bar.Box.style.left = Mathf.Round(left);
            bar.Box.style.top = Mathf.Round(top);
            Visible(bar.Box, true);
        }

        internal void UpdateFieldBattleHud(TownBattlefieldView battle, Action onExit)
        {
            EnsureBattleHud();
            if (battle == null)
            {
                Visible(battleBanner, false);
                Visible(rtsCard, false);
                return;
            }
            onExitBattleCallback = onExit;
            onBattleOrderCallback = o => battle.Sim.PlayerOrder = o;
            battle.Sim.Summary(out int aAlive, out int dAlive, out float aHp, out float dHp, out float aMor, out float dMor);
            float total = Mathf.Max(1f, aAlive + dAlive);
            float aPct = Mathf.Clamp(aAlive / total * 100f, 8f, 92f);

            string outcome = battle.Sim.WinnerSide == 0 ? $" · {battle.Sim.AttackerRealm}大胜！"
                : battle.Sim.WinnerSide == 1 ? $" · {battle.Sim.DefenderRealm}大胜！" : "";
            battleTitle.text = $"全战实时野战 · {battle.Sim.AttackerRealm} vs {battle.Sim.DefenderRealm}{outcome}";
            battleLeftLbl.text = $"{battle.Sim.AttackerRealm}  {aAlive:N0}人  士气 {aMor:0}";
            battleRightLbl.text = $"士气 {dMor:0}  {dAlive:N0}人  {battle.Sim.DefenderRealm}";
            battleBarA.style.width = Length.Percent(aPct);
            battleBarA.style.backgroundColor = RgbColor(battle.Sim.AttackerRgb);
            battleBarB.style.width = Length.Percent(100f - aPct);
            battleBarB.style.backgroundColor = RgbColor(battle.Sim.DefenderRgb);
            battleTicker.text = $"用时 {battle.Sim.Elapsed:0.0}s · 箭雨 {battle.Sim.TotalArrowVolleys} 轮 · 炮击 {battle.Sim.TotalCannonSalvos} 发 · 白刃交锋 {battle.Sim.TotalMeleeHits} 次 · 点击任意兵牌查看RTS属性";
            Visible(battleBanner, true);

            RtsUnit sel = null;
            for (int i = 0; i < battle.Sim.Units.Count; i++)
                if (battle.Sim.Units[i].UnitId == battle.SelectedUnitId) { sel = battle.Sim.Units[i]; break; }
            if (sel == null && battle.Sim.Units.Count > 0) sel = battle.Sim.Units[0];
            ShowRtsInspector(sel, isSiege: false);
        }

        internal void UpdateSiegeBattleHud(TownDemoView detailView, Action onExit)
        {
            EnsureBattleHud();
            var sim = detailView?.SiegeSim;
            if (sim == null)
            {
                Visible(battleBanner, false);
                Visible(rtsCard, false);
                return;
            }
            onExitBattleCallback = onExit;
            onSortieOrderCallback = () => detailView.TriggerManualSortie();
            onRecallOrderCallback = () => detailView.TriggerManualRecall();

            int atkAlive = 0, defAlive = 0;
            uint atkRgb = 0xC94B38u, defRgb = 0x4E86B8u;
            string atkRealm = "攻城军", defRealm = detailView.Site.Realm ?? "守城军";
            for (int i = 0; i < sim.Units.Count; i++)
            {
                var u = sim.Units[i];
                if (u.Side == 0) { atkAlive += u.SoldiersAlive; atkRgb = u.TeamRgb; atkRealm = u.RealmName; }
                else { defAlive += u.SoldiersAlive; defRgb = u.TeamRgb; defRealm = u.RealmName; }
            }
            float tot = Mathf.Max(1f, atkAlive + defAlive);
            float aPct = Mathf.Clamp(atkAlive / tot * 100f, 10f, 90f);

            battleTitle.text = $"实时攻城战 · {detailView.Site.Name}（进攻方 vs 城内守军）";
            battleLeftLbl.text = $"攻方 {atkRealm}  {atkAlive:N0}人";
            battleRightLbl.text = $"{defAlive:N0}人  守方 {defRealm}";
            battleBarA.style.width = Length.Percent(aPct);
            battleBarA.style.backgroundColor = RgbColor(atkRgb);
            battleBarB.style.width = Length.Percent(100f - aPct);
            battleBarB.style.backgroundColor = RgbColor(defRgb);
            string batStatus = sim.SiegeBattery != null && sim.SiegeBattery.Unit.IsAlive
                ? $"敌炮：{RtsUnit.ActionLabel(sim.SiegeBattery.Unit.Action, sim.SiegeBattery.Unit.ReloadProgress)}（已射 {sim.SiegeBattery.SalvosFired} 发）"
                : "敌炮已摧毁";
            battleTicker.text = $"{sim.TacticalBanner} · {batStatus} · 突围 {sim.SortiesLaunched} 次";
            Visible(battleBanner, true);

            RtsUnit sel = null;
            for (int i = 0; i < sim.Units.Count; i++)
                if (sim.Units[i].UnitId == detailView.SelectedSiegeUnitId) { sel = sim.Units[i]; break; }
            if (sel == null && sim.Units.Count > 0) sel = sim.Units[0];
            ShowRtsInspector(sel, isSiege: true);
        }

        internal void HideBattleHud()
        {
            if (!battleHudInitialized) return;
            Visible(battleBanner, false);
            Visible(rtsCard, false);
        }

        void ShowRtsInspector(RtsUnit u, bool isSiege)
        {
            if (u == null) { Visible(rtsCard, false); return; }
            rtsCard.style.borderLeftColor = RgbColor(u.TeamRgb);
            rtsName.text = $"{u.Name}（{u.RealmName} · {RtsUnit.ArmLabel(u.Arm)}）";
            rtsStateTag.text = RtsUnit.ActionLabel(u.Action, u.ReloadProgress);
            rtsMeta.text = $"阵型：{RtsUnit.FormationLabel(u.Formation)} · 在阵 {u.SoldiersAlive}/{u.SoldiersMax} 人 · 击杀 {u.Kills}";
            rtsHpFill.style.width = Length.Percent(u.HpRatio * 100f);
            rtsHpFill.style.backgroundColor = HpBarColor(u.HpRatio);
            rtsMorFill.style.width = Length.Percent(u.MoraleRatio * 100f);
            bool hasReload = u.Arm == RtsArmType.Artillery || u.Arm == RtsArmType.Archer;
            Visible(rtsReloadTrack, hasReload);
            if (hasReload) rtsReloadFill.style.width = Length.Percent(u.ReloadProgress * 100f);

            string ammoStr = u.MaxAmmo > 0 ? $" · 弹药 {u.Ammo}/{u.MaxAmmo} · 装填 {(int)(u.ReloadProgress * 100f)}%" : "";
            rtsStats.text = $"血量 {(int)u.Hp}/{(int)u.MaxHp} · 士气 {(int)u.Morale}/{(int)u.MaxMorale} · 攻 {u.Attack:0} · 防 {u.Defense:0} · 甲 {u.Armor:0}{ammoStr}";
            rtsCombatLine.text = u.Side == 0 ? "阵营：进攻方 · 实时RTS独立血量与士气演算" : "阵营：城防/守军 · 实时RTS独立血量与主动突围AI";

            if (!battleOrdersBuilt || lastOrdersWereSiege != isSiege)
            {
                lastOrdersWereSiege = isSiege;
                battleOrdersBuilt = true;
                rtsOrdersRow.Clear();
                if (isSiege)
                {
                    AddOrderBtn("主动突围（扑击敌炮）", () => onSortieOrderCallback?.Invoke(), highlight: true);
                    AddOrderBtn("鸣金收兵（回城固守）", () => onRecallOrderCallback?.Invoke(), highlight: false);
                }
                else
                {
                    AddOrderBtn("全军冲锋", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Charge), highlight: true);
                    AddOrderBtn("稳步推进", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Advance), highlight: false);
                    AddOrderBtn("两翼包抄", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Flank), highlight: false);
                    AddOrderBtn("集火炮兵", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.FocusArtillery), highlight: false);
                    AddOrderBtn("固守阵线", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Hold), highlight: false);
                    AddOrderBtn("鸣金收兵", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Recall), highlight: false);
                }
            }
            Visible(rtsCard, true);
        }

        void AddOrderBtn(string label, Action onClick, bool highlight)
        {
            var b = new Button(onClick) { text = label };
            b.AddToClassList("town-action");
            b.style.fontSize = 10;
            b.style.marginRight = 5;
            b.style.marginTop = 2;
            b.style.paddingLeft = 7;
            b.style.paddingRight = 7;
            b.style.paddingTop = 2;
            b.style.paddingBottom = 2;
            if (highlight)
            {
                b.style.backgroundColor = (Color)new Color32(146, 52, 40, 255);
                b.style.borderTopColor = (Color)new Color32(236, 192, 92, 255);
                b.style.borderBottomColor = (Color)new Color32(236, 192, 92, 255);
                b.style.borderLeftColor = (Color)new Color32(236, 192, 92, 255);
                b.style.borderRightColor = (Color)new Color32(236, 192, 92, 255);
            }
            rtsOrdersRow.Add(b);
        }

        static Color RgbColor(uint rgb) =>
            (Color)new Color32((byte)((rgb >> 16) & 0xff), (byte)((rgb >> 8) & 0xff), (byte)(rgb & 0xff), 255);

        static Color HpBarColor(float ratio) => ratio > 0.55f
            ? (Color)new Color32(96, 184, 106, 255)
            : ratio > 0.28f
                ? (Color)new Color32(224, 166, 68, 255)
                : (Color)new Color32(216, 74, 62, 255);
    }
}
