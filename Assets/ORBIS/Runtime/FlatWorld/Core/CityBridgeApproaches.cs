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
                   deck.WaterLength>36 || deck.Length>50 || !Parallel(deck))continue;
                if(RetireEmpty(edge.A,edge.B) || RetireEmpty(edge.B,edge.A))
                {
                    foreach(int id in arm)g.Edges[id].Alive=false;
                    changes+=arm.Count;
                }

                bool RetireEmpty(int far,int near)
                {
                    var point=g.P(far);
                    // Never drop one half of a split span. A dry reach on
                    // both banks is required even for a narrow tributary.
                    if(g.Survey.IsWater(point.X,point.Y) || g.Survey.IsWater(g.P(near).X,g.P(near).Y) ||
                       !Reach(far,16,1) || !Reach(near,26,3))return false;
                    double radius=g.PavedHalfWidth(edge.Class)+13;
                    if(property.Blocked(point,point,radius))return false;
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

            bool Parallel(CityBridge deck)
            {
                var mid=(deck.Start+deck.End)*.5;
                foreach(var other in Bridges)
                {
                    if(other.Edge==deck.Edge || !g.Edges[other.Edge].Alive || other.Marine ||
                       other.Class==StreetClass.Rail || Math.Abs(CityPoint.Dot(deck.Axis,other.Axis))<.78)continue;
                    var offset=(other.Start+other.End)*.5-mid;
                    if(offset.Length<=64 && Math.Abs(CityPoint.Dot(offset,deck.Axis))<17)return true;
                }
                return false;
            }
        }
    }
}
