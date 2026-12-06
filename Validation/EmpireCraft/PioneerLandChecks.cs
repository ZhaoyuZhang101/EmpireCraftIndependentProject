using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

internal static class PioneerLandChecks
{
    internal static void Run()
    {
        CheckRouteAcrossSeam();
        CheckCornerAndRange();
        CheckSettlementRoom();
        Console.WriteLine("Pioneer land checks passed (bridges, borders, wrap, range, hinterland and reservations).");
    }

    static void Require(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    static EmpireWorld NewWorld(int x, int y, out City source)
    {
        var map = new WorldData(64, 32, "PIONEER-LAND", TerrainPreset.Continents);
        Array.Fill(map.Water, WaterKind.DeepOcean);
        Array.Fill(map.Elevation, (short)120);
        Array.Fill(map.Climates, Koppen.Cfb);
        Array.Fill(map.Fertility, .7f);
        var world = new EmpireWorld(map, 421);
        world.Activate();
        source = FoundRealm(world, x, y).Capital;
        return world;
    }

    static Realm FoundRealm(EmpireWorld world, int x, int y)
    {
        int tile = world.Map.Index(x, y);
        world.Map.Water[tile] = WaterKind.Land;
        var ruler = WorldOps.Birth(world, "Ruler", Sex.Female, WorldOps.NewClan(world, "Family"), null, ageYears: 28);
        return WorldOps.FoundRealmAt(world, "Realm", 0x552211, tile, "Source", ruler);
    }

    static void Dry(WorldData map, int x1, int y1, int x2, int y2)
    {
        for (int y = y1; y <= y2; y++)
        for (int x = x1; x <= x2; x++) map.Water[map.Index(x, y)] = WaterKind.Land;
    }

    static void CheckRouteAcrossSeam()
    {
        var w = NewWorld(2, 16, out var source);
        var m = w.Map;
        Dry(m, -11, 16, 2, 16);
        Dry(m, -13, 14, -9, 18);
        int gate = m.Index(0, 16), target = m.Index(-11, 16);
        int realm = source.Realm.Id;
        WorldOps.ClaimTile(w, source, m.Index(1, 16));
        m.Water[gate] = WaterKind.River;
        Require(PioneerLand.ValidDestination(w, target, source.Id), "The meadow across the river has room for a town.");
        Require(!PioneerLand.TryPlan(w, source, out var route) && route.Length == 0,
            "An unbridged river must isolate the otherwise valid meadow.");
        m.Buildings[gate] = Structure.Bridge;
        m.Water[gate] = WaterKind.Lake;
        Require(!PioneerLand.CanTraverse(w, gate, realm), "A river bridge cannot span open lake water.");
        m.Water[gate] = WaterKind.River;
        Require(PioneerLand.TryPlan(w, source, out route) && route[0] == source.Tile && route.Contains(gate),
            "Pioneers should walk through their own land and use the river bridge.");
        Require(PioneerLand.ValidDestination(w, route[^1], source.Id) && route.Contains(m.Index(-1, 16)),
            "The reconstructed route should wrap from longitude zero into the meadow.");
        for (int i = 1; i < route.Length; i++)
            Require(Enumerable.Range(0, 4).Any(d => m.Neighbor(route[i - 1], d) == route[i]) &&
                PioneerLand.CanTraverse(w, route[i], realm) && SettlementGround.RoadEdge(m, route[i - 1], route[i]),
                "Each itinerary step must be a passable cardinal edge.");
        Require(PioneerLand.TryPlan(w, source, out var again) && route.SequenceEqual(again),
            "Repeated surveys on identical geography should choose the identical route.");

        var foreign = FoundRealm(w, -2, 17).Capital;
        int crossing = m.Index(-2, 16);
        WorldOps.ClaimTile(w, foreign, crossing);
        Require(PioneerLand.ValidDestination(w, target, source.Id) && !PioneerLand.CanTraverse(w, crossing, realm) &&
            !PioneerLand.TryPlan(w, source, out _), "A foreign claim on the only bridge approach blocks the crossing.");
        WorldOps.ReleaseTile(w, foreign, crossing);
        RuralSettlementSystem.Add(-2 + m.Width, 16, false, 0, false);
        Require(!PioneerLand.CanTraverse(w, crossing, realm) && !PioneerLand.TryPlan(w, source, out _),
            "An unclaimed village still protects its occupied tile on the approach.");
    }

    static void CheckCornerAndRange()
    {
        var w = NewWorld(8, 12, out var source);
        var m = w.Map;
        Dry(m, 9, 13, 15, 13);
        Dry(m, 15, 11, 19, 15);
        Require(PioneerLand.ValidDestination(w, m.Index(17, 13), source.Id) && !PioneerLand.TryPlan(w, source, out _),
            "Two water cells that meet at a corner cannot form a walking route into an open meadow.");
        Dry(m, 8, 13, 8, 13);
        Require(PioneerLand.TryPlan(w, source, out var detour) && detour[1] == m.Index(8, 13) &&
            detour.Contains(m.Index(9, 13)), "The route turns along the true side connection.");

        w = NewWorld(4, 0, out source);
        m = w.Map;
        Dry(m, 34, 0, 38, 4);
        Require(PioneerLand.ValidDestination(w, m.Index(36, 2), source.Id) && !PioneerLand.TryPlan(w, source, out _),
            "An isolated settlement on the polar row cannot step directly to the opposite meridian.");

        w = NewWorld(3, 16, out source);
        m = w.Map;
        Dry(m, 3, 16, 27, 16);
        Dry(m, 27, 13, 31, 19);
        Require(PioneerLand.ValidDestination(w, m.Index(29, 16), source.Id) && !PioneerLand.TryPlan(w, source, out _),
            "A distant valley at the end of a long narrow trail is outside an early local expedition's range.");
    }

    static void CheckSettlementRoom()
    {
        var w = NewWorld(2, 16, out var source);
        var m = w.Map;
        int site = m.Index(21, 16);
        Dry(m, 18, 16, 24, 16);
        Dry(m, 18, 18, 24, 18);
        Require(!PioneerLand.ValidDestination(w, site, source.Id),
            "A thin strip plus disconnected farmland across water cannot support a new town.");
        Dry(m, -7, 12, 35, 21);
        Require(PioneerLand.ValidDestination(w, site, source.Id), "A contiguous free hinterland supports settlement.");
        Array.Fill(m.Fertility, .01f);
        m.Fertility[site] = .7f;
        Require(!PioneerLand.ValidDestination(w, site, source.Id), "A lone fertile seat surrounded by barren land cannot sustain a new town.");
        Array.Fill(m.Fertility, .7f);
        Require(!PioneerLand.ValidDestination(w, m.Index(3, 16), source.Id),
            "Ignoring the source's reservation must still keep its existing town spaced apart.");
        Require(!PioneerLand.ValidDestination(w, m.Index(63, 16), source.Id), "Town spacing wraps across the date line.");
        m.Buildings[site] = Structure.Settlement;
        Require(!PioneerLand.ValidDestination(w, site, source.Id), "An existing map settlement occupies its site.");
        m.Buildings[site] = Structure.None;
        m.Fertility[site] = .01f;
        Require(!PioneerLand.ValidDestination(w, site, source.Id), "A barren seat fails the ordinary city-site score.");
        m.Fertility[site] = .7f;
        m.Climates[site] = Koppen.EF;
        Require(!PioneerLand.ValidDestination(w, site, source.Id), "A permanent ice-cap tile cannot host the new town.");
        m.Climates[site] = Koppen.Cfb;
        var neighbor = WorldOps.FoundCity(w, m.Index(33, 17), source.Realm, "Neighbor");
        int reserved = m.Index(22, 16);
        var party = new PioneerExpedition { SourceCityId = neighbor.Id, RealmId = neighbor.Realm.Id,
            Population = 60, TravelMonths = 4,
            Route = Enumerable.Range(0, 12).Select(step => m.Index(33 - step, 17)).Append(reserved).ToArray() };
        party.Families.Add(new PopGroup { size = 60, social_class = SocialClass.Peasant });
        w.AddPioneer(party);
        Require(!PioneerLand.ValidDestination(w, reserved, source.Id) && !PioneerLand.ValidDestination(w, site, source.Id),
            "A different expedition reserves its actual site and space for the new town.");
        Require(PioneerLand.ValidDestination(w, reserved, neighbor.Id), "An arriving expedition recognizes its own reservation.");
        w.RemovePioneer(0);
        var state = source.Realm.GetOrCreate().settlement = new StateSettlementData();
        state.project = new StateSettlementProject { zone = reserved };
        Require(!PioneerLand.ValidDestination(w, reserved, source.Id), "A selected administrative town site has priority.");
        state.project.spontaneous = true;
        Require(!PioneerLand.ValidDestination(w, site, source.Id), "Early pioneers leave space for a spontaneous town already on its way.");
        state.project = null;
        RuralSettlementSystem.Add(22, 16, false, 0, false);
        Require(!PioneerLand.ValidDestination(w, site, source.Id) && !PioneerLand.ValidDestination(w, reserved, source.Id),
            "A rural village and its immediate surroundings remain protected even outside city claims.");
    }
}
