using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void EeWarfare()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        PortedSystems.Reset();
        PortedSystems.Enabled = true;

        // 1. Catalog completeness & Empire Earth Rock-Paper-Scissors + Cross-Domain Counter Matrix
        Check(EeUnitCatalog.All.Count == 54, "54 Empire Earth multi-epoch units across 9 lines");
        for (int line = 0; line <= (int)EeUnitLine.AirStrike; line++)
            Check(EeUnitCatalog.LineSpecs((EeUnitLine)line).Count >= 2, $"line {(EeUnitLine)line} has multi-epoch progression");

        foreach (int hulls in new[] { 0, 1, 2, 3, 8, 25 })
        {
            var fleetRoster = EeCityMilitarySystem.BuildNavalFleetRoster(null, hulls);
            Check(fleetRoster.Where(e => e.Spec.Domain == EeDomain.Sea).Sum(e => e.RawUnits) == hulls,
                $"Naval deployment conserves all {hulls} commissioned hulls");
        }

        var spear = EeUnitCatalog.Get(EeUnitId.SteelPikeman);
        var cav = EeUnitCatalog.Get(EeUnitId.HeavyCataphract);
        var xbow = EeUnitCatalog.Get(EeUnitId.HeavyCrossbow);
        var art = EeUnitCatalog.Get(EeUnitId.HeavyHowitzer);
        var tank = EeUnitCatalog.Get(EeUnitId.BattleTank);
        var atgm = EeUnitCatalog.Get(EeUnitId.AtgmSamSquad);
        var destroyer = EeUnitCatalog.Get(EeUnitId.FleetDestroyer);
        var sub = EeUnitCatalog.Get(EeUnitId.AttackSubmarine);
        var battleship = EeUnitCatalog.Get(EeUnitId.DreadnoughtBattleship);
        var fighter = EeUnitCatalog.Get(EeUnitId.JetFighter);
        var bomber = EeUnitCatalog.Get(EeUnitId.TacticalBomber);

        Check(EeUnitCatalog.CounterMultiplier(spear, cav) >= 1.7f && EeUnitCatalog.CounterMultiplier(cav, xbow) >= 1.6f && EeUnitCatalog.CounterMultiplier(xbow, spear) >= 1.4f,
            "Land RPS: Pikeman > Cavalry > Crossbow > Pikeman");
        Check(EeUnitCatalog.CounterMultiplier(atgm, tank) >= 1.7f && EeUnitCatalog.CounterMultiplier(atgm, bomber) >= 1.8f,
            "Modern ATGM/SAM counters both Main Battle Tanks and Aircraft");
        Check(EeUnitCatalog.CounterMultiplier(destroyer, sub) >= 1.8f && EeUnitCatalog.CounterMultiplier(sub, battleship) >= 1.8f && EeUnitCatalog.CounterMultiplier(battleship, destroyer) >= 1.5f,
            "Naval Triangle: Destroyer > Submarine > Battleship > Destroyer");
        Check(EeUnitCatalog.CounterMultiplier(battleship, spear) >= 1.5f && EeUnitCatalog.CounterMultiplier(art, battleship) >= 1.7f && EeUnitCatalog.CounterMultiplier(spear, battleship) == 0f,
            "Littoral Land-vs-Sea: Battleship shore-bombards land, Coastal Howitzer shells ships, pure melee cannot hit ships at sea");
        Check(EeUnitCatalog.CounterMultiplier(fighter, bomber) >= 2.0f && EeUnitCatalog.CounterMultiplier(bomber, tank) >= 1.7f && EeUnitCatalog.CounterMultiplier(bomber, battleship) >= 1.7f,
            "Air Warfare: Fighter intercepts Bomber; Bomber strikes Tanks and Battleships");

        // 2. City Military Buildings AI Auto-Construction, Auto-Production & Coastal Naval Fleets
        var map = FlatGenerator.Generate(256, 128, "EE-WARFARE-WORLD", TerrainPreset.Continents, default);
        var w = Start(map);
        w.Activate();
        var port = w.Cities.First(c => c.Alive && c.Realm != null &&
            EeCityMilitarySystem.FindPortSeaTile(w, c) >= 0 && CityGatheringSites.TryFind(c, GatheringKind.Fish, out _));
        var r0 = port.Realm;
        var r1 = w.LiveRealms.First(r => r != r0 && r.Capital != null);
        var dry = r1.Capital;
        FlatHarvestResources.StoreCargo(w.Map, r0.Id, port.Id,
            new TownCargo { Wood = 1000, Grain = 500, Stone = 200, Iron = 100, Gold = 40 });
        CityGatheringSites.AdvanceFishing(port, w.Map.Day + 1, false);
        var portWorks = EeCityMilitarySystem.GetOrSyncCityProfile(w, port);
        for (int m = 0; m < 80 && portWorks.Slot(EeMilitaryBuildingKind.NavalDockyard).ProducedBatches == 0; m++)
        {
            w.Month++;
            EeCityMilitarySystem.Month(w);
        }
        Check(portWorks.Slot(EeMilitaryBuildingKind.Barracks).ProducedBatches > 0,
            "Provisioned city builds and trains at an actual barracks");
        Check(portWorks.Slot(EeMilitaryBuildingKind.NavalDockyard).ProducedBatches == 1 &&
            NavySystem.Of(r0).Where(f => f.home_city_id == port.Key).Sum(f => f.warships) == 1,
            "A working shore settlement commissions its first hull");
        Check(EeCityMilitarySystem.GetOrSyncCityProfile(w, dry).Slots.All(s => s.Level == 0 && s.ProducedBatches == 0),
            "An unfunded city cannot build or train");
        int berth = EeCityMilitarySystem.FindPortSeaTile(w, port);
        var f0 = new FleetData { id = 22201, kingdom_id = r0.Key, home_city_id = port.Key, zone_id = berth,
            warships = 9, transports = 2, org = 100 };
        var f1 = new FleetData { id = 22202, kingdom_id = r1.Key, zone_id = berth, warships = 8, transports = 2, org = 100 };
        NavySystem.Of(r1).Add(f1);
        Check(EeCityMilitarySystem.PortAccess(w, port) == EePortAccess.Open, "A neutral flotilla leaves shipping open");
        WorldOps.StartWar(w, r0, r1);
        Check(EeCityMilitarySystem.PortAccess(w, port) == EePortAccess.Blockaded && NavySystem.IsBlockaded(port),
            "An unopposed enemy blocks the actual sea entrance and trade");
        NavySystem.Of(r0).Add(f0);
        Check(EeCityMilitarySystem.PortAccess(w, port) == EePortAccess.Contested && !NavySystem.IsBlockaded(port),
            "An escort contests control at the same port");
        f1.task = "retreat";
        Check(EeCityMilitarySystem.PortAccess(w, port) == EePortAccess.Open, "A withdrawing raider immediately releases a port");
        f1.task = "patrol";
        bool barrier = false;
        for (int t = w.Width; t < w.Map.Count-w.Width && !barrier; t++)
            if (!EeCityMilitarySystem.IsSeaTile(w.Map,t) && t % w.Width > 0 && t % w.Width < w.Width-1 &&
                EeCityMilitarySystem.IsSeaTile(w.Map,t-1) && EeCityMilitarySystem.IsSeaTile(w.Map,t+1))
            {
                barrier = true;
                Check(!EeCityMilitarySystem.SharesApproach(w.Map,t-1,t+1), "Land prevents blockade pressure across an isthmus");
            }
        Check(barrier, "Seed includes an actual isthmus for the sea-control check");
        foreach (var c in w.Cities.Where(c => c.Alive && c.Realm != null && EeCityMilitarySystem.FindPortSeaTile(w,c)<0).Take(1))
            Check(EeCityMilitarySystem.PortAccess(w,c) == EePortAccess.Inland, "Landlocked stores cannot be blockaded");
        // Training availability comes from the host era/policy; troops already issued a design keep it.
        var policy = new ScenarioMilitaryTechnology { Tier = 2 };
        var previousPolicy = EeUnitCatalog.Technology;
        EeUnitCatalog.Technology = policy;
        try
        {
            var veteran = new CorpsData { strength = 400 };
            var early = EeCityMilitarySystem.IssuedSpec(veteran, "test", EeUnitLine.MeleeInfantry, 11);
            policy.Tier = 9;
            var raised = EeCityMilitarySystem.IssuedSpec(new CorpsData(), "test", EeUnitLine.MeleeInfantry, 11);
            var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<CorpsData>(
                Newtonsoft.Json.JsonConvert.SerializeObject(veteran));
            Check(early != null && raised.EpochTier > early.EpochTier &&
                EeCityMilitarySystem.IssuedSpec(loaded, "test", EeUnitLine.MeleeInfantry, 0).Id == early.Id,
                "Equipment survives era changes, facility closure and save/load");
            policy.Forbidden = raised.Id;
            var restricted = EeCityMilitarySystem.IssuedSpec(new CorpsData(), "test", EeUnitLine.MeleeInfantry, 11);
            Check(restricted.Id != raised.Id && restricted.EpochTier <= policy.Tier,
                "Future tech tree can withhold a particular design");
            policy.Forbidden = null;
            policy.Tier = 1;
            var originalFleet = new FleetData { warships = 6 };
            var firstRoster = EeCityMilitarySystem.BuildNavalFleetRoster(null, 6, fleet: originalFleet);
            policy.Tier = 9;
            var oldRoster = EeCityMilitarySystem.BuildNavalFleetRoster(null, 6, fleet: originalFleet);
            var newRoster = EeCityMilitarySystem.BuildNavalFleetRoster(null, 6, fleet: new FleetData { warships = 6 });
            Check(firstRoster.Select(x => x.Spec.Id).SequenceEqual(oldRoster.Select(x => x.Spec.Id))
                && newRoster.Any(x => x.Spec.EpochTier >= 7), "Old flotillas keep hull designs while new ones use the era");
            for (int hulls = 0; hulls <= 11; hulls++)
                Check(EeCityMilitarySystem.BuildNavalFleetRoster(null, hulls).Where(x => x.Spec.Domain == EeDomain.Sea)
                    .Sum(x => x.RawUnits) == hulls, $"Modern mixed fleet preserves {hulls} actual hulls");
            Check(EeCityMilitarySystem.BuildNavalFleetRoster(null, 5, true, new FleetData { warships = 5, transports = 0 })
                .All(e => e.Spec.Domain != EeDomain.Land), "A fleet without transports cannot deploy landing troops");
        }
        finally { EeUnitCatalog.Technology = previousPolicy; }

        // 4. Background Numerical Battles: Land, Naval & Littoral (Land vs Sea)
        var beforeBattlePolicy = EeUnitCatalog.Technology;
        EeUnitCatalog.Technology = new ScenarioMilitaryTechnology { Tier = 9 };
        try
        {
            var land0 = new CorpsData { strength = 360, home_city_id = port.Key, kingdom_id = r0.Key };
            var land1 = new CorpsData { strength = 320, home_city_id = dry.Key, kingdom_id = r1.Key };
            foreach (var c in new[] { port, dry })
                foreach (var slot in EeCityMilitarySystem.GetOrSyncCityProfile(w,c).Slots) slot.Level = 9;
            var ckNaval = Ck3BattleSimulation.CreateEeTheaterBattle(
                w, 1001L, berth, Ck3TerrainType.OpenSea, false, EeBattleTheater.Naval,
                r0, 0xC94B38u, null, f0, "红方提督", 16, r1, 0x3B78B8u, null, f1, "蓝方提督", 14);
            for (int step = 0; step < 80 && !ckNaval.IsFinished; step++) ckNaval.StepBattleDay();
            Check(ckNaval.WinnerSide >= 0, "Background AI Naval Battle resolves cleanly");

            var ckLittoral = Ck3BattleSimulation.CreateEeTheaterBattle(
                w, 1002L, r1.Capital.Tile, Ck3TerrainType.CoastLittoral, false, EeBattleTheater.Littoral,
                r0, 0xC94B38u, null, f0, "远征舰队提督", 16, r1, 0x3B78B8u, land1, null, "岸防总兵", 15);
            for (int step = 0; step < 80 && !ckLittoral.IsFinished; step++) ckLittoral.StepBattleDay();
            Check(ckLittoral.WinnerSide >= 0, "Background AI Land-vs-Sea Littoral Battle resolves cleanly");

            // 5. Grand 3D RTS Simulation: Pure Land (Combined Arms + Air), Pure Naval, and Land-vs-Sea Littoral!
            var rtsLand = RtsFieldBattleSim.CreateEeBattle(
                w, EeBattleTheater.Land, r0, 0xC94B38u, land0, null, 360,
                r1, 0x3B78B8u, land1, null, 320);
            for (int t = 0; t < 120; t++) rtsLand.Tick(0.1f);
            Check(rtsLand.TotalArrowVolleys + rtsLand.TotalCannonSalvos + rtsLand.TotalMeleeHits > 0,
                "3D RTS Land Battle with Tanks, Infantry, Artillery & Aircraft exchanges fire automatically");

            var rtsNaval = RtsFieldBattleSim.CreateEeBattle(
                w, EeBattleTheater.Naval, r0, 0xC94B38u, null, f0, 360, r1, 0x3B78B8u, null, f1, 300);
            for (int t = 0; t < 120; t++) rtsNaval.Tick(0.1f);
            Check(rtsNaval.Units.All(u => u.Domain == EeDomain.Sea || u.Domain == EeDomain.Air)
                && rtsNaval.TotalArrowVolleys + rtsNaval.TotalCannonSalvos > 0,
                "3D RTS Naval Battle deploys Escorts, Capital Ships & Strike/Carrier squadrons and exchanges salvos");

            var rtsLittoral = RtsFieldBattleSim.CreateEeBattle(
                w, EeBattleTheater.Littoral, r0, 0xC94B38u, null, f0, 420,
                r1, 0x3B78B8u, land1, null, 360);
            for (int t = 0; t < 140; t++) rtsLittoral.Tick(0.1f);
            bool shipsStayedInSea = rtsLittoral.Units.Where(u => u.IsAlive && u.Domain == EeDomain.Sea)
                .All(u => rtsLittoral.SeaOnWestSide ? u.X <= rtsLittoral.ShorelineX - 2.5f : u.X >= rtsLittoral.ShorelineX + 2.5f);
            bool landDefendersStayedOnShore = rtsLittoral.Units.Where(u => u.IsAlive && u.Domain == EeDomain.Land && !u.IsAmphibiousMarine)
                .All(u => rtsLittoral.SeaOnWestSide ? u.X >= rtsLittoral.ShorelineX + 0.8f : u.X <= rtsLittoral.ShorelineX - 0.8f);
            Check(shipsStayedInSea && landDefendersStayedOnShore && rtsLittoral.TotalArrowVolleys + rtsLittoral.TotalCannonSalvos > 0,
                "3D RTS Littoral (Land vs Sea) enforces shoreline domain physics while exchanging cross-shore bombardment");

            // Test manual RTS Move & Focus-Target commands
            var friendly = rtsLittoral.Units.FirstOrDefault(u => u.Side == 0 && u.IsCombatCapable);
            var hostile = rtsLittoral.Units.FirstOrDefault(u => u.Side == 1 && u.IsCombatCapable);
            if (friendly != null && hostile != null)
            {
                rtsLittoral.PlayerAiAutoControl = false;
                rtsLittoral.IssueMoveOrder(friendly.UnitId, -10f, 4f);
                Check(friendly.HasManualMoveOrder, "RTS Move Order accepted");
                rtsLittoral.IssueTargetOrder(friendly.UnitId, hostile.UnitId);
                Check(friendly.ManualTargetUnitId == hostile.UnitId && !friendly.HasManualMoveOrder, "RTS Target Order accepted");
            }

        }
        finally { EeUnitCatalog.Technology = beforeBattlePolicy; }
        // Rebase two separately commissioned ship designs at the same port.
        var ships = NavySystem.Of(r0);
        ships.Clear();
        var oldSquadron = new FleetData { id = 22003, kingdom_id = r0.Key, home_city_id = port.Key, transports = 2 };
        var newSquadron = new FleetData { id = 22004, kingdom_id = r0.Key, home_city_id = port.Key, transports = 1 };
        ships.Add(oldSquadron);
        ships.Add(newSquadron);
        EeCityMilitarySystem.RegisterCommissionedHull(oldSquadron, destroyer, r0);
        EeCityMilitarySystem.RegisterCommissionedHull(newSquadron, sub, r0);
        NavySystem.Organize(r0, new System.Collections.Generic.List<City> { port }, w.Month);
        var combined = ships.Single();
        var roster = EeCityMilitarySystem.BuildNavalFleetRoster(r0,combined.warships,fleet:combined);
        Check(combined.warships==2 && combined.transports==3 &&
            roster.Any(e=>e.Spec.Id==destroyer.Id && e.RawUnits==1) &&
            roster.Any(e=>e.Spec.Id==sub.Id && e.RawUnits==1), "Home port consolidation preserves the purchased hull types and transports");
        EmpireWorld.Current = null;
        Console.WriteLine($"PASS EE multi-epoch land/sea/air/littoral warfare ({checks} checks)");
        EeBattleHandoff();
        EeBattleShore();
    }
    sealed class ScenarioMilitaryTechnology : IMilitaryTechnology
    {
        public int Tier;
        public EeUnitId? Forbidden;
        public int EpochOf(string culture) => Tier;
        public bool CanTrain(string culture, EeUnitSpec unit) => unit.Id != Forbidden;
    }

}
