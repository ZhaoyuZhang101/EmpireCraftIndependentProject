using System;

namespace Orbis.Flat
{
    internal static class TownCrowdPopulation
    {
        // Supports dense multi-ring metropolises in 2-4 GPU instanced draw calls while
        // keeping every resident + work crew individually silhouette-pickable (240 + 12 <= 288).
        internal const int Capacity = 240;
        internal const float DefaultCityInternalAreaSqM = 846.6f;

        // Rural settlements have their own three-person crew and no independent census.
        // For cities, the visible street crowd scales directly with internal urban area (m²)
        // so larger, expanded cities naturally teem with proportionally more citizens,
        // bounded by real city census and GPU instancing capacity.
        internal static int StreetCount(bool village, int population, int crew, bool night) =>
            StreetCount(village, population, crew, night, DefaultCityInternalAreaSqM);

        internal static int StreetCount(bool village, int population, int crew, bool night, float internalAreaSqM)
        {
            if (village || population <= crew) return 0;
            float effectiveArea = Math.Max(140f, internalAreaSqM);
            // ~4.55 pedestrians per 100 m² of active urban interior, gently modulated by census vitality (0.78..1.12).
            float vitality = 0.78f + 0.34f * Math.Min(1f, (float)Math.Log10(Math.Max(10, population)) / 4.2f);
            int byArea = (int)Math.Ceiling((effectiveArea / 100f) * 4.55f * vitality);
            int day = Math.Min(population - crew, Math.Min(Capacity, Math.Max(6, byArea)));
            return night ? (day + 5) / 6 : day;
        }
    }
}
