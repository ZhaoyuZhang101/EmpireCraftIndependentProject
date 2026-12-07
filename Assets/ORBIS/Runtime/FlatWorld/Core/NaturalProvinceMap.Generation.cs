using System;
using System.Collections.Generic;
using System.Threading;

namespace Orbis.Flat
{
    public sealed partial class NaturalProvinceMap
    {
        static int Bed(int sample) => unchecked((short)sample);
        static int Crest(int sample) => (sample >> 16) & 15;
        static int Channel(int sample) => (sample >> 20) & 7;
        static bool IsRiverTile(int sample) => Channel(sample) != 0;
        static bool IsCrestTile(int sample) => Crest(sample) >= 5;
        static bool StrongBarrier(int sample) => Channel(sample) != 0 || Crest(sample) >= 5;

        // When FlatRiverCurves provides exact meandering/surveyed polylines, river edges are cut
        // directly along those visual river curves instead of lagging behind the coarse D8 cells.
        static bool HasVisualRiverCurve(WorldData world, int tile)
        {
            var curves = world.Facts?.RiverCurves;
            if (curves == null || curves.SegmentCount == 0) return false;
            if (curves.HasSurvey) return true;
            var hw = world.Facts.HalfWidth;
            return hw != null && hw[tile] >= .01f;
        }

        bool IsFallbackRiver(WorldData world, int tile) =>
            IsRiverTile(terrain[tile]) && !HasVisualRiverCurve(world, tile);

        bool IsBarrierTile(WorldData world, int tile) =>
            IsCrestTile(terrain[tile]) || IsFallbackRiver(world, tile);

        // Hard natural geography edge between two land tiles: a river curve running between
        // their tile centres or a steep escarpment/cliff. Provinces never cross these edges.
        static bool CrossesHardEdge(WorldData world, int tile, int next) =>
            Math.Abs(world.Elevation[tile] - world.Elevation[next]) >= CliffMeters ||
            RiverCurveCrossing(world, tile, next) != 0;

        // True when assigning a tile to targetId would put targetId on BOTH banks of a river
        // (either across an exact visual river curve or across a fallback grid river cell).
        bool CrossesOppositeRiverBank(WorldData world, int tile, int targetId)
        {
            if (targetId <= 0 || terrain[tile] == 0 || IsFallbackRiver(world, tile)) return false;
            for (int d = 0; d < 4; d++)
            {
                int adj = world.Neighbor(tile, d);
                if (adj < 0) continue;
                bool crossTA = RiverCurveCrossing(world, tile, adj) != 0;
                if (labels[adj] == targetId && crossTA) return true;
                int opp = world.Neighbor(adj, d);
                // Prevent wrapping around a headwater in either expansion order to claim both sides
                // of a visual river crossing separated by a single riverbank tile (stranding an enclave).
                if (opp >= 0 && labels[opp] == targetId && (crossTA != (RiverCurveCrossing(world, adj, opp) != 0)))
                    return true;
                if (!IsFallbackRiver(world, adj)) continue;
                if (opp >= 0 && terrain[opp] != 0 && !IsFallbackRiver(world, opp) && labels[opp] == targetId) return true;
                // Guard diagonal river staircases: if two dry banks touch a river tile on orthogonal
                // sides and the shared corner is also river/water, they are on opposite banks.
                int p0 = d < 2 ? 2 : 0, p1 = d < 2 ? 3 : 1;
                for (int k = 0; k < 2; k++)
                {
                    int pd = k == 0 ? p0 : p1;
                    int side = world.Neighbor(adj, pd);
                    if (side < 0 || terrain[side] == 0 || IsFallbackRiver(world, side) || labels[side] != targetId) continue;
                    int corner = world.Neighbor(tile, pd);
                    if (corner < 0 || terrain[corner] == 0 || IsFallbackRiver(world, corner)) return true;
                }
            }
            return false;
        }

        // True when assigning non-barrier tile to targetId would place targetId on BOTH banks of
        // a river (including around headwaters or diagonal river bends) or both flanks of a ridge.
        bool CrossesOppositeBank(WorldData world, int tile, int targetId)
        {
            if (CrossesOppositeRiverBank(world, tile, targetId)) return true;
            if (targetId <= 0 || IsBarrierTile(world, tile)) return false;
            for (int d = 0; d < 4; d++)
            {
                int adj = world.Neighbor(tile, d);
                if (adj < 0) continue;
                if (labels[adj] == targetId && CrossesHardEdge(world, tile, adj)) return true;
                int adjSample = terrain[adj];
                if (!IsCrestTile(adjSample)) continue;
                int opp = world.Neighbor(adj, d);
                if (opp >= 0 && !IsBarrierTile(world, opp) && labels[opp] == targetId) return true;
            }
            return false;
        }

        bool MergeCrossesOppositeRiverBank(WorldData world, List<int> cells, int targetId)
        {
            for (int i = 0; i < cells.Count; i++)
                if (CrossesOppositeRiverBank(world, cells[i], targetId)) return true;
            return false;
        }

        bool MergeCrossesOppositeBank(WorldData world, List<int> cells, int targetId)
        {
            for (int i = 0; i < cells.Count; i++)
                if (CrossesOppositeBank(world, cells[i], targetId)) return true;
            return false;
        }

