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
            bool dense = names.Count > 120;
            bool warmed = false;
            if (!navigating)
            {
                // Prepare names outside the viewport too, in bounded batches while the camera is resting.
                int warmLimit = Math.Min(names.Count, 96);
                int end = Math.Min(warmCursor + 8, warmLimit);
                while (warmCursor < end) warmed |= Prepare(names[warmCursor++]);
            }
            var stamp = (cam.projectionMatrix * cam.worldToCameraMatrix, cam.pixelRect, nav.CenterTile, nav.MinimapOrigin,
                nav.Morph, nav.MinimapMorph, nav.DisplaySpin, nav.Distance, nav.PixelsPerTile, nav.TownSurfaceRevision, nav.IsAtlas);
            if (!warmed && territoryViewValid && territoryView.Equals(stamp)) return placements.Count;
            Begin(nav, cam);
            var view = cam.pixelRect;
            int maxPlacements = dense ? 48 : 36;
            for (int i = 0; i < names.Count && placements.Count < maxPlacements; i++)
            {
                var name = names[i];
                var anchor = PlanetCoordinateSystem.FromMapUV((double)name.TileX / world.Width, (double)name.TileY / world.Height);
                if (!nav.TryProjectLocationToScreen(anchor, out var screen) || !view.Contains(screen)) continue;
                if (!territoryCaptions.TryGetValue(name, out var caption))
                {
                    if (navigating) continue;
                    Prepare(name);
                    territoryCaptions.TryGetValue(name, out caption);
                }
                if (caption?.Glyphs == null) continue;
                if (!AppendTerritory(caption, view)) continue;
                var box = placements[placements.Count - 1].ScreenBounds;
                if (dense && box.height < 9f && box.width < 16f) { DiscardLast(); continue; }
                var padded = Rect.MinMaxRect(box.xMin - 3, box.yMin - 2, box.xMax + 3, box.yMax + 2);
                for (int k = 0; k < placements.Count - 1; k++)
                    if (placements[k].ScreenBounds.Overlaps(padded)) { DiscardLast(); break; }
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
            float em = Mathf.Min(surface.Height / Mathf.Max(.01f, hi.y - lo.y), surface.Length * .91f / Mathf.Max(.01f, hi.x - lo.x));
            int segments = Mathf.Clamp(Mathf.CeilToInt(em * 180f / height / 1.6f), 1, 6);
            int side = segments + 1;
            var glyphs = letters.ToArray();
            var meshVertices = new MapVertex[side * side * glyphs.Length];
            caption.Anchor = Address(surface.At(0).Tile);
            caption.Heading = Address(surface.At(surface.Length * .06f).Tile);
            // A bent strip near the pole can be considerably narrower in one glyph corner.
            // Fit the real outlines in both reading directions before publishing this mesh.
            for (; em > .00001f; em *= .8f)
            {
                float inkWidth = (hi.x - lo.x) * em;
                float extra = Mathf.Max(0, Mathf.Min(inkWidth * .2f, surface.Length * .91f - inkWidth));
                if (Fit(em, extra))
                {
                    caption.Glyphs = glyphs; caption.Vertices = meshVertices; caption.EmDegrees = em * 180f / height;
                    return;
                }
            }
            PlanetLocation Address(AW3Vec2 p) => PlanetCoordinateSystem.FromMapUV((double)p.X / width, (double)p.Y / height);
            bool Fit(float scale, float extra)
            {
                int index = 0;
                for (int i = 0; i < glyphs.Length; i++)
                {
                    var glyph = glyphs[i];
                    glyph.FirstVertex = index; glyph.Segments = segments; glyphs[i] = glyph;
                    float tracking = glyphs.Length > 1 ? (i / (glyphs.Length - 1f) - .5f) * extra : 0;
                    float advance = (glyph.Quad.center.x - centre.x) * scale + tracking;
                    var forward = surface.At(advance); var reverse = surface.At(-advance);
                    for (int row = 0; row <= segments; row++)
                    for (int col = 0; col <= segments; col++)
                    {
                        var uv = new Vector2((float)col / segments, (float)row / segments);
                        var p = Rect.NormalizedToPoint(glyph.Quad, uv);
                        float x = (p.x - glyph.Quad.center.x) * scale, y = (p.y - centre.y) * scale;
                        if (!surface.TryOffset(forward, x, y, out var a) || !surface.TryOffset(reverse, -x, -y, out var b)) return false;
                        meshVertices[index++] = new MapVertex { Forward = Address(a), Reverse = Address(b), Uv = Rect.NormalizedToPoint(glyph.Uv, uv) };
                    }
                }
                return true;
            }
        }

        bool AppendTerritory(TerritoryCaption caption, Rect view)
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
            foreach (var v in caption.Vertices)
            {
                var address = caption.Reverse ? v.Reverse : v.Forward;
                if (!navigation.TryProjectLocationToWorld(address, out var position))
                { Trim(start, firstGlyph); return false; }
                var point = camera.WorldToScreenPoint(position);
                if (!(point.z > 0) || !FMath.Finite(point.x) || !FMath.Finite(point.y))
                { Trim(start, firstGlyph); return false; }
                lo = Vector2.Min(lo, point); hi = Vector2.Max(hi, point);
                vertices.Add(position);
                uvs.Add(new Vector3(v.Uv.x, v.Uv.y, bias));
                geography.Add(new Vector4((float)address.Longitude, (float)address.Latitude, 2, .97f));
            }
            var box = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            // A cut through the flat atlas may send adjacent glyph vertices to opposite page edges.
            if (!view.Overlaps(box) || box.width > view.width * .86f || box.height > view.height * .86f)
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
