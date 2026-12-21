using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Orbis.Flat;
using EmpireCraft.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    /// <summary>
    /// 城郭全景: the whole city at real scale. The map shows a town enlarged a thousandfold; here the street
    /// network grown from its history is laid out in metres. Drag to move, right-drag to turn, wheel to zoom.
    /// The stage chips replay earlier and later stages of the same city (same seed, so the old streets stay).
    /// </summary>
    internal sealed partial class CityPanoramaWindow : IHudWindow, IDisposable
    {
        static readonly Color32 BgDark = new Color32(22, 17, 15, 255), BorderMuted = new Color32(94, 76, 62, 255),
            TextIvory = new Color32(246, 237, 218, 255), TextGold = new Color32(238, 198, 108, 255), TextMuted = new Color32(176, 160, 142, 255);

        public VisualElement Root { get; }
        public bool CurrentIsLive => true;
        public HudFloatingPanel Floating => floating;
        public bool IsCollapsed => floating != null && floating.IsCollapsed;
        internal CityViewStage Stage => stage;
        internal bool Ready => showingPioneer || shown != null;
        internal int ShownEra => showingPioneer ? liveEra : shown?.Era ?? 0;
        internal bool Showing(int era) => showingPioneer && era == liveEra || shownKey==era && shown?.City != null && pending == null && !waitingForRail;
        internal string Facts => factsLabel.text;
        internal CityViewResult Shown => shown;
        internal bool Presents(TownSettlement town)=>!disposed && settlement==town;
        internal CitySizes ModelSizes => modelSizes;

        readonly Func<CityFacilitySnapshot> refreshFacilities;
        CityFacilitySnapshot facilities;
        long pendingWorks;
        int observedRevision=-1;
        CityUpgradeDrawing blueprints;
        float nextSurvey;
        CityBuildingKind? focused;
        readonly DropdownField locator;

        const string PanoramaIcon = "iconCity";
        HudFloatingPanel floating;
        readonly VisualElement titleBar, stageHost, controls;
        readonly Label titleLabel, subtitleLabel, busyLabel, factsLabel;
        readonly Action onClose;
        readonly CityViewStage stage;
        CitySite site;
        readonly TownSettlement pioneerTown,settlement;
        FarmSheet shownFields;
        FarmSheet CurrentFields=>settlement?.Cropland?.Map(settlement.DevelopmentDay);
        readonly Func<CitySite> previewSite;
        bool showingPioneer;
        int pioneerRevision = -1, pioneerPopulation = -1;
        readonly string cityName, family;
        int liveEra, livePopulation;
        int[] history;
        CitySizes modelSizes;
        readonly Dictionary<int, CityViewResult> grown = new Dictionary<int, CityViewResult>();
        Task<CityViewResult> pending; int pendingEra;
        CityViewResult shown;
        int wantedEra;
        int dragButton = -1; Vector2 lastPointer;
        bool disposed;

        public CityPanoramaWindow(CitySite site, string cityName, string family, int era, int population, int[] history, Action onClose,
            Func<CityFacilitySnapshot> refreshFacilities = null, TownSettlement pioneerTown = null, Func<CitySite> previewSite = null, TownSettlement settlement = null,
            TownCivilizationDemo demo=null,TownSite focusSite=null,bool streets=true)
        {
            this.family = family;
            this.demo=demo; this.focusSite=focusSite??settlement?.Site;
            presentation=streets?CityPresentation.Auto:CityPresentation.Plan;
            this.pioneerTown = pioneerTown;
            this.settlement=settlement??pioneerTown;
            this.previewSite = previewSite;
            this.refreshFacilities = refreshFacilities;
            facilities = refreshFacilities?.Invoke();
            if (pioneerTown == null) modelSizes = CityViewStage.MeasureModels(family);
            this.site = site; this.cityName = cityName; this.onClose = onClose; this.history = history;
            liveEra = wantedEra = era; livePopulation = population;
            stage = new CityViewStage(1280, 720);
            stage.SetGateNation(this.focusSite,demo);

            Root = new VisualElement();
            Root.AddToClassList("ec-frame"); Root.AddToClassList("ec-win"); Root.AddToClassList("ec-arc");
            Root.style.width = 1100; Root.style.height = 742;

            titleBar = new VisualElement { tooltip = "按住标题栏可拖动窗口" };
            titleBar.AddToClassList("ec-win-tb");
            titleBar.Add(Hud.Icon(PanoramaIcon));
            titleLabel = Hud.Text(cityName + " · 城郭全景", "ec-win-title");
            titleBar.Add(titleLabel);
            subtitleLabel = new Label("");
            subtitleLabel.style.fontSize = 11; subtitleLabel.style.color = (Color)TextMuted; subtitleLabel.style.marginLeft = 8; subtitleLabel.style.flexGrow = 1;
            titleBar.Add(subtitleLabel);
            titleBar.Add(Hud.Button("ec-win-min", null, "−", () => SetCollapsed(true)));
            titleBar.Add(Hud.Button("ec-win-close", null, "×", () => { Dispose(); this.onClose?.Invoke(); }));
            Root.Add(titleBar);

            var body = new VisualElement();
            body.style.flexGrow = 1; body.style.flexDirection = FlexDirection.Column;
            body.style.paddingLeft = 10; body.style.paddingRight = 10; body.style.paddingTop = 8; body.style.paddingBottom = 8;

            stageHost = new VisualElement{name="city-canvas"};
            stageHost.style.position = Position.Relative; stageHost.style.height = 564; stageHost.style.flexShrink=0;
            stageHost.style.backgroundColor = (Color)BgDark; stageHost.style.overflow = Overflow.Hidden; stageHost.style.marginBottom = 8;
            Border(stageHost, 2, BorderMuted);
            var image = new Image { image = stage.Texture, scaleMode = ScaleMode.ScaleAndCrop };
            image.style.width = Length.Percent(100); image.style.height = Length.Percent(100);
            stageHost.Add(image);
            busyLabel = new Label("正在推演街巷……");
            busyLabel.style.position = Position.Absolute; busyLabel.style.left = 14; busyLabel.style.top = 10;
            busyLabel.style.fontSize = 13; busyLabel.style.color = (Color)TextGold;
            busyLabel.style.backgroundColor = new Color(.08f, .07f, .06f, .8f);
            busyLabel.style.paddingLeft = 8; busyLabel.style.paddingRight = 8; busyLabel.style.paddingTop = 3; busyLabel.style.paddingBottom = 3;
            BuildAtlas(body);
            stageHost.Add(busyLabel);

            stageHost.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0 && evt.button != 1) return;
                dragButton = evt.button; lastPointer = pressedAt = evt.position;
                stageHost.CapturePointer(evt.pointerId); evt.StopPropagation();
            });
            stageHost.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (dragButton < 0) return;
                Vector2 cur = evt.position, delta = cur - lastPointer; lastPointer = cur;
                if (PlanVisible)
                {
                    if(dragButton==0)MoveAtlas(delta);
                }
                else if (dragButton == 0) stage.Pan(delta * (stage.Texture.height / Mathf.Max(1f, stageHost.resolvedStyle.height)));
                else stage.Orbit(delta.x * .3f, delta.y * .2f);
                evt.StopPropagation();
            });
            stageHost.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (dragButton < 0) return;
                if(dragButton==0 && PlanVisible && ((Vector2)evt.position-pressedAt).sqrMagnitude<12)
                    InspectAt(CanvasPoint(evt.position));
                dragButton = -1;
                if (stageHost.HasPointerCapture(evt.pointerId)) stageHost.ReleasePointer(evt.pointerId);
                evt.StopPropagation();
            });
            stageHost.RegisterCallback<PointerCaptureOutEvent>(_=>dragButton=-1);
            stageHost.RegisterCallback<WheelEvent>(evt =>
            {
                ScrollCity(evt.delta.y,evt.mousePosition);
                evt.StopPropagation();
            });
            body.Add(stageHost);

            controls = new VisualElement();
            controls.style.flexDirection = FlexDirection.Row; controls.style.alignItems = Align.Center; controls.style.flexShrink = 0;
            locator = new DropdownField { tooltip = "定位城内设施与辖区作业点" };
            locator.style.minWidth = 170; locator.style.marginLeft = 12;
            locator.RegisterValueChangedCallback(evt =>
            {
                if (shown?.Layout == null) return;
                foreach (var building in shown.Layout.Facilities)
                    if (FacilityName(building) == evt.newValue) { focused = building.Kind; stage.Focus(building); UseFrame(); return; }
                focused = null; stage.Frame(overviewRadius); UseFrame();
            });
            body.Add(controls);
            factsLabel = new Label("");
            factsLabel.style.fontSize = 12; factsLabel.style.color = (Color)TextIvory; factsLabel.style.marginTop = 6; factsLabel.style.whiteSpace = WhiteSpace.Normal;
            body.Add(factsLabel);
            Root.Add(body);

            RebuildControls();
            Request(era);
        }

        static void Border(VisualElement el, float width, Color32 color)
        {
            el.style.borderTopWidth = el.style.borderBottomWidth = el.style.borderLeftWidth = el.style.borderRightWidth = width;
            el.style.borderTopColor = el.style.borderBottomColor = el.style.borderLeftColor = el.style.borderRightColor = (Color)color;
        }

        public void AttachFloating(VisualElement container, Action<bool> onCollapsedChanged = null)
        {
            if (floating != null) return;
            floating = new HudFloatingPanel("city_panorama", Root, container, titleBar, PanoramaIcon, cityName,
                rightAligned: false, bottomAligned: false, dragOnPanelSurface: false, persist: false, onCollapsedChanged: onCollapsedChanged);
        }

        public void SetCollapsed(bool collapsed) => floating?.SetCollapsed(collapsed, save: false);
        public void Refresh() { }
        public void Show(int page) { }

        internal void Request(int era)
        {
            story=MetropolitanStyle.Auto;
            chapter=0; playing=false;
            RequestView(Mathf.Clamp(era,0,5));
        }

        void RequestView(int era)
        {
            wantedEra=era;
            waitingForRail=false;
            if (pioneerTown?.UsesPioneerCamp == true && WantedKey == liveEra)
            {
                PresentPioneer();
                RebuildControls();
                return;
            }
            showingPioneer = false;
            RebuildControls();
            if (grown.TryGetValue(WantedKey, out var have)) { Present(have); return; }
            if (pending != null) return;   // one growth at a time; Tick starts the next
            StartGrowth();
        }

        void StartGrowth()
        {
            int era = wantedEra;
            site ??= previewSite();
            history ??= CityViewBuilder.History(pioneerTown.Site, liveEra);
            modelSizes ??= CityViewStage.MeasureModels(family);
            pendingKey=WantedKey;
            bool script=story!=MetropolitanStyle.Auto;
            var order=pendingKey==liveEra ? settlement?.UpgradeSchedule : null;
            if(order!=null)
            {
                observedRevision=settlement.UpgradeRevision;
                if(order.Pending)
                {
                    int stamp=CountryPostSurvey.Stamp(focusSite);
                    if(blueprints==null || !blueprints.Matches(order,facilities,stamp))
                        blueprints=CityUpgradeDrawing.Capture(focusSite,settlement,demo?.ChartSites,
                            site.Terrain as CityViewTerrain,history,modelSizes,facilities,stamp,true);
                    if(blueprints==null)
                    {
                        waitingForRail=true;
                        busyLabel.text="正在测绘进站线路……";
                        busyLabel.style.display=DisplayStyle.Flex;
                        return;
                    }
                    waitingForRail=false;
                    var draft=blueprints;
                    int phase=order.Phase;
                    pendingWorks=facilities?.Signature??0;
                    pendingEra=era;
                    if(shown==null)
                    {
                        busyLabel.text="正在核对已建街区和在建工地……";
                        busyLabel.style.display=DisplayStyle.Flex;
                    }
                    pending=Task.Run(()=>draft.Paint(phase));
                    return;
                }
                blueprints=null;
            }
            if(pendingKey==liveEra && era>=4 && focusSite!=null && site.PassengerCorridors==null &&
                !RegionalPassengerService.BindCorridors(site,focusSite))
            {
                waitingForRail=true;
                busyLabel.text="正在测绘进站线路……";
                busyLabel.style.display=DisplayStyle.Flex;
                return;
            }
            waitingForRail=false;
            var plan=script?CityChronicle.Plan(chapter):order!=null?CityUpgradeDrawing.Plan(history,order.Built):site.UnwalledVillage
                ? new List<(int era,int population)>{(era,Math.Max(0,settlement?.Site.Population??livePopulation))}
                : CityViewBuilder.Plan(history, liveEra, era);
            pendingEra = era;
            busyLabel.text = $"正在推演「{(script?CityChronicle.StageName(chapter):CityViewBuilder.EraNames[era])}」的街巷……";
            busyLabel.style.display = DisplayStyle.Flex;
            var s = script?CityChronicle.Preview(site,story):site;
            string name = cityName;
            var sizes = modelSizes; var current = pendingKey == liveEra ? facilities : null;
            pendingWorks = current?.Signature ?? 0;
            var existing = order==null && !script && pendingKey==shownKey ? shown?.City : null;
            pending = Task.Run(() => CityFacilitySnapshot.Publish(
                CityViewBuilder.Grow(s, name, plan, sizes, current?.Plots, existing, current?.Contracts,
                    current?.Districts??CityDistrictPlan.Empty, market: current?.Market ?? default),current));
        }

        void PresentPioneer()
        {
            var picture = PioneerCityFootprint.For(pioneerTown);
            int population = pioneerTown.Site.Population;
            bool changed = !showingPioneer || pioneerRevision != picture.Revision || pioneerPopulation != population;
            shown = null; focused = null; showingPioneer = true;
            if(changed){shownKey=liveEra; ClearSheet();}
            stage.LoadPioneer(pioneerTown);
            busyLabel.style.display = DisplayStyle.None;
            if (!changed) return;
            pioneerRevision = picture.Revision; pioneerPopulation = population;
            string stageName = pioneerTown.HasPioneerMilestones ? pioneerTown.PioneerGrowth.Name+" · " : "";
            subtitleLabel.text = $"{stageName}{CityViewBuilder.EraNames[liveEra]} · 人口 {population:N0}";
            var current = pioneerTown.Current;
            string work = picture.Construction == 0 ? "" : $" · 在建 {picture.Construction} 处";
            if (current != null && pioneerTown.MaterializedLotCount > pioneerTown.Completed)
                work += $" · {current.Name} {Mathf.FloorToInt(current.Progress * 100)}%";
            factsLabel.text = $"已建成 {picture.Buildings} 栋{work}　　左键平移，右键旋转，滚轮缩放";
        }

        void Present(CityViewResult result)
        {
            bool keepCamera=shown!=null && shownKey==WantedKey;
            showingPioneer = false;
            shownKey=WantedKey; shown=result;
            if(!keepCamera)ClearSheet();
            busyLabel.style.display = DisplayStyle.None;
            if (result.Error != null || result.City == null)
            {
                factsLabel.text = "这座城的街巷没能推演出来：" + (result.Error?.Message ?? "未知原因");
                Debug.LogException(result.Error ?? new Exception("city view growth failed"));
                return;
            }
            shownFields=shownKey==liveEra?CurrentFields:null;
            stage.Load(result.City, result.Layout, family, keepCamera,shownFields);
            if (!keepCamera) focused = null;
            if (focused.HasValue)
                foreach (var building in result.Layout.Facilities)
                    if (building.Kind == focused.Value && building.Kind == CityBuildingKind.FishingBoat) stage.Focus(building);
            var m = CityMetrics.Measure(result.City.Graph);
            int walls = 0; foreach (var w in result.City.Walls) if (!w.Demolished) walls++;
            subtitleLabel.text = story!=MetropolitanStyle.Auto ?
                $"{CityChronicle.StyleName(story)} · {chapter}/8  {CityChronicle.StageName(chapter)} · 约 {result.Population:N0} 人  ·  预演" :
                shownKey==liveEra && settlement?.UpgradeSchedule?.Pending==true ?
                    $"{settlement.Site.RoleLabel} · 人口 {settlement.Site.Population:N0} · 改建 {settlement.UpgradeSchedule.Progress:P0}" :
                result.City.Contracts != null ?
                $"{pioneerTown.PioneerRank} · {CityViewBuilder.EraNames[result.Era]} · 人口 {pioneerTown.Site.Population:N0}" :
                pioneerTown != null ? $"{CityViewBuilder.EraNames[result.Era]} · 阶段推演 · 约 {result.Population:N0} 人" :
                result.Era == liveEra ? $"{CityViewBuilder.EraNames[result.Era]} · 人口 {livePopulation:N0}"
                : result.Era < liveEra ? $"{CityViewBuilder.EraNames[result.Era]} · 当年约 {result.Population:N0} 人" : $"{CityViewBuilder.EraNames[result.Era]} · 长到约 {result.Population:N0} 人时";
            bool live=story==MetropolitanStyle.Auto && shownKey==liveEra && settlement?.Site?.City!=null;
            var homes=live ? (addresses:settlement.Site.City.InfillAddresses(),residents:settlement.Site.City.InfillResidents()) :
                CityAmenities.Housing(result.City,result.Layout);
            factsLabel.text = $"建成区 {result.City.UrbanArea / 10000:0.#} 公顷 · 街道 {m.StreetLength / 1000:0.0} 公里 · 路口 {m.Junctions} 个 · 房屋 {stage.BuildingCount:N0} 栋"
                + (homes.addresses>0 ? $" · 补建住宅 {homes.addresses:N0} 栋 · {(live?"核准增容":"预计增容")} {homes.residents:N0} 人" : "")
                + (stage.PioneerConstructionCount > 0 ? $" · 在建 {stage.PioneerConstructionCount} 处" : "")
                + (walls > 0 ? (result.City.Stockade != null ? " · 寨栅一圈" : $" · 城墙 {walls} 道") : "") + (result.City.Station.HasValue ? " · 已通铁路" : "")
                + "　　左键拖动平移，右键拖动旋转，滚轮缩放";
            ViewLoaded(keepCamera);
            RebuildControls();
        }

        static string FacilityName(CityBuilding building)
        {
            var f = building.Facility;
            return f.Name + (f.Construction > 0 ? " · 施工中" : "") +
                (f.Workers > 0 ? " · " + f.Workers + "人当值" : "");
        }

        void RebuildControls()
        {
            controls.Clear();
            UpdateToolbar();
            if(story!=MetropolitanStyle.Auto)
            {
                AddChapters();
                return;
            }
            var hint = new Label("看这座城的");
            hint.style.fontSize = 12; hint.style.color = (Color)TextMuted; hint.style.marginRight = 6;
            controls.Add(hint);
            for (int era = 0; era <= 5; era++)
            {
                int e = era;
                string text = CityViewBuilder.EraNames[era] + (era == liveEra ? "（如今）" : pioneerTown != null ? "（推演）" : "");
                controls.Add(Arc.Chip(text, era == wantedEra, () => Request(e)));
            }
            if (shown?.Era == wantedEra && shown.Layout?.Facilities.Count > 0)
            {
                var choices = new List<string> { "全城总览" };
                string selected = choices[0];
                foreach (var building in shown.Layout.Facilities)
                {
                    string name = FacilityName(building); choices.Add(name);
                    if (building.Kind == focused) selected = name;
                }
                locator.choices = choices; locator.SetValueWithoutNotify(selected); controls.Add(locator);
            }
        }

        public void Tick(float dt)
        {
            if (disposed) return;
            if(waitingForRail && pending==null)StartGrowth();
            if (pioneerTown?.UsesPioneerCamp == true && WantedKey == liveEra)
            {
                if (!IsCollapsed) PresentPioneer();
                grown.Remove(liveEra);
                facilities = null;
            }
            else if (showingPioneer && WantedKey == liveEra && pending == null) nextSurvey = 0;
            bool projectChanged=settlement?.UpgradeSchedule!=null && observedRevision!=settlement.UpgradeRevision;
            if (WantedKey == liveEra && pioneerTown?.UsesPioneerCamp != true && refreshFacilities != null &&
                (projectChanged && pending==null || Time.unscaledTime >= nextSurvey))
            {
                nextSurvey = Time.unscaledTime + (pioneerTown != null ? .5f : 2.5f);
                var current = refreshFacilities();
                if (current?.Signature != facilities?.Signature || projectChanged && pending==null)
                {
                    facilities = current; grown.Remove(liveEra);
                    if (pending==null)
                    {
                        if(projectChanged)
                        {
                            liveEra=wantedEra=CityViewBuilder.StreetEra(focusSite,settlement);
                            livePopulation=CityViewBuilder.PopulationOf(focusSite);
                            history=CityViewBuilder.History(focusSite,liveEra);
                            var order=settlement.UpgradeSchedule;
                            if(!order.Pending)
                                site=CityViewBuilder.MakeSite(focusSite,settlement,demo?.ChartSites,
                                    site.Terrain as CityViewTerrain,order.Built.Era,order.Built);
                            grown.Remove(liveEra);
                        }
                        StartGrowth();
                    }
                }
                else if(pending==null && shown!=null && shownKey==liveEra && shownFields!=CurrentFields)Present(shown);
            }
            if (pending != null && pending.IsCompleted)
            {
                var result = pending.Status == TaskStatus.RanToCompletion ? pending.Result
                    : new CityViewResult { Era = pendingEra, Error = pending.Exception };
                pending = null;
                bool expired=pendingKey==liveEra && pendingWorks!=(facilities?.Signature??0);
                if(!expired && result.Error==null)CacheResult(pendingKey,result);
                if (pioneerTown?.UsesPioneerCamp == true && WantedKey == liveEra) PresentPioneer();
                else if (!expired && pendingKey == WantedKey) Present(result);
                else if (!grown.TryGetValue(WantedKey,out var wanted)) StartGrowth();
                else if (shown!=wanted)Present(wanted);
            }
#if UNITY_EDITOR
            SetGameWheel(!IsCollapsed);
#endif
            if (!IsCollapsed) TickPresentation();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
#if UNITY_EDITOR
            SetGameWheel(false);
#endif
            ReleaseAtlas();
            stage?.Dispose();
        }
    }
}
