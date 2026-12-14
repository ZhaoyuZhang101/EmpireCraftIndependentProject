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
        static readonly (TownProfession Trade, Vector3 Offset)[] PioneerFormation =
        {
            (TownProfession.Farmer, new Vector3(0, 0, .7f)),
            (TownProfession.Commoner, new Vector3(-.5f, 0, -.2f)),
            (TownProfession.Porter, new Vector3(.48f, 0, -.95f))
        };

        sealed class PioneerView
        {
            public Transform Root;
            public readonly HanTownVillager[] Walkers = new HanTownVillager[PioneerFormation.Length];
            public string Family, SourceName;
            public PioneerExpedition Expedition;
            public PlanetLocation Location;
            public double RoutePosition;
            public int MonthsLeft, LastDraw;
        }

        readonly Dictionary<int, PioneerView> visiblePioneers = new();
        readonly List<PioneerView> sparePioneers = new();
        readonly List<int> culledPioneers = new();
        int pioneerDraw;

        internal int VisiblePioneerCount => visiblePioneers.Count;
        internal Transform PioneerActor(int sourceCityId) =>
            visiblePioneers.TryGetValue(sourceCityId, out var view) && view.Root.gameObject.activeInHierarchy ? view.Root : null;

        // The core stores four-neighbour steps. Interpolate along the same meridian
        // or parallel that RoadEdge surveyed, including the short way across the date line.
        PlanetLocation PioneerLocation(int from, int to, double fraction, out float yaw)
        {
            var a = TileLocation(from);
            var b = TileLocation(to);
            double east = PlanetCoordinateSystem.NearestOffset(b.Longitude - a.Longitude, PlanetCoordinateSystem.Tau);
            double north = b.Latitude - a.Latitude;
            double latitude = a.Latitude + north * fraction;
            yaw = (float)Math.Atan2(east * Math.Cos(latitude), north) * Mathf.Rad2Deg;
            return new PlanetLocation(a.Longitude + east * fraction, latitude);
        }

        internal void DrawPioneers(EmpireWorld world, Dictionary<int, TownSite> sites, FlatScrollNavigator nav,
            Camera camera, PlanetLocation center, float radius, double calendarDay, bool advancing, TownDemoHud labels)
        {
            if (world.Pioneers.Count == 0) { HidePioneers(); return; }
            var driver = EmpireCoreDriver.Instance;
            double month = driver && driver.Runner?.World == world ? driver.Runner.MapMonth(calendarDay) : world.Month;
            pioneerDraw++;
            for (int i = 0; i < world.Pioneers.Count; i++)
            {
                var expedition = world.Pioneers[i];
                var route = expedition.Route;
                if (route == null || route.Length < 2) continue;
                double position = expedition.RoutePosition(month);
                int edge = Math.Min((int)position, route.Length - 2);
                var location = PioneerLocation(route[edge], route[edge + 1], position - edge, out float yaw);
                if (Separation(center, location) > radius ||
                    !nav.TryTownSurface(location, camera, camera.pixelRect, 0, out var ground, out var orientation)) continue;
                double x = PlanetCoordinateSystem.MapU(location) * map.Width;
                double y = Math.Min(map.Height - 1e-8, PlanetCoordinateSystem.MapV(location) * map.Height);
                if (!SettlementGround.DryWorkPoint(map, FlatScrollMath.Tile(x, y, map.Width, map.Height), x, y)) continue;

                sites.TryGetValue(expedition.SourceCityId, out var site);
                var city = site?.City ?? world.CityByKey(expedition.SourceCityId);
                var view = GetPioneer(expedition.SourceCityId, site?.Family ?? Names.PeopleOf(city) ?? "Huaxia");
                bool walking = advancing && position < route.Length - 1 &&
                    (view.Expedition != expedition || position > view.RoutePosition);
                view.Expedition = expedition;
                view.Location = location;
                view.RoutePosition = position;
                view.SourceName = city?.Name;
                view.MonthsLeft = Math.Max(0, (int)Math.Ceiling(expedition.DepartureMonth + (double)expedition.TravelMonths - month));
                view.LastDraw = pioneerDraw;
                float townScale = site?.Scale ?? angle * (float)SettlementGround.MetreInTiles;
                float scale = Mathf.Clamp(angle * 6 / Mathf.Max(1, nav.PixelsPerTile), townScale,
                    Mathf.Max(townScale * 2.1f, angle * .095f));
                scale = nav.StreetModelScale(scale,angle);
                view.Root.localScale = Vector3.one * scale;
                view.Root.SetPositionAndRotation(ground + orientation * (Vector3.up * (.025f * scale)),
                    orientation * Quaternion.Euler(0, yaw, 0));
                if (!view.Root.gameObject.activeSelf) view.Root.gameObject.SetActive(true);
                var n = PlanetCoordinateSystem.SurfaceNormal(location);
                var normal = new Vector3((float)n.X, (float)n.Y, (float)n.Z);
                foreach (var walker in view.Walkers)
                {
                    walker.SetMapFooting(normal, Vector3.zero);
                    walker.SetMotion(walking ? .85f : 0, false);
                }
                if (labels != null) labels.Pin(false, "拓荒队", camera.WorldToScreenPoint(view.Root.position), 16);
            }
            culledPioneers.Clear();
            foreach (var pair in visiblePioneers)
                if (pair.Value.LastDraw != pioneerDraw) culledPioneers.Add(pair.Key);
            foreach (int source in culledPioneers)
            {
                PoolPioneer(visiblePioneers[source]);
                visiblePioneers.Remove(source);
            }
        }

        PioneerView GetPioneer(int source, string family)
        {
            if (visiblePioneers.TryGetValue(source, out var view)) return view;
            for (int i = sparePioneers.Count - 1; i >= 0; i--)
            {
                if (sparePioneers[i].Family != family) continue;
                view = sparePioneers[i];
                sparePioneers.RemoveAt(i);
                break;
            }
            string name = $"拓荒队_{source}";
            if (view == null)
            {
                view = new PioneerView { Root = TownDemoView.Child(root, name), Family = family };
                for (int i = 0; i < view.Walkers.Length; i++)
                {
                    var walker = HanTownVillager.Create(view.Root, 900 + i, family, source);
                    walker.SetLife(PioneerFormation[i].Trade, 0);
                    walker.transform.localPosition = PioneerFormation[i].Offset;
                    view.Walkers[i] = walker;
                }
            }
            else view.Root.name = name;
            visiblePioneers.Add(source, view);
            return view;
        }

        void PoolPioneer(PioneerView view)
        {
            view.Root.gameObject.SetActive(false);
            view.Expedition = null;
            sparePioneers.Add(view);
        }

        internal void HidePioneers()
        {
            if (visiblePioneers.Count == 0) return;
            foreach (var view in visiblePioneers.Values) PoolPioneer(view);
            visiblePioneers.Clear();
        }

        internal bool HasPioneerNear(PlanetLocation location, float radius)
        {
            foreach (var view in visiblePioneers.Values)
                if (Separation(location, view.Location) <= radius) return true;
            return false;
        }

        internal bool TryInspectPioneer(Camera camera, Vector2 screen, out string caption)
        {
            caption = null;
            if (visiblePioneers.Count == 0 || !camera || !camera.pixelRect.Contains(screen)) return false;
            var ray = camera.ScreenPointToRay(screen);
            var bounds = new Bounds(new Vector3(0, .85f, -.1f), new Vector3(1.9f, 1.9f, 2.6f));
            PioneerView nearest = null;
            float best = float.MaxValue;
            foreach (var view in visiblePioneers.Values)
            {
                if (!view.Root.gameObject.activeInHierarchy) continue;
                var point = camera.WorldToScreenPoint(view.Root.TransformPoint(bounds.center));
                float distance = ((Vector2)point - screen).sqrMagnitude;
                if (point.z <= 0 || distance >= best) continue;
                var local = view.Root.worldToLocalMatrix;
                // At regional zoom the three people can occupy only a few pixels.
                if (distance > 7 * 7 && !bounds.IntersectRay(new Ray(local.MultiplyPoint3x4(ray.origin),
                    local.MultiplyVector(ray.direction)))) continue;
                nearest = view;
                best = distance;
            }
            if (nearest == null) return false;
            var trip = nearest.Expedition;
            int tile = trip.DestinationTile;
            caption = $"{nearest.SourceName}拓荒队 · {trip.Population}人 · 首屋木料 {trip.Timber}\n前往 ({tile % map.Width}, {tile / map.Width}) 建立聚落 · 距抵达 {nearest.MonthsLeft} 个月";
            return true;
        }
    }
}
