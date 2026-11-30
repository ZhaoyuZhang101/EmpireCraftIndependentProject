using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using EmpireCraft.Core;
using EmpireCraft.UI;
using Orbis.Flat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace EmpireCraft.EditorTools
{
    // Run in an isolated D3D11 batch Editor without -quit:
    // -executeMethod EmpireCraft.EditorTools.PoliticalMapDetailValidation.Run -mapDetailOut <directory>
    // Add -mapGestureBench to time UI events, -mapGestureWorld for the live 3D scene, and
    // -mapGestureReference <baseline directory> to check the baseline's displayed pixels and hit maps.
    // With -mapGestureWorld, -mapClosedOnly measures the same 3D renderer with the political maps closed.
    [InitializeOnLoad]
    public static class PoliticalMapDetailValidation
    {
        const string SessionKey = "EmpireCraft.PoliticalMapDetail.Out";
        const int PickerWidth = 336, PickerHeight = 128, HistoryWidth = 816, HistoryHeight = 336;
        const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly List<string> report = new List<string>();
        static readonly List<string> signatures = new List<string>();
        static readonly List<string> labelAnchors = new List<string>();
        static readonly HashSet<string> verifiedLabelPanels = new HashSet<string>();
        static readonly List<string> samples = new List<string> { "region\tmap\tgesture\tsample\tframeStep\tframeMs\tdispatchMs" };
        static IEnumerator<int> gestures;
        static bool gestureBench, closedOnly, labelsOnly, verifyOnly;
        static string referenceDirectory;
        static Camera worldCamera;
        static int worldWarmFrame, worldRenders;
        static int stage, frame, nextFrame, errors, failures, gainTile, lossTile;
        static double deadline;
        static string output;
        static VisualElement panelRoot;
        static RenderTexture panelTarget;
        static MapPicker picker;
        static HistoricalMapView history;
        static WorldData world;
        static TerritorySnapshot current, previous;
        static string region;
        static float centerX, centerY;
        const float Span = 16f; // The ordinary zoom limit of a 336 x 128 MapPicker.

        static PoliticalMapDetailValidation()
        {
            if (SessionState.GetString(SessionKey, "") != "") EditorApplication.update += Step;
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("This validator uses a dedicated batch Editor.");
            var args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-mapDetailOut");
            string folder = option >= 0 ? args[option + 1] : "ValidationOutput/PoliticalMapDetail";
            SessionState.SetString(SessionKey, Path.GetFullPath(folder));
            if (Array.IndexOf(args, "-mapGestureWorld") >= 0)
                EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.update -= Step;
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static void Step()
        {
            if (!EditorApplication.isPlaying || Time.frameCount == frame) return;
            frame = Time.frameCount;
            try
            {
                if (output == null)
                {
                    output = SessionState.GetString(SessionKey, "");
                    gestureBench = Array.IndexOf(Environment.GetCommandLineArgs(), "-mapGestureBench") >= 0;
                    closedOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-mapClosedOnly") >= 0;
                    var args = Environment.GetCommandLineArgs();
                    labelsOnly = Array.IndexOf(args, "-mapLabelProofOnly") >= 0;
                    verifyOnly = labelsOnly || Array.IndexOf(args, "-mapVerifyOnly") >= 0;
                    int referenceFlag = Array.IndexOf(args, "-mapGestureReference");
                    if (referenceFlag >= 0) referenceDirectory = args[referenceFlag + 1];
                    Directory.CreateDirectory(output);
                    deadline = EditorApplication.timeSinceStartup + 360;
                    Application.logMessageReceived += OnLog;
                    report.Add($"Unity={Application.unityVersion} GPU={SystemInfo.graphicsDeviceName} API={SystemInfo.graphicsDeviceType}");
                    if (gestureBench)
                        report.Add($"CPU={SystemInfo.processorType} workers={FlatWorkerPolicy.Resolve()} vSync={QualitySettings.vSyncCount} targetFrameRate={Application.targetFrameRate} panel=848x560");
                }
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Political map validation timed out.");
                if (stage == 0 && Array.IndexOf(Environment.GetCommandLineArgs(), "-mapGestureWorld") >= 0 && !worldCamera)
                {
                    var app = Object.FindFirstObjectByType<FlatWorldApp>();
                    if (!app || app.World == null || app.Busy || !Field<FlatMapRenderer>(app, "map").InitialSurfaceReady) return;
                    worldCamera = Field<Camera>(app, "viewCamera");
                    worldCamera.targetTexture = new RenderTexture(1280, 720, 24) { name = "Political map benchmark world" };
                    // Batch Mode has no Game view. Submit exactly one real camera pass per sampled Play frame.
                    worldCamera.enabled = false;
                    Camera.onPostRender += CountWorldPass;
                    var nav = Field<FlatScrollNavigator>(app, "navigation");
                    nav.SetGlobeSpinLocked(false, .5);
                    nav.Home(.5);
                    typeof(FlatScrollNavigator).GetField("zoom", InstanceFields).SetValue(nav, Field<float>(nav, "targetZoom"));
                    nav.Tick(0, .5);
                    nav.SetGlobeSpinLocked(true, .5);
                    worldWarmFrame = frame + 30;
                    report.Add($"worldScene=Orbis2DWorld seed={app.World.Seed} terrain={app.World.Preset} {app.World.Width}x{app.World.Height} simulationPaused={Field<bool>(app, "paused")} cameraTarget=1280x720 pos={worldCamera.transform.position:F4} rotation={worldCamera.transform.rotation:F4}");
                }
                if (worldCamera)
                {
                    worldCamera.Render();
                    if (frame < worldWarmFrame) return;
                }
                if (closedOnly)
                {
                    if (!worldCamera) throw new InvalidOperationException("-mapClosedOnly requires -mapGestureWorld.");
                    if (gestures == null) gestures = MeasureClosedWorld();
                    if (gestures.MoveNext()) return;
                    Check(errors == 0, $"Play mode Unity errors={errors}");
                    Finish();
                    return;
                }
                if (stage == 0)
                {
                    MakePanel();
                    world = FlatGenerator.Generate(256, 128, "ORBIS-2D-2026", TerrainPreset.Earth, CancellationToken.None,
                        Resource("Earth256"), Resource("EarthWater256"), Resource("EarthRivers"));
                    FlatGeographicSurface.Read(Resource("EarthGlobalStraitShore"), Resource("EarthOceanShore"),
                        Resource("EarthMajorLakes"), Resource("EarthLakeDetail"), Resource("EarthPolarCoast")).Attach(world);
                    // Includes mainland Greece, Crete, the Cyclades, Bosphorus, and western Turkey.
                    BuildViews("aegean", 146.75f, 91.35f);
                    nextFrame = frame + 4;
                    stage = 1;
                }
                else
                {
                    if (frame < nextFrame || picker.Root.contentRect.width < 300 || history.Root.contentRect.width < 800) return;
                    if (gestures == null)
                    {
                        CapturePanel();
                        CaptureDiff();
                        if (gestureBench) gestures = GestureBench();
                    }
                    if (gestures != null && gestures.MoveNext()) return;
                    gestures = null;
                    if (stage == 2)
                    {
                        Check(errors == 0, $"Play mode Unity errors={errors}");
                        Finish();
                        return;
                    }
                    world = FlatGenerator.Generate(64, 32, "political-map-coast-274", TerrainPreset.Archipelago, CancellationToken.None);
                    // Force both renderers across the date line. Pick the latitude with the most model coast.
                    int bestRow = 5, bestEdges = -1;
                    for (int y = 5; y < world.Height - 5; y++)
                    {
                        int edges = 0;
                        for (int dy = -3; dy <= 3; dy++)
                            for (int x = -8; x < 8; x++)
                                if (TileLand(world.Index(x, y + dy)) != TileLand(world.Index(x + 1, y + dy))) edges++;
                        if (edges > bestEdges) { bestEdges = edges; bestRow = y; }
                    }
                    BuildViews("archipelago-wrap", 0.5f, bestRow + 0.5f);
                    nextFrame = frame + 4;
                    stage = 2;
                }
            }
            catch (Exception e)
            {
                failures++;
                report.Add(e.ToString());
                Finish();
            }
        }

        static byte[] Resource(string name) => Resources.Load<TextAsset>("ORBIS/FlatWorld/" + name).bytes;

        static void CountWorldPass(Camera camera) { if (camera == worldCamera) worldRenders++; }

        static IEnumerator<int> MeasureClosedWorld()
        {
            var app = Object.FindFirstObjectByType<FlatWorldApp>();
            var nav = Field<FlatScrollNavigator>(app, "navigation");
            foreach (string pose in new[] { "globe", "local" })
            {
                if (pose == "local")
                {
                    var w = app.World;
                    int focus = w.Index(w.Width / 2, w.Height / 2);
                    while (focus < w.Count - 1 && w.Water[focus] != WaterKind.Land) focus++;
                    nav.Focus(focus, .5);
                    typeof(FlatScrollNavigator).GetField("zoom", InstanceFields).SetValue(nav, Field<float>(nav, "targetZoom"));
                    nav.Tick(0, .5);
                    for (int i = 0; i < 30 || nav.UsingShaderPreview; i++) yield return 0;
                    report.Add($"localFocusTile={focus} latitude={w.Latitude(focus):F3}");
                }
                Check(pose == "globe" ? nav.IsGlobe : nav.IsFlat, $"closed {pose} pos={worldCamera.transform.position:F5} rotation={worldCamera.transform.rotation:F5}");
                var durations = new double[90];
                int renders = worldRenders;
                int start = Time.frameCount;
                var timer = new Stopwatch();
                for (int i = 0; i < durations.Length; i++)
                {
                    timer.Restart();
                    yield return 0;
                    durations[i] = timer.Elapsed.TotalMilliseconds;
                    samples.Add(FormattableString.Invariant($"{pose}\tclosed\tidle\t{i}\t{Time.frameCount - start - i}\t{durations[i]:F4}\t0"));
                }
                Check(Time.frameCount - start == durations.Length && worldRenders - renders == durations.Length,
                    $"closed {pose} playFrames={Time.frameCount - start} worldRenders={worldRenders - renders}");
                report.Add($"closed {pose} idle n={durations.Length} frameMs[median,p95,max]={Distribution(durations)}");
                var rt = worldCamera.targetTexture;
                var tex = ReadPanel(new Rect(0, 0, rt.width, rt.height), rt);
                File.WriteAllBytes(Path.Combine(output, pose + ".png"), tex.EncodeToPNG());
                Object.Destroy(tex);
            }
        }

        static void MakePanel()
        {
            var panel = Object.Instantiate(Resources.Load<PanelSettings>("ORBIS/OrbisPanel"));
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("ORBIS/OrbisTheme");
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.scale = 1;
            panelTarget = new RenderTexture(848, 560, 24, RenderTextureFormat.ARGB32);
            panel.targetTexture = panelTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color32(34, 29, 26, 255);
            var ui = new GameObject("Political map validation panel").AddComponent<UIDocument>();
            ui.panelSettings = panel;
            panelRoot = ui.rootVisualElement;
            if (worldCamera)
            {
                var background = new Image { image = worldCamera.targetTexture, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
                panelRoot.Add(background);
                background.StretchToParentSize();
                var controls = new VisualElement();
                panelRoot.Add(controls);
                controls.StretchToParentSize();
                panelRoot = controls;
            }
            panelRoot.styleSheets.Add(Resources.Load<StyleSheet>("EmpireCraft/EmpireHudStyle"));
            panelRoot.style.unityFontDefinition = FontDefinition.FromFont(Orbis.OrbisSystemFont.Create());
            panelRoot.style.alignItems = Align.Center;
            panelRoot.style.justifyContent = Justify.Center;
        }

        static Rect Frame(int width, int height)
        {
            float h = Span * height / width;
            return new Rect(centerX - Span / 2, centerY - h / 2, Span, h);
        }

        static float WrappedOffset(int x) => Mathf.Repeat(x + 0.5f - centerX + world.Width / 2f, world.Width) - world.Width / 2f;
        static bool TileLand(int tile) => world.Water[tile] == WaterKind.Land || world.Water[tile] == WaterKind.River;

        static int Polity(int tile, bool past)
        {
            float dx = WrappedOffset(tile % world.Width), dy = tile / world.Width + 0.5f - centerY;
            if (dx < -5.5f) return -1;
            float border = Mathf.Sin(dy * 0.5f) + (past ? (dy > 0 ? 2.8f : -2.8f) : 0);
            return dx < border ? 0 : 1;
        }

        static int DryInteriorTile(int owner)
        {
            int bestTile = -1;
            float best = float.NegativeInfinity;
            for (int t = 0; t < world.Count; t++)
            {
                float dx = WrappedOffset(t % world.Width), dy = t / world.Width + 0.5f - centerY;
                if (Mathf.Abs(dx) > 6.5f || Mathf.Abs(dy) > 2f || !TileLand(t) || Polity(t, false) != owner || !GroundAt(t, 0, 0)) continue;
                int ground = 0;
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                        if (GroundAt(t, i * 0.22, j * 0.22)) ground++;
                float score = ground - 0.01f * Mathf.Abs(dx) - 0.01f * Mathf.Abs(dy);
                if (score > best) { best = score; bestTile = t; }
            }
            if (bestTile < 0) throw new InvalidOperationException("No dry polity interior found in the fixed validation view.");
            return bestTile;
        }

        static bool GroundAt(int tile, double dx, double dy) => FlatGeographicSurface.IsGroundAt(world, new FlatSeaPoint(
            (tile % world.Width + 0.5 + dx) * 360 / world.Width - 180,
            (tile / world.Width + 0.5 + dy) * 180 / world.Height - 90));

        static TerritorySnapshot Snapshot(bool past)
        {
            var s = new TerritorySnapshot
            {
                BoxX = (short)FMath.Wrap(Mathf.FloorToInt(centerX) - 12, world.Width),
                BoxY = (short)Mathf.Clamp(Mathf.FloorToInt(centerY) - 6, 0, world.Height - 13),
                BoxW = 24, BoxH = 13, Month = past ? 12 : 24
            };
            foreach (var relation in new[] { MapRelationKind.Ocean, MapRelationKind.Unclaimed, MapRelationKind.CoreDirect, MapRelationKind.Neighbor })
                s.Palette.Add(new SnapshotPolityEntry
                {
                    Relation = relation, PolityId = s.Palette.Count - 2, RealmId = s.Palette.Count - 2,
                    NameAtTime = relation == MapRelationKind.CoreDirect ? "西国" : relation == MapRelationKind.Neighbor ? "东国" : "",
                    SubRoleLabel = relation.ToString()
                });
            var grid = new byte[s.BoxW * s.BoxH];
            for (int i = 0; i < grid.Length; i++)
            {
                int tile = world.Index(s.BoxX + i % s.BoxW, s.BoxY + i / s.BoxW);
                if (!TileLand(tile)) continue;
                grid[i] = (byte)(Polity(tile, past) + 2);
                if (past && tile == gainTile) grid[i] = 3;
                if (past && tile == lossTile) grid[i] = 2;
                if (grid[i] != 2) continue;
                s.DirectTiles++;
                if (s.CapitalTile < 0 && Mathf.Abs(WrappedOffset(tile % world.Width) + 3f) < 1.2f &&
                    Mathf.Abs(tile / world.Width + 0.5f - centerY) < 2.4f) s.CapitalTile = tile;
            }
            s.RleRuns = TerritorySnapshot.EncodeRle(grid);
            return s;
        }

        static void BuildViews(string name, float x, float y)
        {
            panelRoot.Clear();
            if (picker != null) Object.Destroy(picker.Texture);
            history?.Dispose();
            region = name;
            centerX = x;
            centerY = y;
            gainTile = DryInteriorTile(0);
            lossTile = DryInteriorTile(1);
            current = Snapshot(false);
            previous = Snapshot(true);
            report.Add(FormattableString.Invariant($"{region} world={world.Width}x{world.Height} seed={world.Seed} center={x:F2},{y:F2} widthTiles={Span:F1} year={current.Month / 12}"));
            var prevGrid = previous.DecodeGrid();
            var newGrid = current.DecodeGrid();
            byte Old(int t) => previous.SampleAtWorldTile(prevGrid, world.Width, t % world.Width, t / world.Width);
            byte Now(int t) => current.SampleAtWorldTile(newGrid, world.Width, t % world.Width, t / world.Width);
            int originalGains = 0, originalLosses = 0, archiveGains = 0, archiveLosses = 0;
            var viewport = Frame(HistoryWidth, HistoryHeight);
            for (int t = 0; t < world.Count; t++)
            {
                if (Mathf.Abs(WrappedOffset(t % world.Width)) >= Span / 2 ||
                    !viewport.Contains(new Vector2(centerX + WrappedOffset(t % world.Width), t / world.Width + 0.5f)) ||
                    !TileLand(t) || !GroundAt(t, 0, 0)) continue;
                bool first = Polity(t, true) == 0, last = Polity(t, false) == 0;
                if (!first && last) originalGains++;
                if (first && !last) originalLosses++;
                if (Old(t) != 2 && Now(t) == 2) archiveGains++;
                if (Old(t) == 2 && Now(t) != 2) archiveLosses++;
            }
            Check(Old(gainTile) == 3 && Now(gainTile) == 2 && Old(lossTile) == 2 && Now(lossTile) == 3,
                $"{region} dry-center changes original={originalGains} gain/{originalLosses} loss; RLE={archiveGains} gain/{archiveLosses} loss; control tiles={gainTile}/{lossTile}");
            // The reflection fallbacks keep the original coastline fixture usable on the earlier release.
            var cold = Stopwatch.StartNew();
            var pc = typeof(MapPicker).GetConstructor(new[] { typeof(WorldData), typeof(int), typeof(int), typeof(int) });
            picker = pc == null ? new MapPicker(world.Width, world.Height, PickerWidth, PickerHeight, 4)
                : (MapPicker)pc.Invoke(new object[] { world, PickerWidth, PickerHeight, 4 });
            picker.IsWater = t => !TileLand(t);
            picker.KeyAt = t => Polity(t, false);
            picker.DataRevision = 1;
            picker.LookOf = key => new MapPicker.Look
            {
                Fill = key == 0 ? new Color32(138, 172, 126, 255) : new Color32(197, 140, 99, 255),
                Label = key == 0 ? "西国" : "东国", Clickable = true,
                CapitalTilePlusOne = key == 0 ? current.CapitalTile + 1 : 0
            };
            if (gestureBench)
            {
                // Live national maps distinguish both city and country boundaries.
                picker.SubKeyAt = tile => picker.KeyAt(tile) < 0 ? -1 : picker.KeyAt(tile) * 2 + ((tile % world.Width / 3 + tile / world.Width / 3) & 1);
                picker.KeyFromSubKey = city => city / 2;
                picker.Redraw(); // The normal first open starts with ShowAll.
                report.Add(FormattableString.Invariant($"{region} overview coldOpenMs={cold.Elapsed.TotalMilliseconds:F3}"));
            }
            Rect pframe = Frame(PickerWidth, PickerHeight);
            SetFrame(picker, "x0", "y0", "rw", "rh", pframe);
            double firstPicker = TimeMs(picker.ForceRedraw);
            double warmPicker = TimeMs(picker.ForceRedraw, 3);
            double cachedPicker = TimeMs(picker.Redraw, 7);
            SaveTexture(picker.Texture, "overview");
            var pickerKeys = Field<int[]>(picker, "keys");
            CheckCoast("overview", picker.Texture, pframe, i => pickerKeys[i] != -2);

            cold.Restart();
            var hc = typeof(HistoricalMapView).GetConstructor(new[] { typeof(int), typeof(int), typeof(int), typeof(int),
                typeof(int), typeof(bool), typeof(bool), typeof(WorldData) });
            history = hc == null ? new HistoricalMapView(world.Width, world.Height, HistoryWidth, HistoryHeight, 1, true, false)
                : (HistoricalMapView)hc.Invoke(new object[] { world.Width, world.Height, HistoryWidth, HistoryHeight, 1, true, false, world });
            history.SetSnapshot(current, null, false);
            if (gestureBench) report.Add(FormattableString.Invariant($"{region} history coldOpenMs={cold.Elapsed.TotalMilliseconds:F3}"));
            Rect hframe = Frame(HistoryWidth, HistoryHeight);
            var local = new Rect(Mathf.Repeat(hframe.x - current.BoxX, world.Width), hframe.y - current.BoxY, hframe.width, hframe.height);
            SetFrame(history, "viewX", "viewY", "viewW", "viewH", local);
            double firstHistory = TimeMs(history.Redraw);
            double warmHistory = TimeMs(history.Redraw, 3);
            var tex = Field<Texture2D>(history, "texture");
            SaveTexture(tex, "history");
            var keys = Field<byte[]>(history, "hitKeys");
            CheckCoast("history", tex, hframe, i => keys[i] != 0);
            report.Add(FormattableString.Invariant($"{region} renderMs pickerFirst={firstPicker:F2} pickerForcedRepeat={warmPicker:F2} pickerRevisionSkip={cachedPicker:F3} historyView={firstHistory:F2} historyRepeat={warmHistory:F2} terrainConstructors={pc != null}/{hc != null}"));
            AddTitle("天下简图");
            panelRoot.Add(picker.Root);
            AddTitle("历史疆域 · 第 2 年");
            panelRoot.Add(history.Root);
        }

        static void SetFrame(object map, string x, string y, string w, string h, Rect view)
        {
            var type = map.GetType();
            type.GetField(x, InstanceFields).SetValue(map, view.x);
            type.GetField(y, InstanceFields).SetValue(map, view.y);
            type.GetField(w, InstanceFields).SetValue(map, view.width);
            type.GetField(h, InstanceFields).SetValue(map, view.height);
        }

        static T Field<T>(object map, string name) => (T)map.GetType().GetField(name, InstanceFields).GetValue(map);

        static IEnumerator<int> GestureBench()
        {
            history.SetSnapshot(current, null, false, preserveView: true);
            yield return 0;
            foreach (bool overview in new[] { true, false })
            {
                var root = overview ? picker.Root : history.Root;
                var center = root.LocalToWorld(root.contentRect.center);
                SendInput(root, EventType.MouseDown, center);
                yield return 0;
                foreach (var step in TimedGesture(overview, center, true)) yield return step;
                CheckGestureView(overview, "pan-held");
                SendInput(root, EventType.MouseUp, center + PanOffset(47));
                yield return 0;
                CheckGestureView(overview, "pan-released");
                yield return 0;
                foreach (var step in TimedGesture(overview, center, false)) yield return step;
                CheckGestureView(overview, "wheel");
                yield return 0;
                SendInput(root, EventType.MouseDown, center);
                yield return 0;
                foreach (var step in TimedGesture(overview, center, true, 3)) yield return step;
                CheckGestureView(overview, "burst-pan-held");
                SendInput(root, EventType.MouseUp, center + PanOffset(23));
                yield return 0;
                CheckGestureView(overview, "burst-pan-released");
                if (overview)
                {
                    foreach (var step in ProveNameplatePlacement()) yield return step;
                    if (labelsOnly) yield break;
                }
                yield return 0;
                foreach (var step in TimedGesture(overview, center, false, 3)) yield return step;
                CheckGestureView(overview, "burst-wheel");
                yield return 0;
            }

            // Permit the ordinary data-revision debounce to elapse before asking the visible views to refresh.
            double ready = Time.realtimeSinceStartupAsDouble + .5;
            while (Time.realtimeSinceStartupAsDouble < ready) yield return 0;
            var oldPicker = Fingerprint(true, picker);
            var oldHistory = Fingerprint(false, history);
            picker.KeyAt = tile => { int key = Polity(tile, false); return key < 0 ? key : 1 - key; };
            picker.DataRevision++;
            picker.Redraw();
            history.SetSnapshot(previous, current, false, preserveView: true);
            yield return 0;
            var revisedPicker = CheckGestureView(true, "ownership");
            var revisedHistory = CheckGestureView(false, "archive-diff");
            Check(revisedPicker.hits != oldPicker.hits && revisedHistory.hits != oldHistory.hits, region + " country and archive revisions change both hit maps");

            var edit = FlatLocalTerrainBrush.Apply(world, gainTile, 2, FlatBrushMode.SetHeight, -2200);
            picker.Redraw();
            history.SetSnapshot(previous, current, false, preserveView: true);
            yield return 0;
            var editedPicker = CheckGestureView(true, "brush");
            var editedHistory = CheckGestureView(false, "brush");
            Check(edit.AnyChanged && editedPicker.hits != revisedPicker.hits && editedHistory.hits != revisedHistory.hits,
                $"{region} local terrain brush changedTiles={edit.ChangedTiles} revision={world.EffectiveTerrainRevision} changes both hit maps");
            CheckLiveClicks();
        }

        static void CheckLiveClicks()
        {
            var keys = Field<int[]>(picker, "keys");
            var hits = Field<byte[]>(history, "hitKeys");
            var archive = Field<TerritorySnapshot>(history, "activeSnap");
            int picked = -1, background = 0;
            picker.Pick = history.OnPickPolity = id => picked = id;
            history.OnMapClick = () => background++;
            foreach (bool overview in new[] { true, false })
            foreach (bool sea in new[] { false, true })
            {
                picked = -1; background = 0;
                int w = overview ? picker.Texture.width : HistoryWidth, h = overview ? picker.Texture.height : HistoryHeight;
                int p = overview ? Array.FindIndex(keys, key => sea ? key == -2 : key >= 0)
                                 : Array.FindIndex(hits, key => sea ? key == 0 : key >= 2);
                if (p < 0) { Check(false, $"{region} missing click target overview={overview} sea={sea}"); continue; }
                var root = overview ? picker.Root : history.Root;
                float x = (p % w + .5f) / w, y = 1f - (p / w + .5f) / h;
                var local = overview ? new Vector2(2 + x * PickerWidth, 2 + y * PickerHeight)
                    : root.contentRect.min + new Vector2(x * root.contentRect.width, y * root.contentRect.height);
                var pointer = root.LocalToWorld(local);
                SendInput(root, EventType.MouseDown, pointer);
                SendInput(root, EventType.MouseUp, pointer);
                int expected = sea ? -1 : overview ? keys[p] : archive.Palette[hits[p]].PolityId;
                Check(picked == expected && background == (!overview && sea ? 1 : 0),
                    $"{region} {(overview ? "overview" : "history")} {(sea ? "sea" : "polity")} click after edits picked={picked} expected={expected} background={background}");
            }
        }

        static Vector2 PanOffset(int index)
        {
            int n = index + 1;
            return new Vector2(n <= 24 ? 5 * n : 120 - 4 * (n - 24), n <= 24 ? n : 24 - 2 * (n - 24));
        }

        static IEnumerable<int> TimedGesture(bool overview, Vector2 center, bool pan, int eventsPerFrame = 1)
        {
            var root = overview ? picker.Root : history.Root;
            string map = overview ? "overview" : "history", gesture = pan ? "pan" : "wheel";
            if (eventsPerFrame > 1) gesture = "burst-" + gesture;
            int count = eventsPerFrame > 1 ? 24 : (pan ? 48 : 36), changes = 0, skipped = 0, firstRender = worldRenders;
            var frames = new double[count];
            var dispatch = new double[count];
            var timer = new Stopwatch();
            for (int i = 0; i < count; i++)
            {
                Rect before = GestureView(overview);
                int startFrame = Time.frameCount;
                timer.Restart();
                for (int j = 1; j <= eventsPerFrame; j++)
                {
                    if (pan)
                        SendInput(root, EventType.MouseDrag, center + Vector2.Lerp(PanOffset(i - 1), PanOffset(i), (float)j / eventsPerFrame));
                    else
                        SendInput(root, EventType.ScrollWheel, center, (eventsPerFrame > 1 ? i % 2 == 0 : i % 4 < 2) ? 1 : -1);
                }
                dispatch[i] = timer.Elapsed.TotalMilliseconds;
                yield return 0; // Include the player loop, UI Toolkit render and the live world camera pass.
                frames[i] = timer.Elapsed.TotalMilliseconds;
                int step = Time.frameCount - startFrame;
                if (step != 1) skipped++;
                if (GestureView(overview) != before) changes++;
                if (!verifyOnly) samples.Add(FormattableString.Invariant($"{region}\t{map}\t{gesture}\t{i}\t{step}\t{frames[i]:F4}\t{dispatch[i]:F4}"));
            }
            Check(changes == count && skipped == 0 && (!worldCamera || worldRenders - firstRender == count),
                $"{region} {map} {gesture} changedCameras={changes}/{count} nonconsecutiveFrameIntervals={skipped} worldRenders={worldRenders - firstRender}");
            if (!verifyOnly) report.Add($"{region} {map} {gesture} n={count} eventsPerFrame={eventsPerFrame} frameMs[median,p95,max]={Distribution(frames)} dispatchMs[median,p95,max]={Distribution(dispatch)}");
        }

        static string Distribution(double[] values)
        {
            Array.Sort(values);
            double median = (values[(values.Length - 1) / 2] + values[values.Length / 2]) * .5;
            return FormattableString.Invariant($"{median:F3},{values[(int)Math.Ceiling(values.Length * .95) - 1]:F3},{values[values.Length - 1]:F3}");
        }

        static void SendInput(VisualElement root, EventType type, Vector2 panelPoint, int wheel = 0)
        {
            var picked = root.panel.Pick(panelPoint);
            if (picked != root && (picked == null || !root.Contains(picked)))
                throw new InvalidOperationException($"Pointer at {panelPoint} missed {root.worldBound}; hit {picked?.name}.");
            var input = new Event { type = type, mousePosition = panelPoint, button = 0, clickCount = 1, delta = new Vector2(0, wheel) };
            EventBase ev;
            switch (type)
            {
                case EventType.MouseDown: ev = PointerDownEvent.GetPooled(input); break;
                case EventType.MouseDrag: ev = PointerMoveEvent.GetPooled(input); break;
                case EventType.MouseUp: ev = PointerUpEvent.GetPooled(input); break;
                default: ev = WheelEvent.GetPooled(input); break;
            }
            using (ev) { ev.target = picked; picked.SendEvent(ev); }
        }

        static Rect GestureView(bool overview) => overview
            ? new Rect(Field<float>(picker, "x0"), Field<float>(picker, "y0"), Field<float>(picker, "rw"), Field<float>(picker, "rh"))
            : new Rect(Field<float>(history, "viewX"), Field<float>(history, "viewY"), Field<float>(history, "viewW"), Field<float>(history, "viewH"));

        static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        static string KeyDigest(Array keys)
        {
            var bytes = new byte[Buffer.ByteLength(keys)];
            Buffer.BlockCopy(keys, 0, bytes, 0, bytes.Length);
            return Digest(bytes);
        }

        static void RecordNameplates(MapPicker cold)
        {
            var canvas = Field<VisualElement>(picker, "image").worldBound;
            var seen = new List<Rect>();
            var printed = new HashSet<string>();
            foreach (var label in Field<List<Label>>(picker, "labelPool"))
            {
                if (label.resolvedStyle.display == DisplayStyle.None) continue;
                var fresh = Field<List<Label>>(cold, "labelPool").Find(item => item.text == label.text && item.style.display.value != DisplayStyle.None);
                var box = label.worldBound;
                var anchor = new Vector2(label.style.left.value.value, label.style.top.value.value);
                int px = Mathf.Clamp(Mathf.RoundToInt(anchor.x * 2), 0, picker.Texture.width - 1);
                int py = Mathf.Clamp(Mathf.RoundToInt((PickerHeight - anchor.y) * 2), 0, picker.Texture.height - 1);
                int owner = picker.LookOf(0).Label == label.text ? 0 : 1;
                var keys = Field<int[]>(picker, "keys");
                int key = keys[py * picker.Texture.width + px], gridCells = 0;
                foreach (int k in Field<int[]>(picker, "gKey")) if (k == owner) gridCells++;
                var cache = Field<System.Collections.IDictionary>(picker, "anchorCache");
                var geo = cache[owner];
                float wx = (float)geo.GetType().GetField("wx").GetValue(geo), wy = (float)geo.GetType().GetField("wy").GetValue(geo);
                var view = GestureView(true);
                int gx = Mathf.Clamp((int)(Mathf.Repeat(wx - view.x, world.Width) / view.width * (PickerWidth / 2)), 0, PickerWidth / 2 - 1);
                int gy = Mathf.Clamp((int)((wy - view.y) / view.height * (PickerHeight / 2)), 0, PickerHeight / 2 - 1);
                int anchorOwner = Field<int[]>(picker, "gKey")[gy * (PickerWidth / 2) + gx];
                bool atEdge = box.xMin - canvas.xMin < 4 || canvas.xMax - box.xMax < 4 || box.yMin - canvas.yMin < 3 || canvas.yMax - box.yMax < 3;
                // UI Toolkit keeps edge labels inside the frame. Verify the geographic anchor and actual owned
                // texels under the visible text if this pushes its centre over a neighbouring country.
                bool overCountry = key == owner;
                if (!overCountry && (atEdge || gridCells < 10))
                {
                    var origin = box.min - canvas.min;
                    for (int y = Mathf.Max(0, Mathf.CeilToInt(origin.y * 2)); !overCountry && y < Mathf.Min(picker.Texture.height, (origin.y + box.height) * 2); y++)
                        for (int x = Mathf.Max(0, Mathf.CeilToInt(origin.x * 2)); x < Mathf.Min(picker.Texture.width, (origin.x + box.width) * 2); x++)
                            if (keys[(picker.Texture.height - y - 1) * picker.Texture.width + x] == owner) { overCountry = true; break; }
                }
                bool legal = fresh != null && printed.Add(label.text) && overCountry && anchorOwner == owner &&
                    canvas.Contains(box.min) && canvas.Contains(box.max) && !seen.Exists(r => r.Overlaps(box));
                Check(legal, $"{region} label {label.text} live={anchor:F3} fresh=({fresh?.style.left.value.value:F3},{fresh?.style.top.value.value:F3}) visible={box.size:F2} centreKey={key} geographicAnchorKey={anchorOwner} atEdge={atEdge} ownedGridCells={gridCells} overCountry={overCountry}");
                seen.Add(box);
                labelAnchors.Add(FormattableString.Invariant($"{region}\t{label.text}\t{anchor.x:R}\t{anchor.y:R}\t{fresh?.style.left.value.value:R}\t{fresh?.style.top.value.value:R}"));
            }
            Check(printed.SetEquals(new[] { "西国", "东国" }), region + " both country nameplates are visible");
        }

        static IEnumerable<int> ProveNameplatePlacement()
        {
            if (referenceDirectory == null) yield break;
            string key = region + "-overview-burst-pan-released";
            string held = region + "-overview-burst-pan-held";
            string[] before = Array.Find(File.ReadAllLines(Path.Combine(referenceDirectory, "gesture-signatures.tsv")), s => s.StartsWith(key + "\t")).Split('\t');
            string[] after = signatures.Find(s => s.StartsWith(key + "\t")).Split('\t');
            if (before[4] == after[4]) yield break;
            var labels = Field<List<Label>>(picker, "labelPool");
            var saved = new Dictionary<Label, Vector2>();
            foreach (var row in File.ReadAllLines(Path.Combine(referenceDirectory, "label-anchors.tsv")))
            {
                var fields = row.Split('\t');
                if (fields[0] != region) continue;
                var label = labels.Find(item => item.text == fields[1] && item.resolvedStyle.display != DisplayStyle.None);
                if (label == null) throw new InvalidOperationException("Missing reference nameplate " + fields[1]);
                saved.Add(label, new Vector2(label.style.left.value.value, label.style.top.value.value));
                label.style.left = float.Parse(fields[2], CultureInfo.InvariantCulture);
                label.style.top = float.Parse(fields[3], CultureInfo.InvariantCulture);
            }
            yield return 0;
            yield return 0;
            var canvas = Field<VisualElement>(picker, "image");
            var atOldAnchors = ReadCanvas(canvas);
            string oldHash = Digest(atOldAnchors.GetRawTextureData());
            SaveTexture(atOldAnchors, "overview-at-original-labels-panel");
            Object.Destroy(atOldAnchors);
            foreach (var item in saved) { item.Key.style.left = item.Value.x; item.Key.style.top = item.Value.y; }
            yield return 0;
            yield return 0;
            var atCurrentAnchors = ReadCanvas(canvas);
            string restored = Digest(atCurrentAnchors.GetRawTextureData());
            Object.Destroy(atCurrentAnchors);
            string[] heldState = signatures.Find(s => s.StartsWith(held + "\t")).Split('\t');
            bool stable = heldState[1] == after[1] && heldState[4] == after[4];
            bool exact = saved.Count == 2 && oldHash == before[4] && restored == after[4] && stable;
            Check(exact, $"{region} label placement restored original full panel={oldHash == before[4]} candidate full panel={restored == after[4]} held/released stable={stable}");
            if (exact) { verifiedLabelPanels.Add(held); verifiedLabelPanels.Add(key); }
        }

        static (string rgba, string hits) Fingerprint(bool overview, object view)
        {
            string rgba = Digest(Field<Texture2D>(view, "texture").GetRawTextureData());
            string hits = overview ? KeyDigest(Field<int[]>(view, "keys")) + "/" + KeyDigest(Field<int[]>(view, "subKeys"))
                                   : KeyDigest(Field<byte[]>(view, "hitKeys"));
            return (rgba, hits);
        }

        static (string rgba, string hits) CheckGestureView(bool overview, string phase)
        {
            var view = GestureView(overview);
            var texture = overview ? picker.Texture : Field<Texture2D>(history, "texture");
            var actual = Fingerprint(overview, overview ? (object)picker : history);
            (string rgba, string hits) cold;
            if (overview)
            {
                var fresh = (MapPicker)Activator.CreateInstance(typeof(MapPicker), world, PickerWidth, PickerHeight, 4);
                fresh.IsWater = picker.IsWater;
                fresh.KeyAt = picker.KeyAt;
                fresh.LookOf = picker.LookOf;
                fresh.SubKeyAt = picker.SubKeyAt;
                fresh.KeyFromSubKey = picker.KeyFromSubKey;
                fresh.DataRevision = picker.DataRevision;
                SetFrame(fresh, "x0", "y0", "rw", "rh", view);
                fresh.ForceRedraw();
                cold = Fingerprint(true, fresh);
                if (phase == "burst-pan-released") RecordNameplates(fresh);
                Object.Destroy(fresh.Texture);
            }
            else
            {
                var fresh = (HistoricalMapView)Activator.CreateInstance(typeof(HistoricalMapView), world.Width, world.Height, HistoryWidth, HistoryHeight, 1, true, false, world);
                fresh.SetSnapshot(Field<TerritorySnapshot>(history, "activeSnap"), Field<TerritorySnapshot>(history, "compareSnap"), false);
                SetFrame(fresh, "viewX", "viewY", "viewW", "viewH", view);
                fresh.Redraw();
                cold = Fingerprint(false, fresh);
                fresh.Dispose();
            }
            string map = overview ? "overview" : "history", key = region + "-" + map + "-" + phase;
            var canvas = overview ? Field<VisualElement>(picker, "image") : Field<VisualElement>(history, "canvas");
            var box = canvas.worldBound;
            bool visible = box.width >= (overview ? PickerWidth : HistoryWidth - 4) && box.height >= (overview ? PickerHeight : HistoryHeight - 4)
                && box.xMin >= 0 && box.yMin >= 0 && box.xMax <= panelTarget.width && box.yMax <= panelTarget.height;
            Check(actual == cold && visible && canvas.resolvedStyle.backgroundImage.texture == texture &&
                texture.width == (overview ? 2 * PickerWidth : HistoryWidth) && texture.height == (overview ? 2 * PickerHeight : HistoryHeight)
                && texture.filterMode == (overview ? FilterMode.Bilinear : FilterMode.Point), key + $" coldRGBA={actual.rgba == cold.rgba} coldHitMap={actual.hits == cold.hits} visible={visible}");
            var crop = ReadCanvas(canvas);
            SaveTexture(texture, map + "-" + phase);
            SaveTexture(crop, map + "-" + phase + "-panel");
            // Keep the cold reference even if the baseline itself exposes a stale held-drag frame.
            string screen = actual == cold ? Digest(crop.GetRawTextureData()) : "stale";
            signatures.Add(FormattableString.Invariant($"{key}\t{view.x:R},{view.y:R},{view.width:R},{view.height:R}\t{cold.rgba}\t{cold.hits}\t{screen}"));
            Object.Destroy(crop);
            return actual;
        }

        static void CheckCoast(string view, Texture2D tex, Rect frameRect, Func<int, bool> displayedLand)
        {
            int samples = 0, land = 0, excess = 0, missing = 0;
            // Sample the separate navigation/picking entry point directly at the centres of the rendered texels.
            for (int py = 1; py < tex.height; py += 3)
                for (int px = 1; px < tex.width; px += 3)
                {
                    float x = frameRect.x + (px + 0.5f) * frameRect.width / tex.width;
                    float y = frameRect.y + (py + 0.5f) * frameRect.height / tex.height;
                    var point = new FlatSeaPoint(Mathf.Repeat(x, world.Width) * 360.0 / world.Width - 180,
                        y * 180.0 / world.Height - 90);
                    bool ground = FlatGeographicSurface.IsGroundAt(world, point);
                    bool shown = displayedLand(py * tex.width + px);
                    if (ground) land++;
                    if (ground && !shown) missing++;
                    if (!ground && shown) excess++;
                    samples++;
                }
            double error = 100.0 * (excess + missing) / samples;
            Check(land > samples / 20 && land < 19 * samples / 20 && error < 1,
                FormattableString.Invariant($"{region} {view} {tex.width}x{tex.height} sampled={samples} ground={land} falseLand={excess} missingLand={missing} errorPercent={error:F3} limit=1.000"));
            if (world.Preset == TerrainPreset.Earth)
            {
                // These specific islands and open channels are also checked independently of the runtime terrain sampler.
                var places = new (string name, double lon, double lat, bool land)[]
                {
                    ("Naxos", 25.48, 37.09, true), ("Mykonos", 25.36, 37.455, true),
                    ("Rhodes", 27.96, 36.20, true), ("Crete", 24.91, 35.22, true),
                    ("Paros Strait", 25.305, 37.07, false), ("Sea of Crete", 25.20, 35.86, false),
                    ("Gulf of Kalloni", 26.25, 39.18, false)
                };
                var missed = new List<string>();
                foreach (var p in places)
                {
                    int px = (int)Math.Floor(((p.lon + 180) * world.Width / 360 - frameRect.x) / frameRect.width * tex.width);
                    int py = (int)Math.Floor(((p.lat + 90) * world.Height / 180 - frameRect.y) / frameRect.height * tex.height);
                    if (displayedLand(py * tex.width + px) != p.land) missed.Add(p.name);
                }
                Check(missed.Count == 0, $"{region} {view} named island/channel checks={places.Length - missed.Count}/{places.Length} missed=[{string.Join(", ", missed)}]");
            }
        }

        static void CaptureDiff()
        {
            history.SetSnapshot(current, previous, false, preserveView: true);
            Texture2D tex = Field<Texture2D>(history, "texture");
            SaveTexture(tex, "history-diff");
            var keys = Field<byte[]>(history, "hitKeys");
            int gain = 0, loss = 0, water = 0;
            var colors = tex.GetPixels32();
            for (int i = 0; i < colors.Length; i++)
            {
                var c = colors[i];
                bool plus = c.r == 66 && c.g == 218 && c.b == 164;
                bool minus = (c.r == 176 && c.g == 70 && c.b == 70) || (c.r == 68 && c.g == 36 && c.b == 40);
                if (plus) gain++;
                if (minus) loss++;
                if ((plus || minus) && keys[i] == 0) water++;
            }
            Check(gain > 0 && loss > 0 && water == 0, $"{region} historical gainPixels={gain} lossPixels={loss} diffOnWater={water}");
        }

        static void AddTitle(string text)
        {
            var title = new Label(text);
            title.style.color = (Color)new Color32(233, 213, 177, 255);
            title.style.fontSize = 17;
            title.style.marginTop = 5;
            title.style.marginBottom = 3;
            panelRoot.Add(title);
        }

        static Texture2D ReadPanel(Rect rect, RenderTexture source = null)
        {
            var old = RenderTexture.active;
            var tex = new Texture2D((int)rect.width, (int)rect.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = source ? source : panelTarget;
                tex.ReadPixels(rect, 0, 0);
                tex.Apply(false, false);
                return tex;
            }
            finally { RenderTexture.active = old; }
        }

        static Texture2D ReadCanvas(VisualElement canvas)
        {
            var box = canvas.worldBound;
            return ReadPanel(new Rect(Mathf.Round(box.xMin), panelTarget.height - Mathf.Round(box.yMax), Mathf.Round(box.width), Mathf.Round(box.height)));
        }

        static void CapturePanel()
        {
            CheckPointerHits();
            var tex = ReadPanel(new Rect(0, 0, panelTarget.width, panelTarget.height));
            try
            {
                SaveTexture(tex, "play-panel");
                var samples = new HashSet<int>();
                var colors = tex.GetPixels32();
                for (int i = 0; i < colors.Length; i += 257)
                {
                    var c = colors[i];
                    samples.Add((c.r << 16) | (c.g << 8) | c.b);
                }
                Check(samples.Count >= 12, $"{region} D3D panel visible sampledColors={samples.Count} playFrame={Time.frameCount}");
            }
            finally { Object.Destroy(tex); }
        }

        static void CheckPointerHits()
        {
            var keys = Field<int[]>(picker, "keys");
            var hit = typeof(MapPicker).GetMethod("KeyUnder", InstanceFields);
            int width = picker.Texture.width, height = picker.Texture.height;
            bool valid = true;
            foreach (int key in new[] { -2, 0, 1 })
            {
                int p = Array.IndexOf(keys, key);
                if (p < 0) { valid = false; continue; }
                var local = new Vector2(2 + (p % width + 0.5f) * PickerWidth / width, 2 + (height - p / width - 0.5f) * PickerHeight / height);
                valid &= (int)hit.Invoke(picker, new object[] { local }) == key;
            }
            var hkeys = Field<byte[]>(history, "hitKeys");
            var historyHit = typeof(HistoricalMapView).GetMethod("TryHitPolity", InstanceFields);
            var bounds = history.Root.contentRect;
            foreach (byte key in new byte[] { 0, 2, 3 })
            {
                int p = Array.IndexOf(hkeys, key);
                if (p < 0) { valid = false; continue; }
                var local = bounds.min + new Vector2((p % HistoryWidth + 0.5f) * bounds.width / HistoryWidth,
                    (HistoryHeight - p / HistoryWidth - 0.5f) * bounds.height / HistoryHeight);
                var args = new object[] { local, -1, default(SnapshotPolityEntry) };
                bool picked = (bool)historyHit.Invoke(history, args);
                valid &= key == 0 ? !picked : picked && (int)args[1] == key && ((SnapshotPolityEntry)args[2]).PolityId == current.Palette[key].PolityId;
            }
            Check(valid, region + " current and archived pointer hit tests on sea and two polities");
        }

        static void SaveTexture(Texture2D tex, string view) =>
            File.WriteAllBytes(Path.Combine(output, region + "-" + view + ".png"), tex.EncodeToPNG());

        static double TimeMs(Action redraw, int repeats = 1)
        {
            var samples = new double[repeats];
            for (int i = 0; i < repeats; i++)
            {
                var timer = Stopwatch.StartNew();
                redraw();
                samples[i] = timer.Elapsed.TotalMilliseconds;
            }
            Array.Sort(samples);
            return samples[repeats / 2];
        }

        static void OnLog(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errors++;
            report.Add(message + "\n" + trace);
        }

        static void Check(bool ok, string message)
        {
            if (!ok) failures++;
            report.Add((ok ? "PASS " : "FAIL ") + message);
        }

        static void Finish()
        {
            if (gestureBench || closedOnly)
            {
                File.WriteAllLines(Path.Combine(output, "gesture-samples.tsv"), samples);
                File.WriteAllLines(Path.Combine(output, "gesture-signatures.tsv"), signatures);
                if (labelAnchors.Count > 0) File.WriteAllLines(Path.Combine(output, "label-anchors.tsv"), labelAnchors);
                var args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-mapGestureReference");
                if (index >= 0)
                {
                    string[] expected = File.ReadAllLines(Path.Combine(args[index + 1], "gesture-signatures.tsv"));
                    Check(expected.Length == signatures.Count, $"baseline checkpoints={expected.Length} candidate checkpoints={signatures.Count}");
                    for (int i = 0; i < Math.Min(expected.Length, signatures.Count); i++)
                    {
                        string[] reference = expected[i].Split('\t'), candidate = signatures[i].Split('\t');
                        bool raw = reference[2] == candidate[2], hits = reference[3] == candidate[3];
                        // A legacy drag can show an older image while held. Its release redraw is the exact same camera.
                        if (reference[4] == "stale" && reference[0].EndsWith("-pan-held", StringComparison.Ordinal))
                        {
                            string released = expected[i].Replace("-pan-held\t", "-pan-released\t");
                            string prefix = released.Substring(0, released.LastIndexOf('\t') + 1);
                            string row = Array.Find(expected, s => s.StartsWith(prefix, StringComparison.Ordinal));
                            if (row != null) reference[4] = row.Split('\t')[4];
                        }
                        bool panel = reference[4] != "stale" && (reference[4] == candidate[4] || verifiedLabelPanels.Contains(candidate[0]));
                        Check(reference[0] == candidate[0] && reference[1] == candidate[1] && raw && hits && panel,
                            $"{candidate[0]} baselineRGBA={raw} baselineHits={hits} baselinePanel={panel} checkedAtOriginalNameplates={verifiedLabelPanels.Contains(candidate[0])}");
                    }
                }
            }
            report.Add("failures=" + failures.ToString(CultureInfo.InvariantCulture));
            string path = Path.Combine(output, "metrics.txt");
            File.WriteAllLines(path, report);
            Debug.Log("[PoliticalMapDetail] " + string.Join("\n", report));
            SessionState.EraseString(SessionKey);
            Camera.onPostRender -= CountWorldPass;
            Application.logMessageReceived -= OnLog;
            EditorApplication.update -= Step;
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }
}
