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

        internal static double Spacing(CityStreetGraph g)=>g.LimitedFrontage?65:
            Math.Max(95,g.PavedHalfWidth(Kind)*9);

        // For a split use both directions of the host. At an existing
        // junction inspect every actual arm, including the one not used to
        // discover this candidate. A new deck may never form a fifth way.
        internal static bool Accepts(CityStreetGraph g,int node,CityPoint axis,CityPoint toward,bool bridge)
        {
            if(node<0)return Math.Abs(CityPoint.Dot(axis,toward))<=.5;
            int degree=g.Degree(node);
            if(degree>=4)return false;
            int opposite=0,transverse=0;
            const double diagonal=.258819045102521;
            const double straight=.965925826289068;
            foreach(int id in g.Nodes[node].Edges)
            {
                var edge=g.Edges[id];
                if(!edge.Alive)continue;
                if(edge.Bridge || edge.Class>StreetClass.Trunk)return false;
                var dir=(g.P(edge.A==node?edge.B:edge.A)-g.P(node)).Normalized;
                double dot=CityPoint.Dot(dir,toward);
                if(dot>.5 || bridge && degree==1 && dot>-.978147600733806)return false;
                if(dot<=-straight)opposite++;
                if(Math.Abs(dot)<=diagonal)transverse++;
                foreach(int other in g.Nodes[node].Edges)
                {
                    if(other>=id)continue;
                    var arm=g.Edges[other];
                    if(!arm.Alive || arm.Class<StreetClass.Street || edge.Class<StreetClass.Street)continue;
                    var u=(g.P(arm.A==node?arm.B:arm.A)-g.P(node)).Normalized;
                    double pair=CityPoint.Dot(dir,u);
                    if(pair>.5 || bridge && degree==2 && pair>-.866025403784439)return false;
                }
            }
            return !bridge || degree!=3 || opposite==1 && transverse==2;
        }

        static List<Landing> Options(CityStreetGraph g,CityPoint bank,CityPoint inward,double half)
        {
            var hits=new List<Landing>();
            var centre=bank+inward*52;
            foreach(int id in g.EdgesNear(centre,centre,78))
            {
                var e=g.Edges[id];
                if(e.Class<StreetClass.Street || e.Class>StreetClass.Trunk || e.Bridge)continue;
                var a=g.PA(e);var b=g.PB(e);var axis=(b-a).Normalized;
                void Add(CityPoint p,int node)
                {
                    var vec=p-bank;
                    double depth=CityPoint.Dot(vec,inward);
                    double slide=Math.Abs(CityPoint.Cross(vec,inward));
                    if(depth<6 || depth>112 || slide>55 || node>=0 && g.Degree(node)>3)return;
                    if(g.Survey?.StopRoad(p.X,p.Y)==true || g.Water(p.X,p.Y))return;
                    foreach(var old in hits)if((p-old.Place).Length<.1)return;
                    hits.Add(new Landing(p,axis,depth+slide*1.18+(node<0?0:-4),node));
                }
                Add(a,e.A);Add(b,e.B);
                double span=(b-a).Length,neck=half+g.PavedHalfWidth(e.Class)+2;
                if(span<2*neck)continue;
                double crosses=CityPoint.Cross(inward,axis);
                if(Math.Abs(crosses)<.4)continue;
                double cut=CityPoint.Cross(inward,bank-a)/crosses;
                Add(a+axis*Math.Clamp(cut,neck,span-neck),-1);
            }
            hits.Sort((x,y)=>
            {
                int d=x.Cost.CompareTo(y.Cost);
                if(d==0)d=x.Place.X.CompareTo(y.Place.X);
                return d!=0?d:x.Place.Y.CompareTo(y.Place.Y);
            });
            return hits;
        }

        internal static bool Connect(CityStreetGraph g,CityPoint near,CityPoint far,byte era,
            out CityPoint a,out CityPoint b)
        {
            a=near;b=far;
            if(g.Survey==null || era<4 || (near-far).Length<2)return false;
            if(!CityBridgeAlignment.FindOrthogonalSpan(g.Survey,near,far,g.PavedHalfWidth(Kind),
                out var span,allowSea:true))return false;
            return Connect(g,span,era,out a,out b);
        }

        internal static bool Connect(CityStreetGraph g,CityBridgeAlignment.Span span,byte era,
            out CityPoint a,out CityPoint b)
        {
            a=span.First;b=span.Last;
            if(era<4)return false;
            double half=g.PavedHalfWidth(Kind),spacing=Spacing(g);
            foreach(int id in g.EdgesNear(a,b,spacing))
            {
                var e=g.Edges[id];
                if(!e.Bridge || e.Class==StreetClass.Rail)continue;
                if(CityGeometry.SegmentDistance(a,g.PA(e),g.PB(e),out _)<spacing ||
                   CityGeometry.SegmentDistance(b,g.PA(e),g.PB(e),out _)<spacing)return false;
            }
            bool Clear(CityPoint x,CityPoint y)
            {
                if(g.Reserves?.Blocked(x,y,half+.18)==true)return false;
                foreach(int id in g.EdgesNear(x,y,1))
                {
                    var e=g.Edges[id];
                    var u=g.PA(e);var v=g.PB(e);
                    if(CityGeometry.Intersect(x,y,u,v,out double t,out _) &&
                        t>.0001 && t<.9999)return false;
                    if(CityGeometry.SegmentDistance(u,x,y,out t)<CityStreetGraph.NodeEps && t>.0001 && t<.9999 ||
                       CityGeometry.SegmentDistance(v,x,y,out t)<CityStreetGraph.NodeEps && t>.0001 && t<.9999)
                        return false;
                }
                return true;
            }
            bool Dry(CityPoint x,CityPoint y)=>Clear(x,y) && CityAvenueConnections.DryShoulders(g,x,y,Kind);
            CityPoint[] Lead(CityPoint bank,CityPoint deck,CityPoint inward)
            {
                foreach(var landing in Options(g,bank,inward,half))
                {
                    var p=landing.Place;
                    if(Math.Abs(CityPoint.Cross(p-deck,inward))<.02 &&
                        (landing.Node<0 || g.Degree(landing.Node)<=2) &&
                        Accepts(g,landing.Node,landing.Along,inward*(-1),true) && Clear(bank,p))return new[]{p};
                    if(g.FindNode(deck,CityStreetGraph.NodeEps)>=0)continue;
                    var curve=CityBridgeAlignment.Approach(deck,inward,p,half,Dry);
                    if(curve==null)continue;
                    var toward=(curve[curve.Length-2]-p).Normalized;
                    if(Accepts(g,landing.Node,landing.Along,toward,true))return curve;
                }
                return null;
            }
            var west=Lead(span.First,span.A,span.Axis*(-1));
            if(west==null)return false;
            var east=Lead(span.Last,span.B,span.Axis);
            if(east==null || !Clear(west[0],east[0]))return false;
            // All candidate checks above are read-only. Insert the surveyed
            // deck first. A veto by the final three-track check leaves the
            // old network byte identical, including dead edges and node IDs.
            if(g.InsertBridge(west[0],east[0],Kind,era).Count==0)return false;
            void Commit(CityPoint[] lead)
            {
                for(int i=1;i<lead.Length;i++)g.InsertSurveyed(lead[i-1],lead[i],Kind,era);
            }
            Commit(west);Commit(east);
            a=west[west.Length-1];b=east[east.Length-1];
            return true;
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
