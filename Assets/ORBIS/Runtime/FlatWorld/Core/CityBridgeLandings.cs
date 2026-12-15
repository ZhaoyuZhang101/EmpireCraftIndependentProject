using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // A candidate sight line describes a channel. It is not a street.
    // Pair existing, usable landings before the survey creates a single
    // node. A failed investigation must leave every old edge untouched.
    internal static class CityBridgeLandings
    {
        const StreetClass Kind=StreetClass.Arterial;

        readonly struct Landing
        {
            internal readonly CityPoint Place,Along;
            internal readonly double Cost;
            internal readonly int Node;
            internal Landing(CityPoint p, CityPoint tangent,double score,int n)
            { Place=p; Along=tangent; Cost=score; Node=n; }
        }

        static List<Landing> Options(CityStreetGraph g,CityPoint bank,CityPoint outwards,double half)
        {
            var hits=new List<Landing>();
            var centre=bank-outwards*42;
            foreach(int id in g.EdgesNear(centre,centre,74))
            {
                var e=g.Edges[id];
                if(!e.Alive || e.Class<StreetClass.Street || e.Class>StreetClass.Trunk || e.Bridge)continue;
                var a=g.PA(e);var b=g.PB(e);var axis=(b-a).Normalized;
                void Add(CityPoint p,int node)
                {
                    var vec=bank-p;
                    double depth=CityPoint.Dot(vec,outwards);
                    double slide=Math.Abs(CityPoint.Cross(vec,outwards));
                    if(depth<Math.Max(3,half*.45) || depth>104 || slide>49)return;
                    if(g.Survey.StopRoad(p.X,p.Y) || g.Water(p.X,p.Y))return;
                    double cost=depth+slide*1.18;
                    if(node<0)
                    {
                        double skew=Math.Abs(CityPoint.Dot(axis,outwards));
                        if(skew>.75)return;
                        cost+=skew*19;
                    }
                    else
                    {
                        if(g.Degree(node)>3)return;
                        foreach(int k in g.Nodes[node].Edges)
                        {
                            var other=g.Edges[k];
                            if(!other.Alive)continue;
                            if(other.Bridge || other.Class>StreetClass.Trunk)return;
                            var dir=g.P(other.A==node?other.B:other.A)-p;
                            if(CityPoint.Dot(dir.Normalized,outwards)>.61)return;
                        }
                        cost-=4;
                    }
                    foreach(var old in hits)if((p-old.Place).Length<.25)return;
                    hits.Add(new Landing(p,axis,cost,node));
                }
                Add(a,e.A);Add(b,e.B);
                double span=(b-a).Length,neck=half+g.PavedHalfWidth(e.Class)+2;
                if(span<2*neck)continue;
                double cut=CityPoint.Dot(bank-a,axis);
                double crosses=CityPoint.Cross(outwards,axis);
                if(Math.Abs(crosses)>.45)cut=CityPoint.Cross(outwards,bank-a)/crosses;
                Add(a+axis*Math.Clamp(cut,neck,span-neck),-1);
            }
            hits.Sort((x,y)=>
            {
                int d=x.Cost.CompareTo(y.Cost);
                if(d==0)d=x.Place.X.CompareTo(y.Place.X);
                return d!=0?d:x.Place.Y.CompareTo(y.Place.Y);
            });
            if(hits.Count>8)hits.RemoveRange(8,hits.Count-8);
            return hits;
        }

        static bool Accepts(CityStreetGraph g,Landing land,CityPoint toward)
        {
            if(land.Node<0)return Math.Abs(CityPoint.Dot(land.Along,toward))<.72;
            foreach(int id in g.Nodes[land.Node].Edges)
            {
                var edge=g.Edges[id];
                if(!edge.Alive)continue;
                var axis=(g.P(edge.A==land.Node?edge.B:edge.A)-land.Place).Normalized;
                if(CityPoint.Dot(axis,toward)>.64)return false;
            }
            return true;
        }

        internal static bool Connect(CityStreetGraph g,CityPoint near,CityPoint far,byte era,
            out CityPoint a,out CityPoint b)
        {
            a=near;b=far;
            if(g.Survey==null || era<4 || (near-far).Length<2)return false;
            double half=g.PavedHalfWidth(Kind);
            foreach(int id in g.EdgesNear(near,far,half*4))
            {
                var e=g.Edges[id];
                if(!e.Bridge || e.Class==StreetClass.Rail)continue;
                if(CityGeometry.SegmentDistance(near,g.PA(e),g.PB(e),out _)<half*4 ||
                   CityGeometry.SegmentDistance(far,g.PA(e),g.PB(e),out _)<half*4)return false;
            }
            var axis=(far-near).Normalized;
            var west=Options(g,near,axis,half);
            if(west.Count==0)return false;
            var east=Options(g,far,axis*(-1),half);
            var choices=new List<(double score,int i,int j)>();
            for(int i=0;i<west.Count;i++)
            for(int j=0;j<east.Count;j++)
            {
                var u=west[i];var v=east[j];var spine=v.Place-u.Place;
                var dir=spine.Normalized;
                double dot=CityPoint.Dot(axis,dir);
                if(dot<.91 || !Accepts(g,u,dir) || !Accepts(g,v,dir*(-1)))continue;
                if(CityGeometry.SegmentDistance(near,u.Place,v.Place,out _)>28 ||
                   CityGeometry.SegmentDistance(far,u.Place,v.Place,out _)>28)continue;
                choices.Add((u.Cost+v.Cost+spine.Length+140*(1-dot),i,j));
            }
            choices.Sort();
            int probes=0;
            foreach(var (_,i,j) in choices)
            {
                var x=west[i].Place;var y=east[j].Place;
                bool clear=true;
                foreach(int id in g.EdgesNear(x,y,1))
                {
                    var e=g.Edges[id];
                    if(CityGeometry.Intersect(x,y,g.PA(e),g.PB(e),out double t,out _) &&
                       t>.0001 && t<.9999){clear=false;break;}
                }
                if(!clear)continue;
                if(++probes>5)break;
                if(g.InsertBridge(x,y,Kind,era).Count==0)continue;
                a=x;b=y;
                return true;
            }
            return false;
        }

        // Old saves and founding plans may take an unbuilt arterial right
        // to the edge of a coarse land cell. Set its blind end back to dry
        // land. Do not retire an inter-junction edge, a span or a rail.
        internal static int TrimForeshore(CityStreetGraph g)
        {
            if(g.Survey==null)return 0;
            int count=g.Nodes.Count,changed=0;
            for(int i=0;i<count;i++)
            {
                int tip=i;
                for(int k=0;k<6 && g.Degree(tip)==1;k++)
                {
                    StreetEdge e=null;
                    foreach(int id in g.Nodes[tip].Edges)
                        if(g.Edges[id].Alive){e=g.Edges[id];break;}
                    if(e==null || e.Class>StreetClass.Expressway || e.Class<StreetClass.Arterial)break;
                    var p=g.P(tip);
                    int next=e.A==tip?e.B:e.A;
                    var q=g.P(next);
                    if(e.Bridge && !g.Water(p.X,p.Y))break;
                    var u=(p-q).Normalized;
                    double len=(p-q).Length;
                    bool Dry(CityPoint last)=>CityAvenueConnections.Landing(g,last,u,e.Class) &&
                        CityAvenueConnections.DryHead(g,q,last,e.Class);
                    if(Dry(p))break;
                    if(g.Water(q.X,q.Y))break;
                    double min=g.PavedHalfWidth(e.Class)*2+4;
                    double s=len-1;
                    while(s>=min && !Dry(q+u*s))s-=1;
                    if(s>=min)
                    {
                        int n=g.Split(e.Id,q+u*s);
                        if(n==tip || n==next)break;
                        foreach(int id in g.Nodes[tip].Edges)
                            if(g.Edges[id].Alive){g.Edges[id].Alive=false;changed++;}
                        break;
                    }
                    e.Alive=false;changed++;tip=next;
                }
            }
            return changed;
        }
    }
}
