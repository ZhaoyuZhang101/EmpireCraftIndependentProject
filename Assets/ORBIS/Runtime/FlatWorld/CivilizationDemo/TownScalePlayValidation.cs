#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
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
    public static partial class TownScalePlayValidation
    {
        const string Key = "Orbis.ValidateTownScale";
        const int Samples = 150;
        static readonly bool nightWatchRequested = Array.IndexOf(Environment.GetCommandLineArgs(), "-townNightWatch") >= 0;
        static string Folder => Path.GetFullPath(nightWatchRequested ? "ValidationOutput/NightWatch" :
            SessionState.GetBool(PalaceKey, false) ? "ValidationOutput/TownPalace" : "ValidationOutput/TownScale");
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
                checks ??= SessionState.GetBool(PalaceKey, false) ? InspectPalace() : Inspect();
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
            RestorePalaceCapture();
            SessionState.EraseBool(PalaceKey);
            if (camera) camera.targetTexture = null;
            if (target) Object.Destroy(target);
            EditorApplication.Exit(code);
        }

        // Install a real defensive formation in this disposable test campaign.
        // Assigning a street role must never create a soldier.
        internal static CorpsData StationInfantry(TownSite site, int count)
        {
            var world = site.City.World;
            var realm = FrontSystem.Controller(world.CellAt(site.Tile));
            var company = new CorpsData
            {
                id = world.TakeRecordId(), kingdom_id = realm.Id, home_city_id = site.City.Id,
                arm = (int)CorpsArmSystem.Arm.Infantry, task = "defend", strength = count, full = count,
                zone_id = site.Tile, target_zone_id = site.Tile, sector_city_id = site.City.Id
            };
            CorpsSystem.Of(realm).Add(company);
            Require(TownWallDefense.PresentInfantry(site.City, site.Key, site.Tile) >= count,
                "The test company's defenders were not present at the city.");
            return company;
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
            TownGroundRegression.Run();
            TownStrollingRegression.Run();
            TownMilitaryRegression.Run();
            Report("PASS six legacy/zoned city and village layouts, courtyard materials at the doors, ground cache and construction reset");
            Report("PASS daylight, V1–V3 migration, infantry and upgrade saves, surveyed district routes");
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
            if (nightWatchRequested)
            {
                var watch = CheckNightWatch(app, layer, site);
                while (watch.MoveNext()) yield return null;
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-townBuilding") >= 0)
            {
                var construction = CheckConstructionOnCamera(app, layer, site, town);
                while (construction.MoveNext()) yield return null;
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-townBreach") >= 0)
            {
                var siege = CheckBreachBattle(app, layer, site);
                while (siege.MoveNext()) yield return null;
                yield break;
            }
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
                if (population == 5000)
                {
                    Screenshot("street.png");
                    for (int shot = 0; shot < 16; shot++)
                    {
                        for (int frame = 0; frame < 12; frame++) yield return null;
                        Screenshot($"walk-{shot:00}.png");
                    }
                    var lighting = CheckResidentDayNight(app, site, view);
                    while (lighting.MoveNext()) yield return null;
                }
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
            layer.OpenCityWindow(site, initialTab: 0);
            for (int i = 0; i < 18; i++) yield return null;
            var gateButton = app.GetComponentInChildren<UIDocument>().rootVisualElement.Q<Button>("townGate0");
            Require(gateButton != null && gateButton.resolvedStyle.display != DisplayStyle.None && gateButton.enabledInHierarchy, "South gate control unavailable");
            using (var submit = NavigationSubmitEvent.GetPooled()) { submit.target = gateButton; gateButton.SendEvent(submit); }
            for (int i = 0; i < 30; i++) yield return null;
            Require(town.GateClosed(0), "South gate HUD action did not close the gate");
            Screenshot("walls.png");
            CheckCourtyardImage(town, site, nav);
            Stage("changing census while a gate closes");
            var returning = CheckReturningResident(town, paths);
            while (returning.MoveNext()) yield return null;
            var context = app.GetComponentInChildren<UIDocument>().rootVisualElement.Q<Label>(className: "town-context");
            Require(context.text.Contains("人口 " + site.Population.ToString("N0")), "Town HUD omitted the city census");
            Report("PASS parked resident clears old route, returns on walkable ground and retains identity");
            Stage("upgrading an occupied city and assigning its watch");
            StationInfantry(site, town.People.Length + TownWallWalk.SlotsPerSide);
            var guardChecks = CheckWatchAndWalls(app, layer, town);
            while (guardChecks.MoveNext()) yield return null;
            var recruitment = CheckPaidFieldTroops(app, layer, town);
            while (recruitment.MoveNext()) yield return null;
            Stage("measuring a full street watch");
            foreach (var p in town.People)
            {
                var role = TownGuardRole.Infantry;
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
            var watchSample = Measure($"population={site.Population} tier=3 infantry guards=12", paths, cpu, 2);
            while (watchSample.MoveNext()) yield return null;
            Screenshot("fortified-district.png");
            int frameLimit = Application.targetFrameRate, sync = QualitySettings.vSyncCount;
            try
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                for (int i = 0; i < 24; i++) yield return null;
                var uncapped = Measure($"uncapped population={site.Population} tier=3 guards=12", paths, cpu, 2);
                while (uncapped.MoveNext()) yield return null;
            }
            finally { Application.targetFrameRate = frameLimit; QualitySettings.vSyncCount = sync; }
            var wallEncounter = CheckWallEncounter(app, layer, site);
            while (wallEncounter.MoveNext()) yield return null;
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
            Stage("reloading the staffed field army and its supplying warehouse");
            var savedArmy = TownFieldSaveRegression.Run(app, layer, site.Key);
            while (savedArmy.MoveNext()) yield return null;
            Report("PASS paired world.orbis and core.ecs reload, supplies, treasury, army strength, origins and street representative");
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

        static IEnumerator CheckConstructionOnCamera(FlatWorldApp app, TownCivilizationDemo layer, TownSite site, TownSettlement town)
        {
            Stage("watching a real construction crew arrive");
            app.SetFieldSaveTestPause(true);
            app.World.Day = Math.Ceiling(app.World.Day) + .5 - site.Location.Longitude / (2 * Math.PI);
            app.Navigation.BeginTownView(site.Location, 1260, app.CalendarDay);
            while (layer.DetailView?.Site.Key != site.Key || layer.DetailView.Actors == null) yield return null;
            var view = layer.DetailView;
            town.RestartFromHall();
            var lot = town.Current;
            app.SetFieldSaveTestPause(false);
            float before = lot.Done;
            int steps = 0, inView = 0;
            while (steps++ < 1400 && lot.Progress < .22f)
            {
                bool present = town.BuildersAtSite > 0;
                yield return null;
                if (lot.Done > before) Require(present || town.BuildersAtSite > 0, "Visible construction advanced with an empty site");
                before = lot.Done;
            }
            for (int i = 0; i < town.People.Length; i++)
            {
                var worker = town.People[i];
                var actor = view.Actors[i];
                if (worker.Task != TownSettlement.Activity.Build || !actor.gameObject.activeInHierarchy) continue;
                Vector3 point = camera.WorldToScreenPoint(actor.transform.position);
                if (point.z > 0 && camera.pixelRect.Contains(point)) inView++;
            }
            Require(inView > 0 && lot.Progress is > .1f and < 1, "No visible worker at a partially built parcel");
            camera.Render();
            Screenshot("builders-at-work.png");
            Report($"PASS {inView} real workers rendered at {lot.Name}, progress {lot.Progress:P1}");
        }

        static IEnumerator CheckWatchAndWalls(FlatWorldApp app, TownCivilizationDemo layer, TownSettlement town)
        {
            var site = town.Site;
            layer.OpenCityWindow(site, initialTab: 0);
            var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
            for (int targetTier = 2; targetTier <= 3; targetTier++)
            {
                var upgrade = root.Q<Button>("townBuildWall");
                while (upgrade.resolvedStyle.display == DisplayStyle.None) yield return null;
                Report($"Request reinforcement {targetTier} with existing tier {town.CompletedFortificationTier}");
                Submit(root, "townBuildWall");
                Require(town.FortificationTargetTier == targetTier && town.CompletedFortificationTier == targetTier - 1 &&
                    town.GateClosed(0) && !town.GatePassable(0), "Upgrading removed a standing defensive circuit");
                var work = layer.ResidentNavigation;
                for (int i = 0; i < 7500 && town.CompletedFortificationTier < targetTier; i++)
                {
                    work.BeginResidentFrame(2);
                    town.Tick(.05f, app.CalendarDay, 1);
                    if (i % 120 == 119) yield return null;
                }
                Require(town.CompletedFortificationTier == targetTier && town.GateClosed(0), "Masons did not finish reinforcement " + targetTier);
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
            for (int i = 0; i < 16; i++) yield return null;
            foreach (var role in new[] { TownGuardRole.Archer, TownGuardRole.Cavalry, TownGuardRole.Artillery })
            {
                Require(root.Q<Button>("townGuard" + role) == null && !town.AssignGuard(resident.Index, role),
                    "Research allowed a non-infantry gate shift");
            }
            Submit(root, "townGuardInfantry");
            if (resident.NightShift)
            {
                for (int i = 0; i < 15; i++) yield return null;
                Submit(root, "townGuardShift");
            }
            for (int i = 0; i < 16; i++) yield return null;
            Require(resident.GuardRole == TownGuardRole.Infantry && view.Actors[resident.Index].GuardRole == TownGuardRole.Infantry &&
                view.Actors.Length == count && site.City.Warriors() == garrison, "Assigning a city watch shift changed army size or identity");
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
            Report("PASS tier 1→2→3 via HUD, infantry-only gate watch, day/night shifts and civilian retirement");
        }

        static IEnumerator CheckPaidFieldTroops(FlatWorldApp app, TownCivilizationDemo layer, TownSettlement town)
        {
            Stage("recruiting cavalry and artillery from the city warehouse");
            var city = town.Site.City;
            var realm = city.Realm;
            var root = app.GetComponentInChildren<UIDocument>().rootVisualElement;
            var paths = layer.ResidentNavigation;
            var stock = layer.Warehouse;
            var culture = TechnologySystem.GetCultureOf(realm);
            (int, int, int, int) Balance() => (realm.GetMoney(), stock.Grain, stock.Wood, stock.Pelts);
            // Stock a real city in the transient test world through the normal delivery ledger.
            realm.AddMoney(200, TreasuryCategory.Military);
            CityPopulationSystem.AddBackground(city, SocialClass.Peasant, culture, "human", default, 32);
            FlatHarvestResources.StoreCargo(app.World, realm.Id, city.Id, new TownCargo { Grain = 30, Wood = 24, Pelts = 5 });
            Require(stock != null, "Focused city warehouse missing");
            layer.TogglePause();
            bool previousPause = app.SetFieldSaveTestPause(true);
            try
            {
                foreach (var role in new[] { TownGuardRole.Cavalry, TownGuardRole.Artillery })
                {
                    layer.OpenCityWindow(town.Site, initialTab: 0);
                    for (int i = 0; i < 6; i++) yield return null;
                    Submit(root, "townRecruitMenu");
                    int initialCount = town.Recruited(role);
                    int funds = realm.GetMoney(), grain = stock.Grain, wood = stock.Wood, pelts = stock.Pelts;
                    // Remove just the city's wood. Balances at other cities and in the national total cannot pay for this one.
                    try
                    {
                        stock.Wood = 0;
                        for (int i = 0; i < 14; i++) yield return null;
                        var disabled = root.Q<Button>("townRecruit" + role);
                        Require(disabled != null && disabled.resolvedStyle.display != DisplayStyle.None && !disabled.enabledInHierarchy &&
                            !town.Recruit(role) && stock.Grain == grain && stock.Pelts == pelts &&
                            realm.GetMoney() == funds && town.Recruited(role) == initialCount,
                            "Unfunded field recruitment spent resources or raised troops: " + role);
                    }
                    finally { stock.Wood = wood; }
                    for (int i = 0; i < 14; i++) yield return null;
                    var quote = town.RecruitmentQuote(role);
                    Require(quote.CanRecruit, "Funded recruitment unavailable: " + role + " | " + quote.Reason);
                    funds = realm.GetMoney(); grain = stock.Grain; wood = stock.Wood; pelts = stock.Pelts;
                    Submit(root, "townRecruit" + role);
                    Require(town.Recruited(role) == initialCount + 1 && realm.GetMoney() == funds - quote.Gold &&
                        stock.Grain == grain - quote.Grain && stock.Wood == wood - quote.Wood && stock.Pelts == pelts - quote.Pelts,
                        "HUD recruit did not debit the quoted cost once and muster exactly one " + role);
                    var view = layer.DetailView;
                    var person = town.People.First(p =>
                    {
                        if (p.HiddenInside || p.GuardRole != TownGuardRole.Civilian) return false;
                        var actor = view.Actors[p.Index];
                        var pixel = camera.WorldToScreenPoint(actor.transform.TransformPoint(actor.LocalModelBounds.center));
                        return camera.pixelRect.Contains(pixel) && view.Hit(camera,pixel) == p.Index && layer.Pick(pixel);
                    });
                    for (int i = 0; i < 14; i++) yield return null;
                    var beforeAssignment = Balance();
                    Submit(root, "townField" + role);
                    Require(person.GuardRole == role && !town.ChangeWatchShift(person.Index) && !town.AssignGuard(person.Index,role),
                        "A field representative acquired a gate shift");
                    Require(Balance() == beforeAssignment && town.Recruited(role) == initialCount + 1,
                        "Equipping an already funded field representative changed its muster or receipts");
                    for (int i = 0; i < 1700 && !person.WorkingAtSource; i++)
                    {
                        paths.BeginResidentFrame(2);
                        town.Tick(.05f, app.CalendarDay, 1);
                    }
                    Require(person.Task == TownSettlement.Activity.Muster && person.WorkingAtSource && !person.AtPost &&
                        town.TryGetStrollArea(person.Destination, out var court) && court.Contains(person.Position),
                        "Paid field unit did not assemble in the town yard");
                    for (int i = 0; i < 16; i++) yield return null;
                    Require(view.Actors[person.Index].GuardRole == role, "Assembled unit lacks its rendered equipment");
                    // Other workers may have delivered wood or grain during the walk to the yard.
                    var beforeRelease = Balance();
                    Submit(root, "townGuardCivilian");
                    Require(person.GuardRole == TownGuardRole.Civilian && town.Recruited(role) == initialCount + 1 && Balance() == beforeRelease,
                        "Changing the representative paid twice or erased an enlisted unit");
                    for (int i = 0; i < 14; i++) yield return null;
                    Report($"PASS {role}: shortage blocked, one field soldier raised for silver {quote.Gold}, grain {quote.Grain}, wood {quote.Wood}, pelts {quote.Pelts}; assembled in courtyard and kept army slot after street role release");
                }
            }
            finally { layer.TogglePause(); app.SetFieldSaveTestPause(previousPause); }
        }

        static void CheckCourtyardImage(TownSettlement town, TownSite site, FlatScrollNavigator nav)
        {
            var layout = TownDemoView.GroundLayout(site.Village, town.LayoutPlan);
            var mask = nav.TownPavingMask;
            Require(mask, "City camera has no active courtyard map");
            if (Environment.GetCommandLineArgs().Contains("-requireSurfaceCache"))
            {
                var source = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ORBIS/Resources/ORBIS/FlatWorld/LocalSurface.shader");
                Require(!nav.UsingShaderPreview && nav.SurfaceMaterial.shader != source,
                    "The street camera did not use the precompiled terrain shader");
                Report("PASS street camera uses the shipped D3D11 terrain shader");
            }
            camera.Render();
            var initial = Capture(null, true);
            Color32[] without;
            try
            {
                nav.SetTownFootprint(site.Location, site.Scale, layout);
                camera.Render();
                without = Capture("courtyards-off.png", true);
            }
            finally { nav.SetTownFootprint(site.Location, site.Scale, layout, mask); }
            camera.Render();
            var withPaving = Capture("courtyards-on.png", true);
            int probes = 0, changed = 0, outside = 0, stable = 0;
            void Probe(Vector2 point, bool inside)
            {
                if (!nav.TryTownSurface(site.Offset(point), out var ground, out _)) return;
                var at = camera.WorldToViewportPoint(ground);
                if (at.z <= 0 || at.x < .01f || at.x > .99f || at.y < .01f || at.y > .99f) return;
                int x = Mathf.FloorToInt(at.x * target.width), y = Mathf.FloorToInt(at.y * target.height);
                int total = 0, restored = 0;
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int index = x + dx + (y + dy) * target.width;
                    var a = without[index]; var b = withPaving[index];
                    total += Math.Abs(b.r-a.r) + Math.Abs(b.g-a.g) + Math.Abs(b.b-a.b);
                    var before = initial[index];
                    restored += Math.Abs(before.r-b.r) + Math.Abs(before.g-b.g) + Math.Abs(before.b-b.b);
                }
                if (inside) { probes++; if (total > 25 * 12 && restored < 25 * 6) changed++; }
                else { outside++; if (total < 25 * 6) stable++; }
            }
            for (int i = 0; i < town.Completed; i++)
            {
                if (!town.TryGetStrollArea(i, out var court)) continue;
                Probe(court.center, true);
                Probe(court.center + Vector2.right * court.width * .27f, true);
            }
            for (int sign = -1; sign <= 1; sign += 2)
            for (int i = -1; i <= 1; i++)
            {
                Probe(new Vector2(layout.x * .55f * i, sign * (layout.y + 1.5f)), false);
                Probe(new Vector2(sign * (layout.x + 1.5f), layout.y * .55f * i), false);
            }
            Require(changed >= 2 && changed * 2 >= probes && outside >= 2 && stable * 4 >= outside * 3,
                $"Courtyard pixel comparison failed: {changed}/{probes} changed, {stable}/{outside} outside controls steady");
            Report($"PASS same-frame paving toggle: {changed}/{probes} resident destinations changed on camera, {stable}/{outside} outside controls steady");
        }

        // Change only the solar clock on the real street camera. Hiding the
        // visible residents for a second render isolates their pixels and the
        // street immediately behind them, including cropped or partly hidden people.
        static IEnumerator CheckResidentDayNight(FlatWorldApp app, TownSite site, TownDemoView view)
        {
            Stage("comparing a street resident and the ground through the solar cycle");
            bool previousPause = app.SetFieldSaveTestPause(true);
            double savedDay = app.World.Day;
            var bodies = view.Actors.Select(a => a.GetComponent<MeshRenderer>()).Where(r => r.enabled).ToArray();
            float dayActor = 0, dayGround = 0;
            try
            {
                foreach (var (hour, name) in new[] { (12, "noon"), (17, "evening"), (0, "night") })
                {
                    app.World.Day = Math.Floor(savedDay) + hour / 24.0 - site.Location.Longitude / (2 * Math.PI);
                    for (int i = 0; i < 10; i++) yield return null;
                    camera.Render();
                    var on = Capture("lighting-" + name + ".png", true);
                    foreach (var body in bodies) body.enabled = false;
                    camera.Render();
                    var off = Capture(null, true);
                    foreach (var body in bodies) body.enabled = true;
                    int count = 0;
                    float personLight = 0, groundLight = 0;
                    for (int p = 0; p < on.Length; p++)
                    {
                        var a = on[p];
                        var b = off[p];
                        if (Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b) < 10) continue;
                        personLight += .2126f * a.r + .7152f * a.g + .0722f * a.b;
                        groundLight += .2126f * b.r + .7152f * b.g + .0722f * b.b;
                        count++;
                    }
                    Require(count >= 50 && count < on.Length / 10, $"Unexpected resident silhouette coverage at {name}: {count}");
                    personLight /= count;
                    groundLight /= count;
                    Report($"{name} | resident={personLight:F1} street={groundLight:F1} on screen (0–255), {count} silhouette pixels");
                    if (hour == 12) { dayActor = personLight; dayGround = groundLight; }
                    if (hour == 0) Require(personLight < .85f * dayActor && groundLight < .85f * dayGround,
                        "The resident or the street missed the night exposure");
                }
            }
            finally
            {
                foreach (var body in bodies) if (body) body.enabled = true;
                app.World.Day = savedDay;
                app.SetFieldSaveTestPause(previousPause);
            }
        }

        static void Screenshot(string filename) => Capture(filename, false);

        static Color32[] Capture(string filename, bool readPixels)
        {
            var old = RenderTexture.active; RenderTexture.active = target;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                if (filename != null) File.WriteAllBytes(Path.Combine(Folder, filename), pixels.EncodeToPNG());
                return readPixels ? pixels.GetPixels32() : null;
            }
            finally { RenderTexture.active = old; Object.Destroy(pixels); }
        }
    }
}
#endif
