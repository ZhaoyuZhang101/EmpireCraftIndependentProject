using System;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void ParchmentThemes()
    {
        var earth = File.ReadAllBytes("Assets/ORBIS/Resources/ORBIS/FlatWorld/Earth256.bytes");
        foreach (var preset in new[] { TerrainPreset.Earth, TerrainPreset.Archipelago })
        {
            var map = FlatGenerator.Generate(256, 128, "Thematic holdings", preset, default,
                preset == TerrainPreset.Earth ? earth : null);
            var world = new EmpireWorld(map, 73);
            world.Activate();
            var sites = Enumerable.Range(0, map.Count).Where(world.Settleable)
                .GroupBy(tile => map.NaturalProvinces.ProvinceAt(tile)).Take(4).Select(unit => unit.First()).ToArray();
            var duke = WorldOps.Birth(world, "安", Sex.Male, WorldOps.NewClan(world, "陈"), null, null, null, 26);
            var realm = WorldOps.FoundRealmAt(world, "齐", 0x18432D, sites[0], "临淄", duke);
            var seat = realm.Capital;
            var port = WorldOps.FoundCity(world, sites[1], realm, "东港");
            var island = WorldOps.FoundCity(world, sites[2], realm, "海岛");
            var faith = world.Religions.NewObjectFromKey(71); faith.Name = "海神教";
            var otherFaith = world.Religions.NewObjectFromKey(15); otherFaith.Name = "日教";
            seat.SetReligion(faith); port.SetReligion(faith); realm.SetReligion(otherFaith);
            var culture = world.Cultures.NewObjectFromKey(37); culture.Name = "海湾文化";
            culture.Family = "AtlasTestCulture";
            seat.SetCulture(culture); realm.SetCulture(culture);

            void Is(bool yes, string what) => Check(yes, "parchment themes (" + preset + "): " + what);
            var religion = new ParchmentThemeMap(world, ParchmentTheme.Religion);
            var religionLabels = religion.Labels();
            Is(religionLabels.CountryLabels.Count > 0 && religionLabels.CountryLabels.All(l => l.DisplayName == faith.Name && l.Baseline != null),
                "religion parchment theme emits curved faith names directly on the map");
            var provinceLabels = ParchmentProvinceLabels.Capture(world).Fit(default);
            int unclaimedProv = map.NaturalProvinces.ProvinceAt(sites[3]);
            Is(provinceLabels.CountryLabels.Count > 0 && provinceLabels.CountryLabels.All(l => !string.IsNullOrWhiteSpace(l.DisplayName) && l.Baseline != null) &&
                provinceLabels.CountryLabels.Any(l => l.DisplayName == seat.Name) &&
                string.IsNullOrEmpty(ParchmentProvinceLabels.ProvinceName(world, unclaimedProv)) &&
                provinceLabels.CountryLabels.Count <= 3,
                "natural provinces parchment theme names owned provinces only and leaves unclaimed provinces unnamed");
            Is(religion.PickCity(-1, port.Id, seat.Id, seat.Id, .42f, .42f) == port.Id &&
                religion.PickCity(-1, port.Id, seat.Id, seat.Id, .18f, .18f) == -1,
                "rounded three-to-one category edge picks the painted land and keeps the unheld interior");
            var district = religion.ForCity(seat.Id);
            Is(district.City == seat && district.Value == null && district.ValueText == faith.Name &&
                district.Category.Key == faith.Key && district.Category.Ink == 1 && religion.Legend.Count == 1 &&
                district.Category == religion.ForCity(port.Id).Category, "shared local faith crosses city borders");
            Is(religion.ForTile(seat.Tile) == district && religion.ForTile(sites[3]) == null &&
                religion.ForCity(island.Id) == null && religion.ForTile(-1) == null && religion.ForCity(int.MaxValue) == null,
                "unheld land and islands without local faith stay blank even with a state faith");
            Is(!religion.RecordsChanged(), "unchanged faith records");
            var restored = EmpireSave.Decode(EmpireSave.Encode(world, 6), map);
            var restoredFaith = new ParchmentThemeMap(restored, ParchmentTheme.Religion).ForCity(seat.Id);
            var restoredCulture = new ParchmentThemeMap(restored, ParchmentTheme.Culture).ForCity(seat.Id);
            Is(restoredFaith?.Category.Key == faith.Key && restoredFaith.Category.Color == district.Category.Color &&
                restoredCulture?.Category.Key == culture.Key && restoredCulture.ValueText == culture.Name,
                "a restored save keeps ids, labels and palette colors");
            island.SetReligion(world.Religions.NewObjectFromKey(faith.Key));
            Is(new ParchmentThemeMap(world, ParchmentTheme.Religion).ForCity(island.Id) == null,
                "a reference with a duplicate id outside the native store is not a surveyed faith");
            island.SetReligion(null);
            port.SetReligion(otherFaith);
            Is(religion.RefreshValues(), "city conversion requests new fill while paused");
            var converted = new ParchmentThemeMap(world, ParchmentTheme.Religion);
            Is(converted.Legend.Select(e => e.Key).SequenceEqual(new[] { otherFaith.Key, faith.Key }) &&
                converted.ForCity(seat.Id).Category.Color == district.Category.Color,
                "legend entries are stable by record id, independent of encounter order");
            otherFaith.Name = "日轮教";
            Is(converted.RecordsChanged(), "category rename invalidates legend and hover");
            world.Religions.RemoveObject(otherFaith);
            Is(new ParchmentThemeMap(world, ParchmentTheme.Religion).ForCity(port.Id) == null,
                "dissolved faith has no fill");

            var palette = OnomasticsRule.ALL_CULTURE_COLOR;
            palette.Add(culture.Family, EcColor.FromRgb(0x8F514D));
            try
            {
                var cultures = new ParchmentThemeMap(world, ParchmentTheme.Culture);
                var cultureLabels = cultures.Labels();
                Is(cultureLabels.CountryLabels.Count > 0 &&
                    cultureLabels.CountryLabels.All(l => l.DisplayName == culture.Name && l.Baseline != null),
                    "culture parchment theme emits curved local culture names on the map");
                Is(cultures.ForCity(port.Id) == null && cultures.ForCity(seat.Id).Category.Color == 0x8F514D &&
                    cultures.ForCity(seat.Id).Category.Key == culture.Key, "culture reads the city and its configured palette");
                palette[culture.Family] = EcColor.FromRgb(0x2C574C);
                Is(cultures.RecordsChanged(), "edited culture palette reaches the map");
                seat.SetCulture(null);
                Is(new ParchmentThemeMap(world, ParchmentTheme.Culture).ForCity(seat.Id) == null,
                    "removing local culture does not inherit the ruler's culture");
            }
            finally { palette.Remove(culture.Family); }

            Is(ExtensionManager<Realm, KingdomExtension.KingdomExtraData>.GetOrCreate(realm, true) == null &&
                new ParchmentThemeMap(world, ParchmentTheme.Government).ForCity(seat.Id) == null &&
                ExtensionManager<Realm, KingdomExtension.KingdomExtraData>.GetOrCreate(realm, true) == null,
                "a government page does not initialize a realm's missing regime");
            var office = realm.GetOrCreate();
            Is(new ParchmentThemeMap(world, ParchmentTheme.Government).ForCity(seat.Id) == null,
                "an unrelated realm record's zero-initialized enum does not establish a bureaucratic government");
            office.regime = new Regime { type = RegimeType.LvLing };
            Is(new ParchmentThemeMap(world, ParchmentTheme.Government).ForCity(seat.Id)?.Category.Key == (long)RegimeType.LvLing,
                "the first enum value is valid when the realm actually practices the bureaucratic regime");
            var variant = RegimeVariants.Register("TestVariant", RegimeType.Feudalism);
            realm.SetRegimeType(variant);
            office.regime = new Regime { type = RegimeType.Feudalism };
            Is(new ParchmentThemeMap(world, ParchmentTheme.Government).ForCity(seat.Id)?.Category.Key == (long)variant,
                "a saved variant stays distinct from its live base behavior");
            office.regime = null;
            realm.SetRegimeType(RegimeType.ClassicalRepublic);
            var government = new ParchmentThemeMap(world, ParchmentTheme.Government);
            Is(government.ForCity(port.Id).Category.Key == (long)RegimeType.ClassicalRepublic && government.Legend.Count == 1,
                "government reads the holding realm's saved regime before its runtime template loads");
            realm.SetRegimeType(RegimeType.Feudalism);
            Is(government.RecordsChanged(), "government reform invalidates the fill");
            realm.SetRegimeType((RegimeType)941765);
            Is(new ParchmentThemeMap(world, ParchmentTheme.Government).ForCity(seat.Id) == null,
                "an unavailable regime is not assigned an unrelated template");

            int?[] completed = { 0, 4, null };
            var construction = new ParchmentThemeMap(world, ParchmentTheme.Development, id => completed[id]);
            var initialBuildingLabels = construction.Labels();
            Is(construction.ForCity(seat.Id).Value == 0 && construction.ForCity(seat.Id).ValueText == "0 座" &&
                construction.ForCity(island.Id) == null && construction.ForCity(port.Id).Value == 4 &&
                construction.Legend.All(c => c.Name.Contains("座")), "completed building units, genuine zero, absent survey");
            completed[port.Id] = 3;
            Is(construction.RecordsChanged() && !construction.RefreshValues() && construction.ForCity(port.Id).Value == 3 &&
                construction.ForCity(port.Id).ValueText == "3 座", "within-band construction updates the exact inspector count");
            Is(initialBuildingLabels.CountryLabels.Any(l => l.DisplayName == "4 座") &&
                construction.Labels().CountryLabels.Any(l => l.DisplayName == "3 座"),
                "within-band construction replaces the building count on the parchment itself");
            completed[port.Id] = 5;
            Is(construction.RefreshValues(), "a newly completed building moves a district over a legend boundary");
            Is(new ParchmentThemeMap(world, ParchmentTheme.Development).ForCity(port.Id) == null,
                "absent construction data cannot be estimated from wealth or population");

            seat.Population = 0; port.Population = 499.99; island.Population = 3000000001d;
            var population = new ParchmentThemeMap(world, ParchmentTheme.Population);
            var popLabels = population.Labels();
            var beforeCensus = population.CaptureLabels();
            beforeCensus.Fit(default);
            Is(popLabels.CountryLabels.Count > 0 && popLabels.CountryLabels.All(l => l.DisplayName.Contains("人") && l.Baseline != null),
                "population parchment theme emits curved population labels on the map");
            var devLabels = construction.Labels();
            Is(devLabels.CountryLabels.Count > 0 && devLabels.CountryLabels.All(l => l.DisplayName.Contains("座") && l.Baseline != null),
                "development parchment theme emits curved building-count labels on the map");
            var govLabels = government.Labels();
            Is(govLabels.CountryLabels.Count > 0 && govLabels.CountryLabels.All(l => l.DisplayName == government.ForCity(seat.Id).Category.Name && l.Baseline != null),
                "government parchment theme emits curved regime names on the map");
            Is(population.ForCity(port.Id).Value == 499 && population.ForCity(seat.Id).ValueText == "0 人" &&
                population.ForCity(island.Id).ValueText == "3,000,000,001 人" && population.Legend.All(c => c.Name.Contains("人")),
                "whole-person census uses the same units at zero, below thresholds, and beyond 32 bits");
            port.Population = 498;
            Is(population.RecordsChanged() && !population.RefreshValues() && !population.RecordsChanged() &&
                population.ForCity(port.Id).Value == 498, "same-band births and deaths update without repainting the atlas");
            var newCensus = population.CaptureLabels(beforeCensus);
            Is(popLabels.CountryLabels.Any(l => l.DisplayName == "499 人") && !newCensus.FullyReused &&
                newCensus.Fit(default).CountryLabels.Any(l => l.DisplayName == "498 人") &&
                population.Labels().CountryLabels.Any(l => l.DisplayName == "498 人"),
                "the refreshed layout and the synchronous preview both show the exact updated census");
            port.Population = 500;
            Is(population.RefreshValues() && new ParchmentThemeMap(world, ParchmentTheme.Population).ForCity(port.Id).Category.Key !=
                population.ForCity(port.Id).Category.Key, "population threshold changes band");
            port.Population = double.NaN;
            Is(new ParchmentThemeMap(world, ParchmentTheme.Population).ForCity(port.Id) == null, "unknown population is separate from zero");

            void CheckBands(ParchmentTheme theme, long[] floors, Action<long> setValue)
            {
                for (int i = 0; i < floors.Length; i++)
                {
                    setValue(floors[i]);
                    var lower = new ParchmentThemeMap(world, theme, id => completed[id]);
                    Is(lower.Legend.Select(c => c.Key).SequenceEqual(floors) && lower.Legend[i].Ink == i + 1 &&
                        lower.ForCity(port.Id).Category == lower.Legend[i] && lower.ForCity(port.Id).Value == floors[i],
                        theme + " exact lower boundary " + floors[i]);
                    if (i + 1 == floors.Length) continue;
                    setValue(floors[i + 1] - 1);
                    Is(!lower.RefreshValues() && lower.ForCity(port.Id).Value == floors[i + 1] - 1,
                        theme + " last amount in range " + floors[i]);
                }
            }
            CheckBands(ParchmentTheme.Population, new long[] { 0, 1, 500, 2000, 10000, 50000 }, n => port.Population = n);
            CheckBands(ParchmentTheme.Development, new long[] { 0, 1, 5, 10, 25, 50 }, n => completed[port.Id] = (int)n);

            int sea = Array.FindIndex(map.Water, FlatTerrainAnalysis.Ocean);
            world.TileCity[sea] = seat.Id;
            Is(population.ForTile(sea) == null, "water in an old district record remains bare");
            var fresh = new ParchmentThemeMap(world, ParchmentTheme.Population);
            island.EndedMonth = world.Month;
            Is(fresh.RecordsChanged() && new ParchmentThemeMap(world, ParchmentTheme.Population).ForTile(island.Tile) == null,
                "dead holdings and their stale tile ids cannot color an island");
            foreach (var theme in new[] { ParchmentTheme.Terrain, ParchmentTheme.Political })
                Is(new ParchmentThemeMap(world, theme).Legend.Count == 0 && new ParchmentThemeMap(world, theme).ForCity(seat.Id) == null,
                    "base terrain and the political hierarchy keep their own render path");

            // Verify separate small territories sharing a government/culture/faith still receive labels
            // even when another disconnected holding of the same category is much larger.
            realm.SetRegimeType(RegimeType.Feudalism);
            int isolatedSite = Enumerable.Range(0, map.Count).First(t =>
                world.Settleable(t) && world.TileCity[t] < 0 &&
                world.Distance(t, seat.Tile) > 10 && world.Distance(t, port.Tile) > 10 && world.Distance(t, island.Tile) > 10);
            var smallRealmLeader = WorldOps.Birth(world, "平", Sex.Male, WorldOps.NewClan(world, "鲁"), null, null, null, 28);
            var smallRealm = WorldOps.FoundRealmAt(world, "鲁", 0x3C6E47, isolatedSite, "曲阜", smallRealmLeader);
            smallRealm.SetRegimeType(RegimeType.Feudalism);
            var multiGov = new ParchmentThemeMap(world, ParchmentTheme.Government).Labels();
            Is(multiGov.CountryLabels.Count >= 2,
                $"government parchment theme labels every independent realm sharing a regime (got {multiGov.CountryLabels.Count})");
        }
        Console.WriteLine("PASS parchment themes: Earth and archipelago, local faith/culture/regime, completed buildings, census units and paused changes.");
    }
}
