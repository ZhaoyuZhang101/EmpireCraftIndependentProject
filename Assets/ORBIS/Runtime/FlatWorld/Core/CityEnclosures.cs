using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // A street face and an inhabited courtyard are not interchangeable.
        // Streets can continue on both sides of an older stockade. Re-parcel
        // the affected yards around the existing houses without moving them.
        // Keep graph faces for census and zoning, but never paint a pad
        // across the rampart even when its face spans two neighbourhoods.
        HashSet<List<CityPoint>> divided;
        public bool PaveBlock(List<CityPoint> block)=>divided==null || !divided.Contains(block);

        void Enclose(CityGrowth city)
        {
            var rims=new List<(CityPoint a, CityPoint b, double clear)>();
            foreach(var wall in city.Walls)
            {
                if(wall.Demolished || wall.Outline==null)continue;
                var line=wall.Outline;
                for(int i=0;i<line.Count;i++)
                    rims.Add((line[i],line[(i+1)%line.Count],WallClearance(wall)));
            }
            bool Meets(List<CityPoint> shape,double extra=0)
            {
                if(rims.Count==0)return false;
                double x0=double.MaxValue,y0=double.MaxValue,x1=double.MinValue,y1=double.MinValue;
                foreach(var p in shape)
                {
                    x0=Math.Min(p.X,x0);y0=Math.Min(p.Y,y0);
                    x1=Math.Max(p.X,x1);y1=Math.Max(p.Y,y1);
                }
                foreach(var (a,b,clear) in rims)
                {
                    double margin=clear+extra;
                    if(Math.Max(a.X,b.X)<x0-margin || Math.Min(a.X,b.X)>x1+margin ||
                       Math.Max(a.Y,b.Y)<y0-margin || Math.Min(a.Y,b.Y)>y1+margin)continue;
                    for(int j=0;j<shape.Count;j++)
                    {
                        var u=shape[j];var v=shape[(j+1)%shape.Count];
                        if(CityGeometry.Intersect(a,b,u,v,out _,out _) ||
                           CityGeometry.SegmentDistance(u,a,b,out _)<margin ||
                           CityGeometry.SegmentDistance(a,u,v,out _)<margin ||
                           CityGeometry.SegmentDistance(b,u,v,out _)<margin)return true;
                    }
                    if(CityGeometry.Contains(shape,a))return true;
                }
                return false;
            }
            // Leave an unpaved strip between back gardens and the rampart.
            // Never flood-fill a whole block across a gate.
            if(rims.Count!=0)
            {
                Ground.RemoveAll(poly=>Meets(poly,1.1));
                foreach(var block in Blocks)
                    if(Meets(block,1.1))(divided??=new HashSet<List<CityPoint>>()).Add(block);
            }
            int n=Lots.Count;
            var fields=new List<CityLot>();
            for(int i=n-1;i>=0;i--)
            {
                var lot=Lots[i];
                if(lot.Zone==CityZone.Field)
                {
                    if(!Farmable(lot) || Meets(lot.Outline,1.1))Lots.RemoveAt(i);
                    else fields.Add(lot);
                    continue;
                }
                if(!Meets(lot.Outline,1.1))continue;
                if(lot.Buildings.Count==0){Lots.RemoveAt(i);continue;}
                // The tribe's central square already follows its palisade.
                // Contract this outline if possible to preserve the shared green.
                if(lot.Zone==CityZone.Tribe && lot.Outline.Count>6)
                {
                    var smaller=CityGeometry.Inset(lot.Outline,_=>2.55);
                    if(smaller!=null && !Meets(smaller) &&
                       lot.Buildings.TrueForAll(b=>CityGeometry.ContainsQuad(smaller,b.Footprint)))
                    {lot.Outline=smaller;continue;}
                }
                // Each new court grows from its own doorstep. Only merge
                // adjoining courts when the entire hull stays on the same bank.
                var courts=new List<CityLot>();
                foreach(var house in lot.Buildings)
                {
                    var shape=new List<CityPoint>(house.Footprint);
                    for(double pad=1.35;pad>.1;pad*=.45)
                    {
                        var wide=new List<CityPoint>(CityGeometry.Quad(house.Centre,house.Axis,
                            house.Width*.5+pad,house.Depth*.5+pad));
                        if(Meets(wide,.35) || !OnLand(city,house.Centre,wide))continue;
                        shape=wide;break;
                    }
                    bool joined=false;
                    foreach(var yard in courts)
                    {
                        if(!yard.Buildings.Exists(b=>CityPoint.Distance(b.Centre,house.Centre)
                            <(b.Width+b.Depth+house.Width+house.Depth)*.35+7))continue;
                        var loop=new List<CityPoint>(yard.Outline);
                        loop.AddRange(shape);
                        var hull=CityGeometry.ConvexHull(loop);
                        if(Meets(hull) || !OnLand(city,CityGeometry.Centroid(hull),hull))continue;
                        // Don't bridge an alley with a garden.
                        if(OnRoad(city.Graph,hull.ToArray()))continue;
                        yard.Outline=hull;
                        yard.Buildings.Add(house);
                        joined=true;break;
                    }
                    if(joined)continue;
                    var single=new CityLot{Zone=lot.Zone,Frontage=lot.Frontage,Outline=shape};
                    single.Buildings.Add(house);
                    courts.Add(single);
                }
                Lots[i]=courts[0];
                for(int j=1;j<courts.Count;j++)Lots.Add(courts[j]);
            }

            bool Farmable(CityLot field)
            {
                var p=field.Outline;
                if(!OnLand(city,CityGeometry.Centroid(p),p)||OnRoad(city.Graph,p.ToArray(),FieldVerge))return false;
                foreach(var other in fields)if(CityGeometry.ConvexOverlap(other.Outline,p))return false;
                foreach(var other in Lots)
                    foreach(var b in other.Buildings)
                        if(CityGeometry.ConvexOverlap(p,b.Footprint))return false;
                return true;
            }
        }
    }
}
