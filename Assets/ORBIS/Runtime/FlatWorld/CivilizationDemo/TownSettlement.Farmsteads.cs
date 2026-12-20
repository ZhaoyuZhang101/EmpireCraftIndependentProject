using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum FarmCrop { Wheat, RicePaddy, Vegetables, Orchard }

    /// <summary>
    /// Suburban farmsteads (城郊农庄): once a city starts sprawling past its old walls, families settle the
    /// open, dry and gentle land just outside the outermost wall line. Each farmstead has a farmhouse,
    /// a fenced field (wheat, rice paddy, vegetable rows or an orchard — biased by the culture's urban form),
    /// and a spur lane linking into the dry-land ring lane circling the city.
    /// When coastlines, rivers or mountains block part of the perimeter, farmsteads naturally cluster in
    /// 2 radial tiers across the open fertile inland / riverbank sectors — never touching water or cliffs.
    /// </summary>
    internal sealed partial class TownSettlement
    {
        internal sealed class Farmstead
        {
            public int Index;
            public Vector2 House;       // farmhouse position (lane side)
            public Vector2 Field;       // field centre (further out)
            public float YawDeg;        // field/house orientation: +Z faces away from the city
            public float FieldWidth, FieldDepth;
            public FarmCrop Crop;
            public int HouseVariant;
            public float Phase;         // crop calendar offset
            public float UnlockGrowth;  // urban growth work at which the farm is founded
            public bool Dry = true;
            public Vector2 LaneJoin;    // where the spur meets the ring lane
            public Vector2[] SpurPoints;
        }

        internal Farmstead[] Farmsteads { get; private set; } = Array.Empty<Farmstead>();
        internal TownStreet[] FarmRingLanes { get; private set; } = Array.Empty<TownStreet>();

        const int MaxFarmsteads = 20;
        const float FarmBuildWork = 135f;
        float[] pioneerFarmWork;

        internal float FarmsteadProgress(Farmstead farm)
        {
            if (!CanExpandUrbanRings || UrbanExpansionTier <= 0 || !farm.Dry) return 0f;
            if (PioneerFounded) return pioneerFarmWork == null ? 0f : pioneerFarmWork[farm.Index] / FarmBuildWork;
            return Mathf.Clamp01((UrbanGrowthWork - farm.UnlockGrowth) / FarmBuildWork);
        }

        bool HasPendingPioneerFarm
        {
            get
            {
                if(!PioneerFounded || UrbanExpansionTier<=0)return false;
                foreach(var farm in Farmsteads)
                    if(farm.Dry && FarmsteadProgress(farm)<1)return true;
                return false;
            }
        }

        void AdvancePioneerFarmsteads(float work,int crews)
        {
            if(crews<=0 || work<=0)return;
            // A big calendar jump can unlock the entire belt at once.
            // Honour earlier paid sites, then issue one new kit per free crew.
            foreach(var farm in Farmsteads)
                if(farm.Dry && pioneerFarmWork?[farm.Index] is >0 and <FarmBuildWork)crews--;
            foreach (var farm in Farmsteads)
            {
                if (!farm.Dry || UrbanGrowthWork <= farm.UnlockGrowth) continue;
                int i = farm.Index;
                float done = pioneerFarmWork?[i] ?? 0f;
                if (done >= FarmBuildWork) continue;
                if (done == 0f)
                {
                    if(crews<=0 || !SpendLocalTimber(TownBuildingKind.Cottage))continue;
                    crews--;
                }
                pioneerFarmWork ??= new float[MaxFarmsteads];
                pioneerFarmWork[i] = Mathf.Min(FarmBuildWork, done + work);
            }
        }

        internal int ActiveFarmsteadCount
        {
            get
            {
                int n = 0;
                foreach (var f in Farmsteads) if (FarmsteadProgress(f) > 0f) n++;
                return n;
            }
        }

        void BuildFarmsteads(TownFortifications outerRing, int seed, bool survey,
            float[] dryLimit = null, UrbanTerrainKind[] barrierKind = null)
        {
            var rng = new System.Random(seed ^ 0x2f6a1c3);
            float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);

            // Culture-biased crop mix: planned grid (East Asia) favours paddies; round cities orchards; burgs wheat & gardens.
            FarmCrop PickCrop()
            {
                double roll = rng.NextDouble();
                switch (UrbanForm)
                {
                    case 0: return roll < .45 ? FarmCrop.RicePaddy : roll < .78 ? FarmCrop.Wheat : roll < .93 ? FarmCrop.Vegetables : FarmCrop.Orchard;
                    case 2: return roll < .38 ? FarmCrop.Wheat : roll < .72 ? FarmCrop.Orchard : FarmCrop.Vegetables;
                    default: return roll < .52 ? FarmCrop.Wheat : roll < .82 ? FarmCrop.Vegetables : FarmCrop.Orchard;
                }
            }

            const float laneOffset = 3.6f;
            var farms = new List<Farmstead>(MaxFarmsteads);
            float start = R(0f, Mathf.PI * 2f);

            bool OverlapsExisting(Vector2 field, float radius)
            {
                for (int i = 0; i < farms.Count; i++)
                {
                    float minDist = radius + Mathf.Max(farms[i].FieldWidth, farms[i].FieldDepth) * .52f + 1.2f;
                    if ((farms[i].Field - field).sqrMagnitude < minDist * minDist) return true;
                }
                return false;
            }

            bool CheckFarmGround(Farmstead f, Vector2 dir, Vector2 tan)
            {
                if (!survey) return true;
                var dW = tan * (f.FieldWidth * .5f);
                var dD = dir * (f.FieldDepth * .5f);
                return SampleUrbanTerrain(f.Field) == UrbanTerrainKind.DryFlat
                    && SampleUrbanTerrain(f.House) == UrbanTerrainKind.DryFlat
                    && IsUrbanDrySegment(f.Field - dW - dD, f.Field + dW - dD)
                    && IsUrbanDrySegment(f.Field - dW + dD, f.Field + dW + dD)
                    && IsUrbanDrySegment(f.Field - dW - dD, f.Field - dW + dD)
                    && IsUrbanDrySegment(f.Field + dW - dD, f.Field + dW + dD)
                    && IsUrbanDrySegment(f.LaneJoin, f.House);
            }

            // Tier 0 = inner suburban farm belt right outside outer wall;
            // Tier 1 = outer hinterland farm belt behind dry inland sectors when sea/rivers/mountains block other sides!
            for (int tier = 0; tier < 2 && farms.Count < MaxFarmsteads; tier++)
            {
                if (tier == 1 && (!survey || farms.Count >= 14)) break;
                int slots = tier == 0 ? MaxFarmsteads + 8 : MaxFarmsteads + 10;
                float tierAngleShift = tier == 1 ? Mathf.PI / slots : 0f;

                for (int k = 0; k < slots && farms.Count < MaxFarmsteads; k++)
                {
                    float th = start + tierAngleShift + k * Mathf.PI * 2f / slots + R(-.05f, .05f);
                    // Keep the 4 cardinal suburban avenues & gate approaches clear of fields
                    float axis = Mathf.Min(Mathf.Abs(Mathf.Sin(th)), Mathf.Abs(Mathf.Cos(th)));
                    if (axis < .16f) continue;

                    float wall = outerRing.RadiusAt(th);
                    var dir = Dir(th);
                    var tan = new Vector2(-dir.y, dir.x);
                    float fw = R(6.2f, 8.8f), fd = R(4.8f, 6.8f);
                    float radialExtra = tier == 0 ? 0f : 12.2f + R(0f, 2.0f);
                    float houseR = wall + laneOffset + 2.6f + radialExtra;
                    float fieldR = houseR + 1.9f + fd * .5f + R(0f, 1.8f);
                    float slide = R(-1.0f, 1.0f);

                    var f = new Farmstead
                    {
                        Index = farms.Count,
                        FieldWidth = fw,
                        FieldDepth = fd,
                        Crop = PickCrop(),
                        HouseVariant = TownArchitecture.HouseVariant(seed + 4049 + tier * 503, k),
                        Phase = R(0f, 1f),
                        LaneJoin = dir * (wall + laneOffset),
                        House = dir * houseR + tan * (slide + (rng.NextDouble() < .5 ? -1f : 1f) * (fw * .5f - 1.1f)),
                        Field = dir * fieldR + tan * slide,
                        YawDeg = -Mathf.Atan2(tan.y, tan.x) * Mathf.Rad2Deg
                    };

                    if (OverlapsExisting(f.Field, Mathf.Max(fw, fd) * .52f)) continue;

                    if (survey)
                    {
                        bool ok = CheckFarmGround(f, dir, tan);
                        if (!ok && tier == 0)
                        {
                            // Try pulling the farm closer to the wall line before skipping
                            f.House -= dir * 2.4f;
                            f.Field -= dir * 2.4f;
                            ok = !OverlapsExisting(f.Field, Mathf.Max(fw, fd) * .52f) && CheckFarmGround(f, dir, tan);
                        }
                        f.Dry = ok;
                        if (!ok) continue;
                    }

                    f.SpurPoints = tier == 0
                        ? new[] { f.LaneJoin, f.House }
                        : new[] { f.LaneJoin, Vector2.Lerp(f.LaneJoin, f.House, 0.52f) + tan * R(-1.1f, 1.1f), f.House };
                    farms.Add(f);
                }
            }

            // Founding order: farms nearest the main avenues first, spreading outward as the metropolis grows.
            farms.Sort((a, b) =>
            {
                float da = a.Field.sqrMagnitude, db = b.Field.sqrMagnitude;
                float ax = Mathf.Min(Mathf.Abs(a.Field.x), Mathf.Abs(a.Field.y)) + da * 0.002f;
                float bx = Mathf.Min(Mathf.Abs(b.Field.x), Mathf.Abs(b.Field.y)) + db * 0.002f;
                return ax.CompareTo(bx);
            });
            for (int i = 0; i < farms.Count; i++)
            {
                farms[i].Index = i;
                // First ~5 homesteads sprout during Era 2 middle-city expansion; the full ring blooms across Era 3!
                float span = OuterRingTriggerWork + 760f - MiddleRingTriggerWork;
                farms[i].UnlockGrowth = MiddleRingTriggerWork + 55f + i * (span / Math.Max(1, farms.Count));
            }
            Farmsteads = farms.ToArray();

            // Dry-land ring lane segments circling outside the outer wall (cleanly broken at sea/river/cliffs!).
            var ringLanes = new List<TownStreet>(8);
            for (int q = 0; q < 4; q++)
            {
                float from = (q * 90f + 8f) * Mathf.Deg2Rad, to = (q * 90f + 82f) * Mathf.Deg2Rad;
                const int steps = 10;
                var run = new List<Vector2>(steps + 1);
                for (int s = 0; s <= steps; s++)
                {
                    float th = Mathf.Lerp(from, to, s / (float)steps);
                    var pt = Dir(th) * (outerRing.RadiusAt(th) + laneOffset);
                    bool dryPt = !survey || SampleUrbanTerrain(pt) == UrbanTerrainKind.DryFlat;
                    if (dryPt) run.Add(pt);
                    else
                    {
                        if (run.Count >= 2) ringLanes.Add(new TownStreet(TownDistrict.Farming, .42f, run.ToArray()));
                        run.Clear();
                    }
                }
                if (run.Count >= 2) ringLanes.Add(new TownStreet(TownDistrict.Farming, .42f, run.ToArray()));
            }
            FarmRingLanes = ringLanes.ToArray();
        }
    }
}
