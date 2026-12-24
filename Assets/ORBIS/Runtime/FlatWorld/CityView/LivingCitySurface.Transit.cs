using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Visual sampling of local trips. The intercity manifest is separate:
        // parking or releasing this view must never book deliveries.
        internal sealed class Commuter
        {
            internal CityStreetTransit.Line Line;
            internal int Route,Next,Occupants,Changes,Paint;
            internal float Wait,Odometer,S,Speed,ToStop;
            internal float PedestrianWait,StripeTime;
            internal float StartRoom;
            internal bool Presented;
            internal Vector2 StripePoint;
            internal Vector2 At,Dir;
            internal bool Bus,Board;
            internal bool WillBoard=>Occupants==0 || Occupants<28 && Changes%3!=2;
            internal bool Patrol,Responding,AtScene,BridgeDuty;
            internal float ToIncident;
            internal float Half=>Bus?CityStreetTransit.BusHalfLength:1.98f;
            internal float Width=>Bus?CityStreetTransit.BusHalfWidth:.87f;
            internal CityStreetTransit.Stop Stop=>Line.Stops[Next];
            internal TownCrowdResident Passenger;
            internal string Describe()
            {
                string vehicle=Bus?$"公交 {Route+1} 线 · {Occupants}/28 人":Patrol?
                    AtScene?"警车 · 现场值守":BridgeDuty?"警车 · 暴雨巡桥":Responding?"警车 · 赶赴火场":"警车 · 日常巡逻":Paint==1?"出租车":"小客车";
                if(Wait>0)return vehicle+" · 到站上下客";
                return vehicle+" · "+(Speed<.05f?"等候":$"{Speed*3.6f:F0} 公里/时");
            }
        }
        internal readonly List<Commuter> Riders=new();
        CityStreetTransit transit;
        CityStreetTransit.LaneSurvey laneSurvey;
        float lastTransitScale;
        int served,preparedTransitArt;
        static readonly Unity.Profiling.ProfilerMarker surveyBusStops=new("ORBIS.Transit.Stops");
        static readonly Unity.Profiling.ProfilerMarker openTransit=new("ORBIS.Transit.Enter");
        static readonly Unity.Profiling.ProfilerMarker moveTransit=new("ORBIS.Transit.Drive");

        // The shared bodies, doors, mast and tyre can upload independently
        // of the live route. Prepare at most one on an idle approach frame.
        // Only mesh assets and a column index of painted stripes.
        // No live vehicles, routes or boarding positions.
        void PrepareTransitArt()
        {
            if(modelFrame==Time.frameCount)return;
            if(preparedTransitArt>=15)
            {
                // Reserve this on a separate settled frame, before the
                // first bus request. A changed sheet primes again on demand.
                PrepareStripeIndex();
                return;
            }
            int index=preparedTransitArt++;
            if(index<9)
            {
                BuiltModel();
                if(index==0)TownArchitecture.Carrier(FreightPart.Tyre);
                else TownArchitecture.RoadVehicle(index==8?8:index-1);
            }
            else if(index==9)WatchModel(WatchPiece.PatrolTrim);
            else if(index<12)WatchModel(WatchPiece.Beacons,index-10);
            else if(index==12)PlatformModel(PlatformPiece.KerbBay);
            else if(index==13)PlatformModel(PlatformPiece.Shelter);
            else PlatformModel(PlatformPiece.Seat);
        }
        void PrepareStripeIndex()
        {
            if(ownStripes?.Count>=256 && ownStripes.Count<=2048 && platformStripes?.Source!=ownStripes)
                using(surveyBusStops.Auto())SurveyPlatforms(true);
        }
        internal int CityLines=>transit?.Lines.Count??0;
        internal int BusCount
        {
            get
            {
                int count=0;
                foreach(var rider in Riders) if(rider.Bus)count++;
                return count;
            }
        }
        internal string ReportBuses()=>$"lines={CityLines} searches={transit?.Queries} {transit?.Diagnostics} agents={Riders.Count}";

        void ClearTransit()
        {
            CancelPatrolCall();
            ClearPlatformSurvey();
            bridgeWeather=default;
            PatrolCarsDrawn=RoadBeams=Responses=0;
            laneSurvey=null;
            transit?.Dispose();
            transit=null;
            Riders.Clear(); served=0;
        }

        // A new circuit can start in the middle of a painted stripe. Its
        // first car and the walkers may not have seen one another yet. Use
        // the same painted edges even before the A* footsteps are published.
        bool CoversZebra(Commuter car)
        {
            var stripes=crossings??ownStripes;
            if(stripes==null)return false;
            float pad=car.Half+TownCrowdRoute.LaneWidth+.30f;
            float front=car.Half+2.30f,half=car.Width+.38f;
            // Bound the entire stripe in the same float coordinates as
            // AcrossVehicle. Long crossings can enter from either side.
            float reach=Mathf.Max(pad,front)+half;
            float left=car.At.x-reach,right=car.At.x+reach;
            float low=car.At.y-reach,high=car.At.y+reach;
            var rows=platformStripes?.Find(stripes,car.At.x,reach);
            int count=rows?.Count??stripes.Count;
            for(int i=0;i<count;i++)
            {
                var (a,b)=stripes[rows==null?i:rows[i]];
                if((float)a.X<left && (float)b.X<left || (float)a.X>right && (float)b.X>right ||
                   (float)a.Y<low && (float)b.Y<low || (float)a.Y>high && (float)b.Y>high)continue;
                var start=new Vector2((float)a.X,(float)a.Y);
                var end=new Vector2((float)b.X,(float)b.Y);
                if(AcrossVehicle(start,end,car.At,car.Dir,pad,front,half))return true;
            }
            return false;
        }

        bool StartInLane(Commuter car,float spacing)=>
            PlaceInSlot(car,Mathf.Min(18,spacing*.48f),19f);

        bool PlaceInSlot(Commuter car,float reach,float stop)
        {
            // Search only the upstream half of this slot. Never place a
            // bus past its first stop or advance a vehicle across a red.
            float origin=car.S;
            for(float back=0;back<=reach;back+=1.5f)
            {
                car.S=Mathf.Repeat(origin-back,car.Line.Length);
                car.Line.Sample(car.S,out car.At,out car.Dir);
                if(car.Dir.sqrMagnitude<.9f || GateEntry(car.At,car.At,car.Half+.18f,true) || CoversZebra(car))continue;
                if(Obstructed(car,car.At,car.Dir,false) || CrossingRoom(car,true)<=0)continue;
                car.StartRoom=reach-back;
                if(car.Bus)car.ToStop=stop+back;
                if(car.Responding)car.ToIncident+=back;
                return true;
            }
            return false;
        }

        // A clipped sheet can acquire a zebra when its neighbour joins.
        // Recheck only unpublished starts. A rider that has moved, or has
        // been seen at rest, must never jump back when the sheet changes.
        void PublishCrossings(List<(CityPoint a,CityPoint b)> stripes)
        {
            crossings=stripes;
            foreach(var car in Riders)
            {
                if(car.Presented || car.Odometer!=0 || car.AtScene || !CoversZebra(car))continue;
                if(!PlaceInSlot(car,car.StartRoom,car.ToStop))
                {
                    // No legal start remains. Use the same invalidation as
                    // a bus stop which lost its boarding strip.
                    ClearTransit();
                    return;
                }
                car.PedestrianWait=car.StripeTime=0;
            }
        }

        void EnterService(CityStreetTransit.Line line,int route)
        {
            int quota=Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(site.Population)*.32f),3,32);
            int number=Mathf.Min(quota-Riders.Count,Mathf.Clamp((int)(line.Length/47),3,6));
            // A train or a delivery can occupy every non-bus slot of the
            // first line when it opens. Carry an unfilled shift forward.
            bool duty=route%4==0 || !Riders.Exists(r=>r.Patrol);
            for(int k=0;k<number;k++)
            {
                bool bus=k==0 && line.Stops.Count>0 && (route==0 || site.Population>=1500);
                float first=line.Stops.Count==0?0:line.Stops[0].At-19f;
                var car=new Commuter {Line=line,Route=route,Bus=bus,Occupants=bus?3+route:1,
                    Paint=bus?0:1+(route*5+k+1)%5,S=Mathf.Repeat(first+line.Length*k/number,line.Length)};
                if(!StartInLane(car,line.Length/number))continue;
                if(duty && !bus)
                {
                    car.Patrol=true;
                    car.Paint=3;
                    duty=false;
                }
                if(bus)
                {
                    uint seed=TownCrowdResident.Hash(unchecked((uint)site.Key*3697u+(uint)route));
                    car.Passenger=new TownCrowdResident("乘客",seed,TownProfession.Commoner,(seed&1)==0);
                }
                Riders.Add(car);
            }
        }

        static bool Overlaps(Commuter a,Vector2 at,Vector2 dir,Commuter b)
        {
            var offset=b.At-at;
            if(offset.sqrMagnitude>52)return false;
            // Project both footprints onto each of their own two axes.
            float c=Mathf.Abs(Vector2.Dot(dir,b.Dir));
            float s=Mathf.Abs(dir.x*b.Dir.y-dir.y*b.Dir.x);
            return Mathf.Abs(Vector2.Dot(dir,offset))<a.Half+b.Half*c+b.Width*s+.39f &&
                Mathf.Abs(dir.x*offset.y-dir.y*offset.x)<a.Width+b.Half*s+b.Width*c+CityStreetTransit.SideGap &&
                Mathf.Abs(Vector2.Dot(b.Dir,offset))<b.Half+a.Half*c+a.Width*s+.39f &&
                Mathf.Abs(b.Dir.x*offset.y-b.Dir.y*offset.x)<b.Width+a.Half*s+a.Width*c+CityStreetTransit.SideGap;
        }

        bool Obstructed(Commuter car,Vector2 at,Vector2 dir,bool crossings,float distance=0) =>
            Obstructed(car,at,dir,crossings,distance,out _);

        bool Obstructed(Commuter car,Vector2 at,Vector2 dir,bool crossings,float distance,out bool yielding)
        {
            yielding=false;
            if(GateEntry(car.At,at,car.Half+.18f))return true;
            // Two footprints can overlap in plan while a car passes below
            // a flyover. Compare the actual A* legs before stopping either.
            float height=-1;
            float Level()=>height>=0?height:height=RoadBed(at,car.Line.EdgeAt(car.S+distance));
            if(ServingRail)
            {
                float width=Mathf.Abs(Vector2.Dot(dir,rail.Right))*car.Half+car.Width+.72f;
                if(rail.Crossing(at,width) && !rail.Crossing(car.At,width))return true;
            }
            foreach(var other in Riders)
            {
                if(other==car)continue;
                if(Overlaps(car,at,dir,other) &&
                    Mathf.Abs(Level()-RoadBed(other.At,other.Line.EdgeAt(other.S)))<3.5f)return true;

                // In a tight turn, the leading car can pivot back towards
                // its follower. Leave space for that swing before joining
                // the queue. Only a nearby vehicle on this circuit can lead.
                if(car.Line!=other.Line)continue;
                float gap=other.S-car.S;
                if(gap<0)gap+=car.Line.Length;
                if(gap<=0 || gap>18+distance)continue;
                if(gap<distance+car.Half+other.Half+.39f)return true;
                if(Vector2.Dot(dir,other.Dir)>.15f &&
                    Vector2.Dot(dir,other.Line.Point(other.S+6)-other.At)>4.6f)continue;
                // Cover every heading with the two corner radii, half
                // the 1.28 m sample interval and the footprint margins.
                float room=Mathf.Sqrt(car.Half*car.Half+car.Width*car.Width)+
                    Mathf.Sqrt(other.Half*other.Half+other.Width*other.Width)+.64f+.42f;
                for(int k=1;k<=8;k++)
                {
                    float point=other.S+k*1.28f;
                    var current=other.Line.Point(point);
                    if((current-at).sqrMagnitude<room*room &&
                        Mathf.Abs(Level()-RoadBed(current,other.Line.EdgeAt(point)))<3.5f)return true;
                }
            }
            foreach(var other in vehicles)
            {
                var delta=new Vector2(other.centre.x-at.x,other.centre.z-at.y);
                if(delta.sqrMagnitude>78 || Mathf.Abs(Level()-other.centre.y)>3.5f)continue;
                if(Mathf.Abs(Vector2.Dot(delta,dir))<car.Half+3.1f &&
                    Mathf.Abs(delta.x*dir.y-delta.y*dir.x)<2.22f)return true;
            }
            yielding=crossings && PedestrianAhead(at,dir,car.Half,car.Width) && Level()<3.5f;
            return yielding;
        }
        // A head-on approach can lock both noses before the ordinary
        // footprint test sees a conflict. Once a vehicle is committed, keep
        // the opposite queue before the crossing until its tail is clear.
        float CrossingRoom(Commuter car,bool placing=false)
        {
            var junctions=car.Line.Crossings;
            return junctions.Count==0 ? float.PositiveInfinity : JunctionRoom(car,placing,junctions);
        }

        float JunctionRoom(Commuter car,bool placing,List<CityStreetTransit.Line.Crossing> junctions)
        {
            var line=car.Line;
            float room=float.PositiveInfinity;
            static float Ahead(float at,Commuter c)
            {
                float half=c.Line.Length*.5f;
                return Mathf.Repeat(at-c.S+half,c.Line.Length)-half;
            }
            foreach(var crossing in junctions)
            {
                bool first=line==crossing.A;
                if(crossing.A==crossing.B)
                    first=Mathf.Abs(Ahead(crossing.First,car))<Mathf.Abs(Ahead(crossing.Second,car));
                var peer=first?crossing.B:crossing.A;
                float distance=Ahead(first?crossing.First:crossing.Second,car);
                float ownReach=crossing.Setback+car.Half;
                float gap=distance-ownReach;
                if(gap>24 || (placing ? distance<=-ownReach : gap<-.01f))continue;
                if(Mathf.Abs(RoadBed(crossing.Point,crossing.A.EdgeAt(crossing.First))-
                    RoadBed(crossing.Point,crossing.B.EdgeAt(crossing.Second)))>=3.5f)continue;
                foreach(var other in Riders)
                {
                    if(other==car || other.Line!=peer)continue;
                    float otherGap=Ahead(first?crossing.Second:crossing.First,other);
                    float reach=crossing.Setback+other.Half;
                    if(otherGap<=-reach)continue;
                    otherGap-=reach;
                    // Nearest nose goes first. Break a tie by approach,
                    // independently of roster order or update frequency.
                    if(placing ? otherGap<0 : otherGap<gap || otherGap==gap && !first)
                        room=Mathf.Min(room,Mathf.Max(0,gap));
                }
            }
            return room;
        }

        static float SegmentFraction(Vector2 p,Vector2 a,Vector2 b)
        {
            var d=b-a;
            return Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(.0001f,d.sqrMagnitude));
        }

        bool SharesStripe(Commuter car,Vector2 kerb,Vector2 exit)
        {
            if(car.StripeTime<=0)return false;
            var nearest=Vector2.Lerp(kerb,exit,SegmentFraction(car.StripePoint,kerb,exit));
            return (nearest-car.StripePoint).sqrMagnitude<=1 && StreetSignals?.FindWalk(kerb,exit)==null;
        }

        // Remember a point on the physical stripe across both lanes. The
        // car can turn while it waits, so a straight ray from its bumper
        // cannot identify the same crossing for the whole queue.
        void ReserveStripe(Commuter car,Vector2 at,Vector2 dir)
        {
            for(int i=0;i<zebraCount;i++)
            {
                var (a,b,k)=zebraSteps[i];
                if(!walkers[k].InView || !AcrossVehicle(a,b,at,dir,0,
                    car.Half+2.30f+TownCrowdRoute.LaneWidth,car.Width+.38f))continue;
                car.StripePoint=Vector2.Lerp(a,b,SegmentFraction(at,a,b));
                // Let a stopped driver and the vehicle close behind it
                // accelerate clear before the next batch leaves the kerb.
                car.StripeTime=3;
                foreach(var next in Riders)
                {
                    if(next==car || next.Line!=car.Line)continue;
                    float gap=car.S-next.S;
                    if(gap<0)gap+=car.Line.Length;
                    if(gap>car.Half+next.Half+6)continue;
                    car.StripeTime=5.5f;
                    break;
                }
                return;
            }
        }

        const float Dwell=4.8f;
        const float BusCruise=7.22f,TurnCruise=3.7f,TrafficAcceleration=2.78f,StopDeceleration=3.1f;
        static void ServeStop(Commuter car,float dt)
        {
            float wait=car.Wait;
            car.Wait=Mathf.Max(0,wait-dt);
            if(wait>Dwell*.5f && car.Wait<=Dwell*.5f)
            {
                car.Changes++;
                car.Occupants+=car.Board?1:-1;
            }
            if(car.Wait<=0)
            {
                car.Next=(car.Next+1)%car.Line.Stops.Count;
                car.ToStop=Mathf.Repeat(car.Stop.At-car.S,car.Line.Length);
                if(car.ToStop<.05f) car.ToStop+=car.Line.Length;
            }
        }

        internal void TickCommute(float dt)
        {
            if(dt<=0)return;
            foreach(var car in Riders)
            {
                if(car.AtScene)continue;
                if(car.Wait>0)
                {
                    ServeStop(car,dt);
                    continue;
                }
                float remain=car.Bus?car.ToStop:car.Responding?car.ToIncident:float.PositiveInfinity;
                var ahead=car.Line.Point(car.S+6)-car.At;
                float cruise=car.Bus?BusCruise:car.Responding?12f:car.Patrol?5.14f:8.8f+car.Paint*.38f;
                if(Vector2.Dot(ahead,car.Dir)<4.6f) cruise=TurnCruise;
                float target=Mathf.Min(cruise,Mathf.Sqrt(2*StopDeceleration*remain));
                float limit=car.Line.SignalRoom(StreetSignals,streetTime,car.S+car.Half,car.Speed);
                limit=Mathf.Min(limit,CrossingRoom(car));
                target=Mathf.Min(target,Mathf.Sqrt(7.2f*limit));
                float look=Mathf.Min(limit,Mathf.Min(remain,1.6f+car.Speed*.58f));
                car.Line.Sample(car.S+look,out var future,out var axis);
                bool blocked=Obstructed(car,future,axis,true,look,out bool yielding);
                if(blocked)target=0;
                // A continuous stream can keep an unlit stripe occupied
                // forever. After a stopped car has yielded, ask new arrivals
                // at the kerb for one gap. The people already crossing keep
                // the full right of way, including the far lane.
                car.StripeTime=Mathf.Max(0,car.StripeTime-dt);
                if(yielding && car.Speed<.4f && limit>1.6f)
                {
                    car.PedestrianWait+=dt;
                    if(car.PedestrianWait>=2f)ReserveStripe(car,future,axis);
                }
                else car.PedestrianWait=0;
                if(limit<=1.6f || blocked && !yielding)car.StripeTime=0;
                car.Speed=Mathf.MoveTowards(car.Speed,target,(car.Speed>target?6f:TrafficAcceleration)*dt);
                float d=Mathf.Min(limit,Mathf.Min(remain,car.Speed*dt));
                if(d>=limit)car.Speed=0;
                if(d<=0 && remain>.01f)continue;
                float s=Mathf.Repeat(car.S+d,car.Line.Length);
                car.Line.Sample(s,out var pos,out var dir);
                if(Obstructed(car,pos,dir,true,d)) { car.Speed=0;continue; }
                if(car.Bus)car.ToStop-=d;
                if(car.Responding)car.ToIncident-=d;
                car.S=s; car.Odometer+=d; car.At=pos; car.Dir=dir;
                if(remain-d<=.01f)
                {
                    car.PedestrianWait=car.StripeTime=0;
                    if(car.Responding)
                    {
                        car.AtScene=true;
                        car.Speed=0;
                        continue;
                    }
                    car.Wait=Dwell;
                    car.Board=car.WillBoard;
                    car.Speed=0;
                }
            }
        }
        float RoadBed(Vector2 at,int edge=-1)
        {
            if(plan.Layout.Bridges.Count==0 && decks.Count==0)return .047f;
            var p=new CityPoint(at.x,at.y);
            return GateDeck(p,.047f+(float)plan.Layout.BridgeHeight(p,edge));
        }
        Vector3 OnRoad(Commuter car)=>new(car.At.x,RoadBed(car.At,car.Line.EdgeAt(car.S)),car.At.y);
        bool TransitAt(Vector2 cursor,out string text)
        {
            if(LightRailAt(cursor,out text))return true;
            if(RailAt(cursor,out text))return true;
            if(PlatformAt(cursor,out text))return true;
            foreach(var car in Riders)
            {
                var p=OnRoad(car)+Vector3.up*(car.Bus?1.55f:.88f);
                if(!frame.Visible(p,4))continue;
                var d=frame.Ground(cursor,p.y)-p;
                var delta=new Vector2(d.x,d.z);
                if(Mathf.Abs(Vector2.Dot(delta,car.Dir))>car.Half ||
                    Mathf.Abs(delta.x*car.Dir.y-delta.y*car.Dir.x)>car.Width+.18f)continue;
                text=car.Describe();
                return true;
            }
            return false;
        }
        // A car can already be in the next survey when the player zooms
        // onto it. Keep the live A* service under the camera until it has
        // left the centre. Invalid stops, gates or plans still cancel it.
        bool FollowingTransit(float ppm)
        {
            if(ppm<3.2f)return false;
            float reach=Mathf.Clamp(252f/ppm,8,64);
            var focus=new Vector2(frame.Centre.x,frame.Centre.z);
            foreach(var r in Riders)if((r.At-focus).sqrMagnitude<=reach*reach)return true;
            return false;
        }
        void DrawTransit(bool footpathsChanged)
        {
            PatrolCarsDrawn=RoadBeams=0;
            SheltersOnScreen=BusBaysOnScreen=PlatformUsers=WipersMoving=0;
            DrawLightRail();
            DrawSignals();
            float ppm=frame.PixelsPerMetre;
            bool steady=ppm==lastTransitScale;
            bool retreating=ppm<lastTransitScale;
            lastTransitScale=ppm;
            if(plan.Era<5 || Town==null || ownWalks==null || ppm<(transit==null?2.25f:2.8f) ||
                Town.UnderSiegeBlockade || site.Population<100)
            { if(transit!=null || laneSurvey!=null)ClearTransit(); return; }
            bool approaching=transit==null && ppm<3.2f;
            if(transit!=null && !transit.Near(frame.Centre) && !FollowingTransit(ppm)) ClearTransit();
            if(transit==null)
            {
                var access=Roads?.StreetMaps?.Access(site.Key);
                if(access==null || !access.HasStreets){laneSurvey=null;return;}
                // The footpath graph still gets its own frame. Neither the worker
                // nor its deadline may move the activation of a street service.
                if(approaching || footpathsChanged)
                {
                    // Do not launch a replacement while the wheel is still leaving town.
                    if(approaching && retreating)return;
                    var here=new CityPoint(frame.Centre.x,frame.Centre.z);
                    if(laneSurvey==null || laneSurvey.Complete && !laneSurvey.Covers(plan,access.Parcels,here))
                        laneSurvey=new CityStreetTransit.LaneSurvey(plan,access.Parcels,frame.Centre,ownWalks);
                    else if(approaching && steady)PrepareTransitArt();
                    return;
                }
                if(!navigation.Engine)return;
                transit=new CityStreetTransit(navigation.Engine,plan,access,frame.Centre,PermanentWall,ownWalks,laneSurvey);
                laneSurvey=null;
            }
            transit.Step();
            // While the first ABPath is outstanding, prepare the stop survey
            // for its published sheet. No line, stop or passenger exists yet.
            // Skip tiny sheets and bound speculative storage on very large ones.
            if(transit.Queries==1 && !transit.Ready && transit.Lines.Count==0)PrepareStripeIndex();
            using(openTransit.Auto())
            while(served<transit.Lines.Count)
            {
                // A pan can finish routing before its new stripes are painted.
                // Wait for the visible paving only when assigning new starts.
                // Existing riders and the next ABPath keep their regular tick.
                if(localWalksChanged || baking!=null && !bakingLodOnly && !wholePlan &&
                    !BedContains(frame.Radius))break;
                EnterService(transit.Lines[served],served);
                served++;
            }
            using(moveTransit.Auto())
            {
                DispatchPatrol();
                // During lane installation and the first query the bridge
                // weather clock above is already live. Vehicle and platform
                // work starts only when either list has something to visit.
                if(Riders.Count==0 && platforms.Count==0)return;
                TickCommute(streetDelta);
            }
            using(surveyBusStops.Auto())DrawPlatforms();
            // A kerb passenger is visible from 8 px/m, even when the bus
            // itself has left the screen. Keep both cases on the same rule.
            bool showPassengers=ppm>=8 && actors!=null;
            foreach(var car in Riders)
            {
                var centre=OnRoad(car);
                if(!frame.Visible(centre,4))
                {
                    if(showPassengers && car.Bus && car.Wait<=0) DrawPassenger(car,Matrix4x4.identity);
                    continue;
                }
                car.Presented=true;
                Motor(centre,car.Speed);
                int edge=car.Line.EdgeAt(car.S);
                float tilt=(RoadBed(car.At+car.Dir*1.3f,edge)-RoadBed(car.At-car.Dir*1.3f,edge))/2.6f;
                var axis=new Vector3(car.Dir.x,tilt,car.Dir.y);
                var basis=Matrix4x4.TRS(centre,Quaternion.LookRotation(axis),Vector3.one);
                Enqueue(TownArchitecture.RoadVehicle(car.Paint),basis);
                float radius=car.Bus?.41f:.32f;
                var spin=Quaternion.AngleAxis(car.Odometer/radius*Mathf.Rad2Deg,Vector3.right)*Quaternion.Euler(0,0,90);
                for(int side=-1;side<=1;side+=2)
                {
                    for(int end=-1;end<=1;end+=2)
                    {
                        var hub=new Vector3(side*(car.Bus?.913f:.779f),radius,end*(car.Bus?1.77f:1.27f));
                        Enqueue(TownArchitecture.Carrier(FreightPart.Tyre),
                            basis*Matrix4x4.TRS(hub,spin,Vector3.one*(radius/.41f)));
                    }
                    if(!car.Bus)continue;
                    float slide=Mathf.SmoothStep(0,1,Mathf.Min(car.Wait,Dwell-car.Wait)*1.26f);
                    Enqueue(TownArchitecture.RoadVehicle(6),
                        basis*Matrix4x4.Translate(new Vector3(1.042f+slide*.068f,0,2.35f+side*(.25f+slide*.47f))));
                }
                DrawRoadLights(car,basis);
                if(StreetRainAmount>.038f && ppm>=18f)DrawWipers(car,basis);
                if(showPassengers && car.Bus)DrawPassenger(car,basis);
            }
        }
    }
}
