using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // Build A* corridors on demand around the observed settlements. The traffic
    // uses the very same great-circle polyline as the renderer.
    internal sealed class TownRoadNetwork : IDisposable
    {
        sealed class Link
        {
            public TownSite A, B;
            public TownMapRoad Road;
            public readonly Transform[] Parties = new Transform[2];
            public readonly string[] Captions = new string[2];
            public Transform ScholarParty;
            public AW3TravelTransportMode ScholarMode = (AW3TravelTransportMode)255;
            public float TravelSeconds;
        }

        readonly Transform root;
        readonly WorldData map;
        readonly TownAstarNavigation paths;
        readonly List<Link> links = new List<Link>();
        readonly List<TownSite> candidates = new List<TownSite>();
        readonly HashSet<int> tried = new HashSet<int>();
        readonly float angle;
        int revision, tileRevision;

        public TownRoadNetwork(Transform parent, WorldData world, TownAstarNavigation navigation)
        {
            root = TownDemoView.Child(parent, "城际道路与行旅");
            map = world; paths = navigation;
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

        public void CheckTerrain()
        {
            if (revision != map.EffectiveTerrainRevision || tileRevision != map.TileRevision)
            {
                Clear();
                revision = map.EffectiveTerrainRevision; tileRevision = map.TileRevision;
            }
        }

        public void Discover(TownSite anchor, List<TownSite> sites)
        {
            if (anchor == null || !tried.Add(anchor.Key)) return;
            foreach (var link in links)
                if (link.A.Key == anchor.Key || link.B.Key == anchor.Key) return;
            candidates.Clear();
            foreach (var site in sites)
                if (site.Tile != anchor.Tile && Separation(anchor.Location, site.Location) < angle * 15)
                    candidates.Add(site);
            candidates.Sort((a, b) => Separation(anchor.Location, a.Location).CompareTo(Separation(anchor.Location, b.Location)));
            try
            {
                foreach (var other in candidates)
                {
                    if (!paths.TryFindRoad(map, anchor.Tile, other.Tile, out var tiles) || tiles.Length < 2) continue;
                    var points = GateRoad(anchor, other, tiles);
                    var road = new TownMapRoad(root, map, points, angle,
                        startHalfWidthInTiles: .63f * anchor.Scale / angle, endHalfWidthInTiles: .63f * other.Scale / angle);
                    if (!road.HasContinuousGround()) { road.Dispose(); continue; }
                    var link = new Link { A = anchor, B = other, Road = road,
                        TravelSeconds = Mathf.Max(28, (tiles.Length - 1) * 12) };
                    int roster = Mathf.Abs(anchor.Tile % 3);
                    string[] wagonLeaders = { "韩骧", "杜衡", "许平" }, footLeaders = { "陆婉", "李禾", "周宁" };
                    link.Captions[0] = "商车 · " + (9 + roster * 2) + "人\n" + wagonLeaders[roster] + " · " + anchor.Realm;
                    link.Captions[1] = "行旅 · " + (5 + roster) + "人\n" + footLeaders[roster] + " · " + other.Realm;
                    for (int i = 0; i < 2; i++) link.Parties[i] = TownArchitecture.Party(root, i == 0).transform;
                    links.Add(link);
                    if (links.Count > 8)
                    {
                        tried.Remove(links[0].A.Key); tried.Remove(links[0].B.Key);
                        Remove(links[0]); links.RemoveAt(0);
                    }
                    break;
                }
            }
            finally { if (paths.HasRoadGraph) paths.ReleaseRoad(); }
        }

        PlanetLocation[] GateRoad(TownSite a, TownSite b, int[] tiles)
        {
            // Intermediate A* tiles stay on the geographic route. At a settlement
            // approach the gate along its normal so a curved road cannot cut the wall.
            var points = new PlanetLocation[tiles.Length + 2];
            for (int i = 1; i < tiles.Length - 1; i++)
                points[i + 1] = PlanetCoordinateSystem.FromMapUV(
                    (tiles[i] % map.Width + .5) / map.Width, (tiles[i] / map.Width + .5) / map.Height);
            void End(TownSite site, PlanetLocation toward, int i, int step)
            {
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
            End(a, tiles.Length > 2 ? points[2] : b.Location, 0, 1);
            End(b, tiles.Length > 2 ? points[points.Length - 3] : a.Location, points.Length - 1, -1);
            return points;
        }

        public void Draw(FlatScrollNavigator nav, PlanetLocation center, float visibleRadius, float time, Camera camera, TownDemoHud hud, bool showParties, bool labels)
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            foreach (var link in links)
            {
                bool nearby = Separation(center, link.A.Location) < visibleRadius + angle * 14 ||
                              Separation(center, link.B.Location) < visibleRadius + angle * 14;
                link.Road.Refresh(nearby ? nav : null);
                for (int i = 0; i < 2; i++)
                {
                    var party = link.Parties[i];
                    if (!nearby || !showParties) { if (party.gameObject.activeSelf) party.gameObject.SetActive(false); continue; }
                    float phase = Mathf.Repeat((i == 0 ? .26f : 1.35f) + time / (link.TravelSeconds * (i == 0 ? 1 : 1.35f)), 2);
                    float progress = Mathf.PingPong(phase, 1);
                    var loc = link.Road.At(progress);
                    float scale = Mathf.Lerp(angle / 16f, link.A.Scale, Mathf.InverseLerp(100, 420, nav.PixelsPerTile));
                    if (!TownDemoView.Place(party, nav, loc, scale)) continue;
                    var ahead = link.Road.At(Mathf.Clamp01(progress + (phase < 1 ? .002f : -.002f)));
                    var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
                    var dir = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(ahead));
                    party.rotation *= Quaternion.Euler(0, (float)Math.Atan2(dir.X, dir.Y) * Mathf.Rad2Deg, 0);
                    if (!labels) continue;
                    var point = camera.WorldToScreenPoint(party.position);
                    if (point.z > 0) hud.Pin(false, link.Captions[i], point, 9);
                }

                // Dedicated Scholar Travel Transport on inter-city roads (游学书车 / 驼队 / 负笈行旅)!
                var empire = EmpireWorld.Current;
                AW3ScholarJourneyRecord journey = null;
                if (empire != null && !link.A.Village && !link.B.Village)
                {
                    var between = AW3SchoolAdapter.GetJourneysBetweenCities(empire, link.A.Key, link.B.Key);
                    if (between.Count > 0) journey = between[0];
                }
                if (journey != null && nearby && showParties)
                {
                    if (!link.ScholarParty || link.ScholarMode != journey.TransportMode)
                    {
                        if (link.ScholarParty) UnityEngine.Object.Destroy(link.ScholarParty.gameObject);
                        link.ScholarMode = journey.TransportMode;
                        link.ScholarParty = TownArchitecture.ScholarParty(root, journey.TransportMode).transform;
                    }
                    bool forward = journey.FromCityId == link.A.Key;
                    float jProg = journey.ProgressAt(empire.Month);
                    float progress = forward ? jProg : 1f - jProg;
                    var loc = link.Road.At(progress);
                    float scale = Mathf.Lerp(angle / 16f, link.A.Scale, Mathf.InverseLerp(100, 420, nav.PixelsPerTile));
                    if (TownDemoView.Place(link.ScholarParty, nav, loc, scale))
                    {
                        var ahead = link.Road.At(Mathf.Clamp01(progress + (forward ? .003f : -.003f)));
                        var frame = PlanetCoordinateSystem.LocalFrame(loc, default, 1);
                        var dir = frame.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(ahead));
                        link.ScholarParty.rotation *= Quaternion.Euler(0, (float)Math.Atan2(dir.X, dir.Y) * Mathf.Rad2Deg, 0);
                        if (labels)
                        {
                            var pt = camera.WorldToScreenPoint(link.ScholarParty.position);
                            if (pt.z > 0)
                            {
                                string cap = $"游学 · {AW3SchoolCatalog.TransportModeName(journey.TransportMode)}\n{journey.PersonName} → {journey.TargetAcademyName}";
                                hud.Pin(false, cap, pt, 10);
                            }
                        }
                    }
                }
                else if (link.ScholarParty && link.ScholarParty.gameObject.activeSelf)
                {
                    link.ScholarParty.gameObject.SetActive(false);
                }
            }
        }

        public void Reconcile(Dictionary<int, TownSite> current)
        {
            for (int i = links.Count - 1; i >= 0; i--)
            {
                var link = links[i];
                if (current.TryGetValue(link.A.Key, out var a) && current.TryGetValue(link.B.Key, out var b)
                    && TownDemoView.SameGround(a, link.A) && TownDemoView.SameGround(b, link.B)
                    && a.Realm == link.A.Realm && b.Realm == link.B.Realm) continue;
                Remove(link); links.RemoveAt(i);
            }
            tried.Clear();
        }

        public void Hide() { if (root.gameObject.activeSelf) root.gameObject.SetActive(false); }
        static void Remove(Link link)
        {
            link.Road.Dispose();
            foreach (var p in link.Parties) if (p) UnityEngine.Object.Destroy(p.gameObject);
            if (link.ScholarParty) UnityEngine.Object.Destroy(link.ScholarParty.gameObject);
        }

        public void Clear() { foreach (var link in links) Remove(link); links.Clear(); tried.Clear(); }
        public void Dispose() { Clear(); if (root) UnityEngine.Object.Destroy(root.gameObject); }
    }
}
