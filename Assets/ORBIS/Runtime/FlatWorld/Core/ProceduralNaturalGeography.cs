using System;
using System.Collections.Generic;
using System.Threading;

namespace Orbis.Flat
{
    public static partial class ProceduralNaturalGeography
    {
        internal static int SampleWidth(int sourceWidth) => Math.Min(256, sourceWidth);

        // Capture is called on the owning thread. The returned builder holds no WorldData,
        // terrain-facts or live simulation arrays, even while an edit/reload is in flight.
        public static Func<CancellationToken, INaturalAtlas> Capture(WorldData world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            var grid = new Raster(world);
            return cancel => new Builder(grid, cancel).Build();
        }

        sealed class Raster
        {
            public readonly int Width, Height, Count, SourceWidth;
            public readonly uint Seed;
            public readonly WaterKind[] Water;
            public readonly short[] Bed;
            public readonly Landform[] Form;
            public readonly ushort[] Relief;
            public readonly int[] LakeSample, RiverSample, RiverReceiver;
            readonly int[] centreX, centreY;

            public Raster(WorldData world)
            {
                Width = SampleWidth(world.Width);
                Height = Width / 2;
                Count = Width * Height;
                SourceWidth = world.Width;
                Seed = FMath.Seed(world.Seed) ^ FMath.Hash((uint)world.Preset);
                Water = new WaterKind[Count];
                Bed = new short[Count];
                Form = new Landform[Count];
                Relief = new ushort[Count];
                LakeSample = new int[Count];
                RiverSample = new int[Count];
                RiverReceiver = new int[Count];
                centreX = new int[Width];
                centreY = new int[Height];
                for (int x = 0; x < Width; x++) centreX[x] = (2 * x + 1) * SourceWidth / (2 * Width);
                for (int y = 0; y < Height; y++) centreY[y] = (2 * y + 1) * world.Height / (2 * Height);
                var facts = world.Facts;
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x, tile = Centre(i);
                    Water[i] = world.Water[tile];
                    Bed[i] = world.Elevation[tile];
                    if (facts != null)
                    {
                        Form[i] = facts.Forms[tile];
                        Relief[i] = (ushort)Math.Min(ushort.MaxValue, Math.Max(0, facts.Relief[tile]));
                    }
                    LakeSample[i] = Water[i] == WaterKind.Lake ? tile : -1;
                    RiverSample[i] = Water[i] == WaterKind.River ? tile : -1;
                    RiverReceiver[i] = -1;
                    if (Width == SourceWidth) continue;
                    // Keep subcell freshwater at its real coordinate. At most nine source
                    // samples per atlas cell, independent of the world's tile count.
                    for (int sy = 1; sy <= 5; sy += 2)
                    for (int sx = 1; sx <= 5; sx += 2)
                    {
                        int tx = (6 * x + sx) * SourceWidth / (6 * Width);
                        int ty = (6 * y + sy) * world.Height / (6 * Height);
                        int source = ty * SourceWidth + tx;
                        // Unevenly sized bins can straddle a source cell centre.
                        if (CellOfSource(source) != i) continue;
                        if (world.Water[source] == WaterKind.Lake && LakeSample[i] < 0) LakeSample[i] = source;
                        if (world.Water[source] == WaterKind.River && (RiverSample[i] < 0 ||
                            world.Runoff[source] > world.Runoff[RiverSample[i]])) RiverSample[i] = source;
                    }
                }
                // Follow the actual channel across coarse bins. Missing drainage (-1) is
                // distinct from a known outlet (-2) when reading painted or older maps.
                int steps = 4 * ((SourceWidth + Width - 1) / Width);
                for (int i = 0; i < Count; i++)
                {
                    int tile = RiverSample[i];
                    if (tile < 0 || world.Downstream[tile] < 0) continue;
                    RiverReceiver[i] = -2;
                    for (int step = 0; step < steps; step++)
                    {
                        int next = world.Downstream[tile];
                        if ((uint)next >= world.Count || tile == next || world.Water[next] != WaterKind.River) break;
                        tile = next;
                        int cell = CellOfSource(tile);
                        if (cell == i || RiverSample[cell] < 0) continue;
                        RiverReceiver[i] = cell;
                        break;
                    }
                }
            }

            int CellOfSource(int tile)
            {
                int x = tile % SourceWidth, y = tile / SourceWidth;
                return (2 * y + 1) * Height / SourceWidth * Width + (2 * x + 1) * Width / (2 * SourceWidth);
            }

