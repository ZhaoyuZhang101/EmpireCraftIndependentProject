using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;
using Unity.Profiling;

namespace Orbis.Flat
{
    // Presentation on the regular camera and terrain. The empire owns the seat,
    // village, territory and country; local construction belongs to this play session.
    public sealed partial class TownCivilizationDemo : MonoBehaviour
    {
        const float Step = .05f;
        const int MaxResidentSteps = 4, MaxResidentPaths = 2, BackgroundBatch = 4;
        const int ObjectLayer = 30;
        static readonly ProfilerMarker tickMarker = new ProfilerMarker("ORBIS.Towns.Tick");
        readonly Dictionary<int, TownSettlement> states = new Dictionary<int, TownSettlement>();
        internal int? ParchmentCompletedLots(EmpireWorld world, int cityId)
        {
            if (world != empire || !states.TryGetValue(cityId, out var town) || town.Village) return null;
            int count = town.Completed + town.CountCompletedReclaimedLots();
            if (town.UrbanExpansionTier >= 1) count += town.CountCompletedExpansionLots(1);
            if (town.UrbanExpansionTier >= 2) count += town.CountCompletedExpansionLots(2);
            return count;
        }

        readonly Dictionary<int, TownDemoView> views = new Dictionary<int, TownDemoView>();
        readonly List<TownSite> visible = new List<TownSite>();
        Func<TownSite, TownSettlement> mapTown;
        Func<TownSite, bool> mapHidden;
        Func<TownSite, CitySiegeMarks> mapSiege;
        readonly List<int> evict = new List<int>();
        readonly Dictionary<int, TownSite> byKey = new Dictionary<int, TownSite>();
        readonly HashSet<int> visibleKeys = new HashSet<int>();
        FlatWorldApp host;
        EmpireWorld empire;
        FlatMapRenderer map;
        FlatScrollNavigator nav;
        Camera cameraView;
        TownSiteCatalog catalog;
        TownAstarNavigation paths;
        TownRoadNetwork roads;
        TownBuildingShadows buildingShadows;
        readonly TownGroundPaving paving = new TownGroundPaving();
        TownDemoHud hud;
        TownGatheringMapLayer gathering;
        HanTownVillager.Preparation residentPreparation;
        float outdoorZoomUntil, crewZoomUntil;
        TownArmyMapLayer armies;
        TownBattlefieldView activeBattle;
        Action exitFieldBattle;
        Light sunlight;
        TownSite near, showcase;
        TownDemoView detailed;
        TownSettlement working;
        TownSite workSite;
        int workCity = -1, lastHabitatDay = -1, lastTreeFootprintSum = -1, lastSuburbanSyncSum = -1;
        float suburbanSyncCooldown;
        bool showStore, sampleWorkClock;
        int workTerrain;
        int developmentCursor;
        FlatTerrainFacts workFacts;
        float tileAngle, elapsed, remainder, refreshIn, hudIn;
        PlanetLocation lastVisibleCenter;
        bool lastVisibilityWasRegional, pendingFirstLane;
        int? wheelSite;
        int? cityWindowKey;
        int person = -1, rate = 1;
        bool geometryLast, paused, released, suspended;
        bool residentCacheHeld, suppressBattleAutoReopen;
        internal EmpireWorld Empire => empire;
        internal bool RegionVisible => nav && nav.IsFlat && !nav.IsAtlas && nav.PixelsPerTile >= Mathf.Clamp(nav.ReturnPixelsPerTile, 18, 26);
        internal bool ModelsVisible => nav && nav.PixelsPerTile >= Mathf.Clamp(nav.ReturnPixelsPerTile * .18f, 7f, 16f);
        internal bool IsCityWindowOpen => cityWindowKey.HasValue && byKey.ContainsKey(cityWindowKey.Value);
        internal TownSite CityWindowSite => cityWindowKey.HasValue && byKey.TryGetValue(cityWindowKey.Value, out var s) ? s : null;
        internal TownSettlement ActiveUiTown => cityWindowKey.HasValue && states.TryGetValue(cityWindowKey.Value, out var st) ? st : detailed?.Town;
        internal TownDemoView ActiveUiView => cityWindowKey.HasValue && views.TryGetValue(cityWindowKey.Value, out var v) ? v : detailed;
        internal bool HasSelection => inspected.IsValid || person >= 0 || showStore || IsCityWindowOpen;

        internal void OpenCityWindow(TownSite site, int initialTab = 0)
        {
            if (site == null || !states.ContainsKey(site.Key)) return;
            repairVisit=null;
            ClosePerson();
            hud?.SelectScholar(null);
            cityWindowKey = site.Key;
            showStore = initialTab == 2;
            hud?.SelectCityWindowTab(initialTab);
            hudIn = 0f;
        }

        internal void CloseCityWindow()
        {
            repairVisit=null;
            cityWindowKey = null;
            showStore = false;
            hudIn = 0f;
        }

        internal void FocusSite(TownSite site)
        {
            if (site == null || !nav) return;
            CloseCityWindow();
            if (nav.IsAtlas) nav.GoGlobe(host.CalendarDay);
            nav.Focus(site.Location, host.CalendarDay);
            refreshIn = 0f;
        }

        internal TownSite FindSiteForRural(int ruralId) => byKey.TryGetValue(-ruralId, out var s) ? s : null;
        internal TownSite FindSiteForCity(int cityId) => byKey.TryGetValue(cityId, out var s) ? s : null;

        internal HarvestStockpile StockpileFor(TownSite site)
        {
            if (site == null || empire?.Map == null) return null;
            int id = OverlandEconomyDirector.StockIdForSite(site.Key, site.Village);
            return FlatHarvestResources.Of(empire.Map).CityStock(id);
        }
        // Read-only HUD lookup. Selecting a site with no deliveries must not
        // initialise a world timber map or put an empty warehouse in the save.
        readonly HarvestStockpile emptyStockDisplay=new();
        HarvestStockpile DisplayStock(TownSite site)
        {
            if(site==null)return null;
            if(!FlatHarvestResources.TryGetExisting(empire?.Map,out var state))return emptyStockDisplay;
            int key=OverlandEconomyDirector.StockIdForSite(site.Key,site.Village);
            if(key<0)return state.Camp;
            return state.Cities.TryGetValue(key,out var stock) ? stock : emptyStockDisplay;
        }

        internal bool WorksFor(int cityId) => working != null && working.People.Length > 0 && workCity == cityId;
        internal void CaptureWork()
        {
            if (empire == null) return;
            double now = host && ReferenceEquals(host.World, empire.Map) ? host.CalendarDay : empire.Map.Day;
            foreach (var entry in states)
            {
                entry.Value.AdvanceTo(now, paused ? 0 : rate);
                empire.Map.TownWork[entry.Key] = entry.Value.CaptureWork();
            }
        }
        internal TownSite DemonstrationSite => showcase;
        internal TownDemoView DetailView => detailed;
        internal TownArmyMapLayer ArmyMap => armies;
        internal TownBattlefieldView ActiveFieldBattle => activeBattle;
        internal bool InExercise => activeBattle?.Encounter.Exercise.HasValue==true;
        internal bool SoundPaused => activeBattle?.Paused==true || paused && !InExercise;
        internal TownRoadNetwork Roads => roads;
        internal TownDemoHud BattleHud => hud;
#if UNITY_EDITOR
        internal TownAstarNavigation ResidentNavigation => paths;
        internal TownSettlement DevelopmentAt(int key) => states[key];
#endif

        internal void Initialize(FlatWorldApp app, EmpireWorld core, FlatMapRenderer renderer, Camera camera, VisualElement viewport)
        {
            host = app; empire = core; map = renderer; nav = app.Navigation; cameraView = camera;
            HanTownVillager.RetainCache(); residentCacheHeld = true;
            residentPreparation=HanTownVillager.Preparation.Begin();
            gameObject.layer = ObjectLayer;
            tileAngle = Mathf.PI * 2 / core.Width;
            paths = new TownAstarNavigation(transform);
            roads = new TownRoadNetwork(transform, core.Map, paths, renderer, core);
            roads.RestoreDispatches(core);
            roads.SettlementOf = site => site != null && states.TryGetValue(site.Key, out var st) ? st : null;
            buildingShadows = new TownBuildingShadows(camera);
            catalog = new TownSiteCatalog(core);
            hud = new TownDemoHud(viewport, this);
            gathering = new TownGatheringMapLayer(transform);
            armies = new TownArmyMapLayer(transform, core.Map);
            sunlight = TownDemoView.Child(transform, "聚落日照").gameObject.AddComponent<Light>();
            sunlight.type = LightType.Directional; sunlight.shadows = LightShadows.Soft;
            sunlight.shadowBias = .012f; sunlight.shadowNormalBias = .02f;
            sunlight.cullingMask = 1 << ObjectLayer; sunlight.renderMode = LightRenderMode.ForcePixel;
            gathering.EndFrame(streetView);
            sunlight.enabled = false;
            catalog.Refresh();
            PublishCatalog();
        }

