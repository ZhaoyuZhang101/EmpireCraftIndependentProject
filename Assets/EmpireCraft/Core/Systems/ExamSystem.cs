// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Court/ExamSystem.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Mathf = EmpireCraft.Core.EcMath;
using System;
using System.Collections.Generic;
using System.Linq;
#if EC_PENDING
using NCMS.Extensions;
#endif

namespace EmpireCraft.Core
{
public static class ExamSystem
{
    public enum ExamType
    {
        City, //乡试
        Province, //会试
        Empire, //殿试
        Office //官员晋级
    }
    // 个人经历：现代国家的科举就是公务员考试，记作"通过某级公务员考试"
    private static string PassedText(Person actor, string level)
    {
        bool modern = actor?.Realm?.GetRegime()?.type == EmpireCraft.Core.RegimeType.Modern;
        return LM.Get(modern ? $"personal_history_civil_exam_{level}_passed" : $"personal_history_exam_{level}_passed");
    }

    public static void startExam(ExamType type, Entity nano)
    {
        switch (type) 
        {
            case ExamType.City:
                cityExamPrepare(nano);
                break;
            case ExamType.Province:
                provinceExamPrepare(nano);
                break;
            case ExamType.Empire:
                empireExamPrepare(nano);
                break;
        }
    }
    public static void cityExamPrepare(Entity nano)
    {
        City city = (City)nano;
        Dictionary<Person, double> MarksData = new Dictionary<Person, double>();
        // 无小人模式：城里几乎没有平民实体，从人口里召集几位读书人赴考(识字人口越多、有藏书处的城越多)。
        // 考生只在数据里应考，不现造实体(2026-12-01 朝堂人物纯数据化第 3 期)：智力照同城同种族的人取样，
        // 与城里原有的人一起排名，中了举的才落成实体(CityPopulationSystem.RealizeScholar)，落第的照旧是背景人口
        var scholars = new List<(PopGroup group, double mark)>();
        if (CityPopulationSystem.AbstractPopulationEnabled)
        {
            int examinees = Mathf.Clamp(1 + CityPopulationSystem.LiterateHouseholds(city) / 3 +
                                                    (city.HasBookSlots() ? 1 : 0), 1, 6);
            // 抽组不扣人口：同一组抽到的人数不超过它的背景人口(中举的才从里面落成)
            var drawn = new Dictionary<PopGroup, int>();
            for (int attempt = 0; attempt < examinees * 3 && scholars.Count < examinees; attempt++)
            {
                PopGroup group = CityPopulationSystem.DrawScholarGroup(city);
                if (group == null) break;
                drawn.TryGetValue(group, out int used);
                if (group.Background < used + 1) continue;
                drawn[group] = used + 1;
                scholars.Add((group, ScholarMark(city, group.species)));
            }
        }
        foreach(Person actor in city.People.ToList())
        {
            double mark = 0;
            if (!actor.IsAdult()) continue;
            if (actor.isOfficer()) continue;
            if (actor.IsCityLeader()) continue;
            if (actor.IsRulerPerson()) continue;
            if (actor.HasTrait("jingshi")) continue;
            if (actor.HasTrait("juren")) continue;
            if (actor.HasTrait("gongshi")) continue;
            // 只记中榜，不记每次赴考：屡试不第的考生每次都记一条，存档会膨胀到几百 MB
            mark = actor.startCityExam();
            if (mark > 0)
            {
                MarksData.Add(actor, mark);
            }
        }
        // 城里原有的人与数据考生一起按分排名
        var sorted = MarksData.Select(kv => (actor: kv.Key, group: (PopGroup)null, mark: kv.Value))
            .Concat(scholars.Where(scholar => scholar.mark > 0)
                .Select(scholar => (actor: (Person)null, group: scholar.group, mark: scholar.mark)))
            .OrderByDescending(entry => entry.mark).ToList();
        int takeNum = 3;
        if (city.GetExamPassPersonIDs().Count()< takeNum)
        {
            takeNum -= city.GetExamPassPersonIDs().Count();
        } else
        {
            takeNum = 1;
        }
        int admitted = 0;
        foreach (var entry in sorted)
        {
            if (admitted >= takeNum) break;
            // 纯净地图(2026-12-01 第 7 期)：中举的数据考生不落成，记一位新人入谱(智谋按考分)，科名、官身记在人物视图上
            if (entry.actor == null && PureMapMode.Enabled)
            {
                if (PassDataScholar(city, entry.mark, entry.group)) admitted++;
                continue;
            }
            // 中举的数据考生这才落成实体；落成不了的名额照名次往下补
            Person passed = entry.actor ?? CityPopulationSystem.RealizeScholar(city, entry.group);
            if (passed?.Record == null) continue;
            admitted++;
            passed.AddTrait("juren");
            passed.RecordPersonalHistory(PassedText(passed, "city"));
            OfficeIdentity identity = new OfficeIdentity
            {
                actor_id = passed.Key
            };
            passed.SetIdentity(identity, true);
            identity.TotalPerformance += 100;
        }
    }

