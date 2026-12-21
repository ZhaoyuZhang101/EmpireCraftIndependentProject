using System;
using System.Collections.Generic;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    // A real opening already has regime templates but appoints its first officers in month one.
    // Saving must preserve the families and the identifiers the first census will allocate.
    public static void OpeningReload()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load();
        const string seed = "ORBIS-2D-2026";
        var map = FlatGenerator.Generate(512, 256, seed, TerrainPreset.Continents, default);

        EmpireWorld Open()
        {
            WorldLaws.Reset();
            PortedSystems.Reset();
            PortedSystems.Enabled = true;
            return EmpireRunner.Open(map.Clone(), FMath.Seed(seed));
        }

        string[] Census(EmpireWorld w)
        {
            var rows = new List<string> { $"month {w.Month} next {w.NextRecordId}" };
            foreach (var k in w.LiveRealms)
            {
                var state = k.GetOrCreate(true);
                var regime = state.regime;
                rows.Add($"realm {k.Id} {k.Ruler?.Id} {state.office_id} {regime.CentreMind._id} " +
                    string.Join(",", regime.Factions.Concat(regime.PlayerFactions).Select(f => f._id)));
            }
            foreach (var c in w.Cities)
                rows.Add($"city {c.Id} {c.Realm?.Id} {c.Population:R} {c.GetOfficeID()}");
            foreach (var p in w.People)
            {
                var state = p.GetOrCreate(true);
                var life = w.Lives.For(p);
                rows.Add($"person {p.Id} {p.Name} {p.BirthMonth} {p.DeathMonth} {p.City?.Id} {p.Clan?.Id} " +
                    $"{p.Father?.Id} {p.Mother?.Id} {p.Spouse?.Id} {state?.personal_identity} {state?.OfficeId} " +
                    $"{state?.is_on_office} {life?.Roles} " + string.Join(",", p.Children.Select(c => c.Id)));
            }
            foreach (var entry in SpecificClanManager._globalPersonLookup.OrderBy(e => e.Key))
            {
                var p = entry.Value;
                rows.Add($"page {entry.Key} {p.actor_id} {p.specific_clan_id} {p.father} {p.mother} {p.is_virtual} {p.is_alive}");
            }
            foreach (var entry in OfficeManager.Offices.OrderBy(e => e.Key))
                rows.Add($"office {entry.Key} {entry.Value.actor_id} {entry.Value.regimeType} {entry.Value.is_local}");
            return rows.ToArray();
        }

        void Match(EmpireWorld w, string[] expected)
        {
            var actual = Census(w);
            Check(actual.Length == expected.Length, $"month {w.Month} census size {actual.Length} vs {expected.Length}");
            for (int i = 0; i < actual.Length; i++)
                Check(actual[i] == expected[i], $"month {w.Month} expected {expected[i]}, got {actual[i]}");
            Check(PortedSystems.TotalFaults == 0 && EmpireInvariants.Check(w).Count == 0, $"opening world month {w.Month}");
        }

        var direct = Open();
        Check(direct.LiveRealms.Count > 0 && OfficeManager.Offices.Count == 0, "start before the first appointments");
        var opening = Census(direct);
        EmpireSimulation.Month(direct);
        Check(OfficeManager.Offices.Count > 0 && SpecificClanManager._globalPersonLookup.Count > 0 &&
            direct.People.Any(p => p.Father != null && p.Mother != null), "exercise real offices, genealogy and children");
        Check(PortedSystems.TotalFaults == 0 && EmpireInvariants.Check(direct).Count == 0, "continuous first month");
        var firstMonth = Census(direct);

        var source = Open();
        Match(source, opening);
        var bytes = EmpireSave.Encode(source);
        Match(source, opening);
        var loaded = EmpireSave.Decode(bytes, source.Map.Clone());
        Check(EmpireSave.Encode(loaded).SequenceEqual(bytes), "inactive opening save must round trip");
        loaded.Activate();
        Check(OfficeManager.Offices.Count == 0, "loading advanced the first appointments");
        Match(loaded, opening);
        EmpireSimulation.Month(loaded);
        Match(loaded, firstMonth);
        Console.WriteLine($"PASS opening reload ({loaded.People.Count} people, {OfficeManager.Offices.Count} offices, {checks} checks)");
        EmpireWorld.Current = null;
    }

    public static void OpeningSettlements()
    {
        OpeningRiverValleys();
        var failures = new List<string>();
        foreach (var (preset, seed) in new[] {
            (TerrainPreset.Continents, "ORBIS-2D-2026"),
            (TerrainPreset.GreatContinent, "EMPIRE-SKELETON"),
            (TerrainPreset.Archipelago, "OPENING-ISLANDS"),
            (TerrainPreset.InlandSea, "OPENING-INLAND") })
        {
            var map = FlatGenerator.Generate(256, 128, seed, preset, default);
            var world = EmpireRunner.Open(map, FMath.Seed(seed));
            CheckOpeningClearance(world);
            int farms = RuralSettlementSystem.Save().Count;
            int occupied = world.Cities.Count(c => ProvinceSettlementSystem.SlotsUsed(c) > 0);
            foreach (var c in world.Cities.Where(c=>ProvinceSettlementSystem.SlotsUsed(c)==0))
            {
                int front=c.Tiles.SelectMany(t=>Enumerable.Range(0,4).Select(d=>map.Neighbor(t,d)))
                    .Where(t=>t>=0&&WorldOps.CanClaim(world,c,t)).Select(map.NaturalProvinces.ProvinceAt).Distinct().Count();
                Console.WriteLine($"Isolated {c.Name}#{c.Id} at {c.Tile%map.Width},{c.Tile/map.Width} population={c.Population} holdings={CityExpansionPatch.ProvinceCount(c)}/{CityExpansionPatch.ProvinceTarget(c)} cells={c.Tiles.Count} frontiers={front}");
                Check(!ProvinceSettlementSystem.TryFrontierPlot(world,c,out _,new SettlementSpacing.OpeningSurvey(world)),
                    "Free land with a viable plot and a walk home should carry an opening farm.");
            }
            string result = $"{preset}/{seed}: {world.Realms.Count} realms, {world.Cities.Count} capitals, " +
                $"{farms} dependencies dispersed around {occupied} capitals";
            Console.WriteLine(result);
            if (world.Cities.Count != world.Realms.Count || world.Realms.Count < 10 ||
                world.Realms.Any(r => r.Cities.Count != 1 || r.Cities[0] != r.Capital) ||
                occupied != world.Realms.Count || EmpireInvariants.Check(world).Count != 0)
                failures.Add(result);
        }
        Check(failures.Count == 0, "Random opening settlement placement failed: " + string.Join(" | ", failures));
    }

    // Deliberately independent of the placement search. Survey all pairs
    // across the date line, including unrelated villages on the far bank.
    static void CheckOpeningClearance(EmpireWorld world)
    {
        var map = world.Map;
        var plots = new List<(int id, SettlementGround.Footing foot, double radius)>();
        double palisade = Math.Sqrt(CityGrowth.TargetArea(0, 600) / Math.PI);
        void VerifySeat(int tile, SettlementGround.Footing foot, City city)
        {
            double x = (.5 + foot.Longitude / (Math.PI*2))*map.Width;
            double y = (.5 + foot.Latitude / Math.PI)*map.Height;
            int at = map.Index((int)Math.Floor(x),(int)Math.Floor(y));
            Check(at == tile && map.NaturalProvinces.ProvinceAt(at) > 0 && world.CityAt(at) == city &&
                world.RealmAt(at) == city.Realm && SettlementGround.DryWorkPoint(map,at,x,y),
                $"The actual surveyed centre of {tile} must lie on its own dry provincial land.");
        }
        foreach (var city in world.Cities)
        {
            Check(SettlementGround.TryFooting(map, city.Tile, false, out var seat), "An opening city needs a surveyed seat.");
            VerifySeat(city.Tile, seat, city);
            plots.Add((city.Id, seat, palisade));
        }
        int towns = plots.Count;
        foreach (var rural in RuralSettlementSystem.Save())
        {
            int tile = map.Index(rural.x, rural.y);
            Check(world.CityAt(tile) != null && SettlementGround.RoadTile(map, tile),
                $"Village {rural.id} needs an inhabited, walkable province.");
            Check(SettlementGround.TryFooting(map, tile, true, out var farm), "A village needs a dry plot.");
            var owner = RuralSettlementSystem.CityOf(rural);
            VerifySeat(tile, farm, owner);
            Check(OpeningWalk(world,owner,18).Contains(tile),
                $"Village {rural.id} needs a real walk home on its own realm's land.");
            plots.Add((-rural.id, farm, CityLayout.VillageHouseReach((int)ProvinceSettlementSystem.StageOf(rural)) + 7));
        }
        int villages = plots.Count - towns;
        var units = map.NaturalProvinces;
        var heads = new HashSet<int>(world.Cities.Select(c => units.ProvinceAt(c.Tile)));
        Check(heads.Count==towns && villages > 0, "Each opening capital has a unique province and there is a rural economy.");
        var seated = new HashSet<int>(heads);
        foreach (var village in RuralSettlementSystem.Save())
            Check(seated.Add(ProvinceSettlementSystem.ProvinceIdOf(world,village)), "A rural plot never duplicates a provincial seat.");
        foreach (var city in world.Cities)
        {
            Check(ProvinceSettlementSystem.SlotsUsed(city) <= 3, "Never start above three hamlets.");
            int own = units.ProvinceAt(city.Tile);
            foreach(int tile in units.TilesOf(own))
            for(int d=0;d<4;d++)
            {
                int neighbor = map.Neighbor(tile,d);
                if(neighbor >= 0 && units.ProvinceAt(neighbor) != own)
                    Check(!heads.Contains(units.ProvinceAt(neighbor)), "Capital provinces need a buffer along every shared edge.");
            }
            foreach(var other in world.Cities)
                if (other.Id<city.Id)
                    Check(world.Distance(city.Tile,other.Tile)>=Math.Clamp(map.Width/56f,8.5f,13f),"Capital centres cannot touch on small maps.");
        }
        double least = double.MaxValue, between = double.MaxValue;
        for (int i = 0; i < plots.Count; i++)
        for (int j = 0; j < i; j++)
        {
            var a = plots[i]; var b = plots[j];
            var fa = a.foot; var fb = b.foot;
            double dot = Math.Cos(fa.Latitude) * Math.Cos(fb.Latitude) * Math.Cos(fa.Longitude - fb.Longitude)
                + Math.Sin(fa.Latitude) * Math.Sin(fb.Latitude);
            double free = (Math.Acos(Math.Clamp(dot, -1, 1)) - fa.Scale * a.radius - fb.Scale * b.radius)
                / Math.Min(fa.Scale, fb.Scale);
            // Two independent compounds need enough unbuilt land for at
            // least one early town diameter between them, even on a parallel.
            double minimum = i < towns ? 2 * palisade : 24;
            if (i < towns && free < minimum - .001)
            {
                int u = world.Cities[a.id].Tile, v = world.Cities[b.id].Tile;
                int dx = (v % map.Width - u % map.Width + 3 * map.Width / 2) % map.Width - map.Width / 2;
                int dy = v / map.Width - u / map.Width;
                int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
                bool barrier = Enumerable.Range(1, Math.Max(0, steps - 1))
                    .Select(n => map.Index(u%map.Width + (int)Math.Round((double)n*dx/steps),
                        u/map.Width + (int)Math.Round((double)n*dy/steps)))
                    .Any(k => map.Water[k]==WaterKind.River && map.Buildings[k]!=Structure.Bridge);
                int Water(int tile) => Enumerable.Range(-2,5).Sum(row=>Enumerable.Range(-2,5)
                    .Select(column=>map.Index(tile%map.Width+column,tile/map.Width+row))
                    .Count(k=>k>=0 && map.Water[k]!=WaterKind.Land));
                if (barrier) minimum = 95;
                else if (Water(u)>=6 && Water(v)>=6) minimum -= .5 / SettlementGround.MetreInTiles;
            }
            Check(free >= minimum - .001,
                $"{map.Preset}: seats {a.id} and {b.id} have {free:F2} m between their plots, expected {minimum} m.");
            if (i >= towns) least = Math.Min(free, least);
            else between = Math.Min(free, between);
        }
        Console.WriteLine($"{map.Preset}: {towns} towns and {villages} villages, town clearance {between:F1} m, narrowest farm clearance {least:F1} m.");
    }

    static void OpeningRiverValleys()
    {
        var map = new WorldData(64, 32, "OPENING-RIVER-BANKS", TerrainPreset.Continents);
        Array.Fill(map.Water, WaterKind.DeepOcean);
        Array.Fill(map.Elevation, (short)120);
        Array.Fill(map.Climates, Koppen.Cfb);
        Array.Fill(map.Fertility, .7f);
        // Neither a water world nor a single fertile rock has room for a town.
        var sea = new EmpireWorld(map, 37);
        EmpireBootstrap.Seed(sea, 30, 6);
        Check(sea.Cities.Count == 0 && sea.Realms.Count == 0, "A water world has no opening house or city.");
        map.Water[map.Index(13, 15)] = WaterKind.Land;
        var rock = new EmpireWorld(map, 37);
        EmpireBootstrap.Seed(rock, 30, 6);
        Check(rock.Cities.Count == 0 && rock.Realms.Count == 0, "A fertile tile without viable hinterland stays unsettled.");

        for (int y = 12; y <= 17; y++)
        for (int x = 10; x <= 24; x++)
            map.Water[map.Index(x, y)] = x == 17 ? WaterKind.River : WaterKind.Land;
        var world = new EmpireWorld(map, 37);
        EmpireBootstrap.Seed(world, 12, 1);
        Console.WriteLine("Valley sites: " + string.Join(", ", world.Cities.Select(c=>$"{c.Tile%map.Width}/{c.Tile/map.Width}")));
        Check(world.Cities.Count >= 4 && world.Cities.Count < 12 && world.Realms.Count == 2,
            "Two small unbridged valleys found separate houses and stop when the viable land runs out: " +
            world.Cities.Count + " cities in " + world.Realms.Count + " realms.");
        foreach (var realm in world.Realms)
        {
            bool west = realm.Capital.Tile % map.Width < 17;
            var reached = OpeningWalk(world, realm.Capital);
            Check(realm.Cities.All(city => (city.Tile % map.Width < 17) == west && reached.Contains(city.Tile)),
                "Each valley's towns must share walkable home territory on their own river bank.");
        }
    }

    // Independently follow only walkable shared edges with land owned by this realm on both sides.
    static HashSet<int> OpeningWalk(EmpireWorld world, City start, int limit = int.MaxValue)
    {
        var map = world.Map;
        var reached = new HashSet<int>();
        if (!map.Habitable(start.Tile) || !SettlementGround.RoadTile(map, start.Tile)) return reached;
        var frontier = new Queue<(int tile, int steps)>();
        reached.Add(start.Tile);
        frontier.Enqueue((start.Tile, 0));
        while (frontier.Count > 0)
        {
            var (tile, steps) = frontier.Dequeue();
            if (steps >= limit) continue;
            for (int dir = 0; dir < 4; dir++)
            {
                int next = map.Neighbor(tile, dir);
                if (next < 0 || reached.Contains(next) || world.RealmAt(next) != start.Realm || !map.Habitable(next) ||
                    !SettlementGround.RoadTile(map, next) || !SettlementGround.RoadEdge(map, tile, next)) continue;
                reached.Add(next);
                frontier.Enqueue((next, steps + 1));
            }
        }
        return reached;
    }
}