        void PublishCatalog()
        {
            byKey.Clear();
            foreach (var site in catalog.Sites) byKey.Add(site.Key, site);
            evict.Clear();
            foreach (var pair in views)
                if (!byKey.TryGetValue(pair.Key, out var next) || !pair.Value.Rebind(next)) evict.Add(pair.Key);
            foreach (int key in evict)
            {
                if (views[key] == detailed) SetDetail(null);
                views[key].Dispose(); views.Remove(key);
            }
            visible.Clear();
            roads.Reconcile(catalog.Records);
            var locations = new PlanetLocation[catalog.Sites.Count];
            var strengths = new float[locations.Length];
            var footprints = new List<FlatTreeFootprint>(locations.Length);
            visibleKeys.Clear();
            foreach (var site in catalog.Settlements)
            {
                visibleKeys.Add(site.Key);
                if (!states.TryGetValue(site.Key, out var state))
                {
                    bool pioneer = !site.Village && site.City?.PioneerMotherRealmId >= 0;
                    state = new TownSettlement(site.Name, Vector2.zero, !pioneer && Established(site), site.Village, site.Key, pioneer);
                    BindState(site, state, out _);
                    bool hasSavedWork = empire.Map.TownWork.TryGetValue(site.Key, out var saved);
                    if (hasSavedWork) state.RestoreWork(saved);
                    else if (!pioneer) state.SeedUrbanHistory();
                    state.PublishWallWatch();
                    if (!pioneer || double.IsNaN(state.DevelopmentDay))
                    {
                        double now = host.CalendarDay;
                        state.DevelopmentDay = now;
                        if (pioneer && !hasSavedWork && site.City.FoundedMonth < empire.Month)
                        {
                            var runner = EmpireCraft.Presentation.EmpireCoreDriver.Instance?.Runner;
                            double month = runner?.World == empire ? runner.MapMonth(now) : empire.Month;
                            state.DevelopmentDay -= (month - site.City.FoundedMonth) * EmpireRunner.DaysPerMonth;
                        }
                    }
                    // A promoted prefecture receives a new positive key, but
                    // its streets and outstanding invoices belong to the site.
                    TownSettlement prior=null;
                    if (!hasSavedWork && site.PromotedSeat)
                        foreach (var previous in states.Values)
                            if (previous.Village && previous.Site?.Tile==site.Tile && !byKey.ContainsKey(previous.Site.Key))
                            { prior=previous; break; }
                    state.RegisterSurvey(prior);
                    states.Add(site.Key, state);
                    if(prior!=null)host.TransferPanorama(prior,state,catalog.Sites);
                }
                else if (!ReferenceEquals(state.Site, site))
                {
                    state.AdvanceTo(host.CalendarDay, paused ? 0 : rate);
                    BindState(site, state, out _);
                    state.RegisterSurvey();
                    state.PublishWallWatch();
                }
            }
            int tierSum = 0;
            var neighborCityBuf = new List<Vector2>(8);
            var neighborVillageBuf = new List<(Vector2 Offset, string Name)>(8);
            for (int i = 0; i < locations.Length; i++)
            {
                var site = catalog.Sites[i];
                var st = states[site.Key];
                if(site.Rural!=null)CityViewBuilder.RegisterMarket(site,catalog.Sites);
                neighborCityBuf.Clear();
                neighborVillageBuf.Clear();
                if (site.Scale > 0f)
                {
                    for (int j = 0; j < catalog.Settlements.Count; j++)
                    {
                        var other = catalog.Settlements[j];
                        if (other.Key == site.Key) continue;
                        double sep = TownRoadNetwork.Separation(site.Location, other.Location);
                        if (site.Village)
                        {
                            // Villages track nearby cities/villages so their modern township skirt stays clear of city cores & other village centers
                            if (!other.Village && sep <= tileAngle * 8.0)
                                neighborCityBuf.Add(site.LocalMetres(other.Location));
                            else if (other.Village && sep <= tileAngle * 4.0)
                                neighborVillageBuf.Add((site.LocalMetres(other.Location), other.Name));
                        }
                        else if (other.Village)
                        {
                            if (sep <= tileAngle * 7.5)
                                neighborVillageBuf.Add((site.LocalMetres(other.Location), other.Name));
                        }
                        else if (sep <= tileAngle * 14.0)
                        {
                            neighborCityBuf.Add(site.LocalMetres(other.Location));
                        }
                    }
                }
                var nextCities = neighborCityBuf.Count > 0 ? neighborCityBuf.ToArray() : Array.Empty<Vector2>();
                var nextVillages = neighborVillageBuf.Count > 0 ? neighborVillageBuf.ToArray() : Array.Empty<(Vector2 Offset, string Name)>();
                bool neighborsChanged = st.NeighborOffsetsMetres == null || st.NeighborOffsetsMetres.Length != nextCities.Length
                    || st.NeighborVillagesMetres == null || st.NeighborVillagesMetres.Length != nextVillages.Length;
                for (int k = 0; !neighborsChanged && k < nextCities.Length; k++)
                    if ((st.NeighborOffsetsMetres[k] - nextCities[k]).sqrMagnitude > 1f) neighborsChanged = true;
                for (int k = 0; !neighborsChanged && k < nextVillages.Length; k++)
                    if ((st.NeighborVillagesMetres[k].Offset - nextVillages[k].Offset).sqrMagnitude > 1f) neighborsChanged = true;
                st.NeighborOffsetsMetres = nextCities;
                st.NeighborVillagesMetres = nextVillages;
                if (neighborsChanged) st.NeighborRevision++;
                tierSum += FootprintStage(st);
                float clearRadius = site.Village ? st.UrbanOuterRadiusMetres : Mathf.Max(16f, st.UrbanOuterRadiusMetres - 1f);
                AddTreeFootprints(footprints, site, st, clearRadius);
                locations[i] = site.Location; strengths[i] = site.Strength;
            }
            lastTreeFootprintSum = tierSum;
            nextFarmReview=0;reviewDay=double.NaN;
            evict.Clear();
            foreach (var pair in states) if (!visibleKeys.Contains(pair.Key)) evict.Add(pair.Key);
            foreach (int key in evict)
            {
                if (workSite?.Key == key) StopWork();
                states[key].RegisterFarm(null,false);
                states.Remove(key);
                empire.Map.TownWork.Remove(key);
            }
            if (workSite != null && byKey.TryGetValue(workSite.Key, out var replacement))
                BindWork(replacement, working);
            FlatPhysicalTrees.SetTownFootprints(empire.Map, footprints.ToArray());
            lastHabitatDay = -1;
            map.TownLights.Set(locations, strengths);
            showcase = ChooseShowcase();
            near = null;
            refreshIn = 0;
        }

        TownSite ChooseShowcase()
        {
            // Prefer a genuine river-side city with a recorded satellite village.
            var parents = new HashSet<int>();
            foreach (var site in catalog.Sites)
            {
                if (!site.Village) continue;
                var seat = empire.CityAt(site.Tile);
                if (seat != null) parents.Add(seat.Tile);
            }
            TownSite best = null; float bestScore = float.NegativeInfinity;
            foreach (var site in catalog.Sites)
            {
                if (site.Village) continue;
                float score = site.RiverScore + (parents.Contains(site.Tile) ? 3 : 0);
                // Show the rural economy on a real, productive site when one is available.
                if (FlatPhysicalTrees.TryFindNear(empire.Map, site.Location.Longitude, site.Location.Latitude,
                    site.Scale * TownSettlement.GatheringRadius, true, out _)) score += 2;
                if (FlatWildlifeSimulation.HabitatSuitability(empire.Map, site.Tile, WildlifeSpecies.Rabbit) > 0) score += .5f;
                if (score <= bestScore) continue;
                best = site; bestScore = score;
            }
            return best ?? (catalog.Sites.Count == 0 ? null : catalog.Sites[0]);
        }

        internal bool FocusRegion(int selectedTile)
        {
            TownSite target = showcase;
            if (selectedTile >= 0)
            {
                var owner = empire.CityAt(selectedTile);
                foreach (var site in catalog.Sites)
                {
                    if (site.Tile == selectedTile) { target = site; break; }
                    if (owner != null && site.Tile == owner.Tile) target = site;
                }
            }
            if (target == null) return false;
            if (nav.IsAtlas) nav.GoGlobe(host.CalendarDay);
            nav.Focus(target.Location, host.CalendarDay);
            refreshIn = 0;
            return true;
        }

        // The camera can be over the far gate even when the founding junction
        // is several screens away. Use the published plan, not the demo's hut radius.
        float ReachMetres(TownSite s)
        {
            bool known=states.TryGetValue(s.Key,out var town);
            if(!FlatCityMaps || (known && town.UsesPioneerCamp))
                return known?town.UrbanOuterRadiusMetres:(s.Village?13f:18f);
            float extent=cityMaps?.StreetRadius(s.Key)??0;
            extent=extent>0 ? extent : s.Village ? 145f : 510f;
            if(known && town.Cropland!=null)
                foreach(var field in town.Cropland.Plots)extent=Mathf.Max(extent,(float)(field.Centre.Length+field.Radius+3));
            return extent;
        }

        internal void BeforeWheel(Vector2 screen, float delta)
        {
            if (delta >= 0 || !RegionVisible || !nav.TryGetPlanetLocation(screen, out var loc)) return;
            wheelSite = null;
            bool crew = gathering.HasWorkNear(loc, tileAngle * .25f);
            if (crew || roads.HasPioneerNear(loc, tileAngle * .25f))
            {
                outdoorZoomUntil = Time.unscaledTime + .75f;
                nav.SetTownZoomAvailable(true);
                if (crew && FlatCityMaps && host.StreetViewEnabled && detailed == null && activeBattle == null)
                {
                    crewZoomUntil = outdoorZoomUntil;
                    nav.SetStreetScale(nav.GroundMetre);
                }
            }
            foreach (var site in visible)
            {
                float outerMetres=ReachMetres(site);
                states.TryGetValue(site.Key,out var st);
                if (TownRoadNetwork.Separation(loc, site.Location) >= site.Scale * outerMetres + tileAngle * .14f) continue;
                wheelSite = site.Key;
                nav.SetTownZoomAvailable(true);
                if (FlatCityMaps && host.StreetViewEnabled && st != null && !st.UsesPioneerCamp)
                    nav.SetStreetScale(site.Scale * CityViewTerrain.TownMetresPerCityMetre / tileAngle);
                break;
            }
        }

