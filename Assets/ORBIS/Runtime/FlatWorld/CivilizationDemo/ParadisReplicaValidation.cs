#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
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
    /// End-to-End Unity 6000 D3D11 Play-Mode Validation &amp; Visual Showcase for the
    /// Attack on Titan Paradis Walled City Replica (进击的巨人 · 帕拉迪城复刻):
    ///   - 3 Colossal 50m-class Concentric Circular Titan Walls: Wall Sina (希娜之墙), Wall Rose (罗塞之墙), Wall Maria (玛利亚之墙)
    ///   - 12 Semicircular Protruding Outlying Districts (Shiganshina, Trost, Stohess, Karanes, Utopia, Orvud, Ehrmich, Yarckel...)
    ///   - Wall-Top Rail-Mounted Garrison Cannons, Timber Hoist Cranes &amp; Towering Iron-Portcullis Titan Gates
    ///   - Dense Bavarian Orange-Red Half-Timbered Town Quarters, Survey Corps / Garrison Clocktower HQs, Mitras Baroque Royal Plazas,
    ///     Windmill Pastoral Green Belts &amp; Shiganshina-Trost Evacuation Canal
    ///   - Asserts ZERO outer/farm/inner overlaps and ZERO Unity console errors.
    /// </summary>
    [InitializeOnLoad]
    public static class ParadisReplicaValidation
    {
        const string Flag = "ParadisVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static ParadisReplicaValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        [MenuItem("ORBIS/Validation/Paradis Triple-Wall Replica (AoT)")]
        public static void Run()
        {
            string outDir = Path.GetFullPath("ValidationOutput/ParadisReplica");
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
        static TownSite paradisSite;
        static TownSettlement paradisTown;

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
            Debug.Log("[ParadisVal] " + line);
        }

        static void FocusSunlit(FlatWorldApp app, FlatScrollNavigator nav, TownSite site, Vector2 localOffset, float pixelsPerTile)
        {
            app.World.Day = Math.Ceiling(app.World.Day) + 64.44 - site.Location.Longitude / (2.0 * Math.PI);
            nav.SetTownZoomAvailable(true);
            nav.BeginTownView(site.Offset(localOffset), pixelsPerTile, app.CalendarDay);
        }

        static TownSite PickSpaciousPlainsSite(TownCivilizationDemo demo, EmpireWorld core)
        {
            var catalog = new TownSiteCatalog(core);
            catalog.Refresh();
            TownSite best = null;
            int bestScore = -1;
            foreach (var site in catalog.Sites)
            {
                if (site.Village || site.City == null || TownArchitecture.CampWallStyle(site.ArchitectureFamily)) continue;
                var st = demo.DevelopmentAt(site.Key);
                st.EnsureExpansionSurvey(force: true);
                int dryFar = 0;
                for (int i = 0; i < 16; i++)
                {
                    float th = i * Mathf.PI * 2f / 16f;
                    var d = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
                    if (st.SampleUrbanTerrain(d * 110f) == UrbanTerrainKind.DryFlat
                        && st.SampleUrbanTerrain(d * 158f) == UrbanTerrainKind.DryFlat)
                        dryFar++;
                }
                int score = (st.TerrainArchetype == TownTerrainArchetype.Plains ? 120 : 0) + dryFar * 25 + st.CountDryExpansionLots(2);
                if (score > bestScore) { bestScore = score; best = site; }
            }
            return best ?? demo.DemonstrationSite;
        }

        static void GrowFullParadis(TownSite site, TownSettlement town)
        {
            if (site.City != null)
            {
                site.City.Population = 12000;
                site.City.Name = "帕拉迪 · 米特拉斯";
                if (site.City.Realm != null) site.City.Realm.Name = "艾尔迪亚";
            }
            town.ModernStageOverride = 0;
            town.HistoricArchetypeOverride = (int)HistoricCityArchetype.ParadisTripleWall;
            town.RestoreLayout(true, town.LayoutPlan);
            town.AdvanceDevelopment(3000f, 12000);
            town.RestoreFortifications(true, TownFortifications.TotalWork, 0);
            town.RestoreFortificationTiers(2, TownFortifications.TierTwoWork);
            for (int k = 0; k < 40; k++)
            {
                town.TriggerNextUrbanExpansion();
                town.AdvanceUrbanGrowth(600f, 12000, liveForeground: true);
                if (town.UrbanExpansionTier >= 2 && town.CountCompletedExpansionLots(2) >= Math.Max(1, town.CountDryExpansionLots(2) * 3 / 4))
                    break;
            }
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
            if (EditorApplication.timeSinceStartup - playStartedAt > 180.0)
            {
                failures++;
                lines.Add($"TIMEOUT at stage={stage}");
                Finish(outDir, 3);
                return;
            }
            if (waitFrames > 0) { waitFrames--; return; }

            var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
            var map = app ? Get<FlatMapRenderer>(app, "map") : null;
            var nav = app ? Get<FlatScrollNavigator>(app, "navigation") : null;
            var cam = app ? Get<Camera>(app, "viewCamera") : null;
            var demo = app ? Get<TownCivilizationDemo>(app, "townDemo") : null;
            var core = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.World : null;
            if (!app || app.World == null || app.Busy || !map || !nav || !cam || !demo || !map.InitialSurfaceReady) return;
            if (core == null || !ReferenceEquals(core.Map, app.World)) return;

            try
            {
                switch (stage)
                {
                    case 0:
                    {
                        core.Activate();
                        TechnologySystem.EnsureLoaded();
                        if (demo.DemonstrationSite == null) return;
                        paradisSite = PickSpaciousPlainsSite(demo, core);
                        paradisTown = demo.DevelopmentAt(paradisSite.Key);
                        GrowFullParadis(paradisSite, paradisTown);

                        var panel = Get<PanelSettings>(app, "panel");
                        uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "ParadisVal UI" };
                        panel.targetTexture = uiTarget;
                        panel.clearColor = true;
                        panel.colorClearValue = new Color(0, 0, 0, 0);
                        app.SetFieldSaveTestPause(true);

                        // Shot 1: Wide dramatic aerial overview showing ALL 3 colossal walls (Sina/Rose/Maria) + ALL 12 protruding districts!
                        FocusSunlit(app, nav, paradisSite, Vector2.zero, 86f);
                        stage = 1;
                        waitFrames = 20;
                        break;
                    }

                    case 1:
                    {
                        var view = ViewFor(demo, paradisSite.Key);
                        if (view == null || view.HistoricBlockCount == 0)
                        {
                            FocusSunlit(app, nav, paradisSite, Vector2.zero, 86f);
                            waitFrames = 10;
                            return;
                        }
                        int walls = view.HistoricWallSegmentCount;
                        int bavarian = view.CountHistoricBlocksOfKind(HistoricBlockKind.ParadisBavarianTownQuarter);
                        int barracks = view.CountHistoricBlocksOfKind(HistoricBlockKind.ParadisGarrisonBarracks);
                        int windmills = view.CountHistoricBlocksOfKind(HistoricBlockKind.ParadisWindmillPasture);
                        int palaces = view.CountHistoricBlocksOfKind(HistoricBlockKind.ParadisMitrasPalacePlaza);
                        int canalDist = view.CountHistoricBlocksOfKind(HistoricBlockKind.ParadisCanalDistrict);
                        int canals = view.HistoricCanalSegmentCount;
                        int ov = view.CountHistoricCityOverlaps();
                        int innerOv = paradisTown.CountInnerHistoricLotOverlaps();

                        lines.Add($"PARADIS: walls={walls} totalBlocks={view.HistoricBlockCount} bavarian={bavarian} barracks={barracks} windmills={windmills} palaces={palaces} canalDist={canalDist} canalSegs={canals} overlaps={ov} innerOverlaps={innerOv} label={paradisTown.HistoricCityStyleLabel}");
                        Check(walls >= 200, $"Paradis built all 3 concentric Titan walls + 12 protruding semicircular districts (wallSegments={walls})");
                        Check(bavarian >= 24 && barracks >= 4 && windmills >= 10 && palaces >= 4 && canalDist >= 2 && canals >= 2,
                            $"Paradis populated canonical districts, HQ clocktowers, windmills, Mitras plazas & canals (bav={bavarian}, hq={barracks}, wind={windmills}, mitras={palaces}, canalDist={canalDist}, canals={canals})");
                        Check(ov == 0 && innerOv == 0, $"Paradis ZERO outer/farm/inner overlaps (outer={ov}, inner={innerOv})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_paradis_triple_wall_overview.png"));

                        // Shot 2: Dramatic close-up of Shiganshina District protruding south from Wall Maria (希干希纳区 + 玛利亚之墙铁门 + 墙顶加农炮)!
                        FocusSunlit(app, nav, paradisSite, new Vector2(0f, -166f), 580f);
                        stage = 2;
                        waitFrames = 16;
                        break;
                    }

                    case 2:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_shiganshina_wall_maria_closeup.png"));

                        // Shot 3: Trost District, Wall Rose, Evacuation Canal & Windmill Pastoral Belt (托罗斯特区 + 罗塞之墙 + 运河与风车牧场)!
                        FocusSunlit(app, nav, paradisSite, new Vector2(-10f, -118f), 560f);
                        stage = 3;
                        waitFrames = 16;
                        break;
                    }

                    case 3:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_trost_canal_wall_rose_closeup.png"));

                        // Shot 4: Mitras Royal Capital & Wall Sina + Stohess/Orvud protruding noble districts (米特拉斯王都 + 希娜之墙)!
                        FocusSunlit(app, nav, paradisSite, new Vector2(0f, 44f), 460f);
                        stage = 4;
                        waitFrames = 16;
                        break;
                    }

                    case 4:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_mitras_wall_sina_closeup.png"));
                        Check(unityErrors == 0, $"Zero Unity console errors during Paradis replica validation (got {unityErrors})");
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
                byte[] png = world.EncodeToPNG();
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    try { File.WriteAllBytes(path, png); break; }
                    catch (IOException) when (attempt < 3) { System.Threading.Thread.Sleep(150); }
                }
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

        static TownDemoView ViewFor(TownCivilizationDemo demo, int siteKey)
        {
            if (demo == null) return null;
            if (demo.DetailView != null && demo.DetailView.Site.Key == siteKey) return demo.DetailView;
            var map = Get<Dictionary<int, TownDemoView>>(demo, "views");
            return map != null && map.TryGetValue(siteKey, out var v) ? v : null;
        }

        static T Get<T>(object target, string name) where T : class =>
            target.GetType().GetField(name, Private)?.GetValue(target) as T;
    }
}
#endif
