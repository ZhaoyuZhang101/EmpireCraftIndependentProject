using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using EmpireCraft.UI;
using Orbis.Flat;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.EditorTools
{
    /// <summary>
    /// Unity 6000 D3D11 Play-mode validation & visual capture for AW3 Phase 0:
    ///   1) FZbeiwei (北魏楷书) SDF font loading + adaptive rotated country/city calligraphy labels;
    ///   2) Dual-layer hierarchical vassal political map (列国 / 宗主顶层合并附庸 + 敌国染赤 / 下钻诸侯 / 城市辖区);
    ///   3) Projection and visible territory ink on the globe and zoomed local surface;
    ///   4) Zero HUD legend/feed overlap & zero new Unity console errors.
    ///
    /// Command line:
    ///   Unity.exe -batchmode -force-d3d11 -projectPath &lt;p&gt;
    ///     -executeMethod EmpireCraft.EditorTools.AW3Phase0Validation.Run
    ///     -ecAw3Out ValidationOutput/AW3Phase0
    /// </summary>
    [InitializeOnLoad]
    public static class AW3Phase0Validation
    {
        const string Flag = "AW3Phase0Val.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static AW3Phase0Validation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecAw3Out") ?? Path.GetFullPath("ValidationOutput/AW3Phase0");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        static int stage, waitFrames, lastFrame = -1, failures, unityErrors;
        static double playStartedAt = -1;
        static double wildernessCheckedAfter;
        static readonly List<string> lines = new List<string>();
        static RenderTexture uiTarget;
        static bool hookInstalled;
        static Realm suzerainRealm;
        static Realm newIslandRealm;
        const string LabelsPref = "EmpireCraft.Map.TerritoryNames";
        static int originalLabelPref;
        static bool savedLabelPref;

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                unityErrors++;
                lines.Add("UNITY_ERR: " + condition);
            }
        }

        static void Check(bool ok, string message)
        {
            if (!ok) failures++;
            string line = (ok ? "PASS " : "FAIL ") + message;
            lines.Add(line);
            Debug.Log("[AW3Phase0Val] " + line);
        }

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!hookInstalled) { Application.logMessageReceived += OnLog; hookInstalled = true; }

            if (!EditorApplication.isPlaying) return;
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (playStartedAt < 0) playStartedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - playStartedAt > 480) { Finish(outDir, 3); return; }

            var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
            var map = app ? Get<FlatMapRenderer>(app, "map") : null;
            var nav = app ? Get<FlatScrollNavigator>(app, "navigation") : null;
            var cam = app ? Get<Camera>(app, "viewCamera") : null;
            var core = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;
            if (!app || app.World == null || app.Busy || !map || !nav || !cam || !map.InitialSurfaceReady) return;
            if (core == null || !ReferenceEquals(core.Map, app.World)) return;

            try
            {
                switch (stage)
                {
                    case 0:
                        SetupWorld(app, nav, core);
                        originalLabelPref = PlayerPrefs.GetInt(LabelsPref, -1);
                        savedLabelPref = true;
                        Check(app.Aw3MapLabelsEnabled == (originalLabelPref != 0), "Startup shows territory names by default and respects a saved choice");
                        if (!app.Aw3MapLabelsEnabled) app.ToggleAW3MapLabels();
                        FaceCapitalOnGlobe(app, nav, core);
                        FoundVisibleNeighbour(core, nav, cam, .32f, "岷国", 0xC94364, 180);
                        newIslandRealm = FoundVisibleNeighbour(core, nav, cam, .67f, "越国", 0x6452C0, 1);
                        Call(app, "ChooseLayer", MapLayer.Natural);
                        stage = 7; waitFrames = 5;
                        break;

                    case 7:
                        if (--waitFrames > 0 || map.VisibleLayer != MapLayer.Natural) return;
                        Check(app.Aw3VisibleCountryLabels == 0 && app.Aw3VisibleCityLabels == 0 &&
                              Get<VisualElement>(app, "hud").Q("ecTerritoryHover").ClassListContains("ec-hidden"),
                            "Natural observation shows neither political names nor territory tooltip");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "00_globe_natural.png"));
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.Standard);
                        stage = 1; waitFrames = 10;
                        break;

                    case 1:
                    {
                        if (--waitFrames > 0 || map.VisibleLayer != MapLayer.Nations || nav.UsingShaderPreview) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(BeiweiFont.Asset != null && BeiweiFont.Definition.HasValue,
                            $"FZbeiwei SDF calligraphy font loaded cleanly ('{BeiweiFont.Asset?.name}')");
                        Check(app.Aw3VisibleCountryLabels >= 4,
                            $"Globe renders adaptive FZbeiwei country labels (visible={app.Aw3VisibleCountryLabels})");
                        var legend = Get<VisualElement>(app, "hudLegend");
                        var feed = Get<VisualElement>(app, "hud")?.Q("ecFeed");
                        if (legend != null && feed != null)
                            Check(!legend.worldBound.Overlaps(feed.worldBound),
                                $"Legend with AW3 sub-mode bar stays disjoint from the feed (legendYMin={legend.worldBound.yMin:F1}, feedYMax={feed.worldBound.yMax:F1})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_globe_beiwei_standard.png"));
                        CheckTerritoryPixels(app, nav, cam, core, map);

                        // Switch to AW3 Dual-Layer Vassal root mode (宗主顶层)
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.VassalHierarchical, -1L);
                        stage = 2; waitFrames = 8;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(app.Aw3PoliticalMode == AW3PoliticalMapMode.VassalHierarchical && app.Aw3VassalFocusKey < 0L,
                            "AW3 dual vassal root mode active");
                        var h = AW3VassalMapResolver.BuildHierarchy(core, -1L);
                        Check(suzerainRealm != null && h.CanDrill(suzerainRealm.Key) && h.GetDirectChildren(suzerainRealm.Key).Count >= 2,
                            $"Suzerain '{suzerainRealm?.Name}' folds {h.GetDirectChildren(suzerainRealm?.Key ?? -1L).Count} direct vassals at root level");
                        var rootNames = Get<List<Label>>(app, "aw3CountryPool")
                            .Where(label => !label.ClassListContains("ec-hidden"))
                            .Select(label => string.Concat(System.Text.RegularExpressions.Regex.Replace(label.text, "<[^>]+>", "").Where(c => !char.IsWhiteSpace(c)))).ToList();
                        // The same realm can be displayed in its traditional small-seal spelling.
                        bool Shows(string name) => rootNames.Contains(name) || rootNames.Contains(TerritoryFonts.SealText(name));
                        Check(Shows(suzerainRealm.Name) && (Shows("岷国") || Shows("越国")) &&
                              !Shows("河西藩") && !Shows("荆南府"),
                            "Globe labels the suzerain and an independent neighbour and folds both vassals: " + string.Join(", ", rootNames));
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_globe_vassal_suzerain.png"));

                        // Drill down into the suzerain empire to reveal direct vassals
                        app.DrillActiveVassalSuzerain();
                        stage = 3; waitFrames = 8;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(app.Aw3VassalFocusKey == suzerainRealm.Key,
                            $"Drilled cleanly into suzerain '{suzerainRealm.Name}' (focusKey={app.Aw3VassalFocusKey})");
                        Check(app.Aw3VisibleCountryLabels >= 2,
                            $"Drill-down layer renders distinct labels for core & direct vassals (visible={app.Aw3VisibleCountryLabels})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_globe_vassal_drilldown.png"));

                        // Focus local surface on the suzerain's own name in CityDistricts mode. Hinterlands follow the
                        // terrain now, so a realm's name can sit well away from its capital.
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.CityDistricts);
                        Call(app, "UpdateAW3MapLabels");
                        var namePlan = Get<AW3MapLabelPlan>(app, "aw3LabelPlan");
                        var nameEntry = namePlan?.CountryLabels.FirstOrDefault(e => e.EntityKey == suzerainRealm.Key);
                        int nameTile = nameEntry == null ? suzerainRealm.Capital.Tile
                            : Mathf.Clamp((int)nameEntry.TileY, 0, core.Height - 1) * core.Width + ((int)nameEntry.TileX % core.Width + core.Width) % core.Width;
                        nav.Focus(nameTile, app.CalendarDay);
                        SnapZoom(nav);
                        stage = 4; waitFrames = 10;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(app.Aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts && app.Aw3VisibleCityLabels == 0 && app.Aw3VisibleCountryLabels >= 1,
                            $"Local surface civilization observation shows ONLY FZbeiwei country names (countries={app.Aw3VisibleCountryLabels}, cities={app.Aw3VisibleCityLabels})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_local_surface_cities_beiwei.png"));

                        // Ordinary towns stay flat maps in play; their detailed ground is what is checked here.
                        FlatCityMaps(false);
                        var town = UnityEngine.Object.FindFirstObjectByType<TownCivilizationDemo>();
                        var site = town?.GetType().GetProperty("DemonstrationSite", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(town);
                        if (site == null) throw new InvalidOperationException("No actual settlement to enter");
                        var point = (PlanetLocation)site.GetType().GetField("Location").GetValue(site);
                        nav.BeginTownView(point, 1450, app.CalendarDay);
                        stage = 12; waitFrames = 18;
                        break;
                    }

                    case 12:
                    {
                        if (--waitFrames > 0) return;
                        Call(app, "UpdateAW3MapLabels");
                        Call(app, "UpdateAW3Hover");
                        var surface = nav.SurfaceMaterial;
                        Check(nav.IsFlat && nav.TownViewActive && map.VisibleLayer == MapLayer.Nations &&
                            surface.GetFloat("_Natural") == 1 && surface.GetFloat("_Political") == 0,
                            "Detailed settlement draws natural ground while retaining the civilization layer");
                        Check(app.Aw3MapLabelsEnabled && app.Aw3VisibleCountryLabels == 0 && app.Aw3VisibleCityLabels == 0 &&
                            Get<VisualElement>(app, "hud").Q("ecTerritoryHover").ClassListContains("ec-hidden"),
                            "Detailed settlement hides Beiwei lettering and territory tooltip");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "07_city_natural_ground.png"));

                        FlatCityMaps(true);
                        // Switch to 3D Globe on Standard mode facing the suzerain hemisphere to verify multi-nation projection + back-face culling
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.Standard);
                        FaceCapitalOnGlobe(app, nav, core);
                        stage = 5; waitFrames = 10;
                        break;
                    }

                    case 5:
                    {
                        if (--waitFrames > 0) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(nav.IsGlobe && nav.SurfaceMaterial.GetFloat("_Political") == 1 &&
                            app.Aw3VisibleCountryLabels >= 2 && app.Aw3VisibleCountryLabels < 15,
                            $"3D Globe projects FZbeiwei labels with back-face culling (visible={app.Aw3VisibleCountryLabels})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_globe_beiwei_labels.png"));
                        // 铭牌字体 window (TerritoryFonts): opens from the legend's 字体 button.
                        Click(Get<VisualElement>(app, "hud").Q("ecTerritoryFonts"));
                        stage = 13; waitFrames = 10;
                        break;
                    }

                    case 13:
                    {
                        if (--waitFrames > 0) return;
                        Check(Get<string>(app, "hudWindowKey") == "fonts", "The 字体 button opens the territory font window");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "08_fonts_window.png"));
                        lines.Add("[fonts] choice=" + TerritoryFonts.Choice + " resolved=" + (TerritoryFonts.Resolved() ?? "game") +
                                  " traditional=" + string.Join(",", TerritoryFonts.Traditional().Select(t => t.name + ":" + t.style)) +
                                  " seal=" + TerritoryFonts.Seal.HasValue + " sealText=" + TerritoryFonts.SealText("大秦晋"));
                        Click(Get<VisualElement>(app, "hud").Q("ecTerritoryFonts"));
                        var hud = Get<VisualElement>(app, "hud");
                        Click(hud.Q("ecTerritoryNames"));
                        Check(!app.Aw3MapLabelsEnabled && app.Aw3VisibleCountryLabels == 0 && app.Aw3VisibleCityLabels == 0 &&
                              PlayerPrefs.GetInt(LabelsPref, -1) == 0 && map.VisibleLayer == MapLayer.Nations,
                            "Clicking the label switch hides lettering immediately and preserves territory shading");
                        Check(HoverTerritory(app, core, nav), "A real viewport pointer over an owned tile shows its country's name");
                        stage = 6; waitFrames = 4;
                        break;
                    }
                    case 6:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_globe_hover.png"));
                        Call(app, "ChooseLayer", MapLayer.Height);
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.Standard);
                        Click(Get<VisualElement>(app, "hud").Q("ecTerritoryStandard"));
                        Check(Get<DropdownField>(app, "layerField").index == (int)MapLayer.Height && !app.Aw3MapLabelsEnabled,
                            "Clicking the selected political mode restores the previous terrain layer with names still off");
                        Click(Get<VisualElement>(app, "hud").Q("ecTerritoryNames"));
                        Call(app, "ChooseLayer", MapLayer.Natural);
                        stage = 8; waitFrames = 4;
                        break;
                    }
                    case 8:
                    {
                        if (--waitFrames > 0 || map.VisibleLayer != MapLayer.Natural) return;
                        Check(app.Aw3MapLabelsEnabled && app.Aw3VisibleCountryLabels == 0 && app.Aw3VisibleCityLabels == 0,
                            "Returning to natural terrain hides the enabled political labels");
                        int seat = newIslandRealm.Capital.Tile;
                        nav.Recenter(PlanetCoordinateSystem.FromMapUV((seat % core.Width + .5) / core.Width,
                            (seat / core.Width + .5) / core.Height), app.CalendarDay);
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.Standard);
                        stage = 9; waitFrames = 5;
                        break;
                    }
                    case 9:
                    {
                        if (--waitFrames > 0 || map.VisibleLayer != MapLayer.Nations) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(Get<List<Label>>(app, "aw3CountryPool").Any(label => !label.ClassListContains("ec-hidden") &&
                            string.Concat(System.Text.RegularExpressions.Regex.Replace(label.text, "<[^>]+>", "").Where(c => !char.IsWhiteSpace(c))) == newIslandRealm.Name),
                            "A newly founded, one-tile realm can be identified on the political globe");
                        WildernessSystem.EnsureBuilt();
                        wildernessCheckedAfter = EditorApplication.timeSinceStartup + .55;
                        stage = 10;
                        break;
                    }
                    case 10:
                    {
                        if (EditorApplication.timeSinceStartup < wildernessCheckedAfter) return;
                        int claimed = 0, matched = 0, neutral = 0, neutralClear = 0;
                        Call(app, "SyncCoreTerritory");
                        var territoryPixels = Get<Texture2D>(app, "coreOwners").GetPixels32();
                        foreach (var region in WildernessSystem.Regions)
                        foreach (int t in region.Zones)
                        {
                            if (core.TileCity[t] >= 0 || core.Map.Water[t] != WaterKind.Land) continue;
                            var owner = WildernessSystem.OwnerOf(core.CellAt(t));
                            var ink = territoryPixels[t];
                            if (owner == null || !owner.Alive || owner.IsWild)
                            {
                                neutral++;
                                if (ink.a == 0) neutralClear++;
                                continue;
                            }
                            claimed++;
                            if (ink.a != 0 && ink.r == (byte)(owner.Color >> 16) &&
                                ink.g == (byte)(owner.Color >> 8) && ink.b == (byte)owner.Color) matched++;
                        }
                        Check(claimed > 0 && matched == claimed && neutralClear == neutral,
                            $"Territory agrees with the wilderness system (claimed {matched}/{claimed}, neutral {neutralClear}/{neutral})");
                        Check(unityErrors == 0, "Zero new Unity console errors (" + unityErrors + ")");
                        Finish(outDir, failures == 0 ? 0 : 1);
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                lines.Add("EXCEPTION: " + e);
                failures++;
                Finish(outDir, 2);
            }
        }

        static void SetupWorld(FlatWorldApp app, FlatScrollNavigator nav, EmpireWorld core)
        {
            lines.Clear();
            failures = 0;
            unityErrors = 0;
            lines.Add($"ENV Unity={Application.unityVersion} GPU={SystemInfo.graphicsDeviceName} API={SystemInfo.graphicsDeviceType}");

            Set(app, "paused", true);
            Call(app, "ResetHudLayout", false);
            Call(app, "ApplyHudTheme", 0);

            // Expand realms into bold continental empires so Atlas, Globe, and Vassal layers read clearly!
            var live = core.LiveRealms.Where(r => r.Alive && r.Capital != null)
                .OrderByDescending(r => r.Cities.Sum(c => c.Tiles.Count))
                .ToList();
            for (int i = 0; i < Math.Min(18, live.Count); i++)
                ExpandCity(core, live[i].Capital, i < 6 ? 260 : 150);

            suzerainRealm = live[0];
            suzerainRealm.Name = "大晋";
            suzerainRealm.Color = 0x3A8A4Eu;
            if (suzerainRealm.Capital != null) suzerainRealm.Capital.Name = "洛阳";

            // Found 2 additional cities inside 大晋 so CityDistricts mode showcases multi-city boundaries
            var seatTile = suzerainRealm.Capital.Tile;
            var extraNames = new[] { "长安", "江陵" };
            int placed = 0;
            for (int t = 0; t < core.TileCity.Length && placed < extraNames.Length; t++)
            {
                if (core.TileCity[t] >= 0 || !core.Settleable(t)) continue;
                float d = core.Distance(seatTile, t);
                if (d < 10f || d > 26f) continue;
                var extra = WorldOps.FoundCity(core, t, suzerainRealm, extraNames[placed++]);
                ExpandCity(core, extra, 120);
            }

            var near = live.Skip(1)
                .Where(r => r.Cities.Sum(c => c.Tiles.Count) >= 80)
                .OrderBy(r => core.Distance(suzerainRealm.Capital.Tile, r.Capital.Tile))
                .ToList();
            if (near.Count < 3)
                near = live.Skip(1).OrderBy(r => core.Distance(suzerainRealm.Capital.Tile, r.Capital.Tile)).ToList();

            var vassalA = near.Count > 0 ? near[0] : null;
            var vassalB = near.Count > 1 ? near[1] : null;
            var rival = near.Count > 2 ? near[2] : null;
            if (vassalA != null) { vassalA.Name = "河西藩"; vassalA.Color = 0xD4A84Au; ExpandCity(core, vassalA.Capital, 220); }
            if (vassalB != null) { vassalB.Name = "荆南府"; vassalB.Color = 0x4E8CA6u; ExpandCity(core, vassalB.Capital, 220); }
            if (rival != null) { rival.Name = "北燕"; rival.Color = 0x8A528Eu; ExpandCity(core, rival.Capital, 260); }

            // Register live Empire linking suzerainRealm -> vassalA, vassalB
            var emp = core.Empires.NewObject();
            emp.CoreKingdom = suzerainRealm;
            emp.data.name = "大晋帝国";
            emp.kingdoms_list.Add(suzerainRealm);
            if (vassalA != null) emp.kingdoms_list.Add(vassalA);
            if (vassalB != null) emp.kingdoms_list.Add(vassalB);
            if (rival != null) core.StartWar(suzerainRealm, rival, WarKinds.Normal);

            Set(app, "activeRealm", suzerainRealm);
            core.TerritoryRevision++;

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "AW3Phase0Val UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
        }

        static void FaceCapitalOnGlobe(FlatWorldApp app, FlatScrollNavigator nav, EmpireWorld core)
        {
            nav.GoGlobe(app.CalendarDay);
            // Recenter cancels an in-flight zoom. Finish the actual globe transition first.
            SnapZoom(nav);
            int tile = suzerainRealm.Capital.Tile;
            nav.Recenter(PlanetCoordinateSystem.FromMapUV((tile % core.Width + 0.5) / core.Width,
                (tile / core.Width + 0.5) / core.Height), app.CalendarDay);
        }

        // Exercise independent states on the visible hemisphere, even when the generated
        // neighbours closest to our capital have both become its vassals.
        static Realm FoundVisibleNeighbour(EmpireWorld core, FlatScrollNavigator nav, Camera cam, float x, string name, uint color, int size)
        {
            var occupied = new List<Vector2>();
            foreach (var realm in core.LiveRealms)
                if (realm.Capital != null && Project(core, nav, realm.Capital.Tile, out var pos)) occupied.Add(pos);
            Rect rect = cam.pixelRect;
            Vector2 goal = rect.min + Vector2.Scale(rect.size, new Vector2(x, .6f));
            int best = -1;
            float bestScore = float.PositiveInfinity;
            for (int tile = 0; tile < core.TileCity.Length; tile++)
            {
                if (core.TileCity[tile] >= 0 || !core.Settleable(tile) || !Project(core, nav, tile, out var point) || !rect.Contains(point)) continue;
                float spacing = occupied.Min(p => Vector2.Distance(p, point)) / rect.height;
                float score = Vector2.Distance(goal, point) / rect.height + 4f * Mathf.Max(0, .18f - spacing);
                if (score >= bestScore) continue;
                best = tile; bestScore = score;
            }
            if (best < 0) throw new InvalidOperationException("No visible land for " + name);
            var clan = WorldOps.NewClan(core, name);
            var ruler = WorldOps.Birth(core, name, Sex.Female, clan, null, null, null, 31);
            var neighbour = WorldOps.FoundRealmAt(core, name, color, best, name + "京", ruler);
            ExpandCity(core, neighbour.Capital, size);
            return neighbour;
        }

        static bool Project(EmpireWorld core, FlatScrollNavigator nav, int tile, out Vector2 screen)
        {
            return nav.TryProjectLocationToScreen(PlanetCoordinateSystem.FromMapUV(
                (tile % core.Width + .5) / core.Width, (tile / core.Width + .5) / core.Height), out screen);
        }

        // Toggle just the surveyed ownership texture for a second render of the same
        // frame. Terrain, sun, camera, UI-free readback and the selected layer are identical.
        static void CheckTerritoryPixels(FlatWorldApp app, FlatScrollNavigator nav, Camera cam, EmpireWorld core, FlatMapRenderer map)
        {
            var owners = Get<Texture2D>(app, "coreOwners");
            var draw = Get<MeshRenderer>(nav, "terrain").sharedMaterial;
            Check(draw.GetTexture("_OwnerTex") == owners && map.VisibleLayer == MapLayer.Nations,
                $"Globe draws the live owners on {draw.shader.name}, political={draw.GetFloat("_Political")}");
            var original = owners.GetPixels32();
            Color32[] ink, control, swapped;
            var screenPixels = new int[original.Length];
            try
            {
                ink = CapturePixels(app, cam, nav, () =>
                {
                    // Project using the same 1440x900 target and lens used for readback.
                    for (int tile = 0; tile < screenPixels.Length; tile++)
                    {
                        screenPixels[tile] = -1;
                        if (!Project(core, nav, tile, out var pos)) continue;
                        int x = Mathf.FloorToInt(pos.x), y = Mathf.FloorToInt(pos.y);
                        if ((uint)x < Width && (uint)y < Height) screenPixels[tile] = y * Width + x;
                    }
                });
                var testPalette = new Color32[original.Length];
                owners.SetPixels32(testPalette);
                owners.Apply(false);
                control = CapturePixels(app, cam, nav);
                for (int i = 0; i < original.Length; i++)
                {
                    var p = original[i];
                    testPalette[i] = new Color32(p.b, p.g, p.r, p.a);
                }
                owners.SetPixels32(testPalette);
                owners.Apply(false);
                swapped = CapturePixels(app, cam, nav);
            }
            finally { owners.SetPixels32(original); owners.Apply(false); }

            var deltas = new Dictionary<int, List<int>>();
            var hueResponse = new Dictionary<int, List<int>>();
            for (int tile = 0; tile < original.Length; tile++)
            {
                var owner = core.RealmAt(tile);
                if (owner == null && core.Map.Water[tile] == WaterKind.Land && WildernessSystem.Regions.Count > 0)
                    owner = WildernessSystem.OwnerOf(core.CellAt(tile));
                int id = owner?.Id ?? (core.Map.Water[tile] == WaterKind.Land ? -1 : -2);
                if (id >= 0 && core.Map.Water[tile] != WaterKind.Land) continue;
                int pixel = screenPixels[tile];
                if (pixel < 0) continue;
                bool interior = true;
                for (int d = 0; d < 4; d++)
                {
                    int n = core.Map.Neighbor(tile, d);
                    if (n < 0 || original[n].a != original[tile].a) { interior = false; break; }
                }
                if (!interior) continue;
                var a = ink[pixel]; var b = control[pixel];
                int diff = Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)));
                if (!deltas.TryGetValue(id, out var list)) deltas.Add(id, list = new List<int>());
                list.Add(diff);
                int redBlue = original[tile].r - original[tile].b;
                if (id >= 0 && Math.Abs(redBlue) >= 40)
                {
                    var alt = swapped[pixel];
                    if (!hueResponse.TryGetValue(id, out var hues)) hueResponse.Add(id, hues = new List<int>());
                    hues.Add(Math.Sign(redBlue) * (a.r - a.b - alt.r + alt.b));
                }
            }
            int legible = 0;
            foreach (var pair in deltas)
            {
                pair.Value.Sort();
                int n = pair.Value.Count, median = pair.Value[n / 2], p95 = pair.Value[(n - 1) * 95 / 100];
                if (pair.Key >= 0 && n >= 8 && median >= 32) legible++;
                lines.Add($"Pixel sample {(pair.Key >= 0 ? core.Realms[pair.Key].Name : pair.Key == -1 ? "unclaimed" : "water")}: n={n} median={median} p95={p95}");
            }
            Check(legible >= 2, $"At least two distinct realms have clearly visible interior ink (median >= 32/255, realms={legible})");
            int paletteMatches = 0;
            foreach (var sample in hueResponse.Values)
            {
                sample.Sort();
                if (sample.Count >= 8 && sample[sample.Count / 2] >= 24) paletteMatches++;
            }
            Check(paletteMatches >= 2, $"Rendered hue follows the real realm palette ({paletteMatches} distinct territories)");
            foreach (int id in new[] { -1, -2 })
                Check(deltas.TryGetValue(id, out var list) && list.Count >= 8 && list[(list.Count - 1) * 95 / 100] <= 3,
                    id == -1 ? "Unclaimed land keeps its terrain colour" : "Open water keeps its water colour");
        }

        static void Click(VisualElement button)
        {
            Vector2 p = button.worldBound.center;
            using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, mousePosition = p, button = 0 });
            down.target = button;
            button.SendEvent(down);
            using var up = PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, mousePosition = p, button = 0 });
            up.target = button;
            button.SendEvent(up);
        }

        static bool HoverTerritory(FlatWorldApp app, EmpireWorld core, FlatScrollNavigator nav)
        {
            var viewport = Get<VisualElement>(app, "viewport");
            var ui = Get<VisualElement>(app, "root");
            var tip = Get<VisualElement>(app, "hud").Q("ecTerritoryHover");
            // Project tiles belonging to actual live realms. Ignore positions occluded by a window.
            foreach (var city in core.Cities)
            {
                if (!city.Alive || city.Realm == null || !city.Realm.Alive) continue;
                foreach (int tile in city.Tiles)
                {
                    var loc = PlanetCoordinateSystem.FromMapUV((tile % core.Width + 0.5) / core.Width,
                        (tile / core.Width + 0.5) / core.Height);
                    if (!nav.TryProjectLocationToScreen(loc, out Vector2 screen)) continue;
                    var point = ui.LocalToWorld(new Vector2(screen.x / Screen.width * ui.layout.width,
                        (1f - screen.y / Screen.height) * ui.layout.height));
                    if (ui.panel.Pick(point) != viewport || nav.Pick(screen) != tile) continue;
                    using var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = point });
                    move.target = viewport;
                    viewport.SendEvent(move);
                    Call(app, "UpdateAW3Hover");
                    return !tip.ClassListContains("ec-hidden") && tip.Q<Label>().text == city.Realm.Name;
                }
            }
            return false;
        }

        static void SnapZoom(FlatScrollNavigator nav)
        {
            var t = typeof(FlatScrollNavigator);
            float tz = (float)t.GetField("targetZoom", Private).GetValue(nav);
            t.GetField("zoom", Private).SetValue(nav, tz);
            t.GetField("zoomVelocity", Private)?.SetValue(nav, 0f);
            nav.Tick(0, 0);
        }

        static void ExpandCity(EmpireWorld core, City city, int targetTiles)
        {
            if (city == null || !city.Alive) return;
            var q = new Queue<int>();
            var seen = new HashSet<int>();
            foreach (int t in city.Tiles) { q.Enqueue(t); seen.Add(t); }
            while (q.Count > 0 && city.Tiles.Count < targetTiles)
            {
                int cur = q.Dequeue();
                for (int d = 0; d < 4 && city.Tiles.Count < targetTiles; d++)
                {
                    int nb = core.Map.Neighbor(cur, d);
                    if (nb < 0 || !seen.Add(nb)) continue;
                    if (!core.Claimable(nb) || core.TileCity[nb] >= 0) continue;
                    if (!WorldOps.CanClaim(core, city, nb)) continue;
                    WorldOps.ClaimTile(core, city, nb);
                    q.Enqueue(nb);
                }
            }
        }

        static Texture2D RenderWorld(FlatWorldApp app, Camera camera, FlatScrollNavigator nav, Action beforeRender = null)
        {
            var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = camera.targetTexture;
            Rect previousRect = camera.pixelRect;
            var active = RenderTexture.active;
            try
            {
                camera.targetTexture = rt;
                nav.SetViewport(new Rect(0, 0, Width, Height));
                nav.Tick(0, app.CalendarDay);
                nav.SyncMaterials();
                beforeRender?.Invoke();
                camera.Render();
                return ReadRT(rt);
            }
            finally
            {
                camera.targetTexture = previous;
                nav.SetViewport(previousRect);
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static Color32[] CapturePixels(FlatWorldApp app, Camera camera, FlatScrollNavigator nav, Action beforeRender = null)
        {
            var world = RenderWorld(app, camera, nav, beforeRender);
            try { return world.GetPixels32(); }
            finally { UnityEngine.Object.DestroyImmediate(world); }
        }

        static void CaptureComposite(FlatWorldApp app, Camera camera, FlatScrollNavigator nav, string path)
        {
            var active = RenderTexture.active;
            var world = RenderWorld(app, camera, nav);
            try
            {
                var ui = ReadRT(uiTarget);
                var a = world.GetPixels32();
                var b = ui.GetPixels32();
                for (int i = 0; i < a.Length; i++)
                {
                    int k = 255 - b[i].a;
                    a[i] = new Color32(
                        (byte)Math.Min(255, b[i].r + a[i].r * k / 255),
                        (byte)Math.Min(255, b[i].g + a[i].g * k / 255),
                        (byte)Math.Min(255, b[i].b + a[i].b * k / 255), 255);
                }
                world.SetPixels32(a);
                world.Apply();
                File.WriteAllBytes(path, world.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(world);
                UnityEngine.Object.DestroyImmediate(ui);
                Debug.Log("[AW3Phase0Val] Wrote " + path);
            }
            finally
            {
                RenderTexture.active = active;
            }
        }

        static Texture2D ReadRT(RenderTexture src)
        {
            RenderTexture.active = src;
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            return tex;
        }

        static T Get<T>(object o, string name) where T : class => o.GetType().GetField(name, Private)?.GetValue(o) as T;
        static void Set(object o, string name, object value) => o.GetType().GetField(name, Private)?.SetValue(o, value);
        static void Call(object o, string name, params object[] args)
        {
            var m = o.GetType().GetMethod(name, Private);
            if (m == null) throw new MissingMethodException(o.GetType().Name, name);
            m.Invoke(o, args);
        }

        static void FlatCityMaps(bool on) => typeof(TownCivilizationDemo)
            .GetField("FlatCityMaps", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).SetValue(null, on);

        static void Finish(string outDir, int code)
        {
            FlatCityMaps(true);
            if (savedLabelPref)
            {
                if (originalLabelPref < 0) PlayerPrefs.DeleteKey(LabelsPref);
                else PlayerPrefs.SetInt(LabelsPref, originalLabelPref);
            }
            EditorApplication.update -= Step;
            if (hookInstalled) { Application.logMessageReceived -= OnLog; hookInstalled = false; }
            SessionState.EraseString(Flag);
            lines.Add($"SUMMARY failures={failures} unityErrors={unityErrors}");
            lines.Add(code == 0 ? "RESULT: PASS" : $"RESULT: FAIL (code={code}, failures={failures})");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines, Encoding.UTF8);
            Debug.Log("[AW3Phase0Val] " + lines[lines.Count - 1]);
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }
}
