using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    // One immutable program per displayed sheet. Only the street clock runs
    // during play. Motorists and walkers consult exactly the same phase.
    internal sealed class CityStreetSignals
    {
        internal enum Aspect { Red, Amber, Green }
        internal enum Pedestrian { Red, Green, Flashing }
        internal const float AmberSeconds=2.7f, AllRedSeconds=1.8f;
        internal sealed class Arm
        {
            internal readonly int Node,Edge;
            internal readonly bool HasCrossing;
            internal readonly Vector2 Centre,Inbound,Right,StopBar,KerbA,KerbB;
            internal Vector2 Pole { get; private set; }
            internal Vector2 OppositePole { get; private set; }
            internal readonly float Drive,Width;
            internal int Group { get; private set; }
            internal float Cycle { get; private set; }
            internal float WalkSeconds=>6;
            internal float ClearanceSeconds=>Mathf.Ceil(Width/.82f)+.6f;
            float offset,change;
            internal Arm(int node,int edge,CityPoint centre,CityPoint inbound,double half,double walk,double setback,bool hasCrossing=true)
            {
                Node=node;Edge=edge;HasCrossing=hasCrossing;
                Centre=V(centre);
                Inbound=V(inbound);
                Right=new Vector2(Inbound.y,-Inbound.x);
                Drive=(float)(half-walk);
                Width=2*(float)(half-.49*walk);
                KerbA=Centre+Right*(Width*.5f);
                KerbB=Centre-Right*(Width*.5f);
                StopBar=Centre-Inbound*2.30f;
                var shoulder=Centre-Inbound*(float)setback;
                Pole=shoulder+Right*(float)(half+.23);
                OppositePole=shoulder-Right*(float)(half+.23);
            }
            internal bool PlacePosts(Func<Vector2,bool> occupied)
            {
                // Keep the painted line and stop bar fixed. A thin pavement
                // or a merging walk may need a little extra refuge behind it.
                bool Place(Vector2 at,float side,out Vector2 point)
                {
                    for(int step=0;step<=5;step++)
                    {
                        point=at+Right*(side*step*.12f);
                        if(!occupied(point))return true;
                    }
                    point=at;return false;
                }
                if(!Place(Pole,1,out var pole))return false;
                Pole=pole;
                if(!HasCrossing)return true;
                if(!Place(OppositePole,-1,out var other))return false;
                OppositePole=other;
                return true;
            }
            internal void Program(int group,float first,float second,float stagger)
            {
                Group=group;Cycle=first+second;
                change=group==0?first:second;
                offset=group==0?stagger:stagger-first;
            }
            internal Aspect Light(float clock)
            {
                float t=Mathf.Repeat(clock+offset,Cycle);
                if(t>=change-AllRedSeconds)return Aspect.Red;
                return t>=change-AllRedSeconds-AmberSeconds?Aspect.Amber:Aspect.Green;
            }
            internal Pedestrian Walk(float clock)
            {
                if(!HasCrossing)return Pedestrian.Red;
                float t=Mathf.Repeat(clock+offset,Cycle)-change;
                if(t<0 || t>=WalkSeconds+ClearanceSeconds)return Pedestrian.Red;
                return t<WalkSeconds?Pedestrian.Green:Pedestrian.Flashing;
            }
        }

        readonly Dictionary<(int edge,int node),Arm> vehicles=new();
        readonly List<Arm> arms=new();
        internal IReadOnlyList<Arm> Arms=>arms;
        static Vector2 V(CityPoint p)=>new((float)p.X,(float)p.Y);
        internal Arm Incoming(int edge,int node)=>vehicles.TryGetValue((edge,node),out var a)?a:null;
        internal Arm FindWalk(Vector2 kerb,Vector2 across)
        {
            var step=across-kerb;
            float reach=step.magnitude*.78f;
            foreach(var a in arms)
            {
                if(!a.HasCrossing)continue;
                if((a.KerbA-kerb).sqrMagnitude<.81f && Vector2.Dot(step,a.Right)<-reach ||
                    (a.KerbB-kerb).sqrMagnitude<.81f && Vector2.Dot(step,a.Right)>reach)return a;
            }
            return null;
        }

        // Reject incomplete mouths, near-parallel forks and unsurveyed arms.
        // Assign the most nearly opposed approaches to the same phase.
        internal static CityStreetSignals Build(List<Arm> survey,CityStreetGraph streets,CityLayout layout,
            CityParcelIndex parcels,Func<CityPoint,bool> nearWalk=null)
        {
            if(survey==null || survey.Count<3)return null;
            if(parcels==null)
            {
                parcels=new CityParcelIndex();
                foreach(var lot in layout.Lots)
                foreach(var b in lot.Buildings)
                    if(b.Kind!=CityBuildingKind.FishingBoat)parcels.Add(b.Footprint);
            }
            // Remove short blind approaches before both counting conflicts
            // and testing pole clearance. An omitted stop bar must not veto
            // the remaining three-way at a four-arm junction.
            var squares=CityStreetGraph.SignalSquares(layout);
            survey.RemoveAll(a=>!streets.IsSignalApproach(streets.Edges[a.Edge],a.Node,layout,squares));
            var result=new CityStreetSignals();
            survey.Sort((a,b)=>a.Node!=b.Node?a.Node.CompareTo(b.Node):a.Edge.CompareTo(b.Edge));
            for(int i=0,end;i<survey.Count;i=end)
            {
                end=i+1;
                while(end<survey.Count && survey[end].Node==survey[i].Node)end++;
                if(end-i<3 || end-i>4)continue;
                int id=survey[i].Node,n=0,modern=0,major=0;
                bool primary=false,unsuitable=false;
                foreach(int edge in streets.Nodes[id].Edges)
                {
                    var e=streets.Edges[edge];
                    if(!e.Alive || e.Class==StreetClass.Lane)continue;
                    if(e.Bridge || e.Class>=StreetClass.Expressway)unsuitable=true;
                    if(!streets.IsSignalApproach(e,id,layout,squares))continue;
                    if(e.Class==StreetClass.Arterial || e.Class==StreetClass.Trunk)primary=true;
                    if(e.Class==StreetClass.Arterial && e.Era>=5)modern++;
                    if(e.Class==StreetClass.Arterial || e.Class==StreetClass.Trunk)major++;
                    n++;
                }
                if(n!=end-i || !primary || unsuitable)continue;
                int p=-1,q=-1,crossings=0;
                float best=-.75f;
                for(int j=i;j<end;j++)
                {
                    var a=survey[j];
                    bool Occupied(Vector2 at)
                    {
                        var point=new CityPoint(at.x,at.y);
                        return streets.InPaving(point,.18) || parcels.Blocked(point,point,.25) ||
                            nearWalk?.Invoke(point)==true;
                    }
                    if(a.HasCrossing)crossings++;
                    if(!a.PlacePosts(Occupied))unsuitable=true;
                    for(int k=i;k<j;k++)
                    {
                        float dot=Vector2.Dot(a.Inbound,survey[k].Inbound);
                        if(dot>.80f)unsuitable=true;
                        if(dot<best){best=dot;p=j;q=k;}
                    }
                }
                // A beltway downgraded to an at-grade arterial may need
                // vehicle phases even when neither kerb has a destination.
                if(unsuitable || p<0 || crossings==0 && !(modern>=2 && major==n))continue;
                int other=-1;
                float first=12,second=12;
                for(int j=i;j<end;j++)
                {
                    var a=survey[j];
                    // On the opposite green, provide a full entrance interval
                    // followed by enough time to cover the widest crossing.
                    float soonest=a.HasCrossing?a.WalkSeconds+a.ClearanceSeconds:0;
                    if(j==p || j==q)second=Math.Max(second,soonest);
                    else
                    {
                        first=Math.Max(first,soonest);
                        if(other>=0 && Vector2.Dot(a.Inbound,survey[other].Inbound)>-.75f)unsuitable=true;
                        other=j;
                    }
                }
                if(unsuitable)continue;
                first+=AmberSeconds+AllRedSeconds;
                second+=AmberSeconds+AllRedSeconds;
                float stagger=unchecked((uint)id*2654435761u>>16)*(first+second)/65536;
                for(int j=i;j<end;j++)
                {
                    var a=survey[j];
                    a.Program(j==p || j==q?0:1,first,second,stagger);
                    result.vehicles.Add((a.Edge,a.Node),a);
                    result.arms.Add(a);
                }
            }
            return result.arms.Count==0?null:result;
        }
    }

    internal sealed partial class CityStreetPaving
    {
        List<CityStreetSignals.Arm> signalArms;
        internal CityStreetSignals Signals { get; private set; }

        // A funded connection may split a painted edge between its actual
        // endpoints. Only the original endpoints can control a city junction.
        List<(CityStreetSignals.Arm arm,bool fromB,float distance,int first,int end)> bars;
        void SignalMouth(CityStreetGraph streets,StreetEdge edge,Road road,Road[] nearby,
            double distance,double opposite,bool fromB,int first,int lastVertex)
        {
            if(distance<0 || road.Bridge || road.Motorway || (fromB?road.OpenEnd:road.OpenStart))return;
            int node=fromB?edge.B:edge.A;
            if(streets.Degree(node)<3)return;
            var inbound=fromB?road.U:road.U*-1;
            var origin=fromB?road.B:road.A;
            const double setback=1.82;
            var right=inbound.Perp*-1;
            var side=right*(road.Half+.23);
            bool crossing=distance>0;
            // A short arm may meet the junction without enough room for a
            // walking link. Give vehicles a stop bar only, never a new zebra.
            double last=crossing?distance:Math.Min(23,road.Length-2.30-(opposite>0?opposite+2.1:.6));
            // A stop-only mark has no 2.8 m zebra to fit ahead of it.
            // Test the incoming half lane, starting 4.05 m from the node.
            for(double d=crossing?distance:1.75;d<=last;d+=.5)
            {
                var centre=origin-inbound*d;
                var basePoint=centre-inbound*setback;
                var bar=centre-inbound*2.30;
                var end=bar+right*(road.Half-road.Walk);
                bool clear=true;
                foreach(var other in nearby)
                {
                    // A through seam must share an endpoint. A parallel
                    // road or overlapping fork still obstructs this approach.
                    double dot=CityPoint.Dot(road.U,other.U);
                    bool seam=!crossing && !other.Join && !other.Bridge && other.Kind==road.Kind &&
                        (dot>.96 && (CityPoint.Distance(road.A,other.B)<.001 || CityPoint.Distance(road.B,other.A)<.001) ||
                         dot<-.96 && (CityPoint.Distance(road.A,other.A)<.001 || CityPoint.Distance(road.B,other.B)<.001));
                    if(CityGeometry.SegmentDistance(basePoint+side,other.A,other.B,out _)<other.Half+.18 ||
                        crossing && CityGeometry.SegmentDistance(basePoint-side,other.A,other.B,out _)<other.Half+.18 ||
                        !crossing && !seam && (CityGeometry.SegmentDistance(bar,other.A,other.B,out _)<other.Half+.36 ||
                            CityGeometry.SegmentDistance(end,other.A,other.B,out _)<other.Half+.36 ||
                            CityGeometry.SegmentDistance(other.A,bar,end,out _)<other.Half+.36 ||
                            CityGeometry.SegmentDistance(other.B,bar,end,out _)<other.Half+.36 ||
                            CityGeometry.Intersect(bar,end,other.A,other.B,out _,out _)))
                    {clear=false;break;}
                }
                if(!clear)continue;
                var arm=new CityStreetSignals.Arm(node,edge.Id,centre,inbound,road.Half,road.Walk,setback,crossing);
                (signalArms??=new()).Add(arm);
                if(!crossing)(bars??=new()).Add((arm,fromB,(float)d,first,lastVertex));
                return;
            }
        }

        void FinishSignals(CityGrowth city,CityLayout layout,CityParcelIndex parcels)
        {
            if(signalArms==null || signalArms.Count<3)return;
            // Only populate bins containing a candidate post. Crossings,
            // greenways and bridge walks have all been clipped by this point.
            var bins=new Dictionary<(int,int),List<(CityPoint a,CityPoint b,double gap)>>();
            int Bin(double x)=>(int)Math.Floor(x/24);
            void Register(Vector2 p)
            {
                for(int i=Bin(p.x-.7);i<=Bin(p.x+.7);i++)
                for(int j=Bin(p.y-.7);j<=Bin(p.y+.7);j++)
                    if(!bins.ContainsKey((i,j)))bins.Add((i,j),new());
            }
            foreach(var arm in signalArms){Register(arm.Pole);if(arm.HasCrossing)Register(arm.OppositePole);}
            void Reserve(CityPoint a,CityPoint b,double gap)
            {
                for(int i=Bin(Math.Min(a.X,b.X)-gap);i<=Bin(Math.Max(a.X,b.X)+gap);i++)
                for(int j=Bin(Math.Min(a.Y,b.Y)-gap);j<=Bin(Math.Max(a.Y,b.Y)+gap);j++)
                    if(bins.TryGetValue((i,j),out var parts))parts.Add((a,b,gap));
            }
            foreach(var w in Footways)Reserve(w.a,w.b,.63);
            foreach(var w in Crossings)Reserve(w.a,w.b,.63);
            foreach(var wall in city.Walls)
            {
                if(wall.Demolished)continue;
                foreach(var ring in CityStreetWallPlan.Build(city))
                    foreach(var s in ring.Spans)Reserve(s.A,s.B,1.28);
                break;
            }
            bool NearWalk(CityPoint p)
            {
                var land=city.Site.Terrain;
                if(land!=null && (land.IsWater(p.X,p.Y) || land.IsSteep(p.X,p.Y)))return true;
                if(bins.TryGetValue((Bin(p.X),Bin(p.Y)),out var parts))
                    foreach(var part in parts)
                        if(CityGeometry.SegmentDistance(p,part.a,part.b,out _)<part.gap)return true;
                return false;
            }
            Signals=CityStreetSignals.Build(signalArms,city.Graph,layout,parcels,NearWalk);
            if(Signals==null || bars==null)return;
            foreach(var (arm,fromB,distance,first,end) in bars)
            {
                if(Signals.Incoming(arm.Edge,arm.Node)!=arm)continue;
                // Below -1 is a stop-only station. The real lane paint stream
                // keeps kerbs, hatching and clipped corner geometry intact.
                for(int i=first;i<end;i++)
                {
                    var m=markings[i];
                    if(m.w<.5f)continue;
                    if(fromB)m.z=-distance;else m.y=-distance;
                    markings[i]=m;
                }
            }
        }
    }
}
