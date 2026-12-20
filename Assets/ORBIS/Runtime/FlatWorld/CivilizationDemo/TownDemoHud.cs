using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoHud
    {
        const float CityPinHeight = 24f;
        internal const float CityPinRowSpacing = CityPinHeight + 2f;
        public readonly VisualElement Root;
        readonly VisualElement status, inspector, fill, track, controls;
        readonly Label name, realmName, work, personName, personInfo, personTask, personLoads, selected;
        readonly Button pause, rate, restart;
        readonly Label wallStatus, urbanStatus;
        readonly VisualElement wallControls, guardControls;
        readonly Button buildWall, expandCity, demolishWall;
        readonly Button changeShift, autoPost, wallDrill;
        readonly Button[] guardRoles = new Button[(int)TownGuardRole.Artillery + 1];
        readonly VisualElement recruitment;
        readonly Button[] recruitButtons = new Button[3];
        readonly Label[] recruitCosts = new Label[3];
        readonly Button[] gates = new Button[TownFortifications.Sides];
        readonly List<Label> cities = new List<Label>(), parties = new List<Label>();
        readonly List<DebateBubbleSlot> debateBubbles = new List<DebateBubbleSlot>();
        readonly List<Rect> occupied = new List<Rect>();
        int cityCount, partyCount, bubbleCount;
        TownSite contextSite;
        int contextPopulation;
        string contextStage;
        readonly List<Label> stageBadges = new List<Label>();
        bool contextCapital;

        sealed class DebateBubbleSlot
        {
            public VisualElement Container;
            public VisualElement Tail;
            public Label Tag;
            public Label Title;
            public Label Sub;
            public Action OnClick;
        }

        public TownDemoHud(VisualElement viewport, TownCivilizationDemo owner)
        {
            Root = new VisualElement { name = "townMapLayer", pickingMode = PickingMode.Ignore };
            Root.AddToClassList("town-screen");
            Root.styleSheets.Add(Resources.Load<StyleSheet>("ORBIS/CivilizationDemo/TownDemo"));
            viewport.Insert(0, Root);
            status = Box(Root, "town-status");
            realmName = Text(status, "town-context");
            name = Text(status, "town-title");
            work = Text(status, "town-work");
            track = Box(status, "town-track"); fill = Box(track, "town-fill");
            controls = Box(status, "town-controls");
            Action(controls, "仓库·募兵", owner.ToggleWarehouse).name = "townRecruitMenu";
            pause = Action(controls, "暂停劳作", owner.TogglePause);
            rate = Action(controls, "1×", owner.CycleRate);
            restart = Action(controls, "从议事厅重建", owner.Restart);
            var panorama = Action(controls, "城郭全景", owner.OpenCityPanorama);
            panorama.name = "townCityPanorama";
            panorama.tooltip = "按真实尺度看整座城的街巷、街区和房屋，并可回看它各个时期的样子";
            // the same, pinned under a town's name on the map (towns are flat street maps there)
            panoramaPin = new Button(owner.OpenCityPanorama) { text = "城郭全景", name = "townCityPanoramaPin", tooltip = panorama.tooltip };
            panoramaPin.AddToClassList("town-action");
            panoramaPin.style.position = Position.Absolute; panoramaPin.style.display = DisplayStyle.None;
            Root.Add(panoramaPin);
            wallStatus = Text(status, "town-secondary");
            urbanStatus = Text(status, "town-secondary");
            urbanStatus.style.whiteSpace = WhiteSpace.Normal;
            wallControls = Box(status, "town-controls");
            wallControls.style.flexWrap = Wrap.Wrap;
            buildWall = Action(wallControls, "修筑城墙", () =>
            {
                var town = owner.ActiveUiTown;
                if (town == null) return;
                if (town.FortificationsStarted) town.TryUpgradeFortifications();
                else town.StartFortifications();
            });
            buildWall.name = "townBuildWall";
            expandCity = Action(wallControls, "规划扩建", owner.ExpandCity);
            expandCity.name = "townExpandCity";
            demolishWall = Action(wallControls, "拆旧内墙拓地", owner.DemolishOldWall);
            demolishWall.name = "townDemolishWall";
            demolishWall.tooltip = "拆除旧内墙辟为通衢新坊，扩大城内可用面积与建筑容量";
            for (int side = 0; side < gates.Length; side++)
            {
                int gate = side;
                gates[side] = Action(wallControls, "", () =>
                {
                    var town = owner.ActiveUiTown;
                    if (town != null) town.SetGateClosed(gate, !town.GateClosed(gate));
                });
                gates[side].name = "townGate" + side;
            }
            wallDrill = Action(wallControls, "城防演练", owner.ToggleWallDrill);
            wallDrill.name = "townWallDrill";
            inspector = Box(Root, "town-inspector");
            var row = Box(inspector, "town-row");
            personName = Text(row, "town-actor-title");
            Action(row, "关闭", owner.ClearSelection);
            personInfo = Text(inspector, "town-summary");
            personTask = Text(inspector, "town-work");
            personLoads = Text(inspector, "town-secondary");
            recruitment = Box(inspector,"town-recruitment");
            for (int i=0; i<recruitButtons.Length; i++)
            {
                var role=(TownGuardRole)((int)TownGuardRole.Archer+i);
                var line=Box(recruitment,"town-row");
                line.style.flexWrap=Wrap.Wrap;
                recruitButtons[i]=Action(line,"招募"+TownSettlement.RoleName(role),()=>owner.Recruit(role));
                recruitButtons[i].name="townRecruit"+role;
                recruitCosts[i]=Text(line,"town-secondary");
                recruitCosts[i].style.whiteSpace=WhiteSpace.Normal;
            }
            recruitment.RegisterCallback<PointerDownEvent>(e=>e.StopPropagation());
            guardControls = Box(inspector, "town-controls");
            guardControls.style.flexWrap=Wrap.Wrap;
            for (int i = 0; i < guardRoles.Length; i++)
            {
                var role = (TownGuardRole)i;
                bool field=TownSettlement.IsFieldTroop(role);
                guardRoles[i] = Action(guardControls, i == 0 ? "恢复原职" : field ? "编入"+TownSettlement.RoleName(role) : "派作步哨",
                    () => { if (field) owner.AssignFieldTroop(role); else owner.AssignGuard(role); });
                guardRoles[i].name = (field ? "townField" : "townGuard") + role;
            }
            changeShift = Action(guardControls, "", owner.ChangeShift);
            changeShift.name = "townGuardShift";
            autoPost = Action(guardControls, "恢复自动驻防", owner.AutoWallPost);
            autoPost.name = "townAutoWallPost";
            guardControls.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            selected = Text(Root, "town-person-pin");
            InitializeProfile(owner);
            InitializeScholarCard();
            InitializeWorldBoxCityWindow(owner);
            Visible(status, false); Visible(inspector, false); Visible(selected, false);
            // Let unadorned map pixels and party tags use native gestures; city nameplates & standalone window catch clicks.
            controls.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            wallControls.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            row.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
        }

        static VisualElement Box(VisualElement parent, string cls)
        {
            var el = new VisualElement { pickingMode = PickingMode.Ignore }; el.AddToClassList(cls);
            parent.Add(el); return el;
        }

        static Label Text(VisualElement parent, string cls)
        {
            var el = new Label { pickingMode = PickingMode.Ignore }; el.AddToClassList(cls);
            parent.Add(el); return el;
        }

        static Button Action(VisualElement parent, string title, Action callback)
        {
            var button = new Button(callback) { text = title };
            button.AddToClassList("town-action"); parent.Add(button); return button;
        }

        static void Visible(VisualElement el, bool visible)
        {
            var value = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (el.style.display.value != value || el.style.display.keyword != StyleKeyword.Undefined) el.style.display = value;
        }

        readonly Button panoramaPin;

        public float RegionalCityLabelOffset(Vector2 screen, TownSettlement town, FlatScrollNavigator nav, CityMapLayer maps)
        {
            if (town?.PioneerFounded != true || (!town.HasTentCamp && town.MaterializedLotCount == 0) || Root.panel == null) return 0;
            // Reserve the actual projected space of the settlement and keep
            // the shortcut above its northern entrance as the walls grow.
            float y=Local(screen).y;
            float lift=38;
            if (town.Site!=null && nav.TryProjectLocationToScreen(town.Site.Location,out var centre))
            {
                float r=town.UsesPioneerCamp ? PioneerCityFootprint.For(town).HalfExtent :
                    Mathf.Max(22,(maps?.StreetRadius(town.Site.Key)??0)/1.25f);
                if (nav.TryProjectLocationToScreen(town.Site.Offset(new Vector2(0,r)),out var north))
                {
                    float reach=(Local(north)-Local(centre)).magnitude;
                    lift=Mathf.Clamp(36+reach-(Local(centre).y-y),38,Mathf.Max(38,Root.layout.height*.32f));
                }
            }
            return y>=lift+28 ? -lift : lift+31;
        }

        public void PinPanorama(Vector2 screen, bool show, float drop = 0)
        {
            if (!show || Root.panel == null || wbOwner.IsCityWindowOpen) { Visible(panoramaPin, false); return; }
            var pos = Local(screen);
            panoramaPin.style.left = pos.x - 40; panoramaPin.style.top = pos.y + 4 + drop;
            Visible(panoramaPin, true);
        }

        public void BeginPins()
        {
            monarchPinned = false;
            streetPersonPinned = false;
            cityCount = partyCount = bubbleCount = 0;
            scholarOnScreen = false;
            occupied.Clear();
        }

        Vector2 Local(Vector2 screen)
        {
            // Invert FlatWorldApp.ScreenPoint, including when the live panel targets a differently sized texture.
            var panelRoot = Root.panel.visualTree;
            var size = panelRoot.contentRect.size;
            var point = panelRoot.LocalToWorld(new Vector2(screen.x * size.x / Mathf.Max(1,Screen.width),
                (1f-screen.y / Mathf.Max(1,Screen.height))*size.y));
            return Root.WorldToLocal(point);
        }

        void BindCityPinLabel(Label label)
        {
            label.pickingMode = PickingMode.Position;
            label.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 0 && label.userData is Action) e.StopPropagation();
            });
            label.AddManipulator(new Clickable(() =>
            {
                if (label.userData is Action onClick) onClick();
            }));
        }

        public void PinCity(TownSite site, Vector2 screen, float lift, Action onClick, TownSettlement town = null)
        {
            if (site == null || Root.panel == null) return;
            string rank = town?.HasPioneerMilestones == true ? town.PioneerRank : null;
            PinInternal(true, site.Name, screen, lift, null, onClick, site.Key, rank, site.Village ? site : null);
        }

        public void Pin(bool isCity, string caption, Vector2 screen, float lift, AW3ScholarJourneyRecord journey = null) =>
            PinInternal(isCity, caption, screen, lift, journey, null, 0);

        internal void PinHousehold(NotableLife life,string caption,Vector2 screen) =>
            PinInternal(false,caption,screen,14f,life,null,0);

        void PinInternal(bool isCity, string caption, Vector2 screen, float lift, object journey, Action onCityClick, int cityKey, string stage = null, TownSite village = null)
        {
            // A pooled label may be created after the city window and draw over
            // its controls. Leave the pool idle for the lifetime of the modal.
            if (Root.panel == null || wbOwner.IsCityWindowOpen) return;
            bool scholar = journey != null;
            var pos = Local(screen);
            pos.y += lift;
            float width = scholar ? 160 : Mathf.Clamp(caption.IndexOf('\n') >= 0 ? 104 : caption.Length * 14 + 18, 44, 155);
            if (stage!=null) width=caption.Length*15+74;
            float height = isCity ? CityPinHeight : 35f;
            var rect = new Rect(pos.x - width * .5f, pos.y - (isCity ? height : 0), width, height);
            if (rect.xMin < 2 || rect.xMax > Root.layout.width - 2 || rect.yMin < 1 || rect.yMax > Root.layout.height) return;
            for (int i = 0; i < occupied.Count; i++)
            {
                if (!occupied[i].Overlaps(rect)) continue;
                if (!scholar) return;
                rect.y = occupied[i].yMax + 2;
                if (rect.yMax > Root.layout.height) return;
                pos.y = rect.y;
                i = -1;
            }
            occupied.Add(rect);
            var list = isCity ? cities : parties;
            int index = isCity ? cityCount++ : partyCount++;
            if (index == list.Count)
            {
                var added = Text(Root, isCity ? "town-city-pin" : "town-party-pin");
                if (isCity)
                {
                    BindCityPinLabel(added);
                    BindVillagePin(added,index);
                    stageBadges.Add(null);
                }
                else BindScholarLabel(added);
                list.Add(added);
            }
            var label = list[index];
            if (isCity)
            {
                if (villagePins[index]!=village)
                {
                    if (index==hoveredVillage) HideVillageTip();
                    villagePins[index]=village;
                    if (village!=null) { label.name="townCityPin_"+cityKey; label.tooltip=""; }
                }
                if (village==null)
                    label.name = "townCityPin_" + cityKey;
                label.userData = onCityClick;
                label.pickingMode = onCityClick != null ? PickingMode.Position : PickingMode.Ignore;
                var badge=stageBadges[index];
                if (stage!=null)
                {
                    badge ??= stageBadges[index]=Text(label,"town-stage-badge");
                    badge.name="townPioneerStage_"+cityKey;
                    if (badge.text!=stage) badge.text=stage;
                }
                if (badge!=null)
                {
                    if (stage==null) badge.name="";
                    Visible(badge,stage!=null);
                }
                // With an absolutely positioned child UI Toolkit can shrink a
                // Label to the badge width. Reserve the caption box explicitly,
                // then clear both inline sizes when this pooled pin is reused.
                label.style.width=stage!=null ? new StyleLength(width) : new StyleLength(StyleKeyword.Null);
                label.style.height=stage!=null ? new StyleLength(height) : new StyleLength(StyleKeyword.Null);
                label.EnableInClassList("town-city-has-stage",stage!=null);
                if (village==null) label.tooltip = onCityClick==null ? "" : stage==null ? $"点击查看 {caption} 城市信息窗口" :
                    $"{caption} · {stage}，点击查看升级条件";
            }
            else
            {
                label.name = journey is NotableLife ? "town-family-journey" : scholar ? "town-scholar-journey" : "";
                label.userData = journey;
                label.pickingMode = scholar ? PickingMode.Position : PickingMode.Ignore;
                label.style.width = scholar ? new StyleLength(width) : new StyleLength(StyleKeyword.Null);
                label.tooltip = scholar ? caption : "";
            }
            if (label.text != caption) label.text = caption;
            Visible(label, true);
            label.style.left = pos.x; label.style.top = pos.y;
        }

        public void PinDebateBubble(AW3SchoolDebateRecord debate, string title, string sub, Vector2 screen, Action onClick)
        {
            if (Root.panel == null || onClick == null || wbOwner.IsCityWindowOpen) return;
            bool isExchange = debate.IsGrandExchange;
            var pos = Local(screen);
            const float width = 232f;
            float height = 46f;
            if (bubbleCount < debateBubbles.Count)
            {
                float measured = debateBubbles[bubbleCount].Container.layout.height;
                if (measured > 0 && FMath.Finite(measured)) height = measured;
            }
            float left = Mathf.Clamp(pos.x - width * .5f, 8f, Mathf.Max(8f, Root.layout.width - width - 8f));
            float top = Mathf.Clamp(pos.y - height - 14f, 8f, Mathf.Max(8f, Root.layout.height - height - 16f));
            var rect = new Rect(left, top, width, height);
            occupied.Add(rect);

            int idx = bubbleCount++;
            if (idx == debateBubbles.Count)
            {
                var box = new VisualElement { name = "town-academy-debate", pickingMode = PickingMode.Position };
                box.style.position = Position.Absolute;
                box.style.width = width;
                box.style.overflow = Overflow.Visible;
                box.style.backgroundColor = (Color)new Color32(28, 21, 17, 242);
                box.style.borderTopWidth = 2;
                box.style.borderBottomWidth = 2;
                box.style.borderLeftWidth = 4;
                box.style.borderRightWidth = 2;
                box.style.paddingLeft = 8;
                box.style.paddingRight = 8;
                box.style.paddingTop = 4;
                box.style.paddingBottom = 5;

                var topRow = new VisualElement { pickingMode = PickingMode.Ignore };
                topRow.style.flexDirection = FlexDirection.Row;
                topRow.style.alignItems = Align.Center;
                topRow.style.marginBottom = 2;

                var tag = new Label("") { pickingMode = PickingMode.Ignore };
                tag.style.fontSize = 10;
                tag.style.color = (Color)new Color32(246, 237, 218, 255);
                tag.style.paddingLeft = 4;
                tag.style.paddingRight = 4;
                tag.style.marginRight = 5;
                topRow.Add(tag);

                var ttl = new Label("") { pickingMode = PickingMode.Ignore };
                ttl.style.fontSize = 11;
                ttl.style.color = (Color)new Color32(244, 212, 128, 255);
                ttl.style.overflow = Overflow.Hidden;
                ttl.style.whiteSpace = WhiteSpace.NoWrap;
                ttl.style.textOverflow = TextOverflow.Ellipsis;
                ttl.style.flexShrink = 1;
                topRow.Add(ttl);
                box.Add(topRow);

                var subLbl = new Label("") { pickingMode = PickingMode.Ignore };
                subLbl.style.fontSize = 10;
                subLbl.style.color = (Color)new Color32(214, 202, 184, 255);
                subLbl.style.overflow = Overflow.Hidden;
                subLbl.style.whiteSpace = WhiteSpace.NoWrap;
                subLbl.style.textOverflow = TextOverflow.Ellipsis;
                box.Add(subLbl);

                var tail = new VisualElement { pickingMode = PickingMode.Ignore };
                tail.style.position = Position.Absolute;
                tail.style.width = 10;
                tail.style.height = 10;
                tail.style.bottom = -6;
                box.Add(tail);

                var slot = new DebateBubbleSlot { Container = box, Tail = tail, Tag = tag, Title = ttl, Sub = subLbl };
                box.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                box.AddManipulator(new Clickable(() => slot.OnClick?.Invoke()));
                Root.Add(box);
                debateBubbles.Add(slot);
            }

            var b = debateBubbles[idx];
            b.Container.userData = debate;
            b.OnClick = onClick;
            Color accent = isExchange ? new Color32(94, 174, 124, 255) : new Color32(218, 172, 74, 255);
            b.Container.style.borderTopColor = accent;
            b.Container.style.borderBottomColor = accent;
            b.Container.style.borderRightColor = accent;
            b.Container.style.borderLeftColor = accent;
            b.Tail.style.backgroundColor = accent;
            b.Tail.style.left = Mathf.Round(Mathf.Clamp(pos.x - left - 5f, 18f, width - 28f));
            b.Tag.style.backgroundColor = isExchange ? (Color)new Color32(46, 108, 74, 255) : (Color)new Color32(148, 56, 44, 255);
            b.Tag.text = isExchange ? "会讲" : "辩论";
            b.Title.text = title;
            b.Sub.text = sub;
            b.Container.tooltip = "点击进入学院室内观看双方学者互相发言";
            b.Container.style.left = Mathf.Round(left);
            b.Container.style.top = Mathf.Round(top);
            Visible(b.Container, true);
        }

        public void EndPins()
        {
            RefreshVillageTip();
            if (!monarchPinned) Visible(monarchPin, false);
            if (!streetPersonPinned) Visible(streetPersonPin, false);
            Visible(scholarCard, scholarOnScreen);
            if (selectedJourney != null && !selectedJourney.Active) SelectScholar(null);
            for (int i = cityCount; i < cities.Count; i++) Visible(cities[i], false);
            for (int i = partyCount; i < parties.Count; i++) Visible(parties[i], false);
            for (int i = bubbleCount; i < debateBubbles.Count; i++) Visible(debateBubbles[i].Container, false);
        }

        public void Detail(TownDemoView detailedView, TownSite windowSite, TownSettlement windowTown, TownDemoView windowView,
            int personIndex, bool paused, int speed, Camera camera, HarvestStockpile windowStock, bool showStore)
        {
            // Never auto-show the old top-left blocking banner when zoomed in close!
            // City information now opens ONLY inside the standalone WorldBox window when clicking a city's nameplate.
            Visible(status, false);
            var person = detailedView != null && (uint)personIndex < detailedView.Town.People.Length ? detailedView.Town.People[personIndex] : null;
            RefreshProfile(detailedView);
            Visible(inspector, person != null); Visible(selected, person != null && !person.HiddenInside);
            Visible(guardControls, person != null);

            RefreshWorldBoxWindow(windowSite, windowTown, windowView, windowStock);
            if (windowSite != null && windowTown != null)
            {
                restart.text = windowSite.Village ? "从村舍重建" :
                    windowTown.Lots[0].Kind == TownBuildingKind.Cottage ? "从首间民居重建" : "从议事厅重建";
                int population = windowSite.Population;
                bool isCapital = windowView != null ? windowView.IsCapitalSeat : (!windowSite.Village && windowSite.City != null && windowSite.City.IsCapital());
                string rank=windowTown.HasPioneerMilestones ? windowTown.PioneerRank : null;
                Visible(realmName,rank==null);
                if (contextSite != windowSite || contextPopulation != population || contextCapital != isCapital || contextStage!=rank)
                {
                    contextSite = windowSite;
                    contextPopulation = population;
                    contextCapital = isCapital;
                    contextStage=rank;
                    realmName.text = rank!=null ? $"{windowSite.Realm}  /  {rank}　人口 {population:N0}" : windowSite.Village ? windowSite.Realm + "  /  村落" : $"{windowSite.Realm}  /  {(contextCapital ? "首都 · 王宫" : "城邑")}　人口 {population:N0}";
                }
                name.text = windowSite.Name;
                var lot = windowTown.Current;
                int midBuilt = !windowTown.Village && windowTown.UrbanExpansionTier >= 1 ? windowTown.CountCompletedExpansionLots(1) : 0;
                int outerBuilt = !windowTown.Village && windowTown.UrbanExpansionTier >= 2 ? windowTown.CountCompletedExpansionLots(2) : 0;
                int reclaimedBuilt = windowTown.CountCompletedReclaimedLots();
                int totalBuilt = windowTown.Completed + midBuilt + outerBuilt + reclaimedBuilt;
                string reclaimedTag = reclaimedBuilt > 0 ? $" · 新拓 {reclaimedBuilt}" : "";
                string builtSummary = windowTown.UrbanExpansionTier == 0
                    ? windowTown.Completed + " 座建筑已落成"
                    : windowTown.UrbanExpansionTier == 1
                        ? $"{totalBuilt} 座建筑已落成（内城 {windowTown.Completed} · 中城 {midBuilt}{reclaimedTag}）"
                        : $"{totalBuilt} 座建筑已落成（内城 {windowTown.Completed} · 中城 {midBuilt} · 外城 {outerBuilt}{reclaimedTag}）";
                work.text = lot == null ? builtSummary :
                    windowTown.DistrictLabelAt(lot.Position) + " · 营建" + lot.Name + "  " + Mathf.FloorToInt(lot.Progress * 100) + "% · " +
                    ConstructionStatus(windowTown, windowStock) +
                    " · 已建 " + windowTown.Completed + "/" + windowTown.Lots.Length;
                bool showNightResidents = windowTown.IsNight && (!windowTown.PioneerFounded || windowTown.People.Length > 0);
                if (showNightResidents)
                {
                    int sleeping = 0, sentries = 0;
                    foreach (var resident in windowTown.People)
                    {
                        if (resident.Sleeping) sleeping++;
                        if (resident.Task == TownSettlement.Activity.Guard && resident.AtPost) sentries++;
                    }
                    int patrols = sentries + (windowView?.ActivePatrolGuardCount ?? 0);
                    int lamps = windowView?.LitStreetLampCount ?? 0;
                    int stalls = windowView?.ActiveNightMarketStallCount ?? 0;
                    int nightCrowd = windowView?.PedestriansDrawn ?? 0;
                    if (windowTown.Village)
                        work.text = $"夜间 · 回屋 {sleeping} 人　值哨 {sentries} 人";
                    else if (windowTown.CurfewActive)
                        work.text = $"{windowTown.NightLifeLabel} · 市民归宅 {sleeping} 人　巡夜士兵 {patrols} 人";
                    else if (windowTown.HasNightMarket)
                        work.text = $"{(windowTown.IsModernMetropolis ? "现代都市 · 霓虹不夜城" : windowTown.NightLifeLabel)} · 夜市 {stalls} 摊　路灯 {lamps} 盏　夜游 {nightCrowd} 人　巡夜 {patrols} 人";
                    else
                        work.text = $"{windowTown.NightLifeLabel} · 亮灯 {lamps} 盏　巡夜士兵 {patrols} 人";
                }
                Visible(track, lot != null && !showNightResidents);
                if (lot != null) fill.style.width = Length.Percent(lot.Progress * 100);
                pause.text = paused ? "继续劳作" : "暂停劳作";
                rate.text = speed + "×";
                Fortifications(windowTown, windowView);
                if (!windowTown.Village)
                {
                    for (int i = 0; i < recruitButtons.Length; i++)
                    {
                        var role = (TownGuardRole)((int)TownGuardRole.Archer + i);
                        var quote = windowTown.RecruitmentQuote(role);
                        string cost = $"银{quote.Gold} 粮{quote.Grain} 木{quote.Wood}" + (quote.Pelts > 0 ? $" 皮{quote.Pelts}" : "");
                        string rStatus = quote.CanRecruit ? "" : "\n" + quote.Reason;
                        recruitCosts[i].text = $"{cost}　驻城{windowTown.Recruited(role)} / 已分派{windowTown.Represented(role)}{rStatus}";
                        recruitButtons[i].SetEnabled(quote.CanRecruit);
                        recruitButtons[i].tooltip = quote.Reason;
                    }
                }
            }
            if (person == null || detailedView == null) return;
            var town = detailedView.Town;
            var view = detailedView;
            personName.text = selected.text = person.Name;
            bool serving = person.GuardRole != TownGuardRole.Civilian;
            bool infantry=person.GuardRole==TownGuardRole.Infantry;
            Visible(changeShift, infantry);
            Visible(autoPost, infantry && person.OrderedWallSection >= 0);
            changeShift.text = person.NightShift ? "改值日哨" : "改值夜哨";
            var duty=infantry ? (person.NightShift ? " · 夜哨" : " · 日哨") : " · 驻地部队";
            var job = serving ? TownSettlement.RoleName(person.GuardRole) + duty + "（原职" + person.Trade + "）" : person.Trade;
            var workplace = person.AtPost ? town.FortificationLayout.Sections[TownFortifications.GateSection(person.WatchGate)].Center : person.Position;
            personInfo.text = job + "  ·  " + person.Age + " 岁  ·  " + town.DistrictLabelAt(workplace);
            for (int i = 0; i < guardRoles.Length; i++)
            {
                var role = (TownGuardRole)i;
                bool field=TownSettlement.IsFieldTroop(role);
                int available=field ? Mathf.Max(0,town.Recruited(role)-town.Represented(role)) : 0;
                bool unlocked=town.CanEquip(role);
                Visible(guardRoles[i], i != 0 || serving);
                guardRoles[i].SetEnabled(unlocked && role != person.GuardRole);
                guardRoles[i].tooltip = unlocked ? "" : field ? "驻地没有空余兵额，可到仓库募兵" : "本地没有可分派的实驻步兵";
                if (field) guardRoles[i].text = "编入"+TownSettlement.RoleName(role)+" "+available;
            }
            personTask.text = town.Describe(person);
            var load = person.Carrying;
            personLoads.text = load.IsEmpty ? "当前空手" : "携带　" + TownSettlement.CargoLabel(load);
            if (infantry && person.WallOrderFeedback != null) personLoads.text += "　" + person.WallOrderFeedback;
            else if (infantry && town.FortificationsStarted)
                personLoads.text += person.OrderedWallSection >= 0 ?
                    "　指定驻防 · " + TownFortifications.GateNames[person.OrderedWallSection / TownFortifications.SectionsPerSide] :
                    "　点击已完工的城墙可指定驻防";
            if (person.HiddenInside) return;
            var actor = view.Actors[personIndex];
            var bounds = actor.LocalModelBounds;
            var point = camera.WorldToScreenPoint(actor.transform.TransformPoint(bounds.center + Vector3.up * bounds.extents.y));
            var local = Local(point);
            Visible(selected, point.z > 0 && Root.contentRect.Contains(local));
            selected.style.left = local.x; selected.style.top = local.y - 2;
        }

        static string ConstructionStatus(TownSettlement town, HarvestStockpile stock)
        {
            if (town.PioneerFounded && !town.PioneerLotFunded)
            {
                int carried = town.Completed == 0 ? town.Site?.City?.PioneerSiteTimber ?? 0 : 0;
                if (carried >= town.CurrentTimberCost) return "首屋木料已到场";
                long available = carried + (long)(stock?.Wood ?? 0);
                if (available < town.CurrentTimberCost) return $"等待本地木料 {available}/{town.CurrentTimberCost}";
            }
            if (town.IsNight) return "夜间停工";
            if (town.PioneerFounded && town.People.Length == 0) return "工人白天轮班营建";
            int builders = town.BuildersAtSite;
            return builders > 0 ? builders + " 人施工" : "等待工人到场";
        }

        void Fortifications(TownSettlement town, TownDemoView view)
        {
            string wall = town.Village || town.CampFortifications(town.Site?.ArchitectureFamily) ? "寨墙" : "城墙";
            int tier = town.CompletedFortificationTier, targetTier = town.FortificationTargetTier;
            bool canBuild = !town.InnerWallDemolished && (!town.FortificationsStarted || tier == targetTier && tier < 3);
            if (town.PioneerFounded && !town.HasCompletedTownHall) canBuild = false;
            buildWall.text = town.FortificationsStarted ? "升至" + (tier + 1) + "级" : "修筑" + wall;
            if(town.HasWallAccount)buildWall.text+=$" · {town.WallTimber} 木";
            buildWall.tooltip=town.HasWallAccount ? $"一次备料，工人按白班逐段施工，共 {TownFortifications.SectionCount} 段" : "";
            Visible(buildWall, canBuild);
            Visible(wallStatus, town.FortificationsStarted || canBuild && town.WallOrderNotice!=null);

            bool showUrban = !town.Village && (!town.HasPioneerMilestones || town.UrbanExpansionTier>0);
            Visible(urbanStatus, showUrban);
            bool canMidLand = town.CountDryExpansionLots(1) > 0 || (town.TerrainArchetype == TownTerrainArchetype.Island && town.ExpansionRings.Length >= 1 && town.ExpansionRings[0].DryFraction >= 0.5f);
            bool canOutLand = town.CountDryExpansionLots(2) > 0 || (town.TerrainArchetype == TownTerrainArchetype.Island && town.ExpansionRings.Length >= 2 && town.ExpansionRings[1].DryFraction >= 0.5f);
            bool canExpandMiddle = town.CanExpandUrbanRings && town.RingDemand(1,town.Site?.Population ?? 0) && town.Completed >= town.Lots.Length &&
                town.FortificationWork >= TownFortifications.TotalWork && town.UrbanExpansionTier == 0 && canMidLand;
            bool canExpandOuter = town.CanExpandUrbanRings && town.RingDemand(2,town.Site?.Population ?? 0) && town.UrbanExpansionTier == 1 &&
                town.ExpansionRings.Length >= 2 && town.ExpansionRings[0].Completed && canOutLand;
            bool canExpand = canExpandMiddle || canExpandOuter;
            Visible(expandCity, canExpand);
            if (canExpand) expandCity.text = canExpandMiddle ? "规划中城扩建" : "规划外城扩建";

            int nextDemolish = town.NextDemolishableWallEra;
            Visible(demolishWall, nextDemolish > 0);
            if (nextDemolish > 0)
                demolishWall.text = nextDemolish == 1 ? "拆一期古垣拓地" : "拆二期中墙拓地";

            if (showUrban)
            {
                int areaInt = Mathf.RoundToInt(town.InternalAreaSqM);
                int crowdTotal = (view?.PedestrianCount ?? 0) + town.People.Length;
                string terrainTag = town.TerrainArchetype != TownTerrainArchetype.Plains ? $" · {town.TerrainArchetypeLabel}" : "";
                string summary = $"城区 {areaInt:N0} ㎡ · {town.UrbanEraLabel}{terrainTag}";
                if (!town.PioneerFounded || town.People.Length > 0) summary += $" · 城内小人 {crowdTotal} 人";
                if (town.UrbanExpansionTier == 1 && town.ExpansionRings.Length >= 1)
                {
                    int rawTotal = town.CountDryExpansionLots(1);
                    int done = town.CountCompletedExpansionLots(1);
                    var r2 = town.ExpansionRings[0];
                    if (rawTotal > 0)
                        summary += r2.Started && !r2.Completed
                            ? $"  |  中城 {done}/{rawTotal} · 二期墙 {Mathf.FloorToInt(r2.Progress * 100)}%"
                            : $"  |  中城坊市 {done}/{rawTotal}";
                    else if (r2.Started)
                        summary += r2.Completed ? "  |  二期环岸墙已合围" : $"  |  二期岸墙 {Mathf.FloorToInt(r2.Progress * 100)}%";
                }
                else if (town.UrbanExpansionTier >= 2 && town.ExpansionRings.Length >= 2)
                {
                    int rawTotal = town.CountDryExpansionLots(2);
                    int done = town.CountCompletedExpansionLots(2);
                    var r3 = town.ExpansionRings[1];
                    if (rawTotal > 0)
                        summary += r3.Started && !r3.Completed
                            ? $"  |  外城 {done}/{rawTotal} · 三期墙 {Mathf.FloorToInt(r3.Progress * 100)}%"
                            : $"  |  外城坊市 {done}/{rawTotal}";
                    else if (r3.Started)
                        summary += r3.Completed ? "  |  三期环岛岸墙已合围" : $"  |  三期岸墙 {Mathf.FloorToInt(r3.Progress * 100)}%";
                }
                int reclaimedDone = town.CountCompletedReclaimedLots();
                if (reclaimedDone > 0) summary += $"  |  旧垣新筑 {reclaimedDone} 座";
                int activeFarms = town.ActiveFarmsteadCount;
                if (activeFarms > 0 && !town.IsModernMetropolis) summary += $"  |  城郊农庄 {activeFarms} 处";
                if (!town.IsModernMetropolis && town.HasHistoricGreatCityFabric && town.HistoricWardCount > 0)
                {
                    string extra = "";
                    if (town.HistoricCanalBridgeCount > 0) extra += $" · 虹桥 {town.HistoricCanalBridgeCount}";
                    if (town.HistoricHarborQuayCount > 0) extra += $" · 港埠 {town.HistoricHarborQuayCount}";
                    summary += $"  |  {town.HistoricCityStyleLabel}（外郭坊区 {town.HistoricWardCount} · 地标 {town.HistoricLandmarkCount}{extra}）";
                }
                if (town.IsModernMetropolis && view != null)
                {
                    string zones = town.ModernCbdBlocks > 0 || town.ModernIndustrialBlocks > 0 || town.ModernSuburbanFringeBlocks > 0
                        ? $"（{town.ModernArchetypeLabel} · CBD {town.ModernCbdBlocks} · 产城物流 {town.ModernIndustrialBlocks} · 城郊过渡 {town.ModernSuburbanFringeBlocks}）"
                        : "";
                    summary += $"  |  现代都市{zones} · 新区 {view.ModernSprawlCount} 座 · 车流 {view.ModernVehicleCount} 辆 · 轻轨 {view.ModernTramCount} 列";
                    if (town.ModernPlannedBlockCount > 0)
                    {
                        string buildInfo = town.ActiveModernSites.Count > 0
                            ? $"在建工地 {town.ActiveModernSites.Count} 处（工人施工中）· 已建 {town.ModernCompletedBlocks}/{town.ModernTargetBlocks} 街区（人口+经济驱动）"
                            : $"已建成 {town.ModernCompletedBlocks}/{town.ModernPlannedBlockCount} 街区（人口+经济均衡）";
                        summary += $"  |  {buildInfo}";
                    }
                }
                if (town.AnnexedVillageNames.Count > 0)
                    summary += $"  |  已并入原村：{string.Join("·", town.AnnexedVillageNames)}";
                if (town.EngulfedVillageNames.Count > 0)
                    summary += $"  |  都市圈包入村镇：{string.Join("·", town.EngulfedVillageNames)}";
                if (town.ConurbationPartnerNames.Count > 0)
                    summary += $"  |  连片都市圈：{town.Site?.City?.Name ?? town.Site?.Name ?? town.Name}—{string.Join("—", town.ConurbationPartnerNames)}";
                if (town.Site?.City != null)
                {
                    int subCount = 0;
                    foreach (var r in RuralSettlementSystem.InCity(town.Site.City))
                        if (r != null && !r.fort && !r.cleared && r.ruined_at < 0d) subCount++;
                    int outMig = OverlandEconomyDirector.GetCitySuburbanOutMigrants(town.Site.City.World, town.Site.City.Id);
                    if (subCount > 0)
                        summary += outMig > 0 ? $"  |  郊区卫星村镇 {subCount} 处（外迁 {outMig} 人）" : $"  |  郊区卫星村镇 {subCount} 处";
                }
                urbanStatus.text = summary;
            }
            if (town.FortificationsStarted)
            {
                string civFort = !town.Village
                    ? $" · 特色城防：{TownArchitecture.CivFortFeatureName(town.Site?.ArchitectureFamily)}"
                    : "";
                if (town.InnerWallDemolished)
                {
                    int standing = town.ActiveWallEraCount;
                    string demoNote = town.MiddleWallDemolished ? "已拆一期·二期旧内墙拓地" : "已拆一期古垣拓地";
                    wallStatus.text = (standing == 1 ? $"{demoNote} · 独垣合围" : $"{demoNote} · 现存 {standing} 道城墙") + civFort;
                }
                else
                {
                    int sections = Mathf.FloorToInt(town.FortificationWork / TownFortifications.SecondsPerSection);
                    if (sections == TownFortifications.SectionCount)
                        wallStatus.text = (targetTier > tier ? $"{wall} {tier} → {targetTier} 级 · 加固 {Mathf.FloorToInt(town.FortificationTierProgress * 100)}%" :
                            $"{tier} 级{wall}" + (town.WallBreachMask == 0 ? " · 已合围" : "") +
                            (town.ActiveWallEraCount >= 2 ? $" · 共 {town.ActiveWallEraCount} 期城墙" : "")) + civFort;
                    else
                    {
                        var section = town.FortificationLayout.Sections[sections];
                        string site = section.Gate ? TownFortifications.GateNames[section.Side] + "楼" :
                            TownFortifications.GateNames[section.Side].Substring(0, 1) + "侧" + wall;
                        string stage = TownFortifications.Progress(town.FortificationWork, sections) < .4f ? "立架打基" :
                            wall == "寨墙" ? "架设木栅" : "筑墙";
                        wallStatus.text = $"{site} · {stage}　{sections}/{TownFortifications.SectionCount} 段完成{civFort}";
                    }
                }

                // Multi-ring progressive siege status (多层城墙逐重攻克战况)
                int capturedMask = town.CapturedWallRingsMask;
                int totalStanding = Math.Max(1, town.ActiveWallEraCount);
                int remainRings = town.RemainingWallRingCount;
                int activeEra = town.ActiveDefenseWallEra;
                if (capturedMask != 0 && activeEra > 0)
                {
                    var fallen = new List<string>(2);
                    if ((capturedMask & 4) != 0) fallen.Add("外郭");
                    if ((capturedMask & 2) != 0) fallen.Add("中城");
                    string enemy = town.ActiveBesiegerName ?? "敌军";
                    string defendLabel = EmpireCraft.Core.TownWallDefense.RingEraName(activeEra);
                    wallStatus.text = $"【逐层攻城】{enemy}已攻入{string.Join("·", fallen)} · 尚余 {remainRings}/{totalStanding} 道防线 · 守御【{defendLabel}】";
                }
                else if (town.UnderSiegeBlockade && totalStanding >= 2 && activeEra > 0)
                {
                    string defendLabel = EmpireCraft.Core.TownWallDefense.RingEraName(activeEra);
                    wallStatus.text += $" · 【逐层防御】正守御{defendLabel}（尚余 {remainRings}/{totalStanding} 道，须逐一攻克）";
                }
            }
            bool anyControl = canBuild || canExpand || nextDemolish > 0;
            for (int side = 0; side < gates.Length; side++)
            {
                bool built = !town.InnerWallDemolished && town.GateBuilt(side);
                Visible(gates[side], built);
                if (!built) continue;
                anyControl = true;
                bool closed = town.GateClosed(side), occupied = !closed && town.DoorwayOccupied(side);
                gates[side].text = (closed ? "开" : "关") + TownFortifications.GateNames[side];
                gates[side].tooltip = occupied ? "居民正在通过" : "";
                gates[side].SetEnabled(!occupied);
            }
            Visible(wallDrill, tier > 0 && !town.InnerWallDemolished);
            if (tier > 0 && !town.InnerWallDemolished)
            {
                for (int face = 0; face < TownFortifications.Sides; face++)
                {
                    uint breached = town.WallBreachMask >> (face * TownFortifications.SectionsPerSide);
                    if ((breached & 31) != 0)
                        wallStatus.text += " · " + TownFortifications.GateNames[face].Substring(0, 1) + "墙有缺口";
                }
                bool manned = town.Represented(TownGuardRole.Infantry) > 0;
                wallDrill.text = town.WallDrillActive ? "结束演练" : "城防演练";
                wallDrill.SetEnabled(town.WallDrillActive || manned && !town.WallContactActive);
                wallDrill.tooltip = manned ? "调动守卫练习登墙接敌，演练不产生伤亡" : "先选一位市民派作步哨";
                if (town.WallContactActive)
                    wallStatus.text += " · " + (town.WallContactSide >= 0 ? TownFortifications.GateNames[town.WallContactSide] : "本城") +
                        (town.WallDrillActive ? "演练中" : "遭遇攻城部队");
            }
            if(canBuild && town.WallOrderNotice!=null)
                wallStatus.text=(town.FortificationsStarted?wallStatus.text+" · ":"")+town.WallOrderNotice;
            if (town.WallsAreCeremonial && town.FortificationsStarted)
            {
                // Modern metropolis: the old ramparts are a protected heritage monument, not a defence line.
                wallStatus.text = "古城墙 · 文物保护遗址（现代都市不再设防，城门永久敞开）";
                for (int side = 0; side < gates.Length; side++) Visible(gates[side], false);
                Visible(wallDrill, false);
                Visible(buildWall, false);
            }
            Visible(wallControls, anyControl || tier > 0);
        }
    }
}
