using UnityEditor;
using UnityEngine;

namespace EmpireCraft.EditorTools
{
    // Pixel-art UI textures (icons, nine-slice frames) under Assets/EmpireCraft/UI:
    // point filtering, no compression, no mipmaps, original size.
    public sealed class EmpireUiTextureImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').StartsWith("Assets/EmpireCraft/UI/")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.sRGBTexture = true;
            // 外壳图标要按像素算出灰掉的版本；人像是平滑画稿，用双线性
            string path = assetPath.Replace('\\', '/');
            if (path.Contains("/Shell/Icons/")) importer.isReadable = true;
            if (path.Contains("/Shell/People/")) { importer.filterMode = FilterMode.Bilinear; importer.mipmapEnabled = true; }
        }
    }
}
