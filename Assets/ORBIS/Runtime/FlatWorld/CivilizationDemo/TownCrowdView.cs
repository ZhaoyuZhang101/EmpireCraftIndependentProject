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
        int lastActivePedestrians;
        // Pre-allocated zero-GC scratch buffers for deterministic personal-space anti-clumping separation.
        float[] crowdDist = new float[TownCrowdPopulation.Capacity];
        float[] crowdLane = new float[TownCrowdPopulation.Capacity];
        bool[] crowdReturning = new bool[TownCrowdPopulation.Capacity];
        bool[] crowdStationary = new bool[TownCrowdPopulation.Capacity];
        Vector2[] crowdPos = new Vector2[TownCrowdPopulation.Capacity];
        Vector2[] crowdHeading = new Vector2[TownCrowdPopulation.Capacity];
        Vector2[] crowdAcross = new Vector2[TownCrowdPopulation.Capacity];
        int[] crowdOrder = new int[TownCrowdPopulation.Capacity];
        Vector2[] crewDisplayPos = new Vector2[TownSettlement.MaxCrew];
        bool[] crewDisplayActive = new bool[TownSettlement.MaxCrew];
        HanTownVillager.StreetArt streetArt;
        TownCrowdOcclusion streetOccluders;
        FlatScrollNavigator streetChart;
        Camera streetCamera;
        City streetCity;
        int streetCensus, streetRetinue;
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

        bool Eligible(Person p, City city)
        {
            return city!=null && city.World.Lives.IsPresent(p,city) && p.IsProfessionCitizen && !p.IsRuler() && p.IsAdult() && !displayedKin.Contains(p.Id);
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
                for (int i = 0; i < allStreets.Length; i++)
                {
                    var street = allStreets[i];
                    if (street.Use == TownDistrict.CropSoil || street.Use == TownDistrict.Defence || street.Points.Length < 2) continue;
                    float visualHw = Town.StreetVisualHalfWidth(street, i);
                    var route = new TownCrowdRoute(street.Points, street.Use, street.HalfWidth, visualHw, Site, modernSidewalk: modernNow);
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
            streetCensus=streetCity.World.Residents.Revision(streetCity);
            streetRetinue=streetCity.World.Lives.Revision;
            var result = new TownCrowdResident[count];
            int routeCount = pedestrianRoutes.Length;
            var routeLoads = new int[routeCount];
            var routeCaps = new int[routeCount];
            for (int r = 0; r < routeCount; r++)
                routeCaps[r] = Math.Max(2, Mathf.FloorToInt(pedestrianRoutes[r].Length / (streetModern ? 3.2f : 2.1f)));
            int lastMeetingRoute = -1;
            recordedCount = 0;
            foreach (var person in streetCity.World.Residents.In(streetCity))
            {
                if (!Eligible(person, streetCity)) continue;
                result[recordedCount] = MakePedestrian(recordedCount, person, routeLoads, routeCaps, ref lastMeetingRoute);
                if (++recordedCount == count) break;
            }
            for (int i = recordedCount; i < count; i++)
            {
                var street = result[i] = MakePedestrian(i, null, routeLoads, routeCaps, ref lastMeetingRoute);
                street.Household = Town.RegisterStreetResident(street.Person.Id, street.Name, street.Age, street.Female, street.Trade);
            }
            Town.RegisterStreetHouseholds();
            pedestrians = result;
        }

        TownCrowdResident MakePedestrian(int slot, Person record, int[] routeLoads, int[] routeCaps, ref int lastMeetingRoute)
        {
            int id = record?.Id ?? TownSettlement.MaxCrew + slot;
            uint seed = record!=null ? Site.City.World.Lives.Appearance(record) : TownCrowdResident.LocalAppearance(Site.Key,id);
            bool meeting = slot % 12 == 8 || slot % 12 == 9;
            int routeIdx = 0;
            int routeCount = pedestrianRoutes.Length;
            if (record != null && slot < 2)
            {
                // Keep a registered city resident on each main street. Roofs over
                // the civic forecourt otherwise readily hide an entire small family.
                routeIdx = Math.Min(slot, routeCount - 1);
            }
            else if (meeting)
            {
                if (slot % 12 == 9 && lastMeetingRoute >= 0 && lastMeetingRoute < routeCount)
                {
                    routeIdx = lastMeetingRoute;
                }
                else
                {
                    // Spread meeting neighbour pairs cleanly across ALL streets (never dump every pair onto one short street!).
                    int startIdx = (slot / 12) % routeCount;
                    int bestIdx = startIdx;
                    float bestLoadRatio = float.PositiveInfinity;
                    for (int k = 0; k < routeCount; k++)
                    {
                        int idx = (startIdx + k) % routeCount;
                        float ratio = (routeLoads[idx] + 2f) / Mathf.Max(2f, routeCaps[idx]);
                        if (ratio < bestLoadRatio) { bestLoadRatio = ratio; bestIdx = idx; }
                        if (routeLoads[idx] + 2 <= routeCaps[idx]) { bestIdx = idx; break; }
                    }
                    routeIdx = bestIdx;
                    lastMeetingRoute = routeIdx;
                }
            }
            else
            {
                // Linear remaining-capacity weighting so long avenues never siphon crowds quadratically (Length^2)!
                float totalFree = 0f;
                for (int r = 0; r < routeCount; r++)
                    totalFree += Math.Max(0, routeCaps[r] - routeLoads[r]);
                if (totalFree > 0.01f)
                {
                    float pick = TownCrowdResident.Fraction(seed + 2) * totalFree;
                    routeIdx = routeCount - 1;
                    for (int r = 0; r < routeCount; r++)
                    {
                        float w = Math.Max(0, routeCaps[r] - routeLoads[r]);
                        if (w <= 0f) continue;
                        pick -= w;
                        if (pick <= 0f) { routeIdx = r; break; }
                    }
                }
                else
                {
                    // Every route is at soft capacity: pick the least dense street (load / length)
                    float bestDensity = float.PositiveInfinity;
                    for (int r = 0; r < routeCount; r++)
                    {
                        float d = routeLoads[r] / Mathf.Max(1f, pedestrianRoutes[r].Length);
                        if (d < bestDensity) { bestDensity = d; routeIdx = r; }
                    }
                }
            }
            var route = pedestrianRoutes[routeIdx];
            int rankOnRoute = routeLoads[routeIdx]++;
            int sidePref = (rankOnRoute & 1) == 0 ? 1 : -1;
            int budget = Math.Max(2, routeCaps[routeIdx]);
            return new TownCrowdResident(Site, slot, record, route, seed, meeting, rankOnRoute, budget, sidePref,
                registered:record==null?Town.StreetRecord(id):null);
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
                          streetCensus!=Site.City.World.Residents.Revision(Site.City) || streetRetinue!=Site.City.World.Lives.Revision ||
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
            streetArt.RainEra = Town.WardrobeEra;
            streetArt.Modern = streetArt.RainEra == 5;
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
            int liveCount = Math.Min(active, pedestrians.Length);
            lastActivePedestrians = liveCount;
            ResolvePedestrianSpacing(liveCount);
            for (int i = 0; i < pedestrians.Length; i++)
            {
                var p = pedestrians[i];
                p.Drawn = false;
                if (i >= liveCount) continue;
                if (!p.CommitPlacement(crowdDist[i], crowdLane[i], crowdReturning[i], crowdStationary[i], Site.Scale,
                    out var at, out var frame, out var facing)) continue;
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

        /// <summary>
        /// Deterministically separates ground core-crew residents (Actors[]) from each other, the Monarch, and VIP
        /// families so Depot/Door queues never melt into a 0.33m-spaced human blob — without mutating simulation positions.
        /// </summary>
        void ResolveCrewDisplayPositions()
        {
            int n = Actors?.Length ?? 0;
            if (crewDisplayPos.Length < n)
            {
                crewDisplayPos = new Vector2[n];
                crewDisplayActive = new bool[n];
            }
            for (int i = 0; i < n; i++)
            {
                var person = Town.People[i];
                bool groundActive = !person.HiddenInside && person.WallGuardSection < 0 && !person.BreachFighting;
                crewDisplayActive[i] = groundActive;
                if (!groundActive) continue;
                // A soldier's station, A* path and combat contact share a
                // physical position. Bystanders give way to that position.
                if (person.GuardRole != TownGuardRole.Civilian)
                {
                    crewDisplayPos[i] = guardSteps[i].Chart;
                    continue;
                }
                Vector2 pos = person.Position;
                // Spread idle Hall-plaza residents neatly across the paved forecourt instead of 0.33m Depot rows
                if (Town.Lots.Length > 0 && (pos - Town.Depot(person.Index)).sqrMagnitude < 1.2f)
                {
                    var hall = Town.Lots[0].Position;
                    float yBase = builtModern ? -2.75f : -3.72f;
                    float xStep = builtModern ? 1.55f : 1.12f;
                    float yStep = builtModern ? 1.35f : 0.98f;
                    float stagger = (person.Index & 1) == 0 ? 0f : 0.35f;
                    pos = hall + new Vector2((person.Index % 6 - 2.5f) * xStep, yBase - (person.Index / 6) * yStep - stagger);
                }
                crewDisplayPos[i] = pos;
            }
            float minCrewSep = builtModern ? 1.32f : 0.92f;
            float minCrewSepSq = minCrewSep * minCrewSep;
            float minVipSep = builtModern ? 1.35f : 0.96f;
            float minVipSepSq = minVipSep * minVipSep;
            for (int iter = 0; iter < 6; iter++)
            {
                for (int i = 0; i < n; i++)
                {
                    if (!crewDisplayActive[i]) continue;
                    bool fixedI = Town.People[i].GuardRole != TownGuardRole.Civilian;
                    if (!fixedI && royalLocalActive)
                    {
                        Vector2 d = crewDisplayPos[i] - royalLocalPos;
                        float dSq = d.sqrMagnitude;
                        if (dSq < minVipSepSq)
                        {
                            float dist = Mathf.Sqrt(dSq);
                            Vector2 dir = dist > 1e-3f ? d / dist : new Vector2(0f, -1f);
                            crewDisplayPos[i] += dir * (minVipSep - dist);
                        }
                    }
                    for (int vi = 0; !fixedI && vi < notableActors.Count; vi++)
                    {
                        if (!notableActors[vi].LocalActive) continue;
                        Vector2 d = crewDisplayPos[i] - notableActors[vi].LocalPos;
                        float dSq = d.sqrMagnitude;
                        if (dSq < minVipSepSq)
                        {
                            float dist = Mathf.Sqrt(dSq);
                            Vector2 dir = dist > 1e-3f ? d / dist : new Vector2(Mathf.Cos(i * 1.3f), Mathf.Sin(i * 1.3f));
                            crewDisplayPos[i] += dir * (minVipSep - dist);
                        }
                    }
                    for (int j = i + 1; j < n; j++)
                    {
                        if (!crewDisplayActive[j]) continue;
                        bool fixedJ = Town.People[j].GuardRole != TownGuardRole.Civilian;
                        if (fixedI && fixedJ) continue;
                        Vector2 d = crewDisplayPos[i] - crewDisplayPos[j];
                        float dSq = d.sqrMagnitude;
                        if (dSq >= minCrewSepSq) continue;
                        float dist = Mathf.Sqrt(dSq);
                        Vector2 dir = dist > 1e-3f ? d / dist : new Vector2(Mathf.Cos((i + 1) * 1.7f + j), Mathf.Sin((i + 1) * 1.7f + j));
                        float push = (minCrewSep - dist) * (fixedI || fixedJ ? 1f : .52f);
                        if (!fixedI) crewDisplayPos[i] += dir * push;
                        if (!fixedJ) crewDisplayPos[j] -= dir * push;
                    }
                }
            }
        }

        /// <summary>
        /// Deterministic, zero-GC personal-space separation solver so pedestrians NEVER clump or clip inside each other
        /// (including passing walkers on narrow sidewalks & crossing walkers at 4-way intersections), while keeping every
        /// modern pedestrian 100% strictly inside their raised concrete sidewalk band.
        /// </summary>
        void ResolvePedestrianSpacing(int liveCount)
        {
            if (liveCount <= 0) return;
            if (crowdDist.Length < liveCount)
            {
                crowdDist = new float[liveCount];
                crowdLane = new float[liveCount];
                crowdReturning = new bool[liveCount];
                crowdStationary = new bool[liveCount];
                crowdPos = new Vector2[liveCount];
                crowdHeading = new Vector2[liveCount];
                crowdAcross = new Vector2[liveCount];
                crowdOrder = new int[liveCount];
            }
            for (int i = 0; i < liveCount; i++)
            {
                var p = pedestrians[i];
                p.AtNight = Town.IsNight;
                p.InNightMarket = Town.HasNightMarket;
                p.ComputeScheduledState(streetClock, out crowdDist[i], out crowdLane[i], out crowdReturning[i], out crowdStationary[i]);
                p.Route.SampleLocal(crowdDist[i], crowdLane[i], out crowdPos[i], out crowdHeading[i], out crowdAcross[i]);
                crowdOrder[i] = i;
            }
            if (liveCount < 2) return;

            float minSpacing = builtModern ? 1.35f : 0.95f;
            float minSpacingSq = minSpacing * minSpacing;
            float monarchClear = builtModern ? 1.45f : 1.15f;
            float monarchClearSq = monarchClear * monarchClear;
            float staticPersonClear = builtModern ? 1.35f : 0.94f;
            float staticPersonClearSq = staticPersonClear * staticPersonClear;
            int crewLen = Actors?.Length ?? 0;

            for (int iter = 0; iter < 8; iter++)
            {
                bool anyMoved = false;
                // Keep street pedestrians cleanly separated from the Monarch, VIP Families & Core Work Crew!
                for (int i = 0; i < liveCount; i++)
                {
                    if (royalLocalActive)
                    {
                        Vector2 d = crowdPos[i] - royalLocalPos;
                        float dSq = d.sqrMagnitude;
                        if (dSq < monarchClearSq)
                        {
                            float dist = Mathf.Sqrt(dSq);
                            Vector2 sep = dist > 1e-3f ? d / dist : crowdHeading[i];
                            ApplyPedestrianPush(i, sep, (monarchClear - dist) * 1.05f, (i & 1) == 0 ? 1f : -1f);
                            anyMoved = true;
                        }
                    }
                    for (int vi = 0; vi < notableActors.Count; vi++)
                    {
                        if (!notableActors[vi].LocalActive) continue;
                        Vector2 d = crowdPos[i] - notableActors[vi].LocalPos;
                        float dSq = d.sqrMagnitude;
                        if (dSq < staticPersonClearSq)
                        {
                            float dist = Mathf.Sqrt(dSq);
                            Vector2 sep = dist > 1e-3f ? d / dist : crowdHeading[i];
                            ApplyPedestrianPush(i, sep, (staticPersonClear - dist) * 1.02f, (i & 1) == 0 ? 1f : -1f);
                            anyMoved = true;
                        }
                    }
                    for (int ci = 0; ci < crewLen && ci < crewDisplayActive.Length; ci++)
                    {
                        if (!crewDisplayActive[ci]) continue;
                        Vector2 d = crowdPos[i] - crewDisplayPos[ci];
                        float dSq = d.sqrMagnitude;
                        if (dSq < staticPersonClearSq)
                        {
                            float dist = Mathf.Sqrt(dSq);
                            Vector2 sep = dist > 1e-3f ? d / dist : crowdHeading[i];
                            ApplyPedestrianPush(i, sep, (staticPersonClear - dist) * 1.02f, (i & 1) == 0 ? 1f : -1f);
                            anyMoved = true;
                        }
                    }
                }

                // Insertion sort by X for fast sweep-and-prune (nearly sorted after iter 0 -> O(N)!)
                for (int a = 1; a < liveCount; a++)
                {
                    int key = crowdOrder[a];
                    float keyX = crowdPos[key].x;
                    int b = a - 1;
                    while (b >= 0 && crowdPos[crowdOrder[b]].x > keyX)
                    {
                        crowdOrder[b + 1] = crowdOrder[b];
                        b--;
                    }
                    crowdOrder[b + 1] = key;
                }

                for (int a = 0; a < liveCount; a++)
                {
                    int i = crowdOrder[a];
                    Vector2 pi = crowdPos[i];
                    for (int b = a + 1; b < liveCount; b++)
                    {
                        int j = crowdOrder[b];
                        Vector2 pj = crowdPos[j];
                        float dx = pj.x - pi.x;
                        if (dx >= minSpacing) break;
                        float dy = pj.y - pi.y;
                        float distSq = dx * dx + dy * dy;
                        if (distSq >= minSpacingSq) continue;

                        anyMoved = true;
                        float dist = Mathf.Sqrt(distSq);
                        Vector2 sep;
                        if (dist > 1e-3f) sep = new Vector2(-dx / dist, -dy / dist);
                        else
                        {
                            Vector2 h = crowdHeading[i].sqrMagnitude > 1e-4f ? crowdHeading[i] : Vector2.right;
                            sep = (i < j ? -1f : 1f) * h;
                        }
                        float push = (minSpacing - dist) * 0.54f;

                        // Project push cleanly onto each pedestrian's own street tangent + allowable sidewalk width
                        ApplyPedestrianPush(i, sep, push, i < j ? -1f : 1f);
                        ApplyPedestrianPush(j, -sep, push, i < j ? 1f : -1f);
                        pi = crowdPos[i];
                    }
                }
                if (!anyMoved) break;
            }
        }

        void ApplyPedestrianPush(int idx, Vector2 pushDir, float amount, float tieSign)
        {
            var p = pedestrians[idx];
            var r = p.Route;
            float along = Vector2.Dot(pushDir, crowdHeading[idx]);
            float across = Vector2.Dot(pushDir, crowdAcross[idx]);
            // When two people on a narrow sidewalk push nearly perpendicularly, add tangential stagger so they slide cleanly apart
            if (Mathf.Abs(along) < 0.30f) along = tieSign * 0.65f;
            float inset = p.Inset;
            crowdDist[idx] = Mathf.Clamp(crowdDist[idx] + along * amount, inset, Math.Max(inset, r.Length - inset));
            crowdLane[idx] += across * amount * 0.65f;
            p.ClampLaneToWalkable(ref crowdLane[idx]);
            r.SampleLocal(crowdDist[idx], crowdLane[idx], out crowdPos[idx], out crowdHeading[idx], out crowdAcross[idx]);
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

        /// <summary>
        /// Programmatic anti-clumping audit across ALL rendered city residents (street pedestrians + core crew + VIP families + monarch):
        /// counts any pair of active people closer than bodyOverlapMetres (default 0.65m).
        /// </summary>
        internal void MeasurePedestrianClumping(out int activeCount, out int overlappingPairs, out float minSeparationMetres,
            float bodyOverlapMetres = 0.65f)
        {
            var all = new List<Vector2>(TownCrowdPopulation.Capacity + 36);
            int pedCount = Math.Min(lastActivePedestrians, pedestrians?.Length ?? 0);
            for (int i = 0; i < pedCount; i++) all.Add(pedestrians[i].Position);
            int crewLen = Actors?.Length ?? 0;
            for (int i = 0; i < crewLen && i < crewDisplayActive.Length; i++)
                if (crewDisplayActive[i]) all.Add(crewDisplayPos[i]);
            for (int i = 0; i < notableActors.Count; i++)
                if (notableActors[i].LocalActive) all.Add(notableActors[i].LocalPos);
            if (royalLocalActive) all.Add(royalLocalPos);

            activeCount = all.Count;
            overlappingPairs = 0;
            minSeparationMetres = float.PositiveInfinity;
            if (activeCount < 2) { minSeparationMetres = 99f; return; }
            float thrSq = bodyOverlapMetres * bodyOverlapMetres;
            for (int i = 0; i < activeCount; i++)
            {
                var a = all[i];
                for (int j = i + 1; j < activeCount; j++)
                {
                    float dSq = (a - all[j]).sqrMagnitude;
                    if (dSq < minSeparationMetres * minSeparationMetres) minSeparationMetres = Mathf.Sqrt(dSq);
                    if (dSq < thrSq) overlappingPairs++;
                }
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
