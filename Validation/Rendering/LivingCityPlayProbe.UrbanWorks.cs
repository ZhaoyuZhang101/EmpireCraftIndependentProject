// -cityMode UrbanWorks. Let the real settlement clock and the treasury
// determine each visible stage. Only research and the day interval are inputs.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class CityMapLayer
    {
        internal bool SurveyCurrent(TownSettlement town)
        {
            int key=town.Site.Key;
            return entries.TryGetValue(key,out var entry) && entry.Task==null &&
                entry.UpgradeRevision==town.UpgradeRevision && entry.KeptStep==entry.Step &&
                entry.ShownEra==entry.Era && entry.ShownWorks==(entry.Facilities?.Signature??0) &&
                entry.SurveyedSite!=null && entry.Far && !entry.Failed;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void SupplyRemainingLots(TownSettlement town)
        {
            var current=town.Site;
            var city=current.City;
            var stock=FlatHarvestResources.Of(app.World).CityStock(city.Id);
            int before=stock.Wood;
            int permits=0,timber=0;
            while(town.Current!=null && ++permits<=town.Lots.Length)
            {
                int slot=town.Completed;
                int price=town.LocalLotStarted?0:town.CurrentTimberCost;
                FlatHarvestResources.StoreCargo(app.World,city.Realm.Id,city.Id,new TownCargo{Wood=price});
                timber+=price;
                int hands=town.ConstructionShift(current.Population);
                Check(hands>0,"no local builders available");
                double seconds=Math.Ceiling((town.Current.Work-town.Current.Done)/(hands*.05f)*4)*.25;
                int remaining=0;
                while(town.Completed==slot && ++remaining<=5)
                {
                    town.AdvanceDevelopment(remaining==1?Math.Max(.25,seconds):.25,current.Population);
                }
                Check(town.Completed==slot+1 && stock.Wood==before,"civic lot was not individually paid");
            }
            Check(town.Current==null,"unfinished civic baseline");
            Report($"CIVIC #{city.Id} municipal contracts={permits} timber={timber} net warehouse={stock.Wood-before}");
        }

        static async Task CheckUrbanWorks()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=-1;
            var town=demo.DevelopmentAt(site.Key);
            var ledger=site.City;
            var order=town.UpgradeSchedule;
            Check(order!=null && !order.Pending && !order.Built.Vacant,"missing opening survey");
            var start=order.Built;
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            double day=app.CalendarDay;
            float unit=Mathf.PI*2/app.World.Width/site.Scale;
            var stock=FlatHarvestResources.Of(app.World);
            var local=stock.CityStock(ledger.Id);
            int priorWood=local.Wood;

            async Task<CityViewResult> Print(string name)
            {
                await Wait(()=>demo.CityMaps?.SurveyCurrent(town)==true && demo.CityMaps.StreetPlan(site.Key)!=null,
                    "published "+name,110);
                await Frames(8);
                var view=demo.CityMaps.StreetPlan(site.Key);
                var homes=view.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
                var current=CityUpgradeDrawing.PublicStreets(order);
                Check(!demo.InStreets && view.City.Era==current.Era && view.City.Site.Seed==current.Seed,
                    $"public survey {name} offstreet={!demo.InStreets} era={view.City.Era}/{current.Era} "+
                    $"seed={view.City.Site.Seed}/{current.Seed} expectedStep={order.Phase}");
                Report($"LOTS {name} completed={town.Completed}/{town.Lots.Length} active={town.Current?.Kind}:{town.Current?.Done:F2} " +
                    string.Join(",",homes.Where(b=>b.Facility!=null).Select(b=>$"{b.Kind}/{b.Facility.Tier}/{b.Facility.Construction}")));
                Report($"TENDER {name} day={day:F2} step={order.Phase} work={order.Work:F3} era={view.Era} " +
                    $"built={homes.Count(b=>b.Construction==0 && (b.Facility?.Construction??0)==0)} erect={homes.Count(b=>b.UpgradeJob!=0&&!b.Demolishing)} " +
                    $"clear={homes.Count(b=>b.Demolishing)} grade={view.Layout.UpgradeRoads.Count} wood={local.Wood} stone={local.Stone}");
                Shot("urban-"+name);
                return view;
            }
            void Advance(double duration)
            {
                // Pin the paused display at noon, move this settlement through
                // an actual sequence of sunrises, including unobserved nights.
                town.AdvanceTo(day,0);
                day+=duration;
                town.AdvanceTo(day,8);
            }
            void ToPhase(int phase)
            {
                int n=0;
                while(order.Pending && order.Phase<phase && ++n<850)Advance(.4);
                Check(phase==CityUpgradeSchedule.Steps ? !order.Pending : order.Phase==phase,
                    $"stalled at {order.Phase} on the way to {phase} work={order.Work:F3}/{order.TotalWork:F3} stock={local.Wood}/{local.Stone}");
            }
            await CentreOn(site.Location,unit*.72f);
            var baseline=await Print("start");
            var streets=baseline.City.Graph.Encode();
            int oldCount=order.Completed;
            int deliveredLots=town.Completed;
            string[] Buildings(CityViewResult result)=>result.Layout.Lots.SelectMany(l=>l.Buildings)
                .Where(b=>b.Kind!=CityBuildingKind.FishingBoat)
                .Select(b=>$"{b.Kind}:{b.Centre}:{b.Storeys}:{b.Construction}:{b.Facility?.Construction??0}")
                .OrderBy(key=>key,StringComparer.Ordinal).ToArray();
            var beforeTender=Buildings(baseline);
            EC.TechnologySystem.ForceResearchAll(EC.TechnologySystem.GetCultureOf(ledger));
            town.RegisterSurvey();
            Check(order.Pending && order.Target.Era==5 && order.Built.SamePlan(start),"research instantly rebuilt the town");
            local.Wood=0;
            Advance(2);
            Check(order.Work==0 && !order.Funded,"a builder worked on credit");
            var waiting=await Print("waiting");
            Check(waiting.City.Graph.Encode().SequenceEqual(streets),"unfunded street replacement");
            var afterTender=Buildings(waiting);
            Report("NO SUPPLY added="+string.Join(", ",afterTender.Except(beforeTender).Take(6))+
                " removed="+string.Join(", ",beforeTender.Except(afterTender).Take(6)));
            Check(town.Completed==deliveredLots && beforeTender.SequenceEqual(afterTender),
                $"unfunded lot advanced {deliveredLots}->{town.Completed}, {beforeTender.Length}->{afterTender.Length}");
            local.Wood=priorWood;
            Check(town.HasLocalContracts && !town.LocalLotStarted && town.Current!=null,"expected a waiting civic lot");
            var contract=town.Current;
            int amount=town.CurrentTimberCost,index=town.Completed;
            FlatHarvestResources.StoreCargo(app.World,ledger.Realm.Id,ledger.Id,new TownCargo{Wood=amount});
            int receipt=local.Wood;
            long identity=0;
            for(int stage=1;stage<=3;stage++)
            {
                int elapsed=0;
                while((contract.Progress<=(stage-1)/3f || !town.LocalLotStarted) && ++elapsed<=160)
                    town.AdvanceDevelopment(1,site.Population);
                var regional=await Print("lot-"+stage);
                var plot=regional.Layout.Facilities.SingleOrDefault(b=>b.Facility.LocalLot==index);
                Check(plot!=null && plot.Facility.Construction==stage && town.Completed==index &&
                    local.Wood==receipt-amount,"missing or rebilled municipal stage "+stage);
                Check(town.TryConstructionOrder(plot,out var job,out var assigned,out var completion,out _,out _) &&
                    job!=0 && assigned>0 && (stage==1 || identity==job) && completion==contract.Progress,
                    "missing civic work party");
                identity=job;
                if(stage==1)
                {
                    var restore=town.CaptureWork();town.RestoreWork(restore);
                    contract=town.Current;order=town.UpgradeSchedule;
                    Check(town.LocalLotStarted && town.Completed==index && restore.SequenceEqual(town.CaptureWork()),
                        "lost the market receipt");
                }
                Report($"CIVIC stage={stage} frames={elapsed} charged={receipt-local.Wood} job={job} hands={assigned} done={completion:F3}");
            }
            SupplyRemainingLots(town);
            var accepted=await Print("lot-open");
            Check(accepted.Layout.Facilities.Count(b=>b.Facility.LocalLot>=0)==town.Lots.Length-deliveredLots &&
                accepted.Layout.Facilities.All(b=>b.Facility.LocalLot<0 || b.Facility.Construction==0),
                "not every accepted civic parcel was shown");
            FlatHarvestResources.StoreCargo(app.World,ledger.Realm.Id,ledger.Id,new TownCargo{Wood=180,Stone=120,Grain=200});
            int delivered=local.Wood;
            // The city is well outside street view for the entire first shift.
            ToPhase(5);
            var road=await Print("roads");
            Check(road.Layout.UpgradeRoads.Count>0 && road.City.Graph.Encode().SequenceEqual(streets) &&
                delivered>local.Wood,"grading did not reserve the old street graph or charge timber");
            ToPhase(8);
            var checkpoint=town.CaptureWork();
            double prior=order.Work;
            town.RestoreWork(checkpoint);
            Check(town.UpgradeSchedule!=order && town.UpgradeSchedule.Work==prior && town.UpgradeSchedule.Phase==8 &&
                town.UpgradeSchedule.Funded && town.UpgradeSchedule.Built.SamePlan(start),"reload lost a paid shift");
            order=town.UpgradeSchedule;
            int wood=local.Wood;
            ToPhase(9);
            Check(local.Wood==wood,"material charged twice while resuming");
            var frame=await Print("grading");
            Check(frame.Layout.UpgradeRoads.Count>0,"grading closed early");
            ToPhase(10);
            var change=await Print("junctions");
            Check(change.Layout.UpgradeRoads.Count==0 && !change.City.Graph.Encode().SequenceEqual(streets),"missing road acceptance");
            ToPhase(15);
            var shells=await Print("frame");
            var lots=shells.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.UpgradeJob!=0 && !b.Demolishing).ToArray();
            Check(lots.Length>0 && lots.Select(b=>b.Construction).Distinct().Count()>=2,"no distributed construction");
            var focus=lots.OrderBy(b=>b.Centre.Length).First();
            var centre=new Vector2((float)focus.Centre.X,(float)focus.Centre.Y);
            var location=site.Offset(centre);
            double before=order.Work;
            int budget=local.Wood;
            await CentreOn(location,unit*17);
            await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Paved &&
                demo.Streets.Plan==demo.CityMaps.StreetPlan(site.Key) && demo.Streets.BuildersDrawn>0,
                "nearby carpenters on the published tender",50);
            await Frames(35);
            var workers=demo.Streets.Residents.Where(r=>r.Drawn && r.AtWork?.UpgradeJob!=0 && r.AtWork!=null).ToArray();
            Check(workers.Length>0 && workers.Length<=town.PublicWorksHands &&
                workers.GroupBy(r=>r.AtWork.UpgradeJob).All(group=>group.Count()<=3) &&
                workers.All(r=>r.Age>=18 && r.Age<=64 && !r.IsRoyal && !r.AtCourt) &&
                workers.Select(r=>r.Person.Id).Distinct().Count()==workers.Length,"unregistered or double-booked contractor");
            Report("TENDER workmen "+string.Join(", ",workers.Select(r=>$"{r.Person.Id} {r.Name} on {r.AtWork.UpgradeJob}")));
            Shot("urban-live");
            await CheckPublicCrews(town,focus,unit);
            Check(order.Work==before && budget==local.Wood,"inspecting crews changed the bill");
            shells=await CheckPublication(town,ToPhase,unit);
            before=order.Work;
            budget=local.Wood;
            await CentreOn(site.Location,unit*.72f);
            await Print("return");
            Check(order.Work==before && budget==local.Wood,"changing the camera changed the bill");
            var all=demo.ChartSites;
            app.OpenCityPanorama(site,town,all);
            var win=app.CityPanorama;
            await Wait(()=>win.Showing(5),"opening municipal chart",100);
            long[] Sites(CityViewResult plan)=>plan.Layout.Lots.SelectMany(l=>l.Buildings)
                .Where(b=>b.UpgradeJob!=0).Select(b=>b.UpgradeJob).OrderBy(id=>id).ToArray();
            Check(Sites(shells).SequenceEqual(Sites(win.Shown)),"panorama revealed unpaid homes");
            Report($"TENDER window={win.Facts} archive={checkpoint.Length} resumed={prior:F3}");
            ToPhase(CityUpgradeSchedule.Steps);
            var final=await Print("finished");
            await Wait(()=>win.Showing(5) && Sites(win.Shown).Length==0,"completed panorama",65);
            Check(order.Completed==oldCount+1 && order.Built.Era==5 && Sites(final).Length==0 &&
                final.City.Graph.Encode().SequenceEqual(change.City.Graph.Encode()),"completion changed the accepted junctions");
            Report($"TENDER accepted day={day:F2} wood={delivered}->{local.Wood} buildings={final.Layout.Lots.Sum(l=>l.Buildings.Count)}");
        }
    }
}
#endif
