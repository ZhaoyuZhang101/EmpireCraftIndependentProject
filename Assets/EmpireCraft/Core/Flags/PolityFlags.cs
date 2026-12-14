using System;
using System.Collections.Generic;
using EmpireCraft.Core.Flags;

namespace EmpireCraft.Core
{
// 万国史馆里的国旗、国徽：照模组 KingdomFlagSystem.SpecOf 的规则定这国挂哪一面(生成器本身见 Flags/，与模组同一套)。
//   · 文化 → 国旗规则里的文明(CivOf，与模组一字不差)；
//   · 近代政体挂"民族层 + 执政理念层"的近代旗；华夏(含游牧汉化政权)立宪以前一律汉字旗，立宪后挂三辰旗或龙旗；其余挂本文明古代旗；
//   · 郡县、行省、总督府这类直辖行政区挂中央的，诸侯、藩属有自己的君主，挂自己的；
//   · 换王朝整面重抽：史馆里一个条目就是一个王朝，王朝号取执政宗族，五德按同一国的先后王朝相生推位。
// 模组里原始政体、部落挂原版随机旗；独立游戏里没有原版旗图，这里给它们挂本文明的古代旗。
// 国徽是模组旗帜框里挂的那枚圆徽(同一面旗的画法重新排进圆里)。
// 亡了的国按记进史馆时的政体定：近代政体的照近代旗，理念取不到的按中间派。
public static class PolityFlags
{
    public sealed class Picture
    {
        public int Width, Height;
        public byte[] Rgba;    // 自上而下，已裁掉画布的透明留白
    }

    private static readonly Dictionary<string, Picture> Cache = new Dictionary<string, Picture>();

    // 由界面层填 FlagKit.bin 的路径(Core 不引用引擎，取不到 Application.streamingAssetsPath)
    public static string KitPath
    {
        get => FlagKit.FilePath;
        set { if (string.IsNullOrEmpty(FlagKit.FilePath)) FlagKit.FilePath = value; }
    }

    public static Picture FlagOf(EmpireWorld w, int polityId) => Draw(SpecOf(w, polityId), false);
    public static Picture BadgeOf(EmpireWorld w, int polityId) => Draw(SpecOf(w, polityId), true);

    // 旗帜沿革：每条记下当时那面旗的参数(FlagSpec.Key)，界面照它重画
    public static string KeyOf(EmpireWorld w, int polityId) => SpecOf(w, polityId)?.Key;
    public static Picture FlagOfKey(string key) => Draw(SpecFromKey(key), false);
    public static Picture BadgeOfKey(string key) => Draw(SpecFromKey(key), true);

    // Key 的格式：文明|阶段|国|王朝|国号|理念|五德|错开号(国号里万一有 | 也拆得回来：前四后三固定)
    public static FlagSpec SpecFromKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        string[] parts = key.Split('|');
        if (parts.Length < 8) return null;
        int n = parts.Length;
        if (!Enum.TryParse(parts[1], out FlagStage stage) || !long.TryParse(parts[2], out long realm) || !long.TryParse(parts[3], out long dynasty) ||
            !int.TryParse(parts[n - 2], out int virtue) || !int.TryParse(parts[n - 1], out int shift)) return null;
        return new FlagSpec
        {
            Civ = parts[0], Stage = stage, Realm = realm, Dynasty = dynasty, Name = string.Join("|", parts, 4, n - 7),
            Ideology = parts[n - 3], Virtue = virtue, Shift = shift,
        };
    }

    // 换旗的说明(照模组 flag_reason_*)：进入近代、过渡、复古，换执政理念，改朝，改国号
    public static string ChangeReason(string oldKey, string newKey)
    {
        FlagSpec a = SpecFromKey(oldKey), b = SpecFromKey(newKey);
        if (a == null || b == null) return "国旗变更";
        if (a.Stage != b.Stage)
            return b.Stage == FlagStage.Modern ? "改行近代国旗" : b.Stage == FlagStage.Transition ? "改挂三辰龙旗" : "复用古制旗";
        if (b.Stage == FlagStage.Modern && a.Ideology != b.Ideology) return "执政理念易帜";
        if (a.Civ != b.Civ) return "文化更易改旗";
        if (a.Dynasty != b.Dynasty || a.Virtue != b.Virtue) return "改朝易帜";
        if (a.Name != b.Name) return "改国号易帜";
        return "国旗变更";
    }

    private static readonly Dictionary<PartyIdeology, string> IdeologyNames = new Dictionary<PartyIdeology, string>
    {
        [PartyIdeology.Anarchism] = "自由意志", [PartyIdeology.SocialDemocracy] = "社会民主", [PartyIdeology.Libertarianism] = "自由意志",
        [PartyIdeology.SocialLiberalism] = "社会自由", [PartyIdeology.Capitalism] = "资本主义", [PartyIdeology.ConservativeLiberalism] = "保守自由",
        [PartyIdeology.Centrism] = "中间派", [PartyIdeology.Socialism] = "社会主义", [PartyIdeology.Communism] = "共产主义",
        [PartyIdeology.ReligiousDemocracy] = "宗教民主", [PartyIdeology.Authoritarianism] = "威权主义", [PartyIdeology.Conservatism] = "保守主义",
        [PartyIdeology.Fascism] = "军国主义",
    };

