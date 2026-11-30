using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{
    // Pure deterministic rules ported from monpai-lover/AncientWarfare3.0 (commit 7084d80d):
    //   - Code/core/schools/HistoricalSchoolRules.cs
    //   - Code/core/schools/HistoricalSchoolDebateRules.cs
    //   - Code/core/schools/HistoricalSchoolEliteEnrollmentRules.cs
    //   - Code/core/schools/HistoricalSchoolLectureRules.cs
    //   - Code/core/schools/SchoolGuestOfficeRules.cs
    //   - Code/core/schools/SchoolRosterRules.cs
    // Pure C# 9, zero UnityEngine / SQLite dependencies, deterministic tie-breakers everywhere.

    public readonly struct AW3HomeCityCandidate
    {
        public readonly int RealmId;
        public readonly int CityId;
        public readonly string RealmName;
        public readonly bool IsCapital;
        public readonly int Population;
        public readonly int ExistingMasterCount;

        public AW3HomeCityCandidate(int realmId, int cityId, string realmName, bool isCapital, int population, int existingMasterCount)
        {
            RealmId = realmId;
            CityId = cityId;
            RealmName = realmName ?? "";
            IsCapital = isCapital;
            Population = population;
            ExistingMasterCount = existingMasterCount;
        }
    }

    public readonly struct AW3TravelCandidate
    {
        public readonly int CityId;
        public readonly int RealmId;
        public readonly int Population;
        public readonly bool IsCapital;
        public readonly float SchoolUnderrepresentation; // 0..1
        public readonly int DebateRivals;
        public readonly bool ReceptiveRuler;
        public readonly bool OpenGuestSlot;
        public readonly bool AtWar;
        public readonly float Distance;

        public AW3TravelCandidate(
            int cityId, int realmId, int population, bool isCapital,
            float underrepresentation, int debateRivals, bool receptiveRuler,
            bool openGuestSlot, bool atWar, float distance)
        {
            CityId = cityId;
            RealmId = realmId;
            Population = population;
            IsCapital = isCapital;
            SchoolUnderrepresentation = underrepresentation;
            DebateRivals = debateRivals;
            ReceptiveRuler = receptiveRuler;
            OpenGuestSlot = openGuestSlot;
            AtWar = atWar;
            Distance = distance;
        }
    }

    public readonly struct AW3DebateSpeakerProfile
    {
        public readonly int PersonId;
        public readonly string SchoolId;
        public readonly float Reputation;   // 0..100
        public readonly float Intelligence; // 0..100 scaled
        public readonly float Diplomacy;    // 0..100 scaled
        public readonly float Warfare;      // 0..100 scaled
        public readonly float Stewardship;  // 0..100 scaled
        public readonly int DirectDisciples;
        public readonly int DebateWins;
        public readonly string[] PreferredTopics;

        public AW3DebateSpeakerProfile(
            int personId, string schoolId, float reputation,
            float intelligence, float diplomacy, float warfare, float stewardship,
            int directDisciples, int debateWins, string[] preferredTopics)
        {
            PersonId = personId;
            SchoolId = schoolId ?? "";
            Reputation = reputation;
            Intelligence = intelligence;
            Diplomacy = diplomacy;
            Warfare = warfare;
            Stewardship = stewardship;
            DirectDisciples = directDisciples;
            DebateWins = debateWins;
            PreferredTopics = preferredTopics ?? Array.Empty<string>();
        }
    }

    public readonly struct AW3SuccessorCandidate
    {
        public readonly int PersonId;
        public readonly bool IsDirectDisciple;
        public readonly AW3SchoolStanding Standing;
        public readonly float Reputation;
        public readonly float Intelligence;
        public readonly int FollowerCount;
        public readonly int JoinedMonth;

        public AW3SuccessorCandidate(
            int personId, bool isDirectDisciple, AW3SchoolStanding standing,
            float reputation, float intelligence, int followerCount, int joinedMonth)
        {
            PersonId = personId;
            IsDirectDisciple = isDirectDisciple;
            Standing = standing;
            Reputation = reputation;
            Intelligence = intelligence;
            FollowerCount = followerCount;
            JoinedMonth = joinedMonth;
        }
    }

    public enum AW3ElitePriority : byte
    {
        Ruler = 0,
        CityLeader = 1,
        RoyalClan = 2,
        NobleClan = 3,
        AcademyCommoner = 4
    }

    public readonly struct AW3EliteCandidate
    {
        public readonly int RealmId;
        public readonly int PersonId;
        public readonly AW3ElitePriority Priority;
        public readonly int Age;
        public readonly float Score;

        public AW3EliteCandidate(int realmId, int personId, AW3ElitePriority priority, int age, float score)
        {
            RealmId = realmId;
            PersonId = personId;
            Priority = priority;
            Age = age;
            Score = score;
        }
    }

    public static class AW3SchoolRules
    {
        // Faithful AW3 tuning constants adapted cleanly to EmpireCraft's simulation cadence.
        public const int MaxDescentsPerEligibleYear = 2;
        public const int MaxAcademiesPerCity = 3;
        public const int MaxGuestMinistersPerRealm = 2;
        public const int TravelReturnCooldownYears = 12;
        public const int CanonicalLectureCooldownYears = 2;
        public const int LaterLectureCooldownYears = 4;
        public const int MaxWorldLecturesPerYear = 10;
        public const int MaxWorldDebatesPerYear = 4;
        public const int MaxEliteJoinsPerRealmPerYear = 4;
        public const int MaxCommonerAdmissionsPerAcademyYear = 1;
        public const int MinGuestTermYears = 5;
        public const int MaxGuestTermYears = 12;

        public const double MaxDebateScore = 200d;
        public const double DebateDrawMargin = 0.5d;
        public const double DebateDecisiveMargin = 28d;

        // Wave opening eligible years: Wave 1 opens right away (year 1) so Spring & Autumn
        // Hundred Schools come alive quickly, then Waves 2..5 unfold over a century.
        public static int WaveOpeningYear(int wave)
        {
            switch (wave)
            {
                case 1: return 1;
                case 2: return 15;
                case 3: return 35;
                case 4: return 65;
                case 5: return 100;
                default: return int.MaxValue;
            }
        }

        // Convert EmpireCraft 1..20 talent into AW3 0..100 scale.
        public static float ScaleTalentTo100(int ecTalent) => Math.Max(0f, Math.Min(100f, ecTalent * 5f));

        // Convert AW3 0..100 ability profile into EmpireCraft 1..20 talent.
        public static int ScaleProfileToEcTalent(float aw3Ability) =>
            Math.Max(4, Math.Min(20, (int)Math.Round(aw3Ability * 0.2f)));

        public static List<AW3HistoricalMasterDefinition> SelectDueMasters(
            int eligibleYear,
            IReadOnlyDictionary<string, int> spawnedMasters,
            IReadOnlyDictionary<string, int> lastDescentYearBySchool,
            ISet<string> occupiedSchools,
            int limit = MaxDescentsPerEligibleYear,
            AW3CivCircle? filterCiv = null)
        {
            var result = new List<AW3HistoricalMasterDefinition>();
            if (eligibleYear <= 0 || limit <= 0) return result;
            int cap = Math.Min(MaxDescentsPerEligibleYear, limit);

            var poolSchools = filterCiv.HasValue
                ? AW3SchoolCatalog.GetSchoolsForCiv(filterCiv.Value)
                : AW3SchoolCatalog.Schools;

            var spawnedCountBySchool = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < poolSchools.Count; i++) spawnedCountBySchool[poolSchools[i].Id] = 0;
            if (spawnedMasters != null)
            {
                foreach (var kv in spawnedMasters)
                {
                    var def = AW3SchoolCatalog.FindMaster(kv.Key);
                    if (def != null && spawnedCountBySchool.ContainsKey(def.SchoolId))
                        spawnedCountBySchool[def.SchoolId]++;
                }
            }

            var nextCandidates = new List<AW3HistoricalMasterDefinition>();
            for (int si = 0; si < poolSchools.Count; si++)
            {
                var s = poolSchools[si];
                if (occupiedSchools != null && occupiedSchools.Contains(s.Id)) continue;
                var roster = AW3SchoolCatalog.GetMastersForSchool(s.Id);
                AW3HistoricalMasterDefinition next = null;
                for (int i = 0; i < roster.Count; i++)
                {
                    var m = roster[i];
                    if (spawnedMasters != null && spawnedMasters.ContainsKey(m.Id)) continue;
                    next = m;
                    break;
                }
                if (next != null && eligibleYear >= WaveOpeningYear(next.Wave))
                    nextCandidates.Add(next);
            }

            var localCounts = new Dictionary<string, int>(spawnedCountBySchool, StringComparer.Ordinal);
            var localLastYears = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int si = 0; si < poolSchools.Count; si++)
            {
                var s = poolSchools[si];
                int ly = -1;
                if (lastDescentYearBySchool != null && lastDescentYearBySchool.TryGetValue(s.Id, out int v)) ly = v;
                localLastYears[s.Id] = ly;
            }

            while (result.Count < cap && nextCandidates.Count > 0)
            {
                nextCandidates.Sort((a, b) =>
                {
                    int c = localCounts[a.SchoolId].CompareTo(localCounts[b.SchoolId]);
                    if (c != 0) return c;
                    c = a.Wave.CompareTo(b.Wave);
                    if (c != 0) return c;
                    c = a.Order.CompareTo(b.Order);
                    if (c != 0) return c;
                    c = localLastYears[a.SchoolId].CompareTo(localLastYears[b.SchoolId]);
                    if (c != 0) return c;
                    return a.RegistryIndex.CompareTo(b.RegistryIndex);
                });
                var pick = nextCandidates[0];
                result.Add(pick);
                nextCandidates.RemoveAt(0);
                localCounts[pick.SchoolId]++;
                localLastYears[pick.SchoolId] = eligibleYear;
            }
            return result;
        }

        public static AW3HomeCityCandidate? SelectHomeCity(
            AW3HistoricalMasterDefinition master,
            IReadOnlyList<AW3HomeCityCandidate> candidates)
        {
            if (master == null || candidates == null || candidates.Count == 0) return null;
            var preferred = new List<(AW3HomeCityCandidate cand, int rank)>();
            for (int i = 0; i < candidates.Count; i++)
            {
                var cand = candidates[i];
                for (int j = 0; j < master.PreferredStates.Length; j++)
                {
                    if (StateNameMatches(master.PreferredStates[j], cand.RealmName))
                    {
                        preferred.Add((cand, j));
                        break;
                    }
                }
            }
            if (preferred.Count > 0)
            {
                preferred.Sort((a, b) =>
                {
                    int c = a.cand.ExistingMasterCount.CompareTo(b.cand.ExistingMasterCount);
                    if (c != 0) return c;
                    c = a.rank.CompareTo(b.rank);
                    if (c != 0) return c;
                    c = b.cand.IsCapital.CompareTo(a.cand.IsCapital);
                    if (c != 0) return c;
                    c = b.cand.Population.CompareTo(a.cand.Population);
                    if (c != 0) return c;
                    c = a.cand.RealmId.CompareTo(b.cand.RealmId);
                    return c != 0 ? c : a.cand.CityId.CompareTo(b.cand.CityId);
                });
                return preferred[0].cand;
            }
            var pool = new List<AW3HomeCityCandidate>(candidates);
            pool.Sort((a, b) =>
            {
                int c = a.ExistingMasterCount.CompareTo(b.ExistingMasterCount);
                if (c != 0) return c;
                c = b.IsCapital.CompareTo(a.IsCapital);
                if (c != 0) return c;
                c = b.Population.CompareTo(a.Population);
                if (c != 0) return c;
                c = a.RealmId.CompareTo(b.RealmId);
                return c != 0 ? c : a.CityId.CompareTo(b.CityId);
            });
            return pool[0];
        }

        public static bool StateNameMatches(string preferred, string actual)
        {
            string a = NormalizeStateName(preferred);
            string b = NormalizeStateName(actual);
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(a, b, StringComparison.Ordinal) ||
                   b.IndexOf(a, StringComparison.Ordinal) >= 0;
        }

        static string NormalizeStateName(string name)
        {
            string v = (name ?? "").Trim();
            string[] suffixes = { "共和国", "帝国", "王国", "义军", "朝", "国" };
            for (int i = 0; i < suffixes.Length; i++)
            {
                string s = suffixes[i];
                if (v.Length > s.Length && v.EndsWith(s, StringComparison.Ordinal))
                    return v.Substring(0, v.Length - s.Length);
            }
            if (v.Length > 1 && v[0] == '大') return v.Substring(1);
            return v;
        }

        public static int TravelMonths(float distance, AW3TravelTransportMode mode)
        {
            float speed = mode switch
            {
                AW3TravelTransportMode.OceanShip => 7.5f,
                AW3TravelTransportMode.SteppeHorse => 6.5f,
                AW3TravelTransportMode.Carriage => 5.5f,
                AW3TravelTransportMode.RiverBoat => 5f,
                AW3TravelTransportMode.CamelCaravan => 4.5f,
                _ => 3.5f
            };
            return Math.Max(2, Math.Min(24, 1 + (int)Math.Ceiling(distance / speed)));
        }

        // Ported from AW3 HistoricalSchoolRules.ScoreTravelDestination.
        public static float ScoreTravelDestination(
            int residenceCityId, int previousCityId, int lastTravelYear, int currentYear,
            AW3TravelCandidate candidate)
        {
            if (candidate.CityId < 0 || candidate.CityId == residenceCityId)
                return float.NegativeInfinity;
            if (candidate.CityId == previousCityId && lastTravelYear >= 0 &&
                currentYear - lastTravelYear < TravelReturnCooldownYears)
                return float.NegativeInfinity;

            float score = Math.Min(20f, (float)Math.Sqrt(Math.Max(0, candidate.Population)));
            if (candidate.IsCapital) score += 10f;
            score += Bound01(candidate.SchoolUnderrepresentation) * 25f;
            score += Math.Min(12f, Math.Max(0, candidate.DebateRivals) * 3f);
            if (candidate.ReceptiveRuler) score += 8f;
            if (candidate.OpenGuestSlot) score += 7f;
            if (candidate.AtWar) score -= 22f;
            score -= Math.Min(15f, Math.Max(0f, candidate.Distance) * 0.25f);
            return score;
        }

        public static AW3TravelCandidate? SelectTravelDestination(
            int personId, int residenceCityId, int previousCityId, int lastTravelYear, int currentYear,
            IReadOnlyList<AW3TravelCandidate> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;
            AW3TravelCandidate? best = null;
            float bestScore = 0f;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                float score = ScoreTravelDestination(residenceCityId, previousCityId, lastTravelYear, currentYear, c);
                if (float.IsNegativeInfinity(score) || score <= 0f) continue;
                // Add small deterministic hash jitter (±2.0) so scholars fan out across capitals cleanly.
                float jitter = (float)(StableHash01(personId, c.CityId, currentYear) * 4.0 - 2.0);
                float total = score + jitter;
                if (!best.HasValue || total > bestScore || (Math.Abs(total - bestScore) < 1e-4f && c.CityId < best.Value.CityId))
                {
                    best = c;
                    bestScore = total;
                }
            }
            return best;
        }

        // Ported from AW3 SchoolLineageService.SelectSuccessor / HistoricalSchoolRules.SelectLineageSuccessor.
        public static int SelectMasterSuccessor(IReadOnlyList<AW3SuccessorCandidate> candidates)
        {
            if (candidates == null || candidates.Count == 0) return -1;
            var best = candidates[0];
            for (int i = 1; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (IsBetterSuccessor(c, best)) best = c;
            }
            return best.PersonId;
        }

        static bool IsBetterSuccessor(AW3SuccessorCandidate a, AW3SuccessorCandidate b)
        {
            if (a.IsDirectDisciple != b.IsDirectDisciple) return a.IsDirectDisciple;
            if (a.Standing != b.Standing) return a.Standing > b.Standing;
            float scoreA = a.Reputation * 0.55f + a.Intelligence * 0.30f + Math.Min(25, a.FollowerCount * 3);
            float scoreB = b.Reputation * 0.55f + b.Intelligence * 0.30f + Math.Min(25, b.FollowerCount * 3);
            if (Math.Abs(scoreA - scoreB) > 0.01f) return scoreA > scoreB;
            if (a.JoinedMonth != b.JoinedMonth) return a.JoinedMonth < b.JoinedMonth;
            return a.PersonId < b.PersonId;
        }

        // Ported from AW3 HistoricalSchoolEliteEnrollmentRules.SelectCandidates.
        public static List<AW3EliteCandidate> SelectEliteCandidates(
            IReadOnlyList<AW3EliteCandidate> pool,
            int maxJoinsPerRealm = MaxEliteJoinsPerRealmPerYear)
        {
            var result = new List<AW3EliteCandidate>();
            if (pool == null || pool.Count == 0 || maxJoinsPerRealm <= 0) return result;
            var list = new List<AW3EliteCandidate>(pool);
            list.Sort((a, b) =>
            {
                int c = a.Priority.CompareTo(b.Priority);
                if (c != 0) return c;
                c = b.Score.CompareTo(a.Score);
                if (c != 0) return c;
                c = a.Age.CompareTo(b.Age);
                return c != 0 ? c : a.PersonId.CompareTo(b.PersonId);
            });
            for (int i = 0; i < list.Count && result.Count < maxJoinsPerRealm; i++)
                result.Add(list[i]);
            return result;
        }

        // Ported from AW3 HistoricalSchoolDebateRules.SelectTopic.
        public static string SelectDebateTopic(string firstSchoolId, string secondSchoolId, int salt)
        {
            var s1 = AW3SchoolCatalog.FindSchool(firstSchoolId);
            var s2 = AW3SchoolCatalog.FindSchool(secondSchoolId);
            if (s1 == null || s2 == null || string.Equals(s1.Id, s2.Id, StringComparison.Ordinal))
                return AW3DebateTopicId.Order;

            var shared = new List<string>();
            for (int i = 0; i < s1.CoreTopics.Length; i++)
            {
                string t = s1.CoreTopics[i];
                for (int j = 0; j < s2.CoreTopics.Length; j++)
                {
                    if (string.Equals(t, s2.CoreTopics[j], StringComparison.Ordinal))
                    {
                        shared.Add(t);
                        break;
                    }
                }
            }
            if (shared.Count > 0)
                return shared[Math.Abs(salt) % shared.Count];

            // Fallback: pick from union deterministically.
            int total = s1.CoreTopics.Length + s2.CoreTopics.Length;
            if (total == 0) return AW3DebateTopicId.Institutions;
            int idx = Math.Abs(salt) % total;
            return idx < s1.CoreTopics.Length ? s1.CoreTopics[idx] : s2.CoreTopics[idx - s1.CoreTopics.Length];
        }

        // Ported directly from AW3 HistoricalSchoolDebateRules.Score.
        public static double ScoreDebateSpeaker(
            AW3DebateSpeakerProfile speaker,
            string topicId,
            AW3CitySchoolLedger ledger,
            double deterministicJitter01)
        {
            double topicAbility = TopicAbility(speaker, topicId);
            double otherAbility = (speaker.Diplomacy + speaker.Intelligence + speaker.Warfare + speaker.Stewardship) * 0.25d;
            bool expert = false;
            if (speaker.PreferredTopics != null)
            {
                for (int i = 0; i < speaker.PreferredTopics.Length; i++)
                    if (string.Equals(speaker.PreferredTopics[i], topicId, StringComparison.Ordinal))
                    { expert = true; break; }
            }
            double expertise = expert ? 10d : 0d;
            double disciples = Math.Min(20, Math.Max(0, speaker.DirectDisciples));
            double wins = Math.Min(20, Math.Max(0, speaker.DebateWins));
            double tradition = ledger != null ? Bound01(ledger.Tradition) : 0d;
            double presence = ledger != null ? Bound01(ledger.ActivePresence) : 0d;
            double momentum = ledger != null ? Bound01(ledger.Momentum) : 0d;

            // Faithful AW3 formula + small bounded deterministic rhetoric variance (±6 pts).
            double variance = (Math.Max(0d, Math.Min(1d, deterministicJitter01)) - 0.5d) * 12d;
            double val = speaker.Reputation * 0.22d +
                         speaker.Intelligence * 0.23d +
                         topicAbility * 0.25d +
                         otherAbility * 0.10d +
                         expertise +
                         disciples +
                         wins +
                         tradition * 5d +
                         presence * 5d +
                         momentum * 10d +
                         variance;
            return Math.Max(0d, Math.Min(MaxDebateScore, val));
        }

        public static AW3DebateOutcome ResolveDebateOutcome(double firstScore, double secondScore)
        {
            double diff = firstScore - secondScore;
            if (Math.Abs(diff) <= DebateDrawMargin) return AW3DebateOutcome.Draw;
            if (diff > 0d)
                return diff >= DebateDecisiveMargin ? AW3DebateOutcome.DecisiveFirstWin : AW3DebateOutcome.NarrowFirstWin;
            return diff <= -DebateDecisiveMargin ? AW3DebateOutcome.DecisiveSecondWin : AW3DebateOutcome.NarrowSecondWin;
        }

        public static (float tradition, float active, float momentum, float reputation, float schoolPrestige) DebateDeltas(
            AW3DebateOutcome outcome, bool isFirst)
        {
            if (outcome == AW3DebateOutcome.Draw)
                return (0.02f, 0.015f, 0.01f, 0.5f, 0.5f);

            bool firstWon = outcome == AW3DebateOutcome.NarrowFirstWin || outcome == AW3DebateOutcome.DecisiveFirstWin;
            bool won = isFirst ? firstWon : !firstWon;
            bool decisive = outcome == AW3DebateOutcome.DecisiveFirstWin || outcome == AW3DebateOutcome.DecisiveSecondWin;
            if (won)
                return decisive
                    ? (0.025f, 0.10f, 0.16f, 3.5f, 4.5f)
                    : (0.012f, 0.06f, 0.09f, 2.0f, 2.5f);
            return decisive
                ? (0.004f, -0.025f, -0.04f, -0.8f, -1.5f)
                : (0.005f, -0.015f, -0.025f, -0.3f, -0.7f);
        }

        // Ported from AW3 SchoolGuestOfficeRules.TermYears & ShouldRenew.
        public static int GuestTermYears(int personId, int hostRealmId, int year)
        {
            unchecked
            {
                long value = personId * 6364136223846793005L + hostRealmId * 1442695040888963407L + year * 31L;
                value ^= value >> 33;
                int span = MaxGuestTermYears - MinGuestTermYears + 1;
                int offset = (int)(Math.Abs(value == long.MinValue ? long.MaxValue : value) % span);
                return MinGuestTermYears + offset;
            }
        }

        public static bool ShouldRenewGuestTerm(float reputation, float hostReceptiveness, bool hostAlive, bool personAlive, int renewals)
        {
            if (!hostAlive || !personAlive || renewals >= 2) return false;
            float rep = Bound01(reputation / 100f);
            float rec = Bound01(hostReceptiveness);
            return rep * 0.65f + rec * 0.35f >= 0.60f;
        }

        // Annual influence ledger decay (Tradition slow, ActivePresence medium, Momentum fast).
        public static void DecayLedger(AW3CitySchoolLedger ledger, bool hasLocalAcademy, float orthodoxyMultiplier)
        {
            if (ledger == null) return;
            float mult = Math.Max(0.4f, Math.Min(2.0f, orthodoxyMultiplier));
            ledger.Tradition = Clamp01(ledger.Tradition * 0.965f + (hasLocalAcademy ? 0.015f * mult : 0f));
            ledger.ActivePresence = Clamp01(ledger.ActivePresence * 0.88f + (hasLocalAcademy ? 0.045f * mult : 0f));
            ledger.Momentum = Clamp01(ledger.Momentum * 0.72f);
        }

        // Aggregate normalized school shares into 7-axis AI policy weights (AW3 CourtSchoolRegistry direction vectors).
        public static AW3PolicyWeights AggregatePolicyWeights(IReadOnlyDictionary<string, float> schoolShares)
        {
            if (schoolShares == null || schoolShares.Count == 0)
                return new AW3PolicyWeights(0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);

            float sum = 0f;
            float liv = 0f, war = 0f, agg = 0f, peace = 0f, ord = 0f, com = 0f, tech = 0f;
            foreach (var kv in schoolShares)
            {
                if (kv.Value <= 0f) continue;
                var def = AW3SchoolCatalog.FindSchool(kv.Key);
                if (def == null) continue;
                float w = kv.Value;
                sum += w;
                liv += def.Direction.Livelihood * w;
                war += def.Direction.War * w;
                agg += def.Direction.Aggression * w;
                peace += def.Direction.Peace * w;
                ord += def.Direction.Order * w;
                com += def.Direction.Commerce * w;
                tech += def.Direction.Technology * w;
            }
            if (sum <= 1e-5f)
                return new AW3PolicyWeights(0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);
            float inv = 1f / sum;
            return new AW3PolicyWeights(liv * inv, war * inv, agg * inv, peace * inv, ord * inv, com * inv, tech * inv);
        }

        // Cross-school policy similarity (0..1) across the 7 AW3 axes.
        public static float PolicySimilarity(AW3PolicyWeights a, AW3PolicyWeights b)
        {
            float diff =
                Math.Abs(a.Livelihood - b.Livelihood) +
                Math.Abs(a.War - b.War) +
                Math.Abs(a.Aggression - b.Aggression) +
                Math.Abs(a.Peace - b.Peace) +
                Math.Abs(a.Order - b.Order) +
                Math.Abs(a.Commerce - b.Commerce) +
                Math.Abs(a.Technology - b.Technology);
            return Clamp01(1f - diff / 7f);
        }

        public static AW3PolicyWeights BlendPolicyWeights(AW3PolicyWeights baseWeights, AW3PolicyWeights partner, float blendFraction)
        {
            float t = Clamp01(blendFraction);
            float k = 1f - t;
            return new AW3PolicyWeights(
                baseWeights.Livelihood * k + partner.Livelihood * t,
                baseWeights.War * k + partner.War * t,
                baseWeights.Aggression * k + partner.Aggression * t,
                baseWeights.Peace * k + partner.Peace * t,
                baseWeights.Order * k + partner.Order * t,
                baseWeights.Commerce * k + partner.Commerce * t,
                baseWeights.Technology * k + partner.Technology * t);
        }

        public static AW3SchoolInfluenceKind EvaluateInfluenceKind(
            AW3PolicyWeights source, AW3PolicyWeights target, bool fromDebate, AW3DebateOutcome? outcome = null)
        {
            float sim = PolicySimilarity(source, target);
            if (fromDebate && outcome.HasValue)
            {
                if (outcome.Value == AW3DebateOutcome.Draw && sim >= 0.62f)
                    return AW3SchoolInfluenceKind.Syncretism;
                if ((outcome.Value == AW3DebateOutcome.DecisiveFirstWin || outcome.Value == AW3DebateOutcome.DecisiveSecondWin) && sim < 0.62f)
                    return AW3SchoolInfluenceKind.Rivalry;
            }
            if (sim >= 0.72f) return AW3SchoolInfluenceKind.Syncretism;
            if (sim < 0.52f && fromDebate) return AW3SchoolInfluenceKind.Rivalry;
            return AW3SchoolInfluenceKind.Inspiration;
        }

        public static bool ShouldNaturallyAdoptForeignSchool(
            AW3CivCircle realmCiv, AW3CivCircle schoolCiv, float foreignShare,
            bool hasForeignGuest, bool hasSuzerainSchool, float schoolPrestige)
        {
            if (realmCiv == schoolCiv) return false;
            if (foreignShare >= 0.24f) return true;
            if (hasForeignGuest && foreignShare >= 0.14f && schoolPrestige >= 35f) return true;
            if (hasSuzerainSchool && foreignShare >= 0.12f) return true;
            return false;
        }

        public static string InfluenceKindName(AW3SchoolInfluenceKind kind)
        {
            switch (kind)
            {
                case AW3SchoolInfluenceKind.Syncretism: return "思想会通";
                case AW3SchoolInfluenceKind.Rivalry: return "论争激荡";
                default: return "启迪借鉴";
            }
        }

        public static string AdoptionSourceName(AW3AdoptionSource src)
        {
            switch (src)
            {
                case AW3AdoptionSource.GuestMinister: return "客卿引荐";
                case AW3AdoptionSource.RoyalDecree: return "诏令采纳";
                case AW3AdoptionSource.Suzerain: return "宗主文教";
                default: return "民间传入";
            }
        }

        static double TopicAbility(AW3DebateSpeakerProfile s, string topicId)
        {
            switch (topicId ?? "")
            {
                case AW3DebateTopicId.War:
                case AW3DebateTopicId.Defense:
                case AW3DebateTopicId.Aggression:
                    return s.Warfare;
                case AW3DebateTopicId.Peace:
                case AW3DebateTopicId.Diplomacy:
                    return s.Diplomacy;
                case AW3DebateTopicId.Livelihood:
                case AW3DebateTopicId.Famine:
                case AW3DebateTopicId.Commerce:
                    return s.Stewardship;
                case AW3DebateTopicId.Order:
                case AW3DebateTopicId.Institutions:
                    return (s.Intelligence + s.Stewardship) * 0.5d;
                case AW3DebateTopicId.Technology:
                case AW3DebateTopicId.Medicine:
                case AW3DebateTopicId.Epidemic:
                    return s.Intelligence;
                default:
                    return (s.Diplomacy + s.Intelligence + s.Warfare + s.Stewardship) * 0.25d;
            }
        }

        public static double StableHash01(int a, int b, int c)
        {
            unchecked
            {
                ulong h = (ulong)(uint)a * 0x9E3779B97F4A7C15UL ^
                          ((ulong)(uint)b * 0xBF58476D1CE4E5B9UL) ^
                          ((ulong)(uint)c * 0x94D049BB133111EBUL);
                h ^= h >> 30; h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27; h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (h >> 11) * (1.0 / 9007199254740992.0);
            }
        }

        public static float Bound01(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : Math.Max(0f, Math.Min(1f, v));
        public static float Clamp01(float v) => Bound01(v);
    }
}
