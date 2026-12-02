#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using EmpireCraft.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// Play-mode check of 城郭全景 (the real-scale city view):
    ///   Unity.exe -batchmode -force-d3d11 -projectPath . -executeMethod Orbis.Flat.CityViewValidation.Run -ecCityViewOut <dir>
    /// Opens the panorama of a riverside city, replays its five stages and writes one overview per stage plus
    /// close-ups, with report.txt (PASS/FAIL lines, Unity errors).
    /// </summary>
    [InitializeOnLoad]
    public static class CityViewValidation
    {
        const string Flag = "CityViewVal.Out";

        static CityViewValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, ""))) EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecCityViewOut") ?? Path.GetFullPath("ValidationOutput/CityView");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        static int stage, era = 0, waitFrames, lastFrame = -1, failures, unityErrors;
        static double playStartedAt = -1, requestedAt;
        static readonly List<string> lines = new List<string>();
        static bool hookInstalled;
        static RenderTexture uiTarget;
        static City watched;
        const int UiWidth = 1440, UiHeight = 900;

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { unityErrors++; lines.Add($"UNITY_{type}: {condition}"); }
        }

        static void Check(bool ok, string label) { if (ok) lines.Add("PASS: " + label); else { failures++; lines.Add("FAIL: " + label); } }

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!EditorApplication.isPlaying) return;
            if (!hookInstalled) { Application.logMessageReceived += OnLog; hookInstalled = true; }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (playStartedAt < 0) playStartedAt = EditorApplication.timeSinceStartup;
            // the first run after a shader change compiles the terrain shaders for a long time before the world appears
            double limit = stage == 0 ? 2700.0 : 600.0;
            if (EditorApplication.timeSinceStartup - playStartedAt > limit) { failures++; lines.Add($"TIMEOUT at stage={stage} era={era}"); Finish(outDir, 1); return; }
            if (waitFrames > 0) { waitFrames--; return; }
            try
            {
                var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
                if (!app) return;
                var demo = UnityEngine.Object.FindFirstObjectByType<TownCivilizationDemo>();
                switch (stage)
                {
                    case 0:
                    {
                        var core = EmpireWorld.Current;
                        if (core == null || core.Cities.Count < 2 || demo == null || demo.DemonstrationSite == null) return;
                        var catalog = new TownSiteCatalog(core);
                        catalog.Refresh();
                        TownSite best = null; float bestScore = -1;
                        foreach (var site in catalog.Sites)
                        {
                            if (site.Village || site.City == null) continue;
                            float score = site.RiverScore * 4f + Mathf.Log10(1 + site.Population);
                            if (score > bestScore) { bestScore = score; best = site; }
                        }
                        Check(best != null, "a city to look at");
                        if (best == null) { Finish(outDir, 1); return; }
                        var started = EditorApplication.timeSinceStartup;
                        app.OpenCityPanorama(best, demo.DevelopmentAt(best.Key), catalog.Sites);
                        lines.Add($"CITY {best.Name} family={best.ArchitectureFamily ?? best.Family} era={CityViewBuilder.EraOf(best)} population={best.Population} river={best.RiverScore:0.00} open={(EditorApplication.timeSinceStartup - started) * 1000:0}ms");
                        Check(app.CityPanorama != null, "panorama window opens");
                        watched = best.City;
                        var steps = watched.GetGrowthSteps();
                        Check(steps != null && steps.Length == 7 && steps[6] > 0, "growth history is recorded on the city: " + (steps == null ? "none" : string.Join(",", steps)));
                        // draw the HUD into a texture so the window itself can be photographed
                        var panel = (PanelSettings)typeof(FlatWorldApp).GetField("panel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(app);
                        uiTarget = new RenderTexture(UiWidth, UiHeight, 24, RenderTextureFormat.ARGB32) { name = "CityViewVal UI" };
                        panel.targetTexture = uiTarget; panel.clearColor = true; panel.colorClearValue = new Color(0, 0, 0, 0);
                        stage = 1; era = 0; app.CityPanorama.Request(era); requestedAt = playStartedAt = EditorApplication.timeSinceStartup;
                        return;
                    }
                    case 1:
                    {
                        var window = app.CityPanorama;
                        if (window == null) { Check(false, "panorama window stays open"); Finish(outDir, 1); return; }
                        if (!window.Showing(era)) return;
                        lines.Add($"ERA {era} {CityViewBuilder.EraNames[era]} grown in {(EditorApplication.timeSinceStartup - requestedAt):0.0}s: {window.Facts}");
                        Check(window.Stage.VertexCount > 1000 && window.Stage.ModelCount >= window.Stage.BuildingCount, $"era {era}: meshes built ({window.Stage.VertexCount} vertices, {window.Stage.BuildingCount} buildings, {window.Stage.ModelCount} model instances)");
                        if (era == 0)
                        {
                            var sz = window.ModelSizes;
                            lines.Add($"SIZES house {sz.Width[(int)CityBuildingKind.House]:0.0}x{sz.Depth[(int)CityBuildingKind.House]:0.0} hall {sz.Width[(int)CityBuildingKind.Hall]:0.0}x{sz.Depth[(int)CityBuildingKind.Hall]:0.0} market {sz.Width[(int)CityBuildingKind.Market]:0.0}x{sz.Depth[(int)CityBuildingKind.Market]:0.0} workshop {sz.Width[(int)CityBuildingKind.Workshop]:0.0}x{sz.Depth[(int)CityBuildingKind.Workshop]:0.0} granary {sz.Width[(int)CityBuildingKind.Granary]:0.0}x{sz.Depth[(int)CityBuildingKind.Granary]:0.0} hut {sz.Width[(int)CityBuildingKind.Hut]:0.0}x{sz.Depth[(int)CityBuildingKind.Hut]:0.0}");
                        }
                        Clipping(window.Shown, era);
                        stage = 2; waitFrames = 2; return;
                    }
                    case 2:
                    {
                        var window = app.CityPanorama;
                        Save(window.Stage, Path.Combine(outDir, $"city-view-era{era}.png"));
                        // a low, turned close-up over the centre
                        window.Stage.Zoom(era >= 4 ? 16 : era == 0 ? 6 : 11); window.Stage.Orbit(32, -30);
                        stage = 3; waitFrames = 2; return;
                    }
                    case 3:
                    {
                        var window = app.CityPanorama;
                        Save(window.Stage, Path.Combine(outDir, $"city-view-era{era}-close.png"));
                        Check(window.Stage.DetailedBuckets > 0, $"era {era}: the close view draws the game's models ({window.Stage.DetailedBuckets} patches in detail)");
                        if (era == 3) SaveUi(Path.Combine(outDir, "city-view-window.png"));
                        // down among the houses
                        window.Stage.Zoom(era == 0 ? 5 : 8); window.Stage.Orbit(-18, -14);
                        stage = 4; waitFrames = 2; return;
                    }
                    case 4:
                    {
                        var window = app.CityPanorama;
                        Save(window.Stage, Path.Combine(outDir, $"city-view-era{era}-street.png"));
                        if (++era > 5) { Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1); return; }
                        window.Request(era); requestedAt = EditorApplication.timeSinceStartup;
                        stage = 1; return;
                    }
                }
            }
            catch (Exception ex)
            {
                failures++; lines.Add("EXCEPTION: " + ex);
                Finish(outDir, 1);
            }
        }

        // With the models' measured sizes: no two buildings of different lots overlap, none stands in a wall.
        static void Clipping(CityViewResult shown, int era)
        {
            var all = new List<(CityBuilding b, int lot)>();
            for (int l = 0; l < shown.Layout.Lots.Count; l++) foreach (var b in shown.Layout.Lots[l].Buildings) all.Add((b, l));
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < all.Count; i++)
            {
                long key = ((long)Mathf.FloorToInt((float)all[i].b.Centre.X / 90) << 32) ^ (uint)Mathf.FloorToInt((float)all[i].b.Centre.Y / 90);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(i);
            }
            int clashes = 0, inWall = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var (b, lot) = all[i];
                if (CityLayout.OnWall(shown.City, b.Footprint)) inWall++;
                int ci = Mathf.FloorToInt((float)b.Centre.X / 90), cj = Mathf.FloorToInt((float)b.Centre.Y / 90);
                for (int x = ci - 1; x <= ci + 1; x++)
                    for (int y = cj - 1; y <= cj + 1; y++)
                        if (grid.TryGetValue(((long)x << 32) ^ (uint)y, out var list))
                            foreach (int j in list)
                            {
                                if (j <= i) continue;
                                var (o, otherLot) = all[j];
                                if (otherLot == lot && b.Kind == CityBuildingKind.Rowhouse && o.Kind == CityBuildingKind.Rowhouse) continue;
                                if (CityGeometry.ConvexOverlap(b.Footprint, o.Footprint)) clashes++;
                            }
            }
            Check(clashes == 0 && inWall == 0, $"era {era}: no clipping with the measured model sizes ({all.Count} buildings, {clashes} overlapping pairs, {inWall} in a wall)");
        }

        static void Save(CityViewStage view, string path)
        {
            view.Tick();
            var rt = view.Texture; var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(false, false);
            RenderTexture.active = active;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            lines.Add("SHOT " + Path.GetFileName(path));
        }

        // The HUD over a plain backdrop: shows the window frame, title, stage picture, chips and facts line.
        static void SaveUi(string path)
        {
            if (!uiTarget) return;
            var active = RenderTexture.active; RenderTexture.active = uiTarget;
            var tex = new Texture2D(UiWidth, UiHeight, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, UiWidth, UiHeight), 0, 0); tex.Apply(false, false);
            RenderTexture.active = active;
            var px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                int k = 255 - px[i].a;
                px[i] = new Color32((byte)Math.Min(255, px[i].r + 46 * k / 255), (byte)Math.Min(255, px[i].g + 52 * k / 255), (byte)Math.Min(255, px[i].b + 60 * k / 255), 255);
            }
            tex.SetPixels32(px); tex.Apply(false, false);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            lines.Add("SHOT " + Path.GetFileName(path));
        }

        static void Finish(string outDir, int exitCode)
        {
            if (uiTarget) { uiTarget.Release(); UnityEngine.Object.DestroyImmediate(uiTarget); uiTarget = null; }
            SessionState.EraseString(Flag);
            EditorApplication.update -= Step;
            if (hookInstalled) { Application.logMessageReceived -= OnLog; hookInstalled = false; }
            lines.Add($"SUMMARY failures={failures} unityErrors={unityErrors} exit={exitCode}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            EditorApplication.Exit(exitCode);
        }
    }
}
#endif
