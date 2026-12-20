using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // The palace district can contain several blocks, or none on a narrow
        // headland. Reserve a single *inscribed* court before filling the lots.
        // A block's outer bounding rectangle protrudes across the road on bends.
        static void PlaceCivicSeat(CityGrowth city,CityLayout layout)
        {
            if(city.Era<2 || city.Core==null) return;
            bool capitalPlot=city.Site.CapitalPlot;
            var kind=city.Site.IsCapital ? CityBuildingKind.Palace : CityBuildingKind.Hall;
            var target=city.Palace!=null ? CityGeometry.Centroid(city.Palace) : city.Site.Centre;
            var g=city.Graph;
            CityBuilding best=null;
            double score=double.PositiveInfinity;
            bool historic=city.Site.Style!=MetropolitanStyle.Auto || city.Origins!=null;
            if(historic && city.Chronicle.Seat is CityPoint seat)
            {
                var archive=city.Chronicle;
                var retained=FitPlot(kind,seat,archive.SeatAxis,archive.SeatWidth,archive.SeatDepth,2);
                if(OnLand(city,seat,retained.Footprint) && !OnRoad(g,retained.Footprint) && !OnWall(city,retained.Footprint))
                {
                    best=retained;
                    score=0;
                }
            }
            void Candidate(CityPoint p,CityPoint axis,double w,double d,double penalty)
            {
                double cost=CityPoint.Distance(p,target)+penalty;
                if(cost>=score || axis.Length<.99) return;
                var fp=CityGeometry.Quad(p,axis,w*.5+1,d*.5+1);
                if (city.Origins?.Plots.Occupies(fp)==true || !CityGeometry.ContainsQuad(city.Core,fp) || !OnLand(city,p,fp) || OnRoad(g,fp) || OnWall(city,fp)) return;
                // An inlet can lie wholly inside a deep courtyard.
                if (city.Site.Terrain!=null)
                    for(double x=-w*.5+2;x<w*.5;x+=3)
                    for(double y=-d*.5+2;y<d*.5;y+=3)
                    {
                        var q=p+axis*x+axis.Perp*y;
                        if (city.Site.Terrain.IsWater(q.X,q.Y) || city.Site.Terrain.IsSteep(q.X,q.Y)) return;
                    }
                best=FitPlot(kind,p,axis,w,d,2);
                score=cost;
            }

            double width=capitalPlot?31:W(CityBuildingKind.Hall), depth=capitalPlot?25:D(CityBuildingKind.Hall);
            foreach(var lot in layout.Lots)
            {
                if(lot.Zone!=CityZone.Palace)continue;
                var c=CityGeometry.Centroid(lot.Outline);
                CityGeometry.OrientedBox(lot.Outline,out _,out var axis,out _,out _,out _);
                Candidate(c,axis,width,depth,0);
                Candidate(c,axis.Perp,width,depth,0);
            }
            // Keep a real street in front of the door and minimise displacement
            // of the original heart of town. Compact courts retain adult height.
            if((capitalPlot || historic) && score>17)
            {
                foreach (int id in g.EdgesNear(target,target,145))
                {
                    var e=g.Edges[id];
                    if (!e.Alive || e.Bridge || e.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(e); var b=g.PB(e); var dir=(b-a).Normalized;
                    double length=(b-a).Length;
                    if(length<6) continue;
                    CityGeometry.SegmentDistance(target,a,b,out double t);
                    for(int band=0;band<3;band++)
                    {
                        double w=band==0?31:band==1?23:16;
                        double d=band==0?25:band==1?18:12;
                        if(!capitalPlot){w=width;d=depth;}
                        double setback=g.PavedHalfWidth(e.Class)+2.15+d*.5;
                        double margin=Math.Min(w*.5+2,length*.5);
                        double station=Math.Max(margin,Math.Min(length-margin,t*length));
                        for(int pass=0;pass<3;pass++)
                        {
                            double s=pass==0?station:pass==1?margin:length-margin;
                            if(pass!=0 && Math.Abs(s-station)<.5) continue;
                            for(int sign=-1;sign<=1;sign+=2)
                                Candidate(a+dir*s+dir.Perp*(sign*setback),dir*sign,w,d,band*26+6);
                        }
                    }
                }
            }
            if (best==null) return;
            var lotForSeat=new CityLot { Zone=CityZone.Palace, Outline=new List<CityPoint>(
                CityGeometry.Quad(best.Centre,best.Axis,best.Width*.5+.75,best.Depth*.5+.75)) };
            lotForSeat.Buildings.Add(best);
            layout.Lots.Insert(0,lotForSeat);
        }
    }
}
