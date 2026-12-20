using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Population- & Economy-Driven Step-by-Step Urban Construction Engine (人口与经济驱动 · 工人分步建城系统):
    ///   - Tracks live city population, treasury wealth, warehouse material stocks & commercial/industrial output.
    ///   - Computes how many modern urban superblocks are genuinely demanded by current population & economy
    ///     (small/poor city -> compact core; rising population + booming treasury/goods -> outward metropolis expansion!).
    ///   - Never pops all modern blocks into existence in one frame: dispatches construction crews to 3-6 concurrent
    ///     active Tower Crane + Scaffolding worksites, advancing each block smoothly from 0% -> 100% ring-by-ring!
    /// </summary>
    internal sealed partial class TownSettlement
    {
        internal sealed class ModernBuildSite
        {
            public int BlockIndex;
            public float Progress; // 0..1
            public float WorkRequired;
            public Vector2 LocalPos;
            public float CraneYaw;
        }

        internal int ModernPlannedBlockCount { get; private set; }
        internal int ModernCompletedBlocks { get; private set; }
        internal int ModernTargetBlocks { get; private set; }
        internal float ModernEconomyIndex { get; private set; }
        internal int ModernActiveWorkerCount { get; set; }
        internal readonly List<ModernBuildSite> ActiveModernSites = new List<ModernBuildSite>(8);
        Vector2[] modernPlanPositions = Array.Empty<Vector2>();
        internal IReadOnlyList<Vector2> ModernPlanPositions => modernPlanPositions;
        internal (TownArchitecture.ModernBlockKind Kind, Quaternion Yaw, Vector3 Scale)[] ModernBlockModels =
            Array.Empty<(TownArchitecture.ModernBlockKind, Quaternion, Vector3)>();
        float[] modernPlanWork = Array.Empty<float>();
        bool[] modernBlockBuilt = Array.Empty<bool>();
        bool modernPlanSeeded;
        float bankedModernWorkSeconds;

        // Optional validation/demo override (-1 = read real live city population & treasury)
        internal int ModernPopulationOverride = -1;
        internal long ModernTreasuryOverride = -1L;

        internal int EffectiveUrbanPopulation(int fallbackPop = 0)
        {
            if (ModernPopulationOverride >= 0) return ModernPopulationOverride;
            if (Site?.City != null) return Math.Max(0, Site.City.PopulationCount());
            return Math.Max(fallbackPop, Site?.Population ?? 0);
        }

        internal long EffectiveUrbanTreasury()
        {
            if (ModernTreasuryOverride >= 0L) return ModernTreasuryOverride;
            if (Site?.City != null)
            {
                try { return Math.Max(0L, Site.City.GetTreasuryBalance()); } catch { }
            }
            return 0L;
        }

        internal int EffectiveWarehouseGoods()
        {
            if (WorkWorld == null || CityId < 0) return 0;
            if (!FlatHarvestResources.TryGetExisting(WorkWorld, out var res)) return 0;
            var stock = res.CityStock(CityId);
            if (stock == null) return 0;
            return (int)Math.Min(int.MaxValue, (long)stock.Wood + stock.Grain + stock.Fruit + stock.Meat + stock.Pelts + stock.Fish + stock.Stone + stock.Iron + stock.Gold);
        }

        /// <summary>
        /// Real composite urban economy score (0..150+) combining city treasury wealth, stockpiled construction/trade goods,
        /// completed markets & workshops, and active urban tax base.
        /// </summary>
        internal float ComputeUrbanEconomyIndex(int population)
        {
            long treasury = EffectiveUrbanTreasury();
            int goods = EffectiveWarehouseGoods();
            int commercialLots = 0;
            for (int i = 0; i < Completed && i < Lots.Length; i++)
                if (Lots[i].Kind == TownBuildingKind.Market || Lots[i].Kind == TownBuildingKind.Workshop) commercialLots++;
            for (int i = 0; i < ExpansionLots.Length; i++)
                if (ExpansionLots[i].Completed &&
                    (ExpansionLots[i].Kind == TownBuildingKind.Market || ExpansionLots[i].Kind == TownBuildingKind.Workshop))
                    commercialLots++;

            float treasuryTerm = Mathf.Sqrt(Mathf.Max(0f, (float)treasury)) * 1.45f;
            float goodsTerm = Mathf.Min(45f, goods * 0.42f);
            float commerceTerm = Mathf.Min(45f, commercialLots * 2.2f);
            float taxBaseTerm = Mathf.Min(45f, population * 0.0045f);
            return treasuryTerm + goodsTerm + commerceTerm + taxBaseTerm;
        }

        /// <summary>
        /// Computes how many historic expansion lots in a given ring (1 = Middle, 2 = Outer) are genuinely warranted
        /// by the city's current population and economic strength.
        /// </summary>
        internal int AllowedExpansionLotsForDemand(int ring, int population, int dryCount)
        {
            if (dryCount <= 0) return 0;
            int pop = Math.Max(population, EffectiveUrbanPopulation(population));
            float econ = ComputeUrbanEconomyIndex(pop);
            int econBonus = Mathf.RoundToInt(econ * 0.14f);
            int cap = ring == 1
                ? 8 + pop / 48 + econBonus
                : 8 + Math.Max(0, pop - 320) / 85 + econBonus;
            cap = Mathf.Clamp(cap, Math.Min(dryCount, 8), dryCount);
            return Math.Min(cap,PioneerRoom(pop,ownRing:ring));
        }

        /// <summary>
        /// Computes how many planned modern superblocks are demanded by current Population + Economy.
        /// Houses & districts genuinely multiply as population and economic strength rise!
        /// </summary>
        internal int ComputeModernBlockDemand(int totalPlanned, int fallbackPop = 0)
        {
            if (totalPlanned <= 0) return 0;
            int pop = EffectiveUrbanPopulation(fallbackPop);
            float econ = ComputeUrbanEconomyIndex(pop);
            ModernEconomyIndex = econ;

            // Population drives housing/office demand (smooth sublinear curve calibrated to 400..10,000+ residents)
            float popFrac = Mathf.Clamp01(Mathf.Pow(Mathf.Max(0, pop) / 9200f, 0.76f));
            // Economy (treasury + stockpiled resources + commercial workshops) funds construction & skyline growth
            float econFrac = Mathf.Clamp01(econ / 95f);
            float demandFrac = Mathf.Clamp(0.06f + 0.94f * (0.64f * popFrac + 0.36f * econFrac), 0.06f, 1.0f);
            int target = Mathf.RoundToInt(totalPlanned * demandFrac);
            target = Mathf.Clamp(target, Math.Min(totalPlanned, 6), totalPlanned);
            return ModernStageOverride>=0 ? target : Math.Min(target,PioneerRoom(pop,ownModern:true));
        }

        /// <summary>
        /// Registers the ordered modern urban block masterplan (sorted inner-to-outer from the historic core)
        /// so construction crews build outward ring-by-ring instead of popping the entire city at once.
        /// </summary>
        internal void RegisterModernMasterplan(Vector2[] localPositions, float[] workCosts)
        {
            int count = localPositions?.Length ?? 0;
            if (PioneerFounded && count == 0) return;
            modernPlanPositions = localPositions ?? Array.Empty<Vector2>();
            modernPlanWork = workCosts ?? Array.Empty<float>();
            ModernPlannedBlockCount = count;
            if (count <= 0)
            {
                modernBlockBuilt = Array.Empty<bool>();
                ModernCompletedBlocks = 0;
                ModernTargetBlocks = 0;
                ActiveModernSites.Clear();
                return;
            }
            ModernTargetBlocks = ComputeModernBlockDemand(count);
            if (!modernPlanSeeded)
            {
                modernPlanSeeded = true;
                modernBlockBuilt = new bool[count];
                // When a city first modernizes, seed only a modest starter inner core (~15-20% of current demand,
                // capped at 14 blocks) so workers immediately erect yellow tower cranes and visibly construct the
                // remaining demanded districts step-by-step as population & economy grow!
                int starter = PioneerFounded ? 0 : Mathf.Clamp(Mathf.Min(14, ModernTargetBlocks / 5), Math.Min(count, 4), count);
                for (int i = 0; i < starter; i++) modernBlockBuilt[i] = true;
                ModernCompletedBlocks = starter;
                ActiveModernSites.Clear();
                if (!PioneerFounded) RefillModernBuildSites();
                if (bankedModernWorkSeconds > 0f)
                {
                    float replay = bankedModernWorkSeconds;
                    bankedModernWorkSeconds = 0f;
                    // No pioneer timber receipt existed before this survey.
                    if(!PioneerFounded)SimulateModernWorkerShifts(replay);
                }
            }
            else
            {
                int prevBuilt = Mathf.Clamp(ModernCompletedBlocks, 0, count);
                if (modernBlockBuilt.Length != count)
                {
                    var nextBuilt = new bool[count];
                    int keep = Mathf.Min(prevBuilt, count);
                    if (PioneerFounded)
                    {
                        Array.Copy(modernBlockBuilt, nextBuilt, Math.Min(count, modernBlockBuilt.Length));
                        keep = Array.FindAll(nextBuilt, built => built).Length;
                    }
                    else for (int i = 0; i < keep; i++) nextBuilt[i] = true;
                    modernBlockBuilt = nextBuilt;
                    ModernCompletedBlocks = keep;
                }
                for (int i = ActiveModernSites.Count - 1; i >= 0; i--)
                {
                    var s = ActiveModernSites[i];
                    if (s.BlockIndex < 0 || s.BlockIndex >= count || modernBlockBuilt[s.BlockIndex])
                    {
                        ActiveModernSites.RemoveAt(i);
                        continue;
                    }
                    s.LocalPos = modernPlanPositions[s.BlockIndex];
                }
                if (!PioneerFounded) RefillModernBuildSites();
            }
        }

        /// <summary>
        /// Returns whether planned block <paramref name="blockIndex"/> is completed, actively under construction
        /// (with tower crane & scaffolding), or still unbuilt open ground awaiting population/economy growth.
        /// </summary>
        internal bool GetModernBlockState(int blockIndex, out float progress, out bool underConstruction, out float craneYaw)
        {
            if (Village || !IsModernMetropolis || ModernPlannedBlockCount <= 0)
            {
                progress = PioneerFounded ? 0f : 1f;
                underConstruction = false;
                craneYaw = 0f;
                return !PioneerFounded;
            }
            if ((uint)blockIndex < (uint)modernBlockBuilt.Length && modernBlockBuilt[blockIndex])
            {
                progress = 1f;
                underConstruction = false;
                craneYaw = 0f;
                return true;
            }
            for (int i = 0; i < ActiveModernSites.Count; i++)
            {
                var s = ActiveModernSites[i];
                if (s.BlockIndex == blockIndex)
                {
                    progress = Mathf.Clamp(s.Progress, 0.08f, 0.99f);
                    underConstruction = true;
                    craneYaw = s.CraneYaw;
                    return true;
                }
            }
            progress = 0f;
            underConstruction = false;
            craneYaw = 0f;
            return false;
        }

        void RefillModernBuildSites()
        {
            if (Village || !IsModernMetropolis || ModernPlannedBlockCount <= 0) return;
            ModernTargetBlocks = ComputeModernBlockDemand(ModernPlannedBlockCount);
            int maxConcurrent = ModernTargetBlocks >= 120 ? 6 : ModernTargetBlocks >= 48 ? 4 : 3;
            if(PioneerFounded)maxConcurrent=Math.Min(maxConcurrent,ConstructionShift(Site?.Population??0));
            int limit = Mathf.Min(ModernTargetBlocks, ModernPlannedBlockCount);
            int scan = 0;
            while (ActiveModernSites.Count < maxConcurrent && scan < limit)
            {
                while (scan < limit && (modernBlockBuilt[scan] || IsBlockIndexActive(scan))) scan++;
                if (scan >= limit) break;
                if (!SpendLocalTimber(TownBuildingKind.Workshop)) break;
                float work = scan < modernPlanWork.Length ? modernPlanWork[scan] : 14f;
                Vector2 pos = scan < modernPlanPositions.Length ? modernPlanPositions[scan] : Vector2.zero;
                ActiveModernSites.Add(new ModernBuildSite
                {
                    BlockIndex = scan,
                    Progress = 0.08f, // Immediate foundation excavation & tower-crane erection
                    WorkRequired = Mathf.Max(6f, work),
                    LocalPos = pos,
                    CraneYaw = (scan * 73f) % 360f
                });
                scan++;
            }
        }

        bool IsBlockIndexActive(int idx)
        {
            for (int i = 0; i < ActiveModernSites.Count; i++)
                if (ActiveModernSites[i].BlockIndex == idx) return true;
            return false;
        }

        /// <summary>
        /// Advances step-by-step modern construction by active workers (foreground live viewing or background calendar shifts).
        /// </summary>
        internal void AdvanceModernConstruction(float daylightSeconds, int population, bool liveForeground)
        {
            if (Village || !IsModernMetropolis || daylightSeconds <= 0f || !FMath.Finite(daylightSeconds)) return;
            if(PioneerFounded)
            {
                if(UnderSiegeBlockade || population<=0 || Site==null || Site.Population<=0 ||
                    ConstructionShift(Site.Population)<=0)return;
                if(ModernPlannedBlockCount==0)SurveyPioneerBlocks();
                if(ModernPlannedBlockCount==0)return;
            }
            if (ModernPlannedBlockCount <= 0)
            {
                bankedModernWorkSeconds = Mathf.Min(20000f, bankedModernWorkSeconds + daylightSeconds);
                return;
            }

            ModernTargetBlocks = ComputeModernBlockDemand(ModernPlannedBlockCount, population);
            RefillModernBuildSites();
            if (ActiveModernSites.Count == 0) return;

            // Stronger economy & larger workforce mobilize more construction crews & tower cranes!
            float econSpeed = 0.72f + Mathf.Clamp(ModernEconomyIndex / 90f, 0f, 1.35f);
            float popSpeed = 0.65f + Mathf.Clamp(EffectiveUrbanPopulation(population) / 6000f, 0f, 1.45f);
            float workerRate = (liveForeground && !PioneerFounded ? 2.4f : 1.05f) * econSpeed * popSpeed;

            float remaining = daylightSeconds;
            const float MaxStep = 6f;
            while (remaining > 1e-4f)
            {
                float dt = Mathf.Min(remaining, MaxStep);
                remaining -= dt;

                bool completedAny = false;
                for (int i = ActiveModernSites.Count - 1; i >= 0; i--)
                {
                    var s = ActiveModernSites[i];
                    // Stagger slight natural crew variance per site so adjacent cranes rise at realistic independent paces
                    float crewBias = 0.85f + ((s.BlockIndex % 5) * 0.08f);
                    s.Progress += (dt * workerRate * crewBias) / Mathf.Max(4f, s.WorkRequired);
                    s.CraneYaw = (s.CraneYaw + dt * (liveForeground ? 14f : 0f)) % 360f;
                    if (s.Progress >= 1f)
                    {
                        if ((uint)s.BlockIndex < (uint)modernBlockBuilt.Length && !modernBlockBuilt[s.BlockIndex])
                        {
                            modernBlockBuilt[s.BlockIndex] = true;
                            ModernCompletedBlocks++;
                        }
                        ActiveModernSites.RemoveAt(i);
                        completedAny = true;
                    }
                }
                if (completedAny)
                {
                    RefillModernBuildSites();
                    if (ActiveModernSites.Count == 0) break;
                }
            }
        }

        /// <summary>Deterministic simulation catch-up over N simulated construction work-seconds (used by tests & fast-forward).</summary>
        internal void SimulateModernWorkerShifts(float workSeconds)
        {
            if (workSeconds <= 0f) return;
            float left = workSeconds;
            while (left > 1e-3f)
            {
                float step = Mathf.Min(left, 20f);
                AdvanceModernConstruction(step, EffectiveUrbanPopulation(), liveForeground: true);
                left -= step;
            }
        }
    }
}
