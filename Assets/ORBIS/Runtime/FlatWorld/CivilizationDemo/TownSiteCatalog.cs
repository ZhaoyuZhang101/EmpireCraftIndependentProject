using System;
using System.Collections.Generic;
using System.Diagnostics;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed class TownSite
    {
        public readonly int Key, Tile;
        public readonly string Name, Realm;
        public readonly string Family, ArchitectureFamily;
        internal readonly City City;
        internal readonly DistrictFootprint District;
        internal readonly RuralSettlement Rural;
        // Only the calendar reads the catalogue. A paid survey keeps a
        // separate immutable copy of the ordered bearings for later replay.
        internal IReadOnlyList<TownSite> Markets;
        internal SurveyRoads Avenues;
        // Villages track real background residents + settled urban-to-suburb migrants.
        internal int Population => Village
            ? OverlandEconomyDirector.GetSuburbanPopulation(City?.World, Rural, City)
            : Math.Max(0, City?.PopulationCount() ?? 0);
        public readonly bool Village;
        internal int RuralStage => Rural != null ? (int)ProvinceSettlementSystem.StageOf(Rural) : -1;
        internal readonly bool PromotedSeat;
        internal string RoleLabel => Rural != null ? ProvinceSettlementSystem.StageName(Rural) :
            City?.PioneerMotherRealmId >= 0 ? "开拓地" : City != null && City.IsCapital() ? "国都首府" : "大省首府";
        public readonly PlanetLocation Location;
        public readonly float Strength, RiverScore, Scale;
        readonly PlanetLocalProjection chart;

        internal TownSite(int key, int tile, string name, string realm, bool village, float strength,
            SettlementGround.Footing ground, City city = null, string family = null, string architecture = null,
            PlanetLocation? unsurveyed = null, RuralSettlement rural = null)
        {
            Key = key; Tile = tile; Name = name; Realm = realm; Village = village; Strength = strength;
            City = city; Rural = rural; Family = family; ArchitectureFamily = architecture;
            PromotedSeat=!village && TownSiteCatalog.PromotedHere(city,tile);
            RiverScore = ground.RiverScore; Scale = ground.Scale;
            District=TownSiteCatalog.DistrictScale(city?.World?.Map)?DistrictFootprint.Capture(city,ground):null;
            Location = unsurveyed ?? new PlanetLocation(ground.Longitude, ground.Latitude);
            chart = new PlanetLocalProjection(Location);
        }

        public PlanetLocation Offset(Vector2 metres)
        {
            if (metres == Vector2.zero) return Location;
            var direction = chart.Exp(metres.x * (double)Scale, metres.y * (double)Scale);
            return PlanetCoordinateSystem.FromWorld(direction, new PlanetVector(), 1);
        }

        internal Vector2 LocalMetres(PlanetLocation location)
        {
            var point = chart.Log(PlanetCoordinateSystem.SurfaceNormal(location));
            return new Vector2((float)(point.X / Scale), (float)(point.Y / Scale));
        }

        internal bool Matches(int tile, string name, string realm, float strength, SettlementGround.Footing ground,
            City city, string family, string architecture)
        {
            return City == city && (District==null || District.Matches(city)) && Family == family && ArchitectureFamily == architecture &&
                tile == Tile && name == Name && realm == Realm && strength == Strength && Scale == ground.Scale
                && RiverScore == ground.RiverScore && (Scale == 0 || Location.Longitude == ground.Longitude && Location.Latitude == ground.Latitude);
        }
    }

    internal sealed partial class TownSiteCatalog
    {
        // The optional editor replay can request the original survey's
        // scale for an isolated historical campaign. No runtime override.
        static partial void HistoricalSurvey(ref bool projected);
        internal static bool DistrictScale(WorldData world)
        {
            bool projected=world?.NaturalProvinces!=null;
            HistoricalSurvey(ref projected);
            return projected;
        }

        readonly EmpireWorld core;
        public readonly List<TownSite> Sites = new List<TownSite>();
        internal readonly List<TownSite> Settlements = new List<TownSite>();
        public int Revision { get; private set; }
        readonly Dictionary<int, TownSite> records = new Dictionary<int, TownSite>();
        internal IReadOnlyDictionary<int, TownSite> Records => records;
        readonly Dictionary<int, SettlementGround.Footing?> footingCache = new Dictionary<int, SettlementGround.Footing?>();
        readonly List<TownSite> next = new List<TownSite>();
        readonly HashSet<int> activeKeys = new HashSet<int>();
        int territory = -1, rural = -1, count = -1, month = -1, terrain = -1;
        FlatTerrainFacts facts;
        FlatGeographicSurface shore;
        FlatRiverCurves rivers;
        long nextNamePoll;

        public TownSiteCatalog(EmpireWorld core) { this.core = core ?? throw new ArgumentNullException(nameof(core)); }

        public bool Refresh()
        {
            // RuralSettlementSystem belongs to the active EmpireWorld. A map view must
            // never activate a different save or mutate unnamed records just to render it.
            if (!ReferenceEquals(EmpireWorld.Current, core))
            {
                count = -1;
                if (Settlements.Count == 0) return false;
                Sites.Clear(); Settlements.Clear(); records.Clear(); footingCache.Clear(); Revision++;
                return true;
            }
            var world = core.Map;
            bool geographyChanged = terrain != world.EffectiveTerrainRevision || facts != world.Facts
                || shore != world.GeographicSurface || rivers != world.Facts?.RiverCurves;
            long now = Stopwatch.GetTimestamp();
            if (!geographyChanged && territory == core.TerritoryRevision && rural == RuralSettlementSystem.Revision
                && count == core.Cities.Count && month == core.Month && now < nextNamePoll) return false;
            nextNamePoll = now + Stopwatch.Frequency;
            territory = core.TerritoryRevision; rural = RuralSettlementSystem.Revision; count = core.Cities.Count; month = core.Month;
            if (geographyChanged)
            {
                terrain = world.EffectiveTerrainRevision; facts = world.Facts;
                shore = world.GeographicSurface; rivers = facts?.RiverCurves;
                footingCache.Clear();
            }
            next.Clear(); activeKeys.Clear();
            foreach (var city in core.Cities)
            {
                if (city == null || !city.Alive || city.Id < 0 || (uint)city.Tile >= world.Count ||
                    core.TileCity[city.Tile] != city.Id) continue;
                float population = (float)Math.Log10(Math.Max(1, city.Population));
                float strength = Mathf.Clamp(.33f + Mathf.Round(population * 2) * .045f + (city.IsCapital() ? .12f : 0), .3f, 1);
                Add(city.Id, city.Tile, city.Name, city, null, strength);
            }
            foreach (var place in RuralSettlementSystem.Save())
            {
                if (place == null || place.id <= 0 || place.fort || place.cleared || place.ruined_at >= 0 ||
                    (uint)place.x >= world.Width || (uint)place.y >= world.Height) continue;
                int tile = world.Index(place.x, place.y);
                var city = core.CityAt(tile);
                string label = !string.IsNullOrWhiteSpace(place.name) ? place.name :
                    (city?.Name ?? "") + ProvinceSettlementSystem.SuffixFor(place);
                Add(-place.id, tile, label, city, place, ProvinceSettlementSystem.CatalogStrength(place));
            }
            bool changed = next.Count != Settlements.Count;
            for (int i = 0; !changed && i < next.Count; i++) changed = !ReferenceEquals(next[i], Settlements[i]);
            if (!changed) return false;
            foreach (var site in Settlements) if (!activeKeys.Contains(site.Key)) records.Remove(site.Key);
            Settlements.Clear(); Settlements.AddRange(next);
            Sites.Clear();
            foreach (var site in next) if (site.Scale > 0)
            {
                site.Markets=Sites;
                Sites.Add(site);
            }
            Revision++;
            return true;
        }

        internal static string ArchitectureFor(City city, RuralSettlement rural, string family)
        {
            if (rural?.yurt == true) return "yurt";
            if (!string.IsNullOrEmpty(rural?.style)) return rural.style;
            if (city == null) return family;
            var data = city.GetOrCreate();
            string style = data.map_style;
            if (style == "nomad" && data.map_style_camp == 2) return CityStyleSystem.WinterCamp;
            if (string.IsNullOrEmpty(style)) return family;
            if (data.map_style_by_hand || style != CityStyleSystem.Family(family)) return style;
            return family;
        }

        // A province raised from a subordinate town keeps its geographic
        // origin after the monthly catalogue is rebuilt or the slot reopens.
        // A subsequent move to a vacant tile clears former_settlement.
        internal static bool PromotedHere(City city,int tile) => city?.Tile==tile &&
            city.GetOrCreate(true) is {elevated_realm:not null,former_settlement:not null};

        void Add(int key, int tile, string name, City city, RuralSettlement rural, float strength)
        {
            bool village = rural != null;
            string realm = city?.Realm?.Name;
            // The wider city clearance can select a different spot on
            // the very same bank. Keep the former town's projection.
            bool original=village || PromotedHere(city,tile);
            int address = tile * 2 + (original ? 1 : 0);
            if (!footingCache.TryGetValue(address, out var cached))
            {
                cached = SettlementGround.TryFooting(core.Map, tile, original, out var footing) ? footing : (SettlementGround.Footing?)null;
                footingCache.Add(address, cached);
            }
            var ground = cached.GetValueOrDefault();
            if(DistrictScale(core.Map))ground=DistrictFootprint.Project(core.Map,ground);
            realm = string.IsNullOrWhiteSpace(realm) ? "无所属" : realm;
            name = string.IsNullOrWhiteSpace(name) ? (village ? "村落" : "城邑") : name;
            string family = Names.PeopleOf(city);
            string architecture = ArchitectureFor(city, rural, family);
            if (!records.TryGetValue(key, out var site) || site.Rural != rural ||
                !site.Matches(tile, name, realm, strength, ground, city, family, architecture))
            {
                // Ledgers exist even where an island has no surveyed dry space for a
                // 3D district. Such seats use their tile's sun and have no map objects.
                PlanetLocation? unsurveyed = cached.HasValue ? (PlanetLocation?)null :
                    PlanetCoordinateSystem.FromMapUV((tile % core.Width + .5) / core.Width, (tile / core.Width + .5) / core.Height);
                site = new TownSite(key, tile, name, realm, village, strength, ground, city, family, architecture, unsurveyed, rural);
                records[key] = site;
            }
            activeKeys.Add(key);
            next.Add(site);
        }
    }
}
