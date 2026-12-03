using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // Upload a complete, premultiplied city map without exposing incomplete strips.
    // The material keeps its previous texture until every row and mip is on the GPU.
    internal sealed class CityMapTextureUpload : IDisposable
    {
        const int BytesPerStrip = 1024 * 1024;
        readonly int size, rows;
        Texture2D strip;
        RenderTexture target;
        int nextRow;

        internal static bool Supported =>
            (SystemInfo.copyTextureSupport & CopyTextureSupport.TextureToRT) != 0 &&
            SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32);

        internal CityMapTextureUpload(int size, string name)
        {
            this.size = size;
            rows = Math.Min(size, BytesPerStrip / (size * 4));
            // The 2K and 4K city textures divide into whole, equally sized strips.
            if (rows == 0 || size % rows != 0) throw new ArgumentOutOfRangeException(nameof(size));
            try
            {
                strip = new Texture2D(size, rows, TextureFormat.RGBA32, false, false, true)
                    { name = "City map upload strip", hideFlags = HideFlags.DontSave };
                var descriptor = new RenderTextureDescriptor(size, size, strip.graphicsFormat, 0)
                    { useMipMap = true, mipCount = -1, autoGenerateMips = false, msaaSamples = 1 };
                target = new RenderTexture(descriptor) { name = name, wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            }
            catch { Dispose(); throw; }
        }

        internal bool Advance(byte[] rgba)
        {
            if (!target.IsCreated())
            {
                if (!target.Create()) throw new InvalidOperationException("Could not allocate the city map");
                nextRow = 0;
            }
            strip.SetPixelData(rgba, 0, nextRow * size * 4);
            strip.Apply(false, false);
            Graphics.CopyTexture(strip, 0, 0, 0, 0, size, rows, target, 0, 0, 0, nextRow);
            nextRow += rows;
            if (nextRow < size) return false;
            target.GenerateMips();
            return true;
        }

        internal RenderTexture Take()
        {
            if (nextRow != size) throw new InvalidOperationException("Incomplete city map");
            var texture = target;
            target = null;
            return texture;
        }

        public void Dispose()
        {
            if (target) UnityEngine.Object.Destroy(target);
            if (strip) UnityEngine.Object.Destroy(strip);
            target = null;
            strip = null;
        }
    }
}
