using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // 外壳窗口的字：缝合像素 12px，同模组。外壳里 13 到 21 的字号都有，窗口还会整体缩放，
    // 硬边的 12px 点阵放到这些字号笔画粗细不一，所以这里用 SDF 图集，字形还是像素字，笔画一样粗
    public static class ShellFont
    {
        const string Path = "EmpireCraft/Fonts/FusionPixel12";
        const int Probe = 48;
        static bool tried;
        static Font source;
        static FontDefinition? definition;
        static readonly Dictionary<char, float> advances = new Dictionary<char, float>();

        static void Load()
        {
            if (tried) return;
            tried = true;
            try
            {
                source = Resources.Load<Font>(Path);
                if (!source) { Debug.LogWarning("EmpireCraft shell font missing: " + Path); return; }
                var asset = FontAsset.CreateFontAsset(source, 48, 5, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                if (!asset) return;
                asset.name = "Fusion Pixel 12 (shell)";
                asset.hideFlags = HideFlags.HideAndDontSave;
                asset.fallbackFontAssetTable = HudTypography.Fallbacks;
                definition = FontDefinition.FromSDFFont(asset);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        public static FontDefinition? Definition { get { Load(); return definition; } }

        public static void Apply(VisualElement e)
        {
            var d = Definition;
            if (d.HasValue) e.style.unityFontDefinition = new StyleFontDefinition(d.Value);
        }

        // 一个字的宽(字号为 1)
        static float Advance(char c)
        {
            if (advances.TryGetValue(c, out float known)) return known;
            Load();
            float wide = c >= 0x2E80 ? 1f : char.IsWhiteSpace(c) ? .5f : .5f;
            if (source && c < 0x2E80)
            {
                source.RequestCharactersInTexture(c.ToString(), Probe);
                if (source.GetCharacterInfo(c, out CharacterInfo info, Probe) && info.advance > 0) wide = info.advance / (float)Probe;
            }
            return advances[c] = wide;
        }

        public static float Measure(string text, float size)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float width = 0f, widest = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<') { int end = TagEnd(text, i); if (end > 0) { i = end; continue; } }
                if (c == '\n') { widest = Mathf.Max(widest, width); width = 0f; }
                else if (c != '\r') width += Advance(c);
            }
            return Mathf.Max(widest, width) * size;
        }

        public const float LineHeight = 1.3f;

        // 折行以后的行数：中文逐字断，西文按词断
        public static int Lines(string text, float size, float width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int lines = 1; float at = 0f, word = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<') { int end = TagEnd(text, i); if (end > 0) { i = end; continue; } }
                if (c == '\r') continue;
                if (c == '\n') { lines++; at = word = 0f; continue; }
                float wide = Advance(c) * size;
                bool breaks = c >= 0x2E80 || char.IsWhiteSpace(c);
                if (at + wide > width && !char.IsWhiteSpace(c)) { lines++; at = breaks || word >= width ? 0f : word; }
                at += wide;
                word = breaks ? 0f : word + wide;
            }
            return lines;
        }

        static int TagEnd(string text, int at)
        {
            int end = text.IndexOf('>', at + 1);
            if (end < 0 || end - at > 40) return -1;
            string body = text.Substring(at + 1, end - at - 1).TrimStart('/');
            return body.StartsWith("color", StringComparison.OrdinalIgnoreCase) || body.StartsWith("size", StringComparison.OrdinalIgnoreCase) || body == "b" || body == "i" ? end : -1;
        }
    }
}
