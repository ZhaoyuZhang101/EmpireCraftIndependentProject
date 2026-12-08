using System;

namespace EmpireCraft.Core
{
    public sealed partial class RtsFieldBattleSim
    {
        public float ClampDomainX(RtsUnit u, float x)
        {
            float cx = ClampArenaX(x);
            if (u?.EeSpec == null || Theater != EeBattleTheater.Littoral || u.Domain == EeDomain.Air)
                return cx;

            if (u.Domain == EeDomain.Sea)
                return SeaOnWestSide ? Math.Min(ShorelineX - 2.6f, cx) : Math.Max(ShorelineX + 2.6f, cx);
            float shoreMargin = u.IsAmphibiousMarine ? .35f : .9f;
            return SeaOnWestSide ? Math.Max(ShorelineX + shoreMargin, cx) : Math.Min(ShorelineX - shoreMargin, cx);
        }

        void TickEeMultiDomainUnit(RtsUnit u, RtsTacticalOrder order, float dt)
        {
            var spec = u.EeSpec;

            if (u.HasManualMoveOrder)
            {
                float mdx = u.TargetX - u.X, mdz = u.TargetZ - u.Z;
                float mdist = (float)Math.Sqrt(mdx * mdx + mdz * mdz);
                if (mdist > 0.65f)
                {
                    u.Action = RtsUnitAction.Marching;
                    StepMoveSteered(u, u.TargetX, u.TargetZ, u.Speed * 1.12f, dt, 0.45f);
                    return;
                }
                u.HasManualMoveOrder = false;
            }

            RtsUnit enemy = null;
            if (u.ManualTargetUnitId >= 0)
            {
                var manual = FindUnit(u.ManualTargetUnitId);
                if (manual != null && manual.IsCombatCapable && EeUnitCatalog.CounterMultiplier(spec, manual.EeSpec ?? EeUnitCatalog.Get(EeUnitId.Clubman)) > 0f)
                    enemy = manual;
                else
                    u.ManualTargetUnitId = -1;
            }
            enemy ??= PickEeSmartTarget(u, order);
            if (enemy == null)
            {
                u.Action = RtsUnitAction.Idle;
                return;
            }
            u.TargetUnitId = enemy.UnitId;
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);

            // 1. Air Squadron Behavior
            if (u.Domain == EeDomain.Air)
            {
                u.Altitude = 6.6f + (float)Math.Sin(Elapsed * 1.8f + u.UnitId) * 0.65f;
                float orbitAng = Elapsed * 0.85f + u.UnitId * 1.3f;
                float passX = ClampArenaX(enemy.X + (float)Math.Cos(orbitAng) * 5.2f);
                float passZ = ClampArenaZ(enemy.Z + (float)Math.Sin(orbitAng) * 5.2f);
                StepMoveSteered(u, passX, passZ, u.Speed, dt, 0.25f);

                if (dist <= u.Range + 2.5f)
                {
                    u.ReloadTimer += dt;
                    u.Action = u.ReloadTimer >= u.ReloadSeconds * 0.78f ? RtsUnitAction.Firing : RtsUnitAction.Marching;
                    if (u.ReloadTimer >= u.ReloadSeconds)
                    {
                        u.ReloadTimer = 0f;
                        u.MuzzleFlashTimer = 0.25f;
                        FireEeProjectile(u, enemy);
                    }
                }
                return;
            }

            // 2. Siege & Artillery Battery FSM
            if (spec.Line == EeUnitLine.SiegeArtillery && Batteries.TryGetValue(u.UnitId, out var bat))
            {
                bool engaged = HasEnemyWithin(u, 2.35f);
                if (dist > u.Range && !engaged)
                {
                    u.Action = RtsUnitAction.Marching;
                    StepMoveSteered(u, enemy.X, enemy.Z, u.Speed, dt, u.Range * 0.86f);
                    return;
                }
                u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                bat.Tick(dt, dist <= u.Range, engaged);
                if (bat.JustFiredThisTick)
                {
                    u.MuzzleFlashTimer = 0.28f;
                    FireEeProjectile(u, enemy);
                }
                return;
            }

