// -cityMode DeltaHaul + ORBIS_DELTA_FISHING=1 uses a disposable campaign.
// Advance only the relevant work shifts. The scene stays at local noon.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckVillageBoats(TownSite[] villages)
        {
            var world=demo.Empire;
            var port=world.CityByKey(53);
            var stocks=FlatHarvestResources.Of(app.World);
            var market=stocks.CityStock(port.Id);
            var country=stocks.RealmStock(port.Realm.Id);
            int Bin(TownSite farm)=>OverlandEconomyDirector.StockIdForSite(farm.Key,true);
            HarvestStockpile Store(TownSite farm)=>stocks.CityStock(Bin(farm));
            int Fish()=>market.Fish+villages.Sum(v=>Store(v).Fish);
            int Wood()=>market.Wood+villages.Sum(v=>Store(v).Wood);
            var original=(fish:Fish(),wood:Wood(),country:country.Fish,global:stocks.Camp.Fish);
            var jobs=new List<GatheringWorkerView>();
            double date=Math.Ceiling(Math.Max(stocks.LastGatherDay,world.Month*EmpireRunner.DaysPerMonth));
            var deliveries=new List<OverlandDispatch>();
            void Step(int d)
            {
                CityGatheringSites.AdvanceFishing(port,date+d,false);
                CityGatheringSites.CollectWorkers(port,date+d,jobs);
            }
            OverlandDispatch Buy(TownSite farm)=>OverlandEconomyDirector.TryCreateDemandDispatch(world,
                farm.Key,true,farm.Name,port.Id,farm.Realm,farm.Family,
                port.Id,false,port.Name,port.Id,farm.Realm,farm.Family,38,true);
            void Travel(OverlandDispatch d)=>OverlandEconomyDirector.TickDispatch(world,d,d.TravelDurationSeconds+1,1);
            void Balanced()
            {
                int landed=Fish()-original.fish+deliveries.Sum(x=>x.IsFinished?0:x.Payload.Fish);
                Check(landed==country.Fish-original.country && landed==stocks.Camp.Fish-original.global,
                    "village, market, freight and national catch accounts disagree");
            }
            // Accelerate the initial timber supply only. The fish all come
            // from real voyages, with no credits while the boats are at sea.
            FlatHarvestResources.StoreCargo(app.World,port.Realm.Id,port.Id,new TownCargo{Wood=64});
            Step(0);
            foreach(var v in villages)
            {
                var d=Buy(v);
                if(d==null)continue;
                Check(d.Kind==OverlandDispatchKind.CityProcurement && d.DesiredBuyType==OverlandCargoType.Wood,
                    "unexpected opening order "+d.Manifest());
                int old=Store(v).Wood;
                Travel(d);
                Check(d.Returning && d.Payload.Wood>0 && Store(v).Wood==old,"skiff timber must arrive on the return journey");
                Report($"FLEET PICKUP {v.Key} cargo={d.Payload.Wood} home={Store(v).Wood} market={market.Wood}");
                Travel(d);
                Check(d.IsFinished && Store(v).Wood>old,"missing timber at the landing");
            }
            Step(1);Step(2);
            var fishers=villages.Where(v=>v.Rural.fishing_boat?.HasBoat==true).ToArray();
            int cost=original.wood+64-Wood();
            Report($"FLEET START seed=64 wood/0 fish paid={cost} dock={CityGatheringSites.HasDock(port)} local={fishers.Length}");
            Check(cost==20+fishers.Length*12 && fishers.Length>=2 &&
                CityGatheringSites.TryGetFishingBoat(port,out _),"the port and each local crew must pay for a launch");
            Step(4);
            Check(Fish()==original.fish,"fish arrived without a returning boat");
            var subject=fishers[0];
            Vector4? castingLook=null;
            async Task Visit(bool returning)
            {
                var job=jobs.Single(w=>w.Kind==CityWorkKind.Fish && w.Target==subject.Rural.id);
                var point=new PlanetLocation(job.Longitude,job.Latitude);
                Check(FlatTerrainAnalysis.AreaWater(FlatGeographicSurface.WaterAt(app.World,
                    new FlatSeaPoint(job.Longitude*180/Math.PI,job.Latitude*180/Math.PI))),
                    "the local skiff left its surveyed water");
                await CentreOn(point,64*Mathf.PI*2/app.World.Width/subject.Scale);
                await Wait(()=>demo.FieldCrews.VisibleActors.Any(a=>a.Job.Id==job.Id),"local fishing boat",35);
                await Frames(24);
                var actor=demo.FieldCrews.VisibleActors.Single(a=>a.Job.Id==job.Id);
                bool owns=actor.Origin.Key==subject.Key && actor.Job.Target==subject.Rural.id;
                var hit=actor.InStreet?(actor.ScreenFoot+actor.ScreenHead)*.5f:
                    (Vector2)cam.WorldToScreenPoint(actor.Root.TransformPoint(new Vector3(0,.9f,0)));
                bool hover=demo.FieldCrews.TryHover(cam,hit,out var info) && info.Contains(subject.Name);
                Report($"FLEET BOAT {actor.City}/{actor.Job.Id} job={actor.Cycle} loaded={actor.Job.Cargo.Fish} "+
                    $"village={Store(subject).Fish} origin={owns} street={actor.InStreet} tooltip={hover} {info}");
                Shot(returning?"island-skiff-home":"island-casting");
                Check(owns && hover && actor.Person && actor.Hull && actor.Wake && actor.Foam.sharedMaterial.name.StartsWith("SW3") &&
                    actor.Foam.sharedMaterial.GetFloat("_VendorWaterReady")>.5f && actor.Loading==returning &&
                    actor.Cycle==(returning?LabourCycle.Row:LabourCycle.Net),"the village skiff lost its crew, manifest or water");
                var worker=actor.Representative;
                var look=actor.Person.PoseProperties.GetVector("_HanLook");
                int outfit=HanTownVillager.ModernOutfitFor(worker.Profession,(int)(worker.Appearance%1000000)*31+worker.Style);
                int shape=worker.Style%3*2+(worker.Female?1:0);
                Report($"FLEET UNIFORM {actor.Job.Id} shape={actor.Person.AppearanceIndex}/{shape} "+
                    $"outfit={actor.Person.ModernOutfit}/{outfit} map={look} street={actor.InStreet}/{actor.Person.SubmittedFieldLook}");
                Check(worker.Profession==TownProfession.Fisher && worker.RainGearPref.HandsFree &&
                    actor.Person.AppearanceIndex==shape && actor.Person.ModernOutfit==outfit &&
                    (int)(look.y/10)==outfit && (!returning || castingLook==look) &&
                    (!actor.InStreet || actor.Person.SubmittedFieldLook==look),
                    "the skiff changed its worker, clothes, or waterproof preference between jobs");
                castingLook=look;
            }
            await Visit(false);
            Step(5);
            Check(fishers.All(v=>v.Rural.fishing_boat.Cargo>0) && Fish()==original.fish,"a catch must stay with its boat");
            await Visit(true);
            Step(8);
            Check(fishers.All(v=>Store(v).Fish>0),"a returned skiff cannot credit the wrong store");
            for(int day=9;day<=26;day++)Step(day);
            Balanced();
            int before=market.Fish;
            foreach(var farm in villages)
            {
                var d=Buy(farm);
                Report($"FLEET MARKET {farm.Key} village={Store(farm).Fish} outgoing={d?.Payload.Fish} home={market.Fish}");
                Check(d?.Payload.Fish>0 && Store(farm).Fish>=12,"sale of a household reserve or missing local surplus");
                deliveries.Add(d);
            }
            Balanced();
            int sold=deliveries.Sum(d=>d.Payload.Fish);
            foreach(var d in deliveries){Travel(d);Travel(d);}
            Check(deliveries.All(d=>d.IsFinished) && market.Fish==before+sold,"the same consignment changed hands twice");
            Balanced();
            Report($"FLEET SETTLED {deliveries.Count} carts {sold} fish, home={market.Fish}, "+
                $"villages={villages.Sum(v=>Store(v).Fish)}, actual landed={Fish()-original.fish}");
        }
    }
}
#endif
