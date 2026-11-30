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
    ///   3) Smooth projection across Global Strategic Atlas, Zoomed Local Surface, and 3D Globe;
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
        static readonly List<string> lines = new List<string>();
        static RenderTexture uiTarget;
        static bool hookInstalled;
        static Realm suzerainRealm;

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
                        // Open Strategic Atlas on Standard Nations layer with FZbeiwei calligraphy
                        nav.OpenAtlas(app.CalendarDay);
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.Standard);
                        stage = 1; waitFrames = 10;
                        break;

                    case 1:
                    {
                        if (--waitFrames > 0) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(BeiweiFont.Asset != null && BeiweiFont.Definition.HasValue,
                            $"FZbeiwei SDF calligraphy font loaded cleanly ('{BeiweiFont.Asset?.name}')");
                        Check(app.Aw3VisibleCountryLabels >= 4,
                            $"Strategic Atlas renders adaptive FZbeiwei country labels (visible={app.Aw3VisibleCountryLabels})");
                        var legend = Get<VisualElement>(app, "hudLegend");
                        var feed = Get<VisualElement>(app, "hud")?.Q("ecFeed");
                        if (legend != null && feed != null)
                            Check(legend.worldBound.yMax <= feed.worldBound.yMin - 4f,
                                $"Legend with AW3 sub-mode bar stays disjoint from bottom-left feed (legendYMax={legend.worldBound.yMax:F1}, feedYMin={feed.worldBound.yMin:F1})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_atlas_beiwei_standard.png"));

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
                        Check(app.Aw3VisibleCountryLabels >= 3,
                            $"Suzerain root layer renders unified FZbeiwei labels (visible={app.Aw3VisibleCountryLabels})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_atlas_vassal_suzerain.png"));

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
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_atlas_vassal_drilldown.png"));

                        // Focus local surface around suzerain capital in CityDistricts mode
                        nav.Focus(suzerainRealm.Capital.Tile, app.CalendarDay);
                        SnapZoom(nav);
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.CityDistricts);
                        stage = 4; waitFrames = 10;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(app.Aw3PoliticalMode == AW3PoliticalMapMode.CityDistricts && app.Aw3VisibleCityLabels >= 1,
                            $"Local surface CityDistricts renders FZbeiwei city labels (visible={app.Aw3VisibleCityLabels})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_local_surface_cities_beiwei.png"));

                        // Switch to 3D Globe on Standard mode facing the suzerain hemisphere to verify multi-nation projection + back-face culling
                        app.SetAW3PoliticalMode(AW3PoliticalMapMode.Standard);
                        nav.GoGlobe(app.CalendarDay);
                        var capTile = suzerainRealm.Capital.Tile;
                        nav.Recenter(PlanetCoordinateSystem.FromMapUV((capTile % core.Width + 0.5) / core.Width, (capTile / core.Width + 0.5) / core.Height), app.CalendarDay);
                        SnapZoom(nav);
                        stage = 5; waitFrames = 10;
                        break;
                    }

                    case 5:
                    {
                        if (--waitFrames > 0) return;
                        Call(app, "UpdateAW3MapLabels");
                        Check(nav.IsGlobe && app.Aw3VisibleCountryLabels >= 2 && app.Aw3VisibleCountryLabels < 15,
                            $"3D Globe projects FZbeiwei labels with back-face culling (visible={app.Aw3VisibleCountryLabels})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_globe_beiwei_labels.png"));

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
                    WorldOps.ClaimTile(core, city, nb);
                    q.Enqueue(nb);
                }
            }
        }

        static void CaptureComposite(FlatWorldApp app, Camera camera, FlatScrollNavigator nav, string path)
        {
            var rt = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = camera.targetTexture;
            var active = RenderTexture.active;
            try
            {
                camera.targetTexture = rt;
                nav.SetViewport(new Rect(0, 0, Width, Height));
                nav.Tick(0, app.CalendarDay);
                nav.SyncMaterials();
                camera.Render();
                var world = ReadRT(rt);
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
                camera.targetTexture = previous;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt);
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

        static void Finish(string outDir, int code)
        {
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
