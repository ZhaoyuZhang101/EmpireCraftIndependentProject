using System;
using System.Runtime.CompilerServices;
using EmpireCraft.Core;
using EmpireCraft.UI;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.TextCore.Text;

namespace Orbis.Flat
{
    internal sealed partial class FlatNaturalGeographyInk
    {
        struct MapVertex
        {
            internal PlanetLocation Forward, Reverse;
            internal Vector2 Uv;
        }

        sealed class TerritoryCaption
        {
            internal string Text;
            internal bool Seal, Reverse;
            internal float EmDegrees;
            internal Letter[] Glyphs;
            internal MapVertex[] Vertices;
            internal PlanetLocation Anchor, Heading;
        }

        ConditionalWeakTable<AW3MapLabelEntry, TerritoryCaption> territoryCaptions = new();
        AW3MapLabelPlan territoryPlan;
        (string main, string fallback, bool seal) territoryFonts;
        (Matrix4x4, Rect, Vector2, Vector2, float, float, float, float, float, int, bool) territoryView;
        int warmCursor;
        bool territoryViewValid;
        internal int TerritoryTypesets { get; private set; }

        internal int DrawTerritories(EmpireWorld world, AW3MapLabelPlan plan, FlatScrollNavigator nav, Camera cam,
            bool navigating, Func<EmpireWorld, long, bool> sealRealm)
        {
            var selection = (TerritoryFonts.Choice, TerritoryFonts.Fallback, TerritoryFonts.SealHuaxia);
            if (!territoryFonts.Equals(selection) || NeedsRebuild)
            {
                territoryFonts = selection;
                territoryCaptions = new();
                fonts.Clear();
                warmCursor = 0;
                territoryViewValid = false;
            }
            if (plan != territoryPlan)
            {
                territoryPlan = plan;
                warmCursor = 0;
                territoryViewValid = false;
            }
            var names = plan.CountryLabels;
            var subNames = plan.CityLabels;
            bool hasSubTier = subNames != null && subNames.Count > 0;
            // Smooth 2-tier zoom cross-fade on Earth Province mode:
            // mid/far zoom shows outer Province names; zooming in close fades Provinces out and reveals nested EU5 Location names!
            float hrPx = (8192f / Mathf.Max(1f, world.Width * Mathf.Max(0.01f, nav.PixelsPerTile))) *
                (Mathf.Max(480f, cam.pixelRect.height) / 900f);
            float subT = hasSubTier && !nav.IsAtlas && !nav.IsGlobe
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.20f, 0.12f, hrPx))
                : 0f;
            float outerAlpha = 0.97f * (1f - subT);
            float innerAlpha = 0.95f * subT;
            bool dense = names.Count > 120;
            bool warmed = false;
            if (!navigating)
            {
                // Prepare names outside the viewport too, in bounded batches while the camera is resting.
                int warmLimit = Math.Min(names.Count, 192);
                int end = Math.Min(warmCursor + 12, warmLimit);
                while (warmCursor < end) warmed |= Prepare(names[warmCursor++]);
            }
            var stamp = (cam.projectionMatrix * cam.worldToCameraMatrix, cam.pixelRect, nav.CenterTile, nav.MinimapOrigin,
                nav.Morph, nav.MinimapMorph, nav.DisplaySpin, nav.Distance, nav.PixelsPerTile, nav.TownSurfaceRevision, nav.IsAtlas);
            if (!warmed && territoryViewValid && territoryView.Equals(stamp)) return placements.Count;
            Begin(nav, cam);
            var view = cam.pixelRect;
            // Allow labels whose center scrolled slightly past the viewport edge to stay visible
            // whenever their glyphs still overlap the screen (AppendTerritory verifies exact overlap).
            var expandedView = Rect.MinMaxRect(
                view.xMin - view.width * .45f, view.yMin - view.height * .45f,
                view.xMax + view.width * .45f, view.yMax + view.height * .45f);
            int maxPlacements = dense ? 72 : 64;
            if (outerAlpha > 0.03f)
            {
                for (int i = 0; i < names.Count && placements.Count < maxPlacements; i++)
                {
                    var name = names[i];
                    var anchor = PlanetCoordinateSystem.FromMapUV((double)name.TileX / world.Width, (double)name.TileY / world.Height);
                    if (!nav.TryProjectLocationToScreen(anchor, out var screen) || !expandedView.Contains(screen)) continue;
                    if (!territoryCaptions.TryGetValue(name, out var caption))
                    {
                        if (navigating) continue;
                        Prepare(name);
                        territoryCaptions.TryGetValue(name, out caption);
                    }
                    if (caption?.Glyphs == null) continue;
                    if (!AppendTerritory(caption, view, outerAlpha)) continue;
                    var box = placements[placements.Count - 1].ScreenBounds;
                    if (dense && box.height < 8f && box.width < 14f) { DiscardLast(); continue; }
                    var padded = Rect.MinMaxRect(box.xMin - 3, box.yMin - 2, box.xMax + 3, box.yMax + 2);
                    var sameTextPadded = Rect.MinMaxRect(box.xMin - 36, box.yMin - 24, box.xMax + 36, box.yMax + 24);
                    for (int k = 0; k < placements.Count - 1; k++)
                    {
                        var prev = placements[k];
                        bool sameText = string.Equals(prev.Name, caption.Text, StringComparison.Ordinal);
                        if (prev.ScreenBounds.Overlaps(sameText ? sameTextPadded : padded)) { DiscardLast(); break; }
                    }
                }
            }
            if (innerAlpha > 0.03f)
            {
                int subStart = placements.Count;
                int maxSubPlacements = subStart + 96;
                for (int i = 0; i < subNames.Count && placements.Count < maxSubPlacements; i++)
                {
                    var name = subNames[i];
                    var anchor = PlanetCoordinateSystem.FromMapUV((double)name.TileX / world.Width, (double)name.TileY / world.Height);
                    if (!nav.TryProjectLocationToScreen(anchor, out var screen) || !expandedView.Contains(screen)) continue;
                    if (!territoryCaptions.TryGetValue(name, out var caption))
                    {
                        if (navigating) continue;
                        Prepare(name);
                        territoryCaptions.TryGetValue(name, out caption);
                    }
                    if (caption?.Glyphs == null) continue;
                    if (!AppendTerritory(caption, view, innerAlpha)) continue;
                    var box = placements[placements.Count - 1].ScreenBounds;
                    if (box.height < 6.5f && box.width < 11f) { DiscardLast(); continue; }
                    var padded = Rect.MinMaxRect(box.xMin - 2, box.yMin - 1.5f, box.xMax + 2, box.yMax + 1.5f);
                    // Only collide sub-locations against other sub-locations so cross-fading outer Province doesn't block them!
                    for (int k = subStart; k < placements.Count - 1; k++)
                    {
                        if (placements[k].ScreenBounds.Overlaps(padded)) { DiscardLast(); break; }
                    }
                }
            }
            End(reusePrintedTopology: true);
            territoryView = stamp;
            territoryViewValid = true;
            return placements.Count;

