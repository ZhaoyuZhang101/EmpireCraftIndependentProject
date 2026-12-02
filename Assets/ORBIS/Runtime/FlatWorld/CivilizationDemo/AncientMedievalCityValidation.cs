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
    /// End-to-End Unity 6000 D3D11 Play-Mode Validation &amp; Visual Gallery for Ancient &amp; Medieval Great Cities:
    ///   1) Tang Chang'an (唐代长安 · 棋盘里坊 · 朱雀大街 · 东西市 · 大雁塔 · 曲江池)
    ///   2) Song Lin'an / Bianjing (宋代临安 · 临街商肆御街 · 城内漕河 · 虹桥 · 瓦子勾栏 · 白墙黛瓦水巷)
    ///   3) Byzantine Constantinople (君士坦丁堡 · 梅塞列柱大道Y形分叉 · 君士坦丁圆广场 · 圣索菲亚穹顶教堂 · 大竞技场 · 双重狄奥多西墙)
    ///   4) Abbasid Round City of Baghdad (巴格达圆城 · 同心圆环街 · 四向穹顶巴扎 · 大清真寺 · 金顶四门)
    ///   5) Medieval European Walled Burg (欧陆城邦 · 放射环状石街 · 哥特双塔教堂 · 市政集市广场 · 领主石堡 · 半木构街屋)
    ///   6) AI Autonomous Terrain-Adaptive Great City (HistoricArchetypeOverride = -1 on real coastal/riverfront geography)
    /// Asserts authentic signature structures, zero block/road/canal/wall overlaps (CountHistoricCityOverlaps == 0), and zero Unity errors.
    /// </summary>
    [InitializeOnLoad]
    public static class AncientMedievalCityValidation
    {
        const string Flag = "AncientCityVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static AncientMedievalCityValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        [MenuItem("ORBIS/Validation/Ancient & Medieval Great Cities")]
        public static void Run()
        {
            string outDir = Path.GetFullPath("ValidationOutput/AncientMedievalCity");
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
        static TownSite plainsSite, terrainSite;
        static TownSettlement plainsTown, terrainTown;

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
            Debug.Log("[AncientCityVal] " + line);
        }

        static void FocusSunlit(FlatWorldApp app, FlatScrollNavigator nav, TownSite site, Vector2 localOffset, float pixelsPerTile)
        {
            // Bright crisp mid-morning sunlight so roofs, courtyards, canals, domes & shadows read cleanly
            app.World.Day = Math.Ceiling(app.World.Day) + 64.44 - site.Location.Longitude / (2.0 * Math.PI);
            nav.SetTownZoomAvailable(true);
            nav.BeginTownView(site.Offset(localOffset), pixelsPerTile, app.CalendarDay);
        }

        static void GrowToHistoricMetropolis(TownSite site, TownSettlement town)
        {
            if (site.City != null) site.City.Population = 8500;
            town.ModernStageOverride = 0; // Keep firmly in Ancient/Medieval era
            town.RestoreLayout(true, town.LayoutPlan);
            town.AdvanceDevelopment(3000f, 8500);
            town.RestoreFortifications(true, TownFortifications.TotalWork, 0);
            town.RestoreFortificationTiers(2, TownFortifications.TierTwoWork);
            for (int k = 0; k < 40; k++)
            {
                town.TriggerNextUrbanExpansion();
                town.AdvanceUrbanGrowth(600f, 8500, liveForeground: true);
                if (town.UrbanExpansionTier >= 2 && town.CountCompletedExpansionLots(2) >= Math.Max(1, town.CountDryExpansionLots(2) * 3 / 4))
                    break;
            }
        }

        static void PickShowcaseSites(TownCivilizationDemo demo, EmpireWorld core)
        {
            var catalog = new TownSiteCatalog(core);
            catalog.Refresh();

            TownSite bestPlains = null, bestTerrain = null;
            int bestPlainsScore = -1, bestTerrainScore = -1;
            foreach (var site in catalog.Sites)
            {
                if (site.Village || site.City == null || TownArchitecture.CampWallStyle(site.ArchitectureFamily)) continue;
                var st = demo.DevelopmentAt(site.Key);
                st.EnsureExpansionSurvey(force: true);
                st.EnsureHistoricCityPlan(force: true);

                // Count 360° dry reach at 105m for the spacious plains showcase site
                int dryFar = 0;
                for (int i = 0; i < 16; i++)
                {
                    float th = i * Mathf.PI * 2f / 16f;
                    if (st.SampleUrbanTerrain(new Vector2(Mathf.Cos(th), Mathf.Sin(th)) * 105f) == UrbanTerrainKind.DryFlat)
                        dryFar++;
                }
                int pScore = (st.TerrainArchetype == TownTerrainArchetype.Plains ? 100 : 0)
                    + (site.ArchitectureFamily != null && site.ArchitectureFamily.IndexOf("Huaxia", StringComparison.OrdinalIgnoreCase) >= 0 ? 45 : 0)
                    + dryFar * 15 + st.CountDryExpansionLots(2);
                if (pScore > bestPlainsScore) { bestPlainsScore = pScore; bestPlains = site; }

                // Pick a distinct real coastal/riverfront city with BOTH water AND generous inland buildable room for AI terrain adaptation!
                if (bestPlains == null || site.Key != bestPlains.Key)
                {
                    bool interestingTerrain = st.TerrainArchetype == TownTerrainArchetype.Coastal
                        || st.TerrainArchetype == TownTerrainArchetype.Riverfront
                        || st.TerrainArchetype == TownTerrainArchetype.Mountain;
                    int tScore = (interestingTerrain ? 120 : 0)
                        + (st.HistoricHasHarborFront ? 40 : 0)
                        + Mathf.Min(dryFar, 12) * 10
                        + st.CountDryExpansionLots(2);
                    if (tScore > bestTerrainScore) { bestTerrainScore = tScore; bestTerrain = site; }
                }
            }

            plainsSite = bestPlains ?? demo.DemonstrationSite;
            terrainSite = (bestTerrain != null && bestTerrain.Key != plainsSite.Key) ? bestTerrain : plainsSite;
            plainsTown = demo.DevelopmentAt(plainsSite.Key);
            terrainTown = demo.DevelopmentAt(terrainSite.Key);

            GrowToHistoricMetropolis(plainsSite, plainsTown);
            if (terrainTown != plainsTown) GrowToHistoricMetropolis(terrainSite, terrainTown);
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
            if (EditorApplication.timeSinceStartup - playStartedAt > 240.0)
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
                        PickShowcaseSites(demo, core);

                        var panel = Get<PanelSettings>(app, "panel");
                        uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "AncientCityVal UI" };
                        panel.targetTexture = uiTarget;
                        panel.clearColor = true;
                        panel.colorClearValue = new Color(0, 0, 0, 0);

                        app.SetFieldSaveTestPause(true);

                        // 1) Tang Chang'an Fang-Shi Checkerboard (140f wide aerial frames ENTIRE ±105m outer wall & 108 Fang!)
                        if (plainsSite.City != null) plainsSite.City.Name = "长安";
                        plainsTown.HistoricArchetypeOverride = (int)HistoricCityArchetype.TangChanganFangShi;
                        FocusSunlit(app, nav, plainsSite, Vector2.zero, 140f);
                        stage = 1;
                        waitFrames = 18;
                        break;
                    }

                    case 1:
                    {
                        var view = ViewFor(demo, plainsSite.Key);
                        if (view == null || view.HistoricBlockCount == 0)
                        {
                            FocusSunlit(app, nav, plainsSite, Vector2.zero, 140f);
                            waitFrames = 10;
                            return;
                        }
                        int wards = view.CountHistoricBlocksOfKind(HistoricBlockKind.TangWalledWard);
                        int mkts = view.CountHistoricBlocksOfKind(HistoricBlockKind.TangGrandMarket);
                        int pagodas = view.CountHistoricBlocksOfKind(HistoricBlockKind.TangBuddhistPagodaWard);
                        int ponds = view.CountHistoricBlocksOfKind(HistoricBlockKind.TangImperialGardenPond);
                        int ov = view.CountHistoricCityOverlaps();
                        int innerOv = plainsTown.CountInnerHistoricLotOverlaps();
                        lines.Add($"TANG_CHANGAN: total={view.HistoricBlockCount} wards={wards} markets={mkts} pagodas={pagodas} ponds={ponds} outerWalls={view.HistoricWallSegmentCount} overlaps={ov} innerOverlaps={innerOv} label={plainsTown.HistoricCityStyleLabel}");
                        Check(wards >= 16 && mkts >= 2 && pagodas >= 1 && ponds >= 1 && view.HistoricWallSegmentCount >= 20,
                            $"Tang Chang'an built authentic Fang-Shi checkerboard (wards={wards}, markets={mkts}, pagodas={pagodas}, ponds={ponds}, outerWalls={view.HistoricWallSegmentCount})");
                        Check(ov == 0 && innerOv == 0, $"Tang Chang'an zero outer/farm/inner overlaps (outer={ov}, inner={innerOv})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_tang_changan_fangshi_overview.png"));

                        // Close-up of Zhuque Avenue, East Market & Giant Wild Goose Pagoda
                        FocusSunlit(app, nav, plainsSite, new Vector2(18f, -66f), 860f);
                        stage = 2;
                        waitFrames = 14;
                        break;
                    }

                    case 2:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_tang_changan_zhuque_closeup.png"));

                        // 2) Song Lin'an / Bianjing Open Imperial Street + Urban Canal + Rainbow Arch Bridges!
                        if (plainsSite.City != null) plainsSite.City.Name = "临安";
                        plainsTown.HistoricArchetypeOverride = (int)HistoricCityArchetype.SongLinanCanalMarket;
                        FocusSunlit(app, nav, plainsSite, new Vector2(0f, -14f), 140f);
                        stage = 3;
                        waitFrames = 18;
                        break;
                    }

                    case 3:
                    {
                        var view = ViewFor(demo, plainsSite.Key);
                        int bridges = view.CountHistoricBlocksOfKind(HistoricBlockKind.SongRainbowArchBridge);
                        int shops = view.CountHistoricBlocksOfKind(HistoricBlockKind.SongImperialShophouses);
                        int waters = view.CountHistoricBlocksOfKind(HistoricBlockKind.SongCanalWatersideWard);
                        int wazi = view.CountHistoricBlocksOfKind(HistoricBlockKind.SongWaziTheaterQuarter);
                        int canals = view.HistoricCanalSegmentCount;
                        int ov = view.CountHistoricCityOverlaps();
                        lines.Add($"SONG_LINAN: total={view.HistoricBlockCount} bridges={bridges} canals={canals} shops={shops} waterside={waters} wazi={wazi} outerWalls={view.HistoricWallSegmentCount} overlaps={ov}");
                        Check(bridges >= 1 && canals >= 2 && shops >= 6 && waters >= 6 && wazi >= 1,
                            $"Song Lin'an built open Imperial Street, urban canal & Rainbow Arch Bridges (bridges={bridges}, canals={canals}, shops={shops}, waterside={waters}, wazi={wazi})");
                        Check(ov == 0, $"Song Lin'an zero block/road/canal/wall overlaps (overlaps={ov})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_song_linan_canal_overview.png"));

                        // Close-up right on the Grand Imperial Street Rainbow Arch Bridge, Wazi Theater & Song Canal Market!
                        FocusSunlit(app, nav, plainsSite, new Vector2(0f, -66.5f), 820f);
                        stage = 4;
                        waitFrames = 14;
                        break;
                    }

                    case 4:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_song_linan_bridge_closeup.png"));

                        // 3) Byzantine Constantinople: Mese + Circular Fora + Domed Basilica + Hippodrome + Double Theodosian Walls!
                        if (plainsSite.City != null) plainsSite.City.Name = "君士坦丁堡";
                        plainsTown.HistoricArchetypeOverride = (int)HistoricCityArchetype.ConstantinopleMese;
                        FocusSunlit(app, nav, plainsSite, new Vector2(-14f, -8f), 140f);
                        stage = 5;
                        waitFrames = 18;
                        break;
                    }

                    case 5:
                    {
                        var view = ViewFor(demo, plainsSite.Key);
                        int basilica = view.CountHistoricBlocksOfKind(HistoricBlockKind.ByzantineDomedBasilica);
                        int hippo = view.CountHistoricBlocksOfKind(HistoricBlockKind.ByzantineHippodrome);
                        int fora = view.CountHistoricBlocksOfKind(HistoricBlockKind.ByzantineImperialForum);
                        int quarters = view.CountHistoricBlocksOfKind(HistoricBlockKind.ByzantineColonnadedQuarter);
                        int ov = view.CountHistoricCityOverlaps();
                        lines.Add($"CONSTANTINOPLE: total={view.HistoricBlockCount} basilica={basilica} hippodrome={hippo} fora={fora} quarters={quarters} outerWalls={view.HistoricWallSegmentCount} overlaps={ov}");
                        Check(basilica >= 1 && hippo >= 1 && fora >= 1 && quarters >= 10,
                            $"Constantinople built Imperial Acropolis, Mese Fora & quarters (basilica={basilica}, hippo={hippo}, fora={fora}, quarters={quarters})");
                        Check(ov == 0, $"Constantinople zero block/road/wall overlaps (overlaps={ov})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "05_constantinople_mese_overview.png"));

                        // Close-up of Hagia Sophia Basilica, Hippodrome & Forum of Constantine along the Mese!
                        float ax = plainsTown.HistoricHasHarborFront ? plainsTown.HistoricPrimaryAxisRad : (-155f * Mathf.Deg2Rad);
                        Vector2 focusMese = new Vector2(Mathf.Cos(ax), Mathf.Sin(ax)) * 66f;
                        FocusSunlit(app, nav, plainsSite, focusMese, 880f);
                        stage = 6;
                        waitFrames = 14;
                        break;
                    }

                    case 6:
                    {
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "06_constantinople_basilica_forum_closeup.png"));

                        // 4) Abbasid Round City of Baghdad: Concentric Rings + 4 Vaulted Bazaar Axes + Great Mosque + 4 Golden-Dome Gates!
                        if (plainsSite.City != null) plainsSite.City.Name = "巴格达";
                        plainsTown.HistoricArchetypeOverride = (int)HistoricCityArchetype.BaghdadRoundCity;
                        FocusSunlit(app, nav, plainsSite, Vector2.zero, 140f);
                        stage = 7;
                        waitFrames = 18;
                        break;
                    }

                    case 7:
                    {
                        var view = ViewFor(demo, plainsSite.Key);
                        int mosque = view.CountHistoricBlocksOfKind(HistoricBlockKind.AbbasidGreatMosque);
                        int bazaars = view.CountHistoricBlocksOfKind(HistoricBlockKind.AbbasidVaultedBazaar);
                        int courts = view.CountHistoricBlocksOfKind(HistoricBlockKind.AbbasidCourtyardQuarter);
                        int ov = view.CountHistoricCityOverlaps();
                        lines.Add($"BAGHDAD_ROUND: total={view.HistoricBlockCount} mosque={mosque} bazaars={bazaars} quarters={courts} outerWalls={view.HistoricWallSegmentCount} overlaps={ov}");
                        Check(mosque >= 1 && bazaars >= 6 && courts >= 12 && view.HistoricWallSegmentCount >= 24,
                            $"Baghdad Round City built concentric circular city (mosque={mosque}, bazaars={bazaars}, quarters={courts}, outerWalls={view.HistoricWallSegmentCount})");
                        Check(ov == 0, $"Baghdad Round City zero block/road/wall overlaps (overlaps={ov})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "07_baghdad_round_city_overview.png"));

                        // 5) Medieval European Walled Burg: Radio-Concentric Lanes + Gothic Cathedral + Market Square + Stone Keep!
                        if (plainsSite.City != null) plainsSite.City.Name = "纽伦堡";
                        plainsTown.HistoricArchetypeOverride = (int)HistoricCityArchetype.MedievalEuroBurg;
                        FocusSunlit(app, nav, plainsSite, Vector2.zero, 140f);
                        stage = 8;
                        waitFrames = 18;
                        break;
                    }

                    case 8:
                    {
                        var view = ViewFor(demo, plainsSite.Key);
                        int cath = view.CountHistoricBlocksOfKind(HistoricBlockKind.EuroGothicCathedral);
                        int mkt = view.CountHistoricBlocksOfKind(HistoricBlockKind.EuroMarketSquare);
                        int keep = view.CountHistoricBlocksOfKind(HistoricBlockKind.EuroStoneKeepCitadel);
                        int timber = view.CountHistoricBlocksOfKind(HistoricBlockKind.EuroTimberTownQuarter);
                        int ov = view.CountHistoricCityOverlaps();
                        lines.Add($"MEDIEVAL_EURO: total={view.HistoricBlockCount} cathedral={cath} market={mkt} keep={keep} timber={timber} outerWalls={view.HistoricWallSegmentCount} overlaps={ov}");
                        Check(cath >= 1 && mkt >= 1 && keep >= 1 && timber >= 12,
                            $"Medieval Euro Burg built radio-concentric walled city (cathedral={cath}, market={mkt}, keep={keep}, timber={timber})");
                        Check(ov == 0, $"Medieval Euro Burg zero block/road/wall overlaps (overlaps={ov})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "08_medieval_euro_burg_overview.png"));

                        // 6) AI Autonomous Terrain-Adaptive Great City (HistoricArchetypeOverride = -1 on real terrainSite!)
                        plainsTown.HistoricArchetypeOverride = -1;
                        terrainTown.HistoricArchetypeOverride = -1;
                        terrainTown.EnsureHistoricCityPlan(force: true);
                        FocusSunlit(app, nav, terrainSite, Vector2.zero, 145f);
                        stage = 9;
                        waitFrames = 22;
                        break;
                    }

                    case 9:
                    {
                        var view = ViewFor(demo, terrainSite.Key);
                        if (view == null)
                        {
                            FocusSunlit(app, nav, terrainSite, Vector2.zero, 145f);
                            waitFrames = 10;
                            return;
                        }
                        int ov = view.CountHistoricCityOverlaps();
                        int innerOv = terrainTown.CountInnerHistoricLotOverlaps();
                        lines.Add($"AI_TERRAIN_CITY: name={terrainSite.Name} family={terrainSite.ArchitectureFamily} terrain={terrainTown.TerrainArchetype} chosen={terrainTown.HistoricArchetype}({terrainTown.HistoricCityStyleLabel}) blocks={view.HistoricBlockCount} landmarks={terrainTown.HistoricLandmarkCount} harbors={terrainTown.HistoricHarborQuayCount} walls={view.HistoricWallSegmentCount} overlaps={ov} innerOverlaps={innerOv}");
                        Check(view.HistoricBlockCount >= 8 && !string.IsNullOrEmpty(terrainTown.HistoricCityStyleLabel),
                            $"AI autonomously planned & built terrain-adapted historic great city ({terrainTown.HistoricCityStyleLabel}, blocks={view.HistoricBlockCount}, harbors={terrainTown.HistoricHarborQuayCount})");
                        Check(ov == 0 && innerOv == 0, $"AI terrain-adapted city zero outer/farm/inner overlaps (outer={ov}, inner={innerOv})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "09_ai_random_terrain_adapted_city.png"));

                        Check(unityErrors == 0, $"Zero Unity console errors during ancient/medieval great city validation (got {unityErrors})");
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