        static readonly ProfilerMarker visibleSites=new("ORBIS.Visibility.Sites");
        static readonly ProfilerMarker roadRevision=new("ORBIS.Visibility.CheckTerrain");
        static readonly ProfilerMarker empireRoad=new("ORBIS.Visibility.EmpireRoad");
        static readonly ProfilerMarker ruralRoad=new("ORBIS.Visibility.RuralRoad");

        void FindVisible(PlanetLocation center)
        {
            using var survey=visibleSites.Auto();
            pendingFirstLane=false;
            visible.Clear();
            float reach = ViewRadius();
            var rect = cameraView.pixelRect;
            float villageMargin = nav.PixelsPerTile * 1.65f;
            float cityMargin = nav.PixelsPerTile * 5.6f;
            var villageRect = Rect.MinMaxRect(rect.xMin - villageMargin, rect.yMin - villageMargin, rect.xMax + villageMargin, rect.yMax + villageMargin);
            var cityRect = Rect.MinMaxRect(rect.xMin - cityMargin, rect.yMin - cityMargin, rect.xMax + cityMargin, rect.yMax + cityMargin);
            foreach (var site in catalog.Sites)
            {
                double separation=TownRoadNetwork.Separation(site.Location,center);
                float radius=ReachMetres(site)*site.Scale;
                if (separation > reach + Mathf.Max(radius, tileAngle*(site.Village?1.4f:5.4f))) continue;
                // A close-up can show a neighbourhood whose founding junction lies outside
                // the draped terrain mesh. Keep the site's cache alive while crossing it.
                if (FlatCityMaps && separation < radius+reach
                    || nav.TryProjectLocationToScreen(site.Location, out var point) && (site.Village ? villageRect : cityRect).Contains(point))
                    visible.Add(site);
            }
            double Score(TownSite s)
            {
                double d=TownRoadNetwork.Separation(s.Location,center);
                if(!FlatCityMaps) return d;
                if(d<s.Scale*345 && states.TryGetValue(s.Key,out var town) && town.Cropland?.Plots.Count>0)
                {
                    var p=town.Cropland.Chart.Local(center.Longitude,center.Latitude);
                    foreach(var q in town.Cropland.Plots)if(q.Contains(p,.32))return d-100;
                }
                double outside=Math.Max(0,d-s.Scale*ReachMetres(s));
                return d*(s.Village?1/.38:1/.62)+outside*3;
            }
            visible.Sort((a,b)=>Score(a).CompareTo(Score(b)));
            if (visible.Count > 24) visible.RemoveRange(24, visible.Count - 24);
            visibleKeys.Clear();
            foreach (var site in visible) visibleKeys.Add(site.Key);
            evict.Clear();
            foreach (var pair in views)
                if (!visibleKeys.Contains(pair.Key) || FlatCityMaps && pair.Value != detailed) evict.Add(pair.Key);
            foreach (int key in evict)
            {
                if (views[key] == detailed) SetDetail(null);
                views[key].Dispose(); views.Remove(key);
            }
            foreach (var site in visible)
            {
                if (views.ContainsKey(site.Key) || FlatCityMaps) continue;
                views.Add(site.Key, new TownDemoView(transform, site, states[site.Key], map.World));
            }
            near = visible.Count > 0 ? visible[0] : null;
            double bestNearScore = double.MaxValue;
            foreach (var s in visible)
            {
                double sep = TownRoadNetwork.Separation(s.Location, center);
                float outerM = states.TryGetValue(s.Key, out var st) ? st.UrbanOuterRadiusMetres : (s.Village ? 13f : 18f);
                double score = FlatCityMaps ? Score(s) : sep - s.Scale * outerM;
                if (score < bestNearScore) { bestNearScore = score; near = s; }
            }
            using(roadRevision.Auto())roads.CheckTerrain();
            // Finding and sampling a new A* corridor can block navigation. Existing roads
            // keep drawing while the camera moves; survey the next one after it comes to rest.
            if (nav.IsPointerDragging || nav.IsZoomMoving) return;
            using(empireRoad.Auto())
                if (roads.DiscoverEmpireRoad(catalog.Records, center, reach)) return;
            // Directly opening the first street also creates the map and the
            // workers' meshes. Move only a yet-to-be-surveyed local lane off
            // that frame. Never defer an existing route or a saved dispatch.
            if(cityMaps==null && FlatCityMaps && RegionVisible && host.StreetViewEnabled &&
                near?.Scale>0 && roads.Links.Count==0 && empire.OverlandDispatches.Count==0 &&
                CityMapLayer.PixelsPerMetre(nav,near,tileAngle)>=LivingCitySurface.StartPpm)
            {
                pendingFirstLane=true;
                return;
            }
            DiscoverLocalLane();
        }

        void DiscoverLocalLane()
        {
            foreach (var site in visible)
            {
                if (!roads.NeedsDiscovery(site)) continue;
                using(ruralRoad.Auto())roads.Discover(site, catalog.Sites);
                break;
            }
        }

        bool Established(TownSite site)
        {
            double founded = site.Village ? RuralSettlementSystem.At(site.Tile % empire.Width, site.Tile / empire.Width)?.founded ?? 0d
                : empire.Cities[site.Key].FoundedMonth;
            return founded <= 0 || founded < empire.Month;
        }

        float ViewRadius() => tileAngle * (1 + .75f * cameraView.pixelRect.size.magnitude / Mathf.Max(1, nav.PixelsPerTile));

        void BindState(TownSite site, TownSettlement state, out int cityId)
        {
            var city = empire.CityAt(site.Tile);
            cityId = city?.Id ?? (site.Village ? int.MaxValue + site.Key : site.Key);
            state.BindWorksite(empire.Map, site, city?.Realm?.Id ?? -1, cityId);
        }

        void BindWork(TownSite site, TownSettlement state)
        {
            bool refreshPaths = working == state && (workTerrain != empire.Map.EffectiveTerrainRevision
                || workFacts != empire.Map.Facts || !TownDemoView.SameGround(workSite, site));
            if (refreshPaths) paths.UnbindTown(working);
            workSite = site;
            working = state;
            workTerrain = empire.Map.EffectiveTerrainRevision; workFacts = empire.Map.Facts;
            BindState(site, state, out workCity);
            if (refreshPaths) paths.BindTown(working);
            sampleWorkClock = true;
        }

        internal HarvestStockpile Warehouse => StockpileFor(workSite);

        void StopWork()
        {
            if (working == null) return;
            paths.UnbindTown(working);
            working = null; workSite = null; workCity = -1; remainder = 0;
        }

        void AdvanceBackground(double day, Vector3 sun)
        {
            var sites = catalog.Settlements;
            for (int i = 0; i < Math.Min(sites.Count, BackgroundBatch); i++)
            {
                if (developmentCursor >= sites.Count) developmentCursor = 0;
                var town = states[sites[developmentCursor++].Key];
                town.AdvanceTo(day, paused ? 0 : rate);
                if (town != working) town.SampleNightWatch(day, sun);
            }
        }

        void FlushDevelopment()
        {
            foreach (var state in states.Values) state.AdvanceTo(host.CalendarDay, paused ? 0 : rate);
        }

        void RunWork(float dt, bool advance, Vector3 sun)
        {
            if (working == null) return;
            var up = PlanetCoordinateSystem.SurfaceNormal(workSite.Location);
            float altitude = (float)(up.X * sun.x + up.Y * sun.y + up.Z * sun.z);
            double now = host.CalendarDay;
            if (sampleWorkClock || !advance)
            {
                working.Tick(0, now, altitude);
                sampleWorkClock = false;
            }
            if (!advance) return;
            // The calendar drives construction. Street movement has a bounded visual
            // catch-up so a fast-forward or a stalled frame cannot flood local A*.
            remainder = Mathf.Min(MaxResidentSteps * Step, remainder + dt * host.TownClockRate * rate);
            while (remainder >= Step)
            {
                working.Tick(Step, now, altitude);
                remainder -= Step;
            }
        }

        void SetDetail(TownDemoView next)
        {
            if (next == detailed) return;
            if (detailed != null)
            {
                if (ReferenceEquals(host.World, empire.Map)) detailed.Town.AdvanceTo(host.CalendarDay, paused ? 0 : rate);
                detailed.ReleaseResidents();
            }
            StopWork();
            detailed = next;
            ClearSelection();
            if (next != null && working != next.Town)
            {
                // Catch up the unseen interval before the crew takes ownership of its beds.
                next.Town.AdvanceTo(host.CalendarDay, paused ? 0 : rate);
                BindWork(next.Site, next.Town);
                paths.BindTown(working);
            }
        }

        internal void OpenFieldBattle(TownArmyMapLayer.FieldBattleEncounter encounter) => OpenFieldBattle(encounter, null);

