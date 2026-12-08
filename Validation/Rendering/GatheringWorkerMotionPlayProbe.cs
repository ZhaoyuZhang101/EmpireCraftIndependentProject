// Copy to Assets/Editor in an isolated project. Run GatheringWorkerMotionPlayProbe.Run
// with -batchmode -force-d3d11 -crewReport <file>.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Flat;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

[InitializeOnLoad]
public static class GatheringWorkerMotionPlayProbe
{
    const string Key = "Orbis.GatheringWorkerMotionProbe";
    const double SecondsPerDay = FlatSolarClock.SecondsPerDayAtNormalSpeed;
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static string Path => SessionState.GetString(Key, "");
    static string error;
    static GatheringWorkerMotionPlayProbe()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && Path.Length > 0) _ = Verify();
        };
    }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use an isolated batch editor");
        var args = Environment.GetCommandLineArgs();
        string file = args[Array.IndexOf(args, "-crewReport") + 1];
        File.WriteAllText(file, "");
        SessionState.SetString(Key, file);
        EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
        PlayModeWindow.SetCustomRenderingResolution(1600, 900, "Outdoor work");
        EditorApplication.EnterPlaymode();
    }
    static void Log(string text) => File.AppendAllText(Path, text + Environment.NewLine);
    static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static async Task Until(Func<bool> ready, string state, int timeout = 90)
    {
        double end = EditorApplication.timeSinceStartup + timeout;
        while (!ready())
        {
            Check(error == null, error);
            Check(EditorApplication.timeSinceStartup < end, "Timeout waiting for " + state);
            await Awaitable.NextFrameAsync();
        }
    }
    static void OnError(string msg, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception) error ??= msg + "\n" + stack;
    }
    static async Task Verify()
    {
        int exit = 1;
        Application.logMessageReceived += OnError;
        try
        {
            FlatWorldApp app = null;
            TownCivilizationDemo towns = null;
            await Until(() => (app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && app.World != null && !app.Busy &&
                (towns = app.GetComponentInChildren<TownCivilizationDemo>()) && EmpireCoreDriver.Instance?.Runner?.World.Map == app.World,
                "generated campaign", 240);
            var runner = EmpireCoreDriver.Instance.Runner;
            var world = runner.World;
            var nav = app.Navigation;
            var map = app.GetComponentInChildren<FlatMapRenderer>();
            var pause = typeof(FlatWorldApp).GetField("paused", Private);
            pause.SetValue(app, true);
            typeof(FlatWorldApp).GetField("speed", Private).SetValue(app, 1f);
            app.GetComponentInChildren<UIDocument>().rootVisualElement.Q<DropdownField>("layer").index = (int)MapLayer.Natural;
            map.CompleteLayerWarmup();
            var samples = new List<GatheringWorkerView>();
            var stores = FlatHarvestResources.Of(app.World);
            City city = null;
            GatheringTrip trip = null;
            int id = -1;
            double Day() => runner.MapMonth(app.CalendarDay) * EmpireRunner.DaysPerMonth;
            CityGatheringSites.AdvanceWorld(world, Day());
            foreach (var c in world.Cities)
            {
                CityGatheringSites.CollectWorkers(c, Day(), samples);
                if (!SettlementGround.TryFooting(app.World, c.Tile, false, out var site)) continue;
                foreach (var w in samples)
                {
                    if (w.Kind != CityWorkKind.Wood || w.Phase != WorkPhase.Outbound) continue;
                    double east = PlanetCoordinateSystem.NearestOffset(w.SourceLongitude - w.HomeLongitude, 2*Math.PI) * Math.Cos(w.Latitude);
                    double north = w.SourceLatitude - w.HomeLatitude;
                    double metres = Math.Sqrt(east*east+north*north)/site.Scale;
                    if (metres < 10 || metres > 32 || stores.GatheringTrips[w.Id].Road.Length != 0) continue;
                    city = c; id = w.Id; trip = stores.GatheringTrips[id]; break;
                }
                if (city != null) break;
            }
            Check(city != null, "Need an empty-handed logging crew within one camera view of its tree");
            var home = new PlanetLocation(trip.HomeLon, trip.HomeLat);
            var tree = new PlanetLocation(trip.SourceLon, trip.SourceLat);
            // Keep the entire leg in view with a stationary camera, including the work face of the tree.
            double eastToTree = PlanetCoordinateSystem.NearestOffset(tree.Longitude - home.Longitude, 2*Math.PI);
            var centre = new PlanetLocation(home.Longitude + eastToTree*.5,(home.Latitude+tree.Latitude)*.5);
            nav.BeginTownView(centre, 1000f, app.CalendarDay);
            Transform root = null;
            await Until(() => (root = towns.transform.Find($"城外作业队/作业队 {id}")) && root.gameObject.activeInHierarchy, "visible actor");
            var person = root.GetComponentInChildren<HanTownVillager>();
            var motion = typeof(HanTownVillager).GetField("motion", Private);
            string Pose() => motion.GetValue(person).ToString();
            GatheringWorkerView Sample() { CityGatheringSites.CollectWorkers(city, Day(), samples); return samples.FirstOrDefault(x => x.Id == id); }
            Vector3 Feet()
            {
                Check(nav.TryTownSurface(home, out var ground, out var axes), "warehouse ground");
                return Quaternion.Inverse(axes) * (root.position - ground) / root.localScale.x;
            }
            Log($"Unity {Application.unityVersion} / {SystemInfo.graphicsDeviceType} / {city.Name}, wood crew {id}");
            var origin = Feet(); double from = Day();
            pause.SetValue(app, false);
            await Until(() => (Day() - from)*SecondsPerDay >= 2, "two seconds at game speed 1");
            double seconds = (Day()-from)*SecondsPerDay;
            float moved = (Feet()-origin).magnitude;
            Log($"Outbound: {moved:F2} model metres in {seconds:F2} seconds, pose {Pose()}");
            Check(moved / seconds > 1 && moved / seconds < 2 && Sample().Phase == WorkPhase.Outbound && Pose() == "Walk", "Walk cycle must move the rendered worker at walking speed");
            pause.SetValue(app, true);
            await Until(() => Pose() == "Idle", "paused walker");
            var stopped = Feet();
            for (int i=0;i<12;i++) await Awaitable.NextFrameAsync();
            Check((Feet()-stopped).magnitude < .025f && Pose() == "Idle", "paused worker moved");
            pause.SetValue(app, false);
            await Until(() => Sample().Phase == WorkPhase.Working && Pose() == "Work", "walk to tree and start work", 65);
            Check(nav.TryTownSurface(tree,out var trunk,out _), "tree ground");
            var reach = root.InverseTransformPoint(trunk);
            Check(Math.Abs(reach.x)<.3f && reach.z>.55f && reach.z<1.6f, "work pose must face the tree at arm's reach");
            Log($"Arrived and working after {(Day()-from)*SecondsPerDay:F1} game seconds, trunk {reach.z:F2} m ahead");
            // Skip the work shift, then run the last part of the actual haul at normal speed.
            pause.SetValue(app,true);
            double delivery = Math.Ceiling(trip.ReturnDay);
            app.World.Day += delivery - 3d/SecondsPerDay - Day();
            var bundle = root.Find("TimberLoad");
            await Until(() => {
                var job = Sample();
                return job.Phase == WorkPhase.Returning && job.Cargo.Wood > 0 && bundle && bundle.gameObject.activeInHierarchy &&
                    nav.TryTownSurface(new PlanetLocation(job.Longitude,job.Latitude),out var ground,out _) &&
                    (root.position-ground).magnitude < root.localScale.x*.12f;
            }, "loaded model on the return route");
            int cargo = Sample().Cargo.Wood;
            long receipts = stores.CityStock(city.Id).TotalWoodHarvested;
            var before = Feet(); from = Day(); pause.SetValue(app,false);
            await Until(() => (Day()-from)*SecondsPerDay >= 1.5, "normal-speed return");
            float carried = (Feet()-before).magnitude;
            double haulSpeed = carried / ((Day()-from)*SecondsPerDay);
            Check(haulSpeed > .8 && haulSpeed < 1.6 && Pose()=="Walk" && stores.CityStock(city.Id).TotalWoodHarvested==receipts,
                $"cargo must move with its carrier at loaded walking speed before deposit ({haulSpeed:F2} m/s)");
            await Until(() => Day()>=delivery && stores.CityStock(city.Id).TotalWoodHarvested>receipts, "warehouse delivery");
            Check(stores.CityStock(city.Id).TotalWoodHarvested==receipts+cargo, "warehouse must credit exactly the carried load");
            Check(error==null,error);
            Log($"PASS paused/resumed, worked, carried {cargo} wood {carried:F2} m in 1.5 seconds, deposited once");
            exit=0;
        }
        catch(Exception e) { Log(e.ToString()); }
        finally { Application.logMessageReceived -= OnError; SessionState.EraseString(Key); EditorApplication.Exit(exit); }
    }
}
