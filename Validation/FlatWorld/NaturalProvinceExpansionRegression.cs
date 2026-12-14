using System;
using System.Linq;
using Orbis.Flat;

internal static class NaturalProvinceExpansionRegression
{
    public static void Run()
    {
        var world = new WorldData(64, 32, "coastal-frontier", TerrainPreset.Continents);
        for (int i = 0; i < world.Count; i++)
            world.Elevation[i] = (short)(i % world.Width >= 21 && i % world.Width <= 43 ? 100 : -1200);
        FlatGenerator.Rebuild(world, default);
        var sim = new FlatSimulation(world);
        int seat = world.Index(21, 16);
        if (sim.Found(seat) != 0) throw new Exception("Could not found coastal nation");
        for (int i = 0; i < world.Count; i++)
            if (world.Owner[i] >= 0 && FlatTerrainAnalysis.AreaWater(world.Water[i]))
                throw new Exception("Founding the first coastal holding claimed open water.");
        Console.WriteLine("PASS coastal national frontier excludes the sea");

        var units = world.NaturalProvinces;
        int held = units.ProvinceAt(seat);
        if (units.TilesOf(held).Count != world.Owner.Count(o => o == 0))
            throw new Exception("Founding must claim exactly the coastal capital's province.");
        int Neighbor(int tile, int d) => world.Neighbor(tile, d);
        bool Touches(int t) => Enumerable.Range(0, 4).Any(d => units.ProvinceAt(Neighbor(t, d)) == held);
        var adjacent = units.TilesOf(held).SelectMany(t => Enumerable.Range(0, 4).Select(d => Neighbor(t, d)))
            .Where(t => t >= 0 && world.Habitable(t) && world.Owner[t] < 0)
            .Select(units.ProvinceAt).SelectMany(units.TilesOf).First(t => !Touches(t));
        world.Nations[0].Food = 1000;
        if (!sim.Annex(adjacent, 0) || units.TilesOf(units.ProvinceAt(adjacent)).Any(t => world.Owner[t] != 0))
            throw new Exception("An interior click must annex the full adjacent province.");
        var before = Enumerable.Range(0, world.Count).Where(t => world.Owner[t] == 0).ToHashSet();
        sim.Step(15);
        var added = Enumerable.Range(0, world.Count).Where(t => world.Owner[t] == 0 && !before.Contains(t)).ToArray();
        if (added.Length == 0 || added.Select(units.ProvinceAt).Distinct().Count() != 1 ||
            added.Length != units.TilesOf(units.ProvinceAt(added[0])).Count ||
            !added.Any(t => Enumerable.Range(0, 4).Any(d => before.Contains(Neighbor(t, d)))))
            throw new Exception("The timed national expansion must take exactly one whole neighboring province.");
        Console.WriteLine("PASS manual and timed national expansion each acquire one whole adjacent province.");
    }
}
