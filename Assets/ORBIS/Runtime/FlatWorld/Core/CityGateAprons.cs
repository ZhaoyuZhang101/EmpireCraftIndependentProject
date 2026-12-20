using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetGraph
    {
        // A short exterior wicket lane is part of the gate symbol as well
        // as the ordinary street graph. Keep it visible on the town sheet.
        internal HashSet<int> GateApproaches;
    }

    public sealed partial class CityLayout
    {
        // A field lane can meet the curtain almost tangentially. Its final
        // vertex is the mouth of the gate, not a destination in the grass.
        // Look for a real public road outside the same curtain. Publish a
        // tee with the same graph, widths and cuts as any other city street.
        int ConnectGateAprons(CityGrowth city)
        {
            var g=city.Graph;
            if(city.Era<2 || city.Era>3 || city.Site.Twins.Length!=0 || city.Walls.Count==0)return 0;
            var curtains=new CityParcelIndex();
            var portals=CityStreetWallPlan.RoadFrontage(city,curtains);
            CityParcelIndex parcels=null;
            int changes=0;
            var ground=city.Site.Terrain;
            var physical=(ground as ICityRoadSurvey)?.StreetGround;
            double half=g.PavedHalfWidth(StreetClass.Lane);
            foreach(var gate in portals)
            {
                if(gate.WaterGate)continue;
                int tip=-1;
                StreetEdge stem=null;
                foreach(int id in g.EdgesNear(gate.Centre,gate.Centre,2))
                {
                    var e=g.Edges[id];
                    if(e.Bridge || e.Class>=StreetClass.Expressway ||
                        CityGeometry.SegmentDistance(gate.Centre,g.PA(e),g.PB(e),out _)>1.4)continue;
                    int n=g.Degree(e.A)==1?e.A:-1;
                    if(g.Degree(e.B)==1 && (n<0 || (g.PB(e)-gate.Centre).Length<(g.PA(e)-gate.Centre).Length))n=e.B;
                    if(n<0 || (g.P(n)-gate.Centre).Length>8 ||
                        CityPoint.Dot(g.P(n)-gate.Centre,gate.Outside)<-.1)continue;
                    tip=n; stem=e;break;
                }
                if(tip<0)continue;
                if(parcels==null)
                {
                    parcels=new CityParcelIndex();
                    foreach(var lot in Lots)
                    {
                        if(lot.Zone==CityZone.Field || lot.Zone==CityZone.Park || lot.Zone==CityZone.Palace)
                            parcels.Add(lot.Outline?.ToArray());
                        foreach(var b in lot.Buildings)parcels.Add(b.Footprint);
                    }
                    foreach(var b in Facilities)parcels.Add(b.Footprint);
                }
                var start=g.P(tip);
                var entering=(start-g.P(stem.A==tip?stem.B:stem.A)).Normalized;
                double best=68;
                CityPoint[] route=null;
                foreach(int id in g.EdgesNear(start,start,best))
                {
                    var road=g.Edges[id];
                    if(road==stem || road.Bridge || road.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(road);var b=g.PB(road);
                    if(CityGeometry.SegmentDistance(start,a,b,out var foot)>best ||
                        Math.Max(CityPoint.Dot(a-gate.Centre,gate.Outside),
                            CityPoint.Dot(b-gate.Centre,gate.Outside))<2)continue;
                    Offer(road,CityPoint.Lerp(a,b,foot));
                    Offer(road,a);Offer(road,b);
                    // Squeeze between the curtain and the land boundary if
                    // the perpendicular route runs through the gate pier.
                    var delta=(b-a).Normalized;
                    Follow(road,delta);
                    var axis=Math.Abs(delta.X)>Math.Abs(delta.Y)?new CityPoint(1,0):new CityPoint(0,1);
                    if(Math.Abs(CityPoint.Dot(delta,axis))<.999999)Follow(road,axis);
                }
                if(route==null || !g.JoinAvenues(route,StreetClass.Lane,(byte)city.Era))continue;
                var ink=g.GateApproaches??=new HashSet<int>();
                ink.Add(stem.Id);
                for(int i=1;i<route.Length;i++)
                {
                    int at=g.FindNode(route[i],CityStreetGraph.NodeEps);
                    if(at<0)continue;
                    foreach(int id in g.Nodes[at].Edges)
                        if(g.Edges[id].Alive && g.Edges[id].Class<StreetClass.Expressway)ink.Add(id);
                }
                changes++;

                void Follow(StreetEdge road,CityPoint outward)
                {
                    if(CityPoint.Dot(outward,gate.Outside)<0)outward*= -1;
                    if(CityPoint.Dot(outward,gate.Outside)<.5)return;
                    var a=g.PA(road);var b=g.PB(road);
                    double d=CityPoint.Dot(b-a,outward);
                    if(Math.Abs(d)<2)return;
                    double startAt=CityPoint.Dot(a-start,outward);
                    double low=Math.Max(1.5,Math.Min(startAt,startAt+d));
                    double high=Math.Min(14,Math.Max(startAt,startAt+d));
                    if(high<low)return;
                    var side=outward.Perp;
                    if(CityPoint.Dot(a+b-start*2,side)<0)side*= -1;
                    double span=CityPoint.Dot(a+b-start*2,side)*.5;
                    if(span<8 || span>=best+1 || CityPoint.Dot(side,entering)<-.55)return;
                    CityPoint End(double offset)=>CityPoint.Lerp(a,b,(offset-startAt)/d);
                    // A land boundary can cut the receiving road obliquely.
                    // Find the last dry lane centre, including its full kerb.
                    if(!Dry(End(high)+outward*half))
                    {
                        double limit=high;
                        high=low;
                        for(int i=0;i<16;i++)
                        {
                            double test=(limit+high)*.5;
                            if(Dry(End(test)+outward*half))high=test;
                            else limit=test;
                        }
                    }
                    for(double distance=high;distance>=low;distance-=1.5)
                    {
                        var elbow=start+side*Math.Min(span*.33,Math.Max(2.5,distance))+outward*distance;
                        Offer(road,End(distance),elbow);
                        Offer(road,End(distance),start+outward*distance);
                    }
                }

                void Offer(StreetEdge road,CityPoint end,CityPoint? via=null)
                {
                    var bend=via??end;
                    double length=(bend-start).Length+(end-bend).Length;
                    if(length>=best || length<3 || (bend-start).Length<1.5 || via.HasValue && (end-bend).Length<2 ||
                        CityPoint.Dot((bend-start).Normalized,entering)<-.25 ||
                        CityPoint.Dot((bend-start).Normalized,gate.Outside)<.04 ||
                        CityPoint.Dot(end-gate.Centre,gate.Outside)<1.75 ||
                        Math.Abs(CityPoint.Dot((end-(via??start)).Normalized,(g.PB(road)-g.PA(road)).Normalized))>.64)
                        return;
                    if(!Clear(start,bend,stem,road) || via.HasValue && !Clear(bend,end,stem,road))return;
                    best=length;
                    route=via.HasValue?new[]{start,bend,end}:new[]{start,end};
                }
            }
            return changes;

            bool Dry(CityPoint p) => city.Field.Inside(p) &&
                (ground==null || !ground.IsWater(p.X,p.Y) && !ground.IsSteep(p.X,p.Y)) &&
                g.Survey?.StopRoad(p.X,p.Y)!=true &&
                (physical==null || !physical.IsWater(p.X,p.Y) && !physical.IsSteep(p.X,p.Y) &&
                    !physical.StopRoad(p.X,p.Y));

            bool Clear(CityPoint a,CityPoint b,StreetEdge source,StreetEdge recipient)
            {
                if(curtains.Blocked(a,b,half) || parcels.Blocked(a,b,half+.2) ||
                    g.Reserves?.Blocked(a,b,half+.2)==true)return false;
                foreach(int id in g.EdgesNear(a,b,half+7))
                {
                    var e=g.Edges[id];
                    if(e==source || e==recipient)continue;
                    var p=g.PA(e);var q=g.PB(e);
                    double width=half+g.PavedHalfWidth(e.Class);
                    if(CityGeometry.Intersect(a,b,p,q,out _,out _) ||
                        CityGeometry.SegmentDistance(a,p,q,out _)<width ||
                        CityGeometry.SegmentDistance(b,p,q,out _)<width ||
                        CityGeometry.SegmentDistance(p,a,b,out _)<width ||
                        CityGeometry.SegmentDistance(q,a,b,out _)<width)return false;
                }
                var normal=(b-a).Normalized.Perp*half;
                int steps=(int)Math.Ceiling((b-a).Length*2);
                for(int i=0;i<=steps;i++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/steps);
                    if(!Dry(p) || !Dry(p+normal) || !Dry(p-normal))return false;
                }
                return true;
            }
        }
    }
}
