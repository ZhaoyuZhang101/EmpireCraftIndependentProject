using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum UrbanTerrainKind : byte
    {
        DryFlat,
        SteepSlope,
        River,
        SeaWater
    }

    internal enum TownTerrainArchetype : byte
    {
        Plains,
        Coastal,
        Island,
        Riverfront,
        Mountain
    }

    /// <summary>
    /// Terrain-adaptive organic urban growth (因地制宜):
    ///   - Surveys all 64 polar rays against real ocean/lake shorelines, river banks and mountain grades
    ///     (without being bounded by GatheringRadius) and classifies each city as Plains / Coastal / Island /
    ///     Riverfront / Mountain.
    ///   - Coastal & Island cities hug the true dry shoreline with continuous battered seawalls (沿岸拍墙)
    ///     and seaward harbor piers, while compensating asymmetrically inland when open plains exist.
    ///   - The 64 zoned parcels morph smoothly into the organic belt, avoiding wet pads and narrow seawall
    ///     promenades, and rise in storeys near radial avenues & markets (Cities: Skylines skyline).
    ///   - Suburban farmsteads (城郊农庄) fill fertile dry inland/riverbank hinterlands in 1–2 tiers.
    /// </summary>
    internal sealed partial class TownSettlement
    {
        internal int ExpansionLayoutGeneration { get; private set; }
        internal int UrbanForm { get; private set; }
        internal TownTerrainArchetype TerrainArchetype { get; private set; } = TownTerrainArchetype.Plains;
        int SettlementSeed;
        // Offline previews/validations without a TownSite can still specify a culture form or synthetic terrain probe.
        internal string LayoutFamilyOverride;
        internal Func<Vector2, UrbanTerrainKind> TerrainProbeOverride;

        internal void RebuildOrganicLayoutPreview()
        {
            if (TerrainProbeOverride != null) EnsureExpansionSurvey(force: true);
            else RebuildOrganicExpansion(terrainAware: false);
        }

        internal TownStreet[] MiddleRingStreetsPreview => middleRingStreets;
        internal TownStreet[] OuterRingStreetsPreview => outerRingStreets;

        internal string TerrainArchetypeLabel => TerrainArchetype switch
        {
            TownTerrainArchetype.Island => "海岛城·环岸筑垣",
            TownTerrainArchetype.Coastal => "临海港城·沿岸拍墙",
            TownTerrainArchetype.Riverfront => "滨河城·依水筑堤",
            TownTerrainArchetype.Mountain => "山城·依山就势",
            _ => "平原城"
        };

        const int OrganicSamples = 64;
        const float PerimeterSurveyMaxRadius = 74f;

        // Deterministic per-city seed (save/restore and repeated sessions reproduce the same organic plan).
        int OrganicSeed()
        {
            if (Site != null) return Site.Key;
            if (SettlementSeed != 0) return SettlementSeed;
            unchecked
            {
                int h = (int)2166136261;
                foreach (char ch in Name ?? "") h = (h ^ ch) * 16777619;
                return h;
            }
        }

        // Limit household plots, never the global road graph or a field worker
        // on the way to a mine. Those have their own crossing permissions.
        internal UrbanTerrainKind SampleUrbanTerrain(Vector2 position) =>
            Site?.District!=null && !Site.District.Contains(position.x,position.y) ?
                UrbanTerrainKind.SteepSlope : SurveyTerrain(position,false);

        // The strategic water tile can be sixty metres wide while the visible
        // channel occupies only a fifth of it. Use the published mean bank, not
        // daily flow, to keep permanent lots and bridge seats fixed across seasons.
        internal UrbanTerrainKind SurveyTerrain(Vector2 position,bool useChannel)
        {
            if (TerrainProbeOverride != null) return TerrainProbeOverride(position);
            return SurveyTerrain(Site,WorkWorld,position,useChannel);
        }

        // A shared boundary may be surveyed from a third village. Use the
        // actual founder's map tile for both projection and relative grade.
        internal static UrbanTerrainKind SurveyTerrain(TownSite Site,WorldData WorkWorld,Vector2 position,bool useChannel)
        {
            if (Site == null || WorkWorld == null || Site.Scale <= 0f) return UrbanTerrainKind.DryFlat;

            var loc = Site.Offset(position);
            double gx = PlanetCoordinateSystem.MapU(loc) * WorkWorld.Width;
            double gy = Math.Max(0.0, Math.Min(WorkWorld.Height - 1e-6, PlanetCoordinateSystem.MapV(loc) * WorkWorld.Height));
            double wrappedGx = gx - Math.Floor(gx / WorkWorld.Width) * WorkWorld.Width;
            int ix = Math.Max(0, Math.Min(WorkWorld.Width - 1, (int)Math.Floor(wrappedGx)));
            int iy = Math.Max(0, Math.Min(WorkWorld.Height - 1, (int)Math.Floor(gy)));
            int tile = WorkWorld.Index(ix, iy);

            var seaPt = new FlatSeaPoint(
                wrappedGx * 360.0 / WorkWorld.Width - 180.0,
                Math.Max(-90.0, Math.Min(90.0, gy * 180.0 / WorkWorld.Height - 90.0)));
            var wk = FlatGeographicSurface.WaterAt(WorkWorld, seaPt);
            if (wk == WaterKind.DeepOcean || wk == WaterKind.MiddleOcean || wk == WaterKind.ShallowOcean || wk == WaterKind.Lake)
                return UrbanTerrainKind.SeaWater;
            var curves=useChannel ? WorkWorld.Facts?.RiverCurves : null;
            bool precise=curves!=null && curves.SegmentCount>0;
            if (!precise && wk == WaterKind.River)
                return UrbanTerrainKind.River;

            // Match the exact signed shoreline distance field rendered by the terrain/ocean shader.
            if (WorkWorld.Facts != null)
            {
                float sd = FlatSurfaceSampling.SampleShore(WorkWorld, (float)wrappedGx, (float)gy);
                if (sd > -FlatWaterGeometry.SurveyBank) return UrbanTerrainKind.SeaWater;
            }

            if (precise)
            {
                float x=(float)wrappedGx, y=(float)gy;
                float bank=FlatWaterGeometry.SurveyBank;
                if(!curves.CanExcludeBank(x,y,bank) && curves.SampleMap(x,y).Distance<=bank)
                    return UrbanTerrainKind.River;
            }
            else if (!EmpireCraft.Core.SettlementGround.DryWorkPoint(WorkWorld, tile, wrappedGx, gy))
                return UrbanTerrainKind.River;

            if (CityHillside.Steep(WorkWorld, Site.Tile, tile, wrappedGx, gy))
                return UrbanTerrainKind.SteepSlope;
            return UrbanTerrainKind.DryFlat;
        }

        internal bool IsUrbanDrySegment(Vector2 from, Vector2 to) => IsPassableUrbanSegment(from,to,null);

        // Use the same permanent channel banks as street construction. The
        // enclosing strategic river tile includes entire dry farms. Without
        // river curves SurveyTerrain still uses the full strategic barrier.
        internal bool IsPassableUrbanSegment(Vector2 from,Vector2 to,CityLayout streets)
        {
            if (TerrainProbeOverride == null && (Site == null || WorkWorld == null || Site.Scale <= 0f)) return true;
            int steps = Math.Max(1, Mathf.CeilToInt((to-from).magnitude / .95f));
            for (int i = 0; i <= steps; i++)
            {
                var at=Vector2.Lerp(from,to,i/(float)steps);
                var ground=SurveyTerrain(at,true);
                if(ground==UrbanTerrainKind.DryFlat)continue;
                if(ground==UrbanTerrainKind.SteepSlope || streets==null)return false;
                bool deck=false;
                var p=new CityPoint(at.x,at.y);
                foreach(var bridge in streets.Bridges)
                    if(bridge.Class!=StreetClass.Rail && bridge.Height(p)>0){deck=true;break;}
                if(!deck)return false;
            }
            return true;
        }

        void SurveyPerimeter(TownFortifications core, out float[] dryLimit, out UrbanTerrainKind[] barrierKind,
            out int seaRays, out int riverRays, out int slopeRays)
        {
            dryLimit = new float[OrganicSamples];
            barrierKind = new UrbanTerrainKind[OrganicSamples];
            seaRays = riverRays = slopeRays = 0;

            for (int i = 0; i < OrganicSamples; i++)
            {
                float th = i * Mathf.PI * 2f / OrganicSamples;
                var dir = Dir(th);
                float r0 = core.RadiusAt(th);
                float lastDry = r0;
                var hit = UrbanTerrainKind.DryFlat;

                // Walk outward along each polar bearing until hitting sea, river, steep cliff, or max survey range.
                for (float r = r0 + 0.45f; r <= PerimeterSurveyMaxRadius; r += 0.45f)
                {
                    var kind = SampleUrbanTerrain(dir * r);
                    if (kind != UrbanTerrainKind.DryFlat)
                    {
                        hit = kind;
                        break;
                    }
                    lastDry = r;
                }

                dryLimit[i] = lastDry;
                barrierKind[i] = hit;
                if (lastDry < 46f)
                {
                    if (hit == UrbanTerrainKind.SeaWater) seaRays++;
                    else if (hit == UrbanTerrainKind.River) riverRays++;
                    else if (hit == UrbanTerrainKind.SteepSlope) slopeRays++;
                }
            }

            int openRays = OrganicSamples - seaRays - riverRays - slopeRays;
            if (seaRays >= 52 && openRays <= 8)
                TerrainArchetype = TownTerrainArchetype.Island;
            else if (seaRays >= 8)
                TerrainArchetype = TownTerrainArchetype.Coastal;
            else if (riverRays >= 8)
                TerrainArchetype = TownTerrainArchetype.Riverfront;
            else if (slopeRays >= 10)
                TerrainArchetype = TownTerrainArchetype.Mountain;
            else
                TerrainArchetype = TownTerrainArchetype.Plains;
        }

        void RebuildOrganicExpansion(bool terrainAware)
        {
            if (Village || ExpansionRings.Length < 2 || ExpansionLots.Length == 0) return;

            string family = Site?.ArchitectureFamily ?? LayoutFamilyOverride;
            UrbanForm = TownArchitecture.UrbanFormOf(family);
            int seed = OrganicSeed();
            bool canSurvey = terrainAware && (TerrainProbeOverride != null || (Site != null && WorkWorld != null && Site.Scale > 0f));

            var core = TownFortifications.ForRing(0);
            float[] dryLimit = null;
            UrbanTerrainKind[] barrierKind = null;
            int seaRays = 0, riverRays = 0, slopeRays = 0;
            if (canSurvey)
                SurveyPerimeter(core, out dryLimit, out barrierKind, out seaRays, out riverRays, out slopeRays);
            else
                TerrainArchetype = TownTerrainArchetype.Plains;

            float blockedFrac = canSurvey ? (seaRays + riverRays + slopeRays) / (float)OrganicSamples : 0f;

            var ring1 = BuildOrganicRing(1, core, 8.2f, seed, canSurvey, dryLimit, barrierKind, blockedFrac);
            var ring2 = BuildOrganicRing(2, ring1, 9.2f, seed * 31 + 7, canSurvey, dryLimit, barrierKind, blockedFrac);
            ExpansionRings[0].Layout = ring1;
            ExpansionRings[1].Layout = ring2;

            middleRingStreets = BuildOrganicRingStreets(1, core, ring1, seed, canSurvey);
            outerRingStreets = BuildOrganicRingStreets(2, ring1, ring2, seed * 13 + 5, canSurvey);
            MorphExpansionLots(core, ring1, ring2, seed);
            BuildReclaimedLotsAndStreets(core, ring1, ring2, seed, canSurvey);
            BuildFarmsteads(ring2, seed * 7 + 3, canSurvey, dryLimit, barrierKind);
            cachedCrowdStreets = null;
            cachedCrowdStreetsRev = -1;
            ExpansionLayoutGeneration++;
            UrbanLayoutRevision++;
        }

        TownFortifications BuildOrganicRing(int ringIndex, TownFortifications innerRing, float minGap, int seed, bool survey,
            float[] dryLimit, UrbanTerrainKind[] barrierKind, float blockedFrac)
        {
            var square = TownFortifications.ForRing(ringIndex);
            var rng = new System.Random(seed ^ (ringIndex * 7919));
            float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);

            // Historical outline character per urban form
            float exponent, noiseAmp, scale;
            switch (UrbanForm)
            {
                case 0: exponent = 8f; noiseAmp = .025f; scale = 1.00f; break;    // planned grid: crisp rounded-rectilinear 坊市
                case 2: exponent = 2.0f; noiseAmp = .045f; scale = 1.11f; break;  // round / radial city
                default: exponent = 2.45f; noiseAmp = .10f; scale = 1.08f; break; // organic medieval burg
            }
            float e = square.HalfEast * scale, nn = square.HalfNorth * scale;
            if (UrbanForm == 2) { float m = (e + nn) * .5f; e = Mathf.Lerp(e, m, .55f); nn = Mathf.Lerp(nn, m, .55f); }
            float p2 = R(0f, 6.283f), p3 = R(0f, 6.283f), p5 = R(0f, 6.283f);
            float a2 = R(.35f, .8f), a3 = R(.6f, 1f), a5 = R(.25f, .55f);

            // Coastal/river/mountain cities constrained on one side naturally expand further into open inland plains.
            float inlandBoost = survey && TerrainArchetype != TownTerrainArchetype.Plains && TerrainArchetype != TownTerrainArchetype.Island
                ? 1f + Mathf.Clamp(blockedFrac * 0.42f, 0.08f, 0.26f)
                : 1f;
            float tightMinGap = ringIndex == 1 ? 1.65f : 1.85f;

            var radii = new float[OrganicSamples];
            var constrained = new bool[OrganicSamples];
            var maxSafeR = new float[OrganicSamples];

            for (int i = 0; i < OrganicSamples; i++)
            {
                float th = i * Mathf.PI * 2f / OrganicSamples;
                float c = Mathf.Abs(Mathf.Cos(th)), s = Mathf.Abs(Mathf.Sin(th));
                float baseR = 1f / Mathf.Pow(Mathf.Pow(c / e, exponent) + Mathf.Pow(s / nn, exponent), 1f / exponent);
                float noise = a2 * .5f * Mathf.Sin(2 * th + p2) + a3 * Mathf.Sin(3 * th + p3) + a5 * .6f * Mathf.Sin(5 * th + p5);
                float target = baseR * (1f + noiseAmp * noise);
                float innerR = innerRing.RadiusAt(th);
                float rMinOpen = innerR + minGap;
                target = Mathf.Max(target, rMinOpen);
                maxSafeR[i] = PerimeterSurveyMaxRadius;

                if (survey && dryLimit != null)
                {
                    float limit = dryLimit[i];
                    var hit = barrierKind[i];
                    float margin = hit == UrbanTerrainKind.SeaWater ? 0.45f
                        : hit == UrbanTerrainKind.River ? 0.55f
                        : hit == UrbanTerrainKind.SteepSlope ? 0.85f : 0f;
                    float shoreLine = limit - margin;
                    maxSafeR[i] = hit != UrbanTerrainKind.DryFlat ? shoreLine : PerimeterSurveyMaxRadius;

                    if (hit != UrbanTerrainKind.DryFlat && shoreLine < target)
                    {
                        // True terrain hugging (沿岸拍墙 / 依水筑堤 / 依山就势):
                        // Follow the exact shoreline / contour instead of pushing into deep water or punching wall holes!
                        constrained[i] = true;
                        if (TerrainArchetype == TownTerrainArchetype.Island && ringIndex == 1 && shoreLine > innerR + tightMinGap + 2.4f)
                        {
                            // On larger islands, leave a crisp outer seawall belt for Era 3 while Era 2 hugs inner harbor terraces.
                            float innerIslandTarget = Mathf.Lerp(innerR + tightMinGap, shoreLine - 2.2f, 0.72f);
                            target = Mathf.Clamp(innerIslandTarget, innerR + tightMinGap, shoreLine - 1.85f);
                        }
                        else
                        {
                            target = Mathf.Clamp(shoreLine, innerR + tightMinGap, target);
                        }
                    }
                    else
                    {
                        // Open dry inland bearing: allow asymmetric expansion + gentle organic spill!
                        float openTarget = target * inlandBoost;
                        if (UrbanForm != 0 && hit == UrbanTerrainKind.DryFlat) openTarget *= 1.04f;
                        if (hit != UrbanTerrainKind.DryFlat)
                            openTarget = Mathf.Min(openTarget, shoreLine);
                        target = Mathf.Max(rMinOpen, openTarget);
                    }
                }
                radii[i] = target;
            }

            // Smooth into a flowing curtain line (fewer passes on constrained coastlines so coves & headlands stay sharp!)
            int smoothPasses = survey && TerrainArchetype != TownTerrainArchetype.Plains ? 2 : 3;
            for (int pass = 0; pass < smoothPasses; pass++)
            {
                var sm = new float[OrganicSamples];
                for (int i = 0; i < OrganicSamples; i++)
                {
                    float wSelf = constrained[i] ? 3.0f : 2.0f;
                    float prev = radii[(i + OrganicSamples - 1) % OrganicSamples];
                    float next = radii[(i + 1) % OrganicSamples];
                    float v = (prev + wSelf * radii[i] + next) / (wSelf + 2f);
                    // Never allow smoothing to push a coastal seawall out into deep open water!
                    if (constrained[i] && maxSafeR[i] > innerRing.RadiusAt(i * Mathf.PI * 2f / OrganicSamples) + tightMinGap)
                        v = Mathf.Min(v, maxSafeR[i] + 0.15f);
                    sm[i] = v;
                }
                radii = sm;
            }

            for (int i = 0; i < OrganicSamples; i++)
            {
                float th = i * Mathf.PI * 2f / OrganicSamples;
                float floorGap = constrained[i] ? tightMinGap : minGap;
                radii[i] = Mathf.Max(radii[i], innerRing.RadiusAt(th) + floorGap);
            }
            return TownFortifications.FromRadii(radii, ringIndex);
        }

        static Vector2 Dir(float th) => new Vector2(Mathf.Cos(th), Mathf.Sin(th));

        // Map a canonical square-plan point into the organic belt between two (possibly organic) rings.
        static Vector2 MorphPoint(Vector2 plan, TownFortifications innerSq, TownFortifications outerSq,
            TownFortifications innerOrg, TownFortifications outerOrg, out float th, out float f)
        {
            th = Mathf.Atan2(plan.y, plan.x);
            float rinS = innerSq.RadiusAt(th), routS = outerSq.RadiusAt(th);
            f = Mathf.Clamp((plan.magnitude - rinS) / Mathf.Max(.5f, routS - rinS), .04f, .96f);
            float rinO = innerOrg.RadiusAt(th), routO = outerOrg.RadiusAt(th);
            return Dir(th) * Mathf.Lerp(rinO, routO, f);
        }

        static Vector2 BeltPoint(float th, float f, TownFortifications inner, TownFortifications outer) =>
            Dir(th) * Mathf.Lerp(inner.RadiusAt(th), outer.RadiusAt(th), f);

        internal static float HistoricLotRadius(TownBuildingKind kind) => kind switch
        {
            TownBuildingKind.Hall => 1.75f,
            TownBuildingKind.Market => 1.50f,
            TownBuildingKind.Granary => 1.45f,
            TownBuildingKind.Watchtower => 1.15f,
            _ => 1.25f
        };

        internal static bool PointClipsStreetArray(Vector2 pos, float lotRad, TownStreet[] list, float margin = 0.25f)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Length; i++)
            {
                var pts = list[i].Points;
                if (pts == null || pts.Length < 2) continue;
                float lim = lotRad + list[i].HalfWidth + margin;
                float limSq = lim * lim;
                for (int k = 1; k < pts.Length; k++)
                {
                    Vector2 a = pts[k - 1], b = pts[k], ab = b - a;
                    float lenSq = ab.sqrMagnitude;
                    float t = lenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pos - a, ab) / lenSq) : 0f;
                    if ((pos - (a + ab * t)).sqrMagnitude < limSq) return true;
                }
            }
            return false;
        }

        internal bool PointClipsInnerHistoricStreets(Vector2 pos, float lotRad, int ringOrEra, float margin = 0.25f)
        {
            if (PointClipsStreetArray(pos, lotRad, Streets, margin)) return true;
            if (ringOrEra <= 1 && PointClipsStreetArray(pos, lotRad, middleRingStreets, margin)) return true;
            if (ringOrEra >= 2 && PointClipsStreetArray(pos, lotRad, outerRingStreets, margin)) return true;
            if (ringOrEra == 1 && PointClipsStreetArray(pos, lotRad, reclaimedInnerStreets, margin)) return true;
            if (ringOrEra == 2 && PointClipsStreetArray(pos, lotRad, reclaimedMiddleStreets, margin)) return true;
            return false;
        }

        /// <summary>
        /// Programmatic inner-city historic clipping audit: counts any visible Era 2/3 ExpansionLot or ReclaimedLot
        /// overlapping an active inner historic street!
        /// </summary>
        internal int CountInnerHistoricLotOverlaps()
        {
            if (Village || IsModernMetropolis) return 0;
            int hits = 0;
            for (int i = 0; i < ExpansionLots.Length; i++)
            {
                var el = ExpansionLots[i];
                if (!el.Dry || el.Ring > UrbanExpansionTier || el.Done <= 0f) continue;
                float rad = HistoricLotRadius(el.Kind);
                var ringStreets = el.Ring == 1 ? middleRingStreets : outerRingStreets;
                if (PointClipsStreetArray(el.Position, rad, ringStreets, 0.0f)) hits++;
            }
            for (int i = 0; i < ReclaimedLots.Length; i++)
            {
                var rl = ReclaimedLots[i];
                if (!rl.Dry || rl.Done <= 0f || !(rl.WallEra == 1 ? InnerWallCleared : MiddleWallDemolished)) continue;
                float rad = HistoricLotRadius(rl.Kind);
                if (PointClipsStreetArray(rl.Position, rad, Streets, 0.0f)
                    || PointClipsStreetArray(rl.Position, rad, rl.WallEra == 1 ? reclaimedInnerStreets : reclaimedMiddleStreets, 0.0f)
                    || PointClipsStreetArray(rl.Position, rad, rl.WallEra == 1 ? middleRingStreets : outerRingStreets, 0.0f))
                    hits++;
            }
            return hits;
        }

        void MorphExpansionLots(TownFortifications core, TownFortifications ring1, TownFortifications ring2, int seed)
        {
            var sq1 = TownFortifications.ForRing(1);
            var sq2 = TownFortifications.ForRing(2);
            var rng = new System.Random(seed ^ 0x5bd1e995);
            float jitterYaw = UrbanForm == 0 ? 2.5f : UrbanForm == 2 ? 5f : 9f;
            float jitterSlide = UrbanForm == 0 ? .15f : UrbanForm == 2 ? .35f : .65f;

            var placed = new List<(Vector2 Pos, float Rad, int Ring)>(ExpansionLots.Length);
            foreach (var lot in ExpansionLots)
            {
                var innerSq = lot.Ring == 1 ? core : sq1;
                var outerSq = lot.Ring == 1 ? sq1 : sq2;
                var innerOrg = lot.Ring == 1 ? core : ring1;
                var outerOrg = lot.Ring == 1 ? ring1 : ring2;
                var ringStreets = lot.Ring == 1 ? middleRingStreets : outerRingStreets;
                float lotRad = HistoricLotRadius(lot.Kind);

                var pos = MorphPoint(lot.PlanPosition, innerSq, outerSq, innerOrg, outerOrg, out float th, out float f);

                // Frontage rotation: compare the belt's local tangent with the square plan's tangent at the same spot.
                const float eps = .02f;
                var sqA = BeltPoint(th - eps, f, innerSq, outerSq); var sqB = BeltPoint(th + eps, f, innerSq, outerSq);
                var orA = BeltPoint(th - eps, f, innerOrg, outerOrg); var orB = BeltPoint(th + eps, f, innerOrg, outerOrg);
                float delta = Vector2.SignedAngle(sqB - sqA, orB - orA); // CCW degrees
                float yaw = lot.PlanYawDeg - delta + ((float)rng.NextDouble() * 2f - 1f) * jitterYaw;

                // Slide along the frontage a little so blocks do not read as a perfect ring
                var along = (orB - orA).normalized;
                pos += along * (((float)rng.NextDouble() * 2f - 1f) * jitterSlide);

                // Validate zero clipping against inner wall + moat, outer wall, ring/radial streets & already-placed lots!
                bool LotFits(Vector2 cand)
                {
                    float cTh = Mathf.Atan2(cand.y, cand.x);
                    float r = cand.magnitude;
                    float rIn = innerOrg.RadiusAt(cTh);
                    float rOut = outerOrg.RadiusAt(cTh);
                    float belt = rOut - rIn;
                    // Clear standing inner wall's water moat (~3.3m when belt is spacious) AND outer wall face (~1.95m)
                    float inPad = belt >= 7.2f ? 3.35f : Mathf.Max(1.45f, belt * 0.25f);
                    float outPad = belt >= 7.2f ? 1.95f : Mathf.Max(1.30f, belt * 0.22f);
                    if (r < rIn + inPad || r > rOut - outPad) return false;
                    if (PointClipsStreetArray(cand, lotRad, ringStreets, 0.22f)) return false;
                    for (int p = 0; p < placed.Count; p++)
                    {
                        if (placed[p].Ring != lot.Ring) continue;
                        float minD = lotRad + placed[p].Rad + 0.40f;
                        if ((cand - placed[p].Pos).sqrMagnitude < minD * minD) return false;
                    }
                    return true;
                }

                if (!LotFits(pos))
                {
                    // Snap smoothly onto the clear outer lane of the belt (between ring street fb~0.42 and outer wall!)
                    float[] tryFs = { 0.74f, 0.69f, 0.79f, 0.64f, 0.83f };
                    float[] trySlides = { 0f, 1.5f, -1.5f, 3.0f, -3.0f, 4.5f, -4.5f };
                    bool found = false;
                    for (int fi = 0; fi < tryFs.Length && !found; fi++)
                    for (int si = 0; si < trySlides.Length && !found; si++)
                    {
                        var basePt = BeltPoint(th, tryFs[fi], innerOrg, outerOrg);
                        var cand = basePt + along * trySlides[si];
                        if (LotFits(cand)) { pos = cand; found = true; }
                    }
                }

                lot.Position = pos;
                lot.YawDeg = yaw;
                placed.Add((pos, lotRad, lot.Ring));

                // Skyline: denser, taller frontages close to the radial avenues & markets, rising with the era
                float axis = Mathf.Min(Mathf.Abs(Mathf.Sin(th)), Mathf.Abs(Mathf.Cos(th))); // 0 on a cardinal avenue
                float nearAvenue = 1f - Mathf.Clamp01(axis / .35f);
                float civic = lot.Kind == TownBuildingKind.Market || lot.Kind == TownBuildingKind.Hall ? .18f
                    : lot.Kind == TownBuildingKind.Watchtower ? .10f : 0f;
                float eraBoost = lot.Ring == 2 ? .22f : .10f;
                lot.Storeys = 1f + eraBoost * nearAvenue + civic + (float)rng.NextDouble() * .06f;
            }
        }

        TownStreet[] BuildOrganicRingStreets(int ringIndex, TownFortifications inner, TownFortifications outer, int seed, bool survey)
        {
            var rng = new System.Random(seed);
            var list = new List<TownStreet>(12);
            float halfWidth = ringIndex == 1 ? .76f : .84f;
            float bend = UrbanForm == 0 ? .25f : UrbanForm == 2 ? .6f : 1.4f;

            // 4 radial avenues: older gate -> newer gate (bending gently), Era 3 continuing out as suburban roads on dry land only!
            int[] order = { 0, 2, 1, 3 }; // S, N, E, W (matches the legacy street order)
            foreach (int side in order)
            {
                var a = inner.Sections[TownFortifications.GateSection(side)].Center;
                var b = outer.Sections[TownFortifications.GateSection(side)].Center;
                var d = b - a;
                float dist = d.magnitude;
                if (dist < 0.8f) continue;
                var n = new Vector2(-d.y, d.x) / dist;
                float localBend = Mathf.Min(bend, dist * 0.14f);
                var mid = (a + b) * .5f + n * (((float)rng.NextDouble() * 2f - 1f) * localBend);
                if (ringIndex == 2)
                {
                    var outward = d / dist;
                    var sub = b + outward * 6.5f + n * (((float)rng.NextDouble() * 2f - 1f) * localBend * 1.4f);
                    // Never extend a dirt suburban road out into ocean/river past a coastal sea-gate!
                    bool drySuburb = !survey || (SampleUrbanTerrain(b + outward * 2.2f) == UrbanTerrainKind.DryFlat
                                              && SampleUrbanTerrain(sub) == UrbanTerrainKind.DryFlat);
                    if (drySuburb) list.Add(new TownStreet(TownDistrict.MainStreet, halfWidth, a, mid, b, sub));
                    else list.Add(new TownStreet(TownDistrict.MainStreet, halfWidth, a, mid, b));
                }
                else list.Add(new TownStreet(TownDistrict.MainStreet, halfWidth, a, mid, b));
            }

            // Ring boulevard tracing the middle of the curved belt (fb=0.43/0.41 cleanly clears the inner wall's water moat!).
            float fb = ringIndex == 1 ? .43f : .41f;
            float bw = ringIndex == 1 ? .66f : .72f;
            (float from, float to, TownDistrict use)[] quarters =
            {
                (225f, 315f, TownDistrict.Trade),
                (45f, 135f, TownDistrict.Housing),
                (-45f, 45f, TownDistrict.Production),
                (135f, 225f, ringIndex == 1 ? TownDistrict.Civic : TownDistrict.Housing)
            };
            foreach (var q in quarters)
            {
                const int steps = 8;
                var run = new List<Vector2>(steps + 1);
                for (int k = 0; k <= steps; k++)
                {
                    float th = Mathf.Lerp(q.from, q.to, k / (float)steps) * Mathf.Deg2Rad;
                    float belt = outer.RadiusAt(th) - inner.RadiusAt(th);
                    var pt = BeltPoint(th, fb, inner, outer);
                    bool ok = belt >= 3.2f && (!survey || SampleUrbanTerrain(pt) == UrbanTerrainKind.DryFlat);
                    if (ok) run.Add(pt);
                    else
                    {
                        if (run.Count >= 2) list.Add(new TownStreet(q.use, bw, run.ToArray()));
                        run.Clear();
                    }
                }
                if (run.Count >= 2) list.Add(new TownStreet(q.use, bw, run.ToArray()));
            }
            return list.ToArray();
        }
    }
}
