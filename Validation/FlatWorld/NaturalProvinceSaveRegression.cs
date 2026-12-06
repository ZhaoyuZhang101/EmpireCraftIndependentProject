using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Orbis.Flat;

internal static class NaturalProvinceSaveRegression
{
    const string OldSignature = "ORBIS-FLAT-01", ProvinceSignature = "ORBIS-FLAT-02";
    const int PayloadStart = 13 + sizeof(int) + 32;

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    // Small physical DEM with two islands and an empty band of ocean between them.
    static WorldData Islands()
    {
        const int width = 64, height = 32;
        var bed = new byte[width * height * sizeof(short)];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            bool island = y >= 10 && y <= 21 && (x >= 4 && x <= 12 || x >= 45 && x <= 53);
            short elevation = (short)(island ? 200 + y : -80);
            int offset = ((height - y - 1) * width + x) * 2;
            bed[offset] = (byte)elevation;
            bed[offset + 1] = (byte)(elevation >> 8);
        }
        return FlatGenerator.Generate(width, height, "province-coast-save", TerrainPreset.Earth, default, bed);
    }

    public static void Run()
    {
        var world = Islands();
        Check(Signature(FlatSave.Encode(world)) == ProvinceSignature,
            "Newly generated Earth maps must save their geographical province identities.");
        var procedural = FlatGenerator.Generate(64, 32, "province-save", TerrainPreset.Continents, default);
        Check(Signature(FlatSave.Encode(procedural)) == ProvinceSignature,
            "Newly generated procedural maps must save their geographical province identities.");
        SameMap(procedural, FlatSave.Decode(FlatSave.Encode(procedural)));
        CheckSettlement(world.Clone());
        CheckHistory(world.Clone());
        CheckFloodedHalo(world.Clone());
        CheckLegacyAndOwnership(world.Clone());
        CheckRebuiltTerritory(world.Clone());
        CheckEmergingTerritory();
        CheckRejectedBrushIsAtomic(world);
        CheckMalformed(world);
        CheckEarthSurveyMigration();

        int coast = Enumerable.Range(0, world.Count).First(i => world.Water[i] == WaterKind.Land &&
            world.Downstream[i] >= 0 && FlatTerrainAnalysis.Ocean(world.Water[world.Downstream[i]]));
        int outlet = world.Downstream[coast];
        var edit = FlatLocalTerrainBrush.Apply(world, outlet, 0, FlatBrushMode.SetHeight, 2200);
        Check(edit.AnyChanged && FlatSave.Decode(FlatSave.Encode(world)).Elevation[outlet] == 2200,
            "A raised sea outlet must be immediately saveable and reloadable.");
        Console.WriteLine("PASS natural province generation, brush, retired IDs, independent clones, rebuild, disk saves, legacy ownership and malformed maps.");
    }

    static string Signature(byte[] file) => Encoding.ASCII.GetString(file, 0, OldSignature.Length);
    static int[] Labels(WorldData world) => Enumerable.Range(0, world.Count).Select(world.NaturalProvinces.ProvinceAt).ToArray();

    static void SameMap(WorldData expected, WorldData actual)
    {
        Check(expected.NaturalProvinces != null && actual.NaturalProvinces != null &&
            expected.NaturalProvinces.NextId == actual.NaturalProvinces.NextId && Labels(expected).SequenceEqual(Labels(actual)),
            "Province labels and the next unused ID must survive intact.");
    }

    static void CheckHistory(WorldData w)
    {
        int tile = w.Index(24, 16);
        var coastBefore = Labels(w);
        var raised = FlatLocalTerrainBrush.Apply(w, tile, 0, FlatBrushMode.SetHeight, 200);
        int first = w.NaturalProvinces.ProvinceAt(tile);
        Check(raised.AnyChanged && first > 0 && coastBefore[tile] == 0, "An isolated raised island gets a province.");
        int next = w.NaturalProvinces.NextId;
        var undo = w.Clone();
        var worker = w.CloneForTerrainRebuild();
        SameMap(w, worker);
        FlatGenerator.Rebuild(worker, default);
        SameMap(w, worker);
        FlatLocalTerrainBrush.Apply(w, tile, 0, FlatBrushMode.SetHeight, -80);
        Check(Labels(w).SequenceEqual(coastBefore) && w.NaturalProvinces.NextId == next && next > Labels(w).Max() + 1,
            "Flooding the most recent island retires its ID without renumbering older provinces.");
        Check(undo.NaturalProvinces.ProvinceAt(tile) == first && worker.NaturalProvinces.ProvinceAt(tile) == first,
            "Undo and terrain-worker snapshots retain their independent coastlines.");

        // Exercise the optional cyclone and town payloads together with a retired province ID.
        w.Cyclones = FlatCycloneWeather.SpinUp(w);
        w.TownWork[4] = new byte[] { 9, 5 };
        string path = Path.Combine(Path.GetTempPath(), "orbis-province-" + Guid.NewGuid().ToString("N") + ".orbis");
        try
        {
            FlatSave.WriteAtomic(path, w);
            var restored = FlatSave.Read(path);
            SameMap(w, restored);
            Check(File.ReadAllBytes(path).SequenceEqual(FlatSave.Encode(restored)) && restored.Cyclones != null,
                "Worked saves with cyclone history and a province map round-trip byte for byte.");
            FlatLocalTerrainBrush.Apply(restored, tile, 0, FlatBrushMode.SetHeight, 200);
            Check(restored.NaturalProvinces.ProvinceAt(tile) == next, "Reloading cannot recycle a retired province ID.");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    static void CheckFloodedHalo(WorldData w)
    {
        // A dry polder one tile behind the west sea wall. The brush opens only the wall.
        int wall = w.Index(4, 16), polder = w.Index(5, 16);
        w.Elevation[polder] = w.WaterLevel[polder] = -20;
        w.Downstream[polder] = -1;
        w.Water[polder] = WaterKind.Land;
        w.NaturalProvinces.UpdateLocal(w, new[] { polder });
        Check(w.NaturalProvinces.ProvinceAt(polder) > 0, "The original dry polder has province land.");
        var breach = FlatLocalTerrainBrush.Apply(w, wall, 0, FlatBrushMode.SetHeight, -80);
        Check(breach.ChangedTiles == 1 && FlatTerrainAnalysis.Ocean(w.Water[polder]) &&
            w.Elevation[polder] == -20 && w.NaturalProvinces.ProvinceAt(polder) == 0 &&
            w.NaturalProvinces.LastChangedTiles.Contains(polder), "The unpainted flooded tile leaves its province immediately.");
        SameMap(w, FlatSave.Decode(FlatSave.Encode(w)));
    }

    static void CheckSettlement(WorldData w)
    {
        int seat = w.Index(5, 16), wall = w.Index(4, 16);
        short bed = w.Elevation[seat];
        w.Nations.Add(new Nation { Name = "Harbour", Capital = seat });
        w.Owner[seat] = 0;
        w.Population[seat] = 412;
        w.Buildings[seat] = Structure.Settlement;
        void CitySurvives(WorldData world, short expectedBed)
        {
            Check(world.Elevation[seat] == expectedBed && world.Habitable(seat) && world.NaturalProvinces.ProvinceAt(seat) > 0 &&
                world.Nations[0].Capital == seat && world.Population[seat] == 412 && world.Nations[0].Refuges == 0 &&
                world.Buildings[seat] == Structure.Settlement, "The occupied city seat, population and terrain must survive the brush.");
        }
        var cut = w.Clone();
        bool Protect(int tile) => tile == seat;
        var edit = FlatLocalTerrainBrush.ApplyStroke(cut, seat, seat, 2, FlatBrushMode.SetHeight, -80, preserveSettlement: Protect);
        Check(edit.ChangedTiles == 8 && cut.Elevation[wall] == -80, "Only the occupied tile is protected in a 3x3 cut.");
        CitySurvives(FlatSave.Decode(FlatSave.Encode(cut)), bed);

        var high = w.Clone();
        var mountain = FlatLocalTerrainBrush.Apply(high, seat, 2, FlatBrushMode.SetHeight, 3800, preserveSettlement: Protect);
        Check(mountain.ChangedTiles == 8 && high.Elevation[wall] == 3800, "A mountain brush raises land around the city.");
        CitySurvives(FlatSave.Decode(FlatSave.Encode(high)), bed);

        var cold = w.Clone();
        for (int m = 0; m < 12; m++)
        {
            cold.Temperature[seat * 12 + m] = 1;
            cold.Precipitation[seat * 12 + m] = 100;
        }
        cold.Climates[seat] = Koppen.ET;
        var ice = FlatLocalTerrainBrush.Apply(cold, seat, 0, FlatBrushMode.SetHeight, 800, preserveSettlement: Protect);
        Check(!ice.AnyChanged && cold.Climates[seat] == Koppen.ET, "The temperature lapse cannot freeze out a protected city.");
        CitySurvives(cold, bed);
        var safe = FlatLocalTerrainBrush.Apply(w, seat, 0, FlatBrushMode.SetHeight, (short)(bed + 1), preserveSettlement: Protect);
        Check(safe.ChangedTiles == 1, "Small habitable height changes remain available on an occupied tile.");

        // A dry, below-sea-level city must remain a barrier to a lateral flood.
        w.Elevation[seat] = w.WaterLevel[seat] = -20;
        w.Water[seat] = WaterKind.Land;
        w.Downstream[seat] = -1;
        w.NaturalProvinces.UpdateLocal(w, new[] { seat });
        FlatLocalTerrainBrush.Apply(w, wall, 0, FlatBrushMode.SetHeight, -80, preserveSettlement: Protect);
        Check(FlatTerrainAnalysis.Ocean(w.Water[wall]), "The sea still enters the unoccupied gap.");
        CitySurvives(FlatSave.Decode(FlatSave.Encode(w)), -20);
    }

    static void CheckLegacyAndOwnership(WorldData w)
    {
        int tile = w.Index(6, 15), zone = w.ZoneOf(tile);
        w.Nations.Add(new Nation { Name = "Old kingdom", Capital = -1 });
        int oldZone = w.ZoneOf(w.Index(50, 14));
        w.ZoneOwner[oldZone] = 0;
        for (int i = 0; i < WorldData.TilesPerZone; i++) w.Owner[w.ZoneTile(oldZone, i)] = 0;
        byte[] legacy = null;
        for (int version = 3; version <= 7; version++)
        {
            w.UsesSurveyedLakeBeds = version >= 4;
            w.UsesSurveyedStraits = version >= 5;
            w.UsesGlobalStraits = version >= 6;
            if (version == 7) w.TownWork[4] = new byte[] { 2, 3 };
            legacy = AsLegacy(FlatSave.Encode(w), w.Count);
            Check(BitConverter.ToInt32(legacy, PayloadStart) == version, "Legacy fixture uses the requested terrain/town version.");
            var read = FlatSave.Decode(legacy);
            var readAgain = FlatSave.Decode(legacy);
            SameMap(read, readAgain);
            Check(legacy.SequenceEqual(FlatSave.Encode(read)) && w.Owner.SequenceEqual(read.Owner),
                "An untouched legacy map opens with deterministic provinces and preserves its original bytes and ownership.");
        }
        var migrated = FlatSave.Decode(legacy);
        FlatLocalTerrainBrush.Apply(migrated, migrated.Index(24, 16), 0, FlatBrushMode.SetHeight, 240);
        Check(Signature(FlatSave.Encode(migrated)) == ProvinceSignature, "A legacy terrain edit persists its exact province IDs.");
        SameMap(migrated, FlatSave.Decode(FlatSave.Encode(migrated)));

        var rebuilt = FlatSave.Decode(legacy);
        var previous = rebuilt.CloneForTerrainRebuild();
        FlatGenerator.Rebuild(rebuilt, default);
        Check(Signature(FlatSave.Encode(rebuilt)) == ProvinceSignature, "Explicit recalculation commits the migrated province IDs.");
        SameMap(previous, rebuilt);

        var political = FlatSave.Decode(legacy);
        political.Owner[tile] = 0;
        Invalid(() => FlatSave.Encode(political), "Legacy zone ownership validation");
        political.MarkProvinceOwnershipEdited();
        var upgraded = FlatSave.Encode(political);
        var reopened = FlatSave.Decode(upgraded);
        Check(Signature(upgraded) == ProvinceSignature && political.Owner.SequenceEqual(reopened.Owner) &&
            reopened.ZoneOwner[zone] == -1, "An upgraded save preserves mixed claims in a 4×4 zone.");
        Invalid(() => FlatSave.Decode(AsLegacy(upgraded, w.Count)), "Mixed ownership in a legacy file");
        political.ZoneOwner[zone] = 0;
        Invalid(() => FlatSave.Encode(political), "Inconsistent mixed-zone summary");
    }

    static void CheckMalformed(WorldData w)
    {
        var bytes = FlatSave.Encode(w);
        int section = bytes.Length - (w.Count + 2) * sizeof(int);
        int water = w.Index(24, 16), left = w.Index(8, 16), right = w.Index(48, 16);
        void Corrupt(int offset, int value, string reason)
        {
            var changed = (byte[])bytes.Clone();
            BitConverter.GetBytes(value).CopyTo(changed, offset);
            Invalid(() => FlatSave.Decode(Seal(changed)), reason);
        }
        Corrupt(section, int.MaxValue, "Unbounded tile count");
        Corrupt(section + 4, -1, "Negative ID allocator");
        Corrupt(section + 4, int.MaxValue, "Exhausted ID allocator");
        Corrupt(section + 4, w.NaturalProvinces.ProvinceAt(left), "Allocator may reissue a live ID");
        Corrupt(section + 8 + water * 4, 1, "Province on open water");
        Corrupt(section + 8 + left * 4, 0, "Unlabelled land");
        Corrupt(section + 8 + left * 4, int.MaxValue, "Unallocated province ID");
        Corrupt(section + 8 + right * 4, w.NaturalProvinces.ProvinceAt(left), "Disconnected province");
        Invalid(() => FlatSave.Decode(Seal(bytes.Take(bytes.Length - 1).ToArray())), "Truncated label");
        Invalid(() => FlatSave.Decode(Seal(bytes.Concat(new byte[] { 1 }).ToArray())), "Trailing province byte");
    }

    static void CheckRebuiltTerritory(WorldData world)
    {
        int seat = world.Index(7, 15), town = world.Index(6, 13);
        int coast = world.Index(12, 14), historicSea = world.Index(13, 14);
        world.Nations.Add(new Nation { Name = "Coastal kingdom", Capital = seat, Refuges = 10 });
        foreach (int zone in new[] { world.ZoneOf(seat), world.ZoneOf(coast) })
        {
            world.ZoneOwner[zone] = 0;
            for (int k = 0; k < WorldData.TilesPerZone; k++) world.Owner[world.ZoneTile(zone, k)] = 0;
        }
        world.Population[seat] = 125;
        world.Population[town] = 400;
        world.Population[coast] = 35;
        world.Buildings[seat] = world.Buildings[town] = Structure.Settlement;
        var legacy = FlatSave.Decode(AsLegacy(FlatSave.Encode(world), world.Count));
        Check(legacy.NaturalProvinces.ProvinceAt(historicSea) == 0 && legacy.NaturalProvinces.ProvinceAt(coast) > 0,
            "The original 4x4 coastal holding contains both historically owned sea and occupied dry ground.");
        var lagoon = legacy.Clone();
        var coastalSimulation = new FlatSimulation(lagoon);
        FlatLocalTerrainBrush.Apply(lagoon, historicSea, 0, FlatBrushMode.SetHeight, 250);
        coastalSimulation.ReconcileProvinceEdit(lagoon.NaturalProvinces.LastChangedTiles);
        int countedLand = Enumerable.Range(0, lagoon.Count).Count(t => lagoon.Owner[t] == 0 && lagoon.NaturalProvinces.ProvinceAt(t) > 0);
        Check(lagoon.Owner[historicSea] == 0 && coastalSimulation.OwnedTileCount(0) == countedLand,
            "A historically claimed stretch of water counts toward land territory once reclaimed.");
        var rebuilt = legacy.CloneForTerrainRebuild();
        rebuilt.Elevation[coast] = -600;
        FlatGenerator.Rebuild(rebuilt, default);
        var read = FlatSave.Decode(FlatSave.Encode(rebuilt));
        Check(read.NaturalProvinces.ProvinceAt(coast) == 0 && read.Owner[coast] == -1 &&
            read.Owner[historicSea] == 0 && read.ZoneOwner[read.ZoneOf(coast)] == -1,
            "Rebuild must release newly flooded land, keep historic water claims, and refresh the mixed zone summary.");
        Check(read.Nations[0].Capital == seat && read.Population[seat] == 170 && read.Population[town] == 400 &&
            read.Population[coast] == 0 && read.Nations[0].Refuges == 0,
            "The existing habitable capital takes displaced residents even if another settlement has a larger population.");
        Check(legacy.Owner[coast] == 0 && legacy.Population[coast] == 35, "The published source world remains intact.");

        for (int tile = 0; tile < read.Count; tile++)
            if (read.Owner[tile] == 0 && read.NaturalProvinces.ProvinceAt(tile) > 0) read.Elevation[tile] = -600;
        FlatGenerator.Rebuild(read, default);
        var flooded = FlatSave.Decode(FlatSave.Encode(read));
        Check(flooded.Nations[0].Capital == -1 && flooded.Nations[0].Refuges == 570 &&
            flooded.Population.All(value => value == 0), "A completely flooded nation retains its people as refugees.");
    }

    static void CheckEarthSurveyMigration()
    {
        const string resources = "Assets/ORBIS/Resources/ORBIS/FlatWorld/";
        const int width = 256;
        var heights = File.ReadAllBytes(resources + "Earth256.bytes");
        var water = File.ReadAllBytes(resources + "EarthWater256.bytes");
        var rivers = File.ReadAllBytes(resources + "EarthRivers.bytes");
        var fresh = FlatGenerator.Generate(width, width / 2, "legacy-survey-migration", TerrainPreset.Earth,
            default, heights, water, rivers);
        var saved = FlatSave.Encode(fresh);
        var legacyBytes = AsLegacy(saved, fresh.Count);
        var older = FlatSave.Decode(legacyBytes);
        var provisional = older.NaturalProvinces;
        FlatEarthRiverReference.Restore(older, heights, water, rivers, default);
        Check(!ReferenceEquals(provisional, older.NaturalProvinces), "The first survey must finish the provisional legacy Earth partition.");
        SameMap(fresh, older);
        Check(legacyBytes.SequenceEqual(FlatSave.Encode(older)), "Survey attachment preserves untouched legacy Earth save bytes.");

        var attached = older.NaturalProvinces;
        FlatEarthRiverReference.Restore(older, heights, water, rivers, default);
        Check(ReferenceEquals(attached, older.NaturalProvinces), "A survey is consumed once for legacy province migration.");
        var current = FlatSave.Decode(saved);
        var identities = current.NaturalProvinces;
        FlatEarthRiverReference.Restore(current, heights, water, rivers, default);
        Check(ReferenceEquals(identities, current.NaturalProvinces) && saved.SequenceEqual(FlatSave.Encode(current)),
            "Survey attachment must preserve the authoritative province map and canonical bytes of the new envelope.");
    }

    static void CheckRejectedBrushIsAtomic(WorldData source)
    {
        var bytes = FlatSave.Encode(source);
        int table = bytes.Length - (source.Count + 2) * sizeof(int);
        BitConverter.GetBytes(int.MaxValue - 1).CopyTo(bytes, table + sizeof(int));
        var world = FlatSave.Decode(Seal(bytes));
        int shore = world.Index(4, 16);
        short bed = world.Elevation[shore];
        var water = world.Water[shore];
        int revision = world.EffectiveTerrainRevision;
        Check(!FlatLocalTerrainBrush.Apply(world, shore, 0, FlatBrushMode.SetHeight, bed).AnyChanged,
            "A no-op stroke does not need any IDs.");
        bool rejected = false;
        try { FlatLocalTerrainBrush.Apply(world, shore, 2, FlatBrushMode.SetHeight, -80); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && world.Elevation[shore] == bed && world.Water[shore] == water &&
            world.EffectiveTerrainRevision == revision && bytes.SequenceEqual(FlatSave.Encode(world)),
            "A rejected brush must leave terrain, population, ID allocator and the entire save unchanged.");
    }

    static void CheckEmergingTerritory()
    {
        foreach (bool historicBorder in new[] { false, true })
        {
            var world = new WorldData(64, 32, "emerge-owner", TerrainPreset.Earth);
            Array.Fill(world.Elevation, (short)-80);
            int seat = world.Index(30, 16), other = world.Index(29, 16), reclaimed = world.Index(31, 16);
            world.Elevation[seat] = 250;
            if (historicBorder) world.Elevation[other] = 250;
            FlatGenerator.Rebuild(world, default);
            world.Nations.Add(new Nation { Name = "Old harbour", Capital = seat });
            world.Owner[seat] = 0;
            if (historicBorder)
            {
                world.Nations.Add(new Nation { Name = "Older harbour", Capital = other });
                world.Owner[other] = 1;
            }
            var local = world.Clone();
            var simulation = new FlatSimulation(local);
            FlatLocalTerrainBrush.Apply(local, reclaimed, 0, FlatBrushMode.SetHeight, 250);
            simulation.ReconcileProvinceEdit(local.NaturalProvinces.LastChangedTiles);
            var global = world.CloneForTerrainRebuild();
            global.Elevation[reclaimed] = 250;
            FlatGenerator.Rebuild(global, default);
            var restored = FlatSave.Decode(FlatSave.Encode(global));
            int province = world.NaturalProvinces.ProvinceAt(seat);
            Check(province == local.NaturalProvinces.ProvinceAt(reclaimed) && province == restored.NaturalProvinces.ProvinceAt(reclaimed),
                "Reclaimed coastal ground attaches to the existing province in both editing paths.");
            Check(local.Owner.SequenceEqual(restored.Owner) && local.ZoneOwner.SequenceEqual(restored.ZoneOwner) &&
                restored.Owner[reclaimed] == (historicBorder ? -1 : 0) && restored.Owner[seat] == 0 &&
                (!historicBorder || restored.Owner[other] == 1),
                "New ground inherits a sole owner's territory; a mixed historical province preserves all competing claims.");
        }
    }

    static byte[] AsLegacy(byte[] current, int tiles)
    {
        var old = current.Take(current.Length - (tiles + 2) * sizeof(int)).ToArray();
        Encoding.ASCII.GetBytes(OldSignature).CopyTo(old, 0);
        return Seal(old);
    }

    static byte[] Seal(byte[] file)
    {
        int length = file.Length - PayloadStart;
        BitConverter.GetBytes(length).CopyTo(file, OldSignature.Length);
        using var sha = SHA256.Create();
        sha.ComputeHash(file, PayloadStart, length).CopyTo(file, PayloadStart - 32);
        return file;
    }

    static void Invalid(Action action, string reason)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Accepted invalid province save: " + reason);
    }
}
