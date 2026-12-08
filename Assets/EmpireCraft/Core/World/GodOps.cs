using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // The god's hand on the map: what the powers call to found a realm or to grow a city. Each call checks first and
    // either does the whole thing or nothing; a refusal comes back as a locale key (the panel shows LM.Get(reason)):
    //   god_fail_tile          no such tile
    //   god_fail_water         water, or a river tile (a realm is founded on dry land)
    //   god_fail_uninhabitable ice cap or high peaks: nobody can live there
    //   god_fail_barren        too high or too poor to found on (the opening's rule for a city site, EmpireBootstrap.SiteScore)
    //   god_fail_owned         the tile already belongs to a city
    //   god_fail_plot          inside a county plot that already has its county town (WildernessPlotSystem)
    //   god_fail_no_city       no such living city
    //   god_fail_not_adjacent  the tile does not touch the city's territory
    //   god_fail_wild          wilderness: no city takes wilderness (plateau grassland excepted, WildernessSystem)
    //   god_fail_plateau_edge  over the rim of a plateau from the city's seat (PlateauSides)
    //   god_fail_river         across a great river from the city (CityExpansionPatch.AcrossRiver)
    //   god_fail_mountain      deeper into the mountains: a city takes one ring of mountain from its plain, not the range
    //   god_fail_ridge         over a ridge with no pass (TerrainSystem.Crossable)
    //   god_fail_unreachable   not on the same island as the city's seat
    // The god founds where it pleases: no spacing from other cities, wilderness taken (the seat leaves it, as the mod's
    // hand-built city does). Growing a city keeps the mod's expansion rules but not its limit on tiles per city (the god's
    // own border brush is not held to that limit either). With the ported systems off only the skeleton's rules apply.
    public static class GodOps
    {
        const uint Stream = 0x474F4453u;   // "GODS"

        // Why a realm cannot be founded at this tile, or null when it can.
        public static string CanFoundRealm(EmpireWorld w, int tile)
        {
            if (w == null || tile < 0 || tile >= w.TileCity.Length) return "god_fail_tile";
            if (w.Map.Water[tile] != Orbis.Flat.WaterKind.Land) return "god_fail_water";
            if (!w.Map.Habitable(tile)) return "god_fail_uninhabitable";
            if (w.TileCity[tile] >= 0) return "god_fail_owned";
            if (EmpireBootstrap.SiteScore(w, tile) < 0) return "god_fail_barren";
            if (Ported(w) && WildernessPlotSystem.Taken(w.CellAt(tile))) return "god_fail_plot";
            return WorldOps.ProvinceObstacle(w, tile, null);
        }

        // Founds a realm at a free tile as the opening founds one: a ruling family (ruler, wife, children), its capital with
        // two rings of hinterland, the people of the place with that people's names, culture, regime and institutions,
        // and the opening's population. Returns the realm, or null with the reason.
        public static Realm FoundRealmByGod(EmpireWorld w, int tile, out string reason)
        {
            reason = CanFoundRealm(w, tile);
            if (reason != null) return null;
            string people = CultureGeography.FamilyForSite(w, tile);
            string capital = FreePlaceName(w, tile, people);
            Realm realm = EmpireBootstrap.FoundHouse(w, tile, people, capital);
            City city = realm.Capital;
            bool ported = Ported(w);
            if (ported)
            {
                WildernessSystem.OnZoneTaken(w.CellAt(tile));
                // A county plot without its town yet takes this city as its town, named as the plot was planned.
                WildernessPlotSystem.OnCityBuilt(city);
            }
            // Two rings of hinterland, as at the opening, by the rules a city grows by.
            for (int ring = 0; w.Map.NaturalProvinces == null && ring < 2; ring++)
            {
                var claims = new List<int>();
                foreach (int t in city.Tiles.ToArray())
                    for (int d = 0; d < 4; d++)
                    {
                        int n = w.Map.Neighbor(t, d);
                        if (n >= 0 && !claims.Contains(n) && CanClaimTile(w, city, n) == null) claims.Add(n);
                    }
                foreach (int n in claims) if (CanClaimTile(w, city, n) == null) Claim(w, city, n, ported);
            }
            if (people != null) CultureGeography.Apply(w, realm, people);
            if (ported) WildernessPlotSystem.OnFounded(city);
            double fertility = 0; foreach (int t in city.Tiles) fertility += w.Map.Fertility[t];
            if (w.Map.NaturalProvinces != null) fertility *= Math.Min(13, city.Tiles.Count) / (double)city.Tiles.Count;
            city.Population = Math.Round(600 + fertility * 900 * (.7 + .6 * w.Chance(Stream, city.Id, 7)));
            return realm;
        }

        // Why this city cannot take this tile, or null when it can.
        public static string CanClaimTile(EmpireWorld w, City city, int tile)
        {
            if (w == null || city == null || !city.Alive || city.Id >= w.Cities.Count || w.Cities[city.Id] != city) return "god_fail_no_city";
            if (tile < 0 || tile >= w.TileCity.Length) return "god_fail_tile";
            if (!w.Claimable(tile)) return "god_fail_water";
            if (w.TileCity[tile] >= 0) return "god_fail_owned";
            string entry = WorldOps.ClaimEntryObstacle(w, city, tile, Ported(w) ? CheckEntry : null);
            return entry ?? WorldOps.ProvinceObstacle(w, tile, city);

            string CheckEntry(int gate) => PortedClaimObstacle(city, w.CellAt(gate));
        }

        static string PortedClaimObstacle(City city, Cell zone)
        {
            if (WildernessSystem.IsWild(zone) && !WildernessSystem.SettlesPlateau(city, zone)) return "god_fail_wild";
            if (PlateauSides.Differ(city, zone)) return "god_fail_plateau_edge";
            if (!WildernessPlotSystem.MayTake(city, zone)) return "god_fail_plot";
            if (CityExpansionPatch.AcrossRiver(city, zone)) return "god_fail_river";
            if (!CityExpansionPatch.Bordering(city, zone)) return DeeperIntoMountains(city, zone) ? "god_fail_mountain" : "god_fail_ridge";
            if (!CityExpansionPatch.Reachable(zone, city)) return "god_fail_unreachable";
            return null;
        }

        // Gives a free tile next to a city's territory to the city, by the mod's expansion rules. False with the reason.
        public static bool ClaimTileByGod(EmpireWorld w, City city, int tile, out string reason)
        {
            reason = CanClaimTile(w, city, tile);
            if (reason != null) return false;
            Claim(w, city, tile, Ported(w));
            return true;
        }

        // The tiles this city can take now (for the panel to mark them).
        public static List<int> ClaimableTiles(EmpireWorld w, City city)
        {
            var found = new List<int>();
            if (CanClaimTile(w, city, city?.Tile ?? -1) == "god_fail_no_city") return found;
            var seen = new HashSet<int>();
            var provinces = w.Map.NaturalProvinces;
            foreach (int t in city.Tiles)
                for (int d = 0; d < 4; d++)
                {
                    int n = w.Map.Neighbor(t, d);
                    if (n < 0 || w.TileCity[n] >= 0 || !seen.Add(provinces?.ProvinceAt(n) ?? n) ||
                        CanClaimTile(w, city, n) != null) continue;
                    if (provinces == null) found.Add(n);
                    else foreach (int member in provinces.TilesOf(provinces.ProvinceAt(n)))
                        if (w.TileCity[member] < 0) found.Add(member);
                }
            found.Sort();
            return found;
        }

        static void Claim(EmpireWorld w, City city, int tile, bool ported)
        {
            WorldOps.ClaimTile(w, city, tile);
            if (ported) WildernessSystem.OnZoneTaken(w.CellAt(tile));
        }

        // The mod's systems decide only for the world they run on.
        static bool Ported(EmpireWorld w) => PortedSystems.Enabled && w == EmpireWorld.Current;

        // Every tile of the city that touches this mountain tile is mountain too (the seat aside): the range's inside.
        static bool DeeperIntoMountains(City city, Cell zone)
        {
            if (!TerrainSystem.Mountainous(zone)) return false;
            Cell seat = city.SeatCell()?.Zone;
            foreach (Cell own in zone.Neighbours)
                if (own?.City == city && (own == seat || !TerrainSystem.Mountainous(own))) return false;
            return true;
        }

        // A name for a city at this site from its people's word lists that no living city has yet (a few tries).
        static string FreePlaceName(EmpireWorld w, int tile, string people)
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            foreach (City city in w.Cities) if (city.Alive && city.Name != null) taken.Add(city.Name);
            string name = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                name = Names.Place(w, tile + w.Month + attempt * 7919, people);
                if (!taken.Contains(name)) return name;
            }
            return name;
        }
    }
}