    // 纯净地图的中举者：从应考的那组背景人口记一位读书人入谱(不生成实体，见 OfficePeople.Recruit；种族文化与考分一致)，
    // 智谋就是这回的考分；记举人、名望 +5(同实体"举人"特质的动作)、生平、官身(同实体中举那份，政绩 +100)
    private static bool PassDataScholar(City city, double mark, PopGroup group)
    {
        PersonView passed = OfficePeople.Recruit(city, PersonRecruit.Kind.Scholar, (int)Math.Round(mark), group);
        if (!passed.Exists) return false;
        passed.AddTrait("juren");
        passed.AddRenown(5);
        passed.Note(PassedText(city.Realm, "city"));
        OfficeIdentity identity = OfficePeople.EnsureIdentity(passed);
        if (identity != null) identity.TotalPerformance += 100;
        return true;
    }

    private static string PassedText(Realm kingdom, string level)
    {
        return LM.Get(StateModernization.IsModernPower(kingdom) ? $"personal_history_civil_exam_{level}_passed" : $"personal_history_exam_{level}_passed");
    }

    // 没有实体的举人、贡士(纯净地图)：本国(会试)或这些国(殿试)里在世、没有实体、有这个科名的人，考分按人物表的才干
    private static List<(PersonView person, double mark)> DataExaminees(IEnumerable<Realm> kingdoms, string trait, bool empire)
    {
        var result = new List<(PersonView, double)>();
        if (!PureMapMode.Enabled) return result;
        // 已有更高科名的不再应考(实体的科名特质动作会去掉低一级的科名，见 PassHigher)
        string higher = trait == "juren" ? "gongshi" : "jingshi";
        foreach (PersonView person in OfficeCandidateRoster.DataPeople(kingdoms))
        {
            if (!person.Adult || !person.HasTrait(trait) || person.HasTrait(higher) || person.HasTrait("jingshi")) continue;
            double mark = person.Stat("intelligence") + person.Stat("diplomacy") + (empire ? person.Stat("stewardship") : 0);
            result.Add((person, mark));
        }
        return result;
    }

    // 会试中式、殿试及第的人(地图上的照实体写法)：记科名、生平、世家声势、官身政绩
    private static void PassHigher(PersonView person, string trait, string level, bool jinshi, double performance,
        PersonView examiner = default)
    {
        if (person.Body != null) return;
        bool newlyPassed = !person.HasTrait(trait);
        person.AddTrait(trait);
        if (newlyPassed)
        {
            // 同实体科名特质的动作(EmpireCraftActorTraitLibrary.pass_province_exam / pass_empire_exam)：去掉低一级的科名、名望 +5，
            // 进士上世界提示、记国史
            person.RemoveTrait(jinshi ? "gongshi" : "juren");
            person.AddRenown(5);
            if (jinshi) AnnounceJinshi(person);
            person.Note(PassedText(person.Realm, level));
            GentrySystem.OnExamPassed(person, jinshi);
            // 殿试及第拜当朝首辅为座主
            if (examiner.Alive && examiner.Id != person.Id)
                PersonalTieSystem.MakePatron(person, examiner, PersonalTieSystem.CauseExam);
        }
        OfficeIdentity identity = OfficePeople.EnsureIdentity(person);
        if (identity != null) identity.TotalPerformance += performance;
    }

    // 新科进士的世界提示与国史(同 TranslateHelper.LogNewJingShi，按人)：只有行科举那一系的文化、还没近代化的国家才发
    internal static bool HasPalaceExam(Empire empire) => empire?.CoreKingdom != null && !StateModernization.IsModernPower(empire.CoreKingdom) &&
        InstitutionSystem.GetCultureLine(CultureService.GetInstitutionCulture(empire.CoreKingdom)) == "Huaxia";

    private static void AnnounceJinshi(PersonView person)
    {
        Empire empire = person.Realm?.GetEmpire();
        if (!HasPalaceExam(empire)) return;
        var log = new News(NewsKinds.new_jingshi_log, empire.data.name, person.Name)
        {
            Color1 = empire.CoreKingdom.GetColor().ColorText,
            Color2 = empire.CoreKingdom.GetColor().ColorText
        };
        log.Add();
        EmpireCraft.Core.HistoryRecordSystem.RecordHistory(empire, directContent: TranslateHelper.GetEmpireHistoryFormatedText(log), actorId: person.Id);
    }

