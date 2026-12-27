#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        // Exercise the same chart samples the renderer projects onto the
        // globe. No campaign corps, camera or global clock is changed.
        internal static string CheckSortieMotion()
        {
            static void Require(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("SORTIE " + message);
            }
            int runs = 0, crossings = 0, strikes = 0, substeps = 0;
            float maxStep60 = 0, maxTurn60 = 0, maxLateral = 0;
            foreach (int fps in new[] { 24, 30, 60, 120 })
            {
                float dt = 1f / fps;
                var guard = new GuardStep();
                Vector3 previous = default;
                for (int frame = 0; frame <= fps; frame++)
                {
                    int tick = frame * 20 / fps;
                    float remainder = frame * dt - tick * .05f;
                    var goal = new Vector3(tick * .1f, tick * .02f, 0);
                    var foot = guard.Sample(goal, Vector2.right, dt, remainder);
                    Require((foot - previous).magnitude < 2.05f * dt + .0001f, "guard step exceeded walking speed");
                    Require(guard.Sample(goal, Vector2.left, 0, remainder) == foot, "paused guard moved");
                    if (frame > 0 && tick == (frame - 1) * 20 / fps && foot != previous) substeps++;
                    previous = foot;
                }
                Require(previous.x > 1.89f, "guard failed to advance");
                foreach (var outward in new[] { Vector2.down, Vector2.right, Vector2.up, Vector2.left })
                foreach (float flank in new[] { -7.85f, 1.4f, 7.85f })
                {
                    var gate = new Vector2(3, -8);
                    var tangent = new Vector2(-outward.y, outward.x);
                    var wall = gate + tangent * flank;
                    var battery = wall + outward * 4.75f;
                    var sim = new RtsSiegeTacticalSim("A", "Roma", 0, "D", "Huaxia", 1,
                        gate.x, gate.y, outward.x, outward.y, battery.x, battery.y, wall.x, wall.y);
                    var units = new[] { sim.SortieCavalry, sim.SortieInfantry };
                    var files = new SortieFrame[2];
                    var last = new Vector2[5];
                    float initial = sim.SiegeBattery.Unit.Hp;
                    sim.OrderSortie();
                    sim.Tick(.1f, true, gatePassable: false);
                    Require(units[0].X == units[0].HomeX && units[0].Z == units[0].HomeZ, "left through closed gate");
                    int crossed = 0;
                    for (int frame = 0; frame < 11 * fps; frame++)
                    {
                        if (frame == 3 * fps)
                        {
                            Require(sim.SiegeBattery.Unit.Hp < initial, "sortie never damaged the battery");
                            sim.OrderRecall();
                            Require(!sim.SortieActive && sim.SortieDeployed, "gate shut on recall");
                        }
                        sim.Tick(dt, true);
                        for (int n = 0; n < units.Length; n++)
                        {
                            var unit = units[n];
                            if (unit.Action == RtsUnitAction.Idle) continue;
                            ref var file = ref files[n];
                            float yaw = file.Yaw;
                            file.Sample(unit, dt);
                            if (file.Strike) strikes++;
                            float turn = Mathf.Abs(Mathf.DeltaAngle(yaw, file.Yaw));
                            if (frame > 0) Require(turn <= dt * 360 + .001f, "instantaneous turn");
                            int count = n == 0 ? 2 : 3;
                            for (int i = 0; i < count; i++)
                            {
                                int id = 2 * n + i;
                                var point = file.Position(i, count);
                                var before = last[id];
                                last[id] = point;
                                if (frame == 0) continue;
                                float step = Vector2.Distance(before, point);
                                Require(step <= dt * 7.2f + .0001f, $"slot {id} moved {step} at {fps} fps");
                                if (fps == 60) { maxStep60 = Mathf.Max(step, maxStep60); maxTurn60 = Mathf.Max(turn, maxTurn60); }
                                float a = Vector2.Dot(before - gate, outward), b = Vector2.Dot(point - gate, outward);
                                if ((a < 0) == (b < 0)) continue;
                                var crossing = Vector2.Lerp(before, point, -a / (b - a));
                                float lateral = Mathf.Abs(Vector2.Dot(crossing - gate, tangent));
                                maxLateral = Mathf.Max(lateral, maxLateral);
                                Require(lateral + (n == 0 ? .405f : .22f) < TownFortifications.PortalHalf,
                                    $"slot {id} crossed wall at {lateral:F3} m");
                                crossed++;
                            }
                            var frozen = file.Position(0, count);
                            sim.Tick(0, true);
                            file.Sample(unit, 0);
                            Require(file.Position(0, count) == frozen && !file.Strike, "paused unit moved or hit");
                        }
                        if (!sim.SortieDeployed) break;
                    }
                    Require(crossed == 10 && !sim.SortieDeployed, $"missing guard on return, crossings={crossed}");
                    crossings += crossed;
                    runs++;
                }
            }
            Require(substeps > 0 && strikes > 0, "missing interpolation or hit");

            // Recall before leaving the arch, then remove a rider and rout
            // the rest on the flank. Neither case should send them back out.
            var retreat = new RtsSiegeTacticalSim("A", "Roma", 0, "D", "Huaxia", 1, 0, 0, 0, -1, 8, -5, 8, 0);
            retreat.OrderSortie();
            retreat.Tick(.15f, true);
            retreat.OrderRecall();
            for (int i = 0; i < 20; i++)
            {
                retreat.Tick(.05f, true);
                Require(retreat.SortieCavalry.Z > 0, "early recall turned outward");
            }
            Require(!retreat.SortieDeployed, "early recall never arrived");
            retreat.OrderSortie();
            for (int i = 0; i < 44; i++) retreat.Tick(.05f, true);
            var riders = retreat.SortieCavalry;
            var fileBeforeLoss = new SortieFrame();
            fileBeforeLoss.Sample(riders, .05f);
            var survivor = fileBeforeLoss.Position(0, 2);
            riders.Hp = riders.MaxHp * .47f;
            riders.ModifyMorale(-100f);
            retreat.SortieInfantry.ApplyDamage(10000, false, true);
            fileBeforeLoss.Sample(riders, 0);
            Require(SortieFrame.Survivors(riders, 2) == 1 && fileBeforeLoss.Position(0, 2) == survivor &&
                SortieFrame.Survivors(retreat.SortieInfantry, 3) == 0, "loss reassigned a surviving file");
            retreat.OrderRecall();
            for (int i = 0; i < 100; i++)
            {
                retreat.Tick(.05f, true);
                if (Mathf.Abs(riders.Z) < .3f) Require(Mathf.Abs(riders.X) < 1, "rout crossed wall");
                if (i > 70) Require(!retreat.SortieDeployed, "routed survivor reappeared at home");
            }
            return $"SORTIE runs={runs} gateCrossings={crossings} maxLateralM={maxLateral:F3} " +
                $"peakStep60M={maxStep60:F3} peakTurn60Deg={maxTurn60:F2} strikes={strikes} guardSubsteps={substeps} recall/loss/rout=pass";
        }
    }
}
#endif
