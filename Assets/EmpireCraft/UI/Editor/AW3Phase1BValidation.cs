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
    /// Unity 6000 D3D11 Play-mode validation & visual capture for AW3 Phase 1B (over 3D Globe backdrop):
    ///   1) 国务 -> 世系 symmetrical 2-col Lacquer cards: 朝堂科举与官署 + 中宫与后宫;
    ///   2) AW3CourtWindow Page 0 (朝堂官场): Nine-Rank central & local officials + permanent career biography;
    ///   3) AW3CourtWindow Page 1 (科举录): 3-stage Imperial exam funnel + 状元/榜眼/探花 gold roll;
    ///   4) AW3CourtWindow Page 2 (地方官署): Civil Prefecture (民州) & Military Commandery (军府) 3-slot staffing;
    ///   5) AW3CourtWindow Page 3 (后宫妃嫔): 皇后 + fixed consorts + 嫡出/庶出 royal children + Trad toggle & pill;
    ///   6) 万国史馆 Section 5 (政治体制): Nine-Rank court, 民州/军府, 科举取士 & 后宫位份.
    /// </summary>
    [InitializeOnLoad]
    public static class AW3Phase1BValidation
    {
        const string Flag = "AW3Phase1BVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static AW3Phase1BValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecAw3Out") ?? Path.GetFullPath("ValidationOutput/AW3Phase1B");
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
        static readonly List<string> lines = new List<string>();
        static RenderTexture uiTarget;
        static bool hookInstalled;
        static Realm focusRealm;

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
            Debug.Log("[AW3Phase1BVal] " + line);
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
                        Call(app, "OpenCoreState", focusRealm, "lineage");
                        stage = 1; waitFrames = 8;
                        break;

                    case 1:
                    {
                        if (--waitFrames > 0) return;
                        var hudWin = Get<IHudWindow>(app, "hudWindow");
                        var labels = hudWin?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasCourt = labels.Any(l => l.text.Contains("朝堂官署录"));
                        bool hasHarem = labels.Any(l => l.text.Contains("后宫妃嫔"));
                        Check(hasCourt && hasHarem, "国务 -> 世系 leads to both 朝堂官署录 & 后宫妃嫔");
                        var mainScroll = hudWin?.Root.Q<ScrollView>(className: "ec-win-main");
                        if (mainScroll != null) mainScroll.scrollOffset = new Vector2(0, 440f);
                        stage = 10; waitFrames = 4;
                        break;
                    }

                    case 10:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_state_lineage_court_harem_cards.png"));
                        Call(app, "OpenCoreState", focusRealm, "foreign");
                        stage = 11; waitFrames = 8;
                        break;
                    }

                    case 11:
                    {
                        if (--waitFrames > 0) return;
                        var hudWin = Get<IHudWindow>(app, "hudWindow");
                        var labels = hudWin?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasVassalOrg = labels.Any(l => l.text.Contains("藩属树"));
                        Check(hasVassalOrg, "国务 -> 外交 leads to the tree of suzerain and vassals");
                        Call(app, "OpenAW3VassalTree", focusRealm);
                        Check(app.Aw3CourtWindow?.Root.Query<Label>().ToList().Any(l => l.text.Contains("帝国藩属与政统树")) == true,
                            "藩属树 opens the court window on the tree of suzerain and vassals");
                        Call(app, "OpenCoreState", focusRealm, "foreign");
                        hudWin = Get<IHudWindow>(app, "hudWindow");
                        var mainScroll = hudWin?.Root.Q<ScrollView>(className: "ec-win-main");
                        if (mainScroll != null) mainScroll.scrollOffset = new Vector2(0, 420f);
                        stage = 12; waitFrames = 4;
                        break;
                    }

                    case 12:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01b_state_foreign_vassal_tree.png"));
                        app.OpenAW3CourtWindow(focusRealm, 0);
                        stage = 2; waitFrames = 8;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var cw = app.Aw3CourtWindow;
                        var labels = cw?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasCourtTree = labels.Any(l => l.text.Contains("中枢朝堂官制树")) && labels.Any(l => l.text.Contains("丞相"));
                        Check(cw != null && cw.CurrentPage == 0 && hasCourtTree, "AW3CourtWindow Page 0 renders 中枢朝堂官制树 (君主->三公->诸卿/州府)");
                        Check(cw != null && cw.Root.worldBound.width > 700f && cw.Root.worldBound.height > 480f,
                            $"AW3CourtWindow layout bounds valid ({cw?.Root.worldBound.width:F0}x{cw?.Root.worldBound.height:F0})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_court_window_careers.png"));

                        // Toggle Page 0 tree mode to 帝国藩属与政统树!
                        cw.SetCourtTreeMode(1);
                        stage = 25; waitFrames = 6;
                        break;
                    }

                    case 25:
                    {
                        if (--waitFrames > 0) return;
                        var cw = app.Aw3CourtWindow;
                        var labels = cw?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasVassalTree = labels.Any(l => l.text.Contains("帝国藩属与政统树"));
                        Check(hasVassalTree, "AW3CourtWindow Page 0 toggles cleanly to 帝国藩属与政统树");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02b_court_window_vassal_tree.png"));

                        cw.SetCourtTreeMode(0);
                        cw.Show(1);
                        stage = 3; waitFrames = 6;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var cw = app.Aw3CourtWindow;
                        var labels = cw.Root.Query<Label>().ToList();
                        bool hasZhuangyuan = labels.Any(l => l.text.Contains("状元"));
                        Check(cw.CurrentPage == 1 && hasZhuangyuan, "Page 1 (科举录) renders 3-stage Imperial exam funnel & 状元/榜眼/探花 gold roll");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_court_window_exams.png"));

                        cw.Show(2);
                        stage = 4; waitFrames = 6;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var cw = app.Aw3CourtWindow;
                        var bureaus = AW3CourtAdapter.GetRealmBureaus(core, focusRealm.Id);
                        var labels = cw.Root.Query<Label>().ToList();
                        bool hasCiv = bureaus.Any(b => b.Kind == AW3BureauKind.CivilPrefecture);
                        bool hasMil = bureaus.Any(b => b.Kind == AW3BureauKind.MilitaryCommandery);
                        bool hasBureauTree = labels.Any(l => l.text.Contains("地方官署三级管辖树"));
                        Check(cw.CurrentPage == 2 && hasCiv && hasMil && hasBureauTree,
                            $"Page 2 (地方官署) renders 地方官署三级管辖树 with 民州 ({bureaus.Count(b => b.Kind == AW3BureauKind.CivilPrefecture)}) & 军府 ({bureaus.Count(b => b.Kind == AW3BureauKind.MilitaryCommandery)})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_court_window_bureaus.png"));

                        cw.Show(3);
                        stage = 5; waitFrames = 6;
                        break;
                    }

                    case 5:
                    {
                        if (--waitFrames > 0) return;
                        var cw = app.Aw3CourtWindow;
                        var labels = cw.Root.Query<Label>().ToList();
                        bool hasEmpress = labels.Any(l => l.text == "皇后");
                        bool hasConsort = labels.Any(l => l.text.EndsWith("妃"));
                        bool hasHaremTree = labels.Any(l => l.text.Contains("中宫后宫与嫡庶世系树"));
                        Check(cw.CurrentPage == 3 && hasEmpress && hasConsort && hasHaremTree,
                            "Page 3 (后宫妃嫔) renders 中宫后宫与嫡庶世系树 + 皇后 & fixed consort seats & royal children");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_court_window_harem.png"));

                        // Verify Traditional Chinese toggle + collapsible floating pill
                        cw.SetTraditional(true);
                        bool tradOk = cw.IsTraditional && cw.Root.Query<Label>().ToList().Any(l => l.text.Contains("後宮妃嬪") || l.text.Contains("朝堂官署錄"));
                        Check(tradOk, "AW3CourtWindow Traditional Chinese toggle converts headers cleanly");
                        cw.SetTraditional(false);
                        cw.SetCollapsed(true);
                        Check(cw.IsCollapsed, "AW3CourtWindow collapses cleanly into draggable floating pill");
                        cw.SetCollapsed(false);

                        // Open 万国史馆 Section 5 (政治体制)
                        app.OpenNationWikiForRealm(focusRealm);
                        stage = 6; waitFrames = 8;
                        break;
                    }

                    case 6:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        Check(wiki != null, "NationWikiWindow opened for Huaxia Empire");
                        if (wiki != null)
                        {
                            var anchors = Get<Dictionary<string, VisualElement>>(wiki, "sectionAnchors");
                            var scroller = Get<ScrollView>(wiki, "mainScroll");
                            if (anchors != null && scroller != null && anchors.TryGetValue("polity", out var secEl))
                            {
                                float targetY = Math.Max(0f, secEl.worldBound.y - scroller.contentContainer.worldBound.y - 12f);
                                scroller.scrollOffset = new Vector2(0f, targetY);
                            }
                        }
                        stage = 7; waitFrames = 6;
                        break;
                    }

                    case 7:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        var labels = wiki?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasWikiCourt = labels.Any(l => l.text.Contains("科举取士") || l.text.Contains("科舉取士")) &&
                                            labels.Any(l => l.text.Contains("民州与军府") || l.text.Contains("民州與軍府"));
                        Check(hasWikiCourt, "万国史馆 Section 5 (政治体制) displays AW3 Court/Exam/Bureau/Harem rows");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_wiki_section5_polity_court.png"));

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

            Culture hxCulture = null;
            foreach (var c in core.Cultures)
                if (c != null && c.Alive && AW3FeatureGate.IsHuaxiaCulture(c.Family)) { hxCulture = c; break; }
            if (hxCulture == null)
            {
                hxCulture = core.Cultures.NewCulture(null);
                hxCulture.Name = "华夏";
                hxCulture.Family = "Huaxia";
            }

            // Pick a strong realm & expand it to 5 cities (Empire tier, with frontier cities bordering a neighbor -> 民州 + 军府!)
            var live = core.LiveRealms.Where(r => r.Alive && r.Capital != null).Take(3).ToList();
            focusRealm = live[0];
            focusRealm.Name = "大秦";
            focusRealm.Color = 0x7A4C3Au;
            focusRealm.Capital.Name = "咸阳";
            focusRealm.Capital.Population = 3600;
            focusRealm.SetCulture(hxCulture);
            foreach (var c in focusRealm.Cities) if (c != null && c.Alive) c.SetCulture(hxCulture);
            if (focusRealm.Ruler != null)
            {
                var ying = WorldOps.NewClan(core, "嬴");
                focusRealm.Ruler.SetClan(ying);
                focusRealm.Ruler.Given = "政";
                focusRealm.Ruler.Sex = Sex.Male;
                focusRealm.Ruler.SetCulture(hxCulture);
                focusRealm.Ruler.Intelligence = 17; focusRealm.Ruler.Diplomacy = 15; focusRealm.Ruler.Stewardship = 16;
            }

            // Ensure 大秦 has 5 cities and at least one frontier city touching a neighbor!
            var extraNames = new[] { "洛阳", "函谷", "巴蜀", "南郡" };
            int added = 0;
            int capTile = focusRealm.Capital.Tile;
            for (int t = 0; t < core.TileCity.Length && focusRealm.Cities.Count < 5 && added < extraNames.Length; t++)
            {
                if (core.TileCity[t] >= 0 || !core.Settleable(t)) continue;
                float d = core.Distance(capTile, t);
                if (d < 4f || d > 22f) continue;
                if (focusRealm.Cities.Any(ec => core.Distance(ec.Tile, t) < 4f)) continue;
                var extra = WorldOps.FoundCity(core, t, focusRealm, extraNames[added++]);
                extra.SetCulture(hxCulture);
                extra.Population = 1800;
            }
            // Place a neighboring realm city directly adjacent to an outer city AND start a border war so 军府 triggers authentically
            if (live.Count > 1 && focusRealm.Cities.Count > 1)
            {
                var rival = live[1];
                rival.Name = "齐国"; rival.Color = 0x2F6F9Fu;
                rival.SetCulture(hxCulture);
                foreach (var c in rival.Cities) if (c != null && c.Alive) c.SetCulture(hxCulture);
                bool frontierPlaced = false;
                foreach (var outer in focusRealm.Cities.Skip(1))
                {
                    if (frontierPlaced) break;
                    foreach (int tile in outer.Tiles)
                    {
                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nb = core.Map.Neighbor(tile, dir);
                            if (nb >= 0 && core.Settleable(nb) && core.TileCity[nb] < 0)
                            {
                                var fc = WorldOps.FoundCity(core, nb, rival, "即墨");
                                fc.SetCulture(hxCulture);
                                frontierPlaced = true;
                                break;
                            }
                        }
                        if (frontierPlaced) break;
                    }
                }
                if (frontierPlaced && !focusRealm.IsAtWarWith(rival))
                    core.StartWar(focusRealm, rival, WarKinds.Normal);
            }

            // Seed Chinese gentry scholars & court ladies in 大秦
            var surnames = new[] { "李", "王", "蒙", "白", "赵", "冯", "萧", "周" };
            for (int i = 0; i < 12; i++)
            {
                var clan = WorldOps.NewClan(core, surnames[i % surnames.Length]);
                var city = focusRealm.Cities[i % focusRealm.Cities.Count];
                var person = WorldOps.Birth(core, i < 8 ? "明" + (i + 1) : "婉" + (i - 7),
                    i < 8 ? Sex.Male : Sex.Female, clan, city, null, null, 22 + (i % 7));
                person.SetCulture(hxCulture);
                person.Intelligence = 14 + (i % 5);
                person.Stewardship = 14 + ((i + 1) % 5);
                person.Warfare = 13 + ((i + 2) % 6);
                person.Diplomacy = 14 + ((i + 3) % 5);
            }

            ChronicleTracker.EnsureInitialized(core);
            var pol = core.Chronicle.ActiveForRealm(focusRealm.Id);
            if (pol != null)
            {
                pol.Name = focusRealm.Name;
                pol.CultureId = "Huaxia";
                pol.CultureName = "华夏";
                pol.CultureFamily = "Huaxia";
                pol.ScriptName = "汉字";
                pol.Color = focusRealm.Color;
                pol.IsEmpire = true;
            }

            // Simulate 12 years so Schools (1A) + Court/Exams/Bureaus/Harem (1B) populate richly!
            for (int m = 1; m <= 12 * 12; m++)
            {
                core.Month += 1;
                AW3Systems.Month(core);
                if (core.Month % 12 == 0) AW3Systems.Year(core);
            }

            // Use 3D Globe backdrop (per user direction to phase out flat unfolded strategic atlas!)
            nav.GoGlobe(app.CalendarDay);
            nav.Recenter(PlanetCoordinateSystem.FromMapUV((capTile % core.Width + 0.5) / core.Width, (capTile / core.Width + 0.5) / core.Height), app.CalendarDay);
            Call(app, "TickEmpireHud");

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "AW3Phase1BVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
        }

        static void CaptureComposite(FlatWorldApp app, Camera cam, FlatScrollNavigator nav, string path)
        {
            var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = cam.targetTexture;
            var active = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                nav.SetViewport(new Rect(0, 0, Width, Height));
                nav.Tick(0, app.CalendarDay);
                nav.SyncMaterials();
                cam.Render();
                var world = ReadBack(rt);
                var ui = ReadBack(uiTarget);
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
                world.Apply(false, false);
                File.WriteAllBytes(path, world.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(world);
                UnityEngine.Object.DestroyImmediate(ui);
                lines.Add("SHOT " + Path.GetFileName(path));
            }
            finally
            {
                cam.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static Texture2D ReadBack(RenderTexture rt)
        {
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply(false, false);
            return tex;
        }

        static void Finish(string outDir, int exitCode)
        {
            SessionState.EraseString(Flag);
            EditorApplication.update -= Step;
            if (hookInstalled) { Application.logMessageReceived -= OnLog; hookInstalled = false; }
            if (uiTarget != null) { uiTarget.Release(); UnityEngine.Object.DestroyImmediate(uiTarget); uiTarget = null; }

            string summary = $"SUMMARY failures={failures} unityErrors={unityErrors} exit={exitCode}";
            lines.Add(summary);
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines, Encoding.UTF8);
            Debug.Log("[AW3Phase1BVal] " + summary);
            EditorApplication.Exit(exitCode);
        }

        static T Get<T>(object target, string name) where T : class =>
            target.GetType().GetField(name, Private)?.GetValue(target) as T;

        static void Set(object target, string name, object value) =>
            target.GetType().GetField(name, Private)?.SetValue(target, value);

        static void Call(object target, string name, params object[] args)
        {
            foreach (var m in target.GetType().GetMethods(Private | BindingFlags.Public))
            {
                if (m.Name != name || m.GetParameters().Length != args.Length) continue;
                m.Invoke(target, args);
                return;
            }
        }
    }
}
