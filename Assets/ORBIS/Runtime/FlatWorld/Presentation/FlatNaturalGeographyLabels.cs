using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>Places atlas lettering at fixed geographic coordinates on the rendered terrain.</summary>
    internal sealed class FlatNaturalGeographyLabels : IDisposable
    {
        const int MaxLabels = 28;
        const double Rad = Math.PI / 180;

        sealed class Anchor
        {
            internal readonly NaturalPlace Place;
            internal readonly PlanetLocation Location;
            internal readonly Vector3 Direction;
            internal readonly bool Water, Alternate;
            internal float Bearing = float.NaN;

            internal Anchor(NaturalPlace place, double longitude, double latitude, bool alternate = false)
            {
                Place = place;
                Location = new PlanetLocation(longitude * Rad, latitude * Rad);
                Direction = DirectionOf(Location);
                Water = IsWaterName(place.Kind);
                Alternate = alternate;
            }
        }

        readonly VisualElement viewport;
        readonly FlatNaturalGeographyInk ink = new FlatNaturalGeographyInk();
        readonly List<Anchor> anchors = new List<Anchor>();
        readonly HashSet<string> shown = new HashSet<string>(StringComparer.Ordinal);
        readonly Anchor[] visible = new Anchor[MaxLabels];
        readonly Rect[] bounds = new Rect[MaxLabels];
        INaturalAtlas source;
        bool hasView, atlasMode;
        int surfaceRevision;
        Vector2 centreTile, atlasOrigin, panelSize;
        float pixels, spin, morph, atlasMorph, distance;
        Matrix4x4 viewProjection;
        Rect screenRect;

        internal int VisibleCount { get; private set; }
        internal NaturalPlace VisiblePlace(int i) => visible[i].Place;
        internal PlanetLocation VisibleLocation(int i) => visible[i].Location;
        internal Rect VisibleScreenBounds(int i) => bounds[i];
        internal FlatNaturalGeographyLabels(VisualElement viewport) { this.viewport = viewport; }

        internal void Hide()
        {
            if (hasView || VisibleCount != 0) ink.Hide();
            VisibleCount = 0;
            hasView = false;
        }

        internal void Reset()
        {
            Hide();
            source = null;
            anchors.Clear();
            Array.Clear(visible, 0, visible.Length);
            shown.Clear();
        }

        public void Dispose() { Reset(); ink.Dispose(); }

        static Vector3 DirectionOf(PlanetLocation p)
        {
            var n = PlanetCoordinateSystem.SurfaceNormal(p);
            return new Vector3((float)n.X, (float)n.Y, (float)n.Z);
        }

        static bool IsWaterName(string kind)
        {
            switch (kind)
            {
                case "洋": case "大洋": case "海域": case "海湾": case "海峡": case "水道":
                case "峡湾": case "河口": case "湖泊": case "水库": case "潟湖": case "河流": return true;
                default: return false;
            }
        }

        static NaturalAddress Address(INaturalAtlas atlas, WorldData world, double lon, double lat)
        {
            return atlas.Lookup(lon, lat, FlatGeographicSurface.WaterAt(world, new FlatSeaPoint(lon, lat)));
        }

        void Bind(INaturalAtlas atlas, WorldData world)
        {
            Reset();
            source = atlas;
            foreach (var place in atlas.Places)
                if (place != null && !string.IsNullOrWhiteSpace(place.Name))
                    anchors.Add(new Anchor(place, place.Longitude, place.Latitude));
            // A whole ocean can wrap behind the globe. Give wide interiors a few permanent
            // alternate inscriptions, each certified by the atlas on both sides of the name.
            for (int lat = -65; lat <= 75; lat += 35)
            for (int lon = -150; lon < 180; lon += 60)
            {
                var major = Address(atlas, world, lon, lat).Major;
                if (major == null || !major.IsMajor) continue;
                var primary = new PlanetLocation(major.Longitude * Rad, major.Latitude * Rad);
                var point = new PlanetLocation(lon * Rad, lat * Rad);
                if (Vector3.Dot(DirectionOf(primary), DirectionOf(point)) > .70f ||
                    !ReferenceEquals(Address(atlas, world, lon - 12, lat).Major, major) ||
                    !ReferenceEquals(Address(atlas, world, lon + 12, lat).Major, major)) continue;
                anchors.Add(new Anchor(major, lon, lat, true));
            }
            anchors.Sort((a, b) =>
            {
                int c = b.Place.IsMajor.CompareTo(a.Place.IsMajor);
                if (c == 0) c = a.Alternate.CompareTo(b.Alternate);
                if (c == 0) c = a.Place.Rank.CompareTo(b.Place.Rank);
                if (c == 0) c = string.CompareOrdinal(a.Place.Name, b.Place.Name);
                if (c == 0) c = a.Location.Longitude.CompareTo(b.Location.Longitude);
                return c == 0 ? a.Location.Latitude.CompareTo(b.Location.Latitude) : c;
            });
        }

        internal void Update(INaturalAtlas atlas, WorldData world, FlatScrollNavigator nav, Camera camera)
        {
            if (!ReferenceEquals(source, atlas)) Bind(atlas, world);
            Rect screen = camera.pixelRect;
            if (screen.width <= 8 || screen.height <= 8) { Hide(); return; }
            Vector2 size = viewport.contentRect.size;
            if (!(size.x > 8 && size.y > 8)) size = screen.size;
            var matrix = camera.projectionMatrix * camera.worldToCameraMatrix;
            if (hasView && matrix.Equals(viewProjection) && screen.Equals(screenRect) && size.Equals(panelSize) &&
                nav.CenterTile.Equals(centreTile) && nav.MinimapOrigin.Equals(atlasOrigin) &&
                nav.Morph == morph && nav.MinimapMorph == atlasMorph && nav.IsAtlas == atlasMode &&
                nav.DisplaySpin == spin && nav.Distance == distance && nav.PixelsPerTile == pixels &&
                nav.TownSurfaceRevision == surfaceRevision && !ink.NeedsRebuild) return;

            viewProjection = matrix;
            screenRect = screen;
            panelSize = size;
            centreTile = nav.CenterTile;
            atlasOrigin = nav.MinimapOrigin;
            atlasMorph = nav.MinimapMorph;
            morph = nav.Morph;
            spin = nav.DisplaySpin;
            distance = nav.Distance;
            pixels = nav.PixelsPerTile;
            atlasMode = nav.IsAtlas;
            surfaceRevision = nav.TownSurfaceRevision;
            hasView = true;

            float degrees = screen.height / Mathf.Max(.001f, pixels) * (360f / world.Width);
            float perPixel = degrees / size.y;
            float majorSize = Mathf.Min(14f, Mathf.Clamp(4f, 19f * perPixel, 32f * perPixel));
            float regionSize = Mathf.Clamp(.55f, 15f * perPixel, 24f * perPixel);
            float majorOpacity = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(32f, 49f, degrees));
            float regionOpacity = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(75f, 57f, degrees));
            int limit = Mathf.Clamp(Mathf.RoundToInt(size.x * size.y / (degrees > 48f ? 44000f : 23000f)), 6, MaxLabels);

            var centre = PlanetCoordinateSystem.FromMapUV(centreTile.x / world.Width, centreTile.y / world.Height);
            if (nav.IsGlobe && nav.TryGetPlanetLocation(screen.center, out var facing)) centre = facing;
            Vector3 direction = DirectionOf(centre);
            float horizon = nav.IsGlobe ? Mathf.Acos(1f / Mathf.Max(1, distance)) * Mathf.Rad2Deg : 180f;
            float radius = Mathf.Min(horizon, degrees * (1f + camera.aspect) + 4f);
            float minDot = atlasMode ? -1f : Mathf.Cos(radius * Mathf.Deg2Rad);

            VisibleCount = 0;
            shown.Clear();
            ink.Begin(nav, camera);
            foreach (var anchor in anchors)
            {
                if (VisibleCount >= limit) break;
                bool major = anchor.Place.IsMajor;
                if (!major && regionOpacity <= .04f) break;
                if (major && (majorOpacity <= .04f || anchor.Alternate && degrees < 75f)) continue;
                if (Vector3.Dot(direction, anchor.Direction) < minDot || shown.Contains(anchor.Place.Name)) continue;
                if (!nav.TryProjectLocationToScreen(anchor.Location, out var p) || !screen.Contains(p)) continue;
                if (float.IsNaN(anchor.Bearing)) anchor.Bearing = FeatureBearing(anchor, world);
                if (!ink.TryAppend(anchor.Place.Name, anchor.Location, anchor.Bearing, major ? majorSize : regionSize,
                    anchor.Water, major, major ? majorOpacity : regionOpacity, out var box)) continue;
                var padded = Rect.MinMaxRect(box.xMin - 4, box.yMin - 2, box.xMax + 4, box.yMax + 2);
                bool fits = screen.Contains(padded.min) && screen.Contains(padded.max);
                for (int i = 0; fits && i < VisibleCount; i++) fits = !bounds[i].Overlaps(padded);
                if (!fits) { ink.DiscardLast(); continue; }
                shown.Add(anchor.Place.Name);
                visible[VisibleCount] = anchor;
                bounds[VisibleCount++] = box;
            }
            ink.End();
        }

        float FeatureBearing(Anchor anchor, WorldData world)
        {
            var place = anchor.Place;
            if (place.IsMajor || place.Kind == "平原" || place.Kind == "高原" || place.Kind == "盆地") return 0;
            var frame = PlanetCoordinateSystem.LocalFrame(anchor.Location, default, 1);
            if (place.Kind == "河流")
            {
                int x = (int)(PlanetCoordinateSystem.MapU(anchor.Location) * world.Width);
                int y = Mathf.Min(world.Height - 1, (int)(PlanetCoordinateSystem.MapV(anchor.Location) * world.Height));
                int tile = world.Index(x, y), next = world.Downstream[tile];
                if ((uint)next < world.Count && next != tile && world.Water[tile] == WaterKind.River)
                {
                    var end = PlanetCoordinateSystem.FromMapUV((next % world.Width + .5) / world.Width,
                        (next / world.Width + .5) / world.Height);
                    var offset = frame.ToLocal(PlanetCoordinateSystem.SurfaceNormal(end));
                    return ReadableBearing(Math.Atan2(offset.Y, offset.X));
                }
            }
            // A second angular moment measures the long axis without privileging a compass quadrant.
            // Probe geodesic offsets to keep the same distances across the date line and at high latitudes.
            double cos2 = 0, sin2 = 0, weight = 0;
            for (int ring = 1; ring <= 2; ring++)
            for (int i = 0; i < 12; i++)
            {
                double a = Math.PI * i / 6;
                double r = ring * 1.25 * Rad;
                var along = frame.East * Math.Cos(a) + frame.North * Math.Sin(a);
                var sample = PlanetCoordinateSystem.FromWorld(frame.Up * Math.Cos(r) + along * Math.Sin(r), default, 1);
                var region = Address(source, world, sample.Longitude / Rad, sample.Latitude / Rad).Region;
                if (!ReferenceEquals(region, place)) continue;
                cos2 += ring * Math.Cos(2 * a);
                sin2 += ring * Math.Sin(2 * a);
                weight += ring;
            }
            if (weight < 2 || cos2 * cos2 + sin2 * sin2 < .04 * weight * weight) return 0;
            return ReadableBearing(.5 * Math.Atan2(sin2, cos2));
        }

        static float ReadableBearing(double angle)
        {
            float degrees = (float)(angle / Rad);
            if (degrees > 90) degrees -= 180;
            if (degrees < -90) degrees += 180;
            return Mathf.Clamp(degrees, -60, 60);
        }
    }
}
