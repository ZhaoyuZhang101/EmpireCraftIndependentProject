using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// Paradox CK3 + Total War Studio-Grade RTS Battle HUD:
    ///   - CK3 Heraldic Army Token (兵牌): sculpted heater shield crest tinted by faction color + crisp SDF arm emblem +
    ///     troop strength + micro-HP gauge; hover reveals glossy Health Bar Tooltip, click opens bottom-center RTS console.
    ///   - CK3 Battle & Siege Medallions: double-bordered lacquer cards with crossed-swords / flaming-castle emblems.
    ///   - Bottom-Center Classic RTS Unit Console (shown ONLY after clicking/selecting a unit!):
    ///     Left = Live 3D Culture-Matched HanTownVillager Portrait ("大头贴", 256×256 4x MSAA),
    ///     Center = Unit Identity, Phalanx Tier, Glossy Beveled HP/Morale/Reload Bars & Combat Stats ("兵种信息"),
    ///     Right = Embossed Live Tactical State Pill & Gilded Command Orders ("状态").
    ///   - Slim Top-Center Total War Balance-of-Power Banner during active Field / Siege battles.
    /// </summary>
    internal sealed partial class TownDemoHud
    {
        sealed class ArmyChipSlot
        {
            public VisualElement Box, HpFill;
            public Image ShieldBg, ArmIcon;
            public Label Strength;
            public Action OnClick;
        }

        sealed class BattleBadgeSlot
        {
            public VisualElement Box, Tail;
            public Image Emblem;
            public Label Tag, Title, Sub;
            public Action OnClick;
        }

        readonly List<ArmyChipSlot> armyChips = new List<ArmyChipSlot>();
        readonly List<BattleBadgeSlot> battleBadges = new List<BattleBadgeSlot>();
        readonly List<Rect> battlePinRects = new List<Rect>();
        int armyChipCount, battleBadgeCount;

        // Hover-Only Compact Health Bar Tooltip (one single active tooltip above the hovered unit!)
        VisualElement hoverTipBox, hoverTipStripe, hoverTipHpFill, hoverTipMorFill;
        Image hoverTipIcon;
        Label hoverTipTitle, hoverTipHpText, hoverTipSub;
        bool hoverTipShownThisFrame;

        // Top-Center Balance-of-Power Banner
        VisualElement battleBanner, battleBarA, battleBarB;
        Image battleBannerIcon;
        Label battleTitle, battleLeftLbl, battleRightLbl, battleTicker;
        Button battleExitBtn;

        // Bottom-Center Classic RTS Unit Console (大头贴 + 兵种信息 + 状态)
        VisualElement rtsConsole, rtsPortraitFrame, rtsPortraitCrest, rtsOrdersRow;
        Image rtsPortraitImage, rtsPortraitCrestIcon;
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

            // 1. Hover-Only Compact Health Bar Tooltip (鼠标悬停兵模显示精绘血条 Tooltip)
            hoverTipBox = new VisualElement { name = "rtsHoverHealthTooltip", pickingMode = PickingMode.Ignore };
            hoverTipBox.style.position = Position.Absolute;
            hoverTipBox.style.width = 252;
            hoverTipBox.style.flexDirection = FlexDirection.Row;
            hoverTipBox.style.backgroundImage = new StyleBackground(BattleArtAtlas.LacquerPanelBg);
            SetBorder(hoverTipBox, 1.5f, new Color32(218, 178, 86, 255));
            hoverTipBox.style.borderBottomColor = (Color)new Color32(126, 94, 52, 255);
            SetRadius(hoverTipBox, 3);

            hoverTipStripe = new VisualElement { pickingMode = PickingMode.Ignore };
            hoverTipStripe.style.width = 4;
            hoverTipBox.Add(hoverTipStripe);

            var tipIconWrap = new VisualElement { pickingMode = PickingMode.Ignore };
            tipIconWrap.style.width = 26;
            tipIconWrap.style.justifyContent = Justify.Center;
            tipIconWrap.style.alignItems = Align.Center;
            tipIconWrap.style.paddingLeft = 4;
            hoverTipIcon = new Image { image = BattleArtAtlas.ArmIcon(RtsArmType.Infantry), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            hoverTipIcon.style.width = 20;
            hoverTipIcon.style.height = 20;
            tipIconWrap.Add(hoverTipIcon);
            hoverTipBox.Add(tipIconWrap);

            var tipBody = new VisualElement { pickingMode = PickingMode.Ignore };
            tipBody.style.flexGrow = 1;
            tipBody.style.paddingLeft = 5;
            tipBody.style.paddingRight = 7;
            tipBody.style.paddingTop = 4;
            tipBody.style.paddingBottom = 5;

            var tipTop = new VisualElement { pickingMode = PickingMode.Ignore };
            tipTop.style.flexDirection = FlexDirection.Row;
            tipTop.style.justifyContent = Justify.SpaceBetween;
            tipTop.style.alignItems = Align.Center;
            tipTop.style.marginBottom = 3;

            hoverTipTitle = new Label("") { pickingMode = PickingMode.Ignore };
            hoverTipTitle.style.fontSize = 10;
            hoverTipTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            hoverTipTitle.style.color = (Color)new Color32(250, 236, 206, 255);
            hoverTipTitle.style.overflow = Overflow.Hidden;
            hoverTipTitle.style.whiteSpace = WhiteSpace.NoWrap;
            hoverTipTitle.style.textOverflow = TextOverflow.Ellipsis;
            hoverTipTitle.style.flexShrink = 1;
            tipTop.Add(hoverTipTitle);

            hoverTipHpText = new Label("") { pickingMode = PickingMode.Ignore };
            hoverTipHpText.style.fontSize = 9;
            hoverTipHpText.style.color = (Color)new Color32(236, 212, 160, 255);
            hoverTipHpText.style.marginLeft = 5;
            hoverTipHpText.style.flexShrink = 0;
            tipTop.Add(hoverTipHpText);
            tipBody.Add(tipTop);

            hoverTipSub = new Label("") { pickingMode = PickingMode.Ignore };
            hoverTipSub.style.fontSize = 9;
            hoverTipSub.style.color = (Color)new Color32(214, 190, 150, 255);
            hoverTipSub.style.marginTop = -1;
            hoverTipSub.style.marginBottom = 3;
            hoverTipSub.style.overflow = Overflow.Hidden;
            hoverTipSub.style.whiteSpace = WhiteSpace.NoWrap;
            hoverTipSub.style.textOverflow = TextOverflow.Ellipsis;
            tipBody.Add(hoverTipSub);

            var tipHpTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            tipHpTrack.style.height = 7;
            tipHpTrack.style.backgroundColor = (Color)new Color32(12, 9, 8, 255);
            SetBorder(tipHpTrack, 1, new Color32(72, 56, 42, 255));
            hoverTipHpFill = new VisualElement { pickingMode = PickingMode.Ignore };
            hoverTipHpFill.style.height = Length.Percent(100);
            hoverTipHpFill.style.backgroundImage = new StyleBackground(BattleArtAtlas.GaugeGloss);
            tipHpTrack.Add(hoverTipHpFill);
            tipBody.Add(tipHpTrack);

            var tipMorTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            tipMorTrack.style.height = 3;
            tipMorTrack.style.marginTop = 2;
            tipMorTrack.style.backgroundColor = (Color)new Color32(12, 9, 8, 255);
            hoverTipMorFill = new VisualElement { pickingMode = PickingMode.Ignore };
            hoverTipMorFill.style.height = Length.Percent(100);
            hoverTipMorFill.style.backgroundImage = new StyleBackground(BattleArtAtlas.GaugeGloss);
            hoverTipMorFill.style.unityBackgroundImageTintColor = (Color)new Color32(94, 164, 232, 255);
            tipMorTrack.Add(hoverTipMorFill);
            tipBody.Add(tipMorTrack);

            hoverTipBox.Add(tipBody);
            Visible(hoverTipBox, false);
            Root.Add(hoverTipBox);

            // 2. Top-Center Total War Balance-of-Power Banner
            battleBanner = new VisualElement { name = "rtsBattleBanner", pickingMode = PickingMode.Position };
            battleBanner.style.position = Position.Absolute;
            battleBanner.style.top = 64;
            battleBanner.style.left = Length.Percent(50);
            battleBanner.style.marginLeft = -290;
            battleBanner.style.width = 580;
            battleBanner.style.backgroundImage = new StyleBackground(BattleArtAtlas.LacquerPanelBg);
            SetBorder(battleBanner, 2, new Color32(166, 126, 62, 255));
            battleBanner.style.borderTopColor = (Color)new Color32(236, 198, 102, 255);
            battleBanner.style.borderBottomColor = (Color)new Color32(118, 48, 38, 255);
            SetRadius(battleBanner, 4);
            battleBanner.style.paddingLeft = 12;
            battleBanner.style.paddingRight = 12;
            battleBanner.style.paddingTop = 6;
            battleBanner.style.paddingBottom = 6;
            battleBanner.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());

            var topRow = new VisualElement();
            topRow.style.flexDirection = FlexDirection.Row;
            topRow.style.justifyContent = Justify.SpaceBetween;
            topRow.style.alignItems = Align.Center;
            topRow.style.marginBottom = 4;

            var titleWrap = new VisualElement();
            titleWrap.style.flexDirection = FlexDirection.Row;
            titleWrap.style.alignItems = Align.Center;
            battleBannerIcon = new Image { image = BattleArtAtlas.FieldBattleIcon, scaleMode = ScaleMode.ScaleToFit };
            battleBannerIcon.style.width = 20;
            battleBannerIcon.style.height = 20;
            battleBannerIcon.style.marginRight = 6;
            titleWrap.Add(battleBannerIcon);

            battleTitle = new Label("实时战场交锋");
            battleTitle.style.fontSize = 12;
            battleTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            battleTitle.style.color = (Color)new Color32(250, 218, 128, 255);
            titleWrap.Add(battleTitle);
            topRow.Add(titleWrap);

            battleExitBtn = new Button(() => onExitBattleCallback?.Invoke()) { text = "返回大地图" };
            battleExitBtn.AddToClassList("town-action");
            battleExitBtn.style.fontSize = 10;
            battleExitBtn.style.backgroundColor = (Color)new Color32(62, 42, 32, 255);
            SetBorder(battleExitBtn, 1, new Color32(188, 148, 76, 255));
            battleExitBtn.style.paddingLeft = 8;
            battleExitBtn.style.paddingRight = 8;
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
            battleLeftLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            battleLeftLbl.style.color = (Color)new Color32(248, 238, 218, 255);
            battleRightLbl = new Label("");
            battleRightLbl.style.fontSize = 11;
            battleRightLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            battleRightLbl.style.color = (Color)new Color32(248, 238, 218, 255);
            sideRow.Add(battleLeftLbl);
            sideRow.Add(battleRightLbl);
            battleBanner.Add(sideRow);

            var barTrack = new VisualElement();
            barTrack.style.position = Position.Relative;
            barTrack.style.flexDirection = FlexDirection.Row;
            barTrack.style.height = 9;
            barTrack.style.backgroundColor = (Color)new Color32(14, 10, 9, 255);
            SetBorder(barTrack, 1, new Color32(138, 108, 60, 255));
            barTrack.style.marginBottom = 4;
            battleBarA = new VisualElement();
            battleBarA.style.height = Length.Percent(100);
            battleBarA.style.width = Length.Percent(50);
            battleBarA.style.backgroundImage = new StyleBackground(BattleArtAtlas.GaugeGloss);
            battleBarB = new VisualElement();
            battleBarB.style.height = Length.Percent(100);
            battleBarB.style.width = Length.Percent(50);
            battleBarB.style.backgroundImage = new StyleBackground(BattleArtAtlas.GaugeGloss);
            barTrack.Add(battleBarA);
            barTrack.Add(battleBarB);
            // Center gold balance notch
            var midNotch = new VisualElement { pickingMode = PickingMode.Ignore };
            midNotch.style.position = Position.Absolute;
            midNotch.style.left = Length.Percent(50);
            midNotch.style.marginLeft = -1;
            midNotch.style.top = -1;
            midNotch.style.bottom = -1;
            midNotch.style.width = 2;
            midNotch.style.backgroundColor = (Color)new Color32(246, 214, 118, 255);
            barTrack.Add(midNotch);
            battleBanner.Add(barTrack);

            battleTicker = new Label("");
            battleTicker.style.fontSize = 10;
            battleTicker.style.color = (Color)new Color32(228, 208, 174, 255);
            battleTicker.style.whiteSpace = WhiteSpace.Normal;
            battleBanner.Add(battleTicker);
            Visible(battleBanner, false);
            Root.Add(battleBanner);

            // 3. Bottom-Center Classic RTS Unit Console (高精3D大头贴 + 兵种信息 + 实时状态与指令)
            portraitStage = new RtsUnitPortraitStage(256);

            rtsConsole = new VisualElement { name = "rtsBottomCenterConsole", pickingMode = PickingMode.Position };
            rtsConsole.style.position = Position.Absolute;
            rtsConsole.style.bottom = 14;
            rtsConsole.style.left = Length.Percent(50);
            rtsConsole.style.marginLeft = -346;
            rtsConsole.style.width = 692;
            rtsConsole.style.minHeight = 144;
            rtsConsole.style.flexDirection = FlexDirection.Row;
            rtsConsole.style.alignItems = Align.Stretch;
            rtsConsole.style.backgroundImage = new StyleBackground(BattleArtAtlas.LacquerPanelBg);
            SetBorder(rtsConsole, 2, new Color32(182, 142, 68, 255));
            rtsConsole.style.borderTopColor = (Color)new Color32(242, 206, 108, 255);
            rtsConsole.style.borderBottomColor = (Color)new Color32(102, 74, 44, 255);
            SetRadius(rtsConsole, 5);
            rtsConsole.style.paddingLeft = 10;
            rtsConsole.style.paddingRight = 10;
            rtsConsole.style.paddingTop = 9;
            rtsConsole.style.paddingBottom = 9;
            rtsConsole.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());

            // [Left Column]: Live 3D Culture-Matched HanTownVillager Portrait ("大头贴")
            rtsPortraitFrame = new VisualElement { name = "rtsUnitPortraitFrame" };
            rtsPortraitFrame.style.position = Position.Relative;
            rtsPortraitFrame.style.width = 114;
            rtsPortraitFrame.style.height = 124;
            rtsPortraitFrame.style.marginRight = 12;
            rtsPortraitFrame.style.flexShrink = 0;
            rtsPortraitFrame.style.backgroundColor = (Color)new Color32(16, 12, 10, 255);
            SetBorder(rtsPortraitFrame, 2, new Color32(236, 198, 98, 255));
            SetRadius(rtsPortraitFrame, 4);
            rtsPortraitFrame.style.overflow = Overflow.Hidden;

            rtsPortraitImage = new Image { image = portraitStage.Texture, scaleMode = ScaleMode.ScaleAndCrop };
            rtsPortraitImage.style.width = Length.Percent(100);
            rtsPortraitImage.style.height = Length.Percent(100);
            rtsPortraitFrame.Add(rtsPortraitImage);

            // Top-left mini heraldic arm crest badge overlaid cleanly on the portrait bezel
            rtsPortraitCrest = new VisualElement { pickingMode = PickingMode.Ignore };
            rtsPortraitCrest.style.position = Position.Absolute;
            rtsPortraitCrest.style.left = 4;
            rtsPortraitCrest.style.top = 4;
            rtsPortraitCrest.style.width = 24;
            rtsPortraitCrest.style.height = 24;
            rtsPortraitCrest.style.justifyContent = Justify.Center;
            rtsPortraitCrest.style.alignItems = Align.Center;
            rtsPortraitCrest.style.backgroundColor = (Color)new Color32(22, 16, 12, 224);
            SetBorder(rtsPortraitCrest, 1, new Color32(228, 190, 96, 255));
            SetRadius(rtsPortraitCrest, 12);
            rtsPortraitCrestIcon = new Image { image = BattleArtAtlas.ArmIcon(RtsArmType.Infantry), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            rtsPortraitCrestIcon.style.width = 16;
            rtsPortraitCrestIcon.style.height = 16;
            rtsPortraitCrest.Add(rtsPortraitCrestIcon);
            rtsPortraitFrame.Add(rtsPortraitCrest);

            rtsPortraitArmTag = new Label("步兵");
            rtsPortraitArmTag.style.position = Position.Absolute;
            rtsPortraitArmTag.style.left = 0;
            rtsPortraitArmTag.style.right = 0;
            rtsPortraitArmTag.style.bottom = 0;
            rtsPortraitArmTag.style.unityTextAlign = TextAnchor.MiddleCenter;
            rtsPortraitArmTag.style.fontSize = 10;
            rtsPortraitArmTag.style.unityFontStyleAndWeight = FontStyle.Bold;
            rtsPortraitArmTag.style.color = (Color)new Color32(252, 232, 162, 255);
            rtsPortraitArmTag.style.backgroundColor = (Color)new Color32(18, 13, 10, 228);
            rtsPortraitArmTag.style.borderTopWidth = 1;
            rtsPortraitArmTag.style.borderTopColor = (Color)new Color32(186, 146, 72, 220);
            rtsPortraitArmTag.style.paddingTop = 2;
            rtsPortraitArmTag.style.paddingBottom = 2;
            rtsPortraitFrame.Add(rtsPortraitArmTag);
            rtsConsole.Add(rtsPortraitFrame);

            // [Center Column]: Unit Info, Phalanx Formation & Glossy Beveled HP/Morale/Reload Bars ("兵种信息")
            var centerCol = new VisualElement();
            centerCol.style.flexGrow = 1;
            centerCol.style.flexDirection = FlexDirection.Column;
            centerCol.style.marginRight = 10;
            centerCol.style.paddingRight = 10;
            centerCol.style.borderRightWidth = 1;
            centerCol.style.borderRightColor = (Color)new Color32(98, 76, 52, 255);

            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.justifyContent = Justify.SpaceBetween;
            titleRow.style.alignItems = Align.Center;
            titleRow.style.marginBottom = 5;

            rtsName = new Label("");
            rtsName.style.fontSize = 14;
            rtsName.style.unityFontStyleAndWeight = FontStyle.Bold;
            rtsName.style.color = (Color)new Color32(252, 224, 142, 255);
            titleRow.Add(rtsName);

            rtsFormationBadge = new Label("");
            rtsFormationBadge.style.fontSize = 10;
            rtsFormationBadge.style.color = (Color)new Color32(242, 228, 198, 255);
            rtsFormationBadge.style.backgroundColor = (Color)new Color32(54, 38, 26, 255);
            SetBorder(rtsFormationBadge, 1, new Color32(158, 122, 66, 255));
            SetRadius(rtsFormationBadge, 3);
            rtsFormationBadge.style.paddingLeft = 6;
            rtsFormationBadge.style.paddingRight = 6;
            rtsFormationBadge.style.paddingTop = 1;
            rtsFormationBadge.style.paddingBottom = 1;
            titleRow.Add(rtsFormationBadge);
            centerCol.Add(titleRow);

            // Glossy Beveled HP Bar + Morale Bar + Reload Bar
            centerCol.Add(MakeLabeledBar("生命", new Color32(92, 190, 104, 255), out rtsHpFill, out rtsHpText));
            centerCol.Add(MakeLabeledBar("士气", new Color32(88, 162, 232, 255), out rtsMorFill, out rtsMorText));
            rtsReloadTrack = MakeLabeledBar("装填", new Color32(238, 186, 66, 255), out rtsReloadFill, out rtsReloadText);
            centerCol.Add(rtsReloadTrack);

            rtsStatsLine = new Label("");
            rtsStatsLine.style.fontSize = 11;
            rtsStatsLine.style.color = (Color)new Color32(242, 232, 212, 255);
            rtsStatsLine.style.marginTop = 5;
            rtsStatsLine.style.whiteSpace = WhiteSpace.Normal;
            centerCol.Add(rtsStatsLine);
            rtsConsole.Add(centerCol);

            // [Right Column]: Live Embossed Tactical Status Pill + Gilded RTS Command Buttons ("状态")
            var rightCol = new VisualElement();
            rightCol.style.width = 204;
            rightCol.style.flexShrink = 0;
            rightCol.style.flexDirection = FlexDirection.Column;
            rightCol.style.justifyContent = Justify.SpaceBetween;

            var statusTop = new VisualElement();
            statusTop.style.flexDirection = FlexDirection.Row;
            statusTop.style.justifyContent = Justify.SpaceBetween;
            statusTop.style.alignItems = Align.Center;
            statusTop.style.marginBottom = 4;

            var stLbl = new Label("战场态势");
            stLbl.style.fontSize = 10;
            stLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            stLbl.style.color = (Color)new Color32(204, 182, 146, 255);
            statusTop.Add(stLbl);

            var closeBtn = new Button(() => onDeselectCallback?.Invoke()) { text = "×" };
            closeBtn.AddToClassList("town-action");
            closeBtn.style.fontSize = 11;
            closeBtn.style.backgroundColor = (Color)new Color32(54, 38, 30, 255);
            SetBorder(closeBtn, 1, new Color32(150, 118, 72, 255));
            closeBtn.style.paddingLeft = 6;
            closeBtn.style.paddingRight = 6;
            closeBtn.style.paddingTop = 0;
            closeBtn.style.paddingBottom = 0;
            statusTop.Add(closeBtn);
            rightCol.Add(statusTop);

            rtsStatePill = new Label("列阵待命");
            rtsStatePill.style.fontSize = 12;
            rtsStatePill.style.unityFontStyleAndWeight = FontStyle.Bold;
            rtsStatePill.style.unityTextAlign = TextAnchor.MiddleCenter;
            rtsStatePill.style.color = (Color)new Color32(254, 246, 226, 255);
            rtsStatePill.style.backgroundImage = new StyleBackground(BattleArtAtlas.GaugeGloss);
            rtsStatePill.style.unityBackgroundImageTintColor = (Color)new Color32(158, 56, 40, 255);
            SetBorder(rtsStatePill, 1, new Color32(236, 196, 98, 255));
            SetRadius(rtsStatePill, 3);
            rtsStatePill.style.paddingTop = 4;
            rtsStatePill.style.paddingBottom = 4;
            rtsStatePill.style.marginBottom = 4;
            rightCol.Add(rtsStatePill);

            rtsStatusDetail = new Label("");
            rtsStatusDetail.style.fontSize = 10;
            rtsStatusDetail.style.color = (Color)new Color32(212, 194, 168, 255);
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
            row.style.marginBottom = 4;

            var lbl = new Label(title);
            lbl.style.width = 30;
            lbl.style.fontSize = 10;
            lbl.style.color = (Color)new Color32(204, 186, 158, 255);
            row.Add(lbl);

            var track = new VisualElement();
            track.style.flexGrow = 1;
            track.style.height = 10;
            track.style.backgroundColor = (Color)new Color32(12, 9, 8, 255);
            SetBorder(track, 1, new Color32(94, 74, 52, 255));
            SetRadius(track, 2);
            track.style.overflow = Overflow.Hidden;
            fill = new VisualElement();
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(100);
            fill.style.backgroundImage = new StyleBackground(BattleArtAtlas.GaugeGloss);
            fill.style.unityBackgroundImageTintColor = (Color)fillCol;
            track.Add(fill);
            row.Add(track);

            readout = new Label("");
            readout.style.width = 86;
            readout.style.marginLeft = 6;
            readout.style.fontSize = 10;
            readout.style.unityTextAlign = TextAnchor.MiddleRight;
            readout.style.color = (Color)new Color32(238, 224, 198, 255);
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
            float maxTop = Mathf.Max(minTop, Root.layout.height - h - 164f);
            float lx = Mathf.Clamp(desiredLeft, 8f, maxLeft);
            float ty = Mathf.Clamp(desiredTop, minTop, maxTop);
            var candidate = new Rect(lx, ty, w, h);

            float[] dx = { 0f, 0f, 0f, -w * 0.72f, w * 0.72f, 0f };
            float[] dy = { 0f, -(h + 6f), (h + 6f), 0f, 0f, (h + 6f) * 2f };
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
        internal void PinHoverHealthTooltip(
            string title, int currentHp, int maxHp, float hpRatio, float moraleRatio,
            uint teamRgb, Vector2 screen, RtsArmType arm = RtsArmType.Infantry)
        {
            EnsureBattleHud();
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float width = 252f, height = 52f;
            bool bannerActive = battleBanner != null && battleBanner.style.display == DisplayStyle.Flex;
            float roughLeft = Mathf.Clamp(pos.x - width * 0.5f, 12f, Mathf.Max(12f, Root.layout.width - width - 12f));
            float bannerMinTop = bannerActive && roughLeft + width > Root.layout.width * 0.5f - 305f && roughLeft < Root.layout.width * 0.5f + 305f ? 192f : 68f;
            float top = Mathf.Clamp(pos.y - height - 10f, bannerMinTop, Mathf.Max(bannerMinTop, Root.layout.height - height - 170f));
            // Keep hover tooltip completely clear of the left-edge layer/legend sidebar!
            float minLeft = top < 455f ? 102f : (top < 668f ? 332f : 12f);
            float left = Mathf.Clamp(pos.x - width * 0.5f, minLeft, Mathf.Max(minLeft, Root.layout.width - width - 12f));

            hoverTipStripe.style.backgroundColor = RgbColor(teamRgb);
            hoverTipIcon.image = BattleArtAtlas.ArmIcon(arm);
            // Split "Name · Formation" into a bold name line + a muted formation sub-line (no more ellipsis truncation!)
            int sep = title != null ? title.LastIndexOf(" · ", StringComparison.Ordinal) : -1;
            hoverTipTitle.text = sep > 0 ? title.Substring(0, sep) : title;
            hoverTipSub.text = sep > 0 ? title.Substring(sep + 3) : "";
            Visible(hoverTipSub, sep > 0);
            hoverTipHpText.text = $"{currentHp}/{maxHp}";
            hoverTipHpFill.style.width = Length.Percent(Mathf.Clamp01(hpRatio) * 100f);
            hoverTipHpFill.style.unityBackgroundImageTintColor = HpBarColor(hpRatio);
            hoverTipMorFill.style.width = Length.Percent(Mathf.Clamp01(moraleRatio) * 100f);
            hoverTipBox.style.left = Mathf.Round(left);
            hoverTipBox.style.top = Mathf.Round(top);
            hoverTipShownThisFrame = true;
            Visible(hoverTipBox, true);
            hoverTipBox.BringToFront();
        }

        /// <summary>
        /// Paradox CK3-grade Heraldic Army Token (兵牌): sculpted heater shield crest tinted by realm color +
        /// crisp gold arm emblem + bold troop strength + micro-HP bar!
        /// </summary>
        internal void PinArmyCompactChip(
            long corpsId, string armGlyph, int strength, uint realmRgb, bool selected, Vector2 screen, Action onClick,
            RtsArmType arm = RtsArmType.Infantry, float hpRatio = 1f)
        {
            EnsureBattleHud();
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float width = 84f, height = 27f;
            var placed = PlaceNonOverlappingPin(pos.x - width * 0.5f, pos.y - height - 8f, width, height, 66f, 12f);

            int idx = armyChipCount++;
            if (idx == armyChips.Count)
            {
                var box = new VisualElement { pickingMode = PickingMode.Position };
                box.style.position = Position.Absolute;
                box.style.width = width;
                box.style.height = height;
                box.style.flexDirection = FlexDirection.Row;
                box.style.alignItems = Align.Center;
                box.style.backgroundImage = new StyleBackground(BattleArtAtlas.LacquerPanelBg);
                SetBorder(box, 1.5f, new Color32(174, 136, 72, 255));
                SetRadius(box, 3);
                box.style.overflow = Overflow.Visible;

                // Left protruding CK3 Heraldic Heater Shield with overlaid SDF Arm Icon!
                var shieldWrap = new VisualElement { pickingMode = PickingMode.Ignore };
                shieldWrap.style.position = Position.Relative;
                shieldWrap.style.width = 25;
                shieldWrap.style.height = 29;
                shieldWrap.style.marginLeft = -4;
                shieldWrap.style.justifyContent = Justify.Center;
                shieldWrap.style.alignItems = Align.Center;

                var shieldBg = new Image { image = BattleArtAtlas.ShieldPlate, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                shieldBg.style.position = Position.Absolute;
                shieldBg.style.left = 0;
                shieldBg.style.right = 0;
                shieldBg.style.top = 0;
                shieldBg.style.bottom = 0;
                shieldWrap.Add(shieldBg);

                var armIcon = new Image { image = BattleArtAtlas.ArmIcon(RtsArmType.Infantry), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                armIcon.style.width = 15;
                armIcon.style.height = 15;
                armIcon.style.marginBottom = 2;
                shieldWrap.Add(armIcon);
                box.Add(shieldWrap);

                // Right bronze plate: Bold troop strength + sleek micro-HP bar
                var rightPlate = new VisualElement { pickingMode = PickingMode.Ignore };
                rightPlate.style.flexGrow = 1;
                rightPlate.style.paddingLeft = 3;
                rightPlate.style.paddingRight = 5;
                rightPlate.style.justifyContent = Justify.Center;

                var str = new Label("") { pickingMode = PickingMode.Ignore };
                str.style.fontSize = 11;
                str.style.unityFontStyleAndWeight = FontStyle.Bold;
                str.style.unityTextAlign = TextAnchor.MiddleCenter;
                str.style.color = (Color)new Color32(252, 240, 214, 255);
                str.style.marginBottom = 1;
                rightPlate.Add(str);

                var hpTrack = new VisualElement { pickingMode = PickingMode.Ignore };
                hpTrack.style.height = 3;
                hpTrack.style.backgroundColor = (Color)new Color32(14, 10, 8, 240);
                var hpFill = new VisualElement { pickingMode = PickingMode.Ignore };
                hpFill.style.height = Length.Percent(100);
                hpFill.style.backgroundImage = new StyleBackground(BattleArtAtlas.GaugeGloss);
                hpTrack.Add(hpFill);
                rightPlate.Add(hpTrack);
                box.Add(rightPlate);

                var slot = new ArmyChipSlot { Box = box, ShieldBg = shieldBg, ArmIcon = armIcon, Strength = str, HpFill = hpFill };
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); slot.OnClick?.Invoke(); });
                Root.Add(box);
                armyChips.Add(slot);
            }

            var s = armyChips[idx];
            s.OnClick = onClick;
            Color teamCol = RgbColor(realmRgb);
            Color border = selected ? (Color)new Color32(252, 214, 98, 255) : (Color)new Color32(168, 132, 74, 255);
            SetBorder(s.Box, selected ? 2f : 1.5f, border);
            s.ShieldBg.tintColor = Color.Lerp(teamCol, Color.white, 0.14f);
            s.ArmIcon.image = BattleArtAtlas.ArmIcon(arm);
            s.Strength.text = strength.ToString("N0");
            s.HpFill.style.width = Length.Percent(Mathf.Clamp01(hpRatio) * 100f);
            s.HpFill.style.unityBackgroundImageTintColor = HpBarColor(hpRatio);
            s.Box.style.left = Mathf.Round(placed.x);
            s.Box.style.top = Mathf.Round(placed.y);
            Visible(s.Box, true);
        }

        /// <summary>Clickable CK3 crossed-swords / flaming-castle Battle & Siege Medallion on the world map.</summary>
        internal void PinBattleBadge(string title, string sub, bool isSiege, Vector2 screen, Action onClick)
        {
            EnsureBattleHud();
            if (Root.panel == null) return;
            var pos = Local(screen);
            const float width = 238f, height = 48f;
            // Offset cleanly below city nameplates (e.g. 本溪) so siege medallions never crowd city labels!
            var placed = PlaceNonOverlappingPin(pos.x - width * 0.5f, pos.y + 36f, width, height, 66f, 12f);
            float left = placed.x, top = placed.y;

            int idx = battleBadgeCount++;
            if (idx == battleBadges.Count)
            {
                var box = new VisualElement { pickingMode = PickingMode.Position };
                box.style.position = Position.Absolute;
                box.style.width = width;
                box.style.flexDirection = FlexDirection.Row;
                box.style.alignItems = Align.Center;
                box.style.overflow = Overflow.Visible;
                box.style.backgroundImage = new StyleBackground(BattleArtAtlas.LacquerPanelBg);
                SetBorder(box, 2, new Color32(226, 152, 62, 255));
                SetRadius(box, 4);
                box.style.paddingLeft = 6;
                box.style.paddingRight = 8;
                box.style.paddingTop = 5;
                box.style.paddingBottom = 5;

                // Crisp circular heraldic battle medallion on left
                var emblem = new Image { image = BattleArtAtlas.FieldBattleIcon, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                emblem.style.width = 32;
                emblem.style.height = 32;
                emblem.style.marginRight = 7;
                emblem.style.flexShrink = 0;
                box.Add(emblem);

                var textCol = new VisualElement { pickingMode = PickingMode.Ignore };
                textCol.style.flexGrow = 1;
                textCol.style.overflow = Overflow.Hidden;

                var r1 = new VisualElement { pickingMode = PickingMode.Ignore };
                r1.style.flexDirection = FlexDirection.Row;
                r1.style.alignItems = Align.Center;
                r1.style.marginBottom = 2;

                var tag = new Label("") { pickingMode = PickingMode.Ignore };
                tag.style.fontSize = 9;
                tag.style.unityFontStyleAndWeight = FontStyle.Bold;
                tag.style.color = (Color)new Color32(254, 246, 228, 255);
                tag.style.paddingLeft = 4;
                tag.style.paddingRight = 4;
                tag.style.marginRight = 5;
                SetRadius(tag, 2);

                var ttl = new Label("") { pickingMode = PickingMode.Ignore };
                ttl.style.fontSize = 11;
                ttl.style.unityFontStyleAndWeight = FontStyle.Bold;
                ttl.style.color = (Color)new Color32(252, 222, 136, 255);
                ttl.style.overflow = Overflow.Hidden;
                ttl.style.whiteSpace = WhiteSpace.NoWrap;
                ttl.style.textOverflow = TextOverflow.Ellipsis;
                ttl.style.flexShrink = 1;
                r1.Add(tag); r1.Add(ttl);
                textCol.Add(r1);

                var subLbl = new Label("") { pickingMode = PickingMode.Ignore };
                subLbl.style.fontSize = 10;
                subLbl.style.color = (Color)new Color32(228, 210, 186, 255);
                subLbl.style.overflow = Overflow.Hidden;
                subLbl.style.whiteSpace = WhiteSpace.NoWrap;
                subLbl.style.textOverflow = TextOverflow.Ellipsis;
                textCol.Add(subLbl);
                box.Add(textCol);

                var tail = new VisualElement { pickingMode = PickingMode.Ignore };
                tail.style.position = Position.Absolute;
                tail.style.width = 8;
                tail.style.height = 8;
                tail.style.top = -5;
                tail.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(45)));
                box.Add(tail);

                var slot = new BattleBadgeSlot { Box = box, Tail = tail, Emblem = emblem, Tag = tag, Title = ttl, Sub = subLbl };
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); slot.OnClick?.Invoke(); });
                Root.Add(box);
                battleBadges.Add(slot);
            }

            var b = battleBadges[idx];
            b.OnClick = onClick;
            Color accent = isSiege ? (Color)new Color32(236, 156, 62, 255) : (Color)new Color32(228, 86, 66, 255);
            SetBorder(b.Box, 2, accent);
            b.Box.style.borderTopColor = (Color)new Color32(246, 212, 114, 255);
            b.Tail.style.backgroundColor = (Color)new Color32(246, 212, 114, 255);
            b.Tail.style.left = Mathf.Round(Mathf.Clamp(pos.x - left - 4f, 18f, width - 26f));
            b.Emblem.image = isSiege ? BattleArtAtlas.SiegeBattleIcon : BattleArtAtlas.FieldBattleIcon;
            b.Tag.style.backgroundColor = isSiege ? (Color)new Color32(174, 92, 30, 255) : (Color)new Color32(178, 42, 36, 255);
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

            battleBannerIcon.image = BattleArtAtlas.FieldBattleIcon;
            string outcome = battle.Sim.WinnerSide == 0 ? $" · {battle.Sim.AttackerRealm}大胜！"
                : battle.Sim.WinnerSide == 1 ? $" · {battle.Sim.DefenderRealm}大胜！" : "";
            battleTitle.text = $"全战实时野战 · {battle.Sim.AttackerRealm} vs {battle.Sim.DefenderRealm}{outcome}";
            battleLeftLbl.text = $"{battle.Sim.AttackerRealm}  {aAlive:N0}人  士气 {aMor:0}";
            battleRightLbl.text = $"士气 {dMor:0}  {dAlive:N0}人  {battle.Sim.DefenderRealm}";
            battleBarA.style.width = Length.Percent(aPct);
            battleBarA.style.unityBackgroundImageTintColor = RgbColor(battle.Sim.AttackerRgb);
            battleBarB.style.width = Length.Percent(100f - aPct);
            battleBarB.style.unityBackgroundImageTintColor = RgbColor(battle.Sim.DefenderRgb);
            battleTicker.text = $"{battle.Sim.LastTacticalEvent}\n用时 {battle.Sim.Elapsed:0.0}s · 冲锋 {battle.Sim.TotalCharges} · 侧背 {battle.Sim.TotalFlankHits} · 逃兵 {battle.Sim.TotalDeserters}人 · 溃营 {battle.Sim.TotalRouts} · 箭雨 {battle.Sim.TotalArrowVolleys} · 炮击 {battle.Sim.TotalCannonSalvos}";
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

            battleBannerIcon.image = BattleArtAtlas.SiegeBattleIcon;
            battleTitle.text = $"实时攻城战 · {detailView.Site.Name}（进攻方 vs 城内守军）";
            battleLeftLbl.text = $"攻方 {atkRealm}  {atkAlive:N0}人";
            battleRightLbl.text = $"{defAlive:N0}人  守方 {defRealm}";
            battleBarA.style.width = Length.Percent(aPct);
            battleBarA.style.unityBackgroundImageTintColor = RgbColor(atkRgb);
            battleBarB.style.width = Length.Percent(100f - aPct);
            battleBarB.style.unityBackgroundImageTintColor = RgbColor(defRgb);
            string batStatus = sim.SiegeBattery != null && sim.SiegeBattery.Unit.IsAlive
                ? $"敌炮：{RtsUnit.ActionLabel(sim.SiegeBattery.Unit.Action, sim.SiegeBattery.Unit.ReloadProgress)}（已射 {sim.SiegeBattery.SalvosFired} 发）"
                : "敌炮已摧毁";
            battleTicker.text = $"{sim.TacticalBanner} · 封城断道（外部通道已封锁）· {batStatus} · 突围 {sim.SortiesLaunched} 次";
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

            bool inCombat = u.Action is RtsUnitAction.Melee or RtsUnitAction.Charging or RtsUnitAction.Flanking
                or RtsUnitAction.Pursuing or RtsUnitAction.Firing or RtsUnitAction.Disrupted
                or RtsUnitAction.Bracing or RtsUnitAction.SortieEngage or RtsUnitAction.SortieCharge;
            portraitStage?.SyncAndRender(u.Arm, u.TeamRgb, inCombat, dt, u.CultureFamily);

            Color teamCol = RgbColor(u.TeamRgb);
            Color goldTrim = Color.Lerp(teamCol, (Color)new Color32(236, 198, 98, 255), 0.45f);
            SetBorder(rtsPortraitFrame, 2, goldTrim);
            rtsPortraitCrestIcon.image = BattleArtAtlas.ArmIcon(u.Arm);
            rtsPortraitCrest.style.borderTopColor = goldTrim;
            rtsPortraitCrest.style.borderBottomColor = goldTrim;
            rtsPortraitCrest.style.borderLeftColor = goldTrim;
            rtsPortraitCrest.style.borderRightColor = goldTrim;
            rtsPortraitArmTag.text = $"{RtsUnit.ArmLabel(u.Arm)} · {u.RealmName}";

            rtsName.text = u.Name;
            if (orderMode == 0)
            {
                rtsFormationBadge.text = $"阵型：{formationDisplay}";
                SetBorder(rtsFormationBadge, 1, new Color32(158, 122, 66, 255));
            }
            else
            {
                string disTag = u.Action == RtsUnitAction.Routing ? " · 溃散!"
                    : (u.IsDisrupted ? " · 冲乱!" : "");
                rtsFormationBadge.text = $"{RtsUnit.FormationLabel(u.Formation)} · 齐整{(int)u.Cohesion}%{disTag}";
                Color32 badgeBorder = (u.Action == RtsUnitAction.Routing || u.IsDisrupted)
                    ? new Color32(226, 86, 66, 255)
                    : u.Action == RtsUnitAction.Bracing
                        ? new Color32(94, 174, 212, 255)
                        : new Color32(158, 122, 66, 255);
                SetBorder(rtsFormationBadge, 1, badgeBorder);
            }

            rtsHpFill.style.width = Length.Percent(u.HpRatio * 100f);
            rtsHpFill.style.unityBackgroundImageTintColor = HpBarColor(u.HpRatio);
            rtsHpText.text = $"{(int)u.Hp}/{(int)u.MaxHp} ({u.SoldiersAlive}人)";

            rtsMorFill.style.width = Length.Percent(u.MoraleRatio * 100f);
            rtsMorFill.style.unityBackgroundImageTintColor = (u.Action == RtsUnitAction.Routing || u.IsWavering)
                ? (Color)new Color32(232, 76, 62, 255) : (Color)new Color32(92, 168, 238, 255);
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
            rtsStatePill.style.unityBackgroundImageTintColor = (u.Action is RtsUnitAction.Routing or RtsUnitAction.Disrupted)
                ? (Color)new Color32(178, 46, 38, 255)
                : (u.Action is RtsUnitAction.Bracing or RtsUnitAction.Skirmishing)
                    ? (Color)new Color32(44, 102, 128, 255)
                    : inCombat
                        ? (Color)new Color32(166, 62, 42, 255)
                        : (u.Action is RtsUnitAction.Reloading or RtsUnitAction.Aiming)
                            ? (Color)new Color32(146, 108, 38, 255)
                            : (Color)new Color32(52, 102, 70, 255);

            string sideDesc;
            if (orderMode == 0)
            {
                sideDesc = "常人比例方阵 · 随兵力自动略缩";
            }
            else
            {
                string sideLbl = u.Side == 0 ? "进攻方" : "守方";
                string desertionNote = u.DesertersLost > 0
                    ? $" · 已生逃兵 {u.DesertersLost}人"
                    : (u.IsDisrupted ? " · 阵脚动摇易逃兵" : " · 军纪严整");
                sideDesc = $"{sideLbl} · {formationDisplay}{desertionNote}";
            }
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
            b.style.unityFontStyleAndWeight = highlight ? FontStyle.Bold : FontStyle.Normal;
            b.style.marginRight = 4;
            b.style.marginTop = 2;
            b.style.paddingLeft = 7;
            b.style.paddingRight = 7;
            b.style.paddingTop = 2;
            b.style.paddingBottom = 2;
            SetRadius(b, 3);
            if (highlight)
            {
                b.style.backgroundImage = new StyleBackground(BattleArtAtlas.GaugeGloss);
                b.style.unityBackgroundImageTintColor = (Color)new Color32(166, 56, 40, 255);
                SetBorder(b, 1, new Color32(242, 202, 102, 255));
            }
            else
            {
                b.style.backgroundColor = (Color)new Color32(52, 38, 29, 255);
                SetBorder(b, 1, new Color32(146, 114, 70, 255));
            }
            rtsOrdersRow.Add(b);
        }

        internal void DisposeBattleHud()
        {
            portraitStage?.Dispose();
            portraitStage = null;
            BattleArtAtlas.Dispose();
        }

        static void SetBorder(VisualElement el, float width, Color color)
        {
            el.style.borderTopWidth = width;
            el.style.borderBottomWidth = width;
            el.style.borderLeftWidth = width;
            el.style.borderRightWidth = width;
            el.style.borderTopColor = color;
            el.style.borderBottomColor = color;
            el.style.borderLeftColor = color;
            el.style.borderRightColor = color;
        }

        static void SetBorder(VisualElement el, float width, Color32 color) => SetBorder(el, width, (Color)color);

        static void SetRadius(VisualElement el, float r)
        {
            el.style.borderTopLeftRadius = r;
            el.style.borderTopRightRadius = r;
            el.style.borderBottomLeftRadius = r;
            el.style.borderBottomRightRadius = r;
        }

        static Color RgbColor(uint rgb) =>
            (Color)new Color32((byte)((rgb >> 16) & 0xff), (byte)((rgb >> 8) & 0xff), (byte)(rgb & 0xff), 255);

        static Color HpBarColor(float ratio) => ratio > 0.55f
            ? (Color)new Color32(94, 194, 104, 255)
            : ratio > 0.28f
                ? (Color)new Color32(236, 174, 68, 255)
                : (Color)new Color32(226, 76, 62, 255);
    }
}
