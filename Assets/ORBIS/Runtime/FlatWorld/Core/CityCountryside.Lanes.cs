using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        struct FarmUse
        {
            internal double fromA,fromB,doorA,doorB;
            internal bool used,occupied;
            internal void Serve(double a,double b,bool door)
            {
                fromA=used?Math.Min(fromA,a):a;
                fromB=used?Math.Min(fromB,b):b;
                used=true;
                if(!door)return;
                doorA=occupied?Math.Min(doorA,a):a;
                doorB=occupied?Math.Min(doorB,b):b;
                occupied=true;
            }
        }

        // GrowVillage surveys room for future grants. Publish the lanes only
        // after assigning the farms and doors. Replaying an earlier survey
        // still uses the full, untrimmed reservation and the original seed.
        int FinishFarmLanes(CityGrowth city)
        {
            if(city.ReshapedFrontage)return 0;
            var graph=city.Graph;
            int original=graph.Nodes.Count,changed=0;
            // Distances that can safely be removed at either end. Keep
            // these on the detached survey, outside the saved street graph.
            var access=new FarmUse[graph.Edges.Count];
            (StreetEdge street,double at,double distance) Nearest(CityPoint point,CityBuilding door=null)
            {
                StreetEdge street=null;
                double best=double.MaxValue,at=0;
                foreach(var edge in graph.Edges)
                {
                    if(!edge.Alive || edge.Bridge || edge.Class>=StreetClass.Expressway)continue;
                    var a=graph.PA(edge);var b=graph.PB(edge);
                    double d=CityGeometry.SegmentDistance(point,a,b,out var t);
                    if(door!=null)
                    {
                        // Same physical side as the existing step. A nearer
                        // parallel back street does not serve a front door.
                        if(Math.Abs(CityPoint.Dot((b-a).Normalized,door.Axis))<.9999 ||
                            CityPoint.Dot(point-CityPoint.Lerp(a,b,t),door.Axis.Perp)<d*.97)continue;
                    }
                    else d-=graph.PavedHalfWidth(edge.Class);
                    if(d>=best)continue;
                    best=d;
                    street=edge;at=t;
                }
                return (street,at,best);
            }
            void Serve(StreetEdge street,double at,double run,bool door)
            {
                if(street==null || street.Class is not (StreetClass.Lane or StreetClass.Trunk))return;
                double span=(graph.PB(street)-graph.PA(street)).Length;
                access[street.Id].Serve(at*span-run,(1-at)*span-run,door);
            }
            foreach(var lot in Lots)
            {
                foreach(var home in lot.Buildings)
                {
                    var door=Nearest(home.Centre,home);
                    Serve(door.street,door.at,home.Width*.5+(home.VillageWork!=CountryTrade.None?6:3.5),true);
                }
                if(lot.Zone==CityZone.Field || lot.Zone==CityZone.Park)
                {
                    // Keep the nearest headland on the whole grant. A far
                    // corner must not preserve another branch beyond the
                    // final home when the field already has closer access.
                    (StreetEdge street,double at,double distance) best=(null,0,double.MaxValue);
                    foreach(var p in lot.Outline)
                    {
                        var route=Nearest(p);
                        if(route.distance<best.distance)best=route;
                    }
                    Serve(best.street,best.at,2.5,false);
                }
            }
            // Remove consecutive unserved leaves up to the first occupied
            // frontage, retaining through routes, junctions and bridgeheads.
            for(int root=0;root<original;root++)
            {
                int at=root;
                while(graph.Degree(at)==1)
                {
                    StreetEdge edge=null;
                    foreach(int id in graph.Nodes[at].Edges)
                        if(graph.Edges[id].Alive){edge=graph.Edges[id];break;}
                    if(edge==null || edge.Class!=StreetClass.Lane || edge.Bridge || edge.Id>=access.Length)break;
                    int next=edge.A==at?edge.B:edge.A;
                    var a=graph.P(at);var b=graph.P(next);
                    if((a-city.Site.Centre).Length<1)break;
                    double length=(b-a).Length;
                    var users=access[edge.Id];
                    if(users.used)
                    {
                        double cut=at==edge.A?users.fromA:users.fromB;
                        if(cut<5)break;
                        var p=CityPoint.Lerp(a,b,cut/length);
                        if(graph.FindNode(p,CityStreetGraph.NodeEps)>=0 || graph.Water(p.X,p.Y) ||
                            graph.Survey?.StopRoad(p.X,p.Y)==true)break;
                        graph.Split(edge.Id,p);
                        foreach(int id in graph.Nodes[at].Edges)
                            if(graph.Edges[id].Alive)graph.Edges[id].Alive=false;
                        changed++;
                        break;
                    }
                    // In a confined fishing hamlet the last few metres
                    // may be its only straight landing for a market cart.
                    if(city.Site.Trade==CountryTrade.Fish && Lots.Count<=VillageHistory.Founding(0) &&
                        length<22 && (a-city.Site.Centre).Length<27)break;
                    if(graph.Water(b.X,b.Y))break;
                    edge.Alive=false;
                    changed++;
                    at=next;
                }
            }
            changed+=JoinWorkingYards(city);
            if(city.Era>=4)ReserveFarmOutlets(city,access);
            if(changed!=0)
            {
                city.ReshapedFrontage=true;
                Bridges=CityBridgeSurvey.Build(graph,city.Era);
            }
            return changed;
        }

        // Join occupied cul-de-sacs only where vans can turn around inside
        // a full, mature block. Grant every numbered address before using
        // spare frontage, so a subsequent household cannot erase the loop.
        int JoinWorkingYards(CityGrowth city)
        {
            var g=city.Graph;
            if(city.Era<4 || city.Site.RuralStage!=2 || city.Site.Trade==CountryTrade.Grain ||
                city.Site.Trade==CountryTrade.Pasture || Lots.Count<VillageHistory.Budget(city.Site.RuralStage,int.MaxValue))return 0;
            var candidates=new List<(int node,CityPoint dir)>();
            foreach(var edge in g.Edges)
            {
                if(!edge.Alive || edge.Bridge || edge.Class!=StreetClass.Lane)continue;
                int leaf=g.Degree(edge.A)==1?edge.A:g.Degree(edge.B)==1?edge.B:-1;
                if(leaf<0)continue;
                var p=g.P(leaf);var q=g.P(leaf==edge.A?edge.B:edge.A);
                var direction=(p-q).Normalized;
                if((p-city.Site.Centre).Length<30 || CityPoint.Dot(direction,(p-city.Site.Centre).Normalized)<.42)continue;
                candidates.Add((leaf,direction));
            }
            if(candidates.Count<2)return 0;
            var reserved=new CityParcelIndex();
            foreach(var lot in Lots)
            {
                reserved.Add(lot.Outline.ToArray());
                var lane=Doorstep(lot)?.Lane;
                if(lane!=null)reserved.Add(lane);
            }
            double width=g.PavedHalfWidth(StreetClass.Lane)+.42;
            for(int i=0;i<candidates.Count;i++)
            for(int j=i+1;j<candidates.Count;j++)
            {
                var (first,from)=candidates[i];var (last,to)=candidates[j];
                var a=g.P(first);var b=g.P(last);
                var axis=(b-a).Normalized;double length=(b-a).Length;
                if(length<16 || length>54 || CityPoint.Dot(from,to)<.68 ||
                    Math.Abs(CityPoint.Dot(from,axis))>.5 || Math.Abs(CityPoint.Dot(to,axis))>.5)continue;
                // Close around an existing row of houses, never around
                // empty land. Keep clear of the yards on *both* streets.
                int inside=0;
                foreach(var lot in Lots)
                foreach(var house in lot.Buildings)
                {
                    double x=CityPoint.Dot(house.Centre-a,axis),y=CityPoint.Dot(house.Centre-a,from);
                    if(x>1 && x<length-1 && y<0 && y> -50)inside++;
                }
                if(inside<3)continue;
                var arc=new CityPoint[length<30?15:19];arc[0]=a;
                var u=a+from*(length*.56);var v=b+to*(length*.56);
                bool open=true;
                for(int k=1;k<arc.Length && open;k++)
                {
                    double t=(double)k/(arc.Length-1),s=1-t;
                    var p=arc[k-1];var q=arc[k]=a*(s*s*s)+u*(3*s*s*t)+v*(3*s*t*t)+b*(t*t*t);
                    var dir=(q-p).Normalized;
                    var frame=CityGeometry.Quad((p+q)*.5,dir,(q-p).Length*.5,width);
                    if(reserved.Blocked(p,q,width) || city.Site.Interferes(frame) ||
                        !OnLand(city,(p+q)*.5,frame) || !GroundOnBank(city,frame)) {open=false;break;}
                    int steps=Math.Max(1,(int)Math.Ceiling((q-p).Length/1.5));
                    for(int h=0;h<=steps && open;h++)
                    {
                        var at=CityPoint.Lerp(p,q,(double)h/steps);
                        for(int side=-1;side<=1;side++)
                        {
                            var r=at+dir.Perp*(width*side);
                            if(g.Blocked(r.X,r.Y) || g.Water(r.X,r.Y) || g.Survey?.StopRoad(r.X,r.Y)==true)
                            {open=false;break;}
                        }
                        if((at-a).Length>width*2 && (at-b).Length>width*2 && g.InPaving(at,width))open=false;
                    }
                }
                if(!open)continue;
                for(int k=1;k<arc.Length;k++)g.InsertSurveyed(arc[k-1],arc[k],StreetClass.Lane,(byte)city.Era);
                return 1;
            }
            return 0;
        }
    }
}
