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
        Battery = 3,
        Tercio = 4,     // 西班牙大方阵 / 明代车营火器阵 (中央长枪核心 + 两翼火绳枪)
        Skirmish = 5,   // 轻步兵散兵线 (疏开防齐射防炮击)
        Caracole = 6    // 火枪骑兵半回旋阵 (轮番前出齐射后弧线撤回装填)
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

        // Keep all four faces occupied after losses. Each file stands at
        // the centre of its segment, leaving half a stride at the corners.
        // Positive lateral lies to the left of forward in field coordinates.
        public static float SquareExtent(int count) => Math.Max(.7f, ((count + 3) / 4) * .5f);

        public static int SquareSlot(int index, int count, out float lateral, out float depth, out float yaw)
        {
            int baseCount = count / 4, extra = count % 4;
            int side = 0;
            while (side < 3 && index >= baseCount + (side < extra ? 1 : 0))
            {
                index -= baseCount + (side < extra ? 1 : 0);
                side++;
            }
            int files = Math.Max(1, baseCount + (side < extra ? 1 : 0));
            float extent = SquareExtent(count);
            float across = ((index + .5f) * 2f / files - 1f) * extent;
            switch (side)
            {
                case 0: lateral = across; depth = extent; yaw = 0; break;
                case 1: lateral = extent; depth = -across; yaw = -90; break;
                case 2: lateral = -across; depth = -extent; yaw = 180; break;
                default: lateral = -extent; depth = across; yaw = 90; break;
            }
            return side;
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
        Destroyed = 13,
        Skirmishing = 14,
        Flanking = 15,
        Pursuing = 16,
        Rallying = 17,
        Bracing = 18,
        CaracoleAdvance = 19,
        CaracoleWheelBack = 20,
        VolleyFire = 21,
        BayonetAssault = 22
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
        Cannonball = 1,
        BulletVolley = 2,
        ArtilleryShell = 3,
        Torpedo = 4,
        GuidedMissile = 5,
        AirBomb = 6,
        LaserPulse = 7,
        MusketBall = 8,
        HandgonneShot = 9,
        PistolShot = 10,
        CanisterShot = 11,
        ExplosiveShell = 12
    }

    /// <summary>
    /// RTS regiment/squad state inspired by Total War / 0 A.D. / OpenRA unit models:
    /// carries individual HP, Morale, Stamina, Armor, Attack/Defense, Ammo, Reload progress, Formation, and Action FSM.
    /// Pure C# (no UnityEngine dependency) so it is deterministically testable on CPU and drives 3D Unity visuals.
    /// </summary>
    public sealed partial class RtsUnit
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
        public EeUnitSpec EeSpec;
        public EeDomain Domain = EeDomain.Land;
        public int EpochTier = 1;
        public int RawVehicleCount;
        public float Altitude;
        public float MuzzleFlashTimer;
        public bool IsAmphibiousMarine;
        public bool HasManualMoveOrder;
        public int ManualTargetUnitId = -1;
        public RtsFormation Formation = RtsFormation.Line;
        public RtsUnitAction Action = RtsUnitAction.Idle;

        public float Hp = 300f;
        public float MaxHp = 300f;
        public float Morale = 100f;
        public float MaxMorale = 100f;
        public float Cohesion = 100f;
        public float MaxCohesion = 100f;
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
        float entryHp;
        int entrySoldiers;
        public int SoldiersAlive
        {
            get
            {
                if (!IsAlive || MaxHp <= 0f) return 0;
                // Anchor to an integer survivor count: rounding a partially filled HP bar can add a soldier on every visit.
                int count = entryHp > 0f ? entrySoldiers : SoldiersMax;
                float health = entryHp > 0f ? entryHp : MaxHp;
                return (int)Math.Ceiling(count * Math.Min(1d, (double)Hp / health));
            }
        }

        internal void EnterCampaignBattle(int count, float morale, float attackMultiplier)
        {
            entrySoldiers = count;
            // The campaign may have paid earlier losses at a different location.
            // The new scene starts with survivors and only shows fresh casualties.
            LastCasualtyMarkCount=Math.Max(0,SoldiersMax-count)/CasualtyMarkInterval;
            Hp = entryHp = SoldiersMax > 0 ? (float)((double)MaxHp * count / SoldiersMax) : 0f;
            Morale = count > 0 ? Math.Clamp(morale, 0f, 100f) : 0f;
            Attack *= attackMultiplier;
            if (count == 0) Action = RtsUnitAction.Destroyed;
            else ModifyMorale(0f);
        }
        public int Kills;
        public int DesertersLost;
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
        public float ChargeMomentum;     // 0..1 momentum built during gallop/charge for shock impact
        public float RecentShockAge = 99f;
        public float ShockDirX;
        public float ShockDirZ;
        public float DesertionCooldown;
        public float MeleeElapsed;
        public float CycleOutTimer;
        public int FlankWaySign = 1;
        public bool IsSortieUnit;

        public bool IsAlive => Hp > 0f && Action != RtsUnitAction.Destroyed;
        public bool IsCombatCapable => IsAlive && Action != RtsUnitAction.Routing;
        public float HpRatio => MaxHp > 0.01f ? Clamp01(Hp / MaxHp) : 0f;
        public float MoraleRatio => MaxMorale > 0.01f ? Clamp01(Morale / MaxMorale) : 0f;
        public float CohesionRatio => MaxCohesion > 0.01f ? Clamp01(Cohesion / MaxCohesion) : 0f;
        public bool IsDisrupted => IsAlive && Cohesion < 48f && Action != RtsUnitAction.Routing;
        public bool IsWavering => IsAlive && Morale < 46f && Action != RtsUnitAction.Routing;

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
            RtsFormation.Square => "空心方阵",
            RtsFormation.Battery => "炮兵阵",
            RtsFormation.Tercio => "火枪大方阵",
            RtsFormation.Skirmish => "散兵线",
            RtsFormation.Caracole => "半回旋骑阵",
            _ => "三排线列阵"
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
            RtsUnitAction.Disrupted => "阵型冲乱",
            RtsUnitAction.Routing => "溃逃散乱",
            RtsUnitAction.Destroyed => "全员溃散",
            RtsUnitAction.Skirmishing => "避锋拉射",
            RtsUnitAction.Flanking => "侧翼包抄",
            RtsUnitAction.Pursuing => "追击溃敌",
            RtsUnitAction.Rallying => "重整旗鼓",
            RtsUnitAction.Bracing => "结阵拒骑",
            RtsUnitAction.CaracoleAdvance => "半回旋突射",
            RtsUnitAction.CaracoleWheelBack => "半回旋撤装",
            RtsUnitAction.VolleyFire => "排枪齐射",
            RtsUnitAction.BayonetAssault => "刺刀冲锋",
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
            int count = Math.Max(0, soldiers);
            float scale = Math.Min(2.4f, count / 120f);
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
            u.VisualModels = Math.Min(count, u.VisualModels);
            u.Attack *= Math.Min(1, count / 24f);
            return u;
        }

        public static RtsUnit CreateFromEe(
            int id, int side, EeForceRegimentEntry entry,
            string name, string realmName, string family, uint rgb, float x, float z,
            long corpsId = -1, int realmId = -1, bool amphibious = false)
        {
            var spec = entry.Spec ?? EeUnitCatalog.Get(EeUnitId.Clubman);
            int count = Math.Max(1, entry.Count);
            float scale = Math.Min(2.6f, count / 110f);
            RtsArmType mappedArm = spec.Line switch
            {
                EeUnitLine.RangedAntiArmor => RtsArmType.Archer,
                EeUnitLine.CavalryArmor => RtsArmType.Cavalry,
                EeUnitLine.SiegeArtillery or EeUnitLine.NavalCapital => RtsArmType.Artillery,
                _ => RtsArmType.Infantry
            };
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
                Arm = mappedArm,
                EeSpec = spec,
                Domain = spec.Domain,
                EpochTier = spec.EpochTier,
                RawVehicleCount = Math.Max(1, entry.RawUnits),
                Altitude = spec.Domain == EeDomain.Air ? 6.8f + (id % 3) * 0.7f : 0f,
                IsAmphibiousMarine = amphibious,
                SoldiersMax = count,
                MaxHp = spec.BaseHp * scale,
                Hp = spec.BaseHp * scale,
                Attack = spec.BaseAttack * Math.Min(1, count / 24f),
                Defense = spec.BaseDefense,
                Armor = spec.BaseArmor,
                Speed = spec.Speed,
                Range = spec.Range,
                ReloadSeconds = spec.ReloadSeconds,
                Ammo = spec.Trajectory == EeWeaponTrajectory.Melee ? 0 : 999,
                MaxAmmo = spec.Trajectory == EeWeaponTrajectory.Melee ? 0 : 999,
                Formation = spec.Line == EeUnitLine.CavalryArmor ? RtsFormation.Wedge
                    : (spec.Line == EeUnitLine.SiegeArtillery || spec.Domain == EeDomain.Sea) ? RtsFormation.Battery
                    : RtsFormation.Line,
                VisualModels = spec.Domain == EeDomain.Sea ? Math.Clamp(entry.RawUnits, 2, 5)
                    : spec.Domain == EeDomain.Air ? Math.Clamp(entry.RawUnits, 2, 4)
                    : RtsFormationSpec.ForRegiment(count, mappedArm).ModelCount,
                X = x,
                Z = z,
                HomeX = x,
                HomeZ = z,
                TargetX = x,
                TargetZ = z,
                FacingX = side == 0 ? 1f : -1f,
                FacingZ = 0f
            };
            return u;
        }

        public float ApplyDamage(float rawDamage, bool flanking, bool armorPiercing,
            float cohesionShock = 0f, float extraMoraleShock = 0f, bool rearAttack = false,
            float shockDirX = 0f, float shockDirZ = 0f)
        {
            if (!IsAlive) return 0f;
            // Disrupted formations lose up to 42% of their shield/armor effectiveness!
            float cohesionDefMul = 0.58f + 0.42f * Clamp01(Cohesion / 60f);
            float effArmor = (armorPiercing ? Armor * 0.30f : Armor) * cohesionDefMul;
            float effDefense = Defense * cohesionDefMul * (Action == RtsUnitAction.Bracing ? 1.35f : 1f);
            float mitigation = 100f / (100f + Math.Max(0f, effArmor * 2.2f + effDefense * 0.9f));
            float dirMul = rearAttack ? 1.78f : (flanking ? 1.42f : 1f);
            float dmg = Math.Max(2f, rawDamage * mitigation * dirMul);
            Hp = Math.Max(0f, Hp - dmg);

            // Apply formation disruption (cohesion shock from charges, flanks, artillery shellshock)
            float totalCohesionHit = cohesionShock
                + (rearAttack ? 20f : (flanking ? 11f : 0f))
                + (dmg / Math.Max(1f, MaxHp)) * 42f;
            if (Action == RtsUnitAction.Bracing) totalCohesionHit *= 0.42f;
            if (totalCohesionHit > 0.1f)
            {
                Cohesion = Math.Max(0f, Cohesion - totalCohesionHit);
                if (totalCohesionHit >= 13f)
                {
                    RecentShockAge = 0f;
                    if (shockDirX * shockDirX + shockDirZ * shockDirZ > 1e-4f)
                    {
                        ShockDirX = shockDirX;
                        ShockDirZ = shockDirZ;
                    }
                }
            }

            // Broken / disordered formations suffer massively amplified morale shock (被冲乱 -> 军心崩盘)!
            float disorderMoraleMul = Cohesion < 35f ? 1.85f : (Cohesion < 55f ? 1.35f : 1f);
            float moraleHit = ((dmg / Math.Max(1f, MaxHp)) * 76f + (rearAttack ? 16f : (flanking ? 8.5f : 0f)) + extraMoraleShock) * disorderMoraleMul;
            ModifyMorale(-moraleHit);
            if (Hp <= 0.01f)
            {
                Hp = 0f;
                Morale = 0f;
                Cohesion = 0f;
                Action = RtsUnitAction.Destroyed;
            }
            return dmg;
        }

        public int ApplyDesertion(int desiredSoldiers)
        {
            if (!IsAlive || desiredSoldiers <= 0) return 0;
            int alive = SoldiersAlive;
            if (alive <= 2) return 0;
            int actual = Math.Min(desiredSoldiers, Math.Max(1, alive - 2));
            float hpPerMan = MaxHp / Math.Max(1f, SoldiersMax);
            Hp = Math.Max(hpPerMan * 1.5f, Hp - actual * hpPerMan);
            DesertersLost += actual;
            ModifyMorale(-actual * 1.8f);
            return actual;
        }

        public void ModifyMorale(float delta)
        {
            if (!IsAlive) return;
            Morale = Math.Max(0f, Math.Min(MaxMorale, Morale + delta));
            bool shatter = Morale <= 20f || (Morale <= 30f && Cohesion <= 22f);
            if (shatter && Action != RtsUnitAction.Routing && Action != RtsUnitAction.Destroyed)
            {
                Action = RtsUnitAction.Routing;
                StateAge = 0f;
            }
            else if (Action == RtsUnitAction.Routing && Morale >= 42f && Cohesion >= 30f && HpRatio > 0.28f)
            {
                Action = RtsUnitAction.Rallying;
                StateAge = 0f;
            }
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
        public float StartY, TargetY;
        public float Progress; // 0..1
        public float Duration;
        public float ArcHeight;
        public float Damage;
        public bool ArmorPiercing;
        public bool Impacted;
        internal bool HitUnit;
        public float ImpactAge;
        // Gunpowder ballistics extensions: bouncing roundshot, explosive shells, canister cones & rank volleys!
        public int BouncesRemaining;
        public int BounceIndex;
        public float SplashRadius;
        public int PelletCount = 1;
        public int VolleyRank = -1;
        public int VolleyPlatoon = -1;
        public float VisualScale = 1f;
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
                case RtsUnitAction.Marching:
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
        // A recall ends the attack immediately. The gate must stay open until
        // the last surviving formation has actually crossed back inside.
        public bool SortieDeployed => Deployed(SortieCavalry) || Deployed(SortieInfantry);
        static bool Deployed(RtsUnit u) => u.IsAlive && u.Action != RtsUnitAction.Idle;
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
            // A renewed order outside the gate can resume the charge in place.
            bool outside = u.Action == RtsUnitAction.SortieFallback && (u.TargetX != u.HomeX || u.TargetZ != u.HomeZ);
            u.Action = outside ? RtsUnitAction.SortieCharge : RtsUnitAction.SortieAssemble;
            u.TargetX = GateOutX;
            u.TargetZ = GateOutZ;
            u.FacingX = u.TargetX - u.X;
            u.FacingZ = u.TargetZ - u.Z;
            Normalize(ref u.FacingX, ref u.FacingZ);
            u.StateAge = 0f;
        }

        void RecallUnit(RtsUnit u)
        {
            if (!u.IsCombatCapable || u.Action is RtsUnitAction.Idle or RtsUnitAction.SortieFallback) return;
            // Only units still in the passage can reverse directly. Others
            // retrace the two legs of the approach, even after a flank attack.
            bool inPassage = u.Action == RtsUnitAction.SortieAssemble;
            u.TargetX = inPassage ? u.HomeX : GateOutX;
            u.TargetZ = inPassage ? u.HomeZ : GateOutZ;
            u.TargetUnitId = -1;
            u.Action = RtsUnitAction.SortieFallback;
            u.StateAge = 0f;
        }

        void BeginFallback()
        {
            SortieActive = false;
            SortieCooldown = 7.5f;
            TacticalBanner = "守军鸣金收兵，退回城门休整";
            RecallUnit(SortieCavalry);
            RecallUnit(SortieInfantry);
        }

        public void Tick(float dt, bool enemyArtilleryActive, bool gatePassable = true)
        {
            if (dt <= 0f) return;
            SiegeElapsed += dt;
            if (SortieCooldown > 0f) SortieCooldown = Math.Max(0f, SortieCooldown - dt);

            // 1. Autonomous Garrison Sortie AI Evaluator (never passive!)
            bool batteryAlive = SiegeBattery != null && SiegeBattery.Unit.IsCombatCapable;
            bool assaultAlive = AssaultUnit != null && AssaultUnit.IsCombatCapable;
            bool sortieHealthy = (SortieCavalry.IsCombatCapable && SortieCavalry.HpRatio >= 0.42f && SortieCavalry.MoraleRatio >= 0.45f)
                              || (SortieInfantry.IsCombatCapable && SortieInfantry.HpRatio >= 0.42f && SortieInfantry.MoraleRatio >= 0.45f);

            if (!SortieDeployed && !ManualRecallForced && SortieCooldown <= 0f && sortieHealthy)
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
            for (int i = 0; i < 2; i++)
            {
                var s = i == 0 ? SortieCavalry : SortieInfantry;
                if (!s.IsAlive) continue;
                // The first formation may have just routed or destroyed the battery.
                RtsUnit primaryTarget = SiegeBattery.Unit.IsCombatCapable ? SiegeBattery.Unit :
                    AssaultUnit.IsCombatCapable ? AssaultUnit : null;
                s.AttackCooldown = Math.Max(0f, s.AttackCooldown - dt);
                s.StateAge += dt;

                // Auto-fallback if battered or routed or all targets cleared
                if (s.Action == RtsUnitAction.SortieCharge || s.Action == RtsUnitAction.SortieEngage)
                {
                    if (!ManualSortieForced && (s.HpRatio < 0.28f || s.MoraleRatio < 0.24f || primaryTarget == null))
                    {
                        RecallUnit(s);
                    }
                }

                switch (s.Action)
                {
                    case RtsUnitAction.Idle:
                        // Sheltered survivors recover here. A morale check below
                        // the rout threshold would keep sending them outside.
                        s.Morale = Math.Min(s.MaxMorale, s.Morale + dt * 4.5f);
                        s.Stamina = Math.Min(s.MaxStamina, s.Stamina + dt * 8f);
                        break;

                    case RtsUnitAction.SortieAssemble:
                        if (gatePassable && MoveToward(s, GateOutX, GateOutZ, s.Speed * 1.05f, dt, 0.35f))
                        {
                            s.Action = RtsUnitAction.SortieCharge;
                            s.StateAge = 0f;
                        }
                        break;

                    case RtsUnitAction.SortieCharge:
                    case RtsUnitAction.SortieEngage:
                        if (primaryTarget == null || !primaryTarget.IsAlive)
                        {
                            RecallUnit(s);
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
                        s.TargetUnitId = -1;
                        if (s.TargetX != s.HomeX || s.TargetZ != s.HomeZ)
                        {
                            // Align on the arch before turning down its narrow passage.
                            if (MoveToward(s, GateOutX, GateOutZ, s.Speed * 1.15f, dt, .01f))
                            {
                                s.TargetX = s.HomeX;
                                s.TargetZ = s.HomeZ;
                            }
                            break;
                        }
                        if (MoveToward(s, s.HomeX, s.HomeZ, s.Speed * 1.15f, dt, 0.35f))
                        {
                            s.Action = RtsUnitAction.Idle;
                            s.StateAge = 0f;
                        }
                        break;
                }
            }

            if (SortieActive &&
                SortieCavalry.Action is RtsUnitAction.Idle or RtsUnitAction.Destroyed or RtsUnitAction.SortieFallback or RtsUnitAction.Routing &&
                SortieInfantry.Action is RtsUnitAction.Idle or RtsUnitAction.Destroyed or RtsUnitAction.SortieFallback or RtsUnitAction.Routing)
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
    /// Individual panicked soldier deserting from a disrupted / shattered formation (阵型冲乱后溃逃的单个逃兵).
    /// Sprints frantically toward their own rear edge while evading enemy regiments.
    /// </summary>
    public sealed class RtsDeserter
    {
        public int Id;
        public int SourceUnitId;
        public int Side;
        public int AppearanceSeed;
        public string CultureFamily = "Huaxia";
        public uint TeamRgb;
        public RtsArmType Arm;
        public float X, Z;
        public float VelX, VelZ;
        public float FacingX, FacingZ;
        public float Age;
        public float MaxAge = 15f;
        public bool Escaped;
    }

    /// <summary>
    /// Open-Source RTS (0 A.D. / OpenRA / SpringRTS) + Total War Inspired Tactical Field Battle Simulation:
    ///   - Combined-arms intelligent AI on both sides: Infantry line-holding, backline cavalry-screening & square bracing;
    ///     Archer focus-fire on wavering targets & skirmish kiting; Cavalry wide envelopment, momentum shock charges,
    ///     cycle-charging & rout pursuit; Artillery dense-formation shellshock & counter-battery fire.
    ///   - Formation Cohesion (阵型齐整度), 3-arc Directional Flanking (正面/侧翼/背后), Cavalry Momentum Shock,
    ///     Panic Contagion (连锁溃散), Individual Deserters (冲乱逃兵), and Banner Rallying (重整旗鼓).
    /// </summary>
    public sealed partial class RtsFieldBattleSim
    {
        internal bool CampaignHandoffUsed;
        public readonly List<RtsUnit> Units = new List<RtsUnit>();
        public readonly List<RtsProjectile> Projectiles = new List<RtsProjectile>();
        public readonly List<RtsDeserter> Deserters = new List<RtsDeserter>();
        public readonly Dictionary<int, RtsArtilleryBatteryFsm> Batteries = new Dictionary<int, RtsArtilleryBatteryFsm>();

        public RtsBattleEra Era { get; private set; } = RtsBattleEra.Classic;
        public float ArenaHalfX { get; private set; } = 32f;
        public float ArenaHalfZ { get; private set; } = 18f;
        public string AttackerRealm { get; }
        public string DefenderRealm { get; }
        public uint AttackerRgb { get; }
        public uint DefenderRgb { get; }
        public EeBattleTheater Theater { get; private set; } = EeBattleTheater.Land;
        public float ShorelineX { get; private set; }
        public bool SeaOnWestSide { get; private set; } = true;
        public int AttackerEpoch { get; private set; } = 1;
        public int DefenderEpoch { get; private set; } = 1;
        public bool PlayerAiAutoControl { get; set; } = true;
        RtsTacticalOrder playerOrder = RtsTacticalOrder.Advance;
        public RtsTacticalOrder PlayerOrder
        {
            get => playerOrder;
            set
            {
                playerOrder = value;
                PlayerAiAutoControl = false;
            }
        }
        public float Elapsed { get; private set; }
        public int WinnerSide { get; private set; } = -1; // -1 = active, 0 = attacker, 1 = defender
        public int TotalArrowVolleys { get; private set; }
        public int TotalCannonSalvos { get; private set; }
        public int TotalMeleeHits { get; private set; }
        public int TotalCharges { get; private set; }
        public int TotalFlankHits { get; private set; }
        public int TotalSkirmishes { get; private set; }
        public int TotalRouts { get; private set; }
        public int TotalDeserters { get; private set; }
        public int Side0Deserters { get; private set; }
        public int Side1Deserters { get; private set; }
        public string LastTacticalEvent { get; private set; } = "两军列阵对峙，斥候与轻骑已开始侧翼迂回";

        public void InjectTacticalBanner(string text)
        {
            if (!string.IsNullOrEmpty(text)) LastTacticalEvent = text;
        }

        int nextProjId = 1;
        int nextDeserterId = 1;
        uint rngState = 0x9E3779B9u;

        public RtsFieldBattleSim(
            string attackerRealm, string attackerFamily, uint attackerRgb, int attackerTotalSoldiers, long attackerCorpsId, int attackerRealmId,
            string defenderRealm, string defenderFamily, uint defenderRgb, int defenderTotalSoldiers, long defenderCorpsId, int defenderRealmId)
            : this(attackerRealm, attackerFamily, attackerRgb, attackerTotalSoldiers, attackerCorpsId, attackerRealmId,
                   defenderRealm, defenderFamily, defenderRgb, defenderTotalSoldiers, defenderCorpsId, defenderRealmId,
                   RtsBattleEra.Classic)
        {
        }

        public RtsFieldBattleSim(
            string attackerRealm, string attackerFamily, uint attackerRgb, int attackerTotalSoldiers, long attackerCorpsId, int attackerRealmId,
            string defenderRealm, string defenderFamily, uint defenderRgb, int defenderTotalSoldiers, long defenderCorpsId, int defenderRealmId,
            RtsBattleEra era)
        {
            Era = era;
            AttackerRealm = string.IsNullOrEmpty(attackerRealm) ? "攻方军团" : attackerRealm;
            DefenderRealm = string.IsNullOrEmpty(defenderRealm) ? "守方军团" : defenderRealm;
            AttackerRgb = attackerRgb;
            DefenderRgb = defenderRgb;
            rngState ^= (uint)(attackerTotalSoldiers * 2654435761L ^ defenderTotalSoldiers * 1597334677L ^ attackerRealmId * 97 ^ defenderRealmId * 31 ^ ((int)era * 7919));
            if (rngState == 0u) rngState = 0xA511E9B3u;

            if (era == RtsBattleEra.Classic)
            {
                ArenaHalfX = 32f;
                ArenaHalfZ = 18f;
                SpawnArmy(0, AttackerRealm, attackerFamily, attackerRgb, attackerTotalSoldiers, attackerCorpsId, attackerRealmId);
                SpawnArmy(1, DefenderRealm, defenderFamily, defenderRgb, defenderTotalSoldiers, defenderCorpsId, defenderRealmId);
            }
            else
            {
                ArenaHalfX = 52f;
                ArenaHalfZ = 31f;
                LastTacticalEvent = era switch
                {
                    RtsBattleEra.AgeOfDiscovery => "大航海火器会战展开！西班牙大方阵、鸟铳三段击、半回旋火枪骑与佛朗机炮已列阵就位",
                    RtsBattleEra.LineInfantry => "线列排队枪毙大决战展开！三排燧发线列、散兵线与多门加农/臼炮连已展开炮火对射",
                    _ => "东西方火器大决战展开！燧发线列·大方阵·半回旋火枪骑 对阵 明军鸟铳三段击·三眼铳·车营·红衣大炮"
                };
                SpawnGunpowderArmy(0, AttackerRealm, attackerFamily, attackerRgb, attackerTotalSoldiers, attackerCorpsId, attackerRealmId, era);
                SpawnGunpowderArmy(1, DefenderRealm, defenderFamily, defenderRgb, defenderTotalSoldiers, defenderCorpsId, defenderRealmId, era);
            }
        }

        private RtsFieldBattleSim(
            EeBattleTheater theater, bool seaOnWest, int atkEpoch, int defEpoch,
            string atkRealm, uint atkRgb, string defRealm, uint defRgb, uint seed)
        {
            Theater = theater;
            SeaOnWestSide = seaOnWest;
            ShorelineX = 0f;
            AttackerEpoch = Math.Clamp(atkEpoch, 1, 11);
            DefenderEpoch = Math.Clamp(defEpoch, 1, 11);
            AttackerRealm = string.IsNullOrEmpty(atkRealm) ? "攻方军团" : atkRealm;
            DefenderRealm = string.IsNullOrEmpty(defRealm) ? "守方军团" : defRealm;
            AttackerRgb = atkRgb;
            DefenderRgb = defRgb;
            rngState = seed == 0u ? 0xA511E9B3u : seed;
            LastTacticalEvent = theater switch
            {
                EeBattleTheater.Naval => $"全战海战展开：{AttackerRealm}（{EeUnitCatalog.EpochName(AttackerEpoch)}）vs {DefenderRealm}（{EeUnitCatalog.EpochName(DefenderEpoch)}）",
                EeBattleTheater.Littoral => $"陆海大战场展开：外海舰队岸轰登陆 vs 海岸陆军炮台防线！",
                _ => $"全战会战展开：{AttackerRealm}（{EeUnitCatalog.EpochName(AttackerEpoch)}）vs {DefenderRealm}（{EeUnitCatalog.EpochName(DefenderEpoch)}）"
            };
        }

        /// <summary>
        /// Builds an Empire Earth-aligned Multi-Epoch 3D RTS Grand Battle for Land, Naval, or Land-vs-Sea (Littoral) theaters!
        /// </summary>
        public static RtsFieldBattleSim CreateEeBattle(
            EmpireWorld w, EeBattleTheater theater,
            Realm atkRealm, uint atkRgb, CorpsData atkCorps, FleetData atkFleet, int atkFallbackTotal,
            Realm defRealm, uint defRgb, CorpsData defCorps, FleetData defFleet, int defFallbackTotal,
            Ck3BattleSimulation campaign = null)
        {
            string atkCul = atkRealm != null ? (TechnologySystem.GetCultureOf(atkRealm) ?? "") : "";
            string defCul = defRealm != null ? (TechnologySystem.GetCultureOf(defRealm) ?? "") : "";
            int atkEra = EeUnitCatalog.CultureEpochTier(atkCul);
            int defEra = EeUnitCatalog.CultureEpochTier(defCul);
            bool atkIsNaval = atkFleet != null && (theater == EeBattleTheater.Naval || atkCorps == null);
            bool defIsNaval = defFleet != null && (theater == EeBattleTheater.Naval || defCorps == null);
            bool seaOnWest = theater == EeBattleTheater.Naval || atkIsNaval || !defIsNaval;

            uint seed = (uint)((atkRealm?.Id ?? 1) * 2654435761L ^ (defRealm?.Id ?? 2) * 1597334677L ^ ((int)theater + 7) * 97L);
            var sim = new RtsFieldBattleSim(
                theater, seaOnWest, atkEra, defEra,
                atkRealm?.Name ?? "攻方", atkRgb, defRealm?.Name ?? "守方", defRgb, seed);

            sim.DeployEeSide(w, 0, atkRealm, atkCul, atkEra, atkRgb, atkCorps, atkFleet, atkIsNaval, atkFallbackTotal, campaign?.Attacker);
            sim.DeployEeSide(w, 1, defRealm, defCul, defEra, defRgb, defCorps, defFleet, defIsNaval, defFallbackTotal, campaign?.Defender);
            return sim;
        }

        void DeployEeSide(
            EmpireWorld w, int side, Realm realm, string culture, int era, uint rgb,
            CorpsData corps, FleetData fleet, bool isNaval, int fallbackTotal, Ck3BattleSide campaignSide,
            List<EeForceRegimentEntry> exercise = null)
        {
            string rName = realm?.Name ?? (side == 0 ? "攻方" : "守方");
            string family = realm != null ? Names.PeopleOf(realm) : "Huaxia";
            int idBase = side == 0 ? 10 : 30;
            // In Littoral mode, place naval side on the Ocean half and land side on the Coast half!
            float sideSign;
            if (Theater == EeBattleTheater.Littoral)
                sideSign = isNaval ? (SeaOnWestSide ? -1f : 1f) : (SeaOnWestSide ? 1f : -1f);
            else
                sideSign = side == 0 ? -1f : 1f;

            var roster = exercise ?? campaignSide?.DeploymentRoster() ?? (isNaval
                ? EeCityMilitarySystem.BuildNavalFleetRoster(realm, fleet?.warships ?? Math.Max(1, fallbackTotal / 60), includeLandingMarines: Theater == EeBattleTheater.Littoral, fleet: fleet)
                : EeCityMilitarySystem.BuildLandForceRoster(w, realm, corps, Math.Max(0, fallbackTotal)));

            int infIdx = 0;
            for (int i = 0; i < roster.Count; i++)
            {
                var entry = roster[i];
                var spec = entry.Spec;
                bool amphibious = isNaval && spec.Domain == EeDomain.Land;
                float x, z;
                if (spec.Domain == EeDomain.Air)
                {
                    x = sideSign * 13.5f;
                    z = spec.Line == EeUnitLine.AirFighter ? 6.5f : -6.5f;
                }
                else if (spec.Domain == EeDomain.Sea)
                {
                    x = spec.Line == EeUnitLine.NavalEscort ? sideSign * 8.2f
                        : spec.Line == EeUnitLine.NavalCapital ? sideSign * 12.6f
                        : sideSign * 15.2f;
                    z = spec.Line == EeUnitLine.NavalEscort ? 4.2f
                        : spec.Line == EeUnitLine.NavalCapital ? -0.6f
                        : -5.4f;
                }
                else if (amphibious)
                {
                    // The marine battalion disembarks at the beach, within reach of the offshore escort.
                    x = -sideSign * 1.7f;
                    z = 0.8f;
                }
                else
                {
                    if (spec.Line == EeUnitLine.MeleeInfantry)
                    {
                        x = sideSign * 7.6f;
                        z = infIdx++ == 0 ? 3.2f : -3.2f;
                    }
                    else if (spec.Line == EeUnitLine.RangedAntiArmor)
                    {
                        x = sideSign * 10.8f;
                        z = 0.4f;
                    }
                    else if (spec.Line == EeUnitLine.CavalryArmor)
                    {
                        x = sideSign * 9.4f;
                        z = side == 0 ? 7.6f : -7.6f;
                    }
                    else
                    {
                        x = sideSign * 14.0f;
                        z = side == 0 ? -4.2f : 4.2f;
                    }
                }

                string title = amphibious ? $"{rName} · 抢滩陆战营 ({spec.Name})" : $"{rName} · {spec.Name}";
                var u = RtsUnit.CreateFromEe(
                    idBase + i + 1, side, entry, title, rName, family, rgb, x, z,
                    corps?.id ?? (fleet?.id ?? -1L), realm?.Id ?? -1, amphibious);
                u.FacingX = -sideSign;
                u.FacingZ = 0f;
                u.FlankWaySign = side == 0 ? 1 : -1;
                Units.Add(u);
                if (spec.Line == EeUnitLine.SiegeArtillery)
                    Batteries[u.UnitId] = new RtsArtilleryBatteryFsm(u, initialReloadFraction: side == 0 ? 0.65f : 0.45f);
            }
        }

        public void IssueMoveOrder(int unitId, float worldX, float worldZ)
        {
            var u = FindUnit(unitId);
            if (u == null || u.Side != 0 || !u.IsCombatCapable || WinnerSide >= 0 ||
                float.IsNaN(worldX) || float.IsNaN(worldZ)) return;
            u.OrderOverride = null;
            u.CycleOutTimer = 0;
            ClearMission(u);
            u.TargetX = ClampDomainX(u, worldX);
            u.TargetZ = ClampArenaZ(worldZ);
            u.HasManualMoveOrder = true;
            u.ManualTargetUnitId = -1;
            LastTacticalEvent = $"指挥 {u.Name} 机动至战区 ({u.TargetX:0.0}, {u.TargetZ:0.0})";
        }

        public void IssueTargetOrder(int unitId, int targetUnitId)
        {
            var u = FindUnit(unitId);
            var t = FindUnit(targetUnitId);
            if (u == null || t == null || u.Side != 0 || !u.IsCombatCapable || !t.IsCombatCapable ||
                WinnerSide >= 0 || u.Side == t.Side) return;
            if (u.EeSpec != null && t.EeSpec != null &&
                (EeUnitCatalog.CounterMultiplier(u.EeSpec,t.EeSpec)<=0f ||
                 u.EeSpec.Trajectory==EeWeaponTrajectory.Melee && t.Domain!=u.Domain)) return;
            u.OrderOverride = null;
            u.CycleOutTimer = 0;
            ClearMission(u);
            u.ManualTargetUnitId = targetUnitId;
            u.HasManualMoveOrder = false;
            LastTacticalEvent = $"指令 {u.Name} 集火打击 {t.Name}！";
        }

        float NextRand()
        {
            uint x = rngState;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            rngState = x;
            return (x & 0x00FFFFFFu) / 16777216f;
        }

        // Templates describe relative frontage, never additional recruits. Keep
        // small detachments together until there are enough people to split off
        // a file or a gun crew. Rounded prefix shares always sum to the levy.
        static int[] Muster(int total, bool powder)
        {
            int[] weights = powder ? new[] { 38, 34, 34, 18, 22, 22, 11, 11 } : new[] { 28, 28, 20, 16, 8 };
            int admitted = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                bool battery = powder ? i >= 6 : i == 4;
                int minimum = battery ? 6 : 4;
                if (i > 0 && (long)total * weights[i] < (powder ? 190 : 100) * minimum)
                    weights[i] = 0;
                admitted += weights[i];
            }
            total = Math.Max(0, total);
            int prefix = 0, allocated = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                prefix += weights[i];
                int through = (int)(((long)total * prefix + admitted / 2) / admitted);
                weights[i] = through - allocated;
                allocated = through;
            }
            return weights;
        }

        void SpawnArmy(int side, string realm, string family, uint rgb, int totalSoldiers, long corpsId, int realmId)
        {
            float dir = side == 0 ? -1f : 1f;
            int idBase = side == 0 ? 10 : 20;
            var sizes = Muster(totalSoldiers, false);

            // Frontline Left & Right Infantry Regiments
            var infL = RtsUnit.Create(idBase + 1, side, RtsArmType.Infantry, realm + " · 左翼步兵营", realm, family, rgb, sizes[0], dir * 7.8f, 3.0f, corpsId, realmId);
            var infR = RtsUnit.Create(idBase + 2, side, RtsArmType.Infantry, realm + " · 右翼步兵营", realm, family, rgb, sizes[1], dir * 7.8f, -3.0f, corpsId, realmId);
            // Mid-rear Archer Regiment
            var arc = RtsUnit.Create(idBase + 3, side, RtsArmType.Archer, realm + " · 中军弓弩营", realm, family, rgb, sizes[2], dir * 11.4f, 0.2f, corpsId, realmId);
            // Opposite-wing Cavalry Squadrons so both sides execute genuine asymmetric flank envelopments!
            float cavZ = side == 0 ? 7.4f : -7.4f;
            var cav = RtsUnit.Create(idBase + 4, side, RtsArmType.Cavalry, realm + " · 铁骑突击营", realm, family, rgb, sizes[3], dir * 9.2f, cavZ, corpsId, realmId);
            cav.FlankWaySign = side == 0 ? 1 : -1;
            // Rear Artillery Battery (persistent reload FSM!)
            var art = RtsUnit.Create(idBase + 5, side, RtsArmType.Artillery, realm + " · 野战火炮连", realm, family, rgb, sizes[4], dir * 14.2f, side == 0 ? -3.4f : 3.4f, corpsId, realmId);

            if (infL.SoldiersMax > 0) Units.Add(infL);
            if (infR.SoldiersMax > 0) Units.Add(infR);
            if (arc.SoldiersMax > 0) Units.Add(arc);
            if (cav.SoldiersMax > 0) Units.Add(cav);
            if (art.SoldiersMax == 0) return;
            Units.Add(art);
            Batteries[art.UnitId] = new RtsArtilleryBatteryFsm(art, initialReloadFraction: side == 0 ? 0.65f : 0.42f);
        }

        public void Summary(out int side0Alive, out int side1Alive, out float side0HpPct, out float side1HpPct, out float side0Morale, out float side1Morale)
        {
            side0Alive = side1Alive = 0;
            float h0 = 0f, m0 = 0f, mh0 = 0f, h1 = 0f, m1 = 0f, mh1 = 0f;
            int c0 = 0, c1 = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                int living = u.SoldiersAlive;
                if (u.Side == 0) { side0Alive += living; h0 += u.Hp; mh0 += u.MaxHp; if (living > 0) { m0 += u.Morale; c0++; } }
                else { side1Alive += living; h1 += u.Hp; mh1 += u.MaxHp; if (living > 0) { m1 += u.Morale; c1++; } }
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
            RefreshPlan();
            foreach (var unit in Units) if (unit.IsAlive) unit.PrepareMotion(dt);

            // 1. Advance projectiles (arrows & cannonballs)
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                var p = Projectiles[i];
                if (!p.Impacted)
                {
                    float before=p.Progress;
                    p.Progress += dt / Math.Max(0.15f, p.Duration);
                    AdvanceFlight(p,before,dt);
                    if (p.Progress >= 1f)
                    {
                        p.Progress = 1f;
                        p.Impacted = true;
                        p.ImpactAge = 0f;
                        ApplyProjectileImpact(p);
                        Emit(BattleContactKind.Impact,FindUnit(p.SourceUnitId),FindUnit(p.TargetUnitId),
                            p.TargetX,p.TargetZ,p.Kind,hit:p.HitUnit);
                    }
                }
                else
                {
                    p.ImpactAge += dt;
                    if (p.ImpactAge >= 1.15f) Projectiles.RemoveAt(i);
                }
            }

            // 2. Step running Deserters (逃兵向后方溃逃并躲避敌军) & drifting black-powder smoke banks!
            TickDeserters(dt);
            TickSmokeClouds(dt);

            // 3. Step each regiment's intelligent Open-Source RTS AI + Cohesion/Morale/Desertion FSM
            int alive0 = 0, alive1 = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.IsAlive) continue;
                if (u.IsCombatCapable) { if (u.Side == 0) alive0++; else alive1++; }

                u.AttackCooldown = Math.Max(0f, u.AttackCooldown - dt);
                u.MuzzleFlashTimer = Math.Max(0f, u.MuzzleFlashTimer - dt);
                u.DesertionCooldown = Math.Max(0f, u.DesertionCooldown - dt);
                u.CycleOutTimer = Math.Max(0f, u.CycleOutTimer - dt);
                u.RecentShockAge += dt;
                u.VolleyFlashAge += dt;
                u.StateAge += dt;

                bool wasRouting = u.Action == RtsUnitAction.Routing;
                int closeEnemies = CountEnemiesWithin(u, 2.85f);

                // Cohesion & Morale ambient dynamics (surround pressure vs steady recovery near intact allies)
                if (closeEnemies >= 2)
                {
                    u.Cohesion = Math.Max(0f, u.Cohesion - dt * (5.5f + (closeEnemies - 2) * 3.5f));
                    u.ModifyMorale(-dt * (4.5f + (closeEnemies - 2) * 3.0f));
                }
                else if (closeEnemies == 0 && u.Action != RtsUnitAction.Routing)
                {
                    float recover = u.Action == RtsUnitAction.Rallying ? 16f : 8.5f;
                    u.Cohesion = Math.Min(u.MaxCohesion, u.Cohesion + dt * recover);
                    if (HasIntactAllyWithin(u, 7.5f))
                        u.ModifyMorale(dt * 2.2f);
                }

                // Check for individual desertion when formation is disrupted/shattered (被冲乱 -> 逃兵)!
                if (u.IsAlive && u.Action != RtsUnitAction.Routing && u.DesertionCooldown <= 0f)
                {
                    bool disruptedPanic = (u.Cohesion < 48f && u.Morale < 66f) || (u.Cohesion < 32f && u.RecentShockAge < 1.2f);
                    if (disruptedPanic && u.SoldiersAlive > 4)
                    {
                        float chance = (1f - u.CohesionRatio) * 0.65f + (1f - u.MoraleRatio) * 0.55f + (u.RecentShockAge < 0.8f ? 0.35f : 0f);
                        if (NextRand() < chance * dt * 2.2f)
                        {
                            int count = u.Cohesion < 26f ? 2 : 1;
                            SpawnDesertersFrom(u, count, "阵脚被冲乱，士兵四散逃逸！");
                            u.DesertionCooldown = 1.45f;
                        }
                    }
                }

                // Handle transition into full regiment Rout + Panic Contagion!
                if (!wasRouting && u.Action == RtsUnitAction.Routing)
                    OnRegimentBroken(u);

                // Routing FSM (flee toward rear edge; can Rally if safe & supported!)
                if (u.Action == RtsUnitAction.Routing)
                {
                    float fleeX = u.Side == 0 ? -30f : 30f;
                    float fleeZ = u.HomeZ + (u.Z >= 0f ? 2.5f : -2.5f);
                    // Evade closest pursuing enemy
                    var threat = NearestEnemy(u, 6.5f);
                    if (threat != null)
                    {
                        float ex = u.X - threat.X, ez = u.Z - threat.Z;
                        Normalize(ref ex, ref ez);
                        fleeX = u.X + ex * 10f + (u.Side == 0 ? -6f : 6f);
                        fleeZ = u.Z + ez * 8f;
                    }
                    StepMoveSteered(u, fleeX, fleeZ, u.Speed * 1.28f, dt, 0.4f);
                    u.ChargeMomentum = 0f;

                    // Routing units bleed occasional stragglers/deserters if pursued
                    if (threat != null && u.DesertionCooldown <= 0f && u.SoldiersAlive > 4)
                    {
                        SpawnDesertersFrom(u, 1, null);
                        u.DesertionCooldown = 2.1f;
                    }

                    // Rally check once safely clear of enemy melee and near an intact friendly banner!
                    if (closeEnemies == 0 && threat == null && u.HpRatio > 0.28f)
                    {
                        u.Cohesion = Math.Min(u.MaxCohesion, u.Cohesion + dt * 7.5f);
                        if (HasIntactAllyWithin(u, 10.5f)) u.ModifyMorale(dt * 6.5f);
                    }
                    continue;
                }

                // Brief Rallying stabilization before rejoining the fight
                if (u.Action == RtsUnitAction.Rallying)
                {
                    u.Cohesion = Math.Min(u.MaxCohesion, u.Cohesion + dt * 15f);
                    u.ModifyMorale(dt * 5f);
                    if (u.StateAge >= 1.6f || closeEnemies > 0)
                    {
                        u.Action = RtsUnitAction.Idle;
                        Emit(BattleContactKind.Rally,u,null,u.X,u.Z);
                        u.StateAge = 0f;
                        LastTacticalEvent = $"{u.Name} 重整旗鼓，重返战阵！";
                    }
                    continue;
                }

                // Side 0 obeys per-unit OrderOverride or PlayerAiAutoControl/PlayerOrder; Side 1 runs autonomous RTS Commander AI!
                if (AdvanceIndependentOrder(u,dt)) continue;
                RtsTacticalOrder order = u.OrderOverride ?? ((u.Side == 0 && !PlayerAiAutoControl) ? PlayerOrder : ComputeAiCommanderOrder(u));
                if (order == RtsTacticalOrder.Recall && u.Side == 0)
                {
                    u.Action = RtsUnitAction.SortieFallback;
                    u.ChargeMomentum = 0f;
                    StepMoveSteered(u, u.HomeX, u.HomeZ, u.Speed, dt, 0.35f);
                    continue;
                }

                if (ExecuteMission(u,dt,ref order)) continue;

                // Empire Earth Multi-Epoch / Multi-Domain (Land, Sea, Air & Littoral) Unit Execution!
                if (u.EeSpec != null)
                {
                    TickEeMultiDomainUnit(u, order, dt);
                    continue;
                }

                // --- ARM-SPECIFIC & GUNPOWDER-ERA INTELLIGENT RTS BEHAVIORS ---
                if (u.Arm == RtsArmType.Artillery && Batteries.TryGetValue(u.UnitId, out var bat))
                {
                    if (u.IsGunpowderUnit) TickGunpowderArtillery(u, bat, order, dt);
                    else TickArtillery(u, bat, order, dt);
                    continue;
                }

                if (u.IsFirearmInfantry)
                {
                    TickFirearmInfantry(u, order, dt);
                    continue;
                }

                if (u.IsFirearmCavalry)
                {
                    TickFirearmCavalry(u, order, dt);
                    continue;
                }

                if (u.Arm == RtsArmType.Archer)
                {
                    TickArcher(u, order, dt);
                    continue;
                }

                if (u.Arm == RtsArmType.Cavalry)
                {
                    TickCavalry(u, order, dt);
                    continue;
                }

                TickInfantry(u, order, dt);
            }

            if (WinnerSide < 0)
            {
                if (alive0 == 0 && alive1 > 0)
                {
                    WinnerSide = 1;
                    LastTacticalEvent = $"{DefenderRealm} 击溃敌军主力，赢得野战大捷！";
                }
                else if (alive1 == 0 && alive0 > 0)
                {
                    WinnerSide = 0;
                    LastTacticalEvent = $"{AttackerRealm} 冲垮敌阵，大获全胜！";
                }
            }
        }

        // Dynamic Commander AI (inspired by 0 A.D. Petra & OpenRA tactical bots)
        void TickArtillery(RtsUnit u, RtsArtilleryBatteryFsm bat, RtsTacticalOrder order, float dt)
        {
            bool engaged = HasEnemyWithin(u, 2.35f);
            var enemy = PickSmartTarget(u, order);
            if (enemy == null)
            {
                bat.Tick(dt, false, engaged);
                return;
            }
            u.TargetUnitId = enemy.UnitId;
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);

            bool wasRouting = u.Action == RtsUnitAction.Routing;
            bat.Tick(dt, dist <= u.Range, engaged);
            if (!wasRouting && u.Action == RtsUnitAction.Routing) OnRegimentBroken(u);

            if (bat.JustFiredThisTick)
            {
                TotalCannonSalvos++;
                // Lead slightly ahead of moving formations
                Launch(new RtsProjectile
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
        }

        // A ready file halts to loose a volley. A screening line buys the
        // same opportunity even while the archers are still reloading.
        bool TrySkirmish(RtsUnit u, RtsTacticalOrder order, RtsUnit threat, float dt, float pace)
        {
            if (threat == null || threat.Domain != EeDomain.Land || !Autonomous(u) ||
                order is RtsTacticalOrder.Hold or RtsTacticalOrder.Charge ||
                u.ReloadTimer >= u.ReloadSeconds * .9f) return false;
            float distance = Distance(u, threat);
            if (distance <= 2.05f) return false;
            float x = (u.X - threat.X) / distance, z = (u.Z - threat.Z) / distance;
            foreach (var ally in Units)
            {
                if (ally.Side != u.Side || ally == u || !ally.IsCombatCapable || ally.IsDisrupted ||
                    ally.Arm != RtsArmType.Infantry || ally.Domain != EeDomain.Land) continue;
                float ax = ally.X - threat.X, az = ally.Z - threat.Z;
                float along = ax*x + az*z;
                if (along > .35f && along < distance-.5f && Math.Abs(ax*z-az*x) < 1.45f)
                    return false;
            }

            // Prefer a straight withdrawal. If blocked by the field edge,
            // slide along it on the safer side. Never keep running in place.
            float tx = ClampDomainX(u, u.X+x*3.2f), tz = ClampArenaZ(u.Z+z*3.2f);
            if ((tx-u.X)*x+(tz-u.Z)*z < .55f)
            {
                float best = .5f;
                for (int side=-1; side<=1; side+=2)
                {
                    float sx = ClampDomainX(u,u.X+x-z*side*3f);
                    float sz = ClampArenaZ(u.Z+z+x*side*3f);
                    float gain = (sx-threat.X)*(sx-threat.X)+(sz-threat.Z)*(sz-threat.Z)-distance*distance;
                    if (gain <= best) continue;
                    bool clear = true;
                    foreach (var other in Units)
                        if (other.Side!=u.Side && other.IsCombatCapable && other.Domain==EeDomain.Land &&
                            (sx-other.X)*(sx-other.X)+(sz-other.Z)*(sz-other.Z)<4.5f) { clear=false; break; }
                    if (clear) { best=gain; tx=sx; tz=sz; }
                }
                if (best <= .5f) return false;
            }
            if (u.Action != RtsUnitAction.Skirmishing)
            {
                TotalSkirmishes++;
                LastTacticalEvent = $"{u.Name} 避开近敌，边退边装填";
            }
            u.TargetUnitId = threat.UnitId;
            u.Action = RtsUnitAction.Skirmishing;
            StepMoveSteered(u, tx, tz, u.Speed*pace, dt, .25f);
            u.ReloadTimer = Math.Min(u.ReloadSeconds*.9f, u.ReloadTimer+dt*.7f);
            return true;
        }

        void TickArcher(RtsUnit u, RtsTacticalOrder order, float dt)
        {
            u.ChargeMomentum = 0f;
            if (u.Ammo > 0 && TrySkirmish(u, order, NearestEnemy(u, 5.4f), dt, 1.06f)) return;

            var enemy = PickSmartTarget(u, order);
            if (enemy == null) { u.Action = RtsUnitAction.Idle; return; }
            u.TargetUnitId = enemy.UnitId;
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);

            if (u.Ammo > 0 && !HasEnemyWithin(u, 2.05f) && dist <= u.Range)
            {
                u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                float rate = u.IsDisrupted ? 0.72f : 1.0f;
                u.ReloadTimer += dt * rate;
                u.Action = u.ReloadTimer >= u.ReloadSeconds * 0.82f ? RtsUnitAction.Firing : RtsUnitAction.Reloading;
                if (u.ReloadTimer >= u.ReloadSeconds)
                {
                    u.ReloadTimer = 0f;
                    u.Ammo = Math.Max(0, u.Ammo - 1);
                    TotalArrowVolleys++;
                    Launch(new RtsProjectile
                    {
                        Id = nextProjId++,
                        SourceUnitId = u.UnitId,
                        TargetUnitId = enemy.UnitId,
                        Side = u.Side,
                        Kind = RtsProjectileKind.Arrow,
                        StartX = u.X, StartZ = u.Z,
                        TargetX = enemy.X, TargetZ = enemy.Z,
                        Duration = 0.70f,
                        ArcHeight = 2.15f,
                        Damage = u.Attack * 0.94f,
                        ArmorPiercing = false
                    });
                }
                return;
            }

            // Out of ammo or caught in melee -> engage / defend
            EngageMeleeOrAdvance(u, enemy, order, dt);
        }

        void TickCavalry(RtsUnit u, RtsTacticalOrder order, float dt)
        {
            // 1. Cycle-Charge Pullout (拉出重整准备二次冲锋):
            if (u.CycleOutTimer > 0f)
            {
                float pullX = u.X + (u.Side == 0 ? -4.5f : 4.5f);
                float pullZ = ClampArenaZ(u.Z + u.FlankWaySign * 3.8f);
                u.Action = RtsUnitAction.Flanking;
                u.ChargeMomentum = Math.Min(1f, u.ChargeMomentum + dt * 0.55f);
                StepMoveSteered(u, pullX, pullZ, u.Speed * 1.15f, dt, 0.35f);
                return;
            }

            // 2. Check if there is a Routing enemy regiment to hunt down (追击溃敌) when no artillery threat remains!
            var routingPrey = FindNearestRoutingEnemy(u, 14f);
            var enemy = PickSmartTarget(u, order);
            if (enemy == null && routingPrey != null) enemy = routingPrey;
            else if (routingPrey != null && enemy != null && enemy.Arm == RtsArmType.Infantry && enemy.Action == RtsUnitAction.Bracing)
                enemy = routingPrey;

            if (enemy == null) { u.Action = RtsUnitAction.Idle; return; }
            u.TargetUnitId = enemy.UnitId;
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);

            // 3. Wide Flank Envelopment around the enemy wing before diving onto their rear/artillery/archers!
            float flankZLimit = Era == RtsBattleEra.Classic ? 8.4f : ArenaHalfZ * 0.62f;
            bool wantFlank = (order == RtsTacticalOrder.Flank || (order == RtsTacticalOrder.Advance && enemy.Arm != RtsArmType.Cavalry))
                && dist > 5.8f && Math.Abs(u.Z) < flankZLimit && (u.Side == 0 ? u.X < enemy.X - 2.0f : u.X > enemy.X + 2.0f);
            if (wantFlank && u.Action != RtsUnitAction.Melee && enemy.Action != RtsUnitAction.Routing)
            {
                float wingZ = u.FlankWaySign * (Era == RtsBattleEra.Classic ? 9.8f : ArenaHalfZ * 0.72f);
                float swingX = u.Side == 0 ? Math.Min(enemy.X + 3.2f, u.X + 7.5f) : Math.Max(enemy.X - 3.2f, u.X - 7.5f);
                u.Action = RtsUnitAction.Flanking;
                u.ChargeMomentum = Math.Min(1f, u.ChargeMomentum + dt * 0.50f);
                StepMoveSteered(u, swingX, wingZ, u.Speed * 1.18f, dt, 0.5f);
                return;
            }

            // 4. Pursuit or Full-Speed Shock Charge!
            if (dist > 1.95f)
            {
                u.MeleeElapsed = 0f;
                u.Action = enemy.Action == RtsUnitAction.Routing ? RtsUnitAction.Pursuing : RtsUnitAction.Charging;
                u.ChargeMomentum = Math.Min(1f, u.ChargeMomentum + dt * 0.65f);
                float spd = u.Speed * (1.16f + 0.14f * u.ChargeMomentum);
                StepMoveSteered(u, enemy.X, enemy.Z, spd, dt, 1.55f);
                return;
            }

            // 5. Impact & Melee — unleash devastating Cavalry Shock Charge if momentum is charged!
            u.Action = enemy.Action == RtsUnitAction.Routing ? RtsUnitAction.Pursuing : RtsUnitAction.Melee;
            u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
            u.MeleeElapsed += dt;

            if (u.ChargeMomentum >= 0.42f)
            {
                // SHOCK CHARGE IMPACT! (Mass * Velocity impulse -> shatters enemy formation cohesion!)
                float mom = u.ChargeMomentum;
                u.ChargeMomentum = 0f;
                EvaluateFlankArc(u, enemy, out bool flank, out bool rear);
                bool allAroundAntiCav = enemy.Formation == RtsFormation.Square || enemy.Formation == RtsFormation.Tercio;
                bool braced = allAroundAntiCav || ((enemy.Action == RtsUnitAction.Bracing || enemy.HasPalisade) && !flank && !rear);

                float shockDmg = u.Attack * (braced ? 0.65f : (1.55f + 0.45f * mom));
                float cohesionHit = braced ? 8f : (28f + 16f * mom);
                float moraleShock = braced ? 3f : (13f + 8f * mom);
                bool wasRouting = enemy.Action == RtsUnitAction.Routing;
                Strike(u,enemy,shockDmg, !allAroundAntiCav && flank, armorPiercing: false,
                    cohesionShock: cohesionHit, extraMoraleShock: moraleShock, rearAttack: !allAroundAntiCav && rear,
                    shockDirX: u.FacingX, shockDirZ: u.FacingZ, charge:true);

                // Physical knockback push along charge vector!
                if (!braced && enemy.IsAlive)
                {
                    enemy.X = ClampDomainX(enemy, enemy.X + u.FacingX * (0.65f + 0.45f * mom));
                    enemy.Z = ClampArenaZ(enemy.Z + u.FacingZ * (0.65f + 0.45f * mom));
                }

                TotalCharges++;
                TotalMeleeHits++;
                if (!allAroundAntiCav && (flank || rear)) TotalFlankHits++;


                if (braced)
                {
                    // Braced Hollow Square / Tercio Pike core / Bamboo Palisade devastates charging cavalry!
                    float counterMul = enemy.Formation == RtsFormation.Square ? 1.85f
                        : enemy.Formation == RtsFormation.Tercio ? 1.65f : 1.45f;
                    Strike(enemy,u,enemy.Attack * counterMul, false, false, cohesionShock: 22f, extraMoraleShock: 11f);
                    string braceText = enemy.Formation == RtsFormation.Square ? "空心防骑方阵"
                        : enemy.Formation == RtsFormation.Tercio ? (enemy.IsOriental ? "车营长枪方阵" : "西班牙长枪大方阵")
                        : enemy.HasPalisade ? "竹束木栅拒马" : "圆阵拒骑";
                    LastTacticalEvent = $"{enemy.Name} 凭【{braceText}】枪刺如林，狠狠撞碎 {u.Name} 的冲锋！";
                }
                else
                {
                    if (!wasRouting && enemy.Action == RtsUnitAction.Routing) OnRegimentBroken(enemy);
                    else if (enemy.IsDisrupted && enemy.SoldiersAlive > 4)
                    {
                        SpawnDesertersFrom(enemy, rear ? 3 : 2, $"{u.Name} {(rear ? "背袭" : flank ? "侧翼" : "强力")}冲阵！{enemy.Name} 阵型冲乱，出现逃兵！");
                        enemy.DesertionCooldown = 1.6f;
                    }
                    else
                    {
                        LastTacticalEvent = $"{u.Name} {(rear ? "抄后" : flank ? "侧翼" : "铁骑")}冲锋撞入 {enemy.Name}！";
                    }
                }
                u.AttackCooldown = 0.90f;
                return;
            }

            // Standard cavalry melee exchange
            if (u.AttackCooldown <= 0f)
            {
                u.AttackCooldown = 0.95f * (u.IsDisrupted ? 1.25f : 1f);
                EvaluateFlankArc(u, enemy, out bool flank, out bool rear);
                bool wasRouting = enemy.Action == RtsUnitAction.Routing;
                Strike(u,enemy,u.Attack * (enemy.Action == RtsUnitAction.Routing ? 1.45f : 1.05f),
                    flank || enemy.Action == RtsUnitAction.Routing, false,
                    cohesionShock: 7f, extraMoraleShock: 3f, rearAttack: rear,
                    shockDirX: u.FacingX, shockDirZ: u.FacingZ);
                TotalMeleeHits++;
                if (flank || rear) TotalFlankHits++;
                if (!wasRouting && enemy.Action == RtsUnitAction.Routing) OnRegimentBroken(enemy);

            }

            // Smart Cycle-Charge: after 3.4s bogged down against intact infantry, pull out to charge again!
            if (order != RtsTacticalOrder.Hold && u.MeleeElapsed >= 3.4f && enemy.Arm == RtsArmType.Infantry && enemy.IsCombatCapable && u.HpRatio > 0.35f)
            {
                u.MeleeElapsed = 0f;
                u.CycleOutTimer = 1.9f;
                LastTacticalEvent = $"{u.Name} 拉出战团重整马队，准备二次侧击！";
            }
        }

        void TickInfantry(RtsUnit u, RtsTacticalOrder order, float dt)
        {
            // 1. Smart Anti-Cavalry Square Bracing (圆阵拒骑):
            // If an enemy cavalry unit is charging within 6.2m in front and we aren't locked in melee, brace!
            var cavThreat = FindChargingEnemyCavalry(u, 6.2f);
            bool inMeleeNow = HasEnemyWithin(u, 2.0f);
            if (cavThreat != null && !inMeleeNow && u.Cohesion >= 50f && order != RtsTacticalOrder.Charge)
            {
                u.Formation = RtsFormation.Square;
                u.Action = RtsUnitAction.Bracing;
                u.ChargeMomentum = 0f;
                u.TargetUnitId = cavThreat.UnitId;
                float cdx = cavThreat.X - u.X, cdz = cavThreat.Z - u.Z;
                u.FacingX = cdx; u.FacingZ = cdz; Normalize(ref u.FacingX, ref u.FacingZ);
                return;
            }
            if (u.Formation == RtsFormation.Square && (cavThreat == null || u.Cohesion < 50f))
                u.Formation = RtsFormation.Line;

            // 2. Backline Interception (护翼截骑): protect friendly archers/artillery from flanking cavalry!
            RtsUnit enemy = null;
            if (!inMeleeNow && u.BattleDuty==BattleDuty.Intercept && Autonomous(u))
            {
                var raider = FindUnit(u.PriorityTarget);
                if (raider != null && raider.IsCombatCapable && Distance(u, raider) < 9.5f) enemy = raider;
            }
            enemy ??= PickSmartTarget(u, order);
            if (enemy == null) { u.Action = RtsUnitAction.Idle; return; }
            u.TargetUnitId = enemy.UnitId;

            if (order == RtsTacticalOrder.Hold && Distance(u, enemy) > u.Range + 2.4f)
            {
                u.Action = RtsUnitAction.Idle;
                float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
                u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                return;
            }

            EngageMeleeOrAdvance(u, enemy, order, dt);
        }

        void EngageMeleeOrAdvance(RtsUnit u, RtsUnit enemy, RtsTacticalOrder order, float dt)
        {
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist > 1.85f)
            {
                bool charging = order == RtsTacticalOrder.Charge || dist < 4.8f;
                u.Action = charging ? RtsUnitAction.Charging : RtsUnitAction.Marching;
                u.ChargeMomentum = charging ? Math.Min(0.6f, u.ChargeMomentum + dt * 0.35f) : 0f;
                float speedMul = (charging ? 1.14f : 0.94f) * (u.IsDisrupted ? 0.82f : 1f);
                StepMoveSteered(u, enemy.X, enemy.Z, u.Speed * speedMul, dt, 1.55f);
            }
            else
            {
                u.Action = u.IsDisrupted ? RtsUnitAction.Disrupted : RtsUnitAction.Melee;
                // Only turn toward enemy if not pinned from another direction by frontal melee
                if (CountEnemiesWithin(u, 2.3f) <= 1)
                {
                    u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                }
                if (u.AttackCooldown <= 0f)
                {
                    u.AttackCooldown = 1.12f * (u.IsDisrupted ? 1.28f : 1f);
                    EvaluateFlankArc(u, enemy, out bool flank, out bool rear);
                    float chargeBonus = 1f + u.ChargeMomentum * 0.35f;
                    float antiCav = (u.Arm == RtsArmType.Infantry && enemy.Arm == RtsArmType.Cavalry) ? 1.28f : 1f;
                    u.ChargeMomentum = 0f;

                    bool wasRouting = enemy.Action == RtsUnitAction.Routing;
                    Strike(u,enemy,u.Attack * chargeBonus * antiCav, flank, false,
                        cohesionShock: rear ? 14f : (flank ? 9f : 3.5f),
                        extraMoraleShock: rear ? 6f : (flank ? 3f : 0f),
                        rearAttack: rear, shockDirX: dx / Math.Max(0.01f, dist), shockDirZ: dz / Math.Max(0.01f, dist));
                    TotalMeleeHits++;
                    if (flank || rear) TotalFlankHits++;
                    if (!wasRouting && enemy.Action == RtsUnitAction.Routing) OnRegimentBroken(enemy);

                }
            }
        }

        // True 3-Arc Facing Check (Frontal +-70 deg, Flank 70..115 deg, Rear >115 deg)
        static void EvaluateFlankArc(RtsUnit attacker, RtsUnit defender, out bool flank, out bool rear)
        {
            float tx = attacker.X - defender.X, tz = attacker.Z - defender.Z;
            Normalize(ref tx, ref tz);
            float dot = defender.FacingX * tx + defender.FacingZ * tz;
            rear = dot < -0.42f;
            flank = !rear && dot < 0.34f;
        }

        void OnRegimentBroken(RtsUnit broken)
        {
            TotalRouts++;
            Emit(BattleContactKind.Rout,broken,null,broken.X,broken.Z);
            SpawnDesertersFrom(broken, 3, $"{broken.Name} 士气崩盘，阵型溃散，大量逃兵四散奔逃！");

            // Panic Contagion (连锁动摇): nearby allies witnessing a rout take morale & cohesion shock!
            for (int i = 0; i < Units.Count; i++)
            {
                var ally = Units[i];
                if (ally == broken || !ally.IsCombatCapable || ally.Side != broken.Side) continue;
                float d = Distance(broken, ally);
                if (d <= 9.5f)
                {
                    float weight = 1f - d / 11f;
                    ally.Cohesion = Math.Max(0f, ally.Cohesion - 9f * weight);
                    ally.ModifyMorale(-14f * weight);
                }
            }
        }

        void SpawnDesertersFrom(RtsUnit u, int count, string eventNote)
        {
            if (u.Domain != EeDomain.Land)
            {
                if (!string.IsNullOrEmpty(eventNote)) LastTacticalEvent = eventNote;
                return;
            }
            int lost = u.ApplyDesertion(count);
            if (lost <= 0) return;

            TotalDeserters += lost;
            if (u.Side == 0) Side0Deserters += lost; else Side1Deserters += lost;
            if (!string.IsNullOrEmpty(eventNote)) LastTacticalEvent = eventNote;

            float backX = u.Side == 0 ? -1f : 1f;
            for (int k = 0; k < lost && Deserters.Count < 48; k++)
            {
                float ang = (NextRand() - 0.5f) * 1.35f;
                float ca = (float)Math.Cos(ang), sa = (float)Math.Sin(ang);
                float fx = backX * ca - 0f * sa;
                float fz = backX * sa + (NextRand() - 0.5f) * 0.7f;
                Normalize(ref fx, ref fz);
                float spd = (u.Arm == RtsArmType.Cavalry ? 4.8f : 3.6f) * (0.92f + NextRand() * 0.28f);
                Deserters.Add(new RtsDeserter
                {
                    Id = nextDeserterId++,
                    SourceUnitId = u.UnitId,
                    Side = u.Side,
                    AppearanceSeed = u.UnitId * 313 + nextDeserterId * 71,
                    CultureFamily = u.CultureFamily,
                    TeamRgb = u.TeamRgb,
                    Arm = u.Arm == RtsArmType.Artillery ? RtsArmType.Infantry : u.Arm,
                    X = u.X + (NextRand() - 0.5f) * 2.1f,
                    Z = u.Z + (NextRand() - 0.5f) * 2.1f,
                    VelX = fx * spd,
                    VelZ = fz * spd,
                    FacingX = fx,
                    FacingZ = fz,
                    Age = 0f,
                    MaxAge = 14f
                });
            }
        }

        void TickDeserters(float dt)
        {
            for (int i = Deserters.Count - 1; i >= 0; i--)
            {
                var d = Deserters[i];
                d.Age += dt;
                float backX = d.Side == 0 ? -1f : 1f;
                float steerX = backX * 1.15f;
                float steerZ = (d.Z >= 0f ? 0.18f : -0.18f);

                // Steer frantically away from any nearby enemy regiment
                for (int uIdx = 0; uIdx < Units.Count; uIdx++)
                {
                    var e = Units[uIdx];
                    if (!e.IsAlive || e.Side == d.Side) continue;
                    float ex = d.X - e.X, ez = d.Z - e.Z;
                    float dist2 = ex * ex + ez * ez;
                    if (dist2 < 36f && dist2 > 0.01f)
                    {
                        float inv = 1f / (float)Math.Sqrt(dist2);
                        steerX += ex * inv * 1.4f;
                        steerZ += ez * inv * 1.4f;
                    }
                }
                Normalize(ref steerX, ref steerZ);
                float spd = (float)Math.Sqrt(d.VelX * d.VelX + d.VelZ * d.VelZ);
                if (spd < 2.8f) spd = 3.6f;
                d.FacingX = steerX; d.FacingZ = steerZ;
                d.VelX = steerX * spd; d.VelZ = steerZ * spd;
                d.X += d.VelX * dt;
                d.Z += d.VelZ * dt;

                if (Math.Abs(d.X) > ArenaHalfX + 4f || Math.Abs(d.Z) > ArenaHalfZ + 8f || d.Age >= d.MaxAge)
                {
                    d.Escaped = true;
                    Deserters.RemoveAt(i);
                }
            }
        }

        void ApplyProjectileImpact(RtsProjectile p)
        {
            if (Era != RtsBattleEra.Classic || p.BouncesRemaining > 0 ||
                p.Kind is RtsProjectileKind.MusketBall or RtsProjectileKind.HandgonneShot
                    or RtsProjectileKind.PistolShot or RtsProjectileKind.CanisterShot
                    or RtsProjectileKind.ExplosiveShell)
            {
                ApplyEnhancedProjectileImpact(p);
                return;
            }

            RtsUnit shooter = FindUnit(p.SourceUnitId);
            bool heavyBlast = p.Kind is RtsProjectileKind.Cannonball or RtsProjectileKind.ArtilleryShell
                or RtsProjectileKind.Torpedo or RtsProjectileKind.AirBomb or RtsProjectileKind.GuidedMissile;
            float splash = p.Kind switch
            {
                RtsProjectileKind.AirBomb => 3.35f,
                RtsProjectileKind.ArtilleryShell => 2.95f,
                RtsProjectileKind.Cannonball => 2.65f,
                RtsProjectileKind.Torpedo => 2.55f,
                RtsProjectileKind.GuidedMissile => 2.35f,
                _ => 1.65f
            };
            float dirX = p.TargetX - p.StartX, dirZ = p.TargetZ - p.StartZ;
            Normalize(ref dirX, ref dirZ);

            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.IsAlive || u.Side == p.Side) continue;
                // Surface splash does not hit high-altitude aircraft unless targeted directly by AA/Fighter!
                if (u.Domain == EeDomain.Air && p.TargetUnitId != u.UnitId) continue;
                float dx = u.X - p.TargetX, dz = u.Z - p.TargetZ;
                if (dx * dx + dz * dz <= splash * splash)
                {
                    float counterMul = (shooter?.EeSpec != null && u.EeSpec != null)
                        ? EeUnitCatalog.CounterMultiplier(shooter.EeSpec, u.EeSpec)
                        : 1f;
                    if (counterMul <= 0f) continue;

                    bool wasRouting = u.Action == RtsUnitAction.Routing;
                    float cohHit = heavyBlast ? 22f : 5.5f;
                    float morHit = heavyBlast ? 12f : 2.5f;
                    int before=u.SoldiersAlive;
                    u.ApplyDamage(p.Damage * counterMul, false, p.ArmorPiercing,
                        cohesionShock: cohHit, extraMoraleShock: morHit, rearAttack: false,
                        shockDirX: dirX, shockDirZ: dirZ);
                    PayMissileLoss(shooter,u,p,before);

                    if (!wasRouting && u.Action == RtsUnitAction.Routing)
                    {
                        OnRegimentBroken(u);
                    }
                    else if (heavyBlast && u.Domain == EeDomain.Land && u.IsDisrupted && u.DesertionCooldown <= 0f && u.SoldiersAlive > 4)
                    {
                        SpawnDesertersFrom(u, 1, $"重火力轰散 {u.Name} 阵型，士兵动摇溃逃！");
                        u.DesertionCooldown = 2.0f;
                    }
                }
            }
        }

        public RtsUnit FindUnit(int id)
        {
            for (int i = 0; i < Units.Count; i++) if (Units[i].UnitId == id) return Units[i];
            return null;
        }

        static float Distance(RtsUnit a, RtsUnit b)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        int CountEnemiesWithin(RtsUnit u, float radius)
        {
            float r2 = radius * radius;
            int n = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side) continue;
                float dx = e.X - u.X, dz = e.Z - u.Z;
                if (dx * dx + dz * dz <= r2) n++;
            }
            return n;
        }

        bool HasEnemyWithin(RtsUnit u, float radius) => CountEnemiesWithin(u, radius) > 0;

        bool HasIntactAllyWithin(RtsUnit u, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < Units.Count; i++)
            {
                var a = Units[i];
                if (a == u || !a.IsCombatCapable || a.Side != u.Side || a.Morale < 50f) continue;
                float dx = a.X - u.X, dz = a.Z - u.Z;
                if (dx * dx + dz * dz <= r2) return true;
            }
            return false;
        }

        RtsUnit NearestEnemy(RtsUnit u, float maxRange)
        {
            RtsUnit best = null;
            float bestD2 = maxRange * maxRange;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side) continue;
                float dx = e.X - u.X, dz = e.Z - u.Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD2) { bestD2 = d2; best = e; }
            }
            return best;
        }

        RtsUnit FindChargingEnemyCavalry(RtsUnit u, float maxRange, bool includePistols=false)
        {
            RtsUnit best = null;
            float bestD2 = maxRange * maxRange;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side || e.Arm != RtsArmType.Cavalry) continue;
                if (!e.Mounted || e.CycleOutTimer>0 || e.Action is not (RtsUnitAction.Charging or RtsUnitAction.Flanking)
                    && !(includePistols && e.Action==RtsUnitAction.CaracoleAdvance)) continue;
                float dx = u.X - e.X, dz = u.Z - e.Z;
                float d2 = dx * dx + dz * dz;
                // Project the horse's actual heading onto the defended frontage.
                // A crossing wing or a departing squadron should not pin the line.
                if (d2>=bestD2 || dx*e.FacingX+dz*e.FacingZ<=0) continue;
                if (Math.Abs(dx*e.FacingZ-dz*e.FacingX) > 2.15f && e.TargetUnitId!=u.UnitId) continue;
                bestD2 = d2;
                best = e;
            }
            return best;
        }

        RtsUnit FindNearestRoutingEnemy(RtsUnit u, float maxRange)
        {
            RtsUnit best = null;
            float bestD2 = maxRange * maxRange;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsAlive || e.Side == u.Side || e.Action != RtsUnitAction.Routing) continue;
                float dx = e.X - u.X, dz = e.Z - u.Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD2) { bestD2 = d2; best = e; }
            }
            return best;
        }

        // Threat & Counter Utility Scoring (inspired by 0 A.D. / OpenRA target evaluation)
        RtsUnit PickSmartTarget(RtsUnit u, RtsTacticalOrder order)
        {
            var ordered=ManualTarget(u);
            if (ordered!=null) return ordered;
            RtsUnit best = null;
            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side) continue;
                float dx = e.X - u.X, dz = e.Z - u.Z;
                float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                float score = dist;

                if (order == RtsTacticalOrder.FocusArtillery && e.Arm == RtsArmType.Artillery) score *= 0.36f;

                switch (u.Arm)
                {
                    case RtsArmType.Cavalry:
                        if (e.Arm == RtsArmType.Artillery) score *= 0.42f;
                        else if (e.Arm == RtsArmType.Archer) score *= 0.56f;
                        else if (e.Action == RtsUnitAction.Bracing) score *= 1.85f; // Avoid charging braced anti-cav squares!
                        else if (e.IsDisrupted || e.IsWavering) score *= 0.68f;      // Exploit disordered/wavering units!
                        break;
                    case RtsArmType.Archer:
                        if (e.IsWavering || e.IsDisrupted) score *= 0.68f;           // Focus-fire wavering units to trigger rout!
                        if (e.Arm == RtsArmType.Archer) score *= 0.80f;
                        else if (e.Arm == RtsArmType.Cavalry && dist < 9f) score *= 0.72f;
                        break;
                    case RtsArmType.Artillery:
                        // Shell dense, high-cohesion infantry formations to shatter their line!
                        if (e.Arm == RtsArmType.Infantry) score *= (0.62f + 0.25f * (1f - e.CohesionRatio));
                        else if (e.Arm == RtsArmType.Archer) score *= 0.82f;
                        break;
                    default: // Infantry
                        if (e.Arm == RtsArmType.Cavalry && dist < 5.5f) score *= 0.72f;
                        if (e.IsDisrupted) score *= 0.82f;
                        break;
                }
                score*=Priority(u,e,dist);
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        // Reynolds-style steering with friendly unit separation so phalanxes spread naturally instead of stacking!
        void StepMoveSteered(RtsUnit u, float tx, float tz, float speed, float dt, float stopDist)
        {
            float dx = tx - u.X, dz = tz - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist <= stopDist || u.Action!=RtsUnitAction.Routing &&
                (u.OrderOverride==RtsTacticalOrder.Hold || u.HasObjective && Autonomous(u) &&
                    u.Mission is FieldTask.Brace or FieldTask.Reserve && !HasEnemyWithin(u,2.12f))) return;
            float dirX = dx / dist, dirZ = dz / dist;

            // Gentle separation from nearby allied regiments (prevents blobbing)
            float sepX = 0f, sepZ = 0f;
            const float minSep = 2.65f;
            for (int i = 0; i < Units.Count; i++)
            {
                var other = Units[i];
                if (other == u || !other.IsAlive || other.Side != u.Side || other.Domain != u.Domain) continue;
                float ox = u.X - other.X, oz = u.Z - other.Z;
                float d2 = ox * ox + oz * oz;
                if (d2 < minSep * minSep && d2 > 0.0004f)
                {
                    float d = (float)Math.Sqrt(d2);
                    float push = (minSep - d) / minSep;
                    sepX += (ox / d) * push * 0.9f;
                    sepZ += (oz / d) * push * 0.9f;
                }
            }
            float vx = dirX + sepX, vz = dirZ + sepZ;
            Normalize(ref vx, ref vz);
            u.FacingX = vx; u.FacingZ = vz;
            float step = Math.Min(dist - stopDist, speed * dt * (.77f+.23f*u.Endurance));
            u.X = ClampDomainX(u, u.X + vx * step);
            u.Z = ClampArenaZ(u.Z + vz * step);
        }

        float ClampArenaX(float x) => x < -ArenaHalfX ? -ArenaHalfX : (x > ArenaHalfX ? ArenaHalfX : x);
        float ClampArenaZ(float z) => z < -ArenaHalfZ ? -ArenaHalfZ : (z > ArenaHalfZ ? ArenaHalfZ : z);

        static void Normalize(ref float x, ref float z)
        {
            float len = (float)Math.Sqrt(x * x + z * z);
            if (len > 0.0001f) { x /= len; z /= len; } else { x = 1f; z = 0f; }
        }
    }
}
