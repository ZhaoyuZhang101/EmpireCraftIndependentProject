#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    // Run with -batchmode -force-d3d11 -executeMethod Orbis.Flat.TownScalePlayValidation.Run.
    // A dedicated render target forces the game camera to draw in batch Play Mode.
    [InitializeOnLoad]
    public static class TownScalePlayValidation
    {
        const string Key = "Orbis.ValidateTownScale";
        const int Samples = 150;
        static string Folder => Path.GetFullPath("ValidationOutput/TownScale");
        static IEnumerator checks;
        static int lastFrame = -1, renders;
        static double deadline;
        static string phase, error;
        static Camera camera;
        static RenderTexture target;

        static TownScalePlayValidation()
        {
            if (SessionState.GetBool(Key, false)) Listen();
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use a dedicated Editor for population benchmarks.");
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, "play.txt"), "");
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/CivilizationTownDemo.unity");
            SessionState.SetBool(Key, true);
            Listen();
            EditorApplication.EnterPlaymode();
        }

        static void Listen()
        {
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            Application.logMessageReceived -= OnLog; Application.logMessageReceived += OnLog;
            Camera.onPostRender -= OnRender; Camera.onPostRender += OnRender;
            Stage("starting Play Mode");
        }

        static void OnRender(Camera rendered) { if (rendered == camera) renders++; }
        static void OnLog(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) error ??= message + "\n" + trace;
        }
        static void Report(string line) => File.AppendAllText(Path.Combine(Folder, "play.txt"), line + Environment.NewLine);
        static void Stage(string name) { phase = name; deadline = EditorApplication.timeSinceStartup + 240; Report(name); }
        static void Require(bool ok, string message) => TownDevelopmentRegression.Check(ok, message);

        static void Tick()
        {
            try
            {
                Require(error == null, error);
                Require(EditorApplication.timeSinceStartup < deadline, "Timed out during " + phase);
                if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
                lastFrame = Time.frameCount;
                checks ??= Inspect();
                if (checks.MoveNext()) return;
                Finish(0, "PASS");
            }
            catch (Exception ex) { Finish(1, "FAIL " + phase + " | " + ex); }
        }

        static void Finish(int code, string status)
        {
            Report(status); Debug.Log(status);
            EditorApplication.update -= Tick; Application.logMessageReceived -= OnLog; Camera.onPostRender -= OnRender;
            SessionState.EraseBool(Key);
            if (camera) camera.targetTexture = null;
            if (target) Object.Destroy(target);
            EditorApplication.Exit(code);
        }

        static IEnumerator Inspect()
        {
            Stage("loading the 256 Earth town scene");
            TownCivilizationDemo layer;
            do { yield return null; layer = Object.FindFirstObjectByType<TownCivilizationDemo>(); }
            while (!layer || layer.DemonstrationSite == null);
            var app = Object.FindFirstObjectByType<FlatWorldApp>();
            TownDevelopmentRegression.Run();
            TownDistrictLayoutRegression.Run();
            Report("PASS daylight, V1/V2 migration, V3 guard/upgrade saves and surveyed district routes");
            camera = Camera.main;
            target = new RenderTexture(1280, 720, 24) { name = "Town Play Mode measurement" };
            target.Create(); camera.targetTexture = target;
            var site = layer.DemonstrationSite;
            Require(!site.Village && site.City != null, "Test needs an actual founded city");
            TownDevelopmentRegression.CheckCityStyle(site);
            var town = layer.DevelopmentAt(site.Key);
            var paths = layer.ResidentNavigation;
            var nav = app.Navigation;
            Report($"{Application.unityVersion} | {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName} | {SystemInfo.processorType} | 1280x720 | Earth {app.World.Width} | {site.Name} ({site.Family})");
            Stage("advancing a never-visited city from the globe");
            Require(town.People.Length == 0 && paths.BoundTownCount == 0 && layer.DetailView == null, "Offscreen crew or A* graph exists at startup");
            float before = town.Current?.Done ?? 0;
            int completed = town.Completed, solved = paths.ResidentPathsFound;
            app.World.Day += 1;
            for (int i = 0; i < 35; i++) yield return null;
            Require(town.Completed > completed || town.Current?.Done > before, "City did not develop offscreen");
            Require(paths.ResidentPathsFound == solved && paths.BoundTownCount == 0 && town.People.Length == 0, "Offscreen AI issued a route");
            Report($"unvisited city {completed} -> {town.Completed} finished lots; resident searches 0, actors 0, district graphs 0");
            // Keep the three samples near local noon and leave all normal terrain, sky and simulation paths enabled.
            app.World.Day = Math.Ceiling(app.World.Day) + .5 - site.Location.Longitude / (2 * Math.PI);
            string originalName = null;
            using var cpu = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ORBIS.Towns.Tick", 1);
            foreach (int population in new[] { 100, 1000, 5000 })
            {
                Stage("approaching city, census " + population);
                site.City.Population = population;
                nav.BeginTownView(site.Location, 1750, app.CalendarDay);
                while (layer.DetailView?.Site.Key != site.Key || layer.DetailView.Actors == null) yield return null;
                var view = layer.DetailView;
                int count = TownSettlement.CrewSize(false, population);
                Require(town.People.Length == count && view.Actors.Length == count && paths.BoundTownCount == 1, "Render/AI budget differs from census policy");
                if (originalName == null) originalName = town.People[0].Name;
                Require(town.People[0].Name == originalName, "Resident identity changed when the city was revisited");
                for (int i = 0; i < 75; i++) yield return null;
                Stage("measuring street-level Play Mode, census " + population);
                var streetSample = Measure($"population={population} actors={count}", paths, cpu, 2);
                while (streetSample.MoveNext()) yield return null;
                if (population == 5000) Screenshot("street.png");
                nav.Focus(site.Location, app.CalendarDay);
                while (layer.DetailView != null || paths.BoundTownCount != 0) yield return null;
                yield return null;
                Require(!layer.WorksFor(site.City.Id) && town.People.Length == 0 &&
                    layer.GetComponentsInChildren<HanTownVillager>(true).Length == 0, "Far view retained workers, renderers or district graph");
                int lastPaths = paths.ResidentPathsFound;
                for (int i = 0; i < 12; i++) yield return null;
                Require(lastPaths == paths.ResidentPathsFound, "Far view ran local A*");
                Report($"population={population} regional actors=0 residentPaths=0 districtGraphs=0");
            }
            Stage("completed wall and regional presentation");
            town.StartFortifications();
            app.World.Day += 5;
            for (int i = 0; i < 45; i++) yield return null;
            Require(town.GateBuilt(3), "Wall construction stopped outside the city view");
            app.World.Day = Math.Ceiling(app.World.Day) + .36 - site.Location.Longitude / (2 * Math.PI);
            nav.BeginTownView(site.Location, 820, app.CalendarDay);
            while (layer.DetailView == null) yield return null;
            for (int i = 0; i < 18; i++) yield return null;
            var gateButton = app.GetComponentInChildren<UIDocument>().rootVisualElement.Q<Button>("townGate0");
            Require(gateButton != null && gateButton.resolvedStyle.display != DisplayStyle.None && gateButton.enabledInHierarchy, "South gate control unavailable");
            using (var submit = NavigationSubmitEvent.GetPooled()) { submit.target = gateButton; gateButton.SendEvent(submit); }
            for (int i = 0; i < 30; i++) yield return null;
            Require(town.GateClosed(0), "South gate HUD action did not close the gate");
            Screenshot("walls.png");
            Stage("changing census while a gate closes");
            var returning = CheckReturningResident(town, paths);
            while (returning.MoveNext()) yield return null;
            var context = app.GetComponentInChildren<UIDocument>().rootVisualElement.Q<Label>(className: "town-context");
            Require(context.text.Contains("人口 " + site.Population.ToString("N0")), "Town HUD omitted the city census");
            Report("PASS parked resident clears old route, returns on walkable ground and retains identity");
            Stage("upgrading an occupied city and assigning its watch");
            var guardChecks = CheckWatchAndWalls(app, layer, town);
            while (guardChecks.MoveNext()) yield return null;
            Stage("measuring a full street watch");
            foreach (var p in town.People)
            {
                var role = (TownGuardRole)(1 + p.Index % 4);
                if (p.GuardRole != role) Require(town.AssignGuard(p.Index, role), "Full watch assignment failed");
                if (p.NightShift) town.ChangeWatchShift(p.Index);
            }
            for (int tick = 0; tick < 1800 && town.People.Any(p => !p.AtPost); tick++)
            {
                paths.BeginResidentFrame(2);
                town.Tick(.05f, app.CalendarDay, 1);
            }
            Require(town.People.All(p => p.AtPost) && town.People.Select(p => p.GuardPost).Distinct().Count() == town.People.Length,
                "Full watch did not reach distinct stations");
            for (int i = 0; i < 24; i++) yield return null;
            var watchSample = Measure("population=5000 tier=3 guards=12 (three of each arm)", paths, cpu, 2);
            while (watchSample.MoveNext()) yield return null;
            Screenshot("fortified-district.png");
            int frameLimit = Application.targetFrameRate, sync = QualitySettings.vSyncCount;
            try
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                for (int i = 0; i < 24; i++) yield return null;
                var uncapped = Measure("uncapped population=5000 tier=3 guards=12", paths, cpu, 2);
                while (uncapped.MoveNext()) yield return null;
            }
            finally { Application.targetFrameRate = frameLimit; QualitySettings.vSyncCount = sync; }
            Stage("saving the live Earth world");
            layer.CaptureWork();
            var loadedWorld = FlatSave.Decode(FlatSave.Encode(app.World));
            foreach (var city in layer.Empire.Cities)
                if (city.Alive && layer.Empire.CityAt(city.Tile) == city)
                    Require(loadedWorld.TownWork.ContainsKey(city.Id), "Founded city omitted from save: " + city.Name);
            var saved = loadedWorld.TownWork[site.Key];
            var loaded = new TownSettlement(site.Name, Vector2.zero, false);
            loaded.RestoreWork(saved);
            Require(loaded.GateClosed(0) && loaded.CompletedFortificationTier == 3 && loaded.LayoutPlan == town.LayoutPlan &&
                loaded.People.Length == 0 && loaded.CaptureWork().SequenceEqual(saved),
                "Loading the game save lost the gate or the parked crew");
            Report($"world save round trip: {loadedWorld.TownWork.Count} settlements, closed south gate and resident records intact");
            Stage("all founded cities at 5000 residents on the globe");
            nav.GoGlobe(app.CalendarDay);
            var cities = layer.Empire.Cities.Where(c => c.Alive && layer.Empire.CityAt(c.Tile) == c).ToArray();
            var previousCensus = cities.Select(c => c.Population).ToArray();
            try
            {
                foreach (var city in cities) city.Population = 5000;
                while (!nav.IsGlobe || layer.DetailView != null || paths.BoundTownCount != 0) yield return null;
                for (int i = 0; i < 75; i++) yield return null;
                int lastPaths = paths.ResidentPathsFound;
                var globeSample = Measure($"globe cities={cities.Length} population={cities.Length * 5000} actors=0", paths, cpu, 0);
                while (globeSample.MoveNext()) yield return null;
                Require(cities.All(c => c.PopulationCount() == 5000 && layer.DevelopmentAt(c.Id).People.Length == 0)
                    && layer.GetComponentsInChildren<HanTownVillager>(true).Length == 0 && paths.BoundTownCount == 0
                    && paths.ResidentPathsFound == lastPaths, "Far-world census created resident work, changed population or retained district graphs");
            }
            finally
            {
                for (int i = 0; i < cities.Length; i++) cities[i].Population = previousCensus[i];
            }
            layer.Suspend();
            Require(town.People.Length == 0 && paths.BoundTownCount == 0 && !layer.WorksFor(site.City.Id), "Suspending left detailed work active");
            Stage("four-gate routing in cities and villages");
            TownFortificationRegression.Run();
            Report("PASS gate detours / full closure / reopening");
        }

        static IEnumerator Measure(string label, TownAstarNavigation paths, ProfilerRecorder cpu, int maxAllowedSearches)
        {
            int frames = renders, maxSearches = 0;
            double[] frameTimes = new double[Samples], townTimes = new double[Samples];
            double time = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < Samples; i++)
            {
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                frameTimes[i] = (now - time) * 1000; time = now;
                townTimes[i] = cpu.Valid ? cpu.LastValue / 1e6 : 0;
                maxSearches = Math.Max(maxSearches, paths.ResidentSearchesThisFrame);
            }
            double sum = 0; foreach (var ms in frameTimes) sum += ms;
            Array.Sort(frameTimes); Array.Sort(townTimes);
            Require(renders - frames >= Samples && maxSearches <= maxAllowedSearches && townTimes[Samples / 2] > 0,
                $"Missing camera frames ({renders - frames}) or profiler ({townTimes[Samples / 2]:F4}) or excess A* ({maxSearches})");
            Report($"{label} renders={renders - frames} samples={Samples} avgFPS={Samples * 1000.0 / sum:F1} frameP50ms={frameTimes[Samples / 2]:F2} frameP95ms={frameTimes[Samples * 95 / 100]:F2} townCPUp50ms={townTimes[Samples / 2]:F3} townCPUp95ms={townTimes[Samples * 95 / 100]:F3} residentAstarMax={maxSearches}");
        }

        static IEnumerator CheckReturningResident(TownSettlement town, TownAstarNavigation paths)
        {
            var city = town.Site.City;
            double population = city.Population;
            try
            {
                Require(town.People.Length == TownSettlement.MaxCrew && town.SetGateClosed(0, false), "Census gate setup");
                bool intermediate = false;
                while (!town.GatePassable(0))
                {
                    yield return null;
                    intermediate |= town.GateOpening(0) > 0 && town.GateOpening(0) < 1;
                }
                Require(intermediate, "No rendered intermediate opening frame");
                var gate = town.FortificationLayout.Sections[TownFortifications.GateSection(0)];
                var resident = town.People[town.People.Length - 1];
                resident.Position = gate.Center;
                resident.RouteGoal = gate.Center - gate.Inward * 1.6f;
                paths.BeginResidentFrame(2);
                Require(paths.TryFindLocal(town, resident.Position, resident.RouteGoal, out resident.Route), "No route through open gate");
                resident.HasGoal = true;
                city.Population = 100;
                town.RefreshCensus();
                Require(town.People.Length == 8 && town.SetGateClosed(0, true), "Parked resident blocked gate control");
                city.Population = population;
                town.RefreshCensus();
                Require(town.People[resident.Index] == resident, "Census transition replaced a returning resident");
                Require(!resident.HasGoal && resident.Route == null, "Returning resident retained a path through the closed gate");
                Require(paths.CanWorkAt(town, resident.Position, resident.Position), "Returning resident appeared inside the closed gate");
            }
            finally
            {
                city.Population = population;
                town.RefreshCensus();
            }
        }

        static void Submit(VisualElement root, string buttonName)
        {
            var button = root.Q<Button>(buttonName);
            Require(button != null && button.enabledInHierarchy && button.resolvedStyle.display != DisplayStyle.None,
                "Missing or disabled HUD action " + buttonName);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        static IEnumerator CheckWatchAndWalls(FlatWorldApp app, TownCivilizationDemo layer, TownSettlement town)
        {
            var site = town.Site;
            var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
            for (int targetTier = 2; targetTier <= 3; targetTier++)
            {
                Submit(root, "townBuildWall");
                Require(town.FortificationTargetTier == targetTier && town.CompletedFortificationTier == targetTier - 1 &&
                    town.GateClosed(0) && !town.GatePassable(0), "Upgrading removed a standing defensive circuit");
                app.World.Day += 7;
                for (int i = 0; i < 28; i++) yield return null;
                Require(town.CompletedFortificationTier == targetTier && town.GateClosed(0), "Calendar did not finish reinforcement " + targetTier);
            }
            app.World.Day = Math.Ceiling(app.World.Day) + .5 - site.Location.Longitude / (2 * Math.PI);
            for (int i = 0; i < 24; i++) yield return null;
            var view = layer.DetailView;
            var resident = town.People.FirstOrDefault(p =>
            {
                if (p.HiddenInside || p.GuardRole != TownGuardRole.Civilian) return false;
                var actor = view.Actors[p.Index];
                var pixel = camera.WorldToScreenPoint(actor.transform.TransformPoint(actor.LocalModelBounds.center));
                return camera.pixelRect.Contains(pixel) && view.Hit(camera, pixel) == p.Index && layer.Pick(pixel);
            });
            Require(resident != null, "Cannot select a rendered civilian in the district");
            string identity = resident.Name, trade = resident.Trade;
            int count = view.Actors.Length, garrison = site.City.Warriors();
            var paths = layer.ResidentNavigation;
            int solves = paths.ResidentPathsFound;
            // Exercise real research and the equipment gate in this transient batch world.
            var culture = EmpireCraft.Core.TechnologySystem.GetCultureOf(site.City.Realm);
            EmpireCraft.Core.TechnologySystem.TryYearlyScan();
            EmpireCraft.Core.TechnologySystem.ForceResearch(culture, "ironworking");
            EmpireCraft.Core.TechnologySystem.ForceResearch(culture, "gunpowder");
            Require(town.CanEquip(TownGuardRole.Cavalry) && town.CanEquip(TownGuardRole.Artillery),
                "Research did not unlock the district's cavalry or artillery for " + culture);
            for (int i = 0; i < 16; i++) yield return null;
            foreach (var role in new[] { TownGuardRole.Infantry, TownGuardRole.Archer, TownGuardRole.Cavalry, TownGuardRole.Artillery })
            {
                Submit(root, "townGuard" + role);
                if (resident.NightShift)
                {
                    for (int i = 0; i < 15; i++) yield return null;
                    Submit(root, "townGuardShift");
                }
                for (int i = 0; i < 16; i++) yield return null;
                var actor = view.Actors[resident.Index];
                Require(resident.GuardRole == role && actor.GuardRole == role && actor.gameObject.activeInHierarchy &&
                    view.Actors.Length == count && site.City.Warriors() == garrison, "Changing role created another actor, altered the garrison or failed to render " + role);
            }
            // Reach the gate via the installed point graph, including the first trip to
            // the warehouse when the selected worker was in the middle of a delivery.
            for (int tick = 0; tick < 1800 && !resident.AtPost; tick++)
            {
                paths.BeginResidentFrame(2);
                town.Tick(.05f, app.CalendarDay, 1);
                Require(paths.ResidentRequestsThisFrame <= 2, "Watch exceeded local route budget");
            }
            Require(resident.AtPost && paths.ResidentPathsFound > solves && resident.Carrying.IsEmpty, "Guard did not reach a reachable station after unloading");
            var section = town.FortificationLayout.Sections[TownFortifications.GateSection(resident.WatchGate)];
            Require(Mathf.Abs(Vector2.Dot(resident.Position - section.Center, section.Tangent)) > TownFortifications.PortalHalf,
                "A stationary guard obstructed the gate");
            for (int i = 0; i < 12; i++) yield return null;
            Screenshot("garrison.png");
            Submit(root, "townGuardShift");
            for (int tick = 0; tick < 1200 && !resident.Sleeping; tick++)
            {
                paths.BeginResidentFrame(2);
                town.Tick(.05f, app.CalendarDay, 1);
            }
            Require(resident.NightShift && resident.Sleeping, "Night guard did not go home between shifts");
            for (int tick = 0; tick < 1200 && !resident.AtPost; tick++)
            {
                paths.BeginResidentFrame(2);
                town.Tick(.05f, app.CalendarDay + .5, -1);
            }
            Require(resident.AtPost && resident.Task == TownSettlement.Activity.Guard, "Night guard did not relieve the day watch");
            Submit(root, "townGuardCivilian");
            for (int i = 0; i < 16; i++) yield return null;
            Require(resident.Name == identity && resident.Trade == trade && resident.GuardRole == TownGuardRole.Civilian &&
                view.Actors[resident.Index].GuardRole == TownGuardRole.Civilian, "Retirement replaced the citizen or left military equipment");
            Report("PASS tier 1→2→3 via HUD, previous wall and gate retained; all four arms equipped on one real citizen, stood watch outside the portal, then returned to work");
        }

        static void Screenshot(string filename)
        {
            var old = RenderTexture.active; RenderTexture.active = target;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                File.WriteAllBytes(Path.Combine(Folder, filename), pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = old; Object.Destroy(pixels); }
        }
    }
}
#endif
