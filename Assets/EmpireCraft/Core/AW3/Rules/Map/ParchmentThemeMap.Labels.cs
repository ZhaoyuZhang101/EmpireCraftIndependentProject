using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public sealed partial class ParchmentThemeMap
    {
        AW3MapLabelPlan labels;

        public AW3MapLabelPlan Labels() => labels ??= CaptureLabels().Fit(default);

        // Capture the live thematic tiles on the simulation thread so curved label fitting runs safely off-thread.
        public LabelLayout CaptureLabels(LabelLayout previous = null) => new LabelLayout(this, previous);

        public sealed class LabelLayout
        {
            sealed class Area
            {
                public readonly List<AW3TileCoord> Tiles = new();
                public readonly HashSet<AW3TileCoord> Passages = new();
                public readonly Dictionary<AW3TileCoord, int> TileCityIds;
                public readonly Dictionary<int, string> CityValueTexts;
                public readonly string Name;
                public List<AW3MapLabelEntry> Names;

                public Area(string name, bool trackCityValues)
                {
                    Name = name;
                    if (trackCityValues)
                    {
                        TileCityIds = new Dictionary<AW3TileCoord, int>();
                        CityValueTexts = new Dictionary<int, string>();
                    }
                }
            }

            readonly Dictionary<long, Area> areas = new();
            readonly EmpireWorld world;
            readonly ParchmentTheme theme;
            readonly int width;
            readonly int reusedAreas;
            public AW3MapLabelPlan ReusedLabels { get; }
            public bool FullyReused => reusedAreas == areas.Count;

            internal LabelLayout(ParchmentThemeMap index, LabelLayout previous)
            {
                world = index.World;
                theme = index.Theme;
                width = world.Width;
                ReusedLabels = new AW3MapLabelPlan();
                if (!index.HasOverlay) return;

                bool trackCityValues = index.bands != null;
                foreach (var city in world.Cities)
                {
                    if (city == null || !city.Alive) continue;
                    var district = index.ForCity(city.Id);
                    if (district == null) continue;
                    foreach (int tile in city.Tiles)
                    {
                        if ((uint)tile < world.TileCity.Length && world.TileCity[tile] == city.Id &&
                            !FlatTerrainAnalysis.AreaWater(world.Map.Water[tile]))
                            Add(tile, city.Id, district);
                    }
                }

                void Add(int tile, int cityId, District district)
                {
                    var category = district.Category;
                    if (!areas.TryGetValue(category.Key, out var area))
                        areas.Add(category.Key, area = new Area(category.Name, trackCityValues));
                    int x = tile % width, y = tile / width;
                    var coord = new AW3TileCoord(x, y);
                    area.Tiles.Add(coord);
                    if (trackCityValues)
                    {
                        area.TileCityIds[coord] = cityId;
                        area.CityValueTexts[cityId] = district.ValueText;
                    }
                    FindPassage(area, category, x, y, 1, 0);
                    FindPassage(area, category, x, y, 0, 1);
                }

                void FindPassage(Area area, Category category, int x, int y, int dx, int dy)
                {
                    int limit = Math.Max(1, Math.Min(3, width / 512));
                    for (int span = 1; span <= limit + 1; span++)
                    {
                        int row = y + dy * span;
                        if (row >= world.Height) return;
                        int col = (x + dx * span) % width, other = row * width + col;
                        var water = world.Map.Water[other];
                        if (water == WaterKind.ShallowOcean) continue;
                        if (span == 1 || FlatTerrainAnalysis.AreaWater(water)) return;
                        var opposite = index.ForCity(world.TileCity[other]);
                        if (opposite != null && opposite.Category.Key == category.Key)
                            for (int j = 1; j < span; j++)
                                area.Passages.Add(new AW3TileCoord((x + dx * j) % width, y + dy * j));
                        return;
                    }
                }

                if (previous?.world != world || previous.theme != theme) return;
                foreach (var pair in areas)
                {
                    var current = pair.Value;
                    if (previous.areas.TryGetValue(pair.Key, out var old) && old.Names != null &&
                        old.Name == current.Name && old.Tiles.Count == current.Tiles.Count &&
                        old.Tiles.SequenceEqual(current.Tiles) && old.Passages.SetEquals(current.Passages) &&
                        SameCityValues(old, current))
                    {
                        current.Names = old.Names;
                        ReusedLabels.CountryLabels.AddRange(old.Names);
                        reusedAreas++;
                    }
                }
                Sort(ReusedLabels);
            }

            static bool SameCityValues(Area a, Area b)
            {
                if (a.CityValueTexts == null && b.CityValueTexts == null) return true;
                if (a.CityValueTexts == null || b.CityValueTexts == null ||
                    a.CityValueTexts.Count != b.CityValueTexts.Count) return false;
                foreach (var pair in a.CityValueTexts)
                    if (!b.CityValueTexts.TryGetValue(pair.Key, out string text) || text != pair.Value) return false;
                return true;
            }

            public AW3MapLabelPlan Fit(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (FullyReused) return ReusedLabels;
                var plan = new AW3MapLabelPlan();
                foreach (var area in areas.Values)
                {
                    token.ThrowIfCancellationRequested();
                    if (area.Names == null)
                    {
                        area.Names = new List<AW3MapLabelEntry>();
                        if (area.TileCityIds != null)
                            FitQuantitativeArea(area, token);
                        else
                            AppendCurves(area.Names, area.Name, ParchmentNameCurve.Fit(area.Tiles, width, token, area.Passages));
                    }
                    plan.CountryLabels.AddRange(area.Names);
                }
                Sort(plan);
                return plan;
            }

            void FitQuantitativeArea(Area area, CancellationToken token)
            {
                // Split into connected components matching the painted theme wash:
                // a single-city component shows that city's exact live census/count,
                // while a multi-city merged band shows the shared range label.
                var remaining = new HashSet<AW3TileCoord>(area.Tiles);
                remaining.UnionWith(area.Passages);
                var stack = new Stack<AW3TileCoord>();
                foreach (var start in area.Tiles)
                {
                    token.ThrowIfCancellationRequested();
                    if (!remaining.Remove(start)) continue;
                    var compTiles = new List<AW3TileCoord>();
                    var compPassages = new HashSet<AW3TileCoord>();
                    int singleCity = -2;
                    stack.Push(start);
                    while (stack.Count > 0)
                    {
                        var p = stack.Pop();
                        if (area.Passages.Contains(p)) compPassages.Add(p);
                        else
                        {
                            compTiles.Add(p);
                            if (area.TileCityIds.TryGetValue(p, out int cid))
                            {
                                if (singleCity == -2) singleCity = cid;
                                else if (singleCity != cid) singleCity = -1;
                            }
                        }
                        Visit(p.X - 1, p.Y); Visit(p.X + 1, p.Y); Visit(p.X, p.Y - 1); Visit(p.X, p.Y + 1);
                    }
                    void Visit(int x, int y)
                    {
                        int wrapped = ((x % width) + width) % width;
                        var next = new AW3TileCoord(wrapped, y);
                        if (remaining.Remove(next)) stack.Push(next);
                    }
                    if (compTiles.Count == 0) continue;
                    string label = singleCity >= 0 && area.CityValueTexts.TryGetValue(singleCity, out string exact)
                        ? exact : area.Name;
                    AppendCurves(area.Names, label, ParchmentNameCurve.Fit(compTiles, width, token, compPassages));
                }
            }

            void AppendCurves(List<AW3MapLabelEntry> target, string label, List<ParchmentNameCurve> curves)
            {
                foreach (var curve in curves)
                {
                    var mid = curve.At(.5f, out var tangent);
                    target.Add(new AW3MapLabelEntry
                    {
                        EntityKey = -1L,
                        DisplayName = label,
                        FormattedName = label,
                        TileX = (mid.X % width + width) % width,
                        TileY = mid.Y,
                        TileSize = curve.Height,
                        AreaTiles = curve.Area,
                        Baseline = curve,
                        AngleDeg = (float)(Math.Atan2(tangent.Y, tangent.X) * 180 / Math.PI),
                        IsFocusMember = true
                    });
                }
            }

            static void Sort(AW3MapLabelPlan plan) => plan.CountryLabels.Sort((a, b) =>
            {
                int size = b.AreaTiles.CompareTo(a.AreaTiles);
                if (size != 0) return size;
                int y = a.TileY.CompareTo(b.TileY);
                return y != 0 ? y : a.TileX.CompareTo(b.TileX);
            });
        }
    }

    // Curved province names drawn directly onto the Natural Provinces parchment map.
    public static class ParchmentProvinceLabels
    {
        public static string ProvinceName(EmpireWorld world, int provinceId)
        {
            var provinces = world?.Map?.NaturalProvinces;
            if (provinces == null || provinceId <= 0) return "";
            var tiles = provinces.TilesOf(provinceId);
            if (tiles.Count == 0) return "";

            int width = world.Width;
            int minTile = int.MaxValue;
            int ownerCityId = -1;
            City seatCity = null;
            for (int i = 0; i < tiles.Count; i++)
            {
                int tile = tiles[i];
                if (tile < minTile) minTile = tile;
                int cid = (uint)tile < (uint)world.TileCity.Length ? world.TileCity[tile] : -1;
                if (cid >= 0 && cid < world.Cities.Count)
                {
                    var city = world.Cities[cid];
                    if (city?.Alive == true)
                    {
                        if (ownerCityId < 0) ownerCityId = cid;
                        if (city.Tile == tile && (seatCity == null || city.Id < seatCity.Id)) seatCity = city;
                    }
                }
            }
            if (seatCity != null && !string.IsNullOrWhiteSpace(seatCity.Name)) return seatCity.Name;
            string people = ownerCityId >= 0 ? Names.PeopleOf(world.Cities[ownerCityId]) : null;
            int subject = unchecked(provinceId * 131 + minTile);
            string generated = Names.Place(world, subject, people);
            return string.IsNullOrWhiteSpace(generated) ? "省 #" + provinceId : generated;
        }

        public static Layout Capture(EmpireWorld world, Layout previous = null) => new Layout(world, previous);

        public sealed class Layout
        {
            sealed class ProvinceArea
            {
                public readonly int Id;
                public readonly string Name;
                public readonly List<AW3TileCoord> Tiles;
                public List<AW3MapLabelEntry> Names;

                public ProvinceArea(int id, string name, List<AW3TileCoord> tiles)
                {
                    Id = id;
                    Name = name;
                    Tiles = tiles;
                }
            }

            readonly Dictionary<int, ProvinceArea> areas = new();
            readonly EmpireWorld world;
            readonly int width;
            readonly int provinceRevision;
            readonly int territoryRevision;
            readonly int reusedAreas;

            public AW3MapLabelPlan ReusedLabels { get; }
            public bool FullyReused => reusedAreas == areas.Count;
            public bool Matches(EmpireWorld candidate) =>
                candidate != null && candidate == world &&
                candidate.Map?.NaturalProvinces?.Revision == provinceRevision &&
                candidate.TerritoryRevision == territoryRevision;

            internal Layout(EmpireWorld world, Layout previous)
            {
                this.world = world;
                width = world?.Width ?? 0;
                var provinces = world?.Map?.NaturalProvinces;
                provinceRevision = provinces?.Revision ?? -1;
                territoryRevision = world?.TerritoryRevision ?? -1;
                ReusedLabels = new AW3MapLabelPlan();
                if (provinces == null || width <= 0) return;

                var byId = new Dictionary<int, List<AW3TileCoord>>();
                for (int tile = 0; tile < world.Map.Count; tile++)
                {
                    int id = provinces.ProvinceAt(tile);
                    if (id <= 0) continue;
                    if (!byId.TryGetValue(id, out var list)) byId.Add(id, list = new List<AW3TileCoord>());
                    list.Add(new AW3TileCoord(tile % width, tile / width));
                }

                bool canReuse = previous?.world == world;
                foreach (var pair in byId)
                {
                    int id = pair.Key;
                    string name = ProvinceName(world, id);
                    var area = new ProvinceArea(id, name, pair.Value);
                    areas.Add(id, area);
                    if (canReuse && previous.areas.TryGetValue(id, out var old) && old.Names != null &&
                        old.Name == name && old.Tiles.Count == area.Tiles.Count && old.Tiles.SequenceEqual(area.Tiles))
                    {
                        area.Names = old.Names;
                        ReusedLabels.CountryLabels.AddRange(old.Names);
                        reusedAreas++;
                    }
                }
                Sort(ReusedLabels);
            }

            public AW3MapLabelPlan Fit(CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (FullyReused) return ReusedLabels;
                var plan = new AW3MapLabelPlan();
                foreach (var area in areas.Values)
                {
                    token.ThrowIfCancellationRequested();
                    if (area.Names == null)
                    {
                        area.Names = new List<AW3MapLabelEntry>();
                        foreach (var curve in ParchmentNameCurve.FitProvince(area.Tiles, width, token))
                        {
                            var mid = curve.At(.5f, out var tangent);
                            area.Names.Add(new AW3MapLabelEntry
                            {
                                EntityKey = -1L,
                                DisplayName = area.Name,
                                FormattedName = area.Name,
                                TileX = (mid.X % width + width) % width,
                                TileY = mid.Y,
                                TileSize = curve.Height,
                                AreaTiles = curve.Area,
                                Baseline = curve,
                                AngleDeg = (float)(Math.Atan2(tangent.Y, tangent.X) * 180 / Math.PI),
                                IsFocusMember = true
                            });
                        }
                    }
                    plan.CountryLabels.AddRange(area.Names);
                }
                Sort(plan);
                return plan;
            }

            static void Sort(AW3MapLabelPlan plan) => plan.CountryLabels.Sort((a, b) =>
            {
                int size = b.AreaTiles.CompareTo(a.AreaTiles);
                if (size != 0) return size;
                int y = a.TileY.CompareTo(b.TileY);
                return y != 0 ? y : a.TileX.CompareTo(b.TileX);
            });
        }
    }
}
