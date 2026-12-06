// Copy this file and ParchmentMapPlayProbe.cs to an isolated project's Assets/Editor.
// Launch Unity with -batchmode -force-d3d11 -executeMethod ParchmentPoliticsPlayProbe.Run -parchmentOut <folder>.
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
using Stopwatch = System.Diagnostics.Stopwatch;

[InitializeOnLoad]
public static class ParchmentPoliticsPlayProbe
{
    const string Key = "Orbis.ParchmentPoliticalPlayProbe";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static string Dir => SessionState.GetString(Key, "");
    static string failure;
    static ParchmentPoliticsPlayProbe()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && Dir.Length != 0) _ = Verify();
        };
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("This fixture needs an isolated batch editor.");
        string[] args = Environment.GetCommandLineArgs();
        string dir = args[Array.IndexOf(args, "-parchmentOut") + 1];
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "report.txt"), "");
        SessionState.SetString(Key, dir);
        EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
        PlayModeWindow.SetCustomRenderingResolution(1600, 900, "ORBIS parchment");
        EditorApplication.EnterPlaymode();
    }

    static void Log(string text) => File.AppendAllText(Path.Combine(Dir, "report.txt"), text + Environment.NewLine);
    static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static async Task Until(Func<bool> test, string label, int seconds = 240)
    {
        double until = EditorApplication.timeSinceStartup + seconds;
        while (!test())
        {
            Check(failure == null, failure);
            Check(EditorApplication.timeSinceStartup < until, "Timeout: " + label);
            await Awaitable.NextFrameAsync();
        }
    }
    static async Task Settle()
    {
        int frame = Time.frameCount;
        double t = EditorApplication.timeSinceStartup;
        await Until(() => Time.frameCount > frame + 4 && EditorApplication.timeSinceStartup > t + .3, "UI animation");
    }
    static void Click(VisualElement target, Vector2 p, Vector2? end = null)
    {
        using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = p, button = 0 });
        down.target = target; target.SendEvent(down);
        if (end.HasValue)
        {
            using var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = end.Value, button = 0 });
            move.target = target; target.SendEvent(move);
        }
        using var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = end ?? p, button = 0 });
        up.target = target; target.SendEvent(up);
    }
    static void OnLog(string text, string trace, LogType level)
    {
        if (level == LogType.Exception || level == LogType.Error || level == LogType.Assert) failure ??= text + "\n" + trace;
    }

    delegate bool TerrainWorld(PlanetLocation address, out Vector3 point, float facing);

    // Read the vertices submitted for this name. Keep their initial geographic coordinates
    // across the gesture so a camera-relative relayout cannot masquerade as terrain tracking.
    sealed class PrintedNameMotion
    {
        readonly FlatWorldApp app;
        readonly FieldInfo inkField;
        readonly TerrainWorld project;
        readonly string name, seal;
        readonly List<Vector3> vertices = new();
        readonly List<Vector4> addresses = new();
        readonly PlanetLocation[] reference = new PlanetLocation[5];
        Rect printedBounds;
        int firstVertex, numberOfVertices;
        bool captured;
        internal int Typesets => (int)inkField.GetValue(app).GetType().GetProperty("TerritoryTypesets", Private).GetValue(inkField.GetValue(app));
        internal PrintedNameMotion(FlatWorldApp app, string name, string seal)
        {
            this.app = app; this.name = name; this.seal = seal;
            inkField = typeof(FlatWorldApp).GetField("parchmentInk", Private);
            var nav = app.Navigation;
            project = (TerrainWorld)typeof(FlatScrollNavigator).GetMethod("TryProjectLocationToWorld", Private)
                .CreateDelegate(typeof(TerrainWorld), nav);
        }
        internal void Reset() => captured = false;
        internal bool Read(Camera camera, out Vector2 expected, out Vector2 drawn, out float maxError)
        {
            expected = drawn = default; maxError = 0;
            var ink = inkField.GetValue(app);
            if (ink == null) return false;
            var type = ink.GetType();
            var mesh = (Mesh)type.GetProperty("SurfaceMesh", Private).GetValue(ink);
            if (!mesh || mesh.vertexCount < 4) return false;
            var placements = (System.Collections.IEnumerable)type.GetProperty("Placements", Private).GetValue(ink);
            foreach (var item in placements)
            {
                var p = item.GetType();
                string caption = (string)p.GetField("Name", Private).GetValue(item);
                if (caption != name && caption != seal) continue;
                int first = (int)p.GetField("FirstVertex", Private).GetValue(item);
                int count = (int)p.GetField("VertexCount", Private).GetValue(item);
                firstVertex = first; numberOfVertices = count;
                mesh.GetVertices(vertices); mesh.GetUVs(1, addresses);
                Check(count >= 4 && first + count <= vertices.Count && vertices.Count == addresses.Count, "printed glyph quads");
                for (int i = 0; i < reference.Length; i++)
                {
                    int idx = first + (count - 1) * i / (reference.Length - 1);
                    var geo = addresses[idx];
                    if (!captured) reference[i] = new PlanetLocation(geo.x, geo.y);
                    Check(Math.Abs(reference[i].Longitude - geo.x) < 1e-5 && Math.Abs(reference[i].Latitude - geo.y) < 1e-5,
                        "printed glyph geography changed during a camera gesture");
                    if (!project(reference[i], out var target, .22f)) return false;
                    var a = (Vector2)camera.WorldToScreenPoint(target);
                    var b = (Vector2)camera.WorldToScreenPoint(vertices[idx]);
                    expected += a; drawn += b;
                    maxError = Mathf.Max(maxError, Vector2.Distance(a, b));
                }
                captured = true;
                expected /= reference.Length; drawn /= reference.Length;
                return true;
            }
            return false;
        }
        internal void CheckPixels(Camera camera)
        {
            Check(Read(camera, out _, out _, out _), "visible glyph mesh before reading ink");
            var ink = inkField.GetValue(app);
            var target = (RenderTexture)ink.GetType().GetField("inkTexture", Private).GetValue(ink);
            Check(target && target.IsCreated(), "terrain-depth ink target");
            var view = camera.pixelRect;
            Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
            for (int i = firstVertex; i < firstVertex + numberOfVertices; i++)
            {
                var pixel = (Vector2)camera.WorldToScreenPoint(vertices[i]);
                lo = Vector2.Min(lo, pixel); hi = Vector2.Max(hi, pixel);
            }
            printedBounds = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            Check(target.width == camera.scaledPixelWidth && target.height == camera.scaledPixelHeight,
                $"ink target {target.width}x{target.height} must match the rendered camera viewport {camera.scaledPixelWidth}x{camera.scaledPixelHeight}");
            var scale = new Vector2(target.width / view.width, target.height / view.height);
            var r = new Rect(Vector2.Scale(printedBounds.position - view.position, scale), Vector2.Scale(printedBounds.size, scale));
            int x = Mathf.Clamp(Mathf.FloorToInt(r.xMin) - 2, 0, target.width - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(r.yMin) - 2, 0, target.height - 1);
            int w = Mathf.Clamp(Mathf.CeilToInt(r.xMax) + 3 - x, 1, target.width - x);
            int h = Mathf.Clamp(Mathf.CeilToInt(r.yMax) + 3 - y, 1, target.height - y);
            var previous = RenderTexture.active;
            var sample = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                sample.ReadPixels(new Rect(x, y, w, h), 0, 0, false);
                sample.Apply(false);
                int painted = sample.GetPixels32().Count(pixel => pixel.a > 16);
                Check(painted > 0, "glyph geometry produced no terrain-depth ink pixels at its projected location " + r);
                Log($"{name} projected glyph box {printedBounds} on viewport {view}; stamp {target.width}x{target.height}, {painted} visible ink pixels.");
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(sample); }
        }

        internal void CheckExternalCapture(Camera camera)
        {
            var ink = inkField.GetValue(app);
            var composite = (UnityEngine.Rendering.CommandBuffer)ink.GetType().GetField("composite", Private).GetValue(ink);
            var previousTarget = camera.targetTexture;
            var previousRect = camera.rect;
            var output = RenderTexture.GetTemporary(Mathf.CeilToInt(camera.pixelWidth * 1.25f),
                Mathf.CeilToInt(camera.pixelHeight * 1.25f), 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(output.width, output.height, TextureFormat.RGBA32, false);
            var previousActive = RenderTexture.active;
            try
            {
                camera.targetTexture = output;
                camera.rect = new Rect(0, 0, 1, 1);
                camera.Render();
                CheckPixels(camera);
                var painted = Read(output);
                File.WriteAllBytes(Path.Combine(Dir, "07-inset-supersampled.png"), pixels.EncodeToPNG());
                var stamp = (RenderTexture)ink.GetType().GetField("inkTexture", Private).GetValue(ink);
                var mask = Read(stamp);
                composite.Clear();
                camera.Render();
                var terrain = Read(output);
                int strokes = 0, changed = 0;
                for (int y = Mathf.Max(0, Mathf.FloorToInt(printedBounds.yMin)); y < Mathf.Min(output.height, Mathf.CeilToInt(printedBounds.yMax)); y++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt(printedBounds.xMin)); x < Mathf.Min(output.width, Mathf.CeilToInt(printedBounds.xMax)); x++)
                {
                    int i = y * output.width + x;
                    if (mask[i].a <= 48) continue;
                    strokes++;
                    var a = painted[i]; var b = terrain[i];
                    if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 8) changed++;
                }
                Check(strokes > 0 && changed >= Math.Max(1, strokes / 2), $"ink is misplaced in the external camera output: {changed}/{strokes}");
                Log($"PASS supersampled external capture {output.width}x{output.height}: {changed}/{strokes} projected stroke pixels changed on the final terrain image.");
            }
            finally
            {
                camera.targetTexture = previousTarget; camera.rect = previousRect;
                ink.GetType().GetMethod("RecordDraw", Private).Invoke(ink, null);
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(output);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
            Color32[] Read(RenderTexture src)
            {
                RenderTexture.active = src;
                pixels.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0, false);
                pixels.Apply(false);
                return pixels.GetPixels32();
            }
        }

        internal void CheckLatitudeLettering()
        {
            const int width = 1440, height = 720;
            var ink = inkField.GetValue(app);
            var type = ink.GetType();
            var captionType = type.GetNestedType("TerritoryCaption", BindingFlags.NonPublic);
            var set = type.GetMethod("TypesetTerritory", Private);
            var font = EmpireCraft.UI.TerritoryFonts.Main?.fontAsset;
            if (!font) font = EmpireCraft.UI.BeiweiFont.Asset;
            Check(font, "actual map font for latitude check");
            foreach (int latitude in new[] { 0, -60, 60, -75, 75 })
            {
                int row = height / 2 + latitude * height / 180;
                var owned = new HashSet<AW3TileCoord>();
                for (int x = -44; x < 44; x++) for (int y = row - 7; y <= row + 7; y++)
                    owned.Add(new AW3TileCoord((x + width) % width, y));
                var curve = ParchmentNameCurve.Fit(owned.ToList(), width, default).Single();
                var caption = Activator.CreateInstance(captionType, true);
                captionType.GetField("Text", Private).SetValue(caption, "日山");
                set.Invoke(ink, new object[] { caption, curve, font, width, height });
                var glyphs = (Array)captionType.GetField("Glyphs", Private).GetValue(caption);
                var verts = (Array)captionType.GetField("Vertices", Private).GetValue(caption);
                Check(glyphs?.Length == 2 && verts != null, "two real CJK glyphs at latitude " + latitude);
                var vertexType = verts.GetType().GetElementType();
                var forward = vertexType.GetField("Forward", Private); var reverse = vertexType.GetField("Reverse", Private);
                foreach (var vertex in verts)
                    foreach (var dir in new[] { forward, reverse })
                    {
                        var loc = (PlanetLocation)dir.GetValue(vertex);
                        int x = (int)Math.Floor(PlanetCoordinateSystem.MapU(loc) * width);
                        int y = (int)Math.Floor(PlanetCoordinateSystem.MapV(loc) * height);
                        Check(owned.Contains(new AW3TileCoord(x, y)), "actual glyph mesh leaves claimed land at latitude " + latitude);
                    }
                Vector3 Vertex(int index)
                {
                    var n = PlanetCoordinateSystem.SurfaceNormal((PlanetLocation)forward.GetValue(verts.GetValue(index)));
                    return new Vector3((float)n.X, (float)n.Y, (float)n.Z);
                }
                var centres = new Vector3[2]; var quads = new Rect[2];
                for (int g = 0; g < 2; g++)
                {
                    var glyph = glyphs.GetValue(g); var gt = glyph.GetType();
                    int first = (int)gt.GetField("FirstVertex", Private).GetValue(glyph);
                    int n = (int)gt.GetField("Segments", Private).GetValue(glyph), side = n + 1;
                    var q = quads[g] = (Rect)gt.GetField("Quad", Private).GetValue(glyph);
                    var bl = Vertex(first); var br = Vertex(first + n);
                    var tl = Vertex(first + n * side); var tr = Vertex(first + n * side + n);
                    var facing = centres[g] = (bl + br + tl + tr).normalized;
                    float w = Vector3.ProjectOnPlane(br + tr - bl - tl, facing).magnitude;
                    float h = Vector3.ProjectOnPlane(tl + tr - bl - br, facing).magnitude;
                    float ratio = w / h;
                    Check(Mathf.Abs(ratio / (q.width / q.height) - 1) < .015f, $"real glyph at {latitude}° has aspect {ratio:F4}, font {q.width / q.height:F4}");
                }
                float em = (float)captionType.GetField("EmDegrees", Private).GetValue(caption) * Mathf.Deg2Rad;
                var mid = (centres[0] + centres[1]).normalized;
                var horizontal = Vector3.Cross(Vector3.up, mid).normalized;
                float spacing = Mathf.Abs(Vector3.Dot(centres[1] - centres[0], horizontal)) / em;
                float advance = quads[1].center.x - quads[0].center.x;
                float originalWidth = Mathf.Max(quads[0].xMax, quads[1].xMax) - Mathf.Min(quads[0].xMin, quads[1].xMin);
                Check(spacing >= advance - .025f && spacing <= advance + originalWidth * .2f + .025f,
                    $"real glyph advances at {latitude}°: {spacing:F4} em (native {advance:F4})");
                Log($"PASS actual font glyphs at {latitude}°, date-line holding: both reading directions inside land, face-on aspect within 1.5% of font, spacing {spacing:F4} em.");
            }
        }

        internal async Task CheckGameViewComposite(Camera camera)
        {
            Check(camera.targetTexture == null, "live Game view must render to its own backbuffer");
            var ink = inkField.GetValue(app);
            var type = ink.GetType();
            var composite = (UnityEngine.Rendering.CommandBuffer)type.GetField("composite", Private).GetValue(ink);
            var target = (RenderTexture)type.GetField("inkTexture", Private).GetValue(ink);
            var mask = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            Texture2D painted = null, bare = null;
            var oldActive = RenderTexture.active;
            try
            {
                await Awaitable.EndOfFrameAsync();
                painted = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(Dir, "08-inset-game-view.png"), painted.EncodeToPNG());
                RenderTexture.active = target;
                mask.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false); mask.Apply(false);
                RenderTexture.active = oldActive;
                composite.Clear();
                await Awaitable.NextFrameAsync();
                await Awaitable.EndOfFrameAsync();
                bare = ScreenCapture.CaptureScreenshotAsTexture();
                var a = painted.GetPixels32(); var b = bare.GetPixels32(); var alpha = mask.GetPixels32();
                var view = camera.pixelRect;
                int strokes = 0, changed = 0;
                for (int y = Mathf.Max(0, Mathf.FloorToInt(printedBounds.yMin)); y < Mathf.Min(painted.height, Mathf.CeilToInt(printedBounds.yMax)); y++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt(printedBounds.xMin)); x < Mathf.Min(painted.width, Mathf.CeilToInt(printedBounds.xMax)); x++)
                {
                    int sx = Mathf.FloorToInt((x + .5f - view.x) * target.width / view.width);
                    int sy = Mathf.FloorToInt((y + .5f - view.y) * target.height / view.height);
                    if ((uint)sx >= target.width || (uint)sy >= target.height || alpha[sy * target.width + sx].a <= 48) continue;
                    strokes++;
                    int i = y * painted.width + x;
                    if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 8) changed++;
                }
                Check(strokes > 0 && changed >= Math.Max(1, strokes / 2), $"ink is misplaced in the live inset Game view: {changed}/{strokes}");
                Log($"PASS live Game view {painted.width}x{painted.height}, inset {view}: {changed}/{strokes} projected stroke pixels changed on the displayed terrain.");
            }
            finally
            {
                type.GetMethod("RecordDraw", Private).Invoke(ink, null);
                RenderTexture.active = oldActive;
                UnityEngine.Object.DestroyImmediate(mask);
                if (painted) UnityEngine.Object.DestroyImmediate(painted);
                if (bare) UnityEngine.Object.DestroyImmediate(bare);
            }
        }
    }

    // Sample the rendered UI, after both navigation and layout. An independent UI timer
    // can leave the country behind its actual geographic anchor on faster frames.
    static async Task CheckLabelMotion(FlatWorldApp app, EmpireWorld world, MapLayer layer, bool local,
        bool externalCapture = false, bool liveComposite = false)
    {
        var type = typeof(FlatWorldApp);
        var document = app.GetComponentInChildren<UIDocument>();
        var root = document.rootVisualElement;
        var map = app.GetComponentInChildren<FlatMapRenderer>();
        var nav = app.Navigation;
        var camera = Camera.main;
        type.GetField("aw3MapLabelsEnabled", Private).SetValue(app, true);
        app.SetAW3PoliticalMode(AW3PoliticalMapMode.Standard);
        root.Q<DropdownField>("layer").index = (int)layer;
        if (layer == MapLayer.Ck3Atlas)
            type.GetMethod("SetParchmentLevel", Private).Invoke(app, new object[]{ParchmentLevel.Realms});
        map.CompleteLayerWarmup();
        type.GetMethod("SyncCoreTerritory", Private).Invoke(app, null);
        type.GetMethod("SyncAW3Visibility", Private).Invoke(app, null);
        var field = type.GetField("aw3LabelPlan", Private);
        await Until(() => map.VisibleLayer == layer && ((AW3MapLabelPlan)field.GetValue(app))?.CountryLabels.Count > 0, "country anchor");
        var entry = ((AW3MapLabelPlan)field.GetValue(app)).CountryLabels[0];
        var location = PlanetCoordinateSystem.FromMapUV(entry.TileX / world.Width, entry.TileY / world.Height);
        if (local) nav.BeginTownView(location, nav.ReturnPixelsPerTile * 1.22f, app.CalendarDay);
        else
        {
            nav.Home(app.CalendarDay);
            await Until(() => nav.IsGlobe, "planet before label motion");
            nav.Recenter(location, app.CalendarDay);
        }
        var pool = (List<Label>)type.GetField("aw3CountryPool", Private).GetValue(app);
        string Clean(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>|\\s", "");
        string name = Clean(entry.FormattedName), seal = Clean(EmpireCraft.UI.TerritoryFonts.SealText(entry.FormattedName));
        Label FindLabel() => pool.FirstOrDefault(l => !l.ClassListContains("ec-hidden") && (Clean(l.text) == name || Clean(l.text) == seal));
        var printed = layer == MapLayer.Ck3Atlas ? new PrintedNameMotion(app, entry.DisplayName, EmpireCraft.UI.TerritoryFonts.SealText(entry.DisplayName)) : null;
        await Until(() => !nav.UsingShaderPreview && (printed != null ? printed.Read(camera, out _, out _, out _) : FindLabel() != null), "visible " + name);
        await Settle();
        printed?.CheckPixels(camera);
        if (externalCapture) { printed.CheckLatitudeLettering(); printed.CheckExternalCapture(camera); }
        if (liveComposite) await printed.CheckGameViewComposite(camera);
        var errors = new List<float>(96); int frozen = 0, hidden = 0, moving = 0;
        Vector2 previousTarget = default, previousDrawn = default;
        float travel = 0f;
        bool previous = false;
        void Measure(Camera rendered)
        {
            if (rendered != camera) return;
            Vector2 anchor, drawn;
            if (printed != null)
            {
                if (!printed.Read(camera, out anchor, out drawn, out var glyphError)) { hidden++; previous = false; return; }
                errors.Add(glyphError);
            }
            else
            {
                if (!nav.TryProjectLocationToScreen(location, out var sp)) { hidden++; previous = false; return; }
                var label = FindLabel(); if (label == null) { hidden++; previous = false; return; }
                anchor = root.LocalToWorld(new Vector2(sp.x * root.layout.width / Screen.width,
                    (1 - sp.y / Screen.height) * root.layout.height));
                drawn = label.worldBound.center;
                errors.Add(Vector2.Distance(anchor, drawn));
            }
            float step = previous ? Vector2.Distance(anchor, previousTarget) : 0f;
            travel += step;
            if (step > .8f)
            {
                moving++;
                if (Vector2.Distance(drawn, previousDrawn) < .15f) frozen++;
            }
            previous = true; previousTarget = anchor; previousDrawn = drawn;
        }
        var dragging = type.GetField("dragging", Private);
        var delta = type.GetField("pendingDragDelta", Private);
        async Task Sample(bool wheel)
        {
            errors.Clear(); frozen = hidden = moving = 0; previous = false; travel = 0f;
            printed?.Reset();
            int typesets = printed?.Typesets ?? 0;
            var cursor = camera.pixelRect.center + new Vector2(camera.pixelWidth * .21f, camera.pixelHeight * .08f);
            Camera.onPostRender += Measure;
            try
            {
                dragging.SetValue(app, !wheel);
                for (int i = 0; i < 96; i++)
                {
                    if (!wheel) delta.SetValue(app, new Vector2(i % 24 < 12 ? 4 : -4, 0));
                    else if (i % 24 == 0) nav.Wheel(i % 48 == 0 ? -1.4f : 1.4f, cursor, app.CalendarDay);
                    await Awaitable.NextFrameAsync();
                }
            }
            finally
            {
                Camera.onPostRender -= Measure;
                dragging.SetValue(app, false);
                delta.SetValue(app, Vector2.zero);
            }
            errors.Sort();
            if (printed != null) Check(printed.Typesets == typesets, "wheel and drag must reuse prepared geographic glyph meshes");
            float p95 = errors.Count == 0 ? float.PositiveInfinity : errors[(int)Math.Ceiling(errors.Count * .95) - 1];
            Log($"{layer} {nav.ModeName} {name} {(wheel ? "wheel" : "drag")}: {errors.Count} rendered, {moving} moving >0.8 px, {frozen} stalled, {hidden} missing, travel {travel:F1} px, P95 {(printed != null ? "worst glyph vertex (screen)" : "anchor (panel)")} error {p95:F2} px.");
            Check(errors.Count >= 95 && hidden == 0 && frozen == 0 && p95 <= 1.5f &&
                  (wheel ? travel >= 10f : moving >= 70), "country label must track the same camera frame");
        }
        await Sample(false);
        // Keep the measured territory off the zoom centre so wheel movement is observable.
        nav.Drag(new Vector2(16, -5));
        await Settle();
        await Sample(true);
    }

    // Contiguous neighboring holdings, including two cities in one realm. Use normal founding and
    // land-claim operations on the generated terrain so the whole hierarchy is visible in one shot.
    static Realm[] FoundNeighbors(EmpireWorld w)
    {
        var seats = new (int x, int y)[] { (-8, 2), (0, 8), (5, 0), (11, -7), (-1, -7) };
        int centre = -1, best = -1;
        for (int y = w.Height/4; y < w.Height*3/4; y += 4)
        for (int x = 20; x < w.Width-20; x += 4)
        {
            if (!seats.All(s => Free(w.Map.Index(x+s.x,y+s.y)))) continue;
            int land = 0;
            for (int dy = -14; dy <= 14; dy += 2)
            for (int dx = -18; dx <= 18; dx += 2)
                if (Free(w.Map.Index(x+dx,y+dy))) land++;
            if (land <= best) continue;
            best = land; centre = w.Map.Index(x,y);
        }
        Check(centre >= 0, "no free continental neighborhood for fixture");
        bool Free(int t) => w.TileCity[t] < 0 && w.Settleable(t);
        int Seat(int i) => w.Map.Index(centre%w.Width+seats[i].x,centre/w.Width+seats[i].y);
        string[] countries = { "云川", "平原", "临津", "东泽" }, towns = { "云京", "平邑", "津城", "泽城" };
        uint[] colors = { 0x609d91, 0xcb995b, 0x9279b2, 0xb86968 };
        var realms = new Realm[4];
        var frontier = new Queue<(City city, int tile)>();
        for (int i = 0; i < realms.Length; i++)
        {
            var ruler = WorldOps.Birth(w, countries[i]+"侯", Sex.Male, WorldOps.NewClan(w,countries[i]), null, null, null, 32);
            realms[i] = WorldOps.FoundRealmAt(w,countries[i],colors[i],Seat(i),towns[i],ruler);
            frontier.Enqueue((realms[i].Capital,Seat(i)));
        }
        var second = WorldOps.FoundCity(w,Seat(4),realms[2],"南渡");
        frontier.Enqueue((second,second.Tile));
        while (frontier.Count > 0)
        {
            var (city, tile) = frontier.Dequeue();
            for (int d = 0; d < 4; d++)
            {
                int n = w.Map.Neighbor(tile,d);
                if (n < 0 || w.TileCity[n] >= 0 || !w.Claimable(n) || w.Distance(n,centre)>18) continue;
                WorldOps.ClaimTile(w,city,n);
                frontier.Enqueue((city,n));
            }
        }
        return realms;
    }

    static async Task Verify()
    {
        int exitCode = 1;
        PanelSettings panel = null;
        RenderTexture target = null;
        Camera measuredCamera = null;
        RenderTexture frameTarget = null, previousTarget = null, previousPanelTarget = null;
        Color previousPanelColor = default;
        bool previousPanelClear = false;
        int previousVSync = QualitySettings.vSyncCount, previousFrameRate = Application.targetFrameRate;
        VisualElement viewport = null;
        StyleLength left = default, right = default, topInset = default, bottom = default;
        Application.logMessageReceived += OnLog;
        try
        {
            Log($"Unity {Application.unityVersion} / {SystemInfo.graphicsDeviceType} / {SystemInfo.graphicsDeviceName}");
            FlatWorldApp app = null;
            await Until(() => (app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && app.World != null && !app.Busy &&
                EmpireCoreDriver.Instance && ReferenceEquals(EmpireCoreDriver.Instance.World?.Map, app.World), "generated world and compiled terrain pass", 1200);
            var w = EmpireCoreDriver.Instance.World;
            var type = typeof(FlatWorldApp);
            type.GetField("paused", Private).SetValue(app, true);
            var document = app.GetComponentInChildren<UIDocument>();
            var ui = document.rootVisualElement;
            panel = document.panelSettings;
            previousPanelTarget = panel.targetTexture;
            previousPanelClear = panel.clearColor; previousPanelColor = panel.colorClearValue;
            target = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            panel.targetTexture = target;
            panel.clearColor = true; panel.colorClearValue = Color.clear;
            var map = app.GetComponentInChildren<FlatMapRenderer>();
            var nav = app.Navigation;
            viewport = (VisualElement)type.GetField("viewport", Private).GetValue(app);
            left = viewport.style.left; right = viewport.style.right;
            topInset = viewport.style.top; bottom = viewport.style.bottom;
            var layers = ui.Q<DropdownField>("layer");
            await Settle();
            Log(ParchmentMapPlayProbe.Run());

            // Build a reproducible three-generation fealty chain in this disposable world.
            // A neighbouring independent city shares the leaf's legal title.
            var neighbors = FoundNeighbors(w);
            var top = neighbors[0]; var lord = neighbors[1]; var leaf = neighbors[2]; var independent = neighbors[3];
            top.GetOrCreate().feudal_overlord_kingdom_id = -1;
            lord.GetOrCreate().feudal_overlord_kingdom_id = top.Key;
            leaf.GetOrCreate().feudal_overlord_kingdom_id = lord.Key;
            var title = w.Titles.NewObject(); title.data.name = "河间";
            leaf.Capital.SetTitle(title); independent.Capital.SetTitle(title);
            long id = EmpireCoreManager.EmpireCores.Keys.DefaultIfEmpty(0).Max() + 1;
            var core = new EmpireCore { id = id, name = "河朔", titlesRecord = new() { (1d, title.Key) } };
            EmpireCoreManager.EmpireCores.Add(id, core);
            int tile = leaf.Capital.Tile;
            var loc = PlanetCoordinateSystem.FromMapUV((tile % w.Width + .5) / w.Width, (tile / w.Width + .5) / w.Height);
            app.SetAW3PoliticalMode(AW3PoliticalMapMode.CityDistricts);
            Choose("ecParchmentMap", ui.Q("ecRailList")[4]);
            await Until(() => map.VisibleLayer == MapLayer.Ck3Atlas && !nav.UsingShaderPreview &&
                ui.Q("ecParchmentLevels").resolvedStyle.display != DisplayStyle.None, "visible parchment controls");
            nav.Home(app.CalendarDay); nav.Recenter(loc, app.CalendarDay);
            await Settle();
            Vector2 Point()
            {
                Check(nav.TryProjectLocationToScreen(loc, out var sp), "city projection");
                return new Vector2(sp.x / Screen.width * ui.layout.width, (1 - sp.y / Screen.height) * ui.layout.height);
            }
            void MapClick()
            {
                var point = Point();
                var picked = ui.panel.Pick(point);
                Check(picked == viewport, "viewport intercepted by " + picked?.name);
                Click(picked, point);
            }
            void Choose(string name, VisualElement which = null)
            {
                var el = which ?? ui.Q(name);
                var p = el.worldBound.center;
                var picked = ui.panel.Pick(p);
                Check(picked == el || el.Contains(picked), name + " is covered by " + picked?.name);
                Click(picked, p);
            }
            string Name() => ui.Q<Label>("ecParchmentName").text;
            Vector4 Focus() => Shader.GetGlobalVector("_ParchmentSelection");
            void Snap(string name) => FlatPlayViewCapture.SavePng(Path.Combine(Dir, name + ".png"), Camera.main, target);
            var heldField = (Texture2D)map.Material.GetTexture("_OwnerTex");
            uint revision = heldField.updateCount;
            await Until(() => Shader.GetGlobalFloat("_ParchmentBorderReady") > .5f, "political border distance");
            var borderField = (Texture2D)Shader.GetGlobalTexture("_ParchmentBorderDistance");
            Check(borderField && borderField.format == TextureFormat.R8 && borderField.width <= 512 &&
                borderField.height <= 256 && borderField.wrapModeU == TextureWrapMode.Repeat &&
                borderField.wrapModeV == TextureWrapMode.Clamp, "geographic political border field");
            uint borderRevision = borderField.updateCount;
            var hoverPoint = Point();
            using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = hoverPoint }))
            { move.target = viewport; viewport.SendEvent(move); }
            await Until(() => Focus().x > 0, "hover ink");
            MapClick();
            Check(Name() == top.Name && Focus().x == Focus().y, "top domain picks its displayed representative");
            Check(ui.Q("ecParchmentCard").ClassListContains("ec-has-region"), "selection card did not open");
            Check(type.GetField("parchmentPingMotion", Private).GetValue(app) != null, "click pulse did not start");
            await Settle();
            Check(ui.Q("ecParchmentPing").resolvedStyle.opacity < .01f &&
                ui.Q("ecParchmentCard").resolvedStyle.opacity > .99f, "click and panel animations did not settle while paused");
            Check(heldField.updateCount == revision, "hover/selection uploaded the world texture");
            Check(borderField.updateCount == borderRevision, "hover/selection rebuilt border distances");
            Snap("01-domain");
            Log($"Globe click: {top.Name} > {lord.Name} > {leaf.Name}; selected {Name()}, no texture upload.");
            var planField = type.GetField("aw3LabelPlan", Private);
            AW3MapLabelPlan Labels() => (AW3MapLabelPlan)planField.GetValue(app);
            type.GetField("aw3MapLabelsEnabled", Private).SetValue(app, true);
            type.GetMethod("SyncAW3Visibility", Private).Invoke(app, null);
            await Until(() => Labels()?.CountryLabels.Any(e => e.DisplayName == top.Name) == true, "fitted domain label");
            var oldPlan = Labels();
            var oldNames = oldPlan.CountryLabels.Where(e => e.DisplayName == top.Name).ToArray();
            w.TerritoryRevision++;
            await Until(() => heldField.updateCount != revision && !ReferenceEquals(Labels(), oldPlan) &&
                Labels()?.CountryLabels.Any(e => e.DisplayName == top.Name) == true, "refreshed claims and labels");
            Check(oldNames.SequenceEqual(Labels().CountryLabels.Where(e => e.DisplayName == top.Name)),
                "unchanged territory forced a second label fit");
            Check(Shader.GetGlobalTexture("_ParchmentBorderDistance") == borderField &&
                borderField.updateCount == borderRevision, "identical claims rebuilt the border field");
            nav.BeginTownView(loc, 15, app.CalendarDay);
            await Until(() => !nav.UsingShaderPreview, "regional full shader");
            await Settle();
            Snap("01-domain-region");
            MapClick();
            Check(Name() == lord.Name, "second click at the same coordinates must drill one level");
            await Settle(); Snap("02-vassals");
            Choose("ecParchmentDrill");
            Check(Name() == leaf.Name, "second level failed to separate the leaf");
            await Settle();
            Choose("ecParchmentBack");
            Check(Name() == lord.Name, "up must restore immediate lord");
            Choose("ecParchmentBack");
            Check(Name() == top.Name, "up must restore top domain");
            Choose("ecParchmentRealms"); Check(Name() == leaf.Name, "direct realm");
            Choose("ecParchmentCities"); Check(Name() == leaf.Capital.Name && Focus().w == (int)ParchmentLevel.Cities &&
                Focus().z == 0, "city jurisdiction and primary city stroke");
            await Settle(); Snap("05-cities");
            Choose("ecParchmentKingdomTitles"); Check(Name() == title.data.name, "kingdom title");
            await Settle(); Snap("03-title");
            Choose("ecParchmentEmpireTitles"); Check(Name() == core.name && Focus().w == (int)ParchmentLevel.EmpireTitles &&
                Focus().z == 1, "imperial legal core and paired kingdom subdivision strokes");
            var p0 = Point();
            Click(viewport, p0, p0 + new Vector2(12, 4));
            Check(Name() == core.name, "drag changed the selection");
            Choose("ecParchmentRealms");
            nav.BeginTownView(loc, 15, app.CalendarDay);
            await Until(() => !nav.UsingShaderPreview, "regional full shader");
            await Settle();
            MapClick();
            Check(Name() == leaf.Name, "regional pick disagrees with globe");
            var finalIndex = (ParchmentPoliticalMap)type.GetField("parchmentIndex", Private).GetValue(app);
            var expectedNames = finalIndex.Labels().CountryLabels.Select(e => e.DisplayName).ToArray();
            await Until(() => Labels()?.CountryLabels.Select(e => e.DisplayName).SequenceEqual(expectedNames) == true,
                "latest realm labels after rapid changes of political level");
            Snap("04-region");
            await CheckMovingClaims(app, w, map, viewport);
            type.GetMethod("ClearParchmentSelection", Private).Invoke(app, null);
            Check(Focus().y == 0 && !ui.Q("ecParchmentCard").ClassListContains("ec-has-region"), "clear selection");
            Choose("ecParchmentMap", ui.Q("ecRailList")[4]);
            await Settle();
            Check(layers.index == (int)MapLayer.Nations && app.Aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts,
                "ordinary civilization mode was changed");
            Check(ui.Q("ecParchmentLevels").resolvedStyle.display == DisplayStyle.None, "hidden after exit");
            Check(Shader.GetGlobalFloat("_ParchmentBorderReady") == 0 &&
                !Shader.GetGlobalTexture("_ParchmentBorderDistance"), "released political border field after exit");
            // Advance the calendar in the disposable world. The natural map should publish clouds for
            // the new date on return, while the parchment view never bakes an invisible weather sheet.
            layers.index = (int)MapLayer.Natural;
            ui.Q<Toggle>("clouds").value = true;
            var sky = map.Sky;
            await Until(() => map.VisibleLayer == MapLayer.Natural && sky.Ready &&
                Math.Abs(sky.PublishedCalendarDay - app.CalendarDay) < 1e-6, "visible weather");
            layers.index = (int)MapLayer.Ck3Atlas;
            await Until(() => map.VisibleLayer == MapLayer.Ck3Atlas, "paper before calendar advance");
            double published = sky.PublishedCalendarDay;
            app.World.Day += 1;
            int startFrame = Time.frameCount;
            await Until(() => Time.frameCount >= startFrame + 48, "hidden weather observation");
            Check(sky.PublishedCalendarDay == published, "hidden clouds consumed a new calendar bake");
            layers.index = (int)MapLayer.Natural;
            await Until(() => Math.Abs(sky.PublishedCalendarDay - app.CalendarDay) < 1e-6, "current weather on return");
            Log("PASS unchanged label fits reused, hidden cloud bake idle, natural clouds resumed at the current date.");
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            measuredCamera = Camera.main;
            previousTarget = measuredCamera.targetTexture;
            frameTarget = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            frameTarget.Create();
            measuredCamera.targetTexture = frameTarget;
            layers.index = (int)MapLayer.Ck3Atlas;
            map.CompleteLayerWarmup();
            nav.BeginTownView(loc, 80, app.CalendarDay);
            await Until(() => map.VisibleLayer == MapLayer.Ck3Atlas && !nav.UsingShaderPreview, "near-ground parchment");
            await CheckNearGroundWheel(app, measuredCamera, viewport, map);
            foreach (var layer in new[]{MapLayer.Nations, MapLayer.Ck3Atlas})
                foreach (bool local in new[]{false,true}) await CheckLabelMotion(app, w, layer, local);
            viewport.style.left = 80; viewport.style.right = 155; viewport.style.top = 45; viewport.style.bottom = 30;
            await Until(() => measuredCamera.pixelRect.xMin > 40 && measuredCamera.pixelWidth < Screen.width - 120, "inset camera viewport");
            Log($"Inset viewport {measuredCamera.pixelRect} on {Screen.width} × {Screen.height}");
            await CheckLabelMotion(app, w, MapLayer.Ck3Atlas, true, externalCapture: true);
            Snap("06-inset-capture");
            if (!Application.isBatchMode)
            {
                measuredCamera.targetTexture = null;
                await Settle();
                await CheckLabelMotion(app, w, MapLayer.Ck3Atlas, true, liveComposite: true);
                Log("PASS inset ink and motion on both the external capture target and the Game view.");
            }
            Check(failure == null, failure);
            Log("PASS real pointer hover, selection, repeated click, two drill levels, two back steps, five levels, drag, regional pick, clearance and prior political mode.");
            exitCode = 0;
        }
        catch (Exception e) { Log(e.ToString()); }
        finally
        {
            Application.logMessageReceived -= OnLog;
            if (measuredCamera) measuredCamera.targetTexture = previousTarget;
            if (frameTarget) { frameTarget.Release(); UnityEngine.Object.DestroyImmediate(frameTarget); }
            if (viewport != null)
            {
                viewport.style.left = left; viewport.style.right = right;
                viewport.style.top = topInset; viewport.style.bottom = bottom;
            }
            if (panel)
            {
                panel.targetTexture = previousPanelTarget;
                panel.clearColor = previousPanelClear; panel.colorClearValue = previousPanelColor;
            }
            QualitySettings.vSyncCount = previousVSync;
            Application.targetFrameRate = previousFrameRate;
            if (target) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            SessionState.EraseString(Key);
            EditorApplication.Exit(exitCode);
        }
    }

    delegate bool DrapeVertex(PlanetVector direction, float lift, out Vector3 position);

    // The disposable city's expansion must reach the picker and the visible textures together.
    static async Task CheckMovingClaims(FlatWorldApp app, EmpireWorld w, FlatMapRenderer map, VisualElement viewport)
    {
        var type = typeof(FlatWorldApp);
        var level = type.GetMethod("SetParchmentLevel", Private);
        void SetLevel(ParchmentLevel value) => level.Invoke(app, new object[] { value });
        var pick = type.GetMethod("ParchmentAt", Private);
        var sync = type.GetMethod("SyncCoreTerritory", Private);
        var index = type.GetField("parchmentIndex", Private);
        var owners = (Texture2D)map.Material.GetTexture("_OwnerTex");
        var cities = (Texture2D)map.Material.GetTexture("_CityTex");
        SetLevel(ParchmentLevel.Cities);
        int tile = -1;
        City claimant = null;
        for (int t = 0; t < w.TileCity.Length && tile < 0; t++)
        {
            if (w.TileCity[t] >= 0 || !w.Claimable(t)) continue;
            for (int d = 0; d < 4; d++)
            {
                int n = w.Map.Neighbor(t, d);
                if (n < 0 || w.TileCity[n] < 0 || !w.Cities[w.TileCity[n]].Alive) continue;
                tile = t; claimant = w.Cities[w.TileCity[n]]; break;
            }
        }
        Check(claimant != null, "free adjacent city frontier");
        ParchmentPoliticalMap.Region Pick() => (ParchmentPoliticalMap.Region)pick.Invoke(app, new object[] { w, tile });
        var point = viewport.worldBound.center;
        using (var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = point, button = 0 }))
        { down.target = viewport; viewport.SendEvent(down); }
        using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseDrag, mousePosition = point + Vector2.right * 8, button = 0 }))
        { move.target = viewport; viewport.SendEvent(move); }
        await Until(() => app.Navigation.IsPointerDragging, "dragged map");
        object paintedIndex = index.GetValue(app);
        uint ownerUploads = owners.updateCount, cityUploads = cities.updateCount;
        try
        {
            WorldOps.ClaimTile(w, claimant, tile);
            WorldOps.ReleaseTile(w, claimant, tile);
            WorldOps.ClaimTile(w, claimant, tile);
            double end = EditorApplication.timeSinceStartup + .85;
            do
            {
                sync.Invoke(app, null);
                Check(owners.updateCount == ownerUploads && cities.updateCount == cityUploads &&
                    ReferenceEquals(paintedIndex, index.GetValue(app)), "automatic political rebuild during drag");
                Check(Pick() == null, "picker got ahead of printed city frontier");
                await Awaitable.NextFrameAsync();
            } while (EditorApplication.timeSinceStartup < end);
        }
        finally
        {
            using var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = point + Vector2.right * 8, button = 0 });
            up.target = viewport; viewport.SendEvent(up);
        }
        await Until(() => owners.updateCount > ownerUploads, "latest combined claims after drag");
        uint settledOwners = owners.updateCount, settledCities = cities.updateCount;
        Check(settledCities > cityUploads && Pick()?.Entity == claimant, "printed and picked latest frontier");
        var pixels = owners.GetPixels32();
        Check(pixels[tile].a == 1 + (Pick().Ink - 1) % 255, "new city's ink in uploaded texture");
        await Settle();
        Check(owners.updateCount == settledOwners && cities.updateCount == settledCities, "redundant upload after release");

        // A wheel can start and the simulation can revise land in the same frame.
        using (var wheel = WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, mousePosition = point, delta = Vector2.up }))
        { wheel.target = viewport; viewport.SendEvent(wheel); }
        var zooming = typeof(FlatScrollNavigator).GetProperty("IsZoomMoving", Private);
        Check((bool)zooming.GetValue(app.Navigation), "wheel reached navigation");
        WorldOps.ReleaseTile(w, claimant, tile);
        type.GetField("lastCoreOwnersBuildTime", Private).SetValue(app, Time.realtimeSinceStartup - 1f);
        sync.Invoke(app, null);
        Check(owners.updateCount == settledOwners && Pick()?.Entity == claimant, "wheel must retain visible frontier");
        SetLevel(ParchmentLevel.Realms);
        Check(owners.updateCount > settledOwners && ((ParchmentPoliticalMap)index.GetValue(app)).Level == ParchmentLevel.Realms,
            "user's explicit political layer change must apply during zoom");
        Log("PASS drag combined three claim edits into one publication; owner/city textures and picking agreed. Wheel deferred automatic changes and applied explicit level change immediately.");
    }

    static async Task CheckNearGroundWheel(FlatWorldApp app, Camera camera, VisualElement viewport, FlatMapRenderer map)
    {
        var nav = app.Navigation;
        var project = (DrapeVertex)Delegate.CreateDelegate(typeof(DrapeVertex), nav,
            typeof(FlatScrollNavigator).GetMethod("TryDrapeCityVertex", Private));
        float lift = Mathf.Clamp(2 * Mathf.PI / app.World.Width * .0016f, .000001f, .00009f);
        int checkedVertices = 0;
        float maxError = 0;
        for (int y = 1; y < 8; y++)
        for (int x = 1; x < 12; x++)
        {
            var screen = new Vector2(camera.pixelRect.x + x * camera.pixelWidth / 12f,
                camera.pixelRect.y + y * camera.pixelHeight / 8f);
            if (!nav.TryGetPlanetLocation(screen, out var loc) ||
                !nav.TryTownSurface(loc, out var ground, out var axes)) continue;
            Check(project(PlanetCoordinateSystem.SurfaceNormal(loc), lift, out var point), "missing street-map vertex");
            Vector3 expected = ground + axes * (Vector3.up * lift);
            maxError = Mathf.Max(maxError, Vector3.Distance(camera.WorldToScreenPoint(expected), camera.WorldToScreenPoint(point)));
            checkedVertices++;
        }
        Check(checkedVertices >= 60 && maxError < .02f, $"street-map projection: {checkedVertices} vertices, {maxError:F4} px");
        var owner = (Texture2D)map.Material.GetTexture("_OwnerTex");
        for (int k = 0; k < 100; k++) await Awaitable.NextFrameAsync();
        var pointOnMap = viewport.worldBound.center;
        var input = new Event { type = EventType.ScrollWheel, mousePosition = pointOnMap };
        int renders = 0, events = 0;
        void CountFrame(Camera drawn) { if (drawn == camera) renders++; }
        void CountEvent(WheelEvent e) { events++; }
        Camera.onPostRender += CountFrame;
        viewport.RegisterCallback<WheelEvent>(CountEvent, TrickleDown.TrickleDown);
        try
        {
            const int n = 192;
            var times = new double[n];
            for (int round = 0; round < 4; round++)
            {
                int before = renders, beforeEvents = events;
                uint beforeUpload = owner.updateCount;
                float minimum = float.MaxValue, maximum = 0;
                long previous = Stopwatch.GetTimestamp();
                for (int k = 0; k < n; k++)
                {
                    if (k % 24 == 0)
                    {
                        input.delta = new Vector2(0, k % 48 == 0 ? -.3f : .3f);
                        using var wheel = WheelEvent.GetPooled(input);
                        wheel.target = viewport;
                        viewport.SendEvent(wheel);
                    }
                    await Awaitable.NextFrameAsync();
                    long now = Stopwatch.GetTimestamp();
                    times[k] = (now - previous) * 1000d / Stopwatch.Frequency;
                    previous = now;
                    minimum = Mathf.Min(minimum, nav.PixelsPerTile);
                    maximum = Mathf.Max(maximum, nav.PixelsPerTile);
                }
                Array.Sort(times);
                Log($"Wheel {round + 1}: {renders - before} frames, {events - beforeEvents} events, " +
                    $"P50 {times[n/2]:F2} P95 {times[(int)Math.Ceiling(n*.95)-1]:F2} P99 {times[(int)Math.Ceiling(n*.99)-1]:F2} " +
                    $"max {times[n-1]:F2} ms, {times.Count(t => t > 1000d/60)} over 16.67 ms, " +
                    $"{times.Count(t => t > 1000d/30)} over 33.33 ms.");
                Check(renders - before == n && events - beforeEvents == 8 && maximum - minimum > .15f &&
                    owner.updateCount == beforeUpload, "rendered wheel motion and stable territory upload");
            }
        }
        finally
        {
            Camera.onPostRender -= CountFrame;
            viewport.UnregisterCallback<WheelEvent>(CountEvent, TrickleDown.TrickleDown);
        }
        Log($"PASS city mesh matches terrain on {checkedVertices} samples, maximum error {maxError:F4} screen px.");
    }
}
