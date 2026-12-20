using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        const int MaxProjectedLinks = 28;
        const int ProjectChecksPerSurvey = 64;
        readonly List<(long, long)> empireProjects = new List<(long, long)>();
        int projectVersion = -1, projectCursor;
        readonly Dictionary<(long, long), int> spanOwners = new Dictionary<(long, long), int>();
        bool ownershipChanged;

        // Take keys only when the core publishes a change. A country's saved, funded
        // projects include treaty roads and segments connected by the player's power.
        // Empty plans and unbuilt military trails have no civilian road or freight.
        internal bool DiscoverEmpireRoad(IReadOnlyDictionary<int, TownSite> sites, PlanetLocation center, float radius)
        {
            if (boundWorld == null || !ReferenceEquals(boundWorld, EmpireWorld.Current)) return false;
            if (projectVersion != RoadNetwork.Version || empireProjects.Count != RoadBuildingSystem.All.Count)
            {
                projectVersion = RoadNetwork.Version;
                empireProjects.Clear();
                foreach (var key in RoadBuildingSystem.All.Keys) empireProjects.Add(key);
                if (projectCursor >= empireProjects.Count) projectCursor = 0;
            }

            // Scan project records, never the world tile grid. Rotating the bounded window
            // also finds a long road when the camera is midway between two offscreen cities.
            double x = PlanetCoordinateSystem.MapU(center) * map.Width;
            double y = PlanetCoordinateSystem.MapV(center) * map.Height;
            double cos = Math.Max(.01, Math.Cos(center.Latitude));
            double maxCells = radius / angle + 4;
            double best = maxCells * maxCells;
            TownSite start = null, end = null;
            RoadNetwork.RoadPlan nearest = null;
            RoadLink record = null;
            int count = Math.Min(ProjectChecksPerSurvey, empireProjects.Count);
            for (int i = 0; i < count; i++)
            {
                var key = empireProjects[projectCursor++];
                if (projectCursor == empireProjects.Count) projectCursor = 0;
                var plan = RoadNetwork.PlanOf(key);
                var road = RoadBuildingSystem.Get(key);
                if (plan == null || plan.tiles.Count < 2 || road == null || road.grade <= 0 && road.building <= 0 ||
                    !sites.TryGetValue((int)key.Item1, out var a) || !sites.TryGetValue((int)key.Item2, out var b) ||
                    a.Village || b.Village || FindLink(a.Key, b.Key) != null) continue;
                double distance = DistanceToPlan(plan, x, y, cos, maxCells);
                if (distance >= best) continue;
                best = distance;
                start = a; end = b; nearest = plan; record = road;
            }
            if (nearest == null) return false;
            if (links.Count >= MaxProjectedLinks && !EvictDistantLink(center, null, best)) return false;

            var tiles = nearest.tiles.ToArray();
            var geometry = new TownMapRoad(root, map, GateRoad(start, end, tiles), angle, mapRenderer, tiles,
                halfWidthInTiles: RegionalHalfWidth(start, end, true),
                startHalfWidthInTiles: start.Scale > 0 ? .63f * start.Scale / angle : FlatPhysicalTrees.CartRoadHalfWidthInTiles,
                endHalfWidthInTiles: end.Scale > 0 ? .63f * end.Scale / angle : FlatPhysicalTrees.CartRoadHalfWidthInTiles,
                empireCorridor: true);
            var link = new Link
            {
                A = start, B = end, Plan = nearest, EmpireRoad = record, Road = geometry, CrewId = nextProjectId++,
                TravelSeconds = Mathf.Max(18f, (tiles.Length - 1) * 7.5f), NextDemandPoll = .25f
            };
            ApplyEmpireSurface(link);
            links.Add(link);
            projected[Pair(link.A.Key,link.B.Key)]=link;
            return true;
        }

        double DistanceToPlan(RoadNetwork.RoadPlan plan, double x, double y, double cos, double reach)
        {
            // ORBIS wraps at the dateline. Distances here rank potential views only.
            double CellDistance(int tile)
            {
                double dx = Math.Abs(tile % map.Width + .5 - x);
                dx = Math.Min(dx, map.Width - dx) * cos;
                double dy = (tile / map.Width + .5 - y) * (.5 * map.Width / map.Height);
                return dx * dx + dy * dy;
            }
            int last = plan.tiles.Count - 1;
            double best = CellDistance(plan.tiles[0]);
            double bound = reach + (last + 1) * Math.Max(1.5, (double)map.Width / map.Height);
            if (best > bound * bound) return double.MaxValue;
            for (int i = 3; i < last; i += 3) best = Math.Min(best, CellDistance(plan.tiles[i]));
            return Math.Min(best, CellDistance(plan.tiles[last]));
        }

        bool EvictDistantLink(PlanetLocation center, Link keep, double minDistance = -1)
        {
            int index = -1;
            double x = PlanetCoordinateSystem.MapU(center) * map.Width;
            double y = PlanetCoordinateSystem.MapV(center) * map.Height;
            double cos = Math.Max(.01, Math.Cos(center.Latitude));
            for (int i = 0; i < links.Count; i++)
            {
                var link = links[i];
                if (link == keep) continue;
                double distance;
                if (link.Plan != null) distance = DistanceToPlan(link.Plan, x, y, cos, double.MaxValue);
                else
                {
                    double near = Math.Min(Separation(center, link.A.Location), Separation(center, link.B.Location));
                    near = Math.Min(near, Separation(center, link.Road.At(.5f))) / angle;
                    distance = near * near;
                }
                if (distance <= minDistance) continue;
                minDistance = distance; index = i;
            }
            if (index < 0) return false;
            ForgetLink(index);
            return true;
        }

        // Grades and progress can change independently of the camera (maintenance, a
        // treaty project, a power, or a new plan after relocation). A renderer never
        // pays, advances, paints, or completes an EmpireCraft construction project.
        void SyncEmpireLinks()
        {
            for (int i = links.Count - 1; i >= 0; i--)
            {
                var link = links[i];
                if (link.Plan == null) continue;
                var key = ((long)link.A.Key, (long)link.B.Key);
                var record = RoadBuildingSystem.Get(key);
                if (!ReferenceEquals(link.Plan, RoadNetwork.PlanOf(key)) || record == null ||
                    record.grade <= 0 && record.building <= 0)
                {
                    ForgetLink(i);
                    continue;
                }
                link.EmpireRoad = record;
                ApplyEmpireSurface(link);
            }
            if (!ownershipChanged) return;
            ownershipChanged = false;
            spanOwners.Clear();
            for (int i = 0; i < links.Count; i++)
                if (links[i].Plan != null) links[i].Road.ClaimSharedSpans(spanOwners, MaxProjectedLinks - i);
            for (int i = 0; i < links.Count; i++)
                if (links[i].Plan != null) links[i].Road.ApplySharedSpans(spanOwners, MaxProjectedLinks - i);
        }

        void ApplyEmpireSurface(Link link)
        {
            float front = link.Building ? link.Roadhead : 0;
            link.Road.SetBuildProgress(link.Open ? 1f : front);
            ownershipChanged |= link.Road.SetEmpireGrades(link.EmpireRoad.grade, link.EmpireRoad.building, front);
        }

        static string CrewCaption(Link link)
        {
            if (link.Plan == null) return link.Construction.WorkerCaption();
            string[] grades = RoadGradeNames;
            int grade = Mathf.Clamp(link.EmpireRoad.building, 1, grades.Length - 1);
            string treaty = RoadTreatySystem.Has(link.A.City?.Realm, link.B.City?.Realm) ? " · 通路之约" : "";
            return $"筑路工队 · {grades[grade]}{treaty}\n{link.A.Name}→{link.B.Name} · {link.WorkFraction:P0}";
        }

        static readonly string[] RoadGradeNames = { "", "土路", "石板驿道", "官道", "碎石公路", "柏油公路" };
    }
}
