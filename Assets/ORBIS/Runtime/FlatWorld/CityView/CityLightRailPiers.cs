using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal double[][] RailFeet;

        // Raw supports are planning anchors. A zebra's final station is set
        // only when the real clipped kerbs and intercity approaches exist.
        // Resolve here on the paving worker and publish with that same bed.
        void SeatViaduct(CityGrowth city,CityLayout layout,CityStreetJoin[] joins,int key)
        {
            if(city.Era<5 || city.Population<9000 || city.Contracts!=null || city.Site.UnwalledVillage)return;
            var transit=layout.LightRail(city);
            if(transit.Lines.Count==0)return;
            var reserved=new CityParcelIndex();
            if(joins!=null)
            foreach(var join in joins)
            {
                var path=join.Path(key);
                double half=join.A==key?join.HalfA:join.HalfB;
                for(int i=1;i<path.Length;i++)reserved.Strip(path[i-1],path[i],half+2.09,city.Site.HalfExtent+45);
            }
            RailFeet=new double[transit.Lines.Count][];
            foreach(var line in transit.Lines)
                RailFeet[line.Number-1]=CityLightRailPiers.Fit(line,city.Graph,Crossings,reserved);
        }
    }

    internal static class CityLightRailPiers
    {
        // 1.40 m paint, 1.06 m footing, and a clear shoulder for wheelchairs.
        internal const double Setback=3.14;
        internal static double[] Fit(CityLightRail.Line line,CityStreetGraph graph,
            List<(CityPoint a,CityPoint b)> crossings,CityParcelIndex joins)
        {
            double x0=double.MaxValue,z0=double.MaxValue,x1=double.MinValue,z1=double.MinValue;
            foreach(var p in line.Points)
            {
                x0=Math.Min(x0,p.X); x1=Math.Max(x1,p.X);
                z0=Math.Min(z0,p.Y); z1=Math.Max(z1,p.Y);
            }
            var near=new List<(CityPoint a,CityPoint b)>();
            foreach(var pair in crossings)
            {
                var a=pair.a;var b=pair.b;
                if(Math.Max(a.X,b.X)<x0-Setback || Math.Min(a.X,b.X)>x1+Setback ||
                    Math.Max(a.Y,b.Y)<z0-Setback || Math.Min(a.Y,b.Y)>z1+Setback)continue;
                near.Add(pair);
            }
            bool Safe(double d,bool anchor)
            {
                var p=line.At(d);
                if(joins.Blocked(p,p,.013))return false;
                foreach(var pair in near)
                {
                    var a=pair.a;var b=pair.b;
                    if(Math.Max(a.X,b.X)<p.X-Setback || Math.Min(a.X,b.X)>p.X+Setback ||
                        Math.Max(a.Y,b.Y)<p.Y-Setback || Math.Min(a.Y,b.Y)>p.Y+Setback)continue;
                    if(CityGeometry.SegmentDistance(p,a,b,out _)<Setback)return false;
                }
                if(anchor)return true;
                var tangent=line.Along(d);
                foreach(int id in graph.EdgesNear(p,p,20))
                {
                    var e=graph.Edges[id];
                    var a=graph.PA(e);var b=graph.PB(e);
                    if(e.Class==StreetClass.Arterial && Math.Abs(CityPoint.Dot(tangent,(b-a).Normalized))>.925)continue;
                    if(CityGeometry.SegmentDistance(p,a,b,out _)<graph.PavedHalfWidth(e.Class)+2.14)return false;
                }
                return true;
            }

            // Resolve each anchor against local geometry. Do not slide the
            // entire next street on a pan that pages in a far-away crossing.
            var fixedFeet=new List<double>(line.Supports.Count);
            foreach(double origin in line.Supports)
            {
                double previous=fixedFeet.Count>0?fixedFeet[fixedFeet.Count-1]:-10;
                double best=-1;
                for(int i=0;i<=80 && best<0;i++)
                {
                    double delta=(i+1)/2*.25*(i%2==0?1:-1);
                    double d=origin+delta;
                    if(d<.64 || d>line.Length-.64 || d<previous+7.8 || !Safe(d,i==0))continue;
                    best=d;
                }
                if(best<0)continue;
                if(previous>0 && best-previous>46)
                {
                    double mid=(best+previous)*.5;
                    for(int i=0;i<=112;i++)
                    {
                        double d=mid+(i+1)/2*.25*(i%2==0?1:-1);
                        if(!Safe(d,false))continue;
                        fixedFeet.Add(d);
                        break;
                    }
                }
                fixedFeet.Add(best);
            }
            return fixedFeet.ToArray();
        }
    }
}
