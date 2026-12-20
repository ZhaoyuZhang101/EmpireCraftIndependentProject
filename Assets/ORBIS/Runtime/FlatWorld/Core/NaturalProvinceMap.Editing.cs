using System;
using System.Collections.Generic;
using System.Threading;

namespace Orbis.Flat
{
    public sealed partial class NaturalProvinceMap
    {
        sealed class Edit
        {
            internal readonly HashSet<int> Visited = new HashSet<int>();
            internal readonly Dictionary<int, int> Original = new Dictionary<int, int>();
        }

        sealed class Component
        {
            internal readonly List<int> Tiles = new List<int>();
            internal int Weight;
            internal int First = int.MaxValue;
        }

        public void ReconcileAfterRebuild(WorldData world, CancellationToken cancel)
        {
            RequireDimensions(world);
            var dirty = new List<int>();
            for (int tile = 0; tile < labels.Length; tile++)
            {
                if ((tile & 4095) == 0) cancel.ThrowIfCancellationRequested();
                // Channels can move between otherwise unchanged dry cells. A legacy Earth
                // map keeps its provisional partition until the real survey is attached.
                if (terrain[tile] != Signature(world, tile) ||
                    !world.LegacyProvincesAwaitEarthSurvey && labels[tile] > 0 &&
                    CrossesOppositeRiverBank(world, tile, labels[tile])) dirty.Add(tile);
            }
            cancel.ThrowIfCancellationRequested();
            UpdateLocal(world, dirty);
            LastVisitedTiles = world.Count;
        }

        public void UpdateLocal(WorldData world, IEnumerable<int> dirtyTiles) =>
            UpdateLocal(world, dirtyTiles, null);

        internal void UpdateLocal(WorldData world, IEnumerable<int> dirtyTiles, Func<int,bool> preserveSettlement)
        {
            RequireDimensions(world);
            if (dirtyTiles == null) throw new ArgumentNullException(nameof(dirtyTiles));
            var edit = new Edit();
            var affected = new HashSet<int>();
            foreach (int tile in dirtyTiles)
            {
                if ((uint)tile >= (uint)labels.Length) continue;
                int tx = tile % world.Width, ty = tile / world.Width;
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int n = world.Index(tx + dx, ty + dy);
                    if (n >= 0) affected.Add(n);
                }
            }
            var cells = new List<int>(affected);
            cells.Sort();
            var cuts = new SortedSet<int>();
            var terrainEdits = new List<int>();
            var grading = new SortedDictionary<int, int>();
            var reopened = new SortedSet<long>();
            var samples = new List<(int Tile, int Next)>();
            var newLand = new List<int>();
            foreach (int tile in cells)
            {
                edit.Visited.Add(tile);
                // A fingerprint samples the four local heights on both sides of the crest.
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(tile, d);
                    if (n >= 0) edit.Visited.Add(n);
                }
                int previous = terrain[tile], next = Signature(world, tile);
                if (previous == next) continue;
                if (samples.Count == 0) EnsureEditable();
                samples.Add((tile, next));
                if (previous == 0) newLand.Add(tile);
                else if (next == 0)
                {
                    cuts.Add(labels[tile]);
                    Assign(tile, 0, edit);
                }
                else
                {
                    bool terrainBreak = StrongBarrier(previous) != StrongBarrier(next);
                    int heightChange = Math.Abs(Bed(previous) - Bed(next));
                    if (heightChange != 0) grading.Add(tile, Bed(previous));
                    for (int d = 0; d < 4; d++)
                    {
                        int n = world.Neighbor(tile, d);
                        if (n < 0 || terrain[n] == 0 || FlatTerrainAnalysis.AreaWater(world.Water[n])) continue;
                        int oldGrade = Math.Abs(Bed(previous) - Bed(terrain[n]));
                        int newGrade = Math.Abs(world.Elevation[tile] - world.Elevation[n]);
                        if (heightChange != 0 && newGrade >= CliffMeters) terrainBreak = true;
                        if ((StrongBarrier(previous) || StrongBarrier(terrain[n]) || oldGrade >= CliffMeters / 2) &&
                            newGrade < CliffMeters / 2 && !StrongBarrier(next) && !StrongBarrier(Signature(world, n)))
                            reopened.Add(((long)Math.Min(tile, n) << 32) | (uint)Math.Max(tile, n));
                    }
                    if (terrainBreak) terrainEdits.Add(tile);
                }
            }
            foreach (var sample in samples) terrain[sample.Tile] = sample.Next;
            foreach (int id in cuts)
            {
                if (provinces.ContainsKey(id)) Split(world, id, Components(world, id, null, edit), edit);
            }
            RepartitionGrading(world, grading, edit);
            SeparateLandforms(world, terrainEdits, edit);
            MergeOpenedPasses(world, reopened, edit);
            foreach (int tile in newLand) Assign(tile, Pending, edit);
            SettleOpenComponents(world, newLand, true, edit);

