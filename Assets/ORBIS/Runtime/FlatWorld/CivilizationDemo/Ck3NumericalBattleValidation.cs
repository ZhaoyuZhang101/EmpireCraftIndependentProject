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
    /// End-to-End Unity 6000 D3D11 Play-Mode Validation of Dual-Mode CK3 Numerical ↔ Live 3D RTS Battle Architecture:
    ///   1) Non-Observed Mode on Map: Battle advances via Paradox CK3 4-phase numerical math (Maneuver -> Early -> Late -> Pursuit),
    ///      syncing real casualties & morale to CorpsData and rendering the bottom-center CK3 Numerical Battle Panel.
    ///   2) Observed Mode Handoff (Zoom In -> 3D RTS): Background CK3 ticking pauses strictly while live 3D RTS takes over
    ///      initialized from CK3's exact remaining troops, morale & Advantage modifier.
    ///   3) Exit Handoff (Zoom Out -> Map CK3): Live 3D RTS casualties, deserters & morale write seamlessly back into CK3 & CorpsData,
    ///      and background CK3 resumes through 3-day Pursuit aftermath to final victory!
    /// </summary>
    [InitializeOnLoad]
    public static class Ck3NumericalBattleValidation
    {
        const string Flag = "Ck3BattleVal.Out";
        const int Width = 1440, Height = 900;
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        static Ck3NumericalBattleValidation()
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(Flag, "")))
                EditorApplication.update += Step;
        }

        public static void Run()
        {
            string outDir = Arg("-ecCk3Out") ?? Path.GetFullPath("ValidationOutput/Ck3Battle");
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
        static City anchorCity;
        static PlanetLocation battleLoc;
        static Realm attackerRealm, defenderRealm;
        static CorpsData atkFieldCorps, defFieldCorps;
        static long trackedBattleKey = -1;
        static int preRtsAtk, preRtsDef, preRtsDay;
        static Ck3BattleSimulation completedBattle;
        static int rematchAtk, rematchDef;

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
            Debug.Log("[Ck3BattleVal] " + line);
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
                        SetupScenario(app, nav, townDemo, core);
                        stage = 1; waitFrames = 60;
                        break;

                    case 1:
                    {
                        var armyMap = townDemo.ArmyMap;
                        var enc = armyMap?.ActiveFieldBattles.FirstOrDefault(b =>
                            (b.AttackerCorps == atkFieldCorps && b.DefenderCorps == defFieldCorps) ||
                            (b.AttackerCorps == defFieldCorps && b.DefenderCorps == atkFieldCorps));
                        bool ready = nav.IsFlat && enc != null;
                        if (!ready && --waitFrames > 0) return;
                        if (!ready) { Check(false, "The two scenario corps met on the strategic map"); Finish(outDir, 1); return; }
                        if (waitFrames > 4) { waitFrames = 4; return; }
                        if (--waitFrames > 0) return;

                        trackedBattleKey = enc.Key;
                        // Advance ~9 battle days purely in NON-OBSERVED numerical mode (Maneuver -> EarlyBattle!)
                        core.FieldBattles.AdvanceTo(core,core.FieldBattles.CurrentDay+9);
                        armyMap.RefreshCampaignMap(core);

                        // Open the Battle Panel on the map!
                        armyMap.SelectedCorpsId = -1;
                        armyMap.InspectedFieldBattleKey = trackedBattleKey;
                        stage = 15; waitFrames = 6;
                        break;
                    }

                    case 15:
                    {
                        if (--waitFrames > 0) return;
                        var armyMap = townDemo.ArmyMap;
                        var hud = townDemo.BattleHud;
                        TownArmyMapLayer.FieldBattleEncounter enc = null;
                        bool hasEnc = armyMap != null && armyMap.TryGetInspectedFieldBattle(out enc);
                        var sim = hasEnc ? enc.Ck3Sim : null;

                        Check(sim != null && !sim.ObservedInRts && sim.BattleDay >= 8 &&
                              sim.Phase is Ck3BattlePhase.EarlyBattle or Ck3BattlePhase.LateBattle,
                            $"Non-observed battle advanced purely by numerical phases (day={sim?.BattleDay}, phase={sim?.Phase}, width={sim?.CombatWidth}, adv={sim?.NetAdvantage})");
                        Check(armyMap != null && armyMap.ActiveMapClashCount >= 2,
                            $"Both opposing 3D map phalanxes converged nose-to-nose in live clash animation (clashingArmies={armyMap?.ActiveMapClashCount ?? 0})");
                        Check(sim != null && sim.Attacker.AliveSoldiers < sim.Attacker.InitialSoldiers && sim.Defender.AliveSoldiers < sim.Defender.InitialSoldiers,
                            $"Daily Damage vs Toughness inflicted real numerical casualties (atk={sim?.Attacker.AliveSoldiers}/{sim?.Attacker.InitialSoldiers}, def={sim?.Defender.AliveSoldiers}/{sim?.Defender.InitialSoldiers})");
                        Check(sim != null && Mathf.RoundToInt(enc.AttackerCorps.strength) == sim.Attacker.AliveSoldiers &&
                              Mathf.RoundToInt(enc.DefenderCorps.strength) == sim.Defender.AliveSoldiers,
                            $"Numerical casualties synced 1:1 into map CorpsData (atkCorps={enc?.AttackerCorps.strength:0}, defCorps={enc?.DefenderCorps.strength:0})");
                        Check(hud != null && hud.IsCk3BattlePanelVisible && !hud.IsBottomRtsConsoleVisible && !hud.BattlePanelTitle.Contains("CK3"),
                            $"Map displays clean Battle Panel without 'CK3' text (title='{hud?.BattlePanelTitle}')");

                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "01_map_ck3_numerical_battle_panel.png"));

                        // Stage 2: Zoom IN -> Observe Live 3D RTS Battlefield handoff!
                        preRtsAtk = sim.Attacker.AliveSoldiers;
                        preRtsDef = sim.Defender.AliveSoldiers;
                        preRtsDay = sim.BattleDay;
                        townDemo.OpenFieldBattle(enc);
                        var opened = townDemo.ActiveFieldBattle?.Sim;
                        int enteredA = -1, enteredD = -1;
                        opened?.Summary(out enteredA, out enteredD, out _, out _, out _, out _);
                        Check(enteredA == preRtsAtk && enteredD == preRtsDef &&
                              opened.LastTacticalEvent.Contains("亲临第") && !opened.LastTacticalEvent.Contains("CK3"),
                            $"Exact survivors at RTS entry, map {preRtsAtk}/{preRtsDef}, field {enteredA}/{enteredD}");
                        stage = 2; waitFrames = 10;
                        break;
                    }

                    case 2:
                    {
                        if (--waitFrames > 0) return;
                        var armyMap = townDemo.ArmyMap;
                        var battle = townDemo.ActiveFieldBattle;
                        var hud = townDemo.BattleHud;
                        var sim = battle?.Encounter?.Ck3Sim;

                        // Verify background numerical ticking is strictly paused while observed in RTS!
                        core.FieldBattles.AdvanceTo(core,core.FieldBattles.CurrentDay+4);
                        bool ck3Paused = sim != null && sim.ObservedInRts && sim.BattleDay == preRtsDay;

                        Check(battle != null && ck3Paused && hud != null && !hud.IsCk3BattlePanelVisible,
                            $"Zoom-in paused background numerical ticking (ObservedInRts={sim?.ObservedInRts}, dayHeld={sim?.BattleDay}/{preRtsDay}) and switched to 3D RTS");

                        // Run 7.5 seconds of live 3D RTS combat (arrows, cannons, charges, melee, deserters!)
                        if (battle != null)
                        {
                            battle.Sim.PlayerOrder = RtsTacticalOrder.Advance;
                            for (int k = 0; k < 150; k++) battle.Sim.Tick(0.05f);
                            var sel = battle.Sim.Units.FirstOrDefault(u => u.Arm == RtsArmType.Cavalry && u.IsAlive)
                                ?? battle.Sim.Units.FirstOrDefault(u => u.IsAlive);
                            if (sel != null) battle.SelectedUnitId = sel.UnitId;
                        }
                        stage = 25; waitFrames = 6;
                        break;
                    }

                    case 25:
                    {
                        if (--waitFrames > 0) return;
                        var battle = townDemo.ActiveFieldBattle;
                        Check(battle != null && (battle.Sim.TotalMeleeHits >= 4 || battle.Sim.TotalArrowVolleys >= 1),
                            $"Live 3D RTS battle progressed after handoff (arrows={battle?.Sim.TotalArrowVolleys}, cannons={battle?.Sim.TotalCannonSalvos}, melee={battle?.Sim.TotalMeleeHits})");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "02_handoff_zoom_into_rts_battle.png"));

                        // Stage 3: Exit 3D RTS -> Return to Map -> Verify write-back & trigger defeated rout!
                        int leavingA = -1, leavingD = -1;
                        battle?.Sim.Summary(out leavingA, out leavingD, out _, out _, out _, out _);
                        townDemo.CloseFieldBattle(returnToMap: true);
                        var returned = battle?.Encounter?.Ck3Sim;
                        Check(returned != null && returned.Attacker.AliveSoldiers == leavingA && returned.Defender.AliveSoldiers == leavingD,
                            $"Exact survivors on return from RTS, field {leavingA}/{leavingD}, map {returned?.Attacker.AliveSoldiers}/{returned?.Defender.AliveSoldiers}");
                        stage = 3; waitFrames = 8;
                        break;
                    }

                    case 3:
                    {
                        if (--waitFrames > 0) return;
                        var armyMap = townDemo.ArmyMap;
                        armyMap.InspectedFieldBattleKey = trackedBattleKey;
                        bool hasEnc = armyMap.TryGetInspectedFieldBattle(out var enc);
                        var sim = hasEnc ? enc.Ck3Sim : null;

                        Check(sim != null && !sim.ObservedInRts &&
                              (sim.Attacker.AliveSoldiers < preRtsAtk || sim.Defender.AliveSoldiers < preRtsDef),
                            $"Exiting RTS resumed map mode and wrote RTS casualties back (atk {preRtsAtk}->{sim?.Attacker.AliveSoldiers}, def {preRtsDef}->{sim?.Defender.AliveSoldiers})");
                        Check(sim != null && Mathf.RoundToInt(enc.AttackerCorps.strength) == sim.Attacker.AliveSoldiers &&
                              Mathf.RoundToInt(enc.DefenderCorps.strength) == sim.Defender.AliveSoldiers,
                            $"RTS exit casualties propagated cleanly back into world map CorpsData");

                        // Finish battle through LateBattle + 3-day Pursuit -> trigger defeated army rout animation!
                        bool sawPursuit = sim != null && sim.Phase == Ck3BattlePhase.Pursuit;
                        int guard = 0;
                        while (sim != null && !sim.IsFinished && guard++ < 60)
                        {
                            sim.StepBattleDay();
                            if (sim.Phase == Ck3BattlePhase.Pursuit) sawPursuit = true;
                            TownArmyMapLayer.SyncCk3ToEncounterAndCorps(enc);
                        }
                        core.FieldBattles.Resolve(enc.Contact,core);
                        var loserCorps = sim?.WinnerSide == 0 ? enc.DefenderCorps : enc.AttackerCorps;
                        // Advance rout animation ~45% so we capture the live dramatic fleeing column + white rout flag + retreat arrow!
                        core.FieldBattles.AdvanceTo(core,core.FieldBattles.CurrentDay+2.2);
                        armyMap.RefreshCampaignMap(core);

                        TownArmyMapLayer.MapRoutState rout = null;
                        bool hasRout = loserCorps != null && armyMap.TryGetRoutState(loserCorps.id, out rout) && !rout.Completed && rout.Progress > 0.15f;
                        Check(sim != null && sawPursuit && sim.Phase == Ck3BattlePhase.Finished && sim.WinnerSide >= 0 && hasRout,
                            $"Battle resolved Pursuit aftermath & launched defeated army rout animation (winner={sim?.WinnerSide}, loser={loserCorps?.id}, routProg={rout?.Progress:0.00}, targetCity={rout?.TargetCity?.Name ?? "safeTile"})");

                        stage = 35; waitFrames = 5;
                        break;
                    }

                    case 35:
                    {
                        if (--waitFrames > 0) return;
                        var armyMap = townDemo.ArmyMap;
                        var hud = townDemo.BattleHud;
                        Check(hud != null && hud.IsCk3BattlePanelVisible && hud.BattlePanelTitle.StartsWith("会战落幕") && !hud.BattlePanelTitle.Contains("CK3"),
                            $"Aftermath panel shows clean '会战落幕' without 'CK3' (title='{hud?.BattlePanelTitle}')");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "03_return_to_map_ck3_aftermath.png"));

                        // Stage 4: Complete the defeated army's retreat away from the battlefield (entering friendly city if nearby!)
                        core.FieldBattles.AdvanceTo(core,core.FieldBattles.CurrentDay+8.0);
                        armyMap.RefreshCampaignMap(core);
                        stage = 4; waitFrames = 5;
                        break;
                    }

                    case 4:
                    {
                        if (--waitFrames > 0) return;
                        var armyMap = townDemo.ArmyMap;
                        armyMap.TryGetInspectedFieldBattle(out var enc);
                        var sim = enc?.Ck3Sim;
                        var loserCorps = sim?.WinnerSide == 0 ? enc.DefenderCorps : enc.AttackerCorps;
                        TownArmyMapLayer.MapRoutState rout = null;
                        bool completedRout = loserCorps != null && armyMap.TryGetRoutState(loserCorps.id, out rout) &&
                                             rout.Completed && loserCorps.zone_id == rout.TargetTile && loserCorps.zone_id != enc.Tile;
                        Check(completedRout,
                            $"Defeated army physically retreated away from battlefield (battleTile={enc?.Tile} -> newTile={loserCorps?.zone_id}, enteredCity={rout?.EnteredCity}, city='{rout?.TargetCity?.Name ?? "none"}')");
                        CaptureComposite(app, cam, nav, Path.Combine(outDir, "04_aftermath_defeated_fled_into_city.png"));

                        // A new order after the retreat brings the same units back together, with 60 replacements for the loser.
                        completedBattle = sim;
                        if (loserCorps != null) { loserCorps.strength += 60; loserCorps.org = 80; }
                        atkFieldCorps.zone_id = defFieldCorps.zone_id = enc.Tile;
                        atkFieldCorps.target_zone_id = defFieldCorps.target_zone_id = -1;
                        atkFieldCorps.task = defFieldCorps.task = "attack";
                        rematchAtk = Mathf.RoundToInt(enc.AttackerCorps.strength);
                        rematchDef = Mathf.RoundToInt(enc.DefenderCorps.strength);
                        core.FieldBattles.Survey(core);
                        stage = 5; waitFrames = 20;
                        break;
                    }
                    case 5:
                    {
                        var rematch = townDemo.ArmyMap.ActiveFieldBattles.FirstOrDefault(b => b.Key == trackedBattleKey)?.Ck3Sim;
                        if (rematch == null && --waitFrames > 0) return;
                        Check(rematch != null && rematch != completedBattle &&
                              rematch.Attacker.InitialSoldiers == rematchAtk && rematch.Defender.InitialSoldiers == rematchDef,
                            $"The same corps start another encounter from their current forces ({rematch?.Attacker.InitialSoldiers}/{rematch?.Defender.InitialSoldiers})");
                        Check(unityErrors == 0, $"Zero Unity console errors during battle/clash/rout validation (got {unityErrors})");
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

        static void SetupScenario(FlatWorldApp app, FlatScrollNavigator nav, TownCivilizationDemo townDemo, EmpireWorld core)
        {
            core.Activate();
            var realms = core.LiveRealms.Where(r => r.Capital != null && r.Capital.Alive).ToList();
            var showSite = townDemo.DemonstrationSite;
            anchorCity = (showSite != null && !showSite.Village && showSite.Key >= 0 && showSite.Key < core.Cities.Count)
                ? core.Cities[showSite.Key] : null;
            if (anchorCity == null || !anchorCity.Alive || anchorCity.Realm == null) anchorCity = realms[0].Capital;
            defenderRealm = anchorCity.Realm;
            attackerRealm = realms.First(r => r != defenderRealm);

            var cDef = core.Cultures.NewCulture(defenderRealm.Ruler);
            cDef.Family = "Huaxia"; cDef.Name = "华夏";
            defenderRealm.SetCulture(cDef); defenderRealm.Name = "大齐"; defenderRealm.Color = 0xD4523Au;
            foreach (var c in defenderRealm.Cities) if (c.Alive) c.SetCulture(cDef);

            var cAtk = core.Cultures.NewCulture(attackerRealm.Ruler);
            cAtk.Family = "Roma"; cAtk.Name = "罗马";
            attackerRealm.SetCulture(cAtk); attackerRealm.Name = "罗马"; attackerRealm.Color = 0x3676CCu;
            foreach (var c in attackerRealm.Cities) if (c.Alive) c.SetCulture(cAtk);

            if (!attackerRealm.IsAtWarWith(defenderRealm))
                WorldOps.StartWar(core, attackerRealm, defenderRealm);

            int sx = anchorCity.Tile % core.Width, sy = anchorCity.Tile / core.Width;
            int fieldTileA = FindLandTile(core, sx - 3, sy - 1, sx - 3, sy + 1, sx + 3, sy - 1, sx - 2, sy - 2);
            int fieldTileB = FindLandTile(core, fieldTileA % core.Width - 1, fieldTileA / core.Width,
                fieldTileA % core.Width + 1, fieldTileA / core.Width,
                fieldTileA % core.Width, fieldTileA / core.Width - 1);
            battleLoc = PlanetCoordinateSystem.FromMapUV((fieldTileA % core.Width + 0.5) / core.Width, (fieldTileA / core.Width + 0.5) / core.Height);

            app.World.Day = Math.Ceiling(app.World.Day) + 0.48 - battleLoc.Longitude / (2.0 * Math.PI);

            var atkCorpsList = CorpsSystem.Of(attackerRealm);
            var defCorpsList = CorpsSystem.Of(defenderRealm);
            atkCorpsList.Clear();
            defCorpsList.Clear();

            atkFieldCorps = new CorpsData
            {
                id = 95001, serial = 1, kingdom_id = attackerRealm.Id, home_city_id = attackerRealm.Capital.Id,
                arm = (int)CorpsArmSystem.Arm.Cavalry,
                strength = 1920f, full = 2000f, org = 96f,
                task = "attack", sector_city_id = anchorCity.Id,
                zone_id = fieldTileB, target_zone_id = fieldTileA, march_progress = 0.35f
            };
            defFieldCorps = new CorpsData
            {
                id = 96001, serial = 1, kingdom_id = defenderRealm.Id, home_city_id = anchorCity.Id,
                arm = (int)CorpsArmSystem.Arm.Infantry,
                strength = 1360f, full = 1600f, org = 92f,
                task = "attack", sector_city_id = anchorCity.Id,
                zone_id = fieldTileA, target_zone_id = fieldTileB, march_progress = 0.35f
            };
            atkCorpsList.Add(atkFieldCorps);
            defCorpsList.Add(defFieldCorps);
            core.FieldBattles.Survey(core);

            nav.Focus(battleLoc, app.CalendarDay);

            var panel = Get<PanelSettings>(app, "panel");
            uiTarget = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "Ck3BattleVal UI" };
            panel.targetTexture = uiTarget;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
        }

        static int FindLandTile(EmpireWorld core, params int[] xyPairs)
        {
            for (int i = 0; i + 1 < xyPairs.Length; i += 2)
            {
                int x = ((xyPairs[i] % core.Width) + core.Width) % core.Width;
                int y = Mathf.Clamp(xyPairs[i + 1], 1, core.Height - 2);
                int idx = y * core.Width + x;
                var cell = core.CellAt(idx);
                if (cell != null && !cell.IsWater) return idx;
            }
            return anchorCity.Tile;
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
