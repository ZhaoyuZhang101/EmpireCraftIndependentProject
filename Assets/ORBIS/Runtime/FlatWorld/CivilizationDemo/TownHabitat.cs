using System;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // Sample a settlement's rural fringe at most once per fortnight. New animals join
    // the same finite population, movement simulation and save file as wild herds.
    internal static class TownHabitat
    {
        internal static void Survey(WorldData world, TownSite site, int day, float clearRadiusMetres = 18f)
        {
            if (!world.WildlifeInitialized || world.Wildlife.Count >= FlatWildlifeSimulation.MaxActors) return;
            if (world.HabitatSurveyDay.TryGetValue(site.Key, out int last) && day < last + 14) return;
            world.HabitatSurveyDay[site.Key] = day;
            double x = PlanetCoordinateSystem.MapU(site.Location) * world.Width;
            double y = PlanetCoordinateSystem.MapV(site.Location) * world.Height;
            float baseRing = Mathf.Max(18f, clearRadiusMetres + 12f);
            double reach = site.Scale * (baseRing + 24f) * world.Width / PlanetCoordinateSystem.Tau;
            if (FlatHarvestResources.FindNearestHuntable(world, x, y, reach, out _) != null) return;
            uint seed = FMath.Hash(FMath.Seed(world.Seed) ^ (uint)site.Key ^ (uint)day);
            for (int probe = 0; probe < 18; probe++)
            {
                float angle = (seed % 360) * Mathf.Deg2Rad + probe * 2.399963f;
                var position = site.Offset(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (baseRing + probe % 14));
                double px = PlanetCoordinateSystem.MapU(position) * world.Width;
                double py = PlanetCoordinateSystem.MapV(position) * world.Height;
                int tile = FlatScrollMath.Tile(px, py, world.Width, world.Height);
                if (tile < 0 || !FlatWildlifeSimulation.GroundPoint(world, px, py)) continue;
                var species = (seed + (uint)probe) % 3 == 0 ? WildlifeSpecies.Deer : WildlifeSpecies.Rabbit;
                if (FlatWildlifeSimulation.HabitatSuitability(world, tile, species) <= 0) continue;
                var stock = FlatHarvestResources.Of(world);
                var actor = FlatWildlifeSimulation.SpawnWildActor(world, stock.NextSpawnedActorId, tile, species, seed);
                if (actor == null) continue;
                stock.NextSpawnedActorId++;
                actor.X = px; actor.Y = py;
                return;
            }
        }
    }
}
