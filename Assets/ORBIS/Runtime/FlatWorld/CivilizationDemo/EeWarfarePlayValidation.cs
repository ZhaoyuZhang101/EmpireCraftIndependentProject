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
    ///   1) Read-only city garrison and port defense, geographic fleet markers and hauling workers
    ///   2) World Map Naval Fleet 3D Squadrons, Naval (Fleet vs Fleet) & Littoral (Sea Fleet vs Coastal Land Corps) Battles
    ///   3) 3D RTS Naval Grand Battle (Ocean Arena, Modern Destroyers/Battleships/Submarines/Carriers/Jets, AI Auto + Manual RTS)
    ///   4) 3D RTS Littoral Land-vs-Sea Grand Battle (Split Ocean/Beachhead Arena, Shore Bombardment vs Coastal Tanks/Artillery/SAMs)
    /// </summary>
    [InitializeOnLoad]
    public static partial class EeWarfarePlayValidation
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
            // Hold the imported revision for this one isolated run even if the checkout is edited.
            AssetDatabase.DisallowAutoRefresh();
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
        static bool hookInstalled, reloadLocked;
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
            if (!reloadLocked) { EditorApplication.LockReloadAssemblies(); reloadLocked = true; }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (playStartedAt < 0) playStartedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - playStartedAt > 480) { Finish(outDir, 3); return; }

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
                        PreparePanel(app);
                        BeginWorkCheck(app, townDemo, core, nav);
                        stage = 50; waitFrames = 4;
                        break;
                    case 50: case 51: case 52: case 53: case 54:
                        CheckWorkPhase(outDir, app, townDemo, core, cam, nav);
                        break;
                    case 55:
                        SetupModernNavalAndLittoralScenario(app, nav, core);
                        stage = 1; waitFrames = 35;
                        break;

                    case 1:
                    {
                        var armyMap = townDemo.ArmyMap;
                        bool hasNaval = armyMap != null && armyMap.ActiveFieldBattles.Any(b => b.Theater == EeBattleTheater.Naval);
                        bool hasLittoral = armyMap != null && armyMap.ActiveFieldBattles.Any(b => b.Theater == EeBattleTheater.Littoral);
                        if ((!nav.IsFlat || !hasNaval || !hasLittoral) && --waitFrames > 0) return;

                        // Open the read-only garrison and port view.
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
                                PickRegiment(battle, cam, ship);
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
                        CheckBattleWater(battle,cam);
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
                            if (sel != null) PickRegiment(battle, cam, sel);
                        }
                        stage = 4; waitFrames = 6;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var battle = townDemo.ActiveFieldBattle;
                        bool InOcean(RtsUnit unit)
                        {
                            var location = battle.OffsetMetres(unit.X,unit.Z);
                            var point = new FlatSeaPoint(location.Longitude*180/Math.PI,location.Latitude*180/Math.PI);
                            return FlatTerrainAnalysis.AreaWater(FlatGeographicSurface.WaterAt(core.Map,point));
                        }
                        bool shipsStayAtSea = battle != null && battle.Sim.Units
                            .Where(u => u.IsAlive && u.Domain == EeDomain.Sea)
                            .All(InOcean);
                        bool landStaysAshore = battle != null && battle.Sim.Units
                            .Where(u => u.IsAlive && u.Domain == EeDomain.Land && !u.IsAmphibiousMarine)
                            .All(u => !InOcean(u));
                        Check(battle?.Encounter.Shore != null && battle.Sim.Theater == EeBattleTheater.Littoral && shipsStayAtSea && landStaysAshore &&
                              (battle.Sim.TotalCannonSalvos + battle.Sim.TotalArrowVolleys) >= 2,
                            $"Geographic coastline: ships afloat={shipsStayAtSea}, defenders on actual dry ground={landStaysAshore}; fleet and shore exchange fire");
                        CheckBattleWater(battle,cam);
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

            previousTech = EeUnitCatalog.Technology;
            EeUnitCatalog.Technology = new ScenarioTech();
            foreach (var realm in new[] { realmA, realmB })
                foreach (var facility in EeCityMilitarySystem.GetOrSyncCityProfile(core, realm.Capital).Slots)
                    facility.Level = 9;

            if (!realmA.IsAtWarWith(realmB))
                WorldOps.StartWar(core, realmA, realmB);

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
            core.FieldBattles.Survey(core);

            nav.Focus(focusLoc, app.CalendarDay);

        }

        static void PreparePanel(FlatWorldApp app)
        {
            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "EeWarfareVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
        }

        static IMilitaryTechnology previousTech;
        sealed class ScenarioTech : IMilitaryTechnology
        {
            public int EpochOf(string culture) => 9;
            public bool CanTrain(string culture, EeUnitSpec unit) => unit.EpochTier <= 9;
        }

        static void PickRegiment(TownBattlefieldView battle, Camera camera, RtsUnit unit)
        {
            if (!battle.TryGetRegimentPosition(unit.UnitId, out var position))
                throw new InvalidOperationException($"No rendered model for {unit.Name}");
            var screen = camera.WorldToScreenPoint(position);
            Check(screen.z > 0 && camera.pixelRect.Contains(new Vector2(screen.x,screen.y)) &&
                battle.HitRegiment(camera,screen) && battle.SelectedUnitId == unit.UnitId,
                $"Pick actual {unit.Name} regiment at its model position");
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

        static void CheckBattleWater(TownBattlefieldView battle, Camera camera)
        {
            var renderer = Get<Transform>(battle,"root").Find("战场水面").GetComponent<MeshRenderer>();
            var material = renderer.sharedMaterial;
            Check(material.shader.name == "ORBIS/CivilizationDemo/BattleWater" && material.shader.isSupported &&
                material.GetTexture("_VendorOceanNormal") == Resources.Load<Texture2D>("ORBISVendor/SW3/OceanWaves") &&
                material.GetTexture("_VendorLakeSmoothNormal") == Resources.Load<Texture2D>("ORBISVendor/SW3/SmoothWaves") &&
                material.GetTexture("_VendorCaustics") == Resources.Load<Texture2D>("ORBISVendor/SW3/Caustics_1") &&
                material.GetTexture("_VendorOceanFoam") == Resources.Load<Texture2D>("ORBISVendor/SW3/OceanFoam") &&
                material.GetFloat("_VendorWaterReady") > .5f, "Battlefield binds SW3 wave and shore foam artwork");
            var foam = Get<Transform>(battle,"root").GetComponentsInChildren<MeshRenderer>(false)
                .Where(r => r.GetComponent<MeshFilter>()?.sharedMesh?.name is "Water impact spray" or "Hull wake").ToArray();
            Check(foam.Length > 0 && foam.All(r => r.sharedMaterial.shader == material.shader &&
                r.sharedMaterial.renderQueue > material.renderQueue &&
                r.sharedMaterial.GetTexture("_VendorOceanFoam") == material.GetTexture("_VendorOceanFoam")),
                $"{battle.Sim.Theater}: {foam.Length} visible wakes or impacts use the water's translucent SW3 foam");

            const int w=320, h=200;
            var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32);
            var read=new Texture2D(w,h,TextureFormat.RGB24,false);
            var previous=camera.targetTexture;
            var active=RenderTexture.active;
            float t=material.GetFloat("_WaveTime");
            try
            {
                camera.targetTexture=rt;
                Color32[] Frame()
                {
                    camera.Render(); RenderTexture.active=rt;
                    read.ReadPixels(new Rect(0,0,w,h),0,0,false);
                    return read.GetPixels32();
                }
                var still=Frame();
                material.SetFloat("_WaveTime",t+2.7f);
                var wind=Frame();
                renderer.enabled=false;
                var below=Frame();
                int visible=0, moving=0, left=0, right=0;
                for (int i=0;i<still.Length;i++)
                {
                    if (Delta(still[i],below[i])<12) continue;
                    visible++;
                    if (i%w<w/2) left++; else right++;
                    if (Delta(still[i],wind[i])>=3) moving++;
                }
                Check(visible>w*h/35 && moving>visible/100,
                    $"{battle.Sim.Theater}: {visible} visible water pixels; {moving} change when only wave time advances");
                if (battle.Sim.Theater == EeBattleTheater.Naval)
                    Check(Math.Min(left,right)>w*h/5,
                        $"Open sea draws across both halves of the game camera ({left} and {right} water pixels)");
            }
            finally
            {
                renderer.enabled=true; material.SetFloat("_WaveTime",t);
                camera.targetTexture=previous; RenderTexture.active=active; RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(read);
            }
            static int Delta(Color32 a,Color32 b) => Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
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
            EeUnitCatalog.Technology = previousTech;
            if (reloadLocked) EditorApplication.UnlockReloadAssemblies();
            AssetDatabase.AllowAutoRefresh();
            EditorApplication.Exit(exitCode);
        }

        static T Get<T>(object target, string name) where T : class =>
            target.GetType().GetField(name, Private)?.GetValue(target) as T;
    }
}
#endif
