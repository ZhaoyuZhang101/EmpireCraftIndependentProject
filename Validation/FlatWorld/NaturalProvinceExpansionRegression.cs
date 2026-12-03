using System;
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
    }
}
