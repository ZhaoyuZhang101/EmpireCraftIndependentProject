using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // The map draws a town enlarged about a thousand times (one "town metre" is up to 0.017 tile), so a whole
    // city sits on roughly one tile. Inside the city view everything is in real metres instead: the street
    // network grown by CityGrowth (FlatWorld/Core). The two are tied by one factor, so the river, coast and
    // hills a city sees are the ones drawn round its site on the map.
    internal sealed class CityViewTerrain : ICityTerrain
    {
        // The city's 3.6 km half extent covers the same ground as 60 town metres (the old three-ring town).
        public const float TownMetresPerCityMetre = 1f / 60f;
        public const double Cell = 40;
        public const double MapHalfExtent = 3600;
        readonly double half; readonly int n; readonly byte[] kind;   // 0 dry, 1 water, 2 steep

        CityViewTerrain(double halfExtent)
        {
            half = halfExtent; n = (int)Math.Ceiling(halfExtent * 2 / Cell);
            kind = new byte[n * n];
        }

        public CityViewTerrain(TownSettlement town, double halfExtent) : this(halfExtent)
        {
            int row = 0;
            Sample(town, ref row, long.MaxValue);
        }

        // Only the main thread reads live terrain. A worker receives the finished byte grid.
        bool Sample(TownSettlement town, ref int row, long deadline)
        {
            if (row >= n || town == null) { row = n; return true; }
            do
            {
                int j = row++;
                for (int i = 0; i < n; i++)
                {
                    var p = new Vector2((float)(-half + (i + .5) * Cell), (float)(-half + (j + .5) * Cell)) * TownMetresPerCityMetre;
                    var k = town.SampleUrbanTerrain(p);
                    kind[j * n + i] = (byte)(k == UrbanTerrainKind.River || k == UrbanTerrainKind.SeaWater ? 1 : k == UrbanTerrainKind.SteepSlope ? 2 : 0);
                }
            } while (row < n && System.Diagnostics.Stopwatch.GetTimestamp() < deadline);
            if (row < n) return false;
            // the crossroads itself is always buildable
            int c = n / 2;
            for (int j = Math.Max(0, c - 2); j <= Math.Min(n - 1, c + 2); j++)
                for (int i = Math.Max(0, c - 2); i <= Math.Min(n - 1, c + 2); i++) kind[j * n + i] = 0;
            return true;
        }

        internal sealed class Survey
        {
            readonly TownSettlement town;
            readonly TownSite site;
            readonly WorldData world;
            readonly int revision;
            readonly FlatTerrainFacts facts;
            readonly FlatGeographicSurface shore;
            readonly FlatRiverCurves rivers;
            readonly Func<Vector2, UrbanTerrainKind> probe;
            readonly CityViewTerrain terrain;
            int row;

            internal Survey(TownSettlement town, double halfExtent)
            {
                this.town = town;
                site = town.Site; world = town.WorkWorld;
                revision = world?.EffectiveTerrainRevision ?? 0;
                facts = world?.Facts; shore = world?.GeographicSurface; rivers = facts?.RiverCurves;
                probe = town.TerrainProbeOverride;
                terrain = new CityViewTerrain(halfExtent);
            }

            internal bool Matches(TownSettlement current) =>
                current == town && current.WorkWorld == world && (world?.EffectiveTerrainRevision ?? 0) == revision &&
                world?.Facts == facts && world?.GeographicSurface == shore && facts?.RiverCurves == rivers &&
                current.TerrainProbeOverride == probe &&
                (current.Site == site || current.Site != null && site != null && TownDemoView.SameGround(site, current.Site));

            internal bool Advance(long deadline) => terrain.Sample(town, ref row, deadline);
            internal CityViewTerrain Terrain => row == terrain.n ? terrain : throw new InvalidOperationException("City terrain survey is incomplete");
        }

        // Share of the four nearest samples that are of this kind, weighted bilinearly: shores come out as
        // straight slanted lines instead of 40 m stairs.
        double Share(double x, double y, byte what)
        {
            double fx = (x + half) / Cell - .5, fy = (y + half) / Cell - .5;
            int i0 = (int)Math.Floor(fx), j0 = (int)Math.Floor(fy); double tx = fx - i0, ty = fy - j0, sum = 0;
            for (int dj = 0; dj <= 1; dj++)
                for (int di = 0; di <= 1; di++)
                {
                    int i = Math.Max(0, Math.Min(n - 1, i0 + di)), j = Math.Max(0, Math.Min(n - 1, j0 + dj));
                    if (kind[j * n + i] == what) sum += (di == 0 ? 1 - tx : tx) * (dj == 0 ? 1 - ty : ty);
                }
            return sum;
        }
        public bool IsWater(double x, double y) => Share(x, y, 1) > .5;
        public bool IsSteep(double x, double y) => !IsWater(x, y) && Share(x, y, 2) > .5;
    }

    internal sealed class CityViewResult
    {
        public CityGrowth City; public CityLayout Layout; public int Era, Population; public string Name; public Exception Error;
    }

    internal static class CityViewBuilder
    {
        public static readonly string[] EraNames = { "部落", "聚落", "古城", "扩城", "近代", "都市" };
        // Population at which each earlier stage is taken to have ended when a city's history is replayed.
        static readonly int[] StagePopulation = { 900, 1500, 15000, 60000, 160000, int.MaxValue };
        // Cultures at or below this technology era (stone, copper) are still tribes; see TechResearchConfig.prehistoric_max_tier.
        const int TribalTier = 2;

        // Village, walled town, grown town by size; the modern stages by the realm's technology era
        // (tier 6 gunpowder, 7 industrial, 8 electrical, 9 modern).
        public static int EraOf(TownSite site)
        {
            if (site == null) return 1;
            if (site.Village || site.City == null)
            {
                // a hamlet goes by the city whose land it stands on, when it has one
                return site.City != null && TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(site.City)) <= TribalTier ? 0 : 1;
            }
            int tier = TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(site.City));
            if (tier <= TribalTier) return 0;
            if (tier >= 8) return 5;
            if (tier >= 6) return 4;
            return site.Population >= StagePopulation[2] ? 3 : 2;
        }

        public static int PopulationOf(TownSite site) => site == null || site.Village ? 600 :
            site.City?.PioneerMotherRealmId >= 0 ? site.Population : Math.Max(800, site.Population);

        // Main thread: reads the planet round the site and the directions of neighbouring cities.
        // Bare soil under the town, by the land it stands on.
        static (byte, byte, byte) SoilOf(TownSite site, TownSettlement town)
        {
            var world = town?.WorkWorld;
            if (world?.Biomes == null || site == null) return (166, 141, 98);
            double gx = PlanetCoordinateSystem.MapU(site.Location) * world.Width, gy = PlanetCoordinateSystem.MapV(site.Location) * world.Height;
            gx -= Math.Floor(gx / world.Width) * world.Width;
            int ix = Math.Max(0, Math.Min(world.Width - 1, (int)Math.Floor(gx))), iy = Math.Max(0, Math.Min(world.Height - 1, (int)Math.Floor(gy)));
            switch (world.Biomes[world.Index(ix, iy)])
            {
                case Biome.Desert: return (204, 178, 128);       // sand
                case Biome.Beach: return (198, 178, 136);
                case Biome.Steppe: return (178, 152, 104);       // dry loess
                case Biome.Rainforest: return (158, 106, 76);    // red earth
                case Biome.Woodland: return (138, 114, 82);      // dark forest loam
                case Biome.Taiga: return (126, 110, 90);
                case Biome.Tundra: return (138, 130, 114);
                case Biome.Alpine: return (142, 136, 124);       // scree
                case Biome.Snow: return (160, 158, 152);         // frozen ground
                case Biome.Wetland: return (114, 102, 82);       // peat
                default: return (166, 141, 98);                  // grassland loam
            }
        }

        public static CitySite MakeSite(TownSite site, TownSettlement town, IReadOnlyList<TownSite> all, CityViewTerrain terrain = null)
        {
            // stable across runs and machines (string.GetHashCode is not)
            ulong seed = (ulong)(uint)site.Key * 0x9E3779B97F4A7C15UL;
            foreach (char ch in site.Name ?? "") seed = (seed ^ ch) * 0x100000001B3UL;
            var citySite = new CitySite
            {
                Centre = new CityPoint(0, 0), Seed = seed, HalfExtent = CityViewTerrain.MapHalfExtent,
                FoundingScale = site.City != null && site.City.IsCapital() ? 2.5 : 1,
                // the town art numbers its forms 0 planned grid, 1 organic burg, 2 round/radial city
                Form = TownArchitecture.UrbanFormOf(site.ArchitectureFamily ?? site.Family) switch { 0 => CityForm.Grid, 2 => CityForm.Radial, _ => CityForm.Organic },
                Terrain = terrain ?? new CityViewTerrain(town, CityViewTerrain.MapHalfExtent),
                Soil = SoilOf(site, town)
            };
            // trunk roads lead to the nearest other cities
            var near = new List<(float distance, double bearing)>();
            if (all != null)
                foreach (var other in all)
                {
                    if (other == site || other.Village || other.Scale <= 0) continue;
                    var v = site.LocalMetres(other.Location);
                    if (v.sqrMagnitude > 1e-6f && !float.IsNaN(v.x)) near.Add((v.magnitude, Math.Atan2(v.y, v.x)));
                }
            near.Sort((a, b) => a.distance.CompareTo(b.distance));
            var bearings = new List<double>();
            void Add(double b)
            {
                foreach (double have in bearings) if (Math.Abs(Math.IEEERemainder(have - b, 2 * Math.PI)) < .7) return;
                bearings.Add(b);
            }
            foreach (var entry in near) { if (bearings.Count >= 5) break; Add(entry.bearing); }
            for (int k = 0; k < 4 && bearings.Count < 4; k++) Add(k * Math.PI / 2 + .12);
            citySite.AddTrunks(bearings.ToArray());
            return citySite;
        }

        // A city only ever grows at fixed population steps (each a fifth larger than the last), so the plan at
        // a higher population is the plan at a lower one plus more calls: old streets never change, and the
        // same history always replays to the same city.
        public const int StepCount = 40;
        public static int PopulationAt(int step) => (int)Math.Round(600 * Math.Pow(1.2, Mathf.Clamp(step, 0, StepCount)));
        public static int StepOf(int population) => Mathf.Clamp((int)Math.Floor(Math.Log(Math.Max(600, population) / 600.0) / Math.Log(1.2) + 1e-9), 0, StepCount);

        // The city's recorded history: [1..5] the step at which it entered each stage, [6] the highest step
        // reached. Stages it has reached are written down the first time they are seen (and saved with the
        // city); stages still ahead of it are filled in with the usual sizes, for looking ahead only.
        public static int[] History(TownSite site, int era)
        {
            int peak = StepOf(PopulationOf(site));
            int[] saved = site.City?.GetGrowthSteps();
            var steps = new int[7];
            if (saved != null && saved.Length == 7) Array.Copy(saved, steps, 7);
            bool changed = saved == null || saved.Length != 7;
            if (steps[6] < peak) { steps[6] = peak; changed = true; }
            for (int e = 1; e <= era; e++)
                if (steps[e] == 0)
                {
                    // entered unseen: assume the usual size for that stage, no later than now
                    steps[e] = Math.Max(steps[e - 1], Math.Min(steps[6], StepOf(StagePopulation[e - 1])));
                    changed = true;
                }
            if (changed && site.City != null) site.City.SetGrowthSteps((int[])steps.Clone());
            for (int e = era + 1; e <= 5; e++) steps[e] = Math.Max(Math.Max(steps[e - 1], steps[6]), StepOf(StagePopulation[e - 1]));
            return steps;
        }

        // The Grow calls that replay the city up to a stage: as it stood when it left that stage, as it is
        // now for its present stage, or at the usual full size for a stage still ahead.
        public static List<(int era, int population)> Plan(int[] history, int liveEra, int era)
        {
            var plan = new List<(int, int)>();
            for (int e = 0; e <= era; e++)
            {
                int from = e == 0 ? 0 : history[e];
                int to = e < era ? history[e + 1] : era == liveEra ? history[6] : era < liveEra ? history[era + 1]
                    : Math.Max(history[era], StepOf(era >= 5 ? 420000 : StagePopulation[era]));
                for (int k = from; k <= Math.Max(from, to); k++) plan.Add((e, PopulationAt(k)));
            }
            return plan;
        }

        // Any thread: replays the plan.
        public static CityViewResult Grow(CitySite citySite, string name, List<(int era, int population)> plan, CitySizes modelSizes = null, CityFacility[] facilities = null, CityGrowth existing = null)
        {
            var last = plan[plan.Count - 1];
            var result = new CityViewResult { Era = last.era, Population = last.population, Name = name };
            try
            {
                var city = existing ?? new CityGrowth(citySite);
                if (existing == null) foreach (var (e, population) in plan) city.Grow(e, population);
                result.City = city; result.Layout = CityLayout.Build(city, modelSizes, facilities);
            }
            catch (Exception ex) { result.Error = ex; }
            return result;
        }
    }
}
