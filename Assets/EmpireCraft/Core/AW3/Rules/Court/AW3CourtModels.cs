using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    // Pure C# serializable state models for AW3 Phase 1B:
    //   1) Real Official Career History (九品十八阶 / 武勋十二转 + permanent tenure biography)
    //   2) Three-Stage Civil Service Examinations (乡试/会试/殿试 or 郡试/国试 + 状元/榜眼/探花)
    //   3) Civil Prefecture (民州) vs Military Commandery (军府) Local Bureaus
    //   4) Imperial/Royal Harem (后宫位份, fixed seats, favor, legitimate vs consort births)
    // Stored per-world on EmpireWorld.AW3.Court (serialized cleanly inside EmpireSave v10).

    public sealed class AW3CareerHistoryEntry
    {
        public int RealmId = -1;
        public string RealmName = "";
        public int CityId = -1;
        public string CityName = "";
        public string OfficeId = "";
        public string OfficeTitle = "";
        public int Rank; // 1..18 at time of entry/peak
        public int StartYear;
        public int EndYear = -1;
        public bool IsCurrent = true;
        public string EndReason = "";
        public string Note = "";
    }

    public sealed class AW3OfficialCareerRecord
    {
        public int PersonId = -1;
        public string PersonName = "";
        public int RealmId = -1;
        public AW3CareerTrack Track = AW3CareerTrack.Civil;
        public int Rank; // 0=Unranked, 1..18 (从九品..正一品)
        public string CurrentOfficeId = "";
        public string CurrentOfficeTitle = "";
        public int CurrentCityId = -1;
        public string SchoolId = "";
        public AW3ExamQualification Qualification = AW3ExamQualification.None;
        public int QualificationRealmId = -1;
        public string ExamHonor = ""; // "状元", "榜眼", "探花", "榜首", or ""
        public float CivilMerit;
        public int MilitaryMerit;
        public int LastEvaluationYear = -1;
        public int LastEvaluationGrade = 2; // 0=上上..4=下考
        public int TermEndYear = -1;
        public int NobleRank; // 0..8
        public int LastRewardYear = -1;
        public bool Active = true;
        public List<AW3CareerHistoryEntry> History = new List<AW3CareerHistoryEntry>();
    }

    public sealed class AW3BureauSlot
    {
        public int SlotIndex;
        public string OfficeId = "";
        public string OfficeTitle = "";
        public string PreferredSchoolId = "";
        public int HolderPersonId = -1;
        public string HolderName = "";
        public string HolderSchoolId = "";
        public int AppointedYear = -1;
    }

    public sealed class AW3CityBureauRecord
    {
        public int CityId = -1;
        public string CityName = "";
        public int RealmId = -1;
        public AW3BureauKind Kind = AW3BureauKind.CivilPrefecture;
        public string BureauName = "";
        public float Efficiency = 30f; // 30..100
        public int LastRefreshYear = -1;
        public bool IsFrontier;
        public List<AW3BureauSlot> Slots = new List<AW3BureauSlot>();
    }

    public sealed class AW3ExamLaureate
    {
        public int Rank; // 1=状元/榜首, 2=榜眼, 3=探花
        public int PersonId = -1;
        public string PersonName = "";
        public string SchoolId = "";
        public string SocialOrigin = "commoner"; // "noble", "declined_noble", "commoner"
        public int RawScore;
        public int FinalScore;
        public AW3ExamQualification Qualification = AW3ExamQualification.Jinshi;
        public string HonorTitle = "";
    }

    public sealed class AW3ExamSessionRecord
    {
        public long SessionId;
        public int Year;
        public int Month;
        public int RealmId = -1;
        public string RealmName = "";
        public AW3ExamMode Mode = AW3ExamMode.Imperial;
        public string DominantSchoolId = "";
        public int ApplicantCount;
        public int Stage1Passed; // 乡试 / 郡试
        public int Stage2Passed; // 会试 (0 for Tribute mode)
        public int FinalPassed;  // 殿试 / 国试
        public List<AW3ExamLaureate> TopLaureates = new List<AW3ExamLaureate>();
        public string Summary = "";
    }

    public sealed class AW3HaremSeatRecord
    {
        public long RecordId;
        public int RealmId = -1;
        public int RulerPersonId = -1;
        public string RulerName = "";
        public int ConsortPersonId = -1;
        public string ConsortName = "";
        public string OriginClanName = "";
        public string OriginRealmName = "";
        public AW3HaremKind Kind = AW3HaremKind.Consort;
        public string SeatCode = "";
        public string Title = "";
        public AW3HaremCandidateClass CandidateClass = AW3HaremCandidateClass.Noble;
        public int EnteredMonth;
        public int EndedMonth = -1;
        public bool Active = true;
        public int Favor = 55; // 0..100
        public int ChildrenBorn;
        public string EndReason = "";
    }

    public sealed class AW3RealmCourtSnapshot
    {
        public int RealmId = -1;
        public AW3RealmCourtTier Tier = AW3RealmCourtTier.Kingdom;
        public AW3ExamMode ExamMode = AW3ExamMode.Tribute;
        public int LastExamYear = -1;
        public int NextExamYear = -1;
        public int ActiveOfficials;
        public int CentralFilled;
        public int CentralSlots;
        public int CivilPrefectures;
        public int MilitaryCommanderies;
        public float AvgBureauEfficiency;
        public int WaitingReserveCount;
        public int ActiveConsorts;
        public int ConsortCapacity;
        public bool HasPrincipalWife;
        public int UpdatedMonth = -1;
    }

    public sealed class AW3CourtWorldState
    {
        public const int MaxPersistedExams = 120;
        public const int MaxPersistedInactiveHarem = 160;
        public const int MaxCareerHistoryPerOfficer = 16;

        public int LastProcessedYear = -1;
        public int LastPregnancyMonth = -1;

        // PersonId -> full official career & history biography.
        public Dictionary<int, AW3OfficialCareerRecord> Careers = new Dictionary<int, AW3OfficialCareerRecord>();

        // CityId -> local Civil Prefecture (民州) or Military Commandery (军府) bureau.
        public Dictionary<int, AW3CityBureauRecord> Bureaus = new Dictionary<int, AW3CityBureauRecord>();

        // Chronological archive of all held civil service exam sessions.
        public List<AW3ExamSessionRecord> ExamSessions = new List<AW3ExamSessionRecord>();

        // Active & archived harem seats across realms.
        public List<AW3HaremSeatRecord> HaremSeats = new List<AW3HaremSeatRecord>();

        // RealmId -> cached summary snapshot.
        public Dictionary<int, AW3RealmCourtSnapshot> RealmSnapshots = new Dictionary<int, AW3RealmCourtSnapshot>();

        // RealmId -> exam anchor year (for 3-year cycle).
        public Dictionary<int, int> ExamAnchorYears = new Dictionary<int, int>();

        // RealmId -> last merit reward year.
        public Dictionary<int, int> LastMeritRewardYears = new Dictionary<int, int>();

        [JsonIgnore]
        public bool HasData =>
            LastProcessedYear >= 0 ||
            Careers.Count > 0 ||
            Bureaus.Count > 0 ||
            ExamSessions.Count > 0 ||
            HaremSeats.Count > 0 ||
            RealmSnapshots.Count > 0;

        public void Clear()
        {
            LastProcessedYear = -1;
            LastPregnancyMonth = -1;
            Careers.Clear();
            Bureaus.Clear();
            ExamSessions.Clear();
            HaremSeats.Clear();
            RealmSnapshots.Clear();
            ExamAnchorYears.Clear();
            LastMeritRewardYears.Clear();
        }
    }
}
