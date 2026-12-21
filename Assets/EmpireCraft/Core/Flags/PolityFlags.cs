using System;
using System.Collections.Generic;
using EmpireCraft.Core.Flags;
using RealmData = EmpireCraft.Core.KingdomExtension.KingdomExtraData;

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

    // The historical text key allows '|' in a name. Retain both name
    // boundaries in memory so an old archive lookup cannot collide with
    // a living nation's design. This does not change saved chronicle keys.
    private static readonly Dictionary<(string key, int name, int cantonName, bool badge), Picture> Cache = new();

    // 由界面层填 FlagKit.bin 的路径(Core 不引用引擎，取不到 Application.streamingAssetsPath)
    public static string KitPath
    {
        get => FlagKit.InstalledPath;
        set { if (string.IsNullOrEmpty(FlagKit.InstalledPath)) FlagKit.InstalledPath = value; }
    }

    public static Picture FlagOf(EmpireWorld w, int polityId) => Draw(SpecOf(w, polityId), false);
    public static Picture FlagOf(FlagSpec snapshot) => Draw(snapshot, false);
    public static Picture BadgeOf(EmpireWorld w, int polityId) => Draw(SpecOf(w, polityId), true);

    // 旗帜沿革：每条记下当时那面旗的参数(FlagSpec.Key)，界面照它重画
    public static string KeyOf(EmpireWorld w, int polityId) => SpecOf(w, polityId)?.Key;
    public static Picture FlagOfKey(string key) => Draw(SpecFromKey(key), false);
    public static Picture BadgeOfKey(string key) => Draw(SpecFromKey(key), true);

    private const int FlagFields = 8;

    // 国号本身可以含 "|"、"|c:"、"|t:"。先拆一次，只在一面完整的旗与下一面旗的头部之间切开。
    public static FlagSpec SpecFromKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        string[] parts = key.Split('|');
        FlagSpec local = null;
        int start = 0;
        for (int i = FlagFields; i <= parts.Length - FlagFields; i++)
        {
            if (!parts[i].StartsWith("c:", StringComparison.Ordinal) ||
                !Enum.TryParse<FlagStage>(parts[i + 1], out _) || !long.TryParse(parts[i + 2], out _) ||
                !long.TryParse(parts[i + 3], out _)) continue;
            var candidate = ReadFlag(parts, start, i);
            if (candidate == null) continue;
            if (local != null) return null; // 角旗只缀一层
            local = candidate;
            start = i;
            i += FlagFields - 1;
        }
        var flag = ReadFlag(parts, start, parts.Length);
        if (local == null || flag == null) return flag;
        local.Canton = flag;
        return local;
    }

    // 文明|阶段|国|王朝|国号|理念|五德|错开号，末尾可以跟一组手调色。
    private static FlagSpec ReadFlag(string[] parts, int start, int end)
    {
        string[] colours = null;
        if (parts[end - 1].StartsWith("t:", StringComparison.Ordinal))
            colours = parts[--end].Substring(2).Split(',');
        if (end - start < FlagFields || !Enum.TryParse(parts[start + 1], out FlagStage stage) ||
            !long.TryParse(parts[start + 2], out long realm) || !long.TryParse(parts[start + 3], out long dynasty) ||
            !int.TryParse(parts[end - 2], out int virtue) || !int.TryParse(parts[end - 1], out int shift)) return null;
        var spec = new FlagSpec
        {
            Civ = start == 0 ? parts[start] : parts[start].Substring(2), Stage = stage, Realm = realm, Dynasty = dynasty,
            Name = string.Join("|", parts, start + 4, end - start - 7), Ideology = parts[end - 3], Virtue = virtue, Shift = shift,
        };
        if (colours != null && (colours.Length != 5 || !long.TryParse(colours[0], out spec.Charge) ||
            !int.TryParse(colours[1], out spec.A) || !int.TryParse(colours[2], out spec.B) ||
            !int.TryParse(colours[3], out spec.C) || !int.TryParse(colours[4], out spec.D))) return null;
        return spec;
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

    // The flags are inspected every few frames, including during load. Normal
    // government getters can create a cabinet, allocate faction IDs, migrate
    // culture or even bind a treasury. Read only records already on file.
    private static RealmData Existing(Realm realm) =>
        realm != null && ExtensionManager<Realm, RealmData>._table.TryGetValue(realm, out var data) ? data : null;

    private static RegimeType? Government(RealmData data) => data?.regime?.type ?? data?.regimeType;

    private static PolityRecord Current(EmpireWorld w, Realm realm)
    {
        if (realm?.Alive != true) return null;
        var p = w.Chronicle.ActiveForRealm(realm.Id);
        // ActiveForRealm also answers historical queries for fallen realms.
        return p?.Alive == true && p.RealmId == realm.Id ? p : null;
    }

    // Same direct divisions as IsAdministrativeKingdomType, using the saved
    // role even before the runtime regime and its offices have been loaded.
    private static bool Direct(RealmData data, Realm core) => data.kingdomType switch
    {
        KingdomType.Modern_province or KingdomType.Modern_state or KingdomType.Modern_autonomous_prefecture =>
            Government(Existing(core)) == RegimeType.Modern,
        KingdomType.LvLing_province or KingdomType.LvLing_jiedushi or KingdomType.LvLing_duhufu =>
            Government(data) == RegimeType.LvLing,
        KingdomType.ZhouFeudalism_jun or KingdomType.Feudalism_intendancy or KingdomType.Feudalism_diocese or
        KingdomType.YouMu_province or KingdomType.ClassicalRepublic_province or KingdomType.Bakufu_tenryo or
        KingdomType.LvLing_zhili or KingdomType.Transmigrant_region or KingdomType.Colonial_governorate => true,
        _ => false
    };

    public static FlagSpec SpecOf(EmpireWorld w, int polityId) =>
        Describe(w, w?.Chronicle?.Get(polityId), true);

    // Take a detached design on the world thread. A wall belongs to the
    // live ruler, never the historical fallback or another realm in the index.
    public static FlagSpec LiveSpecOf(EmpireWorld w, Realm realm) =>
        w?.Chronicle == null || realm == null || !ReferenceEquals(w.RealmByKey(realm.Id), realm)
            ? null : Describe(w, Current(w, realm), true);

    private static FlagSpec Describe(EmpireWorld w, PolityRecord p, bool withCanton)
    {
        if (p == null) return null;
        Realm realm = p.Alive ? w.RealmByKey(p.RealmId) : null;
        var data = PortedSystems.Enabled && ReferenceEquals(w, EmpireWorld.Current) ? Existing(realm) : null;
        var empire = data == null ? null : w.Empires.Get(data.EmpireID);
        if (empire?.data == null || empire.CoreKingdom?.Alive != true || empire.IsArchived()) empire = null;
        if (empire != null && empire.CoreKingdom != realm && Direct(data, empire.CoreKingdom))
        {
            // Transfer the entire lineage, including the dynasty fallback
            // and virtue count. A province need not be as old as the crown.
            realm = empire.CoreKingdom;
            p = Current(w, realm);
            if (p == null) return null;
            data = Existing(realm);
        }
        string culture = data?.realm_culture;
        if (string.IsNullOrEmpty(culture) && data != null) culture = Cultures.FamilyOf(realm.Culture);
        if (string.IsNullOrEmpty(culture)) culture = p.CultureId;
        if (string.IsNullOrEmpty(culture)) culture = realm?.Culture?.Family;
        string civ = CivOf(culture);
        if (civ == null || !FlagForge.Supports(civ)) return null;
        // 游牧汉化政权(用户 2026-12-08 "游牧汉化政权也是")挂华夏的汉字旗
        if (civ == "游牧" && Sinicized(data, empire, p)) civ = "华夏";

        // 同一国前面有几个王朝(五德相生推位；立国起点照模组取国号 %5)
        int realmId = p.RealmId;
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

        if (data != null)
        {
            // 帝国的旗写帝国国号(用户 2026-12-10 "不应该是empirename的魏吗")：北魏朝写"魏"，不取方位"北"
            if (civ == "华夏" && empire?.CoreKingdom == realm && !string.IsNullOrWhiteSpace(empire.data.core_name))
                spec.Name = empire.data.core_name;
            if (Modern(data, empire))
            {
                spec.Stage = FlagStage.Modern;
                spec.Ideology = IdeologyNames.TryGetValue(Ideology(realm, data, empire), out string name) ? name : "中间派";
            }
            // 华夏立宪以前一律汉字旗，立宪后才挂三辰旗、龙旗这类图案旗(用户 2026-12-08 "立宪后才可用图案"；模组按工业时代)
            else if (civ == "华夏" && Constituted(empire)) spec.Stage = FlagStage.Transition;
            else spec.Stage = FlagStage.Ancient;

            // A feudal vassal keeps its own flag. Only a puppet or colony
            // carries an inset, and only the direct master's base design.
            if (withCanton)
            {
                var lord = w.RealmByKey(data.puppet_master_id);
                if (lord == null || lord == realm) lord = w.RealmByKey(data.colony?.metropole_id ?? -1);
                if (lord != null && lord != realm)
                {
                    var mark = Describe(w, Current(w, lord), false);
                    if (mark != null && mark.Realm != spec.Realm) spec.Canton = mark;
                }
            }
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

    private static bool Modern(RealmData data, Empire empire)
    {
        var central = empire == null ? data : Existing(empire.CoreKingdom);
        if (Government(central) == RegimeType.Modern || central?.transmigrant != null) return true;
        if (empire != null)
            foreach (var member in empire.kingdoms_hashset)
                if (member?.Alive == true && Existing(member)?.transmigrant != null) return true;
        return false;
    }

    // ParliamentSystem.GetState also initializes missing collections.
    private static bool Parliament(RealmData data, ConstitutionalEconomyState state) =>
        state.is_republic ? state.republic_transition_stage == 0 :
        RegimeManager.IsMonarchy(Government(data)) &&
        (state.constitutional_monarchy || state.constitutional_reform_active &&
            state.constitutional_reform_stage >= InstitutionDefinitionRegistry.Global.constitution.parliament_stage);

    private static string Belief(Person person)
    {
        if (person?.Alive != true) return null;
        // ActorExtension uses the person's number once it has been assigned.
        if (person.Key > 0) return PersonExtras.Get(person.Key)?.personal_ideology;
        return ExtensionManager<Person, ActorExtension.ActorExtraData>._table.TryGetValue(person, out var extras)
            ? extras.personal_ideology : null;
    }

    // IdeologyFamilies.StateIdeology may draw a belief for a person who
    // doesn't have one. Use the same precedence with existing beliefs only.
    private static PartyIdeology Ideology(Realm realm, RealmData data, Empire empire)
    {
        if (empire?.CoreKingdom == realm)
        {
            var state = empire.data.constitutional_economy;
            var parties = data.regime?.PlayerFactions ??
                (data.saved_factions_regime == data.regimeType ? data.saved_factions : null);
            if (parties != null)
            {
                FixedFaction dominant = null, minister = null;
                int best = int.MinValue;
                foreach (var party in parties)
                {
                    if (party == null) continue;
                    if (party.IsParty && !party.Ban && !string.IsNullOrEmpty(party._id))
                    {
                        if (party._id == state?.one_party_id) return party.Ideology;
                        if (party._id == state?.prime_minister_faction_id) minister = party;
                    }
                    int weight = data.FactionRatio != null && data.FactionRatio.TryGetValue(party, out int ratio) ? ratio : 0;
                    if (dominant?.Force != true && (party.Force || weight > best))
                    {
                        dominant = party;
                        best = weight;
                    }
                }
                if (minister != null && Parliament(data, state)) return minister.Ideology;
                if (dominant?.IsParty == true && !dominant.Ban) return dominant.Ideology;
            }
            if (state?.is_republic == true) return state.republic_ideology;
        }
        string ruler = Belief(realm.Ruler);
        if (realm.Ruler?.Alive != true && KingdomRulers.DataMode(realm) &&
            OfficeManager.Offices.TryGetValue(data.office_id, out var office))
            ruler = PersonExtras.Get(office.actor_id)?.personal_ideology;
        if (Enum.TryParse(ruler, out PartyIdeology ideology)) return ideology;
        var capital = realm.Capital;
        if (capital?.Alive != true) return PartyIdeology.Centrism;
        var counts = new Dictionary<PartyIdeology, float>();
        void Count(PartyIdeology idea, float number)
        {
            counts.TryGetValue(idea, out float prior);
            counts[idea] = prior + number;
        }
        if (capital.People != null)
            foreach (var person in capital.People)
                if (Enum.TryParse(Belief(person), out ideology)) Count(ideology, 1);
        if (CityPopulationSystem.AbstractPopulationEnabled &&
            ExtensionManager<City, CityExtension.CityExtraData>._table.TryGetValue(capital, out var city) &&
            city.population?.groups != null)
            foreach (var group in city.population.groups)
                if (group.Background > 0) Count(group.ideology, group.Background);
        int votes = 0;
        var result = PartyIdeology.Conservatism;
        foreach (var pair in counts)
        {
            int value = (int)Math.Round(pair.Value);
            if (value > votes || value > 0 && value == votes && pair.Key < result)
            { votes = value; result = pair.Key; }
        }
        return result;
    }

    // 立了宪：有宪法，或已是君主立宪
    private static bool Constituted(Empire empire) => ConstitutionSystem.HasConstitution(empire) ||
        empire?.data?.constitutional_economy?.constitutional_monarchy == true &&
        RegimeManager.IsMonarchy(Government(Existing(empire.CoreKingdom)));

    // 游牧汉化：行汉地的政体(律令、分封)，或复合帝国定了华夏的制度文化
    private static bool Sinicized(RealmData data, Empire empire, PolityRecord p)
    {
        if (data == null)
            return p.RegimeType == nameof(RegimeType.LvLing) || p.RegimeType == nameof(RegimeType.ZhouFeudalism);
        if (Government(data) is RegimeType.LvLing or RegimeType.ZhouFeudalism) return true;
        if (!CompositeEmpireService.IsComposite(empire)) return false;
        var culture = empire.data.institutional_culture;
        if (!CultureService.IsValidCulture(culture)) culture = EmpireCoreManager.Get(empire)?.default_culture;
        if (!CultureService.IsValidCulture(culture)) culture = Existing(empire.CoreKingdom)?.realm_culture;
        return !string.IsNullOrEmpty(culture) && CivOf(culture) == "华夏";
    }

    private static Picture Draw(FlagSpec spec, bool badge)
    {
        if (spec == null || !FlagKit.Ready) return null;
        var key = (spec.Key, spec.Name?.Length ?? 0, spec.Canton?.Name?.Length ?? -1, badge);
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
        lock (Cache)
        {
            // Workers draw outside the lock. If the panel already published
            // the same design, keep its identity for existing flag meshes.
            if (Cache.TryGetValue(key, out Picture joined)) return joined;
            return Cache[key] = made;
        }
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
