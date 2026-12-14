// Copy this file to Assets/ORBIS/Runtime/FlatWorld/CityView in a disposable project.
// -batchmode -force-d3d11 -executeMethod Orbis.Flat.LivingCityPlayProbe.Run -cityMode Baseline -cityReport <dir>
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    [InitializeOnLoad]
    public static class LivingCityPlayProbe
    {
        const string Key = "Orbis.LivingCityProbe.";
        static string Folder => SessionState.GetString(Key + "out", "");
        static string Mode => SessionState.GetString(Key + "mode", "");
        static string error;
        static Camera cam;
        static FlatWorldApp app;
        static FlatScrollNavigator nav;
        static TownCivilizationDemo demo;
        static TownSite site;
        static void Report(string s) => File.AppendAllText(Path.Combine(Folder, "report.txt"), s + "\n");
        static LivingCityPlayProbe()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && Folder.Length > 0) _ = Observe();
            };
        }
        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use an isolated test project.");
            var args = Environment.GetCommandLineArgs();
            var dest = args[Array.IndexOf(args, "-cityReport") + 1];
            Directory.CreateDirectory(dest);
            SessionState.SetString(Key+"out", dest);
            SessionState.SetString(Key+"mode", args[Array.IndexOf(args, "-cityMode") + 1]);
            File.WriteAllText(Path.Combine(dest, "report.txt"), "Play probe " + Mode + "\n");
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            PlayModeWindow.SetCustomRenderingResolution(1600, 900, "Living city");
            EditorApplication.EnterPlaymode();
        }
        static void OnLog(string s, string trace, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) error ??= s + "\n" + trace;
        }
        static void Check(bool ok, string why)
        {
            if (!ok || error != null) throw new InvalidOperationException(error ?? why);
        }
        static async Task Wait(Func<bool> ok, string phase, int timeout = 160)
        {
            double end = EditorApplication.timeSinceStartup + timeout;
            while (!ok())
            {
                Check(EditorApplication.timeSinceStartup < end, "Timeout " + phase);
                await Awaitable.NextFrameAsync();
            }
        }
        static async Task Frames(int n)
        {
            while (n-- > 0) { Check(true, "frame"); await Awaitable.NextFrameAsync(); }
        }
        static void Shot(string name)
        {
            int w = cam.pixelWidth, h = cam.pixelHeight;
            var old = cam.targetTexture;
            var active = RenderTexture.active;
            var output = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(w,h,TextureFormat.RGB24,false,false);
            try
            {
                cam.targetTexture = output;
                cam.Render();
                RenderTexture.active = output;
                pixels.ReadPixels(new Rect(0,0,w,h),0,0);
                pixels.Apply(false);
                File.WriteAllBytes(Path.Combine(Folder, name + ".png"), pixels.EncodeToPNG());
                Report($"{name} {w}x{h} ppt={nav.PixelsPerTile:F1} ppm={CityMapLayer.PixelsPerMetre(nav,site,Mathf.PI*2/app.World.Width):F3} era={demo.CityMaps?.ShownEra(site.Key)}");
            }
            finally
            {
                cam.targetTexture = old;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(output);
                UnityEngine.Object.Destroy(pixels);
            }
        }
        static async Task Observe()
        {
            int code = 1;
            Application.logMessageReceived += OnLog;
            try
            {
                Report($"{Application.unityVersion} {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
                await Wait(() => (app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && app.World != null && !app.Busy
                    && (demo = UnityEngine.Object.FindFirstObjectByType<TownCivilizationDemo>()) && demo.DemonstrationSite != null, "world", 420);
                nav = app.Navigation;
                cam = Camera.main;
                site = demo.DemonstrationSite;
                Report($"world={app.World.Width}, site={site.Name}/{site.Key} family={site.ArchitectureFamily} population={site.Population} live={CityViewBuilder.EraOf(site)} scale={site.Scale}");
                var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
                root.Q<DropdownField>("layer").index = (int)MapLayer.Natural;
                var grid = root.Q<Toggle>("grid");
                if (grid != null) grid.value = false;
                var contours = root.Q<Toggle>("contours");
                if (contours != null) contours.value = false;
                app.GetComponentInChildren<FlatMapRenderer>().CompleteLayerWarmup();
                CityMapLayer.PreviewEra = 2;
                nav.BeginTownView(site.Location, 1050, app.CalendarDay);
                await Wait(() => demo.CityMaps != null && demo.CityMaps.HasNear(site.Key) && !nav.UsingShaderPreview, "first plan");
                await Frames(12);
                var plan = demo.CityMaps.StreetPlan(site.Key);
                Check(plan?.City != null && plan.Layout != null, "No committed layout at near zoom");
                Report($"plan {plan.Era}, {plan.City.Graph.Nodes.Count} nodes, {plan.City.Graph.Edges.Count(e=>e.Alive)} roads, " +
                    $"{plan.Layout.Lots.Sum(l=>l.Buildings.Count)} lots, {plan.City.Walls.Count(w=>!w.Demolished)} walls, {plan.City.Walls.Sum(w=>w.Gates.Count)} gates.");
                Shot("overview");
                nav.BeginTownView(site.Location, 2000, app.CalendarDay);
                await Frames(16);
                Shot("map");
                Check(ReferenceEquals(plan, demo.CityMaps.StreetPlan(site.Key)), "Zoom rebuilt the city");
                if (Mode != "Baseline")
                {
                    float ppt = 1f / CityMapLayer.PixelsPerMetre(nav,site,Mathf.PI*2/app.World.Width) * nav.PixelsPerTile;
                    foreach (float resolution in new[]{1.15f, 4.5f, 11f})
                    {
                        nav.BeginTownView(site.Location, ppt*resolution, app.CalendarDay);
                        await Wait(()=>demo.InStreets && demo.Streets.HousesDrawn>0,"street view");
                        await Frames(24);
                        var layer = demo.Streets;
                        var frame = layer.Frame;
                        Check(layer.Paved,"missing road mesh");
                        float angle = Mathf.PI*2/app.World.Width;
                        float height = nav.StreetModelScale(site.Scale, angle) / angle * nav.CityMetresPerTile;
                        Check(Mathf.Abs(height-1) < .001f, "a road person and a city person use different metres");
                        var test = new Vector3(23,0,18);
                        Check((frame.Ground(frame.Screen(test))-test).magnitude < .02f, "street pick projection");
                        Check(ReferenceEquals(layer.Plan,plan), "lost published plan");
                        Check(Mathf.Abs(frame.PixelsPerMetre-resolution) < .02, "zoom clamp");
                        Report($"models={layer.HousesDrawn}, batches={layer.Batches}, opacity={demo.InStreets}");
                        Shot("street-"+Mathf.RoundToInt(resolution*10));
                    }
                    nav.BeginTownView(site.Location, 440, app.CalendarDay);
                    await Frames(12);
                    Check(!demo.InStreets && demo.Streets.HousesDrawn==0,"still rendering residents offscreen");
                    Shot("return");
                }
                Check(true,"render");
                Report("PASS");
                code = 0;
            }
            catch (Exception e) { Report("FAIL " + e); }
            finally
            {
                CityMapLayer.PreviewEra = -1;
                CityMapLayer.PreviewSiege = null;
                Application.logMessageReceived -= OnLog;
                SessionState.EraseString(Key + "out");
                SessionState.EraseString(Key + "mode");
                EditorApplication.Exit(code);
            }
        }
    }
}
#endif