    // 数据考生的分(乡试按智力，同实体考生 startCityExam)：照同种族在世成年人里随机挑一位的分，上下浮一成五
    // (同一地方人的才智大致这个范围)。先看本城，再看本国；同种族的没有看随便哪个人的；全国都没有人的给保底分，
    // 免得整城无人中举(以前现造的考生总有智力)
    private const double ScholarFloorMark = 1d;

    private static double ScholarMark(City city, string species)
    {
        double basis = SampleMark(city.People, species);
        if (basis <= 0d && city.Realm?.People != null) basis = SampleMark(city.Realm.People, species);
        if (basis <= 0d) basis = ScholarFloorMark;
        return basis * EcRandom.Range(0.85f, 1.15f);
    }

    private static double SampleMark(IEnumerable<Person> units, string species)
    {
        var same = new List<Person>();
        var any = new List<Person>();
        foreach (Person actor in units)
        {
            if (actor?.Record == null || actor.IsGone() || !actor.Alive || !actor.IsAdult()) continue;
            any.Add(actor);
            if (actor.Asset?.Id == species) same.Add(actor);
        }
        List<Person> pool = same.Count > 0 ? same : any;
        return pool.Count == 0 ? 0d : pool[EcRandom.Range(0, pool.Count)].startCityExam();
    }
    public static void provinceExamPrepare(Entity nano)
    {
        Realm province = (Realm)nano;
        Dictionary<Person, double> MarksData = new Dictionary<Person, double>();
        foreach(City city in province.Cities)
        {
            foreach (Person actor in city.People.FindAll(a => a != null && !a.IsGone() && a.HasTrait("juren")))
            {
                // 只记中榜，不记每次赴考：屡试不第的考生每次都记一条，存档会膨胀到几百 MB
                double mark = actor.startProvinceExam();
                MarksData[actor] = mark;
            }
        }
        // 纯净地图：没有实体的举人一起应考(见 DataExaminees)，名额照旧
        List<(PersonView person, double mark)> data = DataExaminees(new[] { province }, "juren", empire: false);
        if (data.Count > 0)
        {
            var merged = MarksData.Select(kv => (actor: kv.Key, person: default(PersonView), mark: kv.Value))
                .Concat(data.Select(item => (actor: (Person)null, person: item.person, mark: item.mark)))
                .OrderByDescending(item => item.mark).ToList();
            if (merged.Count > 0 && merged[0].actor == null)
            {
                PassHigher(merged[0].person, "gongshi", "province", jinshi: false, 200);
                return;
            }
            MarksData = merged.Where(item => item.actor != null).ToDictionary(item => item.actor, item => item.mark);
        }
        var sorted = MarksData.OrderByDescending(kv => kv.Value).ToList();
        int takeNum = 1;
        if (sorted.Count() > takeNum)
        {
            sorted.Take(takeNum).ForEach(item =>
            {
                bool newlyPassed = !item.Key.HasTrait("gongshi");
                item.Key.AddTrait("gongshi");
                if (newlyPassed)
                {
                    item.Key.RecordPersonalHistory(PassedText(item.Key, "province"));
                    GentrySystem.OnExamPassed(item.Key, false);
                }
                OfficeIdentity identity = EnsureExamIdentity(item.Key);
                identity.TotalPerformance += 200;
            });
        }
        else
        {
            sorted.ForEach(item =>
            {
                bool newlyPassed = !item.Key.HasTrait("gongshi");
                item.Key.AddTrait("gongshi");
                if (newlyPassed)
                {
                    item.Key.RecordPersonalHistory(PassedText(item.Key, "province"));
                    GentrySystem.OnExamPassed(item.Key, false);
                }
                OfficeIdentity identity = EnsureExamIdentity(item.Key);
                identity.TotalPerformance += 200;
            });
        }

    }

