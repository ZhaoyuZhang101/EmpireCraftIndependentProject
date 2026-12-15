using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // All geometry is surveyed against the street graph and parcel index.
    // Keep the banks wholly outside the wall. Art here never claims new land,
    // edits the hydrology or changes the A* graph of an existing road.
    internal sealed class CityWatchCanal
    {
        internal readonly struct Bank
        {
            public readonly CityStreetWallPlan.Span Span;
            readonly double near;
            public readonly bool Drain,Start,End;
            public Bank(CityStreetWallPlan.Span span,double near,bool drain,bool start=false,bool end=false)
            { Span=span;this.near=near;Drain=drain;Start=start;End=end; }
            public CityPoint At(double t,double across)=>Span.Trace(t,near+across*5.12);
            // Round off the blind ends within the original surveyed strip.
            // Keep the centreline straight and leave a full-width throat for
            // a drain or plank crossing, even on one short terminal span.
            public double Nose=>Math.Min(.395,2.39/Span.Length);
            public double Reach(double t)
            {
                if(!Start && !End)return 1;
                double d=Math.Min(Start?t:1,End?1-t:1);
                if(d>=Nose)return 1;
                double q=1-d/Nose;
                return Math.Sqrt(1-.9744*q*q);
            }
            public CityPoint Shore(double t,double across)=>At(t,.5+(across-.5)*Reach(t));
            public Bank Cap(bool first,bool last,bool drain)=>new Bank(Span,near,drain,first,last);
        }

        readonly CityGrowth city;
        readonly CityParcelIndex occupied;
        readonly CityStreetWallPlan ring;
        readonly Func<CityPoint,float,bool> reserved;
        readonly double distance;
        readonly List<Bank> section=new(16);
        internal readonly List<Bank> Banks=new(64);
        internal readonly CityParcelIndex Mask=new();
        int index;
        double run;
        internal bool Ready {get;private set;}

        internal CityWatchCanal(CityGrowth c,CityParcelIndex lots,CityStreetWallPlan rank,int tier,
            Func<CityPoint,float,bool> keepClear)
        {
            city=c; occupied=lots; ring=rank; reserved=keepClear;
            distance=tier==3 ? 4.64 : 4.22;
        }

        internal void Step(int budget)
        {
            if(Ready)return;
            while(index<ring.Spans.Count && budget-->0)
            {
                var span=ring.Spans[index++];
                if(!Fits(span,out var bank)) { Finish();continue; }
                if(section.Count>0 && CityPoint.Distance(section[section.Count-1].At(1,.5),bank.At(0,.5))>.24)
                    Finish();
                section.Add(bank);
                run+=span.Length;
            }
            if(index<ring.Spans.Count)return;
            Finish();
            Ready=true;
        }

        void Finish()
        {
            // Avoid tiny isolated blue marks between two neighbouring streets.
            if(run>=17.5 || section.Count>=1 && run>=11 && section[0].Drain)
            {
                bool outflow=false;
                for(int i=0;i<section.Count;++i)
                {
                    var bank=section[i];
                    bool sluice=!outflow && bank.Drain;
                    outflow|=sluice;
                    Banks.Add(bank.Cap(i==0,i==section.Count-1,sluice));
                    Mask.Add(new[]{bank.At(0,0),bank.At(1,0),bank.At(1,1),bank.At(0,1)});
                }
            }
            section.Clear();
            run=0;
        }

        bool Fits(CityStreetWallPlan.Span span,out Bank bank)
        {
            bank=default;
            if (span.Gate>=0 || span.Length<1.44)return false;
            var bounds=new Bank(span,distance,false);
            var start=bounds.At(0,.5); var end=bounds.At(1,.5);
            var aim=(span.B-span.A).Normalized;
            double length=CityPoint.Distance(start,end);
            if (length<1.35 || length>span.Length+4.5 ||
                CityPoint.Dot(aim,bounds.At(1,0)-bounds.At(0,0))<.84 ||
                CityPoint.Dot(aim,bounds.At(1,1)-bounds.At(0,1))<.84 ||
                occupied.Blocked(start,end,3.7)) return false;
            // Leave the surveyed towers, hinged bridge pit and adjoining
            // court free. A deep passage must keep its full approach clear.
            foreach(var portal in ring.Portals)
            {
                var p=portal.Centre+portal.Outside*(distance+2.56);
                if(CityGeometry.SegmentDistance(p,start,end,out _)<Math.Max(6.2,portal.Width*.98)+1.28)return false;
            }
            var middle=bounds.At(.5,.5);
            if(reserved!=null && reserved(middle,(float)(Math.Max(5.9,length*.6+3.9))))return false;
            var terrain=city.Site.Terrain;
            int count=Math.Max(2,(int)Math.Ceiling(length*.79));
            for(int i=0;i<=count;++i)
            {
                double t=(double)i/count;
                for(int j=0;j<=4;++j)
                {
                    var p=bounds.At(t,j*.25);
                    if(city.Graph.InPaving(p,1.04) || terrain!=null &&
                        (terrain.IsSteep(p.X,p.Y) || terrain.IsWater(p.X,p.Y)))return false;
                }
            }
            bool drain=false;
            if(terrain!=null && length>4.4)
            {
                var lip=bounds.At(.5,1);
                var mouth=lip+span.Outside*1.68;
                drain=terrain.IsWater(mouth.X,mouth.Y) && !occupied.Blocked(lip,mouth,2.21) &&
                    !city.Graph.InPaving(mouth,2.24);
            }
            bank=new Bank(span,distance,drain);
            return true;
        }
    }
}
