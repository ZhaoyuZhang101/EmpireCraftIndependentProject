using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// WorldBox-style standalone centered City Window (点击城市 Nameplate 弹出的独立城市信息窗口):
    ///   - NEVER pops up automatically when zooming close to observe a city (zero visual obstruction!).
    ///   - Opens ONLY when the player clicks a city/village nameplate (or a warehouse), and closes via the
    ///     top-right crimson X button or by clicking the dimmed backdrop.
    ///   - Features a WorldBox-inspired stone-olive beveled frame, left vertical icon tab rail, 3-column hero stat block
    ///     flanking the city's cultural crest banner, horizontal active trait ribbon, categorized trait tile grid,
    ///     and an interactive dark floating trait tooltip card.
    /// </summary>
    internal sealed partial class TownDemoHud
    {
        struct CityTraitSpec
        {
            public string Code;
            public string ShortSub;
            public string Title;
            public string CategoryTag;
            public string Metrics;
            public string Desc;
            public string Foot;
            public Color BgColor;
            public bool Active;
        }

        VisualElement wbBackdrop, wbShell, wbWindow;
        Label wbTitle, wbTitleSub, pioneerNext;
        VisualElement pioneerLadder;
        readonly Label[] pioneerSteps=new Label[PioneerProgress.Count];
        Button wbCloseBtn;
        readonly Button[] wbTabs = new Button[5];
        readonly VisualElement[] wbTabPages = new VisualElement[5];
        int wbActiveTab;

        // Hero 6-stat labels + central crest banner
        Label wbStatPop, wbStatBuildings, wbStatArea, wbStatSuburbs, wbStatOutMig, wbStatTransitOrGarrison;
        Label wbStatTransitKey;
        Button visitStation;
        VisualElement wbEmblemBanner;
        Label wbEmblemGlyph, wbEmblemTag;

        // Horizontal active trait ribbon + categorized trait grid containers
        VisualElement wbRibbon;
        VisualElement wbGridGovernance, wbGridModern, wbGridArchetype;
        Label wbCountGovernance, wbCountModern, wbCountArchetype;

        // Interactive WorldBox floating dark tooltip card
        VisualElement wbTooltip;
        Label wbTipTitle, wbTipIcon, wbTipRarity, wbTipMetrics, wbTipDesc, wbTipFoot;
        string wbPinnedTooltipKey;

        // Storage & Suburb dynamic containers
        readonly Label[] wbResourceVals = new Label[10];
        VisualElement wbSuburbsList;
        Label wbSuburbsSummary, wbAnnexedNote;

        int wbLastSiteKey = int.MinValue;
        int wbLastRefreshHash;
        TownCivilizationDemo wbOwner;

        internal bool IsCityWindowVisible => wbBackdrop != null && wbBackdrop.style.display == DisplayStyle.Flex;
        internal int ActiveCityWindowTab => wbActiveTab;

        void InitializeWorldBoxCityWindow(TownCivilizationDemo owner)
        {
            wbOwner = owner;

            wbBackdrop = new VisualElement { name = "townCityWindowBackdrop", pickingMode = PickingMode.Position };
            wbBackdrop.AddToClassList("wb-backdrop");
            wbBackdrop.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == wbBackdrop)
                {
                    owner.CloseCityWindow();
                    e.StopPropagation();
                }
            });
            wbBackdrop.RegisterCallback<WheelEvent>(e => e.StopPropagation());
            Root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape && owner.IsCityWindowOpen)
                {
                    owner.CloseCityWindow();
                    e.StopPropagation();
                }
            });
            Root.Add(wbBackdrop);

            wbShell = new VisualElement { name = "townCityWindow", pickingMode = PickingMode.Ignore };
            wbShell.AddToClassList("wb-shell");
            wbBackdrop.Add(wbShell);

            // 1) Left-docked vertical icon tab rail (WorldBox signature!)
            var leftRail = new VisualElement { pickingMode = PickingMode.Ignore };
            leftRail.AddToClassList("wb-left-rail");
            wbShell.Add(leftRail);

            var focusBtn = new Button(() =>
            {
                var site = owner.CityWindowSite;
                if (site != null) owner.FocusSite(site);
            }) { text = "⌖", tooltip = "镜头聚焦此城并关闭窗口" };
            focusBtn.name = "townCityWindowFocus";
            focusBtn.AddToClassList("wb-rail-action");
            leftRail.Add(focusBtn);

            string[] tabTitles = { "总览", "特质", "仓兵", "郊区", "人物" };
            string[] tabTips = { "城市总览与市政控制", "城市特质、现代分区与百城形态布局", "城市仓库与守军募兵", "城区人口、撤村并区与外围卫星村镇", "在城人物、亲属与行迹" };
            for (int i = 0; i < wbTabs.Length; i++)
            {
                int idx = i;
                var btn = new Button(() => SelectCityWindowTab(idx)) { text = tabTitles[i], tooltip = tabTips[i] };
                btn.name = "townCityTab" + i;
                btn.AddToClassList("wb-tab");
                leftRail.Add(btn);
                wbTabs[i] = btn;
            }

            // 2) Main stone-olive beveled window frame
            wbWindow = new VisualElement { pickingMode = PickingMode.Position };
            wbWindow.AddToClassList("wb-window");
            wbWindow.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            wbWindow.RegisterCallback<PointerUpEvent>(e => e.StopPropagation());
            wbWindow.RegisterCallback<WheelEvent>(e => e.StopPropagation());
            wbShell.Add(wbWindow);

            // Header bar: centered recessed black title plaque + crimson X close corner
            var header = new VisualElement { pickingMode = PickingMode.Ignore };
            header.AddToClassList("wb-header");
            wbWindow.Add(header);

            var plaque = new VisualElement { pickingMode = PickingMode.Ignore };
            plaque.AddToClassList("wb-title-plaque");
            header.Add(plaque);
            wbTitle = Text(plaque, "wb-title-text");
            wbTitle.name = "townCityWindowTitle";
            wbTitleSub = Text(plaque, "wb-title-sub");

            wbCloseBtn = new Button(owner.CloseCityWindow) { text = "✕", tooltip = "关闭城市窗口" };
            wbCloseBtn.name = "townCityWindowClose";
            wbCloseBtn.AddToClassList("wb-close-btn");
            header.Add(wbCloseBtn);

            // Hero 3-Column Stat Block (Left 3 stats | Center Cultural Emblem Banner | Right 3 stats)
            var hero = new VisualElement { pickingMode = PickingMode.Ignore };
            hero.AddToClassList("wb-hero");
            wbWindow.Add(hero);

            var leftStats = new VisualElement { pickingMode = PickingMode.Ignore };
            leftStats.AddToClassList("wb-stat-col");
            hero.Add(leftStats);
            wbStatPop = AddHeroStat(leftStats, "人口", new Color(0.95f, 0.56f, 0.44f), out _);
            wbStatBuildings = AddHeroStat(leftStats, "建筑", new Color(0.45f, 0.80f, 0.44f), out _);
            wbStatArea = AddHeroStat(leftStats, "占地", new Color(0.92f, 0.78f, 0.38f), out _);
            wbStatBuildings.name="townSurveyCount";
            wbStatArea.name="townSurveyArea";
            wbStatArea.pickingMode=wbStatBuildings.pickingMode=PickingMode.Position;

            var emblemBox = new VisualElement { pickingMode = PickingMode.Ignore };
            emblemBox.AddToClassList("wb-emblem-box");
            hero.Add(emblemBox);
            wbEmblemBanner = new VisualElement { pickingMode = PickingMode.Ignore };
            wbEmblemBanner.AddToClassList("wb-emblem-banner");
            emblemBox.Add(wbEmblemBanner);
            wbEmblemGlyph = Text(wbEmblemBanner, "wb-emblem-glyph");
            wbEmblemTag = Text(wbEmblemBanner, "wb-emblem-tag");

            var rightStats = new VisualElement { pickingMode = PickingMode.Ignore };
            rightStats.AddToClassList("wb-stat-col");
            hero.Add(rightStats);
            wbStatSuburbs = AddHeroStat(rightStats, "卫星村", new Color(0.94f, 0.68f, 0.28f), out _);
            wbStatOutMig = AddHeroStat(rightStats, "郊区外迁", new Color(0.44f, 0.78f, 0.96f), out _);
            wbStatTransitOrGarrison = AddHeroStat(rightStats, "车流/守军", new Color(0.84f, 0.52f, 0.86f), out wbStatTransitKey);

            // Horizontal Active Trait / Feature Icon Ribbon
            wbRibbon = new VisualElement { pickingMode = PickingMode.Ignore };
            wbRibbon.AddToClassList("wb-ribbon");
            wbWindow.Add(wbRibbon);

            // Scrollable Tab Content Well
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("wb-body");
            wbWindow.Add(scroll);
            var body = scroll.contentContainer;

            // --- Tab 0: Overview (Overview + Construction + Municipal & Wall Controls) ---
            var page0 = new VisualElement { pickingMode = PickingMode.Ignore };
            body.Add(page0);
            wbTabPages[0] = page0;

            var secSummary = MakeSection(page0, "营造与城市概况", out _);
            pioneerLadder = new VisualElement { pickingMode = PickingMode.Ignore, name="pioneerStages" };
            pioneerLadder.AddToClassList("town-stage-list");
            secSummary.Add(pioneerLadder);
            for(int i=0;i<pioneerSteps.Length;i++)
            {
                var step=Text(pioneerLadder,"town-stage");
                step.text=PioneerProgress.Label((PioneerStage)i);
                pioneerSteps[i]=step;
            }
            pioneerNext=Text(secSummary,"town-stage-note");
            pioneerNext.name="pioneerNextStep";
            secSummary.Add(realmName);
            secSummary.Add(work);
            secSummary.Add(track);
            secSummary.Add(wallStatus);
            secSummary.Add(urbanStatus);

            var secActions = MakeSection(page0, "市政调度与城防规划", out _);
            secActions.Add(controls);
            secActions.Add(wallControls);

            // --- Tab 1: WorldBox Categorized Traits & 100-City Urban Form Grid ---
            var page1 = new VisualElement { pickingMode = PickingMode.Ignore };
            body.Add(page1);
            wbTabPages[1] = page1;

            var secGov = MakeSection(page1, "城防与秩序", out wbCountGovernance);
            wbGridGovernance = new VisualElement { pickingMode = PickingMode.Ignore };
            wbGridGovernance.AddToClassList("wb-tile-grid");
            secGov.Add(wbGridGovernance);

            var secMod = MakeSection(page1, "现代分区与交通", out wbCountModern);
            visitStation=Action(secMod,"前往火车站",()=>wbOwner.VisitStation(wbOwner.CityWindowSite));
            visitStation.name="townVisitStation";
            visitStation.style.flexShrink=0;
            visitStation.style.height=30;
            visitStation.style.alignSelf=Align.Stretch;
            visitStation.tooltip="在地图上定位本站，查看客运列车及其停靠站台。";
            InitializeLightRailVisit(secMod);
            InitializeRailBoard(secMod);
            wbGridModern = new VisualElement { pickingMode = PickingMode.Ignore };
            wbGridModern.AddToClassList("wb-tile-grid");
            secMod.Add(wbGridModern);

            var secArch = MakeSection(page1, "百城城市布局原型", out wbCountArchetype);
            wbGridArchetype = new VisualElement { pickingMode = PickingMode.Ignore };
            wbGridArchetype.AddToClassList("wb-tile-grid");
            secArch.Add(wbGridArchetype);

            // --- Tab 2: Storage & Garrison Recruitment ---
            var page2 = new VisualElement { pickingMode = PickingMode.Ignore };
            body.Add(page2);
            wbTabPages[2] = page2;

            var secRes = MakeSection(page2, "城市物资仓库", out _);
            var resGrid = new VisualElement { pickingMode = PickingMode.Ignore };
            resGrid.AddToClassList("wb-res-grid");
            secRes.Add(resGrid);
            string[] resNames = { "谷物", "果实", "肉食", "木材", "兽皮", "国库银", "鲜鱼", "石材", "黄金", "铁矿" };
            for (int i = 0; i < resNames.Length; i++)
            {
                var card = new VisualElement { pickingMode = PickingMode.Ignore };
                card.AddToClassList("wb-res-card");
                resGrid.Add(card);
                Text(card, "wb-stat-key").text = resNames[i];
                wbResourceVals[i] = Text(card, "wb-stat-val");
            }

            BuildProvisions(secRes);
            BuildFarmButton(secRes);
            BuildShipmentLedger(page2);
            var secRecruit = MakeSection(page2, "驻军招募与兵员配额", out _);
            secRecruit.Add(recruitment);

            // --- Tab 3: Demographics, Annexation & Suburban Villages ---
            var page3 = new VisualElement { pickingMode = PickingMode.Ignore };
            body.Add(page3);
            wbTabPages[3] = page3;

            var secAnnex = MakeSection(page3, "城区扩张与撤村并区", out _);
            wbAnnexedNote = Text(secAnnex, "town-summary");
            wbAnnexedNote.style.whiteSpace = WhiteSpace.Normal;
            wbSuburbsSummary = Text(secAnnex, "town-secondary");

            var secSubs = MakeSection(page3, "外围郊区卫星村镇名录", out _);
            wbSuburbsList = new VisualElement { pickingMode = PickingMode.Ignore };
            secSubs.Add(wbSuburbsList);
            InitializeCityRegister(body);

            // Interactive WorldBox Floating Dark Tooltip Card (over lower window area!)
            wbTooltip = new VisualElement { name = "townCityTraitTooltip", pickingMode = PickingMode.Ignore };
            wbTooltip.AddToClassList("wb-tooltip");
            wbWindow.Add(wbTooltip);
            wbTipTitle = Text(wbTooltip, "wb-tip-title");
            var tipRow = new VisualElement { pickingMode = PickingMode.Ignore };
            tipRow.AddToClassList("wb-tip-row");
            wbTooltip.Add(tipRow);
            wbTipIcon = Text(tipRow, "wb-tip-icon");
            var tipMeta = new VisualElement { pickingMode = PickingMode.Ignore };
            tipMeta.AddToClassList("wb-tip-meta");
            tipRow.Add(tipMeta);
            wbTipRarity = Text(tipMeta, "wb-tip-rarity");
            wbTipMetrics = Text(tipMeta, "wb-tip-metrics");
            wbTipDesc = Text(wbTooltip, "wb-tip-desc");
            wbTipFoot = Text(wbTooltip, "wb-tip-foot");
            Visible(wbTooltip, false);

            // 3) Right-docked mini quick-action rail (matching WorldBox right-edge mini tabs)
            var rightRail = new VisualElement { pickingMode = PickingMode.Ignore };
            rightRail.AddToClassList("wb-right-rail");
            wbShell.Add(rightRail);
            AddRightBtn(rightRail, "特", "查看城市特质与百城布局", () => SelectCityWindowTab(1));
            AddRightBtn(rightRail, "仓", "查看仓库与募兵", () => SelectCityWindowTab(2));
            AddRightBtn(rightRail, "郊", "查看卫星村镇与人口外迁", () => SelectCityWindowTab(3));

            SelectCityWindowTab(0);
            Visible(wbBackdrop, false);
        }

        static Label AddHeroStat(VisualElement col, string label, Color dotColor, out Label keyLabel)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("wb-stat-row");
            col.Add(row);
            var left = new VisualElement { pickingMode = PickingMode.Ignore };
            left.AddToClassList("wb-stat-left");
            row.Add(left);
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("wb-stat-dot");
            dot.style.backgroundColor = dotColor;
            left.Add(dot);
            keyLabel = Text(left, "wb-stat-key");
            keyLabel.text = label;
            return Text(row, "wb-stat-val");
        }

        static VisualElement MakeSection(VisualElement parent, string title, out Label countLabel)
        {
            var sec = new VisualElement { pickingMode = PickingMode.Ignore };
            sec.AddToClassList("wb-section");
            parent.Add(sec);
            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("wb-sec-head");
            sec.Add(head);
            Text(head, "wb-sec-title").text = title;
            countLabel = Text(head, "wb-sec-count");
            return sec;
        }

        static void AddRightBtn(VisualElement rail, string text, string tip, Action onClick)
        {
            var b = new Button(onClick) { text = text, tooltip = tip };
            b.AddToClassList("wb-right-btn");
            rail.Add(b);
        }

        internal void SelectCityWindowTab(int index)
        {
            wbActiveTab = Mathf.Clamp(index, 0, wbTabs.Length - 1);
            HideTraitTooltip();
            for (int i = 0; i < wbTabs.Length; i++)
            {
                if (wbTabs[i] != null) wbTabs[i].EnableInClassList("wb-tab-active", i == wbActiveTab);
                if (wbTabPages[i] != null) Visible(wbTabPages[i], i == wbActiveTab);
            }
        }

        internal void ShowTraitTooltipByCode(string code)
        {
            wbPinnedTooltipKey = code;
            wbLastRefreshHash = 0;
        }

        void HideTraitTooltip()
        {
            wbPinnedTooltipKey = null;
            if (wbTooltip != null) Visible(wbTooltip, false);
        }

        void ShowTraitTooltip(CityTraitSpec spec)
        {
            if (wbTooltip == null) return;
            wbTipTitle.text = spec.Title;
            wbTipIcon.text = spec.Code;
            wbTipIcon.style.backgroundColor = spec.BgColor;
            wbTipRarity.text = spec.Active ? $"★  {spec.CategoryTag} · 已激活  ★" : $"☆  {spec.CategoryTag} · 未解锁  ☆";
            wbTipMetrics.text = spec.Metrics;
            wbTipDesc.text = spec.Desc;
            wbTipFoot.text = spec.Foot;
            Visible(wbTooltip, true);
        }

        void RefreshWorldBoxWindow(TownSite site, TownSettlement town, TownDemoView view, HarvestStockpile stock)
        {
            if (wbBackdrop == null) return;
            bool open = site != null && town != null;
            Visible(wbBackdrop, open);
            if (!open)
            {
                wbLastSiteKey = int.MinValue;
                HideTraitTooltip();
                return;
            }
            if (wbActiveTab==1) { RefreshLightRailVisit(site); RefreshRailBoard(site); }
            if (wbActiveTab==4) RefreshCityRegister(site);
            if (wbActiveTab==2) { UpdateShipmentLedger(site); UpdateFarmButton(site,town); RefreshProvisions(site,town); }
            if (wbLastSiteKey != site.Key)
            {
                wbLastSiteKey = site.Key;
                wbLastRefreshHash = 0;
                HideTraitTooltip();
            }

            // Header plaque
            bool isCapital = view != null ? view.IsCapitalSeat : (!site.Village && site.City != null && site.City.IsCapital());
            wbTitle.text = site.Name;
            bool founded=town.HasPioneerMilestones;
            var settlement=founded ? town.PioneerGrowth : default;
            Visible(pioneerLadder,founded);
            Visible(pioneerNext,founded);
            if(founded)
            {
                for(int i=0;i<pioneerSteps.Length;i++)
                {
                    pioneerSteps[i].EnableInClassList("town-stage-complete",i<(int)settlement.Stage);
                    pioneerSteps[i].EnableInClassList("town-stage-current",i==(int)settlement.Stage);
                }
                pioneerNext.text=town.NextPioneerWork(settlement,stock?.Wood ?? 0);
            }
            string subRole = founded ? (isCapital ? "国都 · " : "")+settlement.Name : site.Village ? ProvinceSettlementSystem.StageName(site.Rural) : (isCapital ? "国都·首府" : "首府");
            string parentSuffix = site.Village && site.City != null ? $" · 属{site.City.Name}首府" : "";
            wbTitleSub.text = $"{site.Realm} · {subRole}{parentSuffix}";

            // Cultural crest emblem banner color & glyph
            var realmCol = site.City?.Realm?.Color;
            if (realmCol.HasValue && realmCol.Value != 0)
            {
                uint rgb = realmCol.Value;
                Color c = new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
                wbEmblemBanner.style.backgroundColor = Color.Lerp(c, new Color(0.18f, 0.24f, 0.30f), 0.28f);
                wbEmblemBanner.style.borderTopColor = wbEmblemBanner.style.borderBottomColor =
                    wbEmblemBanner.style.borderLeftColor = wbEmblemBanner.style.borderRightColor =
                    Color.Lerp(c, Color.white, 0.45f);
            }
            else
            {
                wbEmblemBanner.style.backgroundColor = new Color(0.20f, 0.46f, 0.68f, 1f);
            }
            wbEmblemGlyph.text = !string.IsNullOrEmpty(site.Name) ? site.Name.Substring(0, 1) : "城";
            wbEmblemTag.text = founded ? settlement.Name : town.IsModernMetropolis ? "现代都市"
                : town.HasRailway ? "工业时代"
                : site.Village ? ProvinceSettlementSystem.StageName(site.Rural)
                : (town.HasHistoricGreatCityFabric && town.HistoricWardCount > 0 ? TownSettlement.HistoricArchetypeName(town.HistoricArchetype) : "大省首府");

            // Hero 6-Stat Block
            int pop = site.Population;
            int totalBuildings = town.Completed
                + (!town.Village && town.UrbanExpansionTier >= 1 ? town.CountCompletedExpansionLots(1) : 0)
                + (!town.Village && town.UrbanExpansionTier >= 2 ? town.CountCompletedExpansionLots(2) : 0)
                + town.CountCompletedReclaimedLots()
                + (town.IsModernMetropolis ? town.ModernSprawlBuildingCount : town.HistoricWardCount);
            int subCount = 0, outMig = 0;
            if (!town.Village && site.City != null)
            {
                foreach (var r in RuralSettlementSystem.InCity(site.City))
                    if (r != null && !r.fort && !r.cleared && r.ruined_at < 0d) subCount++;
                outMig = OverlandEconomyDirector.GetCitySuburbanOutMigrants(site.City.World, site.City.Id);
            }
            wbStatPop.text = pop.ToString("N0");
            var survey=wbOwner.CityMaps?.Access(site.Key);
            bool published=survey is { Pioneer:false };
            Visible(visitStation,published && survey.Station.HasValue);
            visitStation.SetEnabled(wbOwner.MayVisitStation);
            if(published) totalBuildings=survey.Structures;
            double area=published?survey.BuildingFootprint:town.InternalAreaSqM;
            wbStatBuildings.text = totalBuildings.ToString("N0");
            wbStatBuildings.tooltip=published?$"街区实测，另有 {survey.SitesInProgress} 处在建，不计渔船":"据聚落建设账册统计";
            wbStatArea.text = area>10000?$"{area/10000:N2} 公顷":$"{area:N0}㎡";
            wbStatArea.tooltip=published?"已建成建筑的首层占地面积，不含道路与空地":"聚落规划范围面积";
            wbStatSuburbs.text = town.Village ? "-" : subCount.ToString();
            wbStatOutMig.text = town.Village ? (site.Rural != null ? OverlandEconomyDirector.GetSuburbanMigrantsOf(site.City?.World, site.Rural.id).ToString() : "0") : outMig.ToString();
            var streets=wbOwner.InStreets && wbOwner.Streets.Site.Key==site.Key ? wbOwner.Streets : null;
            wbStatTransitOrGarrison.tooltip="";
            if (streets?.Plan.Era>=5)
            {
                wbStatTransitKey.text="车辆/公交";
                wbStatTransitOrGarrison.text=$"{streets.Riders.Count} / {streets.BusCount}";
                wbStatTransitOrGarrison.tooltip="当前街区的通勤车辆与其中的公交车数量，城际货单另计";
            }
            else if (town.IsModernMetropolis && view != null)
            {
                wbStatTransitKey.text = "车流/轻轨";
                wbStatTransitOrGarrison.text = $"{view.ModernVehicleCount} / {view.ModernTramCount}";
            }
            else
            {
                wbStatTransitKey.text = "卫戍驻军";
                int garrison = town.Recruited(TownGuardRole.Infantry) + town.Recruited(TownGuardRole.Archer)
                    + town.Recruited(TownGuardRole.Cavalry) + town.Recruited(TownGuardRole.Artillery);
                wbStatTransitOrGarrison.text = garrison.ToString();
            }

            // Storage tab resource cards
            if (stock != null)
            {
                wbResourceVals[0].text = stock.Grain.ToString("N0");
                wbResourceVals[1].text = stock.Fruit.ToString("N0");
                wbResourceVals[2].text = stock.Meat.ToString("N0");
                wbResourceVals[3].text = stock.Wood.ToString("N0");
                wbResourceVals[4].text = stock.Pelts.ToString("N0");
                var q = town.RecruitmentQuote(TownGuardRole.Archer);
                wbResourceVals[5].text = q.Funds.ToString("N0");
                wbResourceVals[6].text = stock.Fish.ToString("N0");
                wbResourceVals[7].text = stock.Stone.ToString("N0");
                wbResourceVals[8].text = stock.Gold.ToString("N0");
                wbResourceVals[9].text = stock.Iron.ToString("N0");
            }
            else
            {
                for (int i = 0; i < wbResourceVals.Length; i++) wbResourceVals[i].text = "-";
            }
            Visible(recruitment, !town.Village);

            // Rebuild trait ribbon, categorized trait grid & suburb list only when city telemetry hash changes
            int hash = site.Key ^ (totalBuildings * 17) ^ ((int)town.ModernStage * 131) ^ (town.UrbanExpansionTier * 521)
                ^ (town.ModernCbdBlocks * 1013) ^ (town.ModernIndustrialBlocks * 2027) ^ (town.ModernSuburbanFringeBlocks * 4099)
                ^ (town.HistoricWardCount * 5381) ^ ((int)town.HistoricArchetype * 199)
                ^ (town.AnnexedVillageNames.Count * 8191) ^ (subCount * 16381) ^ (outMig * 31) ^ (town.IsNight ? 104729 : 0)
                ^ ((streets?.Riders.Count??0)*7919) ^ ((streets?.BusCount??0)*4127)
                ^ (streets?.ServingRail==true?509:0)
                ^ (wbPinnedTooltipKey != null ? wbPinnedTooltipKey.GetHashCode() : 0);
            if (hash == wbLastRefreshHash) return;
            wbLastRefreshHash = hash;

            RebuildCityTraitsAndSuburbs(site, town, view, subCount, outMig);
        }

        void RebuildCityTraitsAndSuburbs(TownSite site, TownSettlement town, TownDemoView view, int subCount, int outMig)
        {
            var govSpecs = new List<CityTraitSpec>
            {
                new CityTraitSpec
                {
                    Code = "文保", ShortSub = "古城遗址", Title = "古城墙 · 文物保护遗址", CategoryTag = "历史文脉",
                    Metrics = town.WallsAreCeremonial
                        ? $"城门: 永久敞开  |  已拆穿模旧垣: {town.CountDemolishedClippingWallSections()} 段"
                        : $"现有城墙: {town.ActiveWallEraCount} 重",
                    Desc = "步入现代都市后，与现代大道和新区建筑冲突的旧外城墙段已自动拆除让路，完整保留的内环古城墙转型为历史文保遗址，城门昼夜常开。",
                    Foot = "参考西安、南京、北京等古城现代化改造中的遗址分段保护规律。",
                    BgColor = new Color(0.56f, 0.42f, 0.24f), Active = town.WallsAreCeremonial
                },
                new CityTraitSpec
                {
                    Code = "石垣", ShortSub = "多重城防", Title = "多层城墙与瓮城防线", CategoryTag = "古典城防",
                    Metrics = $"城墙重数: {town.ActiveWallEraCount}  |  扩展期数: {town.UrbanExpansionTier + 1}",
                    Desc = "古典与中世纪城市依托石砌城垣、瓮城与护城河抵御围城与敌军突袭，战时可闭门坚守。",
                    Foot = "随城市扩张可逐期营建中城与外城城垣。",
                    BgColor = new Color(0.42f, 0.46f, 0.48f), Active = !town.WallsAreCeremonial && town.FortificationsStarted
                },
                new CityTraitSpec
                {
                    Code = "不夜", ShortSub = "城市夜景", Title = "电灯夜景与不夜夜市", CategoryTag = "都市活力",
                    Metrics = $"夜生活阶段: {town.NightLifeLabel}",
                    Desc = "路灯与商业科技解除古代宵禁，夜晚街道人行道灯火通明、商铺不歇，形成繁华的现代都市夜景。",
                    Foot = "古代未解锁照明与商贸科技前，入夜实行严格宵禁。",
                    BgColor = new Color(0.74f, 0.48f, 0.18f), Active = town.HasNightMarket || town.IsModernMetropolis
                },
                new CityTraitSpec
                {
                    Code = "临海", ShortSub = "滨海地形", Title = "临海港城 · 沿岸形态", CategoryTag = "地理格局",
                    Metrics = $"地形类型: {town.TerrainArchetype}",
                    Desc = "城市依海岸线或水系自然退让，路网与超级街区只向干地方向延展，避免生硬填海断崖。",
                    Foot = "自动适配临海、沿河、岛屿与内陆平原地貌。",
                    BgColor = new Color(0.20f, 0.48f, 0.62f), Active = town.TerrainArchetype == TownTerrainArchetype.Coastal || town.TerrainArchetype == TownTerrainArchetype.Island
                },
                new CityTraitSpec
                {
                    Code = "古都", ShortSub = town.HasHistoricGreatCityFabric && town.HistoricWardCount > 0 ? TownSettlement.HistoricArchetypeName(town.HistoricArchetype) : "古典大城",
                    Title = !string.IsNullOrEmpty(town.HistoricCityStyleLabel) ? $"古代大城 · {town.HistoricCityStyleLabel}" : "古代/中世纪历史大城形态",
                    CategoryTag = "历史规划 · 因地制宜",
                    Metrics = $"外郭坊区: {town.HistoricWardCount}  |  地标: {town.HistoricLandmarkCount}  |  虹桥/港埠: {town.HistoricCanalBridgeCount}/{town.HistoricHarborQuayCount}",
                    Desc = "综合 360° 地形地貌与文明谱系，自主生成唐式棋盘里坊、宋式运河御街、拜占庭梅塞列柱港都、阿拔斯同心圆城、欧陆放射城堡或帕拉迪三重巨墙（玛利亚/罗塞/希娜）等经典古都格局。",
                    Foot = "进入现代时代后，外郭坊区自然迭代为现代都市街区，核心古垣保留为文保遗址。",
                    BgColor = new Color(0.62f, 0.34f, 0.24f), Active = town.HasHistoricGreatCityFabric && town.HistoricWardCount > 0
                }
            };

            var streets=wbOwner.InStreets && wbOwner.Streets.Site.Key==site.Key ? wbOwner.Streets : null;
            bool liveRoads=streets?.Plan.Era>=5;
            var modSpecs = new List<CityTraitSpec>
            {
                new CityTraitSpec
                {
                    Code = "CBD", ShortSub = $"商务 {town.ModernCbdBlocks}", Title = "集聚商务中心 (CBD)", CategoryTag = "核心分区",
                    Metrics = $"CBD 超级街区: {town.ModernCbdBlocks}  |  新区建筑: {town.ModernSprawlBuildingCount}",
                    Desc = "摩天玻璃塔楼与大型购物中心集中成团耸立于主干道与中心板块，形成清晰的现代都市天际线峰顶。",
                    Foot = "参照全球百城单核/多核 CBD 集聚规律，不向郊区均摊摩天楼。",
                    BgColor = new Color(0.22f, 0.44f, 0.68f), Active = town.ModernCbdBlocks > 0
                },
                new CityTraitSpec
                {
                    Code = "物流", ShortSub = $"产业 {town.ModernIndustrialBlocks}", Title = "铁路旁工业与仓储物流带", CategoryTag = "产城融合",
                    Metrics = $"工业物流街区: {town.ModernIndustrialBlocks} 处",
                    Desc = "紧贴城际铁路站与外环高速的大跨度白/蓝顶仓储厂房与集装箱货运区，支撑特大都市供应链运转。",
                    Foot = "对应芝加哥、东京湾、上海、西安与墨西哥城外环铁路物流带。",
                    BgColor = new Color(0.32f, 0.50f, 0.64f), Active = town.ModernIndustrialBlocks > 0
                },
                new CityTraitSpec
                {
                    Code = "城郊", ShortSub = $"过渡 {town.ModernSuburbanFringeBlocks}", Title = "外环外有机羽化城郊带", CategoryTag = "城乡过渡",
                    Metrics = $"城郊低密街区: {town.ModernSuburbanFringeBlocks}  |  公园科教: {town.ModernCivicParkBlocks}",
                    Desc = "环城高速外侧由低矮坡顶草坪联排与无硬框绿带住宅构成，使都市边缘柔和消融进自然田野。",
                    Foot = "彻底消除生硬高层棋盘边缘，还原 Google Earth 城乡密度梯度。",
                    BgColor = new Color(0.28f, 0.56f, 0.34f), Active = town.ModernSuburbanFringeBlocks > 0
                },
                new CityTraitSpec
                {
                    Code = "路网", ShortSub = "市内通勤", Title = "现代街道与公交", CategoryTag = "现代路网",
                    Metrics = liveRoads ? $"街区车流 {streets.Riders.Count} 辆  ·  公交 {streets.BusCount} 辆"
                        : view!=null ? $"在途车流 {view.ModernVehicleCount} 辆" : "放大到街区查看车流",
                    Desc = "市内车辆沿实际车道靠右行驶，在斑马线前让行。公交车在有连续人行道的路段停靠。",
                    Foot = "悬停查看车速和载客情况。这里按城区人口抽样显示通勤车辆，货运数量请查物流账本。",
                    BgColor = new Color(0.36f, 0.38f, 0.44f), Active = liveRoads || town.IsModernMetropolis
                },
                new CityTraitSpec
                {
                    Code = "铁路", ShortSub = "客运", Title = "城市客运铁路", CategoryTag = "公共交通",
                    Metrics = streets?.ServingRail==true
                        ? $"{(streets.Railway.Modern?"市郊电车":"蒸汽客车")} · 行车区间 {streets.Railway.East-streets.Railway.West:N0} 米"
                        : view!=null ? $"运行列车 {view.ModernTramCount} 列" : "在车站附近观察列车",
                    Desc = "列车沿穿过本站的连续铁路行驶，在站台停靠，抵达线路尽头后折返。",
                    Foot = "放大到站台可以看到乘客上下车。市内客运按街景抽样展示。",
                    BgColor = new Color(0.26f, 0.58f, 0.46f), Active = streets?.ServingRail==true ||
                        view!=null && town.IsModernMetropolis && view.ModernTramCount>0
                },
                new CityTraitSpec
                {
                    Code = "并村", ShortSub = $"卫星 {subCount}", Title = "撤村并区与郊区人口外迁", CategoryTag = "都市圈演进",
                    Metrics = $"已并入原村: {town.AnnexedVillageNames.Count}  |  卫星村镇: {subCount}  |  外迁: {outMig}人",
                    Desc = "现代都市扩张吞并近郊村落并保留其人口与物资，同时随城市成熟在外围涌现新卫星村镇承接城区外溢人口。",
                    Foot = "卫星村落迁入满 72 人后自动晋升为卫星小镇。",
                    BgColor = new Color(0.68f, 0.42f, 0.24f), Active = town.AnnexedVillageNames.Count > 0 || subCount > 0
                }
            };

            string arch = town.ModernArchetypeLabel ?? "";
            var archSpecs = new List<CityTraitSpec>
            {
                new CityTraitSpec
                {
                    Code = "东亚", ShortSub = "超级街区", Title = "东亚多中心超级街区型", CategoryTag = "百城形态 · 30城样本",
                    Metrics = "代表: 西安 · 北京 · 上海 · 东京 · 首尔",
                    Desc = "古城核心 + 集聚玻璃 CBD + 南北向行列式高层板楼小区 + 同心环路 + 铁路旁蓝白顶产业物流园。",
                    Foot = "当前城市文化自动匹配东亚现代都市形态原型。",
                    BgColor = new Color(0.64f, 0.30f, 0.28f), Active = town.IsModernMetropolis && arch.Contains("东亚")
                },
                new CityTraitSpec
                {
                    Code = "欧陆", ShortSub = "围合街区", Title = "欧洲历史核心 + 围合街区型", CategoryTag = "百城形态 · 25城样本",
                    Metrics = "代表: 巴黎 · 巴塞罗那 · 伦敦 · 维也纳 · 柏林",
                    Desc = "老城核与均质 6–7 层锌灰/陶红斜顶围合中庭街区为主，现代 CBD 独立成团位于内环外侧。",
                    Foot = "欧陆/地中海/斯拉夫文化圈自动启用该现代都市形态。",
                    BgColor = new Color(0.30f, 0.42f, 0.64f), Active = town.IsModernMetropolis && arch.Contains("欧陆")
                },
                new CityTraitSpec
                {
                    Code = "北美", ShortSub = "网格草坪", Title = "北美网格 + 紧致 CBD + 草坪郊区型", CategoryTag = "百城形态 · 20城样本",
                    Metrics = "代表: 纽约 · 芝加哥 · 多伦多 · 洛杉矶 · 休斯敦",
                    Desc = "极紧致摩天 CBD 峰顶跨越快速路后骤降为中低层与大片绿草坪独栋郊区，铁路货运旁广布白色仓库。",
                    Foot = "北美/新大陆文化圈自动启用该现代都市形态。",
                    BgColor = new Color(0.28f, 0.52f, 0.56f), Active = town.IsModernMetropolis && arch.Contains("北美")
                },
                new CityTraitSpec
                {
                    Code = "庭院", ShortSub = "轴线密毯", Title = "中东/热带轴线 + 暖顶庭院型", CategoryTag = "百城形态 · 25城样本",
                    Metrics = "代表: 迪拜 · 墨西哥城 · 圣保罗 · 新加坡 · 悉尼",
                    Desc = "沿主轴与滨海高速耸立现代塔楼与超大商业综合体，周围铺开暖色高密中低层庭院与渐变城郊。",
                    Foot = "中东/拉美/南亚/非洲文化圈自动启用该现代都市形态。",
                    BgColor = new Color(0.66f, 0.50f, 0.24f), Active = town.IsModernMetropolis && arch.Contains("庭院")
                }
            };

            // Populate top horizontal active trait ribbon
            wbRibbon.Clear();
            void AddToRibbon(List<CityTraitSpec> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var spec = list[i];
                    if (!spec.Active) continue;
                    var b = new Button(() =>
                    {
                        if (wbPinnedTooltipKey == spec.Code) HideTraitTooltip();
                        else { wbPinnedTooltipKey = spec.Code; ShowTraitTooltip(spec); }
                    }) { text = spec.Code };
                    b.AddToClassList("wb-badge");
                    b.style.backgroundColor = spec.BgColor;
                    b.style.borderTopColor = b.style.borderBottomColor = b.style.borderLeftColor = b.style.borderRightColor =
                        Color.Lerp(spec.BgColor, Color.white, 0.42f);
                    b.RegisterCallback<PointerEnterEvent>(_ => ShowTraitTooltip(spec));
                    b.RegisterCallback<PointerLeaveEvent>(_ => { if (wbPinnedTooltipKey == null) Visible(wbTooltip, false); });
                    wbRibbon.Add(b);
                }
            }
            AddToRibbon(govSpecs);
            AddToRibbon(modSpecs);
            AddToRibbon(archSpecs);
            if (wbRibbon.childCount == 0)
            {
                var empty = Text(wbRibbon, "wb-stat-key");
                empty.text = "基础聚落 · 随城市扩张与科技进步逐步解锁都市特质";
            }

            // Populate Tab 1 categorized grids
            FillTraitGrid(wbGridGovernance, wbCountGovernance, govSpecs);
            FillTraitGrid(wbGridModern, wbCountModern, modSpecs);
            FillTraitGrid(wbGridArchetype, wbCountArchetype, archSpecs);

            // Re-apply pinned tooltip if requested (e.g., programmatic inspection)
            if (!string.IsNullOrEmpty(wbPinnedTooltipKey))
            {
                bool found = false;
                foreach (var list in new[] { govSpecs, modSpecs, archSpecs })
                    foreach (var sp in list)
                        if (sp.Code == wbPinnedTooltipKey) { ShowTraitTooltip(sp); found = true; break; }
                if (!found) HideTraitTooltip();
            }

            // Populate Tab 3 Demographics, Annexation, Engulfed Villages & Twin-City Conurbation
            string conurbText = town.ConurbationPartnerNames.Count > 0
                ? $"\n已形成跨城连片都市圈：{site.Name}—{string.Join("—", town.ConurbationPartnerNames)}都市圈"
                : "";
            string engulfedText = town.EngulfedVillageNames.Count > 0
                ? $"\n城区已包裹内嵌周边村镇：{string.Join("、", town.EngulfedVillageNames)}"
                : "";
            wbAnnexedNote.text = (town.AnnexedVillageNames.Count > 0
                ? $"已撤村并区原村落（人口与库存已并入主城）：{string.Join("、", town.AnnexedVillageNames)}"
                : (town.Village ? "当前为郊区卫星村落，通过高速公路直连主城。" : "尚未发生撤村并区（现代都市扩张时将自动吞并近郊 3.25 格内村落）。"))
                + engulfedText + conurbText;
            string warCaptureText = "";
            if (site.City != null && site.City.HasOccupiedZones())
            {
                var st = ProvinceSettlementSystem.EvaluateCaptureStatus(site.City);
                if (st.TotalSettlements > 0)
                    warCaptureText = $"  |  战时聚落沦陷 {st.OccupiedByHostiles}/{st.TotalSettlements}" +
                        (st.CapitalOnly ? "（仅首府，克首府即全控）" : "（须全占全部聚落含村庄方控全境）");
            }
            wbSuburbsSummary.text = town.Village
                ? $"当前等级：{ProvinceSettlementSystem.StageName(site.Rural)} · 常住人口 {site.Population:N0} 人 · 归属首府：{site.City?.Name ?? "无"}{warCaptureText}"
                : $"{(town.HasPioneerMilestones ? town.PioneerRank : "首府")}人口 {site.Population:N0} 人  |  下辖聚落/县城 {subCount} 处  |  累计外迁落户 {outMig} 人{warCaptureText}";

            wbSuburbsList.Clear();
            if (!town.Village && site.City != null)
            {
                int listed = 0;
                foreach (var r in RuralSettlementSystem.InCity(site.City))
                {
                    if (r == null || r.fort || r.cleared || r.ruined_at >= 0d) continue;
                    listed++;
                    var rCopy = r;
                    int rPop = OverlandEconomyDirector.GetSuburbanPopulation(site.City.World, r, site.City);
                    int rMig = OverlandEconomyDirector.GetSuburbanMigrantsOf(site.City.World, r.id);
                    var rZone = site.City.World?.CellAt(r.x, r.y)?.Zone;
                    var rOcc = rZone != null ? site.City.GetTileZoneOccupier(rZone) : null;
                    string occTag = rOcc != null ? $" [敌占:{rOcc.Name}]" : "";
                    var row = new VisualElement { pickingMode = PickingMode.Ignore };
                    row.AddToClassList("wb-sub-row");
                    wbSuburbsList.Add(row);
                    var info = Text(row, "town-summary");
                    info.text = $"{RuralSettlementSystem.Label(r)}　({ProvinceSettlementSystem.StageName(r)})　人口 {rPop}（外迁 {rMig}）{occTag}";
                    var jump = Action(row, "聚焦", () =>
                    {
                        var foundSite = wbOwner?.FindSiteForRural(rCopy.id);
                        if (foundSite != null) wbOwner.FocusSite(foundSite);
                    });
                    jump.style.marginTop = 0;
                    jump.style.marginBottom = 0;
                }
                if (listed == 0)
                    Text(wbSuburbsList, "town-secondary").text = "大省内暂无其他下辖聚落（当前仅有首府，扩张自然省块后将逐步演化聚落→村庄→小镇→小城→大城）。";
            }
            else if (town.Village && site.City != null)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("wb-sub-row");
                wbSuburbsList.Add(row);
                Text(row, "town-summary").text = $"归属首府：{site.City.Name}（首府人口 {site.City.PopulationCount():N0}）";
                Action(row, "打开首府窗口", () =>
                {
                    var parentSite = wbOwner?.FindSiteForCity(site.City.Id);
                    if (parentSite != null) wbOwner.OpenCityWindow(parentSite);
                });
            }
        }

        void FillTraitGrid(VisualElement grid, Label counter, List<CityTraitSpec> specs)
        {
            grid.Clear();
            int activeCount = 0;
            for (int i = 0; i < specs.Count; i++)
            {
                var spec = specs[i];
                if (spec.Active) activeCount++;
                var tile = new Button(() =>
                {
                    if (wbPinnedTooltipKey == spec.Code) HideTraitTooltip();
                    else { wbPinnedTooltipKey = spec.Code; ShowTraitTooltip(spec); }
                });
                tile.AddToClassList("wb-trait-tile");
                tile.AddToClassList(spec.Active ? "wb-trait-tile-on" : "wb-trait-tile-off");
                tile.style.backgroundColor = spec.BgColor;
                Text(tile, "wb-tile-code").text = spec.Code;
                Text(tile, "wb-tile-sub").text = spec.ShortSub;
                tile.RegisterCallback<PointerEnterEvent>(_ => ShowTraitTooltip(spec));
                tile.RegisterCallback<PointerLeaveEvent>(_ => { if (wbPinnedTooltipKey == null) Visible(wbTooltip, false); });
                grid.Add(tile);
            }
            counter.text = $"{activeCount}/{specs.Count}";
        }
    }
}
