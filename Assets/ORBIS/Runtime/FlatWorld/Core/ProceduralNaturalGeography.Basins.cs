using System;
using System.Collections.Generic;
using System.Threading;

namespace Orbis.Flat
{
    public static partial class ProceduralNaturalGeography
    {
        sealed partial class Builder
        {
            const int Infinity = int.MaxValue;
            const double Rad = Math.PI / 180;
            readonly int[] neighbours, lengths, coast, basinScore;
            readonly bool[] marine;
            readonly double[] ux, uy, uz, rowArea;
            readonly double globeArea;
            readonly int cellLength;
            Groups masses;

            sealed class Part
            {
                public byte Kind;
                public int Count, Anchor = -1, DryAnchor = -1, Peak = -1, Minimum = int.MaxValue, Place;
                public bool Mainland, SolitaryIsland;
                public double Area, X, Y, Z;
            }

            sealed class Groups
            {
                public readonly int[] Id;
                public readonly List<Part> Parts = new List<Part> { null };
                public Groups(int size) { Id = new int[size]; }
            }

            public Builder(Raster grid, CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();
                this.grid = grid;
                this.cancel = cancel;
                int n = grid.Count, w = grid.Width, h = grid.Height;
                continents = new int[n];
                oceans = new int[n];
                regions = new int[n];
                lakes = new int[n];
                rivers = new int[n];
                marine = new bool[n];
                neighbours = new int[n * 8];
                lengths = new int[h * 8];
                ux = new double[n]; uy = new double[n]; uz = new double[n];
                rowArea = new double[h];
                coast = new int[n];
                basinScore = new int[n];
                cellLength = (int)Math.Round(18000.0 / h); // hundredths of angular distance in degrees
                int[] dx = { -1, 1, 0, 0, -1, 1, -1, 1 };
                int[] dy = { 0, 0, -1, 1, -1, -1, 1, 1 };
                for (int y = 0; y < h; y++)
                {
                    double lat = ((y + .5) / h - .5) * Math.PI;
                    rowArea[y] = Math.Cos(lat);
                    globeArea += rowArea[y] * w;
                    for (int d = 0; d < 8; d++)
                    {
                        double midLat = lat + dy[d] * Math.PI / (2 * h);
                        double horizontal = dx[d] * Math.Cos(midLat);
                        lengths[y * 8 + d] = Math.Max(1, (int)Math.Round(cellLength *
                            Math.Sqrt(horizontal * horizontal + dy[d] * dy[d])));
                    }
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        double lon = ((x + .5) / w - .5) * 2 * Math.PI;
                        ux[i] = rowArea[y] * Math.Cos(lon);
                        uy[i] = Math.Sin(lat);
                        uz[i] = rowArea[y] * Math.Sin(lon);
                        marine[i] = FlatTerrainAnalysis.Ocean(grid.Water[i]);
                        for (int d = 0; d < 8; d++)
                        {
                            int nx = x + dx[d], ny = y + dy[d];
                            if (ny < 0 || ny >= h) { nx += w / 2; ny = y; }
                            neighbours[i * 8 + d] = ny * w + FMath.Wrap(nx, w);
                        }
                    }
                }
            }

            public INaturalAtlas Build()
            {
                byte[] domains = new byte[grid.Count];
                for (int i = 0; i < grid.Count; i++)
                {
                    domains[i] = (byte)(marine[i] ? Feature.Ocean : Feature.Continent);
                    coast[i] = Infinity;
                    for (int d = 0; d < 4; d++)
                        if (marine[i] != marine[neighbours[i * 8 + d]])
                            coast[i] = Math.Min(coast[i], lengths[i / grid.Width * 8 + d] / 2);
                }
                Spread(coast, null);
                for (int i = 0; i < grid.Count; i++)
                    basinScore[i] = (coast[i] == Infinity ? 0 : Math.Min(coast[i], 6500)) +
                        Math.Min(5500, Math.Max(0, -(int)grid.Bed[i])) / 2;
                masses = Group(domains);
                Continents();
                Oceans();
                Subregions();
                return new Atlas(grid, places, continents, oceans, regions, lakes, rivers);
            }

