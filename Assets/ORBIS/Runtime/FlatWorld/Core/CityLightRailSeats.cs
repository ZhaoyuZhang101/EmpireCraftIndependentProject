using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // The atlas supplies the alignment. Only the paved sheet knows about
    // accepted zebra stripes, stop-only bars and funded intercity mouths.
    public sealed class CityLightRailPiers
    {
        public const double Setback=6.8, FootRadius=.585, MaxBracket=8;
        public const double MedianWidth=1.35, MedianHeight=.18;
        const double Pitch=.5, StopSetback=2.5+.18+FootRadius;
        const double Nose=MedianWidth*.5, Margin=Nose+Pitch*.5;
        public readonly struct Seat
        {
            // The transverse and longitudinal components of one half of
            // the cap. The second column is symmetric about the guideway.
            // Metres is the bridge bearing, Foot is the measured base.
            // Normally aligned. A short longitudinal bracket is used only
            // for approaches with no room for a direct bearing.
            public readonly double Metres,Half,NominalSpan,Skew,Foot;
            public bool Portal=>Half>0;
            internal Seat(double at,double half,double nominal=25,double skew=0,double foot=-1)
            {Metres=at;Half=half;NominalSpan=nominal;Skew=skew;Foot=foot<0?at:foot;}
            public CityPoint Wing(CityPoint tangent)=>tangent.Perp*Half+tangent*Skew;
        }

        public readonly Seat[] Seats;
        public readonly (double Start,double End)[] Medians;
        public readonly double NominalSpan;
        readonly CityLightRail.Line alignment;
        CityLightRailPiers(CityLightRail.Line line,Seat[] seats,(double,double)[] medians,double nominal)
        {alignment=line;Seats=seats;Medians=medians;NominalSpan=nominal;}

        public static CityLightRailPiers Fit(CityLightRail.Line line,CityStreetGraph graph,
            List<(CityPoint a,CityPoint b)> crossings,CityParcelIndex joins,CityParcelIndex lots,
            List<(CityPoint a,CityPoint b)> bars=null,CityLightRail rail=null,CityLightRailPiers corridorPlan=null)
        {
            double road=graph.PavedHalfWidth(StreetClass.Arterial);
            var district=new List<StreetEdge>();
            var stripes=new List<(CityPoint a,CityPoint b)>();
            var stops=new List<(CityPoint a,CityPoint b)>();

            // Reuse the same corridor for adjacent samples, including BOTH
            // outer walks. Reuse the edge query across 64 samples. For a
            // curved alignment bound intermediate stations too. Each centre
            // is at most 4 m from a sample here. Even the longest skew wing
            // is under 18 m, before adding a road or zebra exclusion zone.
            void Neighbourhood(double d)
            {
                var a=line.At(d);var b=a;
                for(int step=8;step<=32;step+=8)
                {
                    var p=line.At(d+step);
                    a=new CityPoint(Math.Min(a.X,p.X),Math.Min(a.Y,p.Y));
                    b=new CityPoint(Math.Max(b.X,p.X),Math.Max(b.Y,p.Y));
                }
                district.Clear();
                foreach(int id in graph.EdgesNear(a,b,40))district.Add(graph.Edges[id]);
                Near(crossings,stripes);Near(bars,stops);

                void Near(List<(CityPoint a,CityPoint b)> source,List<(CityPoint a,CityPoint b)> dest)
                {
                    dest.Clear();
                    if(source==null)return;
                    foreach(var pair in source)
                    {
                        if(Math.Max(pair.a.X,pair.b.X)<a.X-29 ||
                           Math.Max(pair.a.Y,pair.b.Y)<a.Y-29 ||
                           Math.Min(pair.a.X,pair.b.X)>b.X+29 ||
                           Math.Min(pair.a.Y,pair.b.Y)>b.Y+29)continue;
                        dest.Add(pair);
                    }
                }
            }

            bool Dry(CityPoint p)=>!graph.Blocked(p.X,p.Y) && !graph.Water(p.X,p.Y);

            bool Anchor(CityPoint p,CityPoint tangent,bool median,bool outside=false)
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
                        if(outside && distance<road+FootRadius)return false;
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

            // A district pan normally changes peripheral paint only. Recheck
            // every old base, including both portal legs, against this sheet's
            // actual stops, roads, parcels and newly accepted approaches. If
            // they still fit, no new girder search is needed.
            var prior=ReferenceEquals(corridorPlan?.alignment,line)?corridorPlan.Seats:null;
            bool prefer=prior!=null && prior.Length>0;
            if(prefer && StillClear())
                return new CityLightRailPiers(line,(Seat[])prior.Clone(),medians.ToArray(),corridorPlan.NominalSpan);

            bool StillClear()
            {
                int block=-1;
                foreach(var seat in prior)
                {
                    int sample=(int)(seat.Foot/Pitch);
                    if(sample<0 || sample>n)return false;
                    if(sample/64!=block)
                    {
                        block=sample/64;
                        Neighbourhood(block*32);
                    }
                    var p=line.At(seat.Foot);var axis=line.Along(seat.Foot);
                    if(!seat.Portal)
                    {
                        if(!raised[sample] || !Anchor(p,axis,false))return false;
                        continue;
                    }
                    var wing=seat.Wing(axis);
                    if(!Anchor(p-wing,axis,false,true) || !Anchor(p+wing,axis,false,true))return false;
                }
                return true;
            }

            // Keep the complete circular base outside the paved width.
            double portal=road+.62;
            double best=double.PositiveInfinity,nominal=0;
            var chain=new List<Seat>();
            var candidates=new List<Seat>(n);
            var offsets=new List<double>(n);
            bool skew=prefer && Array.Exists(prior,s=>s.Skew!=0);
            bool bracketed=prefer && Array.Exists(prior,s=>s.Foot!=s.Metres);
            if(!skew && !bracketed)Search(false);
            if(chain.Count==0)Search(true);
            if((chain.Count==0 || bracketed) && candidates.Count>0)Search(true,true);
            chain.Reverse();
            return new CityLightRailPiers(line,chain.ToArray(),medians.ToArray(),nominal);

            void Search(bool oblique,bool bracket=false)
            {
                // Staggered side roads can leave no pair of open walks
                // at the same chainage. Only then try a skew portal, in
                // half-metre steps up to 11.5 m fore and aft. Cache the
                // unavailable feet along straight sections for this pass.
                var blocked=oblique && !bracket?new byte[n+1]:null;
                // Keep the exact two surveyed bases even with a longitudinal
                // cantilever. A short cap projects to the bearing under the
                // rail. Measure every unsupported span between bearings.
                var bases=bracket?candidates.ToArray():null;
                int next=0,known=0;
                candidates.Clear();offsets.Clear();
                int anchor=0;
                for(int i=0;i<=n;i++)
                {
                    double d=i*Pitch;
                    if(!bracket && i%64==0)Neighbourhood(d);
                    if(d<.75 || line.Length-d<.75)continue;
                    var seat=new Seat(d,0);
                    if(bracket)
                    {
                        while(next+1<bases.Length && d>(bases[next].Foot+bases[next+1].Foot)*.5)next++;
                        var root=bases[next];
                        double offset=Math.Abs(root.Foot-d);
                        if(offset>MaxBracket)continue;
                        seat=new Seat(d,root.Half,skew:root.Skew,foot:root.Foot);
                    }
                    else
                    {
                        var p=line.At(d);var tangent=line.Along(d);
                        if(!(raised[i] && Anchor(p,tangent,false)) && !TryPortal(i,p,tangent,out seat))continue;
                    }
                    while(anchor+1<line.Supports.Count && d>(line.Supports[anchor]+line.Supports[anchor+1])*.5)anchor++;
                    double cost=line.Supports.Count>0?.047*Math.Abs(d-line.Supports[anchor]):0;
                    // Avoid moving other bays for a remote change. The
                    // preference applies to already validated sites only.
                    if(prefer)
                    {
                        while(known<prior.Length && prior[known].Metres<d)known++;
                        if(known<prior.Length && prior[known].Metres==d && prior[known].Foot==seat.Foot &&
                            prior[known].Skew==seat.Skew && prior[known].Half==seat.Half)cost-=10000;
                    }
                    offsets.Add(cost);
                    candidates.Add(seat);
                }

                bool TryPortal(int index,CityPoint p,CityPoint axis,out Seat seat)
                {
                    for(int k=0;k<=(oblique?46:0);k++)
                    {
                        int shift=((k+1)/2)*(k%2==1?1:-1);
                        for(int w=0;w<(oblique?3:1);w++)
                        {
                            seat=new Seat(index*Pitch,portal+w*.44,skew:shift*Pitch);
                            var wing=seat.Wing(axis);
                            if(Clear(p-wing,index-shift,w) && Clear(p+wing,index+shift,w+3))return true;
                        }
                    }
                    seat=default;
                    return false;

                    bool Clear(CityPoint foot,int station,int bit)
                    {
                        // On a bend the skew foot differs from the offset
                        // of the next sample. Never grant clearance from
                        // the cache. Validate both actual world positions.
                        bool cache=blocked!=null && station>=0 && station<=n &&
                            CityPoint.Distance(line.At(station*Pitch),p+axis*((station-index)*Pitch))<1e-6 &&
                            CityPoint.Dot(line.Along(station*Pitch),axis)>.999999999;
                        if(cache && (blocked[station]&(1<<bit))!=0)return false;
                        if(Anchor(foot,axis,false,true))return true;
                        if(cache)blocked[station]|=(byte)(1<<bit);
                        return false;
                    }
                }

                // A greedy slide can strand the next support in an exit. First
                // try one girder family on the whole line. Where the available
                // land between two wide crossings is shorter than a long beam,
                // specify crossing girders and standard 25 m approach girders.
                // The obstruction defines the stock BEFORE solving the spans.
                var corridor=new int[candidates.Count];
                for(int i=1;i<candidates.Count;i++)
                    corridor[i]=corridor[i-1]+(candidates[i].Metres-candidates[i-1].Metres>22?1:0);
                var costs=new double[candidates.Count];
                var parent=new int[candidates.Count];
                foreach(double target in new[]{25.0,28,31,33,36.0})
                {
                    Solve(target,false);
                    if(!prefer && best<1000)break;
                }
                if(prefer || best>=1000)Solve(36.0,true);

                void Solve(double target,bool mixed)
                {
                    double max=Math.Min(46,target*1.28);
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
                            double between=candidates[i].Foot-candidates[j].Foot;
                            if(between<.78*25 || (candidates[i].Portal && candidates[j].Portal &&
                                between-Math.Abs(candidates[i].Skew-candidates[j].Skew)<2*FootRadius+.4))continue;
                            double drift=(span-stock)/stock;
                            double score=costs[j]+drift*drift*20;
                            if(score>=cost)continue;
                            cost=score;previous=j;
                        }
                        parent[i]=previous;
                        double arm=Math.Abs(candidates[i].Foot-d);
                        costs[i]=cost+offsets[i]+(candidates[i].Portal?1000+Math.Abs(candidates[i].Skew)*2:0)+
                            (arm==0?0:2000+45*arm*arm);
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
                            chain.Add(new Seat(s.Metres,s.Half,Stock(parent[j],j),s.Skew,s.Foot));
                        }
                    }
                }
            }
        }
    }
}
