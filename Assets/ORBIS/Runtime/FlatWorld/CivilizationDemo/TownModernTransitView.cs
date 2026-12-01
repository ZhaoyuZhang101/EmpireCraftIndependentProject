using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// 100-Metropolis Google-Earth Urban Morphology & Transit Layer (百城基准多圈层现代大都市 · 文化分型 · 集聚CBD · 工业物流带 · 渐变城郊):
    ///   - Calibrated against 100 global metropolises (Google Earth imagery of Xi'an, Beijing, Tokyo, Paris, Barcelona,
    ///     Chicago, London, Shanghai, Dubai & Mexico City + UN-Habitat land-use benchmarks):
    ///       * Culture-aware urban fabric (East Asian parallel residential slabs, European Haussmann/Eixample courtyard
    ///         perimeter blocks, North American tight CBD + lawn suburbs, Global South / MENA dense warm fabric)
    ///       * Concentrated skyline CBD cluster (12–16% in one coherent sector, NOT skyscrapers sprinkled everywhere)
    ///       * Civic landmarks (orange-track City Stadium, University/Hospital Civic Campus, 2 formal lake City Parks)
    ///       * 4-tier road hierarchy (6-lane Ring Expressway around Rings 1–3 -> Grand Cardinal Light-Rail Boulevards
    ///         -> Primary Arterials -> calm Secondary Urban Collector streets with ZERO yellow stripes)
    ///       * Rail/highway-hugging bright-white & blue-roof Industrial/Logistics Park belt
    ///       * Feathered low-rise green-lawn Suburban Townhouse & Suburban Green Edge fringe OUTSIDE the Ring Expressway,
    ///         dissolving organically into open countryside with zero abrupt rectangular cliff
    ///       * Wide paved concrete sidewalks + strict vehicle lane separation (|x| <= 0.58) so pedestrians walk strictly on sidewalks
    /// </summary>
    internal sealed class TownModernTransitView : IDisposable
    {
        enum UrbanArchetype { EastAsian, European, American, GlobalSouthMena }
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

        sealed class IntersectionNode
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector3 ScaleMul;
            public byte ArmMask;
            public bool RailNS, RailEW;
            public GameObject Compact, Detailed;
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
        Transform root, roadsRoot, intersectionsRoot, sprawlRoot, vehiclesRoot, tramRoot;
        Transform oldTownApron;
        Vector3 oldTownApronScale;
        int oldTownApronRev = -1;
        readonly List<TownMapRoad> roads = new List<TownMapRoad>();
        readonly List<SuperblockNode> blocks = new List<SuperblockNode>();
        readonly List<IntersectionNode> intersections = new List<IntersectionNode>();
        readonly List<Vector2[]> ringExpresswayPolys = new List<Vector2[]>();
        readonly List<Lane> streetLanes = new List<Lane>();
        readonly List<Lane> railLanes = new List<Lane>();
        readonly List<Vehicle> vehicles = new List<Vehicle>();
        readonly List<Tram> trams = new List<Tram>();
        internal readonly List<(Vector2[] Points, float HalfWidth, TownDistrict District)> SidewalkBoulevards =
            new List<(Vector2[], float, TownDistrict)>();
        internal int BuiltTopologyRevision { get; private set; }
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
            var frame = parent.localToWorldMatrix;
            if (lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas)
            {
                for (int i = 0; i < blocks.Count; i++) blocks[i].SurfaceRevision = -1;
                for (int i = 0; i < intersections.Count; i++) intersections[i].SurfaceRevision = -1;
                oldTownApronRev = -1;
                lastChart = nav;
                lastFrame = frame;
            }
            if (oldTownApron)
            {
                // Use rich textured TownGroundPaving up close (detailed), and octagonal impervious apron at regional zoom!
                bool showApron = !detailed;
                if (showApron && oldTownApronRev != nav.TownSurfaceRevision)
                {
                    bool apronPlaced = TownDemoView.Place(oldTownApron, nav, site.Location, site.Scale);
                    if (apronPlaced) oldTownApron.localScale = oldTownApronScale * site.Scale;
                    showApron = apronPlaced;
                    oldTownApronRev = nav.TownSurfaceRevision;
                }
                if (oldTownApron.gameObject.activeSelf != showApron) oldTownApron.gameObject.SetActive(showApron);
            }
            for (int i = 0; i < intersections.Count; i++)
            {
                var j = intersections[i];
                if (j.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    j.Placed = TownDemoView.Place(j.Root, nav, j.Location, site.Scale);
                    if (j.Placed) j.Root.localScale = j.ScaleMul * site.Scale;
                    j.SurfaceRevision = nav.TownSurfaceRevision;
                }
                if (j.Root.gameObject.activeSelf != j.Placed) j.Root.gameObject.SetActive(j.Placed);
                if (!j.Placed) continue;
                if (!detailed && !j.Compact)
                {
                    j.Compact = TownArchitecture.ModernIntersectionObject(j.Root, j.ArmMask, j.RailNS, j.RailEW, simplified: true);
                    TownArchitecture.SetRegionBlend(j.Compact, 1f);
                }
                if (detailed && !j.Detailed)
                    j.Detailed = TownArchitecture.ModernIntersectionObject(j.Root, j.ArmMask, j.RailNS, j.RailEW, simplified: false);
                Show(j.Compact, !detailed);
                Show(j.Detailed, detailed);
            }
            if (blocks.Count == 0) return;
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

        static UrbanArchetype DetectArchetype(TownSite s, out string label)
        {
            string fam = ((s?.ArchitectureFamily ?? "") + " " + (s?.Family ?? "")).ToLowerInvariant();
            if (fam.Contains("euro") || fam.Contains("roman") || fam.Contains("greek") || fam.Contains("latin") ||
                fam.Contains("french") || fam.Contains("german") || fam.Contains("english") || fam.Contains("brit") ||
                fam.Contains("slav") || fam.Contains("russ") || fam.Contains("nord") || fam.Contains("celt") ||
                fam.Contains("medit") || fam.Contains("byzant") || fam.Contains("span") || fam.Contains("ital"))
            {
                label = "欧陆围合街区";
                return UrbanArchetype.European;
            }
            if (fam.Contains("americ") || fam.Contains("colon") || fam.Contains("newworld"))
            {
                label = "北美网格都市";
                return UrbanArchetype.American;
            }
            if (fam.Contains("arab") || fam.Contains("islam") || fam.Contains("pers") || fam.Contains("turk") ||
                fam.Contains("ottom") || fam.Contains("egypt") || fam.Contains("afric") || fam.Contains("india") ||
                fam.Contains("meso") || fam.Contains("maya") || fam.Contains("aztec") || fam.Contains("inca") ||
                fam.Contains("middle") || fam.Contains("desert"))
            {
                label = "轴线庭院都市";
                return UrbanArchetype.GlobalSouthMena;
            }
            label = "东亚超级街区";
            return UrbanArchetype.EastAsian;
        }

        void Rebuild()
        {
            ClearAll();
            builtRevision = town.UrbanLayoutRevision;
            builtNeighborRev = town.NeighborRevision;
            BuiltTopologyRevision++;
            var archetype = DetectArchetype(site, out string archetypeLabel);
            town.ModernArchetypeLabel = archetypeLabel;

            root = TownDemoView.Child(parent, "现代都市多圈层街区与交通");
            roadsRoot = TownDemoView.Child(root, "四级现代路网");
            intersectionsRoot = TownDemoView.Child(root, "现代路口与斑马线");
            sprawlRoot = TownDemoView.Child(root, "百城分型街区群");
            vehiclesRoot = TownDemoView.Child(root, "车流");

            // 1) Inner widened historic streets (for downtown car & bus flow, strictly inside asphalt carriageway |x| <= 0.56)
            var streets = town.ActiveCrowdStreets();
            var innerSegs = new List<(Vector2 a, Vector2 b, float hw)>(32);
            for (int i = 0; i < streets.Length; i++)
            {
                var st = streets[i];
                if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Use == TownDistrict.Farming ||
                    st.Use == TownDistrict.Outside || st.Points.Length < 2) continue;
                float modernMul = i < town.Streets.Length ? 2.00f : 1.65f;
                float hw = st.HalfWidth * modernMul;
                var lane = MakeLane(st.Points, hw, false);
                if (lane != null) streetLanes.Add(lane);
                for (int k = 1; k < st.Points.Length; k++)
                    innerSegs.Add((st.Points[k - 1], st.Points[k], hw));
            }
            // Place clean asphalt + 4-way zebra crosswalk intersection decks at inner downtown crossings so perpendicular
            // concrete sidewalks NEVER slice across the middle of asphalt carriageways!
            var innerJunctions = new List<(Vector2 pos, float hwX, float hwZ, byte mask)>();
            for (int i = 0; i < innerSegs.Count; i++)
            {
                var s1 = innerSegs[i];
                Vector2 segDir1 = s1.b - s1.a;
                if (segDir1.sqrMagnitude < .25f) continue;
                bool h1 = Mathf.Abs(segDir1.x) >= Mathf.Abs(segDir1.y);
                for (int j = i + 1; j < innerSegs.Count; j++)
                {
                    var s2 = innerSegs[j];
                    Vector2 segDir2 = s2.b - s2.a;
                    if (segDir2.sqrMagnitude < .25f) continue;
                    bool h2 = Mathf.Abs(segDir2.x) >= Mathf.Abs(segDir2.y);
                    if (h1 == h2) continue;
                    if (!TrySegmentCross(s1.a, s1.b, s2.a, s2.b, out var hit)) continue;
                    float hwH = h1 ? s1.hw : s2.hw;
                    float hwV = h1 ? s2.hw : s1.hw;
                    bool dup = false;
                    for (int q = 0; q < innerJunctions.Count; q++)
                        if ((innerJunctions[q].pos - hit).sqrMagnitude < 4.0f) { dup = true; break; }
                    if (dup) continue;
                    var hs = h1 ? s1 : s2;
                    var vs = h1 ? s2 : s1;
                    byte mask = 0;
                    if (Mathf.Max(vs.a.y, vs.b.y) > hit.y + .7f) mask |= 1; // North
                    if (Mathf.Min(vs.a.y, vs.b.y) < hit.y - .7f) mask |= 2; // South
                    if (Mathf.Max(hs.a.x, hs.b.x) > hit.x + .7f) mask |= 4; // East
                    if (Mathf.Min(hs.a.x, hs.b.x) < hit.x - .7f) mask |= 8; // West
                    if (mask != 0) innerJunctions.Add((hit, hwV, hwH, mask));
                }
            }
            for (int i = 0; i < innerJunctions.Count; i++)
            {
                var jj = innerJunctions[i];
                intersections.Add(new IntersectionNode
                {
                    Root = TownDemoView.Child(intersectionsRoot, $"老城路口_{i}"),
                    Location = site.Offset(jj.pos),
                    ScaleMul = new Vector3(jj.hwX, 1f, jj.hwZ),
                    ArmMask = jj.mask
                });
            }

            // 2) Construct a 5-ring non-uniform orthogonal metropolis grid around the preserved ancient city walls:
            //    Rings 1..3 (19.5m -> 21.0m -> 22.0m) = Mature Urban Built-Up Core encircled by the smooth Ring Expressway;
            //    Ring 4 (22.5m, OUTSIDE the Ring Expressway) = Connected Feathered Low-Rise Suburban Fringe & Rail-Side Industrial Belt!
            float wallE = town.UrbanExpansionTier >= 2 ? 41.5f : town.UrbanExpansionTier == 1 ? 29.5f : 17.5f;
            float wallN = town.UrbanExpansionTier >= 2 ? 31.5f : town.UrbanExpansionTier == 1 ? 22.0f : 13.0f;
            // Impervious weathered stone/concrete ground apron inside the ancient walls (y=0.02m, strictly beneath roads!)
            // so even from 45km Google-Earth altitude the historic core reads as dense city fabric framed by a green moat park.
            oldTownApron = TownDemoView.Child(root, "老城硬化底盘");
            TownArchitecture.ModernOldTownGroundObject(oldTownApron);
            oldTownApronScale = new Vector3(wallE - .8f, 1f, wallN - .8f);
            oldTownApronRev = -1;
            float ringE = wallE + 4.5f;
            float ringN = wallN + 4.5f;
            const float d1 = 19.5f, d2 = 21.0f, d3 = 22.0f, d4 = 22.5f;
            float r1E = ringE + d1, r2E = r1E + d2, r3E = r2E + d3, r4E = r3E + d4;
            float r1N = ringN + d1, r2N = r1N + d2, r3N = r2N + d3, r4N = r3N + d4;

            PrecomputeOuterReach(wallE, wallN);

            var xs = new[] { -r4E, -r3E, -r2E, -r1E, -ringE, -ringE * .5f, 0f, ringE * .5f, ringE, r1E, r2E, r3E, r4E };
            var zs = new[] { -r4N, -r3N, -r2N, -r1N, -ringN, -ringN * .5f, 0f, ringN * .5f, ringN, r1N, r2N, r3N, r4N };
            int nx = xs.Length - 1, nz = zs.Length - 1;
            const int innerX0 = 4, innerX1 = 8; // xs[4] = -ringE .. xs[8] = +ringE
            const int innerZ0 = 4, innerZ1 = 8; // zs[4] = -ringN .. zs[8] = +ringN

            bool IsInsideWallBox(int ix, int iz) => ix >= innerX0 && ix < innerX1 && iz >= innerZ0 && iz < innerZ1;
            int RingDepth(int ix, int iz)
            {
                int dx = ix < innerX0 ? innerX0 - ix : (ix >= innerX1 ? ix - innerX1 + 1 : 0);
                int dz = iz < innerZ0 ? innerZ0 - iz : (iz >= innerZ1 ? iz - innerZ1 + 1 : 0);
                return Math.Max(dx, dz);
            }

            // 3) Evaluate dry, near-bank, neighbour-clear cells split into:
            //    zone=1 (Mature Core Urban inside Ring Expressway) vs zone=2 (Feathered Suburban/Industrial Fringe outside Ring Expressway)
            int maturity = town.ModernMaturity;
            int coreMaxRing = maturity >= 2 ? 3 : maturity == 1 ? 2 : 1;
            var cellZone = new byte[nx, nz]; // 0 = empty, 1 = core urban, 2 = outer suburban/industrial fringe
            float activeAreaSqM = 0f;
            var coreCells = new List<(int ix, int iz, float dist, Vector2 center, int ring)>(56);
            var fringeCells = new List<(int ix, int iz, float dist, Vector2 center, int ring)>(36);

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
                float reach = OuterReachAt(center);
                if (dist > reach + 3f) continue;
                if (!IsCellDry(center, cw * .36f, ch * .36f) || !ClearOfNeighbors(center, 34f)) continue;

                int ring = RingDepth(ix, iz);
                // Keep mature dense core inside Ring Expressway (~82% of reach & ring <= coreMaxRing);
                // everything beyond forms the organic feathered low-rise suburban & industrial fringe!
                bool isCore = ring <= coreMaxRing && dist <= reach * .83f + 4f;
                if (!isCore)
                {
                    // Feathered organic edge: drop ~20% of isolated extreme diagonal corner cells (except along cardinal highway ribbons)
                    bool onHighwayRibbon = Mathf.Abs(cx) <= ringE * .75f || Mathf.Abs(cz) <= ringN * .75f;
                    uint chash = unchecked((uint)(ix * 73856093 ^ iz * 19349663 ^ site.Key * 83492791));
                    if (!onHighwayRibbon && ring >= 4 && (chash % 5u) == 0u) continue;
                }
                cellZone[ix, iz] = isCore ? (byte)1 : (byte)2;
                activeAreaSqM += cw * ch;
                if (isCore) coreCells.Add((ix, iz, dist, center, ring));
                else fringeCells.Add((ix, iz, dist, center, ring));
            }

            // Guarantee at least a few outer fringe cells exist on mature metropolises when dry land allows
            if (fringeCells.Count == 0 && coreCells.Count >= 14)
            {
                coreCells.Sort((p, q) => q.dist.CompareTo(p.dist));
                int convert = Math.Min(6, coreCells.Count / 4);
                for (int i = 0; i < convert; i++)
                {
                    var c = coreCells[i];
                    cellZone[c.ix, c.iz] = 2;
                    fringeCells.Add(c);
                }
                coreCells.RemoveRange(0, convert);
            }

            // Prune any disconnected floating fringe islands so outer suburban blocks always attach organically to the city!
            var connected = new bool[nx, nz];
            var bfs = new Queue<(int x, int z)>();
            for (int i = 0; i < coreCells.Count; i++)
            {
                connected[coreCells[i].ix, coreCells[i].iz] = true;
                bfs.Enqueue((coreCells[i].ix, coreCells[i].iz));
            }
            int[] ox = { 1, -1, 0, 0 }, oz = { 0, 0, 1, -1 };
            while (bfs.Count > 0)
            {
                var (cx0, cz0) = bfs.Dequeue();
                for (int d = 0; d < 4; d++)
                {
                    int nx0 = cx0 + ox[d], nz0 = cz0 + oz[d];
                    if (nx0 < 0 || nx0 >= nx || nz0 < 0 || nz0 >= nz || connected[nx0, nz0] || cellZone[nx0, nz0] == 0) continue;
                    connected[nx0, nz0] = true;
                    bfs.Enqueue((nx0, nz0));
                }
            }
            for (int i = fringeCells.Count - 1; i >= 0; i--)
            {
                var c = fringeCells[i];
                if (!connected[c.ix, c.iz])
                {
                    cellZone[c.ix, c.iz] = 0;
                    fringeCells.RemoveAt(i);
                }
            }

            // 4) 4-Tier Google-Earth Visual Road Hierarchy:
            //    0 = absent
            //    1 = Secondary Urban Collector & Suburban Street (UrbanCollector, 2.05m hw — calm gray asphalt, NO yellow stripes!)
            //    2 = Primary Urban Arterial & Ring-Wall Parkway (CityAsphalt, 2.95m hw — pale sidewalks + clean intersections)
            //    3 = Grand Cardinal Light-Rail Boulevard (CityAsphalt, 4.10m hw + LightRail median OUTSIDE ancient walls!)
            //    + Separate Smooth Rounded 6-Lane Ring Expressway Beltway (Expressway, 4.35m hw — ZERO 90-degree stair-step zig-zags!)
            var hEdge = new byte[nx, nz + 1];
            var vEdge = new byte[nx + 1, nz];
            bool IsCoreOrWall(int ix, int iz) =>
                ix >= 0 && ix < nx && iz >= 0 && iz < nz && (cellZone[ix, iz] == 1 || IsInsideWallBox(ix, iz));

            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz <= nz; iz++)
            {
                byte zBelow = iz > 0 ? cellZone[ix, iz - 1] : (byte)0;
                byte zAbove = iz < nz ? cellZone[ix, iz] : (byte)0;
                bool wBelow = iz > 0 && IsInsideWallBox(ix, iz - 1);
                bool wAbove = iz < nz && IsInsideWallBox(ix, iz);
                if (zBelow == 0 && zAbove == 0) continue;
                var mid = new Vector2((xs[ix] + xs[ix + 1]) * .5f, zs[iz]);
                if (!IsDry(mid)) continue;
                bool touchesCore = zBelow == 1 || zAbove == 1;
                bool isMainAxis = Mathf.Abs(zs[iz]) < .1f;
                // Do not draw a hard closed road border along the outermost countryside-facing edge of Ring-4 suburban fringe blocks!
                if (!touchesCore && !isMainAxis && (zBelow == 0 || zAbove == 0)) continue;
                bool isWallRing = (wBelow && zAbove > 0) || (wAbove && zBelow > 0);
                bool isCorePerimeter = (zBelow == 1 && !IsCoreOrWall(ix, iz)) || (zAbove == 1 && !IsCoreOrWall(ix, iz - 1));
                bool isPrimaryGrid = touchesCore && (iz == 2 || iz == 10);
                hEdge[ix, iz] = (isMainAxis && touchesCore) ? (byte)3
                    : (isWallRing || isPrimaryGrid || isMainAxis || isCorePerimeter) ? (byte)2
                    : (byte)1;
            }
            for (int ix = 0; ix <= nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                byte zLeft = ix > 0 ? cellZone[ix - 1, iz] : (byte)0;
                byte zRight = ix < nx ? cellZone[ix, iz] : (byte)0;
                bool wLeft = ix > 0 && IsInsideWallBox(ix - 1, iz);
                bool wRight = ix < nx && IsInsideWallBox(ix, iz);
                if (zLeft == 0 && zRight == 0) continue;
                var mid = new Vector2(xs[ix], (zs[iz] + zs[iz + 1]) * .5f);
                if (!IsDry(mid)) continue;
                bool touchesCore = zLeft == 1 || zRight == 1;
                bool isMainAxis = Mathf.Abs(xs[ix]) < .1f;
                if (!touchesCore && !isMainAxis && (zLeft == 0 || zRight == 0)) continue;
                bool isWallRing = (wLeft && zRight > 0) || (wRight && zLeft > 0);
                bool isCorePerimeter = (zLeft == 1 && !IsCoreOrWall(ix, iz)) || (zRight == 1 && !IsCoreOrWall(ix - 1, iz));
                bool isPrimaryGrid = touchesCore && (ix == 2 || ix == 10);
                vEdge[ix, iz] = (isMainAxis && touchesCore) ? (byte)3
                    : (isWallRing || isPrimaryGrid || isMainAxis || isCorePerimeter) ? (byte)2
                    : (byte)1;
            }

            static float EdgeHalfWidth(byte kind) => kind switch
            {
                4 => 4.35f, // 6-lane Smooth Ring Expressway Beltway (8.7m wide)
                3 => 4.10f, // Grand Cardinal Light-Rail Boulevard (8.2m wide)
                2 => 2.95f, // Ring-Wall Parkway & Primary Urban Arterial (5.9m wide)
                1 => 2.05f, // Secondary Collector & Suburban Neighborhood Street (4.1m wide)
                _ => 0f
            };

            // 5) Emit merged collinear horizontal & vertical road strips + collect outer pedestrian sidewalk boulevards
            void EmitRoadRun(Vector2 a, Vector2 b, byte kind)
            {
                float hw = EdgeHalfWidth(kind);
                var dir = (b - a).normalized;
                float ext = hw * .45f;
                var aExt = IsDry(a - dir * ext) ? a - dir * ext : a;
                var bExt = IsDry(b + dir * ext) ? b + dir * ext : b;
                var pts = new[] { aExt, Vector2.Lerp(a, b, .5f), bExt };
                var style = kind >= 2 ? TownMapRoad.SurfaceStyle.CityAsphalt : TownMapRoad.SurfaceStyle.UrbanCollector;
                AddRoad(pts, hw, style, queueOffset: 0);
                var lane = MakeLane(new[] { a, b }, hw, loop: false, checkDry: true, multiLane: hw >= 2.8f, express: false);
                if (lane == null) return;
                if (kind == 3 && lane.Length >= 18f && railLanes.Count < 4)
                {
                    // Trim LightRail cleanly OUTSIDE the Ring-Wall Parkway so tram tracks NEVER poke into ancient gatehouses!
                    Vector2 ra = a, rb = b;
                    bool horizontal = Mathf.Abs(dir.x) > Mathf.Abs(dir.y);
                    float wallLimit = horizontal ? ringE + 2.6f : ringN + 2.6f;
                    if (horizontal)
                    {
                        if (Mathf.Abs(ra.x) < wallLimit) ra.x = Mathf.Sign(rb.x) * wallLimit;
                        if (Mathf.Abs(rb.x) < wallLimit) rb.x = Mathf.Sign(ra.x) * wallLimit;
                    }
                    else
                    {
                        if (Mathf.Abs(ra.y) < wallLimit) ra.y = Mathf.Sign(rb.y) * wallLimit;
                        if (Mathf.Abs(rb.y) < wallLimit) rb.y = Mathf.Sign(ra.y) * wallLimit;
                    }
                    if (Vector2.Distance(ra, rb) >= 14f)
                    {
                        lane.HasRail = true;
                        AddRoad(new[] { ra, Vector2.Lerp(ra, rb, .5f), rb }, 1.05f, TownMapRoad.SurfaceStyle.LightRail, queueOffset: 2);
                        railLanes.Add(MakeLane(new[] { ra, rb }, 1.05f, loop: false, checkDry: true));
                    }
                }
                streetLanes.Add(lane);
                // Register walkable inner/mid-ring boulevards & collectors for sidewalk pedestrians
                if (SidewalkBoulevards.Count < 14 && lane.Length >= 16f &&
                    Vector2.Lerp(a, b, .5f).magnitude <= Mathf.Max(r2E, r2N) + 8f)
                {
                    SidewalkBoulevards.Add((new[] { a, b }, hw, kind >= 2 ? TownDistrict.Trade : TownDistrict.Housing));
                }
            }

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

            // 5B) Place clean weathered-asphalt + 4-way zebra crosswalk Intersection Decks at EVERY orthogonal grid crossing!
            for (int ix = 0; ix <= nx; ix++)
            for (int iz = 0; iz <= nz; iz++)
            {
                byte kS = iz > 0 ? vEdge[ix, iz - 1] : (byte)0;
                byte kN = iz < nz ? vEdge[ix, iz] : (byte)0;
                byte kW = ix > 0 ? hEdge[ix - 1, iz] : (byte)0;
                byte kE = ix < nx ? hEdge[ix, iz] : (byte)0;
                bool hasV = kN > 0 || kS > 0;
                bool hasH = kE > 0 || kW > 0;
                if (!hasV || !hasH) continue;
                var pos = new Vector2(xs[ix], zs[iz]);
                if (!IsDry(pos)) continue;
                byte mask = 0;
                if (kN > 0) mask |= 1;
                if (kS > 0) mask |= 2;
                if (kE > 0) mask |= 4;
                if (kW > 0) mask |= 8;
                // Open the inward gate-connector arm at all 4 cardinal ancient gate junctions so NO white curb blocks the gate!
                if (Mathf.Abs(pos.y) < .1f && Mathf.Abs(pos.x + ringE) < .5f) mask |= 4; // West gate opens East into city
                if (Mathf.Abs(pos.y) < .1f && Mathf.Abs(pos.x - ringE) < .5f) mask |= 8; // East gate opens West into city
                if (Mathf.Abs(pos.x) < .1f && Mathf.Abs(pos.y + ringN) < .5f) mask |= 1; // South gate opens North into city
                if (Mathf.Abs(pos.x) < .1f && Mathf.Abs(pos.y - ringN) < .5f) mask |= 2; // North gate opens South into city
                float hwV = EdgeHalfWidth(Math.Max(kN, kS));
                float hwH = EdgeHalfWidth(Math.Max(kE, kW));
                bool railNS = (kN == 3 || kS == 3) && Mathf.Abs(pos.y) > ringN + 1.5f;
                bool railEW = (kE == 3 || kW == 3) && Mathf.Abs(pos.x) > ringE + 1.5f;
                intersections.Add(new IntersectionNode
                {
                    Root = TownDemoView.Child(intersectionsRoot, $"路口_{ix}_{iz}"),
                    Location = site.Offset(pos),
                    ScaleMul = new Vector3(hwV, 1f, hwH),
                    ArmMask = mask,
                    RailNS = railNS,
                    RailEW = railEW
                });
            }

            // 5C) Smooth Sweeping Rounded Ring Expressway Beltway (Beijing/Xi'an/Paris/Moscow Ring Expressway — ZERO 90-degree zig-zags!)
            EmitSmoothRingExpressway(coreCells, wallE, wallN, ringE, ringN);

            // Clean connectors from the 4 preserved ancient gates out to the Ring-Wall Parkway
            var gateConnectors = new[]
            {
                (new Vector2(0f, wallN - 1f), new Vector2(0f, ringN)),
                (new Vector2(0f, -wallN + 1f), new Vector2(0f, -ringN)),
                (new Vector2(wallE - 1f, 0f), new Vector2(ringE, 0f)),
                (new Vector2(-wallE + 1f, 0f), new Vector2(-ringE, 0f))
            };
            foreach (var (ga, gb) in gateConnectors)
                if (IsDry(gb)) AddRoad(new[] { ga, gb }, 2.95f, TownMapRoad.SurfaceStyle.CityAsphalt);

            // 6) Assign 100-Metropolis Functional Zoning:
            //    - Concentrated CBD cluster (~14–16% of core cells in ONE coherent skyline sector beside the historic walls)
            //    - Dedicated Civic Landmarks (CityStadium, CivicCampus, 2 CityParks)
            //    - Rail/Highway-Corridor Industrial & Logistics Belt (bright-white & blue warehouse roofs)
            //    - Culture-aware Mature Urban Fabric (EastAsian slabs / European courtyards / American grid / GlobalSouth)
            //    - Feathered Low-Rise Green-Lawn Suburban Fringe OUTSIDE the Ring Expressway
            coreCells.Sort((p, q) => p.dist.CompareTo(q.dist));
            fringeCells.Sort((p, q) => p.dist.CompareTo(q.dist));

            // Compute coherent CBD focal anchor from the inner-ring dry urban centroid
            Vector2 cbdSum = Vector2.zero;
            int cbdSamples = 0;
            for (int i = 0; i < coreCells.Count; i++)
                if (coreCells[i].ring == 1) { cbdSum += coreCells[i].center; cbdSamples++; }
            Vector2 cbdDir = cbdSamples > 0 && cbdSum.sqrMagnitude > 1f
                ? cbdSum.normalized
                : new Vector2(-.55f, -.83f).normalized;
            // For European historic cores (Paris La Défense / London Canary Wharf), offset CBD slightly outward into Ring 2!
            float cbdIdealDist = archetype == UrbanArchetype.European
                ? Mathf.Max(ringE, ringN) + d1 + d2 * .55f
                : Mathf.Max(ringE, ringN) + d1 * .55f;
            Vector2 cbdFocus = cbdDir * cbdIdealDist;

            // Rank core cells for CBD cluster membership (top ~15%, tight coherent group of 3..7 blocks)
            var cbdRanked = new List<(int idx, float score)>(coreCells.Count);
            for (int i = 0; i < coreCells.Count; i++)
            {
                var c = coreCells[i];
                if (c.ring > 2) continue;
                float align = Vector2.Dot(c.center.normalized, cbdDir);
                float distToFocus = Vector2.Distance(c.center, cbdFocus);
                cbdRanked.Add((i, distToFocus - align * 14f));
            }
            cbdRanked.Sort((a, b) => a.score.CompareTo(b.score));
            int cbdQuota = Mathf.Clamp(Mathf.RoundToInt(coreCells.Count * .15f), coreCells.Count >= 6 ? 2 : 1, 7);
            var cbdSet = new HashSet<int>();
            for (int i = 0; i < Math.Min(cbdQuota, cbdRanked.Count); i++) cbdSet.Add(cbdRanked[i].idx);

            // Pick 4 non-CBD Civic Landmarks spaced cleanly across the mature core
            int PickCivic(int preferRing, float minSep, List<Vector2> taken)
            {
                int best = -1;
                float bestScore = float.NegativeInfinity;
                for (int i = 0; i < coreCells.Count; i++)
                {
                    if (cbdSet.Contains(i)) continue;
                    var c = coreCells[i];
                    bool tooClose = false;
                    for (int t = 0; t < taken.Count; t++)
                        if ((c.center - taken[t]).sqrMagnitude < minSep * minSep) { tooClose = true; break; }
                    if (tooClose) continue;
                    float sc = (c.ring == preferRing ? 20f : 0f) - Mathf.Abs(c.ring - preferRing) * 8f + (i % 5) * .7f;
                    if (sc > bestScore) { bestScore = sc; best = i; }
                }
                if (best >= 0) taken.Add(coreCells[best].center);
                return best;
            }

            var civicTaken = new List<Vector2>(4);
            int stadiumIdx = coreCells.Count >= 7 ? PickCivic(2, 34f, civicTaken) : -1;
            int campusIdx = coreCells.Count >= 12 ? PickCivic(2, 38f, civicTaken) : -1;
            int parkIdxA = coreCells.Count >= 10 ? PickCivic(2, 36f, civicTaken) : -1;
            int parkIdxB = coreCells.Count >= 22 ? PickCivic(3, 38f, civicTaken) : -1;

            int cbdBlocks = 0, indBlocks = 0, subFringeBlocks = 0, civicParkBlocks = 0;
            totalBuildings = 0;

            void PlaceSuperblock(int ix, int iz, TownArchitecture.ModernBlockKind kind, float heightScale)
            {
                // Pad strictly outside the paved concrete sidewalks (|x| in [0.72, 0.985]) so zero buildings clip sidewalks!
                float padL = EdgeHalfWidth(vEdge[ix, iz]) * .98f;
                float padR = EdgeHalfWidth(vEdge[ix + 1, iz]) * .98f;
                float padB = EdgeHalfWidth(hEdge[ix, iz]) * .98f;
                float padT = EdgeHalfWidth(hEdge[ix, iz + 1]) * .98f;
                float xMin = xs[ix] + padL, xMax = xs[ix + 1] - padR;
                float zMin = zs[iz] + padB, zMax = zs[iz + 1] - padT;
                float innerW = xMax - xMin, innerH = zMax - zMin;
                if (innerW < 5.8f || innerH < 5.8f) return;

                float sx = innerW / BlockUnitSize;
                float sz = innerH / BlockUnitSize;
                float sy = Mathf.Clamp((sx + sz) * .5f * heightScale, .72f, 1.32f);
                int qRot = kind == TownArchitecture.ModernBlockKind.ResidentialSlabs ? (Rand() < .85f ? 0 : 2)
                    : kind == TownArchitecture.ModernBlockKind.IndustrialLogistics ? ((ix + iz) & 1) * 2
                    : (int)(Rand() * 4f) & 3;
                if ((qRot & 1) != 0) { float tmp = sx; sx = sz; sz = tmp; }

                var pos = new Vector2((xMin + xMax) * .5f, (zMin + zMax) * .5f);
                // Keep buildings 100% clear of the curved Ring Expressway right-of-way (hw = 4.35m)!
                // If the curved beltway cuts through a block, turn it into a slim green beltway park buffer or skip if deeply crossed.
                float beltDist = DistanceToRingExpressway(pos);
                float blockHalf = Mathf.Max(innerW, innerH) * .46f;
                if (beltDist < 5.2f) return;
                if (beltDist < blockHalf + 3.6f)
                {
                    // Shrink footprint cleanly inside the available clearance beside the curved highway!
                    float clearSpan = Mathf.Max(0f, (beltDist - 4.8f) * 1.85f);
                    if (clearSpan < 5.6f) return;
                    innerW = Mathf.Min(innerW, clearSpan);
                    innerH = Mathf.Min(innerH, clearSpan);
                    sx = innerW / BlockUnitSize;
                    sz = innerH / BlockUnitSize;
                    if (kind != TownArchitecture.ModernBlockKind.CityPark && kind != TownArchitecture.ModernBlockKind.SuburbanGreenEdge)
                        kind = TownArchitecture.ModernBlockKind.CityPark;
                }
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

            // Place Core Mature Urban Blocks (Rings 1..3 inside Ring Expressway)
            int maxCoreInd = Math.Max(2, coreCells.Count / 11);
            int coreIndCount = 0;
            for (int i = 0; i < coreCells.Count; i++)
            {
                var c = coreCells[i];
                TownArchitecture.ModernBlockKind kind;
                float hScale = .92f + Rand() * .16f;
                if (i == stadiumIdx) { kind = TownArchitecture.ModernBlockKind.CityStadium; civicParkBlocks++; }
                else if (i == campusIdx) { kind = TownArchitecture.ModernBlockKind.CivicCampus; civicParkBlocks++; }
                else if (i == parkIdxA || i == parkIdxB) { kind = TownArchitecture.ModernBlockKind.CityPark; civicParkBlocks++; }
                else if (cbdSet.Contains(i))
                {
                    // Concentrated CBD skyline peak (tallest near focus, flanked by malls & twin towers)
                    float r = Rand();
                    kind = cbdBlocks == 0 || r < .36f ? TownArchitecture.ModernBlockKind.CbdSpireComplex
                        : r < .80f ? TownArchitecture.ModernBlockKind.CbdTwinTowers
                        : TownArchitecture.ModernBlockKind.CommercialMall;
                    hScale = 1.08f + Rand() * .18f;
                    cbdBlocks++;
                }
                else if (c.ring >= 3 && coreIndCount < maxCoreInd &&
                         ((Mathf.Abs(c.center.x) < 46f && c.center.y < -ringN - d1) || c.center.x < -r2E))
                {
                    // Rail/highway-side industrial & logistics hub on outer urban ring
                    kind = TownArchitecture.ModernBlockKind.IndustrialLogistics;
                    coreIndCount++;
                    indBlocks++;
                }
                else
                {
                    // Culture-authentic inner & mid-ring residential / commercial fabric
                    float roll = Rand();
                    bool outerRing = c.ring >= 3;
                    hScale = outerRing ? (.82f + Rand() * .14f) : (.92f + Rand() * .16f);
                    kind = archetype switch
                    {
                        UrbanArchetype.European => roll < .54f ? TownArchitecture.ModernBlockKind.EuropeanCourtyard
                            : roll < .76f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                            : roll < .90f ? TownArchitecture.ModernBlockKind.CommercialMall
                            : TownArchitecture.ModernBlockKind.ResidentialTowers,
                        UrbanArchetype.American => outerRing
                            ? (roll < .42f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                                : roll < .74f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                                : TownArchitecture.ModernBlockKind.CommercialMall)
                            : (roll < .40f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                                : roll < .70f ? TownArchitecture.ModernBlockKind.ResidentialTowers
                                : TownArchitecture.ModernBlockKind.CommercialMall),
                        UrbanArchetype.GlobalSouthMena => roll < .42f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                            : roll < .72f ? TownArchitecture.ModernBlockKind.EuropeanCourtyard
                            : roll < .88f ? TownArchitecture.ModernBlockKind.CommercialMall
                            : TownArchitecture.ModernBlockKind.ResidentialSlabs,
                        _ => outerRing
                            ? (roll < .44f ? TownArchitecture.ModernBlockKind.ResidentialSlabs
                                : roll < .72f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                                : roll < .88f ? TownArchitecture.ModernBlockKind.ResidentialTowers
                                : TownArchitecture.ModernBlockKind.CommercialMall)
                            : (roll < .40f ? TownArchitecture.ModernBlockKind.ResidentialSlabs
                                : roll < .66f ? TownArchitecture.ModernBlockKind.ResidentialTowers
                                : roll < .86f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                                : TownArchitecture.ModernBlockKind.CommercialMall)
                    };
                }
                PlaceSuperblock(c.ix, c.iz, kind, hScale);
            }

            // Place Outer Feathered Suburban Fringe & Rail-Side Industrial Belt (OUTSIDE the Ring Expressway!)
            int fringeIndCap = Math.Max(2, fringeCells.Count / 4);
            int fringeInd = 0;
            for (int i = 0; i < fringeCells.Count; i++)
            {
                var c = fringeCells[i];
                // Count orthogonal urban/fringe neighbors to identify true outer perimeter cells for soft green feathering
                int adj = 0;
                if (c.ix > 0 && cellZone[c.ix - 1, c.iz] > 0) adj++;
                if (c.ix + 1 < nx && cellZone[c.ix + 1, c.iz] > 0) adj++;
                if (c.iz > 0 && cellZone[c.ix, c.iz - 1] > 0) adj++;
                if (c.iz + 1 < nz && cellZone[c.ix, c.iz + 1] > 0) adj++;

                bool nearTransitCorridor = (Mathf.Abs(c.center.x) < 52f && c.center.y < -ringN - d1)
                    || (Mathf.Abs(c.center.y) < 38f && c.center.x < -r2E);
                TownArchitecture.ModernBlockKind kind;
                if (nearTransitCorridor && fringeInd < fringeIndCap && (adj >= 2 || fringeInd == 0))
                {
                    kind = TownArchitecture.ModernBlockKind.IndustrialLogistics;
                    fringeInd++;
                    indBlocks++;
                }
                else if (adj <= 2 || Rand() < .36f)
                {
                    // Soft feathered rural edge (zero hard concrete box!)
                    kind = TownArchitecture.ModernBlockKind.SuburbanGreenEdge;
                    subFringeBlocks++;
                }
                else
                {
                    // Low-rise green-lawn pitched-roof suburban neighborhood
                    kind = Rand() < .86f
                        ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                        : TownArchitecture.ModernBlockKind.CityPark;
                    if (kind == TownArchitecture.ModernBlockKind.CityPark) civicParkBlocks++;
                    else subFringeBlocks++;
                }
                PlaceSuperblock(c.ix, c.iz, kind, .88f + Rand() * .14f);
            }

            town.ModernSprawlBuildingCount = totalBuildings;
            town.ModernSprawlAreaSqM = activeAreaSqM;
            town.ModernCbdBlocks = cbdBlocks;
            town.ModernIndustrialBlocks = indBlocks;
            town.ModernSuburbanFringeBlocks = subFringeBlocks;
            town.ModernCivicParkBlocks = civicParkBlocks;

            // 7) Populate Multi-Lane Urban & Ring-Expressway Traffic (strictly inside asphalt lanes |x| <= 0.56, well clear of sidewalks!)
            int vIdx = 0;
            float[] expressLanes = { .22f, .44f, .64f };
            for (int li = 0; li < streetLanes.Count && vIdx < 130; li++)
            {
                var lane = streetLanes[li];
                float spacing = lane.Express ? 14f : lane.MultiLane ? 17f : 22f;
                int maxPerLane = lane.Express ? 10 : lane.MultiLane ? 6 : 3;
                int perLane = Mathf.Clamp(Mathf.RoundToInt(lane.Length / spacing), 1, maxPerLane);
                bool allowBus = lane.HalfWidth >= 1.85f;
                for (int k = 0; k < perLane && vIdx < 130; k++)
                {
                    var kind = PickStreetVehicle(Rand(), allowBus);
                    float dir = (k & 1) == 0 ? 1f : -1f;
                    float dist = ((k + .25f + .5f * Rand()) / perLane) * lane.Length;
                    // Sidewalk starts at |x| = 0.72 (0.70 on collectors); keep every vehicle strictly inside <= 0.56!
                    float side = lane.Express
                        ? expressLanes[(k >> 1) % expressLanes.Length]
                        : lane.HasRail
                            ? (((k >> 1) & 1) == 0 ? .45f : .56f)
                            : lane.MultiLane
                                ? (((k >> 1) & 1) == 0 ? .24f : .48f)
                                : .36f;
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

        float DistanceToRingExpressway(Vector2 p)
        {
            float bestSq = float.PositiveInfinity;
            for (int r = 0; r < ringExpresswayPolys.Count; r++)
            {
                var pts = ringExpresswayPolys[r];
                for (int i = 1; i < pts.Length; i++)
                {
                    Vector2 a = pts[i - 1], ab = pts[i] - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                    float dSq = (p - a - ab * t).sqrMagnitude;
                    if (dSq < bestSq) bestSq = dSq;
                }
            }
            return float.IsPositiveInfinity(bestSq) ? float.PositiveInfinity : Mathf.Sqrt(bestSq);
        }

        void EmitSmoothRingExpressway(List<(int ix, int iz, float dist, Vector2 center, int ring)> coreCells,
            float wallE, float wallN, float ringE, float ringN)
        {
            if (coreCells.Count < 4) return;
            const int N = 56;
            const float hw = 4.35f;
            var radii = new float[N];
            var valid = new bool[N];
            float dTh = Mathf.PI * 2f / N;

            // Compute exact outer radial reach of core urban blocks in each compass sector
            // Strict angular half-width (perp <= 15m) prevents the beltway from extending open stubs past the last urban block!
            for (int i = 0; i < N; i++)
            {
                float th = i * dTh;
                var dir = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
                float rWall = 1f / Mathf.Sqrt((dir.x * dir.x) / (ringE * ringE) + (dir.y * dir.y) / (ringN * ringN));
                float maxProj = 0f;
                for (int c = 0; c < coreCells.Count; c++)
                {
                    var p = coreCells[c].center;
                    float proj = Vector2.Dot(p, dir);
                    if (proj <= rWall) continue;
                    float perp = Mathf.Abs(p.x * (-dir.y) + p.y * dir.x);
                    if (perp <= 15.5f && proj + 12.2f > maxProj) maxProj = proj + 12.2f;
                }
                if (maxProj < rWall + 14f) continue;
                float dryLimit = OuterReachAt(dir * maxProj);
                float r = Mathf.Min(maxProj, dryLimit - 2.0f);
                if (r >= rWall + 12f && IsDry(dir * r) && ClearOfNeighbors(dir * r, 32f))
                {
                    radii[i] = r;
                    valid[i] = true;
                }
            }

            // Smooth contiguous dry beltway arcs with 4 circular smoothing passes (silky curved corners, zero stair-steps!)
            var tmp = new float[N];
            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 0; i < N; i++)
                {
                    if (!valid[i]) { tmp[i] = radii[i]; continue; }
                    float sum = radii[i] * 2f, wSum = 2f;
                    int p1 = (i + N - 1) % N, n1 = (i + 1) % N;
                    if (valid[p1]) { sum += radii[p1]; wSum += 1f; }
                    if (valid[n1]) { sum += radii[n1]; wSum += 1f; }
                    tmp[i] = sum / wSum;
                }
                Array.Copy(tmp, radii, N);
            }

            // Extract contiguous dry arc(s) (or full closed beltway loop on inland cities!)
            bool allValid = true;
            for (int i = 0; i < N; i++) if (!valid[i]) { allValid = false; break; }
            if (allValid)
            {
                var pts = new Vector2[N + 1];
                for (int i = 0; i <= N; i++)
                {
                    int k = i % N;
                    float th = k * dTh;
                    pts[i] = new Vector2(Mathf.Cos(th) * radii[k], Mathf.Sin(th) * radii[k]);
                }
                ringExpresswayPolys.Add(pts);
                AddRoad(pts, hw, TownMapRoad.SurfaceStyle.Expressway, queueOffset: 1);
                var lane = MakeLane(pts, hw, loop: true, checkDry: true, multiLane: true, express: true);
                if (lane != null) streetLanes.Add(lane);
                hasExpressway = true;
                return;
            }

            // Coastal/river cities: emit each smooth contiguous dry beltway arc, trimmed cleanly inside the urban envelope
            int startBreak = 0;
            while (startBreak < N && valid[startBreak]) startBreak++;
            int cur = startBreak;
            for (int step = 0; step < N; )
            {
                while (step < N && !valid[cur % N]) { cur++; step++; }
                var arc = new List<Vector2>();
                while (step < N && valid[cur % N])
                {
                    int k = cur % N;
                    float th = k * dTh;
                    var pt = new Vector2(Mathf.Cos(th) * radii[k], Mathf.Sin(th) * radii[k]);
                    if (IsDry(pt)) arc.Add(pt);
                    cur++; step++;
                }
                // Trim 1 trailing sample off each open coastal arc tip if it projects beyond the actual northern/eastern block edge
                while (arc.Count > 5)
                {
                    var head = arc[0];
                    bool nearBlock = false;
                    for (int c = 0; c < coreCells.Count; c++)
                        if ((coreCells[c].center - head).sqrMagnitude <= 20f * 20f) { nearBlock = true; break; }
                    if (nearBlock) break;
                    arc.RemoveAt(0);
                }
                while (arc.Count > 5)
                {
                    var tail = arc[arc.Count - 1];
                    bool nearBlock = false;
                    for (int c = 0; c < coreCells.Count; c++)
                        if ((coreCells[c].center - tail).sqrMagnitude <= 20f * 20f) { nearBlock = true; break; }
                    if (nearBlock) break;
                    arc.RemoveAt(arc.Count - 1);
                }
                if (arc.Count >= 4)
                {
                    var pts = arc.ToArray();
                    ringExpresswayPolys.Add(pts);
                    AddRoad(pts, hw, TownMapRoad.SurfaceStyle.Expressway, queueOffset: 1);
                    var lane = MakeLane(pts, hw, loop: false, checkDry: true, multiLane: true, express: true);
                    if (lane != null) streetLanes.Add(lane);
                    hasExpressway = true;
                }
            }
        }

        static bool TrySegmentCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out Vector2 hit)
        {
            hit = default;
            Vector2 r = b - a, s = d - c;
            float denom = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(denom) < 1e-4f) return false;
            Vector2 qp = c - a;
            float t = (qp.x * s.y - qp.y * s.x) / denom;
            float u = (qp.x * r.y - qp.y * r.x) / denom;
            if (t < -.06f || t > 1.06f || u < -.06f || u > 1.06f) return false;
            hit = a + r * Mathf.Clamp01(t);
            return true;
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
            intersections.Clear();
            ringExpresswayPolys.Clear();
            streetLanes.Clear();
            railLanes.Clear();
            vehicles.Clear();
            trams.Clear();
            SidewalkBoulevards.Clear();
            totalBuildings = 0;
            hasExpressway = false;
            oldTownApron = null;
            oldTownApronRev = -1;
            lastChart = null;
            if (root)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = roadsRoot = intersectionsRoot = sprawlRoot = vehiclesRoot = tramRoot = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
        }
    }
}
