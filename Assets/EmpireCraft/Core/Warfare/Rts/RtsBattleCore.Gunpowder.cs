using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public enum RtsBattleEra : byte
    {
        Classic = 0,
        AgeOfDiscovery = 1,
        LineInfantry = 2,
        EastVsWestGunpowder = 3
    }

    public enum RtsWeaponClass : byte
    {
        StandardMelee = 0,
        BowCrossbow = 1,
        ShockCavalry = 2,
        ClassicCannon = 3,
        FlintlockLine = 4,        // 燧发线列步枪 + 套筒刺刀 (排队枪毙)
        MatchlockTercio = 5,      // 大航海火绳枪大方阵 / 明代车营火器阵 (长枪核心 + 火绳枪翼队)
        OrientalMatchlock = 6,    // 东方鸟铳 / 铁炮 (三段击 + 木栅竹束)
        OrientalHandgonne = 7,    // 东方三眼火铳 (三管连发齐射 + 近战铁锤)
        RifleSkirmisher = 8,      // 轻步兵散兵线 (来复枪远射 + 疏开防炮防齐射)
        CaracolePistolier = 9,    // 半回旋手枪火枪骑兵 (突前齐射 -> 弧线撤回装填)
        DragoonCarbine = 10,      // 龙骑兵 / 关宁三眼铳铁骑 (侧翼马铳齐射 + 突击)
        FieldCannon = 11,         // 野战加农炮 (6-12磅：远距实心跳弹 + 近距霰弹)
        HowitzerMortar = 12,      // 榴弹臼炮 / 虎蹲炮 (高抛燃烧导火索开花榴弹)
        HongyiHeavyCannon = 13,   // 红衣大炮 (重型远距穿甲破阵大炮，多段跳弹)
        FolangjiBreechCannon = 14 // 佛朗机子母炮 (大航海后装子母炮，高速连发)
    }

    public enum RtsFireDrill : byte
    {
        Volley = 0,          // 全排齐射
        FireByRank = 1,      // 三排轮射 / 三段击 (前排跪射、中排瞄射、后排装填)
        PlatoonRipple = 2,   // 排枪波浪轮射 (分队从左到右不间断滚射)
        BayonetCharge = 3,   // 上刺刀冲锋
        TripleTubeBurst = 4, // 三眼铳三管连射
        CaracoleWheel = 5    // 火枪骑兵半回旋轮射
    }

    public enum RtsArtilleryAmmo : byte
    {
        Auto = 0,
        Roundshot = 1,       // 实心跳弹 (贴地弹跳贯穿深阵/方阵)
        Canister = 2,        // 近距霰弹 (毁灭冲锋步骑)
        ExplosiveShell = 3   // 高抛开花榴弹 (越过友军爆破炸坑)
    }

    public enum RtsGroundMarkKind : byte
    {
        Crater = 0,
        RicochetGouge = 1,
        FallenCasualty = 2
    }

    public sealed class RtsSmokeCloud
    {
        public int Id;
        public float X, Y, Z;
        public float VelX, VelY, VelZ;
        public float Radius;
        public float MaxRadius;
        public float Age;
        public float Lifetime;
        public float WarmGlow;   // 1 at muzzle burst, decays fast to cool gunpowder smoke
        public bool IsDarkBlast; // Dark soot-ash smoke for cannon/shell explosions vs pale grey-white musket banks
    }

    public sealed class RtsGroundMark
    {
        public int Id;
        public RtsGroundMarkKind Kind;
        public float X, Z;
        public float YawDeg;
        public float Scale;
        public uint TeamRgb;
        public bool IsCavalry;
    }

    public sealed partial class RtsUnit
    {
        public RtsWeaponClass Weapon = RtsWeaponClass.StandardMelee;
        public RtsFireDrill FireDrill = RtsFireDrill.Volley;
        public RtsArtilleryAmmo ArtilleryAmmo = RtsArtilleryAmmo.Auto;
        public RtsArtilleryAmmo LastFiredAmmo = RtsArtilleryAmmo.Roundshot;
        public RtsTacticalOrder? OrderOverride;

        // Volley & rank-firing animation telemetry (drives kneeling ranks, muzzle flashes & rolling smoke banks!)
        public int ActiveFiringRank = -1;   // 0=front kneeling, 1=mid, 2=rear, -1=all
        public int ActivePlatoon = -1;      // 0..3 for PlatoonRipple
        public float VolleyFlashAge = 99f;  // seconds since last firearm discharge
        public int BurstRemaining;          // for Three-Eyed Handgonne / Folangji rapid bursts
        public float BurstTimer;
        public int CaracoleStage;           // 0=advance to range, 1=fire & wheel out, 2=loop rear reload
        public float CaracoleTimer;
        public float CaracoleAnchorX;
        public float CaracoleAnchorZ;
        internal int CasualtyMarkInterval => SoldiersMax>=120 ? 18 : 10;
        public int GunCount = 1;            // 1..3 physical artillery pieces in battery
        public bool HasPalisade;            // Ming/Sengoku bamboo anti-cav stakes
        public bool HasWarWagon;            // Ming Cheying armored war-wagon screen
        public bool IsOriental;             // East Asian visual/tactical flavor
        public int LastCasualtyMarkCount;

        public bool IsGunpowderUnit => Weapon >= RtsWeaponClass.FlintlockLine;
        public bool IsFirearmInfantry => Weapon is RtsWeaponClass.FlintlockLine or RtsWeaponClass.MatchlockTercio
            or RtsWeaponClass.OrientalMatchlock or RtsWeaponClass.OrientalHandgonne or RtsWeaponClass.RifleSkirmisher;
        public bool IsFirearmCavalry => Weapon is RtsWeaponClass.CaracolePistolier or RtsWeaponClass.DragoonCarbine;
        public bool IsHeavyArtillery => Weapon is RtsWeaponClass.FieldCannon or RtsWeaponClass.HowitzerMortar
            or RtsWeaponClass.HongyiHeavyCannon or RtsWeaponClass.FolangjiBreechCannon;
        public bool HasFirearms => IsFirearmInfantry || IsFirearmCavalry || IsHeavyArtillery;

        public string WeaponLabel() => Weapon switch
        {
            RtsWeaponClass.FlintlockLine => "燧发线列步枪·刺刀",
            RtsWeaponClass.MatchlockTercio => IsOriental ? "车营长枪火铳阵" : "西班牙火绳大方阵",
            RtsWeaponClass.OrientalMatchlock => "明式鸟铳·三段击",
            RtsWeaponClass.OrientalHandgonne => "神机营三眼火铳",
            RtsWeaponClass.RifleSkirmisher => "轻步兵散兵来复枪",
            RtsWeaponClass.CaracolePistolier => IsOriental ? "火器轻骑·半回旋" : "胸甲手枪骑·半回旋",
            RtsWeaponClass.DragoonCarbine => IsOriental ? "关宁三眼铳铁骑" : "龙骑兵卡宾骑",
            RtsWeaponClass.FieldCannon => "12磅野战加农炮",
            RtsWeaponClass.HowitzerMortar => IsOriental ? "戚家军虎蹲臼炮" : "重型榴弹臼炮",
            RtsWeaponClass.HongyiHeavyCannon => "红衣大炮(重炮)",
            RtsWeaponClass.FolangjiBreechCannon => "佛朗机子母炮",
            RtsWeaponClass.BowCrossbow => "传统弓弩",
            RtsWeaponClass.ShockCavalry => "重装突击骑兵",
            RtsWeaponClass.ClassicCannon => "野战火炮",
            _ => "长矛步兵"
        };

        public string WeaponShortTag() => Weapon switch
        {
            RtsWeaponClass.FlintlockLine => "燧发",
            RtsWeaponClass.MatchlockTercio => IsOriental ? "车营" : "大方阵",
            RtsWeaponClass.OrientalMatchlock => "鸟铳",
            RtsWeaponClass.OrientalHandgonne => "三眼铳",
            RtsWeaponClass.RifleSkirmisher => "散兵",
            RtsWeaponClass.CaracolePistolier => "半回旋",
            RtsWeaponClass.DragoonCarbine => IsOriental ? "铳骑" : "龙骑",
            RtsWeaponClass.FieldCannon => "加农",
            RtsWeaponClass.HowitzerMortar => IsOriental ? "虎蹲炮" : "臼炮",
            RtsWeaponClass.HongyiHeavyCannon => "红衣炮",
            RtsWeaponClass.FolangjiBreechCannon => "佛朗机",
            RtsWeaponClass.BowCrossbow => "弓弩",
            RtsWeaponClass.ShockCavalry => "铁骑",
            RtsWeaponClass.ClassicCannon => "火炮",
            _ => "步兵"
        };

        public string DrillOrAmmoTag()
        {
            if (IsHeavyArtillery)
            {
                return LastFiredAmmo switch
                {
                    RtsArtilleryAmmo.Canister => "近距霰弹",
                    RtsArtilleryAmmo.ExplosiveShell => "开花榴弹",
                    _ => "实心跳弹"
                };
            }
            if (IsFirearmCavalry)
                return Formation == RtsFormation.Caracole ? "半回旋骑射" : "马刀突击";
            if (IsFirearmInfantry)
            {
                if (Formation == RtsFormation.Square) return "空心防骑方阵";
                if (FireDrill == RtsFireDrill.BayonetCharge) return "上刺刀冲锋";
                return FireDrill switch
                {
                    RtsFireDrill.FireByRank => IsOriental ? "三段击轮射" : "三排齐射",
                    RtsFireDrill.PlatoonRipple => "排枪波浪射",
                    RtsFireDrill.TripleTubeBurst => "三管连发",
                    _ => "全排齐射"
                };
            }
            return FormationLabel(Formation);
        }

        public static RtsUnit CreateGunpowder(
            int id, int side, RtsWeaponClass weapon, string name, string realmName,
            string family, uint rgb, int soldiers, float x, float z, bool oriental,
            long corpsId = -1, int realmId = -1)
        {
            RtsArmType arm = weapon switch
            {
                RtsWeaponClass.CaracolePistolier or RtsWeaponClass.DragoonCarbine or RtsWeaponClass.ShockCavalry => RtsArmType.Cavalry,
                RtsWeaponClass.FieldCannon or RtsWeaponClass.HowitzerMortar or RtsWeaponClass.HongyiHeavyCannon or RtsWeaponClass.FolangjiBreechCannon => RtsArmType.Artillery,
                RtsWeaponClass.RifleSkirmisher or RtsWeaponClass.OrientalMatchlock => RtsArmType.Archer,
                _ => RtsArmType.Infantry
            };
            var u = Create(id, side, arm, name, realmName, family, rgb, soldiers, x, z, corpsId, realmId);
            u.Weapon = weapon;
            u.IsOriental = oriental;
            int count = u.SoldiersMax;
            float scale = Math.Min(2.4f, count / 160f);

            switch (weapon)
            {
                case RtsWeaponClass.FlintlockLine:
                    u.MaxHp = u.Hp = 440f * scale;
                    u.Attack = 34f; u.Defense = 18f; u.Armor = 10f;
                    u.Speed = 2.6f; u.Range = 22.0f;
                    u.Ammo = u.MaxAmmo = 48;
                    u.ReloadSeconds = 2.4f;
                    u.Formation = RtsFormation.Line;
                    u.FireDrill = (id & 1) == 0 ? RtsFireDrill.PlatoonRipple : RtsFireDrill.FireByRank;
                    u.VisualModels = 18;
                    break;

                case RtsWeaponClass.MatchlockTercio:
                    u.MaxHp = u.Hp = 520f * scale;
                    u.Attack = 30f; u.Defense = 24f; u.Armor = 18f;
                    u.Speed = 2.15f; u.Range = 18.5f;
                    u.Ammo = u.MaxAmmo = 38;
                    u.ReloadSeconds = 2.9f;
                    u.Formation = RtsFormation.Tercio;
                    u.FireDrill = RtsFireDrill.FireByRank;
                    u.HasWarWagon = oriental;
                    u.VisualModels = 20;
                    break;

                case RtsWeaponClass.OrientalMatchlock:
                    u.MaxHp = u.Hp = 390f * scale;
                    u.Attack = 33f; u.Defense = 15f; u.Armor = 11f;
                    u.Speed = 2.55f; u.Range = 21.5f;
                    u.Ammo = u.MaxAmmo = 46;
                    u.ReloadSeconds = 2.1f; // Three-rank rotating Sandan-uchi keeps fire steady!
                    u.Formation = RtsFormation.Line;
                    u.FireDrill = RtsFireDrill.FireByRank;
                    u.HasPalisade = true;
                    u.VisualModels = 18;
                    break;

                case RtsWeaponClass.OrientalHandgonne:
                    u.MaxHp = u.Hp = 410f * scale;
                    u.Attack = 36f; u.Defense = 17f; u.Armor = 14f;
                    u.Speed = 2.75f; u.Range = 15.5f;
                    u.Ammo = u.MaxAmmo = 36;
                    u.ReloadSeconds = 3.1f;
                    u.Formation = RtsFormation.Line;
                    u.FireDrill = RtsFireDrill.TripleTubeBurst;
                    u.VisualModels = 15;
                    break;

                case RtsWeaponClass.RifleSkirmisher:
                    u.MaxHp = u.Hp = 270f * scale;
                    u.Attack = 28f; u.Defense = 11f; u.Armor = 6f;
                    u.Speed = 3.35f; u.Range = 26.5f;
                    u.Ammo = u.MaxAmmo = 42;
                    u.ReloadSeconds = 2.35f;
                    u.Formation = RtsFormation.Skirmish;
                    u.FireDrill = RtsFireDrill.Volley;
                    u.VisualModels = 12;
                    break;

                case RtsWeaponClass.CaracolePistolier:
                    u.MaxHp = u.Hp = 340f * scale;
                    u.Attack = 29f; u.Defense = 15f; u.Armor = 16f;
                    u.Speed = 4.95f; u.Range = 14.5f;
                    u.Ammo = u.MaxAmmo = 28;
                    u.ReloadSeconds = 2.5f;
                    u.Formation = RtsFormation.Caracole;
                    u.FireDrill = RtsFireDrill.CaracoleWheel;
                    u.VisualModels = 9;
                    break;

                case RtsWeaponClass.DragoonCarbine:
                    u.MaxHp = u.Hp = 370f * scale;
                    u.Attack = 34f; u.Defense = 16f; u.Armor = 17f;
                    u.Speed = 5.15f; u.Range = 16.0f;
                    u.Ammo = u.MaxAmmo = 26;
                    u.ReloadSeconds = 2.7f;
                    u.Formation = RtsFormation.Caracole;
                    u.FireDrill = oriental ? RtsFireDrill.TripleTubeBurst : RtsFireDrill.CaracoleWheel;
                    u.VisualModels = 9;
                    break;

                case RtsWeaponClass.ShockCavalry:
                    u.MaxHp = u.Hp = 390f * scale;
                    u.Attack = 38f; u.Defense = 16f; u.Armor = 20f;
                    u.Speed = 5.4f; u.Range = 2.1f;
                    u.Formation = RtsFormation.Wedge;
                    u.VisualModels = 9;
                    break;

                case RtsWeaponClass.FieldCannon:
                    u.MaxHp = u.Hp = 260f * scale;
                    u.Attack = 64f; u.Defense = 8f; u.Armor = 9f;
                    u.Speed = 1.2f; u.Range = 44.0f;
                    u.Ammo = u.MaxAmmo = 36;
                    u.ReloadSeconds = 3.1f;
                    u.Formation = RtsFormation.Battery;
                    u.ArtilleryAmmo = RtsArtilleryAmmo.Auto;
                    u.LastFiredAmmo = RtsArtilleryAmmo.Roundshot;
                    u.GunCount = 3;
                    u.VisualModels = 6;
                    break;

                case RtsWeaponClass.HowitzerMortar:
                    u.MaxHp = u.Hp = 250f * scale;
                    u.Attack = 72f; u.Defense = 8f; u.Armor = 9f;
                    u.Speed = 1.1f; u.Range = 46.0f;
                    u.Ammo = u.MaxAmmo = 28;
                    u.ReloadSeconds = 3.65f;
                    u.Formation = RtsFormation.Battery;
                    u.ArtilleryAmmo = RtsArtilleryAmmo.ExplosiveShell;
                    u.LastFiredAmmo = RtsArtilleryAmmo.ExplosiveShell;
                    u.GunCount = 2;
                    u.VisualModels = 4;
                    break;

                case RtsWeaponClass.HongyiHeavyCannon:
                    u.MaxHp = u.Hp = 290f * scale;
                    u.Attack = 84f; u.Defense = 9f; u.Armor = 12f;
                    u.Speed = 1.0f; u.Range = 50.0f;
                    u.Ammo = u.MaxAmmo = 30;
                    u.ReloadSeconds = 3.8f;
                    u.Formation = RtsFormation.Battery;
                    u.ArtilleryAmmo = RtsArtilleryAmmo.Auto;
                    u.LastFiredAmmo = RtsArtilleryAmmo.Roundshot;
                    u.GunCount = 3;
                    u.VisualModels = 6;
                    break;

                case RtsWeaponClass.FolangjiBreechCannon:
                    u.MaxHp = u.Hp = 240f * scale;
                    u.Attack = 44f; u.Defense = 9f; u.Armor = 9f;
                    u.Speed = 1.35f; u.Range = 38.0f;
                    u.Ammo = u.MaxAmmo = 48;
                    u.ReloadSeconds = 1.95f; // Breech-loading interchangeable 子铳 chambers!
                    u.Formation = RtsFormation.Battery;
                    u.ArtilleryAmmo = RtsArtilleryAmmo.Auto;
                    u.LastFiredAmmo = RtsArtilleryAmmo.Roundshot;
                    u.GunCount = 3;
                    u.VisualModels = 6;
                    break;
            }
            u.VisualModels = Math.Min(count, u.VisualModels);
            if (u.IsHeavyArtillery) u.GunCount = Math.Min(u.GunCount, Math.Max(1, count / 6));
            u.Attack *= Math.Min(1, count / 24f);
            return u;
        }
    }

    public sealed partial class RtsFieldBattleSim
    {
        public readonly List<RtsSmokeCloud> SmokeClouds = new List<RtsSmokeCloud>();
        public readonly List<RtsGroundMark> GroundMarks = new List<RtsGroundMark>();

        public int TotalMusketVolleys { get; private set; }
        public int TotalHandgonneBursts { get; private set; }
        public int TotalCaracoleVolleys { get; private set; }
        public int TotalCanisterBlasts { get; private set; }
        public int TotalShellExplosions { get; private set; }
        public int TotalRicochetBounces { get; private set; }
        public int TotalSquareBraces { get; private set; }

        int nextSmokeId = 1;
        int nextMarkId = 1;

        public static bool IsOrientalFamily(string family)
        {
            if (string.IsNullOrEmpty(family)) return false;
            return family.Equals("Huaxia", StringComparison.OrdinalIgnoreCase)
                || family.Equals("Japan", StringComparison.OrdinalIgnoreCase)
                || family.Equals("Manzhou", StringComparison.OrdinalIgnoreCase)
                || family.Equals("Korea", StringComparison.OrdinalIgnoreCase)
                || family.Equals("Mongol", StringComparison.OrdinalIgnoreCase)
                || family.Equals("Vietnam", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Automatically picks the historical battlefield era from technology progress & corps composition.
        /// Classic early eras stay 100% classic; gunpowder eras unleash Age of Discovery / Line-Infantry armies!
        /// </summary>
        public static RtsBattleEra DetectEra(Realm atkRealm, Realm defRealm, CorpsData atkCorps, CorpsData defCorps)
        {
            int tA = atkRealm?.Capital != null ? TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(atkRealm.Capital))
                : (atkRealm?.Culture != null ? TechnologySystem.GetEraTier(atkRealm.Culture.Name) : 0);
            int tD = defRealm?.Capital != null ? TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(defRealm.Capital))
                : (defRealm?.Culture != null ? TechnologySystem.GetEraTier(defRealm.Culture.Name) : 0);
            int maxTier = Math.Max(tA, tD);
            bool hasGunCorps = IsGunpowderCorps(atkCorps) || IsGunpowderCorps(defCorps);
            bool hasRifleCorps = (atkCorps != null && atkCorps.arm == (int)CorpsArmSystem.Arm.Rifle)
                || (defCorps != null && defCorps.arm == (int)CorpsArmSystem.Arm.Rifle);

            if (maxTier < 5 && !hasGunCorps) return RtsBattleEra.Classic;

            string fA = atkRealm != null ? Names.PeopleOf(atkRealm) : "";
            string fD = defRealm != null ? Names.PeopleOf(defRealm) : "";
            if (IsOrientalFamily(fA) != IsOrientalFamily(fD))
                return RtsBattleEra.EastVsWestGunpowder;
            if (maxTier >= 7 || hasRifleCorps)
                return RtsBattleEra.LineInfantry;
            return RtsBattleEra.AgeOfDiscovery;
        }

        static bool IsGunpowderCorps(CorpsData c)
        {
            if (c == null) return false;
            var a = (CorpsArmSystem.Arm)c.arm;
            return a == CorpsArmSystem.Arm.Musket || a == CorpsArmSystem.Arm.Rifle;
        }

        public string EraDisplayLabel => Era switch
        {
            RtsBattleEra.AgeOfDiscovery => "大航海火器会战",
            RtsBattleEra.LineInfantry => "排队枪毙线列会战",
            RtsBattleEra.EastVsWestGunpowder => "东西方火器大决战",
            _ => "全战实时野战"
        };

        void SpawnGunpowderArmy(int side, string realm, string family, uint rgb, int totalSoldiers, long corpsId, int realmId, RtsBattleEra era)
        {
            float dir = side == 0 ? -1f : 1f;
            int idBase = side == 0 ? 100 : 200;
            bool oriental = IsOrientalFamily(family);

            var sizes = Muster(totalSoldiers, true);

            // 8-regiment Grand Total War battle array positioned so ALL 16 regiments (including 3-gun rear artillery batteries!)
            // frame magnificently inside one sweeping panoramic Total War vista!
            if (oriental)
            {
                // --- EASTERN MING-QING & SENGOKU GUNPOWDER ARMY ---
                var center = RtsUnit.CreateGunpowder(idBase + 1, side, RtsWeaponClass.MatchlockTercio,
                    realm + " · 车营火器大方阵", realm, family, rgb, sizes[0], dir * 13.5f, 0.0f, true, corpsId, realmId);
                var leftLine = RtsUnit.CreateGunpowder(idBase + 2, side, RtsWeaponClass.OrientalMatchlock,
                    realm + " · 鸟铳三段击左营", realm, family, rgb, sizes[1], dir * 12.8f, 7.6f, true, corpsId, realmId);
                var rightLine = RtsUnit.CreateGunpowder(idBase + 3, side, RtsWeaponClass.OrientalHandgonne,
                    realm + " · 神机三眼铳右营", realm, family, rgb, sizes[2], dir * 12.2f, -7.6f, true, corpsId, realmId);
                var van = RtsUnit.CreateGunpowder(idBase + 4, side, RtsWeaponClass.RifleSkirmisher,
                    realm + " · 前锋鸟铳散兵营", realm, family, rgb, sizes[3], dir * 7.8f, side == 0 ? 3.2f : -3.2f, true, corpsId, realmId);
                var cavN = RtsUnit.CreateGunpowder(idBase + 5, side, RtsWeaponClass.DragoonCarbine,
                    realm + " · 关宁三眼铳铁骑", realm, family, rgb, sizes[4], dir * 14.5f, 14.4f, true, corpsId, realmId);
                cavN.FlankWaySign = 1;
                var cavS = RtsUnit.CreateGunpowder(idBase + 6, side, RtsWeaponClass.CaracolePistolier,
                    realm + " · 火器轻骑半回旋营", realm, family, rgb, sizes[5], dir * 14.5f, -14.4f, true, corpsId, realmId);
                cavS.FlankWaySign = -1;
                var art1 = RtsUnit.CreateGunpowder(idBase + 7, side, RtsWeaponClass.FolangjiBreechCannon,
                    realm + " · 佛朗机子母炮连", realm, family, rgb, sizes[6], dir * 21.2f, 5.4f, true, corpsId, realmId);
                var art2Weapon = era == RtsBattleEra.AgeOfDiscovery ? RtsWeaponClass.HowitzerMortar : RtsWeaponClass.HongyiHeavyCannon;
                string art2Name = art2Weapon == RtsWeaponClass.HongyiHeavyCannon ? " · 红衣大炮重炮连" : " · 戚家军虎蹲臼炮连";
                var art2 = RtsUnit.CreateGunpowder(idBase + 8, side, art2Weapon,
                    realm + art2Name, realm, family, rgb, sizes[7], dir * 22.0f, -5.6f, true, corpsId, realmId);

                AddGunpowderArmyUnits(side, center, leftLine, rightLine, van, cavN, cavS, art1, art2);
            }
            else
            {
                // --- WESTERN AGE-OF-DISCOVERY & NAPOLEONIC LINE-INFANTRY ARMY ---
                bool discoveryHeavy = era == RtsBattleEra.AgeOfDiscovery;
                var centerW = era == RtsBattleEra.LineInfantry ? RtsWeaponClass.FlintlockLine : RtsWeaponClass.MatchlockTercio;
                string centerName = centerW == RtsWeaponClass.MatchlockTercio ? " · 西班牙火绳大方阵" : " · 近卫燧发线列中军";
                var center = RtsUnit.CreateGunpowder(idBase + 1, side, centerW,
                    realm + centerName, realm, family, rgb, sizes[0], dir * 13.5f, 0.0f, false, corpsId, realmId);
                var leftLine = RtsUnit.CreateGunpowder(idBase + 2, side, RtsWeaponClass.FlintlockLine,
                    realm + " · 燧发线列第一团", realm, family, rgb, sizes[1], dir * 12.6f, 7.8f, false, corpsId, realmId);
                leftLine.FireDrill = RtsFireDrill.FireByRank;
                var rightW = discoveryHeavy ? RtsWeaponClass.MatchlockTercio : RtsWeaponClass.FlintlockLine;
                var rightLine = RtsUnit.CreateGunpowder(idBase + 3, side, rightW,
                    realm + (discoveryHeavy ? " · 火绳枪右翼方阵" : " · 燧发线列第二团"), realm, family, rgb, sizes[2], dir * 12.6f, -7.8f, false, corpsId, realmId);
                if (rightW == RtsWeaponClass.FlintlockLine) rightLine.FireDrill = RtsFireDrill.PlatoonRipple;
                var van = RtsUnit.CreateGunpowder(idBase + 4, side, RtsWeaponClass.RifleSkirmisher,
                    realm + " · 轻步兵散兵营", realm, family, rgb, sizes[3], dir * 7.6f, side == 0 ? -3.2f : 3.2f, false, corpsId, realmId);
                var cavN = RtsUnit.CreateGunpowder(idBase + 5, side, RtsWeaponClass.CaracolePistolier,
                    realm + " · 胸甲手枪火枪骑", realm, family, rgb, sizes[4], dir * 14.5f, 14.6f, false, corpsId, realmId);
                cavN.FlankWaySign = 1;
                var cavSW = discoveryHeavy ? RtsWeaponClass.DragoonCarbine : RtsWeaponClass.ShockCavalry;
                var cavS = RtsUnit.CreateGunpowder(idBase + 6, side, cavSW,
                    realm + (cavSW == RtsWeaponClass.DragoonCarbine ? " · 龙骑兵卡宾骑团" : " · 胸甲重骑突击团"),
                    realm, family, rgb, sizes[5], dir * 14.5f, -14.6f, false, corpsId, realmId);
                cavS.FlankWaySign = -1;
                var art1 = RtsUnit.CreateGunpowder(idBase + 7, side, RtsWeaponClass.FieldCannon,
                    realm + " · 12磅野战加农炮连", realm, family, rgb, sizes[6], dir * 21.4f, 5.6f, false, corpsId, realmId);
                var art2 = RtsUnit.CreateGunpowder(idBase + 8, side, RtsWeaponClass.HowitzerMortar,
                    realm + " · 重型榴弹臼炮连", realm, family, rgb, sizes[7], dir * 22.2f, -5.6f, false, corpsId, realmId);

                AddGunpowderArmyUnits(side, center, leftLine, rightLine, van, cavN, cavS, art1, art2);
            }
        }

        void AddGunpowderArmyUnits(int side, params RtsUnit[] batch)
        {
            for (int i = 0; i < batch.Length; i++)
            {
                var u = batch[i];
                if (u.SoldiersMax == 0) continue;
                Units.Add(u);
                if (u.Arm == RtsArmType.Artillery)
                {
                    float initFrac = side == 0
                        ? (i == batch.Length - 2 ? 0.78f : 0.56f)
                        : (i == batch.Length - 2 ? 0.64f : 0.42f);
                    Batteries[u.UnitId] = new RtsArtilleryBatteryFsm(u, initFrac);
                }
            }
        }

        // =========================================================================
        //  1. GUNPOWDER INFANTRY AI (Line Volley / Fire-by-Rank / Platoon / Square / Tercio / Skirmish / Three-Eyed Handgonne)
        // =========================================================================
        void TickFirearmInfantry(RtsUnit u, RtsTacticalOrder order, float dt)
        {
            u.ChargeMomentum = 0f;

            // Handle ongoing multi-tube burst (东方三眼铳 三管连射!)
            if (u.BurstRemaining > 0)
            {
                u.BurstTimer -= dt;
                if (u.BurstTimer <= 0f)
                {
                    var burstTarget = FindUnit(u.TargetUnitId);
                    if (burstTarget != null && burstTarget.IsAlive)
                        DischargeFirearmVolley(u, burstTarget, isBurstFollowup: true);
                    u.BurstRemaining--;
                    u.BurstTimer = 0.22f;
                }
            }

            // 1. Auto Hollow Square vs Charging/Approaching Cavalry (空心防骑方阵 — Classic Napoleon/Empire Total War rock-paper-scissors!)
            //    Note: Spanish Tercio & Ming War-Wagon Cheying already resist cavalry natively with their central pike core!
            var cavThreat = FindApproachingEnemyCavalry(u, 11.8f);
            bool inMeleeNow = HasEnemyWithin(u, 2.2f);
            bool canSquare = u.Weapon is RtsWeaponClass.FlintlockLine or RtsWeaponClass.OrientalMatchlock;
            if (canSquare && cavThreat != null && !inMeleeNow && u.Cohesion >= 38f && u.FireDrill != RtsFireDrill.BayonetCharge)
            {
                if (u.Formation != RtsFormation.Square)
                {
                    u.Formation = RtsFormation.Square;
                    TotalSquareBraces++;
                    LastTacticalEvent = $"{u.Name} 遇敌骑逼近，迅速结成【空心防骑方阵】枪林拒马！";
                }
                u.Action = RtsUnitAction.Bracing;
                float cdx = cavThreat.X - u.X, cdz = cavThreat.Z - u.Z;
                u.FacingX = cdx; u.FacingZ = cdz; Normalize(ref u.FacingX, ref u.FacingZ);
                // Hollow square STILL fires 360-degree muskets at the oncoming horsemen!
                float cdist = (float)Math.Sqrt(cdx * cdx + cdz * cdz);
                if (u.Ammo > 0 && cdist <= u.Range * 0.85f)
                {
                    u.ReloadTimer += dt * 0.85f;
                    if (u.ReloadTimer >= u.ReloadSeconds)
                    {
                        u.ReloadTimer = 0f;
                        DischargeFirearmVolley(u, cavThreat, isBurstFollowup: false);
                    }
                }
                return;
            }
            if (canSquare && u.Formation == RtsFormation.Square && cavThreat == null && u.StateAge > 2.0f)
            {
                u.Formation = RtsFormation.Line;
            }

            // 2. Light Infantry Skirmisher Kiting (散兵线灵活后撤拉射!)
            if (u.Weapon == RtsWeaponClass.RifleSkirmisher && u.Ammo > 0 && !inMeleeNow)
            {
                var closeThreat = NearestEnemy(u, 8.8f);
                if (closeThreat != null)
                {
                    float tdx = closeThreat.X - u.X, tdz = closeThreat.Z - u.Z;
                    float tdist = (float)Math.Sqrt(tdx * tdx + tdz * tdz);
                    if (tdist > 2.4f && tdist < 8.8f)
                    {
                        float awayX = -tdx / Math.Max(0.01f, tdist);
                        float awayZ = -tdz / Math.Max(0.01f, tdist);
                        float backX = u.Side == 0 ? -1f : 1f;
                        float destX = ClampArenaX(u.X + (awayX * 0.65f + backX * 0.55f) * 4.5f);
                        float destZ = ClampArenaZ(u.Z + awayZ * 3.8f);
                        if (u.Action != RtsUnitAction.Skirmishing) TotalSkirmishes++;
                        u.Action = RtsUnitAction.Skirmishing;
                        StepMoveSteered(u, destX, destZ, u.Speed * 1.08f, dt, 0.3f);
                        u.ReloadTimer = Math.Min(u.ReloadSeconds * 0.94f, u.ReloadTimer + dt * 0.72f);
                        return;
                    }
                }
            }

            // 3. Pick optimal gunpowder target (counter-line, charging cavalry, wavering blocks)
            var enemy = PickGunpowderTarget(u, order);
            if (enemy == null) { u.Action = RtsUnitAction.Idle; return; }
            u.TargetUnitId = enemy.UnitId;
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);

            // 4. AI Decisive Bayonet / Handgonne-Club Charge!
            //    When enemy is wavering/disrupted at close range (< 10.5m) or out of ammo -> fix bayonets & charge home!
            bool autoBayonet = u.Weapon != RtsWeaponClass.RifleSkirmisher && u.Weapon != RtsWeaponClass.OrientalMatchlock
                && ((dist < 9.5f && (enemy.IsWavering || enemy.IsDisrupted) && u.Morale > 52f && Elapsed > 11f)
                    || (u.Ammo <= 0)
                    || (u.Weapon == RtsWeaponClass.OrientalHandgonne && dist < 5.2f && u.ReloadTimer < u.ReloadSeconds * 0.35f));

            if (autoBayonet || inMeleeNow)
            {
                if (autoBayonet && u.FireDrill != RtsFireDrill.BayonetCharge && dist > 2.4f)
                {
                    u.FireDrill = RtsFireDrill.BayonetCharge;
                    LastTacticalEvent = u.Weapon == RtsWeaponClass.OrientalHandgonne
                        ? $"{u.Name} 放完三眼铳，倒抡铁铳怒吼突阵！"
                        : $"{u.Name} 全军上刺刀，发起决定性刺刀冲锋！";
                }
                EngageGunpowderMelee(u, enemy, dt);
                return;
            }

            // 5. Advance to optimal firing line distance (keep disciplined firing standoff, don't blindly pile into melee!)
            float optimalRange = u.Weapon switch
            {
                RtsWeaponClass.RifleSkirmisher => u.Range * 0.86f,
                RtsWeaponClass.OrientalHandgonne => u.Range * 0.80f,
                RtsWeaponClass.MatchlockTercio => u.Range * 0.82f,
                _ => u.Range * 0.78f // Classic Napoleonic musket duel standoff (~17m)!
            };

            if (dist > optimalRange && order != RtsTacticalOrder.Hold)
            {
                u.Action = RtsUnitAction.Marching;
                // Keep marching into firing line while priming muskets!
                u.ReloadTimer = Math.Min(u.ReloadSeconds * 0.88f, u.ReloadTimer + dt * 0.62f);
                // Preserve lateral line lane so the army forms a sweeping Total War battle line instead of a blob!
                float laneZ = u.HomeZ * 0.55f + enemy.Z * 0.45f;
                float advanceX = u.X + (dx / Math.Max(0.01f, dist)) * 4.5f;
                StepMoveSteered(u, advanceX, laneZ, u.Speed * (u.Formation == RtsFormation.Tercio ? 0.86f : 1.0f), dt, 0.3f);
                return;
            }

            // 6. Halt, Dress Ranks & Execute Firearm Volley Drill!
            if (u.Ammo > 0 && dist <= u.Range)
            {
                u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
                float drillCadence = u.FireDrill switch
                {
                    RtsFireDrill.PlatoonRipple => 0.34f,   // Rapid rolling platoon fire left-to-right!
                    RtsFireDrill.FireByRank => 0.52f,      // Staggered 3-rank rotation (三段击 / 三排轮射)!
                    _ => 1.0f                              // Full regiment volley!
                };
                float effectiveInterval = Math.Max(0.55f, u.ReloadSeconds * drillCadence);
                float rate = (u.IsDisrupted ? 0.70f : 1.0f) * (u.HasPalisade && u.Action != RtsUnitAction.Marching ? 1.08f : 1.0f);
                u.ReloadTimer += dt * rate;
                u.Action = u.VolleyFlashAge < 0.32f
                    ? RtsUnitAction.VolleyFire
                    : (u.ReloadTimer >= effectiveInterval * 0.78f ? RtsUnitAction.Aiming : RtsUnitAction.Reloading);

                if (u.ReloadTimer >= effectiveInterval)
                {
                    u.ReloadTimer = 0f;
                    DischargeFirearmVolley(u, enemy, isBurstFollowup: false);
                }
                return;
            }

            u.Action = RtsUnitAction.Idle;
        }

        void DischargeFirearmVolley(RtsUnit u, RtsUnit enemy, bool isBurstFollowup)
        {
            if (u.Ammo <= 0) return;
            u.Ammo = Math.Max(0, u.Ammo - 1);
            u.VolleyFlashAge = 0f;
            u.Action = RtsUnitAction.VolleyFire;

            // Advance Fire-by-Rank / Platoon cycle
            if (u.FireDrill == RtsFireDrill.FireByRank)
            {
                u.ActiveFiringRank = (u.ActiveFiringRank + 1) % 3;
                u.ActivePlatoon = -1;
            }
            else if (u.FireDrill == RtsFireDrill.PlatoonRipple)
            {
                u.ActivePlatoon = (u.ActivePlatoon + 1) % 4;
                u.ActiveFiringRank = -1;
            }
            else
            {
                u.ActiveFiringRank = -1;
                u.ActivePlatoon = -1;
            }

            // Trigger 3-tube rapid burst on Oriental Three-Eyed Handgonne (三眼铳三管连射)!
            if (!isBurstFollowup && u.FireDrill == RtsFireDrill.TripleTubeBurst && u.Ammo >= 2)
            {
                u.BurstRemaining = 2;
                u.BurstTimer = 0.22f;
                TotalHandgonneBursts++;
                if (TotalHandgonneBursts % 3 == 1)
                    LastTacticalEvent = $"{u.Name} 举起三眼火铳，轰出震撼【三管连发齐射】！";
            }

            RtsProjectileKind pKind = u.Weapon switch
            {
                RtsWeaponClass.OrientalHandgonne => RtsProjectileKind.HandgonneShot,
                RtsWeaponClass.CaracolePistolier => RtsProjectileKind.PistolShot,
                RtsWeaponClass.DragoonCarbine => u.IsOriental ? RtsProjectileKind.HandgonneShot : RtsProjectileKind.PistolShot,
                _ => RtsProjectileKind.MusketBall
            };

            float dmgScale = u.FireDrill switch
            {
                RtsFireDrill.PlatoonRipple => 0.44f,
                RtsFireDrill.FireByRank => 0.62f,
                RtsFireDrill.TripleTubeBurst => 0.56f,
                _ => 1.05f
            };
            int pellets = u.FireDrill switch
            {
                RtsFireDrill.PlatoonRipple => 5,
                RtsFireDrill.FireByRank => 8,
                RtsFireDrill.TripleTubeBurst => 7,
                RtsFireDrill.CaracoleWheel => 6,
                _ => 11
            };

            if (u.IsFirearmCavalry)
            {
                TotalCaracoleVolleys++;
                if (TotalCaracoleVolleys % 3 == 1)
                    LastTacticalEvent = $"{u.Name} 执行【半回旋战术】纵马齐射，随即弧线撤回装填！";
            }
            else
            {
                TotalMusketVolleys++;
                TotalArrowVolleys++; // Keeps universal ranged telemetry alive
                if (TotalMusketVolleys % 4 == 1)
                {
                    LastTacticalEvent = u.FireDrill switch
                    {
                        RtsFireDrill.FireByRank => u.IsOriental
                            ? $"{u.Name} 展开【明军鸟铳三段击】，三列轮番跪射弹如雨下！"
                            : $"{u.Name} 执行【三排轮射 Fire by Rank】，前排跪射齐鸣硝烟蔽日！",
                        RtsFireDrill.PlatoonRipple => $"{u.Name} 展开【排枪波浪轮射】，火舌从左至右连绵不绝！",
                        _ => $"{u.Name} 全排火枪轰然齐射，白烟滚滚压向敌阵！"
                    };
                }
            }

            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            float flight = Math.Max(0.18f, Math.Min(0.46f, dist / 62f));

            Launch(new RtsProjectile
            {
                Id = nextProjId++,
                SourceUnitId = u.UnitId,
                TargetUnitId = enemy.UnitId,
                Side = u.Side,
                Kind = pKind,
                StartX = u.X + u.FacingX * 0.9f,
                StartZ = u.Z + u.FacingZ * 0.9f,
                TargetX = enemy.X + (NextRand() - 0.5f) * 1.4f,
                TargetZ = enemy.Z + (NextRand() - 0.5f) * 1.4f,
                Duration = flight,
                ArcHeight = 0.28f, // Flat high-velocity lead-ball trajectory!
                Damage = u.Attack * dmgScale,
                ArmorPiercing = true, // Black-powder firearms punch right through plate armor!
                SplashRadius = 2.4f,
                PelletCount = pellets,
                VolleyRank = u.ActiveFiringRank,
                VolleyPlatoon = u.ActivePlatoon,
                VisualScale = 1f
            });

            // Spawn a rolling translucent black-powder smoke bank along the firing line frontage!
            SpawnVolleySmokeBank(u, u.FireDrill == RtsFireDrill.PlatoonRipple ? 3 : 5, isHeavyCannon: false);
        }

        // =========================================================================
        //  2. FIREARM CAVALRY AI (Caracole Pistoliers / Reiters & Guanning Dragoons!)
        // =========================================================================
        void TickFirearmCavalry(RtsUnit u, RtsTacticalOrder order, float dt)
        {
            var enemy = PickGunpowderTarget(u, order);
            var routingPrey = FindNearestRoutingEnemy(u, 18f);
            if (enemy == null && routingPrey != null) enemy = routingPrey;
            if (enemy == null) { u.Action = RtsUnitAction.Idle; return; }
            u.TargetUnitId = enemy.UnitId;

            // If out of ammo or hunting routing/skirmisher/artillery prey with clean charge lane -> switch to Saber Charge!
            bool switchToSaber = u.Ammo <= 0
                || enemy.Action == RtsUnitAction.Routing
                || (enemy.Arm == RtsArmType.Artillery && Distance(u, enemy) < 12f)
                || (enemy.Weapon == RtsWeaponClass.RifleSkirmisher && Distance(u, enemy) < 11f);

            if (switchToSaber && enemy.Formation != RtsFormation.Square && enemy.Formation != RtsFormation.Tercio)
            {
                u.Formation = RtsFormation.Wedge;
                TickCavalry(u, order, dt);
                return;
            }

            // Classic 16th-17th Century CARACOLE (半回旋骑射战术):
            //   Stage 0: Trot swiftly around the wing to pistol/carbine standoff (10.5..14.5m)
            //   Stage 1: Level wheel-lock pistols / three-eyed handgonnes & unleash mounted volley
            //   Stage 2: Wheel smoothly in a curved flank arc back ~9m to reload safely outside pike/bayonet reach!
            u.Formation = RtsFormation.Caracole;
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);

            if (u.CaracoleStage == 2)
            {
                u.CaracoleTimer -= dt;
                u.ReloadTimer = Math.Min(u.ReloadSeconds, u.ReloadTimer + dt * 1.05f);
                u.Action = RtsUnitAction.CaracoleWheelBack;
                StepMoveSteered(u, u.CaracoleAnchorX, u.CaracoleAnchorZ, u.Speed * 1.04f, dt, 0.8f);
                if (u.CaracoleTimer <= 0f && u.ReloadTimer >= u.ReloadSeconds * 0.88f)
                {
                    u.CaracoleStage = 0;
                    u.CaracoleTimer = 0f;
                }
                return;
            }

            // Stage 0 -> Approach firing arc on enemy flank!
            float standOff = u.Range * 0.78f;
            if (dist > standOff)
            {
                u.Action = RtsUnitAction.CaracoleAdvance;
                u.ReloadTimer = Math.Min(u.ReloadSeconds, u.ReloadTimer + dt * 0.75f);
                // Curve slightly toward our wing sign so cavalry naturally sweeps flanks like real Reiters/Dragoons!
                float perpX = -dz / Math.Max(0.01f, dist) * u.FlankWaySign;
                float perpZ = dx / Math.Max(0.01f, dist) * u.FlankWaySign;
                float goalX = ClampArenaX(enemy.X - (dx / Math.Max(0.01f, dist)) * (standOff * 0.82f) + perpX * 3.8f);
                float goalZ = ClampArenaZ(enemy.Z - (dz / Math.Max(0.01f, dist)) * (standOff * 0.82f) + perpZ * 3.8f);
                StepMoveSteered(u, goalX, goalZ, u.Speed * 1.08f, dt, 0.5f);
                return;
            }

            // Stage 1 -> In firing range: wheel broadside, fire mounted volley, then immediately peel back!
            u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
            u.ReloadTimer += dt;
            u.Action = u.ReloadTimer >= u.ReloadSeconds * 0.8f ? RtsUnitAction.VolleyFire : RtsUnitAction.CaracoleAdvance;

            if (u.ReloadTimer >= u.ReloadSeconds && u.Ammo > 0)
            {
                u.ReloadTimer = 0f;
                DischargeFirearmVolley(u, enemy, isBurstFollowup: false);

                // Compute smooth curved Caracole wheel-back pivot away from enemy & toward flank!
                float backX = -u.FacingX;
                float backZ = -u.FacingZ;
                float wingX = -u.FacingZ * u.FlankWaySign;
                float wingZ = u.FacingX * u.FlankWaySign;
                u.CaracoleAnchorX = ClampArenaX(u.X + backX * 8.2f + wingX * 5.2f);
                u.CaracoleAnchorZ = ClampArenaZ(u.Z + backZ * 8.2f + wingZ * 5.2f);
                u.CaracoleStage = 2;
                u.CaracoleTimer = 2.15f;
            }
        }

        // =========================================================================
        //  3. UPGRADED GUNPOWDER ARTILLERY (Multi-Gun Batteries, Bouncing Roundshot, Canister & Explosive Mortar Shells!)
        // =========================================================================
        void TickGunpowderArtillery(RtsUnit u, RtsArtilleryBatteryFsm bat, RtsTacticalOrder order, float dt)
        {
            bool engaged = HasEnemyWithin(u, 2.5f);
            var enemy = PickGunpowderTarget(u, order);
            if (enemy == null)
            {
                bat.Tick(dt, false, engaged);
                return;
            }
            u.TargetUnitId = enemy.UnitId;
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);

            // Auto-select historical ammunition type based on artillery class & enemy threat distance!
            RtsArtilleryAmmo chosen = u.ArtilleryAmmo;
            if (chosen == RtsArtilleryAmmo.Auto)
            {
                if (u.Weapon == RtsWeaponClass.HowitzerMortar)
                    chosen = dist < 16f ? RtsArtilleryAmmo.Canister : RtsArtilleryAmmo.ExplosiveShell;
                else
                    chosen = dist < 21.5f ? RtsArtilleryAmmo.Canister : RtsArtilleryAmmo.Roundshot;
            }
            u.LastFiredAmmo = chosen;

            bool wasRouting = u.Action == RtsUnitAction.Routing;
            bat.Tick(dt, dist <= u.Range, engaged);
            if (!wasRouting && u.Action == RtsUnitAction.Routing) OnRegimentBroken(u);

            if (!bat.JustFiredThisTick) return;

            TotalCannonSalvos++;
            int guns = Math.Max(1, Math.Min(3, u.GunCount));
            float rightX = -u.FacingZ, rightZ = u.FacingX;

            if (chosen == RtsArtilleryAmmo.Canister)
            {
                TotalCanisterBlasts++;
                LastTacticalEvent = $"{u.Name} 装填【近距霰弹 Canister】近距齐轰，铁砂暴雨撕碎冲锋敌阵！";
                for (int g = 0; g < guns; g++)
                {
                    float lat = (g - (guns - 1) * 0.5f) * 2.4f;
                    float sx = u.X + rightX * lat + u.FacingX * 1.4f;
                    float sz = u.Z + rightZ * lat + u.FacingZ * 1.4f;
                    Launch(new RtsProjectile
                    {
                        Id = nextProjId++,
                        SourceUnitId = u.UnitId,
                        TargetUnitId = enemy.UnitId,
                        Side = u.Side,
                        Kind = RtsProjectileKind.CanisterShot,
                        StartX = sx, StartZ = sz,
                        TargetX = enemy.X + (NextRand() - 0.5f) * 2.8f,
                        TargetZ = enemy.Z + (NextRand() - 0.5f) * 2.8f,
                        Duration = 0.24f + g * 0.03f,
                        ArcHeight = 0.25f,
                        Damage = u.Attack * (1.28f / guns) * 1.45f, // Lethal close-range shotgun shred!
                        ArmorPiercing = true,
                        SplashRadius = 4.2f,
                        PelletCount = 12,
                        VisualScale = 1.1f
                    });
                }
            }
            else if (chosen == RtsArtilleryAmmo.ExplosiveShell)
            {
                LastTacticalEvent = u.IsOriental
                    ? $"{u.Name} 仰角齐射【开花爆破榴弹】，拖曳导火索火星越阵轰炸！"
                    : $"{u.Name} 高抛齐射【爆破开花榴弹 Explosive Shell】，直落敌军方阵！";
                for (int g = 0; g < guns; g++)
                {
                    float lat = (g - (guns - 1) * 0.5f) * 2.6f;
                    float sx = u.X + rightX * lat + u.FacingX * 1.2f;
                    float sz = u.Z + rightZ * lat + u.FacingZ * 1.2f;
                    Launch(new RtsProjectile
                    {
                        Id = nextProjId++,
                        SourceUnitId = u.UnitId,
                        TargetUnitId = enemy.UnitId,
                        Side = u.Side,
                        Kind = RtsProjectileKind.ExplosiveShell,
                        StartX = sx, StartZ = sz,
                        TargetX = enemy.X + (NextRand() - 0.5f) * 3.4f,
                        TargetZ = enemy.Z + (NextRand() - 0.5f) * 3.4f,
                        Duration = Math.Max(0.95f, Math.Min(1.65f, dist / 24f)) + g * 0.07f,
                        ArcHeight = Math.Max(6.4f, dist * 0.28f), // Dramatic high parabolic mortar arc over friendly lines!
                        Damage = u.Attack * (1.18f / guns) * 1.25f,
                        ArmorPiercing = true,
                        SplashRadius = 4.6f,
                        PelletCount = 1,
                        VisualScale = 1.35f
                    });
                }
            }
            else
            {
                // Grazing Bouncing Roundshot (实心跳弹) — skips 2..3 times carving lines through deep blocks & squares!
                int bounces = u.Weapon == RtsWeaponClass.HongyiHeavyCannon ? 3 : 2;
                float perGunDmg = u.Attack * (u.Weapon == RtsWeaponClass.FolangjiBreechCannon ? 0.58f : 0.62f);
                if (TotalCannonSalvos % 3 == 1)
                    LastTacticalEvent = u.Weapon == RtsWeaponClass.HongyiHeavyCannon
                        ? $"{u.Name} 轰出重型实心铁弹，贴地【连续跳弹】犁穿敌军方阵！"
                        : u.Weapon == RtsWeaponClass.FolangjiBreechCannon
                            ? $"{u.Name} 急速换装子铳，连射高速实心跳弹压制敌军！"
                            : $"{u.Name} 齐射【12磅实心跳弹 Roundshot】，炮弹贴地弹跳横扫纵深！";

                for (int g = 0; g < guns; g++)
                {
                    float lat = (g - (guns - 1) * 0.5f) * 2.5f;
                    float sx = u.X + rightX * lat + u.FacingX * 1.5f;
                    float sz = u.Z + rightZ * lat + u.FacingZ * 1.5f;
                    // Aim first touch slightly short of enemy center so the grazing bounce ploughs RIGHT through their ranks!
                    float shortFrac = 0.88f + NextRand() * 0.14f;
                    float tx = sx + (enemy.X - sx) * shortFrac + (NextRand() - 0.5f) * 2.2f;
                    float tz = sz + (enemy.Z - sz) * shortFrac + (NextRand() - 0.5f) * 2.2f;
                    Launch(new RtsProjectile
                    {
                        Id = nextProjId++,
                        SourceUnitId = u.UnitId,
                        TargetUnitId = enemy.UnitId,
                        Side = u.Side,
                        Kind = RtsProjectileKind.Cannonball,
                        StartX = sx, StartZ = sz,
                        TargetX = tx, TargetZ = tz,
                        Duration = Math.Max(0.42f, Math.Min(0.88f, dist / 46f)) + g * 0.05f,
                        ArcHeight = 1.65f,
                        Damage = perGunDmg,
                        ArmorPiercing = true,
                        BouncesRemaining = bounces,
                        BounceIndex = 0,
                        SplashRadius = 2.8f,
                        PelletCount = 1,
                        VisualScale = u.Weapon == RtsWeaponClass.HongyiHeavyCannon ? 1.65f : 1.35f
                    });
                }
            }

            // Huge thunderous artillery smoke cloud billowing across the battery!
            SpawnVolleySmokeBank(u, guns * 2 + 1, isHeavyCannon: true);
        }

        void EngageGunpowderMelee(RtsUnit u, RtsUnit enemy, float dt)
        {
            float dx = enemy.X - u.X, dz = enemy.Z - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist > 2.0f)
            {
                u.Action = u.FireDrill == RtsFireDrill.BayonetCharge ? RtsUnitAction.BayonetAssault : RtsUnitAction.Charging;
                u.ChargeMomentum = Math.Min(0.75f, u.ChargeMomentum + dt * 0.42f);
                StepMoveSteered(u, enemy.X, enemy.Z, u.Speed * 1.20f, dt, 1.65f);
                return;
            }
            u.Action = u.IsDisrupted ? RtsUnitAction.Disrupted : RtsUnitAction.Melee;
            if (CountEnemiesWithin(u, 2.5f) <= 1)
            {
                u.FacingX = dx; u.FacingZ = dz; Normalize(ref u.FacingX, ref u.FacingZ);
            }
            if (u.AttackCooldown <= 0f)
            {
                u.AttackCooldown = 1.05f * (u.IsDisrupted ? 1.25f : 1f);
                EvaluateFlankArc(u, enemy, out bool flank, out bool rear);
                float meleeMul = u.Weapon switch
                {
                    RtsWeaponClass.MatchlockTercio => enemy.Arm == RtsArmType.Cavalry ? 1.65f : 1.05f,
                    RtsWeaponClass.OrientalHandgonne => 1.15f, // Heavy iron club barrels in close quarters!
                    RtsWeaponClass.FlintlockLine => 1.08f + u.ChargeMomentum * 0.45f, // Socket bayonet shock!
                    RtsWeaponClass.RifleSkirmisher => 0.62f,
                    _ => 0.85f
                };
                u.ChargeMomentum = 0f;
                bool wasRouting = enemy.Action == RtsUnitAction.Routing;
                Strike(u,enemy,u.Attack * meleeMul, flank, false,
                    cohesionShock: rear ? 15f : (flank ? 10f : 4.5f),
                    extraMoraleShock: rear ? 7f : (flank ? 3.5f : 1.2f),
                    rearAttack: rear, shockDirX: dx / Math.Max(0.01f, dist), shockDirZ: dz / Math.Max(0.01f, dist));
                TotalMeleeHits++;
                if (flank || rear) TotalFlankHits++;
                if (!wasRouting && enemy.Action == RtsUnitAction.Routing) OnRegimentBroken(enemy);

            }
        }

        RtsUnit PickGunpowderTarget(RtsUnit u, RtsTacticalOrder order)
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

                if (order == RtsTacticalOrder.FocusArtillery && e.Arm == RtsArmType.Artillery) score *= 0.35f;

                if (u.IsHeavyArtillery)
                {
                    // Artillery LOVES shredding packed Hollow Squares & Tercios (classic Napoleonic counter!)
                    if (e.Formation == RtsFormation.Square) score *= 0.45f;
                    else if (e.Formation == RtsFormation.Tercio) score *= 0.58f;
                    else if (e.Formation == RtsFormation.Skirmish) score *= 1.55f; // Loose skirmishers resist cannon fire
                    else if (e.IsFirearmInfantry) score *= 0.72f;
                }
                else if (u.IsFirearmCavalry)
                {
                    if (e.Arm == RtsArmType.Artillery) score *= 0.48f;
                    else if (e.Weapon == RtsWeaponClass.RifleSkirmisher) score *= 0.54f;
                    else if (e.Formation == RtsFormation.Tercio || e.Formation == RtsFormation.Square)
                        score *= 0.78f; // Caracole pistoliers specifically harass slow pike blocks from pistol range!
                }
                else if (u.Weapon == RtsWeaponClass.RifleSkirmisher)
                {
                    if (e.Weapon == RtsWeaponClass.FlintlockLine || e.Weapon == RtsWeaponClass.OrientalMatchlock) score *= 0.68f;
                    else if (e.Arm == RtsArmType.Artillery) score *= 0.74f;
                }
                else if (u.IsFirearmInfantry)
                {
                    if (e.Arm == RtsArmType.Cavalry && dist < 13f) score *= 0.62f;
                    if (e.IsWavering || e.IsDisrupted) score *= 0.72f;
                    if (Math.Abs(e.Z - u.Z) < 7f) score *= 0.78f; // Engage opposing battle-line counterpart directly ahead!
                }

                score*=Priority(u,e,dist);
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        // =========================================================================
        //  4. ENHANCED PROJECTILE IMPACT: RICHOCHET BOUNCES, CANISTER, EXPLOSIVE SHELLS & MUSKET VOLLEYS
        // =========================================================================
        void ApplyEnhancedProjectileImpact(RtsProjectile p)
        {
            RtsUnit shooter = FindUnit(p.SourceUnitId);
            bool isCannon = p.Kind == RtsProjectileKind.Cannonball;
            bool isShell = p.Kind == RtsProjectileKind.ExplosiveShell;
            bool isCanister = p.Kind == RtsProjectileKind.CanisterShot;
            bool isFirearm = p.Kind is RtsProjectileKind.MusketBall or RtsProjectileKind.HandgonneShot or RtsProjectileKind.PistolShot;

            float splash = p.SplashRadius > 0.1f
                ? p.SplashRadius
                : (isShell ? 4.6f : isCanister ? 4.0f : isCannon ? 2.75f : isFirearm ? 2.35f : 1.65f);

            float dirX = p.TargetX - p.StartX, dirZ = p.TargetZ - p.StartZ;
            Normalize(ref dirX, ref dirZ);

            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.IsAlive || u.Side == p.Side) continue;
                float dx = u.X - p.TargetX, dz = u.Z - p.TargetZ;
                if (dx * dx + dz * dz > splash * splash) continue;

                // Formation vulnerability multipliers (Authentic Napoleonic Rock-Paper-Scissors!)
                float formMul = 1f;
                if (u.Formation == RtsFormation.Skirmish && (isCannon || isShell || isFirearm))
                    formMul = 0.58f; // Loose skirmish line resists volleys & artillery!
                else if (u.Formation == RtsFormation.Square && (isCannon || isShell))
                    formMul = 1.75f; // Packed hollow square gets massacred by roundshot & shells!
                else if (u.Formation == RtsFormation.Tercio && (isCannon || isShell))
                    formMul = 1.32f;

                float cohHit = isShell ? 32f : isCanister ? 34f : isCannon ? 24f
                    : p.Kind == RtsProjectileKind.HandgonneShot ? 13f : isFirearm ? 9.5f : 5.5f;
                float morHit = isShell ? 18f : isCanister ? 19f : isCannon ? 13f
                    : p.Kind == RtsProjectileKind.HandgonneShot ? 8.5f : isFirearm ? 6.0f : 2.5f;

                bool wasRouting = u.Action == RtsUnitAction.Routing;
                int before=u.SoldiersAlive;
                u.ApplyDamage(p.Damage * formMul, false, p.ArmorPiercing,
                    cohesionShock: cohHit * formMul, extraMoraleShock: morHit * formMul,
                    rearAttack: false, shockDirX: dirX, shockDirZ: dirZ);
                PayMissileLoss(shooter,u,p,before);

                // Canister close-range physical knockback!
                if (isCanister && u.IsAlive)
                {
                    u.X = ClampArenaX(u.X + dirX * 0.75f);
                    u.Z = ClampArenaZ(u.Z + dirZ * 0.75f);
                }

                if (!wasRouting && u.Action == RtsUnitAction.Routing)
                {
                    OnRegimentBroken(u);
                }
                else if ((isCannon || isShell || isCanister) && u.IsDisrupted && u.DesertionCooldown <= 0f && u.SoldiersAlive > 4)
                {
                    SpawnDesertersFrom(u, isShell || isCanister ? 2 : 1,
                        isShell ? $"开花榴弹在 {u.Name} 阵中炸裂，惊恐士兵四散奔逃！"
                        : isCanister ? $"近距霰弹撕碎 {u.Name} 前排，士气动摇出现逃兵！"
                        : $"炮火轰散 {u.Name} 阵型，惊恐士兵开始溃逃！");
                    u.DesertionCooldown = 2.0f;
                }
            }

            // Ground Scars, Blast Smoke & Cannonball Ricochet Physics (跳弹)!
            if (isShell)
            {
                TotalShellExplosions++;
                AddGroundMark(RtsGroundMarkKind.Crater, p.TargetX, p.TargetZ, NextRand() * 360f, 1.35f + NextRand() * 0.35f, 0, false);
                SpawnSmokeCloud(p.TargetX, 0.35f, p.TargetZ, dirX * 0.4f, 0.95f, dirZ * 0.4f, 1.1f, 3.8f, 4.6f, warmGlow: 1.0f, darkBlast: true);
                SpawnSmokeCloud(p.TargetX + 0.8f, 0.25f, p.TargetZ - 0.6f, 0.6f, 0.72f, 0.3f, 0.9f, 2.9f, 3.9f, warmGlow: 0.7f, darkBlast: true);
            }
            else if (isCannon)
            {
                float yawDeg = (float)(Math.Atan2(dirX, dirZ) * (180.0 / Math.PI));
                AddGroundMark(RtsGroundMarkKind.RicochetGouge, p.TargetX, p.TargetZ, yawDeg, 1.05f, 0, false);
                SpawnSmokeCloud(p.TargetX, 0.22f, p.TargetZ, dirX * 0.8f, 0.48f, dirZ * 0.8f, 0.55f, 1.75f, 2.4f, warmGlow: 0.2f, darkBlast: true);

                // Spawn Grazing Ricochet Bounce! (Cannonball skips forward 7..9m tearing through deeper ranks!)
                if (p.BouncesRemaining > 0 && Math.Abs(p.TargetX) < ArenaHalfX - 2f && Math.Abs(p.TargetZ) < ArenaHalfZ - 2f)
                {
                    TotalRicochetBounces++;
                    float skipDist = (7.8f - p.BounceIndex * 1.4f) * (0.9f + NextRand() * 0.22f);
                    float nx = ClampArenaX(p.TargetX + dirX * skipDist);
                    float nz = ClampArenaZ(p.TargetZ + dirZ * skipDist + (NextRand() - 0.5f) * 1.1f);
                    Launch(new RtsProjectile
                    {
                        Id = nextProjId++,
                        SourceUnitId = p.SourceUnitId,
                        TargetUnitId = p.TargetUnitId,
                        Side = p.Side,
                        Kind = RtsProjectileKind.Cannonball,
                        StartX = p.TargetX, StartZ = p.TargetZ,
                        TargetX = nx, TargetZ = nz,
                        Duration = 0.26f + p.BounceIndex * 0.04f,
                        ArcHeight = Math.Max(0.45f, p.ArcHeight * 0.42f),
                        Damage = p.Damage * 0.66f,
                        ArmorPiercing = true,
                        BouncesRemaining = p.BouncesRemaining - 1,
                        BounceIndex = p.BounceIndex + 1,
                        SplashRadius = 2.35f,
                        PelletCount = 1,
                        VisualScale = p.VisualScale * 0.92f
                    });
                }
            }
            else if (isCanister)
            {
                SpawnSmokeCloud(p.TargetX, 0.25f, p.TargetZ, dirX * 1.1f, 0.55f, dirZ * 1.1f, 0.85f, 2.4f, 3.2f, warmGlow: 0.55f, darkBlast: false);
            }
        }

        // =========================================================================
        //  5. PERSISTENT DRIFTING BLACK-POWDER SMOKE BANKS & BATTLEGROUND MARKS
        // =========================================================================
        void SpawnVolleySmokeBank(RtsUnit u, int puffs, bool isHeavyCannon)
        {
            float rightX = -u.FacingZ, rightZ = u.FacingX;
            float span = isHeavyCannon ? Math.Max(2.2f, u.GunCount * 2.2f) : (u.Formation == RtsFormation.Line ? 5.6f : 3.2f);
            for (int k = 0; k < puffs; k++)
            {
                float frac = puffs <= 1 ? 0f : (k / (float)(puffs - 1) - 0.5f);
                float sx = u.X + rightX * (frac * span) + u.FacingX * (isHeavyCannon ? 1.8f : 1.15f) + (NextRand() - 0.5f) * 0.6f;
                float sz = u.Z + rightZ * (frac * span) + u.FacingZ * (isHeavyCannon ? 1.8f : 1.15f) + (NextRand() - 0.5f) * 0.6f;
                float vx = u.FacingX * (isHeavyCannon ? 1.15f : 0.72f) + 0.52f; // Gentle battlefield crosswind!
                float vz = u.FacingZ * (isHeavyCannon ? 1.15f : 0.72f) + 0.28f;
                float vy = isHeavyCannon ? 0.42f + NextRand() * 0.22f : 0.26f + NextRand() * 0.16f;
                float r0 = isHeavyCannon ? 0.72f : 0.44f;
                float r1 = isHeavyCannon ? (2.65f + NextRand() * 0.85f) : (1.75f + NextRand() * 0.65f);
                float life = isHeavyCannon ? (4.8f + NextRand() * 1.4f) : (3.9f + NextRand() * 1.3f);
                SpawnSmokeCloud(sx, isHeavyCannon ? 0.95f : 0.85f, sz, vx, vy, vz, r0, r1, life, warmGlow: isHeavyCannon ? 0.85f : 0.45f, darkBlast: false);
            }
        }

        void SpawnSmokeCloud(float x, float y, float z, float vx, float vy, float vz, float r0, float r1, float life, float warmGlow, bool darkBlast)
        {
            if (SmokeClouds.Count >= 110) SmokeClouds.RemoveAt(0);
            SmokeClouds.Add(new RtsSmokeCloud
            {
                Id = nextSmokeId++,
                X = x, Y = y, Z = z,
                VelX = vx, VelY = vy, VelZ = vz,
                Radius = r0,
                MaxRadius = r1,
                Age = 0f,
                Lifetime = life,
                WarmGlow = warmGlow,
                IsDarkBlast = darkBlast
            });
        }

        void TickSmokeClouds(float dt)
        {
            for (int i = SmokeClouds.Count - 1; i >= 0; i--)
            {
                var c = SmokeClouds[i];
                c.Age += dt;
                if (c.Age >= c.Lifetime) { SmokeClouds.RemoveAt(i); continue; }
                float drag = Math.Max(0.25f, 1f - c.Age * 0.22f);
                c.X += (c.VelX * drag + 0.32f) * dt; // Crosswind drifts smoke bank across the field!
                c.Y += c.VelY * drag * dt;
                c.Z += (c.VelZ * drag + 0.18f) * dt;
                float u = RtsUnit.Clamp01(c.Age / c.Lifetime);
                c.Radius = c.Radius + (c.MaxRadius - c.Radius) * Math.Min(1f, dt * 1.8f);
                c.WarmGlow = Math.Max(0f, c.WarmGlow - dt * 3.8f);
            }
        }

        void RecordCasualtiesIfAny(RtsUnit u)
        {
            // Only dismounted casualties can leave a person on the ground.
            // Hull losses and aircraft hits are represented by the impact effects.
            if (u.Domain != EeDomain.Land || u.EeSpec?.Archetype is EeVisualArchetype.ArmoredCarApc
                or EeVisualArchetype.MainBattleTank or EeVisualArchetype.HoverWarMech) return;
            int lost = Math.Max(0, u.SoldiersMax - u.SoldiersAlive);
            int targetMarks = lost / u.CasualtyMarkInterval;
            while (u.LastCasualtyMarkCount < targetMarks)
            {
                u.LastCasualtyMarkCount++;
                float ox = (NextRand() - 0.5f) * 3.6f;
                float oz = (NextRand() - 0.5f) * 3.6f;
                AddGroundMark(RtsGroundMarkKind.FallenCasualty, u.X + ox, u.Z + oz, NextRand() * 360f, 1f, u.TeamRgb, u.Arm == RtsArmType.Cavalry);
            }
        }

        RtsUnit FindApproachingEnemyCavalry(RtsUnit u, float maxRange)
        {
            RtsUnit best = null;
            float bestD2 = maxRange * maxRange;
            for (int i = 0; i < Units.Count; i++)
            {
                var e = Units[i];
                if (!e.IsCombatCapable || e.Side == u.Side || e.Arm != RtsArmType.Cavalry) continue;
                if (e.Action is not (RtsUnitAction.Charging or RtsUnitAction.Flanking or RtsUnitAction.CaracoleAdvance)) continue;
                float dx = e.X - u.X, dz = e.Z - u.Z;
                float d2 = dx * dx + dz * dz;
                if (d2 < bestD2) { bestD2 = d2; best = e; }
            }
            return best;
        }

        void AddGroundMark(RtsGroundMarkKind kind, float x, float z, float yawDeg, float scale, uint teamRgb, bool isCav)
        {
            if (OverWater(x)) return;
            // Keep separate per-kind quotas so abundant ricochet gouges NEVER evict permanent shell craters!
            int cap = kind switch
            {
                RtsGroundMarkKind.Crater => 18,
                RtsGroundMarkKind.RicochetGouge => 14,
                _ => 32
            };
            int count = 0, oldestIdx = -1;
            for (int i = 0; i < GroundMarks.Count; i++)
            {
                if (GroundMarks[i].Kind == kind)
                {
                    // Models represent losses in a file. Keep the first silhouette on a
                    // footprint, even when both ranks trade blows in the same position.
                    // All casualty rolls have already been consumed before this point.
                    if (kind == RtsGroundMarkKind.FallenCasualty)
                    {
                        float dx = GroundMarks[i].X - x, dz = GroundMarks[i].Z - z;
                        if (dx*dx + dz*dz < 1.55f*1.55f) return;
                    }
                    if (oldestIdx < 0) oldestIdx = i;
                    count++;
                }
            }
            if (count >= cap && oldestIdx >= 0) GroundMarks.RemoveAt(oldestIdx);

            GroundMarks.Add(new RtsGroundMark
            {
                Id = nextMarkId++,
                Kind = kind,
                X = x, Z = z,
                YawDeg = yawDeg,
                Scale = scale,
                TeamRgb = teamRgb,
                IsCavalry = isCav
            });
        }
    }

    /// <summary>
    /// Authentic Total War-style multi-rank formation geometry for Gunpowder-era regiments:
    ///   - Line (三排线列阵): 6..8 wide × 3 deep tight shoulder-to-shoulder ranks for Fire-by-Rank & Platoon Ripple
    ///   - Hollow Square (空心防骑方阵): 4-sided perimeter bristling outward 360° with open center for standard/officer
    ///   - Spanish Tercio / Ming Cheying (火绳枪大方阵): central pike square flanked by 4 corner matchlock sleeves
    ///   - Skirmish Line (散兵线): wide loose staggered rifle screen
    ///   - Caracole (半回旋骑阵): 3×3 mounted pistolier ranks cycling forward-fire-wheel
    ///   - Multi-Gun Artillery Battery: 2..3 real cannons abreast with flanking loader crew
    /// </summary>
    public static class RtsGunpowderFormationLayout
    {
        public static int ModelCountFor(RtsUnit u)
        {
            if (u == null || !u.IsAlive) return 0;
            if (!u.IsGunpowderUnit) return RtsFormationSpec.ForRegiment(u.SoldiersAlive, u.Arm).ModelCount;
            float ratio = u.HpRatio;
            if (u.IsHeavyArtillery)
            {
                int guns = Math.Max(1, Math.Min(3, u.GunCount));
                int aliveGuns = Math.Max(1, (int)Math.Ceiling(guns * ratio));
                return aliveGuns * 2; // Each cannon has its gun+gunner slot AND its loader crew slot!
            }
            if (u.Arm == RtsArmType.Cavalry)
                return Math.Max(2, (int)Math.Ceiling(9 * ratio));
            if (u.Weapon == RtsWeaponClass.RifleSkirmisher)
                return Math.Max(3, (int)Math.Ceiling(12 * ratio));
            if (u.Weapon == RtsWeaponClass.MatchlockTercio)
                return Math.Max(4, (int)Math.Ceiling(20 * ratio));
            if (u.Weapon == RtsWeaponClass.OrientalHandgonne)
                return Math.Max(4, (int)Math.Ceiling(15 * ratio));
            return Math.Max(4, (int)Math.Ceiling(18 * ratio)); // 6x3 Line Infantry!
        }

        public static void SlotOffset(
            RtsUnit u, int index, int totalAlive,
            out float lat, out float dep, out int rank, out int platoon, out bool isPikeSlot, out float extraYawDeg)
        {
            lat = 0f; dep = 0f; rank = 0; platoon = 0; isPikeSlot = false; extraYawDeg = 0f;
            if (u == null || totalAlive <= 0) return;

            if (u.IsHeavyArtillery)
            {
                int gunIdx = index / 2;
                bool isLoader = (index & 1) == 1;
                int aliveGuns = Math.Max(1, (totalAlive + 1) / 2);
                float gunLat = (gunIdx - (aliveGuns - 1) * 0.5f) * 2.55f;
                lat = isLoader ? gunLat + 0.86f : gunLat;
                dep = isLoader ? -0.58f : 0f;
                rank = isLoader ? 1 : 0;
                return;
            }

            if (u.Formation == RtsFormation.Square && u.IsFirearmInfantry)
            {
                // True 4-sided Hollow Square (空心防骑方阵): soldiers line all 4 faces pointing 0/+90/-90/180 deg!
                int perSide = Math.Max(1, (totalAlive + 3) / 4);
                int side = Math.Min(3, index / perSide);
                int slot = index - side * perSide;
                int countOnSide = side == 3 ? Math.Max(1, totalAlive - 3 * perSide) : perSide;
                float uPos = countOnSide <= 1 ? 0f : (slot / (float)(countOnSide - 1) - 0.5f);
                float halfSpan = Math.Max(1.35f, perSide * 0.42f);
                switch (side)
                {
                    case 0: lat = uPos * halfSpan * 1.9f; dep = halfSpan; extraYawDeg = 0f; break;
                    case 1: lat = halfSpan; dep = -uPos * halfSpan * 1.9f; extraYawDeg = 90f; break;
                    case 2: lat = -uPos * halfSpan * 1.9f; dep = -halfSpan; extraYawDeg = 180f; break;
                    default: lat = -halfSpan; dep = uPos * halfSpan * 1.9f; extraYawDeg = -90f; break;
                }
                rank = 0;
                platoon = side;
                return;
            }

            if (u.Formation == RtsFormation.Tercio)
            {
                // Spanish Tercio / Ming Cheying (中央长枪核心 4x3 + 两翼/四角火绳枪翼队!)
                int pikeCore = Math.Min(12, Math.Max(4, (int)(totalAlive * 0.60f)));
                if (index < pikeCore)
                {
                    isPikeSlot = true;
                    int cols = 4;
                    int r = index / cols;
                    int c = index % cols;
                    int rows = Math.Max(1, (pikeCore + cols - 1) / cols);
                    lat = (c - (cols - 1) * 0.5f) * 0.72f;
                    dep = ((rows - 1) * 0.5f - r) * 0.78f;
                    rank = r;
                    platoon = c;
                }
                else
                {
                    // Flanking matchlock "Sleeves of Shot" (火绳枪翼队) on Left & Right wings of the pike square!
                    int sleeveIdx = index - pikeCore;
                    bool rightWing = (sleeveIdx & 1) == 0;
                    int k = sleeveIdx / 2;
                    int r = k / 2;
                    int c = k % 2;
                    float wingSign = rightWing ? 1f : -1f;
                    lat = wingSign * (2.15f + c * 0.78f);
                    dep = 0.85f - r * 0.82f;
                    rank = r;
                    platoon = rightWing ? 3 : 0;
                }
                return;
            }

            if (u.Formation == RtsFormation.Skirmish)
            {
                // Wide loose irregular Skirmish Line (散兵线: 2 staggered loose ranks)
                int cols = Math.Max(2, (totalAlive + 1) / 2);
                int r = index / cols;
                int c = index % cols;
                int colsInRow = r == 1 ? Math.Max(1, totalAlive - cols) : cols;
                float stagger = (r == 1 ? 0.62f : 0f) + (((c * 37) % 5) - 2) * 0.14f;
                lat = (c - (colsInRow - 1) * 0.5f) * 1.42f + stagger * 0.45f;
                dep = (0.55f - r * 1.35f) + (((c * 53) % 5) - 2) * 0.22f;
                rank = r;
                platoon = Math.Min(3, (c * 4) / Math.Max(1, colsInRow));
                return;
            }

            if (u.Formation == RtsFormation.Caracole && u.Arm == RtsArmType.Cavalry)
            {
                // 3-rank Pistolier / Reiter Caracole squadron (前排前出半步齐射，后两排紧随待命!)
                int cols = 3;
                int r = index / cols;
                int c = index % cols;
                int colsInRow = (r == (totalAlive - 1) / cols) ? Math.Max(1, totalAlive - r * cols) : cols;
                lat = (c - (colsInRow - 1) * 0.5f) * 1.28f;
                dep = (1.10f - r * 1.35f) + (r == 0 && u.Action == RtsUnitAction.VolleyFire ? 0.45f : 0f);
                rank = r;
                platoon = c;
                return;
            }

            if (u.Arm == RtsArmType.Cavalry)
            {
                // Sweeping Cavalry Wedge
                if (index == 0) { lat = 0f; dep = 1.05f; rank = 0; return; }
                int pair = (index - 1) / 2 + 1;
                float side = (index & 1) == 1 ? -1f : 1f;
                lat = side * pair * 1.15f;
                dep = 1.05f - pair * 1.05f;
                rank = Math.Min(2, pair);
                return;
            }

            // Classic Napoleonic / Ming 3-Rank Wide Firing Line (6 wide × 3 deep — 排队枪毙!)
            int lineCols = totalAlive >= 14 ? 6 : (totalAlive >= 9 ? 5 : (totalAlive >= 5 ? 4 : totalAlive));
            int row = index / lineCols;
            int col = index % lineCols;
            int totalRows = Math.Max(1, (totalAlive + lineCols - 1) / lineCols);
            int inRow = row == totalRows - 1 ? Math.Max(1, totalAlive - row * lineCols) : lineCols;
            lat = (col - (inRow - 1) * 0.5f) * 0.86f;
            dep = ((totalRows - 1) * 0.5f - row) * 0.88f;
            rank = Math.Min(2, row);
            platoon = Math.Min(3, (col * 4) / Math.Max(1, inRow));
        }
    }
}
