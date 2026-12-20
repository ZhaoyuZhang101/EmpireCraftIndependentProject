using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // Two built-up frontages can end just short of one another when
        // the industrial grid and its later avenues follow different axes.
        // Publish a two-lane link only between existing public street ends.
        // Never widen, split, rotate or remove either approach.
        int ConnectFrontageGaps(CityGrowth city,CityParcelIndex built)
        {
            var site=city.Site;
            if(city.Era!=5 || site.District==null || site.Twins.Length!=0)return 0;
            foreach(var wall in city.Walls)if(!wall.Demolished)return 0;
            var g=city.Graph;
            const double reach=60;
            const StreetClass kind=StreetClass.Street;
            CityParcelIndex parcels=null;
            double[] distances=null;
            Queue<int> pending=null;
            int made=0;
            for(int start=0;start<g.Nodes.Count;start++)
            {
                if(g.Degree(start)!=1)continue;
                StreetEdge first=null;
                foreach(int id in g.Nodes[start].Edges)if(g.Edges[id].Alive){first=g.Edges[id];break;}
                if(!Eligible(first,start))continue;
                var a=g.P(start);
                var back=g.P(Other(first,start));
                double best=double.PositiveInfinity;
                CityPoint[] chosen=null;
                foreach(int id in g.Nearby(a,a,reach))
                {
                    var second=g.Edges[id];
                    if(second==first || second.Class!=kind && first.Class!=kind)continue;
                    int end=g.Degree(second.A)==1?second.A:second.B;
                    if(end<=start || g.Degree(end)!=1)continue;
                    var b=g.P(end);
                    double gap=(b-a).Length;
                    if(gap<18 || gap>reach || gap>=best || !Eligible(second,end))continue;
                    var next=g.P(Other(second,end));
                    var axis=(b-a).Normalized;
                    double u=CityPoint.Dot((a-back).Normalized,axis),v=CityPoint.Dot((next-b).Normalized,axis);
                    if(Math.Min(u,v)<0 || Math.Max(u,v)<.5 ||
                       CityBridgeAlignment.Radius(back,a,b)<Minimum(first) ||
                       CityBridgeAlignment.Radius(a,b,next)<Minimum(second))continue;
                    var link=new[]{a,b};
                    if(!ClearAvenueBend(city,built,ref parcels,link,kind,e=>e==first || e==second,Reserved) ||
                       !LongDetour(start,end,8*gap))continue;
                    best=gap;
                    chosen=link;
                }
                if(chosen!=null && g.JoinAvenues(chosen,kind,(byte)city.Era))made++;
            }
            return made;

            int Other(StreetEdge e,int n)=>e.A==n?e.B:e.A;
            double Minimum(StreetEdge e)=>e.Class==StreetClass.Arterial?CityGrowth.AvenueMinimum:24;
            bool Eligible(StreetEdge e,int n)
            {
                if(e==null || e.Bridge || !(e.Era==4 && e.Class==kind || e.Era==5 && e.Class==StreetClass.Arterial) ||
                   g.GateApproaches?.Contains(e.Id)==true || SurveyedOutlet(e.Id,out _) || FarmApproach(e.Id,out _))return false;
                int hub=Other(e,n);
                if(g.StreetDegree(hub)<2 || g.IsSlipArm(e,hub) || site.PlannedExit(g.P(n),12))return false;
                return built.Blocked(g.P(n),g.P(hub),g.PavedHalfWidth(e.Class)+14);
            }
            bool Reserved(CityPoint a,CityPoint b,double width)=>
                city.RimReserved(a,b,width,null,null,this) ||
                site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,width));

            // Saturate longer distances just beyond the threshold. This
            // distinguishes a disconnected ward (handled separately) from
            // two addresses on the same network with a long way around.
            bool LongDetour(int from,int to,double limit)
            {
                distances??=new double[g.Nodes.Count];
                Array.Fill(distances,double.PositiveInfinity);
                pending??=new Queue<int>();
                pending.Clear();
                distances[from]=0;
                pending.Enqueue(from);
                while(pending.Count>0)
                {
                    int at=pending.Dequeue();
                    foreach(int id in g.Nodes[at].Edges)
                    {
                        var road=g.Edges[id];
                        if(!road.Alive || road.Class is StreetClass.Lane or StreetClass.Rail)continue;
                        int next=Other(road,at);
                        if(distances[next]<=distances[at])continue;
                        double d=Math.Min(limit+1,distances[at]+(g.P(at)-g.P(next)).Length);
                        if(next==to && d<=limit)return false;
                        if(d>=distances[next])continue;
                        distances[next]=d;
                        pending.Enqueue(next);
                    }
                }
                return !double.IsInfinity(distances[to]);
            }
        }
    }
}
