// Ported from the EmpireCraft mod: Scripts/GeneralSystems/WorldMap/SilkRoadSystem.cs.
// Host adaptations for the ORBIS globe are tracked in Port/manifest.json.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // The scenario format is shared with the original EmpireCraft era files.
    public sealed class WorldMapSilkRoute
    {
        public string name = "";
        public bool sea;
        public List<float[]> pts = new();
        public List<string> stops = new();
        public string Name => WorldMapData.PickParts(name);
    }

    public sealed class SilkRouteSave
    {
        public string name = "";
        public bool sea;
        public List<long> cities = new();
    }

    public static class SilkRoadSystem
    {
        // The source map spans about 180 degrees in 2,048 cells at its medium size.
        const float SourceGlobeWidth = 4096f;
        static List<SilkRouteSave> _routes = new();

        public static IReadOnlyList<SilkRouteSave> Routes => _routes;
        public static void ResetWorldState() => _routes = new List<SilkRouteSave>();
        public static void Load(List<SilkRouteSave> saved) =>
            _routes = saved?.Where(r => r?.cities != null && r.cities.Count >= 2).ToList() ?? new List<SilkRouteSave>();
        public static List<SilkRouteSave> Save() => _routes.Count == 0 ? null : _routes;

        // A scenario picker with only a built-in ID can use these original waypoints.
        // A loaded or edited scenario passes its own silk list, including an empty list.
        public static List<WorldMapSilkRoute> ReadBuiltInRoutes(string eraId)
        {
            if (string.IsNullOrEmpty(eraId)) return new List<WorldMapSilkRoute>();
            try
            {
                var catalog = JObject.Parse(File.ReadAllText(GameData.PathOf("HistoricalSilkRoads.json")));
                return catalog[eraId]?.ToObject<List<WorldMapSilkRoute>>() ?? new List<WorldMapSilkRoute>();
            }
            catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException)
            {
                LogService.LogWarning("Historical Silk Road data could not be loaded: " + e.Message);
                return new List<WorldMapSilkRoute>();
            }
        }

        // Call after the chosen scenario's cities and their territories are in place.
        public static void BuildForScenario(EmpireWorld world, WorldMapEra era)
        {
            if (era?.silk == null || era.silk.Count == 0 || era.map != null ||
                world?.Map.Preset != TerrainPreset.Earth || world != EmpireWorld.Current) return;

            var connected = new List<SilkRouteSave>();
            FlatSeaNavigation navigation = null;
            var passages = new Dictionary<(int, int), bool>();

            foreach (var route in era.silk)
            {
                if (route?.pts == null || route.pts.Count < 2) continue;
                var markets = new List<long>();
                void EndSection()
                {
                    if (markets.Count >= 2)
                        connected.Add(new SilkRouteSave { name = route.name ?? "", sea = route.sea, cities = markets });
                    markets = new List<long>();
                }

                Cell previous = null;
                City lastPort = null;
                GatheringSite lastBerth = default;
                foreach (var coordinates in route.pts)
                {
                    Cell raw = GeographicCell(world, coordinates);
                    Cell station = route.sea ? raw : SnapToLand(raw);
                    if (station == null)
                    {
                        EndSection();
                        previous = null;
                        lastPort = null;
                        continue;
                    }

                    if (!route.sea && previous != null)
                    {
                        var path = LandRoute(previous, station);
                        if (path == null) EndSection();
                        else Lay(path);
                    }
                    previous = station;
                    City city = NearestMarket(station, route.sea, out var berth);
                    if (city == null || (markets.Count > 0 && markets[markets.Count - 1] == city.Key)) continue;
                    if (route.sea)
                    {
                        if (lastPort != null)
                        {
                            var key = (Math.Min(lastPort.Id, city.Id), Math.Max(lastPort.Id, city.Id));
                            if (!passages.TryGetValue(key, out bool canSail))
                            {
                                navigation ??= new FlatSeaNavigation(world.Map);
                                canSail = navigation.Find(WaterPoint(lastBerth), WaterPoint(berth)).Length > 0;
                                passages[key] = canSail;
                            }
                            if (!canSail) EndSection();
                        }
                        lastPort = city;
                        lastBerth = berth;
                    }
                    markets.Add(city.Key);
                }
                EndSection();
            }
            _routes = connected;
        }

#if EC_PENDING
        // Compatibility with the original scenario loader until its UI is ported.
        public static void Build(WorldMapEra era, WorldMapFrame frame, EcVector2Int size) =>
            BuildForScenario(EmpireWorld.Current, era);
