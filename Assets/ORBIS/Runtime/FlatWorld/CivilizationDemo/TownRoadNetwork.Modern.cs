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

        internal sealed class ConurbationNode
        {
            public Transform Root;
            public PlanetLocation Location;
            public Quaternion Yaw;
            public Vector3 Scale;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        internal sealed class ModernLink
        {
            public TownMapRoad Rail, Highway;
            // The paid district strip already has a surface and owns its
            // construction mask. Borrow it for traffic without owning its mesh.
            public TownMapRoad Collector;
            public TownMapRoad TrafficRoad => Collector??Highway;
            public Transform TrainRoot, TrafficRoot, StationA, StationB, ConurbationRoot;
            public TrainConsist[] Trains;
            public float LastCarSpan;
            public readonly List<(Transform car, float progress, float dir, float speed, float laneBias)> HighwayTraffic = new List<(Transform, float, float, float, float)>();
            public readonly List<ConurbationNode> ConurbationBlocks = new List<ConurbationNode>();
            public readonly List<TownMapRoad> ConurbationRoads = new List<TownMapRoad>();
            public bool RailBuilt, HighwayBuilt, ConurbationBuilt;
            public int ConurbationRev = -1;
        }

        /// <summary>Resolves the live settlement simulation for a site (for technological age & urban radius).</summary>
        internal Func<TownSite, TownSettlement> SettlementOf;
        readonly Dictionary<Link, ModernLink> modernLinks = new Dictionary<Link, ModernLink>();

        const float RailHalfWidthTiles = .074f;
        // The standalone map defined a 4.24 m highway half width at its
        // original metre scale. Convert all parts of the same cross section
        // together, including the tapered ends and local frontage streets.
        float ModernRoadScale => (float)(TownMapRoad.TilesPerRoadMetre(map)/EmpireCraft.Core.SettlementGround.MetreInTiles);
        float HighwayHalfWidthTiles => .072f * ModernRoadScale;
        internal int RailwayCount { get; private set; }
        internal int HighwayCount { get; private set; }
        internal int ActiveTrainCount { get; private set; }
        internal int ConurbationCount { get; private set; }
        internal int ConurbationBlockCount { get; private set; }

        TownModernStage StageOf(TownSite site)
        {
            if (site == null) return TownModernStage.Historic;
            var s = SettlementOf?.Invoke(site);
            return s?.ModernStage ?? TownModernStage.Historic;
        }

        internal bool LinkUsesModernVehicles(Link link)
        {
            if (link == null) return false;
            if(link.AccessA?.Era>=5 || link.AccessB?.Era>=5)return true;
            return StageOf(link.A) >= TownModernStage.Metropolis || StageOf(link.B) >= TownModernStage.Metropolis;
        }

        internal float DispatchLaneOffsetRadians(Link link)
        {
            if (link == null || !modernLinks.TryGetValue(link, out var m) || m.TrafficRoad == null) return 0f;
            return .48f * TrafficWidth(m);
        }

        float TrafficWidth(ModernLink m) => m.Collector!=null ? m.Collector.CollectorTrafficRadius :
            map.NaturalProvinces!=null ? m.Highway.TrafficRadius : HighwayHalfWidthTiles * angle;

        float StationRadians(TownSite site, PlanetLocation toward)
        {
            var s = SettlementOf?.Invoke(site);
            float baseR = s != null
                ? s.UrbanOuterRadiusToward(site.LocalMetres(toward))
                : (site.Village ? 11f : 22f);
            float pad = site.Village ? 3.5f : (s != null && s.IsModernMetropolis ? 6.5f : 5.5f);
            return (baseR + pad) * Mathf.Max(1e-7f, site.Scale);
        }

        /// <summary>
        /// Inner boulevard handoff radius for intercity expressways: joins directly onto the urban core boulevard
        /// (r3N ≈ 98-100m on mature metropolises) with ZERO skinny dirt/post-road gap before the expressway starts!
        /// </summary>
        float HighwayEntryRadians(TownSite site, PlanetLocation toward)
        {
            var s = SettlementOf?.Invoke(site);
            if (site.Village || s == null || !s.IsModernMetropolis)
                return StationRadians(site, toward);
            int mat = s.ModernMaturity;
            float entryR = mat >= 2 ? 102.5f : mat == 1 ? 78f : 58f;
            return entryR * Mathf.Max(1e-7f, site.Scale);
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

        void BeginModernFrame(FlatScrollNavigator nav, PlanetLocation center, float radius, bool showParties,
            EmpireCraft.Core.EmpireWorld empire)
        {
            RailwayCount = HighwayCount = ActiveTrainCount = ConurbationCount = ConurbationBlockCount = 0;
            ReadyPassengerMap(nav,center,radius,showParties,empire);
        }

        internal bool HasRailway(Link link) => link != null && modernLinks.TryGetValue(link, out var m) && m.Rail != null;
        internal bool HasHighway(Link link) => link != null && modernLinks.TryGetValue(link, out var m) && m.TrafficRoad != null;

#if UNITY_EDITOR
        internal ModernLink InspectModernLink(Link link) =>
            link != null && modernLinks.TryGetValue(link, out var infrastructure) ? infrastructure : null;
#endif

        /// <summary>Location of the centre of the first running intercity train (for camera framing & inspection).</summary>
        internal bool TryGetTrainLocation(out PlanetLocation location)
        {
            if(trainHits.Count>0){location=trainHits[0].Location;return true;}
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
            bool asphalt = link.Plan == null ? anyModern : link.EmpireRoad.grade >= 5;
            var baseStyle = asphalt ? TownMapRoad.SurfaceStyle.CityAsphalt : TownMapRoad.SurfaceStyle.Historic;
            if(link.Road.StreetJoin is CityStreetJoin street)
                baseStyle=street.Era>=5 ? TownMapRoad.SurfaceStyle.CityAsphalt : TownMapRoad.SurfaceStyle.UrbanCollector;
            if (link.Road.Style != baseStyle) link.Road.SetSurfaceStyle(baseStyle);

            if (!link.Open) { RemoveModern(link); return; }
            // Railways only connect two distinct cities; cities connect to surrounding villages/towns via expressways only.
            bool betweenCities = !link.A.Village && !link.B.Village;
            // The standalone legacy 3D showcase has no campaign atlas.
            // In the normal game the published passenger map owns the rail.
            bool wantRail = StreetMaps==null && betweenCities && a >= TownModernStage.Industrial && b >= TownModernStage.Industrial &&
                (link.Plan == null || link.EmpireRoad.grade >= 4);
            bool wantHighway = a >= TownModernStage.Metropolis && b >= TownModernStage.Metropolis &&
                (link.Plan == null || link.EmpireRoad.grade >= 5);
            bool wantConurbation = betweenCities && wantHighway && link.Road.TotalLength <= angle * 26.0;
            if (!wantRail && !wantHighway)
            {
                RemoveModern(link);
                return;
            }
            DrawOpenTransport(link,nav,nearby,simDt,showParties,betweenCities,wantRail,wantHighway,wantConurbation);
        }

        void DrawOpenTransport(Link link,FlatScrollNavigator nav,bool nearby,float simDt,bool showParties,
            bool betweenCities,bool wantRail,bool wantHighway,bool wantConurbation)
        {
            if (!modernLinks.TryGetValue(link, out var m))
            {
                if (!nearby) return; // build lazily once the player looks at this corridor
                m = modernLinks[link] = new ModernLink();
            }
            if (wantRail && !m.RailBuilt) BuildRail(link, m);
            if (!wantRail && m.RailBuilt) { ClearRail(m); m.RailBuilt = false; }
            bool collector=StreetMaps!=null && !betweenCities && link.Plan==null;
            if (m.HighwayBuilt && (!wantHighway || collector!=(m.Collector!=null)))
            { m.Highway?.Dispose(); m.Highway = null; ClearTraffic(m); m.HighwayBuilt = false; }
            if (wantHighway && !m.HighwayBuilt) BuildHighway(link, m, collector);
            int conurbRev = (SettlementOf?.Invoke(link.A)?.UrbanLayoutRevision ?? 0) * 97
                ^ (SettlementOf?.Invoke(link.B)?.UrbanLayoutRevision ?? 0) * 31
                ^ (links.Count * 13);
            if (wantConurbation && m.Highway != null && (!m.ConurbationBuilt || m.ConurbationRev != conurbRev))
            {
                if (m.ConurbationBuilt) ClearConurbation(m);
                BuildConurbationBelt(link, m);
                m.ConurbationRev = conurbRev;
            }
            if (!wantConurbation && m.ConurbationBuilt) { ClearConurbation(m); m.ConurbationBuilt = false; m.ConurbationRev = -1; }

            float townScale = Mathf.Max(link.A.Scale, link.B.Scale);
            if (townScale <= 0f) townScale = angle / 65f;
            float scale = Mathf.Max(townScale * 1.6f, angle * 8.0f / Mathf.Max(1f, nav.PixelsPerTile));
            // Each running direction keeps to its own track of the double-track line (right-hand running).
            float trackOffset = RailHalfWidthTiles * .48f * angle;
            float trainScale = Mathf.Min(scale * 1.15f, RailHalfWidthTiles * angle * .56f / .72f);

            if (m.Rail != null)
            {
                m.Rail.PrintAs(StreetMaps!=null ? StreetClass.Rail : null);
                m.Rail.Refresh(nearby ? nav : null);
                RailwayCount++;
                // Grand Shanghai-style Terminus Hub uses exact 1:1 real-metre scale locked to the city blocks & boulevards!
                float scaleA = link.A.Scale > 0f ? link.A.Scale : townScale;
                float scaleB = link.B.Scale > 0f ? link.B.Scale : townScale;
                PlaceStation(m.StationA, nav, m.Rail, 0f, nearby, scaleA);
                PlaceStation(m.StationB, nav, m.Rail, 1f, nearby, scaleB);
            }
            if (m.Highway != null)
            {
                m.Highway.PrintAs(StreetMaps!=null ? StreetClass.Expressway : null);
                m.Highway.Refresh(nearby ? nav : null);
            }
            if(m.TrafficRoad!=null)HighwayCount++;
            if (m.ConurbationBuilt && m.ConurbationBlocks.Count > 0)
            {
                ConurbationCount++;
                ConurbationBlockCount += m.ConurbationBlocks.Count;
                RefreshConurbation(m, nav, nearby && nav != null && nav.PixelsPerTile >= 14f);
            }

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

            // Keep vehicles inside the narrowest part of a farm approach,
            // even when its district has dropped the detailed street mesh.
            if (m.TrafficRoad != null)
            {
                double len = Math.Max(1e-6, m.TrafficRoad.TotalLength);
                float width=TrafficWidth(m);
                // Leave room between the two lanes on either side of the
                // median, using the bus and scaled sedan prototype widths.
                float fraction=m.Collector!=null ? .44f : map.NaturalProvinces!=null ? .245f : .30f;
                float hwCarScale = Mathf.Min(scale * .82f, width * fraction / .56f);
                for (int i = 0; i < m.HighwayTraffic.Count; i++)
                {
                    var (car, progress, dir, spd, laneBias) = m.HighwayTraffic[i];
                    if (!car) continue;
                    float p = Mathf.Repeat(progress + (float)(angle * spd / len) * simDt * dir, 1f);
                    m.HighwayTraffic[i] = (car, p, dir, spd, laneBias);
                    if (!show) { if (car.gameObject.activeSelf) car.gameObject.SetActive(false); continue; }
                    PlaceAlong(car, nav, m.TrafficRoad, p, dir, hwCarScale, (m.Collector!=null?.48f:laneBias) * width);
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

        // Shanghai-style Grand Terminus Hub centered directly over the rail terminus head (t=0 for A, t=1 for B),
        // with +Z facing the city boulevard (Forecourt Plaza reaches right up to the city avenue) and -Z down the tracks!
        void PlaceStation(Transform station, FlatScrollNavigator nav, TownMapRoad rail, float end, bool visible, float scale)
        {
            if (!station) return;
            if (!visible) { if (station.gameObject.activeSelf) station.gameObject.SetActive(false); return; }
            double len = Math.Max(1e-6, rail.TotalLength);
            float dt = Mathf.Clamp((float)(.16 * angle / len), .004f, .05f);
            float t = end < .5f ? 0f : 1f;
            var loc = rail.At(t);
            if (!TownDemoView.Place(station, nav, loc, scale)) return;
            var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
            var nearPt = end < .5f ? rail.At(dt) : rail.At(1f - dt);
            // Direction pointing OUTGOING down the tracks away from this terminus; negate so +Z points INTO the city!
            var outVec = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(nearPt));
            float yaw = (float)Math.Atan2(-outVec.X, -outVec.Y) * Mathf.Rad2Deg;
            station.rotation *= Quaternion.Euler(0f, yaw, 0f);
        }

        /// <summary>
        /// Samples the existing road corridor between the exact settlement boundaries and offsets it sideways.
        /// When <paramref name="taperEnds"/> is true, both ends sweep smoothly back toward the road junction.
        /// </summary>
        PlanetLocation[] ParallelCorridor(Link link, float lateralTiles, bool taperEnds, bool forHighway = false)
        {
            var road = link.Road;
            double len = road.TotalLength;
            if (len <= 0) return null;
            // Already clipped to the outer streets. A second cut would
            // open a gap between the boulevard and its regional approach.
            if (link.AccessA!=null && link.AccessB!=null && len<angle*.42) return null;
            float startR = forHighway ? HighwayEntryRadians(link.A, link.B.Location) : StationRadians(link.A, link.B.Location);
            float endR = forHighway ? HighwayEntryRadians(link.B, link.A.Location) : StationRadians(link.B, link.A.Location);
            if (link.AccessA!=null) startR=0;
            if (link.AccessB!=null) endR=0;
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
            m.StationA = TownArchitecture.TrainStationObject(root, $"{link.A.Name}站", expresswayOnRight: true).transform;
            m.StationB = TownArchitecture.TrainStationObject(root, $"{link.B.Name}站", expresswayOnRight: false).transform;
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

        void BuildHighway(Link link, ModernLink m,bool collector)
        {
            m.HighwayBuilt = true;
            if(collector)m.Collector=link.Road;
            else
            {
                var path = ParallelCorridor(link, 0f, taperEnds: false, forHighway: true);
                if (path == null) return;
                bool cityA = !link.A.Village, cityB = !link.B.Village;
                var hw = new TownMapRoad(root, map, path, angle, HighwayHalfWidthTiles,
                    startHalfWidthInTiles: (cityA ? .070f : .042f)*ModernRoadScale,
                    endHalfWidthInTiles: (cityB ? .070f : .038f)*ModernRoadScale);
                hw.SetSurfaceStyle(TownMapRoad.SurfaceStyle.Expressway);
                hw.SetRenderQueueOffset(2);
                m.Highway = hw;
            }
            var trafficRoot = m.TrafficRoot = TownDemoView.Child(root, $"高速车流_{link.A.Name}-{link.B.Name}");
            int count = Mathf.Clamp(Mathf.RoundToInt((float)(m.TrafficRoad.TotalLength / (angle * .62))), 8, 28);
            for (int i = 0; i < count; i++)
            {
                var kind = HighwayVehicleKind(i);
                var holder = TownDemoView.Child(trafficRoot, $"{kind}_{i}");
                var model = TownArchitecture.ModernVehicleObject(holder, kind);
                model.transform.localScale = Vector3.one * (kind == TownArchitecture.ModernVehicle.Bus ? 1.0f : 1.15f);
                bool inside=((i >> 1) & 1)==0;
                float laneBias=map.NaturalProvinces!=null ? (inside?.45f:.73f) : (inside?.42f:.68f);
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
            m.Collector=null;
        }

        bool IsConurbationLand(PlanetLocation loc, float padRadians)
        {
            bool DryAt(double lon, double lat)
            {
                var pt = new FlatSeaPoint(PlanetCoordinateSystem.NearestOffset(lon, PlanetCoordinateSystem.Tau) * (180 / Math.PI),
                    Math.Max(-90, Math.Min(90, lat * (180 / Math.PI))));
                return FlatGeographicSurface.WaterAt(map, pt) == WaterKind.Land;
            }
            double cosLat = Math.Max(.25, Math.Cos(loc.Latitude));
            double dLon = padRadians / cosLat;
            return DryAt(loc.Longitude, loc.Latitude)
                && DryAt(loc.Longitude + dLon, loc.Latitude + padRadians)
                && DryAt(loc.Longitude - dLon, loc.Latitude + padRadians)
                && DryAt(loc.Longitude + dLon, loc.Latitude - padRadians)
                && DryAt(loc.Longitude - dLon, loc.Latitude - padRadians);
        }

        /// <summary>
        /// Builds an organic Google-Earth Twin-City Conurbation Belt (有机双城连片都市圈带, e.g. 长安—青冈都市圈)
        /// using the EXACT SAME ~20m uniform plot size as Modern Metropolises and Modern Village Townships, with
        /// smooth undulating width, village-hub bulges, green park pockets & strict clearance from all branch highways!
        /// </summary>
        void BuildConurbationBelt(Link link, ModernLink m)
        {
            m.ConurbationBuilt = true;
            if (m.Highway == null || m.Highway.TotalLength <= angle * .5) return;
            var sa = SettlementOf?.Invoke(link.A);
            var sb = SettlementOf?.Invoke(link.B);
            if (sa != null && !sa.ConurbationPartnerNames.Contains(link.B.Name)) sa.ConurbationPartnerNames.Add(link.B.Name);
            if (sb != null && !sb.ConurbationPartnerNames.Contains(link.A.Name)) sb.ConurbationPartnerNames.Add(link.A.Name);

            var beltRoot = m.ConurbationRoot = TownDemoView.Child(root, $"都市圈连片带_{link.A.Name}-{link.B.Name}");
            double len = m.Highway.TotalLength;
            float townScale = Mathf.Max(link.A.Scale, link.B.Scale);
            if (townScale <= 0f) townScale = angle / 65f;

            // EXACT SAME plot pitch & block footprint as TownModernTransitView (~23.0m pitch = 0.39 tiles, 19.6m block)!
            float stepTiles = .39f;
            int steps = Mathf.Clamp(Mathf.FloorToInt((float)(len / (angle * stepTiles))), 6, 56);
            float hubA = ((sa?.StationCoreRadiusToward(link.A.LocalMetres(link.B.Location)) ?? 116f) + 18f) * link.A.Scale;
            float hubB = ((sb?.StationCoreRadiusToward(link.B.LocalMetres(link.A.Location)) ?? 116f) + 18f) * link.B.Scale;

            // Collect ALL village centers near the corridor (from both cities + all linked village sites)
            var avoidVillages = new List<PlanetLocation>(16);
            void AddVillage(PlanetLocation vLoc)
            {
                for (int i = 0; i < avoidVillages.Count; i++)
                    if (Separation(avoidVillages[i], vLoc) < .15 * angle) return;
                avoidVillages.Add(vLoc);
            }
            if (sa?.NeighborVillagesMetres != null)
                for (int i = 0; i < sa.NeighborVillagesMetres.Length; i++)
                    AddVillage(link.A.Offset(sa.NeighborVillagesMetres[i].Offset));
            if (sb?.NeighborVillagesMetres != null)
                for (int i = 0; i < sb.NeighborVillagesMetres.Length; i++)
                    AddVillage(link.B.Offset(sb.NeighborVillagesMetres[i].Offset));
            for (int i = 0; i < links.Count; i++)
            {
                var other = links[i];
                if (other == null) continue;
                if (other.A.Village) AddVillage(other.A.Location);
                if (other.B.Village) AddVillage(other.B.Location);
            }

            // Sample ALL OTHER highway/road polylines AND this corridor's own m.Rail + m.Highway so ZERO blocks ever touch ANY track or road!
            var branchRoadSamples = new List<PlanetLocation>(160);
            var spineSamples = new List<(PlanetLocation Loc, double ClearRad)>(240);
            void SampleRoad(TownMapRoad r, double clearRad)
            {
                if (r == null || !r.HasPath || r.TotalLength <= 0) return;
                int n = Mathf.Clamp(Mathf.CeilToInt((float)(r.TotalLength / (angle * .12))), 12, 180);
                for (int k = 0; k <= n; k++) spineSamples.Add((r.At(k / (float)n), clearRad));
            }
            SampleRoad(m.Rail, .285 * angle);
            SampleRoad(m.Highway, .280 * angle);
            for (int i = 0; i < links.Count; i++)
            {
                var other = links[i];
                if (other == null || ReferenceEquals(other, link) || other.Road == null || !other.Road.HasPath) continue;
                // Only consider roads touching or near this corridor
                double minDist = Math.Min(
                    Math.Min(Separation(other.A.Location, link.A.Location), Separation(other.A.Location, link.B.Location)),
                    Math.Min(Separation(other.B.Location, link.A.Location), Separation(other.B.Location, link.B.Location)));
                if (minDist > len + angle * 4.0) continue;
                int samples = Mathf.Clamp(Mathf.CeilToInt((float)(other.Road.TotalLength / (angle * .14))), 8, 56);
                for (int k = 1; k < samples; k++)
                    branchRoadSamples.Add(other.Road.At(k / (float)samples));
            }

            // 5 lateral bands on BOTH sides at IDENTICAL 0.41-tile (~24m) spacing!
            float[] westLaterals = { -.38f, -.80f, -1.22f, -1.64f, -2.06f };
            float[] eastLaterals = { .52f, .94f, 1.36f, 1.78f, 2.20f };
            var leftFrontage = new List<PlanetLocation>();
            var rightFrontage = new List<PlanetLocation>();
            uint rng = unchecked((uint)((link.A.Key * 73856093) ^ (link.B.Key * 19349663) ^ 0x517cc1b7));
            float NextRand() { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return (rng & 0xffffff) / 16777216f; }
            float pA = (rng & 0xff) * .0245f;
            float pB = ((rng >> 8) & 0xff) * .0245f;
            float pC = ((rng >> 16) & 0xff) * .0245f;

            // Uniform ~19.5m block footprint matching TownModernTransitView's inner & outer superblocks identically!
            float blockWMetres = 19.6f;
            float xzScale = (blockWMetres / 15.8f) * townScale;
            float yScale = .86f * townScale;

            bool InsideCityOwnSprawl(TownSite citySite, TownSettlement st, PlanetLocation loc)
            {
                if (st == null || citySite == null || citySite.Scale <= 0f) return false;
                var local = citySite.LocalMetres(loc);
                float dist = local.magnitude;
                float reach = st.ModernOuterRadiusAt(Mathf.Atan2(local.y, local.x));
                // Handoff right at the feathered outer skirt (reach - 18m) so city grid & corridor weave together with ZERO moat!
                return dist < Mathf.Max(110f, reach - 18f);
            }

            bool HitsBranchRoad(PlanetLocation loc)
            {
                for (int i = 0; i < spineSamples.Count; i++)
                    if (Separation(loc, spineSamples[i].Loc) < spineSamples[i].ClearRad) return true;
                double minClear = .26 * angle;
                for (int i = 0; i < branchRoadSamples.Count; i++)
                    if (Separation(loc, branchRoadSamples[i]) < minClear) return true;
                return false;
            }

            float NearestVillageTiles(PlanetLocation loc)
            {
                double best = double.MaxValue;
                for (int i = 0; i < avoidVillages.Count; i++)
                {
                    double d = Separation(loc, avoidVillages[i]);
                    if (d < best) best = d;
                }
                return best < double.MaxValue ? (float)(best / angle) : 99f;
            }

            for (int si = 1; si < steps; si++)
            {
                float t = si / (float)steps;
                var c = m.Highway.At(t);
                var ahead = m.Highway.At(Mathf.Clamp01(t + .005f));
                var behind = m.Highway.At(Mathf.Clamp01(t - .005f));
                var frame = PlanetCoordinateSystem.LocalFrame(c, default, 1);
                var d = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(ahead))
                      - frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(behind));
                double dx = d.X, dy = d.Y, dl = Math.Sqrt(dx * dx + dy * dy);
                if (dl < 1e-12) continue;
                dx /= dl; dy /= dl;
                float corridorYaw = (float)Math.Atan2(dx, dy) * Mathf.Rad2Deg;
                double cosLat = Math.Max(.25, Math.Cos(c.Latitude));

                PlanetLocation OffsetSide(float latTiles)
                {
                    double east = dy * latTiles * angle, north = -dx * latTiles * angle;
                    return new PlanetLocation(c.Longitude + east / cosLat, Math.Max(-1.48, Math.Min(1.48, c.Latitude + north)));
                }

                bool inOpenCorridor = !InsideCityOwnSprawl(link.A, sa, c) && !InsideCityOwnSprawl(link.B, sb, c);
                if (inOpenCorridor)
                {
                    var lf = OffsetSide(-.60f);
                    var rf = OffsetSide(.74f);
                    if (IsConurbationLand(lf, .04f * angle) && !HitsBranchRoad(lf)) leftFrontage.Add(lf);
                    if (IsConurbationLand(rf, .04f * angle) && !HitsBranchRoad(rf)) rightFrontage.Add(rf);
                }

                // Smooth organic corridor half-width envelope on West & East flanks (bulges near cities & villages, meanders in middle!)
                float endProximity = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Min(t, 1f - t) * 2.4f), 1.4f);
                float westWave = 1.15f + .55f * Mathf.Sin(t * 9.5f + pA) + .35f * Mathf.Cos(t * 17.0f + pB) + .55f * endProximity;
                float eastWave = 1.25f + .50f * Mathf.Cos(t * 8.2f + pB) + .35f * Mathf.Sin(t * 15.5f + pC) + .50f * endProximity;

                void TryPlaceSide(float[] lats, float envTiles, bool isEast)
                {
                    for (int tier = 0; tier < lats.Length; tier++)
                    {
                        float lat = lats[tier];
                        var loc = OffsetSide(lat);
                        double sepA = Separation(loc, link.A.Location);
                        double sepB = Separation(loc, link.B.Location);
                        if (sepA < hubA || sepB < hubB) continue;
                        if (InsideCityOwnSprawl(link.A, sa, loc) || InsideCityOwnSprawl(link.B, sb, loc)) continue;
                        if (!IsConurbationLand(loc, .14f * angle)) continue;

                        float vDistTiles = NearestVillageTiles(loc);
                        // Respect every village's own 34m (~0.58-tile) modern township core — ZERO empty moat and ZERO double-stacking!
                        if (vDistTiles < .58f) continue;
                        if (HitsBranchRoad(loc)) continue;

                        // Smooth organic outer silhouette: bulge warmly around engulfed corridor villages, feather organically elsewhere!
                        float localReach = envTiles + (vDistTiles < 2.2f ? .85f * (1f - vDistTiles / 2.2f) : 0f);
                        float absLat = Mathf.Abs(lat) - (isEast ? .14f : 0f);
                        float edgeRatio = absLat / Mathf.Max(.75f, localReach);
                        float cluster = .50f
                            + .28f * Mathf.Sin(si * .42f + tier * .85f + (isEast ? pB : pA))
                            + .22f * Mathf.Cos(si * .25f - tier * .65f + pC);
                        if (edgeRatio > 1.22f) continue;
                        if (tier == 0 && cluster < .14f) continue; // Occasional green park / interchange breathing room!
                        if (edgeRatio > .68f && cluster < Mathf.Lerp(.20f, .76f, (edgeRatio - .68f) / .54f)) continue;

                        float roll = NextRand();
                        bool nearVillage = vDistTiles < 1.35f;
                        TownArchitecture.ModernBlockKind kind;
                        if (edgeRatio > .86f)
                        {
                            // Feathered green-lawn exurban skirt dissolving smoothly into countryside
                            kind = roll < .78f ? TownArchitecture.ModernBlockKind.SuburbanGreenEdge
                                : TownArchitecture.ModernBlockKind.SuburbanTownhouses;
                        }
                        else if (nearVillage)
                        {
                            // Soft low-rise townhouses & parks wrapping smoothly into corridor villages!
                            kind = roll < .54f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                                : roll < .84f ? TownArchitecture.ModernBlockKind.SuburbanGreenEdge
                                : TownArchitecture.ModernBlockKind.CityPark;
                        }
                        else if (tier == 0)
                        {
                            // Highway & railway frontage: rail-side logistics, commercial sub-centers, residential slabs & green parks
                            kind = roll < .32f ? TownArchitecture.ModernBlockKind.IndustrialLogistics
                                : roll < .52f ? TownArchitecture.ModernBlockKind.CommercialMall
                                : roll < .76f ? TownArchitecture.ModernBlockKind.ResidentialSlabs
                                : roll < .90f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                                : TownArchitecture.ModernBlockKind.CityPark;
                        }
                        else if (tier == 1)
                        {
                            kind = roll < .48f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                                : roll < .68f ? TownArchitecture.ModernBlockKind.MidRiseUrbanGrid
                                : roll < .84f ? TownArchitecture.ModernBlockKind.SuburbanGreenEdge
                                : TownArchitecture.ModernBlockKind.CityPark;
                        }
                        else
                        {
                            kind = roll < .54f ? TownArchitecture.ModernBlockKind.SuburbanGreenEdge
                                : roll < .88f ? TownArchitecture.ModernBlockKind.SuburbanTownhouses
                                : TownArchitecture.ModernBlockKind.CityPark;
                        }

                        var holder = TownDemoView.Child(beltRoot, $"都市圈_{si}_{(isEast ? "E" : "W")}{tier}_{kind}");
                        var model = TownArchitecture.ModernBlockObject(holder, kind, simplified: true);
                        TownArchitecture.SetRegionBlend(model, 1f);
                        float yawSnap = corridorYaw + (((si + tier) & 1) == 0 ? 0f : 180f);
                        float yMul = kind == TownArchitecture.ModernBlockKind.SuburbanTownhouses || kind == TownArchitecture.ModernBlockKind.SuburbanGreenEdge
                            ? (.86f + NextRand() * .16f) : (.78f + NextRand() * .18f);
                        m.ConurbationBlocks.Add(new ConurbationNode
                        {
                            Root = holder,
                            Location = loc,
                            Yaw = Quaternion.Euler(0f, yawSnap, 0f),
                            Scale = new Vector3(xzScale, yScale * yMul, xzScale)
                        });
                    }
                }

                TryPlaceSide(westLaterals, westWave, isEast: false);
                TryPlaceSide(eastLaterals, eastWave, isEast: true);

                // Every 3rd step in the open corridor, add a clean cross-corridor collector street linking both flanks
                if (inOpenCorridor && (si % 3) == 0)
                {
                    var wPt = OffsetSide(-Mathf.Clamp(westWave * .85f, .70f, 1.45f));
                    var ePt = OffsetSide(Mathf.Clamp(eastWave * .85f + .14f, .84f, 1.60f));
                    if (IsConurbationLand(wPt, .04f * angle) && IsConurbationLand(ePt, .04f * angle)
                        && !HitsBranchRoad(wPt) && !HitsBranchRoad(ePt))
                    {
                        var cross = new TownMapRoad(beltRoot, map, new[] { wPt, c, ePt }, angle, .030f*ModernRoadScale);
                        cross.SetSurfaceStyle(TownMapRoad.SurfaceStyle.UrbanCollector);
                        m.ConurbationRoads.Add(cross);
                    }
                }
            }

            if (leftFrontage.Count >= 3)
            {
                var rL = new TownMapRoad(beltRoot, map, leftFrontage.ToArray(), angle, .034f*ModernRoadScale);
                rL.SetSurfaceStyle(TownMapRoad.SurfaceStyle.CityAsphalt);
                m.ConurbationRoads.Add(rL);
            }
            if (rightFrontage.Count >= 3)
            {
                var rR = new TownMapRoad(beltRoot, map, rightFrontage.ToArray(), angle, .034f*ModernRoadScale);
                rR.SetSurfaceStyle(TownMapRoad.SurfaceStyle.CityAsphalt);
                m.ConurbationRoads.Add(rR);
            }
        }

        void RefreshConurbation(ModernLink m, FlatScrollNavigator nav, bool visible)
        {
            if (m.ConurbationRoot && m.ConurbationRoot.gameObject.activeSelf != visible)
                m.ConurbationRoot.gameObject.SetActive(visible);
            if (!visible) return;
            for (int i = 0; i < m.ConurbationRoads.Count; i++)
            {
                m.ConurbationRoads[i].PrintAs(StreetMaps!=null?StreetClass.Street:null);
                m.ConurbationRoads[i].Refresh(nav);
            }
            for (int i = 0; i < m.ConurbationBlocks.Count; i++)
            {
                var b = m.ConurbationBlocks[i];
                if (b.SurfaceRevision != nav.TownSurfaceRevision || nav.IsAtlas)
                {
                    // Pass exact b.Scale.x (planet-radian scale, NEVER 1f!) so conurbation blocks sit flat on the terrain
                    // instead of floating high above the ground and parallax-shifting over the railway/expressway!
                    b.Placed = TownDemoView.Place(b.Root, nav, b.Location, b.Scale.x);
                    if (b.Placed)
                    {
                        b.Root.rotation *= b.Yaw;
                        b.Root.localScale = b.Scale;
                    }
                    b.SurfaceRevision = nav.TownSurfaceRevision;
                }
                if (b.Root.gameObject.activeSelf != b.Placed) b.Root.gameObject.SetActive(b.Placed);
            }
        }

        /// <summary>
        /// Publishes live geographic polylines of nearby railways, expressways and branch highways into each settlement
        /// so TownModernTransitView guarantees ZERO city or village superblocks ever clip any rail track or highway ramp!
        /// </summary>
        internal void SyncExternalCorridorClearance(TownSite site, TownSettlement st)
        {
            if (site == null || st == null || site.Scale <= 0f || (!st.IsModernMetropolis && !st.HasHistoricGreatCityFabric)) return;
            bool historicMode = !st.IsModernMetropolis;
            int sig = links.Count * 131 + modernLinks.Count * 37 + RailwayCount * 17 + HighwayCount * 7 + (historicMode ? 997 : 0);
            if (st.ExternalCorridorRevision == sig && sig > 0) return;
            float maxMetres = site.Village ? 95f : (historicMode ? 175f : 340f);
            double maxRad = maxMetres * site.Scale;
            var buf = new List<(Vector2 Pos, float ClearanceMetres)>(96);
            void AddPolyline(TownMapRoad road, float halfWidthMetres, float minRadiusFromCenter)
            {
                if (road == null || !road.HasPath || road.TotalLength <= 0) return;
                int n = Mathf.Clamp(Mathf.CeilToInt((float)(road.TotalLength / (angle * .12))), 10, 140);
                for (int k = 0; k <= n; k++)
                {
                    var p = road.At(k / (float)n);
                    if (Separation(p, site.Location) > maxRad) continue;
                    var local = site.LocalMetres(p);
                    if (local.magnitude < minRadiusFromCenter) continue;
                    buf.Add((local, halfWidthMetres));
                }
            }
            for (int i = 0; i < links.Count; i++)
            {
                var l = links[i];
                if (l == null) continue;
                bool touches = l.A.Key == site.Key || l.B.Key == site.Key;
                if (!touches && Separation(l.A.Location, site.Location) > maxRad * 3.0
                    && Separation(l.B.Location, site.Location) > maxRad * 3.0) continue;
                if (historicMode)
                {
                    // Protect regional post roads running out of ancient/medieval cities so NO outer ward clips them
                    // and outer ramparts automatically cut monumental city gates where regional roads cross!
                    if (l.Road != null && l.Road.HasPath)
                        AddPolyline(l.Road, 2.55f, 46f);
                }
                else if (modernLinks.TryGetValue(l, out var ml))
                {
                    if (ml.Rail != null) AddPolyline(ml.Rail, 5.2f, site.Village ? 16f : 102f);
                    if (ml.TrafficRoad != null)
                    {
                        bool isVillageBranch = l.A.Village || l.B.Village;
                        AddPolyline(ml.TrafficRoad, isVillageBranch ? 4.4f : 4.8f,
                            site.Village ? 16f : (isVillageBranch ? 105f : 105f));
                    }
                }
                else if (l.Road != null && l.Road.HasPath && (l.A.Village || l.B.Village))
                {
                    AddPolyline(l.Road, 3.8f, site.Village ? 16f : 105f);
                }
            }
            st.ExternalCorridorClearance = buf.Count > 0 ? buf.ToArray() : Array.Empty<(Vector2, float)>();
            st.ExternalCorridorRevision = sig;
        }

        /// <summary>
        /// Programmatic clipping audit: counts any ConurbationBlock overlapping m.Rail or m.Highway.
        /// </summary>
        internal int CountConurbationTrackOverlaps()
        {
            int hits = 0;
            foreach (var m in modernLinks.Values)
            {
                if (!m.ConurbationBuilt || m.ConurbationBlocks.Count == 0) continue;
                var samples = new List<(PlanetLocation Loc, double Clear)>();
                void Sample(TownMapRoad r, double c)
                {
                    if (r == null || !r.HasPath || r.TotalLength <= 0) return;
                    int n = Mathf.Clamp(Mathf.CeilToInt((float)(r.TotalLength / (angle * .10))), 12, 200);
                    for (int k = 0; k <= n; k++) samples.Add((r.At(k / (float)n), c));
                }
                Sample(m.Rail, .21 * angle);
                Sample(m.Highway, .21 * angle);
                for (int i = 0; i < m.ConurbationBlocks.Count; i++)
                {
                    var b = m.ConurbationBlocks[i];
                    for (int s = 0; s < samples.Count; s++)
                        if (Separation(b.Location, samples[s].Loc) < samples[s].Clear) { hits++; break; }
                }
            }
            return hits;
        }

        static void ClearConurbation(ModernLink m)
        {
            for (int i = 0; i < m.ConurbationRoads.Count; i++) m.ConurbationRoads[i].Dispose();
            m.ConurbationRoads.Clear();
            m.ConurbationBlocks.Clear();
            if (m.ConurbationRoot) UnityEngine.Object.Destroy(m.ConurbationRoot.gameObject);
            m.ConurbationRoot = null;
        }

        static void DisposeModern(ModernLink m)
        {
            ClearRail(m);
            m.Highway?.Dispose();
            ClearTraffic(m);
            ClearConurbation(m);
            m.Highway = null;
        }

        void RemoveModern(Link link)
        {
            if (modernLinks.TryGetValue(link, out var m)) { DisposeModern(m); modernLinks.Remove(link); }
        }

        void ClearModern()
        {
            ClearPassengerMap();
            foreach (var m in modernLinks.Values) DisposeModern(m);
            modernLinks.Clear();
        }
    }
}
