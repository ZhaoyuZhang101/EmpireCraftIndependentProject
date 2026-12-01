using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>Technological urban age of a settlement, driving modern buildings, roads, transport & ceremonial walls.</summary>
    internal enum TownModernStage : byte
    {
        Historic = 0,     // 古典城市：城墙为实战防御工事
        Industrial = 1,   // 工业时代：城际铁路通车，蒸汽/电力列车往返
        Metropolis = 2    // 现代都市：高楼商店、柏油马路、高速环路、地铁轻轨、汽车公交；古城墙沦为文物摆设
    }

    internal sealed partial class TownSettlement
    {
        // Optional test/preview override (-1 = automatic from real civilization technology).
        internal int ModernStageOverride = -1;
        // Neighbouring settlements (in local east/north metres) used to shape the modern outer metropolis around adjacent towns.
        internal Vector2[] NeighborOffsetsMetres = System.Array.Empty<Vector2>();
        internal int NeighborRevision;
        internal readonly System.Collections.Generic.List<string> AnnexedVillageNames = new System.Collections.Generic.List<string>();
        internal float ModernSprawlAreaSqM;
        internal int ModernSprawlBuildingCount;
        internal int ModernCbdBlocks, ModernIndustrialBlocks, ModernSuburbanFringeBlocks, ModernCivicParkBlocks;
        internal string ModernArchetypeLabel = "";
        int modernStageFrame = -1;
        TownModernStage modernStageCache;

        /// <summary>
        /// Urban maturity tier inside the Modern Metropolis age (0 = Emerging Modern, 1 = Regional Metropolis,
        /// 2 = Global Megacity), scaling skyline, industrial belt & feathered suburban fringe smoothly with city growth.
        /// </summary>
        internal int ModernMaturity
        {
            get
            {
                if (Village) return 0;
                int pop = Site?.City != null ? Site.City.PopulationCount() : 0;
                if (UrbanExpansionTier >= 2 && (pop >= 4500 || ModernStageOverride >= (int)TownModernStage.Metropolis)) return 2;
                if (UrbanExpansionTier >= 1 || pop >= 1800) return 1;
                return 0;
            }
        }

        /// <summary>
        /// Organic outer radius (metres) of the Modern Metropolis envelope (core + feathered suburban fringe) at angle
        /// <paramref name="thetaRad"/>. Uses subtle multi-harmonic lobes calibrated to 100 Google-Earth metropolises
        /// while gracefully yielding around neighboring settlements so intercity rail stations stay clear.
        /// </summary>
        internal float ModernOuterRadiusAt(float thetaRad)
        {
            if (Village) return 14f;
            int mat = ModernMaturity;
            float innerFloor = UrbanExpansionTier >= 2 ? 66f : UrbanExpansionTier == 1 ? 50f : 38f;
            float baseOuter = mat >= 2 ? 132f : mat == 1 ? 102f : 78f;
            // Gentle per-city organic radial modulation (±8%) so metropolitan edges avoid rigid cookie-cutter boxes.
            uint seed = unchecked((uint)((Site?.Key ?? 17) * 747796405 + 2891336453));
            float p1 = (seed & 0xff) * (Mathf.PI * 2f / 256f);
            float p2 = ((seed >> 8) & 0xff) * (Mathf.PI * 2f / 256f);
            float organic = 1f + .055f * Mathf.Sin(thetaRad * 2f + p1) + .040f * Mathf.Cos(thetaRad * 3f + p2);
            float r = baseOuter * organic;
            var dir = new Vector2(Mathf.Cos(thetaRad), Mathf.Sin(thetaRad));
            var neighbors = NeighborOffsetsMetres;
            if (neighbors != null)
            {
                for (int i = 0; i < neighbors.Length; i++)
                {
                    var off = neighbors[i];
                    float d = off.magnitude;
                    if (d < 20f || d > 235f) continue;
                    float cos = Vector2.Dot(dir, off / d);
                    if (cos <= .22f) continue;
                    // Keep ~72m clearance for the neighbouring town + intercity railway station & expressway corridor.
                    float limit = Mathf.Max(innerFloor, d - 72f);
                    float blend = Mathf.SmoothStep(.22f, .90f, cos);
                    r = Mathf.Min(r, Mathf.Lerp(r, limit, blend));
                }
            }
            return r;
        }

        /// <summary>Directional outer urban radius (metres) used for placing intercity stations & highway junctions.</summary>
        internal float UrbanOuterRadiusToward(Vector2 localDir)
        {
            if (Village) return 13f;
            if (IsModernMetropolis)
                return ModernOuterRadiusAt(Mathf.Atan2(localDir.y, localDir.x));
            return UrbanOuterRadiusMetres;
        }

        internal TownModernStage ModernStage
        {
            get
            {
                if (ModernStageOverride >= 0)
                    return (TownModernStage)Mathf.Clamp(ModernStageOverride, 0, (int)TownModernStage.Metropolis);
                int frame = Time.frameCount;
                if (frame == modernStageFrame) return modernStageCache;
                modernStageFrame = frame;
                return modernStageCache = EvaluateModernStage();
            }
        }

        TownModernStage EvaluateModernStage()
        {
            {
                var city = Site?.City;
                if (city == null || !TechnologySystem.IsEnabled) return TownModernStage.Historic;
                TechnologySystem.EnsureLoaded();
                string culture = TechnologySystem.GetCultureOf(city);
                if (string.IsNullOrEmpty(culture)) return TownModernStage.Historic;
                int era = TechnologySystem.GetEraTier(culture);
                bool motor = TechnologySystem.HasTech(culture, "motorization") || TechnologySystem.HasTech(culture, "computing")
                             || TechnologySystem.HasTech(culture, "aviation") || TechnologySystem.HasTech(culture, "internet");
                bool electric = TechnologySystem.HasTech(culture, "electricity");
                // Era tiers: 7 industrial, 8 electric, 9 modern (computing)
                if (era >= 9 || (electric && motor)) return TownModernStage.Metropolis;
                if (era >= 7 || electric || TechnologySystem.HasTech(culture, "industrialization")) return TownModernStage.Industrial;
                return TownModernStage.Historic;
            }
        }

        /// <summary>Modern metropolis: glass towers, asphalt boulevards, expressways, metro & cars.</summary>
        internal bool IsModernMetropolis => ModernStage >= TownModernStage.Metropolis;

        /// <summary>Industrial age or later: intercity railways reach the city.</summary>
        internal bool HasRailway => ModernStage >= TownModernStage.Industrial;

        /// <summary>
        /// In a modern metropolis the historic walls are protected heritage only: gates stay open day & night,
        /// curfew closures never trigger, and the ramparts no longer serve as a defensive line.
        /// </summary>
        internal bool WallsAreCeremonial => IsModernMetropolis;

        internal string ModernStageLabel => ModernStage switch
        {
            TownModernStage.Metropolis => "现代都市 · 古城墙为文保遗址",
            TownModernStage.Industrial => "工业时代 · 铁路通达",
            _ => ""
        };
    }
}
