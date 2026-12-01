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
        int modernStageFrame = -1;
        TownModernStage modernStageCache;

        internal TownModernStage ModernStage
        {
            get
            {
                if (Village) return TownModernStage.Historic;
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
