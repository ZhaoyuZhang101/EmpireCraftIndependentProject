using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Orbis.Flat;

// Run with --city-map-raster on the same layout and raster code as the game.
// Hand-drawn parcels keep the reference pixels independent of the generator.
// Digests from CityMapRaster.cs blob 8f42c00 cover raw RGBA32 before premultiplication.
internal static class CityMapRasterRegression
{
    sealed class Bank : ICityGroundLimits
    {
        public bool IsWater(double x, double y) => Math.Abs(x + y * .25 - 19) < 9;
        public bool IsSteep(double x, double y) => x - y * .5 < -72;
        public bool StopRoad(double x, double y) => IsSteep(x, y);
    }

    sealed class Holdings : ICityGroundLimits, ICityDistrict, ICitySurveyMargin
    {
        public bool Contains(double x,double y) => ContainsDisc(x,y,0);
        public bool ContainsDisc(double x,double y,double r) => Math.Max(Math.Abs(x),Math.Abs(y))+r<=92;
        public double RadiusAt(int era) => 160;
        public bool Excluded(double x,double y) => !ContainsDisc(x,y,28);
        public bool IsWater(double x,double y) => Math.Abs(x)<7;
        public bool IsSteep(double x,double y) => Excluded(x,y) || Math.Abs(x-28)<6 && Math.Abs(y)<18;
        public bool StopRoad(double x,double y) => IsSteep(x,y);
    }

