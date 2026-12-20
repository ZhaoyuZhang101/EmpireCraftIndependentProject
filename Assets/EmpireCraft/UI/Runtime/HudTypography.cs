using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    public sealed class HudFontOption
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Note;
        public readonly bool IsPixel;
        public readonly bool QuickPreset;
        internal readonly string[] FileCandidates;

        public HudFontOption(string id, string name, string note, bool isPixel, bool quickPreset, params string[] fileCandidates)
        {
            Id = id;
            Name = name;
            Note = note;
            IsPixel = isPixel;
            QuickPreset = quickPreset;
            FileCandidates = fileCandidates ?? Array.Empty<string>();
        }

        public string DisplayLabel => string.IsNullOrEmpty(Note) ? Name : Name + " · " + Note;
    }

    /// <summary>
    /// Builds real Unity 6 TextCore FontAssets from installed OS .ttf/.ttc/.otf files (plus the built-in
    /// FusionPixel12 raster font) with universal CJK + symbol fallback FontAssets chained automatically.
    /// </summary>
    public static class HudTypography
    {
        public const string DefaultFontId = "yahei";
        public const int MinFontSize = 11;
        public const int DefaultFontSize = 13;
        public const int MaxFontSize = 17;

        static readonly string[] UniversalFallbackFiles =
        {
            "msyh.ttc", "msyh.ttf", "PingFang.ttc", "NotoSansSC-VF.ttf", "NotoSansCJK-Regular.ttc",
            "simsun.ttc", "simsunb.ttf", "seguisym.ttf", "arial.ttf"
        };

        static readonly HudFontOption[] CuratedPresets =
        {
            new HudFontOption("yahei", "微软雅黑", "清晰默认黑体", false, true,
                "msyh.ttc", "msyh.ttf", "PingFang.ttc", "NotoSansSC-VF.ttf", "simhei.ttf"),
            new HudFontOption("noto_serif", "思源宋体", "古典雅致衬线", false, true,
                "NotoSerifSC-VF.ttf", "NotoSerifCJKsc-Regular.otf", "SourceHanSerifSC-Regular.otf", "STZHONGS.TTF", "simsun.ttc", "Songti.ttc"),
            new HudFontOption("noto_sans", "思源黑体", "现代均衡黑体", false, true,
                "NotoSansSC-VF.ttf", "NotoSansCJKsc-Regular.otf", "SourceHanSansSC-Regular.otf", "PingFang.ttc", "msyh.ttc"),
            new HudFontOption("kaiti", "楷体", "史书手卷书风", false, true,
                "simkai.ttf", "STKAITI.TTF", "Kaiti.ttc", "kaiu.ttf"),
            new HudFontOption("zhongsong", "华文中宋", "雕版古籍宋体", false, true,
                "STZHONGS.TTF", "STSONG.TTF", "simsun.ttc", "Songti.ttc"),
            new HudFontOption("fangsong", "仿宋", "奏折典籍公文", false, true,
                "simfang.ttf", "STFANGSO.TTF", "Fangsong.ttc"),
            new HudFontOption("dengxian", "等线", "清朗纤细现代", false, true,
                "Deng.ttf", "msyhl.ttc", "NotoSansSC-VF.ttf", "msyh.ttc"),
            new HudFontOption("lisu", "隶书", "汉碑古朴隶意", false, true,
                "SIMLI.TTF", "STLITI.TTF", "Baoli.ttc"),
            new HudFontOption("xingkai", "华文行楷", "行书题匾笔意", false, false,
                "STXINGKA.TTF", "FZSTK.TTF", "simkai.ttf"),
            new HudFontOption("simhei", "经典黑体", "端庄稳重黑体", false, false,
                "simhei.ttf", "STXIHEI.TTF", "msyh.ttc"),
            new HudFontOption("pixel", "像素体", "漆器像素原版 (Fusion Pixel)", true, true),
        };

        static Dictionary<string, string> osFontPathsByFile;
        static List<HudFontOption> cachedOptions;
        static List<FontAsset> cachedFallbacks;
        static readonly Dictionary<string, FontAsset> runtimeAssets = new Dictionary<string, FontAsset>(StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<HudFontOption> Options
        {
            get
            {
                if (cachedOptions != null) return cachedOptions;
                cachedOptions = BuildOptions();
                return cachedOptions;
            }
        }

        public static int ClampSize(int px) => Mathf.Clamp(px, MinFontSize, MaxFontSize);

        public static string SizeTag(int px)
        {
            switch (ClampSize(px))
            {
                case 11: return "紧凑";
                case 12: return "略小";
                case 13: return "标准";
                case 14: return "舒适";
                case 15: return "偏大";
                case 16: return "大号";
                case 17: return "特大";
                default: return "标准";
            }
        }

        public static string FormatSize(int px)
        {
            px = ClampSize(px);
            int pct = Mathf.RoundToInt(px * 100f / DefaultFontSize);
            return $"{px} px · {SizeTag(px)} ({pct}%)";
        }

        public static HudFontOption FindOrDefault(string id)
        {
            var list = Options;
            if (!string.IsNullOrWhiteSpace(id))
            {
                for (int i = 0; i < list.Count; i++)
                    if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase))
                        return list[i];
            }
            return list[0];
        }

        public static int IndexOf(string id)
        {
            var list = Options;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return i;
            return 0;
        }

        static Dictionary<string, string> EnsureOsFontMap()
        {
            if (osFontPathsByFile != null) return osFontPathsByFile;
            osFontPathsByFile = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var paths = Font.GetPathsToOSFonts();
                if (paths != null)
                {
                    foreach (var p in paths)
                    {
                        if (string.IsNullOrWhiteSpace(p)) continue;
                        string ext = Path.GetExtension(p);
                        if (!ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase) &&
                            !ext.Equals(".ttc", StringComparison.OrdinalIgnoreCase) &&
                            !ext.Equals(".otf", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string file = Path.GetFileName(p);
                        if (!string.IsNullOrEmpty(file) && !osFontPathsByFile.ContainsKey(file))
                            osFontPathsByFile[file] = p;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("EmpireCraft OS font path scan failed: " + e.Message);
            }
            return osFontPathsByFile;
        }

        static FontAsset CreateAssetFromPath(string fullPath, string label)
        {
            if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath)) return null;
            try
            {
                var sourceFont = new Font(fullPath);
                sourceFont.hideFlags = HideFlags.HideAndDontSave;
                var asset = FontAsset.CreateFontAsset(sourceFont, 42, 4, GlyphRenderMode.SDFAA_HINTED, 2048, 2048, AtlasPopulationMode.Dynamic, true);
                if (asset && asset.faceInfo.pointSize > 0)
                {
                    asset.boldStyleWeight = 0.32f;
                    asset.boldStyleSpacing = 3.5f;
                    asset.name = "EmpireCraftFont_" + label;
                    asset.hideFlags = HideFlags.HideAndDontSave;
                    return asset;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("EmpireCraft FontAsset load failed (" + fullPath + "): " + e.Message);
            }
            return null;
        }

        // 外壳窗口的像素字缺的字也从这里补
        internal static List<FontAsset> Fallbacks => EnsureFallbacks();

        static List<FontAsset> EnsureFallbacks()
        {
            if (cachedFallbacks != null) return cachedFallbacks;
            cachedFallbacks = new List<FontAsset>(6);
            var map = EnsureOsFontMap();
            foreach (var file in UniversalFallbackFiles)
            {
                if (!map.TryGetValue(file, out string fullPath)) continue;
                string cacheKey = "__fb:" + file;
                if (!runtimeAssets.TryGetValue(cacheKey, out var fb) || !fb)
                {
                    fb = CreateAssetFromPath(fullPath, file);
                    if (fb) runtimeAssets[cacheKey] = fb;
                }
                if (fb && !cachedFallbacks.Contains(fb)) cachedFallbacks.Add(fb);
            }
            var pixel = PixelFont.Definition;
            if (pixel.HasValue && pixel.Value.fontAsset && !cachedFallbacks.Contains(pixel.Value.fontAsset))
                cachedFallbacks.Add(pixel.Value.fontAsset);
            return cachedFallbacks;
        }

        public static FontDefinition ResolveDefinition(string id, Font fallbackSystemFont)
        {
            var opt = FindOrDefault(id);
            if (opt.IsPixel && PixelFont.Definition.HasValue)
                return PixelFont.Definition.Value;

            if (!runtimeAssets.TryGetValue(opt.Id, out var primary) || !primary)
            {
                var map = EnsureOsFontMap();
                foreach (var candidate in opt.FileCandidates)
                {
                    if (map.TryGetValue(candidate, out string fullPath))
                    {
                        primary = CreateAssetFromPath(fullPath, opt.Id);
                        if (primary) break;
                    }
                }
                if (!primary)
                {
                    var fallbacks = EnsureFallbacks();
                    if (fallbacks.Count > 0) primary = fallbacks[0];
                }
                if (primary)
                {
                    var chain = new List<FontAsset>();
                    foreach (var fb in EnsureFallbacks())
                        if (fb && fb != primary) chain.Add(fb);
                    primary.fallbackFontAssetTable = chain;
                    runtimeAssets[opt.Id] = primary;
                }
            }

            if (primary) return FontDefinition.FromSDFFont(primary);
            if (PixelFont.Definition.HasValue) return PixelFont.Definition.Value;
            if (fallbackSystemFont) return FontDefinition.FromFont(fallbackSystemFont);
            return default;
        }

        static List<HudFontOption> BuildOptions()
        {
            var map = EnsureOsFontMap();
            var result = new List<HudFontOption>(CuratedPresets.Length + 8);
            var usedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var p in CuratedPresets)
            {
                if (p.IsPixel)
                {
                    result.Add(p);
                    continue;
                }
                bool available = false;
                foreach (var f in p.FileCandidates)
                {
                    usedFiles.Add(f);
                    if (map.ContainsKey(f)) available = true;
                }
                if (available || p.Id == DefaultFontId)
                    result.Add(p);
            }

            // Discover any additional installed CJK font files (e.g. LXGW WenKai, HarmonyOS Sans, Founder/Hanyi).
            foreach (var kv in map)
            {
                string file = kv.Key;
                if (usedFiles.Contains(file)) continue;
                string stem = Path.GetFileNameWithoutExtension(file);
                if (!LooksLikeExtraCjkFontFile(stem)) continue;
                usedFiles.Add(file);
                result.Add(new HudFontOption("file:" + file, stem, "系统字体文件", false, false, file));
            }

            return result;
        }

        static bool LooksLikeExtraCjkFontFile(string stem)
        {
            if (string.IsNullOrWhiteSpace(stem)) return false;
            string[] skipFragments = { "bd", "bi", "Bold", "Light", "Thin", "ExtB", "ExtG", "HK", "JP", "TC" };
            foreach (var s in skipFragments)
                if (stem.EndsWith(s, StringComparison.OrdinalIgnoreCase)) return false;

            string[] prefixes = { "LXGW", "HarmonyOS", "SourceHan", "NotoSans", "NotoSerif", "FZ", "HY", "SIMYOU", "STXINWEI", "STCAIYUN", "STHUPO" };
            foreach (var p in prefixes)
                if (stem.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