    public static void empireExamPrepare(Entity nano)
    {
        Empire empire = (Empire)nano;
        Dictionary<Person, double> MarksData = new Dictionary<Person, double>();
        if (empire == null || empire.IsGone()) return;
        // 殿试及第者以当朝首辅为座主(见 PersonalTieSystem)。首辅按人认(纯净地图下多半没有实体)
        PersonView examiner = empire.GetCabinetLeaderPerson();
        foreach (Realm province in empire.kingdoms_hashset.Where(province => province != null && !province.IsGone()))
        {
            foreach (Person actor in province.AllGongshi().Where(actor => actor != null && !actor.IsGone()))
            {
                if (!MarksData.TryGetValue(actor, out double m))
                {
                    // 只记中榜，不记每次赴考：屡试不第的考生每次都记一条，存档会膨胀到几百 MB
                    double mark = actor.startEmpireExam();
                    MarksData.Add(actor, mark);
                }
            }
        }
        // 纯净地图：没有实体的贡士一起殿试(见 DataExaminees)，名额照旧；及第的数据考生按族谱拜座主
        List<(PersonView person, double mark)> data = DataExaminees(
            empire.kingdoms_hashset.Where(province => province != null && !province.IsGone()), "gongshi", empire: true);
        if (data.Count > 0)
        {
            var merged = MarksData.Select(kv => (actor: kv.Key, person: default(PersonView), mark: kv.Value))
                .Concat(data.Select(item => (actor: (Person)null, person: item.person, mark: item.mark)))
                .OrderByDescending(item => item.mark).ToList();
            if (merged.Count > 0 && merged[0].actor == null)
            {
                PassHigher(merged[0].person, "jingshi", "empire", jinshi: true, 300, examiner);
                return;
            }
            MarksData = merged.Where(item => item.actor != null).ToDictionary(item => item.actor, item => item.mark);
        }
        var sorted = MarksData.OrderByDescending(kv => kv.Value).ToList();
        int takeNum = 1;
        if (sorted.Count() > takeNum)
        {
            sorted.Take(takeNum).ForEach(item => {
                bool newlyPassed = !item.Key.HasTrait("jingshi");
                item.Key.AddTrait("jingshi");
                if (newlyPassed)
                {
                    item.Key.RecordPersonalHistory(PassedText(item.Key, "empire"));
                    GentrySystem.OnExamPassed(item.Key, true);
                    if (examiner.Alive && examiner.Id != item.Key.Key)
                        PersonalTieSystem.MakePatron(PersonView.Of(item.Key), examiner, PersonalTieSystem.CauseExam);
                }
                OfficeIdentity identity = EnsureExamIdentity(item.Key);
                identity.TotalPerformance += 300;
            });
        }
        else
        {
            sorted.ForEach(item => {
                bool newlyPassed = !item.Key.HasTrait("jingshi");
                item.Key.AddTrait("jingshi");
                if (newlyPassed)
                {
                    item.Key.RecordPersonalHistory(PassedText(item.Key, "empire"));
                    GentrySystem.OnExamPassed(item.Key, true);
                    if (examiner.Alive && examiner.Id != item.Key.Key)
                        PersonalTieSystem.MakePatron(PersonView.Of(item.Key), examiner, PersonalTieSystem.CauseExam);
                }
                OfficeIdentity identity = EnsureExamIdentity(item.Key);
                identity.TotalPerformance += 300;
            });
        }
    }

    private static OfficeIdentity EnsureExamIdentity(Person actor)
    {
        OfficeIdentity identity = actor.GetIdentity();
        if (identity != null) return identity;
        identity = new OfficeIdentity { actor_id = actor.Key };
        actor.SetIdentity(identity, true);
        return identity;
    }

    public static double startCityExam(this Person actor) 
    {
        double mark = 0;
        //乡试
        ActorAbility ability = new ActorAbility(actor);
        mark = ability.intelligence;
        return mark;
    }

    public static double startProvinceExam(this Person actor) 
    {
        double mark = 0;
        //会试
        ActorAbility ability = new ActorAbility(actor);
        mark = ability.intelligence + ability.diplomacy;
        return mark;
    }

    public static double startEmpireExam(this Person actor) 
    {
        double mark = 0;
        //殿试
        ActorAbility ability = new ActorAbility(actor);
        mark = ability.intelligence + ability.diplomacy + ability.stewardship;
        return mark;
    }
}

public class ActorAbility
{
    public double intelligence;
    public double stewardship;
    public double diplomacy;
    public ActorAbility(Person a)
    {
        diplomacy = a.Stats["diplomacy"];
        stewardship = a.Stats["stewardship"];
        intelligence = a.Stats["intelligence"];
        //double warfare = a.stats["warfare"];
        //double mana = a.stats["mana"];
        //double stamina = a.stats["stamina"];
        //double skill_spell = a.stats["skill_spell"];
        //double skill_combat = a.stats["skill_combat"];
        //double range = a.stats["range"];
        //double damage = a.stats["damage"];
        //double scale = a.stats["scale"];
        //double offspring = a.stats["offspring"];
        //double mass = a.stats["mass"];
        //double throwing_range = a.stats["throwing_range"];
        //double lifespan = a.stats["lifespan"];
        //double mass_2 = a.stats["mass_2"];
        //double armor = a.stats["armor"];
        //double attack_speed = a.stats["attack_speed"];
    }
}
}
