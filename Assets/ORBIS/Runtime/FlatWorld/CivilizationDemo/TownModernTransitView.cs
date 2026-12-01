using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Modern-metropolis urban expansion & transit layer (现代都市新区 · 宽幅主干道 · 轻轨 · 外环高速 · 真实比例车流):
    ///   - Expands far beyond the historic ancient walls (~2.7x radius, ~6–8x built-up area, like Xi'an/Beijing modern
    ///     metropolises wrapping their Ming city walls as an inner heritage core):
    ///       * Ring A (CBD二环大道, 7.6m wide) hugging outside the ancient outer wall
    ///       * Ring B (新城三环大道, 7.2m wide) across the sprawling outer districts
    ///       * Ring C (六车道城市外环高速, 10.8m wide) with neighbour- & coastline-aware geometry
    ///       * 4 wide cardinal boulevards (9.2m wide) with dedicated 2.5m green-bed light-rail medians
    ///       * 4 diagonal boulevards (6.8m wide) & secondary block streets (5.2m wide)
    ///   - Populates 140–200+ large-scale CBD skyscrapers, malls, high-rise residential compounds & tech parks with
    ///     regional/detailed LOD, night illuminated windows and shadows, strictly clear of roads, water & neighbours.
    ///   - Drives human-proportioned vehicles (2.6m sedans/taxis, 5.2m buses, 12.8m 2-car light-rail trams) cleanly in lanes.
    /// </summary>
    internal sealed class TownModernTransitView : IDisposable
    {
        sealed class Lane
        {
            public Vector2[] Points;
            public float[] Cum;
            public float Length;
            public float HalfWidth;
            public bool Loop;
            public bool HasRail;
            public bool CheckDry;
            public bool MultiLane;
        }

        sealed class Vehicle
        {
            public Transform Root;
            public int Lane;
            public float Dist, Dir, Speed, Side;
            public bool Express;
        }

        sealed class Tram
        {
            public Transform[] Cars;
            public int Lane;
            public float Dist, Dir, Speed, Pause;
        }

        sealed class SprawlLot
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector3 Radial;
            public Quaternion Yaw;
            public TownBuildingKind Kind;
            public int Variant;
            public float Scale;
            public GameObject Compact, Detailed, Glow;
            public TownBuildingShadows.Caster Shadow;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        readonly struct RoadSeg
        {
            public readonly Vector2 A, B;
            public readonly float HalfWidth;
            public RoadSeg(Vector2 a, Vector2 b, float hw) { A = a; B = b; HalfWidth = hw; }
        }

        // Realistic proportions relative to 1.70m HanTownVillager pedestrians:
        // Sedan/Taxi: 2.30m x 1.04m x 1.00m | Bus: 4.72m x 1.15m x 1.80m | 2-car Tram: 12.1m x 1.40m x 2.03m
        const float CarScale = 2.25f, BusScale = 2.05f, TramScale = 2.25f;
        const int RingSamples = 84;
        readonly float[] cachedRingC = new float[RingSamples];
        readonly bool[] cachedRingCDry = new bool[RingSamples];

        readonly Transform parent;
        readonly TownSettlement town;
        readonly TownSite site;
        readonly WorldData world;
        readonly float angle, tilesPerMetre;
        Transform root, roadsRoot, sprawlRoot, vehiclesRoot, tramRoot;
        readonly List<TownMapRoad> roads = new List<TownMapRoad>();
        readonly List<RoadSeg> outerRoadSegs = new List<RoadSeg>();
        readonly List<SprawlLot> sprawlLots = new List<SprawlLot>();
        readonly List<Lane> streetLanes = new List<Lane>();
        readonly List<Lane> railLanes = new List<Lane>();
        Lane ringLane;
        readonly List<Vehicle> vehicles = new List<Vehicle>();
        readonly List<Tram> trams = new List<Tram>();
        int builtRevision = -1;
        Matrix4x4 lastFrame;
        FlatScrollNavigator lastChart;
        uint rng = 0x6d2b79f5u;
        bool disposed;

        internal int ActiveVehicleCount { get; private set; }
        internal int ActiveTramCount { get; private set; }
        internal int SprawlBuildingCount => sprawlLots.Count;
        internal bool HasExpressway => ringLane != null;

        internal TownModernTransitView(Transform parent, TownSettlement town, TownSite site, WorldData world)
        {
            this.parent = parent;
            this.town = town;
            this.site = site;
            this.world = world;
            angle = Mathf.PI * 2f / world.Width;
            tilesPerMetre = site.Scale / angle;
            rng ^= (uint)(site.Key * 7919 + 17);
        }

        float Rand() { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return (rng & 0xffffff) / 16777216f; }

        internal void Refresh(FlatScrollNavigator nav, bool detailed, bool running, TownBuildingShadows shadows, float dt)
        {
            ActiveVehicleCount = ActiveTramCount = 0;
            if (disposed) return;
            bool showMetropolis = detailed || (nav != null && nav.PixelsPerTile >= 36f);
            if (!showMetropolis)
            {
                if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }
            if (builtRevision != town.UrbanLayoutRevision || !root) Rebuild();
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            foreach (var r in roads) r.Refresh(nav);

            RefreshSprawlBuildings(nav, detailed, shadows);

            if (vehiclesRoot && vehiclesRoot.gameObject.activeSelf != detailed) vehiclesRoot.gameObject.SetActive(detailed);
            if (tramRoot && tramRoot.gameObject.activeSelf != detailed) tramRoot.gameObject.SetActive(detailed);
            if (!detailed) return;

            float step = running ? Mathf.Clamp(dt, 0f, .25f) : 0f;
            foreach (var v in vehicles)
            {
                var lane = v.Express ? ringLane : streetLanes[v.Lane];
                if (lane == null) continue;
                v.Dist += v.Speed * step * v.Dir;
                if (lane.Loop) v.Dist = Mathf.Repeat(v.Dist, lane.Length);
                else if (v.Dist > lane.Length - 1.4f) { v.Dist = lane.Length - 1.4f; v.Dir = -1f; }
                else if (v.Dist < 1.4f) { v.Dist = 1.4f; v.Dir = 1f; }
                if (PlaceOnLane(v.Root, nav, lane, v.Dist, v.Dir, v.Side * lane.HalfWidth)) ActiveVehicleCount++;
            }

            float carGap = 2.68f * TramScale;
            foreach (var t in trams)
            {
                var lane = railLanes[t.Lane];
                float tail = (t.Cars.Length - 1) * carGap;
                float margin = Mathf.Min(3.5f, Mathf.Max(.6f, (lane.Length - tail) * .22f));
                float hi = Mathf.Max(margin, lane.Length - margin);
                if (t.Pause > 0f) t.Pause -= step;
                else
                {
                    t.Dist += t.Speed * step * t.Dir;
                    if (lane.Loop) t.Dist = Mathf.Repeat(t.Dist, lane.Length);
                    else if (t.Dir > 0f && t.Dist >= hi)
                    {
                        t.Dir = -1f;
                        t.Dist = Mathf.Max(margin, hi - tail);
                        t.Pause = 2.0f;
                    }
                    else if (t.Dir < 0f && t.Dist <= margin)
                    {
                        t.Dir = 1f;
                        t.Dist = Mathf.Min(hi, margin + tail);
                        t.Pause = 2.0f;
                    }
                }
                if (!lane.Loop)
                {
                    float minD = t.Dir > 0f ? margin + tail : margin;
                    float maxD = t.Dir > 0f ? hi : hi - tail;
                    t.Dist = Mathf.Clamp(t.Dist, minD, Mathf.Max(minD, maxD));
                }

                bool any = false;
                for (int c = 0; c < t.Cars.Length; c++)
                {
                    float d = lane.Loop
                        ? Mathf.Repeat(t.Dist - t.Dir * c * carGap, lane.Length)
                        : Mathf.Clamp(t.Dist - t.Dir * c * carGap, .4f, lane.Length - .4f);
                    any |= PlaceOnLane(t.Cars[c], nav, lane, d, t.Dir, 0f);
                }
                if (any) ActiveTramCount++;
            }
        }

        void RefreshSprawlBuildings(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            if (sprawlLots.Count == 0) return;
            var frame = parent.localToWorldMatrix;
            if (lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas)
            {
                for (int i = 0; i < sprawlLots.Count; i++) sprawlLots[i].SurfaceRevision = -1;
                lastChart = nav;
                lastFrame = frame;
            }
            bool night = town.IsNight;
            for (int i = 0; i < sprawlLots.Count; i++)
            {
                var lot = sprawlLots[i];
                if (lot.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    lot.Placed = TownDemoView.Place(lot.Root, nav, lot.Location, site.Scale * lot.Scale);
                    if (lot.Placed) lot.Root.rotation *= lot.Yaw;
                    lot.SurfaceRevision = nav.TownSurfaceRevision;
                }
                if (lot.Root.gameObject.activeSelf != lot.Placed) lot.Root.gameObject.SetActive(lot.Placed);
                if (!lot.Placed) continue;

                if (!detailed && !lot.Compact)
                {
                    lot.Compact = TownArchitecture.ModernBuilding(lot.Root, lot.Kind, true, lot.Variant);
                    TownArchitecture.SetRegionBlend(lot.Compact, 1f);
                }
                if (detailed && !lot.Detailed)
                    lot.Detailed = TownArchitecture.ModernBuilding(lot.Root, lot.Kind, false, lot.Variant);

                Show(lot.Compact, !detailed);
                Show(lot.Detailed, detailed);
                bool glowing = detailed && night;
                if (glowing && !lot.Glow) lot.Glow = TownArchitecture.ModernGlowObject(lot.Root, lot.Kind, lot.Variant);
                Show(lot.Glow, glowing);
                shadows?.Draw(ref lot.Shadow, detailed ? lot.Detailed : lot.Compact, lot.Radial, 1f, 1f);
            }
        }

        bool PlaceOnLane(Transform obj, FlatScrollNavigator nav, Lane lane, float dist, float dir, float sideOffset)
        {
            Sample(lane, dist, out var pos, out var tangent);
            var right = new Vector2(tangent.y, -tangent.x);
            pos += right * (sideOffset * Mathf.Sign(dir == 0 ? 1f : dir));
            if (lane.CheckDry && !IsDry(pos))
            {
                if (obj.gameObject.activeSelf) obj.gameObject.SetActive(false);
                return false;
            }
            if (!TownDemoView.Place(obj, nav, site.Offset(pos), site.Scale)) return false;
            var heading = tangent * dir;
            obj.rotation *= Quaternion.Euler(0f, Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg, 0f);
            return true;
        }

        static void Sample(Lane lane, float dist, out Vector2 pos, out Vector2 tangent)
        {
            var pts = lane.Points;
            dist = Mathf.Clamp(dist, 0f, lane.Length);
            int seg = 1;
            while (seg < lane.Cum.Length - 1 && dist > lane.Cum[seg]) seg++;
            float segLen = Mathf.Max(1e-4f, lane.Cum[seg] - lane.Cum[seg - 1]);
            float u = Mathf.Clamp01((dist - lane.Cum[seg - 1]) / segLen);
            pos = Vector2.Lerp(pts[seg - 1], pts[seg], u);
            tangent = (pts[seg] - pts[seg - 1]) / segLen;
        }

        static Lane MakeLane(Vector2[] pts, float halfWidth, bool loop, bool checkDry = false, bool multiLane = false)
        {
            if (pts == null || pts.Length < 2) return null;
            var cum = new float[pts.Length];
            for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
            if (cum[cum.Length - 1] < 3.5f) return null;
            return new Lane { Points = pts, Cum = cum, Length = cum[cum.Length - 1], HalfWidth = halfWidth, Loop = loop, CheckDry = checkDry, MultiLane = multiLane };
        }

        void AddRoad(Vector2[] pts, float halfWidthMetres, TownMapRoad.SurfaceStyle style, int queueOffset = 0, bool recordClearance = true)
        {
            var road = new TownMapRoad(roadsRoot, world, Array.ConvertAll(pts, site.Offset), angle, halfWidthMetres * tilesPerMetre);
            road.SetDistrict(TownDistrict.MainStreet);
            road.SetSurfaceStyle(style);
            if (queueOffset != 0) road.SetRenderQueueOffset(queueOffset);
            roads.Add(road);
            if (recordClearance)
                for (int i = 1; i < pts.Length; i++)
                    outerRoadSegs.Add(new RoadSeg(pts[i - 1], pts[i], halfWidthMetres));
        }

        TownArchitecture.ModernVehicle PickStreetVehicle(float roll, bool allowBus)
        {
            if (allowBus && roll < .13f) return TownArchitecture.ModernVehicle.Bus;
            if (roll < .28f) return TownArchitecture.ModernVehicle.Taxi;
            if (roll < .50f) return TownArchitecture.ModernVehicle.SedanWhite;
            if (roll < .70f) return TownArchitecture.ModernVehicle.SedanSilver;
            if (roll < .86f) return TownArchitecture.ModernVehicle.SedanNavy;
            return TownArchitecture.ModernVehicle.Sedan;
        }

        bool IsDry(Vector2 local)
        {
            var p = site.Offset(local);
            var pt = new FlatSeaPoint(PlanetCoordinateSystem.NearestOffset(p.Longitude, PlanetCoordinateSystem.Tau) * (180 / Math.PI),
                Math.Max(-90, Math.Min(90, p.Latitude * (180 / Math.PI))));
            return FlatGeographicSurface.WaterAt(world, pt) == WaterKind.Land;
        }

        bool IsLotDry(Vector2 pos, float pad) =>
            IsDry(pos) && IsDry(pos + new Vector2(pad, 0f)) && IsDry(pos + new Vector2(-pad, 0f)) &&
            IsDry(pos + new Vector2(0f, pad)) && IsDry(pos + new Vector2(0f, -pad));

        float WallBaseRadiusAt(float th)
        {
            float baseE = town.UrbanExpansionTier >= 2 ? 41.5f : town.UrbanExpansionTier == 1 ? 29.5f : 17.5f;
            float baseN = town.UrbanExpansionTier >= 2 ? 31.5f : town.UrbanExpansionTier == 1 ? 22.0f : 13.0f;
            float c = Mathf.Cos(th), s = Mathf.Sin(th);
            return 1f / Mathf.Sqrt((c * c) / (baseE * baseE) + (s * s) / (baseN * baseN));
        }

        // Precomputes the outer Ring Expressway radius around 360°, stopping smoothly on the near bank of any river
        // or coastline so no isolated floating highway scraps appear across rivers, while keeping full sprawl on dry land.
        void PrecomputeRingRadii()
        {
            float dTh = Mathf.PI * 2f / RingSamples;
            for (int i = 0; i < RingSamples; i++)
            {
                float th = i * dTh;
                float rWall = WallBaseRadiusAt(th);
                float rTarget = town.ModernOuterRadiusAt(th);
                float rDry = rWall + 2f;
                bool hitWater = false;
                for (float r = rWall + 4f; r <= rTarget; r += 3.5f)
                {
                    if (IsDry(Polar(th, r))) rDry = r;
                    else { hitWater = true; break; }
                }
                if (!hitWater) rDry = rTarget;
                else rDry = Mathf.Max(rWall + 2f, rDry - 5.5f);
                cachedRingC[i] = rDry;
                cachedRingCDry[i] = rDry >= rWall + 14f && IsDry(Polar(th, rDry));
            }
            // Gentle smoothing so the outer expressway curves organically along riverbanks & neighbour edges.
            var tmp = new float[RingSamples];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < RingSamples; i++)
                {
                    int prev = (i + RingSamples - 1) % RingSamples, next = (i + 1) % RingSamples;
                    tmp[i] = Mathf.Min(cachedRingC[i], (cachedRingC[prev] + cachedRingC[i] * 2f + cachedRingC[next]) * .25f);
                }
                Array.Copy(tmp, cachedRingC, RingSamples);
            }
        }

        float RingCRadiusAt(float th)
        {
            float u = Mathf.Repeat(th / (Mathf.PI * 2f), 1f) * RingSamples;
            int i0 = Mathf.FloorToInt(u) % RingSamples;
            int i1 = (i0 + 1) % RingSamples;
            return Mathf.Lerp(cachedRingC[i0], cachedRingC[i1], u - Mathf.Floor(u));
        }

        bool IsRingCDryAt(float th)
        {
            int i = Mathf.RoundToInt(Mathf.Repeat(th / (Mathf.PI * 2f), 1f) * RingSamples) % RingSamples;
            return cachedRingCDry[i];
        }

        float RingARadiusAt(float th)
        {
            float wall = WallBaseRadiusAt(th);
            float outer = RingCRadiusAt(th);
            return Mathf.Min(outer - 9.5f, wall + 11.5f);
        }

        float RingBRadiusAt(float th) => Mathf.Lerp(RingARadiusAt(th), RingCRadiusAt(th), .50f);

        static Vector2 Polar(float th, float r) => new Vector2(Mathf.Cos(th) * r, Mathf.Sin(th) * r);

        static float PointToSegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-6f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }

        bool ClearOfOuterRoads(Vector2 pos, float margin)
        {
            for (int i = 0; i < outerRoadSegs.Count; i++)
            {
                var s = outerRoadSegs[i];
                if (PointToSegDist(pos, s.A, s.B) < s.HalfWidth + margin) return false;
            }
            return true;
        }

        bool ClearOfNeighbors(Vector2 pos, float minClearance)
        {
            var neighbors = town.NeighborOffsetsMetres;
            if (neighbors == null) return true;
            float sq = minClearance * minClearance;
            for (int i = 0; i < neighbors.Length; i++)
                if ((pos - neighbors[i]).sqrMagnitude < sq) return false;
            return true;
        }

        // Samples a radial spoke from r0..r1 and emits contiguous dry-land segments.
        List<Vector2[]> DryRadialSegments(float th, float r0, float r1, float stepMetres = 3.5f)
        {
            var result = new List<Vector2[]>();
            int steps = Mathf.Max(3, Mathf.CeilToInt((r1 - r0) / stepMetres));
            var cur = new List<Vector2>(steps + 1);
            for (int i = 0; i <= steps; i++)
            {
                float r = Mathf.Lerp(r0, r1, i / (float)steps);
                var pt = Polar(th, r);
                if (IsDry(pt)) cur.Add(pt);
                else
                {
                    if (cur.Count >= 2) result.Add(cur.ToArray());
                    cur.Clear();
                }
            }
            if (cur.Count >= 2) result.Add(cur.ToArray());
            return result;
        }

        void Rebuild()
        {
            ClearAll();
            builtRevision = town.UrbanLayoutRevision;
            root = TownDemoView.Child(parent, "现代都市新区与交通");
            roadsRoot = TownDemoView.Child(root, "现代路网");
            sprawlRoot = TownDemoView.Child(root, "现代新城建筑群");
            vehiclesRoot = TownDemoView.Child(root, "车流");

            // 1) Inner widened historic avenues (for urban car/bus circulation through the preserved old town)
            var streets = town.ActiveCrowdStreets();
            for (int i = 0; i < streets.Length; i++)
            {
                var st = streets[i];
                if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Use == TownDistrict.Farming ||
                    st.Use == TownDistrict.Outside || st.Points.Length < 2) continue;
                float modernMul = i < town.Streets.Length ? 2.00f : 2.15f;
                var lane = MakeLane(st.Points, st.HalfWidth * modernMul, false);
                if (lane != null) streetLanes.Add(lane);
            }

            PrecomputeRingRadii();

            // 2) Ring A (CBD二环大道, 7.6m wide) & Ring C (六车道城市外环高速, 10.8m wide) — clipped cleanly to near-bank land
            float dryOuterArea = 0f;
            float dTh = Mathf.PI * 2f / RingSamples;
            var ringCFull = new Vector2[RingSamples + 1];
            var curA = new List<Vector2>(RingSamples + 1);
            var curC = new List<Vector2>(RingSamples + 1);
            var curB = new List<Vector2>(RingSamples + 1);

            void FlushArc(List<Vector2> arc, float hw, TownMapRoad.SurfaceStyle style, bool addStreet)
            {
                if (arc.Count >= 3)
                {
                    var pts = arc.ToArray();
                    AddRoad(pts, hw, style);
                    if (addStreet)
                    {
                        var l = MakeLane(pts, hw, loop: false, checkDry: true, multiLane: true);
                        if (l != null) streetLanes.Add(l);
                    }
                }
                arc.Clear();
            }

            for (int i = 0; i <= RingSamples; i++)
            {
                int idx = i % RingSamples;
                float th = i * dTh;
                float rW = WallBaseRadiusAt(th), rA = RingARadiusAt(th), rC = RingCRadiusAt(th);
                var ptA = Polar(th, rA);
                var ptC = Polar(th, rC);
                ringCFull[i] = ptC;

                if (i < RingSamples && cachedRingCDry[idx])
                    dryOuterArea += .5f * Mathf.Max(0f, rC * rC - rW * rW) * dTh;

                if (rA >= rW + 6f && IsDry(ptA)) curA.Add(ptA);
                else FlushArc(curA, 3.8f, TownMapRoad.SurfaceStyle.CityAsphalt, addStreet: true);

                if (cachedRingCDry[idx]) curC.Add(ptC);
                else FlushArc(curC, 5.4f, TownMapRoad.SurfaceStyle.Expressway, addStreet: false);

                bool wantB = cachedRingCDry[idx] && (rC - rA >= 24f);
                var ptB = Polar(th, RingBRadiusAt(th));
                if (wantB && IsDry(ptB)) curB.Add(ptB);
                else FlushArc(curB, 3.6f, TownMapRoad.SurfaceStyle.CityAsphalt, addStreet: true);
            }
            FlushArc(curA, 3.8f, TownMapRoad.SurfaceStyle.CityAsphalt, addStreet: true);
            FlushArc(curC, 5.4f, TownMapRoad.SurfaceStyle.Expressway, addStreet: false);
            FlushArc(curB, 3.6f, TownMapRoad.SurfaceStyle.CityAsphalt, addStreet: true);
            ringLane = MakeLane(ringCFull, 5.4f, loop: true, checkDry: true, multiLane: true);

            // 5) 4 Wide Cardinal Boulevards (9.2m wide) + Dedicated 2.5m Green Light-Rail Medians (outside Ring A)
            for (int k = 0; k < 4; k++)
            {
                float th = k * Mathf.PI * .5f;
                if (!IsRingCDryAt(th)) continue;
                float rWall = WallBaseRadiusAt(th);
                float rA = RingARadiusAt(th);
                float r1 = RingCRadiusAt(th);
                // Short connector from ancient outer gate to Ring A (asphalt only — keeps ancient gate arch clean!)
                var gateSeg = DryRadialSegments(th, rWall + 1.0f, rA, 2.5f);
                foreach (var seg in gateSeg)
                {
                    AddRoad(seg, 3.2f, TownMapRoad.SurfaceStyle.CityAsphalt);
                    var gl = MakeLane(seg, 3.2f, loop: false, checkDry: true, multiLane: true);
                    if (gl != null) streetLanes.Add(gl);
                }
                // Grand outer boulevard from Ring A to Ring C with dedicated central green Light-Rail track
                foreach (var seg in DryRadialSegments(th, rA, r1))
                {
                    AddRoad(seg, 4.6f, TownMapRoad.SurfaceStyle.CityAsphalt);
                    var lane = MakeLane(seg, 4.6f, loop: false, checkDry: true, multiLane: true);
                    if (lane == null) continue;
                    if (lane.Length >= 15f && railLanes.Count < 4)
                    {
                        lane.HasRail = true;
                        AddRoad(seg, 1.25f, TownMapRoad.SurfaceStyle.LightRail, queueOffset: 1, recordClearance: false);
                        railLanes.Add(MakeLane(seg, 1.25f, loop: false, checkDry: true));
                    }
                    streetLanes.Add(lane);
                }
            }

            // 6) 4 Wide Diagonal Arterial Boulevards (6.8m wide) + 8 Secondary Outer Cross-Streets (5.2m wide)
            for (int k = 0; k < 4; k++)
            {
                float th = (k + .5f) * Mathf.PI * .5f;
                if (!IsRingCDryAt(th)) continue;
                foreach (var seg in DryRadialSegments(th, RingARadiusAt(th), RingCRadiusAt(th)))
                {
                    AddRoad(seg, 3.4f, TownMapRoad.SurfaceStyle.CityAsphalt);
                    var lane = MakeLane(seg, 3.4f, loop: false, checkDry: true, multiLane: true);
                    if (lane != null) streetLanes.Add(lane);
                }
            }
            for (int k = 0; k < 8; k++)
            {
                float th = (k * .25f + .125f) * Mathf.PI;
                if (!IsRingCDryAt(th)) continue;
                float rA = RingARadiusAt(th), rC = RingCRadiusAt(th);
                if (rC - rA < 26f) continue;
                foreach (var seg in DryRadialSegments(th, RingBRadiusAt(th), rC))
                {
                    AddRoad(seg, 2.6f, TownMapRoad.SurfaceStyle.CityAsphalt);
                    var lane = MakeLane(seg, 2.6f, loop: false, checkDry: true, multiLane: false);
                    if (lane != null) streetLanes.Add(lane);
                }
            }

            // 7) Populate 140–220+ Large-Scale Modern Metropolis Buildings across the sprawling outer city blocks!
            BuildModernSprawlBlocks();
            town.ModernSprawlBuildingCount = sprawlLots.Count;
            town.ModernSprawlAreaSqM = Mathf.Max(0f, dryOuterArea);

            // 8) Populate Human-Proportioned Multi-Lane Urban Traffic
            int vIdx = 0;
            for (int li = 0; li < streetLanes.Count && vIdx < 96; li++)
            {
                var lane = streetLanes[li];
                float spacing = lane.MultiLane ? 16f : 18f;
                int maxPerLane = lane.Loop ? 18 : lane.MultiLane ? 6 : 3;
                int perLane = Mathf.Clamp(Mathf.RoundToInt(lane.Length / spacing), 1, maxPerLane);
                bool allowBus = lane.HalfWidth >= 1.45f;
                for (int k = 0; k < perLane && vIdx < 96; k++)
                {
                    var kind = PickStreetVehicle(Rand(), allowBus);
                    float dir = (k & 1) == 0 ? 1f : -1f;
                    float dist = ((k + .25f + .5f * Rand()) / perLane) * lane.Length;
                    float side = lane.HasRail
                        ? (((k >> 1) & 1) == 0 ? .52f : .70f)
                        : lane.MultiLane
                            ? (((k >> 1) & 1) == 0 ? .28f : .56f)
                            : .42f;
                    vehicles.Add(new Vehicle
                    {
                        Root = MakeVehicle(vehiclesRoot, kind, vIdx++),
                        Lane = li,
                        Dist = lane.Loop ? Mathf.Repeat(dist, lane.Length) : Mathf.Clamp(dist, 1.6f, lane.Length - 1.6f),
                        Dir = dir,
                        Speed = (kind == TownArchitecture.ModernVehicle.Bus ? 3.2f : 4.2f + Rand() * 2.2f) * (lane.MultiLane ? 1.35f : 1f),
                        Side = side
                    });
                }
            }

            // 6-Lane Outer Ring Expressway fast traffic (3 lanes each way)
            if (ringLane != null)
            {
                const int hwCount = 32;
                float[] hwLanes = { .22f, .46f, .70f };
                for (int i = 0; i < hwCount; i++)
                {
                    var kind = PickStreetVehicle((i * .17f) % 1f, allowBus: true);
                    vehicles.Add(new Vehicle
                    {
                        Root = MakeVehicle(vehiclesRoot, kind, 500 + i),
                        Express = true,
                        Dist = ringLane.Length * (i + .35f) / hwCount,
                        Dir = (i & 1) == 0 ? 1f : -1f,
                        Speed = 8.2f + Rand() * 3.4f,
                        Side = hwLanes[(i >> 1) % hwLanes.Length]
                    });
                }
            }

            // 9) 2-Car Full-Size Articulated Light-Rail Trams (12.8m long) on the wide modern radial boulevards
            tramRoot = TownDemoView.Child(root, "轻轨列车");
            float carGapInit = 2.68f * TramScale;
            float[] tramStarts = { .76f, .24f, .68f, .32f };
            float[] tramSpeeds = { 4.8f, 5.4f, 4.5f, 5.1f };
            for (int i = 0; i < railLanes.Count; i++)
            {
                var cars = new Transform[2];
                for (int c = 0; c < cars.Length; c++)
                {
                    var holder = TownDemoView.Child(tramRoot, $"轻轨_{i + 1}_{c + 1}");
                    var model = TownArchitecture.ModernVehicleObject(holder, TownArchitecture.ModernVehicle.MetroCar);
                    model.transform.localScale = Vector3.one * TramScale;
                    cars[c] = holder;
                }
                float dir = (i & 1) == 0 ? 1f : -1f;
                float lo = 3.5f + (dir > 0f ? carGapInit : 0f);
                float hi = Mathf.Max(lo, railLanes[i].Length - 3.5f - (dir < 0f ? carGapInit : 0f));
                trams.Add(new Tram
                {
                    Cars = cars,
                    Lane = i,
                    Dist = Mathf.Lerp(lo, hi, tramStarts[i % tramStarts.Length]),
                    Dir = dir,
                    Speed = tramSpeeds[i % tramSpeeds.Length]
                });
            }
        }

        void BuildModernSprawlBlocks()
        {
            var placed = new List<Vector2>(320);
            int lotId = 0;

            void TryPlace(Vector2 pos, float th, bool innerCbd, bool faceOutward)
            {
                float roll = Rand();
                TownBuildingKind kind;
                int variant;
                float bScale;
                if (innerCbd)
                {
                    // Inner CBD Ring (Ring A..Ring B): Towering glass skyscrapers, CBD spires, malls & high-rise towers
                    if (roll < .40f) { kind = TownBuildingKind.Workshop; variant = roll < .16f ? 2 : (roll < .30f ? 0 : 3); bScale = 1.65f + Rand() * .45f; }
                    else if (roll < .68f) { kind = TownBuildingKind.Market; variant = roll < .54f ? 1 : 3; bScale = 1.55f + Rand() * .32f; }
                    else { kind = TownBuildingKind.Cottage; variant = roll < .88f ? 2 : 0; bScale = 1.60f + Rand() * .35f; }
                }
                else
                {
                    // Outer Metropolis Ring (Ring B..Ring C): Dense high-rise residential compounds, offices, malls & services
                    if (roll < .52f) { kind = TownBuildingKind.Cottage; variant = roll < .28f ? 2 : (roll < .44f ? 0 : 1); bScale = 1.48f + Rand() * .35f; }
                    else if (roll < .72f) { kind = TownBuildingKind.Workshop; variant = roll < .62f ? 3 : 1; bScale = 1.48f + Rand() * .32f; }
                    else if (roll < .86f) { kind = TownBuildingKind.Market; variant = roll < .79f ? 1 : 0; bScale = 1.45f + Rand() * .28f; }
                    else { kind = TownBuildingKind.Granary; variant = (int)(Rand() * 3f); bScale = 1.45f + Rand() * .28f; }
                }

                // Exact building half-depth (~1.05 * scale) clear of outer road ribbons, water & neighbouring towns
                float roadMargin = 1.08f * bScale;
                if (!IsLotDry(pos, 2.2f) || !ClearOfOuterRoads(pos, roadMargin) || !ClearOfNeighbors(pos, 32f))
                    return;

                float minSep = 2.60f * bScale;
                float minSepSq = minSep * minSep;
                for (int p = 0; p < placed.Count; p++)
                    if ((pos - placed[p]).sqrMagnitude < minSepSq) return;

                placed.Add(pos);
                var loc = site.Offset(pos);
                var up = PlanetCoordinateSystem.SurfaceNormal(loc);
                float yawDeg = -th * Mathf.Rad2Deg + (faceOutward ? 90f : -90f);
                sprawlLots.Add(new SprawlLot
                {
                    Root = TownDemoView.Child(sprawlRoot, $"现代新区_{++lotId}_{kind}"),
                    Location = loc,
                    Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                    Yaw = Quaternion.Euler(0f, yawDeg, 0f),
                    Kind = kind,
                    Variant = variant,
                    Scale = bScale
                });
            }

            // Explicitly populate BOTH urban bands strictly between the ring roads (zero wasting lots on Ring B centerline!):
            //   Band 0: Inner CBD frontage & mid-block (strictly between Ring A and Ring B/C)
            //   Band 1: Outer Metropolitan High-Rise & Commercial blocks (strictly between Ring B and Ring C)
            for (int band = 0; band < 2; band++)
            {
                bool innerCbd = band == 0;
                float approxR = innerCbd ? 64f : 90f;
                int count = Mathf.Clamp(Mathf.RoundToInt(Mathf.PI * 2f * approxR / 7.2f), 48, 84);
                for (int row = 0; row < 2; row++)
                {
                    for (int i = 0; i < count; i++)
                    {
                        float th = (i + row * .5f) / count * Mathf.PI * 2f;
                        if (!IsRingCDryAt(th)) continue;
                        float rA = RingARadiusAt(th), rC = RingCRadiusAt(th);
                        bool hasB = rC - rA >= 24f;
                        if (band == 1 && !hasB) continue;

                        float innerEdge = band == 0 ? rA + 4.1f : RingBRadiusAt(th) + 3.9f;
                        float outerEdge = band == 0 ? (hasB ? RingBRadiusAt(th) - 3.9f : rC - 5.8f) : rC - 5.8f;
                        float span = outerEdge - innerEdge;
                        if (span < 4.5f) continue;

                        float r;
                        if (span < 11.5f)
                        {
                            if (row == 1) continue; // narrow band fits 1 centred row cleanly
                            r = (innerEdge + outerEdge) * .5f;
                        }
                        else
                        {
                            // Two neat frontage rows facing their respective adjacent ring boulevards
                            r = row == 0 ? innerEdge + Mathf.Min(3.4f, span * .28f) : outerEdge - Mathf.Min(3.4f, span * .28f);
                        }
                        if (r <= WallBaseRadiusAt(th) + 5.5f) continue;
                        TryPlace(Polar(th, r), th, innerCbd, faceOutward: row == 1);
                    }
                }
            }
        }

        Transform MakeVehicle(Transform parentRoot, TownArchitecture.ModernVehicle kind, int idx)
        {
            var holder = TownDemoView.Child(parentRoot, $"{kind}_{idx}");
            var model = TownArchitecture.ModernVehicleObject(holder, kind);
            model.transform.localScale = Vector3.one * (kind == TownArchitecture.ModernVehicle.Bus ? BusScale : CarScale);
            return holder;
        }

        static void Show(GameObject go, bool on)
        {
            if (go && go.activeSelf != on) go.SetActive(on);
        }

        void ClearAll()
        {
            foreach (var r in roads) r.Dispose();
            roads.Clear();
            outerRoadSegs.Clear();
            sprawlLots.Clear();
            streetLanes.Clear();
            railLanes.Clear();
            ringLane = null;
            vehicles.Clear();
            trams.Clear();
            lastChart = null;
            if (root)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = roadsRoot = sprawlRoot = vehiclesRoot = tramRoot = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
        }
    }
}
