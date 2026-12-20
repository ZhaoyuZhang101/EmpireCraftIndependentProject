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
            public Vector2 LocalPos;
            public Vector3 Radial;
            public Quaternion Yaw;
            public Vector3 LocalScaleMul;
            public float PlotAreaSqM;
            public int BuildingCount;
            public float BuildWork;
            public TownArchitecture.ModernBlockKind Kind;
            public GameObject Compact, Detailed, Glow;
            public GameObject CraneBase, CraneBoom;
            public TownBuildingShadows.Caster Shadow;
            public int SurfaceRevision = -1;
            public float LastProgress = -1f;
            public bool Placed;
            public bool SimplifiedOnly;
        }

        sealed class ConstructionWorker
        {
            public HanTownVillager Actor;
            public GameObject Helmet;
            public Vector2 Pos;
            public Vector2 Facing;
            public int AssignedBlock = -1;
            public float WalkPhase;
            public float WorkAngle;
            public bool Walking;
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
        Transform root, roadsRoot, intersectionsRoot, sprawlRoot, vehiclesRoot, tramRoot, workersRoot;
        Transform oldTownApron;
        Vector3 oldTownApronScale;
        int oldTownApronRev = -1;
        readonly List<TownMapRoad> roads = new List<TownMapRoad>();
        readonly List<SuperblockNode> blocks = new List<SuperblockNode>();
        readonly List<IntersectionNode> intersections = new List<IntersectionNode>();
        readonly List<Lane> streetLanes = new List<Lane>();
        readonly List<Lane> railLanes = new List<Lane>();
        readonly List<Vehicle> vehicles = new List<Vehicle>();
        readonly List<Tram> trams = new List<Tram>();
        readonly List<ConstructionWorker> builders = new List<ConstructionWorker>();
        internal readonly List<(Vector2[] Points, float HalfWidth, TownDistrict District)> SidewalkBoulevards =
            new List<(Vector2[], float, TownDistrict)>();
        internal int BuiltTopologyRevision { get; private set; }
        int builtRevision = -1;
        int builtNeighborRev = -1;
        int builtCorridorRev = -1;
        int builtMaturity = -1;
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
            bool showMetropolis = detailed || (nav != null && nav.PixelsPerTile >= 18f);
            if (!showMetropolis)
            {
                if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }
            if (builtRevision != town.UrbanLayoutRevision || builtNeighborRev != town.NeighborRevision
                || builtCorridorRev != town.ExternalCorridorRevision || builtMaturity != town.ModernMaturity || !root) Rebuild();
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            foreach (var r in roads) r.Refresh(nav);

            RefreshSuperblocks(nav, detailed, shadows, running, dt);
            RefreshConstructionWorkers(nav, detailed, running, dt);

            if (vehiclesRoot && vehiclesRoot.gameObject.activeSelf != detailed) vehiclesRoot.gameObject.SetActive(detailed);
            if (tramRoot && tramRoot.gameObject.activeSelf != detailed) tramRoot.gameObject.SetActive(detailed);
            if (workersRoot && workersRoot.gameObject.activeSelf != detailed) workersRoot.gameObject.SetActive(detailed);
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

        void RefreshSuperblocks(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows, bool running, float dt)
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
            int liveBuiltBuildings = 0;
            float liveBuiltAreaSqM = 0f;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                bool builtOrActive = town.GetModernBlockState(i, out float progress, out bool underConstruction, out float craneYaw);
                if (!builtOrActive || progress <= 0f)
                {
                    if (b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(false);
                    continue;
                }
                liveBuiltBuildings += underConstruction ? Math.Max(1, Mathf.RoundToInt(b.BuildingCount * progress)) : b.BuildingCount;
                liveBuiltAreaSqM += underConstruction ? b.PlotAreaSqM * progress : b.PlotAreaSqM;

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

                bool useDetailed = detailed && !b.SimplifiedOnly;
                if (!useDetailed && !b.Compact)
                {
                    b.Compact = TownArchitecture.ModernBlockObject(b.Root, b.Kind, simplified: true);
                    TownArchitecture.SetRegionBlend(b.Compact, 1f);
                    b.LastProgress = -1f;
                }
                if (useDetailed && !b.Detailed)
                {
                    b.Detailed = TownArchitecture.ModernBlockObject(b.Root, b.Kind, simplified: false);
                    b.LastProgress = -1f;
                }

                Show(b.Compact, !useDetailed);
                Show(b.Detailed, useDetailed);
                var body = useDetailed ? b.Detailed : b.Compact;
                if (Mathf.Abs(b.LastProgress - progress) > 0.005f)
                {
                    if (b.Compact) TownArchitecture.SetBuildProgress(b.Compact, progress, b.Radial);
                    if (b.Detailed) TownArchitecture.SetBuildProgress(b.Detailed, progress, b.Radial);
                    b.LastProgress = progress;
                }

                // Active Construction Site: steel scaffolding + safety fence + rotating bright-yellow Tower Crane!
                if (underConstruction)
                {
                    if (!b.CraneBase)
                    {
                        b.CraneBase = TownArchitecture.ModernCraneBaseObject(b.Root);
                        b.CraneBoom = TownArchitecture.ModernCraneBoomObject(b.CraneBase.transform);
                        b.CraneBoom.transform.localPosition = new Vector3(4.4f, 13.9f, 4.4f);
                    }
                    Show(b.CraneBase, true);
                    if (b.CraneBoom) b.CraneBoom.transform.localRotation = Quaternion.Euler(0f, craneYaw, 0f);
                }
                else if (b.CraneBase)
                {
                    Show(b.CraneBase, false);
                }

                bool glowing = useDetailed && night && !underConstruction;
                if (glowing && !b.Glow) b.Glow = TownArchitecture.ModernBlockGlowObject(b.Root, b.Kind);
                Show(b.Glow, glowing);
                shadows?.Draw(ref b.Shadow, body, b.Radial, progress, 1f);
            }
            if (!town.Village)
            {
                totalBuildings = liveBuiltBuildings;
                town.ModernSprawlBuildingCount = liveBuiltBuildings;
                town.ModernSprawlAreaSqM = liveBuiltAreaSqM;
            }
        }

        /// <summary>
        /// Drives a visible hard-hat construction crew (现代建筑工人施工队) that walks to each active Tower Crane site
        /// and hammers/assembles buildings step-by-step until completion, then moves to the next demanded plot!
        /// </summary>
        void RefreshConstructionWorkers(FlatScrollNavigator nav, bool detailed, bool running, float dt)
        {
            if (town.Village || !detailed || workersRoot == null)
            {
                town.ModernActiveWorkerCount = 0;
                return;
            }
            var activeSites = town.ActiveModernSites;
            if (activeSites.Count == 0)
            {
                town.ModernActiveWorkerCount = 0;
                for (int i = 0; i < builders.Count; i++)
                    if (builders[i].Actor) Show(builders[i].Actor.gameObject, false);
                return;
            }
            int desired = Mathf.Clamp(activeSites.Count * 2, 4, 12);
            while (builders.Count < desired)
            {
                int idx = builders.Count;
                var actor = HanTownVillager.Create(workersRoot, 9100 + idx, site.Family, site.Key ^ (7717 + idx * 53));
                actor.name = $"现代建筑工人_{idx + 1}";
                actor.SetModernOutfit(2); // Modern workwear jacket & jeans
                var helmet = TownArchitecture.WorkerHardHatObject(actor.transform);
                helmet.transform.localPosition = new Vector3(0f, 1.56f, 0f);
                var siteTarget = activeSites[idx % activeSites.Count];
                float ang = (idx * 1.37f) % (Mathf.PI * 2f);
                Vector2 spawn = siteTarget.LocalPos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 10.2f;
                builders.Add(new ConstructionWorker
                {
                    Actor = actor,
                    Helmet = helmet,
                    Pos = spawn,
                    Facing = (siteTarget.LocalPos - spawn).normalized,
                    AssignedBlock = siteTarget.BlockIndex,
                    WorkAngle = ang
                });
            }

            float step = running ? Mathf.Clamp(dt, 0f, .25f) : 0f;
            int workingCount = 0;
            for (int i = 0; i < builders.Count; i++)
            {
                var w = builders[i];
                if (!w.Actor) continue;
                if (i >= desired) { Show(w.Actor.gameObject, false); continue; }

                // Find assigned active site (or reassign cleanly once their previous building finishes!)
                TownSettlement.ModernBuildSite target = null;
                for (int k = 0; k < activeSites.Count; k++)
                    if (activeSites[k].BlockIndex == w.AssignedBlock) { target = activeSites[k]; break; }
                if (target == null)
                {
                    target = activeSites[i % activeSites.Count];
                    w.AssignedBlock = target.BlockIndex;
                    // Relocate cleanly near the site avenue edge if crossing the whole city
                    if (Vector2.Distance(w.Pos, target.LocalPos) > 48f)
                        w.Pos = target.LocalPos + new Vector2(Mathf.Cos(w.WorkAngle), Mathf.Sin(w.WorkAngle)) * 14.5f;
                }

                // Target perimeter stand point right outside the orange safety fence (radius ~9.8m)
                float a = w.WorkAngle + Mathf.Sin(w.WalkPhase * .25f) * .22f;
                Vector2 goal = target.LocalPos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 9.8f;
                Vector2 delta = goal - w.Pos;
                float dist = delta.magnitude;
                if (dist > 0.65f && step > 0f)
                {
                    float move = Mathf.Min(dist, step * 2.6f);
                    Vector2 dir = delta / dist;
                    w.Pos += dir * move;
                    w.Facing = dir;
                    w.Walking = true;
                    w.WalkPhase += step * 3.5f;
                }
                else
                {
                    w.Facing = (target.LocalPos - w.Pos).sqrMagnitude > 1e-4f
                        ? (target.LocalPos - w.Pos).normalized : Vector2.up;
                    w.Walking = false;
                    w.WalkPhase += step * 2.2f;
                }

                if (!TownDemoView.Place(w.Actor.transform, nav, site.Offset(w.Pos), site.Scale))
                {
                    Show(w.Actor.gameObject, false);
                    continue;
                }
                Show(w.Actor.gameObject, true);
                w.Actor.transform.rotation *= Quaternion.Euler(0f, Mathf.Atan2(w.Facing.x, w.Facing.y) * Mathf.Rad2Deg, 0f);
                w.Actor.SetMotion(w.Walking ? 1f : 0f, !w.Walking && running);
                workingCount++;
            }
            town.ModernActiveWorkerCount = workingCount;
        }

        /// <summary>Programmatic clipping audit: counts any visible modern superblock overlapping external railways/highways.</summary>
        internal int CountBlocksClippingExternalCorridor()
        {
            int hits = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (!b.Root || !b.Root.gameObject.activeSelf) continue;
                // Ignore the Station-East blocks whose padL=5.15m explicitly clears the x=0 expressway curb
                if (Mathf.Abs(b.LocalPos.x - 13.5f) < 3.5f && b.LocalPos.y < -98f) continue;
                if (town.PointHitsExternalCorridor(b.LocalPos, 7.2f)) hits++;
            }
            return hits;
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

        void AddRoad(Vector2[] pts, float halfWidthMetres, TownMapRoad.SurfaceStyle style, int queueOffset = 0,
            float? startHalfWidthMetres = null, float? endHalfWidthMetres = null)
        {
            var road = new TownMapRoad(roadsRoot, world, Array.ConvertAll(pts, site.Offset), angle,
                halfWidthMetres * tilesPerMetre,
                startHalfWidthMetres.HasValue ? startHalfWidthMetres.Value * tilesPerMetre : (float?)null,
                endHalfWidthMetres.HasValue ? endHalfWidthMetres.Value * tilesPerMetre : (float?)null);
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
            if (neighbors != null)
            {
                float sq = minClearance * minClearance;
                for (int i = 0; i < neighbors.Length; i++)
                    if ((pos - neighbors[i]).sqrMagnitude < sq) return false;
            }
            return ClearOfVillages(pos, 33f);
        }

        bool ClearOfVillages(Vector2 pos, float villageClearance)
        {
            var villages = town.NeighborVillagesMetres;
            if (villages == null) return true;
            float sq = villageClearance * villageClearance;
            for (int i = 0; i < villages.Length; i++)
                if ((pos - villages[i].Offset).sqrMagnitude < sq) return false;
            return true;
        }

        float NearestVillageDistance(Vector2 pos)
        {
            var villages = town.NeighborVillagesMetres;
            if (villages == null || villages.Length == 0) return float.MaxValue;
            float best = float.MaxValue;
            for (int i = 0; i < villages.Length; i++)
            {
                float d = Vector2.Distance(pos, villages[i].Offset);
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>Smooth 2D multi-frequency organic cluster noise in [0, 1] for natural Google-Earth suburban edges.</summary>
        float OrganicNoise(Vector2 pos)
        {
            uint s = unchecked((uint)(site.Key * 2654435761u));
            float p1 = (s & 0xff) * .0245f;
            float p2 = ((s >> 8) & 0xff) * .0245f;
            float p3 = ((s >> 16) & 0xff) * .0245f;
            float p4 = ((s >> 24) & 0xff) * .0245f;
            float n = .50f
                + .23f * Mathf.Sin(pos.x * .036f + p1) * Mathf.Cos(pos.y * .033f + p2)
                + .15f * Mathf.Sin((pos.x + pos.y) * .024f + p3)
                + .12f * Mathf.Cos((pos.x - pos.y) * .047f + p4);
            return Mathf.Clamp01(n);
        }

        bool ClearOfRailAndHighwaySpine(Vector2 center, float halfW, float halfH, float r3N)
        {
            // Keep ONLY the actual railway + Shanghai-style station precinct column clear (x in [-18.5, -2.0] south of r3N,
            // i.e. west of the x=0 expressway where the double-track railway at x=-10.3m & grand station hub sit!).
            // Column [0, +23] on the EAST side of the expressway stays 100% ACTIVE (padded cleanly at xMin >= +5.15m)
            // so urban blocks & station-east plazas hug BOTH sides symmetrically with zero empty green ditch!
            if (center.y - halfH < -r3N - 1f && center.x + halfW > -18.5f && center.x - halfW < -2.0f)
                return false;
            // Leave a clean ramp slot on the east side where an outgoing village branch expressway splits east off x = 0
            if (center.y < -r3N - 20f && center.x > 0f && center.x < 26f)
            {
                var villages = town.NeighborVillagesMetres;
                if (villages != null)
                {
                    for (int i = 0; i < villages.Length; i++)
                    {
                        var v = villages[i].Offset;
                        if (v.x > 30f && v.y < -r3N && Mathf.Abs(center.y - v.y) < 12.5f)
                            return false;
                    }
                }
            }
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
            builtCorridorRev = town.ExternalCorridorRevision;
            builtMaturity = town.ModernMaturity;
            BuiltTopologyRevision++;
            var archetype = DetectArchetype(site, out string archetypeLabel);
            town.ModernArchetypeLabel = archetypeLabel;

            root = TownDemoView.Child(parent, town.Village ? "现代村镇社区" : "现代都市多圈层街区与交通");
            roadsRoot = TownDemoView.Child(root, "四级现代路网");
            intersectionsRoot = TownDemoView.Child(root, "现代路口与斑马线");
            sprawlRoot = TownDemoView.Child(root, "百城分型街区群");
            vehiclesRoot = TownDemoView.Child(root, "车流");
            workersRoot = TownDemoView.Child(root, "现代建筑工人施工队");

            if (town.Village)
            {
                RebuildModernVillageTownship(archetype);
                return;
            }

            // 1) Clean modernised old-town streets (exact engineered widths; zero dead-end medieval stubs!)
            var streets = town.ActiveCrowdStreets();
            int coreCount = town.CoreStreetsForPresentation().Length;
            var innerSegs = new List<(Vector2 a, Vector2 b, float hw)>(32);
            for (int i = 0; i < streets.Length; i++)
            {
                var st = streets[i];
                if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Use == TownDistrict.Farming ||
                    st.Use == TownDistrict.Outside || st.Points.Length < 2) continue;
                if (town.IsOuterExpansionStreetSuperseded(st)) continue;
                float hw = town.StreetVisualHalfWidth(st, i);
                // Skip outer gate-bridge segments, waterfront sea-gate arms & narrow pedestrianized side lanes so cars stay strictly on full avenues!
                bool isOuterBridgeSeg = i >= coreCount && st.Use == TownDistrict.MainStreet
                    && st.Points[st.Points.Length - 1].magnitude > 24.5f;
                bool hitsSeaGate = false;
                for (int gs = 0; gs < TownFortifications.Sides && !hitsSeaGate; gs++)
                {
                    if (!town.IsWaterfrontGate(gs)) continue;
                    var endPt = st.Points[st.Points.Length - 1];
                    if (st.Use == TownDistrict.MainStreet &&
                        ((gs == 1 && endPt.x > 16f && Mathf.Abs(endPt.y) < 4f) ||
                         (gs == 3 && endPt.x < -16f && Mathf.Abs(endPt.y) < 4f) ||
                         (gs == 2 && endPt.y > 14f && Mathf.Abs(endPt.x) < 4f) ||
                         (gs == 0 && endPt.y < -14f && Mathf.Abs(endPt.x) < 4f)))
                        hitsSeaGate = true;
                }
                if (!isOuterBridgeSeg && !hitsSeaGate && hw >= 1.15f)
                {
                    var lane = MakeLane(st.Points, hw, false);
                    if (lane != null && lane.Length >= 8.0f) streetLanes.Add(lane);
                }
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

            // 2) Construct ONE UNIFIED orthogonal metropolis grid around the preserved ancient city walls
            //    with IDENTICAL plot size (~19-21m block / 22-23m grid pitch) from Downtown CBD all the way out
            //    to the outer suburban villages and regional plains! Zero abrupt plot-size jumps!
            float wallE = town.UrbanExpansionTier >= 2 ? 41.5f : town.UrbanExpansionTier == 1 ? 29.5f : 17.5f;
            float wallN = town.UrbanExpansionTier >= 2 ? 31.5f : town.UrbanExpansionTier == 1 ? 22.0f : 13.0f;
            oldTownApron = TownDemoView.Child(root, "老城硬化底盘");
            TownArchitecture.ModernOldTownGroundObject(oldTownApron);
            oldTownApronScale = new Vector3(wallE - .8f, 1f, wallN - .8f);
            oldTownApronRev = -1;
            float ringE = wallE + 4.5f;
            float ringN = wallN + 4.5f;
            town.ModernParkwayHalfEast = ringE;
            town.ModernParkwayHalfNorth = ringN;
            const float d1 = 20.5f, d2 = 21.5f, d3 = 22.0f, dOuter = 23.0f;
            float r1E = ringE + d1, r2E = r1E + d2, r3E = r2E + d3;
            float r1N = ringN + d1, r2N = r1N + d2, r3N = r2N + d3;

            int maturity = town.ModernMaturity;
            int maxRing = maturity >= 2 ? 11 : maturity == 1 ? 7 : 4;
            PrecomputeOuterReach(wallE, wallN);

            var xList = new List<float>(maxRing * 2 + 5);
            var zList = new List<float>(maxRing * 2 + 5);
            float RingPos(float r0, int k) => k <= 0 ? r0
                : k == 1 ? r0 + d1
                : k == 2 ? r0 + d1 + d2
                : k == 3 ? r0 + d1 + d2 + d3
                : r0 + d1 + d2 + d3 + (k - 3) * dOuter;
            for (int k = maxRing; k >= 1; k--) xList.Add(-RingPos(ringE, k));
            xList.Add(-ringE); xList.Add(-ringE * .5f); xList.Add(0f); xList.Add(ringE * .5f); xList.Add(ringE);
            for (int k = 1; k <= maxRing; k++) xList.Add(RingPos(ringE, k));

            for (int k = maxRing; k >= 1; k--) zList.Add(-RingPos(ringN, k));
            zList.Add(-ringN); zList.Add(-ringN * .5f); zList.Add(0f); zList.Add(ringN * .5f); zList.Add(ringN);
            for (int k = 1; k <= maxRing; k++) zList.Add(RingPos(ringN, k));

            var xs = xList.ToArray();
            var zs = zList.ToArray();
            int nx = xs.Length - 1, nz = zs.Length - 1;
            int innerX0 = maxRing, innerX1 = maxRing + 4;
            int innerZ0 = maxRing, innerZ1 = maxRing + 4;

            bool IsInsideWallBox(int ix, int iz) => ix >= innerX0 && ix < innerX1 && iz >= innerZ0 && iz < innerZ1;
            int RingDepth(int ix, int iz)
            {
                int dx = ix < innerX0 ? innerX0 - ix : (ix >= innerX1 ? ix - innerX1 + 1 : 0);
                int dz = iz < innerZ0 ? innerZ0 - iz : (iz >= innerZ1 ? iz - innerZ1 + 1 : 0);
                return Math.Max(dx, dz);
            }

            // 3) Smooth 5-zone Google-Earth urban-to-rural density gradient across the unified grid:
            //    zone=1 (Dense CBD & Inner Core), zone=2 (Mid-Ring Residential & Mixed),
            //    zone=3 (Outer Garden Suburbs & Village Fusion), zone=4 (Feathered Exurban Rural-Edge Scatter)
            int coreMaxRing = maturity >= 2 ? 3 : maturity == 1 ? 2 : 1;
            var cellZone = new byte[nx, nz];
            float activeAreaSqM = 0f;
            var coreCells = new List<(int ix, int iz, float dist, Vector2 center, int ring)>(72);
            var fringeCells = new List<(int ix, int iz, float dist, Vector2 center, int ring, byte zone)>(220);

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
                if (dist > reach * 1.12f) continue;
                if (!IsCellDry(center, cw * .36f, ch * .36f) || !ClearOfNeighbors(center, 40f)) continue;
                if (!ClearOfRailAndHighwaySpine(center, cw * .45f, ch * .45f, r3N)) continue;
                // Strictly verify against LIVE geographic polylines of railways, expressways & branch ramps
                // (leaving the East-of-expressway station-facing column intact since its padL=5.15m clears the curb cleanly!)
                bool isStationEastCol = Mathf.Abs(xs[ix]) < .1f && cz < -r3N + 2f;
                if (!isStationEastCol && town.PointHitsExternalCorridor(center, Mathf.Max(cw, ch) * .42f)) continue;

                int ring = RingDepth(ix, iz);
                float u = dist / Mathf.Max(68f, reach);
                float noise = OrganicNoise(center);
                // Smoothly boost density along highway axes & around nearby villages so suburban tentacles wrap organically!
                float nearVillDist = NearestVillageDistance(center);
                bool nearHighwayAxis = Mathf.Abs(cx) <= ringE * .85f || Mathf.Abs(cz) <= ringN * .85f;
                float boost = (nearVillDist < 92f ? .24f : 0f) + (nearHighwayAxis ? .10f : 0f);

                byte z;
                if (ring <= coreMaxRing && u <= .54f)
                {
                    z = 1;
                }
                else if (u <= .70f)
                {
                    // Mid-ring urban & inner residential: NEVER punch empty dark holes inside the urban grid!
                    // (Low-noise pockets become lush formal CityParks in the zoning pass instead!)
                    z = 2;
                }
                else if (u <= .93f)
                {
                    // Outer garden suburbs & village fusion belt: smooth clustered organic falloff!
                    float thr = Mathf.Lerp(.18f, .54f, (u - .70f) / .23f);
                    if (noise + boost < thr) continue;
                    z = 3;
                }
                else
                {
                    // Feathered exurban cottages dissolving softly into green countryside!
                    float thr = Mathf.Lerp(.54f, .78f, (u - .93f) / .19f);
                    if (noise + boost < thr) continue;
                    z = 4;
                }

                cellZone[ix, iz] = z;
                activeAreaSqM += cw * ch;
                if (z == 1) coreCells.Add((ix, iz, dist, center, ring));
                else fringeCells.Add((ix, iz, dist, center, ring, z));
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
                    fringeCells.Add((c.ix, c.iz, c.dist, c.center, c.ring, 2));
                }
                coreCells.RemoveRange(0, convert);
            }

            // Prune disconnected islands: zones 1..3 stay connected to the city core; zone 4 allows soft 1-cell rural scatter!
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
                    if (cellZone[nx0, nz0] == 4) continue;
                    connected[nx0, nz0] = true;
                    bfs.Enqueue((nx0, nz0));
                }
            }
            // Allow zone 4 exurban cells adjacent (within 1 diagonal step) to connected city/suburbs
            for (int i = fringeCells.Count - 1; i >= 0; i--)
            {
                var c = fringeCells[i];
                if (connected[c.ix, c.iz]) continue;
                bool touchesEdge = false;
                if (c.zone == 4)
                {
                    for (int dx0 = -1; dx0 <= 1 && !touchesEdge; dx0++)
                    for (int dz0 = -1; dz0 <= 1 && !touchesEdge; dz0++)
                    {
                        int tx = c.ix + dx0, tz = c.iz + dz0;
                        if (tx >= 0 && tx < nx && tz >= 0 && tz < nz && connected[tx, tz]) touchesEdge = true;
                    }
                }
                if (!touchesEdge)
                {
                    cellZone[c.ix, c.iz] = 0;
                    fringeCells.RemoveAt(i);
                }
            }

            // 4) 4-Tier Google-Earth Visual Road Hierarchy across the unified grid:
            //    - Dense core & mid-ring (zones 1..2): full orthogonal arterial + collector streets
            //    - Outer suburbs (zone 3): internal collector streets & arterials ONLY between adjacent built blocks (NO hard rural cliff road!)
            //    - Exurban scatter (zone 4): soft green-lawn plots with NO heavy asphalt border!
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
                if ((zBelow == 0 || zBelow == 4) && (zAbove == 0 || zAbove == 4)) continue;
                var mid = new Vector2((xs[ix] + xs[ix + 1]) * .5f, zs[iz]);
                if (!IsDry(mid)) continue;
                bool touchesCore = zBelow == 1 || zAbove == 1;
                bool isMainAxis = Mathf.Abs(zs[iz]) < .1f;
                // No closed hard road rim along the outer rural edge of suburbs!
                if (!touchesCore && !isMainAxis && (zBelow == 0 || zAbove == 0 || zBelow == 4 || zAbove == 4)) continue;
                bool isWallRing = (wBelow && zAbove > 0) || (wAbove && zBelow > 0);
                bool isCorePerimeter = (zBelow == 1 && !IsCoreOrWall(ix, iz)) || (zAbove == 1 && !IsCoreOrWall(ix, iz - 1));
                bool isPrimaryGrid = ((iz - innerZ0) % 3 == 0) && (zBelow > 0 && zBelow <= 3) && (zAbove > 0 && zAbove <= 3);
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
                if ((zLeft == 0 || zLeft == 4) && (zRight == 0 || zRight == 4)) continue;
                var mid = new Vector2(xs[ix], (zs[iz] + zs[iz + 1]) * .5f);
                if (!IsDry(mid)) continue;
                bool touchesCore = zLeft == 1 || zRight == 1;
                bool isMainAxis = Mathf.Abs(xs[ix]) < .1f;
                // Avoid drawing a duplicate vertical city road on top of the southward intercity expressway/railway spine!
                if (isMainAxis && mid.y < -r3N + 2f) continue;
                if (!touchesCore && !isMainAxis && (zLeft == 0 || zRight == 0 || zLeft == 4 || zRight == 4)) continue;
                bool isWallRing = (wLeft && zRight > 0) || (wRight && zLeft > 0);
                bool isCorePerimeter = (zLeft == 1 && !IsCoreOrWall(ix, iz)) || (zRight == 1 && !IsCoreOrWall(ix - 1, iz));
                bool isPrimaryGrid = ((ix - innerX0) % 3 == 0) && (zLeft > 0 && zLeft <= 3) && (zRight > 0 && zRight <= 3);
                vEdge[ix, iz] = (isMainAxis && touchesCore) ? (byte)3
                    : (isWallRing || isPrimaryGrid || isMainAxis || isCorePerimeter) ? (byte)2
                    : (byte)1;
            }

            // Stitch the Shanghai-style Station North Forecourt Boulevard (z = -r3N across x in [-23, 0]) and
            // Station West Access Avenue (x = -23 along z in [-r3N-46, -r3N]) cleanly into the orthogonal grid!
            int stCol = innerX0 + 1;   // xs[stCol] = -ringE*0.5 (-23m), xs[stCol+1] = 0
            int stRow = innerZ0 - 3;   // zs[stRow] = -r3N (-100m)
            if (maturity >= 2 && stRow >= 2 && stCol >= 0 && stCol < nx)
            {
                if (IsDry(new Vector2((xs[stCol] + xs[stCol + 1]) * .5f, zs[stRow])))
                    hEdge[stCol, stRow] = 2;
                for (int r = 1; r <= 4; r++)
                {
                    int iz = stRow - r;
                    if (iz >= 0 && IsDry(new Vector2(xs[stCol], (zs[iz] + zs[iz + 1]) * .5f)))
                        vEdge[stCol, iz] = Math.Max(vEdge[stCol, iz], (byte)2);
                }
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
                town.ModernRoadCorridors.Add((aExt, bExt, hw));
                var lane = MakeLane(new[] { a, b }, hw, loop: false, checkDry: true, multiLane: hw >= 2.8f, express: false);
                if (lane == null) return;
                if (kind == 3 && lane.Length >= 18f && railLanes.Count < 4)
                {
                    // Trim LightRail cleanly OUTSIDE the Ring-Wall Parkway crosswalk so tram tracks NEVER poke into zebra stripes or gatehouses!
                    Vector2 ra = a, rb = b;
                    bool horizontal = Mathf.Abs(dir.x) > Mathf.Abs(dir.y);
                    float wallLimit = horizontal ? ringE + 3.45f : ringN + 3.45f;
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
                Vector2 runMid = Vector2.Lerp(a, b, .5f);
                if (runMid.magnitude <= Mathf.Max(r3E, r3N) + 52f)
                    streetLanes.Add(lane);
                // Register walkable inner/mid-ring boulevards & collectors for sidewalk pedestrians so crowds spread naturally
                if (SidewalkBoulevards.Count < 36 && lane.Length >= 14f &&
                    runMid.magnitude <= Mathf.Max(r3E, r3N) + 8f)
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

            // 5B) Place clean weathered-asphalt + 4-way zebra crosswalk Intersection Decks across the inner 4 urban rings!
            float deckRadius = Mathf.Max(r3E, r3N) + 32f;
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
                if (pos.magnitude > deckRadius || !IsDry(pos)) continue;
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

            // Smooth S-curve flared Gate Approach Boulevards linking each standing ancient moat bridge (hw = 1.38m)
            // cleanly across the Heritage Moat Greenbelt into the Ring-Wall Parkway cardinal intersection (hw = 3.20m)
            // with ZERO abrupt staircase width jump and ZERO overlapping moat-side roads!
            for (int side = 0; side < TownFortifications.Sides; side++)
            {
                if (town.IsWaterfrontGate(side)) continue; // Never route cars or flared roads through coastal harbor sea-gates!
                var parkwayPt = side switch
                {
                    0 => new Vector2(0f, -ringN),
                    1 => new Vector2(ringE, 0f),
                    2 => new Vector2(0f, ringN),
                    _ => new Vector2(-ringE, 0f)
                };
                if (!IsDry(parkwayPt)) continue;
                town.GetStandingGateBridge(side, ringE, ringN, out var gateCenter, out var bridgeExit, out var outward);
                if (!IsDry(bridgeExit) || !IsDry(gateCenter + outward * 2.4f)) continue;
                // Overlap 0.35m seamlessly onto the bridge road tip so there is never a hairline seam
                Vector2 approachStart = bridgeExit - outward * .35f;
                const int segs = 6;
                var approachPts = new Vector2[segs + 1];
                for (int k = 0; k <= segs; k++)
                    approachPts[k] = Vector2.Lerp(approachStart, parkwayPt, k / (float)segs);
                // Match the exact width of the cardinal avenue meeting the Ring-Wall Parkway intersection (4.10m Light-Rail
                // boulevard when active, 2.95m primary arterial otherwise) so sidewalks sweep 100% flush into the crosswalk!
                byte outerArm = side switch
                {
                    0 => vEdge[innerX0 + 2, innerZ0 - 1],
                    1 => hEdge[innerX1, innerZ0 + 2],
                    2 => vEdge[innerX0 + 2, innerZ1],
                    _ => hEdge[innerX0 - 1, innerZ0 + 2]
                };
                float endHw = outerArm > 0 ? EdgeHalfWidth(outerArm) : 2.95f;
                float midHw = (1.38f + endHw) * .5f;
                AddRoad(approachPts, midHw, TownMapRoad.SurfaceStyle.CityAsphalt, queueOffset: 0,
                    startHalfWidthMetres: 1.38f, endHalfWidthMetres: endHw);
                // Continuous straight traffic lane running smoothly through the ancient gate, across the bridge & onto the parkway
                Vector2 innerStart = gateCenter - outward * 4.5f;
                var gateLane = MakeLane(new[] { innerStart, gateCenter, bridgeExit, parkwayPt }, 1.38f, false, checkDry: true);
                if (gateLane != null) streetLanes.Add(gateLane);
            }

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

            void PlaceSuperblock(int ix, int iz, TownArchitecture.ModernBlockKind kind, float heightScale, bool simplifiedOnly = false)
            {
                // Pad strictly outside the paved concrete sidewalks (|x| in [0.72, 0.985]) so zero buildings clip sidewalks!
                float padL = EdgeHalfWidth(vEdge[ix, iz]) * .98f;
                float padR = EdgeHalfWidth(vEdge[ix + 1, iz]) * .98f;
                float padB = EdgeHalfWidth(hEdge[ix, iz]) * .98f;
                float padT = EdgeHalfWidth(hEdge[ix, iz + 1]) * .98f;
                // Keep blocks immediately EAST of the southward intercity expressway (x = 0, hw = 4.2m) flush behind its curb!
                if (Mathf.Abs(xs[ix]) < .1f && zs[iz] < -r3N + 2f) padL = Mathf.Max(padL, 5.15f);
                // Keep outer open-sided plots identical in footprint to street-bounded plots (no oversized corner plots!)
                if (padL < 1.2f) padL = 1.6f;
                if (padR < 1.2f) padR = 1.6f;
                if (padB < 1.2f) padB = 1.6f;
                if (padT < 1.2f) padT = 1.6f;
                float xMin = xs[ix] + padL, xMax = xs[ix + 1] - padR;
                float zMin = zs[iz] + padB, zMax = zs[iz + 1] - padT;
                float innerW = xMax - xMin, innerH = zMax - zMin;
                if (innerW < 5.8f || innerH < 5.8f) return;

                float sx = innerW / BlockUnitSize;
                float sz = innerH / BlockUnitSize;
                float sy = Mathf.Clamp((sx + sz) * .5f * heightScale, .68f, 1.30f);
                int qRot = kind == TownArchitecture.ModernBlockKind.ResidentialSlabs ? (Rand() < .85f ? 0 : 2)
                    : kind == TownArchitecture.ModernBlockKind.IndustrialLogistics ? ((ix + iz) & 1) * 2
                    : (int)(Rand() * 4f) & 3;
                if ((qRot & 1) != 0) { float tmp = sx; sx = sz; sz = tmp; }

                var pos = new Vector2((xMin + xMax) * .5f, (zMin + zMax) * .5f);
                if (!simplifiedOnly)
                    town.ModernBuildingFootprints.Add(Rect.MinMaxRect(xMin, zMin, xMax, zMax));
                var loc = site.Offset(pos);
                var up = PlanetCoordinateSystem.SurfaceNormal(loc);
                int bCount = TownArchitecture.ModernBlockBuildingCount(kind);
                float workCost = kind == TownArchitecture.ModernBlockKind.CbdSpireComplex || kind == TownArchitecture.ModernBlockKind.CbdTwinTowers ? 18f
                    : kind == TownArchitecture.ModernBlockKind.SuburbanGreenEdge || kind == TownArchitecture.ModernBlockKind.CityPark ? 9f : 13f;
                blocks.Add(new SuperblockNode
                {
                    Root = TownDemoView.Child(sprawlRoot, $"街区_{ix}_{iz}_{kind}"),
                    Location = loc,
                    LocalPos = pos,
                    Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                    Yaw = Quaternion.Euler(0f, qRot * 90f, 0f),
                    LocalScaleMul = new Vector3(sx, sy, sz),
                    PlotAreaSqM = (xs[ix + 1] - xs[ix]) * (zs[iz + 1] - zs[iz]),
                    BuildingCount = bCount,
                    BuildWork = workCost,
                    Kind = kind,
                    SimplifiedOnly = simplifiedOnly
                });
                totalBuildings += bCount;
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

            // Place Smoothly Graded Mid-Ring, Suburban & Village-Fusion Blocks (ALL using the exact same ~20m plot size!)
            int fringeIndCap = Math.Max(4, fringeCells.Count / 8);
            int fringeInd = 0;
            for (int i = 0; i < fringeCells.Count; i++)
            {
                var c = fringeCells[i];
                int adj = 0;
                if (c.ix > 0 && cellZone[c.ix - 1, c.iz] > 0) adj++;
                if (c.ix + 1 < nx && cellZone[c.ix + 1, c.iz] > 0) adj++;
                if (c.iz > 0 && cellZone[c.ix, c.iz - 1] > 0) adj++;
                if (c.iz + 1 < nz && cellZone[c.ix, c.iz + 1] > 0) adj++;

                float nearVillDist = NearestVillageDistance(c.center);
                bool nearVillageFusion = nearVillDist < 78f;
                bool nearTransitCorridor = (Mathf.Abs(c.center.x) < 62f && c.center.y < -ringN - d1)
                    || (Mathf.Abs(c.center.y) < 42f && c.center.x < -r2E);

                TownArchitecture.ModernBlockKind kind;
                float hScale = c.zone == 2 ? (.84f + Rand() * .14f) : (.78f + Rand() * .14f);
                float roll = Rand();
                bool isStationEastPlaza = Mathf.Abs(xs[c.ix]) < .1f && c.center.y < -r3N + 2f && c.center.y > -r3N - 50f;
                if (c.zone == 4)
                {
                    // Soft scattered exurban green cottages dissolving seamlessly into the countryside
                    kind = TownArchitecture.ModernBlockKind.SuburbanGreenEdge;
                    subFringeBlocks++;
                }
                else if (isStationEastPlaza)
                {
                    // Shanghai-style bustling station-district commercial plaza & transit park facing the rail hub across the avenue!
                    kind = c.center.y > -r3N - 26f
                        ? TownArchitecture.ModernBlockKind.CommercialMall
                        : TownArchitecture.ModernBlockKind.CityPark;
                    if (kind == TownArchitecture.ModernBlockKind.CityPark) civicParkBlocks++;
                    else subFringeBlocks++;
                }
                else if (nearVillageFusion)
                {
                    // Gentle low-rise garden townhouses & parks around engulfed villages so city-village fusion feels organic!
                    kind = roll < .56f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                        : roll < .86f ? TownArchitecture.ModernBlockKind.SuburbanGreenEdge
                        : TownArchitecture.ModernBlockKind.CityPark;
                    if (kind == TownArchitecture.ModernBlockKind.CityPark) civicParkBlocks++;
                    else subFringeBlocks++;
                }
                else if (nearTransitCorridor && fringeInd < fringeIndCap && c.zone <= 3 && (adj >= 2 || fringeInd == 0) && roll < .38f)
                {
                    kind = TownArchitecture.ModernBlockKind.IndustrialLogistics;
                    fringeInd++;
                    indBlocks++;
                }
                else if (c.zone == 2)
                {
                    // Low-noise organic mid-ring pockets become lush formal urban CityParks (no empty void holes!)
                    if (c.ring >= 4 && OrganicNoise(c.center) < .21f)
                    {
                        kind = TownArchitecture.ModernBlockKind.CityPark;
                        civicParkBlocks++;
                    }
                    else
                    {
                        // Mid-ring urban-to-suburban transition: gradual step-down from urban blocks to garden townhouses & parks
                        kind = archetype switch
                        {
                            UrbanArchetype.European => roll < .34f ? TownArchitecture.ModernBlockKind.EuropeanCourtyard
                                : roll < .66f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                                : roll < .82f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                                : roll < .92f ? TownArchitecture.ModernBlockKind.CommercialMall
                                : TownArchitecture.ModernBlockKind.CityPark,
                            UrbanArchetype.American => roll < .56f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                                : roll < .78f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                                : roll < .90f ? TownArchitecture.ModernBlockKind.CommercialMall
                                : TownArchitecture.ModernBlockKind.CityPark,
                            _ => roll < .28f ? TownArchitecture.ModernBlockKind.ResidentialSlabs
                                : roll < .58f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                                : roll < .78f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                                : roll < .90f ? TownArchitecture.ModernBlockKind.CommercialMall
                                : TownArchitecture.ModernBlockKind.CityPark
                        };
                        if (kind == TownArchitecture.ModernBlockKind.CityPark) civicParkBlocks++;
                        else subFringeBlocks++;
                    }
                }
                else if (adj <= 2 || roll < .44f)
                {
                    // Outer garden suburb feathered perimeter
                    kind = TownArchitecture.ModernBlockKind.SuburbanGreenEdge;
                    subFringeBlocks++;
                }
                else
                {
                    kind = roll < .82f
                        ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                        : TownArchitecture.ModernBlockKind.CityPark;
                    if (kind == TownArchitecture.ModernBlockKind.CityPark) civicParkBlocks++;
                    else subFringeBlocks++;
                }
                PlaceSuperblock(c.ix, c.iz, kind, hScale, simplifiedOnly: c.ring >= 5);
            }

            // Record every nearby village now surrounded/engulfed inside the metropolis's built-up expanse!
            town.EngulfedVillageNames.Clear();
            var nearV = town.NeighborVillagesMetres;
            if (nearV != null)
            {
                for (int i = 0; i < nearV.Length; i++)
                {
                    var off = nearV[i].Offset;
                    float dist = off.magnitude;
                    float reachAt = OuterReachAt(off);
                    if (dist <= reachAt + 34f && !town.EngulfedVillageNames.Contains(nearV[i].Name))
                        town.EngulfedVillageNames.Add(nearV[i].Name);
                }
            }

            // Order planned modern superblocks strictly from inner downtown Ring 1 outward to the outer suburbs
            // so construction workers organically build the city ring-by-ring as population & economy grow!
            blocks.Sort((a, b) => a.LocalPos.sqrMagnitude.CompareTo(b.LocalPos.sqrMagnitude));
            var planPos = new Vector2[blocks.Count];
            var planWork = new float[blocks.Count];
            // The expedition's saved contracts own their block numbers. A
            // later visit (or a smaller preview) must never reassign them.
            bool preservePlan=town.PioneerFounded && town.ModernPlannedBlockCount>0;
            var models = town.PioneerFounded && !preservePlan && blocks.Count > 0 ? town.ModernBlockModels : null;
            if (models != null && models.Length != blocks.Count)
                town.ModernBlockModels = models = new (TownArchitecture.ModernBlockKind, Quaternion, Vector3)[blocks.Count];
            for (int i = 0; i < blocks.Count; i++)
            {
                planPos[i] = blocks[i].LocalPos;
                planWork[i] = blocks[i].BuildWork;
                if (models != null) models[i] = (blocks[i].Kind, blocks[i].Yaw, blocks[i].LocalScaleMul);
            }
            if(!preservePlan)town.RegisterModernMasterplan(planPos, planWork);

            town.ModernSprawlBuildingCount = totalBuildings;
            town.ModernSprawlAreaSqM = activeAreaSqM;
            town.ModernCbdBlocks = cbdBlocks;
            town.ModernIndustrialBlocks = indBlocks;
            town.ModernSuburbanFringeBlocks = subFringeBlocks;
            town.ModernCivicParkBlocks = civicParkBlocks;
            town.ModernWallClearanceRevision++;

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

        /// <summary>
        /// Builds a real Modern Suburban Village / Satellite Township (现代卫星村镇, ~110-135m diameter) around a village's
        /// historic core using the EXACT SAME ~20m uniform plot size as Modern Metropolises, so villages look genuinely
        /// populated and merge organically into surrounding metropolitan sprawl with zero abrupt seam!
        /// </summary>
        void RebuildModernVillageTownship(UrbanArchetype archetype)
        {
            const float coreHalf = 11.5f;
            const float step = 22.0f; // Matches the metropolis ~20m plot size identically!
            // Paved village town-square apron beneath the historic village core so it reads as a real township hub!
            oldTownApron = TownDemoView.Child(root, "村镇中心硬化地坪");
            TownArchitecture.ModernOldTownGroundObject(oldTownApron);
            oldTownApronScale = new Vector3(coreHalf + 1.0f, 1f, coreHalf + 1.0f);
            oldTownApronRev = -1;

            var vx = new[] { -coreHalf - 3f * step, -coreHalf - 2f * step, -coreHalf - step, -coreHalf, coreHalf, coreHalf + step, coreHalf + 2f * step, coreHalf + 3f * step };
            var vz = new[] { -coreHalf - 3f * step, -coreHalf - 2f * step, -coreHalf - step, -coreHalf, coreHalf, coreHalf + step, coreHalf + 2f * step, coreHalf + 3f * step };
            int vnx = vx.Length - 1, vnz = vz.Length - 1;
            const int cIdx = 3; // [vx[3]..vx[4]] = [-11.5..+11.5] village historic heart

            // Detect if this village sits inside an engulfing metropolis so its Ring-1 township fits snugly inside
            // the metropolis's 33m clearance with ZERO empty grass moat and ZERO double-stacking!
            bool engulfedByCity = false;
            var nearCities = town.NeighborOffsetsMetres;
            if (nearCities != null)
            {
                for (int i = 0; i < nearCities.Length; i++)
                    if (nearCities[i].magnitude < 305f) { engulfedByCity = true; break; }
            }
            float maxRadius = engulfedByCity ? 35f : 68f;

            var vActive = new byte[vnx, vnz]; // 0 = empty, 1 = village town ring, 2 = feathered green farm/suburb skirt
            float areaSqM = 0f;
            int subCount = 0, parkCount = 0;
            bool placedMarket = false, placedPark = false;

            for (int ix = 0; ix < vnx; ix++)
            for (int iz = 0; iz < vnz; iz++)
            {
                if (ix == cIdx && iz == cIdx) continue;
                float cx = (vx[ix] + vx[ix + 1]) * .5f;
                float cz = (vz[iz] + vz[iz + 1]) * .5f;
                float cw = vx[ix + 1] - vx[ix];
                float ch = vz[iz + 1] - vz[iz];
                var center = new Vector2(cx, cz);
                float dist = center.magnitude;
                float reach = town.ModernOuterRadiusAt(Mathf.Atan2(cz, cx));
                float cap = Mathf.Min(maxRadius, reach);
                if (dist > cap + 6f) continue;
                if (!IsCellDry(center, cw * .36f, ch * .36f)) continue;
                if (town.PointHitsExternalCorridor(center, Mathf.Max(cw, ch) * .42f)) continue;
                // Keep clear of any neighboring city's inner core or another village's center
                bool hitsNeighbor = false;
                if (nearCities != null)
                    for (int i = 0; i < nearCities.Length; i++)
                        if ((center - nearCities[i]).sqrMagnitude < 118f * 118f) { hitsNeighbor = true; break; }
                var otherVillages = town.NeighborVillagesMetres;
                if (!hitsNeighbor && otherVillages != null)
                    for (int i = 0; i < otherVillages.Length; i++)
                        if ((center - otherVillages[i].Offset).sqrMagnitude < 46f * 46f) { hitsNeighbor = true; break; }
                if (hitsNeighbor) continue;

                int ring = Math.Max(Math.Abs(ix - cIdx), Math.Abs(iz - cIdx));
                float noise = OrganicNoise(center);
                if (ring >= 2)
                {
                    if (engulfedByCity) continue;
                    float u = dist / Mathf.Max(40f, cap);
                    if (noise < Mathf.Lerp(.28f, .64f, Mathf.Clamp01((u - .58f) / .48f))) continue;
                    vActive[ix, iz] = 2;
                }
                else
                {
                    // Cozy organic village cluster around the core (~85% of Ring 1 cells)
                    if (Math.Abs(ix - cIdx) == 1 && Math.Abs(iz - cIdx) == 1 && noise < .28f) continue;
                    vActive[ix, iz] = 1;
                }
                areaSqM += cw * ch;
            }

            // Calm village collector lanes between built village blocks (NO harsh perimeter wall!)
            var vh = new byte[vnx, vnz + 1];
            var vv = new byte[vnx + 1, vnz];
            for (int ix = 0; ix < vnx; ix++)
            for (int iz = 0; iz <= vnz; iz++)
            {
                bool b0 = iz > 0 && (vActive[ix, iz - 1] == 1 || (ix == cIdx && iz - 1 == cIdx));
                bool b1 = iz < vnz && (vActive[ix, iz] == 1 || (ix == cIdx && iz == cIdx));
                if (!b0 || !b1) continue;
                if (!IsDry(new Vector2((vx[ix] + vx[ix + 1]) * .5f, vz[iz]))) continue;
                vh[ix, iz] = 1;
            }
            for (int ix = 0; ix <= vnx; ix++)
            for (int iz = 0; iz < vnz; iz++)
            {
                bool l0 = ix > 0 && (vActive[ix - 1, iz] == 1 || (ix - 1 == cIdx && iz == cIdx));
                bool l1 = ix < vnx && (vActive[ix, iz] == 1 || (ix == cIdx && iz == cIdx));
                if (!l0 || !l1) continue;
                if (!IsDry(new Vector2(vx[ix], (vz[iz] + vz[iz + 1]) * .5f))) continue;
                vv[ix, iz] = 1;
            }
            for (int iz = 0; iz <= vnz; iz++)
            {
                int ix = 0;
                while (ix < vnx)
                {
                    if (vh[ix, iz] == 0) { ix++; continue; }
                    int s = ix;
                    while (ix < vnx && vh[ix, iz] != 0) ix++;
                    var a = new Vector2(vx[s], vz[iz]);
                    var b = new Vector2(vx[ix], vz[iz]);
                    AddRoad(new[] { a, Vector2.Lerp(a, b, .5f), b }, 1.85f, TownMapRoad.SurfaceStyle.UrbanCollector, queueOffset: 0);
                }
            }
            for (int ix = 0; ix <= vnx; ix++)
            {
                int iz = 0;
                while (iz < vnz)
                {
                    if (vv[ix, iz] == 0) { iz++; continue; }
                    int s = iz;
                    while (iz < vnz && vv[ix, iz] != 0) iz++;
                    var a = new Vector2(vx[ix], vz[s]);
                    var b = new Vector2(vx[ix], vz[iz]);
                    AddRoad(new[] { a, Vector2.Lerp(a, b, .5f), b }, 1.85f, TownMapRoad.SurfaceStyle.UrbanCollector, queueOffset: 0);
                }
            }

            totalBuildings = 0;
            for (int ix = 0; ix < vnx; ix++)
            for (int iz = 0; iz < vnz; iz++)
            {
                byte z = vActive[ix, iz];
                if (z == 0) continue;
                float pad = 1.75f;
                float xMin = vx[ix] + pad, xMax = vx[ix + 1] - pad;
                float zMin = vz[iz] + pad, zMax = vz[iz + 1] - pad;
                float innerW = xMax - xMin, innerH = zMax - zMin;
                if (innerW < 5.5f || innerH < 5.5f) continue;

                float roll = Rand();
                TownArchitecture.ModernBlockKind kind;
                if (z == 2)
                {
                    kind = roll < .78f ? TownArchitecture.ModernBlockKind.SuburbanGreenEdge
                        : TownArchitecture.ModernBlockKind.SuburbanTownhouses;
                    subCount++;
                }
                else if (!placedMarket && (ix == cIdx || iz == cIdx))
                {
                    // Local village market / community centre facing the central square
                    kind = TownArchitecture.ModernBlockKind.CommercialMall;
                    placedMarket = true;
                    subCount++;
                }
                else if (!placedPark && roll < .22f)
                {
                    kind = TownArchitecture.ModernBlockKind.CityPark;
                    placedPark = true;
                    parkCount++;
                }
                else
                {
                    kind = roll < .66f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                        : TownArchitecture.ModernBlockKind.SuburbanGreenEdge;
                    subCount++;
                }

                float sx = innerW / BlockUnitSize;
                float sz = innerH / BlockUnitSize;
                float sy = kind == TownArchitecture.ModernBlockKind.CommercialMall ? .68f : (.78f + Rand() * .14f);
                int qRot = (int)(Rand() * 4f) & 3;
                if ((qRot & 1) != 0) { float tmp = sx; sx = sz; sz = tmp; }

                var pos = new Vector2((xMin + xMax) * .5f, (zMin + zMax) * .5f);
                var loc = site.Offset(pos);
                var up = PlanetCoordinateSystem.SurfaceNormal(loc);
                blocks.Add(new SuperblockNode
                {
                    Root = TownDemoView.Child(sprawlRoot, $"村镇社区_{ix}_{iz}_{kind}"),
                    Location = loc,
                    Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                    Yaw = Quaternion.Euler(0f, qRot * 90f, 0f),
                    LocalScaleMul = new Vector3(sx, sy, sz),
                    Kind = kind,
                    SimplifiedOnly = z >= 2
                });
                totalBuildings += TownArchitecture.ModernBlockBuildingCount(kind);
            }

            town.ModernSprawlBuildingCount = totalBuildings;
            town.ModernSprawlAreaSqM = areaSqM;
            town.ModernSuburbanFringeBlocks = subCount;
            town.ModernCivicParkBlocks = parkCount;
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
            town?.ClearModernClearanceVolumes();
            streetLanes.Clear();
            railLanes.Clear();
            vehicles.Clear();
            trams.Clear();
            for (int i = 0; i < builders.Count; i++)
                if (builders[i].Actor) UnityEngine.Object.Destroy(builders[i].Actor.gameObject);
            builders.Clear();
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
            root = roadsRoot = intersectionsRoot = sprawlRoot = vehiclesRoot = tramRoot = workersRoot = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
        }
    }
}
