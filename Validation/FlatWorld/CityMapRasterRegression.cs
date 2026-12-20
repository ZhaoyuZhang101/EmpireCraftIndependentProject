using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Orbis.Flat;

// Standalone .NET 8 console test referencing the FlatWorld.Core.Tests assembly.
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

    static List<CityPoint> Rect(double x, double y, double w, double h) =>
        new() { new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h) };

    static CityGrowth Plan(int era) =>
        new(new CitySite { Terrain = new Bank(), HalfExtent = 800, Seed = 381 }) { Era = era };

    public static void Main()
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
        Console.WriteLine("PASS raster ground, feather, graded blocks and reused buffers");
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
