using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Industrial & modern intercity transport on the regional map:
    ///   - Double-track railways (复线铁路) run parallel to the old post road between two industrial-age cities, from
    ///     a station just outside each built-up area, with an electric train set (locomotive + carriages) shuttling
    ///     between the stations.
    ///   - Expressways (高速公路) parallel the road on the opposite side once both cities are modern metropolises,
    ///     carrying two-way car & coach traffic.
    /// </summary>
    internal sealed partial class TownRoadNetwork
    {
        internal sealed class TrainConsist
        {
            public Transform[] Cars;
            public float Progress, Dir, Pause;
        }

        internal sealed class ModernLink
        {
            public TownMapRoad Rail, Highway;
            public Transform TrainRoot, TrafficRoot, StationA, StationB;
            public TrainConsist[] Trains;
            public float LastCarSpan;
            public readonly List<(Transform car, float progress, float dir, float speed, float laneBias)> HighwayTraffic = new List<(Transform, float, float, float, float)>();
            public bool RailBuilt, HighwayBuilt;
        }

        /// <summary>Resolves the live settlement simulation for a site (for technological age & urban radius).</summary>
        internal Func<TownSite, TownSettlement> SettlementOf;
        readonly Dictionary<Link, ModernLink> modernLinks = new Dictionary<Link, ModernLink>();

        const float RailHalfWidthTiles = .074f;
        const float HighwayHalfWidthTiles = .072f;
        internal int RailwayCount { get; private set; }
        internal int HighwayCount { get; private set; }
        internal int ActiveTrainCount { get; private set; }

        TownModernStage StageOf(TownSite site)
        {
            if (site == null) return TownModernStage.Historic;
            var s = SettlementOf?.Invoke(site);
            return s?.ModernStage ?? TownModernStage.Historic;
        }

        internal bool LinkUsesModernVehicles(Link link)
        {
            if (link == null) return false;
            return StageOf(link.A) >= TownModernStage.Metropolis || StageOf(link.B) >= TownModernStage.Metropolis;
        }

        internal float DispatchLaneOffsetRadians(Link link)
        {
            if (link == null || !modernLinks.TryGetValue(link, out var m) || m.Highway == null) return 0f;
            return .48f * HighwayHalfWidthTiles * angle;
        }

        float StationRadians(TownSite site, PlanetLocation toward)
        {
            var s = SettlementOf?.Invoke(site);
            float baseR = s != null
                ? s.UrbanOuterRadiusToward(site.LocalMetres(toward))
                : (site.Village ? 11f : 22f);
            float pad = site.Village ? 3.5f : (s != null && s.IsModernMetropolis ? 6.5f : 5.5f);
            return (baseR + pad) * Mathf.Max(1e-7f, site.Scale);
        }

        /// <summary>Diagnostic summary of a railway corridor (station trims vs. actual rail end distances, in tiles).</summary>
        internal string DescribeRail(Link link)
        {
            if (link == null || !modernLinks.TryGetValue(link, out var m) || m.Rail == null) return "no-rail";
            var sa = SettlementOf?.Invoke(link.A);
            var sb = SettlementOf?.Invoke(link.B);
            var t0 = m.Trains != null && m.Trains.Length > 0 ? m.Trains[0] : null;
            return $"A={link.A.Name}(village={link.A.Village},outer={sa?.UrbanOuterRadiusMetres:0.0}m,scaleT/m={link.A.Scale / angle:0.0000},station={StationRadians(link.A, link.B.Location) / angle:0.000}t,railStart={Separation(m.Rail.At(0f), link.A.Location) / angle:0.000}t) " +
                   $"B={link.B.Name}(village={link.B.Village},outer={sb?.UrbanOuterRadiusMetres:0.0}m,scaleT/m={link.B.Scale / angle:0.0000},station={StationRadians(link.B, link.A.Location) / angle:0.000}t,railEnd={Separation(m.Rail.At(1f), link.B.Location) / angle:0.000}t) " +
                   $"roadLen={link.Road.TotalLength / angle:0.00}t railLen={m.Rail.TotalLength / angle:0.00}t trains={m.Trains?.Length ?? 0} train0P={t0?.Progress:0.000} dir={t0?.Dir} span={m.LastCarSpan:0.000} " +
                   (t0?.Cars == null ? "" : string.Join(",", System.Array.ConvertAll(t0.Cars, c => c && c.gameObject.activeInHierarchy ? "on" : "off")));
        }

        void BeginModernFrame()
        {
            RailwayCount = HighwayCount = ActiveTrainCount = 0;
        }

        internal bool HasRailway(Link link) => link != null && modernLinks.TryGetValue(link, out var m) && m.Rail != null;
        internal bool HasHighway(Link link) => link != null && modernLinks.TryGetValue(link, out var m) && m.Highway != null;

        /// <summary>Location of the centre of the first running intercity train (for camera framing & inspection).</summary>
        internal bool TryGetTrainLocation(out PlanetLocation location)
        {
            foreach (var m in modernLinks.Values)
            {
                if (m.Rail == null || m.Trains == null || m.Trains.Length == 0) continue;
                var tr = m.Trains[0];
                float midP = Mathf.Clamp01(tr.Progress - tr.Dir * m.LastCarSpan * (tr.Cars.Length - 1) * .5f);
                location = m.Rail.At(midP);
                return true;
            }
            location = default;
            return false;
        }

        void DrawModernTransport(Link link, FlatScrollNavigator nav, bool nearby, float simDt, bool showParties)
        {
            if (link.Road == null || !link.Road.HasPath) return;
            var a = StageOf(link.A);
            var b = StageOf(link.B);
            // A village/town on a branch link shares the technological era of its linked city.
            if (link.A.Village && b > a) a = b;
            if (link.B.Village && a > b) b = a;
            // Any intercity/suburban road serving a modern metropolis is paved as asphalt (never left as ancient dirt).
            bool anyModern = a >= TownModernStage.Metropolis || b >= TownModernStage.Metropolis;
            var baseStyle = anyModern ? TownMapRoad.SurfaceStyle.CityAsphalt : TownMapRoad.SurfaceStyle.Historic;
            if (link.Road.Style != baseStyle) link.Road.SetSurfaceStyle(baseStyle);

            if (link.Construction != null && !link.Construction.Completed) return;
            // Railways only connect two distinct cities; cities connect to surrounding villages/towns via expressways only.
            bool betweenCities = !link.A.Village && !link.B.Village;
            bool wantRail = betweenCities && a >= TownModernStage.Industrial && b >= TownModernStage.Industrial;
            bool wantHighway = a >= TownModernStage.Metropolis && b >= TownModernStage.Metropolis;
            if (!wantRail && !wantHighway)
            {
                if (modernLinks.TryGetValue(link, out var stale)) { DisposeModern(stale); modernLinks.Remove(link); }
                return;
            }
            if (!modernLinks.TryGetValue(link, out var m))
            {
                if (!nearby) return; // build lazily once the player looks at this corridor
                m = modernLinks[link] = new ModernLink();
            }
            if (wantRail && !m.RailBuilt) BuildRail(link, m);
            if (!wantRail && m.RailBuilt) { ClearRail(m); m.RailBuilt = false; }
            if (wantHighway && !m.HighwayBuilt) BuildHighway(link, m);
            if (!wantHighway && m.HighwayBuilt) { m.Highway?.Dispose(); m.Highway = null; ClearTraffic(m); m.HighwayBuilt = false; }

            float townScale = Mathf.Max(link.A.Scale, link.B.Scale);
            if (townScale <= 0f) townScale = angle / 65f;
            float scale = Mathf.Max(townScale * 1.6f, angle * 8.0f / Mathf.Max(1f, nav.PixelsPerTile));
            // Each running direction keeps to its own track of the double-track line (right-hand running).
            float trackOffset = RailHalfWidthTiles * .48f * angle;
            float trainScale = Mathf.Min(scale * 1.15f, RailHalfWidthTiles * angle * .56f / .72f);

            if (m.Rail != null)
            {
                m.Rail.Refresh(nearby ? nav : null);
                RailwayCount++;
                // Size platforms to match the intercity rolling stock (so coaches align with the canopy).
                float stationScale = trainScale * .86f;
                PlaceStation(m.StationA, nav, m.Rail, 0f, nearby, stationScale);
                PlaceStation(m.StationB, nav, m.Rail, 1f, nearby, stationScale);
            }
            if (m.Highway != null) { m.Highway.Refresh(nearby ? nav : null); HighwayCount++; }

            bool show = nearby && showParties;

            // Electric intercity trains running on the double-track mainline (both tracks active on long corridors!)
            if (m.Trains != null && m.Rail != null)
            {
                double len = Math.Max(1e-6, m.Rail.TotalLength);
                float margin = Mathf.Min(.04f, (float)(.08 * angle / len));
                float maxSpan = Math.Max(.08f, 1f - 2f * margin);
                float carSpan = (float)(2.72 * trainScale / len);
                int carCount = m.Trains.Length > 0 && m.Trains[0].Cars != null ? m.Trains[0].Cars.Length : 4;
                float tailSpan = carSpan * (carCount - 1);
                if (tailSpan > maxSpan * .68f)
                {
                    float shrink = (maxSpan * .68f) / tailSpan;
                    trainScale *= shrink;
                    carSpan *= shrink;
                    tailSpan = carSpan * (carCount - 1);
                }
                m.LastCarSpan = carSpan;

                float speed = (float)(angle * 1.45 / len); // ~1.45 tiles per (game) second
                for (int ti = 0; ti < m.Trains.Length; ti++)
                {
                    var tr = m.Trains[ti];
                    if (tr?.Cars == null) continue;
                    if (tr.Pause > 0f) tr.Pause -= simDt;
                    else
                    {
                        tr.Progress += speed * simDt * tr.Dir;
                        if (tr.Dir > 0f && tr.Progress >= 1f - margin)
                        {
                            tr.Dir = -1f;
                            tr.Progress = Mathf.Max(margin, (1f - margin) - tailSpan);
                            tr.Pause = 1.8f;
                        }
                        else if (tr.Dir < 0f && tr.Progress <= margin)
                        {
                            tr.Dir = 1f;
                            tr.Progress = Mathf.Min(1f - margin, margin + tailSpan);
                            tr.Pause = 1.8f;
                        }
                    }
                    float minP = tr.Dir > 0f ? margin + tailSpan : margin;
                    float maxP = tr.Dir > 0f ? 1f - margin : 1f - margin - tailSpan;
                    tr.Progress = Mathf.Clamp(tr.Progress, minP, Mathf.Max(minP, maxP));

                    bool any = false;
                    for (int c = 0; c < tr.Cars.Length; c++)
                    {
                        var car = tr.Cars[c];
                        if (!car) continue;
                        if (!show) { if (car.gameObject.activeSelf) car.gameObject.SetActive(false); continue; }
                        float p = Mathf.Clamp01(tr.Progress - tr.Dir * c * carSpan);
                        any |= PlaceAlong(car, nav, m.Rail, p, tr.Dir, trainScale, trackOffset);
                    }
                    if (any) ActiveTrainCount++;
                }
            }

            // Two-way expressway traffic (human-proportioned vehicles matching the wide 10.4m expressway)
            if (m.Highway != null)
            {
                double len = Math.Max(1e-6, m.Highway.TotalLength);
                float hwCarScale = Mathf.Min(scale * .82f, HighwayHalfWidthTiles * angle * .30f / .56f);
                for (int i = 0; i < m.HighwayTraffic.Count; i++)
                {
                    var (car, progress, dir, spd, laneBias) = m.HighwayTraffic[i];
                    if (!car) continue;
                    float p = Mathf.Repeat(progress + (float)(angle * spd / len) * simDt * dir, 1f);
                    m.HighwayTraffic[i] = (car, p, dir, spd, laneBias);
                    if (!show) { if (car.gameObject.activeSelf) car.gameObject.SetActive(false); continue; }
                    PlaceAlong(car, nav, m.Highway, p, dir, hwCarScale, laneBias * HighwayHalfWidthTiles * angle);
                }
            }
        }

        bool PlaceAlong(Transform obj, FlatScrollNavigator nav, TownMapRoad road, float progress, float dir, float scale, float lateralRadians)
        {
            var loc = road.At(progress);
            var ahead = road.At(Mathf.Clamp01(progress + (dir >= 0 ? .002f : -.002f)));
            if (!TownDemoView.Place(obj, nav, loc, scale)) return false;
            var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
            var d = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(ahead));
            float yaw = (float)Math.Atan2(d.X, d.Y) * Mathf.Rad2Deg;
            obj.rotation *= Quaternion.Euler(0f, yaw, 0f);
            if (lateralRadians != 0f)
                obj.position += obj.right * lateralRadians;
            return true;
        }

        // Railway station right beside each city terminus (fixed ~0.18-tile inset regardless of intercity line length).
        void PlaceStation(Transform station, FlatScrollNavigator nav, TownMapRoad rail, float end, bool visible, float scale)
        {
            if (!station) return;
            if (!visible) { if (station.gameObject.activeSelf) station.gameObject.SetActive(false); return; }
            double len = Math.Max(1e-6, rail.TotalLength);
            float inset = Mathf.Clamp((float)(.18 * angle / len), .008f, .08f);
            float t = end < .5f ? inset : 1f - inset;
            float dt = Mathf.Min(.015f, inset * .5f);
            float t0 = Mathf.Max(0f, t - dt), t1 = Mathf.Min(1f, t + dt);
            var loc = rail.At(t);
            if (!TownDemoView.Place(station, nav, loc, scale)) return;
            var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
            var d = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(rail.At(t1)))
                  - frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(rail.At(t0)));
            // Align +X parallel to tracks and -Z (platform yellow safety edge) facing the tracks; +Z points outward.
            station.rotation *= Quaternion.Euler(0f, (float)Math.Atan2(d.X, d.Y) * Mathf.Rad2Deg + 90f, 0f);
            station.position += station.forward * (RailHalfWidthTiles * angle + 1.26f * scale);
        }

        /// <summary>
        /// Samples the existing road corridor between the exact settlement boundaries and offsets it sideways.
        /// When <paramref name="taperEnds"/> is true (expressways), both ends sweep smoothly back toward the road junction.
        /// </summary>
        PlanetLocation[] ParallelCorridor(Link link, float lateralTiles, bool taperEnds)
        {
            var road = link.Road;
            double len = road.TotalLength;
            if (len <= 0) return null;
            float startR = StationRadians(link.A, link.B.Location), endR = StationRadians(link.B, link.A.Location);
            // Locate exact entry/exit t along the road using a dense scan + binary refinement
            float tStart = 0f, tEnd = 1f;
            const int probe = 96;
            for (int i = 0; i <= probe; i++)
            {
                float t = i / (float)probe;
                if (Separation(road.At(t), link.A.Location) >= startR)
                {
                    float lo = Mathf.Max(0f, (i - 1) / (float)probe), hi = t;
                    for (int k = 0; k < 8; k++)
                    {
                        float mid = (lo + hi) * .5f;
                        if (Separation(road.At(mid), link.A.Location) >= startR) hi = mid; else lo = mid;
                    }
                    tStart = hi;
                    break;
                }
            }
            for (int i = probe; i >= 0; i--)
            {
                float t = i / (float)probe;
                if (Separation(road.At(t), link.B.Location) >= endR)
                {
                    float lo = t, hi = Mathf.Min(1f, (i + 1) / (float)probe);
                    for (int k = 0; k < 8; k++)
                    {
                        float mid = (lo + hi) * .5f;
                        if (Separation(road.At(mid), link.B.Location) >= endR) lo = mid; else hi = mid;
                    }
                    tEnd = lo;
                    break;
                }
            }
            if (tEnd - tStart < .04f) return null;

            double span = len * (tEnd - tStart);
            int n = Mathf.Clamp(Mathf.CeilToInt((float)(span / (angle * .05))), 20, 480);
            var pts = new List<PlanetLocation>(n + 1);
            for (int i = 0; i <= n; i++)
            {
                float u = i / (float)n;
                float t = Mathf.Lerp(tStart, tEnd, u);
                var c = road.At(t);
                var ahead = road.At(Mathf.Clamp01(t + .004f));
                var behind = road.At(Mathf.Clamp01(t - .004f));
                var frame = PlanetCoordinateSystem.LocalFrame(c, default, 1);
                var d = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(ahead)) - frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(behind));
                double dx = d.X, dy = d.Y, dl = Math.Sqrt(dx * dx + dy * dy);
                if (dl < 1e-12) continue;
                dx /= dl; dy /= dl;
                float lateral = lateralTiles;
                if (taperEnds)
                {
                    float edge = Mathf.Clamp01(Mathf.Min(u, 1f - u) / .16f);
                    lateral *= Mathf.Lerp(.18f, 1f, edge * edge * (3f - 2f * edge));
                }
                // Right-hand perpendicular in the local east/north frame
                double east = dy * lateral * angle, north = -dx * lateral * angle;
                double cosLat = Math.Max(.25, Math.Cos(c.Latitude));
                pts.Add(new PlanetLocation(c.Longitude + east / cosLat, Math.Max(-1.48, Math.Min(1.48, c.Latitude + north))));
            }
            return pts.Count >= 2 ? pts.ToArray() : null;
        }

        void BuildRail(Link link, ModernLink m)
        {
            m.RailBuilt = true;
            var path = ParallelCorridor(link, .175f, taperEnds: false);
            if (path == null) return;
            var rail = new TownMapRoad(root, map, path, angle, RailHalfWidthTiles);
            rail.SetSurfaceStyle(TownMapRoad.SurfaceStyle.Railway);
            rail.SetRenderQueueOffset(2);
            m.Rail = rail;
            m.StationA = TownArchitecture.TrainStationObject(root, $"{link.A.Name}站").transform;
            m.StationB = TownArchitecture.TrainStationObject(root, $"{link.B.Name}站").transform;
            var trainRoot = m.TrainRoot = TownDemoView.Child(root, $"城际列车_{link.A.Name}-{link.B.Name}");
            // Long city-to-city corridors run 2 opposing 4-car electric trains (one on each track of the double-track line).
            int consistCount = rail.TotalLength >= angle * 4.5 ? 2 : 1;
            m.Trains = new TrainConsist[consistCount];
            for (int ti = 0; ti < consistCount; ti++)
            {
                var cars = new Transform[4];
                for (int c = 0; c < cars.Length; c++)
                {
                    var holder = TownDemoView.Child(trainRoot, c == 0 ? $"电力机车_{ti + 1}" : $"客车车厢_{ti + 1}_{c}");
                    TownArchitecture.ModernVehicleObject(holder, c == 0 ? TownArchitecture.ModernVehicle.TrainLocomotive : TownArchitecture.ModernVehicle.TrainCarriage);
                    cars[c] = holder;
                }
                m.Trains[ti] = new TrainConsist
                {
                    Cars = cars,
                    Dir = ti == 0 ? 1f : -1f,
                    Progress = ti == 0 ? .14f : .72f
                };
            }
        }

        static TownArchitecture.ModernVehicle HighwayVehicleKind(int i) => (i % 7) switch
        {
            0 => TownArchitecture.ModernVehicle.Bus,
            1 => TownArchitecture.ModernVehicle.Taxi,
            2 => TownArchitecture.ModernVehicle.SedanWhite,
            3 => TownArchitecture.ModernVehicle.SedanNavy,
            4 => TownArchitecture.ModernVehicle.SedanSilver,
            5 => TownArchitecture.ModernVehicle.Sedan,
            _ => TownArchitecture.ModernVehicle.SedanWhite
        };

        void BuildHighway(Link link, ModernLink m)
        {
            m.HighwayBuilt = true;
            // Upgrade the existing intercity corridor IN PLACE along its exact centreline (no duplicate dirt road alongside).
            var path = ParallelCorridor(link, 0f, taperEnds: false);
            if (path == null) return;
            var hw = new TownMapRoad(root, map, path, angle, HighwayHalfWidthTiles,
                startHalfWidthInTiles: .046f, endHalfWidthInTiles: .038f);
            hw.SetSurfaceStyle(TownMapRoad.SurfaceStyle.Expressway);
            hw.SetRenderQueueOffset(2);
            m.Highway = hw;
            var trafficRoot = m.TrafficRoot = TownDemoView.Child(root, $"高速车流_{link.A.Name}-{link.B.Name}");
            int count = Mathf.Clamp(Mathf.RoundToInt((float)(hw.TotalLength / (angle * .62))), 8, 28);
            for (int i = 0; i < count; i++)
            {
                var kind = HighwayVehicleKind(i);
                var holder = TownDemoView.Child(trafficRoot, $"{kind}_{i}");
                var model = TownArchitecture.ModernVehicleObject(holder, kind);
                model.transform.localScale = Vector3.one * (kind == TownArchitecture.ModernVehicle.Bus ? 1.0f : 1.15f);
                float laneBias = ((i >> 1) & 1) == 0 ? .42f : .68f;
                m.HighwayTraffic.Add((holder, (i + .5f) / count, (i & 1) == 0 ? 1f : -1f, 2.2f + (i % 3) * .45f, laneBias));
            }
        }

        static void ClearRail(ModernLink m)
        {
            m.Rail?.Dispose();
            m.Rail = null;
            if (m.TrainRoot) UnityEngine.Object.Destroy(m.TrainRoot.gameObject);
            m.TrainRoot = null;
            if (m.StationA) UnityEngine.Object.Destroy(m.StationA.gameObject);
            if (m.StationB) UnityEngine.Object.Destroy(m.StationB.gameObject);
            m.StationA = m.StationB = null;
            m.Trains = null;
        }

        static void ClearTraffic(ModernLink m)
        {
            if (m.TrafficRoot) UnityEngine.Object.Destroy(m.TrafficRoot.gameObject);
            m.TrafficRoot = null;
            m.HighwayTraffic.Clear();
        }

        static void DisposeModern(ModernLink m)
        {
            ClearRail(m);
            m.Highway?.Dispose();
            ClearTraffic(m);
            m.Highway = null;
        }

        void RemoveModern(Link link)
        {
            if (modernLinks.TryGetValue(link, out var m)) { DisposeModern(m); modernLinks.Remove(link); }
        }

        void ClearModern()
        {
            foreach (var m in modernLinks.Values) DisposeModern(m);
            modernLinks.Clear();
        }
    }
}