            bool Prepare(AW3MapLabelEntry entry)
            {
                bool useSeal = entry.EntityKey >= 0 && TerritoryFonts.SealHuaxia && sealRealm(world, entry.EntityKey) && TerritoryFonts.Seal.HasValue;
                if (territoryCaptions.TryGetValue(entry, out var existing))
                {
                    if (existing.Seal == useSeal) return false;
                    territoryCaptions.Remove(entry);
                }
                var caption = new TerritoryCaption { Text = useSeal ? TerritoryFonts.SealText(entry.DisplayName) : entry.DisplayName, Seal = useSeal };
                var font = (useSeal ? TerritoryFonts.Seal : TerritoryFonts.Main)?.fontAsset;
                if (!font) font = BeiweiFont.Asset;
                if (font && entry.Baseline != null)
                    TypesetTerritory(caption, entry.Baseline, font, world.Width, world.Height);
                territoryCaptions.Add(entry, caption);
                TerritoryTypesets++;
                return true;
            }
        }

        void TypesetTerritory(TerritoryCaption caption, ParchmentNameCurve curve, FontAsset font, int width, int height)
        {
            if (!Layout(caption.Text, false, out var centre, font)) return;
            Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
            foreach (var letter in letters)
            { lo = Vector2.Min(lo, letter.Quad.min); hi = Vector2.Max(hi, letter.Quad.max); }
            var surface = new ParchmentNameCurve.SurfaceMetric(curve, width, height);
            float textW = Mathf.Max(.01f, hi.x - lo.x);
            float textH = Mathf.Max(.01f, hi.y - lo.y);
            // CK3 00_graphics.txt ratios: SCALE_CAP_WIDTH = 0.90, MAX_STRETCH_FACTOR = 1.20,
            // and COUNTRY_NAMES_LENGTH_CURVE_CUTOFF = 2 (1-2 character names stay cleanly straight).
            float em = Mathf.Min(surface.Height * .95f / textH, surface.Length * .90f / textW);
            int segments = Mathf.Clamp(Mathf.CeilToInt(em * 180f / height / 1.6f), 1, 6);
            int side = segments + 1;
            var glyphs = letters.ToArray();
            var meshVertices = new MapVertex[side * side * glyphs.Length];
            var midFrame = surface.At(0);
            caption.Anchor = Address(midFrame.Tile);
            caption.Heading = Address(surface.At(surface.Length * .06f).Tile);
            float maxStretch = glyphs.Length == 2 ? .32f : .20f;
            bool preferStraight = glyphs.Length <= 2;

            // Gently step down only if a bent polar/curved glyph corner exits the certified ribbon.
            float initialEm = em;
            for (; em > .00001f; em *= .92f)
            {
                float inkWidth = textW * em;
                float extra = Mathf.Max(0, Mathf.Min(inkWidth * maxStretch, surface.Length * .88f - inkWidth));
                if (preferStraight && Fit(em, extra, straight: true, requireRibbon: true))
                {
                    caption.Glyphs = glyphs; caption.Vertices = meshVertices; caption.EmDegrees = em * 180f / height;
                    return;
                }
                if (Fit(em, extra, straight: false, requireRibbon: true))
                {
                    caption.Glyphs = glyphs; caption.Vertices = meshVertices; caption.EmDegrees = em * 180f / height;
                    return;
                }
                // Never crush a valid baseline below 68% of its fitted CK3 scale due to SDF padding corners.
                if (em <= initialEm * .70f)
                {
                    float fallbackEm = initialEm * .84f;
                    float fallbackInk = textW * fallbackEm;
                    float fallbackExtra = Mathf.Max(0, Mathf.Min(fallbackInk * maxStretch, surface.Length * .88f - fallbackInk));
                    Fit(fallbackEm, fallbackExtra, straight: preferStraight, requireRibbon: false);
                    caption.Glyphs = glyphs; caption.Vertices = meshVertices; caption.EmDegrees = fallbackEm * 180f / height;
                    return;
                }
            }
            PlanetLocation Address(AW3Vec2 p) => PlanetCoordinateSystem.FromMapUV((double)p.X / width, (double)p.Y / height);
            bool Fit(float scale, float extra, bool straight, bool requireRibbon)
            {
                int index = 0;
                for (int i = 0; i < glyphs.Length; i++)
                {
                    var glyph = glyphs[i];
                    glyph.FirstVertex = index; glyph.Segments = segments; glyphs[i] = glyph;
                    float tracking = glyphs.Length > 1 ? (i / (glyphs.Length - 1f) - .5f) * extra : 0;
                    float advance = (glyph.Quad.center.x - centre.x) * scale + tracking;
                    var forward = straight ? midFrame : surface.At(advance);
                    var reverse = straight ? midFrame : surface.At(-advance);
                    float alongShift = straight ? advance : 0f;
                    for (int row = 0; row <= segments; row++)
                    for (int col = 0; col <= segments; col++)
                    {
                        var uv = new Vector2((float)col / segments, (float)row / segments);
                        var p = Rect.NormalizedToPoint(glyph.Quad, uv);
                        float x = (p.x - glyph.Quad.center.x) * scale + alongShift, y = (p.y - centre.y) * scale;
                        bool okA = surface.TryOffset(forward, x, y, out var a);
                        bool okB = surface.TryOffset(reverse, -x, -y, out var b);
                        if (requireRibbon && (!okA || !okB)) return false;
                        meshVertices[index++] = new MapVertex { Forward = Address(a), Reverse = Address(b), Uv = Rect.NormalizedToPoint(glyph.Uv, uv) };
                    }
                }
                return true;
            }
        }

        bool AppendTerritory(TerritoryCaption caption, Rect view, float alpha = .97f)
        {
            if (!navigation.TryProjectLocationToWorld(caption.Anchor, out var anchor) ||
                !navigation.TryProjectLocationToWorld(caption.Heading, out var heading)) return false;
            var screen = (Vector2)camera.WorldToScreenPoint(anchor);
            var axis = (Vector2)camera.WorldToScreenPoint(heading) - screen;
            // A north/south inscription stays readable through small camera rotations near the pole.
            if (Mathf.Abs(axis.x) > axis.magnitude * .15f) caption.Reverse = axis.x < 0;
            int start = vertices.Count, firstGlyph = drawn.Count;
            float step = caption.EmDegrees * Mathf.Deg2Rad / caption.Glyphs[0].Segments;
            float bias = Mathf.Clamp(step * (.10f * (1 - navigation.Morph) + .015f) + step * step * .3f, 1e-6f, .005f);
            Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
            int side = caption.Glyphs[0].Segments + 1;
            int vertsPerGlyph = side * side;
            float wrapLimit = Mathf.Min(view.width, view.height) * .32f;
            float wrapLimitSq = wrapLimit * wrapLimit;
            Vector2[] glyphPts = new Vector2[vertsPerGlyph];
            for (int vi = 0; vi < caption.Vertices.Length; vi++)
            {
                var v = caption.Vertices[vi];
                var address = caption.Reverse ? v.Reverse : v.Forward;
                if (!navigation.TryProjectLocationToWorld(address, out var position))
                { Trim(start, firstGlyph); return false; }
                var point = camera.WorldToScreenPoint(position);
                if (!(point.z > 0) || !FMath.Finite(point.x) || !FMath.Finite(point.y))
                { Trim(start, firstGlyph); return false; }
                // Catch flat-atlas / azimuthal projection-cut jumps along BOTH rows and columns inside one glyph.
                int localV = vi % vertsPerGlyph;
                var pt2 = new Vector2(point.x, point.y);
                glyphPts[localV] = pt2;
                int col = localV % side;
                if (col > 0 && (pt2 - glyphPts[localV - 1]).sqrMagnitude > wrapLimitSq)
                { Trim(start, firstGlyph); return false; }
                if (localV >= side && (pt2 - glyphPts[localV - side]).sqrMagnitude > wrapLimitSq)
                { Trim(start, firstGlyph); return false; }
                lo = Vector2.Min(lo, point); hi = Vector2.Max(hi, point);
                vertices.Add(position);
                uvs.Add(new Vector3(v.Uv.x, v.Uv.y, bias));
                geography.Add(new Vector4((float)address.Longitude, (float)address.Latitude, 2, alpha));
            }
            var box = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            // Require a meaningful visible portion inside the viewport (past the thin HUD border) so an
            // off-screen giant label barely grazing the screen edge never counts as visible or blocks local labels.
            float topInset = Mathf.Min(48f, view.height * .08f);
            float visW = Mathf.Max(0f, Mathf.Min(box.xMax, view.xMax) - Mathf.Max(box.xMin, view.xMin));
            float visH = Mathf.Max(0f, Mathf.Min(box.yMax, view.yMax - topInset) - Mathf.Max(box.yMin, view.yMin));
            float boxArea = Mathf.Max(1f, box.width * box.height);
            if (visW <= 0f || visH <= 0f || (visW * visH) < boxArea * .22f ||
                box.width > view.width * 2.5f || box.height > view.height * 2.5f)
            { Trim(start, firstGlyph); return false; }
            foreach (var source in caption.Glyphs)
            {
                var glyph = source;
                glyph.FirstVertex += start;
                drawn.Add(glyph);
            }
            placements.Add(new Placement(caption.Text, caption.Anchor, 0, caption.EmDegrees, box, start, vertices.Count - start, firstGlyph));
            return true;
        }
    }
}
