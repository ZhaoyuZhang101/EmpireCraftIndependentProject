using System.Collections.Generic;

namespace Orbis.Flat
{
    // Coordinates are geographic degrees. The anchor is a point on the named feature.
    public sealed class NaturalPlace
    {
        public readonly string Name, Kind;
        public readonly double Longitude, Latitude;
        public readonly int Rank;
        public readonly bool IsMajor;

        public NaturalPlace(string name, string kind, double longitude, double latitude, int rank, bool isMajor = false)
        {
            Name = name;
            Kind = kind;
            Longitude = longitude;
            Latitude = latitude;
            Rank = rank;
            IsMajor = isMajor;
        }
    }

    public readonly struct NaturalAddress
    {
        public readonly NaturalPlace Major, Region;

        public NaturalAddress(NaturalPlace major, NaturalPlace region = null)
        {
            Major = major;
            Region = region;
        }
    }

    public interface INaturalAtlas
    {
        IReadOnlyList<NaturalPlace> Places { get; }
        // Use the surface at the pick, which may differ from the coarse tile at a coastline.
        NaturalAddress Lookup(double longitude, double latitude, WaterKind surface);
    }
}
