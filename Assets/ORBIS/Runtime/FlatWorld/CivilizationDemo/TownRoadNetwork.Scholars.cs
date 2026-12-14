using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        sealed class ScholarParty
        {
            public AW3ScholarJourneyRecord Journey;
            public AW3ScholarRoute Route;
            public TownMapRoad.Leg[] Legs;
            public TownSite From, To;
            public int StartParcel, Parcel, StartLayout, Layout;
            public Transform Actor;
            public AW3TravelTransportMode Mode;
            public string Caption, Destination;
        }

        readonly Dictionary<long, ScholarParty> scholars = new();
        readonly Dictionary<(int,int,AW3TravelTransportMode), AW3ScholarRoute> scholarRoutes = new();
        readonly List<long> retiredScholars = new();
        readonly HashSet<AW3ScholarRoute> liveRoutes = new();
        readonly Queue<AW3ScholarRoute> routeJobs = new();
        readonly List<AW3ScholarRoute> observedRoutes = new();
        int nextObserved;
        int schoolMonth = -1, journeyCount = -1, schoolCount = -1;

        static bool OnJourney(EmpireWorld world, AW3ScholarJourneyRecord j)
        {
            if (j == null || !j.Active || j.DepartureMonth > world.Month || j.ArrivalMonth <= world.Month ||
                (uint)j.PersonId >= world.People.Count || world.People[j.PersonId]?.Alive != true ||
                (uint)j.FromCityId >= world.Cities.Count || (uint)j.ToCityId >= world.Cities.Count ||
                world.Cities[j.FromCityId]?.Alive != true || world.Cities[j.ToCityId]?.Alive != true) return false;
            return world.AW3.Schools.Memberships.TryGetValue(j.PersonId, out var member) &&
                member != null && member.Active && member.ActiveJourneyId == j.JourneyId;
        }

        void UpdateScholars(EmpireWorld world, Dictionary<int, TownSettlement> towns)
        {
            var schools = world.AW3.Schools;
            schoolMonth = world.Month; journeyCount = schools.Journeys.Count; schoolCount = schools.Academies.Count;
            retiredScholars.Clear();
            foreach (var pair in scholars)
                if (!OnJourney(world, pair.Value.Journey) || !schools.Journeys.Contains(pair.Value.Journey)) retiredScholars.Add(pair.Key);
            foreach (long id in retiredScholars) { ReleaseActor(scholars[id]); scholars.Remove(id); }
            liveRoutes.Clear();
            foreach (var j in schools.Journeys)
            {
                if (!OnJourney(world, j) || !towns.TryGetValue(j.FromCityId, out var fromTown) ||
                    !towns.TryGetValue(j.ToCityId, out var toTown)) continue;
                var from = fromTown.Site; var to = toTown.Site;
                if (from == null || to == null) continue;
                var key = (from.Tile, to.Tile, j.TransportMode);
                if (!scholarRoutes.TryGetValue(key, out var route))
                {
                    route = new AW3ScholarRoute(world, from.Tile, to.Tile, j.TransportMode);
                    scholarRoutes.Add(key, route);
                    if (!route.Finished) routeJobs.Enqueue(route);
                }
                liveRoutes.Add(route);
                if (!scholars.TryGetValue(j.JourneyId, out var party))
                {
                    party = new ScholarParty { Journey = j };
                    scholars.Add(j.JourneyId, party);
                }
                int startParcel = from.Scale > 0 ? fromTown.AcademyParcelIndex(j.FromAcademyId) : -1;
                var destination = AW3SchoolAdapter.GetJourneyDestinationAcademy(world,j);
                int parcel = to.Scale > 0 && destination != null ? toTown.AcademyParcelIndex(destination.AcademyId) : -1;
                if (party.Destination != destination?.Name) { party.Destination = destination?.Name; party.Caption = null; }
                if (party.Route != route || !TownDemoView.SameGround(party.From, from) || !TownDemoView.SameGround(party.To, to) ||
                    party.StartParcel != startParcel || party.StartLayout != fromTown.LayoutPlan ||
                    party.Parcel != parcel || party.Layout != toTown.LayoutPlan) party.Legs = null;
                party.From = from; party.To = to; party.Route = route; party.Parcel = parcel; party.Layout = toTown.LayoutPlan;
                party.StartParcel = startParcel; party.StartLayout = fromTown.LayoutPlan;
            }
            if (liveRoutes.Count != scholarRoutes.Count)
            {
                var retired = new List<(int,int,AW3TravelTransportMode)>();
                foreach (var pair in scholarRoutes) if (!liveRoutes.Contains(pair.Value)) retired.Add(pair.Key);
                foreach (var key in retired) scholarRoutes.Remove(key);
            }
        }

        PlanetLocation TileLocation(int tile) => PlanetCoordinateSystem.FromMapUV(
            (tile % map.Width + .5) / map.Width, (tile / map.Width + .5) / map.Height);

        TownMapRoad.Leg[] ScholarLegs(ScholarParty party, Dictionary<int, TownSettlement> towns)
        {
            int[] tiles = party.Route.Tiles;
            if (tiles.Length < 2) return Array.Empty<TownMapRoad.Leg>();
            var points = new List<PlanetLocation>(tiles.Length + 12);
            void Gate(TownSite site, PlanetLocation toward, bool destination)
            {
                if (site.Scale <= 0 || !towns.TryGetValue(site.Key, out var town)) { points.Add(site.Location); return; }
                int side = town.ArrivalGate(site.LocalMetres(toward));
                var gate = town.FortificationLayout.Sections[TownFortifications.GateSection(side)];
                var outside = site.Offset(gate.Center - gate.Inward * 1.9f);
                var access = town.AcademyApproach(side, destination ? party.Parcel : party.StartParcel);
                if (destination)
                {
                    points.Add(outside);
                    foreach (var point in access) points.Add(site.Offset(point));
                }
                else
                {
                    for (int i = access.Length - 1; i >= 0; i--) points.Add(site.Offset(access[i]));
                    points.Add(outside);
                }
            }
            Gate(party.From, tiles.Length > 2 ? TileLocation(tiles[1]) : party.To.Location, false);
            for (int i = 1; i + 1 < tiles.Length; i++) points.Add(TileLocation(tiles[i]));
            Gate(party.To, tiles.Length > 2 ? TileLocation(tiles[tiles.Length - 2]) : party.From.Location, true);
            double distance = 0;
            var legs = new List<TownMapRoad.Leg>(points.Count-1);
            for (int i = 1; i < points.Count; i++)
            {
                var leg = new TownMapRoad.Leg(points[i-1], points[i], distance);
                if (leg.Angle < 1e-10) continue;
                legs.Add(leg); distance = leg.End;
            }
            return legs.ToArray();
        }

        static PlanetLocation Along(TownMapRoad.Leg[] legs, float progress, out TownMapRoad.Leg leg)
        {
            int lo = 0, hi = legs.Length-1;
            double distance = Mathf.Clamp01(progress) * legs[hi].End;
            while (lo < hi)
            {
                int mid = (lo+hi)/2;
                if (legs[mid].End < distance) lo = mid+1; else hi = mid;
            }
            leg = legs[lo];
            return leg.At((distance-leg.Start)/leg.Angle);
        }

        public void DrawScholars(EmpireWorld world, Dictionary<int,TownSettlement> towns,
            FlatScrollNavigator nav, PlanetLocation center, float radius, double day, Camera camera, TownDemoHud hud, bool labels)
        {
            var schools = world.AW3?.Schools;
            if (!AW3Systems.Enabled || schools == null) { if (scholars.Count > 0) ClearScholars(); return; }
            if (schoolMonth != world.Month || journeyCount != schools.Journeys.Count || schoolCount != schools.Academies.Count)
                UpdateScholars(world, towns);
            var driver = EmpireCoreDriver.Instance;
            double month = driver && driver.Runner?.World == world ? driver.Runner.MapMonth(day) : world.Month;
            observedRoutes.Clear();
            if (routeJobs.Count != 0)
            {
                foreach (var party in scholars.Values)
                {
                    if (party.Route.Finished) continue;
                    var direct = new TownMapRoad.Leg(party.From.Location,party.To.Location,0);
                    var nearby = Separation(center,party.From.Location)<radius || Separation(center,party.To.Location)<radius ||
                        Separation(center,direct.At(party.Journey.ProgressAt(month)))<radius+angle*4;
                    if (nearby && !observedRoutes.Contains(party.Route)) observedRoutes.Add(party.Route);
                }
                if (observedRoutes.Count != 0)
                {
                    nextObserved %= observedRoutes.Count;
                    observedRoutes[nextObserved++].Step(256);
                }
            }
            // Rotate searches so even a transoceanic tour cannot stall the map thread or starve another party.
            for (int budget = 384; budget > 0 && routeJobs.Count > 0; budget -= 48)
            {
                var route = routeJobs.Dequeue();
                if (!liveRoutes.Contains(route)) continue;
                route.Step(48);
                if (!route.Finished) routeJobs.Enqueue(route);
            }
            foreach (var party in scholars.Values)
            {
                var j = party.Journey;
                if (!OnJourney(world,j) || !party.Route.Finished) { HideActor(party); continue; }
                // Block scholar traffic from entering/leaving any city currently under siege or enemy attack!
                if (OverlandEconomyDirector.IsCityUnderAttack(world, j.FromCityId) ||
                    OverlandEconomyDirector.IsCityUnderAttack(world, j.ToCityId))
                {
                    HideActor(party);
                    continue;
                }
                party.Legs ??= ScholarLegs(party,towns);
                if (party.Legs.Length == 0) { HideActor(party); continue; }
                var loc = Along(party.Legs, j.ProgressAt(month), out var leg);
                if (Separation(loc,center) > radius || !nav.TryProjectLocationToScreen(loc,out var screen) ||
                    !camera.pixelRect.Contains(screen)) { HideActor(party); continue; }
                var water = FlatGeographicSurface.WaterAt(map,new FlatSeaPoint(
                    PlanetCoordinateSystem.NearestOffset(loc.Longitude,PlanetCoordinateSystem.Tau)*(180/Math.PI),
                    Math.Max(-90,Math.Min(90,loc.Latitude*(180/Math.PI)))));
                var mode = j.TransportMode;
                bool vessel = mode == AW3TravelTransportMode.RiverBoat || mode == AW3TravelTransportMode.OceanShip;
                if (vessel && !AW3ScholarRoute.WaterLeg(mode,water)) mode = AW3TravelTransportMode.FootRetinue;
                if (mode != AW3TravelTransportMode.RiverBoat && mode != AW3TravelTransportMode.OceanShip && water != WaterKind.Land)
                {
                    int tile = FlatScrollMath.Tile(PlanetCoordinateSystem.MapU(loc)*map.Width, PlanetCoordinateSystem.MapV(loc)*map.Height,map.Width,map.Height);
                    if (tile < 0 || water != WaterKind.River || map.Buildings[tile] != Structure.Bridge) { HideActor(party); continue; }
                }
                if (!party.Actor || party.Mode != mode)
                {
                    ReleaseActor(party);
                    party.Actor = TownArchitecture.ScholarParty(root,mode).transform;
                    party.Actor.name = j.PersonName + " · " + AW3SchoolCatalog.TransportModeName(mode);
                    party.Mode = mode;
                    party.Caption = null;
                }
                party.Caption ??= j.PersonName + " · " + AW3SchoolCatalog.TransportModeName(mode) + "\n赴" + (party.Destination ?? j.ToCityName);
                // Keep the transport recognizable on the ordinary map without ballooning over village/city blocks.
                float townScale = Mathf.Max(party.To.Scale,party.From.Scale);
                if (townScale <= 0) townScale = angle / 65f;
                float maxScholarScale = mode == AW3TravelTransportMode.OceanShip ? townScale * 3.8f : townScale * 2.25f;
                float scale = Mathf.Clamp(angle * 6f / Mathf.Max(1f, nav.PixelsPerTile), townScale, maxScholarScale);
                scale = nav.StreetModelScale(scale,angle,mode == AW3TravelTransportMode.OceanShip ? 3.2f : 1f);
                if (!TownDemoView.Place(party.Actor,nav,loc,scale)) continue;
                var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
                var direction = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(leg.B));
                party.Actor.rotation *= Quaternion.Euler(0,(float)Math.Atan2(direction.X,direction.Y)*Mathf.Rad2Deg,0);
                if (labels) hud.PinScholar(j,party.Caption,party.Destination,screen,world,month);
            }
        }

        internal bool TryScholarPosition(long id, float progress, out PlanetLocation location)
        {
            if (scholars.TryGetValue(id,out var party) && party.Legs?.Length > 0)
            { location = Along(party.Legs,progress,out _); return true; }
            location = default; return false;
        }
        internal Transform ScholarActor(long id) => scholars.TryGetValue(id,out var party) ? party.Actor : null;

        internal AW3ScholarJourneyRecord HitScholar(Camera camera, Vector2 screen)
        {
            var ray = camera.ScreenPointToRay(screen);
            float nearest = float.PositiveInfinity;
            AW3ScholarJourneyRecord hit = null;
            foreach (var party in scholars.Values)
            {
                var actor = party.Actor;
                if (!actor || !actor.gameObject.activeInHierarchy || !party.Journey.Active) continue;
                var local = new Ray(actor.InverseTransformPoint(ray.origin),actor.InverseTransformVector(ray.direction).normalized);
                var mesh = actor.GetComponent<MeshFilter>().sharedMesh;
                if (!mesh.bounds.IntersectRay(local, out float entry)) continue;
                float distance = (actor.TransformPoint(local.GetPoint(entry))-ray.origin).sqrMagnitude;
                if (distance < nearest) { nearest = distance; hit = party.Journey; }
            }
            return hit;
        }

        static void HideActor(ScholarParty party)
        { if (party.Actor && party.Actor.gameObject.activeSelf) party.Actor.gameObject.SetActive(false); }
        static void ReleaseActor(ScholarParty party)
        {
            HideActor(party);
            if (party.Actor) UnityEngine.Object.Destroy(party.Actor.gameObject);
            party.Actor = null;
        }
        void ClearScholars()
        {
            foreach (var party in scholars.Values) ReleaseActor(party);
            scholars.Clear(); scholarRoutes.Clear(); routeJobs.Clear(); liveRoutes.Clear();
            schoolMonth = journeyCount = schoolCount = -1;
        }
    }
}
