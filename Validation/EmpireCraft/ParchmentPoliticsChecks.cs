using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void ParchmentPolitics()
    {
        var map = FlatGenerator.Generate(256, 128, "Parchment borders", TerrainPreset.Continents, default);
        var world = new EmpireWorld(map, 172);
        world.Activate();
        var sites = Enumerable.Range(0, map.Count).Where(world.Settleable).ToList();
        var realms = new List<Realm>();
        foreach (string name in new[] { "周", "晋", "韩", "燕" })
        {
            int tile = sites.First(i => world.TileCity[i] < 0 && realms.All(r => world.Distance(i, r.Capital.Tile) > 8));
            var ruler = WorldOps.Birth(world, name + "侯", Sex.Male, WorldOps.NewClan(world, name), null, null, null, 32);
            realms.Add(WorldOps.FoundRealmAt(world, name, 0x768953, tile, name + "城", ruler));
        }
        var root = realms[0]; var duke = realms[1]; var count = realms[2]; var other = realms[3];
        duke.GetOrCreate().feudal_overlord_kingdom_id = root.Key;
        count.GetOrCreate().feudal_overlord_kingdom_id = duke.Key;
        var title = world.Titles.NewObject(); title.data.name = "河东";
        duke.Capital.SetTitle(title);
        other.Capital.SetTitle(title);
        var core = new EmpireCore { id = 172, name = "晋地", titlesRecord = new() { (1d, title.Key) } };
        var rival = new EmpireCore { id = 173, name = "争正统", false_core_against_empire_id = 172, titlesRecord = new() { (2d, title.Key) } };
        var oldCores = EmpireCoreManager.EmpireCores;
        EmpireCoreManager.EmpireCores = new() { [core.id] = core, [rival.id] = rival };
        try
        {
            var top = new ParchmentPoliticalMap(world, ParchmentLevel.Domains);
            void Is(bool value, string message) => Check(value, "parchment: " + message);
            Is(top.ForCity(count.Capital.Id).Entity == root && top.ForRealm(other).Entity == other, "top domain and independent realm");
            Is(top.ParentOf(count.Key) == duke.Key && top.ParentOf(duke.Key) == root.Key, "immediate lords");
            Is(top.Subdivision(count.Capital.Tile, count.Capital) == duke.Id + 1 &&
                top.Subdivision(root.Capital.Tile, root.Capital) == root.Id + 1, "nearer zoom exposes direct vassal boundaries inside a top domain");
            var middle = new ParchmentPoliticalMap(world, ParchmentLevel.Domains, root.Key);
            Is(middle.ForRealm(count).Entity == duke && middle.ForRealm(other) == null, "focus groups the next level only");
            var bottom = new ParchmentPoliticalMap(world, ParchmentLevel.Domains, duke.Key);
            Is(bottom.ForRealm(count).Entity == count && bottom.ForRealm(root) == null, "second drill preserves the leaf");
            var held = new ParchmentPoliticalMap(world, ParchmentLevel.Realms);
            var cities = new ParchmentPoliticalMap(world, ParchmentLevel.Cities);
            var titles = new ParchmentPoliticalMap(world, ParchmentLevel.KingdomTitles);
            var imperial = new ParchmentPoliticalMap(world, ParchmentLevel.EmpireTitles);
            Is(held.ForCity(other.Capital.Id).Entity == other && cities.ForCity(other.Capital.Id).Entity == other.Capital, "direct rule and city districts");
            Is(titles.ForCity(other.Capital.Id) == titles.ForCity(duke.Capital.Id) && titles.ForCity(other.Capital.Id).Entity == title, "one title crosses two actual borders");
            Is(imperial.ForCity(other.Capital.Id).Entity == core, "lawful imperial core excludes a newer pretender");
            Is(titles.ForCity(count.Capital.Id) == null && cities.ForCity(-1) == null, "unassigned land has no fabricated title or district");
            Is(titles.Labels().CountryLabels.Single().DisplayName == title.data.name && top.Labels().CountryLabels.Count == 2, "labels use the same territories as paint and selection");
            var oldLand = held.CaptureLabels();
            var original = oldLand.Fit(default);
            var sameLand = new ParchmentPoliticalMap(world, ParchmentLevel.Realms).CaptureLabels(oldLand);
            Is(sameLand.FullyReused && sameLand.ReusedLabels.CountryLabels.SequenceEqual(original.CountryLabels),
                "identical claims keep all fitted labels through a fresh political index");
            Is(!top.RecordsChanged() && !titles.RecordsChanged() && !imperial.RecordsChanged(), "idle map does not require a rebuild");
            int occupiedTile = other.Capital.Tile;
            other.Capital.GetOrCreate().OccupiedStatus[count.Key] = new List<int> { occupiedTile };
            Is(held.RecordsChanged(), "occupation invalidates actual control");
            var occupied = new ParchmentPoliticalMap(world, ParchmentLevel.Realms);
            var alteredLand = occupied.CaptureLabels(oldLand);
            Is(!alteredLand.FullyReused && alteredLand.ReusedLabels.CountryLabels.All(e => e.EntityKey != count.Key && e.EntityKey != other.Key),
                "changed control evicts both affected labels immediately");
            var fresh = occupied.Labels().CountryLabels;
            var refitted = alteredLand.Fit(default).CountryLabels;
            Is(fresh.Count == refitted.Count && fresh.Zip(refitted, (a,b) => a.EntityKey == b.EntityKey &&
                a.TileX == b.TileX && a.TileY == b.TileY && a.TileSize == b.TileSize && a.AngleDeg == b.AngleDeg &&
                a.Curvature == b.Curvature && a.AreaTiles == b.AreaTiles && a.FormattedName == b.FormattedName).All(equal => equal),
                "incremental label geometry matches a fresh full fit");
            Is(ReferenceEquals(original.CountryLabels.Single(e => e.EntityKey == root.Key),
                refitted.Single(e => e.EntityKey == root.Key)), "occupation preserves an independent unchanged label");
            Is(occupied.ForCityTile(occupiedTile, other.Capital.Id).Entity == count &&
                titles.ForCityTile(occupiedTile, other.Capital.Id).Entity == title, "occupied tile changes control while keeping its title");
            count.GetOrCreate().feudal_overlord_kingdom_id = -1;
            Is(top.RecordsChanged(), "fealty edit invalidates without a calendar tick");
            other.Capital.GetOrCreate().title_id = -1;
            Is(titles.RecordsChanged(), "title edit invalidates without a tile transfer");
            var newImperial = new ParchmentPoliticalMap(world, ParchmentLevel.EmpireTitles);
            core.titlesRecord.Clear();
            Is(newImperial.RecordsChanged(), "lawful parent change invalidates independently of the city title");
            Console.WriteLine("PASS parchment: three generations, independent realm, titles across borders, legitimate core, labels, unassigned land and paused edits.");
        }
        finally { EmpireCoreManager.EmpireCores = oldCores; }
    }
}
