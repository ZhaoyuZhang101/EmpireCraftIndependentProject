using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // A founding survey can end at a coastal limit immediately after
        // fording a small stream. Do not build a second bridge to a few
        // metres of empty bank when a neighbouring crossing already exists.
        // Resolve on the final parcels, before registering roads with the
        // map, walking graph, intercity joins or vehicle routing.
        int FinishBridgeApproaches(CityGrowth city,CityParcelIndex property)
        {
            var g=city.Graph;
            if(Bridges.Count<2 || city.Site.Twins.Length!=0)return 0;
            int changes=0;
            var arm=new List<int>();
            foreach(var deck in Bridges)
            {
                var edge=g.Edges[deck.Edge];
                if(!edge.Alive || !edge.Bridge || edge.Class!=StreetClass.Arterial || deck.Marine ||
                   deck.WaterLength>36 || deck.Length>50)continue;
                if(RetireEmpty(edge.A,edge.B) || RetireEmpty(edge.B,edge.A))
                {
                    foreach(int id in arm)g.Edges[id].Alive=false;
                    changes+=arm.Count;
                }
                else if(edge.Era>=4 && (ShareCrossing(city,property,deck,edge.A,edge.B) ||
                        ShareCrossing(city,property,deck,edge.B,edge.A)))changes++;

                bool RetireEmpty(int far,int near)
                {
                    var point=g.P(far);
                    // Never drop one half of a split span. A dry reach on
                    // both banks is required even for a narrow tributary.
                    if(g.Survey.IsWater(point.X,point.Y) || g.Survey.IsWater(g.P(near).X,g.P(near).Y) ||
                       !Reach(far,16,1) || !Reach(near,26,3))return false;
                    double radius=g.PavedHalfWidth(edge.Class)+13;
                    if(property.Blocked(point,point,radius) || !Parallel(deck,near))return false;
                    foreach(var wall in city.Walls)
                        if(!wall.Demolished)foreach(var gate in wall.Gates)
                            if(CityGeometry.SegmentDistance(gate,point,g.P(near),out _)<32)return false;
                    if(g.Reserves!=null && g.Reserves.Blocked(point,g.P(near),radius))return false;
                    arm.Add(edge.Id);
                    return true;
                }

                bool Reach(int at,double remaining,int endDegree)
                {
                    if(endDegree==1)arm.Clear();
                    int prev=edge.Id;
                    while(g.Degree(at)==2)
                    {
                        StreetEdge approach=null;
                        foreach(int id in g.Nodes[at].Edges)
                            if(id!=prev && g.Edges[id].Alive){approach=g.Edges[id];break;}
                        if(approach==null || approach.Class!=edge.Class || approach.Bridge ||
                           approach.Era!=edge.Era)return false;
                        int next=approach.A==at?approach.B:approach.A;
                        var a=g.P(at);var b=g.P(next);
                        remaining-=(b-a).Length;
                        if(remaining<0 || g.Reserves!=null && g.Reserves.Blocked(a,b,deck.Half+1))return false;
                        if(endDegree==1 && property.Blocked(a,b,deck.Half+13))return false;
                        // A house on the near bank can face the parent road.
                        // Keep any frontage that actually needs this arm.
                        if(endDegree==3 && property.LastAddress(b,a,deck.Half+4)>deck.Half+1)return false;
                        arm.Add(approach.Id);
                        at=next;prev=approach.Id;
                    }
                    if(endDegree==1)return g.Degree(at)==1;
                    int ways=0;
                    foreach(int id in g.Nodes[at].Edges)
                        if(g.Edges[id].Alive && g.Edges[id].Class<StreetClass.Expressway)ways++;
                    return ways>=3;
                }
            }
            if(changes>0)Bridges=CityBridgeSurvey.Build(g,city.Era);
            return changes;

            bool Parallel(CityBridge deck,int near)
            {
                var mid=(deck.Start+deck.End)*.5;
                foreach(var other in Bridges)
                {
                    if(other.Edge==deck.Edge || !g.Edges[other.Edge].Alive || other.Marine ||
                       other.Class==StreetClass.Rail || Math.Abs(CityPoint.Dot(deck.Axis,other.Axis))<.78)continue;
                    var offset=(other.Start+other.End)*.5-mid;
                    if(offset.Length>64 || Math.Abs(CityPoint.Dot(offset,deck.Axis))>=17)continue;
                    var road=g.Edges[other.Edge];
                    var side=g.P(near)-mid;
                    int land=CityPoint.Dot(g.PA(road)-g.PB(road),side)>0?road.A:road.B;
                    if(SameApproach(g,near,land,102))return true;
                }
                return false;
            }
        }

        // An industrial cul-de-sac on the opposite bank should turn onto
        // the established road before the abutment, instead of acquiring
        // another full width deck. Do this only for a single new terminal
        // street. Never move the last loading entrance or either through axis.
        bool ShareCrossing(CityGrowth city,CityParcelIndex plots,CityBridge deck,int far,int near)
        {
            var g=city.Graph;
            if(g.Degree(near)<3 || g.Degree(far)!=2)return false;
            StreetEdge branch=null;
            foreach(int i in g.Nodes[far].Edges)
                if(i!=deck.Edge && g.Edges[i].Alive)branch=g.Edges[i];
            if(branch==null || branch.Era!=g.Edges[deck.Edge].Era || branch.Bridge ||
                branch.Class!=StreetClass.Arterial)return false;
            int leaf=branch.A==far?branch.B:branch.A;
            if(g.Degree(leaf)!=1)return false;
            var a=g.P(leaf);var b=g.P(far);var dir=(b-a).Normalized;
            var outward=(g.P(near)-b).Normalized;
            double length=(b-a).Length;
            if(length<36 || length>160 || CityPoint.Dot(dir,outward)<.86)return false;
            const StreetClass kind=StreetClass.Street;
            double half=g.PavedHalfWidth(kind);
            foreach(var older in Bridges)
            {
                var parent=g.Edges[older.Edge];
                if(!parent.Alive || parent.Era>=branch.Era || older.Marine ||
                    parent.Class>StreetClass.Trunk || parent.Class<StreetClass.Street ||
                    Math.Abs(CityPoint.Dot(older.Axis,outward))<.85)continue;
                int start=CityPoint.Dot(g.PA(parent)-g.PB(parent),outward)<0?parent.A:parent.B;
                int gate=parent.A==start?parent.B:parent.A;
                double separation=(g.P(start)-b).Length;
                if(separation>Math.Max(22,(deck.Half+older.Half)*1.95) ||
                    (g.P(gate)-g.P(near)).Length>32 ||
                    !SameApproach(g,near,gate,44))continue;
                // Walk the far bank. A curve sample where two dry shoulders
                // meet gives a true T, with a setback from the bridge apex.
                int node=start,prev=older.Edge;
                double along=0;
                while(along<52 && g.Degree(node)==2)
                {
                    StreetEdge next=null;
                    foreach(int i in g.Nodes[node].Edges)
                        if(i!=prev && g.Edges[i].Alive)next=g.Edges[i];
                    if(next==null || next.Bridge || next.Class>StreetClass.Trunk)break;
                    int to=next.A==node?next.B:next.A;
                    var q=g.P(node);
                    var v=(g.P(to)-q).Normalized;
                    if(along>older.Half+half+3)
                    {
                        var u=(q-g.P(g.Edges[prev].A==node?g.Edges[prev].B:g.Edges[prev].A)).Normalized;
                        var normal=(v+u).Normalized.Perp;
                        if(CityPoint.Dot(normal,dir)<0)normal=normal*(-1);
                        double sine=CityPoint.Cross(dir,normal);
                        if(Math.Abs(sine)>.14 && CityPoint.Dot(normal,dir)>.28 &&
                           Math.Abs(CityPoint.Dot(u,normal))<.5)
                        {
                            double turn=CityPoint.Cross(q-a,normal)/sine;
                            var corner=a+dir*turn;
                            var stem=q-corner;
                            double offset=stem.Length;
                            if(turn>Math.Max(16,length*.34) && turn<length-10 && offset>12 &&
                               offset<51 && CityPoint.Dot(stem,normal)>0 &&
                               offset+turn<length+deck.Length*.65 &&
                               plots.LastAddress(a,b,deck.Half+8)<turn+half &&
                               Connect(node,corner,q,normal,Math.Min(turn,offset)))return true;
                        }
                    }
                    along+=(g.P(to)-q).Length;
                    prev=next.Id;node=to;
                }
            }
            return false;

            bool Connect(int node,CityPoint corner,CityPoint end,CityPoint normal,double room)
            {
                double trim=Math.Min(room*.36,10);
                var p=corner-dir*trim;
                var q=corner+normal*trim;
                var walk=new CityPoint[7];
                walk[0]=a;walk[6]=end;
                for(int i=0;i<=4;i++)
                {
                    double t=i*.25;
                    walk[i+1]=CityPoint.Lerp(CityPoint.Lerp(p,corner,t),CityPoint.Lerp(corner,q,t),t);
                }
                for(int i=1;i<walk.Length;i++)
                {
                    var x=walk[i-1];var z=walk[i];
                    if((x-z).Length<.4 || plots.Blocked(x,z,half+.6) ||
                        g.Reserves!=null && g.Reserves.Blocked(x,z,half+.6) ||
                        !CityAvenueConnections.DryShoulders(g,x,z,kind))return false;
                    foreach(int j in g.EdgesNear(x,z,half+17))
                    {
                        if(j==branch.Id || j==deck.Edge)continue;
                        var other=g.Edges[j];var v=g.PA(other);var w=g.PB(other);
                        if(CityGeometry.Intersect(x,z,v,w,out double fraction,out _) &&
                           (i!=walk.Length-1 || fraction<.9999))return false;
                        var scope=half+g.PavedHalfWidth(other.Class)+.6;
                        if(CityGeometry.SegmentDistance(x,v,w,out _)<scope ||
                           i<walk.Length-1 && CityGeometry.SegmentDistance(z,v,w,out _)<scope)return false;
                        if(other.A!=node && other.B!=node && (TooClose(other.A,v) || TooClose(other.B,w)))
                            return false;

                        bool TooClose(int k,CityPoint vertex)
                        {
                            if(CityGeometry.SegmentDistance(vertex,x,z,out _)>=scope)return false;
                            // The old lane may turn on several closely spaced
                            // samples. Accept its own shoulder inside the T,
                            // never a geometrically close but separate lane.
                            return i!=walk.Length-1 || (vertex-end).Length>scope ||
                                !SameApproach(g,k,node,scope*1.12);
                        }
                    }
                }
                // Every segment is dry, free of lots and has no crossings.
                // Commit in one pass after all checks, keeping the two nodes.
                branch.Alive=false;
                g.Edges[deck.Edge].Alive=false;
                for(int i=1;i<walk.Length;i++)g.InsertSurveyed(walk[i-1],walk[i],kind,branch.Era);
                return true;
            }
        }

        // Spatial proximity alone cannot prove that the two entrances
        // share a road. A cliff or a divided junction may separate them.
        static bool SameApproach(CityStreetGraph g,int a,int b,double budget)
        {
            if(a==b)return true;
            var cost=new Dictionary<int,double>{{a,0}};
            var pending=new Queue<int>();pending.Enqueue(a);
            while(pending.Count>0)
            {
                int node=pending.Dequeue();
                foreach(int i in g.Nodes[node].Edges)
                {
                    var e=g.Edges[i];
                    if(!e.Alive || e.Bridge || e.Class>StreetClass.Trunk)continue;
                    int next=e.A==node?e.B:e.A;
                    double metres=cost[node]+(g.P(node)-g.P(next)).Length;
                    if(metres>budget || cost.TryGetValue(next,out double old) && old<=metres)continue;
                    if(next==b)return true;
                    cost[next]=metres;pending.Enqueue(next);
                }
            }
            return false;
        }
    }
}
