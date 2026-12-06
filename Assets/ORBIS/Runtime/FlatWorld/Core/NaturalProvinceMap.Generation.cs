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
        static bool StrongBarrier(int sample) => Channel(sample) != 0 || Crest(sample) >= 5;

        static int Signature(WorldData world, int tile)
        {
            var water = world.Water[tile];
            if (water != WaterKind.Land && water != WaterKind.River) return 0;
            int height = world.Elevation[tile];
            // A crest must fall away on both sides. A flat plateau and an ocean-facing
            // cliff retain their own distinct elevation-step costs.
            int Drop(int direction)
            {
                int n = world.Neighbor(tile, direction);
                return n < 0 || FlatTerrainAnalysis.AreaWater(world.Water[n]) ? 0 : height - world.Elevation[n];
            }
            int crest = Math.Max(Math.Min(Drop(0), Drop(1)), Math.Min(Drop(2), Drop(3)));
            int channel = 0;
            if (water == WaterKind.River)
            {
                float flow = world.Runoff[tile], threshold = FlatTerrainAnalysis.RiverThreshold(world);
                channel = flow > threshold * 8 ? 3 : flow > threshold * 2 ? 2 : 1;
            }
            return 0x1000000 | channel << 20 | FMath.Clamp(crest / 100, 0, 15) << 16 | unchecked((ushort)height);
        }

        int Edge(WorldData world, int tile, int next)
        {
            int row = tile / geometry.Width;
            int travel = next / geometry.Width == row ? 100 * geometry.Weight[row] / WeightUnit : 100;
            int height = Math.Min(2600, Math.Abs(world.Elevation[tile] - world.Elevation[next]));
            int channelA = Channel(terrain[tile]), channelB = Channel(terrain[next]);
            int bank = (channelA == 0) != (channelB == 0) ? 360 + 100 * Math.Max(channelA, channelB) : 0;
            bank = Math.Max(bank, SurveyCrossing(world, tile, next));
            int crest = 38 * Math.Abs(Crest(terrain[tile]) - Crest(terrain[next]));
            uint pair = unchecked((uint)Math.Min(tile, next) * 0x9e3779b9u ^ (uint)Math.Max(tile, next) * 0x85ebca6bu);
            int variation = (int)(FMath.Hash(geometry.Seed ^ pair) % 29);
            return travel + variation + height / 3 + crest + bank;
        }

        // The Earth map draws independently surveyed WGS84 lines, including reaches
        // below a gameplay cell's drainage threshold. Test the actual link between
        // the cell centres against the existing spatial index on the two cells.
        static int SurveyCrossing(WorldData world, int tile, int next)
        {
            var curves = world.Facts?.RiverCurves;
            if (curves == null || !curves.HasSurvey ||
                (curves.TileSegmentCount(tile) == 0 && curves.TileSegmentCount(next) == 0)) return 0;
            var reference = world.WaterReference;
            if (reference == null || !reference.MatchesOriginalBed(tile, world.Elevation[tile]) ||
                !reference.MatchesOriginalBed(next, world.Elevation[next])) return 0;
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
                    if (segment.Reach >= 0) continue;
                    double ax = segment.A.X - x;
                    if (ax > width * .5) ax -= width;
                    else if (ax < -width * .5) ax += width;
                    double bx = ax + (segment.B.X - segment.A.X), ay = segment.A.Y - y, by = segment.B.Y - y;
                    double a = horizontal ? ay : ax, b = horizontal ? by : bx;
                    if ((a > 0) == (b > 0)) continue;
                    double f = a / (a - b);
                    double along = horizontal ? ax + f * (bx - ax) : ay + f * (by - ay);
                    if (along >= 0 && along < 1) strength = Math.Max(strength, 750 - 30 * ~segment.Reach);
                }
            }
            return strength;
        }

        struct Site
        {
            internal int Tile, Score, Weight;
        }

        int SiteScore(int tile, out int key)
        {
            int row = tile / geometry.Width, band = row * geometry.Bands / geometry.Height;
            int columns = geometry.Columns[band], x = (tile % geometry.Width + geometry.Phase[band]) % geometry.Width;
            int col = x * columns / geometry.Width;
            key = band * geometry.Width + col;
            uint h = FMath.Hash(geometry.Seed ^ (uint)key ^ 0x23bd74afu);
            double sampleX = (x + .5) * columns / geometry.Width - col;
            double sampleY = (row + .5) * geometry.Bands / geometry.Height - band;
            double dx = sampleX - (.18 + .64 * (h & 65535) / 65535);
            double dy = sampleY - (.18 + .64 * (h >> 16) / 65535);
            return (int)(4096 * (dx * dx + dy * dy)) + 420 * Crest(terrain[tile]) + 1500 * Channel(terrain[tile]);
        }

        // Geographic strata only space prospective centres. All borders are cut by
        // competing shortest paths over actual land edges; a stratum is never itself a province.
        void Partition(WorldData world, List<int> cells, Edit edit, CancellationToken cancel)
        {
            int count = cells == null ? labels.Length : cells.Count;
            var sites = new Dictionary<int, Site>();
            for (int i = 0; i < count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = cells == null ? i : cells[i];
                if (labels[tile] != Open) continue;
                int score = SiteScore(tile, out int key);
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
            foreach (int seed in seeds) Assign(seed, NewId(), edit);
            foreach (int seed in seeds) OfferNeighbors(world, seed, labels[seed], 0, heap, edit);
            Grow(world, heap, edit, cancel);
            for (int i = 0; i < count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = cells == null ? i : cells[i];
                if (labels[tile] != Open) continue;
                // Narrow islands, isolated valleys or gaps left by capped growth
                // still require an actual local land seed.
                int id = NewId();
                Assign(tile, id, edit);
                OfferNeighbors(world, tile, id, 0, heap, edit);
                Grow(world, heap, edit, cancel);
            }
            // Prefer an adjoining unit for a small fringe. The shared boundary and
            // its terrain decide which neighbour; both the area cap and water still apply.
            for (int id = firstId; id < NextId; id++)
            {
                if ((id & 4095) == 0) cancel.ThrowIfCancellationRequested();
                if (!provinces.TryGetValue(id, out var group) || group.Weight >= geometry.Target * 2 / 5) continue;
                int target = NeighborFor(world, group.Tiles, group.Weight, id, firstId, false, edit, out _);
                if (target != 0)
                    while (group.Tiles.Count != 0) Assign(group.Tiles[group.Tiles.Count - 1], target, edit);
            }
        }

        void OfferNeighbors(WorldData world, int tile, int id, int distance, FloodHeap heap, Edit edit)
        {
            for (int d = 0; d < 4; d++)
            {
                int n = world.Neighbor(tile, d);
                if (n < 0) continue;
                edit?.Visited.Add(n);
                if (labels[n] != Open) continue;
                int nextDistance = distance + Edge(world, tile, n);
                heap.Push(n, ((long)nextDistance << 32) | (uint)id);
            }
        }

        void Grow(WorldData world, FloodHeap heap, Edit edit, CancellationToken cancel)
        {
            int steps = 0;
            while (heap.Count != 0)
            {
                if ((steps++ & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = heap.Pop(out long priority);
                if (labels[tile] != Open) continue;
                int id = unchecked((int)priority);
                if (provinces[id].Weight + WeightOf(tile) > geometry.Maximum) continue;
                // Offers come only from an already accepted neighbour of the same ID.
                Assign(tile, id, edit);
                OfferNeighbors(world, tile, id, (int)(priority >> 32), heap, edit);
            }
        }

        struct Contact
        {
            internal int Anchor, LowestCost, TotalCost, Faces;
        }

        int NeighborFor(WorldData world, List<int> cells, int weight, int excluded, int firstId,
                        bool allowFull, Edit edit, out int anchor)
        {
            var contacts = new Dictionary<int, Contact>();
            foreach (int tile in cells)
            {
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(tile, d);
                    if (n < 0) continue;
                    edit?.Visited.Add(n);
                    int id = labels[n];
                    if (id < firstId || id == excluded || (!allowFull && provinces[id].Weight + weight > geometry.Maximum)) continue;
                    int cost = Edge(world, tile, n);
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
