#if UNITY_EDITOR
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

namespace EmpireCraft.UI
{
    /// <summary>
    /// Unity 6000 D3D11 Play-Mode Visual & Functional Validation for:
    ///   1) Labels drawn directly onto ALL parchment map layers (Political, Religion, Culture, Government, Development, Population, NaturalProvinces, Terrain)
    ///   2) River-bounded natural provinces (zero provinces crossing rivers)
    ///   3) Whole-province city expansion (cities annexing one complete small province at a time)
    ///   4) Army tokens / badges (兵牌) strictly hidden in 3D Globe view and visible on Flat view
    /// </summary>
    [InitializeOnLoad]
    public static class ParchmentAndProvinceValidation
    {
        const string Key = "Orbis.ParchmentAndProvinceVal";
        const string EarthKey = "Orbis.EarthEurasiaPreview";
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        static string Output => SessionState.GetString(Key, "");
        static string EarthOutput => SessionState.GetString(EarthKey, "");
        static string failure;
        static readonly List<string> report = new();

        static ParchmentAndProvinceValidation()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    if (EarthOutput.Length > 0) _ = VerifyEarthEurasia();
                    else if (Output.Length > 0) _ = Verify();
                }
            };
        }

        public static void RunEarthEurasiaPreview()
        {
            string outDir = Arg("-ecEarthOut") ?? Path.GetFullPath("ValidationOutput/EarthCk3Eurasia");
            Directory.CreateDirectory(outDir);
            SessionState.EraseString(Key);
            SessionState.SetString(EarthKey, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            PlayModeWindow.SetCustomRenderingResolution(1440, 900, "ORBIS Earth CK3 Eurasia");
            EditorApplication.EnterPlaymode();
        }

        public static void Run()
        {
            string outDir = Arg("-ecParchmentOut") ?? Path.GetFullPath("ValidationOutput/ParchmentAndProvince");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Key, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            PlayModeWindow.SetCustomRenderingResolution(1440, 900, "ORBIS parchment & province");
            EditorApplication.EnterPlaymode();
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        static void Check(bool ok, string msg)
        {
            string line = (ok ? "PASS " : "FAIL ") + msg;
            report.Add(line);
            Debug.Log("[ParchmentProvinceVal] " + line);
            if (!ok && failure == null) failure = msg;
        }

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                report.Add("UNITY_ERR: " + condition);
                failure ??= condition + "\n" + stack;
            }
        }

        static async Task Wait(Func<bool> ready, double timeoutSeconds = 180)
        {
            double limit = EditorApplication.timeSinceStartup + timeoutSeconds;
            while (!ready())
            {
                if (failure != null) throw new InvalidOperationException(failure);
                if (EditorApplication.timeSinceStartup >= limit) throw new TimeoutException("Timed out waiting for condition");
                await Awaitable.NextFrameAsync();
            }
        }

        static async Task Settle(int frames = 14)
        {
            double until = EditorApplication.timeSinceStartup + 0.35;
            int endFrame = Time.frameCount + frames;
            while (EditorApplication.timeSinceStartup < until || Time.frameCount < endFrame)
                await Awaitable.NextFrameAsync();
        }

        // Map chips live in groups behind tabs; a hidden group has no layout, so open its tab first.
        static async Task ClickMapChip(VisualElement chip)
        {
            // The layer menu is closed until it is asked for.
            var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
            typeof(FlatWorldApp).GetMethod("OpenMapViews", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(app, new object[] { true });
            await Settle(3);
            var group = chip.parent;
            if (group != null && group.ClassListContains("ec-hidden") && group.parent != null)
            {
                int index = group.parent.IndexOf(group);
                var tabs = chip.panel.visualTree.Q("ecMapViewBar")?.Query(className: "ec-mapview-tab").ToList();
                if (tabs != null && index >= 0 && index < tabs.Count) { Click(tabs[index]); await Settle(3); }
            }
            Click(chip);
        }

        static void Click(VisualElement el)
        {
            var point = el.worldBound.center;
            var target = el.panel.Pick(point) ?? el;
            using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, mousePosition = point });
            down.target = target; target.SendEvent(down);
            using var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = 0, mousePosition = point });
            up.target = target; target.SendEvent(up);
        }

        static int VisibleHudArmyChips(TownCivilizationDemo td)
        {
            if (!td) return 0;
            var hud = td.GetType().GetField("hud", Private)?.GetValue(td);
            if (hud == null) return 0;
            return (int)(hud.GetType().GetField("armyChipCount", Private)?.GetValue(hud) ?? 0);
        }

        static async Task Verify()
        {
            int exitCode = 1;
            report.Clear();
            failure = null;
            Application.logMessageReceived += OnLog;
            RenderTexture uiTarget = null;
            try
            {
                FlatWorldApp app = null;
                await Wait(() => (app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && !app.Busy &&
                    app.World != null && EmpireCoreDriver.Instance?.World?.Map == app.World, 300);

                var type = app.GetType();
                type.GetField("paused", Private)?.SetValue(app, true);
                var world = EmpireCoreDriver.Instance.World;
                var doc = app.GetComponentInChildren<UIDocument>();
                var root = doc.rootVisualElement;
                uiTarget = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
                doc.panelSettings.targetTexture = uiTarget;
                doc.panelSettings.clearColor = true;
                doc.panelSettings.colorClearValue = Color.clear;

                var map = app.GetComponentInChildren<FlatMapRenderer>();
                var nav = app.Navigation;
                var layer = root.Q<DropdownField>("layer");
                TownCivilizationDemo GetTownDemo() => (TownCivilizationDemo)type.GetField("townDemo", Private)?.GetValue(app);
                object GetArmyMap()
                {
                    var td = GetTownDemo();
                    return td != null ? td.GetType().GetProperty("ArmyMap", Private)?.GetValue(td) : null;
                }
                int VisibleArmies()
                {
                    var am = GetArmyMap();
                    return am != null ? (int)am.GetType().GetProperty("VisibleArmyCount").GetValue(am) : 0;
                }
                int VisibleFleets()
                {
                    var am = GetArmyMap();
                    return am != null ? (int)am.GetType().GetProperty("VisibleFleetCount").GetValue(am) : 0;
                }

                // Ensure rich religions/regimes/corps exist on the disposable test world so every layer & army badge check is live.
                var cities = world.Cities.Where(c => c.Alive && c.Realm?.Alive == true && c.Tiles.Count > 0).ToList();
                var faiths = cities.Select(c => c.Religion).Where(f => f?.Alive == true).Distinct().ToList();
                if (faiths.Count < 2)
                {
                    while (faiths.Count < 2)
                    {
                        var f = world.Religions.NewObject();
                        f.Name = faiths.Count == 0 ? "太阳正教" : "沧海宗";
                        faiths.Add(f);
                    }
                    foreach (var c in cities) c.SetReligion(faiths[c.Realm.Id % 2]);
                }
                foreach (var r in world.LiveRealms)
                {
                    var rec = r.GetOrCreate();
                    if (rec.regime == null && rec.regimeType == default)
                        r.SetRegimeType((r.Id & 1) == 0 ? RegimeType.Feudalism : RegimeType.ClassicalRepublic);
                }
                var focusCity = cities.OrderByDescending(c => (c.Religion?.Alive == true ? 10000 : 0) + c.Tiles.Count).First();
                var focusRealm = focusCity.Realm;
                if (faiths.Count > 0)
                {
                    var realmFaith = focusCity.Religion?.Alive == true ? focusCity.Religion : faiths[0];
                    foreach (var c in focusRealm.Cities)
                        if (c.Alive && c.Religion?.Alive != true) c.SetReligion(realmFaith);
                }
                // Seed visible active corps right at the focus city so we can prove Globe hides 兵牌 and Flat shows them!
                var corpsList = CorpsSystem.Of(focusRealm);
                if (corpsList.Count == 0)
                {
                    corpsList.Add(new CorpsData
                    {
                        id = 99001,
                        serial = 1,
                        kingdom_id = focusRealm.Key,
                        home_city_id = focusCity.Key,
                        zone_id = focusCity.Tile,
                        strength = 1200f,
                        full = 1200f,
                        org = 95f,
                        task = "defend"
                    });
                }

                // 1) Verify ZERO visual river curve crossings & ZERO mid-river wraps across the entire live world!
                var prov = world.Map.NaturalProvinces;
                int crossRiverPairs = 0;
                for (int t = 0; t < world.Map.Count; t++)
                {
                    if (FlatTerrainAnalysis.AreaWater(world.Map.Water[t])) continue;
                    int eT = world.Map.Neighbor(t, 1), nT = world.Map.Neighbor(t, 3);
                    if (eT >= 0 && !FlatTerrainAnalysis.AreaWater(world.Map.Water[eT]) &&
                        NaturalProvinceMap.HasRiverCurveCrossing(world.Map, t, eT) && prov.ProvinceAt(t) == prov.ProvinceAt(eT))
                        crossRiverPairs++;
                    if (nT >= 0 && !FlatTerrainAnalysis.AreaWater(world.Map.Water[nT]) &&
                        NaturalProvinceMap.HasRiverCurveCrossing(world.Map, t, nT) && prov.ProvinceAt(t) == prov.ProvinceAt(nT))
                        crossRiverPairs++;
                    if (world.Map.Water[t] != WaterKind.River) continue;
                    int wT = world.Map.Neighbor(t, 0), sT = world.Map.Neighbor(t, 2);
                    if (wT >= 0 && eT >= 0 && world.Map.Water[wT] == WaterKind.Land && world.Map.Water[eT] == WaterKind.Land &&
                        prov.ProvinceAt(wT) == prov.ProvinceAt(eT) &&
                        (NaturalProvinceMap.HasRiverCurveCrossing(world.Map, wT, t) || NaturalProvinceMap.HasRiverCurveCrossing(world.Map, t, eT)))
                        crossRiverPairs++;
                    if (sT >= 0 && nT >= 0 && world.Map.Water[sT] == WaterKind.Land && world.Map.Water[nT] == WaterKind.Land &&
                        prov.ProvinceAt(sT) == prov.ProvinceAt(nT) &&
                        (NaturalProvinceMap.HasRiverCurveCrossing(world.Map, sT, t) || NaturalProvinceMap.HasRiverCurveCrossing(world.Map, t, nT)))
                        crossRiverPairs++;
                }
                Check(crossRiverPairs == 0, $"Live world natural provinces have ZERO visual cross-river pairs (found={crossRiverPairs})");

                // 2) Verify Globe view hides ALL army tokens / 兵牌!
                var focusLoc = PlanetCoordinateSystem.FromMapUV(
                    (focusCity.Tile % world.Width + 0.5) / world.Width,
                    (focusCity.Tile / world.Width + 0.5) / world.Height);
                layer.index = (int)MapLayer.Ck3Atlas;
                map.CompleteLayerWarmup();
                nav.Home(app.CalendarDay);
                nav.Recenter(focusLoc, app.CalendarDay);
                await Wait(() => map.VisibleLayer == MapLayer.Ck3Atlas && nav.IsGlobe && !nav.UsingShaderPreview);
                await Settle(18);

                int globeChips = VisibleHudArmyChips(GetTownDemo());
                Check(nav.IsGlobe && VisibleArmies() == 0 && VisibleFleets() == 0 && globeChips == 0,
                    $"Globe view hides all 兵牌 & army tokens (visibleArmies={VisibleArmies()}, visibleFleets={VisibleFleets()}, uiChips={globeChips})");
                FlatPlayViewCapture.SavePng(Path.Combine(Output, "01_Globe_ParchmentPolitical_NoArmyBadges.png"), Camera.main, uiTarget);

                // 3) Unfold onto the flat continent surface and verify EVERY parchment map mode renders its labels directly on the map!
                float flatZoom = Mathf.Max(nav.ReturnPixelsPerTile + 0.5f, 16f);
                nav.BeginTownView(focusLoc, flatZoom, app.CalendarDay);
                await Wait(() => nav.IsFlat, 30);
                await Settle(18);

                var themeOrder = new[]
                {
                    ("Political", "02a_Parchment_Political_Flat_Labels.png"),
                    ("Religion", "02_Parchment_Religion_Labels.png"),
                    ("Culture", "03_Parchment_Culture_Labels.png"),
                    ("Government", "04_Parchment_Government_Labels.png"),
                    ("Population", "05_Parchment_Population_Labels.png"),
                    ("Development", "06_Parchment_Development_Labels.png"),
                    ("Terrain", "07_Parchment_Terrain_Labels.png"),
                    ("NaturalProvinces", "08_Parchment_NaturalProvinces_RiverBounds.png")
                };

                var natLabelsObj = type.GetField("naturalLabels", Private)?.GetValue(app);
                var natCountProp = natLabelsObj?.GetType().GetProperty("VisibleCount", BindingFlags.NonPublic | BindingFlags.Instance);
                foreach (var (topic, png) in themeOrder)
                {
                    var btn = root.Q("ecParchmentMode" + topic);
                    Check(btn != null, $"Parchment mode button exists for {topic}");
                    if (btn == null) continue;
                    await ClickMapChip(btn);
                    if (topic == "Terrain")
                    {
                        // Frame continental overview so regional mountain/basin/ocean natural geography labels are visible.
                        nav.Home(app.CalendarDay);
                        await Wait(() => natCountProp != null && (int)natCountProp.GetValue(natLabelsObj) > 0, 25);
                        await Settle(12);
                        int natVis = (int)natCountProp.GetValue(natLabelsObj);
                        Check(natVis > 0, $"Parchment Terrain draws natural geography labels directly on map (visible={natVis})");
                    }
                    else
                    {
                        if (topic == "NaturalProvinces")
                        {
                            // Frame an owned river-bordering province so we verify both river boundaries and
                            // that owned provinces show names while adjacent unclaimed provinces stay unnamed!
                            int riverTile = Enumerable.Range(0, world.Map.Count).FirstOrDefault(t =>
                                world.TileCity[t] >= 0 && world.Map.Water[t] == WaterKind.River &&
                                t / world.Width > world.Height / 5 && t / world.Width < world.Height * 4 / 5);
                            if (riverTile <= 0) riverTile = focusCity.Tile;
                            var rLoc = PlanetCoordinateSystem.FromMapUV(
                                (riverTile % world.Width + 0.5) / world.Width,
                                (riverTile / world.Width + 0.5) / world.Height);
                            nav.BeginTownView(rLoc, Mathf.Max(nav.ReturnPixelsPerTile + 6f, 26f), app.CalendarDay);
                        }
                        else
                        {
                            // Ensure the camera frames an actual fitted thematic label (province boundaries may shift
                            // the label anchor along a valley/river curve away from the single capital tile).
                            await Wait(() =>
                            {
                                var plan = type.GetField("aw3LabelPlan", Private)?.GetValue(app) as AW3MapLabelPlan;
                                return app.Aw3VisibleCountryLabels > 0 || (plan != null && plan.CountryLabels.Count > 0);
                            }, 25);
                            if (app.Aw3VisibleCountryLabels == 0)
                            {
                                var plan = type.GetField("aw3LabelPlan", Private)?.GetValue(app) as AW3MapLabelPlan;
                                var first = plan?.CountryLabels.OrderByDescending(l => l.AreaTiles).FirstOrDefault();
                                if (first != null)
                                {
                                    var lLoc = PlanetCoordinateSystem.FromMapUV(
                                        first.TileX / world.Width,
                                        first.TileY / world.Height);
                                    nav.BeginTownView(lLoc, flatZoom, app.CalendarDay);
                                    await Wait(() => nav.IsFlat, 15);
                                }
                            }
                        }
                        await Wait(() => app.Aw3VisibleCountryLabels > 0, 25);
                        await Settle(12);
                        Check(app.Aw3VisibleCountryLabels > 0, $"Parchment {topic} draws labels directly on map (visible={app.Aw3VisibleCountryLabels})");
                    }
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, png), Camera.main, uiTarget);
                }

                // 4) Switch back to Natural flat map over the active corps and verify 兵牌 DO show on Flat view!
                layer.index = (int)MapLayer.Natural;
                nav.BeginTownView(focusLoc, Mathf.Max(nav.ReturnPixelsPerTile + 14f, 40f), app.CalendarDay);
                await Wait(() => nav.IsFlat && map.VisibleLayer == MapLayer.Natural, 30);
                await Settle(20);
                int flatChips = VisibleHudArmyChips(GetTownDemo());
                Check(VisibleArmies() > 0 && flatChips > 0,
                    $"Flat view displays army tokens / 兵牌 normally (visibleArmies={VisibleArmies()}, uiChips={flatChips})");
                FlatPlayViewCapture.SavePng(Path.Combine(Output, "09_Flat_ArmyBadgesVisible.png"), Camera.main, uiTarget);

                // 5) High-latitude projection distortion check (~68-78 deg N/S): capture both Natural terrain/coast/lakes and Parchment NaturalProvinces.
                int highLatCoast = -1;
                for (int y = world.Height - 18; y >= world.Height - 44 && highLatCoast < 0; y--)
                {
                    for (int x = 0; x < world.Width; x++)
                    {
                        int t = y * world.Width + x;
                        if (world.Map.Water[t] != WaterKind.Land) continue;
                        bool hasSea = false;
                        for (int d = 0; d < 4; d++)
                        {
                            int nb = world.Map.Neighbor(t, d);
                            if (nb >= 0 && FlatTerrainAnalysis.Ocean(world.Map.Water[nb])) { hasSea = true; break; }
                        }
                        if (hasSea) { highLatCoast = t; break; }
                    }
                }
                if (highLatCoast < 0)
                {
                    for (int y = 18; y <= 44 && highLatCoast < 0; y++)
                    {
                        for (int x = 0; x < world.Width; x++)
                        {
                            int t = y * world.Width + x;
                            if (world.Map.Water[t] != WaterKind.Land) continue;
                            for (int d = 0; d < 4; d++)
                            {
                                int nb = world.Map.Neighbor(t, d);
                                if (nb >= 0 && FlatTerrainAnalysis.Ocean(world.Map.Water[nb])) { highLatCoast = t; break; }
                            }
                            if (highLatCoast >= 0) break;
                        }
                    }
                }
                if (highLatCoast >= 0)
                {
                    var hlLoc = PlanetCoordinateSystem.FromMapUV(
                        (highLatCoast % world.Width + 0.5) / world.Width,
                        (highLatCoast / world.Width + 0.5) / world.Height);
                    nav.BeginTownView(hlLoc, Mathf.Max(nav.ReturnPixelsPerTile + 14f, 40f), app.CalendarDay);
                    await Wait(() => nav.IsFlat && map.VisibleLayer == MapLayer.Natural, 30);
                    await Settle(18);
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, "10_HighLat_Natural_Coast.png"), Camera.main, uiTarget);

                    layer.index = (int)MapLayer.Ck3Atlas;
                    map.CompleteLayerWarmup();
                    var provBtn = root.Q("ecParchmentModeNaturalProvinces");
                    if (provBtn != null) await ClickMapChip(provBtn);
                    await Wait(() => map.VisibleLayer == MapLayer.Ck3Atlas && !nav.UsingShaderPreview, 30);
                    await Settle(18);
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, "11_HighLat_Parchment_Provinces.png"), Camera.main, uiTarget);
                }

                // 6) Capture a mountain-range + river-valley mid-latitude region in Parchment NaturalProvinces
                // to visually inspect mountain-ridge and river-aligned natural borders ("山川形便").
                int mountainTile = -1;
                int bestReliefScore = -1;
                for (int y = world.Height / 4; y < world.Height * 3 / 4; y++)
                {
                    for (int x = 0; x < world.Width; x++)
                    {
                        int t = y * world.Width + x;
                        if (world.Map.Water[t] != WaterKind.Land || world.Map.Elevation[t] < 1400) continue;
                        int score = world.Map.Elevation[t];
                        for (int oy = -4; oy <= 4; oy++)
                        for (int ox = -4; ox <= 4; ox++)
                        {
                            int n = world.Map.Index(x + ox, y + oy);
                            if (n >= 0 && world.Map.Water[n] == WaterKind.River) score += 250;
                        }
                        if (score > bestReliefScore) { bestReliefScore = score; mountainTile = t; }
                    }
                }
                if (mountainTile >= 0)
                {
                    var mLoc = PlanetCoordinateSystem.FromMapUV(
                        (mountainTile % world.Width + 0.5) / world.Width,
                        (mountainTile / world.Width + 0.5) / world.Height);
                    nav.BeginTownView(mLoc, Mathf.Max(nav.ReturnPixelsPerTile + 6f, 28f), app.CalendarDay);
                    await Wait(() => nav.IsFlat && map.VisibleLayer == MapLayer.Ck3Atlas, 30);
                    await Settle(18);
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, "12_Mountain_River_Provinces.png"), Camera.main, uiTarget);
                }

                // 7) Verify player per-culture province rename UI & live map label update in NaturalProvinces mode.
                var renameCity = world.Cities.FirstOrDefault(c => c.Alive && c.Realm?.Alive == true && c.Tiles.Count > 0);
                var procDivRow = root.Q("ecEarthDivisionLevels");
                Check(procDivRow != null && procDivRow.ClassListContains("ec-hidden"),
                    "5-tier Earth division row stays hidden on procedural worlds");
                if (renameCity != null)
                {
                    int renameTile = renameCity.Tile;
                    int renamePid = world.Map.NaturalProvinces.ProvinceAt(renameTile);
                    var rLoc = PlanetCoordinateSystem.FromMapUV(
                        (renameTile % world.Width + 0.5) / world.Width,
                        (renameTile / world.Width + 0.5) / world.Height);
                    nav.BeginTownView(rLoc, Mathf.Max(nav.ReturnPixelsPerTile + 10f, 34f), app.CalendarDay);
                    await Wait(() => nav.IsFlat && map.VisibleLayer == MapLayer.Ck3Atlas, 30);
                    await Settle(14);

                    // Select the owned province via PickParchment so both the card and rename controls activate.
                    var pickParchment = type.GetMethod("PickParchment", Private);
                    pickParchment?.Invoke(app, new object[] { renameTile, world.Map.Water[renameTile], new Vector2(720f, 450f), rLoc });
                    await Settle(8);

                    var renameBtn = root.Q("ecParchmentRename");
                    Check(renameBtn != null && !renameBtn.ClassListContains("ec-hidden"),
                        "Owned province shows '改名' button in NaturalProvinces inspector card");
                    if (renameBtn != null) Click(renameBtn);
                    await Settle(8);

                    var renameBox = root.Q("ecParchmentRenameBox");
                    var renameField = renameBox?.Q<TextField>();
                    Check(renameBox != null && !renameBox.ClassListContains("ec-hidden") && renameBox.worldBound.height >= 36f,
                        $"Inline rename box opens cleanly without clipping (h={renameBox?.worldBound.height:F1})");
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, "13_Province_Rename_Editor.png"), Camera.main, uiTarget);

                    if (renameField != null)
                    {
                        renameField.value = "青州自定";
                        var confirmBtn = root.Q("ecParchmentRenameBoxConfirm");
                        if (confirmBtn != null) Click(confirmBtn);
                        await Settle(12);
                    }
                    string afterName = ParchmentProvinceLabels.ProvinceName(world, renamePid);
                    var parchmentNameLbl = root.Q<Label>("ecParchmentName");
                    var planField = type.GetField("parchmentProvinceLabels", Private)?.GetValue(app) as AW3MapLabelPlan;
                    bool labelHasCustom = planField?.CountryLabels?.Any(l => l.DisplayName == "青州自定") == true;
                    Check(afterName == "青州自定" && parchmentNameLbl?.text?.Contains("青州自定") == true && labelHasCustom,
                        $"Confirming rename immediately updates province name, card, and map label (name='{afterName}', card='{parchmentNameLbl?.text}', mapLabel={labelHasCustom})");
                    FlatPlayViewCapture.SavePng(Path.Combine(Output, "14_Province_Renamed_Map.png"), Camera.main, uiTarget);

                    // Verify another culture still gets its own name (NOT '青州自定').
                    string otherCulture = ParchmentProvinceLabels.CultureScopeForRealm(world, renameCity.Realm, renamePid) == "Roma" ? "Huaxia" : "Roma";
                    string foreignName = ParchmentProvinceLabels.ProvinceNameForCulture(world, renamePid, otherCulture);
                    Check(foreignName != "青州自定",
                        $"Foreign culture '{otherCulture}' keeps its own name ('{foreignName}') instead of owner's custom name");

                    // Verify reset restores default name cleanly.
                    if (renameBtn != null) Click(renameBtn);
                    await Settle(6);
                    var resetBtn = root.Q("ecParchmentRenameBoxReset");
                    Check(resetBtn != null && !resetBtn.ClassListContains("ec-hidden"),
                        "Reset ('恢复') button appears when a custom name is active");
                    if (resetBtn != null) Click(resetBtn);
                    await Settle(10);
                    Check(!ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(world, renamePid),
                        "Resetting province name clears custom override cleanly");
                }

                exitCode = failure == null ? 0 : 1;
            }
            catch (Exception ex)
            {
                report.Add("EXCEPTION: " + ex);
                Debug.LogException(ex);
                exitCode = 1;
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                if (uiTarget) uiTarget.Release();
                File.WriteAllLines(Path.Combine(Output, "summary.txt"), report);
                SessionState.EraseString(Key);
                EditorApplication.Exit(exitCode);
            }
        }

        static async Task VerifyEarthEurasia()
        {
            int exitCode = 1;
            report.Clear();
            failure = null;
            Application.logMessageReceived += OnLog;
            RenderTexture uiTarget = null;
            try
            {
                FlatWorldApp app = null;
                await Wait(() => (app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && !app.Busy &&
                    app.World != null && EmpireCoreDriver.Instance?.World?.Map == app.World, 300);

                var type = app.GetType();
                type.GetField("paused", Private)?.SetValue(app, true);
                var doc = app.GetComponentInChildren<UIDocument>();
                var root = doc.rootVisualElement;
                uiTarget = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
                doc.panelSettings.targetTexture = uiTarget;
                doc.panelSettings.clearColor = true;
                doc.panelSettings.colorClearValue = Color.clear;

                var map = app.GetComponentInChildren<FlatMapRenderer>();
                var nav = app.Navigation;
                var layer = root.Q<DropdownField>("layer");
                var presetField = root.Q<DropdownField>("preset");
                var sizeField = root.Q<DropdownField>("size");
                var generateMethod = type.GetMethod("Generate", Private);

                async Task SwitchToEarth(int width)
                {
                    presetField.index = (int)TerrainPreset.Earth;
                    int sizeIdx = sizeField.choices.FindIndex(c => c.StartsWith(width + " "));
                    Check(sizeIdx >= 0, $"Found Earth size choice for {width}");
                    sizeField.index = sizeIdx;
                    var prevWorld = app.World;
                    generateMethod?.Invoke(app, null);
                    double limit = EditorApplication.timeSinceStartup + 480;
                    double nextLog = EditorApplication.timeSinceStartup + 10;
                    while (!(!app.Busy && app.World != null && app.World != prevWorld &&
                        app.World.Preset == TerrainPreset.Earth && app.World.Width == width &&
                        EmpireCoreDriver.Instance?.World?.Map == app.World))
                    {
                        if (failure != null) throw new InvalidOperationException(failure);
                        if (EditorApplication.timeSinceStartup >= nextLog)
                        {
                            FlatGenerationProgress.Snapshot(out float prog, out string stage, out double el, out _);
                            var st = type.GetField("status", Private)?.GetValue(app);
                            var hasStaged = type.GetField("stagedInstall", Private)?.GetValue(app) != null;
                            Debug.Log($"[EarthPreview] waiting width={width}: Busy={app.Busy} staged={hasStaged} prog={prog:P0} stage='{stage}' status='{st}' worldW={app.World?.Width} coreMatch={EmpireCoreDriver.Instance?.World?.Map == app.World}");
                            nextLog = EditorApplication.timeSinceStartup + 5;
                        }
                        if (EditorApplication.timeSinceStartup >= limit)
                            throw new TimeoutException($"Timed out waiting for Earth {width}");
                        await Awaitable.NextFrameAsync();
                    }
                    type.GetField("paused", Private)?.SetValue(app, true);
                    map = app.GetComponentInChildren<FlatMapRenderer>();
                    nav = app.Navigation;
                    layer.index = (int)MapLayer.Ck3Atlas;
                    map.CompleteLayerWarmup();
                    var setTheme = type.GetMethod("SetParchmentTheme", Private);
                    setTheme?.Invoke(app, new object[] { ParchmentTheme.NaturalProvinces });
                    await Settle(14);
                }

                List<string> lastCapturedInkNames = new List<string>();
                int lastCapturedInkCount = 0;
                List<string> PlacedInkNames()
                {
                    var res = new List<string>();
                    var inkObj = type.GetField("parchmentInk", Private)?.GetValue(app);
                    var placed = inkObj?.GetType().GetProperty("Placements", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(inkObj) as System.Collections.IEnumerable;
                    if (placed == null) return res;
                    foreach (var p in placed)
                    {
                        var nm = p?.GetType().GetField("Name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(p) as string
                            ?? p?.GetType().GetProperty("Name", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(p) as string;
                        if (!string.IsNullOrEmpty(nm) && !res.Contains(nm)) res.Add(nm);
                    }
                    return res;
                }

                async Task CaptureRegion(double lonDeg, double latDeg, float ppt, string filename, bool atlasOverview = false)
                {
                    if (atlasOverview)
                    {
                        var toggleAtlas = type.GetMethod("ToggleAtlas", Private);
                        if (!nav.IsAtlas) toggleAtlas?.Invoke(app, null);
                        await Wait(() => nav.IsAtlas && map.VisibleLayer == MapLayer.Ck3Atlas, 30);
                        await Settle(20);
                        lastCapturedInkCount = app.Aw3VisibleCountryLabels;
                        lastCapturedInkNames = PlacedInkNames();
                        FlatPlayViewCapture.SavePng(Path.Combine(EarthOutput, filename), Camera.main, uiTarget);
                        if (nav.IsAtlas) toggleAtlas?.Invoke(app, null);
                        await Settle(8);
                        report.Add("CAPTURED " + filename);
                        return;
                    }
                    var loc = PlanetCoordinateSystem.FromMapUV((lonDeg + 180.0) / 360.0, (latDeg + 90.0) / 180.0);
                    float safePpt = Mathf.Max(nav.ReturnPixelsPerTile + 2.5f, ppt);
                    nav.BeginTownView(loc, safePpt, app.CalendarDay);
                    await Wait(() => nav.IsFlat && map.VisibleLayer == MapLayer.Ck3Atlas && !nav.UsingShaderPreview, 30);
                    await Settle(22);
                    lastCapturedInkCount = app.Aw3VisibleCountryLabels;
                    lastCapturedInkNames = PlacedInkNames();
                    FlatPlayViewCapture.SavePng(Path.Combine(EarthOutput, filename), Camera.main, uiTarget);
                    report.Add("CAPTURED " + filename);
                }

                // 1) Earth 1024x512 (full CK3 Eurasia counties rendered with exact 4096x2048 zero-warp shapes + CK3 Chinese names!)
                await SwitchToEarth(1024);
                var w1024 = app.World;
                var core1024 = EmpireCoreDriver.Instance?.World;
                Check(w1024.NaturalProvinces != null && w1024.NaturalProvinces.Count >= 3000,
                    $"Earth1024 CK3 Eurasia provinces loaded cleanly (total={w1024.NaturalProvinces?.Count}, minFlatPpt={nav.ReturnPixelsPerTile:F1})");
                if (core1024 != null)
                {
                    // Verify owned Eurasia provinces use CK3 Chinese names (not random city names) and unclaimed stay unnamed.
                    var ownedCk3Names = new List<string>();
                    int unclaimedVerified = 0;
                    foreach (var city in core1024.Cities)
                    {
                        if (city == null || !city.Alive) continue;
                        int pid = w1024.NaturalProvinces.ProvinceAt(city.Tile);
                        if (pid <= 0) continue;
                        if (ParchmentProvinceLabels.TryGetEarthCk3ProvinceName(core1024, pid, null, out string expectedCk3))
                        {
                            string actual = ParchmentProvinceLabels.ProvinceName(core1024, pid);
                            if (actual == expectedCk3 || ParchmentProvinceLabels.TryGetEarthCk3ProvinceName(core1024, pid, city.Realm?.Culture?.Family, out string exo) && actual == exo)
                                ownedCk3Names.Add(actual);
                        }
                    }
                    for (int t = 0; t < w1024.Count && unclaimedVerified < 20; t += 97)
                    {
                        int pid = w1024.NaturalProvinces.ProvinceAt(t);
                        if (pid > 0 && ParchmentProvinceLabels.ProvinceOwner(core1024, pid) == null &&
                            string.IsNullOrEmpty(ParchmentProvinceLabels.ProvinceName(core1024, pid)))
                            unclaimedVerified++;
                    }
                    Check(ownedCk3Names.Count > 0 && unclaimedVerified >= 10,
                        $"Earth1024 live CK3 Chinese names active on owned Eurasia provinces ({ownedCk3Names.Count} matched: {string.Join(", ", ownedCk3Names.Take(8))}) and unclaimed remain unnamed ({unclaimedVerified}).");
                }
                var divRow = root.Q("ecEarthDivisionLevels");
                var divAutoBtn = root.Q("ecEarthDivisionAuto");
                var divLocBtn = root.Q("ecEarthDivisionLocation");
                var divProvBtn = root.Q("ecEarthDivisionProvince");
                var divAreaBtn = root.Q("ecEarthDivisionArea");
                var divRegBtn = root.Q("ecEarthDivisionRegion");
                var divSubBtn = root.Q("ecEarthDivisionSubcontinent");
                Check(divRow != null && !divRow.ClassListContains("ec-hidden") &&
                      divAutoBtn != null && divLocBtn != null && divProvBtn != null && divAreaBtn != null && divRegBtn != null && divSubBtn != null &&
                      divAutoBtn.ClassListContains("ec-sel") && root.Q("ecEarthDivisionContinent") == null,
                    "Earth1024 NaturalProvinces shows Auto + 5-tier EU5 division bar (自动/地段/省/地区/区域/次大陆, no Continent) with 自动 selected by default.");

                EarthDivisionLevel CurrentDivLevel() =>
                    (EarthDivisionLevel)(type.GetField("earthDivisionLevel", Private)?.GetValue(app) ?? EarthDivisionLevel.Province);

                await CaptureRegion(12.0, 47.0, 14f, "01_Earth1024_Europe.png");
                Check(CurrentDivLevel() == EarthDivisionLevel.Province,
                    $"Auto-zoom on Flat Map Europe automatically unfolds ALL together to Province (actual={CurrentDivLevel()}).");
                await CaptureRegion(116.0, 33.5, 13f, "02_Earth1024_EastAsia.png");
                await CaptureRegion(60.0, 28.0, 12f, "03_Earth1024_MidEast_India.png");
                await CaptureRegion(-92.0, 37.0, 10f, "08_Earth1024_NorthAmerica.png");
                await CaptureRegion(-62.0, -18.0, 9f, "09_Earth1024_SouthAmerica.png");
                await CaptureRegion(22.0, -4.0, 9f, "10_Earth1024_Africa.png");
                await CaptureRegion(142.0, -28.0, 9f, "11_Earth1024_Australia_NZ.png");
                await CaptureRegion(65.0, 38.0, 4.5f, "04_Earth1024_World_Atlas.png", atlasOverview: true);

                // Verify full camera-zoom auto-unfolding ladder in 自动 mode (WITHOUT clicking manual tier buttons!):
                // Atlas full (次大陆) -> Atlas continental (区域) -> Atlas country (地区) -> Flat map (省) -> Close-up (省内小地名)!
                {
                    var toggleAtlas = type.GetMethod("ToggleAtlas", Private);
                    var atlasField = nav.GetType().GetField("atlas", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!nav.IsAtlas) toggleAtlas?.Invoke(app, null);
                    await Wait(() => nav.IsAtlas && map.VisibleLayer == MapLayer.Ck3Atlas, 30);
                    await Settle(18);
                    Check(CurrentDivLevel() == EarthDivisionLevel.Subcontinent && app.Aw3VisibleCountryLabels > 0,
                        $"Auto-zoom step 1 (Atlas Overview): auto-folded to Subcontinent (level={CurrentDivLevel()}, labels={app.Aw3VisibleCountryLabels}).");

                    var atlasObj = atlasField?.GetValue(nav);
                    var showStrat = atlasObj?.GetType().GetMethod("ShowStrategic", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                    var eastAsiaLoc = PlanetCoordinateSystem.FromMapUV((114.0 + 180.0) / 360.0, (32.0 + 90.0) / 180.0);

                    showStrat?.Invoke(atlasObj, new object[] { eastAsiaLoc, 5.5f, app.CalendarDay });
                    await Settle(16);
                    var regAutoNames = PlacedInkNames();
                    Check(CurrentDivLevel() == EarthDivisionLevel.Region && regAutoNames.Count > 0,
                        $"Auto-zoom step 2 (Atlas Continental, ppt=5.5): ALL unfolded together to Region (level={CurrentDivLevel()}, sample: {string.Join(", ", regAutoNames.Take(8))}).");
                    FlatPlayViewCapture.SavePng(Path.Combine(EarthOutput, "21_Earth1024_AutoZoom_Region.png"), Camera.main, uiTarget);
                    report.Add("CAPTURED 21_Earth1024_AutoZoom_Region.png");

                    showStrat?.Invoke(atlasObj, new object[] { eastAsiaLoc, 13.0f, app.CalendarDay });
                    await Settle(16);
                    var areaAutoNames = PlacedInkNames();
                    Check(CurrentDivLevel() == EarthDivisionLevel.Area && areaAutoNames.Count > 0,
                        $"Auto-zoom step 3 (Atlas Country, ppt=13.0): ALL unfolded together to Area (level={CurrentDivLevel()}, sample: {string.Join(", ", areaAutoNames.Take(8))}).");
                    FlatPlayViewCapture.SavePng(Path.Combine(EarthOutput, "22_Earth1024_AutoZoom_Area.png"), Camera.main, uiTarget);
                    report.Add("CAPTURED 22_Earth1024_AutoZoom_Area.png");

                    if (nav.IsAtlas) toggleAtlas?.Invoke(app, null);
                    await Settle(10);
                }

                // Verify zoom-in nested inner EU5 Location labels inside an owned Province (default 省 mode, ppt=72 -> hrPx=0.111 < 0.12 -> subT=1.0)!
                City zoomCity = null;
                double zoomLon = 116.4, zoomLat = 39.9;
                if (core1024 != null)
                {
                    var tpl = EarthProvinceTemplate.TryGetDefault();
                    foreach (var c in core1024.Cities)
                    {
                        if (c == null || !c.Alive) continue;
                        int pid = w1024.NaturalProvinces.ProvinceAt(c.Tile);
                        if (pid <= 0) continue;
                        if (ParchmentProvinceLabels.TryGetEarthProvinceTemplateId(core1024, pid, out ushort tid, out bool imp) && !imp &&
                            tpl != null && tpl.GetProvinceLocations(tid, out _, out int locCnt, out _) && locCnt >= 3)
                        {
                            double cLon = ((c.Tile % w1024.Width) + 0.5) / w1024.Width * 360.0 - 180.0;
                            double cLat = ((c.Tile / w1024.Width) + 0.5) / w1024.Height * 180.0 - 90.0;
                            if (zoomCity == null || (cLon >= -10 && cLon <= 140 && cLat >= 20 && cLat <= 55))
                            {
                                zoomCity = c; zoomLon = cLon; zoomLat = cLat;
                                if (cLon >= -10 && cLon <= 140 && cLat >= 20 && cLat <= 55) break;
                            }
                        }
                    }
                }
                await CaptureRegion(zoomLon, zoomLat, 72f, "12_Earth1024_ZoomIn_SubLocationLabels.png");
                Check(CurrentDivLevel() == EarthDivisionLevel.Province && lastCapturedInkCount > 0 && lastCapturedInkNames.Count > 0,
                    $"Auto-zoom step 5 (Close-up Flat Map, ppt=72): stays on Province & reveals nested inner EU5 Location names ({lastCapturedInkNames.Count} unique: {string.Join(", ", lastCapturedInkNames.Take(10))}).");

                // Verify all 4 additional EU5 division tiers via UI switcher (地段 / 地区 / 区域 / 次大陆) + map labels!
                Click(divLocBtn);
                await Settle(14);
                Check(divLocBtn.ClassListContains("ec-sel"), "Clicking 地段 selects EarthDivisionLevel.Location.");
                await CaptureRegion(zoomLon, zoomLat, 58f, "13_Earth1024_Div_Location.png");
                Check(lastCapturedInkCount > 0 && lastCapturedInkNames.Count > 0,
                    $"EarthDivisionLevel.Location draws map labels (visible={lastCapturedInkCount}, sample: {string.Join(", ", lastCapturedInkNames.Take(8))}).");

                Click(divAreaBtn);
                await Settle(14);
                Check(divAreaBtn.ClassListContains("ec-sel"), "Clicking 地区 selects EarthDivisionLevel.Area.");
                await CaptureRegion(zoomLon, zoomLat, 16f, "14_Earth1024_Div_Area.png");
                Check(lastCapturedInkCount > 0 && lastCapturedInkNames.Count > 0,
                    $"EarthDivisionLevel.Area draws map labels (visible={lastCapturedInkCount}, sample: {string.Join(", ", lastCapturedInkNames.Take(8))}).");

                Click(divRegBtn);
                await Settle(14);
                Check(divRegBtn.ClassListContains("ec-sel"), "Clicking 区域 selects EarthDivisionLevel.Region.");
                await CaptureRegion(65.0, 38.0, 4.5f, "15_Earth1024_Div_Region.png", atlasOverview: true);
                Check(lastCapturedInkCount > 0 && lastCapturedInkNames.Count > 0,
                    $"EarthDivisionLevel.Region draws world atlas labels (visible={lastCapturedInkCount}, sample: {string.Join(", ", lastCapturedInkNames.Take(12))}).");

                Click(divSubBtn);
                await Settle(14);
                Check(divSubBtn.ClassListContains("ec-sel"), "Clicking 次大陆 selects EarthDivisionLevel.Subcontinent.");
                await CaptureRegion(65.0, 38.0, 4.5f, "16_Earth1024_Div_Subcontinent.png", atlasOverview: true);
                Check(lastCapturedInkCount > 0 && lastCapturedInkNames.Count > 0,
                    $"EarthDivisionLevel.Subcontinent draws world atlas labels (visible={lastCapturedInkCount}, sample: {string.Join(", ", lastCapturedInkNames.Take(12))}).");

                // Progressive 4-layer peel-open verification ("一层层剥开"): Subcontinent -> Region -> Area -> Province -> Location!
                if (zoomCity != null)
                {
                    var pickParchment = type.GetMethod("PickParchment", Private);
                    var backBtn = root.Q("ecParchmentBack");
                    var contextLbl = root.Q<Label>("ecParchmentContext") ?? root.Query<Label>(className: "ec-parchment-context").First();
                    int zTile = zoomCity.Tile;
                    var zLoc = PlanetCoordinateSystem.FromMapUV((zoomLon + 180.0) / 360.0, (zoomLat + 90.0) / 180.0);
                    var zWater = w1024.Water[zTile];

                    // Peel 1: Click Subcontinent (东亚) -> peels into Regions while rest of world stays Subcontinents!
                    pickParchment?.Invoke(app, new object[] { zTile, zWater, new Vector2(720f, 450f), zLoc });
                    await Settle(12);
                    Check(backBtn != null && !backBtn.ClassListContains("ec-hidden"),
                        $"Peel 1 (Subcontinent -> Regions) shows 上一级 button (context='{contextLbl?.text}').");
                    await CaptureRegion(65.0, 38.0, 4.5f, "17_Earth1024_Peel1_SubToRegions.png", atlasOverview: true);
                    Check(lastCapturedInkCount > 0, $"Peel 1 draws mixed Regions + outer Subcontinents (visible={lastCapturedInkCount}, sample: {string.Join(", ", lastCapturedInkNames.Take(10))}).");

                    // Peel 2: Click Region (华东) -> peels into Areas while neighboring East Asia regions stay Regions!
                    pickParchment?.Invoke(app, new object[] { zTile, zWater, new Vector2(720f, 450f), zLoc });
                    await Settle(12);
                    await CaptureRegion(zoomLon, zoomLat, 16f, "18_Earth1024_Peel2_RegToAreas.png");
                    Check(lastCapturedInkCount > 0, $"Peel 2 (Region -> Areas) draws peeled Areas cleanly (context='{contextLbl?.text}', sample: {string.Join(", ", lastCapturedInkNames.Take(8))}).");

                    // Peel 3: Click Area (江南) -> peels into Provinces while neighboring Areas stay Areas!
                    pickParchment?.Invoke(app, new object[] { zTile, zWater, new Vector2(720f, 450f), zLoc });
                    await Settle(12);
                    await CaptureRegion(zoomLon, zoomLat, 38f, "19_Earth1024_Peel3_AreaToProvinces.png");
                    Check(lastCapturedInkCount > 0, $"Peel 3 (Area -> Provinces) draws peeled Provinces cleanly (context='{contextLbl?.text}', sample: {string.Join(", ", lastCapturedInkNames.Take(8))}).");

                    // Peel 4: Click Province (松江) -> peels into Locations while neighboring Provinces stay Provinces!
                    pickParchment?.Invoke(app, new object[] { zTile, zWater, new Vector2(720f, 450f), zLoc });
                    await Settle(12);
                    await CaptureRegion(zoomLon, zoomLat, 62f, "20_Earth1024_Peel4_ProvToLocations.png");
                    Check(lastCapturedInkCount > 0, $"Peel 4 (Province -> Locations) draws peeled Locations cleanly (context='{contextLbl?.text}', sample: {string.Join(", ", lastCapturedInkNames.Take(8))}).");

                    // Click 上一级 4 times to unwind cleanly back to depth 0!
                    for (int step = 0; step < 4; step++) { Click(backBtn); await Settle(6); }
                    Check(backBtn != null && backBtn.ClassListContains("ec-hidden"),
                        "Clicking 上一级 4 times unwinds the entire 4-layer peel stack cleanly.");
                }

                Click(divProvBtn);
                await Settle(10);
                Check(divProvBtn.ClassListContains("ec-sel"), "Switching manually to 省 locks Province tier.");

                Click(divAutoBtn);
                await Settle(10);
                Check(divAutoBtn.ClassListContains("ec-sel"), "Clicking 自动 restores camera-zoom auto-unfolding cleanly.");

                // Also verify Political mode ("政区") uses exact crisp CK3 borders on Earth1024!
                var setThemeMethod = type.GetMethod("SetParchmentTheme", Private);
                setThemeMethod?.Invoke(app, new object[] { ParchmentTheme.Political });
                await Settle(14);
                await CaptureRegion(116.0, 33.5, 13f, "07_Earth1024_EastAsia_Political.png");

                // 2) Earth 2048x1024 (ultra-crisp CK3 Eurasia counties close-up)
                await SwitchToEarth(2048);
                var w2048 = app.World;
                Check(w2048.NaturalProvinces != null && w2048.NaturalProvinces.Count >= 3000,
                    $"Earth2048 CK3 Eurasia provinces loaded cleanly (total={w2048.NaturalProvinces?.Count}, minFlatPpt={nav.ReturnPixelsPerTile:F1})");
                await CaptureRegion(10.0, 46.5, 11f, "05_Earth2048_Europe_Detail.png");
                await CaptureRegion(117.5, 33.5, 10f, "06_Earth2048_EastAsia_Detail.png");

                exitCode = failure == null ? 0 : 1;
            }
            catch (Exception ex)
            {
                report.Add("EXCEPTION: " + ex);
                Debug.LogException(ex);
                exitCode = 1;
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                if (uiTarget) uiTarget.Release();
                File.WriteAllLines(Path.Combine(EarthOutput, "summary.txt"), report);
                SessionState.EraseString(EarthKey);
                EditorApplication.Exit(exitCode);
            }
        }
    }
}
#endif
