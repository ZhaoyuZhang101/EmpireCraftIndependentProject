using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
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
    [InitializeOnLoad]
    public static class PoliticalMapDetailValidation
    {
        const string SessionKey = "EmpireCraft.PoliticalMapDetail.Out";
        const int PickerWidth = 336, PickerHeight = 128, HistoryWidth = 816, HistoryHeight = 336;
        const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly List<string> report = new List<string>();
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
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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
                if (stage == 0)
                {
                    output = SessionState.GetString(SessionKey, "");
                    Directory.CreateDirectory(output);
                    deadline = EditorApplication.timeSinceStartup + 240;
                    Application.logMessageReceived += OnLog;
                    report.Add($"Unity={Application.unityVersion} GPU={SystemInfo.graphicsDeviceName} API={SystemInfo.graphicsDeviceType}");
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
                else if (EditorApplication.timeSinceStartup > deadline)
                    throw new TimeoutException("The validation panel did not finish rendering.");
                else if (stage == 1)
                {
                    if (frame < nextFrame || picker.Root.contentRect.width < 300 || history.Root.contentRect.width < 800) return;
                    CapturePanel();
                    CaptureDiff();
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
                else if (stage == 2)
                {
                    if (frame < nextFrame || picker.Root.contentRect.width < 300 || history.Root.contentRect.width < 800) return;
                    CapturePanel();
                    CaptureDiff();
                    Check(errors == 0, $"Play mode Unity errors={errors}");
                    Finish();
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
            // Reflection is limited to the world-aware constructors so this identical fixture also runs against the previous release.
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
            Rect pframe = Frame(PickerWidth, PickerHeight);
            SetFrame(picker, "x0", "y0", "rw", "rh", pframe);
            double firstPicker = TimeMs(picker.ForceRedraw);
            double warmPicker = TimeMs(picker.ForceRedraw, 3);
            double cachedPicker = TimeMs(picker.Redraw, 7);
            SaveTexture(picker.Texture, "overview");
            var pickerKeys = Field<int[]>(picker, "keys");
            CheckCoast("overview", picker.Texture, pframe, i => pickerKeys[i] != -2);

            var hc = typeof(HistoricalMapView).GetConstructor(new[] { typeof(int), typeof(int), typeof(int), typeof(int),
                typeof(int), typeof(bool), typeof(bool), typeof(WorldData) });
            history = hc == null ? new HistoricalMapView(world.Width, world.Height, HistoryWidth, HistoryHeight, 1, true, false)
                : (HistoricalMapView)hc.Invoke(new object[] { world.Width, world.Height, HistoryWidth, HistoryHeight, 1, true, false, world });
            history.SetSnapshot(current, null, false);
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

        static void CapturePanel()
        {
            CheckPointerHits();
            var old = RenderTexture.active;
            var tex = new Texture2D(panelTarget.width, panelTarget.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = panelTarget;
                tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                tex.Apply(false, false);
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
            finally { RenderTexture.active = old; Object.Destroy(tex); }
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
                var local = new Vector2((p % HistoryWidth + 0.5f) * bounds.width / HistoryWidth,
                    (HistoryHeight - p / HistoryWidth - 0.5f) * bounds.height / HistoryHeight);
                var args = new object[] { local, default(SnapshotPolityEntry) };
                bool picked = (bool)historyHit.Invoke(history, args);
                valid &= key == 0 ? !picked : picked && ((SnapshotPolityEntry)args[1]).PolityId == current.Palette[key].PolityId;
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
            report.Add("failures=" + failures.ToString(CultureInfo.InvariantCulture));
            string path = Path.Combine(output, "metrics.txt");
            File.WriteAllLines(path, report);
            Debug.Log("[PoliticalMapDetail] " + string.Join("\n", report));
            SessionState.EraseString(SessionKey);
            Application.logMessageReceived -= OnLog;
            EditorApplication.update -= Step;
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }
}
