using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void Freight()
    {
        checks=0;
        GameData.Folder = DataFolder(); RuleData.Load(); WorldLaws.Reset();
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        var map=RoadMap("Loading docks");
        var w=new EmpireWorld(map,901); w.Activate();
        var realm=RoadRealm(w,31,15,"丰城");
        var a=realm.Capital;
        var b=WorldOps.FoundCity(w,map.Index(41,15),realm,"南浦");
        for(int x=32;x<=36;x++) WorldOps.ClaimTile(w,a,map.Index(x,15));
        for(int x=40;x>=37;x--) WorldOps.ClaimTile(w,b,map.Index(x,15));
        a.Population=b.Population=200;
        RoadFrames(new EmpireRunner(w,0),0,96);
        var keys=(a.Key,b.Key);
        Check(RoadNetwork.PlanOf(keys)?.tiles.Count>=2,"planned test corridor");
        var harvest=FlatHarvestResources.Of(map);
        var start=harvest.CityStock(a.Id);
        var end=harvest.CityStock(b.Id);
        start.Wood=6; end.Wood=40; start.Grain=34; end.Grain=8;
        var scheduler=new FreightService();
        var attach=new List<OverlandDispatch>();
        scheduler.Poll(w,1,attach);
        Check(attach.Count==0 && end.Wood==40,"unbuilt plan cannot book freight");
        RoadBuildingSystem.ConnectByPower(a,b,out int built);
        Check(built==1,"funded road is open");
        scheduler.Poll(w,0,attach);
        Check(attach.Count==0 && end.Wood==40,"pause cannot create freight");
        start.Grain=11;
        for(int i=0;i<60;i++) scheduler.Poll(w,.1f,attach);
        Check(attach.Count==1 && w.OverlandDispatches.Single()==attach[0],"a funded road books one waybill without a camera");
        var d=attach[0];
        var units=d.Payload.Wood;
        Check(units>0 && end.Wood+units==40 && start.Wood==6 && d.FromCityId==b.Id &&
            d.Stop==FreightStop.Loading && d.LinkProgress==1 && d.LoadFraction==0,"reverse consignment leaves stock once");
        var caption=d.MapCaption();
        Check(caption.Contains("装货") && caption.Contains("木材") && ReferenceEquals(caption,d.MapCaption()),"stable stage caption");
        void Step(float seconds) => OverlandEconomyDirector.TickDispatch(w,d,seconds,1f);
        void RoundTrip(string checkpoint)
        {
            var bytes=EmpireSave.Encode(w,12);
            var copy=EmpireSave.Decode(bytes,map);
            var q=copy.OverlandDispatches.Single();
            Check(bytes.SequenceEqual(EmpireSave.Encode(copy,12)) && q.Stop==d.Stop && q.LoadFraction==d.LoadFraction &&
                q.LinkProgress==d.LinkProgress && q.Payload.TotalUnits==d.Payload.TotalUnits,checkpoint+" v12 handoff");
            // A parked map icon can still point to the other incarnation of
            // a hired driver's manifest. Numeric ids survive every reload.
            var retired=EmpireSave.Decode(bytes,map).OverlandDispatches.Single();
            var counters=(start.Wood,end.Wood,start.Grain,end.Grain);
            OverlandEconomyDirector.TickDispatch(w,q,q.TravelDurationSeconds+1,1);
            OverlandEconomyDirector.AbortForSiegeBlockade(w,retired);
            Check(!retired.IsFinished && q.Progress==d.Progress && w.OverlandDispatches.Single()==d &&
                counters==(start.Wood,end.Wood,start.Grain,end.Grain),
                $"{checkpoint} stale cart settled or refunded against the active ledger; {counters} to {(start.Wood,end.Wood,start.Grain,end.Grain)}");
        }
        float leg=d.TravelDurationSeconds, handling=d.HandlingFraction*leg;
        Step(handling*.5f);
        Check(d.LinkProgress==1 && Math.Abs(d.LoadFraction-.5f)<1e-5f,"half loaded, still at warehouse");
        RoundTrip("loading");
        float mark=d.Progress;
        Step(0); Step(float.NaN); Step(float.PositiveInfinity);
        Check(d.Progress==mark,"invalid delta must leave cargo untouched");
        Step(leg*.5f-handling*.5f);
        Check(d.Stop==FreightStop.OnRoad && Math.Abs(d.LinkProgress-.5f)<1e-5f && d.LoadFraction==1,"mid-road full load");
        RoundTrip("on road");
        Step(leg*.5f-handling*.5f);
        Check(d.Stop==FreightStop.Unloading && d.LinkProgress==0 && start.Wood==6 &&
            Math.Abs(d.LoadFraction-.5f)<.0001f && d.MapCaption().Contains("卸货"),"unloading precedes settlement");
        RoundTrip("unloading");
        start.Grain=34;
        Step(handling*.5f+.001f);
        Check(d.DestinationSettled && !d.HomeSettled && start.Wood==6+units && d.OutboundCargo.IsEmpty &&
            d.Payload.Grain>0 && d.Payload.Grain+start.Grain==34 && d.Stop==FreightStop.Loading,"return procurement is a second physical pickup");
        RoundTrip("returning");
        int purchased=d.Payload.Grain;
        Step(leg+.1f); Step(leg);
        Check(d.IsFinished && d.HomeSettled && w.OverlandDispatches.Count==0 && start.Wood+end.Wood==46 &&
            start.Grain+end.Grain==42 && end.Grain==8+purchased,"both deliveries conserved and idempotent");
        start.Wood=45; end.Wood=0; start.Grain=10; end.Grain=10;
        attach.Clear();
        for(int i=0;i<60;i++) scheduler.Poll(w,.1f,attach);
        d=attach.Single(); Step(d.TravelDurationSeconds*.985f);
        OverlandEconomyDirector.AbortForSiegeBlockade(w,d);
        OverlandEconomyDirector.AbortForSiegeBlockade(w,d);
        Check(start.Wood==45 && end.Wood==0 && w.OverlandDispatches.Count==0,"cancel at loading dock returns goods exactly once");
        OverlandDispatch Book(EmpireWorld book,bool onlyCargo=false) =>
            OverlandEconomyDirector.TryCreateDemandDispatch(book,a.Id,false,a.Name,a.Id,realm.Name,"Huaxia",
                b.Id,false,b.Name,b.Id,realm.Name,"Huaxia",18,onlyCargo);
        d=Book(w);
        Check(d!=null && d.IsFreight && d.Payload.Wood>0,"open a manifest before switching campaigns");
        var duplicate=EmpireSave.Decode(EmpireSave.Encode(w,12),map);
        var shadow=duplicate.OverlandDispatches.Single();
        int sent=d.Payload.Wood, waiting=start.Wood;
        void RejectStale(EmpireWorld ledger,OverlandDispatch old,string where)
        {
            OverlandEconomyDirector.TickDispatch(ledger,old,.3f,2);
            OverlandEconomyDirector.TickDispatch(ledger,old,100,2);
            OverlandEconomyDirector.AbortForSiegeBlockade(ledger,old);
            Check(old.Progress==0 && old.RoadSpeedMultiplier==1 && !old.IsFinished && old.Payload.Wood==sent &&
                waiting==start.Wood && end.Wood==0 && ledger.OverlandDispatches.Count==1,
                where+" wrote to the wrong campaign, stock or projected vehicle");
        }
        RejectStale(duplicate,shadow,"decoding before activation");
        RejectStale(w,shadow,"foreign pointer before world swap");
        OverlandEconomyDirector.AbortForSiegeBlockade(null,d);
        Check(!d.IsFinished && d.Payload.Wood==sent,"a missing campaign cannot remove unsettled cargo");
        duplicate.Activate();
        RejectStale(w,d,"parked campaign");
        RejectStale(duplicate,d,"old cart on a new ledger");
        Check(Book(w)==null && start.Wood==waiting,"a parked campaign cannot open a new waybill");
        w.Activate();
        RejectStale(duplicate,shadow,"retired copy");
        RejectStale(w,shadow,"retired pointer");
        Step(100); Step(100);
        Check(d.IsFinished && start.Wood==waiting && end.Wood==sent && start.Wood+end.Wood==45 &&
            w.OverlandDispatches.Count==0,"reactivating the original campaign settles its own cart once");
        start.Wood=end.Wood=10;
        a.Population=420; b.Population=120;
        Check(Book(w,true)==null && a.Population==420,"a freight-only pass cannot dispatch migrant families");
        d=Book(w);
        Check(d?.Kind==OverlandDispatchKind.PopulationMigration,"open a passenger trip");
        var saved=EmpireSave.Encode(w,12);
        var passenger=EmpireSave.Decode(saved,map).OverlandDispatches.Single();
        var reversal=EmpireSave.Decode(saved,map).OverlandDispatches.Single();
        OverlandEconomyDirector.TickDispatch(w,passenger,100,1);
        OverlandEconomyDirector.AbortForSiegeBlockade(w,reversal);
        Check(a.Population+d.MigrantsCount==420 && b.Population==120 &&
            !passenger.IsFinished && !reversal.IsFinished,"queued families cannot arrive or return twice through stale map icons");
        Step(100);
        Check(d.IsFinished && b.Population==120+d.MigrantsCount && a.Population+b.Population==540,
            "a real passenger trip survives the same checks");
        CheckFreightRosters();
        Console.WriteLine($"Freight: {checks} checks, {units} timber outbound, {purchased} grain inbound. Legacy v1–18 and crew v19 roundtrips; no camera needed.");
    }
}