        static int Signature(WorldData world, int tile)
        {
            var water = world.Water[tile];
            if (water != WaterKind.Land && water != WaterKind.River) return 0;
            int height = world.Elevation[tile];
            int x = tile % world.Width, y = tile / world.Width;
            // Measure ridge drop across orthogonal and diagonal axes, plus strictly-higher
            // 2-tile broad ridge spines. Flat plateaus (equal elevations) and ocean-facing
            // cliffs retain their own elevation-step costs instead of splitting flat terraces.
            int Drop(int dx, int dy)
            {
                int n = world.Index(x + dx, y + dy);
                if (n < 0 || FlatTerrainAnalysis.AreaWater(world.Water[n])) return 0;
                int d1 = height - world.Elevation[n];
                if (d1 > 0 && d1 < 220)
                {
                    int n2 = world.Index(x + dx * 2, y + dy * 2);
                    if (n2 >= 0 && !FlatTerrainAnalysis.AreaWater(world.Water[n2]))
                        d1 = Math.Max(d1, height - world.Elevation[n2]);
                }
                return d1;
            }
            int ortho = Math.Max(Math.Min(Drop(-1, 0), Drop(1, 0)), Math.Min(Drop(0, -1), Drop(0, 1)));
            int diag = Math.Max(Math.Min(Drop(-1, -1), Drop(1, 1)), Math.Min(Drop(-1, 1), Drop(1, -1))) * 85 / 100;
            int crest = Math.Max(ortho, diag);
            int channel = 0;
            if (water == WaterKind.River)
            {
                float flow = world.Runoff[tile], threshold = FlatTerrainAnalysis.RiverThreshold(world);
                channel = flow > threshold * 8 ? 3 : flow > threshold * 2 ? 2 : 1;
            }
            return 0x1000000 | channel << 20 | FMath.Clamp(crest / 100, 0, 15) << 16 | unchecked((ushort)height);
        }

        // Ephemeral terrain/hydrology workspace used during Partition so natural boundaries
        // lock onto real drainage divides, valley floors, mountain ridges and river banks.
        sealed class PartitionContext
        {
            internal readonly int[] Basins;       // Terminal drainage sink per tile (full build only)
            internal readonly bool[] OnDivide;    // True when tile sits directly on a major watershed divide
            internal readonly Dictionary<int, (float X, float Y, float Z)> SeedDirs = new Dictionary<int, (float, float, float)>();

            internal PartitionContext(int[] basins, bool[] onDivide)
            {
                Basins = basins;
                OnDivide = onDivide;
            }
        }

        static int TraceSinkLocal(WorldData world, int tile)
        {
            int cur = tile;
            for (int step = 0; step < 64; step++)
            {
                int next = world.Downstream[cur];
                if (next < 0 || next == cur) return cur;
                if (FlatTerrainAnalysis.AreaWater(world.Water[next])) return next;
                cur = next;
            }
            return cur;
        }

        static PartitionContext BuildPartitionContext(WorldData world, List<int> cells, CancellationToken cancel)
        {
            if (cells != null) return new PartitionContext(null, null);
            int n = world.Count;
            var basins = new int[n];
            Array.Fill(basins, -1);
            var trail = new List<int>(64);
            for (int i = 0; i < n; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                if (basins[i] >= 0 || FlatTerrainAnalysis.AreaWater(world.Water[i])) continue;
                int ds = world.Downstream[i];
                if (ds < 0) { basins[i] = i; continue; }
                trail.Clear();
                int cur = i;
                int sink = -1;
                for (int step = 0; step < 256; step++)
                {
                    if (basins[cur] >= 0) { sink = basins[cur]; break; }
                    basins[cur] = -2; // In-progress cycle sentinel
                    trail.Add(cur);
                    int next = world.Downstream[cur];
                    if (next < 0 || next == cur) { sink = cur; break; }
                    if (FlatTerrainAnalysis.AreaWater(world.Water[next])) { sink = next; break; }
                    if (basins[next] == -2) { sink = next; break; }
                    cur = next;
                }
                if (sink < 0) sink = cur;
                for (int k = 0; k < trail.Count; k++) basins[trail[k]] = sink;
            }

            var onDivide = new bool[n];
            for (int i = 0; i < n; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                if (FlatTerrainAnalysis.AreaWater(world.Water[i]) || world.Downstream[i] < 0) continue;
                for (int d = 0; d < 4; d++)
                {
                    int nb = world.Neighbor(i, d);
                    if (nb < 0 || FlatTerrainAnalysis.AreaWater(world.Water[nb])) continue;
                    if (WatershedDivideStrength(world, basins, i, nb) >= 220)
                    {
                        onDivide[i] = true;
                        break;
                    }
                }
            }
            return new PartitionContext(basins, onDivide);
        }

