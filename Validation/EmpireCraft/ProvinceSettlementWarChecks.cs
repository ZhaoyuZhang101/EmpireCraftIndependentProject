using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void ProvinceSettlementWar()
    {
        checks = 0;
        WorldLaws.Reset();
        GameData.Folder = DataFolder();
        RuleData.Load();

        CheckSubordinateFiveStageHierarchy();
        CheckForwardColonizationFoundsNewCapital();
        CheckCapitalOnlyBigProvinceCapture();
        CheckAllSettlementsRequiredCaptureIncludingVillages();
        CheckReverseOrderCaptureAndDistrictBinding();
        CheckSubordinateStageSaveRoundTrip();
        CheckEstablishedFarmFrontage();
        CheckDecoupledAdministrativePlanning();
        CheckCultureSpecificProvinceNaming();
        CheckPerCulturePlayerProvinceRename();
        CheckEarthCk3EurasiaProvinces();

        EmpireWorld.Current = null;
        Console.WriteLine("PASS province settlement hierarchy & wartime capture (" + checks + " checks)");
    }

    static EmpireWorld BuildFourProvinceWorld(string seed, out City defenderCapital, out Realm attacker, out Realm defender, out int[] provinceAnchors)
    {
        var world = PioneerFixture(timber: 0, prepareMap: PartitionPlain);
        var map = world.Map;
        // PioneerFixture creates 1 realm with capital at (18,16) in a 2x2 province block (18..19, 16..17).
        defenderCapital = world.Cities[0];
        defender = defenderCapital.Realm;

        // Claim 3 neighboring 2x2 natural provinces to form a 4-province grand province:
        //   P0 (capital): (18..19, 16..17)
        //   P1 (west):    (16..17, 16..17)
        //   P2 (north):   (18..19, 14..15)
        //   P3 (east):    (20..21, 16..17)
        int p1 = map.Index(16, 16);
        int p2 = map.Index(18, 14);
        int p3 = map.Index(20, 16);
        Check(GodOps.ClaimTileByGod(world, defenderCapital, p1, out _), "Capital claims western natural province.");
        Check(GodOps.ClaimTileByGod(world, defenderCapital, p2, out _), "Capital claims northern natural province.");
        Check(GodOps.ClaimTileByGod(world, defenderCapital, p3, out _), "Capital claims eastern natural province.");
        Check(defenderCapital.Tiles.Count == 16, "Grand province spans 4 natural provinces (16 tiles), got " + defenderCapital.Tiles.Count);

        // Found an attacking realm safely away from defenderCapital.
        int attackerSeat = map.Index(32, 16);
        attacker = EmpireBootstrap.FoundHouse(world, attackerSeat);
        Check(attacker != null && attacker != defender, "Attacker realm founded cleanly.");

        provinceAnchors = new[] { defenderCapital.Tile, p1, p2, p3 };
        world.Activate();
        return world;
    }

    static void CheckSubordinateFiveStageHierarchy()
    {
        var world = BuildFourProvinceWorld("PROV-STAGE", out var capital, out _, out _, out var anchors);
        var map = world.Map;
        int initialCityCount = world.Cities.Count;

        // Reject founding inside the capital's own province (non-manual)
        int sameProvOtherTile = map.Index(19, 17);
        Check(ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, sameProvOtherTile, out string sameReason) == null
            && sameReason == "settlement_same_province_as_capital",
            "Auto-founding rejects capital's own natural province: " + sameReason);

        // Reject founding outside the capital's territory
        int outsideTile = map.Index(10, 16);
        Check(ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, outsideTile, out string outReason) == null
            && outReason == "settlement_outside_capital",
            "Founding subordinate settlement outside capital territory must fail: " + outReason);

        // Found a subordinate settlement inside an owned non-capital natural province -> starts as 聚落 (Hamlet)
        var sub = ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, anchors[1], out string okReason);
        Check(sub != null && okReason == null, "Founding subordinate settlement in owned natural province succeeds.");
        Check(ProvinceSettlementSystem.StageOf(sub) == SubordinateSettlementStage.Hamlet
            && sub.stage == 0 && !sub.town && !sub.walled,
            "New subordinate settlement starts at Hamlet (聚落).");
        Check(RuralSettlementSystem.CityOf(sub) == capital && world.CityAt(anchors[1]) == capital,
            "Subordinate settlement ownership stays attached to parent capital.");
        Check(world.Cities.Count == initialCityCount,
            "Founding subordinate settlement inside capital territory does not spawn a new capital City.");

        // Second subordinate settlement in the same province is rejected (1 county seat per province)
        int p1SecondTile = map.Index(17, 17);
        Check(ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, p1SecondTile, out string dupReason) == null
            && dupReason == "settlement_province_already_has_seat",
            "At most one county settlement per natural province: " + dupReason);

        // Walk through the complete 5-stage evolution ladder: 聚落 -> 村庄 -> 小镇 -> 小城 -> 大城
        var expectedStages = new[]
        {
            (SubordinateSettlementStage.Hamlet, false, false, 0.5f, 0.20f, "聚落"),
            (SubordinateSettlementStage.Village, false, false, 1.0f, 0.28f, "村"),
            (SubordinateSettlementStage.Town, true, false, 2.5f, 0.42f, "镇"),
            (SubordinateSettlementStage.SmallCity, true, true, 4.5f, 0.56f, "县"),
            (SubordinateSettlementStage.LargeCity, true, true, 7.0f, 0.72f, "城")
        };

        for (int i = 0; i < expectedStages.Length; i++)
        {
            var (stage, expectTown, expectWalled, expectWeight, expectStrength, expectSuffix) = expectedStages[i];
            ProvinceSettlementSystem.SetStage(sub, stage);
            Check(ProvinceSettlementSystem.StageOf(sub) == stage, "StageOf matches " + stage);
            Check(RuralSettlementSystem.Tier(sub) == (int)stage, "RuralSettlementSystem.Tier matches " + stage);
            Check(sub.town == expectTown && sub.walled == expectWalled, "town/walled sync for " + stage);
            Check(Math.Abs(ProvinceSettlementSystem.PopulationWeight(sub) - expectWeight) < 0.001f, "PopulationWeight for " + stage);
            Check(Math.Abs(ProvinceSettlementSystem.CatalogStrength(sub) - expectStrength) < 0.001f, "CatalogStrength for " + stage);
            Check(ProvinceSettlementSystem.SuffixFor(sub) == expectSuffix, "SuffixFor for " + stage);
            Check(!string.IsNullOrWhiteSpace(ProvinceSettlementSystem.StageName(sub)), "StageName non-empty for " + stage);
            Check(RuralSettlementSystem.CityOf(sub) == capital && world.Cities.Count == initialCityCount,
                "Even at " + stage + ", a subordinate only secedes after meeting the distance, age and population checks.");
        }

        // Monthly simulation automatically founds a new 聚落 in one of the remaining unseated provinces (p2 or p3)
        capital.Population = 900;
        int beforeSubs = ProvinceSettlementSystem.StandingSubordinates(capital).Count;
        FlatHarvestResources.StoreCargo(world.Map,capital.Realm.Id,capital.Id,new TownCargo{Wood=6});
        SettleCounty(world);
        var afterSubs = ProvinceSettlementSystem.StandingSubordinates(capital);
        Check(afterSubs.Count == beforeSubs + 1, "MonthTick establishes a new county Hamlet in an unseated owned province.");
        var autoMade = afterSubs.First(s => s.id != sub.id);
        Check(ProvinceSettlementSystem.StageOf(autoMade) == SubordinateSettlementStage.Hamlet,
            "Auto-founded county settlement starts as Hamlet (聚落).");
        Check(RuralSettlementSystem.CityOf(autoMade) == capital && world.Cities.Count == initialCityCount,
            "Auto-founded county settlement stays under parent capital.");

        // Advance time >= 2.5 years -> TryPromoteSubordinate promotes Hamlet -> Village
        autoMade.founded = GameClock.Now - 3.0 * 12.0;
        Check(ProvinceSettlementSystem.TryPromoteSubordinate(world, capital, autoMade),
            "Hamlet promotes to Village once age threshold is met.");
        Check(ProvinceSettlementSystem.StageOf(autoMade) == SubordinateSettlementStage.Village,
            "Promoted stage is Village (村庄).");
    }

    static void CheckForwardColonizationFoundsNewCapital()
    {
        var world = BuildFourProvinceWorld("PROV-COLONIZE", out var capital, out _, out var realm, out _);
        var map = world.Map;
        int frontierSite = map.Index(8, 16);
        Check(world.TileCity[frontierSite] < 0, "Frontier site is unclaimed.");
        int citiesBefore = world.Cities.Count;

        // Forward colonization outside owned land creates a brand-new City (new 首府)
        var newCapital = WorldOps.FoundCity(world, frontierSite, realm, "边州首府");
        Check(newCapital != null && newCapital != capital && newCapital.Realm == realm,
            "Forward colonization creates a distinct new capital City in the same realm.");
        Check(world.Cities.Count == citiesBefore + 1, "City count increases by 1 for forward-colonized capital.");
        Check(ProvinceSettlementSystem.StandingSubordinates(capital).Count == 0,
            "Forward colonization does not register as a subordinate settlement under the old capital.");
    }

    static void CheckCapitalOnlyBigProvinceCapture()
    {
        // Case 1: Taking the capital seat directly immediately captures the entire 4-province grand province
        {
            var world = BuildFourProvinceWorld("PROV-CAP-ONLY-1", out var capital, out var attacker, out var defender, out _);
            world.StartWar(attacker, defender, WarKinds.Normal);
            var statusBefore = ProvinceSettlementSystem.EvaluateCaptureStatus(capital, attacker);
            Check(statusBefore.TotalSettlements == 1 && statusBefore.CapitalOnly,
                "Grand province with no subordinate settlements is CapitalOnly.");

            var capZone = capital.SeatCell().Zone;
            Check(capital.AddOccupiedTileZone(attacker, capZone, landing: true), "Attacker occupies capital seat.");
            Check(capital.Realm == attacker,
                "In a capital-only grand province, occupying the capital immediately transfers full control of the whole province.");
            Check(capital.Tiles.All(t => world.RealmAt(t) == attacker),
                "All 16 tiles across all 4 natural provinces belong to attacker after capital falls.");
        }

        // Case 2: Occupying empty tiles without touching the capital does NOT transfer a capital-only province
        {
            var world = BuildFourProvinceWorld("PROV-CAP-ONLY-2", out var capital, out var attacker, out var defender, out _);
            world.StartWar(attacker, defender, WarKinds.Normal);
            var capZone = capital.SeatCell().Zone;
            foreach (var z in capital.Zones.ToList())
            {
                if (z.Index == capZone.Index) continue;
                capital.AddOccupiedTileZone(attacker, z, landing: true);
            }
            Check(capital.Realm == defender,
                "Occupying 15/16 empty tiles without occupying the capital must NOT capture the grand province.");
            Check(capital.GetFinishedCaptureWinner() == null,
                "GetFinishedCaptureWinner returns null while capital remains unoccupied.");

            capital.AddOccupiedTileZone(attacker, capZone, landing: true);
            Check(capital.Realm == attacker,
                "Once the capital is occupied, the grand province immediately transfers to attacker.");
        }
    }

    static void CheckAllSettlementsRequiredCaptureIncludingVillages()
    {
        var world = BuildFourProvinceWorld("PROV-ALL-SETTLEMENTS", out var capital, out var attacker, out var defender, out var anchors);
        var map = world.Map;

        // Place 3 subordinate settlements across the 3 non-capital provinces: Hamlet (聚落), Village (村庄), SmallCity (小城)
        var hamlet = ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, anchors[1], out _, SubordinateSettlementStage.Hamlet);
        var village = ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, anchors[2], out _, SubordinateSettlementStage.Village);
        var county = ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, anchors[3], out _, SubordinateSettlementStage.SmallCity);
        Check(hamlet != null && village != null && county != null, "Created hamlet, village, and county small city.");

        var capZone = capital.SeatCell().Zone;
        var hamletZone = world.CellAt(hamlet.x, hamlet.y).Zone;
        var villageZone = world.CellAt(village.x, village.y).Zone;
        var countyZone = world.CellAt(county.x, county.y).Zone;

        world.StartWar(attacker, defender, WarKinds.Normal);
        var initial = ProvinceSettlementSystem.EvaluateCaptureStatus(capital, attacker);
        Check(initial.TotalSettlements == 4 && !initial.CapitalOnly,
            "Grand province requires occupying 4 settlements (capital + hamlet + village + small city), got " + initial.TotalSettlements);

        bool prevSparing = RuralSettlementSystem.Sparing;
        RuralSettlementSystem.Sparing = true;
        try
        {
            // Step 1: Occupy the Capital FIRST -> must NOT capture/surrender the big province!
            capital.AddOccupiedTileZone(attacker, capZone, landing: true);
            var afterCap = ProvinceSettlementSystem.EvaluateCaptureStatus(capital, attacker);
            Check(capital.Realm == defender,
                "Taking the capital alone must NOT capture a grand province that still holds unoccupied subordinate settlements.");
            Check(afterCap.CapitalOccupiedByHostiles && afterCap.OccupiedByHostiles == 1 && !afterCap.AllOccupiedByHostiles,
                "Capture status reports 1/4 settlements occupied after capital falls.");

            // Step 2: Occupy the county SmallCity AND all empty tiles (14/16 tiles = 87.5%), leaving ONLY hamlet & village
            capital.AddOccupiedTileZone(attacker, countyZone, landing: true);
            foreach (var z in capital.Zones.ToList())
            {
                if (z.Index == capZone.Index || z.Index == countyZone.Index ||
                    z.Index == hamletZone.Index || z.Index == villageZone.Index)
                    continue;
                capital.AddOccupiedTileZone(attacker, z, landing: true);
            }
            Check(capital.Realm == defender && capital.GetFinishedCaptureWinner() == null,
                "Occupying 87.5% of tiles including capital & county city still cannot capture the province while hamlet/village stand.");

            // Step 3: Encircled hamlet & village with no troops must NOT auto-flip in FrontLineCleanup
            Check(CorpsSystem.Enabled, "CorpsSystem is active so FrontLineCleanup evaluates pockets.");
            FrontLineCleanup.Monthly();
            Check(FrontSystem.Controller(villageZone) == defender && FrontSystem.Controller(hamletZone) == defender,
                "FrontLineCleanup must never auto-flip standing villages or hamlets without occupying them.");
            Check(capital.Realm == defender, "Grand province stays defender-owned after FrontLineCleanup.");

            // Step 4: Occupy the Hamlet -> now 3/4 settlements occupied (ONLY the Village remains!)
            capital.AddOccupiedTileZone(attacker, hamletZone, landing: true);
            var afterHamlet = ProvinceSettlementSystem.EvaluateCaptureStatus(capital, attacker);
            Check(afterHamlet.OccupiedByHostiles == 3 && afterHamlet.TotalSettlements == 4 && !afterHamlet.AllOccupiedByHostiles,
                "3/4 settlements occupied with only the Village remaining.");
            Check(capital.Realm == defender && capital.GetFinishedCaptureWinner() == null,
                "Even a single unoccupied Village (村庄) must prevent full control of the grand province.");

            // Step 5: Occupy the final Village -> ALL 4/4 settlements occupied -> immediate full province capture!
            capital.AddOccupiedTileZone(attacker, villageZone, landing: true);
            Check(capital.Realm == attacker,
                "Occupying the final remaining Village completes full occupation and immediately transfers the grand province.");
            Check(capital.Tiles.All(t => world.RealmAt(t) == attacker),
                "All 4 natural provinces now belong to attacker.");
            var transferredSubs = ProvinceSettlementSystem.StandingSubordinates(capital);
            Check(transferredSubs.Count == 3 && transferredSubs.All(s => RuralSettlementSystem.CityOf(s) == capital),
                "All 3 standing subordinate settlements transfer intact under the conquered capital.");
        }
        finally
        {
            RuralSettlementSystem.Sparing = prevSparing;
        }
    }

    static void CheckReverseOrderCaptureAndDistrictBinding()
    {
        var world = BuildFourProvinceWorld("PROV-REVERSE", out var capital, out var attacker, out var defender, out var anchors);
        var village = ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, anchors[1], out _, SubordinateSettlementStage.Village);
        Check(village != null, "Placed village in western province.");

        var capZone = capital.SeatCell().Zone;
        var villageZone = world.CellAt(village.x, village.y).Zone;
        var villageDistrict = CityDistricts.ZonesOf(capital, villageZone);
        int villagePid = world.Map.NaturalProvinces.ProvinceAt(anchors[1]);
        var villageProvTiles = world.Map.NaturalProvinces.TilesOf(villagePid);
        Check(!CityDistricts.SameDistrict(capital, capZone, villageZone),
            "Subordinate village keeps its own distinct wartime district separate from the capital.");
        Check(villageProvTiles.All(t => villageDistrict.Any(z => z.Index == t)),
            "Village district encompasses all tiles of its single-seat natural province.");

        world.StartWar(attacker, defender, WarKinds.Normal);
        bool prevSparing = RuralSettlementSystem.Sparing;
        RuralSettlementSystem.Sparing = true;
        try
        {
            // Take the village first -> capital still holds -> province NOT captured yet
            capital.AddOccupiedTileZone(attacker, villageZone, landing: true);
            Check(capital.Realm == defender, "Taking outer village before capital does not flip the grand province.");

            // Take the capital last -> now 2/2 settlements occupied -> immediate full surrender & transfer
            capital.AddOccupiedTileZone(attacker, capZone, landing: true);
            Check(capital.Realm == attacker, "Taking capital after outer village completes capture and transfers the entire grand province.");
        }
        finally
        {
            RuralSettlementSystem.Sparing = prevSparing;
        }
    }

    static void CheckEstablishedFarmFrontage()
    {
        var world=PioneerFixture();
        var map=world.Map;
        var survey=new SettlementSpacing.VillageSurvey(world);
        foreach(int start in new[]{31,62})
        {
            var farm=RuralSettlementSystem.Add(start,16,false,1,false);
            farm.trade=LivelihoodSystem.Farm;
            farm.trade_manual=true;
            int shortWalk=map.Index(start+4,16);
            int longWalk=map.Index(start+8,16);
            Check(!survey.Hamlet(shortWalk) && survey.Hamlet(longWalk),
                "A shared monthly survey must see newly established farming rights.");
            Check(!SettlementSpacing.Village(world,shortWalk,SubordinateSettlementStage.Hamlet),
                "The half-way boundary would turn the existing village road through planted ground.");
            Check(SettlementSpacing.Village(world,longWalk,SubordinateSettlementStage.Hamlet),
                "An independent hamlet can use an empty site farther down the same road.");
            farm.trade=LivelihoodSystem.Forest;
            Check(survey.Hamlet(shortWalk),"Only footing can be cached during a monthly survey, not farm rights.");
            Check(SettlementSpacing.Village(world,shortWalk,SubordinateSettlementStage.Hamlet),
                "A forestry yard with no fields should not claim the farm headland.");
        }
    }

    static void CheckSubordinateStageSaveRoundTrip()
    {
        var world = BuildFourProvinceWorld("PROV-SAVE", out var capital, out _, out _, out var anchors);
        var h = ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, anchors[1], out _, SubordinateSettlementStage.Hamlet);
        var s = ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, anchors[2], out _, SubordinateSettlementStage.SmallCity);
        var l = ProvinceSettlementSystem.FoundSubordinateInCapital(world, capital, anchors[3], out _, SubordinateSettlementStage.LargeCity);
        Check(h != null && s != null && l != null, "Created Hamlet, SmallCity, LargeCity for save test.");

        long founded=h.building_periods;
        Check(founded>0 && s.building_periods==0 && l.building_periods==0,
            "Only an unwalled settlement should receive a rural building history.");
        long all=VillageHistory.Register(founded,2,int.MaxValue,5);
        Check(all>0 && VillageHistory.Budget(2,int.MaxValue)==VillageHistory.MaxSites &&
            VillageHistory.Read(all,20,-1)==5 && VillageHistory.Read(all,-1,-1)==-1 &&
            VillageHistory.Read(all,21,-1)==-1 && VillageHistory.Read(all,0,-1)==VillageHistory.Read(founded,0,-1),
            "21 village building periods fit without wrapping into slot zero.");
        Check(VillageHistory.Register(all,1,0,2)==all && VillageHistory.Register(all,2,2400,0)==all,
            "Depopulation and takeover must preserve earlier houses.");
        h.building_periods=all;
        h.market_road=new RuralSettlement.MarketRoad{seed=h.seed,first=Math.PI/7,second=3.419511134,steps=24};
        var bytes = EmpireSave.Encode(world);
        var restored = EmpireSave.Decode(bytes, world.Map);
        restored.Activate();

        var rh = RuralSettlementSystem.At(h.x, h.y);
        var rs = RuralSettlementSystem.At(s.x, s.y);
        var rl = RuralSettlementSystem.At(l.x, l.y);
        Check(rh != null && ProvinceSettlementSystem.StageOf(rh) == SubordinateSettlementStage.Hamlet && rh.stage == 0,
            "Hamlet stage survives save/load.");
        Check(rh.building_periods==all && VillageHistory.Read(rh.building_periods,20,-1)==5,
            "Last home survives real save/load without 53-bit JSON precision loss.");
        Check(rh.market_road?.Matches(rh.seed)==true && !rh.market_road.Matches(rh.seed+1) &&
            rh.market_road.first==h.market_road.first && rh.market_road.second==h.market_road.second &&
            rh.market_road.steps==24,"Village market bearings, survey count and explicit rerolls survive load.");
        var record=rh.market_road;
        // A prior save already contains the initial bearings, without a
        // village growth history. Register each phase at the real promotion.
        rh.building_periods=VillageHistory.Register(0,0,260,0);
        ProvinceSettlementSystem.SetStage(rh,SubordinateSettlementStage.Village);
        Check(record.origin==0 && record.hamlet_sites==7 && record.village_sites==0,
            "Promotion did not register the last occupied hamlet doorway.");
        rh.building_periods=VillageHistory.Register(rh.building_periods,1,520,1);
        ProvinceSettlementSystem.SetStage(rh,SubordinateSettlementStage.Town);
        Check(record.origin==0 && record.hamlet_sites==7 && record.village_sites==12,
            "A town should append to the first two village stages.");
        var reloaded=EmpireSave.Decode(EmpireSave.Encode(restored),restored.Map);
        reloaded.Activate();
        var stored=RuralSettlementSystem.At(rh.x,rh.y)?.market_road;
        Check(stored!=null && stored.Matches(rh.seed) && stored.origin==0 && stored.hamlet_sites==7 &&
            stored.village_sites==12,"Former village parcel slots were lost on reload.");
        restored.Activate();
        rh.market_road.steps=int.MaxValue;
        Check(!rh.market_road.Matches(rh.seed),"Damaged save must not trigger an unbounded village route.");
        Check(rs != null && ProvinceSettlementSystem.StageOf(rs) == SubordinateSettlementStage.SmallCity && rs.stage == 3,
            "SmallCity stage survives save/load.");
        Check(rl != null && ProvinceSettlementSystem.StageOf(rl) == SubordinateSettlementStage.LargeCity && rl.stage == 4,
            "LargeCity stage survives save/load.");

        // Verify legacy JSON without 'stage' field defaults to stage = -1 and resolves correctly
        var legacyVillage = Newtonsoft.Json.JsonConvert.DeserializeObject<RuralSettlement>("{\"x\":1,\"y\":2,\"town\":false,\"walled\":false,\"size\":1}");
        var legacyTown = Newtonsoft.Json.JsonConvert.DeserializeObject<RuralSettlement>("{\"x\":1,\"y\":2,\"town\":true,\"walled\":false,\"size\":3}");
        var legacyWalled = Newtonsoft.Json.JsonConvert.DeserializeObject<RuralSettlement>("{\"x\":1,\"y\":2,\"town\":true,\"walled\":true,\"size\":4}");
        Check(legacyVillage.stage == -1 && ProvinceSettlementSystem.StageOf(legacyVillage) == SubordinateSettlementStage.Village,
            "Legacy village save resolves to Village.");
        Check(legacyVillage.market_road==null && !Newtonsoft.Json.JsonConvert.SerializeObject(legacyVillage).Contains("market_road"),
            "Do not generate a road record just for reading a legacy save.");
        Check(legacyVillage.building_periods==0 && !Newtonsoft.Json.JsonConvert.SerializeObject(legacyVillage).Contains("building_periods"),
            "Reading a legacy village should not emit a phantom period record.");
        long adopted=ProvinceSettlementSystem.Periods(legacyVillage,0,5);
        Check(legacyVillage.building_periods==0 && VillageHistory.Read(adopted,7,-1)==1 &&
            VillageHistory.Read(adopted,8,-1)==-1,"Old founding houses retain old materials on first migration.");
        legacyVillage.building_periods=adopted;
        long enlarged=ProvinceSettlementSystem.Periods(legacyVillage,130,5);
        Check(VillageHistory.Read(enlarged,7,-1)==1 && VillageHistory.Read(enlarged,8,-1)==5,
            "One new household should take the modern local material.");
        long start=System.Diagnostics.Stopwatch.GetTimestamp();
        long memory=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;i++)legacyVillage.building_periods=ProvinceSettlementSystem.Periods(legacyVillage,130,5);
        long bytesUsed=GC.GetAllocatedBytesForCurrentThread()-memory;
        double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
        Check(bytesUsed==0 && legacyVillage.building_periods==enlarged,"monthly village update allocated or relabelled houses");
        Console.WriteLine($"Rural architecture 100000 stable updates={ms:F3}ms {bytesUsed}B, 21-slot archive={all:X}");
        Check(legacyTown.stage == -1 && ProvinceSettlementSystem.StageOf(legacyTown) == SubordinateSettlementStage.Town,
            "Legacy town save resolves to Town.");
        Check(legacyWalled.stage == -1 && ProvinceSettlementSystem.StageOf(legacyWalled) == SubordinateSettlementStage.SmallCity,
            "Legacy walled town save resolves to SmallCity.");
    }

    static void CheckDecoupledAdministrativePlanning()
    {
        var world = BuildFourProvinceWorld("PROV-ADMIN-PLAN", out var grandA, out var realmB, out var realmA, out var anchors);
        var map = world.Map;
        var provinces = map.NaturalProvinces;
        int pid0 = provinces.ProvinceAt(anchors[0]);
        int pid1 = provinces.ProvinceAt(anchors[1]);
        int pid2 = provinces.ProvinceAt(anchors[2]);
        int pid3 = provinces.ProvinceAt(anchors[3]);

        // 1) Every NaturalProvince has a deterministic potential settlement site even before anything is built there
        int pot1 = ProvinceSettlementSystem.PotentialSeatOfProvince(world, pid1);
        Check(pot1 >= 0 && provinces.ProvinceAt(pot1) == pid1 && world.Settleable(pot1),
            "Every unbuilt NaturalProvince provides a valid potential settlement site.");

        // Build 3 physical settlements across P1, P2, P3 under Realm A's single centralized grand province
        grandA.Name = "金陵";
        grandA.Population = 3200;
        var suzhou = ProvinceSettlementSystem.FoundSubordinateInCapital(world, grandA, anchors[1], out _, SubordinateSettlementStage.SmallCity);
        var hangzhou = ProvinceSettlementSystem.FoundSubordinateInCapital(world, grandA, anchors[2], out _, SubordinateSettlementStage.LargeCity);
        var yangzhou = ProvinceSettlementSystem.FoundSubordinateInCapital(world, grandA, anchors[3], out _, SubordinateSettlementStage.Village);
        Check(suzhou != null && hangzhou != null && yangzhou != null, "Built 3 physical settlements under Realm A.");
        RuralSettlementSystem.Rename(suzhou, "苏州");
        RuralSettlementSystem.Rename(hangzhou, "杭州");
        RuralSettlementSystem.Rename(yangzhou, "扬州");
        int suzhouId = suzhou.id, yangzhouId = yangzhou.id;
        Check(ProvinceSettlementSystem.PotentialSeatOfProvince(world, pid1) == anchors[1],
            "PotentialSeatOfProvince resolves to the existing settlement tile once built.");

        // 2) Realm B conquers the entire region and imposes a DIFFERENT administrative plan:
        //    Split [P2 (杭州), P3 (扬州)] into a separate prefecture headed by 杭州!
        WorldOps.TransferCity(world, grandA, realmB);
        Check(grandA.Realm == realmB, "Realm B conquers the grand province intact.");

        var zhejiang = ProvinceSettlementSystem.SplitAdministrativeProvince(
            world, new[] { pid2, pid3 }, anchors[2], null, out string splitReason);
        Check(zhejiang != null && splitReason == null, "Realm B splits off a new administrative province: " + splitReason);
        Check(zhejiang.Realm == realmB && zhejiang.Name == "杭州" && zhejiang.Tile == anchors[2],
            "Split elevates the physical settlement 杭州 into the new administrative capital without duplicating it.");
        Check(ProvinceSettlementSystem.OwningAdminProvince(world, pid2) == zhejiang &&
              ProvinceSettlementSystem.OwningAdminProvince(world, pid3) == zhejiang,
            "Both P2 and P3 now belong to the new administrative province.");
        Check(RuralSettlementSystem.CityOf(yangzhou) == zhejiang && yangzhou.id == yangzhouId,
            "Physical settlement 扬州 automatically belongs to 杭州 simply because its NaturalProvince moved!");
        Check(RuralSettlementSystem.CityOf(suzhou) == grandA && suzhou.id == suzhouId,
            "苏州 stays under 金陵 on P1.");
        Check(EmpireInvariants.Check(world).Count == 0,
            "World invariants clean after SplitAdministrativeProvince: " + string.Join("; ", EmpireInvariants.Check(world)));

        // 3) Reassign P1 (苏州) purely by changing NaturalProvince ownership from 金陵 -> 杭州!
        Check(ProvinceSettlementSystem.ReassignProvince(world, pid1, zhejiang, out string reReason) && reReason == null,
            "Reassigning NaturalProvince P1 from 金陵 to 杭州 succeeds: " + reReason);
        Check(ProvinceSettlementSystem.OwningAdminProvince(world, pid1) == zhejiang,
            "P1 is now assigned to 杭州.");
        Check(RuralSettlementSystem.CityOf(suzhou) == zhejiang && suzhou.id == suzhouId &&
              ProvinceSettlementSystem.StageOf(suzhou) == SubordinateSettlementStage.SmallCity && suzhou.name == "苏州",
            "Reassigning the province moves 苏州 automatically without recreating or mutating the settlement!");
        Check(EmpireInvariants.Check(world).Count == 0,
            "World invariants clean after ReassignProvince: " + string.Join("; ", EmpireInvariants.Check(world)));

        // 4) Designate 苏州 as the new administrative 首府 of zhejiang — 杭州 remains standing as a physical settlement!
        Check(ProvinceSettlementSystem.DesignateProvinceCapital(world, zhejiang, anchors[1], out string capReason) && capReason == null,
            "Designating 苏州 as new provincial capital succeeds: " + capReason);
        Check(zhejiang.Tile == anchors[1] && zhejiang.Name == "苏州",
            "Administrative capital pointer & name switched to 苏州.");
        var demotedHangzhou = RuralSettlementSystem.At(anchors[2] % map.Width, anchors[2] / map.Width);
        Check(demotedHangzhou != null && demotedHangzhou.name == "杭州" && RuralSettlementSystem.CityOf(demotedHangzhou) == zhejiang,
            "Former capital 杭州 remains physically standing on P2 under the new capital 苏州.");
        Check(EmpireInvariants.Check(world).Count == 0,
            "World invariants clean after DesignateProvinceCapital: " + string.Join("; ", EmpireInvariants.Check(world)));

        // 5) Merge grandA (金陵) into zhejiang (苏州) -> Realm B can freely reunify the 4 provinces under ONE different capital!
        Check(ProvinceSettlementSystem.MergeAdministrativeProvinces(world, grandA, zhejiang, out string mergeReason) && mergeReason == null,
            "Merging 金陵 back into 苏州 succeeds: " + mergeReason);
        Check(!grandA.Alive && grandA.Tiles.Count == 0, "Retired old administrative container holds no tiles.");
        Check(zhejiang.Tiles.Count == 16 && ProvinceSettlementSystem.OwnedNaturalProvinces(world, zhejiang).Count == 4,
            "Unified administrative province now governs all 4 NaturalProvinces (16 tiles).");
        var demotedJinling = RuralSettlementSystem.At(anchors[0] % map.Width, anchors[0] / map.Width);
        Check(demotedJinling != null && demotedJinling.name == "金陵" && RuralSettlementSystem.CityOf(demotedJinling) == zhejiang,
            "Former capital 金陵 remains physically standing on P0 as a subordinate settlement under 苏州!");
        var allSubs = ProvinceSettlementSystem.StandingSubordinates(zhejiang);
        Check(allSubs.Count == 3, "All 3 other physical settlements (金陵, 杭州, 扬州) stand intact under 苏州, got " + allSubs.Count);
        Check(EmpireInvariants.Check(world).Count == 0,
            "World invariants clean after MergeAdministrativeProvinces: " + string.Join("; ", EmpireInvariants.Check(world)));

        // 6) Verify full EmpireSave round-trip after split + reassign + re-capital + merge!
        var saved = EmpireSave.Encode(world);
        var loaded = EmpireSave.Decode(saved, world.Map);
        Check(EmpireInvariants.Check(loaded).Count == 0,
            "World invariants clean after save/load of re-planned provinces: " + string.Join("; ", EmpireInvariants.Check(loaded)));
        Check(loaded.Cities[zhejiang.Id].Alive && loaded.Cities[zhejiang.Id].Tile == anchors[1] &&
              !loaded.Cities[grandA.Id].Alive && loaded.Cities[zhejiang.Id].Tiles.Count == 16,
            "Re-planned administrative divisions survive full save/load intact.");
    }

    static void CheckCultureSpecificProvinceNaming()
    {
        var world = BuildFourProvinceWorld("PROV-CULTURE-NAMES", out var capital, out var realmB, out var realmA, out var anchors);
        world.SyncProvinceNames=false; // Independent cultural atlas mode.
        var provinces = world.Map.NaturalProvinces;
        int pidSeat = provinces.ProvinceAt(anchors[0]);
        int pidSub = provinces.ProvinceAt(anchors[1]);

        var cHuaxia = world.Cultures.NewObject(); cHuaxia.Name = "华夏"; cHuaxia.Family = "Huaxia";
        var cRoma = world.Cultures.NewObject(); cRoma.Name = "罗马"; cRoma.Family = "Roma";
        var cJapan = world.Cultures.NewObject(); cJapan.Name = "大和"; cJapan.Family = "Japan";
        var cArab = world.Cultures.NewObject(); cArab.Name = "阿拉伯"; cArab.Family = "Arab";

        realmA.SetCulture(cHuaxia);
        capital.SetCulture(cHuaxia);
        realmB.SetCulture(cRoma);
        realmB.Capital.SetCulture(cRoma);

        // 1) Different culture families produce distinct deterministic names for the EXACT same natural province!
        string nHuaxia = ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cHuaxia);
        string nRoma = ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cRoma);
        string nJapan = ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cJapan);
        string nArab = ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cArab);
        Check(!string.IsNullOrWhiteSpace(nHuaxia) && !string.IsNullOrWhiteSpace(nRoma) &&
              !string.IsNullOrWhiteSpace(nJapan) && !string.IsNullOrWhiteSpace(nArab),
            "All 4 cultures resolve non-empty names for the same natural province.");
        Check(nHuaxia != nRoma && nHuaxia != nJapan && nHuaxia != nArab && nRoma != nArab,
            $"Different cultures must name the same province differently (Huaxia='{nHuaxia}', Roma='{nRoma}', Japan='{nJapan}', Arab='{nArab}').");
        Check(ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cRoma) == nRoma,
            "Cultural province naming is deterministic.");

        // 2) Different realms querying the same province via ProvinceNameForRealm get their own cultural names!
        string asRealmA = ParchmentProvinceLabels.ProvinceNameForRealm(world, pidSub, realmA);
        string asRealmB = ParchmentProvinceLabels.ProvinceNameForRealm(world, pidSub, realmB);
        Check(asRealmA != asRealmB, $"Realm A ('{asRealmA}') and Realm B ('{asRealmB}') call the same province by different names.");

        // 3) Sovereign map naming updates dynamically when a different-culture country conquers the province!
        string beforeConquestSeat = ParchmentProvinceLabels.ProvinceName(world, pidSeat);
        string beforeConquestSub = ParchmentProvinceLabels.ProvinceName(world, pidSub);
        Check(beforeConquestSeat == capital.Name, "Same-culture sovereign preserves its capital seat name on its province.");
        Check(beforeConquestSub == asRealmA, "Non-seat province displays its sovereign country's cultural name.");

        var layoutBefore = ParchmentProvinceLabels.Capture(world);
        WorldOps.TransferCity(world, capital, realmB);
        Check(!layoutBefore.Matches(world), "Province label layout invalidates when province changes sovereign.");

        string afterConquestSeat = ParchmentProvinceLabels.ProvinceName(world, pidSeat);
        string afterConquestSub = ParchmentProvinceLabels.ProvinceName(world, pidSub);
        Check(afterConquestSub == asRealmB && afterConquestSub != beforeConquestSub,
            $"After Roma conquers the province, its map name switches from '{beforeConquestSub}' to '{afterConquestSub}'.");
        Check(afterConquestSeat != beforeConquestSeat,
            $"Foreign-culture conquest localizes even the old capital province name ('{beforeConquestSeat}' -> '{afterConquestSeat}').");

        // 4) Switching a country's culture invalidates the cached label layout and renames its provinces!
        var layoutRoma = ParchmentProvinceLabels.Capture(world);
        realmB.SetCulture(cJapan);
        Check(!layoutRoma.Matches(world), "Changing a realm's culture invalidates the cached province label layout.");
        string afterCultureShift = ParchmentProvinceLabels.ProvinceName(world, pidSub);
        Check(afterCultureShift != afterConquestSub,
            $"Switching sovereign culture from Roma to Japan updates province name ('{afterConquestSub}' -> '{afterCultureShift}').");

        // 5) Unclaimed / ownerless provinces (无主的地块) must have NO name and emit NO map label!
        int unclaimedPid = 0;
        for (int t = 0; t < world.Map.Count; t++)
        {
            int pid = provinces.ProvinceAt(t);
            if (pid <= 0 || world.TileCity[t] >= 0) continue;
            bool anyOwned = false;
            foreach (int pt in provinces.TilesOf(pid))
                if (world.TileCity[pt] >= 0) { anyOwned = true; break; }
            if (!anyOwned) { unclaimedPid = pid; break; }
        }
        Check(unclaimedPid > 0, "Test world contains an unclaimed natural province.");
        Check(string.IsNullOrEmpty(ParchmentProvinceLabels.ProvinceName(world, unclaimedPid)),
            "Unclaimed province returns empty name (无主的地块没有名字).");
        Check(string.IsNullOrEmpty(ParchmentProvinceLabels.ProvinceName(world, unclaimedPid, realmB)),
            "Unclaimed province stays unnamed even when a viewer realm is supplied.");
        var ownedOnlyPlan = ParchmentProvinceLabels.Capture(world).Fit(default);
        int ownedProvinceCount = Enumerable.Range(0, world.Map.Count)
            .Where(t => world.TileCity[t] >= 0)
            .Select(t => provinces.ProvinceAt(t))
            .Where(pid => pid > 0)
            .Distinct()
            .Count();
        Check(ownedOnlyPlan.CountryLabels.Count == ownedProvinceCount,
            $"NaturalProvinces map emits labels strictly for owned provinces only (expected={ownedProvinceCount}, actual={ownedOnlyPlan.CountryLabels.Count}).");
    }

    static void CheckPerCulturePlayerProvinceRename()
    {
        var world = BuildFourProvinceWorld("PROV-PLAYER-RENAME", out var capital, out var realmB, out var realmA, out var anchors);
        world.SyncProvinceNames=false; // Independent cultural atlas mode.
        var provinces = world.Map.NaturalProvinces;
        int pidSeat = provinces.ProvinceAt(anchors[0]);
        int pidSub = provinces.ProvinceAt(anchors[1]);

        var cHuaxia = world.Cultures.NewObject(); cHuaxia.Name = "华夏"; cHuaxia.Family = "Huaxia";
        var cRoma = world.Cultures.NewObject(); cRoma.Name = "罗马"; cRoma.Family = "Roma";
        var cJapan = world.Cultures.NewObject(); cJapan.Name = "大和"; cJapan.Family = "Japan";

        realmA.SetCulture(cHuaxia);
        capital.SetCulture(cHuaxia);
        realmB.SetCulture(cRoma);
        realmB.Capital.SetCulture(cRoma);

        // Found a second Huaxia realm so we can verify another realm sharing the same culture sees the custom name.
        int realmA2Tile = world.Map.Index(10, 10);
        var realmA2 = EmpireBootstrap.FoundHouse(world, realmA2Tile);
        Check(realmA2 != null && realmA2.Alive, "Founded second Huaxia realm for same-culture sharing check.");
        realmA2.SetCulture(cHuaxia);
        realmA2.Capital.SetCulture(cHuaxia);

        string origCapitalCityName = capital.Name;
        string defaultSubHuaxia = ParchmentProvinceLabels.ProvinceName(world, pidSub);
        string defaultSubRoma = ParchmentProvinceLabels.ProvinceNameForRealm(world, pidSub, realmB);
        string defaultSeatRoma = ParchmentProvinceLabels.ProvinceNameForRealm(world, pidSeat, realmB);
        Check(defaultSubHuaxia != defaultSubRoma, "Huaxia and Roma start with different default names.");

        // 1) Renaming a non-seat province owned by Huaxia updates ONLY Huaxia's name and invalidates layout synchronously.
        var layoutBefore = ParchmentProvinceLabels.Capture(world);
        layoutBefore.Fit(default);
        Check(ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(
            world, pidSub, "  琅琊 \t", out string culLabel1, out string applied1, out string err1),
            "Renaming owned province succeeds: " + err1);
        Check(err1 == null && applied1 == "琅琊" && culLabel1 == "华夏",
            $"Rename sanitizes whitespace and reports owner culture (cul='{culLabel1}', applied='{applied1}').");
        Check(ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(world, pidSub),
            "HasCustomProvinceNameForCurrentOwner reports true after rename.");
        Check(!layoutBefore.Matches(world),
            "Province label layout invalidates immediately upon player rename.");

        var layoutAfter = ParchmentProvinceLabels.Capture(world, layoutBefore);
        Check(layoutAfter.FullyReused,
            "Renaming a province synchronously reuses existing curves with zero refit flicker.");
        Check(layoutAfter.ReusedLabels.CountryLabels.Any(l => l.DisplayName == "琅琊"),
            "Updated label plan immediately carries the new custom province name '琅琊'.");

        Check(ParchmentProvinceLabels.ProvinceName(world, pidSub) == "琅琊",
            "Current Huaxia owner sees custom name '琅琊'.");
        Check(ParchmentProvinceLabels.ProvinceNameForRealm(world, pidSub, realmA2) == "琅琊",
            "Another realm of the SAME Huaxia culture also calls the province '琅琊'.");
        Check(ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cHuaxia) == "琅琊",
            "ProvinceNameForCulture for Huaxia resolves '琅琊'.");
        Check(ParchmentProvinceLabels.ProvinceNameForRealm(world, pidSub, realmB) == defaultSubRoma,
            "Roma realm MUST NOT see Huaxia's custom name (keeps its own name).");
        Check(ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cRoma) == defaultSubRoma,
            "ProvinceNameForCulture for Roma MUST remain unchanged.");
        Check(ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cJapan) != "琅琊",
            "Japan culture MUST NOT inherit Huaxia's custom name.");

        // 2) Renaming a capital-seat province overrides the province's name in Huaxia without mutating City.Name!
        Check(ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(
            world, pidSeat, "关中", out _, out string seatApplied, out _),
            "Renaming capital-seat province succeeds.");
        Check(seatApplied == "关中" && ParchmentProvinceLabels.ProvinceName(world, pidSeat) == "关中",
            "Capital-seat province takes custom name '关中' in owner's culture.");
        Check(capital.Name == origCapitalCityName,
            "Renaming a natural province MUST NOT mutate the physical settlement's City.Name.");
        Check(ParchmentProvinceLabels.ProvinceNameForRealm(world, pidSeat, realmB) == defaultSeatRoma,
            "Roma still calls the capital-seat province by Roma's name, not '关中'.");

        // 3) When Roma conquers the provinces, map names immediately switch to Roma's names (NOT Huaxia's custom names)!
        WorldOps.TransferCity(world, capital, realmB);
        Check(ParchmentProvinceLabels.ProvinceName(world, pidSub) == defaultSubRoma,
            "After Roma conquers pidSub, map name switches back to Roma's own name.");
        Check(ParchmentProvinceLabels.ProvinceName(world, pidSeat) == defaultSeatRoma,
            "After Roma conquers pidSeat, map name switches to Roma's own name.");
        Check(!ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(world, pidSub),
            "Roma does not yet have a custom name for pidSub.");

        // 4) Player renames pidSub under Roma -> ONLY Roma's name changes; Huaxia keeps '琅琊'!
        Check(ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(
            world, pidSub, "高卢行省", out string culLabelRoma, out string appliedRoma, out _),
            "Renaming pidSub while owned by Roma succeeds.");
        Check(culLabelRoma == "罗马" && appliedRoma == "高卢行省",
            $"Roma rename reports Roma culture (cul='{culLabelRoma}', applied='{appliedRoma}').");
        Check(ParchmentProvinceLabels.ProvinceName(world, pidSub) == "高卢行省",
            "Roma now sees its own custom name '高卢行省'.");
        Check(ParchmentProvinceLabels.ProvinceNameForCulture(world, pidSub, cHuaxia) == "琅琊",
            "Huaxia's custom name '琅琊' stays intact after Roma sets its own name.");

        // 5) Save & load round-trip preserves ALL per-culture custom names + byte-identical re-encode + v15 compat!
        byte[] saved = EmpireSave.Encode(world);
        var loaded = EmpireSave.Decode(saved, world.Map);
        loaded.SyncProvinceNames=false;
        Check(EmpireSave.Encode(loaded).SequenceEqual(saved),
            "Save with custom per-culture province names round-trips byte-identically.");
        Check(ParchmentProvinceLabels.ProvinceName(loaded, pidSub) == "高卢行省",
            "Loaded world keeps Roma's custom name '高卢行省'.");
        Check(ParchmentProvinceLabels.ProvinceNameForCulture(loaded, pidSub, loaded.Cultures.Get(cHuaxia.Key)) == "琅琊",
            "Loaded world keeps Huaxia's custom name '琅琊'.");
        Check(ParchmentProvinceLabels.ProvinceNameForCulture(loaded, pidSeat, loaded.Cultures.Get(cHuaxia.Key)) == "关中",
            "Loaded world keeps Huaxia's custom name '关中' on seat province.");

        var legacyV15 = EmpireSave.Decode(EmpireSave.Encode(world, 15), world.Map);
        Check(legacyV15.CustomProvinceNameCount == 0,
            "Older v15 save layout remains readable with zero custom province names.");

        // 6) Reconquest by Huaxia restores Huaxia's custom name '琅琊'; resetting restores default without touching Roma!
        WorldOps.TransferCity(world, capital, realmA2);
        Check(ParchmentProvinceLabels.ProvinceName(world, pidSub) == "琅琊",
            "When another Huaxia realm reconquers pidSub, Huaxia's custom name '琅琊' returns.");
        Check(ParchmentProvinceLabels.TryResetProvinceNameForCurrentOwner(
            world, pidSub, out _, out string restoredHuaxia, out _),
            "Resetting pidSub while owned by Huaxia succeeds.");
        Check(restoredHuaxia != "琅琊" && !ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(world, pidSub),
            "Reset clears Huaxia's custom override and restores default naming.");
        Check(ParchmentProvinceLabels.ProvinceNameForRealm(world, pidSub, realmB) == "高卢行省",
            "Resetting Huaxia's custom name MUST NOT clear Roma's custom name '高卢行省'.");

        // 7) Unclaimed (无主) province cannot be renamed and remains unnamed.
        int unclaimedPid = 0;
        for (int t = 0; t < world.Map.Count; t++)
        {
            int pid = provinces.ProvinceAt(t);
            if (pid <= 0 || world.TileCity[t] >= 0) continue;
            bool anyOwned = false;
            foreach (int pt in provinces.TilesOf(pid))
                if (world.TileCity[pt] >= 0) { anyOwned = true; break; }
            if (!anyOwned) { unclaimedPid = pid; break; }
        }
        Check(unclaimedPid > 0, "Found unclaimed province for negative rename test.");
        int countBefore = world.CustomProvinceNameCount;
        Check(!ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(
            world, unclaimedPid, "荒原", out _, out _, out string unclaimedErr),
            "Unclaimed province rejects player rename.");
        Check(!string.IsNullOrEmpty(unclaimedErr) && world.CustomProvinceNameCount == countBefore &&
              string.IsNullOrEmpty(ParchmentProvinceLabels.ProvinceName(world, unclaimedPid)),
            "Rejected unclaimed rename leaves custom names unchanged and province unnamed.");
    }

    static void CheckEarthCk3EurasiaProvinces()
    {
        var tpl = EarthProvinceTemplate.TryGetDefault();
        Check(tpl != null && tpl.FullWidth == 8192 && tpl.FullHeight == 4096 &&
              tpl.CropWidth == 8192 && tpl.CropHeight == 4096 &&
              tpl.HasLocations && tpl.LocationCount >= 20000 &&
              tpl.CountyCount >= 3800 && tpl.DuchyCount >= 650 &&
              tpl.HasDivisions && tpl.RegionCount == 77 && tpl.SubcontinentCount == 19 &&
              tpl.ImpassableCount >= 1800,
            $"Loaded full-globe 8192x4096 5-tier EU5 ECP4 template (locs={tpl?.LocationCount}, provs={tpl?.CountyCount}, areas={tpl?.DuchyCount}, regs={tpl?.RegionCount}, subs={tpl?.SubcontinentCount}, impass={tpl?.ImpassableCount}).");

        // Verify 5-tier Location -> Province -> Area -> Region -> Subcontinent lookup & 8K anchors directly on ECP4!
        int Fx(double lon) => ((int)((lon + 180.0) / 360.0 * tpl.FullWidth) % tpl.FullWidth + tpl.FullWidth) % tpl.FullWidth;
        int Fy(double lat) => Math.Clamp((int)((lat + 90.0) / 180.0 * tpl.FullHeight), 0, tpl.FullHeight - 1);
        ushort locParis = tpl.AtLocation(Fx(2.35), Fy(48.86));
        ushort provParis = tpl.LocationToProvince(locParis, false);
        tpl.GetHierarchyNames(locParis, out string pLoc, out string pProv, out string pArea, out string pReg, out string pSub);
        Check(locParis > 0 && pLoc == "巴黎" && pProv == "法兰西地区" && pArea == "法兰西岛" && pReg == "法兰西" && pSub == "西欧",
            $"5-tier EU5 Paris hierarchy: {pLoc} / {pProv} / {pArea} / {pReg} / {pSub}.");
        ushort locBeijing = tpl.AtLocation(Fx(116.40), Fy(39.90));
        tpl.GetHierarchyNames(locBeijing, out string bLoc, out string bProv, out string bArea, out string bReg, out string bSub);
        Check(locBeijing > 0 && bLoc == "大都" && bProv == "顺天" && bArea == "北平" && bReg == "华北" && bSub == "东亚",
            $"5-tier EU5 Beijing hierarchy: {bLoc} / {bProv} / {bArea} / {bReg} / {bSub}.");
        ushort locZim = tpl.AtLocation(Fx(30.93), Fy(-20.27));
        tpl.GetHierarchyNames(locZim, out string zLoc, out string zProv, out string zArea, out string zReg, out string zSub);
        Check(locZim > 0 && zLoc == "大津巴布韦" && zProv == "上伦德" && zArea == "萨韦" &&
              !string.IsNullOrEmpty(zReg) && !string.IsNullOrEmpty(zSub),
            $"5-tier EU5 Zimbabwe hierarchy: {zLoc} / {zProv} / {zArea} / {zReg} / {zSub}.");

        ushort areaParis = tpl.LocationToDivision(locParis, EarthDivisionLevel.Area);
        ushort regParis = tpl.LocationToDivision(locParis, EarthDivisionLevel.Region);
        ushort subParis = tpl.LocationToDivision(locParis, EarthDivisionLevel.Subcontinent);
        Check(tpl.GetDivisionAnchor(EarthDivisionLevel.Location, locParis).Valid &&
              tpl.GetDivisionAnchor(EarthDivisionLevel.Area, areaParis).Valid &&
              tpl.GetDivisionAnchor(EarthDivisionLevel.Region, regParis).Valid &&
              tpl.GetDivisionAnchor(EarthDivisionLevel.Subcontinent, subParis).Valid,
            "Pre-baked 8K interior label anchors valid across Location/Area/Region/Subcontinent.");
        bool hasProvLocs = tpl.GetProvinceLocations(provParis, out int plStart, out int plCount, out ushort[] plArr);
        bool parisInProv = false;
        if (hasProvLocs)
            for (int i = 0; i < plCount; i++)
                if (plArr[plStart + i] == locParis) { parisInProv = true; break; }
        Check(hasProvLocs && plCount >= 3 && parisInProv,
            $"Reverse CSR index maps Paris province #{provParis} -> {plCount} child locations including Paris #{locParis}.");

        string resDir = System.IO.Path.Combine("Assets", "ORBIS", "Resources", "ORBIS", "FlatWorld");
        byte[] rivers = System.IO.File.ReadAllBytes(System.IO.Path.Combine(resDir, "EarthRivers.bytes"));

        foreach (int w in new[] { 512, 1024 })
        {
            byte[] heights = System.IO.File.ReadAllBytes(System.IO.Path.Combine(resDir, $"Earth{w}.bytes"));
            byte[] water = System.IO.File.ReadAllBytes(System.IO.Path.Combine(resDir, $"EarthWater{w}.bytes"));
            var map = FlatGenerator.Generate(w, w / 2, "EARTH-EU5-GLOBAL", TerrainPreset.Earth, default, heights, water, rivers);
            Check(map.NaturalProvinces != null && map.NaturalProvinces.Count > 1000,
                $"Earth{w} built NaturalProvinces cleanly (total={map.NaturalProvinces?.Count}).");

            int CountInBox(double lo0, double lo1, double la0, double la1)
            {
                var set = new HashSet<int>();
                int x0 = (int)((lo0 + 180.0) / 360.0 * w);
                int x1 = (int)((lo1 + 180.0) / 360.0 * w);
                int y0 = (int)((la0 + 90.0) / 180.0 * (w / 2));
                int y1 = (int)((la1 + 90.0) / 180.0 * (w / 2));
                for (int y = Math.Max(0, y0); y < Math.Min(w / 2, y1); y++)
                for (int x = Math.Max(0, x0); x < Math.Min(w, x1); x++)
                {
                    int id = map.NaturalProvinces.ProvinceAt(y * w + x);
                    if (id > 0) set.Add(id);
                }
                return set.Count;
            }
            int euCount = CountInBox(-10, 20, 36, 58);
            int cnCount = CountInBox(100, 123, 20, 42);
            int naCount = CountInBox(-120, -75, 25, 50);
            int afCount = CountInBox(-15, 45, -34, 34);
            int saCount = CountInBox(-78, -36, -50, 10);
            int auCount = CountInBox(114, 154, -40, -12);
            Check(euCount >= (w >= 1024 ? 220 : 60) && cnCount >= (w >= 1024 ? 140 : 35) &&
                  naCount >= (w >= 1024 ? 180 : 40) && afCount >= (w >= 1024 ? 220 : 50) &&
                  saCount >= (w >= 1024 ? 80 : 25) && auCount >= (w >= 1024 ? 30 : 12),
                $"Earth{w} global EU5 province counts healthy (EU={euCount}, CN={cnCount}, NA={naCount}, AF={afCount}, SA={saCount}, AU={auCount}).");

            // Full FlatSave round-trip exercises NaturalProvinceMap.Restore (strict 4-connectivity + RestoreMaximum check!).
            byte[] flatBytes = FlatSave.Encode(map);
            var restored = FlatSave.Decode(flatBytes);
            Check(restored.NaturalProvinces != null && restored.NaturalProvinces.Count == map.NaturalProvinces.Count,
                $"Earth{w} FlatSave encode/decode round-trip passes strict NaturalProvinceMap.Restore validation.");

            if (w == 512)
            {
                var eworld = EmpireRunner.Open(map, 42);
                Check(EmpireInvariants.Check(eworld).Count == 0,
                    "Earth512 EmpireRunner.Open passes all EmpireInvariants on EU5 global provinces.");
            }
            else if (w == 1024)
            {
                var eworld = EmpireRunner.Open(map, 42);
                Check(EmpireInvariants.Check(eworld).Count == 0,
                    "Earth1024 EmpireRunner.Open passes all EmpireInvariants on EU5 global provinces.");

                int TileAtLonLat(double lon, double lat)
                {
                    int tx = Math.Clamp((int)((lon + 180.0) / 360.0 * w), 0, w - 1);
                    int ty = Math.Clamp((int)((lat + 90.0) / 180.0 * (w / 2)), 0, w / 2 - 1);
                    return ty * w + tx;
                }
                int PidNear(double lon, double lat, string expectedDefault)
                {
                    int cTile = TileAtLonLat(lon, lat);
                    int cx = cTile % w, cy = cTile / w;
                    for (int r = 0; r <= 3; r++)
                        for (int dy = -r; dy <= r; dy++)
                            for (int dx = -r; dx <= r; dx++)
                            {
                                int t = map.Index(cx + dx, cy + dy);
                                if (t < 0) continue;
                                int pid = map.NaturalProvinces.ProvinceAt(t);
                                if (pid > 0 && ParchmentProvinceLabels.TryGetEarthCk3ProvinceName(eworld, pid, null, out string nm) &&
                                    nm == expectedDefault)
                                    return pid;
                            }
                    return 0;
                }

                // Verify iconic EU5 Chinese provinces across Eurasia AND all other continents!
                int pidParis = PidNear(2.35, 48.86, "法兰西地区");
                int pidVenice = PidNear(12.33, 45.44, "威尼斯");
                int pidDanzig = PidNear(18.65, 54.35, "但泽");
                int pidKaifeng = PidNear(114.31, 34.80, "开封");
                int pidHenan = PidNear(112.45, 34.62, "河南");
                int pidBeijing = PidNear(116.40, 39.90, "顺天");
                int pidHangzhou = PidNear(120.15, 30.27, "杭州");
                int pidKyoto = PidNear(135.76, 35.01, "山城");
                int pidBaghdad = PidNear(44.37, 33.31, "巴格达");
                int pidByz = PidNear(28.98, 41.01, "拜占庭");
                int pidCairo = PidNear(31.24, 30.04, "开罗");
                int pidZimbabwe = PidNear(30.93, -20.27, "上伦德");
                int pidCahokia = PidNear(-90.06, 38.65, "卡霍基亚");
                int pidAnahuac = PidNear(-99.13, 19.43, "阿纳瓦克");
                int pidLaPlata = PidNear(-58.38, -34.60, "拉普拉塔");
                int pidDharug = PidNear(151.21, -33.87, "达鲁格");
                int pidSurgut = PidNear(73.40, 61.25, "苏尔古特");
                Check(pidParis > 0 && pidVenice > 0 && pidDanzig > 0 && pidKaifeng > 0 && pidHenan > 0 &&
                      pidBeijing > 0 && pidHangzhou > 0 && pidKyoto > 0 && pidBaghdad > 0 && pidByz > 0 &&
                      pidCairo > 0 && pidZimbabwe > 0 && pidCahokia > 0 && pidAnahuac > 0 && pidLaPlata > 0 &&
                      pidDharug > 0 && pidSurgut > 0,
                    $"Resolved iconic global EU5 Chinese provinces across all 6 continents (Paris={pidParis}, Venice={pidVenice}, Danzig={pidDanzig}, Kaifeng={pidKaifeng}, Beijing={pidBeijing}, Kyoto={pidKyoto}, Baghdad={pidBaghdad}, Byz={pidByz}, Cairo={pidCairo}, Zimbabwe={pidZimbabwe}, Cahokia={pidCahokia}, Anahuac={pidAnahuac}, LaPlata={pidLaPlata}, Sydney={pidDharug}, Surgut={pidSurgut}).");

                // Verify curated cultural exonyms on EU5 Eurasian provinces!
                bool okDzSlav = ParchmentProvinceLabels.TryGetEarthCk3ProvinceName(eworld, pidDanzig, "Slavonic", out string dzSlav);
                bool okDzGer = ParchmentProvinceLabels.TryGetEarthCk3ProvinceName(eworld, pidDanzig, "Germanic", out string dzGer);
                Check(okDzSlav && dzSlav == "格但斯克" && okDzGer && dzGer == "但泽",
                    $"Cultural exonyms for Gdańsk/Danzig: Slavonic='{dzSlav}', Germanic='{dzGer}'.");
                bool okByzRom = ParchmentProvinceLabels.TryGetEarthCk3ProvinceName(eworld, pidByz, "Roma", out string byzRom);
                bool okByzTur = ParchmentProvinceLabels.TryGetEarthCk3ProvinceName(eworld, pidByz, "Youmu", out string byzTur);
                Check(okByzRom && byzRom == "拜占庭" && okByzTur && byzTur == "君士坦丁尼耶",
                    $"Cultural exonyms for Byzantion: Roma='{byzRom}', Youmu='{byzTur}'.");

                // Verify unclaimed-unnamed rule on Earth AND owned EU5 naming + player rename override!
                int unclaimedProv = 0;
                foreach (int cand in new[] { pidKaifeng, pidHenan, pidParis, pidVenice, pidDanzig, pidKyoto, pidBaghdad, pidCairo, pidCahokia })
                    if (ParchmentProvinceLabels.ProvinceOwner(eworld, cand) == null) { unclaimedProv = cand; break; }
                Check(unclaimedProv > 0 && string.IsNullOrEmpty(ParchmentProvinceLabels.ProvinceName(eworld, unclaimedProv)),
                    $"Unclaimed Earth EU5 province #{unclaimedProv} stays unnamed (无主的地块没有名字).");

                // Found a city with an arbitrary random name inside Hangzhou and verify EU5 name beats random city name AND player rename works!
                var someRealm = eworld.LiveRealms.First(r => r.Capital != null);
                int testTile = map.NaturalProvinces.TilesOf(pidHangzhou)[0];
                if (eworld.TileCity[testTile] < 0)
                    WorldOps.FoundCity(eworld, testTile, someRealm, "随机测试城名");
                string ownedHz = ParchmentProvinceLabels.ProvinceName(eworld, pidHangzhou);
                Check(ownedHz == "杭州",
                    $"Owned Earth EU5 province shows EU5 Chinese name '杭州' instead of random city name (got '{ownedHz}').");
                Check(ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(eworld, pidHangzhou, "临安府", out _, out string renamedHz, out _) &&
                      renamedHz == "临安府" && ParchmentProvinceLabels.ProvinceName(eworld, pidHangzhou) == "临安府",
                    "Player per-culture rename overrides EU5 Earth province name cleanly.");
                Check(ParchmentProvinceLabels.ProvinceNameForCulture(eworld, pidHangzhou, "Roma") == "杭州",
                    "Other cultures still see default EU5 name '杭州' after owner renames it.");
                Check(ParchmentProvinceLabels.TryResetProvinceNameForCurrentOwner(eworld, pidHangzhou, out _, out string resetHz, out _) &&
                      resetHz == "杭州",
                    "Resetting custom name restores authentic EU5 Chinese name '杭州'.");

                // Verify 2-tier zoom-in nested Location labels (CityLabels) & 5-tier BuildEarthDivisionLabels strictly respect unclaimed-unnamed!
                var provPlan = ParchmentProvinceLabels.Capture(eworld).Fit(default);
                Check(provPlan.CountryLabels.Count > 0 && provPlan.CityLabels.Count > 0,
                    $"Earth1024 Province label plan populates outer provinces ({provPlan.CountryLabels.Count}) AND nested inner EU5 locations ({provPlan.CityLabels.Count}).");
                int hzStart = 0, hzCount = 0; ushort[] hzLocs = null;
                bool hasHzLocs = ParchmentProvinceLabels.TryGetEarthProvinceTemplateId(eworld, pidHangzhou, out ushort hzTplId, out _) &&
                    tpl.GetProvinceLocations(hzTplId, out hzStart, out hzCount, out hzLocs) && hzCount > 0;
                string firstHzLoc = hasHzLocs ? tpl.GetLocationName(hzLocs[hzStart]) : "";
                Check(hasHzLocs && provPlan.CityLabels.Any(l => l.DisplayName == firstHzLoc),
                    $"Nested EU5 location labels include owned Hangzhou's child location ('{firstHzLoc}').");

                int uStart = 0, uCount = 0; ushort[] uLocs = null;
                bool leakedUnclaimed = false;
                if (ParchmentProvinceLabels.TryGetEarthProvinceTemplateId(eworld, unclaimedProv, out ushort uncTplId, out _) &&
                    tpl.GetProvinceLocations(uncTplId, out uStart, out uCount, out uLocs) && uCount > 0)
                {
                    var uAnc = tpl.GetDivisionAnchor(EarthDivisionLevel.Location, uLocs[uStart]);
                    float uTx = uAnc.Cx * ((float)w / tpl.FullWidth);
                    float uTy = uAnc.Cy * ((float)(w / 2) / tpl.FullHeight);
                    leakedUnclaimed = provPlan.CityLabels.Any(l => Math.Abs(l.TileX - uTx) < 0.05f && Math.Abs(l.TileY - uTy) < 0.05f);
                }
                Check(!leakedUnclaimed,
                    "Unclaimed Earth province's child locations are strictly excluded from nested Location labels (无主的地块没有名字).");

                foreach (var divLevel in new[] { EarthDivisionLevel.Location, EarthDivisionLevel.Area, EarthDivisionLevel.Region, EarthDivisionLevel.Subcontinent })
                {
                    var divPlan = ParchmentProvinceLabels.BuildEarthDivisionLabels(eworld, divLevel);
                    Check(divPlan.CountryLabels.Count > 0 &&
                          divPlan.CountryLabels.All(e => !string.IsNullOrWhiteSpace(e.DisplayName) && e.Baseline != null),
                        $"Earth1024 BuildEarthDivisionLabels({divLevel}) produced {divPlan.CountryLabels.Count} valid labels (sample: {string.Join(", ", divPlan.CountryLabels.Take(5).Select(e => e.DisplayName))}).");
                }

                // Verify progressive 4-layer peel-open drill-down (Subcontinent -> Region -> Area -> Province -> Location) & branch switching!
                Check(tpl.GetDivisionAnchor(EarthDivisionLevel.Province, provParis).Valid,
                    "Derived 8K Province anchor is valid for peeled Province labels.");
                ushort locRome = tpl.AtLocation(Fx(12.49), Fy(41.90));
                ushort regRome = tpl.LocationToDivision(locRome, EarthDivisionLevel.Region);
                ushort areaRome = tpl.LocationToDivision(locRome, EarthDivisionLevel.Area);
                ushort subEastAsia = tpl.LocationToDivision(locBeijing, EarthDivisionLevel.Subcontinent);
                var drill = new List<EarthDivisionScope>();
                Check(tpl.ApplyDrillClick(drill, EarthDivisionLevel.Subcontinent, EarthDivisionLevel.Subcontinent, subParis) && drill.Count == 1,
                    "Peel step 1: clicking West Europe Subcontinent pushes depth 1.");
                Check(tpl.ResolveVisibleDivision(locParis, EarthDivisionLevel.Subcontinent, drill, out var vL1, out ushort vId1, out bool f1, out _) &&
                      vL1 == EarthDivisionLevel.Region && vId1 == regParis && f1,
                    "Depth 1: Paris inside peeled West Europe displays as France Region (focused).");
                Check(tpl.ResolveVisibleDivision(locBeijing, EarthDivisionLevel.Subcontinent, drill, out var vB1, out ushort vBId1, out bool fB1, out _) &&
                      vB1 == EarthDivisionLevel.Subcontinent && vBId1 == subEastAsia && !fB1,
                    "Depth 1: Beijing outside West Europe stays East Asia Subcontinent (unfocused).");

                Check(tpl.ApplyDrillClick(drill, EarthDivisionLevel.Subcontinent, EarthDivisionLevel.Region, regParis) && drill.Count == 2 &&
                      tpl.ApplyDrillClick(drill, EarthDivisionLevel.Subcontinent, EarthDivisionLevel.Area, areaParis) && drill.Count == 3 &&
                      tpl.ApplyDrillClick(drill, EarthDivisionLevel.Subcontinent, EarthDivisionLevel.Province, provParis) && drill.Count == 4,
                    "Peel steps 2-4: clicking France -> Ile-de-France -> Paris Province drills cleanly to depth 4.");
                Check(tpl.ResolveVisibleDivision(locParis, EarthDivisionLevel.Subcontinent, drill, out var vL4, out ushort vId4, out bool f4, out _) &&
                      vL4 == EarthDivisionLevel.Location && vId4 == locParis && f4,
                    "Depth 4: Paris resolves to leaf Location (巴黎, focused) while Rome remains Italy Region.");
                Check(tpl.ResolveVisibleDivision(locRome, EarthDivisionLevel.Subcontinent, drill, out var vR4, out ushort vRId4, out bool fR4, out _) &&
                      vR4 == EarthDivisionLevel.Region && vRId4 == regRome && !fR4,
                    "Depth 4: sibling Italy stays Region while France/Paris is peeled to Location.");

                // Clicking sibling Region (Italy) while at Depth 4 folds France branch cleanly and peels Italy!
                Check(tpl.ApplyDrillClick(drill, EarthDivisionLevel.Subcontinent, EarthDivisionLevel.Region, regRome) && drill.Count == 2 &&
                      tpl.ResolveVisibleDivision(locRome, EarthDivisionLevel.Subcontinent, drill, out var vR2, out ushort vRId2, out bool fR2, out _) &&
                      vR2 == EarthDivisionLevel.Area && vRId2 == areaRome && fR2 &&
                      tpl.ResolveVisibleDivision(locParis, EarthDivisionLevel.Subcontinent, drill, out var vP2, out ushort vPId2, out bool fP2, out _) &&
                      vP2 == EarthDivisionLevel.Region && vPId2 == regParis && !fP2,
                    "Branch switch: clicking sibling Italy Region folds France cleanly and peels Italy into Areas.");

                // Verify mixed multi-tier labels on Earth1024 when East Asia is peeled!
                var eaDrill = new List<EarthDivisionScope> { new EarthDivisionScope(EarthDivisionLevel.Subcontinent, subEastAsia) };
                var eaPeeledPlan = ParchmentProvinceLabels.BuildEarthDivisionLabels(eworld, EarthDivisionLevel.Subcontinent, eaDrill);
                Check(eaPeeledPlan.CountryLabels.Count > 0 &&
                      eaPeeledPlan.CountryLabels.Any(e => e.DisplayName == "华东" || e.DisplayName == "华北") &&
                      !eaPeeledPlan.CountryLabels.Any(e => e.DisplayName == "东亚"),
                    $"Mixed peeled label plan replaces '东亚' with child Regions while keeping outer Subcontinents ({eaPeeledPlan.CountryLabels.Count} labels, top: {string.Join(", ", eaPeeledPlan.CountryLabels.Take(6).Select(e => e.DisplayName))}).");

                // Verify camera-zoom auto-unfolding ladder & anti-flicker hysteresis (Subcontinent <-> Region <-> Area <-> Province, never scattering past Province).
                var z0 = EarthProvinceTemplate.ResolveAutoZoomLevel(5.69f, EarthDivisionLevel.Province);
                var z1 = EarthProvinceTemplate.ResolveAutoZoomLevel(1.50f, z0);
                var z1Hyst = EarthProvinceTemplate.ResolveAutoZoomLevel(2.35f, z1);
                var z2 = EarthProvinceTemplate.ResolveAutoZoomLevel(0.65f, z1);
                var z2Hyst = EarthProvinceTemplate.ResolveAutoZoomLevel(1.02f, z2);
                var z3 = EarthProvinceTemplate.ResolveAutoZoomLevel(0.24f, z2);
                var z3Hyst = EarthProvinceTemplate.ResolveAutoZoomLevel(0.40f, z3);
                var zClose = EarthProvinceTemplate.ResolveAutoZoomLevel(0.08f, z3);
                var zOutA = EarthProvinceTemplate.ResolveAutoZoomLevel(0.48f, zClose);
                var zOutR = EarthProvinceTemplate.ResolveAutoZoomLevel(1.20f, zOutA);
                var zOutS = EarthProvinceTemplate.ResolveAutoZoomLevel(2.70f, zOutR);
                var zDirect = EarthProvinceTemplate.ResolveAutoZoomLevel(0.22f, EarthDivisionLevel.Subcontinent);
                Check(z0 == EarthDivisionLevel.Subcontinent && z1 == EarthDivisionLevel.Region && z1Hyst == EarthDivisionLevel.Region &&
                      z2 == EarthDivisionLevel.Area && z2Hyst == EarthDivisionLevel.Area &&
                      z3 == EarthDivisionLevel.Province && z3Hyst == EarthDivisionLevel.Province && zClose == EarthDivisionLevel.Province &&
                      zOutA == EarthDivisionLevel.Area && zOutR == EarthDivisionLevel.Region && zOutS == EarthDivisionLevel.Subcontinent &&
                      zDirect == EarthDivisionLevel.Province,
                    "Auto-zoom ladder unfolds Subcontinent -> Region -> Area -> Province with hysteresis and stays on Province at close-up for nested Location names.");
            }
        }
    }
}
