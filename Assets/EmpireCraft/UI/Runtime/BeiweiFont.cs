using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // AncientWarfare 3.0's built-in FZbeiwei (北魏楷书) calligraphy font, loaded once from
    // Resources/EmpireCraft/Fonts/FZbeiwei.ttf as a dynamic SDF FontAsset so rotated & scaled
    // territory names stay razor-sharp from 11 px up to 64 px without requiring OS font install.
    public static class BeiweiFont
    {
        const string ResourcePath = "EmpireCraft/Fonts/FZbeiwei";
        static bool tried;
        static FontDefinition? definition;
        static FontAsset cachedAsset;

        public static FontAsset Asset
        {
            get
            {
                if (!tried) EnsureLoaded();
                return cachedAsset;
            }
        }

        public static FontDefinition? Definition
        {
            get
            {
                if (!tried) EnsureLoaded();
                return definition;
            }
        }

        static void EnsureLoaded()
        {
            tried = true;
            try
            {
                var font = Resources.Load<Font>(ResourcePath);
                if (!font)
                {
                    Debug.LogWarning("[AW3] FZbeiwei calligraphy font missing at Resources/" + ResourcePath);
                    definition = PixelFont.Definition;
                    return;
                }
                var asset = FontAsset.CreateFontAsset(
                    font,
                    samplingPointSize: 48,
                    atlasPadding: 4,
                    renderMode: GlyphRenderMode.SDFAA,
                    atlasWidth: 2048,
                    atlasHeight: 2048,
                    atlasPopulationMode: AtlasPopulationMode.Dynamic,
                    enableMultiAtlasSupport: true);
                if (!asset)
                {
                    definition = PixelFont.Definition;
                    return;
                }
                asset.name = "FZbeiwei (AW3 Calligraphy SDF)";

                // Chain a universal CJK fallback so rare characters never produce missing-glyph boxes.
                var fallbackDef = HudTypography.ResolveDefinition(HudTypography.DefaultFontId, null);
                if (fallbackDef.fontAsset && fallbackDef.fontAsset != asset)
                    asset.fallbackFontAssetTable = new List<FontAsset> { fallbackDef.fontAsset };

                cachedAsset = asset;
                definition = FontDefinition.FromSDFFont(asset);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                definition = PixelFont.Definition;
            }
        }
    }
}