            // 3. Naval Warships (Escort / Capital / Submarine / Carrier)
            if (u.Domain == EeDomain.Sea)
            {
                float desiredRange = u.Range * 0.78f;
                if (dist > u.Range * 0.96f)
                {
                    u.Action = RtsUnitAction.Marching;
                    StepMoveSteered(u, ClampDomainX(u, enemy.X), enemy.Z, u.Speed, dt, desiredRange);
                    dx = enemy.X - u.X; dz = enemy.Z - u.Z;
                    dist = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (dist > u.Range * 1.15f) return;
                }
                else if (dist < 4.5f && spec.Line == EeUnitLine.NavalCapital)
                {
                    float backX = ClampDomainX(u, u.X - (dx / Math.Max(0.1f, dist)) * 3.0f);
                    StepMoveSteered(u, backX, u.Z, u.Speed * 0.7f, dt, 0.25f);
                }

                float nx = dx, nz = dz;
                Normalize(ref nx, ref nz);
                if (spec.Line is EeUnitLine.NavalCapital or EeUnitLine.NavalEscort)
                {
                    u.FacingX = -nz * 0.65f + nx * 0.75f;
                    u.FacingZ = nx * 0.65f + nz * 0.75f;
                    Normalize(ref u.FacingX, ref u.FacingZ);
                }
                else
                {
                    u.FacingX = nx; u.FacingZ = nz;
                }

                u.ReloadTimer += dt * (u.IsDisrupted ? 0.78f : 1f);
                u.Action = u.ReloadTimer >= u.ReloadSeconds * 0.80f ? RtsUnitAction.Firing : RtsUnitAction.Reloading;
                if (u.ReloadTimer >= u.ReloadSeconds)
                {
                    u.ReloadTimer = 0f;
                    u.MuzzleFlashTimer = 0.30f;
                    FireEeProjectile(u, enemy);
                }
                return;
            }

            // 4. Ranged Land Units (Bows, Crossbows, Muskets, Rifles, MG, ATGM/SAM, Tanks, Hover Mechs)
            if (spec.Trajectory != EeWeaponTrajectory.Melee)
            {
                bool isTankOrCav = spec.Line == EeUnitLine.CavalryArmor;
                var closeThreat = !isTankOrCav ? NearestSurfaceEnemy(u, 4.4f) : null;
                if (closeThreat != null && Distance(u, closeThreat) > 2.0f && order != RtsTacticalOrder.Hold && order != RtsTacticalOrder.Charge)
                {
                    float tdx = closeThreat.X - u.X, tdz = closeThreat.Z - u.Z;
                    Normalize(ref tdx, ref tdz);
                    u.Action = RtsUnitAction.Skirmishing;
                    StepMoveSteered(u, ClampDomainX(u, u.X - tdx * 3.2f), ClampArenaZ(u.Z - tdz * 2.2f), u.Speed, dt, 0.25f);
                    u.ReloadTimer = Math.Min(u.ReloadSeconds * 0.9f, u.ReloadTimer + dt * 0.65f);
                    return;
                }

                if (dist <= u.Range && (isTankOrCav || !HasEnemyWithin(u, 1.95f)))
                {
                    if (isTankOrCav && dist > u.Range * 0.62f && order != RtsTacticalOrder.Hold)
                        StepMoveSteered(u, ClampDomainX(u, enemy.X), enemy.Z, u.Speed * 0.65f, dt, u.Range * 0.58f);

                    u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                    u.ReloadTimer += dt * (u.IsDisrupted ? 0.76f : 1f);
                    u.Action = u.ReloadTimer >= u.ReloadSeconds * 0.80f ? RtsUnitAction.Firing : RtsUnitAction.Reloading;
                    if (u.ReloadTimer >= u.ReloadSeconds)
                    {
                        u.ReloadTimer = 0f;
                        u.MuzzleFlashTimer = 0.24f;
                        FireEeProjectile(u, enemy);
                    }
                    return;
                }

                if (order == RtsTacticalOrder.Hold)
                {
                    u.Action = RtsUnitAction.Idle;
                    u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                    return;
                }
                u.Action = RtsUnitAction.Marching;
                StepMoveSteered(u, ClampDomainX(u, enemy.X), enemy.Z, u.Speed, dt, Math.Max(1.8f, u.Range * 0.82f));
                return;
            }