            // An incomplete channel may still leave a walkable route round its source.
            // Recheck the banks in the edited neighborhood even if the land mask did not change.
            var crossed = new SortedSet<int>();
            foreach (int tile in cells)
            {
                int id = labels[tile];
                if (id > 0 && !crossed.Contains(id) && CrossesOppositeRiverBank(world, tile, id)) crossed.Add(id);
            }
            if (crossed.Count > 0 && samples.Count == 0) EnsureEditable();
            foreach (int id in crossed)
                Split(world, id, Components(world, id, null, edit, cutBanks: true), edit, geological: true);

            if (preserveSettlement != null && edit.Original.Count != 0)
                PreserveOccupiedBasins(world, edit, preserveSettlement);

            var result = new List<int>();
            foreach (var pair in edit.Original)
                if (pair.Value != labels[pair.Key]) result.Add(pair.Key);
            result.Sort();
            changed = result.AsReadOnly();
            LastLandMaskChanged = cuts.Count != 0 || newLand.Count != 0;
            LastVisitedTiles = edit.Visited.Count;
            if (result.Count != 0) Revision++;
        }

        // Removing a pass or regrading a terrace may join two settled
        // catchments. Only in those merged units, retain the previous seam.
        // Intersecting with the newly surveyed land keeps every new channel,
        // coast and ridge. Detached pieces cannot share a disjoint ID.
        void PreserveOccupiedBasins(WorldData world, Edit edit, Func<int,bool> occupied)
        {
            int Old(int tile) => edit.Original.TryGetValue(tile, out int id) ? id : labels[tile];
            var touched = new SortedSet<int>();
            foreach (var pair in edit.Original)
                if (labels[pair.Key] > 0 && pair.Value != labels[pair.Key]) touched.Add(labels[pair.Key]);
            foreach (int id in touched)
            {
                var members = provinces[id].Tiles;
                int first = 0;
                bool merged = false;
                foreach (int tile in members)
                {
                    edit.Visited.Add(tile);
                    if (!occupied(tile)) continue;
                    if (first > 0 && first != Old(tile)) { merged = true; break; }
                    first = Old(tile);
                }
                if (!merged) continue;
                var remaining = new HashSet<int>(members);
                var pieces = new List<Component>();
                foreach (int start in members)
                {
                    if (!remaining.Remove(start)) continue;
                    int origin = Old(start);
                    var part = new Component();
                    part.Tiles.Add(start);
                    for (int i = 0; i < part.Tiles.Count; i++)
                    {
                        int tile = part.Tiles[i];
                        edit.Visited.Add(tile);
                        part.First = Math.Min(tile, part.First);
                        part.Weight += WeightOf(tile);
                        for (int d = 0; d < 4; d++)
                        {
                            int n = world.Neighbor(tile,d);
                            if (n >= 0 && labels[n] == id && Old(n) == origin && remaining.Remove(n))
                                part.Tiles.Add(n);
                        }
                    }
                    pieces.Add(part);
                }
                pieces.Sort((a,b) => a.Weight != b.Weight ? b.Weight.CompareTo(a.Weight) : a.First.CompareTo(b.First));
                // Prefer the old occupants of the retained ID, including
                // when its neighbours have more tiles after a terrace edit.
                var keep = pieces.Find(p => Old(p.First) == id) ?? pieces[0];
                foreach (var part in pieces)
                {
                    if (part == keep) continue;
                    int origin = Old(part.First);
                    int target = origin > 0 && !provinces.ContainsKey(origin) ? origin : NewId();
                    foreach (int tile in part.Tiles) Assign(tile,target,edit);
                }
            }
        }

        const int CliffMeters = 600;

        List<Component> Components(WorldData world, int id, HashSet<int> excluded, Edit edit, bool cutBanks = false)
        {
            var groups = new List<Component>();
            var seen = new HashSet<int>();
            var bank = cutBanks ? new HashSet<int>() : null;
            var members = provinces[id].Tiles;
            if (cutBanks)
            {
                // Keep growth order identical to a reload, without reordering the membership index.
                members = new List<int>(members);
                members.Sort();
            }
            foreach (int tile in members)
            {
                edit?.Visited.Add(tile);
                if ((excluded != null && excluded.Contains(tile)) || !seen.Add(tile)) continue;
                var part = new Component();
                part.Tiles.Add(tile);
                bank?.Clear();
                bank?.Add(tile);
                for (int head = 0; head < part.Tiles.Count; head++)
                {
                    int t = part.Tiles[head];
                    part.Weight += WeightOf(t);
                    part.First = Math.Min(t, part.First);
                    for (int d = 0; d < 4; d++)
                    {
                        int n = world.Neighbor(t, d);
                        if (n < 0) continue;
                        edit?.Visited.Add(n);
                        if (labels[n] != id || (excluded != null && (excluded.Contains(n) ||
                            Math.Abs(world.Elevation[t] - world.Elevation[n]) >= CliffMeters || RiverCurveCrossing(world, t, n) != 0))) continue;
                        if (seen.Contains(n)) continue;
                        // A single blocked step is insufficient at bends. Check the growing bank
                        // against every face of the candidate, including the far side of a channel.
                        if (cutBanks && CrossesOppositeRiverBank(world, n, id, bank)) continue;
                        seen.Add(n);
                        bank?.Add(n);
                        part.Tiles.Add(n);
                    }
                }
                groups.Add(part);
            }
            groups.Sort((a, b) => a.Weight != b.Weight ? b.Weight.CompareTo(a.Weight) : a.First.CompareTo(b.First));
            return groups;
        }

        void Split(WorldData world, int old, List<Component> parts, Edit edit, bool geological = false)
        {
            // The largest surviving landmass retains the persistent ID, including
            // on a sea cut through a one-cell neck. Only detached pieces change.
            for (int i = 1; i < parts.Count; i++)
            {
                var part = parts[i];
                int target = !geological && part.Weight < geometry.Target / 2
                    ? NeighborFor(world, part.Tiles, part.Weight, old, 1, false, edit, out _) : 0;
                if (target == 0) target = NewId();
                foreach (int tile in part.Tiles) Assign(tile, target, edit);
            }
        }

        void SeparateLandforms(WorldData world, List<int> terrainEdits, Edit edit)
        {
            if (terrainEdits.Count == 0) return;
            var ids = new SortedSet<int>();
            foreach (int tile in terrainEdits) if (labels[tile] > 0) ids.Add(labels[tile]);
            var open = new List<int>();
            foreach (int id in ids)
            {
                // A brush may complete a range or river one cell at a time. Reinspect all
                // existing crests and river reaches in this bounded unit.
                var barriers = new HashSet<int>();
                bool hasRiver = false;
                foreach (int tile in provinces[id].Tiles)
                {
                    if (IsBarrierTile(world, tile))
                    {
                        barriers.Add(tile);
                        if (IsFallbackRiver(world, tile)) hasRiver = true;
                    }
                    if (!hasRiver)
                    {
                        for (int d = 0; d < 4; d++)
                        {
                            int n = world.Neighbor(tile, d);
                            if (n >= 0 && labels[n] == id && RiverCurveCrossing(world, tile, n) != 0)
                            {
                                hasRiver = true;
                                break;
                            }
                        }
                    }
                }
                var parts = Components(world, id, barriers, edit);
                // A river strictly separates its two banks regardless of bank width.
                // An isolated raised summit or ordinary grading does not disturb established territory.
                if (parts.Count < 2 || (!hasRiver && parts[1].Weight < geometry.Target * 2 / 5)) continue;
                foreach (int tile in barriers)
                {
                    Assign(tile, Open, edit);
                    open.Add(tile);
                }
                Split(world, id, parts, edit, true);
            }
            if (open.Count == 0) return;
            open.Sort();
            var heap = new FloodHeap();
            foreach (int tile in open)
            {
                bool tileRiver = IsFallbackRiver(world, tile);
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(tile, d);
                    if (n < 0) continue;
                    edit.Visited.Add(n);
                    if (labels[n] > 0 && RiverCurveCrossing(world, tile, n) == 0 &&
                        (tileRiver || (!IsFallbackRiver(world, n) && !CrossesOppositeRiverBank(world, tile, labels[n]))))
                        heap.Push(tile, ((long)Edge(world, tile, n) << 32) | (uint)labels[n]);
                }
            }
            Grow(world, heap, edit, CancellationToken.None, barrierPass: true);
            SettleOpenComponents(world, open, false, edit);
        }

        void SettleOpenComponents(WorldData world, List<int> cells, bool allowRedistribution, Edit edit)
        {
            var remaining = new HashSet<int>(cells);
            foreach (int tile in cells)
            {
                if (labels[tile] >= 0 || !remaining.Remove(tile)) continue;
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
                        if (labels[n] < 0 && remaining.Remove(n)) patch.Add(n);
                    }
                }
                patch.Sort();
                foreach (int t in patch) Assign(t, Open, edit);
                bool allBarrier = true;
                for (int i = 0; i < patch.Count; i++)
                    if (!IsBarrierTile(world, patch[i])) { allBarrier = false; break; }
                if (weight < geometry.Target * 3 / 4 && (allBarrier || !HasInternalBarrier(world, patch)))
                {
                    int id = NeighborFor(world, patch, weight, 0, 1, allowRedistribution, edit, out int anchor, barrierAttach: allBarrier);
                    if (id != 0)
                    {
                        var overflow = MakeRoom(world, id, anchor, weight, edit);
                        foreach (int t in patch) Assign(t, id, edit);
                        if (overflow != null) SettleOpenComponents(world, overflow, false, edit);
                        continue;
                    }
                }
                CreateUnits(world, patch, weight, edit);
            }
        }

        List<int> MakeRoom(WorldData world, int id, int anchor, int incoming, Edit edit)
        {
            var group = provinces[id];
            if (group.Weight + incoming <= geometry.Maximum) return null;
            // When every neighbour is full, keep the new patch with its existing
            // neighbour. Peel distant leaves of a rooted spanning tree; each
            // removal leaves the anchor and remaining old territory connected.
            var seen = new HashSet<int> { anchor };
            var order = new List<int> { anchor };
            for (int head = 0; head < order.Count; head++)
            {
                for (int d = 0; d < 4; d++)
                {
                    int n = world.Neighbor(order[head], d);
                    if (n < 0) continue;
                    edit.Visited.Add(n);
                    if (labels[n] == id && seen.Add(n)) order.Add(n);
                }
            }
            var overflow = new List<int>();
            for (int i = order.Count - 1; group.Weight + incoming > geometry.Maximum; i--)
            {
                int tile = order[i];
                Assign(tile, Pending, edit);
                overflow.Add(tile);
            }
            overflow.Sort();
            return overflow;
        }
    }
}