        // Returns -1 when tile and next lie directly on the same drainage flow path (valley corridor),
        // 0 when they share a local valley/plain, or a positive barrier cost when separated by a real
        // watershed divide (分水岭) draining into different valleys/basins.
        static int WatershedDivideStrength(WorldData world, int[] basins, int tile, int next)
        {
            int dsA = world.Downstream[tile], dsB = world.Downstream[next];
            if (dsA < 0 || dsB < 0) return 0;
            if (dsA == next || dsB == tile) return -1;
            if (dsA == dsB) return 0;

            // Check whether both drainage paths quickly merge in the same local hollow/tributary.
            Span<int> pathA = stackalloc int[6];
            int lenA = 0, cur = dsA;
            for (int s = 0; s < 6 && cur >= 0; s++)
            {
                pathA[lenA++] = cur;
                if (FlatTerrainAnalysis.AreaWater(world.Water[cur])) break;
                int nxt = world.Downstream[cur];
                if (nxt == cur) break;
                cur = nxt;
            }
            cur = dsB;
            for (int s = 0; s < 6 && cur >= 0; s++)
            {
                for (int k = 0; k < lenA; k++) if (pathA[k] == cur) return 0;
                if (FlatTerrainAnalysis.AreaWater(world.Water[cur])) break;
                int nxt = world.Downstream[cur];
                if (nxt == cur) break;
                cur = nxt;
            }

            int w = world.Width;
            int toX = FlatTerrainAnalysis.WrappedDX(next % w, tile % w, w);
            int toY = next / w - tile / w;
            int fAx = FlatTerrainAnalysis.WrappedDX(dsA % w, tile % w, w), fAy = dsA / w - tile / w;
            int fBx = FlatTerrainAnalysis.WrappedDX(dsB % w, next % w, w), fBy = dsB / w - next / w;
            bool diverges = (fAx * toX + fAy * toY) <= 0 && (fBx * (-toX) + fBy * (-toY)) <= 0;

            int sinkA = basins != null ? basins[tile] : TraceSinkLocal(world, tile);
            int sinkB = basins != null ? basins[next] : TraceSinkLocal(world, next);
            int minElev = Math.Min(world.Elevation[tile], world.Elevation[next]);

            if (sinkA == sinkB)
            {
                // Sub-watershed spur ridge inside one large river basin (only meaningful on elevated ground).
                if (!diverges || minElev < 260) return 0;
                return Math.Min(340, 120 + (minElev - 260) / 4);
            }

            int sdx = FlatTerrainAnalysis.WrappedDX(sinkA % w, sinkB % w, w);
            int sdy = sinkA / w - sinkB / w;
            int sinkDistSq = sdx * sdx + sdy * sdy;
            // Parallel lowland coastal tiles draining straight into adjacent sea cells are not a divide.
            if (!diverges && sinkDistSq < 9 && minElev < 240) return 0;

            int strength = diverges ? 260 : 165;
            if (sinkDistSq >= 16) strength += 95;
            if (minElev > 200) strength += Math.Min(680, (minElev - 200) * 55 / 100);
            return strength;
        }

        static (float X, float Y, float Z) TileUnitDir(WorldData world, int tile)
        {
            double u = (tile % world.Width + .5) / world.Width;
            double v = (tile / world.Width + .5) / world.Height;
            double lon = (u - .5) * (Math.PI * 2.0);
            double lat = (v - .5) * Math.PI;
            double cl = Math.Cos(lat);
            return ((float)(Math.Sin(lon) * cl), (float)Math.Sin(lat), (float)(Math.Cos(lon) * cl));
        }

        static int OrganicEdgeVariation(WorldData world, uint seed, int tile, int next)
        {
            // Spatially coherent 3D spherical micro-variation eliminates ruler-straight grid
            // cuts on uniform plains while keeping zero date-line or polar seams.
            var a = TileUnitDir(world, tile);
            var b = TileUnitDir(world, next);
            double mx = (a.X + b.X) * .5, my = (a.Y + b.Y) * .5, mz = (a.Z + b.Z) * .5;
            double phase = (seed & 1023u) * 0.0061359;
            double wave = Math.Sin(mx * 23.0 + mz * 17.0 + phase)
                        + 0.55 * Math.Sin(my * 31.0 - mx * 19.0 + mz * 29.0 + phase * 1.7);
            int coherent = (int)Math.Round((wave + 1.55) * 10.5);
            uint pair = unchecked((uint)Math.Min(tile, next) * 0x9e3779b9u ^ (uint)Math.Max(tile, next) * 0x85ebca6bu);
            int jitter = (int)(FMath.Hash(seed ^ pair) % 13);
            return coherent + jitter;
        }

        static int BiomeBoundaryCost(WorldData world, int tile, int next)
        {
            if (world.Biomes == null) return 0;
            var ba = world.Biomes[tile];
            var bb = world.Biomes[next];
            if (ba == bb || ba == Biome.Water || bb == Biome.Water) return 0;
            bool majorA = ba == Biome.Desert || ba == Biome.Alpine || ba == Biome.Snow || ba == Biome.Tundra || ba == Biome.Wetland;
            bool majorB = bb == Biome.Desert || bb == Biome.Alpine || bb == Biome.Snow || bb == Biome.Tundra || bb == Biome.Wetland;
            return (majorA || majorB) ? 95 : 42;
        }

