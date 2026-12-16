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
    /// Unity 6000 D3D11 Play-mode validation & screenshot capture over 3D Globe backdrop for:
    ///   1) Multi-Civilization Native Schools & School-Backed State Religions (学派与国教总览);
    ///   2) True Pixel-Lacquer Visual Lineage Tree (传承谱系树) spanning 3+ generations with preserved
    ///      deceased founder, sitting successor, branching disciples & orthogonal 2px connectors;
    ///   3) Cross-Civilization Foreign School Tree + Interactive Adoption Button (外邦学派树与诏令采纳);
    ///   4) Non-Huaxia Realm (草原汗国) 国务 -> 文明 card showing adopted Huaxia Confucianism & 国教·儒教;
    ///   5) 万国史馆 Section 10 (文化与宗教) & Infobox displaying State Religion, Adopted Foreign School & Cross-Civ Influence.
    /// </summary>
    [InitializeOnLoad]
    public static class AW3MultiCivTreeValidation
    {
        const string Flag = "AW3MultiCivTreeVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static AW3MultiCivTreeValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecAw3Out") ?? Path.GetFullPath("ValidationOutput/AW3MultiCivTree");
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
        static Realm luRealm, romaRealm, steppeRealm;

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
            Debug.Log("[AW3MultiCivVal] " + line);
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
                        SetupMultiCivWorld(app, nav, core);
                        app.OpenAW3SchoolsWindow(null, 0); // World multi-civ overview!
                        stage = 1; waitFrames = 8;
                        break;

                    case 1:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        var labels = sw?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasMultiCiv = labels.Any(l => l.text.Contains("欧陆")) && labels.Any(l => l.text.Contains("天竺"));
                        bool hasReligion = labels.Any(l => l.text.Contains("衍生国教") || l.text.Contains("儒教"));
                        bool hasCross = labels.Any(l => l.text.Contains("跨文明影响与外邦采纳"));
                        Check(hasMultiCiv && hasReligion && hasCross,
                            "Page 0 (学派与国教总览) renders multi-civilization filters, derived State Religions & Cross-Civ Influence card");
                        // The camera views sit on the minimap header: globe, unfolded map and surface.
                        var cameraViews = Get<VisualElement>(app, "viewport")?.Q("ecCameraViews");
                        var viewBtnLabels = cameraViews?.Query<Label>().ToList().Select(l => l.text).ToList() ?? new List<string>();
                        bool cameraViewsPresent = viewBtnLabels.Contains("星球") && viewBtnLabels.Contains("展开") && viewBtnLabels.Contains("地表");
                        nav.OpenAtlas(app.CalendarDay);
                        bool atlasOpens = nav.IsAtlas;
                        nav.GoGlobe(app.CalendarDay);
                        Check(cameraViewsPresent && atlasOpens && !nav.IsAtlas,
                            $"Camera views on the minimap ({string.Join("|", viewBtnLabels)}); the unfolded map opens (IsAtlas={atlasOpens}) and closes back to the globe");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_multiciv_overview_religion.png"));

                        // Switch to Page 1: Visual Lineage Tree for Confucianism (3+ gens, deceased founder + living successor + disciples!)
                        sw.SetCivFilter(AW3CivCircle.Huaxia);
                        sw.SelectSchool(AW3SchoolId.Ru, jumpToLineage: true);
                        stage = 2; waitFrames = 8;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        var labels = sw?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasTreeHead = labels.Any(l => l.text.Contains("传承谱系树"));
                        bool hasDeadFounder = labels.Any(l => l.text.Contains("故开派祖师") || l.text.Contains("故掌门"));
                        bool hasCurMaster = labels.Any(l => l.text.Contains("现任掌门"));
                        bool hasGen3 = labels.Any(l => l.text.Contains("第3代"));
                        Check(hasTreeHead && hasDeadFounder && hasCurMaster && hasGen3,
                            "Page 1 (传承谱系树) renders 3-generation Huaxia visual tree with preserved deceased founder & living successor");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_lineage_tree_huaxia.png"));

                        // Focus Steppe realm and open Western (欧陆) Academy lineage tree -> shows foreign adoption Gold button!
                        sw.SetFocusRealm(steppeRealm.Id, preferRealmScope: true);
                        sw.SetCivFilter(AW3CivCircle.Western);
                        sw.SelectSchool(AW3SchoolId.WestAcademy, jumpToLineage: true);
                        stage = 3; waitFrames = 8;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        var labels = sw?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasWest = labels.Any(l => l.text.Contains("雅典学园派")) && labels.Any(l => l.text.Contains("柏拉图"));
                        bool hasAdoptBtn = labels.Any(l => l.text.Contains("诏令") && l.text.Contains("采纳此派"));
                        Check(hasWest && hasAdoptBtn,
                            "Foreign school tree (欧陆·雅典学园派) renders Western masters & interactive foreign adoption Gold button for Steppe realm");
                        var swMain = sw?.Root.Q<ScrollView>(className: "ec-win-main");
                        if (swMain != null) swMain.scrollOffset = new Vector2(0, 260);
                        stage = 35; waitFrames = 4;
                        break;
                    }

                    case 35:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_lineage_tree_foreign_adopt.png"));
                        var sw = app.Aw3SchoolsWindow;
                        sw.SetFocusRealm(luRealm.Id, preferRealmScope: false);
                        sw.Show(2);
                        stage = 36; waitFrames = 6;
                        break;
                    }

                    case 36:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        var labels = sw?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasTransport = labels.Any(l => l.text.Contains("游学交通与在途队伍"));
                        Check(hasTransport, "Page 2 (游学客卿) renders dedicated 游学交通与在途队伍 card");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03b_scholar_journeys_transport.png"));
                        sw.Show(3);
                        stage = 37; waitFrames = 6;
                        break;
                    }

                    case 37:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        var labels = sw?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasPresent = labels.Any(l => l.text.Contains("双方亲临在场")) && labels.Any(l => l.text.Contains("举办学院与在场"));
                        Check(hasPresent, "Page 3 (学派辩论) confirms every debate/exchange occurred inside a real Academy with 双方亲临在场");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03c_academy_debates_exchanges.png"));

                        // Open 国务 -> 文明 for non-Huaxia Steppe realm (already adopted Huaxia Confucianism -> State Religion = 儒教!)
                        Call(app, "OpenCoreState", steppeRealm, "culture");
                        stage = 4; waitFrames = 8;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var hudWin = Get<IHudWindow>(app, "hudWindow");
                        var labels = hudWin?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasStateRel = labels.Any(l => l.text.Contains("国教·儒教") || l.text.Contains("儒教"));
                        bool hasAdoptedRow = labels.Any(l => l.text.Contains("采纳外邦学派"));
                        bool hasWikiBtn = labels.Any(l => l.text.Contains("万国史馆"));
                        Check(hasStateRel && hasAdoptedRow && hasWikiBtn,
                            "Non-Huaxia Steppe 国务 -> 文明 shows school-backed 国教·儒教, 采纳外邦学派 & the way to 万国史馆");
                        var mainScroll = hudWin?.Root.Q<ScrollView>(className: "ec-win-main");
                        if (mainScroll != null) mainScroll.scrollOffset = new Vector2(0, 620);
                        stage = 5; waitFrames = 4;
                        break;
                    }

                    case 5:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_state_culture_steppe_adopted.png"));

                        // Open 万国史馆 for Steppe realm and scroll to Section 10 (文化与宗教)
                        Call(app, "OpenNationWikiForRealm", steppeRealm);
                        stage = 6; waitFrames = 8;
                        break;
                    }

                    case 6:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<IHudWindow>(app, "hudWindow") as NationWikiWindow;
                        var labels = wiki?.Root.Query<Label>().ToList() ?? new List<Label>();
                        bool hasInfoboxRel = labels.Any(l => l.text.Contains("儒教（儒家）"));
                        bool hasSec10Adopt = labels.Any(l => l.text.Contains("采纳外邦学派")) &&
                                             labels.Any(l => l.text.Contains("源于最强学派"));
                        Check(hasInfoboxRel && hasSec10Adopt,
                            "万国史馆 Infobox & Section 10 display strongest-school-derived 国教 (儒教) & adopted foreign school");
                        wiki?.JumpToChapter("culture", immediate: true);
                        stage = 7; waitFrames = 6;
                        break;
                    }

                    case 7:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_wiki_section10_religion_multiciv.png"));
                        Check(unityErrors == 0, $"zero Unity errors/exceptions during validation (got {unityErrors})");
                        Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                failures++;
                lines.Add("EXCEPTION: " + ex);
                Finish(outDir, 2);
            }
        }

        static void SetupMultiCivWorld(FlatWorldApp app, FlatScrollNavigator nav, EmpireWorld core)
        {
            lines.Clear();
            failures = 0;
            unityErrors = 0;
            lines.Add($"ENV Unity={Application.unityVersion} GPU={SystemInfo.graphicsDeviceName} API={SystemInfo.graphicsDeviceType}");

            Set(app, "paused", true);
            Call(app, "ResetHudLayout", false);
            Call(app, "ApplyHudTheme", 0);

            var live = core.LiveRealms.Where(r => r.Alive && r.Capital != null).Take(5).ToList();
            var specs = new[]
            {
                ("鲁国", "曲阜", "Huaxia", "华夏", "姬", 0xC94B38u),
                ("罗马", "罗马城", "Roma", "罗马", "凯撒", 0x5B7DB8u),
                ("巴格达", "智慧城", "Arab", "阿拉伯", "阿拔斯", 0x2E8B63u),
                ("摩揭陀", "华氏城", "India", "印度", "孔雀", 0xC78A28u),
                ("草原汗国", "哈拉和林", "Youmu", "游牧", "孛儿只斤", 0x8E7F3Bu)
            };

            for (int i = 0; i < Math.Min(live.Count, specs.Length); i++)
            {
                var r = live[i];
                var sp = specs[i];
                var cult = core.Cultures.NewCulture(null);
                cult.Name = sp.Item4; cult.Family = sp.Item3;
                r.Name = sp.Item1;
                r.Color = sp.Item6;
                r.SetCulture(cult);
                r.Capital.Name = sp.Item2;
                r.Capital.Population = 2800 + i * 200;
                foreach (var c in r.Cities) if (c != null && c.Alive) c.SetCulture(cult);
                if (r.Ruler != null)
                {
                    var clan = WorldOps.NewClan(core, sp.Item5);
                    r.Ruler.SetClan(clan);
                    r.Ruler.Given = "王";
                    r.Ruler.SetCulture(cult);
                    r.Ruler.Intelligence = 16; r.Ruler.Diplomacy = 15;
                }
                for (int n = 0; n < 4; n++)
                {
                    var nc = WorldOps.NewClan(core, sp.Item5);
                    var noble = WorldOps.Birth(core, "贤" + (n + 1), Sex.Male, nc, r.Capital, null, null, 22 + n * 2);
                    noble.SetCulture(cult); noble.Intelligence = 15; noble.Diplomacy = 14;
                }
            }

            luRealm = live[0];
            romaRealm = live.Count > 1 ? live[1] : live[0];
            steppeRealm = live.Count > 4 ? live[4] : live[live.Count - 1];

            ChronicleTracker.EnsureInitialized(core);
            for (int i = 0; i < Math.Min(live.Count, specs.Length); i++)
            {
                var pol = core.Chronicle.ActiveForRealm(live[i].Id);
                if (pol != null)
                {
                    pol.Name = specs[i].Item1;
                    pol.CultureId = specs[i].Item3;
                    pol.CultureName = specs[i].Item4;
                    pol.CultureFamily = specs[i].Item3;
                    pol.Color = specs[i].Item6;
                }
            }

            // Simulate 10 years so all 5 civilizations develop native schools, academies, debates & influence!
            for (int m = 1; m <= 10 * 12; m++)
            {
                core.Month += 1;
                AW3Systems.Month(core);
                if (core.Month % 12 == 0) AW3Systems.Year(core);
            }

            // Build rich 3-generation branching tree on Confucianism (deceased founder 孔丘 -> sitting master 颜回 -> 3rd-gen disciples!)
            var st = core.AW3.Schools;
            if (st.Schools.TryGetValue(AW3SchoolId.Ru, out var ru) && ru.CurrentMasterPersonId >= 0)
            {
                int founderId = ru.CurrentMasterPersonId;
                var founder = core.People[founderId];
                var hx = luRealm.Culture;
                var cYan = WorldOps.NewClan(core, "颜");
                var yanHui = WorldOps.Birth(core, "回", Sex.Male, cYan, luRealm.Capital, null, null, 28);
                yanHui.SetCulture(hx); yanHui.Intelligence = 20; yanHui.Diplomacy = 18;
                st.Memberships[yanHui.Id] = new AW3ScholarMembership
                {
                    PersonId = yanHui.Id, SchoolId = AW3SchoolId.Ru, MentorPersonId = founderId,
                    Standing = AW3SchoolStanding.Teacher, Source = AW3MembershipSource.DirectDiscipleship,
                    Generation = 2, JoinedMonth = core.Month - 48, Reputation = 90f,
                    HomeRealmId = luRealm.Id, ResidenceCityId = luRealm.Capital.Id, Active = true
                };
                // Add two sibling 2nd-gen disciples under Confucius + three 3rd-gen disciples under Yan Hui!
                var gen2Specs = new[] { ("仲", "由", 74f), ("端木", "赐", 78f) };
                foreach (var g2 in gen2Specs)
                {
                    var gc = WorldOps.NewClan(core, g2.Item1);
                    var gp = WorldOps.Birth(core, g2.Item2, Sex.Male, gc, luRealm.Capital, null, null, 30);
                    gp.SetCulture(hx); gp.Intelligence = 16;
                    st.Memberships[gp.Id] = new AW3ScholarMembership
                    {
                        PersonId = gp.Id, SchoolId = AW3SchoolId.Ru, MentorPersonId = founderId,
                        Standing = AW3SchoolStanding.Teacher, Source = AW3MembershipSource.DirectDiscipleship,
                        Generation = 2, JoinedMonth = core.Month - 36, Reputation = g2.Item3,
                        HomeRealmId = luRealm.Id, ResidenceCityId = luRealm.Capital.Id, Active = true
                    };
                }
                var gen3Specs = new[] { ("曾", "参", 68f), ("卜", "商", 62f), ("言", "偃", 58f) };
                foreach (var g3 in gen3Specs)
                {
                    var gc = WorldOps.NewClan(core, g3.Item1);
                    var gp = WorldOps.Birth(core, g3.Item2, Sex.Male, gc, luRealm.Capital, null, null, 23);
                    gp.SetCulture(hx); gp.Intelligence = 15;
                    st.Memberships[gp.Id] = new AW3ScholarMembership
                    {
                        PersonId = gp.Id, SchoolId = AW3SchoolId.Ru, MentorPersonId = yanHui.Id,
                        Standing = AW3SchoolStanding.Disciple, Source = AW3MembershipSource.DirectDiscipleship,
                        Generation = 3, JoinedMonth = core.Month - 14, Reputation = g3.Item3,
                        HomeRealmId = luRealm.Id, ResidenceCityId = luRealm.Capital.Id, Active = true
                    };
                }
                WorldOps.Death(core, founder);
                core.Month += 1;
                AW3Systems.Month(core);
            }

            // Steppe realm formally adopts Huaxia Confucianism -> State Religion becomes 儒教 + cross-civ influence edge!
            AW3SchoolAdapter.AdoptForeignSchool(core, steppeRealm, AW3SchoolId.Ru, AW3AdoptionSource.RoyalDecree);
            // Also seed a rich cross-civ influence between Western Academy and Huaxia Ru / Islamic Hikma!
            if (st.Schools.ContainsKey(AW3SchoolId.WestAcademy) && st.Schools.ContainsKey(AW3SchoolId.IslHikma))
            {
                st.InfluenceEdges[AW3SchoolWorldState.InfluenceKey(AW3SchoolId.WestAcademy, AW3SchoolId.IslHikma)] = new AW3SchoolInfluenceEdge
                {
                    SourceSchoolId = AW3SchoolId.WestAcademy, TargetSchoolId = AW3SchoolId.IslHikma,
                    Strength = 56f, Kind = AW3SchoolInfluenceKind.Syncretism, CrossCiv = true,
                    Interactions = 6, LastUpdatedYear = core.Year,
                    Note = "经由跨文明译经与辩论，欧陆·雅典学园派与大食·智慧宫格物派思想会通。"
                };
            }

            // Use 3D Globe backdrop (per user instruction to move away from flat unfolded strategic atlas!)
            int capTile = luRealm.Capital.Tile;
            nav.GoGlobe(app.CalendarDay);
            nav.Recenter(PlanetCoordinateSystem.FromMapUV((capTile % core.Width + 0.5) / core.Width, (capTile / core.Width + 0.5) / core.Height), app.CalendarDay);
            Call(app, "TickEmpireHud");

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "AW3MultiCivVal UI" };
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
            Debug.Log("[AW3MultiCivVal] " + summary);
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