        internal void OpenFieldBattle(TownArmyMapLayer.FieldBattleEncounter encounter, RtsBattleEra? eraOverride)
        {
            if (encounter == null || !encounter.CanObserve || encounter.Contact?.Cancelled==true ||
                encounter.Ck3Sim?.IsFinished == true || encounter.Ck3Sim?.Phase==Ck3BattlePhase.Pursuit || !nav) return;
            CloseFieldBattle(returnToMap: false);
            suppressBattleAutoReopen = false;
            siegeVisit=null;
            SetDetail(null);
            if (armies != null) armies.InspectedFieldBattleKey = -1;
            activeBattle = new TownBattlefieldView(transform, encounter,
                TownBattlefieldView.NominalMetre(empire.Map, tileAngle), eraOverride);
            // Grand Battlefield camera vista: wide panoramic framing showing ALL 16 regiments & rear 3-gun batteries!
            float openPxPerTile = activeBattle.Sim.Era != RtsBattleEra.Classic ? 820f : 1580f;
            if(encounter.Exercise.HasValue && encounter.Theater==EeBattleTheater.Land &&
                activeBattle.Sim.Era==RtsBattleEra.Classic)openPxPerTile=1540;
            float scale = nav.TownResolutionScale;
            nav.BeginTownView(encounter.Location, openPxPerTile / scale, host.CalendarDay);
            nav.BattlefieldVisible=true;
            host.ShowFieldDesk(true);
            armies?.HideAll();
            if(encounter.Exercise.HasValue)
            {
                activeBattle.Paused=true;
                activeBattle.SpeedMultiplier=.5f;
                host?.SetTownStatus("演武场 · 点开战开始。左键选军，右键移动或集火。演练不计战损。");
                return;
            }
            string battleTag = encounter.Ck3Sim != null
                ? $"（接管第{encounter.Ck3Sim.BattleDay}日·{Ck3BattleSimulation.PhaseLabel(encounter.Ck3Sim.Phase)}）"
                : "";
            host?.SetTownStatus($"已进入实时 3D AI观战：{activeBattle.Sim.EraDisplayLabel} · {encounter.AttackerRealm.Name} vs {encounter.DefenderRealm.Name}{battleTag}，退出将无缝回写大地图会战。");
        }

        TownSite siegeVisit;
        float siegeVisitUntil;
        CityPoint pendingWall;
        int stableSurvey;

        void FinishSiegeVisit()
        {
            var target=siegeVisit;
            if(target==null)return;
            // Yield immediately to a manual drag, wheel or another camera job.
            if(Time.unscaledTime>siegeVisitUntil || !nav || nav.IsPointerDragging || nav.IsZoomMoving ||
                activeBattle!=null || !host.StreetViewEnabled || !nav.TownViewActive)
            { siegeVisit=null;return; }
            if(streetView?.Site?.Key!=target.Key || !streetView.Visible || !streetView.Paved ||
                streetView.StreetOpacity<.999f)return;
            // The provisional drawing is replaced when paving is complete.
            // Require a stable segment and read it from the displayed survey.
            var section=streetView.SiegeTarget();
            if(section.Length<=0)return;
            if(!pendingWall.Equals(section.Centre)){pendingWall=section.Centre;stableSurvey=0;}
            if(++stableSurvey<3)return;
            siegeVisit=null;
            var point=new Vector2((float)pendingWall.X,(float)pendingWall.Y);
            float step=target.Scale*CityViewTerrain.TownMetresPerCityMetre;
            nav.FocusTownView(target.Offset(point*CityViewTerrain.TownMetresPerCityMetre),22f*tileAngle/step,host.CalendarDay);
        }

        internal void OpenSiegeBattle(TownArmyMapLayer.SiegeBattleEncounter siege)
        {
            if (siege == null || !nav) return;
            CloseFieldBattle(returnToMap: false);
            // A strategic cell centre can be well outside a coastal town.
            var target = FindSiteForCity(siege.CityId);
            bool surveyed = target?.District != null && target.Tile == siege.Tile;
            float scale = surveyed ? nav.TownResolutionScale : 1f;
            siegeVisit=null;
            if(FlatCityMaps && surveyed && host.StreetViewEnabled && target.Scale>0 &&
                TownWallDefense.TryGetContact(target.City,target.Key,target.Tile,out var incident) &&
                incident.Side>=0 && (incident.HasAssaultInfantry || TownWallDefense.Investment(target.City,target.Key,target.Tile)!=null))
            {
                float step=target.Scale*CityViewTerrain.TownMetresPerCityMetre;
                cityMaps?.RefreshSiege(target.Key,SiegeMarks(target));
                siegeVisit=target;
                stableSurvey=0;
                siegeVisitUntil=Time.unscaledTime+14;
                nav.SetTownZoomAvailable(true);
                nav.SetStreetScale(step/tileAngle);
                nav.BeginTownView(target.Location,4.5f*tileAngle/step,host.CalendarDay);
            }
            else nav.BeginTownView(surveyed ? target.Location : siege.Location, 1080f / scale, host.CalendarDay);
            refreshIn = 0f;
            host?.SetTownStatus(FlatCityMaps
                ? $"{siege.CityName}被围：{siege.AttackerRealm?.Name}约{siege.AttackerTotal:N0}人攻城，{siege.DefenderRealm?.Name}守军约{siege.DefenderTotal:N0}人。"
                : $"已进入{siege.CityName}攻城战场（进攻方 vs 城内守军）：可点击炮兵或守军单位查看RTS属性并下达主动突围指令。");
        }

        internal void CloseFieldBattle(bool returnToMap = true)
        {
            if (activeBattle == null) return;
            var loc = activeBattle.Center;
            activeBattle.SyncBackToCk3AndCorps();
            armies?.RefreshCampaignMap(empire);
            activeBattle.Dispose();
            activeBattle = null;
            if(nav) nav.BattlefieldVisible=false;
            if(host) host.ShowFieldDesk(false);
            suppressBattleAutoReopen = true;
            hud?.HideBattleHud();
            if (returnToMap && nav) nav.Focus(loc, host.CalendarDay);
        }

        internal void Suspend()
        {
            if (suspended || released) return;
            suspended = true;
            if(nav)nav.EndPartyTracking();
            CloseFieldBattle(returnToMap: false);
            CloseCityWindow();
            SetDetail(null);
            hud.Root.style.display = DisplayStyle.None;
            foreach (var view in views.Values) view.Root.gameObject.SetActive(false);
            gathering?.Hide(); hud.ShowGatheringTip(default, null);
            roads.Hide(); armies?.HideAll(); sunlight.enabled = false;
            if (InStreets) ClosePerson();
            streetView?.Hide();
            cityMaps?.Hide();
            TownWatchLighting.Clear();
            nav.SetTownZoomAvailable(false);
            nav.SetTownFootprint(default, 0);
        }

        internal void UpdateGatheringHover(Vector2 screen, bool overTerrain)
        {
            string text = null;
            if (overTerrain && InStreets && streetView.FieldWorkerAt(screen,out text)) { }
            else if (overTerrain && InStreets && streetView.SoldierAt(screen,out text)) { }
            else if (overTerrain && InStreets && streetView.PersonAt(screen,out var resident))
                text = resident.Name + " · " + streetView.Activity(resident);
            else if (overTerrain && InStreets && streetView.FreightAt(screen,out text)) { }
            else if (overTerrain && InStreets && streetView.SignAt(screen,out text)) { }
            else if (overTerrain && InStreets && streetView.RecoveryAt(screen,out text)) { }
            else if (overTerrain && InStreets && streetView.GateAt(screen,out int gate)) text = streetView.GateTip(gate);
            else if (overTerrain && InStreets && streetView.WallAt(screen,out int section)) text = streetView.WallTip(section);
            else if (overTerrain && InStreets && gathering.TryHover(cameraView,screen,out text)) { }
            else if (overTerrain && InStreets && streetView.TryAmenityTip(screen,out text)) { }
            else if (overTerrain && InStreets && streetView.RoomAt(screen,out var building)) text = streetView.RoomTip(building);
            else if (overTerrain && !roads.TryInspectPioneer(cameraView, screen, out text))
                gathering.TryHover(cameraView, screen, out text);
            hud.ShowGatheringTip(screen, text);
        }