        int Edge(WorldData world, int tile, int next, PartitionContext ctx = null)
        {
            int row = tile / geometry.Width;
            int travel = next / geometry.Width == row ? 100 * geometry.Weight[row] / WeightUnit : 100;
            int hA = world.Elevation[tile], hB = world.Elevation[next];
            int dh = Math.Min(2600, Math.Abs(hA - hB));
            int minH = Math.Min(hA, hB), maxH = Math.Max(hA, hB);
            int channelA = Channel(terrain[tile]), channelB = Channel(terrain[next]);
            bool fallA = IsFallbackRiver(world, tile), fallB = IsFallbackRiver(world, next);
            int bank = fallA != fallB ? 360 + 100 * Math.Max(channelA, channelB) : 0;
            bank = Math.Max(bank, RiverCurveCrossing(world, tile, next));

            int divide = WatershedDivideStrength(world, ctx?.Basins, tile, next);
            if (divide < 0 && dh < 250 && bank == 0)
                travel = travel * 78 / 100; // Valley drainage corridor flows smoothly along rivers/valleys
            int divideCost = divide > 0 ? divide : 0;

            // Nonlinear slope + foothill slope-break + high-mountain drag snaps borders onto ridges & mountain feet.
            int slopeCost = dh <= 120 ? dh * 4 / 10 : 48 + (dh - 120) * 9 / 10;
            if (minH < 450 && maxH >= 750) slopeCost += 155;
            if (minH < 1200 && maxH >= 1650) slopeCost += 175;
            if (minH > 900) slopeCost += Math.Min(320, (minH - 900) / 5);

            int crest = 55 * Math.Abs(Crest(terrain[tile]) - Crest(terrain[next]));
            int biome = BiomeBoundaryCost(world, tile, next);
            int variation = OrganicEdgeVariation(world, geometry.Seed, tile, next);
            return travel + variation + slopeCost + crest + bank + divideCost + biome;
        }

        public static bool HasSurveyedRiverCrossing(WorldData world, int tile, int next) =>
            RiverCurveCrossing(world, tile, next) != 0;

        public static bool HasRiverCurveCrossing(WorldData world, int tile, int next) =>
            RiverCurveCrossing(world, tile, next) != 0;

        // Tests whether the line joining two adjacent tile centres intersects any drawn river
        // curve segment in FlatRiverCurves (both WGS84 Earth surveys and procedural meandering curves).
        static int RiverCurveCrossing(WorldData world, int tile, int next)
        {
            var curves = world.Facts?.RiverCurves;
            if (curves == null || curves.SegmentCount == 0 ||
                (curves.TileSegmentCount(tile) == 0 && curves.TileSegmentCount(next) == 0)) return 0;
            var reference = world.WaterReference;
            bool allowSurvey = curves.HasSurvey && reference != null &&
                               reference.MatchesOriginalBed(tile, world.Elevation[tile]) &&
                               reference.MatchesOriginalBed(next, world.Elevation[next]);
            int width = world.Width;
            bool horizontal = tile / width == next / width;
            int first = horizontal ? ((tile % width + 1) % width == next % width ? tile : next) : Math.Min(tile, next);
            double x = first % width + .5, y = first / width + .5;
            int strength = 0;
            for (int end = 0; end < 2; end++)
            {
                int cell = end == 0 ? tile : next;
                int count = curves.TileSegmentCount(cell);
                for (int i = 0; i < count; i++)
                {
                    var segment = curves.TileSegment(cell, i);
                    if (segment.Reach < 0)
                    {
                        if (!allowSurvey) continue;
                    }
                    else if (segment.A.X == segment.B.X && segment.A.Y == segment.B.Y) continue;
                    double ax = segment.A.X - x;
                    if (ax > width * .5) ax -= width;
                    else if (ax < -width * .5) ax += width;
                    double bx = ax + (segment.B.X - segment.A.X), ay = segment.A.Y - y, by = segment.B.Y - y;
                    double a = horizontal ? ay : ax, b = horizontal ? by : bx;
                    if ((a > 0) == (b > 0)) continue;
                    double f = a / (a - b);
                    double along = horizontal ? ax + f * (bx - ax) : ay + f * (by - ay);
                    if (along >= 0 && along < 1)
                    {
                        int s = segment.Reach < 0
                            ? 750 - 30 * ~segment.Reach
                            : 650 + Math.Min(250, (int)(Math.Max(segment.A.Radius, segment.B.Radius) * 1200f));
                        if (s > strength) strength = s;
                    }
                }
            }
            return strength;
        }

        struct Site
        {
            internal int Tile, Score, Weight;
        }

