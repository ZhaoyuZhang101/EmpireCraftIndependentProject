using System;
using System.IO;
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
        CheckProvisions();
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

    static void CheckProvisions()
    {
        FlatHarvestState Stores(int amount)
        {
            var w=new WorldData(64,32,"kitchens",TerrainPreset.Continents);
            var stock=FlatHarvestResources.Of(w);
            foreach(var p in new[]{stock.Camp,stock.RealmStock(8),stock.CityStock(5)})
            {
                p.Grain=amount; p.Fish=10; p.Meat=9; p.Fruit=18;
            }
            return stock;
        }
        byte[] Capture(CityProvisions order)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            order.Write(writer);
            return stream.ToArray();
        }
        CityProvisions Restore(byte[] data)
        {
            using var reader=new BinaryReader(new MemoryStream(data));
            var order=CityProvisions.Read(reader);
            Check(reader.BaseStream.Position==data.Length,"meal payload length");
            return order;
        }
        var warehouse=Stores(32);
        var order=CityProvisions.Settle(null,warehouse,5,8,0,329,4);
        Check(order==null && CityProvisions.Settle(null,warehouse,5,8,0,930,0)==null,
            "morning stock drawn early or without workers");
        order=CityProvisions.Settle(order,warehouse,5,8,329,330,4);
        Check(order.Grain==8 && order.Fish==4 && order.Meat==3 && order.Fruit==9,"correct shared ingredient invoice");
        foreach(var p in new[]{warehouse.Camp,warehouse.RealmStock(8),warehouse.CityStock(5)})
            Check(p.Grain==24 && p.Fish==6 && p.Meat==6 && p.Fruit==9,"city, realm and camp disagree");
        int last=0,inFlight=0;
        for(int minute=330;minute<=1110;minute++)
        {
            order=CityProvisions.Settle(order,warehouse,5,8,minute-1,minute,4);
            var a=order.At(CityProvisions.Station.Mill);
            var b=order.At(CityProvisions.Station.Oven);
            var c=order.At(CityProvisions.Station.Kitchen);
            Check(a.Used<=a.Input && a.Input==8 && a.Made<=2*a.Used && a.Sent==a.Made &&
                b.Input+order.InTransit==a.Sent && b.Used<=b.Input && b.Made<=4*b.Used &&
                c.Used<=c.Input && c.Made<=3*c.Used && b.Sent<=b.Made && c.Sent<=c.Made &&
                order.ServedToday==order.Served && order.Served>=last,"non-conserving kitchen flow "+minute);
            if(order.InTransit>0)inFlight++;
            if(minute<376)Check(b.Input==0 && !b.Working,"oven used flour in transit");
            if(minute<450)Check(order.Served==0,"households collected before service");
            if(order.Served>last)Check(minute==450 || minute==720 || minute==1110,"unattended meal dispatch");
            last=order.Served;
            if(minute%37==0)
            {
                var bytes=Capture(order);
                order=Restore(bytes);
                Check(Capture(order).SequenceEqual(bytes),"production changed after reload");
            }
        }
        Check(order.Complete && order.Served==112 && inFlight==8*18 && warehouse.Camp.Grain==24,
            "missing supper, missing travel or invoice charged twice");
        var stepped=Stores(32);
        var resumed=CityProvisions.Settle(null,stepped,5,8,0,610,4);
        int first=resumed.Served;
        resumed=CityProvisions.Settle(resumed,stepped,5,8,610,1740,0);
        Check(first>0 && resumed.Worked==280 && resumed.Served==first && resumed.ServedToday==0,
            "idle order advanced or fed the next day");
        resumed=Restore(Capture(resumed));
        resumed=CityProvisions.Settle(resumed,stepped,5,8,0,2500,4);
        Check(resumed.ServedToday==112-first && resumed.Complete && stepped.Camp.Fruit==9,
            "an interrupted meal was lost or a second batch was paid");
        var bulk=Stores(800);var fine=Stores(800);
        var one=CityProvisions.Settle(null,bulk,5,8,0,30000,3);
        CityProvisions pieces=null;
        for(int m=0;m<30000;m+=11)pieces=CityProvisions.Settle(pieces,fine,5,8,m,Math.Min(m+11,30000),3);
        Check(Capture(one).SequenceEqual(Capture(pieces)) && bulk.Camp.Grain==fine.Camp.Grain &&
            bulk.Camp.Fruit==fine.Camp.Fruit,"simulation speed changed provisions");
        var damaged=Capture(resumed);
        damaged[18]=255;
        bool refused=false;
        try { Restore(damaged); } catch(InvalidDataException){refused=true;}
        Check(refused,"oversized kitchen receipt accepted");
        Console.WriteLine($"Town meals PASS | 781 minutes, {inFlight} cart-minutes, {order.Served} portions, reload, interruption and accelerated calendar");
    }
}
