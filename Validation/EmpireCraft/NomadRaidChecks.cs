using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // The steppe's hardship is the season at each realm's capital, and its year is settled in its own midwinter
    // (NomadRaidSystem.Seams).
    public static void NomadSeasons()
    {
        checks = 0;
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset();
        var map = FlatGenerator.Generate(128,64,"NOMAD-SEASONS",TerrainPreset.Continents,default);
        var world = new EmpireWorld(map,8192);
        world.Activate();
        Realm Found(string name, int tile, string culture, float january, float july)
        {
            var leader = WorldOps.Birth(world,name,Sex.Male,WorldOps.NewClan(world,name),null,null,null,30);
            var realm = WorldOps.FoundRealmAt(world,name,0x557788,tile,name,leader);
            realm.GetOrCreate().realm_culture = culture;
            for (int m = 0; m < 12; m++) map.Temperature[realm.Capital.Tile * 12 + m] = m < 2 || m == 11 ? january : m > 4 && m < 8 ? july : 5f;
            return realm;
        }
        int[] north = Enumerable.Range(0,map.Count).Where(t => map.Latitude(t) > 5 && world.Settleable(t)).ToArray();
        int[] south = Enumerable.Range(0,map.Count).Where(t => map.Latitude(t) < -5 && world.Settleable(t)).ToArray();
        var cold = Found("北",north[0],"Youmu",-20f,18f);
        var warm = Found("暖",north[north.Length / 2],"Youmu",12f,28f);
        var farmer = Found("农",north[north.Length - 1],"Huaxia",-20f,18f);
        var austral = Found("南",south[south.Length / 2],"Youmu",20f,-10f);
        void To(int month) { while (world.Month < month) { world.Month++; RaidMonth(); } }
        To(11);
        Check(new[] { cold, warm, farmer, austral }.All(r => NomadRaidSystem.State(r).pressure_at < 0d),"A world's first winter passes before anyone rides");
        To(12);
        SteppeState c = NomadRaidSystem.State(cold), h = NomadRaidSystem.State(warm), s = NomadRaidSystem.State(austral);
        Check(c.pressure_at == 12d && c.era > SteppeRules.WinterBase && h.pressure_at == 12d && h.era == 0f,
            $"January weighs on the nomads whose capital freezes and not on the warm: {c.era} {h.era}");
        Check(s.pressure_at < 0d && NomadRaidSystem.State(farmer).pressure_at < 0d,"The south waits for its own winter, and settled peoples are not assessed");
        float winter = c.pressure;
        To(16);
        Check(c.era == 0f && c.pressure < winter && c.pressure_at == 12d,"Spring lifts the hardship without a new yearly round");
        To(18);
        Check(s.pressure_at == 18d && s.era > SteppeRules.WinterBase && c.pressure_at == 12d,"July is the southern nomads' midwinter");
        To(24);
        Check(c.pressure_at == 24d && c.era > SteppeRules.WinterBase && s.era == 0f,"The next January brings the northern winter back");
        Check(c.herd == 0f,"Herds are full when neither famine nor disaster struck: " + c.herd);
        Console.WriteLine("PASS NomadSeasons: " + checks + " checks");
    }

    // One month of the raids the way the game runs it (PortedSystems.Run): the whole yearly round within the month.
    static void RaidMonth()
    {
        double? budget = SimulationFrameBudget.ServerMilliseconds; bool frozen = SimWatch.Frozen;
        SimulationFrameBudget.ServerMilliseconds = 1000d; SimWatch.Frozen = true;
        try { NomadRaidSystem.TryMonthlyScan(); YearlySlices.PumpAll(); }
        finally { SimWatch.Frozen = frozen; SimulationFrameBudget.ServerMilliseconds = budget; }
    }

    // A hard winter sends a steppe realm against its settled neighbour; the raid takes loot, not land, and ends.
    public static void NomadRaid()
    {
        checks = 0;
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset(); LM.LoadFile(System.IO.Path.Combine(DataFolder(),"Locales","ch.json")); LM.Language = "ch";
        var map = FlatGenerator.Generate(128,64,"TOWN-WALLS",TerrainPreset.Continents,default);
        map.NaturalProvinces = null;
        var world = new EmpireWorld(map,8192);
        PortedSystems.Reset(); PortedSystems.Enabled = true;   // a war then ends through the mod's own war end
        world.Activate();
        int seat = Enumerable.Range(0,map.Count).First(t => t % world.Width > 5 && t % world.Width < world.Width - 6 && map.Latitude(t) > 5 &&
            t / world.Width < world.Height - 4 &&
            Enumerable.Range(-3,7).All(x => Enumerable.Range(-3,7).All(y => world.Settleable(t + x + y * world.Width))));
        Realm Found(string name, int tile, string culture, RegimeType regime)
        {
            var leader = WorldOps.Birth(world,name,Sex.Male,WorldOps.NewClan(world,name),null,null,null,30);
            var realm = WorldOps.FoundRealmAt(world,name,0x557788,tile,name,leader);
            realm.GetOrCreate().realm_culture = culture;
            realm.SetRegimeType(regime); realm.GetOrCreate().regime_manually_selected = true; realm.LoadRegime();
            realm.Capital.Population = culture == "Youmu" ? 20000d : 5000d;
            return realm;
        }
        var steppe = Found("草原",seat,"Youmu",RegimeType.YouMu);
        var settled = Found("农耕",seat + 3,"Huaxia",RegimeType.LvLing);
        WorldOps.ClaimTile(world,steppe.Capital,seat + 1);
        WorldOps.ClaimTile(world,settled.Capital,seat + 2);
        using (var first = PortedSystems.Month(world).GetEnumerator()) first.MoveNext();   // the game's first step: the mod's hooks and the people
        PopulationBridge.After(world);
        for (int m = 0; m < 12; m++) map.Temperature[seat * 12 + m] = m < 2 || m == 11 ? -30f : 15f;
        CorpsSystem.Of(steppe).Add(new CorpsData { id = world.TakeRecordId(), kingdom_id = steppe.Id, home_city_id = steppe.Capital.Id,
            zone_id = seat, target_zone_id = seat, strength = 3000, full = 3000, org = 100, task = "reserve" });
        var logged = new System.Collections.Generic.List<string>();
        var sink = LogService.Sink; LogService.Sink = (level, message) => logged.Add(message);
        War war = null; int launched = 0;
        while (war == null && world.Month < 240)
        {
            world.Month++;
            if (world.MonthOfYear == 1) steppe.Capital.GetOrCreate().disaster_level = 3;   // a hard year for the herds too
            steppe.Capital.GetOrCreate().disaster_until = world.Month + 2;
            RaidMonth();
            war = world.LiveWars.FirstOrDefault(x => x.GetEmpireWarType() == EmpireWarType.劫掠); launched = world.Month;
        }
        Check(war != null,"A hard winter sends the steppe against its settled neighbour: " + string.Join(" | ", logged.TakeLast(4)));
        Check(world.MonthOfYear == 1 && war.IsAttacker(steppe) && war.IsDefender(settled),"The raid rides out in midwinter");
        double steppePeople = CityPopulationSystem.GetBackgroundTotal(steppe.Capital), settledPeople = CityPopulationSystem.GetBackgroundTotal(settled.Capital);
        Realm taker = steppe;
        Check(!WorldActions.CaptureHandler(settled.Capital,ref taker) && settled.Capital.Realm == settled &&
            CityPopulationSystem.GetBackgroundTotal(settled.Capital) < settledPeople && CityPopulationSystem.GetBackgroundTotal(steppe.Capital) > steppePeople,
            "A stormed city is sacked: people carried off, and it keeps its realm");
        Check(war.HasEnded() && NomadRaidSystem.State(steppe).raid_war_id < 0 && NomadRaidSystem.State(steppe).last_raid_at == launched,
            "One city is enough for a lone raider: the war is over: " + string.Join(" | ", logged.TakeLast(3)));
        for (int i = 0; i < 12; i++) { world.Month++; steppe.Capital.GetOrCreate().disaster_until = world.Month + 2; RaidMonth(); }
        Check(!world.LiveWars.Any(),"The raiders rest the next winter, however hard");
        LogService.Sink = sink;
        Console.WriteLine("PASS NomadRaid: " + checks + " checks, launched month " + launched);
    }
}