        // Score prospective province heartlands ("因山川置郡"): prefer riverbanks, coastal lowlands,
        // fertile valleys and basin bottoms while strongly avoiding ridges, cliffs and watershed divides.
        int SiteScore(WorldData world, int tile, PartitionContext ctx, out int strataKey)
        {
            int row = tile / geometry.Width, band = row * geometry.Bands / geometry.Height;
            int columns = geometry.Columns[band], x = (tile % geometry.Width + geometry.Phase[band]) % geometry.Width;
            int col = x * columns / geometry.Width;
            strataKey = band * geometry.Width + col;
            uint h = FMath.Hash(geometry.Seed ^ (uint)strataKey ^ 0x23bd74afu);
            double sampleX = (x + .5) * columns / geometry.Width - col;
            double sampleY = (row + .5) * geometry.Bands / geometry.Height - band;
            double dx = sampleX - (.18 + .64 * (h & 65535) / 65535);
            double dy = sampleY - (.18 + .64 * (h >> 16) / 65535);
            int score = (int)(1150 * (dx * dx + dy * dy))
                      + 950 * Crest(terrain[tile])
                      + (IsFallbackRiver(world, tile) ? 1800 : 350) * Channel(terrain[tile]);

            int elev = world.Elevation[tile];
            if (elev > 600) score += (elev - 600) * 6 / 5;
            if (ctx?.OnDivide != null && ctx.OnDivide[tile]) score += 1600;

            bool nearRiver = false, nearShore = false;
            int sumNbElev = 0, nbLand = 0, maxSlope = 0;
            for (int d = 0; d < 4; d++)
            {
                int nb = world.Neighbor(tile, d);
                if (nb < 0) continue;
                var nw = world.Water[nb];
                if (nw == WaterKind.River || RiverCurveCrossing(world, tile, nb) != 0) nearRiver = true;
                else if (FlatTerrainAnalysis.AreaWater(nw)) nearShore = true;
                else
                {
                    int ne = world.Elevation[nb];
                    sumNbElev += ne;
                    nbLand++;
                    int diff = Math.Abs(elev - ne);
                    if (diff > maxSlope) maxSlope = diff;
                }
            }
            if (nearRiver) score -= 900;
            else if (nearShore && elev < 360) score -= 460;
            if (nbLand > 0)
            {
                int meanNb = sumNbElev / nbLand;
                if (elev < meanNb) score -= Math.Min(600, (meanNb - elev) * 3); // Concave valley bottom
            }
            if (maxSlope > 220) score += (maxSlope - 220) * 3;
            float runoff = world.Runoff[tile];
            if (runoff > 0.1f) score -= Math.Min(380, (int)(Math.Sqrt(runoff) * 35f));
            return score;
        }

        // Partition open dry land into barrier-bounded compartments (separated by rivers, surveyed rivers,
        // steep cliffs and mountain crests) so BOTH banks of a river and BOTH flanks of a mountain range
        // receive balanced simultaneous seeds instead of row-major sequential slicing.
        Dictionary<int, int> BuildOpenCompartments(WorldData world, List<int> cells, CancellationToken cancel)
        {
            var compOf = new Dictionary<int, int>();
            int count = cells == null ? labels.Length : cells.Count;
            var queue = new Queue<int>();
            int nextComp = 1;
            for (int i = 0; i < count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int start = cells == null ? i : cells[i];
                if (labels[start] != Open || IsBarrierTile(world, start) || compOf.ContainsKey(start)) continue;
                int cid = nextComp++;
                compOf[start] = cid;
                queue.Enqueue(start);
                while (queue.Count != 0)
                {
                    int t = queue.Dequeue();
                    for (int d = 0; d < 4; d++)
                    {
                        int nb = world.Neighbor(t, d);
                        if (nb < 0 || labels[nb] != Open || IsBarrierTile(world, nb) || compOf.ContainsKey(nb)) continue;
                        if (CrossesHardEdge(world, t, nb)) continue;
                        compOf[nb] = cid;
                        queue.Enqueue(nb);
                    }
                }
            }
            return compOf;
        }

        void SeedProvince(WorldData world, int seedTile, int id, FloodHeap heap, Edit edit, PartitionContext ctx)
        {
            Assign(seedTile, id, edit);
            ctx.SeedDirs[id] = TileUnitDir(world, seedTile);
        }

