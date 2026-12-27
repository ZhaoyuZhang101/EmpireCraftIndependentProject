using System;

namespace EmpireCraft.Core
{
    public sealed partial class RtsFieldBattleSim
    {
        public bool OverWater(float x) => Theater == EeBattleTheater.Naval ||
            Theater == EeBattleTheater.Littoral && (SeaOnWestSide ? x < ShorelineX : x > ShorelineX);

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
            if (spec.Id==EeUnitId.BatteringRam)
            {
                // A ram has to reach the target. It cannot fire a projectile or shoot at aircraft.
                EngageMeleeOrAdvance(u,enemy,order,dt);
                return;
            }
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
                bool anchored = order == RtsTacticalOrder.Hold && !Autonomous(u) && u.ManualTargetUnitId < 0;
                if (!anchored)
                    SailBattleLine(u, enemy, dist, dt);
                float seaRange=Distance(u,enemy);
                if (seaRange > u.Range*1.02f)
                {
                    u.Action=anchored ? RtsUnitAction.Idle : RtsUnitAction.Marching;
                    return;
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
                if (closeThreat!=null && Distance(u,closeThreat)<=2f)
                {
                    // Trapped archers and riflemen defend themselves instead of walking in place.
                    EngageMeleeOrAdvance(u,closeThreat,order,dt);
                    return;
                }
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

            if (order==RtsTacticalOrder.Hold && dist>1.90f)
            {
                u.Action=RtsUnitAction.Bracing;
                u.FacingX=dx; u.FacingZ=dz; Normalize(ref u.FacingX,ref u.FacingZ);
                return;
            }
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
                if (CountEnemiesWithin(u,2.3f)<=1)
                {
                    u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                }
                if (u.AttackCooldown <= 0f)
                {
                    u.AttackCooldown = Math.Max(0.75f, u.ReloadSeconds) * (u.IsDisrupted ? 1.25f : 1f);
                    EvaluateFlankArc(u, enemy, out bool flank, out bool rear);
                    float counterMul = enemy.EeSpec != null ? EeUnitCatalog.CounterMultiplier(spec, enemy.EeSpec) : 1f;
                    float chargeBonus = 1f + u.ChargeMomentum * 0.38f;
                    u.ChargeMomentum = 0f;

                    bool wasRouting = enemy.Action == RtsUnitAction.Routing;
                    Strike(u,enemy,u.Attack * chargeBonus * counterMul, flank, spec.EpochTier >= 5,
                        cohesionShock: rear ? 14f : (flank ? 9f : 4f),
                        extraMoraleShock: rear ? 6f : (flank ? 3f : 0f),
                        rearAttack: rear, shockDirX: u.FacingX, shockDirZ: u.FacingZ);
                    TotalMeleeHits++;
                    if (flank || rear) TotalFlankHits++;
                    if (!wasRouting && enemy.Action == RtsUnitAction.Routing) OnRegimentBroken(enemy);

                }
            }
        }

        // Preserve steerage while firing. Escorts close, gunships cross the
        // enemy bearing and carriers stand off. A recent hit prompts a short
        // evasive turn. The firing solution is independent of the hull heading.
        void SailBattleLine(RtsUnit u, RtsUnit enemy, float distance, float dt)
        {
            bool escort=u.EeSpec.Line==EeUnitLine.NavalEscort;
            bool carrier=u.EeSpec.Id==EeUnitId.AircraftCarrier;
            float desired=u.Range*(escort ? .64f : carrier ? .90f : .76f);
            float nx=enemy.X-u.X, nz=enemy.Z-u.Z;
            Normalize(ref nx,ref nz);
            float close=Math.Clamp((distance-desired)/Math.Max(2,desired*.32f),-1f,1f);
            // Sail in column with a shared tack. The long axis is north-south
            // at deployment. Turn back before reaching the chart boundary.
            if (u.Z>ArenaHalfZ-5f)u.FlankWaySign=-1;
            if (u.Z<5f-ArenaHalfZ)u.FlankWaySign=1;
            float traverse=u.FlankWaySign*(u.Side==0?1:-1)*(1f-.84f*Math.Abs(close));
            if (Elapsed-u.LastStruckAt<1.1f) traverse*=1.65f;
            float vx=nx*close-nz*traverse, vz=nz*close+nx*traverse;
            foreach (var ally in Units)
            {
                if (ally==u || ally.Side!=u.Side || ally.Domain!=EeDomain.Sea || !ally.IsAlive)continue;
                float ax=u.X-ally.X, az=u.Z-ally.Z;
                float d2=ax*ax+az*az;
                if (d2>54f)continue;
                float repel=1.35f*(1f/(float)Math.Sqrt(Math.Max(.01f,d2))-1f/7.35f);
                vx+=ax*repel; vz+=az*repel;
            }
            if (Theater==EeBattleTheater.Littoral && Math.Abs(u.X-ShorelineX)<4.5f)
                vx=SeaOnWestSide ? Math.Min(-.2f,vx) : Math.Max(.2f,vx);
            Normalize(ref vx,ref vz);
            float turn=(float)Math.Atan2(u.FacingX*vz-u.FacingZ*vx,u.FacingX*vx+u.FacingZ*vz);
            float cap=dt*(escort?1.65f:1.1f);
            float angle=Math.Clamp(turn,-cap,cap);
            float c=(float)Math.Cos(angle),s=(float)Math.Sin(angle);
            float hx=u.FacingX*c-u.FacingZ*s,hz=u.FacingZ*c+u.FacingX*s;
            Normalize(ref hx,ref hz);
            float throttle=(.24f+.74f*Math.Abs(close))*Math.Max(.24f,hx*vx+hz*vz);
            float step=u.Speed*dt*throttle*(u.IsDisrupted?.63f:1f);
            u.FacingX=hx; u.FacingZ=hz;
            u.X=ClampDomainX(u,u.X+hx*step);
            u.Z=ClampArenaZ(u.Z+hz*step);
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

            Launch(new RtsProjectile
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
                score*=Priority(u,e,dist);
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }
    }
}
