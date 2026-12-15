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
        CheckFreightRosters();
        Console.WriteLine($"Freight: {checks} checks, {units} timber outbound, {purchased} grain inbound. Legacy v1–18 and crew v19 roundtrips; no camera needed.");
    }
}
