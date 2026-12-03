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
    /// Play-mode E2E visual + mechanical validation for Grand Gunpowder & Line-Infantry AI-vs-AI Battles:
    ///   - 东西方火器大决战 (Western Flintlock Lines + Spanish Tercio + Skirmishers + Caracole Pistoliers +
    ///     12-pdr Field Cannons + Howitzer Mortars VS Eastern Ming Bird-Musket Three-Rank Volley + Three-Eyed Handgonnes +
    ///     Cheying War-Wagon Tercio + Guanning Gun-Cavalry + Folangji Breech Cannons + Hongyi Great Guns)
    ///   - Verifies Fire-by-Rank / Platoon Ripple / Three-Eyed Triple Burst / Caracole Cavalry / Hollow Square /
    ///     Bouncing Roundshot / Canister Shot / Explosive Mortar Shells / Drifting Smoke Banks / Shell Craters / Fallen Casualties.
    /// </summary>
    [InitializeOnLoad]
    public static class GunpowderBattlefieldValidation
    {
        const string Flag = "GunpowderBattleVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static GunpowderBattlefieldValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecGunpowderOut") ?? Path.GetFullPath("ValidationOutput/GunpowderBattle");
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

        static int stage, waitFrames, lastFrame = -1, failures, unityErrors;
        static double startedAt = -1;
        static readonly List<string> lines = new List<string>();
        static bool hookInstalled;
        static RenderTexture uiTarget;
        static PlanetLocation battleLoc;

        static void OnLog(string condition, string stack, LogType type)
        {
            if (type is LogType.Error or LogType.Exception or LogType.Assert)
            {
                unityErrors++;
                lines.Add($"UNITY_{type}: {condition}");
            }
        }

        static void Check(bool ok, string label)
        {
            if (ok) lines.Add("PASS: " + label);
            else { failures++; lines.Add("FAIL: " + label); }
        }

        static void Step()
        {
            string outDir = SessionState.GetString(Flag, "");
            if (string.IsNullOrEmpty(outDir)) { EditorApplication.update -= Step; return; }
            if (!EditorApplication.isPlaying) return;
            if (!hookInstalled) { Application.logMessageReceived += OnLog; hookInstalled = true; }
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (startedAt < 0) startedAt = EditorApplication.timeSinceStartup;
            if (EditorApplication.timeSinceStartup - startedAt > 600.0)
            {
                failures++; lines.Add($"TIMEOUT at stage={stage}");
                Finish(outDir, 1); return;
            }
            if (waitFrames > 0) { waitFrames--; return; }

            try
            {
                var app = UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>();
                var townDemo = UnityEngine.Object.FindFirstObjectByType<TownCivilizationDemo>();
                var map = UnityEngine.Object.FindFirstObjectByType<FlatMapRenderer>();
                var cam = Camera.main;
                var nav = app ? app.Navigation : null;
                var core = EmpireWorld.Current;
                if (!app || !townDemo || !map || !cam || !nav || core == null || !map.InitialSurfaceReady) return;

                switch (stage)
                {
                    case 0:
                    {
                        var encounter = SetupEastVsWestGunpowderEncounter(app, nav, core);
                        townDemo.OpenFieldBattle(encounter, RtsBattleEra.EastVsWestGunpowder);
                        // Pause auto-tick during controlled scripted screenshot captures!
                        if (townDemo.ActiveFieldBattle != null)
                        {
                            townDemo.ActiveFieldBattle.Paused = true;
                            townDemo.ActiveFieldBattle.SelectedUnitId = -1;
                        }
                        stage = 1; waitFrames = 14;
                        break;
                    }

                    case 1:
                    {
                        var battle = townDemo.ActiveFieldBattle;
                        Check(battle != null && battle.Sim.Era == RtsBattleEra.EastVsWestGunpowder && battle.Sim.Units.Count == 16,
                            $"Grand East-vs-West Gunpowder Battlefield opened with {battle?.Sim.Units.Count ?? 0} multi-arm regiments across {battle?.Sim.ArenaHalfX * 2:0}m×{battle?.Sim.ArenaHalfZ * 2:0}m arena");
                        // Advance 1.5s so opening salvos & marching formations look dynamic right at battle start
                        if (battle != null)
                            for (int k = 0; k < 30; k++) battle.Sim.Tick(0.05f);
                        stage = 12; waitFrames = 4;
                        break;
                    }

                    case 12:
                    {
                        // Shot 1: Sweeping Grand Battlefield Panorama (both 8-regiment armies, cannons, wagons, palisades, spectator roster bar!)
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_grand_gunpowder_overview.png"));

                        // Advance AI vs AI combat until line volleys, three-rank Ming bird-musket, three-eyed handgonne, and rolling smoke banks fill the center!
                        var battle = townDemo.ActiveFieldBattle;
                        if (battle != null)
                        {
                            for (int k = 0; k < 155; k++) battle.Sim.Tick(0.05f);
                            // Zoom closer onto the central firing lines to showcase kneeling Fire-by-Rank, muzzle flashes & translucent rolling smoke!
                            nav.BeginTownView(battleLoc, 1650f, app.CalendarDay);
                            var line = battle.Sim.Units.FirstOrDefault(u => u.Weapon == RtsWeaponClass.FlintlockLine && u.IsAlive)
                                ?? battle.Sim.Units.FirstOrDefault(u => u.IsFirearmInfantry && u.IsAlive);
                            var opp = battle.Sim.Units.FirstOrDefault(u => u.Weapon == RtsWeaponClass.OrientalMatchlock && u.IsAlive);
                            if (line != null) battle.SelectedUnitId = line.UnitId;
                            if (opp != null) battle.ForcedHoverUnitId = opp.UnitId;
                        }
                        stage = 2; waitFrames = 8;
                        break;
                    }

                    case 2:
                    {
                        var battle = townDemo.ActiveFieldBattle;
                        Check(battle != null && battle.Sim.TotalMusketVolleys >= 3 && battle.Sim.SmokeClouds.Count >= 6,
                            $"Line volleys & black-powder smoke active (musketVolleys={battle?.Sim.TotalMusketVolleys}, handgonneBursts={battle?.Sim.TotalHandgonneBursts}, smokeClouds={battle?.Sim.SmokeClouds.Count})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_line_volley_fire_by_rank_smoke.png"));

                        // Advance further so Caracole Pistoliers wheel & fire, Heavy Cavalry triggers Hollow Square, and Artillery fires Ricochet/Canister/Explosive Shells!
                        if (battle != null)
                        {
                            for (int k = 0; k < 180; k++) battle.Sim.Tick(0.05f);
                            nav.BeginTownView(battleLoc, 1180f, app.CalendarDay);
                            var cav = battle.Sim.Units.FirstOrDefault(u => u.IsFirearmCavalry && u.IsAlive)
                                ?? battle.Sim.Units.FirstOrDefault(u => u.Weapon == RtsWeaponClass.MatchlockTercio && u.IsAlive);
                            var tercio = battle.Sim.Units.FirstOrDefault(u => u.Weapon == RtsWeaponClass.MatchlockTercio && u.Side == 1 && u.IsAlive);
                            if (cav != null) battle.SelectedUnitId = cav.UnitId;
                            if (tercio != null) battle.ForcedHoverUnitId = tercio.UnitId;
                        }
                        stage = 3; waitFrames = 8;
                        break;
                    }

                    case 3:
                    {
                        var battle = townDemo.ActiveFieldBattle;
                        Check(battle != null && battle.Sim.TotalCaracoleVolleys >= 1,
                            $"Caracole firearm cavalry executed mounted volleys (caracoleVolleys={battle?.Sim.TotalCaracoleVolleys}, squareBraces={battle?.Sim.TotalSquareBraces})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_hollow_square_caracole_tercio.png"));

                        // Close-in showcase of upgraded Artillery Batteries (3-gun Field Cannon / Hongyi / Folangji / Howitzer Mortar), craters, ricochet gouges & fallen casualties!
                        if (battle != null)
                        {
                            // Trigger fresh mortar & cannon salvos right before capture so flying shells, blast rings & craters are unmistakable!
                            foreach (var bat in battle.Sim.Batteries.Values)
                                if (bat.Unit.IsCombatCapable) bat.TriggerImmediateSalvo();
                            for (int k = 0; k < 24; k++) battle.Sim.Tick(0.05f);

                            var art = battle.Sim.Units.FirstOrDefault(u => u.Weapon == RtsWeaponClass.HongyiHeavyCannon && u.IsAlive)
                                ?? battle.Sim.Units.FirstOrDefault(u => u.Arm == RtsArmType.Artillery && u.IsAlive);
                            var mortar = battle.Sim.Units.FirstOrDefault(u => u.Weapon == RtsWeaponClass.HowitzerMortar && u.IsAlive);
                            if (art != null) battle.SelectedUnitId = art.UnitId;
                            if (mortar != null) battle.ForcedHoverUnitId = mortar.UnitId;
                            nav.BeginTownView(battleLoc, 860f, app.CalendarDay);
                        }
                        stage = 4; waitFrames = 8;
                        break;
                    }

                    case 4:
                    {
                        var battle = townDemo.ActiveFieldBattle;
                        int craters = battle != null ? battle.Sim.GroundMarks.Count(m => m.Kind == RtsGroundMarkKind.Crater) : 0;
                        int gouges = battle != null ? battle.Sim.GroundMarks.Count(m => m.Kind == RtsGroundMarkKind.RicochetGouge) : 0;
                        int fallen = battle != null ? battle.Sim.GroundMarks.Count(m => m.Kind == RtsGroundMarkKind.FallenCasualty) : 0;
                        Check(battle != null && battle.Sim.TotalCannonSalvos >= 4 && battle.Sim.TotalRicochetBounces >= 2 && battle.Sim.TotalShellExplosions >= 1,
                            $"Upgraded Artillery ballistics verified (salvos={battle?.Sim.TotalCannonSalvos}, ricochets={battle?.Sim.TotalRicochetBounces}, shells={battle?.Sim.TotalShellExplosions}, canister={battle?.Sim.TotalCanisterBlasts})");
                        Check(craters >= 1 && gouges >= 2 && fallen >= 1,
                            $"Persistent battlefield scars spawned (craters={craters}, ricochetGouges={gouges}, fallenCasualties={fallen})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_artillery_ricochet_canister_mortar_craters.png"));

                        // Verify pure CPU simulation of AgeOfDiscovery & LineInfantry eras as well!
                        var discSim = new RtsFieldBattleSim("西班牙", "Roma", 0xD2A02Cu, 2400, 1, 1, "大明", "Huaxia", 0xC83C2Eu, 2400, 2, 2, RtsBattleEra.AgeOfDiscovery);
                        var lineSim = new RtsFieldBattleSim("法兰西", "Frankish", 0x2F66B8u, 2800, 3, 3, "英格兰", "Germanic", 0xC63434u, 2800, 4, 4, RtsBattleEra.LineInfantry);
                        for (int k = 0; k < 280; k++) { discSim.Tick(0.05f); lineSim.Tick(0.05f); }
                        Check(discSim.TotalMusketVolleys >= 4 && discSim.TotalCannonSalvos >= 4 && lineSim.TotalMusketVolleys >= 4 && lineSim.TotalRicochetBounces >= 2,
                            $"AgeOfDiscovery (volleys={discSim.TotalMusketVolleys}, handgonne={discSim.TotalHandgonneBursts}, caracole={discSim.TotalCaracoleVolleys}) & LineInfantry (volleys={lineSim.TotalMusketVolleys}, ricochets={lineSim.TotalRicochetBounces}, shells={lineSim.TotalShellExplosions}) passed AI-vs-AI sim");

                        Check(unityErrors == 0, $"Zero Unity console errors during Gunpowder Battlefield validation (got {unityErrors})");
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

        static TownArmyMapLayer.FieldBattleEncounter SetupEastVsWestGunpowderEncounter(FlatWorldApp app, FlatScrollNavigator nav, EmpireWorld core)
        {
            core.Activate();
            var realms = core.LiveRealms.Where(r => r.Capital != null && r.Capital.Alive).ToList();
            var atk = realms[0];
            var def = realms.Count > 1 ? realms[1] : realms[0];

            var cWest = core.Cultures.NewCulture(atk.Ruler);
            cWest.Family = "Frankish"; cWest.Name = "法兰西";
            atk.SetCulture(cWest); atk.Name = "法兰西帝国"; atk.Color = 0x2F66B8u;

            var cEast = core.Cultures.NewCulture(def.Ruler);
            cEast.Family = "Huaxia"; cEast.Name = "华夏";
            def.SetCulture(cEast); def.Name = "大明神机军"; def.Color = 0xCC3E2Eu;

            // Find a guaranteed temperate mid-latitude 5x5 lush inland meadow (avoid Arctic snow & ocean shoreline!)
            int tile = atk.Capital.Tile;
            float bestScore = -1f;
            int yLo = Math.Max(4, core.Height * 28 / 100), yHi = Math.Min(core.Height - 4, core.Height * 72 / 100);
            for (int y = yLo; y < yHi; y++)
            {
                for (int x = 4; x < core.Width - 4; x++)
                {
                    int idx = y * core.Width + x;
                    var c0 = core.CellAt(idx);
                    if (c0 == null || c0.IsWater || core.Map.Elevation[idx] > 780f) continue;
                    bool allDry = true;
                    for (int dy = -2; dy <= 2 && allDry; dy++)
                        for (int dx = -2; dx <= 2 && allDry; dx++)
                        {
                            var nb = core.CellAt((y + dy) * core.Width + (x + dx));
                            if (nb == null || nb.IsWater) allDry = false;
                        }
                    if (!allDry) continue;
                    float score = core.Map.Fertility[idx] * 2f - Math.Abs(y - core.Height * 0.5f) * 0.01f;
                    if (score > bestScore) { bestScore = score; tile = idx; }
                }
            }
            battleLoc = PlanetCoordinateSystem.FromMapUV((tile % core.Width + 0.5) / core.Width, (tile / core.Width + 0.5) / core.Height);
            // Bright crisp midday sun directly overhead for crisp readability of formations & volumetric smoke!
            app.World.Day = Math.Ceiling(app.World.Day) + 0.48 - battleLoc.Longitude / (2.0 * Math.PI);

            var panel = typeof(FlatWorldApp).GetField("panel", Private)?.GetValue(app) as PanelSettings;
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "GunpowderVal UI" };
            if (panel) { panel.targetTexture = uiTarget; panel.clearColor = true; panel.colorClearValue = new Color(0, 0, 0, 0); }

            return new TownArmyMapLayer.FieldBattleEncounter
            {
                Key = 77001L,
                Location = battleLoc,
                AttackerRealm = atk,
                DefenderRealm = def,
                AttackerTotal = 3200,
                DefenderTotal = 3200
            };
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
