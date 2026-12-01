using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Modern-metropolis urban transit layer for a close-up city:
    ///   - Ring expressway (高速环路) encircling the built-up area with radial on-ramps joining the main avenues.
    ///   - Light-rail tram tracks (城市轻轨) laid down the centre of every main avenue, with 2-car trams shuttling end to end.
    ///   - Traffic: sedans, taxis & city buses driving in their lanes on all asphalt streets and around the expressway.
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

        const float CarScale = 1.15f, BusScale = 1.00f, TramScale = 1.05f;

        readonly Transform parent;
        readonly TownSettlement town;
        readonly TownSite site;
        readonly WorldData world;
        readonly float angle, tilesPerMetre;
        Transform root, vehiclesRoot, tramRoot;
        readonly List<TownMapRoad> roads = new List<TownMapRoad>();
        readonly List<Lane> streetLanes = new List<Lane>();
        readonly List<Lane> railLanes = new List<Lane>();
        Lane ringLane;
        readonly List<Vehicle> vehicles = new List<Vehicle>();
        readonly List<Tram> trams = new List<Tram>();
        int builtRevision = -1;
        uint rng = 0x6d2b79f5u;
        bool disposed;

        internal int ActiveVehicleCount { get; private set; }
        internal int ActiveTramCount { get; private set; }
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
            bool showRoads = detailed || (nav != null && nav.PixelsPerTile >= 45f);
            if (!showRoads)
            {
                if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return;
            }
            if (builtRevision != town.UrbanLayoutRevision || !root) Rebuild();
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            foreach (var r in roads) r.Refresh(nav);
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
                else if (v.Dist > lane.Length - .6f) { v.Dist = lane.Length - .6f; v.Dir = -1f; }
                else if (v.Dist < .6f) { v.Dist = .6f; v.Dir = 1f; }
                if (PlaceOnLane(v.Root, nav, lane, v.Dist, v.Dir, v.Side * lane.HalfWidth)) ActiveVehicleCount++;
            }
            float carGap = 2.68f * TramScale;
            foreach (var t in trams)
            {
                var lane = railLanes[t.Lane];
                float tail = (t.Cars.Length - 1) * carGap;
                float margin = Mathf.Min(1.5f, Mathf.Max(.3f, (lane.Length - tail) * .25f));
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
                    // Lead car at Dist, coupled trailing car follows cleanly behind along the track
                    float d = Mathf.Clamp(t.Dist - t.Dir * c * carGap, .2f, lane.Length - .2f);
                    any |= PlaceOnLane(t.Cars[c], nav, lane, d, t.Dir, 0f);
                }
                if (any) ActiveTramCount++;
            }
        }

        bool PlaceOnLane(Transform obj, FlatScrollNavigator nav, Lane lane, float dist, float dir, float sideOffset)
        {
            Sample(lane, dist, out var pos, out var tangent);
            var right = new Vector2(tangent.y, -tangent.x);
            // Drive on the right-hand side of the direction of travel
            pos += right * (sideOffset * Mathf.Sign(dir == 0 ? 1f : dir));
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

        static Lane MakeLane(Vector2[] pts, float halfWidth, bool loop)
        {
            if (pts == null || pts.Length < 2) return null;
            var cum = new float[pts.Length];
            for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
            if (cum[cum.Length - 1] < 2f) return null;
            return new Lane { Points = pts, Cum = cum, Length = cum[cum.Length - 1], HalfWidth = halfWidth, Loop = loop };
        }

        void AddRoad(Vector2[] pts, float halfWidthMetres, TownMapRoad.SurfaceStyle style, int queueOffset = 0)
        {
            var road = new TownMapRoad(root, world, Array.ConvertAll(pts, site.Offset), angle, halfWidthMetres * tilesPerMetre);
            road.SetDistrict(TownDistrict.MainStreet);
            road.SetSurfaceStyle(style);
            if (queueOffset != 0) road.SetRenderQueueOffset(queueOffset);
            roads.Add(road);
        }

        // Trims any end of a main-avenue rail polyline that starts inside the central plaza so radial tramways
        // terminate cleanly at the square edge instead of colliding in the central intersection.
        static Vector2[] TrimInnerPlazaEnd(Vector2[] pts, float clearRadius)
        {
            var lane = MakeLane(pts, .44f, false);
            if (lane == null || lane.Length < clearRadius + 5.5f) return pts;
            bool trimStart = pts[0].magnitude < clearRadius;
            bool trimEnd = pts[pts.Length - 1].magnitude < clearRadius;
            if (!trimStart && !trimEnd) return pts;
            float d0 = trimStart ? Mathf.Min(clearRadius, lane.Length * .35f) : 0f;
            float d1 = trimEnd ? Mathf.Max(d0 + 5f, lane.Length - clearRadius) : lane.Length;
            if (d1 - d0 < 5.5f) return pts;
            var res = new List<Vector2>(pts.Length);
            Sample(lane, d0, out var p0, out _);
            res.Add(p0);
            for (int i = 1; i < pts.Length - 1; i++)
                if (lane.Cum[i] > d0 + .2f && lane.Cum[i] < d1 - .2f) res.Add(pts[i]);
            Sample(lane, d1, out var p1, out _);
            res.Add(p1);
            return res.ToArray();
        }

        TownArchitecture.ModernVehicle PickStreetVehicle(float roll)
        {
            if (roll < .10f) return TownArchitecture.ModernVehicle.Bus;
            if (roll < .25f) return TownArchitecture.ModernVehicle.Taxi;
            if (roll < .48f) return TownArchitecture.ModernVehicle.SedanWhite;
            if (roll < .68f) return TownArchitecture.ModernVehicle.SedanSilver;
            if (roll < .85f) return TownArchitecture.ModernVehicle.SedanNavy;
            return TownArchitecture.ModernVehicle.Sedan;
        }

        static Vector2 RingPoint(Vector2 dir, float ringR)
        {
            float c = dir.x, s = dir.y;
            float k = 1f / Mathf.Pow(Mathf.Pow(Mathf.Abs(c), 3.2f) + Mathf.Pow(Mathf.Abs(s), 3.2f), 1f / 3.2f);
            return dir * (ringR * Mathf.Lerp(1f, k, .55f));
        }

        bool IsDry(Vector2 local)
        {
            var p = site.Offset(local);
            var pt = new FlatSeaPoint(PlanetCoordinateSystem.NearestOffset(p.Longitude, PlanetCoordinateSystem.Tau) * (180 / Math.PI),
                Math.Max(-90, Math.Min(90, p.Latitude * (180 / Math.PI))));
            return FlatGeographicSurface.WaterAt(world, pt) == WaterKind.Land;
        }

        void Rebuild()
        {
            ClearAll();
            builtRevision = town.UrbanLayoutRevision;
            root = TownDemoView.Child(parent, "现代城市交通");
            vehiclesRoot = TownDemoView.Child(root, "车流");

            var streets = town.ActiveCrowdStreets();
            var avenueEnds = new List<(Vector2 end, Vector2 dir)>();
            for (int i = 0; i < streets.Length; i++)
            {
                var st = streets[i];
                if (st.Use == TownDistrict.CropSoil || st.Use == TownDistrict.Defence || st.Use == TownDistrict.Farming ||
                    st.Use == TownDistrict.Outside || st.Points.Length < 2) continue;
                var lane = MakeLane(st.Points, st.HalfWidth, false);
                if (lane == null) continue;
                if (st.Use == TownDistrict.MainStreet)
                {
                    // Light-rail track down the centre line of each main avenue (clear of central plaza)
                    if (lane.Length >= 9f && railLanes.Count < 4)
                    {
                        var trimmed = TrimInnerPlazaEnd(st.Points, 3.4f);
                        var railLane = MakeLane(trimmed, .44f, false);
                        if (railLane != null && railLane.Length >= 6.5f)
                        {
                            railLanes.Add(railLane);
                            lane.HasRail = true;
                            AddRoad(trimmed, .44f, TownMapRoad.SurfaceStyle.LightRail, 1);
                        }
                    }
                    var a = st.Points[0];
                    var b = st.Points[st.Points.Length - 1];
                    var end = a.sqrMagnitude > b.sqrMagnitude ? a : b;
                    if (end.sqrMagnitude > 64f) avenueEnds.Add((end, end.normalized));
                }
                streetLanes.Add(lane);
            }

            // Ring expressway just beyond the outermost built-up ring + dry on-ramps joining the ring cleanly
            float ringR = town.UrbanOuterRadiusMetres + 6.5f;
            const int ringSegs = 72;
            var ring = new Vector2[ringSegs + 1];
            for (int i = 0; i <= ringSegs; i++)
            {
                float th = i / (float)ringSegs * Mathf.PI * 2f;
                // Gently squared "superellipse" ring, like a planned metropolitan beltway
                ring[i] = RingPoint(new Vector2(Mathf.Cos(th), Mathf.Sin(th)), ringR);
            }
            AddRoad(ring, 1.55f, TownMapRoad.SurfaceStyle.Expressway);
            ringLane = MakeLane(ring, 1.55f, true);
            foreach (var (end, dir) in avenueEnds)
            {
                var target = RingPoint(dir, ringR);
                if (!IsDry(target) || !IsDry(Vector2.Lerp(end, target, .5f))) continue;
                var ramp = new[] { end, Vector2.Lerp(end, target, .5f), target };
                if ((target - end).magnitude > 1.2f) AddRoad(ramp, .95f, TownMapRoad.SurfaceStyle.CityAsphalt);
            }

            // Street traffic — evenly spaced per lane to prevent bumper-to-bumper clumping
            int vIdx = 0;
            for (int li = 0; li < streetLanes.Count && vIdx < 54; li++)
            {
                var lane = streetLanes[li];
                int perLane = Mathf.Clamp(Mathf.RoundToInt(lane.Length / 10.5f), 1, 4);
                for (int k = 0; k < perLane && vIdx < 54; k++)
                {
                    var kind = PickStreetVehicle(Rand());
                    float dir = (k & 1) == 0 ? 1f : -1f;
                    float dist = ((k + .3f + .4f * Rand()) / perLane) * lane.Length;
                    vehicles.Add(new Vehicle
                    {
                        Root = MakeVehicle(vehiclesRoot, kind, vIdx++),
                        Lane = li,
                        Dist = Mathf.Clamp(dist, .8f, lane.Length - .8f),
                        Dir = dir,
                        Speed = kind == TownArchitecture.ModernVehicle.Bus ? 2.1f : 2.6f + Rand() * 1.4f,
                        // Stay cleanly in the right-hand asphalt lane (outer lane when a central tramway is present)
                        Side = lane.HasRail ? .64f : .44f
                    });
                }
            }
            // Expressway traffic in both directions (inner & outer right-hand lanes)
            if (ringLane != null)
                for (int i = 0; i < 20; i++)
                {
                    var kind = PickStreetVehicle((i * .19f) % 1f);
                    vehicles.Add(new Vehicle
                    {
                        Root = MakeVehicle(vehiclesRoot, kind, 500 + i),
                        Express = true,
                        Dist = ringLane.Length * (i + .35f) / 20f,
                        Dir = (i & 1) == 0 ? 1f : -1f,
                        Speed = 5.4f + Rand() * 2.2f,
                        Side = ((i >> 1) & 1) == 0 ? .36f : .64f
                    });
                }

            // Light-rail trams (2 articulated cars each, staggered phases so orthogonal lines clear the centre)
            tramRoot = TownDemoView.Child(root, "轻轨列车");
            float carGapInit = 2.68f * TramScale;
            float[] tramStarts = { .82f, .16f, .74f, .24f };
            float[] tramSpeeds = { 2.75f, 3.25f, 2.55f, 3.05f };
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
                float lo = 1.5f + (dir > 0f ? carGapInit : 0f);
                float hi = Mathf.Max(lo, railLanes[i].Length - 1.5f - (dir < 0f ? carGapInit : 0f));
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

        void ClearAll()
        {
            foreach (var r in roads) r.Dispose();
            roads.Clear();
            streetLanes.Clear();
            railLanes.Clear();
            ringLane = null;
            vehicles.Clear();
            trams.Clear();
            if (root)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = null;
            vehiclesRoot = null;
            tramRoot = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
        }
    }
}
