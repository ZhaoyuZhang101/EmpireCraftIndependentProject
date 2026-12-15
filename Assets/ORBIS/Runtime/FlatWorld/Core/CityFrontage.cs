using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // The regular lot packer loses small, oblique street frontages when the
        // block is a wedge. Walk the existing street instead, one side at a time.
        // The infill is a narrow, two- or three-storey terrace with its own door,
        // not a rescaled copy of the houses or residents on the deeper parcels.
        static void FitStreetFronts(CityGrowth city,CityLayout layout)
        {
            var graph=city.Graph;
            if(city.Era<2 || city.Core==null || (!graph.LimitedFrontage && city.Site.Terrain is not ICityGroundLimits)) return;
            double area=Math.Abs(CityGeometry.SignedArea(city.Core));
            if (area<320 || area>500000) return;
            int limit=Math.Min(720,(int)(area/103));
            var occupied=new Dictionary<long,List<CityPoint[]>>();
            void Register(CityBuilding b)
            {
                long key=((long)(int)Math.Floor(b.Centre.X/80)<<32)^(uint)(int)Math.Floor(b.Centre.Y/80);
                if (!occupied.TryGetValue(key,out var set)) occupied.Add(key,set=new List<CityPoint[]>());
                set.Add(b.Footprint);
            }
            foreach (var lot in layout.Lots)
                foreach (var b in lot.Buildings)
                {
                    if (CityGeometry.Contains(city.Core,b.Centre)) limit--;
                    Register(b);
                }
            if (limit<=0) return;
            var g=city.Graph;
            // Favour through roads and inner shopping streets before filling alleys.
            int passes=city.PassengerTerminal==null?3:4;
            for (int pass=0;pass<passes;pass++)
            foreach (var e in g.Edges)
            {
                if (!e.Alive || e.Bridge || e.Class>=StreetClass.Expressway || (pass<2 && (e.Class==StreetClass.Lane)!=(pass==1))) continue;
                var a=g.PA(e); var z=g.PB(e);
                if(pass==3 && CityGeometry.SegmentDistance(city.PassengerTerminal.Stop,a,z,out _)>110)continue;
                var delta=z-a;
                double length=delta.Length;
                if(length<7.8 || CityPoint.Distance((a+z)*.5,city.Site.Centre)>city.OldRadius+length*.5+20)continue;
                var dir=delta.Normalized;
                double offset=g.RoadHalfWidth(e.Class)+.90;
                for(int side=-1;side<=1;side+=2)
                {
                    var inward=dir.Perp*side;
                    // The -Z facade of each row is on its street side.
                    var axis=dir*side;
                    ulong h=CityRng.Hash(city.Site.Seed,e.Id,side);
                    double width=6.5+(h%4)*.32,depth=6.65+((h>>5)%4)*.33;
                    // A second, shallow shopfront bay can fit behind bends. Leave
                    // the original doors at full height and a clear walking margin.
                    if (pass==2) { width=6.14; depth=6.12; }
                    // Narrow shop-houses along station streets. As elsewhere,
                    // preserve the full access lane, doorway and parcel setback.
                    if (pass==3) { width=5.55; depth=5.52; }
                    double pitch=width+.72;
                    double start=width*.5+.54+Math.Min(1.7,(length%pitch)*.5);
                    for(double s=start;s+width*.5+.28<length;)
                    {
                        var c=a+dir*s+inward*(offset+depth*.5);
                        double step=pass>=2 ? .85 : 1.65;
                        s+=step;
                        if(pass==3 && CityPoint.Distance(c,city.PassengerTerminal.Stop)>110)continue;
                        if (city.Field.IsBlocked(c) || (c-city.Site.Centre).Length<11.0 ||
                            !CityGeometry.Contains(city.Core,c)) continue;
                        var zone=ZoneAt(city,c,.5);
                        if(zone is CityZone.Park or CityZone.Palace or CityZone.Industry or CityZone.Field)continue;
                        var padded=CityGeometry.Quad(c,axis,width*.5+.42,depth*.5+.42);
                        if (!CityGeometry.ContainsQuad(city.Core,padded) || !OnLand(city,c,padded) ||
                            OnRoad(g,padded) || OnWall(city,padded) || Crowded(occupied,padded)) continue;
                        // An apron shares the lot boundary. It is part of the parcel in
                        // the atlas and street mesh and never adds another street edge.
                        var lot=new CityLot { Outline=new List<CityPoint>(padded),Zone=CityZone.Old,Frontage=true };
                        lot.Buildings.Add(Make(CityBuildingKind.Rowhouse,c,axis,width,depth,city.Era>=3 ? 3 : 2));
                        layout.Lots.Add(lot);
                        if(--limit<=0)return;
                        s+=pitch-step;
                    }
                }
            }
        }
    }
}
