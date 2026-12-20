using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal sealed class ExpansionLot
        {
            public readonly int Index;
            public readonly int Ring; // 1 = Middle Ring (Era 2), 2 = Outer Ring (Era 3)
            public readonly TownBuildingKind Kind;
            public readonly TownDistrict District;
            public readonly string Name;
            public Vector2 Position;            // organic, terrain-adapted placement
            public float YawDeg;
            public readonly Vector2 PlanPosition; // canonical square-plan placement used as the morph source
            public readonly float PlanYawDeg;
            public readonly float Work;
            public readonly int HouseVariant;
            public float Done;
            public bool Dry = true;
            public float Storeys = 1f;          // vertical skyline scale (taller near avenues & markets in later eras)

            public float Progress => Work > 0f ? Mathf.Clamp01(Done / Work) : 1f;
            public bool Completed => Done >= Work - 1e-4f;

            public ExpansionLot(int index, int ring, TownBuildingKind kind, TownDistrict district,
                string name, float x, float z, float yawDeg, float work, int houseVariant)
            {
                Index = index;
                Ring = ring;
                Kind = kind;
                District = district;
                Name = name;
                Position = PlanPosition = new Vector2(x, z);
                YawDeg = PlanYawDeg = yawDeg;
                Work = work;
                HouseVariant = houseVariant;
            }
        }

        internal sealed class ExpansionWallRing
        {
            public readonly int RingIndex; // 1 = Era 2 Middle Wall, 2 = Era 3 Grand Outer Wall
            public readonly int Era;       // 2 or 3
            public TownFortifications Layout;
            public readonly float TotalWork;
            public bool Started;
            public float Work;
            public uint DrySectionMask = (1u << TownFortifications.SectionCount) - 1u;
            public uint ShoreSectionMask; // coastal seawall / sea-gate sections hugging ocean or lake shore
            public uint RiverSectionMask; // riverfront embankment / water-gate sections hugging a river
            public byte ClosedGateMask;

            public float Progress => TotalWork > 0f ? Mathf.Clamp01(Work / TotalWork) : 0f;
            public bool Completed => Started && Work >= TotalWork - 1e-4f;
            public int BuiltSections => !Started ? 0 :
                Mathf.Clamp(Mathf.FloorToInt(Work / TownFortifications.RingSecondsPerSection(RingIndex)), 0, TownFortifications.SectionCount);
            public int BuildingSection => !Started || Completed ? -1 :
                Mathf.Clamp(Mathf.FloorToInt(Work / TownFortifications.RingSecondsPerSection(RingIndex)), 0, TownFortifications.SectionCount - 1);

            public float SectionProgress(int section) =>
                !Started ? 0f : TownFortifications.RingProgress(Work, section, RingIndex);

            public bool SectionDry(int section) =>
                (uint)section < TownFortifications.SectionCount && (DrySectionMask & (1u << section)) != 0;

            public bool SectionShore(int section) =>
                (uint)section < TownFortifications.SectionCount && (ShoreSectionMask & (1u << section)) != 0;

            public bool SectionRiver(int section) =>
                (uint)section < TownFortifications.SectionCount && (RiverSectionMask & (1u << section)) != 0;

            public bool SectionWaterfront(int section) => SectionShore(section) || SectionRiver(section);

            public bool GateWaterfront(int side) =>
                (uint)side < TownFortifications.Sides && SectionWaterfront(TownFortifications.GateSection(side));

            public bool GateBuilt(int side) =>
                (uint)side < TownFortifications.Sides &&
                SectionDry(TownFortifications.GateSection(side)) &&
                SectionProgress(TownFortifications.GateSection(side)) >= 1f;

            public bool GateClosed(int side) => (ClosedGateMask & (1 << side)) != 0;

            public float DryFraction
            {
                get
                {
                    int dry = 0;
                    for (int i = 0; i < TownFortifications.SectionCount; i++)
                        if (SectionDry(i)) dry++;
                    return dry / (float)TownFortifications.SectionCount;
                }
            }

            public ExpansionWallRing(int ringIndex)
            {
                RingIndex = ringIndex;
                Era = ringIndex + 1;
                Layout = TownFortifications.ForRing(ringIndex);
                TotalWork = TownFortifications.RingTotalWork(ringIndex);
            }
        }

        // Wait threshold after Era 1 core + wall complete before Middle Ring sprawl begins.
        // Keeps isolated 400-500s regression tests (TownGroundRegression / TownDevelopmentRegression) at Era 1,
        // while 1-2 game months (~1800-3600 daylight s) or ~20s live viewing drives full 3-era growth.
        internal const float MiddleRingTriggerWork = 540f;
        internal const float OuterRingTriggerWork = 1280f;
        const float MiddleWallSprawlRatio = 0.42f;
        const float OuterWallSprawlRatio = 0.38f;
        // Lively foreground Cities: Skylines pace when player watches a city in detail view.
        const float LiveUrbanGrowthRate = 28f;

        internal float UrbanGrowthWork { get; private set; }
        internal int UrbanExpansionTier { get; private set; } // 0 = Core only, 1 = Middle Ring unlocked, 2 = Outer Ring unlocked
        internal int UrbanLayoutRevision { get; private set; }
        internal ExpansionLot[] ExpansionLots { get; private set; } = Array.Empty<ExpansionLot>();
        internal ExpansionWallRing[] ExpansionRings { get; private set; } = Array.Empty<ExpansionWallRing>();

        TownStreet[] middleRingStreets;
        TownStreet[] outerRingStreets;
        TownStreet[] cachedCrowdStreets;
        int cachedCrowdStreetsRev = -1;
        int surveyedExpansionTerrain = int.MinValue;
        TownSite surveyedExpansionSite;
        Func<Vector2, UrbanTerrainKind> surveyedExpansionProbe;
        int middleDryLotCount = 24, outerDryLotCount = 40;

        void InitExpansionLayout()
        {
            middleRingStreets = null;
            outerRingStreets = null;
            cachedCrowdStreets = null;
            cachedCrowdStreetsRev = -1;
            surveyedExpansionTerrain = int.MinValue;
            surveyedExpansionSite = null;
            surveyedExpansionProbe = null;

            if (Village)
            {
                ExpansionLots = Array.Empty<ExpansionLot>();
                ExpansionRings = Array.Empty<ExpansionWallRing>();
                UrbanGrowthWork = 0f;
                UrbanExpansionTier = 0;
                UrbanLayoutRevision++;
                return;
            }

            ExpansionRings = new[]
            {
                new ExpansionWallRing(1), // Era 2: Middle Expansion Wall (±28.6m x ±21.0m)
                new ExpansionWallRing(2)  // Era 3: Grand Outer Metropolis Wall (±40.4m x ±30.2m)
            };
            ExpansionLots = BuildExpansionLots();
            middleRingStreets = BuildMiddleRingStreets();
            outerRingStreets = BuildOuterRingStreets();
            middleDryLotCount = 24;
            outerDryLotCount = 40;
            UrbanGrowthWork = 0f;
            UrbanExpansionTier = 0;
            RebuildOrganicExpansion(terrainAware: false);
            UrbanLayoutRevision++;
        }

        internal void ResetExpansion()
        {
            UrbanGrowthWork = 0f;
            UrbanExpansionTier = 0;
            foreach (var lot in ExpansionLots) lot.Done = 0f;
            foreach (var ring in ExpansionRings)
            {
                ring.Started = false;
                ring.Work = 0f;
                ring.ClosedGateMask = 0;
            }
            ResetWallDemolition();
            UrbanLayoutRevision++;
        }

        ExpansionLot[] BuildExpansionLots()
        {
            float hand = LayoutPlan == 2 ? -1f : 1f;
            int seed = Site?.Key ?? Name.GetHashCode();
            var list = new List<ExpansionLot>(64);
            int idx = 0;
            int houseOrdinal = 3;

            void Add(int ring, TownBuildingKind kind, string name, float x, float z, float yawDeg, float work)
            {
                float sx = x * hand;
                // Mirror facing yaw when horizontal plan is reflected
                float yaw = hand < 0f && Mathf.Abs(yawDeg) == 90f ? -yawDeg : yawDeg;
                int variant = kind == TownBuildingKind.Cottage ? TownArchitecture.HouseVariant(seed + ring * 97, houseOrdinal++) : 0;
                list.Add(new ExpansionLot(idx++, ring, kind, DistrictOf(kind), name, sx, z, yaw, work, variant));
            }

            // =========================================================================
            // RING 1 (Era 2 Middle City — 中城坊市, 24 zoned parcels outside Era 1 Wall)
            // Ordered organically from main cardinal avenues outward around the ring boulevard!
            // =========================================================================
            // South & North main gate avenue frontages (Trade & Civic heart of middle city)
            Add(1, TownBuildingKind.Market, "中城南市", 5.4f, -17.8f, 180f, 14f);
            Add(1, TownBuildingKind.Cottage, "中城南坊", -5.4f, -17.8f, 180f, 12f);
            Add(1, TownBuildingKind.Cottage, "中城北坊", -5.4f, 17.8f, 0f, 12f);
            Add(1, TownBuildingKind.Granary, "中城北仓", 5.4f, 17.8f, 0f, 15f);

            // East & West main gate avenue flanks (Production & Residential quarters)
            Add(1, TownBuildingKind.Workshop, "中城东作坊", 24.2f, 5.6f, 90f, 16f);
            Add(1, TownBuildingKind.Market, "中城东市", 24.2f, -5.6f, 90f, 14f);
            Add(1, TownBuildingKind.Cottage, "中城西里", -24.2f, -5.6f, -90f, 12f);
            Add(1, TownBuildingKind.Cottage, "中城西宅", -24.2f, 5.6f, -90f, 12f);

            // Mid-boulevard fill blocks (North & South rows)
            Add(1, TownBuildingKind.Cottage, "中城东里", 11.0f, -17.8f, 180f, 13f);
            Add(1, TownBuildingKind.Cottage, "中城西南坊", -11.0f, -17.8f, 180f, 13f);
            Add(1, TownBuildingKind.Workshop, "中城木工坊", 11.0f, 17.8f, 0f, 16f);
            Add(1, TownBuildingKind.Cottage, "中城西北坊", -11.0f, 17.8f, 0f, 13f);

            // Outer mid-boulevard blocks
            Add(1, TownBuildingKind.Market, "中城商栈", 16.6f, -17.8f, 180f, 15f);
            Add(1, TownBuildingKind.Cottage, "中城安居里", -16.6f, -17.8f, 180f, 13f);
            Add(1, TownBuildingKind.Granary, "中城货栈", 16.6f, 17.8f, 0f, 16f);
            Add(1, TownBuildingKind.Cottage, "中城学士巷", -16.6f, 17.8f, 0f, 13f);

            // East & West upper/lower flanks
            Add(1, TownBuildingKind.Workshop, "中城窑坊", 24.2f, 11.2f, 90f, 16f);
            Add(1, TownBuildingKind.Cottage, "中城商贾院", 24.2f, -11.2f, 90f, 14f);
            Add(1, TownBuildingKind.Cottage, "中城柳巷", -24.2f, -11.2f, -90f, 13f);
            Add(1, TownBuildingKind.Watchtower, "中城钟鼓楼", -24.2f, 11.2f, -90f, 18f);

            // 4 Corner districts of Middle Ring (compact footprints clear of corner bastions!)
            Add(1, TownBuildingKind.Watchtower, "中城东南望楼", 23.6f, -17.6f, 180f, 18f);
            Add(1, TownBuildingKind.Cottage, "中城西南里", -23.6f, -17.6f, 180f, 14f);
            Add(1, TownBuildingKind.Cottage, "中城东北坊", 23.6f, 17.6f, 0f, 14f);
            Add(1, TownBuildingKind.Market, "中城北广场市", -23.6f, 17.6f, 0f, 16f);

            // =========================================================================
            // RING 2 (Era 3 Outer Grand Metropolis — 外城巨郭, 40 zoned parcels)
            // =========================================================================
            // First wave: Grand South/North/East/West radial avenue gateways
            Add(2, TownBuildingKind.Market, "外城南大街市", 5.6f, -26.9f, 180f, 16f);
            Add(2, TownBuildingKind.Market, "外城新南市", -5.6f, -26.9f, 180f, 16f);
            Add(2, TownBuildingKind.Cottage, "外城北通坊", -5.6f, 26.9f, 0f, 14f);
            Add(2, TownBuildingKind.Granary, "外城大仓", 5.6f, 26.9f, 0f, 18f);
            Add(2, TownBuildingKind.Market, "外城东门集", 36.0f, -5.4f, 90f, 16f);
            Add(2, TownBuildingKind.Workshop, "外城大工坊", 36.0f, 5.4f, 90f, 18f);
            Add(2, TownBuildingKind.Cottage, "外城西门坊", -36.0f, -5.4f, -90f, 14f);
            Add(2, TownBuildingKind.Cottage, "外城西华里", -36.0f, 5.4f, -90f, 14f);

            // Second wave: Inner boulevard avenues
            Add(2, TownBuildingKind.Cottage, "外城永安坊", 11.2f, -26.9f, 180f, 14f);
            Add(2, TownBuildingKind.Cottage, "外城长乐坊", -11.2f, -26.9f, 180f, 14f);
            Add(2, TownBuildingKind.Workshop, "外城织造坊", 11.2f, 26.9f, 0f, 18f);
            Add(2, TownBuildingKind.Cottage, "外城文昌里", -11.2f, 26.9f, 0f, 14f);
            Add(2, TownBuildingKind.Workshop, "外城冶铸厂", 36.0f, 10.7f, 90f, 18f);
            Add(2, TownBuildingKind.Cottage, "外城东郊里", 36.0f, -10.7f, 90f, 15f);
            Add(2, TownBuildingKind.Cottage, "外城清平里", -36.0f, -10.7f, -90f, 15f);
            Add(2, TownBuildingKind.Cottage, "外城翠微坊", -36.0f, 10.7f, -90f, 15f);

            // Third wave: Mid-outer commercial & residential districts
            Add(2, TownBuildingKind.Market, "外城商行街", 17.8f, -26.9f, 180f, 16f);
            Add(2, TownBuildingKind.Cottage, "外城太平里", -17.8f, -26.9f, 180f, 15f);
            Add(2, TownBuildingKind.Granary, "外城丰储仓", 17.8f, 26.9f, 0f, 18f);
            Add(2, TownBuildingKind.Hall, "外城巡检司", -17.8f, 26.9f, 0f, 22f);
            Add(2, TownBuildingKind.Granary, "外城东转运仓", 36.0f, 16.0f, 90f, 18f);
            Add(2, TownBuildingKind.Market, "外城货市", 36.0f, -16.0f, 90f, 16f);
            Add(2, TownBuildingKind.Cottage, "外城西郊宅", -36.0f, -16.0f, -90f, 15f);
            Add(2, TownBuildingKind.Watchtower, "外城西望楼", -36.0f, 16.0f, -90f, 19f);

            // Fourth wave: Extended urban blocks
            Add(2, TownBuildingKind.Cottage, "外城兴隆坊", 23.6f, -26.9f, 180f, 15f);
            Add(2, TownBuildingKind.Cottage, "外城福宁里", -23.6f, -26.9f, 180f, 15f);
            Add(2, TownBuildingKind.Workshop, "外城车马行", 23.6f, 26.9f, 0f, 18f);
            Add(2, TownBuildingKind.Cottage, "外城书香里", -23.6f, 26.9f, 0f, 15f);
            Add(2, TownBuildingKind.Cottage, "外城东隅坊", 36.0f, 21.2f, 90f, 16f);
            Add(2, TownBuildingKind.Cottage, "外城南隅里", 36.0f, -21.2f, 90f, 16f);
            Add(2, TownBuildingKind.Cottage, "外城西南新坊", -36.0f, -21.2f, -90f, 16f);
            Add(2, TownBuildingKind.Cottage, "外城西北新坊", -36.0f, 21.2f, -90f, 16f);

            // Fifth wave: Outer corner plazas & landmarks
            Add(2, TownBuildingKind.Cottage, "外城广济坊", 29.4f, -26.9f, 180f, 16f);
            Add(2, TownBuildingKind.Market, "外城西市棚", -29.4f, -26.9f, 180f, 17f);
            Add(2, TownBuildingKind.Cottage, "外城北郊里", 29.4f, 26.9f, 0f, 16f);
            Add(2, TownBuildingKind.Cottage, "外城德胜坊", -29.4f, 26.9f, 0f, 16f);
            Add(2, TownBuildingKind.Watchtower, "外城东南角署", 35.4f, -26.7f, 180f, 20f);
            Add(2, TownBuildingKind.Watchtower, "外城西南角署", -35.4f, -26.7f, 180f, 20f);
            Add(2, TownBuildingKind.Watchtower, "外城东北角署", 35.4f, 26.7f, 0f, 20f);
            Add(2, TownBuildingKind.Market, "外城西北大市", -35.4f, 26.7f, 0f, 20f);

            return list.ToArray();
        }

        TownStreet[] BuildMiddleRingStreets()
        {
            var r1 = TownFortifications.ForRing(0);
            var r2 = TownFortifications.ForRing(1);
            const float bx = 19.6f, bz = 14.4f;
            return new[]
            {
                // 4 Cardinal radial avenues connecting Era 1 gates -> Era 2 gates
                new TownStreet(TownDistrict.MainStreet, .76f, new Vector2(0, -r1.HalfNorth), new Vector2(0, -r2.HalfNorth)),
                new TownStreet(TownDistrict.MainStreet, .76f, new Vector2(0, r1.HalfNorth), new Vector2(0, r2.HalfNorth)),
                new TownStreet(TownDistrict.MainStreet, .76f, new Vector2(r1.HalfEast, 0), new Vector2(r2.HalfEast, 0)),
                new TownStreet(TownDistrict.MainStreet, .76f, new Vector2(-r1.HalfEast, 0), new Vector2(-r2.HalfEast, 0)),
                // Middle Ring Boulevard (Cities: Skylines Ringstraße encircling Era 1 Wall)
                new TownStreet(TownDistrict.Trade, .70f, new Vector2(-bx, -bz), new Vector2(bx, -bz)),
                new TownStreet(TownDistrict.Housing, .70f, new Vector2(-bx, bz), new Vector2(bx, bz)),
                new TownStreet(TownDistrict.Production, .70f, new Vector2(bx, -bz), new Vector2(bx, bz)),
                new TownStreet(TownDistrict.Civic, .70f, new Vector2(-bx, -bz), new Vector2(-bx, bz))
            };
        }

        TownStreet[] BuildOuterRingStreets()
        {
            var r2 = TownFortifications.ForRing(1);
            var r3 = TownFortifications.ForRing(2);
            const float bx = 31.4f, bz = 23.4f;
            return new[]
            {
                // 4 Cardinal radial avenues connecting Era 2 gates -> Era 3 gates
                new TownStreet(TownDistrict.MainStreet, .84f, new Vector2(0, -r2.HalfNorth), new Vector2(0, -r3.HalfNorth)),
                new TownStreet(TownDistrict.MainStreet, .84f, new Vector2(0, r2.HalfNorth), new Vector2(0, r3.HalfNorth)),
                new TownStreet(TownDistrict.MainStreet, .84f, new Vector2(r2.HalfEast, 0), new Vector2(r3.HalfEast, 0)),
                new TownStreet(TownDistrict.MainStreet, .84f, new Vector2(-r2.HalfEast, 0), new Vector2(-r3.HalfEast, 0)),
                // Grand Outer Ring Boulevard (外环通衢)
                new TownStreet(TownDistrict.Trade, .78f, new Vector2(-bx, -bz), new Vector2(bx, -bz)),
                new TownStreet(TownDistrict.Housing, .78f, new Vector2(-bx, bz), new Vector2(bx, bz)),
                new TownStreet(TownDistrict.Production, .78f, new Vector2(bx, -bz), new Vector2(bx, bz)),
                new TownStreet(TownDistrict.Housing, .78f, new Vector2(-bx, -bz), new Vector2(-bx, bz))
            };
        }

        internal void EnsureExpansionSurvey(bool force = false)
        {
            if (Village || ExpansionLots.Length == 0) return;
            int terrainRev = WorkWorld?.EffectiveTerrainRevision ?? -1;
            if (!force && surveyedExpansionSite == Site && surveyedExpansionTerrain == terrainRev &&
                (Site?.District==null || Site.District.Matches(Site.City)) &&
                ReferenceEquals(surveyedExpansionProbe, TerrainProbeOverride))
                return;
            surveyedExpansionSite = Site;
            surveyedExpansionTerrain = terrainRev;
            surveyedExpansionProbe = TerrainProbeOverride;

            // Re-fit the organic ring outlines, parcels, avenues & farmsteads onto the real terrain before surveying them.
            bool hasSurveySource = TerrainProbeOverride != null || (Site != null && WorkWorld != null && Site.Scale > 0f);
            RebuildOrganicExpansion(terrainAware: hasSurveySource);

            var core = TownFortifications.ForRing(0);
            middleDryLotCount = 0;
            outerDryLotCount = 0;
            for (int i = 0; i < ExpansionLots.Length; i++)
            {
                var lot = ExpansionLots[i];
                var inner = lot.Ring == 1 ? core : ExpansionRings[0].Layout;
                var outer = lot.Ring == 1 ? ExpansionRings[0].Layout : ExpansionRings[1].Layout;
                float th = Mathf.Atan2(lot.Position.y, lot.Position.x);
                float rin = inner.RadiusAt(th), rout = outer.RadiusAt(th);
                float beltWidth = rout - rin;
                var ringStreets = lot.Ring == 1 ? middleRingStreets : outerRingStreets;
                float lotRad = HistoricLotRadius(lot.Kind);
                bool dry = beltWidth >= 4.4f && IsDryExpansionBox(lot.Position, 1.75f, 1.75f)
                    && !PointClipsStreetArray(lot.Position, lotRad, ringStreets, 0.05f);
                if (!dry && hasSurveySource && beltWidth >= 5.0f)
                {
                    // Coastal/cliff-adjacent lot: try nudging slightly inward toward the inner wall without hitting ring streets.
                    var dir = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
                    float r = lot.Position.magnitude;
                    foreach (float shift in new[] { 1.4f, 2.5f })
                    {
                        if (r - shift < rin + 2.35f) break;
                        var cand = lot.Position - dir * shift;
                        if (IsDryExpansionBox(cand, 1.65f, 1.65f)
                            && !PointClipsStreetArray(cand, lotRad, ringStreets, 0.05f))
                        {
                            lot.Position = cand;
                            dry = true;
                            break;
                        }
                    }
                }
                lot.Dry = dry;
                if (!dry) continue;
                if (lot.Ring == 1) middleDryLotCount++;
                else outerDryLotCount++;
            }

            for (int r = 0; r < ExpansionRings.Length; r++)
            {
                var ring = ExpansionRings[r];
                uint dryMask = 0u, shoreMask = 0u, riverMask = 0u;
                for (int s = 0; s < TownFortifications.SectionCount; s++)
                {
                    var sec = ring.Layout.Sections[s];
                    if (!hasSurveySource)
                    {
                        dryMask |= 1u << s;
                        continue;
                    }
                    float half = sec.Length * 0.40f;
                    var c = sec.Center;
                    var l = c - sec.Tangent * half;
                    var rt = c + sec.Tangent * half;
                    var outward = -sec.Inward;

                    var tc = SampleUrbanTerrain(c);
                    var tl = SampleUrbanTerrain(l);
                    var tr = SampleUrbanTerrain(rt);
                    var to1 = SampleUrbanTerrain(c + outward * 2.4f);
                    var to2 = SampleUrbanTerrain(c + outward * 5.2f);
                    var to3 = SampleUrbanTerrain(c + outward * 8.4f);
                    var tol = SampleUrbanTerrain(l + outward * 3.0f);
                    var tor = SampleUrbanTerrain(rt + outward * 3.0f);

                    bool nearSea = tc == UrbanTerrainKind.SeaWater || tl == UrbanTerrainKind.SeaWater || tr == UrbanTerrainKind.SeaWater ||
                                   to1 == UrbanTerrainKind.SeaWater || to2 == UrbanTerrainKind.SeaWater || to3 == UrbanTerrainKind.SeaWater ||
                                   tol == UrbanTerrainKind.SeaWater || tor == UrbanTerrainKind.SeaWater;
                    bool nearRiver = !nearSea && (tc == UrbanTerrainKind.River || tl == UrbanTerrainKind.River || tr == UrbanTerrainKind.River ||
                                     to1 == UrbanTerrainKind.River || to2 == UrbanTerrainKind.River || tol == UrbanTerrainKind.River || tor == UrbanTerrainKind.River);

                    var prevRing = r == 0 ? core : ExpansionRings[r - 1].Layout;
                    float secTh = Mathf.Atan2(c.y, c.x);
                    bool huggingPrevWall = c.magnitude <= prevRing.RadiusAt(secTh) + 3.2f;
                    bool anchoredToLand =
                        huggingPrevWall ||
                        tc <= UrbanTerrainKind.SteepSlope || tl <= UrbanTerrainKind.SteepSlope || tr <= UrbanTerrainKind.SteepSlope ||
                        SampleUrbanTerrain(c + sec.Inward * 2.4f) <= UrbanTerrainKind.SteepSlope ||
                        SampleUrbanTerrain(c + sec.Inward * 4.8f) <= UrbanTerrainKind.SteepSlope;

                    if (nearSea)
                    {
                        shoreMask |= 1u << s;
                        // Coastal & island seawalls (沿岸拍墙) seat their deep stone breakwater plinth right along the shore!
                        if (anchoredToLand || TerrainArchetype == TownTerrainArchetype.Island)
                            dryMask |= 1u << s;
                    }
                    else if (nearRiver)
                    {
                        riverMask |= 1u << s;
                        if (anchoredToLand) dryMask |= 1u << s;
                    }
                    else
                    {
                        bool dry = tc <= UrbanTerrainKind.SteepSlope &&
                                   (tl <= UrbanTerrainKind.SteepSlope || tr <= UrbanTerrainKind.SteepSlope);
                        if (dry) dryMask |= 1u << s;
                    }
                }
                ring.DrySectionMask = dryMask;
                ring.ShoreSectionMask = shoreMask;
                ring.RiverSectionMask = riverMask;
            }
            SurveyReclaimedLots(core, ExpansionRings[0].Layout, ExpansionRings[1].Layout, hasSurveySource);
        }

        bool IsDryExpansionBox(Vector2 center, float halfX, float halfY)
        {
            if (TerrainProbeOverride == null && (Site == null || WorkWorld == null || Site.Scale <= 0f)) return true;
            return SampleUrbanTerrain(center) == UrbanTerrainKind.DryFlat &&
                   SampleUrbanTerrain(center + new Vector2(-halfX, -halfY)) == UrbanTerrainKind.DryFlat &&
                   SampleUrbanTerrain(center + new Vector2(halfX, -halfY)) == UrbanTerrainKind.DryFlat &&
                   SampleUrbanTerrain(center + new Vector2(halfX, halfY)) == UrbanTerrainKind.DryFlat &&
                   SampleUrbanTerrain(center + new Vector2(-halfX, halfY)) == UrbanTerrainKind.DryFlat;
        }

        internal bool IsDryExpansionPoint(Vector2 position)
        {
            if (TerrainProbeOverride != null) return TerrainProbeOverride(position) == UrbanTerrainKind.DryFlat;
            if (Site == null || WorkWorld == null || Site.Scale <= 0f) return true;
            var loc = Site.Offset(position);
            double gx = PlanetCoordinateSystem.MapU(loc) * WorkWorld.Width;
            double gy = Math.Min(WorkWorld.Height - 1e-6, PlanetCoordinateSystem.MapV(loc) * WorkWorld.Height);
            int ix = (int)Math.Floor(gx) % WorkWorld.Width;
            if (ix < 0) ix += WorkWorld.Width;
            int iy = Math.Max(0, Math.Min(WorkWorld.Height - 1, (int)Math.Floor(gy)));
            int tile = WorkWorld.Index(ix, iy);
            if (Site.District!=null && !Site.District.Owns(tile))return false;
            return EmpireCraft.Core.SettlementGround.DryWorkPoint(WorkWorld, tile, gx, gy);
        }

        internal bool CanExpandUrbanRings => !Village && !CampFortifications(Site?.ArchitectureFamily) && ExpansionRings.Length >= 2;

        internal void AdvanceUrbanGrowth(float daylightSeconds, int population, bool liveForeground = false)
        {
            if (!CanExpandUrbanRings || daylightSeconds <= 0f || !FMath.Finite(daylightSeconds) || population <= 0) return;
            // Core settlement and Era 1 inner wall must be established before outward rings sprout.
            if (Completed < Lots.Length || FortificationWork < TownFortifications.TotalWork) return;
            if (UnderSiegeBlockade || PioneerFounded && !CanSendMasons()) return;

            EnsureExpansionSurvey();
            int farmCrews=PioneerFounded ? ConstructionShift(population) : 0;
            float popScale = population < 120 ? 0.72f : population < 500 ? 1.0f : population < 1500 ? 1.38f : 1.75f;
            float prevGrowth = UrbanGrowthWork;
            bool layoutChanged = false;

            // Step in bounded quanta so large offscreen calendar jumps and live 0.05s ticks
            // progress smoothly through Middle Ring sprawl -> Era 2 Wall -> Outer Ring sprawl -> Era 3 Wall.
            float remaining = daylightSeconds;
            const float MaxQuantum = 8f;
            while (remaining > 1e-4f)
            {
                float dt = Mathf.Min(remaining, MaxQuantum);
                remaining -= dt;

                float work = dt * popScale * (liveForeground ? LiveUrbanGrowthRate : 1.0f);
                UrbanGrowthWork = Mathf.Min(100000f, UrbanGrowthWork + work);

                // --- Phase 2: Unlock Middle Ring (中城新区 + 二期中城墙 / 海岛环岸墙) ---
                bool canMid = middleDryLotCount > 0 || (TerrainArchetype == TownTerrainArchetype.Island && ExpansionRings[0].DryFraction >= 0.5f);
                if (UrbanExpansionTier < 1 && RingDemand(1,population) && UrbanGrowthWork >= MiddleRingTriggerWork && canMid)
                {
                    UrbanExpansionTier = 1;
                    layoutChanged = true;
                }
                if (UrbanExpansionTier >= 1)
                {
                    float ringBudget = liveForeground ? work * 0.65f : dt * popScale;
                    int midAllowed = AllowedExpansionLotsForDemand(1, population, middleDryLotCount);
                    if (AdvanceRingLots(1, ringBudget, maxConcurrent: 2, maxAllowedLots: midAllowed)) layoutChanged = true;

                    var middleRing = ExpansionRings[0];
                    int middleDone = CountCompletedExpansionLots(1);
                    bool middleWallReady = middleDryLotCount > 0
                        ? middleDone >= Math.Max(1, Mathf.CeilToInt(middleDryLotCount * MiddleWallSprawlRatio))
                        : middleRing.DryFraction >= 0.5f;
                    if (!middleRing.Started && middleWallReady && !WallsAreCeremonial && SpendLocalTimber(TownBuildingKind.Watchtower))
                    {
                        middleRing.Started = true;
                        layoutChanged = true;
                    }
                    if (middleRing.Started && !middleRing.Completed)
                    {
                        int beforeSec = middleRing.BuiltSections;
                        float wallStep = liveForeground ? dt * (LiveUrbanGrowthRate * 0.42f) * popScale : dt * popScale * 0.95f;
                        middleRing.Work = Mathf.Min(middleRing.TotalWork, middleRing.Work + wallStep);
                        if (middleRing.BuiltSections != beforeSec || middleRing.Completed) layoutChanged = true;
                    }
                }

                // --- Phase 3: Unlock Outer Ring (外城巨郭 + 三期外城墙 / 海岛重垣) ---
                bool canOut = outerDryLotCount > 0 || (TerrainArchetype == TownTerrainArchetype.Island && ExpansionRings[1].DryFraction >= 0.5f);
                bool middleReady = ExpansionRings[0].Completed
                    || (WallsAreCeremonial && CountCompletedExpansionLots(1) >= Math.Max(1, middleDryLotCount / 2));
                if (UrbanExpansionTier < 2 && RingDemand(2,population) &&
                    UrbanGrowthWork >= OuterRingTriggerWork &&
                    middleReady &&
                    canOut)
                {
                    UrbanExpansionTier = 2;
                    layoutChanged = true;
                }
                if (UrbanExpansionTier >= 2)
                {
                    float ringBudget = liveForeground ? work * 0.85f : dt * popScale * 1.15f;
                    int outAllowed = AllowedExpansionLotsForDemand(2, population, outerDryLotCount);
                    if (AdvanceRingLots(2, ringBudget, maxConcurrent: 3, maxAllowedLots: outAllowed)) layoutChanged = true;

                    var outerRing = ExpansionRings[1];
                    int outerDone = CountCompletedExpansionLots(2);
                    bool outerWallReady = outerDryLotCount > 0
                        ? outerDone >= Math.Max(1, Mathf.CeilToInt(outerDryLotCount * OuterWallSprawlRatio))
                        : outerRing.DryFraction >= 0.5f;
                    if (!outerRing.Started && outerWallReady && !WallsAreCeremonial && SpendLocalTimber(TownBuildingKind.Watchtower))
                    {
                        outerRing.Started = true;
                        layoutChanged = true;
                    }
                    if (outerRing.Started && !outerRing.Completed)
                    {
                        int beforeSec = outerRing.BuiltSections;
                        float wallStep = liveForeground ? dt * (LiveUrbanGrowthRate * 0.48f) * popScale : dt * popScale * 1.0f;
                        outerRing.Work = Mathf.Min(outerRing.TotalWork, outerRing.Work + wallStep);
                        if (outerRing.BuiltSections != beforeSec || outerRing.Completed) layoutChanged = true;
                    }
                }

                if (PioneerFounded && UrbanExpansionTier > 0) AdvancePioneerFarmsteads(work,farmCrews);
                if (AdvanceWallDemolitionAndInfill(dt, popScale, liveForeground)) layoutChanged = true;
            }

            if (IsModernMetropolis)
                AdvanceModernConstruction(daylightSeconds, population, liveForeground);

            if (layoutChanged || Mathf.FloorToInt(prevGrowth / 120f) != Mathf.FloorToInt(UrbanGrowthWork / 120f))
            {
                UrbanLayoutRevision++;
                PublishWallWatch();
            }
        }

        bool AdvanceRingLots(int ring, float budget, int maxConcurrent, int maxAllowedLots = int.MaxValue)
        {
            if (budget <= 0f) return false;
            bool changed = false;
            int active = 0;
            int builtOrActive = 0;
            for (int i = 0; i < ExpansionLots.Length; i++)
            {
                var lot = ExpansionLots[i];
                if (lot.Ring == ring && lot.Dry && (lot.Completed || lot.Done > 0f)) builtOrActive++;
            }
            for (int i = 0; i < ExpansionLots.Length && active < maxConcurrent; i++)
            {
                var lot = ExpansionLots[i];
                if (lot.Ring != ring || !lot.Dry || lot.Completed) continue;
                bool wasStarted = lot.Done > 0f;
                if (!wasStarted && builtOrActive >= maxAllowedLots) continue;
                if (!wasStarted && !SpendLocalTimber(lot.Kind)) continue;
                if (!wasStarted) builtOrActive++;
                bool wasDone = lot.Completed;
                float slice = budget / maxConcurrent;
                lot.Done = Mathf.Min(lot.Work, lot.Done + slice);
                if (!wasStarted && lot.Done > 0f) changed = true;
                if (!wasDone && lot.Completed) changed = true;
                active++;
            }
            return changed;
        }

        internal int CountCompletedExpansionLots(int ring)
        {
            int n = 0;
            for (int i = 0; i < ExpansionLots.Length; i++)
                if (ExpansionLots[i].Ring == ring && ExpansionLots[i].Dry && ExpansionLots[i].Completed) n++;
            return n;
        }

        internal int CountDryExpansionLots(int ring)
        {
            EnsureExpansionSurvey();
            return ring == 1 ? middleDryLotCount : outerDryLotCount;
        }

        /// <summary>
        /// Immediately starts the next urban expansion wave (Middle Ring or Outer Ring) once the previous wall is finished.
        /// Used both by the Cities: Skylines HUD "规划扩建" button and deterministic tests.
        /// </summary>
        internal bool TriggerNextUrbanExpansion()
        {
            if (!CanExpandUrbanRings || !RingDemand(UrbanExpansionTier+1,Site?.Population ?? 0)) return false;
            if (Completed < Lots.Length || FortificationWork < TownFortifications.TotalWork) return false;
            EnsureExpansionSurvey();
            bool canMid = middleDryLotCount > 0 || (TerrainArchetype == TownTerrainArchetype.Island && ExpansionRings[0].DryFraction >= 0.5f);
            bool canOut = outerDryLotCount > 0 || (TerrainArchetype == TownTerrainArchetype.Island && ExpansionRings[1].DryFraction >= 0.5f);
            if (UrbanExpansionTier < 1 && canMid)
            {
                UrbanGrowthWork = Mathf.Max(UrbanGrowthWork, MiddleRingTriggerWork);
                UrbanExpansionTier = 1;
                UrbanLayoutRevision++;
                return true;
            }
            if (UrbanExpansionTier == 1 && ExpansionRings[0].Completed && canOut)
            {
                UrbanGrowthWork = Mathf.Max(UrbanGrowthWork, OuterRingTriggerWork);
                UrbanExpansionTier = 2;
                UrbanLayoutRevision++;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Seeds historical multi-era growth for already-aged cities when loading into a world
        /// that already has simulated months (leaves Day-0 newly initialized worlds at opening state
        /// so core offscreen development & existing startup benchmarks stay unchanged).
        /// </summary>
        internal void SeedUrbanHistory()
        {
            if (PioneerFounded || !CanExpandUrbanRings || Site?.City == null || Site.City.World == null) return;
            var city = Site.City;
            int monthsOld = Math.Max(0, city.World.Month - city.FoundedMonth);
            if (monthsOld < 6) return;

            EnsureExpansionSurvey();
            int pop = Math.Max(1, Site.Population);
            // Complete core & Era 1 wall for genuinely historical cities
            Completed = Lots.Length;
            for (int i = 0; i < Lots.Length; i++) Lots[i].Done = Lots[i].Work;
            // Inherited masonry predates the current campaign. A new order
            // would charge the present warehouse for the founder's wall.
            if (!FortificationsStarted) RestoreFortifications(true,TownFortifications.TotalWork,0);
            else if(FortificationTargetTier==1)AdvanceFortifications(TownFortifications.TotalWork);

            float simulatedDaylight = monthsOld * 95f * (city.IsCapital() ? 1.45f : 1.0f);
            AdvanceUrbanGrowth(simulatedDaylight, pop, liveForeground: false);
        }

        /// <summary>
        /// Synchronizes outer expansion ring gate sealing when this city is under attack.
        /// Rings already breached & entered by besiegers stay thrown open while remaining inner rings stay sealed!
        /// </summary>
        internal void SyncExpansionSiegeGates(bool underAttack)
        {
            if (ExpansionRings.Length == 0) return;
            for (int r = 0; r < ExpansionRings.Length; r++)
            {
                bool seal = underAttack && !WallsAreCeremonial && !IsWallRingCaptured(ExpansionRings[r].Era);
                byte mask = seal ? (byte)((1 << TownFortifications.Sides) - 1) : (byte)0;
                if (ExpansionRings[r].ClosedGateMask != mask)
                    ExpansionRings[r].ClosedGateMask = mask;
            }
        }

        /// <summary>
        /// Real internal urban area (m²) enclosed/developed inside this city.
        /// Scales continuously from ~320 m² (young founding core) -> ~847 m² (Era 1 walled core)
        /// -> ~2,402 m² (Era 2 two-wall city) -> ~4,880 m² (Era 3 three-wall grand metropolis),
        /// naturally weighted by dry buildable land around rivers and coasts.
        /// </summary>
        internal float InternalAreaSqM
        {
            get
            {
                if (Village)
                {
                    var vExt = SettlementGround.PlotHalfExtents(true);
                    float ratio = Lots.Length > 0 ? Mathf.Clamp((Completed + 0.5f) / Lots.Length, 0.35f, 1f) : 0.5f;
                    return (float)(4.0 * vExt.East * vExt.North) * ratio;
                }

                float era1Full = TownFortifications.ForRing(0).EnclosedAreaSqM; // ~846.6 m²
                float coreLotRatio = Lots.Length > 0 ? Mathf.Clamp01(Completed / (float)Lots.Length) : 1f;
                float era1WallRatio = FortificationsStarted ? Mathf.Clamp01(FortificationWork / TownFortifications.TotalWork) : 0f;
                float area = Mathf.Lerp(320f, 760f, coreLotRatio) + (era1Full - 760f) * era1WallRatio;

                if (ExpansionRings.Length >= 2)
                {
                    EnsureExpansionSurvey();
                    if (UrbanExpansionTier >= 1 && (middleDryLotCount > 0 || ExpansionRings[0].DryFraction >= 0.5f))
                    {
                        float ring2Delta = Mathf.Max(0f, ExpansionRings[0].Layout.EnclosedAreaSqM - era1Full); // ~1,555.8 m²
                        float lotFill = middleDryLotCount > 0 ? CountCompletedExpansionLots(1) / (float)middleDryLotCount : 1f;
                        float wallFill = ExpansionRings[0].Progress;
                        float dryRatio = middleDryLotCount > 0
                            ? Mathf.Clamp(0.5f * (middleDryLotCount / 24f) + 0.5f * ExpansionRings[0].DryFraction, 0.15f, 1f)
                            : Mathf.Clamp(ExpansionRings[0].DryFraction, 0.25f, 1f);
                        // Suburbs add up to 62% of the ring's area as blocks build; enclosing Era 2 Wall adds the remaining 38%.
                        float factor = Mathf.Clamp01(0.14f + 0.48f * lotFill + 0.38f * wallFill);
                        area += ring2Delta * dryRatio * factor;
                    }
                    if (UrbanExpansionTier >= 2 && (outerDryLotCount > 0 || ExpansionRings[1].DryFraction >= 0.5f))
                    {
                        float ring3Delta = Mathf.Max(0f, ExpansionRings[1].Layout.EnclosedAreaSqM - ExpansionRings[0].Layout.EnclosedAreaSqM); // ~2,477.9 m²
                        float lotFill = outerDryLotCount > 0 ? CountCompletedExpansionLots(2) / (float)outerDryLotCount : 1f;
                        float wallFill = ExpansionRings[1].Progress;
                        float dryRatio = outerDryLotCount > 0
                            ? Mathf.Clamp(0.5f * (outerDryLotCount / 40f) + 0.5f * ExpansionRings[1].DryFraction, 0.15f, 1f)
                            : Mathf.Clamp(ExpansionRings[1].DryFraction, 0.25f, 1f);
                        float factor = Mathf.Clamp01(0.12f + 0.48f * lotFill + 0.40f * wallFill);
                        area += ring3Delta * dryRatio * factor;
                    }
                    area += ReclaimedUrbanAreaBonus();
                }
                if (IsModernMetropolis && !Village)
                    area += ModernSprawlAreaSqM > 0f ? ModernSprawlAreaSqM : 16500f;
                return area;
            }
        }

        internal int ActiveWallEraCount
        {
            get
            {
                if (Village) return FortificationsStarted ? 1 : 0;
                int count = FortificationsStarted && FortificationWork > 0f && !InnerWallCleared ? 1 : 0;
                for (int r = 0; r < ExpansionRings.Length; r++)
                {
                    if (r == 0 && MiddleWallCleared) continue;
                    if (ExpansionRings[r].Started && ExpansionRings[r].Work > 0f) count++;
                }
                return count;
            }
        }

        internal int CompletedWallEraCount
        {
            get
            {
                if (Village) return CompletedFortificationTier > 0 ? 1 : 0;
                int count = CompletedFortificationTier > 0 && !InnerWallCleared ? 1 : 0;
                for (int r = 0; r < ExpansionRings.Length; r++)
                {
                    if (r == 0 && MiddleWallCleared) continue;
                    if (ExpansionRings[r].Completed) count++;
                }
                return count;
            }
        }

        internal string UrbanEraLabel
        {
            get
            {
                if (Village) return "乡野村落";
                bool r3Done = ExpansionRings.Length >= 2 && ExpansionRings[1].Completed;
                bool r3Started = ExpansionRings.Length >= 2 && ExpansionRings[1].Started;
                bool r2Done = ExpansionRings.Length >= 1 && ExpansionRings[0].Completed;
                bool r2Started = ExpansionRings.Length >= 1 && ExpansionRings[0].Started;
                if (r3Started)
                {
                    if (InnerWallDemolished && MiddleWallDemolished)
                        return r3Done ? "三期独垣巨城（拆旧墙拓地）" : "三期拓城（拆内墙筑外郭）";
                    if (InnerWallDemolished || MiddleWallDemolished)
                        return r3Done ? "三期双垣大城（拆古垣辟街）" : "三期扩建（筑外郭巨垣）";
                    return r3Done ? "三期巨郭（古垣·中城·外郭）" : "三期扩建（筑外郭巨垣）";
                }
                if (UrbanExpansionTier >= 2) return InnerWallDemolished ? "三期拓城（拆古垣拓外城）" : "三期拓城（外城新区营建）";
                if (r2Started)
                {
                    if (InnerWallDemolished) return r2Done ? "二期独垣新城（拆古垣拓地）" : "二期扩建（拆古垣筑新墙）";
                    return r2Done ? "二期扩城（内城·中城）" : "二期扩建（筑中期城墙）";
                }
                if (UrbanExpansionTier >= 1) return "二期拓城（中城坊市营建）";
                return CompletedFortificationTier > 0 ? "一期古城（内城古垣）" : "初创城邑";
            }
        }

        internal Vector4 UrbanGroundLayout()
        {
            if (Village || UrbanExpansionTier == 0) return TownDemoView.GroundLayout(Village, LayoutPlan);
            if (UrbanExpansionTier == 1) return new Vector4(30.8f, 23.0f, 0f, 0f);
            return new Vector4(43.0f, 32.4f, 0f, 0f);
        }

        internal float UrbanOuterRadiusMetres => Site?.District!=null && !Village && !UsesPioneerCamp ?
            (float)Math.Max(BuiltCoreRadius,DistrictFootprint.OccupiedRadius(CityViewBuilder.EraOf(Site),
                CityViewBuilder.PopulationOf(Site),Site.District.ProvinceCount)) :
            BuiltCoreRadius;

        float BuiltCoreRadius => Village
            ? (IsModernMetropolis ? 66f : 13f)
            : IsModernMetropolis ? (ModernMaturity >= 2 ? 286f : ModernMaturity == 1 ? 204f : 136f)
            : UrbanExpansionTier switch
        {
            2 => HistoricWardCount > 0 ? (HistoricArchetype == HistoricCityArchetype.ParadisTripleWall ? 208f : 158f) : (ActiveFarmsteadCount > 0 ? 59f : 45f),
            1 => HistoricWardCount > 0 ? (HistoricArchetype == HistoricCityArchetype.ParadisTripleWall ? 136f : 118f) : (ActiveFarmsteadCount > 0 ? 48f : 33f),
            _ => 18f
        };

        internal TownStreet[] ActiveCrowdStreets()
        {
            if (Village || UrbanExpansionTier == 0)
                return IsModernMetropolis && !Village ? CoreStreetsForPresentation() : Streets;
            int cacheKey = UrbanLayoutRevision * 67 + (IsModernMetropolis ? 1 : 0) + ModernWallClearanceRevision * 17;
            if (cachedCrowdStreets != null && cachedCrowdStreetsRev == cacheKey)
                return cachedCrowdStreets;

            if (IsModernMetropolis)
            {
                var mod = new List<TownStreet>(20);
                // 1) Clean orthogonal Modern Old-Town Core street grid (zero dead-end spurs or crooked medieval alleys!)
                mod.AddRange(CoreStreetsForPresentation());

                var core = TownFortifications.ForRing(0);
                // 2) Straight cardinal Middle-Ring radial avenues (skipping coastal waterfront sea-gates)
                if (UrbanExpansionTier >= 1 && ExpansionRings != null && ExpansionRings.Length >= 1)
                {
                    var ring1 = ExpansionRings[0].Layout;
                    for (int side = 0; side < TownFortifications.Sides; side++)
                    {
                        if (IsWaterfrontGate(side)) continue;
                        int gSec = TownFortifications.GateSection(side);
                        var a = core.Sections[gSec].Center;
                        var b = ring1.Sections[gSec].Center;
                        // Keep cardinal avenues laser-straight along x=0 / y=0 (zero wobbly bends!)
                        if (side == 0 || side == 2) { a.x = 0f; b.x = 0f; }
                        else { a.y = 0f; b.y = 0f; }
                        if (Vector2.Distance(a, b) >= 1.2f)
                            mod.Add(new TownStreet(TownDistrict.MainStreet, 1.32f, a, Vector2.Lerp(a, b, .5f), b));
                    }
                    // ONE crisp Inner Ring Boulevard: when Era-1 inner wall is demolished, trace the clean rectangular
                    // Era-1 wall line (±17.5 x ±13.0) and NEVER double-stack the curved middleRingStreets loop 1.5m outside it!
                    if (InnerWallCleared)
                    {
                        float e = core.HalfEast, n = core.HalfNorth;
                        mod.Add(new TownStreet(TownDistrict.Trade, 1.25f, new Vector2(-e, -n), new Vector2(0f, -n), new Vector2(e, -n)));
                        mod.Add(new TownStreet(TownDistrict.Production, 1.25f, new Vector2(e, -n), new Vector2(e, 0f), new Vector2(e, n)));
                        mod.Add(new TownStreet(TownDistrict.Housing, 1.25f, new Vector2(e, n), new Vector2(0f, n), new Vector2(-e, n)));
                        mod.Add(new TownStreet(TownDistrict.Civic, 1.25f, new Vector2(-e, n), new Vector2(-e, 0f), new Vector2(-e, -n)));
                    }
                    else if (middleRingStreets != null)
                    {
                        for (int i = 0; i < middleRingStreets.Length; i++)
                        {
                            var s = middleRingStreets[i];
                            if (s.Use == TownDistrict.MainStreet || s.Points == null || s.Points.Length < 2) continue;
                            mod.Add(new TownStreet(s.Use, 1.15f, s.Points));
                        }
                    }
                }

                // 3) Clean straight cardinal Outer-Ring gate-bridge crossings (stopping cleanly at bridgeExit, skipping sea-gates)
                if (UrbanExpansionTier >= 2 && outerRingStreets != null)
                {
                    float ringE = ModernParkwayHalfEast > 10f ? ModernParkwayHalfEast : 46f;
                    float ringN = ModernParkwayHalfNorth > 10f ? ModernParkwayHalfNorth : 36f;
                    for (int i = 0; i < outerRingStreets.Length; i++)
                    {
                        var s = outerRingStreets[i];
                        if (s.Use != TownDistrict.MainStreet || s.Points == null || s.Points.Length < 2) continue;
                        if (TryGetOuterRadialGateSide(s, out int gateSide))
                        {
                            if (IsWaterfrontGate(gateSide)) continue;
                            GetStandingGateBridge(gateSide, ringE, ringN, out var gateCenter, out var bridgeExit, out var outward);
                            Vector2 startPt = Vector2.Distance(s.Points[0], gateCenter) > 2.2f
                                ? s.Points[0]
                                : gateCenter - outward * 1.6f;
                            if (gateSide == 0 || gateSide == 2) startPt.x = gateCenter.x = bridgeExit.x = 0f;
                            else startPt.y = gateCenter.y = bridgeExit.y = 0f;
                            mod.Add(new TownStreet(s.Use, 1.38f, startPt, gateCenter, bridgeExit));
                        }
                    }
                }

                // 4) Middle-wall Ringstraße boulevard if Era-2 middle wall has also been demolished
                if (MiddleWallCleared && reclaimedMiddleStreets != null)
                {
                    for (int i = 0; i < reclaimedMiddleStreets.Length; i++)
                    {
                        var s = reclaimedMiddleStreets[i];
                        if (s.Points != null && s.Points.Length >= 2)
                            mod.Add(new TownStreet(s.Use, 1.25f, s.Points));
                    }
                }

                cachedCrowdStreets = mod.ToArray();
                cachedCrowdStreetsRev = cacheKey;
                return cachedCrowdStreets;
            }

            var list = new List<TownStreet>(Streets.Length + 24);
            list.AddRange(Streets);
            if (UrbanExpansionTier >= 1 && middleRingStreets != null) list.AddRange(middleRingStreets);
            if (UrbanExpansionTier >= 2 && outerRingStreets != null) list.AddRange(outerRingStreets);
            if (InnerWallCleared && reclaimedInnerStreets != null) list.AddRange(reclaimedInnerStreets);
            if (MiddleWallCleared && reclaimedMiddleStreets != null) list.AddRange(reclaimedMiddleStreets);
            cachedCrowdStreets = list.ToArray();
            cachedCrowdStreetsRev = cacheKey;
            return cachedCrowdStreets;
        }

        internal Rect ExpansionCourtyard(ExpansionLot lot)
        {
            var half = lot.Kind switch
            {
                TownBuildingKind.Hall => new Vector2(3.1f, 2.7f),
                TownBuildingKind.Market => new Vector2(2.7f, 2.5f),
                TownBuildingKind.Watchtower => new Vector2(2.1f, 2.1f),
                _ => new Vector2(2.4f, 2.3f)
            };
            return Rect.MinMaxRect(lot.Position.x - half.x, lot.Position.y - half.y,
                lot.Position.x + half.x, lot.Position.y + half.y);
        }

        internal bool HasNonDefaultExpansion =>
            UrbanGrowthWork > 0f || UrbanExpansionTier > 0 || DemolishedWallMask != 0 ||
            Array.Exists(ExpansionRings, r => r.Started || r.Work > 0f) ||
            Array.Exists(ExpansionLots, l => l.Done > 0f) ||
            Array.Exists(ReclaimedLots, l => l.Done > 0f);

        void WriteExpansionState(System.IO.BinaryWriter w)
        {
            w.Write(UrbanGrowthWork);
            w.Write((byte)UrbanExpansionTier);
            w.Write((byte)ExpansionRings.Length);
            for (int r = 0; r < ExpansionRings.Length; r++)
            {
                w.Write(ExpansionRings[r].Started);
                w.Write(ExpansionRings[r].Work);
                w.Write(ExpansionRings[r].ClosedGateMask);
            }
            w.Write((ushort)ExpansionLots.Length);
            for (int i = 0; i < ExpansionLots.Length; i++)
                w.Write(ExpansionLots[i].Done);
        }

        bool ReadExpansionState(System.IO.BinaryReader r, out float growthWork, out int tier,
            out (bool started, float work, byte closed)[] rings, out float[] lotDone)
        {
            growthWork = 0f; tier = 0; rings = null; lotDone = null;
            growthWork = r.ReadSingle();
            tier = r.ReadByte();
            int ringCount = r.ReadByte();
            if (!FMath.Finite(growthWork) || growthWork < 0f || tier > 2 || ringCount != ExpansionRings.Length) return false;
            rings = new (bool, float, byte)[ringCount];
            for (int i = 0; i < ringCount; i++)
            {
                bool s = r.ReadBoolean();
                float w = r.ReadSingle();
                byte c = r.ReadByte();
                if (!FMath.Finite(w) || w < 0f || w > ExpansionRings[i].TotalWork + 1e-3f || c >= (1 << TownFortifications.Sides)) return false;
                rings[i] = (s, Mathf.Min(w, ExpansionRings[i].TotalWork), c);
            }
            int lotCount = r.ReadUInt16();
            if (lotCount != ExpansionLots.Length) return false;
            lotDone = new float[lotCount];
            for (int i = 0; i < lotCount; i++)
            {
                float d = r.ReadSingle();
                if (!FMath.Finite(d) || d < 0f || d > ExpansionLots[i].Work + 1e-3f) return false;
                lotDone[i] = Mathf.Min(d, ExpansionLots[i].Work);
            }
            return true;
        }

        void ApplyExpansionState(float growthWork, int tier, (bool started, float work, byte closed)[] rings, float[] lotDone)
        {
            // RestoreLayout starts with a terrain-free preview. Rebuild the
            // same dry slots before the first paid street snapshot. Otherwise
            // a reloaded farm or tower moves until the next daylight shift.
            if(UsesPaidStreets && Completed==Lots.Length && Site!=null)EnsureExpansionSurvey();
            UrbanGrowthWork = growthWork;
            UrbanExpansionTier = tier;
            if (rings != null)
            {
                for (int i = 0; i < Math.Min(rings.Length, ExpansionRings.Length); i++)
                {
                    ExpansionRings[i].Started = rings[i].started;
                    ExpansionRings[i].Work = rings[i].work;
                    ExpansionRings[i].ClosedGateMask = rings[i].closed;
                }
            }
            if (lotDone != null)
            {
                for (int i = 0; i < Math.Min(lotDone.Length, ExpansionLots.Length); i++)
                    ExpansionLots[i].Done = lotDone[i];
            }
            UrbanLayoutRevision++;
        }
    }
}
