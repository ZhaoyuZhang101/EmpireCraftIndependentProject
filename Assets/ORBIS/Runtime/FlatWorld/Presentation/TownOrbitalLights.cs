using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>Emissive footprints from one world's inhabited settlements, shared by its surface materials.</summary>
    public sealed class TownOrbitalLights : IDisposable
    {
        static readonly int AtlasId = Shader.PropertyToID("_TownLightAtlas");
        static readonly int CatalogId = Shader.PropertyToID("_TownLightCatalog");
        readonly WorldData world;
        readonly List<Material> targets = new List<Material>(2);
        readonly List<int> occupiedTiles = new List<int>();
        readonly HashSet<int> tileSet = new HashSet<int>();
        PlanetLocation[] sites = Array.Empty<PlanetLocation>();
        float[] strengths = Array.Empty<float>();
        Texture2D atlas;
        byte[] pixels;
        int resolution, channels, terrainRevision;
        FlatGeographicSurface survey;
        bool authoritative, disposed;

        public TownOrbitalLights(WorldData world) { this.world = world ?? throw new ArgumentNullException(nameof(world)); }

        internal void Apply(Material surface)
        {
            if (disposed || !surface) return;
            if (!targets.Contains(surface)) targets.Add(surface);
            Bind(surface);
        }

        void Bind(Material target)
        {
            target.SetTexture(AtlasId, atlas ? atlas : Texture2D.blackTexture);
            target.SetFloat(CatalogId, authoritative ? 1f : 0f);
        }

        /// <summary>Replace the complete catalogue. Intensities are in [0,1], with zero meaning unlit.</summary>
        public void Set(PlanetLocation[] locations, float[] intensities)
        {
            if (disposed) return;
            int count = locations?.Length ?? 0;
            if (count != (intensities?.Length ?? 0))
                throw new ArgumentException("A settlement intensity is required for each location.", nameof(intensities));
            bool same = authoritative && count == sites.Length;
            for (int i = 0; same && i < count; i++)
                same = sites[i].Longitude.Equals(locations[i].Longitude) && sites[i].Latitude.Equals(locations[i].Latitude) &&
                       strengths[i].Equals(intensities[i]);
            if (same) { RefreshGround(); return; }
            authoritative = true;
            if (sites.Length != count) { sites = new PlanetLocation[count]; strengths = new float[count]; }
            if (count > 0) { Array.Copy(locations, sites, count); Array.Copy(intensities, strengths, count); }
            Rebuild();
        }

        public void Clear() => Set(Array.Empty<PlanetLocation>(), Array.Empty<float>());

        internal void RefreshGround()
        {
            if (authoritative && (terrainRevision != world.EffectiveTerrainRevision || !ReferenceEquals(survey, world.GeographicSurface)))
                Rebuild();
        }

        void Allocate()
        {
            // An integral number of texels per model tile makes the inhabited-tile mask exact.
            resolution = Math.Max(1, Math.Min(8, Math.Min(4096, SystemInfo.maxTextureSize) / world.Width));
            var format = SystemInfo.SupportsTextureFormat(TextureFormat.R8) ? TextureFormat.R8 : TextureFormat.RGBA32;
            channels = format == TextureFormat.R8 ? 1 : 4;
            int width = world.Width * resolution, height = world.Height * resolution;
            atlas = new Texture2D(width, height, format, true, true)
            {
                name = "Settlement lights · " + world.Seed, filterMode = FilterMode.Trilinear,
                wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp, anisoLevel = 0,
                hideFlags = HideFlags.DontSave
            };
            pixels = new byte[width * height * channels];
        }

        void Rebuild()
        {
            terrainRevision = world.EffectiveTerrainRevision;
            survey = world.GeographicSurface;
            bool dirty = occupiedTiles.Count > 0;
            foreach (int tile in occupiedTiles)
            {
                int rowStart = Offset(tile);
                int stride = world.Width * resolution * channels;
                for (int y = 0; y < resolution; y++)
                    Array.Clear(pixels, rowStart + y * stride, resolution * channels);
            }
            occupiedTiles.Clear();
            tileSet.Clear();
            for (int i = 0; i < sites.Length; i++)
            {
                float strength = strengths[i];
                var site = sites[i];
                if (!FMath.Finite(strength) || strength <= 0 || double.IsNaN(site.Longitude) || double.IsInfinity(site.Longitude) ||
                    !(Math.Abs(site.Latitude) <= Math.PI * .5)) continue;
                double longitude = PlanetCoordinateSystem.NearestOffset(site.Longitude, PlanetCoordinateSystem.Tau);
                var geographic = new FlatSeaPoint(longitude * (180 / Math.PI), Math.Max(-90, Math.Min(90, site.Latitude * (180 / Math.PI))));
                if (!FlatGeographicSurface.IsGroundAt(world, geographic)) continue;
                if (!atlas) Allocate();
                double x = PlanetCoordinateSystem.MapU(site) * world.Width;
                double y = Math.Min(world.Height - 1e-8, PlanetCoordinateSystem.MapV(site) * world.Height);
                int tile = (int)y * world.Width + (int)x;
                if (tileSet.Add(tile)) occupiedTiles.Add(tile);
                Stamp(tile, x - (int)x, y - (int)y, Math.Cos(site.Latitude), Mathf.Clamp01(strength));
                dirty = true;
            }
            if (atlas && dirty)
            {
                atlas.SetPixelData(pixels, 0);
                atlas.Apply(true, false);
            }
            foreach (var target in targets) if (target) Bind(target);
        }

        int Offset(int tile) => ((tile / world.Width) * resolution * world.Width * resolution + (tile % world.Width) * resolution) * channels;

        void Stamp(int tile, double fx, double fy, double latitudeScale, float strength)
        {
            int first = Offset(tile), stride = world.Width * resolution * channels;
            double sigma = Math.Max(.44 / resolution, .095 + .145 * strength);
            double peakX = ((Math.Floor(fx * resolution) + .5) / resolution - fx) * latitudeScale;
            double peakY = (Math.Floor(fy * resolution) + .5) / resolution - fy;
            double nearest = peakX * peakX + peakY * peakY;
            for (int y = 0; y < resolution; y++)
                for (int x = 0; x < resolution; x++)
                {
                    double dx = ((x + .5) / resolution - fx) * latitudeScale, dy = (y + .5) / resolution - fy;
                    double r = Math.Max(0, dx * dx + dy * dy - nearest) / (sigma * sigma);
                    double glow = .82 * Math.Exp(-1.08 * r) + .18 * Math.Exp(-.27 * r);
                    // The two-count floor marks this tile as occupied. It is subtracted before lighting.
                    byte emission = (byte)Math.Round(2 + 253 * strength * glow);
                    int index = first + y * stride + x * channels;
                    if (emission > pixels[index]) pixels[index] = emission;
                }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var target in targets) if (target)
            {
                target.SetFloat(CatalogId, 0);
                target.SetTexture(AtlasId, Texture2D.blackTexture);
            }
            targets.Clear();
            if (atlas)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(atlas); else UnityEngine.Object.DestroyImmediate(atlas);
            }
            atlas = null;
            pixels = null;
        }
    }
}