            public int Centre(int i) => centreY[i / Width] * SourceWidth + centreX[i % Width];
            public void Coordinates(int source, out double lon, out double lat)
            {
                lon = ((source % SourceWidth + .5) / SourceWidth - .5) * 360;
                lat = ((source / SourceWidth + .5) / (SourceWidth / 2) - .5) * 180;
            }
        }

        sealed class Atlas : INaturalAtlas
        {
            readonly int width, height;
            readonly WaterKind[] water;
            readonly int[] continents, oceans, regions, lakes, rivers;
            public IReadOnlyList<NaturalPlace> Places { get; }

            public Atlas(Raster grid, List<NaturalPlace> places, int[] continents, int[] oceans,
                int[] regions, int[] lakes, int[] rivers)
            {
                width = grid.Width;
                height = grid.Height;
                water = grid.Water;
                Places = places.AsReadOnly();
                this.continents = continents;
                this.oceans = oceans;
                this.regions = regions;
                this.lakes = lakes;
                this.rivers = rivers;
            }

            NaturalPlace Place(int id) => id == 0 ? null : Places[id - 1];

            public NaturalAddress Lookup(double longitude, double latitude, WaterKind surface)
            {
                if (double.IsNaN(longitude) || double.IsInfinity(longitude) ||
                    double.IsNaN(latitude) || double.IsInfinity(latitude)) return default;
                double lon = longitude % 360;
                int x = FMath.Wrap((int)Math.Floor((lon + 180) * width / 360), width);
                int y = FMath.Clamp((int)Math.Floor((Math.Max(-90, Math.Min(90, latitude)) + 90) * height / 180), 0, height - 1);
                int i = y * width + x;
                bool ocean = FlatTerrainAnalysis.Ocean(surface);
                int region = ocean == FlatTerrainAnalysis.Ocean(water[i]) ? regions[i] : 0;
                if (surface == WaterKind.Lake) region = lakes[i];
                if (surface == WaterKind.River && rivers[i] != 0) region = rivers[i];
                return new NaturalAddress(Place(ocean ? oceans[i] : continents[i]), Place(region));
            }
        }

        enum Feature : byte
        {
            None, Continent, Archipelago, Ocean, Island, Peninsula, Bay, Plain, Hills,
            Plateau, Mountains, Range, Basin, Valley, Lake, River
        }

        static readonly string[] Kinds = { "", "大陆", "群岛", "大洋", "岛屿", "半岛", "海湾", "平原", "丘陵",
            "高原", "山地", "山脉", "盆地", "河谷", "湖泊", "河流" };
        static readonly string[] Suffixes = { "", "大陆", "群岛", "洋", "岛", "半岛", "湾", "平原", "丘陵",
            "高原", "山地", "山脉", "盆地", "河谷", "湖", "河" };
        const string First = "苍白青紫丹银赤碧晴芦岚松星玄镜澄玉金长霁暮云霜远初怀秋栖沉望新鸣";
        const string Second = "岚汐岫棠杉枫榆榛槐柏桐萝梧芷苇溪峤霄弦晖羽虹泉芒珀遥舟澜珑桦萤筠";

        sealed partial class Builder
        {
            readonly Raster grid;
            readonly CancellationToken cancel;
            readonly List<NaturalPlace> places = new List<NaturalPlace>();
            readonly HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            readonly int[] continents, oceans, regions, lakes, rivers;

            int Name(Feature kind, int cell, int rank, bool major = false, int source = -1)
            {
                if (source < 0) source = grid.Centre(cell);
                grid.Coordinates(source, out double lon, out double lat);
                uint key = FMath.Hash(grid.Seed ^ FMath.Hash((uint)(cell + 1)) ^ (uint)kind * 2654435761u);
                int possibilities = First.Length * Second.Length;
                int candidate = (int)(key % (uint)possibilities);
                string name = null;
                for (int attempt = 0; attempt < possibilities; attempt++)
                {
                    char first = First[candidate / Second.Length], second = Second[candidate % Second.Length];
                    candidate = (candidate + 1) % possibilities;
                    if (first == second) continue;
                    string option = string.Concat(first, second, Suffixes[(int)kind]);
                    if (names.Add(option)) { name = option; break; }
                }
                if (name == null)
                {
                    // The per-kind catalogue limits are far below the two-syllable
                    // vocabulary. A longer unique name also covers future larger lists.
                    int ordinal = places.Count;
                    string tail = "";
                    do { tail = Second[ordinal % Second.Length] + tail; ordinal /= Second.Length; }
                    while (ordinal > 0);
                    name = "阿尔" + tail + Suffixes[(int)kind];
                    names.Add(name);
                }
                places.Add(new NaturalPlace(name, Kinds[(int)kind], lon, lat, rank, major));
                return places.Count;
            }
        }
    }
}
