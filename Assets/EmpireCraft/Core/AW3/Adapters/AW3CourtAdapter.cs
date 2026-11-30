using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{
    // Runtime adapter for AW3 Phase 1B:
    //   1) Real Official Career History (九品十八阶 / 武勋十二转 + 考课晋秩 + 勋爵封赏)
    //   2) Three-Stage Civil Service Examinations (乡试/会试/殿试 or 郡试/国试 + 状元/榜眼/探花)
    //   3) Civil Prefecture (民州) vs Military Commandery (军府) Local Bureaus
    //   4) Imperial/Royal Harem (后宫位份, fixed seats, favor, legitimate vs consort births)
    // Strictly per-world (EmpireWorld.AW3.Court), zero static caches, gated by AW3FeatureGate.
    public static class AW3CourtAdapter
    {
        const uint StreamExam = 0xB301u;
        const uint StreamEval = 0xB302u;
        const uint StreamHarem = 0xB303u;
        const uint StreamBirth = 0xB304u;
        const uint StreamBureau = 0xB305u;

        public static void Month(EmpireWorld w)
        {
            if (w == null || w.AW3 == null || !AW3Systems.Enabled) return;
            var st = w.AW3.Court;
            if (!st.HasData) return;

            ReconcileDeathsAndSuccession(w, st);
            ApplyMonthlyBureauEffects(w, st);
            ProcessMonthlyHaremBirths(w, st);
        }

        public static void Year(EmpireWorld w)
        {
            if (w == null || w.AW3 == null || !AW3Systems.Enabled) return;
            var st = w.AW3.Court;
            if (st.LastProcessedYear == w.Year) return;

            var enabledRealms = CollectEnabledRealms(w);
            if (enabledRealms.Count == 0 && !st.HasData) return;

            st.LastProcessedYear = w.Year;
            if (enabledRealms.Count == 0)
            {
                ReconcileDeathsAndSuccession(w, st);
                return;
            }

            ReconcileDeathsAndSuccession(w, st);
            RunCivilServiceExams(w, st, enabledRealms);
            RunLocalBureaus(w, st, enabledRealms);
            RunCentralCourtStaffing(w, st, enabledRealms);
            RunCareerEvaluationsAndMerit(w, st, enabledRealms);
            RunImperialHarem(w, st, enabledRealms);
            RebuildSnapshots(w, st, enabledRealms);
            TrimHistory(st);
        }

        // ---------- Public Read-Only Queries (for UI & Nation Wiki Section 5) ----------

        public static AW3RealmCourtSnapshot GetRealmSnapshot(EmpireWorld w, int realmId)
        {
            if (w?.AW3?.Court == null || realmId < 0) return null;
            return w.AW3.Court.RealmSnapshots.TryGetValue(realmId, out var snap) ? snap : null;
        }

        public static List<AW3OfficialCareerRecord> GetRealmOfficials(EmpireWorld w, int realmId = -1, bool activeOnly = true)
        {
            var list = new List<AW3OfficialCareerRecord>();
            if (w?.AW3?.Court == null) return list;
            foreach (var kv in w.AW3.Court.Careers)
            {
                var c = kv.Value;
                if (c == null) continue;
                if (activeOnly && !c.Active) continue;
                if (realmId >= 0 && c.RealmId != realmId) continue;
                list.Add(c);
            }
            list.Sort((a, b) =>
            {
                bool aHasOff = !string.IsNullOrEmpty(a.CurrentOfficeId);
                bool bHasOff = !string.IsNullOrEmpty(b.CurrentOfficeId);
                if (aHasOff != bHasOff) return bHasOff.CompareTo(aHasOff);
                int cmp = b.Rank.CompareTo(a.Rank);
                if (cmp != 0) return cmp;
                cmp = b.CivilMerit.CompareTo(a.CivilMerit);
                return cmp != 0 ? cmp : a.PersonId.CompareTo(b.PersonId);
            });
            return list;
        }

        public static List<AW3CityBureauRecord> GetRealmBureaus(EmpireWorld w, int realmId = -1)
        {
            var list = new List<AW3CityBureauRecord>();
            if (w?.AW3?.Court == null) return list;
            foreach (var kv in w.AW3.Court.Bureaus)
            {
                var b = kv.Value;
                if (b == null) continue;
                var city = CityById(w, b.CityId);
                if (city == null || !city.Alive) continue;
                if (realmId >= 0 && b.RealmId != realmId) continue;
                list.Add(b);
            }
            list.Sort((a, b) =>
            {
                int cmp = b.Kind.CompareTo(a.Kind);
                if (cmp != 0) return cmp;
                cmp = b.Efficiency.CompareTo(a.Efficiency);
                return cmp != 0 ? cmp : a.CityId.CompareTo(b.CityId);
            });
            return list;
        }

        public static List<AW3ExamSessionRecord> GetExamSessions(EmpireWorld w, int realmId = -1, int limit = 40)
        {
            var list = new List<AW3ExamSessionRecord>();
            if (w?.AW3?.Court == null) return list;
            var src = w.AW3.Court.ExamSessions;
            for (int i = src.Count - 1; i >= 0 && list.Count < limit; i--)
            {
                var s = src[i];
                if (s == null) continue;
                if (realmId >= 0 && s.RealmId != realmId) continue;
                list.Add(s);
            }
            return list;
        }

        public static List<AW3HaremSeatRecord> GetHaremSeats(EmpireWorld w, int realmId = -1, bool activeOnly = false)
        {
            var list = new List<AW3HaremSeatRecord>();
            if (w?.AW3?.Court == null) return list;
            foreach (var s in w.AW3.Court.HaremSeats)
            {
                if (s == null) continue;
                if (activeOnly && !s.Active) continue;
                if (realmId >= 0 && s.RealmId != realmId) continue;
                list.Add(s);
            }
            list.Sort((a, b) =>
            {
                int cmp = b.Active.CompareTo(a.Active);
                if (cmp != 0) return cmp;
                int sa = Array.IndexOf(AW3CourtCatalog.ImperialSeatCodes, a.SeatCode ?? "");
                int sb = Array.IndexOf(AW3CourtCatalog.ImperialSeatCodes, b.SeatCode ?? "");
                if (sa < 0) sa = 99;
                if (sb < 0) sb = 99;
                cmp = sa.CompareTo(sb);
                return cmp != 0 ? cmp : a.RecordId.CompareTo(b.RecordId);
            });
            return list;
        }

        // ---------- Stage 0: Death & Ruler Succession Reconciliation ----------

        static void ReconcileDeathsAndSuccession(EmpireWorld w, AW3CourtWorldState st)
        {
            // Close careers of deceased officials cleanly (retaining permanent biography!).
            var deadIds = new List<int>();
            foreach (var kv in st.Careers)
            {
                var c = kv.Value;
                if (c == null || !c.Active) continue;
                var p = PersonById(w, c.PersonId);
                var r = RealmById(w, c.RealmId);
                if (p == null || !p.Alive)
                {
                    c.Active = false;
                    c.CurrentOfficeId = "";
                    c.CurrentOfficeTitle = "";
                    CloseActiveHistoryEntry(c, p != null && p.DeathMonth >= 0 ? w.StartYear + p.DeathMonth / 12 : w.Year, "卒于任所");
                    deadIds.Add(c.PersonId);
                }
                else if (r == null || !r.Alive)
                {
                    c.CurrentOfficeId = "";
                    c.CurrentOfficeTitle = "";
                    CloseActiveHistoryEntry(c, w.Year, "故国覆灭");
                }
                else
                {
                    // Refresh school linkage from Phase 1A dynamically.
                    if (w.AW3.Schools.Memberships.TryGetValue(p.Id, out var sm) && sm.Active)
                        c.SchoolId = sm.SchoolId;
                    c.PersonName = AW3SchoolAdapter.ScholarDisplayName(w, p.Id);
                }
            }

            // Clear dead holders from local bureau slots.
            foreach (var kv in st.Bureaus)
            {
                var b = kv.Value;
                if (b == null) continue;
                var city = CityById(w, b.CityId);
                if (city != null && city.Alive && city.Realm != null && city.Realm.Alive)
                {
                    b.RealmId = city.Realm.Id;
                    b.CityName = city.Name;
                }
                for (int i = 0; i < b.Slots.Count; i++)
                {
                    var slot = b.Slots[i];
                    if (slot.HolderPersonId < 0) continue;
                    var hp = PersonById(w, slot.HolderPersonId);
                    if (hp == null || !hp.Alive || (city != null && hp.Realm != city.Realm))
                    {
                        slot.HolderPersonId = -1;
                        slot.HolderName = "";
                        slot.HolderSchoolId = "";
                    }
                }
            }

            // Reconcile harem seats against living rulers & consorts.
            for (int i = 0; i < st.HaremSeats.Count; i++)
            {
                var s = st.HaremSeats[i];
                if (s == null || !s.Active) continue;
                var realm = RealmById(w, s.RealmId);
                var ruler = PersonById(w, s.RulerPersonId);
                var consort = PersonById(w, s.ConsortPersonId);
                if (realm == null || !realm.Alive)
                {
                    s.Active = false; s.EndedMonth = w.Month; s.EndReason = "王朝覆灭";
                }
                else if (ruler == null || !ruler.Alive || realm.Ruler != ruler)
                {
                    s.Active = false; s.EndedMonth = w.Month; s.EndReason = "先君更替";
                }
                else if (consort == null || !consort.Alive)
                {
                    s.Active = false; s.EndedMonth = w.Month; s.EndReason = "薨逝";
                }
            }
        }

        // ---------- Stage 1: Three-Stage Civil Service Examinations (三阶科举) ----------

        static void RunCivilServiceExams(EmpireWorld w, AW3CourtWorldState st, List<Realm> enabledRealms)
        {
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                if (realm.Capital == null || !realm.Capital.Alive) continue;

                if (!st.ExamAnchorYears.TryGetValue(realm.Id, out int anchor))
                {
                    // Stagger initial anchor across realms (years 0..2 offset) so exams run promptly and deterministically.
                    anchor = w.Year + (realm.Id % 2);
                    st.ExamAnchorYears[realm.Id] = anchor;
                }
                if (!AW3CourtRules.IsExamCycleYear(w.Year, anchor)) continue;

                var tier = ResolveTier(w, realm);
                var mode = AW3CourtRules.ResolveExamMode(tier, realm.Cities.Count);
                var schoolSnap = AW3SchoolAdapter.GetRealmSnapshot(w, realm.Id);
                string domSchool = schoolSnap != null ? schoolSnap.DominantSchoolId : "";

                // Gather eligible adult candidates in this realm (not reigning ruler, not holding high central office).
                var pool = new List<AW3ExamCandidateFacts>();
                for (int i = 0; i < w.Living.Count; i++)
                {
                    var p = w.Living[i];
                    if (p == null || !p.Alive || p.Realm != realm) continue;
                    if (p.IsRuler() || w.AgeOf(p) < Person.AdultAge) continue;
                    // Already Jinshi in this realm need not retake.
                    if (st.Careers.TryGetValue(p.Id, out var existing) &&
                        existing.Qualification == AW3ExamQualification.Jinshi &&
                        existing.QualificationRealmId == realm.Id)
                        continue;

                    string origin = (realm.RulingClan != null && p.Clan == realm.RulingClan) ? "noble"
                        : p.Clan != null ? "declined_noble" : "commoner";
                    string schoolId = "";
                    int education = 45;
                    if (w.AW3.Schools.Memberships.TryGetValue(p.Id, out var sm) && sm.Active)
                    {
                        schoolId = sm.SchoolId;
                        education = Math.Min(100, 62 + (int)(sm.Reputation * 0.38f));
                    }
                    else if (origin == "noble") education = 56;
                    int knowledge = (int)Math.Round(AW3SchoolRules.ScaleTalentTo100(p.Intelligence));
                    int applied = (int)Math.Round((AW3SchoolRules.ScaleTalentTo100(p.Stewardship) + AW3SchoolRules.ScaleTalentTo100(p.Diplomacy)) * 0.5f);
                    pool.Add(new AW3ExamCandidateFacts(p.Id, origin, schoolId, education, knowledge, applied, AW3CourtRules.ExamAgeFitness(w.AgeOf(p))));
                }

                // Guarantee at least 6 candidates per exam session by admitting up to 3 talented commoner examinees if realm roster is lean!
                int spawnCap = Math.Max(0, Math.Min(3, 6 - pool.Count));
                int livingInRealm = realm.People.Count;
                for (int s = 0; s < spawnCap && livingInRealm + s < 48; s++)
                {
                    var seat = realm.Cities[w.Pick(StreamExam, realm.Id * 17 + s, realm.Cities.Count, w.Year)] ?? realm.Capital;
                    string surname = Names.Surname(w, w.Year * 67 + realm.Id * 19 + s * 7, "Huaxia");
                    string given = Names.Given(w, Sex.Male, w.Year * 83 + realm.Id * 13 + s * 11, "Huaxia");
                    var clan = FindOrCreateClan(w, surname);
                    var scholar = WorldOps.Birth(w, given, Sex.Male, clan, seat, null, null, 22 + s * 3);
                    StampHuaxiaCulture(scholar, realm, seat);
                    scholar.Intelligence = Math.Min(20, Math.Max(13, scholar.Intelligence + 3));
                    scholar.Stewardship = Math.Min(20, Math.Max(11, scholar.Stewardship + 2));
                    scholar.Diplomacy = Math.Min(20, Math.Max(10, scholar.Diplomacy + 1));
                    string schoolId = !string.IsNullOrEmpty(domSchool) ? domSchool : AW3SchoolId.Ru;
                    pool.Add(new AW3ExamCandidateFacts(
                        scholar.Id, "commoner", schoolId, 68,
                        (int)Math.Round(AW3SchoolRules.ScaleTalentTo100(scholar.Intelligence)),
                        (int)Math.Round(AW3SchoolRules.ScaleTalentTo100(scholar.Stewardship)),
                        AW3CourtRules.ExamAgeFitness(w.AgeOf(scholar))));
                }

                var candidates = AW3CourtRules.SelectExamCandidates(pool, 24);
                if (candidates.Count == 0) continue;

                long sessionId = w.AW3.TakeId();
                int rulerAbility = realm.Ruler != null ? (int)Math.Round(AW3SchoolRules.ScaleTalentTo100(realm.Ruler.Intelligence)) : 60;

                // Stage 1: 乡试 (Imperial) or 郡试 (Tribute)
                var stage1Pass = new List<(AW3ExamCandidateFacts cand, int score)>();
                for (int i = 0; i < candidates.Count; i++)
                {
                    var c = candidates[i];
                    int jitter = AW3CourtRules.ExamDeterministicJitter(sessionId, c.PersonId, 1);
                    int score = AW3CourtRules.ExamStageScore(c.Knowledge, c.AppliedAbility, c.Education, jitter);
                    if (score >= AW3CourtRules.ExamPassMark)
                        stage1Pass.Add((c, score));
                }
                if (stage1Pass.Count == 0)
                {
                    // Ensure at least top 2 qualify when everyone was borderline.
                    for (int i = 0; i < Math.Min(2, candidates.Count); i++)
                        stage1Pass.Add((candidates[i], AW3CourtRules.ExamPassMark));
                }
                stage1Pass.Sort((a, b) => b.score.CompareTo(a.score) != 0 ? b.score.CompareTo(a.score) : a.cand.PersonId.CompareTo(b.cand.PersonId));
                int stage1Cap = Math.Max(3, Math.Min(stage1Pass.Count, Math.Max(6, realm.Cities.Count * 3)));
                if (stage1Pass.Count > stage1Cap) stage1Pass.RemoveRange(stage1Cap, stage1Pass.Count - stage1Cap);

                // Award Juren (举人) in Imperial mode to Stage 1 passers.
                if (mode == AW3ExamMode.Imperial)
                {
                    for (int i = 0; i < stage1Pass.Count; i++)
                        GrantExamQualification(w, st, realm, stage1Pass[i].cand, AW3ExamQualification.Juren, "");
                }

                // Stage 2: 会试 (Imperial only)
                var finalists = new List<(AW3ExamCandidateFacts cand, int rawScore, int finalScore)>();
                int stage2Count = 0;
                if (mode == AW3ExamMode.Imperial)
                {
                    var stage2Pass = new List<(AW3ExamCandidateFacts cand, int score)>();
                    for (int i = 0; i < stage1Pass.Count; i++)
                    {
                        var c = stage1Pass[i].cand;
                        int jitter = AW3CourtRules.ExamDeterministicJitter(sessionId, c.PersonId, 2);
                        int score = AW3CourtRules.ExamStageScore(c.Knowledge, c.AppliedAbility, c.Education, jitter);
                        if (score >= AW3CourtRules.ExamPassMark + 2 || stage2Pass.Count < 3)
                            stage2Pass.Add((c, score));
                    }
                    stage2Pass.Sort((a, b) => b.score.CompareTo(a.score) != 0 ? b.score.CompareTo(a.score) : a.cand.PersonId.CompareTo(b.cand.PersonId));
                    int stage2Cap = Math.Max(3, Math.Min(stage2Pass.Count, Math.Max(4, realm.Cities.Count * 2)));
                    if (stage2Pass.Count > stage2Cap) stage2Pass.RemoveRange(stage2Cap, stage2Pass.Count - stage2Cap);
                    stage2Count = stage2Pass.Count;

                    // Stage 3: 殿试 (Palace) with AI dominant-school adjustment!
                    for (int i = 0; i < stage2Pass.Count; i++)
                    {
                        var c = stage2Pass[i].cand;
                        int jitter = AW3CourtRules.ExamDeterministicJitter(sessionId, c.PersonId, 3);
                        int raw = AW3CourtRules.ExamStageScore(c.Knowledge, c.AppliedAbility, c.Education, jitter);
                        int adj = AW3CourtRules.ExamAiRankingAdjustment(raw, c.SchoolId, domSchool, rulerAbility);
                        finalists.Add((c, raw, Math.Max(0, Math.Min(100, raw + adj))));
                    }
                }
                else
                {
                    // Tribute mode Stage 2: 国试
                    int natCap = Math.Max(2, Math.Min(stage1Pass.Count, Math.Max(3, realm.Cities.Count + 1)));
                    for (int i = 0; i < natCap; i++)
                    {
                        var c = stage1Pass[i].cand;
                        int jitter = AW3CourtRules.ExamDeterministicJitter(sessionId, c.PersonId, 3);
                        int raw = AW3CourtRules.ExamStageScore(c.Knowledge, c.AppliedAbility, c.Education, jitter);
                        int adj = AW3CourtRules.ExamAiRankingAdjustment(raw, c.SchoolId, domSchool, rulerAbility);
                        finalists.Add((c, raw, Math.Max(0, Math.Min(100, raw + adj))));
                    }
                }

                finalists.Sort((a, b) =>
                {
                    int cmp = b.finalScore.CompareTo(a.finalScore);
                    if (cmp != 0) return cmp;
                    cmp = b.rawScore.CompareTo(a.rawScore);
                    return cmp != 0 ? cmp : a.cand.PersonId.CompareTo(b.cand.PersonId);
                });

                var finalQual = mode == AW3ExamMode.Imperial ? AW3ExamQualification.Jinshi : AW3ExamQualification.Gongshi;
                var topLaureates = new List<AW3ExamLaureate>();
                for (int i = 0; i < finalists.Count; i++)
                {
                    var f = finalists[i];
                    string honor = "";
                    if (mode == AW3ExamMode.Imperial)
                    {
                        if (i == 0) honor = "状元";
                        else if (i == 1) honor = "榜眼";
                        else if (i == 2) honor = "探花";
                    }
                    else if (i == 0) honor = "榜首";

                    GrantExamQualification(w, st, realm, f.cand, finalQual, honor);
                    var p = PersonById(w, f.cand.PersonId);
                    if (p != null) p.AddRenown(i == 0 ? 45 : i < 3 ? 28 : 14);

                    if (i < 5)
                    {
                        topLaureates.Add(new AW3ExamLaureate
                        {
                            Rank = i + 1,
                            PersonId = f.cand.PersonId,
                            PersonName = AW3SchoolAdapter.ScholarDisplayName(w, f.cand.PersonId),
                            SchoolId = f.cand.SchoolId,
                            SocialOrigin = f.cand.SocialOrigin,
                            RawScore = f.rawScore,
                            FinalScore = f.finalScore,
                            Qualification = finalQual,
                            HonorTitle = honor
                        });
                    }
                }

                string modeLabel = mode == AW3ExamMode.Imperial ? "殿试科举" : "诸侯贡举";
                string topNames = topLaureates.Count >= 3 && mode == AW3ExamMode.Imperial
                    ? $"状元{topLaureates[0].PersonName}、榜眼{topLaureates[1].PersonName}、探花{topLaureates[2].PersonName}"
                    : topLaureates.Count > 0 ? $"榜首{topLaureates[0].PersonName}" : "诸生及第";
                string summary = $"{realm.Name}{modeLabel}放榜：应试 {candidates.Count} 人，取{AW3CourtCatalog.QualificationName(finalQual)} {finalists.Count} 人（{topNames}）。";

                st.ExamSessions.Add(new AW3ExamSessionRecord
                {
                    SessionId = sessionId,
                    Year = w.Year,
                    Month = w.Month,
                    RealmId = realm.Id,
                    RealmName = realm.Name,
                    Mode = mode,
                    DominantSchoolId = domSchool,
                    ApplicantCount = candidates.Count,
                    Stage1Passed = stage1Pass.Count,
                    Stage2Passed = stage2Count,
                    FinalPassed = finalists.Count,
                    TopLaureates = topLaureates,
                    Summary = summary
                });

                AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Dynasty, summary,
                    postToNews: true, targetPersonId: topLaureates.Count > 0 ? topLaureates[0].PersonId : -1,
                    targetCityId: realm.Capital.Id);
            }
        }

        static void GrantExamQualification(EmpireWorld w, AW3CourtWorldState st, Realm realm, AW3ExamCandidateFacts cand, AW3ExamQualification qual, string honor)
        {
            var p = PersonById(w, cand.PersonId);
            if (p == null || !p.Alive) return;
            var career = GetOrCreateCareer(w, st, p, realm, AW3CareerTrack.Civil, cand.SchoolId);
            if (qual > career.Qualification)
            {
                career.Qualification = qual;
                career.QualificationRealmId = realm.Id;
            }
            if (!string.IsNullOrEmpty(honor)) career.ExamHonor = honor;
            int bonus = honor == "状元" ? 3 : (honor == "榜眼" || honor == "探花" || honor == "榜首") ? 2 : qual == AW3ExamQualification.Jinshi ? 1 : 0;
            int entry = AW3CourtRules.EntryRank(false, qual >= AW3ExamQualification.Gongshi, w.AgeOf(p), realm.RulingClan == p.Clan, p.Renown >= 60, bonus);
            if (career.Rank < entry) career.Rank = entry;
            if (career.History.Count == 0 && qual >= AW3ExamQualification.Gongshi)
            {
                string title = string.IsNullOrEmpty(honor) ? AW3CourtCatalog.QualificationName(qual) + "候补" : honor + "及第";
                career.History.Add(new AW3CareerHistoryEntry
                {
                    RealmId = realm.Id,
                    RealmName = realm.Name,
                    CityId = realm.Capital != null ? realm.Capital.Id : -1,
                    CityName = realm.Capital != null ? realm.Capital.Name : "",
                    OfficeId = "exam_reserve",
                    OfficeTitle = title,
                    Rank = career.Rank,
                    StartYear = w.Year,
                    EndYear = w.Year,
                    IsCurrent = false,
                    EndReason = "科举登第",
                    Note = title
                });
            }
        }

        // ---------- Stage 2: Local Civil Prefecture (民州) & Military Commandery (军府) Bureaus ----------

        static void RunLocalBureaus(EmpireWorld w, AW3CourtWorldState st, List<Realm> enabledRealms)
        {
            // Prune dead cities.
            var deadCities = new List<int>();
            foreach (var kv in st.Bureaus)
            {
                var c = CityById(w, kv.Key);
                if (c == null || !c.Alive) deadCities.Add(kv.Key);
            }
            for (int i = 0; i < deadCities.Count; i++) st.Bureaus.Remove(deadCities[i]);

            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                float warWeight = AW3SchoolAdapter.GetRealmPolicyWeight(w, realm.Id, "war");
                bool atWar = realm.Wars.Count > 0;

                for (int cIdx = 0; cIdx < realm.Cities.Count; cIdx++)
                {
                    var city = realm.Cities[cIdx];
                    if (city == null || !city.Alive) continue;

                    bool bordersForeign = city.NeighbourRealms.Count > 0;
                    var desiredKind = AW3CourtRules.ClassifyCityBureau(city.IsCapital(), bordersForeign, atWar, warWeight, cIdx);
                    bool isNew = !st.Bureaus.TryGetValue(city.Id, out var bureau);
                    bool kindChanged = !isNew && bureau.Kind != desiredKind && (w.Year - bureau.LastRefreshYear >= AW3CourtRules.BureauRefreshIntervalYears);

                    if (isNew || kindChanged)
                    {
                        var defs = desiredKind == AW3BureauKind.MilitaryCommandery
                            ? AW3CourtCatalog.MilitaryBureauSlots
                            : AW3CourtCatalog.CivilBureauSlots;
                        string suffix = desiredKind == AW3BureauKind.MilitaryCommandery ? "边镇军府" : "民州署";
                        if (isNew)
                        {
                            bureau = new AW3CityBureauRecord
                            {
                                CityId = city.Id,
                                CityName = city.Name,
                                RealmId = realm.Id,
                                Kind = desiredKind,
                                BureauName = city.Name + suffix,
                                IsFrontier = bordersForeign,
                                LastRefreshYear = w.Year
                            };
                            st.Bureaus[city.Id] = bureau;
                        }
                        else
                        {
                            bureau.Kind = desiredKind;
                            bureau.BureauName = city.Name + suffix;
                            bureau.IsFrontier = bordersForeign;
                            bureau.LastRefreshYear = w.Year;
                            bureau.Slots.Clear();
                        }
                        for (int s = 0; s < defs.Length; s++)
                        {
                            bureau.Slots.Add(new AW3BureauSlot
                            {
                                SlotIndex = s,
                                OfficeId = defs[s].Id,
                                OfficeTitle = defs[s].Title,
                                PreferredSchoolId = defs[s].PreferredSchoolId,
                                HolderPersonId = -1
                            });
                        }
                        if (desiredKind == AW3BureauKind.MilitaryCommandery && (isNew || kindChanged))
                        {
                            AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Dynasty,
                                $"设镇军府：{realm.Name}以边城{city.Name}置「{bureau.BureauName}」，专司镇守边陲。",
                                postToNews: false, targetCityId: city.Id);
                        }
                    }

                    bureau.RealmId = realm.Id;
                    bureau.CityName = city.Name;
                    bureau.IsFrontier = bordersForeign;

                    // Fill vacant bureau slots from available realm officials/exam reserve/adults.
                    int filled = 0, matched = 0;
                    for (int s = 0; s < bureau.Slots.Count; s++)
                    {
                        var slot = bureau.Slots[s];
                        var holder = PersonById(w, slot.HolderPersonId);
                        if (holder == null || !holder.Alive || holder.Realm != realm)
                        {
                            var cand = PickOfficerForOffice(w, st, realm, slot.OfficeId, slot.PreferredSchoolId,
                                bureau.Kind == AW3BureauKind.MilitaryCommandery && s == 0 ? AW3CareerTrack.Military : AW3CareerTrack.Civil,
                                isCentral: false);
                            if (cand != null)
                            {
                                AppointOfficial(w, st, cand, realm, city, slot.OfficeId, slot.OfficeTitle,
                                    bureau.Kind == AW3BureauKind.MilitaryCommandery && s == 0 ? AW3CareerTrack.Military : AW3CareerTrack.Civil,
                                    isCentral: false);
                                slot.HolderPersonId = cand.Id;
                                slot.HolderName = AW3SchoolAdapter.ScholarDisplayName(w, cand.Id);
                                slot.HolderSchoolId = st.Careers.TryGetValue(cand.Id, out var cc) ? cc.SchoolId : "";
                                slot.AppointedYear = w.Year;
                                if (s == 0 && !city.HasLeader()) city.SetLeader(cand);
                            }
                        }
                        if (slot.HolderPersonId >= 0)
                        {
                            filled++;
                            if (!string.IsNullOrEmpty(slot.PreferredSchoolId) &&
                                string.Equals(slot.HolderSchoolId, slot.PreferredSchoolId, StringComparison.Ordinal))
                                matched++;
                        }
                    }
                    bureau.Efficiency = AW3CourtRules.BureauEfficiency(bureau.Slots.Count, filled, matched);
                }
            }
        }

        // ---------- Stage 3: Central Court Staffing (中枢六席) ----------

        static void RunCentralCourtStaffing(EmpireWorld w, AW3CourtWorldState st, List<Realm> enabledRealms)
        {
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                if (realm.Capital == null || !realm.Capital.Alive) continue;

                // Ensure active Phase 1A guest ministers serving this realm have a linked official career record!
                for (int gIdx = 0; gIdx < w.AW3.Schools.GuestMinisters.Count; gIdx++)
                {
                    var g = w.AW3.Schools.GuestMinisters[gIdx];
                    if (g == null || !g.Active || g.HostRealmId != realm.Id) continue;
                    var gp = PersonById(w, g.PersonId);
                    if (gp == null || !gp.Alive) continue;
                    var gc = GetOrCreateCareer(w, st, gp, realm, AW3CareerTrack.Civil, g.SchoolId);
                    if (string.IsNullOrEmpty(gc.CurrentOfficeId))
                    {
                        AppointOfficial(w, st, gp, realm, realm.Capital, g.OfficeId, g.OfficeTitle, AW3CareerTrack.Civil, isCentral: true);
                    }
                }

                // Collect currently occupied central offices in this realm.
                var occupied = new HashSet<string>(StringComparer.Ordinal);
                foreach (var kv in st.Careers)
                {
                    var c = kv.Value;
                    if (c == null || !c.Active || c.RealmId != realm.Id || string.IsNullOrEmpty(c.CurrentOfficeId)) continue;
                    var def = AW3CourtCatalog.FindOffice(c.CurrentOfficeId);
                    if (def != null && def.IsCentral) occupied.Add(def.Id);
                }

                for (int o = 0; o < AW3CourtCatalog.CentralOffices.Length; o++)
                {
                    var office = AW3CourtCatalog.CentralOffices[o];
                    if (occupied.Contains(office.Id)) continue;

                    var cand = PickOfficerForOffice(w, st, realm, office.Id, office.PreferredSchoolId, office.Track, isCentral: true);
                    if (cand == null) continue;
                    AppointOfficial(w, st, cand, realm, realm.Capital, office.Id, office.Title, office.Track, isCentral: true);
                    occupied.Add(office.Id);
                }
            }
        }

        // ---------- Stage 4: Career Evaluation (考课晋秩) & Merit Rewards (功勋赐爵) ----------

        static void RunCareerEvaluationsAndMerit(EmpireWorld w, AW3CourtWorldState st, List<Realm> enabledRealms)
        {
            var realmSet = new HashSet<int>(enabledRealms.Select(r => r.Id));
            var careerIds = new List<int>(st.Careers.Keys);
            careerIds.Sort();

            for (int i = 0; i < careerIds.Count; i++)
            {
                var c = st.Careers[careerIds[i]];
                if (c == null || !c.Active || !realmSet.Contains(c.RealmId) || string.IsNullOrEmpty(c.CurrentOfficeId)) continue;
                var p = PersonById(w, c.PersonId);
                var realm = RealmById(w, c.RealmId);
                if (p == null || !p.Alive || realm == null || !realm.Alive) continue;

                // Annual merit accumulation
                var def = AW3CourtCatalog.FindOffice(c.CurrentOfficeId);
                int cap = AW3CourtRules.MeritCapForGrade(def != null ? def.OfficeGrade : 30);
                if (c.Track == AW3CareerTrack.Military)
                    c.MilitaryMerit = Math.Min(100, c.MilitaryMerit + (realm.Wars.Count > 0 ? 14 : 6) + p.Warfare / 3);
                else
                    c.CivilMerit = Math.Min(cap * 2f, c.CivilMerit + 0.65f + p.Stewardship * 0.05f);

                if (c.TermEndYear < 0)
                    c.TermEndYear = w.Year + AW3CourtRules.TermLengthYears(w.AgeOf(p), c.LastEvaluationGrade, p.Id, w.Year);
                if (w.Year < c.TermEndYear) continue;

                // Run official evaluation (考课)!
                int mainAttr = c.Track == AW3CareerTrack.Military
                    ? (int)Math.Round(AW3SchoolRules.ScaleTalentTo100(p.Warfare))
                    : (int)Math.Round(AW3SchoolRules.ScaleTalentTo100(Math.Max(p.Stewardship, p.Intelligence)));
                bool privileged = realm.RulingClan == p.Clan || c.ExamHonor == "状元";
                bool highRank = c.Rank >= 12;
                float stab = c.CurrentCityId >= 0 && c.CurrentCityId < w.Ledger.Cities.Count ? w.Ledger.Cities[c.CurrentCityId].Stability : 65f;
                int roll = AW3CourtRules.StablePercent(p.Id, w.Year, c.Rank + 17);
                int grade = AW3CourtRules.EvaluationGrade(mainAttr, privileged, highRank, stab >= 70f, stab < 42f, roll);
                int delta = AW3CourtRules.RankDeltaFromEvaluation(grade, privileged, AW3CourtRules.StablePercent(p.Id, w.Year + 5, grade + 3));

                int prevRank = c.Rank;
                int nextRank = AW3CourtRules.ApplyAutomaticRankChange(prevRank, delta);
                c.LastEvaluationYear = w.Year;
                c.LastEvaluationGrade = grade;
                c.Rank = nextRank;
                c.TermEndYear = w.Year + AW3CourtRules.TermLengthYears(w.AgeOf(p), grade, p.Id, w.Year);

                if (nextRank > prevRank)
                {
                    p.AddRenown(10 + (nextRank - prevRank) * 4);
                    // Record major high-rank promotion in NationChronicle!
                    if (nextRank >= 12 && prevRank < 12)
                    {
                        AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Dynasty,
                            $"考课晋秩：{c.CurrentOfficeTitle}{c.PersonName}考课「{AW3CourtCatalog.EvaluationGradeName(grade)}」，晋{AW3CourtRules.FormatFullRankTitle(c.Track, nextRank)}。",
                            postToNews: false, targetPersonId: p.Id);
                    }
                }
            }

            // Periodic merit reward grants (CourtMeritRewardRules, every 4 years per realm).
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                st.LastMeritRewardYears.TryGetValue(realm.Id, out int lastYr);
                if (lastYr > 0 && w.Year - lastYr < AW3CourtRules.MeritEvaluationIntervalYears) continue;

                var tier = ResolveTier(w, realm);
                AW3OfficialCareerRecord best = null;
                int bestScore = AW3CourtRules.MinimumMeritRewardScore - 1;
                foreach (var kv in st.Careers)
                {
                    var c = kv.Value;
                    if (c == null || !c.Active || c.RealmId != realm.Id || string.IsNullOrEmpty(c.CurrentOfficeId)) continue;
                    if (c.LastRewardYear >= 0 && w.Year - c.LastRewardYear < AW3CourtRules.MeritRewardCooldownYears) continue;
                    var def = AW3CourtCatalog.FindOffice(c.CurrentOfficeId);
                    int cap = AW3CourtRules.MeritCapForGrade(def != null ? def.OfficeGrade : 30);
                    int score = AW3CourtRules.MeritRewardScore(c.CivilMerit, cap, c.MilitaryMerit);
                    var p = PersonById(w, c.PersonId);
                    if (p == null || !p.Alive) continue;
                    int targetNoble = AW3CourtRules.TargetNobleRank(score, c.NobleRank, tier, realm.RulingClan == p.Clan);
                    if (targetNoble <= c.NobleRank) continue;
                    if (score > bestScore || (score == bestScore && best != null && c.PersonId < best.PersonId))
                    {
                        best = c; bestScore = score;
                    }
                }
                if (best != null)
                {
                    var p = PersonById(w, best.PersonId);
                    int targetNoble = AW3CourtRules.TargetNobleRank(bestScore, best.NobleRank, tier, realm.RulingClan == p.Clan);
                    best.NobleRank = targetNoble;
                    best.LastRewardYear = w.Year;
                    st.LastMeritRewardYears[realm.Id] = w.Year;
                    p.AddRenown(35);
                    AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Dynasty,
                        $"论功封爵：{realm.Name}以{best.CurrentOfficeTitle}{best.PersonName}功勋卓著，赐爵「{AW3CourtCatalog.NobleRankName(targetNoble)}」。",
                        postToNews: true, targetPersonId: p.Id);
                }
            }
        }

        // ---------- Stage 5: Imperial & Royal Harem (后宫位份与育嗣) ----------

        static void RunImperialHarem(EmpireWorld w, AW3CourtWorldState st, List<Realm> enabledRealms)
        {
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                var ruler = realm.Ruler;
                if (ruler == null || !ruler.Alive || w.AgeOf(ruler) < AW3CourtRules.MinConsortAge) continue;

                var tier = ResolveTier(w, realm);
                bool rulerIsFemale = ruler.Sex == Sex.Female;
                Sex targetSex = rulerIsFemale ? Sex.Male : Sex.Female;

                var usedSeats = new HashSet<string>(StringComparer.Ordinal);
                var existingConsortIds = new HashSet<int>();
                int activeConsorts = 0;
                bool hasPrincipal = false;
                for (int i = 0; i < st.HaremSeats.Count; i++)
                {
                    var s = st.HaremSeats[i];
                    if (s == null || !s.Active || s.RealmId != realm.Id || s.RulerPersonId != ruler.Id) continue;
                    usedSeats.Add(s.SeatCode);
                    existingConsortIds.Add(s.ConsortPersonId);
                    if (s.Kind == AW3HaremKind.PrincipalWife) hasPrincipal = true;
                    else activeConsorts++;
                }

                // 1) Sync existing WorldOps spouse into Seat 0 ("empress" / PrincipalWife) first!
                if (!hasPrincipal && ruler.Spouse != null && ruler.Spouse.Alive && !existingConsortIds.Contains(ruler.Spouse.Id))
                {
                    AddHaremSeat(w, st, realm, ruler, ruler.Spouse, AW3HaremKind.PrincipalWife, "empress", tier, AW3HaremCandidateClass.Noble, realm.Name, announce: false);
                    usedSeats.Add("empress");
                    existingConsortIds.Add(ruler.Spouse.Id);
                    hasPrincipal = true;
                }

                // 2) Fill vacant Principal Wife (noble marriage) if still empty!
                if (!hasPrincipal)
                {
                    var cand = FindOrCreateHaremCandidate(w, realm, ruler, targetSex, existingConsortIds, requireNoble: true);
                    if (cand != null)
                    {
                        if (ruler.Spouse == null && cand.Spouse == null && ruler.Sex != cand.Sex)
                            WorldOps.Marry(w, ruler, cand);
                        AddHaremSeat(w, st, realm, ruler, cand, AW3HaremKind.PrincipalWife, "empress", tier, AW3HaremCandidateClass.Noble,
                            cand.Realm != null ? cand.Realm.Name : realm.Name, announce: true);
                        usedSeats.Add("empress");
                        existingConsortIds.Add(cand.Id);
                    }
                }

                // 3) Fill up to 1 new Consort seat per year up to ConsortCapacity(tier) (Empire=9, Kingdom=4, Lower=2).
                int cap = AW3CourtRules.ConsortCapacity(tier);
                if (activeConsorts < cap)
                {
                    string nextSeat = AW3CourtRules.NextEmptyHaremSeat(usedSeats, AW3HaremKind.Consort, tier);
                    if (!string.IsNullOrEmpty(nextSeat))
                    {
                        var cand = FindOrCreateHaremCandidate(w, realm, ruler, targetSex, existingConsortIds, requireNoble: false);
                        if (cand != null)
                        {
                            var cls = (cand.Clan != null && cand.Clan != realm.RulingClan && w.Chance(StreamHarem, cand.Id, w.Year) < 0.55)
                                ? AW3HaremCandidateClass.Noble
                                : AW3HaremCandidateClass.Commoner;
                            AddHaremSeat(w, st, realm, ruler, cand, AW3HaremKind.Consort, nextSeat, tier, cls,
                                cand.Realm != null ? cand.Realm.Name : realm.Name, announce: activeConsorts == 0);
                        }
                    }
                }
            }
        }

        static void ProcessMonthlyHaremBirths(EmpireWorld w, AW3CourtWorldState st)
        {
            if (st.LastPregnancyMonth == w.Month) return;
            st.LastPregnancyMonth = w.Month;
            // Check twice a year (months 3 and 9) for clean, bounded royal succession births.
            if (w.Month % 6 != 3) return;

            var byRealm = new Dictionary<int, List<AW3HaremSeatRecord>>();
            for (int i = 0; i < st.HaremSeats.Count; i++)
            {
                var s = st.HaremSeats[i];
                if (s == null || !s.Active) continue;
                if (!byRealm.TryGetValue(s.RealmId, out var list))
                    byRealm[s.RealmId] = list = new List<AW3HaremSeatRecord>();
                list.Add(s);
            }

            var rIds = new List<int>(byRealm.Keys);
            rIds.Sort();
            for (int idx = 0; idx < rIds.Count; idx++)
            {
                var realm = RealmById(w, rIds[idx]);
                if (realm == null || !realm.Alive || realm.Ruler == null || !realm.Ruler.Alive || realm.Capital == null) continue;
                var ruler = realm.Ruler;
                // Keep royal children count cleanly bounded (<= 8 living children per ruler).
                int livingChildren = 0;
                for (int c = 0; c < ruler.Children.Count; c++)
                    if (ruler.Children[c] != null && ruler.Children[c].Alive) livingChildren++;
                if (livingChildren >= 8) continue;

                var seats = byRealm[rIds[idx]];
                var eligible = new List<AW3HaremSeatRecord>();
                for (int i = 0; i < seats.Count; i++)
                {
                    var cp = PersonById(w, seats[i].ConsortPersonId);
                    if (cp == null || !cp.Alive) continue;
                    int age = w.AgeOf(cp);
                    if (age >= 18 && age <= 40 && cp.Sex != ruler.Sex)
                        eligible.Add(seats[i]);
                }
                if (eligible.Count == 0) continue;

                // Rotating deterministic consort selection (RulerHouseholdPregnancyRules.RotatingCandidateIndex).
                int pick = Math.Abs((w.Month + ruler.Id) % eligible.Count);
                var chosen = eligible[pick];
                double chance = chosen.Kind == AW3HaremKind.PrincipalWife ? 0.24 : 0.16;
                if (w.Chance(StreamBirth, ruler.Id * 31 + chosen.ConsortPersonId, w.Month) > chance) continue;

                var consort = PersonById(w, chosen.ConsortPersonId);
                Person father = ruler.Sex == Sex.Male ? ruler : consort;
                Person mother = ruler.Sex == Sex.Female ? ruler : consort;
                Sex childSex = w.Chance(StreamBirth, ruler.Id + 7, w.Month) < 0.52 ? Sex.Male : Sex.Female;
                var royalClan = realm.RulingClan ?? father.Clan;
                string given = Names.Given(w, childSex, w.Month * 19 + ruler.Id * 7 + chosen.ChildrenBorn, "Huaxia");
                var child = WorldOps.Birth(w, given, childSex, royalClan, realm.Capital, father, mother, ageYears: 0);
                StampHuaxiaCulture(child, realm, realm.Capital);
                chosen.ChildrenBorn++;
                chosen.Favor = Math.Min(100, chosen.Favor + 8);
            }
        }

        static void ApplyMonthlyBureauEffects(EmpireWorld w, AW3CourtWorldState st)
        {
            foreach (var kv in st.Bureaus)
            {
                var b = kv.Value;
                if (b == null) continue;
                var city = CityById(w, b.CityId);
                if (city == null || !city.Alive || city.Id >= w.Ledger.Cities.Count) continue;
                var book = w.Ledger.Cities[city.Id];
                float effRatio = Math.Max(0f, Math.Min(1f, (b.Efficiency - 30f) / 70f));
                if (b.Kind == AW3BureauKind.CivilPrefecture)
                {
                    if (book.Stability < 85f) book.Stability = Math.Min(85f, book.Stability + 0.06f * effRatio);
                    if (book.Corruption > 0.04f) book.Corruption = Math.Max(0.04f, book.Corruption - 0.0012f * effRatio);
                }
                else
                {
                    if (book.Stability < 80f) book.Stability = Math.Min(80f, book.Stability + 0.04f * effRatio);
                }
            }
        }

        static void RebuildSnapshots(EmpireWorld w, AW3CourtWorldState st, List<Realm> enabledRealms)
        {
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                var tier = ResolveTier(w, realm);
                var mode = AW3CourtRules.ResolveExamMode(tier, realm.Cities.Count);

                int activeOfficials = 0, centralFilled = 0, waitingReserve = 0;
                foreach (var kv in st.Careers)
                {
                    var c = kv.Value;
                    if (c == null || !c.Active || c.RealmId != realm.Id) continue;
                    if (!string.IsNullOrEmpty(c.CurrentOfficeId))
                    {
                        activeOfficials++;
                        var def = AW3CourtCatalog.FindOffice(c.CurrentOfficeId);
                        if (def != null && def.IsCentral) centralFilled++;
                    }
                    else if (c.Qualification >= AW3ExamQualification.Gongshi)
                    {
                        waitingReserve++;
                    }
                }

                int civilCount = 0, milCount = 0;
                float effSum = 0f;
                for (int cIdx = 0; cIdx < realm.Cities.Count; cIdx++)
                {
                    var city = realm.Cities[cIdx];
                    if (city == null || !city.Alive) continue;
                    if (!st.Bureaus.TryGetValue(city.Id, out var b)) continue;
                    if (b.Kind == AW3BureauKind.MilitaryCommandery) milCount++;
                    else civilCount++;
                    effSum += b.Efficiency;
                }
                int bTotal = civilCount + milCount;

                int activeConsorts = 0;
                bool hasPrincipal = false;
                for (int i = 0; i < st.HaremSeats.Count; i++)
                {
                    var h = st.HaremSeats[i];
                    if (h == null || !h.Active || h.RealmId != realm.Id) continue;
                    if (h.Kind == AW3HaremKind.PrincipalWife) hasPrincipal = true;
                    else activeConsorts++;
                }

                int lastExam = -1;
                for (int i = st.ExamSessions.Count - 1; i >= 0; i--)
                    if (st.ExamSessions[i].RealmId == realm.Id) { lastExam = st.ExamSessions[i].Year; break; }
                int anchor = st.ExamAnchorYears.TryGetValue(realm.Id, out int a) ? a : w.Year;
                int nextExam = anchor;
                while (nextExam <= w.Year) nextExam += AW3CourtRules.ExamCycleYears;

                st.RealmSnapshots[realm.Id] = new AW3RealmCourtSnapshot
                {
                    RealmId = realm.Id,
                    Tier = tier,
                    ExamMode = mode,
                    LastExamYear = lastExam,
                    NextExamYear = nextExam,
                    ActiveOfficials = activeOfficials,
                    CentralFilled = centralFilled,
                    CentralSlots = AW3CourtCatalog.CentralOffices.Length,
                    CivilPrefectures = civilCount,
                    MilitaryCommanderies = milCount,
                    AvgBureauEfficiency = bTotal > 0 ? effSum / bTotal : 0f,
                    WaitingReserveCount = waitingReserve,
                    ActiveConsorts = activeConsorts,
                    ConsortCapacity = AW3CourtRules.ConsortCapacity(tier),
                    HasPrincipalWife = hasPrincipal,
                    UpdatedMonth = w.Month
                };
            }
        }

        static void TrimHistory(AW3CourtWorldState st)
        {
            if (st.ExamSessions.Count > AW3CourtWorldState.MaxPersistedExams)
                st.ExamSessions.RemoveRange(0, st.ExamSessions.Count - AW3CourtWorldState.MaxPersistedExams);

            int inactiveH = 0;
            for (int i = 0; i < st.HaremSeats.Count; i++)
                if (!st.HaremSeats[i].Active) inactiveH++;
            if (inactiveH > AW3CourtWorldState.MaxPersistedInactiveHarem)
            {
                int drop = inactiveH - AW3CourtWorldState.MaxPersistedInactiveHarem;
                for (int i = 0; i < st.HaremSeats.Count && drop > 0; )
                {
                    if (!st.HaremSeats[i].Active) { st.HaremSeats.RemoveAt(i); drop--; }
                    else i++;
                }
            }
        }

        // ---------- Internal Helpers ----------

        static Person PickOfficerForOffice(
            EmpireWorld w, AW3CourtWorldState st, Realm realm,
            string officeId, string preferredSchoolId, AW3CareerTrack track, bool isCentral)
        {
            Person best = null;
            float bestScore = -1f;
            var schoolSnap = AW3SchoolAdapter.GetRealmSnapshot(w, realm.Id);
            string domSchool = schoolSnap != null ? schoolSnap.DominantSchoolId : "";

            for (int i = 0; i < w.Living.Count; i++)
            {
                var p = w.Living[i];
                if (p == null || !p.Alive || p.Realm != realm || p.IsRuler()) continue;
                if (w.AgeOf(p) < Person.AdultAge) continue;

                st.Careers.TryGetValue(p.Id, out var c);
                // Don't strip someone already holding a central office; central slots may promote local bureau officers!
                if (c != null && !string.IsNullOrEmpty(c.CurrentOfficeId))
                {
                    var curDef = AW3CourtCatalog.FindOffice(c.CurrentOfficeId);
                    if (curDef != null && curDef.IsCentral) continue;
                    if (!isCentral) continue; // Local slot cannot poach another local slot directly.
                }

                float attr = track == AW3CareerTrack.Military
                    ? p.Warfare * 3.0f + p.Stewardship * 1.0f
                    : p.Stewardship * 2.2f + p.Intelligence * 1.8f + p.Diplomacy * 0.8f;
                float score = attr + p.Renown * 0.25f;
                if (c != null)
                {
                    score += c.Rank * 2.5f;
                    if (c.Qualification == AW3ExamQualification.Jinshi) score += 26f;
                    else if (c.Qualification == AW3ExamQualification.Gongshi) score += 18f;
                    else if (c.Qualification == AW3ExamQualification.Juren) score += 10f;
                    if (!string.IsNullOrEmpty(c.ExamHonor)) score += 12f;
                }
                string pSchool = c != null ? c.SchoolId : "";
                if (string.IsNullOrEmpty(pSchool) && w.AW3.Schools.Memberships.TryGetValue(p.Id, out var sm) && sm.Active)
                    pSchool = sm.SchoolId;
                if (!string.IsNullOrEmpty(preferredSchoolId) && string.Equals(pSchool, preferredSchoolId, StringComparison.Ordinal))
                    score += 14f;
                if (!string.IsNullOrEmpty(domSchool) && string.Equals(pSchool, domSchool, StringComparison.Ordinal))
                    score += 6f;

                if (score > bestScore || (Math.Abs(score - bestScore) < 1e-3f && best != null && p.Id < best.Id))
                {
                    best = p; bestScore = score;
                }
            }
            return best;
        }

        static void AppointOfficial(
            EmpireWorld w, AW3CourtWorldState st, Person p, Realm realm, City city,
            string officeId, string officeTitle, AW3CareerTrack track, bool isCentral)
        {
            string schoolId = "";
            if (w.AW3.Schools.Memberships.TryGetValue(p.Id, out var sm) && sm.Active)
                schoolId = sm.SchoolId;

            var c = GetOrCreateCareer(w, st, p, realm, track, schoolId);
            // If moving from a previous local bureau slot, clear that slot cleanly.
            if (!string.IsNullOrEmpty(c.CurrentOfficeId) && c.CurrentCityId >= 0 && st.Bureaus.TryGetValue(c.CurrentCityId, out var oldB))
            {
                for (int i = 0; i < oldB.Slots.Count; i++)
                    if (oldB.Slots[i].HolderPersonId == p.Id)
                    {
                        oldB.Slots[i].HolderPersonId = -1;
                        oldB.Slots[i].HolderName = "";
                        oldB.Slots[i].HolderSchoolId = "";
                    }
            }

            CloseActiveHistoryEntry(c, w.Year, isCentral ? "升迁入朝" : "迁转");

            c.RealmId = realm.Id;
            c.Track = track;
            c.CurrentOfficeId = officeId;
            c.CurrentOfficeTitle = officeTitle;
            c.CurrentCityId = city != null ? city.Id : (realm.Capital != null ? realm.Capital.Id : -1);
            c.Active = true;
            if (!string.IsNullOrEmpty(schoolId)) c.SchoolId = schoolId;
            c.PersonName = AW3SchoolAdapter.ScholarDisplayName(w, p.Id);

            int minEntry = AW3CourtRules.EntryRank(isCentral, c.Qualification >= AW3ExamQualification.Gongshi, w.AgeOf(p),
                realm.RulingClan == p.Clan, p.Renown >= 60, isCentral ? 2 : 0);
            if (c.Rank < minEntry) c.Rank = minEntry;
            c.TermEndYear = w.Year + AW3CourtRules.TermLengthYears(w.AgeOf(p), c.LastEvaluationGrade, p.Id, w.Year);

            c.History.Add(new AW3CareerHistoryEntry
            {
                RealmId = realm.Id,
                RealmName = realm.Name,
                CityId = c.CurrentCityId,
                CityName = city != null ? city.Name : "",
                OfficeId = officeId,
                OfficeTitle = officeTitle,
                Rank = c.Rank,
                StartYear = w.Year,
                EndYear = -1,
                IsCurrent = true,
                EndReason = "",
                Note = AW3CourtRules.FormatFullRankTitle(track, c.Rank)
            });
            if (c.History.Count > AW3CourtWorldState.MaxCareerHistoryPerOfficer)
                c.History.RemoveAt(0);
        }

        static AW3OfficialCareerRecord GetOrCreateCareer(EmpireWorld w, AW3CourtWorldState st, Person p, Realm realm, AW3CareerTrack track, string schoolId)
        {
            if (!st.Careers.TryGetValue(p.Id, out var c))
            {
                c = new AW3OfficialCareerRecord
                {
                    PersonId = p.Id,
                    PersonName = AW3SchoolAdapter.ScholarDisplayName(w, p.Id),
                    RealmId = realm.Id,
                    Track = track,
                    Rank = AW3CourtRules.EntryRank(false, false, w.AgeOf(p), realm.RulingClan == p.Clan, p.Renown >= 60),
                    SchoolId = schoolId ?? "",
                    LastEvaluationYear = w.Year,
                    LastEvaluationGrade = 2,
                    TermEndYear = w.Year + 4,
                    Active = true
                };
                st.Careers[p.Id] = c;
            }
            if (string.IsNullOrEmpty(c.SchoolId) && !string.IsNullOrEmpty(schoolId))
                c.SchoolId = schoolId;
            return c;
        }

        static void CloseActiveHistoryEntry(AW3OfficialCareerRecord c, int endYear, string reason)
        {
            for (int i = c.History.Count - 1; i >= 0; i--)
            {
                if (!c.History[i].IsCurrent) continue;
                c.History[i].IsCurrent = false;
                c.History[i].EndYear = endYear;
                c.History[i].EndReason = reason ?? "";
            }
        }

        static Person FindOrCreateHaremCandidate(
            EmpireWorld w, Realm realm, Person ruler, Sex targetSex, HashSet<int> excludeIds, bool requireNoble)
        {
            Person best = null;
            int bestScore = int.MinValue;
            for (int i = 0; i < w.Living.Count; i++)
            {
                var p = w.Living[i];
                if (p == null || !p.Alive || p.Sex != targetSex || p == ruler || p.IsRuler()) continue;
                if (p.Spouse != null || excludeIds.Contains(p.Id)) continue;
                if (p.Realm != realm) continue;
                // Avoid close relatives (same ruling clan / parent / child).
                if (p.Clan != null && p.Clan == ruler.Clan) continue;
                if (ruler.IsParentOf(p) || p.IsParentOf(ruler)) continue;
                int age = w.AgeOf(p);
                if (age < AW3CourtRules.MinConsortAge || age > AW3CourtRules.MaxConsortEntryAge) continue;

                bool isNoble = p.Clan != null;
                if (requireNoble && !isNoble) continue;
                int attr = p.Diplomacy * 3 + p.Intelligence * 3 + p.Stewardship * 2;
                int sc = AW3CourtRules.ConsortScore(attr, isNoble ? 1 : 3, isNoble);
                if (sc > bestScore || (sc == bestScore && best != null && p.Id < best.Id))
                {
                    best = p; bestScore = sc;
                }
            }
            if (best != null) return best;

            // Spawn a suitable court lady / consort candidate cleanly (bounded by ConsortCapacity!).
            if (realm.Capital == null || !realm.Capital.Alive) return null;
            string surname = Names.Surname(w, w.Year * 43 + realm.Id * 29 + excludeIds.Count * 11, "Huaxia");
            if (ruler.Clan != null && string.Equals(surname, ruler.Clan.Surname, StringComparison.Ordinal))
                surname = "姜";
            var clan = FindOrCreateClan(w, surname);
            string given = Names.Given(w, targetSex, w.Year * 71 + realm.Id * 17 + excludeIds.Count * 5, "Huaxia");
            var made = WorldOps.Birth(w, given, targetSex, clan, realm.Capital, null, null, 20 + (excludeIds.Count % 6));
            StampHuaxiaCulture(made, realm, realm.Capital);
            made.Diplomacy = Math.Min(20, Math.Max(12, made.Diplomacy + 2));
            made.Intelligence = Math.Min(20, Math.Max(11, made.Intelligence + 2));
            return made;
        }

        static void AddHaremSeat(
            EmpireWorld w, AW3CourtWorldState st, Realm realm, Person ruler, Person consort,
            AW3HaremKind kind, string seatCode, AW3RealmCourtTier tier, AW3HaremCandidateClass cls,
            string originRealmName, bool announce)
        {
            string title = AW3CourtCatalog.HaremSeatTitle(seatCode, tier, ruler.Sex == Sex.Female);
            string rulerName = AW3SchoolAdapter.ScholarDisplayName(w, ruler.Id);
            string consortName = AW3SchoolAdapter.ScholarDisplayName(w, consort.Id);
            int favor = kind == AW3HaremKind.PrincipalWife ? 72 : 52 + (consort.Diplomacy + consort.Intelligence) / 2;

            st.HaremSeats.Add(new AW3HaremSeatRecord
            {
                RecordId = w.AW3.TakeId(),
                RealmId = realm.Id,
                RulerPersonId = ruler.Id,
                RulerName = rulerName,
                ConsortPersonId = consort.Id,
                ConsortName = consortName,
                OriginClanName = consort.Clan != null ? consort.Clan.Surname + "氏" : "民籍",
                OriginRealmName = string.IsNullOrEmpty(originRealmName) ? realm.Name : originRealmName,
                Kind = kind,
                SeatCode = seatCode,
                Title = title,
                CandidateClass = cls,
                EnteredMonth = w.Month,
                EndedMonth = -1,
                Active = true,
                Favor = Math.Min(100, favor),
                ChildrenBorn = 0,
                EndReason = ""
            });

            if (announce)
            {
                string verb = kind == AW3HaremKind.PrincipalWife ? "册立中宫" : "选秀入宫";
                AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Dynasty,
                    $"{verb}：{realm.Name}册封{(consort.Clan != null ? consort.Clan.Surname + "氏" : "")}{consortName}为「{title}」。",
                    postToNews: kind == AW3HaremKind.PrincipalWife, targetPersonId: consort.Id);
            }
        }

        static AW3RealmCourtTier ResolveTier(EmpireWorld w, Realm realm)
        {
            bool hasEmpire = false;
            try
            {
                var emp = realm.GetEmpire();
                if (emp != null && emp.Alive && emp.CoreKingdom == realm) hasEmpire = true;
            }
            catch { }
            return AW3CourtRules.ResolveRealmTier(hasEmpire, realm.Cities.Count);
        }

        static List<Realm> CollectEnabledRealms(EmpireWorld w)
        {
            var list = new List<Realm>();
            for (int i = 0; i < w.LiveRealms.Count; i++)
            {
                var r = w.LiveRealms[i];
                if (r != null && r.Alive && r.Cities.Count > 0 &&
                    AW3FeatureGate.IsEnabledForRealm(w, r, AW3FeatureGate.CourtFeature))
                    list.Add(r);
            }
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        static void StampHuaxiaCulture(Person p, Realm realm, City city)
        {
            if (p == null) return;
            if (realm?.Culture != null && realm.Culture.Alive) p.SetCulture(realm.Culture);
            else if (city?.Culture != null && city.Culture.Alive) p.SetCulture(city.Culture);
        }

        static Clan FindOrCreateClan(EmpireWorld w, string surname)
        {
            string clean = string.IsNullOrWhiteSpace(surname) ? "周" : surname.Trim();
            for (int i = 0; i < w.Clans.Count; i++)
                if (string.Equals(w.Clans[i].Surname, clean, StringComparison.Ordinal))
                    return w.Clans[i];
            return WorldOps.NewClan(w, clean);
        }

        static Person PersonById(EmpireWorld w, int id) => id >= 0 && id < w.People.Count ? w.People[id] : null;
        static City CityById(EmpireWorld w, int id) => id >= 0 && id < w.Cities.Count ? w.Cities[id] : null;
        static Realm RealmById(EmpireWorld w, int id) => id >= 0 && id < w.Realms.Count ? w.Realms[id] : null;
    }
}