        // Implemented only by the rendering probe. The first paper sheet
        // can finish before there is a street camera to profile.
        partial void ProfileTownPhase(string stage);
        internal void Tick(float dt, bool animate, bool natural, bool showHud, Vector3 sun)
        {
            using var sample = tickMarker.Auto();
            ProfileTownPhase("town");
            if (released) return;
            streetView?.ProcessRetiredModels();
            if (!ReferenceEquals(EmpireWorld.Current, empire)) { Suspend(); return; }
            if (suspended)
            {
                suspended = false;
                hud.Root.style.display = DisplayStyle.Flex;
                foreach (var view in views.Values) view.Root.gameObject.SetActive(true);
                refreshIn = 0;
            }
            // A month being settled over several frames changes the land more than once; the towns follow when it is done.
            if (!EmpireSimulation.InMonth(empire) && catalog.Refresh()) PublishCatalog();
            if (nav.MovingResident>=0) UpdateTrackedResident();
            else UpdateTrackedShipment();
            ProfileTownPhase("surveys");
            if(residentPreparation?.Advance()==true)residentPreparation=null;
            AdvanceSurveys();
            AdvanceHousing();
            ProfileTownPhase("background");
            AdvanceBackground(host.CalendarDay, sun);
            ProfileTownPhase("habitat");
            paths.BeginResidentFrame(MaxResidentPaths);
            int day = (int)Math.Floor(host.CalendarDay);
            if (day != lastHabitatDay)
            {
                lastHabitatDay = day;
                foreach (var site in catalog.Sites)
                {
                    float urbanR = states.TryGetValue(site.Key, out var hst) ? hst.UrbanOuterRadiusMetres : 18f;
                    TownHabitat.Survey(empire.Map, site, day, urbanR);
                }
            }
            bool advancing = animate && !paused;
            if (activeBattle?.Encounter?.Contact?.Cancelled==true) CloseFieldBattle();
            bool local = natural && ModelsVisible;
            bool names = showHud && RegionVisible;
            ProfileTownPhase("visibility");
            hud.BeginPins();
            hud.BeginBattlePins();
            if (!local)
            {
                repairVisit=null;
                if (advancing) roads.AdvanceOffscreenJourneys(dt * rate);
                gathering.Hide(); hud.ShowGatheringTip(default, null);
                if (geometryLast)
                {
                    CloseFieldBattle(returnToMap: false);
                    SetDetail(null);
                    foreach (var view in views.Values) view.Dispose();
                    views.Clear(); visible.Clear(); near = null;
                    roads.Hide();
                    if (InStreets) ClosePerson();
                    streetView?.Hide();
                    cityMaps?.Hide();
                    hud.PinPanorama(default, false);
                    nav.SetTownFootprint(default, 0);
                }
                nav.SetTownZoomAvailable(false);
                TownWatchLighting.Clear();

                // Even at Globe / Nations wide strategic zoom, render CK3 3D representative soldiers, march arrows & army tokens!
                var mapXy = nav.CenterTile;
                var mapCenter = PlanetCoordinateSystem.FromMapUV(mapXy.x / empire.Width, mapXy.y / empire.Height);
                if (nav.IsGlobe && nav.TryGetPlanetLocation(cameraView.pixelRect.center, out var globeFront)) mapCenter = globeFront;
                Vector3 mapSun = TownArchitecture.BindMapLighting(nav, mapCenter, showResidents: true);
                armies?.Draw(empire, nav, cameraView, hud, null, mapCenter, nav.IsGlobe ? 1.55f : ViewRadius(),
                    roads.CurrentMapMonth(empire, host.CalendarDay), advancing ? dt : 0f,
                    suppressForCloseView: false, showLabels: showHud && nav.IsFlat,
                    onOpenFieldBattle: OpenFieldBattle, onOpenSiegeBattle: OpenSiegeBattle,
                    onSelectCorps: (r, c) =>
                    {
                        if (armies != null) armies.InspectedFieldBattleKey = -1;
                        host?.SetTownStatus($"选中军团：{r.Name} 第{Math.Max(1, c.serial)}军（{Mathf.RoundToInt(c.strength):N0}人 · 士气 {c.org:0}）");
                    });

                gathering.EndFrame(streetView);
            sunlight.enabled = armies != null && armies.VisibleArmyCount > 0 && mapSun.sqrMagnitude > 1e-8f;
                if (sunlight.enabled) sunlight.transform.rotation = Quaternion.LookRotation(-mapSun);

                if (nav.IsFlat && armies != null && armies.TryGetInspectedFieldBattle(out var globeInspected))
                    hud.UpdateCk3MapBattleHud(globeInspected, () => OpenFieldBattle(globeInspected), () => armies.InspectedFieldBattleKey = -1);
                else
                    hud.HideBattleHud();
                hud.ShowStreetControls(null);
                hud.EndPins(); hud.EndBattlePins();
                RefreshCityInfo(dt,showHud,false);
                geometryLast = false; wheelSite = null; refreshIn = 0;
                return;
            }
            geometryLast = true;
            var xy = nav.CenterTile;
            var center = nav.IsFlat && !nav.IsAtlas ? nav.ChartCentre :
                PlanetCoordinateSystem.FromMapUV(xy.x / empire.Width, xy.y / empire.Height);
            if (nav.IsGlobe && nav.TryGetPlanetLocation(cameraView.pixelRect.center, out var front)) center = front;
            refreshIn -= dt;
            // The local projection can open over the same centre as the globe.
            // Reproject its sites before using the visible list to limit city zoom.
            bool regional = RegionVisible;
            if (refreshIn <= 0 || regional != lastVisibilityWasRegional || TownRoadNetwork.Separation(lastVisibleCenter, center) > ViewRadius() * .45f)
            {
                FindVisible(center);
                lastVisibilityWasRegional = regional;
                lastVisibleCenter = center;
                refreshIn = .18f;
            }
            else if(pendingFirstLane)
            {
                // A new survey above supersedes this one. No previous world,
                // camera target, terrain sample or path request is retained.
                pendingFirstLane=false;
                using(roadRevision.Auto())roads.CheckTerrain();
                if(!nav.IsPointerDragging && !nav.IsZoomMoving)DiscoverLocalLane();
            }
            ProfileTownPhase("focus-town");
            TownSite focus = near;
            bool aimed = RegionVisible && wheelSite.HasValue && byKey.TryGetValue(wheelSite.Value, out var pointed)
                && (FlatCityMaps || views.ContainsKey(wheelSite.Value))
                && nav.TryProjectLocationToScreen(pointed.Location, out var screen) && cameraView.pixelRect.Contains(screen);
            if (aimed) focus = byKey[wheelSite.Value];
            else wheelSite = null;
            float distance = focus == null ? float.MaxValue : (float)TownRoadNetwork.Separation(focus.Location, center) / tileAngle;
            float focusOuterMetres = focus!=null ? ReachMetres(focus) : 0;
            float radius = focus == null ? 0 : focus.Scale * focusOuterMetres / tileAngle;
            float inputMargin = Mathf.Clamp(100f / nav.PixelsPerTile, .07f, .3f);
            bool overTown = RegionVisible && (aimed || distance < radius + inputMargin + (detailed == null ? 0 : .06f));
            float resolution = nav.TownResolutionScale;
            float detailLimit = Mathf.Clamp(nav.NativeMaximumPixelsPerTile * 1.1f, 280f / resolution, 760f / resolution);
            float battleRadius = tileAngle * resolution * 1.15f;
            bool overFieldBattle = activeBattle != null || (RegionVisible && armies != null && armies.TryFindBattleNear(center, battleRadius, out _));
            if (activeBattle != null && (!nav.IsFlat || nav.PixelsPerTile < detailLimit * (activeBattle.Sim.Era != RtsBattleEra.Classic ? 0.45f : 0.62f)))
                CloseFieldBattle(returnToMap: false);
            if (suppressBattleAutoReopen && (!nav.IsFlat || nav.PixelsPerTile < detailLimit * 0.72f))
                suppressBattleAutoReopen = false;
            if (activeBattle == null && !suppressBattleAutoReopen && !overTown && RegionVisible && nav.PixelsPerTile >= detailLimit * 0.95f &&
                armies != null && armies.TryFindBattleNear(center, battleRadius, out var zoomEncounter))
            {
                OpenFieldBattle(zoomEncounter);
            }
            TownDemoView nextDetail = null;
            if (activeBattle == null && overTown && nav.PixelsPerTile >= detailLimit * (detailed == null ? 1 : .91f) &&
                states.TryGetValue(focus.Key, out var focusedTown) && (!FlatCityMaps || focusedTown.UsesPioneerCamp ||
                    // Keep the builders at the first roof while its street picture is in flight.
                    focusedTown.UsesPaidStreets && detailed?.Town == focusedTown && cityMaps?.HasPublishedStreets(focus.Key) != true))
            {
                if (!views.TryGetValue(focus.Key, out nextDetail))
                {
                    nextDetail = new TownDemoView(transform, focus, focusedTown, map.World);
                    views.Add(focus.Key, nextDetail);
                }
            }
            var previousDetail = detailed;
            SetDetail(nextDetail);
            if (FlatCityMaps && previousDetail != null && previousDetail != detailed)
            {
                views.Remove(previousDetail.Site.Key);
                previousDetail.Dispose();
            }
            if (detailed != null)
            {
                paths.UpdateModernSidewalkCosts(detailed.Town);
                detailed.Town.RefreshCensus();
                if (person >= detailed.Town.People.Length) ClearSelection();
                detailed.Town.AdvanceTo(host.CalendarDay, paused ? 0 : rate);
                RunWork(dt, advancing, sun);
            }
            ProfileTownPhase("evolution");
            SyncSuburbanEvolution(dt);
            RefreshExpandedTreeFootprints();
            if (RegionVisible && focus != null && (!FlatCityMaps || detailed != null))
            {
                var town = states[focus.Key];
                var mask = nav.PixelsPerTile > 56 ? paving.For(town) : null;
                nav.SetTownFootprint(focus.Location, focus.Scale, TownDemoView.GroundLayout(town), mask);
            }
            else nav.SetTownFootprint(default, 0);
            ProfileTownPhase("households");
            bool showParties = RegionVisible && activeBattle == null;
            if(showParties && detailed==null)
                roads.PrepareHouseholds(empire,nav,cameraView,center,ViewRadius(),roads.CurrentMapMonth(empire,host.CalendarDay),
                    advancing,overTown && FlatCityMaps && host.StreetViewEnabled ? focus : null);
            else roads.HideHouseholds();
            ProfileTownPhase("gathering");
            gathering.Streets=streetView;
            if (showParties)
                gathering.Draw(empire, catalog.Sites, nav, cameraView, center, ViewRadius(), tileAngle, host.CalendarDay, animate);
            else gathering.Hide();
            ProfileTownPhase("views");
            Vector3 shadowDirection = TownArchitecture.BindMapLighting(nav, activeBattle != null ? activeBattle.Center : center, true);
            buildingShadows.Bind(nav.SurfaceMaterial);
            if (advancing) elapsed += dt * rate;
            foreach (var site in visible)
            {
                if (states.TryGetValue(site.Key, out var siteTown))
                    roads.SyncExternalCorridorClearance(site, siteTown);
                if (!views.TryGetValue(site.Key, out var view))
                {
                    // no model view (the town is a flat street map): clickable city nameplate + siege status line
                    if (names && !InStreets && activeBattle == null && !IsCityWindowOpen &&
                        nav.TryProjectLocationToScreen(site.Offset(new Vector2(0, 7)), out var namePoint))
                    {
                        var clickedSite = site;
                        float nameOffset = hud.RegionalCityLabelOffset(namePoint, siteTown, nav, cityMaps) - 3f;
                        hud.PinCity(site, namePoint, nameOffset, () => OpenCityWindow(clickedSite),siteTown);
                        var marks = cityMaps?.SiegeOf(site.Key);
                        if (marks != null && marks.UnderAttack) hud.Pin(true, SiegeLine(site,marks), namePoint, nameOffset + TownDemoHud.CityPinRowSpacing);
                    }
                    continue;
                }
                bool models = activeBattle==null && (!FlatCityMaps || view == detailed);
                if (view.Root.gameObject.activeSelf != models) view.Root.gameObject.SetActive(models);
                if (models)
                {
                    if (view != detailed) view.Town.SampleNightWatch(host.CalendarDay, sun);
                    view.Refresh(nav, view == detailed, advancing, buildingShadows, cameraView, remainder, advancing ? dt * host.TownClockRate * rate : 0f);
                }
                if (names && activeBattle == null && !IsCityWindowOpen &&
                    nav.TryProjectLocationToScreen(site.Offset(new Vector2(0, view == detailed ? 6 : 7)), out var point))
                {
                    var clickedSite = site;
                    hud.PinCity(site, point, view == detailed ? -4f : -3f, () => OpenCityWindow(clickedSite),siteTown);
                }
                if (names && view == detailed) { hud.PinMonarch(view, cameraView); hud.PinStreetPerson(view, inspected); view.PinNotableFamilies(cameraView, hud); }

                if (names && view == detailed) view.PinAcademyDebates(cameraView, hud, host);
            }
            if (FlatCityMaps)
            {
                cityMaps ??= new CityMapLayer(transform);
                mapTown ??= s => states[s.Key];
                mapHidden ??= s => activeBattle!=null || detailed != null && detailed.Site == s;
                mapSiege ??= SiegeMarks;
                ProfileTownPhase("sheets");
                cityMaps.Draw(nav, visible, mapTown, catalog.Sites, mapHidden, mapSiege, tileAngle, Time.unscaledTime);
                ProfileTownPhase("focus");
                // with the camera on a town, a button under its name opens the real-scale view
                bool enter = overTown && host.StreetViewEnabled && activeBattle == null && detailed == null;
                var focusPpm=enter && focus.Scale>0 ? CityMapLayer.PixelsPerMetre(nav,focus,tileAngle) : 0;
                if (focusPpm >= LivingCitySurface.ApproachPpm)
                    streetView ??= new LivingCitySurface(cameraView,paths,host.TerrainTrees) { Roads=roads, Gathering=gathering, Sounds=host.Sounds };
                roads.StreetView=streetView;
                if(streetView!=null)streetView.FreightDelta=advancing ? Mathf.Clamp(dt*rate,0,.25f) : 0;
                if (!ReadingRegister && InStreets && (!enter || streetView.Site.Key != focus.Key)) ClosePerson();
                if (focusPpm >= LivingCitySurface.StartPpm && streetView != null)
                {
                    var district=states[focus.Key];
                    // Other sites advance in bounded batches. Publish the
                    // observed hands at this frame's exact calendar instant.
                    // AdvanceTo is idempotent if a background turn just ran.
                    if(district.Cropland!=null && host.CalendarDay>district.DevelopmentDay)
                        district.AdvanceTo(host.CalendarDay,paused?0:rate);
                    district.SampleNightWatch(host.CalendarDay,sun);
                }
                ProfileTownPhase("street");
                streetView?.Tick(nav, cityMaps, enter ? focus : null, tileAngle, Time.unscaledDeltaTime,
                    enter ? states[focus.Key] : null, advancing ? dt * Mathf.Min(3,host.TownClockRate * rate) : 0);
                ProfileTownPhase("present");
                cityMaps.FinishDraw(nav, tileAngle);
                ProfileTownPhase("labels");
                FinishSiegeVisit();
                FinishFarmVisit();
                FinishPersonVisit();
                if (InStreets && names) hud.PinStreetPerson(streetView,inspected);
                else if (detailed == null && inspected.IsValid && !ReadingRegister) ClosePerson();
                panoramaSite = names && !InStreets && focus != null && overTown && detailed == null && activeBattle == null ? focus : null;
                Vector2 panoramaPoint = default;
                bool pinned = panoramaSite != null && nav.TryProjectLocationToScreen(panoramaSite.Offset(new Vector2(0, 7)), out panoramaPoint);
                bool besieged = pinned && cityMaps.SiegeOf(panoramaSite.Key) is CitySiegeMarks under && under.UnderAttack;
                float labelOffset = pinned ? hud.RegionalCityLabelOffset(panoramaPoint, states[panoramaSite.Key], nav, cityMaps) : 0;
                hud.PinPanorama(panoramaPoint, pinned, labelOffset + (besieged ? TownDemoHud.CityPinRowSpacing : 0f));
            }
            FinishRepairVisit();
            TownWatchLighting.Bind(detailed, cameraView);
            roads.StreetMaps = FlatCityMaps ? cityMaps : null;
            ProfileTownPhase("joins");
            if (activeBattle!=null) roads.Hide();
            else roads.DrawDistrictJoins(nav,visible);
            ProfileTownPhase("roads");
            if (activeBattle==null) roads.Draw(nav, center, ViewRadius(), elapsed, cameraView, hud, showParties, names && detailed == null && activeBattle == null,
                empire, dt * rate, advancing);
            if (activeBattle==null) roads.StreetMaps?.UpdateOutlets(roads);
            ProfileTownPhase("parties");
            if (showParties)
                roads.DrawPioneers(empire, byKey, nav, cameraView, center, ViewRadius(), host.CalendarDay, advancing,
                    names && detailed == null ? hud : null);
            else roads.HidePioneers();
            if(showParties && detailed==null)roads.PresentHouseholds(empire,nav,names?hud:null);
            float outdoorRadius = tileAngle * (.24f + inputMargin);
            // A provincial work site can be kilometres beyond the last published
            // street. Use the same physical metre without opening a distant city.
            bool nearCrew = showParties && (Time.unscaledTime < crewZoomUntil ||
                gathering.HasWorkNear(center, outdoorRadius));
            bool nearParty = showParties && (nav.TrackingParty || Time.unscaledTime < outdoorZoomUntil ||
                nearCrew || roads.HasPioneerNear(center, outdoorRadius));
            nav.SetTownZoomAvailable(overTown || overFieldBattle || nearParty);
            bool enterStreets = FlatCityMaps && overTown && host.StreetViewEnabled && detailed == null &&
                activeBattle == null && states.TryGetValue(focus.Key, out var streetTown) && !streetTown.UsesPioneerCamp;
            bool inspectCrew = nearCrew && !overTown && !overFieldBattle && FlatCityMaps &&
                host.StreetViewEnabled && detailed == null;
            nav.SetStreetScale(activeBattle!=null ? activeBattle.RadiansPerMetre/tileAngle :
                enterStreets ? focus.Scale * CityViewTerrain.TownMetresPerCityMetre / tileAngle :
                inspectCrew ? nav.GroundMetre : 0,activeBattle!=null);
            bool overTerrain = host.TryGetGatheringPointer(out Vector2 workPointer);
            gathering.EndFrame(streetView);
            UpdateGatheringHover(workPointer, overTerrain && showHud && !IsCityWindowOpen);
            sunlight.enabled = (views.Count > 0 || gathering.VisibleCount > 0 || roads.VisiblePioneerCount > 0 || roads.VisibleHouseholds>0 ||
                activeBattle != null || (armies != null && armies.VisibleArmyCount > 0)) && shadowDirection.sqrMagnitude > 1e-8f;
            if (sunlight.enabled) sunlight.transform.rotation = Quaternion.LookRotation(-shadowDirection);
            if (activeBattle==null) roads.DrawScholars(empire, states, nav, center, ViewRadius(), host.CalendarDay, cameraView, hud, showHud);

            ProfileTownPhase("armies");
            // CK3 World/Region Map Army Tokens & 3D Representative Soldiers + Directional March Arrows
            armies?.Draw(empire, nav, cameraView, hud, buildingShadows, center, ViewRadius(),
                roads.CurrentMapMonth(empire, host.CalendarDay), advancing ? dt : 0f,
                suppressForCloseView: detailed != null || InStreets || activeBattle != null,
                showLabels: showHud && detailed == null && activeBattle == null && nav.IsFlat,
                onOpenFieldBattle: OpenFieldBattle,
                onOpenSiegeBattle: OpenSiegeBattle,
                onSelectCorps: (r, c) =>
                {
                    if (armies != null) armies.InspectedFieldBattleKey = -1;
                    host?.SetTownStatus($"选中军团：{r.Name} 第{Math.Max(1, c.serial)}军（{Mathf.RoundToInt(c.strength):N0}人 · 士气 {c.org:0}）");
                });
            // Non-observed battles advance strictly via numerical phase math (paused whenever ObservedInRts == true!)


            ProfileTownPhase("hud");
            // Live Total War 3D Field Battlefield, Siege RTS Console, CK3 Map Numerical Battle Panel, OR Selected Map Army Console!
            if (activeBattle != null)
            {
                // Drills use the battle controls even on a paused campaign.
                activeBattle.TickAndDraw(dt, advancing || InExercise,
                    nav, cameraView, buildingShadows, hud, overTerrain);
                hud.UpdateFieldBattleHud(activeBattle, dt, exitFieldBattle ??= () => CloseFieldBattle(returnToMap: true));
            }
            else if (detailed != null && detailed.SiegeSim != null)
            {
                detailed.PinSiegeRtsBars(cameraView, hud);
                hud.UpdateSiegeBattleHud(detailed, dt, () => nav.Focus(detailed.Site.Location, host.CalendarDay));
            }
            else if (armies != null && detailed == null && armies.TryGetInspectedFieldBattle(out var inspectedBattle))
            {
                hud.UpdateCk3MapBattleHud(inspectedBattle, () => OpenFieldBattle(inspectedBattle), () => armies.InspectedFieldBattleKey = -1);
            }
            else if (armies != null && detailed == null)
            {
                hud.UpdateMapArmyHud(armies, dt);
            }
            else
            {
                hud.HideBattleHud();
            }

            ProfileTownPhase("end-pins");
            hud.EndPins();
            hud.EndBattlePins();
            ProfileTownPhase("controls");
            hud.ShowStreetControls(showHud && InStreets && !IsCityWindowOpen &&
                detailed==null && activeBattle==null ? streetView : null);
            ProfileTownPhase("info");
            RefreshCityInfo(dt,showHud,names);
            ProfileTownPhase("done");
        }

