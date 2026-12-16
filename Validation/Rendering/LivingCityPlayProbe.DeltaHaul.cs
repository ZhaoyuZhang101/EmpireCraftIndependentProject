// Disposable Play probe. Use -cityMode DeltaHaul with ORBIS_DELTA_SLOT.
// The saved island is restored, never written. Only the live copy is exercised.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckDeltaHaul()
        {
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_DELTA_SLOT"),false);
            site=demo.FindSiteForCity(53);
            Check(site?.City?.Alive==true,"missing island capital");
            int[] seats={5,28,53};
            TechnologySystem.ForceResearchAll(TechnologySystem.GetCultureOf(site.City));
            CityMapLayer.PreviewEra=5;
            try
            {
                await CentreOn(site.Location,84);
                await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"island timetable",120);
                await Wait(()=>seats.All(k=>demo.CityMaps?.Access(k)?.Railway!=null),"island platforms",140);
                var towns=new TownSiteCatalog(demo.Empire);
                towns.Refresh();
                var villages=towns.Sites.Where(t=>t.Village && t.Scale>0 && t.City==site.City)
                    .OrderByDescending(t=>t.Key).ToArray();
                Check(villages.Select(v=>v.Key).SequenceEqual(new[]{-15,-16,-17}),"island villages changed");
                TownRoadNetwork.Link Market(TownSite farm)=>demo.Roads.Links.FirstOrDefault(l=>
                    l.A.Key==site.Key && l.B.Key==farm.Key || l.B.Key==site.Key && l.A.Key==farm.Key);
                await Wait(()=>villages.All(v=>Market(v)!=null),"settlements and markets",70);
                await Frames(40);
                app.SetFieldSaveTestPause(false);
                await Wait(()=>villages.All(v=>Market(v) is { Open:true, Building:false }),"village road crews",110);
                app.SetFieldSaveTestPause(true);
                // This campaign starts moving families the instant the lanes
                // open. Let their real one-way journeys finish before freezing
                // the road for the controlled warehouse and recovery orders.
                var world=demo.Empire;
                foreach(var trip in world.OverlandDispatches.Where(d=>!d.IsFinished &&
                    d.Kind==OverlandDispatchKind.SuburbanMigration && d.FromCityId==site.Key &&
                    villages.Any(v=>v.Key==d.ToSiteKey)).ToArray())
                {
                    int people=OverlandEconomyDirector.GetSuburbanMigrantsOf(world,-trip.ToSiteKey);
                    double origin=site.City.Population;
                    OverlandEconomyDirector.TickDispatch(world,trip,trip.TravelDurationSeconds+1,1);
                    int residents=OverlandEconomyDirector.GetSuburbanMigrantsOf(world,-trip.ToSiteKey)-people;
                    Report($"DELTA FAMILIES id={trip.Id} lane={site.Key}/{trip.ToSiteKey} settled={residents}/{trip.MigrantsCount}");
                    Check(trip.IsFinished && trip.DestinationSettled && site.City.Population==origin &&
                        residents==trip.MigrantsCount,"the pre-existing migrant party must arrive once before requesting relief");
                }
                double noon=.5-site.Location.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                await Frames(144);
                // A rebuilt market approach discards the previous pair of
                // parking bays. A* then re-surveys only one end per frame.
                // Wait for the actual paired bays before sampling the link.
                int extra=0;
                while(extra<360 && villages.Any(v=>Market(v) is not {BayA:{},BayB:{}}))
                {
                    if(extra%60==0)
                    {
                        string pending=string.Join(" ",villages.Select(v=>
                        {
                            var l=Market(v);
                            return $"{v.Key}={l?.SurveyA}/{l?.SurveyB} bays={l?.BayA?.Kind}/{l?.BayB?.Kind} join={l?.Road.StreetJoin?.Passable}";
                        }));
                        Report($"DELTA RESURVEY frame={extra} total={demo.Roads.FreightRoutes} {pending}");
                    }
                    await Frames(4);
                    extra+=4;
                }
                Report(TownSettlement.ValidateMealCrew());
                Report(TownSettlement.ValidateFieldCrew());
                Shot("island-haul-markets");
                var freight=new FreightService();
                var links=villages.Select(Market).ToArray();
                int served=0,stamped=0,joined=0;
                foreach(var farm in villages)
                {
                    var link=Market(farm);
                    int steps=freight.RouteLength(demo.Empire,farm.Rural,farm.City);
                    bool legal=link.Road.StreetJoin?.Passable==true && link.Road.HasContinuousGround() &&
                        link.RejectedA==null && link.RejectedB==null;
                    if(legal)joined++;
                    if(steps>0)stamped++;
                    if(link.BayA.HasValue && link.BayB.HasValue)served++;
                    Report($"DELTA SUPPLY {site.Key}/{farm.Key} {farm.Name} census={farm.Population} "+
                        $"trade={LivelihoodSystem.Of(farm.Rural)} steps={steps} printed={link.Road.IsPrinted} "+
                        $"passable={legal} length={link.Road.TotalLength/site.Scale:F2}m half={link.Road.StreetJoin?.HalfA:F2} "+
                        $"bays={link.AccessA?.Bays.Count}/{link.AccessB?.Bays.Count} depot={link.BayA?.Kind}/{link.BayB?.Kind} "+
                        $"A*={link.DriveA?.Length}/{link.DriveB?.Length} dispatches={link.Dispatches.Count}");
                }
                Report($"DELTA SHOPS served={served} stamped={stamped} joined={joined} expected={villages.Length} after={extra}");
                if(Environment.GetEnvironmentVariable("ORBIS_DELTA_FISHING")=="1")
                {
                    Check(served==villages.Length && stamped==villages.Length && joined==villages.Length,
                        "the fishing cooperatives need the surveyed market roads");
                    await CheckVillageBoats(villages);
                    return;
                }
                var route=links.Where(l=>l.Open && !l.Building && l.Road.StreetJoin?.Passable==true &&
                    l.Road.HasContinuousGround() && l.BayA.HasValue && l.BayB.HasValue &&
                    freight.RouteLength(demo.Empire,(l.A.Village?l.A:l.B).Rural,site.City)>0)
                    .OrderByDescending(l=>l.Road.TotalLength).FirstOrDefault();
                Check(route!=null,"no island route reached two surveyed loading docks");
                Exception inspection=null;
                try { await CheckCarrierZoom(route,Mathf.PI*2/app.World.Width); }
                catch(Exception fault)
                {
                    // Continue with independent intercity bookkeeping even
                    // when the street interaction needs further diagnosis.
                    inspection=fault;
                    Report("DELTA INSPECTION FAILED "+fault);
                }
                Check(served==villages.Length && stamped==villages.Length && joined==villages.Length,
                    "unserved island warehouse");
                await CheckIslandRelay(villages);
                if(inspection!=null)throw new InvalidOperationException("island inspection failed",inspection);
            }
            finally { CityMapLayer.PreviewEra=-1; }
        }

        // This fixture uses the three saved fishing communities. The test
        // adds a measured morning catch and builds the two planned roads in
        // the disposable copy. There is no private road from 53 to 5.
        static async Task CheckIslandRelay(TownSite[] villages)
        {
            var world=demo.Empire;
            var port=world.CityByKey(53);var hub=world.CityByKey(28);var site5=world.CityByKey(5);
            bool Island(int id)=>id is 5 or 28 or 53;
            Check(port.Realm==hub.Realm && port.Realm==site5.Realm,"island ownership changed");
            void Step(OverlandDispatch order,float fraction)=>
                OverlandEconomyDirector.TickDispatch(world,order,order.TravelDurationSeconds*fraction,1);
            foreach(var d in world.OverlandDispatches.Where(d=>Island(d.FromCityId)||Island(d.ToCityId)).ToArray())
            {
                Step(d,2);Step(d,2);
                Check(d.IsFinished,"existing island shipment still in flight");
            }
            await CentreOn(demo.FindSiteForCity(port.Id).Location,84);
            await Frames(40);
            var stores=FlatHarvestResources.Of(app.World);
            int realm=port.Realm.Id;
            var cities=new[]{port,hub,site5};
            int Bin(TownSite farm)=>OverlandEconomyDirector.StockIdForSite(farm.Key,true);
            var bins=new[]{53,28,5}.Concat(villages.Select(Bin)).ToDictionary(k=>k,k=>stores.CityStock(k));
            var reserves=cities.ToDictionary(c=>c,c=>c.PioneerTimberReserve);
            var regional=stores.RealmStock(realm);
            var camp=stores.Camp;
            var baseline=(camp.Wood,camp.Stone,camp.Grain,camp.Fish,camp.TotalWoodHarvested,camp.LastMonthWood);
            var ext=CityExtension.GetOrCreate(site5);
            var original=ext.town_wall_posts;
            var jobs=new List<OverlandDispatch>();
            void Project(OverlandDispatch trip)
            {
                var link=demo.Roads.Links.FirstOrDefault(l=>l.A.Key==trip.FromSiteKey && l.B.Key==trip.ToSiteKey ||
                    l.B.Key==trip.FromSiteKey && l.A.Key==trip.ToSiteKey);
                if(link!=null && !link.Dispatches.Contains(trip))
                {
                    trip.ForwardOnLink=link.A.Key==trip.FromSiteKey;
                    link.Dispatches.Add(trip);
                }
                Step(trip,.55f);
                Check(demo.Roads.LocateShipment(trip,out _),"shipment lacks a route or marker");
            }
            try
            {
                foreach(var key in bins.Keys)stores.Cities[key]=new HarvestStockpile();
                foreach(var c in cities)c.PioneerTimberReserve=0;
                var nation=stores.Realms[realm]=new HarvestStockpile();
                var market=stores.CityStock(53);var stop=stores.CityStock(28);var dest=stores.CityStock(5);
                foreach(var farm in villages)
                {
                    var role=ProvincialEconomy.Describe(world,farm.Rural);
                    Check(role.Primary==CountryTrade.Fish,"the three saved villages were not fishing settlements");
                    FlatHarvestResources.StoreCargo(app.World,realm,Bin(farm),new TownCargo{Fish=24});
                    var d=OverlandEconomyDirector.TryCreateDemandDispatch(world,
                        farm.Key,true,farm.Name,53,farm.Realm,farm.Family,
                        53,false,port.Name,53,farm.Realm,farm.Family,28,true);
                    Check(d?.PrincipalGood==OverlandCargoType.Fish && d.Payload.Fish==12 &&
                        stores.CityStock(Bin(farm)).Fish==12 && d.Manifest().Contains(role.Label),
                        "a fishing family sold more than the morning surplus");
                    jobs.Add(d); Project(d);
                }
                await Frames(12);
                Check(market.Fish==0 && nation.Fish==72 && camp.Fish-baseline.Fish==72,
                    "the city cannot use an approaching cart's fish");
                Shot("island-haul-catch");
                var fish=jobs.Single(d=>d.FromSiteKey==-15);
                float berth=fish.HandlingFraction;
                Step(fish,berth+(1-2*berth)*.92f-fish.Progress);
                Check(demo.Roads.LocateShipment(fish,out var marker),"no position for the market van");
                nav.TrackShipment(fish.Id,marker,Mathf.PI*2/app.World.Width/demo.FindSiteForCity(53).Scale*44,app.CalendarDay);
                await Wait(()=>demo.InStreets && demo.Streets.HasCarrier(fish),"quayside fish delivery",25);
                await Frames(12);
                Check(fish.Payload.Fish==12 && market.Fish==0,"tracking a van cannot sell its cargo");
                Shot("island-haul-fish-van");
                foreach(var d in jobs){Step(d,1);Step(d,1);}
                Check(jobs.All(d=>d.IsFinished) && market.Fish==36 && nation.Fish==72 &&
                    villages.All(v=>stores.CityStock(Bin(v)).Fish==12),"the same catch was credited twice");
                Report($"DELTA CATCH carts={jobs.Count} test input=72 village=36 city={market.Fish} realm={nation.Fish}");
                await CentreOn(demo.FindSiteForCity(28).Location,84);
                int segments=RoadBuildingSystem.ConnectByPower(port,site5,out int paved);
                Report($"DELTA TEST ROADS 53→28→5 segments={segments} built via ConnectByPower={paved}");
                Check(segments==2 && RoadBuildingSystem.Get((5,53))==null,"unexpected direct island road");
                await Frames(40);
                FlatHarvestResources.StoreCargo(app.World,realm,53,new TownCargo{Wood=18,Stone=5});
                FlatHarvestResources.StoreCargo(app.World,realm,28,new TownCargo{Wood=6,Stone=2,Grain=12});
                var post=new CityExtension.TownWallPost{site_key=5,tier=2,standing_rings_mask=1,damage=1};
                ext.town_wall_posts=new Dictionary<int,CityExtension.TownWallPost>{{site5.Tile,post}};
                double Work()=>TownWallDefense.AdvanceRecovery(site5,5,site5.Tile,100,3,false);
                var scheduler=new FreightService();
                OverlandDispatch Load(int from,int to)
                {
                    jobs.Clear();
                    scheduler.Poll(world,1,jobs);
                    var order=jobs.SingleOrDefault(o=>o.Kind==OverlandDispatchKind.ReconstructionAid &&
                        o.FromSiteKey==from && o.ToSiteKey==to);
                    Report($"DELTA RELAY {from}→{to} dispatched={jobs.Count} id={order?.Id} load={order?.Payload.Summary()}");
                    Check(order?.Payload.TotalUnits==18 && order.Payload.Wood==12 && order.Payload.Stone==3 &&
                        order.Payload.Grain+order.Payload.Fish==3,"missing paid relay");
                    Project(order);
                    return order;
                }
                Check(Work()==0 && post.recovery?.State==TownRepairState.ShortStock,"island site already funded");
                var job=post.recovery;
                var feeder=Load(53,28);
                Check(feeder.Payload.Fish==3 && market.Fish==33 && stop.Fish==0 && Work()==0 &&
                    OverlandEconomyDirector.SurveyRepairs(site5).Deliveries==0,"upstream invoice bypassed the transfer stop");
                Step(feeder,1);
                Check(feeder.Returning && stop.Wood==18 && stop.Stone==5 && stop.Fish==3 && Work()==0,
                    "the first cart did not unload at the middle depot");
                var last=Load(28,5);
                Check(feeder.Id!=last.Id && stop.Wood==6 && stop.Stone==2 && stop.Grain+stop.Fish==12 &&
                    dest.Wood==0 && Work()==0 && job.Labour==0,"roadside labour spent the same shipment twice");
                Step(feeder,1);Step(last,1);
                Check(feeder.IsFinished && last.Returning && dest.Wood==12 && dest.Stone==3 && Work()>0 &&
                    Math.Abs(job.Labour-88)<.001 && post.recovery==null && nation.Wood==12 && nation.Stone==4 &&
                    nation.Grain+nation.Fish==81 && camp.Wood-baseline.Wood==12 && camp.Stone-baseline.Stone==4 &&
                    camp.Grain+camp.Fish-baseline.Grain-baseline.Fish==81,"island households, crews and depots disagree");
                Step(last,1);
                Check(last.IsFinished,"empty vehicle failed to clock out");
                Report($"DELTA COMPLETE relay={feeder.Id}/{last.Id} labour={job.Labour} invoice=12/3/3 remaining=12/4/81");
            }
            finally
            {
                foreach(var d in world.OverlandDispatches.Where(d=>Island(d.FromCityId)||Island(d.ToCityId)).ToArray())
                    OverlandEconomyDirector.AbortForSiegeBlockade(world,d);
                foreach(var pair in reserves)pair.Key.PioneerTimberReserve=pair.Value;
                foreach(var pair in bins)stores.Cities[pair.Key]=pair.Value;
                ext.town_wall_posts=original;
                stores.Realms[realm]=regional;
                (camp.Wood,camp.Stone,camp.Grain,camp.Fish,camp.TotalWoodHarvested,camp.LastMonthWood)=baseline;
            }
        }
    }
}
#endif