#endif

        static FlatSeaPoint WaterPoint(GatheringSite berth) =>
            new FlatSeaPoint(berth.WaterLongitude * (180 / Math.PI), berth.WaterLatitude * (180 / Math.PI));

        static Cell GeographicCell(EmpireWorld world, float[] point)
        {
            if (point == null || point.Length < 2 ||
                !(point[0] >= -180 && point[0] <= 180 && point[1] >= -90 && point[1] <= 90)) return null;
            int x = (int)((point[0] + 180.0) * world.Width / 360);
            int y = Math.Min(world.Height - 1, (int)((point[1] + 90.0) * world.Height / 180));
            return world.CellAt(x, y);
        }

        static bool Passable(Cell cell)
        {
            var type = cell?.Type;
            return type != null && !type.Ocean && !type.Mountains && !type.Summit && !type.Lava &&
                (!type.Block || type.Wall) && !MapWallSystem.Blocks(cell);
        }

        static Cell SnapToLand(Cell raw)
        {
            if (raw == null) return null;
            if (Passable(raw) && !raw.Type.Liquid) return raw;
            int limit = Math.Max(1, (int)Math.Ceiling(8 * raw.World.Width / SourceGlobeWidth));
            Cell best = null;
            float distance = float.MaxValue;
            for (int y = -limit; y <= limit; y++)
            for (int x = -limit; x <= limit; x++)
            {
                var cell = raw.World.CellAt(raw.X + x, raw.Y + y);
                if (!Passable(cell) || cell.Type.Liquid) continue;
                float d = raw.World.Distance(raw.Index, cell.Index);
                if (d < distance) { best = cell; distance = d; }
            }
            return best;
        }

        static City NearestMarket(Cell station, bool sea, out GatheringSite berth)
        {
            var world = station.World;
            float limit = Math.Max(1, 40 * world.Width / SourceGlobeWidth);
            City best = null;
            berth = default;
            foreach (var city in world.Cities)
            {
                if (city == null || !city.Alive) continue;
                float distance = world.Distance(station.Index, city.Tile);
                if (distance > limit || (best != null && distance == limit)) continue;
                if (sea)
                {
                    if (!CityGatheringSites.TryFind(city, GatheringKind.Fish, out var site) ||
                        !FlatSeaNavigation.IsMarineCell(world.Map, site.WaterTile)) continue;
                    berth = site;
                }
                else if (world.LandmassOf(city.Tile) != world.LandmassOf(station.Index)) continue;
                best = city;
                limit = distance;
            }
            return best;
        }

        static List<Cell> LandRoute(Cell start, Cell end)
        {
            // A bounded corridor follows the recorded leg even across 180 degrees.
            // Gaps remain gaps if there is no passable route on the actual DEM.
            int width = start.World.Width;
            int dx = FlatTerrainAnalysis.WrappedDX(end.X, start.X, width);
            int dy = end.Y - start.Y;
            int margin = Math.Max((int)Math.Ceiling(24 * width / SourceGlobeWidth),
                (int)Math.Ceiling(.6 * Math.Sqrt((double)dx * dx + (double)dy * dy)));
            int x0 = Math.Min(0, dx) - margin, x1 = Math.Max(0, dx) + margin;
            int y0 = Math.Max(0, Math.Min(start.Y, end.Y) - margin);
            int y1 = Math.Min(start.World.Height - 1, Math.Max(start.Y, end.Y) + margin);
            float Step(Cell cell)
            {
                int x = FlatTerrainAnalysis.WrappedDX(cell.X, start.X, width);
                if (cell.Y < y0 || cell.Y > y1 || x < x0 || x > x1 || !Passable(cell)) return -1f;
                if (RoadNetwork.RequiresBridge(cell)) return 8f;
                var type = cell.Type;
                if (type.Rocks) return 1.6f;
                if (type.Biome == Biome.Wetland || type.Biome == Biome.Rainforest) return 2f;
                return type.Sand ? 1.2f : 1f;
            }
            int limit = Math.Min(width, x1 - x0 + 1) * (y1 - y0 + 1);
            bool OpenCorner(Cell a, Cell b) => a.X == b.X || a.Y == b.Y ||
                (Passable(start.World.CellAt(a.X,b.Y)) && Passable(start.World.CellAt(b.X,a.Y)));
            return RoadNetwork.FindZones(start, end, Step, 1f, OpenCorner, limit);
        }

        // Stable save format: west, east, south, north, SW, SE, NW, NE.
        public static byte EdgeBit(int dx, int dy)
        {
            if (dx < -1 || dx > 1 || dy < -1 || dy > 1 || (dx == 0 && dy == 0)) return 0;
            if (dy == 0) return (byte)(dx < 0 ? 1 : 2);
            if (dx == 0) return (byte)(dy < 0 ? 4 : 8);
            return (byte)(1 << (4 + (dx > 0 ? 1 : 0) + (dy > 0 ? 2 : 0)));
        }

        static byte Edge(Cell a, Cell b) => EdgeBit(FlatTerrainAnalysis.WrappedDX(b.X, a.X, a.World.Width), b.Y - a.Y);

        static void Lay(List<Cell> path)
        {
            for (int i = 0; i < path.Count; i++)
            {
                var cell = path[i];
                var owner = cell.City?.Realm;
                int grade = owner?.Alive == true && !owner.IsWild ? Math.Max(1, RoadBuildingSystem.GradeFor(owner)) : 1;
                byte edges = 0;
                if (i > 0) edges |= Edge(cell, path[i-1]);
                if (i + 1 < path.Count) edges |= Edge(cell, path[i+1]);
                RoadPaintSystem.Lay(cell, grade, edges);
            }
        }

        public static IEnumerable<(Realm a, Realm b)> Links()
        {
            var world = EmpireWorld.Current;
            if (world == null) yield break;
            foreach (var route in _routes)
            {
                Realm previous = null;
                foreach (long id in route.cities)
                {
                    var city = world.CityByKey(id);
                    var realm = city?.Realm;
                    if (realm == null || !realm.Alive || realm.IsWild) continue;
                    // Coastal markets become active as their actual paid docks open.
                    if (route.sea && !CityGatheringSites.TryGetOceanBerth(city, out _)) continue;
                    if (previous != null && previous != realm && !previous.IsEnemy(realm)) yield return (previous, realm);
                    previous = realm;
                }
            }
        }
    }
}
