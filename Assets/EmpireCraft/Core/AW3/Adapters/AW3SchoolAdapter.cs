using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;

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
            ProcessActiveJourneys(w, st);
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
                // Keep existing state consistent if all enabled realms fell.
                ProcessMasterDeathsAndSuccession(w, st);
                ProcessActiveJourneys(w, st);
                ProcessActiveGuestMinisters(w, st);
                return;
            }

            st.EligibleYear++;

            // Staged annual pipeline:
            //   Arrivals -> Descent -> AcademyExpansion -> EliteEnrollment -> TravelDispatch&Lecture -> GuestOffice -> InAcademyDebates&Exchanges -> CoPresenceInfluence -> Decay&Snapshot -> ForeignAdoption
            ProcessMasterDeathsAndSuccession(w, st);
            ProcessActiveJourneys(w, st);
            RunCanonicalDescent(w, st, enabledRealms);
            RunAcademyExpansion(w, st, enabledRealms);
            RunEliteEnrollment(w, st, enabledRealms);
            RunTravelAndLectures(w, st, enabledRealms);
            RunGuestMinisterAppointments(w, st, enabledRealms);
            RunSchoolDebates(w, st, enabledRealms);
            RunCrossCivDiffusionAndInfluence(w, st, enabledRealms);
            RunDecayAndSnapshots(w, st, enabledRealms);
            RunForeignSchoolAdoption(w, st, enabledRealms);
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

        public static AW3SchoolDebateRecord GetCityLatestDebate(EmpireWorld w, int cityId)
        {
            if (w?.AW3?.Schools?.Debates == null || cityId < 0) return null;
            var src = w.AW3.Schools.Debates;
            for (int i = src.Count - 1; i >= 0; i--)
            {
                var d = src[i];
                if (d != null && d.CityId == cityId) return d;
            }
            return null;
        }

        public static AW3SchoolDebateRecord GetAcademyLatestDebate(EmpireWorld w, long academyId)
        {
            if (w?.AW3?.Schools?.Debates == null || academyId <= 0) return null;
            var src = w.AW3.Schools.Debates;
            for (int i = src.Count - 1; i >= 0; i--)
            {
                var d = src[i];
                if (d != null && d.AcademyId == academyId) return d;
            }
            return null;
        }

        // Sessions are resolved and dated by campaign month. The history windows keep
        // their full archive. A map venue only advertises a session during that month.
        public static AW3SchoolDebateRecord GetActiveAcademyDebate(EmpireWorld w, int cityId, long academyId)
        {
            if (!AW3Systems.Enabled || cityId < 0 || academyId <= 0 || w?.AW3?.Schools == null) return null;
            var academy = FindAcademyById(w.AW3.Schools, academyId);
            if (academy == null || academy.CityId != cityId || CityById(w, cityId)?.Alive != true) return null;
            var debate = GetAcademyLatestDebate(w, academyId);
            return debate != null && debate.BothPresentVerified && debate.CityId == cityId && debate.Month == w.Month
                ? debate : null;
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

        public static AW3AcademyRecord GetCityPrimaryAcademy(EmpireWorld w, int cityId)
        {
            if (w?.AW3?.Schools == null || cityId < 0) return null;
            AW3AcademyRecord best = null;
            var list = w.AW3.Schools.Academies;
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                if (a == null || a.CityId != cityId) continue;
                if (best == null || a.Level > best.Level ||
                    (a.Level == best.Level && a.StudentTally > best.StudentTally) ||
                    (a.Level == best.Level && a.StudentTally == best.StudentTally && a.AcademyId < best.AcademyId))
                    best = a;
            }
            return best;
        }

        public static List<AW3ScholarMembership> GetAcademyPresentScholars(EmpireWorld w, long academyId)
        {
            var list = new List<AW3ScholarMembership>();
            if (w?.AW3?.Schools == null || academyId < 0) return list;
            AW3AcademyRecord acad = null;
            for (int i = 0; i < w.AW3.Schools.Academies.Count; i++)
                if (w.AW3.Schools.Academies[i].AcademyId == academyId) { acad = w.AW3.Schools.Academies[i]; break; }
            if (acad == null) return list;
            foreach (var kv in w.AW3.Schools.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || m.InTransit) continue;
                if (m.ResidenceCityId != acad.CityId) continue;
                var p = PersonById(w, m.PersonId);
                if (p == null || !p.Alive) continue;
                if (m.CurrentAcademyId == academyId ||
                    (m.CurrentAcademyId < 0 && string.Equals(m.SchoolId, acad.SchoolId, StringComparison.Ordinal)))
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

        public static List<AW3ScholarJourneyRecord> GetActiveJourneys(EmpireWorld w, int realmId = -1)
        {
            var list = new List<AW3ScholarJourneyRecord>();
            if (w?.AW3?.Schools?.Journeys == null) return list;
            var src = w.AW3.Schools.Journeys;
            for (int i = 0; i < src.Count; i++)
            {
                var j = src[i];
                if (j == null || !j.Active) continue;
                if (realmId >= 0)
                {
                    var fc = CityById(w, j.FromCityId);
                    var tc = CityById(w, j.ToCityId);
                    if ((fc == null || fc.Realm == null || fc.Realm.Id != realmId) &&
                        (tc == null || tc.Realm == null || tc.Realm.Id != realmId))
                        continue;
                }
                list.Add(j);
            }
            list.Sort((a, b) => a.ArrivalMonth.CompareTo(b.ArrivalMonth) != 0 ? a.ArrivalMonth.CompareTo(b.ArrivalMonth) : a.JourneyId.CompareTo(b.JourneyId));
            return list;
        }

        public static List<AW3ScholarJourneyRecord> GetRecentJourneys(EmpireWorld w, int realmId = -1, int limit = 24)
        {
            var list = new List<AW3ScholarJourneyRecord>();
            if (w?.AW3?.Schools?.Journeys == null) return list;
            var src = w.AW3.Schools.Journeys;
            for (int i = src.Count - 1; i >= 0 && list.Count < limit; i--)
            {
                var j = src[i];
                if (j == null) continue;
                if (realmId >= 0)
                {
                    var fc = CityById(w, j.FromCityId);
                    var tc = CityById(w, j.ToCityId);
                    if ((fc == null || fc.Realm == null || fc.Realm.Id != realmId) &&
                        (tc == null || tc.Realm == null || tc.Realm.Id != realmId))
                        continue;
                }
                list.Add(j);
            }
            list.Sort((a, b) => b.Active.CompareTo(a.Active) != 0 ? b.Active.CompareTo(a.Active) : b.DepartureMonth.CompareTo(a.DepartureMonth));
            return list;
        }

        public static List<AW3ScholarJourneyRecord> GetJourneysBetweenCities(EmpireWorld w, int cityA, int cityB)
        {
            var list = new List<AW3ScholarJourneyRecord>();
            if (w?.AW3?.Schools?.Journeys == null || cityA < 0 || cityB < 0) return list;
            var src = w.AW3.Schools.Journeys;
            for (int i = 0; i < src.Count; i++)
            {
                var j = src[i];
                if (j == null || !j.Active) continue;
                if ((j.FromCityId == cityA && j.ToCityId == cityB) || (j.FromCityId == cityB && j.ToCityId == cityA))
                    list.Add(j);
            }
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

        public static AW3LineageTreeModel BuildLineageTree(
            EmpireWorld w, string schoolId,
            int maxExtraDisciples = AW3LineageTreeLayout.DefaultMaxExtraDisciples,
            float nodeWidth = AW3LineageTreeLayout.DefaultNodeWidth,
            float nodeHeight = AW3LineageTreeLayout.DefaultNodeHeight,
            float gapX = AW3LineageTreeLayout.DefaultGapX,
            float gapY = AW3LineageTreeLayout.DefaultGapY)
        {
            return AW3LineageTreeLayout.Build(w, schoolId, maxExtraDisciples, nodeWidth, nodeHeight, gapX, gapY);
        }

        public static List<AW3SchoolInfluenceEdge> GetInfluenceEdges(EmpireWorld w, string schoolId = null, bool crossCivOnly = false)
        {
            var list = new List<AW3SchoolInfluenceEdge>();
            if (w?.AW3?.Schools?.InfluenceEdges == null) return list;
            foreach (var kv in w.AW3.Schools.InfluenceEdges)
            {
                var e = kv.Value;
                if (e == null || e.Strength <= 0.5f) continue;
                if (crossCivOnly && !e.CrossCiv) continue;
                if (!string.IsNullOrEmpty(schoolId) &&
                    !string.Equals(e.SourceSchoolId, schoolId, StringComparison.Ordinal) &&
                    !string.Equals(e.TargetSchoolId, schoolId, StringComparison.Ordinal))
                    continue;
                list.Add(e);
            }
            list.Sort((a, b) =>
            {
                int c = b.CrossCiv.CompareTo(a.CrossCiv);
                if (c != 0) return c;
                c = b.Strength.CompareTo(a.Strength);
                if (c != 0) return c;
                c = string.CompareOrdinal(a.SourceSchoolId, b.SourceSchoolId);
                return c != 0 ? c : string.CompareOrdinal(a.TargetSchoolId, b.TargetSchoolId);
            });
            return list;
        }

        public static List<AW3RealmAdoptedSchool> GetRealmAdoptedSchools(EmpireWorld w, int realmId, bool activeOnly = false)
        {
            var list = new List<AW3RealmAdoptedSchool>();
            if (w?.AW3?.Schools?.AdoptedSchoolsByRealm == null || realmId < 0) return list;
            if (!w.AW3.Schools.AdoptedSchoolsByRealm.TryGetValue(realmId, out var src) || src == null) return list;
            for (int i = 0; i < src.Count; i++)
            {
                var a = src[i];
                if (a == null) continue;
                if (activeOnly && !a.Active) continue;
                list.Add(a);
            }
            list.Sort((a, b) =>
            {
                int c = b.Active.CompareTo(a.Active);
                if (c != 0) return c;
                c = b.AdoptedMonth.CompareTo(a.AdoptedMonth);
                return c != 0 ? c : string.CompareOrdinal(a.SchoolId, b.SchoolId);
            });
            return list;
        }

        public static AW3RealmAdoptedSchool GetActiveAdoptedSchool(EmpireWorld w, int realmId)
        {
            var list = GetRealmAdoptedSchools(w, realmId, activeOnly: true);
            return list.Count > 0 ? list[0] : null;
        }

        public static List<Realm> GetRealmsFollowingSchoolReligion(EmpireWorld w, string schoolId)
        {
            var list = new List<Realm>();
            if (w?.AW3?.Schools?.RealmSnapshots == null || string.IsNullOrEmpty(schoolId)) return list;
            for (int i = 0; i < w.LiveRealms.Count; i++)
            {
                var r = w.LiveRealms[i];
                if (r == null || !r.Alive) continue;
                if (w.AW3.Schools.RealmSnapshots.TryGetValue(r.Id, out var snap) &&
                    snap != null && string.Equals(snap.StateReligionSchoolId, schoolId, StringComparison.Ordinal))
                    list.Add(r);
            }
            list.Sort((a, b) => b.Cities.Count.CompareTo(a.Cities.Count) != 0 ? b.Cities.Count.CompareTo(a.Cities.Count) : a.Id.CompareTo(b.Id));
            return list;
        }

        public static List<AW3RealmAdoptedSchool> GetAllAdoptedSchools(EmpireWorld w, bool activeOnly = true)
        {
            var list = new List<AW3RealmAdoptedSchool>();
            if (w?.AW3?.Schools?.AdoptedSchoolsByRealm == null) return list;
            foreach (var kv in w.AW3.Schools.AdoptedSchoolsByRealm)
            {
                if (kv.Value == null) continue;
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    var a = kv.Value[i];
                    if (a == null) continue;
                    if (activeOnly && !a.Active) continue;
                    var r = a.RealmId >= 0 && a.RealmId < w.Realms.Count ? w.Realms[a.RealmId] : null;
                    if (activeOnly && (r == null || !r.Alive)) continue;
                    list.Add(a);
                }
            }
            list.Sort((a, b) =>
            {
                int c = b.Active.CompareTo(a.Active);
                if (c != 0) return c;
                c = b.AdoptedMonth.CompareTo(a.AdoptedMonth);
                if (c != 0) return c;
                c = a.RealmId.CompareTo(b.RealmId);
                return c != 0 ? c : string.CompareOrdinal(a.SchoolId, b.SchoolId);
            });
            return list;
        }

        // Formal adoption of a foreign civilization's school (triggered naturally by diffusion/guests/suzerain
        // OR actively by the player via AW3SchoolsWindow). Updates capital ledger, academy, cross-civ influence,
        // realm snapshot, and NationChronicle!
        public static bool AdoptForeignSchool(
            EmpireWorld w, Realm realm, string schoolId,
            AW3AdoptionSource source = AW3AdoptionSource.RoyalDecree)
        {
            if (w?.AW3?.Schools == null || realm == null || !realm.Alive || string.IsNullOrEmpty(schoolId))
                return false;
            var schoolDef = AW3SchoolCatalog.FindSchool(schoolId);
            if (schoolDef == null) return false;
            var st = w.AW3.Schools;
            if (!st.Schools.ContainsKey(schoolId)) return false;

            AW3CivCircle realmCiv = AW3FeatureGate.ResolveRealmCivCircle(realm);
            if (schoolDef.OriginCivCircle == realmCiv) return false; // Must be a foreign civilization's school!

            if (!st.AdoptedSchoolsByRealm.TryGetValue(realm.Id, out var list))
                st.AdoptedSchoolsByRealm[realm.Id] = list = new List<AW3RealmAdoptedSchool>();

            // Already actively adopted this exact school? Allow RoyalDecree to elevate a natural adoption!
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Active && string.Equals(list[i].SchoolId, schoolId, StringComparison.Ordinal))
                {
                    if (source == AW3AdoptionSource.RoyalDecree && list[i].Source != AW3AdoptionSource.RoyalDecree)
                    {
                        list[i].Source = AW3AdoptionSource.RoyalDecree;
                        var capUp = realm.Capital ?? realm.Cities.FirstOrDefault(c => c != null && c.Alive);
                        if (capUp != null && capUp.Alive)
                        {
                            var ledUp = GetOrCreateLedger(st, capUp.Id, schoolId);
                            ledUp.Tradition = AW3SchoolRules.Clamp01(ledUp.Tradition + 0.22f);
                            ledUp.ActivePresence = AW3SchoolRules.Clamp01(ledUp.ActivePresence + 0.25f);
                            ledUp.Momentum = AW3SchoolRules.Clamp01(ledUp.Momentum + 0.22f);
                        }
                        RecomputeRealmSnapshot(w, st, realm);
                        return true;
                    }
                    return false;
                }
            }

            // Retire previous active foreign adoption cleanly (preserving history!).
            for (int i = 0; i < list.Count; i++)
                if (list[i].Active) list[i].Active = false;

            string srcCivName = AW3SchoolCatalog.CivCircleShortName(schoolDef.OriginCivCircle);
            string dstCivName = AW3SchoolCatalog.CivCircleShortName(realmCiv);
            string srcLabel = AW3SchoolRules.AdoptionSourceName(source);
            string note = $"{realm.Name}（{dstCivName}）经由{srcLabel}采纳{srcCivName}之【{schoolDef.Name}】，兼容并蓄。";

            list.Add(new AW3RealmAdoptedSchool
            {
                RealmId = realm.Id,
                SchoolId = schoolId,
                SourceCivCircle = schoolDef.OriginCivCircle,
                RealmCivCircle = realmCiv,
                AdoptedMonth = w.Month,
                Source = source,
                Active = true,
                Note = note
            });

            // Boost capital ledger & establish/upgrade branch academy for the adopted foreign school.
            var cap = realm.Capital ?? realm.Cities.FirstOrDefault(c => c != null && c.Alive);
            if (cap != null && cap.Alive)
            {
                var led = GetOrCreateLedger(st, cap.Id, schoolId);
                float boost = source == AW3AdoptionSource.RoyalDecree ? 0.45f : 0.22f;
                led.Tradition = AW3SchoolRules.Clamp01(led.Tradition + boost * 0.90f);
                led.ActivePresence = AW3SchoolRules.Clamp01(led.ActivePresence + boost);
                led.Momentum = AW3SchoolRules.Clamp01(led.Momentum + boost * 0.95f);
                led.LastLectureYear = w.Year;
                led.FollowerEstimate = Math.Max(led.FollowerEstimate + 140, 140);

                if (HasAcademy(st, cap.Id, schoolId) || CountCityAcademies(st, cap.Id) < AW3SchoolRules.MaxAcademiesPerCity)
                    EnsureOrUpgradeAcademy(w, st, schoolId, cap, realm);
            }

            // Strengthen cross-civilization influence between the adopted foreign school and this realm's native school!
            var existingSnap = GetRealmSnapshot(w, realm.Id);
            string nativePartner = existingSnap != null && !string.IsNullOrEmpty(existingSnap.DominantSchoolId) &&
                                   !string.Equals(existingSnap.DominantSchoolId, schoolId, StringComparison.Ordinal)
                ? existingSnap.DominantSchoolId
                : null;
            if (string.IsNullOrEmpty(nativePartner))
            {
                var civSchools = AW3SchoolCatalog.GetSchoolsForCiv(realmCiv);
                for (int i = 0; i < civSchools.Count; i++)
                    if (st.Schools.ContainsKey(civSchools[i].Id)) { nativePartner = civSchools[i].Id; break; }
            }
            if (!string.IsNullOrEmpty(nativePartner))
            {
                RecordSchoolInfluence(w, st, schoolId, nativePartner, 18f, fromDebate: false, outcome: null,
                    customContext: $"因{realm.Name}采纳外邦学派");
                RecordSchoolInfluence(w, st, nativePartner, schoolId, 10f, fromDebate: false, outcome: null,
                    customContext: $"因{realm.Name}会通中外学术");
            }

            if (st.Schools.TryGetValue(schoolId, out var sRec))
                sRec.Prestige = Math.Min(100f, sRec.Prestige + 3.5f);

            // Recompute realm snapshot immediately so UI & Wiki reflect the adoption on the very same frame!
            RecomputeRealmSnapshot(w, st, realm);

            AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Culture,
                $"采纳外邦学派：{note}",
                postToNews: true, targetCityId: cap != null ? cap.Id : -1);
            return true;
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

            // Group enabled realms by their civilization circle so every civilization circle spawns
            // its own native schools & historical masters (preserving 2/yr for single-civ worlds
            // and up to 6/yr across multi-civ worlds!).
            var realmsByCiv = new Dictionary<AW3CivCircle, List<Realm>>();
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var r = enabledRealms[rIdx];
                AW3CivCircle civ = AW3FeatureGate.ResolveRealmCivCircle(r);
                if (!realmsByCiv.TryGetValue(civ, out var list))
                    realmsByCiv[civ] = list = new List<Realm>();
                list.Add(r);
            }
            if (realmsByCiv.Count == 0) return;

            var duePairs = new List<(AW3HistoricalMasterDefinition def, List<Realm> civRealms)>();
            int perCivCap = realmsByCiv.Count == 1 ? AW3SchoolRules.MaxDescentsPerEligibleYear
                : realmsByCiv.Count <= 3 ? 2 : 1;
            const int GlobalMultiCivCap = 6;

            for (int ci = 0; ci < AW3SchoolCatalog.AllCivCircles.Length && duePairs.Count < GlobalMultiCivCap; ci++)
            {
                var civ = AW3SchoolCatalog.AllCivCircles[ci];
                if (!realmsByCiv.TryGetValue(civ, out var civRealms) || civRealms.Count == 0) continue;
                int room = Math.Min(perCivCap, GlobalMultiCivCap - duePairs.Count);
                var due = AW3SchoolRules.SelectDueMasters(
                    st.EligibleYear,
                    st.SpawnedCanonicalMasters,
                    st.LastDescentYearBySchool,
                    occupiedSchools,
                    room,
                    filterCiv: civ);
                for (int i = 0; i < due.Count; i++)
                    duePairs.Add((due[i], civRealms));
            }
            if (duePairs.Count == 0) return;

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

            for (int i = 0; i < duePairs.Count; i++)
            {
                var def = duePairs[i].def;
                var civRealms = duePairs[i].civRealms;
                var cityCandidates = new List<AW3HomeCityCandidate>();
                for (int rIdx = 0; rIdx < civRealms.Count; rIdx++)
                {
                    var realm = civRealms[rIdx];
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
                string fam = ResolveCityArchitectureFamily(city, city.Realm);
                AW3CivCircle civ = AW3FeatureGate.ResolveRealmCivCircle(city.Realm);
                acad.CivCircle = civ;
                acad.ArchitectureFamily = fam;
                var ledger = GetOrCreateLedger(st, city.Id, acad.SchoolId);
                int residentScholars = CountCitySchoolScholars(w, st, city.Id, acad.SchoolId);
                int totalPresent = CountCityAllPresentScholars(w, st, city.Id);
                acad.ScholarCount = Math.Max(residentScholars, totalPresent > 0 ? Math.Min(totalPresent, residentScholars + 2) : 0);
                int targetStudents = 35 + acad.Level * 55 + acad.ScholarCount * 18 + (int)(ledger.CombinedInfluence * 140f);
                acad.StudentTally = Math.Max(15, (acad.StudentTally * 2 + targetStudents) / 3);

                bool canUpgrade2 = acad.Level == 1 && (ledger.Tradition >= 0.34f || acad.DebatesHosted + acad.ExchangesHosted >= 1 || residentScholars >= 3);
                bool canUpgrade3 = acad.Level == 2 && (ledger.Tradition >= 0.58f || acad.DebatesHosted + acad.ExchangesHosted >= 3 || (city.IsCapital() && residentScholars >= 4));
                if (canUpgrade2 || canUpgrade3)
                {
                    acad.Level++;
                    acad.TierTitle = AW3SchoolCatalog.AcademyTierTitle(fam, civ, acad.Level);
                    acad.Name = city.Name + acad.TierTitle;
                    AW3ChronicleBridge.RecordRealmEvent(w, city.Realm, PolityEventCategory.Culture,
                        $"学院升格：{city.Name}{acad.TierTitle}（{AW3SchoolCatalog.AcademyTierRankName(acad.Level)}）落成扩建，可容诸邦学者大辩论与会讲。",
                        postToNews: acad.Level >= 3, targetCityId: city.Id);
                }
                else if (string.IsNullOrEmpty(acad.TierTitle))
                {
                    acad.TierTitle = AW3SchoolCatalog.AcademyTierTitle(fam, civ, acad.Level);
                    if (string.IsNullOrEmpty(acad.Name)) acad.Name = city.Name + acad.TierTitle;
                }
            }

            // Ensure all stationary living scholars in cities with an academy are checked into their academy!
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || m.InTransit) continue;
                var p = PersonById(w, m.PersonId);
                if (p == null || !p.Alive) continue;
                var ownAcad = FindCityAcademyForSchool(st, m.ResidenceCityId, m.SchoolId) ?? GetCityPrimaryAcademy(w, m.ResidenceCityId);
                m.CurrentAcademyId = ownAcad != null ? ownAcad.AcademyId : -1;
            }

            // Resident teachers/masters (stationary, not in transit) can found up to 3 new branch academies/year.
            var teachers = CollectQualifiedTeachers(w, st);
            for (int i = 0; i < teachers.Count && newAcademies < 3; i++)
            {
                var mem = teachers[i];
                if (mem.InTransit) continue;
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
                        string cultFam = AW3FeatureGate.ResolveCultureFamily(realm);
                        if (string.IsNullOrWhiteSpace(cultFam)) cultFam = "Huaxia";
                        string surname = Names.Surname(w, w.Year * 97 + city.Id * 13 + (int)acad.AcademyId, cultFam);
                        string given = Names.Given(w, Sex.Male, w.Year * 131 + city.Id * 7, cultFam);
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

        public static AW3AcademyRecord GetJourneyDestinationAcademy(EmpireWorld w, AW3ScholarJourneyRecord journey)
        {
            if (journey == null || w?.AW3?.Schools == null) return null;
            var academy = FindAcademyById(w.AW3.Schools, journey.TargetAcademyId);
            return academy != null && academy.CityId == journey.ToCityId ? academy : GetCityPrimaryAcademy(w,journey.ToCityId);
        }

        static void ProcessActiveJourneys(EmpireWorld w, AW3SchoolWorldState st)
        {
            if (st.Journeys == null || st.Journeys.Count == 0) return;
            for (int i = 0; i < st.Journeys.Count; i++)
            {
                var j = st.Journeys[i];
                if (j == null || !j.Active) continue;

                var person = PersonById(w, j.PersonId);
                st.Memberships.TryGetValue(j.PersonId, out var mem);
                var toCity = CityById(w, j.ToCityId);

                if (person == null || !person.Alive || mem == null || !mem.Active || mem.ActiveJourneyId != j.JourneyId ||
                    toCity == null || !toCity.Alive)
                {
                    j.Active = false;
                    if (mem != null && mem.ActiveJourneyId == j.JourneyId) mem.ActiveJourneyId = -1;
                    continue;
                }

                if (w.Month < j.ArrivalMonth) continue;

                // Arrived physically at the destination city & academy!
                j.Active = false;
                mem.ActiveJourneyId = -1;
                mem.PreviousCityId = j.FromCityId;
                mem.ResidenceCityId = toCity.Id;
                if (person.Throne == null) person.City = toCity;

                var targetAcad = GetJourneyDestinationAcademy(w,j);
                mem.CurrentAcademyId = targetAcad != null ? targetAcad.AcademyId : -1;
                j.TargetAcademyId = mem.CurrentAcademyId;
                j.TargetAcademyName = targetAcad?.Name ?? toCity.Name;

                // Physical arrival brings fresh active presence to the host city!
                var led = GetOrCreateLedger(st, toCity.Id, mem.SchoolId);
                led.ActivePresence = AW3SchoolRules.Clamp01(led.ActivePresence + 0.08f);
                led.Momentum = AW3SchoolRules.Clamp01(led.Momentum + 0.07f);
                led.FollowerEstimate += 24;
            }
        }

        static AW3TravelTransportMode SelectTransportMode(EmpireWorld w, City from, City to, AW3ScholarMembership mem, AW3CivCircle originCiv)
        {
            if (w != null && from != null && to != null)
            {
                int lmA = w.LandmassOf(from.Tile);
                int lmB = w.LandmassOf(to.Tile);
                if (lmA != lmB || lmA < 0 || lmB < 0)
                    return AW3TravelTransportMode.OceanShip;

                float dist = w.Distance(from.Tile, to.Tile);
                if (w.Map?.Water != null && w.Map?.CoastDistance != null &&
                    from.Tile >= 0 && from.Tile < w.Map.Count && to.Tile >= 0 && to.Tile < w.Map.Count)
                {
                    bool waterNearFrom = w.Map.Water[from.Tile] == WaterKind.River || w.Map.CoastDistance[from.Tile] <= 1;
                    bool waterNearTo = w.Map.Water[to.Tile] == WaterKind.River || w.Map.CoastDistance[to.Tile] <= 1;
                    if (waterNearFrom && waterNearTo && dist >= 7f)
                        return AW3TravelTransportMode.RiverBoat;
                }

                if (w.Map?.Biomes != null && from.Tile >= 0 && from.Tile < w.Map.Count && to.Tile >= 0 && to.Tile < w.Map.Count)
                {
                    if (w.Map.Biomes[from.Tile] == Biome.Desert || w.Map.Biomes[to.Tile] == Biome.Desert || originCiv == AW3CivCircle.Islamic)
                        return AW3TravelTransportMode.CamelCaravan;
                    if (w.Map.Biomes[from.Tile] == Biome.Steppe || w.Map.Biomes[to.Tile] == Biome.Steppe || originCiv == AW3CivCircle.Steppe)
                        return AW3TravelTransportMode.SteppeHorse;
                }
            }
            if (originCiv == AW3CivCircle.Islamic) return AW3TravelTransportMode.CamelCaravan;
            if (originCiv == AW3CivCircle.Steppe) return AW3TravelTransportMode.SteppeHorse;
            return (mem != null && (mem.Standing >= AW3SchoolStanding.Teacher || mem.Reputation >= 28f))
                ? AW3TravelTransportMode.Carriage
                : AW3TravelTransportMode.FootRetinue;
        }

        static AW3ScholarJourneyRecord DispatchScholarJourney(
            EmpireWorld w, AW3SchoolWorldState st, AW3ScholarMembership mem, Person p,
            City fromCity, City toCity, AW3AcademyRecord targetAcademy, AW3TravelPurpose purpose)
        {
            if (w == null || st == null || mem == null || p == null || fromCity == null || toCity == null || fromCity.Id == toCity.Id)
                return null;
            if (mem.InTransit) return null;
            // Sever academic travel whenever either origin or destination city is under enemy attack/siege!
            if (OverlandEconomyDirector.IsCityUnderAttack(w, fromCity) || OverlandEconomyDirector.IsCityUnderAttack(w, toCity))
                return null;

            float dist = Math.Max(1f, w.Distance(fromCity.Tile, toCity.Tile));
            AW3CivCircle civ = fromCity.Realm != null ? AW3FeatureGate.ResolveRealmCivCircle(fromCity.Realm) : AW3SchoolCatalog.SchoolCivCircle(mem.SchoolId);
            var mode = SelectTransportMode(w, fromCity, toCity, mem, civ);
            int travelMonths = AW3SchoolRules.TravelMonths(dist, mode);
            var rec = new AW3ScholarJourneyRecord
            {
                JourneyId = w.AW3.TakeId(),
                PersonId = p.Id,
                PersonName = ScholarDisplayName(w, p.Id),
                SchoolId = mem.SchoolId,
                FromCityId = fromCity.Id,
                FromCityName = fromCity.Name,
                FromAcademyId = mem.CurrentAcademyId,
                ToCityId = toCity.Id,
                ToCityName = toCity.Name,
                TargetAcademyId = targetAcademy != null ? targetAcademy.AcademyId : -1,
                TargetAcademyName = targetAcademy?.Name ?? toCity.Name,
                TransportMode = mode,
                Purpose = purpose,
                DepartureMonth = w.Month,
                ArrivalMonth = w.Month + travelMonths,
                Distance = dist,
                Active = true
            };
            st.Journeys.Add(rec);
            mem.ActiveJourneyId = rec.JourneyId;
            mem.CurrentAcademyId = -1;
            mem.LastTravelYear = w.Year;
            return rec;
        }

        static void RunTravelAndLectures(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            var teachers = CollectQualifiedTeachers(w, st);
            if (teachers.Count == 0) return;

            var activeGuestIds = new HashSet<int>();
            for (int i = 0; i < st.GuestMinisters.Count; i++)
                if (st.GuestMinisters[i].Active) activeGuestIds.Add(st.GuestMinisters[i].PersonId);

            // Build all enabled target cities once for travel evaluation (strongly prioritizing cities with real academies!).
            var allCities = new List<City>();
            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
                for (int cIdx = 0; cIdx < enabledRealms[rIdx].Cities.Count; cIdx++)
                {
                    var c = enabledRealms[rIdx].Cities[cIdx];
                    if (c != null && c.Alive) allCities.Add(c);
                }
            allCities.Sort((a, b) => a.Id.CompareTo(b.Id));

            int lecturesDone = 0;
            int dispatchesDone = 0;
            for (int i = 0; i < teachers.Count; i++)
            {
                var mem = teachers[i];
                if (mem.InTransit) continue; // Physically en route — cannot depart again or lecture until arrival!
                var p = PersonById(w, mem.PersonId);
                if (p == null || !p.Alive) continue;

                // Travelling scholars (游学诸侯 / 赴院论道与大交流): dispatch via real dedicated transport!
                bool canTravel = !p.IsRuler() && !p.IsCityLeader() && !activeGuestIds.Contains(p.Id) &&
                                 dispatchesDone < 6 &&
                                 (mem.LastTravelYear < 0 || w.Year - mem.LastTravelYear >= 2);
                if (canTravel && allCities.Count > 1 && w.Chance(StreamTravel, p.Id, w.Year) < 0.62)
                {
                    var curCity = CityById(w, mem.ResidenceCityId) ?? p.City;
                    var myCiv = AW3SchoolCatalog.SchoolCivCircle(mem.SchoolId);
                    var travelPool = new List<AW3TravelCandidate>(allCities.Count);
                    for (int cIdx = 0; cIdx < allCities.Count; cIdx++)
                    {
                        var target = allCities[cIdx];
                        if (curCity != null && target.Id == curCity.Id) continue;
                        var tr = target.Realm;
                        if (tr == null || !tr.Alive) continue;
                        var targetAcad = GetCityPrimaryAcademy(w, target.Id);
                        st.CityLedgers.TryGetValue(AW3SchoolWorldState.LedgerKey(target.Id, mem.SchoolId), out var led);
                        float underrep = 1f - (led != null ? led.CombinedInfluence : 0f);
                        // Boost cities hosting real academies (especially Lv.2/Lv.3 & rival/cross-civ academies!)
                        int academyBonus = targetAcad != null ? targetAcad.Level : 0;
                        bool crossCivVenue = targetAcad != null && AW3SchoolCatalog.SchoolCivCircle(targetAcad.SchoolId) != myCiv;
                        int rivals = CountCityOtherSchoolScholars(w, st, target.Id, mem.SchoolId) + academyBonus + (crossCivVenue ? 2 : 0);
                        bool openSlot = CountActiveGuestsInRealm(st, tr.Id) < AW3SchoolRules.MaxGuestMinistersPerRealm;
                        bool receptive = (tr.Ruler != null && tr.Ruler.Intelligence >= 10) || targetAcad != null;
                        float dist = curCity != null ? w.Distance(curCity.Tile, target.Tile) : 10f;
                        travelPool.Add(new AW3TravelCandidate(
                            target.Id, tr.Id, target.PopulationCount(), target.IsCapital(),
                            underrep, rivals, receptive, openSlot, tr.Wars.Count > 0, dist));
                    }
                    var dest = AW3SchoolRules.SelectTravelDestination(
                        p.Id, mem.ResidenceCityId, mem.PreviousCityId, mem.LastTravelYear, w.Year, travelPool);
                    if (dest.HasValue && curCity != null)
                    {
                        var destCity = CityById(w, dest.Value.CityId);
                        if (destCity != null && destCity.Alive && destCity.Id != curCity.Id)
                        {
                            var targetAcad = GetCityPrimaryAcademy(w, destCity.Id);
                            AW3TravelPurpose purpose = targetAcad != null && AW3SchoolCatalog.SchoolCivCircle(targetAcad.SchoolId) != myCiv
                                ? AW3TravelPurpose.GrandExchange
                                : targetAcad != null
                                    ? AW3TravelPurpose.AcademyDebate
                                    : AW3TravelPurpose.LectureTour;
                            if (DispatchScholarJourney(w, st, mem, p, curCity, destCity, targetAcad, purpose) != null)
                            {
                                dispatchesDone++;
                                continue; // Scholar has set off via dedicated transport!
                            }
                        }
                    }
                }

                // Lectures: only stationary scholars physically present in a city!
                if (lecturesDone >= AW3SchoolRules.MaxWorldLecturesPerYear) continue;
                int cd = mem.Standing == AW3SchoolStanding.CanonicalMaster
                    ? AW3SchoolRules.CanonicalLectureCooldownYears
                    : AW3SchoolRules.LaterLectureCooldownYears;
                if (mem.LastLectureYear >= 0 && w.Year - mem.LastLectureYear < cd) continue;

                var lecCity = CityById(w, mem.ResidenceCityId) ?? p.City;
                if (lecCity == null || !lecCity.Alive || lecCity.Realm == null || !lecCity.Realm.Alive) continue;

                var lecAcad = FindCityAcademyForSchool(st, lecCity.Id, mem.SchoolId) ?? GetCityPrimaryAcademy(w, lecCity.Id);
                float acadMul = lecAcad != null ? (1f + (lecAcad.Level - 1) * 0.22f) : 0.85f;
                float synergy = SchoolSynergyMultiplier(lecCity.Realm, mem.SchoolId) * acadMul;
                var ledger = GetOrCreateLedger(st, lecCity.Id, mem.SchoolId);
                float baseGain = mem.Standing == AW3SchoolStanding.CanonicalMaster ? 0.14f : 0.08f;
                ledger.Tradition = AW3SchoolRules.Clamp01(ledger.Tradition + baseGain * 0.45f * synergy);
                ledger.ActivePresence = AW3SchoolRules.Clamp01(ledger.ActivePresence + baseGain * 0.85f * synergy);
                ledger.Momentum = AW3SchoolRules.Clamp01(ledger.Momentum + baseGain * 1.10f * synergy);
                ledger.LastLectureYear = w.Year;
                ledger.FollowerEstimate += (int)Math.Round((45 + mem.Reputation * 0.9f) * synergy);
                if (lecAcad != null)
                {
                    lecAcad.LastLectureYear = w.Year;
                    mem.CurrentAcademyId = lecAcad.AcademyId;
                }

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
                    if (m.InTransit) continue; // Physically traveling — cannot accept office mid-journey!
                    if (activeGuestIds.Contains(m.PersonId)) continue;
                    if (m.HomeRealmId == host.Id) continue; // True 游学客卿 comes from another polity!
                    var p = PersonById(w, m.PersonId);
                    if (p == null || !p.Alive || p.IsRuler() || p.IsCityLeader()) continue;

                    var resCity = CityById(w, m.ResidenceCityId);
                    bool alreadyInHost = resCity != null && resCity.Realm == host;
                    // Prefer foreign scholars already physically present in host; otherwise invite renowned scholar (dispatches real journey if distant).
                    if (!alreadyInHost && m.Reputation < 32f) continue;

                    float score = m.Reputation * 0.65f + p.Intelligence * 2.2f + p.Diplomacy * 1.5f + (alreadyInHost ? 32f : 0f);
                    if (m.Standing == AW3SchoolStanding.CanonicalMaster) score += 15f;
                    if (score > bestScore || (Math.Abs(score - bestScore) < 1e-3f && best != null && m.PersonId < best.PersonId))
                    {
                        best = m;
                        bestScore = score;
                    }
                }

                if (best == null) continue;
                var scholar = PersonById(w, best.PersonId);
                var originCity = CityById(w, best.ResidenceCityId) ?? scholar.City;
                // If the invited scholar is not yet in the host realm, dispatch a dedicated GuestOffice journey toward host capital's academy first!
                if (originCity != null && originCity.Realm != host)
                {
                    var capAcad = GetCityPrimaryAcademy(w, host.Capital.Id);
                    DispatchScholarJourney(w, st, best, scholar, originCity, host.Capital, capAcad, AW3TravelPurpose.GuestOffice);
                    continue;
                }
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

                // Guest minister also seeds mutual influence with the host realm's dominant school!
                var hostSnap = GetRealmSnapshot(w, host.Id);
                if (hostSnap != null && !string.IsNullOrEmpty(hostSnap.DominantSchoolId) &&
                    !string.Equals(hostSnap.DominantSchoolId, best.SchoolId, StringComparison.Ordinal))
                {
                    RecordSchoolInfluence(w, st, best.SchoolId, hostSnap.DominantSchoolId, 11f,
                        fromDebate: false, outcome: null, customContext: $"因客卿{scholarName}入仕{host.Name}");
                }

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
            if (st.Schools.Count < 2 || st.Academies.Count == 0) return;

            // STRICT REAL-PRESENCE RULE:
            //   1. Every Grand Debate (大辩论) & Grand Academic Exchange (大交流/会讲) MUST occur inside a real built Academy!
            //   2. BOTH participating scholars MUST be physically present in that Academy's city (same ResidenceCityId)
            //      and NOT currently in transit (!InTransit)!
            var presentByCity = new Dictionary<int, List<AW3ScholarMembership>>();
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || m.InTransit || m.Standing < AW3SchoolStanding.Disciple) continue;
                var p = PersonById(w, m.PersonId);
                if (p == null || !p.Alive) continue;
                var c = CityById(w, m.ResidenceCityId);
                if (c == null || !c.Alive || c.Realm == null || !c.Realm.Alive) continue;
                if (!AW3FeatureGate.IsEnabledForRealm(w, c.Realm, AW3FeatureGate.SchoolsFeature)) continue;
                if (!presentByCity.TryGetValue(c.Id, out var list))
                    presentByCity[c.Id] = list = new List<AW3ScholarMembership>();
                list.Add(m);
            }

            bool anyContending = false;
            for (int i = 0; i < enabledRealms.Count; i++)
                if (IsCultureContending(enabledRealms[i])) { anyContending = true; break; }
            int maxSessions = AW3SchoolRules.MaxWorldDebatesPerYear + (anyContending ? 2 : 1);

            // Rank academies by Level desc -> cross-school diversity -> AcademyId so higher-tier academies host grander sessions.
            var venueAcademies = new List<AW3AcademyRecord>();
            var usedCityIds = new HashSet<int>();
            for (int i = 0; i < st.Academies.Count; i++)
            {
                var a = st.Academies[i];
                if (a == null) continue;
                if (!presentByCity.TryGetValue(a.CityId, out var crowd) || crowd.Count < 2) continue;
                venueAcademies.Add(a);
            }
            venueAcademies.Sort((a, b) =>
            {
                int c = b.Level.CompareTo(a.Level);
                if (c != 0) return c;
                int ca = presentByCity.TryGetValue(a.CityId, out var la) ? la.Count : 0;
                int cb = presentByCity.TryGetValue(b.CityId, out var lb) ? lb.Count : 0;
                c = cb.CompareTo(ca);
                return c != 0 ? c : a.AcademyId.CompareTo(b.AcademyId);
            });

            int sessionsHeld = 0;
            for (int vIdx = 0; vIdx < venueAcademies.Count && sessionsHeld < maxSessions; vIdx++)
            {
                var academy = venueAcademies[vIdx];
                if (!usedCityIds.Add(academy.CityId)) continue; // At most one grand session per city per year
                var venueCity = CityById(w, academy.CityId);
                if (venueCity == null || !venueCity.Alive || venueCity.Realm == null || !venueCity.Realm.Alive) continue;
                var realm = venueCity.Realm;
                if (!presentByCity.TryGetValue(venueCity.Id, out var members) || members.Count < 2) continue;

                // Sort physically present scholars by standing & reputation desc.
                members.Sort((a, b) =>
                {
                    int c = b.Standing.CompareTo(a.Standing);
                    if (c != 0) return c;
                    c = b.Reputation.CompareTo(a.Reputation);
                    return c != 0 ? c : a.PersonId.CompareTo(b.PersonId);
                });

                // Pick two scholars from DISTINCT schools who are BOTH physically present in this academy's city!
                // Prefer: (1) a host academy scholar + a visiting cross-civ scholar, (2) any two distinct schools physically present.
                AW3ScholarMembership first = null, second = null;
                int bestPairScore = -1;
                for (int i = 0; i < members.Count; i++)
                {
                    for (int j = i + 1; j < members.Count; j++)
                    {
                        var a = members[i];
                        var b = members[j];
                        if (string.Equals(a.SchoolId, b.SchoolId, StringComparison.Ordinal)) continue;
                        if (a.ResidenceCityId != venueCity.Id || b.ResidenceCityId != venueCity.Id) continue;
                        if (a.InTransit || b.InTransit) continue;
                        int score = 0;
                        if (string.Equals(a.SchoolId, academy.SchoolId, StringComparison.Ordinal) ||
                            string.Equals(b.SchoolId, academy.SchoolId, StringComparison.Ordinal)) score += 20;
                        if (AW3SchoolCatalog.SchoolCivCircle(a.SchoolId) != AW3SchoolCatalog.SchoolCivCircle(b.SchoolId)) score += 30;
                        score += (int)a.Standing * 4 + (int)b.Standing * 4;
                        if (score > bestPairScore)
                        {
                            bestPairScore = score;
                            first = a;
                            second = b;
                        }
                    }
                }
                if (first == null || second == null) continue;

                var p1 = PersonById(w, first.PersonId);
                var p2 = PersonById(w, second.PersonId);
                if (p1 == null || !p1.Alive || p2 == null || !p2.Alive) continue;

                // Check both speakers physically into the hosting academy for this session!
                first.CurrentAcademyId = academy.AcademyId;
                second.CurrentAcademyId = academy.AcademyId;
                academy.LastLectureYear = w.Year;

                string topicId = AW3SchoolRules.SelectDebateTopic(first.SchoolId, second.SchoolId, w.Year + realm.Id * 7 + first.PersonId);
                string topicName = AW3DebateTopicId.DisplayName(topicId);

                var def1 = AW3SchoolCatalog.FindSchool(first.SchoolId);
                var def2 = AW3SchoolCatalog.FindSchool(second.SchoolId);
                var led1 = GetOrCreateLedger(st, venueCity.Id, first.SchoolId);
                var led2 = GetOrCreateLedger(st, venueCity.Id, second.SchoolId);

                float levelMul = academy.Level >= 3 ? 1.45f : (academy.Level == 2 ? 1.22f : 1.0f);
                bool crossCiv = def1 != null && def2 != null && def1.OriginCivCircle != def2.OriginCivCircle;
                float sim = def1 != null && def2 != null ? AW3SchoolRules.PolicySimilarity(def1.Direction, def2.Direction) : 0.5f;
                // Balanced ~50/50 split between Grand Academic Exchange (大交流/会讲) and Grand Academy Debate (大辩论)!
                bool isGrandExchange = (crossCiv && ((w.Year + (int)academy.AcademyId + sessionsHeld) % 2 == 0)) ||
                                       (!crossCiv && sim >= 0.72f && academy.Level >= 2 && (w.Year + (int)academy.AcademyId) % 2 == 0);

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
                var outcome = isGrandExchange ? AW3DebateOutcome.Draw : AW3SchoolRules.ResolveDebateOutcome(score1, score2);

                string s1Name = AW3SchoolCatalog.SchoolName(first.SchoolId);
                string s2Name = AW3SchoolCatalog.SchoolName(second.SchoolId);
                string p1Name = ScholarDisplayName(w, p1.Id);
                string p2Name = ScholarDisplayName(w, p2.Id);
                string tierRank = AW3SchoolCatalog.AcademyTierRankName(academy.Level);

                string outcomeText;
                float shift;
                if (isGrandExchange)
                {
                    academy.ExchangesHosted++;
                    academy.StudentTally += 18 * academy.Level;
                    // Mutual uplift inside the academy!
                    var mutualD = (0.045f * levelMul, 0.08f * levelMul, 0.11f * levelMul, 3.5f * levelMul, 2.2f * levelMul);
                    ApplyDebateDeltas(st, venueCity.Id, first, p1, mutualD, won: false);
                    ApplyDebateDeltas(st, venueCity.Id, second, p2, mutualD, won: false);
                    p1.AddRenown(10);
                    p2.AddRenown(10);
                    float infGain = (crossCiv ? 18f : 13f) * levelMul;
                    RecordSchoolInfluence(w, st, first.SchoolId, second.SchoolId, infGain, fromDebate: false, outcome: AW3DebateOutcome.Draw,
                        customContext: $"于{academy.Name}（{tierRank}）面对面会讲「{topicName}」");
                    RecordSchoolInfluence(w, st, second.SchoolId, first.SchoolId, infGain, fromDebate: false, outcome: AW3DebateOutcome.Draw,
                        customContext: $"于{academy.Name}（{tierRank}）面对面会讲「{topicName}」");
                    shift = mutualD.Item5;
                    outcomeText = $"{s1Name}{p1Name}与{s2Name}{p2Name}齐聚讲堂会讲切磋，学理互鉴";
                }
                else
                {
                    academy.DebatesHosted++;
                    academy.StudentTally += 14 * academy.Level;
                    var d1 = AW3SchoolRules.DebateDeltas(outcome, true);
                    var d2 = AW3SchoolRules.DebateDeltas(outcome, false);
                    var sd1 = (d1.tradition * levelMul, d1.active * levelMul, d1.momentum * levelMul, d1.reputation * levelMul, d1.schoolPrestige * levelMul);
                    var sd2 = (d2.tradition * levelMul, d2.active * levelMul, d2.momentum * levelMul, d2.reputation * levelMul, d2.schoolPrestige * levelMul);
                    bool firstWon = outcome == AW3DebateOutcome.NarrowFirstWin || outcome == AW3DebateOutcome.DecisiveFirstWin;
                    bool secondWon = outcome == AW3DebateOutcome.NarrowSecondWin || outcome == AW3DebateOutcome.DecisiveSecondWin;
                    ApplyDebateDeltas(st, venueCity.Id, first, p1, sd1, firstWon);
                    ApplyDebateDeltas(st, venueCity.Id, second, p2, sd2, secondWon);

                    float gain12 = (firstWon ? 15f : (secondWon ? 7f : 11f)) * levelMul;
                    float gain21 = (secondWon ? 15f : (firstWon ? 7f : 11f)) * levelMul;
                    RecordSchoolInfluence(w, st, first.SchoolId, second.SchoolId, gain12, fromDebate: true, outcome: outcome,
                        customContext: $"于{academy.Name}（{tierRank}）同堂论辩「{topicName}」");
                    RecordSchoolInfluence(w, st, second.SchoolId, first.SchoolId, gain21, fromDebate: true, outcome: outcome,
                        customContext: $"于{academy.Name}（{tierRank}）同堂论辩「{topicName}」");

                    shift = Math.Abs(sd1.Item5);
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
                            shift = Math.Abs(sd2.Item5);
                            break;
                        case AW3DebateOutcome.NarrowSecondWin:
                            outcomeText = $"{s2Name}{p2Name}险胜{s1Name}{p1Name}";
                            shift = Math.Abs(sd2.Item5);
                            break;
                        default:
                            outcomeText = $"{s1Name}{p1Name}与{s2Name}{p2Name}难分伯仲，各有所得";
                            break;
                    }
                }

                string kindLabel = isGrandExchange ? "学院大交流" : "学院大辩论";
                string summary = $"于{academy.Name}（{tierRank}）论「{topicName}」：{outcomeText}。";
                st.Debates.Add(new AW3SchoolDebateRecord
                {
                    DebateId = w.AW3.TakeId(),
                    Month = w.Month,
                    CityId = venueCity.Id,
                    CityName = venueCity.Name,
                    RealmId = realm.Id,
                    RealmName = realm.Name,
                    AcademyId = academy.AcademyId,
                    AcademyName = academy.Name,
                    AcademyLevel = academy.Level,
                    IsGrandExchange = isGrandExchange,
                    BothPresentVerified = true,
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
                    $"{kindLabel}（{topicName}）：{outcomeText}（场地：{academy.Name}·{tierRank}，双方学者亲临在场）。",
                    postToNews: isGrandExchange || outcome == AW3DebateOutcome.DecisiveFirstWin || outcome == AW3DebateOutcome.DecisiveSecondWin,
                    targetPersonId: score1 >= score2 ? p1.Id : p2.Id,
                    targetCityId: venueCity.Id);

                sessionsHeld++;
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

        static void RunCrossCivDiffusionAndInfluence(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            if (st.Schools.Count < 2) return;

            // STRICT REAL-PRESENCE PRINCIPLE:
            // Cross-school and cross-civilization academic exchanges only happen where REAL academies stand and
            // REAL stationary scholars from different schools are physically present together!
            var scholarsByCity = new Dictionary<int, List<AW3ScholarMembership>>();
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (m == null || !m.Active || m.InTransit) continue;
                var p = PersonById(w, m.PersonId);
                if (p == null || !p.Alive) continue;
                if (m.ResidenceCityId < 0) continue;
                if (!scholarsByCity.TryGetValue(m.ResidenceCityId, out var list))
                    scholarsByCity[m.ResidenceCityId] = list = new List<AW3ScholarMembership>();
                list.Add(m);
            }

            // 1) Co-presence of scholars inside cities that host real academies generates organic in-academy influence & exchange!
            var seenCities = new HashSet<int>();
            for (int i = 0; i < st.Academies.Count; i++)
            {
                var acad = st.Academies[i];
                if (acad == null || !seenCities.Add(acad.CityId)) continue;
                var city = CityById(w, acad.CityId);
                if (city == null || !city.Alive) continue;
                if (!scholarsByCity.TryGetValue(city.Id, out var crowd) || crowd.Count < 2) continue;

                var distinctSchools = new List<string>();
                for (int k = 0; k < crowd.Count; k++)
                    if (!distinctSchools.Contains(crowd[k].SchoolId)) distinctSchools.Add(crowd[k].SchoolId);
                if (distinctSchools.Count < 2) continue;
                distinctSchools.Sort(StringComparer.Ordinal);

                float levelMul = acad.Level >= 3 ? 1.40f : (acad.Level == 2 ? 1.18f : 1.0f);
                int cap = Math.Min(4, distinctSchools.Count);
                for (int a = 0; a < cap; a++)
                {
                    for (int b = a + 1; b < cap; b++)
                    {
                        bool crossCiv = AW3SchoolCatalog.SchoolCivCircle(distinctSchools[a]) !=
                                        AW3SchoolCatalog.SchoolCivCircle(distinctSchools[b]);
                        float gain = (crossCiv ? 6.2f : 3.8f) * levelMul;
                        string ctx = $"于{acad.Name}同院切磋交流";
                        RecordSchoolInfluence(w, st, distinctSchools[a], distinctSchools[b], gain, false, null, ctx);
                        RecordSchoolInfluence(w, st, distinctSchools[b], distinctSchools[a], gain * 0.85f, false, null, ctx);
                    }
                }
            }

            // 2) Gentle annual decay + Syncretism prestige synergy on existing influence edges.
            var edgeKeys = new List<string>(st.InfluenceEdges.Keys);
            edgeKeys.Sort(StringComparer.Ordinal);
            for (int i = 0; i < edgeKeys.Count; i++)
            {
                var edge = st.InfluenceEdges[edgeKeys[i]];
                if (edge == null) continue;
                if (w.Year - edge.LastUpdatedYear >= 4)
                    edge.Strength = Math.Max(0f, edge.Strength - 1.2f);
                if (edge.Strength < 1f)
                {
                    st.InfluenceEdges.Remove(edgeKeys[i]);
                    continue;
                }
                if (edge.Kind == AW3SchoolInfluenceKind.Syncretism && edge.Strength >= 25f)
                {
                    if (st.Schools.TryGetValue(edge.SourceSchoolId, out var sA))
                        sA.Prestige = Math.Min(100f, sA.Prestige + 0.35f);
                    if (st.Schools.TryGetValue(edge.TargetSchoolId, out var sB))
                        sB.Prestige = Math.Min(100f, sB.Prestige + 0.35f);
                }
            }
        }

        static void RunForeignSchoolAdoption(EmpireWorld w, AW3SchoolWorldState st, List<Realm> enabledRealms)
        {
            if (st.Schools.Count < 2) return;

            for (int rIdx = 0; rIdx < enabledRealms.Count; rIdx++)
            {
                var realm = enabledRealms[rIdx];
                if (GetActiveAdoptedSchool(w, realm.Id) != null) continue; // Already adopted a foreign school!
                if (!st.RealmSnapshots.TryGetValue(realm.Id, out var snap) || snap == null || snap.SchoolShares.Count == 0)
                    continue;

                AW3CivCircle realmCiv = AW3FeatureGate.ResolveRealmCivCircle(realm);
                var suzerain = ResolveSuzerainRealm(realm);
                string suzerainDominant = null;
                if (suzerain != null && suzerain.Alive &&
                    st.RealmSnapshots.TryGetValue(suzerain.Id, out var ovSnap) && ovSnap != null)
                    suzerainDominant = ovSnap.DominantSchoolId;

                string bestForeignId = null;
                float bestScore = -1f;
                AW3AdoptionSource bestSource = AW3AdoptionSource.NaturalDiffusion;

                foreach (var kv in snap.SchoolShares.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal))
                {
                    var def = AW3SchoolCatalog.FindSchool(kv.Key);
                    if (def == null || def.OriginCivCircle == realmCiv) continue;
                    if (!st.Schools.TryGetValue(kv.Key, out var sRec)) continue;

                    bool hasGuest = false;
                    for (int g = 0; g < st.GuestMinisters.Count; g++)
                    {
                        var gm = st.GuestMinisters[g];
                        if (gm.Active && gm.HostRealmId == realm.Id && string.Equals(gm.SchoolId, kv.Key, StringComparison.Ordinal))
                        { hasGuest = true; break; }
                    }
                    bool isSuzerainSchool = !string.IsNullOrEmpty(suzerainDominant) &&
                                            string.Equals(suzerainDominant, kv.Key, StringComparison.Ordinal);

                    if (!AW3SchoolRules.ShouldNaturallyAdoptForeignSchool(
                            realmCiv, def.OriginCivCircle, kv.Value, hasGuest, isSuzerainSchool, sRec.Prestige))
                        continue;

                    float score = kv.Value * 100f + sRec.Prestige * 0.25f + (hasGuest ? 12f : 0f) + (isSuzerainSchool ? 15f : 0f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestForeignId = kv.Key;
                        bestSource = isSuzerainSchool ? AW3AdoptionSource.Suzerain
                            : hasGuest ? AW3AdoptionSource.GuestMinister
                            : AW3AdoptionSource.NaturalDiffusion;
                    }
                }

                if (!string.IsNullOrEmpty(bestForeignId))
                    AdoptForeignSchool(w, realm, bestForeignId, bestSource);
            }
        }

        static void RecordSchoolInfluence(
            EmpireWorld w, AW3SchoolWorldState st,
            string sourceSchoolId, string targetSchoolId,
            float strengthDelta, bool fromDebate, AW3DebateOutcome? outcome,
            string customContext)
        {
            if (string.IsNullOrEmpty(sourceSchoolId) || string.IsNullOrEmpty(targetSchoolId) ||
                string.Equals(sourceSchoolId, targetSchoolId, StringComparison.Ordinal))
                return;
            var sDef = AW3SchoolCatalog.FindSchool(sourceSchoolId);
            var tDef = AW3SchoolCatalog.FindSchool(targetSchoolId);
            if (sDef == null || tDef == null) return;

            string key = AW3SchoolWorldState.InfluenceKey(sourceSchoolId, targetSchoolId);
            if (!st.InfluenceEdges.TryGetValue(key, out var edge))
            {
                edge = new AW3SchoolInfluenceEdge
                {
                    SourceSchoolId = sourceSchoolId,
                    TargetSchoolId = targetSchoolId,
                    CrossCiv = sDef.OriginCivCircle != tDef.OriginCivCircle
                };
                st.InfluenceEdges[key] = edge;
            }

            edge.CrossCiv = sDef.OriginCivCircle != tDef.OriginCivCircle;
            edge.Strength = Math.Min(100f, edge.Strength + Math.Max(0.5f, strengthDelta));
            edge.Interactions++;
            edge.LastUpdatedYear = w.Year;
            edge.Kind = AW3SchoolRules.EvaluateInfluenceKind(sDef.Direction, tDef.Direction, fromDebate, outcome);

            string sPrefix = edge.CrossCiv ? AW3SchoolCatalog.CivCircleShortName(sDef.OriginCivCircle) + "·" : "";
            string tPrefix = edge.CrossCiv ? AW3SchoolCatalog.CivCircleShortName(tDef.OriginCivCircle) + "·" : "";
            string kindWord = AW3SchoolRules.InfluenceKindName(edge.Kind);
            string ctx = string.IsNullOrEmpty(customContext) ? "彼此切磋" : customContext;
            edge.Note = $"{ctx}，{sPrefix}{sDef.Name}与{tPrefix}{tDef.Name}{kindWord}。";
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
                RecomputeRealmSnapshot(w, st, enabledRealms[rIdx]);
        }

        static void RecomputeRealmSnapshot(EmpireWorld w, AW3SchoolWorldState st, Realm realm)
        {
            if (realm == null || !realm.Alive) return;
            AW3CivCircle nativeCiv = AW3FeatureGate.ResolveRealmCivCircle(realm);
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

            // Formally adopted foreign civilization school receives royal/state patronage weight!
            var adopted = GetActiveAdoptedSchool(w, realm.Id);
            string adoptedSchoolId = "";
            string adoptedCivName = "";
            if (adopted != null && !string.IsNullOrEmpty(adopted.SchoolId))
            {
                adoptedSchoolId = adopted.SchoolId;
                adoptedCivName = AW3SchoolCatalog.CivCircleShortName(adopted.SourceCivCircle);
                weightsBySchool.TryGetValue(adoptedSchoolId, out float cur);
                weightsBySchool[adoptedSchoolId] = cur + (adopted.Source == AW3AdoptionSource.RoyalDecree ? 1.45f : 0.85f);
            }

            float totalWeight = 0f;
            foreach (var kv in weightsBySchool) totalWeight += kv.Value;

            var shares = new Dictionary<string, float>(StringComparer.Ordinal);
            string dominantId = "";
            float dominantShare = 0f;
            float foreignShare = 0f;
            if (totalWeight > 1e-5f)
            {
                foreach (var kv in weightsBySchool.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal))
                {
                    float sh = kv.Value / totalWeight;
                    shares[kv.Key] = sh;
                    if (AW3SchoolCatalog.SchoolCivCircle(kv.Key) != nativeCiv)
                        foreignShare += sh;
                    if (string.IsNullOrEmpty(dominantId))
                    {
                        dominantId = kv.Key;
                        dominantShare = sh;
                    }
                }
            }

            var policy = AW3SchoolRules.AggregatePolicyWeights(shares);

            // Apply subtle deterministic doctrine resonance from incoming cross-school influence edges!
            int incomingCount = 0;
            if (!string.IsNullOrEmpty(dominantId))
            {
                string bestPartner = null;
                float bestStr = 12f;
                foreach (var kv in st.InfluenceEdges)
                {
                    var e = kv.Value;
                    if (e == null || e.Strength < 12f) continue;
                    if (string.Equals(e.TargetSchoolId, dominantId, StringComparison.Ordinal))
                    {
                        incomingCount++;
                        if (e.Kind != AW3SchoolInfluenceKind.Rivalry && e.Strength > bestStr)
                        {
                            bestStr = e.Strength;
                            bestPartner = e.SourceSchoolId;
                        }
                    }
                }
                if (!string.IsNullOrEmpty(bestPartner))
                {
                    var pDef = AW3SchoolCatalog.FindSchool(bestPartner);
                    if (pDef != null)
                    {
                        float resonance = Math.Min(0.14f, bestStr / 600f);
                        policy = AW3SchoolRules.BlendPolicyWeights(policy, pDef.Direction, resonance);
                    }
                }
            }

            // Determine State Religion (宗教作为学派子系统: 本国最强学派自动成为其国教!).
            st.RealmSnapshots.TryGetValue(realm.Id, out var prevSnap);
            string prevStateSchoolId = prevSnap != null ? prevSnap.StateReligionSchoolId : "";
            string orthoId = OrthodoxSchoolIdFor(realm);
            string stateSchoolId = ResolveStateReligionSchoolId(
                dominantId, dominantShare, orthoId, adoptedSchoolId, adopted, shares, prevStateSchoolId);
            string stateRelName = !string.IsNullOrEmpty(stateSchoolId)
                ? AW3SchoolCatalog.SchoolReligionTitle(stateSchoolId) : "";
            float stateRelShare = !string.IsNullOrEmpty(stateSchoolId) && shares.TryGetValue(stateSchoolId, out float srs)
                ? srs : 0f;
            bool stateRelForeign = !string.IsNullOrEmpty(stateSchoolId) &&
                                   AW3SchoolCatalog.SchoolCivCircle(stateSchoolId) != nativeCiv;

            var snap = new AW3RealmSchoolSnapshot
            {
                RealmId = realm.Id,
                NativeCivCircle = nativeCiv,
                DominantSchoolId = dominantId,
                DominantShare = dominantShare,
                StateReligionSchoolId = stateSchoolId,
                StateReligionName = stateRelName,
                StateReligionShare = stateRelShare,
                StateReligionIsForeign = stateRelForeign,
                AdoptedSchoolId = adoptedSchoolId,
                AdoptedFromCivName = adoptedCivName,
                ForeignSchoolShare = AW3SchoolRules.Clamp01(foreignShare),
                IncomingInfluenceCount = incomingCount,
                SchoolShares = shares,
                Livelihood = policy.Livelihood,
                War = policy.War,
                Aggression = policy.Aggression,
                Peace = policy.Peace,
                Order = policy.Order,
                Commerce = policy.Commerce,
                Technology = policy.Technology,
                Contending = IsCultureContending(realm),
                OrthodoxSchoolId = orthoId,
                ActiveAcademies = GetRealmAcademies(w, realm.Id).Count,
                ActiveGuestMinisters = activeGuests,
                UpdatedMonth = w.Month
            };
            st.RealmSnapshots[realm.Id] = snap;

            // Bind the strongest school's Religion entity onto Realm, Ruler, Cities & NationChronicle!
            if (!string.IsNullOrEmpty(stateSchoolId))
                SyncRealmStateReligion(w, st, realm, stateSchoolId, prevStateSchoolId);
        }

        static string ResolveStateReligionSchoolId(
            string dominantId, float dominantShare, string orthoId,
            string adoptedSchoolId, AW3RealmAdoptedSchool adopted,
            Dictionary<string, float> shares, string prevStateSchoolId)
        {
            if (!string.IsNullOrEmpty(orthoId)) return orthoId;
            if (adopted != null && adopted.Active && !string.IsNullOrEmpty(adoptedSchoolId))
            {
                shares.TryGetValue(adoptedSchoolId, out float adShare);
                if (adopted.Source == AW3AdoptionSource.RoyalDecree && adShare >= 0.14f)
                    return adoptedSchoolId;
                if (string.Equals(dominantId, adoptedSchoolId, StringComparison.Ordinal))
                    return adoptedSchoolId;
            }
            if (string.IsNullOrEmpty(dominantId)) return prevStateSchoolId ?? "";
            if (string.IsNullOrEmpty(prevStateSchoolId) ||
                string.Equals(prevStateSchoolId, dominantId, StringComparison.Ordinal))
                return dominantId;

            // Small hysteresis (8% margin & >= 30% share) prevents noisy year-to-year flips on close ties.
            shares.TryGetValue(prevStateSchoolId, out float prevShare);
            if (prevShare <= 0.01f || (dominantShare >= 0.30f && dominantShare - prevShare >= 0.08f))
                return dominantId;
            return prevStateSchoolId;
        }

        static Religion EnsureSchoolReligion(EmpireWorld w, AW3SchoolWorldState st, string schoolId, Realm fallbackRealm)
        {
            if (w == null || st == null || string.IsNullOrEmpty(schoolId)) return null;
            var def = AW3SchoolCatalog.FindSchool(schoolId);
            if (def == null) return null;
            st.Schools.TryGetValue(schoolId, out var rec);

            Religion rel = null;
            if (rec != null && rec.LinkedReligionKey >= 0L)
                rel = w.Religions.Get(rec.LinkedReligionKey);

            if (rel == null || !rel.Alive)
            {
                Person founder = rec != null ? PersonById(w, rec.FounderPersonId) : null;
                if (founder == null) founder = fallbackRealm?.Ruler;
                rel = w.Religions.NewReligion(founder, withDefaults: false);
                if (rel == null) return null;
                rel.Name = def.ReligionTitle;
                if (rec != null) rec.LinkedReligionKey = rel.Key;
            }
            else if (string.IsNullOrEmpty(rel.Name))
            {
                rel.Name = def.ReligionTitle;
            }

            // Sync EmpireCraft ReligionExtraData safely so ported religion systems see consistent Faith,
            // Holy City (school origin city), and Religious Head (current school master)!
            try
            {
                if (EmpireWorld.Current == w && rel.data != null)
                {
                    var extra = rel.GetOrCreate();
                    if (extra != null)
                    {
                        if (string.IsNullOrEmpty(extra.Faith)) extra.Faith = def.FaithTypeName;
                        if (rec != null)
                        {
                            var originCity = CityById(w, rec.OriginCityId);
                            if (originCity != null && originCity.Alive) extra.CityID = originCity.Key;
                            var master = PersonById(w, rec.CurrentMasterPersonId);
                            if (master != null && master.Alive) extra.LeaderID = master.Key;
                        }
                    }
                }
            }
            catch { }

            return rel;
        }

        static void SyncRealmStateReligion(
            EmpireWorld w, AW3SchoolWorldState st, Realm realm,
            string stateSchoolId, string prevStateSchoolId)
        {
            var rel = EnsureSchoolReligion(w, st, stateSchoolId, realm);
            if (rel == null || !rel.Alive) return;

            bool changed = !string.Equals(prevStateSchoolId, stateSchoolId, StringComparison.Ordinal);
            bool realmRelChanged = realm.Religion != rel;

            if (realmRelChanged) realm.SetReligion(rel);
            if (realm.Ruler != null && realm.Ruler.Alive && realm.Ruler.Religion != rel)
                realm.Ruler.SetReligion(rel);

            // Each city adopts its locally strongest school's religion, defaulting to the realm's state religion!
            for (int i = 0; i < realm.Cities.Count; i++)
            {
                var city = realm.Cities[i];
                if (city == null || !city.Alive) continue;
                string cityTopSchool = stateSchoolId;
                float bestInf = 0.20f;
                for (int sIdx = 0; sIdx < AW3SchoolCatalog.Schools.Count; sIdx++)
                {
                    string sid = AW3SchoolCatalog.Schools[sIdx].Id;
                    if (!st.CityLedgers.TryGetValue(AW3SchoolWorldState.LedgerKey(city.Id, sid), out var led)) continue;
                    if (led.CombinedInfluence > bestInf)
                    {
                        bestInf = led.CombinedInfluence;
                        cityTopSchool = sid;
                    }
                }
                var cityRel = string.Equals(cityTopSchool, stateSchoolId, StringComparison.Ordinal)
                    ? rel
                    : (EnsureSchoolReligion(w, st, cityTopSchool, realm) ?? rel);
                if (cityRel != null && city.Religion != cityRel)
                    city.SetReligion(cityRel);
            }

            // Update NationChronicle PolityRecord.ReligionName immediately!
            var polity = w.Chronicle?.ActiveForRealm(realm.Id);
            if (polity != null) polity.ReligionName = rel.Name;

            if (changed)
            {
                var def = AW3SchoolCatalog.FindSchool(stateSchoolId);
                string civShort = def != null ? AW3SchoolCatalog.CivCircleShortName(def.OriginCivCircle) : "诸子";
                string sName = def != null ? def.Name : stateSchoolId;
                string text = string.IsNullOrEmpty(prevStateSchoolId)
                    ? $"奉派为教：{realm.Name}以【{civShort}·{sName}】势冠全国，奉「{rel.Name}」为国教。"
                    : $"改奉国教：{realm.Name}因【{civShort}·{sName}】兴盛，由「{AW3SchoolCatalog.SchoolReligionTitle(prevStateSchoolId)}」改奉「{rel.Name}」为国教。";
                AW3ChronicleBridge.RecordRealmEvent(w, realm, PolityEventCategory.Culture, text,
                    postToNews: !string.IsNullOrEmpty(prevStateSchoolId),
                    targetCityId: realm.Capital != null ? realm.Capital.Id : -1);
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

            int inactiveJourneys = 0;
            for (int i = 0; i < st.Journeys.Count; i++)
                if (!st.Journeys[i].Active) inactiveJourneys++;
            if (inactiveJourneys > AW3SchoolWorldState.MaxPersistedHistoricalJourneys)
            {
                int toDrop = inactiveJourneys - AW3SchoolWorldState.MaxPersistedHistoricalJourneys;
                for (int i = 0; i < st.Journeys.Count && toDrop > 0; )
                {
                    if (!st.Journeys[i].Active)
                    {
                        st.Journeys.RemoveAt(i);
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

        static string ResolveCityArchitectureFamily(City city, Realm realm)
        {
            if (city?.Culture != null && !string.IsNullOrWhiteSpace(city.Culture.Family))
                return city.Culture.Family;
            string fam = AW3FeatureGate.ResolveCultureFamily(realm);
            return string.IsNullOrWhiteSpace(fam) ? "Huaxia" : fam;
        }

        static AW3AcademyRecord FindAcademyById(AW3SchoolWorldState st, long academyId)
        {
            if (st == null || academyId < 0) return null;
            for (int i = 0; i < st.Academies.Count; i++)
                if (st.Academies[i].AcademyId == academyId) return st.Academies[i];
            return null;
        }

        static AW3AcademyRecord FindCityAcademyForSchool(AW3SchoolWorldState st, int cityId, string schoolId)
        {
            if (st == null || cityId < 0) return null;
            for (int i = 0; i < st.Academies.Count; i++)
                if (st.Academies[i].CityId == cityId && string.Equals(st.Academies[i].SchoolId, schoolId, StringComparison.Ordinal))
                    return st.Academies[i];
            return null;
        }

        static int CountCityAllPresentScholars(EmpireWorld w, AW3SchoolWorldState st, int cityId)
        {
            int c = 0;
            foreach (var kv in st.Memberships)
            {
                var m = kv.Value;
                if (!m.Active || m.InTransit || m.ResidenceCityId != cityId) continue;
                var p = PersonById(w, m.PersonId);
                if (p != null && p.Alive) c++;
            }
            return c;
        }

        static void EnsureOrUpgradeAcademy(EmpireWorld w, AW3SchoolWorldState st, string schoolId, City city, Realm realm)
        {
            string fam = ResolveCityArchitectureFamily(city, realm);
            AW3CivCircle civ = AW3FeatureGate.ResolveRealmCivCircle(realm);
            for (int i = 0; i < st.Academies.Count; i++)
            {
                var existing = st.Academies[i];
                if (existing.CityId == city.Id && string.Equals(existing.SchoolId, schoolId, StringComparison.Ordinal))
                {
                    existing.Level = Math.Min(3, existing.Level + 1);
                    existing.RealmId = realm.Id;
                    existing.CivCircle = civ;
                    existing.ArchitectureFamily = fam;
                    existing.TierTitle = AW3SchoolCatalog.AcademyTierTitle(fam, civ, existing.Level);
                    existing.Name = city.Name + existing.TierTitle;
                    existing.StudentTally += 30 * existing.Level;
                    return;
                }
            }
            string tierTitle = AW3SchoolCatalog.AcademyTierTitle(fam, civ, 1);
            st.Academies.Add(new AW3AcademyRecord
            {
                AcademyId = w.AW3.TakeId(),
                SchoolId = schoolId,
                CityId = city.Id,
                RealmId = realm.Id,
                Name = city.Name + tierTitle,
                CivCircle = civ,
                ArchitectureFamily = fam,
                TierTitle = tierTitle,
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
                if (!m.Active || m.InTransit || m.ResidenceCityId != cityId || !string.Equals(m.SchoolId, schoolId, StringComparison.Ordinal)) continue;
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
                if (!m.Active || m.InTransit || m.ResidenceCityId != cityId || string.Equals(m.SchoolId, schoolId, StringComparison.Ordinal)) continue;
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

        static Realm ResolveSuzerainRealm(Realm realm)
        {
            if (realm == null || !realm.Alive) return null;
            try
            {
                var emp = realm.GetEmpire();
                if (emp != null && emp.Alive && emp.CoreKingdom != null && emp.CoreKingdom.Alive && emp.CoreKingdom != realm)
                    return emp.CoreKingdom;
            }
            catch { }
            return null;
        }

        static Person PersonById(EmpireWorld w, int id) =>
            id >= 0 && id < w.People.Count ? w.People[id] : null;

        static City CityById(EmpireWorld w, int id) =>
            id >= 0 && id < w.Cities.Count ? w.Cities[id] : null;
    }
}
