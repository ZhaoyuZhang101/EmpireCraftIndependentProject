using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Ported from monpai-lover/AncientWarfare3.0 (commit 7084d80d) & expanded across all 7 EmpireCraft
    // civilization circles:
    //   - Huaxia (华夏文明圈): 14 AW3 Hundred Schools + 84 canonical historical masters
    //   - Western / Classical (欧陆古典圈): 6 schools + 24 masters
    //   - Islamic / Near East (西亚大食圈): 4 schools + 16 masters
    //   - Dharmic (天竺雪域圈): 4 schools + 16 masters
    //   - East Asia Rim (东亚海东圈): 3 schools + 12 masters
    //   - Steppe (草原游牧圈): 3 schools + 12 masters
    //   - Americas & Africa (大地远洋圈): 3 schools + 12 masters
    // Total: 37 schools & 176 canonical historical masters. Pure C# 9, zero UnityEngine dependencies.

    public enum AW3CivCircle : byte
    {
        Huaxia = 0,
        Western = 1,
        Islamic = 2,
        Dharmic = 3,
        EastAsiaRim = 4,
        Steppe = 5,
        AmericasAfrica = 6
    }

    public static class AW3SchoolId
    {
        // Huaxia (华夏文明圈 — 14 AW3 Hundred Schools)
        public const string Ru = "ru";
        public const string Mohist = "mohist";
        public const string Dao = "dao";
        public const string Legalist = "legalist";
        public const string Military = "military";
        public const string Diplomat = "diplomat";
        public const string Agrarian = "agrarian";
        public const string YinYang = "yinyang";
        public const string Logician = "logician";
        public const string Medical = "medical";
        public const string Syncretist = "syncretist";
        public const string Merchant = "merchant";
        public const string Craftsman = "craftsman";
        public const string Historian = "historian";

        // Western / Classical (欧陆古典圈 — 6 schools)
        public const string WestAcademy = "west_academy";
        public const string WestStoic = "west_stoic";
        public const string WestRomanLaw = "west_roman_law";
        public const string WestScholastic = "west_scholastic";
        public const string WestChivalry = "west_chivalry";
        public const string WestHumanism = "west_humanism";

        // Islamic / Near East (西亚大食圈 — 4 schools)
        public const string IslHikma = "isl_hikma";
        public const string IslKalam = "isl_kalam";
        public const string IslFiqh = "isl_fiqh";
        public const string IslSufi = "isl_sufi";

        // Dharmic (天竺雪域圈 — 4 schools)
        public const string IndBuddhism = "ind_buddhism";
        public const string IndVedanta = "ind_vedanta";
        public const string IndArthashastra = "ind_arthashastra";
        public const string IndAyurveda = "ind_ayurveda";

        // East Asia Rim (东亚海东圈 — 3 schools)
        public const string EaKokugaku = "ea_kokugaku";
        public const string EaBushido = "ea_bushido";
        public const string EaBanner = "ea_banner";

        // Steppe (草原游牧圈 — 3 schools)
        public const string StpTengri = "stp_tengri";
        public const string StpYassa = "stp_yassa";
        public const string StpSilk = "stp_silk";

        // Americas & Africa (大地远洋圈 — 3 schools)
        public const string AaSunCalendar = "aa_sun_calendar";
        public const string AaOralGriot = "aa_oral_griot";
        public const string AaMonsoon = "aa_monsoon";
    }

    public static class AW3DebateTopicId
    {
        public const string Livelihood = "livelihood";
        public const string War = "war";
        public const string Defense = "defense";
        public const string Aggression = "aggression";
        public const string Peace = "peace";
        public const string Order = "order";
        public const string Diplomacy = "diplomacy";
        public const string Commerce = "commerce";
        public const string Technology = "technology";
        public const string Institutions = "institutions";
        public const string Medicine = "medicine";
        public const string Epidemic = "epidemic";
        public const string Famine = "famine";

        public static readonly string[] All =
        {
            Livelihood, War, Defense, Aggression, Peace, Order,
            Diplomacy, Commerce, Technology, Institutions, Medicine, Epidemic, Famine
        };

        public static string DisplayName(string topicId)
        {
            switch (topicId ?? "")
            {
                case Livelihood: return "民生教化";
                case War: return "用兵征伐";
                case Defense: return "城守备御";
                case Aggression: return "开疆拓土";
                case Peace: return "弭兵息战";
                case Order: return "礼法纲纪";
                case Diplomacy: return "纵横邦交";
                case Commerce: return "食货商贸";
                case Technology: return "格物百工";
                case Institutions: return "变法改制";
                case Medicine: return "医道济世";
                case Epidemic: return "疫疠救治";
                case Famine: return "荒政赈济";
                default: return "治世大略";
            }
        }
    }

    public readonly struct AW3PolicyWeights
    {
        public readonly float Livelihood;
        public readonly float War;
        public readonly float Aggression;
        public readonly float Peace;
        public readonly float Order;
        public readonly float Commerce;
        public readonly float Technology;

        public AW3PolicyWeights(
            float livelihood, float war, float aggression, float peace,
            float order, float commerce, float technology)
        {
            Livelihood = livelihood;
            War = war;
            Aggression = aggression;
            Peace = peace;
            Order = order;
            Commerce = commerce;
            Technology = technology;
        }

        public float GetAxis(string axis)
        {
            switch ((axis ?? "").ToLowerInvariant())
            {
                case "livelihood": return Livelihood;
                case "war": return War;
                case "aggression": return Aggression;
                case "peace": return Peace;
                case "order": return Order;
                case "commerce": return Commerce;
                case "technology": return Technology;
                default: return 0.5f;
            }
        }
    }

    public readonly struct AW3AbilityProfile
    {
        // AW3 0..100 scale (mapped cleanly onto EmpireCraft 1..20 talents on spawn).
        public readonly float Stewardship;
        public readonly float Diplomacy;
        public readonly float Warfare;
        public readonly float Intelligence;

        public AW3AbilityProfile(float stewardship, float diplomacy, float warfare, float intelligence)
        {
            Stewardship = stewardship;
            Diplomacy = diplomacy;
            Warfare = warfare;
            Intelligence = intelligence;
        }
    }

    public sealed class AW3SchoolDefinition
    {
        public readonly string Id;
        public readonly AW3CivCircle OriginCivCircle;
        public readonly string Name;
        public readonly string ShortName;
        public readonly string ReligionTitle; // State religion name when this school dominates a realm (宗教为学派子系统)
        public readonly string FaithTypeName; // Maps onto EmpireCraft ReligionFaith (Sanjiao/Church/Islam/Dharmic/Shinto/Tengri/Folk)
        public readonly string ColorHex;
        public readonly uint ColorRgb;
        public readonly string AcademyTitle;
        public readonly string Doctrine;
        public readonly AW3PolicyWeights Direction;
        public readonly string[] PreferredOffices;
        public readonly string[] PreferredOfficeTitles;
        public readonly string[] CoreTopics;
        public readonly string IdeologyLinkName; // Optional match to EmpireCraft PartyIdeology name

        public AW3SchoolDefinition(
            string id, string name, string shortName, string colorHex, uint colorRgb,
            string academyTitle, string doctrine, AW3PolicyWeights direction,
            string[] preferredOffices, string[] preferredOfficeTitles,
            string[] coreTopics, string ideologyLinkName,
            AW3CivCircle originCivCircle = AW3CivCircle.Huaxia,
            string religionTitle = null, string faithTypeName = null)
        {
            Id = id;
            OriginCivCircle = originCivCircle;
            Name = name;
            ShortName = shortName;
            ReligionTitle = !string.IsNullOrEmpty(religionTitle) ? religionTitle : DefaultReligionTitle(id, name);
            FaithTypeName = !string.IsNullOrEmpty(faithTypeName) ? faithTypeName : DefaultFaithType(originCivCircle);
            ColorHex = colorHex;
            ColorRgb = colorRgb;
            AcademyTitle = academyTitle;
            Doctrine = doctrine;
            Direction = direction;
            PreferredOffices = preferredOffices ?? Array.Empty<string>();
            PreferredOfficeTitles = preferredOfficeTitles ?? Array.Empty<string>();
            CoreTopics = coreTopics ?? Array.Empty<string>();
            IdeologyLinkName = ideologyLinkName ?? "";
        }

        static string DefaultReligionTitle(string id, string name)
        {
            switch (id ?? "")
            {
                case AW3SchoolId.Ru: return "儒教";
                case AW3SchoolId.Mohist: return "墨教";
                case AW3SchoolId.Dao: return "道教";
                case AW3SchoolId.Legalist: return "法度正教";
                case AW3SchoolId.Military: return "尚武兵教";
                case AW3SchoolId.Diplomat: return "纵横盟教";
                case AW3SchoolId.Agrarian: return "神农农教";
                case AW3SchoolId.YinYang: return "阴阳五德教";
                case AW3SchoolId.Logician: return "名理辩教";
                case AW3SchoolId.Medical: return "岐黄医教";
                case AW3SchoolId.Syncretist: return "稷下三教";
                case AW3SchoolId.Merchant: return "陶朱商教";
                case AW3SchoolId.Craftsman: return "鲁班工教";
                case AW3SchoolId.Historian: return "春秋史教";
                case AW3SchoolId.WestAcademy: return "学园理性教";
                case AW3SchoolId.WestStoic: return "斯多葛德性教";
                case AW3SchoolId.WestRomanLaw: return "罗马法统教";
                case AW3SchoolId.WestScholastic: return "圣经经院教";
                case AW3SchoolId.WestChivalry: return "骑士武德教";
                case AW3SchoolId.WestHumanism: return "人文启明教";
                case AW3SchoolId.IslHikma: return "智慧宫启明教";
                case AW3SchoolId.IslKalam: return "凯拉姆清真教";
                case AW3SchoolId.IslFiqh: return "沙里亚正统教";
                case AW3SchoolId.IslSufi: return "波斯苏菲教";
                case AW3SchoolId.IndBuddhism: return "中观佛教";
                case AW3SchoolId.IndVedanta: return "吠檀多婆罗门教";
                case AW3SchoolId.IndArthashastra: return "政事法轮教";
                case AW3SchoolId.IndAyurveda: return "阿育吠陀明教";
                case AW3SchoolId.EaKokugaku: return "神道国学教";
                case AW3SchoolId.EaBushido: return "武道神风教";
                case AW3SchoolId.EaBanner: return "白山萨满实教";
                case AW3SchoolId.StpTengri: return "长生天教";
                case AW3SchoolId.StpYassa: return "大札撒天命教";
                case AW3SchoolId.StpSilk: return "丝路摩尼译教";
                case AW3SchoolId.AaSunCalendar: return "太阳神历教";
                case AW3SchoolId.AaOralGriot: return "桑科雷正教";
                case AW3SchoolId.AaMonsoon: return "季风海神教";
                default: return (name ?? "诸子") + "之教";
            }
        }

        static string DefaultFaithType(AW3CivCircle civ)
        {
            switch (civ)
            {
                case AW3CivCircle.Huaxia: return "Sanjiao";
                case AW3CivCircle.Western: return "Church";
                case AW3CivCircle.Islamic: return "Islam";
                case AW3CivCircle.Dharmic: return "Dharmic";
                case AW3CivCircle.EastAsiaRim: return "Shinto";
                case AW3CivCircle.Steppe: return "Tengri";
                default: return "Folk";
            }
        }
    }

    public sealed class AW3HistoricalMasterDefinition
    {
        public readonly int RegistryIndex;
        public readonly string Id;
        public readonly string CanonicalName;
        public readonly string Surname;
        public readonly string GivenName;
        public readonly string[] Aliases;
        public readonly string SchoolId;
        public readonly int Order; // 1..6 within school
        public readonly int Wave;  // 1..5 chronological descent wave
        public readonly int SpawnAge;
        public readonly string[] PreferredStates;
        public readonly string[] DebateTopics;
        public readonly string[] Works;
        public readonly AW3AbilityProfile Abilities;

        public AW3HistoricalMasterDefinition(
            int registryIndex, string id, string canonicalName, string surname, string givenName,
            string[] aliases, string schoolId, int order, int wave, int spawnAge,
            string[] preferredStates, string[] debateTopics, string[] works, AW3AbilityProfile abilities)
        {
            RegistryIndex = registryIndex;
            Id = id;
            CanonicalName = canonicalName;
            Surname = surname;
            GivenName = givenName;
            Aliases = aliases ?? Array.Empty<string>();
            SchoolId = schoolId;
            Order = order;
            Wave = wave;
            SpawnAge = spawnAge;
            PreferredStates = preferredStates ?? Array.Empty<string>();
            DebateTopics = debateTopics ?? Array.Empty<string>();
            Works = works ?? Array.Empty<string>();
            Abilities = abilities;
        }
    }

    public static class AW3SchoolCatalog
    {
        public static readonly AW3CivCircle[] AllCivCircles =
        {
            AW3CivCircle.Huaxia,
            AW3CivCircle.Western,
            AW3CivCircle.Islamic,
            AW3CivCircle.Dharmic,
            AW3CivCircle.EastAsiaRim,
            AW3CivCircle.Steppe,
            AW3CivCircle.AmericasAfrica
        };

        static readonly AW3SchoolDefinition[] SchoolsArray = BuildSchools();
        static readonly Dictionary<string, AW3SchoolDefinition> SchoolById = BuildSchoolIndex(SchoolsArray);
        static readonly Dictionary<AW3CivCircle, AW3SchoolDefinition[]> SchoolsByCiv = BuildSchoolsByCiv(SchoolsArray);
        static readonly AW3HistoricalMasterDefinition[] MastersArray = BuildMasters();
        static readonly Dictionary<string, AW3HistoricalMasterDefinition> MasterById = BuildMasterIndex(MastersArray);
        static readonly Dictionary<string, AW3HistoricalMasterDefinition[]> MastersBySchool = BuildMastersBySchool(MastersArray);

        public static IReadOnlyList<AW3SchoolDefinition> Schools => SchoolsArray;
        public static IReadOnlyList<AW3SchoolDefinition> HuaxiaSchools => GetSchoolsForCiv(AW3CivCircle.Huaxia);
        public static IReadOnlyList<AW3HistoricalMasterDefinition> Masters => MastersArray;

        public static IReadOnlyList<AW3SchoolDefinition> GetSchoolsForCiv(AW3CivCircle civ)
        {
            return SchoolsByCiv.TryGetValue(civ, out var list) ? list : Array.Empty<AW3SchoolDefinition>();
        }

        public static string CivCircleName(AW3CivCircle civ)
        {
            switch (civ)
            {
                case AW3CivCircle.Huaxia: return "华夏文明圈";
                case AW3CivCircle.Western: return "欧陆古典圈";
                case AW3CivCircle.Islamic: return "西亚大食圈";
                case AW3CivCircle.Dharmic: return "天竺雪域圈";
                case AW3CivCircle.EastAsiaRim: return "东亚海东圈";
                case AW3CivCircle.Steppe: return "草原游牧圈";
                case AW3CivCircle.AmericasAfrica: return "大地远洋圈";
                default: return "华夏文明圈";
            }
        }

        public static string CivCircleShortName(AW3CivCircle civ)
        {
            switch (civ)
            {
                case AW3CivCircle.Huaxia: return "华夏";
                case AW3CivCircle.Western: return "欧陆";
                case AW3CivCircle.Islamic: return "大食";
                case AW3CivCircle.Dharmic: return "天竺";
                case AW3CivCircle.EastAsiaRim: return "海东";
                case AW3CivCircle.Steppe: return "草原";
                case AW3CivCircle.AmericasAfrica: return "远洋";
                default: return "华夏";
            }
        }

        public static uint CivCircleColorRgb(AW3CivCircle civ)
        {
            switch (civ)
            {
                case AW3CivCircle.Huaxia: return 0xC94B38u;
                case AW3CivCircle.Western: return 0x5B7DB8u;
                case AW3CivCircle.Islamic: return 0x2E8B63u;
                case AW3CivCircle.Dharmic: return 0xC78A28u;
                case AW3CivCircle.EastAsiaRim: return 0xC25A78u;
                case AW3CivCircle.Steppe: return 0x8E7F3Bu;
                case AW3CivCircle.AmericasAfrica: return 0x357796u;
                default: return 0xC94B38u;
            }
        }

        // Maps every EmpireCraft culture family (27 built-in cultures + CultureRule.jsonc definitions)
        // to its native civilization circle. Unknown synthetic test names (e.g. "WesternTest",
        // "UnknownNonHuaxia") deliberately return null so culture isolation checks remain intact.
        public static AW3CivCircle? ResolveCivCircle(string cultureId)
        {
            if (string.IsNullOrWhiteSpace(cultureId)) return null;
            string s = cultureId.Trim();
            if (s.StartsWith("Culture_", StringComparison.OrdinalIgnoreCase))
                s = s.Substring("Culture_".Length);

            switch (s.ToLowerInvariant())
            {
                case "huaxia":
                case "china":
                case "shanhai":
                case "aosong":
                case "华夏":
                case "華夏":
                case "现代中国":
                case "山海经":
                case "澳洲人":
                    return AW3CivCircle.Huaxia;

                case "roma":
                case "frankish":
                case "germanic":
                case "slavonic":
                case "viking":
                case "western":
                case "corporate":
                case "elffancy":
                case "emperor":
                case "罗马":
                case "羅馬":
                case "法兰克":
                case "日耳曼":
                case "斯拉夫":
                case "维京":
                case "剑与魔法":
                case "企业":
                case "精灵幻想":
                case "帝皇":
                    return AW3CivCircle.Western;

                case "arab":
                case "persepolis":
                case "egypt":
                case "kosher":
                case "阿拉伯":
                case "大食":
                case "波斯":
                case "埃及":
                case "犹太":
                    return AW3CivCircle.Islamic;

                case "india":
                case "xizang":
                case "印度":
                case "天竺":
                case "青藏":
                case "雪域":
                    return AW3CivCircle.Dharmic;

                case "japan":
                case "manzhou":
                case "日本":
                case "和族":
                case "女真":
                    return AW3CivCircle.EastAsiaRim;

                case "youmu":
                case "游牧":
                case "草原":
                    return AW3CivCircle.Steppe;

                case "aztec":
                case "ojibwe":
                case "bantu":
                case "zulu":
                case "swahili":
                case "阿兹特克":
                case "奥吉布瓦":
                case "班图":
                case "祖鲁":
                case "斯瓦希里":
                    return AW3CivCircle.AmericasAfrica;
            }

            if (s.StartsWith("Huaxia_", StringComparison.OrdinalIgnoreCase) ||
                s.IndexOf("华夏", StringComparison.Ordinal) >= 0 ||
                s.IndexOf("華夏", StringComparison.Ordinal) >= 0)
                return AW3CivCircle.Huaxia;

            // Support custom user-authored CultureRule.jsonc cultures via institution_line / tianxia!
            try
            {
                if (OnomasticsRule.ALL_CULTURE_RULE != null && OnomasticsRule.ALL_CULTURE_RULE.ContainsKey(s))
                {
                    string line = s.GetInstitutionLine();
                    string tx = s.GetTianxiaId();
                    if (string.Equals(line, "Huaxia", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(tx, "Huaxia", StringComparison.OrdinalIgnoreCase))
                        return AW3CivCircle.Huaxia;
                    if (string.Equals(line, "Roma", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(tx, "Roma", StringComparison.OrdinalIgnoreCase))
                        return AW3CivCircle.Western;
                    if (string.Equals(line, "Arabic", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(tx, "Umma", StringComparison.OrdinalIgnoreCase))
                        return AW3CivCircle.Islamic;
                    if (string.Equals(tx, "India", StringComparison.OrdinalIgnoreCase))
                        return AW3CivCircle.Dharmic;
                    if (string.Equals(line, "Japan", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(tx, "Tenka", StringComparison.OrdinalIgnoreCase))
                        return AW3CivCircle.EastAsiaRim;
                    if (string.Equals(line, "Youmu", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(tx, "Steppe", StringComparison.OrdinalIgnoreCase))
                        return AW3CivCircle.Steppe;
                    if (string.Equals(line, "Origins", StringComparison.OrdinalIgnoreCase))
                        return AW3CivCircle.AmericasAfrica;
                }
            }
            catch { }

            return null;
        }

        public static AW3CivCircle SchoolCivCircle(string schoolId) =>
            FindSchool(schoolId)?.OriginCivCircle ?? AW3CivCircle.Huaxia;

        public static AW3SchoolDefinition FindSchool(string schoolId)
        {
            return !string.IsNullOrEmpty(schoolId) && SchoolById.TryGetValue(schoolId, out var def) ? def : null;
        }

        public static AW3HistoricalMasterDefinition FindMaster(string masterId)
        {
            return !string.IsNullOrEmpty(masterId) && MasterById.TryGetValue(masterId, out var def) ? def : null;
        }

        public static IReadOnlyList<AW3HistoricalMasterDefinition> GetMastersForSchool(string schoolId)
        {
            return !string.IsNullOrEmpty(schoolId) && MastersBySchool.TryGetValue(schoolId, out var list)
                ? list
                : Array.Empty<AW3HistoricalMasterDefinition>();
        }

        public static string SchoolName(string schoolId) => FindSchool(schoolId)?.Name ?? (schoolId ?? "未知学派");
        public static string SchoolShortName(string schoolId) => FindSchool(schoolId)?.ShortName ?? (schoolId ?? "诸子");
        public static string SchoolReligionTitle(string schoolId) => FindSchool(schoolId)?.ReligionTitle ?? (SchoolName(schoolId) + "之教");

        public static string FindSchoolByIdeologyName(string ideologyName)
        {
            if (string.IsNullOrWhiteSpace(ideologyName)) return null;
            for (int i = 0; i < SchoolsArray.Length; i++)
                if (string.Equals(SchoolsArray[i].IdeologyLinkName, ideologyName, StringComparison.OrdinalIgnoreCase))
                    return SchoolsArray[i].Id;
            return null;
        }

        // Authentic Lv.1 / Lv.2 / Lv.3 academy architectural tier names for every civilization culture style.
        public static string AcademyTierTitle(string architectureFamily, AW3CivCircle civ, int level)
        {
            int tier = Math.Max(1, Math.Min(3, level));
            string fam = (architectureFamily ?? "").Trim();
            if (fam.StartsWith("Culture_", StringComparison.OrdinalIgnoreCase))
                fam = fam.Substring("Culture_".Length);

            switch (fam.ToLowerInvariant())
            {
                case "huaxia": case "china": case "shanhai": case "aosong": case "华夏": case "華夏":
                    return tier == 1 ? "精舍乡塾" : tier == 2 ? "州府书院" : "皇家太学";
                case "japan": case "日本":
                    return tier == 1 ? "寺子私塾" : tier == 2 ? "藩校讲堂" : "大学寮学问所";
                case "xizang": case "tibet": case "青藏":
                    return tier == 1 ? "经堂学舍" : tier == 2 ? "扎仓辩经院" : "大寺显密学院";
                case "manzhou": case "nvzhen": case "jurchen": case "女真":
                    return tier == 1 ? "八旗义学" : tier == 2 ? "旗学讲堂" : "国子大书院";
                case "roma": case "罗马": case "羅馬":
                    return tier == 1 ? "柱廊学舍" : tier == 2 ? "吕克昂博学院" : "缪斯大图书馆";
                case "frankish": case "germanic": case "western": case "emperor": case "elffancy":
                case "法兰克": case "日耳曼": case "剑与魔法": case "帝皇": case "精灵幻想":
                    return tier == 1 ? "修院经堂" : tier == 2 ? "博雅学院" : "皇家大学堂";
                case "slavonic": case "斯拉夫":
                    return tier == 1 ? "木构经舍" : tier == 2 ? "金顶神学院" : "帝国大科学院";
                case "viking": case "维京":
                    return tier == 1 ? "符文诗厅" : tier == 2 ? "律法长屋院" : "圣木智慧大厅";
                case "arab": case "arabic": case "persepolis": case "persia": case "kosher":
                case "阿拉伯": case "波斯": case "犹太":
                    return tier == 1 ? "库塔布学塾" : tier == 2 ? "四拱经学院" : "智慧宫大书院";
                case "egypt": case "埃及":
                    return tier == 1 ? "书吏学堂" : tier == 2 ? "生命之屋" : "双碑神庙书库";
                case "india": case "印度":
                    return tier == 1 ? "森林精舍" : tier == 2 ? "僧伽蓝书院" : "那烂陀大寺学院";
                case "youmu": case "wintercamp": case "nomad": case "nomad_winter": case "yurt": case "游牧":
                    return tier == 1 ? "穹庐帐塾" : tier == 2 ? "汗廷大帐书院" : "金顶万邦讲坛";
                case "aztec": case "阿兹特克":
                    return tier == 1 ? "祭司学舍" : tier == 2 ? "卡尔梅卡克院" : "太阳观星大学院";
                case "swahili": case "bantu": case "zulu": case "斯瓦希里": case "班图": case "祖鲁":
                    return tier == 1 ? "泥砖经舍" : tier == 2 ? "桑科雷学院" : "廷巴克图大书院";
                case "ojibwe": case "woodland": case "奥吉布瓦":
                    return tier == 1 ? "桦皮学堂" : tier == 2 ? "图腾议事书舍" : "联盟智慧圣堂";
            }

            switch (civ)
            {
                case AW3CivCircle.Western: return tier == 1 ? "柱廊学舍" : tier == 2 ? "博雅学院" : "皇家大学堂";
                case AW3CivCircle.Islamic: return tier == 1 ? "库塔布学塾" : tier == 2 ? "四拱经学院" : "智慧宫大书院";
                case AW3CivCircle.Dharmic: return tier == 1 ? "森林精舍" : tier == 2 ? "僧伽蓝书院" : "那烂陀大寺学院";
                case AW3CivCircle.EastAsiaRim: return tier == 1 ? "寺子私塾" : tier == 2 ? "藩校讲堂" : "大学寮学问所";
                case AW3CivCircle.Steppe: return tier == 1 ? "穹庐帐塾" : tier == 2 ? "汗廷大帐书院" : "金顶万邦讲坛";
                case AW3CivCircle.AmericasAfrica: return tier == 1 ? "阶台学舍" : tier == 2 ? "观星书院" : "太阳大书院";
                default: return tier == 1 ? "精舍乡塾" : tier == 2 ? "州府书院" : "皇家太学";
            }
        }

        public static string AcademyTierRankName(int level)
        {
            switch (Math.Max(1, Math.Min(3, level)))
            {
                case 1: return "一阶";
                case 2: return "二阶";
                default: return "三阶";
            }
        }

        public static string TransportModeName(AW3TravelTransportMode mode)
        {
            switch (mode)
            {
                case AW3TravelTransportMode.Carriage: return "轺车书舆";
                case AW3TravelTransportMode.CamelCaravan: return "驼队商旅";
                case AW3TravelTransportMode.SteppeHorse: return "骏马毡车";
                case AW3TravelTransportMode.RiverBoat: return "舟楫航渡";
                case AW3TravelTransportMode.OceanShip: return "航海商船";
                default: return "徒步负笈";
            }
        }

        public static string TravelPurposeName(AW3TravelPurpose purpose)
        {
            switch (purpose)
            {
                case AW3TravelPurpose.AcademyDebate: return "赴院论道";
                case AW3TravelPurpose.GrandExchange: return "跨文明会讲";
                case AW3TravelPurpose.GuestOffice: return "赴任客卿";
                case AW3TravelPurpose.ReturnHome: return "归乡讲学";
                default: return "游学讲学";
            }
        }

        static AW3SchoolDefinition[] BuildSchools()
        {
            return new[]
            {
                new AW3SchoolDefinition(
                    AW3SchoolId.Ru, "儒家", "儒", "#B44335", 0xB44335u, "太学书院",
                    "克己复礼，仁政爱民，以德教化天下。",
                    new AW3PolicyWeights(.70f, .30f, .20f, .65f, .80f, .45f, .55f),
                    new[] { "chancellor", "erudite", "libu" },
                    new[] { "客卿相国", "祭酒博士", "礼官客卿" },
                    new[] { AW3DebateTopicId.Livelihood, AW3DebateTopicId.Peace, AW3DebateTopicId.Order, AW3DebateTopicId.Institutions },
                    "Confucianism"),

                new AW3SchoolDefinition(
                    AW3SchoolId.Mohist, "墨家", "墨", "#3E6F61", 0x3E6F61u, "墨守义馆",
                    "兼爱非攻，尚贤节用，精研城守机巧。",
                    new AW3PolicyWeights(.75f, .35f, .15f, .80f, .55f, .40f, .80f),
                    new[] { "gongbu", "justice" },
                    new[] { "工造客卿", "司寇客卿" },
                    new[] { AW3DebateTopicId.Livelihood, AW3DebateTopicId.Defense, AW3DebateTopicId.Peace, AW3DebateTopicId.Technology },
                    "Mohism"),

                new AW3SchoolDefinition(
                    AW3SchoolId.Dao, "道家", "道", "#62875A", 0x62875Au, "清静道馆",
                    "道法自然，无为而治，轻徭薄赋以休养生息。",
                    new AW3PolicyWeights(.60f, .15f, .05f, .90f, .30f, .35f, .50f),
                    new[] { "erudite", "imperial_physician" },
                    new[] { "清谈博士", "太史客卿" },
                    new[] { AW3DebateTopicId.Peace, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Medicine, AW3DebateTopicId.Institutions },
                    "Taoism"),

                new AW3SchoolDefinition(
                    AW3SchoolId.Legalist, "法家", "法", "#7A4C3A", 0x7A4C3Au, "法度讲塾",
                    "以法治国，信赏必罚，耕战并举以致富强。",
                    new AW3PolicyWeights(.40f, .65f, .75f, .20f, .95f, .55f, .60f),
                    new[] { "censor", "justice", "xingbu" },
                    new[] { "变法客卿", "御史客卿", "廷尉客卿" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Aggression, AW3DebateTopicId.Technology, AW3DebateTopicId.War },
                    "Legalism"),

                new AW3SchoolDefinition(
                    AW3SchoolId.Military, "兵家", "兵", "#963B2E", 0x963B2Eu, "武学兵馆",
                    "知彼知己，经武整军，以奇正诡道制胜。",
                    new AW3PolicyWeights(.25f, 1.00f, .95f, .05f, .65f, .20f, .45f),
                    new[] { "marshal", "bingbu", "general" },
                    new[] { "客卿司马", "兵曹参军", "行军客将" },
                    new[] { AW3DebateTopicId.War, AW3DebateTopicId.Defense, AW3DebateTopicId.Aggression, AW3DebateTopicId.Order },
                    "Military"),

                new AW3SchoolDefinition(
                    AW3SchoolId.Diplomat, "纵横家", "纵横", "#2F6F9F", 0x2F6F9Fu, "纵横学社",
                    "合纵连横，揣摩权变，三寸舌抵百万师。",
                    new AW3PolicyWeights(.40f, .35f, .25f, 1.00f, .45f, .70f, .55f),
                    new[] { "chancellor", "zhongshu" },
                    new[] { "行人客卿", "纵横谋主" },
                    new[] { AW3DebateTopicId.Peace, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Aggression, AW3DebateTopicId.Commerce },
                    "Diplomacy"),

                new AW3SchoolDefinition(
                    AW3SchoolId.Agrarian, "农家", "农", "#8A7A2F", 0x8A7A2Fu, "神农讲社",
                    "重农劝耕，播百谷、兴水利，以仓廪实为本。",
                    new AW3PolicyWeights(1.00f, .20f, .10f, .60f, .55f, .35f, .55f),
                    new[] { "steward", "hubu", "granary_officer" },
                    new[] { "劝农客卿", "司农客卿", "仓曹客卿" },
                    new[] { AW3DebateTopicId.Livelihood, AW3DebateTopicId.Famine, AW3DebateTopicId.Commerce, AW3DebateTopicId.Technology },
                    "Agrarianism"),

                new AW3SchoolDefinition(
                    AW3SchoolId.YinYang, "阴阳家", "阴阳", "#656B78", 0x656B78u, "观星学台",
                    "敬顺昊天，推演五德终始与历象节候。",
                    new AW3PolicyWeights(.55f, .40f, .35f, .60f, .65f, .40f, .75f),
                    new[] { "imperial_astrologer", "ribu" },
                    new[] { "太史令客卿", "观星博士" },
                    new[] { AW3DebateTopicId.Technology, AW3DebateTopicId.Institutions, AW3DebateTopicId.Medicine, AW3DebateTopicId.Epidemic },
                    ""),

                new AW3SchoolDefinition(
                    AW3SchoolId.Logician, "名家", "名", "#B06D32", 0xB06D32u, "名辩讲堂",
                    "循名责实，明辨是非同异以正法度。",
                    new AW3PolicyWeights(.45f, .30f, .25f, .65f, .55f, .55f, .85f),
                    new[] { "menxia", "libu", "censor" },
                    new[] { "谏议客卿", "名辩博士" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Institutions, AW3DebateTopicId.Technology },
                    ""),

                new AW3SchoolDefinition(
                    AW3SchoolId.Medical, "医家", "医", "#4B8C7B", 0x4B8C7Bu, "济世医馆",
                    "望闻问切，辨证施治，活人济众以御疫疠。",
                    new AW3PolicyWeights(.95f, .10f, .05f, .80f, .45f, .35f, .75f),
                    new[] { "imperial_physician" },
                    new[] { "太医令客卿", "医正客卿" },
                    new[] { AW3DebateTopicId.Medicine, AW3DebateTopicId.Epidemic, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Technology },
                    ""),

                new AW3SchoolDefinition(
                    AW3SchoolId.Syncretist, "杂家", "杂", "#7B6751", 0x7B6751u, "稷下杂馆",
                    "兼儒墨、合名法，博采众长以通王道。",
                    new AW3PolicyWeights(.60f, .50f, .45f, .65f, .70f, .55f, .70f),
                    new[] { "shangshu", "zhongshu" },
                    new[] { "客卿尚书", "稷下学士" },
                    new[] { AW3DebateTopicId.Livelihood, AW3DebateTopicId.War, AW3DebateTopicId.Peace, AW3DebateTopicId.Order, AW3DebateTopicId.Commerce, AW3DebateTopicId.Technology },
                    ""),

                new AW3SchoolDefinition(
                    AW3SchoolId.Merchant, "商家", "商", "#B58A2E", 0xB58A2Eu, "陶朱商馆",
                    "通货积财，平准均输，以货殖兴邦。",
                    new AW3PolicyWeights(.70f, .25f, .20f, .65f, .40f, 1.00f, .65f),
                    new[] { "hubu", "governor" },
                    new[] { "计相客卿", "大农客卿" },
                    new[] { AW3DebateTopicId.Commerce, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Institutions },
                    ""),

                new AW3SchoolDefinition(
                    AW3SchoolId.Craftsman, "工家", "工", "#68615A", 0x68615Au, "百工造坊",
                    "巧思制器，兴修渠堰城郭与攻守器械。",
                    new AW3PolicyWeights(.80f, .45f, .35f, .40f, .55f, .70f, .95f),
                    new[] { "gongbu" },
                    new[] { "将作客卿", "百工博士" },
                    new[] { AW3DebateTopicId.Technology, AW3DebateTopicId.Defense, AW3DebateTopicId.Institutions, AW3DebateTopicId.Commerce },
                    ""),

                new AW3SchoolDefinition(
                    AW3SchoolId.Historian, "史家", "史", "#6D4C6E", 0x6D4C6Eu, "兰台史馆",
                    "究天人之际，通古今之变，直笔垂范后世。",
                    new AW3PolicyWeights(.65f, .25f, .15f, .75f, .85f, .40f, .80f),
                    new[] { "erudite", "libu" },
                    new[] { "兰台客卿", "太史博士" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Institutions, AW3DebateTopicId.War },
                    "", AW3CivCircle.Huaxia),

                // ---------- 欧陆古典圈 (Western — 6 schools) ----------
                new AW3SchoolDefinition(
                    AW3SchoolId.WestAcademy, "雅典学园派", "学园", "#4F7EB8", 0x4F7EB8u, "学园精舍",
                    "格致理性，究几何与城邦政体之本源，以哲思立宪。",
                    new AW3PolicyWeights(.65f, .30f, .25f, .70f, .75f, .50f, .92f),
                    new[] { "erudite", "chancellor" },
                    new[] { "学园哲士", "首席顾问" },
                    new[] { AW3DebateTopicId.Technology, AW3DebateTopicId.Institutions, AW3DebateTopicId.Order, AW3DebateTopicId.Peace },
                    "", AW3CivCircle.Western),

                new AW3SchoolDefinition(
                    AW3SchoolId.WestStoic, "斯多葛学派", "斯多葛", "#6E8799", 0x6E8799u, "画廊讲堂",
                    "顺应自然理性，克己奉公，以德性与责任统御天下。",
                    new AW3PolicyWeights(.65f, .45f, .25f, .75f, .88f, .40f, .60f),
                    new[] { "chancellor", "censor" },
                    new[] { "斯多葛元老", "监政哲士" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Peace, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Institutions },
                    "", AW3CivCircle.Western),

                new AW3SchoolDefinition(
                    AW3SchoolId.WestRomanLaw, "罗马法学派", "罗马法", "#A84B45", 0xA84B45u, "元老法学院",
                    "以成文法典定分止争，崇尚契约、公民权与帝国法统。",
                    new AW3PolicyWeights(.55f, .50f, .45f, .45f, .96f, .65f, .60f),
                    new[] { "justice", "xingbu", "chancellor" },
                    new[] { "大法官客卿", "法典编纂官", "执政顾问" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Commerce, AW3DebateTopicId.Diplomacy },
                    "", AW3CivCircle.Western),

                new AW3SchoolDefinition(
                    AW3SchoolId.WestScholastic, "经院哲学派", "经院", "#82619E", 0x82619Eu, "修道神学院",
                    "融汇启示与逻辑辩证，以教义与学术体系维系秩序。",
                    new AW3PolicyWeights(.70f, .30f, .25f, .65f, .82f, .45f, .72f),
                    new[] { "libu", "erudite" },
                    new[] { "枢机博士", "经院导师" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Peace, AW3DebateTopicId.Institutions, AW3DebateTopicId.Livelihood },
                    "", AW3CivCircle.Western),

                new AW3SchoolDefinition(
                    AW3SchoolId.WestChivalry, "欧陆兵学派", "兵法", "#A65239", 0xA65239u, "骑士武学堂",
                    "重军团纪律、要塞攻防与实用权谋，以战功护邦。",
                    new AW3PolicyWeights(.30f, .96f, .88f, .12f, .70f, .30f, .55f),
                    new[] { "marshal", "general" },
                    new[] { "军团参谋", "客卿统帅" },
                    new[] { AW3DebateTopicId.War, AW3DebateTopicId.Defense, AW3DebateTopicId.Aggression, AW3DebateTopicId.Diplomacy },
                    "", AW3CivCircle.Western),

                new AW3SchoolDefinition(
                    AW3SchoolId.WestHumanism, "人文商学派", "人文", "#C9953B", 0xC9953Bu, "人文公会",
                    "复兴古典艺文，兴银号航海与自由通商，以教化兴城邦。",
                    new AW3PolicyWeights(.72f, .25f, .25f, .70f, .55f, .95f, .82f),
                    new[] { "hubu", "zhongshu" },
                    new[] { "城邦司库", "人文使节" },
                    new[] { AW3DebateTopicId.Commerce, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Technology, AW3DebateTopicId.Livelihood },
                    "", AW3CivCircle.Western),

                // ---------- 西亚大食圈 (Islamic — 4 schools) ----------
                new AW3SchoolDefinition(
                    AW3SchoolId.IslHikma, "智慧宫格物派", "智慧宫", "#2E8B63", 0x2E8B63u, "智慧宫",
                    "广译诸邦典籍，精研代数、光学、天文与医理格物。",
                    new AW3PolicyWeights(.78f, .25f, .20f, .70f, .60f, .65f, .98f),
                    new[] { "erudite", "imperial_physician" },
                    new[] { "智慧宫学者", "首席医官" },
                    new[] { AW3DebateTopicId.Technology, AW3DebateTopicId.Medicine, AW3DebateTopicId.Epidemic, AW3DebateTopicId.Commerce },
                    "", AW3CivCircle.Islamic),

                new AW3SchoolDefinition(
                    AW3SchoolId.IslKalam, "凯拉姆义理派", "义理", "#3B7A8C", 0x3B7A8Cu, "义理讲经堂",
                    "以严密思辨阐发天道与理性之和谐，折服异说。",
                    new AW3PolicyWeights(.60f, .35f, .30f, .65f, .78f, .50f, .80f),
                    new[] { "erudite", "menxia" },
                    new[] { "义理大儒", "御前辩士" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Technology, AW3DebateTopicId.Peace },
                    "", AW3CivCircle.Islamic),

                new AW3SchoolDefinition(
                    AW3SchoolId.IslFiqh, "沙里亚法史派", "法史", "#4D8A46", 0x4D8A46u, "大法学院",
                    "明律法判例，究王朝兴衰与商路治国之法度。",
                    new AW3PolicyWeights(.62f, .45f, .40f, .55f, .92f, .72f, .62f),
                    new[] { "justice", "chancellor" },
                    new[] { "大卡迪法官", "维齐尔顾问" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Commerce, AW3DebateTopicId.Livelihood },
                    "", AW3CivCircle.Islamic),

                new AW3SchoolDefinition(
                    AW3SchoolId.IslSufi, "波斯司星苏菲派", "苏菲", "#9B6A9A", 0x9B6A9Au, "观星修道院",
                    "融诗学、历算与灵修于一体，宽容教化四方商旅。",
                    new AW3PolicyWeights(.68f, .20f, .15f, .88f, .52f, .58f, .76f),
                    new[] { "imperial_astrologer", "libu" },
                    new[] { "司星大师", "宫廷诗哲" },
                    new[] { AW3DebateTopicId.Peace, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Technology, AW3DebateTopicId.Livelihood },
                    "", AW3CivCircle.Islamic),

                // ---------- 天竺雪域圈 (Dharmic — 4 schools) ----------
                new AW3SchoolDefinition(
                    AW3SchoolId.IndBuddhism, "中观因明学派", "因明", "#C78A28", 0xC78A28u, "那烂陀精舍",
                    "以因明逻辑辨析缘起性空，弘法慈悲、广泽诸邦。",
                    new AW3PolicyWeights(.76f, .15f, .10f, .94f, .62f, .42f, .74f),
                    new[] { "libu", "erudite" },
                    new[] { "国师论师", "精舍讲主" },
                    new[] { AW3DebateTopicId.Peace, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy },
                    "", AW3CivCircle.Dharmic),

                new AW3SchoolDefinition(
                    AW3SchoolId.IndVedanta, "吠檀多正统派", "吠檀多", "#B86A35", 0xB86A35u, "梵典书院",
                    "循梵典正统与礼仪阶序，以经典注疏稳固邦本。",
                    new AW3PolicyWeights(.64f, .35f, .25f, .68f, .86f, .45f, .60f),
                    new[] { "libu", "chancellor" },
                    new[] { "梵典祭酒", "礼法顾问" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Peace },
                    "", AW3CivCircle.Dharmic),

                new AW3SchoolDefinition(
                    AW3SchoolId.IndArthashastra, "政事论学派", "政事", "#8F4A38", 0x8F4A38u, "政事讲堂",
                    "明曼荼罗外交、谍报财税与强兵实术，经世致用。",
                    new AW3PolicyWeights(.52f, .76f, .78f, .28f, .88f, .72f, .58f),
                    new[] { "chancellor", "zhongshu", "hubu" },
                    new[] { "政事大相", "密策顾问" },
                    new[] { AW3DebateTopicId.Diplomacy, AW3DebateTopicId.War, AW3DebateTopicId.Order, AW3DebateTopicId.Commerce },
                    "", AW3CivCircle.Dharmic),

                new AW3SchoolDefinition(
                    AW3SchoolId.IndAyurveda, "数理医明学派", "医明", "#4E8C72", 0x4E8C72u, "明算医馆",
                    "精研十进位历算、天文几何与阿育吠陀济世医术。",
                    new AW3PolicyWeights(.90f, .15f, .10f, .78f, .50f, .48f, .92f),
                    new[] { "imperial_physician", "imperial_astrologer" },
                    new[] { "医明御医", "历算博士" },
                    new[] { AW3DebateTopicId.Medicine, AW3DebateTopicId.Epidemic, AW3DebateTopicId.Technology, AW3DebateTopicId.Livelihood },
                    "", AW3CivCircle.Dharmic),

                // ---------- 东亚海东圈 (EastAsiaRim — 3 schools) ----------
                new AW3SchoolDefinition(
                    AW3SchoolId.EaKokugaku, "和魂国学派", "国学", "#C25A78", 0xC25A78u, "明经学寮",
                    "融会本邦典章与汉籍礼乐，修史崇文以和为贵。",
                    new AW3PolicyWeights(.70f, .30f, .22f, .72f, .80f, .50f, .66f),
                    new[] { "libu", "erudite" },
                    new[] { "明经博士", "国学顾问" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Peace, AW3DebateTopicId.Livelihood },
                    "", AW3CivCircle.EastAsiaRim),

                new AW3SchoolDefinition(
                    AW3SchoolId.EaBushido, "海东兵法派", "兵道", "#8C4759", 0x8C4759u, "武道讲习馆",
                    "尚武节义，精研剑阵城守与军奉行实务。",
                    new AW3PolicyWeights(.35f, .92f, .80f, .18f, .78f, .28f, .52f),
                    new[] { "marshal", "general" },
                    new[] { "兵法师范", "军奉行客卿" },
                    new[] { AW3DebateTopicId.War, AW3DebateTopicId.Defense, AW3DebateTopicId.Order, AW3DebateTopicId.Aggression },
                    "", AW3CivCircle.EastAsiaRim),

                new AW3SchoolDefinition(
                    AW3SchoolId.EaBanner, "白山实学派", "实学", "#6B7596", 0x6B7596u, "国史译馆",
                    "兼通骑射军政与典籍译校，因俗而治、经世实务。",
                    new AW3PolicyWeights(.58f, .72f, .65f, .35f, .84f, .52f, .64f),
                    new[] { "shangshu", "bingbu" },
                    new[] { "内院大学士", "译馆客卿" },
                    new[] { AW3DebateTopicId.Institutions, AW3DebateTopicId.War, AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy },
                    "", AW3CivCircle.EastAsiaRim),

                // ---------- 草原游牧圈 (Steppe — 3 schools) ----------
                new AW3SchoolDefinition(
                    AW3SchoolId.StpTengri, "长生天牧政派", "长生天", "#8E7F3B", 0x8E7F3Bu, "斡耳朵议政帐",
                    "敬天顺时，调和诸部草场牧税与万户盟誓。",
                    new AW3PolicyWeights(.66f, .65f, .60f, .45f, .65f, .45f, .42f),
                    new[] { "erudite", "chancellor" },
                    new[] { "斡耳朵大巫", "议政贤王" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Livelihood, AW3DebateTopicId.War },
                    "", AW3CivCircle.Steppe),

                new AW3SchoolDefinition(
                    AW3SchoolId.StpYassa, "大札撒军法派", "札撒", "#A35A38", 0xA35A38u, "札撒法帐",
                    "严明千户军律、驿站站赤与赏罚铁法，纵横万里。",
                    new AW3PolicyWeights(.40f, .94f, .90f, .15f, .90f, .55f, .54f),
                    new[] { "marshal", "justice" },
                    new[] { "大断事官", "千户兵略使" },
                    new[] { AW3DebateTopicId.War, AW3DebateTopicId.Aggression, AW3DebateTopicId.Order, AW3DebateTopicId.Institutions },
                    "", AW3CivCircle.Steppe),

                new AW3SchoolDefinition(
                    AW3SchoolId.StpSilk, "丝路通商译学派", "译学", "#4F8287", 0x4F8287u, "丝路译馆",
                    "联通东西商队、多语译经与万国修史，兼收诸邦之学。",
                    new AW3PolicyWeights(.64f, .32f, .28f, .76f, .58f, .94f, .78f),
                    new[] { "hubu", "zhongshu" },
                    new[] { "丝路总管", "通译大史" },
                    new[] { AW3DebateTopicId.Commerce, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Technology, AW3DebateTopicId.Peace },
                    "", AW3CivCircle.Steppe),

                // ---------- 大地远洋圈 (AmericasAfrica — 3 schools) ----------
                new AW3SchoolDefinition(
                    AW3SchoolId.AaSunCalendar, "太阳历算学派", "历算", "#C77A30", 0xC77A30u, "太阳神庙学宫",
                    "精测太阳历法、梯田水利与城邦典仪，以农时定国本。",
                    new AW3PolicyWeights(.86f, .48f, .42f, .50f, .76f, .48f, .84f),
                    new[] { "imperial_astrologer", "steward" },
                    new[] { "历算大祭司", "水利执事" },
                    new[] { AW3DebateTopicId.Technology, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Famine, AW3DebateTopicId.Order },
                    "", AW3CivCircle.AmericasAfrica),

                new AW3SchoolDefinition(
                    AW3SchoolId.AaOralGriot, "廷巴克图史学派", "史诗", "#4A7A6B", 0x4A7A6Bu, "桑科雷学院",
                    "掌谱牒口述史、习惯法约与跨漠商学，垂范诸部。",
                    new AW3PolicyWeights(.72f, .42f, .32f, .72f, .80f, .70f, .68f),
                    new[] { "erudite", "libu" },
                    new[] { "桑科雷大儒", "王庭史官" },
                    new[] { AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Commerce, AW3DebateTopicId.Institutions },
                    "", AW3CivCircle.AmericasAfrica),

                new AW3SchoolDefinition(
                    AW3SchoolId.AaMonsoon, "季风航海商派", "航海", "#357796", 0x357796u, "季风航海馆",
                    "识星辰季风，通港口互市与远洋舟楫，广结海邦。",
                    new AW3PolicyWeights(.68f, .35f, .35f, .70f, .52f, .96f, .86f),
                    new[] { "hubu", "gongbu" },
                    new[] { "市舶大总管", "星图航海师" },
                    new[] { AW3DebateTopicId.Commerce, AW3DebateTopicId.Technology, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Livelihood },
                    "", AW3CivCircle.AmericasAfrica)
            };
        }

        static AW3HistoricalMasterDefinition[] BuildMasters()
        {
            var list = new List<AW3HistoricalMasterDefinition>(84);

            AddSchool(list, AW3SchoolId.Ru, A(82, 88, 45, 94),
                V("鲁", "邹", "齐", "汉"),
                V(AW3DebateTopicId.Livelihood, AW3DebateTopicId.Peace, AW3DebateTopicId.Order, AW3DebateTopicId.Institutions),
                S("孔丘", "孔", "丘", 40, W("春秋", "论语"), "孔子", "仲尼"),
                S("曾参", "曾", "参", 38, W("曾子", "大学"), "曾子", "子舆"),
                S("孔伋", "孔", "伋", 36, W("中庸", "子思子"), "子思"),
                S("孟轲", "孟", "轲", 40, W("孟子"), "孟子"),
                S("荀况", "荀", "况", 42, W("荀子"), "荀子", "孙卿"),
                S("董仲舒", "董", "仲舒", 45, W("春秋繁露", "天人三策")));

            AddSchool(list, AW3SchoolId.Mohist, A(86, 72, 70, 92),
                V("宋", "鲁", "楚", "秦"),
                V(AW3DebateTopicId.Livelihood, AW3DebateTopicId.Defense, AW3DebateTopicId.Peace, AW3DebateTopicId.Technology),
                S("墨翟", "墨", "翟", 42, W("墨子", "兼爱"), "墨子"),
                S("禽滑釐", "禽", "滑釐", 38, W("墨子·备城门"), "禽滑厘"),
                S("孟胜", "孟", "胜", 40, W("墨守遗说")),
                S("相里勤", "相里", "勤", 38, W("墨经")),
                S("邓陵子", "邓陵", "子", 36, W("墨辩")),
                S("田鸠", "田", "鸠", 40, W("墨家遗说")));

            AddSchool(list, AW3SchoolId.Dao, A(68, 80, 32, 97),
                V("周", "郑", "宋", "楚", "汉"),
                V(AW3DebateTopicId.Peace, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Medicine, AW3DebateTopicId.Institutions),
                S("李耳", "李", "耳", 50, W("道德经"), "老子", "老聃"),
                S("列御寇", "列", "御寇", 42, W("列子"), "列子"),
                S("杨朱", "杨", "朱", 38, W("列子·杨朱"), "杨子"),
                S("庄周", "庄", "周", 40, W("庄子"), "庄子", "南华真人"),
                S("辛钘", "辛", "钘", 42, W("文子"), "文子"),
                S("河上公", "河上", "公", 55, W("老子河上公章句")));

            AddSchool(list, AW3SchoolId.Legalist, A(92, 76, 78, 90),
                V("魏", "秦", "韩", "赵"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Aggression, AW3DebateTopicId.Technology, AW3DebateTopicId.War),
                S("李悝", "李", "悝", 42, W("法经"), "李克"),
                S("公孙鞅", "公孙", "鞅", 38, W("商君书"), "商鞅", "卫鞅"),
                S("申不害", "申", "不害", 40, W("申子")),
                S("慎到", "慎", "到", 42, W("慎子")),
                S("韩非", "韩", "非", 38, W("韩非子"), "韩非子"),
                S("李斯", "李", "斯", 40, W("谏逐客书", "仓颉篇")));

            AddSchool(list, AW3SchoolId.Military, A(78, 68, 99, 90),
                V("齐", "吴", "鲁", "魏", "秦"),
                V(AW3DebateTopicId.War, AW3DebateTopicId.Defense, AW3DebateTopicId.Aggression, AW3DebateTopicId.Order),
                S("孙武", "孙", "武", 40, W("孙子兵法"), "孙子"),
                S("田穰苴", "田", "穰苴", 42, W("司马法"), "司马穰苴"),
                S("吴起", "吴", "起", 38, W("吴子")),
                S("孙膑", "孙", "膑", 38, W("孙膑兵法")),
                S("尉缭", "尉", "缭", 40, W("尉缭子")),
                S("白起", "白", "起", 42, W("阵战遗说"), "武安君"));

            AddSchool(list, AW3SchoolId.Diplomat, A(72, 100, 55, 92),
                V("魏", "齐", "秦", "赵", "燕"),
                V(AW3DebateTopicId.Peace, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Aggression, AW3DebateTopicId.Commerce),
                S("王诩", "王", "诩", 48, W("鬼谷子"), "鬼谷子"),
                S("苏秦", "苏", "秦", 36, W("苏子")),
                S("张仪", "张", "仪", 38, W("张子")),
                S("公孙衍", "公孙", "衍", 40, W("合纵遗说"), "犀首"),
                S("范雎", "范", "雎", 42, W("远交近攻策"), "张禄"),
                S("鲁仲连", "鲁", "仲连", 45, W("鲁仲连子")));

            AddSchool(list, AW3SchoolId.Agrarian, A(98, 64, 42, 84),
                V("滕", "魏", "汉", "北魏"),
                V(AW3DebateTopicId.Livelihood, AW3DebateTopicId.Famine, AW3DebateTopicId.Commerce, AW3DebateTopicId.Technology),
                S("许行", "许", "行", 40, W("农家许行之说")),
                S("陈相", "陈", "相", 36, W("神农之言")),
                S("陈辛", "陈", "辛", 35, W("农家遗说")),
                S("氾胜之", "氾", "胜之", 42, W("氾胜之书")),
                S("贾思勰", "贾", "思勰", 45, W("齐民要术")),
                S("王祯", "王", "祯", 45, W("农书")));

            AddSchool(list, AW3SchoolId.YinYang, A(72, 78, 52, 98),
                V("齐", "楚", "汉"),
                V(AW3DebateTopicId.Technology, AW3DebateTopicId.Institutions, AW3DebateTopicId.Medicine, AW3DebateTopicId.Epidemic),
                S("邹衍", "邹", "衍", 42, W("邹子")),
                S("邹奭", "邹", "奭", 40, W("邹奭十二篇")),
                S("甘德", "甘", "德", 42, W("天文星占", "甘石星经")),
                S("石申", "石", "申", 42, W("天文", "甘石星经")),
                S("唐昧", "唐", "昧", 38, W("天星遗占")),
                S("落下闳", "落下", "闳", 45, W("太初历")));

            AddSchool(list, AW3SchoolId.Logician, A(74, 97, 40, 99),
                V("郑", "齐", "宋", "赵", "魏"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Institutions, AW3DebateTopicId.Technology),
                S("邓析", "邓", "析", 38, W("邓析子")),
                S("尹文", "尹", "文", 40, W("尹文子")),
                S("惠施", "惠", "施", 40, W("惠施十事"), "惠子"),
                S("公孙龙", "公孙", "龙", 38, W("公孙龙子")),
                S("宋钘", "宋", "钘", 42, W("宋子")),
                S("桓团", "桓", "团", 40, W("桓团之辩")));

            AddSchool(list, AW3SchoolId.Medical, A(90, 80, 30, 99),
                V("齐", "楚", "汉", "晋"),
                V(AW3DebateTopicId.Medicine, AW3DebateTopicId.Epidemic, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Technology),
                S("秦越人", "秦", "越人", 42, W("难经"), "扁鹊"),
                S("文挚", "文", "挚", 40, W("文挚医案")),
                S("淳于意", "淳于", "意", 45, W("诊籍"), "仓公"),
                S("张机", "张", "机", 45, W("伤寒杂病论"), "张仲景"),
                S("华佗", "华", "佗", 48, W("青囊书")),
                S("葛洪", "葛", "洪", 45, W("肘后备急方", "抱朴子")));

            AddSchool(list, AW3SchoolId.Syncretist, A(86, 90, 68, 96),
                V("秦", "楚", "汉"),
                V(AW3DebateTopicId.Livelihood, AW3DebateTopicId.War, AW3DebateTopicId.Peace, AW3DebateTopicId.Order, AW3DebateTopicId.Commerce, AW3DebateTopicId.Technology),
                S("尸佼", "尸", "佼", 42, W("尸子"), "尸子"),
                S("吕不韦", "吕", "不韦", 45, W("吕氏春秋"), "文信侯"),
                S("刘安", "刘", "安", 45, W("淮南子"), "淮南王"),
                S("伍被", "伍", "被", 40, W("伍被谏说")),
                S("苏飞", "苏", "飞", 40, W("淮南遗说")),
                S("东方朔", "东方", "朔", 42, W("答客难", "非有先生论")));

            AddSchool(list, AW3SchoolId.Merchant, A(94, 92, 48, 87),
                V("越", "周", "魏", "秦", "汉"),
                V(AW3DebateTopicId.Commerce, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Institutions),
                S("范蠡", "范", "蠡", 42, W("计然策"), "陶朱公"),
                S("白圭", "白", "圭", 40, W("白圭经商法")),
                S("猗顿", "猗", "顿", 40, W("猗顿商法")),
                S("乌氏倮", "乌氏", "倮", 42, W("乌氏牧殖法")),
                S("卓王孙", "卓", "王孙", 45, W("卓氏冶铁法")),
                S("桑弘羊", "桑", "弘羊", 42, W("盐铁论策")));

            AddSchool(list, AW3SchoolId.Craftsman, A(92, 66, 62, 97),
                V("鲁", "越", "秦", "赵", "汉"),
                V(AW3DebateTopicId.Technology, AW3DebateTopicId.Defense, AW3DebateTopicId.Institutions, AW3DebateTopicId.Commerce),
                S("公输班", "公输", "班", 40, W("公输子"), "鲁班"),
                S("欧冶子", "欧冶", "子", 42, W("铸剑遗法")),
                S("干将", "干", "将", 38, W("干将铸剑法")),
                S("李冰", "李", "冰", 42, W("都江堰治水法")),
                S("郑国", "郑", "国", 40, W("郑国渠法")),
                S("丁缓", "丁", "缓", 40, W("机巧遗法")));

            AddSchool(list, AW3SchoolId.Historian, A(84, 90, 42, 99),
                V("鲁", "汉", "晋"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Institutions, AW3DebateTopicId.War),
                S("左丘明", "左丘", "明", 45, W("左传", "国语")),
                S("司马谈", "司马", "谈", 45, W("论六家要旨")),
                S("司马迁", "司马", "迁", 42, W("史记"), "太史公"),
                S("刘向", "刘", "向", 45, W("战国策", "说苑")),
                S("班固", "班", "固", 42, W("汉书")),
                S("荀悦", "荀", "悦", 42, W("汉纪", "申鉴")));

            // ---------- 欧陆古典圈 (Western — 6 × 4 = 24 masters) ----------
            AddSchool(list, AW3SchoolId.WestAcademy, A(80, 84, 42, 99),
                V("罗马", "雅典", "法兰克", "拜占庭"),
                V(AW3DebateTopicId.Technology, AW3DebateTopicId.Institutions, AW3DebateTopicId.Order, AW3DebateTopicId.Peace),
                S("柏拉图", "柏拉图", "哲", 42, W("理想国", "法律篇")),
                S("亚里士多德", "亚里士多德", "哲", 40, W("政治学", "形而上学")),
                S("欧几里得", "欧几里得", "算", 38, W("几何原本")),
                S("阿基米德", "阿基米德", "工", 44, W("论浮体", "论球与圆柱")));

            AddSchool(list, AW3SchoolId.WestStoic, A(84, 88, 60, 92),
                V("罗马", "日耳曼", "法兰克"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Peace, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Institutions),
                S("芝诺", "芝诺", "贤", 42, W("论自然")),
                S("爱比克泰德", "爱比克泰德", "贤", 40, W("道德手册")),
                S("塞涅卡", "塞涅卡", "贤", 44, W("道德书简")),
                S("马可·奥勒留", "奥勒留", "马可", 45, W("沉思录")));

            AddSchool(list, AW3SchoolId.WestRomanLaw, A(92, 90, 56, 94),
                V("罗马", "拜占庭", "法兰克", "日耳曼"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Commerce, AW3DebateTopicId.Diplomacy),
                S("西塞罗", "西塞罗", "执政", 42, W("论共和国", "论法律")),
                S("盖乌斯", "盖乌斯", "法", 40, W("法学阶梯")),
                S("乌尔比安", "乌尔比安", "法", 42, W("论告示")),
                S("查士丁尼", "查士丁尼", "法", 45, W("民法大全")));

            AddSchool(list, AW3SchoolId.WestScholastic, A(82, 86, 40, 96),
                V("法兰克", "罗马", "日耳曼", "斯拉夫"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Peace, AW3DebateTopicId.Institutions, AW3DebateTopicId.Livelihood),
                S("奥古斯丁", "奥古斯丁", "教", 44, W("上帝之城", "忏悔录")),
                S("安瑟伦", "安瑟伦", "教", 42, W("宣讲")),
                S("托马斯·阿奎那", "阿奎那", "托马斯", 40, W("神学大全")),
                S("奥卡姆", "奥卡姆", "威廉", 38, W("逻辑大全")));

            AddSchool(list, AW3SchoolId.WestChivalry, A(78, 76, 98, 88),
                V("罗马", "法兰克", "维京", "日耳曼", "斯拉夫"),
                V(AW3DebateTopicId.War, AW3DebateTopicId.Defense, AW3DebateTopicId.Aggression, AW3DebateTopicId.Diplomacy),
                S("修昔底德", "修昔底德", "史", 42, W("伯罗奔尼撒战争史")),
                S("恺撒", "尤利乌斯", "恺撒", 40, W("高卢战记")),
                S("韦格蒂乌斯", "韦格蒂乌斯", "兵", 42, W("论军事")),
                S("马基雅维利", "马基雅维利", "尼可罗", 44, W("君主论", "兵法")));

            AddSchool(list, AW3SchoolId.WestHumanism, A(90, 94, 42, 92),
                V("罗马", "法兰克", "日耳曼", "企业"),
                V(AW3DebateTopicId.Commerce, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Technology, AW3DebateTopicId.Livelihood),
                S("彼特拉克", "彼特拉克", "文", 40, W("歌集")),
                S("美第奇", "美第奇", "科西莫", 44, W("商账通典")),
                S("伊拉斯谟", "伊拉斯谟", "贤", 42, W("愚人颂")),
                S("格劳秀斯", "格劳秀斯", "法", 40, W("战争与和平法")));

            // ---------- 西亚大食圈 (Islamic — 4 × 4 = 16 masters) ----------
            AddSchool(list, AW3SchoolId.IslHikma, A(86, 78, 38, 99),
                V("阿拉伯", "波斯", "埃及"),
                V(AW3DebateTopicId.Technology, AW3DebateTopicId.Medicine, AW3DebateTopicId.Epidemic, AW3DebateTopicId.Commerce),
                S("花拉子米", "花拉子米", "算", 40, W("代数学", "印度数字算术")),
                S("海什木", "海什木", "格", 42, W("光学书")),
                S("伊本·西那", "西那", "伊本", 38, W("医典", "治疗之书")),
                S("比鲁尼", "比鲁尼", "历", 44, W("印度志", "测地学")));

            AddSchool(list, AW3SchoolId.IslKalam, A(80, 92, 44, 97),
                V("阿拉伯", "波斯", "埃及"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Technology, AW3DebateTopicId.Peace),
                S("肯迪", "肯迪", "哲", 42, W("论第一哲学")),
                S("法拉比", "法拉比", "哲", 42, W("理想国意见")),
                S("安萨里", "安萨里", "贤", 40, W("圣学复苏")),
                S("伊本·鲁世德", "鲁世德", "伊本", 44, W("矛盾的矛盾")));

            AddSchool(list, AW3SchoolId.IslFiqh, A(92, 86, 54, 94),
                V("阿拉伯", "埃及", "波斯", "犹太"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Commerce, AW3DebateTopicId.Livelihood),
                S("艾布·哈尼法", "哈尼法", "艾布", 44, W("大法学")),
                S("沙斐仪", "沙斐仪", "法", 40, W("法源论")),
                S("尼扎姆", "尼扎姆", "相", 46, W("治国策")),
                S("伊本·赫勒敦", "赫勒敦", "伊本", 44, W("历史绪论")));

            AddSchool(list, AW3SchoolId.IslSufi, A(76, 90, 36, 95),
                V("波斯", "阿拉伯", "埃及"),
                V(AW3DebateTopicId.Peace, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Technology, AW3DebateTopicId.Livelihood),
                S("琐罗亚斯德", "琐罗亚斯德", "贤", 48, W("阿维斯塔")),
                S("欧玛尔·海亚姆", "海亚姆", "欧玛尔", 40, W("鲁拜集", "历法新编")),
                S("萨迪", "萨迪", "诗", 44, W("蔷薇园")),
                S("鲁米", "鲁米", "诗", 42, W("玛斯纳维")));

            // ---------- 天竺雪域圈 (Dharmic — 4 × 4 = 16 masters) ----------
            AddSchool(list, AW3SchoolId.IndBuddhism, A(80, 92, 32, 98),
                V("印度", "天竺", "青藏", "摩揭陀"),
                V(AW3DebateTopicId.Peace, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy),
                S("龙树", "龙树", "论师", 44, W("中论", "大智度论")),
                S("世亲", "世亲", "论师", 42, W("俱舍论", "唯识三十颂")),
                S("陈那", "陈那", "论师", 40, W("集量论", "因明正理门论")),
                S("莲花生", "莲花生", "大师", 42, W("雪域密续释论")));

            AddSchool(list, AW3SchoolId.IndVedanta, A(84, 84, 42, 94),
                V("印度", "天竺"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Peace),
                S("跋达罗衍那", "跋达罗衍那", "贤", 46, W("梵经")),
                S("商羯罗", "商羯罗", "师", 34, W("梵经注")),
                S("罗摩奴阇", "罗摩奴阇", "师", 42, W("室利注")),
                S("迦梨陀娑", "迦梨陀娑", "诗", 40, W("沙恭达罗")));

            AddSchool(list, AW3SchoolId.IndArthashastra, A(94, 92, 82, 95),
                V("印度", "天竺", "摩揭陀"),
                V(AW3DebateTopicId.Diplomacy, AW3DebateTopicId.War, AW3DebateTopicId.Order, AW3DebateTopicId.Commerce),
                S("考底利耶", "考底利耶", "相", 44, W("政事论")),
                S("阿育王", "孔雀", "阿育", 40, W("法敕碑铭")),
                S("毗湿奴沙曼", "沙曼", "毗湿奴", 46, W("五卷书")),
                S("迦曼陀迦", "迦曼陀迦", "谋", 42, W("治术精华")));

            AddSchool(list, AW3SchoolId.IndAyurveda, A(88, 76, 30, 99),
                V("印度", "天竺", "青藏"),
                V(AW3DebateTopicId.Medicine, AW3DebateTopicId.Epidemic, AW3DebateTopicId.Technology, AW3DebateTopicId.Livelihood),
                S("妙闻", "妙闻", "医", 44, W("妙闻集")),
                S("阿耶波多", "阿耶波多", "算", 36, W("阿耶波多历数书")),
                S("婆罗摩笈多", "婆罗摩笈多", "算", 40, W("婆罗摩历算书")),
                S("婆什迦罗", "婆什迦罗", "算", 42, W("莉拉瓦蒂")));

            // ---------- 东亚海东圈 (EastAsiaRim — 3 × 4 = 12 masters) ----------
            AddSchool(list, AW3SchoolId.EaKokugaku, A(86, 88, 42, 94),
                V("日本", "大和", "海东"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Institutions, AW3DebateTopicId.Peace, AW3DebateTopicId.Livelihood),
                S("圣德太子", "圣德", "厩户", 36, W("十七条宪法", "三经义疏")),
                S("菅原道真", "菅原", "道真", 42, W("类聚国史")),
                S("紫式部", "藤原", "香子", 36, W("源氏物语")),
                S("本居宣长", "本居", "宣长", 44, W("古事记传")));

            AddSchool(list, AW3SchoolId.EaBushido, A(74, 70, 97, 86),
                V("日本", "大和"),
                V(AW3DebateTopicId.War, AW3DebateTopicId.Defense, AW3DebateTopicId.Order, AW3DebateTopicId.Aggression),
                S("源义经", "源", "义经", 30, W("兵法秘传")),
                S("楠木正成", "楠木", "正成", 38, W("兵法遗训")),
                S("宫本武藏", "宫本", "武藏", 42, W("五轮书")),
                S("山鹿素行", "山鹿", "素行", 40, W("武教全书")));

            AddSchool(list, AW3SchoolId.EaBanner, A(90, 84, 80, 90),
                V("女真", "满洲", "大金", "大清"),
                V(AW3DebateTopicId.Institutions, AW3DebateTopicId.War, AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy),
                S("完颜希尹", "完颜", "希尹", 40, W("女真大字考")),
                S("努尔哈赤", "爱新觉罗", "努尔哈赤", 42, W("八旗军制录")),
                S("范文程", "范", "文程", 40, W("经世奏议")),
                S("额尔德尼", "纳喇", "额尔德尼", 38, W("满文实录")));

            // ---------- 草原游牧圈 (Steppe — 3 × 4 = 12 masters) ----------
            AddSchool(list, AW3SchoolId.StpTengri, A(80, 86, 78, 86),
                V("游牧", "草原", "匈奴", "突厥", "蒙古"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Livelihood, AW3DebateTopicId.War),
                S("冒顿", "挛鞮", "冒顿", 38, W("鸣镝军令")),
                S("暾欲谷", "阿史德", "暾欲谷", 46, W("暾欲谷碑铭")),
                S("阔阔出", "晃豁坛", "阔阔出", 42, W("长生天谕")),
                S("丘处机", "丘", "处机", 50, W("长春真人西游记")));

            AddSchool(list, AW3SchoolId.StpYassa, A(88, 80, 96, 90),
                V("游牧", "草原", "蒙古", "汗国"),
                V(AW3DebateTopicId.War, AW3DebateTopicId.Aggression, AW3DebateTopicId.Order, AW3DebateTopicId.Institutions),
                S("失吉忽秃忽", "塔塔儿", "忽秃忽", 40, W("青册法典")),
                S("耶律楚材", "耶律", "楚材", 42, W("湛然居士集", "西游录")),
                S("速不台", "兀良合", "速不台", 42, W("西征兵略")),
                S("拔都", "孛儿只斤", "拔都", 38, W("驿站通令")));

            AddSchool(list, AW3SchoolId.StpSilk, A(88, 94, 48, 94),
                V("游牧", "草原", "回鹘", "汗国"),
                V(AW3DebateTopicId.Commerce, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Technology, AW3DebateTopicId.Peace),
                S("马合木·喀什噶里", "喀什噶里", "马合木", 42, W("突厥语大词典")),
                S("玉素甫", "玉素甫", "贤", 44, W("福乐智慧")),
                S("志费尼", "志费尼", "史", 40, W("世界征服者史")),
                S("拉施特", "拉施特", "相", 44, W("史集")));

            // ---------- 大地远洋圈 (AmericasAfrica — 3 × 4 = 12 masters) ----------
            AddSchool(list, AW3SchoolId.AaSunCalendar, A(90, 82, 62, 95),
                V("阿兹特克", "奥吉布瓦", "太阳"),
                V(AW3DebateTopicId.Technology, AW3DebateTopicId.Livelihood, AW3DebateTopicId.Famine, AW3DebateTopicId.Order),
                S("内萨瓦尔科约特尔", "特斯科科", "贤王", 40, W("特斯科科法典")),
                S("特拉卡埃莱尔", "特拉卡", "大祭司", 44, W("历祭新制")),
                S("帕查库蒂", "印加", "帕查库蒂", 42, W("太阳政制录")),
                S("奇兰·巴兰", "巴兰", "奇兰", 46, W("玛雅历记")));

            AddSchool(list, AW3SchoolId.AaOralGriot, A(86, 92, 68, 92),
                V("班图", "祖鲁", "斯瓦希里", "马里"),
                V(AW3DebateTopicId.Order, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Commerce, AW3DebateTopicId.Institutions),
                S("松迪亚塔", "凯塔", "松迪亚塔", 38, W("库鲁坎富加宪章")),
                S("曼萨·穆萨", "穆萨", "曼萨", 42, W("桑科雷藏书录")),
                S("阿赫迈德·巴巴", "巴巴", "阿赫迈德", 44, W("西苏丹学者传")),
                S("恰卡", "祖鲁", "恰卡", 36, W("牛角阵兵法")));

            AddSchool(list, AW3SchoolId.AaMonsoon, A(88, 90, 52, 94),
                V("斯瓦希里", "班图", "基尔瓦"),
                V(AW3DebateTopicId.Commerce, AW3DebateTopicId.Technology, AW3DebateTopicId.Diplomacy, AW3DebateTopicId.Livelihood),
                S("苏莱曼·马赫里", "马赫里", "苏莱曼", 42, W("印度洋航海志")),
                S("伊本·马吉德", "马吉德", "伊本", 44, W("航海原则书")),
                S("哈桑·基尔瓦", "基尔瓦", "哈桑", 40, W("东非互市志")),
                S("图帕亚", "图帕亚", "领航", 40, W("星辰海图")));

            return list.ToArray();
        }

        static void AddSchool(
            List<AW3HistoricalMasterDefinition> target,
            string schoolId, AW3AbilityProfile abilities,
            string[] states, string[] topics,
            params MasterSeed[] seeds)
        {
            for (int i = 0; i < seeds.Length; i++)
            {
                var seed = seeds[i];
                int order = i + 1;
                target.Add(new AW3HistoricalMasterDefinition(
                    target.Count,
                    "aw_master_" + schoolId + "_" + order.ToString("00"),
                    seed.CanonicalName,
                    seed.Surname,
                    seed.GivenName,
                    seed.Aliases,
                    schoolId,
                    order,
                    WaveForOrder(order),
                    seed.Age,
                    states,
                    topics,
                    seed.Works,
                    abilities));
            }
        }

        public static int WaveForOrder(int order)
        {
            switch (order)
            {
                case 1: return 1;
                case 2: return 2;
                case 3:
                case 4: return 3;
                case 5: return 4;
                case 6: return 5;
                default: return 0;
            }
        }

        static AW3AbilityProfile A(float s, float d, float w, float i) => new AW3AbilityProfile(s, d, w, i);
        static string[] V(params string[] values) => values;
        static string[] W(params string[] values) => values;
        static MasterSeed S(string name, string surname, string given, int age, string[] works, params string[] aliases) =>
            new MasterSeed(name, surname, given, age, works, aliases);

        static Dictionary<string, AW3SchoolDefinition> BuildSchoolIndex(AW3SchoolDefinition[] defs)
        {
            var dict = new Dictionary<string, AW3SchoolDefinition>(defs.Length, StringComparer.Ordinal);
            for (int i = 0; i < defs.Length; i++) dict[defs[i].Id] = defs[i];
            return dict;
        }

        static Dictionary<AW3CivCircle, AW3SchoolDefinition[]> BuildSchoolsByCiv(AW3SchoolDefinition[] defs)
        {
            var tmp = new Dictionary<AW3CivCircle, List<AW3SchoolDefinition>>();
            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];
                if (!tmp.TryGetValue(d.OriginCivCircle, out var list))
                    tmp[d.OriginCivCircle] = list = new List<AW3SchoolDefinition>();
                list.Add(d);
            }
            var res = new Dictionary<AW3CivCircle, AW3SchoolDefinition[]>(tmp.Count);
            foreach (var kv in tmp) res[kv.Key] = kv.Value.ToArray();
            return res;
        }

        static Dictionary<string, AW3HistoricalMasterDefinition> BuildMasterIndex(AW3HistoricalMasterDefinition[] defs)
        {
            var dict = new Dictionary<string, AW3HistoricalMasterDefinition>(defs.Length, StringComparer.Ordinal);
            for (int i = 0; i < defs.Length; i++) dict[defs[i].Id] = defs[i];
            return dict;
        }

        static Dictionary<string, AW3HistoricalMasterDefinition[]> BuildMastersBySchool(AW3HistoricalMasterDefinition[] defs)
        {
            var tmp = new Dictionary<string, List<AW3HistoricalMasterDefinition>>(StringComparer.Ordinal);
            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];
                if (!tmp.TryGetValue(d.SchoolId, out var list))
                    tmp[d.SchoolId] = list = new List<AW3HistoricalMasterDefinition>(6);
                list.Add(d);
            }
            var res = new Dictionary<string, AW3HistoricalMasterDefinition[]>(tmp.Count, StringComparer.Ordinal);
            foreach (var kv in tmp) res[kv.Key] = kv.Value.ToArray();
            return res;
        }

        readonly struct MasterSeed
        {
            public readonly string CanonicalName;
            public readonly string Surname;
            public readonly string GivenName;
            public readonly int Age;
            public readonly string[] Works;
            public readonly string[] Aliases;

            public MasterSeed(string name, string surname, string given, int age, string[] works, string[] aliases)
            {
                CanonicalName = name;
                Surname = surname;
                GivenName = given;
                Age = age;
                Works = works ?? Array.Empty<string>();
                Aliases = aliases ?? Array.Empty<string>();
            }
        }
    }
}
