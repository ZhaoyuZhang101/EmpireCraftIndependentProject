using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // A layout with retired survey arms is the published plan, not
        // the input to a fresh subdivision of the same historical streets.
        public bool ReshapedFrontage { get; internal set; }
    }

    public sealed partial class CityLayout
    {
        // A growth axis is a reservation, not a constructed road all the way
        // to a square raster boundary. Prune the unserved terminal chain once
        // all gates, lanes, holdings and contracts are known. The regional
        // survey continues at a real gate onto the neighbouring street sheet.
        public int FinishApproaches(CityGrowth city)
        {
            if(city.Contracts!=null || city.Site.Style!=MetropolitanStyle.Auto)return 0;
            int rural=city.Site.UnwalledVillage ? FinishFarmLanes(city) : 0;
            if(city.Era>=4)
            {
                int changes=OpenGreenways(city);
                if(changes>0)city.ReshapedFrontage=true;
                return changes+rural;
            }
            var g=city.Graph;
            var centre=city.Site.Centre;
            var targets=new List<(CityPoint p,double radius)>();
            city.Origins?.AddFrontages(targets);
            foreach(var wall in city.Walls)
            {
                if(wall.Demolished)continue;
                foreach(var p in wall.Gates)targets.Add((p,4.5));
            }
            foreach(var lot in Lots)
            {
                if(lot.Zone==CityZone.Field || lot.Zone==CityZone.Park && city.Site.UnwalledVillage && city.Site.Trade==CountryTrade.Pasture)
                    foreach(var p in lot.Outline)targets.Add((p,12));
                if(lot.Zone==CityZone.Tribe && !lot.Frontage)continue;
                foreach(var b in lot.Buildings)
                    if(b.Kind!=CityBuildingKind.FishingBoat &&
                        (city.Origins==null || b.Facility==null || b.Facility.Survey.HasValue))
                        targets.Add((b.Centre,Math.Max(b.Width,b.Depth)*.5+10));
            }
            // Modern plans are unaffected. Keep a hamlet's physical lane to
            // the nearest market, but not an empty arm beyond the last plot.
            int original=g.Nodes.Count,count=0;
            for(int root=0;root<original;root++)
            {
                if(g.Degree(root)!=1)continue;
                var tip=g.P(root);
                bool reserved=false;
                foreach(var twin in city.Site.Twins)
                    if(CityPoint.Distance(tip,twin.Centre)<.25){reserved=true;break;}
                if(reserved || CityPoint.Distance(tip,centre)<12)continue;
                int at=root;
                while(g.Degree(at)==1 && CityPoint.Distance(g.P(at),centre)>12)
                {
                    StreetEdge edge=null;
                    foreach(int id in g.Nodes[at].Edges)
                        if(g.Edges[id].Alive){edge=g.Edges[id];break;}
                    // A new exterior tee may leave the original surveyed
                    // trunk tip inside its own turning head. Regional routes
                    // still meet it there when the sheet is printed again.
                    if(edge==null || edge.Class!=StreetClass.Trunk || g.GateApproaches?.Contains(edge.Id)==true)break;
                    int next=edge.A==at?edge.B:edge.A;
                    var a=g.P(at);var b=g.P(next);
                    if(CityPoint.Distance(b,centre)>CityPoint.Distance(a,centre)+1)break;
                    double len=CityPoint.Distance(a,b),keepFrom=len;
                    // Respect the opening itself and at least a short straight
                    // throat beyond it, including gates cut through a bridge.
                    foreach(var wall in city.Walls)
                    {
                        if(wall.Demolished || wall.Outline==null)continue;
                        var ring=wall.Outline;
                        for(int j=0;j<ring.Count;j++)
                            if(CityGeometry.Intersect(a,b,ring[j],ring[(j+1)%ring.Count],out double t,out _))
                                keepFrom=Math.Min(keepFrom,t*len-5.5);
                    }
                    foreach(var (p,r) in targets)
                    {
                        if(Math.Abs(p.X-a.X)>len+r || Math.Abs(p.Y-a.Y)>len+r)continue;
                        if(CityGeometry.SegmentDistance(p,a,b,out double t)>r)continue;
                        keepFrom=Math.Min(keepFrom,t*len-Math.Min(4.5,r*.35));
                    }
                    // A plot on the far bank legitimately needs its bridge.
                    // Never cut a span in half or leave a roadway under water.
                    if(keepFrom<len && (edge.Bridge || keepFrom<8))break;
                    if(keepFrom<len-.6)
                    {
                        var p=CityPoint.Lerp(a,b,keepFrom/len);
                        if(city.Site.Terrain?.IsWater(p.X,p.Y)==true)break;
                        int split=g.Split(edge.Id,p);
                        if(split==at || split==next)break;
                        foreach(int id in g.Nodes[at].Edges)
                            if(g.Edges[id].Alive){g.Edges[id].Alive=false;count++;}
                        break;
                    }
                    // Don't pull an approach back through a dry abutment.
                    if(city.Site.Terrain?.IsWater(b.X,b.Y)==true)break;
                    edge.Alive=false;
                    count++;
                    at=next;
                }
            }
            count+=ConnectGateAprons(city);
            if(count!=0)
            {
                Bridges=CityBridgeSurvey.Build(g,city.Era);
                foreach(var wall in city.Walls)
                    wall.Streetside?.CheckBridgeExits(g,city.Site.Terrain,Bridges);
                city.ReshapedFrontage=true;
            }
            return count+rural;
        }

        // Connect occupied grids first. Only then can an empty surveyed
        // fragment be identified without removing a future ring approach.
        int JoinDetachedGrids(CityGrowth city,CityParcelIndex property,out bool unjoined)
        {
            int joined=JoinIndustrialGrids(city,property);
            return joined+RetireDetachedStreets(city,property,out unjoined);
        }

        // GridDistrict leaves a green belt outside the wall. On a narrow
        // peninsula an entire industrial quarter can sit across that belt.
        // Keep the ordinary short infill rule. Once the lots are known, allow
        // one longer approach from a detached grid to an existing ring node.
        int JoinIndustrialGrids(CityGrowth city,CityParcelIndex property)
        {
            var g=city.Graph;
            if(city.Site.Terrain==null || city.Site.Twins.Length!=0 || city.Walls.Count==0)return 0;
            foreach(var wall in city.Walls)if(!wall.Demolished)return 0;
            double half=g.PavedHalfWidth(StreetClass.Arterial);
            int added=0;
            int[] parents=null;
            CityParcelIndex parcels=null;
            int Root(int node)
            {
                while(node!=parents[node])node=parents[node]=parents[parents[node]];
                return node;
            }
            for(int end=0;end<g.Nodes.Count;end++)
            {
                if(g.Degree(end)!=1)continue;
                StreetEdge stem=null;
                foreach(int id in g.Nodes[end].Edges)if(g.Edges[id].Alive){stem=g.Edges[id];break;}
                if(stem==null || stem.Bridge || stem.Class!=StreetClass.Arterial || stem.Era!=4)continue;
                int grid=stem.A==end?stem.B:stem.A;
                var start=g.P(end);var v=start-g.P(grid);
                if(g.Degree(grid)<3 || v.Length<half*3)continue;
                var axis=v.Normalized;
                if(parents==null)
                {
                    parents=new int[g.Nodes.Count];
                    for(int i=0;i<parents.Length;i++)parents[i]=i;
                    foreach(var e in g.Edges)
                        if(e.Alive && e.Class!=StreetClass.Rail)parents[Root(e.A)]=Root(e.B);
                }
                int best=-1;
                double cost=double.PositiveInfinity;
                foreach(var wall in city.Walls)
                {
                    if(wall.RingStreet==null)continue;
                    foreach(var p in wall.RingStreet)
                    {
                        var span=p-start;
                        if(span.Length>94 || span.Length<=50)continue;
                        double aim=CityPoint.Dot(axis,span.Normalized);
                        if(aim<.94)continue;
                        double score=span.Length+180*(1-aim);
                        if(score>=cost)continue;
                        int to=g.FindNode(p,CityStreetGraph.NodeEps);
                        if(to<0 || Root(end)==Root(to) || g.Degree(to)!=2)continue;
                        if(!Clear(end,to,stem))continue;
                        cost=score;best=to;
                    }
                }
                if(best<0 || g.Insert(start,g.P(best),stem.Class,stem.Era).Count==0)continue;
                parents[Root(end)]=Root(best);
                added++;
            }
            return added;

            bool Clear(int from,int to,StreetEdge stem)
            {
                var a=g.P(from);var b=g.P(to);var u=(b-a).Normalized;
                foreach(int id in g.Nodes[to].Edges)
                {
                    var side=g.Edges[id];
                    if(!side.Alive)continue;
                    if(side.Bridge || side.Class!=StreetClass.Arterial || side.Era>=4 ||
                       Math.Abs(CityPoint.Dot((g.PA(side)-g.PB(side)).Normalized,u))>.65)return false;
                }
                if(property.Blocked(a,b,half+.35) || g.Reserves?.Blocked(a,b,half+.35)==true ||
                   heritageIndex?.Blocked(a,b,half+.35)==true || city.Station.HasValue &&
                   CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<30)return false;
                if(parcels==null)
                {
                    parcels=new CityParcelIndex();
                    foreach(var plot in Lots)if(plot.Outline?.Count>=3)parcels.Add(plot.Outline.ToArray());
                }
                if(parcels.Blocked(a,b,half+.14))return false;
                // Require a dry pavement on both surveys, with no intervening
                // intersection, parallel encroachment or bridge landing.
                if(!CityAvenueConnections.DryShoulders(g,a,b,stem.Class))return false;
                int n=(int)Math.Ceiling((b-a).Length);
                for(int i=0;i<=n;i++)
                for(int j=-2;j<=2;j++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/n)+u.Perp*(j*half*.5);
                    if(g.Survey.StopRoad(p.X,p.Y) || g.Survey.IsWater(p.X,p.Y) ||
                       city.Site.Terrain.IsSteep(p.X,p.Y) || city.Site.Terrain.IsWater(p.X,p.Y))return false;
                }
                foreach(int id in g.EdgesNear(a,b,half+18))
                {
                    var e=g.Edges[id];
                    if(e==stem || e.A==to || e.B==to)continue;
                    var x=g.PA(e);var y=g.PB(e);
                    if(CityGeometry.Intersect(a,b,x,y,out _,out _))return false;
                    double guard=half+g.PavedHalfWidth(e.Class)+.25;
                    var finish=b;
                    if(e.Class==StreetClass.Arterial && !e.Bridge && e.Era<4)finish-=u*(guard*1.55);
                    if(CityGeometry.SegmentDistance(x,a,finish,out _)<guard ||
                       CityGeometry.SegmentDistance(y,a,finish,out _)<guard ||
                       CityGeometry.SegmentDistance(a,x,y,out _)<guard ||
                       CityGeometry.SegmentDistance(finish,x,y,out _)<guard)return false;
                }
                return true;
            }
        }
    }
}