        int? hudWindowKey;
        int hudWindowTab=-1;
        bool hudRegional;

        // A selected town stays open at every scale. A change of city,
        // tab, visibility or projection refreshes immediately. Otherwise
        // sample expensive household and warehouse totals at street cadence.
        void RefreshCityInfo(float dt,bool showHud,bool names)
        {
            var site=showHud ? CityWindowSite : null;
            int tab=site!=null ? hud.ActiveCityWindowTab : -1;
            if((hudIn-=dt)>1e-5f && (names || site!=null) && site?.Key==hudWindowKey &&
                tab==hudWindowTab && names==hudRegional)return;
            hudIn=.1f;
            hudWindowKey=site?.Key;
            hudWindowTab=tab;
            hudRegional=names;
            var town=site!=null && states.TryGetValue(site.Key,out var state) ? state : null;
            var view=site!=null && views.TryGetValue(site.Key,out var shown) ? shown : null;
            var stock=DisplayStock(site);
            hud.Detail(names ? detailed : null,site,town,view,names ? person : -1,paused,rate,cameraView,stock,showStore);
        }

        internal bool Pick(Vector2 screen)
        {
            if (activeBattle != null)
            {
                return activeBattle.HitRegiment(cameraView, screen);
            }
            if (InStreets)
            {
                int guide=roads.HitHousehold(cameraView,screen);
                if(guide>=0) { hud.SelectScholar(null); CloseCityWindow(); InspectRecord(guide); return true; }
                if (streetView.SoldierAt(screen,out var dutyInfo))
                {
                    ClosePerson();
                    host?.SetTownStatus(dutyInfo);
                    return true;
                }
                if (streetView.PersonAt(screen,out var pedestrian))
                {
                    hud.SelectScholar(null);
                    OpenPerson(pedestrian.Person);
                    return true;
                }
                if (streetView.ShipmentAt(screen,out var duty,out var helper))
                {
                    InspectShipment(duty,helper);
                    return true;
                }
                ClosePerson();
                if (streetView.RecoveryAt(screen,out var repair))
                {
                    host?.SetTownStatus(repair);
                    return true;
                }
                if (streetView.GateAt(screen,out var gate))
                {
                    if (!streetView.ToggleGate(gate)) host?.SetTownStatus("城门正在戒严或通道尚未清空。");
                    else host?.SetTownStatus(streetView.GateTip(gate));
                    return true;
                }
                if(streetView.WallAt(screen,out var section))
                {
                    if (streetView.ToggleExercise(section))
                        host?.SetTownStatus(streetView.Exercising ? "城防演练 · 24 秒后复原，再次点击城墙可提前结束" : "城防演练结束");
                    else host?.SetTownStatus("此处不适合演练，请选临陆地的完好墙段。");
                    return true;
                }
                if (streetView.RoomAt(screen,out var building))
                {
                    streetView.ToggleRoom(building);
                    return true;
                }
                streetView.CloseRoom();
            }
            if (!InStreets && detailed == null && armies != null && armies.TryPickArmy(cameraView, screen, out var pickedRealm, out var pickedCorps))
            {
                armies.InspectedFieldBattleKey = -1;
                host?.SetTownStatus($"选中军团：{pickedRealm.Name} 第{Math.Max(1, pickedCorps.serial)}军（{Mathf.RoundToInt(pickedCorps.strength):N0}人）");
                return true;
            }
            OverlandDispatch shipment=null;
            if (detailed == null && roads != null && (roads.TryInspectPioneer(cameraView, screen, out var roadSummary) ||
                roads.TryInspectRoadEntity(cameraView, screen, out roadSummary, out shipment)))
            {
                if(shipment!=null) InspectShipment(shipment);
                else host?.SetTownStatus(roadSummary);
                return true;
            }
            if (detailed == null && armies != null) armies.SelectedCorpsId = -1;
            var traveller = roads.HitHousehold(cameraView,screen);
            if (traveller>=0) { hud.SelectScholar(null); CloseCityWindow(); InspectRecord(traveller); return true; }
            var journey = roads.HitScholar(cameraView, screen);
            if (journey != null) { ClosePerson(); showStore = false; hud.SelectScholar(journey); return true; }
            hud.SelectScholar(null);
            if (detailed == null)
            {
                if (RegionVisible && nav.PixelsPerTile >= 96f)
                    foreach (var view in views.Values)
                        if (view.HitAcademyDebate(cameraView,screen) is AW3SchoolDebateRecord session)
                        { host.OpenAcademyInterior(session); return true; }
                return false;
            }
            if (detailed.SiegeSim != null && detailed.TryHitSiegeUnit(cameraView, screen))
            {
                ClosePerson();
                return true;
            }
            if (detailed.SiegeSim != null) detailed.SelectedSiegeUnitId = -1;
            if (detailed.HitMonarch(cameraView, screen))
            {
                OpenPerson(TownPersonRef.Recorded(detailed.PalaceRuler.Id), true);
                return true;
            }
            if (detailed.TryPickStreetPerson(cameraView, screen, out var streetPerson))
            {
                OpenPerson(streetPerson);
                return true;
            }
            if (detailed.TryHitNotableFamilyMember(cameraView, screen, out var vipRef, out _))
            {
                OpenPerson(vipRef, false);
                return true;
            }
            if ((uint)person < detailed.Town.People.Length &&
                detailed.Town.People[person].GuardRole == TownGuardRole.Infantry &&
                detailed.TryHitWall(cameraView, screen, out int wall))
            {
                detailed.Town.OrderWallPost(person, wall);
                hudIn = 0;
                return true;
            }
            if (detailed.HitPalace(cameraView, screen))
            {
                ClosePerson();
                host?.OpenRoyalCourt(detailed.Site.City?.Realm, detailed.Site.ArchitectureFamily, detailed.Site.Family);
                return true;
            }
            ClosePerson();
            if (person < 0 && detailed.HitAcademyDebate(cameraView,screen) is AW3SchoolDebateRecord debate)
            {
                host.OpenAcademyInterior(debate);
                return true;
            }
            if (person < 0 && detailed.TryHitBuildingLot(cameraView, screen, out int clickedLot))
            {
                if (clickedLot == 0 && detailed.IsCapitalSeat && detailed.Site.City?.Realm != null)
                {
                    host?.OpenRoyalCourt(detailed.Site.City.Realm, detailed.Site.ArchitectureFamily, detailed.Site.Family);
                    return true;
                }
                var snap = detailed.BuildBuildingInteriorSnapshot(clickedLot);
                if (snap != null && host != null)
                {
                    host.OpenBuildingInterior(snap);
                    return true;
                }
            }
            if (person < 0 && detailed.HitWarehouse(cameraView, screen))
            {
                OpenCityWindow(detailed.Site, initialTab: 2);
                return true;
            }
            hudIn = 0;
            return person >= 0;
        }