            // 5. Melee Infantry, Pikemen, Chariots & Heavy Cavalry
            if (spec.Line == EeUnitLine.CavalryArmor)
            {
                TickCavalry(u, order, dt);
                return;
            }
            if (spec.AntiCavalryArmor)
            {
                var cavThreat = FindChargingEnemyCavalry(u, 6.2f);
                if (cavThreat != null && !HasEnemyWithin(u, 2.0f) && u.Cohesion >= 48f)
                {
                    u.Formation = RtsFormation.Square;
                    u.Action = RtsUnitAction.Bracing;
                    u.FacingX = cavThreat.X - u.X; u.FacingZ = cavThreat.Z - u.Z;
                    Normalize(ref u.FacingX, ref u.FacingZ);
                    return;
                }
            }
            if (u.Formation == RtsFormation.Square) u.Formation = RtsFormation.Line;

            if (dist > 1.90f)
            {
                bool charging = order == RtsTacticalOrder.Charge || dist < 4.8f || u.IsAmphibiousMarine;
                u.Action = charging ? RtsUnitAction.Charging : RtsUnitAction.Marching;
                u.ChargeMomentum = charging ? Math.Min(0.65f, u.ChargeMomentum + dt * 0.38f) : 0f;
                StepMoveSteered(u, ClampDomainX(u, enemy.X), enemy.Z, u.Speed * (charging ? 1.14f : 0.96f), dt, 1.55f);
            }
            else
            {
                u.Action = u.IsDisrupted ? RtsUnitAction.Disrupted : RtsUnitAction.Melee;
                u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                if (u.AttackCooldown <= 0f)
                {
                    u.AttackCooldown = Math.Max(0.75f, u.ReloadSeconds) * (u.IsDisrupted ? 1.25f : 1f);
                    EvaluateFlankArc(u, enemy, out bool flank, out bool rear);
                    float counterMul = enemy.EeSpec != null ? EeUnitCatalog.CounterMultiplier(spec, enemy.EeSpec) : 1f;
                    float chargeBonus = 1f + u.ChargeMomentum * 0.38f;
                    u.ChargeMomentum = 0f;

                    bool wasRouting = enemy.Action == RtsUnitAction.Routing;
                    float dmg = enemy.ApplyDamage(u.Attack * chargeBonus * counterMul, flank, spec.EpochTier >= 5,
                        cohesionShock: rear ? 14f : (flank ? 9f : 4f),
                        extraMoraleShock: rear ? 6f : (flank ? 3f : 0f),
                        rearAttack: rear, shockDirX: u.FacingX, shockDirZ: u.FacingZ);
                    TotalMeleeHits++;
                    if (flank || rear) TotalFlankHits++;
                    if (!wasRouting && enemy.Action == RtsUnitAction.Routing) OnRegimentBroken(enemy);
                    if (dmg > 4f) u.Kills += Math.Max(1, (int)(dmg / 9f));
                }
            }
        }