        // Geographic strata only space prospective centres. All borders are cut by
        // competing shortest paths over actual land edges; rivers, surveyed river lines,
        // steep escarpments, mountain crests and watershed divides form natural geographic divides.
        void Partition(WorldData world, List<int> cells, Edit edit, CancellationToken cancel)
        {
            int count = cells == null ? labels.Length : cells.Count;
            var ctx = BuildPartitionContext(world, cells, cancel);
            var compartments = BuildOpenCompartments(world, cells, cancel);

            // Key candidate sites by (strataKey, compartmentId) so rivers and mountain ranges
            // seed BOTH banks/flanks simultaneously in the primary wave.
            var sites = new Dictionary<long, Site>();
            for (int i = 0; i < count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = cells == null ? i : cells[i];
                if (labels[tile] != Open || IsBarrierTile(world, tile)) continue;
                int score = SiteScore(world, tile, ctx, out int strataKey);
                int cid = compartments.TryGetValue(tile, out int foundCid) ? foundCid : 0;
                long key = ((long)strataKey << 32) | (uint)cid;
                if (!sites.TryGetValue(key, out var site) || score < site.Score || (score == site.Score && tile < site.Tile))
                {
                    site.Tile = tile;
                    site.Score = score;
                }
                site.Weight += WeightOf(tile);
                sites[key] = site;
            }
            var seeds = new List<int>(sites.Count);
            foreach (var site in sites.Values)
                if (site.Weight >= geometry.Target * 2 / 5) seeds.Add(site.Tile);
            seeds.Sort();
            var heap = new FloodHeap();
            int firstId = NextId;
            foreach (int seed in seeds) SeedProvince(world, seed, NewId(), heap, edit, ctx);
            foreach (int seed in seeds) OfferNeighbors(world, seed, labels[seed], 0, heap, edit, barrierPass: false, ctx);
            Grow(world, heap, edit, cancel, barrierPass: false, ctx);

            // Remainder pass: collect unclaimed valleys, narrow river banks and islands into
            // connected basins, seed their best terrain heartlands simultaneously (splitting
            // oversized basins cleanly) rather than slicing them in row-major order.
            SeedRemainingOpenBasins(world, cells, count, heap, edit, cancel, ctx);

            // Prefer an adjoining unit on the SAME bank/flank/valley for a small dry-land fringe.
            // Never merge across a river, surveyed river line, steep cliff or mountain crest.
            for (int id = firstId; id < NextId; id++)
            {
                if ((id & 4095) == 0) cancel.ThrowIfCancellationRequested();
                if (!provinces.TryGetValue(id, out var group) || group.Weight >= geometry.Target * 2 / 5) continue;
                int target = NeighborFor(world, group.Tiles, group.Weight, id, firstId, false, edit, out _, barrierAttach: false, ctx: ctx);
                if (target != 0)
                    while (group.Tiles.Count != 0) Assign(group.Tiles[group.Tiles.Count - 1], target, edit);
            }

            // Polish awkward 1-tile noses on gentle open ground without ever crossing a river, cliff, crest or divide.
            PolishDryBorders(world, cells, count, firstId, edit, cancel, ctx);

            // Stage 2: Attach fallback river beds and mountain crest tiles cleanly to ONE adjacent bank/flank.
            // River tiles only chain to other river tiles (and crests to crests) — never bridging across to dry land.
            var barrierOpen = new List<int>();
            for (int i = 0; i < count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = cells == null ? i : cells[i];
                if (labels[tile] != Open) continue;
                barrierOpen.Add(tile);
                bool tileRiver = IsFallbackRiver(world, tile);
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(tile, d);
                    if (n < 0) continue;
                    edit?.Visited.Add(n);
                    int nid = labels[n];
                    if (nid <= 0 || IsBarrierTile(world, n) || RiverCurveCrossing(world, tile, n) != 0) continue;
                    if (!tileRiver && CrossesOppositeRiverBank(world, tile, nid)) continue;
                    heap.Push(tile, ((long)Edge(world, tile, n, ctx) << 32) | (uint)nid);
                }
            }
            Grow(world, heap, edit, cancel, barrierPass: true, ctx);

            // Any remaining barrier tiles (e.g., all-river islands, wide mountain ranges or edges whose
            // adjacent banks are already at capacity) attach if room exists or form their own barrier unit.
            for (int i = 0; i < barrierOpen.Count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = barrierOpen[i];
                if (labels[tile] != Open) continue;
                int id = NeighborFor(world, new List<int> { tile }, WeightOf(tile), 0, 1, false, edit, out _, barrierAttach: true, ctx: ctx);
                if (id == 0) id = NewId();
                Assign(tile, id, edit);
                OfferNeighbors(world, tile, id, 0, heap, edit, barrierPass: true, ctx);
                Grow(world, heap, edit, cancel, barrierPass: true, ctx);
            }
        }

