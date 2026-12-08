using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Orbis.Flat
{
    /// <summary>Earth's named physical regions and the continents or ocean basins containing a pick.</summary>
    public sealed class EarthNaturalGeography : INaturalAtlas
    {
        const int MajorCount = 12;
        const int RegionMask = 0xfff;
        readonly int width, height;
        readonly NaturalPlace[] byId;
        readonly Rows land, marine, lakes;
        public IReadOnlyList<NaturalPlace> Places { get; }

        public static INaturalAtlas Read(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            using (var stream = new MemoryStream(data, false))
            using (var reader = new BinaryReader(stream, Encoding.UTF8))
                return new EarthNaturalGeography(reader);
        }

        EarthNaturalGeography(BinaryReader reader)
        {
            if (reader.ReadUInt32() != 0x31474e4f) throw new InvalidDataException("Invalid Earth geography header.");
            width = reader.ReadUInt16();
            height = reader.ReadUInt16();
            int count = reader.ReadUInt16();
            if (width == 0 || height == 0 || count < MajorCount || count > RegionMask)
                throw new InvalidDataException("Invalid Earth geography dimensions or label count.");

            byId = new NaturalPlace[count + 1]; // Zero means no named subregion at this point.
            var places = new List<NaturalPlace>(count);
            for (int id = 1; id <= count; id++)
            {
                string name = reader.ReadString(), kind = reader.ReadString();
                double longitude = reader.ReadSingle(), latitude = reader.ReadSingle();
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(kind) ||
                    !(longitude >= -180 && longitude <= 180 && latitude >= -90 && latitude <= 90))
                    throw new InvalidDataException("Invalid Earth geography label.");
                byId[id] = new NaturalPlace(name, kind, longitude, latitude, reader.ReadByte(), id <= MajorCount);
                places.Add(byId[id]);
            }
            Places = places.AsReadOnly();
            land = new Rows(reader, width, height, count, false);
            marine = new Rows(reader, width, height, count, false);
            lakes = new Rows(reader, width, height, count, true);
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Unexpected bytes after Earth geography rows.");
        }

        public NaturalAddress Lookup(double longitude, double latitude, WaterKind surface)
        {
            if (double.IsNaN(longitude) || double.IsInfinity(longitude) ||
                double.IsNaN(latitude) || double.IsInfinity(latitude)) return default;
            longitude %= 360.0;
            if (longitude < -180) longitude += 360;
            if (longitude >= 180) longitude -= 360;
            int x = Math.Min(width - 1, (int)((longitude + 180.0) * (width / 360.0)));
            int y = (int)((Math.Max(-90.0, Math.Min(90.0, latitude)) + 90.0) * (height / 180.0));
            y = Math.Min(height - 1, y);
            int address = (FlatTerrainAnalysis.Ocean(surface) ? marine : land).At(x, y);
            int region = address & RegionMask;
            if (surface == WaterKind.Lake)
            {
                int namedLake = lakes.At(x, y);
                if (namedLake != 0) region = namedLake;
            }
            return new NaturalAddress(byId[address >> 12], byId[region]);
        }

        // Each row stores only the places where the address changes. A pick binary-searches one row.
        sealed class Rows
        {
            readonly int[] offsets;
            readonly ushort[] starts, values;

            public Rows(BinaryReader reader, int width, int height, int placeCount, bool lakeOverlay)
            {
                offsets = new int[height + 1];
                for (int y = 0; y <= height; y++)
                {
                    offsets[y] = reader.ReadInt32();
                    if (y == 0 ? offsets[y] != 0 : offsets[y] <= offsets[y - 1] || offsets[y] - offsets[y - 1] > width)
                        throw new InvalidDataException("Invalid Earth geography row offsets.");
                }
                int total = offsets[height];
                if (total > (reader.BaseStream.Length - reader.BaseStream.Position) / 4)
                    throw new InvalidDataException("Truncated Earth geography rows.");
                starts = new ushort[total];
                values = new ushort[total];
                for (int y = 0; y < height; y++)
                {
                    int previous = -1;
                    for (int i = offsets[y]; i < offsets[y + 1]; i++)
                    {
                        int start = starts[i] = reader.ReadUInt16();
                        int value = values[i] = reader.ReadUInt16();
                        int region = value & RegionMask, major = value >> 12;
                        if (start <= previous || start >= width || (previous < 0 && start != 0) ||
                            region > placeCount || (region > 0 && region <= MajorCount) ||
                            (lakeOverlay ? major != 0 : major < 1 || major > MajorCount))
                            throw new InvalidDataException("Invalid Earth geography run.");
                        previous = start;
                    }
                }
            }

            public int At(int x, int y)
            {
                int low = offsets[y], high = offsets[y + 1];
                while (high - low > 1)
                {
                    int middle = low + ((high - low) >> 1);
                    if (starts[middle] <= x) low = middle;
                    else high = middle;
                }
                return values[low];
            }
        }
    }
}
