using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    // Pure C# serializable state models for AW3 Phase 1A (Hundred Schools, Academies,
    // Master Lineage with preserved deceased nodes, Travelling Guest Ministers, Debates,
    // City Ledgers, and Realm Dominant-School Policy Snapshots).
    // Lives strictly per-world on EmpireWorld.AW3.Schools — zero static cross-world leaks.

    public enum AW3SchoolStanding : byte
    {
        Member = 0,
        Disciple = 1,
        Teacher = 2,
        Leader = 3,
        CanonicalMaster = 4
    }

    public enum AW3MembershipSource : byte
    {
        CanonicalDescent = 0,
        DirectDiscipleship = 1,
        LaterDiscipleship = 2,
        EliteEnrollment = 3,
        AcademyAdmission = 4
    }

    public enum AW3DebateOutcome : byte
    {
        Draw = 0,
        NarrowFirstWin = 1,
        DecisiveFirstWin = 2,
        NarrowSecondWin = 3,
        DecisiveSecondWin = 4
    }

    public enum AW3SchoolInfluenceKind : byte
    {
        Inspiration = 0, // 启迪借鉴
        Syncretism = 1,  // 思想会通
        Rivalry = 2      // 论争激荡
    }

    public enum AW3AdoptionSource : byte
    {
        NaturalDiffusion = 0, // 民间传入
        GuestMinister = 1,    // 客卿引荐
        RoyalDecree = 2,      // 诏令采纳
        Suzerain = 3          // 宗主文教
    }

    public enum AW3TravelTransportMode : byte
    {
        FootRetinue = 0,  // 徒步负笈
        Carriage = 1,     // 轺车书舆
        CamelCaravan = 2, // 驼队商旅
        SteppeHorse = 3,  // 骏马毡车
        RiverBoat = 4,    // 舟楫航渡
        OceanShip = 5     // 航海商船
    }

    public enum AW3TravelPurpose : byte
    {
        LectureTour = 0,   // 游学讲学
        AcademyDebate = 1, // 赴院论道
        GrandExchange = 2, // 跨文明会讲
        GuestOffice = 3,   // 赴任客卿
        ReturnHome = 4     // 归乡讲学
    }

    public sealed class AW3ScholarJourneyRecord
    {
        public long JourneyId;
        public int PersonId = -1;
        public string PersonName = "";
        public string SchoolId = "";
        public int FromCityId = -1;
        public string FromCityName = "";
        public long FromAcademyId = -1;
        public int ToCityId = -1;
        public string ToCityName = "";
        public long TargetAcademyId = -1;
        public string TargetAcademyName = "";
        public AW3TravelTransportMode TransportMode = AW3TravelTransportMode.Carriage;
        public AW3TravelPurpose Purpose = AW3TravelPurpose.AcademyDebate;
        public int DepartureMonth;
        public int ArrivalMonth;
        public float Distance;
        public bool Active = true;

        public float ProgressAt(int currentMonth) => ProgressAt((double)currentMonth);

        public float ProgressAt(double currentMonth)
        {
            int span = Math.Max(1, ArrivalMonth - DepartureMonth);
            float t = (float)((currentMonth - DepartureMonth) / span);
            return t < 0f ? 0f : (t > 1f ? 1f : t);
        }
    }

    public sealed class AW3SchoolInfluenceEdge
    {
        public string SourceSchoolId = "";
        public string TargetSchoolId = "";
        public float Strength; // 0..100
        public AW3SchoolInfluenceKind Kind = AW3SchoolInfluenceKind.Inspiration;
        public bool CrossCiv;
        public int Interactions;
        public int LastUpdatedYear;
        public string Note = "";
    }

    public sealed class AW3RealmAdoptedSchool
    {
        public int RealmId = -1;
        public string SchoolId = "";
        public AW3CivCircle SourceCivCircle = AW3CivCircle.Huaxia;
        public AW3CivCircle RealmCivCircle = AW3CivCircle.Huaxia;
        public int AdoptedMonth;
        public AW3AdoptionSource Source = AW3AdoptionSource.NaturalDiffusion;
        public bool Active = true;
        public string Note = "";
    }

    public sealed class AW3MasterLineageNode
    {
        public int PersonId = -1;
        public string DisplayName = "";
        public string CanonicalMasterId = "";
        public int Generation = 1;
        public int MentorPersonId = -1;
        public string MentorName = "";
        public int OriginRealmId = -1;
        public string OriginCityName = "";
        public int TookOfficeMonth;
        public int EndedMonth = -1; // -1 while living / sitting master
        public bool Alive = true;
        public bool IsCanonical;
        public bool IsCurrentMaster;
        public int DirectDisciples;
        public int DebateWins;
        public List<string> Works = new List<string>();
    }

    public sealed class AW3SchoolRecord
    {
        public string SchoolId = "";
        public int FoundedMonth;
        public int OriginCityId = -1;
        public string OriginCityName = "";
        public int OriginRealmId = -1;
        public string OriginRealmName = "";
        public int FounderPersonId = -1;
        public string FounderName = "";
        public int CurrentMasterPersonId = -1;
        public long LinkedReligionKey = -1L; // Religion entity backed by this school (宗教作为学派子系统)
        public float Prestige = 25f; // 0..100
        public int TotalFollowers;
        public List<string> Works = new List<string>();
        // Full succession history — deceased masters are preserved as lineage nodes!
        public List<AW3MasterLineageNode> MasterLineage = new List<AW3MasterLineageNode>();
    }

    public sealed class AW3AcademyRecord
    {
        public long AcademyId;
        public string SchoolId = "";
        public int CityId = -1;
        public int RealmId = -1;
        public string Name = "";
        public AW3CivCircle CivCircle = AW3CivCircle.Huaxia;
        public string ArchitectureFamily = "Huaxia";
        public string TierTitle = "精舍";
        public int FoundedMonth;
        public int Level = 1; // 1..3
        public int ScholarCount;
        public int StudentTally; // Lightweight numerical tally (no actor spam!)
        public int LastLectureYear = -1;
        public int DebatesHosted;
        public int ExchangesHosted;
    }

    public sealed class AW3ScholarMembership
    {
        public int PersonId = -1;
        public string SchoolId = "";
        public int MentorPersonId = -1;
        public AW3SchoolStanding Standing = AW3SchoolStanding.Member;
        public AW3MembershipSource Source = AW3MembershipSource.EliteEnrollment;
        public int Generation = 1;
        public int JoinedMonth;
        public float Reputation = 15f; // 0..100
        public int DebateWins;
        public int LecturesGiven;
        public int LastLectureYear = -1;
        public string CanonicalMasterId = "";
        public int HomeRealmId = -1;
        public int ResidenceCityId = -1;
        public int PreviousCityId = -1;
        public long CurrentAcademyId = -1; // Real academy the scholar is currently attending/residing in
        public long ActiveJourneyId = -1;  // >= 0 while traveling between cities via dedicated transport
        public int LastTravelYear = -1;
        public bool IsNoble;
        public bool Active = true;

        [JsonIgnore]
        public bool InTransit => ActiveJourneyId >= 0;
    }

    public sealed class AW3GuestMinisterRecord
    {
        public long RecordId;
        public int PersonId = -1;
        public string PersonName = "";
        public string SchoolId = "";
        public int OriginRealmId = -1;
        public string OriginRealmName = "";
        public int HostRealmId = -1;
        public string HostRealmName = "";
        public int HostCityId = -1;
        public string OfficeId = "";
        public string OfficeTitle = "";
        public int StartMonth;
        public int TermEndMonth;
        public int EndedMonth = -1;
        public bool Active = true;
        public int Renewals;
        public string EndReason = "";
        public float ContributionScore;
    }

    public sealed class AW3SchoolDebateRecord
    {
        public long DebateId;
        public int Month;
        public int CityId = -1;
        public string CityName = "";
        public int RealmId = -1;
        public string RealmName = "";
        public long AcademyId = -1;       // Required real academy venue
        public string AcademyName = "";
        public int AcademyLevel = 1;
        public bool IsGrandExchange;      // true = 学院大交流/会讲; false = 学院大辩论
        public bool BothPresentVerified;  // true = both scholars verified physically present in venue academy
        public string TopicId = "";
        public string TopicName = "";
        public string FirstSchoolId = "";
        public string SecondSchoolId = "";
        public int FirstSpeakerId = -1;
        public string FirstSpeakerName = "";
        public int SecondSpeakerId = -1;
        public string SecondSpeakerName = "";
        public float FirstScore;
        public float SecondScore;
        public AW3DebateOutcome Outcome = AW3DebateOutcome.Draw;
        public float PrestigeShift;
        public string Summary = "";
    }

    public sealed class AW3CitySchoolLedger
    {
        public int CityId = -1;
        public string SchoolId = "";
        public float Tradition;      // Slow-decaying long-term cultural root (0..1)
        public float ActivePresence; // Medium-decaying active academy/scholar presence (0..1)
        public float Momentum;       // Fast-decaying recent lecture/debate surge (0..1)
        public int LastLectureYear = -1;
        public int FollowerEstimate;

        [JsonIgnore]
        public float CombinedInfluence => Tradition * 0.45f + ActivePresence * 0.35f + Momentum * 0.20f;
    }

    public sealed class AW3RealmSchoolSnapshot
    {
        public int RealmId = -1;
        public AW3CivCircle NativeCivCircle = AW3CivCircle.Huaxia;
        public string DominantSchoolId = "";
        public float DominantShare;
        public string StateReligionSchoolId = ""; // Strongest school serving as this realm's State Religion
        public string StateReligionName = "";
        public float StateReligionShare;
        public bool StateReligionIsForeign;
        public string AdoptedSchoolId = "";
        public string AdoptedFromCivName = "";
        public float ForeignSchoolShare;
        public int IncomingInfluenceCount;
        public Dictionary<string, float> SchoolShares = new Dictionary<string, float>(StringComparer.Ordinal);
        public float Livelihood = 0.5f;
        public float War = 0.5f;
        public float Aggression = 0.5f;
        public float Peace = 0.5f;
        public float Order = 0.5f;
        public float Commerce = 0.5f;
        public float Technology = 0.5f;
        public bool Contending;          // Synergy with AncientSchoolsSystem.Contending
        public string OrthodoxSchoolId = ""; // Synergy with AncientSchoolsSystem.Orthodox
        public int ActiveAcademies;
        public int ActiveGuestMinisters;
        public int UpdatedMonth = -1;

        public AW3PolicyWeights ToWeights() =>
            new AW3PolicyWeights(Livelihood, War, Aggression, Peace, Order, Commerce, Technology);
    }

    public sealed class AW3SchoolWorldState
    {
        public const int MaxPersistedDebates = 160;
        public const int MaxPersistedHistoricalGuests = 200;
        public const int MaxPersistedHistoricalJourneys = 160;

        public int EligibleYear;
        public int LastProcessedYear = -1;

        // Spawned canonical master IDs -> PersonId (ensures each historical master descends at most once).
        public Dictionary<string, int> SpawnedCanonicalMasters = new Dictionary<string, int>(StringComparer.Ordinal);

        // Last descent eligible year per school (fair round-robin wave selection).
        public Dictionary<string, int> LastDescentYearBySchool = new Dictionary<string, int>(StringComparer.Ordinal);

        // Founded schools (schoolId -> record).
        public Dictionary<string, AW3SchoolRecord> Schools = new Dictionary<string, AW3SchoolRecord>(StringComparer.Ordinal);

        // City academies (academyId -> record).
        public List<AW3AcademyRecord> Academies = new List<AW3AcademyRecord>();

        // Real Person memberships (personId -> membership).
        public Dictionary<int, AW3ScholarMembership> Memberships = new Dictionary<int, AW3ScholarMembership>();

        // Active & historical guest ministers.
        public List<AW3GuestMinisterRecord> GuestMinisters = new List<AW3GuestMinisterRecord>();

        // Chronological debate log.
        public List<AW3SchoolDebateRecord> Debates = new List<AW3SchoolDebateRecord>();

        // Per-city, per-school influence ledgers keyed by "{cityId}:{schoolId}".
        public Dictionary<string, AW3CitySchoolLedger> CityLedgers = new Dictionary<string, AW3CitySchoolLedger>(StringComparer.Ordinal);

        // Cached realm dominant school & AI policy weights (realmId -> snapshot).
        public Dictionary<int, AW3RealmSchoolSnapshot> RealmSnapshots = new Dictionary<int, AW3RealmSchoolSnapshot>();

        // Cross-school / cross-civilization mutual influence edges keyed by "{sourceSchoolId}->{targetSchoolId}".
        public Dictionary<string, AW3SchoolInfluenceEdge> InfluenceEdges = new Dictionary<string, AW3SchoolInfluenceEdge>(StringComparer.Ordinal);

        // Foreign-civilization schools formally adopted by realms (realmId -> list of adoptions).
        public Dictionary<int, List<AW3RealmAdoptedSchool>> AdoptedSchoolsByRealm = new Dictionary<int, List<AW3RealmAdoptedSchool>>();

        // Active & recent scholar travel journeys between cities/academies via dedicated transport.
        public List<AW3ScholarJourneyRecord> Journeys = new List<AW3ScholarJourneyRecord>();

        [JsonIgnore]
        public bool HasData =>
            EligibleYear > 0 ||
            LastProcessedYear >= 0 ||
            SpawnedCanonicalMasters.Count > 0 ||
            Schools.Count > 0 ||
            Academies.Count > 0 ||
            Memberships.Count > 0 ||
            GuestMinisters.Count > 0 ||
            Debates.Count > 0 ||
            CityLedgers.Count > 0 ||
            RealmSnapshots.Count > 0 ||
            InfluenceEdges.Count > 0 ||
            AdoptedSchoolsByRealm.Count > 0 ||
            Journeys.Count > 0;

        public void Clear()
        {
            EligibleYear = 0;
            LastProcessedYear = -1;
            SpawnedCanonicalMasters.Clear();
            LastDescentYearBySchool.Clear();
            Schools.Clear();
            Academies.Clear();
            Memberships.Clear();
            GuestMinisters.Clear();
            Debates.Clear();
            CityLedgers.Clear();
            RealmSnapshots.Clear();
            InfluenceEdges.Clear();
            AdoptedSchoolsByRealm.Clear();
            Journeys.Clear();
        }

        public static string LedgerKey(int cityId, string schoolId) => cityId.ToString() + ":" + (schoolId ?? "");
        public static string InfluenceKey(string sourceSchoolId, string targetSchoolId) => (sourceSchoolId ?? "") + "->" + (targetSchoolId ?? "");
    }
}
