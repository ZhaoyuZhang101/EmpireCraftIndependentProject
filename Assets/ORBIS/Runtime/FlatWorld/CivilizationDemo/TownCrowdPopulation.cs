using System;

namespace Orbis.Flat
{
    internal static class TownCrowdPopulation
    {
        internal const int Capacity = 72;

        // Rural settlements have their own three-person crew and no independent census.
        // A seat's street sample comes from the same census as the resident work crew.
        internal static int StreetCount(bool village, int population, int crew, bool night)
        {
            if (village || population <= crew) return 0;
            int day = Math.Min(population - crew, Math.Min(Capacity, (int)Math.Ceiling(Math.Sqrt(population))));
            return night ? (day + 5) / 6 : day;
        }
    }
}
