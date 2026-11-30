using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// Classic RTS + CK3 Battle HUD:
    ///   - Hover Tooltip Health Bar: moving mouse over any army phalanx, regiment, or siege battery
    ///     shows a crisp compact Health Bar Tooltip (zero permanent screen-cluttering overhead cards!).
    ///   - Bottom-Center Classic RTS Unit Console (shown ONLY after clicking/selecting a unit!):
    ///     Left = Live 3D Animated Unit Portrait ("大头贴" via RtsUnitPortraitStage),
    ///     Center = Unit Identity, Phalanx Tier, HP/Morale/Reload Bars & Combat Stats ("兵种信息"),
    ///     Right = Prominent Live Tactical State Pill & Orders ("状态").
    ///   - Slim Top-Center Total War Balance-of-Power Banner during active Field / Siege battles.
    /// </summary>
    internal sealed partial class TownDemoHud
    {
        sealed class ArmyChipSlot
        {
            public VisualElement Box, Stripe;
            public Label Glyph, Strength;
            public Action OnClick;
        }

        sealed class BattleBadgeSlot
        {
            public VisualElement Box, Tail;
            public Label Tag, Title, Sub;
            public Action OnClick;
        }

        readonly List<ArmyChipSlot> armyChips = new List<ArmyChipSlot>();
        readonly List<BattleBadgeSlot> battleBadges = new List<BattleBadgeSlot>();
        readonly List<Rect> battlePinRects = new List<Rect>();
        int armyChipCount, battleBadgeCount;

        // Hover-Only Compact Health Bar Tooltip (one single active tooltip above the hovered unit!)
        VisualElement hoverTipBox, hoverTipStripe, hoverTipHpFill, hoverTipMorFill;
        Label hoverTipTitle, hoverTipHpText;
        bool hoverTipShownThisFrame;

        // Top-Center Balance-of-Power Banner
        VisualElement battleBanner, battleBarA, battleBarB;
        Label battleTitle, battleLeftLbl, battleRightLbl, battleTicker;
        Button battleExitBtn;

        // Bottom-Center Classic RTS Unit Console (大头贴 + 兵种信息 + 状态)
        VisualElement rtsConsole, rtsPortraitFrame, rtsOrdersRow;
        Image rtsPortraitImage;
        Label rtsPortraitArmTag;
        VisualElement rtsHpFill, rtsMorFill, rtsReloadTrack, rtsReloadFill;
        Label rtsName, rtsFormationBadge, rtsHpText, rtsMorText, rtsReloadText, rtsStatsLine, rtsStatePill, rtsStatusDetail;
        RtsUnitPortraitStage portraitStage;

        Action onExitBattleCallback;
        Action onDeselectCallback;
        Action<RtsTacticalOrder> onBattleOrderCallback;
        Action onSortieOrderCallback, onRecallOrderCallback;
        bool battleHudInitialized;
        int lastConsoleOrderMode = -1; // 0 = map, 1 = field, 2 = siege

        internal bool IsHoverTooltipVisible => hoverTipBox != null && hoverTipBox.style.display == DisplayStyle.Flex;
        internal bool IsBottomRtsConsoleVisible => rtsConsole != null && rtsConsole.style.display == DisplayStyle.Flex;
        internal string BottomRtsConsoleName => rtsName?.text ?? "";

        void EnsureBattleHud()
        {
            if (battleHudInitialized) return;
            battleHudInitialized = true;

            // 1. Hover-Only Compact Health Bar Tooltip (鼠标悬停兵模显示简洁血条 Tooltip)
            hoverTipBox = new VisualElement { name = "rtsHoverHealthTooltip", pickingMode = PickingMode.Ignore };
            hoverTipBox.style.position = Position.Absolute;
            hoverTipBox.style.width = 166;
            hoverTipBox.style.flexDirection = FlexDirection.Row;
            hoverTipBox.style.backgroundColor = (Color)new Color32(22, 17, 14, 240);
            SetBorder(hoverTipBox, 1, new Color32(226, 184, 88, 255));

            hoverTipStripe = new VisualElement { pickingMode = PickingMode.Ignore };
            hoverTipStripe.style.width = 4;
            hoverTipBox.Add(hoverTipStripe);

            var tipBody = new VisualElement { pickingMode = PickingMode.Ignore };
            tipBody.style.flexGrow = 1;
            tipBody.style.paddingLeft = 6;
            tipBody.style.paddingRight = 6;
            tipBody.style.paddingTop = 3;
            tipBody.style.paddingBottom = 4;

            var tipTop = new VisualElement { pickingMode = PickingMode.Ignore };
            tipTop.style.flexDirection = FlexDirection.Row;
            tipTop.style.justifyContent = Justify.SpaceBetween;
            tipTop.style.alignItems = Align.Center;
            tipTop.style.marginBottom = 2;

            hoverTipTitle = new Label("") { pickingMode = PickingMode.Ignore };
            hoverTipTitle.style.fontSize = 10;
            hoverTipTitle.style.color = (Color)new Color32(248, 238, 216, 255);
            hoverTipTitle.style.overflow = Overflow.Hidden;
            hoverTipTitle.style.whiteSpace = WhiteSpace.NoWrap;
            hoverTipTitle.style.textOverflow = TextOverflow.Ellipsis;
            hoverTipTitle.style.flexShrink = 1;
            tipTop.Add(hoverTipTitle);

            hoverTipHpText = new Label("") { pickingMode = PickingMode.Ignore };
            hoverTipHpText.style.fontSize = 9;
            hoverTipHpText.style.color = (Color)new Color32(214, 198, 172, 255);
            hoverTipHpText.style.marginLeft = 4;
            hoverTipHpText.style.flexShrink = 0;
            tipTop.Add(hoverTipHpText);
            tipBody.Add(tipTop);

            var tipHpTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            tipHpTrack.style.height = 6;
            tipHpTrack.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
            hoverTipHpFill = new VisualElement { pickingMode = PickingMode.Ignore };
            hoverTipHpFill.style.height = Length.Percent(100);
            tipHpTrack.Add(hoverTipHpFill);
            tipBody.Add(tipHpTrack);

            var tipMorTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            tipMorTrack.style.height = 2;
            tipMorTrack.style.marginTop = 2;
            tipMorTrack.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
            hoverTipMorFill = new VisualElement { pickingMode = PickingMode.Ignore };
            hoverTipMorFill.style.height = Length.Percent(100);
            hoverTipMorFill.style.backgroundColor = (Color)new Color32(94, 156, 218, 255);
            tipMorTrack.Add(hoverTipMorFill);
            tipBody.Add(tipMorTrack);

            hoverTipBox.Add(tipBody);
            Visible(hoverTipBox, false);
            Root.Add(hoverTipBox);

            // 2. Top-Center Total War Balance-of-Power Banner
            battleBanner = new VisualElement { name = "rtsBattleBanner", pickingMode = PickingMode.Position };
            battleBanner.style.position = Position.Absolute;
            battleBanner.style.top = 66;
            battleBanner.style.left = Length.Percent(50);
            battleBanner.style.marginLeft = -245;
            battleBanner.style.width = 490;
            battleBanner.style.backgroundColor = (Color)new Color32(28, 21, 17, 238);
            SetBorder(battleBanner, 2, new Color32(154, 62, 48, 255));
            battleBanner.style.borderTopColor = (Color)new Color32(212, 168, 76, 255);
            battleBanner.style.paddingLeft = 10;
            battleBanner.style.paddingRight = 10;
            battleBanner.style.paddingTop = 5;
            battleBanner.style.paddingBottom = 5;
            battleBanner.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());

            var topRow = new VisualElement();
            topRow.style.flexDirection = FlexDirection.Row;
            topRow.style.justifyContent = Justify.SpaceBetween;
            topRow.style.alignItems = Align.Center;
            topRow.style.marginBottom = 3;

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
            barTrack.style.height = 7;
            barTrack.style.backgroundColor = (Color)new Color32(16, 12, 10, 255);
            barTrack.style.marginBottom = 3;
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

            // 3. Bottom-Center Classic RTS Unit Console (大头贴 + 兵种信息 + 状态 — 点选兵种后显示!)
            portraitStage = new RtsUnitPortraitStage(200);

            rtsConsole = new VisualElement { name = "rtsBottomCenterConsole", pickingMode = PickingMode.Position };
            rtsConsole.style.position = Position.Absolute;
            rtsConsole.style.bottom = 14;
            rtsConsole.style.left = Length.Percent(50);
            rtsConsole.style.marginLeft = -332;
            rtsConsole.style.width = 664;
            rtsConsole.style.minHeight = 136;
            rtsConsole.style.flexDirection = FlexDirection.Row;
            rtsConsole.style.alignItems = Align.Stretch;
            rtsConsole.style.backgroundColor = (Color)new Color32(24, 18, 15, 245);
            SetBorder(rtsConsole, 2, new Color32(216, 174, 82, 255));
            rtsConsole.style.borderBottomColor = (Color)new Color32(118, 86, 56, 255);
            rtsConsole.style.paddingLeft = 10;
            rtsConsole.style.paddingRight = 10;
            rtsConsole.style.paddingTop = 8;
            rtsConsole.style.paddingBottom = 8;
            rtsConsole.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());

            // [Left Column]: Live 3D Unit Portrait ("大头贴")
            rtsPortraitFrame = new VisualElement { name = "rtsUnitPortraitFrame" };
            rtsPortraitFrame.style.position = Position.Relative;
            rtsPortraitFrame.style.width = 104;
            rtsPortraitFrame.style.height = 116;
            rtsPortraitFrame.style.marginRight = 10;
            rtsPortraitFrame.style.flexShrink = 0;
            rtsPortraitFrame.style.backgroundColor = (Color)new Color32(16, 12, 10, 255);
            SetBorder(rtsPortraitFrame, 2, new Color32(226, 186, 88, 255));
            rtsPortraitFrame.style.overflow = Overflow.Hidden;

            rtsPortraitImage = new Image { image = portraitStage.Texture, scaleMode = ScaleMode.ScaleAndCrop };
            rtsPortraitImage.style.width = Length.Percent(100);
            rtsPortraitImage.style.height = Length.Percent(100);
            rtsPortraitFrame.Add(rtsPortraitImage);

            rtsPortraitArmTag = new Label("步兵");
            rtsPortraitArmTag.style.position = Position.Absolute;
            rtsPortraitArmTag.style.left = 0;
            rtsPortraitArmTag.style.right = 0;
            rtsPortraitArmTag.style.bottom = 0;
            rtsPortraitArmTag.style.unityTextAlign = TextAnchor.MiddleCenter;
            rtsPortraitArmTag.style.fontSize = 10;
            rtsPortraitArmTag.style.color = (Color)new Color32(248, 224, 146, 255);
            rtsPortraitArmTag.style.backgroundColor = (Color)new Color32(20, 14, 12, 218);
            rtsPortraitArmTag.style.paddingTop = 2;
            rtsPortraitArmTag.style.paddingBottom = 2;
            rtsPortraitFrame.Add(rtsPortraitArmTag);
            rtsConsole.Add(rtsPortraitFrame);

            // [Center Column]: Unit Info, Phalanx Formation & HP/Morale/Reload Bars ("兵种信息")
            var centerCol = new VisualElement();
            centerCol.style.flexGrow = 1;
            centerCol.style.flexDirection = FlexDirection.Column;
            centerCol.style.marginRight = 10;
            centerCol.style.paddingRight = 10;
            centerCol.style.borderRightWidth = 1;
            centerCol.style.borderRightColor = (Color)new Color32(82, 64, 50, 255);

            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.justifyContent = Justify.SpaceBetween;
            titleRow.style.alignItems = Align.Center;
            titleRow.style.marginBottom = 4;

            rtsName = new Label("");
            rtsName.style.fontSize = 13;
            rtsName.style.color = (Color)new Color32(248, 218, 134, 255);
            titleRow.Add(rtsName);

            rtsFormationBadge = new Label("");
            rtsFormationBadge.style.fontSize = 10;
            rtsFormationBadge.style.color = (Color)new Color32(236, 226, 206, 255);
            rtsFormationBadge.style.backgroundColor = (Color)new Color32(58, 42, 32, 255);
            rtsFormationBadge.style.paddingLeft = 5;
            rtsFormationBadge.style.paddingRight = 5;
            rtsFormationBadge.style.paddingTop = 1;
            rtsFormationBadge.style.paddingBottom = 1;
            titleRow.Add(rtsFormationBadge);
            centerCol.Add(titleRow);

            // Thick HP Bar + Morale Bar + Reload Bar
            centerCol.Add(MakeLabeledBar("生命", new Color32(94, 184, 104, 255), out rtsHpFill, out rtsHpText));
            centerCol.Add(MakeLabeledBar("士气", new Color32(92, 154, 218, 255), out rtsMorFill, out rtsMorText));
            rtsReloadTrack = MakeLabeledBar("装填", new Color32(232, 180, 64, 255), out rtsReloadFill, out rtsReloadText);
            centerCol.Add(rtsReloadTrack);

            rtsStatsLine = new Label("");
            rtsStatsLine.style.fontSize = 11;
            rtsStatsLine.style.color = (Color)new Color32(238, 228, 208, 255);
            rtsStatsLine.style.marginTop = 4;
            rtsStatsLine.style.whiteSpace = WhiteSpace.Normal;
            centerCol.Add(rtsStatsLine);
            rtsConsole.Add(centerCol);

            // [Right Column]: Live Tactical Status Pill + Quick RTS Orders ("状态")
            var rightCol = new VisualElement();
            rightCol.style.width = 198;
            rightCol.style.flexShrink = 0;
            rightCol.style.flexDirection = FlexDirection.Column;
            rightCol.style.justifyContent = Justify.SpaceBetween;

            var statusTop = new VisualElement();
            statusTop.style.flexDirection = FlexDirection.Row;
            statusTop.style.justifyContent = Justify.SpaceBetween;
            statusTop.style.alignItems = Align.Center;
            statusTop.style.marginBottom = 4;

            var stLbl = new Label("当前状态");
            stLbl.style.fontSize = 10;
            stLbl.style.color = (Color)new Color32(182, 166, 146, 255);
            statusTop.Add(stLbl);

            var closeBtn = new Button(() => onDeselectCallback?.Invoke()) { text = "×" };
            closeBtn.AddToClassList("town-action");
            closeBtn.style.fontSize = 10;
            closeBtn.style.paddingLeft = 5;
            closeBtn.style.paddingRight = 5;
            closeBtn.style.paddingTop = 0;
            closeBtn.style.paddingBottom = 0;
            statusTop.Add(closeBtn);
            rightCol.Add(statusTop);

            rtsStatePill = new Label("列阵待命");
            rtsStatePill.style.fontSize = 12;
            rtsStatePill.style.unityTextAlign = TextAnchor.MiddleCenter;
            rtsStatePill.style.color = (Color)new Color32(252, 244, 224, 255);
            rtsStatePill.style.backgroundColor = (Color)new Color32(142, 54, 40, 255);
            SetBorder(rtsStatePill, 1, new Color32(226, 184, 88, 255));
            rtsStatePill.style.paddingTop = 3;
            rtsStatePill.style.paddingBottom = 3;
            rtsStatePill.style.marginBottom = 4;
            rightCol.Add(rtsStatePill);

            rtsStatusDetail = new Label("");
            rtsStatusDetail.style.fontSize = 10;
            rtsStatusDetail.style.color = (Color)new Color32(204, 188, 166, 255);
            rtsStatusDetail.style.whiteSpace = WhiteSpace.Normal;
            rtsStatusDetail.style.marginBottom = 4;
            rightCol.Add(rtsStatusDetail);

            rtsOrdersRow = new VisualElement();
            rtsOrdersRow.style.flexDirection = FlexDirection.Row;
            rtsOrdersRow.style.flexWrap = Wrap.Wrap;
            rightCol.Add(rtsOrdersRow);

            rtsConsole.Add(rightCol);
            Visible(rtsConsole, false);
            Root.Add(rtsConsole);
        }

        static VisualElement MakeLabeledBar(string title, Color32 fillCol, out VisualElement fill, out Label readout)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 3;

            var lbl = new Label(title);
            lbl.style.width = 28;
            lbl.style.fontSize = 10;
            lbl.style.color = (Color)new Color32(190, 174, 152, 255);
            row.Add(lbl);

            var track = new VisualElement();
            track.style.flexGrow = 1;
            track.style.height = 8;
            track.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
            SetBorder(track, 1, new Color32(70, 56, 46, 255));
            fill = new VisualElement();
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(100);
            fill.style.backgroundColor = (Color)fillCol;
            track.Add(fill);
            row.Add(track);

            readout = new Label("");
            readout.style.width = 76;
            readout.style.marginLeft = 6;
            readout.style.fontSize = 10;
            readout.style.unityTextAlign = TextAnchor.MiddleRight;
            readout.style.color = (Color)new Color32(232, 220, 198, 255);
            row.Add(readout);
            return row;
        }

        internal void BeginBattlePins()
        {
            armyChipCount = battleBadgeCount = 0;
            hoverTipShownThisFrame = false;
            battlePinRects.Clear();
        }

        Rect PlaceNonOverlappingPin(float desiredLeft, float desiredTop, float w, float h, float minTop, float maxRightMargin)
        {
            float maxLeft = Mathf.Max(8f, Root.layout.width - w - maxRightMargin);
            float maxTop = Mathf.Max(minTop, Root.layout.height - h - 160f);
            float lx = Mathf.Clamp(desiredLeft, 8f, maxLeft);
            float ty = Mathf.Clamp(desiredTop, minTop, maxTop);
            var candidate = new Rect(lx, ty, w, h);

            float[] dx = { 0f, 0f, 0f, -w * 0.7f, w * 0.7f };
            float[] dy = { 0f, -(h + 5f), (h + 5f), 0f, 0f };
            for (int attempt = 0; attempt < dx.Length; attempt++)
            {
                var r = new Rect(
                    Mathf.Clamp(lx + dx[attempt], 8f, maxLeft),
                    Mathf.Clamp(ty + dy[attempt], minTop, maxTop), w, h);
                bool hit = false;
                for (int i = 0; i < battlePinRects.Count; i++)
                    if (battlePinRects[i].Overlaps(r)) { hit = true; break; }
                if (!hit) { candidate = r; break; }
            }
            battlePinRects.Add(candidate);
            return candidate;
        }

        internal void EndBattlePins()
        {
            for (int i = armyChipCount; i < armyChips.Count; i++) Visible(armyChips[i].Box, false);
            for (int i = battleBadgeCount; i < battleBadges.Count; i++) Visible(battleBadges[i].Box, false);
            if (hoverTipBox != null && !hoverTipShownThisFrame) Visible(hoverTipBox, false);
        }

        /// <summary>
        /// Compact Hover-Only Health Bar Tooltip displayed right over whichever unit/phalanx the cursor hovers!
        /// </summary>
        internal void PinHoverHealthTooltip(string title, int currentHp, int maxHp, float hpRatio, float moraleRatio, uint teamRgb, Vector2 screen)
        {
            EnsureBattleHud();
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float width = 166f, height = 34f;
            float left = Mathf.Clamp(pos.x - width * 0.5f, 10f, Mathf.Max(10f, Root.layout.width - width - 10f));
            bool bannerActive = battleBanner != null && battleBanner.style.display == DisplayStyle.Flex;
            float bannerMinTop = bannerActive && left + width > Root.layout.width * 0.5f - 255f && left < Root.layout.width * 0.5f + 255f ? 156f : 68f;
            float top = Mathf.Clamp(pos.y - height - 10f, bannerMinTop, Mathf.Max(bannerMinTop, Root.layout.height - height - 166f));

            hoverTipStripe.style.backgroundColor = RgbColor(teamRgb);
            hoverTipTitle.text = title;
            hoverTipHpText.text = $"{currentHp}/{maxHp}";
            hoverTipHpFill.style.width = Length.Percent(Mathf.Clamp01(hpRatio) * 100f);
            hoverTipHpFill.style.backgroundColor = HpBarColor(hpRatio);
            hoverTipMorFill.style.width = Length.Percent(Mathf.Clamp01(moraleRatio) * 100f);
            hoverTipBox.style.left = Mathf.Round(left);
            hoverTipBox.style.top = Mathf.Round(top);
            hoverTipShownThisFrame = true;
            Visible(hoverTipBox, true);
            hoverTipBox.BringToFront();
        }

        /// <summary>Ultra-compact unobtrusive map army chip ([步] 1,200); hover reveals HP tooltip, click opens bottom-center RTS console!</summary>
        internal void PinArmyCompactChip(long corpsId, string armGlyph, int strength, uint realmRgb, bool selected, Vector2 screen, Action onClick)
        {
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float width = 66f, height = 20f;
            var placed = PlaceNonOverlappingPin(pos.x - width * 0.5f, pos.y - height - 6f, width, height, 66f, 12f);

            int idx = armyChipCount++;
            if (idx == armyChips.Count)
            {
                var box = new VisualElement { pickingMode = PickingMode.Position };
                box.style.position = Position.Absolute;
                box.style.width = width;
                box.style.height = height;
                box.style.flexDirection = FlexDirection.Row;
                box.style.alignItems = Align.Center;
                box.style.backgroundColor = (Color)new Color32(24, 18, 15, 224);
                SetBorder(box, 1, new Color32(130, 102, 72, 255));

                var stripe = new VisualElement { pickingMode = PickingMode.Ignore };
                stripe.style.width = 4;
                stripe.style.height = Length.Percent(100);
                box.Add(stripe);

                var glyph = new Label("步") { pickingMode = PickingMode.Ignore };
                glyph.style.fontSize = 9;
                glyph.style.color = (Color)new Color32(246, 212, 128, 255);
                glyph.style.marginLeft = 4;
                glyph.style.marginRight = 3;
                box.Add(glyph);

                var str = new Label("") { pickingMode = PickingMode.Ignore };
                str.style.fontSize = 10;
                str.style.color = (Color)new Color32(248, 240, 224, 255);
                box.Add(str);

                var slot = new ArmyChipSlot { Box = box, Stripe = stripe, Glyph = glyph, Strength = str };
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); slot.OnClick?.Invoke(); });
                Root.Add(box);
                armyChips.Add(slot);
            }

            var s = armyChips[idx];
            s.OnClick = onClick;
            Color teamCol = RgbColor(realmRgb);
            Color border = selected ? (Color)new Color32(246, 206, 92, 255) : (Color)new Color32(126, 98, 70, 255);
            s.Box.style.borderTopColor = border;
            s.Box.style.borderBottomColor = border;
            s.Box.style.borderRightColor = border;
            s.Box.style.borderLeftColor = teamCol;
            s.Stripe.style.backgroundColor = teamCol;
            s.Glyph.text = armGlyph;
            s.Strength.text = strength.ToString("N0");
            s.Box.style.left = Mathf.Round(placed.x);
            s.Box.style.top = Mathf.Round(placed.y);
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

        internal void UpdateFieldBattleHud(TownBattlefieldView battle, float dt, Action onExit)
        {
            EnsureBattleHud();
            if (battle == null) { HideBattleHud(); return; }
            onExitBattleCallback = onExit;
            onDeselectCallback = () => battle.SelectedUnitId = -1;
            onBattleOrderCallback = o => battle.Sim.PlayerOrder = o;

            battle.Sim.Summary(out int aAlive, out int dAlive, out _, out _, out float aMor, out float dMor);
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
            battleTicker.text = $"用时 {battle.Sim.Elapsed:0.0}s · 箭雨 {battle.Sim.TotalArrowVolleys} 轮 · 炮击 {battle.Sim.TotalCannonSalvos} 发 · 悬停兵阵看血条，点选部队显示下方控制台";
            Visible(battleBanner, true);

            // ONLY show Bottom-Center RTS Console when a unit is explicitly SELECTED!
            RtsUnit sel = null;
            if (battle.SelectedUnitId >= 0)
            {
                for (int i = 0; i < battle.Sim.Units.Count; i++)
                    if (battle.Sim.Units[i].UnitId == battle.SelectedUnitId) { sel = battle.Sim.Units[i]; break; }
            }
            if (sel != null)
            {
                var spec = RtsFormationSpec.ForRegiment(sel.SoldiersAlive, sel.Arm);
                ShowBottomRtsConsole(sel, spec.DisplayName, null, orderMode: 1, dt);
            }
            else
            {
                Visible(rtsConsole, false);
            }
        }

        internal void UpdateSiegeBattleHud(TownDemoView detailView, float dt, Action onExit)
        {
            EnsureBattleHud();
            var sim = detailView?.SiegeSim;
            if (sim == null) { HideBattleHud(); return; }
            onExitBattleCallback = onExit;
            onDeselectCallback = () => detailView.SelectedSiegeUnitId = -1;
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
            battleTicker.text = $"{sim.TacticalBanner} · {batStatus} · 突围 {sim.SortiesLaunched} 次 · 悬停看血条，点选看兵种详情";
            Visible(battleBanner, true);

            // ONLY show Bottom-Center RTS Console when a siege unit is explicitly SELECTED!
            RtsUnit sel = null;
            if (detailView.SelectedSiegeUnitId >= 0)
            {
                for (int i = 0; i < sim.Units.Count; i++)
                    if (sim.Units[i].UnitId == detailView.SelectedSiegeUnitId) { sel = sim.Units[i]; break; }
            }
            if (sel != null)
            {
                var spec = RtsFormationSpec.ForRegiment(sel.SoldiersAlive, sel.Arm);
                ShowBottomRtsConsole(sel, spec.DisplayName, null, orderMode: 2, dt);
            }
            else
            {
                Visible(rtsConsole, false);
            }
        }

        internal void UpdateMapArmyHud(TownArmyMapLayer armyMap, float dt)
        {
            EnsureBattleHud();
            Visible(battleBanner, false);
            if (armyMap == null || !armyMap.TryGetSelectedCorpsSnapshot(out var unit, out string formationName, out string taskLabel))
            {
                Visible(rtsConsole, false);
                return;
            }
            onDeselectCallback = () => armyMap.SelectedCorpsId = -1;
            ShowBottomRtsConsole(unit, formationName, taskLabel, orderMode: 0, dt);
        }

        internal void HideBattleHud()
        {
            if (!battleHudInitialized) return;
            Visible(battleBanner, false);
            Visible(rtsConsole, false);
            Visible(hoverTipBox, false);
        }

        void ShowBottomRtsConsole(RtsUnit u, string formationDisplay, string statusOverride, int orderMode, float dt)
        {
            if (u == null) { Visible(rtsConsole, false); return; }

            bool inCombat = u.Action is RtsUnitAction.Melee or RtsUnitAction.Charging or RtsUnitAction.Firing or RtsUnitAction.SortieEngage or RtsUnitAction.SortieCharge;
            portraitStage?.SyncAndRender(u.Arm, u.TeamRgb, inCombat, dt);

            Color teamCol = RgbColor(u.TeamRgb);
            rtsPortraitFrame.style.borderTopColor = teamCol;
            rtsPortraitFrame.style.borderBottomColor = teamCol;
            rtsPortraitFrame.style.borderLeftColor = teamCol;
            rtsPortraitFrame.style.borderRightColor = teamCol;
            rtsPortraitArmTag.text = $"{RtsUnit.ArmLabel(u.Arm)} · {u.RealmName}";

            rtsName.text = u.Name;
            rtsFormationBadge.text = $"阵型：{formationDisplay}";

            rtsHpFill.style.width = Length.Percent(u.HpRatio * 100f);
            rtsHpFill.style.backgroundColor = HpBarColor(u.HpRatio);
            rtsHpText.text = $"{(int)u.Hp}/{(int)u.MaxHp} ({u.SoldiersAlive}人)";

            rtsMorFill.style.width = Length.Percent(u.MoraleRatio * 100f);
            rtsMorFill.style.backgroundColor = u.Action == RtsUnitAction.Routing
                ? (Color)new Color32(224, 72, 62, 255) : (Color)new Color32(94, 156, 218, 255);
            rtsMorText.text = $"{(int)u.Morale}/{(int)u.MaxMorale}";

            bool hasReload = u.Arm == RtsArmType.Artillery || u.Arm == RtsArmType.Archer;
            Visible(rtsReloadTrack, hasReload);
            if (hasReload)
            {
                rtsReloadFill.style.width = Length.Percent(u.ReloadProgress * 100f);
                rtsReloadText.text = u.Action == RtsUnitAction.Reloading ? $"{(int)(u.ReloadProgress * 100f)}%" : "已就绪";
            }

            string ammoPart = u.MaxAmmo > 0 ? $"  ·  弹药 {u.Ammo}/{u.MaxAmmo}" : "";
            rtsStatsLine.text = $"攻 {u.Attack:0}  ·  防 {u.Defense:0}  ·  甲 {u.Armor:0}  ·  射程 {u.Range:0.0}  ·  击杀 {u.Kills}{ammoPart}";

            string stateText = !string.IsNullOrEmpty(statusOverride) ? statusOverride : RtsUnit.ActionLabel(u.Action, u.ReloadProgress);
            rtsStatePill.text = stateText;
            rtsStatePill.style.backgroundColor = u.Action == RtsUnitAction.Routing
                ? (Color)new Color32(162, 42, 36, 255)
                : inCombat
                    ? (Color)new Color32(146, 56, 38, 255)
                    : u.Action == RtsUnitAction.Reloading
                        ? (Color)new Color32(124, 92, 34, 255)
                        : (Color)new Color32(46, 86, 62, 255);

            string sideDesc = orderMode == 0
                ? $"常人比例方阵 · 随兵力自动略缩"
                : (u.Side == 0 ? "阵营：进攻方 · 实时RTS演算" : "阵营：守方 · 实时RTS演算");
            rtsStatusDetail.text = sideDesc;

            if (lastConsoleOrderMode != orderMode)
            {
                lastConsoleOrderMode = orderMode;
                rtsOrdersRow.Clear();
                if (orderMode == 2)
                {
                    AddOrderBtn("主动突围", () => onSortieOrderCallback?.Invoke(), highlight: true);
                    AddOrderBtn("鸣金回城", () => onRecallOrderCallback?.Invoke(), highlight: false);
                }
                else if (orderMode == 1)
                {
                    AddOrderBtn("冲锋", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Charge), highlight: true);
                    AddOrderBtn("推进", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Advance), highlight: false);
                    AddOrderBtn("包抄", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Flank), highlight: false);
                    AddOrderBtn("集火炮", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.FocusArtillery), highlight: false);
                    AddOrderBtn("固守", () => onBattleOrderCallback?.Invoke(RtsTacticalOrder.Hold), highlight: false);
                }
            }

            Visible(rtsConsole, true);
        }

        void AddOrderBtn(string label, Action onClick, bool highlight)
        {
            var b = new Button(onClick) { text = label };
            b.AddToClassList("town-action");
            b.style.fontSize = 10;
            b.style.marginRight = 4;
            b.style.marginTop = 2;
            b.style.paddingLeft = 6;
            b.style.paddingRight = 6;
            b.style.paddingTop = 2;
            b.style.paddingBottom = 2;
            if (highlight)
            {
                b.style.backgroundColor = (Color)new Color32(146, 52, 40, 255);
                SetBorder(b, 1, new Color32(236, 192, 92, 255));
            }
            rtsOrdersRow.Add(b);
        }

        internal void DisposeBattleHud()
        {
            portraitStage?.Dispose();
            portraitStage = null;
        }

        static void SetBorder(VisualElement el, float width, Color32 color)
        {
            el.style.borderTopWidth = width;
            el.style.borderBottomWidth = width;
            el.style.borderLeftWidth = width;
            el.style.borderRightWidth = width;
            el.style.borderTopColor = (Color)color;
            el.style.borderBottomColor = (Color)color;
            el.style.borderLeftColor = (Color)color;
            el.style.borderRightColor = (Color)color;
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
