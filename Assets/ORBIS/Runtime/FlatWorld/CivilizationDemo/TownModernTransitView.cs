using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Google-Earth-modeled Modern Metropolis Urban Grid & Transit Layer (正交现代都市街区网格 · 超级街区群 · 轻轨 · 外环高速):
    ///   - Replaces radial spiderweb rings with a true orthogonal N-S / E-W rectangular city-block supergrid
    ///     (modeled after Xi'an & Beijing on Google Earth):
    ///       * Rectangular Ring-Wall Parkway (环城路) hugging outside the preserved ancient city walls
    ///       * 21m orthogonal avenue grid filled sidewalk-to-sidewalk with 15.8m impervious concrete superblocks
    ///         (each packing 4–6 buildings: parallel high-rise residential slabs, CBD podium+twin towers, malls,
    ///         dense mid-rise mixed-use blocks, an iconic orange-track City Stadium, and formal City Parks)
    ///       * Automatic outer-perimeter 6-lane Ring Expressway (城市外环高速) following dry near-bank urban edges
    ///       * Wide 8.4m cardinal Light-Rail boulevards with 12.1m 2-car trams & human-proportioned multi-lane traffic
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
            public bool Express;
        }

        sealed class Vehicle
        {
            public Transform Root;
            public int Lane;
            public float Dist, Dir, Speed, Side;
        }

        sealed class Tram
        {
            public Transform[] Cars;
            public int Lane;
            public float Dist, Dir, Speed, Pause;
        }

        sealed class SuperblockNode
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector3 Radial;
            public Quaternion Yaw;
            public Vector3 LocalScaleMul;
            public TownArchitecture.ModernBlockKind Kind;
            public GameObject Compact, Detailed, Glow;
            public TownBuildingShadows.Caster Shadow;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        // Human-proportioned vehicle scales relative to 1.70m HanTownVillager pedestrians:
        // Sedan/Taxi: 2.30m x 1.04m x 1.00m | Bus: 4.72m x 1.15m x 1.80m | 2-car Tram: 12.1m x 1.40m x 2.03m
        const float CarScale = 2.25f, BusScale = 2.05f, TramScale = 2.25f;
        const float BlockUnitSize = 15.8f;
        const int RingSamples = 72;
        readonly float[] cachedOuterR = new float[RingSamples];

        readonly Transform parent;
        readonly TownSettlement town;
        readonly TownSite site;
        readonly WorldData world;
        readonly float angle, tilesPerMetre;
        Transform root, roadsRoot, sprawlRoot, vehiclesRoot, tramRoot;
        readonly List<TownMapRoad> roads = new List<TownMapRoad>();
        readonly List<SuperblockNode> blocks = new List<SuperblockNode>();
        readonly List<Lane> streetLanes = new List<Lane>();
        readonly List<Lane> railLanes = new List<Lane>();
        readonly List<Vehicle> vehicles = new List<Vehicle>();
        readonly List<Tram> trams = new List<Tram>();
        int builtRevision = -1;
        int builtNeighborRev = -1;
        int totalBuildings;
        bool hasExpressway;
        Matrix4x4 lastFrame;
        FlatScrollNavigator lastChart;
        uint rng = 0x6d2b79f5u;
        bool disposed;

        internal int ActiveVehicleCount { get; private set; }
        internal int ActiveTramCount { get; private set; }
        internal int SprawlBuildingCount => totalBuildings;
        internal bool HasExpressway => hasExpressway;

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
            bool showMetropolis = detailed || (nav != null && nav.PixelsPerTile >= 34f);
            if (!showMetropolis)
            {
                if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }
            if (builtRevision != town.UrbanLayoutRevision || builtNeighborRev != town.NeighborRevision || !root) Rebuild();
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            foreach (var r in roads) r.Refresh(nav);

            RefreshSuperblocks(nav, detailed, shadows);

            if (vehiclesRoot && vehiclesRoot.gameObject.activeSelf != detailed) vehiclesRoot.gameObject.SetActive(detailed);
            if (tramRoot && tramRoot.gameObject.activeSelf != detailed) tramRoot.gameObject.SetActive(detailed);
            if (!detailed) return;

            float step = running ? Mathf.Clamp(dt, 0f, .25f) : 0f;
            foreach (var v in vehicles)
            {
                var lane = streetLanes[v.Lane];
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
                float margin = Mathf.Min(4.8f, Mathf.Max(.6f, (lane.Length - tail) * .22f));
                float hi = Mathf.Max(margin, lane.Length - margin);
                if (t.Pause > 0f) t.Pause -= step;
                else
                {
                    t.Dist += t.Speed * step * t.Dir;
                    if (t.Dir > 0f && t.Dist >= hi)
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
                float minD = t.Dir > 0f ? margin + tail : margin;
                float maxD = t.Dir > 0f ? hi : hi - tail;
                t.Dist = Mathf.Clamp(t.Dist, minD, Mathf.Max(minD, maxD));

                bool any = false;
                for (int c = 0; c < t.Cars.Length; c++)
                {
                    float d = Mathf.Clamp(t.Dist - t.Dir * c * carGap, .4f, lane.Length - .4f);
                    any |= PlaceOnLane(t.Cars[c], nav, lane, d, t.Dir, 0f);
                }
                if (any) ActiveTramCount++;
            }
        }

        void RefreshSuperblocks(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            if (blocks.Count == 0) return;
            var frame = parent.localToWorldMatrix;
            if (lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas)
            {
                for (int i = 0; i < blocks.Count; i++) blocks[i].SurfaceRevision = -1;
                lastChart = nav;
                lastFrame = frame;
            }
            bool night = town.IsNight;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (b.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    b.Placed = TownDemoView.Place(b.Root, nav, b.Location, site.Scale);
                    if (b.Placed)
                    {
                        b.Root.rotation *= b.Yaw;
                        b.Root.localScale = b.LocalScaleMul * site.Scale;
                    }
                    b.SurfaceRevision = nav.TownSurfaceRevision;
                }
                if (b.Root.gameObject.activeSelf != b.Placed) b.Root.gameObject.SetActive(b.Placed);
                if (!b.Placed) continue;

                if (!detailed && !b.Compact)
                {
                    b.Compact = TownArchitecture.ModernBlockObject(b.Root, b.Kind, simplified: true);
                    TownArchitecture.SetRegionBlend(b.Compact, 1f);
                }
                if (detailed && !b.Detailed)
                    b.Detailed = TownArchitecture.ModernBlockObject(b.Root, b.Kind, simplified: false);

                Show(b.Compact, !detailed);
                Show(b.Detailed, detailed);
                bool glowing = detailed && night;
                if (glowing && !b.Glow) b.Glow = TownArchitecture.ModernBlockGlowObject(b.Root, b.Kind);
                Show(b.Glow, glowing);
                shadows?.Draw(ref b.Shadow, detailed ? b.Detailed : b.Compact, b.Radial, 1f, 1f);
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

        static Lane MakeLane(Vector2[] pts, float halfWidth, bool loop, bool checkDry = false, bool multiLane = false, bool express = false)
        {
            if (pts == null || pts.Length < 2) return null;
            var cum = new float[pts.Length];
            for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
            if (cum[cum.Length - 1] < 3.5f) return null;
            return new Lane { Points = pts, Cum = cum, Length = cum[cum.Length - 1], HalfWidth = halfWidth, Loop = loop, CheckDry = checkDry, MultiLane = multiLane, Express = express };
        }

        void AddRoad(Vector2[] pts, float halfWidthMetres, TownMapRoad.SurfaceStyle style, int queueOffset = 0)
        {
            var road = new TownMapRoad(roadsRoot, world, Array.ConvertAll(pts, site.Offset), angle, halfWidthMetres * tilesPerMetre);
            road.SetDistrict(TownDistrict.MainStreet);
            road.SetSurfaceStyle(style);
            if (queueOffset != 0) road.SetRenderQueueOffset(queueOffset);
            roads.Add(road);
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

        bool IsCellDry(Vector2 center, float hw, float hh) =>
            IsDry(center) &&
            IsDry(center + new Vector2(hw, hh)) && IsDry(center + new Vector2(-hw, hh)) &&
            IsDry(center + new Vector2(hw, -hh)) && IsDry(center + new Vector2(-hw, -hh));

        bool ClearOfNeighbors(Vector2 pos, float minClearance)
        {
            var neighbors = town.NeighborOffsetsMetres;
            if (neighbors == null) return true;
            float sq = minClearance * minClearance;
            for (int i = 0; i < neighbors.Length; i++)
                if ((pos - neighbors[i]).sqrMagnitude < sq) return false;
            return true;
        }

        void PrecomputeOuterReach(float wallE, float wallN)
        {
            float dTh = Mathf.PI * 2f / RingSamples;
            for (int i = 0; i < RingSamples; i++)
            {
                float th = i * dTh;
                float c = Mathf.Cos(th), s = Mathf.Sin(th);
                float rWall = 1f / Mathf.Sqrt((c * c) / (wallE * wallE) + (s * s) / (wallN * wallN));
                float rTarget = town.ModernOuterRadiusAt(th);
                float rDry = rWall;
                bool hitWater = false;
                for (float r = rWall + 4f; r <= rTarget + 6f; r += 3.5f)
                {
                    if (IsDry(new Vector2(c * r, s * r))) rDry = r;
                    else { hitWater = true; break; }
                }
                cachedOuterR[i] = hitWater ? Mathf.Max(rWall, rDry - 3.0f) : rTarget;
            }
        }

        float OuterReachAt(Vector2 pos)
        {
            float th = Mathf.Atan2(pos.y, pos.x);
            float u = Mathf.Repeat(th / (Mathf.PI * 2f), 1f) * RingSamples;
            int i0 = Mathf.FloorToInt(u) % RingSamples;
            int i1 = (i0 + 1) % RingSamples;
            return Mathf.Lerp(cachedOuterR[i0], cachedOuterR[i1], u - Mathf.Floor(u));
        }

        void Rebuild()
        {
            ClearAll();
            builtRevision = town.UrbanLayoutRevision;
            builtNeighborRev = town.NeighborRevision;
            root = TownDemoView.Child(parent, "现代都市正交街区与交通");
            roadsRoot = TownDemoView.Child(root, "正交路网");
            sprawlRoot = TownDemoView.Child(root, "现代超级街区");
            vehiclesRoot = TownDemoView.Child(root, "车流");

            // 1) Inner widened historic streets (for downtown car & bus flow)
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

            // 2) Construct the orthogonal N-S / E-W grid around the preserved ancient city walls
            float wallE = town.UrbanExpansionTier >= 2 ? 41.5f : town.UrbanExpansionTier == 1 ? 29.5f : 17.5f;
            float wallN = town.UrbanExpansionTier >= 2 ? 31.5f : town.UrbanExpansionTier == 1 ? 22.0f : 13.0f;
            float ringE = wallE + 4.5f;   // 46.0m — hugs ancient wall with a Xi'an-style green moat park belt
            float ringN = wallN + 4.5f;   // 36.0m
            const float stepM = 21.0f;    // crisp 21m orthogonal city-block pitch (15.8m block + 5.2m avenue)

            PrecomputeOuterReach(wallE, wallN);

            var xs = new[] { -(ringE + 4f * stepM), -(ringE + 3f * stepM), -(ringE + 2f * stepM), -(ringE + stepM), -ringE, -ringE * .5f, 0f, ringE * .5f, ringE, ringE + stepM, ringE + 2f * stepM, ringE + 3f * stepM, ringE + 4f * stepM };
            var zs = new[] { -(ringN + 4f * stepM), -(ringN + 3f * stepM), -(ringN + 2f * stepM), -(ringN + stepM), -ringN, -ringN * .5f, 0f, ringN * .5f, ringN, ringN + stepM, ringN + 2f * stepM, ringN + 3f * stepM, ringN + 4f * stepM };
            int nx = xs.Length - 1, nz = zs.Length - 1;
            const int innerX0 = 4, innerX1 = 8; // xs[4] = -ringE .. xs[8] = +ringE
            const int innerZ0 = 4, innerZ1 = 8; // zs[4] = -ringN .. zs[8] = +ringN

            bool IsInsideWallBox(int ix, int iz) => ix >= innerX0 && ix < innerX1 && iz >= innerZ0 && iz < innerZ1;

            // 3) Evaluate dry, near-bank, neighbour-clear active cells
            var active = new bool[nx, nz];
            float activeAreaSqM = 0f;
            var activeList = new List<(int ix, int iz, float dist)>(64);
            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                if (IsInsideWallBox(ix, iz)) continue;
                float cx = (xs[ix] + xs[ix + 1]) * .5f;
                float cz = (zs[iz] + zs[iz + 1]) * .5f;
                float cw = xs[ix + 1] - xs[ix];
                float ch = zs[iz + 1] - zs[iz];
                var center = new Vector2(cx, cz);
                float dist = center.magnitude;
                if (dist > OuterReachAt(center) + 2f) continue;
                if (!IsCellDry(center, cw * .36f, ch * .36f) || !ClearOfNeighbors(center, 34f)) continue;
                active[ix, iz] = true;
                activeAreaSqM += cw * ch;
                activeList.Add((ix, iz, dist));
            }

            // 4) Classify every horizontal & vertical orthogonal grid edge:
            //    0 = absent, 1 = standard 4-lane avenue (2.7m hw), 2 = ring-wall parkway (3.2m hw),
            //    3 = grand cardinal light-rail boulevard (4.2m hw), 4 = 6-lane outer ring expressway (4.6m hw)
            var hEdge = new byte[nx, nz + 1];
            var vEdge = new byte[nx + 1, nz];
            bool ActiveOrWall(int ix, int iz) =>
                ix >= 0 && ix < nx && iz >= 0 && iz < nz && (active[ix, iz] || IsInsideWallBox(ix, iz));

            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz <= nz; iz++)
            {
                bool aBelow = iz > 0 && active[ix, iz - 1];
                bool aAbove = iz < nz && active[ix, iz];
                bool wBelow = iz > 0 && IsInsideWallBox(ix, iz - 1);
                bool wAbove = iz < nz && IsInsideWallBox(ix, iz);
                if (!aBelow && !aAbove) continue;
                var mid = new Vector2((xs[ix] + xs[ix + 1]) * .5f, zs[iz]);
                if (!IsDry(mid)) continue;
                bool isMainAxis = Mathf.Abs(zs[iz]) < .1f;
                bool isWallRing = (wBelow && aAbove) || (wAbove && aBelow);
                bool isOuterPerimeter = (aBelow && !ActiveOrWall(ix, iz)) || (aAbove && !ActiveOrWall(ix, iz - 1));
                hEdge[ix, iz] = isOuterPerimeter ? (byte)4 : isMainAxis ? (byte)3 : isWallRing ? (byte)2 : (byte)1;
            }
            for (int ix = 0; ix <= nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                bool aLeft = ix > 0 && active[ix - 1, iz];
                bool aRight = ix < nx && active[ix, iz];
                bool wLeft = ix > 0 && IsInsideWallBox(ix - 1, iz);
                bool wRight = ix < nx && IsInsideWallBox(ix, iz);
                if (!aLeft && !aRight) continue;
                var mid = new Vector2(xs[ix], (zs[iz] + zs[iz + 1]) * .5f);
                if (!IsDry(mid)) continue;
                bool isMainAxis = Mathf.Abs(xs[ix]) < .1f;
                bool isWallRing = (wLeft && aRight) || (wRight && aLeft);
                bool isOuterPerimeter = (aLeft && !ActiveOrWall(ix, iz)) || (aRight && !ActiveOrWall(ix - 1, iz));
                vEdge[ix, iz] = isOuterPerimeter ? (byte)4 : isMainAxis ? (byte)3 : isWallRing ? (byte)2 : (byte)1;
            }

            static float EdgeHalfWidth(byte kind) => kind switch
            {
                4 => 4.6f, // 6-lane Outer Ring Expressway (9.2m wide)
                3 => 4.2f, // Grand Cardinal Light-Rail Boulevard (8.4m wide)
                2 => 3.1f, // Ring-Wall Parkway (6.2m wide)
                1 => 2.5f, // Orthogonal City-Block Avenue (5.0m wide)
                _ => 0f
            };

            // 5) Emit merged collinear horizontal & vertical road strips (clean continuous avenues, zero stubs!)
            void EmitRoadRun(Vector2 a, Vector2 b, byte kind)
            {
                float hw = EdgeHalfWidth(kind);
                bool isExpress = kind == 4;
                if (isExpress) hasExpressway = true;
                var dir = (b - a).normalized;
                float ext = hw * .70f;
                var aExt = IsDry(a - dir * ext) ? a - dir * ext : a;
                var bExt = IsDry(b + dir * ext) ? b + dir * ext : b;
                var pts = new[] { aExt, Vector2.Lerp(a, b, .5f), bExt };
                AddRoad(pts, hw, isExpress ? TownMapRoad.SurfaceStyle.Expressway : TownMapRoad.SurfaceStyle.CityAsphalt,
                    queueOffset: isExpress ? 1 : 0);
                var lane = MakeLane(new[] { a, b }, hw, loop: false, checkDry: true, multiLane: hw >= 2.8f, express: isExpress);
                if (lane == null) return;
                if (kind == 3 && lane.Length >= 18f && railLanes.Count < 4)
                {
                    lane.HasRail = true;
                    AddRoad(new[] { a, Vector2.Lerp(a, b, .5f), b }, 1.15f, TownMapRoad.SurfaceStyle.LightRail, queueOffset: 2);
                    railLanes.Add(MakeLane(new[] { a, b }, 1.15f, loop: false, checkDry: true));
                }
                streetLanes.Add(lane);
            }

            // Merge contiguous horizontal runs of the same road tier
            for (int iz = 0; iz <= nz; iz++)
            {
                int ix = 0;
                while (ix < nx)
                {
                    byte k = hEdge[ix, iz];
                    if (k == 0) { ix++; continue; }
                    int start = ix;
                    while (ix < nx && hEdge[ix, iz] == k) ix++;
                    EmitRoadRun(new Vector2(xs[start], zs[iz]), new Vector2(xs[ix], zs[iz]), k);
                }
            }
            // Merge contiguous vertical runs of the same road tier
            for (int ix = 0; ix <= nx; ix++)
            {
                int iz = 0;
                while (iz < nz)
                {
                    byte k = vEdge[ix, iz];
                    if (k == 0) { iz++; continue; }
                    int start = iz;
                    while (iz < nz && vEdge[ix, iz] == k) iz++;
                    EmitRoadRun(new Vector2(xs[ix], zs[start]), new Vector2(xs[ix], zs[iz]), k);
                }
            }

            // Short clean connectors from the 4 ancient outer gates out to the Ring-Wall Parkway
            var gateConnectors = new[]
            {
                (new Vector2(0f, wallN - 1f), new Vector2(0f, ringN)),
                (new Vector2(0f, -wallN + 1f), new Vector2(0f, -ringN)),
                (new Vector2(wallE - 1f, 0f), new Vector2(ringE, 0f)),
                (new Vector2(-wallE + 1f, 0f), new Vector2(-ringE, 0f))
            };
            foreach (var (ga, gb) in gateConnectors)
                if (IsDry(gb)) AddRoad(new[] { ga, gb }, 3.0f, TownMapRoad.SurfaceStyle.CityAsphalt);

            // 6) Assign Google-Earth Superblock archetypes to every active rectangular city cell!
            activeList.Sort((p, q) => p.dist.CompareTo(q.dist));
            int stadiumCell = activeList.Count >= 8 ? Math.Min(activeList.Count - 1, activeList.Count / 3) : -1;
            int parkCellA = activeList.Count >= 12 ? Math.Min(activeList.Count - 1, activeList.Count / 2) : -1;
            int parkCellB = activeList.Count >= 28 ? Math.Min(activeList.Count - 1, (activeList.Count * 4) / 5) : -1;
            if (parkCellA == stadiumCell) parkCellA = -1;
            if (parkCellB == stadiumCell || parkCellB == parkCellA) parkCellB = -1;

            totalBuildings = 0;
            for (int idx = 0; idx < activeList.Count; idx++)
            {
                var (ix, iz, dist) = activeList[idx];
                // Compute exact inner sidewalk-to-sidewalk rectangle clear of all 4 bounding avenues
                float padL = EdgeHalfWidth(vEdge[ix, iz]) * .88f;
                float padR = EdgeHalfWidth(vEdge[ix + 1, iz]) * .88f;
                float padB = EdgeHalfWidth(hEdge[ix, iz]) * .88f;
                float padT = EdgeHalfWidth(hEdge[ix, iz + 1]) * .88f;
                float xMin = xs[ix] + padL, xMax = xs[ix + 1] - padR;
                float zMin = zs[iz] + padB, zMax = zs[iz + 1] - padT;
                float innerW = xMax - xMin, innerH = zMax - zMin;
                if (innerW < 6.5f || innerH < 6.5f) continue;

                TownArchitecture.ModernBlockKind kind;
                if (idx == stadiumCell) kind = TownArchitecture.ModernBlockKind.CityStadium;
                else if (idx == parkCellA || idx == parkCellB) kind = TownArchitecture.ModernBlockKind.CityPark;
                else
                {
                    bool innerCbd = dist < Mathf.Max(ringE, ringN) + stepM * 1.15f;
                    float roll = Rand();
                    if (innerCbd)
                    {
                        // Inner CBD Belt (hugging Ring-Wall Parkway): Glass skyscrapers, commercial malls & dense Xi'an blocks
                        if (roll < .26f) kind = TownArchitecture.ModernBlockKind.CbdTwinTowers;
                        else if (roll < .44f) kind = TownArchitecture.ModernBlockKind.CbdSpireComplex;
                        else if (roll < .64f) kind = TownArchitecture.ModernBlockKind.CommercialMall;
                        else if (roll < .84f) kind = TownArchitecture.ModernBlockKind.MidRiseUrbanGrid;
                        else kind = TownArchitecture.ModernBlockKind.ResidentialTowers;
                    }
                    else
                    {
                        // Outer Metropolis Districts: Iconic Chinese parallel residential slab compounds, high-rise towers, malls & grids
                        if (roll < .36f) kind = TownArchitecture.ModernBlockKind.ResidentialSlabs;
                        else if (roll < .58f) kind = TownArchitecture.ModernBlockKind.ResidentialTowers;
                        else if (roll < .76f) kind = TownArchitecture.ModernBlockKind.MidRiseUrbanGrid;
                        else if (roll < .88f) kind = TownArchitecture.ModernBlockKind.CommercialMall;
                        else kind = TownArchitecture.ModernBlockKind.CbdTwinTowers;
                    }
                }

                // Slight height/aspect fit: keep exact X/Z footprint flush to the sidewalks, vertical scale proportional
                float sx = innerW / BlockUnitSize;
                float sz = innerH / BlockUnitSize;
                float sy = Mathf.Clamp((sx + sz) * .5f * (.92f + Rand() * .22f), .75f, 1.25f);
                // Rotate orthogonal 90° multiples only (keeps every building strictly N-S / E-W aligned like Google Earth!)
                int qRot = kind == TownArchitecture.ModernBlockKind.ResidentialSlabs ? (Rand() < .82f ? 0 : 2)
                    : (int)(Rand() * 4f) & 3;
                // When rotating 90°/270°, swap sx & sz so the slab still fills the exact cell rectangle flush
                if ((qRot & 1) != 0) { float tmp = sx; sx = sz; sz = tmp; }

                var pos = new Vector2((xMin + xMax) * .5f, (zMin + zMax) * .5f);
                var loc = site.Offset(pos);
                var up = PlanetCoordinateSystem.SurfaceNormal(loc);
                blocks.Add(new SuperblockNode
                {
                    Root = TownDemoView.Child(sprawlRoot, $"街区_{ix}_{iz}_{kind}"),
                    Location = loc,
                    Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                    Yaw = Quaternion.Euler(0f, qRot * 90f, 0f),
                    LocalScaleMul = new Vector3(sx, sy, sz),
                    Kind = kind
                });
                totalBuildings += TownArchitecture.ModernBlockBuildingCount(kind);
            }

            town.ModernSprawlBuildingCount = totalBuildings;
            town.ModernSprawlAreaSqM = activeAreaSqM;

            // 7) Populate Multi-Lane Urban & Ring-Expressway Traffic
            int vIdx = 0;
            float[] expressLanes = { .24f, .48f, .72f };
            for (int li = 0; li < streetLanes.Count && vIdx < 130; li++)
            {
                var lane = streetLanes[li];
                float spacing = lane.Express ? 14f : lane.MultiLane ? 17f : 20f;
                int maxPerLane = lane.Express ? 10 : lane.MultiLane ? 7 : 3;
                int perLane = Mathf.Clamp(Mathf.RoundToInt(lane.Length / spacing), 1, maxPerLane);
                bool allowBus = lane.HalfWidth >= 1.45f;
                for (int k = 0; k < perLane && vIdx < 130; k++)
                {
                    var kind = PickStreetVehicle(Rand(), allowBus);
                    float dir = (k & 1) == 0 ? 1f : -1f;
                    float dist = ((k + .25f + .5f * Rand()) / perLane) * lane.Length;
                    float side = lane.Express
                        ? expressLanes[(k >> 1) % expressLanes.Length]
                        : lane.HasRail
                            ? (((k >> 1) & 1) == 0 ? .52f : .72f)
                            : lane.MultiLane
                                ? (((k >> 1) & 1) == 0 ? .28f : .56f)
                                : .42f;
                    vehicles.Add(new Vehicle
                    {
                        Root = MakeVehicle(vehiclesRoot, kind, vIdx++),
                        Lane = li,
                        Dist = Mathf.Clamp(dist, 1.6f, lane.Length - 1.6f),
                        Dir = dir,
                        Speed = (kind == TownArchitecture.ModernVehicle.Bus ? 3.2f : 4.4f + Rand() * 2.2f)
                                * (lane.Express ? 1.85f : lane.MultiLane ? 1.30f : 1f),
                        Side = side
                    });
                }
            }

            // 8) 2-Car Articulated Light-Rail Trams (12.1m long) along the cardinal Light-Rail boulevards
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
            blocks.Clear();
            streetLanes.Clear();
            railLanes.Clear();
            vehicles.Clear();
            trams.Clear();
            totalBuildings = 0;
            hasExpressway = false;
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
