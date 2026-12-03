using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Orbis.Flat;

internal static class ProceduralNaturalGeographyRegression
{
    static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    static NaturalAddress At(INaturalAtlas atlas, WorldData world, int x, int y)
    {
        int tile = world.Index(x, y);
        return atlas.Lookup((tile % world.Width + .5) * 360 / world.Width - 180,
            world.Latitude(tile), world.Water[tile]);
    }

    static void Put(WorldData world, int x, int y, WaterKind water, short height, Landform form)
    {
        int tile = world.Index(x, y);
        world.Water[tile] = water;
        world.Elevation[tile] = height;
        if (world.Facts != null) world.Facts.Forms[tile] = form;
    }

    static WorldData Headland(string seed)
    {
        var world = new WorldData(128, 64, seed, TerrainPreset.Continents);
        world.Facts = new FlatTerrainFacts(world.Count);
        Array.Fill(world.Water, WaterKind.DeepOcean);
        Array.Fill(world.Elevation, (short)-2600);
        for (int y = 15; y < 50; y++)
        for (int x = 90; x < 126; x++)
            if ((x - 107) * (x - 107) + (y - 32) * (y - 32) <= 16 * 16)
                Put(world, x, y, WaterKind.Land, 100, Landform.Plain);
        for (int x = 117; x <= 138; x++)
        for (int y = 30; y <= 34; y++) Put(world, x, y, WaterKind.Land, 100, Landform.Plain);
        for (int x = 107; x <= 114; x++)
        for (int y = 38; y <= 43; y++) Put(world, x, y, WaterKind.Land,
            (short)(1800 + ((x + y) % 3) * 500), Landform.Mountains);
        for (int x = 98; x <= 102; x++)
        for (int y = 35; y <= 39; y++) Put(world, x, y, WaterKind.Land, 1900, Landform.Plateau);
        for (int x = 101; x <= 103; x++)
        for (int y = 27; y <= 29; y++) Put(world, x, y, WaterKind.Lake, 70, Landform.Water);
        for (int y = 21; y <= 27; y++)
        {
            int x = 108 + (y - 21) / 2;
            Put(world, x, y, WaterKind.River, 100, Landform.Floodplain);
            world.Downstream[world.Index(x, y)] = world.Index(108 + (y + 1 - 21) / 2, y + 1);
        }
        for (int x = 29; x <= 33; x++)
        for (int y = 31; y <= 34; y++) Put(world, x, y, WaterKind.Land, 110, Landform.Plain);
        return world;
    }

    static void CheckAnchors(WorldData world, INaturalAtlas atlas)
    {
        var names = new HashSet<string>();
        foreach (var place in atlas.Places)
        {
            Require(names.Add(place.Name), "Duplicated natural feature name: " + place.Name);
            Require(place.Longitude >= -180 && place.Longitude < 180 && Math.Abs(place.Latitude) < 90,
                "Label outside the planet: " + place.Name);
            int x = (int)Math.Floor((place.Longitude + 180) / 360 * world.Width);
            int y = (int)Math.Floor((place.Latitude + 90) / 180 * world.Height);
            var address = At(atlas, world, x, y);
            Require(ReferenceEquals(place.IsMajor ? address.Major : address.Region, place),
                "The anchor is outside its own feature: " + place.Name + " at " + x + "," + y);
        }
    }

    static void CheckHeadland()
    {
        var world = Headland("洛汀");
        var captured = ProceduralNaturalGeography.Capture(world);
        var atlas = captured(default);
        var first = At(atlas, world, 127, 32);
        var last = At(atlas, world, 1, 32);
        var plain = At(atlas, world, 103, 31);
        Require(first.Region?.Kind == "半岛" && ReferenceEquals(first.Region, last.Region),
            "The narrow projection across the dateline must have one peninsula name.");
        Require(plain.Region?.Kind == "平原" && ReferenceEquals(first.Major, plain.Major),
            "The peninsula must remain attached to the mainland plain.");
        Require(At(atlas, world, 110, 40).Region?.Kind == "山地" || At(atlas, world, 110, 40).Region?.Kind == "山脉",
            "The relief-defined massif needs a mountain name.");
        Require(At(atlas, world, 100, 37).Region?.Kind == "高原", "Flat upland must be a plateau.");
        Require(At(atlas, world, 30, 32).Region?.Kind == "岛屿", "Detached land is an island.");
        Require(At(atlas, world, 102, 28).Region?.Kind == "湖泊", "Inland lake missing.");
        Require(At(atlas, world, 109, 23).Region?.Kind == "河流" &&
            ReferenceEquals(At(atlas, world, 109, 23).Region, At(atlas, world, 111, 27).Region),
            "The drainage channel must keep its name through a diagonal reach.");
        var coastPick = atlas.Lookup(first.Region.Longitude, first.Region.Latitude, WaterKind.ShallowOcean);
        Require(coastPick.Major?.Kind == "大洋" && coastPick.Region == null,
            "A fine-grained ocean pick inside a coarse land pixel must never receive a terrestrial place.");
        CheckAnchors(world, atlas);
        world.Seed = "流云";
        var renamed = ProceduralNaturalGeography.Capture(world)(default);
        Require(At(renamed, world, 1, 32).Region.Name != first.Region.Name &&
            At(renamed, world, 103, 31).Region.Name != plain.Region.Name, "Seed must influence smaller-region names.");
        Array.Fill(world.Water, WaterKind.Lake);
        Array.Clear(world.Elevation, 0, world.Count);
        Array.Clear(world.Facts.Forms, 0, world.Count);
        var rebuilt = captured(default);
        Require(atlas.Places.Select(p => p.Name).SequenceEqual(rebuilt.Places.Select(p => p.Name)),
            "The worker read mutable world arrays or used an unstable naming order.");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { captured(cancelled.Token); throw new Exception("Atlas ignored cancellation."); }
        catch (OperationCanceledException) { }
    }

