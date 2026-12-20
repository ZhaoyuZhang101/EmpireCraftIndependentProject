using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // The atlas supplies the alignment. Only the paved sheet knows about
    // accepted zebra stripes, stop-only bars and funded intercity mouths.
    public sealed class CityLightRailPiers
    {
        public const double Setback=6.8, FootRadius=.585;
        public const double MedianWidth=1.35, MedianHeight=.18;
        const double Pitch=.5, StopSetback=2.5+.18+FootRadius;
        const double Nose=MedianWidth*.5, Margin=Nose+Pitch*.5;
        public readonly struct Seat
        {
            public readonly double Metres,Half,NominalSpan;
            public bool Portal=>Half>0;
            internal Seat(double at,double half,double nominal=25)
            {Metres=at;Half=half;NominalSpan=nominal;}
        }

        public readonly Seat[] Seats;
        public readonly (double Start,double End)[] Medians;
        public readonly double NominalSpan;
        CityLightRailPiers(Seat[] seats,(double,double)[] medians,double nominal)
        {Seats=seats;Medians=medians;NominalSpan=nominal;}

        public static CityLightRailPiers Fit(CityLightRail.Line line,CityStreetGraph graph,
            List<(CityPoint a,CityPoint b)> crossings,CityParcelIndex joins,CityParcelIndex lots,
            List<(CityPoint a,CityPoint b)> bars=null,CityLightRail rail=null)
        {
            double road=graph.PavedHalfWidth(StreetClass.Arterial);
            var district=new List<StreetEdge>();
            var stripes=new List<(CityPoint a,CityPoint b)>();
            var stops=new List<(CityPoint a,CityPoint b)>();

            // Reuse the same corridor for adjacent samples, including BOTH
            // outer walks. Querying the graph for each half-metre creates
            // thousands of iterator/HashSet pairs on every camera pan.
            void Neighbourhood(double d)
            {
                var a=line.At(d);var b=line.At(d+32);
                district.Clear();
                foreach(int id in graph.EdgesNear(a,b,36))district.Add(graph.Edges[id]);
                Near(crossings,stripes);Near(bars,stops);

                void Near(List<(CityPoint a,CityPoint b)> source,List<(CityPoint a,CityPoint b)> dest)
                {
                    dest.Clear();
                    if(source==null)return;
                    foreach(var pair in source)
                    {
                        if(Math.Max(pair.a.X,pair.b.X)<Math.Min(a.X,b.X)-27 ||
                           Math.Max(pair.a.Y,pair.b.Y)<Math.Min(a.Y,b.Y)-27 ||
                           Math.Min(pair.a.X,pair.b.X)>Math.Max(a.X,b.X)+27 ||
                           Math.Min(pair.a.Y,pair.b.Y)>Math.Max(a.Y,b.Y)+27)continue;
                        dest.Add(pair);
                    }
                }
            }

            bool Dry(CityPoint p)=>!graph.Blocked(p.X,p.Y) && !graph.Water(p.X,p.Y);

            bool Anchor(CityPoint p,CityPoint tangent,bool median)
            {
                // The round plinth fits the 1.35 m bed. Its furthest point
                // is .585 m from the axis even on an oblique crossing.
                if(joins?.Blocked(p,p,median?3+Margin:FootRadius)==true ||
                    lots?.Blocked(p,p,median?Margin:FootRadius)==true ||
                    rail?.Occupied(p,p,median?Margin:FootRadius)==true ||
                    !Dry(p))return false;
                if(!median && (!Dry(p+tangent*FootRadius) || !Dry(p-tangent*FootRadius) ||
                    !Dry(p+tangent.Perp*FootRadius) || !Dry(p-tangent.Perp*FootRadius)))return false;
                foreach(var pair in stripes)
                    if(CityGeometry.SegmentDistance(p,pair.a,pair.b,out _)<(median?3+1.4+Margin:Setback))return false;
                foreach(var pair in stops)
                    if(CityGeometry.SegmentDistance(p,pair.a,pair.b,out _)<(median?Margin+.18:StopSetback))return false;
                bool avenue=false;
                foreach(var edge in district)
                {
                    var a=graph.PA(edge);var b=graph.PB(edge);
                    double distance=CityGeometry.SegmentDistance(p,a,b,out _);
                    if(!edge.Bridge && edge.Class==StreetClass.Arterial &&
                        Math.Abs(CityPoint.Dot((b-a).Normalized,tangent))>.925)
                    {
                        if(distance<=(median?.85:road+1.6))avenue=true;
                        continue;
                    }
                    double margin=median?3+Margin:FootRadius+.28;
                    if(distance<graph.PavedHalfWidth(edge.Class)+margin)return false;
                }
                return avenue;
            }

            int n=(int)Math.Floor(line.Length/Pitch);
            var raised=new bool[n+1];
            var medians=new List<(double Start,double End)>();
            int begin=-1;
            for(int i=0;i<=n;i++)
            {
                double d=Pitch*i;
                if(i%64==0)Neighbourhood(d);
                if(Anchor(line.At(d),line.Along(d),true))
                {
                    if(begin<0)begin=i;
                }
                else if(begin>=0)AddStrip(i-1);
            }

            if(begin>=0)AddStrip(n);

            void AddStrip(int end)
            {
                if((end-begin)*Pitch>=2.5)
                {
                    medians.Add((begin*Pitch,end*Pitch));
                    // Keep the entire drum off the semicircular nose.
                    for(int j=begin+2;j<=end-2;j++)raised[j]=true;
                }
                begin=-1;
            }

            double portal=road+.42;
            var candidates=new List<Seat>(n);
            var offsets=new List<double>(n);
            int anchor=0;
            for(int i=0;i<=n;i++)
            {
                double d=i*Pitch;
                if(i%64==0)Neighbourhood(d);
                if(d<.75 || line.Length-d<.75)continue;
                var p=line.At(d);var tangent=line.Along(d);
                bool central=raised[i] && Anchor(p,tangent,false);
                if(!central)
                {
                    var wing=tangent.Perp*portal;
                    if(!Anchor(p-wing,tangent,false) || !Anchor(p+wing,tangent,false))continue;
                }
                while(anchor+1<line.Supports.Count && d>(line.Supports[anchor]+line.Supports[anchor+1])*.5)anchor++;
                offsets.Add(line.Supports.Count>0?Math.Abs(d-line.Supports[anchor]):0);
                candidates.Add(new Seat(d,central?0:portal));
            }

            // A greedy slide can strand the next support in an exit. First
            // try one girder family on the whole line. Where the available
            // land between two wide crossings is shorter than a long beam,
            // specify crossing girders and standard 25 m approach girders.
            // The obstruction defines the stock BEFORE solving the spans.
            var corridor=new int[candidates.Count];
            for(int i=1;i<candidates.Count;i++)
                corridor[i]=corridor[i-1]+(candidates[i].Metres-candidates[i-1].Metres>22?1:0);
            double best=double.PositiveInfinity,nominal=0;
            var chain=new List<Seat>();
            var costs=new double[candidates.Count];
            var parent=new int[candidates.Count];
            foreach(double target in new[]{25.0,28,31,33,35.9})
            {
                Solve(target,false);
                if(best<1000)break;
            }
            if(best>=1000)Solve(35.9,true);

            void Solve(double target,bool mixed)
            {
                double max=target*1.28;
                double Stock(int a,int b)=>mixed && (a<0 || corridor[a]==corridor[b])?25:target;
                int low=0;
                for(int i=0;i<candidates.Count;i++)
                {
                    double d=candidates[i].Metres;
                    double cost=d<=9?Math.Abs(3-d):double.PositiveInfinity;
                    int previous=-1;
                    while(low<i && d-candidates[low].Metres>max)low++;
                    for(int j=low;j<i;j++)
                    {
                        double span=d-candidates[j].Metres;
                        if(span<.78*25)break;
                        double stock=Stock(j,i);
                        if(span<.78*stock || span>1.28*stock)continue;
                        double drift=(span-stock)/stock;
                        double score=costs[j]+drift*drift*20;
                        if(score>=cost)continue;
                        cost=score;previous=j;
                    }
                    parent[i]=previous;
                    costs[i]=cost+.047*offsets[i]+(candidates[i].Portal?1000:0);
                    double beyond=line.Length-d;
                    if(beyond>9)continue;
                    double total=costs[i]+Math.Abs(3-beyond);
                    if(total>=best)continue;
                    best=total;
                    nominal=target;
                    chain.Clear();
                    for(int j=i;j>=0;j=parent[j])
                    {
                        var s=candidates[j];
                        chain.Add(new Seat(s.Metres,s.Half,Stock(parent[j],j)));
                    }
                }
            }
            chain.Reverse();
            return new CityLightRailPiers(chain.ToArray(),medians.ToArray(),nominal);
        }
    }
}
