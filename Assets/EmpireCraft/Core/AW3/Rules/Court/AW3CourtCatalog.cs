using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Ported from monpai-lover/AncientWarfare3.0 (commit 7084d80d):
    //   - Code/core/court/OfficialCareerRankRules.cs (18-rank civil & 12-turn military merit ladder)
    //   - Code/core/court/CourtBureauRules.cs & LocalCourtOfficeRules.cs (Central & Local Civil/Military offices)
    //   - Code/core/lineage/RulerHouseholdRankRules.cs & RulerHouseholdRules.cs (Imperial/Royal Harem seats)
    // Pure C# 9, zero UnityEngine dependencies, zero mutable static caches.

    public enum AW3CareerTrack : byte
    {
        Civil = 0,
        Military = 1
    }

    public enum AW3ExamMode : byte
    {
        Tribute = 0,  // 诸侯贡举 (郡试 -> 国试 -> 贡士)
        Imperial = 1  // 帝国科举 (乡试 -> 会试 -> 殿试 -> 举人/贡士/进士)
    }

    public enum AW3ExamQualification : byte
    {
        None = 0,
        Juren = 1,   // 举人
        Gongshi = 2, // 贡士
        Jinshi = 3   // 进士
    }

    public enum AW3BureauKind : byte
    {
        CivilPrefecture = 0,    // 民州
        MilitaryCommandery = 1  // 军府
    }

    public enum AW3RealmCourtTier : byte
    {
        Lower = 0,
        Kingdom = 1,
        Empire = 2
    }

    public enum AW3HaremKind : byte
    {
        PrincipalWife = 0,
        Consort = 1
    }

    public enum AW3HaremCandidateClass : byte
    {
        Noble = 0,
        Commoner = 1
    }

    public sealed class AW3OfficeDefinition
    {
        public readonly string Id;
        public readonly string Title;
        public readonly AW3CareerTrack Track;
        public readonly int OfficeGrade; // 10=Core Central, 20=Ministerial, 30=Local Governor, 40=Local Deputy
        public readonly string PreferredSchoolId;
        public readonly bool IsCentral;

        public AW3OfficeDefinition(string id, string title, AW3CareerTrack track, int officeGrade, string preferredSchoolId, bool isCentral)
        {
            Id = id;
            Title = title;
            Track = track;
            OfficeGrade = officeGrade;
            PreferredSchoolId = preferredSchoolId ?? "";
            IsCentral = isCentral;
        }
    }

    public static class AW3CourtCatalog
    {
        // 18-step Nine-Rank civil scattered titles (从九品下..正一品), faithful to AW3 OfficialCareerRankRules.
        public static readonly string[] CivilNamedRanks =
        {
            "文林郎", "儒林郎", "承奉郎", "奉议郎",
            "朝散郎", "朝请郎", "朝议郎", "朝奉郎",
            "朝散大夫", "中散大夫", "中大夫", "正议大夫",
            "银青光禄大夫", "金紫光禄大夫", "光禄大夫", "特进",
            "开府仪同三司", "柱国太师"
        };

        // 12-turn military merit titles (武勋十二转), faithful to AW3 OfficialCareerRankRules.
        public static readonly string[] MilitaryMeritTurns =
        {
            "武骑尉", "云骑尉", "飞骑尉", "骁骑尉",
            "骑都尉", "上骑都尉", "轻车都尉", "上轻车都尉",
            "护军", "上护军", "柱国", "上柱国"
        };

        public static readonly string[] GradeLabels =
        {
            "未入流",
            "从九品", "正九品", "从八品", "正八品",
            "从七品", "正七品", "从六品", "正六品",
            "从五品", "正五品", "从四品", "正四品",
            "从三品", "正三品", "从二品", "正二品",
            "从一品", "正一品"
        };

        // 10 fixed Imperial Harem seat codes (1 Empress + 9 Consorts), ported verbatim from RulerHouseholdRankRules.
        public static readonly string[] ImperialSeatCodes =
        {
            "empress",
            "consort_de",
            "consort_li",
            "consort_zhuang",
            "consort_xian",
            "consort_hui",
            "consort_an",
            "consort_he",
            "consort_xi",
            "consort_kang"
        };

        public static readonly AW3OfficeDefinition[] CentralOffices =
        {
            new AW3OfficeDefinition("chancellor", "丞相", AW3CareerTrack.Civil, 10, AW3SchoolId.Ru, true),
            new AW3OfficeDefinition("marshal", "大司马", AW3CareerTrack.Military, 10, AW3SchoolId.Military, true),
            new AW3OfficeDefinition("censor", "御史大夫", AW3CareerTrack.Civil, 10, AW3SchoolId.Legalist, true),
            new AW3OfficeDefinition("hubu", "大司农", AW3CareerTrack.Civil, 20, AW3SchoolId.Agrarian, true),
            new AW3OfficeDefinition("libu", "太常卿", AW3CareerTrack.Civil, 20, AW3SchoolId.Historian, true),
            new AW3OfficeDefinition("gongbu", "将作大匠", AW3CareerTrack.Civil, 20, AW3SchoolId.Craftsman, true)
        };

        // Local Civil Prefecture (民州) 3-slot bureau.
        public static readonly AW3OfficeDefinition[] CivilBureauSlots =
        {
            new AW3OfficeDefinition("governor", "太守", AW3CareerTrack.Civil, 30, AW3SchoolId.Ru, false),
            new AW3OfficeDefinition("granary_officer", "仓曹掾", AW3CareerTrack.Civil, 40, AW3SchoolId.Agrarian, false),
            new AW3OfficeDefinition("constable", "司理参军", AW3CareerTrack.Civil, 40, AW3SchoolId.Legalist, false)
        };

        // Local Military Commandery (军府) 3-slot bureau.
        public static readonly AW3OfficeDefinition[] MilitaryBureauSlots =
        {
            new AW3OfficeDefinition("commandant", "镇边都督", AW3CareerTrack.Military, 30, AW3SchoolId.Military, false),
            new AW3OfficeDefinition("military_adjutant", "军司马", AW3CareerTrack.Military, 40, AW3SchoolId.Legalist, false),
            new AW3OfficeDefinition("quartermaster", "行军粮曹", AW3CareerTrack.Civil, 40, AW3SchoolId.Agrarian, false)
        };

        public static readonly string[] NobleRankNames =
        {
            "无爵", "关内侯", "县男", "县子", "县伯", "县侯", "县公", "国公", "郡王"
        };

        public static AW3OfficeDefinition FindOffice(string officeId)
        {
            if (string.IsNullOrEmpty(officeId)) return null;
            for (int i = 0; i < CentralOffices.Length; i++)
                if (string.Equals(CentralOffices[i].Id, officeId, StringComparison.Ordinal)) return CentralOffices[i];
            for (int i = 0; i < CivilBureauSlots.Length; i++)
                if (string.Equals(CivilBureauSlots[i].Id, officeId, StringComparison.Ordinal)) return CivilBureauSlots[i];
            for (int i = 0; i < MilitaryBureauSlots.Length; i++)
                if (string.Equals(MilitaryBureauSlots[i].Id, officeId, StringComparison.Ordinal)) return MilitaryBureauSlots[i];
            return null;
        }

        public static string QualificationName(AW3ExamQualification q)
        {
            switch (q)
            {
                case AW3ExamQualification.Juren: return "举人";
                case AW3ExamQualification.Gongshi: return "贡士";
                case AW3ExamQualification.Jinshi: return "进士";
                default: return "白身";
            }
        }

        public static string EvaluationGradeName(int grade)
        {
            switch (grade)
            {
                case 0: return "上上";
                case 1: return "上中";
                case 2: return "中平";
                case 3: return "中下";
                default: return "下考";
            }
        }

        public static string NobleRankName(int rank)
        {
            if (rank <= 0) return "";
            if (rank >= NobleRankNames.Length) return NobleRankNames[NobleRankNames.Length - 1];
            return NobleRankNames[rank];
        }

        public static string HaremSeatTitle(string seatCode, AW3RealmCourtTier tier, bool rulerIsFemale)
        {
            if (string.Equals(seatCode, "empress", StringComparison.Ordinal))
            {
                if (rulerIsFemale) return tier == AW3RealmCourtTier.Empire ? "皇夫" : "王夫";
                return tier == AW3RealmCourtTier.Empire ? "皇后" : tier == AW3RealmCourtTier.Kingdom ? "王后" : "正夫人";
            }
            if (tier == AW3RealmCourtTier.Lower)
                return string.Equals(seatCode, "consort_de", StringComparison.Ordinal) ? "侧夫人" : "孺人";
            switch (seatCode ?? "")
            {
                case "consort_de": return "德妃";
                case "consort_li": return "丽妃";
                case "consort_zhuang": return "庄妃";
                case "consort_xian": return "贤妃";
                case "consort_hui": return "惠妃";
                case "consort_an": return "安妃";
                case "consort_he": return "和妃";
                case "consort_xi": return "熙妃";
                case "consort_kang": return "康妃";
                default: return "嫔御";
            }
        }

        public static string SocialOriginName(string origin)
        {
            switch (origin ?? "")
            {
                case "noble": return "世家贵族";
                case "declined_noble": return "寒门旧族";
                default: return "布衣寒士";
            }
        }
    }
}
