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
        public readonly bool Village;
        public readonly PlanetLocation Location;
        public readonly float Strength, RiverScore, Scale;
        readonly PlanetLocalProjection chart;

        internal TownSite(int key, int tile, string name, string realm, bool village, float strength,
            SettlementGround.Footing ground)
        {
            Key = key; Tile = tile; Name = name; Realm = realm; Village = village; Strength = strength;
            RiverScore = ground.RiverScore; Scale = ground.Scale;
            Location = new PlanetLocation(ground.Longitude, ground.Latitude);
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

        internal bool Matches(int tile, string name, string realm, float strength, SettlementGround.Footing ground)
        {
            return tile == Tile && name == Name && realm == Realm && strength == Strength && Scale == ground.Scale
                && RiverScore == ground.RiverScore && Location.Longitude == ground.Longitude && Location.Latitude == ground.Latitude;
        }
    }

    internal sealed class TownSiteCatalog
    {
        readonly EmpireWorld core;
        public readonly List<TownSite> Sites = new List<TownSite>();
        public int Revision { get; private set; }
        readonly Dictionary<int, TownSite> records = new Dictionary<int, TownSite>();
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
                if (Sites.Count == 0) return false;
                Sites.Clear(); records.Clear(); footingCache.Clear(); Revision++;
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
                Add(city.Id, city.Tile, city.Name, city.Realm?.Name, false, strength);
            }
            foreach (var place in RuralSettlementSystem.Save())
            {
                if (place == null || place.id <= 0 || place.fort || place.cleared || place.ruined_at >= 0 ||
                    (uint)place.x >= world.Width || (uint)place.y >= world.Height) continue;
                int tile = world.Index(place.x, place.y);
                var city = core.CityAt(tile);
                string label = !string.IsNullOrWhiteSpace(place.name) ? place.name :
                    (city?.Name ?? "") + (place.town ? "镇" : "村");
                Add(-place.id, tile, label, city?.Realm?.Name, true, place.town ? .43f : .26f);
            }
            bool changed = next.Count != Sites.Count;
            for (int i = 0; !changed && i < next.Count; i++) changed = !ReferenceEquals(next[i], Sites[i]);
            if (!changed) return false;
            foreach (var site in Sites) if (!activeKeys.Contains(site.Key)) records.Remove(site.Key);
            Sites.Clear(); Sites.AddRange(next); Revision++;
            return true;
        }

        void Add(int key, int tile, string name, string realm, bool village, float strength)
        {
            int address = tile * 2 + (village ? 1 : 0);
            if (!footingCache.TryGetValue(address, out var cached))
            {
                cached = SettlementGround.TryFooting(core.Map, tile, village, out var footing) ? footing : (SettlementGround.Footing?)null;
                footingCache.Add(address, cached);
            }
            if (!cached.HasValue) return;
            realm = string.IsNullOrWhiteSpace(realm) ? "无所属" : realm;
            name = string.IsNullOrWhiteSpace(name) ? (village ? "村落" : "城邑") : name;
            if (!records.TryGetValue(key, out var site) || !site.Matches(tile, name, realm, strength, cached.Value))
            {
                site = new TownSite(key, tile, name, realm, village, strength, cached.Value);
                records[key] = site;
            }
            activeKeys.Add(key);
            next.Add(site);
        }
    }
}
