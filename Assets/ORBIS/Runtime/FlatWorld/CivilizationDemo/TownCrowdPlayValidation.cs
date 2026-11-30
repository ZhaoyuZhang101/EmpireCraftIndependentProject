#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    // Dedicated native acceptance entry, including terrain/building depth in the
    // per-person pixel count. Run with -batchmode -force-d3d11 -executeMethod Orbis.Flat.TownCrowdPlayValidation.Run.
    [InitializeOnLoad]
    public static class TownCrowdPlayValidation
    {
        const string Key = "Orbis.ValidateStreetCrowd";
        const int Samples = 180, Width = 1280, Height = 720;
        static readonly string folder = Path.GetFullPath("ValidationOutput/TownCrowd");
        static Camera camera;
        static RenderTexture target;
        static IEnumerator routine;
        static int lastFrame = -1, renders;
        static double deadline;
        static string stage, failure;

        static TownCrowdPlayValidation() { if (SessionState.GetBool(Key, false)) Listen(); }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use a dedicated Editor for the street benchmark.");
            Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "play.txt"), "");
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/CivilizationTownDemo.unity");
            SessionState.SetBool(Key, true); Listen(); EditorApplication.EnterPlaymode();
        }

        static void Listen()
        {
            EditorApplication.update -= Update; EditorApplication.update += Update;
            Camera.onPostRender -= Rendered; Camera.onPostRender += Rendered;
            Application.logMessageReceived -= Log; Application.logMessageReceived += Log;
            Stage("Loading Earth 256");
        }

        static void Rendered(Camera cam) { if (cam == camera) renders++; }
        static void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) failure ??= message + "\n" + trace;
        }
        static void Report(string line) => File.AppendAllText(Path.Combine(folder, "play.txt"), line + Environment.NewLine);
        static void Stage(string name) { stage = name; deadline = EditorApplication.timeSinceStartup + 240; Report(name); }
        static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

        static void Update()
        {
            int code = 0;
            try
            {
                Require(failure == null, failure);
                Require(EditorApplication.timeSinceStartup < deadline, "Timeout during " + stage);
                if (!EditorApplication.isPlaying || Time.frameCount == lastFrame) return;
                lastFrame = Time.frameCount; routine ??= Inspect();
                if (routine.MoveNext()) return;
                Report("PASS");
            }
            catch (Exception e) { code = 1; Report("FAIL " + stage + " | " + e); Debug.LogException(e); }
            EditorApplication.update -= Update; Camera.onPostRender -= Rendered; Application.logMessageReceived -= Log;
            SessionState.EraseBool(Key);
            if (camera) camera.targetTexture = null;
            if (target) Object.Destroy(target);
            EditorApplication.Exit(code);
        }

        static Color32[] Capture(string name, bool pixels = false, RenderTexture source = null, bool linear = false)
        {
            var save = RenderTexture.active; RenderTexture.active = source ? source : target;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false, linear);
            try
            {
                tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                if (name != null) File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
                return pixels ? tex.GetPixels32() : null;
            }
            finally { RenderTexture.active = save; Object.Destroy(tex); }
        }

        static void SunAt(FlatWorldApp app, TownSite site, int hour) =>
            app.World.Day = Math.Ceiling(app.World.Day) + hour / 24.0 - site.Location.Longitude / (Math.PI * 2);

        sealed class Snapshot
        {
            internal int Visible, Street, Picked, EmpireRecords, RequestedPixels;
            internal TownPersonRef Example, Requested;
            internal bool RequestedOpened;
            internal string Name;
        }

        static IEnumerator Inspect()
        {
            TownCivilizationDemo layer;
            do { yield return null; layer = Object.FindFirstObjectByType<TownCivilizationDemo>(); }
            while (!layer || layer.DemonstrationSite == null);
            var app = Object.FindFirstObjectByType<FlatWorldApp>();
            camera = Camera.main; target = new RenderTexture(Width, Height, 24) { name = "Street crowd native test" };
            target.Create(); camera.targetTexture = target;
            var city = layer.DemonstrationSite;
            var catalog = new TownSiteCatalog(layer.Empire); catalog.Refresh();
            if (!catalog.Sites.Any(s => s.Village)) { SettlementGround.FoundOpeningVillages(layer.Empire); catalog.Refresh(); }
            var village = catalog.Sites.FirstOrDefault(s => s.Village && s.City == city.City) ?? catalog.Sites.First(s => s.Village);
            double previousCensus = city.City.Population;
            city.City.Population = 5000;
            float tileAngle = Mathf.PI * 2 / app.World.Width;
            float pxPerMetre = 1450 * Mathf.Min(city.Scale, village.Scale) / tileAngle;
            Report($"{Application.unityVersion} | {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName} | {Width}x{Height} | street zoom={pxPerMetre:F2} survey pixels/m | instanced={SystemInfo.supportsInstancing}");
            Require(SystemInfo.supportsInstancing, "The budget comparison needs a GPU with instancing");
            app.SetFieldSaveTestPause(false);
            var comparison = new List<Snapshot>();
            foreach (var site in new[] { village, city })
            {
                string label = site.Village ? "village" : "city-5000";
                Stage("Enter " + label); SunAt(app, site, 12);
                float requestedZoom = pxPerMetre * tileAngle / site.Scale;
                app.Navigation.BeginTownView(site.Location, requestedZoom, app.CalendarDay);
                while (layer.DetailView?.Site.Key != site.Key || layer.DetailView.Actors == null) yield return null;
                var view = layer.DetailView;
                for (int i = 0; i < 35 || view.Town.IsNight; i++) yield return null;
                // The ordinary region picker refreshes its nearest settlement at 0.18 s
                // intervals. Reapply the lens once the destination owns the active streets.
                app.Navigation.BeginTownView(site.Location, requestedZoom, app.CalendarDay);
                for (int i = 0; i < 8; i++) yield return null;
                float actual = app.Navigation.PixelsPerTile * site.Scale / tileAngle;
                Report($"{label} town={site.Key} requested pixels/tile={requestedZoom:F1}, actual={app.Navigation.PixelsPerTile:F1}, actual survey pixels/m={actual:F2}");
                Require(Mathf.Abs(actual - pxPerMetre) < 1, $"Survey scale differs: requested {pxPerMetre:F2}, actual {actual:F2}");
                Require(view.PedestrianCount == TownCrowdPopulation.StreetCount(site.Village, site.Population, view.Actors.Length, false),
                    "Live census or city/village street budget differs");
                var measure = Measure(label, view, layer.ResidentNavigation);
                while (measure.MoveNext()) yield return null;
                Capture(label);
                // Freeze both movement and skeletal samples before reading the same physical people across renders.
                app.SetFieldSaveTestPause(true);
                for (int i = 0; i < 4; i++) yield return null;
                var sample = new Snapshot(); comparison.Add(sample);
                var read = ReadIdentities(label, view, layer, sample);
                while (read.MoveNext()) yield return null;
                if (!site.Village)
                {
                    Require(sample.Street >= 22 && sample.Visible >= comparison[0].Visible + 16, "5000-person city lacks a genuinely visible street crowd");
                    Require(sample.Picked == sample.Street && sample.Example.IsValid && view.TryGetPedestrian(sample.Example, out _),
                        "A visible daytime street resident could not open its own dossier");
                    view.TryGetPedestrian(sample.Example, out var still);
                    Vector2 position = still.Position; Vector4 pose = still.Pose;
                    for (int i = 0; i < 18; i++) yield return null;
                    Require(still.Position == position && still.Pose == pose, "Paused feet or skeletal frame moved");
                    app.SetFieldSaveTestPause(false); SunAt(app, site, 0);
                    while (!view.Town.IsNight) yield return null;
                    for (int i = 0; i < 10; i++) yield return null;
                    int night = TownCrowdPopulation.StreetCount(false, 5000, view.Actors.Length, true);
                    Require(view.PedestriansDrawn <= night && view.PedestriansDrawn > 0, "Night did not reduce outdoor activity");
                    Capture("city-night"); Report($"night street submitted={view.PedestriansDrawn}/{night}; paused pose and feet verified");
                    app.SetFieldSaveTestPause(true);
                    for (int i = 0; i < 3; i++) yield return null;
                    var nightSample = new Snapshot();
                    var afterDark = ReadIdentities("city-night", view, layer, nightSample);
                    while (afterDark.MoveNext()) yield return null;
                    Require(nightSample.Street > 0 && nightSample.Street < sample.Street && nightSample.Picked == nightSample.Street,
                        "Night must have fewer real visible people and an accessible late pedestrian");
                    Stage("Close camera on a registered city resident");
                    app.SetFieldSaveTestPause(false); SunAt(app, site, 12);
                    while (view.Town.IsNight) yield return null;
                    var registered = layer.Empire.Living.FirstOrDefault(p => p.City == site.City &&
                        view.TryGetPedestrian(TownPersonRef.Recorded(p.Id), out _));
                    Require(registered != null, "Test city has no registered adult citizen in its visible roster");
                    var requested = sample.Example.IsRecorded ? sample.Example : TownPersonRef.Recorded(registered.Id);
                    Require(view.TryGetPedestrian(requested, out var near), "Missing registered citizen for close view");
                    app.SetFieldSaveTestPause(true);
                    app.Navigation.BeginTownView(site.Offset(near.Position), 1950, app.CalendarDay);
                    for (int i = 0; i < 12; i++) yield return null;
                    Capture("city-registered-near");
                    var closeSample = new Snapshot { Requested = requested };
                    var close = ReadIdentities("city-registered-near", view, layer, closeSample);
                    while (close.MoveNext()) yield return null;
                    Require(closeSample.RequestedPixels >= 4 && closeSample.RequestedOpened,
                        "The close camera must visibly render the selected citizen and open its dossier");
                    Require(closeSample.Picked == closeSample.Street, "A resident partially visible at close range could not be selected");
                    Require(sample.EmpireRecords + closeSample.EmpireRecords > 0, "No real empire record opened from a day or close-view citizen pixel");
                    Report($"close registered={near.Name}, id={requested.Id}, depth-tested pixels={closeSample.RequestedPixels}, opened={closeSample.RequestedOpened}");
                }
                app.SetFieldSaveTestPause(false);
                Stage("Release " + label);
                app.Navigation.GoGlobe(app.CalendarDay);
                while (layer.DetailView != null || layer.ResidentNavigation.BoundTownCount != 0) yield return null;
                for (int i = 0; i < 6; i++) yield return null;
                int routed = layer.ResidentNavigation.ResidentPathsFound;
                Require(view.PedestrianCount == 0 && view.PedestriansDrawn == 0 && view.PedestrianSubmissions == 0 &&
                    !view.TryGetPedestrianScreen(0, out _, out _) && !view.TryHitPedestrian(camera, camera.pixelRect.center, out _), "Far view retained street actors or picking");
                for (int i = 0; i < 25; i++) yield return null;
                Require(layer.ResidentNavigation.ResidentPathsFound == routed, "Far view continued pathfinding");
                Report(label + " globe: active street residents=0, submissions=0, bindings=0, new paths=0");
            }
            Stage("Re-enter city and resolve the selected identity");
            SunAt(app, city, 12);
            app.Navigation.BeginTownView(city.Location, pxPerMetre * tileAngle / city.Scale, app.CalendarDay);
            var retained = comparison[1];
            while (layer.DetailView?.Site.Key != city.Key || layer.DetailView.PedestrianCount == 0) yield return null;
            Require(layer.DetailView.TryGetPedestrian(retained.Example, out var again) && again.Name == retained.Name,
                "Person key or name changed across close-range visits");
            city.City.Population = previousCensus;
            Report($"village visible={comparison[0].Visible}, city visible={retained.Visible}, individually picked street identities={retained.Picked}, revisited={again.Name}");
        }

        static IEnumerator Measure(string label, TownDemoView view, TownAstarNavigation paths)
        {
            Stage("180-frame street measurement " + label);
            using var cpu = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ORBIS.Towns.Tick", 1);
            using var crowd = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "ORBIS.Towns.StreetCrowd", 1);
            var frame = new double[Samples]; var townMs = new double[Samples]; var crowdMs = new double[Samples];
            var residents = new List<TownCrowdResident>();
            var starts = new List<Vector2>();
            var duties = new HashSet<string>(); var activities = new HashSet<string>();
            int maxSearches = 0, maxSubmitted = 0, maxBatches = 0, maxTriangles = 0, recorded = 0, loadedPorters = 0;
            var motions = new HashSet<TownStreetMotion>();
            float spread = 0, streetDistance = 0;
            for (int i = 0; i < view.PedestrianCount; i++)
            {
                if (!view.TryGetPedestrianScreen(i, out var id, out _) || !view.TryGetPedestrian(id, out var p)) continue;
                residents.Add(p); starts.Add(p.Position); duties.Add(p.Trade);
                if (id.IsRecorded)
                {
                    var worldPerson = view.Site.City.World.PersonByKey(id.Id);
                    Require(worldPerson != null && worldPerson == p.Record && p.Name == worldPerson.FullName() && p.Age == worldPerson.Age() &&
                        p.Female == (worldPerson.Sex == Sex.Female) && worldPerson.IsProfessionCitizen, "Street dossier differs from its empire record");
                    recorded++;
                }
            }
            int startRenders = renders;
            double last = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < Samples; i++)
            {
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                frame[i] = (now - last) * 1000; last = now;
                townMs[i] = cpu.Valid ? cpu.LastValue / 1e6 : 0;
                crowdMs[i] = crowd.Valid ? crowd.LastValue / 1e6 : 0;
                maxSearches = Math.Max(maxSearches, paths.ResidentSearchesThisFrame);
                maxSubmitted = Math.Max(maxSubmitted, view.PedestriansDrawn);
                maxBatches = Math.Max(maxBatches, view.PedestrianSubmissions);
                maxTriangles = Math.Max(maxTriangles, view.PedestrianTriangles);
                if (i % 18 != 0) continue;
                int carrying = 0;
                for (int j = 0; j < residents.Count; j++)
                {
                    var p = residents[j];
                    spread = Mathf.Max(spread, Vector2.Distance(starts[j], p.Position));
                    streetDistance = Mathf.Max(streetDistance, view.Town.StreetDistance(p.Position));
                    activities.Add(p.Activity); motions.Add(p.Motion);
                    if (p.Carrying) carrying++;
                }
                loadedPorters = Math.Max(loadedPorters, carrying);
            }
            double sum = frame.Sum(); Array.Sort(frame); Array.Sort(townMs); Array.Sort(crowdMs);
            Report($"{label} renders={renders-startRenders} samples={Samples} avgFPS={1000*Samples/sum:F1} frameP50ms={frame[Samples/2]:F2} frameP95ms={frame[Samples*95/100]:F2} townCPUp50ms={townMs[Samples/2]:F3} townCPUp95ms={townMs[Samples*95/100]:F3} crowdCPUp50ms={crowdMs[Samples/2]:F3} crowdCPUp95ms={crowdMs[Samples*95/100]:F3} residentAstarMax={maxSearches}");
            Report($"{label} crew={view.Actors.Length} streetRoster={view.PedestrianCount} submittedMax={maxSubmitted} instanceSubmissionsMax={maxBatches} streetTrianglesMax={maxTriangles} displacementMetres={spread:F2} greatestDistanceFromStreetCenterMetres={streetDistance:F2} recordedInFrame={recorded} walkingIdleWorkingPoses={motions.Count} maxPortersCarryingBaskets={loadedPorters} dailyActivities={string.Join("/", activities)}");
            Require(renders-startRenders >= Samples && townMs[Samples/2] > 0 && maxSearches <= 2 && maxBatches <= 4, "Render/profiler/path/batch bounds");
            if (!view.Site.Village)
                Require(duties.Count >= 4 && activities.Count >= 5 && motions.Count == 3 && loadedPorters > 0 && spread > .3f && streetDistance < .8f &&
                    maxSubmitted >= 25 && maxTriangles <= maxSubmitted * 1500 && crowdMs[Samples/2] > 0, "Street density, jobs, movement or render budget");
        }

        static int MaskSlot(Color32 color, int slots, int tolerance)
        {
            if (Math.Abs(color.b - 253) > tolerance) return -1;
            int x = Mathf.RoundToInt((color.r - 16) / 26f), y = Mathf.RoundToInt((color.g - 12) / 24f);
            int id = y * 9 + x;
            if ((uint)x >= 9 || y < 0 || (uint)id >= slots) return -1;
            Color32 expected = HanTownVillager.StreetArt.ReadbackColor(id);
            return Math.Abs(color.r - expected.r) <= tolerance && Math.Abs(color.g - expected.g) <= tolerance ? id : -1;
        }

        static Vector2 InputPoint(int pixel) => camera.ViewportToScreenPoint(
            new Vector3((pixel % Width + .5f) / Width, (pixel / Width + .5f) / Height));

        static Vector2 MousePixel(Vector2 point)
        {
            var rect = camera.pixelRect;
            return new Vector2(Mathf.Clamp(Mathf.RoundToInt(point.x), Mathf.CeilToInt(rect.xMin), Mathf.CeilToInt(rect.xMax) - 1),
                Mathf.Clamp(Mathf.RoundToInt(point.y), Mathf.CeilToInt(rect.yMin), Mathf.CeilToInt(rect.yMax) - 1));
        }

        // A resampled boundary can exactly equal a third slot's RGB. Require
        // both contributing IDs in the unfiltered depth buffer at this location
        // and reproduce the candidate color from their local interpolation.
        static bool BlendAt(int pixel, Color32 color, Color32[] exact, int slots, SortedSet<string> pairs)
        {
            int x = pixel % Width, y = pixel / Width;
            var sources = new List<int>();
            for (int py = Math.Max(0, y - 3); py <= Math.Min(Height - 1, y + 3); py++)
            for (int px = Math.Max(0, x - 3); px <= Math.Min(Width - 1, x + 3); px++)
            {
                int slot = MaskSlot(exact[py * Width + px], slots, 0);
                if (slot >= 0 && !sources.Contains(slot)) sources.Add(slot);
            }
            for (int a = 0; a < sources.Count; a++)
            for (int b = a + 1; b < sources.Count; b++)
            {
                var left = HanTownVillager.StreetArt.ReadbackColor(sources[a]);
                var right = HanTownVillager.StreetArt.ReadbackColor(sources[b]);
                int dr = right.r - left.r, dg = right.g - left.g;
                float mix = ((color.r - left.r) * dr + (color.g - left.g) * dg) / (float)(dr * dr + dg * dg);
                if (mix <= 0 || mix >= 1 || Mathf.Abs(left.r + mix * dr - color.r) > 2 ||
                    Mathf.Abs(left.g + mix * dg - color.g) > 2) continue;
                pairs.Add($"{Math.Min(sources[a], sources[b])}+{Math.Max(sources[a], sources[b])}");
                return true;
            }
            return false;
        }

        static int LargestComponent(List<int> pixels)
        {
            var remaining = new HashSet<int>(pixels);
            var queue = new Queue<int>();
            int largest = 0;
            foreach (int seed in pixels)
            {
                if (!remaining.Remove(seed)) continue;
                queue.Enqueue(seed);
                int count = 0;
                while (queue.Count > 0)
                {
                    int pixel = queue.Dequeue(), x = pixel % Width, y = pixel / Width;
                    count++;
                    for (int py = Math.Max(y - 1, 0); py <= Math.Min(y + 1, Height - 1); py++)
                    for (int px = Math.Max(x - 1, 0); px <= Math.Min(x + 1, Width - 1); px++)
                    {
                        int next = py * Width + px;
                        if (remaining.Remove(next)) queue.Enqueue(next);
                    }
                }
                largest = Math.Max(count, largest);
            }
            return largest;
        }

        static string PixelBounds(List<int> pixels)
        {
            int minX = Width, minY = Height, maxX = -1, maxY = -1;
            foreach (int pixel in pixels)
            {
                int x = pixel % Width, y = pixel / Width;
                minX = Math.Min(minX, x); minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
            }
            return $"png=({minX},{Height - 1 - maxY})..({maxX},{Height - 1 - minY}), input={InputPoint(minY * Width + minX)}..{InputPoint(maxY * Width + maxX)}";
        }

        static IEnumerator ReadIdentities(string label, TownDemoView view, TownCivilizationDemo layer, Snapshot sample)
        {
            Stage("Read depth-tested person pixels " + label);
            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/Han/TownCrowdPicking");
            Require(shader && shader.isSupported, "Pixel identification shader is unavailable");
            var body = view.Actors.Select(a => a.GetComponent<MeshRenderer>()).ToArray();
            var old = body.Select(r => r.sharedMaterial).ToArray();
            var crewColors = new Material[body.Length];
            var material = new Material(shader) { enableInstancing = true };
            material.SetTexture("_HanAtlas", HanTownVillager.PoseAtlas);
            // The normal display pass adjusts exposure and tonemaps every RGB
            // value. Copy the same depth-tested camera color before that pass.
            var raw = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32) { name = "Street IDs before exposure" };
            raw.Create();
            var copy = new CommandBuffer { name = "Read street IDs before exposure" };
            copy.Blit(BuiltinRenderTextureType.CameraTarget, raw);
            camera.AddCommandBuffer(CameraEvent.BeforeImageEffects, copy);
            view.CrowdPixelIdMaterial = material;
            const int cap = TownCrowdPopulation.Capacity;
            const int probes = 7;
            var labeled = new List<int>[cap + body.Length];
            Color32[] cameraColors;
            var targets = new Vector2[cap, probes]; var nearest = new float[cap, probes]; var points = new Vector2[cap, probes];
            var ids = new TownPersonRef[cap];
            try
            {
                for (int i = 0; i < body.Length; i++)
                {
                    var color = crewColors[i] = new Material(material);
                    color.SetVector(HanTownVillager.StreetArt.IdColor, (Color)HanTownVillager.StreetArt.ReadbackColor(cap + i));
                    body[i].sharedMaterial = color;
                }
                for (int i = 0; i < 4; i++) yield return null;
                cameraColors = Capture(label + "-ids", true, raw);
                for (int id = 0; id < view.PedestrianCount; id++)
                {
                    // The middle of a clipped body may lie past the viewport edge.
                    // Its visible hand, head or foot still provides a valid click.
                    view.TryGetPedestrianScreen(id, out ids[id], out _);
                    if (!ids[id].IsValid || !view.TryGetPedestrian(ids[id], out var person)) continue;
                    for (int j = 0; j < probes; j++)
                    {
                        Vector2 axis = (Vector2)person.Head - (Vector2)person.Feet;
                        targets[id, j] = j < 5 ? Vector2.Lerp(person.Feet, person.Head, .2f + j * .16f) :
                            Vector2.Lerp(person.Feet, person.Head, .51f) + new Vector2(axis.y, -axis.x) * (j == 5 ? .22f : -.22f);
                        nearest[id, j] = float.PositiveInfinity;
                    }
                }
                for (int i = 0; i < cameraColors.Length; i++)
                {
                    int id = MaskSlot(cameraColors[i], labeled.Length, 2);
                    if (id < 0) continue;
                    (labeled[id] ??= new List<int>()).Add(i);
                    if (id >= cap || !ids[id].IsValid) continue;
                    // A targetTexture fills the entire texture. The ordinary input
                    // camera maps the same normalized image into its UI viewport.
                    Vector2 point = InputPoint(i);
                    for (int j = 0; j < probes; j++)
                    {
                        float d = (point - targets[id, j]).sqrMagnitude;
                        if (d >= nearest[id, j]) continue;
                        nearest[id, j] = d; points[id, j] = point;
                    }
                }
            }
            finally
            {
                camera.RemoveCommandBuffer(CameraEvent.BeforeImageEffects, copy);
                copy.Release(); raw.Release(); Object.Destroy(raw);
                view.CrowdPixelIdMaterial = null;
                for (int i = 0; i < body.Length; i++)
                {
                    if (body[i]) body[i].sharedMaterial = old[i];
                    if (crewColors[i]) Object.Destroy(crewColors[i]);
                }
                Object.Destroy(material);
            }
            // Compare the instrumented player camera with the GPU depth/ID texture
            // that an ordinary click consumes. The latter has no MSAA or resampling.
            Color32[] exact = null;
            var exactPixels = new List<int>[labeled.Length];
            if (!view.Site.Village)
            {
                view.TryPickStreetPerson(camera, camera.pixelRect.center, out _);
                var depthIds = Resources.FindObjectsOfTypeAll<RenderTexture>().Single(t => t.name == "Street cursor identity/depth");
                Require(depthIds.width == Width && depthIds.height == Height && depthIds.antiAliasing == 1 &&
                        !depthIds.sRGB && depthIds.filterMode == FilterMode.Point, "Unexpected raw cursor depth/ID texture format");
                exact = Capture(sample.Requested.IsValid ? label + "-raw-depth-ids" : null, true, depthIds, true);
                for (int i = 0; i < exact.Length; i++)
                {
                    int slot = MaskSlot(exact[i], exactPixels.Length, 0);
                    if (slot >= 0) (exactPixels[slot] ??= new List<int>()).Add(i);
                }
                Require(exactPixels.Any(p => p != null), "Cursor depth/ID texture lacks exact resident colors");
                Report($"{label} player input viewport={camera.pixelRect}, raw cursor IDs={Width}x{Height} linear, point, MSAA={depthIds.antiAliasing}");
            }
            int crew = 0, hidden = 0, blocked = 0, named = 0, rawOnlyPicked = 0;
            int correctGeometry = 0, correctLayer = 0;
            for (int i = 0; i < labeled.Length; i++)
            {
                int count = labeled[i]?.Count ?? 0;
                int exactCount = exactPixels[i]?.Count ?? 0;
                if (count < 4)
                {
                    if (i < cap && exactCount >= 4)
                    {
                        Require(ids[i].IsValid && view.TryGetPedestrian(ids[i], out _), $"{label} raw depth saw unsubmitted slot={i}");
                        bool openedSliver = false;
                        foreach (int pixel in exactPixels[i])
                        {
                            var screen = MousePixel(InputPoint(pixel));
                            if (!layer.Pick(screen) || layer.Inspected != ids[i] || !layer.TryReadPerson(out var dossier) ||
                                !view.TryGetPedestrian(ids[i], out var actual) || dossier.Name != actual.Name || dossier.Age != actual.Age) continue;
                            Report($"{label} raw-only sliver slot={i}, id={ids[i].Id}, cameraPixels={count}, exactDepthIdPixels={exactCount}, {PixelBounds(exactPixels[i])}, dossierOpened=True at integer {screen}");
                            rawOnlyPicked++; openedSliver = true; break;
                        }
                        Require(openedSliver, $"{label} raw-only sliver had no integer cursor hit: slot={i}, exactDepthIdPixels={exactCount}, {PixelBounds(exactPixels[i])}");
                    }
                    else if (count == 0 && i < cap && ids[i].IsValid && view.TryGetPedestrianScreen(i, out _, out var center))
                    {
                        hidden++;
                        if (!layer.Pick(center) || layer.Inspected != ids[i]) blocked++;
                    }
                    continue;
                }
                int connected = LargestComponent(labeled[i]);
                bool submitted = i < cap ? ids[i].IsValid : body[i - cap].enabled;
                var sources = new SortedSet<string>();
                if (exactCount == 0 && exact != null && labeled[i].All(p => BlendAt(p, cameraColors[p], exact, labeled.Length, sources)))
                {
                    string samples = string.Join(" ", labeled[i].Take(12).Select(p =>
                        $"({p % Width},{Height - 1 - p / Width})/{InputPoint(p)}/rawSlot={(exact != null ? MaskSlot(exact[p], labeled.Length, 0) : -1)}"));
                    Report($"{label} verified interpolated color slot={i}, pixels={count}, largestComponent={connected}, submitted={submitted}, exactDepthIdPixels={exactCount}, localDepthIdPairs={string.Join(";", sources)}, {PixelBounds(labeled[i])}, png/input/raw source: {samples}");
                    continue;
                }
                if (exact == null && connected < 4) continue;
                Require(submitted, $"{label} rendered a coherent or depth-confirmed identity with no submitted model: slot={i} pixels={count} largestComponent={connected} exactDepthIdPixels={exactCount}");
                if (i >= cap) { crew++; continue; }
                sample.Street++;
                if (ids[i] == sample.Requested) sample.RequestedPixels = count;
                bool opened = false;
                Vector2 openedAt = default;
                for (int j = 0; j < probes + count; j++)
                {
                    var screen = MousePixel(j < probes ? points[i, j] : InputPoint(labeled[i][j - probes]));
                    bool geometryMatches = view.TryHitPedestrian(camera, screen, out var physical) && physical == ids[i];
                    bool layerMatches = layer.Pick(screen) && layer.Inspected == ids[i];
                    if (j == 0)
                    {
                        if (geometryMatches) correctGeometry++;
                        if (layerMatches) correctLayer++;
                    }
                    if (!layerMatches || !layer.TryReadPerson(out var profile) || !view.TryGetPedestrian(ids[i], out var person) ||
                        profile.Name != person.Name || profile.Age != person.Age) continue;
                    sample.Picked++;
                    opened = true; openedAt = screen;
                    if (ids[i].IsRecorded) named++;
                    if (ids[i] == sample.Requested) sample.RequestedOpened = true;
                    if (!sample.Example.IsValid || ids[i].IsRecorded) { sample.Example = ids[i]; sample.Name = person.Name; }
                    break;
                }
                if (!opened) Report($"{label} missed slot={i}, id={ids[i].Id}, exposedPixels={count}");
                if (sample.Requested.IsValid && labeled[i].Any(p =>
                        p % Width == 0 || p % Width == Width - 1 || p / Width == 0 || p / Width == Height - 1))
                    Report($"{label} viewport-edge slot={i}, id={ids[i].Id}, pixels={count}, largestComponent={connected}, submitted={submitted}, exactDepthIdPixels={exactCount}, {PixelBounds(labeled[i])}, dossierOpened={opened} at integer {openedAt}");
            }
            layer.ClearSelection();
            sample.Visible = sample.Street + crew; sample.EmpireRecords = named;
            Report($"{label} depth-tested rendered identities={sample.Visible}, street={sample.Street}, crew={crew}, firstPixelGeometry={correctGeometry}, firstPixelNormalPick={correctLayer}, actualPixelClickAndDossier={sample.Picked}, extraRawOnlySliversPicked={rawOnlyPicked}, clickedEmpireRecords={named}, whollyOccludedOnScreen={hidden}, blockedOccludedCenterClicks={blocked}");
            Require(sample.Visible > 0 && (!view.Site.Village || sample.Street == 0), "No real resident pixels in the test camera");
        }
    }
}
#endif
