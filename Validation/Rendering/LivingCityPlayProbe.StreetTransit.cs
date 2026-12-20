// -cityMode StreetTransit. Two served towns exercise a compact shuttle and a
// multi-stop route. Timetables, right-of-way and walking are all live.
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
        // A short shuttle still has to complete its loop by 130 seconds.
        // Larger circuits may take a full turn-speed lap plus one passenger
        // exchange, departure and braking period per surveyed stop.
        internal static int TransitDeadline(Commuter bus,float dt)
        {
            float exchange=Dwell+BusCruise/TrafficAcceleration+BusCruise/StopDeceleration;
            float circuit=bus.Line.Length/TurnCruise+bus.Line.Stops.Count*exchange;
            return Mathf.Max(1300,Mathf.CeilToInt(circuit/dt));
        }

        internal (int guides,int pads,int bridges,int cycle) ValidationStreetPaintCounts()
        {
            var surface=ValidationWalkSurface();
            try
            {
                var attrs=new List<Vector4>();
                surface.GetUVs(2,attrs);
                int guides=0,pads=0,bridges=0,cycle=0;
                var tags=surface.uv2;
                for(int i=0;i<attrs.Count;++i)
                {
                    var m=attrs[i];
                    if(m.w>0 && m.w<.5f)
                    {
                        if(tags[i].x!=7 || m.w<.08f || tags[i].y<-.01f || tags[i].y>10*m.w+.01f)
                            throw new InvalidOperationException("guide outside concrete footway");
                        ++guides;
                        if(m.y>0 || m.z>0)++pads;
                    }
                    if(m.w==1.25f || m.w==2.25f)bridges++;
                    if(tags[i].x==12 && m.w>=.5f && CityStreetTransit.CycleWidth(m.x,StreetClass.Arterial)>0)cycle++;
                }
                return(guides,pads,bridges,cycle);
            }
            finally{UnityEngine.Object.Destroy(surface);}
        }

        internal (int stops,int covers,int seats,int flags,int bays) ValidationServices()
        {
            int covers=0,seats=0,flags=0,bays=0;
            foreach(var p in platforms)
            {
                var curb=p.Stop;
                p.Bus.Line.Sample(curb.At,out var station,out var forward);
                if(!p.Bus.Bus || !Riders.Contains(p.Bus) || Vector2.Distance(curb.Lane,station)>.02f ||
                    Vector2.Dot(forward,curb.Ahead)<.997f)
                    throw new InvalidOperationException("platform is not on the route");
                if(p.Mast)
                {
                    ++flags;
                    if(Mathf.Abs(p.Flag.y-.101f)>.003f || (p.Flag-Platform.Point(curb.Door)).magnitude<1)
                        throw new InvalidOperationException("floating stop or pole in bus door");
                }
                if(p.Shelter)
                {
                    ++covers;
                    float side=Vector2.Dot(new Vector2(p.Back.x,p.Back.z)-curb.Kerb,curb.Right);
                    if(side<.5f*curb.Width+.23f || !transit.BoardingPath(curb))
                        throw new InvalidOperationException("shelter obstructs the footway");
                    foreach(var lamp in visibleLights)
                    {
                        var at=Quaternion.Inverse(p.Turn)*(lamp.Pole-p.Back);
                        if(at.x>=-1.88f && at.x<=.4f && Mathf.Abs(at.z)<1.61f)
                            throw new InvalidOperationException("lamp through the shelter roof");
                    }
                }
                if(p.Seat)seats++;
                if(p.Bay)bays++;
            }
            return(platforms.Count,covers,seats,flags,bays);
        }
        internal bool ValidationCovered(Commuter c)=>Covered(c);
        internal string ValidationPlatformText()
        {
            foreach(var p in platforms)
            {
                if(!p.Shelter || !frame.Visible(p.Back,1))continue;
                var cursor=frame.Screen(p.Back+Vector3.up*(PavementY+2.66f-p.Back.y));
                if(PlatformAt(cursor,out var text))return text;
            }
            return "";
        }
        // A full-service route can change with the street survey. Replay
        // the conflict scenarios independently of the generated stop order.
        internal string ValidationRightOfWay()
        {
            float closest=float.PositiveInfinity,slowest=0;
            int crossings=0,merges=0,turns=0;
            foreach(bool bus in new[]{false,true})
            foreach(bool reverse in new[]{false,true})
            foreach(float dt in new[]{.05f,.16f})
            {
                var test=new LivingCitySurface(this){site=site,streetDelta=dt,plan=new CityViewResult{Layout=new CityLayout()}};
                var line=new CityStreetTransit.Line();
                line.Add(new Vector2(-120,0));line.Add(new Vector2(120,0));line.Add(new Vector2(-120,0));
                var car=new Commuter{Bus=bus,Line=line,S=bus?113:114,ToStop=300};
                line.Sample(car.S,out car.At,out car.Dir);
                test.Riders.Add(car);
                var route=new TownCrowdRoute(new[]{new Vector2(0,-128),new Vector2(0,-8),new Vector2(0,8),new Vector2(0,128)},
                    TownDistrict.Housing,0,0,null,true,new[]{false,false,true,false},
                    new[]{(0f,0f),(.275f,.275f),(.275f,.275f),(.275f,.275f)});
                for(int i=0;i<24;i++)test.residents.Add(new TownCrowdResident(site,i,null,route,81,false));
                float lane=reverse?-1:1;
                int arrived=0;
                for(float t=0;t<36;t+=dt)
                {
                    test.streetTime=t;
                    test.QueueOnStreet();
                    test.ClearWalkers();
                    arrived=0;
                    for(int i=0;i<test.residents.Count;i++)
                    {
                        var r=test.residents[i];
                        float travel=123-i*1.91f+(t-r.TrafficWait)*r.Stride;
                        if(reverse)travel=route.Length-travel;
                        bool held=test.walkers[i].Held;
                        r.Motion=held?TownStreetMotion.Idle:TownStreetMotion.Walk;
                        route.SampleLocal(travel,lane,out r.Position,out var dir,out var side);
                        test.YieldToTraffic(r,test.walkers[i].Travel,ref travel,lane,reverse,ref dir,ref side,ref held);
                        bool stripe=route.SurfaceHeight(travel)<.103f;
                        if(stripe && held)throw new InvalidOperationException("stopped a walker on the stripe");
                        test.RememberWalker(i,r,dir*lane,travel,stripe,false,reverse,lane);
                        test.walkers[i].InView=true;
                        if((reverse?route.Length-travel:travel)>136)arrived++;
                    }
                    test.TickCommute(dt);
                    foreach(var r in test.residents)closest=Mathf.Min(closest,test.ValidationVehicleGap(r.Position));
                    if(car.At.x<=car.Half+2 || arrived<5)continue;
                    slowest=Mathf.Max(slowest,t);
                    crossings++;
                    break;
                }
                if(car.At.x<=car.Half+2 || arrived<5 || closest<.2f || test.TrafficYields==0)
                    throw new InvalidOperationException($"continuous foot traffic bus={bus} reverse={reverse} passed={arrived} gap={closest:F2}");

                // A shallow crossing between the two straight legs of one
                // circuit. Reversing the agent update order must be safe too.
                test.residents.Clear();
                test.ClearWalkers();
                test.Riders.Clear();
                line=new CityStreetTransit.Line();
                var a=new Vector2(-.20146f,.97950f).normalized*74;
                var b=new Vector2(-.2340f,-.97224f).normalized*74;
                line.Add(-a);line.Add(a);line.Add(-b);line.Add(b);line.Add(-a);
                float back=3*74+(a+b).magnitude;
                var lead=new Commuter{Bus=bus,Line=line,S=74-17,ToStop=300};
                var other=new Commuter{Line=line,S=back-15};
                line.Sample(lead.S,out lead.At,out lead.Dir);
                line.Sample(other.S,out other.At,out other.Dir);
                test.Riders.Add(lead);test.Riders.Add(other);
                if(reverse)test.Riders.Reverse();
                for(float t=0;t<15;t+=dt)
                {
                    test.TickCommute(dt);
                    if(Overlaps(lead,lead.At,lead.Dir,other))throw new InvalidOperationException("overlapping return leg");
                    if(lead.S<=74+13 || other.S<=back+13)continue;
                    merges++;
                    break;
                }
                if(merges!=crossings)throw new InvalidOperationException("locked opposing approaches");

                // Sampled turn between two passes of the same junction.
                // Three vehicles used to meet nose to tail across both arms.
                test.Riders.Clear();
                var point=new Vector2(-39.525f,219.07f);
                var inbound=new Vector2(-.20146f,.9795f).normalized;
                line=new CityStreetTransit.Line();
                foreach(var p in new[]{point-inbound*80,point+inbound*1.4f,
                    new Vector2(-40.056f,221.188f),new Vector2(-40.364f,221.443f),new Vector2(-40.93f,221.611f),
                    new Vector2(-41.508f,221.35f),new Vector2(-43.72f,220.63f),new Vector2(-44.14f,220.19f),
                    new Vector2(-44.14f,219.45f),new Vector2(-44.03f,219.07f),new Vector2(-43.463f,219.07f),
                    point+new Vector2(80,0),point+new Vector2(80,-80),point-inbound*80})line.Add(p);
                for(int k=0;k<3;k++)
                {
                    var vehicle=new Commuter{Bus=bus && k==1,Line=line,S=76-k*11,ToStop=300};
                    line.Sample(vehicle.S,out vehicle.At,out vehicle.Dir);
                    test.Riders.Add(vehicle);
                }
                if(reverse)test.Riders.Reverse();
                for(float t=0;t<24;t+=dt)
                {
                    test.TickCommute(dt);
                    foreach(var vehicle in test.Riders)
                    foreach(var peer in test.Riders)
                        if(vehicle!=peer && Overlaps(vehicle,vehicle.At,vehicle.Dir,peer))
                            throw new InvalidOperationException("overlap on return turn");
                    if(test.Riders.Exists(r=>r.S<=100))continue;
                    turns++;
                    break;
                }
                if(turns!=crossings)throw new InvalidOperationException("locked turn between two passes");
            }
            return $"GIVE WAY pedestrian flows={crossings} gap={closest:F2}m cleared={slowest:F2}s conflicting returns={merges} turns={turns} joins={ValidationInterline()}";
        }

        int ValidationInterline()
        {
            int passed=0;
            void Replay(CityStreetTransit.Line loop,float a,CityStreetTransit.Line branch,float b,string label)
            {
                loop.Meet(branch);
                if(loop.Crossings.Count!=1 || branch.Crossings.Count!=1)
                    throw new InvalidOperationException($"missing or double crossing on {label}");
                foreach(bool firstBus in new[]{false,true})
                foreach(bool secondBus in new[]{false,true})
                foreach(bool reverse in new[]{false,true})
                foreach(float dt in new[]{.05f,.16f})
                {
                    var test=new LivingCitySurface(this){site=site,streetDelta=dt,plan=new CityViewResult{Layout=new CityLayout()}};
                    var lead=new Commuter{Line=loop,Bus=firstBus,S=a-22,Speed=BusCruise,ToStop=300};
                    var peer=new Commuter{Line=branch,Bus=secondBus,S=b-22,Speed=BusCruise,ToStop=300};
                    loop.Sample(lead.S,out lead.At,out lead.Dir);
                    branch.Sample(peer.S,out peer.At,out peer.Dir);
                    test.Riders.Add(lead);test.Riders.Add(peer);
                    if(reverse)test.Riders.Reverse();
                    for(float t=0;t<16;t+=dt)
                    {
                        test.streetTime=t;
                        test.TickCommute(dt);
                        if(Overlaps(lead,lead.At,lead.Dir,peer))throw new InvalidOperationException($"routes collided on {label}");
                        if(lead.Odometer>38 && peer.Odometer>38)break;
                    }
                    if(lead.Odometer<=38 || peer.Odometer<=38)
                        throw new InvalidOperationException($"locked on {label} buses={firstBus}/{secondBus} reverse={reverse} dt={dt}");
                    passed++;
                }
            }

            // The loop closes at the crossing. The second route can have
            // either a sample there or an uninterrupted straight leg.
            var origin=new Vector2(-39.525f,219.07f);
            float angle=75*Mathf.Deg2Rad;
            var along=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*74;
            var across=new Vector2(-along.y,along.x);
            foreach(bool split in new[]{false,true})
            {
                var loop=new CityStreetTransit.Line();
                foreach(var p in new[]{origin,origin+along,origin+along+2*across,
                    origin-along+2*across,origin-along,origin})loop.Add(p);
                var branch=new CityStreetTransit.Line();
                branch.Add(origin-across);
                if(split)branch.Add(origin);
                branch.Add(origin+across);
                Replay(loop,loop.Length,branch,74,$"route seam split={split}");
                if(Vector2.Distance(loop.Crossings[0].Point,origin)>.001f)
                    throw new InvalidOperationException("displaced crossing at route seam");
            }

            // Positions, tangents and 0.4/1.6 m samples from two queues
            // in town 15. Extend the surveyed approaches for the run-up.
            static CityStreetTransit.Line Bend(Vector2 p,Vector2 dir,Vector2 mid,Vector2 q,Vector2 exit)
            {
                var line=new CityStreetTransit.Line();
                line.Add(p-dir.normalized*64);
                line.Add(p);line.Add(mid);line.Add(q);
                line.Add(q+exit.normalized*64);
                return line;
            }
            Replay(Bend(new(-9.289f,-5.325f),new(.965f,.263f),new(-8.91f,-5.2f),new(-7.828f,-4.69f),new(.843f,.539f)),64,
                Bend(new(-5.115f,-5.472f),new(-.639f,.769f),new(-5.37f,-5.164f),new(-6.229f,-4.327f),new(-.756f,.654f)),64,
                "opposing turns");
            Replay(Bend(new(-59.232f,-5.772f),new(1,.005f),new(-58.832f,-5.77f),new(-57.632f,-5.764f),new(1,.005f)),64,
                Bend(new(-55.265f,-3.127f),new(-.679f,-.734f),new(-55.529f,-3.428f),new(-56.245f,-4.389f),new(-.54f,-.842f)),64,
                "turn across a straight");
            return passed;
        }

        internal string ValidationHold(Commuter car)
        {
            if(car.Wait>0)return "boarding";
            if(CrossingRoom(car)<.4f)return "junction";
            if(car.Line.SignalRoom(StreetSignals,streetTime,car.S+car.Half,car.Speed)<.4f)return "signal";
            car.Line.Sample(car.S+1.6f,out var next,out var axis);
            if(PedestrianAhead(next,axis,car.Half,car.Width))return "walkers";
            return Obstructed(car,next,axis,false)?"traffic":"moving";
        }

        internal string ValidationQueue(Commuter lead)
        {
            var line=new System.Text.StringBuilder();
            var seen=new HashSet<Commuter>();
            void Trace(Commuter car)
            {
                if(!seen.Add(car))return;
                int id=Riders.IndexOf(car);
                float signal=car.Line.SignalRoom(StreetSignals,streetTime,car.S+car.Half,car.Speed);
                line.Append($" #{id} route={car.Route} bus={car.Bus} s={car.S:F3} at={car.At:F3} dir={car.Dir:F3} " +
                    $"speed={car.Speed:F2} wait={car.Wait:F2} signal={signal:F2} status={ValidationHold(car)} "+
                    $"cross={CrossingRoom(car):F2} pedestrianWait={car.PedestrianWait:F2} stripeTime={car.StripeTime:F2}");
                var next=new List<Commuter>();
                foreach(float d in new[]{.03f,.40f,1.60f})
                {
                    car.Line.Sample(car.S+d,out var pos,out var axis);
                    line.Append($" +{d:F2}={pos:F3}/{axis:F3}");
                    if(GateEntry(car.At,pos,car.Half+.18f))line.Append(" gate");
                    if(PedestrianAhead(pos,axis,car.Half,car.Width))
                    {
                        for(int z=0;z<zebraCount;z++)
                        {
                            var (a,b,k)=zebraSteps[z];
                            if(!walkers[k].InView || !AcrossVehicle(a,b,pos,axis,0,
                                car.Half+2.30f+TownCrowdRoute.LaneWidth,car.Width+.38f))continue;
                            var w=walkers[k];
                            line.Append($" zebra={k} {w.Point:F2} {a:F2}>{b:F2} in={w.Crossing} signal={StreetSignals?.FindWalk(a,b)!=null}");
                        }
                        for(int k=0;k<residents.Count;k++)
                        {
                            var w=walkers[k];
                            if(!w.InView || !w.Walking)continue;
                            var offset=w.Point-pos;
                            float f=Vector2.Dot(offset,axis);
                            if(f>0 && f<car.Half+1.15f && Mathf.Abs(offset.x*axis.y-offset.y*axis.x)<car.Width+.38f)
                                line.Append($" foot={k} {w.Point:F2}");
                        }
                    }
                    if(ServingRail && rail.Crossing(pos,car.Half+car.Width+.72f))line.Append(" rail");
                    foreach(var other in Riders)
                    {
                        if(other==car)continue;
                        bool collision=Overlaps(car,pos,axis,other);
                        bool same=car.Line==other.Line;
                        float gap=same?Mathf.Repeat(other.S-car.S,car.Line.Length):Vector2.Distance(car.At,other.At);
                        if(!collision && (!same || gap>18+d || d<1.5f))continue;
                        line.Append($" ->{Riders.IndexOf(other)} {(same?"gap":"distance")}={gap:F1} overlaps={collision}");
                        if(!next.Contains(other))next.Add(other);
                    }
                    foreach(var truck in vehicles)
                    {
                        var delta=new Vector2(truck.centre.x-pos.x,truck.centre.z-pos.y);
                        if(Mathf.Abs(Vector2.Dot(delta,axis))<car.Half+3.1f &&
                            Mathf.Abs(delta.x*axis.y-delta.y*axis.x)<2.22f)line.Append($" freight={truck.centre:F3}");
                    }
                }
                foreach(var other in next)Trace(other);
            }
            Trace(lead);
            return line.ToString();
        }

        static int VerifyLine(CityMetroService.Line line,int station)
        {
            var prev=line.At(station,0,true);
            int moves=0,stops=0;
            int bound=(int)Math.Ceiling(line.Period*10);
            for(int k=1;k<=bound;k++)
            {
                var sample=line.At(station,k*.2,true);
                if(sample.Travel<CityStreetRail.HalfTrain && sample.Travel>.3f)moves++;
                if(sample.Doors && !prev.Doors)stops++;
                if(sample.Doors && (sample.Travel>.001f || sample.Pause>CityStreetRail.StationDwell) ||
                    Math.Abs(sample.Travel-prev.Travel)>3.29f ||
                    sample.Departures-prev.Departures!=(prev.Doors&&!sample.Doors?1:0) ||
                    Math.Abs(prev.Passengers-sample.Passengers)>1 || sample.Passengers<1 ||
                    sample.Passengers!=line.At((station+1)%line.Count,k*.2,true).Passengers)
                    throw new InvalidOperationException("discontinuous approach or independent platform clocks");
                prev=sample;
            }
            if(moves<4 || stops<2)throw new InvalidOperationException("missing approach, departure or return");
            return bound;
        }

        internal (Mesh model,Vector3 focus,string data) ValidationTransfer(CityViewResult result)
        {
            var probe=new LivingCitySurface(this){site=site,plan=result,family=family};
            var access=new CityStreetAccess(result.City,result.Layout,CityMapRaster.Extent(result.City));
            probe.rail=new CityStreetRail(result.City,access.Parcels);
            var lines=result.City.Chronicle.Transit;
            if(lines.Count==0 && !probe.ServingRail)
                throw new InvalidOperationException("terminal has no continuous tracks or platform");
            probe.IndexLots();
            var choices=result.Layout.Lots.SelectMany(l=>l.Buildings).Where(probe.MetroEntrance).ToList();
            if(choices.Count==0)throw new InvalidOperationException("no served transfer hall in the large district");
            var b=choices.First();
            var railway=probe.rail;
            probe.rail=null;
            string service;
            if(lines.Count>0)
            {
                int samples=0;
                double maxWalk=0;
                var numbered=new HashSet<int>();
                var stations=new HashSet<CityPoint>();
                foreach(var hall in choices)
                {
                    var call=probe.MetroAt(hall);
                    var platform=probe.metro.For(hall);
                    if(!call.Linked || !call.Active || !probe.MetroEntrance(hall) || !HasInterior(hall) ||
                        platform==null || platform.Walk>CityMetroService.WalkLimit || !stations.Add(platform.Point) ||
                        !lines[call.Line-1][call.Station].Equals(platform.Point) ||
                        probe.ProgramOf(hall,2)==CityInteriorUse.Metro || hall.Construction!=0)
                        throw new InvalidOperationException("metro not linked to a unique surveyed stop");
                    maxWalk=Math.Max(maxWalk,platform.Walk);
                    numbered.Add(call.Line);
                    samples+=VerifyLine(platform.Route,platform.Station);
                }
                if(numbered.Count!=lines.Count)throw new InvalidOperationException("no accessible hall on one or more lines");
                probe.InteriorMinuteOverride=299;
                var night=probe.MetroAt(b);
                probe.InteriorMinuteOverride=300;
                if(!night.Linked || night.Active || night.Doors || night.Passengers!=0 || !probe.MetroAt(b).Active)
                    throw new InvalidOperationException("unserved midnight or missing 05:00 service");
                service=$"metro lines={numbered.Count} stops={result.City.Chronicle.Stops.Count}, "+
                    $"longest walk={maxWalk:F1}m timetable={samples}";
            }
            else
            {
                if(probe.MetroEntrance(b) || probe.MetroAt(b).Linked || result.City.Station is not CityPoint node ||
                    (node-b.Centre).Length>185)
                    throw new InvalidOperationException("unserved station still shows a transfer sign");
                service=$"rail distance={(node-b.Centre).Length:F2}m";
            }
            probe.rail=railway;
            if(probe.ProgramOf(b,1)!=CityInteriorUse.Metro || !HasInterior(b) ||
                probe.ProgramOf(b,2)==CityInteriorUse.Metro || b.Construction!=0)
                throw new InvalidOperationException("metro sign does not match ground-floor service");
            var style=CityModernModels.StyleOf(family);
            var plain=new CityLandmarkSpec(b,2,0,2,style,false);
            int line=probe.MetroAt(b).Line;
            var served=new CityLandmarkSpec(b,2,0,2,style,false,true,line);
            if(served.Key==plain.Key || !served.Lower(0).Metro ||
                served.Lower(0).Line!=line || served.Key==new CityLandmarkSpec(b,2,0,2,style,false,true,line+1).Key ||
                served.Lower(0).Key==plain.Lower(0).Key || new CityLandmarkSpec(b,2,0,2,style,true,true).Metro)
                throw new InvalidOperationException("station mesh key collision across eras or detail levels");
            var mesh=new CityLandmarkGeometry(served).Build(false);
            if(mesh.bounds.size.x>served.Width+.025f || mesh.bounds.size.z>served.Depth+.025f || mesh.bounds.min.y<-.001f)
                throw new InvalidOperationException("metro exceeded the legal lot");
            return(mesh,new Vector3(0,1.7f,-served.Depth*.5f+.13f),
                $"transfer halls={choices.Count}, {service}, ground floor={probe.ProgramOf(b,1)}, "+
                $"above={probe.ProgramOf(b,2)}, parcel={b.Kind} {served.Width}x{served.Depth}, LOD keys distinct");
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckStreetTransit()
        {
            var original=site;
            int era=CityMapLayer.PreviewEra;
            double oldDay=app.World.Day;
            var catalog=new TownSiteCatalog(demo.Empire);
            catalog.Refresh();
            float angle=Mathf.PI*2/app.World.Width;
            app.SetFieldSaveTestPause(true);
            var survey=Task.Run(MakeLandmarkSurvey);
            int shelters=0,bays=0,stops=0,wipers=0,boarded=0,tooltip=0;
            try
            {
                CityMapLayer.PreviewEra=5;
                int tested=0;
                foreach(var candidate in catalog.Sites.Where(t=>!t.Village && t.Scale>0 && t.Population>=100)
                    .OrderByDescending(t=>t.Population).ThenBy(t=>t.Key))
                {
                    if(tested>=2)break;
                    site=candidate;
                    int key=site.Key;
                    float unit=angle/site.Scale;
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    await CentreOn(site.Location,unit*5);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==key && demo.Streets.Plan?.Era==5 &&
                        demo.Streets.StreetsOpaque && demo.Streets.Paved,"street service "+key,80);
                    for(int poll=0;poll<480 && demo.Streets.BusCount==0;poll++)await Frames(1);
                    if(demo.Streets.BusCount==0)
                    {
                        Report($"UNSERVED {key} {demo.Streets.ReportBuses()}");
                        continue;
                    }
                    tested++;
                    await Frames(130);
                    var view=demo.Streets;
                    if(tested==1)Report(view.ValidationRightOfWay());
                    var ink=view.ValidationStreetPaintCounts();
                    var staff=view.ValidationServices();
                    Report($"MOBILITY town={key} paint (guide,pad,bridge,cycle)={ink} stops (served,canopy,bench,pole,bay)={staff} {view.ReportBuses()}");
                    Check(ink.guides>0 && ink.pads>0 && staff.stops>0,"missing guides and crossing pads");
                    stops+=staff.stops; shelters+=staff.covers; bays+=staff.bays;
                    var fleet=view.Riders.ToArray();
                    var bus=fleet.First(c=>c.Bus);
                    var lots=demo.CityMaps.Access(site.Key).Parcels;
                    var graph=view.Plan.City.Graph;
                    int samples=0,overlap=0,offRoad=0,roof=0,halt=0,longest=0,firstLap=-1;
                    float jump=0;
                    var before=new Vector2[fleet.Length];
                    var stopped=new int[fleet.Length];
                    int longestStop=0;
                    var waiting=new Dictionary<string,int>();
                    bool captured=false;
                    int deadline=LivingCitySurface.TransitDeadline(bus,.1f);
                    for(int i=1;i<=deadline;i++)
                    {
                        for(int j=0;j<fleet.Length;j++)before[j]=fleet[j].At;
                        view.Tick(nav,demo.CityMaps,site,angle,.1f,view.Town,.1f);
                        if(bus.Odometer>=bus.Line.Length && firstLap<0)firstLap=i;
                        if(bus.Speed<.4f)
                        {
                            string r=view.ValidationHold(bus);
                            waiting.TryGetValue(r,out int old);
                            waiting[r]=old+1;
                            longest=Math.Max(longest,++halt);
                        }
                        else halt=0;
                        for(int j=0;j<fleet.Length;j++)
                        {
                            var car=fleet[j];
                            stopped[j]=car.Speed<.4f ? stopped[j]+1 : 0;
                            longestStop=Math.Max(longestStop,stopped[j]);
                            if(stopped[j]==600 || car==bus && stopped[j]==100)
                                Report($"QUEUE town={key} hold={stopped[j]*.1f:F1}s"+view.ValidationQueue(car));
                            var p=new CityPoint(car.At.x,car.At.y);
                            var q=new CityPoint(car.Dir.x,car.Dir.y)*car.Half;
                            if(!graph.InPaving(p,0))offRoad++;
                            if(lots.Blocked(p-q,p+q,.96))roof++;
                            for(int k=0;k<j;k++)if((car.At-fleet[k].At).sqrMagnitude<3.24f)overlap++;
                            jump=Mathf.Max(jump,Vector2.Distance(car.At,before[j]));
                            samples++;
                        }
                        if(i==1300)Report($"AT 130s town={key} driven={bus.Odometer:F2}/{bus.Line.Length:F2} m, {bus.Changes} fares, longest hold={longest*.1f:F1}s");
                        if(i>=1300 && firstLap>0)break;
                        if(!captured && bus.Wait>2.18f && bus.Wait<2.37f && view.ValidationCovered(bus) && bus.At.sqrMagnitude<131*131)
                        {
                            float parked=bus.Odometer;
                            var p=bus.Stop.Kerb;
                            await CentreOn(site.Offset(p),unit*47);
                            await Frames(16);
                            Check(view.Riders.Contains(bus) && Mathf.Abs(bus.Odometer-parked)<.001f,"paused route reset at curb");
                            Shot($"service-{key}-boarding");
                            var text=view.ValidationPlatformText();
                            Report($"BOARDING {key} shelters={view.SheltersOnScreen}, users={view.PlatformUsers}, status={text}");
                            boarded+=view.PlatformUsers;
                            if(text.Contains("公交"))tooltip++;
                            view.OpticClock=36;
                            view.Column(new Color(1,.4f,0,.92f));
                            await Wait(()=>view.Moisture.x>.8f,"rain at stop",14);
                            view.ProbeAdvanceFilm(7);
                            await Frames(12);
                            wipers+=view.WipersMoving;
                            Report($"RAIN {key} wipers={view.WipersMoving} amount={view.Moisture.x:F2} indoor kit={bus.Passenger.Outside01:F2}");
                            Shot($"service-{key}-rain");
                            view.Column(Color.clear);
                            await Wait(()=>view.Moisture.x<.01f,"rain ends",14);
                            view.ProbeAdvanceFilm(40);
                            await CentreOn(site.Location,unit*5);
                            await Frames(18);
                            captured=true;
                        }
                        if(i%55==0)await Frames(1);
                    }
                    Report($"FLEET {key} longest stop={longestStop*.1f:F1}s, minimum travel={fleet.Min(c=>c.Odometer):F2}m");
                    Report($"SHUTTLE {key} samples={samples} outside={offRoad} roofs={roof} close={overlap} max={jump:F3}m limit={deadline*.1f:F1}s "+
                        $"lap={(firstLap<0?-1:firstLap*.1f):F1}s driven={bus.Odometer:F1}m length={bus.Line.Length:F1}m "+
                        $"changes={bus.Changes} idle={string.Join(",",waiting.Select(q=>q.Key+"="+q.Value))}");
                    Check(longestStop<600 && fleet.All(c=>c.Odometer>0),"immobile vehicle on active service "+key);
                    Check(offRoad==0 && roof==0 && overlap==0 && jump<1.21f && bus.Changes>0 && firstLap>0,
                        "unsafe or stalled route "+key);
                    await CentreOn(site.Location,unit*1.78f);
                    await Frames(37);
                    Check(view.Riders.Count==0 && view.ValidationServices().stops==0,"remote buses still ticking");
                }
                Check(tested==2,"two distinct active bus services are required");
                var model=demo.Streets.ValidationTransfer(await survey);
                try
                {
                    Report("INTERCHANGE "+model.data);
                    LandmarkStudio(demo.Streets,new[]{model.model},"service-scale-entrance",false,.5f,model.focus);
                }
                finally{UnityEngine.Object.Destroy(model.model);}
                Report($"STOPS active={stops} roofs={shelters} bays={bays} wipers={wipers} fares={boarded} hover={tooltip}");
                Check(stops>0 && shelters>0 && bays>0 && wipers>0 && boarded>0 && tooltip>0,
                    "missing live covered service");
            }
            finally
            {
                if(demo.Streets?.WeatherFixture)UnityEngine.Object.Destroy(demo.Streets.WeatherFixture);
                CityMapLayer.PreviewEra=era;
                app.World.Day=oldDay;
                site=original;
            }
        }
    }
}
#endif
