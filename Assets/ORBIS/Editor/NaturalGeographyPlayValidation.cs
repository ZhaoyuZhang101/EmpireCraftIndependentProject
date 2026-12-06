using System;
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

namespace Orbis.Editor
{
    // -batchmode -force-d3d11 -executeMethod Orbis.Editor.NaturalGeographyPlayValidation.Run -geographyOut <directory>
    [InitializeOnLoad]
    public static class NaturalGeographyPlayValidation
    {
        const string OutputKey = "Orbis.NaturalGeographyPlay.Output";
        static string error;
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

        static async Task Until(Func<bool> ready, string phase)
        {
            double deadline = EditorApplication.timeSinceStartup + 240;
            while (!ready())
            {
                if (error != null) throw new InvalidOperationException(error);
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException(phase);
                await Awaitable.NextFrameAsync();
            }
        }

        static List<Label> Shown(VisualElement overlay)
        {
            if (overlay == null || overlay.resolvedStyle.display == DisplayStyle.None) return new List<Label>();
            return overlay.Query<Label>(className: "natural-place-label").ToList()
                .Where(l => l.resolvedStyle.display != DisplayStyle.None && l.worldBound.width > 0).ToList();
        }

        static void CheckLabels(VisualElement overlay, bool global)
        {
            var labels = Shown(overlay);
            for (int i = 0; i < labels.Count; i++)
            {
                var a = labels[i];
                if (!(a.userData is NaturalPlace p) || a.text != p.Name || global && !p.IsMajor)
                    throw new InvalidDataException("Wrong name or scale: " + a.text);
                for (int j = 0; j < i; j++)
                    if (labels[j].text == a.text || labels[j].worldBound.Overlaps(a.worldBound))
                        throw new InvalidDataException("Coincident map labels: " + a.text + " and " + labels[j].text);
            }
            Log((global ? "Globe: " : "Local: ") + string.Join(", ", labels.Select(l => l.text)));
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

        static async Task Verify()
        {
            int exit = 1;
            PanelSettings panel = null;
            RenderTexture hud = null, previousTarget = null;
            Application.logMessageReceived += OnLog;
            try
            {
                Log($"Unity {Application.unityVersion} / {SystemInfo.graphicsDeviceType} / {SystemInfo.graphicsDeviceName}");
                var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
                await Until(() => app && app.GetComponentInChildren<UIDocument>()?.rootVisualElement.Q<DropdownField>("preset") != null, "world controls");
                var document = app.GetComponentInChildren<UIDocument>();
                var ui = document.rootVisualElement;
                panel = document.panelSettings;
                previousTarget = panel.targetTexture;
                int scale = Screen.width < 1000 ? 2 : 1;
                hud = new RenderTexture(Screen.width * scale, Screen.height * scale, 24, RenderTextureFormat.ARGB32);
                panel.targetTexture = hud;
                panel.clearColor = true;
                panel.colorClearValue = Color.clear;
                var layer = ui.Q<DropdownField>("layer");
                var legend = ui.Q<Label>("ecLegendText");
                var preset = ui.Q<DropdownField>("preset");
                ui.Q<DropdownField>("size").index = 0;
                if (!layer.choices.Contains("自然地理")) throw new InvalidDataException("Missing geography layer");
                var target = new PlanetLocation(121.0 * Math.PI / 180, 37.15 * Math.PI / 180);
                foreach (var type in new[] { TerrainPreset.Earth, TerrainPreset.Continents })
                {
                    preset.index = (int)type;
                    Log("Generating " + type);
                    app.SendMessage("Generate", SendMessageOptions.RequireReceiver);
                    await Until(() => !app.Busy && app.World?.Preset == type, "generating " + type);
                    layer.index = (int)MapLayer.NaturalGeography;
                    var centre = type == TerrainPreset.Earth ? new PlanetLocation(43 * Math.PI / 180, 16 * Math.PI / 180) : target;
                    app.World.Day = Math.Floor(app.World.Day) + .5 - centre.Longitude / (2 * Math.PI);
                    app.Navigation.GoGlobe(app.CalendarDay);
                    app.Navigation.Recenter(centre, app.CalendarDay);
                    var overlay = ui.Q("naturalGeographyLabels");
                    await Until(() => app.Navigation.IsGlobe && Shown(overlay).Count > 0 && legend.text.Contains("远看大洲"), type + " globe labels and legend");
                    CheckBaseMap(app);
                    CheckLabels(overlay, true);
                    await Photograph(hud, type + "-globe.png");
                    if (type == TerrainPreset.Earth)
                    {
                        app.World.Day = Math.Floor(app.World.Day) + .5 - target.Longitude / (2 * Math.PI);
                        app.Navigation.BeginTownView(target, 90f, app.CalendarDay);
                        await Until(() => Shown(overlay).Any(l => l.text.Contains("半岛")), "peninsula label");
                        CheckBaseMap(app);
                        CheckLabels(overlay, false);
                        await Photograph(hud, "earth-shandong.png");
                        layer.index = (int)MapLayer.Natural;
                        await Until(() => Shown(overlay).Count == 0, "hide labels on natural terrain");
                        Pick(app, ui, target);
                        await CheckInspector(ui, "亚洲", "山东半岛");
                        await Photograph(hud, "earth-tile-inspector.png");
                    }
                    else
                    {
                        // Find a plain for this seed. The game still has to project it, pick it and display the same hierarchy.
                        var getter = typeof(FlatWorldApp).GetMethod("GetNaturalAtlas", BindingFlags.Instance | BindingFlags.NonPublic);
                        INaturalAtlas Atlas() => (INaturalAtlas)getter.Invoke(app, null);
                        var atlas = Atlas();
                        var plain = atlas.Places.First(p => p.Kind == "平原");
                        var continent = atlas.Lookup(plain.Longitude, plain.Latitude, WaterKind.Land).Major;
                        var anchor = new PlanetLocation(plain.Longitude * Math.PI / 180, plain.Latitude * Math.PI / 180);
                        app.Navigation.BeginTownView(anchor, 90f, app.CalendarDay);
                        await Until(() => Shown(overlay).Any(l => l.text == plain.Name), "procedural plain label");
                        CheckLabels(overlay, false);
                        Pick(app, ui, anchor);
                        await CheckInspector(ui, continent.Name, plain.Name);
                        await Photograph(hud, "fictional-plain.png");
                        if (!ReferenceEquals(atlas, Atlas())) throw new InvalidOperationException("Unchanged terrain rebuilt the atlas.");
                        app.World.MarkLocalTerrainEdited();
                        await Until(() => Atlas() is INaturalAtlas refreshed && !ReferenceEquals(refreshed, atlas),
                            "invalidate the atlas after a terrain revision");
                        Log("Rebuilt the cached geography after a terrain revision");
                    }
                }
                if (error != null) throw new InvalidOperationException(error);
                Log("PASS both presets, layer switching, globe/local labels, collision and natural-terrain picking");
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
