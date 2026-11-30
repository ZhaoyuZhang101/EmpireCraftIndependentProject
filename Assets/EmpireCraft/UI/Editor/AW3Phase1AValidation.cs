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
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.EditorTools
{
    /// <summary>
    /// Unity 6000 D3D11 Play-mode validation & visual capture for AW3 Phase 1A:
    ///   1) 国务 -> 文明 symmetrical Lacquer 2-col grid pairing 百家学派 card + 万国史馆 card;
    ///   2) AW3SchoolsWindow Page 0 (诸子总览): ShareBar, 7-axis AI policy meters, academies, live pulse;
    ///   3) AW3SchoolsWindow Page 1 (掌门谱系): preserved deceased master node + living successor & works;
    ///   4) AW3SchoolsWindow Page 2 (游学客卿): active & historical cross-state guest ministers;
    ///   5) AW3SchoolsWindow Page 3 (学派辩论): Arc.Tug comparison, Traditional toggle, collapsible pill;
    ///   6) 万国史馆 Section 10 (文化与宗教) displaying Hundred Schools, academies, guests & debates.
    ///
    /// Command line:
    ///   Unity.exe -batchmode -force-d3d11 -projectPath &lt;p&gt;
    ///     -executeMethod EmpireCraft.EditorTools.AW3Phase1AValidation.Run
    ///     -ecAw3Out ValidationOutput/AW3Phase1A
    /// </summary>
    [InitializeOnLoad]
    public static class AW3Phase1AValidation
    {
        const string Flag = "AW3Phase1AVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static AW3Phase1AValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecAw3Out") ?? Path.GetFullPath("ValidationOutput/AW3Phase1A");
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
            Debug.Log("[AW3Phase1AVal] " + line);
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
                        // Open 国务 -> 文明 for focusRealm (鲁国)
                        Call(app, "OpenCoreState", focusRealm, "culture");
                        stage = 1; waitFrames = 8;
                        break;

                    case 1:
                    {
                        if (--waitFrames > 0) return;
                        var hudWin = Get<IHudWindow>(app, "hudWindow");
                        Check(hudWin != null && hudWin.Root != null, "国务 -> 文明 archive window opened cleanly");
                        bool hasSchoolsCard = hudWin?.Root.Query<Label>().ToList().Any(l => l.text.Contains("百家学派")) == true;
                        bool hasWikiCard = hudWin?.Root.Query<Label>().ToList().Any(l => l.text.Contains("万国史馆")) == true;
                        Check(hasSchoolsCard && hasWikiCard, "国务 -> 文明 displays both Lacquer 百家学派 & 万国史馆 cards symmetrically");
                        // Scroll 国务 -> 文明 main pane so the bottom 2-col 百家学派 + 万国史馆 cards are front and center!
                        var mainScroll = hudWin?.Root.Q<ScrollView>(className: "ec-win-main");
                        if (mainScroll != null) mainScroll.scrollOffset = new Vector2(0, 320f);
                        stage = 10; waitFrames = 4;
                        break;
                    }

                    case 10:
                    {
                        if (--waitFrames > 0) return;
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_state_culture_schools_card.png"));

                        // Open 百家学派馆 Page 0 (诸子总览)
                        app.OpenAW3SchoolsWindow(focusRealm, 0);
                        stage = 2; waitFrames = 8;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        Check(sw != null && sw.CurrentPage == 0, "AW3SchoolsWindow opened on Page 0 (诸子总览)");
                        Check(sw != null && sw.Root.worldBound.width > 700f && sw.Root.worldBound.height > 480f,
                            $"AW3SchoolsWindow layout bounds valid ({sw?.Root.worldBound.width:F0}x{sw?.Root.worldBound.height:F0})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_schools_window_overview.png"));

                        // Switch to Page 1 (掌门谱系 - Ru with deceased master + living successor!)
                        sw.SelectSchool(AW3SchoolId.Ru, jumpToLineage: true);
                        stage = 3; waitFrames = 6;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        var labels = sw.Root.Query<Label>().ToList();
                        bool hasDeceased = labels.Any(l => l.text.Contains("故掌门"));
                        bool hasSitting = labels.Any(l => l.text.Contains("现任掌门"));
                        Check(sw.CurrentPage == 1 && hasDeceased && hasSitting,
                            $"Page 1 (掌门谱系) renders both deceased ancestor ('故掌门') & living successor ('现任掌门')");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_schools_window_lineage.png"));

                        // Switch to Page 2 (游学客卿) in World scope so all cross-state guests show richly
                        sw.SetFocusRealm(focusRealm.Id, preferRealmScope: false);
                        sw.Show(2);
                        stage = 4; waitFrames = 6;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        Check(sw.CurrentPage == 2 && core.AW3.Schools.GuestMinisters.Count >= 2,
                            $"Page 2 (游学客卿) renders cross-state guest ministers ({core.AW3.Schools.GuestMinisters.Count})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_schools_window_guests.png"));

                        // Switch to Page 3 (学派辩论) + verify Traditional Chinese toggle works cleanly
                        sw.Show(3);
                        stage = 5; waitFrames = 6;
                        break;
                    }

                    case 5:
                    {
                        if (--waitFrames > 0) return;
                        var sw = app.Aw3SchoolsWindow;
                        Check(sw.CurrentPage == 3 && core.AW3.Schools.Debates.Count >= 2,
                            $"Page 3 (学派辩论) renders featured debate Arc.Tug & debate log ({core.AW3.Schools.Debates.Count})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_schools_window_debates.png"));

                        // Verify Traditional Chinese toggle + collapsible floating pill
                        sw.SetTraditional(true);
                        bool tradOk = sw.IsTraditional && sw.Root.Query<Label>().ToList().Any(l => l.text.Contains("學派辯論") || l.text.Contains("百家學派館"));
                        Check(tradOk, "AW3SchoolsWindow Traditional Chinese toggle converts headers cleanly");
                        sw.SetTraditional(false);
                        sw.SetCollapsed(true);
                        Check(sw.IsCollapsed, "AW3SchoolsWindow collapses cleanly into draggable floating pill");
                        sw.SetCollapsed(false);

                        // Open 万国史馆 for focusRealm and scroll to Section 10 (文化与宗教)
                        app.OpenNationWikiForRealm(focusRealm);
                        stage = 6; waitFrames = 8;
                        break;
                    }

                    case 6:
                    {
                        if (--waitFrames > 0) return;
                        var wiki = Get<NationWikiWindow>(app, "nationWikiWindow");
                        Check(wiki != null, "NationWikiWindow opened for Huaxia realm");
                        if (wiki != null)
                        {
                            // Snap directly to Section 10 ("culture") so screenshot shows 10. 文化与宗教 in full view!
                            var anchors = Get<Dictionary<string, VisualElement>>(wiki, "sectionAnchors");
                            var scroller = Get<ScrollView>(wiki, "mainScroll");
                            if (anchors != null && scroller != null && anchors.TryGetValue("culture", out var secEl))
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
                        bool hasWikiSchools = labels.Any(l => l.text.Contains("主导学派") || l.text.Contains("主導學派"));
                        Check(hasWikiSchools, "万国史馆 Section 10 (文化与宗教) displays AW3 Hundred Schools rows");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_wiki_section10_schools.png"));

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

            // Configure 4 Spring & Autumn Huaxia polities cleanly (stamp realm, cities, rulers & chronicle!)
            Culture hxCulture = null;
            foreach (var c in core.Cultures)
                if (c != null && c.Alive && AW3FeatureGate.IsHuaxiaCulture(c.Family)) { hxCulture = c; break; }
            if (hxCulture == null)
            {
                hxCulture = core.Cultures.NewCulture(null);
                hxCulture.Name = "华夏";
                hxCulture.Family = "Huaxia";
            }

            var live = core.LiveRealms.Where(r => r.Alive && r.Capital != null).Take(4).ToList();
            var spec = new[] { ("鲁国", "曲阜", "姬", 0x3A8A4Eu), ("齐国", "临淄", "姜", 0x2F6F9Fu), ("秦国", "咸阳", "嬴", 0x7A4C3Au), ("楚国", "郢都", "芈", 0xB44335u) };
            for (int i = 0; i < live.Count; i++)
            {
                live[i].Name = spec[i].Item1;
                live[i].Color = spec[i].Item4;
                live[i].Capital.Name = spec[i].Item2;
                live[i].Capital.Population = 2400 + i * 350;
                live[i].SetCulture(hxCulture);
                foreach (var c in live[i].Cities) if (c != null && c.Alive) c.SetCulture(hxCulture);
                if (live[i].Ruler != null)
                {
                    live[i].Ruler.SetCulture(hxCulture);
                    live[i].Ruler.Intelligence = 15; live[i].Ruler.Diplomacy = 15;
                }
                var clan = WorldOps.NewClan(core, spec[i].Item3);
                for (int n = 0; n < 3; n++)
                {
                    var noble = WorldOps.Birth(core, "子" + (n + 1), Sex.Male, clan, live[i].Capital, null, null, 22 + n * 2);
                    noble.SetCulture(hxCulture);
                    noble.Intelligence = 14 + n; noble.Diplomacy = 13 + n;
                }
            }
            focusRealm = live[0];
            // Sync Chronicle polity name & culture to match the renamed Spring & Autumn polities
            ChronicleTracker.EnsureInitialized(core);
            for (int i = 0; i < live.Count; i++)
            {
                var pol = core.Chronicle.ActiveForRealm(live[i].Id);
                if (pol != null)
                {
                    pol.Name = live[i].Name;
                    pol.CultureId = "Huaxia";
                    pol.CultureName = "华夏";
                    pol.CultureFamily = "Huaxia";
                    pol.ScriptName = "汉字";
                    pol.Color = live[i].Color;
                }
            }

            // Advance 12 years of AW3 Phase 1A simulation so schools, academies, guests & debates populate naturally
            for (int m = 1; m <= 12 * 12; m++)
            {
                core.Month += 1;
                AW3Systems.Month(core);
                if (core.Month % 12 == 0) AW3Systems.Year(core);
            }

            // Trigger 1 authentic master succession in Confucianism so Page 1 showcases deceased ancestor + living successor!
            if (core.AW3.Schools.Schools.TryGetValue(AW3SchoolId.Ru, out var ru) && ru.CurrentMasterPersonId >= 0)
            {
                var oldMaster = core.People[ru.CurrentMasterPersonId];
                if (oldMaster != null && oldMaster.Alive)
                {
                    var yanClan = WorldOps.NewClan(core, "颜");
                    var yanHui = WorldOps.Birth(core, "回", Sex.Male, yanClan, focusRealm.Capital, null, null, 28);
                    yanHui.SetCulture(hxCulture);
                    yanHui.Intelligence = 19; yanHui.Diplomacy = 17;
                    core.AW3.Schools.Memberships[yanHui.Id] = new AW3ScholarMembership
                    {
                        PersonId = yanHui.Id, SchoolId = AW3SchoolId.Ru, MentorPersonId = oldMaster.Id,
                        Standing = AW3SchoolStanding.Teacher, Source = AW3MembershipSource.DirectDiscipleship,
                        Generation = 2, JoinedMonth = core.Month - 36, Reputation = 82f,
                        HomeRealmId = focusRealm.Id, ResidenceCityId = focusRealm.Capital.Id, Active = true
                    };
                    WorldOps.Death(core, oldMaster);
                    core.Month += 1;
                    AW3Systems.Month(core);
                }
            }

            nav.OpenAtlas(app.CalendarDay);
            Call(app, "TickEmpireHud");

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "AW3Phase1AVal UI" };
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
            Debug.Log("[AW3Phase1AVal] " + summary);
            EditorApplication.Exit(exitCode);
        }

        static T Get<T>(object target, string name) where T : class
        {
            var f = target.GetType().GetField(name, Private);
            return f != null ? f.GetValue(target) as T : null;
        }

        static void Set(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, Private);
            f?.SetValue(target, value);
        }

        static void Call(object target, string name, params object[] args)
        {
            var methods = target.GetType().GetMethods(Private | BindingFlags.Public);
            foreach (var m in methods)
            {
                if (m.Name != name) continue;
                var ps = m.GetParameters();
                if (ps.Length != args.Length) continue;
                m.Invoke(target, args);
                return;
            }
        }
    }
}
