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
                    if(b.Kind!=CityBuildingKind.FishingBoat)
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
                    if(edge==null || edge.Class!=StreetClass.Trunk)break;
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
            if(count!=0)
            {
                Bridges=CityBridgeSurvey.Build(g,city.Era);
                city.ReshapedFrontage=true;
            }
            return count+rural;
        }
    }
}
