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

    static async Task<int> GpuDistrict(Texture2D field, int tile)
    {
        var result = UnityEngine.Rendering.AsyncGPUReadback.Request(field, 0, tile % field.width, 1, tile / field.width, 1, 0, 1);
        await Wait(() => result.done);
        Require(!result.hasError, "Could not read the displayed province pixel");
        return result.GetData<int>()[0];
    }

    static int InteriorSample(WorldData map)
    {
        int best = -1, bestScore = -1;
        for (int y = map.Height / 4; y < map.Height * 3 / 4; y += 6)
        for (int x = 0; x < map.Width; x += 6)
        {
            int score = 0;
            for (int dy = -20; dy <= 20; dy += 2)
            for (int dx = -28; dx <= 28; dx += 2)
            {
                int i = map.Index(x + dx, y + dy);
                if (!FlatTerrainAnalysis.AreaWater(map.Water[i])) score++;
                if (map.Water[i] == WaterKind.River) score += 2;
            }
            if (score > bestScore) { best = map.Index(x, y); bestScore = score; }
        }
        return best;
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
            var topics = new[] { "Terrain", "Religion", "NaturalProvinces", "Culture", "Development", "Population", "Government", "Political" };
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
                    if (topic == "Terrain")
                    {
                        var natLabels = type.GetField("naturalLabels", Private)?.GetValue(app);
                        int natCount = natLabels != null ? (int)natLabels.GetType().GetProperty("VisibleCount", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(natLabels) : 0;
                        Require(natCount > 0, "Terrain parchment map did not draw natural geography names");
                    }
                    else
                    {
                        await Wait(() => app.Aw3VisibleCountryLabels > 0);
                        Require(app.Aw3VisibleCountryLabels > 0, "Thematic names did not appear on " + topic);
                    }
                    if (topic == "NaturalProvinces")
                    {
                        var field = Shader.GetGlobalTexture("_ParchmentDistricts") as Texture2D;
                        var palette = Shader.GetGlobalTexture("_ParchmentThemeColors") as Texture2D;
                        Require(field && field != districts && field.width == world.Width && palette, "Province display reused city holdings");
                        var raster = field.GetPixelData<int>(0);
                        int id = world.Map.NaturalProvinces.ProvinceAt(tile), slot = raster[tile];
                        Require(id > 0 && slot > 0 && palette.GetPixel(slot % palette.width, slot / palette.width).a == slot,
                            "Province fill missing from the live palette");
                        foreach (int member in world.Map.NaturalProvinces.TilesOf(id))
                            Require(raster[member] == slot, "Province was split on the GPU");
                        Require(Enumerable.Range(0, world.Map.Count).Any(t => world.TileCity[t] < 0 && raster[t] > 0),
                            "Unsettled land has no rendered natural provinces");
                    }
                    else if (topic != "Terrain")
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
                if (topic == "NaturalProvinces")
                {
                    int id = world.Map.NaturalProvinces.ProvinceAt(tile);
                    Require(label.Contains("自然省块 #" + id) && note.Contains("平方公里"), "Live province pick disagrees with geography");
                    Require(root.Q("ecTerritoryHover").Q<Label>().text.Contains("#" + id), "Province hover disagrees with click");
                }
                if (topic == "Religion") Require(label == city.Name && note == city.Religion.Name, "Inspector differs from the city's faith");
                if (topic == "Development") Require(label == city.Name && note.EndsWith(" 座"), "No live construction count for the selected city");
                File.AppendAllText(Path.Combine(Output, "report.txt"), topic + " · " + city.Name + " · " + label + " · " + note.Replace("\n", " / ") + "\n");
                if (topic == "Religion" || topic == "Development" || topic == "Terrain" || topic == "NaturalProvinces" || topic == "Political")
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, topic + ".png"), Camera.main, target);
            }
            // Point just inside an otherwise unheld tile whose three neighbours share a
            // faith. The curved ink and the real pointer must agree there, too.
            Click(root.Q("ecParchmentModeReligion")); await Settle();
            var faithMap = new ParchmentThemeMap(world, ParchmentTheme.Religion);
            // Distinct X/Y weights also identify the particular city when two neighbours
            // have the same faith; a camera round trip can tip an exact diagonal tie.
            const float sx = .40f, sy = .46f;
            int winner = -1, corner = -1;
            for (int y = 2; y < world.Height-2 && corner < 0; y++)
            for (int x = 1; x < world.Width-1 && corner < 0; x++)
            {
                int sw = y*world.Width+x, se = sw+1, nw = sw+world.Width, ne = nw+1;
                if (FlatTerrainAnalysis.AreaWater(app.World.Water[sw]) || FlatTerrainAnalysis.AreaWater(app.World.Water[se]) ||
                    FlatTerrainAnalysis.AreaWater(app.World.Water[nw]) || FlatTerrainAnalysis.AreaWater(app.World.Water[ne])) continue;
                var ids = world.TileCity;
                winner = faithMap.PickCity(ids[sw], ids[se], ids[nw], ids[ne], sx, sy);
                if (faithMap.ForCity(ids[sw]) == null && faithMap.ForCity(winner) != null) corner = sw;
            }
            Require(corner >= 0, "No rounded inland faith boundary found");
            var edge = PlanetCoordinateSystem.FromMapUV((corner % world.Width + .5 + sx) / world.Width, (corner / world.Width + .5 + sy) / world.Height);
            nav.BeginTownView(edge, 24, app.CalendarDay); await Settle();
            Require(nav.TryProjectLocationToScreen(edge, out var edgeScreen), "Cannot project curved faith boundary");
            var edgePoint = new Vector2(edgeScreen.x / Screen.width * root.layout.width, (1 - edgeScreen.y / Screen.height) * root.layout.height);
            Require(nav.TryGetPlanetLocation(edgeScreen, out var actualEdge), "Projected edge has no terrain hit");
            double actualX = PlanetCoordinateSystem.MapU(actualEdge) * world.Width, actualY = PlanetCoordinateSystem.MapV(actualEdge) * world.Height;
            var expectedWater = FlatGeographicSurface.WaterAt(world.Map, new FlatSeaPoint(edge.Longitude * 180 / Math.PI, edge.Latitude * 180 / Math.PI));
            var actualWater = FlatGeographicSurface.WaterAt(world.Map, new FlatSeaPoint(actualEdge.Longitude * 180 / Math.PI, actualEdge.Latitude * 180 / Math.PI));
            Click(viewport, edgePoint); await Settle();
            var chosenCell = (Vector2?)type.GetField("themePickedCell", Private).GetValue(app);
            int swId = world.TileCity[corner], seId = world.TileCity[corner+1];
            int nwId = world.TileCity[corner+world.Width], neId = world.TileCity[corner+world.Width+1];
            File.AppendAllText(Path.Combine(Output, "report.txt"), $"Edge target={corner % world.Width + .5 + sx:F3},{corner / world.Width + .5 + sy:F3} ({expectedWater}) " +
                $"ray={actualX:F3},{actualY:F3} ({actualWater}) picked={type.GetField("parchmentTile",Private).GetValue(app)} " +
                $"sample={chosenCell} neighbours={swId}/{seId}/{nwId}/{neId} expected={faithMap.ForCity(winner).City.Name} observed={root.Q<Label>("ecParchmentName").text}\n");
            Require(root.Q<Label>("ecParchmentName").text == faithMap.ForCity(winner).City.Name,
                "Near the rounded corner the inspector used the square source tile");
            File.AppendAllText(Path.Combine(Output, "report.txt"), "Rounded inland edge picked the printed city: " + faithMap.ForCity(winner).City.Name + "\n");
            Click(root.Q("ecParchmentModeNaturalProvinces")); await Settle();
            int idAtCorner = ParchmentThemeMap.PickNaturalProvince(world.Map.NaturalProvinces.ProvinceAt(corner),
                world.Map.NaturalProvinces.ProvinceAt(corner + 1), world.Map.NaturalProvinces.ProvinceAt(corner + world.Width),
                world.Map.NaturalProvinces.ProvinceAt(corner + world.Width + 1), sx, sy);
            Click(viewport, edgePoint); await Settle();
            string provinceName = "自然省块 #" + idAtCorner;
            Require(root.Q<Label>("ecParchmentName").text.Contains(provinceName) && root.Q<Label>("tileInfo").text.Contains(provinceName + " ·"),
                "The tile inspector and the curved province on the map disagree");
            int inland = InteriorSample(world.Map);
            var inlandLocation = PlanetCoordinateSystem.FromMapUV((inland % world.Width + .5) / world.Width, (inland / world.Width + .5) / world.Height);
            nav.BeginTownView(inlandLocation, 22f, app.CalendarDay); await Settle();
            Require(nav.TryProjectLocationToScreen(inlandLocation, out var inlandScreen), "Cannot project inland province");
            Click(viewport, new Vector2(inlandScreen.x / Screen.width * root.layout.width, (1 - inlandScreen.y / Screen.height) * root.layout.height));
            await Settle();
            FlatPlayViewCapture.SavePng(Path.Combine(Output, "ProvinceFrontiers.png"), Camera.main, target);

            var provinceField = Shader.GetGlobalTexture("_ParchmentDistricts") as Texture2D;
            int island = Enumerable.Range(world.Map.Count / 4, world.Map.Count / 2)
                .First(t => world.Map.Water[t] == WaterKind.DeepOcean && OpenSea(t));
            bool OpenSea(int t)
            {
                for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    if (world.Map.NaturalProvinces.ProvinceAt(world.Map.Index(t % world.Width + dx, t / world.Width + dy)) > 0) return false;
                return true;
            }
            int seatSlot = await GpuDistrict(provinceField, tile);
            Require(seatSlot > 0 && await GpuDistrict(provinceField, island) == 0, "Unexpected GPU coastal baseline");
            int oldInland = world.Map.NaturalProvinces.ProvinceAt(tile);
            root.Q<DropdownField>("brush").index = 0;
            var height = root.Q<DropdownField>("height");
            height.index = 6;
            var raised = app.ApplyTerrainBrushAtTile(island, FlatBrushMode.SetHeight);
            await Settle();
            int islandId = world.Map.NaturalProvinces.ProvinceAt(island);
            Require(raised.AnyChanged && islandId > 0 && await GpuDistrict(provinceField, island) > 0 && world.TileCity[island] < 0,
                "The real brush failed to publish a new, unsettled island");
            var surface = type.GetField("provinceSurface", Private).GetValue(app);
            Require(ReferenceEquals(provinceField, Shader.GetGlobalTexture("_ParchmentDistricts")) &&
                (Texture2D)surface.GetType().GetField("patch", Private).GetValue(surface) != null,
                "The D3D11 brush replaced the atlas or failed to use its regional upload");
            height.index = 0;
            var submerged = app.ApplyTerrainBrushAtTile(island, FlatBrushMode.SetHeight);
            await Settle();
            Require(submerged.AnyChanged && world.Map.NaturalProvinces.ProvinceAt(island) == 0 &&
                await GpuDistrict(provinceField, island) == 0 && await GpuDistrict(provinceField, tile) == seatSlot &&
                world.Map.NaturalProvinces.ProvinceAt(tile) == oldInland, "Local flooding disturbed distant province geography or ink");
            int colorSlots = (int)Shader.GetGlobalVector("_ParchmentTheme").z;
            height.index = 6; app.ApplyTerrainBrushAtTile(island, FlatBrushMode.SetHeight); await Settle();
            Require(world.Map.NaturalProvinces.ProvinceAt(island) > islandId && await GpuDistrict(provinceField, island) > 0 &&
                (int)Shader.GetGlobalVector("_ParchmentTheme").z == colorSlots, "A retired island leaked a GPU palette slot");
            height.index = 0; app.ApplyTerrainBrushAtTile(island, FlatBrushMode.SetHeight); await Settle();
            File.AppendAllText(Path.Combine(Output, "report.txt"), $"Real brush, D3D11 subregion upload and readback: ocean → island #{islandId} → ocean, distant province #{oldInland} retained.\n");

            layer.index = (int)MapLayer.Natural; map.CompleteLayerWarmup(); await Settle();
            Require(bar.resolvedStyle.display == DisplayStyle.None || bar.ClassListContains("ec-hidden"), "Map modes obstruct natural observation");
            var prior = world.Map;
            var driver = EmpireCoreDriver.Instance;
            var priorRunner = driver.Runner;
            var people = world.Cities.Where(c => c.Alive).ToDictionary(c => c.Id, c => c.Population);
            int priorRealms = world.Realms.Count(r => r.Alive), priorMonth = world.Month;
            double priorDay = app.CalendarDay;
            type.GetMethod("RebuildFromHud", Private).Invoke(app, null);
            Require(app.Busy, "HUD did not start the terrain rebuild");
            await Wait(() => !app.Busy);
            await Settle();
            Require(!ReferenceEquals(prior, app.World) && ReferenceEquals(world.Map, app.World) &&
                ReferenceEquals(priorRunner, driver.Runner) && ReferenceEquals(world, driver.World),
                "Rebuilding terrain replaced the civilization session or failed to install it");
            Require(Math.Abs(priorDay - app.CalendarDay) < 1e-6 && world.Month == priorMonth &&
                priorRealms == world.Realms.Count(r => r.Alive) && world.Cities.Count(c => c.Alive) == people.Count &&
                people.All(p => world.Cities[p.Key].Population == p.Value) &&
                world.CityAt(tile) == city && world.Map.NaturalProvinces.ProvinceAt(tile) == oldInland,
                "Terrain rebuild changed the saved calendar, settlements, population, or distant province");
            File.AppendAllText(Path.Combine(Output, "report.txt"), $"HUD terrain rebuild retained the live runner, day {priorDay:R}, {priorRealms} realms, {people.Count} cities and their populations.\n");
            Require(failure == null, failure);
            File.AppendAllText(Path.Combine(Output, "report.txt"), "PASS all eight controls, dock move/fold, map ownership, held district reuse, real viewport hover/click, and natural-layer exit.\n");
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
