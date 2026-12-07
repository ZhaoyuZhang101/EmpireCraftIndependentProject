using System;
using System.Collections.Generic;
using EmpireCraft.UI;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    /// <summary>Typesets a line along a great circle and drapes the glyphs over the drawn terrain triangles.</summary>
    internal sealed partial class FlatNaturalGeographyInk : IDisposable
    {
        internal readonly struct Placement
        {
            internal readonly string Name;
            internal readonly PlanetLocation Anchor;
            internal readonly float BearingDegrees, EmDegrees;
            internal readonly Rect ScreenBounds;
            internal readonly int FirstVertex, VertexCount, FirstGlyph;

            internal Placement(string name, PlanetLocation anchor, float bearing, float em, Rect bounds,
                int firstVertex, int vertexCount, int firstGlyph)
            {
                Name = name; Anchor = anchor; BearingDegrees = bearing; EmDegrees = em; ScreenBounds = bounds;
                FirstVertex = firstVertex; VertexCount = vertexCount; FirstGlyph = firstGlyph;
            }
        }

        // One texture page usually holds the whole map. A rare glyph may live on a fallback or another page.
        sealed class Page
        {
            internal readonly List<int> Indices = new List<int>(2048);
            internal readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
        }

        struct Letter
        {
            internal uint Code;
            internal FontAsset Font;
            internal Glyph Glyph;
            internal GlyphRect Rect;
            internal Texture2D Texture;
            internal Rect Quad, Uv;
            internal float Advance;
            internal bool Bitmap;
            internal int FirstVertex, Segments;
        }

        readonly struct Baseline
        {
            readonly PlanetVector centre, along, across;

            internal Baseline(PlanetTangentFrame frame, double bearing)
            {
                centre = frame.Up;
                double cs = Math.Cos(bearing), sn = Math.Sin(bearing);
                along = frame.East * cs + frame.North * sn;
                across = frame.North * cs - frame.East * sn;
            }

            internal PlanetLocation At(double x, double y)
            {
                var radial = centre * Math.Cos(x) + along * Math.Sin(x);
                var point = radial * Math.Cos(y) + across * Math.Sin(y);
                return PlanetCoordinateSystem.FromWorld(point, default, 1);
            }
        }

        static readonly int MainTex = Shader.PropertyToID("_MainTex");
        static readonly int Bitmap = Shader.PropertyToID("_Bitmap");
        static readonly System.Reflection.MethodInfo FlushFontUpdateQueue =
            typeof(FontAsset).GetMethod("UpdateFontAssetsInUpdateQueue",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        readonly uint[] singleCodeBuffer = new uint[1];
        readonly List<Vector3> vertices = new List<Vector3>(2048);
        readonly List<Vector3> uvs = new List<Vector3>(2048);
        readonly List<Vector4> geography = new List<Vector4>(2048);
        readonly List<Placement> placements = new List<Placement>(28);
        readonly List<Letter> letters = new List<Letter>(16), drawn = new List<Letter>(128);
        readonly List<(Texture2D page, int segments)> printedTopology = new();
        readonly List<Page> pages = new List<Page>(2);
        readonly Dictionary<Texture2D, int> pageIndices = new Dictionary<Texture2D, int>();
        readonly Dictionary<(FontAsset, uint), FontAsset> fonts = new Dictionary<(FontAsset, uint), FontAsset>();
        readonly HashSet<FontAsset> visited = new HashSet<FontAsset>();
        readonly CommandBuffer stamp = new CommandBuffer { name = "Natural geography | terrain depth" };
        readonly CommandBuffer composite = new CommandBuffer { name = "Natural geography | composite ink" };
        Camera camera;
        FlatScrollNavigator navigation;
        FontAsset primary;
        Mesh mesh;
        Material material;
        RenderTexture inkTexture;
        bool attached;

        internal Mesh SurfaceMesh => mesh;
        internal IReadOnlyList<Placement> Placements => placements;
        // TextCore appends new glyphs without moving old ones. Recheck the records we actually draw
        // in case an atlas is explicitly cleared, regenerated or replaced while the camera is still.
        internal bool NeedsRebuild
        {
            get
            {
                for (int i = 0; i < drawn.Count; i++)
                {
                    var letter = drawn[i];
                    if (!letter.Font || !letter.Texture ||
                        !letter.Font.characterLookupTable.TryGetValue(letter.Code, out var character) ||
                        character.glyph != letter.Glyph || !letter.Rect.Equals(character.glyph.glyphRect) ||
                        character.glyph.atlasIndex >= letter.Font.atlasTextureCount ||
                        letter.Font.atlasTextures[character.glyph.atlasIndex] != letter.Texture) return true;
                }
                return false;
            }
        }

        internal void Begin(FlatScrollNavigator nav, Camera viewCamera)
        {
            if (camera != viewCamera) Detach();
            navigation = nav;
            camera = viewCamera;
            vertices.Clear(); uvs.Clear(); geography.Clear(); drawn.Clear(); placements.Clear();
            if (!primary) primary = BeiweiFont.Asset ? BeiweiFont.Asset : PixelFont.Definition?.fontAsset;
        }

        FontAsset FindFont(uint code, FontAsset font)
        {
            if (!font || !visited.Add(font)) return null;
            if (!font.characterLookupTable.ContainsKey(code) && font.atlasPopulationMode == AtlasPopulationMode.Dynamic)
            {
                singleCodeBuffer[0] = code;
                font.TryAddCharacters(singleCodeBuffer, false);
                FlushFontUpdateQueue?.Invoke(null, null);
            }
            if (font.HasCharacter(code, false, false) && HasRenderableGlyph(font, code)) return font;
            var fallbacks = font.fallbackFontAssetTable;
            if (fallbacks != null)
                for (int i = 0; i < fallbacks.Count; i++)
                {
                    var match = FindFont(code, fallbacks[i]);
                    if (match) return match;
                }
            return null;
        }

        static bool HasRenderableGlyph(FontAsset font, uint code)
        {
            if (!font.characterLookupTable.TryGetValue(code, out var character) || character?.glyph == null) return false;
            if (code <= 0xFFFF && char.IsWhiteSpace((char)code)) return true;
            var rect = character.glyph.glyphRect;
            return rect.width > 0 && rect.height > 0 && character.glyph.atlasIndex < font.atlasTextureCount;
        }

        bool ReadLetter(uint code, FontAsset family, out Letter letter)
        {
            letter = default;
            var key = (family, code);
            if (!fonts.TryGetValue(key, out var font) || !font || !HasRenderableGlyph(font, code))
            {
                visited.Clear();
                font = FindFont(code, family);
                if (!font) return false;
                fonts[key] = font;
            }
            var character = font.characterLookupTable[code];
            var glyph = character.glyph;
            if (glyph == null || glyph.atlasIndex >= font.atlasTextureCount) return false;
            var texture = font.atlasTextures[glyph.atlasIndex];
            if (!texture || texture.width <= 0 || texture.height <= 0) return false;
            var metrics = glyph.metrics;
            var rect = glyph.glyphRect;
            bool bitmap = font.atlasRenderMode == GlyphRenderMode.RASTER_HINTED || font.atlasRenderMode == GlyphRenderMode.RASTER;
            float scale = character.scale * glyph.scale * font.faceInfo.scale / font.faceInfo.pointSize;
            float pad = bitmap ? 0 : Mathf.Min(3, font.atlasPadding);
            letter = new Letter
            {
                Code = code, Font = font, Glyph = glyph, Rect = rect, Texture = texture, Bitmap = bitmap,
                Advance = metrics.horizontalAdvance * scale,
                Quad = Rect.MinMaxRect((metrics.horizontalBearingX - pad) * scale,
                    (metrics.horizontalBearingY - metrics.height - pad) * scale,
                    (metrics.horizontalBearingX + metrics.width + pad) * scale, (metrics.horizontalBearingY + pad) * scale),
                Uv = Rect.MinMaxRect((rect.x - pad) / texture.width, (rect.y - pad) / texture.height,
                    (rect.x + rect.width + pad) / texture.width, (rect.y + rect.height + pad) / texture.height)
            };
            return true;
        }

        bool Layout(string name, bool major, out Vector2 centre, FontAsset territoryFont = null)
        {
            letters.Clear();
            centre = default;
            var activeFont = territoryFont ? territoryFont : primary;
            if (activeFont && activeFont.atlasPopulationMode == AtlasPopulationMode.Dynamic)
            {
                bool missing = false;
                for (int i = 0; i < name.Length; i++)
                {
                    uint c = name[i];
                    if (char.IsSurrogatePair(name, i)) c = (uint)char.ConvertToUtf32(name[i], name[++i]);
                    if (!activeFont.characterLookupTable.ContainsKey(c)) { missing = true; break; }
                }
                if (missing)
                {
                    activeFont.TryAddCharacters(name, false);
                    FlushFontUpdateQueue?.Invoke(null, null);
                }
            }
            Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
            float pen = 0;
            for (int i = 0; i < name.Length; i++)
            {
                uint code = name[i];
                if (char.IsSurrogatePair(name, i)) code = (uint)char.ConvertToUtf32(name[i], name[++i]);
                if (!ReadLetter(code, territoryFont ? territoryFont : primary, out var letter) &&
                    (!territoryFont || !ReadLetter(0x25a1, territoryFont, out letter))) return false;
                if (letter.Rect.width > 0 && letter.Rect.height > 0)
                {
                    letter.Quad.x += pen;
                    lo = Vector2.Min(lo, letter.Quad.min); hi = Vector2.Max(hi, letter.Quad.max);
                    letters.Add(letter);
                }
                float tracking = territoryFont ? 0 : code < 256 ? .025f : major ? .14f : .075f;
                pen += letter.Advance + tracking;
            }
            if (letters.Count == 0) return false;
            centre = (lo + hi) * .5f;
            return true;
        }

        // A transported chart can point south-up at a pole. Reverse both physical axes together
        // when the line would read upside down. A negative projected area belongs to a folded back face.
        bool ReadableDirection(Baseline line, PlanetLocation anchor, double radians, out double sign)
        {
            sign = 1;
            double probe = Math.Max(1e-6, Math.Min(.004, radians * .2));
            if (!navigation.TryProjectLocationToWorld(anchor, out var centreWorld) ||
                !navigation.TryProjectLocationToWorld(line.At(probe, 0), out var alongWorld) ||
                !navigation.TryProjectLocationToWorld(line.At(0, probe), out var acrossWorld)) return false;
            var centre = camera.WorldToScreenPoint(centreWorld);
            var along = camera.WorldToScreenPoint(alongWorld) - centre;
            var across = camera.WorldToScreenPoint(acrossWorld) - centre;
            if (along.x * across.y - along.y * across.x <= 0) return false;
            if (along.x < 0) sign = -1;
            return true;
        }

        internal bool TryAppend(string name, PlanetLocation anchor, float bearingDegrees, float emDegrees, bool water,
            bool major, float opacity, out Rect screenBounds)
        {
            screenBounds = default;
            if (!camera || !navigation || !primary || string.IsNullOrEmpty(name) || !(opacity > 0) || !(emDegrees > 0))
                return false;
            var frame = PlanetCoordinateSystem.LocalFrame(anchor, default, 1);
            var line = new Baseline(frame, bearingDegrees * (Math.PI / 180));
            double radians = emDegrees * (Math.PI / 180);
            if (!ReadableDirection(line, anchor, radians, out var sign) || !Layout(name, major, out var centre)) return false;

            int firstVertex = vertices.Count, firstGlyph = drawn.Count;
            int segments = Mathf.Clamp(Mathf.CeilToInt(emDegrees / 1.6f), 2, 8);
            // Only the depth value is biased. Geometry, perspective and picking retain the same geographic address.
            float step = (float)radians / segments;
            float depthBias = Mathf.Clamp(step * (.10f * (1 - navigation.Morph) + .015f) + step * step * .3f, 1e-6f, .005f);
            Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
            foreach (var source in letters)
            {
                var letter = source;
                letter.FirstVertex = vertices.Count; letter.Segments = segments;
                for (int row = 0; row <= segments; row++)
                for (int col = 0; col <= segments; col++)
                {
                    float x = (float)col / segments, y = (float)row / segments;
                    var xy = Rect.NormalizedToPoint(letter.Quad, new Vector2(x, y)) - centre;
                    var address = line.At(xy.x * radians * sign, xy.y * radians * sign);
                    if (!navigation.TryProjectLocationToWorld(address, out var position))
                    {
                        Trim(firstVertex, firstGlyph);
                        return false;
                    }
                    var screen = camera.WorldToScreenPoint(position);
                    if (!(screen.z > 0) || !FMath.Finite(screen.x) || !FMath.Finite(screen.y))
                    {
                        Trim(firstVertex, firstGlyph);
                        return false;
                    }
                    lo = Vector2.Min(lo, screen); hi = Vector2.Max(hi, screen);
                    vertices.Add(position);
                    uvs.Add(new Vector3(Mathf.Lerp(letter.Uv.xMin, letter.Uv.xMax, x),
                        Mathf.Lerp(letter.Uv.yMin, letter.Uv.yMax, y), depthBias));
                    geography.Add(new Vector4((float)address.Longitude, (float)address.Latitude,
                        water ? 1 : 0, Mathf.Clamp01(opacity)));
                }
                drawn.Add(letter);
            }
            screenBounds = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            placements.Add(new Placement(name, anchor, bearingDegrees, emDegrees, screenBounds,
                firstVertex, vertices.Count - firstVertex, firstGlyph));
            return true;
        }

        void Trim(int firstVertex, int firstGlyph)
        {
            int count = vertices.Count - firstVertex;
            vertices.RemoveRange(firstVertex, count); uvs.RemoveRange(firstVertex, count); geography.RemoveRange(firstVertex, count);
            drawn.RemoveRange(firstGlyph, drawn.Count - firstGlyph);
        }

        internal void DiscardLast()
        {
            if (placements.Count == 0) return;
            int index = placements.Count - 1;
            var last = placements[index];
            Trim(last.FirstVertex, last.FirstGlyph);
            placements.RemoveAt(index);
        }

        internal void End(bool reusePrintedTopology = false)
        {
            if (placements.Count == 0) { Hide(); return; }
            if (!mesh)
            {
                mesh = new Mesh { name = "Natural geography surface ink", hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
            }
            if (!material)
            {
                var shader = Resources.Load<Shader>("ORBIS/FlatWorld/NaturalGeographyInk");
                if (!shader || !shader.isSupported) { Hide(); return; }
                material = new Material(shader) { name = "Natural geography ink", hideFlags = HideFlags.HideAndDontSave };
            }

            // A wheel/drag normally moves the same letters. The triangle indices, submeshes
            // and recorded draw commands then stay resident; only their surface projection changes.
            bool sameTopology = reusePrintedTopology && attached && mesh.vertexCount == vertices.Count && printedTopology.Count == drawn.Count;
            for (int i = 0; sameTopology && i < drawn.Count; i++)
                sameTopology = printedTopology[i].page == drawn[i].Texture && printedTopology[i].segments == drawn[i].Segments;
            if (sameTopology)
            {
                mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetUVs(1, geography);
                mesh.RecalculateBounds();
                if (EnsureTarget()) RecordDraw();
                return;
            }
            printedTopology.Clear();
            pageIndices.Clear();
            foreach (var letter in drawn)
            {
                if (reusePrintedTopology) printedTopology.Add((letter.Texture, letter.Segments));
                if (!pageIndices.TryGetValue(letter.Texture, out int pageIndex))
                {
                    pageIndex = pageIndices.Count;
                    pageIndices.Add(letter.Texture, pageIndex);
                    if (pageIndex == pages.Count) pages.Add(new Page());
                    var page = pages[pageIndex];
                    page.Indices.Clear();
                    page.Properties.SetTexture(MainTex, letter.Texture);
                    page.Properties.SetFloat(Bitmap, letter.Bitmap ? 1 : 0);
                }
                var indices = pages[pageIndex].Indices;
                int side = letter.Segments + 1;
                for (int y = 0; y < letter.Segments; y++)
                for (int x = 0; x < letter.Segments; x++)
                {
                    int a = letter.FirstVertex + y * side + x, b = a + side;
                    indices.Add(a); indices.Add(b); indices.Add(a + 1);
                    indices.Add(a + 1); indices.Add(b); indices.Add(b + 1);
                }
            }
            mesh.Clear();
            if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetUVs(1, geography);
            mesh.subMeshCount = pageIndices.Count;
            for (int i = 0; i < pageIndices.Count; i++) mesh.SetTriangles(pages[i].Indices, i, false);
            mesh.RecalculateBounds();

            EnsureTarget();
            RecordDraw();
            if (!attached)
            {
                camera.AddCommandBuffer(CameraEvent.BeforeImageEffects, stamp);
                camera.AddCommandBuffer(CameraEvent.AfterImageEffects, composite);
                Camera.onPreCull += PrepareCamera;
                attached = true;
            }
        }

        bool EnsureTarget()
        {
            // BeforeImageEffects exposes the depth of the rendered camera viewport. The output
            // texture can also contain the surrounding HUD and can be larger than this depth.
            int width = Mathf.Max(1, camera.scaledPixelWidth), height = Mathf.Max(1, camera.scaledPixelHeight);
            if (inkTexture && inkTexture.width == width && inkTexture.height == height && inkTexture.IsCreated()) return false;
            ReleaseTexture();
            inkTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "Natural geography printed strokes", hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            inkTexture.Create();
            return true;
        }

        void PrepareCamera(Camera rendering)
        {
            if (rendering == camera && EnsureTarget()) RecordDraw();
        }

        void RecordDraw()
        {
            // Unity releases command-local temporary targets between these events. The surface stamp
            // owns its colour texture across the atmosphere pass and borrows the original terrain depth.
            stamp.Clear();
            stamp.SetRenderTarget(inkTexture, BuiltinRenderTextureType.CameraTarget);
            stamp.ClearRenderTarget(false, true, Color.clear);
            for (int i = 0; i < pageIndices.Count; i++)
                stamp.DrawMesh(mesh, Matrix4x4.identity, material, i, 0, pages[i].Properties);
            stamp.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            composite.Clear();
            composite.Blit(inkTexture, BuiltinRenderTextureType.CameraTarget, material, 1);
        }

        void ReleaseTexture()
        {
            if (!inkTexture) return;
            inkTexture.Release();
            Object.Destroy(inkTexture);
            inkTexture = null;
        }

        void Detach()
        {
            if (attached) Camera.onPreCull -= PrepareCamera;
            if (attached && camera)
            {
                camera.RemoveCommandBuffer(CameraEvent.BeforeImageEffects, stamp);
                camera.RemoveCommandBuffer(CameraEvent.AfterImageEffects, composite);
            }
            attached = false;
        }

        internal void Hide()
        {
            territoryViewValid = false;
            Detach();
            stamp.Clear(); composite.Clear();
            ReleaseTexture();
            printedTopology.Clear();
            placements.Clear(); drawn.Clear();
            if (mesh && mesh.vertexCount > 0) mesh.Clear();
        }

        public void Dispose()
        {
            Hide();
            stamp.Release(); composite.Release();
            if (mesh) Object.Destroy(mesh);
            if (material) Object.Destroy(material);
        }
    }
}
