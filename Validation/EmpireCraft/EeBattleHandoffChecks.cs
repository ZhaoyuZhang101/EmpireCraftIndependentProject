using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void EeBattleHandoff()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load();
        var attackers = new CorpsData { id = 11, strength = 900, org = 91 };
        var defenders = new CorpsData { id = 12, strength = 241, org = 57 };
        var campaign = Ck3BattleSimulation.CreateEeTheaterBattle(null, 7, 2, Ck3TerrainType.Plains, false,
            EeBattleTheater.Land, null, 0, attackers, null, "攻", 12, null, 0, defenders, null, "守", 14);
        foreach (var regiment in campaign.Attacker.Regiments) regiment.Count = 0;
        campaign.Attacker.Regiments[0].Count = 1;
        campaign.Attacker.Morale = 4;
        campaign.Attacker.RecountSoldiers();
        foreach (var regiment in campaign.Defender.Regiments) regiment.Count = 0;
        campaign.Defender.Morale = 0;
        campaign.Defender.RecountSoldiers();
        var field = RtsFieldBattleSim.CreateEeBattle(null, EeBattleTheater.Land,
            null, 0, attackers, null, 900, null, 0, defenders, null, 241);
        campaign.ApplyCk3StateToRtsSim(field);
        field.Summary(out int aliveA, out int aliveD, out _, out _, out float moraleA, out float moraleD);
        Check(aliveA == 1 && aliveD == 0, $"RTS entry must conserve one survivor against zero, got {aliveA}/{aliveD}");
        Check(moraleA == 4 && moraleD == 0, "Zooming into battle preserves a broken side's morale");
        Check(field.Units.Count(u => u.IsAlive) == 1, "Destroyed regiments cannot acquire targets");
        int battleDay = campaign.BattleDay;
        campaign.StepBattleDay();
        Check(campaign.BattleDay == battleDay, "Only the observed simulation can advance the battle");
        var living = field.Units.Single(u => u.IsAlive);
        float attack = living.Attack;
        campaign.ApplyCk3StateToRtsSim(field);
        Check(living.Attack == attack, "Duplicate observation cannot stack CK3 advantage");
        field.Tick(2f);
        campaign.ImportFromRtsSim(field);
        Check(campaign.Attacker.AliveSoldiers == 1 && campaign.Defender.AliveSoldiers == 0,
            "Returning from the field preserves the last soldier and the eliminated side");
        battleDay = campaign.BattleDay;
        campaign.ImportFromRtsSim(field);
        Check(campaign.BattleDay == battleDay, "Repeated release cannot advance the same observed days twice");
        var levy = new CorpsData { strength = 3, org = 7 };
        var smallField = RtsFieldBattleSim.CreateEeBattle(null, EeBattleTheater.Land,
            null, 0, levy, null, 3, null, 0, defenders, null, 241);
        Check(smallField.Units.Where(u => u.Side == 0).Sum(u => u.SoldiersAlive) == 3, "A three-person levy deploys exactly three");
        var smallCampaign = Ck3BattleSimulation.CreateEeTheaterBattle(null, 9, 2, Ck3TerrainType.Plains, false,
            EeBattleTheater.Land, null, 0, levy, null, "攻", 12, null, 0, defenders, null, "守", 14);
        Check(smallCampaign.Attacker.Morale == 7, "A new engagement retains the campaign organization's real value");
        CheckMixedHullHandoff(defenders);
        CheckLocalFleetContact();
        Console.WriteLine($"EE campaign/field handoff: {checks} checks passed");
    }

    static void CheckMixedHullHandoff(CorpsData coast)
    {
        var fleet = new FleetData { warships = 5, transports = 3, ee_hulls = new int[EeUnitCatalog.All.Count],
            ee_equipment = new int[(int)EeUnitLine.AirStrike + 1] };
        fleet.ee_hulls[(int)EeUnitId.WarRaft] = 3;
        fleet.ee_hulls[(int)EeUnitId.AircraftCarrier] = 2;
        fleet.ee_equipment[(int)EeUnitLine.AirFighter] = (int)EeUnitId.JetFighter + 1;
        fleet.ee_equipment[(int)EeUnitLine.MeleeInfantry] = (int)EeUnitId.Clubman + 1;
        var campaign = Ck3BattleSimulation.CreateEeTheaterBattle(null, 27, 2, Ck3TerrainType.CoastLittoral, false,
            EeBattleTheater.Littoral, null, 0, null, fleet, "海", 12, null, 0, coast, null, "陆", 14);
        var side = campaign.Attacker;
        side.Regiments.Single(r => r.EeSpec.Id == EeUnitId.AircraftCarrier).Count = 1;
        side.Regiments.Single(r => r.EeSpec.Id == EeUnitId.WarRaft).Count = 61;
        side.RecountSoldiers();
        side.SynchronizeFleet(fleet);
        Check(side.AliveWarships == 3 && fleet.warships == 3, "Independent crew losses leave one carrier and two rafts");
        EeCityMilitarySystem.RegisterCommissionedHull(fleet, EeUnitCatalog.Get(EeUnitId.FleetDestroyer), null);
        RtsFieldBattleSim OpenField() => RtsFieldBattleSim.CreateEeBattle(null, EeBattleTheater.Littoral,
            null, 0, null, fleet, 0, null, 0, coast, null, 0, campaign);

        var field = OpenField();
        campaign.ApplyCk3StateToRtsSim(field);
        var deployed = field.Units.Where(u => u.Side == 0).ToList();
        Check(deployed.All(u => u.EeSpec.Id != EeUnitId.FleetDestroyer) &&
              deployed.All(u => u.SoldiersAlive == side.Regiments.Single(r => r.EeSpec.Id == u.EeSpec.Id).Count),
              "Only the original designs and their actual survivors enter the field");
        var air = deployed.Single(u => u.Domain == EeDomain.Air);
        var marines = deployed.Single(u => u.IsAmphibiousMarine);
        foreach (var unit in deployed.Where(u => u.Domain == EeDomain.Sea)) unit.ApplyDamage(100000f, false, true);
        campaign.ImportFromRtsSim(field);
        side.SynchronizeFleet(fleet);
        side.SynchronizeFleet(fleet);
        Check(side.AliveWarships == 0 && side.AliveSoldiers == air.SoldiersAlive + marines.SoldiersAlive &&
              fleet.warships == 1 && fleet.ee_hulls[(int)EeUnitId.FleetDestroyer] == 1 &&
              fleet.ee_hulls[(int)EeUnitId.WarRaft] == 0 && fleet.ee_hulls[(int)EeUnitId.AircraftCarrier] == 0,
              "The exact sunk designs stay sunk despite surviving aircraft, marines and a separate new commission");
        var reopened = OpenField();
        campaign.ApplyCk3StateToRtsSim(reopened);
        Check(reopened.Units.Where(u => u.Side == 0 && u.Domain == EeDomain.Sea).All(u => !u.IsAlive) &&
              reopened.Units.Where(u => u.Side == 0).Sum(u => u.SoldiersAlive) == side.AliveSoldiers,
              "A second visit cannot deploy a destroyed ship from the campaign manifest");
        campaign.ImportFromRtsSim(reopened);
    }

    static void CheckLocalFleetContact()
    {
        WorldLaws.Reset();
        PortedSystems.Reset();
        var world = Start(FlatGenerator.Generate(256, 128, "EE-WARFARE-WORLD", TerrainPreset.Continents, default));
        world.Activate();
        try
        {
            var realms = world.LiveRealms.Where(r => r.Capital != null).Take(2).ToArray();
            WorldOps.StartWar(world, realms[0], realms[1]);
            var a = new FleetData { id = 8031, kingdom_id = realms[0].Key, warships = 15, org = 95, region_id = 47 };
            var b = new FleetData { id = 8032, kingdom_id = realms[1].Key, warships = 13, org = 94, region_id = 47 };
            NavySystem.Of(realms[0]).Add(a);
            NavySystem.Of(realms[1]).Add(b);
            Ck3BattleSimulation Contact() => Ck3BattleSimulation.CreateEeTheaterBattle(world, 123, 4, Ck3TerrainType.OpenSea, false,
                EeBattleTheater.Naval, realms[0], 0, null, a, "攻", 14, realms[1], 0, null, b, "守", 14);
            var first = Contact();
            Check(first.TryClaimFleets(a, b) && !Contact().TryClaimFleets(a, b), "Only one local battle can own each fleet");
            Check(!Newtonsoft.Json.JsonConvert.SerializeObject(a).Contains("localBattle"), "A transient contact is excluded from campaign saves");
            NavySystem.Fight(1d);
            var field = RtsFieldBattleSim.CreateEeBattle(world, EeBattleTheater.Naval, realms[0], 0, null, a, 0,
                realms[1], 0, null, b, 0, first);
            first.ApplyCk3StateToRtsSim(field);
            NavySystem.Fight(2d);
            Check(a.warships == 15 && b.warships == 13 && a.org == 95 && b.org == 94,
                "Regional combat cannot inflict a second month of losses in either local simulation mode");
            first.ImportFromRtsSim(field);
            first.Defender.Morale = 0;
            for (int day = 0; day < 80 && !first.IsFinished; day++) first.StepBattleDay();
            first.Attacker.SynchronizeFleet(a);
            first.Defender.SynchronizeFleet(b);
            Check(first.WinnerSide == 0 && first.ApplyCampaignOutcome(null, a, null, b) && b.task == "retreat" &&
                  a.localBattle == null && b.localBattle == null && b.warships > 0, "The defeated surviving fleet withdraws and both owners release");
            int hulls = b.warships;
            float morale = b.org;
            NavySystem.Fight(3d);
            var second = Contact();
            Check(b.warships == hulls && b.org == morale && !second.TryClaimFleets(a, b), "Withdrawal prevents regional combat and immediate re-engagement");
            b.task = "patrol";
            b.org = 83;
            Check(!first.ApplyCampaignOutcome(null, a, null, b) && b.task == "patrol", "An old outcome cannot restart a completed withdrawal");
            second = Contact();
            Check(second.Key == first.Key && second.BattleDay == 1 && second.Defender.InitialWarships == hulls &&
                  second.Defender.Morale == 83 && second.TryClaimFleets(a, b), "The same fleets can start a fresh contact with their recovered campaign forces");
            first.ReleaseFleets(a, b);
            Check(a.localBattle == second && b.localBattle == second, "A stale contact cannot release a newer owner");
            second.ReleaseFleets(a, b);
            NavySystem.Fight(4d);
            Check(a.warships + b.warships < first.Attacker.AliveWarships + hulls && b.org < 83,
                "Unclaimed fleets still take normal regional combat losses");
        }
        finally { EmpireWorld.Current = null; }
    }
}