            static int Root(int[] parent, int i)
            {
                int root = i;
                while (parent[root] >= 0) root = parent[root];
                while (i != root) { int next = parent[i]; parent[i] = root; i = next; }
                return root;
            }

            static void Join(int[] parent, int a, int b)
            {
                a = Root(parent, a); b = Root(parent, b);
                if (a == b) return;
                if (parent[a] > parent[b]) { int t = a; a = b; b = t; }
                parent[a] += parent[b]; parent[b] = a;
            }

            Groups Group(byte[] kind, bool channels = false)
            {
                int n = grid.Count;
                var parent = new int[n];
                for (int i = 0; i < n; i++) parent[i] = -1;
                for (int i = 0; i < n; i++)
                {
                    if ((i & 2047) == 0) cancel.ThrowIfCancellationRequested();
                    if (kind[i] == 0) continue;
                    if (channels && grid.RiverReceiver[i] >= 0) Join(parent, i, grid.RiverReceiver[i]);
                    // Known rivers meet through drainage edges. A map without drainage
                    // can still describe a connected diagonal stream in its water tiles.
                    if (channels && grid.RiverReceiver[i] != -1) continue;
                    for (int d = 0; d < (channels ? 8 : 4); d++)
                    {
                        int next = neighbours[i * 8 + d];
                        if (next > i && kind[next] == kind[i] && (!channels || grid.RiverReceiver[next] == -1))
                            Join(parent, i, next);
                    }
                }
                var groups = new Groups(n);
                var rootId = new int[n];
                for (int i = 0; i < n; i++)
                {
                    if (kind[i] == 0) continue;
                    int root = Root(parent, i), id = rootId[root];
                    if (id == 0)
                    {
                        id = rootId[root] = groups.Parts.Count;
                        groups.Parts.Add(new Part { Kind = kind[i] });
                    }
                    groups.Id[i] = id;
                    Part p = groups.Parts[id];
                    double weight = rowArea[i / grid.Width];
                    p.Count++; p.Area += weight;
                    p.X += ux[i] * weight; p.Y += uy[i] * weight; p.Z += uz[i] * weight;
                    if (p.Peak < 0 || basinScore[i] > basinScore[p.Peak] ||
                        (basinScore[i] == basinScore[p.Peak] && ux[i] > ux[p.Peak])) p.Peak = i;
                    p.Minimum = Math.Min(p.Minimum, basinScore[i]);
                }
                for (int i = 0; i < n; i++)
                {
                    if (groups.Id[i] == 0) continue;
                    Part p = groups.Parts[groups.Id[i]];
                    if (p.Anchor < 0 || CentreScore(p, i) > CentreScore(p, p.Anchor)) p.Anchor = i;
                    if (grid.Water[i] == WaterKind.Land &&
                        (p.DryAnchor < 0 || CentreScore(p, i) > CentreScore(p, p.DryAnchor))) p.DryAnchor = i;
                }
                return groups;
            }

            double CentreScore(Part p, int i)
            {
                // The spherical centroid of a complete globe has no direction.
                if (Math.Abs(p.X) + Math.Abs(p.Y) + Math.Abs(p.Z) < 1e-8) return ux[i];
                return ux[i] * p.X + uy[i] * p.Y + uz[i] * p.Z;
            }

            double Dot(int i, int j) => ux[i] * ux[j] + uy[i] * uy[j] + uz[i] * uz[j];

            static List<Part> ByArea(Groups groups, Feature kind)
            {
                var result = new List<Part>();
                for (int i = 1; i < groups.Parts.Count; i++)
                    if (groups.Parts[i].Kind == (byte)kind) result.Add(groups.Parts[i]);
                result.Sort((a, b) => a.Area != b.Area ? b.Area.CompareTo(a.Area) : a.Anchor.CompareTo(b.Anchor));
                return result;
            }

