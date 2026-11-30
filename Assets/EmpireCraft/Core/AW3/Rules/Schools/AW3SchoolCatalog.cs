using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Ported from monpai-lover/AncientWarfare3.0 (commit 7084d80d):
    //   - Code/core/court/CourtSchoolRegistry.cs (14 Hundred Schools + 7-axis policy directions)
    //   - Code/content/schools/HistoricalSchoolMasterRegistry.cs (84 canonical historical masters)
    // Pure C# 9, zero UnityEngine dependencies, zero mutable static caches.

    public static class AW3SchoolId
    {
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
        public readonly string Name;
        public readonly string ShortName;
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
            string[] coreTopics, string ideologyLinkName)
        {
            Id = id;
            Name = name;
            ShortName = shortName;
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
        static readonly AW3SchoolDefinition[] SchoolsArray = BuildSchools();
        static readonly Dictionary<string, AW3SchoolDefinition> SchoolById = BuildSchoolIndex(SchoolsArray);
        static readonly AW3HistoricalMasterDefinition[] MastersArray = BuildMasters();
        static readonly Dictionary<string, AW3HistoricalMasterDefinition> MasterById = BuildMasterIndex(MastersArray);
        static readonly Dictionary<string, AW3HistoricalMasterDefinition[]> MastersBySchool = BuildMastersBySchool(MastersArray);

        public static IReadOnlyList<AW3SchoolDefinition> Schools => SchoolsArray;
        public static IReadOnlyList<AW3HistoricalMasterDefinition> Masters => MastersArray;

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

        public static string FindSchoolByIdeologyName(string ideologyName)
        {
            if (string.IsNullOrWhiteSpace(ideologyName)) return null;
            for (int i = 0; i < SchoolsArray.Length; i++)
                if (string.Equals(SchoolsArray[i].IdeologyLinkName, ideologyName, StringComparison.OrdinalIgnoreCase))
                    return SchoolsArray[i].Id;
            return null;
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
                    "")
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
