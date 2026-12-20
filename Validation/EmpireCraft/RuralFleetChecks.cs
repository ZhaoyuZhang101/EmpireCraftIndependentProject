using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void VillageFishing()
    {
        checks=0;
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        CheckVillageFishing();
        Console.WriteLine($"Village fishing PASS ({checks} checks)");
    }

    static void CheckVillageFishing()
    {
        var world=PioneerFixture(5400,64,map=>
        {
            for(int i=0;i<16*map.Width;i++)
            {
                map.Water[i]=WaterKind.ShallowOcean;
                map.WaterLevel[i]=0;
                map.Elevation[i]=-40;
                map.Biomes[i]=Biome.Water;
            }
            FlatTerrainAnalysis.Build(map,default,false);
            var labels=new int[map.Count];
            for(int i=16*map.Width;i<labels.Length;i++)
                labels[i]=1+i%map.Width/2+(i/map.Width-16)/2*(map.Width/2);
            map.NaturalProvinces=NaturalProvinceMap.Restore(map,labels,labels.Max()+1);
        });
        var map=world.Map;
        var owner=world.Cities[0];
        for(int x=20;x<=28;x+=2)WorldOps.ClaimTile(world,owner,map.Index(x,16));
        var a=RuralSettlementSystem.Add(22,16,false,0,false);
        var b=RuralSettlementSystem.Add(26,16,false,0,false);
        a.trade=b.trade=LivelihoodSystem.Fish;
        var stocks=FlatHarvestResources.Of(map);
        var city=stocks.CityStock(owner.Id);
        var vault=stocks.RealmStock(owner.Realm.Id);
        void Step(int day,bool idle=false)=>CityGatheringSites.AdvanceFishing(owner,day,idle);
        Step(0);
        Step(1);
        Check(city.Wood==44 && CityGatheringSites.TryGetFishingBoat(owner,out _),
            "Only the home dock and its boat may spend city timber locally.");
        var lane=new FreightService();
        var sent=new List<OverlandDispatch>();
        void Poll()
        {
            sent.Clear();
            lane.Poll(world,1,sent);
        }
        Poll();
        Check(sent.Count==0,"Without a road, a remote fishing party may not draw the parent's wood.");
        // Reach B without paving A's doorstep. Its own catch requires its
        // own crew and a funded boat even when its neighbour has both.
        var route=new[]{owner.Tile}.Concat(Enumerable.Range(18,9).Select(x=>map.Index(x,17)))
            .Append(map.Index(26,16)).ToArray();
        var road=RoadConstructionProject.Create(1,map,owner.Id,-b.id,owner.Name,b.name,owner.Realm.Name,"Huaxia",route);
        road.Tick(map,180);
        owner.PioneerTimberReserve=city.Wood;
        Poll();
        Check(sent.Count==0 && city.Wood==44,"The launch order must respect the pioneers' hold.");
        owner.PioneerTimberReserve=0;
        Poll();
        Check(road.Completed && lane.RouteLength(world,a,owner)==0 && sent.Count==1 && sent[0].FromSiteKey==-b.id &&
            sent[0].Kind==OverlandDispatchKind.CityProcurement && sent[0].DesiredBuyType==OverlandCargoType.Wood,
            "The unserved village needs a real timber pickup, not a share of its neighbour's harvest.");
        var order=sent.Single();
        int key=OverlandEconomyDirector.StockIdForSite(-b.id,true);
        var local=stocks.CityStock(key);
        OverlandEconomyDirector.TickDispatch(world,order,200,1);
        Check(order.Returning && order.Payload.Wood==12 && local.Wood==0 && city.Wood==32 &&
            vault.Wood==44 && stocks.Camp.Wood==44,"Timber must stay on the road until it reaches the landing.");
        Step(2);
        Check(local.Wood==0 && vault.Wood==44,"An approaching cart cannot finance a launch.");
        OverlandEconomyDirector.TickDispatch(world,order,200,1);
        Check(order.IsFinished && local.Wood==12 && vault.Wood==44,"The local shipwright must receive the load once.");
        Poll();
        Check(sent.Count==0 && local.Wood==12,"A second poll must not sell the shipwright's timber before work starts.");
        Step(3);
        Check(local.Wood==8 && vault.Wood==40 && stocks.Camp.Wood==40,"The short slip consumes four real timber.");
        Step(3);
        Step(4,true);
        Check(local.Wood==8 && city.Wood==32,"A repeated call or blocked day cannot finish a fishing boat.");
        Step(5);
        Check(local.Wood==0 && vault.Wood==32 && stocks.Camp.Wood==32,"The skiff consumes eight timber once.");
        Step(8);
        var workers=new List<GatheringWorkerView>();
        GatheringWorkerView Boat()
        {
            CityGatheringSites.CollectWorkers(owner,-1,workers);
            return workers.Single(job=>job.Kind==CityWorkKind.Fish && job.Target==b.id);
        }
        Check(Boat().Cargo.Fish>0 && workers.Count(job=>job.Kind==CityWorkKind.Fish)==1 &&
            CityGatheringSites.TryGetFishingBoat(owner,out var parked) && parked.Phase==BoatPhase.Docked,
            "A docked port boat must not hide a working village crew.");
        Step(9);
        var caught=Boat();
        Check(caught.Phase==WorkPhase.Returning && caught.Cargo.Fish>0 && local.Fish==0 &&
            FlatTerrainAnalysis.AreaWater(FlatGeographicSurface.WaterAt(map,
                new FlatSeaPoint(caught.Longitude*180/Math.PI,caught.Latitude*180/Math.PI))),
            "An actual local boat must be on water with the harvest still aboard.");
        Check(workers.Count(job=>job.Kind==CityWorkKind.Fish)==2 && a.fishing_boat==null &&
            workers.Select(job=>job.Id).Distinct().Count()==workers.Count,
            "Only the funded port and village put their own distinct crew on the water.");
        var id=b.id;
        map.Day=9;
        world=ReloadCommerce(world);
        map=world.Map;
        owner=world.Cities[0];
        b=RuralSettlementSystem.ById(id);
        stocks=FlatHarvestResources.Of(map);
        local=stocks.CityStock(key);
        Check(Boat().Cargo.Fish==caught.Cargo.Fish && Boat().Id==caught.Id && local.Fish==0,
            "A returning boat survives an actual dual-file campaign round trip.");
        // A remote claim and a village roster refresh can occur many times
        // during a month. Neither can move this shore or relaunch its boat.
        int previousThread=FrameStamp.MainThread;
        try
        {
            FrameStamp.MainThread=Environment.CurrentManagedThreadId;
            void Refresh(bool region)
            {
                if(region)world.TerritoryRevision++;
                else RuralSettlementSystem.Touch();
                CityGatheringSites.CollectWorkers(owner,9,workers);
            }
            // Measure the two event sources independently, after the base
            // city's zone table for each series is warm.
            long bytes=0;
            foreach(bool region in new[]{true,false})
            {
                Refresh(region);
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<12;i++)Refresh(region);
                bytes+=GC.GetAllocatedBytesForCurrentThread()-start;
            }
            Check(bytes==0 && Boat().Longitude==caught.Longitude && Boat().Cargo.Fish==caught.Cargo.Fish,
                $"A remote revision rebuilt the local crew or moved its catch ({bytes} bytes).");
        }
        finally { FrameStamp.MainThread=previousThread; }
        int villageTile=map.Index(b.x,b.y);
        Check(!WorldOps.CanReleaseLand(world,owner,villageTile),
            "A working fishing village cannot lose its province without a new capital.");
        var neighbour=WorldOps.FoundCity(world,map.Index(26,18),owner.Realm,"邻港");
        var harbour=map.NaturalProvinces.ProvinceAt(villageTile);
        Check(ProvinceSettlementSystem.ReassignProvince(world,harbour,neighbour,out _),
            "The harbour must transfer to the neighbouring capital as a whole.");
        CityGatheringSites.CollectWorkers(owner,9,workers);
        Check(workers.All(job=>job.Kind!=CityWorkKind.Fish || job.Target!=id) && local.Fish==0,
            "The previous port kept directing a released village.");
        Check(ProvinceSettlementSystem.ReassignProvince(world,harbour,owner,out _),
            "Return the harbour with its boat and outstanding cargo.");
        Check(Boat().Cargo.Fish==caught.Cargo.Fish && local.Fish==0,"Reclaiming a landing duplicated or lost its load.");
        b.trade=LivelihoodSystem.Farm;
        RuralSettlementSystem.Touch();
        CityGatheringSites.CollectWorkers(owner,9,workers);
        Check(workers.All(job=>job.Kind!=CityWorkKind.Fish || job.Target!=id),"A farmer retained a visible fishing shift.");
        b.trade=LivelihoodSystem.Fish;
        RuralSettlementSystem.Touch();
        Check(Boat().Cargo.Fish==caught.Cargo.Fish,"Resuming fishing lost a saved load.");
        Step(11);
        Step(11);
        Check(local.Fish==caught.Cargo.Fish && stocks.Camp.Fish==stocks.RealmStock(owner.Realm.Id).Fish &&
            stocks.Camp.Fish==stocks.Cities.Values.Sum(st=>st.Fish),
            "Only landing credits the local store, exactly once across all three views.");
        for(int d=12;d<=29;d++)Step(d);
        Poll();
        Check(sent.Count(d=>d.FromSiteKey==-b.id && d.Payload.Fish>0)==1 &&
            local.Fish>=12 && stocks.Camp.Fish==stocks.Cities.Values.Sum(st=>st.Fish)+sent.Sum(d=>d.Payload.Fish),
            "A paid catch rides to market after the village keeps its household share.");
        var wagon=sent.Single(d=>d.FromSiteKey==-b.id);
        int fish=wagon.Payload.Fish;
        int received=stocks.CityStock(owner.Id).Fish;
        OverlandEconomyDirector.TickDispatch(world,wagon,200,1);
        OverlandEconomyDirector.TickDispatch(world,wagon,200,1);
        Check(wagon.IsFinished && stocks.CityStock(owner.Id).Fish==received+fish &&
            stocks.Camp.Fish==stocks.Cities.Values.Sum(st=>st.Fish),"Fish belongs to a single store after delivery.");
        var held=local.Fish;
        b.ruined_at=1;
        Step(46);
        CityGatheringSites.CollectWorkers(owner,46,workers);
        Check(local.Fish==held && workers.All(job=>job.Kind!=CityWorkKind.Fish || job.Target!=id),
            "An evacuated village cannot keep fishing.");
        b.ruined_at=-1;
        Step(47);
        Check(local.Fish==held && Boat().Phase==WorkPhase.Outbound,"Restoring a village does not pay out idle months.");
        for(int day=48;day<=112;day++)Step(day);
        CityGatheringSites.CollectWorkers(owner,112.4,workers);
        Check(local.Fish==36 && b.fishing_boat.Cargo==0 && workers.All(job=>job.Kind!=CityWorkKind.Fish || job.Target!=id),
            "Two cartloads fill the ice house. Its crew waits ashore rather than repeatedly exhausting the water.");
        Poll();
        Check(sent.Any(job=>job.Payload.Fish>0),"Actual demand at the parent reopens a full store.");
        Step(113);
        Check(Boat().Phase==WorkPhase.Outbound && Boat().Cargo.IsEmpty,"Selling room in the ice house releases one new voyage.");
    }
}
