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
    /// Unity 6000 D3D11 Play-Mode Validation for Empire Earth Multi-Epoch Land / Sea / Littoral / Air Warfare & UI:
    ///   1) Lacquer '国务 -> 军备演进' UI renders 6 City Military Buildings, Cross-Domain Counter Matrix & 9 Unit Chains
    ///   2) World Map Naval Fleet 3D Squadrons, Naval (Fleet vs Fleet) & Littoral (Sea Fleet vs Coastal Land Corps) Battles
    ///   3) 3D RTS Naval Grand Battle (Ocean Arena, Modern Destroyers/Battleships/Submarines/Carriers/Jets, AI Auto + Manual RTS)
    ///   4) 3D RTS Littoral Land-vs-Sea Grand Battle (Split Ocean/Beachhead Arena, Shore Bombardment vs Coastal Tanks/Artillery/SAMs)
    /// </summary>
    [InitializeOnLoad]
    public static class EeWarfarePlayValidation
    {
        const string Flag = "EeWarfareVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static EeWarfarePlayValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecEeOut") ?? Path.GetFullPath("ValidationOutput/EeWarfare");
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
        static Realm realmA, realmB;
        static FleetData fleetA1, fleetB1, fleetSeaAttack;
        static CorpsData coastalLandCorps;
        static int navalSeaTileA, navalSeaTileB, littoralSeaTile, littoralLandTile;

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
            Debug.Log("[EeWarfareVal] " + line);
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
            if (EditorApplication.timeSinceStartup - playStartedAt > 240) { Finish(outDir, 3); return; }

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
                        SetupModernNavalAndLittoralScenario(app, nav, core);
                        stage = 1; waitFrames = 35;
                        break;

                    case 1:
                    {
                        var armyMap = townDemo.ArmyMap;
                        bool hasNaval = armyMap != null && armyMap.ActiveFieldBattles.Any(b => b.Theater == EeBattleTheater.Naval);
                        bool hasLittoral = armyMap != null && armyMap.ActiveFieldBattles.Any(b => b.Theater == EeBattleTheater.Littoral);
                        if ((!nav.IsFlat || !hasNaval || !hasLittoral) && --waitFrames > 0) return;

                        // Open Lacquer '国务 -> 军备演进' window and verify clean render
                        typeof(FlatWorldApp).GetMethod("OpenCoreState", Private)?.Invoke(app, new object[] { realmA, "military" });
                        stage = 15; waitFrames = 5;
                        break;
                    }

                    case 15:
                    {
                        if (--waitFrames > 0) return;
                        var armyMap = townDemo.ArmyMap;
                        bool hasNaval = armyMap != null && armyMap.ActiveFieldBattles.Any(b => b.Theater == EeBattleTheater.Naval);
                        bool hasLittoral = armyMap != null && armyMap.ActiveFieldBattles.Any(b => b.Theater == EeBattleTheater.Littoral);
                        Check(armyMap != null && armyMap.VisibleFleetCount >= 2 && hasNaval && hasLittoral,
                            $"Map renders 3D Naval Fleets ({armyMap?.VisibleFleetCount ?? 0}) & detects Naval + Littoral encounters");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_ee_military_ui_and_map_fleets.png"));

                        typeof(FlatWorldApp).GetMethod("CloseHudWindow", Private)?.Invoke(app, null);
                        var navalEnc = armyMap.ActiveFieldBattles.First(b => b.Theater == EeBattleTheater.Naval);
                        townDemo.OpenFieldBattle(navalEnc);
                        stage = 2; waitFrames = 10;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var battle = townDemo.ActiveFieldBattle;
                        Check(battle != null && battle.Sim.Theater == EeBattleTheater.Naval && battle.Sim.PlayerAiAutoControl,
                            $"3D RTS Naval Grand Battle opened with AI Auto-Control ON by default (units={battle?.Sim.Units.Count ?? 0})");
                        if (battle != null)
                        {
                            for (int k = 0; k < 120; k++) battle.Sim.Tick(0.05f);
                            var ship = battle.Sim.Units.FirstOrDefault(u => u.Side == 0 && u.Domain == EeDomain.Sea && u.IsAlive);
                            var foe = battle.Sim.Units.FirstOrDefault(u => u.Side == 1 && u.IsAlive);
                            if (ship != null)
                            {
                                battle.SelectedUnitId = ship.UnitId;
                                battle.Sim.IssueMoveOrder(ship.UnitId, ship.X + 2.5f, ship.Z);
                                if (foe != null) battle.Sim.IssueTargetOrder(ship.UnitId, foe.UnitId);
                            }
                            for (int k = 0; k < 40; k++) battle.Sim.Tick(0.05f);
                        }
                        stage = 25; waitFrames = 6;
                        break;
                    }

                    case 25:
                    {
                        if (--waitFrames > 0) return;
                        var battle = townDemo.ActiveFieldBattle;
                        Check(battle != null && !battle.Sim.PlayerAiAutoControl &&
                              (battle.Sim.TotalCannonSalvos + battle.Sim.TotalArrowVolleys) >= 2,
                            $"3D Naval combat fired multi-domain salvos ({(battle?.Sim.TotalCannonSalvos ?? 0) + (battle?.Sim.TotalArrowVolleys ?? 0)}) & switched cleanly to Manual RTS on command");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_ee_naval_3d_rts_battle.png"));

                        townDemo.CloseFieldBattle(returnToMap: true);
                        stage = 3; waitFrames = 8;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var armyMap = townDemo.ArmyMap;
                        var litEnc = armyMap?.ActiveFieldBattles.FirstOrDefault(b => b.Theater == EeBattleTheater.Littoral);
                        Check(litEnc != null, "Littoral Land-vs-Sea encounter active on map after returning from Naval battle");
                        if (litEnc != null)
                            townDemo.OpenFieldBattle(litEnc);
                        stage = 35; waitFrames = 10;
                        break;
                    }

                    case 35:
                    {
                        if (--waitFrames > 0) return;
                        var battle = townDemo.ActiveFieldBattle;
                        if (battle != null)
                        {
                            for (int k = 0; k < 140; k++) battle.Sim.Tick(0.05f);
                            var sel = battle.Sim.Units.FirstOrDefault(u => u.IsAlive && u.Domain == EeDomain.Land && u.EeSpec?.Line == EeUnitLine.CavalryArmor)
                                ?? battle.Sim.Units.FirstOrDefault(u => u.IsAlive);
                            if (sel != null) battle.SelectedUnitId = sel.UnitId;
                        }
                        stage = 4; waitFrames = 6;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var battle = townDemo.ActiveFieldBattle;
                        bool shipsStayAtSea = battle != null && battle.Sim.Units
                            .Where(u => u.IsAlive && u.Domain == EeDomain.Sea)
                            .All(u => battle.Sim.SeaOnWestSide ? u.X < battle.Sim.ShorelineX : u.X > battle.Sim.ShorelineX);
                        bool landStaysAshore = battle != null && battle.Sim.Units
                            .Where(u => u.IsAlive && u.Domain == EeDomain.Land && !u.IsAmphibiousMarine)
                            .All(u => battle.Sim.SeaOnWestSide ? u.X > battle.Sim.ShorelineX : u.X < battle.Sim.ShorelineX);
                        Check(battle != null && battle.Sim.Theater == EeBattleTheater.Littoral && shipsStayAtSea && landStaysAshore &&
                              (battle.Sim.TotalCannonSalvos + battle.Sim.TotalArrowVolleys) >= 2,
                            $"3D Littoral Land-vs-Sea enforces shoreline boundary (shipsAtSea={shipsStayAtSea}, landAshore={landStaysAshore}) & cross-domain fire");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_ee_littoral_land_vs_sea_3d_rts.png"));

                        Check(unityErrors == 0, $"Zero Unity console errors during EE multi-epoch warfare validation (got {unityErrors})");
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

        static void SetupModernNavalAndLittoralScenario(FlatWorldApp app, FlatScrollNavigator nav, EmpireWorld core)
        {
            core.Activate();
            PortedSystems.Enabled = true;
            TechnologySystem.EnsureLoaded();
            var realms = core.LiveRealms.Where(r => r.Capital != null && r.Capital.Alive).ToList();
            realmA = realms[0];
            realmB = realms.First(r => r != realmA);
            realmA.Name = "大汉联邦"; realmA.Color = 0xD4523Au;
            realmB.Name = "海权同盟"; realmB.Color = 0x2F78D2u;

            PortedSystems.Month(core); // Register active cultures in TechnologySystem before unlocking Tier 1..9!

            foreach (var r in new[] { realmA, realmB })
            {
                string cul = TechnologySystem.GetCultureOf(r);
                if (string.IsNullOrEmpty(cul))
                {
                    var nc = core.Cultures.NewCulture(r.Ruler);
                    nc.Family = r == realmA ? "Huaxia" : "Roma";
                    nc.Name = r == realmA ? "华夏" : "罗马";
                    r.SetCulture(nc);
                    cul = TechnologySystem.GetCultureOf(r);
                }
                foreach (var spec in EeUnitCatalog.All)
                    if (!string.IsNullOrEmpty(spec.RequiredTech) && spec.EpochTier <= 9)
                        TechnologySystem.ForceResearch(cul, spec.RequiredTech);
                foreach (string tech in new[] { "stoneworking", "carpentry", "tanning", "writing", "rammed_earth_housing",
                    "copper_smelting", "masonry", "tiled_housing", "law_code", "census", "currency", "military_register",
                    "bronze_casting", "deep_mining", "silversmithing", "mathematics", "courtyard_housing", "bureaucracy", "taxation", "paper",
                    "ironworking", "crossbow", "architecture", "coastal_pilotage", "storied_housing", "postal_roads", "charter_towns", "standing_army",
                    "steelmaking", "alchemy", "printing", "movable_type", "ocean_navigation", "ward_housing", "civil_examination",
                    "gunpowder", "matchlock", "hongyi_cannon", "scientific_method", "naval_artillery", "urban_housing", "fiscal_reform",
                    "industrialization", "banking", "rifling", "steam_ironclads", "steam_press", "secular_philosophy", "political_economy",
                    "electricity", "automatic_weapons", "explosives", "motorization", "petrochemistry", "modern_warships", "telegraph", "mass_politics",
                    "assault_rifles", "armored_warfare", "aviation", "modern_armor", "naval_aviation", "naval_radar", "computing", "radio" })
                {
                    TechnologySystem.ForceResearch(cul, tech);
                    TechnologySystem.GetRealmState(r).Adopt(tech);
                }
            }

            if (!realmA.IsAtWarWith(realmB))
                WorldOps.StartWar(core, realmA, realmB);

            for (int m = 0; m < 6; m++) EeCityMilitarySystem.Month(core);

            // Locate a clean coastal land tile + adjacent sea tiles for Naval & Littoral battles
            FindCoastAndSeaPair(core, out littoralLandTile, out littoralSeaTile, out navalSeaTileA, out navalSeaTileB);
            var focusLoc = PlanetCoordinateSystem.FromMapUV((littoralSeaTile % core.Width + 0.5) / core.Width, (littoralSeaTile / core.Width + 0.5) / core.Height);
            app.World.Day = Math.Ceiling(app.World.Day) + 0.48 - focusLoc.Longitude / (2.0 * Math.PI);

            CorpsSystem.Of(realmA).Clear();
            CorpsSystem.Of(realmB).Clear();
            coastalLandCorps = new CorpsData
            {
                id = 98001, serial = 1, kingdom_id = realmB.Id, home_city_id = realmB.Capital.Id,
                arm = (int)CorpsArmSystem.Arm.Tank,
                strength = 1400f, full = 1500f, org = 95f,
                task = "defend", sector_city_id = realmB.Capital.Id,
                zone_id = littoralLandTile, target_zone_id = -1
            };
            CorpsSystem.Of(realmB).Add(coastalLandCorps);

            var fleetsA = NavySystem.Of(realmA);
            var fleetsB = NavySystem.Of(realmB);
            fleetsA.Clear();
            fleetsB.Clear();

            fleetA1 = new FleetData { id = 88001, serial = 1, kingdom_id = realmA.Key, home_city_id = realmA.Capital.Key, warships = 9, transports = 3, org = 96f, task = "patrol", zone_id = navalSeaTileA };
            fleetB1 = new FleetData { id = 88002, serial = 1, kingdom_id = realmB.Key, home_city_id = realmB.Capital.Key, warships = 9, transports = 3, org = 94f, task = "patrol", zone_id = navalSeaTileB };
            fleetSeaAttack = new FleetData { id = 88003, serial = 2, kingdom_id = realmA.Key, home_city_id = realmA.Capital.Key, warships = 8, transports = 4, org = 95f, task = "patrol", zone_id = littoralSeaTile };
            fleetsA.Add(fleetA1);
            fleetsA.Add(fleetSeaAttack);
            fleetsB.Add(fleetB1);

            nav.Focus(focusLoc, app.CalendarDay);

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "EeWarfareVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
        }

        static void FindCoastAndSeaPair(EmpireWorld core, out int landTile, out int coastSea, out int openSeaA, out int openSeaB)
        {
            int w = core.Width, h = core.Height;
            landTile = core.Cities[0].Tile;
            coastSea = 0; openSeaA = 0; openSeaB = 1;
            for (int y = h / 4; y < (h * 3) / 4; y++)
            {
                for (int x = 6; x < w - 6; x++)
                {
                    int idx = y * w + x;
                    var c = core.CellAt(idx);
                    if (c == null || c.IsWater) continue;
                    int s1 = y * w + (x - 1);
                    int s3 = y * w + (x - 4);
                    int s4 = (y + 1) * w + (x - 4);
                    if (EeCityMilitarySystem.IsSeaTile(core.Map, s1) &&
                        EeCityMilitarySystem.IsSeaTile(core.Map, s3) &&
                        EeCityMilitarySystem.IsSeaTile(core.Map, s4))
                    {
                        landTile = idx;
                        coastSea = s1;
                        openSeaA = s3;
                        openSeaB = s4;
                        return;
                    }
                }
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
