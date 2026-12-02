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
        Run(w, 2); // 24 months of AI building construction, production & coastal flotilla launch

        int builtBarracks = 0, builtDocks = 0, totalBatches = 0;
        foreach (var r in w.LiveRealms)
        {
            foreach (var c in r.Cities)
            {
                var p = EeCityMilitarySystem.GetOrSyncCityProfile(w, c);
                if (p.Slot(EeMilitaryBuildingKind.Barracks).Level > 0) builtBarracks++;
                if (p.Slot(EeMilitaryBuildingKind.NavalDockyard).Level > 0) builtDocks++;
                for (int k = 0; k < 6; k++) totalBatches += p.Slots[k].ProducedBatches;
            }
        }
        var activeFleets = EeCityMilitarySystem.AllActiveFleets(w).ToList();
        Check(builtBarracks >= w.Cities.Count(c => c.Alive), "AI builds Barracks in every living city");
        Check(builtDocks > 0 && activeFleets.Count > 0, $"Coastal AI cities build Naval Dockyards ({builtDocks}) and launch sea fleets ({activeFleets.Count})");
        Check(totalBatches > 0, "AI military buildings continuously produce unit batches");

        // 3. Tech Progression: Unlocking techs advances Realm Epoch & upgrades all unit lines automatically
        var testRealm = activeFleets[0].realm;
        string cul = TechnologySystem.GetCultureOf(testRealm);
        if (!string.IsNullOrEmpty(cul))
        {
            TechnologySystem.EnsureLoaded();
            foreach (var node in EeUnitCatalog.All)
            {
                if (!string.IsNullOrEmpty(node.RequiredTech))
                    TechnologySystem.ForceResearch(cul, node.RequiredTech);
            }
            // Unlock era gate techs up through Tier 9 (Modern Warfare)
            foreach (string tech in new[] { "stoneworking", "carpentry", "tanning", "writing", "rammed_earth_housing",
                "copper_smelting", "masonry", "tiled_housing", "law_code", "census", "currency", "military_register",
                "bronze_casting", "deep_mining", "silversmithing", "mathematics", "courtyard_housing", "bureaucracy", "taxation", "paper",
                "ironworking", "crossbow", "architecture", "coastal_pilotage", "storied_housing", "postal_roads", "charter_towns", "standing_army",
                "steelmaking", "alchemy", "printing", "movable_type", "ocean_navigation", "ward_housing", "civil_examination",
                "gunpowder", "matchlock", "hongyi_cannon", "scientific_method", "naval_artillery", "urban_housing", "fiscal_reform",
                "industrialization", "banking", "rifling", "steam_ironclads", "steam_press", "secular_philosophy", "political_economy",
                "electricity", "automatic_weapons", "explosives", "motorization", "petrochemistry", "modern_warships", "telegraph", "mass_politics",
                "assault_rifles", "armored_warfare", "aviation", "modern_armor", "naval_aviation", "naval_radar", "computing", "radio" })
            {
                TechnologySystem.ForceResearch(cul, tech);
                TechnologySystem.GetRealmState(testRealm).Adopt(tech);
            }
            EeCityMilitarySystem.UpgradeRealmForcesNow(w, testRealm);
            var sum = EeCityMilitarySystem.BuildSummary(w, testRealm);
            EeUnitCatalog.TryResolveBestInLine(cul, EeUnitLine.MeleeInfantry, sum.EpochTier, out var bestInf, out _);
            EeUnitCatalog.TryResolveBestInLine(cul, EeUnitLine.CavalryArmor, sum.EpochTier, out var bestArmor, out _);
            EeUnitCatalog.TryResolveBestInLine(cul, EeUnitLine.NavalCapital, sum.EpochTier, out var bestShip, out _);
            EeUnitCatalog.TryResolveBestInLine(cul, EeUnitLine.AirFighter, sum.EpochTier, out var bestAir, out _);
            Check(sum.EpochTier >= 8 && bestInf != null && bestInf.EpochTier >= 8 && bestArmor != null && bestArmor.EpochTier >= 8
                && bestShip != null && bestShip.EpochTier >= 7 && bestAir != null && bestAir.Domain == EeDomain.Air,
                $"Unlocking modern techs advances Epoch ({sum.EpochTier}) and upgrades Infantry ({bestInf?.Name}), Armor ({bestArmor?.Name}), Battleships ({bestShip?.Name}), and Fighter Aircraft ({bestAir?.Name})");
        }

        // 4. Background Numerical Battles: Land, Naval & Littoral (Land vs Sea)
        var r0 = activeFleets[0].realm;
        var f0 = activeFleets[0].fleet;
        var r1 = activeFleets.FirstOrDefault(x => x.realm != r0).realm ?? w.LiveRealms.First(x => x != r0);
        var f1 = activeFleets.FirstOrDefault(x => x.realm == r1).fleet ?? new FleetData { id = -999, kingdom_id = r1.Key, warships = 6, org = 100f };

        var ckNaval = Ck3BattleSimulation.CreateEeTheaterBattle(
            w, 1001L, activeFleets[0].seaTile, Ck3TerrainType.OpenSea, false, EeBattleTheater.Naval,
            r0, 0xC94B38u, null, f0, "红方提督", 16, r1, 0x3B78B8u, null, f1, "蓝方提督", 14);
        for (int step = 0; step < 80 && !ckNaval.IsFinished; step++) ckNaval.StepBattleDay();
        Check(ckNaval.WinnerSide >= 0, "Background AI Naval Battle resolves cleanly");

        var ckLittoral = Ck3BattleSimulation.CreateEeTheaterBattle(
            w, 1002L, r1.Capital.Tile, Ck3TerrainType.CoastLittoral, false, EeBattleTheater.Littoral,
            r0, 0xC94B38u, null, f0, "远征舰队提督", 16, r1, 0x3B78B8u, CorpsSystem.Of(r1).FirstOrDefault(), null, "岸防总兵", 15);
        for (int step = 0; step < 80 && !ckLittoral.IsFinished; step++) ckLittoral.StepBattleDay();
        Check(ckLittoral.WinnerSide >= 0, "Background AI Land-vs-Sea Littoral Battle resolves cleanly");

        // 5. Grand 3D RTS Simulation: Pure Land (Combined Arms + Air), Pure Naval, and Land-vs-Sea Littoral!
        var rtsLand = RtsFieldBattleSim.CreateEeBattle(
            w, EeBattleTheater.Land, r0, 0xC94B38u, CorpsSystem.Of(r0).FirstOrDefault(), null, 360,
            r1, 0x3B78B8u, CorpsSystem.Of(r1).FirstOrDefault(), null, 320);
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
            r1, 0x3B78B8u, CorpsSystem.Of(r1).FirstOrDefault(), null, 360);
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

        EmpireWorld.Current = null;
        Console.WriteLine($"PASS EE multi-epoch land/sea/air/littoral warfare ({checks} checks)");
    }
}
