using System;
using System.Collections.Generic;
using System.Threading;

namespace Orbis.Flat
{
    public sealed partial class NaturalProvinceMap
    {
        void RepartitionGrading(WorldData world, SortedDictionary<int, int> graded, Edit edit)
        {
            if (graded.Count < 4) return;
            var remaining = new HashSet<int>(graded.Keys);
            foreach (int tile in graded.Keys)
            {
                if (!remaining.Remove(tile)) continue;
                var patch = new List<int> { tile };
                int weight = 0;
                for (int head = 0; head < patch.Count; head++)
                {
                    int t = patch[head];
                    weight = Math.Min(geometry.Maximum + WeightUnit, weight + WeightOf(t));
                    for (int d = 0; d < 4; d++)
                    {
                        int n = world.Neighbor(t, d);
                        if (n < 0) continue;
                        edit.Visited.Add(n);
                        if (remaining.Remove(n)) patch.Add(n);
                    }
                }
                if (weight < geometry.Target * 3 / 4 || !IsTerrace(world, patch, graded, edit)) continue;
                patch.Sort();
                RecutTerrace(world, patch, weight, edit);
            }
        }

        static bool IsTerrace(WorldData world, List<int> patch, SortedDictionary<int, int> previous, Edit edit)
        {
            // A broad raised shelf or lowered basin can cross several old units.
            // A one-cell linear crest instead belongs between its two flanks.
            var cells = new HashSet<int>(patch);
            bool hasInterior = false, hasScarp = false;
            long oldSurface = 0, newSurface = 0, border = 0;
            int faces = 0, major = 0;
            foreach (int t in patch)
            {
                int height = world.Elevation[t], before = previous[t];
                oldSurface += before;
                newSurface += height;
                if (Math.Abs(height - before) >= 450) major++;
                int east = world.Neighbor(t, 1), north = world.Neighbor(t, 3);
                if (!hasInterior && north >= 0 && cells.Contains(east) && cells.Contains(north) &&
                    cells.Contains(world.Neighbor(north, 1))) hasInterior = true;
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(t, d);
                    if (n < 0) continue;
                    edit.Visited.Add(n);
                    if (cells.Contains(n) || FlatTerrainAnalysis.AreaWater(world.Water[n])) continue;
                    int outside = world.Elevation[n];
                    if (Math.Abs(height - outside) >= CliffMeters) hasScarp = true;
                    faces++;
                    border += outside;
                }
            }
            if (!hasInterior || faces == 0) return false;
            double outsideMean = (double)border / faces;
            double beforeRelief = Math.Abs((double)oldSurface / patch.Count - outsideMean);
            double afterRelief = Math.Abs((double)newSurface / patch.Count - outsideMean);
            // Repeated shallow brush strokes can raise a broad gently sloping upland.
            // Trigger when it first gains substantial relief over its surrounding ring.
            bool emerging = afterRelief >= CliffMeters && beforeRelief < CliffMeters;
            return emerging || (major * 2 >= patch.Count && (hasScarp || afterRelief >= CliffMeters));
        }

        void RecutTerrace(WorldData world, List<int> patch, int weight, Edit edit)
        {
            var previous = new int[patch.Count];
            var touched = new SortedSet<int>();
            for (int i = 0; i < patch.Count; i++)
            {
                int tile = patch[i];
                previous[i] = labels[tile];
                touched.Add(labels[tile]);
                Assign(tile, Open, edit);
            }
            var retired = new HashSet<int>();
            foreach (int id in touched)
            {
                if (provinces.ContainsKey(id)) Split(world, id, Components(world, id, null, edit), edit);
                else retired.Add(id);
            }
            int firstId = NextId;
            CreateUnits(world, patch, weight, edit);
            if (retired.Count == 0) return;
            // Keep IDs of entirely covered units where possible. Unpainted cells
            // and capitals outside the patch already retain their original ID.
            var overlaps = new Dictionary<(int Old, int Fresh), int>();
            for (int i = 0; i < patch.Count; i++)
            {
                if (!retired.Contains(previous[i])) continue;
                var key = (previous[i], labels[patch[i]]);
                overlaps.TryGetValue(key, out int size);
                overlaps[key] = size + WeightOf(patch[i]);
            }
            var ordered = new List<KeyValuePair<(int Old, int Fresh), int>>(overlaps);
            ordered.Sort((a, b) =>
            {
                int cmp = b.Value.CompareTo(a.Value);
                if (cmp != 0) return cmp;
                cmp = a.Key.Old.CompareTo(b.Key.Old);
                return cmp != 0 ? cmp : a.Key.Fresh.CompareTo(b.Key.Fresh);
            });
            foreach (var match in ordered)
            {
                if (!retired.Contains(match.Key.Old) || !provinces.TryGetValue(match.Key.Fresh, out var cells)) continue;
                while (cells.Tiles.Count != 0) Assign(cells.Tiles[cells.Tiles.Count - 1], match.Key.Old, edit);
                retired.Remove(match.Key.Old);
            }
            while (NextId > firstId && !provinces.ContainsKey(NextId - 1)) NextId--;
        }

        bool HasInternalBarrier(WorldData world, List<int> patch)
        {
            if (patch.Count <= 1) return false;
            var set = new HashSet<int>(patch);
            for (int i = 0; i < patch.Count; i++)
            {
                int t = patch[i];
                if (IsBarrierTile(world, t)) return true;
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(t, d);
                    if (n >= 0 && set.Contains(n) && CrossesHardEdge(world, t, n)) return true;
                }
            }
            return false;
        }

        void CreateUnits(WorldData world, List<int> patch, int weight, Edit edit)
        {
            if (weight <= geometry.Target * 5 / 4 && !HasInternalBarrier(world, patch))
            {
                int id = NewId();
                foreach (int t in patch) Assign(t, id, edit);
            }
            else Partition(world, patch, edit, CancellationToken.None);
        }

        void MergeOpenedPasses(WorldData world, SortedSet<long> edges, Edit edit)
        {
            foreach (long face in edges)
            {
                int aTile = (int)(face >> 32), bTile = unchecked((int)face);
                int left = labels[aTile], right = labels[bTile];
                if (left <= 0 || right <= 0 || left == right) continue;
                if (CrossesHardEdge(world, aTile, bTile) || IsFallbackRiver(world, aTile) || IsFallbackRiver(world, bTile)) continue;
                var a = provinces[left];
                var b = provinces[right];
                if (a.Weight + b.Weight > geometry.Maximum) continue;
                int retain = a.Weight > b.Weight || (a.Weight == b.Weight && left < right) ? left : right;
                var moving = retain == left ? b.Tiles : a.Tiles;
                if (MergeCrossesOppositeBank(world, moving, retain)) continue;
                while (moving.Count != 0)
                {
                    int tile = moving[moving.Count - 1];
                    edit.Visited.Add(tile);
                    Assign(tile, retain, edit);
                }
            }
        }
    }
}
