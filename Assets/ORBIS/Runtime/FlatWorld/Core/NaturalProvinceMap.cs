using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Orbis.Flat
{
    /// <summary>Persistent geographic units on the wrapped four-neighbour land graph. River beds belong to land.</summary>
    public sealed partial class NaturalProvinceMap
    {
        const int Open = -1;
        const int Pending = -2;
        const int WeightUnit = 1024;
        const double EarthRadiusKm = 6371.0088;
        // Measured French CK3 holdings are of order 1,000–2,000 km². At coarse resolution
        // one cell can already exceed this: retain a visible multi-cell unit there.
        const double HoldingKm2 = 1800;
        const int MinimumEquatorialCells = 8;

        sealed class Province
        {
            internal readonly List<int> Tiles = new List<int>();
            internal readonly IReadOnlyList<int> Members;
            internal int Weight;
            internal double Area;
            internal Province() { Members = Tiles.AsReadOnly(); }
        }

        sealed class Geometry
        {
            internal readonly int Width, Height, Target, Maximum, RestoreMaximum, Bands;
            internal readonly uint Seed;
            internal readonly int[] Weight, Columns, Phase;
            internal readonly double[] Area;

            internal Geometry(WorldData world)
            {
                Width = world.Width;
                Height = world.Height;
                Seed = FMath.Seed(world.Seed);
                Target = (int)Math.Round(WeightUnit * NominalTilesAt(Width, Height, Height / 2));
                Maximum = Target * 7 / 4;
                // Earth carries authentic CK3 Eurasia + EU5 global provinces and impassable ranges (Amazon/Congo/Sahara/
                // Greenland/Antarctica/Rub' al Khali blocks can be larger than the procedural holding cap); procedural presets keep Maximum unchanged.
                RestoreMaximum = world.Preset == TerrainPreset.Earth
                    ? Math.Max(Maximum, (int)Math.Ceiling(WeightUnit * (2200000.0 / Math.Max(1.0, TileAreaKm2(Width, Height, Height / 2)))))
                    : Maximum;
                Bands = Math.Max(1, (int)Math.Round(Height / Math.Sqrt((double)Target / WeightUnit)));
                Area = new double[Height];
                Weight = new int[Height];
                for (int row = 0; row < Height; row++)
                {
                    Area[row] = TileAreaKm2(Width, Height, row);
                    Weight[row] = ProjectedWeight(Height, row);
                }
                Columns = new int[Bands];
                Phase = new int[Bands];
                for (int band = 0; band < Bands; band++)
                {
                    int row = (2 * band + 1) * Height / (2 * Bands);
                    double side = (double)Height / Bands;
                    Columns[band] = Math.Max(1, (int)Math.Round(Width * Weight[row] * side / Target));
                    Phase[band] = (int)(FMath.Hash(Seed ^ (uint)band) % (uint)Width);
                }
            }
        }

        readonly Geometry geometry;
        readonly int[] labels, slots;
        readonly int[] terrain;
        readonly Dictionary<int, Province> provinces = new Dictionary<int, Province>();
        IReadOnlyList<int> changed = Array.Empty<int>();
        public int NextId { get; private set; } = 1;
        public int Count => provinces.Count;
        public int Revision { get; private set; }
        public int LastVisitedTiles { get; private set; }
        public bool LastLandMaskChanged { get; private set; }
        public IReadOnlyList<int> LastChangedTiles => changed;

        NaturalProvinceMap(Geometry geometry)
        {
            this.geometry = geometry;
            int count = geometry.Width * geometry.Height;
            labels = new int[count];
            slots = new int[count];
            terrain = new int[count];
        }

        public int ProvinceAt(int tile) => (uint)tile < (uint)labels.Length ? labels[tile] : 0;
        public IReadOnlyList<int> TilesOf(int province) =>
            provinces.TryGetValue(province, out var group) ? group.Members : Array.Empty<int>();
        public double AreaKm2(int province) => provinces.TryGetValue(province, out var group) ? group.Area : 0;

        public static double TileAreaKm2(int width, int height, int row)
        {
            double step = Math.PI / height, centre = (row + .5) * step - Math.PI / 2;
            return EarthRadiusKm * EarthRadiusKm * (2 * Math.PI / width) * 2 * Math.Cos(centre) * Math.Sin(step / 2);
        }

        // Limit projected width close to the poles so the topmost row does not
        // become a single extremely long territory. Physical area still uses the true latitude.
        static int ProjectedWeight(int height, int row) =>
            (int)Math.Round(WeightUnit * Math.Max(.32, Math.Cos(((row + .5) / height - .5) * Math.PI)));

        internal static double NominalTilesAt(int width, int height, int row)
        {
            double equatorial = Math.Max(MinimumEquatorialCells, HoldingKm2 / TileAreaKm2(width, height, height / 2));
            return equatorial * ProjectedWeight(height, height / 2) / ProjectedWeight(height, row);
        }

        public static NaturalProvinceMap Build(WorldData world, CancellationToken cancel)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            cancel.ThrowIfCancellationRequested();
            var result = new NaturalProvinceMap(new Geometry(world));
            for (int tile = 0; tile < world.Count; tile++)
            {
                if ((tile & 4095) == 0) cancel.ThrowIfCancellationRequested();
                result.terrain[tile] = Signature(world, tile);
                if (result.terrain[tile] != 0) result.labels[tile] = Open;
            }
            if (world.Preset == TerrainPreset.Earth)
                result.ApplyEarthTemplate(world, cancel);
            result.Partition(world, null, null, cancel);
            result.Revision = 1;
            result.LastVisitedTiles = world.Count;
            return result;
        }

        public static NaturalProvinceMap Restore(WorldData world, int[] labels, int nextId)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (labels == null || labels.Length != world.Count || nextId < 1 || nextId == int.MaxValue)
                throw new InvalidDataException("Invalid natural province dimensions or next ID.");
            var map = new NaturalProvinceMap(new Geometry(world)) { NextId = nextId };
            for (int tile = 0; tile < world.Count; tile++)
            {
                int id = labels[tile];
                map.terrain[tile] = Signature(world, tile);
                if (id < 0 || id >= nextId || (id == 0) != (map.terrain[tile] == 0))
                    throw new InvalidDataException("Natural province disagrees with land or ID range.");
                if (id == 0) continue;
                if (map.provinces.TryGetValue(id, out var existing) &&
                    existing.Weight > map.geometry.RestoreMaximum - map.WeightOf(tile))
                    throw new InvalidDataException("Natural province exceeds the maximum area.");
                map.Assign(tile, id, null);
            }
            var seen = new bool[world.Count];
            var queue = new Queue<int>();
            foreach (var pair in map.provinces)
            {
                int root = pair.Value.Tiles[0], count = 0;
                queue.Enqueue(root);
                seen[root] = true;
                while (queue.Count != 0)
                {
                    int tile = queue.Dequeue();
                    count++;
                    for (int d = 0; d < 4; d++)
                    {
                        int n = world.Neighbor(tile, d);
                        if (n < 0 || map.labels[n] != pair.Key || seen[n]) continue;
                        seen[n] = true;
                        queue.Enqueue(n);
                    }
                }
                if (count != pair.Value.Tiles.Count) throw new InvalidDataException("Disconnected natural province.");
            }
            map.Revision = 1;
            map.LastVisitedTiles = world.Count;
            return map;
        }

        public NaturalProvinceMap Clone()
        {
            var map = new NaturalProvinceMap(geometry)
            {
                NextId = NextId, Revision = Revision, LastVisitedTiles = LastVisitedTiles,
                LastLandMaskChanged = LastLandMaskChanged, changed = changed
            };
            Array.Copy(labels, map.labels, labels.Length);
            Array.Copy(slots, map.slots, slots.Length);
            Array.Copy(terrain, map.terrain, terrain.Length);
            foreach (var pair in provinces)
            {
                var copy = new Province { Weight = pair.Value.Weight, Area = pair.Value.Area };
                copy.Tiles.AddRange(pair.Value.Tiles);
                map.provinces.Add(pair.Key, copy);
            }
            return map;
        }

        void RequireDimensions(WorldData world)
        {
            if (world == null || world.Width != geometry.Width || world.Height != geometry.Height)
                throw new ArgumentException("World dimensions differ from this natural province map.", nameof(world));
        }

        int NewId()
        {
            if (NextId == int.MaxValue) throw new InvalidOperationException("Natural province IDs exhausted.");
            return NextId++;
        }

        internal void EnsureEditable()
        {
            // A valid sparse save can have a near-exhausted allocator. Reserve room
            // before any elevation or membership changes, including temporary splits.
            if ((long)NextId + 8L * labels.Length >= int.MaxValue)
                throw new InvalidOperationException("Insufficient natural province IDs for a terrain edit.");
        }

        int WeightOf(int tile) => geometry.Weight[tile / geometry.Width];

        void Assign(int tile, int id, Edit edit)
        {
            int old = labels[tile];
            if (old == id) return;
            if (edit != null)
            {
                edit.Visited.Add(tile);
                if (!edit.Original.ContainsKey(tile)) edit.Original.Add(tile, old);
            }
            int row = tile / geometry.Width;
            if (old > 0)
            {
                var previous = provinces[old];
                int slot = slots[tile], last = previous.Tiles.Count - 1, tail = previous.Tiles[last];
                previous.Tiles[slot] = tail;
                slots[tail] = slot;
                previous.Tiles.RemoveAt(last);
                previous.Weight -= geometry.Weight[row];
                previous.Area -= geometry.Area[row];
                if (last == 0) provinces.Remove(old);
            }
            labels[tile] = id;
            if (id <= 0) return;
            if (!provinces.TryGetValue(id, out var next)) provinces.Add(id, next = new Province());
            slots[tile] = next.Tiles.Count;
            next.Tiles.Add(tile);
            next.Weight += geometry.Weight[row];
            next.Area += geometry.Area[row];
        }
    }
}