    private static string CivOf(string culture)
    {
        switch (culture)
        {
            case "Huaxia": case "China": case "Shanhai": case "Aosong": return "华夏";
            case "Youmu": case "Manzhou": case "Xizang": return "游牧";
            case "Roma": case "Emperor": return "罗马";
            case "Egypt": return "埃及";
            case "Japan": return "日本";
            case "Western": case "Frankish": case "Germanic": case "Viking": case "Slavonic": case "Kosher": case "Corporate": case "ElfFancy":
                return "西方";
            case "Arab": case "Persepolis": case "Swahili": return "伊斯兰";
            // 原生文明：阿兹特克、印度、班图、祖鲁借埃及，奥吉布瓦借游牧
            case "Aztec": case "India": case "Bantu": case "Zulu": return "埃及";
            case "Ojibwe": return "游牧";
        }
        switch (InstitutionSystem.GetCultureLine(culture ?? ""))
        {
            case "Huaxia": case "Aosong": return "华夏";
            case "Youmu": return "游牧";
            case "Japan": return "日本";
            case "Arabic": return "伊斯兰";
            case "Origins": return "埃及";
            default: return "西方";
        }
    }

    // 直辖行政区挂中央的旗，有自己君主的挂自己的
    private static Realm FlagRealm(Realm kingdom)
    {
        Realm core = kingdom?.GetEmpire()?.CoreKingdom;
        if (core == null || core == kingdom) return kingdom;
        return kingdom.IsAdministrativeKingdomType() || kingdom.GetKingdomType() == KingdomType.Colonial_governorate ? core : kingdom;
    }

    public static FlagSpec SpecOf(EmpireWorld w, int polityId)
    {
        PolityRecord p = w?.Chronicle?.Get(polityId);
        if (p == null) return null;
        Realm realm = p.Alive && p.RealmId >= 0 && p.RealmId < w.Realms.Count ? w.Realms[p.RealmId] : null;
        if (realm != null && !realm.Alive) realm = null;
        // A flag query for a bare or inactive world cannot call GetRegime:
        // lazy faction creation would consume the world's saved record IDs.
        // Use the chronicle, just as for an extinct polity.
        bool active = PortedSystems.Enabled && ReferenceEquals(w, EmpireWorld.Current);
        Realm flagRealm = active && realm != null ? FlagRealm(realm) ?? realm : null;

        string culture = flagRealm != null ? CultureService.GetRealmCulture(flagRealm) : null;
        if (string.IsNullOrEmpty(culture)) culture = p.CultureId;
        if (string.IsNullOrEmpty(culture)) culture = realm?.Culture?.Family;
        string civ = CivOf(culture);
        if (civ == null || !FlagForge.Supports(civ)) return null;
        // 游牧汉化政权(用户 2026-12-08 "游牧汉化政权也是")挂华夏的汉字旗
        if (civ == "游牧" && Sinicized(flagRealm, p)) civ = "华夏";

        // 同一国前面有几个王朝(五德相生推位；立国起点照模组取国号 %5)
        int realmId = flagRealm?.Id ?? p.RealmId;
        int earlier = 0;
        PolityRecord head = p;
        for (int guard = 0; guard < 64 && head.PredecessorPolityId >= 0; guard++)
        {
            PolityRecord prev = w.Chronicle.Get(head.PredecessorPolityId);
            if (prev == null || prev.RealmId != head.RealmId) break;
            earlier++;
            head = prev;
        }
        long seed = Math.Max(0, realmId);
        var spec = new FlagSpec
        {
            Civ = civ,
            Realm = seed,
            Dynasty = p.RulingClanId >= 0 ? p.RulingClanId : 1000000L + head.PolityId,
            // 国号只有华夏旗用得上(取一个篆字)，别的文化不放进来：改国号不算换旗
            Name = civ == "华夏" ? p.Name ?? "" : "",
            Virtue = (int)((seed % 5 + earlier) % 5),
            Shift = 0,
        };

        if (flagRealm != null)
        {
            if (flagRealm != realm)
            {
                // 挂中央的旗：王朝跟中央走
                PolityRecord coreRec = w.Chronicle.ActiveForRealm(flagRealm.Id);
                if (coreRec != null)
                {
                    if (civ == "华夏") spec.Name = coreRec.Name ?? spec.Name;
                    spec.Dynasty = coreRec.RulingClanId >= 0 ? coreRec.RulingClanId : spec.Dynasty;
                }
            }
            // 帝国的旗写帝国国号(用户 2026-12-10 "不应该是empirename的魏吗")：北魏朝写"魏"，不取方位"北"
            if (civ == "华夏")
            {
                Empire empire = flagRealm.GetEmpire();
                string coreName = empire != null && empire.CoreKingdom == flagRealm ? empire.EnsureEmpireCoreName() : null;
                if (!string.IsNullOrWhiteSpace(coreName)) spec.Name = coreName;
            }
            if (ModernStability.IsModern(realm))
            {
                spec.Stage = FlagStage.Modern;
                spec.Ideology = IdeologyNames.TryGetValue(IdeologyFamilies.StateIdeology(flagRealm), out string name) ? name : "中间派";
            }
            // 华夏立宪以前一律汉字旗，立宪后才挂三辰旗、龙旗这类图案旗(用户 2026-12-08 "立宪后才可用图案"；模组按工业时代)
            else if (civ == "华夏" && Constituted(flagRealm)) spec.Stage = FlagStage.Transition;
            else spec.Stage = FlagStage.Ancient;
        }
        else
        {
            spec.Stage = p.RegimeType == nameof(RegimeType.Modern) ? FlagStage.Modern : FlagStage.Ancient;
        }
        return spec;
    }