        void SeedRemainingOpenBasins(WorldData world, List<int> cells, int count, FloodHeap heap, Edit edit, CancellationToken cancel, PartitionContext ctx)
        {
            for (int round = 0; round < 8; round++)
            {
                var visited = new HashSet<int>();
                var extraSeeds = new List<int>();
                for (int i = 0; i < count; i++)
                {
                    if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                    int start = cells == null ? i : cells[i];
                    if (labels[start] != Open || IsBarrierTile(world, start) || !visited.Add(start)) continue;
                    var basin = new List<int> { start };
                    int weight = 0;
                    for (int head = 0; head < basin.Count; head++)
                    {
                        int t = basin[head];
                        weight += WeightOf(t);
                        for (int d = 0; d < 4; d++)
                        {
                            int nb = world.Neighbor(t, d);
                            if (nb < 0 || labels[nb] != Open || IsBarrierTile(world, nb) || CrossesHardEdge(world, t, nb)) continue;
                            if (visited.Add(nb)) basin.Add(nb);
                        }
                    }
                    basin.Sort();
                    int needed = Math.Max(1, (weight + geometry.Target - 1) / geometry.Target);
                    // Pick first seed by best terrain SiteScore, then spread additional seeds by farthest spherical distance.
                    int firstSeed = basin[0], bestScore = int.MaxValue;
                    for (int k = 0; k < basin.Count; k++)
                    {
                        int s = SiteScore(world, basin[k], ctx, out _);
                        if (s < bestScore) { bestScore = s; firstSeed = basin[k]; }
                    }
                    var chosen = new List<int>(needed) { firstSeed };
                    var chosenDirs = new List<(float X, float Y, float Z)>(needed) { TileUnitDir(world, firstSeed) };
                    while (chosen.Count < needed && chosen.Count < basin.Count)
                    {
                        int bestTile = -1;
                        double bestMetric = double.NegativeInfinity;
                        for (int k = 0; k < basin.Count; k++)
                        {
                            int t = basin[k];
                            if (chosen.Contains(t)) continue;
                            var dir = TileUnitDir(world, t);
                            double minChordSq = double.MaxValue;
                            for (int c = 0; c < chosenDirs.Count; c++)
                            {
                                double dx = dir.X - chosenDirs[c].X, dy = dir.Y - chosenDirs[c].Y, dz = dir.Z - chosenDirs[c].Z;
                                double d2 = dx * dx + dy * dy + dz * dz;
                                if (d2 < minChordSq) minChordSq = d2;
                            }
                            double metric = Math.Sqrt(minChordSq) * (geometry.Height / Math.PI) - SiteScore(world, t, ctx, out _) * 0.00025;
                            if (metric > bestMetric) { bestMetric = metric; bestTile = t; }
                        }
                        if (bestTile < 0) break;
                        chosen.Add(bestTile);
                        chosenDirs.Add(TileUnitDir(world, bestTile));
                    }
                    extraSeeds.AddRange(chosen);
                }
                if (extraSeeds.Count == 0) break;
                extraSeeds.Sort();
                foreach (int s in extraSeeds) SeedProvince(world, s, NewId(), heap, edit, ctx);
                foreach (int s in extraSeeds) OfferNeighbors(world, s, labels[s], 0, heap, edit, barrierPass: false, ctx);
                Grow(world, heap, edit, cancel, barrierPass: false, ctx);
            }
            // Final deterministic safety net for any capped single-tile pockets.
            for (int i = 0; i < count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = cells == null ? i : cells[i];
                if (labels[tile] != Open || IsBarrierTile(world, tile)) continue;
                int id = NewId();
                SeedProvince(world, tile, id, heap, edit, ctx);
                OfferNeighbors(world, tile, id, 0, heap, edit, barrierPass: false, ctx);
                Grow(world, heap, edit, cancel, barrierPass: false, ctx);
            }
        }

