#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Orbis.Flat
{
    // Isolated real camera readbacks. Invoke without -quit on D3D11.
    public static class EmpireRoadOverlayValidation
    {
        const int Width = 768, Height = 384;

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-ecRoadOverlayOut");
            string output = flag >= 0 && flag + 1 < args.Length ? args[flag + 1] : "ValidationOutput/EmpireRoadOverlay";
            Directory.CreateDirectory(output);
            var report = new List<string>();
            int failures = 0;
            void Check(bool ok, string description)
            {
                report.Add((ok ? "PASS " : "FAIL ") + description);
                if (!ok) failures++;
            }
            try { Capture(output, Check); }
            catch (Exception e) { Check(false, e.ToString()); Debug.LogException(e); }
            File.WriteAllLines(Path.Combine(output, "road-overlay.txt"), report);
            Debug.Log(string.Join("\n", report));
            EditorApplication.Exit(failures == 0 ? 0 : 2);
        }

        static void Capture(string output, Action<bool, string> check)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var world = new WorldData(256, 128, "road-atlas-readback", TerrainPreset.Continents);
            for (int i = 0; i < world.Count; i++)
            {
                world.Water[i] = WaterKind.Land;
                world.Elevation[i] = world.WaterLevel[i] = 110;
                world.Fertility[i] = .55f;
                world.Biomes[i] = Biome.Grassland;
                world.Climates[i] = Koppen.Cfb;
                world.DrainOrder[i] = i;
            }
            // A funded work front continues as a wilderness trail through the desert.
            // Two actual fishing ports on opposite shores supply the real dashed sea-lane records.
            for (int y = 14; y <= 48; y++)
                for (int x = 38; x <= 71; x++) world.Biomes[world.Index(x,y)] = Biome.Desert;
            for (int y = 94; y <= 98; y++)
                for (int x = 0; x < world.Width; x++)
                {
                    int tile = world.Index(x,y);
                    world.Water[tile] = WaterKind.ShallowOcean; world.Biomes[tile] = Biome.Water;
                    world.Elevation[tile] = -50; world.WaterLevel[tile] = 0;
                }
            FlatTerrainAnalysis.Build(world,default,false);
            var core = new EmpireWorld(world, 19);
            core.Activate();
            City Found(string name, int x, int y)
            {
                var ruler = WorldOps.Birth(core,name,Sex.Male,WorldOps.NewClan(core,name),null,null,null,32);
                return WorldOps.FoundRealmAt(core,name,0x335544,world.Index(x,y),name,ruler).Capital;
            }
            var start = Found("西驿",36,31);
            var end = WorldOps.FoundCity(core,world.Index(73,31),start.Realm,"东驿");
            start.GetOrCreate().road_links = new List<RoadLink>
            {
                new RoadLink { to = end.Key, building = 2, progress = 8, payer = start.Realm.Key }
            };
            foreach (var port in new[] { Found("南港",119,93), Found("北港",132,99) })
            {
                FlatHarvestResources.StoreCargo(world,port.Realm.Id,port.Id,new TownCargo { Wood=20 });
                CityGatheringSites.AdvanceFishing(port,1,false);
                check(CityGatheringSites.HasDock(port), port.Name + " has a finished fishing dock");
            }
            WildernessSystem.SetEnabled(true); WildernessSystem.BuildNow();
            for (int i = 0; i < 240; i++) { FrameClock.Advance(.25f); RoadNetwork.Tick(); }
            var root = new GameObject("Empire roads camera survey");
            var camera = new GameObject("Survey camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform,false);
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.09f, .16f, .22f);
            var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var oldTarget = RenderTexture.active;
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            camera.targetTexture = rt;
            EmpireRoadOverlay overlay = null;
            FlatMapRenderer map = null;
            try
            {
                T Child<T>(string name) where T : Component
                {
                    var child = new GameObject(name);
                    child.transform.SetParent(root.transform, false);
                    return child.AddComponent<T>();
                }
                map = Child<FlatMapRenderer>("Political terrain");
                map.Initialize(world);
                map.GetComponent<MeshRenderer>().enabled = false;
                map.SetLayer(MapLayer.Nations);
                map.CompleteLayerWarmup();
                var nav = Child<FlatScrollNavigator>("Terrain projection");
                nav.Initialize(world, camera, map);
                nav.SetViewport(new Rect(0, 0, Width, Height));
                nav.Home(.5);
                var globe = Child<FlatGlobePresenter>("Globe terrain");
                globe.Initialize(world, camera, map, true);
                globe.PrepareScroll();
                void BindSurface()
                {
                    map.Configure(false, nav.PixelsPerTile);
                    map.Sky.Bind(map.Material,Vector3.up,false,false,false,false,false,false,false,0);
                    nav.SyncMaterials();
                    globe.TickScroll(0, 0, .5, nav.DisplaySpin, nav.Morph, false, false, false, false, Vector3.up, true);
                }
                BindSurface();
                int center = nav.Pick(camera.pixelRect.center);
                if (center < 0) throw new InvalidOperationException("No geographic tile under the globe camera.");
                int cx = center % world.Width, cy = center / world.Width;
                int Tile(int x, int y) => world.Index(FMath.Wrap(cx + x, world.Width), cy + y);
                PlanetLocation Place(int x, int y) => PlanetCoordinateSystem.FromMapUV(
                    (FMath.Wrap(cx + x, world.Width) + .5) / world.Width, (cy + y + .5) / world.Height);
                PlanetLocation At(int t) => PlanetCoordinateSystem.FromMapUV(
                    (t % world.Width + .5) / world.Width, (t / world.Width + .5) / world.Height);
                var roads = new Dictionary<int, PaintedRoad>();
                for (int grade = 1; grade <= 6; grade++)
                    for (int x = -9; x <= 9; x++)
                        roads[Tile(x, grade * 2 - 7)] = new PaintedRoad { grade = Math.Min(5, grade), silk = grade == 6 };
                RoadPaintSystem.Load(roads);
                RoadNetwork.RefreshNow();
                check(RoadNetwork.RoadTileGrades.Count >= roads.Count, "camera fixture uses collected painted routes");
                overlay = new EmpireRoadOverlay(camera);
                Color32[] Shot(string filename = null)
                {
                    camera.Render();
                    RenderTexture.active = rt;
                    texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    texture.Apply(false, false);
                    if (filename != null) File.WriteAllBytes(Path.Combine(output, filename + ".png"), texture.EncodeToPNG());
                    return texture.GetPixels32();
                }
                (int pixels, int width, Color32 ink) Cross(Color32[] on, Color32[] off, PlanetLocation loc)
                {
                    if (!nav.TryProjectLocationToScreen(loc, out var p)) return default;
                    int x = Mathf.RoundToInt(p.x - .5f), y = Mathf.RoundToInt(p.y - .5f);
                    int count = 0, coreDelta = -1; Color32 ink = default;
                    for (int j = -6; j <= 6; j++)
                        for (int i = -2; i <= 2; i++)
                        {
                            int xx = x + i, yy = y + j;
                            if ((uint)xx >= Width || (uint)yy >= Height) continue;
                            int t = xx + yy * Width;
                            int delta = Math.Abs(on[t].r - off[t].r) + Math.Abs(on[t].g - off[t].g) + Math.Abs(on[t].b - off[t].b);
                            if (delta <= 12) continue;
                            if (i == 0) count++;
                            if (delta > coreDelta) { coreDelta = delta; ink = on[t]; }
                        }
                    return (coreDelta, count, ink);
                }
                void CheckZoom(string title, bool all, int firstGrade = 1, int lastGrade = 6)
                {
                    overlay.Hide();
                    var off = Shot(title + "-off");
                    int ground = 0;
                    for (int y = Height/2-24; y < Height/2+24; y++)
                        for (int x = Width/2-24; x < Width/2+24; x++)
                        {
                            var pixel = off[y * Width + x];
                            if (pixel.g >= 38 && Math.Max(pixel.r,pixel.b) >= 38) ground++;
                        }
                    check(ground >= 2000, title + " camera sees lit terrain under the overlay (" + ground + "/2304 pixels)");
                    overlay.Show(core, map, nav, all);
                    var on = Shot(title + "-on");
                    int builds = overlay.ProjectionBuilds;
                    overlay.Show(core, map, nav, all);
                    check(overlay.ProjectionBuilds == builds, title + " reuses the projected mesh for an unchanged view");
                    for (int grade = firstGrade; grade <= lastGrade; grade++)
                    {
                        var m = Cross(on, off, Place(0, grade * 2 - 7));
                        bool visible = all || grade >= 3 || nav.PixelsPerTile >= 12;
                        check(visible ? m.pixels >= 20 && m.width >= 1 && m.width <= 7 : m.width == 0,
                            title + " grade " + grade + " delta=" + m.pixels + " cross-section=" + m.width + "px");
                    }
                }
                CheckZoom("globe", false);
                nav.Wheel(-45,camera.pixelRect.center,.5);
                for (int frame = 0; frame < 120 && nav.Morph < .35f; frame++) nav.Tick(1f/60,.5);
                check(nav.IsTransitioning, "wheel passes through a partially unfolded projection");
                BindSurface();
                CheckZoom("fold", false);
                // The real unfold threshold varies with the viewport and simulation resolution.
                // Split the six parallel roads over two camera positions at this flat scale.
                float flatScale = Mathf.Max(48,nav.ReturnPixelsPerTile*1.12f);
                nav.BeginTownView(Place(0,-3),flatScale,.5); BindSurface();
                check(nav.IsFlat && Mathf.Abs(nav.PixelsPerTile-flatScale) < 1, "regional survey uses the fully unfolded terrain");
                CheckZoom("regional",true,1,3);
                nav.BeginTownView(Place(0,3),flatScale,.5); BindSurface();
                CheckZoom("regional-major",true,4,6);
                int middle = Tile(0, 1);
                map.ChangeRoadCoverage(middle, true);
                nav.BeginTownView(Place(0, 1), 96, .5); BindSurface();
                overlay.Hide();
                var empty = Shot();
                overlay.Show(core, map, nav, true);
                var covered = Shot();
                var c = Cross(covered, empty, Place(0, 1));
                check(c.width == 0, "near terrain gives the real road sole ownership");
                map.ChangeRoadCoverage(middle, false); overlay.Show(core, map, nav, true);
                var uncovered = Shot("physical-road-released");
                c = Cross(uncovered, empty, Place(0, 1));
                check(c.width >= 1 && c.width <= 7, "releasing the real road restores the cartographic centreline");
                map.SetSettlementDetail(true); overlay.Show(core, map, nav, true);
                c = Cross(Shot(), empty, Place(0, 1));
                check(c.width == 0, "entering city detail hides the political road overlay");
                overlay.Show(core,map,nav,true,true);
                c = Cross(Shot(),empty,Place(0,1));
                check(c.width >= 1 && c.width <= 7, "explicit road tool shows its editable span on natural city ground");
                map.SetSettlementDetail(false);

                void StateShot(string label, int anchor, int[] present, int[] gaps, bool folding = false)
                {
                    float targetScale = folding ? nav.ReturnPixelsPerTile*.7f : flatScale;
                    nav.BeginTownView(At(anchor),targetScale,.5); BindSurface();
                    check(folding ? nav.IsTransitioning : nav.IsFlat, label + " projection at " + nav.PixelsPerTile.ToString("F1") + " px/tile");
                    overlay.Hide(); var off = Shot(label + "-off");
                    overlay.Show(core,map,nav,true); var on = Shot(label + "-on");
                    int Signal(int tile)
                    {
                        if (!nav.TryProjectLocationToScreen(At(tile),out var p)) return -1;
                        int x = Mathf.RoundToInt(p.x-.5f), y = Mathf.RoundToInt(p.y-.5f);
                        if (x < 5 || x >= Width-5 || y < 5 || y >= Height-5) return -1;
                        int best = 0;
                        for (int j = -4; j <= 4; j++)
                            for (int i = -4; i <= 4; i++)
                            {
                                int k = (y+j)*Width+x+i;
                                best = Math.Max(best, Math.Abs(on[k].r-off[k].r) + Math.Abs(on[k].g-off[k].g) +
                                    Math.Abs(on[k].b-off[k].b));
                            }
                        return best;
                    }
                    foreach (int t in present) check(Signal(t) >= 18, label + " ink at real tile " + t + " delta=" + Signal(t));
                    foreach (int t in gaps) check(Signal(t) >= 0 && Signal(t) <= 6, label + " clear at gap " + t + " delta=" + Signal(t));
                }
                var landPlan = RoadNetwork.PlanOf((start.Key,end.Key));
                var maritime = RoadNetwork.SeaLanes.Values.First(l => l.tiles.Count >= 3);
                var work = landPlan.tiles.Where(RoadNetwork.BuildingTileIds.Contains).ToList();
                var trails = landPlan.tiles.Where(t => WildernessSystem.IsWild(core.CellAt(t)) &&
                    RoadNetwork.TrailTileIds.Contains(t) && !work.Contains(t)).ToList();
                int trail = trails[trails.Count/2];
                int trailGap = landPlan.tiles.Where(t => WildernessSystem.IsWild(core.CellAt(t)) &&
                    !RoadNetwork.TrailTileIds.Contains(t) && !work.Contains(t)).OrderBy(t => Math.Abs(t-trail)).First();
                StateShot("construction",work[work.Count/2],new[]{work[work.Count/2]},Array.Empty<int>());
                StateShot("wild-trail",trail,new[]{trail},new[]{trailGap});
                int lane = maritime.tiles[maritime.tiles.Count/2];
                int laneGap = maritime.zones.Where(t => !RoadNetwork.LaneTileIds.Contains(t))
                    .OrderBy(t => Land.SquaredDist(core.CellAt(t),core.CellAt(lane))).First();
                StateShot("sea-lane",lane,new[]{lane},new[]{laneGap});

                int sw = Tile(-20,0), ne = Tile(-19,1);
                roads[sw] = new PaintedRoad { grade=2 }; roads[ne] = new PaintedRoad { grade=2 };
                RoadPaintSystem.Load(roads);
                RoadNetwork.RefreshNow();
                var diagonal = new[] {Tile(-19,0),Tile(-20,1)};
                int elbow = diagonal.Single(t => RoadNetwork.RoadTileGrades.ContainsKey(t) && !RoadPaintSystem.Tiles.ContainsKey(t));
                StateShot("diagonal",sw,new[]{sw,ne},new[]{elbow});
                map.ChangeRoadCoverage(sw,true); map.ChangeRoadCoverage(ne,true);
                StateShot("diagonal-mesh-ownership",sw,Array.Empty<int>(),new[]{sw,ne,elbow},true);

                // Two adjacent caravan tracks have no crossing between their centres.
                byte eastWest = (byte)(SilkRoadSystem.EdgeBit(-1,0) | SilkRoadSystem.EdgeBit(1,0));
                for (int x = -31; x <= -29; x++) for (int y = 0; y <= 1; y++)
                    roads[Tile(x,y)] = new PaintedRoad { grade=1, silk=true, silkEdges=eastWest };
                RoadPaintSystem.Load(roads);
                RoadNetwork.RefreshNow();
                nav.BeginTownView(Place(-30,0), flatScale, .5); BindSurface();
                overlay.Hide(); var noSilk = Shot();
                overlay.Show(core,map,nav,true); var twoTracks = Shot("parallel-silk-tracks");
                var between = PlanetCoordinateSystem.FromMapUV((FMath.Wrap(cx-30,world.Width)+.5)/world.Width, (cy+1.0)/world.Height);
                check(Cross(twoTracks,noSilk,Place(-30,0)).width > 0 && Cross(twoTracks,noSilk,Place(-30,1)).width > 0,
                    "both adjacent historical tracks are visible");
                check(nav.TryProjectLocationToScreen(between,out _) && Cross(twoTracks,noSilk,between).width == 0,
                    "neighbouring historical tracks have no spurious cross-street");
            }
            finally
            {
                overlay?.Dispose();
                if (map) map.ReleaseRenderJobs();
                camera.targetTexture = null; RenderTexture.active = oldTarget;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
#endif
