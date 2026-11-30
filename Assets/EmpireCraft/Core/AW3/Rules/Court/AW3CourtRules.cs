using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{
    // Pure deterministic rules ported from monpai-lover/AncientWarfare3.0 (commit 7084d80d):
    //   - Code/core/court/OfficialCareerRankRules.cs
    //   - Code/core/court/CivilServiceExamRules.cs
    //   - Code/core/court/CourtBureauRules.cs & MilitaryGovernorateCreationRules.cs
    //   - Code/core/court/CourtMeritRewardRules.cs
    //   - Code/core/lineage/RulerHouseholdRankRules.cs, RulerHouseholdRules.cs & RulerHouseholdPregnancyRules.cs
    // Pure C# 9, zero UnityEngine dependencies, 100% deterministic.

    public readonly struct AW3ExamCandidateFacts
    {
        public readonly int PersonId;
        public readonly string SocialOrigin; // "noble", "declined_noble", "commoner"
        public readonly string SchoolId;
        public readonly int Education;       // 0..100
        public readonly int Knowledge;       // 0..100
        public readonly int AppliedAbility;  // 0..100
        public readonly int AgeFitness;      // 0..100

        public AW3ExamCandidateFacts(int personId, string socialOrigin, string schoolId, int education, int knowledge, int appliedAbility, int ageFitness)
        {
            PersonId = personId;
            SocialOrigin = socialOrigin ?? "commoner";
            SchoolId = schoolId ?? "";
            Education = Math.Max(0, Math.Min(100, education));
            Knowledge = Math.Max(0, Math.Min(100, knowledge));
            AppliedAbility = Math.Max(0, Math.Min(100, appliedAbility));
            AgeFitness = Math.Max(0, Math.Min(100, ageFitness));
        }
    }

    public static class AW3CourtRules
    {
        public const int MinimumRank = 1;
        public const int AutomaticRankCeiling = 16;
        public const int MaximumEntryRank = 14;
        public const int MaximumRank = 18;
        public const int ExamCycleYears = 3;
        public const int ExamPassMark = 58;
        public const int MeritEvaluationIntervalYears = 4;
        public const int MeritRewardCooldownYears = 12;
        public const int MinimumMeritRewardScore = 55;
        public const int BureauRefreshIntervalYears = 3;
        public const int MinConsortAge = 18;
        public const int MaxConsortEntryAge = 35;

        // ---------- Nine-Rank Official Career Rules ----------

        public static int ClampRank(int rank)
        {
            if (rank <= 0) return 0;
            return Math.Max(MinimumRank, Math.Min(MaximumRank, rank));
        }

        public static int MilitaryMeritTurn(int rank)
        {
            int r = ClampRank(rank);
            if (r <= 0) return 1;
            int turn = 1 + (r - 1) * 11 / 17;
            return Math.Max(1, Math.Min(AW3CourtCatalog.MilitaryMeritTurns.Length, turn));
        }

        public static string FormatRankGrade(int rank)
        {
            int r = ClampRank(rank);
            return AW3CourtCatalog.GradeLabels[r];
        }

        public static string FormatNamedRank(AW3CareerTrack track, int rank)
        {
            int r = ClampRank(rank);
            if (r <= 0) return "未入流";
            return track == AW3CareerTrack.Military
                ? AW3CourtCatalog.MilitaryMeritTurns[MilitaryMeritTurn(r) - 1]
                : AW3CourtCatalog.CivilNamedRanks[r - 1];
        }

        public static string FormatFullRankTitle(AW3CareerTrack track, int rank)
        {
            int r = ClampRank(rank);
            if (r <= 0) return "未入流";
            return FormatRankGrade(r) + " · " + FormatNamedRank(track, r);
        }

        public static int EntryRank(bool isCentralOrGovernor, bool isGuestOrJinshi, int age, bool royal, bool highPrestige, int bonus = 0)
        {
            int rank = isCentralOrGovernor ? 5 : isGuestOrJinshi ? 3 : 1;
            if (age >= 50) rank += 3;
            else if (age >= 40) rank += 2;
            else if (age >= 30) rank += 1;
            if (royal) rank += 3;
            if (highPrestige) rank += 2;
            rank += Math.Max(0, bonus);
            return Math.Max(MinimumRank, Math.Min(MaximumEntryRank, rank));
        }

        public static int MeritCapForGrade(int officeGrade)
        {
            if (officeGrade <= 10) return 9;
            if (officeGrade <= 20) return 6;
            if (officeGrade <= 30) return 3;
            return 1;
        }

        public static int TermLengthYears(int age, int lastEvaluation, int personId, int currentYear)
        {
            if (lastEvaluation == 0) return 3;
            int min = age >= 50 ? 3 : age >= 30 ? 4 : 5;
            int max = age >= 60 ? 4 : age >= 40 ? 5 : 6;
            int roll = StablePercent(personId, currentYear, age + lastEvaluation * 31);
            int len = min + roll % (max - min + 1);
            return lastEvaluation == 1 ? Math.Max(3, len - 1) : len;
        }

        // Ported from AW3 OfficialCareerRankRules.EvaluationGrade (0=上上, 1=上中, 2=中平, 3=中下, 4=下考).
        public static int EvaluationGrade(int mainTalent100, bool privileged, bool highRank, bool positiveCityGrowth, bool negativeCityGrowth, int rollPercent)
        {
            int upper, middle;
            if (privileged) { upper = 55; middle = 40; }
            else if (highRank) { upper = 40; middle = 50; }
            else if (mainTalent100 >= 70 || positiveCityGrowth) { upper = 28; middle = 58; }
            else if (mainTalent100 >= 45 && !negativeCityGrowth) { upper = 16; middle = 52; }
            else { upper = 4; middle = 34; }

            int roll = Math.Max(0, Math.Min(99, rollPercent));
            if (roll < upper) return mainTalent100 >= 75 ? 0 : 1;
            if (roll < upper + middle) return 2;
            return mainTalent100 < 45 || negativeCityGrowth ? 4 : 3;
        }

        public static int RankDeltaFromEvaluation(int evalGrade, bool privileged, int rollPercent)
        {
            if (evalGrade >= 4) return -2;
            if (evalGrade == 3) return -1;
            int roll = Math.Max(0, Math.Min(99, rollPercent));
            if (privileged) return roll < 20 ? 1 : roll < 70 ? 2 : 3;
            if (evalGrade == 0) return roll < 35 ? 1 : roll < 80 ? 2 : 3;
            if (evalGrade == 1) return roll < 70 ? 1 : 2;
            return 1;
        }

        public static int ApplyAutomaticRankChange(int currentRank, int delta)
        {
            int cur = ClampRank(currentRank);
            if (cur <= 0) return MinimumRank;
            if (cur >= AutomaticRankCeiling && delta >= 0) return cur;
            return Math.Max(MinimumRank, Math.Min(AutomaticRankCeiling, cur + delta));
        }

        // Ported from AW3 CourtMeritRewardRules.Score & TargetNobleRank.
        public static int MeritRewardScore(float civilMerit, int civilMeritCap, int militaryMerit)
        {
            int civil = 0;
            if (civilMeritCap > 0)
            {
                float ratio = Math.Max(0f, Math.Min(1f, civilMerit / civilMeritCap));
                civil = (int)Math.Round(ratio * 80f + Math.Min(10f, civilMeritCap) * 2f);
            }
            int mil = Math.Max(0, Math.Min(100, militaryMerit));
            int score = Math.Max(civil, mil);
            if (civil >= MinimumMeritRewardScore && mil >= MinimumMeritRewardScore)
                score = Math.Min(100, score + 5);
            return score;
        }

        public static int TargetNobleRank(int score, int currentNobleRank, AW3RealmCourtTier tier, bool isRoyal)
        {
            if (score < MinimumMeritRewardScore) return currentNobleRank;
            int earned = score >= 90 ? 6 : score >= 75 ? 4 : 2;
            int target = Math.Max(earned, currentNobleRank + 1);
            int realmCap = tier == AW3RealmCourtTier.Empire ? (isRoyal ? 8 : 7) : tier == AW3RealmCourtTier.Kingdom ? (isRoyal ? 6 : 5) : 3;
            return Math.Max(currentNobleRank, Math.Min(target, realmCap));
        }

        // ---------- Three-Stage Civil Service Examination Rules ----------

        public static AW3RealmCourtTier ResolveRealmTier(bool hasEmpireTitle, int cityCount)
        {
            if (hasEmpireTitle || cityCount >= 5) return AW3RealmCourtTier.Empire;
            if (cityCount >= 2) return AW3RealmCourtTier.Kingdom;
            return AW3RealmCourtTier.Lower;
        }

        public static AW3ExamMode ResolveExamMode(AW3RealmCourtTier tier, int cityCount)
        {
            return tier == AW3RealmCourtTier.Empire || cityCount >= 4
                ? AW3ExamMode.Imperial
                : AW3ExamMode.Tribute;
        }

        public static bool IsExamCycleYear(int year, int anchorYear)
        {
            return anchorYear >= 0 && year >= anchorYear && (year - anchorYear) % ExamCycleYears == 0;
        }

        public static int ExamAgeFitness(int age)
        {
            int safe = Math.Max(0, Math.Min(120, age));
            return Math.Max(0, 100 - Math.Abs(safe - 30) * 2);
        }

        public static int ExamStageScore(int knowledge, int stageAbility, int education, int jitter)
        {
            int k = Math.Max(0, Math.Min(100, knowledge));
            int a = Math.Max(0, Math.Min(100, stageAbility));
            int e = Math.Max(0, Math.Min(100, education));
            int j = Math.Max(-5, Math.Min(5, jitter));
            int s = (k * 5 + a * 3 + e * 2) / 10 + j;
            return Math.Max(0, Math.Min(100, s));
        }

        public static int ExamDeterministicJitter(long sessionId, int personId, int stage)
        {
            unchecked
            {
                ulong v = (ulong)sessionId * 11400714819323198485UL;
                v ^= (ulong)(uint)personId + 0x9E3779B97F4A7C15UL + (v << 6) + (v >> 2);
                v ^= (ulong)(stage + 1) * 0xBF58476D1CE4E5B9UL;
                v ^= v >> 30; v *= 0xBF58476D1CE4E5B9UL; v ^= v >> 27;
                return (int)(v % 11UL) - 5;
            }
        }

        // Ported from AW3 CivilServiceExamRules.AiRankingAdjustment (synergizes directly with Phase 1A dominant school!).
        public static int ExamAiRankingAdjustment(int rawScore, string candidateSchool, string dominantSchool, int rulerAbility100)
        {
            int ability = Math.Max(0, Math.Min(100, rulerAbility100));
            bool hasDom = !string.IsNullOrEmpty(dominantSchool);
            bool aligned = hasDom && string.Equals(candidateSchool, dominantSchool, StringComparison.Ordinal);
            int adj = 0;
            if (aligned) adj += ability >= 70 ? 1 : ability >= 40 ? 2 : 3;
            else if (hasDom) adj -= 1;
            if (ability >= 70)
            {
                if (rawScore >= 80) adj += 1;
                else if (rawScore < 65) adj -= 1;
            }
            return Math.Max(-3, Math.Min(3, adj));
        }

        // Guaranteed social-origin selection (noble + declined_noble + commoner), ported from CivilServiceExamRules.SelectCandidates.
        public static List<AW3ExamCandidateFacts> SelectExamCandidates(IReadOnlyList<AW3ExamCandidateFacts> pool, int limit)
        {
            var result = new List<AW3ExamCandidateFacts>();
            if (pool == null || pool.Count == 0 || limit <= 0) return result;
            var sorted = new List<AW3ExamCandidateFacts>(pool);
            sorted.Sort((a, b) =>
            {
                int c = b.Education.CompareTo(a.Education);
                if (c != 0) return c;
                c = b.Knowledge.CompareTo(a.Knowledge);
                if (c != 0) return c;
                c = b.AgeFitness.CompareTo(a.AgeFitness);
                return c != 0 ? c : a.PersonId.CompareTo(b.PersonId);
            });

            var chosen = new HashSet<int>();
            string[] origins = { "noble", "declined_noble", "commoner" };
            for (int o = 0; o < origins.Length && result.Count < limit; o++)
            {
                for (int i = 0; i < sorted.Count; i++)
                {
                    if (sorted[i].SocialOrigin == origins[o] && chosen.Add(sorted[i].PersonId))
                    {
                        result.Add(sorted[i]);
                        break;
                    }
                }
            }
            for (int i = 0; i < sorted.Count && result.Count < limit; i++)
            {
                if (chosen.Add(sorted[i].PersonId))
                    result.Add(sorted[i]);
            }
            return result;
        }

        // ---------- Civil Prefecture (民州) vs Military Commandery (军府) Rules ----------

        public static AW3BureauKind ClassifyCityBureau(bool isCapital, bool bordersForeignRealm, bool atWar, float warPolicyWeight, int cityIndex)
        {
            if (isCapital) return AW3BureauKind.CivilPrefecture;
            if (bordersForeignRealm && (atWar || warPolicyWeight >= 0.42f || cityIndex % 2 == 1))
                return AW3BureauKind.MilitaryCommandery;
            return AW3BureauKind.CivilPrefecture;
        }

        public static float BureauEfficiency(int totalSlots, int filledSlots, int schoolMatchedSlots)
        {
            if (totalSlots <= 0) return 30f;
            float baseEff = 30f + Math.Max(0f, filledSlots) / totalSlots * 58f;
            float matchBonus = Math.Max(0f, schoolMatchedSlots) / totalSlots * 12f;
            return Math.Max(0f, Math.Min(100f, baseEff + matchBonus));
        }

        // ---------- Imperial & Royal Harem Rules (RulerHouseholdRankRules & RulerHouseholdRules) ----------

        public static int ConsortCapacity(AW3RealmCourtTier tier)
        {
            switch (tier)
            {
                case AW3RealmCourtTier.Empire: return AW3CourtCatalog.ImperialSeatCodes.Length - 1; // 9 consorts + 1 empress
                case AW3RealmCourtTier.Kingdom: return 4;
                default: return 2;
            }
        }

        public static string NextEmptyHaremSeat(ISet<string> usedSeats, AW3HaremKind kind, AW3RealmCourtTier tier)
        {
            if (usedSeats == null) return "";
            if (kind == AW3HaremKind.PrincipalWife)
                return usedSeats.Contains("empress") ? "" : "empress";
            int cap = ConsortCapacity(tier);
            for (int i = 1; i <= cap && i < AW3CourtCatalog.ImperialSeatCodes.Length; i++)
            {
                string code = AW3CourtCatalog.ImperialSeatCodes[i];
                if (!usedSeats.Contains(code)) return code;
            }
            return "";
        }

        public static bool IsHaremCandidateEligible(AW3HaremCandidateClass cls, AW3HaremKind kind)
        {
            if (kind == AW3HaremKind.PrincipalWife) return cls == AW3HaremCandidateClass.Noble;
            return cls == AW3HaremCandidateClass.Noble || cls == AW3HaremCandidateClass.Commoner;
        }

        // Ported verbatim from RulerHouseholdRankRules.ConsortScore (attributes outrank noble status for consorts!).
        public static int ConsortScore(int attributeScore, int lineagePriority, bool noble)
        {
            int attr = Math.Max(0, Math.Min(10000, attributeScore));
            int lin = Math.Max(0, Math.Min(3, lineagePriority));
            return attr * 100 + (3 - lin) * 2 + (noble ? 1 : 0);
        }

        public static int StablePercent(int a, int b, int c)
        {
            unchecked
            {
                ulong h = (ulong)(uint)a * 6364136223846793005UL ^
                          ((ulong)(uint)b * 1442695040888963407UL) ^
                          ((ulong)(uint)c * 2685821657736338717UL);
                h ^= h >> 30; h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27; h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (int)(h % 100UL);
            }
        }
    }
}
