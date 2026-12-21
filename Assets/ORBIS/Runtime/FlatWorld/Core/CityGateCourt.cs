using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetGraph
    {
        HashSet<int> gateBends;
        public bool HasGateBend(int id)=>gateBends?.Contains(id)==true;

        internal void LayGateLink(CityPoint from,CityPoint to,StreetEdge street,bool main)
        {
            int id=AddEdge(GatePoint(from),GatePoint(to),street.Class,street.Era);
            Edges[id].Born=street.Born;
            (gateBends??=new HashSet<int>()).Add(id);
            if(main)(GateApproaches??=new HashSet<int>()).Add(id);
        }
    }

    public sealed partial class CityLayout
    {
        // Where an outer cul-de-sac and a through street use the same
        // gate, the fork itself may lie under the lintel. Group only
        // connected arms there. Never join two unrelated routes just
        // because their painted surfaces are close.
        sealed class GateCourt
        {
            sealed class Passage
            {
                public readonly List<(StreetEdge edge,int node)> Inside=new(),Outside=new();
                public StreetEdge Principal;
                public bool Outbound;
                public double Width;
            }

            readonly CityStreetGraph g;
            readonly CityGrowth city;
            readonly CityLayout layout;
            readonly ICityGroundLimits physical;
            readonly CityParcelIndex posts,parcels;
            readonly CityStreetWallPlan.Portal gate;
            readonly List<CityStreetWallPlan.Portal> openings;
            readonly List<StreetEdge> removal=new(6);
            readonly List<(StreetEdge street,CityPoint a,CityPoint b)> route=new(12);
            readonly HashSet<int> moving=new();

            GateCourt(CityLayout layout,CityGrowth city,ICityGroundLimits physical,CityParcelIndex posts,
                CityParcelIndex parcels,CityStreetWallPlan.Portal gate,List<CityStreetWallPlan.Portal> openings)
            {
                this.layout=layout;this.city=city;this.physical=physical;
                this.openings=openings;this.posts=posts;this.parcels=parcels;this.gate=gate;
                g=city.Graph;
            }

            public static bool TrySeat(CityLayout layout,CityGrowth city,ICityGroundLimits physical,
                CityParcelIndex posts,ref CityParcelIndex parcels,CityStreetWallPlan.Portal gate,List<CityStreetWallPlan.Portal> openings)
            {
                if(gate.Width<4)return false;
                var g=city.Graph;
                var offset=gate.Along*(gate.Width*.5);
                var a=gate.Centre-offset;var b=gate.Centre+offset;
                StreetEdge first=null;
                List<StreetEdge> crossings=null;
                bool terminal=false,skew=false;
                foreach(int k in g.Nearby(a,b,.1))
                {
                    var e=g.Edges[k];
                    if(!CityGeometry.Intersect(a,b,g.PA(e),g.PB(e),out _,out _))continue;
                    if(e.Bridge || e.Class>=StreetClass.Expressway)return false;
                    if(first==null)first=e;
                    else (crossings??=new List<StreetEdge>(4){first}).Add(e);
                    terminal|=Tip(e.A) || Tip(e.B);
                    skew|=Math.Abs(CityPoint.Dot((g.PA(e)-g.PB(e)).Normalized,gate.Along))>1e-6;
                }
                bool Tip(int node)=>g.Degree(node)==1 && (g.P(node)-gate.Centre).Length<=12 &&
                    CityPoint.Dot(g.P(node)-gate.Centre,gate.Outside)>=-.05;
                if(!skew || first==null || crossings?.Count>4)return false;
                if(terminal && (crossings==null || gate.WaterGate || gate.Width<10 || !gate.Compact))return false;
                if(!terminal)
                {
                    // Through streets keep both survey points. A quay, a
                    // bridge or a turn at the wall has its own survey.
                    if(crossings!=null || g.Degree(first.A)<2 || g.Degree(first.B)<2 ||
                        g.PavedHalfWidth(first.Class)+.25>=gate.Width*.5 ||
                        Math.Min(Math.Abs(CityPoint.Dot(g.PA(first)-gate.Centre,gate.Outside)),
                            Math.Abs(CityPoint.Dot(g.PB(first)-gate.Centre,gate.Outside)))<3.2 ||
                        (g.PA(first)-g.PB(first)).Length>50)return false;
                    var x=g.PA(first)-gate.Centre;var y=g.PB(first)-gate.Centre;
                    var outer=CityPoint.Dot(x,gate.Outside)>0?x:y;
                    var inner=CityPoint.Dot(x,gate.Outside)>0?y:x;
                    // Keep a working cart queue. At a close fork the
                    // continuation past the next junction belongs to another
                    // street. Do not assume space on that street for a turn.
                    // A narrow stone opening can carry a drawbridge or
                    // an outer court. Do not feed a curve into either.
                    if(!gate.WaterGate && (outer.Length<22.1 || inner.Length<6.1 ||
                        CityGeometry.SegmentDistance(gate.Centre,g.PA(first),g.PB(first),out _)>
                            g.PavedHalfWidth(first.Class) || gate.Width<=12))return false;
                    crossings=new List<StreetEdge>(1){first};
                }
                parcels??=layout.GateProperties();
                return new GateCourt(layout,city,physical,posts,parcels,gate,openings).Fit(crossings);
            }

            // In a double enclosure the same edge can serve two doors.
            // Its approaches must then remain a shared reservation.
            bool OtherDoor(CityPoint a,CityPoint b)
            {
                foreach(var other in openings)
                {
                    if(other.Centre.Equals(gate.Centre))continue;
                    double half=other.Width*.5;
                    if(other.Centre.X+half<Math.Min(a.X,b.X) || other.Centre.X-half>Math.Max(a.X,b.X) ||
                        other.Centre.Y+half<Math.Min(a.Y,b.Y) || other.Centre.Y-half>Math.Max(a.Y,b.Y))continue;
                    var v=other.Along*half;
                    if(CityGeometry.Intersect(a,b,other.Centre-v,other.Centre+v,out _,out _))return true;
                }
                return false;
            }

            double Depth(int n)=>CityPoint.Dot(g.P(n)-gate.Centre,gate.Outside);
            double Side(int n)=>CityPoint.Dot(g.P(n)-gate.Centre,gate.Along);

            // Only nodes within the depth of the gatehouse can move. All
            // existing junctions farther down each road stay put.
            Passage Read(StreetEdge seed)
            {
                var passage=new Passage();
                bool abandon=false;
                int begin=removal.Count;
                removal.Add(seed);
                for(int i=begin;i<removal.Count;i++)
                {
                    var e=removal[i];
                    if(removal.Count>10 || layout.FixedGateStreet(e,g) || (g.PA(e)-g.PB(e)).Length>50 ||
                        OtherDoor(g.PA(e),g.PB(e)))return null;
                    bool a=Follow(e,e.A),b=Follow(e,e.B);
                    if(abandon)return null;
                    if(a && b)continue;
                    double width=g.PavedHalfWidth(e.Class);
                    if(width>passage.Width)
                    {
                        passage.Principal=e;passage.Width=width;
                        passage.Outbound=Depth(e.B)>Depth(e.A);
                    }
                }
                if(passage.Principal==null || passage.Inside.Count==0 || passage.Outside.Count==0)return null;
                return passage;

                bool Follow(StreetEdge e,int n)
                {
                    var depth=Depth(n);
                    if(Math.Abs(depth)<3.2 && g.Degree(n)>1)
                    {
                        if(Math.Abs(Side(n))>gate.Width*.5)abandon=true;
                        if(moving.Add(n))
                            foreach(int k in g.Nodes[n].Edges)
                                if(g.Edges[k].Alive && !removal.Contains(g.Edges[k]))removal.Add(g.Edges[k]);
                        return true;
                    }
                    (depth<0 ? passage.Inside:passage.Outside).Add((e,n));
                    return false;
                }
            }

            static readonly double[] offsets={.25,.29,.22,.32};
            static readonly double[] setbacks={3.2,2.25,4.4,6.4,8};
            bool Fit(List<StreetEdge> crossings)
            {
                Passage left=null,right=null;
                foreach(var edge in crossings)
                {
                    if(removal.Contains(edge))continue;
                    var reading=Read(edge);
                    if(reading==null || right!=null)return false;
                    if(left==null)left=reading;
                    else right=reading;
                }
                if(left==null)return false;
                if(right!=null && gate.Width<2*(left.Width+right.Width)+.5)
                {
                    // A double-width street will not fit. A short spur from
                    // the same ring can feed the neighbouring through lane,
                    // provided its whole end lies within the shared apron.
                    if(!CommonTee(left,right))return false;
                    if(left.Width<right.Width)(left,right)=(right,left);
                    if(left.Inside[0].node!=right.Inside[0].node)left.Inside.AddRange(right.Inside);
                    left.Outside.AddRange(right.Outside);
                    right=null;
                }
                if(right!=null && (Side(left.Inside[0].node)>Side(right.Inside[0].node) ||
                    left.Inside[0].node==right.Inside[0].node && Side(left.Outside[0].node)>Side(right.Outside[0].node)))
                    (left,right)=(right,left);
                foreach(double scale in offsets)
                {
                    double offset=0;
                    if(right!=null)
                    {
                        double low=(left.Width+right.Width+.14)*.5,high=gate.Width*.5-Math.Max(left.Width,right.Width)-.12;
                        if(high<low)return false;
                        offset=Math.Clamp(scale*gate.Width,low,high);
                    }
                    foreach(double depth in setbacks)
                    {
                        route.Clear();
                        if(!Lane(left,-offset,depth) || right!=null && !Lane(right,offset,depth))continue;
                        foreach(var e in removal)e.Alive=false;
                        foreach(var part in route)
                            g.LayGateLink(part.a,part.b,part.street,part.street.Class>=StreetClass.Arterial);
                        return true;
                    }
                    if(right==null)break;
                }
                return false;
            }

            bool CommonTee(Passage a,Passage b)
            {
                if(a.Inside.Count!=1 || b.Inside.Count!=1 || a.Outside.Count!=1 || b.Outside.Count!=1)return false;
                bool Stub(int n)=>g.Degree(n)==1 && Depth(n)<2 &&
                    Math.Abs(Side(n))<Math.Max(a.Width,b.Width);
                if(!Stub(a.Outside[0].node) && !Stub(b.Outside[0].node))return false;
                int start=a.Inside[0].node,end=b.Inside[0].node;
                if(start==end)return true;
                if((g.P(start)-g.P(end)).Length>a.Width+b.Width)return false;
                foreach(int k in g.Nodes[start].Edges)
                {
                    var e=g.Edges[k];
                    if(e.Alive && !layout.FixedGateStreet(e,g) && (e.A==end || e.B==end))return true;
                }
                return false;
            }

            // No new turn may capture a different street, bridgehead or
            // railway node. A retired endpoint may be reused exactly.
            bool Free(CityPoint point)
            {
                int id=g.FindNode(point,CityStreetGraph.NodeEps);
                if(id<0 || moving.Contains(id))return true;
                foreach(int i in g.Nodes[id].Edges)
                    if(g.Edges[i].Alive && !removal.Contains(g.Edges[i]))return false;
                return true;
            }

            bool Lane(Passage p,double offset,double depth)
            {
                var middle=gate.Centre+gate.Along*offset;
                double inner=3.2,outer=depth;
                bool Retain(int n)=>g.Degree(n)>1 || (g.P(n)-gate.Centre).Length>16 ||
                    p.Outside.Count>1 && Depth(n)>3.2;
                foreach(var (_,node) in p.Inside)
                {
                    double run=-Depth(node);
                    inner=Math.Min(inner,Math.Min(run*.57,Math.Max(1.85,run-p.Width-.16)));
                }
                if(depth<3)inner=Math.Min(inner,depth);
                int branches=0;
                foreach(var (_,node) in p.Outside)
                    if(Retain(node))
                    {
                        outer=Math.Min(outer,Math.Max(Depth(node)*.62,Depth(node)-3));
                        branches++;
                    }
                if(inner<1.8 || outer<1.8)return false;
                var a=middle-gate.Outside*inner;
                foreach(var (street,node) in p.Inside)
                    if(!Link(street,node,a))return false;
                var b=middle+gate.Outside*outer;
                foreach(var (street,node) in p.Outside)
                {
                    if(Retain(node))
                    {
                        if(!Link(street,node,b))return false;
                        continue;
                    }
                    if(branches==0)
                    {
                        if(p.Outside.Count!=1)return false;
                        b=middle+gate.Outside*Math.Max(depth>5?1.95:2.65,Depth(node));
                    }
                    else if(Depth(node)>=2 || Math.Abs(Side(node)-offset)>p.Width)
                    {
                        var end=middle+gate.Outside*Math.Max(outer+4,Depth(node));
                        if(!Free(end) || !Leg(street,b,end,street.A==node))return false;
                    }
                }
                return Free(a) && Free(b) && Leg(p.Principal,a,b,!p.Outbound);
            }

            bool Link(StreetEdge e,int node,CityPoint join)
            {
                var at=g.P(node);var near=g.P(e.A==node?e.B:e.A);
                if((at-join).Length<1 || CityPoint.Dot((join-at).Normalized,(near-at).Normalized)<.42)return false;
                return Leg(e,at,join,e.B==node);
            }

            bool Leg(StreetEdge street,CityPoint a,CityPoint b,bool reverse)
            {
                double width=g.PavedHalfWidth(street.Class);
                if(OtherDoor(a,b) || !ClearGateGround(city,physical,posts,parcels,a,b,width))return false;
                foreach(var other in route)
                    if(!Separate(other.a,other.b,other.street,true))return false;
                foreach(int id in g.Nearby(a,b,width+7))
                {
                    var e=g.Edges[id];
                    if(removal.Contains(e))continue;
                    if(!Separate(g.PA(e),g.PB(e),e,false))return false;
                }
                route.Add(reverse?(street,b,a):(street,a,b));
                return true;

                bool Separate(CityPoint p,CityPoint q,StreetEdge e,bool planned)
                {
                    if(p.Equals(a) || p.Equals(b) || q.Equals(a) || q.Equals(b))
                    {
                        var from=p.Equals(a) || p.Equals(b)?p:q;
                        var u=((from.Equals(a)?b:a)-from).Normalized;
                        var v=((from.Equals(p)?q:p)-from).Normalized;
                        return CityPoint.Dot(u,v)<.975;
                    }
                    if(CityGeometry.Intersect(a,b,p,q,out _,out _))return false;
                    double half=g.PavedHalfWidth(e.Class);
                    double space=Distance(a,b);
                    if(space>=width+half)return true;
                    if(e.Bridge || e.Class>=StreetClass.Expressway)return false;
                    if(!planned && space+.001>=Distance(g.PA(street),g.PB(street)))return true;
                    return space>=Math.Max(width,half)+.08;
                    double Distance(CityPoint x,CityPoint y)=>Math.Min(
                        Math.Min(CityGeometry.SegmentDistance(x,p,q,out _),CityGeometry.SegmentDistance(y,p,q,out _)),
                        Math.Min(CityGeometry.SegmentDistance(p,x,y,out _),CityGeometry.SegmentDistance(q,x,y,out _)));
                }
            }
        }
    }
}
