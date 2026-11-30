using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // Presentation on the regular camera and terrain. The empire owns the seat,
    // village, territory and country; local construction belongs to this play session.
    public sealed class TownCivilizationDemo : MonoBehaviour
    {
        const float Step = .05f;
        const int ObjectLayer = 30;
        readonly Dictionary<int, TownSettlement> states = new Dictionary<int, TownSettlement>();
        readonly Dictionary<int, TownDemoView> views = new Dictionary<int, TownDemoView>();
        readonly List<TownSite> visible = new List<TownSite>();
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
        TownDemoHud hud;
        Light sunlight;
        TownSite near, showcase;
        TownDemoView detailed;
        TownSettlement working;
        TownSite workSite;
        int workCity = -1, lastHabitatDay = -1;
        bool showStore, sampleWorkClock;
        int workTerrain;
        FlatTerrainFacts workFacts;
        float tileAngle, elapsed, remainder, refreshIn, hudIn;
        int? wheelSite;
        int person = -1, rate = 1;
        bool geometryLast, paused, released, suspended;
        internal EmpireWorld Empire => empire;
        internal bool RegionVisible => nav && nav.IsFlat && !nav.IsAtlas && nav.PixelsPerTile >= Mathf.Clamp(nav.ReturnPixelsPerTile, 18, 40);
        internal bool ModelsVisible => nav && nav.PixelsPerTile >= Mathf.Clamp(nav.ReturnPixelsPerTile * .18f, 7f, 16f);
        internal bool HasSelection => person >= 0 || showStore;
        internal bool WorksFor(int cityId) => working != null && workCity == cityId;
        internal void CaptureWork()
        {
            if (working != null && workSite != null) empire.Map.TownWork[workSite.Key] = working.CaptureWork();
        }
        internal TownSite DemonstrationSite => showcase;
        internal TownDemoView DetailView => detailed;

        internal void Initialize(FlatWorldApp app, EmpireWorld core, FlatMapRenderer renderer, Camera camera, VisualElement viewport)
        {
            host = app; empire = core; map = renderer; nav = app.Navigation; cameraView = camera;
            gameObject.layer = ObjectLayer;
            tileAngle = Mathf.PI * 2 / core.Width;
            paths = new TownAstarNavigation(transform);
            roads = new TownRoadNetwork(transform, core.Map, paths);
            buildingShadows = new TownBuildingShadows(camera);
            catalog = new TownSiteCatalog(core);
            hud = new TownDemoHud(viewport, this);
            sunlight = TownDemoView.Child(transform, "聚落日照").gameObject.AddComponent<Light>();
            sunlight.type = LightType.Directional; sunlight.shadows = LightShadows.Soft;
            sunlight.shadowBias = .012f; sunlight.shadowNormalBias = .02f;
            sunlight.cullingMask = 1 << ObjectLayer; sunlight.renderMode = LightRenderMode.ForcePixel;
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
            roads.Reconcile(byKey);
            var locations = new PlanetLocation[catalog.Sites.Count];
            var strengths = new float[locations.Length];
            var footprints = new FlatTreeFootprint[locations.Length];
            visibleKeys.Clear();
            for (int i = 0; i < locations.Length; i++)
            {
                var site = catalog.Sites[i];
                footprints[i] = new FlatTreeFootprint(site.Location.Longitude, site.Location.Latitude, site.Scale * (site.Village ? 12 : 16));
                locations[i] = site.Location; strengths[i] = site.Strength; visibleKeys.Add(site.Key);
            }
            evict.Clear();
            foreach (var pair in states) if (!visibleKeys.Contains(pair.Key)) evict.Add(pair.Key);
            foreach (int key in evict)
            {
                if (workSite?.Key == key) StopWork();
                states.Remove(key);
                empire.Map.TownWork.Remove(key);
            }
            if (workSite != null && byKey.TryGetValue(workSite.Key, out var replacement))
                BindWork(replacement, working);
            FlatPhysicalTrees.SetTownFootprints(empire.Map, footprints);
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

        internal void BeforeWheel(Vector2 screen, float delta)
        {
            if (delta >= 0 || !RegionVisible || !nav.TryGetPlanetLocation(screen, out var loc)) return;
            wheelSite = null;
            foreach (var site in visible)
            {
                if (TownRoadNetwork.Separation(loc, site.Location) >= site.Scale * (site.Village ? 13 : 18) + tileAngle * .14f) continue;
                wheelSite = site.Key;
                nav.SetTownZoomAvailable(true);
                break;
            }
        }

        void FindVisible(PlanetLocation center)
        {
            visible.Clear();
            float reach = ViewRadius();
            var rect = cameraView.pixelRect;
            float margin = nav.PixelsPerTile * .64f;
            rect = Rect.MinMaxRect(rect.xMin - margin, rect.yMin - margin, rect.xMax + margin, rect.yMax + margin);
            foreach (var site in catalog.Sites)
            {
                if (TownRoadNetwork.Separation(site.Location, center) > reach) continue;
                if (nav.TryProjectLocationToScreen(site.Location, out var point) && rect.Contains(point)) visible.Add(site);
            }
            visible.Sort((a, b) => TownRoadNetwork.Separation(a.Location, center).CompareTo(TownRoadNetwork.Separation(b.Location, center)));
            if (visible.Count > 24) visible.RemoveRange(24, visible.Count - 24);
            visibleKeys.Clear();
            foreach (var site in visible) visibleKeys.Add(site.Key);
            evict.Clear();
            foreach (var pair in views) if (!visibleKeys.Contains(pair.Key)) evict.Add(pair.Key);
            foreach (int key in evict)
            {
                if (views[key] == detailed) SetDetail(null);
                views[key].Dispose(); views.Remove(key);
            }
            foreach (var site in visible)
            {
                if (views.ContainsKey(site.Key)) continue;
                if (!states.TryGetValue(site.Key, out var state))
                {
                    state = new TownSettlement(site.Name, Vector2.zero, Established(site), site.Village);
                    states.Add(site.Key, state);
                    BindState(site, state, out _);
                    if (empire.Map.TownWork.TryGetValue(site.Key, out var work)) state.RestoreWork(work);
                }
                views.Add(site.Key, new TownDemoView(transform, site, state, map.World));
            }
            near = visible.Count > 0 ? visible[0] : null;
            roads.CheckTerrain();
            foreach (var site in visible)
            {
                if (!roads.NeedsDiscovery(site)) continue;
                roads.Discover(site, catalog.Sites);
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

        internal HarvestStockpile Warehouse => workCity >= 0 ? FlatHarvestResources.Of(empire.Map).CityStock(workCity) : null;

        void StopWork()
        {
            if (working == null) return;
            CaptureWork();
            paths.UnbindTown(working);
            working = null; workSite = null; workCity = -1; remainder = 0;
        }

        void RunWork(float dt, bool advance, Vector3 sun)
        {
            if (working == null || (!advance && !sampleWorkClock)) return;
            var up = PlanetCoordinateSystem.SurfaceNormal(workSite.Location);
            float altitude = (float)(up.X * sun.x + up.Y * sun.y + up.Z * sun.z);
            double now = host.CalendarDay;
            if (sampleWorkClock) { working.Tick(0, now, altitude); sampleWorkClock = false; }
            if (!advance) return;
            remainder += Mathf.Min(.25f, dt) * host.TownClockRate * rate;
            while (remainder >= Step)
            {
                working.Tick(Step, now, altitude);
                remainder -= Step;
            }
        }

        void SetDetail(TownDemoView next)
        {
            if (next == detailed) return;
            detailed = next;
            person = -1; showStore = false; hudIn = 0;
            if (next != null && working != next.Town)
            {
                StopWork();
                BindWork(next.Site, next.Town);
                paths.BindTown(working);
            }
        }

        internal void Suspend()
        {
            if (suspended || released) return;
            suspended = true;
            hud.Root.style.display = DisplayStyle.None;
            foreach (var view in views.Values) view.Root.gameObject.SetActive(false);
            roads.Hide(); sunlight.enabled = false;
            nav.SetTownZoomAvailable(false);
            nav.SetTownFootprint(default, 0);
        }

        internal void Tick(float dt, bool animate, bool natural, bool showHud, Vector3 sun)
        {
            if (released) return;
            if (suspended)
            {
                suspended = false;
                hud.Root.style.display = DisplayStyle.Flex;
                foreach (var view in views.Values) view.Root.gameObject.SetActive(true);
                refreshIn = 0;
            }
            if (catalog.Refresh()) PublishCatalog();
            int day = (int)Math.Floor(host.CalendarDay);
            if (day != lastHabitatDay)
            {
                lastHabitatDay = day;
                foreach (var site in catalog.Sites) TownHabitat.Survey(empire.Map, site, day);
            }
            bool advancing = animate && !paused;
            RunWork(dt, advancing, sun);
            bool local = natural && ModelsVisible;
            bool names = showHud && RegionVisible;
            hud.BeginPins();
            if (!local)
            {
                if (geometryLast)
                {
                    SetDetail(null);
                    foreach (var view in views.Values) view.Dispose();
                    views.Clear(); visible.Clear(); near = null;
                    roads.Hide();
                    nav.SetTownFootprint(default, 0);
                }
                nav.SetTownZoomAvailable(false);
                sunlight.enabled = false;
                hud.EndPins(); hud.Detail(null, -1, false, 1, cameraView, null, false);
                geometryLast = false; wheelSite = null; refreshIn = 0;
                return;
            }
            geometryLast = true;
            var xy = nav.CenterTile;
            var center = PlanetCoordinateSystem.FromMapUV(xy.x / empire.Width, xy.y / empire.Height);
            if (nav.IsGlobe && nav.TryGetPlanetLocation(cameraView.pixelRect.center, out var front)) center = front;
            refreshIn -= dt;
            if (refreshIn <= 0) { FindVisible(center); refreshIn = .18f; }
            TownSite focus = near;
            bool aimed = RegionVisible && wheelSite.HasValue && views.TryGetValue(wheelSite.Value, out var pointed)
                && nav.TryProjectLocationToScreen(pointed.Site.Location, out var screen) && cameraView.pixelRect.Contains(screen);
            if (aimed) focus = byKey[wheelSite.Value];
            else wheelSite = null;
            float distance = focus == null ? float.MaxValue : (float)TownRoadNetwork.Separation(focus.Location, center) / tileAngle;
            float radius = focus == null ? 0 : focus.Scale * (focus.Village ? 13 : 18) / tileAngle;
            float inputMargin = Mathf.Clamp(100f / nav.PixelsPerTile, .07f, .3f);
            bool overTown = RegionVisible && (aimed || distance < radius + inputMargin + (detailed == null ? 0 : .06f));
            nav.SetTownZoomAvailable(overTown);
            float detailLimit = Mathf.Max(280f, Mathf.Min(760, nav.NativeMaximumPixelsPerTile * 1.1f));
            SetDetail(overTown && nav.PixelsPerTile >= detailLimit * (detailed == null ? 1 : .91f) ? views[focus.Key] : null);
            if (RegionVisible && focus != null) nav.SetTownFootprint(focus.Location, focus.Scale, TownDemoView.GroundLayout(focus.Village));
            else nav.SetTownFootprint(default, 0);
            Vector3 shadowDirection = TownArchitecture.BindMapLighting(nav, center);
            buildingShadows.Bind(nav.SurfaceMaterial);
            sunlight.enabled = views.Count > 0 && shadowDirection.sqrMagnitude > 1e-8f;
            if (sunlight.enabled) sunlight.transform.rotation = Quaternion.LookRotation(-shadowDirection);
            if (advancing) elapsed += dt * rate;
            foreach (var site in visible)
            {
                var view = views[site.Key];
                view.Refresh(nav, view == detailed, advancing, buildingShadows);
                if (names && view != detailed && nav.TryProjectLocationToScreen(site.Offset(new Vector2(0, 7)), out var point))
                    hud.Pin(true, site.Name, point, -3);

                // Clickable Debate / Grand Exchange Bubble ONLY pops up directly above the 3D Academy roof
                // when observing the city up close (detailed 3D city view) — never at distant map/region zoom!
                if (names && view == detailed && !site.Village && view.TryGetAcademyRoofScreenPoint(cameraView, out var acadPt))
                {
                    var latestDebate = AW3SchoolAdapter.GetCityLatestDebate(empire, site.Key);
                    if (latestDebate != null)
                    {
                        var capturedDebate = latestDebate;
                        string bTitle = $"{latestDebate.TopicName} · {latestDebate.FirstSpeakerName}×{latestDebate.SecondSpeakerName}";
                        string bSub = $"{latestDebate.AcademyName} · 点击入殿观辩";
                        hud.PinDebateBubble(bTitle, bSub, latestDebate.IsGrandExchange, acadPt, () => host.OpenAcademyInterior(capturedDebate));
                    }
                }
            }
            roads.Draw(nav, center, ViewRadius(), elapsed, cameraView, hud, RegionVisible, names && detailed == null);
            hud.EndPins();
            if ((hudIn -= dt) <= 0 || !names) { hud.Detail(names ? detailed : null, person, paused, rate, cameraView, detailed == null ? null : Warehouse, showStore); hudIn = .1f; }
        }

        internal bool Pick(Vector2 screen)
        {
            if (detailed == null) return false;
            person = detailed.Hit(cameraView, screen);
            if (person < 0 && detailed.HitAcademy(cameraView, screen))
            {
                var latestDebate = AW3SchoolAdapter.GetCityLatestDebate(empire, detailed.Site.Key);
                if (latestDebate != null)
                {
                    host.OpenAcademyInterior(latestDebate);
                    return true;
                }
            }
            showStore = person < 0 && detailed.HitWarehouse(cameraView, screen);
            hudIn = 0;
            return person >= 0 || showStore;
        }

        internal void ClearSelection() { person = -1; showStore = false; hudIn = 0; }
        internal void ToggleWarehouse() { person = -1; showStore = !showStore; hudIn = 0; }
        internal void CycleRate() { rate = rate == 1 ? 3 : 1; hudIn = 0; }
        internal void TogglePause() { paused = !paused; hudIn = 0; }
        internal void Restart()
        {
            if (detailed == null) return;
            detailed.Town.RestartFromHall(); ClearSelection(); remainder = 0; rate = 1; paused = false;
        }

        internal void Release()
        {
            if (released) return;
            released = true;
            SetDetail(null); StopWork(); paths?.Dispose(); roads?.Dispose(); buildingShadows?.Dispose();
            foreach (var view in views.Values) view.Dispose();
            views.Clear(); hud?.Root.RemoveFromHierarchy();
            if (map && map.TownLights != null) map.TownLights.Clear();
            if (nav) { nav.SetTownZoomAvailable(false); nav.SetTownFootprint(default, 0); }
        }

        void OnDestroy() => Release();
    }
}
