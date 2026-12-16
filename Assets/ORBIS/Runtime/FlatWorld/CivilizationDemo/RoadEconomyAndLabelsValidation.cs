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
    /// End-to-End Unity 6000 D3D11 Play-Mode Verification for:
    ///   1) Progressive Worker-Built Roads (筑路工队施工，路随工人脚下慢慢铺开、绕避山地);
    ///   2) Demand-Driven Caravans, Village Supply & Population Migration (真实按需离城、无假往返动画);
    ///   3) Civilization Observation Map showing ONLY Country Names in FZbeiwei (文明观察只用北魏体显示国名，不显示北魏体城名).
    /// </summary>
    [InitializeOnLoad]
    public static partial class RoadEconomyAndLabelsValidation
    {
        const string Flag = "RoadEconVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static RoadEconomyAndLabelsValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecRoadOut") ?? Path.GetFullPath("ValidationOutput/RoadEconomyAndLabels");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        public static void CheckRoadSymbols()
        {
            var world = new WorldData(64,32,"projected roads",TerrainPreset.Continents);
            for (int i = 0; i < world.Count; i++)
            {
                world.Elevation[i] = world.WaterLevel[i] = 100;
                world.Biomes[i] = Biome.Grassland;
                world.Climates[i] = Koppen.Cfb;
                world.DrainOrder[i] = i;
                world.Downstream[i] = -1;
            }
            var tiles = new[] {world.Index(30,16), world.Index(31,16), world.Index(32,16), world.Index(33,16), world.Index(34,16)};
            foreach (int tile in tiles) world.Buildings[tile] = Structure.Road;
            int bridge = tiles[3], manual = world.Index(32,17);
            world.Buildings[bridge] = Structure.Bridge;
            world.Buildings[manual] = Structure.Road;
            var points = Array.ConvertAll(tiles,t => PlanetCoordinateSystem.FromMapUV(
                (t % world.Width + .5) / world.Width,(t / world.Width + .5) / world.Height));
            var root = new GameObject("Road symbol regression");
            var map = root.AddComponent<FlatMapRenderer>();
            try
            {
                map.Initialize(world);
                var camera = new GameObject("Road camera").AddComponent<Camera>();
                camera.transform.SetParent(root.transform,false);
                camera.enabled = false;
                // Both scales must be on the unfolded chart even on this tiny 64-column world.
                camera.pixelRect = new Rect(0,0,896,64);
                var nav = root.AddComponent<FlatScrollNavigator>();
                nav.Initialize(world,camera,map);
                float angle = 2 * Mathf.PI / world.Width;
                using var first = new TownMapRoad(root.transform,world,points,angle,map,tiles);
                using var overlap = new TownMapRoad(root.transform,world,points,angle,map,tiles);
                void SetScale(float pixelsPerTile)
                {
                    nav.BeginTownView(points[2],pixelsPerTile,0);
                    if (!nav.IsFlat || Mathf.Abs(nav.PixelsPerTile - pixelsPerTile) > .1f)
                        throw new InvalidOperationException($"Road test camera: requested {pixelsPerTile}, actual {nav.PixelsPerTile}, morph {nav.Morph}");
                }
                void Expect(int tile, byte code, string detail)
                {
                    byte actual = map.InfoTexture.GetPixelData<Color32>(0)[tile].b;
                    if (actual != code) throw new InvalidOperationException($"{detail}: tile {tile} expected {code}, got {actual}");
                    Debug.Log($"ROAD SYMBOL PASS | {detail} ({actual})");
                }
                const byte road = (byte)Structure.Road, mesh = FlatMapRenderer.ProjectedRoadCode;
                SetScale(128);
                first.SetBuildProgress(.30f);
                first.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[1],mesh,"constructed span");
                Expect(tiles[4],road,"ahead of construction");
                if (!nav.StreetCover.Covers(points[1],0) || nav.StreetCover.Covers(points[4],0))
                    throw new InvalidOperationException("Only paid road spans clear the visual canopy");
                first.SetBuildProgress(1);
                first.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[2],mesh,"completed extension");
                Expect(bridge,(byte)Structure.Bridge,"bridge within the mesh corridor");
                Expect(manual,road,"adjacent hand-painted road");
                world.Buildings[tiles[2]] = Structure.Bridge;
                world.TouchAppearance(tiles[2]); map.Flush(); map.CompleteLayerWarmup();
                Expect(tiles[2],(byte)Structure.Bridge,"road converted to a bridge while projected");
                world.Buildings[tiles[2]] = Structure.Road;
                world.TouchAppearance(tiles[2]); map.Flush(); map.CompleteLayerWarmup();
                Expect(tiles[2],mesh,"bridge converted back to a projected road");

                world.TouchAppearance(tiles[2]); map.Flush();
                SetScale(48);
                first.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[2],mesh,"regional zoom keeps the visible geographic strip in charge");
                map.CompleteLayerWarmup();
                Expect(tiles[2],mesh,"in-flight chunk preserves coverage at regional zoom");
                world.TouchAppearance(tiles[2]); map.Flush();
                SetScale(128);
                first.Refresh(nav); overlap.Refresh(nav); map.FlushRoadSymbols();
                map.CompleteLayerWarmup();
                Expect(tiles[2],mesh,"in-flight chunk keeps the projected road");
                first.Refresh(null); map.FlushRoadSymbols();
                Expect(tiles[2],mesh,"hiding one of two overlapping roads");
                if (!nav.StreetCover.Covers(points[2],0)) throw new InvalidOperationException("Lost shared canopy clearance");
                overlap.Dispose(); map.FlushRoadSymbols();
                Expect(tiles[2],road,"removing the last projected span");
                if (nav.StreetCover.CellCount != 0) throw new InvalidOperationException("Stale canopy clearance");
                Debug.Log("ROAD SYMBOL PASS | vegetation follows paid, visible and overlapping strips");
                first.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[2],mesh,"showing a previously hidden road");
                first.Dispose(); map.FlushRoadSymbols();
                Expect(tiles[2],road,"releasing all geometry restores the road");

                // The village entrance can be on another cell after the city
                // grows around the first surveyed waypoint. The obsolete short
                // stroke through the village must follow the paid approach.
                using var village = new TownMapRoad(root.transform,world,
                    new[] { points[1], points[2], points[3] },angle,map,tiles);
                village.SetBuildProgress(.4f);
                village.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[0],mesh,"village seat under its projected approach");
                Expect(tiles[4],road,"unbuilt village approach remains visible");
                village.SetBuildProgress(1);
                village.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[4],mesh,"other village seat after completion");
                Expect(bridge,(byte)Structure.Bridge,"short approach retains bridge");
                Expect(manual,road,"short approach retains manual road");
                village.Refresh(null); map.FlushRoadSymbols();
                Expect(tiles[0],road,"hiding an approach releases the first seat");
                Expect(tiles[4],road,"hiding an approach releases the last seat");

                using var retarget = new TownMapRoad(root.transform,world,
                    new[] { points[2], points[3] },angle,map,tiles, startPlanCount: 3, endPlanCount: 2);
                retarget.SetBuildProgress(.35f);
                retarget.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[1],mesh,"first village instalment moves with the new approach");
                Expect(tiles[4],road,"no claim on the remote stop before completion");
                Expect(manual,road,"nearby painted roads stay visible during construction");
                retarget.Refresh(null); map.FlushRoadSymbols();
                Expect(tiles[1],road,"unloading a half-built approach restores its old map stroke");
                retarget.SetBuildProgress(1);
                retarget.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[1],mesh,"interior waypoint replaced by the town streets");
                Expect(manual,road,"retargeted route leaves the neighbour alone");
                retarget.Dispose(); map.FlushRoadSymbols();
                Expect(tiles[1],road,"retargeted route releases its interior waypoints");

                // The road bends around a headland and no longer passes
                // through the penultimate tile stamped by the crew.
                using var headland = new TownMapRoad(root.transform,world,
                    new[] { points[0],points[1] },angle,map,tiles,startPlanCount:2,endPlanCount:3);
                headland.SetBuildProgress(.49f);
                headland.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[2],road,"future section is still a fallback");
                headland.SetBuildProgress(.51f);
                headland.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[2],mesh,"displaced turn belongs to the visible half-built survey");
                Expect(tiles[3],(byte)Structure.Bridge,"nearby bridge keeps its own symbol");
                headland.Refresh(null); map.FlushRoadSymbols();
                Expect(tiles[2],road,"displaced turn released on hide");
                headland.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[2],mesh,"displaced turn restored on re-entry");
                headland.Dispose(); map.FlushRoadSymbols();
                Expect(tiles[2],road,"displaced turn released on disposal");

                int[] newRoad = {world.Index(4,5),world.Index(5,5),world.Index(6,5)};
                var build = RoadConstructionProject.Create(7,world,1,2,"A","B","","",newRoad);
                build.Tick(world,120);
                map.Flush(); map.CompleteLayerWarmup();
                Expect(newRoad[1],road,"new construction publishes to the regional map");
            }
            finally
            {
                map.ReleaseRenderJobs();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        static int stage, waitFrames, lastFrame = -1, failures, unityErrors;
        static double playStartedAt = -1;
        static readonly List<string> lines = new List<string>();
        static RenderTexture uiTarget;
        static bool hookInstalled;
        static TownSite focusSite;
        static City originCity, destCity;
        static PlanetLocation routeMiddle;
        static TownRoadNetwork.Link showcaseRoad;
        static OverlandDispatch showcaseTrip;
        static WorldData lastOpening;
        static int[] tangRoads;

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
            Debug.Log("[RoadEconVal] " + line);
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
            if (EditorApplication.timeSinceStartup - playStartedAt > 360) { Finish(outDir, 3); return; }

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
                if (SessionState.GetBool(TradeSlotFlag, false))
                {
                    CheckTradeSlot(outDir, app, townDemo, core);
                    return;
                }
                switch (stage)
                {
                    case 0:
                        if (!SetupScenario(app, nav, townDemo, core)) return;
                        stage = 1;
                        break;

                    case 1:
                    {
                        showcaseRoad = townDemo.Roads.Links.FirstOrDefault(l => l.Plan != null &&
                            l.A.City == originCity && l.B.City == destCity);
                        if (showcaseRoad == null || !nav.IsFlat) return;
                        routeMiddle = showcaseRoad.Road.At(.5f);
                        nav.BeginTownView(showcaseRoad.Road.At(showcaseRoad.Roadhead), 340f, app.CalendarDay);
                        stage = 15; waitFrames = 14;
                        break;
                    }

                    case 15:
                    {
                        if (--waitFrames > 0) return;
                        var active = showcaseRoad;
                        Check(active.Building && active.Road.BuiltProgress > .2f && active.Road.BuiltProgress < .9f &&
                            active.Workers?.Any(w => w && w.gameObject.activeInHierarchy) == true,
                            $"{originCity.Name} → {destCity.Name}: real project {active.WorkFraction:P0}, visible crew and strip {active.Road.BuiltProgress:P0}");
                        Check(active.Dispatches.Count == 0, "No caravan on the unfinished road.");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_road_workers_constructing.png"));

                        Check(RoadBuildingSystem.ConnectByPower(originCity, destCity, out int built) > 0 && built > 0 && active.Open,
                            "The player connection completes the existing route.");
                        var harvest = FlatHarvestResources.Of(core.Map);
                        var firstStock = harvest.CityStock(originCity.Id);
                        var secondStock = harvest.CityStock(destCity.Id);
                        firstStock.Wood = 38; firstStock.Grain = 6;
                        secondStock.Wood = 4; secondStock.Grain = 40;
                        active.NextDemandPoll = 0;
                        stage = 2;
                        break;
                    }

                    case 2:
                    {
                        showcaseTrip = showcaseRoad.Dispatches.FirstOrDefault();
                        if (showcaseTrip == null) return;
                        while (showcaseTrip.Progress < .46f && !showcaseTrip.IsFinished)
                            OverlandEconomyDirector.TickDispatch(core, showcaseTrip, .25f, 1f);
                        nav.BeginTownView(showcaseRoad.Road.At(showcaseTrip.LinkProgress), 220f, app.CalendarDay);
                        stage = 25; waitFrames = 6;
                        break;
                    }

                    case 25:
                    {
                        if (--waitFrames > 0) return;
                        Check(showcaseRoad.Dispatches.Contains(showcaseTrip) && !string.IsNullOrEmpty(showcaseTrip.DemandReason),
                            $"The same completed road carries demand-driven cargo: {showcaseTrip.DemandReason}");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_completed_roads_and_demand_caravans.png"));
                        app.SetEmpireRoadMapVisible(true);
                        float cells = (float)(showcaseRoad.Road.TotalLength * core.Width / (2 * Math.PI));
                        nav.BeginTownView(routeMiddle, Mathf.Clamp(780f / Mathf.Max(2, cells), 14f, 42f), app.CalendarDay);
                        stage = 26; waitFrames = 20;
                        break;
                    }

                    case 26:
                    {
                        if (--waitFrames > 0) return;
                        app.SetEmpireRoadMapVisible(false);
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_same_road_regional_off.png"));
                        app.SetEmpireRoadMapVisible(true);
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_same_road_regional.png"),
                            () => RecordRegionalCoverage(outDir, core, map, nav));
                        nav.GoGlobe(app.CalendarDay);
                        stage = 27; waitFrames = 32;
                        break;
                    }

                    case 27:
                    {
                        if (--waitFrames > 0 || !nav.IsGlobe ||
                            Math.Abs(nav.Distance - (1 + PlanetScrollNavigationMath.HomeAltitude)) > .012) return;
                        nav.Recenter(routeMiddle, app.CalendarDay);
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_same_road_globe.png"));
                        typeof(FlatWorldApp).GetMethod("ChooseLayer", Private)?.Invoke(app, new object[] { MapLayer.Nations });
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.Standard);
                        nav.GoGlobe(app.CalendarDay);
                        stage = 3; waitFrames = 32;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0 || map.VisibleLayer != MapLayer.Nations || !nav.IsGlobe ||
                            Math.Abs(nav.Distance - (1 + PlanetScrollNavigationMath.HomeAltitude)) > .012) return;
                        // The road can start on a sparsely populated coast. Survey the hemisphere
                        // containing the most nearby capitals for the four-country label check.
                        var capitals = core.LiveRealms.Where(r => r.Capital != null && r.Capital.Alive)
                            .Select(r => PlanetCoordinateSystem.FromMapUV((r.Capital.Tile % core.Width + .5) / core.Width,
                                (r.Capital.Tile / core.Width + .5) / core.Height))
                            .Select(position => (position, normal: PlanetCoordinateSystem.SurfaceNormal(position))).ToArray();
                        var survey = capitals.OrderByDescending(c => capitals.Count(n => PlanetVector.Dot(c.normal, n.normal) > .55)).First();
                        nav.Recenter(survey.position, app.CalendarDay);
                        var mUpdate = typeof(FlatWorldApp).GetMethod("UpdateAW3MapLabels", Private);
                        mUpdate?.Invoke(app, null);
                        Check(app.Aw3VisibleCountryLabels >= 4 && app.Aw3VisibleCityLabels == 0,
                            $"Civilization Observation (Standard) renders ONLY FZbeiwei country names (countries={app.Aw3VisibleCountryLabels}, cities={app.Aw3VisibleCityLabels})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_civilization_map_countries_only_beiwei.png"));

                        // Also check CityDistricts mode on Local Surface: STILL zero Beiwei city names!
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.CityDistricts);
                        if (focusSite != null) nav.Focus(focusSite.Location, app.CalendarDay);
                        stage = 4; waitFrames = 30;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var mUpdate = typeof(FlatWorldApp).GetMethod("UpdateAW3MapLabels", Private);
                        mUpdate?.Invoke(app, null);
                        Check(app.Aw3VisibleCountryLabels >= 1 && app.Aw3VisibleCityLabels == 0,
                            $"Civilization Observation (CityDistricts) also hides FZbeiwei city labels (countries={app.Aw3VisibleCountryLabels}, cities={app.Aw3VisibleCityLabels})");
                        lastOpening = app.World;
                        Get<DropdownField>(app, "sizeField").index = 0;
                        Get<DropdownField>(app, "presetField").index = (int)TerrainPreset.Earth;
                        Get<TextField>(app, "seedField").SetValueWithoutNotify("historical road selection");
                        typeof(FlatWorldApp).GetMethod("Generate", Private).Invoke(app, null);
                        stage = 5;
                        break;
                    }
                    case 5:
                    {
                        if (app.World == lastOpening) return;
                        Check(app.World.Preset == TerrainPreset.Earth && !RoadPaintSystem.Tiles.Values.Any(r => r.silk),
                            "Ordinary Earth opens without a historical road.");
                        lastOpening = app.World;
                        app.GenerateEarthForScenario("high_tang");
                        stage = 6;
                        break;
                    }
                    case 6:
                    {
                        if (app.World == lastOpening) return;
                        var earth = app.World;
                        tangRoads = RoadPaintSystem.Tiles.Where(r => r.Value.silk).Select(r => r.Key).OrderBy(t => t).ToArray();
                        Check(tangRoads.Length > 20 && tangRoads.All(t => !FlatTerrainAnalysis.Ocean(earth.Water[t])) &&
                            tangRoads.Any(t => Math.Abs(t % earth.Width - 205) <= 3 && Math.Abs(t / earth.Width - 88) <= 3),
                            $"Selected Tang scenario lays {tangRoads.Length} road cells on the displayed Earth, including the corridor near Chang'an.");
                        typeof(FlatWorldApp).GetMethod("ChooseLayer", Private).Invoke(app, new object[]{MapLayer.Natural});
                        var asia = PlanetCoordinateSystem.FromMapUV((83+180)/360.0, (36+90)/180.0);
                        earth.Day = Math.Ceiling(earth.Day) + .5 - asia.Longitude / (2*Math.PI);
                        app.SetEmpireRoadMapVisible(true);
                        nav.BeginTownView(asia, 21f, app.CalendarDay);
                        stage = 7; waitFrames = 24;
                        break;
                    }
                    case 7:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_tang_silk_roads.png"));
                        Check(tangRoads.Length > 0 && RoadPaintSystem.Erase(core.CellAt(tangRoads[0])), "Player erases a cell from the historical route.");
                        EmpireCoreDriver.PendingCore = EmpireCoreDriver.EncodeCore(core);
                        lastOpening = app.World;
                        app.GenerateEarthForScenario("high_tang");
                        stage = 8;
                        break;
                    }
                    case 8:
                    {
                        if (app.World == lastOpening) return;
                        Check(EmpireCoreDriver.Instance.Restored && tangRoads.Skip(1).SequenceEqual(
                            RoadPaintSystem.Tiles.Where(r => r.Value.silk).Select(r => r.Key).OrderBy(t => t)),
                            "Loading a saved Tang game preserves a player's erased road without re-seeding the scenario.");
                        Check(unityErrors == 0, $"Zero Unity console errors (got {unityErrors})");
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

        static void RecordRegionalCoverage(string output, EmpireWorld core, FlatMapRenderer map, FlatScrollNavigator nav)
        {
            var report = new List<string>
            {
                $"{originCity.Name} ({originCity.Id}) → {destCity.Name} ({destCity.Id}); {core.Width}x{core.Height}; " +
                $"{nav.PixelsPerTile:F2} pixels/tile; surface grade {showcaseRoad.EmpireRoad.grade}; camera {routeMiddle.Longitude:F5}, {routeMiddle.Latitude:F5}",
                "type ordinal id x y grade physical screenX screenY"
            };
            var tiles = showcaseRoad.Plan.tiles;
            var extras = new HashSet<int>();
            void Record(string kind, int index, int tile)
            {
                var loc = PlanetCoordinateSystem.FromMapUV((tile % core.Width + .5) / core.Width, (tile / core.Width + .5) / core.Height);
                nav.TryProjectLocationToScreen(loc, out var p);
                RoadNetwork.RoadTileGrades.TryGetValue(tile, out int grade);
                report.Add($"{kind} {index} {tile} {tile % core.Width} {tile / core.Width} {grade} {map.HasProjectedRoad(tile)} {p.x:F1} {p.y:F1}");
            }
            for (int i = 0; i < tiles.Count; i++)
            {
                int tile = tiles[i];
                Record("plan", i, tile);
                for (int d = 0; d < 4; d++)
                {
                    int adjacent = core.Map.Neighbor(tile, d);
                    if (adjacent >= 0 && RoadNetwork.RoadTileGrades.ContainsKey(adjacent) && !tiles.Contains(adjacent)) extras.Add(adjacent);
                }
            }
            foreach (int tile in extras.OrderBy(t => t)) Record("adjacent", -1, tile);
            File.WriteAllLines(Path.Combine(output, "04_same_road_regional_coverage.txt"), report);
        }

        internal static bool SelectScenarioRoad(TownCivilizationDemo towns, int grade, bool compact,
            out TownSite first, out TownSite second)
        {
            first = second = null;
            double best = double.MaxValue;
            foreach (var pair in RoadNetwork.Plans)
            {
                var plan = pair.Value;
                if (plan.tiles.Count < 4 || !plan.Buildable(grade)) continue;
                var a = towns.FindSiteForCity((int)pair.Key.Item1);
                var b = towns.FindSiteForCity((int)pair.Key.Item2);
                if (a == null || b == null || a.City.Realm.IsAtWarWith(b.City.Realm) ||
                    OverlandEconomyDirector.IsCityUnderAttack(towns.Empire, a.City) ||
                    OverlandEconomyDirector.IsCityUnderAttack(towns.Empire, b.City)) continue;
                double cells = TownRoadNetwork.Separation(a.Location, b.Location) * towns.Empire.Width / (2 * Math.PI);
                if (compact && (cells < 7 || cells > 23)) continue;
                double score = Math.Abs(cells - (compact ? 14 : 22));
                if (score >= best) continue;
                best = score; first = a; second = b;
            }
            return first != null;
        }

        static bool SetupScenario(FlatWorldApp app, FlatScrollNavigator nav, TownCivilizationDemo townDemo, EmpireWorld core)
        {
            core.Activate();
            if (!SelectScenarioRoad(townDemo, 1, false, out focusSite, out var destination)) return false;
            originCity = focusSite.City; destCity = destination.City;
            var plan = RoadNetwork.PlanOf((originCity.Key, destCity.Key));
            RoadBuildingSystem.ConnectByPower(originCity, destCity, out _);
            var work = RoadBuildingSystem.Get((originCity.Key, destCity.Key));
            if (work == null || work.grade <= 0) return false;
            // Stage a saved construction project on the actual plan for the camera.
            // EmpireRoadCloseValidation reaches partial construction through fiscal months.
            work.building = work.grade; work.grade = 0; work.progress = plan.terrain * .48f;
            work.payer = originCity.Realm.Key;
            if (originCity.Realm != destCity.Realm)
            {
                long a = originCity.Realm.Key, b = destCity.Realm.Key;
                RoadTreatySystem.Save().treaties[$"{Math.Min(a,b)}_{Math.Max(a,b)}"] = core.Month;
            }
            RoadNetwork.RefreshNow();
            var loc = focusSite.Location;
            app.World.Day = Math.Ceiling(app.World.Day) + 0.48 - loc.Longitude / (2.0 * Math.PI);

            // Zero all initial city/village stockpiles & equalize pops around focus so ZERO fake caravans spawn before demand is created!
            var harvest = FlatHarvestResources.Of(core.Map);
            foreach (var c in core.Cities)
            {
                if (c == null || !c.Alive) continue;
                c.Population = 180;
                var s = harvest.CityStock(c.Id);
                s.Grain = 10; s.Wood = 10; s.Meat = 10; s.Fruit = 10; s.Pelts = 0;
            }
            nav.BeginTownView(loc, 64f, app.CalendarDay);

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "RoadEconVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
            return true;
        }

        static void CaptureComposite(FlatWorldApp app, Camera cam, FlatScrollNavigator nav, string path, Action inspect = null)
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
                inspect?.Invoke();
                var world = ReadBack(rt);
                var ui = ReadBack(uiTarget);
                var a = world.GetPixels32();
                var b = ui.GetPixels32();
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
                File.WriteAllBytes(path, world.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(world);
                UnityEngine.Object.DestroyImmediate(ui);
                lines.Add("SHOT " + Path.GetFileName(path));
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
            SessionState.EraseBool(TradeSlotFlag);
            EditorApplication.update -= Step;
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
