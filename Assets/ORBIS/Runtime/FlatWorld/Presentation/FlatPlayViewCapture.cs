#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    public static class FlatPlayViewCapture
    {
        internal static Color32[] Read(RenderTexture target)
        {
            var old = RenderTexture.active;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                texture.Apply(false, false);
                return texture.GetPixels32();
            }
            finally { RenderTexture.active = old; Object.DestroyImmediate(texture); }
        }

        // The game camera and UI Toolkit panel have different viewports. Composite the real camera inside its HUD opening.
        public static void SavePng(string path, Camera camera, RenderTexture ui)
        {
            var rect = camera.pixelRect;
            float scaleX = ui.width / (float)Screen.width, scaleY = ui.height / (float)Screen.height;
            var viewport = new RectInt(Mathf.RoundToInt(rect.x * scaleX), Mathf.RoundToInt(rect.y * scaleY),
                Mathf.RoundToInt(rect.width * scaleX), Mathf.RoundToInt(rect.height * scaleY));
            var previous = camera.targetTexture;
            var target = RenderTexture.GetTemporary(viewport.width, viewport.height, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(ui.width, ui.height, TextureFormat.RGBA32, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                var map = Read(target);
                var pixels = Read(ui);
                for (int y = 0; y < ui.height; y++)
                for (int x = 0; x < ui.width; x++)
                {
                    int k = x + y * ui.width;
                    var hud = pixels[k];
                    int mx = x - viewport.x, my = y - viewport.y;
                    var ground = (uint)mx < target.width && (uint)my < target.height ? map[mx + my * target.width] : new Color32(15, 20, 24, 255);
                    int alpha = 255 - hud.a;
                    pixels[k] = new Color32((byte)Math.Min(255, hud.r + ground.r * alpha / 255),
                        (byte)Math.Min(255, hud.g + ground.g * alpha / 255), (byte)Math.Min(255, hud.b + ground.b * alpha / 255), 255);
                }
                image.SetPixels32(pixels); image.Apply(false, false);
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally { camera.targetTexture = previous; RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(image); }
        }
    }
}
#endif
