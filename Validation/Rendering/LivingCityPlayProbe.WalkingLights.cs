// -cityMode WalkingLights. At actual painted corners, exercise both ends of
// a crossing on the same pedestrian stepping code that runs in the street.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int ValidationCensusTarget=>TargetResidents();
        internal bool ValidationStartsOnZebra(Commuter car)=>CoversZebra(car);

        internal (int spans,int cases,int invalid,int throughRail) ValidationBridgeEntries()
        {
            int cases=0,invalid=0,through=0;
            foreach(var b in plan.Layout.Bridges)
            {
                CityPoint At(double along,double side)=>b.Start+b.Axis*along+b.Axis.Perp*side;
                void Test(CityPoint a,CityPoint z,bool blocked)
                {
                    cases+=2;
                    if(EntersDeckSide(b,a,z)!=blocked)invalid++;
                    if(EntersDeckSide(b,z,a)!=blocked)invalid++;
                }
                double m=b.Length*.5,h=b.Half;
                Test(At(-1,0),At(b.Length+1,0),false);
                Test(At(m,-h-2),At(m,h+2),true);
                foreach(int sign in new[]{-1,1})
                {
                    Test(At(-2,sign*(h+2)),At(0,sign*(h-.6)),false);
                    Test(At(-1,sign*(h-.6)),At(b.Length+1,sign*(h-.6)),false);
                    Test(At(m,sign*(h+1)),At(m*.7,sign*(h+.38)),true);
                    Test(At(m,sign*(h+1)),At(m*.7,sign*(h+.9)),false);
                    var side=b.Axis.Perp*(h-.16)*sign;
                    foreach(var (x,y) in routes.ValidationWalkEdges())
                        if(CityGeometry.Intersect(new CityPoint(x.x,x.y),new CityPoint(y.x,y.y),
                            b.Start+side,b.End+side,out _,out double u) && u>.001 && u<.999)through++;
                }
            }
            return (plan.Layout.Bridges.Count,cases,invalid,through);
        }

        internal (float shift,float stop,bool clear) ValidationFirstLane(bool bus,bool stripe)
        {
            var test=new LivingCitySurface(this){crossings=new()};
            if(stripe)test.crossings.Add((new CityPoint(0,-8),new CityPoint(0,8)));
            var line=new CityStreetTransit.Line();
            line.Add(Vector2.zero);line.Add(new Vector2(90,0));line.Add(new Vector2(90,30));
            line.Add(new Vector2(-90,30));line.Add(new Vector2(-90,0));line.Add(Vector2.zero);
            var car=new Commuter {Bus=bus,Line=line};
            bool placed=test.StartInLane(car,48);
            float upstream=Mathf.Repeat(line.Length-car.S,line.Length);
            return (upstream,car.ToStop,placed && (!stripe || -car.At.x>=car.Half+2.30f) &&
                (stripe ? upstream>0 : upstream==0) && (!bus || Mathf.Abs(car.ToStop-upstream-19)<.001f));
        }

        internal void ValidationRepaintedStarts()
        {
            var line=new CityStreetTransit.Line();
            line.Add(new Vector2(-90,0));line.Add(new Vector2(90,0));
            line.Add(new Vector2(90,30));line.Add(new Vector2(-90,30));line.Add(new Vector2(-90,0));
            foreach(bool bus in new[]{false,true})
            {
                var test=new LivingCitySurface(this){crossings=new()};
                var car=new Commuter {Line=line,S=90,Bus=bus,Patrol=!bus};
                if(!test.StartInLane(car,48))throw new InvalidOperationException("missing original slot");
                test.Riders.Add(car);
                if(!bus){car.Responding=true;car.ToIncident=27;}
                var stripes=new List<(CityPoint a,CityPoint b)>();
                void Paint()
                {
                    double x=car.At.x;
                    stripes=new List<(CityPoint,CityPoint)>(stripes){(new CityPoint(x,-8),new CityPoint(x,8))};
                    test.PublishCrossings(stripes);
                }
                for(int i=1;i<=2;i++)
                {
                    Paint();
                    float back=i*(bus?6f:4.5f);
                    if(test.Riders.Count!=1 || test.Riders[0]!=car || car.S!=90-back ||
                        test.CoversZebra(car) || car.StartRoom!=18-back || car.Odometer!=0 ||
                        (bus ? car.ToStop!=19+back : car.ToIncident!=27+back))
                        throw new InvalidOperationException("paint update changed a slot, stop or incident");
                }
                float placed=car.S;
                test.PublishCrossings(new List<(CityPoint,CityPoint)>(stripes));
                if(car.S!=placed)throw new InvalidOperationException("unchanged crossing moved a vehicle");
                car.Presented=true;
                Paint();
                if(car.S!=placed || test.Riders.Count!=1)throw new InvalidOperationException("visible start jumped");
                car.Presented=false;
                car.Odometer=.1f;
                Paint();
                if(car.S!=placed || test.Riders.Count!=1)throw new InvalidOperationException("moving vehicle jumped");
            }
        }

        // A city may have all its signals in a suburb. Rebuild its complete
        // pavement in the validation scene and find the nearest real zebra.
        internal CityStreetSignals.Arm SurveyOuterSignals(Action<string> report)
        {
            var parcels=Roads.StreetMaps.Access(site.Key).Parcels;
            double extent=0;
            foreach(var n in plan.City.Graph.Nodes)
                extent=Math.Max(extent,Math.Max(Math.Abs(n.P.X),Math.Abs(n.P.Y)));
            var bed=CityStreetPaving.Bake(plan.City,plan.Layout,default,extent+20,surveyed,site.Key,null,parcels);
            var nearest=bed.Signals?.Arms.Where(a=>a.HasCrossing).OrderBy(a=>a.Centre.sqrMagnitude).FirstOrDefault();
            report($"WALK-FULL city={site.Key} radius={extent:F1}m local={bedCoverage:F1}m " +
                $"arms={bed.Signals?.Arms.Count??0} nearest={nearest?.Centre}");
            if(nearest==null)bed.SignalSurvey(plan.City.Graph,parcels,site.Key,report);
            return nearest;
        }

        // A pedestrian finishing the previous crossing is on the same
        // short refuge as a waiting walker. Exercise both directions with
        // the real queue, clock and signal setback. No backwards correction.
        internal (float close,float clearance,float advance,float step) ValidationRefuge(bool returning)
        {
            const float dt=.1f;
            var test=new LivingCitySurface(this){streetDelta=dt};
            var route=new TownCrowdRoute(new[]{new Vector2(-60,0),new Vector2(-8.35f,0),
                    new Vector2(-2.35f,0),Vector2.zero,new Vector2(12,0),new Vector2(14.35f,0),
                    new Vector2(20.35f,0),new Vector2(72,0)},TownDistrict.Trade,0,0,null,true,
                new[]{false,false,true,false,true,false,true,false},
                new[]{(0f,0f),(.275f,.275f),(.275f,.275f),(.275f,.275f),
                    (.275f,.275f),(.275f,.275f),(.275f,.275f),(.275f,.275f)});
            // The faster walker reaches the light first (1.22 and .87 m/s).
            for(int i=0;i<2;i++)test.residents.Add(new TownCrowdResident(site,i,null,route,i==0?884u:355u,false,i,2));
            float sign=returning?-1:1,edge=returning?72:60;
            float front=edge-sign*(1.18f+.16f*test.residents[0].Stride);
            float near=0,longest=0,clearance=10,step=0;
            for(int tick=0;tick<=60;tick++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                for(int i=0;i<2;i++)
                {
                    var r=test.residents[i];
                    var prior=test.walkers[i];
                    float d=front+sign*((tick*dt-r.TrafficWait)*r.Stride-.223f*i);
                    bool waiting=tick==0 || prior.Held;
                    r.Motion=waiting?TownStreetMotion.Idle:TownStreetMotion.Walk;
                    if(!waiting && tick<40 && r.SignalApproach(d,returning,out var kerb))
                        r.WaitForSignal(prior.Travel,ref d,returning,dt,kerb,prior.MakeRoom);
                    if(tick<40)clearance=Mathf.Min(clearance,sign*(edge-d));
                    if(tick>0 && tick<40)
                    {
                        float advance=sign*(d-prior.Travel);
                        if(advance<-.0001f)throw new InvalidOperationException("backwards step on a refuge");
                        step=Mathf.Max(step,advance);
                    }
                    route.SampleLocal(d,sign,out r.Position,out var dir,out _);
                    test.RememberWalker(i,r,dir*sign,d,route.SurfaceHeight(d)<.103f,false,returning,sign);
                }
                float distance=Vector2.Distance(test.residents[0].Position,test.residents[1].Position);
                near=distance<.38f ? near+dt : 0;
                longest=Mathf.Max(near,longest);
            }
            return(longest,clearance,sign*(test.walkers[0].Travel-front),step);
        }

        // At the far kerb in city 1 the walker leaving the stripe got
        // 7 mm ahead of a paused neighbour on another route. Keep that
        // measured order even when it disagrees with the census order.
        internal (float join,float clear,float released,bool continuous) ValidationKerbMerge(bool returning,bool swap)
        {
            const float dt=.1f;
            var test=new LivingCitySurface(this){streetDelta=dt};
            int lead=swap?0:1;
            float sign=returning?-1:1;
            for(int i=0;i<2;i++)
            {
                var axis=new Vector2(sign,i==lead?.06f:.11f).normalized;
                var edge=-axis*.582f;
                var way=new[]{edge-axis*30,edge-axis*8,edge,edge+axis*30};
                if(returning)Array.Reverse(way);
                var route=new TownCrowdRoute(way,TownDistrict.Housing,0,0,null,true,
                    new[]{false,false,true,false},new[]{(0f,0f),(0f,0f),(0f,0f),(0f,0f)});
                // 1.10 and .93 m/s, independent of slot.
                test.residents.Add(new TownCrowdResident(site,i,null,route,i==lead?585u:662u,false));
            }
            var waiting=new TownCrowdResident(site,2,null,test.residents[0].Route,80,false)
                {Position=new Vector2(.60f*sign,.44f),Motion=TownStreetMotion.Idle};
            test.residents.Add(waiting);
            bool ok=true,onStripe=false;
            float join=0,clear=10;
            int dry=0;
            for(int tick=0;tick<=60;tick++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                for(int i=0;i<2;i++)
                {
                    var r=test.residents[i];
                    var prior=test.walkers[i];
                    float d=30+sign*((i==lead?-.45f:.582f)+(tick*dt-r.TrafficWait)*r.Stride);
                    float progress=sign*(d-prior.Travel);
                    // Give the leader the first dry step without a crawl from behind.
                    if(dry==1 && i!=lead)ok&=Mathf.Abs(progress)<.0001f;
                    r.Motion=prior.Held || tick==0 && i!=lead?TownStreetMotion.Idle:TownStreetMotion.Walk;
                    r.Route.SampleLocal(d,sign,out r.Position,out var dir,out _);
                    bool stripe=r.Route.SurfaceHeight(d)<.103f;
                    onStripe|=stripe;
                    test.RememberWalker(i,r,dir*sign,d,stripe,false,returning,sign);
                    if(tick>0)ok&=progress>=-.0001f && progress<=r.Stride*dt+.0001f &&
                        (!prior.Crossing || !prior.Held && progress>.05f);
                }
                // The opposite queue blocks only the second walker's line.
                if(tick<26)test.RememberWalker(2,waiting,Vector2.left*sign,30,false,true,false,1);
                if(test.walkers[lead].Crossing)continue;
                float gap=sign*(test.residents[lead].Position.x-test.residents[1-lead].Position.x);
                if(dry++==0)join=gap;
                ok&=gap>0;
                // Four steps after the handoff there must be at least shoulder clearance.
                if(dry>=5)clear=Mathf.Min(clear,gap);
            }
            return(join,clear,sign*(test.walkers[1-lead].Travel-30)-.582f,ok && onStripe && dry>=5);
        }

        internal (int waits,int walks,int clears,int upstream,int wrong) ValidationSignals()
        {
            int waits=0,walks=0,clears=0,upstream=0,wrong=0;
            var test=new LivingCitySurface(this) {StreetSignals=StreetSignals};
            foreach(var a in StreetSignals.Arms)
            {
                if(!a.HasCrossing)continue;
                var route=new TownCrowdRoute(new[]{a.KerbA+a.Right*7,a.KerbA,a.KerbB,a.KerbB-a.Right*7},
                    TownDistrict.Trade,0,0,null,true,new[]{false,false,true,false},
                    new[]{(0f,0f),(.28f,.28f),(.27f,.27f),(.28f,.28f)});
                var resident=new TownCrowdResident(site,0,null,route,134,false);
                var done=new HashSet<CityStreetSignals.Pedestrian>();
                for(float t=0;t<a.Cycle+.1f;t+=.08f)
                {
                    var phase=a.Walk(t);
                    if(!done.Add(phase))continue;
                    test.streetTime=t;
                    bool stop=phase!=CityStreetSignals.Pedestrian.Green;
                    if(!stop && a.Light(t)!=CityStreetSignals.Aspect.Red)wrong++;
                    foreach(bool returning in new[]{false,true})
                    foreach(float dt in new[]{.013f,.073f,.16f})
                    foreach(float lane in new[]{-1f,1f})
                    {
                        test.streetDelta=dt;
                        float sign=returning?-1:1;
                        float edge=returning?7+a.Width:7;
                        float distance=dt*resident.Stride;
                        void Run(float from,bool wait,float line)
                        {
                            bool held=false;
                            float travel=from+distance*sign;
                            float before=travel;
                            resident.Motion=TownStreetMotion.Walk;
                            resident.TrafficWait=0;
                            route.SampleLocal(travel,lane,out resident.Position,out var dir,out var aside);
                            test.YieldToTraffic(resident,from,ref travel,lane,returning,ref dir,ref aside,ref held);
                            test.ApproachCorner(resident,from,ref travel,lane,returning,ref dir,ref aside,ref held);
                            if(held!=wait || Mathf.Abs(travel-(wait?line:before))>.0002f ||
                                (wait ? Mathf.Abs(resident.TrafficWait-dt*.5f)>.0003f : resident.TrafficWait!=0))wrong++;
                        }
                        Run(edge-sign*distance*.5f,stop,edge);
                        if(stop)waits++;else walks++;
                        Run(edge+sign*.018f,false,edge);
                        clears++;
                        float setback=edge-sign*(1.18f+.16f*resident.Stride);
                        Run(setback-sign*distance*.5f,stop,setback);
                        upstream++;
                    }
                }
                if(done.Count!=3)wrong++;
            }
            return(waits,walks,clears,upstream,wrong);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // A narrow old street has no passing-room array. Two opposing bends
        // must not turn every walker on the straight between them sideways.
        static void CheckStreetHeading()
        {
            int samples=0;
            float worst=0;
            foreach(bool modern in new[]{false,true})
            foreach(int turn in new[]{-1,1})
            foreach(int side in new[]{-1,0,1})
            foreach(bool flipped in new[]{false,true})
            {
                var path=new[]{new Vector2(-8,0),Vector2.zero,new Vector2(0,28),new Vector2(8*turn,28)};
                if(flipped)Array.Reverse(path);
                var room=modern ? new (float,float)[]{default,(.27f,.27f),(.27f,.27f),(.27f,.27f)} : null;
                var route=new TownCrowdRoute(path,TownDistrict.Trade,2f,2f,null,modern,null,room);
                float lane=side*(modern ? 1f : .72f);
                for(int j=0;j<=52;j++)
                {
                    float d=9f+.5f*j;
                    route.SampleLocal(d-.08f,lane,out var previous,out _,out _);
                    route.SampleLocal(d+.08f,lane,out var next,out _,out _);
                    route.SampleLocal(d,lane,out var at,out var facing,out _);
                    Vector2 stride=(next-previous).normalized;
                    Check(stride.sqrMagnitude>.99f && facing.sqrMagnitude>.99f,"missing street stride");
                    worst=Mathf.Max(worst,Vector2.Angle(stride,facing));
                    Check(Mathf.Abs(at.x-lane*(flipped?-1:1)*(modern?.27f:1f))<.02f,
                        "a heading correction moved a walker across the lane");
                    samples++;
                }
                foreach(float bend in new[]{8f,36f})
                {
                    route.SampleLocal(bend-.001f,lane,out _,out var from,out _);
                    route.SampleLocal(bend+.001f,lane,out _,out var to,out _);
                    Check(Vector2.Dot(from,to)>.999f,"walking direction snapped across a bend");
                }
            }
            Report($"WALK-HEADING samples={samples} worst={worst:F4}deg");
            Check(worst<.15f,"walk animation facing away from travel on a straight street");
        }

        static async Task CheckWalkingLights()
        {
            CheckStreetHeading();
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            bool testedEntry=false;
            bool streetsClear=true;
            int controlled=0;
            foreach(var target in catalogue.Sites.Where(t=>!t.Village && t.Scale>0)
                .OrderByDescending(t=>t.Population).ThenByDescending(t=>t.RiverScore).ThenBy(t=>t.Key))
            {
                if(controlled>=2)break;
                int key=target.Key;
                site=target;
                double noon=.5-target.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float span=Mathf.PI*2/app.World.Width/target.Scale;
                await CentreOn(target.Location,span*7.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Plan.Era==5 &&
                    demo.Streets.Paved && demo.Streets.ResidentCount>0,"pedestrian lights "+key,50);
                await Frames(56);
                var street=demo.Streets;
                Report($"WALK-SURVEY city={key} pop={target.Population} arms={street.StreetSignals?.Arms.Count??0}");
                if(!await FindTownSignals(target,span*7.5f))continue;
                // The camera can have left the previous pavement window
                // while the asynchronous A* survey is still running. A
                // working signal alone does not establish pedestrian access.
                bool Ready()=>demo.InStreets && street.Site?.Key==key && street.Plan?.Era==5 &&
                    street.Paved && street.StreetSignals?.Arms.Any(a=>a.HasCrossing)==true &&
                    street.ValidationPedestrianPaths?.Ready==true && street.RoutedPaths>0 &&
                    street.ResidentCount>0 && street.ResidentCount==street.ValidationCensusTarget;
                await Wait(Ready,"completed pedestrian routing at the signal "+key,75);
                Check(street.StreetSignals?.Arms.Count>=3,"missing controlled crossings at "+key);
                controlled++;
                float clock=street.WalkClock;
                var test=street.ValidationSignals();
                await Frames(6);
                await Wait(Ready,"stable graph after signal checks "+key,75);
                Report($"WALK-LIGHTS city={key} arms={street.StreetSignals.Arms.Count} hold={test.waits} green={test.walks} clear={test.clears} upstream={test.upstream} errors={test.wrong} paused={street.WalkClock==clock}");
                Check(test.wrong==0 && test.walks>0 && test.waits==2*test.walks && test.clears==3*test.walks &&
                    test.upstream==test.clears && street.WalkClock==clock,
                    "pedestrian ignored an entry signal, froze on the road or advanced under pause");
                int targetCount=street.ValidationCensusTarget;
                Report($"WALK-CENSUS city={key} population={target.Population} planned={targetCount} active={street.ResidentCount}");
                if(!testedEntry)
                {
                    CheckDoorVisits(street);
                    foreach(bool returning in new[]{false,true})
                    {
                        var refuge=street.ValidationRefuge(returning);
                        Report($"REFUGE reverse={returning} close={refuge.close:F2}s kerb={refuge.clearance:F3}m "+
                            $"step={refuge.step:F3}m release={refuge.advance:F2}m");
                        Check(refuge.close<3 && refuge.clearance>=.8499f && refuge.step<=.0701f && refuge.advance>1.6f,
                            "compressed queue failed to clear behind the signal or enter on green");
                    }
                    foreach(bool returning in new[]{false,true})
                    foreach(bool swap in new[]{false,true})
                    {
                        var merge=street.ValidationKerbMerge(returning,swap);
                        Report($"KERB-MERGE reverse={returning} swap={swap} join={merge.join:F4}m "+
                            $"clear={merge.clear:F3}m release={merge.released:F2}m continuous={merge.continuous}");
                        Check(merge.join>.005f && merge.join<.009f && merge.continuous &&
                            merge.clear>=.38f && merge.released>1.5f,
                            "a walker stopped on the stripe, crept into a leader or failed to clear the merge");
                    }
                    foreach(bool mirror in new[]{false,true})
                    {
                        var queue=street.ValidationTangledQueue(mirror);
                        Report($"MERGE mirror={mirror} close={queue.close:F2}s step={queue.step:F3}m clear={queue.clearance:F3}m");
                        Check(queue.close<3 && queue.step<.40f && queue.clearance>=.38f,
                            "merging pedestrians pinned each other against a red queue");
                    }
                    foreach(bool bus in new[]{false,true})
                    foreach(bool reverse in new[]{false,true})
                    {
                        var far=street.ValidationFarLane(bus,reverse);
                        Report($"FAR-LANE bus={bus} reverse={reverse} held={far.held} kept={far.clear} released={far.released}");
                        Check(far.held && far.clear && far.released,"a driver or walker failed to see the far lane");
                    }
                    foreach(bool bus in new[]{false,true})
                    foreach(bool stripe in new[]{false,true})
                    {
                        var lane=street.ValidationFirstLane(bus,stripe);
                        Report($"FIRST-LANE bus={bus} stripe={stripe} shift={lane.shift:F2}m stop={lane.stop:F2}m clear={lane.clear}");
                        Check(lane.clear,"vehicle opened on a stripe or changed the first boarding location");
                    }
                    street.ValidationRepaintedStarts();
                    Report("FIRST-REPAINT hidden, seen, moving, bus, patrol and repeated sheets PASS");
                    testedEntry=true;
                }
                foreach(var car in street.Riders)
                    if(car.Odometer==0)
                        Check(!street.ValidationStartsOnZebra(car),$"vehicle started on a zebra in city {key} at {car.At}, station {car.S:F2}");
                var bridge=street.ValidationBridgeEntries();
                Report($"WALK-RAIL city={key} spans={bridge.spans} tests={bridge.cases} failed={bridge.invalid} piercings={bridge.throughRail}");
                Check(bridge.invalid==0 && bridge.throughRail==0,"a walk arrived through a bridge parapet or missed a bank");
                streetsClear&=SampleFootTraffic("live-"+key,street,Mathf.PI*2/app.World.Width,expected:targetCount);
            }
            Check(controlled>=2,"fewer than two cities have working controlled crossings");
            Check(streetsClear,"a newly generated street lost walkers or failed the crossing checks");
        }
    }
}
#endif
