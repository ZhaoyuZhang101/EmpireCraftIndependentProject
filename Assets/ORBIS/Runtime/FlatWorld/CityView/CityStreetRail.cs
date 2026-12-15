using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    // The surveyor may clip a railway into disconnected pieces at a bay or
    // mountain. Only the uninterrupted run through this station is operable.
    internal sealed class CityStreetRail
    {
        internal const float HalfTrain=11.36f;
        internal const float StationDwell=7f;
        internal const float CoachCentre=5.604f, DoorInset=3.596f;
        internal const float DoorOffset=CoachCentre-DoorInset;

        // Use the same local coordinates as the mesh and sliding door panels.
        // The steam locomotive occupies the positive end and has no public door.
        internal readonly struct PlatformWalk
        {
            internal readonly bool Visible,Walking;
            internal readonly Vector3 Feet,Forward;
            internal readonly float Exposure;

            internal PlatformWalk(bool modern,bool boarding,int index,float elapsed,bool covered=false)
            {
                if(covered)
                {
                    // Two queues on the kerb converge on separate turnstiles.
                    // Beyond the lintel the stair disappears into the tunnel.
                    float step=elapsed-.89f*(index/2);
                    float across=boarding?step:3.09f-step;
                    Visible=across>=0 && across<=3.09f && index<8;
                    Walking=Visible;
                    float lane=(index%2==0?1:-1)*Mathf.Lerp(.83f,.52f,Mathf.Clamp01(across));
                    Feet=new Vector3(-2.39f+across*1.23f,.081f,lane);
                    Forward=new Vector3(boarding?1:-1,0,0);
                    Exposure=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.03f,.79f,across));
                    return;
                }
                int side=!modern || (index&1)!=0 ? -1 : 1;
                int queue=modern?index/2:index;
                float walk=Mathf.Clamp(elapsed,.72f,StationDwell-.72f);
                float metres=boarding?(3.64f-walk)*1.35f+queue*.91f:
                    (walk-1.09f)*1.35f-queue*.91f;
                Visible=metres>=0 && queue<4;
                Walking=Visible && walk==elapsed;
                float s=Mathf.Max(0,metres);
                // Queue along the platform, then turn through a quarter-circle
                // and cross the yellow line perpendicular to the open door.
                const float run=1.58f, radius=.78f;
                float turn=Mathf.Clamp((s-run)/radius,0,Mathf.PI*.5f);
                float x=-1.17f-Mathf.Min(s,run)-radius*Mathf.Sin(turn);
                float z=DoorOffset+radius*(1-Mathf.Cos(turn))+Mathf.Max(0,s-run-radius*Mathf.PI*.5f);
                Feet=new Vector3(x,Mathf.Lerp(1.181f,1.023f,Mathf.InverseLerp(.17f,.67f,s)),side*z);
                Forward=new Vector3(-Mathf.Cos(turn),0,side*Mathf.Sin(turn))*(boarding?-1:1);
                Exposure=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.82f,2.57f,s));
            }
        }
        internal readonly Vector2 Origin,Axis,Right;
        internal readonly float West,East,Platform;
        internal float Centre,Target,Pause,Speed,Metres;
        internal int Departures,Passengers,Side=1;
        internal bool Active=>Covered || East-West>62;
        internal bool Doors=>Target==Platform && Pause>0;
        internal bool AtTerminal=>Pause>0 && Target!=Platform;
        internal float Travel=>Mathf.Abs(Centre-Platform);
        internal readonly bool Modern,Hall,Square,Covered;
        internal readonly bool WestBuffer,EastBuffer;
        internal readonly float Approach,Forecourt;
        internal readonly float CrossingHalfWidth;
        internal string InactiveReason {get;private set;}
        internal const float StopLine=3.35f;
        internal float GateClosed {get;private set;}
        internal bool Warning {get;private set;}
        float warningSeconds,clearSeconds;
        internal bool OnCrossing=>CrossingHalfWidth>0 &&
            Mathf.Abs(Centre)<HalfTrain+CrossingHalfWidth+.12f;
        internal bool AwaitBarrier=>Warning && GateClosed<.98f &&
            -Side*Centre>HalfTrain+CrossingHalfWidth &&
            -Side*Centre<HalfTrain+CrossingHalfWidth+Mathf.Max(1.75f,Speed*.16f+.72f);
        internal Vector2 Point(float distance,float offset=0)=>Origin+Axis*distance+Right*offset;
        static Vector2 V(CityPoint p)=>new((float)p.X,(float)p.Y);
        static CityPoint P(Vector2 p)=>new(p.x,p.y);

        internal CityStreetRail(CityGrowth city,CityParcelIndex lots)
        {
            Modern=city.Era>=5;
            if(city.Station is not CityPoint anchor || double.IsNaN(city.RailBearing))
            {InactiveReason="absent survey";return;}
            var graph=city.Graph;
            var planned=city.PassengerTerminal;
            WestBuffer=city.Site.PassengerCorridors==null || planned?.NegativeTerminus==true;
            EastBuffer=city.Site.PassengerCorridors==null || planned?.PositiveTerminus==true;
            if(planned!=null)anchor=planned.Crossing;
            var terrain=city.Site.Terrain;
            var side=CityPoint.FromAngle(city.RailBearing);
            Origin=V(anchor); Right=V(side); Axis=V(side.Perp);
            if(planned?.Covered==true)
            {
                // Only the entrance is on the street level. The main-line
                // timetable drives its turnstiles without a surface shuttle.
                Covered=!lots.Blocked(planned.Stop,planned.Stop,.25);
                if(!Covered)InactiveReason="entrance blocked";
                return;
            }
            if(planned!=null)
            {
                foreach(int id in graph.EdgesNear(anchor,anchor,2))
                {
                    var e=graph.Edges[id];
                    if(!e.Alive || e.Class==StreetClass.Rail || e.Bridge)continue;
                    var a=graph.PA(e);var b=graph.PB(e);
                    if(CityGeometry.SegmentDistance(anchor,a,b,out _)>.2 ||
                        Math.Abs(CityPoint.Dot((b-a).Normalized,side))<.956)continue;
                    CrossingHalfWidth=Mathf.Max(CrossingHalfWidth,(float)graph.PavedHalfWidth(e.Class));
                }
                // Keep the pivot clear of adjoining shops and field walls.
                for(int k=-1;k<=1 && CrossingHalfWidth>0;k+=2)
                {
                    var post=P(Point(k*(CrossingHalfWidth-.39f),k*StopLine));
                    if(lots.Blocked(post,post,.62) || terrain!=null && terrain.IsWater(post.X,post.Y))
                        CrossingHalfWidth=0;
                }
            }
            var runs=new List<(float a,float b)>();
            foreach(var e in graph.Edges)
            {
                if(!e.Alive || e.Class!=StreetClass.Rail || e.Bridge)continue;
                var a=graph.PA(e)-anchor; var b=graph.PB(e)-anchor;
                if(Math.Abs(CityPoint.Dot(a,side))>.18 || Math.Abs(CityPoint.Dot(b,side))>.18)continue;
                float s=(float)CityPoint.Dot(a,side.Perp), t=(float)CityPoint.Dot(b,side.Perp);
                runs.Add((Mathf.Min(s,t),Mathf.Max(s,t)));
            }
            float lo=0,hi=0;
            runs.Sort((a,b)=>a.a.CompareTo(b.a));
            foreach(var run in runs)
                if(run.a<=hi+.06f && run.b>=lo-.06f){lo=Mathf.Min(lo,run.a);hi=Mathf.Max(hi,run.b);}
            for(int i=runs.Count-1;i>=0;i--)
                if(runs[i].b>=lo-.06f && runs[i].a<=hi+.06f)lo=Mathf.Min(lo,runs[i].a);
            bool Dry(CityPoint x)=>terrain==null || !terrain.IsWater(x.X,x.Y) && !terrain.IsSteep(x.X,x.Y);
            float Limit(float distance,int direction)
            {
                float end=0;
                for(float d=1;d<=Mathf.Min(660,distance);d+=1)
                {
                    var at=P(Point(direction*d));
                    if(!Dry(at) || lots.Blocked(at,at,1.46))break;
                    end=d;
                }
                return end;
            }
            float back=Limit(-lo,-1),ahead=Limit(hi,1);
            if(back<(WestBuffer?27:35) || ahead<(EastBuffer?27:35) || back+ahead<100)
            {InactiveReason=$"unconnected lead {lo:F2}/{hi:F2} dry={back}/{ahead}";return;}
            // Keep the street across the tracks open and the entire shelter on
            // dry unbuilt ground. The station in the atlas uses the same anchor.
            bool Fits(float at)
            {
                if(at-19<=-back || at+19>=ahead)
                {InactiveReason="platform outside available track";return false;}
                for(float s=at-18;s<=at+18;s+=1.5f)
                {
                    var p=P(Point(s,-3.09f));
                    if(!Dry(p) || !Dry(p-side*1.3) || lots.Blocked(p,p,1.57))
                    {InactiveReason=$"platform occupied at {p} land={Dry(p)} bank={Dry(p-side*1.3)}";return false;}
                    foreach(var id in graph.EdgesNear(p,p,18))
                    {
                        var road=graph.Edges[id];
                        if(road.Alive && road.Class!=StreetClass.Rail &&
                            CityGeometry.SegmentDistance(p,graph.PA(road),graph.PB(road),out _)<
                                graph.PavedHalfWidth(road.Class)+1.5)
                        {InactiveReason=$"platform at {p} touches {road.Class} {graph.PA(road)}-{graph.PB(road)}";return false;}
                    }
                }
                return true;
            }
            if(planned!=null)
            {
                if(!Fits((float)planned.Offset))return;
                Platform=(float)planned.Offset;
            }
            else for(int step=0;step<10;step++)
            {
                float p=26+step*4;
                if(Fits(p)) {Platform=p;break;}
                if(Fits(-p)) {Platform=-p;break;}
            }
            if(Platform==0)return;
            InactiveReason=null;
            bool Arcade()
            {
                for(float z=-14;z<=14;z+=2)
                for(float x=-14;x<=-4;x+=1.5f)
                {
                    var p=P(Point(Platform+z,x));
                    if(!Dry(p) || graph.InPaving(p,.1) || lots.Blocked(p,p,1.27))return false;
                }
                return true;
            }
            Hall=(planned?.Hall??true) && Arcade();
            Square=Hall && planned?.Square==true;
            if(Square)Forecourt=8.3f;
            else if(Hall)
            {
                for(float x=14;x<=29;x+=.3f)
                {
                    var centre=P(Point(Platform,-x));
                    if(!Dry(centre) || !Dry(centre+side.Perp*1.68) || !Dry(centre-side.Perp*1.68) ||
                        lots.Blocked(centre,centre,1.87))break;
                    if(!graph.InPaving(centre,-.15))continue;
                    Forecourt=x-14;
                    break;
                }
            }
            // Join the stairs to the passenger street where the apron fits.
            for(float d=0;d<Mathf.Abs(Platform)-16;d+=.4f)
            {
                var corner=P(Point(Platform-Mathf.Sign(Platform)*(17+d),-3.09f));
                if(lots.Blocked(corner,corner,1.55) || !Dry(corner) ||
                    !Dry(corner-side*1.3) || graph.InPaving(corner,-.26))break;
                Approach=d;
            }
            West=-back+HalfTrain+2;
            East=ahead-HalfTrain-2;
            Centre=Target=Platform;
            Pause=StationDwell;
            Passengers=Modern?35:17;
        }
        internal bool InStation(Vector2 point,float radius)
        {
            if(!Active)return false;
            var delta=point-Origin;
            float x=Vector2.Dot(delta,Right),z=Vector2.Dot(delta,Axis);
            if(Covered)return x>=-2.37f-radius && x<=1.92f+radius && Mathf.Abs(z)<2.85f+radius;
            if(Hall && Mathf.Abs(z-Platform)<(Square?14.2f:1.81f)+radius &&
                x> -14.36f-Forecourt-radius && x< -13)return true;
            return x>-(Hall?14.15f:4.6f)-radius && x< -1.61f+radius &&
                Mathf.Abs(z-Platform)<17.6f+radius;
        }
        internal bool TreeConflict(Vector2 point,float height)
        {
            if(!Active)return false;
            // Clear the full crown around the station and swept rail envelope.
            if(Covered)return InStation(point,Mathf.Min(10.4f,height*.43f));
            // Outside that corridor the usual trunk-only street setback applies.
            var p=point-Origin;
            float z=Vector2.Dot(p,Axis);
            if(z<West-HalfTrain-12 || z>East+HalfTrain+12)return false;
            float half=Mathf.Min(10.4f,height*.43f);
            return Mathf.Abs(Vector2.Dot(p,Right))<2.07f+half || InStation(point,half+1.52f);
        }
        internal bool Crossing(Vector2 at,float pad)
        {
            if(!Active || Covered)return false;
            var p=at-Origin;
            if(Warning && Mathf.Abs(Vector2.Dot(p,Right))<StopLine+pad+.25f &&
                Mathf.Abs(Vector2.Dot(p,Axis))<CrossingHalfWidth+pad)return true;
            if(Mathf.Abs(Vector2.Dot(p,Right))>1.58f+pad)return false;
            float s=Vector2.Dot(p,Axis)-Centre;
            float future=Side*Mathf.Min(Mathf.Abs(Target-Centre),1.85f*Speed+2);
            return s>Mathf.Min(future,0)-HalfTrain-pad && s<Mathf.Max(future,0)+HalfTrain+pad;
        }

        // Both approaches share this interlock. Flash first, lower the arms,
        // then wait for the rear axle to clear before lifting the two gates.
        // Use the actual consist and direction; the wall clock alone cannot
        // decide whether a train is still passing or has reversed at a buffer.
        internal void SignalCrossing(float dt,bool inGate)
        {
            if(!Active || CrossingHalfWidth<=0 || dt<=0)return;
            float margin=HalfTrain+CrossingHalfWidth+.42f;
            int heading=AtTerminal?-Side:Side;
            float destination=AtTerminal?Platform:Doors?(heading>0?East:West):Target;
            float approach=-heading*Centre-margin;
            float lead=Mathf.Max(0,3.55f-Pause);
            float projected=Speed*lead+.5f*(Modern?1.81f:1.26f)*lead*lead;
            bool due=Mathf.Abs(Centre)<=margin ||
                approach>=0 && heading*destination> -margin && approach<=projected;
            if(due)
            {
                Warning=true;
                clearSeconds=0;
                warningSeconds+=dt;
                if(OnCrossing && !inGate)GateClosed=1;
                else if(warningSeconds>.82f && !inGate)
                    GateClosed=Mathf.MoveTowards(GateClosed,1,dt/1.74f);
            }
            else
            {
                warningSeconds=0;
                clearSeconds+=dt;
                if(clearSeconds>.38f)GateClosed=Mathf.MoveTowards(GateClosed,0,dt/1.52f);
                Warning=GateClosed>0;
            }
        }
        internal void Advance(float dt)
        {
            if(!Active || Covered || dt<=0)return;
            if(Pause>0)
            {
                float time=Pause;
                Pause=Mathf.Max(0,time-dt);
                if(Doors && time>StationDwell*.5f && Pause<=StationDwell*.5f)
                    Passengers=Mathf.Clamp(Passengers+(Departures%2==0?1:-1),0,Modern?96:48);
                if(Pause>0)return;
                if(Target==Platform)
                {
                    Departures++;
                    Target=Side>0?East:West;
                }
                else
                {
                    Side=-Side;
                    Target=Platform;
                }
            }
            float gap=Mathf.Abs(Target-Centre);
            float v=Mathf.Min(Modern?16:11,Mathf.Sqrt(3.52f*gap));
            Speed=Mathf.MoveTowards(Speed,v,(Speed>v?2.12f:Modern?1.81f:1.26f)*dt);
            float length=Mathf.Min(gap,Speed*dt);
            Centre+=Side*length;
            Metres+=length;
            if(gap-length<.003f)
            {
                Centre=Target;
                Speed=0;
                Pause=Target==Platform?StationDwell:3.5f;
            }
        }
    }
}
