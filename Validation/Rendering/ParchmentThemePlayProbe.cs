// Copy this fixture to Assets/Editor in an isolated checkout. Run with
// -batchmode -force-d3d11 -executeMethod ParchmentThemePlayProbe.Run -atlasOutput <folder>.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using EmpireCraft.UI;
using Orbis.Flat;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

[InitializeOnLoad]
public static class ParchmentThemePlayProbe
{
    const string Key = "Orbis.ParchmentThemeProbe";
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    static string Output => SessionState.GetString(Key, "");
    static string failure;

    static ParchmentThemePlayProbe()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && Output.Length > 0) _ = Verify();
        };
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("An isolated batch editor is required.");
        var args = Environment.GetCommandLineArgs();
        var folder = args[Array.IndexOf(args, "-atlasOutput") + 1];
        Directory.CreateDirectory(folder);
        SessionState.SetString(Key, folder);
        EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
        PlayModeWindow.SetCustomRenderingResolution(1600, 900, "ORBIS map modes");
        EditorApplication.EnterPlaymode();
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static async Task Wait(Func<bool> ready)
    {
        double limit = EditorApplication.timeSinceStartup + 1200;
        while (!ready())
        {
            Require(failure == null && EditorApplication.timeSinceStartup < limit, failure ?? "World warmup timed out");
            await Awaitable.NextFrameAsync();
        }
    }

    static async Task Settle()
    {
        var until = EditorApplication.timeSinceStartup + .35;
        int frame = Time.frameCount;
        while (EditorApplication.timeSinceStartup < until || Time.frameCount < frame + 5) await Awaitable.NextFrameAsync();
    }

    static void Click(VisualElement element, Vector2? at = null)
    {
        var point = at ?? element.worldBound.center;
        var target = element.panel.Pick(point);
        Require(target == element || element.Contains(target), element.name + " intercepted by " + target?.name);
        using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
        down.target = target; target.SendEvent(down);
        using var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
        up.target = target; target.SendEvent(up);
    }

    static void OnLog(string message, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) failure ??= message + "\n" + trace;
    }

    static async Task Verify()
    {
        int result = 1;
        Application.logMessageReceived += OnLog;
        try
        {
            FlatWorldApp app = null;
            await Wait(() => (app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && !app.Busy &&
                app.World != null && EmpireCoreDriver.Instance?.World?.Map == app.World);
            var type = app.GetType();
            type.GetField("paused", Private).SetValue(app, true);
            var world = EmpireCoreDriver.Instance.World;
            var doc = app.GetComponentInChildren<UIDocument>();
            var root = doc.rootVisualElement;
            var target = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            doc.panelSettings.targetTexture = target;
            doc.panelSettings.clearColor = true; doc.panelSettings.colorClearValue = Color.clear;
            var layer = root.Q<DropdownField>("layer");
            var map = app.GetComponentInChildren<FlatMapRenderer>();
            var nav = app.Navigation;
            // Only the disposable test world gets two faiths when a new save has not founded any yet.
            var cities = world.Cities.Where(c => c.Alive && c.Realm?.Alive == true && c.Tiles.Count > 0).ToList();
            var faiths = cities.Select(c => c.Religion).Where(f => f?.Alive == true).Distinct().ToList();
            if (faiths.Count < 2)
            {
                while (faiths.Count < 2)
                {
                    var added = world.Religions.NewObject();
                    added.Name = faiths.Count == 0 ? "日神信仰" : "海神信仰";
                    faiths.Add(added);
                }
                foreach (var c in cities) c.SetReligion(faiths[c.Realm.Id % 2]);
                File.AppendAllText(Path.Combine(Output, "report.txt"), "Two faiths assigned through the real city records in the disposable test world.\n");
            }
            var city = cities.Where(c => c.Religion?.Alive == true && !FlatTerrainAnalysis.AreaWater(world.Map.Water[c.Tile]))
                .OrderByDescending(c => c.Tiles.Count).First();
            int tile = city.Tile;
            var place = PlanetCoordinateSystem.FromMapUV((tile % world.Width + .5) / world.Width, (tile / world.Width + .5) / world.Height);
            layer.index = (int)MapLayer.Ck3Atlas; map.CompleteLayerWarmup();
            nav.Home(app.CalendarDay); nav.Recenter(place, app.CalendarDay);
            await Wait(() => map.VisibleLayer == MapLayer.Ck3Atlas && !nav.UsingShaderPreview);
            await Settle();
            var bar = root.Q("ecParchmentModeBar");
            Require(bar != null, "Missing map-mode bar above the minimap");
            var mini = root.Q("minimapFrame");
            Require(bar.worldBound.yMax <= mini.worldBound.yMin + 2, "Map-mode bar overlaps the minimap");
            var panel = (HudFloatingPanel)type.GetField("hudMinimapPanel", Private).GetValue(app);
            var viewport = root.Q("viewport");
            panel.MoveTo(new Vector2(40, 2), save: false); await Settle();
            var header = root.Q("ecMinimapHead");
            Require(bar.worldBound.yMin >= viewport.worldBound.yMin && bar.worldBound.yMax <= header.worldBound.yMin + 2, "Map modes cover the dragged minimap header");
            panel.SetCollapsed(true, save: false); await Settle();
            Require(mini.resolvedStyle.display == DisplayStyle.None && panel.Pill.resolvedStyle.display != DisplayStyle.None, "Folded minimap retained a visible toolbar panel");
            panel.SetCollapsed(false, save: false); panel.ResetLayout(save: false); await Settle();
            var legend = root.Q("ecParchmentThemeLegend");
            var topics = new[] { "Terrain", "Religion", "Culture", "Development", "Population", "Government", "Political" };
            Texture districts = null;
            uint revision = 0;
            foreach (string topic in topics)
            {
                var button = root.Q("ecParchmentMode" + topic);
                Require(button != null, "No button for " + topic);
                Click(button); await Settle();
                if (topic == "Terrain")
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, "Globe.png"), Camera.main, target);
                if (topic == "Religion")
                {
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, "ReligionGlobe.png"), Camera.main, target);
                    nav.BeginTownView(place, 14f, app.CalendarDay); await Settle();
                    Require(legend.Query<Label>().ToList().Any(l => l.text == city.Religion.Name), "The city faith is missing from the legend");
                }
                Require(button.ClassListContains("ec-on") && layer.index == (int)MapLayer.Ck3Atlas, "Switch changed the atlas or failed to select " + topic);
                Require(ReferenceEquals(app.World, world.Map), "Switch replaced the world");
                var input = Shader.GetGlobalVector("_ParchmentTheme");
                if (topic == "Political") Require(input.x == 0, "Political page retained a thematic wash");
                else
                {
                    Require(input.x == (topic == "Terrain" ? 1 : 2), "Wrong surface mode for " + topic);
                    Require(legend != null && legend.resolvedStyle.display != DisplayStyle.None && legend.childCount > 0, "Missing thematic legend");
                    Require(app.Aw3VisibleCountryLabels == 0, "Country names remained on " + topic);
                    if (topic != "Terrain")
                    {
                        var field = Shader.GetGlobalTexture("_ParchmentDistricts");
                        Require(field && field.width == world.Width && field.height == world.Height, "District field not bound");
                        if (districts == null) { districts = field; revision = field.updateCount; }
                        else Require(field == districts && revision == field.updateCount, "Changing topic uploaded districts again");
                        var data = ((Texture2D)field).GetPixelData<int>(0);
                        Require(data[tile] == city.Id && Shader.GetGlobalTexture("_ParchmentThemeColors"), "GPU lookup does not use the displayed city's index");
                    }
                }
                Require(nav.TryProjectLocationToScreen(place, out var screen), "Cannot project the test city");
                var point = new Vector2(screen.x / Screen.width * root.layout.width, (1 - screen.y / Screen.height) * root.layout.height);
                using (var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = point }))
                { move.target = viewport; viewport.SendEvent(move); }
                await Settle();
                Click(viewport, point); await Settle();
                string label = root.Q<Label>("ecParchmentName").text, note = root.Q("ecParchmentCard").Query<Label>().ToList().Last().text;
                Require(!string.IsNullOrWhiteSpace(label), "Empty inspector title for " + topic);
                if (topic == "Population")
                {
                    var actual = ((long)city.Population).ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " 人";
                    Require(label == city.Name && note == actual, $"Population inspector '{label} / {note}' differs from '{city.Name} / {actual}'");
                    var tip = root.Q("ecTerritoryHover");
                    Require(!tip.ClassListContains("ec-hidden") && tip.Q<Label>().text.Contains(actual), "Hover did not report the live population");
                }
                if (topic == "Religion") Require(label == city.Name && note == city.Religion.Name, "Inspector differs from the city's faith");
                if (topic == "Development") Require(label == city.Name && note.EndsWith(" 座"), "No live construction count for the selected city");
                File.AppendAllText(Path.Combine(Output, "report.txt"), topic + " · " + city.Name + " · " + label + " · " + note.Replace("\n", " / ") + "\n");
                if (topic == "Religion" || topic == "Development" || topic == "Terrain")
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, topic + ".png"), Camera.main, target);
            }
            // Point just inside an otherwise unheld tile whose three neighbours share a
            // faith. The curved ink and the real pointer must agree there, too.
            Click(root.Q("ecParchmentModeReligion")); await Settle();
            var faithMap = new ParchmentThemeMap(world, ParchmentTheme.Religion);
            int winner = -1, corner = -1;
            for (int y = 2; y < world.Height-2 && corner < 0; y++)
            for (int x = 1; x < world.Width-1 && corner < 0; x++)
            {
                int sw = y*world.Width+x, se = sw+1, nw = sw+world.Width, ne = nw+1;
                if (FlatTerrainAnalysis.AreaWater(app.World.Water[sw]) || FlatTerrainAnalysis.AreaWater(app.World.Water[se]) ||
                    FlatTerrainAnalysis.AreaWater(app.World.Water[nw]) || FlatTerrainAnalysis.AreaWater(app.World.Water[ne])) continue;
                var ids = world.TileCity;
                winner = faithMap.PickCity(ids[sw], ids[se], ids[nw], ids[ne], .42f, .42f);
                if (faithMap.ForCity(ids[sw]) == null && faithMap.ForCity(winner) != null) corner = sw;
            }
            Require(corner >= 0, "No rounded inland faith boundary found");
            var edge = PlanetCoordinateSystem.FromMapUV((corner % world.Width + .92) / world.Width, (corner / world.Width + .92) / world.Height);
            nav.BeginTownView(edge, 24, app.CalendarDay); await Settle();
            Require(nav.TryProjectLocationToScreen(edge, out var edgeScreen), "Cannot project curved faith boundary");
            var edgePoint = new Vector2(edgeScreen.x / Screen.width * root.layout.width, (1 - edgeScreen.y / Screen.height) * root.layout.height);
            Click(viewport, edgePoint); await Settle();
            Require(root.Q<Label>("ecParchmentName").text == faithMap.ForCity(winner).City.Name,
                "Near the rounded corner the inspector used the square source tile");
            File.AppendAllText(Path.Combine(Output, "report.txt"), "Rounded inland edge picked the printed city: " + faithMap.ForCity(winner).City.Name + "\n");
            layer.index = (int)MapLayer.Natural; map.CompleteLayerWarmup(); await Settle();
            Require(bar.resolvedStyle.display == DisplayStyle.None || bar.ClassListContains("ec-hidden"), "Map modes obstruct natural observation");
            Require(failure == null, failure);
            File.AppendAllText(Path.Combine(Output, "report.txt"), "PASS all seven controls, dock move/fold, map ownership, held district reuse, real viewport hover/click, and natural-layer exit.\n");
            result = 0;
        }
        catch (Exception e) { File.AppendAllText(Path.Combine(Output, "report.txt"), e + "\n"); }
        finally
        {
            Application.logMessageReceived -= OnLog;
            File.WriteAllText(Path.Combine(Output, "exit.txt"), result.ToString());
            SessionState.EraseString(Key);
            EditorApplication.Exit(result);
        }
    }
}