        internal void OpenRoyalCourtForDetailed()
        {
            if (detailed == null || host == null) return;
            var realm = detailed.Site.City?.Realm;
            if (realm == null || !realm.Alive) return;
            ClosePerson();
            host.OpenRoyalCourt(realm, detailed.Site.ArchitectureFamily, detailed.Site.Family);
        }

        internal void ClearSelection() { ClosePerson(); hud.SelectScholar(null); showStore = false; }
        internal void AssignGuard(TownGuardRole arm)
        {
            if (detailed != null && detailed.Town.AssignGuard(person, arm)) hudIn = 0;
        }
        internal void AssignFieldTroop(TownGuardRole arm)
        {
            if (detailed != null && detailed.Town.AssignFieldTroop(person,arm)) hudIn=0;
        }
        internal void Recruit(TownGuardRole arm)
        {
            var t = ActiveUiTown;
            if (t != null && t.Recruit(arm)) hudIn = 0;
        }
        internal void ChangeShift()
        {
            if (detailed != null && detailed.Town.ChangeWatchShift(person)) hudIn = 0;
        }
        internal void AutoWallPost() { if (detailed != null && detailed.Town.OrderWallPost(person, -1)) hudIn = 0; }
        void SyncSuburbanEvolution(float dt)
        {
            if (empire == null || catalog == null || !ReferenceEquals(EmpireWorld.Current, empire)) return;
            // Natural districts are administered in the world month. Visiting
            // a capital must not pay for a second party or grant free villages.
            if (empire.Map.NaturalProvinces!=null)
            {
                if(detailed!=null && !detailed.Town.Village)
                    ProvinceSettlementSystem.ReadIncorporatedNames(detailed.Site.City,detailed.Town.AnnexedVillageNames);
                return;
            }
            suburbanSyncCooldown -= dt;
            int sum = 0;
            for (int i = 0; i < visible.Count; i++)
            {
                var site = visible[i];
                if (site == null || site.Village || !states.TryGetValue(site.Key, out var st)) continue;
                sum += st.UrbanExpansionTier + (int)st.ModernStage * 10;
            }
            if (detailed != null && !detailed.Town.Village)
                sum += (detailed.Town.UrbanExpansionTier + (int)detailed.Town.ModernStage * 10) * 100;
            if (sum == lastSuburbanSyncSum && suburbanSyncCooldown > 0f) return;
            lastSuburbanSyncSum = sum;
            suburbanSyncCooldown = 4.0f;

            int changes = 0;
            var checkedKeys = new HashSet<int>();
            void TryCity(TownSite site)
            {
                if (site == null || site.Village || site.City == null || !checkedKeys.Add(site.Key)) return;
                if (!states.TryGetValue(site.Key, out var st)) return;
                if (st.UrbanExpansionTier <= 0 && !st.IsModernMetropolis) return;
                changes += SettlementGround.SyncSuburbanEvolution(
                    empire, site.City, st.UrbanExpansionTier, st.IsModernMetropolis, st.AnnexedVillageNames, maxFoundPerCall: 4);
            }
            if (detailed != null) TryCity(detailed.Site);
            for (int i = 0; i < visible.Count; i++) TryCity(visible[i]);

            if (changes > 0 && catalog.Refresh())
            {
                PublishCatalog();
                FindVisible(lastVisibleCenter);
            }
        }

