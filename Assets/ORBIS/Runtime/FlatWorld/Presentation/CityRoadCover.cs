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
        // Pre-expand the road bins for ordinary trunks/tufts. Larger callers
        // (e.g. a 9.13 m paddock) must search the overhang, not lose it.
        const double BinFringe=.10;
        readonly double scale;
        readonly Dictionary<(int,int,int),List<Span>> cells=new();
        internal int Revision { get; private set; }
        internal int CellCount => cells.Count;
        internal bool Empty => cells.Count==0 && districts.Count==0;
        internal CityRoadCover(int worldWidth) => scale=worldWidth/(2*Math.PI);

        // Keep a short history of changed spherical footprints. A cached root
        // far from all those edits stays valid. Missing history forces a fresh
        // query. Use chord distances in tile units, as for the actual strips.
        readonly (PlanetVector center,double radius)[] changes=new (PlanetVector,double)[64];
        void Changed(PlanetVector center,double radius)
        {
            unchecked { Revision++; }
            changes[Revision&(changes.Length-1)]=(center,radius);
        }

        internal bool ChangedNear(PlanetLocation root,double margin,int since)
        {
            uint count=unchecked((uint)(Revision-since));
            if(count==0)return false;
            if(count>changes.Length)return true;
            var point=PlanetCoordinateSystem.SurfaceNormal(root)*scale;
            for(int i=0;i<count;i++)
            {
                var edit=changes[unchecked(Revision-i)&(changes.Length-1)];
                var delta=point-edit.center;
                double reach=edit.radius+margin+1e-9;
                if(PlanetVector.Dot(delta,delta)<=reach*reach)return true;
            }
            return false;
        }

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
            double pad=BinFringe+radius;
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
            var half=strip.D*.5;
            Changed(a+half,radius+Math.Sqrt(PlanetVector.Dot(half,half)));
        }

        // District overlays register only the real roofs, street strips and curtain
        // walls. Gardens and undeveloped hillside inside the bounding disc stay green.
        sealed class District
        {
            internal object Owner;
            internal PlanetLocalProjection Chart;
            internal double Extent, RadiansPerMetre;
            internal CityParcelIndex Lots, Streets;

            internal bool Local(PlanetVector radial,double fringe,out CityPoint point)
            {
                var d=radial-Chart.Frame.Up;
                double reach=Extent+fringe;
                point=default;
                if(PlanetVector.Dot(d,d)>reach*reach)return false;
                var offset=Chart.Log(radial);
                point=new CityPoint(offset.X/RadiansPerMetre,offset.Y/RadiansPerMetre);
                return true;
            }
        }
        readonly List<District> districts=new();

        // The bridge seats and tower foundations project beyond the ordinary
        // strip only locally. Match CrossingDeck without widening the approach.
        internal static void AddBridgeBases(CityParcelIndex paving,CityLayout layout)
        {
            foreach(var span in layout.Bridges)
            {
                paving.Add(CityGeometry.Quad(span.Start,span.Axis,.58,span.Half+.19));
                paving.Add(CityGeometry.Quad(span.End,span.Axis,.58,span.Half+.19));
                if(span.Kind!=CityBridgeKind.CableStayed)continue;
                for(int i=1;i<span.Bays;i++)
                {
                    var pier=span.Start+span.Axis*(span.Length*span.PierFraction(i));
                    paving.Add(CityGeometry.Quad(pier,span.Axis,1.35,span.Half+.67));
                }
            }
        }

        internal void AddDistrict(object owner,PlanetLocation origin,double radiansPerMetre,
            CityParcelIndex lots,CityParcelIndex streets)
        {
            RemoveDistrict(owner);
            if (radiansPerMetre<=0 || lots==null || streets==null)return;
            double extent=Math.Max(lots.Radius,streets.Radius)*radiansPerMetre;
            districts.Add(new District { Owner=owner,Chart=new PlanetLocalProjection(origin),
                Extent=extent,RadiansPerMetre=radiansPerMetre,Lots=lots,Streets=streets });
            Changed(PlanetCoordinateSystem.SurfaceNormal(origin)*scale,extent*scale);
        }

        internal void RemoveDistrict(object owner)
        {
            for(int i=districts.Count-1;i>=0;i--)
            {
                if(!ReferenceEquals(districts[i].Owner,owner))continue;
                var district=districts[i];
                Changed(district.Chart.Frame.Up*scale,district.Extent*scale);
                districts.RemoveAt(i);
            }
        }

        // Report offsets in tile units, retaining the chart that supplied
        // each direction. Adjoining cities have different north and scale.
        readonly List<CityPoint> eaveOffsets=new(8);
        internal void CrownWalls(PlanetLocation root,double limit,List<(CityPoint offset,PlanetTangentFrame chart)> walls)
        {
            walls.Clear();
            if(districts.Count==0 || limit<=0)return;
            var radial=PlanetCoordinateSystem.SurfaceNormal(root);
            double reach=limit/scale;
            foreach(var district in districts)
            {
                if(!district.Local(radial,reach,out var p))continue;
                district.Lots.NearbyEaves(p,reach/district.RadiansPerMetre,eaveOffsets);
                foreach(var offset in eaveOffsets)
                    walls.Add((offset*(district.RadiansPerMetre*scale),district.Chart.Frame));
            }
        }

        // Available crown radius in tiles. A branch can overhang the paving;
        // only eaves constrain it. FirstHit returns an arbitrary nearby roof,
        // so tighten the radius until there is no closer polygon.
        internal double RoofClearance(PlanetLocation root,double limit)
        {
            if(districts.Count==0 || limit<=0)return limit;
            var radial=PlanetCoordinateSystem.SurfaceNormal(root);
            double reach=limit/scale;
            foreach(var district in districts)
            {
                if(!district.Local(radial,reach,out var p))continue;
                double radius=reach/district.RadiansPerMetre;
                while(district.Lots.FirstHit(p,p,radius) is CityPoint[] roof)
                {
                    if(CityGeometry.Contains(roof,p))return 0;
                    double next=radius;
                    var b=roof[roof.Length-1];
                    foreach(var a in roof)
                    {
                        next=Math.Min(next,CityGeometry.SegmentDistance(p,b,a,out _));
                        b=a;
                    }
                    if(next<=0)return 0;
                    if(next>=radius)break;
                    radius=next;
                    reach=radius*district.RadiansPerMetre;
                }
            }
            return reach*scale;
        }

        internal bool Covers(PlanetLocation root,double fringe)
        {
            if(Empty)return false;
            fringe=Math.Max(0,fringe);
            var radial=PlanetCoordinateSystem.SurfaceNormal(root);
            double radians=fringe/scale;
            foreach(var district in districts)
            {
                if(!district.Local(radial,radians,out var point))continue;
                double radius=radians/district.RadiansPerMetre;
                if(district.Lots.Blocked(point,point,radius) || district.Streets.Blocked(point,point,radius))return true;
            }
            if(cells.Count==0)return false;
            var p=radial*scale;
            if(fringe<=BinFringe)return CoveredIn((Bin(p.X),Bin(p.Y),Bin(p.Z)),p,fringe);
            double extra=fringe-BinFringe;
            int x1=Bin(p.X+extra),y1=Bin(p.Y+extra),z1=Bin(p.Z+extra);
            for(int x=Bin(p.X-extra);x<=x1;x++)
            for(int y=Bin(p.Y-extra);y<=y1;y++)
            for(int z=Bin(p.Z-extra);z<=z1;z++)
                if(CoveredIn((x,y,z),p,fringe))return true;
            return false;
        }

        bool CoveredIn((int,int,int) key,PlanetVector p,double fringe)
        {
            if(!cells.TryGetValue(key,out var bucket))return false;
            foreach(var span in bucket)
                if(span.Covers(p,fringe))return true;
            return false;
        }
    }
}
