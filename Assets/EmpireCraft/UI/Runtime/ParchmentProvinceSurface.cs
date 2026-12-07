using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    // The atlas' existing indexed wash accepts geographic districts as well as city districts.
    // Dense render slots keep retired, durable province identifiers out of GPU allocation sizes.
    internal sealed class ParchmentProvinceSurface : IDisposable
    {
        readonly WorldData world;
        readonly NaturalProvinceMap provinces;
        readonly Dictionary<int, int> slots = new Dictionary<int, int>();
        readonly List<int> ids = new List<int> { 0 };
        readonly List<int> paletteIndex = new List<int> { -1 };
        readonly HashSet<int> dirtyChunks = new HashSet<int>();
        readonly Stack<int> freeSlots = new Stack<int>();
        readonly HashSet<int> recolored = new HashSet<int>();
        readonly Texture2D districts;
        Texture2D colors, patch;
        long observedRevision;
        bool rebuild;
        int publishedColors;

        internal Texture2D Districts => districts;
        internal Texture2D Colors => colors;
        internal int ColorCount => ids.Count;
        internal bool Matches(WorldData source) => world == source && provinces == source.NaturalProvinces;

        internal ParchmentProvinceSurface(WorldData source)
        {
            world = source;
            provinces = source.NaturalProvinces;
            districts = NewTexture(world.Width, world.Height, TextureFormat.RGBA32, "Atlas natural provinces");
            rebuild = true;
        }

        static Texture2D NewTexture(int width, int height, TextureFormat format, string name) =>
            new Texture2D(width, height, format, false, true)
            { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0 };

        internal void RecordEdit()
        {
            if (observedRevision == provinces.Revision || rebuild) return;
            if (observedRevision + 1 != provinces.Revision) rebuild = true;
            else
            {
                var changed = provinces.LastChangedTiles;
                var existing = districts.GetPixelData<Color32>(0);
                for (int i = 0; i < changed.Count; i++)
                {
                    int tile = changed[i];
                    var rgba = existing[tile];
                    int oldSlot = rgba.r | rgba.g << 8 | rgba.b << 16 | rgba.a << 24;
                    if (oldSlot > 0)
                    {
                        int oldId = ids[oldSlot];
                        if (oldId > 0 && provinces.TilesOf(oldId).Count == 0 && slots.Remove(oldId))
                        {
                            ids[oldSlot] = 0;
                            if (oldSlot < paletteIndex.Count) paletteIndex[oldSlot] = -1;
                            freeSlots.Push(oldSlot);
                        }
                    }
                    dirtyChunks.Add(tile / world.Width / WorldData.ChunkSide * world.ChunkWidth
                        + tile % world.Width / WorldData.ChunkSide);
                }
            }
            observedRevision = provinces.Revision;
        }

        internal bool Publish()
        {
            RecordEdit();
            if (!rebuild && dirtyChunks.Count == 0) return false;
            if (rebuild)
            {
                slots.Clear(); ids.Clear(); ids.Add(0); paletteIndex.Clear(); paletteIndex.Add(-1); freeSlots.Clear(); recolored.Clear(); publishedColors = 0;
                var pixels = districts.GetPixelData<Color32>(0);
                for (int i = 0; i < world.Count; i++) pixels[i] = Pixel(i);
                districts.Apply(false, false);
                observedRevision = provinces.Revision;
                rebuild = false;
            }
            else
            {
                const int side = WorldData.ChunkSide;
                bool copy = (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0;
                if (copy && !patch) patch = NewTexture(side, side, TextureFormat.RGBA32, "Atlas province edit");
                foreach (int chunk in dirtyChunks)
                {
                    int left = chunk % world.ChunkWidth * side, bottom = chunk / world.ChunkWidth * side;
                    int width = Math.Min(side, world.Width - left), height = Math.Min(side, world.Height - bottom);
                    var pixels = districts.GetPixelData<Color32>(0);
                    var block = copy ? patch.GetPixelData<Color32>(0) : default;
                    for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int tile = (bottom + y) * world.Width + left + x;
                        var ink = Pixel(tile);
                        pixels[tile] = ink;
                        if (copy) block[y * side + x] = ink;
                    }
                    if (copy)
                    {
                        patch.Apply(false, false);
                        Graphics.CopyTexture(patch, 0, 0, 0, 0, width, height, districts, 0, 0, left, bottom);
                    }
                }
                if (!copy) districts.Apply(false, false);
            }
            dirtyChunks.Clear();
            UpdatePalette();
            return true;
        }

        internal int Ink(int province) => slots.TryGetValue(province, out int slot) ? slot : 0;

        Color32 Pixel(int tile)
        {
            int id = provinces.ProvinceAt(tile);
            if (id <= 0) return default;
            if (!slots.TryGetValue(id, out int slot))
            {
                if (freeSlots.Count > 0)
                {
                    slot = freeSlots.Pop();
                    ids[slot] = id;
                    if (slot < paletteIndex.Count) paletteIndex[slot] = -1;
                    recolored.Add(slot);
                }
                else
                {
                    slot = ids.Count;
                    ids.Add(id);
                    paletteIndex.Add(-1);
                }
                slots.Add(id, slot);
            }
            return new Color32((byte)slot, (byte)(slot >> 8), (byte)(slot >> 16), (byte)(slot >> 24));
        }

        // 14 harmonious hand-tinted cartographic atlas hues (warm parchment tones) with high neighbor contrast.
        static readonly (float H, float S, float V)[] AtlasPalette =
        {
            (0.04f, 0.28f, 0.87f), // Terracotta rose
            (0.11f, 0.30f, 0.90f), // Warm ochre
            (0.16f, 0.24f, 0.88f), // Antique gold
            (0.24f, 0.25f, 0.83f), // Olive sage
            (0.35f, 0.27f, 0.81f), // Meadow celadon
            (0.45f, 0.26f, 0.82f), // Jade teal
            (0.54f, 0.27f, 0.85f), // Slate cerulean
            (0.61f, 0.24f, 0.86f), // Periwinkle blue
            (0.71f, 0.20f, 0.86f), // Lavender mist
            (0.95f, 0.23f, 0.88f), // Dusty coral
            (0.08f, 0.23f, 0.82f), // Umber sand
            (0.29f, 0.22f, 0.87f), // Spring lichen
            (0.49f, 0.22f, 0.88f), // River mist
            (0.14f, 0.19f, 0.84f), // Parchment buff
        };

        void UpdatePalette()
        {
            const int width = 256;
            int rows = (ids.Count + width - 1) / width;
            if (!colors || colors.height < rows)
            {
                if (colors) Object.Destroy(colors);
                colors = NewTexture(width, Mathf.NextPowerOfTwo(rows), TextureFormat.RGBAFloat, "Atlas natural province inks");
                publishedColors = 0;
            }
            if (publishedColors == ids.Count && recolored.Count == 0) return;
            while (paletteIndex.Count < ids.Count) paletteIndex.Add(-1);
            var pixels = colors.GetPixelData<Color>(0);
            pixels[0] = default;
            for (int i = Math.Max(1, publishedColors); i < ids.Count; i++) Paint(i);
            foreach (int i in recolored) Paint(i);
            colors.Apply(false, false);
            publishedColors = ids.Count;
            recolored.Clear();

            void Paint(int i)
            {
                int pid = ids[i];
                if (pid <= 0) { paletteIndex[i] = -1; pixels[i] = default; return; }
                uint used = 0u;
                var tiles = provinces.TilesOf(pid);
                for (int k = 0; k < tiles.Count; k++)
                {
                    int t = tiles[k];
                    for (int d = 0; d < 4; d++)
                    {
                        int nb = world.Neighbor(t, d);
                        if (nb < 0) continue;
                        int np = provinces.ProvinceAt(nb);
                        if (np <= 0 || np == pid) continue;
                        if (slots.TryGetValue(np, out int ns) && ns < paletteIndex.Count)
                        {
                            int pi = paletteIndex[ns];
                            if (pi >= 0 && pi < AtlasPalette.Length) used |= 1u << pi;
                        }
                    }
                }
                uint hash = FMath.Hash((uint)pid ^ 0x517cc1b7u);
                int start = (int)(hash % (uint)AtlasPalette.Length);
                int chosen = start;
                for (int step = 0; step < AtlasPalette.Length; step++)
                {
                    int cand = (start + step) % AtlasPalette.Length;
                    if ((used & (1u << cand)) == 0u) { chosen = cand; break; }
                }
                paletteIndex[i] = chosen;
                var p = AtlasPalette[chosen];
                float hJit = (((hash >> 8) & 31u) / 31f - .5f) * .022f;
                float sJit = (((hash >> 13) & 31u) / 31f - .5f) * .04f;
                float vJit = (((hash >> 18) & 31u) / 31f - .5f) * .04f;
                Color tint = Color.HSVToRGB((p.H + hJit + 1f) % 1f, Mathf.Clamp01(p.S + sJit), Mathf.Clamp01(p.V + vJit));
                tint.a = i;
                pixels[i] = tint;
            }
        }

        public void Dispose()
        {
            if (districts) Object.Destroy(districts);
            if (colors) Object.Destroy(colors);
            if (patch) Object.Destroy(patch);
        }
    }
}
