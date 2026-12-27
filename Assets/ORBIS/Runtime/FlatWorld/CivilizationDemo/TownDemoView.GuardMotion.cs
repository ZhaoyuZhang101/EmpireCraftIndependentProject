using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        GuardStep[] guardSteps;
        float guardClock;

        static float Bearing(Vector2 heading) => Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;

        // Keep samples in settlement metres. A moving camera may replace the
        // surface frame between any two draws, including while paused.
        struct GuardStep
        {
            const float Tick = .05f; // TownCivilizationDemo.RunWork
            bool valid;
            Vector3 from, to;
            float age, lastRemainder;
            internal float Yaw;
            internal Vector3 Foot;
            internal Vector2 Chart => new Vector2(Foot.x, Foot.z);
            internal bool InTransit => age < Tick && from != to;

            internal Vector3 Sample(Vector3 point, Vector2 heading, float dt, float remainder)
            {
                float target = heading.sqrMagnitude > .0001f ? Bearing(heading) : Yaw;
                if (!valid || dt <= 0 && point != to)
                {
                    valid = true;
                    from = to = point;
                    age = Tick;
                    Yaw = target;
                }
                else if (dt > 0)
                {
                    if (point != to)
                    {
                        // Fast forward can run several complete ticks this frame.
                        // Only the last of them needs fractional interpolation.
                        float ticks = Mathf.Max(1, Mathf.RoundToInt((lastRemainder + dt - remainder) / Tick));
                        from = Vector3.Lerp(to, point, 1 - 1 / ticks);
                        to = point;
                        age = remainder;
                    }
                    else age = Mathf.Min(Tick, age + dt);
                    Yaw = Mathf.MoveTowardsAngle(Yaw, target, dt * 400);
                }
                lastRemainder = remainder;
                return Foot = Vector3.Lerp(from, to, age / Tick);
            }
        }

        struct SortieFrame
        {
            bool valid, mounted;
            Vector2 center, front;
            float fileYaw, previousCooldown;
            internal float Yaw, Pace;
            internal bool Strike;

            internal static int Survivors(RtsUnit unit, int count) => unit.IsAlive && unit.Action != RtsUnitAction.Idle
                ? Mathf.Clamp(Mathf.CeilToInt(count * unit.HpRatio), 0, count) : 0;

            internal void Sample(RtsUnit unit, float dt)
            {
                mounted = unit.Arm == RtsArmType.Cavalry;
                var point = new Vector2(unit.X, unit.Z);
                var facing = new Vector2(unit.FacingX, unit.FacingZ);
                float target = facing.sqrMagnitude > .0001f ? Bearing(facing) : Yaw;
                if (!valid) Yaw = fileYaw = target;
                else
                {
                    Yaw = Mathf.MoveTowardsAngle(Yaw, target, dt * 360);
                    // The file is an unoriented line. On recall each soldier
                    // turns in his own place instead of swapping wings.
                    float turn = Mathf.DeltaAngle(fileYaw, target);
                    if (turn > 90) turn -= 180;
                    else if (turn < -90) turn += 180;
                    fileYaw += Mathf.Clamp(turn, -dt * 140, dt * 140);
                }
                front = new Vector2(Mathf.Sin(fileYaw * Mathf.Deg2Rad), Mathf.Cos(fileYaw * Mathf.Deg2Rad));
                if (dt > 0)
                    Pace = valid && (point - center).sqrMagnitude > .00000001f
                        ? mounted ? 1.55f : 1f : 0;
                Strike = valid && dt > 0 && unit.Action == RtsUnitAction.SortieEngage &&
                    unit.AttackCooldown > previousCooldown;
                previousCooldown = unit.AttackCooldown;
                center = point;
                valid = true;
            }

            internal Vector2 Position(int slot, int count)
            {
                float lateral = (slot - (count - 1) * .5f) * (mounted ? .92f : .62f);
                // Both riders share a rank. Offsetting the entire rank behind
                // its pivot swung the outside horse into the gate on a turn.
                float depth = mounted ? 0 : -(slot % 2) * .45f;
                return center + new Vector2(-front.y, front.x) * lateral + front * depth;
            }
        }
    }
}
