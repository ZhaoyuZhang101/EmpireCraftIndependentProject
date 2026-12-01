using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Terrain-adaptive organic urban growth (因地制宜):
    ///   - Era 2 / Era 3 wall rings are re-shaped per city from its culture's historical urban form
    ///     (planned grid / organic medieval burg / radial round city), seeded noise and the real terrain:
    ///     each polar sample retreats from water, river banks and steep grades toward the older ring.
    ///   - The 64 zoned parcels keep their authored order (growth waves) but are radially morphed from the
    ///     canonical square plan into the organic belt between rings, turned to follow the curved frontage.
    ///   - Radial avenues bend gently between gates; ring boulevards trace the curved belts; Era 3 avenues
    ///     continue past the outer gates as suburban roads so sprawl reads as natural outward growth.
    ///   - Parcels near avenues & markets in later eras gain storeys, forming a Cities: Skylines-like skyline.
    /// </summary>
    internal sealed partial class TownSettlement
    {
        internal int ExpansionLayoutGeneration { get; private set; }
        internal int UrbanForm { get; private set; }
        int SettlementSeed;
        // Offline previews/regressions without a TownSite can still pick a culture's urban form.
        internal string LayoutFamilyOverride;

        internal void RebuildOrganicLayoutPreview() => RebuildOrganicExpansion(terrainAware: false);
        internal TownStreet[] MiddleRingStreetsPreview => middleRingStreets;
        internal TownStreet[] OuterRingStreetsPreview => outerRingStreets;

        const int OrganicSamples = 64;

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

        void RebuildOrganicExpansion(bool terrainAware)
        {
            if (Village || ExpansionRings.Length < 2 || ExpansionLots.Length == 0) return;

            string family = Site?.ArchitectureFamily ?? LayoutFamilyOverride;
            UrbanForm = TownArchitecture.UrbanFormOf(family);
            int seed = OrganicSeed();
            bool canSurvey = terrainAware && Site != null && WorkWorld != null && Site.Scale > 0f;

            var core = TownFortifications.ForRing(0);
            var ring1 = BuildOrganicRing(1, core, 8.2f, seed, canSurvey);
            var ring2 = BuildOrganicRing(2, ring1, 9.2f, seed * 31 + 7, canSurvey);
            ExpansionRings[0].Layout = ring1;
            ExpansionRings[1].Layout = ring2;

            MorphExpansionLots(core, ring1, ring2, seed);
            middleRingStreets = BuildOrganicRingStreets(1, core, ring1, seed);
            outerRingStreets = BuildOrganicRingStreets(2, ring1, ring2, seed * 13 + 5);
            cachedCrowdStreets = null;
            cachedCrowdStreetsRev = -1;
            ExpansionLayoutGeneration++;
            UrbanLayoutRevision++;
        }

        TownFortifications BuildOrganicRing(int ringIndex, TownFortifications innerRing, float minGap, int seed, bool survey)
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

            var radii = new float[OrganicSamples];
            for (int i = 0; i < OrganicSamples; i++)
            {
                float th = i * Mathf.PI * 2f / OrganicSamples;
                float c = Mathf.Abs(Mathf.Cos(th)), s = Mathf.Abs(Mathf.Sin(th));
                float baseR = 1f / Mathf.Pow(Mathf.Pow(c / e, exponent) + Mathf.Pow(s / nn, exponent), 1f / exponent);
                float noise = a2 * .5f * Mathf.Sin(2 * th + p2) + a3 * Mathf.Sin(3 * th + p3) + a5 * .6f * Mathf.Sin(5 * th + p5);
                float target = baseR * (1f + noiseAmp * noise);
                float rMin = innerRing.RadiusAt(th) + minGap;
                target = Mathf.Max(target, rMin);

                if (survey)
                {
                    // Natural growth: retreat inward from water / steep ground; where the land is open and
                    // flat let organic & round cities spill a little further out along that bearing.
                    var dir = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
                    var tan = new Vector2(-dir.y, dir.x);
                    bool Buildable(float r)
                    {
                        var pt = dir * r;
                        return IsDryExpansionPoint(pt) && DryWorkSegment(pt - tan * 1.6f, pt + tan * 1.6f)
                            && DryWorkSegment(pt - dir * 1.2f, pt + dir * 1.2f);
                    }
                    float chosen = rMin;
                    for (float r = target; r >= rMin - 1e-3f; r -= .6f)
                        if (Buildable(r)) { chosen = r; break; }
                    if (chosen >= target - 1e-3f && UrbanForm != 0)
                    {
                        float spill = target * 1.10f;
                        if (Buildable(spill) && Buildable(target * 1.05f)) chosen = Mathf.Lerp(target, spill, .6f);
                    }
                    target = chosen;
                }
                radii[i] = target;
            }

            // Smooth into a flowing curtain line, then re-impose the minimum belt width
            for (int pass = 0; pass < 3; pass++)
            {
                var sm = new float[OrganicSamples];
                for (int i = 0; i < OrganicSamples; i++)
                    sm[i] = (radii[(i + OrganicSamples - 1) % OrganicSamples] + 2f * radii[i] + radii[(i + 1) % OrganicSamples]) * .25f;
                radii = sm;
            }
            for (int i = 0; i < OrganicSamples; i++)
            {
                float th = i * Mathf.PI * 2f / OrganicSamples;
                radii[i] = Mathf.Max(radii[i], innerRing.RadiusAt(th) + minGap);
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

        void MorphExpansionLots(TownFortifications core, TownFortifications ring1, TownFortifications ring2, int seed)
        {
            var sq1 = TownFortifications.ForRing(1);
            var sq2 = TownFortifications.ForRing(2);
            var rng = new System.Random(seed ^ 0x5bd1e995);
            float jitterYaw = UrbanForm == 0 ? 2.5f : UrbanForm == 2 ? 5f : 9f;
            float jitterSlide = UrbanForm == 0 ? .15f : UrbanForm == 2 ? .35f : .65f;

            foreach (var lot in ExpansionLots)
            {
                var innerSq = lot.Ring == 1 ? core : sq1;
                var outerSq = lot.Ring == 1 ? sq1 : sq2;
                var innerOrg = lot.Ring == 1 ? core : ring1;
                var outerOrg = lot.Ring == 1 ? ring1 : ring2;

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

                lot.Position = pos;
                lot.YawDeg = yaw;

                // Skyline: denser, taller frontages close to the radial avenues & markets, rising with the era
                float axis = Mathf.Min(Mathf.Abs(Mathf.Sin(th)), Mathf.Abs(Mathf.Cos(th))); // 0 on a cardinal avenue
                float nearAvenue = 1f - Mathf.Clamp01(axis / .35f);
                float civic = lot.Kind == TownBuildingKind.Market || lot.Kind == TownBuildingKind.Hall ? .18f
                    : lot.Kind == TownBuildingKind.Watchtower ? .10f : 0f;
                float eraBoost = lot.Ring == 2 ? .22f : .10f;
                lot.Storeys = 1f + eraBoost * nearAvenue + civic + (float)rng.NextDouble() * .06f;
            }
        }

        TownStreet[] BuildOrganicRingStreets(int ringIndex, TownFortifications inner, TownFortifications outer, int seed)
        {
            var rng = new System.Random(seed);
            var list = new List<TownStreet>(12);
            float halfWidth = ringIndex == 1 ? .76f : .84f;
            float bend = UrbanForm == 0 ? .25f : UrbanForm == 2 ? .6f : 1.4f;

            // 4 radial avenues: older gate -> newer gate (bending gently), Era 3 continuing out as suburban roads
            int[] order = { 0, 2, 1, 3 }; // S, N, E, W (matches the legacy street order)
            foreach (int side in order)
            {
                var a = inner.Sections[TownFortifications.GateSection(side)].Center;
                var b = outer.Sections[TownFortifications.GateSection(side)].Center;
                var mid = (a + b) * .5f;
                var d = (b - a);
                var n = new Vector2(-d.y, d.x).normalized;
                mid += n * (((float)rng.NextDouble() * 2f - 1f) * bend);
                if (ringIndex == 2)
                {
                    var outward = d.normalized;
                    var sub = b + outward * 6.5f + n * (((float)rng.NextDouble() * 2f - 1f) * bend * 1.5f);
                    list.Add(new TownStreet(TownDistrict.MainStreet, halfWidth, a, mid, b, sub));
                }
                else list.Add(new TownStreet(TownDistrict.MainStreet, halfWidth, a, mid, b));
            }

            // Ring boulevard tracing the curved belt, split into S, N, E, W quarters
            float fb = ringIndex == 1 ? .25f : .24f;
            float bw = ringIndex == 1 ? .70f : .78f;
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
                var pts = new Vector2[steps + 1];
                for (int k = 0; k <= steps; k++)
                {
                    float th = Mathf.Lerp(q.from, q.to, k / (float)steps) * Mathf.Deg2Rad;
                    pts[k] = BeltPoint(th, fb, inner, outer);
                }
                list.Add(new TownStreet(q.use, bw, pts));
            }
            return list.ToArray();
        }
    }
}