        void FireEeProjectile(RtsUnit shooter, RtsUnit target)
        {
            var spec = shooter.EeSpec;
            RtsProjectileKind kind = spec.Trajectory switch
            {
                EeWeaponTrajectory.BulletVolley => RtsProjectileKind.BulletVolley,
                EeWeaponTrajectory.Cannonball => RtsProjectileKind.Cannonball,
                EeWeaponTrajectory.ArtilleryShell => RtsProjectileKind.ArtilleryShell,
                EeWeaponTrajectory.Torpedo => RtsProjectileKind.Torpedo,
                EeWeaponTrajectory.GuidedMissile => RtsProjectileKind.GuidedMissile,
                EeWeaponTrajectory.AirBomb => RtsProjectileKind.AirBomb,
                EeWeaponTrajectory.LaserPulse => RtsProjectileKind.LaserPulse,
                _ => RtsProjectileKind.Arrow
            };

            if (kind is RtsProjectileKind.Cannonball or RtsProjectileKind.ArtilleryShell or RtsProjectileKind.Torpedo or RtsProjectileKind.AirBomb)
                TotalCannonSalvos++;
            else
                TotalArrowVolleys++;

            float duration = kind switch
            {
                RtsProjectileKind.LaserPulse => 0.22f,
                RtsProjectileKind.BulletVolley => 0.30f,
                RtsProjectileKind.GuidedMissile => 0.52f,
                RtsProjectileKind.AirBomb => 0.58f,
                RtsProjectileKind.Torpedo => 0.82f,
                _ => 0.66f
            };
            float arc = kind switch
            {
                RtsProjectileKind.LaserPulse or RtsProjectileKind.BulletVolley or RtsProjectileKind.Torpedo => 0.05f,
                RtsProjectileKind.GuidedMissile => 1.15f,
                RtsProjectileKind.AirBomb => 0.45f,
                RtsProjectileKind.ArtilleryShell => 3.10f,
                RtsProjectileKind.Cannonball => 2.45f,
                _ => 1.95f
            };
            bool ap = kind is not (RtsProjectileKind.Arrow or RtsProjectileKind.BulletVolley) || spec.EpochTier >= 7;

            Projectiles.Add(new RtsProjectile
            {
                Id = nextProjId++,
                SourceUnitId = shooter.UnitId,
                TargetUnitId = target.UnitId,
                Side = shooter.Side,
                Kind = kind,
                StartX = shooter.X, StartZ = shooter.Z, StartY = shooter.Altitude + 0.85f,
                TargetX = target.X, TargetZ = target.Z, TargetY = target.Altitude + 0.55f,
                Duration = duration,
                ArcHeight = arc,
                Damage = shooter.Attack,
                ArmorPiercing = ap
            });
        }

        RtsUnit NearestSurfaceEnemy(RtsUnit u, float maxRange)
        {
            RtsUnit best = null;
            float bestD2 = maxRange * maxRange;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side || e.Domain == EeDomain.Air) continue;
                float dx = e.X - u.X, dz = e.Z - u.Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD2) { bestD2 = d2; best = e; }
            }
            return best;
        }

        RtsUnit PickEeSmartTarget(RtsUnit u, RtsTacticalOrder order)
        {
            var spec = u.EeSpec;
            RtsUnit best = null;
            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side) continue;
                var eSpec = e.EeSpec ?? EeUnitCatalog.Get(EeUnitId.Clubman);
                float counter = EeUnitCatalog.CounterMultiplier(spec, eSpec);
                if (counter <= 0f) continue;

                if (Theater == EeBattleTheater.Littoral && spec.Trajectory == EeWeaponTrajectory.Melee && !u.IsAmphibiousMarine && e.Domain == EeDomain.Sea)
                    continue;

                float dx = e.X - u.X, dz = e.Z - u.Z;
                float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                float score = (dist + 3.5f) / Math.Max(0.45f, counter);
                if (order == RtsTacticalOrder.FocusArtillery && (eSpec.Line == EeUnitLine.SiegeArtillery || eSpec.Line == EeUnitLine.NavalCapital))
                    score *= 0.42f;
                if (e.IsWavering || e.IsDisrupted) score *= 0.76f;
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }
    }
}
