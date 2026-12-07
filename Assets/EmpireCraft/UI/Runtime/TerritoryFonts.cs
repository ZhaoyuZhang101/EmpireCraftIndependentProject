using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // The font of the country names on the map, as the EmpireCraft mod's 铭牌字体 (TerritoryFontSettings,
    // BundledTerritoryFonts; user 2026-12-02 "把模组已有的字体切换模式也放进去"):
    //   · auto (default): the first traditional style found, in the mod's order 隶书 → 篆书 → 草书 → 行书 → 魏碑 → 楷书 → 宋明体,
    //     counting the fonts shipped with the game; nothing found means the game font;
    //   · game: the game's own calligraphy (方正北魏楷书), the same on every computer;
    //   · any other value: one named font (installed or shipped); missing means the game font.
    // 华夏国号用篆书 (on by default): names of Huaxia realms outside modern regimes use the shipped small seal
    // (全字库说文解字, coded in traditional characters, so names are converted first and absent characters take a
    // homophone), whatever the choice above. A fallback font (default 隶书) covers characters the chosen font lacks.
    public static class TerritoryFonts
    {
        public const string Auto = "auto", Game = "game", FallbackClerical = "clerical";
        const string ChoiceKey = "EmpireCraft.TerritoryFont", SealKey = "EmpireCraft.TerritoryFont.SealHuaxia",
            FallbackKey = "EmpireCraft.TerritoryFont.Fallback";
        const string ResourceDir = "EmpireCraft/Fonts/Territory/";

        public sealed class Shipped
        {
            public readonly string Id, Name, StyleKey, Resource;
            public Shipped(string id, string name, string styleKey, string resource) { Id = id; Name = name; StyleKey = styleKey; Resource = resource; }
        }

        // Fonts shipped with the game. 北魏楷书 is the game font itself.
        public static readonly Shipped ShuoWen = new Shipped("QuanZiKu_ShuoWen", "全字库说文解字", "seal_small", ResourceDir + "ShuoWen");
        public static readonly Shipped Jingfeng = new Shipped("Jingfeng_ZSKSS", "敬峰中山王篆", "seal_large", ResourceDir + "JFZSKSealScript");
        public static readonly Shipped ZhiMangXing = new Shipped("ZhiMangXing", "钟齐志莽行", "running", ResourceDir + "ZhiMangXing");
        public static readonly Shipped Beiwei = new Shipped("FZbeiwei", "方正北魏楷书", "weibei", null);
        public static readonly Shipped[] AllShipped = { ShuoWen, Jingfeng, ZhiMangXing, Beiwei };

        // Traditional styles: (key, rank, name keywords), as the mod reads font names.
        static readonly (string key, int rank, string[] words)[] Styles =
        {
            ("clerical", 0, new[] { "隶", "隸", "LiSu", "Liti", "LiShu" }),
            ("seal_large", 1, new[] { "大篆", "金文", "钟鼎", "鐘鼎", "甲骨", "Bronze", "Oracle", "DaZhuan" }),
            ("seal_small", 1, new[] { "小篆", "说文", "說文", "Shuowen", "XiaoZhuan", "Small Seal" }),
            ("seal", 1, new[] { "篆", "Zhuan", "Seal" }),
            ("cursive", 2, new[] { "草", "Cao" }),
            ("running", 3, new[] { "行楷", "行书", "行書", "Xingkai", "XingShu", "舒体", "ShuTi" }),
            ("weibei", 4, new[] { "魏", "WeiBei", "Xinwei" }),
            ("regular", 5, new[] { "楷", "KaiTi", "Kaiti", "Kai-SB", "FZKai", "STKai" }),
            ("song", 6, new[] { "宋", "SongTi", "Songti", "SimSun", "STSong", "仿宋", "FangSong", "明朝", "明體", "MingLiU", "Mincho" }),
        };

        public static string StyleName(string key) => key switch
        {
            "clerical" => "隶书", "seal_large" => "大篆", "seal_small" => "小篆", "seal" => "篆书", "cursive" => "草书",
            "running" => "行书", "weibei" => "魏碑", "regular" => "楷书", "song" => "宋明体", _ => "其他"
        };

        // Common Windows font files by family name, for when the family cannot be opened by name.
        static readonly Dictionary<string, string> KnownFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "LiSu", "SIMLI.TTF" }, { "隶书", "SIMLI.TTF" }, { "STLiti", "STLITI.TTF" }, { "华文隶书", "STLITI.TTF" },
            { "STXingkai", "STXINGKA.TTF" }, { "华文行楷", "STXINGKA.TTF" }, { "KaiTi", "simkai.ttf" }, { "楷体", "simkai.ttf" },
            { "STKaiti", "STKAITI.TTF" }, { "华文楷体", "STKAITI.TTF" }, { "STZhongsong", "STZHONGS.TTF" }, { "华文中宋", "STZHONGS.TTF" },
            { "STSong", "STSONG.TTF" }, { "华文宋体", "STSONG.TTF" }, { "STFangsong", "STFANGSO.TTF" }, { "华文仿宋", "STFANGSO.TTF" },
            { "FangSong", "simfang.ttf" }, { "仿宋", "simfang.ttf" }, { "SimSun", "simsun.ttc" }, { "宋体", "simsun.ttc" },
            { "STCaiyun", "STCAIYUN.TTF" }, { "STHupo", "STHUPO.TTF" }, { "FZShuTi", "FZSTK.TTF" }, { "方正舒体", "FZSTK.TTF" },
            { "FZYaoTi", "FZYTK.TTF" }, { "方正姚体", "FZYTK.TTF" },
        };

        public static event Action Changed;
        static string choice, fallback;
        static int seal = -1;
        static string[] installed;

        public static string Choice
        {
            get => choice ??= PlayerPrefs.GetString(ChoiceKey, Auto);
            set { choice = string.IsNullOrWhiteSpace(value) ? Auto : value.Trim(); PlayerPrefs.SetString(ChoiceKey, choice); Reset(); }
        }

        public static bool SealHuaxia
        {
            get { if (seal < 0) seal = PlayerPrefs.GetInt(SealKey, 1); return seal != 0; }
            set { seal = value ? 1 : 0; PlayerPrefs.SetInt(SealKey, seal); Reset(); }
        }

        public static string Fallback
        {
            get => fallback ??= PlayerPrefs.GetString(FallbackKey, FallbackClerical);
            set { fallback = string.IsNullOrWhiteSpace(value) ? FallbackClerical : value.Trim(); PlayerPrefs.SetString(FallbackKey, fallback); Reset(); }
        }

        public static Shipped FindShipped(string id) => AllShipped.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        // Chinese names for the common Windows calligraphy fonts, which list under their English family names.
        static readonly Dictionary<string, string> ChineseNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "LiSu", "隶书" }, { "STLiti", "华文隶书" }, { "KaiTi", "楷体" }, { "STKaiti", "华文楷体" }, { "STXingkai", "华文行楷" },
            { "FZShuTi", "方正舒体" }, { "FZYaoTi", "方正姚体" }, { "STXinwei", "华文新魏" }, { "STSong", "华文宋体" }, { "SimSun", "宋体" },
            { "NSimSun", "新宋体" }, { "FangSong", "仿宋" }, { "STFangsong", "华文仿宋" }, { "STZhongsong", "华文中宋" }, { "SimHei", "黑体" },
            { "STCaiyun", "华文彩云" }, { "STHupo", "华文琥珀" }, { "Microsoft YaHei", "微软雅黑" }, { "DengXian", "等线" },
        };

        public static string DisplayName(string id) => FindShipped(id)?.Name ?? (id != null && ChineseNames.TryGetValue(id, out var zh) ? zh : id);

        public static string[] Installed()
        {
            if (installed != null) return installed;
            try
            {
                installed = Font.GetOSInstalledFontNames().Concat(AllShipped.Select(s => s.Id))
                    .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n, StringComparer.Ordinal).ToArray();
            }
            catch (Exception e) { Debug.LogWarning("[EmpireCraft] installed fonts: " + e.Message); installed = AllShipped.Select(s => s.Id).ToArray(); }
            return installed;
        }

        public static void Rescan() { installed = null; osFiles = null; Reset(); }

        public static (string key, int rank)? StyleOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var shipped = FindShipped(name);
            if (shipped != null) return (shipped.StyleKey, shipped == Beiwei ? 4 : shipped == ZhiMangXing ? 3 : 1);
            foreach (var (key, rank, words) in Styles)
                if (words.Any(w => name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) return (key, rank);
            return null;
        }

        // Installed and shipped traditional fonts, best first (the default 隶书 LiSu first among its kind).
        public static List<(string name, string style)> Traditional() => Installed()
            .Select(n => (n, s: StyleOf(n))).Where(x => x.s.HasValue)
            .OrderBy(x => x.s.Value.rank).ThenByDescending(x => x.n is "LiSu" or "隶书").ThenBy(x => x.n, StringComparer.Ordinal)
            .Select(x => (x.n, x.s.Value.key)).ToList();

        public static List<string> Others() => Installed().Where(n => !StyleOf(n).HasValue).ToList();

        // The font names are drawn in: null means the game font.
        public static string Resolved()
        {
            string c = Choice;
            if (c == Game) return null;
            if (c == Auto) return Traditional().Select(x => x.name).FirstOrDefault(n => Load(n) != null);
            return Load(c) != null ? c : null;
        }

        // ---------- loading ----------
        static readonly Dictionary<string, FontAsset> assets = new Dictionary<string, FontAsset>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static Dictionary<string, string> osFiles;
        static FontDefinition? mainDef, sealDef;
        static bool mainBuilt, sealBuilt;

        static void Reset()
        {
            mainBuilt = sealBuilt = false; mainDef = sealDef = null;
            Changed?.Invoke();
        }

        static FontAsset MakeAsset(Font font, string label)
        {
            if (!font) return null;
            var asset = FontAsset.CreateFontAsset(font, 48, 4, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
            if (!asset || asset.faceInfo.pointSize <= 0) return null;
            asset.name = "EmpireCraft territory font: " + label;
            asset.hideFlags = HideFlags.HideAndDontSave;
            return asset;
        }

        static string OsFile(string file)
        {
            if (osFiles == null)
            {
                osFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try { foreach (var p in Font.GetPathsToOSFonts()) { string f = Path.GetFileName(p); if (!string.IsNullOrEmpty(f) && !osFiles.ContainsKey(f)) osFiles[f] = p; } }
                catch (Exception e) { Debug.LogWarning("[EmpireCraft] font paths: " + e.Message); }
            }
            return osFiles.TryGetValue(file, out var path) ? path : null;
        }

        // A FontAsset for a shipped or installed font, or null. Installed fonts open by family name; failing that,
        // from a known file; failing that, through a dynamic OS font.
        public static FontAsset Load(string name)
        {
            if (string.IsNullOrEmpty(name) || failed.Contains(name)) return null;
            if (assets.TryGetValue(name, out var cached) && cached) return cached;
            FontAsset asset = null;
            try
            {
                var shipped = FindShipped(name);
                if (shipped == Beiwei) asset = BeiweiFont.Asset;
                else if (shipped != null) asset = MakeAsset(Resources.Load<Font>(shipped.Resource), shipped.Id);
                else
                {
                    if (KnownFiles.TryGetValue(name, out var file) && OsFile(file) is string path)
                    {
                        var f = new Font(path) { hideFlags = HideFlags.HideAndDontSave };
                        asset = MakeAsset(f, name);
                    }
                    if (!asset)
                    {
                        foreach (var style in new[] { "Regular", "Normal", "常规", "標準", "Book" })
                        {
                            try { asset = FontAsset.CreateFontAsset(name, style, 48); } catch { asset = null; }
                            if (asset)
                            {
                                asset.isMultiAtlasTexturesEnabled = true;
                                asset.hideFlags = HideFlags.HideAndDontSave;
                                break;
                            }
                        }
                    }
                    if (!asset) asset = MakeAsset(Font.CreateDynamicFontFromOSFont(name, 48), name);
                }
            }
            catch (Exception e) { Debug.LogWarning("[EmpireCraft] territory font " + name + ": " + e.Message); asset = null; }
            if (!asset) { failed.Add(name); return null; }
            assets[name] = asset;
            return asset;
        }

        static FontAsset FallbackAsset()
        {
            string f = Fallback;
            if (f == Game) return BeiweiFont.Asset;
            if (f != FallbackClerical) return Load(f) ?? BeiweiFont.Asset;
            return Traditional().Where(x => x.style == "clerical").Select(x => Load(x.name)).FirstOrDefault(a => a) ?? BeiweiFont.Asset;
        }

        static FontDefinition? Chain(FontAsset primary)
        {
            if (!primary) return BeiweiFont.Definition;
            var chain = new List<FontAsset>();
            var fb = FallbackAsset();
            if (fb && fb != primary) chain.Add(fb);
            var game = BeiweiFont.Asset;
            if (game && game != primary && !chain.Contains(game)) chain.Add(game);
            if (game && game.fallbackFontAssetTable != null)
                foreach (var g in game.fallbackFontAssetTable) if (g && g != primary && !chain.Contains(g)) chain.Add(g);
            if (primary != BeiweiFont.Asset) primary.fallbackFontAssetTable = chain;
            return FontDefinition.FromSDFFont(primary);
        }

        // The font for ordinary country names.
        public static FontDefinition? Main
        {
            get
            {
                if (mainBuilt) return mainDef;
                mainBuilt = true;
                string name = Resolved();
                mainDef = name == null ? BeiweiFont.Definition : Chain(Load(name));
                return mainDef;
            }
        }

        // The small seal for Huaxia names (null when off or missing).
        public static FontDefinition? Seal
        {
            get
            {
                if (sealBuilt) return sealDef;
                sealBuilt = true;
                var asset = SealHuaxia ? Load(ShuoWen.Id) : null;
                sealDef = asset ? Chain(asset) : (FontDefinition?)null;
                return sealDef;
            }
        }

        // A one-off definition for previews in the font window.
        public static FontDefinition? Preview(string name)
        {
            var asset = FindShipped(name) == Beiwei ? BeiweiFont.Asset : Load(name);
            return asset ? FontDefinition.FromSDFFont(asset) : (FontDefinition?)null;
        }

        // ---------- seal text ----------
        static Dictionary<char, char> toTraditional, homophones;

        static Dictionary<char, char> ReadTable(string resource, bool firstValue)
        {
            var map = new Dictionary<char, char>();
            var text = Resources.Load<UnityEngine.TextAsset>(ResourceDir + resource);
            if (!text) return map;
            foreach (var raw in text.text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var parts = line.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || parts[0].Length != 1 || parts[1].Length < 1) continue;
                if (!map.ContainsKey(parts[0][0])) map[parts[0][0]] = parts[1][0];
            }
            return map;
        }

        // A name as the seal font can draw it: traditional characters, and a same-sounding character for one it lacks.
        public static string SealText(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            toTraditional ??= ReadTable("OpenCC-STCharacters", true);
            homophones ??= ReadTable("ShuoWen-Homophones", true);
            var asset = Load(ShuoWen.Id);
            var sb = new StringBuilder(name.Length);
            foreach (char c0 in name)
            {
                char c = toTraditional.TryGetValue(c0, out var t) ? t : c0;
                if (asset && !asset.HasCharacter(c, false, true))
                {
                    if (asset.HasCharacter(c0, false, true)) c = c0;
                    else if (homophones.TryGetValue(c0, out var h) || homophones.TryGetValue(c, out h)) c = h;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
