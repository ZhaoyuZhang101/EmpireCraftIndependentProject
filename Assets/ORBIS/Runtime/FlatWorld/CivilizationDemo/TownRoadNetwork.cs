using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Projects EmpireCraft's intercity roads, locally built village approaches, construction crews
    /// and demand-driven journeys onto the same geographic surface.
    /// </summary>
    internal sealed partial class TownRoadNetwork : IDisposable
    {
        // District sites and their doorsteps use metres. A width in map cells
        // would make an early cart track wider than a six-lane urban avenue.
        float RegionalHalfWidth(TownSite a,TownSite b,bool printed,
            CityStreetAccess left=null,CityStreetAccess right=null)
        {
            bool local=a.Village || b.Village;
            float old=printed ? (local?.034f:.053f) : FlatPhysicalTrees.CartRoadHalfWidthInTiles;
            if(a.District==null && b.District==null)return old;
            float scale=Mathf.Min(a.Scale,b.Scale)/angle;
            if(scale<=0)return old;
            if(!printed)return Mathf.Min(old,1.12f*scale);
            var kind=local?StreetClass.Street:StreetClass.Trunk;
            double fallback=local?1.9:3.2;
            double metres=Math.Min(left?.HalfWidth(kind)??fallback,right?.HalfWidth(kind)??fallback);
            return Mathf.Min(old,(float)Math.Clamp(metres,1.5,local?3.2:5.2)*scale);
        }

        internal sealed class Link
        {
            public TownSite A, B;
            public TownMapRoad Road;
            internal CityStreetAccess AccessA, AccessB;
            internal CityStreetAccess RejectedA, RejectedB;
            internal int StreetRevision = -1;
            internal bool RevisitFork;
            internal TownMapRoad.Leg[] DriveA, DriveB;
            internal CityStreetAccess.Bay? BayA, BayB;
            internal bool SurveyA, SurveyB;
            static double Extent(TownMapRoad.Leg[] legs) => legs==null || legs.Length==0 ? 0 : legs[legs.Length-1].End;
            internal double TripLength => Extent(DriveA) + Road.TotalLength + Extent(DriveB);

            internal PlanetLocation TravelAt(float progress)
            {
                double d = Mathf.Clamp01(progress)*TripLength - Extent(DriveA);
                if (d >= 0 && d <= Road.TotalLength) return Road.At((float)(d / Road.TotalLength));
                bool first = d < 0;
                var legs = first ? DriveA : DriveB;
                if (legs==null || legs.Length==0) return Road.At(first ? 0 : 1);
                double along = first ? -d : d-Road.TotalLength;
                foreach (var leg in legs)
                    if (along <= leg.End) return leg.At((along-leg.Start)/leg.Angle);
                return legs[legs.Length-1].B;
            }
            public RoadConstructionProject Construction;
            public RoadNetwork.RoadPlan Plan;
            public RoadLink EmpireRoad;
            public int CrewId;
            public bool Building => Plan != null ? EmpireRoad.building > 0 : Construction != null && !Construction.Completed;
            public bool Open => Plan != null ? EmpireRoad.grade > 0 : Construction == null || Construction.Completed;
            public float WorkFraction => Plan != null
                ? Mathf.Clamp01(EmpireRoad.progress / Mathf.Max(.001f, Plan.terrain))
                : Construction?.Progress ?? 1f;
            public float Roadhead => Plan != null ? Road.PlanFront(WorkFraction) : WorkFraction;
            public HanTownVillager[] Workers;
            public Transform WorkerCart;
            public readonly List<OverlandDispatch> Dispatches = new List<OverlandDispatch>();
            internal readonly Dictionary<OverlandDispatch,CarrierPath> Carriers = new();
            public readonly Dictionary<long, Transform> DispatchActors = new Dictionary<long, Transform>();
            public readonly Dictionary<long, MeshFilter> CargoModels = new();
            public readonly Dictionary<long, bool> DispatchModern = new Dictionary<long, bool>();
            public float TravelSeconds;
            public float NextDemandPoll;
        }

        readonly Transform root;
        readonly WorldData map;
        readonly EmpireWorld boundWorld;
        readonly FlatMapRenderer mapRenderer;
        readonly TownAstarNavigation paths;
        readonly List<Link> links = new List<Link>();
        readonly List<OverlandDispatch> awaitingRoad = new List<OverlandDispatch>();
        readonly FreightService freight=new FreightService();
        readonly Dictionary<(int,int),Link> projected=new();
        readonly Dictionary<int,bool> unseenSiege=new();
        float siegeRefresh;
        static (int,int) Pair(int a,int b) => a<b ? (a,b) : (b,a);
        readonly List<TownSite> candidates = new List<TownSite>();
        readonly HashSet<int> tried = new HashSet<int>();
        readonly float angle;
        int revision, tileRevision;
        int nextProjectId = 1;

        internal IReadOnlyList<Link> Links => links;
        internal int ActiveConstructionCount { get; private set; }
        internal int ActiveDispatchCount { get; private set; }
        internal int CompletedDispatches { get; private set; }

        public TownRoadNetwork(Transform parent, WorldData world, TownAstarNavigation navigation, FlatMapRenderer mapRenderer,
            EmpireWorld empire = null)
        {
            root = TownDemoView.Child(parent, "城际道路与行旅");
            map = world; paths = navigation; boundWorld = empire;
            this.mapRenderer = mapRenderer;
            angle = (float)PlanetCoordinateSystem.Tau / world.Width;
            revision = world.EffectiveTerrainRevision; tileRevision = world.TileRevision;
        }

        public static double Separation(PlanetLocation a, PlanetLocation b)
        {
            double lat = Math.Sin((a.Latitude - b.Latitude) * .5);
            double lon = Math.Sin((a.Longitude - b.Longitude) * .5);
            return 2 * Math.Asin(Math.Sqrt(Math.Min(1, lat * lat + lon * lon * Math.Cos(a.Latitude) * Math.Cos(b.Latitude))));
        }

        public bool NeedsDiscovery(TownSite site) => !tried.Contains(site.Key);

        internal void RestoreDispatches(EmpireWorld world)
        {
            awaitingRoad.Clear();
            awaitingRoad.AddRange(world.OverlandDispatches);
        }

        // Road geometry is rediscovered near the camera. A saved party keeps moving even before
        // that road is visible again, and attaches to the same two sites in either discovery order.
        void ReconnectDispatches(EmpireWorld world, float dt)
        {
            for (int i = awaitingRoad.Count - 1; i >= 0; i--)
            {
                var trip = awaitingRoad[i];
                if (trip.IsFinished) { awaitingRoad.RemoveAt(i); continue; }
                projected.TryGetValue(Pair(trip.FromSiteKey,trip.ToSiteKey),out var link);
                if (link != null)
                {
                    trip.ForwardOnLink = link.A.Key == trip.FromSiteKey;
                    link.Dispatches.Add(trip);
                    awaitingRoad.RemoveAt(i);
                    continue;
                }
                StepExistingJourney(world, trip, dt);
                if (trip.IsFinished) { awaitingRoad.RemoveAt(i); CompletedDispatches++; }
                else ActiveDispatchCount++;
            }
        }

        // Reuse one blockade check per city for distant freight. Nearby crews and
        // dispatches are still checked against their live link on every update.
        bool Besieged(EmpireWorld world,int id)
        {
            if(unseenSiege.TryGetValue(id,out bool value)) return value;
            return unseenSiege[id]=OverlandEconomyDirector.IsCityUnderAttack(world,id);
        }

        void PollFreight(EmpireWorld world,float dt)
        {
            if(dt<=0f || world==null) return;
            if((siegeRefresh-=dt)<=0f) { unseenSiege.Clear(); siegeRefresh=.25f; }
            freight.Poll(world,dt,awaitingRoad);
        }

        void StepExistingJourney(EmpireWorld world, OverlandDispatch trip, float dt)
        {
            if (Besieged(world, trip.FromCityId) || Besieged(world, trip.ToCityId))
                OverlandEconomyDirector.AbortForSiegeBlockade(world, trip);
            else OverlandEconomyDirector.TickDispatch(world, trip, dt, trip.RoadSpeedMultiplier);
        }

        internal void AdvanceOffscreenJourneys(float dt)
        {
            if (dt <= 0 || boundWorld == null || !ReferenceEquals(boundWorld, EmpireWorld.Current)) return;
            var trips = boundWorld.OverlandDispatches;
            dt = Mathf.Min(dt, .25f);
            PollFreight(boundWorld,dt);
            if(awaitingRoad.Count>0) awaitingRoad.RemoveAll(static d=>d.IsFinished);
            for (int i = trips.Count - 1; i >= 0; i--) StepExistingJourney(boundWorld, trips[i], dt);
        }

        public void CheckTerrain()
        {
            if (revision != map.EffectiveTerrainRevision || tileRevision != map.TileRevision)
            {
                Clear();
                revision = map.EffectiveTerrainRevision; tileRevision = map.TileRevision;
            }
        }

        Link FindLink(int keyA, int keyB)
        {
            for (int i = 0; i < links.Count; i++)
            {
                var l = links[i];
                if ((l.A.Key == keyA && l.B.Key == keyB) || (l.A.Key == keyB && l.B.Key == keyA)) return l;
            }
            return null;
        }

        int LinkCountFor(int key)
        {
            int n = 0;
            for (int i = 0; i < links.Count; i++)
                if (links[i].Plan == null && (links[i].A.Key == key || links[i].B.Key == key)) n++;
            return n;
        }

        public void Discover(TownSite anchor, List<TownSite> sites)
        {
            if (anchor == null || boundWorld != null && !ReferenceEquals(boundWorld, EmpireWorld.Current) || !tried.Add(anchor.Key)) return;
            int maxLinksForSite = anchor.Village ? 1 : 5;
            if (LinkCountFor(anchor.Key) >= maxLinksForSite) return;

            candidates.Clear();
            foreach (var site in sites)
            {
                if (site.Tile == anchor.Tile || FindLink(anchor.Key, site.Key) != null) continue;
                // The local planner connects a rural settlement to its own city. Diplomatic
                // and military intercity routes are exclusively selected by EmpireCraft.
                if (boundWorld != null && (site.Village == anchor.Village || anchor.City == null ||
                    site.City != anchor.City || CityStyleSystem.Roadless(anchor.City))) continue;
                if (site.Village && LinkCountFor(site.Key) != 0) continue;
                if (Separation(anchor.Location, site.Location) < angle * 22) candidates.Add(site);
            }
            if (candidates.Count == 0) return;
            candidates.Sort((a, b) => Separation(anchor.Location, a.Location).CompareTo(Separation(anchor.Location, b.Location)));
            // Always prioritize connecting at least one fellow city first for intercity railways & trunk expressways.
            if (boundWorld == null && !anchor.Village)
            {
                int firstCity = candidates.FindIndex(c => !c.Village);
                if (firstCity > 0)
                {
                    var city = candidates[firstCity];
                    candidates.RemoveAt(firstCity);
                    candidates.Insert(0, city);
                }
            }
            try
            {
                int created = 0;
                foreach (var other in candidates)
                {
                    if (LinkCountFor(anchor.Key) >= maxLinksForSite) break;
                    if (FindLink(anchor.Key, other.Key) != null) continue;
                    if (!paths.TryFindRoad(map, anchor.Tile, other.Tile, out var tiles) || tiles.Length < 2) continue;
                    var points = GateRoad(anchor, other, tiles);
                    var road = new TownMapRoad(root, map, points, angle,
                        halfWidthInTiles: RegionalHalfWidth(anchor, other, false),
                        startHalfWidthInTiles: .63f * anchor.Scale / angle, endHalfWidthInTiles: .63f * other.Scale / angle,
                        roadSymbols: mapRenderer, constructionTiles: tiles);
                    if (!road.HasContinuousGround()) { road.Dispose(); continue; }

                    var project = RoadConstructionProject.Create(
                        nextProjectId++, map, anchor.Key, other.Key,
                        anchor.Name, other.Name, anchor.Realm, anchor.Family, tiles, startAlreadyBuilt: false);
                    road.SetBuildProgress(project.Progress);

                    var link = new Link
                    {
                        A = anchor,
                        B = other,
                        Road = road,
                        Construction = project,
                        CrewId = project.ProjectId,
                        TravelSeconds = Mathf.Max(18f, (tiles.Length - 1) * 7.5f),
                        NextDemandPoll = 0.25f
                    };
                    links.Add(link);
                    projected[Pair(link.A.Key,link.B.Key)]=link;
                    created++;
                    if (links.Count > MaxProjectedLinks)
                    {
                        EvictDistantLink(anchor.Location, link);
                    }
                    if (boundWorld != null) { if (created < candidates.Count) tried.Remove(anchor.Key); break; }
                    if (created >= maxLinksForSite) break;
                }
            }
            finally { if (paths.HasRoadGraph) paths.ReleaseRoad(); }
        }

        void SpawnRoadWorkers(Link link)
        {
            string family = link.Construction?.CultureFamily ?? link.A.Family ?? "Huaxia";
            link.Workers = new HanTownVillager[3];
            for (int i = 0; i < link.Workers.Length; i++)
            {
                var w = HanTownVillager.Create(root, 600 + link.CrewId * 5 + i, family, link.A.Key ^ (3117 + i * 29));
                w.SetGuardRole(TownGuardRole.Civilian);
                w.name = $"筑路工人_{link.A.Name}_{i + 1}";
                link.Workers[i] = w;
            }
            link.WorkerCart = TownArchitecture.Party(root, cart: true).transform;
            link.WorkerCart.name = $"筑路料车_{link.A.Name}";
        }

        static void ReleaseRoadWorkers(Link link)
        {
            if (link.Workers != null)
            {
                for (int i = 0; i < link.Workers.Length; i++)
                    if (link.Workers[i])
                    {
                        link.Workers[i].gameObject.SetActive(false);
                        UnityEngine.Object.Destroy(link.Workers[i].gameObject);
                    }
                link.Workers = null;
            }
            if (link.WorkerCart)
            {
                link.WorkerCart.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(link.WorkerCart.gameObject);
                link.WorkerCart = null;
            }
        }

        PlanetLocation[] GateRoad(TownSite a, TownSite b, int[] tiles)
        {
            // Intermediate A* tiles stay on the geographic route. At a settlement
            // approach the gate along its normal so a curved road cannot cut the wall.
            // From the gate it runs on to the centre: a young town's streets do not yet
            // reach the full plan's wall, and the road must still meet them.
            var points = new PlanetLocation[tiles.Length + 4];
            for (int i = 1; i < tiles.Length - 1; i++)
                points[i + 2] = PlanetCoordinateSystem.FromMapUV(
                    (tiles[i] % map.Width + .5) / map.Width, (tiles[i] / map.Width + .5) / map.Height);
            void End(TownSite site, PlanetLocation toward, int i, int step)
            {
                points[i] = site.Location;
                i += step;
                if (site.Scale <= 0f) { points[i] = points[i + step] = site.Location; return; }
                Vector2 direction = site.LocalMetres(toward);
                var layout = TownFortifications.For(site.Village);
                var gate = layout.Sections[TownFortifications.GateSection(0)];
                float best = float.NegativeInfinity;
                for (int side = 0; side < TownFortifications.Sides; side++)
                {
                    var candidate = layout.Sections[TownFortifications.GateSection(side)];
                    float score = Vector2.Dot(direction, -candidate.Inward) /
                        Vector2.Dot(candidate.Center, -candidate.Inward);
                    if (score > best) { best = score; gate = candidate; }
                }
                points[i] = site.Offset(gate.Center);
                points[i + step] = site.Offset(gate.Center - gate.Inward * 1.9f);
            }
            End(a, tiles.Length > 2 ? points[3] : b.Location, 0, 1);
            End(b, tiles.Length > 2 ? points[points.Length - 4] : a.Location, points.Length - 1, -1);
            return points;
        }

        static readonly Unity.Profiling.ProfilerMarker measureRoutes=new("ORBIS.City.Transport");
        static readonly Unity.Profiling.ProfilerMarker measureRoadSchedule=new("ORBIS.Roads.Schedule");
        static readonly Unity.Profiling.ProfilerMarker measureRoadPublication=new("ORBIS.Roads.Publication");
        static readonly Unity.Profiling.ProfilerMarker measureRoadFreight=new("ORBIS.Roads.FreightAccess");
        static readonly Unity.Profiling.ProfilerMarker measureRoadLedger=new("ORBIS.Roads.Ledger");
        static readonly Unity.Profiling.ProfilerMarker measureRoadSurvey=new("ORBIS.Roads.Survey");
        static readonly Unity.Profiling.ProfilerMarker measureRoadRefresh=new("ORBIS.Roads.Refresh");
        static readonly Unity.Profiling.ProfilerMarker measureRoadTransport=new("ORBIS.Roads.Transport");
        static readonly Unity.Profiling.ProfilerMarker measureRoadWorkers=new("ORBIS.Roads.Crews");
        static readonly Unity.Profiling.ProfilerMarker measureRoadCrewSpawn=new("ORBIS.Roads.CrewSpawn");
        static readonly Unity.Profiling.ProfilerMarker measureRoadCrewPose=new("ORBIS.Roads.CrewPose");
        static readonly Unity.Profiling.ProfilerMarker measureRoadVehicles=new("ORBIS.Roads.Vehicles");
        static readonly Unity.Profiling.ProfilerMarker measureRoadSymbols=new("ORBIS.Roads.Symbols");

        /// <summary>
        /// Steps real road construction workers (extending TownMapRoad progressively behind them!)
        /// and evaluates genuine economic/demographic demand for Caravans, Village Supply & Population Migration.
        /// </summary>
        public void Draw(FlatScrollNavigator nav, PlanetLocation center, float visibleRadius, float time, Camera camera, TownDemoHud hud,
            bool showParties, bool labels, EmpireWorld empire = null, float stepDt = 0f, bool advancing = true)
        {
            using var zone=measureRoutes.Auto();
            if (boundWorld != null && (!ReferenceEquals(empire, boundWorld) || !ReferenceEquals(empire, EmpireWorld.Current)))
            {
                Hide();
                return;
            }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            ActiveConstructionCount = 0;
            ActiveDispatchCount = 0;
            MaxActiveRoadCrewScaleRatio = 0f;
            using(measureRoadSchedule.Auto())BeginModernFrame(nav,center,visibleRadius,showParties,empire);
            float simDt = advancing ? Mathf.Clamp(stepDt, 0f, 0.25f) : 0f;
            completedStreets.Clear();
            using(measureRoadPublication.Auto())JoinPublishedStreets();
            using(measureRoadFreight.Auto())StepApproaches();
            using(measureRoadLedger.Auto())
            {
                if (boundWorld != null) { SyncEmpireLinks(); PollFreight(boundWorld,simDt); }
                if (empire != null && awaitingRoad.Count > 0) ReconnectDispatches(empire, simDt);
            }

            for (int li = 0; li < links.Count; li++)
            {
                var link = links[li];
                bool nearby = Separation(center, link.Road.At(.5f)) <= visibleRadius + angle * 3 + link.Road.TotalLength * .5;
                bool linkBlockaded = empire != null &&
                    (OverlandEconomyDirector.IsCityUnderAttack(empire, link.A.City) ||
                     OverlandEconomyDirector.IsCityUnderAttack(empire, link.B.City));

                // 1. Advance real Road Construction Project & progressively reveal the road behind the workers!
                // Halt & evacuate civilian road workers whenever either connected city is under siege/attack.
                var proj = link.Construction;
                if (link.Building && !linkBlockaded)
                {
                    ActiveConstructionCount++;
                    if (proj != null && simDt > 0f)
                    {
                        proj.Tick(map, simDt, stampWorldRoad: true);
                        link.Road.SetBuildProgress(proj.Progress);
                    }
                }
                if (!link.Building && link.Workers != null) ReleaseRoadWorkers(link);
                if (proj?.Completed == true) link.Road.SetBuildProgress(1f);

                if(nearby)
                using(measureRoadSurvey.Auto())
                {
                    link.Road.SurveyStreet(StreetMaps,link.A,link.B,link.AccessA,link.AccessB,
                        link.Open && !link.Building && link.RejectedA==null && link.RejectedB==null,corridor,StreetView);
                    if(link.Road.StreetJoin!=null)completedStreets.Add(link.Road.StreetJoin);
                }
                link.Road.ShowSurvey=link.Building && !linkBlockaded && link.Construction!=null &&
                    (link.A.District!=null || link.B.District!=null) && (link.AccessA!=null || link.AccessB!=null) &&
                    link.RejectedA==null && link.RejectedB==null;
                using(measureRoadRefresh.Auto())link.Road.Refresh(nearby ? nav : null);
                // Industrial railways & modern expressways paralleling the old post road
                using(measureRoadTransport.Auto())DrawModernTransport(link, nav, nearby, simDt, showParties);

                // 2. Render 3D Road Construction Crew working right at the live advancing roadhead (evacuated during siege!)
                if (link.Building)
                using(measureRoadWorkers.Auto())
                {
                    bool visible = !linkBlockaded && nearby && showParties;
                    if (visible || link.Workers != null) DrawRoadWorkers(link, nav, camera, hud, visible, labels, time);
                }

                // 3. Demand-driven Caravans, Village Procurement & Population Migration (ZERO fake loops, SEVERED during siege!)
                if (empire != null)
                using(measureRoadVehicles.Auto())
                {
                    bool poll = !linkBlockaded && simDt > 0f && link.Open && link.Plan==null &&
                        (link.NextDemandPoll -= simDt) <= 0f && link.Dispatches.Count < 2;
                    if (poll || link.Dispatches.Count > 0)
                        StepLinkJourneys(link,empire,nav,camera,hud,nearby,showParties,labels,linkBlockaded,simDt,poll);
                }
            }
            if (mapRenderer) using(measureRoadSymbols.Auto())mapRenderer.FlushRoadSymbols();
        }

        void StepLinkJourneys(Link link,EmpireWorld empire,FlatScrollNavigator nav,Camera camera,TownDemoHud hud,
            bool nearby,bool showParties,bool labels,bool linkBlockaded,float simDt,bool poll)
        {
            if (linkBlockaded)
            {
                // Sever all external passages immediately when either city is under attack: recall/shelter any in-transit wagons!
                for (int di = link.Dispatches.Count - 1; di >= 0; di--)
                {
                    var d = link.Dispatches[di];
                    OverlandEconomyDirector.AbortForSiegeBlockade(empire, d);
                    if (link.DispatchActors.TryGetValue(d.Id, out var blockedActor))
                    {
                        if (blockedActor) UnityEngine.Object.Destroy(blockedActor.gameObject);
                        link.DispatchActors.Remove(d.Id);
                        link.DispatchModern.Remove(d.Id);
                        link.CargoModels.Remove(d.Id);
                    }
                    link.Carriers.Remove(d);
                    link.Dispatches.RemoveAt(di);
                }
                return;
            }

            if (poll)
            {
                link.NextDemandPoll = 2.6f;
                var created = OverlandEconomyDirector.TryCreateDemandDispatch(
                    empire,
                    link.A.Key, link.A.Village, link.A.Name, link.A.City?.Id ?? -1, link.A.Realm, link.A.Family,
                    link.B.Key, link.B.Village, link.B.Name, link.B.City?.Id ?? -1, link.B.Realm, link.B.Family,
                    link.TravelSeconds);
                if (created != null) link.Dispatches.Add(created);
            }

            float roadMul = link.Open ? 1f : .45f;
            for (int di = link.Dispatches.Count - 1; di >= 0; di--)
            {
                var d = link.Dispatches[di];
                // The near layer and the follower have sampled this clock
                // already. Keep that same pose while advancing the ledger.
                var carrier=nearby && showParties && d.IsFreight ? ProjectCarrier(link,d) : null;
                bool loaded=carrier!=null && d.LoadFraction>.35f;
                if (simDt > 0f)
                    OverlandEconomyDirector.TickDispatch(empire, d, simDt, roadMul);

                if (d.IsFinished)
                {
                    CompletedDispatches++;
                    if (link.DispatchActors.TryGetValue(d.Id, out var doneActor))
                    {
                        if (doneActor) UnityEngine.Object.Destroy(doneActor.gameObject);
                        link.DispatchActors.Remove(d.Id);
                        link.DispatchModern.Remove(d.Id);
                        link.CargoModels.Remove(d.Id);
                    }
                    link.Carriers.Remove(d);
                    link.Dispatches.RemoveAt(di);
                    continue;
                }

                ActiveDispatchCount++;
                if (!nearby || !showParties || StreetView?.HasCarrier(d)==true)
                {
                    if (link.DispatchActors.TryGetValue(d.Id,out var sleeping) && sleeping && sleeping.gameObject.activeSelf)
                        sleeping.gameObject.SetActive(false);
                    continue;
                }
                bool wantModern = LinkUsesModernVehicles(link);
                if (!link.DispatchModern.TryGetValue(d.Id, out bool isModern) || isModern != wantModern)
                {
                    if (link.DispatchActors.TryGetValue(d.Id, out var oldActor) && oldActor)
                        UnityEngine.Object.Destroy(oldActor.gameObject);
                    link.DispatchActors[d.Id] = CreateDispatchActor(d, wantModern);
                    link.DispatchModern[d.Id] = wantModern;
                    if (d.IsFreight) link.CargoModels[d.Id]=link.DispatchActors[d.Id].GetComponent<MeshFilter>();
                }
                if (!link.DispatchActors.TryGetValue(d.Id, out var actor) || !actor) continue;
                if (d.IsFreight && link.CargoModels.TryGetValue(d.Id,out var filter) && filter)
                {
                    var visual=TownArchitecture.CarrierIcon(wantModern,loaded);
                    if(filter.sharedMesh!=visual)filter.sharedMesh=visual;
                }
                float prog = carrier?.Station ?? Mathf.Clamp01(d.LinkProgress);
                var loc = carrier?.At(prog) ?? link.TravelAt(prog);
                float townScale = Mathf.Max(link.A.Scale, link.B.Scale);
                if (townScale <= 0f) townScale = angle / 65f;
                // Cap regional map icons relative to real settlement scale so zoomed-out carts never balloon and clip villages!
                float maxDispatchScale = wantModern
                    ? HighwayHalfWidthTiles * angle * .26f / .56f
                    : townScale * 2.10f;
                float rawScale = angle * (wantModern ? 3.85f : 7.0f) / Mathf.Max(1f, nav.PixelsPerTile);
                float scale = Mathf.Clamp(rawScale, townScale * (wantModern ? .95f : 1.15f), maxDispatchScale);
                scale = nav.StreetModelScale(scale,angle,wantModern ? 1.8f : 1.24f);
                if (!TownDemoView.Place(actor, nav, loc, scale)) continue;

                bool increasing = carrier?.Forward ?? (d.ForwardOnLink!=d.Returning);
                float look = carrier==null ? .003f : (float)(1.17*townScale/Math.Max(1e-10,carrier.Length));
                if(!increasing)look=-look;
                var ahead = carrier?.At(prog+look) ?? link.TravelAt(prog+look);
                var behind = carrier?.At(prog-look) ?? link.TravelAt(prog-look);
                var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
                var dir = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(ahead));
                var tail = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(behind));
                actor.rotation *= Quaternion.Euler(0f, (float)Math.Atan2(dir.X-tail.X, dir.Y-tail.Y) * Mathf.Rad2Deg, 0f);
                float laneOff = wantModern && carrier==null ? DispatchLaneOffsetRadians(link) : 0f;
                if (laneOff != 0f) actor.position += actor.right * laneOff;

                if (labels)
                {
                    var pt = camera.WorldToScreenPoint(actor.position);
                    if (pt.z > 0f) hud.Pin(false, d.MapCaption(), pt, 18f);
                }
            }
        }

        Transform CreateDispatchActor(OverlandDispatch d, bool modern)
        {
            if(d.IsFreight) return TownArchitecture.SupplyVehicle(root,modern).transform;
            Transform tr;
            if (modern)
            {
                var kind = d.UsesWagon || d.PartySize >= 8
                    ? TownArchitecture.ModernVehicle.Bus
                    : (d.Id & 1) == 0 ? TownArchitecture.ModernVehicle.SedanWhite : TownArchitecture.ModernVehicle.SedanNavy;
                var holder = TownDemoView.Child(root, $"{d.KindTitle()}_{d.Id}_{d.FromName}->{d.ToName}");
                var model = TownArchitecture.ModernVehicleObject(holder, kind);
                model.transform.localScale = Vector3.one * (kind == TownArchitecture.ModernVehicle.Bus ? 1.0f : 1.15f);
                tr = holder;
            }
            else
            {
                tr = TownArchitecture.Party(root, cart: d.UsesWagon).transform;
                tr.name = $"{d.KindTitle()}_{d.Id}_{d.FromName}->{d.ToName}";
            }
            return tr;
        }

        internal float MaxActiveRoadCrewScaleRatio { get; private set; }

        void DrawRoadWorkers(Link link, FlatScrollNavigator nav, Camera camera, TownDemoHud hud, bool visible, bool labels, float time)
        {
            float head = link.Roadhead;
            float townScale = Mathf.Max(link.A.Scale, link.B.Scale);
            if (townScale <= 0f) townScale = angle / 65f;
            // Strictly bound worker & cart world scale so zoomed-out road crews fit neatly inside the road
            // and NEVER balloon 10-16x larger than surrounding village squares or houses!
            float workerScale = Mathf.Clamp(angle * 9.5f / Mathf.Max(1f, nav.PixelsPerTile), townScale * 1.35f, townScale * 2.10f);
            float cartScale = Mathf.Clamp(angle * 7.2f / Mathf.Max(1f, nav.PixelsPerTile), townScale * 1.10f, townScale * 1.95f);
            workerScale = nav.StreetModelScale(workerScale,angle);
            cartScale = nav.StreetModelScale(cartScale,angle,1.24f);
            if (visible)
                MaxActiveRoadCrewScaleRatio = Mathf.Max(MaxActiveRoadCrewScaleRatio, Mathf.Max(workerScale, cartScale) / Mathf.Max(1e-7f, townScale));

            double roadLen = Math.Max(1e-6, link.Road.TotalLength);
            float cartBack = Mathf.Min(head, (float)(3.4 * cartScale / roadLen));
            var behind = link.Road.At(Mathf.Clamp01(head - cartBack));
            var flank = link.Road.At(Mathf.Clamp01(head + (float)(-.75 * workerScale / roadLen)));
            var lead = link.Road.At(Mathf.Clamp01(head + (float)(1.45 * workerScale / roadLen)));

            // The link's broad radius includes both towns and three extra tiles.
            // On the flat chart project the actual two worker stations and cart
            // before creating three articulated actors. Include their lateral
            // stance, tools, shadows and the interaction radius at the edge.
            if (link.Workers == null)
            {
                if (camera && camera.orthographic && !nav.IsAtlas)
                {
                    var rect = camera.pixelRect;
                    float margin = 16f + 10f * Mathf.Max(workerScale,cartScale) * nav.PixelsPerTile / angle;
                    if (!nav.TryTownSurface(lead,camera,rect,margin,out _,out _) &&
                        !nav.TryTownSurface(flank,camera,rect,margin,out _,out _) &&
                        !nav.TryTownSurface(behind,camera,rect,margin,out _,out _)) return;
                }
                using(measureRoadCrewSpawn.Auto()) SpawnRoadWorkers(link);
            }
            using(measureRoadCrewPose.Auto())
                PoseRoadWorkers(link,nav,camera,hud,visible,labels,time,head,lead,flank,behind,workerScale,cartScale);
        }

        void PoseRoadWorkers(Link link,FlatScrollNavigator nav,Camera camera,TownDemoHud hud,bool visible,bool labels,
            float time,float head,PlanetLocation lead,PlanetLocation flank,PlanetLocation behind,float workerScale,float cartScale)
        {
            var loc = link.Road.At(head);
            var ahead = link.Road.At(Mathf.Clamp01(head + 0.008f));
            var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
            var dir = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(ahead));
            float yaw = (float)Math.Atan2(dir.X, dir.Y) * Mathf.Rad2Deg;

            // Either endpoint may supply the crew. Reliable even before a
            // settlement has loaded or when a preview changes the local era.
            int CrewEra(TownSite site, CityStreetAccess access)
            {
                var town = site == null ? null : SettlementOf?.Invoke(site);
                return Math.Max(town?.WardrobeEra ?? -1, access?.Era ?? -1);
            }
            int era = Math.Max(CrewEra(link.A, link.AccessA), CrewEra(link.B, link.AccessB));

            // Place 3 articulated 3D workers around the advancing roadhead actively hammering/paving!
            for (int i = 0; i < link.Workers.Length; i++)
            {
                var w = link.Workers[i];
                if (!w) continue;
                if (!visible) { if (w.gameObject.activeSelf) w.gameObject.SetActive(false); continue; }
                w.SetConstructionEra(era < 0 ? 2 : era);
                float lat = (i - 1) * 0.78f;
                var wLoc = i == 1 ? lead : flank;
                if (!TownDemoView.Place(w.transform, nav, wLoc, workerScale)) continue;
                var right = w.transform.right;
                w.transform.position += right * (lat * workerScale);
                w.transform.rotation *= Quaternion.Euler(0f, yaw + (i == 0 ? 26f : i == 2 ? -26f : 0f), 0f);
                var n = PlanetCoordinateSystem.SurfaceNormal(wLoc);
                w.SetMapFooting(new Vector3((float)n.X, (float)n.Y, (float)n.Z), nav.IsAtlas ? w.transform.forward : Vector3.zero);
                bool stepFwd = Mathf.Sin(time * 2.4f + i * 1.1f) > 0.45f;
                w.SetMotion(stepFwd ? 0.55f : 0f, !stepFwd);
            }

            if (link.WorkerCart)
            {
                if (!visible) { if (link.WorkerCart.gameObject.activeSelf) link.WorkerCart.gameObject.SetActive(false); }
                else if (TownDemoView.Place(link.WorkerCart, nav, behind, cartScale))
                    link.WorkerCart.rotation *= Quaternion.Euler(0f, yaw, 0f);
            }

            if (visible && labels && link.Workers.Length > 1 && link.Workers[1] && link.Workers[1].gameObject.activeInHierarchy)
            {
                var pt = camera.WorldToScreenPoint(link.Workers[1].transform.position);
                if (pt.z > 0f && Vector2.Distance(Input.mousePosition, pt) <= 8f)
                    hud.Pin(false, CrewCaption(link), pt, 20f);
            }
        }

        public bool TryInspectRoadEntity(Camera camera, Vector2 screen, out string summary) =>
            TryInspectRoadEntity(camera,screen,out summary,out _);

        internal bool TryInspectRoadEntity(Camera camera, Vector2 screen, out string summary, out OverlandDispatch freight)
        {
            summary = null;
            freight = null;
            if (!camera) return false;
            if (InspectPassenger(camera,screen,out summary)) return true;
            float best = 36f;
            for (int li = 0; li < links.Count; li++)
            {
                var link = links[li];
                if (link.Building && link.Workers != null && link.Workers.Length > 1 &&
                    link.Workers[1] && link.Workers[1].gameObject.activeInHierarchy)
                {
                    Vector3 scr = camera.WorldToScreenPoint(link.Workers[1].transform.position);
                    if (scr.z > 0f)
                    {
                        float d = Vector2.Distance(screen, new Vector2(scr.x, scr.y));
                        if (d < best)
                        {
                            best = d;
                            freight = null;
                            var p = link.Construction;
                            summary = p == null ? CrewCaption(link) : $"筑路工队（{p.WorkerCount}人）正于 {p.FromName}→{p.ToName} 施工：{p.CurrentTerrainWork}，进度 {Mathf.RoundToInt(p.Progress * 100f)}%"
                                + (p.UsesMountainPass ? "（地形受限，经山口开凿）" : "（沿平缓地形绕避山地）");
                        }
                    }
                }
                for (int di = 0; di < link.Dispatches.Count; di++)
                {
                    var disp = link.Dispatches[di];
                    if (disp.IsFinished) continue;
                    if (!link.DispatchActors.TryGetValue(disp.Id, out var tr) || !tr || !tr.gameObject.activeInHierarchy) continue;
                    Vector3 scr = camera.WorldToScreenPoint(tr.position);
                    if (scr.z > 0f)
                    {
                        float d = Vector2.Distance(screen, new Vector2(scr.x, scr.y));
                        if (d < best)
                        {
                            best = d;
                            freight = disp.IsFreight ? disp : null;
                            summary = $"[{disp.KindTitle()}] {disp.LeaderName}（{disp.PartySize}人）· {disp.DemandReason}";
                        }
                    }
                }
            }
            return summary != null;
        }

        public void Reconcile(IReadOnlyDictionary<int, TownSite> current)
        {
            railSites=current;
            schoolMonth = -1;
            for (int i = links.Count - 1; i >= 0; i--)
            {
                var link = links[i];
                if (current.TryGetValue(link.A.Key, out var a) && current.TryGetValue(link.B.Key, out var b)
                    && TownDemoView.SameGround(a, link.A) && TownDemoView.SameGround(b, link.B)
                    && a.Realm == link.A.Realm && b.Realm == link.B.Realm && a.City == link.A.City && b.City == link.B.City)
                {
                    link.A = a; link.B = b;
                    continue;
                }
                ForgetLink(i);
            }
            tried.Clear();
            if (mapRenderer) mapRenderer.FlushRoadSymbols();
        }

        public void Hide()
        {
            if (!root.gameObject.activeSelf) return;
            HidePioneers();
            foreach (var link in links) link.Road.Refresh(null);
            root.gameObject.SetActive(false);
            if (mapRenderer) mapRenderer.FlushRoadSymbols();
        }
        void ForgetLink(int index)
        {
            var link = links[index];
            ownershipChanged = true;
            tried.Remove(link.A.Key);
            tried.Remove(link.B.Key);
            RemoveModern(link);
            Remove(link);
            links.RemoveAt(index);
        }

        void Remove(Link link)
        {
            projected.Remove(Pair(link.A.Key,link.B.Key));
            link.Road.Dispose();
            ReleaseRoadWorkers(link);
            foreach (var tr in link.DispatchActors.Values)
                if (tr) { tr.gameObject.SetActive(false); UnityEngine.Object.Destroy(tr.gameObject); }
            link.DispatchActors.Clear();
            link.DispatchModern.Clear();
            link.CargoModels.Clear();
            // Changing terrain, camera focus or a slot discards geometry only. Cargo
            // remains in transit at its saved progress and can attach to the new strip.
            foreach (var dispatch in link.Dispatches) if (!dispatch.IsFinished) awaitingRoad.Add(dispatch);
            link.Dispatches.Clear();
            link.Carriers.Clear();
        }

        public void Clear()
        {
            approach?.Dispose(); approach=null;
            HidePioneers(); ClearScholars(); ClearHouseholds(); ClearModern(); ClearDistrictJoins();
            foreach (var link in links) Remove(link);
            links.Clear(); tried.Clear();
            if (mapRenderer) mapRenderer.FlushRoadSymbols();
        }
        public void Dispose()
        {
            Clear(); awaitingRoad.Clear();
            if (root) { root.gameObject.SetActive(false); UnityEngine.Object.Destroy(root.gameObject); }
        }
    }
}
