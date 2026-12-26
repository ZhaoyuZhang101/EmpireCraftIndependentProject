using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    static EmpireWorld DistrictPlain(int count = 6,int timber = 18)
    {
        var world = PioneerFixture(population:12000, timber:timber, prepareMap:PartitionPlain);
        for (int i=1; i<=count; i++)
            Check(GodOps.ClaimTileByGod(world,world.Cities[0],world.Map.Index(18+i*2,16),out var reason),
                "District survey requires a connected belt of empty provinces: " + reason);
        return world;
    }

    // Exercise the public state/people migration path. A funded project is
    // an alternative means of founding a dependency, not a sixth seat.
    public static void DistrictMigrations()
    {
        checks=0;
        GameData.Folder=DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        // Fund just this migration. A second autonomous expedition has its
        // own slot and travel tests below.
        var world=DistrictPlain(0,PioneerSettlementSystem.FoundingTimber);
        var city=world.Cities[0];
        world.Month=3;
        int tile=world.Map.Index(21,16);
        var state=city.Realm.GetOrCreate().settlement=new StateSettlementData();
        state.project=new StateSettlementProject{source=city.Key,owner=city.Realm.Key,zone=tile,started=GameClock.Now,
            spontaneous=true,cause="famine"};
        Check(ProvinceSettlementSystem.SlotsUsed(city)==1,
            "A funded or spontaneous migration with a destination must reserve a dependent slot.");
        Check(!WorldOps.CanClaim(world,city,tile) && WorldOps.CanClaimDistrict(city,tile,false,state.project),
            "Ordinary expansion may not spend the migration project reservation.");
        int timber=FlatHarvestResources.Of(world.Map).CityStock(city.Id).Wood;
        double census=city.Population;
        StateSettlementSystem.Check(city.Realm);
        var s=RuralSettlementSystem.At(21,16);
        Check(world.Cities.Count==1 && state.project==null && s!=null && s.stage==0 &&
            RuralSettlementSystem.CityOf(s)==city && s.settled_migrants>0 && s.founding_families?.Count>0,
            $"A state-organized group starts at a dependent camp in a neighboring province ({state.status}).");
        Check(Math.Abs(city.Population+s.settled_migrants-census)<.5 && ProvinceSettlementSystem.SlotsUsed(city)==1 &&
            FlatHarvestResources.Of(world.Map).CityStock(city.Id).Wood==timber-PioneerSettlementSystem.FoundingTimber,
            "No free settlers, duplicated project slot or double payment for supplies.");
        Check(!WorldOps.CanReleaseLand(world,city,tile),"Releasing a province under a town would orphan all of its families.");
        ProvinceSettlementSystem.MonthTick(world);
        Check(s.stage==0,"A large founding cohort must still live through the first-house season.");
        world.Month+=6;
        ProvinceSettlementSystem.MonthTick(world);
        Check(s.stage==1,"The first season leads to a village before a market town.");
        world.Month++;
        ProvinceSettlementSystem.MonthTick(world);
        Check(s.stage==1,"The village cannot skip its development period on the following tick.");
        world.Month+=18;
        ProvinceSettlementSystem.MonthTick(world);
        Check(s.stage==2,"A large established village can develop into a town.");
        var oldStatus=state.status;
        state.project=new StateSettlementProject{source=city.Key,owner=city.Realm.Key,zone=world.Map.Index(30,16),
            started=GameClock.Now,spontaneous=true,cause="famine"};
        world.Month++;
        StateSettlementSystem.Check(city.Realm);
        Check(state.project==null && world.Cities.Count==1 && ProvinceSettlementSystem.SlotsUsed(city)==1 &&
            world.CityAt(world.Map.Index(30,16))==null,"A project cannot jump over intervening empty provinces.");
        CheckProvinceOwners(world);
        int moved=s.settled_migrants;
        world=DistrictPlain(0);
        city=world.Cities[0];
        world.Month=100;
        city.Realm.AddMoney(50000);
        FlatHarvestResources.StoreCargo(world.Map,city.Realm.Id,city.Id,
            new TownCargo{Wood=16,Grain=16000,Stone=80});
        state=city.Realm.GetOrCreate().settlement=new StateSettlementData();
        state.project=new StateSettlementProject{source=city.Key,owner=city.Realm.Key,zone=tile,started=0};
        var stores=FlatHarvestResources.Of(world.Map);
        int cash=city.Realm.GetMoney(), logs=stores.Camp.Wood;
        census=city.Population;
        StateSettlementSystem.Check(city.Realm);
        s=RuralSettlementSystem.At(21,16);
        Check(state.project==null && s!=null && world.Cities.Count==1 && s.founding_families.Count>0 &&
            s.settled_migrants>0 && Math.Abs(city.Population+s.settled_migrants-census)<.5 &&
            RuralSettlementSystem.CityOf(s)==city && city.Realm.GetMoney()<cash && state.reserved_project_gold==0,
            $"Official migration needs real families, a dependent settlement and paid invoices ({state.status}).");
        var depot=stores.CityStock(OverlandEconomyDirector.StockIdForSite(-s.id,true));
        Check(depot.Stone==ModClass.SETTLEMENT_STONE && depot.Wood==ModClass.SETTLEMENT_WOOD-PioneerSettlementSystem.FoundingTimber &&
            stores.Camp.Wood==logs-PioneerSettlementSystem.FoundingTimber && depot.Grain>0 && depot.Gold==50,
            "Government cargo debits the donor, deposits into the village and consumes six first-house logs once.");
        Console.WriteLine($"District migration {checks} passed. {moved} settlers. {oldStatus}. Sponsored {s.settled_migrants} people.");
    }

    public static void MultiProvinceSharedCityNameChecks()
    {
        checks=0;
        GameData.Folder=DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        var w=DistrictPlain(4);
        City c=w.Cities[0];
        var owner=c.Realm;
        var han=w.Cultures.NewObject(); han.Name="华夏"; han.Family="Huaxia";
        owner.SetCulture(han); c.SetCulture(han);
        var ids=ProvinceSettlementSystem.OwnedNaturalProvinces(w,c);
        var initial=c.Name;
        string streetName=c.StreetSurveyName;
        string Title(int id)=>ParchmentProvinceLabels.ProvinceName(w,id);
        Check(ids.Count==5 && ids.All(id=>Title(id)==initial),
            "All five provinces must use the name of their own capital by default.");
        var first=ParchmentProvinceLabels.Capture(w);
        var label=first.Fit(default).CountryLabels.Single(l=>l.DisplayName==initial);
        Check(label.AreaTiles==c.Tiles.Count,"Only one connected main label should cover the whole district.");
        int revision=w.TerritoryRevision, names=w.ProvinceNameRevision;
        Check(ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(w,ids[2],"  新安  ",out _,out var name,out _) &&
            name=="新安" && c.Name==name && ids.All(id=>Title(id)==name && ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(w,id)) &&
            revision<w.TerritoryRevision && names<w.ProvinceNameRevision && !first.Matches(w),
            "Editing a subordinate province must rename its capital and siblings together.");
        var renamed=ParchmentProvinceLabels.Capture(w,first);
        Check(renamed.FullyReused && renamed.Fit(default).CountryLabels.Single(l=>l.DisplayName==name).Baseline==label.Baseline,
            "Names change without throwing away fitted geometry or blinking the map.");
        int fresh=w.Map.Index(28,16);
        WorldOps.ClaimTile(w,c,fresh);
        var pid=w.Map.NaturalProvinces.ProvinceAt(fresh);
        Check(Title(pid)==name && ParchmentProvinceLabels.HasCustomProvinceNameForCurrentOwner(w,pid),
            "Annexed land must inherit a custom administrative title.");
        Check(ParchmentProvinceLabels.TryResetProvinceNameForCurrentOwner(w,pid,out _,out var restored,out _) &&
            restored==initial && c.Name==initial && w.CustomProvinceNameCount==0,
            "Reset on any district restores the pre-edit name across all holdings.");
        ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(w,ids[4],"临河",out _,out _,out _);
        revision=w.TerritoryRevision;
        c.Name="河阳";
        Check(ids.All(id=>Title(id)=="河阳") && w.TerritoryRevision>revision,
            "A direct name change cannot leave a stale province override.");
        var neighbor=WorldOps.FoundCity(w,w.Map.Index(30,16),owner,c.Name);
        var separate=ParchmentProvinceLabels.Capture(w).Fit(default).CountryLabels;
        Check(separate.Count(l=>l.DisplayName==c.Name)==2,"Adjacent cities with equal names remain separate.");
        Check(ProvinceSettlementSystem.ReassignProvince(w,ids[2],neighbor,out _),"Create a detached holding.");
        var islands=ParchmentProvinceLabels.Capture(w).Fit(default).CountryLabels;
        Check(islands.Count(l=>l.DisplayName==c.Name)==4,"Each disconnected area gets a label without a line through a different city.");
        ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(w,ids[4],"临安",out _,out _,out _);
        var foreign=EmpireBootstrap.FoundHouse(w,w.Map.Index(46,16));
        var rome=w.Cultures.NewObject();rome.Name="罗马";rome.Family="Roma"; foreign.SetCulture(rome);
        WorldOps.TransferCity(w,c,foreign);
        Check(!c.IsCapital() && c.HasCapitalFoundations() && neighbor.IsCapital() && !neighbor.HasCapitalFoundations(),
            "Transfer must not shrink the defeated capital or enlarge the successor's walls.");
        Check(c.Name!="临安" && Title(ids[0])==c.Name &&
            ParchmentProvinceLabels.ProvinceNameForRealm(w,ids[0],owner)=="临安","A conqueror may not erase the previous culture's name.");
        ParchmentProvinceLabels.TryRenameProvinceForCurrentOwner(w,ids[0],"Nova",out _,out _,out _);
        WorldOps.TransferCity(w,c,owner);
        Check(c.Name=="临安" && Title(ids[4])=="临安" && ParchmentProvinceLabels.ProvinceNameForRealm(w,ids[4],foreign)=="Nova",
            "Each sovereign culture recovers its own name.");
        Check(c.StreetSurveyName==streetName && c.Name!=streetName,"Renaming districts must not reroll the street network.");
        var stored=EmpireSave.Encode(w);
        var loaded=EmpireSave.Decode(stored,w.Map);
        loaded.Activate();
        Check(loaded.Cities[c.Id].StreetSurveyName==streetName,"The first street survey must survive changing sovereigns and saving.");
        Check(ProvinceSettlementSystem.OwnedNaturalProvinces(loaded,loaded.Cities[c.Id]).All(id=>
            ParchmentProvinceLabels.ProvinceName(loaded,id)==loaded.Cities[c.Id].Name) &&
            loaded.Cities[c.Id].GetCityName()=="临安","Display suffixes must not disturb synchronized names across a save.");
        var oldSeat=loaded.Cities[c.Id];
        var successor=loaded.Cities[neighbor.Id];
        Check(oldSeat.HasCapitalFoundations() && !successor.HasCapitalFoundations() && !oldSeat.IsCapital() && successor.IsCapital(),
            "The two founding scales must survive restoration of the original sovereign and a reload.");
        WorldOps.MoveCapital(loaded,oldSeat.Realm,oldSeat);
        WorldOps.MoveCapital(loaded,oldSeat.Realm,successor);
        Check(oldSeat.HasCapitalFoundations() && !successor.HasCapitalFoundations(),
            "Moving court again must never overwrite the original council plots.");
        var north=DistrictPlain(0);
        var lord=north.Cities[0];
        WorldOps.ClaimTile(north,lord,north.Map.Index(18,14));
        Check(ParchmentProvinceLabels.Capture(north).Fit(default).CountryLabels.Single().AreaTiles==8,
            "North and south neighbours share one label as well as east and west.");
        var chosen=WorldOps.FoundCity(north,north.Map.Index(30,16),lord.Realm,"新府");
        WorldOps.MoveCapital(north,lord.Realm,chosen);
        Check(chosen.IsCapital() && !chosen.HasCapitalFoundations() && !lord.IsCapital() && lord.HasCapitalFoundations(),
            "A planned court move must keep both original footprints even without a previous war.");
        var historical=PioneerFixture(prepareMap:map=>{PartitionPlain(map);map.Preset=TerrainPreset.Earth;});
        Check(!historical.SyncProvinceNames,"Earth must preserve its regional atlas by default.");
        historical.SyncProvinceNames=true;
        var seat=historical.Cities[0];
        WorldOps.ClaimTile(historical,seat,historical.Map.Index(20,16));
        Check(ProvinceSettlementSystem.OwnedNaturalProvinces(historical,seat).All(id=>
            ParchmentProvinceLabels.ProvinceName(historical,id)==seat.Name),
            "Selecting synchronized titles is possible on Earth without changing its physical province map.");
        Console.WriteLine($"Shared titles {checks} passed. {ids.Count} provinces, {islands.Count} connected labels after reassignment.");
    }

    public static void CapitalDistricts()
    {
        checks=0;
        Check(DistrictFootprint.CapitalEra(0,15000)==0 &&
            DistrictFootprint.CapitalEra(1,DistrictFootprint.SettlementPopulation-1)==0 &&
            DistrictFootprint.CapitalEra(1,DistrictFootprint.SettlementPopulation)==1 &&
            DistrictFootprint.CapitalEra(2,185000)==1 &&
            DistrictFootprint.CapitalEra(3,14000)==2 && DistrictFootprint.CapitalEra(3,15000)==3 &&
            DistrictFootprint.CapitalEra(6,40000)==4 && DistrictFootprint.CapitalEra(8,90000)==5,
            "Provincial towns must be able to expand past the stockade without modernising early.");
        GameData.Folder=DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        var world=DistrictPlain();
        var city=world.Cities[0];
        RuralSettlement Found(int x,int y=16) =>
            ProvinceSettlementSystem.FoundSubordinateInCapital(world,city,world.Map.Index(x,y),out _,manual:true);
        Check(Found(19)==null,"Manual placement cannot place a village in the capital's own province.");
        Check(Found(20)!=null && Found(21,17)==null,"One natural province has only one civil seat, even by hand.");
        for(int x=22;x<=28;x+=2) Check(Found(x)!=null,"A free province can house a dependent seat.");
        var town=RuralSettlementSystem.At(26,16);
        ProvinceSettlementSystem.SetStage(town,SubordinateSettlementStage.LargeCity);
        Check(Found(30)==null && ProvinceSettlementSystem.StandingSubordinates(city).Count==5,
            "A prefecture still takes a slot until actual promotion. Never allow six dependent seats.");
        CheckProvinceOwners(world);
        CheckCapitalExchange(world,city);
        var small = PioneerFixture(population:699,timber:0,prepareMap:PartitionPlain);
        Check(CityExpansionPatch.PickNeighborProvinceEntry(small.Cities[0])==null,"Early small capitals cannot outgrow their population target.");
        small.Cities[0].Population=700;
        Check(CityExpansionPatch.PickNeighborProvinceEntry(small.Cities[0])!=null,"The second province opens at 700 people.");
        var reserved=PioneerFixture(population:12000,timber:30,prepareMap:map=>
        {
            var units=Enumerable.Range(0,map.Count).Select(t=>1+t%map.Width/7+t/map.Width/2*10).ToArray();
            map.NaturalProvinces=NaturalProvinceMap.Restore(map,units,units.Max()+1);
        });
        var origin=reserved.Cities[0];
        foreach(var (x,y) in new[]{(21,16),(10,16),(14,14),(14,19)})
        {
            int plot=reserved.Map.Index(x,y);
            Check(GodOps.ClaimTileByGod(reserved,origin,plot,out _) &&
                ProvinceSettlementSystem.FoundSubordinateInCapital(reserved,origin,plot,out _,manual:true)!=null,
                "Make room for exactly one more expedition.");
        }
        reserved.Month=1;
        PioneerSettlementSystem.Month(reserved);
        Check(reserved.Pioneers.Count==1,"The last place can be reserved by a real expedition.");
        var firstColony=reserved.Map.Index(21,16);
        int activeDistrict=reserved.Map.NaturalProvinces.ProvinceAt(firstColony);
        Check(!ProvinceSettlementSystem.DesignateProvinceCapital(reserved,origin,firstColony,out _) &&
            ProvinceSettlementSystem.SplitAdministrativeProvince(reserved,new[]{activeDistrict},firstColony,null,out _)==null &&
            reserved.Pioneers.Count==1 && ProvinceSettlementSystem.SlotsUsed(origin)==5 && reserved.Cities.Count==1,
            "A founding party keeps the same departure, jurisdiction and reserved slot during a manual reorganisation.");
        int extra=reserved.Map.Index(26,14);
        if (reserved.Map.NaturalProvinces.ProvinceAt(extra)==reserved.Map.NaturalProvinces.ProvinceAt(reserved.Pioneers[0].DestinationTile))
            extra=reserved.Map.Index(26,18);
        Check(GodOps.ClaimTileByGod(reserved,origin,extra,out _),"A manual grant of empty land is distinct from founding.");
        Check(ProvinceSettlementSystem.FoundSubordinateInCapital(reserved,origin,extra,out _,manual:true)==null,
            "A manual village cannot take a place promised to a party in transit.");
        WorldLaws.FixedSettlements.Enabled=true;
        reserved.Month++;
        PioneerSettlementSystem.Month(reserved);
        WorldLaws.FixedSettlements.Enabled=false;
        Check(reserved.Pioneers.Count==0 && origin.Population==12000 && FlatHarvestResources.Of(reserved.Map).CityStock(origin.Id).Wood>=6,
            "Suspended expansion returns families and timber and releases the reservation.");
        Console.WriteLine($"Capital district constraints {checks} passed.");
    }

    static void CheckCapitalExchange(EmpireWorld world,City capital)
    {
        var map=world.Map;
        int old=capital.Tile, site=map.Index(26,16);
        var town=RuralSettlementSystem.At(26,16);
        town.name="白沙村"; town.name_origin=town.name_stem=""; town.named_by_hand=false;
        town.style="japan"; town.style_by_hand=true; town.walled=false; town.settled_migrants=33;
        capital.Name="青溪";
        var data=capital.GetOrCreate();
        data.map_style="egypt"; data.map_style_by_hand=true; data.plan_walls=1;
        var stock=FlatHarvestResources.Of(map);
        var capitalStore=stock.CityStock(capital.Id);
        HarvestStockpile Warehouse(RuralSettlement village) =>
            stock.CityStock(OverlandEconomyDirector.StockIdForSite(-village.id,true));
        var local=Warehouse(town);
        capitalStore.Gold=19; capitalStore.Grain=42; capitalStore.Wood=32;
        local.Gold=3; local.Grain=105; local.Wood=14;
        var oldBoat=stock.FishingFleets[capital.Id]=new FishingFleet { DockTile=old, WaterTile=old+1, HasBoat=true, Cargo=7 };
        var newBoat=town.fishing_boat=new FishingFleet { DockTile=site, WaterTile=site+1, HasBoat=true, Cargo=5 };
        double total=capital.Population+town.settled_migrants;
        Check(!ProvinceSettlementSystem.DesignateProvinceCapital(world,capital,site+1,out _) &&
            !ProvinceSettlementSystem.DesignateProvinceCapital(world,capital,map.Index(30,16),out _) &&
            capital.Tile==old && local.Gold==3 && capitalStore.Gold==19 && RuralSettlementSystem.At(26,16)==town,
            "Cannot bypass a standing seat or fill a sixth slot by moving the capital.");
        Check(ProvinceSettlementSystem.DesignateProvinceCapital(world,capital,site,out var why),
            "A full district can exchange its seat with one of the five dependencies. "+why);
        var former=RuralSettlementSystem.At(old%map.Width,old/map.Width);
        Check(former!=null && former.name=="青溪" && capital.Tile==site && capital.Tiles[0]==site &&
            RuralSettlementSystem.ById(town.id)==null && ProvinceSettlementSystem.SlotsUsed(capital)==5,
            "The previous seat becomes exactly one dependency and the promoted site is unique.");
        var left=Warehouse(former);
        Check(left.Gold==19 && left.Grain==42 && left.Wood==32 && capitalStore.Gold==3 &&
            capitalStore.Grain==105 && capitalStore.Wood==14 && local.Gold==0 && local.Grain==0 && local.Wood==0,
            "The two warehouses stay at their own locations, without an extra founding grant.");
        Check(former.fishing_boat==oldBoat && stock.FishingFleets[capital.Id]==newBoat &&
            former.style=="egypt" && former.style_by_hand && former.walled && data.map_style=="japan" &&
            data.map_style_by_hand && data.plan_walls==0 && capital.Name=="白沙" && data.former_settlement=="白沙村",
            "Boats, pending catch, hand-picked styles, walls and the village name follow the actual sites.");
        Check(total==capital.Population+former.settled_migrants && world.CityAt(old)==capital,
            "Switching seats does not create or lose migrants.");
        Check(ProvinceSettlementSystem.DesignateProvinceCapital(world,capital,old,out _) &&
            stock.FishingFleets[capital.Id]==oldBoat && capitalStore.Gold==19 && capitalStore.Grain==42 &&
            Warehouse(RuralSettlementSystem.At(26,16)).Gold==3 &&
            RuralSettlementSystem.At(26,16).fishing_boat==newBoat && ProvinceSettlementSystem.SlotsUsed(capital)==5,
            "Making the old town capital again does not duplicate any depot, boat or slot.");
        Check(ProvinceSettlementSystem.DesignateProvinceCapital(world,capital,old+1,out _) &&
            capital.Tile==old+1 && RuralSettlementSystem.At(old%map.Width,old/map.Width)==null &&
            ProvinceSettlementSystem.SlotsUsed(capital)==5 && capitalStore.Gold==19,
            "A move within the same province relocates the single seat and keeps its warehouse.");
        CheckProvinceOwners(world);
    }

    // Follow a real expedition all the way from the fifth booking to an
    // autonomous capital, without setting a stage or invoking elevation.
    public static void CapitalCalendar()
    {
        checks=0;
        GameData.Folder=DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        var world=DistrictPlain(5,timber:0);
        var mother=world.Cities[0];
        for(int x=20;x<=26;x+=2)
            Check(ProvinceSettlementSystem.FoundSubordinateInCapital(world,mother,world.Map.Index(x,16),
                out _,SubordinateSettlementStage.Village,manual:true,supplyFromCapital:false)!=null,
                "Four existing villages leave a single place at the frontier.");
        FlatHarvestResources.StoreCargo(world.Map,mother.Realm.Id,mother.Id,
            new TownCargo{Wood=PioneerSettlementSystem.FoundingTimber});
        double startingPopulation=mother.Population;
        world.Month=1;
        ProvinceSettlementSystem.MonthTick(world);
        var party=world.Pioneers.SingleOrDefault();
        Check(party!=null && ProvinceSettlementSystem.SlotsUsed(mother)==5 &&
            ProvinceSettlementSystem.ReservedSlots(mother)==1,"A county expedition reserves the last place.");
        int destination=party.DestinationTile;
        var history=new List<int>();
        int arrival=0;
        for(int month=2;month<=200;month++)
        {
            world.Month=month;
            PioneerSettlementSystem.Month(world);
            ProvinceSettlementSystem.MonthTick(world);
            int used=ProvinceSettlementSystem.SlotsUsed(mother);
            var owner=world.CityAt(destination);
            var seat=RuralSettlementSystem.At(destination%world.Width,destination/world.Width);
            if(owner!=mother)
            {
                Check(owner!=null && owner.Realm==mother.Realm && seat==null && used==4 &&
                    ProvinceSettlementSystem.ProtectionMonths(owner)==120,
                    "Transfer frees exactly the fifth slot, leaving one capital on the same site.");
                Check(Math.Abs(owner.Population+mother.Population-startingPopulation)<.05,
                    "Promotion neither creates nor loses members of the founding cohort.");
                break;
            }
            Check(used==5,"A booking remains occupied throughout development.");
            if(seat==null){Check(world.Pioneers.Count==1,"The expedition cannot silently disappear.");continue;}
            if(arrival==0)arrival=month;
            int stage=(int)ProvinceSettlementSystem.StageOf(seat);
            if(history.Count==0 || history.Last()!=stage)
            {
                Console.WriteLine($"Month {month}, age {month-arrival}, {ProvinceSettlementSystem.StageName(seat)}, " +
                    $"population {OverlandEconomyDirector.GetSuburbanPopulation(world,seat,mother)}, {used}/5");
                history.Add(stage);
            }
            Check(month!=arrival || stage==0,"An expedition must first build a colony.");
        }
        Check(history.SequenceEqual(new[]{0,1,2,3,4}) && world.CityAt(destination)!=mother,
            "The calendar alone can take a colony through every intermediate stage and seat it as a capital.");
        CheckProvinceOwners(world);
        Console.WriteLine($"PASS capital calendar, month {world.Month}, {checks} checks.");
    }

    public static void VillageIndependenceAndSuffixChecks()
    {
        checks=0;
        GameData.Folder=DataFolder();
        RuleData.Load();
        WorldLaws.Reset();
        var near=DistrictPlain(1,timber:0);
        var seat=near.Cities[0];
        var village=ProvinceSettlementSystem.FoundSubordinateInCapital(near,seat,near.Map.Index(21,16),out _,
            SubordinateSettlementStage.Town,manual:true);
        village.settled_migrants=42;
        var annexed=new List<string>();
        Check(SettlementGround.SyncSuburbanEvolution(near,seat,2,true,annexed,maxFoundPerCall:0)==1 &&
            annexed.Count==1 && seat.Population==12042, "Continuous suburbs absorb their neighboring town, people and trade.");
        var history=new List<string>();
        ProvinceSettlementSystem.ReadIncorporatedNames(seat,history);
        Check(history.SequenceEqual(annexed),"The old district keeps its name even when the town was off-screen.");
        near.Month=300;
        ProvinceSettlementSystem.MonthTick(near);
        Check(ProvinceSettlementSystem.SlotsUsed(seat)==0 &&
            ProvinceSettlementSystem.FoundSubordinateInCapital(near,seat,near.Map.Index(20,16),out _,manual:true)==null,
            "An incorporated neighborhood cannot be re-founded every year on a different cell of the same province.");
        var world=DistrictPlain(5);
        var capital=world.Cities[0];
        var realm=capital.Realm;
        var seats=new List<RuralSettlement>();
        for(int x=20;x<=28;x+=2) seats.Add(ProvinceSettlementSystem.FoundSubordinateInCapital(
            world,capital,world.Map.Index(x,16),out _,SubordinateSettlementStage.Village,manual:true));
        string NewName(string n,bool city=true,bool named=false,bool yurt=false,HashSet<string> used=null) =>
            SettlementNaming.PromoteNameForStage(new RuralSettlement{name=n,named_by_hand=named,yurt=yurt},capital,
                SubordinateSettlementStage.Town,city,used);
        Console.WriteLine($"Names {NewName("罗家村")}, {NewName("罗家村",false)}, {NewName("青石村")}, {NewName("西坪庄",named:true)}, {NewName("蓝山营",yurt:true)}, {NewName("Oakham",false)}, {NewName("Waldorf")}");
        Check(NewName("罗家村")=="罗城" && NewName("罗家村",false)=="罗家集" &&
            NewName("青石村")=="青石" && NewName("西坪庄",named:true)=="西坪庄" &&
            NewName("青石村",used:new HashSet<string>{"青石"})!="青石" &&
            NewName("蓝山营",yurt:true)=="蓝山斡耳朵" && NewName("Oakham",false)=="Oakton" &&
            NewName("Waldorf")=="Walstadt", "Cultural names retain their stems, avoid collisions and respect manual names.");
        var last=seats.Last();
        last.name="柳河村";
        last.name_stem=last.name_origin="";
        ProvinceSettlementSystem.SetStage(last,SubordinateSettlementStage.Town);
        Check(last.name==(LM.Language=="ch"?"柳河鎮":"柳河镇") && last.name_stem=="柳河","A terrain name keeps its root when the village becomes a town.");
        ProvinceSettlementSystem.SetStage(last,SubordinateSettlementStage.SmallCity);
        last.style="japan"; last.style_by_hand=true;
        last.settled_migrants=81;
        int oldId=last.id;
        var stores=FlatHarvestResources.Of(world.Map);
        var depot=stores.CityStock(OverlandEconomyDirector.StockIdForSite(-last.id,true));
        depot.Gold=37; depot.Grain=109; depot.Pelts=15; depot.Iron=23;
        int tile=world.Map.Index(last.x,last.y),pid=ProvinceSettlementSystem.ProvinceIdOf(world,last);
        int inMother=stores.CityStock(capital.Id).Gold;
        world.Month=200;
        WorldLaws.FixedSettlements.Enabled=true;
        ProvinceSettlementSystem.MonthTick(world);
        Check(world.Cities.Count==1 && ProvinceSettlementSystem.SlotsUsed(capital)==5,"Fixed layouts do not self-promote.");
        WorldLaws.FixedSettlements.Enabled=false;
        ProvinceSettlementSystem.SetStage(last,SubordinateSettlementStage.LargeCity);
        // Also put a prefecture in the middle of the chain. Even when very
        // prosperous, it must not cut the mother's land in two.
        ProvinceSettlementSystem.SetStage(seats[3],SubordinateSettlementStage.LargeCity);
        double population=capital.Population+last.settled_migrants;
        ProvinceSettlementSystem.MonthTick(world);
        var child=world.CityAt(tile);
        Check(world.Cities.Count==2 && child!=capital && child.Realm==realm && realm.Capital==capital &&
            child.Name=="柳河" && RuralSettlementSystem.ById(oldId)==null && ProvinceSettlementSystem.SlotsUsed(capital)==4,
            "A distant prefecture becomes its own capital under the same country, freeing exactly one place.");
        // City-state and tribe passes run *after* the county tick. A seat
        // created inside the realm must not be expelled on the same month.
        Check(child.IsMotherCountrySettlement && child.PioneerMotherRealmId<0 && !child.HasPioneerFrontier,
            "An elevated seat is domestic even for one-city regimes and never goes back to first-house construction.");
        CityStateService.EnforceOneCity();
        TribalFissionService.EnforceOneCity();
        Check(child.Realm==realm && realm.Cities.Contains(child),"The royal house expelled a new administrative seat.");
        child.Realm=new Realm{Id=realm.Id+100,World=world};
        Check(!child.IsMotherCountrySettlement,"A conqueror must not inherit the founding country's exemption.");
        child.Realm=realm;
        Check(ProvinceSettlementSystem.OwningAdminProvince(world,pid)==child &&
            world.CityAt(world.Map.Index(26,16))==capital && ProvinceSettlementSystem.SlotsUsed(child)==0,
            "A promotion transfers the whole province, leaves its mother connected, and starts a fresh jurisdiction.");
        var moved=stores.CityStock(child.Id);
        Check(depot.Gold==0 && depot.Grain==0 && moved.Gold==37 && moved.Grain==109 && moved.Pelts==15 && moved.Iron==23 &&
            stores.CityStock(capital.Id).Gold==inMother && child.GetOrCreate().map_style=="japan" &&
            child.GetOrCreate().plan_walls>0, "The original styles, walls and inventory travel with the seat.");
        Check(Math.Abs(capital.Population+child.Population-population)<.01 && child.Population>=650,"Promotion balances both ledgers immediately.");
        PopulationBridge.After(world);
        PopulationBridge.Before(world);
        PopulationBridge.After(world);
        Check(Math.Abs(capital.Population+child.Population-population)<.01,"A monthly census must not undo the transfer.");
        Check(!ProvinceSettlementSystem.MergeAdministrativeProvinces(world,child,capital,out _),"Ten-year protection prevents immediate reabsorption.");
        Check(world.Annals.Entries.Any(entry=>entry.A==child.Id && Annals.Format(world,entry).Contains("置城")),
            "A witnessed promotion is recorded in the annals.");
        CheckProvinceOwners(world);
        var bytes=EmpireSave.Encode(world);
        var reloaded=EmpireSave.Decode(bytes,world.Map);
        Check(bytes.SequenceEqual(EmpireSave.Encode(reloaded)),
            "A promoted capital, its protection and stock keys must round-trip byte-for-byte before advancing the simulation.");
        reloaded.Activate();
        var activated=EmpireSave.Encode(reloaded);
        Console.WriteLine($"Elevation round trip {bytes.Length}B inactive=True active={activated.SequenceEqual(bytes)} bytes={activated.Length}");
        child=reloaded.CityAt(tile);
        Check(child.IsMotherCountrySettlement && child.Realm==reloaded.Cities[0].Realm && child.PioneerMotherRealmId<0,
            "An active reload lost the founding realm or reclassified the district capital as a camp.");
        Console.WriteLine($"Reload child #{child.Id} {child.Name} protection={ProvinceSettlementSystem.ProtectionMonths(child)} mother={ProvinceSettlementSystem.SlotsUsed(reloaded.Cities[0])} extra={child.GetOrCreate(true)?.map_style} province={pid} game={world.Month} liveLists={RuralSettlementSystem.Save().Count}");
        Check(child.GetCityName()=="柳河" && ProvinceSettlementSystem.ProtectionMonths(child)==120 && !ProvinceSettlementSystem.MergeAdministrativeProvinces(reloaded,child,reloaded.Cities[0],out _),
            "Capital identity and protection survive a save and reload.");
        // Reunification is tested on a separate replay. Expansion below
        // starts again from the same promoted city, without altering a save.
        var mother=reloaded.Cities[0];
        var inventory=FlatHarvestResources.Of(reloaded.Map);
        var local=inventory.CityStock(child.Id);
        var home=inventory.CityStock(mother.Id);
        local.Grain=173;local.Wood=51;local.Fruit=32;local.Pelts=91;local.Meat=14;
        local.Fish=21;local.Stone=49;local.Gold=308;local.Iron=98;
        int woodBefore=home.Wood,grainBefore=home.Grain;
        PopulationBridge.Before(reloaded);
        PopulationBridge.After(reloaded);
        double total=mother.Population+child.Population;
        var fleet=inventory.FishingFleets[child.Id]=new FishingFleet();
        reloaded.Month+=119;
        Check(!ProvinceSettlementSystem.MergeAdministrativeProvinces(reloaded,child,mother,out _) &&
            local.Gold==308 && child.Alive,"The grace period cannot expire a month early.");
        reloaded.Month++;
        Check(ProvinceSettlementSystem.MergeAdministrativeProvinces(reloaded,child,mother,out _) &&
            ProvinceSettlementSystem.SlotsUsed(mother)==5,"A former seat counts as one community after its full grace period.");
        var remained=RuralSettlementSystem.At(tile%reloaded.Map.Width,tile/reloaded.Map.Width);
        var villageDepot=inventory.CityStock(OverlandEconomyDirector.StockIdForSite(-remained.id,true));
        Check(villageDepot.Grain==173 && villageDepot.Wood==51 && villageDepot.Fruit==32 && villageDepot.Pelts==91 &&
            villageDepot.Meat==14 && villageDepot.Fish==21 && villageDepot.Stone==49 && villageDepot.Gold==308 &&
            villageDepot.Iron==98 && local.Grain==0 && local.Wood==0 && local.Gold==0 && home.Wood==woodBefore &&
            home.Grain==grainBefore,"Demotion moves the actual nine stocks to the same site without a new endowment.");
        Check(remained.fishing_boat==fleet && !inventory.FishingFleets.ContainsKey(child.Id) &&
            remained.style=="japan" && remained.style_by_hand && remained.walled,"A demoted town keeps its boat, style and fortifications.");
        PopulationBridge.After(reloaded);
        PopulationBridge.Before(reloaded);
        PopulationBridge.After(reloaded);
        Check(Math.Abs(mother.Population-total)<.02 && CityPopulationSystem.GetTotal(child)==0 &&
            reloaded.People.All(person=>person.City!=child),"A merger moves the census exactly once, including named residents.");
        CheckProvinceOwners(reloaded);
        reloaded=EmpireSave.Decode(bytes,world.Map);
        reloaded.Activate();
        child=reloaded.CityAt(tile);
        // The new seat must also open a real route on the calendar while
        // still under reunification protection. No camera or manual order.
        var cargo=FlatHarvestResources.Of(reloaded.Map);
        FlatHarvestResources.StoreCargo(reloaded.Map,child.Realm.Id,child.Id,
            new TownCargo{Wood=6,Grain=120});
        int stockBefore=cargo.CityStock(child.Id).Wood;
        double headBefore=child.Population;
        reloaded.Month++;
        ProvinceSettlementSystem.MonthTick(reloaded);
        var firstParty=reloaded.Pioneers.SingleOrDefault(p=>p.SourceCityId==child.Id);
        byte[] onRoad=EmpireSave.Encode(reloaded);
        Check(EmpireSave.Encode(EmpireSave.Decode(onRoad,reloaded.Map)).SequenceEqual(onRoad),
            "An in-flight founding party and its reserved slot round-trip without any apparent motion.");
        Console.WriteLine($"Daughter capital pop={headBefore}, holdings={CityExpansionPatch.ProvinceCount(child)}, parties={reloaded.Pioneers.Count}");
        Check(firstParty!=null && ProvinceSettlementSystem.SlotsUsed(child)==1 &&
            reloaded.CityAt(firstParty.DestinationTile)==child && reloaded.Map.NaturalProvinces.ProvinceAt(firstParty.DestinationTile)!=pid &&
            RuralSettlementSystem.At(firstParty.DestinationTile%reloaded.Map.Width,firstParty.DestinationTile/reloaded.Map.Width)==null,
            "A new capital can reserve a neighboring county before its first autonomous expedition settles.");
        Check(cargo.CityStock(child.Id).Wood==stockBefore-PioneerSettlementSystem.FoundingTimber &&
            Math.Abs(child.Population+firstParty.Population-headBefore)<.02,"Independent expeditions pay their own bills once.");
        int plots=CityExpansionPatch.ProvinceCount(child);
        ProvinceSettlementSystem.MonthTick(reloaded);
        Check(CityExpansionPatch.ProvinceCount(child)==plots && ProvinceSettlementSystem.SlotsUsed(child)==1,
            "The monthly growth fold and settlement pass never claim twice.");
        for(int month=0;month<12 && reloaded.Pioneers.Any(p=>p.SourceCityId==child.Id);month++)
        {reloaded.Month++;PioneerSettlementSystem.Month(reloaded);}
        int arrival=firstParty.DestinationTile;
        var landing=RuralSettlementSystem.At(arrival%reloaded.Map.Width,arrival/reloaded.Map.Width);
        Check(landing!=null && ProvinceSettlementSystem.StageOf(landing)==SubordinateSettlementStage.Hamlet &&
            RuralSettlementSystem.CityOf(landing)==child && child.Realm==reloaded.Cities[0].Realm &&
            ProvinceSettlementSystem.SlotsUsed(child)==1 && Math.Abs(child.Population+landing.settled_migrants-headBefore)<.02,
            "The first expedition of the new capital takes root in its own province, still in its original realm.");
        CheckProvinceOwners(reloaded);
        reloaded=EmpireSave.Decode(bytes,world.Map);
        reloaded.Activate();
        child=reloaded.CityAt(tile);
        Check(GodOps.ClaimTileByGod(reloaded,child,world.Map.Index(30,16),out _) &&
            ProvinceSettlementSystem.FoundSubordinateInCapital(reloaded,child,world.Map.Index(30,16),out _,manual:true)!=null,
            "The promoted seat can establish a dependent colony of its own.");
        Check(GodOps.ClaimTileByGod(reloaded,reloaded.Cities[0],world.Map.Index(16,16),out _) &&
            ProvinceSettlementSystem.FoundSubordinateInCapital(reloaded,reloaded.Cities[0],world.Map.Index(16,16),out _,manual:true)!=null,
            "The original seat can use the released slot.");
        CheckProvinceOwners(reloaded);
        Console.WriteLine($"Village elevation and suffixes {checks} passed.");
    }
}
