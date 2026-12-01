#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// End-to-End Unity 6000 D3D11 Play-Mode Validation for:
    ///   1) Core town regressions (districts, fortifications, development, courtyard paving)
    ///   2) Area-coupled street crowd scaling (strictly more visible citizens as internal area grows, constant census)
    ///   3) Cities: Skylines-style time-driven outward urban sprawl & 3 historical periods of concentric city walls
    ///   4) 240-citizen silhouette ID readback encoding, v7 save/restore round-trip, and siege outer-gate sealing
    /// </summary>
    [InitializeOnLoad]
    public static class UrbanGrowthAndCrowdValidation
    {
        const string Flag = "UrbanGrowthVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static UrbanGrowthAndCrowdValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecUrbanOut") ?? Path.GetFullPath("ValidationOutput/UrbanGrowth");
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
        static TownSite targetSite;
        static TownSettlement targetTown;
        static float era1Area, era2Area, era3Area;
        static int era1Crowd, era2Crowd, era3Crowd;

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                unityErrors++;
                lines.Add($"UNITY_{type}: {condition}");
            }
        }

        static void Check(bool cond, string label)
        {
            if (cond) lines.Add("PASS: " + label);
            else { failures++; lines.Add("FAIL: " + label); }
        }

        static T Get<T>(object obj, string name) =>
            (T)obj.GetType().GetField(name, Private).GetValue(obj);

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!EditorApplication.isPlaying) return;
            if (!hookInstalled) { Application.logMessageReceived += OnLog; hookInstalled = true; }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (playStartedAt < 0) playStartedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - playStartedAt > 180.0)
            {
                failures++;
                lines.Add($"TIMEOUT at stage={stage}");
                Finish(outDir, 1);
                return;
            }
            if (waitFrames > 0) { waitFrames--; return; }

            try
            {
                var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
                if (!app) return;
                var nav = app.Navigation;
                var cam = Get<Camera>(app, "viewCamera");
                var demo = UnityEngine.Object.FindFirstObjectByType<TownCivilizationDemo>();

                switch (stage)
                {
                    case 0:
                    {
                        var core = EmpireWorld.Current;
                        if (core == null || core.Cities.Count < 2 || demo == null || demo.DemonstrationSite == null || !nav || !cam)
                            return;

                        RunOfflineRegressions();
                        SetupTargetCity(app, nav, demo, core);
                        stage = 1;
                        waitFrames = 14;
                        break;
                    }
                    case 1:
                    {
                        // Shot 1: Era 1 Inner Wall (constant pop=5000, compact inner area)
                        if (demo.DetailView == null || demo.DetailView.Site.Key != targetSite.Key || demo.DetailView.Actors == null)
                        {
                            FocusTownSunlit(app, nav, targetSite, 1180f);
                            waitFrames = 6;
                            return;
                        }
                        var view = demo.DetailView;
                        era1Area = targetTown.InternalAreaSqM;
                        era1Crowd = view.PedestrianCount;
                        lines.Add($"ERA1: area={era1Area:F1}m2 wallEras={targetTown.ActiveWallEraCount} completedEras={targetTown.CompletedWallEraCount} streetCrowd={era1Crowd} drawn={view.PedestriansDrawn} total={era1Crowd + view.Actors.Length}");
                        Check(targetTown.ActiveWallEraCount == 1 && targetTown.CompletedWallEraCount == 1, "Era 1 inner wall completed cleanly");
                        Check(era1Area >= 800f && era1Area <= 950f, $"Era 1 internal area matches core wall ({era1Area:F1} m2)");
                        Check(era1Crowd >= 25 && era1Crowd <= 65, $"Era 1 area-coupled crowd in expected range ({era1Crowd})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_era1_inner_wall.png"));

                        // Advance game calendar time so Middle Ring suburbs & Era 2 Middle Wall complete cleanly (before Outer Ring)!
                        AdvanceTimeUnbound(app, demo, nav, targetSite, targetTown, daylightSeconds: 610f);
                        FocusTownSunlit(app, nav, targetSite, 820f);
                        stage = 2;
                        waitFrames = 16;
                        break;
                    }
                    case 2:
                    {
                        // Shot 2: Era 2 Two-Wall City (Era 1 old inner wall + Era 2 middle wall + 24 blocks)
                        if (demo.DetailView == null || demo.DetailView.Site.Key != targetSite.Key)
                        {
                            FocusTownSunlit(app, nav, targetSite, 820f);
                            waitFrames = 6;
                            return;
                        }
                        var view = demo.DetailView;
                        era2Area = targetTown.InternalAreaSqM;
                        era2Crowd = view.PedestrianCount;
                        lines.Add($"ERA2: area={era2Area:F1}m2 wallEras={targetTown.ActiveWallEraCount} completedEras={targetTown.CompletedWallEraCount} midLots={targetTown.CountCompletedExpansionLots(1)}/{targetTown.CountDryExpansionLots(1)} streetCrowd={era2Crowd} drawn={view.PedestriansDrawn}");
                        Check(targetTown.ActiveWallEraCount == 2 && targetTown.CompletedWallEraCount == 2, "Era 2 middle wall built around expanding suburbs");
                        Check(era2Area > era1Area * 1.85f && era2Area < 3600f, $"Era 2 area grew dramatically over Era 1 ({era1Area:F1} -> {era2Area:F1} m2)");
                        Check(era2Crowd > era1Crowd * 1.80f, $"Era 2 street crowd scaled up with internal area at constant population ({era1Crowd} -> {era2Crowd})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_era2_middle_wall.png"));

                        // Advance partially into Era 3 so Outer Ring scaffolding & partial Era 3 wall are visibly rising!
                        AdvanceTimeUnbound(app, demo, nav, targetSite, targetTown, daylightSeconds: 185f);
                        FocusTownSunlit(app, nav, targetSite, 790f);
                        stage = 3;
                        waitFrames = 16;
                        break;
                    }
                    case 3:
                    {
                        // Shot 3: Cities: Skylines mid-construction (Outer Ring lots & Era 3 Outer Wall actively under construction with scaffolding!)
                        if (demo.DetailView == null || demo.DetailView.Site.Key != targetSite.Key)
                        {
                            FocusTownSunlit(app, nav, targetSite, 790f);
                            waitFrames = 6;
                            return;
                        }
                        var view = demo.DetailView;
                        float midEra3Area = targetTown.InternalAreaSqM;
                        int midEra3Crowd = view.PedestrianCount;
                        float r3Prog = targetTown.ExpansionRings[1].Progress;
                        lines.Add($"ERA3_BUILDING: area={midEra3Area:F1}m2 wallEras={targetTown.ActiveWallEraCount} r3Prog={r3Prog:P0} outerLots={targetTown.CountCompletedExpansionLots(2)}/{targetTown.CountDryExpansionLots(2)} streetCrowd={midEra3Crowd}");
                        Check(targetTown.UrbanExpansionTier == 2 && r3Prog > 0.05f && r3Prog < 0.99f, $"Outer ring & Era 3 wall actively under construction ({r3Prog:P0})");
                        Check(midEra3Area > era2Area, $"Area grew continuously during Outer Ring construction ({era2Area:F1} -> {midEra3Area:F1} m2)");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_era3_building_scaffolding.png"));

                        // Finish Era 3 Grand Outer Wall & outer metropolis blocks!
                        AdvanceTimeUnbound(app, demo, nav, targetSite, targetTown, daylightSeconds: 700f);
                        FocusTownSunlit(app, nav, targetSite, 785f);
                        stage = 4;
                        waitFrames = 18;
                        break;
                    }
                    case 4:
                    {
                        // Shot 4: Full 3-Period Walled Metropolis overview (all 3 wall eras visible simultaneously!)
                        if (demo.DetailView == null || demo.DetailView.Site.Key != targetSite.Key)
                        {
                            FocusTownSunlit(app, nav, targetSite, 785f);
                            waitFrames = 6;
                            return;
                        }
                        var view = demo.DetailView;
                        era3Area = targetTown.InternalAreaSqM;
                        era3Crowd = view.PedestrianCount;
                        lines.Add($"ERA3_COMPLETE: area={era3Area:F1}m2 wallEras={targetTown.ActiveWallEraCount} completedEras={targetTown.CompletedWallEraCount} outerLots={targetTown.CountCompletedExpansionLots(2)}/{targetTown.CountDryExpansionLots(2)} streetCrowd={era3Crowd} drawn={view.PedestriansDrawn} batches={view.PedestrianSubmissions}");
                        Check(targetTown.ActiveWallEraCount == 3 && targetTown.CompletedWallEraCount == 3, "All three historical city wall eras coexist in the same metropolis");
                        Check(era3Area > era2Area * 1.45f, $"Era 3 area expanded further beyond Era 2 ({era2Area:F1} -> {era3Area:F1} m2)");
                        Check(era3Crowd > era2Crowd * 1.40f && era3Crowd <= TownCrowdPopulation.Capacity,
                            $"Era 3 area-coupled crowd scaled proportionally at constant pop=5000 ({era1Crowd} -> {era2Crowd} -> {era3Crowd})");
                        Check(view.PedestrianSubmissions <= 4, $"GPU instancing kept dense 200+ crowd in <=4 submissions ({view.PedestrianSubmissions})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_era3_three_wall_metropolis.png"));

                        // Shot 5: Close-up along South-East axis framing all 3 distinct wall eras + bustling boulevards!
                        var seMidpoint = targetSite.Offset(new Vector2(20.5f, -15.5f));
                        nav.BeginTownView(seMidpoint, 1280f, app.CalendarDay);
                        stage = 5;
                        waitFrames = 14;
                        break;
                    }
                    case 5:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_era3_three_walls_closeup.png"));

                        // Shot 6: Slightly wider regional view (~520 px/tile) showing all 3 concentric wall rings cleanly!
                        nav.BeginTownView(targetSite.Location, 520f, app.CalendarDay);
                        stage = 6;
                        waitFrames = 12;
                        break;
                    }
                    case 6:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_era3_regional_three_rings.png"));
                        Finish(outDir, failures == 0 && unityErrors == 0 ? 0 : 1);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                failures++;
                lines.Add("EXCEPTION: " + ex);
                Finish(outDir, 1);
            }
        }

        static void RunOfflineRegressions()
        {
            TownDistrictLayoutRegression.Run();
            Check(true, "TownDistrictLayoutRegression passed");
            TownFortificationRegression.Run();
            Check(true, "TownFortificationRegression passed");
            TownDevelopmentRegression.Run();
            Check(true, "TownDevelopmentRegression passed");
            TownGroundRegression.Run();
            Check(true, "TownGroundRegression passed");

            // Verify 252 unique silhouette readback colors round-trip without a single collision
            var seen = new HashSet<int>();
            bool allReadbackOk = true;
            int totalSlots = TownCrowdPopulation.Capacity + TownSettlement.MaxCrew;
            for (int id = 0; id < totalSlots; id++)
            {
                var col = HanTownVillager.StreetArt.ReadbackColor(id);
                int packed = (col.r << 16) | (col.g << 8) | col.b;
                if (!seen.Add(packed) || !HanTownVillager.StreetArt.TryDecodeReadbackId(col, totalSlots, 0, out int decoded) || decoded != id)
                {
                    allReadbackOk = false;
                    break;
                }
            }
            Check(allReadbackOk && seen.Count == totalSlots, $"ReadbackColor 0..{totalSlots - 1} round-trip collision-free");

            // Verify purely area-driven crowd monotonicity at identical population
            int cSmall = TownCrowdPopulation.StreetCount(false, 5000, 12, false, 450f);
            int cEra1 = TownCrowdPopulation.StreetCount(false, 5000, 12, false, 847f);
            int cEra2 = TownCrowdPopulation.StreetCount(false, 5000, 12, false, 2402f);
            int cEra3 = TownCrowdPopulation.StreetCount(false, 5000, 12, false, 4880f);
            Check(cSmall < cEra1 && cEra1 < cEra2 && cEra2 < cEra3 && cEra3 <= TownCrowdPopulation.Capacity,
                $"Monotonic area->crowd scaling at pop=5000: {cSmall} < {cEra1} < {cEra2} < {cEra3}");

            // Verify v7 Save/Restore round-trip with 3-era expansion + 200+ street residents (no sbyte overflow!)
            var sim = new TownSettlement("三城垣测", Vector2.zero, true, false, 77);
            sim.AdvanceDevelopment(9000, 5000);
            Check(sim.ActiveWallEraCount == 3 && sim.CompletedWallEraCount == 3, "Offscreen time progression grew town from core to 3 completed wall eras");
            for (int slot = 0; slot < 210; slot++)
                sim.RegisterStreetResident(TownSettlement.MaxCrew + slot, "市民" + slot, 24 + (slot % 30), (slot & 1) != 0, "商贾");
            sim.RegisterStreetHouseholds();
            sim.SyncExpansionSiegeGates(true);
            Check(sim.ExpansionRings[0].GateClosed(0) && sim.ExpansionRings[1].GateClosed(2), "Siege blockade seals outer expansion ring gates");
            sim.SyncExpansionSiegeGates(false);

            byte[] saved = sim.CaptureWork();
            var restored = new TownSettlement("读档测", Vector2.zero, false, false, 77);
            restored.RestoreWork(saved);
            Check(restored.ActiveWallEraCount == 3 && restored.CompletedWallEraCount == 3 &&
                  Mathf.Abs(restored.InternalAreaSqM - sim.InternalAreaSqM) < 1f &&
                  restored.StreetRecord(TownSettlement.MaxCrew + 195)?.Name == "市民195",
                "v7 Save/Restore preserves all 3 wall eras, internal area, and >127 street register IDs");
            // Truncated payload must not mutate restored state
            restored.RestoreWork(saved.Take(saved.Length - 7).ToArray());
            Check(restored.ActiveWallEraCount == 3, "Truncated v7 save payload rejected cleanly");
        }

        static void SetupTargetCity(FlatWorldApp app, FlatScrollNavigator nav, TownCivilizationDemo demo, EmpireWorld core)
        {
            var catalog = new TownSiteCatalog(core);
            catalog.Refresh();
            // Pick a dry inland non-camp city with maximum buildable space across all 3 rings so all 3 concentric walls shine!
            TownSite best = null;
            int bestDryScore = -1;
            foreach (var site in catalog.Sites)
            {
                if (site.Village || site.City == null || TownArchitecture.CampWallStyle(site.ArchitectureFamily)) continue;
                var st = demo.DevelopmentAt(site.Key);
                st.EnsureExpansionSurvey();
                int dryScore = st.CountDryExpansionLots(1) + st.CountDryExpansionLots(2);
                for (int r = 0; r < st.ExpansionRings.Length; r++)
                    dryScore += Mathf.RoundToInt(st.ExpansionRings[r].DryFraction * 20f);
                if (dryScore > bestDryScore) { bestDryScore = dryScore; best = site; }
            }
            targetSite = best ?? demo.DemonstrationSite;
            targetTown = demo.DevelopmentAt(targetSite.Key);
            targetSite.City.Population = 5000;

            // Start clean at completed Era 1 Inner Wall (0 expansion yet)
            targetTown.RestartFromHall();
            targetTown.AdvanceDevelopment(240, 5000);
            if (!targetTown.FortificationsStarted) targetTown.StartFortifications();
            targetTown.AdvanceFortifications(TownFortifications.TotalWork);

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "UrbanGrowthVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);

            app.SetFieldSaveTestPause(true);
            FocusTownSunlit(app, nav, targetSite, 1180f);
        }

        static void AdvanceTimeUnbound(FlatWorldApp app, TownCivilizationDemo demo, FlatScrollNavigator nav,
            TownSite site, TownSettlement town, float daylightSeconds)
        {
            // Step cleanly out of detail view (zoom 160 < detailLimit) and advance development once cleanly,
            // synchronizing DevelopmentDay so subsequent FocusTownSunlit does not double-count the elapsed interval!
            nav.BeginTownView(site.Location, 160f, app.CalendarDay);
            demo.Tick(0.016f, false, true, true, Vector3.up);
            town.AdvanceDevelopment(daylightSeconds, site.Population);
            app.World.Day += daylightSeconds / FlatWorldApp.CalendarSecondsPerDay;
            town.DevelopmentDay = app.CalendarDay;
        }

        static void FocusTownSunlit(FlatWorldApp app, FlatScrollNavigator nav, TownSite site, float pixelsPerTile)
        {
            // Set local solar noon so buildings, walls, and shadows look crisp and sunlit
            app.World.Day = Math.Ceiling(app.World.Day) + 0.50 - site.Location.Longitude / (Math.PI * 2.0);
            if (targetTown != null) targetTown.DevelopmentDay = app.CalendarDay;
            nav.BeginTownView(site.Location, pixelsPerTile, app.CalendarDay);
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
            lines.Add($"SUMMARY failures={failures} unityErrors={unityErrors} exit={exitCode}");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), lines);
            if (uiTarget) { uiTarget.Release(); UnityEngine.Object.DestroyImmediate(uiTarget); uiTarget = null; }
            EditorApplication.Exit(exitCode);
        }
    }
}
#endif
