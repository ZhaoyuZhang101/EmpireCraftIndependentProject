using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public enum EeDomain : byte
    {
        Land = 0,
        Sea = 1,
        Air = 2
    }

    public enum EeBattleTheater : byte
    {
        Land = 0,       // 纯陆战 (Land Army vs Land Army)
        Naval = 1,      // 纯海战 (Sea Fleet vs Sea Fleet)
        Littoral = 2    // 陆地 vs 海面联合作战 (Shore Army/Battery vs Sea Fleet & Amphibious Assault)
    }

    public enum EeMilitaryBuildingKind : byte
    {
        Barracks = 0,       // 兵营 (近战/主战步兵线)
        ArcheryRange = 1,   // 靶场/特武营 (弓弩/重机枪/反坦防空线)
        StableFactory = 2,  // 马厩/装甲厂 (战车/铁骑/装甲车/主战坦克线)
        SiegeFoundry = 3,   // 攻城坊/火炮局 (冲车/回回炮/红夷大炮/榴弹炮/火箭炮线)
        NavalDockyard = 4,  // 水师船坞/军港 (护卫驱逐舰 + 主力岸轰战列舰 + 火攻船/潜艇/航母线)
        Airbase = 5         // 军用机场 (战斗机/轰炸机/武装直升机线)
    }

    public enum EeUnitLine : byte
    {
        MeleeInfantry = 0,      // 主战步兵线
        RangedAntiArmor = 1,    // 远程/反装防空支援线
        CavalryArmor = 2,       // 骑兵与装甲突击线
        SiegeArtillery = 3,     // 攻城与远程火炮线
        NavalEscort = 4,        // 护卫/反潜防空驱逐舰线
        NavalCapital = 5,       // 主力战列/跨海岸轰舰线
        NavalStrike = 6,        // 奇袭火攻/潜艇/航母线
        AirFighter = 7,         // 制空战斗机线
        AirStrike = 8           // 对地对海轰炸/武直线
    }

    public enum EeVisualArchetype : byte
    {
        PrimitiveInfantry = 0,
        SpearShieldInfantry = 1,
        HeavyPikeInfantry = 2,
        MusketLineInfantry = 3,
        ModernRifleInfantry = 4,
        CyberMechInfantry = 5,

        BowCrossbowRanged = 6,
        GunpowderSkirmisher = 7,
        HeavyWeaponSquad = 8,
        MissileSamSquad = 9,

        WarChariot = 10,
        CavalryHorse = 11,
        ArmoredCarApc = 12,
        MainBattleTank = 13,
        HoverWarMech = 14,

        WoodenCatapult = 15,
        BronzeCannon = 16,
        HowitzerGun = 17,
        RocketArtillery = 18,

        OarGalley = 19,
        TowerWarship = 20,
        SailFrigate = 21,
        SailGalleon = 22,
        SteamIronclad = 23,
        DreadnoughtBattleship = 24,
        ModernDestroyer = 25,
        SubmarineBoat = 26,
        AircraftCarrier = 27,

        BiplanePropFighter = 28,
        JetStealthFighter = 29,
        BomberAircraft = 30,
        AttackHelicopter = 31
    }

    public enum EeWeaponTrajectory : byte
    {
        Melee = 0,
        ArrowBolt = 1,
        BulletVolley = 2,
        Cannonball = 3,
        ArtilleryShell = 4,
        Torpedo = 5,
        GuidedMissile = 6,
        AirBomb = 7,
        LaserPulse = 8
    }

    public enum EeUnitId : byte
    {
        // Line 0: Melee / Mainline Infantry (Barracks)
        Clubman = 0,
        CopperAxeman = 1,
        BronzeSpearman = 2,
        IronSwordsman = 3,
        SteelPikeman = 4,
        MatchlockPike = 5,
        LineMusketeer = 6,
        BoltRifleman = 7,
        ModernAssault = 8,
        NanoSentinel = 9,

        // Line 1: Ranged / Anti-Armor & Anti-Air Support (ArcheryRange)
        StoneSlinger = 10,
        SimpleBowman = 11,
        CompositeArcher = 12,
        HeavyCrossbow = 13,
        HandCannoneer = 14,
        HeavyMachineGun = 15,
        AtgmSamSquad = 16,
        PulseLaserSquad = 17,

        // Line 2: Cavalry & Mechanized Armor (StableFactory)
        BronzeChariot = 18,
        LightHorseman = 19,
        HeavyCataphract = 20,
        CuirassierDragoon = 21,
        ArmoredCar = 22,
        BattleTank = 23,
        ModernMbt = 24,
        HoverWarMech = 25,

        // Line 3: Siege & Artillery (SiegeFoundry)
        BatteringRam = 26,
        TorsionCatapult = 27,
        CounterweightTrebuchet = 28,
        HongyiBombard = 29,
        RifledFieldGun = 30,
        HeavyHowitzer = 31,
        RocketArtillery = 32,

        // Line 4: Naval Escort / Anti-Sub & Anti-Air (NavalDockyard)
        WarRaft = 33,
        RamGalley = 34,
        SailingFrigate = 35,
        IroncladCruiser = 36,
        FleetDestroyer = 37,
        AegisDestroyer = 38,

        // Line 5: Naval Capital / Shore Bombardment (NavalDockyard)
        TowerTrireme = 39,
        GalleonManOWar = 40,
        DreadnoughtBattleship = 41,
        MissileBattlecruiser = 42,
        RailgunDreadnought = 43,

        // Line 6: Naval Strike — Fire Ship / Submarine / Carrier (NavalDockyard)
        FireShip = 44,
        AttackSubmarine = 45,
        AircraftCarrier = 46,

        // Line 7: Air Superiority Fighters (Airbase)
        BiplaneFighter = 47,
        PropFighter = 48,
        JetFighter = 49,
        StealthStrikeCraft = 50,

        // Line 8: Air Ground/Naval Strike (Airbase)
        TacticalBomber = 51,
        AttackHelicopter = 52,

        // Pre-Bronze Scout Outrider (Line 2 Epoch 1 starter)
        ScoutOutrider = 53
    }

    public sealed class EeUnitSpec
    {
        public readonly EeUnitId Id;
        public readonly EeUnitLine Line;
        public readonly EeMilitaryBuildingKind Building;
        public readonly EeDomain Domain;
        public readonly int EpochTier; // 1..11 matching TechTree.json eras
        public readonly string RequiredTech; // "" = available at Epoch 1
        public readonly string Name;
        public readonly string ShortTag;
        public readonly string CounterSummary;
        public readonly EeVisualArchetype Archetype;
        public readonly EeWeaponTrajectory Trajectory;

        public readonly float BaseHp;
        public readonly float BaseAttack;
        public readonly float BaseDefense;
        public readonly float BaseArmor;
        public readonly float Speed;
        public readonly float Range;
        public readonly float ReloadSeconds;

        public readonly bool CanHitLand;
        public readonly bool CanHitSea;
        public readonly bool CanHitAir;
        public readonly bool AntiCavalryArmor;
        public readonly bool ShoreBombard;

        public EeUnitSpec(
            EeUnitId id, EeUnitLine line, EeMilitaryBuildingKind building, EeDomain domain,
            int epochTier, string requiredTech, string name, string shortTag, string counterSummary,
            EeVisualArchetype archetype, EeWeaponTrajectory trajectory,
            float hp, float atk, float def, float armor, float speed, float range, float reload,
            bool hitLand, bool hitSea, bool hitAir, bool antiCavArmor = false, bool shoreBombard = false)
        {
            Id = id; Line = line; Building = building; Domain = domain;
            EpochTier = epochTier; RequiredTech = requiredTech ?? "";
            Name = name; ShortTag = shortTag; CounterSummary = counterSummary;
            Archetype = archetype; Trajectory = trajectory;
            BaseHp = hp; BaseAttack = atk; BaseDefense = def; BaseArmor = armor;
            Speed = speed; Range = range; ReloadSeconds = reload;
            CanHitLand = hitLand; CanHitSea = hitSea; CanHitAir = hitAir;
            AntiCavalryArmor = antiCavArmor; ShoreBombard = shoreBombard;
        }
    }

    public readonly struct EeEpochRefitBonus
    {
        public readonly int MetallurgyLevel;
        public readonly int DoctrineLevel;
        public readonly float AttackMul;
        public readonly float ArmorMul;
        public readonly float RangeMul;

        public EeEpochRefitBonus(int met, int doc, float atk, float arm, float rng)
        {
            MetallurgyLevel = met;
            DoctrineLevel = doc;
            AttackMul = atk;
            ArmorMul = arm;
            RangeMul = rng;
        }
    }

    /// <summary>
    /// Clean-room Empire Earth-inspired 11-Epoch All-Arms Unit Progression & Counter Matrix:
    /// Covers Land (Infantry, Ranged/AT-SAM, Cavalry/Tanks, Siege/Artillery), Sea (Escort Destroyers,
    /// Shore-Bombardment Battleships, FireShip/Submarine/Carrier), and Air (Fighters & Bombers/Gunships).
    /// </summary>
    public static class EeUnitCatalog
    {
        static readonly EeUnitSpec[] AllSpecs;
        static readonly Dictionary<EeUnitLine, List<EeUnitSpec>> ByLine = new Dictionary<EeUnitLine, List<EeUnitSpec>>();

        public static IReadOnlyList<EeUnitSpec> All => AllSpecs;

        static EeUnitCatalog()
        {
            var list = new List<EeUnitSpec>
            {
                // === Line 0: Melee / Mainline Infantry (Barracks) ===
                new EeUnitSpec(EeUnitId.Clubman, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    1, "", "石棒勇士", "步", "基础近战 · 被弓投压制",
                    EeVisualArchetype.PrimitiveInfantry, EeWeaponTrajectory.Melee,
                    340f, 18f, 16f, 10f, 2.45f, 1.60f, 1.12f, true, false, false),
                new EeUnitSpec(EeUnitId.CopperAxeman, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    2, "copper_smelting", "铜斧盾兵", "步", "持盾步战 · 抗远射提升",
                    EeVisualArchetype.SpearShieldInfantry, EeWeaponTrajectory.Melee,
                    280f, 18f, 14f, 8f, 2.55f, 1.60f, 1.10f, true, false, false),
                new EeUnitSpec(EeUnitId.BronzeSpearman, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    3, "bronze_casting", "青铜戈矛兵", "矛", "克制战车与轻骑",
                    EeVisualArchetype.SpearShieldInfantry, EeWeaponTrajectory.Melee,
                    320f, 22f, 17f, 11f, 2.50f, 1.75f, 1.08f, true, false, false, antiCavArmor: true),
                new EeUnitSpec(EeUnitId.IronSwordsman, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    4, "ironworking", "铁剑重步兵", "步", "正面肉搏主力 · 克长矛散兵",
                    EeVisualArchetype.SpearShieldInfantry, EeWeaponTrajectory.Melee,
                    375f, 28f, 21f, 15f, 2.50f, 1.65f, 1.02f, true, false, false),
                new EeUnitSpec(EeUnitId.SteelPikeman, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    5, "steelmaking", "重甲长枪方阵", "枪", "强克重装铁骑 · 惧劲弩火炮",
                    EeVisualArchetype.HeavyPikeInfantry, EeWeaponTrajectory.Melee,
                    430f, 33f, 25f, 19f, 2.38f, 1.95f, 1.00f, true, false, false, antiCavArmor: true),
                new EeUnitSpec(EeUnitId.MatchlockPike, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    6, "matchlock", "火绳枪长戟营", "铳", "远近兼备 · 齐射拒骑并重",
                    EeVisualArchetype.MusketLineInfantry, EeWeaponTrajectory.BulletVolley,
                    470f, 40f, 24f, 18f, 2.45f, 9.2f, 2.35f, true, true, false, antiCavArmor: true),
                new EeUnitSpec(EeUnitId.LineMusketeer, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    7, "rifling", "燧发线列步兵", "枪", "密集排枪齐射 · 压制冷兵冲锋",
                    EeVisualArchetype.MusketLineInfantry, EeWeaponTrajectory.BulletVolley,
                    520f, 48f, 27f, 20f, 2.55f, 11.8f, 1.95f, true, true, false),
                new EeUnitSpec(EeUnitId.BoltRifleman, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    8, "automatic_weapons", "战壕冲锋步兵", "步", "散兵自动火力 · 兼顾对海对空轻射",
                    EeVisualArchetype.ModernRifleInfantry, EeWeaponTrajectory.BulletVolley,
                    585f, 58f, 31f, 23f, 2.72f, 13.5f, 1.35f, true, true, true),
                new EeUnitSpec(EeUnitId.ModernAssault, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    9, "assault_rifles", "现代突击步兵", "步", "全天候合成步兵 · 压制软目标",
                    EeVisualArchetype.ModernRifleInfantry, EeWeaponTrajectory.BulletVolley,
                    660f, 70f, 36f, 28f, 2.90f, 14.8f, 1.05f, true, true, true),
                new EeUnitSpec(EeUnitId.NanoSentinel, EeUnitLine.MeleeInfantry, EeMilitaryBuildingKind.Barracks, EeDomain.Land,
                    11, "energy_weapons", "纳米动力机甲兵", "甲", "高能脉冲护盾 · 陆海空全向交战",
                    EeVisualArchetype.CyberMechInfantry, EeWeaponTrajectory.LaserPulse,
                    820f, 94f, 46f, 40f, 3.25f, 16.5f, 0.85f, true, true, true, antiCavArmor: true),

                // === Line 1: Ranged / Anti-Armor & Anti-Air Support (ArcheryRange) ===
                new EeUnitSpec(EeUnitId.StoneSlinger, EeUnitLine.RangedAntiArmor, EeMilitaryBuildingKind.ArcheryRange, EeDomain.Land,
                    1, "", "投石猎手", "投", "远程压制无甲步兵",
                    EeVisualArchetype.BowCrossbowRanged, EeWeaponTrajectory.ArrowBolt,
                    185f, 16f, 8f, 3f, 2.70f, 8.8f, 1.75f, true, true, false),
                new EeUnitSpec(EeUnitId.SimpleBowman, EeUnitLine.RangedAntiArmor, EeMilitaryBuildingKind.ArcheryRange, EeDomain.Land,
                    2, "carpentry", "短弓射手", "弓", "抛射克制步兵 · 对空射猎",
                    EeVisualArchetype.BowCrossbowRanged, EeWeaponTrajectory.ArrowBolt,
                    210f, 20f, 9f, 5f, 2.70f, 10.6f, 1.65f, true, true, true),
                new EeUnitSpec(EeUnitId.CompositeArcher, EeUnitLine.RangedAntiArmor, EeMilitaryBuildingKind.ArcheryRange, EeDomain.Land,
                    3, "bronze_casting", "复合强弓手", "弓", "高频箭雨压制步阵与近岸舟船",
                    EeVisualArchetype.BowCrossbowRanged, EeWeaponTrajectory.ArrowBolt,
                    240f, 25f, 11f, 7f, 2.72f, 12.2f, 1.52f, true, true, true),
                new EeUnitSpec(EeUnitId.HeavyCrossbow, EeUnitLine.RangedAntiArmor, EeMilitaryBuildingKind.ArcheryRange, EeDomain.Land,
                    4, "crossbow", "重型劲弩手", "弩", "破甲重矢 · 强克重甲长枪与铁步",
                    EeVisualArchetype.BowCrossbowRanged, EeWeaponTrajectory.ArrowBolt,
                    275f, 34f, 13f, 11f, 2.55f, 13.0f, 1.85f, true, true, true),
                new EeUnitSpec(EeUnitId.HandCannoneer, EeUnitLine.RangedAntiArmor, EeMilitaryBuildingKind.ArcheryRange, EeDomain.Land,
                    6, "gunpowder", "火铳神机营", "铳", "破甲轰击 · 惊扰敌方骑象",
                    EeVisualArchetype.GunpowderSkirmisher, EeWeaponTrajectory.BulletVolley,
                    320f, 44f, 16f, 13f, 2.55f, 12.6f, 1.90f, true, true, false),
                new EeUnitSpec(EeUnitId.HeavyMachineGun, EeUnitLine.RangedAntiArmor, EeMilitaryBuildingKind.ArcheryRange, EeDomain.Land,
                    8, "explosives", "重机枪迫击炮班", "机", "强力压制步兵冲锋与低空飞机",
                    EeVisualArchetype.HeavyWeaponSquad, EeWeaponTrajectory.BulletVolley,
                    410f, 62f, 22f, 18f, 2.45f, 15.2f, 0.92f, true, true, true),
                new EeUnitSpec(EeUnitId.AtgmSamSquad, EeUnitLine.RangedAntiArmor, EeMilitaryBuildingKind.ArcheryRange, EeDomain.Land,
                    9, "modern_armor", "反坦防空导弹班", "导", "强克主战坦克、战机与近岸军舰",
                    EeVisualArchetype.MissileSamSquad, EeWeaponTrajectory.GuidedMissile,
                    470f, 84f, 25f, 22f, 2.65f, 18.0f, 1.65f, true, true, true, antiCavArmor: true),
                new EeUnitSpec(EeUnitId.PulseLaserSquad, EeUnitLine.RangedAntiArmor, EeMilitaryBuildingKind.ArcheryRange, EeDomain.Land,
                    11, "energy_weapons", "脉冲反甲激光组", "光", "贯穿装甲舰体与空天战机",
                    EeVisualArchetype.MissileSamSquad, EeWeaponTrajectory.LaserPulse,
                    560f, 108f, 30f, 30f, 2.85f, 20.0f, 1.25f, true, true, true, antiCavArmor: true),

                // === Line 2: Cavalry & Mechanized Armor (StableFactory) ===
                new EeUnitSpec(EeUnitId.ScoutOutrider, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    1, "", "游猎斥候骑", "骑", "侧翼迂回冲乱投石弓手 · 追击逃兵",
                    EeVisualArchetype.CavalryHorse, EeWeaponTrajectory.Melee,
                    290f, 26f, 13f, 9f, 4.45f, 1.85f, 1.00f, true, false, false),
                new EeUnitSpec(EeUnitId.BronzeChariot, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    3, "bronze_casting", "青铜驷马战车", "车", "高速冲乱弓手散兵 · 惧长矛与崎岖",
                    EeVisualArchetype.WarChariot, EeWeaponTrajectory.Melee,
                    360f, 30f, 16f, 12f, 4.15f, 1.85f, 1.05f, true, false, false),
                new EeUnitSpec(EeUnitId.LightHorseman, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    4, "ironworking", "铁甲轻骑兵", "骑", "侧翼包抄弓弩与火炮 · 追击溃军",
                    EeVisualArchetype.CavalryHorse, EeWeaponTrajectory.Melee,
                    420f, 36f, 20f, 15f, 4.65f, 1.85f, 0.98f, true, false, false),
                new EeUnitSpec(EeUnitId.HeavyCataphract, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    5, "steelmaking", "具装重骑兵", "骑", "铁甲楔阵冲击 · 惧长枪方阵",
                    EeVisualArchetype.CavalryHorse, EeWeaponTrajectory.Melee,
                    510f, 46f, 26f, 24f, 4.35f, 1.90f, 0.96f, true, false, false),
                new EeUnitSpec(EeUnitId.CuirassierDragoon, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    6, "matchlock", "胸甲龙骑兵", "骑", "马枪齐射结合冲锋 · 猎杀炮兵散兵",
                    EeVisualArchetype.CavalryHorse, EeWeaponTrajectory.BulletVolley,
                    560f, 52f, 28f, 25f, 4.50f, 6.8f, 1.35f, true, true, false),
                new EeUnitSpec(EeUnitId.ArmoredCar, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    8, "motorization", "轮式装甲战车", "装", "高速机动机炮 · 扫荡步兵与轻炮",
                    EeVisualArchetype.ArmoredCarApc, EeWeaponTrajectory.BulletVolley,
                    680f, 66f, 34f, 34f, 4.95f, 12.5f, 1.15f, true, true, true),
                new EeUnitSpec(EeUnitId.BattleTank, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    9, "armored_warfare", "中型主战坦克", "坦", "厚甲火炮突击 · 碾压步枪与野战炮",
                    EeVisualArchetype.MainBattleTank, EeWeaponTrajectory.ArtilleryShell,
                    860f, 88f, 44f, 48f, 4.25f, 14.5f, 2.05f, true, true, false),
                new EeUnitSpec(EeUnitId.ModernMbt, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    10, "computing", "现代重型主战坦克", "坦", "复合装甲滑膛炮 · 对陆对海直射重锤",
                    EeVisualArchetype.MainBattleTank, EeWeaponTrajectory.ArtilleryShell,
                    1040f, 108f, 52f, 60f, 4.55f, 16.5f, 1.85f, true, true, false),
                new EeUnitSpec(EeUnitId.HoverWarMech, EeUnitLine.CavalryArmor, EeMilitaryBuildingKind.StableFactory, EeDomain.Land,
                    11, "automation", "悬浮战斗重机甲", "甲", "两栖全地形悬浮突击 · 重型磁轨炮",
                    EeVisualArchetype.HoverWarMech, EeWeaponTrajectory.LaserPulse,
                    1240f, 132f, 60f, 72f, 5.10f, 18.0f, 1.55f, true, true, true),

                // === Line 3: Siege & Artillery (SiegeFoundry) ===
                new EeUnitSpec(EeUnitId.BatteringRam, EeUnitLine.SiegeArtillery, EeMilitaryBuildingKind.SiegeFoundry, EeDomain.Land,
                    1, "", "原始发石架", "石", "远距砸击密集方阵与近岸木舟",
                    EeVisualArchetype.WoodenCatapult, EeWeaponTrajectory.Cannonball,
                    230f, 38f, 8f, 10f, 1.45f, 17.5f, 3.20f, true, true, false),
                new EeUnitSpec(EeUnitId.TorsionCatapult, EeUnitLine.SiegeArtillery, EeMilitaryBuildingKind.SiegeFoundry, EeDomain.Land,
                    4, "architecture", "扭力重型发石车", "石", "重石破阵破船 · 惧骑兵突袭",
                    EeVisualArchetype.WoodenCatapult, EeWeaponTrajectory.Cannonball,
                    270f, 48f, 10f, 12f, 1.50f, 19.5f, 3.90f, true, true, false),
                new EeUnitSpec(EeUnitId.CounterweightTrebuchet, EeUnitLine.SiegeArtillery, EeMilitaryBuildingKind.SiegeFoundry, EeDomain.Land,
                    5, "steelmaking", "配重回回巨炮", "炮", "超远距攻城轰舰 · 重创密集敌军",
                    EeVisualArchetype.WoodenCatapult, EeWeaponTrajectory.Cannonball,
                    310f, 60f, 11f, 14f, 1.45f, 21.5f, 3.70f, true, true, false),
                new EeUnitSpec(EeUnitId.HongyiBombard, EeUnitLine.SiegeArtillery, EeMilitaryBuildingKind.SiegeFoundry, EeDomain.Land,
                    6, "hongyi_cannon", "红夷攻城重炮", "炮", "重型实心铁弹 · 破城轰舰双优",
                    EeVisualArchetype.BronzeCannon, EeWeaponTrajectory.Cannonball,
                    360f, 78f, 14f, 18f, 1.55f, 23.0f, 3.35f, true, true, false),
                new EeUnitSpec(EeUnitId.RifledFieldGun, EeUnitLine.SiegeArtillery, EeMilitaryBuildingKind.SiegeFoundry, EeDomain.Land,
                    7, "rifling", "线膛野战加农炮", "炮", "高初速榴霰弹 · 远距岸防反舰主力",
                    EeVisualArchetype.BronzeCannon, EeWeaponTrajectory.ArtilleryShell,
                    410f, 92f, 16f, 20f, 1.75f, 24.5f, 2.95f, true, true, false),
                new EeUnitSpec(EeUnitId.HeavyHowitzer, EeUnitLine.SiegeArtillery, EeMilitaryBuildingKind.SiegeFoundry, EeDomain.Land,
                    8, "explosives", "重型曲射榴弹炮", "炮", "大范围高爆弹幕 · 岸轰与压制核心",
                    EeVisualArchetype.HowitzerGun, EeWeaponTrajectory.ArtilleryShell,
                    480f, 114f, 19f, 24f, 1.95f, 26.5f, 2.65f, true, true, false),
                new EeUnitSpec(EeUnitId.RocketArtillery, EeUnitLine.SiegeArtillery, EeMilitaryBuildingKind.SiegeFoundry, EeDomain.Land,
                    10, "rocketry", "多管自行火箭炮", "箭", "覆盖式火箭齐射 · 毁灭陆海集群",
                    EeVisualArchetype.RocketArtillery, EeWeaponTrajectory.GuidedMissile,
                    580f, 142f, 24f, 30f, 2.85f, 28.5f, 2.40f, true, true, false),

                // === Line 4: Naval Escort / Anti-Sub & Anti-Air (NavalDockyard) ===
                new EeUnitSpec(EeUnitId.WarRaft, EeUnitLine.NavalEscort, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    1, "", "武装战筏", "舰", "早期近海巡逻 · 弓矛接舷与袭扰海岸",
                    EeVisualArchetype.OarGalley, EeWeaponTrajectory.ArrowBolt,
                    380f, 26f, 14f, 8f, 3.20f, 11.0f, 1.80f, true, true, true),
                new EeUnitSpec(EeUnitId.RamGalley, EeUnitLine.NavalEscort, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    4, "coastal_pilotage", "撞角战桨快船", "舰", "高速护航反火船 · 弓弩袭岸",
                    EeVisualArchetype.OarGalley, EeWeaponTrajectory.ArrowBolt,
                    480f, 38f, 19f, 14f, 3.80f, 12.8f, 1.65f, true, true, true),
                new EeUnitSpec(EeUnitId.SailingFrigate, EeUnitLine.NavalEscort, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    5, "ocean_navigation", "快航护卫帆舰", "舰", "远洋机动猎杀火攻船 · 轻炮支援滩头",
                    EeVisualArchetype.SailFrigate, EeWeaponTrajectory.Cannonball,
                    600f, 52f, 25f, 20f, 4.10f, 15.5f, 2.05f, true, true, true),
                new EeUnitSpec(EeUnitId.IroncladCruiser, EeUnitLine.NavalEscort, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    7, "steam_ironclads", "蒸汽铁甲巡洋舰", "舰", "铁甲速射炮 · 海面破交与近岸火力支援",
                    EeVisualArchetype.SteamIronclad, EeWeaponTrajectory.ArtilleryShell,
                    780f, 74f, 34f, 34f, 4.25f, 17.8f, 1.85f, true, true, true),
                new EeUnitSpec(EeUnitId.FleetDestroyer, EeUnitLine.NavalEscort, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    8, "modern_warships", "反潜护航驱逐舰", "驱", "强克潜艇与轰炸机 · 速射舰炮援陆",
                    EeVisualArchetype.ModernDestroyer, EeWeaponTrajectory.ArtilleryShell,
                    920f, 92f, 40f, 38f, 4.75f, 19.5f, 1.45f, true, true, true),
                new EeUnitSpec(EeUnitId.AegisDestroyer, EeUnitLine.NavalEscort, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    10, "nuclear_navy", "宙斯盾导弹驱逐舰", "驱", "区域防空反潜盾舰 · 巡航导弹对陆对海",
                    EeVisualArchetype.ModernDestroyer, EeWeaponTrajectory.GuidedMissile,
                    1120f, 118f, 48f, 46f, 4.95f, 23.0f, 1.35f, true, true, true),

                // === Line 5: Naval Capital / Shore Bombardment (NavalDockyard) ===
                new EeUnitSpec(EeUnitId.TowerTrireme, EeUnitLine.NavalCapital, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    4, "coastal_pilotage", "重型楼船主力舰", "舰", "船载发石强弩 · 海战中坚与跨海岸轰",
                    EeVisualArchetype.TowerWarship, EeWeaponTrajectory.Cannonball,
                    720f, 54f, 26f, 22f, 2.75f, 18.5f, 2.75f, true, true, false, shoreBombard: true),
                new EeUnitSpec(EeUnitId.GalleonManOWar, EeUnitLine.NavalCapital, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    6, "naval_artillery", "风帆重炮战列舰", "舰", "多层甲板舷侧齐射 · 强力岸轰陆军城防",
                    EeVisualArchetype.SailGalleon, EeWeaponTrajectory.Cannonball,
                    960f, 82f, 34f, 32f, 2.95f, 21.5f, 2.55f, true, true, false, shoreBombard: true),
                new EeUnitSpec(EeUnitId.DreadnoughtBattleship, EeUnitLine.NavalCapital, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    7, "steam_ironclads", "无畏级巨炮战列舰", "战", "重甲大口径主炮 · 跨海摧毁滩头阵地",
                    EeVisualArchetype.DreadnoughtBattleship, EeWeaponTrajectory.ArtilleryShell,
                    1280f, 116f, 46f, 52f, 3.10f, 25.0f, 2.45f, true, true, false, shoreBombard: true),
                new EeUnitSpec(EeUnitId.MissileBattlecruiser, EeUnitLine.NavalCapital, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    9, "naval_radar", "重型导弹巡洋战舰", "战", "超视距反舰对陆齐射 · 惧潜艇群狼",
                    EeVisualArchetype.DreadnoughtBattleship, EeWeaponTrajectory.GuidedMissile,
                    1480f, 140f, 52f, 58f, 3.45f, 27.0f, 2.15f, true, true, true, shoreBombard: true),
                new EeUnitSpec(EeUnitId.RailgunDreadnought, EeUnitLine.NavalCapital, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    11, "energy_weapons", "电磁轨道主力战舰", "战", "高超音速轨道轰击 · 统治海洋与海岸",
                    EeVisualArchetype.DreadnoughtBattleship, EeWeaponTrajectory.LaserPulse,
                    1780f, 172f, 60f, 70f, 3.75f, 29.5f, 1.85f, true, true, true, shoreBombard: true),

                // === Line 6: Naval Strike — Fire Ship / Submarine / Carrier (NavalDockyard) ===
                new EeUnitSpec(EeUnitId.FireShip, EeUnitLine.NavalStrike, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    5, "ocean_navigation", "猛火油奇袭船", "潜", "专克笨重楼船与战列舰 · 被护卫快舰克制",
                    EeVisualArchetype.OarGalley, EeWeaponTrajectory.Torpedo,
                    420f, 72f, 16f, 12f, 4.35f, 8.5f, 2.10f, false, true, false),
                new EeUnitSpec(EeUnitId.AttackSubmarine, EeUnitLine.NavalStrike, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    8, "modern_warships", "重型攻击潜艇", "潜", "隐蔽重鱼雷重创战列舰与航母 · 惧驱逐舰",
                    EeVisualArchetype.SubmarineBoat, EeWeaponTrajectory.Torpedo,
                    680f, 126f, 28f, 28f, 3.85f, 16.5f, 2.35f, false, true, false),
                new EeUnitSpec(EeUnitId.AircraftCarrier, EeUnitLine.NavalStrike, EeMilitaryBuildingKind.NavalDockyard, EeDomain.Sea,
                    9, "naval_aviation", "重型航空母舰", "母", "放飞舰载机超远距打击陆军与舰队",
                    EeVisualArchetype.AircraftCarrier, EeWeaponTrajectory.AirBomb,
                    1420f, 148f, 44f, 46f, 3.30f, 29.0f, 2.45f, true, true, true, shoreBombard: true),

                // === Line 7: Air Superiority Fighters (Airbase) ===
                new EeUnitSpec(EeUnitId.BiplaneFighter, EeUnitLine.AirFighter, EeMilitaryBuildingKind.Airbase, EeDomain.Air,
                    8, "aviation", "双翼制空战斗机", "空", "夺取制空权拦截轰炸机 · 机枪扫射地面",
                    EeVisualArchetype.BiplanePropFighter, EeWeaponTrajectory.BulletVolley,
                    380f, 64f, 26f, 16f, 6.20f, 14.0f, 1.25f, true, true, true),
                new EeUnitSpec(EeUnitId.PropFighter, EeUnitLine.AirFighter, EeMilitaryBuildingKind.Airbase, EeDomain.Air,
                    9, "aviation", "活塞制空战斗机", "空", "高机动猎杀敌机与武直 · 航炮扫射",
                    EeVisualArchetype.BiplanePropFighter, EeWeaponTrajectory.BulletVolley,
                    460f, 78f, 32f, 22f, 6.80f, 15.5f, 1.15f, true, true, true),
                new EeUnitSpec(EeUnitId.JetFighter, EeUnitLine.AirFighter, EeMilitaryBuildingKind.Airbase, EeDomain.Air,
                    10, "jet_engines", "超音速喷气战机", "空", "空空导弹绝对制空 · 精确对海对地",
                    EeVisualArchetype.JetStealthFighter, EeWeaponTrajectory.GuidedMissile,
                    580f, 106f, 40f, 30f, 7.60f, 19.5f, 1.10f, true, true, true),
                new EeUnitSpec(EeUnitId.StealthStrikeCraft, EeUnitLine.AirFighter, EeMilitaryBuildingKind.Airbase, EeDomain.Air,
                    11, "satellites", "空天隐身战机", "空", "隐身全向猎杀空中与海陆高价值目标",
                    EeVisualArchetype.JetStealthFighter, EeWeaponTrajectory.LaserPulse,
                    720f, 134f, 50f, 40f, 8.20f, 22.0f, 0.95f, true, true, true),

                // === Line 8: Air Ground/Naval Strike (Airbase) ===
                new EeUnitSpec(EeUnitId.TacticalBomber, EeUnitLine.AirStrike, EeMilitaryBuildingKind.Airbase, EeDomain.Air,
                    9, "aviation", "战术俯冲轰炸机", "轰", "航空重磅炸弹 · 强克坦克、火炮与战列舰",
                    EeVisualArchetype.BomberAircraft, EeWeaponTrajectory.AirBomb,
                    540f, 112f, 24f, 24f, 5.40f, 16.5f, 2.30f, true, true, false),
                new EeUnitSpec(EeUnitId.AttackHelicopter, EeUnitLine.AirStrike, EeMilitaryBuildingKind.Airbase, EeDomain.Air,
                    10, "strategic_aviation", "重型武装直升机", "直", "低空反坦克与反舰猎手 · 惧防空导弹与战斗机",
                    EeVisualArchetype.AttackHelicopter, EeWeaponTrajectory.GuidedMissile,
                    620f, 128f, 30f, 28f, 5.80f, 17.5f, 1.65f, true, true, false, antiCavArmor: true)
            };

            AllSpecs = new EeUnitSpec[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                AllSpecs[(int)s.Id] = s;
                if (!ByLine.TryGetValue(s.Line, out var lineList))
                {
                    lineList = new List<EeUnitSpec>();
                    ByLine[s.Line] = lineList;
                }
                lineList.Add(s);
            }
        }

        public static EeUnitSpec Get(EeUnitId id)
        {
            int idx = (int)id;
            return (uint)idx < (uint)AllSpecs.Length && AllSpecs[idx] != null ? AllSpecs[idx] : AllSpecs[0];
        }

        public static IReadOnlyList<EeUnitSpec> LineSpecs(EeUnitLine line) =>
            ByLine.TryGetValue(line, out var l) ? l : Array.Empty<EeUnitSpec>();

        public static string EpochName(int tier) => tier switch
        {
            <= 1 => "石器时代",
            2 => "铜器时代",
            3 => "青铜时代",
            4 => "铁器时代",
            5 => "中世纪",
            6 => "火器时代",
            7 => "工业时代",
            8 => "电气一战时代",
            9 => "现代战争时代",
            10 => "原子喷气时代",
            _ => "纳米太空时代"
        };

        public static string BuildingName(EeMilitaryBuildingKind kind, int epochTier) => kind switch
        {
            EeMilitaryBuildingKind.Barracks => epochTier >= 9 ? "现代合成步兵基地" : epochTier >= 6 ? "近代火器军营" : epochTier >= 3 ? "制式步兵大营" : "部落勇士营寨",
            EeMilitaryBuildingKind.ArcheryRange => epochTier >= 9 ? "防空反坦导弹营" : epochTier >= 6 ? "神机火铳校场" : epochTier >= 4 ? "重弩校射场" : "猎手弓箭靶场",
            EeMilitaryBuildingKind.StableFactory => epochTier >= 9 ? "重型主战坦克厂" : epochTier >= 8 ? "摩托化装甲车厂" : epochTier >= 4 ? "皇家铁骑马厩" : "青铜战车工坊",
            EeMilitaryBuildingKind.SiegeFoundry => epochTier >= 10 ? "自行火箭炮兵厂" : epochTier >= 6 ? "火炮铸造总局" : "攻城重器工坊",
            EeMilitaryBuildingKind.NavalDockyard => epochTier >= 9 ? "现代航母驱逐军港" : epochTier >= 7 ? "蒸汽铁甲造船厂" : epochTier >= 5 ? "远洋风帆船坞" : "近海水师船坞",
            EeMilitaryBuildingKind.Airbase => epochTier >= 10 ? "喷气战略空军基地" : "战术军用飞行场",
            _ => "军事营房"
        };

        public static string LineName(EeUnitLine line) => line switch
        {
            EeUnitLine.MeleeInfantry => "主战步兵线",
            EeUnitLine.RangedAntiArmor => "远程/反装防空线",
            EeUnitLine.CavalryArmor => "骑乘/主战装甲线",
            EeUnitLine.SiegeArtillery => "攻城/远程火炮线",
            EeUnitLine.NavalEscort => "护卫/驱逐反潜舰线",
            EeUnitLine.NavalCapital => "主力战列/岸轰舰线",
            EeUnitLine.NavalStrike => "奇袭潜艇/航母线",
            EeUnitLine.AirFighter => "制空战斗机线",
            EeUnitLine.AirStrike => "对地对海轰炸线",
            _ => "兵种谱系"
        };

        public static int CultureEpochTier(string culture)
        {
            if (string.IsNullOrEmpty(culture)) return 1;
            TechnologySystem.EnsureLoaded();
            return Math.Clamp(TechnologySystem.GetEraTier(culture), 1, 11);
        }

        public static int RealmEpochTier(Realm realm)
        {
            if (realm == null) return 1;
            string culture = TechnologySystem.GetCultureOf(realm) ?? "";
            return CultureEpochTier(culture);
        }

        public static bool IsUnlocked(string culture, EeUnitSpec spec)
        {
            if (spec == null) return false;
            if (string.IsNullOrEmpty(spec.RequiredTech)) return true;
            if (string.IsNullOrEmpty(culture)) return false;
            TechnologySystem.EnsureLoaded();
            if (TechnologySystem.HasTech(culture, spec.RequiredTech)) return true;
            // Fallback epoch progression so scenarios or cultures that advanced eras always unlock core epoch lines
            int era = CultureEpochTier(culture);
            return era > spec.EpochTier;
        }

        /// <summary>
        /// Resolves the highest unlocked unit along an Empire Earth unit line for the given culture & building level,
        /// plus the next locked upgrade on the same line (if any).
        /// </summary>
        public static bool TryResolveBestInLine(string culture, EeUnitLine line, int maxBuildingTier, out EeUnitSpec current, out EeUnitSpec nextUpgrade)
        {
            current = null;
            nextUpgrade = null;
            if (!ByLine.TryGetValue(line, out var list) || list.Count == 0) return false;
            int cap = Math.Clamp(maxBuildingTier, 1, 11);
            for (int i = 0; i < list.Count; i++)
            {
                var candidate = list[i];
                if (candidate.EpochTier <= cap && IsUnlocked(culture, candidate))
                {
                    current = candidate;
                }
                else if (current != null && nextUpgrade == null)
                {
                    nextUpgrade = candidate;
                }
            }
            if (current == null && nextUpgrade == null)
                nextUpgrade = list[0];
            return current != null;
        }

        /// <summary>
        /// Intra-epoch metallurgy & military doctrine refit bonuses (matching EE's Attack/Armor/Range per-epoch upgrades).
        /// </summary>
        public static EeEpochRefitBonus ComputeRefitBonus(string culture)
        {
            if (string.IsNullOrEmpty(culture))
                return new EeEpochRefitBonus(0, 0, 1f, 1f, 1f);
            TechnologySystem.EnsureLoaded();

            int met = 0;
            if (TechnologySystem.HasTech(culture, "tanning")) met++;
            if (TechnologySystem.HasTech(culture, "copper_smelting")) met++;
            if (TechnologySystem.HasTech(culture, "bronze_casting")) met++;
            if (TechnologySystem.HasTech(culture, "ironworking")) met++;
            if (TechnologySystem.HasTech(culture, "steelmaking")) met++;
            if (TechnologySystem.HasTech(culture, "mythril_forging")) met++;
            if (TechnologySystem.HasTech(culture, "modern_armor")) met++;
            if (TechnologySystem.HasTech(culture, "adamantine_forging")) met++;

            int doc = 0;
            if (TechnologySystem.HasTech(culture, "military_register")) doc++;
            if (TechnologySystem.HasTech(culture, "standing_army")) doc++;
            if (TechnologySystem.HasTech(culture, "scientific_method")) doc++;
            if (TechnologySystem.HasTech(culture, "nationalism")) doc++;
            if (TechnologySystem.HasTech(culture, "radio")) doc++;
            if (TechnologySystem.HasTech(culture, "computing")) doc++;

            float atkMul = 1f + met * 0.045f + doc * 0.04f;
            float armMul = 1f + met * 0.055f + doc * 0.025f;
            float rngMul = 1f + (TechnologySystem.HasTech(culture, "mathematics") ? 0.06f : 0f)
                              + (TechnologySystem.HasTech(culture, "naval_radar") ? 0.08f : 0f)
                              + (TechnologySystem.HasTech(culture, "satellites") ? 0.08f : 0f);
            return new EeEpochRefitBonus(met, doc, atkMul, armMul, rngMul);
        }

        /// <summary>
        /// Empire Earth Rock-Paper-Scissors + Cross-Domain (Land / Sea / Air) Counter Multiplier.
        /// Returns 0f if attacker cannot target defender's domain at all.
        /// </summary>
        public static float CounterMultiplier(EeUnitSpec attacker, EeUnitSpec defender)
        {
            if (attacker == null || defender == null) return 1f;
            if (defender.Domain == EeDomain.Land && !attacker.CanHitLand) return 0f;
            if (defender.Domain == EeDomain.Sea && !attacker.CanHitSea) return 0f;
            if (defender.Domain == EeDomain.Air && !attacker.CanHitAir) return 0f;

            float mul = 1f;

            // 1. Air combat & Anti-Air counters
            if (defender.Domain == EeDomain.Air)
            {
                if (attacker.Line == EeUnitLine.AirFighter) return 2.15f; // Fighter air superiority
                if (attacker.Id == EeUnitId.AtgmSamSquad || attacker.Id == EeUnitId.PulseLaserSquad || attacker.Id == EeUnitId.AegisDestroyer)
                    return 1.95f; // Dedicated SAM / Aegis
                if (attacker.Line == EeUnitLine.NavalEscort) return 1.55f; // Naval AA screen
                return 0.75f; // Small-arms / bows grazing aircraft
            }
            if (attacker.Domain == EeDomain.Air)
            {
                if (attacker.Line == EeUnitLine.AirStrike)
                {
                    if (defender.Line == EeUnitLine.CavalryArmor || defender.Line == EeUnitLine.SiegeArtillery || defender.Line == EeUnitLine.NavalCapital)
                        return 1.85f; // Dive bombers & gunships smash tanks, artillery & battleships!
                    return 1.35f;
                }
                // Fighters strafing surface targets
                return defender.Line == EeUnitLine.SiegeArtillery ? 1.25f : 0.85f;
            }

            // 2. Naval Triangle & Littoral (Land vs Sea) Counters!
            if (attacker.Domain == EeDomain.Sea && defender.Domain == EeDomain.Sea)
            {
                // EE Naval Triangle: Escort (Frigate/Destroyer) > Strike (FireShip/Submarine) > Capital (Galleon/Battleship) > Escort!
                if (attacker.Line == EeUnitLine.NavalEscort && defender.Line == EeUnitLine.NavalStrike) return 1.90f;
                if (attacker.Line == EeUnitLine.NavalStrike && defender.Line == EeUnitLine.NavalCapital) return 1.95f;
                if (attacker.Line == EeUnitLine.NavalCapital && defender.Line == EeUnitLine.NavalEscort) return 1.65f;
                if (attacker.Id == EeUnitId.AircraftCarrier) return 1.55f;
                return 1f;
            }
            if (attacker.Domain == EeDomain.Sea && defender.Domain == EeDomain.Land)
            {
                // Shore Bombardment from Battleships / Galleons / Carriers onto land formations!
                if (attacker.ShoreBombard)
                    return defender.Line == EeUnitLine.SiegeArtillery ? 1.35f : 1.65f;
                return 0.90f;
            }
            if (attacker.Domain == EeDomain.Land && defender.Domain == EeDomain.Sea)
            {
                // Coastal Artillery / Hongyi Cannon / Howitzers / Rockets & ATGM deal heavy anti-ship damage from land!
                if (attacker.Line == EeUnitLine.SiegeArtillery) return 1.80f;
                if (attacker.Id == EeUnitId.AtgmSamSquad || attacker.Id == EeUnitId.PulseLaserSquad) return 1.55f;
                if (attacker.Line == EeUnitLine.CavalryArmor && attacker.EpochTier >= 9) return 1.25f; // Tank cannon vs ships
                return 0.55f; // Small arms / arrows vs ship hulls
            }

            // 3. Land Rock-Paper-Scissors (Spear/AT > Cav/Tank > Ranged/Artillery > Infantry)
            if (attacker.AntiCavalryArmor && defender.Line == EeUnitLine.CavalryArmor)
                mul *= 1.80f;
            else if (attacker.Line == EeUnitLine.CavalryArmor && (defender.Line == EeUnitLine.RangedAntiArmor || defender.Line == EeUnitLine.SiegeArtillery))
                mul *= defender.AntiCavalryArmor ? 1.05f : 1.70f;
            else if (attacker.Line == EeUnitLine.RangedAntiArmor && defender.Line == EeUnitLine.MeleeInfantry)
                mul *= 1.48f;
            else if (attacker.Line == EeUnitLine.MeleeInfantry && defender.Line == EeUnitLine.MeleeInfantry
                     && attacker.Id == EeUnitId.IronSwordsman && defender.AntiCavalryArmor)
                mul *= 1.35f; // Swordsmen beat spearmen
            else if (attacker.Line == EeUnitLine.SiegeArtillery && (defender.Line == EeUnitLine.MeleeInfantry || defender.Line == EeUnitLine.RangedAntiArmor))
                mul *= 1.68f; // Massed artillery crushes infantry/ranged blocks!

            return mul;
        }

        public static CorpsArmSystem.Arm ToLegacyCorpsArm(EeUnitSpec spec)
        {
            if (spec == null) return CorpsArmSystem.Arm.Infantry;
            return spec.Line switch
            {
                EeUnitLine.MeleeInfantry => spec.EpochTier >= 7 ? CorpsArmSystem.Arm.Rifle
                    : spec.EpochTier == 6 ? CorpsArmSystem.Arm.Musket
                    : CorpsArmSystem.Arm.Infantry,
                EeUnitLine.RangedAntiArmor => spec.EpochTier >= 8 ? CorpsArmSystem.Arm.Rifle
                    : spec.EpochTier >= 6 ? CorpsArmSystem.Arm.Musket
                    : CorpsArmSystem.Arm.Archer,
                EeUnitLine.CavalryArmor => spec.EpochTier >= 9 ? CorpsArmSystem.Arm.Tank
                    : spec.EpochTier == 8 ? CorpsArmSystem.Arm.Mechanized
                    : spec.EpochTier == 3 ? CorpsArmSystem.Arm.Chariot
                    : CorpsArmSystem.Arm.Cavalry,
                EeUnitLine.SiegeArtillery => spec.EpochTier >= 6 ? CorpsArmSystem.Arm.HeavyArtillery : CorpsArmSystem.Arm.Artillery,
                EeUnitLine.AirFighter => CorpsArmSystem.Arm.Fighter,
                EeUnitLine.AirStrike => spec.Id == EeUnitId.AttackHelicopter ? CorpsArmSystem.Arm.Helicopter : CorpsArmSystem.Arm.Bomber,
                _ => CorpsArmSystem.Arm.Infantry
            };
        }
    }
}
