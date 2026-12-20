using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void NaturalProvincePolitics()
    {
        checks = 0;
        WorldLaws.Reset();
        GameData.Folder = DataFolder();
        RuleData.Load();
        var map = FlatGenerator.Generate(128, 64, "PROVINCE-FOUNDING", TerrainPreset.GreatContinent, default);
        var world = new EmpireWorld(map, 13);
        int seat = Enumerable.Range(0, map.Count).Where(tile => world.Settleable(tile) &&
                map.NaturalProvinces.TilesOf(map.NaturalProvinces.ProvinceAt(tile)).Count > 1)
            .OrderByDescending(tile => EmpireBootstrap.SiteScore(world, tile)).First();
        var city = EmpireBootstrap.FoundHouse(world, seat).Capital;
        var unit = map.NaturalProvinces.TilesOf(map.NaturalProvinces.ProvinceAt(seat));
        Check(city.Tiles.Count == unit.Count && unit.All(t => world.CityAt(t) == city),
            "Founding a house on the mainland must secure the whole natural province around its seat.");
        var restoredMap = FlatSave.Decode(FlatSave.Encode(map));
        var resumed = EmpireSave.Decode(EmpireSave.Encode(world, 7), restoredMap);
        int frontier = city.Tiles.SelectMany(t => Enumerable.Range(0, 4).Select(d => map.Neighbor(t, d))).First(t =>
            t >= 0 && world.TileCity[t] < 0 && world.Claimable(t) && WorldOps.ClaimEntryObstacle(world, city, t) == null);
        WorldOps.ClaimTile(world, city, frontier);
        WorldOps.ClaimTile(resumed, resumed.Cities[city.Id], frontier);
        Check(EmpireSave.Encode(world, 7).SequenceEqual(EmpireSave.Encode(resumed, 7)),
            "A generated province and its fully reloaded membership produce identical city records after their next land acquisition.");

        world = EmpireRunner.Open(map, 13);
        CheckProvinceOwners(world);
        foreach (var realm in world.Realms)
        {
            var accessible = OpeningWalk(world, realm.Capital);
            Check(realm.Cities.All(town => accessible.Contains(town.Tile)),
                "A whole-province opening corridor must still give every home town a walkable route from the capital.");
        }
        Check(world.Cities.Count == world.Realms.Count && RuralSettlementSystem.Save().Count > 0 &&
            RuralSettlementSystem.Save().All(v => OpeningWalk(world,RuralSettlementSystem.CityOf(v),18).Contains(map.Index(v.x,v.y))),
            "Secondary settlements open as reachable dependencies, one provincial capital per realm.");
        CheckProvinceClaimsAndConquest();
        CheckProvincePioneers();
        ProvinceReservations();
        ProvinceSeatClearance();
        ProvinceCapitalClearance();
        ProvinceFarmClearance();
        ProvinceVillageOwner();
        CheckHistoricalProvinceHoldings();
        CheckPlannedCounty();
        CheckProvinceBrushOwnership();
        CheckLandmassAfterProvinceEdit();
        CheckPoliticalTerrainRebuild();
        CheckOccupiedProvinceEdits();
        CheckRiverProvinceCityGrowth();
        CheckProvinceExpansionLimits();
        CheckLargeProvinceGrowth();
        CheckSuburbanProvinceClaims();
        Console.WriteLine("PASS natural province polity (" + checks + " checks)");
    }

    // Four cells per province make disputed holdings, walking corridors and exact edge changes easy to audit.
    static void PartitionPlain(WorldData map)
    {
        var labels = new int[map.Count];
        for (int tile = 0; tile < map.Count; tile++)
            labels[tile] = 1 + tile % map.Width / 2 + tile / map.Width / 2 * (map.Width / 2);
        map.NaturalProvinces = NaturalProvinceMap.Restore(map, labels, labels.Max() + 1);
    }

    static void CheckProvinceOwners(EmpireWorld world)
    {
        var provinces = world.Map.NaturalProvinces;
        var owners = new Dictionary<int, int>();
        for (int tile = 0; tile < world.Map.Count; tile++)
        {
            int province = provinces.ProvinceAt(tile), owner = world.TileCity[tile];
            if (province == 0) { Check(owner == -1, "Open water stays unowned."); continue; }
            if (owners.TryGetValue(province, out int earlier))
                Check(owner == earlier, "A new game's natural province cannot be split between holdings.");
            else owners.Add(province, owner);
        }
        Check(EmpireInvariants.Check(world).Count == 0, "Both city and map indexes remain consistent.");
    }

    static void CheckProvinceClaimsAndConquest()
    {
        var world = PioneerFixture(timber: 0, prepareMap: PartitionPlain);
        var map = world.Map;
        var city = world.Cities[0];
        var title = world.Titles.NewObject();
        city.SetTitle(title);
        int near = map.Index(17, 16), far = map.Index(40, 16);
        int block = map.NaturalProvinces.ProvinceAt(near);
        int[] geography = Enumerable.Range(0, map.Count).Select(map.NaturalProvinces.ProvinceAt).ToArray();
        int before = city.Tiles.Count;
        Check(!GodOps.ClaimTileByGod(world, city, far, out _), "A country cannot take a disconnected province.");
        WildernessPlotSystem.Load(new List<WildPlot> { new WildPlot { id = 1, zones = new List<int> { map.Index(16, 17) } } }, 2);
        city.AddZone(world.CellAt(near));
        Check(city.Tiles.Count == before && GodOps.CanClaimTile(world, city, near) == "god_fail_plot",
            "An otherwise free frontier province cannot take a protected county plot through its other edge.");
        WildernessPlotSystem.Load(null, 1);
        int interior = map.Index(16, 16);
        Check(GodOps.ClaimableTiles(world, city).Contains(interior), "The claim preview covers a neighboring province's interior.");
        Check(GodOps.ClaimTileByGod(world, city, interior, out _), "Clicking any tile uses the province's open frontier.");
        Check(city.Tiles.Count == before + 4 && map.NaturalProvinces.TilesOf(block).All(t => world.CityAt(t) == city),
            "The normal city expansion entry point acquires exactly the adjacent province.");
        city.RemoveZone(world.CellAt(map.Index(19, 17)));
        Check(world.CityAt(city.Tile) == city && city.Tiles.Count == 8, "A release cannot cut up a seat province.");
        city.RemoveZone(world.CellAt(near));
        Check(city.Tiles.Count == before && map.NaturalProvinces.TilesOf(block).All(t => world.TileCity[t] < 0),
            "A non-seat province is released as a unit.");
        var rival = EmpireBootstrap.FoundHouse(world, far);
        var record = city.GetOrCreate();
        EmpireSimulation.Month(world);
        Check(city.Tiles.Count == before + 4, "The normal monthly simulation annexes one neighboring four-cell province.");
        CheckProvinceOwners(world);
        double people = city.Population;
        int[] holdings = city.Tiles.ToArray();
        city.SetKingdom(rival);
        Check(holdings.SequenceEqual(city.Tiles) && holdings.All(t => world.RealmAt(t) == rival) &&
            city.Population == people && ReferenceEquals(city.GetOrCreate(), record),
            "A city changing kingdom carries each claimed province and keeps its own household and administrative records.");
        Check(geography.SequenceEqual(Enumerable.Range(0, map.Count).Select(map.NaturalProvinces.ProvinceAt)),
            "Founding, conquest and named administrative titles cannot redraw the natural geography.");
        Check(world.Titles.Get(title.Key) == title && world.Titles.Count == 1,
            "Owning and releasing provinces do not manufacture administrative titles.");
    }

    static void CheckProvinceExpansionLimits()
    {
        int previousLimit = ModClass.CITY_MAX_ZONES;
        try
        {
            ModClass.CITY_MAX_ZONES = 3;
            var world = PioneerFixture(timber: 0, prepareMap: PartitionPlain);
            var city = world.Cities[0];
            var map = world.Map;
            Check(!CityExpansionPatch.AtLimit(city), "A four-cell founding province spends one of three expansion slots.");
            for (int held = 1; held < 3; held++)
            {
                var choice = CityExpansionPatch.PickNeighborProvinceEntry(city);
                Check(choice != null && CityZoneGrowth.Instance.getZoneToClaim(city.Leader, city) == choice,
                    "The stock growth entry must keep the province choice instead of rescoring individual cells.");
                var before = new HashSet<int>(city.Tiles);
                EmpireSimulation.Month(world);
                var added = city.Tiles.Where(t => !before.Contains(t)).ToArray();
                Check(added.Length == 4 && added.All(t => map.NaturalProvinces.ProvinceAt(t) == map.NaturalProvinces.ProvinceAt(choice.Index)) &&
                    added.Any(t => Enumerable.Range(0, 4).Any(d => before.Contains(map.Neighbor(t, d)))),
                    "Each simulated month takes exactly one entire province along a shared edge.");
            }
            Check(CityExpansionPatch.AtLimit(city), "The configured province cap takes effect at exactly three holdings.");
            EmpireSimulation.Month(world);
            Check(city.Tiles.Count == 12, "Monthly growth respects the configured province limit.");
            int manual = GodOps.ClaimableTiles(world, city).First();
            Check(GodOps.ClaimTileByGod(world, city, manual, out _) && city.Tiles.Count == 16,
                "The manual border brush can take a full province beyond the automatic cap.");
            city.RemoveZone(world.CellAt(manual));
            city.RemoveZone(world.CellAt(city.Tiles[^1]));
            Check(!CityExpansionPatch.AtLimit(city) && city.Tiles.Count == 8, "Releasing provinces frees their slots.");
            ModClass.CITY_MAX_ZONES = 0;
            Check(!CityExpansionPatch.AtLimit(city), "A zero limit still permits unlimited expansion.");
            var legacy = PioneerFixture(timber: 0);
            var legacyCity = legacy.Cities[0];
            ModClass.CITY_MAX_ZONES = 2;
            Check(!CityExpansionPatch.AtLimit(legacyCity), "A legacy map without a partition still counts single cells.");
            WorldOps.ClaimTile(legacy, legacyCity, legacyCity.Tile - 1);
            Check(CityExpansionPatch.AtLimit(legacyCity), "The legacy city reaches the configured two-cell limit.");
        }
        finally { ModClass.CITY_MAX_ZONES = previousLimit; }
    }

    static void CheckLargeProvinceGrowth()
    {
        // Large Earth holdings can individually exceed the default 50-cell cap.
        var map = new WorldData(512, 256, "large Earth holdings", TerrainPreset.Earth);
        Array.Fill(map.Water, WaterKind.DeepOcean);
        var labels = new int[map.Count];
        for (int y = 124; y < 132; y++)
            for (int x = 248; x < 264; x++)
            {
                int tile = map.Index(x, y);
                map.Water[tile] = WaterKind.Land;
                map.Elevation[tile] = 100;
                map.Fertility[tile] = .8f;
                labels[tile] = x < 256 ? 1 : 2;
            }
        map.NaturalProvinces = NaturalProvinceMap.Restore(map, labels, 3);
        var world = new EmpireWorld(map, 32);
        world.Activate();
        var city = EmpireBootstrap.FoundHouse(world, map.Index(252, 127)).Capital;
        int limit = ModClass.CITY_MAX_ZONES;
        bool priorMode = WorldLaws.NoCommoners.Enabled, expansion = WorldLaws.KingdomExpansion.Enabled;
        try
        {
            ModClass.CITY_MAX_ZONES = 50;
            Check(city.Tiles.Count == 64 && !CityExpansionPatch.AtLimit(city),
                "A large Earth province cannot fill fifty expansion slots by itself.");
            WorldLaws.NoCommoners.Enabled = false;
            city.Population = SkeletonRules.Capacity(world, city);
            world.Month = 11;
            WorldLaws.KingdomExpansion.Enabled = false;
            EmpireSimulation.Month(world);
            Check(city.Tiles.Count == 64 && world.Cities.Count == 1 && world.CityAt(map.Index(256, 127)) == null,
                "The yearly growth path cannot bypass a closed expansion law by founding a daughter town.");
            world.Month = 23;
            WorldLaws.KingdomExpansion.Enabled = true;
            EmpireSimulation.Month(world);
            Check(city.Tiles.Count == 128 && map.NaturalProvinces.TilesOf(2).All(t => world.CityAt(t) == city),
                "The yearly growth path annexes the entire neighboring large Earth province.");
        }
        finally
        {
            ModClass.CITY_MAX_ZONES = limit;
            WorldLaws.NoCommoners.Enabled = priorMode;
            WorldLaws.KingdomExpansion.Enabled = expansion;
        }
    }

    static void CheckSuburbanProvinceClaims()
    {
        var world = PioneerFixture(timber: 0, prepareMap: PartitionPlain);
        var city = world.Cities[0];
        var map = world.Map;
        int before = city.Tiles.Count;
        var claimed = new HashSet<int>(city.Tiles);
        int changes = SettlementGround.SyncSuburbanEvolution(world, city, 1, false, maxFoundPerCall: 4);
        var added = city.Tiles.Where(t => !claimed.Contains(t)).ToArray();
        Check(changes > 0 && added.Length == 4 && added.Select(map.NaturalProvinces.ProvinceAt).Distinct().Count() == 1 &&
            added.Any(t => Enumerable.Range(0, 4).Any(d => claimed.Contains(map.Neighbor(t, d)))),
            "One suburban update may add only one adjacent province, even when several village slots are empty.");
        CheckProvinceOwners(world);
        WorldLaws.KingdomExpansion.Enabled = false;
        try
        {
            SettlementGround.SyncSuburbanEvolution(world, city, 2, false, maxFoundPerCall: 4);
            Check(city.Tiles.Count == before + 4, "Suburban surveys cannot extend borders when expansion is off.");
        }
        finally { WorldLaws.KingdomExpansion.Enabled = true; }
        world = PioneerFixture(timber: 0, prepareMap: PartitionPlain);
        city = world.Cities[0];
        var village = RuralSettlementSystem.Add(17, 16, false, 0, false);
        RuralSettlementSystem.Found(city, village, 18, 16, 8);
        RuralSettlementSystem.ClaimPending();
        Check(city.Tiles.Count == 8 && world.CityAt(world.Map.Index(17, 16)) == city,
            "A newly founded village claims its own province without grabbing neighboring provinces in a tile ring.");
    }

    static void CheckProvincePioneers()
    {
        var world = PioneerFixture(timber: 6, prepareMap: PartitionPlain);
        var source = world.Cities[0];
        world.Month=1;
        PioneerSettlementSystem.Month(world);
        var party=world.Pioneers.Single();
        var journey=party.Route;
        var map=world.Map;
        int destination=map.NaturalProvinces.ProvinceAt(journey[^1]);
        int origin=map.NaturalProvinces.ProvinceAt(source.Tile);
        Check(destination!=origin && journey.All(t=>map.NaturalProvinces.ProvinceAt(t)==origin ||
            map.NaturalProvinces.ProvinceAt(t)==destination),"Expeditions may not leapfrog a natural province.");
        var before=(int[])world.TileCity.Clone();
        for(int i=0;i<party.TravelMonths;i++){world.Month++;PioneerSettlementSystem.Month(world);}
        var colony=ProvinceSettlementSystem.StandingSubordinates(source).Single();
        Check(world.Pioneers.Count==0 && world.Cities.Count==1 && world.PioneerFrontiers.Count==0 &&
            ProvinceSettlementSystem.StageOf(colony)==SubordinateSettlementStage.Hamlet &&
            ProvinceSettlementSystem.ProvinceIdOf(world,colony)==destination &&
            map.NaturalProvinces.TilesOf(destination).All(t=>world.CityAt(t)==source) &&
            map.NaturalProvinces.TilesOf(destination).Any(t=>Enumerable.Range(0,4).Any(d=>{
                int n=map.Neighbor(t,d);return n>=0&&before[n]==source.Id;})),
            "Claim a single adjoining holding under the mother capital, then build the first colony there.");
        Check(colony.settled_migrants==party.Population && source.Population+colony.settled_migrants==2000 &&
            FlatHarvestResources.Of(map).CityStock(source.Id).Wood==0,
            "All traveling families reach the colony and the first house consumes its six logs once.");
        CheckProvinceOwners(world);
    }

    static void CheckHistoricalProvinceHoldings()
    {
        var old = PioneerFixture(timber: 0);
        var map = old.Map;
        old.Month = 472;
        var first = old.Cities[0];
        var second = EmpireBootstrap.FoundHouse(old, map.Index(19, 16)).Capital;
        int partial = map.Index(17, 16);
        WorldOps.ClaimTile(old, first, partial);
        byte[] bytes = EmpireSave.Encode(old, 7);
        int[] before = (int[])old.TileCity.Clone();
        PartitionPlain(map);
        var loaded = EmpireSave.Decode(bytes, map);
        loaded.Activate();
        Check(loaded.Month == 472 && before.SequenceEqual(loaded.TileCity) && EmpireSave.Encode(loaded, 7).SequenceEqual(bytes),
            "A dated historical save with competing seats loads and round-trips with its exact political boundary.");
        var city = loaded.Cities[first.Id];
        city.AddZone(loaded.CellAt(map.Index(18, 17)));
        Check(before.SequenceEqual(loaded.TileCity) && loaded.CityAt(second.Tile) == loaded.Cities[second.Id],
            "Neither contender may annex a free cell inside the disputed province or overwrite the other town.");
        city.AddZone(loaded.CellAt(map.Index(16, 16)));
        Check(map.NaturalProvinces.TilesOf(map.NaturalProvinces.ProvinceAt(partial)).All(t => loaded.CityAt(t) == city),
            "A sole historical holder may complete its partial province by subsequent shared-edge expansion.");
    }

    static void CheckProvinceBrushOwnership()
    {
        var world = PioneerFixture(timber: 0, prepareMap: PartitionPlain);
        var city = world.Cities[0];
        var map = world.Map;
        var stranger = EmpireBootstrap.FoundHouse(world, map.Index(44, 6)).Capital;
        var old = map.NaturalProvinces;
        int lost = map.Index(18, 17), added = map.Index(20, 16);
        city.GetOrCreate().OccupiedStatus[stranger.Realm.Key] = new List<int> { lost };
        var labels = Enumerable.Range(0, map.Count).Select(old.ProvinceAt).ToArray();
        labels[lost] = 0;
        labels[added] = old.ProvinceAt(city.Tile);
        map.Water[lost] = WaterKind.Lake;
        map.NaturalProvinces = NaturalProvinceMap.Restore(map, labels, old.NextId);
        int[] before = (int[])world.TileCity.Clone();
        WorldOps.ReconcileNaturalProvinceChanges(world, new[] { lost, added }, landMaskChanged: true);
        Check(world.CityAt(lost) == null && world.CityAt(added) == city && world.CityAt(city.Tile) == city &&
            city.GetTileZoneOccupier(world.CellAt(lost)) == null &&
            world.CityAt(stranger.Tile) == stranger && Enumerable.Range(0, map.Count).All(t =>
                t == lost || t == added || world.TileCity[t] == before[t]), "A local inundation and bank adjustment change only affected holdings.");
        CheckProvinceOwners(world);
    }

    static void CheckLandmassAfterProvinceEdit()
    {
        var map = new WorldData(128, 64, "ridge and inlet", TerrainPreset.Continents);
        Array.Fill(map.Water, WaterKind.DeepOcean);
        var labels = new int[map.Count];
        for (int y = 30; y <= 31; y++)
            for (int x = 20; x <= 26; x++)
            {
                int tile = map.Index(x, y);
                labels[tile] = 1;
                map.Water[tile] = WaterKind.Land;
                map.Elevation[tile] = 100;
            }
        var provinces = map.NaturalProvinces = NaturalProvinceMap.Restore(map, labels, 2);
        var world = new EmpireWorld(map, 63);
        int west = map.Index(20, 30), east = map.Index(26, 30);
        var island = world.IslandObject(west);
        int[] ridge = { map.Index(23, 30), map.Index(23, 31) };
        foreach (int tile in ridge) map.Elevation[tile] = 1500;
        provinces.UpdateLocal(map, ridge);
        Check(!provinces.LastLandMaskChanged && provinces.ProvinceAt(west) != provinces.ProvinceAt(east),
            "A new inland ridge splits the two natural provinces on the same island.");
        WorldOps.ReconcileNaturalProvinceChanges(world, provinces.LastChangedTiles, provinces.LastLandMaskChanged);
        Check(ReferenceEquals(island, world.IslandObject(east)),
            "A dry provincial boundary edit must keep the cached continental flood fill and island object.");
        foreach (int tile in ridge) map.Water[tile] = WaterKind.Lake;
        provinces.UpdateLocal(map, ridge);
        WorldOps.ReconcileNaturalProvinceChanges(world, provinces.LastChangedTiles, provinces.LastLandMaskChanged);
        Check(provinces.LastLandMaskChanged && world.LandmassOf(ridge[0]) == -1 &&
            world.LandmassOf(west) != world.LandmassOf(east),
            "A channel cut through the same ridge refreshes connectivity and separates the two islands.");
    }

    static void CheckPlannedCounty()
    {
        var world = PioneerFixture(timber: 0, prepareMap: PartitionPlain);
        var city = world.Cities[0];
        int seat = world.Map.Index(28, 16);
        var plot = new WildPlot { id = 6, seat = seat, zones = new List<int> { seat, seat + world.Width } };
        WildernessPlotSystem.Load(new List<WildPlot> { plot }, 7);
        var founded = WorldActions.BuildNewCity(city.Realm.Ruler, world.CellAt(seat));
        Check(founded != null && founded.Realm == city.Realm && world.CityAt(seat + world.Width) == founded,
            "An available county plot can still found its intended town while other cities cannot absorb it.");
        var held = world.CellAt(world.Map.Index(19, 16));
        int count = world.Cities.Count;
        CityPlacementSystem.Found(held, city.Realm, city, city, out _);
        Check(held.City == city && world.Cities.Count == count, "Manual town placement cannot cut land out of a city-seat province.");
    }

    static void CheckOccupiedProvinceEdits()
    {
        // Opening the northern pass joins two small basins in the natural
        // survey. The southern road remains usable throughout the work.
        var world=PioneerFixture(prepareMap:map=>
        {
            map.Elevation[map.Index(19,16)]=500;
            PartitionPlain(map);
        });
        var map=world.Map;
        var city=world.Cities[0];
        int pass=map.Index(19,16), plot=map.Index(21,16);
        Check(GodOps.ClaimTileByGod(world,city,plot,out _),"The southern road connects the granted holding.");
        var village=ProvinceSettlementSystem.FoundSubordinateInCapital(world,city,plot,out _,manual:true);
        Check(village!=null,"The other basin can house one village.");
        var flooded=map.Clone();
        flooded.Water[plot]=WaterKind.Lake;
        flooded.NaturalProvinces.UpdateLocal(flooded,new[]{plot});
        Check(!world.TryRebindTerrain(flooded,out var reason) && !string.IsNullOrWhiteSpace(reason) &&
            world.Map==map && world.CityAt(plot)==city && RuralSettlementSystem.At(21,16)==village,
            "A full terrain rebuild must not erase a civil dependency's seat.");
        var control=map.Clone();
        FlatLocalTerrainBrush.Apply(control,pass,0,FlatBrushMode.SetHeight,100);
        bool Separate(WorldData m)=>m.NaturalProvinces.ProvinceAt(city.Tile)!=m.NaturalProvinces.ProvinceAt(plot);
        Check(!Separate(control),"Without the seats, lowering a pass joins the two small basins.");
        var relief=map.NaturalProvinces;
        int far=map.Index(38,23), remote=relief.ProvinceAt(far);
        bool Occupied(int t)=>ProvinceSettlementSystem.OccupiedSite(world,t);
        var protectedTile=FlatLocalTerrainBrush.Apply(map,plot,0,FlatBrushMode.SetHeight,-80,preserveSettlement:Occupied);
        Check(!protectedTile.AnyChanged && map.Water[plot]==WaterKind.Land && map.Elevation[plot]==100,
            "A single-cell sea brush protects the village in the same way as the capital.");
        var edit=FlatLocalTerrainBrush.Apply(map,pass,0,FlatBrushMode.SetHeight,100,preserveSettlement:Occupied);
        WorldOps.ReconcileNaturalProvinceChanges(world,relief.LastChangedTiles,relief.LastLandMaskChanged);
        Check(edit.AnyChanged && map.Elevation[pass]==100 && Separate(map),
            "Opening a pass cannot put the village and its capital in a single natural province.");
        Check(relief.LastVisitedTiles<map.Count/4 && remote==relief.ProvinceAt(far) &&
            RuralSettlementSystem.CityOf(village)==city && ProvinceSettlementSystem.SlotsUsed(city)==1,
            "A local survey leaves unrelated holdings, residents and capacity untouched.");
        CheckProvinceOwners(world);
        Check(!world.TryRebindTerrain(control,out reason) && world.Map==map,
            "A rebuilt political map cannot combine the two seats either.");
    }

    static void CheckPoliticalTerrainRebuild()
    {
        var world = PioneerFixture(timber: 6, prepareMap: PartitionPlain);
        var original = world.Map;
        var city = world.Cities[0];
        var title = world.Titles.NewObject();
        city.SetTitle(title);
        var ruler = city.Realm.Ruler;
        world.Month = 1;
        PioneerSettlementSystem.Month(world);
        var party = world.Pioneers.Single();
        double residents = city.Population;
        int[] owned = (int[])world.TileCity.Clone();
        var bad = original.Clone();
        bad.Water[city.Tile] = WaterKind.Lake;
        Check(!world.TryRebindTerrain(bad, out string reason) && reason.Contains(city.Name) &&
            ReferenceEquals(world.Map, original) && owned.SequenceEqual(world.TileCity),
            "A global recalculation that submerges a living seat is rejected without changing the live game.");
        var rebuilt = original.Clone();
        int flooded = original.Index(18, 17);
        Check(world.LandmassOf(flooded) >= 0, "The old island lookup was populated before rebinding.");
        rebuilt.Water[flooded] = WaterKind.Lake;
        rebuilt.NaturalProvinces.UpdateLocal(rebuilt, new[] { flooded });
        Check(world.TryRebindTerrain(rebuilt, out reason) && reason == null && ReferenceEquals(world.Map, rebuilt) &&
            world.CityAt(flooded) == null && world.LandmassOf(flooded) == -1, "A successful rebuild clears inundated non-seat land and refreshes island lookups.");
        Check(world.CityAt(city.Tile) == city && city.GetTitle() == title && city.Realm.Ruler == ruler &&
            city.Population == residents && world.Pioneers.Single() == party && world.Month == 1,
            "The running dynasty, administrative title, people and expedition survive a global terrain rebuild.");
        var restored = EmpireSave.Decode(EmpireSave.Encode(world), rebuilt);
        Check(restored.Month == 1 && world.TileCity.SequenceEqual(restored.TileCity) && restored.Pioneers.Single().DestinationTile == party.DestinationTile,
            "The rebound world can be saved, including its current borders and traveler.");
        rebuilt.Water[city.Tile] = WaterKind.River;
        var historical = EmpireSave.Decode(EmpireSave.Encode(world, 7), rebuilt);
        Check(historical.TryRebindTerrain(rebuilt.Clone(), out _), "An existing saved city on a river retains its legally held seat on the same river.");
    }

    static void CheckRiverProvinceCityGrowth()
    {
        var map = new WorldData(128, 64, "river-bank-city-growth", TerrainPreset.Continents);
        Array.Fill(map.Water, WaterKind.DeepOcean);
        Array.Fill(map.Elevation, (short)-200);
        for (int y = 16; y < 48; y++)
            for (int x = 40; x < 84; x++)
            {
                int t = map.Index(x, y);
                map.Water[t] = x == 62 ? WaterKind.River : WaterKind.Land;
                map.Elevation[t] = 120;
                map.Fertility[t] = 0.72f;
                map.Runoff[t] = x == 62 ? 1200f : 0f;
            }
        map.NaturalProvinces = NaturalProvinceMap.Build(map, default);
        for (int y = 16; y < 48; y++)
            Check(map.NaturalProvinces.ProvinceAt(map.Index(61, y)) != map.NaturalProvinces.ProvinceAt(map.Index(63, y)),
                "River banks must belong to separate provinces before city founding.");

        var world = new EmpireWorld(map, 41);
        world.Activate();
        int seatTile = map.Index(58, 32);
        var realm = EmpireBootstrap.FoundHouse(world, seatTile);
        var city = realm.Capital;
        int startProvinces = city.Tiles.Select(map.NaturalProvinces.ProvinceAt).Distinct().Count();
        Check(startProvinces == 1, "Newly founded city starts owning exactly one whole river-side province.");
        Check(city.Tiles.All(t => t % map.Width <= 62), "West-bank founding province never crosses the river onto the east bank.");

        // At 2,800 people the fourth holding is affordable. Confirm that
        // crossing this threshold does not jump over any frontier.
        city.Population = 2800;
        // Grow step-by-step via province expansion and verify each step annexes one complete province.
        for (int step = 0; step < 3; step++)
        {
            var beforeSet = new HashSet<int>(city.Tiles.Select(map.NaturalProvinces.ProvinceAt));
            int beforeTiles = city.Tiles.Count;
            CityExpansionPatch.GrowVirtualCityByProvince(city);
            var afterSet = new HashSet<int>(city.Tiles.Select(map.NaturalProvinces.ProvinceAt));
            Check(afterSet.Count == beforeSet.Count + 1 && city.Tiles.Count > beforeTiles,
                "City expansion step " + (step + 1) + " annexes exactly one whole additional province.");
            CheckProvinceOwners(world);
        }
        // First growth steps should expand along the same (west) bank before crossing the river.
        int westBankTiles = city.Tiles.Count(t => t % map.Width < 62);
        int eastBankTiles = city.Tiles.Count(t => t % map.Width > 62);
        Check(westBankTiles > eastBankTiles, "City expansion fills its own riverbank provinces before crossing the river.");
    }
}