        void PolishDryBorders(WorldData world, List<int> cells, int count, int firstId, Edit edit, CancellationToken cancel, PartitionContext ctx)
        {
            var seen = new HashSet<int>();
            var bfs = new Queue<int>();
            for (int i = 0; i < count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = cells == null ? i : cells[i];
                int oldId = labels[tile];
                if (oldId < firstId || IsBarrierTile(world, tile)) continue;
                var oldGroup = provinces[oldId];
                int tw = WeightOf(tile);
                if (oldGroup.Tiles.Count <= 2 || oldGroup.Weight - tw < geometry.Target * 2 / 5) continue;

                // Count neighbors belonging to another province across safe non-barrier, non-divide edges.
                int candA = 0, cntA = 0, candB = 0, cntB = 0;
                int safeSame = 0;
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(tile, d);
                    if (n < 0) continue;
                    int nid = labels[n];
                    if (nid == oldId) { safeSame++; continue; }
                    if (nid < firstId || IsBarrierTile(world, n) || CrossesHardEdge(world, tile, n)) continue;
                    if (WatershedDivideStrength(world, ctx?.Basins, tile, n) >= 160) continue;
                    if (nid == candA || candA == 0) { candA = nid; cntA++; }
                    else if (nid == candB || candB == 0) { candB = nid; cntB++; }
                }
                int target = cntA >= 3 ? candA : cntB >= 3 ? candB : 0;
                if (target == 0 || safeSame != 1) continue;
                if (provinces[target].Weight + tw > geometry.Maximum) continue;
                if (CrossesOppositeBank(world, tile, target)) continue;

                // Verify removing tile leaves oldId strictly 4-connected.
                seen.Clear();
                bfs.Clear();
                int root = oldGroup.Tiles[0] == tile ? oldGroup.Tiles[1] : oldGroup.Tiles[0];
                seen.Add(root);
                bfs.Enqueue(root);
                while (bfs.Count != 0)
                {
                    int cur = bfs.Dequeue();
                    for (int d = 0; d < 4; d++)
                    {
                        int n = world.Neighbor(cur, d);
                        if (n >= 0 && n != tile && labels[n] == oldId && seen.Add(n)) bfs.Enqueue(n);
                    }
                }
                if (seen.Count != oldGroup.Tiles.Count - 1) continue;
                Assign(tile, target, edit);
            }
        }

        void OfferNeighbors(WorldData world, int tile, int id, int distance, FloodHeap heap, Edit edit, bool barrierPass, PartitionContext ctx = null)
        {
            bool sourceRiver = IsFallbackRiver(world, tile);
            (float X, float Y, float Z) seedDir = default;
            bool hasSeedDir = !barrierPass && ctx != null && ctx.SeedDirs.TryGetValue(id, out seedDir);
            double radToTiles = geometry.Height / Math.PI;
            for (int d = 0; d < 4; d++)
            {
                int n = world.Neighbor(tile, d);
                if (n < 0) continue;
                edit?.Visited.Add(n);
                if (labels[n] != Open) continue;
                if (barrierPass)
                {
                    // Barrier pass NEVER spills out onto dry non-barrier land, never crosses a visual river curve,
                    // and fallback river tiles only chain along their actual hydrological channel.
                    if (!IsBarrierTile(world, n) || IsFallbackRiver(world, n) != sourceRiver || RiverCurveCrossing(world, tile, n) != 0) continue;
                    if (sourceRiver && world.Downstream[tile] >= 0 && world.Downstream[n] >= 0 &&
                        world.Downstream[tile] != n && world.Downstream[n] != tile) continue;
                }
                else
                {
                    if (IsBarrierTile(world, n) || CrossesHardEdge(world, tile, n)) continue;
                }
                int nextDistance = distance + Edge(world, tile, n, ctx);
                int priorityKey = nextDistance;
                if (hasSeedDir)
                {
                    // Mild true spherical Euclidean tie-breaker turns L1 Manhattan box fronts into
                    // smooth organic fronts on gentle plains while terrain edges still dominate hills/valleys.
                    var nd = TileUnitDir(world, n);
                    double dx = nd.X - seedDir.X, dy = nd.Y - seedDir.Y, dz = nd.Z - seedDir.Z;
                    priorityKey += (int)(Math.Sqrt(dx * dx + dy * dy + dz * dz) * radToTiles * 28.0);
                }
                heap.Push(n, ((long)priorityKey << 32) | (uint)id);
            }
        }

        void Grow(WorldData world, FloodHeap heap, Edit edit, CancellationToken cancel, bool barrierPass, PartitionContext ctx = null)
        {
            int steps = 0;
            while (heap.Count != 0)
            {
                if ((steps++ & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = heap.Pop(out long priority);
                if (labels[tile] != Open) continue;
                int id = unchecked((int)priority);
                if (provinces[id].Weight + WeightOf(tile) > geometry.Maximum) continue;
                if (!barrierPass && CrossesOppositeBank(world, tile, id)) continue;
                if (barrierPass && !IsFallbackRiver(world, tile) && CrossesOppositeRiverBank(world, tile, id)) continue;
                // Offers come only from an already accepted neighbour of the same ID.
                Assign(tile, id, edit);
                int pathDist = (int)(priority >> 32);
                if (!barrierPass && ctx != null && ctx.SeedDirs.TryGetValue(id, out var seedDir))
                {
                    var td = TileUnitDir(world, tile);
                    double dx = td.X - seedDir.X, dy = td.Y - seedDir.Y, dz = td.Z - seedDir.Z;
                    int heuristic = (int)(Math.Sqrt(dx * dx + dy * dy + dz * dz) * (geometry.Height / Math.PI) * 28.0);
                    pathDist = Math.Max(0, pathDist - heuristic);
                }
                OfferNeighbors(world, tile, id, pathDist, heap, edit, barrierPass, ctx);
            }
        }

        struct Contact
        {
            internal int Anchor, LowestCost, TotalCost, Faces;
        }

        int NeighborFor(WorldData world, List<int> cells, int weight, int excluded, int firstId,
                        bool allowFull, Edit edit, out int anchor, bool barrierAttach = false, PartitionContext ctx = null)
        {
            var contacts = new Dictionary<int, Contact>();
            foreach (int tile in cells)
            {
                bool tileRiver = IsFallbackRiver(world, tile);
                bool tileBarrier = IsBarrierTile(world, tile);
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(tile, d);
                    if (n < 0) continue;
                    edit?.Visited.Add(n);
                    int id = labels[n];
                    if (id < firstId || id == excluded || (!allowFull && provinces[id].Weight + weight > geometry.Maximum)) continue;
                    if (RiverCurveCrossing(world, tile, n) != 0) continue;
                    if (!tileRiver && IsFallbackRiver(world, n)) continue;
                    if (!barrierAttach)
                    {
                        if (CrossesHardEdge(world, tile, n)) continue;
                        if (tileRiver != IsFallbackRiver(world, n)) continue;
                        if (!tileBarrier && IsBarrierTile(world, n)) continue;
                    }
                    int cost = Edge(world, tile, n, ctx);
                    if (!contacts.TryGetValue(id, out var entry) || cost < entry.LowestCost || (cost == entry.LowestCost && n < entry.Anchor))
                    {
                        entry.LowestCost = cost;
                        entry.Anchor = n;
                    }
                    entry.Faces++;
                    entry.TotalCost += cost;
                    contacts[id] = entry;
                }
            }
            long best = long.MaxValue;
            int chosen = 0;
            anchor = -1;
            foreach (var pair in contacts)
            {
                if (!barrierAttach && MergeCrossesOppositeBank(world, cells, pair.Key)) continue;
                if (barrierAttach && MergeCrossesOppositeRiverBank(world, cells, pair.Key)) continue;
                var contact = pair.Value;
                int area = provinces[pair.Key].Weight + weight;
                long score = contact.TotalCost / contact.Faces - 25 * Math.Min(8, contact.Faces) +
                             35L * area / geometry.Target + 2L * Math.Max(0, area - geometry.Maximum);
                if (score < best || (score == best && pair.Key < chosen))
                {
                    best = score;
                    chosen = pair.Key;
                    anchor = contact.Anchor;
                }
            }
            return chosen;
        }
    }
}
