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

        static void CheckAddresses(CityViewResult prior,CityViewResult next,string title,bool require)
        {
            var first=prior.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
            // The council house stands for the gathering place. Neither
            // private cottages nor the temporary palisade have that status.
            var old=first.Where(b=>b.Kind==CityBuildingKind.Longhouse ||
                b.Facility!=null && b.Kind!=CityBuildingKind.House && b.Kind!=CityBuildingKind.FishingBoat).ToArray();
            var fresh=next.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
            int moved=0,kept=0,occupied=0;
            foreach(var b in old)
            {
                bool paved=CityLayout.OnRoad(next.City.Graph,b.Footprint) || CityLayout.OnWall(next.City,b.Footprint);
                if(paved)occupied++;
                bool same=fresh.Count(n=>n.Kind==b.Kind && n.Centre.Equals(b.Centre) &&
                    n.Axis.Equals(b.Axis) && n.Footprint.SequenceEqual(b.Footprint) && n.UpgradeJob==0)==1;
                if(same)kept++;
                if(!same && b.Facility==null && (title=="accepted" || title=="chart-24"))
                    Report($"FORMER {b.Kind} {b.Centre} road={paved} wall={CityLayout.OnWall(next.City,b.Footprint)}");
                if(b.Facility==null)continue;
                var after=fresh.FirstOrDefault(n=>n.Facility?.Kind==b.Kind && n.Facility.LocalLot==b.Facility.LocalLot);
                if(!same || after==null || !after.Centre.Equals(b.Centre))moved++;
                Report($"ADDRESS {title} {b.Kind}#{b.Facility.LocalLot} {b.Centre}->{after?.Centre} "+
                    $"same={same} road={paved} wall={CityLayout.OnWall(next.City,b.Footprint)}");
            }
            int huts=fresh.Count(b=>b.Kind==CityBuildingKind.Hut);
            int loops=next.City.Graph.Edges.Count(e=>e.Alive && e.Class==StreetClass.Lane && e.Era==0 &&
                (next.City.Graph.PA(e)-next.City.Site.Centre).Length<prior.City.StockadeRadius*.8 &&
                (next.City.Graph.PB(e)-next.City.Site.Centre).Length<prior.City.StockadeRadius*.8);
            Report($"CADASTRE {title} retained={kept}/{old.Length} paved={occupied} facilitiesMoved={moved} huts={huts} ringEdges={loops}");
            if(require)
            {
                Check(moved==0 && old.Length>=5 && kept==old.Length && occupied==0,"civic plot lost, paved or shifted");
                if(next.City.Era>=2)Check(loops==0,"obsolete stockade lanes on the accepted survey");
                if(title=="chart-24")Check(huts<first.Count(b=>b.Kind==CityBuildingKind.Hut),"private quarters not redeveloped");
            }
        }

        static void CheckNoOverlap(CityViewResult shown,string title)
        {
            int crossed=0,fields=0;
            var rooftops=new CityParcelIndex();
            var crops=new CityParcelIndex();
            foreach(var lot in shown.Layout.Lots)
            {
                if(lot.Zone==CityZone.Field)crops.Add(lot.Outline.ToArray());
                foreach(var b in lot.Buildings)
                    if(b.Footprint!=null && b.Kind!=CityBuildingKind.FishingBoat)rooftops.Add(b.Footprint);
            }
            foreach(var r in shown.Layout.UpgradeRoads)
            {
                if(rooftops.BlocksApproach(r.A,r.GradedEnd,r.HalfWidth))crossed++;
                if(crops.BlocksApproach(r.A,r.GradedEnd,r.HalfWidth))fields++;
            }
            Report($"VERIFY {title} grades={shown.Layout.UpgradeRoads.Count} roofCrossings={crossed} fieldCrossings={fields}");
            Check(crossed==0 && fields==0,"road grading on an occupied building or an active crop");
        }

        static async Task CheckMasons(TownSettlement town,CityViewResult sheet,float unit,int step)
        {
            var all=sheet.Layout.WallWorks.Values.Where(w=>!w.Fortifying && w.Order!=null).ToArray();
            Check(all.Length>0,"missing paid wall survey "+step);
            var active=all.OrderByDescending(w=>w.Gate).ThenByDescending(w=>w.Order.Width).ToArray();
            foreach(var work in active.Take(12))
            {
                var b=work.Order;
                var spot=new Vector2((float)b.Centre.X,(float)b.Centre.Y);
                await CentreOn(site.Offset(spot),unit*21);
                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key &&
                    demo.Streets.Paved && demo.Streets.Plan==sheet,"masonry foreman and gate",65);
                await Frames(25);
                var masons=demo.Streets.Residents.Where(r=>r.Drawn && r.AtWork!=null &&
                    sheet.Layout.WallAt(r.AtWork.Centre).Order==r.AtWork && r.AtWork.UpgradeJob!=0).ToArray();
                if(masons.Length==0)continue;
                Check(masons.Length<=town.PublicWorksHands && masons.Select(r=>r.Person.Id).Distinct().Count()==masons.Length,
                    "one resident was assigned to several work faces");
                foreach(var mason in masons)
                {
                    var front=mason.AtWork;
                    Check(town.TryRoadConstructionOrder(sheet.Layout,front.UpgradeJob,out var count,out _,front) &&
                        count>0 && front.Demolishing==(step<CityLayout.OpenUpgradeRoads),"stale masonry job");
                }
                Report($"MASONS {step} active={all.Length} gates={all.Count(w=>w.Gate)} stone={work.Height:F3} "+
                    string.Join(", ",masons.Select(r=>$"#{r.Person.Id}/{r.Assignment} on {r.AtWork.UpgradeJob}")));
                Shot($"masons-{step:00}");
                return;
            }
            throw new InvalidOperationException("no actual resident at a surveyed wall section "+step);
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
                // The editor can forward a physical wheel event to an unattended
                // game view. Restore the calibrated regional camera before
                // recording. Still require the live off-street map below.
                if(Mathf.Abs(nav.PixelsPerTile-unit*.72f)>.25f)
                {
                    Report($"Restore regional camera {name} from {nav.PixelsPerTile:F1} to {unit*.72f:F1} px/tile");
                    await CentreOn(site.Location,unit*.72f);
                    await Wait(()=>demo.CityMaps.SurveyCurrent(town) && !demo.InStreets,"regional camera "+name,30);
                }
                var view=demo.CityMaps.StreetPlan(site.Key);
                var homes=view.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
                var graph=view.City.Graph;
                Report($"STREETS {name} alive={graph.Edges.Count(e=>e.Alive)} bytes={graph.Encode().Length} "+
                    string.Join(" ",graph.Nodes.Where(n=>graph.Degree(n.Id)==1).Take(12).Select(n=>n.P)));
                var current=CityUpgradeDrawing.PublicStreets(order);
                Check(!demo.InStreets && view.City.Era==current.Era && view.City.Site.Seed==current.Seed,
                    $"public survey {name} offstreet={!demo.InStreets} era={view.City.Era}/{current.Era} "+
                    $"seed={view.City.Site.Seed}/{current.Seed} expectedStep={order.Phase}");
                Report($"LOTS {name} completed={town.Completed}/{town.Lots.Length} active={town.Current?.Kind}:{town.Current?.Done:F2} " +
                    string.Join(",",homes.Where(b=>b.Facility!=null).Select(b=>$"{b.Kind}/{b.Facility.Tier}/{b.Facility.Construction}")));
                Report($"TENDER {name} day={day:F2} step={order.Phase} work={order.Work:F3} era={view.Era} " +
                    $"built={homes.Count(b=>b.Construction==0 && (b.Facility?.Construction??0)==0)} erect={homes.Count(b=>b.UpgradeJob!=0&&!b.Demolishing)} " +
                    $"clear={homes.Count(b=>b.Demolishing)} grade={view.Layout.UpgradeRoads.Count} wood={local.Wood} stone={local.Stone}");
                if(Mode!="AddressChronicle")Shot("urban-"+name);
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
            if(Mode=="Housing")
            {
                int opening=ledger.GetPopulationMaximum();
                var population=ledger.Population;
                // No printing, hovering or visiting is required for a new
                // register. Before acceptance the old title must remain valid.
                EC.TechnologySystem.ForceResearchAll(EC.TechnologySystem.GetCultureOf(ledger));
                town.RegisterSurvey();
                Check(start.Era<2 && order.Pending && order.Target.Era==5,"housing needs a live upgrade");
                local.Wood=0;
                Advance(2);
                await Frames(15);
                Check(order.Work==0 && EC.CityExtension.InfillResidents(ledger)==0,
                    "unfunded drawings earned homes");
                local.Wood=priorWood;
                SupplyRemainingLots(town);
                FlatHarvestResources.StoreCargo(app.World,ledger.Realm.Id,ledger.Id,new TownCargo{Wood=225,Stone=170,Grain=200});
                ToPhase(12);
                await Frames(25);
                Check(order.Built.SamePlan(start) && ledger.GetPopulationMaximum()==opening,"half a tender minted capacity");
                Report($"HOUSING pending phase={order.Phase} limit={opening} people={population} inStreets={demo.InStreets}");
                // Even a different epoch open on a different chart cannot
                // condition the authorisation or create an extra rail line.
                CityMapLayer.PreviewEra=4;
                ToPhase(CityUpgradeSchedule.Steps);
                int housingWood=local.Wood,stone=local.Stone;
                var steps=(int[])EC.CityExtension.GetGrowthSteps(ledger).Clone();
                var watch=new TownCivilizationDemo.HousingWatch(town);
                try
                {
                    await Wait(()=>
                    {
                        watch.Observe(demo);
                        return EC.CityExtension.InfillResidents(ledger)>0;
                    },"receipt without a visible city",90);
                }
                finally{Report(watch.Timing);}
                int places=EC.CityExtension.InfillResidents(ledger),buildings=EC.CityExtension.InfillAddresses(ledger);
                Check(!demo.InStreets && places>=3*buildings && buildings>0 && ledger.GetPopulationMaximum()==opening+places &&
                    local.Wood==housingWood && local.Stone==stone && ledger.Population==population &&
                    steps.SequenceEqual(EC.CityExtension.GetGrowthSteps(ledger)),"housing was double-billed or the census changed");
                Report($"HOUSING delivered buildings={buildings} residents={places} limit={ledger.GetPopulationMaximum()} outside city");
                var original=EC.CityExtension.GetOrCreate(ledger,true).infill_housing;
                long due=town.HousingNextCheck;
                await Wait(()=>
                {
                    Check(!watch.Resampling(demo) && !demo.InStreets &&
                        EC.CityExtension.GetOrCreate(ledger,true).infill_housing==original,
                        "same plots queued another terrain survey or replaced a paid receipt");
                    return town.HousingNextCheck>due;
                },"offscreen housing recheck with the game clock stopped",20);
                Report("HOUSING repeat review preserved the original receipt without resampling");
                CityMapLayer.PreviewEra=-1;
                await CentreOn(site.Location,unit*.72f);
                var housingChart=await Print("housing");
                var census=CityAmenities.Housing(housingChart.City,housingChart.Layout);
                Report($"HOUSING public drawing buildings={census.addresses} residents={census.residents}");
                Check(census==(buildings,places),"housingChart homes do not correspond to the public survey");
                app.OpenCityPanorama(site,town,demo.ChartSites);
                var window=app.CityPanorama;
                await Wait(()=>window.Showing(5),"housing in panorama",80);
                var shown=CityAmenities.Housing(window.Shown.City,window.Shown.Layout);
                Report("HOUSING panorama "+window.Facts);
                Check(shown==census && window.Facts.Contains("补建住宅") &&
                    ledger.GetPopulationMaximum()==opening+places && local.Wood==housingWood && ledger.Population==population,
                    "visiting a home changed the municipal register");
                Check(watch.Timely(demo.ChartSites.Count),"housing starved behind fields or ran two layout workers");
                return;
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
            if(Mode=="AddressChronicle")
            {
                // A fixed camera, real settlement days and the same pause
                // as the accounting probe. Never synthesize image changes.
                var initial=accepted;
                var saved=town.CaptureWork();
                Shot("chart-00");
                for(int shift=1;shift<=CityUpgradeSchedule.Steps;shift++)
                {
                    ToPhase(shift);
                    if(shift==8 || shift==14 || shift==CityUpgradeSchedule.Steps)
                    {
                        var bytes=town.CaptureWork();
                        town.RestoreWork(bytes);
                        order=town.UpgradeSchedule;
                        Check(bytes.SequenceEqual(town.CaptureWork()),"receipt changed during calendar replay");
                    }
                    var shown=await Print($"chronicle-{shift:00}");
                    var name=$"chart-{shift:00}";
                    CheckAddresses(initial,shown,name,true);
                    CheckNoOverlap(shown,name);
                    Shot(name);
                }
                Check(order.Completed==oldCount+1 && order.Built.Era==5 && !saved.SequenceEqual(town.CaptureWork()),
                    "the chronology must complete a paid order");
                var snap=CityFacilitySnapshot.Capture(site,town,false);
                var exact=CityViewBuilder.MakeSite(site,town,demo.ChartSites,null,order.Built.Era,order.Built);
                Check(RegionalPassengerService.BindCorridors(exact,site),"no station survey on cold replay");
                var rebuilt=CityViewBuilder.Grow(exact,site.Name,
                    CityUpgradeDrawing.Plan(CityViewBuilder.History(site,order.Built.Era),order.Built),
                    initial.City.Site.FoundingSizes,snap.Plots,planning:snap.Districts,market:snap.Market);
                if(rebuilt.Error!=null)throw rebuilt.Error;
                CheckAddresses(initial,rebuilt,"accepted",true);
                Check(Buildings(rebuilt).SequenceEqual(Buildings(demo.CityMaps.StreetPlan(site.Key))),
                    "cold survey differs from the delivered city");
                Report($"CHRONICLE surveys=25 clock={day:F2} stock={local.Wood}/{local.Stone} reloads=3 coldRebuilt=True");
                return;
            }
            if(Mode=="WallHands")
            {
                var target=order.Target;
                order.Request(new UrbanSurvey(target.Seed,2,target.Step,target.RuralStage,target.Population,
                    target.Period,target.Periods,target.Trade,target.Form,target.Capital,roads:target.Roads));
                Check(order.Target.Era==2,"failed to commission the town wall");
                foreach(int step in new[]{4,14,17})
                {
                    ToPhase(step);
                    var current=await Print("wall-"+step);
                    CheckAddresses(accepted,current,"wall-"+step,true);
                    await CheckMasons(town,current,unit,step);
                    await CentreOn(site.Location,unit*.72f);
                }
                ToPhase(CityUpgradeSchedule.Steps);
                var finished=await Print("wall-complete");
                Check(!finished.Layout.WallWorks.Values.Any(w=>!w.Fortifying) && finished.City.Era==2,
                    "wall was still using a temporary frame after sign-off");
                return;
            }
            // The city is well outside street view for the entire first shift.
            ToPhase(5);
            var road=await Print("roads");
            Check(road.Layout.UpgradeRoads.Count>0 && delivered>local.Wood,"no funded road formation");
            Check(road.City.Graph.Encode().SequenceEqual(accepted.City.Graph.Encode()),"grading altered the working road graph");
            Check(road.City.Graph.Encode().SequenceEqual(streets),"a civic lot altered the old street graph");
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
            CheckAddresses(accepted,change,"handover",true);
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
            CheckAddresses(accepted,final,"accepted",true);
            Report($"TENDER accepted day={day:F2} wood={delivered}->{local.Wood} buildings={final.Layout.Lots.Sum(l=>l.Buildings.Count)}");
        }
    }
}
#endif
