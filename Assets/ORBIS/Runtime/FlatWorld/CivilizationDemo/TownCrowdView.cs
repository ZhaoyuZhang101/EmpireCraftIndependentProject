using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Unity.Profiling;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownDemoView
    {
        static readonly ProfilerMarker crowdMarker = new ProfilerMarker("ORBIS.Towns.StreetCrowd");
        TownCrowdResident[] pedestrians = Array.Empty<TownCrowdResident>();
        TownCrowdRoute[] pedestrianRoutes;
        HanTownVillager.StreetArt streetArt;
        TownCrowdOcclusion streetOccluders;
        FlatScrollNavigator streetChart;
        Camera streetCamera;
        City streetCity;
        int streetSurface = -1, streetMonth = -1, streetUrbanRevision = -1, streetTransitRevision = -1, recordedCount;
        bool streetModern;
        Matrix4x4 streetRoot;
        Vector2 atlasStreetCenter;
        float atlasStreetZoom;
        float streetClock;
        bool streetAtlas;
        internal int PedestrianCount => pedestrians.Length;
        internal int PedestriansDrawn { get; private set; }
        internal int PedestrianSubmissions => streetArt?.Submissions ?? 0;
        internal int PedestrianTriangles => streetArt?.Triangles ?? 0;
#if UNITY_EDITOR
        internal Material CrowdPixelIdMaterial { set { if (streetArt != null) streetArt.PixelIds = value; } }
#endif

        void ReleaseCrowd()
        {
            streetArt?.Dispose(); streetArt = null;
            streetOccluders?.Dispose();
            pedestrians = Array.Empty<TownCrowdResident>();
            pedestrianRoutes = null; streetChart = null; streetCamera = null; streetCity = null; streetOccluders = null;
            streetClock = 0; streetMonth = streetSurface = streetUrbanRevision = streetTransitRevision = -1;
            streetModern = false; PedestriansDrawn = recordedCount = 0;
        }

        static bool Eligible(Person p, City city)
        {
            if (p == null || p.City != city || !p.Alive || !p.IsProfessionCitizen || !p.IsAdult()) return false;
            var members = city.World.AW3?.Schools?.Memberships;
            return members == null || !members.TryGetValue(p.Id, out var member) || member == null || !member.Active || !member.InTransit;
        }

        void BindPedestrians(int count)
        {
            bool modernNow = Town.IsModernMetropolis;
            int transitRev = transit?.BuiltTopologyRevision ?? -1;
            if (pedestrianRoutes == null || streetUrbanRevision != Town.UrbanLayoutRevision ||
                streetModern != modernNow || streetTransitRevision != transitRev)
            {
                var routes = new List<TownCrowdRoute>();
                var allStreets = Town.ActiveCrowdStreets();
                int coreCount = Town.Streets.Length;
                for (int i = 0; i < allStreets.Length; i++)
                {
                    var street = allStreets[i];
                    if (street.Use == TownDistrict.CropSoil || street.Use == TownDistrict.Defence || street.Points.Length < 2) continue;
                    float widthMul = modernNow
                        ? (i < coreCount ? (Town.Village ? 1.65f : 2.00f) : 1.65f)
                        : 1f;
                    var route = new TownCrowdRoute(street, Site, widthMul, modernSidewalk: modernNow);
                    if (route.Length >= 2.8f) routes.Add(route);
                }
                if (modernNow && !Town.Village && transit != null)
                {
                    // Also populate sidewalks along inner/mid-ring modern avenues so the new urban districts feel alive!
                    var outerWalks = transit.SidewalkBoulevards;
                    for (int i = 0; i < outerWalks.Count; i++)
                    {
                        var (pts, hw, dist) = outerWalks[i];
                        var route = new TownCrowdRoute(pts, dist, hw * .5f, hw, Site, modernSidewalk: true);
                        if (route.Length >= 6.0f) routes.Add(route);
                    }
                }
                pedestrianRoutes = routes.ToArray();
                streetUrbanRevision = Town.UrbanLayoutRevision;
                streetModern = modernNow;
                streetTransitRevision = transitRev;
                streetChart = null;
            }
            streetCity = Site.City;
            streetMonth = streetCity.World.Month;
            var result = new TownCrowdResident[count];
            recordedCount = 0;
            foreach (var person in streetCity.World.Living)
            {
                if (!Eligible(person, streetCity)) continue;
                result[recordedCount] = MakePedestrian(recordedCount, person);
                if (++recordedCount == count) break;
            }
            for (int i = recordedCount; i < count; i++)
            {
                var street = result[i] = MakePedestrian(i, null);
                street.Household = Town.RegisterStreetResident(street.Person.Id, street.Name, street.Age, street.Female, street.Trade);
            }
            Town.RegisterStreetHouseholds();
            pedestrians = result;
        }

        TownCrowdResident MakePedestrian(int slot, Person record)
        {
            int id = record?.Id ?? TownSettlement.MaxCrew + slot;
            uint seed = TownCrowdResident.Hash(unchecked((uint)Site.Key * 2654435761u + (uint)id * 251u + (record == null ? 0u : 1u)));
            bool meeting = slot % 12 == 8 || slot % 12 == 9;
            TownCrowdRoute route = null;
            if (record != null && slot < 2)
            {
                // Keep a registered city resident on each main street. Roofs over
                // the civic forecourt otherwise readily hide an entire small family.
                route = pedestrianRoutes[Math.Min(slot, pedestrianRoutes.Length - 1)];
            }
            else if (meeting)
            {
                var wanted = (slot / 12 & 1) == 0 ? TownDistrict.Civic : TownDistrict.Housing;
                foreach (var street in pedestrianRoutes) if (street.District == wanted) { route = street; break; }
                route ??= pedestrianRoutes[(slot / 12) % pedestrianRoutes.Length];
            }
            else
            {
                float total = 0;
                foreach (var street in pedestrianRoutes) total += street.Length;
                float distance = TownCrowdResident.Fraction(seed + 2) * total;
                route = pedestrianRoutes[pedestrianRoutes.Length - 1];
                foreach (var street in pedestrianRoutes)
                {
                    distance -= street.Length;
                    if (distance <= 0) { route = street; break; }
                }
            }
            return new TownCrowdResident(Site, slot, record, route, seed, meeting);
        }

        void DrawCrowd(FlatScrollNavigator nav, Camera camera, float delta)
        {
            using var measure = crowdMarker.Auto();
            int dayCount = TownCrowdPopulation.StreetCount(Site.Village, Site.Population, Town.People.Length, false, Town.InternalAreaSqM);
            if (!camera || dayCount == 0)
            {
                if (streetArt != null) ReleaseCrowd();
                return;
            }
            streetArt ??= new HanTownVillager.StreetArt(Site.Family);
            dayCount = Mathf.Min(dayCount, streetArt.Limit);
            int transitRev = transit?.BuiltTopologyRevision ?? -1;
            bool rebind = streetCity != Site.City || streetMonth != Site.City.World.Month ||
                          streetUrbanRevision != Town.UrbanLayoutRevision || streetModern != Town.IsModernMetropolis ||
                          streetTransitRevision != transitRev || pedestrians.Length != dayCount;
            for (int i = 0; !rebind && i < recordedCount; i++) rebind = !Eligible(pedestrians[i].Record, Site.City);
            if (rebind) BindPedestrians(dayCount);
            var rootFrame = Root.localToWorldMatrix;
            bool atlasMoved = nav.IsAtlas && (nav.CenterTile != atlasStreetCenter || nav.PixelsPerTile != atlasStreetZoom);
            if (streetChart != nav || streetSurface != nav.TownSurfaceRevision || streetAtlas != nav.IsAtlas ||
                !streetRoot.Equals(rootFrame) || atlasMoved)
            {
                foreach (var route in pedestrianRoutes) route.Project(nav);
                streetChart = nav; streetSurface = nav.TownSurfaceRevision; streetAtlas = nav.IsAtlas; streetRoot = rootFrame;
                if (nav.IsAtlas) { atlasStreetCenter = nav.CenterTile; atlasStreetZoom = nav.PixelsPerTile; }
            }
            streetClock += Mathf.Clamp(delta, 0, .3f);
            streetCamera = camera;
            streetArt.Begin();
            PedestriansDrawn = 0;
            int active;
            if (!Town.IsNight) active = dayCount;
            else if (Town.CurfewActive) active = 0; // 古代宵禁 / 战时戒严：市民全部归宅，街上仅有巡夜士兵！
            else if (Town.NightLifeStage == TownNightStage.OilLamps) active = Math.Max(2, (dayCount + 4) / 5);
            else if (Town.NightLifeStage == TownNightStage.NightMarket) active = Math.Max(10, (dayCount * 3) / 5);
            else active = Math.Max(14, (dayCount * 3) / 4);
            Rect viewport = camera.pixelRect;
            Vector3 north = Vector3.zero;
            for (int i = 0; i < pedestrians.Length; i++)
            {
                var p = pedestrians[i];
                p.Drawn = false;
                if (i >= active) continue;
                p.AtNight = Town.IsNight;
                p.InNightMarket = Town.HasNightMarket;
                if (!p.Place(streetClock, Site.Scale, out var at, out var frame, out var facing)) continue;
                p.Feet = camera.WorldToScreenPoint(at);
                p.Head = camera.WorldToScreenPoint(at + frame * (Vector3.up * (1.7f * Site.Scale)));
                float radius = Mathf.Clamp(Vector2.Distance(p.Feet, p.Head) * .32f, 2.5f, 19);
                if (p.Feet.z <= 0 || Mathf.Max(p.Feet.x, p.Head.x) + radius < viewport.xMin ||
                    Mathf.Min(p.Feet.x, p.Head.x) - radius > viewport.xMax ||
                    Mathf.Max(p.Feet.y, p.Head.y) + radius < viewport.yMin || Mathf.Min(p.Feet.y, p.Head.y) - radius > viewport.yMax) continue;
                var rotation = frame * Quaternion.Euler(0, Mathf.Atan2(facing.x, facing.y) * Mathf.Rad2Deg, 0);
                streetArt.Add(p, i, Matrix4x4.TRS(at, rotation, Vector3.one * Site.Scale), streetClock);
                p.Drawn = true; PedestriansDrawn++;
                north = frame * Vector3.forward;
            }
            streetArt.Draw(camera, Root.gameObject.layer, nav.IsAtlas ? GeographicUp(Site.Location) : Vector3.zero,
                nav.IsAtlas ? north : Vector3.zero);
        }

        internal bool TryPickStreetPerson(Camera camera, Vector2 screen, out TownPersonRef person)
        {
            person = default;
            if (!InDetail || !camera || Actors == null) return false;
            if (streetArt == null)
            {
                int worker = Hit(camera, screen);
                if (worker >= 0) person = TownPersonRef.Local(worker);
                return person.IsValid;
            }
            if (streetCamera != camera) return false;
            streetOccluders ??= new TownCrowdOcclusion();
            int slot = streetOccluders.Pick(Root, camera, screen, streetArt, Actors);
            if (slot >= TownCrowdPopulation.Capacity) person = TownPersonRef.Local(slot - TownCrowdPopulation.Capacity);
            else if ((uint)slot < pedestrians.Length && pedestrians[slot].Drawn) person = pedestrians[slot].Person;
            return person.IsValid;
        }

        internal bool TryHitPedestrian(Camera camera, Vector2 screen, out TownPersonRef person)
        {
            if (TryPickStreetPerson(camera, screen, out person) && (person.IsRecorded || person.Id >= TownSettlement.MaxCrew)) return true;
            person = default;
            return false;
        }

        internal bool TryGetPedestrian(TownPersonRef person, out TownCrowdResident resident)
        {
            if (InDetail && person.IsValid)
                foreach (var p in pedestrians)
                    if (p.Person == person) { resident = p; return true; }
            resident = null;
            return false;
        }

        internal void MeasureModernSidewalkCompliance(out int total, out int onSidewalk, out int onCarriageway)
        {
            total = onSidewalk = onCarriageway = 0;
            if (pedestrians == null) return;
            for (int i = 0; i < pedestrians.Length; i++)
            {
                var p = pedestrians[i];
                if (p == null || p.Route == null) continue;
                total++;
                if (p.IsOnModernSidewalk) onSidewalk++;
                else if (p.NormalizedLateralRatio < .72f) onCarriageway++;
            }
        }

        internal bool TryGetPedestrianScreen(int slot, out TownPersonRef person, out Vector2 screen)
        {
            if (InDetail && (uint)slot < pedestrians.Length && pedestrians[slot].Drawn)
            {
                var p = pedestrians[slot];
                person = p.Person; screen = Vector2.Lerp(p.Feet, p.Head, .57f);
                return streetCamera && streetCamera.pixelRect.Contains(screen);
            }
            person = default; screen = default; return false;
        }
    }
}
