using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    /// <summary>
    /// Paradox Crusader Kings III (CK3) Four-Phase Battle Lifecycle:
    ///   Maneuver (Days 1-3, no damage, locks armies & computes width/advantage) ->
    ///   EarlyBattle (Days 4-12, volatile opening clash, high knight capture/death risk on early rout) ->
    ///   LateBattle (Days 13+, main melee, knight prowess clashes, morale break) ->
    ///   Pursuit (3 days aftermath: Winner Pursuit * 0.17 vs Loser Screen * 0.33 converts routed men into slain/deserters) ->
    ///   Finished.
    /// </summary>
    public enum Ck3BattlePhase : byte
    {
        Maneuver = 0,
        EarlyBattle = 1,
        LateBattle = 2,
        Pursuit = 3,
        Finished = 4
    }

    public enum Ck3TerrainType : byte
    {
        Plains = 0,
        Forest = 1,
        Hills = 2,
        Mountains = 3,
        Desert = 4,
        Wetlands = 5,
        Jungle = 6,
        OpenSea = 7,
        CoastLittoral = 8
    }

    public sealed class Ck3RegimentStats
    {
        public RtsArmType Arm;
        public EeUnitSpec EeSpec;
        public int RawUnits;
        internal int ReportedHullLosses;
        internal int SurvivingHulls => EeSpec?.Domain == EeDomain.Sea && InitialCount > 0
            ? (int)(((long)RawUnits * Count + InitialCount - 1) / InitialCount) : 0;
        public string Label = "";
        public int InitialCount;
        public int Count;
        public int Killed;
        public int Routed;

        // Core CK3 4-attribute unit profile (per soldier)
        public float BaseDamage;
        public float BaseToughness;
        public float BasePursuit;
        public float BaseScreen;

        // Dynamic battle-day multipliers
        public float CounterEfficiency = 1f; // 0.10..1.00 (reduced when enemy counters this arm)
        public float TerrainDamageMul = 1f;
        public float TerrainToughnessMul = 1f;

        public static Ck3RegimentStats Create(RtsArmType arm, int count)
        {
            int n = Math.Max(0, count);
            var r = new Ck3RegimentStats
            {
                Arm = arm,
                Label = RtsUnit.ArmLabel(arm),
                InitialCount = n,
                Count = n
            };
            switch (arm)
            {
                case RtsArmType.Infantry:
                    r.BaseDamage = 24f; r.BaseToughness = 34f; r.BasePursuit = 6f; r.BaseScreen = 14f;
                    break;
                case RtsArmType.Archer:
                    r.BaseDamage = 32f; r.BaseToughness = 14f; r.BasePursuit = 10f; r.BaseScreen = 10f;
                    break;
                case RtsArmType.Cavalry:
                    r.BaseDamage = 36f; r.BaseToughness = 26f; r.BasePursuit = 38f; r.BaseScreen = 24f;
                    break;
                case RtsArmType.Artillery:
                    r.BaseDamage = 48f; r.BaseToughness = 12f; r.BasePursuit = 4f; r.BaseScreen = 4f;
                    break;
            }
            return r;
        }

        public static Ck3RegimentStats CreateFromEe(EeForceRegimentEntry entry)
        {
            var spec = entry.Spec;
            int n = Math.Max(1, entry.Count);
            RtsArmType mapped = spec.Line switch
            {
                EeUnitLine.RangedAntiArmor => RtsArmType.Archer,
                EeUnitLine.CavalryArmor => RtsArmType.Cavalry,
                EeUnitLine.SiegeArtillery or EeUnitLine.NavalCapital => RtsArmType.Artillery,
                _ => RtsArmType.Infantry
            };
            return new Ck3RegimentStats
            {
                Arm = mapped,
                EeSpec = spec,
                RawUnits = Math.Max(1, entry.RawUnits),
                Label = spec.Name,
                InitialCount = n,
                Count = n,
                BaseDamage = spec.BaseAttack * 0.95f,
                BaseToughness = (spec.BaseHp * 0.05f + spec.BaseArmor * 0.85f + spec.BaseDefense * 0.6f),
                BasePursuit = spec.Speed * (spec.Domain == EeDomain.Air ? 9f : 6.5f),
                BaseScreen = spec.Speed * 4.5f + spec.BaseDefense * 0.45f
            };
        }
    }

    public sealed class Ck3Knight
    {
        public string Name = "";
        public int Prowess; // CK3 Prowess: each point gives 100 Damage & 10 Toughness bypassing Combat Width!
        public int Kills;
        public bool Wounded;
        public bool Slain;
        public bool Captured;
        public bool IsActive => !Slain && !Captured;
    }

    public sealed partial class Ck3BattleSide
    {
        public int Side; // 0 = Attacker, 1 = Defender
        public long CorpsId = -1;
        public long FleetId = -1;
        public bool IsNavalForce;
        public int EpochTier = 1;
        public int InitialWarships;
        public int RealmId = -1;
        public string RealmName = "";
        public string CultureFamily = "Huaxia";
        public uint TeamRgb = 0xC94B38u;

        public string CommanderName = "军团主将";
        public int CommanderMartial = 12;
        public string CommanderTrait = "步阵督军";
        public int CommanderTraitAdvantage = 3;

        public readonly List<Ck3RegimentStats> Regiments = new List<Ck3RegimentStats>();
        public readonly List<Ck3Knight> Knights = new List<Ck3Knight>();

        internal List<EeForceRegimentEntry> DeploymentRoster()
        {
            var roster = new List<EeForceRegimentEntry>(Regiments.Count);
            foreach (var regiment in Regiments)
            {
                if (regiment.EeSpec == null) return null;
                roster.Add(new EeForceRegimentEntry { Spec = regiment.EeSpec, RawUnits = regiment.RawUnits, Count = regiment.InitialCount });
            }
            return roster;
        }

        public int InitialSoldiers;
        public int AliveSoldiers;
        public int Killed;
        public int Routed;
        public int Deserters;
        public float Morale = 100f;

        // Live CK3 Advantage breakdown
        public int TerrainAdvantage;
        public int CrossingPenalty;
        public int DiceRoll; // -5..+5 daily CK3 roll
        public int TotalAdvantage;

        // Live CK3 Numerical Output Telemetry
        public float CombatWidthFactor = 1f;
        public float AvgCounterEfficiency = 1f;
        public float DailyDamageOutput;
        public float EffectiveToughness;
        public float TotalPursuit;
        public float TotalScreen;
        public int KnightsAlive;
        public int KnightKills;

        public void RecountSoldiers()
        {
            int sum = 0;
            for (int i = 0; i < Regiments.Count; i++) sum += Math.Max(0, Regiments[i].Count);
            AliveSoldiers = sum;
            int ka = 0, kk = 0;
            for (int i = 0; i < Knights.Count; i++)
            {
                if (Knights[i].IsActive) ka++;
                kk += Knights[i].Kills;
            }
            KnightsAlive = ka;
            KnightKills = kk;
        }
    }

    /// <summary>
    /// Pure C# Crusader Kings III Numerical Battle Engine (非观察态大地图数值拼点会战) with seamless
    /// bidirectional handoff to/from the live 3D RTS Battlefield (RtsFieldBattleSim) when the player zooms in/out!
    /// </summary>
    public sealed partial class Ck3BattleSimulation
    {
        public const float SecondsPerBattleDay = 0.85f;
        public const int ManeuverDays = 3;
        public const int EarlyBattleEndDay = 12;
        public const int PursuitDurationDays = 3;

        public long Key { get; }
        public int Tile { get; }
        public Ck3TerrainType Terrain { get; }
        public bool RiverCrossing { get; }
        public EeBattleTheater Theater { get; private set; } = EeBattleTheater.Land;

        public Ck3BattleSide Attacker { get; }
        public Ck3BattleSide Defender { get; }

        public Ck3BattlePhase Phase { get; private set; } = Ck3BattlePhase.Maneuver;
        public int BattleDay { get; private set; } = 1;
        public int PursuitDaysLeft { get; private set; } = PursuitDurationDays;
        public int CombatWidth { get; private set; }
        public int NetAdvantage { get; private set; } // Attacker.TotalAdvantage - Defender.TotalAdvantage (+2% dmg per point!)
        public int WinnerSide { get; private set; } = -1; // -1 = active, 0 = attacker, 1 = defender
        public bool IsFinished => Phase == Ck3BattlePhase.Finished || WinnerSide >= 0 && Phase == Ck3BattlePhase.Finished;

        /// <summary>True while zoomed into the live 3D RTS battlefield (pauses background CK3 auto-tick).</summary>
        public bool ObservedInRts => activeField != null;

        public string LastEventLog { get; private set; } = "两军于战区遭遇，进入机动接敌阶段，测算战场宽度与地形优势";

        float dayTimer;
        uint rngState;
        bool earlyDefeat;
        RtsFieldBattleSim activeField;
        internal void CollectFieldLosses() => ImportFromRtsSim(activeField);
        int[] attackerFieldUnits, defenderFieldUnits;

        public Ck3BattleSimulation(
            long key, int tile, Ck3TerrainType terrain, bool riverCrossing,
            string atkRealm, string atkFamily, uint atkRgb, int atkTotal, RtsArmType atkPrimaryArm, long atkCorpsId, int atkRealmId,
            string atkCommander, int atkMartial,
            string defRealm, string defFamily, uint defRgb, int defTotal, RtsArmType defPrimaryArm, long defCorpsId, int defRealmId,
            string defCommander, int defMartial)
        {
            Key = key;
            Tile = tile;
            Terrain = terrain;
            RiverCrossing = riverCrossing;
            rngState = (uint)((key ^ (tile * 2654435761L) ^ (atkTotal * 97L) ^ (defTotal * 31L)) & 0xFFFFFFFFL);
            if (rngState == 0u) rngState = 0x7F4A7C15u;

            Attacker = BuildSide(0, atkRealm, atkFamily, atkRgb, Math.Max(60, atkTotal), atkPrimaryArm, atkCorpsId, atkRealmId, atkCommander, atkMartial);
            Defender = BuildSide(1, defRealm, defFamily, defRgb, Math.Max(60, defTotal), defPrimaryArm, defCorpsId, defRealmId, defCommander, defMartial);

            RecomputeTerrainAndWidth();
            RollDailyAdvantage(rollDice: false);
            EvaluateDayPreviewStats();
        }

        private Ck3BattleSimulation(long key, int tile, Ck3TerrainType terrain, bool riverCrossing, EeBattleTheater theater, Ck3BattleSide atk, Ck3BattleSide def)
        {
            Key = key;
            Tile = tile;
            Terrain = terrain;
            RiverCrossing = riverCrossing;
            Theater = theater;
            Attacker = atk;
            Defender = def;
            rngState = (uint)((key ^ (tile * 2654435761L) ^ (atk.InitialSoldiers * 97L) ^ (def.InitialSoldiers * 31L)) & 0xFFFFFFFFL);
            if (rngState == 0u) rngState = 0x7F4A7C15u;
            LastEventLog = theater switch
            {
                EeBattleTheater.Naval => $"两支舰队于外海遭遇（{atk.RealmName} vs {def.RealmName}），抢占上风阵位与射界",
                EeBattleTheater.Littoral => $"陆海联合作战展开（{atk.RealmName} vs {def.RealmName}），舰炮岸轰与岸防炮火隔海对射",
                _ => "两军于战区遭遇，进入机动接敌阶段，测算战场宽度与地形优势"
            };
            RecomputeTerrainAndWidth();
            RollDailyAdvantage(rollDice: false);
            EvaluateDayPreviewStats();
        }

        public static Ck3BattleSimulation CreateEeTheaterBattle(
            EmpireWorld w, long key, int tile, Ck3TerrainType terrain, bool riverCrossing, EeBattleTheater theater,
            Realm atkRealm, uint atkRgb, CorpsData atkCorps, FleetData atkFleet, string atkCmd, int atkMartial,
            Realm defRealm, uint defRgb, CorpsData defCorps, FleetData defFleet, string defCmd, int defMartial)
        {
            var sideA = BuildEeSide(w, 0, theater, atkRealm, atkRgb, atkCorps, atkFleet, atkCmd, atkMartial);
            var sideB = BuildEeSide(w, 1, theater, defRealm, defRgb, defCorps, defFleet, defCmd, defMartial);
            return new Ck3BattleSimulation(key, tile, terrain, riverCrossing, theater, sideA, sideB);
        }

        static Ck3BattleSide BuildEeSide(
            EmpireWorld w, int side, EeBattleTheater theater,
            Realm realm, uint rgb, CorpsData corps, FleetData fleet, string commander, int martial)
        {
            string culture = realm != null ? (TechnologySystem.GetCultureOf(realm) ?? "") : "";
            int era = EeUnitCatalog.CultureEpochTier(culture);
            bool isNaval = fleet != null && (theater == EeBattleTheater.Naval || corps == null);
            List<EeForceRegimentEntry> roster = isNaval
                ? EeCityMilitarySystem.BuildNavalFleetRoster(realm, fleet.warships, includeLandingMarines: theater == EeBattleTheater.Littoral, fleet: fleet)
                : EeCityMilitarySystem.BuildLandForceRoster(w, realm, corps, corps == null ? 240 : Math.Max(0, (int)Math.Round(corps.strength)));

            int sumCount = 0;
            for (int i = 0; i < roster.Count; i++) sumCount += Math.Max(1, roster[i].Count);

            var s = new Ck3BattleSide
            {
                Side = side,
                CorpsId = corps?.id ?? -1L,
                FleetId = fleet?.id ?? -1L,
                IsNavalForce = isNaval,
                EpochTier = era,
                InitialWarships = isNaval ? Math.Max(0, fleet.warships) : 0,
                RealmId = realm?.Id ?? -1,
                RealmName = realm?.Name ?? (side == 0 ? "攻方" : "守方"),
                CultureFamily = realm != null ? Names.PeopleOf(realm) : "Huaxia",
                TeamRgb = rgb,
                CommanderName = string.IsNullOrEmpty(commander) ? (isNaval ? "水师提督" : "军团统帅") : commander,
                CommanderMartial = Math.Clamp(martial + era / 2, 6, 32),
                CommanderTrait = isNaval ? $"第{era}代舰队战法" : $"{EeUnitCatalog.EpochName(era)}操典",
                CommanderTraitAdvantage = 3 + era / 3,
                InitialSoldiers = sumCount,
                Morale = Math.Clamp(isNaval ? fleet.org : corps?.org ?? 100f, 0f, 100f)
            };

            for (int i = 0; i < roster.Count; i++)
                s.Regiments.Add(Ck3RegimentStats.CreateFromEe(roster[i]));

            int knightCount = Math.Max(2, Math.Min(6, 2 + sumCount / 420));
            for (int k = 0; k < knightCount; k++)
            {
                s.Knights.Add(new Ck3Knight
                {
                    Name = isNaval ? $"{s.RealmName}旗舰舰长·{k + 1}" : $"{s.RealmName}先锋猛将·{k + 1}",
                    Prowess = 10 + era + (k == 0 ? 4 : k % 3)
                });
            }
            s.RecountSoldiers();
            return s;
        }

        uint NextU32()
        {
            uint x = rngState;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            rngState = x;
            return x;
        }

        float NextFloat() => (NextU32() & 0x00FFFFFFu) / 16777216f;
        int NextDice() => (int)(NextU32() % 11u) - 5; // Exact CK3 daily roll: -5 .. +5!

        Ck3BattleSide BuildSide(
            int side, string realm, string family, uint rgb, int total, RtsArmType primaryArm,
            long corpsId, int realmId, string commander, int martial)
        {
            var s = new Ck3BattleSide
            {
                Side = side,
                CorpsId = corpsId,
                RealmId = realmId,
                RealmName = string.IsNullOrEmpty(realm) ? (side == 0 ? "攻方军团" : "守方军团") : realm,
                CultureFamily = string.IsNullOrEmpty(family) ? "Huaxia" : family,
                TeamRgb = rgb,
                CommanderName = string.IsNullOrEmpty(commander) ? (side == 0 ? "前锋统帅" : "镇守将军") : commander,
                CommanderMartial = Math.Max(5, Math.Min(30, martial)),
                InitialSoldiers = total,
                Morale = 100f
            };

            // Assign a CK3-flavored commander trait based on primary arm & terrain
            (s.CommanderTrait, s.CommanderTraitAdvantage) = primaryArm switch
            {
                RtsArmType.Cavalry => ("铁骑奔袭", Terrain is Ck3TerrainType.Plains or Ck3TerrainType.Desert ? 6 : 3),
                RtsArmType.Archer => ("矢雨强弓", Terrain is Ck3TerrainType.Forest or Ck3TerrainType.Hills ? 5 : 3),
                RtsArmType.Artillery => ("神机火器", 4),
                _ => (side == 1 ? ("坚壁守将", 5) : ("步阵名将", 4))
            };

            // Split army strength into 4 Men-at-Arms regiments biased toward the corps' primary arm!
            float infShare = primaryArm == RtsArmType.Infantry ? 0.56f : 0.40f;
            float arcShare = primaryArm == RtsArmType.Archer ? 0.34f : 0.22f;
            float cavShare = primaryArm == RtsArmType.Cavalry ? 0.36f : 0.26f;
            float artShare = primaryArm == RtsArmType.Artillery ? 0.20f : 0.12f;
            float norm = infShare + arcShare + cavShare + artShare;

            int inf = Math.Max(20, (int)Math.Round(total * (infShare / norm)));
            int arc = Math.Max(12, (int)Math.Round(total * (arcShare / norm)));
            int cav = Math.Max(12, (int)Math.Round(total * (cavShare / norm)));
            int art = Math.Max(6, total - inf - arc - cav);
            if (art < 6) { inf = Math.Max(20, inf - (6 - art)); art = 6; }

            s.Regiments.Add(Ck3RegimentStats.Create(RtsArmType.Infantry, inf));
            s.Regiments.Add(Ck3RegimentStats.Create(RtsArmType.Archer, arc));
            s.Regiments.Add(Ck3RegimentStats.Create(RtsArmType.Cavalry, cav));
            s.Regiments.Add(Ck3RegimentStats.Create(RtsArmType.Artillery, art));

            // Spawn CK3 Knights / Champions (猛将团: 4..8 champions scaling with army size!)
            int knightCount = Math.Max(4, Math.Min(8, 3 + total / 380));
            for (int k = 0; k < knightCount; k++)
            {
                int prowess = 9 + (int)(NextU32() % 15u) + (k == 0 ? 4 : 0);
                s.Knights.Add(new Ck3Knight
                {
                    Name = $"{s.RealmName}猛将·第{k + 1}卫",
                    Prowess = prowess
                });
            }
            s.RecountSoldiers();
            return s;
        }

        public static string PhaseLabel(Ck3BattlePhase p) => p switch
        {
            Ck3BattlePhase.Maneuver => "机动接敌",
            Ck3BattlePhase.EarlyBattle => "接战前哨",
            Ck3BattlePhase.LateBattle => "主力决战",
            Ck3BattlePhase.Pursuit => "追击清扫",
            _ => "会战结束"
        };

        public static string TerrainLabel(Ck3TerrainType t) => t switch
        {
            Ck3TerrainType.Forest => "林地",
            Ck3TerrainType.Hills => "丘陵",
            Ck3TerrainType.Mountains => "山地",
            Ck3TerrainType.Desert => "荒漠",
            Ck3TerrainType.Wetlands => "沼泽",
            Ck3TerrainType.Jungle => "丛林",
            Ck3TerrainType.OpenSea => "外海洋面",
            Ck3TerrainType.CoastLittoral => "海岸滩涂",
            _ => "平原"
        };

        public static float TerrainWidthRatio(Ck3TerrainType t) => t switch
        {
            Ck3TerrainType.Mountains => 0.50f,
            Ck3TerrainType.Jungle => 0.60f,
            Ck3TerrainType.Wetlands => 0.65f,
            Ck3TerrainType.Forest => 0.75f,
            Ck3TerrainType.Hills => 0.75f,
            Ck3TerrainType.Desert => 0.90f,
            _ => 1.00f
        };

        public static int TerrainDefenderAdvantage(Ck3TerrainType t) => t switch
        {
            Ck3TerrainType.Mountains => 12,
            Ck3TerrainType.Jungle => 6,
            Ck3TerrainType.Wetlands => 6,
            Ck3TerrainType.Hills => 5,
            Ck3TerrainType.Forest => 4,
            Ck3TerrainType.Desert => 2,
            _ => 0
        };

        void RecomputeTerrainAndWidth()
        {
            // CK3 Formula: Combat Width = TerrainBase * ((TotalArmies) / 2)
            float totalBoth = Math.Max(200, Attacker.AliveSoldiers + Defender.AliveSoldiers);
            CombatWidth = Math.Max(180, (int)Math.Round(TerrainWidthRatio(Terrain) * totalBoth * 0.5f));

            Attacker.TerrainAdvantage = 0;
            Attacker.CrossingPenalty = RiverCrossing ? -10 : 0;
            Defender.TerrainAdvantage = TerrainDefenderAdvantage(Terrain);
            Defender.CrossingPenalty = 0;

            ApplyTerrainRegimentModifiers(Attacker);
            ApplyTerrainRegimentModifiers(Defender);
        }

        void ApplyTerrainRegimentModifiers(Ck3BattleSide s)
        {
            for (int i = 0; i < s.Regiments.Count; i++)
            {
                var r = s.Regiments[i];
                r.TerrainDamageMul = 1f;
                r.TerrainToughnessMul = 1f;
                switch (Terrain)
                {
                    case Ck3TerrainType.Plains:
                        if (r.Arm == RtsArmType.Cavalry) r.TerrainDamageMul = 1.20f;
                        break;
                    case Ck3TerrainType.Forest:
                        if (r.Arm == RtsArmType.Archer) r.TerrainDamageMul = 1.15f;
                        if (r.Arm == RtsArmType.Cavalry) r.TerrainDamageMul = 0.80f;
                        break;
                    case Ck3TerrainType.Hills:
                        if (r.Arm == RtsArmType.Infantry) r.TerrainToughnessMul = 1.18f;
                        if (r.Arm == RtsArmType.Cavalry) r.TerrainDamageMul = 0.85f;
                        break;
                    case Ck3TerrainType.Mountains:
                        if (r.Arm == RtsArmType.Infantry) { r.TerrainDamageMul = 1.15f; r.TerrainToughnessMul = 1.25f; }
                        if (r.Arm == RtsArmType.Cavalry) r.TerrainDamageMul = 0.65f;
                        break;
                    case Ck3TerrainType.Wetlands:
                    case Ck3TerrainType.Jungle:
                        if (r.Arm == RtsArmType.Cavalry) r.TerrainDamageMul = 0.68f;
                        break;
                    case Ck3TerrainType.Desert:
                        if (r.Arm == RtsArmType.Cavalry) r.TerrainDamageMul = 1.12f;
                        break;
                }
            }
        }

        void RollDailyAdvantage(bool rollDice)
        {
            Attacker.DiceRoll = rollDice ? NextDice() : 0;
            Defender.DiceRoll = rollDice ? NextDice() : 0;
            Attacker.TotalAdvantage = Attacker.CommanderMartial + Attacker.CommanderTraitAdvantage + Attacker.TerrainAdvantage + Attacker.CrossingPenalty + Attacker.DiceRoll;
            Defender.TotalAdvantage = Defender.CommanderMartial + Defender.CommanderTraitAdvantage + Defender.TerrainAdvantage + Defender.CrossingPenalty + Defender.DiceRoll;
            NetAdvantage = Attacker.TotalAdvantage - Defender.TotalAdvantage;
        }

        /// <summary>Advances CK3 numerical battle simulation ONLY when NOT observed in live 3D RTS.</summary>
        public void Tick(float dt)
        {
            if (ObservedInRts || Phase == Ck3BattlePhase.Finished || dt <= 0f) return;
            dayTimer += dt;
            int safety = 0;
            while (dayTimer >= SecondsPerBattleDay && Phase != Ck3BattlePhase.Finished && safety++ < 6)
            {
                dayTimer -= SecondsPerBattleDay;
                StepBattleDay();
            }
        }

        /// <summary>Advances exactly one CK3 combat day (Maneuver -> Early -> Late -> Pursuit -> Finished).</summary>
        public void StepBattleDay()
        {
            if (IsFinished || ObservedInRts) return;
            BattleDay++;
            RecomputeTerrainAndWidth();

            // 1. Maneuver Phase (Days 1..3): zero damage, position & width locked
            if (Phase == Ck3BattlePhase.Maneuver)
            {
                RollDailyAdvantage(rollDice: false);
                EvaluateDayPreviewStats();
                if (BattleDay > ManeuverDays)
                {
                    Phase = Ck3BattlePhase.EarlyBattle;
                    RollDailyAdvantage(rollDice: true);
                    EvaluateDayPreviewStats();
                    LastEventLog = $"第{BattleDay}日·接战前哨：两军正式交锋，{AdvantageSummaryText()}";
                }
                else
                {
                    LastEventLog = $"第{BattleDay}日·机动接敌：{TerrainLabel(Terrain)}战场宽度 {CombatWidth:N0}，主将布阵抢占先机";
                }
                return;
            }

            // 2. Early Battle (Days 4..12) & Late Battle (Days 13+)
            if (Phase is Ck3BattlePhase.EarlyBattle or Ck3BattlePhase.LateBattle)
            {
                if (Phase == Ck3BattlePhase.EarlyBattle && BattleDay > EarlyBattleEndDay)
                    Phase = Ck3BattlePhase.LateBattle;

                RollDailyAdvantage(rollDice: true);
                EvaluateDayPreviewStats();

                // CK3 Daily Damage Application (Damage * 0.03 per point, mitigated by Toughness!)
                int defLoss = ApplyMainPhaseDamage(Attacker, Defender);
                int atkLoss = ApplyMainPhaseDamage(Defender, Attacker);
                Attacker.Exert(ClimateStrain);
                Defender.Exert(ClimateStrain);
                LogDay(atkLoss,defLoss);

                // Knights duel & score prowess kills
                ResolveKnightSkirmish(Attacker, Defender, defLoss > atkLoss);
                ResolveKnightSkirmish(Defender, Attacker, atkLoss > defLoss);

                Attacker.RecountSoldiers();
                Defender.RecountSoldiers();

                // Update Morale based on daily casualties & Advantage shock
                float atkLossPct = atkLoss / (float)Math.Max(1, Attacker.InitialSoldiers);
                float defLossPct = defLoss / (float)Math.Max(1, Defender.InitialSoldiers);
                Attacker.Morale = Math.Max(0f, Attacker.Morale - atkLossPct * 125f - Attacker.Strain - (NetAdvantage < -6 ? 2.2f : 0.6f));
                Defender.Morale = Math.Max(0f, Defender.Morale - defLossPct * 125f - Defender.Strain - (NetAdvantage > 6 ? 2.2f : 0.6f));

                LastEventLog = $"第{BattleDay}日·{PhaseLabel(Phase)}：{AdvantageSummaryText()} · 攻损{atkLoss} / 守损{defLoss}";

                bool atkBroken = Attacker.AliveSoldiers <= Math.Max(12, Attacker.InitialSoldiers * 0.14f) || Attacker.Morale <= 18f;
                bool defBroken = Defender.AliveSoldiers <= Math.Max(12, Defender.InitialSoldiers * 0.14f) || Defender.Morale <= 18f;

                if (atkBroken || defBroken)
                {
                    earlyDefeat = Phase == Ck3BattlePhase.EarlyBattle;
                    WinnerSide = (defBroken && !atkBroken) ? 0
                        : (atkBroken && !defBroken) ? 1
                        : (Attacker.AliveSoldiers >= Defender.AliveSoldiers ? 0 : 1);
                    Phase = Ck3BattlePhase.Pursuit;
                    PursuitDaysLeft = PursuitDurationDays;
                    var win = WinnerSide == 0 ? Attacker : Defender;
                    var lose = WinnerSide == 0 ? Defender : Attacker;
                    LastEventLog = $"第{BattleDay}日·{lose.RealmName}阵线崩溃！{win.RealmName}转入3日追击清扫（追击{win.TotalPursuit:0} vs 掩护{lose.TotalScreen:0}）";
                }
                return;
            }

            // 3. Pursuit / Aftermath Phase (Fixed 3 Days: Pursuit * 0.17 vs Screen * 0.33!)
            if (Phase == Ck3BattlePhase.Pursuit)
            {
                var winner = WinnerSide == 0 ? Attacker : Defender;
                var loser = WinnerSide == 0 ? Defender : Attacker;
                EvaluateDayPreviewStats();

                // Exact CK3 Aftermath formula: each Pursuit = 0.17 dmg, each Screen blocks 0.33 dmg!
                float netPursuitDmg = Math.Max(0f, winner.TotalPursuit * 0.17f - loser.TotalScreen * 0.33f);
                float avgTough = Math.Max(12f, loser.EffectiveToughness);
                int slainInPursuit = Math.Min(loser.AliveSoldiers, (int)Math.Round(netPursuitDmg / avgTough));
                int desertersToday = Math.Min(Math.Max(0, loser.AliveSoldiers - slainInPursuit), Math.Max(1, slainInPursuit / 3));
                ApplyLossesAcrossRegiments(loser, slainInPursuit, routed: 0, deserters: desertersToday);
                int lost=slainInPursuit+desertersToday;
                LogDay(WinnerSide==0 ? 0 : lost, WinnerSide==0 ? lost : 0);

                // High knight capture/slay risk during pursuit (amplified on Early Battle defeat!)
                float risk = earlyDefeat ? 0.32f : 0.14f;
                for (int i = 0; i < loser.Knights.Count; i++)
                {
                    var k = loser.Knights[i];
                    if (!k.IsActive) continue;
                    float r = NextFloat();
                    if (r < risk * 0.38f) k.Slain = true;
                    else if (r < risk) k.Captured = true;
                }

                loser.RecountSoldiers();
                PursuitDaysLeft--;
                LastEventLog = $"第{BattleDay}日·追击清扫：{winner.RealmName}斩获溃兵{slainInPursuit}人，敌生逃兵{desertersToday}人";

                if (PursuitDaysLeft <= 0 || loser.AliveSoldiers <= 0)
                {
                    Phase = Ck3BattlePhase.Finished;
                    LastEventLog = $"会战落幕：{winner.RealmName}大获全胜！（攻损{Attacker.InitialSoldiers - Attacker.AliveSoldiers} / 守损{Defender.InitialSoldiers - Defender.AliveSoldiers}）";
                }
            }
        }

        void EvaluateDayPreviewStats()
        {
            Attacker.ChooseTactic(Phase, WinnerSide, CombatWidth, Terrain, Defender);
            Defender.ChooseTactic(Phase, WinnerSide, CombatWidth, Terrain, Attacker);
            ComputeCountering(Attacker, Defender);
            ComputeCountering(Defender, Attacker);
            ComputeSideOutputs(Attacker, NetAdvantage > 0 ? NetAdvantage : 0);
            ComputeSideOutputs(Defender, NetAdvantage < 0 ? -NetAdvantage : 0);
        }

        // Exact CK3 Ratio-Based Men-at-Arms Countering:
        // Infantry counters Cavalry; Archer counters Infantry; Cavalry counters Archer & Artillery.
        static void ComputeCountering(Ck3BattleSide target, Ck3BattleSide enemy)
        {
            bool hasEe = false;
            for (int i = 0; i < target.Regiments.Count; i++)
                if (target.Regiments[i].EeSpec != null) { hasEe = true; break; }

            if (hasEe)
            {
                float wEff = 0f;
                int tMen = 0;
                int eTotal = Math.Max(1, enemy.AliveSoldiers);
                for (int i = 0; i < target.Regiments.Count; i++)
                {
                    var r = target.Regiments[i];
                    if (r.Count <= 0 || r.EeSpec == null) { r.CounterEfficiency = 1f; continue; }
                    float bonusVsEnemy = 0f;
                    float threatFromEnemy = 0f;
                    for (int j = 0; j < enemy.Regiments.Count; j++)
                    {
                        var er = enemy.Regiments[j];
                        if (er.Count <= 0 || er.EeSpec == null) continue;
                        float share = er.Count / (float)eTotal;
                        float myMul = EeUnitCatalog.CounterMultiplier(r.EeSpec, er.EeSpec);
                        float theirMul = EeUnitCatalog.CounterMultiplier(er.EeSpec, r.EeSpec);
                        bonusVsEnemy += myMul * share;
                        if (theirMul > 1.25f)
                            threatFromEnemy += (theirMul - 1f) * (er.Count / (float)Math.Max(1, r.Count)) * 0.35f;
                    }
                    float eff = Math.Clamp(bonusVsEnemy - threatFromEnemy, 0.20f, 1.85f);
                    r.CounterEfficiency = eff;
                    wEff += eff * r.Count;
                    tMen += r.Count;
                }
                target.AvgCounterEfficiency = tMen > 0 ? wEff / tMen : 1f;
                return;
            }

            int enemyInf = CountArm(enemy, RtsArmType.Infantry);
            int enemyArc = CountArm(enemy, RtsArmType.Archer);
            int enemyCav = CountArm(enemy, RtsArmType.Cavalry);

            float weightedEff = 0f;
            int totalMen = 0;
            for (int i = 0; i < target.Regiments.Count; i++)
            {
                var r = target.Regiments[i];
                if (r.Count <= 0) { r.CounterEfficiency = 1f; continue; }
                int counteringMen = r.Arm switch
                {
                    RtsArmType.Cavalry => enemyInf,
                    RtsArmType.Infantry => enemyArc,
                    RtsArmType.Archer => enemyCav,
                    RtsArmType.Artillery => enemyCav * 2,
                    _ => 0
                };
                float ratio = counteringMen / (float)Math.Max(1, r.Count);
                // CK3 countering reduces regiment damage proportionally, floor at 10% efficiency
                float reduction = Math.Min(0.90f, ratio * 0.45f);
                r.CounterEfficiency = Math.Max(0.10f, 1f - reduction);
                weightedEff += r.CounterEfficiency * r.Count;
                totalMen += r.Count;
            }
            target.AvgCounterEfficiency = totalMen > 0 ? weightedEff / totalMen : 1f;
        }

        static int CountArm(Ck3BattleSide s, RtsArmType arm)
        {
            int sum = 0;
            for (int i = 0; i < s.Regiments.Count; i++)
                if (s.Regiments[i].Arm == arm) sum += s.Regiments[i].Count;
            return sum;
        }

        void ComputeSideOutputs(Ck3BattleSide s, int advantageLead)
        {
            s.RecountSoldiers();
            // Combat Width overflow penalty (exact CK3 principle: compact elites & knights bypass width!)
            s.CombatWidthFactor = s.AliveSoldiers > CombatWidth
                ? Math.Max(0.45f, CombatWidth / (float)Math.Max(1, s.AliveSoldiers))
                : 1f;

            float regDamage = 0f, regTough = 0f, pursuit = 0f, screen = 0f;
            for (int i = 0; i < s.Regiments.Count; i++)
            {
                var r = s.Regiments[i];
                if (r.Count <= 0) continue;
                regDamage += r.Count * r.BaseDamage * r.CounterEfficiency * r.TerrainDamageMul * s.FormationAttack(r.Arm);
                regTough += r.Count * r.BaseToughness * r.TerrainToughnessMul;
                pursuit += r.Count * r.BasePursuit;
                screen += r.Count * r.BaseScreen;
            }

            // CK3 Knights: Prowess * 100 Damage + Prowess * 10 Toughness (unaffected by combat width!)
            float knightDamage = 0f, knightTough = 0f;
            for (int i = 0; i < s.Knights.Count; i++)
            {
                var k = s.Knights[i];
                if (!k.IsActive) continue;
                float woundMul = k.Wounded ? 0.65f : 1f;
                knightDamage += k.Prowess * 100f * woundMul;
                knightTough += k.Prowess * 10f * woundMul;
            }

            // CK3 Advantage Bonus: +2% damage per Advantage point!
            float advMul = 1f + Math.Max(0, advantageLead) * 0.02f;
            // CK3 Daily Damage Multiplier: 0.03 per damage point (scaled smoothly for Early vs Late battle)
            float phaseMul = Phase == Ck3BattlePhase.EarlyBattle ? 0.85f : 1.15f;
            s.DailyDamageOutput = (regDamage * s.CombatWidthFactor + knightDamage) * advMul * 0.03f * phaseMul;
            s.EffectiveToughness = s.AliveSoldiers > 0 ? (regTough + knightTough) / s.AliveSoldiers : 18f;
            s.DailyDamageOutput *= s.Readiness;
            s.EffectiveToughness *= 1f + s.Entrenchment*.55f + (s.Disposition==FieldDisposition.Hold ? .10f : 0f);
            s.TotalPursuit = pursuit*s.Readiness;
            s.TotalScreen = screen*s.Readiness;
        }

        int ApplyMainPhaseDamage(Ck3BattleSide dealer, Ck3BattleSide receiver)
        {
            if (dealer.AliveSoldiers <= 0 || receiver.AliveSoldiers <= 0) return 0;
            float avgTough = Math.Max(10f, receiver.EffectiveToughness);
            int totalLoss = Math.Min(receiver.AliveSoldiers, Math.Max(1, (int)Math.Round(dealer.DailyDamageOutput / avgTough)));
            int killed = Math.Max(1, (int)Math.Round(totalLoss * 0.40f));
            int routed = Math.Max(0, totalLoss - killed);
            int deserters = receiver.Morale < 52f ? Math.Max(0, routed / 4) : 0;
            ApplyLossesAcrossRegiments(receiver, killed, routed - deserters, deserters);
            return totalLoss;
        }

        static void ApplyLossesAcrossRegiments(Ck3BattleSide s, int killed, int routed, int deserters, int[] regimentLosses = null)
        {
            int totalRemove = killed + routed + deserters;
            if (totalRemove <= 0 || s.AliveSoldiers <= 0) return;
            int soldiersThrough = 0, removedThrough = 0, killedThrough = 0;
            for (int i = 0; i < s.Regiments.Count; i++)
            {
                var r = s.Regiments[i];
                soldiersThrough += r.Count;
                int share = regimentLosses != null ? regimentLosses[i] :
                    (int)((long)soldiersThrough * totalRemove / s.AliveSoldiers) - removedThrough;
                removedThrough += share;
                int killedToHere = (int)((long)removedThrough * killed / totalRemove);
                r.Count -= share;
                r.Killed += killedToHere - killedThrough;
                r.Routed += share - (killedToHere - killedThrough);
                killedThrough = killedToHere;
            }
            s.Killed += killed;
            s.Routed += routed;
            s.Deserters += deserters;
        }

        void ResolveKnightSkirmish(Ck3BattleSide side, Ck3BattleSide enemy, bool winning)
        {
            for (int i = 0; i < side.Knights.Count; i++)
            {
                var k = side.Knights[i];
                if (!k.IsActive) continue;
                int kills = Math.Max(0, (int)Math.Round(k.Prowess * (winning ? 0.35f : 0.18f) * (0.6f + NextFloat() * 0.8f)));
                k.Kills += kills;
                // Slight chance of knight wounding in fierce melee
                if (!winning && !k.Wounded && NextFloat() < 0.035f) k.Wounded = true;
            }
        }

        public void SetAftermathNote(string note)
        {
            if (!string.IsNullOrEmpty(note)) LastEventLog = note;
        }

        public string AdvantageSummaryText()
        {
            if (NetAdvantage > 0) return $"{Attacker.RealmName}优势 +{NetAdvantage} (+{NetAdvantage * 2}%伤害)";
            if (NetAdvantage < 0) return $"{Defender.RealmName}优势 +{-NetAdvantage} (+{-NetAdvantage * 2}%伤害)";
            return "双方均势 (优势 0)";
        }

        /// <summary>
        /// Seamless handoff: CK3 Numerical Battle -> Live 3D RTS Battlefield when player zooms in to observe!
        /// Transfers exact surviving troop counts, morale, and CK3 Advantage buff into the RTS regiments.
        /// </summary>
        public void ApplyCk3StateToRtsSim(RtsFieldBattleSim rts)
        {
            if (rts == null || activeField != null || rts.CampaignHandoffUsed || IsFinished) return;
            activeField = rts;
            rts.CampaignHandoffUsed = true;
            attackerFieldUnits = ApplySideToRts(Attacker, rts, Math.Max(0, NetAdvantage));
            defenderFieldUnits = ApplySideToRts(Defender, rts, Math.Max(0, -NetAdvantage));
            rts.InjectTacticalBanner($"亲临第{BattleDay}日·{PhaseLabel(Phase)} · {AdvantageSummaryText()} · 地形{TerrainLabel(Terrain)}");
        }

        static int[] ApplySideToRts(Ck3BattleSide ck3, RtsFieldBattleSim rts, int advLead)
        {
            var units = rts.Units.FindAll(u => u.Side == ck3.Side);
            rts.CommandRating(ck3.Side,ck3.CommanderMartial);
            foreach (var unit in units)
            {
                unit.Stamina=Math.Max(10f,unit.MaxStamina*(1f-ck3.Fatigue*.008f));
                unit.Defense*=1f+ck3.Entrenchment*.55f;
            }
            float advantage = (1f + Math.Min(35, advLead) * 0.012f) * ck3.Readiness;
            if (units.Count == ck3.Regiments.Count)
            {
                var mapped = new int[units.Count];
                bool sameRoster = true;
                for (int i = 0; i < mapped.Length; i++)
                {
                    var regiment = ck3.Regiments[i];
                    if (regiment.EeSpec == null || units[i].EeSpec?.Id != regiment.EeSpec.Id) { sameRoster = false; break; }
                    mapped[i] = rts.Units.IndexOf(units[i]);
                }
                if (sameRoster)
                {
                    for (int i = 0; i < mapped.Length; i++)
                    {
                        var regiment = ck3.Regiments[i];
                        units[i].SoldiersMax = regiment.InitialCount;
                        units[i].EnterCampaignBattle(regiment.Count, ck3.Morale, advantage);
                    }
                    return mapped;
                }
            }
            // Legacy tactical deployments have different regiment boundaries. Apportion the exact side total.
            long capacity = 0, prefix = 0;
            foreach (var unit in units) capacity += unit.SoldiersMax;
            int assigned = 0;
            foreach (var unit in units)
            {
                prefix += unit.SoldiersMax;
                int through = capacity > 0 ? (int)(prefix * ck3.AliveSoldiers / capacity) : 0;
                int count = through - assigned;
                unit.SoldiersMax = Math.Max(unit.SoldiersMax, count);
                unit.EnterCampaignBattle(count, ck3.Morale, advantage);
                assigned = through;
            }
            return null;
        }

        /// <summary>
        /// Seamless return handoff: Live 3D RTS Battlefield -> CK3 Numerical Battle when player zooms back out!
        /// Writes live RTS casualties, deserters, morale & winner back into CK3 so background math resumes seamlessly.
        /// </summary>
        public void ImportFromRtsSim(RtsFieldBattleSim rts)
        {
            if (rts == null || rts != activeField) return;
            activeField = null;

            rts.Summary(out int aAlive, out int dAlive, out _, out _, out float aMor, out float dMor);
            ImportSideFromRts(Attacker, rts, attackerFieldUnits, aAlive, aMor, rts.Side0Deserters);
            ImportSideFromRts(Defender, rts, defenderFieldUnits, dAlive, dMor, rts.Side1Deserters);
            attackerFieldUnits = defenderFieldUnits = null;

            // Advance battle calendar smoothly to reflect RTS combat time observed
            if (rts.Elapsed >= 1.5f && Phase != Ck3BattlePhase.Finished)
                BattleDay += Math.Max(1, (int)(rts.Elapsed / 5.0f));

            if (Phase == Ck3BattlePhase.Maneuver && (rts.TotalMeleeHits > 0 || rts.TotalArrowVolleys > 0 || rts.TotalCannonSalvos > 0))
            {
                Phase = Ck3BattlePhase.EarlyBattle;
                BattleDay = Math.Max(BattleDay, ManeuverDays + 1);
            }
            else if (Phase == Ck3BattlePhase.EarlyBattle && BattleDay > EarlyBattleEndDay)
            {
                Phase = Ck3BattlePhase.LateBattle;
            }

            if (rts.WinnerSide >= 0 && WinnerSide < 0)
            {
                WinnerSide = rts.WinnerSide;
                Phase = Ck3BattlePhase.Pursuit;
                PursuitDaysLeft = PursuitDurationDays;
            }
            RecomputeTerrainAndWidth();
            EvaluateDayPreviewStats();
            LastEventLog = $"退出实时观战，大地图继续推演 · {Attacker.RealmName}余{Attacker.AliveSoldiers:N0}人 / {Defender.RealmName}余{Defender.AliveSoldiers:N0}人";
        }

        static void ImportSideFromRts(Ck3BattleSide ck3, RtsFieldBattleSim rts, int[] fieldUnits, int rtsExitAlive, float rtsMorale, int rtsDeserters)
        {
            int deltaLoss = Math.Max(0, ck3.AliveSoldiers - rtsExitAlive);
            if (deltaLoss > 0)
            {
                int[] regimentLosses = null;
                if (fieldUnits != null)
                {
                    regimentLosses = new int[fieldUnits.Length];
                    for (int i = 0; i < fieldUnits.Length; i++)
                        regimentLosses[i] = ck3.Regiments[i].Count - rts.Units[fieldUnits[i]].SoldiersAlive;
                }
                int des = Math.Min(deltaLoss, Math.Max(0, rtsDeserters));
                int killed = (int)Math.Round((deltaLoss - des) * 0.48f);
                int routed = Math.Max(0, deltaLoss - des - killed);
                ApplyLossesAcrossRegiments(ck3, killed, routed, des, regimentLosses);
            }
            ck3.Morale = Math.Max(0f, Math.Min(100f, rtsMorale));
            float exhausted=0;
            foreach (var unit in rts.Units)
                if (unit.Side==ck3.Side)
                    exhausted+=unit.SoldiersAlive*(1f-unit.Endurance);
            if (rtsExitAlive>0 && rts.Elapsed>0)
                ck3.Fatigue=Math.Clamp(exhausted*125f/rtsExitAlive,0f,100f);
            ck3.RecountSoldiers();
        }
    }
}
