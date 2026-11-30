using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Shared by opening settlement placement and the map presenter. Coordinates are
    // geographic radians. Distances queried from FlatRiverCurves are meridional tiles.
    public static class SettlementGround
    {
        public readonly struct Footing
        {
            public readonly double Longitude, Latitude;
            public readonly float Scale, RiverScore;
            internal Footing(double x, double y, float scale, float riverScore)
            { Longitude = x; Latitude = y; Scale = scale; RiverScore = riverScore; }
        }

        static readonly (double x, double y)[] Centers = {
            (.5,.5),(.34,.5),(.66,.5),(.5,.33),(.5,.67),
            (.32,.32),(.68,.32),(.32,.68),(.68,.68)
        };

        static float RiverBank(WorldData w, int tile, float x, float y)
        {
            if (w.Facts == null) return w.Water[tile] == WaterKind.River ? -1f : 8f;
            float mapDistance = FlatWaterGeometry.RiverDistance(w, tile, x - tile % w.Width, y - tile / w.Width);
            var curves = w.Facts.RiverCurves;
            return curves == null || curves.SegmentCount == 0 ? mapDistance :
                Math.Min(mapDistance, curves.SampleAtDay(x, y, w.Day).Distance);
        }

        static WaterKind Water(WorldData w, double x, double y)
        {
            x -= Math.Floor(x / w.Width) * w.Width;
            return FlatGeographicSurface.WaterAt(w, new FlatSeaPoint(x * 360 / w.Width - 180,
                Math.Max(-90, Math.Min(90, y * 180 / w.Height - 90))));
        }

        public static (double East, double North) PlotHalfExtents(bool village) => village ? (9.5, 7.8) : (17.7, 12.6);

        public static bool TryFooting(WorldData w, int tile, bool village, out Footing footing)
        {
            footing = default;
            if (w == null || tile < 0 || tile >= w.Count || w.Water[tile] != WaterKind.Land) return false;
            int ix = tile % w.Width, iy = tile / w.Width;
            double angle = 2 * Math.PI / w.Width;
            bool adjacentRiver = false;
            for (int d = 0; d < 4; d++) adjacentRiver |= w.Water[w.SphereNeighbor(tile, d)] == WaterKind.River;
            var (halfEast, halfNorth) = PlotHalfExtents(village);
            // Search inside the actual record's tile. Retain a smaller dry footprint on
            // a narrow promontory instead of moving the settlement to another tile.
            for (int size = 0; size < 3; size++)
            foreach (var center in Centers)
            {
                double x = ix + center.x, y = iy + center.y;
                double lat = (y / w.Height - .5) * Math.PI, cos = Math.Cos(lat);
                // One town metre has equal angular length E and N. Only reduce its
                // size when the physically narrower parallel cannot fit the plot.
                double metres = Math.Min(.017, .43 * cos / halfEast) * (size == 0 ? 1 : size == 1 ? .72 : .48);
                double hx = metres * halfEast / cos;
                double hy = metres * halfNorth;
                if (center.x <= hx || center.x >= 1 - hx || center.y <= hy || center.y >= 1 - hy) continue;
                float nearest = 8f;
                bool clear = true;
                // A one-sample river buffer covers the gaps in this bank-distance lattice.
                float riverGuard = (float)Math.Sqrt(hx * hx * cos * cos + hy * hy) / 5f + .008f;
                for (int row = 0; row <= 5 && clear; row++)
                for (int col = 0; col <= 5; col++)
                {
                    double east = (2.0 * col / 5 - 1) * halfEast * metres * angle;
                    double north = (2.0 * row / 5 - 1) * halfNorth * metres * angle;
                    double distance = Math.Sqrt(east * east + north * north), sin = Math.Sin(distance), c = Math.Cos(distance);
                    double horizontal = cos * c - Math.Sin(lat) * north * sin / distance;
                    double px = x + Math.Atan2(east * sin / distance, horizontal) / angle;
                    double py = (Math.Asin(Math.Max(-1, Math.Min(1, Math.Sin(lat) * c + cos * north * sin / distance)))
                        / Math.PI + .5) * w.Height;
                    if (px < ix || px >= ix + 1 || py < iy || py >= iy + 1) { clear = false; break; }
                    if (Water(w, px, py) != WaterKind.Land ||
                        FlatWaterGeometry.Coverage(w, (float)px, (float)py, out _) > .08f) { clear = false; break; }
                    float bank = RiverBank(w, tile, (float)px, (float)py);
                    if (bank <= riverGuard) { clear = false; break; }
                    nearest = Math.Min(nearest, bank);
                }
                if (!clear || Water(w, x, y) != WaterKind.Land) continue;
                float proximity = (float)Math.Max(0, 1 - nearest / 1.7f);
                footing = new Footing((x / w.Width - .5) * 2 * Math.PI, lat, (float)(metres * angle),
                    Math.Max(adjacentRiver ? .55f : 0f, proximity));
                return true;
            }
            return false;
        }

        public static bool DryWorkPoint(WorldData w, int tile, double x, double y)
        {
            if (w == null || (uint)tile >= w.Count) return false;
            var kind = Water(w, x, y);
            if (w.Buildings[tile] == Structure.Bridge && (kind == WaterKind.River || kind == WaterKind.Land)) return true;
            if (kind != WaterKind.Land) return false;
            if (FlatWaterGeometry.TryAreaOnlyCoverage(w, (float)x, (float)y, out float area)) return area < .1f;
            return RiverBank(w, tile, (float)x, (float)y) > .006f
                && FlatWaterGeometry.Coverage(w, (float)x, (float)y, out _) < .1f;
        }

        public static bool RoadTile(WorldData w, int tile)
        {
            if (w == null || tile < 0 || tile >= w.Count) return false;
            bool bridge = w.Buildings[tile] == Structure.Bridge;
            if (w.Water[tile] != WaterKind.Land && !(bridge && w.Water[tile] == WaterKind.River)) return false;
            float x = tile % w.Width + .5f, y = tile / w.Width + .5f;
            var kind = Water(w, x, y);
            return (kind == WaterKind.Land || bridge && kind == WaterKind.River) &&
                (bridge || w.Facts?.RiverCurves?.CanExcludeBank(x, y, .006f) == true || RiverBank(w, tile, x, y) > .006f);
        }

        public static bool RoadEdge(WorldData w, int from, int to)
        {
            if (!FlatGeographicSurface.GroundEdge(w, from, to)) return false;
            // Allow mountain passes up to steep grade (0.45) when no flat bypass exists;
            // RoadTerrainCost heavily penalizes elevation delta so flat plains are always strongly preferred.
            if (RoadGrade(w, from, to) > .45) return false;
            if (w.Buildings[from] == Structure.Bridge || w.Buildings[to] == Structure.Bridge) return true;
            if (w.Facts == null) return true;
            double x = from % w.Width + .5, y = from / w.Width + .5;
            double dx = to % w.Width - from % w.Width, dy = to / w.Width - from / w.Width;
            if (Math.Abs(dx) == w.Width / 2 && dy == 0)
            {
                double pole = y < w.Height / 2 ? 0 : w.Height;
                return ClearReach(w, x, y, 0, pole - y) &&
                    ClearReach(w, to % w.Width + .5, y, 0, pole - y);
            }
            if (dx > w.Width / 2) dx -= w.Width;
            if (dx < -w.Width / 2) dx += w.Width;
            return ClearReach(w, x, y, dx, dy);
        }

        public static double RoadGrade(WorldData w, int a, int b)
        {
            double meridian = 2 * Math.PI / w.Width, radians = meridian;
            if (a / w.Width == b / w.Width && Math.Abs(a % w.Width - b % w.Width) != w.Width / 2)
            {
                double lat = ((a / w.Width + .5) / w.Height - .5) * Math.PI;
                radians = 2 * Math.Asin(Math.Cos(lat) * Math.Sin(meridian * .5));
            }
            return Math.Abs(w.Elevation[a] - w.Elevation[b]) / Math.Max(1, 6371008.8 * radians);
        }

        /// <summary>
        /// Terrain- & elevation-delta-aware road traversal multiplier:
        ///   - Flat lowlands (deltaH <= 85m, elev <= 400m): 1.0x (strongly preferred)
        ///   - Hills: smooth quadratic rise (1.0x .. 5.5x)
        ///   - Mountains / steep height jumps (deltaH > 350m or elev > 1100m): strong bounded penalty (9x .. 20x)
        ///     so roads naturally curve around mountain ranges on flat land, yet still thread a mountain pass
        ///     cleanly when no flat bypass exists.
        /// </summary>
        public static double RoadTerrainCost(WorldData w, int a, int b)
        {
            if (w == null || (uint)a >= (uint)w.Count || (uint)b >= (uint)w.Count) return 1.0;
            double ea = Math.Max(0.0, w.Elevation[a]);
            double eb = Math.Max(0.0, w.Elevation[b]);
            double deltaH = Math.Abs(ea - eb);
            double maxElev = Math.Max(ea, eb);
            double grade = RoadGrade(w, a, b);

            double cost = 1.0 + 10.0 * grade;
            if (deltaH > 85.0)
            {
                double dh = Math.Min(2.2, (deltaH - 85.0) / 320.0);
                cost += 2.2 * dh * dh;
            }
            if (maxElev > 400.0)
            {
                double he = Math.Min(2.0, (maxElev - 400.0) / 800.0);
                cost += 1.2 * he * he;
            }
            if (deltaH > 350.0 || maxElev > 1100.0)
            {
                double steep = Math.Min(1.5, Math.Max(0.0, (deltaH - 350.0) / 500.0));
                double high = Math.Min(1.5, Math.Max(0.0, (maxElev - 1100.0) / 1100.0));
                cost += 4.5 + 3.2 * steep + 2.0 * high;
            }
            return Math.Min(22.0, cost);
        }

        public static bool IsMountainRoadSegment(WorldData w, int a, int b)
        {
            if (w == null || (uint)a >= (uint)w.Count || (uint)b >= (uint)w.Count) return false;
            double deltaH = Math.Abs(w.Elevation[a] - w.Elevation[b]);
            double maxElev = Math.Max(w.Elevation[a], w.Elevation[b]);
            return deltaH >= 320.0 || maxElev >= 1050.0;
        }

        public static float RoadBuildSpeedFactor(WorldData w, int a, int b)
        {
            if (w == null || (uint)a >= (uint)w.Count || (uint)b >= (uint)w.Count) return 1f;
            if (IsMountainRoadSegment(w, a, b)) return 0.26f;
            double deltaH = Math.Abs(w.Elevation[a] - w.Elevation[b]);
            double maxElev = Math.Max(w.Elevation[a], w.Elevation[b]);
            if (deltaH >= 110.0 || maxElev >= 450.0) return 0.55f;
            return 1.0f;
        }

        public static string RoadTerrainWorkLabel(WorldData w, int a, int b)
        {
            if (IsMountainRoadSegment(w, a, b)) return "开山筑栈道";
            if (w != null && (uint)a < (uint)w.Count && (uint)b < (uint)w.Count &&
                (Math.Abs(w.Elevation[a] - w.Elevation[b]) >= 110.0 || Math.Max(w.Elevation[a], w.Elevation[b]) >= 450.0))
                return "丘陵整道";
            return "平原铺路";
        }

        static bool ClearReach(WorldData w, double x, double y, double dx, double dy)
        {
            // Follow the signed bank distance; smaller steps near a narrow reach prevent
            // jumping across a surveyed channel whose entire width fits within one land tile.
            double length = Math.Max(.001, Math.Sqrt(dx * dx + dy * dy));
            for (double t = 0; ; )
            {
                double px = x + t * dx;
                px -= Math.Floor(px / w.Width) * w.Width;
                float gx = Math.Min(w.Width - .00025f, (float)px);
                float gy = Math.Max(0, Math.Min(w.Height - .00025f, (float)(y + t * dy)));
                int tile = (int)gy * w.Width + (int)gx;
                float bank = RiverBank(w, tile, gx, gy);
                if (bank <= .006f) return false;
                if (t >= 1) return true;
                t = Math.Min(1, t + Math.Min(.25, Math.Max(.001, .4 * bank / length)));
            }
        }

        public static void FoundOpeningVillages(EmpireWorld core)
        {
            if (!ReferenceEquals(core, EmpireWorld.Current)) throw new InvalidOperationException("Activate the opening world first.");
            var map = core.Map;
            foreach (var city in core.Cities)
            {
                if (!city.Alive || city.Id % 5 != 0 || !RoadTile(map, city.Tile)) continue;
                var reached = new HashSet<int> { city.Tile };
                var open = new Queue<int>();
                var options = new List<int>();
                var frontier = new HashSet<int>();
                open.Enqueue(city.Tile);
                while (open.Count > 0)
                {
                    int tile = open.Dequeue();
                    for (int edge = 0; edge < 4; edge++)
                    {
                        int n = map.Neighbor(tile, edge);
                        // WorldOps.ClaimTile requires true shared-edge contact with an owned tile.
                        if (n < 0 || reached.Contains(n) || (core.TileCity[n] >= 0 && core.TileCity[n] != city.Id) || !RoadTile(map, n) ||
                            !RoadEdge(map, tile, n)) continue;
                        if (core.TileCity[n] < 0)
                        {
                            if (core.Settleable(n) && map.Water[n] == WaterKind.Land && core.Distance(city.Tile, n) >= 1.8f &&
                                frontier.Add(n)) options.Add(n);
                            continue;
                        }
                        reached.Add(n); open.Enqueue(n);
                        if (map.Water[n] == WaterKind.Land && core.Settleable(n) && core.Distance(city.Tile, n) >= 1.3f)
                            options.Add(n);
                    }
                }
                options.Sort((a, b) => {
                    int priority = frontier.Contains(b).CompareTo(frontier.Contains(a));
                    if (priority != 0) return priority;
                    float scoreA = EmpireBootstrap.SiteScore(core, a), scoreB = EmpireBootstrap.SiteScore(core, b);
                    int order = scoreB.CompareTo(scoreA);
                    return order != 0 ? order : a.CompareTo(b);
                });
                foreach (int candidate in options)
                {
                    if (RuralSettlementSystem.At(candidate % map.Width, candidate / map.Width) != null ||
                        !TryFooting(map, candidate, true, out _)) continue;
                    // Found the anchored, saveable rural settlement before extending its
                    // parent city's territory. All eligibility checks have already passed.
                    var record = RuralSettlementSystem.Add(candidate % map.Width, candidate / map.Width, false, 0, false);
                    if (core.TileCity[candidate] < 0) WorldOps.ClaimTile(core, city, candidate);
                    RuralSettlementSystem.Label(record); // Persist its culture's opening name once, while this world is active.
                    break;
                }
            }
        }
    }
}
