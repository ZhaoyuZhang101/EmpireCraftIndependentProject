#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
    /// Unity 6000 D3D11 Play-Mode visual & functional validation for the 3D Academy Interior Hall & Debate Bubbles:
    ///   1) Zoomed onto a real 3D town showing the 3D Academy building + clickable Debate Bubble pinned over it;
    ///   2) Clicking into Huaxia Lv.3 Imperial Academy Interior — Speaker 1 speaking with live floating speech bubble;
    ///   3) Advancing turn — Speaker 2 rebutting across the 3D hall with live floating speech bubble & tug-of-war shift;
    ///   4) Cross-civilization Islamic Lv.3 House of Wisdom Interior (turquoise Iwan arch + astrolabe + scholars conversing);
    ///   5) Classical Roma Lv.3 Grand Museion Interior (marble colonnade + scholars debating).
    /// </summary>
    [InitializeOnLoad]
    public static class AW3AcademyInteriorValidation
    {
        const string Flag = "AW3InteriorVal.Out";
        const string MapFlag = "AW3InteriorVal.SchoolMap";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static AW3AcademyInteriorValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecAw3Out") ?? Path.GetFullPath("ValidationOutput/AW3AcademyInterior");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        public static void RunMap()
        {
            SessionState.SetBool(MapFlag, true);
            Run();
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
        static System.Collections.IEnumerator mapChecks;
        static AW3SchoolDebateRecord huaxiaDebate, islamicExchange, romaDebate;
        static PlanetLocation showCityLocation;

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                unityErrors++;
                lines.Add("UNITY_ERR: " + condition);
            }
        }

        static void Check(bool ok, string msg)
        {
            if (!ok) failures++;
            string line = (ok ? "PASS " : "FAIL ") + msg;
            lines.Add(line);
            Debug.Log("[AW3InteriorVal] " + line);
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
            if (EditorApplication.timeSinceStartup - playStartedAt > 360) { Finish(outDir, 3); return; }

            var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
            var map = app ? Get<FlatMapRenderer>(app, "map") : null;
            var nav = app ? Get<FlatScrollNavigator>(app, "navigation") : null;
            var cam = app ? Get<Camera>(app, "viewCamera") : null;
            var core = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;
            if (!app || app.World == null || app.Busy || !map || !nav || !cam || !map.InitialSurfaceReady) return;
            if (core == null || !ReferenceEquals(core.Map, app.World)) return;

            try
            {
                if (SessionState.GetBool(MapFlag, false))
                {
                    var town = Get<TownCivilizationDemo>(app, "townDemo");
                    if (!town) return;
                    if (mapChecks == null)
                    {
                        typeof(FlatWorldApp).GetField("paused", Private).SetValue(app,true);
                        BindCapturePanel(app);
                        mapChecks = town.VerifyAcademyMap(Check, file => CaptureComposite(app,cam,nav,Path.Combine(outDir,file)));
                    }
                    if (mapChecks.MoveNext()) return;
                    Check(unityErrors == 0, $"Unity console errors during the map run: {unityErrors}");
                    Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1);
                    return;
                }
                switch (stage)
                {
                    case 0:
                        SetupWorld(app, nav, core);
                        stage = 1; waitFrames = 90;
                        break;

                    case 1:
                    {
                        // Step 1A: Verify at distant region view (~141 km, not zoomed into city interior),
                        // the Debate Bubble MUST STAY HIDDEN so it never clutters the regional map!
                        if (!nav.IsFlat && --waitFrames > 0) return;
                        if (waitFrames > 8) { waitFrames = 8; return; }
                        if (--waitFrames > 0) return;
                        var viewport = Get<VisualElement>(app, "viewport");
                        bool hasBubbleRegion = HasVisibleDebateBubble(viewport);
                        Check(!hasBubbleRegion, "Distant region view hides Debate Bubble (only appears when inspecting city interior up close)");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01a_region_view_no_bubble.png"));

                        // Now zoom directly into close-up 3D city-interior street view!
                        nav.BeginTownView(showCityLocation, 1180f, app.CalendarDay);
                        stage = 15; waitFrames = 30;
                        break;
                    }

                    case 15:
                    {
                        // Step 1B: Wait for close-up 3D city buildings + Lv.3 Academy + Debate Bubble directly above Academy roof!
                        var viewport = Get<VisualElement>(app, "viewport");
                        bool hasBubbleClose = HasVisibleDebateBubble(viewport);
                        if (!hasBubbleClose && --waitFrames > 0) return;
                        Check(hasBubbleClose, "Close-up 3D city interior view pops clickable Debate Bubble directly over 3D Academy roof");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_town_academy_debate_bubble.png"));

                        // Click into Huaxia Lv.3 Imperial Academy Interior!
                        app.OpenAcademyInterior(huaxiaDebate);
                        stage = 2; waitFrames = 8;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var win = app.Aw3InteriorWindow;
                        Check(win != null && win.Script != null && win.Script.Lines.Count >= 6,
                            $"Huaxia Lv.3 Academy Interior opened cleanly ('{win?.Script?.AcademyName}', {win?.Script?.Lines.Count} rounds)");
                        win.JumpToLine(0, instantText: true);
                        stage = 25; waitFrames = 4;
                        break;
                    }

                    case 25:
                    {
                        if (--waitFrames > 0) return;
                        var win = app.Aw3InteriorWindow;
                        var labels = win?.Root.Query<Label>().ToList() ?? new List<Label>();
                        Check(labels.Any(l => l.text.Contains("开宗明义")) && labels.Any(l => l.text.Contains(huaxiaDebate.FirstSpeakerName)),
                            "Huaxia Interior Round 1 renders Speaker 1 floating speech bubble ('开宗明义')");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_interior_huaxia_speaker1.png"));

                        // Advance to Speaker 2 sharp rebuttal (Round 4) + shift camera slightly!
                        win.JumpToLine(3, instantText: true);
                        win.Stage.Orbit(-12f, 2f);
                        stage = 3; waitFrames = 5;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var win = app.Aw3InteriorWindow;
                        var labels = win?.Root.Query<Label>().ToList() ?? new List<Label>();
                        Check(labels.Any(l => l.text.Contains("针锋相对") || l.text.Contains("互鉴印证")) &&
                              labels.Any(l => l.text.Contains(huaxiaDebate.SecondSpeakerName)),
                            "Huaxia Interior Round 4 shifts live focus & speech bubble to Speaker 2");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_interior_huaxia_speaker2.png"));

                        // Enter Islamic Lv.3 House of Wisdom Grand Exchange Interior!
                        app.OpenAcademyInterior(islamicExchange);
                        stage = 4; waitFrames = 6;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var win = app.Aw3InteriorWindow;
                        win.JumpToLine(1, instantText: true);
                        stage = 45; waitFrames = 4;
                        break;
                    }

                    case 45:
                    {
                        if (--waitFrames > 0) return;
                        var win = app.Aw3InteriorWindow;
                        Check(win != null && win.Script.IsGrandExchange && win.Script.ArchitectureFamily == "Arab",
                            $"Islamic Lv.3 House of Wisdom Grand Exchange interior renders ('{win?.Script?.AcademyName}')");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_interior_islamic_hall.png"));

                        // Enter Classical Roma Lv.3 Grand Museion Debate Interior!
                        app.OpenAcademyInterior(romaDebate);
                        stage = 5; waitFrames = 6;
                        break;
                    }

                    case 5:
                    {
                        if (--waitFrames > 0) return;
                        var win = app.Aw3InteriorWindow;
                        win.JumpToLine(2, instantText: true);
                        stage = 55; waitFrames = 4;
                        break;
                    }

                    case 55:
                    {
                        if (--waitFrames > 0) return;
                        var win = app.Aw3InteriorWindow;
                        Check(win != null && win.Script.ArchitectureFamily == "Roma",
                            $"Classical Roma Lv.3 Grand Museion interior renders ('{win?.Script?.AcademyName}')");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_interior_roma_hall.png"));

                        Check(unityErrors == 0, $"Zero Unity console errors during 3D interior validation (got {unityErrors})");
                        Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                failures++;
                lines.Add("EXCEPTION: " + ex);
                Debug.LogException(ex);
                Finish(outDir, 2);
            }
        }

        static void SetupWorld(FlatWorldApp app, FlatScrollNavigator nav, EmpireWorld core)
        {
            core.Activate();
            // The bubble sits on the academy of a 3D town; on the flat street maps only pioneer towns have one.
            FlatCityMaps(false);
            var realms = core.LiveRealms.Where(r => r.Capital != null && r.Capital.Alive).ToList();
            var specs = new[]
            {
                ("Huaxia", "华夏", "大齐"),
                ("Arab", "阿拉伯", "智慧哈里发"),
                ("Roma", "罗马", "罗马元老院")
            };
            for (int i = 0; i < Math.Min(realms.Count, specs.Length); i++)
            {
                var r = realms[i];
                var c = core.Cultures.NewCulture(r.Ruler);
                c.Family = specs[i].Item1;
                c.Name = specs[i].Item2;
                r.SetCulture(c);
                r.Name = specs[i].Item3;
                foreach (var city in r.Cities) if (city.Alive) city.SetCulture(c);
            }

            // Advance 8 years so native multi-civ schools & academies flourish
            for (int m = 1; m <= 8 * 12; m++)
            {
                core.Month += 1;
                AW3Systems.Month(core);
                if (core.Month % 12 == 0) AW3Systems.Year(core);
            }

            var st = core.AW3.Schools;
            // Ensure showcase city (used by OpenTownDemo!) has a Lv.3 Huaxia Imperial Academy + active Debate so the bubble sits right over the 3D Academy!
            var townDemo = Get<TownCivilizationDemo>(app, "townDemo");
            var showObj = townDemo != null ? Get<object>(townDemo, "showcase") : null;
            City showCity = null;
            if (showObj != null)
            {
                var stType = showObj.GetType();
                bool isVillage = (bool)(stType.GetField("Village")?.GetValue(showObj) ?? true);
                int key = (int)(stType.GetField("Key")?.GetValue(showObj) ?? -1);
                if (!isVillage && key >= 0 && key < core.Cities.Count) showCity = core.Cities[key];
            }
            if (showCity == null || !showCity.Alive) showCity = realms[0].Capital;
            if (realms.Count > 0 && realms[0].Culture != null) showCity.SetCulture(realms[0].Culture);
            if (showObj != null && showObj.GetType().GetField("Location")?.GetValue(showObj) is PlanetLocation sloc)
                showCityLocation = sloc;
            else
                showCityLocation = PlanetCoordinateSystem.FromMapUV((showCity.Tile % core.Width + 0.5f) / core.Width, (showCity.Tile / core.Width + 0.5f) / core.Height);

            var hxAcad = AW3SchoolAdapter.GetCityPrimaryAcademy(core, showCity.Id);
            if (hxAcad == null)
            {
                hxAcad = new AW3AcademyRecord
                {
                    AcademyId = core.AW3.TakeId(),
                    SchoolId = AW3SchoolId.Ru,
                    CityId = showCity.Id,
                    RealmId = showCity.Realm != null ? showCity.Realm.Id : 0,
                    Name = showCity.Name + "皇家太学",
                    CivCircle = AW3CivCircle.Huaxia,
                    ArchitectureFamily = "Huaxia",
                    TierTitle = "皇家太学",
                    FoundedMonth = 12,
                    Level = 3,
                    ScholarCount = 6,
                    StudentTally = 360
                };
                st.Academies.Add(hxAcad);
            }
            else
            {
                hxAcad.Level = 3;
                hxAcad.ArchitectureFamily = "Huaxia";
                hxAcad.CivCircle = AW3CivCircle.Huaxia;
                hxAcad.TierTitle = "皇家太学";
                hxAcad.Name = showCity.Name + "皇家太学";
            }

            huaxiaDebate = new AW3SchoolDebateRecord
            {
                DebateId = core.AW3.TakeId(),
                Month = core.Month,
                CityId = showCity.Id,
                CityName = showCity.Name,
                RealmId = showCity.Realm != null ? showCity.Realm.Id : 0,
                RealmName = showCity.Realm != null ? showCity.Realm.Name : "大齐",
                AcademyId = hxAcad.AcademyId,
                AcademyName = hxAcad.Name,
                AcademyLevel = 3,
                IsGrandExchange = false,
                BothPresentVerified = true,
                TopicId = AW3DebateTopicId.Order,
                TopicName = "礼法纲纪",
                FirstSchoolId = AW3SchoolId.Ru,
                SecondSchoolId = AW3SchoolId.Legalist,
                FirstSpeakerId = -1,
                FirstSpeakerName = "孟轲",
                SecondSpeakerId = -1,
                SecondSpeakerName = "商鞅",
                FirstScore = 88.4f,
                SecondScore = 83.2f,
                Outcome = AW3DebateOutcome.NarrowFirstWin,
                PrestigeShift = 4.6f,
                Summary = $"于{hxAcad.Name}（三阶）论「礼法纲纪」：儒家孟轲与法家商鞅激辩半日，孟轲以仁义德政略胜一筹。"
            };
            st.Debates.Add(huaxiaDebate);

            var islAcad = new AW3AcademyRecord
            {
                AcademyId = core.AW3.TakeId(),
                SchoolId = AW3SchoolId.IslHikma,
                CityId = realms.Count > 1 ? realms[1].Capital.Id : showCity.Id,
                RealmId = realms.Count > 1 ? realms[1].Id : 0,
                Name = "巴格达智慧宫大书院",
                CivCircle = AW3CivCircle.Islamic,
                ArchitectureFamily = "Arab",
                TierTitle = "智慧宫大书院",
                Level = 3,
                ScholarCount = 8,
                StudentTally = 420
            };
            st.Academies.Add(islAcad);
            islamicExchange = new AW3SchoolDebateRecord
            {
                DebateId = core.AW3.TakeId(),
                Month = core.Month,
                CityId = islAcad.CityId,
                CityName = "巴格达",
                RealmId = islAcad.RealmId,
                RealmName = "智慧哈里发",
                AcademyId = islAcad.AcademyId,
                AcademyName = islAcad.Name,
                AcademyLevel = 3,
                IsGrandExchange = true,
                BothPresentVerified = true,
                TopicId = AW3DebateTopicId.Technology,
                TopicName = "格物百工",
                FirstSchoolId = AW3SchoolId.IslHikma,
                SecondSchoolId = AW3SchoolId.Mohist,
                FirstSpeakerId = -1,
                FirstSpeakerName = "伊本·西那",
                SecondSpeakerId = -1,
                SecondSpeakerName = "墨翟",
                FirstScore = 91.5f,
                SecondScore = 90.8f,
                Outcome = AW3DebateOutcome.Draw,
                PrestigeShift = 3.4f,
                Summary = "于巴格达智慧宫大书院（三阶）论「格物百工」：智慧宫格物派伊本·西那与华夏墨家墨翟跨文明会讲，光学与机巧互鉴大通。"
            };
            st.Debates.Add(islamicExchange);

            var romaAcad = new AW3AcademyRecord
            {
                AcademyId = core.AW3.TakeId(),
                SchoolId = AW3SchoolId.WestAcademy,
                CityId = realms.Count > 2 ? realms[2].Capital.Id : showCity.Id,
                RealmId = realms.Count > 2 ? realms[2].Id : 0,
                Name = "罗马缪斯大图书馆",
                CivCircle = AW3CivCircle.Western,
                ArchitectureFamily = "Roma",
                TierTitle = "缪斯大图书馆",
                Level = 3,
                ScholarCount = 7,
                StudentTally = 390
            };
            st.Academies.Add(romaAcad);
            romaDebate = new AW3SchoolDebateRecord
            {
                DebateId = core.AW3.TakeId(),
                Month = core.Month,
                CityId = romaAcad.CityId,
                CityName = "罗马",
                RealmId = romaAcad.RealmId,
                RealmName = "罗马元老院",
                AcademyId = romaAcad.AcademyId,
                AcademyName = romaAcad.Name,
                AcademyLevel = 3,
                IsGrandExchange = false,
                BothPresentVerified = true,
                TopicId = AW3DebateTopicId.Institutions,
                TopicName = "变法改制",
                FirstSchoolId = AW3SchoolId.WestAcademy,
                SecondSchoolId = AW3SchoolId.IndBuddhism,
                FirstSpeakerId = -1,
                FirstSpeakerName = "柏拉图",
                SecondSpeakerId = -1,
                SecondSpeakerName = "龙树",
                FirstScore = 89.2f,
                SecondScore = 87.6f,
                Outcome = AW3DebateOutcome.NarrowFirstWin,
                PrestigeShift = 4.2f,
                Summary = "于罗马缪斯大图书馆（三阶）论「变法改制」：欧陆雅典学园派柏拉图与天竺中观因明学派龙树同堂析理，精彩绝伦。"
            };
            st.Debates.Add(romaDebate);

            // Focus right onto the 3D town surface so the 3D Academy + floating Debate Bubble appear!
            var field = typeof(FlatWorldApp).GetField("selected", Private);
            if (field != null) field.SetValue(app, showCity.Tile);
            app.OpenTownDemo();

            BindCapturePanel(app);
        }

        static void BindCapturePanel(FlatWorldApp app)
        {
            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "AW3InteriorVal UI" };
            uiTarget.Create();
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

        static void FlatCityMaps(bool on) => typeof(FlatWorldApp).Assembly.GetType("Orbis.Flat.TownCivilizationDemo", true)
            .GetField("FlatCityMaps", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).SetValue(null, on);

        static void Finish(string outDir, int exitCode)
        {
            FlatCityMaps(true);
            SessionState.EraseString(Flag);
            SessionState.EraseBool(MapFlag);
            EditorApplication.update -= Step;
            if (hookInstalled) { Application.logMessageReceived -= OnLog; hookInstalled = false; }
            lines.Add($"SUMMARY failures={failures} unityErrors={unityErrors} exit={exitCode}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            if (uiTarget) { uiTarget.Release(); UnityEngine.Object.DestroyImmediate(uiTarget); uiTarget = null; }
            EditorApplication.Exit(exitCode);
        }

        static bool HasVisibleDebateBubble(VisualElement viewport)
        {
            if (viewport == null) return false;
            foreach (var l in viewport.Query<Label>().ToList())
            {
                if (!l.text.Contains("点击入殿观辩")) continue;
                var p = l.parent;
                if (p != null && p.resolvedStyle.display != DisplayStyle.None && p.visible)
                    return true;
            }
            return false;
        }

        static T Get<T>(object target, string name) where T : class =>
            target.GetType().GetField(name, Private)?.GetValue(target) as T;
    }
}
#endif
