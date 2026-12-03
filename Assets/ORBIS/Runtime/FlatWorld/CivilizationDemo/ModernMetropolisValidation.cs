#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// End-to-End Unity 6000 D3D11 Play-Mode Validation for the Modern Metropolis age:
    ///   1) Historic three-ring walled city (baseline).
    ///   2) Real tech unlock (industrialization → electricity → motorization → computing) converts every non-heritage parcel
    ///      into modern apartments / shops / malls / glass towers, repaves streets as asphalt boulevards, adds a ring expressway,
    ///      light-rail trams and car/bus traffic, and dresses residents & pedestrians in contemporary clothing.
    ///   3) The ancient walls become a ceremonial heritage monument: gates locked open day & night, no defence value.
    ///   4) Intercity double-track railway + expressway parallel the old post road, with an electric train set running.
    /// </summary>
    [InitializeOnLoad]
    public static class ModernMetropolisValidation
    {
        const string Flag = "ModernMetroVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly string[] ModernTechs = { "industrialization", "electricity", "motorization", "computing", "aviation", "internet", "telegraph", "radio" };

        static ModernMetropolisValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Path.GetFullPath("ValidationOutput/ModernMetropolis");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static int stage, waitFrames, lastFrame = -1, failures, unityErrors;
        static double playStartedAt = -1;
        static readonly List<string> lines = new List<string>();
        static RenderTexture uiTarget;
        static bool hookInstalled;
        static bool? previousFlatCityMaps;
        static TownSite targetSite, partnerSite;
        static City targetCity, satelliteCity;
        static TownRoadNetwork.Link railLink, villageLink;
        static TownRoadNetwork.TrainConsist photographedTrain;
        static float initialTrainProgress;
        static int earlyTargetBlocks, earlyBuiltBlocks, midTargetBlocks, midBuiltBlocks;

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                unityErrors++;
                lines.Add("UNITY_ERR: " + condition);
            }
        }

        static void Check(bool ok, string msg)
        {
            if (!ok) failures++;
            string line = (ok ? "PASS " : "FAIL ") + msg;
            lines.Add(line);
            Debug.Log("[ModernMetroVal] " + line);
        }

        static void SetLocalTime(FlatWorldApp app, PlanetLocation loc, double dayOffset, double fraction)
        {
            app.World.Day = Math.Ceiling(app.World.Day) + dayOffset + fraction - loc.Longitude / (2.0 * Math.PI);
        }

        static void UnlockCultureTech(City city, params string[] techIds)
        {
            if (city == null) return;
            TechnologySystem.EnsureLoaded();
            string cultureId = TechnologySystem.GetCultureOf(city);
            if (string.IsNullOrEmpty(cultureId)) return;
            foreach (var t in techIds) TechnologySystem.ForceResearch(cultureId, t);
        }

        static void ClearModernTechs(City city)
        {
            if (city == null) return;
            TechnologySystem.EnsureLoaded();
            string cultureId = TechnologySystem.GetCultureOf(city);
            if (string.IsNullOrEmpty(cultureId)) return;
            var state = TechnologySystem.GetState(cultureId);
            if (state?.researched_techs == null) return;
            foreach (var t in ModernTechs) state.researched_techs.Remove(t);
            state.last_era_tier = 1;
        }

        static bool TryPrepareCorridor(TownCivilizationDemo towns, EmpireWorld core)
        {
            if (satelliteCity == null)
            {
                if (!RoadNetwork.PlansComplete) return false;
                if (RoadEconomyAndLabelsValidation.SelectScenarioRoad(towns, 5, true, out targetSite, out partnerSite)) return true;

                // On the default Continents seed all naturally surveyed grade-five pairs are
                // under six tiles apart. The mature cities need room for the railway and suburbs.
                var map = core.Map;
                // An east-west survey fits in the landscape regional camera without
                // crossing its normal globe-to-region transition.
                const int east = 229, west = 211, y = 98;
                if (map.Width != 512 || map.Height != 256)
                    throw new InvalidOperationException("No eligible metropolitan corridor on this map.");
                int start = map.Index(east, y), end = map.Index(west, y);
                targetCity = core.CityAt(start);
                if (targetCity == null || targetCity.Tile != start || CityStyleSystem.RoadGradeCap(targetCity) < 5 ||
                    !core.Settleable(end) || core.TileCity[end] >= 0)
                    throw new InvalidOperationException("The surveyed metropolitan city seats are unavailable.");
                for (int x = east - 1; x >= west; x--)
                {
                    int tile = map.Index(x, y);
                    if (!core.Settleable(tile) || core.TileCity[tile] >= 0 && core.TileCity[tile] != targetCity.Id ||
                        !SettlementGround.RoadEdge(map, map.Index(x + 1, y), tile))
                        throw new InvalidOperationException($"The metropolitan survey is obstructed at ({x},{y}).");
                }
                satelliteCity = WorldOps.FoundCity(core, end, targetCity.Realm, "青冈", initialPopulation: 1000);
                for (int x = east - 1; x > west; x--)
                {
                    int tile = map.Index(x, y);
                    if (core.TileCity[tile] < 0) WorldOps.ClaimTile(core, targetCity, tile);
                }
                RoadNetwork.ReplanCity(targetCity);
                RoadNetwork.ReplanCity(satelliteCity);
                return false;
            }
            var plan = RoadNetwork.PlanOf((targetCity.Key, satelliteCity.Key));
            if (plan == null && !RoadNetwork.RoadPlansComplete) return false;
            if (plan == null || !plan.Buildable(5))
                throw new InvalidOperationException("The core planner could not survey a grade-five metropolitan road.");
            targetSite = towns.FindSiteForCity(targetCity.Id);
            partnerSite = towns.FindSiteForCity(satelliteCity.Id);
            return targetSite != null && partnerSite != null;
        }

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!hookInstalled) { Application.logMessageReceived += OnLog; hookInstalled = true; }
            if (!EditorApplication.isPlaying) return;
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (playStartedAt < 0) playStartedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - playStartedAt > 330) { Finish(outDir, 3); return; }

            var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
            var map = app ? Get<FlatMapRenderer>(app, "map") : null;
            var nav = app ? Get<FlatScrollNavigator>(app, "navigation") : null;
            var cam = app ? Get<Camera>(app, "viewCamera") : null;
            var townDemo = app ? Get<TownCivilizationDemo>(app, "townDemo") : null;
            var core = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;
            if (!app || app.World == null || app.Busy || !map || !nav || !cam || !townDemo || !map.InitialSurfaceReady) return;
            if (core == null || !ReferenceEquals(core.Map, app.World)) return;

            try
            {
                switch (stage)
                {
                    case 0:
                    {
                        core.Activate();
                        TechnologySystem.EnsureLoaded();
                        if (!TryPrepareCorridor(townDemo, core)) return;
                        targetCity = targetSite.City;
                        TechnologySystem.TryYearlyScan();
                        var key = (targetCity.Key, partnerSite.City.Key);
                        int segments = RoadBuildingSystem.ConnectByPower(targetCity, partnerSite.City, out _);
                        Check(segments > 0 && RoadBuildingSystem.Get(key)?.grade > 0,
                            $"Core connected {targetCity.Name} and {partnerSite.City.Name} on a real {RoadNetwork.PlanOf(key)?.tiles.Count}-tile road");
                        if (targetCity?.Realm != null)
                        {
                            if (targetCity.Realm.Culture != null) targetCity.Realm.Culture.Family = "Huaxia";
                            if (targetCity.Culture != null) targetCity.Culture.Family = "Huaxia";
                            targetCity.Realm.Name = "大唐";
                            targetCity.Name = "长安";
                        }
                        ClearModernTechs(targetCity);
                        // This suite measures the detailed 3D residents, transit and buildings.
                        // Established cities normally use the strategic street-map presentation.
                        previousFlatCityMaps = TownCivilizationDemo.FlatCityMaps;
                        TownCivilizationDemo.FlatCityMaps = false;
                        SetLocalTime(app, targetSite.Location, 2.0, .46);
                        nav.BeginTownView(targetSite.Location, 1100f, app.CalendarDay);

                        var panel = Get<PanelSettings>(app, "panel");
                        uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "ModernMetroVal UI" };
                        panel.targetTexture = uiTarget;
                        panel.clearColor = true;
                        panel.colorClearValue = new Color(0, 0, 0, 0);
                        stage = 1; waitFrames = 30;
                        break;
                    }

                    case 1:
                    {
                        var detail = townDemo.DetailView;
                        if (detail == null && --waitFrames > 0) return;
                        if (detail == null) { Check(false, "Failed to enter detailed city view"); Finish(outDir, 1); return; }
                        var town = detail.Town;
                        town.ModernStageOverride = -1;
                        town.RestoreLayout(true, town.LayoutPlan);
                        town.AdvanceDevelopment(3000f, 1);
                        town.RestoreFortifications(true, TownFortifications.TotalWork, 0);
                        town.RestoreFortificationTiers(2, TownFortifications.TierTwoWork);
                        // Grow the historic city through both expansion rings (walls are still real fortifications here).
                        for (int k = 0; k < 40; k++)
                        {
                            town.TriggerNextUrbanExpansion();
                            town.AdvanceUrbanGrowth(600f, 9000, liveForeground: true);
                            if (town.UrbanExpansionTier >= 2 && town.CountCompletedExpansionLots(2) >= Math.Max(1, town.CountDryExpansionLots(2) * 3 / 4)) break;
                        }
                        SetLocalTime(app, targetSite.Location, 3.0, .46);
                        town.Tick(0.1f, app.CalendarDay, 0.6f);
                        nav.BeginTownView(targetSite.Location, 760f, app.CalendarDay);
                        stage = 15; waitFrames = 24;
                        break;
                    }

                    case 15:
                    {
                        if (--waitFrames > 0) return;
                        var detail = townDemo.DetailView;
                        var town = detail.Town;
                        Check(!town.IsModernMetropolis && town.UrbanExpansionTier >= 1 && town.StandingWallRingsMask != 0,
                            $"Historic baseline: walled city with real defensive rings (tier={town.UrbanExpansionTier}, standingWalls={town.StandingWallRingsMask}, stage={town.ModernStage})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_historic_walled_city.png"));

                        UnlockCultureTech(targetCity, "writing", "masonry", "architecture", "postal_roads", "currency", "charter_towns", "printing",
                            "industrialization", "electricity", "motorization", "computing");
                        // Stage 1A: Start at modest population & treasury so workers visibly erect yellow tower cranes
                        // and build the first modern blocks step-by-step instead of popping the whole city in one frame!
                        town.ModernPopulationOverride = 1800;
                        town.ModernTreasuryOverride = 50L;
                        stage = 18; waitFrames = 14;
                        break;
                    }

                    case 18:
                    {
                        if (--waitFrames > 0) return;
                        var detail = townDemo.DetailView;
                        var town = detail.Town;
                        // Advance a brief worker shift so active Tower Crane sites visibly show rising floors (~45% progress)
                        town.SimulateModernWorkerShifts(1.2f);
                        if (town.ActiveModernSites.Count > 0)
                            nav.BeginTownView(targetSite.Offset(town.ActiveModernSites[0].LocalPos + new Vector2(0f, 3.5f)), 920f, app.CalendarDay);
                        stage = 19; waitFrames = 14;
                        break;
                    }

                    case 19:
                    {
                        if (--waitFrames > 0) return;
                        var detail = townDemo.DetailView;
                        var town = detail.Town;
                        earlyTargetBlocks = town.ModernTargetBlocks;
                        earlyBuiltBlocks = town.ModernCompletedBlocks;
                        Check(town.ActiveModernSites.Count >= 2 && town.ModernActiveWorkerCount >= 4
                            && earlyBuiltBlocks < town.ModernPlannedBlockCount,
                            $"Workers actively build modern districts step-by-step with tower cranes & scaffolding (activeSites={town.ActiveModernSites.Count}, hardHatWorkers={town.ModernActiveWorkerCount}, built={earlyBuiltBlocks}/{earlyTargetBlocks}/{town.ModernPlannedBlockCount})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "14_worker_construction_step_by_step.png"));

                        // Stage 1B: Population + Economy growth raises maturity (7->11 rings) & housing demand!
                        town.ModernPopulationOverride = 5500;
                        town.ModernTreasuryOverride = 4500L;
                        stage = 195; waitFrames = 6;
                        break;
                    }

                    case 195:
                    {
                        if (--waitFrames > 0) return;
                        var town = townDemo.DetailView.Town;
                        town.SimulateModernWorkerShifts(320f);
                        midTargetBlocks = town.ModernTargetBlocks;
                        midBuiltBlocks = town.ModernCompletedBlocks;
                        Check(midTargetBlocks > earlyTargetBlocks && midBuiltBlocks > earlyBuiltBlocks,
                            $"Population & economy growth expands urban housing demand and completed blocks (target {earlyTargetBlocks}->{midTargetBlocks}, built {earlyBuiltBlocks}->{midBuiltBlocks}/{town.ModernPlannedBlockCount})");

                        // Stage 1C: Full booming megacity (real ~10,900 population + booming treasury) -> workers complete full metropolis!
                        town.ModernPopulationOverride = -1;
                        town.ModernTreasuryOverride = -1L;
                        try { targetCity?.AddMoney(14000); } catch { }
                        town.SimulateModernWorkerShifts(4000f);
                        nav.BeginTownView(targetSite.Location, 760f, app.CalendarDay);
                        stage = 2; waitFrames = 24;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var detail = townDemo.DetailView;
                        var town = detail.Town;
                        Check(town.ModernCompletedBlocks > midBuiltBlocks,
                            $"Continued population & economy boom drives full metropolis completion (built {midBuiltBlocks}->{town.ModernCompletedBlocks}/{town.ModernPlannedBlockCount})");
                        Check(town.ModernStage == TownModernStage.Metropolis && detail.IsModernPresentation,
                            $"Real tech unlock turns the city into a Modern Metropolis (stage={town.ModernStage}, presentation={detail.IsModernPresentation})");
                        Check(detail.ModernParcelCount >= 100 && detail.ModernSprawlCount >= 40 && town.InternalAreaSqM >= 55000f,
                            $"Sprawling modern metropolis built across the plains beyond the ancient walls (totalModern={detail.ModernParcelCount}, outerSprawl={detail.ModernSprawlCount}, area={town.InternalAreaSqM:0}m²)");
                        Check(town.EngulfedVillageNames.Count >= 1,
                            $"Metropolis outer sprawl engulfs surrounding suburban village(s) [{string.Join(",", town.EngulfedVillageNames)}] directly inside the urban fabric");
                        Check(town.ModernCbdBlocks >= 2 && town.ModernIndustrialBlocks >= 2 && town.ModernSuburbanFringeBlocks >= 2 && town.ModernCivicParkBlocks >= 2,
                            $"100-city multi-ring zoning active ({town.ModernArchetypeLabel}: CBD={town.ModernCbdBlocks}, Industrial={town.ModernIndustrialBlocks}, SuburbanFringe={town.ModernSuburbanFringeBlocks}, Civic/Parks={town.ModernCivicParkBlocks})");
                        detail.MeasureModernSidewalkCompliance(out int totalPeds, out int onSidewalk, out int onCarriageway);
                        Check(totalPeds >= 40 && onCarriageway == 0 && onSidewalk == totalPeds,
                            $"Pedestrians stay strictly on raised concrete sidewalks (onSidewalk={onSidewalk}/{totalPeds}, jaywalkingInCarLanes={onCarriageway})");
                        detail.MeasurePedestrianClumping(out int activePeds, out int overlappingPeds, out float minPedSep);
                        Check(activePeds >= 40 && overlappingPeds == 0,
                            $"Pedestrians maintain clean personal spacing with ZERO body-clipping clumps (active={activePeds}, overlappingPairs={overlappingPeds}, minSep={minPedSep:0.00}m)");
                        int outerSuburbs = RuralSettlementSystem.InCity(targetCity).Count(r => r != null && !r.fort && !r.cleared && r.ruined_at < 0d);
                        Check(town.AnnexedVillageNames.Count >= 1 && outerSuburbs >= 2,
                            $"Metropolis annexed inner village(s) [{string.Join(",", town.AnnexedVillageNames)}] into urban grid and spawned {outerSuburbs} outer suburban villages");
                        Check(detail.ModernVehicleCount >= 20 && detail.ModernTramCount >= 1 && !detail.HasRingExpressway,
                            $"Orthogonal urban transit live with NO curved ring road: vehicles={detail.ModernVehicleCount}, trams={detail.ModernTramCount}, ringRoad={detail.HasRingExpressway}");
                        Check(town.CountDemolishedClippingWallSections() >= 1,
                            $"Ancient wall sections clipping modern roads/buildings cleanly demolished (demolishedSections={town.CountDemolishedClippingWallSections()})");
                        int oldTownOverlaps = detail.CountInnerOldTownRoadOverlaps();
                        Check(oldTownOverlaps == 0,
                            $"Zero old-town buildings (core, expansion or reclaimed) clip modernised inner streets (overlaps={oldTownOverlaps})");
                        Check(detail.ModernDressedResidentCount >= 3,
                            $"Residents wear contemporary clothing (modernDressed={detail.ModernDressedResidentCount}/{detail.Actors?.Length ?? 0})");
                        bool closeRefused = !town.SetGateClosed(0, true);
                        Check(town.WallsAreCeremonial && town.ClosedGateMask == 0 && closeRefused && town.StandingWallRingsMask == 0,
                            $"Ancient walls are ceremonial heritage only (gatesClosedMask={town.ClosedGateMask}, closeRefused={closeRefused}, defensiveRings={town.StandingWallRingsMask})");
                        Check(!townDemo.IsCityWindowOpen && !townDemo.BattleHud.IsCityWindowVisible,
                            "Close-up city observation stays 100% unobstructed: city window stays closed until clicking the city nameplate");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_modern_metropolis_overview.png"));

                        // Close-up of the new outer CBD wide 9.2m boulevard, 2.5m light-rail, full-scale buses/cars & skyscrapers
                        nav.BeginTownView(targetSite.Offset(new Vector2(0f, -58f)), 1050f, app.CalendarDay);
                        stage = 25; waitFrames = 16;
                        break;
                    }

                    case 25:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_modern_downtown_heritage_walls.png"));
                        // Street-level close-up at the open ancient gate & wide asphalt avenue (compare human vs car/road scale!)
                        var detail = townDemo.DetailView;
                        var streets = detail.Town.ActiveCrowdStreets();
                        var avenue = streets.Where(s => s.Use == TownDistrict.MainStreet && s.Points.Length >= 2)
                            .OrderByDescending(s => s.Points[s.Points.Length - 1].magnitude).FirstOrDefault();
                        Vector2 focus = avenue.Points != null ? Vector2.Lerp(avenue.Points[0], avenue.Points[avenue.Points.Length - 1], .62f) : new Vector2(0, 14);
                        nav.BeginTownView(targetSite.Offset(focus), 1850f, app.CalendarDay);
                        stage = 3; waitFrames = 18;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_modern_street_level.png"));
                        // Modern night: open gates, lamps, traffic & glowing CBD skyline
                        SetLocalTime(app, targetSite.Location, 4.0, .02);
                        townDemo.DetailView?.Town.Tick(0.1f, app.CalendarDay, -0.45f);
                        nav.BeginTownView(targetSite.Offset(new Vector2(0f, -32f)), 800f, app.CalendarDay);
                        stage = 35; waitFrames = 18;
                        break;
                    }

                    case 35:
                    {
                        if (--waitFrames > 0) return;
                        var town = townDemo.DetailView.Town;
                        Check(town.IsNight && town.ClosedGateMask == 0 && !town.CurfewActive,
                            $"Night in the metropolis keeps every heritage gate open (night={town.IsNight}, closedMask={town.ClosedGateMask}, curfew={town.CurfewActive})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_modern_night.png"));
                        // Close-up verification of the exact South-Gate Old-Town -> Moat Bridge -> Flared Approach -> New-Town Parkway transition!
                        nav.BeginTownView(targetSite.Offset(new Vector2(0f, -31.5f)), 1480f, app.CalendarDay);
                        stage = 36; waitFrames = 14;
                        break;
                    }

                    case 36:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "12_old_to_new_gate_transition.png"));

                        // Intercity railway (city-to-city ONLY) & expressways (both city-to-city & city-to-village).
                        SetLocalTime(app, targetSite.Location, 5.0, .46);
                        var roads = townDemo.Roads;
                        if (roads != null)
                        {
                            var touching = roads.Links.Where(l => l.A.Key == targetSite.Key || l.B.Key == targetSite.Key).ToList();
                            railLink = touching.FirstOrDefault(l => l.Plan != null && l.A.City == targetCity && l.B.City == partnerSite.City);
                            villageLink = touching.FirstOrDefault(l => l.A.Village || l.B.Village);
                            void GrowToMatureMetropolis(TownSite s)
                            {
                                if (s == null) return;
                                try
                                {
                                    var st = townDemo.DevelopmentAt(s.Key);
                                    if (!s.Village && st.UrbanExpansionTier < 2)
                                    {
                                        st.AdvanceDevelopment(3000f, 1);
                                        st.RestoreFortifications(true, TownFortifications.TotalWork, 0);
                                        st.RestoreFortificationTiers(2, TownFortifications.TierTwoWork);
                                        for (int k = 0; k < 40; k++)
                                        {
                                            st.TriggerNextUrbanExpansion();
                                            st.AdvanceUrbanGrowth(600f, 9000, liveForeground: true);
                                            if (st.UrbanExpansionTier >= 2 && st.CountCompletedExpansionLots(2) >= Math.Max(1, st.CountDryExpansionLots(2) * 3 / 4)) break;
                                        }
                                    }
                                    if (s.City != null)
                                    {
                                        UnlockCultureTech(s.City, "industrialization", "electricity", "motorization", "computing");
                                        try { s.City.AddMoney(14000); } catch { }
                                    }
                                    st.ModernStageOverride = (int)TownModernStage.Metropolis;
                                    if (!s.Village) st.SimulateModernWorkerShifts(4000f);
                                }
                                catch { }
                            }
                            var partnerKey = railLink != null ? (railLink.A.Key == targetSite.Key ? railLink.B.Key : railLink.A.Key) : -1;
                            var regionalLinks = roads.Links.Where(l =>
                                l.A.Key == targetSite.Key || l.B.Key == targetSite.Key ||
                                (partnerKey >= 0 && (l.A.Key == partnerKey || l.B.Key == partnerKey))).ToList();
                            foreach (var l in regionalLinks)
                            {
                                GrowToMatureMetropolis(l.A);
                                GrowToMatureMetropolis(l.B);
                                if (l.Plan != null) RoadBuildingSystem.ConnectByPower(l.A.City, l.B.City, out _);
                                else if (l.Construction != null)
                                {
                                    for (int k = 0; k < 6000 && !l.Construction.Completed; k++)
                                        l.Construction.Tick(core.Map, 0.25f, stampWorldRoad: true);
                                    l.Road.SetBuildProgress(1f);
                                }
                            }
                            TownCivilizationDemo.FlatCityMaps = previousFlatCityMaps.Value;
                            if (railLink == null) throw new InvalidOperationException("The metropolitan core road has no map geometry.");
                            nav.BeginTownView(railLink.Road.At(.5f), nav.ReturnPixelsPerTile + 1f, app.CalendarDay);
                        }
                        stage = 37; waitFrames = 16;
                        break;
                    }

                    case 37:
                    {
                        if (--waitFrames > 0) return;
                        var rail = townDemo.Roads.InspectModernLink(railLink)?.Rail;
                        if (rail == null) throw new InvalidOperationException("The funded corridor has no railway to frame.");
                        float widest = nav.ReturnPixelsPerTile + 1f;
                        var middle = rail.At(.5f);
                        nav.BeginTownView(middle, widest, app.CalendarDay);
                        if (!nav.TryProjectLocationToScreen(rail.At(0f), out var start) ||
                            !nav.TryProjectLocationToScreen(rail.At(1f), out var end))
                            throw new InvalidOperationException("The camera could not project the two train stations.");
                        Rect viewport = cam.pixelRect;
                        var a = start - viewport.center;
                        var b = end - viewport.center;
                        float halfWidth = Mathf.Max(1, Mathf.Abs(a.x), Mathf.Abs(b.x));
                        float halfHeight = Mathf.Max(1, Mathf.Abs(a.y), Mathf.Abs(b.y));
                        float fit = Mathf.Min(viewport.width * .39f / halfWidth, viewport.height * .37f / halfHeight);
                        nav.BeginTownView(middle, widest * Mathf.Max(1f, fit), app.CalendarDay);
                        stage = 4; waitFrames = 20;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var roads = townDemo.Roads;
                        Check(railLink != null && !railLink.A.Village && !railLink.B.Village
                            && railLink.EmpireRoad.grade == 5 && roads.HasRailway(railLink) && roads.HasHighway(railLink) && roads.ActiveTrainCount >= 1
                            && railLink.Road.Style == TownMapRoad.SurfaceStyle.CityAsphalt,
                            $"City-to-city corridor ({railLink?.A.Name}↔{railLink?.B.Name}) runs Double-Track Railway + Train + Expressway (grade={railLink?.EmpireRoad?.grade}, tiles={railLink?.Plan?.tiles.Count}, links={roads?.Links.Count}, rails={roads?.RailwayCount}, highways={roads?.HighwayCount}, trains={roads?.ActiveTrainCount})");
                        var targetTown = townDemo.DevelopmentAt(targetSite.Key);
                        Check(roads != null && roads.ConurbationCount >= 1 && roads.ConurbationBlockCount >= 16 && targetTown.ConurbationPartnerNames.Count >= 1,
                            $"Twin-city continuous conurbation stitched together ({targetCity?.Name ?? targetSite.Name}↔{string.Join(",", targetTown.ConurbationPartnerNames)}: corridors={roads?.ConurbationCount}, conurbationBlocks={roads?.ConurbationBlockCount})");
                        int trackOverlaps = roads?.CountConurbationTrackOverlaps() ?? 0;
                        Check(trackOverlaps == 0,
                            $"Zero conurbation buildings overlap intercity railway tracks or expressways (overlaps={trackOverlaps})");
                        if (villageLink != null)
                        {
                            Check(roads.HasHighway(villageLink) && !roads.HasRailway(villageLink),
                                $"City-to-village corridor ({villageLink.A.Name}↔{villageLink.B.Name}) uses Expressway ONLY with NO railway (highway={roads.HasHighway(villageLink)}, railway={roads.HasRailway(villageLink)})");
                            // Verify real urban-to-suburb population migration along the city-to-village link
                            var vSite = villageLink.A.Village ? villageLink.A : villageLink.B;
                            var cSite = villageLink.A.Village ? villageLink.B : villageLink.A;
                            int popBeforeCity = cSite.City.PopulationCount();
                            int popBeforeVillage = vSite.Population;
                            // Clear temporary village surplus so suburban migration triggers deterministically on the first poll
                            var vStock = FlatHarvestResources.Of(core.Map).CityStock(OverlandEconomyDirector.StockIdForSite(vSite.Key, true));
                            if (vStock != null) { vStock.Grain = 9; vStock.Wood = 5; vStock.Fruit = 0; vStock.Meat = 0; vStock.Pelts = 0; }
                            var mig = OverlandEconomyDirector.TryCreateDemandDispatch(
                                core,
                                villageLink.A.Key, villageLink.A.Village, villageLink.A.Name, villageLink.A.City?.Id ?? -1, villageLink.A.Realm, villageLink.A.Family,
                                villageLink.B.Key, villageLink.B.Village, villageLink.B.Name, villageLink.B.City?.Id ?? -1, villageLink.B.Realm, villageLink.B.Family,
                                16f);
                            if (mig != null)
                                for (int s = 0; s < 120 && !mig.IsFinished; s++)
                                    OverlandEconomyDirector.TickDispatch(core, mig, 0.25f, 1.0f);
                            int popAfterCity = cSite.City.PopulationCount();
                            int popAfterVillage = vSite.Population;
                            int totalOutMig = OverlandEconomyDirector.GetCitySuburbanOutMigrants(core, cSite.City.Id);
                            Check(mig != null && mig.Kind == OverlandDispatchKind.SuburbanMigration && popAfterCity < popBeforeCity && popAfterVillage > popBeforeVillage && totalOutMig > 0,
                                $"Urban-to-suburb population migration settled ({cSite.Name} {popBeforeCity}->{popAfterCity}, {vSite.Name} {popBeforeVillage}->{popAfterVillage}, migrated={mig?.MigrantsCount}, totalOut={totalOutMig})");
                        }
                        var infrastructure = roads?.InspectModernLink(railLink);
                        if (infrastructure?.Rail == null) throw new InvalidOperationException("The funded road has no railway to photograph.");
                        bool leftInFrame = nav.TryProjectLocationToScreen(infrastructure.Rail.At(0f), out var firstTerminus) && cam.pixelRect.Contains(firstTerminus);
                        bool rightInFrame = nav.TryProjectLocationToScreen(infrastructure.Rail.At(1f), out var secondTerminus) && cam.pixelRect.Contains(secondTerminus);
                        Check(leftInFrame && rightInFrame, $"Regional photograph contains both termini of the funded railway ({firstTerminus}, {secondTerminus})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_regional_railway_expressway.png"));
                        lines.Add("RAIL " + roads?.DescribeRail(railLink));
                        nav.BeginTownView(infrastructure.Rail.At(0f), 620f, app.CalendarDay);
                        stage = 42; waitFrames = 14;
                        break;
                    }

                    case 42:
                    {
                        if (--waitFrames > 0) return;
                        var infrastructure = townDemo.Roads.InspectModernLink(railLink);
                        int stationPixels = CaptureComposite(app, cam, nav, Path.Combine(outDir, "13_shanghai_style_station_hub.png"), infrastructure.StationA);
                        Check(VisibleInFrame(cam, infrastructure.StationA) && stationPixels >= 300,
                            $"The station model is visible at the actual railway terminus ({stationPixels} changed pixels)");
                        photographedTrain = infrastructure.Trains.OrderBy(t => Mathf.Abs(t.Progress - .5f)).First();
                        initialTrainProgress = photographedTrain.Progress;
                        stage = 45; waitFrames = 180;
                        break;
                    }

                    case 45:
                    {
                        float motion = Mathf.Abs(photographedTrain.Progress - initialTrainProgress);
                        if (motion < .004f && --waitFrames > 0) return;
                        Check(motion >= .004f, $"The photographed train moved along the rail before capture ({motion:P2} of the route)");
                        // Freeze its live position while the camera and ground geometry adopt the new projection.
                        townDemo.TogglePause();
                        var infrastructure = townDemo.Roads.InspectModernLink(railLink);
                        float center = photographedTrain.Progress - photographedTrain.Dir * infrastructure.LastCarSpan * (photographedTrain.Cars.Length - 1) * .5f;
                        nav.BeginTownView(infrastructure.Rail.At(Mathf.Clamp01(center)), 840f, app.CalendarDay);
                        stage = 46; waitFrames = 8;
                        break;
                    }

                    case 46:
                    {
                        if (--waitFrames > 0) return;
                        var cars = photographedTrain.Cars;
                        int trainPixels = CaptureComposite(app, cam, nav, Path.Combine(outDir, "07_intercity_train_closeup.png"), cars);
                        Check(cars.All(car => VisibleInFrame(cam, car)) && trainPixels >= 150,
                            $"The locomotive and its {cars.Length - 1} carriages are in the close-up ({trainPixels} changed pixels)");
                        townDemo.TogglePause();
                        // Return to Chang'an and simulate clicking its city nameplate to pop open the standalone WorldBox City Window!
                        TownCivilizationDemo.FlatCityMaps = false;
                        nav.BeginTownView(targetSite.Location, 760f, app.CalendarDay);
                        townDemo.OpenCityWindow(targetSite, initialTab: 0);
                        stage = 5; waitFrames = 14;
                        break;
                    }

                    case 5:
                    {
                        if (--waitFrames > 0) return;
                        var hud = townDemo.BattleHud;
                        Check(townDemo.IsCityWindowOpen && hud.IsCityWindowVisible,
                            $"Clicking city nameplate opens standalone WorldBox City Window (open={townDemo.IsCityWindowOpen}, visible={hud.IsCityWindowVisible})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "08_worldbox_city_window.png"));
                        // Switch to Traits & 100-City Urban Form tab + show dark floating WorldBox tooltip card for CBD
                        hud.SelectCityWindowTab(1);
                        hud.ShowTraitTooltipByCode("CBD");
                        stage = 55; waitFrames = 10;
                        break;
                    }

                    case 55:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "09_worldbox_city_traits.png"));
                        townDemo.CloseCityWindow();
                        stage = 6; waitFrames = 8;
                        break;
                    }

                    case 6:
                    {
                        if (--waitFrames > 0) return;
                        Check(!townDemo.IsCityWindowOpen && !townDemo.BattleHud.IsCityWindowVisible,
                            "Closing WorldBox City Window returns to a clean unobstructed view");
                        // Capture mid-altitude Google Earth exterior panorama framing the entire massive metropolis & merged villages
                        nav.FocusTownView(targetSite.Offset(new Vector2(-36f, -40f)), 72f, app.CalendarDay);
                        stage = 65; waitFrames = 24;
                        break;
                    }

                    case 65:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "10_city_exterior_metropolis_panorama.png"));
                        // Capture wide Twin-City Conurbation panorama at full Flat-surface zoom so BOTH metropolises & nameplates show!
                        if (railLink != null)
                        {
                            var a = railLink.A.Location;
                            var b = railLink.B.Location;
                            var mid = new PlanetLocation((a.Longitude + b.Longitude) * .5, (a.Latitude + b.Latitude) * .5);
                            float wideZoom = Mathf.Max(33.5f, nav.ReturnPixelsPerTile + 1.2f);
                            nav.FocusTownView(mid, wideZoom, app.CalendarDay);
                        }
                        stage = 7; waitFrames = 36;
                        break;
                    }

                    case 7:
                    {
                        if (--waitFrames > 0) return;
                        float crewRatio = townDemo.Roads?.MaxActiveRoadCrewScaleRatio ?? 0f;
                        Check(crewRatio <= 2.35f,
                            $"Regional road construction crews stay compact and proportional to villages/roads (maxScaleRatio={crewRatio:0.00}x)");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "11_twin_city_conurbation.png"));
                        Check(unityErrors == 0, $"Zero Unity console errors during modern metropolis validation (got {unityErrors})");
                        Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                failures++;
                lines.Add("EXCEPTION: " + ex);
                Debug.LogException(ex);
                Finish(outDir, 2);
            }
        }

        static bool VisibleInFrame(Camera camera, Transform model)
        {
            if (!model || !model.gameObject.activeInHierarchy) return false;
            var p = camera.WorldToViewportPoint(model.position);
            return p.z > 0 && p.x > .03f && p.x < .97f && p.y > .03f && p.y < .97f;
        }

        static int MeasureSubjectPixels(Camera cam, RenderTexture rt, Color32[] visible, Color32[] ui, Transform[] subjects)
        {
            if (subjects.Length == 0) return 0;
            var models = subjects.Where(t => t && t.gameObject.activeInHierarchy).ToArray();
            Texture2D hidden = null;
            try
            {
                foreach (var model in models) model.gameObject.SetActive(false);
                cam.Render();
                hidden = ReadBack(rt);
                var pixels = hidden.GetPixels32();
                int changed = 0;
                for (int i = 0; i < visible.Length; i++)
                {
                    var a = visible[i]; var b = pixels[i];
                    int contrast = Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                    if (contrast * (255 - ui[i].a) > 24 * 255) changed++;
                }
                return changed;
            }
            finally
            {
                foreach (var model in models) model.gameObject.SetActive(true);
                if (hidden) UnityEngine.Object.DestroyImmediate(hidden);
            }
        }

        static int CaptureComposite(FlatWorldApp app, Camera cam, FlatScrollNavigator nav, string path, params Transform[] subjects)
        {
            var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = cam.targetTexture;
            var active = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                nav.SetViewport(new Rect(0, 0, Width, Height));
                nav.Tick(0, app.CalendarDay);
                nav.SyncMaterials();
                cam.Render();
                var world = ReadBack(rt);
                var ui = ReadBack(uiTarget);
                var a = world.GetPixels32();
                var b = ui.GetPixels32();
                int visiblePixels = MeasureSubjectPixels(cam, rt, a, b, subjects);
                for (int i = 0; i < a.Length; i++)
                {
                    int k = 255 - b[i].a;
                    a[i] = new Color32(
                        (byte)Math.Min(255, b[i].r + a[i].r * k / 255),
                        (byte)Math.Min(255, b[i].g + a[i].g * k / 255),
                        (byte)Math.Min(255, b[i].b + a[i].b * k / 255), 255);
                }
                world.SetPixels32(a);
                world.Apply(false, false);
                byte[] png = world.EncodeToPNG();
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    try { File.WriteAllBytes(path, png); break; }
                    catch (IOException) when (attempt < 3) { System.Threading.Thread.Sleep(150); }
                }
                UnityEngine.Object.DestroyImmediate(world);
                UnityEngine.Object.DestroyImmediate(ui);
                lines.Add("SHOT " + Path.GetFileName(path));
                return visiblePixels;
            }
            finally
            {
                cam.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static Texture2D ReadBack(RenderTexture rt)
        {
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply(false, false);
            return tex;
        }

        static void Finish(string outDir, int exitCode)
        {
            SessionState.EraseString(Flag);
            EditorApplication.update -= Step;
            if (previousFlatCityMaps.HasValue) TownCivilizationDemo.FlatCityMaps = previousFlatCityMaps.Value;
            if (hookInstalled) { Application.logMessageReceived -= OnLog; hookInstalled = false; }
            lines.Add($"SUMMARY failures={failures} unityErrors={unityErrors} exit={exitCode}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            if (uiTarget) { uiTarget.Release(); UnityEngine.Object.DestroyImmediate(uiTarget); uiTarget = null; }
            EditorApplication.Exit(exitCode);
        }

        static T Get<T>(object target, string name) where T : class =>
            target.GetType().GetField(name, Private)?.GetValue(target) as T;
    }
}
#endif
