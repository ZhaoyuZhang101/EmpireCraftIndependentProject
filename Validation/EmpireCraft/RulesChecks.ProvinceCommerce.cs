using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void ProvinceCommerce()
    {
        checks=0;
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        foreach (CountryTrade trade in new[]{CountryTrade.Grain, CountryTrade.Forest, CountryTrade.Mine, CountryTrade.Pasture, CountryTrade.Fish})
        {
            var world=CommerceFixture(trade,out var village);
            Check(village.trade==(int)trade,$"The founding survey must select {trade} inside its own province before opening any UI. Actual {village.trade}.");
        }
        CountySites();
        CommerceFreight();
        CommerceTransfers();
        CommerceGates();
        CommerceMigrants();
        CommerceHarvest();
        CommerceOwnership();
        CommerceOpening();
        ProductiveLowlands();
        Console.WriteLine($"Province commerce passed ({checks} checks)");
    }

    static EmpireWorld CommerceFixture(CountryTrade trade, out RuralSettlement village)
    {
        var w=PioneerFixture(150,0,m=>{
            PartitionPlain(m);
            // The farm is surrounded by forests in the adjoining provinces.
            // The hamlet has four dry cells of its own.
            for(int i=0;i<m.Count;i++)
            {
                bool local=i%m.Width is 22 or 23 && i/m.Width is 16 or 17;
                m.Facts.Canopy[i]=!local || trade==CountryTrade.Forest ? .85f : 0;
                if(!local)continue;
                if(trade==CountryTrade.Pasture){m.Biomes[i]=Biome.Steppe; m.Fertility[i]=.13f;}
                if(trade==CountryTrade.Mine){m.Facts.Forms[i]=Landform.Mountains; m.Elevation[i]=1750;}
            }
            if(trade==CountryTrade.Fish) m.Water[m.Index(22,15)]=WaterKind.Lake;
        });
        var city=w.Cities[0];
        WorldOps.ClaimTile(w,city,w.Map.Index(20,16));
        WorldOps.ClaimTile(w,city,w.Map.Index(22,16));
        village=ProvinceSettlementSystem.FoundSubordinateInCapital(w,city,w.Map.Index(22,16),out _);
        Check(village!=null && RuralSettlementSystem.CityOf(village)==city,"The hamlet is inside the parent holding.");
        return w;
    }

    static void CommerceFreight()
    {
        var w=CommerceFixture(CountryTrade.Grain,out var village);
        var map=w.Map;
        var home=w.Cities[0];
        int id=OverlandEconomyDirector.StockIdForSite(-village.id,true);
        var stores=FlatHarvestResources.Of(map);
        var rural=stores.CityStock(id);
        Check(rural.Grain==0 && rural.Wood==0,"An empty parent cannot donate fictitious starter cargo.");
        FlatHarvestResources.StoreCargo(map,home.Realm.Id,id,new TownCargo{ Grain=44, Wood=32, Fish=32 });
        var freight=new FreightService();
        var attached=new List<OverlandDispatch>();
        freight.Poll(w,1,attached);
        Check(attached.Count==0,"An unrealized village road cannot dispatch freight.");
        var route=Enumerable.Range(18,5).Select(x=>map.Index(x,16)).ToArray();
        var build=RoadConstructionProject.Create(1,map,home.Id,-village.id,home.Name,village.name,home.Realm.Name,"Huaxia",route);
        build.Tick(map,2);
        freight.Poll(w,1,attached);
        Check(attached.Count==0,"An unfinished road cannot dispatch freight.");
        build.Tick(map,30);
        for(int i=0;i<4;i++)freight.Poll(w,1,attached);
        Check(build.Completed && attached.Count==1,"Exactly one real rural wagon should depart on a finished road without a camera.");
        var d=attached.Single();
        Check(d.FromSiteKey==-village.id && d.ToSiteKey==home.Id && d.Payload.TotalUnits<=18 && d.Payload.Grain==18,
            "A farm first delivers its own produce within wagon capacity.");
        Check(d.Manifest().Contains("农耕") && d.Manifest().Contains("谷物"),"The manifest names the rural trade and real cargo.");
        Check(d.DesiredBuyType==OverlandCargoType.None,"A full pantry does not request its own grain on return.");
        OverlandEconomyDirector.TickDispatch(w,d,100,1);
        Check(d.Returning && d.Payload.IsEmpty && stores.CityStock(home.Id).Grain==18,"A cart must not buy back its own outbound cargo.");
        OverlandEconomyDirector.TickDispatch(w,d,100,1);
        Check(d.IsFinished && rural.Grain==26,"Supply without a genuine return need is one way.");
        map.Buildings[route[2]]=Structure.None;
        attached.Clear();
        freight.Poll(w,1,attached);
        Check(attached.Count==0,"A break in the only road suspends new consignments.");
        map.Buildings[route[2]]=Structure.Road;
        map.Water[route[2]]=WaterKind.River;
        freight.Poll(w,1,attached);
        Check(attached.Count==0,"An unbridged river is not a road.");
        map.Buildings[route[2]]=Structure.Bridge;
        freight.Poll(w,1,attached);
        Check(attached.Count==1,"A real bridge reopens this road.");
        OverlandEconomyDirector.AbortForSiegeBlockade(w,attached.Single());
        Check(rural.Wood==32 && rural.Fish==32 && rural.Grain==26 && w.OverlandDispatches.Count==0,"Cancellation restores all three goods once.");
    }

    static OverlandDispatch VillageCart(EmpireWorld world,RuralSettlement s)
    {
        var home=world.Cities[0];
        return OverlandEconomyDirector.TryCreateDemandDispatch(world,-s.id,true,s.name,home.Id,home.Realm.Name,"Huaxia",
            home.Id,false,home.Name,home.Id,home.Realm.Name,"Huaxia",17);
    }

    static EmpireWorld ReloadCommerce(EmpireWorld source)
    {
        var core=EmpireSave.Encode(source);
        var data=FlatSave.Encode(source.Map);
        var map=FlatSave.Decode(data);
        if(map.Facts==null) FlatTerrainAnalysis.Build(map,default,false);
        var target=EmpireSave.Decode(core,map);
        Check(FlatSave.Encode(map).SequenceEqual(data) && EmpireSave.Encode(target).SequenceEqual(core),"Store and route files round trip before resuming.");
        target.Activate();
        return target;
    }

    static void CommerceTransfers()
    {
        foreach(var stage in new[]{SubordinateSettlementStage.Village,SubordinateSettlementStage.Town,SubordinateSettlementStage.LargeCity})
        {
            var w=CommerceFixture(CountryTrade.Forest,out var village);
            int key=village.id, id=OverlandEconomyDirector.StockIdForSite(-key,true);
            var map=w.Map;
            ProvinceSettlementSystem.SetStage(village,stage);
            map.Buildings[map.Index(21,16)]=map.Buildings[map.Index(23,16)]=Structure.Road;
            var profile=ProvincialEconomy.Describe(w,village);
            Check(profile.Primary==CountryTrade.Forest && profile.Transit && profile.Market==(stage>=SubordinateSettlementStage.Town) &&
                profile.Province==ProvinceSettlementSystem.ProvinceIdOf(w,village) && profile.SupplyLabel.Contains("木材"),
                "Markets and road services must overlay the existing forest livelihood.");
            FlatHarvestResources.StoreCargo(map,0,id,new TownCargo{Wood=26,Stone=22});
            FlatHarvestResources.StoreCargo(map,0,0,new TownCargo{Grain=34});
            var trip=VillageCart(w,village);
            Check(trip!=null && trip.Payload.Wood==13 && trip.Payload.Stone==5 && trip.Payload.TotalUnits==18 &&
                trip.Manifest().Contains("转运") && trip.Manifest().Contains("集市")==profile.Market,"Whole and mixed wagonloads are capped at 18.");
            Check(VillageCart(w,village)==null,"An active reservation cannot be duplicated.");
            void Balance()
            {
                var state=FlatHarvestResources.Of(w.Map);
                var origin=state.CityStock(id);
                var destination=state.CityStock(0);
                var cargo=trip.Payload;
                Check(origin.Wood+destination.Wood+cargo.Wood==26 && origin.Stone+destination.Stone+cargo.Stone==22 &&
                    origin.Grain+destination.Grain+cargo.Grain==34 && state.RealmStock(0).Wood==26 && state.Camp.Stone==22 && state.Camp.Grain==34,
                    "Village, capital, cargo, realm and global inventories must agree on both legs.");
            }
            Balance();
            OverlandEconomyDirector.TickDispatch(w,trip,5,1);
            void Reopen()
            {
                var obsolete=trip;
                var former=w;
                w=ReloadCommerce(w);
                trip=w.OverlandDispatches.Single();
                OverlandEconomyDirector.TickDispatch(former,obsolete,90,1);
                OverlandEconomyDirector.TickDispatch(w,obsolete,90,1);
                OverlandEconomyDirector.AbortForSiegeBlockade(w,obsolete);
                Check(obsolete.Progress==trip.Progress && !obsolete.IsFinished && w.OverlandDispatches.Single()==trip,
                    "Parked village receipt survived a world change and re-entered the delivery chain.");
                Balance();
            }
            Reopen();
            Check(trip.Manifest().Contains("采木") && RuralSettlementSystem.ById(key).trade==(int)CountryTrade.Forest,"The loaded route keeps its origin and trade.");
            Balance();
            OverlandEconomyDirector.TickDispatch(w,trip,20,1);
            Balance();
            Check(trip.Returning && trip.Payload.Grain>0 && trip.OutboundCargo.IsEmpty && FlatHarvestResources.Of(w.Map).CityStock(0).Wood==13,"Timber actually reached the capital.");
            Reopen();
            OverlandEconomyDirector.TickDispatch(w,trip,30,1);
            OverlandEconomyDirector.TickDispatch(w,trip,30,1);
            Balance();
            Check(trip.IsFinished && w.OverlandDispatches.Count==0,"A completed trip retires once.");
        }
    }

    static void CommerceGates()
    {
        var w=CommerceFixture(CountryTrade.Pasture,out var village);
        int id=OverlandEconomyDirector.StockIdForSite(-village.id,true);
        var stores=FlatHarvestResources.Of(w.Map);
        var home=w.Cities[0];
        FlatHarvestResources.StoreCargo(w.Map,0,id,new TownCargo{Meat=38,Pelts=12});
        FlatHarvestResources.StoreCargo(w.Map,0,0,new TownCargo{Wood=30});
        village.ruined_at=1;
        Check(VillageCart(w,village)==null,"Ruined settlements do not export.");
        village.ruined_at=-1;
        var cart=VillageCart(w,village);
        Check(cart.Payload.Meat>0 && cart.DesiredBuyType==OverlandCargoType.Wood,"Ranchers exchange real excess for timber.");
        OverlandEconomyDirector.TickDispatch(w,cart,20,1);
        Check(cart.Payload.Wood>0 && cart.Returning,"Timber left for the return journey.");
        OverlandEconomyDirector.AbsorbVillageIntoCity(w,home,village);
        Check(cart.IsFinished && w.OverlandDispatches.Count==0 && stores.CityStock(0).Wood==30 && stores.CityStock(0).Meat==38 &&
            stores.CityStock(0).Pelts==12 && stores.CityStock(id).Meat==0,"Annexation settles the cart before retiring its warehouse.");
        village.trade=(int)CountryTrade.Grain; village.trade_manual=true;
        int key=village.id;
        var next=ReloadCommerce(w);
        Check(ProvincialEconomy.Describe(next,RuralSettlementSystem.ById(key)).Primary==CountryTrade.Grain &&
            ProvincialEconomy.Describe(next,village).Primary==CountryTrade.None,"Manual farming is preserved. Stale village objects are refused.");
    }

    static void CommerceMigrants()
    {
        var w=CommerceFixture(CountryTrade.Grain,out var village);
        var home=w.Cities[0];
        home.Population=2400;
        int key=village.id;
        var trip=VillageCart(w,village);
        Check(trip?.Kind==OverlandDispatchKind.SuburbanMigration,"A dense parent can send genuine settlers.");
        int people=trip.MigrantsCount;
        OverlandEconomyDirector.TickDispatch(w,trip,30,1);
        Check(home.Population+OverlandEconomyDirector.GetSuburbanMigrantsOf(w,key)==2400,"Migrants are not also present in the mother city.");
        w=ReloadCommerce(w);
        Check(w.Cities[0].Population+OverlandEconomyDirector.GetSuburbanMigrantsOf(w,key)==2400 &&
            OverlandEconomyDirector.GetCitySuburbanOutMigrants(w,0)==people,"Settled residents must survive a save-load cycle.");
        var seat=RuralSettlementSystem.ById(key);
        RuralSettlementSystem.Absorb(w.CellAt(seat.x,seat.y).Zone);
        Check(w.Cities[0].Population==2400 && OverlandEconomyDirector.GetSuburbanMigrantsOf(w,key)==0 &&
            OverlandEconomyDirector.GetCitySuburbanOutMigrants(w,0)==0,"Reincorporation returns residents and closes the migration account.");
    }

    static void ProductiveLowlands()
    {
        var world=CommerceFixture(CountryTrade.Forest,out var village);
        var map=world.Map;
        int tile=map.Index(village.x,village.y);
        map.Facts.Forms[tile]=Landform.Floodplain;
        map.Fertility[tile]=.89f;
        map.Facts.FreshDistance[tile]=1;
        village.trade=-1;
        ProvincialEconomy.Assign(world,village);
        Check(village.trade==LivelihoodSystem.Farm,"A fertile irrigated floodplain can support a specialist farm despite high tree cover.");
        foreach(int t in map.NaturalProvinces.TilesOf(map.NaturalProvinces.ProvinceAt(tile)))
        {
            map.Facts.Forms[t]=Landform.Mountains;
            map.Facts.Canopy[t]=.04f;
            map.Fertility[t]=.26f;
            map.Biomes[t]=Biome.Steppe;
        }
        village.trade=-1;
        ProvincialEconomy.Assign(world,village);
        Check(village.trade==LivelihoodSystem.Pasture,"Rugged neighbouring slopes must not create a mine on a dry 100 m valley floor.");
    }

    static void CommerceOpening()
    {
        var map=RoadMap("First census");
        PartitionPlain(map);
        var w=new EmpireWorld(map,93);
        w.Activate();
        var city=RoadRealm(w,18,16,"平原").Capital;
        city.Population=700;
        WorldOps.ClaimTile(w,city,map.Index(20,16));
        FlatHarvestResources.StoreCargo(map,0,0,new TownCargo{Grain=22,Wood=12});
        var farm=ProvinceSettlementSystem.FoundSubordinateInCapital(w,city,map.Index(20,16),out _,SubordinateSettlementStage.Village);
        var stock=FlatHarvestResources.Of(map);
        var town=stock.CityStock(city.Id);
        int id=OverlandEconomyDirector.StockIdForSite(-farm.id,true);
        var rural=stock.CityStock(id);
        Check(town.Grain==12 && town.Wood==6 && rural.Grain==10 && rural.Wood==6 &&
            stock.Camp.Grain==22 && stock.RealmStock(0).Wood==12,"The parent funds the initial stock once, leaving household reserves.");
        Check(OverlandEconomyDirector.GetSuburbanPopulation(w,farm,city)==100 && city.Population==700,
            "Before the first census a village is a share of the existing cohort, not an empty shell or a population grant.");
        farm.trade=-1;
        int key=farm.id;
        var restored=ReloadCommerce(w);
        Check(RuralSettlementSystem.ById(key).trade==(int)CountryTrade.Grain && OverlandEconomyDirector.GetSuburbanMigrantsOf(restored,key)==0,
            "A previously unclassified village gets a stable livelihood without free residents.");
    }

    static void CommerceOwnership()
    {
        var w=CommerceFixture(CountryTrade.Grain,out var village);
        var m=w.Map;
        int id=OverlandEconomyDirector.StockIdForSite(-village.id,true);
        var stock=FlatHarvestResources.Of(m);
        var a=w.Cities[0];
        var b=WorldOps.FoundCity(w,m.Index(24,16),a.Realm,"东津");
        FlatHarvestResources.StoreCargo(m,a.Realm.Id,id,new TownCargo{Grain=40});
        Check(OverlandEconomyDirector.TryCreateDemandDispatch(w,-village.id,true,"村",a.Id,"国","Huaxia",
            b.Id,false,"城",b.Id,"国","Huaxia",14)==null,"A village cannot teleport goods to an unrelated neighbouring capital.");
        village.settled_migrants=24;
        var trip=VillageCart(w,village);
        Check(trip?.Payload.Grain>0 && stock.CityStock(id).Grain+trip.Payload.Grain==40,"Inventory is on the outgoing cart.");
        int province=m.NaturalProvinces.ProvinceAt(m.Index(village.x,village.y));
        Check(ProvinceSettlementSystem.ReassignProvince(w,province,b,out _),"The receiving town gets the adjacent holding.");
        OverlandEconomyDirector.TickDispatch(w,trip,40,1);
        Check(trip.IsFinished && stock.CityStock(id).Grain==40 && stock.CityStock(a.Id).Grain==0,
            "Redrawing a district cancels the obsolete route and returns the cargo before delivery.");
        Check(OverlandEconomyDirector.GetCitySuburbanOutMigrants(w,a.Id)==0 && OverlandEconomyDirector.GetCitySuburbanOutMigrants(w,b.Id)==24,
            "The landed households remain with their current provincial town.");
        var other=RoadRealm(w,40,16,"西岸");
        WorldOps.TransferCity(w,b,other);
        Check(stock.RealmStock(a.Realm.Id).Grain==0 && stock.RealmStock(other.Id).Grain==40 && stock.Camp.Grain==40,
            "The rural stock follows its owner, even when its seat has no central warehouse.");
        w=ReloadCommerce(w);
        Check(OverlandEconomyDirector.GetCitySuburbanOutMigrants(w,b.Id)==24 && FlatHarvestResources.Of(w.Map).CityStock(id).Grain==40,
            "Transferred households and stock survive the next load.");
    }

    static void CommerceHarvest()
    {
        var w=CommerceFixture(CountryTrade.Mine,out var s);
        int id=OverlandEconomyDirector.StockIdForSite(-s.id,true);
        var stores=FlatHarvestResources.Of(w.Map);
        // Simulate two loaded crews finishing at their surveyed source, one
        // inside the hamlet's own province and one in the neighbouring province.
        void Home(int source,int day)
        {
            stores.GatheringTrips[(int)CityWorkKind.Stone]=new GatheringTrip { Count=2, SourceTile=source, Fetched=true,
                Month=0, ReturnDay=day, Cargo=new TownCargo { Stone=18 } };
            CityGatheringSites.AdvanceWorld(w,day);
        }
        Home(w.Map.Index(20,16),1);
        Check(stores.CityStock(id).Stone==0 && stores.CityStock(0).Stone==18,"A neighbouring province must not draw on this mineral stock.");
        Home(w.Map.Index(22,16),2);
        Check(stores.CityStock(id).Stone>0 && stores.CityStock(id).Stone+stores.CityStock(0).Stone==36 &&
            stores.Camp.Stone==36 && stores.RealmStock(0).Stone==36,"The contracted portion of a real local load is accounted exactly once.");
    }
}