        static int FootprintStage(TownSettlement town) => town.UrbanExpansionTier +
            (town.ActiveFarmsteadCount > 0 ? 100 : 0) + (int)town.ModernStage * 1000 +
            (town.PioneerFounded ? town.HasCompletedTownHall ? 9 : town.MaterializedLotCount : 0);

        static void AddTreeFootprints(List<FlatTreeFootprint> footprints, TownSite site, TownSettlement town, float radius)
        {
            if (!town.PioneerFounded || town.HasCompletedTownHall)
            {
                footprints.Add(new FlatTreeFootprint(site.Location.Longitude, site.Location.Latitude, site.Scale * radius,site.Scale));
                return;
            }
            // Keep the forest around a new camp harvestable. Clear the unloading yard
            // and individual building sites as the settlers actually occupy them.
            var yard = site.Offset(town.Depot(0));
            footprints.Add(new FlatTreeFootprint(yard.Longitude, yard.Latitude, site.Scale * 2,site.Scale));
            for (int i = 0; i < town.MaterializedLotCount; i++)
            {
                var bounds = TownAstarNavigation.Footprint(town.Lots[i]);
                var center = site.Offset(bounds.center);
                footprints.Add(new FlatTreeFootprint(center.Longitude, center.Latitude, site.Scale * (.5f * bounds.size.magnitude + .6f),site.Scale));
            }
        }

        void RefreshExpandedTreeFootprints()
        {
            if (catalog == null || empire == null) return;
            int sum = 0;
            for (int i = 0; i < catalog.Sites.Count; i++)
            {
                if (states.TryGetValue(catalog.Sites[i].Key, out var st))
                    sum += FootprintStage(st);
            }
            if (sum == lastTreeFootprintSum) return;
            lastTreeFootprintSum = sum;
            var footprints = new List<FlatTreeFootprint>(catalog.Sites.Count);
            foreach (var site in catalog.Sites)
            {
                var town = states[site.Key];
                float clearRadius = site.Village ? 12f : Mathf.Max(16f, town.UrbanOuterRadiusMetres - 1f);
                AddTreeFootprints(footprints, site, town, clearRadius);
            }
            FlatPhysicalTrees.SetTownFootprints(empire.Map, footprints.ToArray());
        }

        internal void ExpandCity()
        {
            var t = ActiveUiTown;
            if (t != null && t.TriggerNextUrbanExpansion()) hudIn = 0;
        }

        // 城郭全景: the same town laid out at real scale (FlatWorld/CityView)
        internal void OpenCityPanorama()
        {
            var site = CityWindowSite ?? detailed?.Site ?? panoramaSite;
            if (site == null || host == null || !states.TryGetValue(site.Key, out var town)) return;
            CloseCityWindow();
            host.OpenCityPanorama(site, town, catalog.Sites);
        }

        // Regional settlements use street maps. Zooming in on a pioneer town hands
        // its construction sites to the resident and building renderers.
        internal static bool FlatCityMaps = true;
        CityMapLayer cityMaps;
        LivingCitySurface streetView;
        internal LivingCitySurface Streets => streetView;
        internal TownGatheringMapLayer FieldCrews => gathering;
        internal bool InStreets => streetView?.Visible == true;
        TownSite panoramaSite;
        internal CityMapLayer CityMaps => cityMaps;
        // What the campaign's siege has done to a town: null when it is at peace with whole walls.
        internal CitySiegeMarks SiegeMarks(TownSite site)
        {
            if (site?.City == null || !states.TryGetValue(site.Key, out var town)) return null;
            ulong damage = TownWallDefense.DamageStages(site.City, site.Key, site.Tile);
            int captured = TownWallDefense.CapturedRingsMask(site.City, site.Key, site.Tile);
            int fallen = (captured & 1) + ((captured >> 1) & 1) + ((captured >> 2) & 1);
            var operation=TownWallDefense.Investment(site.City,site.Key,site.Tile);
            bool attacked = town.UnderSiegeBlockade || operation!=null;
            var ledger=town.Recovery;
            CityDamageSurvey repair=null;
            if (ledger?.HasLoss==true)
            {
                var order=ledger.Order;
                repair=new CityDamageSurvey(TownWallDefense.StandingRingsMask(site.City,site.Key,site.Tile),
                    ledger.Wall(1),ledger.Wall(2),ledger.Wall(3),ledger.District(1),ledger.District(2),ledger.District(3),
                    order.Ring,order.Section,order.District,ledger.Funded,
                    order.Seconds>0?(float)(ledger.Work/order.Seconds):0);
            }
            if (damage == 0 && fallen == 0 && !attacked && repair==null) return null;
            return new CitySiegeMarks { Damage = damage, FallenWalls = fallen, UnderAttack = attacked, Reconstruction = repair,
                Remaining = TownWallDefense.RemainingRingCount(site.City, site.Key, site.Tile) };
        }

        static readonly string[] WallFaces = { "南", "东", "北", "西" };
        // The line under a besieged town's name: how many walls still hold and where the wall is breached.
        static string SiegeLine(TownSite site,CitySiegeMarks marks)
        {
            string faces = ""; int breached = 0;
            for (int face = 0; face < 4; face++) if (marks.Worst(face) == 3) { faces += WallFaces[face]; breached++; }
            string walls = marks.Remaining > 0 ? $"·余{marks.Remaining}重" : marks.FallenWalls > 0 ? "·城垣尽失" : "";
            var siege=TownWallDefense.Investment(site.City,site.Key,site.Tile);
            if(siege!=null && (uint)siege.side<4)
            {
                string progress=siege.action==SiegeOperation.Ladders?$" {siege.pressure}%":"";
                return $"{WallFaces[siege.side]}面{siege.Label}{progress}{walls}"+(breached>0?"·有缺口":"");
            }
            return breached == 0 ? "围城" + walls : breached > 2 ? $"围城{walls}·多面破口" : $"围城{walls}·{faces}面破口";
        }

        internal void DemolishOldWall()
        {
            var t = ActiveUiTown;
            if (t == null) return;
            int era = t.NextDemolishableWallEra;
            if (era > 0 && t.TryDemolishInnerWall(era)) hudIn = 0;
        }

        internal void ToggleWallDrill() { var t = ActiveUiTown; if (t != null && t.ToggleWallDrill()) hudIn = 0; }
        internal void ToggleWarehouse()
        {
            ClosePerson();
            if (!IsCityWindowOpen && detailed != null) { OpenCityWindow(detailed.Site, initialTab: 2); return; }
            showStore = !showStore;
            hud?.SelectCityWindowTab(hud.ActiveCityWindowTab == 2 ? 0 : 2);
            hudIn = 0;
        }
        internal void CycleRate() { FlushDevelopment(); rate = rate == 1 ? 3 : 1; hudIn = 0; }
        internal void TogglePause() { FlushDevelopment(); paused = !paused; hudIn = 0; }
        internal void Restart()
        {
            var t = ActiveUiTown;
            if (t == null) return;
            FlushDevelopment();
            t.RestartFromHall(); ClearSelection(); remainder = 0; rate = 1; paused = false;
        }

        internal void Release()
        {
            if (released) return;
            released = true;
            TownWatchLighting.Clear();
            CaptureWork();
            foreach(var town in states.Values)town.RegisterFarm(null,false);
            CloseFieldBattle(returnToMap: false);
            CloseCityWindow();
            SetDetail(null); StopWork(); paths?.Dispose(); gathering?.Dispose(); roads?.Dispose(); armies?.Dispose(); buildingShadows?.Dispose(); streetView?.Dispose(); cityMaps?.Dispose();
            foreach (var view in views.Values) view.Dispose();
            residentPreparation=null;
            if (residentCacheHeld) { HanTownVillager.ReleaseCache(); residentCacheHeld = false; }
            hud?.DisposeBattleHud();
            views.Clear(); hud?.Root.RemoveFromHierarchy();
            if (map && map.TownLights != null) map.TownLights.Clear();
            if (nav) { nav.SetTownZoomAvailable(false); nav.SetTownFootprint(default, 0); }
            paving.Dispose();
        }

        void OnDestroy() => Release();
    }
}
