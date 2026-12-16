using System;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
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
            var access=new (double fromA,double fromB,bool used)[graph.Edges.Count];
            void Serve(CityPoint point,double run,CityBuilding door=null)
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
                if(street?.Class!=StreetClass.Lane)return;
                double span=(graph.PB(street)-graph.PA(street)).Length;
                var old=access[street.Id];
                access[street.Id]=(Math.Min(old.used?old.fromA:span,at*span-run),
                    Math.Min(old.used?old.fromB:span,(1-at)*span-run),true);
            }
            foreach(var lot in Lots)
            {
                foreach(var home in lot.Buildings)
                    Serve(home.Centre,home.Width*.5+(home.VillageWork!=CountryTrade.None?6:3.5),home);
                if(lot.Zone==CityZone.Field || lot.Zone==CityZone.Park)
                    foreach(var p in lot.Outline)Serve(p,2.5);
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
            if(changed!=0)
            {
                city.ReshapedFrontage=true;
                Bridges=CityBridgeSurvey.Build(graph,city.Era);
            }
            return changed;
        }
    }
}