            void Spread(int[] distance, int[] owner, bool crossCoasts = false, bool preferDeep = false)
            {
                var heap = new FloodHeap();
                for (int i = 0; i < grid.Count; i++)
                {
                    if (distance[i] == Infinity) continue;
                    // Only an edge of a zero-cost source patch can extend the frontier.
                    if (distance[i] == 0)
                    {
                        bool edge = false;
                        for (int d = 0; d < 8 && !edge; d++)
                            edge = distance[neighbours[i * 8 + d]] != 0;
                        if (!edge) continue;
                    }
                    heap.Push(i, distance[i]);
                }
                int pops = 0;
                while (heap.Count > 0)
                {
                    if ((pops++ & 2047) == 0) cancel.ThrowIfCancellationRequested();
                    int i = heap.Pop(out long cost);
                    if (cost != distance[i]) continue;
                    for (int d = 0; d < 8; d++)
                    {
                        int next = neighbours[i * 8 + d];
                        if (!crossCoasts && (marine[i] != marine[next] ||
                            (d >= 4 && (marine[i] != marine[neighbours[i * 8 + (d % 2)]] ||
                            marine[i] != marine[neighbours[i * 8 + (d < 6 ? 2 : 3)]])))) continue;
                        int step = lengths[i / grid.Width * 8 + d];
                        if (preferDeep)
                        {
                            // A shallow shelf or narrow strait is a more expensive route
                            // between ocean cores than traversing an open, deep basin.
                            int openness = Math.Min(basinScore[i], basinScore[next]);
                            step += step * Math.Max(0, 3200 - openness) / 1000;
                        }
                        int candidate = distance[i] + step;
                        if (candidate >= distance[next]) continue;
                        distance[next] = candidate;
                        if (owner != null) owner[next] = owner[i];
                        heap.Push(next, candidate);
                    }
                }
            }

            void GrowOwners(int[] owner, bool crossCoasts, bool preferDeep = false)
            {
                var dist = new int[grid.Count];
                bool any = false;
                for (int i = 0; i < dist.Length; i++)
                {
                    if (owner[i] == 0) dist[i] = Infinity;
                    else any = true;
                }
                if (any) Spread(dist, owner, crossCoasts, preferDeep);
            }

            void Continents()
            {
                var land = ByArea(masses, Feature.Continent);
                land.RemoveAll(p => p.DryAnchor < 0 && grid.Water[p.Anchor] == WaterKind.Lake);
                double cutoff = land.Count == 0 ? 0 : Math.Max(globeArea * .009, land[0].Area * .055);
                if (land.Count > 0 && land[0].Area < cutoff) IslandGroups(land);
                else
                {
                    int count = 0;
                    foreach (Part p in land)
                    {
                        if (count >= 10 || p.Area < cutoff) break;
                        p.Mainland = true;
                        int anchor = p.DryAnchor >= 0 ? p.DryAnchor : p.Anchor;
                        p.Place = Name(Feature.Continent, anchor, count < 3 ? 1 : 2, true);
                        count++;
                    }
                }
                for (int i = 0; i < continents.Length; i++)
                    if (!marine[i]) continents[i] = masses.Parts[masses.Id[i]].Place;
                // Offshore islands inherit the nearest continent measured from its coast.
                GrowOwners(continents, true);
                foreach (Part p in land)
                    if (p.Place == 0) p.Place = continents[p.Anchor];
                for (int i = 0; i < continents.Length; i++)
                    if (!marine[i]) continents[i] = masses.Parts[masses.Id[i]].Place;
            }

