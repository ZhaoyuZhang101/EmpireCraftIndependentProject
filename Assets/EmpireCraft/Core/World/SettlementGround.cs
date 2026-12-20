using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Shared by opening settlement placement and the map presenter. Coordinates are
    // geographic radians. Distances queried from FlatRiverCurves are meridional tiles.
    public static class SettlementGround
    {
        public const double MetreInTiles = .017;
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
                double metres = Math.Min(MetreInTiles, .43 * cos / halfEast) * (size == 0 ? 1 : size == 1 ? .72 : .48);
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

        // A four-way grid search prices every staircase between two points the same, so on even
        // ground it returns an arbitrary one: usually a long straight run and a single right-angle turn.
        // Replace each stretch with the staircase that follows the straight line between its ends
        // whenever that is still buildable road and costs no more than the searched route (within
        // tolerance). Detours around relief, rivers and towards existing roads therefore survive.
        public static int[] StraightenRoad(WorldData w, int[] tiles, double tolerance = .03, int reach = 24)
        {
            if (w == null || tiles == null || tiles.Length < 3) return tiles;
            var result = new List<int>(tiles.Length) { tiles[0] };
            var line = new List<int>();
            int i = 0;
            while (i < tiles.Length - 1)
            {
                int best = i + 1;
                List<int> bestLine = null;
                double searched = 0;
                for (int j = i + 1; j < tiles.Length && j <= i + reach; j++)
                {
                    searched += StepCost(w, tiles[j - 1], tiles[j]);
                    if (j < i + 2 || !GridLine(w, tiles[i], tiles[j], line)) continue;
                    double cost = 0;
                    bool valid = true;
                    for (int k = 1; k < line.Count && valid; k++)
                    {
                        if (!RoadTile(w, line[k]) || !RoadEdge(w, line[k - 1], line[k])) valid = false;
                        else cost += StepCost(w, line[k - 1], line[k]);
                    }
                    if (valid && cost <= searched * (1 + tolerance) + 1e-9) { best = j; bestLine = new List<int>(line); }
                }
                if (bestLine == null) result.Add(tiles[best]);
                else for (int k = 1; k < bestLine.Count; k++) result.Add(bestLine[k]);
                i = best;
            }
            return result.ToArray();
        }

        static double StepCost(WorldData w, int a, int b)
        {
            bool existing = (w.Buildings[a] == Structure.Road || w.Buildings[a] == Structure.Bridge) &&
                            (w.Buildings[b] == Structure.Road || w.Buildings[b] == Structure.Bridge);
            return (existing ? 0.78 : 1.25) * RoadTerrainCost(w, a, b);
        }

        // The four-connected cells crossed by the straight segment between two cell centres, in order
        // (longitude wraps; a tie at a cell corner steps east-west first).
        static bool GridLine(WorldData w, int from, int to, List<int> cells)
        {
            cells.Clear();
            int x = from % w.Width, y = from / w.Width;
            int dx = to % w.Width - x, dy = to / w.Width - y;
            if (dx > w.Width / 2) dx -= w.Width;
            if (dx < -w.Width / 2) dx += w.Width;
            int nx = Math.Abs(dx), ny = Math.Abs(dy), sx = Math.Sign(dx), sy = Math.Sign(dy);
            if (nx + ny > 4 * 24) return false;
            cells.Add(from);
            for (int ix = 0, iy = 0; ix < nx || iy < ny;)
            {
                // Compare the next vertical and horizontal crossings: (1+2ix)/nx against (1+2iy)/ny.
                if (iy >= ny || ix < nx && (1 + 2 * ix) * ny <= (1 + 2 * iy) * nx) { x = FMath.Wrap(x + sx, w.Width); ix++; }
                else { y += sy; iy++; }
                if (y < 0 || y >= w.Height) return false;
                cells.Add(y * w.Width + x);
            }
            return true;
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
            var survey = new SettlementSpacing.OpeningSurvey(core);
            var promised = new HashSet<int>();
            var planned = new List<(City Owner, int Original, List<int> Options)>();
            var units = map.NaturalProvinces;
            bool districts = units != null && map.Preset != TerrainPreset.Earth;
            if (units != null && RuralSettlementSystem.Fixed) return;
            int cohort = districts ? 1 : 5;
            // Give every capital first choice before a large city gets a
            // second parcel. Historical Earth retains its original frequency.
            int rounds = districts ? 3 : 1;
            for(int round=0; round<rounds; round++)
            {
                planned.Clear();
                for (int first = 0; first < core.Cities.Count; first += cohort)
                {
                    int end = Math.Min(first + cohort, core.Cities.Count);
                    for (int i = first; i < end; i++)
                    {
                        var city = core.Cities[i];
                        if (!city.Alive || !RoadTile(map,city.Tile)) continue;
                        if (units != null)
                        {
                            int count = ProvinceSettlementSystem.SlotsUsed(city);
                            int target = districts ? 1 + (city.Population >= 3000 ? 1 : 0) + (city.Population >= 6000 ? 1 : 0) : 1;
                            if (count >= target || count != round || city.HasOccupiedZones() || city.Realm.HasEnemies()) continue;
                        }
                        if(TryFound(city))break;
                    }
                }
                BuildPromisedFields();
            }

            void BuildPromisedFields()
            {
                // Improve the chosen fields without stealing a later village's
                // only viable parcel. Never revisit an existing settlement.
                foreach (var (city,original,options) in planned)
                {
                    survey.Occupied.Remove(original);
                    if (map.NaturalProvinces != null && core.TileCity[original] < 0)
                        promised.Remove(map.NaturalProvinces.ProvinceAt(original));
                    int selected = OpeningField(core,original,options,survey,promised);
                    if (core.TileCity[selected] < 0) WorldOps.ClaimTile(core,city,selected);
                    survey.Occupied.Add(selected);
                    if(units != null)
                    {
                        var seat = ProvinceSettlementSystem.FoundSubordinateInCapital(core,city,selected,out _,
                            SubordinateSettlementStage.Village);
                        if(seat == null) survey.Occupied.Remove(selected);
                    }
                    else
                    {
                        var record = RuralSettlementSystem.Add(selected % map.Width,selected / map.Width,false,0,false);
                        ProvincialEconomy.Assign(core,record);
                        RuralSettlementSystem.Label(record);
                    }
                }
            }

            bool TryFound(City city)
            {
                var seated = new HashSet<int>();
                if (units != null)
                {
                    seated.Add(units.ProvinceAt(city.Tile));
                    foreach (var v in RuralSettlementSystem.InCity(city))
                        if (!v.fort && !v.cleared) seated.Add(ProvinceSettlementSystem.ProvinceIdOf(core,v));
                }
                bool mayExtend = units == null || CityExpansionPatch.CanExtendProvince(city);
                var reached = new HashSet<int> { city.Tile };
                var distance = new Dictionary<int,int> { [city.Tile]=0 };
                var open = new Queue<int>();
                var options = new List<int>();
                var frontier = new HashSet<int>();
                open.Enqueue(city.Tile);
                while (open.Count > 0)
                {
                    int tile = open.Dequeue();
                    if (units != null && distance[tile] >= 14) continue;
                    for (int edge = 0; edge < 4; edge++)
                    {
                        int n = map.Neighbor(tile, edge);
                        // WorldOps.ClaimTile requires true shared-edge contact with an owned tile.
                        // Roads can traverse high mountain passes. Families
                        // founding a village must also survive the walk.
                        if (n < 0 || reached.Contains(n) || (core.TileCity[n] >= 0 && core.TileCity[n] != city.Id) ||
                            !map.Habitable(n) || !RoadTile(map,n) || !RoadEdge(map,tile,n)) continue;
                        if (core.TileCity[n] < 0)
                        {
                            if (mayExtend && core.Settleable(n) && map.Water[n] == WaterKind.Land && core.Distance(city.Tile, n) >= 1.8f &&
                                (map.NaturalProvinces == null || !promised.Contains(map.NaturalProvinces.ProvinceAt(n))) &&
                                WorldOps.ProvinceObstacle(core, n, city) == null &&
                                frontier.Add(n)) options.Add(n);
                            continue;
                        }
                        reached.Add(n); open.Enqueue(n);
                        distance[n]=distance[tile]+1;
                        if (units != null && seated.Contains(units.ProvinceAt(n))) continue;
                        if (map.Water[n] == WaterKind.Land && core.Settleable(n) && core.Distance(city.Tile, n) >= 1.3f)
                            options.Add(n);
                    }
                }
                options.Sort((a, b) => {
                    // A provincial city already has a hinterland; site its village there when possible.
                    int priority = map.NaturalProvinces == null ? frontier.Contains(b).CompareTo(frontier.Contains(a)) :
                        frontier.Contains(a).CompareTo(frontier.Contains(b));
                    if (priority != 0) return priority;
                    float scoreA = EmpireBootstrap.SiteScore(core, a), scoreB = EmpireBootstrap.SiteScore(core, b);
                    int order = scoreB.CompareTo(scoreA);
                    return order != 0 ? order : a.CompareTo(b);
                });
                int selected = -1, province = -1;
                float equivalent = 0;
                foreach (int candidate in options)
                {
                    if (province > 0 && (map.NaturalProvinces.ProvinceAt(candidate) != province ||
                        EmpireBootstrap.SiteScore(core, candidate) < equivalent)) continue;
                    if (!survey.Farm(candidate,out bool tight,out _)) continue;
                    if (!tight) { selected = candidate; break; }
                    if (selected >= 0) continue;
                    // A narrow farm is still a valid fallback. Only trade it for
                    // equally productive land under the same provincial title.
                    selected = candidate;
                    province = map.NaturalProvinces?.ProvinceAt(candidate) ?? 0;
                    if (province <= 0) break;
                    equivalent = EmpireBootstrap.SiteScore(core, candidate) * .75f;
                }
                // A small capital province may end before its first viable
                // farm plot. Survey inland as well as the entry tile.
                if (selected < 0 && units != null &&
                    ProvinceSettlementSystem.TryFrontierPlot(core,city,out var walk,survey,promised))
                {
                    selected=walk[walk.Length-1];
                    // This plot was independently reached within 18 steps.
                    // Do not walk another four steps beyond the journey budget.
                    options.Clear();
                }
                if (selected < 0) return false;
                if (core.TileCity[selected] < 0)
                {
                    if (map.NaturalProvinces == null) WorldOps.ClaimTile(core,city,selected);
                    else promised.Add(map.NaturalProvinces.ProvinceAt(selected));
                }
                survey.Occupied.Add(selected);
                planned.Add((city,selected,options));
                return true;
            }
        }

        // Stay in the original city's hinterland. Only a village that
        // already needs one frontier province may compare free adjoining
        // provinces. Secure just one of them, and only after its survey.
        static int OpeningField(EmpireWorld core, int original, List<int> options,
            SettlementSpacing.OpeningSurvey survey, HashSet<int> promised)
        {
            var map = core.Map;
            var units = map.NaturalProvinces;
            int province = units?.ProvinceAt(original) ?? 0, owner = core.TileCity[original];
            if (province <= 0 ||
                !survey.Farm(original,out _,out double room) ||
                room >= SettlementSpacing.FarmBelt) return original;
            bool arable = ProvincialEconomy.Survey(core,original,province) == CountryTrade.Grain;
            int best = original;
            float quality = EmpireBootstrap.SiteScore(core,original);
            float minimum = Math.Max(0,quality*.40f);
            double originalRoom = room;
            var seen = new HashSet<int>();
            var open = new Queue<(int Tile,int Depth)>();
            // A city's own reachable land was already walked. The frontier
            // options are entry points. Walk up to four edges inland there.
            foreach (int tile in options)
            {
                if (core.TileCity[tile] != owner || promised.Contains(units.ProvinceAt(tile))) continue;
                if (seen.Add(tile)) open.Enqueue((tile,0));
            }
            while (open.Count > 0)
            {
                var (tile,depth) = open.Dequeue();
                int holding = units.ProvinceAt(tile);
                if (owner < 0 && depth < 4)
                {
                    for (int d = 0; d < 4; d++)
                    {
                        int n = map.Neighbor(tile,d);
                        if (n < 0 || core.TileCity[n] >= 0 || units.ProvinceAt(n) != holding || seen.Contains(n) ||
                            !map.Habitable(n) || !RoadTile(map,n) || !RoadEdge(map,tile,n)) continue;
                        seen.Add(n);
                        open.Enqueue((n,depth+1));
                    }
                }
                if (tile == original || map.Buildings[tile] != Structure.None) continue;
                float score = EmpireBootstrap.SiteScore(core,tile);
                if (score < minimum || !survey.Farm(tile,out _,out double gap) || gap < originalRoom) continue;
                // Keep productive fields. On comparably spacious plots a
                // viable crop is worth a little more than a change of holding.
                bool crop = ProvincialEconomy.Survey(core,tile,holding) == CountryTrade.Grain;
                if (arable && !crop) continue;
                if (holding != province) gap -= 3;
                if (gap >= 48 && !arable && crop) gap += 5;
                if (gap < room || gap == room && (best == original || score <= quality)) continue;
                best = tile;
                room = gap;
                quality = score;
            }
            return best;
        }

        /// <summary>
        /// Drives authentic urban-suburban co-evolution as a city grows:
        ///   1) Metropolis Urban Annexation (撤村并区): Once a city enters the Modern Metropolis era, any friendly
        ///      inner-ring village within ~2.75 tiles is absorbed directly into the continuous modern urban fabric
        ///      (conserving all tracked suburban population & stockpiles).
        ///   2) Dynamic Suburban Village Emergence (随城市发展不断涌现新郊区村庄): As a city expands across eras
        ///      (Era 2 -> 2 villages, Era 3 -> 3 villages, Modern Metropolis -> 4 outer satellite villages/towns beyond
        ///      the modern ring expressway at 3.25..8.5 tiles), new dry, road-reachable suburban villages emerge on
        ///      multiple compass flanks around the city and receive out-migrants from the crowded urban core.
        /// Returns the number of settlements annexed + newly founded.
        /// </summary>
        public static int SyncSuburbanEvolution(
            EmpireWorld core, City city, int urbanExpansionTier, bool isModernMetropolis,
            List<string> annexedNames = null, int maxFoundPerCall = 2)
        {
            if (core == null || !ReferenceEquals(core, EmpireWorld.Current) || city == null || !city.Alive || city.HasPioneerFrontier) return 0;
            if (RuralSettlementSystem.Fixed || city.HasOccupiedZones() || city.Realm == null || city.Realm.HasEnemies() ||
                OverlandEconomyDirector.IsCityUnderAttack(core, city)) return 0;
            var map = core.Map;
            if (map == null || !RoadTile(map, city.Tile)) return 0;

            int changes = 0;

            // 1) Annex nearby friendly inner-ring villages into the sprawling modern metropolis
            if (isModernMetropolis)
            {
                const float annexTiles = 3.25f;
                var all = RuralSettlementSystem.Save();
                for (int i = 0; i < all.Count; i++)
                {
                    var r = all[i];
                    if (r == null || r.id <= 0 || r.fort || r.cleared || r.ruined_at >= 0d) continue;
                    if ((uint)r.x >= (uint)map.Width || (uint)r.y >= (uint)map.Height) continue;
                    int rTile = map.Index(r.x, r.y);
                    var owner = core.CityAt(rTile);
                    if (owner != city) continue;
                    if (core.Distance(city.Tile, rTile) > annexTiles) continue;

                    if (ProvinceSettlementSystem.Incorporate(city,r,annexedNames)) changes++;
                }
            }

            // 2) Dynamically found outer suburban villages as the city grows in scale & era
            int targetCount = isModernMetropolis ? 4 : urbanExpansionTier >= 2 ? 3 : urbanExpansionTier >= 1 ? 2 : 0;
            if (targetCount <= 0 || maxFoundPerCall <= 0) return changes;

            float minDist = isModernMetropolis ? 3.85f : urbanExpansionTier >= 2 ? 2.35f : 1.95f;
            float maxDist = isModernMetropolis ? 9.0f : urbanExpansionTier >= 2 ? 6.5f : 5.2f;

            var existingOwned = new List<RuralSettlement>();
            foreach (var r in RuralSettlementSystem.InCity(city))
                if (r != null && !r.fort && !r.cleared && r.ruined_at < 0d) existingOwned.Add(r);

            int toFound = Math.Min(maxFoundPerCall, targetCount - existingOwned.Count);
            if (toFound <= 0) return changes;

            // Collect all living settlements on the map for clean separation checks
            var allRural = RuralSettlementSystem.Save();

            // Provincial surveys may use the city's existing hinterland and one bordering
            // province. A road to a distant village must not annex every province along it.
            var provinces = map.NaturalProvinces;
            bool mayExtend = provinces == null || CityExpansionPatch.CanExtendProvince(city);
            var occupied = new HashSet<int>();
            if (provinces != null)
            {
                occupied.Add(provinces.ProvinceAt(city.Tile));
                foreach (var s in RuralSettlementSystem.InCity(city))
                    if (!s.fort && !s.cleared) occupied.Add(ProvinceSettlementSystem.ProvinceIdOf(core,s));
                toFound = Math.Min(toFound,ProvinceSettlementSystem.DependencyLimit - ProvinceSettlementSystem.SlotsUsed(city));
                if (toFound <= 0) return changes;
            }
            var parent = new Dictionary<int, int> { [city.Tile] = -1 };
            var open = new Queue<int>();
            var candidates = new List<int>();
            open.Enqueue(city.Tile);
            while (open.Count > 0)
            {
                int tile = open.Dequeue();
                for (int edge = 0; edge < 4; edge++)
                {
                    int n = map.Neighbor(tile, edge);
                    if (n < 0 || parent.ContainsKey(n)) continue;
                    int ownerId = core.TileCity[n];
                    if (ownerId >= 0 && ownerId != city.Id) continue;
                    if (ownerId < 0 && provinces != null)
                    {
                        if (!mayExtend) continue;
                        if (core.TileCity[tile] < 0)
                        {
                            if (provinces.ProvinceAt(tile) != provinces.ProvinceAt(n)) continue;
                        }
                        else if (!CityExpansionPatch.CanClaimZone(city, core.CellAt(n))) continue;
                    }
                    if (ownerId < 0 && (!core.Claimable(n) || WorldOps.ProvinceObstacle(core, n, city) != null)) continue;
                    if (!RoadTile(map, n) || !RoadEdge(map, tile, n)) continue;
                    float dist = core.Distance(city.Tile, n);
                    if (dist > maxDist) continue;
                    parent[n] = tile;
                    open.Enqueue(n);
                    if (dist >= minDist && map.Water[n] == WaterKind.Land && core.Settleable(n))
                        candidates.Add(n);
                }
            }

            if (candidates.Count == 0) return changes;
            int cx = city.Tile % map.Width, cy = city.Tile / map.Width;

            for (int f = 0; f < toFound; f++)
            {
                int bestTile = -1;
                float bestScore = float.NegativeInfinity;
                for (int ci = 0; ci < candidates.Count; ci++)
                {
                    int cand = candidates[ci];
                    if (!mayExtend && core.TileCity[cand] < 0) continue;
                    if (provinces != null && (occupied.Contains(provinces.ProvinceAt(cand)) ||
                        ProvinceSettlementSystem.IsIncorporated(city,provinces.ProvinceAt(cand)))) continue;
                    int tx = cand % map.Width, ty = cand / map.Width;
                    if (RuralSettlementSystem.At(tx, ty) != null) continue;

                    // Keep clean spacing from every other rural village/town and every other city
                    bool crowded = false;
                    for (int ri = 0; ri < allRural.Count; ri++)
                    {
                        var r = allRural[ri];
                        if (r == null || r.cleared || r.ruined_at >= 0d) continue;
                        if (core.Distance(cand, map.Index(r.x, r.y)) < 2.25f) { crowded = true; break; }
                    }
                    if (crowded) continue;
                    for (int k = 0; k < core.Cities.Count; k++)
                    {
                        var oc = core.Cities[k];
                        if (oc == null || !oc.Alive || oc.Id == city.Id) continue;
                        if (core.Distance(cand, oc.Tile) < 3.0f) { crowded = true; break; }
                    }
                    if (crowded) continue;
                    if (!SettlementSpacing.Village(core, cand, SubordinateSettlementStage.Village, city.Id)) continue;

                    float dist = core.Distance(city.Tile, cand);
                    float idealDist = isModernMetropolis ? 4.8f : 3.4f;
                    float distScore = -Math.Abs(dist - idealDist) * 1.4f;

                    // Encourage new suburban villages to spread around different compass flanks of the city
                    double ang = Math.Atan2(ty - cy, tx - cx);
                    float minAngSep = (float)Math.PI;
                    for (int ei = 0; ei < existingOwned.Count; ei++)
                    {
                        var e = existingOwned[ei];
                        double ea = Math.Atan2(e.y - cy, e.x - cx);
                        double diff = Math.Abs(ang - ea);
                        if (diff > Math.PI) diff = 2.0 * Math.PI - diff;
                        if (diff < minAngSep) minAngSep = (float)diff;
                    }
                    float spreadScore = existingOwned.Count > 0 ? minAngSep * 3.5f : 0f;
                    float siteScore = EmpireBootstrap.SiteScore(core, cand) * 0.4f;
                    float total = siteScore + distScore + spreadScore;
                    if (total > bestScore) { bestScore = total; bestTile = cand; }
                }

                if (bestTile < 0) break;
                if (provinces != null && core.TileCity[bestTile] < 0)
                {
                    WorldOps.ClaimTile(core, city, bestTile);
                    mayExtend = false;
                }
                else if (core.TileCity[bestTile] < 0)
                {
                    // Unpartitioned legacy maps still need the individual cells of the corridor.
                    var chain = new List<int>();
                    int cur = bestTile;
                    while (cur >= 0 && core.TileCity[cur] < 0)
                    {
                        chain.Add(cur);
                        if (!parent.TryGetValue(cur, out cur)) break;
                    }
                    for (int ci = chain.Count - 1; ci >= 0; ci--)
                    {
                        int stepTile = chain[ci];
                        if (core.TileCity[stepTile] < 0 && core.Claimable(stepTile))
                            WorldOps.ClaimTile(core, city, stepTile);
                    }
                }
                if (core.TileCity[bestTile] != city.Id) continue;
                var rec = ProvinceSettlementSystem.FoundSubordinateInCapital(core,city,bestTile,out _);
                if (rec == null) break;
                if (provinces != null) occupied.Add(provinces.ProvinceAt(bestTile));
                existingOwned.Add(rec);
                allRural.Add(rec);
                changes++;
            }

            return changes;
        }
    }
}
