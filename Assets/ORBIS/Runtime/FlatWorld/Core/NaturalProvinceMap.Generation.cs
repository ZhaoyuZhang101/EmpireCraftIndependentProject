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

        const byte BankOnRiverCenter = 1;
        const byte BankBesideRiver = 2;
        const byte BankBesideShore = 4;

        // Geomorphological landform regimes used to lock boundaries onto foothills,
        // valley floors, plateau escarpments and mountain chains ("贴合地势").
        const byte RegimePlain = 0;
        const byte RegimeValley = 1;
        const byte RegimeHills = 2;
        const byte RegimePlateau = 3;
        const byte RegimeMountains = 4;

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

        // Major mountain watershed divide separating two opposing drainage sub-basins across an
        // elevated convex mountain crest. Used during primary compartment seeding and expansion so
        // opposing valleys grow up to meet right along the ridgeline ("以山脊分水岭为界").
        static bool CrossesMountainDivide(WorldData world, PartitionContext ctx, int tile, int next)
        {
            if (ctx == null || ctx.SubBasins == null) return false;
            int minElev = Math.Min(world.Elevation[tile], world.Elevation[next]);
            if (minElev < 900) return false;
            int maxTpi = Math.Max(ctx.Tpi[tile], ctx.Tpi[next]);
            if (maxTpi < 75 && ctx.Regime[tile] != RegimeMountains && ctx.Regime[next] != RegimeMountains) return false;
            return WatershedDivideStrength(world, ctx, tile, next) >= 680;
        }

        // True when assigning a tile to targetId would put targetId on BOTH banks of a river
        // (either across an exact visual river curve or across a fallback grid river cell).
        bool CrossesOppositeRiverBank(WorldData world, int tile, int targetId, HashSet<int> bank = null)
        {
            if (targetId <= 0 || terrain[tile] == 0 || IsFallbackRiver(world, tile)) return false;
            bool Held(int cell) => bank == null ? labels[cell] == targetId : bank.Contains(cell);
            for (int d = 0; d < 4; d++)
            {
                int adj = world.Neighbor(tile, d);
                if (adj < 0) continue;
                bool crossTA = RiverCurveCrossing(world, tile, adj) != 0;
                if (crossTA && Held(adj)) return true;
                int opp = world.Neighbor(adj, d);
                // Prevent wrapping around a headwater in either expansion order to claim both sides
                // of a visual river crossing separated by a single riverbank tile (stranding an enclave).
                if (opp >= 0 && Held(opp) && (crossTA != (RiverCurveCrossing(world, adj, opp) != 0)))
                    return true;
                if (!IsFallbackRiver(world, adj)) continue;
                if (opp >= 0 && terrain[opp] != 0 && !IsFallbackRiver(world, opp) && Held(opp)) return true;
                // Guard diagonal river staircases: if two dry banks touch a river tile on orthogonal
                // sides and the shared corner is also river/water, they are on opposite banks.
                int p0 = d < 2 ? 2 : 0, p1 = d < 2 ? 3 : 1;
                for (int k = 0; k < 2; k++)
                {
                    int pd = k == 0 ? p0 : p1;
                    int side = world.Neighbor(adj, pd);
                    if (side < 0 || terrain[side] == 0 || IsFallbackRiver(world, side) || !Held(side)) continue;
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

        // Ephemeral geomorphological & hydrological workspace used during Partition so province
        // boundaries conform tightly to terrain relief, mountain ridgelines, foothill breaks,
        // tributary catchments, coastlines and riverbanks.
        sealed class PartitionContext
        {
            internal readonly int[] Basins;        // Terminal sea/lake drainage sink per tile
            internal readonly int[] SubBasins;     // Tributary river-reach (>0) or coastal sink (<0) catchment ID
            internal readonly short[] Tpi;         // 5x5 Topographic Position Index (elev - local mean, meters)
            internal readonly byte[] Regime;       // Landform regime 0..4 (Plain/Valley/Hills/Plateau/Mountains)
            internal readonly byte[] BankFlags;    // River centerline / riverbank / coastline proximity flags
            internal readonly bool[] OnDivide;     // True when tile sits directly on a watershed divide
            internal readonly Dictionary<int, SeedProfile> Seeds = new Dictionary<int, SeedProfile>();

            internal PartitionContext(int[] basins, int[] subBasins, short[] tpi, byte[] regime, byte[] bankFlags, bool[] onDivide)
            {
                Basins = basins;
                SubBasins = subBasins;
                Tpi = tpi;
                Regime = regime;
                BankFlags = bankFlags;
                OnDivide = onDivide;
            }
        }

        readonly struct SeedProfile
        {
            internal readonly float X, Y, Z;
            internal readonly int Elev;
            internal readonly int SubBasin;
            internal readonly byte Regime;

            internal SeedProfile(float x, float y, float z, int elev, int subBasin, byte regime)
            {
                X = x; Y = y; Z = z; Elev = elev; SubBasin = subBasin; Regime = regime;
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

        static byte ClassifyRegime(WorldData world, int tile, int tpi)
        {
            int elev = world.Elevation[tile];
            var facts = world.Facts;
            if (facts?.Forms != null && (uint)tile < (uint)facts.Forms.Length)
            {
                var form = facts.Forms[tile];
                switch (form)
                {
                    case Landform.Mountains: return RegimeMountains;
                    case Landform.Plateau: return RegimePlateau;
                    case Landform.Hills: return elev >= 1450 && facts.Relief[tile] >= 550 ? RegimeMountains : RegimeHills;
                    case Landform.Valley: return RegimeValley;
                    case Landform.Floodplain: return RegimePlain;
                    case Landform.Depression: return elev >= 950 ? RegimePlateau : RegimePlain;
                    default:
                        if (elev >= 1350 && facts.Relief[tile] >= 450) return RegimeMountains;
                        if (elev >= 950 && facts.Relief[tile] <= 380) return RegimePlateau;
                        if (elev >= 450) return RegimeHills;
                        return RegimePlain;
                }
            }
            if (elev >= 1250 && Math.Abs(tpi) >= 100) return RegimeMountains;
            if (elev >= 950) return RegimePlateau;
            if (elev >= 380) return RegimeHills;
            if (tpi <= -90) return RegimeValley;
            return RegimePlain;
        }

        static short[] ComputeTopographicPositionIndex(WorldData world, CancellationToken cancel)
        {
            int w = world.Width, h = world.Height, n = world.Count;
            // Fast separable 5-tap horizontal + 5-tap vertical dry-land mean (O(N), wrapped in X).
            var hSum = new int[n];
            var hCnt = new byte[n];
            for (int y = 0; y < h; y++)
            {
                if ((y & 15) == 0) cancel.ThrowIfCancellationRequested();
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int sum = 0;
                    byte cnt = 0;
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int nx = x + dx;
                        if (nx < 0) nx += w;
                        else if (nx >= w) nx -= w;
                        int idx = row + nx;
                        if (FlatTerrainAnalysis.AreaWater(world.Water[idx])) continue;
                        sum += world.Elevation[idx];
                        cnt++;
                    }
                    hSum[row + x] = sum;
                    hCnt[row + x] = cnt;
                }
            }

            var tpi = new short[n];
            for (int y = 0; y < h; y++)
            {
                if ((y & 15) == 0) cancel.ThrowIfCancellationRequested();
                int row = y * w;
                int y0 = Math.Max(0, y - 2), y1 = Math.Min(h - 1, y + 2);
                for (int x = 0; x < w; x++)
                {
                    int idx = row + x;
                    if (FlatTerrainAnalysis.AreaWater(world.Water[idx])) continue;
                    int sum = 0, cnt = 0;
                    for (int ny = y0; ny <= y1; ny++)
                    {
                        int k = ny * w + x;
                        sum += hSum[k];
                        cnt += hCnt[k];
                    }
                    if (cnt > 0)
                    {
                        int mean = sum / cnt;
                        tpi[idx] = (short)FMath.Clamp(world.Elevation[idx] - mean, short.MinValue, short.MaxValue);
                    }
                }
            }
            return tpi;
        }

        static PartitionContext BuildPartitionContext(WorldData world, List<int> cells, CancellationToken cancel)
        {
            if (cells != null) return new PartitionContext(null, null, null, null, null, null);
            int n = world.Count, w = world.Width;

            // 1) Assign distinct reach IDs to every river tributary segment (splitting at confluences)
            //    so watershed divides between two tributary valleys of the SAME major river are detected!
            var riverIndegree = new byte[n];
            for (int i = 0; i < n; i++)
            {
                if ((i & 8191) == 0) cancel.ThrowIfCancellationRequested();
                if (world.Water[i] != WaterKind.River) continue;
                int ds = world.Downstream[i];
                if (ds >= 0 && ds < n && world.Water[ds] == WaterKind.River && riverIndegree[ds] < 255)
                    riverIndegree[ds]++;
            }

            var reachId = new int[n];
            int nextReach = 1;
            var trail = new List<int>(64);
            for (int i = 0; i < n; i++)
            {
                if ((i & 8191) == 0) cancel.ThrowIfCancellationRequested();
                if (world.Water[i] != WaterKind.River || reachId[i] != 0) continue;
                // Start a new reach at sources (indegree == 0) or confluences (indegree >= 2).
                if (riverIndegree[i] == 1) continue;
                int rid = nextReach++;
                int cur = i;
                for (int step = 0; step < 512; step++)
                {
                    if (reachId[cur] != 0) break;
                    reachId[cur] = rid;
                    int ds = world.Downstream[cur];
                    if (ds < 0 || ds >= n || ds == cur || world.Water[ds] != WaterKind.River) break;
                    if (riverIndegree[ds] >= 2) break;
                    cur = ds;
                }
            }
            // Catch any remaining cycle/unstarted river cells deterministically.
            for (int i = 0; i < n; i++)
            {
                if (world.Water[i] == WaterKind.River && reachId[i] == 0)
                    reachId[i] = nextReach++;
            }

            // 2) Trace terminal basins AND first-hit tributary/coastal sub-basins for every land tile.
            var basins = new int[n];
            var subBasins = new int[n];
            Array.Fill(basins, -1);
            for (int i = 0; i < n; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                if (basins[i] >= 0 || FlatTerrainAnalysis.AreaWater(world.Water[i])) continue;
                int ds = world.Downstream[i];
                if (ds < 0)
                {
                    basins[i] = i;
                    subBasins[i] = reachId[i] > 0 ? reachId[i] : -(i + 1);
                    continue;
                }
                trail.Clear();
                int cur = i, sink = -1;
                for (int step = 0; step < 256; step++)
                {
                    if (basins[cur] >= 0) { sink = basins[cur]; break; }
                    basins[cur] = -2;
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

            for (int i = 0; i < n; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                if (subBasins[i] != 0 || FlatTerrainAnalysis.AreaWater(world.Water[i])) continue;
                if (reachId[i] > 0) { subBasins[i] = reachId[i]; continue; }
                trail.Clear();
                int cur = i, sub = 0;
                for (int step = 0; step < 192; step++)
                {
                    if (subBasins[cur] != 0 && subBasins[cur] != int.MinValue) { sub = subBasins[cur]; break; }
                    if (reachId[cur] > 0) { sub = reachId[cur]; break; }
                    subBasins[cur] = int.MinValue;
                    trail.Add(cur);
                    int next = world.Downstream[cur];
                    if (next < 0 || next == cur) { sub = -(cur + 1); break; }
                    if (FlatTerrainAnalysis.AreaWater(world.Water[next])) { sub = -(next + 1); break; }
                    if (subBasins[next] == int.MinValue) { sub = -(next + 1); break; }
                    cur = next;
                }
                if (sub == 0) sub = -(cur + 1);
                for (int k = 0; k < trail.Count; k++) subBasins[trail[k]] = sub;
            }

            // 3) Compute 5x5 TPI, landform regimes, and river/coast proximity flags.
            var tpi = ComputeTopographicPositionIndex(world, cancel);
            var regime = new byte[n];
            var bankFlags = new byte[n];
            var curves = world.Facts?.RiverCurves;
            for (int i = 0; i < n; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                var wk = world.Water[i];
                if (FlatTerrainAnalysis.AreaWater(wk)) continue;
                regime[i] = ClassifyRegime(world, i, tpi[i]);

                byte flags = 0;
                bool onCenter = wk == WaterKind.River;
                if (!onCenter && curves != null && curves.TileSegmentCount(i) > 0)
                {
                    var sample = curves.SampleMap(i % w + .5f, i / w + .5f);
                    if (sample.HalfWidth > 1e-5f && sample.Distance + sample.HalfWidth < .26f)
                        onCenter = true;
                }
                if (onCenter) flags |= BankOnRiverCenter;

                for (int d = 0; d < 4; d++)
                {
                    int nb = world.Neighbor(i, d);
                    if (nb < 0) continue;
                    var nw = world.Water[nb];
                    if (FlatTerrainAnalysis.AreaWater(nw)) flags |= BankBesideShore;
                    else if (!onCenter && (nw == WaterKind.River || RiverCurveCrossing(world, i, nb) != 0))
                        flags |= BankBesideRiver;
                }
                bankFlags[i] = flags;
            }

            var ctx = new PartitionContext(basins, subBasins, tpi, regime, bankFlags, new bool[n]);
            for (int i = 0; i < n; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                if (FlatTerrainAnalysis.AreaWater(world.Water[i]) || world.Downstream[i] < 0) continue;
                for (int d = 0; d < 4; d++)
                {
                    int nb = world.Neighbor(i, d);
                    if (nb < 0 || FlatTerrainAnalysis.AreaWater(world.Water[nb])) continue;
                    if (WatershedDivideStrength(world, ctx, i, nb) >= 240)
                    {
                        ctx.OnDivide[i] = true;
                        break;
                    }
                }
            }
            return ctx;
        }

        // Returns -1 when tile and next lie directly on the same drainage flow path (valley corridor),
        // 0 when they share a local valley/plain, or a positive barrier cost when separated by a real
        // watershed divide (分水岭/山脊线) draining into different tributary reaches or coastal basins.
        static int WatershedDivideStrength(WorldData world, PartitionContext ctx, int tile, int next)
        {
            int dsA = world.Downstream[tile], dsB = world.Downstream[next];
            if (dsA < 0 || dsB < 0) return 0;
            if (dsA == next || dsB == tile) return -1;
            if (dsA == dsB) return 0;

            // Check whether both drainage paths quickly merge in the same local hollow/tributary.
            Span<int> pathA = stackalloc int[5];
            int lenA = 0, cur = dsA;
            for (int s = 0; s < 5 && cur >= 0; s++)
            {
                pathA[lenA++] = cur;
                if (FlatTerrainAnalysis.AreaWater(world.Water[cur]) || world.Water[cur] == WaterKind.River) break;
                int nxt = world.Downstream[cur];
                if (nxt == cur) break;
                cur = nxt;
            }
            cur = dsB;
            for (int s = 0; s < 5 && cur >= 0; s++)
            {
                for (int k = 0; k < lenA; k++) if (pathA[k] == cur) return 0;
                if (FlatTerrainAnalysis.AreaWater(world.Water[cur]) || world.Water[cur] == WaterKind.River) break;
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

            int sinkA = ctx?.Basins != null ? ctx.Basins[tile] : TraceSinkLocal(world, tile);
            int sinkB = ctx?.Basins != null ? ctx.Basins[next] : TraceSinkLocal(world, next);
            int subA = ctx?.SubBasins != null ? ctx.SubBasins[tile] : sinkA;
            int subB = ctx?.SubBasins != null ? ctx.SubBasins[next] : sinkB;
            int minElev = Math.Min(world.Elevation[tile], world.Elevation[next]);
            int maxTpi = ctx?.Tpi != null ? Math.Max(ctx.Tpi[tile], ctx.Tpi[next]) : 0;

            if (sinkA == sinkB && subA == subB)
            {
                // Spur ridge inside one tributary sub-basin (meaningful on elevated/convex spurs).
                if (!diverges || (minElev < 220 && maxTpi < 50)) return 0;
                int spur = 140 + Math.Max(0, minElev - 220) / 3 + Math.Max(0, maxTpi - 40);
                return Math.Min(460, spur);
            }

            // Different tributary river reaches OR different coastal ocean/lake sinks!
            if (sinkA != sinkB)
            {
                int sdx = FlatTerrainAnalysis.WrappedDX(sinkA % w, sinkB % w, w);
                int sdy = sinkA / w - sinkB / w;
                int sinkDistSq = sdx * sdx + sdy * sdy;
                // Flat parallel coastal strips draining directly into adjacent sea cells are not a mountain divide.
                if (!diverges && sinkDistSq < 12 && minElev < 220 && maxTpi < 30) return 0;
                int strength = diverges ? 310 : 185;
                if (sinkDistSq >= 16) strength += 110;
                if (minElev > 160) strength += Math.Min(820, (minElev - 160) * 65 / 100);
                if (maxTpi > 25) strength += Math.Min(420, (maxTpi - 25) * 2);
                if (ctx?.Regime != null && (ctx.Regime[tile] == RegimeMountains || ctx.Regime[next] == RegimeMountains))
                    strength += 240;
                return strength;
            }
            else
            {
                // Two distinct tributary reaches (subA != subB) inside a larger river system:
                // this is the interfluve ridge separating adjacent tributary valleys!
                if (!diverges && minElev < 220 && maxTpi < 30) return 0;
                int strength = diverges ? 260 : 150;
                if (minElev > 180) strength += Math.Min(620, (minElev - 180) * 52 / 100);
                if (maxTpi > 25) strength += Math.Min(360, (maxTpi - 25) * 2);
                if (ctx?.Regime != null && (ctx.Regime[tile] == RegimeMountains || ctx.Regime[next] == RegimeMountains))
                    strength += 200;
                return strength;
            }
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

        static int OrganicEdgeVariation(WorldData world, uint seed, int tile, int next, bool flatPlain)
        {
            // Spatially coherent multi-octave 3D spherical variation eliminates ruler-straight
            // grid cuts on uniform flat plains while keeping zero date-line or polar seams.
            var a = TileUnitDir(world, tile);
            var b = TileUnitDir(world, next);
            double mx = (a.X + b.X) * .5, my = (a.Y + b.Y) * .5, mz = (a.Z + b.Z) * .5;
            double phase = (seed & 1023u) * 0.0061359;
            double wave = Math.Sin(mx * 19.0 + mz * 13.0 + phase)
                        + 0.60 * Math.Sin(my * 29.0 - mx * 17.0 + mz * 23.0 + phase * 1.7)
                        + 0.35 * Math.Sin(mx * 47.0 + my * 41.0 - mz * 37.0 + phase * 2.9);
            double amp = flatPlain ? 19.0 : 8.0;
            int coherent = (int)Math.Round((wave + 1.95) * amp);
            uint pair = unchecked((uint)Math.Min(tile, next) * 0x9e3779b9u ^ (uint)Math.Max(tile, next) * 0x85ebca6bu);
            int jitter = (int)(FMath.Hash(seed ^ pair) % (flatPlain ? 17u : 9u));
            return Math.Max(0, coherent + jitter);
        }

        static int BiomeBoundaryCost(WorldData world, int tile, int next)
        {
            if (world.Biomes == null) return 0;
            var ba = world.Biomes[tile];
            var bb = world.Biomes[next];
            if (ba == bb || ba == Biome.Water || bb == Biome.Water) return 0;
            bool majorA = ba == Biome.Desert || ba == Biome.Alpine || ba == Biome.Snow || ba == Biome.Tundra || ba == Biome.Wetland;
            bool majorB = bb == Biome.Desert || bb == Biome.Alpine || bb == Biome.Snow || bb == Biome.Tundra || bb == Biome.Wetland;
            return (majorA || majorB) ? 115 : 46;
        }

        static int RegimeTransitionCost(byte ra, byte rb)
        {
            if (ra == rb) return 0;
            if (ra > rb) { byte tmp = ra; ra = rb; rb = tmp; }
            // Lowland plain/valley vs mountain/plateau is a strong geomorphological break (山麓/台缘)
            if ((ra == RegimePlain || ra == RegimeValley) && (rb == RegimeMountains || rb == RegimePlateau)) return 320;
            if ((ra == RegimePlain || ra == RegimeValley) && rb == RegimeHills) return 165;
            if (ra == RegimeHills && (rb == RegimeMountains || rb == RegimePlateau)) return 210;
            if (ra == RegimePlateau && rb == RegimeMountains) return 185;
            return 50; // Plain <-> Valley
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
            int bank = fallA != fallB ? 380 + 110 * Math.Max(channelA, channelB) : 0;
            bank = Math.Max(bank, RiverCurveCrossing(world, tile, next));

            int divide = WatershedDivideStrength(world, ctx, tile, next);
            int divideCost = divide > 0 ? divide : 0;

            // Natural corridor affinity: provinces flow smoothly ALONG riverbanks, valley bottoms
            // and gentle coastlines instead of chopping river valleys into perpendicular boxes.
            if (bank == 0 && dh < 220)
            {
                byte fA = ctx?.BankFlags != null ? ctx.BankFlags[tile] : (byte)0;
                byte fB = ctx?.BankFlags != null ? ctx.BankFlags[next] : (byte)0;
                if ((fA & BankBesideRiver) != 0 && (fB & BankBesideRiver) != 0)
                    travel = travel * 64 / 100;
                else if (divide < 0)
                    travel = travel * 70 / 100;
                else if ((fA & BankBesideShore) != 0 && (fB & BankBesideShore) != 0 && maxH < 340 && dh < 150)
                    travel = travel * 82 / 100;
            }

            // Strong nonlinear slope cost + elevation-band breaks snap borders onto foothills & contours.
            int slopeCost = dh <= 60
                ? dh * 6 / 10
                : dh <= 220
                    ? 36 + (dh - 60) * 18 / 10
                    : 324 + (dh - 220) * 30 / 10;
            if (minH < 350 && maxH >= 520) slopeCost += 180;
            if (minH < 850 && maxH >= 1080) slopeCost += 260;
            if (minH < 1500 && maxH >= 1750) slopeCost += 320;
            if (minH > 900) slopeCost += Math.Min(340, (minH - 900) / 4);

            // Landform regime break + HAND (Height Above Nearest Drainage) wall break + convex ridge spine.
            int terrainBreak = 0;
            if (ctx?.Regime != null)
                terrainBreak += RegimeTransitionCost(ctx.Regime[tile], ctx.Regime[next]);
            var hand = world.Facts?.Hand;
            if (hand != null)
            {
                float dHand = Math.Abs(hand[tile] - hand[next]);
                if (dHand > 75f) terrainBreak += Math.Min(420, (int)((dHand - 75f) * 1.45f));
            }
            if (ctx?.Tpi != null && minH >= 220)
            {
                int maxTpi = Math.Max(ctx.Tpi[tile], ctx.Tpi[next]);
                if (maxTpi > 60) terrainBreak += Math.Min(480, (maxTpi - 60) * 2);
            }

            int crest = 75 * Math.Abs(Crest(terrain[tile]) - Crest(terrain[next]));
            int biome = BiomeBoundaryCost(world, tile, next);
            bool flatPlain = dh < 60 && divideCost == 0 && bank == 0 && terrainBreak == 0;
            int variation = OrganicEdgeVariation(world, geometry.Seed, tile, next, flatPlain);
            return travel + variation + slopeCost + terrainBreak + crest + bank + divideCost + biome;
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

        // Assigns each tile to its nearest staggered-hex jittered Voronoi cell (O(1), 9-cell check).
        // Eliminates the axis-aligned horizontal/vertical grid cuts caused by rectangular (band, col) bins.
        int HexStrataKey(int tile, out double centerDistSq)
        {
            int w = geometry.Width, h = geometry.Height, bands = geometry.Bands;
            int row = tile / w, colX = tile % w;
            double gy = (row + .5) * bands / h;
            int baseBand = Math.Max(0, Math.Min(bands - 1, (int)Math.Floor(gy)));
            int bestKey = baseBand * w;
            double bestDistSq = double.MaxValue;

            for (int db = -1; db <= 1; db++)
            {
                int b = baseBand + db;
                if (b < 0 || b >= bands) continue;
                int cols = geometry.Columns[b];
                double stagger = (b & 1) * .5;
                double gx = ((colX + geometry.Phase[b]) % w + .5) * cols / w;
                int baseC = (int)Math.Floor(gx - stagger);
                for (int dc = -1; dc <= 1; dc++)
                {
                    int c = (baseC + dc) % cols;
                    if (c < 0) c += cols;
                    int key = b * w + c;
                    uint hash = FMath.Hash(geometry.Seed ^ (uint)key ^ 0x23bd74afu);
                    double jx = .16 + .68 * ((hash & 65535u) / 65535.0);
                    double jy = .16 + .68 * ((hash >> 16) / 65535.0);
                    double cx = c + stagger + jx;
                    double cy = b + jy;
                    double dx = gx - cx;
                    if (dx > cols * .5) dx -= cols;
                    else if (dx < -cols * .5) dx += cols;
                    double dy = gy - cy;
                    double d2 = dx * dx + dy * dy;
                    if (d2 < bestDistSq || (d2 == bestDistSq && key < bestKey))
                    {
                        bestDistSq = d2;
                        bestKey = key;
                    }
                }
            }
            centerDistSq = bestDistSq;
            return bestKey;
        }

        // Score prospective province heartlands ("因山川置郡"): strongly prefer dry riverbanks,
        // fertile valley floors, floodplains and coastal lowlands while repelling ridges,
        // mountain divides and river centerlines so provinces grow FROM valleys UP TO mountain ridges!
        int SiteScore(WorldData world, int tile, PartitionContext ctx, out int strataKey)
        {
            strataKey = HexStrataKey(tile, out double centerDistSq);
            // Weak gentle centering (110 vs old 1150) breaks ties on flat plains while letting
            // true geomorphological heartlands dominate wherever mountains, valleys or rivers exist.
            int score = (int)(110 * centerDistSq)
                      + 1050 * Crest(terrain[tile])
                      + (IsFallbackRiver(world, tile) ? 2400 : 1200) * Channel(terrain[tile]);

            int elev = world.Elevation[tile];
            if (elev > 450) score += (elev - 450) * 7 / 5;
            if (ctx?.OnDivide != null && ctx.OnDivide[tile]) score += 1900;

            if (ctx?.BankFlags != null)
            {
                byte bf = ctx.BankFlags[tile];
                if ((bf & BankOnRiverCenter) != 0) score += 2400; // Never seed right ON a river centerline
                else if ((bf & BankBesideRiver) != 0) score -= 950; // Prime riverbank heartland
                else if ((bf & BankBesideShore) != 0 && elev < 360) score -= 540; // Coastal lowland harbor
            }

            if (ctx?.Regime != null)
            {
                score += ctx.Regime[tile] switch
                {
                    RegimePlain => -320,
                    RegimeValley => -760,
                    RegimeHills => 260,
                    RegimePlateau => 120,
                    _ => 1150
                };
            }
            var facts = world.Facts;
            if (facts?.Forms != null && facts.Forms[tile] == Landform.Floodplain) score -= 520;
            if (facts?.Hand != null && facts.Hand[tile] > 100f)
                score += Math.Min(1200, (int)((facts.Hand[tile] - 100f) * 2.0f));

            if (ctx?.Tpi != null)
            {
                int t = ctx.Tpi[tile];
                if (t < 0) score += Math.Max(-720, t * 4);       // Concave valley bottom
                else if (t > 0) score += Math.Min(1600, t * 6);  // Convex ridge / summit
            }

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
            if (ctx?.BankFlags == null)
            {
                if (nearRiver) score -= 900;
                else if (nearShore && elev < 360) score -= 460;
            }
            if (nbLand > 0 && ctx?.Tpi == null)
            {
                int meanNb = sumNbElev / nbLand;
                if (elev < meanNb) score -= Math.Min(600, (meanNb - elev) * 3);
            }
            if (maxSlope > 180) score += (maxSlope - 180) * 3;
            float runoff = world.Runoff[tile];
            if (runoff > 0.1f) score -= Math.Min(420, (int)(Math.Sqrt(runoff) * 38f));
            score += (int)(FMath.Hash(geometry.Seed ^ (uint)tile ^ 0x91e10da5u) % 19u);
            return score;
        }

        // Partition open dry land into barrier-bounded compartments (separated by rivers, surveyed rivers,
        // steep cliffs, mountain crests and major mountain watershed divides) so BOTH banks of every river
        // and BOTH flanks of every mountain range receive balanced simultaneous valley seeds.
        Dictionary<int, int> BuildOpenCompartments(WorldData world, List<int> cells, PartitionContext ctx, CancellationToken cancel)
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
                        if (CrossesHardEdge(world, t, nb) || CrossesMountainDivide(world, ctx, t, nb)) continue;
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
            var dir = TileUnitDir(world, seedTile);
            int subBasin = ctx?.SubBasins != null ? ctx.SubBasins[seedTile] : 0;
            byte regime = ctx?.Regime != null ? ctx.Regime[seedTile] : RegimePlain;
            ctx.Seeds[id] = new SeedProfile(dir.X, dir.Y, dir.Z, world.Elevation[seedTile], subBasin, regime);
        }

        // Geographic strata only space prospective centres. All borders are cut by
        // competing shortest paths over actual land edges; rivers, surveyed river lines,
        // steep escarpments, mountain crests, foothill breaks and watershed divides form natural borders.
        void Partition(WorldData world, List<int> cells, Edit edit, CancellationToken cancel)
        {
            int count = cells == null ? labels.Length : cells.Count;
            var ctx = BuildPartitionContext(world, cells, cancel);
            var compartments = BuildOpenCompartments(world, cells, ctx, cancel);

            // Key candidate sites by (hexStrataKey, compartmentId) so rivers and mountain ranges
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
            int protectBelowId = edit == null ? firstId : 1;
            // Reserve headroom (~0.35 * Target below Maximum) during the primary wave so leftover
            // riverbank bends & small interfluve pockets can cleanly merge into their same-bank neighbor.
            int softMax = Math.Max(geometry.Target, geometry.Target * 11 / 8);
            foreach (int seed in seeds) SeedProvince(world, seed, NewId(), heap, edit, ctx);
            foreach (int seed in seeds) OfferNeighbors(world, seed, labels[seed], 0, heap, edit, barrierPass: false, ctx);
            Grow(world, heap, edit, cancel, barrierPass: false, ctx, softMax);

            // Remainder pass: collect unclaimed valleys, narrow river banks and islands into
            // connected basins, seed their best terrain heartlands simultaneously (splitting
            // oversized basins cleanly) rather than slicing them in row-major order.
            SeedRemainingOpenBasins(world, cells, count, protectBelowId, heap, edit, cancel, ctx);

            // Absorb small dry-land fringes & pinched river-bend slivers (smallest first) into an
            // adjoining unit on the SAME bank/flank/valley. Never merge across a river, cliff or crest.
            var smallIds = new List<(int Weight, int Id)>();
            for (int id = firstId; id < NextId; id++)
                if (provinces.TryGetValue(id, out var g) && (g.Weight < geometry.Target / 2 || g.Tiles.Count <= 3))
                    smallIds.Add((g.Weight, id));
            smallIds.Sort((a, b) => a.Weight != b.Weight ? a.Weight.CompareTo(b.Weight) : a.Id.CompareTo(b.Id));
            for (int k = 0; k < smallIds.Count; k++)
            {
                if ((k & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int id = smallIds[k].Id;
                if (!provinces.TryGetValue(id, out var group) || (group.Weight >= geometry.Target / 2 && group.Tiles.Count > 3)) continue;
                int target = NeighborFor(world, group.Tiles, group.Weight, id, firstId, false, edit, out _, barrierAttach: false, ctx: ctx);
                if (target != 0)
                    while (group.Tiles.Count != 0) Assign(group.Tiles[group.Tiles.Count - 1], target, edit);
            }

            // Two passes to polish awkward 1-tile noses on open ground without ever crossing
            // a river, cliff, crest, landform break or watershed divide.
            PolishDryBorders(world, cells, count, firstId, edit, cancel, ctx);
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
                    if (nid < protectBelowId || IsBarrierTile(world, n) || RiverCurveCrossing(world, tile, n) != 0) continue;
                    if (!tileRiver && CrossesOppositeRiverBank(world, tile, nid)) continue;
                    heap.Push(tile, ((long)Edge(world, tile, n, ctx) << 32) | (uint)nid);
                }
            }
            Grow(world, heap, edit, cancel, barrierPass: true, ctx, geometry.Maximum);

            // Any remaining barrier tiles (e.g., all-river islands, wide mountain ranges or edges whose
            // adjacent banks are already at capacity) attach if room exists or form their own barrier unit.
            for (int i = 0; i < barrierOpen.Count; i++)
            {
                if ((i & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = barrierOpen[i];
                if (labels[tile] != Open) continue;
                int id = NeighborFor(world, new List<int> { tile }, WeightOf(tile), 0, protectBelowId, false, edit, out _, barrierAttach: true, ctx: ctx);
                if (id == 0) id = NewId();
                Assign(tile, id, edit);
                OfferNeighbors(world, tile, id, 0, heap, edit, barrierPass: true, ctx);
                Grow(world, heap, edit, cancel, barrierPass: true, ctx, geometry.Maximum);
            }
        }

        /// <summary>
        /// Stamp the Earth atlas, then subdivide its holdings along rivers. The atlas hierarchy
        /// and names stay independent of the playable province IDs. Unmapped land stays Open.
        /// </summary>
        void ApplyEarthTemplate(WorldData world, CancellationToken cancel)
        {
            var template = EarthProvinceTemplate.TryGetDefault();
            if (template == null) return;
            int w = world.Width, h = world.Height;
            bool useDuchies = template.UseDuchiesForWidth(w);

            var raw = new ushort[world.Count];
            int stampedCount = 0;
            for (int tile = 0; tile < world.Count; tile++)
            {
                if ((tile & 4095) == 0) cancel.ThrowIfCancellationRequested();
                if (labels[tile] != Open) continue;
                ushort tplId = template.Sample(w, h, tile % w, tile / w, useDuchies);
                if (tplId != 0)
                {
                    raw[tile] = tplId;
                    stampedCount++;
                }
            }
            if (stampedCount == 0) return;

            // Gentle coastal-only snap (1-2 tiles on shore cells touching water, playable counties only) so resolutions
            // differing from the 4096 baked template never leave 1-tile shore fringes un-stamped.
            int snapRadius = w >= 4096 ? 2 : 1;
            var snapQueue = new Queue<int>();
            var snapDist = new byte[world.Count];
            for (int tile = 0; tile < world.Count; tile++)
            {
                ushort tplId = raw[tile];
                if (tplId == 0 || template.IsImpassable(tplId, useDuchies)) continue;
                for (int d = 0; d < 4; d++)
                {
                    int nb = world.Neighbor(tile, d);
                    if (nb < 0 || labels[nb] != Open || raw[nb] != 0) continue;
                    if (!TouchesAreaWater(world, nb)) continue;
                    snapQueue.Enqueue(tile);
                    break;
                }
            }
            while (snapQueue.Count != 0)
            {
                int cur = snapQueue.Dequeue();
                int dist = snapDist[cur];
                if (dist >= snapRadius) continue;
                ushort tplId = raw[cur];
                for (int d = 0; d < 4; d++)
                {
                    int nb = world.Neighbor(cur, d);
                    if (nb < 0 || labels[nb] != Open || raw[nb] != 0) continue;
                    if (!TouchesAreaWater(world, nb)) continue;
                    raw[nb] = tplId;
                    snapDist[nb] = (byte)(dist + 1);
                    snapQueue.Enqueue(nb);
                }
            }

            // Extract strict 4-connected components per template ID.
            var visited = new bool[world.Count];
            var byTpl = new Dictionary<ushort, List<List<int>>>();
            var bfs = new Queue<int>();
            for (int start = 0; start < world.Count; start++)
            {
                if ((start & 4095) == 0) cancel.ThrowIfCancellationRequested();
                ushort tplId = raw[start];
                if (tplId == 0 || visited[start]) continue;
                var comp = new List<int>();
                visited[start] = true;
                bfs.Enqueue(start);
                while (bfs.Count != 0)
                {
                    int cur = bfs.Dequeue();
                    comp.Add(cur);
                    for (int d = 0; d < 4; d++)
                    {
                        int nb = world.Neighbor(cur, d);
                        if (nb >= 0 && !visited[nb] && raw[nb] == tplId)
                        {
                            visited[nb] = true;
                            bfs.Enqueue(nb);
                        }
                    }
                }
                comp.Sort();
                if (!byTpl.TryGetValue(tplId, out var list)) byTpl.Add(tplId, list = new List<List<int>>());
                list.Add(comp);
            }

            var orderedKeys = new List<ushort>(byTpl.Keys);
            orderedKeys.Sort();
            var tinyFragments = new List<List<int>>();

            for (int k = 0; k < orderedKeys.Count; k++)
            {
                if ((k & 255) == 0) cancel.ThrowIfCancellationRequested();
                var comps = byTpl[orderedKeys[k]];
                if (comps.Count > 1)
                    comps.Sort((a, b) => b.Count != a.Count ? b.Count.CompareTo(a.Count) : a[0].CompareTo(b[0]));

                for (int c = 0; c < comps.Count; c++)
                {
                    var comp = comps[c];
                    if (c > 0 && comp.Count <= 2)
                    {
                        tinyFragments.Add(comp);
                        continue;
                    }
                    int weight = 0;
                    for (int i = 0; i < comp.Count; i++) weight += WeightOf(comp[i]);
                    if (weight > geometry.RestoreMaximum) continue; // Safety fallback: leave Open for Partition
                    int id = NewId();
                    for (int i = 0; i < comp.Count; i++) Assign(comp[i], id, null);
                }
            }

            // Absorb tiny 1-2 tile disconnected slivers into their most-bordering stamped neighbor (or give isolated islets their own ID).
            var nbrCounts = new Dictionary<int, int>();
            for (int f = 0; f < tinyFragments.Count; f++)
            {
                var frag = tinyFragments[f];
                int fragWeight = 0;
                nbrCounts.Clear();
                for (int i = 0; i < frag.Count; i++)
                {
                    int tile = frag[i];
                    fragWeight += WeightOf(tile);
                    for (int d = 0; d < 4; d++)
                    {
                        int nb = world.Neighbor(tile, d);
                        if (nb < 0) continue;
                        int nid = labels[nb];
                        if (nid > 0)
                        {
                            nbrCounts.TryGetValue(nid, out int cnt);
                            nbrCounts[nid] = cnt + 1;
                        }
                    }
                }
                int bestTarget = 0, bestBorder = 0;
                foreach (var pair in nbrCounts)
                {
                    if (provinces[pair.Key].Weight + fragWeight > geometry.RestoreMaximum) continue;
                    if (pair.Value > bestBorder || (pair.Value == bestBorder && pair.Key < bestTarget))
                    {
                        bestBorder = pair.Value;
                        bestTarget = pair.Key;
                    }
                }
                int assignId = bestTarget > 0 ? bestTarget : NewId();
                for (int i = 0; i < frag.Count; i++) Assign(frag[i], assignId, null);
            }

            // Stamped land bypasses the procedural flood. Split AFTER snapping and merging slivers
            // so neither pass can join the two banks again. Unaffected holdings keep their IDs.
            int end = NextId;
            for (int id = 1; id < end; id++)
            {
                if ((id & 255) == 0) cancel.ThrowIfCancellationRequested();
                var tiles = provinces[id].Tiles;
                if (tiles.Count < 2 || !MergeCrossesOppositeRiverBank(world, tiles, id)) continue;
                Split(world, id, Components(world, id, null, null, cutBanks: true), null, geological: true);
            }
        }

        static bool TouchesAreaWater(WorldData world, int tile)
        {
            for (int d = 0; d < 4; d++)
            {
                int nb = world.Neighbor(tile, d);
                if (nb >= 0 && FlatTerrainAnalysis.AreaWater(world.Water[nb])) return true;
            }
            return false;
        }

        void SeedRemainingOpenBasins(WorldData world, List<int> cells, int count, int protectBelowId, FloodHeap heap, Edit edit, CancellationToken cancel, PartitionContext ctx)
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
                    // If this small leftover pocket sits right next to an existing same-bank province with room,
                    // absorb it directly instead of spawning a pinched 1-4 tile micro-province!
                    if (weight < geometry.Target / 2 || basin.Count <= 3)
                    {
                        int host = NeighborFor(world, basin, weight, 0, protectBelowId, false, edit, out _, barrierAttach: false, ctx: ctx);
                        if (host != 0)
                        {
                            for (int k = 0; k < basin.Count; k++) Assign(basin[k], host, edit);
                            continue;
                        }
                    }

                    int needed = Math.Max(1, (weight + geometry.Target - 1) / geometry.Target);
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
                            double metric = Math.Sqrt(minChordSq) * (geometry.Height / Math.PI) - SiteScore(world, t, ctx, out _) * 0.00035;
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
                Grow(world, heap, edit, cancel, barrierPass: false, ctx, geometry.Maximum);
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
                Grow(world, heap, edit, cancel, barrierPass: false, ctx, geometry.Maximum);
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
                    if (WatershedDivideStrength(world, ctx, tile, n) >= 160) continue;
                    if (ctx?.Regime != null && RegimeTransitionCost(ctx.Regime[tile], ctx.Regime[n]) >= 180) continue;
                    if (Math.Abs(world.Elevation[tile] - world.Elevation[n]) >= 320) continue;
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
            SeedProfile seed = default;
            bool hasSeed = !barrierPass && ctx != null && ctx.Seeds.TryGetValue(id, out seed);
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
                int stepCost = Edge(world, tile, n, ctx);
                if (hasSeed)
                {
                    // Geomorphological seed-coherence: keep valley/plain provinces inside valleys/plains,
                    // plateau provinces on their plateau, and opposing mountain flanks inside their own sub-basin!
                    int elevDrift = Math.Abs(world.Elevation[n] - seed.Elev);
                    if (elevDrift > 180) stepCost += Math.Min(620, (elevDrift - 180) * 65 / 100);
                    if (ctx.Regime != null)
                    {
                        int regDiff = RegimeTransitionCost(ctx.Regime[n], seed.Regime);
                        if (regDiff > 0) stepCost += regDiff / 2;
                    }
                    if (ctx.SubBasins != null && seed.SubBasin != 0 && ctx.SubBasins[n] != seed.SubBasin &&
                        (world.Elevation[n] >= 180 || (ctx.Tpi != null && ctx.Tpi[n] > 25)))
                        stepCost += 145;
                }
                int nextDistance = distance + stepCost;
                int priorityKey = nextDistance;
                if (hasSeed)
                {
                    // Light spherical compactness tie-breaker only breaks flat-plain symmetry while letting
                    // ridges, valleys, foothills and riverbanks completely control border geometry.
                    var nd = TileUnitDir(world, n);
                    double dx = nd.X - seed.X, dy = nd.Y - seed.Y, dz = nd.Z - seed.Z;
                    priorityKey += (int)(Math.Sqrt(dx * dx + dy * dy + dz * dz) * radToTiles * 12.0);
                }
                heap.Push(n, ((long)priorityKey << 32) | (uint)id);
            }
        }

        void Grow(WorldData world, FloodHeap heap, Edit edit, CancellationToken cancel, bool barrierPass, PartitionContext ctx = null, int maxWeight = -1)
        {
            if (maxWeight <= 0) maxWeight = geometry.Maximum;
            int steps = 0;
            while (heap.Count != 0)
            {
                if ((steps++ & 4095) == 0) cancel.ThrowIfCancellationRequested();
                int tile = heap.Pop(out long priority);
                if (labels[tile] != Open) continue;
                int id = unchecked((int)priority);
                if (provinces[id].Weight + WeightOf(tile) > maxWeight) continue;
                if (!barrierPass && CrossesOppositeBank(world, tile, id)) continue;
                if (barrierPass && !IsFallbackRiver(world, tile) && CrossesOppositeRiverBank(world, tile, id)) continue;
                // Offers come only from an already accepted neighbour of the same ID.
                Assign(tile, id, edit);
                int pathDist = (int)(priority >> 32);
                if (!barrierPass && ctx != null && ctx.Seeds.TryGetValue(id, out var seed))
                {
                    var td = TileUnitDir(world, tile);
                    double dx = td.X - seed.X, dy = td.Y - seed.Y, dz = td.Z - seed.Z;
                    int heuristic = (int)(Math.Sqrt(dx * dx + dy * dy + dz * dz) * (geometry.Height / Math.PI) * 12.0);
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
                long score = contact.TotalCost / contact.Faces - 28 * Math.Min(8, contact.Faces) +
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
