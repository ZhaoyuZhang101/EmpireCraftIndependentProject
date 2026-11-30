using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public enum RtsArmType : byte
    {
        Infantry = 0,
        Archer = 1,
        Cavalry = 2,
        Artillery = 3
    }

    public enum RtsFormation : byte
    {
        Line = 0,
        Wedge = 1,
        Square = 2,
        Battery = 3
    }

    public enum RtsFormationTier : byte
    {
        Skirmish = 0,     // 散兵小队 (2x1 / 1-2人模)
        Company = 1,      // 轻营小阵 (2x2 / 3-4人模)
        Standard = 2,     // 标准战阵 (3x2 / 5-6人模)
        MainPhalanx = 3,  // 主力方阵 (4x3 / 7-12人模)
        GrandPhalanx = 4  // 大军重阵 (5x3 / 9-15人模)
    }

    /// <summary>
    /// Troop-count-driven condensed phalanx layout:
    /// Dynamically shrinks or expands visible normal-human-sized soldier formations as headcount varies
    /// across marching armies on the map and live regiments in 3D field/siege battles!
    /// </summary>
    public readonly struct RtsFormationSpec
    {
        public readonly RtsFormationTier Tier;
        public readonly RtsArmType Arm;
        public readonly int Columns;
        public readonly int Rows;
        public readonly int ModelCount;
        public readonly float LateralSpacing;
        public readonly float DepthSpacing;
        public readonly string DisplayName;

        public RtsFormationSpec(RtsFormationTier tier, RtsArmType arm, int cols, int rows, int models, float lat, float dep, string name)
        {
            Tier = tier;
            Arm = arm;
            Columns = cols;
            Rows = rows;
            ModelCount = models;
            LateralSpacing = lat;
            DepthSpacing = dep;
            DisplayName = name;
        }

        public static RtsFormationSpec ForArmyStrength(int troops, RtsArmType arm)
        {
            int n = Math.Max(1, troops);
            if (arm == RtsArmType.Artillery)
            {
                if (n < 180) return new RtsFormationSpec(RtsFormationTier.Skirmish, arm, 2, 1, 2, 1.05f, 0.90f, "单炮轻阵 (2模)");
                if (n < 600) return new RtsFormationSpec(RtsFormationTier.Company, arm, 3, 1, 3, 1.05f, 0.90f, "炮兵连阵 (3模)");
                return new RtsFormationSpec(RtsFormationTier.Standard, arm, 2, 2, 4, 1.15f, 1.05f, "重炮大阵 (4模)");
            }
            if (arm == RtsArmType.Cavalry)
            {
                if (n < 150) return new RtsFormationSpec(RtsFormationTier.Skirmish, arm, 2, 1, 2, 1.10f, 1.05f, "轻骑游哨 (2骑)");
                if (n < 400) return new RtsFormationSpec(RtsFormationTier.Company, arm, 3, 2, 3, 1.10f, 1.05f, "锋矢轻骑 (3骑)");
                if (n < 900) return new RtsFormationSpec(RtsFormationTier.Standard, arm, 3, 2, 5, 1.10f, 1.05f, "突击楔阵 (5骑)");
                if (n < 1600) return new RtsFormationSpec(RtsFormationTier.MainPhalanx, arm, 4, 3, 7, 1.08f, 1.02f, "铁骑大楔 (7骑)");
                return new RtsFormationSpec(RtsFormationTier.GrandPhalanx, arm, 5, 3, 9, 1.05f, 1.00f, "万骑重阵 (9骑)");
            }
            if (n < 150) return new RtsFormationSpec(RtsFormationTier.Skirmish, arm, 2, 1, 2, 0.88f, 0.88f, "散兵小队 (2×1)");
            if (n < 400) return new RtsFormationSpec(RtsFormationTier.Company, arm, 2, 2, 4, 0.85f, 0.86f, "百人小阵 (2×2)");
            if (n < 800) return new RtsFormationSpec(RtsFormationTier.Standard, arm, 3, 2, 6, 0.82f, 0.84f, "标准方阵 (3×2)");
            if (n < 1500) return new RtsFormationSpec(RtsFormationTier.MainPhalanx, arm, 4, 3, 12, 0.78f, 0.82f, "主力方阵 (4×3)");
            return new RtsFormationSpec(RtsFormationTier.GrandPhalanx, arm, 5, 3, 15, 0.76f, 0.80f, "大军重阵 (5×3)");
        }

        public static RtsFormationSpec ForRegiment(int soldiersAlive, RtsArmType arm)
        {
            int n = Math.Max(0, soldiersAlive);
            if (n == 0) return new RtsFormationSpec(RtsFormationTier.Skirmish, arm, 1, 1, 0, 0.85f, 0.85f, "已溃散");
            if (arm == RtsArmType.Artillery)
            {
                if (n <= 25) return new RtsFormationSpec(RtsFormationTier.Skirmish, arm, 2, 1, 2, 1.10f, 0.90f, "残编炮位 (2模)");
                return new RtsFormationSpec(RtsFormationTier.Company, arm, 3, 1, 3, 1.10f, 0.90f, "满编炮连 (3模)");
            }
            if (arm == RtsArmType.Cavalry)
            {
                if (n <= 20) return new RtsFormationSpec(RtsFormationTier.Skirmish, arm, 2, 1, 2, 1.15f, 1.05f, "残骑散阵 (2骑)");
                if (n <= 55) return new RtsFormationSpec(RtsFormationTier.Company, arm, 3, 2, 3, 1.12f, 1.05f, "轻骑楔阵 (3骑)");
                if (n <= 110) return new RtsFormationSpec(RtsFormationTier.Standard, arm, 3, 2, 5, 1.10f, 1.02f, "锋矢铁骑 (5骑)");
                return new RtsFormationSpec(RtsFormationTier.MainPhalanx, arm, 4, 3, 7, 1.08f, 1.00f, "重骑大楔 (7骑)");
            }
            if (n <= 25) return new RtsFormationSpec(RtsFormationTier.Skirmish, arm, 2, 1, 2, 0.90f, 0.88f, "残编散兵 (2×1)");
            if (n <= 65) return new RtsFormationSpec(RtsFormationTier.Company, arm, 2, 2, 4, 0.85f, 0.86f, "轻营小阵 (2×2)");
            if (n <= 125) return new RtsFormationSpec(RtsFormationTier.Standard, arm, 3, 2, 6, 0.82f, 0.84f, "标准战阵 (3×2)");
            if (n <= 210) return new RtsFormationSpec(RtsFormationTier.MainPhalanx, arm, 4, 3, 12, 0.78f, 0.82f, "主力方阵 (4×3)");
            return new RtsFormationSpec(RtsFormationTier.GrandPhalanx, arm, 5, 3, 15, 0.76f, 0.80f, "重型大方阵 (5×3)");
        }

        public void SlotOffset(int index, out float lateral, out float depth)
        {
            if (ModelCount <= 1 || index <= 0 && Arm == RtsArmType.Artillery)
            {
                lateral = 0f;
                depth = 0f;
                return;
            }
            if (Arm == RtsArmType.Artillery)
            {
                // Slot 0 = Cannon + Gunner at center; Slots 1..3 = Escort crew flanking behind!
                int e = index - 1;
                lateral = e == 0 ? 1.08f : (e == 1 ? -1.08f : 0f);
                depth = e == 2 ? -1.05f : -0.45f;
                return;
            }
            if (Arm == RtsArmType.Cavalry)
            {
                // Classic triangular Wedge / V-Chevron formation!
                if (index == 0) { lateral = 0f; depth = 0.85f; return; }
                int pair = (index - 1) / 2 + 1;
                float side = (index & 1) == 1 ? -1f : 1f;
                lateral = side * pair * LateralSpacing;
                depth = 0.85f - pair * DepthSpacing;
                return;
            }
            // Disciplined multi-rank rectangular Phalanx (front rank leads at +depth, rear ranks follow!)
            int cols = Math.Max(1, Columns);
            int row = index / cols;
            int col = index % cols;
            int rowCount = Math.Max(1, (ModelCount + cols - 1) / cols);
            int colsInRow = (row == rowCount - 1) ? Math.Max(1, ModelCount - row * cols) : cols;
            lateral = (col - (colsInRow - 1) * 0.5f) * LateralSpacing;
            depth = ((rowCount - 1) * 0.5f - row) * DepthSpacing;
        }
    }

    public enum RtsUnitAction : byte
    {
        Idle = 0,
        Marching = 1,
        Charging = 2,
        Melee = 3,
        Reloading = 4,
        Aiming = 5,
        Firing = 6,
        SortieAssemble = 7,
        SortieCharge = 8,
        SortieEngage = 9,
        SortieFallback = 10,
        Disrupted = 11,
        Routing = 12,
        Destroyed = 13
    }

    public enum RtsTacticalOrder : byte
    {
        Hold = 0,
        Advance = 1,
        Charge = 2,
        Flank = 3,
        FocusArtillery = 4,
        Sortie = 5,
        Recall = 6
    }

    public enum RtsProjectileKind : byte
    {
        Arrow = 0,
        Cannonball = 1
    }

    /// <summary>
    /// RTS regiment/squad state inspired by Total War / 0 A.D. / OpenRA unit models:
    /// carries individual HP, Morale, Stamina, Armor, Attack/Defense, Ammo, Reload progress, Formation, and Action FSM.
    /// Pure C# (no UnityEngine dependency) so it is deterministically testable on CPU and drives 3D Unity visuals.
    /// </summary>
    public sealed class RtsUnit
    {
        public int UnitId;
        public long CorpsId = -1;
        public int RealmId = -1;
        public int Side; // 0 = Attacker / West, 1 = Defender / East
        public string Name = "";
        public string RealmName = "";
        public string CultureFamily = "Huaxia";
        public uint TeamRgb = 0xC94B38u;
        public RtsArmType Arm = RtsArmType.Infantry;
        public RtsFormation Formation = RtsFormation.Line;
        public RtsUnitAction Action = RtsUnitAction.Idle;

        public float Hp = 300f;
        public float MaxHp = 300f;
        public float Morale = 100f;
        public float MaxMorale = 100f;
        public float Stamina = 100f;
        public float MaxStamina = 100f;

        public float Attack = 20f;
        public float Defense = 14f;
        public float Armor = 10f;
        public float Speed = 2.6f;
        public float Range = 1.6f;

        public int Ammo;
        public int MaxAmmo;
        public float ReloadSeconds = 3.2f;
        public float ReloadTimer;
        public float ReloadProgress => ReloadSeconds > 0.01f ? Clamp01(ReloadTimer / ReloadSeconds) : 1f;

        public int SoldiersMax = 120;
        public int SoldiersAlive => MaxHp > 0.01f ? Math.Max(0, (int)Math.Ceiling(SoldiersMax * Clamp01(Hp / MaxHp))) : 0;
        public int Kills;
        public int VisualModels = 4;

        public float X;
        public float Z;
        public float HomeX;
        public float HomeZ;
        public float TargetX;
        public float TargetZ;
        public float FacingX = 1f;
        public float FacingZ;
        public int TargetUnitId = -1;
        public float AttackCooldown;
        public float StateAge;
        public bool IsSortieUnit;

        public bool IsAlive => Hp > 0.01f && Action != RtsUnitAction.Destroyed;
        public bool IsCombatCapable => IsAlive && Action != RtsUnitAction.Routing;
        public float HpRatio => MaxHp > 0.01f ? Clamp01(Hp / MaxHp) : 0f;
        public float MoraleRatio => MaxMorale > 0.01f ? Clamp01(Morale / MaxMorale) : 0f;

        public static string ArmLabel(RtsArmType arm) => arm switch
        {
            RtsArmType.Archer => "弓弩",
            RtsArmType.Cavalry => "骑兵",
            RtsArmType.Artillery => "火炮",
            _ => "步兵"
        };

        public static string ArmShortGlyph(RtsArmType arm) => arm switch
        {
            RtsArmType.Archer => "弓",
            RtsArmType.Cavalry => "骑",
            RtsArmType.Artillery => "炮",
            _ => "步"
        };

        public static string FormationLabel(RtsFormation f) => f switch
        {
            RtsFormation.Wedge => "锋矢阵",
            RtsFormation.Square => "圆盾阵",
            RtsFormation.Battery => "炮兵阵",
            _ => "横列阵"
        };

        public static string ActionLabel(RtsUnitAction a, float reloadPct = 0f) => a switch
        {
            RtsUnitAction.Marching => "行军推进",
            RtsUnitAction.Charging => "全速冲锋",
            RtsUnitAction.Melee => "白刃肉搏",
            RtsUnitAction.Reloading => $"装填中 {(int)(Clamp01(reloadPct) * 100f)}%",
            RtsUnitAction.Aiming => "校射瞄准",
            RtsUnitAction.Firing => "开火齐射",
            RtsUnitAction.SortieAssemble => "城门集结",
            RtsUnitAction.SortieCharge => "主动突围",
            RtsUnitAction.SortieEngage => "突围破敌",
            RtsUnitAction.SortieFallback => "鸣金回城",
            RtsUnitAction.Disrupted => "遇袭自卫",
            RtsUnitAction.Routing => "士气溃退",
            RtsUnitAction.Destroyed => "全员溃散",
            _ => "列阵待命"
        };

        public static RtsArmType FromCorpsArm(int corpsArm)
        {
            var arm = corpsArm >= 0 && Enum.IsDefined(typeof(CorpsArmSystem.Arm), corpsArm)
                ? (CorpsArmSystem.Arm)corpsArm : CorpsArmSystem.Arm.Infantry;
            return arm switch
            {
                CorpsArmSystem.Arm.Archer or CorpsArmSystem.Arm.Musket => RtsArmType.Archer,
                CorpsArmSystem.Arm.Cavalry or CorpsArmSystem.Arm.Chariot or CorpsArmSystem.Arm.Mechanized or CorpsArmSystem.Arm.Tank => RtsArmType.Cavalry,
                CorpsArmSystem.Arm.Artillery or CorpsArmSystem.Arm.HeavyArtillery => RtsArmType.Artillery,
                _ => RtsArmType.Infantry
            };
        }

        public static RtsUnit Create(int id, int side, RtsArmType arm, string name, string realmName, string family, uint rgb, int soldiers, float x, float z, long corpsId = -1, int realmId = -1)
        {
            int count = Math.Max(12, soldiers);
            float scale = Math.Max(0.55f, Math.Min(2.4f, count / 120f));
            var u = new RtsUnit
            {
                UnitId = id,
                CorpsId = corpsId,
                RealmId = realmId,
                Side = side,
                Name = name,
                RealmName = realmName,
                CultureFamily = string.IsNullOrEmpty(family) ? "Huaxia" : family,
                TeamRgb = rgb,
                Arm = arm,
                SoldiersMax = count,
                X = x,
                Z = z,
                HomeX = x,
                HomeZ = z,
                TargetX = x,
                TargetZ = z,
                FacingX = side == 0 ? 1f : -1f,
                FacingZ = 0f
            };
            switch (arm)
            {
                case RtsArmType.Infantry:
                    u.MaxHp = u.Hp = 380f * scale;
                    u.Attack = 24f; u.Defense = 20f; u.Armor = 16f;
                    u.Speed = 2.4f; u.Range = 1.65f;
                    u.Formation = RtsFormation.Line;
                    u.VisualModels = RtsFormationSpec.ForRegiment(count, arm).ModelCount;
                    break;
                case RtsArmType.Archer:
                    u.MaxHp = u.Hp = 240f * scale;
                    u.Attack = 21f; u.Defense = 10f; u.Armor = 6f;
                    u.Speed = 2.6f; u.Range = 11.5f;
                    u.Ammo = u.MaxAmmo = 30;
                    u.ReloadSeconds = 2.2f;
                    u.Formation = RtsFormation.Line;
                    u.VisualModels = RtsFormationSpec.ForRegiment(count, arm).ModelCount;
                    break;
                case RtsArmType.Cavalry:
                    u.MaxHp = u.Hp = 320f * scale;
                    u.Attack = 31f; u.Defense = 15f; u.Armor = 14f;
                    u.Speed = 4.5f; u.Range = 1.95f;
                    u.Formation = RtsFormation.Wedge;
                    u.VisualModels = RtsFormationSpec.ForRegiment(count, arm).ModelCount;
                    break;
                case RtsArmType.Artillery:
                    u.MaxHp = u.Hp = 220f * scale;
                    u.Attack = 58f; u.Defense = 8f; u.Armor = 8f;
                    u.Speed = 1.2f; u.Range = 18.0f;
                    u.Ammo = u.MaxAmmo = 24;
                    u.ReloadSeconds = 3.2f;
                    u.Formation = RtsFormation.Battery;
                    u.VisualModels = RtsFormationSpec.ForRegiment(count, arm).ModelCount;
                    break;
            }
            return u;
        }

        public float ApplyDamage(float rawDamage, bool flanking, bool armorPiercing)
        {
            if (!IsAlive) return 0f;
            float effArmor = armorPiercing ? Armor * 0.30f : Armor;
            float mitigation = 100f / (100f + Math.Max(0f, effArmor * 2.2f + Defense * 0.9f));
            float dmg = Math.Max(2f, rawDamage * mitigation * (flanking ? 1.45f : 1f));
            Hp = Math.Max(0f, Hp - dmg);
            float moraleHit = (dmg / Math.Max(1f, MaxHp)) * 78f + (flanking ? 7.5f : 0f);
            ModifyMorale(-moraleHit);
            if (Hp <= 0.01f)
            {
                Hp = 0f;
                Morale = 0f;
                Action = RtsUnitAction.Destroyed;
            }
            return dmg;
        }

        public void ModifyMorale(float delta)
        {
            if (!IsAlive) return;
            Morale = Math.Max(0f, Math.Min(MaxMorale, Morale + delta));
            if (Morale <= 18f && Action != RtsUnitAction.Routing && Action != RtsUnitAction.Destroyed)
                Action = RtsUnitAction.Routing;
            else if (Action == RtsUnitAction.Routing && Morale >= 38f && HpRatio > 0.25f)
                Action = RtsUnitAction.Idle;
        }

        internal static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    public sealed class RtsProjectile
    {
        public int Id;
        public int SourceUnitId;
        public int TargetUnitId;
        public int Side;
        public RtsProjectileKind Kind;
        public float StartX, StartZ, TargetX, TargetZ;
        public float Progress; // 0..1
        public float Duration;
        public float ArcHeight;
        public float Damage;
        public bool ArmorPiercing;
        public bool Impacted;
        public float ImpactAge;
    }

    /// <summary>
    /// Persistent RTS Siege Artillery Battery FSM:
    /// Fixes the vanishing-on-reload defect by keeping crew & gun continuously deployed through
    /// Reloading -> Aiming -> Firing -> Recovering -> Reloading, and cleanly handling Disrupted state when
    /// garrison sortie units charge into the battery.
    /// </summary>
    public sealed class RtsArtilleryBatteryFsm
    {
        public const float AimDuration = 0.52f;
        public const float FlightDuration = 0.65f;
        public const float RecoverDuration = 0.72f;

        public RtsUnit Unit { get; }
        public float PhaseTimer { get; private set; }
        public float FlashAge { get; private set; } = 99f;
        public float FlightProgress { get; private set; } = -1f;
        public float ImpactAge { get; private set; } = 99f;
        public int SalvosFired { get; private set; }
        public bool CrewVisible => Unit.IsAlive;
        public bool JustFiredThisTick { get; private set; }
        public bool JustImpactedThisTick { get; private set; }

        bool inFlight;

        public RtsArtilleryBatteryFsm(RtsUnit batteryUnit, float initialReloadFraction = 0.45f)
        {
            Unit = batteryUnit ?? throw new ArgumentNullException(nameof(batteryUnit));
            Unit.Action = RtsUnitAction.Reloading;
            Unit.ReloadTimer = Unit.ReloadSeconds * RtsUnit.Clamp01(initialReloadFraction);
            PhaseTimer = 0f;
        }

        public void TriggerImmediateSalvo()
        {
            if (!Unit.IsCombatCapable) return;
            Unit.ReloadTimer = Unit.ReloadSeconds;
            Unit.Action = RtsUnitAction.Aiming;
            PhaseTimer = AimDuration * 0.85f;
        }

        public void Tick(float dt, bool hasTarget, bool underMeleeAttack)
        {
            JustFiredThisTick = false;
            JustImpactedThisTick = false;
            if (!Unit.IsAlive)
            {
                inFlight = false;
                FlightProgress = -1f;
                return;
            }
            if (dt <= 0f) return;

            FlashAge += dt;
            ImpactAge += dt;
            if (inFlight)
            {
                FlightProgress += dt / FlightDuration;
                if (FlightProgress >= 1f)
                {
                    FlightProgress = 1f;
                    inFlight = false;
                    ImpactAge = 0f;
                    JustImpactedThisTick = true;
                }
            }

            if (Unit.Action == RtsUnitAction.Routing)
            {
                Unit.StateAge += dt;
                return;
            }

            // If sallying defenders engage the battery at close quarters, interrupt reloading!
            if (underMeleeAttack)
            {
                if (Unit.Action != RtsUnitAction.Disrupted)
                {
                    Unit.Action = RtsUnitAction.Disrupted;
                    Unit.StateAge = 0f;
                }
                else Unit.StateAge += dt;
                // Crew drops rammer to defend themselves (reload pauses, never vanishes!)
                return;
            }
            else if (Unit.Action == RtsUnitAction.Disrupted)
            {
                Unit.Action = RtsUnitAction.Reloading;
                Unit.StateAge = 0f;
            }

            if (!hasTarget || Unit.Ammo <= 0)
            {
                Unit.Action = RtsUnitAction.Idle;
                return;
            }

            switch (Unit.Action)
            {
                case RtsUnitAction.Idle:
                    Unit.Action = RtsUnitAction.Reloading;
                    Unit.StateAge = 0f;
                    break;

                case RtsUnitAction.Reloading:
                    // Reload speed scales gently with crew health (like 0 A.D. / Total War crew count)
                    float crewEff = 0.55f + 0.45f * Unit.HpRatio;
                    Unit.ReloadTimer += dt * crewEff;
                    Unit.StateAge += dt;
                    if (Unit.ReloadTimer >= Unit.ReloadSeconds)
                    {
                        Unit.ReloadTimer = Unit.ReloadSeconds;
                        Unit.Action = RtsUnitAction.Aiming;
                        PhaseTimer = 0f;
                        Unit.StateAge = 0f;
                    }
                    break;

                case RtsUnitAction.Aiming:
                    PhaseTimer += dt;
                    Unit.StateAge += dt;
                    if (PhaseTimer >= AimDuration)
                    {
                        Unit.Action = RtsUnitAction.Firing;
                        PhaseTimer = 0f;
                        Unit.StateAge = 0f;
                        Unit.Ammo = Math.Max(0, Unit.Ammo - 1);
                        SalvosFired++;
                        FlashAge = 0f;
                        FlightProgress = 0f;
                        inFlight = true;
                        JustFiredThisTick = true;
                    }
                    break;

                case RtsUnitAction.Firing:
                    PhaseTimer += dt;
                    Unit.StateAge += dt;
                    if (PhaseTimer >= RecoverDuration)
                    {
                        Unit.ReloadTimer = 0f;
                        Unit.Action = Unit.Ammo > 0 ? RtsUnitAction.Reloading : RtsUnitAction.Idle;
                        PhaseTimer = 0f;
                        Unit.StateAge = 0f;
                    }
                    break;
            }
        }

        /// <summary>
        /// Continuous pose parameter (0..1) for HanTownVillager.SetArtilleryCue so crew visibly
        /// swabs, rams, aims, fires, and recoils without ever vanishing!
        /// </summary>
        public float CrewAnimationCue()
        {
            return Unit.Action switch
            {
                RtsUnitAction.Reloading => 0.10f + 0.52f * (0.5f - 0.5f * (float)Math.Cos(Unit.ReloadProgress * Math.PI * 4.0)),
                RtsUnitAction.Aiming => 0.66f + 0.08f * RtsUnit.Clamp01(PhaseTimer / AimDuration),
                RtsUnitAction.Firing => 0.74f + 0.24f * RtsUnit.Clamp01(FlashAge / 0.55f),
                RtsUnitAction.Disrupted => 0.22f + 0.18f * (float)Math.Sin(Unit.StateAge * 9.0),
                _ => 0.14f
            };
        }
    }

    /// <summary>
    /// Active Garrison Sortie & Siege RTS Tactical Director:
    /// Coordinates defenders (Rampart Guards + Autonomous/Manual Sortie Cavalry & Infantry) vs
    /// Besiegers (Persistent Siege Artillery Battery + Assault Infantry + Skirmishers).
    /// </summary>
    public sealed class RtsSiegeTacticalSim
    {
        public readonly List<RtsUnit> Units = new List<RtsUnit>();
        public RtsArtilleryBatteryFsm SiegeBattery { get; private set; }
        public RtsUnit AssaultUnit { get; private set; }
        public RtsUnit GarrisonWallUnit { get; private set; }
        public RtsUnit SortieCavalry { get; private set; }
        public RtsUnit SortieInfantry { get; private set; }

        public float GateX, GateZ;
        public float GateOutX, GateOutZ;
        public float BatteryX, BatteryZ;
        public float WallTargetX, WallTargetZ;
        public bool ManualSortieForced { get; private set; }
        public bool ManualRecallForced { get; private set; }
        public bool SortieActive { get; private set; }
        public float SiegeElapsed { get; private set; }
        public float SortieCooldown { get; private set; }
        public int SortiesLaunched { get; private set; }
        public string TacticalBanner { get; private set; } = "守军备战";

        public RtsSiegeTacticalSim(
            string attackerRealm, string attackerFamily, uint attackerRgb,
            string defenderRealm, string defenderFamily, uint defenderRgb,
            float gateX, float gateZ, float outDirX, float outDirZ,
            float batteryX, float batteryZ, float wallX, float wallZ)
        {
            GateX = gateX; GateZ = gateZ;
            GateOutX = gateX + outDirX * 2.1f;
            GateOutZ = gateZ + outDirZ * 2.1f;
            BatteryX = batteryX; BatteryZ = batteryZ;
            WallTargetX = wallX; WallTargetZ = wallZ;

            // Attacker Siege Units (Side 0)
            var bat = RtsUnit.Create(1, 0, RtsArmType.Artillery, attackerRealm + " · 攻城火炮连", attackerRealm, attackerFamily, attackerRgb, 48, batteryX, batteryZ);
            bat.FacingX = wallX - batteryX; bat.FacingZ = wallZ - batteryZ;
            Normalize(ref bat.FacingX, ref bat.FacingZ);
            SiegeBattery = new RtsArtilleryBatteryFsm(bat, initialReloadFraction: 0.42f);
            Units.Add(bat);

            float assX = wallX + outDirX * 2.2f;
            float assZ = wallZ + outDirZ * 2.2f;
            AssaultUnit = RtsUnit.Create(2, 0, RtsArmType.Infantry, attackerRealm + " · 攻城先登营", attackerRealm, attackerFamily, attackerRgb, 180, assX, assZ);
            AssaultUnit.Action = RtsUnitAction.Melee;
            AssaultUnit.FacingX = -outDirX; AssaultUnit.FacingZ = -outDirZ;
            Units.Add(AssaultUnit);

            // Defender Garrison Units (Side 1)
            float wallInX = wallX - outDirX * 1.0f;
            float wallInZ = wallZ - outDirZ * 1.0f;
            GarrisonWallUnit = RtsUnit.Create(3, 1, RtsArmType.Infantry, defenderRealm + " · 城垣守备营", defenderRealm, defenderFamily, defenderRgb, 160, wallInX, wallInZ);
            GarrisonWallUnit.Action = RtsUnitAction.Melee;
            GarrisonWallUnit.FacingX = outDirX; GarrisonWallUnit.FacingZ = outDirZ;
            Units.Add(GarrisonWallUnit);

            // Active Sortie Strike Force assembled right inside the gate!
            float inX = gateX - outDirX * 1.6f;
            float inZ = gateZ - outDirZ * 1.6f;
            float tanX = -outDirZ, tanZ = outDirX;
            SortieCavalry = RtsUnit.Create(4, 1, RtsArmType.Cavalry, defenderRealm + " · 突围铁骑", defenderRealm, defenderFamily, defenderRgb, 85, inX + tanX * 0.9f, inZ + tanZ * 0.9f);
            SortieCavalry.IsSortieUnit = true;
            SortieCavalry.HomeX = SortieCavalry.X; SortieCavalry.HomeZ = SortieCavalry.Z;
            SortieCavalry.Action = RtsUnitAction.Idle;
            Units.Add(SortieCavalry);

            SortieInfantry = RtsUnit.Create(5, 1, RtsArmType.Infantry, defenderRealm + " · 突围锐士", defenderRealm, defenderFamily, defenderRgb, 110, inX - tanX * 0.9f, inZ - tanZ * 0.9f);
            SortieInfantry.IsSortieUnit = true;
            SortieInfantry.HomeX = SortieInfantry.X; SortieInfantry.HomeZ = SortieInfantry.Z;
            SortieInfantry.Action = RtsUnitAction.Idle;
            Units.Add(SortieInfantry);
        }

        public void OrderSortie()
        {
            ManualSortieForced = true;
            ManualRecallForced = false;
            LaunchSortie();
        }

        public void OrderRecall()
        {
            ManualSortieForced = false;
            ManualRecallForced = true;
            BeginFallback();
        }

        void LaunchSortie()
        {
            if (SortieActive) return;
            if (!SortieCavalry.IsCombatCapable && !SortieInfantry.IsCombatCapable) return;
            SortieActive = true;
            SortiesLaunched++;
            TacticalBanner = "守军主动开城突围，直扑敌军火炮阵地！";
            StartUnitSortie(SortieCavalry);
            StartUnitSortie(SortieInfantry);
        }

        void StartUnitSortie(RtsUnit u)
        {
            if (!u.IsCombatCapable) return;
            u.Action = RtsUnitAction.SortieAssemble;
            u.TargetX = GateOutX;
            u.TargetZ = GateOutZ;
            u.StateAge = 0f;
        }

        void BeginFallback()
        {
            SortieActive = false;
            SortieCooldown = 7.5f;
            TacticalBanner = "守军鸣金收兵，退回城门休整";
            foreach (var u in new[] { SortieCavalry, SortieInfantry })
            {
                if (!u.IsAlive) continue;
                u.Action = RtsUnitAction.SortieFallback;
                u.TargetX = u.HomeX;
                u.TargetZ = u.HomeZ;
                u.StateAge = 0f;
            }
        }

        public void Tick(float dt, bool enemyArtilleryActive)
        {
            if (dt <= 0f) return;
            SiegeElapsed += dt;
            if (SortieCooldown > 0f) SortieCooldown = Math.Max(0f, SortieCooldown - dt);

            // 1. Autonomous Garrison Sortie AI Evaluator (never passive!)
            bool batteryAlive = SiegeBattery != null && SiegeBattery.Unit.IsCombatCapable;
            bool assaultAlive = AssaultUnit != null && AssaultUnit.IsCombatCapable;
            bool sortieHealthy = (SortieCavalry.IsCombatCapable && SortieCavalry.HpRatio >= 0.42f && SortieCavalry.MoraleRatio >= 0.45f)
                              || (SortieInfantry.IsCombatCapable && SortieInfantry.HpRatio >= 0.42f && SortieInfantry.MoraleRatio >= 0.45f);

            if (!SortieActive && !ManualRecallForced && SortieCooldown <= 0f && sortieHealthy)
            {
                // Auto-trigger sortie after 2.4s if enemy artillery is bombarding or reloading unchecked,
                // OR after 4.0s to flank the assaulting infantry!
                if ((enemyArtilleryActive && batteryAlive && SiegeElapsed >= 2.2f) ||
                    (assaultAlive && SiegeElapsed >= 4.0f))
                {
                    LaunchSortie();
                }
            }

            // 2. Step Sortie Cavalry & Infantry through Assemble -> Charge -> Engage -> Fallback
            bool batteryEngagedInMelee = false;
            RtsUnit primaryTarget = batteryAlive ? SiegeBattery.Unit : (assaultAlive ? AssaultUnit : null);

            foreach (var s in new[] { SortieCavalry, SortieInfantry })
            {
                if (!s.IsAlive) continue;
                s.AttackCooldown = Math.Max(0f, s.AttackCooldown - dt);
                s.StateAge += dt;

                // Auto-fallback if battered or routed or all targets cleared
                if (s.Action == RtsUnitAction.SortieCharge || s.Action == RtsUnitAction.SortieEngage)
                {
                    if (!ManualSortieForced && (s.HpRatio < 0.28f || s.MoraleRatio < 0.24f || primaryTarget == null))
                    {
                        s.Action = RtsUnitAction.SortieFallback;
                        s.TargetX = s.HomeX;
                        s.TargetZ = s.HomeZ;
                        s.StateAge = 0f;
                    }
                }

                switch (s.Action)
                {
                    case RtsUnitAction.Idle:
                        // Inside gate recovering morale & stamina
                        s.ModifyMorale(dt * 4.5f);
                        s.Stamina = Math.Min(s.MaxStamina, s.Stamina + dt * 8f);
                        break;

                    case RtsUnitAction.SortieAssemble:
                        if (MoveToward(s, GateOutX, GateOutZ, s.Speed * 1.05f, dt, 0.35f))
                        {
                            s.Action = RtsUnitAction.SortieCharge;
                            s.StateAge = 0f;
                        }
                        break;

                    case RtsUnitAction.SortieCharge:
                    case RtsUnitAction.SortieEngage:
                        if (primaryTarget == null || !primaryTarget.IsAlive)
                        {
                            s.Action = RtsUnitAction.SortieFallback;
                            s.TargetX = s.HomeX; s.TargetZ = s.HomeZ;
                            break;
                        }
                        s.TargetUnitId = primaryTarget.UnitId;
                        float dx = primaryTarget.X - s.X;
                        float dz = primaryTarget.Z - s.Z;
                        float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                        float engageRange = s.Arm == RtsArmType.Cavalry ? 1.55f : 1.35f;
                        if (dist > engageRange)
                        {
                            s.Action = RtsUnitAction.SortieCharge;
                            float chargeBoost = s.Arm == RtsArmType.Cavalry ? 1.25f : 1.05f;
                            MoveToward(s, primaryTarget.X, primaryTarget.Z, s.Speed * chargeBoost, dt, engageRange * 0.85f);
                        }
                        else
                        {
                            s.Action = RtsUnitAction.SortieEngage;
                            s.FacingX = dx; s.FacingZ = dz;
                            Normalize(ref s.FacingX, ref s.FacingZ);
                            if (primaryTarget == SiegeBattery.Unit) batteryEngagedInMelee = true;
                            if (s.AttackCooldown <= 0f)
                            {
                                s.AttackCooldown = s.Arm == RtsArmType.Cavalry ? 0.95f : 1.15f;
                                bool flank = primaryTarget.Arm == RtsArmType.Artillery;
                                float dmg = primaryTarget.ApplyDamage(s.Attack * (s.Arm == RtsArmType.Cavalry ? 1.35f : 1.0f), flank, false);
                                if (dmg > 0f && !primaryTarget.IsAlive) s.Kills += 6;
                                else if (dmg > 6f) s.Kills += 1;

                                // Target fights back (artillery crew self-defense is weaker than assault infantry)
                                float counter = primaryTarget.Arm == RtsArmType.Artillery ? 9.5f : primaryTarget.Attack * 0.72f;
                                s.ApplyDamage(counter, false, false);
                            }
                        }
                        break;

                    case RtsUnitAction.SortieFallback:
                    case RtsUnitAction.Routing:
                        if (MoveToward(s, s.HomeX, s.HomeZ, s.Speed * 1.15f, dt, 0.35f))
                        {
                            s.Action = RtsUnitAction.Idle;
                            s.StateAge = 0f;
                        }
                        break;
                }
            }

            if (SortieActive &&
                SortieCavalry.Action is RtsUnitAction.Idle or RtsUnitAction.Destroyed or RtsUnitAction.SortieFallback &&
                SortieInfantry.Action is RtsUnitAction.Idle or RtsUnitAction.Destroyed or RtsUnitAction.SortieFallback)
            {
                SortieActive = false;
                if (!batteryAlive) TacticalBanner = "守军成功摧毁敌军攻城火炮！";
            }

            // 3. Tick Persistent Siege Artillery Battery (NEVER vanishes during reload!)
            if (SiegeBattery != null)
            {
                SiegeBattery.Tick(dt, enemyArtilleryActive && SiegeBattery.Unit.Ammo > 0, batteryEngagedInMelee);
                if (SiegeBattery.JustImpactedThisTick && GarrisonWallUnit.IsAlive)
                {
                    GarrisonWallUnit.ApplyDamage(18f, false, true);
                }
                if (batteryEngagedInMelee && SiegeBattery.Unit.IsAlive)
                    TacticalBanner = "突围部队切入敌军炮阵，敌炮装填受阻！";
            }

            // 4. Ongoing wall/breach clash HP & morale exchange between AssaultUnit & GarrisonWallUnit
            if (AssaultUnit.IsCombatCapable && GarrisonWallUnit.IsCombatCapable)
            {
                AssaultUnit.AttackCooldown = Math.Max(0f, AssaultUnit.AttackCooldown - dt);
                if (AssaultUnit.AttackCooldown <= 0f)
                {
                    AssaultUnit.AttackCooldown = 1.6f;
                    GarrisonWallUnit.ApplyDamage(12f, false, false);
                    AssaultUnit.ApplyDamage(14.5f, false, false); // Defenders have wall cover advantage!
                }
            }
        }

        static bool MoveToward(RtsUnit u, float tx, float tz, float speed, float dt, float stopDist)
        {
            float dx = tx - u.X, dz = tz - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist <= stopDist) return true;
            float inv = 1f / Math.Max(0.0001f, dist);
            u.FacingX = dx * inv;
            u.FacingZ = dz * inv;
            float step = Math.Min(dist - stopDist, speed * dt);
            u.X += u.FacingX * step;
            u.Z += u.FacingZ * step;
            return dist - step <= stopDist + 0.05f;
        }

        static void Normalize(ref float x, ref float z)
        {
            float len = (float)Math.Sqrt(x * x + z * z);
            if (len > 0.0001f) { x /= len; z /= len; } else { x = 1f; z = 0f; }
        }
    }

    /// <summary>
    /// Total War-inspired Real-Time 3D Field Battlefield Simulation:
    /// Multi-regiment armies (Infantry, Archers, Cavalry, Artillery) clash in real time with
    /// ballistic arrows & cannonballs, flanking charges, morale breaks, and player tactical orders.
    /// </summary>
    public sealed class RtsFieldBattleSim
    {
        public readonly List<RtsUnit> Units = new List<RtsUnit>();
        public readonly List<RtsProjectile> Projectiles = new List<RtsProjectile>();
        public readonly Dictionary<int, RtsArtilleryBatteryFsm> Batteries = new Dictionary<int, RtsArtilleryBatteryFsm>();

        public string AttackerRealm { get; }
        public string DefenderRealm { get; }
        public uint AttackerRgb { get; }
        public uint DefenderRgb { get; }
        public RtsTacticalOrder PlayerOrder { get; set; } = RtsTacticalOrder.Advance;
        public float Elapsed { get; private set; }
        public int WinnerSide { get; private set; } = -1; // -1 = active, 0 = attacker, 1 = defender
        public int TotalArrowVolleys { get; private set; }
        public int TotalCannonSalvos { get; private set; }
        public int TotalMeleeHits { get; private set; }

        int nextProjId = 1;

        public RtsFieldBattleSim(
            string attackerRealm, string attackerFamily, uint attackerRgb, int attackerTotalSoldiers, long attackerCorpsId, int attackerRealmId,
            string defenderRealm, string defenderFamily, uint defenderRgb, int defenderTotalSoldiers, long defenderCorpsId, int defenderRealmId)
        {
            AttackerRealm = string.IsNullOrEmpty(attackerRealm) ? "攻方军团" : attackerRealm;
            DefenderRealm = string.IsNullOrEmpty(defenderRealm) ? "守方军团" : defenderRealm;
            AttackerRgb = attackerRgb;
            DefenderRgb = defenderRgb;

            SpawnArmy(0, AttackerRealm, attackerFamily, attackerRgb, Math.Max(240, attackerTotalSoldiers), attackerCorpsId, attackerRealmId);
            SpawnArmy(1, DefenderRealm, defenderFamily, defenderRgb, Math.Max(240, defenderTotalSoldiers), defenderCorpsId, defenderRealmId);
        }

        void SpawnArmy(int side, string realm, string family, uint rgb, int totalSoldiers, long corpsId, int realmId)
        {
            float dir = side == 0 ? -1f : 1f;
            int idBase = side == 0 ? 10 : 20;
            int infSize = Math.Max(40, (int)(totalSoldiers * 0.28f));
            int arcSize = Math.Max(30, (int)(totalSoldiers * 0.20f));
            int cavSize = Math.Max(24, (int)(totalSoldiers * 0.16f));
            int artSize = Math.Max(18, (int)(totalSoldiers * 0.08f));

            // Frontline Left & Right Infantry Regiments
            var infL = RtsUnit.Create(idBase + 1, side, RtsArmType.Infantry, realm + " · 左翼步兵营", realm, family, rgb, infSize, dir * 7.8f, 2.8f, corpsId, realmId);
            var infR = RtsUnit.Create(idBase + 2, side, RtsArmType.Infantry, realm + " · 右翼步兵营", realm, family, rgb, infSize, dir * 7.8f, -2.8f, corpsId, realmId);
            // Mid-rear Archer Regiment
            var arc = RtsUnit.Create(idBase + 3, side, RtsArmType.Archer, realm + " · 中军弓弩营", realm, family, rgb, arcSize, dir * 11.4f, 0.2f, corpsId, realmId);
            // North Flank Cavalry Squadron
            var cav = RtsUnit.Create(idBase + 4, side, RtsArmType.Cavalry, realm + " · 铁骑突击营", realm, family, rgb, cavSize, dir * 9.2f, 7.2f, corpsId, realmId);
            // Rear Artillery Battery (persistent reload FSM!)
            var art = RtsUnit.Create(idBase + 5, side, RtsArmType.Artillery, realm + " · 野战火炮连", realm, family, rgb, artSize, dir * 14.2f, -3.4f, corpsId, realmId);

            Units.Add(infL); Units.Add(infR); Units.Add(arc); Units.Add(cav); Units.Add(art);
            Batteries[art.UnitId] = new RtsArtilleryBatteryFsm(art, initialReloadFraction: side == 0 ? 0.65f : 0.35f);
        }

        public void Summary(out int side0Alive, out int side1Alive, out float side0HpPct, out float side1HpPct, out float side0Morale, out float side1Morale)
        {
            side0Alive = side1Alive = 0;
            float h0 = 0f, m0 = 0f, mh0 = 0f, h1 = 0f, m1 = 0f, mh1 = 0f;
            int c0 = 0, c1 = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (u.Side == 0) { side0Alive += u.SoldiersAlive; h0 += u.Hp; mh0 += u.MaxHp; m0 += u.Morale; c0++; }
                else { side1Alive += u.SoldiersAlive; h1 += u.Hp; mh1 += u.MaxHp; m1 += u.Morale; c1++; }
            }
            side0HpPct = mh0 > 0.01f ? h0 / mh0 : 0f;
            side1HpPct = mh1 > 0.01f ? h1 / mh1 : 0f;
            side0Morale = c0 > 0 ? m0 / c0 : 0f;
            side1Morale = c1 > 0 ? m1 / c1 : 0f;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            Elapsed += dt;

            // 1. Advance projectiles (arrows & cannonballs)
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                var p = Projectiles[i];
                if (!p.Impacted)
                {
                    p.Progress += dt / Math.Max(0.15f, p.Duration);
                    if (p.Progress >= 1f)
                    {
                        p.Progress = 1f;
                        p.Impacted = true;
                        p.ImpactAge = 0f;
                        ApplyProjectileImpact(p);
                    }
                }
                else
                {
                    p.ImpactAge += dt;
                    if (p.ImpactAge >= 0.85f) Projectiles.RemoveAt(i);
                }
            }

            // 2. Step each regiment's RTS AI + FSM
            int alive0 = 0, alive1 = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.IsAlive) continue;
                if (u.IsCombatCapable) { if (u.Side == 0) alive0++; else alive1++; }
                u.AttackCooldown = Math.Max(0f, u.AttackCooldown - dt);
                u.StateAge += dt;

                if (u.Action == RtsUnitAction.Routing)
                {
                    // Flee away from center
                    float fleeX = u.Side == 0 ? -24f : 24f;
                    StepMove(u, fleeX, u.HomeZ, u.Speed * 1.2f, dt, 0.4f);
                    continue;
                }

                // Side 0 obeys PlayerOrder; Side 1 uses responsive AI (advances/flanks/counters)
                RtsTacticalOrder order = u.Side == 0 ? PlayerOrder : RtsTacticalOrder.Advance;
                if (order == RtsTacticalOrder.Recall && u.Side == 0)
                {
                    u.Action = RtsUnitAction.SortieFallback;
                    StepMove(u, u.HomeX, u.HomeZ, u.Speed, dt, 0.3f);
                    continue;
                }

                var enemy = PickTarget(u, order);
                if (enemy == null)
                {
                    u.Action = RtsUnitAction.Idle;
                    continue;
                }
                u.TargetUnitId = enemy.UnitId;
                float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
                float dist = (float)Math.Sqrt(dx * dx + dz * dz);

                if (u.Arm == RtsArmType.Artillery && Batteries.TryGetValue(u.UnitId, out var bat))
                {
                    bool engaged = HasEnemyWithin(u, 2.2f);
                    u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                    bat.Tick(dt, dist <= u.Range, engaged);
                    if (bat.JustFiredThisTick)
                    {
                        TotalCannonSalvos++;
                        Projectiles.Add(new RtsProjectile
                        {
                            Id = nextProjId++,
                            SourceUnitId = u.UnitId,
                            TargetUnitId = enemy.UnitId,
                            Side = u.Side,
                            Kind = RtsProjectileKind.Cannonball,
                            StartX = u.X, StartZ = u.Z,
                            TargetX = enemy.X, TargetZ = enemy.Z,
                            Duration = RtsArtilleryBatteryFsm.FlightDuration,
                            ArcHeight = 2.6f,
                            Damage = u.Attack,
                            ArmorPiercing = true
                        });
                    }
                    continue;
                }

                if (u.Arm == RtsArmType.Archer && u.Ammo > 0 && !HasEnemyWithin(u, 2.4f))
                {
                    if (dist <= u.Range && order != RtsTacticalOrder.Charge)
                    {
                        u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                        u.ReloadTimer += dt;
                        u.Action = u.ReloadTimer >= u.ReloadSeconds * 0.85f ? RtsUnitAction.Firing : RtsUnitAction.Reloading;
                        if (u.ReloadTimer >= u.ReloadSeconds)
                        {
                            u.ReloadTimer = 0f;
                            u.Ammo = Math.Max(0, u.Ammo - 1);
                            TotalArrowVolleys++;
                            Projectiles.Add(new RtsProjectile
                            {
                                Id = nextProjId++,
                                SourceUnitId = u.UnitId,
                                TargetUnitId = enemy.UnitId,
                                Side = u.Side,
                                Kind = RtsProjectileKind.Arrow,
                                StartX = u.X, StartZ = u.Z,
                                TargetX = enemy.X, TargetZ = enemy.Z,
                                Duration = 0.72f,
                                ArcHeight = 2.1f,
                                Damage = u.Attack * 0.92f,
                                ArmorPiercing = false
                            });
                        }
                        continue;
                    }
                }

                if (order == RtsTacticalOrder.Hold && dist > u.Range + 2.5f)
                {
                    u.Action = RtsUnitAction.Idle;
                    u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                    continue;
                }

                // Cavalry wide flanking arc before closing in!
                if (u.Arm == RtsArmType.Cavalry && (order == RtsTacticalOrder.Flank || dist > 6.5f) && Math.Abs(u.Z - enemy.Z) < 4.0f && Elapsed < 4.5f)
                {
                    float flankZ = u.Z >= 0f ? 8.2f : -8.2f;
                    u.Action = RtsUnitAction.Charging;
                    StepMove(u, enemy.X * 0.4f, flankZ, u.Speed * 1.15f, dt, 0.5f);
                    continue;
                }

                if (dist > 1.75f)
                {
                    bool charging = u.Arm == RtsArmType.Cavalry || order == RtsTacticalOrder.Charge || dist < 5.5f;
                    u.Action = charging ? RtsUnitAction.Charging : RtsUnitAction.Marching;
                    float spd = u.Speed * (charging ? 1.18f : 0.92f);
                    StepMove(u, enemy.X, enemy.Z, spd, dt, 1.55f);
                }
                else
                {
                    u.Action = RtsUnitAction.Melee;
                    u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                    if (u.AttackCooldown <= 0f)
                    {
                        u.AttackCooldown = u.Arm == RtsArmType.Cavalry ? 0.95f : 1.15f;
                        bool flank = (enemy.FacingX * dx + enemy.FacingZ * dz) > 0.25f || u.Arm == RtsArmType.Cavalry;
                        float chargeMul = u.Arm == RtsArmType.Cavalry ? 1.25f : 1.0f;
                        float dmg = enemy.ApplyDamage(u.Attack * chargeMul, flank, false);
                        TotalMeleeHits++;
                        if (dmg > 4f) u.Kills += Math.Max(1, (int)(dmg / 9f));
                    }
                }
            }

            if (WinnerSide < 0)
            {
                if (alive0 == 0 && alive1 > 0) WinnerSide = 1;
                else if (alive1 == 0 && alive0 > 0) WinnerSide = 0;
            }
        }

        void ApplyProjectileImpact(RtsProjectile p)
        {
            RtsUnit shooter = FindUnit(p.SourceUnitId);
            float splash = p.Kind == RtsProjectileKind.Cannonball ? 2.4f : 1.5f;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.IsAlive || u.Side == p.Side) continue;
                float dx = u.X - p.TargetX, dz = u.Z - p.TargetZ;
                if (dx * dx + dz * dz <= splash * splash)
                {
                    float dmg = u.ApplyDamage(p.Damage, false, p.ArmorPiercing);
                    if (shooter != null && dmg > 3f) shooter.Kills += Math.Max(1, (int)(dmg / 8f));
                }
            }
        }

        RtsUnit FindUnit(int id)
        {
            for (int i = 0; i < Units.Count; i++) if (Units[i].UnitId == id) return Units[i];
            return null;
        }

        bool HasEnemyWithin(RtsUnit u, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side) continue;
                float dx = e.X - u.X, dz = e.Z - u.Z;
                if (dx * dx + dz * dz <= r2) return true;
            }
            return false;
        }

        RtsUnit PickTarget(RtsUnit u, RtsTacticalOrder order)
        {
            RtsUnit best = null;
            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side) continue;
                float dx = e.X - u.X, dz = e.Z - u.Z;
                float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                float score = dist;
                if ((order == RtsTacticalOrder.FocusArtillery || u.Arm == RtsArmType.Cavalry) && e.Arm == RtsArmType.Artillery)
                    score *= 0.42f;
                else if (u.Arm == RtsArmType.Cavalry && e.Arm == RtsArmType.Archer)
                    score *= 0.65f;
                else if (u.Arm == RtsArmType.Artillery && e.Arm == RtsArmType.Infantry)
                    score *= 0.72f;
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        static void StepMove(RtsUnit u, float tx, float tz, float speed, float dt, float stopDist)
        {
            float dx = tx - u.X, dz = tz - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist <= stopDist) return;
            float inv = 1f / Math.Max(0.0001f, dist);
            u.FacingX = dx * inv; u.FacingZ = dz * inv;
            float step = Math.Min(dist - stopDist, speed * dt);
            u.X += u.FacingX * step;
            u.Z += u.FacingZ * step;
        }

        static void Normalize(ref float x, ref float z)
        {
            float len = (float)Math.Sqrt(x * x + z * z);
            if (len > 0.0001f) { x /= len; z /= len; } else { x = 1f; z = 0f; }
        }
    }
}
