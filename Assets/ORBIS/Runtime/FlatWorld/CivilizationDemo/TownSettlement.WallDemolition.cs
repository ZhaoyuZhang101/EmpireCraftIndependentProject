using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Historical inner-wall demolition & urban land reclamation (拆墙拓地 / 拆墙辟街):
    ///   - Cities are NOT forced to keep all 3 concentric wall rings forever.
    ///   - When buildable land is tight (islands, narrow coastal bays, mountain passes) or a dense
    ///     metropolis saturates its outer districts, older inner walls (Era 1 core wall, or Era 2 middle
    ///     wall once enclosed by a newer outer wall) are dismantled to reclaim central urban land.
    ///   - Players can also trigger demolition directly from the city HUD ("拆一期古垣拓地" / "拆二期中墙拓地").
    ///   - Cleared wall lines open A* navigation, turn into wide Ringstraße boulevards, and sprout dense
    ///     reclaimed urban infill parcels (旧垣新筑), enlarging usable InternalAreaSqM & street crowds.
    /// </summary>
    internal sealed partial class TownSettlement
    {
        internal sealed class ReclaimedLot
        {
            public readonly int Index;
            public readonly int WallEra; // 1 = reclaimed from Era 1 inner wall, 2 = reclaimed from Era 2 middle wall
            public readonly TownBuildingKind Kind;
            public readonly TownDistrict District;
            public readonly string Name;
            public Vector2 Position;
            public float YawDeg;
            public readonly float Work;
            public readonly int HouseVariant;
            public float Done;
            public bool Dry = true;
            public float Storeys = 1.18f;

            public float Progress => Work > 0f ? Mathf.Clamp01(Done / Work) : 1f;
            public bool Completed => Done >= Work - 1e-4f;

            public ReclaimedLot(int index, int wallEra, TownBuildingKind kind, TownDistrict district,
                string name, Vector2 position, float yawDeg, float work, int houseVariant, float storeys)
            {
                Index = index;
                WallEra = wallEra;
                Kind = kind;
                District = district;
                Name = name;
                Position = position;
                YawDeg = yawDeg;
                Work = work;
                HouseVariant = houseVariant;
                Storeys = storeys;
            }
        }

        // Bit 0 = Era 1 inner wall demolished/demolishing; Bit 1 = Era 2 middle wall demolished/demolishing.
        internal byte DemolishedWallMask { get; private set; }
        internal float InnerWallDemolishProgress { get; private set; }
        internal float MiddleWallDemolishProgress { get; private set; }
        internal ReclaimedLot[] ReclaimedLots { get; private set; } = Array.Empty<ReclaimedLot>();

        TownStreet[] reclaimedInnerStreets;
        TownStreet[] reclaimedMiddleStreets;
        int reclaimedInnerDryCount, reclaimedMiddleDryCount;

        const float WallDemolishDuration = 28f;

        internal bool InnerWallDemolished => (DemolishedWallMask & 1) != 0;
        internal bool MiddleWallDemolished => (DemolishedWallMask & 2) != 0;
        internal bool InnerWallCleared => InnerWallDemolished && InnerWallDemolishProgress >= 0.98f;
        internal bool MiddleWallCleared => MiddleWallDemolished && MiddleWallDemolishProgress >= 0.98f;

        internal bool CanDemolishInnerWall =>
            !Village && !InnerWallDemolished && FortificationBuildingSection<0 &&
            FortificationsStarted && FortificationWork >= TownFortifications.TotalWork &&
            ExpansionRings.Length >= 1 && ExpansionRings[0].Completed &&
            !WallContactActive && !UnderSiegeBlockade;

        internal bool CanDemolishMiddleWall =>
            !Village && !MiddleWallDemolished &&
            ExpansionRings.Length >= 2 && ExpansionRings[0].Completed && ExpansionRings[1].Completed &&
            !WallContactActive && !UnderSiegeBlockade;

        internal int NextDemolishableWallEra => CanDemolishInnerWall ? 1 : CanDemolishMiddleWall ? 2 : 0;

        internal int DemolishedWallCount => (InnerWallDemolished ? 1 : 0) + (MiddleWallDemolished ? 1 : 0);

        internal bool HasPendingWallDemolitionOrInfill =>
            (InnerWallDemolished && (!InnerWallCleared || CountCompletedReclaimedLots(1) < reclaimedInnerDryCount)) ||
            (MiddleWallDemolished && (!MiddleWallCleared || CountCompletedReclaimedLots(2) < reclaimedMiddleDryCount));

        internal bool IsLandScarceForEra(int era)
        {
            if (TerrainArchetype == TownTerrainArchetype.Island) return true;
            if (era == 1)
                return middleDryLotCount <= 16 ||
                       ((TerrainArchetype == TownTerrainArchetype.Coastal || TerrainArchetype == TownTerrainArchetype.Mountain) && middleDryLotCount <= 20);
            return outerDryLotCount <= 20 ||
                   ((TerrainArchetype == TownTerrainArchetype.Coastal || TerrainArchetype == TownTerrainArchetype.Mountain) && outerDryLotCount <= 26);
        }

        internal bool TryDemolishInnerWall(int era)
        {
            if (era == 1)
            {
                if (!CanDemolishInnerWall) return false;
                DemolishedWallMask |= 1;
                InnerWallDemolishProgress = Mathf.Max(InnerWallDemolishProgress, 0.05f);
                // Release any wall guards posted on the inner wall back to ground duty cleanly
                foreach (var p in People)
                {
                    if (p.OnWallWalk || p.WallSide >= 0)
                    {
                        p.OnWallWalk = false;
                        p.WallSide = p.WallSlot = p.WallOrder = -1;
                        p.WallProgress = 0f;
                    }
                    if (p.OrderedWallSection >= 0) p.OrderedWallSection = -1;
                }
                UpdateFortificationTopology();
                UrbanLayoutRevision++;
                return true;
            }
            if (era == 2)
            {
                if (!CanDemolishMiddleWall) return false;
                DemolishedWallMask |= 2;
                MiddleWallDemolishProgress = Mathf.Max(MiddleWallDemolishProgress, 0.05f);
                UrbanLayoutRevision++;
                return true;
            }
            return false;
        }

        void ResetWallDemolition()
        {
            DemolishedWallMask = 0;
            InnerWallDemolishProgress = 0f;
            MiddleWallDemolishProgress = 0f;
            foreach (var lot in ReclaimedLots) lot.Done = 0f;
            UpdateFortificationTopology();
        }

        void BuildReclaimedLotsAndStreets(TownFortifications core, TownFortifications ring1, TownFortifications ring2, int seed, bool survey)
        {
            var prevDone = new float[ReclaimedLots.Length];
            for (int i = 0; i < prevDone.Length; i++) prevDone[i] = ReclaimedLots[i].Done;

            var list = new List<ReclaimedLot>(28);
            int idx = 0;
            int houseOrd = 50;

            void AddLot(int wallEra, TownBuildingKind kind, string name, Vector2 pos, float yaw, float work, float storeys)
            {
                int variant = kind == TownBuildingKind.Cottage ? TownArchitecture.HouseVariant(seed + 8011 + wallEra * 97, houseOrd++) : 0;
                var rl = new ReclaimedLot(idx, wallEra, kind, DistrictOf(kind), name, pos, yaw, work, variant, storeys);
                if (idx < prevDone.Length) rl.Done = Mathf.Min(work, prevDone[idx]);
                list.Add(rl);
                idx++;
            }

            // 1) Build the Reclaimed Ringstraße boulevards FIRST so every reclaimed infill building sits cleanly FLANKING
            //    the boulevard (never directly on top of the roadbed!).
            var innerB = new List<TownStreet>(4);
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                var a = core.Corners[side];
                var b = core.Corners[(side + 1) % TownFortifications.Sides];
                var m = core.Sections[TownFortifications.GateSection(side)].Center;
                innerB.Add(new TownStreet(TownDistrict.MainStreet, .64f, a, m, b));
            }
            reclaimedInnerStreets = innerB.ToArray();

            var midB = new List<TownStreet>(4);
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                var pts = new List<Vector2>(6);
                for (int sub = 0; sub < TownFortifications.SectionsPerSide; sub++)
                {
                    var p = ring1.Sections[side * TownFortifications.SectionsPerSide + sub].Center;
                    if (!survey || SampleUrbanTerrain(p) == UrbanTerrainKind.DryFlat) pts.Add(p);
                }
                if (pts.Count >= 2) midB.Add(new TownStreet(TownDistrict.MainStreet, .68f, pts.ToArray()));
            }
            reclaimedMiddleStreets = midB.ToArray();

            Vector2 PickClearFlank(TownFortifications.Section sec, int wallEra, TownBuildingKind kind, float[] inwardShifts)
            {
                float rad = HistoricLotRadius(kind);
                var outerWall = wallEra == 1 ? ring1 : ring2;
                var ownBoulevard = wallEra == 1 ? reclaimedInnerStreets : reclaimedMiddleStreets;
                var ringStreets = wallEra == 1 ? middleRingStreets : outerRingStreets;
                for (int si = 0; si < inwardShifts.Length; si++)
                {
                    var cand = sec.Center + sec.Inward * inwardShifts[si];
                    if (!outerWall.OutlineContains(cand, 1.85f)) continue;
                    if (PointClipsStreetArray(cand, rad, Streets, 0.22f)) continue;
                    if (PointClipsStreetArray(cand, rad, ownBoulevard, 0.22f)) continue;
                    if (PointClipsStreetArray(cand, rad, ringStreets, 0.22f)) continue;
                    bool hitLot = false;
                    for (int c = 0; c < Lots.Length; c++)
                        if ((Lots[c].Position - cand).sqrMagnitude < 3.4f * 3.4f) { hitLot = true; break; }
                    if (hitLot) continue;
                    for (int e = 0; e < ExpansionLots.Length; e++)
                        if ((ExpansionLots[e].Position - cand).sqrMagnitude < 3.2f * 3.2f) { hitLot = true; break; }
                    if (hitLot) continue;
                    for (int p = 0; p < list.Count; p++)
                        if ((list[p].Position - cand).sqrMagnitude < 3.2f * 3.2f) { hitLot = true; break; }
                    if (!hitLot) return cand;
                }
                return sec.Center + sec.Inward * inwardShifts[0];
            }

            // --- Era 1 Former Inner Wall Line: 12 Prime Central Infill Parcels (旧内垣新筑) ---
            var e1Kinds = new[]
            {
                TownBuildingKind.Market, TownBuildingKind.Cottage, TownBuildingKind.Workshop,
                TownBuildingKind.Cottage, TownBuildingKind.Market, TownBuildingKind.Granary,
                TownBuildingKind.Cottage, TownBuildingKind.Hall, TownBuildingKind.Cottage,
                TownBuildingKind.Workshop, TownBuildingKind.Cottage, TownBuildingKind.Market
            };
            var e1Names = new[]
            {
                "旧南垣商坊", "旧南垣新居", "旧南垣工肆",
                "旧东垣临街宅", "旧东垣会馆市", "旧东垣货栈",
                "旧北垣学里", "旧北垣新署", "旧北垣民居",
                "旧西垣匠坊", "旧西垣清平里", "旧西垣新集"
            };
            float[] e1Offsets = { -2.35f, 2.35f, -2.90f, 2.90f };
            int k1 = 0;
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                int[] pick = { 0, 1, 4 };
                foreach (int sub in pick)
                {
                    var sec = core.Sections[side * TownFortifications.SectionsPerSide + sub];
                    var pos = PickClearFlank(sec, 1, e1Kinds[k1], e1Offsets);
                    AddLot(1, e1Kinds[k1], e1Names[k1], pos, sec.Yaw, 11f + (k1 % 3) * 2f, 1.18f + (k1 % 3) * 0.06f);
                    k1++;
                }
            }

            // --- Era 2 Former Middle Wall Line: 16 Curved Ringstraße Infill Parcels (旧中垣新筑) ---
            var e2Kinds = new[]
            {
                TownBuildingKind.Market, TownBuildingKind.Cottage, TownBuildingKind.Cottage, TownBuildingKind.Workshop,
                TownBuildingKind.Workshop, TownBuildingKind.Cottage, TownBuildingKind.Market, TownBuildingKind.Granary,
                TownBuildingKind.Cottage, TownBuildingKind.Market, TownBuildingKind.Cottage, TownBuildingKind.Watchtower,
                TownBuildingKind.Cottage, TownBuildingKind.Cottage, TownBuildingKind.Workshop, TownBuildingKind.Market
            };
            int k2 = 0;
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                for (int sub = 0; sub < TownFortifications.SectionsPerSide; sub++)
                {
                    if (sub == 2) continue;
                    var sec = ring1.Sections[side * TownFortifications.SectionsPerSide + sub];
                    float th = Mathf.Atan2(sec.Center.y, sec.Center.x);
                    float gapOut = ring2.RadiusAt(th) - ring1.RadiusAt(th);
                    float[] e2Offsets = gapOut < 4.8f
                        ? new[] { 2.40f, 3.05f, -2.35f }
                        : new[] { -2.35f, 2.40f, -2.95f, 3.05f };
                    var pos = PickClearFlank(sec, 2, e2Kinds[k2], e2Offsets);
                    string label = $"旧中垣新坊{k2 + 1}";
                    AddLot(2, e2Kinds[k2], label, pos, sec.Yaw, 13f + (k2 % 3) * 2f, 1.22f + (k2 % 3) * 0.06f);
                    k2++;
                }
            }

            ReclaimedLots = list.ToArray();
        }

        void SurveyReclaimedLots(TownFortifications core, TownFortifications ring1, TownFortifications ring2, bool hasSurveySource)
        {
            reclaimedInnerDryCount = 0;
            reclaimedMiddleDryCount = 0;
            for (int i = 0; i < ReclaimedLots.Length; i++)
            {
                var lot = ReclaimedLots[i];
                // Ensure the reclaimed lot stays strictly inside the outermost standing envelope and clear of water
                var outerWall = lot.WallEra == 1 ? ring1 : ring2;
                bool insideOuter = outerWall.OutlineContains(lot.Position, 1.55f);
                bool dry = insideOuter && (!hasSurveySource || IsDryExpansionBox(lot.Position, 1.45f, 1.45f));
                if (!dry && hasSurveySource)
                {
                    // On tight islands/coasts, try nudging slightly inward toward the city center onto dry ground!
                    var inward = (-lot.Position).normalized;
                    foreach (float shift in new[] { 1.4f, 2.4f })
                    {
                        var cand = lot.Position + inward * shift;
                        if (outerWall.OutlineContains(cand, 1.45f) && IsDryExpansionBox(cand, 1.35f, 1.35f))
                        {
                            lot.Position = cand;
                            dry = true;
                            break;
                        }
                    }
                }
                // Avoid colliding directly with existing completed expansion lots, core lots, or inner historic streets!
                float lotRad = HistoricLotRadius(lot.Kind);
                if (dry)
                {
                    var ownB = lot.WallEra == 1 ? reclaimedInnerStreets : reclaimedMiddleStreets;
                    var ringS = lot.WallEra == 1 ? middleRingStreets : outerRingStreets;
                    if (PointClipsStreetArray(lot.Position, lotRad, Streets, 0.10f)
                        || PointClipsStreetArray(lot.Position, lotRad, ownB, 0.10f)
                        || PointClipsStreetArray(lot.Position, lotRad, ringS, 0.10f))
                        dry = false;
                }
                if (dry)
                {
                    for (int c = 0; c < Lots.Length; c++)
                        if ((Lots[c].Position - lot.Position).sqrMagnitude < 3.4f * 3.4f) { dry = false; break; }
                }
                if (dry)
                {
                    for (int e = 0; e < ExpansionLots.Length; e++)
                        if (ExpansionLots[e].Dry && (ExpansionLots[e].Position - lot.Position).sqrMagnitude < 3.2f * 3.2f) { dry = false; break; }
                }
                lot.Dry = dry;
                if (!dry) continue;
                if (lot.WallEra == 1) reclaimedInnerDryCount++;
                else reclaimedMiddleDryCount++;
            }
        }

        bool AdvanceWallDemolitionAndInfill(float dt, float popScale, bool liveForeground)
        {
            bool changed = false;

            // --- Automatic land-pressure demolition (土地不够之后内墙自动拆除拓地) ---
            if (CanDemolishInnerWall)
            {
                bool midFull = middleDryLotCount == 0 || CountCompletedExpansionLots(1) >= Mathf.CeilToInt(middleDryLotCount * 0.85f);
                bool scarce = IsLandScarceForEra(1) && midFull;
                bool overcrowdedMetropolis = Site != null && Site.Population >= 10000 &&
                    ExpansionRings.Length >= 2 && ExpansionRings[1].Completed &&
                    CountCompletedExpansionLots(2) >= outerDryLotCount &&
                    UrbanGrowthWork >= OuterRingTriggerWork + 2400f &&
                    (OrganicSeed() & 3) != 0;
                if (scarce || overcrowdedMetropolis)
                {
                    TryDemolishInnerWall(1);
                    changed = true;
                }
            }
            if (CanDemolishMiddleWall)
            {
                bool outerFull = outerDryLotCount == 0 || CountCompletedExpansionLots(2) >= Mathf.CeilToInt(outerDryLotCount * 0.85f);
                bool scarce = IsLandScarceForEra(2) && outerFull;
                bool overcrowdedMetropolis = Site != null && Site.Population >= 18000 &&
                    InnerWallCleared &&
                    CountCompletedExpansionLots(2) >= outerDryLotCount &&
                    UrbanGrowthWork >= OuterRingTriggerWork + 3800f &&
                    (OrganicSeed() & 7) < 3;
                if (scarce || overcrowdedMetropolis)
                {
                    TryDemolishInnerWall(2);
                    changed = true;
                }
            }

            float demoRate = (liveForeground ? LiveUrbanGrowthRate * 0.65f : 1.0f) * popScale / WallDemolishDuration;
            if (InnerWallDemolished && InnerWallDemolishProgress < 1f)
            {
                float before = InnerWallDemolishProgress;
                InnerWallDemolishProgress = Mathf.Min(1f, InnerWallDemolishProgress + dt * demoRate);
                if (before < 0.98f && InnerWallDemolishProgress >= 0.98f)
                {
                    UpdateFortificationTopology();
                    PublishWallWatch();
                    changed = true;
                }
            }
            if (MiddleWallDemolished && MiddleWallDemolishProgress < 1f)
            {
                float before = MiddleWallDemolishProgress;
                MiddleWallDemolishProgress = Mathf.Min(1f, MiddleWallDemolishProgress + dt * demoRate);
                if (before < 0.98f && MiddleWallDemolishProgress >= 0.98f)
                {
                    PublishWallWatch();
                    changed = true;
                }
            }

            // Build reclaimed infill lots along cleared inner wall footprints!
            float infillBudget = (liveForeground ? dt * popScale * LiveUrbanGrowthRate * 0.72f : dt * popScale * 1.1f);
            if (InnerWallCleared && AdvanceReclaimedLots(1, infillBudget, 2)) changed = true;
            if (MiddleWallCleared && AdvanceReclaimedLots(2, infillBudget, 2)) changed = true;

            return changed;
        }

        bool AdvanceReclaimedLots(int wallEra, float budget, int maxConcurrent)
        {
            if (budget <= 0f) return false;
            bool changed = false;
            int active = 0;
            for (int i = 0; i < ReclaimedLots.Length && active < maxConcurrent; i++)
            {
                var lot = ReclaimedLots[i];
                if (lot.WallEra != wallEra || !lot.Dry || lot.Completed) continue;
                bool wasStarted = lot.Done > 0f, wasDone = lot.Completed;
                if (!wasStarted && (PioneerRoom(Site?.Population ?? 0)==0 || !SpendLocalTimber(lot.Kind))) continue;
                lot.Done = Mathf.Min(lot.Work, lot.Done + budget / maxConcurrent);
                if (!wasStarted && lot.Done > 0f) changed = true;
                if (!wasDone && lot.Completed) changed = true;
                active++;
            }
            return changed;
        }

        internal int CountCompletedReclaimedLots(int wallEra = 0)
        {
            int n = 0;
            for (int i = 0; i < ReclaimedLots.Length; i++)
                if (ReclaimedLots[i].Dry && ReclaimedLots[i].Completed && (wallEra == 0 || ReclaimedLots[i].WallEra == wallEra)) n++;
            return n;
        }

        internal int CountDryReclaimedLots(int wallEra = 0)
        {
            EnsureExpansionSurvey();
            if (wallEra == 1) return reclaimedInnerDryCount;
            if (wallEra == 2) return reclaimedMiddleDryCount;
            return reclaimedInnerDryCount + reclaimedMiddleDryCount;
        }

        float ReclaimedUrbanAreaBonus()
        {
            float bonus = 0f;
            if (InnerWallDemolished)
            {
                float infill = reclaimedInnerDryCount > 0 ? CountCompletedReclaimedLots(1) / (float)reclaimedInnerDryCount : 1f;
                bonus += 260f * InnerWallDemolishProgress * (0.55f + 0.45f * infill);
            }
            if (MiddleWallDemolished)
            {
                float infill = reclaimedMiddleDryCount > 0 ? CountCompletedReclaimedLots(2) / (float)reclaimedMiddleDryCount : 1f;
                bonus += 420f * MiddleWallDemolishProgress * (0.55f + 0.45f * infill);
            }
            return bonus;
        }

        void WriteWallDemolitionState(System.IO.BinaryWriter w)
        {
            w.Write(DemolishedWallMask);
            w.Write(InnerWallDemolishProgress);
            w.Write(MiddleWallDemolishProgress);
            w.Write((ushort)ReclaimedLots.Length);
            for (int i = 0; i < ReclaimedLots.Length; i++)
                w.Write(ReclaimedLots[i].Done);
        }

        bool ReadWallDemolitionState(System.IO.BinaryReader r, out byte mask, out float innerP, out float midP, out float[] done)
        {
            mask = 0; innerP = 0f; midP = 0f; done = null;
            mask = r.ReadByte();
            innerP = r.ReadSingle();
            midP = r.ReadSingle();
            if (mask > 3 || !FMath.Finite(innerP) || innerP < 0f || innerP > 1f || !FMath.Finite(midP) || midP < 0f || midP > 1f)
                return false;
            int count = r.ReadUInt16();
            if (count != ReclaimedLots.Length) return false;
            done = new float[count];
            for (int i = 0; i < count; i++)
            {
                float d = r.ReadSingle();
                if (!FMath.Finite(d) || d < 0f || d > ReclaimedLots[i].Work + 1e-3f) return false;
                done[i] = Mathf.Min(d, ReclaimedLots[i].Work);
            }
            return true;
        }

        void ApplyWallDemolitionState(byte mask, float innerP, float midP, float[] done)
        {
            DemolishedWallMask = mask;
            InnerWallDemolishProgress = innerP;
            MiddleWallDemolishProgress = midP;
            if (done != null)
            {
                for (int i = 0; i < Math.Min(done.Length, ReclaimedLots.Length); i++)
                    ReclaimedLots[i].Done = done[i];
            }
            UpdateFortificationTopology();
            UrbanLayoutRevision++;
        }
    }
}
