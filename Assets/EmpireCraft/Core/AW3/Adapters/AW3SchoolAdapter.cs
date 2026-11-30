using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{
    // Runtime adapter for AW3 Phase 1A (Hundred Schools, Academies, Master Lineage Succession,
    // Travelling Guest Ministers, and Inter-School Debates).
    // Invoked deterministically from AW3Systems.Month / AW3Systems.Year.
    // Strictly per-world (all state lives in EmpireWorld.AW3.Schools), zero static caches,
    // gated by AW3FeatureGate (Huaxia default + CultureRule.jsonc opt-in).
    public static class AW3SchoolAdapter
    {
        const uint StreamMaster = 0xA301u;
        const uint StreamTravel = 0xA302u;
        const uint StreamDebate = 0xA303u;
        const uint StreamGuest = 0xA304u;
        const uint StreamEnroll = 0xA305u;

        public static void Month(EmpireWorld w)
        {
            if (w == null || w.AW3 == null || !AW3Systems.Enabled) return;
            var st = w.AW3.Schools;
            if (!st.HasData) return;

            ProcessMasterDeathsAndSuccession(w, st);
            ProcessActiveGuestMinisters(w, st);
        }

        public static void Year(EmpireWorld w)
        {
            if (w == null || w.AW3 == null || !AW3Systems.Enabled) return;
            var st = w.AW3.Schools;
            if (st.LastProcessedYear == w.Year) return;

            var enabledRealms = CollectEnabledRealms(w);
            if (enabledRealms.Count == 0 && !st.HasData) return;

            st.LastProcessedYear = w.Year;
            if (enabledRealms.Count == 0)
            {
                // Keep existing state consistent if all Huaxia realms fell.
                ProcessMasterDeathsAndSuccession(w, st);
                ProcessActiveGuestMinisters(w, st);
                return;
            }

            st.EligibleYear++;

            // Staged annual pipeline mirroring AW3 HistoricalSchoolAnnualStageId:
            //   Descent -> AcademyExpansion -> EliteEnrollment -> TravelAndLecture -> GuestOffice -> Debate -> Decay & Snapshot
            ProcessMasterDeathsAndSuccession(w, st);
            RunCanonicalDescent(w, st, enabledRealms);
            RunAcademyExpansion(w, st, enabledRealms);
            RunEliteEnrollment(w, st, enabledRealms);
            RunTravelAndLectures(w, st, enabledRealms);
            RunGuestMinisterAppointments(w, st, enabledRealms);
            RunSchoolDebates(w, st, enabledRealms);
            RunDecayAndSnapshots(w, st, enabledRealms);
            TrimHistory(st);
        }

        // ---------- Public Read-Only Queries (for UI, Wiki Section 10, & AI) ----------

        public static AW3RealmSchoolSnapshot GetRealmSnapshot(EmpireWorld w, int realmId)
        {
            if (w?.AW3?.Schools == null || realmId < 0) return null;
            return w.AW3.Schools.RealmSnapshots.TryGetValue(realmId, out var snap) ? snap : null;
        }

        public static float GetRealmPolicyWeight(EmpireWorld w, int realmId, string axis)
        {
            var snap = GetRealmSnapshot(w, realmId);
            return snap != null ? snap.ToWeights().GetAxis(axis) : 0.5f;
        }

        public static List<AW3SchoolRecord> GetSchoolsRanked(EmpireWorld w)
        {
            var list = new List<AW3SchoolRecord>();
            if (w?.AW3?.Schools == null) return list;
            foreach (var kv in w.AW3.Schools.Schools) list.Add(kv.Value);
            list.Sort((a, b) =>
            {
                int c = b.Prestige.CompareTo(a.Prestige);
                if (c != 0) return c;
                c = b.TotalFollowers.CompareTo(a.TotalFollowers);
                return c != 0 ? c : string.CompareOrdinal(a.SchoolId, b.SchoolId);
            });
            return list;
        }

        public static List<AW3MasterLineageNode> GetSchoolLineage(EmpireWorld w, string schoolId)
        {
            if (w?.AW3?.Schools == null || string.IsNullOrEmpty(schoolId)) return new List<AW3MasterLineageNode>();
            if (!w.AW3.Schools.Schools.TryGetValue(schoolId, out var rec) || rec.MasterLineage == null)
                return new List<AW3MasterLineageNode>();
            return new List<AW3MasterLineageNode>(rec.MasterLineage);
        }

        public static List<AW3GuestMinisterRecord> GetGuestMinisters(EmpireWorld w, int realmId = -1, bool activeOnly = false)
        {
            var list = new List<AW3GuestMinisterRecord>();
            if (w?.AW3?.Schools == null) return list;
            foreach (var g in w.AW3.Schools.GuestMinisters)
            {
                if (g == null) continue;
                if (activeOnly && !g.Active) continue;
                if (realmId >= 0 && g.HostRealmId != realmId && g.OriginRealmId != realmId) continue;
                list.Add(g);
            }
            list.Sort((a, b) =>
            {
                int c = b.Active.CompareTo(a.Active);
                if (c != 0) return c;
                c = b.StartMonth.CompareTo(a.StartMonth);
                return c != 0 ? c : b.RecordId.CompareTo(a.RecordId);
            });
            return list;
        }

        public static List<AW3SchoolDebateRecord> GetRecentDebates(EmpireWorld w, int realmId = -1, int limit = 40)
        {
            var list = new List<AW3SchoolDebateRecord>();
            if (w?.AW3?.Schools == null) return list;
            var src = w.AW3.Schools.Debates;
            for (int i = src.Count - 1; i >= 0 && list.Count < limit; i--)
            {
                var d = src[i];
                if (d == null) continue;
                if (realmId >= 0 && d.RealmId != realmId) continue;
                list.Add(d);
            }
            return list;
        }

        public static List<AW3AcademyRecord> GetRealmAcademies(EmpireWorld w, int realmId)
        {
            var list = new List<AW3AcademyRecord>();
            if (w?.AW3?.Schools == null) return list;
            foreach (var a in w.AW3.Schools.Academies)
            {
                if (a == null) continue;
                var city = a.CityId >= 0 && a.CityId < w.Cities.Count ? w.Cities[a.CityId] : null;
                if (city == null || !city.Alive) continue;
                int ownerId = city.Realm != null && city.Realm.Alive ? city.Realm.Id : a.RealmId;
                if (realmId >= 0 && ownerId != realmId) continue;
                list.Add(a);
            }
            list.Sort((a, b) =>
            {
                int c = b.Level.CompareTo(a.Level);
                if (c != 0) return c;
                c = b.StudentTally.CompareTo(a.StudentTally);
                return c != 0 ? c : a.AcademyId.CompareTo(b.AcademyId);
            });
            return list;
        }

        public static string ScholarDisplayName(EmpireWorld w, int personId)
        {
            if (w == null || personId < 0 || personId >= w.People.Count) return "";
            if (w.AW3?.Schools?.Memberships != null &&
                w.AW3.Schools.Memberships.TryGetValue(personId, out var mem) &&
                !string.IsNullOrEmpty(mem.CanonicalMasterId))
            {
                var def = AW3SchoolCatalog.FindMaster(mem.CanonicalMasterId);
                if (def != null) return def.CanonicalName;
            }
            var p = w.People[personId];
            if (p == null) return "";
            return p.FullName();
        }

        public static List<AW3ScholarMembership> GetSchoolScholars(EmpireWorld w, string schoolId, bool livingOnly = true)
        {
            var list = new List<AW3ScholarMembership>();
            if (w?.AW3?.Schools == null || string.IsNullOrEmpty(schoolId)) return list;
            foreach (var kv in w.AW3.Schools.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || !string.Equals(m.SchoolId, schoolId, StringComparison.Ordinal)) continue;
                if (livingOnly)
                {
                    var p = PersonById(w, m.PersonId);
                    if (p == null || !p.Alive) continue;
                }
                list.Add(m);
            }
            list.Sort((a, b) =>
            {
                int c = b.Standing.CompareTo(a.Standing);
                if (c != 0) return c;
                c = b.Reputation.CompareTo(a.Reputation);
                return c != 0 ? c : a.PersonId.CompareTo(b.PersonId);
            });
            return list;
        }

        // ---------- Internal Simulation Stages ----------

        static List<Realm> CollectEnabledRealms(EmpireWorld w)
        {
            var list = new List<Realm>();
            for (int i = 0; i < w.LiveRealms.Count; i++)
            {
                var r = w.LiveRealms[i];
                if (r != null && r.Alive && r.Cities.Count > 0 &&
                    AW3FeatureGate.IsEnabledForRealm(w, r, AW3FeatureGate.SchoolsFeature))
                    list.Add(r);
            }
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        static void ProcessMasterDeathsAndSuccession(EmpireWorld w, AW3SchoolWorldState st)
        {
            var schoolIds = new List<string>(st.Schools.Keys);
            schoolIds.Sort(StringComparer.Ordinal);
            for (int i = 0; i < schoolIds.Count; i++)
            {
                var school = st.Schools[schoolIds[i]];
                if (school == null) continue;

                // Refresh living status on every historical lineage node so deceased masters are always clearly marked.
                for (int n = 0; n < school.MasterLineage.Count; n++)
                {
                    var node = school.MasterLineage[n];
                    var np = PersonById(w, node.PersonId);
                    if (np == null || !np.Alive)
                    {
                        if (node.Alive)
                        {
                            node.Alive = false;
                            node.EndedMonth = np != null && np.DeathMonth >= 0 ? np.DeathMonth : w.Month;
                        }
                        if (node.IsCurrentMaster) node.IsCurrentMaster = false;
                    }
                    else
                    {
                        node.DirectDisciples = CountDirectDisciples(st, node.PersonId);
                        if (st.Memberships.TryGetValue(node.PersonId, out var nm))
                            node.DebateWins = nm.DebateWins;
                    }
                }

                var currentMaster = PersonById(w, school.CurrentMasterPersonId);
                if (currentMaster != null && currentMaster.Alive) continue;

                int previousId = school.CurrentMasterPersonId;
                string previousName = previousId >= 0 ? ScholarDisplayName(w, previousId) : school.FounderName;
                int prevGen = 1;
                for (int n = school.MasterLineage.Count - 1; n >= 0; n--)
                {
                    if (school.MasterLineage[n].PersonId == previousId)
                    {
                        prevGen = Math.Max(1, school.MasterLineage[n].Generation);
                        previousName = school.MasterLineage[n].DisplayName;
                        break;
                    }
                }

                // Select best living successor from school members.
                var candidates = new List<AW3SuccessorCandidate>();
                foreach (var kv in st.Memberships)
                {
                    var m = kv.Value;
                    if (m == null || !m.Active || !string.Equals(m.SchoolId, school.SchoolId, StringComparison.Ordinal))
                        continue;
                    var p = PersonById(w, m.PersonId);
                    if (p == null || !p.Alive) continue;
                    bool isDirect = previousId >= 0 && m.MentorPersonId == previousId;
                    candidates.Add(new AW3SuccessorCandidate(
                        p.Id,
                        isDirect,
                        m.Standing,
                        m.Reputation,
                        AW3SchoolRules.ScaleTalentTo100(p.Intelligence),
                        CountDirectDisciples(st, p.Id),
                        m.JoinedMonth));
                }

                int nextId = AW3SchoolRules.SelectMasterSuccessor(candidates);
                if (nextId < 0)
                {
                    school.CurrentMasterPersonId = -1;
                    continue;
                }

                var successor = PersonById(w, nextId);
                var succMem = st.Memberships[nextId];
                if (succMem.Standing < AW3SchoolStanding.Leader)
                    succMem.Standing = AW3SchoolStanding.Leader;
                succMem.Reputation = Math.Min(100f, succMem.Reputation + 12f);
                successor.AddRenown(25);
                school.CurrentMasterPersonId = nextId;

                var city = CityById(w, succMem.ResidenceCityId) ?? successor.City;
                var realm = city?.Realm ?? successor.Realm;
                string succName = ScholarDisplayName(w, nextId);
                var newNode = new AW3MasterLineageNode
                {
                    PersonId = nextId,
                    DisplayName = succName,
                    CanonicalMasterId = succMem.CanonicalMasterId ?? "",
                    Generation = prevGen + 1,
                    MentorPersonId = previousId,
                    MentorName = previousName ?? "",
                    OriginRealmId = realm != null ? realm.Id : -1,
                    OriginCityName = city != null ? city.Name : "",
                    TookOfficeMonth = w.Month,
                    EndedMonth = -1,
                    Alive = true,
                    IsCanonical = !string.IsNullOrEmpty(succMem.CanonicalMasterId),
                    IsCurrentMaster = true,
                    DirectDisciples = CountDirectDisciples(st, nextId),
                    DebateWins = succMem.DebateWins
                };
                school.MasterLineage.Add(newNode);

                if (realm != null && realm.Alive)
                {
                    string sName = AW3SchoolCatalog.SchoolName(school.SchoolId);
                    string text = previousId >= 0
                        ? $"{sName}掌门传灯：原掌门{previousName}辞世，{succName}继任第 {newNode.Generation} 代掌门。"
                        : $"{sName}重续道统：{succName}继任掌门。";
                    AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Culture, text,
                        postToNews: true, targetPersonId: successor.Id, targetCityId: city != null ? city.Id : -1);
                }
            }
        }

        static void RunCanonicalDescent(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            var occupiedSchools = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || string.IsNullOrEmpty(m.CanonicalMasterId)) continue;
                var p = PersonById(w, m.PersonId);
                if (p != null && p.Alive) occupiedSchools.Add(m.SchoolId);
            }

            var due = AW3SchoolRules.SelectDueMasters(
                st.EligibleYear,
                st.SpawnedCanonicalMasters,
                st.LastDescentYearBySchool,
                occupiedSchools,
                AW3SchoolRules.MaxDescentsPerEligibleYear);
            if (due.Count == 0) return;

            var masterCountByCity = new Dictionary<int, int>();
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || m.Standing < AW3SchoolStanding.Teacher) continue;
                var p = PersonById(w, m.PersonId);
                if (p == null || !p.Alive) continue;
                masterCountByCity.TryGetValue(m.ResidenceCityId, out int c);
                masterCountByCity[m.ResidenceCityId] = c + 1;
            }

            for (int i = 0; i < due.Count; i++)
            {
                var def = due[i];
                var cityCandidates = new List<AW3HomeCityCandidate>();
                for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
                {
                    var realm = enabledRealms[rIdx];
                    for (int cIdx = 0; cIdx < realm.Cities.Count; cIdx++)
                    {
                        var city = realm.Cities[cIdx];
                        if (city == null || !city.Alive) continue;
                        masterCountByCity.TryGetValue(city.Id, out int mc);
                        cityCandidates.Add(new AW3HomeCityCandidate(
                            realm.Id, city.Id, realm.Name, city.IsCapital(), city.PopulationCount(), mc));
                    }
                }
                var chosen = AW3SchoolRules.SelectHomeCity(def, cityCandidates);
                if (!chosen.HasValue) continue;

                var homeCity = CityById(w, chosen.Value.CityId);
                var homeRealm = homeCity?.Realm;
                if (homeCity == null || !homeCity.Alive || homeRealm == null || !homeRealm.Alive) continue;

                // Spawn real Person entity for the historical master (bounded max 84 across an entire century!).
                Clan clan = FindOrCreateClan(w, def.Surname);
                var person = WorldOps.Birth(w, def.GivenName, Sex.Male, clan, homeCity, null, null, def.SpawnAge);
                if (homeRealm.Culture != null && homeRealm.Culture.Alive) person.SetCulture(homeRealm.Culture);
                else if (homeCity.Culture != null && homeCity.Culture.Alive) person.SetCulture(homeCity.Culture);
                person.Stewardship = AW3SchoolRules.ScaleProfileToEcTalent(def.Abilities.Stewardship);
                person.Diplomacy = AW3SchoolRules.ScaleProfileToEcTalent(def.Abilities.Diplomacy);
                person.Warfare = AW3SchoolRules.ScaleProfileToEcTalent(def.Abilities.Warfare);
                person.Intelligence = AW3SchoolRules.ScaleProfileToEcTalent(def.Abilities.Intelligence);
                person.AddRenown(80);

                masterCountByCity.TryGetValue(homeCity.Id, out int curMc);
                masterCountByCity[homeCity.Id] = curMc + 1;

                st.SpawnedCanonicalMasters[def.Id] = person.Id;
                st.LastDescentYearBySchool[def.SchoolId] = st.EligibleYear;

                bool isNewSchool = !st.Schools.TryGetValue(def.SchoolId, out var school);
                int prevMasterId = isNewSchool ? -1 : school.CurrentMasterPersonId;
                string prevMasterName = "";
                int nextGen = 1;
                if (isNewSchool)
                {
                    school = new AW3SchoolRecord
                    {
                        SchoolId = def.SchoolId,
                        FoundedMonth = w.Month,
                        OriginCityId = homeCity.Id,
                        OriginCityName = homeCity.Name,
                        OriginRealmId = homeRealm.Id,
                        OriginRealmName = homeRealm.Name,
                        FounderPersonId = person.Id,
                        FounderName = def.CanonicalName,
                        CurrentMasterPersonId = person.Id,
                        Prestige = 36f,
                        TotalFollowers = 120
                    };
                    st.Schools[def.SchoolId] = school;
                }
                else
                {
                    nextGen = school.MasterLineage.Count + 1;
                    if (prevMasterId >= 0)
                    {
                        var pm = PersonById(w, prevMasterId);
                        prevMasterName = pm != null ? pm.FullName() : school.FounderName;
                    }
                    // If no living master currently leads the school, this historical master takes the mantle.
                    var existingMaster = PersonById(w, school.CurrentMasterPersonId);
                    if (existingMaster == null || !existingMaster.Alive)
                    {
                        for (int n = 0; n < school.MasterLineage.Count; n++)
                            school.MasterLineage[n].IsCurrentMaster = false;
                        school.CurrentMasterPersonId = person.Id;
                    }
                    school.Prestige = Math.Min(100f, school.Prestige + 10f);
                }

                for (int wIdx = 0; wIdx < def.Works.Length; wIdx++)
                {
                    if (!school.Works.Contains(def.Works[wIdx]))
                        school.Works.Add(def.Works[wIdx]);
                }

                bool becomesCurrentMaster = school.CurrentMasterPersonId == person.Id;
                school.MasterLineage.Add(new AW3MasterLineageNode
                {
                    PersonId = person.Id,
                    DisplayName = def.CanonicalName,
                    CanonicalMasterId = def.Id,
                    Generation = nextGen,
                    MentorPersonId = prevMasterId,
                    MentorName = prevMasterName,
                    OriginRealmId = homeRealm.Id,
                    OriginCityName = homeCity.Name,
                    TookOfficeMonth = w.Month,
                    EndedMonth = -1,
                    Alive = true,
                    IsCanonical = true,
                    IsCurrentMaster = becomesCurrentMaster,
                    DirectDisciples = 0,
                    DebateWins = 0,
                    Works = new List<string>(def.Works)
                });

                st.Memberships[person.Id] = new AW3ScholarMembership
                {
                    PersonId = person.Id,
                    SchoolId = def.SchoolId,
                    MentorPersonId = prevMasterId,
                    Standing = AW3SchoolStanding.CanonicalMaster,
                    Source = AW3MembershipSource.CanonicalDescent,
                    Generation = nextGen,
                    JoinedMonth = w.Month,
                    Reputation = 68f + (float)(w.Chance(StreamMaster, person.Id, 1) * 14.0),
                    CanonicalMasterId = def.Id,
                    HomeRealmId = homeRealm.Id,
                    ResidenceCityId = homeCity.Id,
                    PreviousCityId = -1,
                    LastTravelYear = -1,
                    IsNoble = false,
                    Active = true
                };

                EnsureOrUpgradeAcademy(w, st, def.SchoolId, homeCity, homeRealm);
                var ledger = GetOrCreateLedger(st, homeCity.Id, def.SchoolId);
                ledger.Tradition = AW3SchoolRules.Clamp01(ledger.Tradition + 0.30f);
                ledger.ActivePresence = AW3SchoolRules.Clamp01(ledger.ActivePresence + 0.45f);
                ledger.Momentum = AW3SchoolRules.Clamp01(ledger.Momentum + 0.40f);
                ledger.LastLectureYear = w.Year;
                ledger.FollowerEstimate = Math.Max(ledger.FollowerEstimate + 120, 120);

                string schoolName = AW3SchoolCatalog.SchoolName(def.SchoolId);
                string workNote = def.Works.Length > 0 ? $"，著《{def.Works[0]}》" : "";
                string evText = isNewSchool
                    ? $"开宗立派：{def.CanonicalName}于{homeCity.Name}创立{schoolName}{workNote}。"
                    : $"{schoolName}大儒{def.CanonicalName}出于{homeCity.Name}{workNote}，学风大振。";
                AW3ChronicleBridge.RecordRealmEvent(w, homeRealm, PolityEventCategory.Culture, evText,
                    postToNews: true, targetPersonId: person.Id, targetCityId: homeCity.Id);
            }
        }

        static void RunAcademyExpansion(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            int newAcademies = 0;
            // Sync academy realm ownership and grow student tallies numerically.
            for (int i = st.Academies.Count - 1; i >= 0; i--)
            {
                var acad = st.Academies[i];
                var city = CityById(w, acad.CityId);
                if (city == null || !city.Alive || city.Realm == null || !city.Realm.Alive)
                {
                    st.Academies.RemoveAt(i);
                    continue;
                }
                acad.RealmId = city.Realm.Id;
                var ledger = GetOrCreateLedger(st, city.Id, acad.SchoolId);
                int residentScholars = CountCitySchoolScholars(w, st, city.Id, acad.SchoolId);
                acad.ScholarCount = residentScholars;
                int targetStudents = 35 + acad.Level * 45 + residentScholars * 18 + (int)(ledger.CombinedInfluence * 140f);
                acad.StudentTally = Math.Max(15, (acad.StudentTally * 2 + targetStudents) / 3);
                if (acad.Level < 3 && ledger.Tradition >= (acad.Level == 1 ? 0.42f : 0.72f))
                    acad.Level++;
            }

            // Resident teachers/masters in cities without their school's academy can found up to 3 new branch academies/year.
            var teachers = CollectQualifiedTeachers(w, st);
            for (int i = 0; i < teachers.Count && newAcademies < 3; i++)
            {
                var mem = teachers[i];
                var city = CityById(w, mem.ResidenceCityId);
                if (city == null || !city.Alive || city.Realm == null || !city.Realm.Alive) continue;
                if (!AW3FeatureGate.IsEnabledForRealm(w, city.Realm, AW3FeatureGate.SchoolsFeature)) continue;
                if (HasAcademy(st, city.Id, mem.SchoolId)) continue;
                if (CountCityAcademies(st, city.Id) >= AW3SchoolRules.MaxAcademiesPerCity) continue;

                var ledger = GetOrCreateLedger(st, city.Id, mem.SchoolId);
                if (mem.Standing >= AW3SchoolStanding.Leader || ledger.ActivePresence >= 0.25f)
                {
                    EnsureOrUpgradeAcademy(w, st, mem.SchoolId, city, city.Realm);
                    newAcademies++;
                }
            }
        }

        static void RunEliteEnrollment(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            if (st.Schools.Count == 0) return;

            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                var realmAcads = GetRealmAcademies(w, realm.Id);
                var realmTeachers = new List<AW3ScholarMembership>();
                foreach (var kv in st.Memberships)
                {
                    var m = kv.Value;
                    if (m == null || !m.Active || m.Standing < AW3SchoolStanding.Teacher) continue;
                    var tp = PersonById(w, m.PersonId);
                    if (tp == null || !tp.Alive) continue;
                    var tc = CityById(w, m.ResidenceCityId);
                    if (tc != null && tc.Realm == realm) realmTeachers.Add(m);
                }
                realmTeachers.Sort((a, b) => b.Reputation.CompareTo(a.Reputation) != 0
                    ? b.Reputation.CompareTo(a.Reputation) : a.PersonId.CompareTo(b.PersonId));

                if (realmAcads.Count == 0 && realmTeachers.Count == 0) continue;

                // Gather existing non-member living adults in this realm.
                var pool = new List<AW3EliteCandidate>();
                for (int i = 0; i < w.Living.Count; i++)
                {
                    var p = w.Living[i];
                    if (p == null || !p.Alive || p.Realm != realm) continue;
                    if (w.AgeOf(p) < Person.AdultAge) continue;
                    if (st.Memberships.ContainsKey(p.Id)) continue;
                    AW3ElitePriority prio = p.IsRuler() ? AW3ElitePriority.Ruler
                        : p.IsCityLeader() ? AW3ElitePriority.CityLeader
                        : (realm.RulingClan != null && p.Clan == realm.RulingClan) ? AW3ElitePriority.RoyalClan
                        : AW3ElitePriority.NobleClan;
                    float score = p.Intelligence * 2f + p.Stewardship + p.Diplomacy * 0.75f;
                    pool.Add(new AW3EliteCandidate(realm.Id, p.Id, prio, w.AgeOf(p), score));
                }

                var selected = AW3SchoolRules.SelectEliteCandidates(pool, AW3SchoolRules.MaxEliteJoinsPerRealmPerYear);
                for (int i = 0; i < selected.Count; i++)
                {
                    var cand = selected[i];
                    var person = PersonById(w, cand.PersonId);
                    if (person == null || !person.Alive) continue;

                    string schoolId;
                    int mentorId = -1;
                    int generation = 2;
                    AW3MembershipSource src = AW3MembershipSource.EliteEnrollment;
                    if (realmTeachers.Count > 0)
                    {
                        var teacher = realmTeachers[i % realmTeachers.Count];
                        schoolId = teacher.SchoolId;
                        mentorId = teacher.PersonId;
                        generation = teacher.Generation + 1;
                        src = AW3MembershipSource.DirectDiscipleship;
                    }
                    else
                    {
                        var acad = realmAcads[i % realmAcads.Count];
                        schoolId = acad.SchoolId;
                        if (st.Schools.TryGetValue(schoolId, out var sRec)) mentorId = sRec.CurrentMasterPersonId;
                        src = AW3MembershipSource.AcademyAdmission;
                    }

                    AW3SchoolStanding standing = (person.Intelligence >= 14 && src == AW3MembershipSource.DirectDiscipleship)
                        ? AW3SchoolStanding.Teacher
                        : AW3SchoolStanding.Disciple;
                    int cityId = person.City != null && person.City.Alive ? person.City.Id : (realm.Capital != null ? realm.Capital.Id : -1);

                    st.Memberships[person.Id] = new AW3ScholarMembership
                    {
                        PersonId = person.Id,
                        SchoolId = schoolId,
                        MentorPersonId = mentorId,
                        Standing = standing,
                        Source = src,
                        Generation = generation,
                        JoinedMonth = w.Month,
                        Reputation = 14f + person.Intelligence * 1.4f,
                        HomeRealmId = realm.Id,
                        ResidenceCityId = cityId,
                        PreviousCityId = -1,
                        LastTravelYear = -1,
                        IsNoble = cand.Priority != AW3ElitePriority.AcademyCommoner,
                        Active = true
                    };
                    if (cityId >= 0)
                    {
                        var led = GetOrCreateLedger(st, cityId, schoolId);
                        led.ActivePresence = AW3SchoolRules.Clamp01(led.ActivePresence + 0.04f);
                        led.FollowerEstimate += 18;
                    }
                }

                // Admit at most 1 talented commoner disciple per year when realm has academies & lean living roster,
                // guaranteeing every school always develops living disciples able to inherit the lineage!
                int livingInRealm = realm.People.Count;
                if (realmAcads.Count > 0 && livingInRealm < 40 && w.Chance(StreamEnroll, realm.Id, w.Year) < 0.65)
                {
                    var acad = realmAcads[w.Pick(StreamEnroll, realm.Id + 17, realmAcads.Count, w.Year)];
                    var city = CityById(w, acad.CityId);
                    if (city != null && city.Alive)
                    {
                        string surname = Names.Surname(w, w.Year * 97 + city.Id * 13 + (int)acad.AcademyId, "Huaxia");
                        string given = Names.Given(w, Sex.Male, w.Year * 131 + city.Id * 7, "Huaxia");
                        var clan = FindOrCreateClan(w, surname);
                        var disciple = WorldOps.Birth(w, given, Sex.Male, clan, city, null, null, 22);
                        if (realm.Culture != null && realm.Culture.Alive) disciple.SetCulture(realm.Culture);
                        else if (city.Culture != null && city.Culture.Alive) disciple.SetCulture(city.Culture);
                        disciple.Intelligence = Math.Min(20, Math.Max(13, disciple.Intelligence + 3));
                        disciple.Diplomacy = Math.Min(20, Math.Max(11, disciple.Diplomacy + 2));
                        int mentorId = st.Schools.TryGetValue(acad.SchoolId, out var sr) ? sr.CurrentMasterPersonId : -1;
                        int gen = (mentorId >= 0 && st.Memberships.TryGetValue(mentorId, out var mm)) ? mm.Generation + 1 : 2;
                        st.Memberships[disciple.Id] = new AW3ScholarMembership
                        {
                            PersonId = disciple.Id,
                            SchoolId = acad.SchoolId,
                            MentorPersonId = mentorId,
                            Standing = disciple.Intelligence >= 15 ? AW3SchoolStanding.Teacher : AW3SchoolStanding.Disciple,
                            Source = AW3MembershipSource.DirectDiscipleship,
                            Generation = gen,
                            JoinedMonth = w.Month,
                            Reputation = 22f + disciple.Intelligence * 1.5f,
                            HomeRealmId = realm.Id,
                            ResidenceCityId = city.Id,
                            PreviousCityId = -1,
                            LastTravelYear = -1,
                            IsNoble = false,
                            Active = true
                        };
                        acad.StudentTally += 12;
                    }
                }
            }
        }

        static void RunTravelAndLectures(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            var teachers = CollectQualifiedTeachers(w, st);
            if (teachers.Count == 0) return;

            var activeGuestIds = new HashSet<int>();
            for (int i = 0; i < st.GuestMinisters.Count; i++)
                if (st.GuestMinisters[i].Active) activeGuestIds.Add(st.GuestMinisters[i].PersonId);

            // Build all enabled target cities once for travel evaluation.
            var allCities = new List<City>();
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
                for (int cIdx = 0; cIdx < enabledRealms[rIdx].Cities.Count; cIdx++)
                {
                    var c = enabledRealms[rIdx].Cities[cIdx];
                    if (c != null && c.Alive) allCities.Add(c);
                }
            allCities.Sort((a, b) => a.Id.CompareTo(b.Id));

            int lecturesDone = 0;
            for (int i = 0; i < teachers.Count; i++)
            {
                var mem = teachers[i];
                var p = PersonById(w, mem.PersonId);
                if (p == null || !p.Alive) continue;

                // Travelling scholars (游学诸侯): non-rulers, non-city-leaders, not currently serving as guest minister.
                bool canTravel = !p.IsRuler() && !p.IsCityLeader() && !activeGuestIds.Contains(p.Id) &&
                                 (mem.LastTravelYear < 0 || w.Year - mem.LastTravelYear >= 3);
                if (canTravel && allCities.Count > 1 && w.Chance(StreamTravel, p.Id, w.Year) < 0.45)
                {
                    var curCity = CityById(w, mem.ResidenceCityId) ?? p.City;
                    var travelPool = new List<AW3TravelCandidate>(allCities.Count);
                    for (int cIdx = 0; cIdx < allCities.Count; cIdx++)
                    {
                        var target = allCities[cIdx];
                        var tr = target.Realm;
                        if (tr == null || !tr.Alive) continue;
                        st.CityLedgers.TryGetValue(AW3SchoolWorldState.LedgerKey(target.Id, mem.SchoolId), out var led);
                        float underrep = 1f - (led != null ? led.CombinedInfluence : 0f);
                        int rivals = CountCityOtherSchoolScholars(w, st, target.Id, mem.SchoolId);
                        bool openSlot = CountActiveGuestsInRealm(st, tr.Id) < AW3SchoolRules.MaxGuestMinistersPerRealm;
                        bool receptive = tr.Ruler != null && tr.Ruler.Intelligence >= 10;
                        float dist = curCity != null ? w.Distance(curCity.Tile, target.Tile) : 10f;
                        travelPool.Add(new AW3TravelCandidate(
                            target.Id, tr.Id, target.PopulationCount(), target.IsCapital(),
                            underrep, rivals, receptive, openSlot, tr.Wars.Count > 0, dist));
                    }
                    var dest = AW3SchoolRules.SelectTravelDestination(
                        p.Id, mem.ResidenceCityId, mem.PreviousCityId, mem.LastTravelYear, w.Year, travelPool);
                    if (dest.HasValue)
                    {
                        mem.PreviousCityId = mem.ResidenceCityId;
                        mem.ResidenceCityId = dest.Value.CityId;
                        mem.LastTravelYear = w.Year;
                        var destCity = CityById(w, dest.Value.CityId);
                        if (destCity != null && destCity.Alive && p.Throne == null)
                            p.City = destCity;
                    }
                }

                // Lectures: boost local city school ledger + reputation + promote gifted disciples!
                if (lecturesDone >= AW3SchoolRules.MaxWorldLecturesPerYear) continue;
                int cd = mem.Standing == AW3SchoolStanding.CanonicalMaster
                    ? AW3SchoolRules.CanonicalLectureCooldownYears
                    : AW3SchoolRules.LaterLectureCooldownYears;
                if (mem.LastLectureYear >= 0 && w.Year - mem.LastLectureYear < cd) continue;

                var lecCity = CityById(w, mem.ResidenceCityId) ?? p.City;
                if (lecCity == null || !lecCity.Alive || lecCity.Realm == null || !lecCity.Realm.Alive) continue;

                float synergy = SchoolSynergyMultiplier(lecCity.Realm, mem.SchoolId);
                var ledger = GetOrCreateLedger(st, lecCity.Id, mem.SchoolId);
                float baseGain = mem.Standing == AW3SchoolStanding.CanonicalMaster ? 0.14f : 0.08f;
                ledger.Tradition = AW3SchoolRules.Clamp01(ledger.Tradition + baseGain * 0.45f * synergy);
                ledger.ActivePresence = AW3SchoolRules.Clamp01(ledger.ActivePresence + baseGain * 0.85f * synergy);
                ledger.Momentum = AW3SchoolRules.Clamp01(ledger.Momentum + baseGain * 1.10f * synergy);
                ledger.LastLectureYear = w.Year;
                ledger.FollowerEstimate += (int)Math.Round((45 + mem.Reputation * 0.9f) * synergy);

                mem.LastLectureYear = w.Year;
                mem.LecturesGiven++;
                mem.Reputation = Math.Min(100f, mem.Reputation + 2.5f);
                p.AddRenown(8);
                if (st.Schools.TryGetValue(mem.SchoolId, out var sRec))
                    sRec.Prestige = Math.Min(100f, sRec.Prestige + 1.2f * synergy);
                lecturesDone++;
            }
        }

        static void RunGuestMinisterAppointments(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            if (enabledRealms.Count < 2) return;

            var activeGuestIds = new HashSet<int>();
            for (int i = 0; i < st.GuestMinisters.Count; i++)
                if (st.GuestMinisters[i].Active) activeGuestIds.Add(st.GuestMinisters[i].PersonId);

            var teachers = CollectQualifiedTeachers(w, st);
            if (teachers.Count == 0) return;

            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var host = enabledRealms[rIdx];
                if (host.Capital == null || !host.Capital.Alive) continue;
                int currentGuests = CountActiveGuestsInRealm(st, host.Id);
                if (currentGuests >= AW3SchoolRules.MaxGuestMinistersPerRealm) continue;

                // Prefer qualified foreign scholars already visiting host realm; fallback to inviting a renowned scholar from another enabled realm.
                AW3ScholarMembership best = null;
                float bestScore = -1f;
                for (int i = 0; i < teachers.Count; i++)
                {
                    var m = teachers[i];
                    if (activeGuestIds.Contains(m.PersonId)) continue;
                    if (m.HomeRealmId == host.Id) continue; // True 游学客卿 comes from another polity!
                    var p = PersonById(w, m.PersonId);
                    if (p == null || !p.Alive || p.IsRuler() || p.IsCityLeader()) continue;

                    var resCity = CityById(w, m.ResidenceCityId);
                    bool alreadyInHost = resCity != null && resCity.Realm == host;
                    // Either already residing in host, or a notable scholar invited abroad.
                    if (!alreadyInHost && m.Reputation < 32f) continue;

                    float score = m.Reputation * 0.65f + p.Intelligence * 2.2f + p.Diplomacy * 1.5f + (alreadyInHost ? 22f : 0f);
                    if (m.Standing == AW3SchoolStanding.CanonicalMaster) score += 15f;
                    if (score > bestScore || (Math.Abs(score - bestScore) < 1e-3f && best != null && m.PersonId < best.PersonId))
                    {
                        best = m;
                        bestScore = score;
                    }
                }

                if (best == null) continue;
                var scholar = PersonById(w, best.PersonId);
                var originRealm = best.HomeRealmId >= 0 && best.HomeRealmId < w.Realms.Count ? w.Realms[best.HomeRealmId] : null;
                var schoolDef = AW3SchoolCatalog.FindSchool(best.SchoolId);
                int termYears = AW3SchoolRules.GuestTermYears(scholar.Id, host.Id, w.Year);

                int officeIdx = schoolDef != null && schoolDef.PreferredOffices.Length > 0
                    ? Math.Abs(scholar.Id + host.Id) % schoolDef.PreferredOffices.Length
                    : 0;
                string officeId = schoolDef != null && schoolDef.PreferredOffices.Length > 0 ? schoolDef.PreferredOffices[officeIdx] : "guest_minister";
                string officeTitle = schoolDef != null && schoolDef.PreferredOfficeTitles.Length > officeIdx
                    ? schoolDef.PreferredOfficeTitles[officeIdx]
                    : "客卿大夫";

                // Move scholar to host capital for tenure.
                best.PreviousCityId = best.ResidenceCityId;
                best.ResidenceCityId = host.Capital.Id;
                best.LastTravelYear = w.Year;
                if (scholar.Throne == null) scholar.City = host.Capital;

                string scholarName = ScholarDisplayName(w, scholar.Id);
                var rec = new AW3GuestMinisterRecord
                {
                    RecordId = w.AW3.TakeId(),
                    PersonId = scholar.Id,
                    PersonName = scholarName,
                    SchoolId = best.SchoolId,
                    OriginRealmId = originRealm != null ? originRealm.Id : best.HomeRealmId,
                    OriginRealmName = originRealm != null ? originRealm.Name : "诸夏",
                    HostRealmId = host.Id,
                    HostRealmName = host.Name,
                    HostCityId = host.Capital.Id,
                    OfficeId = officeId,
                    OfficeTitle = officeTitle,
                    StartMonth = w.Month,
                    TermEndMonth = w.Month + termYears * 12,
                    EndedMonth = -1,
                    Active = true,
                    Renewals = 0,
                    EndReason = "",
                    ContributionScore = 10f
                };
                st.GuestMinisters.Add(rec);
                activeGuestIds.Add(scholar.Id);

                // Boost host capital ledger for this guest minister's school!
                var led = GetOrCreateLedger(st, host.Capital.Id, best.SchoolId);
                led.ActivePresence = AW3SchoolRules.Clamp01(led.ActivePresence + 0.16f);
                led.Momentum = AW3SchoolRules.Clamp01(led.Momentum + 0.14f);
                led.FollowerEstimate += 55;

                string sName = AW3SchoolCatalog.SchoolName(best.SchoolId);
                string evText = $"游学客卿：{sName}{scholarName}（原籍{rec.OriginRealmName}）入仕{host.Name}，拜为{officeTitle}（任期 {termYears} 年）。";
                AW3ChronicleBridge.RecordRealmEvent(w, host, PolityEventCategory.Culture, evText,
                    postToNews: true, targetPersonId: scholar.Id, targetCityId: host.Capital.Id);
            }
        }

        static void ProcessActiveGuestMinisters(EmpireWorld w, AW3SchoolWorldState st)
        {
            for (int i = 0; i < st.GuestMinisters.Count; i++)
            {
                var g = st.GuestMinisters[i];
                if (g == null || !g.Active) continue;

                var person = PersonById(w, g.PersonId);
                var host = g.HostRealmId >= 0 && g.HostRealmId < w.Realms.Count ? w.Realms[g.HostRealmId] : null;
                bool personAlive = person != null && person.Alive;
                bool hostAlive = host != null && host.Alive;

                if (personAlive && hostAlive)
                {
                    g.ContributionScore += 0.35f + person.Intelligence * 0.04f;
                    if (w.Month % 6 == 0) person.AddRenown(2);
                    if (host.Capital != null && host.Capital.Id < w.Ledger.Cities.Count)
                    {
                        var cityBook = w.Ledger.Cities[host.Capital.Id];
                        if (cityBook.Stability < 82f) cityBook.Stability = Math.Min(82f, cityBook.Stability + 0.08f);
                    }
                    if (w.Month < g.TermEndMonth) continue;

                    // Term expired: evaluate renewal via AW3 SchoolGuestOfficeRules.ShouldRenew!
                    float rep = st.Memberships.TryGetValue(g.PersonId, out var mem) ? mem.Reputation : 40f;
                    float receptiveness = host.Ruler != null ? Math.Min(1f, host.Ruler.Diplomacy / 18f) : 0.5f;
                    if (AW3SchoolRules.ShouldRenewGuestTerm(rep, receptiveness, hostAlive, personAlive, g.Renewals))
                    {
                        int extYears = AW3SchoolRules.GuestTermYears(person.Id, host.Id, w.Year + g.Renewals + 1);
                        g.TermEndMonth = w.Month + extYears * 12;
                        g.Renewals++;
                        if (mem != null) mem.Reputation = Math.Min(100f, mem.Reputation + 4f);
                        continue;
                    }
                }

                // Close guest minister tenure cleanly.
                g.Active = false;
                g.EndedMonth = w.Month;
                g.EndReason = !hostAlive ? "主国覆灭" : !personAlive ? "卒于任所" : "任满致仕";

                if (personAlive && st.Memberships.TryGetValue(g.PersonId, out var m))
                {
                    m.Reputation = Math.Min(100f, m.Reputation + 5f);
                    // Return home if origin realm still stands.
                    var origin = g.OriginRealmId >= 0 && g.OriginRealmId < w.Realms.Count ? w.Realms[g.OriginRealmId] : null;
                    if (origin != null && origin.Alive && origin.Capital != null && person.Throne == null)
                    {
                        m.PreviousCityId = m.ResidenceCityId;
                        m.ResidenceCityId = origin.Capital.Id;
                        person.City = origin.Capital;
                    }
                }

                if (hostAlive)
                {
                    string sName = AW3SchoolCatalog.SchoolName(g.SchoolId);
                    string text = $"{sName}客卿{g.PersonName}（{g.OfficeTitle}）{g.EndReason}，在任贡献 {g.ContributionScore:F0}。";
                    AW3ChronicleBridge.RecordRealmEvent(w, host, PolityEventCategory.Culture, text,
                        postToNews: false, targetPersonId: g.PersonId, targetCityId: g.HostCityId);
                }
            }
        }

        static void RunSchoolDebates(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            if (st.Schools.Count < 2) return;

            // Group living scholars by city (and fallback by realm capital) to find rival pairs.
            var byRealm = new Dictionary<int, List<AW3ScholarMembership>>();
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || m.Standing < AW3SchoolStanding.Disciple) continue;
                var p = PersonById(w, m.PersonId);
                if (p == null || !p.Alive) continue;
                var c = CityById(w, m.ResidenceCityId) ?? p.City;
                if (c == null || !c.Alive || c.Realm == null || !c.Realm.Alive) continue;
                if (!AW3FeatureGate.IsEnabledForRealm(w, c.Realm, AW3FeatureGate.SchoolsFeature)) continue;
                if (!byRealm.TryGetValue(c.Realm.Id, out var list))
                    byRealm[c.Realm.Id] = list = new List<AW3ScholarMembership>();
                list.Add(m);
            }

            bool anyContending = false;
            for (int i = 0; i < enabledRealms.Count; i++)
                if (IsCultureContending(enabledRealms[i])) { anyContending = true; break; }
            int maxDebates = AW3SchoolRules.MaxWorldDebatesPerYear + (anyContending ? 1 : 0);

            int debatesHeld = 0;
            for (int rIdx = 0; rIdx < enabledRealms.Count && debatesHeld < maxDebates; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                if (!byRealm.TryGetValue(realm.Id, out var members) || members.Count < 2) continue;

                // Sort highest reputation/standing first, pick two from distinct schools!
                members.Sort((a, b) =>
                {
                    int c = b.Standing.CompareTo(a.Standing);
                    if (c != 0) return c;
                    c = b.Reputation.CompareTo(a.Reputation);
                    return c != 0 ? c : a.PersonId.CompareTo(b.PersonId);
                });

                AW3ScholarMembership first = null, second = null;
                // Prefer same-city rivals; fall back to two schools within the same realm (held at capital).
                for (int i = 0; i < members.Count && first == null; i++)
                {
                    for (int j = i + 1; j < members.Count; j++)
                    {
                        if (string.Equals(members[i].SchoolId, members[j].SchoolId, StringComparison.Ordinal)) continue;
                        if (members[i].ResidenceCityId == members[j].ResidenceCityId)
                        {
                            first = members[i]; second = members[j]; break;
                        }
                    }
                }
                if (first == null)
                {
                    first = members[0];
                    for (int j = 1; j < members.Count; j++)
                    {
                        if (!string.Equals(members[j].SchoolId, first.SchoolId, StringComparison.Ordinal))
                        {
                            second = members[j];
                            break;
                        }
                    }
                }
                if (first == null || second == null) continue;

                var p1 = PersonById(w, first.PersonId);
                var p2 = PersonById(w, second.PersonId);
                if (p1 == null || p2 == null) continue;

                var venueCity = CityById(w, first.ResidenceCityId) ?? realm.Capital;
                if (venueCity == null || !venueCity.Alive) continue;

                string topicId = AW3SchoolRules.SelectDebateTopic(first.SchoolId, second.SchoolId, w.Year + realm.Id * 7 + first.PersonId);
                string topicName = AW3DebateTopicId.DisplayName(topicId);

                var def1 = AW3SchoolCatalog.FindSchool(first.SchoolId);
                var def2 = AW3SchoolCatalog.FindSchool(second.SchoolId);
                var led1 = GetOrCreateLedger(st, venueCity.Id, first.SchoolId);
                var led2 = GetOrCreateLedger(st, venueCity.Id, second.SchoolId);

                var prof1 = new AW3DebateSpeakerProfile(
                    p1.Id, first.SchoolId, first.Reputation,
                    AW3SchoolRules.ScaleTalentTo100(p1.Intelligence),
                    AW3SchoolRules.ScaleTalentTo100(p1.Diplomacy),
                    AW3SchoolRules.ScaleTalentTo100(p1.Warfare),
                    AW3SchoolRules.ScaleTalentTo100(p1.Stewardship),
                    CountDirectDisciples(st, p1.Id), first.DebateWins, def1?.CoreTopics);
                var prof2 = new AW3DebateSpeakerProfile(
                    p2.Id, second.SchoolId, second.Reputation,
                    AW3SchoolRules.ScaleTalentTo100(p2.Intelligence),
                    AW3SchoolRules.ScaleTalentTo100(p2.Diplomacy),
                    AW3SchoolRules.ScaleTalentTo100(p2.Warfare),
                    AW3SchoolRules.ScaleTalentTo100(p2.Stewardship),
                    CountDirectDisciples(st, p2.Id), second.DebateWins, def2?.CoreTopics);

                double score1 = AW3SchoolRules.ScoreDebateSpeaker(prof1, topicId, led1, w.Chance(StreamDebate, p1.Id, w.Year));
                double score2 = AW3SchoolRules.ScoreDebateSpeaker(prof2, topicId, led2, w.Chance(StreamDebate, p2.Id, w.Year + 13));
                var outcome = AW3SchoolRules.ResolveDebateOutcome(score1, score2);

                var d1 = AW3SchoolRules.DebateDeltas(outcome, true);
                var d2 = AW3SchoolRules.DebateDeltas(outcome, false);
                ApplyDebateDeltas(st, venueCity.Id, first, p1, d1, outcome == AW3DebateOutcome.NarrowFirstWin || outcome == AW3DebateOutcome.DecisiveFirstWin);
                ApplyDebateDeltas(st, venueCity.Id, second, p2, d2, outcome == AW3DebateOutcome.NarrowSecondWin || outcome == AW3DebateOutcome.DecisiveSecondWin);

                string s1Name = AW3SchoolCatalog.SchoolName(first.SchoolId);
                string s2Name = AW3SchoolCatalog.SchoolName(second.SchoolId);
                string p1Name = ScholarDisplayName(w, p1.Id);
                string p2Name = ScholarDisplayName(w, p2.Id);
                string outcomeText;
                float shift = Math.Abs(d1.schoolPrestige);
                switch (outcome)
                {
                    case AW3DebateOutcome.DecisiveFirstWin:
                        outcomeText = $"{s1Name}{p1Name}辞锋折服众人，大胜{s2Name}{p2Name}";
                        break;
                    case AW3DebateOutcome.NarrowFirstWin:
                        outcomeText = $"{s1Name}{p1Name}略胜{s2Name}{p2Name}一筹";
                        break;
                    case AW3DebateOutcome.DecisiveSecondWin:
                        outcomeText = $"{s2Name}{p2Name}力压群儒，大胜{s1Name}{p1Name}";
                        shift = Math.Abs(d2.schoolPrestige);
                        break;
                    case AW3DebateOutcome.NarrowSecondWin:
                        outcomeText = $"{s2Name}{p2Name}险胜{s1Name}{p1Name}";
                        shift = Math.Abs(d2.schoolPrestige);
                        break;
                    default:
                        outcomeText = $"{s1Name}{p1Name}与{s2Name}{p2Name}难分伯仲，各有所得";
                        break;
                }

                string summary = $"于{venueCity.Name}论「{topicName}」：{outcomeText}。";
                st.Debates.Add(new AW3SchoolDebateRecord
                {
                    DebateId = w.AW3.TakeId(),
                    Month = w.Month,
                    CityId = venueCity.Id,
                    CityName = venueCity.Name,
                    RealmId = realm.Id,
                    RealmName = realm.Name,
                    TopicId = topicId,
                    TopicName = topicName,
                    FirstSchoolId = first.SchoolId,
                    SecondSchoolId = second.SchoolId,
                    FirstSpeakerId = p1.Id,
                    FirstSpeakerName = p1Name,
                    SecondSpeakerId = p2.Id,
                    SecondSpeakerName = p2Name,
                    FirstScore = (float)score1,
                    SecondScore = (float)score2,
                    Outcome = outcome,
                    PrestigeShift = shift,
                    Summary = summary
                });

                AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Culture,
                    $"学派大辩论（{topicName}）：{outcomeText}（{venueCity.Name}）。",
                    postToNews: outcome == AW3DebateOutcome.DecisiveFirstWin || outcome == AW3DebateOutcome.DecisiveSecondWin,
                    targetPersonId: score1 >= score2 ? p1.Id : p2.Id,
                    targetCityId: venueCity.Id);

                debatesHeld++;
            }
        }

        static void ApplyDebateDeltas(
            AW3SchoolWorldState st, int cityId, AW3ScholarMembership mem, Person person,
            (float tradition, float active, float momentum, float reputation, float schoolPrestige) d, bool won)
        {
            var led = GetOrCreateLedger(st, cityId, mem.SchoolId);
            led.Tradition = AW3SchoolRules.Clamp01(led.Tradition + d.tradition);
            led.ActivePresence = AW3SchoolRules.Clamp01(led.ActivePresence + d.active);
            led.Momentum = AW3SchoolRules.Clamp01(led.Momentum + d.momentum);
            if (won)
            {
                mem.DebateWins++;
                led.FollowerEstimate += 40;
                person.AddRenown(14);
            }
            mem.Reputation = Math.Max(0f, Math.Min(100f, mem.Reputation + d.reputation));
            if (st.Schools.TryGetValue(mem.SchoolId, out var sRec))
                sRec.Prestige = Math.Max(5f, Math.Min(100f, sRec.Prestige + d.schoolPrestige));
        }

        static void RunDecayAndSnapshots(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            // Decay city ledgers & prune dead cities.
            var keys = new List<string>(st.CityLedgers.Keys);
            keys.Sort(StringComparer.Ordinal);
            var followerTotals = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < keys.Count; i++)
            {
                var led = st.CityLedgers[keys[i]];
                var city = CityById(w, led.CityId);
                if (city == null || !city.Alive || city.Realm == null || !city.Realm.Alive)
                {
                    st.CityLedgers.Remove(keys[i]);
                    continue;
                }
                bool hasAcad = HasAcademy(st, city.Id, led.SchoolId);
                float mult = SchoolSynergyMultiplier(city.Realm, led.SchoolId);
                AW3SchoolRules.DecayLedger(led, hasAcad, mult);
                if (led.CombinedInfluence < 0.005f && !hasAcad)
                {
                    st.CityLedgers.Remove(keys[i]);
                    continue;
                }
                int est = Math.Max(10, (int)Math.Round(city.PopulationCount() * 0.12f * led.CombinedInfluence));
                led.FollowerEstimate = Math.Max(est, (int)(led.FollowerEstimate * 0.92f));
                followerTotals.TryGetValue(led.SchoolId, out int ft);
                followerTotals[led.SchoolId] = ft + led.FollowerEstimate;
            }

            foreach (var kv in st.Schools)
            {
                followerTotals.TryGetValue(kv.Key, out int total);
                kv.Value.TotalFollowers = total;
            }

            // Recompute realm snapshots & 7-axis AI policy weights.
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                var weightsBySchool = new Dictionary<string, float>(StringComparer.Ordinal);

                for (int cIdx = 0; cIdx < realm.Cities.Count; cIdx++)
                {
                    var city = realm.Cities[cIdx];
                    if (city == null || !city.Alive) continue;
                    float cityWeight = 1f + Math.Min(4f, city.PopulationCount() / 1500f) + (city.IsCapital() ? 1.5f : 0f);
                    for (int sIdx = 0; sIdx < AW3SchoolCatalog.Schools.Count; sIdx++)
                    {
                        string sid = AW3SchoolCatalog.Schools[sIdx].Id;
                        if (!st.CityLedgers.TryGetValue(AW3SchoolWorldState.LedgerKey(city.Id, sid), out var led)) continue;
                        if (led.CombinedInfluence <= 0.001f) continue;
                        weightsBySchool.TryGetValue(sid, out float cur);
                        weightsBySchool[sid] = cur + led.CombinedInfluence * cityWeight;
                    }
                }

                // Active guest ministers directly amplify their school's voice at court!
                int activeGuests = 0;
                for (int gIdx = 0; gIdx < st.GuestMinisters.Count; gIdx++)
                {
                    var g = st.GuestMinisters[gIdx];
                    if (g == null || !g.Active || g.HostRealmId != realm.Id) continue;
                    activeGuests++;
                    weightsBySchool.TryGetValue(g.SchoolId, out float cur);
                    weightsBySchool[g.SchoolId] = cur + 0.55f;
                }

                float totalWeight = 0f;
                foreach (var kv in weightsBySchool) totalWeight += kv.Value;

                var shares = new Dictionary<string, float>(StringComparer.Ordinal);
                string dominantId = "";
                float dominantShare = 0f;
                if (totalWeight > 1e-5f)
                {
                    foreach (var kv in weightsBySchool.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal))
                    {
                        float sh = kv.Value / totalWeight;
                        shares[kv.Key] = sh;
                        if (string.IsNullOrEmpty(dominantId))
                        {
                            dominantId = kv.Key;
                            dominantShare = sh;
                        }
                    }
                }

                var policy = AW3SchoolRules.AggregatePolicyWeights(shares);
                var snap = new AW3RealmSchoolSnapshot
                {
                    RealmId = realm.Id,
                    DominantSchoolId = dominantId,
                    DominantShare = dominantShare,
                    SchoolShares = shares,
                    Livelihood = policy.Livelihood,
                    War = policy.War,
                    Aggression = policy.Aggression,
                    Peace = policy.Peace,
                    Order = policy.Order,
                    Commerce = policy.Commerce,
                    Technology = policy.Technology,
                    Contending = IsCultureContending(realm),
                    OrthodoxSchoolId = OrthodoxSchoolIdFor(realm),
                    ActiveAcademies = GetRealmAcademies(w, realm.Id).Count,
                    ActiveGuestMinisters = activeGuests,
                    UpdatedMonth = w.Month
                };
                st.RealmSnapshots[realm.Id] = snap;
            }
        }

        static void TrimHistory(AW3SchoolWorldState st)
        {
            if (st.Debates.Count > AW3SchoolWorldState.MaxPersistedDebates)
                st.Debates.RemoveRange(0, st.Debates.Count - AW3SchoolWorldState.MaxPersistedDebates);

            int inactiveCount = 0;
            for (int i = 0; i < st.GuestMinisters.Count; i++)
                if (!st.GuestMinisters[i].Active) inactiveCount++;
            if (inactiveCount > AW3SchoolWorldState.MaxPersistedHistoricalGuests)
            {
                int toDrop = inactiveCount - AW3SchoolWorldState.MaxPersistedHistoricalGuests;
                for (int i = 0; i < st.GuestMinisters.Count && toDrop > 0; )
                {
                    if (!st.GuestMinisters[i].Active)
                    {
                        st.GuestMinisters.RemoveAt(i);
                        toDrop--;
                    }
                    else i++;
                }
            }
        }

        // ---------- Helpers ----------

        static float SchoolSynergyMultiplier(Realm realm, string schoolId)
        {
            string orthodox = OrthodoxSchoolIdFor(realm);
            if (!string.IsNullOrEmpty(orthodox))
                return string.Equals(orthodox, schoolId, StringComparison.Ordinal) ? 1.50f : 0.70f;
            return IsCultureContending(realm) ? 1.35f : 1.0f;
        }

        static bool IsCultureContending(Realm realm)
        {
            try
            {
                string cid = AW3FeatureGate.ResolveCultureFamily(realm);
                if (!string.IsNullOrEmpty(cid) && AncientSchoolsSystem.Contending(cid)) return true;
            }
            catch { }
            // Also reflect Contending naturally once 3+ AW3 schools are active without an orthodoxy!
            if (realm?.World?.AW3?.Schools != null && realm.World.AW3.Schools.Schools.Count >= 3 &&
                string.IsNullOrEmpty(OrthodoxSchoolIdFor(realm)))
                return true;
            return false;
        }

        static string OrthodoxSchoolIdFor(Realm realm)
        {
            try
            {
                string cid = AW3FeatureGate.ResolveCultureFamily(realm);
                if (!string.IsNullOrEmpty(cid))
                {
                    var ortho = AncientSchoolsSystem.Orthodox(cid);
                    if (ortho.HasValue)
                        return AW3SchoolCatalog.FindSchoolByIdeologyName(ortho.Value.ToString()) ?? "";
                }
            }
            catch { }
            return "";
        }

        static void EnsureOrUpgradeAcademy(EmpireWorld w, AW3SchoolWorldState st, string schoolId, City city, Realm realm)
        {
            for (int i = 0; i < st.Academies.Count; i++)
            {
                var existing = st.Academies[i];
                if (existing.CityId == city.Id && string.Equals(existing.SchoolId, schoolId, StringComparison.Ordinal))
                {
                    existing.Level = Math.Min(3, existing.Level + 1);
                    existing.RealmId = realm.Id;
                    existing.StudentTally += 30;
                    return;
                }
            }
            var def = AW3SchoolCatalog.FindSchool(schoolId);
            string title = def != null ? def.AcademyTitle : "书院";
            st.Academies.Add(new AW3AcademyRecord
            {
                AcademyId = w.AW3.TakeId(),
                SchoolId = schoolId,
                CityId = city.Id,
                RealmId = realm.Id,
                Name = city.Name + title,
                FoundedMonth = w.Month,
                Level = 1,
                ScholarCount = 1,
                StudentTally = 60,
                LastLectureYear = w.Year
            });
        }

        static bool HasAcademy(AW3SchoolWorldState st, int cityId, string schoolId)
        {
            for (int i = 0; i < st.Academies.Count; i++)
                if (st.Academies[i].CityId == cityId && string.Equals(st.Academies[i].SchoolId, schoolId, StringComparison.Ordinal))
                    return true;
            return false;
        }

        static int CountCityAcademies(AW3SchoolWorldState st, int cityId)
        {
            int c = 0;
            for (int i = 0; i < st.Academies.Count; i++)
                if (st.Academies[i].CityId == cityId) c++;
            return c;
        }

        static int CountActiveGuestsInRealm(AW3SchoolWorldState st, int realmId)
        {
            int c = 0;
            for (int i = 0; i < st.GuestMinisters.Count; i++)
                if (st.GuestMinisters[i].Active && st.GuestMinisters[i].HostRealmId == realmId) c++;
            return c;
        }

        static int CountDirectDisciples(AW3SchoolWorldState st, int mentorPersonId)
        {
            if (mentorPersonId < 0) return 0;
            int c = 0;
            foreach (var kv in st.Memberships)
                if (kv.Value.Active && kv.Value.MentorPersonId == mentorPersonId) c++;
            return c;
        }

        static int CountCitySchoolScholars(EmpireWorld w, AW3SchoolWorldState st, int cityId, string schoolId)
        {
            int c = 0;
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (!m.Active || m.ResidenceCityId != cityId || !string.Equals(m.SchoolId, schoolId, StringComparison.Ordinal)) continue;
                var p = PersonById(w, m.PersonId);
                if (p != null && p.Alive) c++;
            }
            return c;
        }

        static int CountCityOtherSchoolScholars(EmpireWorld w, AW3SchoolWorldState st, int cityId, string schoolId)
        {
            int c = 0;
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (!m.Active || m.ResidenceCityId != cityId || string.Equals(m.SchoolId, schoolId, StringComparison.Ordinal)) continue;
                var p = PersonById(w, m.PersonId);
                if (p != null && p.Alive) c++;
            }
            return c;
        }

        static List<AW3ScholarMembership> CollectQualifiedTeachers(EmpireWorld w, AW3SchoolWorldState st)
        {
            var list = new List<AW3ScholarMembership>();
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || m.Standing < AW3SchoolStanding.Teacher) continue;
                var p = PersonById(w, m.PersonId);
                if (p != null && p.Alive) list.Add(m);
            }
            list.Sort((a, b) =>
            {
                int c = b.Standing.CompareTo(a.Standing);
                if (c != 0) return c;
                c = b.Reputation.CompareTo(a.Reputation);
                return c != 0 ? c : a.PersonId.CompareTo(b.PersonId);
            });
            return list;
        }

        static AW3CitySchoolLedger GetOrCreateLedger(AW3SchoolWorldState st, int cityId, string schoolId)
        {
            string key = AW3SchoolWorldState.LedgerKey(cityId, schoolId);
            if (!st.CityLedgers.TryGetValue(key, out var ledger))
            {
                ledger = new AW3CitySchoolLedger { CityId = cityId, SchoolId = schoolId };
                st.CityLedgers[key] = ledger;
            }
            return ledger;
        }

        static Clan FindOrCreateClan(EmpireWorld w, string surname)
        {
            string clean = string.IsNullOrWhiteSpace(surname) ? "华" : surname.Trim();
            for (int i = 0; i < w.Clans.Count; i++)
                if (string.Equals(w.Clans[i].Surname, clean, StringComparison.Ordinal))
                    return w.Clans[i];
            return WorldOps.NewClan(w, clean);
        }

        static Person PersonById(EmpireWorld w, int id) =>
            id >= 0 && id < w.People.Count ? w.People[id] : null;

        static City CityById(EmpireWorld w, int id) =>
            id >= 0 && id < w.Cities.Count ? w.Cities[id] : null;
    }
}
