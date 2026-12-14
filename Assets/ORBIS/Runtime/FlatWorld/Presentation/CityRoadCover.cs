using System;
using System.Collections.Generic;
using Orbis.Planet;

namespace Orbis.Flat
{
    // Presentation-only. The road survey can leave the tile centre, so the
    // vegetation presenter needs the actual paid strip, not its logical tile.
    // Chord coordinates in tile units are continuous across the date line and
    // at both poles. Each road row spans <= .16 tile, making a chord sufficient.
    internal sealed class CityRoadCover
    {
        const double MaxFringe=.10;
        readonly double scale;
        readonly Dictionary<(int,int,int),List<Span>> cells=new();
        internal int Revision { get; private set; }
        internal int CellCount => cells.Count;
        internal CityRoadCover(int worldWidth) => scale=worldWidth/(2*Math.PI);

        readonly struct Span
        {
            internal readonly object Owner;
            internal readonly int Row;
            internal readonly PlanetVector A, D;
            internal readonly double Inverse, Radius;

            internal Span(object owner,int row,PlanetVector a,PlanetVector b,double radius)
            {
                Owner=owner; Row=row; A=a; D=b-a; Radius=radius;
                Inverse=1/Math.Max(1e-24,PlanetVector.Dot(D,D));
            }

            internal bool Covers(PlanetVector point,double fringe)
            {
                var offset=point-A;
                double t=Math.Max(0,Math.Min(1,PlanetVector.Dot(offset,D)*Inverse));
                var delta=offset-D*t;
                return PlanetVector.Dot(delta,delta)<=(Radius+fringe)*(Radius+fringe);
            }
        }

        static int Bin(double value) => (int)Math.Floor(value);

        internal void Change(object owner,int row,PlanetLocation start,PlanetLocation end,double radius,bool add)
        {
            var a=PlanetCoordinateSystem.SurfaceNormal(start)*scale;
            var b=PlanetCoordinateSystem.SurfaceNormal(end)*scale;
            var strip=new Span(owner,row,a,b,radius);
            double pad=MaxFringe+radius;
            int x1=Bin(Math.Max(a.X,b.X)+pad),y1=Bin(Math.Max(a.Y,b.Y)+pad),z1=Bin(Math.Max(a.Z,b.Z)+pad);
            for(int x=Bin(Math.Min(a.X,b.X)-pad);x<=x1;x++)
            for(int y=Bin(Math.Min(a.Y,b.Y)-pad);y<=y1;y++)
            for(int z=Bin(Math.Min(a.Z,b.Z)-pad);z<=z1;z++)
            {
                var key=(x,y,z);
                cells.TryGetValue(key,out var bucket);
                if (add)
                {
                    if(bucket==null)cells[key]=bucket=new List<Span>(4);
                    bucket.Add(strip);
                }
                else if (bucket!=null)
                {
                    for(int i=bucket.Count-1;i>=0;i--)
                    {
                        if (bucket[i].Row!=row || !ReferenceEquals(bucket[i].Owner,owner))continue;
                        bucket[i]=bucket[bucket.Count-1];
                        bucket.RemoveAt(bucket.Count-1);
                        break;
                    }
                    if(bucket.Count==0)cells.Remove(key);
                }
            }
            unchecked { Revision++; }
        }

        // District overlays register only the real roofs, street strips and curtain
        // walls. Gardens and undeveloped hillside inside the bounding disc stay green.
        sealed class District
        {
            internal object Owner;
            internal PlanetLocalProjection Chart;
            internal double ExtentSquared, RadiansPerMetre;
            internal CityParcelIndex Lots, Streets;

            internal bool Covers(PlanetVector radial,double fringe)
            {
                var d=radial-Chart.Frame.Up;
                if(PlanetVector.Dot(d,d)>ExtentSquared)return false;
                var offset=Chart.Log(radial);
                var p=new CityPoint(offset.X/RadiansPerMetre,offset.Y/RadiansPerMetre);
                double radius=fringe/RadiansPerMetre;
                return Lots.Blocked(p,p,radius) || Streets.Blocked(p,p,radius);
            }
        }
        readonly List<District> districts=new();

        internal void AddDistrict(object owner,PlanetLocation origin,double radiansPerMetre,
            CityParcelIndex lots,CityParcelIndex streets)
        {
            RemoveDistrict(owner);
            if (radiansPerMetre<=0 || lots==null || streets==null)return;
            double extent=Math.Max(lots.Radius,streets.Radius)*radiansPerMetre+MaxFringe/scale;
            districts.Add(new District { Owner=owner,Chart=new PlanetLocalProjection(origin),
                ExtentSquared=extent*extent,RadiansPerMetre=radiansPerMetre,Lots=lots,Streets=streets });
            unchecked { Revision++; }
        }

        internal void RemoveDistrict(object owner)
        {
            for(int i=districts.Count-1;i>=0;i--)
            {
                if(!ReferenceEquals(districts[i].Owner,owner))continue;
                districts.RemoveAt(i);
                unchecked { Revision++; }
            }
        }

        internal bool Covers(PlanetLocation root,double fringe)
        {
            if (cells.Count==0 && districts.Count==0) return false;
            fringe=Math.Max(0,Math.Min(MaxFringe,fringe));
            var radial=PlanetCoordinateSystem.SurfaceNormal(root);
            foreach(var district in districts)
                if(district.Covers(radial,fringe/scale))return true;
            var p=radial*scale;
            if(!cells.TryGetValue((Bin(p.X),Bin(p.Y),Bin(p.Z)),out var bucket))return false;
            foreach(var span in bucket)
                if(span.Covers(p,fringe))return true;
            return false;
        }
    }
}
