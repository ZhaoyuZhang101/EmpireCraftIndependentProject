// -cityMode StreetBends. Audit the delivered walk links and live signal arms.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        // Run on the full, immutable district. Derive host edges from the
        // final A* crossing geometry, without using the candidate list, its
        // cached exclusion distances or any pre-clipping road mouths.
        internal static string CheckPublishedCrossings(CityGrowth city,CityLayout layout,int key)
        {
            var g=city.Graph;
            // Ground() also checks plot extents and the full building width
            // and depth beyond the last road. Include edge parcel buffers.
            double extent=city.Site.HalfExtent*2;
            foreach(var n in g.Nodes)
                extent=Math.Max(extent,Math.Max(Math.Abs(n.P.X),Math.Abs(n.P.Y)));
            var sheet=Bake(city,layout,default,extent+160);
            if(!sheet.WholePlan)throw new InvalidOperationException("Incomplete district "+key);
            var survey=new CityCrossingSurvey(g,layout);
            var stations=new Dictionary<int,List<double>>();
            int avenues=0,locals=0,avenuePairs=0,streetPairs=0,signals=0,protectedTips=0;
            double avenueGap=double.PositiveInfinity,streetGap=double.PositiveInfinity;
            foreach(var (a,b) in sheet.Crossings)
            {
                var p=(a+b)*.5;
                var across=(a-b).Normalized;
                StreetEdge road=null;
                double error=double.PositiveInfinity;
                foreach(int id in g.EdgesNear(p,p,1))
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Class>=StreetClass.Expressway ||
                       CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)>1e-5 ||
                       Math.Abs(CityPoint.Dot((g.PA(e)-g.PB(e)).Normalized,across))>1e-6)continue;
                    double d=Math.Abs(2*g.PavedHalfWidth(e.Class)-(a-b).Length);
                    if(d<error){road=e;error=d;}
                }
                if(road==null)throw new InvalidOperationException($"Crossing without a road #{key} at {p}");
                if(road.Class==StreetClass.Lane)continue;
                if(road.Class==StreetClass.Street)locals++;
                else
                {
                    avenues++;
                    if(!survey.HasCrossingDestination(road,p,across) ||
                       !survey.HasCrossingDestination(road,p,across*(-1)))
                        throw new InvalidOperationException($"Unserved zebra #{key} edge {road.Id} at {p}");
                }
                if(!stations.TryGetValue(road.Id,out var list))stations[road.Id]=list=new List<double>();
                list.Add((p-g.PA(road)).Length);
            }
            // Independently find reciprocal through pairs. A short link or
            // a new driveway must not reset the distance along the boulevard.
            StreetEdge Forward(StreetEdge road,int at)
            {
                int degree=0;
                foreach(int id in g.Nodes[at].Edges)
                    if(g.Edges[id].Alive && g.Edges[id].Class!=StreetClass.Rail)degree++;
                var axis=(g.P(at)-g.P(road.A==at?road.B:road.A)).Normalized;
                double best=degree==2?-.34:.60;
                StreetEdge result=null;
                foreach(int id in g.Nodes[at].Edges)
                {
                    var other=g.Edges[id];
                    if(!other.Alive || other==road || other.Class!=road.Class)continue;
                    var u=(g.P(other.A==at?other.B:other.A)-g.P(at)).Normalized;
                    double dot=CityPoint.Dot(axis,u);
                    if(dot>best){result=other;best=dot;}
                }
                return result;
            }
            foreach(var item in stations)
            {
                var host=g.Edges[item.Key];
                void Record(double gap)
                {
                    bool local=host.Class==StreetClass.Street;
                    if(gap+1e-6<(local?32:60))
                        throw new InvalidOperationException($"Short zebra spacing #{key} {host.Id} {gap:R}m");
                    if(local){streetGap=Math.Min(streetGap,gap);streetPairs++;}
                    else{avenueGap=Math.Min(avenueGap,gap);avenuePairs++;}
                }
                var marks=item.Value;
                marks.Sort();
                for(int k=1;k<marks.Count;k++)Record(marks[k]-marks[k-1]);
                void Neighbour(int at,double distance)
                {
                    var road=host;
                    for(int steps=0;steps<=g.Edges.Count;steps++)
                    {
                        var next=Forward(road,at);
                        if(next==null || Forward(next,at)!=road)return;
                        double span=(g.PB(next)-g.PA(next)).Length;
                        if(stations.TryGetValue(next.Id,out var others))
                        {
                            // A tiny closed ring can meet the other end of
                            // this same segment before meeting another one.
                            if(host.Id<next.Id || host==next && host.A==at && marks.Count>1)
                                Record(distance+others.Min(x=>next.A==at?x:span-x));
                            return;
                        }
                        distance+=span;road=next;at=next.A==at?next.B:next.A;
                    }
                    throw new InvalidOperationException("Invalid street cycle "+host.Id);
                }
                Neighbour(host.A,marks[0]);
                Neighbour(host.B,(g.PB(host)-g.PA(host)).Length-marks[marks.Count-1]);
            }
            if(sheet.Signals!=null)
            {
                var squares=CityStreetGraph.SignalSquares(layout);
                foreach(var arm in sheet.Signals.Arms)
                {
                    signals++;
                    var edge=g.Edges[arm.Edge];
                    if(!g.IsSignalApproach(edge,arm.Node,layout,squares))
                        throw new InvalidOperationException($"Invalid signal arm #{key} {edge.Id}");
                    int at=arm.Node;
                    double length=0;
                    while(length<65)
                    {
                        length+=(g.PA(edge)-g.PB(edge)).Length;
                        if(length>=65)break;
                        at=edge.A==at?edge.B:edge.A;
                        int degree=0;
                        StreetEdge next=null;
                        foreach(int id in g.Nodes[at].Edges)
                        {
                            var e=g.Edges[id];
                            if(!e.Alive || e.Class==StreetClass.Rail)continue;
                            degree++;
                            if(e!=edge && e.Class==edge.Class && !e.Bridge)next=e;
                        }
                        if(degree==1)protectedTips++;
                        if(degree!=2 || next==null)break;
                        edge=next;
                    }
                }
            }
            string Minimum(double gap)=>double.IsInfinity(gap)?"n/a":gap.ToString("F4")+"m";
            return $"CROSSINGS #{key} all={sheet.Crossings.Count} avenue={avenues} pairs={avenuePairs} min={Minimum(avenueGap)} "+
                $"street={locals} pairs={streetPairs} min={Minimum(streetGap)} arms={signals} protectedTips={protectedTips} "+
                "unserved=0 tight=0 invalidArms=0";
        }
    }
}
#endif
