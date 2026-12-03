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
        Application.logMessageReceived += OnLog;
        try
        {
            Log($"Unity {Application.unityVersion} / {SystemInfo.graphicsDeviceType} / {SystemInfo.graphicsDeviceName}");
            FlatWorldApp app = null;
            await Until(() => (app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && app.World != null && !app.Busy &&
                EmpireCoreDriver.Instance && ReferenceEquals(EmpireCoreDriver.Instance.World?.Map, app.World), "generated world");
            var w = EmpireCoreDriver.Instance.World;
            var type = typeof(FlatWorldApp);
            type.GetField("paused", Private).SetValue(app, true);
            var document = app.GetComponentInChildren<UIDocument>();
            var ui = document.rootVisualElement;
            panel = document.panelSettings;
            target = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            panel.targetTexture = target;
            panel.clearColor = true; panel.colorClearValue = Color.clear;
            var map = app.GetComponentInChildren<FlatMapRenderer>();
            var nav = app.Navigation;
            var viewport = (VisualElement)type.GetField("viewport", Private).GetValue(app);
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
            Snap("01-domain");
            Log($"Globe click: {top.Name} > {lord.Name} > {leaf.Name}; selected {Name()}, no texture upload.");
            var planField = type.GetField("aw3LabelPlan", Private);
            AW3MapLabelPlan Labels() => (AW3MapLabelPlan)planField.GetValue(app);
            type.GetField("aw3MapLabelsEnabled", Private).SetValue(app, true);
            type.GetMethod("SyncAW3Visibility", Private).Invoke(app, null);
            await Until(() => Labels()?.CountryLabels.Any(e => e.DisplayName == top.Name) == true, "fitted domain label");
            var oldPlan = Labels();
            var oldLabel = oldPlan.CountryLabels.Single(e => e.DisplayName == top.Name);
            w.TerritoryRevision++;
            await Until(() => heldField.updateCount != revision && !ReferenceEquals(Labels(), oldPlan) &&
                Labels()?.CountryLabels.Any(e => e.DisplayName == top.Name) == true, "refreshed claims and labels");
            Check(ReferenceEquals(oldLabel, Labels().CountryLabels.Single(e => e.DisplayName == top.Name)),
                "unchanged territory forced a second label fit");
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
            Choose("ecParchmentCities"); Check(Name() == leaf.Capital.Name, "city jurisdiction");
            await Settle(); Snap("05-cities");
            Choose("ecParchmentKingdomTitles"); Check(Name() == title.data.name, "kingdom title");
            await Settle(); Snap("03-title");
            Choose("ecParchmentEmpireTitles"); Check(Name() == core.name, "imperial legal core");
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
            type.GetMethod("ClearParchmentSelection", Private).Invoke(app, null);
            Check(Focus().y == 0 && !ui.Q("ecParchmentCard").ClassListContains("ec-has-region"), "clear selection");
            Choose("ecParchmentMap", ui.Q("ecRailList")[4]);
            await Settle();
            Check(layers.index == (int)MapLayer.Nations && app.Aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts,
                "ordinary civilization mode was changed");
            Check(ui.Q("ecParchmentLevels").resolvedStyle.display == DisplayStyle.None, "hidden after exit");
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
            Check(failure == null, failure);
            Log("PASS real pointer hover, selection, repeated click, two drill levels, two back steps, five levels, drag, regional pick, clearance and prior political mode.");
            exitCode = 0;
        }
        catch (Exception e) { Log(e.ToString()); }
        finally
        {
            Application.logMessageReceived -= OnLog;
            if (panel) panel.targetTexture = null;
            if (target) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            SessionState.EraseString(Key);
            EditorApplication.Exit(exitCode);
        }
    }
}
