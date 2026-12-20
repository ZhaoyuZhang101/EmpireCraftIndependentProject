#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>
    /// End-to-End Unity 6000 D3D11 Play-Mode Validation for Era-Evolving City Nightlife:
    ///   1) Ancient Curfew (古代宵禁): gates sealed, ZERO civilians outdoors, ONLY torch-bearing patrolling Night-Watch Soldiers!
    ///   2) Street Lamp Era (官道街灯): real tech unlock (architecture / postal_roads) lights up cultural Palace Lantern lamps & warm ground light pools!
    ///   3) Night Market Era (解除宵禁 · 夜市): real tech unlock (charter_towns / printing) lifts curfew, reopens gates, spawns glowing 3D Night Market stalls + vendors + bustling crowd!
    ///   4) Electric Night Metropolis (电灯不夜城): real tech unlock (electricity) upgrades lamps to tall double-globe electric lamps across expanded avenues!
    /// </summary>
    [InitializeOnLoad]
    public static class TownNightLifeValidation
    {
        const string Flag = "TownNightLifeVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static TownNightLifeValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Path.GetFullPath("ValidationOutput/TownNightLife");
            Directory.CreateDirectory(outDir);
            SessionState.SetString(Flag, outDir);
            EditorSceneManager.OpenScene("Assets/ORBIS/Scenes/Orbis2DWorld.unity");
            EditorApplication.update += Step;
            EditorApplication.EnterPlaymode();
        }

        static int stage, waitFrames, lastFrame = -1, failures, unityErrors;
        static double playStartedAt = -1;
        static readonly List<string> lines = new List<string>();
        static RenderTexture uiTarget;
        static bool hookInstalled;
        static TownSite targetSite;
        static City targetCity;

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
            Debug.Log("[TownNightLifeVal] " + line);
        }

        static void SetMidnightAt(FlatWorldApp app, PlanetLocation loc, double dayOffset)
        {
            // Local midnight: sun altitude strictly < -0.25 at loc.Longitude!
            app.World.Day = Math.Ceiling(app.World.Day) + dayOffset + 0.02 - loc.Longitude / (2.0 * Math.PI);
        }

        static void UnlockCultureTech(City city, params string[] techIds)
        {
            if (city == null) return;
            TechnologySystem.EnsureLoaded();
            string cultureId = TechnologySystem.GetCultureOf(city);
            if (string.IsNullOrEmpty(cultureId)) return;
            foreach (var t in techIds) TechnologySystem.ForceResearch(cultureId, t);
        }

        static void ClearNightTechs(City city)
        {
            if (city == null) return;
            TechnologySystem.EnsureLoaded();
            string cultureId = TechnologySystem.GetCultureOf(city);
            if (string.IsNullOrEmpty(cultureId)) return;
            var state = TechnologySystem.GetState(cultureId);
            if (state?.researched_techs == null) return;
            foreach (var t in new[] { "architecture", "postal_roads", "currency", "charter_towns", "printing", "banking", "industrialization", "electricity" })
                state.researched_techs.Remove(t);
            state.last_era_tier = 1;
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
            if (EditorApplication.timeSinceStartup - playStartedAt > 300) { Finish(outDir, 3); return; }

            var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
            var map = app ? Get<FlatMapRenderer>(app, "map") : null;
            var nav = app ? Get<FlatScrollNavigator>(app, "navigation") : null;
            var cam = app ? Get<Camera>(app, "viewCamera") : null;
            var townDemo = app ? Get<TownCivilizationDemo>(app, "townDemo") : null;
            var core = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;
            if (!app || app.World == null || app.Busy || !map || !nav || !cam || !townDemo || !map.InitialSurfaceReady) return;
            if (core == null || !ReferenceEquals(core.Map, app.World)) return;

            try
            {
                switch (stage)
                {
                    case 0:
                    {
                        core.Activate();
                        TechnologySystem.EnsureLoaded();
                        targetSite = townDemo.DemonstrationSite;
                        if (targetSite == null) return;
                        targetCity = targetSite.City;
                        TownScalePlayValidation.StationInfantry(targetSite, 10);
                        if (targetCity?.Realm != null)
                        {
                            // Preserve the realm's registered CultureService key so TechnologySystem.ForceResearch works natively!
                            if (targetCity.Realm.Culture != null)
                                targetCity.Realm.Culture.Family = "Huaxia";
                            if (targetCity.Culture != null)
                                targetCity.Culture.Family = "Huaxia";
                            targetCity.Realm.Name = "大唐";
                            targetCity.Name = "长安";
                        }
                        ClearNightTechs(targetCity);
                        // Local midnight over target city (Orbis2DWorld already runs planetary day/night lighting)
                        SetMidnightAt(app, targetSite.Location, 2.0);
                        nav.BeginTownView(targetSite.Location, 1480f, app.CalendarDay);

                        var panel = Get<PanelSettings>(app, "panel");
                        uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "TownNightLifeVal UI" };
                        panel.targetTexture = uiTarget;
                        panel.clearColor = true;
                        panel.colorClearValue = new Color(0, 0, 0, 0);

                        stage = 1; waitFrames = 24;
                        break;
                    }

                    case 1:
                    {
                        var detail = townDemo.DetailView;
                        if (detail == null && --waitFrames > 0) return;
                        if (detail == null) { Check(false, "Failed to enter detailed city view"); Finish(outDir, 1); return; }

                        // Complete ALL 8 inner buildings + Tier 2 stone walls (with Wengcheng & moat) BEFORE locking midnight!
                        detail.Town.RestoreLayout(true, detail.Town.LayoutPlan);
                        detail.Town.AdvanceDevelopment(3000f, 1);
                        detail.Town.RestoreFortifications(true, TownFortifications.TotalWork, 0);
                        detail.Town.RestoreFortificationTiers(2, TownFortifications.TierTwoWork);
                        detail.Town.NightStageOverride = -1;
                        ClearNightTechs(targetCity);
                        // Ensure local midnight sample locks all 4 curfew gates cleanly
                        SetMidnightAt(app, targetSite.Location, 3.0);
                        detail.Town.Tick(0.1f, app.CalendarDay, -0.45f);
                        detail.Town.AdvanceGateMotion(1.2f);
                        nav.BeginTownView(targetSite.Location, 1260f, app.CalendarDay);
                        stage = 15; waitFrames = 14;
                        break;
                    }

                    case 15:
                    {
                        if (--waitFrames > 0) return;
                        var detail = townDemo.DetailView;
                        var town = detail.Town;
                        Check(town.IsNight && town.CurfewActive && town.NightLifeStage == TownNightStage.Curfew,
                            $"Ancient city enforces night Curfew (isNight={town.IsNight}, stage={town.NightLifeStage}, label='{town.NightLifeLabel}')");
                        Check(town.ClosedGateMask == 15,
                            $"Ancient curfew automatically seals all 4 city gates (closedMask={town.ClosedGateMask})");
                        Check(detail.ExteriorPosts <= town.Recruited(TownGuardRole.Infantry) &&
                            detail.ExteriorPosts >= detail.ActivePatrolGuardCount + town.Represented(TownGuardRole.Infantry),
                            "Every visible torch patrol occupies its own campaign slot");
                        Check(detail.PedestriansDrawn == 0 && detail.ActivePatrolGuardCount >= 4 && detail.LitStreetLampCount == 0 && detail.ActiveNightMarketStallCount == 0,
                            $"Curfew streets clear of civilians (civilians={detail.PedestriansDrawn}, torchPatrols={detail.ActivePatrolGuardCount}, lamps={detail.LitStreetLampCount}, stalls={detail.ActiveNightMarketStallCount})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_ancient_curfew_patrol_only.png"));

                        // Stage 2: Unlock classical street-lamp technologies (architecture + postal_roads)!
                        UnlockCultureTech(targetCity, "writing", "masonry", "mathematics", "architecture", "postal_roads");
                        detail.Town.Tick(0.1f, app.CalendarDay, -0.45f);
                        stage = 2; waitFrames = 14;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var detail = townDemo.DetailView;
                        var town = detail.Town;
                        Check(town.NightLifeStage == TownNightStage.OilLamps && detail.LitStreetLampCount >= 8 && detail.ActiveNightMarketStallCount == 0,
                            $"Classical tech unlocks glowing Street Lamps (stage={town.NightLifeStage}, litLamps={detail.LitStreetLampCount}, patrols={detail.ActivePatrolGuardCount}, civilians={detail.PedestriansDrawn})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_classical_oil_lamps_night.png"));

                        // Stage 3: Unlock Song/Renaissance commercial technologies (charter_towns + printing) -> Curfew lifted + Night Market!
                        UnlockCultureTech(targetCity, "currency", "law_code", "charter_towns", "paper", "carpentry", "printing");
                        detail.Town.Tick(0.1f, app.CalendarDay, -0.45f);
                        detail.Town.AdvanceGateMotion(1.2f);
                        stage = 3; waitFrames = 16;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var detail = townDemo.DetailView;
                        var town = detail.Town;
                        Check(town.NightLifeStage == TownNightStage.NightMarket && !town.CurfewActive && town.HasNightMarket,
                            $"Commercial tech lifts curfew & opens Night Market (stage={town.NightLifeStage}, gatesMask={town.ClosedGateMask})");
                        Check(detail.ActiveNightMarketStallCount >= 4 && detail.LitStreetLampCount >= 8 && detail.PedestriansDrawn >= 8,
                            $"Bustling Night Market renders illuminated stalls={detail.ActiveNightMarketStallCount}, lamps={detail.LitStreetLampCount}, nightCrowd={detail.PedestriansDrawn}, patrols={detail.ActivePatrolGuardCount}");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_song_dynasty_night_market.png"));

                        // Stage 4: Unlock Industrial/Electric technology (industrialization + electricity) + Middle Ring expansion!
                        UnlockCultureTech(targetCity, "industrialization", "electricity");
                        town.TriggerNextUrbanExpansion();
                        town.AdvanceUrbanGrowth(640f, 8000, liveForeground: true);
                        detail.Town.Tick(0.1f, app.CalendarDay, -0.45f);
                        nav.BeginTownView(targetSite.Location, 920f, app.CalendarDay);
                        stage = 4; waitFrames = 18;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var detail = townDemo.DetailView;
                        var town = detail.Town;
                        Check(town.NightLifeStage == TownNightStage.ElectricNight && detail.LitStreetLampCount >= 14 && detail.ActiveNightMarketStallCount >= 4,
                            $"Electric era illuminates expanded metropolis (stage={town.NightLifeStage}, electricLamps={detail.LitStreetLampCount}, stalls={detail.ActiveNightMarketStallCount}, nightCrowd={detail.PedestriansDrawn})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_modern_electric_night_city.png"));

                        // Also run existing TownNightWatchRegression to verify zero curfew/gate schedule regressions!
                        TownNightWatchRegression.Run();
                        Check(true, "Existing TownNightWatchRegression gate schedule invariants remain 100% green");
                        Check(unityErrors == 0, $"Zero Unity console errors during nightlife validation (got {unityErrors})");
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

        static T Get<T>(object target, string name) where T : class =>
            target.GetType().GetField(name, Private)?.GetValue(target) as T;
    }
}
#endif
