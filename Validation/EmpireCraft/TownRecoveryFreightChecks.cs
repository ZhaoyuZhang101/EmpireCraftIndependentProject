using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    static void CheckRecoveryFreight()
    {
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        var map=RoadMap("Paid reconstruction");
        var world=new EmpireWorld(map,901); world.Activate();
        var realm=RoadRealm(world,31,15,"衡水");
        var town=realm.Capital;
        var donor=WorldOps.FoundCity(world,map.Index(41,15),realm,"临溪");
        for(int x=32;x<=36;x++) WorldOps.ClaimTile(world,town,map.Index(x,15));
        for(int x=40;x>=37;x--) WorldOps.ClaimTile(world,donor,map.Index(x,15));
        town.Population=donor.Population=200;
        RoadFrames(new EmpireRunner(world,0),0,96);
        var key=(town.Key,donor.Key);
        var data=FlatHarvestResources.Of(map);
        var dest=data.CityStock(town.Id);
        var origin=data.CityStock(donor.Id);
        void Supply(City city,TownCargo c)=>FlatHarvestResources.StoreCargo(map,realm.Id,city.Id,c);
        var jobs=new List<OverlandDispatch>();
        var scheduler=new FreightService();
        OverlandDispatch Book()
        {
            jobs.Clear();
            scheduler.Poll(world,1,jobs);
            return jobs.SingleOrDefault();
        }
        void Damage(City city,int level)
        {
            TownWallDefense.Sync(city,city.Id,city.Tile,2,0,1);
            var post=city.GetOrCreate().town_wall_posts[city.Tile];
            post.damage=(ulong)level<<4;
            TownWallDefense.RecordLoss(post,2);
        }
        double Work(double seconds,int crew)=>TownWallDefense.AdvanceRecovery(town,town.Id,town.Tile,seconds,crew,false);
        TownReconstruction Ledger()=>TownWallDefense.RecoveryAt(town,town.Id,town.Tile);
        town.PioneerTimberReserve=8;
        donor.PioneerTimberReserve=7;
        Supply(town,new TownCargo{Wood=8});
        Supply(donor,new TownCargo{Wood=25,Stone=19,Fruit=21,Fish=7});
        Damage(town,3);
        Check(Work(3,2)==0 && !Ledger().Funded,"no relief may be spent before its arrival");
        Check(Book()==null && origin.Wood==25,"a planned road has no relief carts");
        RoadBuildingSystem.ConnectByPower(town,donor,out int built);
        Check(built==1,"paid recovery road");
        var trip=Book();
        Check(trip!=null && trip.Kind==OverlandDispatchKind.ReconstructionAid && trip.IsFreight && trip.FromCityId==donor.Id &&
            trip.ToCityId==town.Id && trip.Payload.TotalUnits==18 && trip.Payload.Stone>=2 &&
            trip.Payload.Wood>=6 && trip.Payload.Fish+trip.Payload.Fruit>=2 &&
            trip.MapCaption().Contains("重建") && trip.Manifest().Contains(donor.Name),
            "pack one complete working stage before filling the relief wagon");
        RecoverySupply Needs()=>OverlandEconomyDirector.SurveyRepairs(town);
        void Tick(double fraction)=>OverlandEconomyDirector.TickDispatch(world,trip,(float)fraction*trip.TravelDurationSeconds,1);
        void SaveLeg()
        {
            var bytes=EmpireSave.Encode(world,12);
            var copy=EmpireSave.Decode(bytes,map);
            var d=copy.OverlandDispatches.Single();
            Check(bytes.SequenceEqual(EmpireSave.Encode(copy,12)) && d.Id==trip.Id && d.Phase==trip.Phase &&
                d.Manifest()==trip.Manifest() && d.IsFreight && d.Payload.TotalUnits==trip.Payload.TotalUnits,
                "relief uses the existing v12 record and restores the precise travel leg");
        }
        Check(origin.Wood==13 && origin.Stone==15 && origin.Fish==5 && dest.Wood==8 &&
            data.Camp.Wood==33 && data.RealmStock(realm.Id).Wood==33,
            "spare stores only, excluding the first-house timber and household reserve");
        var waiting=Needs();
        Check(waiting.ArrivingTimber==12 && waiting.ArrivingStone==4 && waiting.ArrivingFood==2 &&
            waiting.Deliveries==1 && waiting.NeedTimber==24 && waiting.NeedStone==5 && waiting.NeedFood==7 &&
            Work(2,3)==0 && Ledger().Labour==0,"in-transit goods reduce requests, never cover a live invoice");
        Check(Book()==null && OverlandEconomyDirector.TryCreateDemandDispatch(world,
            donor.Id,false,donor.Name,donor.Id,realm.Name,"Huaxia",
            town.Id,false,town.Name,town.Id,realm.Name,"Huaxia",15)==null,
            "crossing a survey in reverse cannot reserve a second load");
        SaveLeg();
        bool rejected=false;
        trip.ToStockCityId=donor.Id;
        try{EmpireSave.Decode(EmpireSave.Encode(world,12),map);}
        catch(System.IO.InvalidDataException){rejected=true;}
        finally{trip.ToStockCityId=town.Id;}
        Check(rejected,"an edited manifest cannot redirect relief into an unrelated warehouse");
        Tick(.7); SaveLeg();
        var link=RoadBuildingSystem.Get(key);
        int grade=link.grade;
        link.grade=0;
        Tick(1);
        OverlandEconomyDirector.AbortForSiegeBlockade(world,trip);
        Check(trip.IsFinished && world.OverlandDispatches.Count==0 && origin.Wood==25 && origin.Stone==19 &&
            origin.Fish==7 && dest.Wood==8 && Needs().Deliveries==0 && Needs().NeedTimber==36,
            "lost route refunds the same cart only once");
        link.grade=grade;
        trip=Book();
        Check(trip?.Kind==OverlandDispatchKind.ReconstructionAid,"restored road can be used again");
        Tick(.99); SaveLeg();
        Check(trip.Stop==FreightStop.Unloading && Work(.1,3)==0,"cargo is not usable during unloading");
        Tick(.02);
        Check(trip.Returning && trip.Payload.IsEmpty && dest.Wood==20 && dest.Stone==4 && dest.Fish==2 &&
            Needs().Deliveries==0 && Needs().NeedTimber==24 && Ledger().Labour==0,
            "one-way aid arrives before work; it cannot purchase away the neighbouring relief");
        SaveLeg();
        Tick(2); Tick(2);
        Check(trip.IsFinished && dest.Wood==20 && data.Camp.Wood==33 && Work(1,2)==1 &&
            Ledger().Labour==2 && Ledger().SpentWood==6 && dest.Wood==14 && dest.Stone==2 && dest.Fish==0 &&
            data.Camp.Wood==27 && data.Camp.Fish==5 && Needs().NeedTimber==24,
            "only the first paid shift consumes the delivered stock and accepted fish rations");
        Supply(donor,new TownCargo{Wood=48,Stone=48,Grain=48});
        int loads=0;
        while(Needs().Short && ++loads<=5)
        {
            var before=Needs();
            trip=Book();
            Check(trip?.Kind==OverlandDispatchKind.ReconstructionAid && trip.Payload.Wood<=before.NeedTimber &&
                trip.Payload.Stone<=before.NeedStone && trip.Payload.Grain<=before.NeedFood,
                "a second shipment is capped to the still-uncovered recovery bill");
            Tick(2); Tick(2);
        }
        Check(loads==2 && !Needs().Short && Ledger().FireContained &&
            dest.Wood==38 && dest.Stone==7 && dest.Grain==7,"exact final delivery and no surplus relief");
        // A buyer booked before the damage cannot carry away the materials
        // that just arrived. The traveller should return with an empty cart.
        var buyer=new OverlandDispatch { Kind=OverlandDispatchKind.CityProcurement,
            FromCityId=donor.Id,FromSiteKey=donor.Id,FromStockCityId=donor.Id,
            ToCityId=town.Id,ToSiteKey=town.Id,ToStockCityId=town.Id,
            DesiredBuyType=OverlandCargoType.Wood,DesiredBuyAmount=25,TravelDurationSeconds=20 };
        buyer.Id=world.TakeRecordId();
        world.RegisterDispatch(buyer);
        OverlandEconomyDirector.TickDispatch(world,buyer,25,1);
        Check(buyer.Returning && buyer.Payload.IsEmpty && dest.Wood==38,"protect paid local reconstruction reserves");
        OverlandEconomyDirector.TickDispatch(world,buyer,25,1);
        Check(buyer.IsFinished && world.OverlandDispatches.Count==0,"empty purchasing party returned to its own city");
        Check(Work(1000,3)>0 && Ledger()==null && dest.Wood==town.PioneerTimberReserve &&
            dest.Stone==0 && dest.Grain==0 && !Needs().Active,"all work paid, first-house reserve survives");
        // Reload an actual trip, including the campaign's road book and the
        // separately saved map. No external camera or new material injection.
        Damage(town,1);
        trip=Book(); Tick(.6);
        long id=trip.Id;
        var retired=trip;
        var retiredWorld=world;
        var saved=EmpireSave.Encode(world);
        map=FlatSave.Decode(FlatSave.Encode(map));
        FlatTerrainAnalysis.Build(map,default,false);
        world=EmpireSave.Decode(saved,map);
        world.Activate();
        town=world.Cities[town.Id]; donor=world.Cities[donor.Id]; realm=town.Realm;
        data=FlatHarvestResources.Of(map);
        dest=data.CityStock(town.Id);
        origin=data.CityStock(donor.Id);
        trip=world.OverlandDispatches.Single();
        Check(trip.Id==id && trip.Kind==OverlandDispatchKind.ReconstructionAid &&
            trip.Payload.TotalUnits==18 && Ledger()?.Outstanding==2 && Needs().Deliveries==1,
            "campaign load preserves freight and the separate recovery order");
        RoadFrames(new EmpireRunner(world,0),0,96);
        int wood=dest.Wood, retained=origin.Wood;
        OverlandEconomyDirector.TickDispatch(retiredWorld,retired,600,1);
        OverlandEconomyDirector.TickDispatch(world,retired,600,1);
        OverlandEconomyDirector.AbortForSiegeBlockade(world,retired);
        Check(retired.Progress<.7f && dest.Wood==wood && origin.Wood==retained &&
            world.OverlandDispatches.Single()==trip,"a detached pre-load actor cannot settle or refund another generation's waybill");
        Tick(2); Tick(2);
        Check(trip.IsFinished && world.OverlandDispatches.Count==0 && !Needs().Short && Work(1000,3)>0 &&
            Ledger()==null,"restored cart completes once after the road survey republishes");
        CheckVillageRelief();
        CheckSharedRepairPriority();
        CheckFoundingStock();
        CheckReliefRelay();
    }

    static void CheckReliefRelay()
    {
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        var map=RoadMap("Three markets");
        var world=new EmpireWorld(map,312); world.Activate();
        var realm=RoadRealm(world,26,15,"林场");
        var farm=realm.Capital;
        var hub=WorldOps.FoundCity(world,map.Index(36,15),realm,"渡口");
        var site=WorldOps.FoundCity(world,map.Index(46,15),realm,"海州");
        farm.Population=hub.Population=site.Population=200;
        for(int dx=1;dx<=5;dx++)
        {
            WorldOps.ClaimTile(world,farm,map.Index(26+dx,15));
            WorldOps.ClaimTile(world,hub,map.Index(36+dx,15));
            if(dx==5)break;
            WorldOps.ClaimTile(world,hub,map.Index(36-dx,15));
            WorldOps.ClaimTile(world,site,map.Index(46-dx,15));
        }
        RoadFrames(new EmpireRunner(world,0),0,96);
        var last=(hub.Key,site.Key);
        Check(RoadBuildingSystem.ConnectByPower(farm,site,out int made)==2 && made==2 &&
            RoadBuildingSystem.Get((farm.Key,site.Key))==null,"two paid roads, no direct road to the recipient");
        var store=FlatHarvestResources.Of(map);
        var shop=store.CityStock(farm.Id);
        var dock=store.CityStock(hub.Id);
        var crew=store.CityStock(site.Id);
        FlatHarvestResources.StoreCargo(map,realm.Id,farm.Id,new TownCargo{Wood=18,Stone=5,Fish=15});
        FlatHarvestResources.StoreCargo(map,realm.Id,hub.Id,new TownCargo{Wood=6,Stone=2,Grain=12});
        TownWallDefense.Sync(site,site.Id,site.Tile,1,0,1);
        var post=site.GetOrCreate().town_wall_posts[site.Tile];
        post.damage=1;
        TownWallDefense.RecordLoss(post,0);
        var scheduler=new FreightService();
        var jobs=new List<OverlandDispatch>();
        OverlandDispatch Poll()
        {
            jobs.Clear();
            scheduler.Poll(world,1,jobs);
            // A depleted stop may also send families to a neighbouring
            // town. Complete those tickets without charging a cargo invoice.
            foreach(var people in jobs.Where(s=>!s.IsFreight))
            {
                Step(people,2);
                Check(people.Kind==OverlandDispatchKind.PopulationMigration && people.IsFinished &&
                    people.Payload.IsEmpty && farm.Population+hub.Population+site.Population==600,
                    "an independent passenger group must never be charged as a second aid load");
            }
            Check(jobs.Count(s=>s.IsFreight)<=1,"a single repair order generated two simultaneous freight charges: "+
                string.Join(" // ",jobs.Select(s=>s.Manifest())));
            return jobs.SingleOrDefault(s=>s.IsFreight);
        }
        void Balance(string stage)
        {
            var inTransit=world.OverlandDispatches;
            Check(shop.Wood+dock.Wood+crew.Wood+inTransit.Sum(s=>s.Payload.Wood)==24 &&
                shop.Stone+dock.Stone+crew.Stone+inTransit.Sum(s=>s.Payload.Stone)==7 &&
                shop.Fish+shop.Grain+dock.Fish+dock.Grain+crew.Fish+crew.Grain+
                    inTransit.Sum(s=>s.Payload.Fish+s.Payload.Grain)==27 &&
                store.Camp.Wood==24 && store.Camp.Stone==7 && store.RealmStock(realm.Id).Wood==24 &&
                store.Camp.Fish+store.Camp.Grain==27,stage+" broke cargo conservation");
        }
        void Step(OverlandDispatch d,float f)=>OverlandEconomyDirector.TickDispatch(world,d,d.TravelDurationSeconds*f,1);
        double Work()=>TownWallDefense.AdvanceRecovery(site,site.Id,site.Tile,100,3,false);
        var d=Poll();
        Check(d?.Kind==OverlandDispatchKind.ReconstructionAid && d.FromCityId==farm.Id && d.ToCityId==hub.Id &&
            d.Payload.Wood==12 && d.Payload.Stone==3 && d.Payload.Fish==3 && d.Manifest().Contains(site.Name),
            $"no first leg between the distant supplier and hub: {d?.Manifest()}");
        Balance("first loading");
        Step(d,.95f);
        Check(Poll()==null && Work()==0 && post.recovery.Labour==0 && dock.Wood==6 && crew.Wood==0 &&
            OverlandEconomyDirector.SurveyRepairs(site).Deliveries==0,"an upstream cart is not a delivery to the final site");
        var bytes=EmpireSave.Encode(world,12);
        var ghost=EmpireSave.Decode(bytes,map).OverlandDispatches.Single();
        Step(ghost,1); OverlandEconomyDirector.AbortForSiegeBlockade(world,ghost);
        Balance("first unloading");
        Step(d,.1f);
        Check(d.Returning && d.Payload.IsEmpty && dock.Wood==18 && dock.Stone==5 && dock.Fish==3 &&
            Work()==0 && crew.Wood==0,"a real paid stop at the intermediate warehouse");
        Step(d,2);
        var onward=Poll();
        Check(onward?.Kind==OverlandDispatchKind.ReconstructionAid && onward.FromCityId==hub.Id && onward.ToCityId==site.Id &&
            onward.Id!=d.Id && onward.Payload.TotalUnits==18 && dock.Wood==6 && dock.Stone==2 && dock.Fish+dock.Grain==12 &&
            OverlandEconomyDirector.SurveyRepairs(site).Deliveries==1 && Work()==0,"new paid waybill from the intermediate warehouse");
        Balance("second loading");
        var road=RoadBuildingSystem.Get(last);
        int grade=road.grade;
        road.grade=0; Step(onward,2);
        Check(onward.IsFinished && dock.Wood==18 && crew.Wood==0 && shop.Wood==6,
            "a cut second road refunds the intermediate depot, never the distant supplier");
        Balance("return to hub");
        road.grade=grade;
        onward=Poll();
        Check(onward?.FromCityId==hub.Id && onward.ToCityId==site.Id && onward.Payload.TotalUnits==18,
            "the reopened link reuses the hub cargo");
        Step(onward,2); Step(onward,2);
        Balance("second unloading");
        Check(Work()>0 && post.recovery==null && crew.Wood==0 && crew.Stone==0 && crew.Fish+crew.Grain==0 &&
            store.Camp.Wood==12 && store.Camp.Stone==4 && store.Camp.Grain+store.Camp.Fish==24 &&
            world.OverlandDispatches.Count==0,"one three-city repair bill and two surviving household reserves");
        Check(EeCityWorks.TrySpend(hub,6,12,2,0),"empty the intermediate warehouse through a normal civic bill");
        FlatHarvestResources.StoreCargo(map,realm.Id,farm.Id,new TownCargo{Wood=18,Stone=5,Grain=15});
        post.damage=1;
        TownWallDefense.RecordLoss(post,0);
        road.grade=0;
        var canceled=Poll();
        Check(canceled?.Kind!=OverlandDispatchKind.ReconstructionAid && crew.Wood==0 &&
            OverlandEconomyDirector.SurveyRepairs(site).Short,"a closed final link cannot promise an upstream relief service");
        if(canceled!=null)OverlandEconomyDirector.AbortForSiegeBlockade(world,canceled);
        road.grade=grade;
        Balance("empty transfer depot");
        int upstream=0,downstream=0;
        for(int i=0;i<10 && OverlandEconomyDirector.SurveyRepairs(site).Short;i++)
        {
            d=Poll();
            Check(d?.Kind==OverlandDispatchKind.ReconstructionAid && d.Payload.TotalUnits is >0 and <=18 &&
                (d.FromCityId==farm.Id && d.ToCityId==hub.Id || d.FromCityId==hub.Id && d.ToCityId==site.Id),
                $"unpaid or missing consignment on cycle {i}, {d?.Manifest()}");
            if(d.FromCityId==farm.Id)upstream++;else downstream++;
            Balance("depot top-up loading");
            Step(d,2);Step(d,2);
            Balance("depot top-up unloading");
        }
        Check(upstream>=3 && downstream>=1 && dock.Wood==6 && dock.Stone==2 && dock.Grain+dock.Fish==12 &&
            Work()>0 && post.recovery==null && store.Camp.Wood==12 && store.Camp.Stone==4 &&
            store.Camp.Grain+store.Camp.Fish==24,"the depot keeps a household buffer and forwards only the uncovered repair cost");
        Console.WriteLine($"Recovery relay: one interrupted transfer, depleted hub {upstream}+{downstream} legs, final invoice 12/3/3.");
    }

    static void CheckFoundingStock()
    {
        // A new town need not have erected its first wall yet. When the
        // builders reserve timber, a previously ordered purchase must be
        // re-priced at the till and a new village cart must see the same hold.
        var w=CommerceFixture(CountryTrade.Grain,out var rural);
        var town=w.Cities[0];
        var stock=FlatHarvestResources.Of(w.Map);
        int id=OverlandEconomyDirector.StockIdForSite(-rural.id,true);
        var city=stock.CityStock(town.Id);
        var field=stock.CityStock(id);
        void Store(int at,TownCargo cargo)=>FlatHarvestResources.StoreCargo(w.Map,town.Realm.Id,at,cargo);
        void Step(OverlandDispatch d)=>OverlandEconomyDirector.TickDispatch(w,d,60,1);
        Store(town.Id,new TownCargo{Wood=16});
        Store(id,new TownCargo{Grain=84});
        var trip=VillageCart(w,rural);
        Check(trip?.DesiredBuyType==OverlandCargoType.Wood && trip.Payload.Grain==18,
            "the village asks to collect unreserved wood");
        town.PioneerTimberReserve=16;
        Step(trip);Step(trip);
        Check(trip.IsFinished && field.Wood==0 && city.Wood==16 && city.Grain==18,
            "an order signed before the next cottage was staked cannot buy the earmarked timber");
        trip=VillageCart(w,rural);
        Check(trip?.DesiredBuyType==OverlandCargoType.None && trip.Payload.Grain>0,
            "a village can deliver produce without buying its parent's building stock");
        Step(trip);Step(trip);
        Store(town.Id,new TownCargo{Wood=4});
        trip=VillageCart(w,rural);
        Check(trip?.DesiredBuyType==OverlandCargoType.Wood,"surplus remains available for village buyers");
        Step(trip);Step(trip);
        Check(field.Wood==4 && city.Wood==16 && stock.Camp.Wood==20 && city.Grain+field.Grain==84,
            "when stock is mixed only genuinely free timber is exported to the village");

        var map=RoadMap("Pioneer stock");
        w=new EmpireWorld(map,902); w.Activate();
        var realm=RoadRealm(w,31,15,"河岸");
        town=realm.Capital;
        var buyer=WorldOps.FoundCity(w,map.Index(41,15),realm,"松林");
        town.Population=buyer.Population=50;
        stock=FlatHarvestResources.Of(map);
        city=stock.CityStock(town.Id);
        field=stock.CityStock(buyer.Id);
        Store(town.Id,new TownCargo{Wood=19});
        OverlandDispatch Trade(City a,City b)=>OverlandEconomyDirector.TryCreateDemandDispatch(w,
            a.Id,false,a.Name,a.Id,realm.Name,"Huaxia",b.Id,false,b.Name,b.Id,realm.Name,"Huaxia",18);
        town.PioneerTimberReserve=16;
        trip=Trade(town,buyer);
        Check(trip?.Payload.Wood==3 && city.Wood==16,"send only the free part of a pioneer wagon");
        Step(trip);Step(trip);
        Check(field.Wood==3 && Trade(buyer,town)==null && city.Wood==16 &&
            !OverlandEconomyDirector.SurveyRepairs(town).Active,"no ghost invoice or procurement against a pioneer-only hold");
        town.PioneerTimberReserve=0;
        trip=Trade(buyer,town);
        Check(trip?.Payload.Wood>0 && trip.FromCityId==town.Id,"completing the reserve makes timber tradable again");
        Step(trip);Step(trip);
        Check(city.Wood+field.Wood==19 && stock.Camp.Wood==19,"pioneer reserve is a hold and never a second debit");
    }

    static void CheckVillageRelief()
    {
        var world=CommerceFixture(CountryTrade.Grain,out var rural);
        var map=world.Map;
        var home=world.Cities[0];
        var stocks=FlatHarvestResources.Of(map);
        int key=OverlandEconomyDirector.StockIdForSite(-rural.id,true);
        FlatHarvestResources.StoreCargo(map,home.Realm.Id,key,new TownCargo{Wood=20,Stone=7,Fish=22});
        var village=stocks.CityStock(key);
        var town=stocks.CityStock(home.Id);
        TownWallDefense.Sync(home,home.Id,home.Tile,1,0,1);
        var post=home.GetOrCreate().town_wall_posts[home.Tile];
        post.damage=1;
        TownWallDefense.RecordLoss(post,0);
        var service=new FreightService();
        var jobs=new List<OverlandDispatch>();
        OverlandDispatch Next(){jobs.Clear();service.Poll(world,1,jobs);return jobs.SingleOrDefault();}
        void Tick(OverlandDispatch d)=>OverlandEconomyDirector.TickDispatch(world,d,300,1);
        var route=Enumerable.Range(18,5).Select(x=>map.Index(x,16)).ToArray();
        var build=RoadConstructionProject.Create(1,map,home.Id,-rural.id,home.Name,rural.name,home.Realm.Name,"Huaxia",route);
        build.Tick(map,2);
        var survey=new List<int> { -1 };
        Check(service.TraceLane(world,rural,home,survey)==0 && survey.Count==0,
            "no detached camera route to a partially built village lane");
        Check(Next()==null && village.Wood==20,"no rural relief before the lane is finished");
        build.Tick(map,30);
        Check(service.TraceLane(world,rural,home,survey)==route.Length-1 && route.Reverse().SequenceEqual(survey),
            "the remote follower sees the same stamped path, ordered from village to city");
        var trip=Next();
        Check(trip?.Kind==OverlandDispatchKind.ReconstructionAid && trip.FromSiteKey==-rural.id &&
            village.Wood==8 && village.Stone==4 && village.Fish==19 && trip.Payload.TotalUnits==18 &&
            town.Wood==0 && Next()==null,"village loads spare resources exactly once at its own depot");
        map.Buildings[route[2]]=Structure.None;
        Check(service.TraceLane(world,rural,home,survey)==0 && survey.Count==0,
            "a cut road clears the previous camera path, never interpolating over the closed crossing");
        Tick(trip);Tick(trip);
        Check(trip.IsFinished && village.Wood==20 && village.Stone==7 && village.Fish==22 && town.Wood==0,
            "an interrupted lane puts the manifest back in rural stock exactly once");
        map.Buildings[route[2]]=Structure.Road;
        trip=Next(); Tick(trip);Tick(trip);
        Check(town.Wood==12 && town.Stone==3 && town.Fish==3 &&
            !EeCityWorks.TrySpend(home,1,0,0,0) && !EeCityWorks.TrySpend(home,0,1,0,0) &&
            !EeCityWorks.TrySpend(home,0,0,1,0) && town.Wood==12 && town.Stone==3 && town.Fish==3,
            "ordinary construction cannot spend the delivery between unloading and the first civic shift");
        Check(town.Wood==12 && town.Stone==3 && town.Fish==3 &&
            TownWallDefense.AdvanceRecovery(home,home.Id,home.Tile,100,3,false)>0 &&
            post.recovery==null && stocks.Camp.Wood==8 && stocks.Camp.Fish==19,
            "rural reserves supply the parent's labour and paid building materials");
    }

    static void CheckSharedRepairPriority()
    {
        var w=CommerceFixture(CountryTrade.Grain,out var rural);
        var home=w.Cities[0];
        var map=w.Map;
        int satellite=-rural.id,tile=map.Index(rural.x,rural.y);
        var stores=FlatHarvestResources.Of(map);
        var local=stores.CityStock(home.Id);
        void Store(int wood,int stone,int grain,int fish=0)=>FlatHarvestResources.StoreCargo(map,home.Realm.Id,home.Id,
            new TownCargo{Wood=wood,Stone=stone,Grain=grain,Fish=fish});
        void Damage(int id,int at,ulong damage)
        {
            TownWallDefense.Sync(home,id,at,1,0,1);
            var post=home.GetOrCreate().town_wall_posts[at];
            post.damage=damage;
            TownWallDefense.RecordLoss(post,0);
            if(damage>3)TownWallDefense.RecordLoss(post,1);
        }
        Damage(home.Id,home.Tile,1);
        Damage(satellite,tile,3);
        double Shift(bool village,double time)=>TownWallDefense.AdvanceRecovery(home,
            village?satellite:home.Id,village?tile:home.Tile,time,3,false);
        Store(6,2,0,2);
        Check(Shift(false,1)==0 && local.Wood==6 && local.Fish==2 && Shift(true,1)==1 &&
            local.Wood==0 && local.Fish==0 && TownWallDefense.RecoveryAt(home,satellite,tile).Labour==3,
            "the more severely damaged settlement gets the first material pack, regardless of camera order");
        Store(43,10,10);
        Check(EeCityWorks.TrySpend(home,1,0,0,0) && local.Wood==42 && !EeCityWorks.TrySpend(home,0,1,0,0) &&
            !EeCityWorks.TrySpend(home,1,0,0,0) && !EeCityWorks.TrySpend(home,0,0,1,0),
            "an unfunded civic invoice protects only its unpaid part and permits real surplus");
        Check(Shift(false,500)>0 && Shift(true,500)>0 && !OverlandEconomyDirector.SurveyRepairs(home).Active &&
            local.Wood==0 && local.Stone==0 && local.Grain==0 && stores.Camp.Wood==0,
            "repair priority releases all commitments after completion");
        var route=Enumerable.Range(18,5).Select(x=>map.Index(x,16)).ToArray();
        var lane=RoadConstructionProject.Create(1,map,home.Id,satellite,home.Name,rural.name,home.Realm.Name,"Huaxia",route);
        lane.Tick(map,90);
        Damage(home.Id,home.Tile,15);
        Store(0,0,18);
        var list=new List<OverlandDispatch>();
        new FreightService().Poll(w,1,list);
        Check(list.Count==0 && local.Grain==18,"no pointless empty procurement trip to a depot with only emergency rations");
    }
}
