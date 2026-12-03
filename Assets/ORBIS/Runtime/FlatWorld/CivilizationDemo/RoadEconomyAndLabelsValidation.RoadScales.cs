#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Orbis.Flat
{
    public static partial class RoadEconomyAndLabelsValidation
    {
        const string ScaleFlag = "ORBIS.RoadScaleScreens";
        const int ShotW = 864, ShotH = 192;

        [InitializeOnLoadMethod]
        static void ResumeRoadScalePlay()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(ScaleFlag, "")))
                EditorApplication.update += FinishRoadScalePlay;
        }

        public static void RunRoadScalePlay()
        {
            SessionState.SetString(ScaleFlag, Arg("-ecRoadOut") ?? Path.GetFullPath("ValidationOutput/RoadScales"));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.update += FinishRoadScalePlay;
            EditorApplication.EnterPlaymode();
        }

        static async void FinishRoadScalePlay()
        {
            if (!Application.isPlaying || Time.frameCount < 4) return;
            string output = SessionState.GetString(ScaleFlag, "");
            EditorApplication.update -= FinishRoadScalePlay;
            SessionState.EraseString(ScaleFlag);
            if (string.IsNullOrEmpty(output)) return;
            int code = 2;
            try { code = await CaptureRoadScales(output); }
            catch (Exception e) { Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "exception.txt"), e.ToString()); Debug.LogException(e); }
            EditorApplication.Exit(code);
        }

        // Callable in an already open Editor. All objects and the camera use a separate layer.
        public static async Task<int> CaptureRoadScales(string output)
        {
            Directory.CreateDirectory(output);
            var results = new List<string>();
            int errors = 0;
            void AssertRoad(bool ok, string reason)
            {
                results.Add((ok ? "PASS " : "FAIL ") + reason);
                if (!ok) errors++;
            }
            var world = new WorldData(512, 256, "road camera diagram", TerrainPreset.Continents);
            int cx = world.Width / 2, cy = world.Height / 2;
            for (int t = 0; t < world.Count; t++)
            {
                world.Water[t] = WaterKind.Land;
                world.Elevation[t] = world.WaterLevel[t] = 100;
                world.Fertility[t] = .55f;
                world.Biomes[t] = Biome.Grassland;
                world.Climates[t] = Koppen.Cfb;
                world.DrainOrder[t] = t;
            }
            // A lake demands a real turn from the settlement road planner.
            world.Water[world.Index(cx, cy)] = WaterKind.Lake;
            int handX = cx + 22, handY = cy;
            for (int i = -4; i <= 0; i++) world.Buildings[world.Index(handX + i, handY)] = Structure.Road;
            for (int i = 1; i <= 3; i++) world.Buildings[world.Index(handX, handY + i)] = Structure.Road;
            int bridge = world.Index(handX - 2, handY);
            world.Buildings[bridge] = Structure.Bridge;
            world.Water[bridge] = WaterKind.River;

            var root = new GameObject("Survey of road rendering") { hideFlags = HideFlags.DontSave };
            var preview = !Application.isPlaying ? EditorSceneManager.NewPreviewScene() : default;
            if (preview.IsValid()) SceneManager.MoveGameObjectToScene(root, preview);
            var cam = new GameObject("Road survey camera").AddComponent<Camera>();
            cam.transform.SetParent(root.transform, false);
            if (preview.IsValid()) cam.scene = preview;
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 1 << 29;
            var rt = RenderTexture.GetTemporary(ShotW, ShotH, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var previousRT = RenderTexture.active;
            var map = root.AddComponent<FlatMapRenderer>();
            TownRoadNetwork network = null;
            TownAstarNavigation pathfinder = null;
            TownMapRoad road = null;
            try
            {
                map.Initialize(world);
                var nav = root.AddComponent<FlatScrollNavigator>();
                nav.Initialize(world, cam, map);
                nav.SetViewport(new Rect(0, 0, ShotW, ShotH));
                PlanetLocation Geo(double x, double y) => PlanetCoordinateSystem.FromMapUV(x/world.Width, y/world.Height);
                PlanetLocation Center(int tile) => Geo(tile % world.Width + .5, tile / world.Width + .5);
                int start = world.Index(cx - 7, cy), end = world.Index(cx + 6, cy + 1);
                int[] tiles;
                RoadConstructionProject project;
                if (Application.isPlaying)
                {
                    TownSite Site(int key, int tile)
                    {
                        if (!SettlementGround.TryFooting(world, tile, false, out var footing))
                            throw new InvalidOperationException("Road test settlement has no footing");
                        return new TownSite(key, tile, key.ToString(), "Test", false, 1, footing);
                    }
                    pathfinder = new TownAstarNavigation(root.transform);
                    network = new TownRoadNetwork(root.transform, world, pathfinder, map);
                    var first = Site(1, start);
                    network.Discover(first, new List<TownSite> { first, Site(2, end) });
                    var link = network.Links.Single();
                    road = link.Road; project = link.Construction; tiles = project.Tiles;
                    results.Add("route=TownRoadNetwork.Discover, production A* and gate geometry");
                }
                else
                {
                    if (!OverlandRoadPlanner.TryFindPath(world, start, end, 18, out tiles))
                        throw new InvalidOperationException("No road around test lake");
                    road = new TownMapRoad(root.transform, world, Array.ConvertAll(tiles, Center),
                        2*Mathf.PI/world.Width, map, tiles);
                    project = RoadConstructionProject.Create(1, world, 1, 2, "A", "B", "Test", "", tiles);
                    results.Add("route=OverlandRoadPlanner, editor reference");
                }
                foreach (var item in root.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = 29;
                // Inspect only the geographic terrain and road, independent of worker animation.
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                    if (renderer.sharedMaterial && renderer.sharedMaterial.shader.name != "ORBIS/FlatWorld/TownMapRoad" &&
                        renderer.sharedMaterial.shader != nav.SurfaceMaterial.shader) renderer.enabled = false;
                var roadRenderer = root.GetComponentsInChildren<MeshRenderer>(true).Single(r =>
                    r.sharedMaterial && r.sharedMaterial.shader.name == "ORBIS/FlatWorld/TownMapRoad");
                async Task View(PlanetLocation place, float scale)
                {
                    map.Configure(false, scale);
                    nav.BeginTownView(place, scale, .5);
                    nav.SyncMaterials();
                    var ground = nav.SurfaceMaterial;
                    int pass = ground.FindPass("SCROLL_SURFACE");
                    if (pass < 0) throw new InvalidOperationException("Missing terrain colour pass");
                    // A queued Editor variant is published between frames. Waiting in the same
                    // update would capture the temporary preview even if compilation succeeded.
                    double deadline = EditorApplication.timeSinceStartup + 180;
                    while (nav.UsingShaderPreview && EditorApplication.timeSinceStartup < deadline)
                    {
                        if (ShaderUtil.ShaderHasError(ground.shader))
                            throw new InvalidOperationException(string.Join("\n", ShaderUtil.GetShaderMessages(ground.shader).Select(m => m.message)));
                        await Awaitable.NextFrameAsync();
                        nav.SyncMaterials();
                    }
                    if (nav.UsingShaderPreview || !ShaderUtil.IsPassCompiled(ground, pass) || ground.GetFloat("_Natural") < .5f)
                        throw new InvalidOperationException($"Road test needs detailed natural terrain, preview={nav.UsingShaderPreview}, natural={ground.GetFloat("_Natural")}, compiled={ShaderUtil.IsPassCompiled(ground,pass)}");
                    if (!nav.IsFlat || Mathf.Abs(nav.PixelsPerTile - scale) > 1)
                        throw new InvalidOperationException($"Requested unfolded {scale} px/tile, obtained {nav.PixelsPerTile} at morph {nav.Morph}");
                }
                byte Code(int tile) => map.InfoTexture.GetPixelData<Color32>(0)[tile].b;
                void Refresh() { road.Refresh(nav); map.FlushRoadSymbols(); }
                const byte projected = FlatMapRenderer.ProjectedRoadCode;
                await View(Center(tiles[tiles.Length/2]), 64);
                results.Add("Detailed natural terrain pass compiled and bound on " + SystemInfo.graphicsDeviceType);
                while (!project.Completed && project.Progress < .45f) project.Tick(world, .4f);
                road.SetBuildProgress(project.Progress); map.Flush(); map.CompleteLayerWarmup(); Refresh();
                AssertRoad(tiles.Skip(1).Take(tiles.Length/4).Any(t => Code(t) == projected) &&
                    tiles.Skip(tiles.Length*3/4).All(t => world.Buildings[t] == Structure.None && Code(t) == 0),
                    $"workers at {project.Progress:P0}: built span is covered, remaining ground is unmarked");
                while (!project.Completed) project.Tick(world, 2);
                road.SetBuildProgress(1); map.Flush(); map.CompleteLayerWarmup();
                int straight = -1;
                for (int i = 2; i < tiles.Length - 2; i++)
                    if (tiles[i-1]/world.Width == tiles[i]/world.Width && tiles[i+1]/world.Width == tiles[i]/world.Width)
                    { straight = tiles[i]; break; }
                if (straight < 0) throw new InvalidOperationException("Missing interior horizontal road segment");
                int bend = Enumerable.Range(1, tiles.Length - 2)
                    .Where(i => tiles[i-1] % world.Width != tiles[i+1] % world.Width &&
                                tiles[i-1] / world.Width != tiles[i+1] / world.Width)
                    .Select(i => tiles[i]).OrderBy(t => Math.Abs(t % world.Width - cx) + Math.Abs(t / world.Width - cy)).First();

                var texture = new Texture2D(ShotW, ShotH, TextureFormat.RGBA32, false);
                Color32[] Shot(string filename = null)
                {
                    cam.Render();
                    RenderTexture.active = rt;
                    texture.ReadPixels(new Rect(0, 0, ShotW, ShotH), 0, 0);
                    texture.Apply(false, false);
                    if (filename != null) File.WriteAllBytes(Path.Combine(output, filename + ".png"), texture.EncodeToPNG());
                    return texture.GetPixels32();
                }
                void Ink(Color32[] colours) { map.InfoTexture.SetPixels32(colours); map.InfoTexture.Apply(false, false); }
                Color32[] Without(Color32[] source)
                {
                    var result = (Color32[])source.Clone();
                    for (int i = 0; i < result.Length; i++)
                        if (world.Buildings[i] == Structure.Road || world.Buildings[i] == Structure.Bridge) result[i].b = 0;
                    return result;
                }
                Vector2 Point(double x, double y)
                {
                    if (!nav.TryTownSurface(Geo(x, y), out var ground, out _)) throw new InvalidOperationException("Road sample is off the chart");
                    return cam.WorldToScreenPoint(ground);
                }
                int PixelDelta(Color32[] a, Color32[] b, Vector2 p)
                {
                    int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
                    if ((uint)x >= ShotW || (uint)y >= ShotH) return 0;
                    var u = a[y*ShotW+x]; var v = b[y*ShotW+x];
                    return Math.Abs(u.r-v.r)+Math.Abs(u.g-v.g)+Math.Abs(u.b-v.b);
                }
                bool Visible(Color32[] a, Color32[] b, Vector2 p) => PixelDelta(a,b,p)>10;
                bool NearInk(Color32[] a, Color32[] b, Vector2 p)
                {
                    for (int y=-1; y<=1; y++) for(int x=-1; x<=1; x++)
                        if (Visible(a,b,p + new Vector2(x,y))) return true;
                    return false;
                }
                (int Hits,int MaxWidth) MeasureHorizontal(Color32[] a, Color32[] b, double x, double y, int scale)
                {
                    int hits=0, widest=0;
                    var normal=(Point(x,y+.20)-Point(x,y-.20)).normalized;
                    for (int i=-4; i<=4; i++)
                    {
                        var p = Point(x+.085*i,y);
                        if (NearInk(a,b,p)) hits++;
                        int width=0, reach=Mathf.CeilToInt(scale*.36f);
                        for (int k=-reach; k<=reach; k++) if (Visible(a,b,p+normal*k)) width++;
                        widest=Math.Max(widest,width);
                    }
                    return (hits,widest);
                }
                int DifferenceCount(Color32[] a, Color32[] b)
                {
                    int count=0;
                    for (int i=0;i<a.Length;i++)
                        if(Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b)>10) count++;
                    return count;
                }
                try
                {
                    int visit=0;
                    Color32[] firstPhysical=null, firstPainted=null, firstBend=null;
                    foreach (int scale in new[] {48, 72, 160, 48})
                    {
                        string tag = (++visit).ToString("D2")+"-"+scale;
                        await View(Center(straight), scale); Refresh();
                        var actual=Shot("built-"+tag);
                        var saved=map.InfoTexture.GetPixels32(); Ink(Without(saved));
                        var onlyMesh=Shot(); roadRenderer.enabled=false; var bare=Shot(); roadRenderer.enabled=true; Ink(saved);
                        var physical=MeasureHorizontal(onlyMesh,bare,straight%world.Width+.5,straight/world.Width+.5,scale);
                        int signal=DifferenceCount(onlyMesh,bare), residue=DifferenceCount(actual,onlyMesh);
                        AssertRoad(Code(straight)==projected && physical.Hits>=8 && physical.MaxWidth<=scale*.11+3 &&
                            signal>25 && residue<=Math.Max(6,signal*.025),
                            $"built {tag}: code={Code(straight)}, centerline={physical.Hits}/9, width={physical.MaxWidth}px, mesh pixels={signal}, duplicate pixels={residue}");
                        road.Refresh(null); map.FlushRoadSymbols();
                        var released = Shot("released-"+tag);
                        var releasedLine = MeasureHorizontal(released,bare,straight%world.Width+.5,straight/world.Width+.5,scale);
                        AssertRoad(Code(straight)==(byte)Structure.Road && releasedLine.Hits>=8 && releasedLine.MaxWidth<=scale*.085+2,
                            $"hiding the owner at {scale} restores the drawn fallback, centerline={releasedLine.Hits}/9, width={releasedLine.MaxWidth}px");
                        await View(Center(bend), scale); Refresh();
                        var curved = Shot("bend-" + tag);
                        roadRenderer.enabled = false;
                        var curveGround = Shot();
                        roadRenderer.enabled = true;
                        int hits = 0, sampled = 0;
                        for (int i = 0; i <= 512; i++)
                        {
                            var at = road.At(i / 512f);
                            double x = PlanetCoordinateSystem.MapU(at) * world.Width, y = PlanetCoordinateSystem.MapV(at) * world.Height;
                            if (Math.Abs(x - (bend % world.Width + .5)) > .55 || Math.Abs(y - (bend / world.Width + .5)) > .55) continue;
                            sampled++;
                            if (NearInk(curved, curveGround, Point(x, y))) hits++;
                        }
                        AssertRoad(sampled > 5 && hits >= sampled * .92, $"built bend {tag}: road visible at {hits}/{sampled} traffic path positions");
                        road.Refresh(null); map.FlushRoadSymbols();
                        await View(Geo(handX+.5, handY+.5+.28/scale), scale);
                        var painted=Shot("painted-"+tag);
                        saved=map.InfoTexture.GetPixels32(); Ink(Without(saved)); var baseMap=Shot(); Ink(saved);
                        var line=MeasureHorizontal(painted,baseMap,handX-.5,handY+.5,scale);
                        var span=MeasureHorizontal(painted,baseMap,handX-1.5,handY+.5,scale);
                        bool west=NearInk(painted,baseMap,Point(handX+.17,handY+.5));
                        bool north=NearInk(painted,baseMap,Point(handX+.5,handY+.83));
                        int arcHits=0;
                        for(int i=0;i<=8;i++)
                        {
                            double t=i*Math.PI/16;
                            if(NearInk(painted,baseMap,Point(handX+.18+.32*Math.Cos(t),handY+.82-.32*Math.Sin(t)))) arcHits++;
                        }
                        bool cornerClear=!NearInk(painted,baseMap,Point(handX+.5,handY+.5));
                        bool transverse=!NearInk(painted,baseMap,Point(handX-.5,handY+.78));
                        AssertRoad(line.Hits>=8 && line.MaxWidth<=scale*.085+2 && transverse && west && north && arcHits>=8 && cornerClear,
                            $"painted {tag}: centerline={line.Hits}/9, width={line.MaxWidth}px, no perpendicular bar={transverse}, west/north/arc/inner clear={west}/{north}/{arcHits}/9/{cornerClear}");
                        // A subpixel offset exposes the antialiased edge instead of centring both pixel rows equally.
                        var profile=new int[2*Mathf.CeilToInt(scale*.1f)+5];
                        var across=(Point(handX-.5,handY+.7)-Point(handX-.5,handY+.3)).normalized;
                        for(int i=0;i<profile.Length;i++) profile[i]=PixelDelta(painted,baseMap,
                            Point(handX-.5,handY+.5)+across*(i-profile.Length/2));
                        int strongest=profile.Max();
                        AssertRoad(profile.Any(v=>v>4 && v<strongest*.83), $"antialias {tag}: cross-section={string.Join(",",profile)}");
                        AssertRoad(Code(bridge)==(byte)Structure.Bridge && span.Hits>=7 && span.MaxWidth<=scale*.16+3,
                            $"real river bridge {tag}: centerline={span.Hits}/9, width={span.MaxWidth}px, type={Code(bridge)}");
                        if(visit==1) { firstPhysical=actual; firstPainted=painted; firstBend=curved; }
                        if(visit==4) AssertRoad(DifferenceCount(firstPhysical,actual)<20 && DifferenceCount(firstPainted,painted)<20 &&
                            DifferenceCount(firstBend,curved)<20, "returning to the first zoom restores the straight, bend and hand-built road images");
                    }
                    // The map used a separate north/south symbol below the detailed terrain fade.
                    for (int distant = 18; distant <= 30; distant += 6)
                    {
                        await View(Geo(handX-.5,handY+.5+.28/distant), distant);
                        var distantRoad = Shot("distant-"+distant);
                        var symbols = map.InfoTexture.GetPixels32();
                        Ink(Without(symbols)); var ground = Shot(); Ink(symbols);
                        var line = MeasureHorizontal(distantRoad, ground, handX-.5, handY+.5, distant);
                        bool bar = NearInk(distantRoad, ground, Point(handX-.5,handY+.78));
                        AssertRoad(nav.DetailWeight < 1 && line.Hits >= 8 && line.MaxWidth <= 3 && !bar,
                            $"distant {distant} px/tile: terrain detail {nav.DetailWeight:F2}, centreline {line.Hits}/9, width {line.MaxWidth}px, perpendicular bar {bar}");
                    }
                    // Drive the same wheel spring as gameplay. Check ownership at every intermediate
                    // camera position and read back the rendered road as it crosses the old handoff.
                    await View(Center(straight), 64);
                    int crossings = 0, ownershipLosses = 0;
                    float lastScale = nav.PixelsPerTile, peakScale = lastScale;
                    foreach (int wheel in new[] { -14, 14 })
                    {
                        nav.Wheel(wheel,cam.pixelRect.center,.5);
                        for (int frame=0; frame<90; frame++)
                        {
                            nav.Tick(1f/60,.5);
                            float scale = nav.PixelsPerTile;
                            map.Configure(false,scale); nav.SyncMaterials(); Refresh();
                            peakScale = Mathf.Max(peakScale, scale);
                            if (Code(straight) != projected || !roadRenderer.enabled) ownershipLosses++;
                            if ((scale >= 96) != (lastScale >= 96))
                            {
                                crossings++;
                                var roadFrame = Shot();
                                roadRenderer.enabled = false;
                                var groundFrame = Shot();
                                roadRenderer.enabled = true;
                                var section = MeasureHorizontal(roadFrame, groundFrame,
                                    straight % world.Width + .5, straight / world.Width + .5, Mathf.CeilToInt(scale));
                                AssertRoad(section.Hits >= 8 && section.MaxWidth <= scale*.11+3,
                                    $"wheel at {scale:F2} px/tile sees the road on {section.Hits}/9 samples, width={section.MaxWidth}px");
                            }
                            lastScale = scale;
                        }
                    }
                    AssertRoad(crossings == 2 && ownershipLosses == 0 && Mathf.Abs(lastScale-64)<1,
                        $"continuous wheel 64 -> {peakScale:F2} -> {lastScale:F2}: {crossings} crossings, {ownershipLosses}/180 frames lost the built road");
                }
                finally { UnityEngine.Object.DestroyImmediate(texture); }
            }
            catch (Exception e) { errors++; results.Add("EXCEPTION " + e); throw; }
            finally
            {
                map.ReleaseRenderJobs();
                if (network != null) network.Dispose(); else road?.Dispose();
                pathfinder?.Dispose();
                cam.targetTexture=null; RenderTexture.active=previousRT; RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(root);
                if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
                results.Add("failures="+errors);
                File.WriteAllLines(Path.Combine(output,"road-scales.txt"),results);
            }
            return errors==0 ? 0 : 1;
        }
    }
}
#endif