    static void CheckBayAndBowl()
    {
        var world = Headland("闭湾");
        for (int i = 0; i < world.Count; i++)
        {
            bool wasOcean = FlatTerrainAnalysis.Ocean(world.Water[i]);
            world.Water[i] = wasOcean ? WaterKind.Land : WaterKind.MiddleOcean;
            world.Elevation[i] = wasOcean ? (short)150 : (short)-700;
        }
        var atlas = ProceduralNaturalGeography.Capture(world)(default);
        var bay = At(atlas, world, 127, 32);
        Require(bay.Region?.Kind == "海湾" && bay.Region == At(atlas, world, 1, 32).Region &&
            bay.Major == At(atlas, world, 107, 32).Major, "The marine inlet should be a single bay of the adjoining sea.");
        var bowl = new WorldData(64, 32, "环山洼地", TerrainPreset.GreatContinent);
        Array.Fill(bowl.Elevation, (short)1100);
        bowl.Elevation[bowl.Index(30, 16)] = 120;
        atlas = ProceduralNaturalGeography.Capture(bowl)(default);
        Require(At(atlas, bowl, 30, 16).Region?.Kind == "盆地" && At(atlas, bowl, 15, 16).Region?.Kind == "高原",
            "An enclosed low floor and the surrounding upland must retain different physical forms without cached facts.");
    }

    static void CheckIslandWorld()
    {
        var world = new WorldData(64, 32, "远帆", TerrainPreset.Archipelago);
        Array.Fill(world.Water, WaterKind.DeepOcean);
        Array.Fill(world.Elevation, (short)-2500);
        Put(world, 12, 16, WaterKind.Land, 120, Landform.Plain);
        var atlas = ProceduralNaturalGeography.Capture(world)(default);
        Require(At(atlas, world, 12, 16).Major?.Kind == "岛屿" && atlas.Places.All(p => p.Kind != "群岛"),
            "A single small island in a world ocean must not be called an archipelago.");
        Put(world, 15, 16, WaterKind.Land, 80, Landform.Plain);
        Put(world, 45, 15, WaterKind.Land, 100, Landform.Plain);
        atlas = ProceduralNaturalGeography.Capture(world)(default);
        var first = At(atlas, world, 12, 16);
        var second = At(atlas, world, 15, 16);
        Require(first.Major?.Kind == "群岛" && first.Major == second.Major && first.Region?.Kind == "岛屿" &&
            first.Region != second.Region && At(atlas, world, 45, 15).Major?.Kind == "岛屿",
            "Nearby islets should form an archipelago while a remote solitary island keeps its identity.");
        CheckAnchors(world, atlas);
    }

