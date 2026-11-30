using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    // Per-world state container for all AncientWarfare 3.0 (AW3) fusion modules.
    // Replaces AW3's 90 SQLite [TableDef] tables with pure C# deterministic in-memory
    // dictionaries serialized as a single compressed EmpireSave v10 section — zero static
    // cross-world leaks, zero native SQLite DLLs, and deterministic across saves/replays.
    public sealed class AW3State
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion = CurrentSchemaVersion;

        // Culture-level feature overrides (cultureFamily -> enabled) for editor / runtime control.
        // Defaults are governed by AW3FeatureGate (Huaxia enabled by default; others opt-in via CultureRule).
        public Dictionary<string, bool> CultureFeatureOverrides = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // Audit trail of AW3 fusion events bridged into NationChronicle (PolityId -> count).
        public Dictionary<int, int> BridgedEventCounts = new Dictionary<int, int>();

        // Monotonic deterministic ID generator scoped strictly to this world's AW3 records
        // (schools, careers, exam sessions, bureaus, treaties, etc. added in Phases 1–3).
        public long NextRecordId = 1;

        // Phase 1A: Hundred Schools, Academies, Master Lineage, Guest Ministers & Debates.
        public AW3SchoolWorldState Schools = new AW3SchoolWorldState();

        // Phase 1B: Official Careers, Three-Stage Civil Exams, Civil/Military Bureaus & Harem.
        public AW3CourtWorldState Court = new AW3CourtWorldState();

        // Extensible versioned module payloads populated incrementally across Phases 1–3
        // (kept null/empty when unused so bare worlds never bloat saves).
        public Dictionary<string, string> ModulePayloads = new Dictionary<string, string>(StringComparer.Ordinal);

        [JsonIgnore]
        public bool HasData =>
            CultureFeatureOverrides.Count > 0 ||
            BridgedEventCounts.Count > 0 ||
            ModulePayloads.Count > 0 ||
            (Schools != null && Schools.HasData) ||
            (Court != null && Court.HasData) ||
            NextRecordId > 1;

        public long TakeId() => NextRecordId++;

        public void Clear()
        {
            SchemaVersion = CurrentSchemaVersion;
            CultureFeatureOverrides.Clear();
            BridgedEventCounts.Clear();
            ModulePayloads.Clear();
            Schools.Clear();
            Court.Clear();
            NextRecordId = 1;
        }

        public byte[] EncodeCompressed()
        {
            if (!HasData) return Array.Empty<byte>();
            var dto = new SerializedDto
            {
                SchemaVersion = SchemaVersion,
                NextRecordId = NextRecordId,
                CultureFeatureOverrides = SortDict(CultureFeatureOverrides),
                BridgedEventCounts = SortDict(BridgedEventCounts),
                ModulePayloads = SortDict(ModulePayloads),
                Schools = Schools != null && Schools.HasData ? EncodeSchools(Schools) : null,
                Court = Court != null && Court.HasData ? EncodeCourt(Court) : null
            };
            string json = JsonConvert.SerializeObject(dto, Formatting.None);
            byte[] utf8 = Encoding.UTF8.GetBytes(json);
            using var ms = new MemoryStream(Math.Max(64, utf8.Length / 2));
            using (var gz = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
                gz.Write(utf8, 0, utf8.Length);
            return ms.ToArray();
        }

        public void DecodeCompressed(byte[] bytes)
        {
            Clear();
            if (bytes == null || bytes.Length == 0) return;
            using var src = new MemoryStream(bytes);
            using var gz = new GZipStream(src, CompressionMode.Decompress);
            using var sr = new StreamReader(gz, Encoding.UTF8);
            string json = sr.ReadToEnd();
            if (string.IsNullOrWhiteSpace(json)) return;
            var dto = JsonConvert.DeserializeObject<SerializedDto>(json);
            if (dto == null) return;
            SchemaVersion = dto.SchemaVersion > 0 ? dto.SchemaVersion : CurrentSchemaVersion;
            NextRecordId = Math.Max(1, dto.NextRecordId);
            if (dto.CultureFeatureOverrides != null)
                foreach (var kv in dto.CultureFeatureOverrides) CultureFeatureOverrides[kv.Key] = kv.Value;
            if (dto.BridgedEventCounts != null)
                foreach (var kv in dto.BridgedEventCounts) BridgedEventCounts[kv.Key] = kv.Value;
            if (dto.ModulePayloads != null)
                foreach (var kv in dto.ModulePayloads) ModulePayloads[kv.Key] = kv.Value;
            if (dto.Schools != null)
                DecodeSchools(dto.Schools, Schools);
            if (dto.Court != null)
                DecodeCourt(dto.Court, Court);
        }

        static SortedDictionary<TKey, TVal> SortDict<TKey, TVal>(Dictionary<TKey, TVal> source)
        {
            var sorted = new SortedDictionary<TKey, TVal>();
            if (source != null)
                foreach (var kv in source) sorted[kv.Key] = kv.Value;
            return sorted;
        }

        static SortedDictionary<string, TVal> SortOrdinal<TVal>(Dictionary<string, TVal> source)
        {
            var sorted = new SortedDictionary<string, TVal>(StringComparer.Ordinal);
            if (source != null)
                foreach (var kv in source) sorted[kv.Key] = kv.Value;
            return sorted;
        }

        static SchoolsDto EncodeSchools(AW3SchoolWorldState s)
        {
            var snaps = new SortedDictionary<int, AW3RealmSchoolSnapshot>();
            foreach (var kv in s.RealmSnapshots)
            {
                var orig = kv.Value;
                if (orig == null) continue;
                // Copy with deterministically sorted shares dictionary.
                var copy = new AW3RealmSchoolSnapshot
                {
                    RealmId = orig.RealmId,
                    NativeCivCircle = orig.NativeCivCircle,
                    DominantSchoolId = orig.DominantSchoolId,
                    DominantShare = orig.DominantShare,
                    StateReligionSchoolId = orig.StateReligionSchoolId,
                    StateReligionName = orig.StateReligionName,
                    StateReligionShare = orig.StateReligionShare,
                    StateReligionIsForeign = orig.StateReligionIsForeign,
                    AdoptedSchoolId = orig.AdoptedSchoolId,
                    AdoptedFromCivName = orig.AdoptedFromCivName,
                    ForeignSchoolShare = orig.ForeignSchoolShare,
                    IncomingInfluenceCount = orig.IncomingInfluenceCount,
                    Livelihood = orig.Livelihood,
                    War = orig.War,
                    Aggression = orig.Aggression,
                    Peace = orig.Peace,
                    Order = orig.Order,
                    Commerce = orig.Commerce,
                    Technology = orig.Technology,
                    Contending = orig.Contending,
                    OrthodoxSchoolId = orig.OrthodoxSchoolId,
                    ActiveAcademies = orig.ActiveAcademies,
                    ActiveGuestMinisters = orig.ActiveGuestMinisters,
                    UpdatedMonth = orig.UpdatedMonth
                };
                if (orig.SchoolShares != null)
                    foreach (var sk in SortOrdinal(orig.SchoolShares)) copy.SchoolShares[sk.Key] = sk.Value;
                snaps[kv.Key] = copy;
            }
            return new SchoolsDto
            {
                EligibleYear = s.EligibleYear,
                LastProcessedYear = s.LastProcessedYear,
                SpawnedCanonicalMasters = SortOrdinal(s.SpawnedCanonicalMasters),
                LastDescentYearBySchool = SortOrdinal(s.LastDescentYearBySchool),
                Schools = SortOrdinal(s.Schools),
                Academies = s.Academies,
                Memberships = SortDict(s.Memberships),
                GuestMinisters = s.GuestMinisters,
                Debates = s.Debates,
                CityLedgers = SortOrdinal(s.CityLedgers),
                RealmSnapshots = snaps,
                InfluenceEdges = SortOrdinal(s.InfluenceEdges),
                AdoptedSchoolsByRealm = SortDict(s.AdoptedSchoolsByRealm),
                Journeys = s.Journeys
            };
        }

        static void DecodeSchools(SchoolsDto dto, AW3SchoolWorldState dst)
        {
            dst.Clear();
            dst.EligibleYear = dto.EligibleYear;
            dst.LastProcessedYear = dto.LastProcessedYear;
            if (dto.SpawnedCanonicalMasters != null)
                foreach (var kv in dto.SpawnedCanonicalMasters) dst.SpawnedCanonicalMasters[kv.Key] = kv.Value;
            if (dto.LastDescentYearBySchool != null)
                foreach (var kv in dto.LastDescentYearBySchool) dst.LastDescentYearBySchool[kv.Key] = kv.Value;
            if (dto.Schools != null)
                foreach (var kv in dto.Schools) dst.Schools[kv.Key] = kv.Value;
            if (dto.Academies != null) dst.Academies.AddRange(dto.Academies);
            if (dto.Memberships != null)
                foreach (var kv in dto.Memberships) dst.Memberships[kv.Key] = kv.Value;
            if (dto.GuestMinisters != null) dst.GuestMinisters.AddRange(dto.GuestMinisters);
            if (dto.Debates != null) dst.Debates.AddRange(dto.Debates);
            if (dto.CityLedgers != null)
                foreach (var kv in dto.CityLedgers) dst.CityLedgers[kv.Key] = kv.Value;
            if (dto.RealmSnapshots != null)
                foreach (var kv in dto.RealmSnapshots) dst.RealmSnapshots[kv.Key] = kv.Value;
            if (dto.InfluenceEdges != null)
                foreach (var kv in dto.InfluenceEdges) dst.InfluenceEdges[kv.Key] = kv.Value;
            if (dto.AdoptedSchoolsByRealm != null)
                foreach (var kv in dto.AdoptedSchoolsByRealm) dst.AdoptedSchoolsByRealm[kv.Key] = kv.Value ?? new List<AW3RealmAdoptedSchool>();
            if (dto.Journeys != null) dst.Journeys.AddRange(dto.Journeys);
        }

        sealed class SchoolsDto
        {
            public int EligibleYear;
            public int LastProcessedYear;
            public SortedDictionary<string, int> SpawnedCanonicalMasters;
            public SortedDictionary<string, int> LastDescentYearBySchool;
            public SortedDictionary<string, AW3SchoolRecord> Schools;
            public List<AW3AcademyRecord> Academies;
            public SortedDictionary<int, AW3ScholarMembership> Memberships;
            public List<AW3GuestMinisterRecord> GuestMinisters;
            public List<AW3SchoolDebateRecord> Debates;
            public SortedDictionary<string, AW3CitySchoolLedger> CityLedgers;
            public SortedDictionary<int, AW3RealmSchoolSnapshot> RealmSnapshots;
            public SortedDictionary<string, AW3SchoolInfluenceEdge> InfluenceEdges;
            public SortedDictionary<int, List<AW3RealmAdoptedSchool>> AdoptedSchoolsByRealm;
            public List<AW3ScholarJourneyRecord> Journeys;
        }

        static CourtDto EncodeCourt(AW3CourtWorldState c)
        {
            return new CourtDto
            {
                LastProcessedYear = c.LastProcessedYear,
                LastPregnancyMonth = c.LastPregnancyMonth,
                Careers = SortDict(c.Careers),
                Bureaus = SortDict(c.Bureaus),
                ExamSessions = c.ExamSessions,
                HaremSeats = c.HaremSeats,
                RealmSnapshots = SortDict(c.RealmSnapshots),
                ExamAnchorYears = SortDict(c.ExamAnchorYears),
                LastMeritRewardYears = SortDict(c.LastMeritRewardYears)
            };
        }

        static void DecodeCourt(CourtDto dto, AW3CourtWorldState dst)
        {
            dst.Clear();
            dst.LastProcessedYear = dto.LastProcessedYear;
            dst.LastPregnancyMonth = dto.LastPregnancyMonth;
            if (dto.Careers != null)
                foreach (var kv in dto.Careers) dst.Careers[kv.Key] = kv.Value;
            if (dto.Bureaus != null)
                foreach (var kv in dto.Bureaus) dst.Bureaus[kv.Key] = kv.Value;
            if (dto.ExamSessions != null) dst.ExamSessions.AddRange(dto.ExamSessions);
            if (dto.HaremSeats != null) dst.HaremSeats.AddRange(dto.HaremSeats);
            if (dto.RealmSnapshots != null)
                foreach (var kv in dto.RealmSnapshots) dst.RealmSnapshots[kv.Key] = kv.Value;
            if (dto.ExamAnchorYears != null)
                foreach (var kv in dto.ExamAnchorYears) dst.ExamAnchorYears[kv.Key] = kv.Value;
            if (dto.LastMeritRewardYears != null)
                foreach (var kv in dto.LastMeritRewardYears) dst.LastMeritRewardYears[kv.Key] = kv.Value;
        }

        sealed class CourtDto
        {
            public int LastProcessedYear;
            public int LastPregnancyMonth;
            public SortedDictionary<int, AW3OfficialCareerRecord> Careers;
            public SortedDictionary<int, AW3CityBureauRecord> Bureaus;
            public List<AW3ExamSessionRecord> ExamSessions;
            public List<AW3HaremSeatRecord> HaremSeats;
            public SortedDictionary<int, AW3RealmCourtSnapshot> RealmSnapshots;
            public SortedDictionary<int, int> ExamAnchorYears;
            public SortedDictionary<int, int> LastMeritRewardYears;
        }

        sealed class SerializedDto
        {
            public int SchemaVersion;
            public long NextRecordId;
            public SortedDictionary<string, bool> CultureFeatureOverrides;
            public SortedDictionary<int, int> BridgedEventCounts;
            public SortedDictionary<string, string> ModulePayloads;
            public SchoolsDto Schools;
            public CourtDto Court;
        }
    }
}
