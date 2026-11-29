using System;
using System.Linq;
using System.Threading;
using Orbis.Flat;

internal static class TownStoresRegression
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }

    static void CheckTrees(WorldData w)
    {
        FlatTreeInstance found = default;
        bool exists = false;
        for (int tile = 0; tile < w.Count && !exists; tile++)
            for (int slot = 0; slot < FlatPhysicalTrees.SlotsPerTile && !exists; slot++)
                exists = FlatPhysicalTrees.TryGet(w, tile, slot, out found) && found.FruitReady;
        Check(exists, "Ripe fruit on the actual generated map");
        int key = found.Tile, id = found.Slot;
        Check(FlatPhysicalTrees.TryGatherFruit(w, key, id, out int fruit) && fruit > 0, "Fruit harvest");
        Check(!FlatPhysicalTrees.TryGatherFruit(w, key, id, out _), "Fruit cannot be picked twice");
        Check(FlatPhysicalTrees.TryCut(w, key, id, out int logs) && logs > 0, "Tree felling");
        Check(!FlatPhysicalTrees.TryCut(w, key, id, out _), "A stump cannot yield logs");
        var read = FlatSave.Decode(FlatSave.Encode(w));
        Check(FlatPhysicalTrees.TryGet(read, key, id, out var tree) && tree.IsStump && !tree.FruitReady, "Exact stump survives save");
    }

    public static void Run()
    {
        var world = FlatGenerator.Generate(64, 32, "town-warehouse", TerrainPreset.Continents, CancellationToken.None);
        var original = FlatSave.Encode(world);
        Check(FlatSave.Encode(FlatSave.Decode(original)).SequenceEqual(original), "Unworked map round trip");
        var state = FlatHarvestResources.Of(world);
        Check(FlatSave.Encode(world).SequenceEqual(original), "Looking at stock keeps the original schema");
        int tile = Array.FindIndex(state.StandingWood, wood => wood >= 10);
        Check(tile >= 0, "Timber fixture");
        var actor = new WildlifeActor { Id = 843, Species = WildlifeSpecies.Rabbit };
        world.Wildlife.Add(actor);
        Check(FlatHarvestResources.TryTakeGame(world, actor, out var load), "Actual prey is acquired");
        Check(!FlatHarvestResources.TryTakeGame(world, actor, out _), "Prey cannot be taken twice");
        int before = state.StandingWood[tile];
        load.Wood = FlatHarvestResources.TakeStandingWood(world, tile, 10);
        load.Fruit = 3; load.Grain = 7;
        Check(state.StandingWood[tile] == before - 10 && state.Camp.Wood == 0 && state.Camp.Meat == 0, "Loads in transit are not inventory");
        FlatHarvestResources.StoreCargo(world, 1, 2, load);
        var stock = state.CityStock(2);
        Check(stock.Meat == 55 && stock.Pelts == 1 && stock.Fruit == 3 && stock.Grain == 7 && stock.Wood == 10, "Delivery into the city warehouse");
        Check(state.RealmStock(1).Wood == 10 && state.CityStock(3).Wood == 0, "Settlement ownership");
        world.TownWork[2] = new byte[]{3,6,9};
        var file = FlatSave.Encode(world);
        var restored = FlatSave.Decode(file);
        var savedStock = FlatHarvestResources.Of(restored);
        Check(savedStock.StandingWood[tile] == before - 10 && savedStock.CityStock(2).Grain == 7 && savedStock.CityStock(2).Fruit == 3, "World save restores standing wood and stock");
        Check(restored.TownWork[2].SequenceEqual(world.TownWork[2]), "Resident and crop payload survives load");
        Check(FlatSave.Encode(restored).SequenceEqual(file), "Deterministic worked save");
        var copy = world.CloneForTerrainRebuild();
        FlatGenerator.Rebuild(copy, CancellationToken.None);
        Check(FlatHarvestResources.Of(copy).StandingWood[tile] == before - 10 && FlatHarvestResources.Of(copy).CityStock(2).Meat == 55, "Rebuild keeps harvests");
        copy.TownWork[2][0] = 0;
        Check(world.TownWork[2][0] == 3, "Clone isolates in-flight work");
        CheckTrees(world);
        Console.WriteLine("Town stores PASS | carried, delivered, ownership, timber, legacy saves, saved cargo, clone/rebuild");
    }
}