            void IslandGroups(List<Part> islands)
            {
                // An island-only planet has no mainland to inherit. Nearby islands share
                // a regional archipelago; a remote single island has just its own name.
                var centres = new List<Part>();
                double separation = Math.Cos(40 * Rad);
                foreach (Part island in islands)
                {
                    bool nearby = false;
                    foreach (Part centre in centres)
                        if (Dot(island.Anchor, centre.Anchor) >= separation) { nearby = true; break; }
                    if (!nearby) centres.Add(island);
                    if (centres.Count == 16) break;
                }
                var assignments = new int[islands.Count];
                var sizes = new int[centres.Count];
                for (int i = 0; i < islands.Count; i++)
                {
                    double nearest = -2;
                    for (int j = 0; j < centres.Count; j++)
                    {
                        double dot = Dot(islands[i].Anchor, centres[j].Anchor);
                        if (dot > nearest) { nearest = dot; assignments[i] = j; }
                    }
                    sizes[assignments[i]]++;
                }
                for (int j = 0; j < centres.Count; j++)
                {
                    Part p = centres[j];
                    p.SolitaryIsland = sizes[j] == 1;
                    int anchor = p.DryAnchor >= 0 ? p.DryAnchor : p.Anchor;
                    p.Place = Name(p.SolitaryIsland ? Feature.Island : Feature.Archipelago, anchor, 2, true);
                }
                for (int i = 0; i < islands.Count; i++) islands[i].Place = centres[assignments[i]].Place;
            }

            void Oceans()
            {
                var sea = ByArea(masses, Feature.Ocean);
                if (sea.Count == 0) return;
                var core = new byte[grid.Count];
                for (int i = 0; i < grid.Count; i++)
                {
                    if (!marine[i]) continue;
                    Part p = masses.Parts[masses.Id[i]];
                    int range = basinScore[p.Peak] - p.Minimum;
                    if (range > 0 && basinScore[i] >= p.Minimum + range * .53) core[i] = (byte)Feature.Ocean;
                }
                var cores = ByArea(Group(core), Feature.Ocean);
                int count = 0;
                foreach (Part seaPart in sea)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (count >= 12 || (count > 0 && seaPart.Area < globeArea * .0015)) break;
                    int mass = masses.Id[seaPart.Anchor];
                    var seeds = new List<int> { seaPart.Peak };
                    foreach (Part corePart in cores)
                    {
                        if (seeds.Count >= 5 || count + seeds.Count >= 12) break;
                        if (masses.Id[corePart.Peak] != mass || corePart.Area < Math.Max(2, seaPart.Area * .018)) continue;
                        if (NearestDot(corePart.Peak, seeds) < Math.Cos(12 * Rad)) seeds.Add(corePart.Peak);
                    }
                    // Large connected seas can share a deep interior. Locate other widely
                    // separated open-water centres, using the coast and seabed as weights.
                    // A homogeneous water-only globe supplies no geographical division.
                    bool hasCoast = coast[seaPart.Anchor] != Infinity;
                    int target = hasCoast ? Math.Min(5, (int)Math.Round(seaPart.Area / (globeArea * .21))) : 1;
                    while (seeds.Count < target && count + seeds.Count < 12)
                    {
                        int best = -1;
                        double bestScore = 0;
                        for (int i = 0; i < grid.Count; i++)
                        {
                            if (masses.Id[i] != mass) continue;
                            double cosine = NearestDot(i, seeds);
                            if (cosine > Math.Cos(42 * Rad)) continue;
                            double score = (1 - cosine) * (.12 + .88 * basinScore[i] / Math.Max(1.0, basinScore[seaPart.Peak]));
                            if (score > bestScore) { best = i; bestScore = score; }
                        }
                        if (best < 0) break;
                        seeds.Add(best);
                    }
                    foreach (int seed in seeds)
                    {
                        oceans[seed] = Name(Feature.Ocean, seed, seaPart.Area > globeArea * .06 ? 1 : 2, true);
                        count++;
                    }
                }
                GrowOwners(oceans, false, true);
                // Supplies a compatible macro name when the live shoreline falls inside
                // a coarse land pixel, and associates very small detached bodies of sea.
                GrowOwners(oceans, true);
            }

            double NearestDot(int i, List<int> seeds)
            {
                double nearest = -1;
                foreach (int seed in seeds) nearest = Math.Max(nearest, Dot(i, seed));
                return nearest;
            }
        }
    }
}
