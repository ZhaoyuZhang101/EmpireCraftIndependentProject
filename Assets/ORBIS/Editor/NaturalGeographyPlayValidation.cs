using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Orbis.Flat;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Rendering;

namespace Orbis.Editor
{
    // -batchmode -force-d3d11 -executeMethod Orbis.Editor.NaturalGeographyPlayValidation.Run -geographyOut <directory>
    [InitializeOnLoad]
    public static class NaturalGeographyPlayValidation
    {
        const string OutputKey = "Orbis.NaturalGeographyPlay.Output";
        static string error;
        static readonly List<string> cameraFailures = new List<string>();
        static string Output => SessionState.GetString(OutputKey, "");

        static NaturalGeographyPlayValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode && Output.Length > 0) _ = Verify();
            };
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run in an isolated batch Editor.");
            var args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-geographyOut");
            string path = Path.GetFullPath(option >= 0 ? args[option + 1] : "ValidationOutput/NaturalGeography");
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "report.txt"), "");
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            SessionState.SetString(OutputKey, path);
            EditorApplication.EnterPlaymode();
        }

        static void Log(string line) => File.AppendAllText(Path.Combine(Output, "report.txt"), line + Environment.NewLine);
        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert) error ??= message + "\n" + stack;
        }

        static async Task Until(Func<bool> ready, string phase, double seconds = 240)
        {
            double deadline = EditorApplication.timeSinceStartup + seconds;
            while (!ready())
            {
                if (error != null) throw new InvalidOperationException(error);
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(phase);
                await Awaitable.NextFrameAsync();
            }
        }

        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const double Degrees = Math.PI / 180;
        const string CoastalSeed = "经纬志-Continents";
        const string CompositePass = "Natural geography | composite ink";
        static readonly PlanetLocation Coast = new PlanetLocation(-56.953125 * Degrees, 4.921875 * Degrees);

        static async Task Settle(double seconds = .3)
        {
            int frame = Time.frameCount;
            double until = EditorApplication.timeSinceStartup + seconds;
            await Until(() => Time.frameCount >= frame + 5 && EditorApplication.timeSinceStartup >= until, "map rendered");
        }

        // The renderer is internal to the game assembly. Inspect the mesh submitted by the running game,
        // including its per-glyph geographic vertex coordinates, without duplicating its label placement rules.
        static object Member(object owner, string name)
        {
            var type = owner.GetType();
            if (type.GetField(name, Instance) is FieldInfo field) return field.GetValue(owner);
            if (type.GetProperty(name, Instance) is PropertyInfo property) return property.GetValue(owner);
            throw new MissingMemberException(type.FullName, name);
        }

        sealed class SurfaceNames
        {
            internal readonly FlatWorldApp App;
            readonly object labels;
            readonly MethodInfo countPlace;
            readonly MethodInfo toWorld;

            internal SurfaceNames(FlatWorldApp app)
            {
                App = app;
                labels = Member(app, "naturalLabels");
                countPlace = labels.GetType().GetMethod("VisiblePlace", Instance);
                toWorld = typeof(FlatScrollNavigator).GetMethod("TryProjectLocationToWorld", Instance, null,
                    new[] { typeof(PlanetLocation), typeof(Vector3).MakeByRefType() }, null);
                if (countPlace == null || toWorld == null) throw new MissingMemberException("Surface geography projection or label index");
            }

            internal int Count => (int)Member(labels, "VisibleCount");
            internal NaturalPlace At(int i) => (NaturalPlace)countPlace.Invoke(labels, new object[] { i });
            internal bool Contains(string text) => Enumerable.Range(0, Count).Any(i => At(i).Name == text);
            internal object Ink => Member(labels, "ink");

            internal bool TryWorld(PlanetLocation location, out Vector3 position)
            {
                object[] args = { location, Vector3.zero };
                bool ok = (bool)toWorld.Invoke(App.Navigation, args);
                position = (Vector3)args[1];
                return ok;
            }
        }

        sealed class Footprint
        {
            internal string Name;
            internal PlanetLocation Anchor;
            internal Rect Bounds;
            internal Vector2 ScreenAnchor;
            internal Vector2[] Geography;
        }

        static Dictionary<string, Footprint> Inspect(SurfaceNames names, bool global, string phase)
        {
            var ink = names.Ink;
            var mesh = (Mesh)Member(ink, "SurfaceMesh");
            if (!mesh || mesh.vertexCount < 4 || mesh.subMeshCount == 0 || mesh.GetIndexCount(0) == 0)
                throw new InvalidDataException(phase + ": missing printable glyph triangles");
            Vector3[] vertices = mesh.vertices;
            var geographic = new List<Vector4>();
            mesh.GetUVs(1, geographic);
            if (geographic.Count != vertices.Length) throw new InvalidDataException("Missing longitude and latitude on glyph vertices");
            var result = new Dictionary<string, Footprint>();
            var occupied = new List<Rect>();
            double worst = 0;
            int tested = 0;
            foreach (object item in (IEnumerable)Member(ink, "Placements"))
            {
                var p = new Footprint
                {
                    Name = (string)Member(item, "Name"), Anchor = (PlanetLocation)Member(item, "Anchor"),
                    Bounds = (Rect)Member(item, "ScreenBounds")
                };
                int start = (int)Member(item, "FirstVertex"), length = (int)Member(item, "VertexCount");
                if (!result.TryAdd(p.Name, p) || length < 4 || start < 0 || start + length > vertices.Length ||
                    p.Bounds.width <= 0 || p.Bounds.height <= 0 || occupied.Any(b => b.Overlaps(p.Bounds)))
                    throw new InvalidDataException(phase + ": duplicate, overlapping or empty glyph footprint for " + p.Name);
                occupied.Add(p.Bounds);
                if (!names.App.Navigation.TryProjectLocationToScreen(p.Anchor, out p.ScreenAnchor))
                    throw new InvalidDataException(phase + ": label anchor beyond the horizon: " + p.Name);
                p.Geography = new Vector2[length];
                for (int i = 0; i < length; i++)
                {
                    Vector4 data = geographic[start + i];
                    p.Geography[i] = new Vector2(data.x, data.y);
                    var point = new PlanetLocation(data.x, data.y);
                    if (!names.TryWorld(point, out var expected))
                        throw new InvalidDataException(phase + ": glyph vertex behind the visible surface: " + p.Name);
                    float distance = Vector3.Distance(vertices[start + i], expected);
                    if (!float.IsFinite(distance) || distance > 8e-5f)
                        throw new InvalidDataException($"{phase}: {p.Name} vertex {i} is {distance:G5} world units off the rendered surface");
                    worst = Math.Max(worst, distance);
                    tested++;
                }
            }
            if (result.Count != names.Count || result.Count == 0 ||
                Enumerable.Range(0, names.Count).Select(names.At).Any(p => !result.ContainsKey(p.Name) || global && !p.IsMajor))
                throw new InvalidDataException(phase + ": drawn mesh and selected atlas names disagree");
            Log($"{phase}: {string.Join(", ", result.Keys)}; {tested} glyph vertices; maximum surface error {worst:G5} world units.");
            return result;
        }

        static async Task CheckDrag(SurfaceNames names, string phase, bool global, Vector2 drag)
        {
            var before = Inspect(names, global, phase + " before drag");
            names.App.Navigation.Drag(drag);
            await Settle();
            var after = Inspect(names, global, phase + " after drag");
            float maxPixelMove = 0;
            int stable = 0;
            foreach (var a in before.Values)
            {
                if (!after.TryGetValue(a.Name, out var b)) continue;
                if (GeoError(a.Anchor, b.Anchor) > .00008)
                    throw new InvalidDataException(phase + ": geography anchor follows camera for " + a.Name);
                // Near the limb, clipping can discard part of a string between camera poses.
                if (a.Geography.Length != b.Geography.Length) continue;
                double maxShift = 0;
                for (int i = 0; i < a.Geography.Length; i++)
                {
                    var oldPoint = new PlanetLocation(a.Geography[i].x, a.Geography[i].y);
                    var newPoint = new PlanetLocation(b.Geography[i].x, b.Geography[i].y);
                    maxShift = Math.Max(maxShift, GeoError(oldPoint, newPoint));
                }
                if (maxShift > .00015)
                    throw new InvalidDataException($"{phase}: glyphs of {a.Name} slipped {maxShift / Degrees:F5} degrees while dragging");
                stable++;
                maxPixelMove = Mathf.Max(maxPixelMove, Vector2.Distance(a.ScreenAnchor, b.ScreenAnchor));
            }
            if (stable == 0 || maxPixelMove < 2) throw new InvalidDataException(phase + ": drag did not move any tracked printed name");
            Log($"{phase}: {stable} names retained their geographic glyph coordinates, screen motion up to {maxPixelMove:F1} px.");
        }

        static double GeoError(PlanetLocation a, PlanetLocation b)
        {
            double dlon = Math.IEEERemainder(a.Longitude - b.Longitude, 2 * Math.PI);
            double east = dlon * Math.Cos((a.Latitude + b.Latitude) * .5);
            return Math.Sqrt(east * east + Math.Pow(a.Latitude - b.Latitude, 2));
        }

        static Color32[] ReadCamera(Camera camera)
        {
            var before = camera.targetTexture;
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(camera.pixelWidth, camera.pixelHeight, 24, RenderTextureFormat.ARGB32);
            var captured = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                captured.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                return captured.GetPixels32();
            }
            finally
            {
                RenderTexture.active = active;
                camera.targetTexture = before;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(captured);
            }
        }

        // Remove just the lettering composite for one render, then restore the original command order.
        static Color32[] WithoutInk(Camera camera)
        {
            const CameraEvent pass = CameraEvent.AfterImageEffects;
            var commands = camera.GetCommandBuffers(pass);
            int index = Array.FindIndex(commands, c => c.name == CompositePass);
            if (index < 0) throw new InvalidDataException("No camera pass for printed natural geography");
            camera.RemoveCommandBuffer(pass, commands[index]);
            try { return ReadCamera(camera); }
            finally
            {
                for (int i = index + 1; i < commands.Length; i++) camera.RemoveCommandBuffer(pass, commands[i]);
                for (int i = index; i < commands.Length; i++) camera.AddCommandBuffer(pass, commands[i]);
            }
        }

        static int Delta(Color32 a, Color32 b) =>
            Math.Max(Math.Abs(a.r-b.r), Math.Max(Math.Abs(a.g-b.g), Math.Abs(a.b-b.b)));

        // Introduce a real intervening opaque surface for this frame. Test pixel readbacks both
        // with and without the lettering so the block cannot conceal a screen-space label by coincidence.
        static void CheckDepth(SurfaceNames names, Footprint place, Color32[] ground, int uncoveredInk)
        {
            var camera = Camera.main;
            if (!names.TryWorld(place.Anchor,out var location)) throw new InvalidDataException("Occlusion target not visible");
            var box = place.Bounds;
            float depth = (camera.nearClipPlane + camera.WorldToScreenPoint(location).z) * .5f;
            var centre = camera.ScreenToWorldPoint(new Vector3(box.center.x, box.center.y, depth));
            var diagonal = camera.ScreenToWorldPoint(new Vector3(box.xMax+3, box.yMax+3, depth))-centre;
            var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.name = "Geography play test transient occluder";
            var material = new Material(Shader.Find("Unlit/Color")) {color = Color.magenta};
            try
            {
                obstacle.GetComponent<Collider>().enabled = false;
                obstacle.GetComponent<Renderer>().sharedMaterial = material;
                obstacle.transform.SetPositionAndRotation(centre,camera.transform.rotation);
                obstacle.transform.localScale = new Vector3(2*Mathf.Abs(Vector3.Dot(diagonal,camera.transform.right)),
                    2*Mathf.Abs(Vector3.Dot(diagonal,camera.transform.up)),Mathf.Max(.0001f,depth*.002f));
                var covered = ReadCamera(camera);
                var noInk = WithoutInk(camera);
                int ink = 0, coveredGround = 0, count = 0;
                Rect frame = camera.pixelRect;
                for (int y=Mathf.Max(0,Mathf.FloorToInt(box.yMin-frame.y));y<Mathf.Min(camera.pixelHeight,Mathf.CeilToInt(box.yMax-frame.y));y++)
                for (int x=Mathf.Max(0,Mathf.FloorToInt(box.xMin-frame.x));x<Mathf.Min(camera.pixelWidth,Mathf.CeilToInt(box.xMax-frame.x));x++)
                {
                    int i=x+y*camera.pixelWidth;
                    count++;
                    if(Delta(ground[i],noInk[i])>=20)coveredGround++;
                    if(Delta(covered[i],noInk[i])>=15)ink++;
                }
                Log($"Opaque foreground over {place.Name}: {coveredGround}/{count} ground pixels changed, exposed ink {uncoveredInk} px, occluded ink {ink} px.");
                if (coveredGround<count*.75 || ink>Math.Max(2,uncoveredInk*.04))
                    cameraFailures.Add("Foreground depth did not occlude the printed glyphs of "+place.Name);
            }
            finally { UnityEngine.Object.DestroyImmediate(obstacle); UnityEngine.Object.DestroyImmediate(material); }
        }

        static void CheckCameraPixels(SurfaceNames names, Dictionary<string, Footprint> printed, string phase, bool checkDepth=false)
        {
            var camera = Camera.main;
            var on = ReadCamera(camera);
            var off = WithoutInk(camera);
            var boxes = printed.Values.Select(p => p.Bounds).ToArray();
            Rect screen = camera.pixelRect;
            int width = camera.pixelWidth, inside = 0, outside = 0, mirrored = 0, maxDelta = 0;
            var hit = new int[boxes.Length];
            for (int i = 0; i < on.Length; i++)
            {
                int delta = Delta(on[i],off[i]);
                maxDelta = Math.Max(maxDelta, delta);
                if (delta < 15) continue;
                var pixel = new Vector2(screen.x + i % width + .5f, screen.y + i / width + .5f);
                if (boxes.Any(b => b.Contains(new Vector2(pixel.x, screen.yMax - (pixel.y - screen.yMin))))) mirrored++;
                int label = Array.FindIndex(boxes, b => b.Contains(pixel));
                if (label < 0) outside++;
                else { hit[label]++; inside++; }
            }
            Log($"{phase}: camera-only readback, {inside} changed pixels within glyph footprints, {outside} elsewhere (vertically mirrored footprints {mirrored}, max delta {maxDelta}); {hit.Count(n=>n>4)}/{boxes.Length} names visible.");
            if (hit.Count(n=>n>4) < (boxes.Length+1)/2 || inside < 12 || outside > inside * 1.5 + 32)
            {
                cameraFailures.Add(phase + ": camera pixels do not identify actual surface glyphs");
                string diagnostics = Path.Combine(Output, "diagnostics");
                Directory.CreateDirectory(diagnostics);
                var mask = (RenderTexture)Member(names.Ink, "inkTexture");
                if (mask)
                {
                    var oldTarget = RenderTexture.active;
                    var read = new Texture2D(mask.width,mask.height,TextureFormat.RGBA32,false);
                    try
                    {
                        RenderTexture.active = mask;
                        read.ReadPixels(new Rect(0,0,mask.width,mask.height),0,0);
                        var pixels = read.GetPixels32();
                        Log($"{phase}: ink mask {mask.width}x{mask.height}, {pixels.Count(p=>p.a>4)} nontransparent pixels, max alpha {pixels.Max(p=>p.a)}.");
                        File.WriteAllBytes(Path.Combine(diagnostics,phase+"-mask.png"),read.EncodeToPNG());
                    }
                    finally { RenderTexture.active=oldTarget; UnityEngine.Object.DestroyImmediate(read); }
                }
                var texture = new Texture2D(width, camera.pixelHeight, TextureFormat.RGBA32, false);
                try
                {
                    texture.SetPixels32(on); texture.Apply();
                    File.WriteAllBytes(Path.Combine(diagnostics, phase + "-on.png"), texture.EncodeToPNG());
                    texture.SetPixels32(off); texture.Apply();
                    File.WriteAllBytes(Path.Combine(diagnostics, phase + "-off.png"), texture.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(texture); }
            }
            else if (checkDepth)
            {
                int at = Array.IndexOf(hit,hit.Max());
                CheckDepth(names,printed.Values.ElementAt(at),off,hit[at]);
            }
        }

        static async Task Photograph(RenderTexture ui, string filename)
        {
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
            FlatPlayViewCapture.SavePng(Path.Combine(Output, filename), Camera.main, ui);
        }

        static async Task CheckInspector(VisualElement ui, string major, string region)
        {
            var tile = ui.Q<Label>("tileInfo");
            var rows = ui.Q<ScrollView>("ecInfoRows");
            string address = major + " › " + region;
            await Until(() => tile.text.Contains(address) && rows.Query<Label>().ToList().Any(
                label => label.text == address && label.visible && label.worldBound.height > 0), "visible tile card: " + address);
            Log(tile.text.Split('\n').First(line => line.Contains("自然地理")));
        }

        static void CheckBaseMap(FlatWorldApp app)
        {
            var material = app.GetComponentInChildren<FlatMapRenderer>().Material;
            if (material.GetFloat("_Natural") < .5f || material.GetFloat("_Political") > .5f || material.GetFloat("_WaterView") < .5f)
                throw new InvalidDataException("Geography did not use the natural terrain and water.");
        }

        static void Pick(FlatWorldApp app, VisualElement ui, PlanetLocation target)
        {
            if (!app.Navigation.TryProjectLocationToScreen(target, out var screen)) throw new InvalidDataException("Target is offscreen.");
            var point = ui.LocalToWorld(new Vector2(screen.x / Screen.width * ui.layout.width,
                (1 - screen.y / Screen.height) * ui.layout.height));
            app.SendMessage("Pick", point, SendMessageOptions.RequireReceiver);
        }

        static async Task Generate(FlatWorldApp app, VisualElement ui, TerrainPreset preset, string seed)
        {
            var previous = app.World;
            ui.Q<TextField>("seed").value = seed;
            ui.Q<DropdownField>("preset").index = (int)preset;
            app.SendMessage("Generate", SendMessageOptions.RequireReceiver);
            double nextProgress = 0;
            await Until(() =>
            {
                if (!app.Busy && app.World?.Preset == preset && app.World.Seed == seed && !ReferenceEquals(app.World, previous))
                    return true;
                if (EditorApplication.timeSinceStartup >= nextProgress)
                {
                    nextProgress = EditorApplication.timeSinceStartup + 45;
                    var detail = ui.Q<Label>("loadingDetail")?.text ?? ui.Q<Label>("notice")?.text;
                    Log($"Generating {preset} ({seed}); busy={app.Busy}; installed={app.World?.Preset}/{app.World?.Seed}; {detail}");
                }
                return false;
            }, "generating " + preset, 1200);
            typeof(FlatWorldApp).GetField("paused", Instance).SetValue(app, true);
            ui.Q<Toggle>("clouds").value = false;
            ui.Q<DropdownField>("layer").index = (int)MapLayer.NaturalGeography;
        }

        static async Task GlobeAt(FlatWorldApp app, PlanetLocation target, bool wider = false)
        {
            var nav = app.Navigation;
            nav.GoGlobe(app.CalendarDay);
            await Until(() => nav.IsGlobe && Math.Abs(nav.Distance - (1 + PlanetScrollNavigationMath.HomeAltitude)) < .012, "whole globe");
            nav.Recenter(target, app.CalendarDay);
            if (wider)
            {
                nav.Wheel(2, Camera.main.pixelRect.center, app.CalendarDay);
                await Until(() => nav.Distance > 8.13, "whole silhouette");
            }
            await Settle(.55);
        }

        static INaturalAtlas Atlas(FlatWorldApp app) =>
            (INaturalAtlas)typeof(FlatWorldApp).GetMethod("GetNaturalAtlas", Instance).Invoke(app, null);

        static async Task CheckEarth(FlatWorldApp app, VisualElement ui, SurfaceNames names, RenderTexture hud)
        {
            await Generate(app, ui, TerrainPreset.Earth, "ORBIS-2D-2026");
            var nav = app.Navigation;
            var earthFront = new PlanetLocation(43 * Degrees, 16 * Degrees);
            app.World.Day += .5 - earthFront.Longitude/(2*Math.PI) - app.CalendarDay;
            await GlobeAt(app, earthFront);
            await Until(() => names.Count > 0 && ui.Q<Label>("ecLegendText").text.Contains("远看大洲"), "Earth globe names and legend");
            CheckBaseMap(app);
            var globe = Inspect(names, true, "Earth globe");
            CheckCameraPixels(names, globe, "Earth globe");
            await Photograph(hud, "Earth-globe.png");

            // Pull this visible place behind the sphere. Projection and the submitted mesh must both stop showing it there.
            var original = globe.Values.OrderBy(f=>Vector2.Distance(f.ScreenAnchor,Camera.main.pixelRect.center)).First();
            var opposite = new PlanetLocation(original.Anchor.Longitude + Math.PI, -original.Anchor.Latitude);
            nav.Recenter(opposite, app.CalendarDay);
            await Settle();
            if (nav.TryProjectLocationToScreen(original.Anchor, out _)) throw new InvalidDataException("Antipode still projects in front");
            var far = (IEnumerable)Member(names.Ink, "Placements");
            if (far.Cast<object>().Any(p => (string)Member(p,"Name")==original.Name &&
                GeoError((PlanetLocation)Member(p,"Anchor"), original.Anchor)<.01))
                throw new InvalidDataException("Farside geography still submitted: " + original.Name);
            Log("Globe horizon culled " + original.Name + " on the reverse hemisphere.");

            var polar = Atlas(app).Places.Where(p=>p.IsMajor && Math.Abs(p.Latitude)>45)
                .OrderByDescending(p=>Math.Abs(p.Latitude)).First();
            var polarLocation = new PlanetLocation(polar.Longitude * Degrees, polar.Latitude * Degrees);
            nav.Recenter(polarLocation, app.CalendarDay);
            await Until(() => names.Count>0, "high latitude globe ink");
            await Settle();
            await CheckDrag(names, $"High latitude {polar.Latitude:F1}°", true, new Vector2(44, 18));
            await Photograph(hud, "earth-high-latitude.png");

            var shandong = new PlanetLocation(121 * Degrees, 37.15 * Degrees);
            app.World.Day += .5 - shandong.Longitude/(2*Math.PI) - app.CalendarDay;
            nav.BeginTownView(shandong, 90f, app.CalendarDay);
            await Until(() => names.Contains("山东半岛"), "printed Shandong peninsula");
            await Settle();
            CheckBaseMap(app);
            Inspect(names, false, "Earth peninsula");
            await Photograph(hud, "earth-shandong.png");
            Pick(app, ui, shandong);
            await CheckInspector(ui, "亚洲", "山东半岛");
            var layer = ui.Q<DropdownField>("layer");
            foreach (var hidden in new[] { MapLayer.Natural, MapLayer.Nations })
            {
                layer.index = (int)hidden;
                await Until(() => names.Count == 0 && !((IEnumerable)Member(names.Ink,"Placements")).Cast<object>().Any(), "clear ink on " + hidden);
                if(hidden==MapLayer.Natural)
                {
                    await CheckInspector(ui,"亚洲","山东半岛");
                    await Photograph(hud,"earth-tile-inspector.png");
                }
            }
            Log("Picking a printed Earth name and hiding the ink on Natural/Nations passed.");
        }

        static async Task CheckCoast(FlatWorldApp app, VisualElement ui, SurfaceNames names, RenderTexture hud)
        {
            await Generate(app, ui, TerrainPreset.Continents, CoastalSeed);
            var nav = app.Navigation;
            foreach (string field in new[] { "hudFeedPanel", "hudRailPanel", "hudLegendPanel" })
            {
                var p = Member(app, field);
                p?.GetType().GetMethod("SetCollapsed", Instance)?.Invoke(p, new object[] { true, false });
            }
            app.World.Day += 125.77834 - app.CalendarDay;
            float coastalScale = Camera.main.pixelRect.height * 360f / app.World.Width / 9.5f;
            nav.BeginTownView(Coast, coastalScale, app.CalendarDay);
            await Until(() => !nav.UsingShaderPreview && names.Count>0 && Atlas(app)!=null, "fresh procedural coastal ink");
            await Settle(.65);
            CheckBaseMap(app);
            var coast = Inspect(names, false, "Yuntong coast");
            if (!coast.ContainsKey("云桐半岛")) throw new InvalidDataException("Missing named peninsula at reference coast");
            CheckCameraPixels(names, coast, "Yuntong coast", checkDepth: true);
            Log($"Coastal reference: seed {app.World.Seed}, {app.World.Width}x{app.World.Height}, lon -56.953125°, lat 4.921875°, day {app.CalendarDay:F5}, {nav.PixelsPerTile:F2} px/tile, {nav.ModeName}.");
            await Photograph(hud, "after-coast.png");

            var townAnnotations = ui.Q("townMapLayer");
            if (townAnnotations != null) townAnnotations.style.visibility = Visibility.Hidden;
            await GlobeAt(app, Coast, true);
            await Until(() => names.Count > 0, "procedural globe");
            var printed = Inspect(names, true, "Coastal globe");
            CheckCameraPixels(names, printed, "Coastal globe");
            await Photograph(hud, "after-globe.png");
            nav.Drag(new Vector2(142,54));
            await Settle(.5);
            if (names.Count > 0) Inspect(names,true,"Oblique globe");
            await Photograph(hud, "after-globe-oblique.png");
            var oblique = new PlanetLocation(Coast.Longitude + 17 * Degrees, Coast.Latitude + 12 * Degrees);
            nav.BeginTownView(oblique, Camera.main.pixelRect.height * 360f / app.World.Width / 43f, app.CalendarDay);
            await Settle(.6);
            if (names.Count > 0)
            {
                Inspect(names, false, "Offset orbital view of the same coast");
                await Photograph(hud, "after-coast-oblique.png");
            }
            if (townAnnotations != null) townAnnotations.style.visibility = StyleKeyword.Null;
            nav.BeginTownView(Coast, coastalScale, app.CalendarDay);
            await Settle();
            await CheckDrag(names, "Regional pan", false, new Vector2(18,-5));
            Log("Before/after globe views omit town and army HUD annotations; coastal camera uses the unaltered gameplay HUD.");

            var atlas = Atlas(app);
            var plain = atlas.Places.First(p => p.Kind == "平原");
            var continent = atlas.Lookup(plain.Longitude, plain.Latitude, WaterKind.Land).Major;
            var anchor = new PlanetLocation(plain.Longitude * Degrees, plain.Latitude * Degrees);
            nav.BeginTownView(anchor, 90f, app.CalendarDay);
            await Until(() => names.Contains(plain.Name), "procedural plain label");
            Pick(app, ui, anchor);
            await CheckInspector(ui, continent.Name, plain.Name);
            await Photograph(hud, "fictional-plain.png");
            if (!ReferenceEquals(atlas, Atlas(app))) throw new InvalidOperationException("Unchanged terrain rebuilt the atlas.");
            app.World.MarkLocalTerrainEdited();
            await Until(() => Atlas(app) is INaturalAtlas refreshed && !ReferenceEquals(refreshed,atlas), "refresh after terrain edit");
        }

        static async Task Verify()
        {
            int exit = 1;
            PanelSettings panel = null;
            RenderTexture hud = null, previousTarget = null;
            Application.logMessageReceived += OnLog;
            try
            {
                cameraFailures.Clear();
                Log($"Unity {Application.unityVersion} / {SystemInfo.graphicsDeviceType} / {SystemInfo.graphicsDeviceName}");
                FlatWorldApp app = null;
                await Until(() => (app=UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) &&
                    app.GetComponentInChildren<UIDocument>()?.rootVisualElement.Q<DropdownField>("preset") != null, "world controls");
                var document = app.GetComponentInChildren<UIDocument>();
                var ui = document.rootVisualElement;
                panel = document.panelSettings;
                previousTarget = panel.targetTexture;
                int scale = Screen.width < 900 ? 3 : Screen.width < 1280 ? 2 : 1;
                hud = new RenderTexture(Screen.width * scale, Screen.height * scale, 24, RenderTextureFormat.ARGB32);
                panel.targetTexture = hud;
                panel.clearColor = true;
                panel.colorClearValue = Color.clear;
                var layer = ui.Q<DropdownField>("layer");
                ui.Q<DropdownField>("size").index = 0;
                if (!layer.choices.Contains("自然地理")) throw new InvalidDataException("Missing geography layer");
                if (ui.Q("naturalGeographyLabels") != null || ui.Query<Label>(className: "natural-place-label").ToList().Count != 0)
                    throw new InvalidDataException("Natural names still use a screen-space UI label layer");
                var names = new SurfaceNames(app);
                await CheckCoast(app, ui, names, hud);
                await CheckEarth(app, ui, names, hud);

                if (error != null) throw new InvalidOperationException(error);
                if (cameraFailures.Count > 0) throw new InvalidDataException(string.Join("; ",cameraFailures));
                Log("PASS Earth and procedural globe/ground, actual camera ink, geographic anchors during orbit and pan, horizon, layer switching, picking and cache invalidation.");
                exit = 0;
            }
            catch (Exception exception) { Log("FAIL " + exception); }
            finally
            {
                Application.logMessageReceived -= OnLog;
                if (panel) panel.targetTexture = previousTarget;
                if (hud) { hud.Release(); UnityEngine.Object.DestroyImmediate(hud); }
                SessionState.EraseString(OutputKey);
                EditorApplication.Exit(exit);
            }
        }
    }
}
