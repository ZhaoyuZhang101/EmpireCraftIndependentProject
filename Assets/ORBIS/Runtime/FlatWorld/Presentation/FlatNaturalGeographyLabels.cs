using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    /// <summary>Projects the atlas over the same globe, unfolded surface or chart that receives map clicks.</summary>
    internal sealed class FlatNaturalGeographyLabels
    {
        const int MaxLabels = 28;
        const float RegionalViewDegrees = 75f;
        const float LocalViewDegrees = 32f;
        const double RadiansPerDegree = Math.PI / 180.0;

        readonly struct Anchor
        {
            internal readonly NaturalPlace Place;
            internal readonly PlanetLocation Location;
            internal readonly Vector3 Direction;
            internal readonly float FontSize, Width, Height;

            internal Anchor(NaturalPlace place)
            {
                Place = place;
                Location = new PlanetLocation(place.Longitude * RadiansPerDegree, place.Latitude * RadiansPerDegree);
                Direction = DirectionOf(Location);
                FontSize = place.IsMajor ? 21f : 16f;
                // The box includes the outline and a little space on either side of CJK and Latin names.
                float ems = 0;
                foreach (char c in place.Name) ems += c < 128 ? .72f : 1f;
                Width = Mathf.Ceil(ems * FontSize) + 12;
                Height = Mathf.Ceil(FontSize * 1.55f) + 4;
            }
        }

        readonly VisualElement viewport, layer;
        readonly List<Anchor> anchors = new List<Anchor>();
        readonly List<Label> labels = new List<Label>(MaxLabels);
        readonly Rect[] occupied = new Rect[MaxLabels];
        readonly HashSet<string> shownNames = new HashSet<string>(StringComparer.Ordinal);
        INaturalAtlas source;
        int used, visibleCount;
        float nextRefresh;

        internal FlatNaturalGeographyLabels(VisualElement viewport)
        {
            this.viewport = viewport;
            layer = new VisualElement { name = "naturalGeographyLabels", pickingMode = PickingMode.Ignore };
            layer.AddToClassList("natural-geography-labels");
            layer.style.display = DisplayStyle.None;
            viewport.Insert(0, layer);
        }

        internal void Hide()
        {
            if (layer.style.display.value == DisplayStyle.None) return;
            used = 0;
            HideUnused();
            layer.style.display = DisplayStyle.None;
            nextRefresh = 0;
        }

        internal void Reset()
        {
            Hide();
            source = null;
            anchors.Clear();
            foreach (var label in labels) label.userData = null;
        }

        static Vector3 DirectionOf(PlanetLocation point)
        {
            var normal = PlanetCoordinateSystem.SurfaceNormal(point);
            return new Vector3((float)normal.X, (float)normal.Y, (float)normal.Z);
        }

        void Bind(INaturalAtlas atlas)
        {
            anchors.Clear();
            var places = atlas.Places;
            for (int i = 0; i < places.Count; i++)
            {
                var place = places[i];
                if (place != null && !string.IsNullOrWhiteSpace(place.Name)) anchors.Add(new Anchor(place));
            }
            anchors.Sort((a, b) =>
            {
                int priority = b.Place.IsMajor.CompareTo(a.Place.IsMajor);
                if (priority == 0) priority = a.Place.Rank.CompareTo(b.Place.Rank);
                return priority != 0 ? priority : string.CompareOrdinal(a.Place.Name, b.Place.Name);
            });
            source = atlas;
            nextRefresh = 0;
        }

        internal void Update(INaturalAtlas atlas, WorldData world, FlatScrollNavigator navigation, Camera camera)
        {
            if (!ReferenceEquals(source, atlas)) Bind(atlas);
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 1f / 30f;
            Rect screen = camera.pixelRect;
            Vector2 size = viewport.contentRect.size;
            if (!(size.x > 8 && size.y > 8 && screen.width > 8 && screen.height > 8))
            {
                Hide();
                return;
            }
            if (layer.style.display.value != DisplayStyle.Flex) layer.style.display = DisplayStyle.Flex;
            float degrees = screen.height / Mathf.Max(.001f, navigation.PixelsPerTile) * (360f / world.Width);
            bool showRegions = degrees <= RegionalViewDegrees;
            bool showMajors = degrees >= LocalViewDegrees;
            int limit = Mathf.Clamp(Mathf.RoundToInt(size.x * size.y / (degrees > 48f ? 50000f : 24000f)), 5, MaxLabels);
            used = 0;
            shownNames.Clear();

            PlanetLocation centre = default;
            bool haveCentre = false;
            Vector3 centreDirection = default;
            float minDot = -1;
            if (showRegions || navigation.IsGlobe)
            {
                if (navigation.IsGlobe) haveCentre = navigation.TryGetPlanetLocation(screen.center, out centre);
                else
                {
                    // The navigator already owns the unfolded chart's geographic origin. A ray pick
                    // during the fold would test every mesh triangle.
                    var tile = navigation.CenterTile;
                    centre = PlanetCoordinateSystem.FromMapUV(tile.x / world.Width, tile.y / world.Height);
                    haveCentre = true;
                }
                if (haveCentre && !navigation.IsAtlas)
                {
                    centreDirection = DirectionOf(centre);
                    // Only the nearer hemisphere can carry visible labels while the sphere unfurls.
                    float horizon = navigation.IsGlobe ? Mathf.Acos(1f / navigation.Distance) * Mathf.Rad2Deg : 90f;
                    float radius = Mathf.Min(horizon, degrees * (1f + camera.aspect) + 2f);
                    minDot = Mathf.Cos(radius * Mathf.Deg2Rad);
                }
            }
            bool globeOverview = navigation.IsGlobe && !showRegions;
            if (haveCentre && (degrees < LocalViewDegrees || globeOverview))
            {
                // In the interior of a large sea or plain its cartographic anchor can be many screens away.
                // A confirmed point inside it remains a valid label position, including on surveyed shores.
                var point = new FlatSeaPoint(centre.Longitude / RadiansPerDegree, centre.Latitude / RadiansPerDegree);
                var address = atlas.Lookup(point.Longitude, point.Latitude, FlatGeographicSurface.WaterAt(world, point));
                var covering = globeOverview ? address.Major : address.Region ?? address.Major;
                if (covering != null && !string.IsNullOrWhiteSpace(covering.Name))
                {
                    var anchor = new Anchor(covering);
                    if ((Vector3.Dot(centreDirection, anchor.Direction) < minDot ||
                         !TryPlace(anchor, anchor.Location, navigation, screen, size)) &&
                        (!globeOverview || MajorSpansView(atlas, world, navigation, screen, covering)))
                        TryPlace(anchor, centre, navigation, screen, size);
                }
            }
            foreach (var anchor in anchors)
            {
                if (used >= limit) break;
                if (!showRegions && !anchor.Place.IsMajor) break;
                if (!showMajors && anchor.Place.IsMajor) continue;
                if (Vector3.Dot(centreDirection, anchor.Direction) < minDot || shownNames.Contains(anchor.Place.Name)) continue;
                TryPlace(anchor, anchor.Location, navigation, screen, size);
            }
            HideUnused();
        }

        // A small offshore island can belong to a continent whose main anchor is on the far side.
        // Only relocate a globe label when the surrounding visible surface also belongs to it.
        static bool MajorSpansView(INaturalAtlas atlas, WorldData world, FlatScrollNavigator navigation, Rect screen, NaturalPlace major)
        {
            float radius = Mathf.Min(screen.width, screen.height) * .10f;
            int hits = 0;
            for (int i = 0; i < 4; i++)
            {
                Vector2 axis = i < 2 ? Vector2.right : Vector2.up;
                var sample = screen.center + axis * (i % 2 == 0 ? radius : -radius);
                if (!navigation.TryGetPlanetLocation(sample, out var location)) continue;
                var point = new FlatSeaPoint(location.Longitude / RadiansPerDegree, location.Latitude / RadiansPerDegree);
                var address = atlas.Lookup(point.Longitude, point.Latitude, FlatGeographicSurface.WaterAt(world, point));
                if (ReferenceEquals(address.Major, major) && ++hits >= 2) return true;
            }
            return false;
        }

        bool TryPlace(Anchor anchor, PlanetLocation location, FlatScrollNavigator navigation, Rect screen, Vector2 size)
        {
            if (!navigation.TryProjectLocationToScreen(location, out var point)) return false;
            var x = (point.x - screen.xMin) * size.x / screen.width;
            var y = (screen.yMax - point.y) * size.y / screen.height;
            var box = new Rect(x - anchor.Width * .5f, y - anchor.Height * .5f, anchor.Width, anchor.Height);
            if (box.xMin < 4 || box.xMax > size.x - 4 || box.yMin < 4 || box.yMax > size.y - 4) return false;
            for (int i = 0; i < used; i++) if (occupied[i].Overlaps(box)) return false;
            // The viewport is behind movable HUD panels and the minimap. Respect their actual positions.
            if (viewport.panel?.Pick(viewport.LocalToWorld(box.center)) != viewport) return false;

            if (used == labels.Count)
            {
                var label = new Label { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform, enableRichText = false };
                label.AddToClassList("natural-place-label");
                layer.Add(label);
                labels.Add(label);
            }
            var slot = labels[used];
            if (!ReferenceEquals(slot.userData, anchor.Place))
            {
                slot.userData = anchor.Place;
                slot.text = anchor.Place.Name;
                slot.EnableInClassList("natural-major-label", anchor.Place.IsMajor);
                slot.EnableInClassList("natural-region-label", !anchor.Place.IsMajor);
                slot.style.fontSize = anchor.FontSize;
                slot.style.width = anchor.Width;
                slot.style.height = anchor.Height;
            }
            if (used >= visibleCount) slot.style.display = DisplayStyle.Flex;
            slot.style.translate = new Translate(box.x, box.y, 0);
            occupied[used++] = Rect.MinMaxRect(box.xMin - 6, box.yMin - 3, box.xMax + 6, box.yMax + 3);
            shownNames.Add(anchor.Place.Name);
            return true;
        }

        void HideUnused()
        {
            for (int i = used; i < visibleCount; i++) labels[i].style.display = DisplayStyle.None;
            visibleCount = used;
        }
    }
}