    // ───────── 地图铺旗(国旗图层) ─────────
    // 一面旗铺到地图上用的：底色(领土整片涂它)与主纹(缩小摆在领土中间，自上而下，0 = 透明露出底色)，取法见 FlagMapMark
    public sealed class MapMark
    {
        public string Key;
        public int Ground;     // 0xRRGGBB
        public int Size;
        public int[] Argb;
    }

    private static readonly Dictionary<string, MapMark> Marks = new Dictionary<string, MapMark>();

    // 这国眼下挂的旗铺到地图上的样子；没有生成旗的返回 null。Key 变了就是换了旗
    public static MapMark MapMarkOf(EmpireWorld w, int polityId)
    {
        FlagSpec spec = SpecOf(w, polityId);
        if (spec == null || !FlagKit.Ready) return null;
        string key = spec.Key;
        lock (Marks)
        {
            if (Marks.TryGetValue(key, out MapMark hit)) return hit;
            if (Marks.Count > 600) Marks.Clear();
        }
        MapMark made = null;
        try
        {
            FlagCanvas sheet = FlagForge.Sheet(spec);
            if (sheet != null)
            {
                FlagMapMark.Result r = FlagMapMark.Make(sheet);
                made = new MapMark { Key = key, Ground = r.Ground & 0xFFFFFF, Size = r.Size, Argb = r.Argb };
            }
        }
        catch (Exception)
        {
            made = null;
        }
        lock (Marks) Marks[key] = made;
        return made;
    }

    // 立了宪：有宪法，或已是君主立宪
    private static bool Constituted(Realm realm)
    {
        Empire empire = realm?.GetEmpire();
        return empire != null && (ConstitutionSystem.HasConstitution(empire) || ConstitutionalEconomySystem.HasConstitution(empire));
    }

    // 游牧汉化：行汉地的政体(律令、分封)，或复合帝国定了华夏的制度文化
    private static bool Sinicized(Realm realm, PolityRecord p)
    {
        if (realm == null)
            return p.RegimeType == nameof(RegimeType.LvLing) || p.RegimeType == nameof(RegimeType.ZhouFeudalism);
        RegimeType? type = realm.GetRegime()?.type;
        if (type is RegimeType.LvLing or RegimeType.ZhouFeudalism) return true;
        Empire empire = realm.GetEmpire();
        return CompositeEmpireService.IsComposite(empire) && CivOf(CompositeEmpireService.GetInstitutionalCulture(empire)) == "华夏";
    }

    private static Picture Draw(FlagSpec spec, bool badge)
    {
        if (spec == null || !FlagKit.Ready) return null;
        string key = (badge ? "b|" : "f|") + spec.Key;
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out Picture hit)) return hit;
            if (Cache.Count > 400) Cache.Clear();
        }
        Picture made = null;
        try
        {
            FlagImage img = badge ? FlagForge.Badge(spec) : FlagForge.Flag(spec);
            if (img != null) made = Crop(img, badge);
        }
        catch (Exception)
        {
            made = null;
        }
        lock (Cache) Cache[key] = made;
        return made;
    }

    // 旗图都是 120×120 的画布：整旗占中间 120×86，圆徽占中间 92×92(按比例裁，与模组 KingdomFlagSystem.Cropped 同)
    private static Picture Crop(FlagImage img, bool badge)
    {
        int x0, y0, cw, ch;
        if (badge)
        {
            x0 = img.Width * 14 / 120; y0 = img.Height * 14 / 120;
            cw = img.Width * 92 / 120; ch = img.Height * 92 / 120;
        }
        else
        {
            x0 = 0; y0 = img.Height * 17 / 120;
            cw = img.Width; ch = img.Height * 86 / 120;
        }
        if (cw <= 0 || ch <= 0) return null;
        var pic = new Picture { Width = cw, Height = ch, Rgba = new byte[cw * ch * 4] };
        for (int y = 0; y < ch; y++)
            Buffer.BlockCopy(img.Rgba, ((y0 + y) * img.Width + x0) * 4, pic.Rgba, y * cw * 4, cw * 4);
        return pic;
    }
}
}
