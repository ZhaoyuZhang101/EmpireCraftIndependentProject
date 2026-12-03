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
                overlap.Dispose(); map.FlushRoadSymbols();
                Expect(tiles[2],road,"removing the last projected span");
                first.Refresh(nav); map.FlushRoadSymbols();
                Expect(tiles[2],mesh,"showing a previously hidden road");
                first.Dispose(); map.FlushRoadSymbols();
                Expect(tiles[2],road,"releasing all geometry restores the road");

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
        static int woodBeforeDispatch;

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
                        SetupScenario(app, nav, townDemo, core);
                        stage = 1; waitFrames = 85;
                        break;

                    case 1:
                    {
                        var roads = townDemo.Roads;
                        bool ready = nav.IsFlat && roads != null && roads.Links.Count >= 1;
                        if (!ready && --waitFrames > 0) return;

                        // Advance road construction to ~48% & frame close-up right on the advancing roadhead so workers + cart + paving edge shine clearly!
                        if (roads != null)
                        {
                            TownRoadNetwork.Link primary = null;
                            foreach (var link in roads.Links)
                            {
                                if (link.Construction != null && !link.Construction.Completed)
                                {
                                    while (link.Construction.Progress < 0.48f && !link.Construction.Completed)
                                        link.Construction.Tick(core.Map, 0.2f, stampWorldRoad: true);
                                    link.Road.SetBuildProgress(link.Construction.Progress);
                                    primary ??= link;
                                }
                            }
                            if (primary != null)
                            {
                                var headLoc = primary.Road.At(primary.Road.BuiltProgress);
                                nav.FocusTownView(headLoc, 340f, app.CalendarDay);
                            }
                        }
                        stage = 15; waitFrames = 14;
                        break;
                    }

                    case 15:
                    {
                        if (--waitFrames > 0) return;
                        var roads = townDemo.Roads;
                        var activeProj = roads?.Links.FirstOrDefault(l => l.Construction != null && !l.Construction.Completed);
                        Check(activeProj != null && activeProj.Road.BuiltProgress > 0.20f && activeProj.Road.BuiltProgress < 0.90f,
                            $"Road construction grows progressively behind 3D workers (links={roads?.Links.Count}, progress={activeProj?.Road.BuiltProgress:P0}, terrain={activeProj?.Construction.CurrentTerrainWork})");
                        Check(roads != null && roads.ActiveDispatchCount == 0,
                            $"Strict zero-demand invariant before seeding surpluses: ActiveDispatchCount={roads?.ActiveDispatchCount} (zero fake ping-pong loops!)");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_road_workers_constructing.png"));

                        // Now finish road construction & inject genuine real-world surplus/deficit + migration needs!
                        if (roads != null)
                        {
                            var harvest = FlatHarvestResources.Of(core.Map);
                            foreach (var link in roads.Links)
                            {
                                if (link.Construction != null)
                                {
                                    for (int k = 0; k < 200 && !link.Construction.Completed; k++)
                                        link.Construction.Tick(core.Map, 0.25f, stampWorldRoad: true);
                                    link.Road.SetBuildProgress(1f);
                                }
                                int idA = OverlandEconomyDirector.StockIdForSite(link.A.Key, link.A.Village);
                                int idB = OverlandEconomyDirector.StockIdForSite(link.B.Key, link.B.Village);
                                var sA = harvest.CityStock(idA);
                                var sB = harvest.CityStock(idB);
                                sA.Wood = 38; sA.Pelts = 5; sA.Grain = 6;
                                sB.Wood = 4; sB.Grain = 40; sB.Meat = 22;
                                woodBeforeDispatch = sA.Wood;
                                link.NextDemandPoll = 0f;
                            }
                        }
                        stage = 2; waitFrames = 24;
                        break;
                    }

                    case 2:
                    {
                        var roads = townDemo.Roads;
                        if ((roads == null || roads.ActiveDispatchCount < 1) && --waitFrames > 0) return;
                        if (waitFrames > 8) { waitFrames = 8; return; }
                        if (--waitFrames > 0) return;

                        // Advance dispatches to mid-journey (~46%) so caravans & village buyers are clearly centered on the completed road!
                        if (roads != null)
                        {
                            foreach (var link in roads.Links)
                                foreach (var d in link.Dispatches)
                                    while (d.Progress < 0.46f && !d.IsFinished)
                                        OverlandEconomyDirector.TickDispatch(core, d, 0.25f, 1.0f);
                        }
                        stage = 25; waitFrames = 6;
                        break;
                    }

                    case 25:
                    {
                        if (--waitFrames > 0) return;
                        var roads = townDemo.Roads;
                        var sampleDisp = roads?.Links.SelectMany(l => l.Dispatches).FirstOrDefault();
                        Check(roads != null && roads.ActiveDispatchCount >= 1 && sampleDisp != null && !string.IsNullOrEmpty(sampleDisp.DemandReason),
                            $"Real demand dispatches active on completed roads (active={roads?.ActiveDispatchCount}, sample='{sampleDisp?.DemandReason}')");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_completed_roads_and_demand_caravans.png"));

                        // Switch to Civilization Observation (Nations layer) at continental Globe/Regional view so multiple realms' FZbeiwei country names show cleanly (ZERO Beiwei city names)!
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

        static void SetupScenario(FlatWorldApp app, FlatScrollNavigator nav, TownCivilizationDemo townDemo, EmpireWorld core)
        {
            core.Activate();
            focusSite = townDemo.DemonstrationSite;
            var loc = focusSite != null ? focusSite.Location : PlanetCoordinateSystem.FromMapUV(0.5, 0.5);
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
            originCity = focusSite?.City ?? core.Cities.First(c => c.Alive);
            destCity = core.Cities.FirstOrDefault(c => c.Alive && c != originCity);

            nav.Focus(loc, app.CalendarDay);

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "RoadEconVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
        }

        static void CaptureComposite(FlatWorldApp app, Camera cam, FlatScrollNavigator nav, string path)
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
