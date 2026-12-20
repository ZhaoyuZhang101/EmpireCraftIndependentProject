using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // A market frontage may span a block. Follow its existing public
        // streets for up to one block, never jump across water or a back yard.
        HashSet<int> CollectorDestinations()
        {
            var g=Graph;
            var access=new Dictionary<int,double>();
            var queue=new Queue<int>();
            void Offer(int node,double metres)
            {
                if(metres>76 || access.TryGetValue(node,out double best) && best<=metres)return;
                access[node]=metres;
                queue.Enqueue(node);
            }
            void Frontage(CityPoint p,bool kerb=false)
            {
                foreach(int id in g.EdgesNear(p,p,kerb?13:.1))
                {
                    var e=g.Edges[id];
                    if(e.Bridge || e.Class<StreetClass.Street || e.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    double d=CityGeometry.SegmentDistance(p,a,b,out double t);
                    if(d>(kerb?g.PavedHalfWidth(e.Class):0)+CityStreetGraph.NodeEps)continue;
                    double length=(b-a).Length;
                    Offer(e.A,t*length);
                    Offer(e.B,(1-t)*length);
                }
            }
            Frontage(C);
            // A constrained shore town moved its trading crossroads to the
            // surveyed high street when the old paths were retired.
            if(terrainBound && !Themed && Core!=null)Frontage(CityGeometry.Centroid(Core));
            if(PassengerTerminal is CityRailTerminal stop)
                Frontage(stop.Covered?stop.Entrance:stop.Crossing,stop.Covered);
            else if(Station.HasValue)Frontage(Station.Value);
            while(queue.Count>0)
            {
                int at=queue.Dequeue();
                foreach(int id in g.Nodes[at].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class<StreetClass.Street || e.Class>StreetClass.Trunk)continue;
                    Offer(e.A==at?e.B:e.A,access[at]+(g.PA(e)-g.PB(e)).Length);
                }
            }
            return new HashSet<int>(access.Keys);
        }

        // Only the class of an existing, uninterrupted lane may change.
        // Keep the graph, era, addresses and station plot exactly in place.
        internal int PromoteCollectors()
        {
            var g=Graph;
            var goals=CollectorDestinations();
            if(goals.Count==0)return 0;
            var palace=Palace?.ToArray();
            double half=g.PavedHalfWidth(StreetClass.Street)+.18;
            bool Clear(StreetEdge edge)
            {
                if(!edge.Alive || edge.Class!=StreetClass.Lane || edge.Era>=4 || edge.Bridge)return false;
                var a=g.PA(edge);var b=g.PB(edge);
                if(g.Reserves?.Blocked(a,b,half)==true || CityGeometry.TouchesParcel(a,b,half,palace))return false;
                if(Frontages!=null)
                    foreach(var building in Frontages)
                        if(CityGeometry.TouchesParcel(a,b,half,building.Footprint))return false;
                return CityAvenueConnections.DryShoulders(g,a,b,StreetClass.Street);
            }

            int promoted=0;
            foreach(var wall in Walls)
            {
                var line=wall.RingStreet;
                if(!wall.Demolished || wall.Era<2 || line==null || line.Count<3)continue;
                // Project both arms of each surviving ring junction onto
                // the original wall. Closing the polygon handles the seam.
                var ring=new Dictionary<int,(double at,int arms)>();
                var seen=new HashSet<int>();
                double perimeter=0;
                for(int i=0;i<line.Count;i++)
                {
                    var a=line[i];var b=line[(i+1)%line.Count];
                    double length=(b-a).Length;
                    foreach(int id in g.EdgesNear(a,b,.5))
                    {
                        var e=g.Edges[id];
                        if(e.Era!=wall.Era || e.Bridge || e.Class<StreetClass.Street || e.Class>StreetClass.Arterial ||
                           CityGeometry.SegmentDistance(g.PA(e),a,b,out double t)>.5 ||
                           CityGeometry.SegmentDistance(g.PB(e),a,b,out double u)>.5 || !seen.Add(id))continue;
                        Mark(e.A,t);Mark(e.B,u);
                    }
                    perimeter+=length;

                    void Mark(int node,double t)
                    {
                        ring.TryGetValue(node,out var old);
                        ring[node]=(perimeter+length*t,old.arms+1);
                    }
                }
                var routes=new List<(double at,double length,List<int> edges)>();
                foreach(var entry in ring)
                {
                    int start=entry.Key;
                    if(entry.Value.arms<2 || g.StreetDegree(start)<3)continue;
                    foreach(int id in g.Nodes[start].Edges)
                    {
                        var edge=g.Edges[id];
                        if(!edge.Alive || edge.Class!=StreetClass.Lane || edge.Era>=4)continue;
                        var chain=new List<int>();
                        double length=0;
                        int at=start;
                        while(edge!=null && Clear(edge))
                        {
                            int next=edge.A==at?edge.B:edge.A;
                            if(ring.ContainsKey(next) || !CityGeometry.Contains(line,(g.P(at)+g.P(next))*.5))break;
                            length+=(g.P(at)-g.P(next)).Length;
                            chain.Add(edge.Id);
                            if(goals.Contains(next))
                            {
                                if(length>=140-1e-7 && (g.P(start)-g.P(next)).Length>=length*.8)
                                    routes.Add((entry.Value.at,length,chain));
                                break;
                            }
                            edge=g.AlongStreet(edge,next);
                            at=next;
                        }
                    }
                }

                // Pick a continuous run first, favouring a 115 m interval.
                // A break in the available frontage starts a separate run.
                var chosen=new List<double>();
                while(routes.Count>0)
                {
                    int best=-1;
                    double error=double.MaxValue,longest=0;
                    for(int i=0;i<routes.Count;i++)
                    {
                        var r=routes[i];
                        double gap=double.MaxValue;
                        foreach(double at in chosen)
                        {
                            double d=Math.Abs(at-r.at);
                            gap=Math.Min(gap,Math.Min(d,perimeter-d));
                        }
                        if(gap<95-1e-7)continue;
                        double miss=gap<=135?Math.Abs(gap-115):42;
                        // Start a new run at an actual pair if possible. A
                        // central spur mustn't displace both of its neighbours.
                        if(gap>135)
                            foreach(var other in routes)
                            {
                                double d=Math.Abs(r.at-other.at);
                                d=Math.Min(d,perimeter-d);
                                if(d>=95 && d<=135)miss=Math.Min(miss,Math.Abs(d-115)+21);
                            }
                        if(miss>error || miss==error && r.length<=longest)continue;
                        best=i;error=miss;longest=r.length;
                    }
                    if(best<0)break;
                    var route=routes[best];
                    routes.RemoveAt(best);
                    if(route.edges.Exists(id=>g.Edges[id].Class!=StreetClass.Lane))continue;
                    chosen.Add(route.at);
                    foreach(int id in route.edges)g.Edges[id].Class=StreetClass.Street;
                    promoted++;
                }
            }
            return promoted;
        }
    }
}
