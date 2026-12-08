using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Flat;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.EditorTools
{
    // Dedicated batch Editor, without -quit:
    // -executeMethod EmpireCraft.EditorTools.EmpireRoadPowersValidation.Run -ecRoadPowersOut <folder>
    [InitializeOnLoad]
    public static class EmpireRoadPowersValidation
    {
        const string Flag = "EmpireCraft.RoadPowersValidation";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly List<string> Report = new List<string>();
        static FlatWorldApp app;
        static VisualElement root, viewport;
        static IEnumerator checks;
        static int lastFrame = -1;
        static double deadline;

        static EmpireRoadPowersValidation()
        {
            if (SessionState.GetString(Flag, "") != "") EditorApplication.update += Step;
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use a dedicated batch Editor.");
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ecRoadPowersOut");
            SessionState.SetString(Flag, Path.GetFullPath(i < 0 ? "ValidationOutput/EmpireRoadPowers" : args[i + 1]));
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update -= Step;
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static void Step()
        {
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (deadline == 0) deadline = EditorApplication.timeSinceStartup + 600;
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Road powers validation timed out.");
                if (checks == null)
                {
                    app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
                    if (!app || app.Busy || app.World == null || EmpireCoreDriver.Instance?.World?.Map != app.World) return;
                    checks = RunChecks();
                }
                if (!checks.MoveNext()) Finish(null);
            }
            catch (Exception e) { Finish(e); }
        }

        static void Finish(Exception failure)
        {
            string folder = SessionState.GetString(Flag, "");
            Directory.CreateDirectory(folder);
            Report.Add(failure == null ? "PASS" : "FAIL " + failure);
            File.WriteAllLines(Path.Combine(folder, "road-powers.txt"), Report);
            if (failure != null) Debug.LogException(failure);
            SessionState.EraseString(Flag);
            EditorApplication.update -= Step;
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
            Report.Add("PASS " + message);
        }

        static IEnumerator RunChecks()
        {
            var doc = app.GetComponentInChildren<UIDocument>();
            root = doc.rootVisualElement;
            viewport = root.Q("viewport");
            // Use the HUD's reference canvas for the gestures. The dedicated batch editor's
            // Game view can be considerably narrower, especially with the demo-return bar open.
            var uiFrame = new RenderTexture(1440, 900, 24) { name = "Road powers HUD" };
            doc.panelSettings.targetTexture = uiFrame;
            doc.panelSettings.clearColor = true;
            doc.panelSettings.colorClearValue = Color.clear;
            typeof(FlatWorldApp).GetMethod("ResetHudLayout", Private).Invoke(app, new object[] { false });
            typeof(FlatWorldApp).GetField("paused", Private).SetValue(app, true);
            var map = new WorldData(256, 128, "EmpireCraft road input coast", TerrainPreset.Continents);
            for (int t = 0; t < map.Count; t++)
                map.Elevation[t] = (short)((map.Height * 9 / 32 - Math.Abs(t / map.Width - map.Height / 2)) * 12);
            FlatGenerator.Rebuild(map, CancellationToken.None);
            for (int x = 12; x < map.Width - 8; x += 4)
                map.Water[map.Index(x, map.Height / 2 + 7)] = WaterKind.River;
            app.EnterIsolatedDemoWorld(map, demoLabel: "道路操作验证");
            while (app.Busy || app.World != map || EmpireCoreDriver.Instance.World?.Map != map) yield return null;
            var w = EmpireCoreDriver.Instance.World;
            // The staged map swaps before the loading cover and floating panels finish layout.
            double layoutUntil = EditorApplication.timeSinceStartup + 6;
            while (!TryControlPoint("ecModesBody", "营建", out _, out _) && EditorApplication.timeSinceStartup < layoutUntil) yield return null;
            ClickControl("ecModesBody", "营建");
            yield return null;
            var menu = root.Q("ecRailList");
            Require(new[] { "绘制道路", "擦除道路", "连路", "道路" }.All(name =>
                menu.Query<Label>().ToList().Any(label => label.text == name)), "Construction rail exposes all three powers and the original paid road.");
            Require(Resources.Load<Texture2D>("EmpireCraft/Icons/road_erase"), "The eraser artwork loads in Play mode.");

            int row = Enumerable.Range(map.Height / 3, map.Height / 3).First(y =>
                Enumerable.Range(-4, 9).All(x => RoadPaintSystem.GradeAt(w.CellAt(map.Index(x, y))) > 0));
            int west = map.Index(-3, row), east = map.Index(3, row), center = map.Index(0, row);
            GlobeAt(center);
            ClickControl("ecRailList", "绘制道路");
            yield return null;
            ClickControl("ecBrushBody", "1 格");
            var start = PanelTile(west); var end = PanelTile(east);
            var before = new HashSet<int>(RoadPaintSystem.Tiles.Keys);
            var expected = Enumerable.Range(-3, 7).Select(x => map.Index(x, row)).ToArray();
            Require(expected.All(t => !before.Contains(t)), "The dateline fixture starts without painted roads.");
            Drag(start, end);
            Require(app.Navigation.IsGlobe && expected.All(t => RoadPaintSystem.Tiles.TryGetValue(t, out var road) &&
                    road.grade == RoadPaintSystem.GradeAt(w.CellAt(t))) && RoadPaintSystem.Tiles.Count == before.Count + 7,
                "One fast globe drag paints exactly seven graded cells across the short side of the dateline.");

            ClickControl("ecRailList", "擦除道路");
            LocalAt(center);
            yield return null;
            Require(app.Navigation.IsFlat, $"Local terrain is unfolded for the reverse stroke (morph {app.Navigation.Morph:F2}, {app.Navigation.PixelsPerTile:F1} px/tile).");
            Drag(PanelTile(east), PanelTile(west));
            Require(before.SetEquals(RoadPaintSystem.Tiles.Keys), "A reverse local drag erases the same seven cells.");
            ClickControl("ecRailList", "绘制道路");
            yield return null;
            ClickControl("ecBrushBody", "3×3");
            TapTile(center);
            var stamp = (from dy in Enumerable.Range(-1, 3) from dx in Enumerable.Range(-1, 3)
                         let t = map.Index(dx, row + dy) where RoadPaintSystem.GradeAt(w.CellAt(t)) > 0 select t).ToArray();
            Require(stamp.Length > 3 && stamp.All(RoadPaintSystem.Tiles.ContainsKey) &&
                    RoadPaintSystem.Tiles.Count == before.Union(stamp).Count(), "The selected HUD brush size controls the wrapped footprint.");
            ClickControl("ecBrushBody", "1 格");
            var ocean = Enumerable.Range(0, map.Count).First(t => w.CellAt(t).Type.Ocean && t / map.Width > 1);
            GlobeAt(ocean);
            TapTile(ocean);
            Require(!RoadPaintSystem.Tiles.ContainsKey(ocean), "A globe click on ocean creates no road.");
            int river = Enumerable.Range(0, map.Count).First(t => map.Water[t] == WaterKind.River && w.CityAt(t) == null);
            GlobeAt(river);
            TapTile(river);
            Require(!RoadPaintSystem.Tiles.ContainsKey(river), "An unclaimed river needs a bridge-grade road.");
            var dry = map.Index(5, row);
            LocalAt(dry);
            yield return null;
            int painted = RoadPaintSystem.Tiles.Count;
            Drag(PanelTile(dry), PanelTile(map.Index(6, row)), EventModifiers.Alt);
            Require(RoadPaintSystem.Tiles.Count == painted, "Alt-drag leaves the road brush idle for camera movement.");
            yield return null;

            // A city takes its whole natural province, so the two fixture cities need adjoining
            // tiles in different provinces that the game would let a new city claim.
            var canFound = typeof(WorldOps).GetMethod("CanFoundAt", BindingFlags.Static | BindingFlags.NonPublic);
            bool CanFound(int k) => (bool)canFound.Invoke(null, new object[] { w, k, null });
            var provinces = map.NaturalProvinces;
            int site = Enumerable.Range(map.Width * (map.Height / 3), map.Width * (map.Height / 3)).First(t =>
                t % map.Width > 10 && t % map.Width < map.Width - 3 &&
                (provinces == null || provinces.ProvinceAt(t) != provinces.ProvinceAt(t + 1)) &&
                new[] { t, t + 1 }.All(k => w.CityAt(k) == null && w.Settleable(k) && RoadPaintSystem.GradeAt(w.CellAt(k)) > 0 && CanFound(k)));
            var clan = WorldOps.NewClan(w, "路");
            var ruler = WorldOps.Birth(w, "平", Sex.Male, clan, null, ageYears: 28);
            var realm = WorldOps.FoundRealmAt(w, "测试国", 0xffbb58ff, site, "西城", ruler);
            var a = realm.Capital;
            var b = WorldOps.FoundCity(w, site + 1, realm, "东城");
            Require(a.NeighbourCities.Contains(b), "The fixture cities own adjoining territory.");
            var key = (a.Key, b.Key);
            while (!RoadNetwork.Plans.TryGetValue(key, out var plan) || plan.tiles.Count == 0) yield return null;
            Require(RoadBuildingSystem.Get(key)?.grade is null or 0, "The two cities have a planned but unbuilt highway.");
            GlobeAt(a.Tile);
            ClickControl("ecRailList", "连路");
            yield return null;
            TapTile(a.Tile);
            ExpectTip(string.Format(LM.Get("road_connect_first"), a.Name));
            TapTile(a.Tile);
            ExpectTip(LM.Get("road_connect_cancel"));
            TapTile(a.Tile);
            ClickControl("ecRailList", "擦除道路");
            ClickControl("ecRailList", "连路");
            TapTile(b.Tile);
            ExpectTip(string.Format(LM.Get("road_connect_first"), b.Name));
            // Age the real selection instead of waiting through a minute of rendered frames.
            typeof(FlatWorldApp).GetField("roadCityPickedAt", Private).SetValue(app, Time.unscaledTime - 61f);
            TapTile(a.Tile);
            ExpectTip(string.Format(LM.Get("road_connect_first"), a.Name));
            GlobeAt(ocean);
            TapTile(ocean);
            ExpectTip(LM.Get("road_connect_no_city"));
            GlobeAt(b.Tile);
            var money = realm.GetMoney();
            TapTile(b.Tile);
            Require(RoadBuildingSystem.Get(key)?.grade > 0 && realm.GetMoney() == money,
                "Two map clicks immediately build the planned highway without an upfront treasury charge.");
            ExpectTip(string.Format(LM.Get("road_connect_done"), a.Name, b.Name, 1, 1));
            TapTile(a.Tile); TapTile(b.Tile);
            ExpectTip(string.Format(LM.Get("road_connect_already"), a.Name, b.Name));
            TapTile(a.Tile);
            var cancelAt = PanelTile(a.Tile);
            Send(EventType.MouseDown, cancelAt, button: 1);
            Send(EventType.MouseUp, cancelAt, button: 1);
            Require(root.Q<DropdownField>("tool").index == 0, "Right-click ends the connect power.");
            ClickControl("ecRailList", "连路");
            TapTile(b.Tile);
            ExpectTip(string.Format(LM.Get("road_connect_first"), b.Name));
            using (var escape = KeyDownEvent.GetPooled(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape }))
            {
                escape.target = viewport;
                viewport.SendEvent(escape);
            }
            Require(root.Q<DropdownField>("tool").index == 0, "Escape clears the active road power.");
            ClickControl("ecRailList", "擦除道路");
            TapTile(a.Tile);
            Require(RoadBuildingSystem.Get(key)?.grade > 0, "The eraser preserves a constructed city highway.");
            ClickControl("ecRailList", "连路");
            TapTile(a.Tile);
            Require(app.ExitIsolatedDemoWorld(), "A second world is installed through the normal world switch.");
            while (app.Busy || app.World == map || EmpireCoreDriver.Instance.World?.Map != app.World) yield return null;
            Require(root.Q<DropdownField>("tool").index == 0 &&
                    typeof(FlatWorldApp).GetField("roadFirstCity", Private).GetValue(app) == null,
                "Replacing the world cancels the selected power and its pending city.");

            // Capture the actual scene terrain and the construction rail together. Select an
            // unpainted, buildable stretch in daylight on the restored procedural world.
            var real = app.World;
            var current = EmpireCoreDriver.Instance.World;
            int scenic = Enumerable.Range(real.Count / 3, real.Count / 3).First(t =>
                t % real.Width >= 3 && t % real.Width < real.Width - 4 &&
                real.Elevation[t] > 25 && real.Elevation[t] < 950 &&
                Enumerable.Range(t, 3).All(k => !RoadPaintSystem.Tiles.ContainsKey(k) && RoadPaintSystem.GradeAt(current.CellAt(k)) > 0));
            double lon = ((scenic % real.Width + .5) / real.Width - .5) * Math.PI * 2;
            double phase = (-lon + 35 * Math.PI / 180) / (Math.PI * 2) - .5;
            real.Day = Math.Floor(real.Day) + phase - Math.Floor(phase);
            LocalAt(scenic + 1);
            ClickControl("ecRailList", "绘制道路");
            yield return null;
            ClickControl("ecBrushBody", "1 格");
            Drag(PanelTile(scenic), PanelTile(scenic + 2));
            Require(Enumerable.Range(scenic, 3).All(RoadPaintSystem.Tiles.ContainsKey), "Visible paint stroke on the restored scene terrain.");
            int frameHeight = Mathf.RoundToInt(1440f * Screen.height / Screen.width);
            if (uiFrame.height != frameHeight)
            {
                var old = uiFrame;
                uiFrame = new RenderTexture(1440, frameHeight, 24) { name = "Road powers screenshot HUD" };
                doc.panelSettings.targetTexture = uiFrame;
                UnityEngine.Object.Destroy(old);
            }
            double refresh = Time.realtimeSinceStartupAsDouble + .65;
            while (Time.realtimeSinceStartupAsDouble < refresh) yield return null;
            string folder = SessionState.GetString(Flag, "");
            Directory.CreateDirectory(folder);
            EmpireHudCapture.Render(app, app.GetComponentInChildren<Camera>(), app.Navigation,
                Path.Combine(folder, "road-powers-build-hud.png"), uiFrame);
            Report.Add($"CAPTURE road-powers-build-hud.png {uiFrame.width}x{uiFrame.height}, seed {real.Seed}, brush tiles {scenic}..{scenic + 2}.");
        }

        static void LocalAt(int tile)
        {
            // The threshold is proportional to camera height / world width. It is much
            // higher on small fixtures than on the full-size maps used in ordinary play.
            app.Navigation.BeginTownView(Location(tile), app.Navigation.ReturnPixelsPerTile * 1.03f, app.CalendarDay);
        }

        static void GlobeAt(int tile)
        {
            var nav = app.Navigation;
            nav.GoGlobe(app.CalendarDay);
            // Complete the camera animation before projecting the pointer.
            var zoom = typeof(FlatScrollNavigator).GetField("targetZoom", Private).GetValue(nav);
            typeof(FlatScrollNavigator).GetField("zoom", Private).SetValue(nav, zoom);
            nav.Recenter(Location(tile), app.CalendarDay);
            nav.Tick(0, app.CalendarDay);
        }

        static PlanetLocation Location(int tile) => PlanetCoordinateSystem.FromMapUV(
            (tile % app.World.Width + .5) / app.World.Width, (tile / app.World.Width + .5) / app.World.Height);

        static Vector2 PanelTile(int tile)
        {
            if (!app.Navigation.TryProjectLocationToScreen(Location(tile), out var s) || app.Navigation.Pick(s) != tile)
                throw new InvalidOperationException("Tile projection/pick mismatch for " + tile);
            Vector2 pos = root.LocalToWorld(new Vector2(s.x * root.resolvedStyle.width / Screen.width,
                (1 - s.y / Screen.height) * root.resolvedStyle.height));
            if (root.panel.Pick(pos) != viewport) throw new InvalidOperationException("Map pointer obstructed at " + pos);
            return pos;
        }

        static void ClickControl(string group, string text)
        {
            if (!TryControlPoint(group, text, out var pos, out var why)) throw new InvalidOperationException(why);
            Click(pos);
        }

        static bool TryControlPoint(string group, string text, out Vector2 pos, out string why)
        {
            var label = root.Q(group).Query<Label>().ToList().FirstOrDefault(l => l.text == text && l.parent.resolvedStyle.display != DisplayStyle.None);
            pos = default;
            why = $"Missing {group}/{text}, panel {root.worldBound}, screen {Screen.width}x{Screen.height}.";
            if (label == null) return false;
            var button = label.parent;
            Rect rect = button.worldBound;
            if (rect.width <= 1 || rect.height <= 1) return false;
            foreach (float x in new[] { .5f, .2f, .8f })
                foreach (float y in new[] { .5f, .25f, .75f })
                {
                    pos = new Vector2(rect.xMin + x * rect.width, rect.yMin + y * rect.height);
                    var picked = root.panel.Pick(pos);
                    if (picked == button || picked != null && button.Contains(picked)) return true;
                }
            string path = "";
            for (var element = root.panel.Pick(rect.center); element != null; element = element.parent)
                path += $"/{element.GetType().Name}#{element.name}.{string.Join(".", element.GetClasses())}";
            why = $"Cannot click {group}/{text}, bounds {rect}, center hit {path}, panel {root.worldBound}, screen {Screen.width}x{Screen.height}.";
            return false;
        }

        static void TapTile(int t) => Click(PanelTile(t));
        static void Click(Vector2 p) { Send(EventType.MouseDown, p); Send(EventType.MouseUp, p); }
        static void Drag(Vector2 from, Vector2 to, EventModifiers modifiers = EventModifiers.None)
        {
            Send(EventType.MouseDown, from, modifiers);
            Send(EventType.MouseDrag, to, modifiers);
            Send(EventType.MouseUp, to, modifiers);
        }

        static void Send(EventType type, Vector2 p, EventModifiers modifiers = EventModifiers.None, int button = 0)
        {
            var input = new Event { type = type, mousePosition = p, button = button, clickCount = 1, modifiers = modifiers };
            var hit = root.panel.Pick(p);
            using EventBase e = type switch
            {
                EventType.MouseDown => PointerDownEvent.GetPooled(input),
                EventType.MouseDrag => PointerMoveEvent.GetPooled(input),
                _ => PointerUpEvent.GetPooled(input)
            };
            e.target = hit;
            hit.SendEvent(e);
        }

        static void ExpectTip(string expected)
        {
            string actual = (string)typeof(FlatWorldApp).GetField("status", Private).GetValue(app);
            Require(actual == expected, "HUD result: " + expected + " (received " + actual + ")");
        }
    }
}
