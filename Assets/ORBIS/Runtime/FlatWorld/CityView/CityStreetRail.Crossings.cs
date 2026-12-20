using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetRail
    {
        // A later ring road can cross the same siding as the original
        // station street. Each independent deck needs its own warning,
        // occupancy check and release, even when the train reverses on it.
        internal sealed class LevelCrossing
        {
            internal readonly float At,HalfRoad;
            internal float First,Last,Limit=StopLine;
            internal float PivotX,PivotZ,Yaw;
            internal bool Equipped,Obstructed,Warning;
            internal float Closed;
            float warningSeconds,clearSeconds;

            internal LevelCrossing(float at,float half,float first,float last)
            {
                At=at;HalfRoad=half;First=first;Last=last;
            }

            internal bool OnDeck(float centre)=>centre+HalfTrain>First-.12f && centre-HalfTrain<Last+.12f;
            internal float Gap(float centre,int side)=>
                (side>0?First-centre:centre-Last)-HalfTrain;
            internal bool Holds(float x,float z,float pad)=>Warning &&
                Mathf.Abs(x)<Limit+pad+.25f && z>First-pad && z<Last+pad;

            internal void Signal(float dt,float centre,int heading,float destination,float projected,bool blocked)
            {
                float gap=Gap(centre,heading);
                bool due=centre+HalfTrain>=First-.42f && centre-HalfTrain<=Last+.42f ||
                    gap>=0 && gap<=projected+.42f && Gap(destination,heading)<.42f;
                if(due)
                {
                    Warning=true;
                    clearSeconds=0;
                    warningSeconds+=dt;
                    // A calendar seek can start with the train on this deck.
                    if(OnDeck(centre) && !blocked)Closed=1;
                    else if(warningSeconds>.82f && !blocked)
                        Closed=Mathf.MoveTowards(Closed,1,dt/1.74f);
                }
                else
                {
                    warningSeconds=0;
                    clearSeconds+=dt;
                    if(clearSeconds>.38f)Closed=Mathf.MoveTowards(Closed,0,dt/1.52f);
                    Warning=Closed>0;
                }
            }
        }

        internal readonly List<LevelCrossing> Crossings=new();
        LevelCrossing stationGate;
        internal float GateClosed=>stationGate?.Closed??0;
        internal bool Warning=>stationGate?.Warning==true;
        internal bool OnCrossing=>stationGate?.OnDeck(Centre)==true;

        void SurveyCrossings(CityGrowth city,CityParcelIndex lots,float back,float ahead)
        {
            var stop=city.PassengerTerminal;
            if(stop==null || stop.Covered)return;
            var g=city.Graph;
            if(CrossingHalfWidth>0)
            {
                stationGate=new LevelCrossing(0,CrossingHalfWidth,-CrossingHalfWidth,CrossingHalfWidth)
                {
                    PivotX=StopLine,PivotZ=CrossingHalfWidth-.39f,Equipped=true
                };
                Crossings.Add(stationGate);
            }
            var a=stop.Crossing-stop.Axis*back;
            var b=stop.Crossing+stop.Axis*ahead;
            // A road already split at the rail shares a surveyed node.
            // Floating-point intersection can reject BOTH halves, e.g.
            // u = 1 + one ulp on one road and a tiny negative on the next.
            bool RailJoin(int n,out double t)
            {
                if(CityGeometry.SegmentDistance(g.P(n),a,b,out t)>CityStreetGraph.NodeEps)return false;
                foreach(int i in g.Nodes[n].Edges)
                {
                    var rail=g.Edges[i];
                    if(rail.Alive && !rail.Bridge && rail.Class==StreetClass.Rail)return true;
                }
                return false;
            }
            var hits=new List<(float at,float half,float x,float z)>();
            foreach(int id in g.EdgesNear(a,b,.2))
            {
                var road=g.Edges[id];
                if(road.Bridge || road.Class==StreetClass.Rail)continue;
                var p=g.PA(road);var q=g.PB(road);
                if(!CityGeometry.Intersect(a,b,p,q,out double t,out _) &&
                   !RailJoin(road.A,out t) && !RailJoin(road.B,out t))continue;
                float at=(float)((back+ahead)*t-back);
                var along=(q-p).Normalized;
                if(CityPoint.Dot(along,stop.Outward)<0)along=along*-1;
                hits.Add((at,(float)g.PavedHalfWidth(road.Class),
                    (float)CityPoint.Dot(along,stop.Outward),(float)CityPoint.Dot(along,stop.Axis)));
            }
            // Where a side street merges into a boulevard on the rails,
            // protect the union once. Place the arms along the widest road.
            hits.Sort((p,q)=>
            {
                int width=q.half.CompareTo(p.half);
                if(width!=0)return width;
                int angle=q.x.CompareTo(p.x);
                return angle!=0?angle:p.at.CompareTo(q.at);
            });
            foreach(var h in hits)
            {
                float reach=(h.half+1.46f*Mathf.Abs(h.z))/Mathf.Max(.25f,h.x);
                float first=Mathf.Max(-back,h.at-reach),last=Mathf.Min(ahead,h.at+reach);
                LevelCrossing shared=null;
                foreach(var gate in Crossings)
                    if(first<=gate.Last && last>=gate.First)
                    { shared=gate;break; }
                if(shared!=null)
                {
                    shared.First=Mathf.Min(first,shared.First);
                    shared.Last=Mathf.Max(last,shared.Last);
                    continue;
                }
                var crossing=new LevelCrossing(h.at,h.half,first,last);
                Crossings.Add(crossing);
                if(h.x<.25f)continue;
                // In the rail frame, X is across the track and Z along it.
                // Both the hinge and the free end must clear the train.
                float boom=h.half-.39f;
                for(float extra=0;extra<=3;extra+=.5f)
                {
                    float offset=StopLine+extra+Mathf.Max(0,h.z*boom);
                    float pivotX=offset-h.z*boom;
                    float pivotZ=offset*h.z/h.x+h.x*boom;
                    bool open=true;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var post=P(Point(h.at+sign*pivotZ,sign*pivotX));
                        if(lots.Blocked(post,post,.62) || city.Site.Terrain?.IsWater(post.X,post.Y)==true)
                        {open=false;break;}
                    }
                    if(!open)continue;
                    crossing.Limit=Mathf.Max(offset,pivotX);
                    crossing.PivotX=pivotX;
                    crossing.PivotZ=pivotZ;
                    crossing.Yaw=-Mathf.Atan2(h.z,h.x)*Mathf.Rad2Deg;
                    crossing.Equipped=true;
                    break;
                }
            }
        }

        internal bool Crossing(Vector2 at,float pad)
        {
            if(!Active || Covered)return false;
            var p=at-Origin;
            float x=Vector2.Dot(p,Right),z=Vector2.Dot(p,Axis);
            if(z<West-HalfTrain-pad-2 || z>East+HalfTrain+pad+2)return false;
            foreach(var gate in Crossings)if(gate.Holds(x,z,pad))return true;
            if(Mathf.Abs(x)>1.58f+pad)return false;
            float s=z-Centre;
            float future=Side*Mathf.Min(Mathf.Abs(Target-Centre),1.85f*Speed+2);
            return s>Mathf.Min(future,0)-HalfTrain-pad && s<Mathf.Max(future,0)+HalfTrain+pad;
        }

        // The timetable can advance faster than the street clock. When an
        // incoming service catches up after a delay it still has to stop
        // before the first unprotected crossing on its approach.
        internal float ProtectedApproach(float destination)
        {
            int direction=destination>Centre?1:-1;
            foreach(var gate in Crossings)
            {
                if(gate.Closed>=.98f)continue;
                float gap=gate.Gap(Centre,direction);
                if(gap<=0)continue;
                float limit=Mathf.Max(0,gap-.72f);
                if(direction*(destination-Centre)>limit)destination=Centre+direction*limit;
            }
            return destination;
        }

        internal bool AwaitBarrier
        {
            get
            {
                foreach(var gate in Crossings)
                {
                    if(!gate.Warning || gate.Closed>=.98f)continue;
                    float gap=gate.Gap(Centre,Side);
                    if(gap>0 && gap<Mathf.Max(1.75f,Speed*.16f+.72f))return true;
                }
                return false;
            }
        }

        internal void SignalCrossing(float dt,bool blocked=false)
        {
            if(!Active || dt<=0 || Crossings.Count==0)return;
            int heading=AtTerminal?-Side:Side;
            float destination=AtTerminal?Platform:Doors?(heading>0?East:West):Target;
            float lead=Mathf.Max(0,3.55f-Pause);
            float projected=Speed*lead+.5f*(Modern?1.81f:1.26f)*lead*lead;
            foreach(var gate in Crossings)
            {
                gate.Signal(dt,Centre,heading,destination,projected,blocked || gate.Obstructed);
                gate.Obstructed=false;
            }
        }
    }
}