    static void CheckFineWaterAndFragments(WorldData dry)
    {
        int width = ProceduralNaturalGeography.SampleWidth(dry.Width);
        // This sample is inside one coarse land cell, away from its centre.
        int x = (6 * 80 + 1) * dry.Width / (6 * width), y = (6 * 50 + 1) * dry.Width / (6 * width);
        int cx = (2 * 80 + 1) * dry.Width / (2 * width), cy = (2 * 50 + 1) * dry.Width / (2 * width);
        Require(x != cx || y != cy, "The subcell freshwater fixture must differ from its pixel centre.");
        dry.Water[dry.Index(x, y)] = WaterKind.Lake;
        var atlas = ProceduralNaturalGeography.Capture(dry)(default);
        Require(At(atlas, dry, x, y).Region?.Kind == "湖泊" && At(atlas, dry, cx, cy).Region?.Kind == "平原",
            "A sampled small lake and its land bank in the same pixel must have distinct addresses.");
        CheckAnchors(dry, atlas);
        var mosaic = new WorldData(256, 128, "星罗群岛", TerrainPreset.Archipelago);
        for (int i = 0; i < mosaic.Count; i++)
        {
            int col = i % mosaic.Width;
            if ((col + i / mosaic.Width) % 2 != 0) continue;
            mosaic.Water[i] = col < 128 ? WaterKind.DeepOcean : WaterKind.Lake;
            mosaic.Elevation[i] = col < 128 ? (short)-2000 : (short)-40;
        }
        atlas = ProceduralNaturalGeography.Capture(mosaic)(default);
        Require(atlas.Places.Count < 350 && atlas.Places.Any(p => p.Kind == "湖泊") &&
            atlas.Places.Any(p => p.Kind == "岛屿"), "Fragmented coast and lake masks must have a bounded usable catalogue.");
        CheckAnchors(mosaic, atlas);
    }

    static void CheckBasinsAndBridge()
    {
        var world = new WorldData(128, 64, "双海盆", TerrainPreset.InlandSea);
        Array.Fill(world.Elevation, (short)120);
        for (int y = 24; y <= 46; y++)
        for (int x = 19; x <= 69; x++)
            if (Math.Min((x - 30) * (x - 30), (x - 58) * (x - 58)) + (y - 35) * (y - 35) <= 100 ||
                (x >= 30 && x <= 58 && y == 35))
                Put(world, x, y, WaterKind.DeepOcean, -2000, Landform.Water);
        var atlas = ProceduralNaturalGeography.Capture(world)(default);
        Require(At(atlas, world, 30, 35).Major?.Kind == "大洋" && At(atlas, world, 58, 35).Major?.Kind == "大洋" &&
            At(atlas, world, 30, 35).Major != At(atlas, world, 58, 35).Major,
            "Two open basins connected by a strait must remain separately named.");
        Require(At(atlas, world, 44, 35).Region?.Kind != "海湾", "A through strait must not be a closed-backed bay.");
        for (int i = 0; i < world.Count; i++)
        {
            bool wasOcean = FlatTerrainAnalysis.Ocean(world.Water[i]);
            world.Water[i] = wasOcean ? WaterKind.Land : WaterKind.DeepOcean;
            world.Elevation[i] = wasOcean ? (short)100 : (short)-2000;
        }
        atlas = ProceduralNaturalGeography.Capture(world)(default);
        Require(At(atlas, world, 44, 35).Region?.Kind != "半岛", "An isthmus with two landward exits is not a peninsula.");
    }

    public static void Run()
    {
        CheckHeadland();
        CheckBasinsAndBridge();
        CheckBayAndBowl();
        CheckIslandWorld();
        var emptySea = new WorldData(64, 32, "无涯", TerrainPreset.Continents);
        Array.Fill(emptySea.Water, WaterKind.DeepOcean);
        Array.Fill(emptySea.Elevation, (short)-3000);
        var atlas = ProceduralNaturalGeography.Capture(emptySea)(default);
        Require(atlas.Places.Count == 1 && atlas.Places[0].Kind == "大洋",
            "A uniformly submerged globe should have one ocean and no invented land.");
        var dry = new WorldData(520, 260, "厚土", TerrainPreset.GreatContinent);
        Array.Fill(dry.Elevation, (short)140);
        atlas = ProceduralNaturalGeography.Capture(dry)(default);
        var address = atlas.Lookup(720, 90, WaterKind.Land);
        Require(address.Major?.Kind == "大陆" && address.Region?.Kind == "平原",
            "Dry homogeneous ground must retain its continent and plain at the pole.");
        Require(ProceduralNaturalGeography.SampleWidth(WorldData.MaxWidth) <= 256 &&
            ProceduralNaturalGeography.SampleWidth(WorldData.MaxWidth) == ProceduralNaturalGeography.SampleWidth(dry.Width),
            "Large-world snapshot work and atlas storage must have a fixed grid limit.");
        CheckAnchors(dry, atlas);
        CheckFineWaterAndFragments(dry);
        var actual = FlatGenerator.Generate(96, 48, "雾汐群山", TerrainPreset.Continents, default);
        atlas = ProceduralNaturalGeography.Capture(actual)(default);
        CheckAnchors(actual, atlas);
        Require(atlas.Places.Any(p => p.Kind == "大陆") && atlas.Places.Count(p => p.Kind == "大洋") >= 2 &&
            atlas.Places.Any(p => !p.IsMajor && p.Kind != "岛屿"), "The generated preset needs browsable macro and local names.");
        Console.WriteLine("PASS generated natural geography, headlands, basins, freshwater, anchored labels, seeded snapshot and grid limit");
    }
}
