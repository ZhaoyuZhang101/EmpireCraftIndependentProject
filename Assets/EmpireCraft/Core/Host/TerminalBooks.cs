using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // The phone terminal's books (mod Terminal/TerminalHost.General, Ambition, Gentry, Prince): what players playing a
    // general, a ruler's ambition, a gentry family or a prince have done, saved with the world (DataManager).
    // Nobody plays these here; a save that has some keeps them as they were (each book hands back what it read).
    // The records are the mod's, field for field, so they round-trip.
    public sealed class MeritEntry
    {
        public int year, pts;
        public string text = "";
    }

    public sealed class GeneralRecord
    {
        public long id;
        public int wen = -1, wu, mou, de;
        public float favor = 45f, loyalty = 50f, suspicion = 20f;
        public int post, peerage, xun, grade, merit, service, guards;
        public int fields, shops, ap = 3, quarter = int.MinValue, course;
        public string tutor;
        public bool married, hostage, seeded;
        public int heat;
        public long corpsId = -1;
        public long successor = -1;
        public Dictionary<long, int> training = new();
        public List<string> feats = new();
        public List<string> log = new();
        public string crisis;
    }

    public sealed class AmbitionRecord
    {
        public long id;
        public string seat = "", ruler = "", realm = "", ambition = "";
        public int startYear, endYear = -1, since, changed = int.MinValue;
        public int baseCities, baseMoney, baseMandate = -1, baseMalady = -1, baseRenown, peaceYears;
        public int lastYear = int.MinValue, lastCities = -1, lastWon, lastLost, lastRebels;
        public int score;
        public List<string> done = new();
        public List<MeritEntry> merits = new();
        public bool finished;
        public string tier = "", comment = "", shi = "", shiReason = "";
        public long empireId = -1, reignId = -1, realmId = -1;
    }

    public sealed class GentryRecord
    {
        public long id;
        public int wen = -1, wu, mou, de;
        public float favor = 30f, patron;
        public int office, peerage, xun, grade, merit, service, retainers, proteges;
        public int fields, shops, ships, ap = 3, quarter = int.MinValue, course;
        public string tutor;
        public bool married, lead;
        public int donated, heat;
        public int lastExamYear = int.MinValue, lastRecommendYear = int.MinValue;
        public long bet = -1, betRuler = -1, betRealm = -1, realmId = -1;
        public long successor = -1;
        public Dictionary<long, int> training = new();
        public List<string> feats = new();
        public List<string> log = new();
        public string crisis;
        public string crisisArg;
    }

    public sealed class PrinceRecord
    {
        public long id;
        public int wen = -1, wu, mou, de;
        public float favor = 40f;
        public int peerage, xun, office, grade, merit, service, retainers;
        public int fields, shops, ap = 3, quarter = int.MinValue, course;
        public string tutor;
        public bool fief, married, framed, toppled;
        public int confined;
        public Dictionary<string, float> backers = new();
        public long successor = -1;
        public Dictionary<long, int> training = new();
        public List<string> feats = new();
        public List<string> log = new();
        public string crisis;
        public long crisisTarget = -1;
        public int lastCrisisYear = int.MinValue;
    }

    public static class GeneralBook
    {
        static List<GeneralRecord> _saved = new List<GeneralRecord>();
        public static List<GeneralRecord> Save() => new List<GeneralRecord>(_saved);
        public static void Load(List<GeneralRecord> saved) { _saved = saved ?? new List<GeneralRecord>(); }
        public static void ResetWorldState() => _saved = new List<GeneralRecord>();
    }

    public static class AmbitionBook
    {
        static List<AmbitionRecord> _saved = new List<AmbitionRecord>();
        public static List<AmbitionRecord> Save() => new List<AmbitionRecord>(_saved);
        public static void Load(List<AmbitionRecord> saved) { _saved = saved ?? new List<AmbitionRecord>(); }
        public static void ResetWorldState() => _saved = new List<AmbitionRecord>();
    }

    public static class GentryBook
    {
        static List<GentryRecord> _saved = new List<GentryRecord>();
        public static List<GentryRecord> Save() => new List<GentryRecord>(_saved);
        public static void Load(List<GentryRecord> saved) { _saved = saved ?? new List<GentryRecord>(); }
        public static void ResetWorldState() => _saved = new List<GentryRecord>();
    }

    public static class PrinceBook
    {
        static List<PrinceRecord> _saved = new List<PrinceRecord>();
        public static List<PrinceRecord> Save() => new List<PrinceRecord>(_saved);
        public static void Load(List<PrinceRecord> saved) { _saved = saved ?? new List<PrinceRecord>(); }
        public static void ResetWorldState() => _saved = new List<PrinceRecord>();
    }

    public sealed class PalaceRecord
    {
        public long id;
        public float vigor = -1f;
        public int ap = 3, quarter = int.MinValue, extended, banquetYear = int.MinValue, restraintYear = int.MinValue, lastYear = int.MinValue;
        public long favorite = -1;
        public Dictionary<long, int> rapport = new();
        public Dictionary<long, int> love = new();
        public Dictionary<long, int> lastBirth = new();
        public List<string> log = new();
    }

    public sealed class RitesRecord
    {
        public long id;
        public Dictionary<string, int> last = new();
        public string project = "";
        public int projectStart, projectDone, projectPaid = int.MinValue, projectStalls;
        public long projectCost;
        public List<string> log = new();
    }

    public sealed class OfficialCase
    {
        public string kind;
        public string arg;
        public long who = -1;
        public int month;
    }

    public sealed class OfficialRecord
    {
        public long id;
        public float favor = -1f, repute;
        public int tokens = 3, quarter = int.MinValue, heat;
        public long post = -1;
        public int postSince = int.MinValue;
        public string postName = "";
        public long cityId = -1;
        public int basePop;
        public long baseRemit = -1;
        public int school = int.MinValue;
        public string plea = "";
        public bool greased;
        public List<OfficialCase> cases = new();
        public Dictionary<long, int> evidence = new();
        public long target = -1;
        public string crime = "graft";
        public double voiced = -1d;
        public int lastGrade = -1;
        public List<string> log = new();
    }

    public static class PalaceBook
    {
        static List<PalaceRecord> _saved = new List<PalaceRecord>();
        public static List<PalaceRecord> Save() => new List<PalaceRecord>(_saved);
        public static void Load(List<PalaceRecord> saved) { _saved = saved ?? new List<PalaceRecord>(); }
        public static void ResetWorldState() => _saved = new List<PalaceRecord>();
    }

    public static class RitesBook
    {
        static List<RitesRecord> _saved = new List<RitesRecord>();
        public static List<RitesRecord> Save() => new List<RitesRecord>(_saved);
        public static void Load(List<RitesRecord> saved) { _saved = saved ?? new List<RitesRecord>(); }
        public static void ResetWorldState() => _saved = new List<RitesRecord>();
    }

    // The phone's life stories (their choices, ties and holdings) are the mod's phone terminal: no one plays one here.
    public sealed class LifeRecord { public long id; public string role = ""; }

    public static class LifeBook
    {
        static List<LifeRecord> _saved = new List<LifeRecord>();
        public static List<LifeRecord> Save() => new List<LifeRecord>(_saved);
        public static void Load(List<LifeRecord> saved) { _saved = saved ?? new List<LifeRecord>(); }
        public static void ResetWorldState() => _saved = new List<LifeRecord>();
    }

    public static class OfficialBook
    {
        static List<OfficialRecord> _saved = new List<OfficialRecord>();
        public static List<OfficialRecord> Save() => new List<OfficialRecord>(_saved);
        public static void Load(List<OfficialRecord> saved) { _saved = saved ?? new List<OfficialRecord>(); }
        public static void ResetWorldState() => _saved = new List<OfficialRecord>();
        // A local official who founded schools raises the city's culture: no one plays one.
        public static float SchoolBonus(City city) => 0f;
    }
}