    static List<CityPoint> Rect(double x, double y, double w, double h) =>
        new() { new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h) };

    static CityGrowth Plan(int era) =>
        new(new CitySite { Terrain = new Bank(), HalfExtent = 800, Seed = 381 }) { Era = era };

    internal static void Run()
    {
        var city = Plan(2);
        var chart = new CityLayout();
        chart.Ground.Add(Rect(-96, -54, 154, 109));
        chart.Ground.Add(Rect(-40, -42, 124, 90));
        chart.Blocks.Add(Rect(-66, -30, 112, 44));
        chart.Blocks.Add(Rect(-32, 4, 64, 24));
        chart.Blocks.Add(Rect(107, -37, 11, 12));
        Check("overlap", city, chart, 512, 211,
            "76D72095FB0E59E2E6D9D5DE3D7FB02A1C166FACDB94D810ED21041A496954F3");
        Check("sparse", city, chart, 1280, 701,
            "31AAA7A811E2075E6C2B6B7A43896A983F4FCA4BDEFE75F493B64896B363E1FB");
        Check("district", city, chart, 2048, 211,
            "A890025A0822E28A062FD35AC72D2473E3086F954CCB7F719E32BA8B23A614B7");
        Check("edge", city, chart, 2049, 76,
            "B90ACD0A3DC8F5D932F92DE3DE26278D6D9B1B9F8556F9A085C345DA8DDA38D8", new CityPoint(-87.75, -22.5));
        Check("solid", city, chart, 193, 6,
            "EDFC142C50B9E5FF805EADBC90B0CE396003BE0574166B04AD8634884675641E", new CityPoint(-24, -13));
        Check("empty", city, chart, 257, 22,
            "259ED407692CE420A3C27C9ED3515F5BA1E756C9AC279133E8A53CF21A4D3FD0", new CityPoint(420, -51));
        // A differently tinted, partially graded block under the old chart.
        var expansion = new CityLayout();
        expansion.Ground.Add(Rect(-22, -70, 138, 110));
        expansion.Blocks.Add(Rect(-4, -61, 93, 48));
        var work = CityLayout.StageUpgrade(city, chart, Plan(5), expansion, 7, 24);
        Check("graded", work.city, work.layout, 513, 196,
            "BD9CABE0D553A67974F4F3256AF69F175A984EDF909664CDC69DC8026525EA12");
        CheckAmenities();
        CheckSurveyMargin();
        Console.WriteLine("PASS raster ground, feather, graded blocks, reused buffers, amenity plots and survey margins");
    }

    static void CheckSurveyMargin()
    {
        var boundary=new Holdings();
        var site=new CitySite { Terrain=boundary, HalfExtent=800, Seed=381 };
        var city=new CityGrowth(site) { Era=3 };
        var chart=new CityLayout();
        chart.Blocks.Add(Rect(-85,-85,170,170));
        byte[] Draw(int n,CityPoint? window=null) =>
            CityMapRaster.Render(city,chart,n,window.HasValue?27:96,true,windowCentre:window);
        foreach(int size in new[]{192,384,2048})
        {
            site.District=null;
            var before=Draw(size);
            site.District=boundary;
            var after=Draw(size);
            double step=192.0/size;
            int lowered=0;
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                int k=(y*size+x)*4;
                double east=(x+.5)*step-96, north=(y+.5)*step-96;
                double inside=64-Math.Max(Math.Abs(east),Math.Abs(north));
                if(after[k+3]>before[k+3] || after[k]!=before[k] || after[k+1]!=before[k+1] || after[k+2]!=before[k+2])
                    throw new InvalidOperationException("Soil spread or changed colour");
                if(after[k+3]==before[k+3])continue;
                if(inside<0 || inside>19 || boundary.IsWater(east,north) || boundary.IsSteep(east,north))
                    throw new InvalidOperationException("A bank, slope or interior pixel changed");
                if(inside<step && after[k+3]>8)throw new InvalidOperationException("Hard cut at district limit");
                lowered++;
            }
            if(lowered<size*12)throw new InvalidOperationException("Missing inward fade along surveyed exclusion");
        }
        // Registered windows sample the same world-space noise. A texture
        // boundary alone must never be mistaken for the end of a holding.
        var wide=Draw(384);
        var narrow=Draw(108,new CityPoint(-54,0));
        for(int y=0;y<108;y++)
        for(int x=0;x<108;x++)
            if(narrow[(y*108+x)*4+3]!=wide[((y+138)*384+x+30)*4+3])
                throw new InvalidOperationException("District fade moved with the camera");
    }

    static void CheckAmenities()
    {
        var city = Plan(5);
        var axis = CityPoint.FromAngle(.51);
        var palette = new HashSet<(byte, byte, byte)>();
        foreach (var (kind, w, d, variants) in new[] {
            (CityBuildingKind.PocketPark, 18, 16, 2), (CityBuildingKind.PublicToilet, 8, 6, 2),
            (CityBuildingKind.Recreation, 20, 16, 3), (CityBuildingKind.Eatery, 12, 10, 2) })
        {
            if (!palette.Add(CityMapRaster.BuildingColour(kind)))
                throw new InvalidOperationException("Indistinct overview colour for " + kind);
            var seen = new HashSet<int>();
            var views = new HashSet<string>();
            for (int n = 0; n < 128 && seen.Count < variants; n++)
            {
                var centre = new CityPoint(-32 + n * 1.37, -n * .26);
                var b = new CityBuilding { Centre = centre, Axis = axis, Width = w, Depth = d, Kind = kind,
                    Storeys = kind == CityBuildingKind.Eatery ? 3 : 1,
                    Footprint = CityGeometry.Quad(centre, axis, w * .5, d * .5) };
                if (!seen.Add(CityAmenities.Variant(b))) continue;
                var lot = new CityLot { Outline = new List<CityPoint>(b.Footprint), Zone = CityZone.Grid };
                var layout = new CityLayout();
                layout.Lots.Add(lot);
                lot.Buildings.Add(b);
                const int size = 192;
                var image = CityMapRaster.Render(city, layout, size, 16, true, windowCentre: centre);
                var colours = new HashSet<int>();
                for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    int k = (j * size + i) * 4;
                    var p = centre + new CityPoint((i + .5) / 6 - 16, (j + .5) / 6 - 16);
                    if (CityGeometry.Contains(b.Footprint, p) != (image[k + 3] != 0))
                        throw new InvalidOperationException($"{kind} outside surveyed plot or unpainted at {p}");
                    if (image[k + 3] != 0) colours.Add(image[k] << 16 | image[k + 1] << 8 | image[k + 2]);
                }
                if (colours.Count < 5 || !views.Add(Convert.ToHexString(SHA256.HashData(image))))
                    throw new InvalidOperationException("Missing map details or variant for " + kind);
                var atlas = CityMapRaster.Render(city, layout, 33, 66, false, windowCentre: centre);
                var ink = CityMapRaster.BuildingColour(kind);
                const int mid = (16 * 33 + 16) * 4;
                if ((atlas[mid], atlas[mid + 1], atlas[mid + 2]) != ink)
                    throw new InvalidOperationException("Missing overview mark for " + kind);
                b.Construction = 2;
                var work = CityMapRaster.Render(city, layout, 33, 16, true, windowCentre: centre);
                if ((work[mid], work[mid + 1], work[mid + 2]) != (218, 188, 147))
                    throw new InvalidOperationException("Unfinished amenity printed as complete: " + kind);
            }
            if (seen.Count != variants) throw new InvalidOperationException("Missing variants for " + kind);
        }
    }

    static void Check(string label, CityGrowth city, CityLayout chart, int size, double half, string expected,
        CityPoint? centre = null)
    {
        var scratch = new byte[checked(size * size * 4)];
        Array.Fill(scratch, (byte)0xA5);
        var image = CityMapRaster.Render(city, chart, size, half, true, windowCentre: centre, reuse: scratch);
        var digest = Convert.ToHexString(SHA256.HashData(image));
        if (!ReferenceEquals(image, scratch) || digest != expected)
            throw new InvalidOperationException($"City map {label} changed at {size}px, RGBA32 digest {digest}");
    }
}
