// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Succession/RoyalHouseSystem.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using Mathf = EmpireCraft.Core.EcMath;
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 宗室的生老病死(让王朝有起有落，不再代代父死子继、一帆风顺)：
//   · 寿数(真实年龄法则开着时，不看原版老死法则)：所有人按本人文化的科技时代定天年——石器平均四十六、中世纪五十五、
//     工业六十二、现代七十二、未来八十(标准差十，见 RealisticAgeSystem.MeanDeathAge)；
//     君主再按资质：明君 +3，庸弱 -3，昏聩 -5，暴虐 -4，荒淫 -10；按人定死，不会每年重掷；
//     成为君主、储君时已到或将到天年的(年长的大臣、宿将被立)按那时的年纪
//     另定余寿，即位后至少三年不寿终(见 RealisticAgeSystem.RoyalLifespan)；
//   · 老死每年过生日时检查(原版只在人物空闲时查，纯净地图、无小人模式下几乎查不到，实体活到一两百岁)；
//     真实年龄关着时这两种模式下按原版寿命曲线每年掷一次(见 RealisticAgeSystem.NativeAgeDeathDue)；
//   · 皇嗣夭折：君主、储君的子女与幼主，一岁内每年一成二，一到四岁四分，五到十四岁一分二，工业化、电气、计算机逐级减少；
//     储君、幼帝夭折记入史书；
//   · 生育：君主与储君一年半至多添一个孩子，在世子女至多十四个；约一成二的君主不育(按人定)——所以会有绝嗣，
//     要从兄弟、孙辈、旁支里找人继位(见 EmpireCraftKingdomBehCheckHeir)；
//   · 意外：皇帝每年有千分之六的机会意外身亡(坠马、落水、暴病、遇刺、雷击)，暴君多遇刺、荒淫之君多误服丹药或纵欲暴亡，
//     御驾亲征中流矢、出巡在外另加；身后朝野震动：天命正统下降、各城稳定下降、权臣趁势坐大，
//     新君年幼、生前没有册立储君、无人可继时更重；没有册立储君的还可能诸王争位(见 PrinceStruggleSystem)；
//   · 诸王就藩：君主成年、不是储君、不在朝任职的儿子不住都城，去自己的封地(没有封地就分到本国别的大城)——
//     都城出事不会一次把宗室死光；
//   · 补姓：在宗族里却没有姓的人(偶有起名漏了姓)，每年过生日时补上宗族的姓；
//   · 婚配与添丁(无小人、纯净地图模式)：原版人物的日常(找配偶、怀孕)在这两种模式下几乎不跑——实测一个世界四百多年、
//     三十多位皇帝只记到两次宗室生育，代代无嗣、群臣议立、换姓，一个朝代撑不过一百五十年(虚拟族谱的生育只管已转为
//     虚拟的族人，在位的君主、储君是实体，轮不到)。每年替原版办一次：君主、储君成年(西方封建制留给议婚，到
//     RoyalMarryLateAge 才在国内找)还没配偶的，从本国现有人物里挑一位异性(同种族、成年未婚、非近亲，名望高的优先；
//     不另落成新人)；成年、生母不过 RoyalBirthAgeMax 岁的，每年按 RoyalBirthChance 添一胎，按古代幼儿夭折(ChildhoodDeath)
//     掷过活下来的记入族谱为虚拟子嗣——平均成年子女四五个，
//     不生出实体，继位、分封要用时再落成(见 VirtualGenealogySystem.AddRoyalChild、RealizeHeir)；没有配偶的生母不入谱。
//     不育、一年半一胎、子女上限照旧(见 CanBirth，虚拟子女也算)；
//   · 后宫添丁(用户 2026-10-22"那么多妃子的情况下子嗣应该不可能少")：男君主、储君的妃嫔(族谱里的妾室，后宫官职选进来的，
//     见 OfficeSelector.TryGetHarem)各按自己的年龄、一年半一胎每年按 HaremBirthChance 生育，不受正妻那份间隔限制；
//     有后宫的君主子女上限放宽到 HaremMaxChildren；
//   · 不落成(2026-12-01)：没有实体的储君按族谱婚配添丁(见 TendVirtual)，没有实体的妃嫔按族谱生育(见 TendHarem)，
//     储君身故记入史书同实体储君(见 OnHeirDied)。
public static class RoyalHouseSystem
{
    private const float BirthIntervalYears = 1.5f;
    // 不育按人定：以前一成二，君主不育则后宫也无出，每八位君主就有一位注定绝嗣(群友 2026-11-22 "目前有君主绝嗣的问题")
    private const int MaxChildren = 14, InfertilePercent = 4;
    private const float MishapBase = 0.006f, MishapCampaign = 0.03f, MishapTour = 0.01f, MishapVice = 0.015f;
    private const int DeathsPerFrame = 30;

    private enum Fate { Age, Infant }

    private static readonly List<(Person actor, Fate fate)> Pending = new();
    private static double _lastMonth = -1d;
    private static int _months;
    private static object _world;

    public static bool IsRoyal(Person actor) =>
        actor?.Record != null && !actor.IsGone() && (actor.IsRulerPerson() || actor.Realm != null && actor.Realm.GetHeir() == actor);

    private static bool Has(Person actor, string tech) => Has(actor?.Realm, tech);

    private static bool Has(Realm kingdom, string tech)
    {
        string culture = kingdom == null ? null : TechnologySystem.GetCultureOf(kingdom);
        return !string.IsNullOrEmpty(culture) && TechnologySystem.IsActiveFor(culture) && TechnologySystem.HasTech(culture, tech);
    }

    // 君主、储君的天年：与常人同按科技时代与按人散列(见 RealisticAgeSystem.NaturalDeathAge)，君主再按资质加减
    // (成为君主、储君时已近天年的另定，见 RealisticAgeSystem.RoyalLifespan)
    public static int RoyalDeathAge(Person actor) =>
        RealisticAgeSystem.NaturalDeathAge(RealisticAgeSystem.Seed(actor), RoyalMeanDeathAge(actor));

    public static float RoyalMeanDeathAge(Person actor)
    {
        float mean = RealisticAgeSystem.MeanDeathAge(actor);
        if (actor.IsRulerPerson())
            mean += RulerQualitySystem.Of(actor) switch
            {
                RulerQualitySystem.Grade.Wise => 3f,
                RulerQualitySystem.Grade.Weak => -3f,
                RulerQualitySystem.Grade.Fatuous => -5f,
                RulerQualitySystem.Grade.Tyrant => -4f,
                RulerQualitySystem.Grade.Dissolute => -10f,
                _ => 0f
            };
        return mean;
    }

    #region 每年过生日(ActorPatch.UpdateAge)

    public static void OnBirthday(Person actor)
    {
        if (actor?.Record == null || actor.IsGone() || !actor.Alive || !actor.IsSapient()) return;
        RepairSurname(actor);
        // 真实年龄开着时按科技时代的天年(不看原版老死法则，见 RealisticAgeSystem.AgeDeathDue)；
        // 关着时按原版寿命曲线每年掷一次(只在纯净地图、无小人模式，见 RealisticAgeSystem.NativeAgeDeathDue)
        if (RealisticAgeSystem.Enabled ? RealisticAgeSystem.AgeDeathDue(actor) : RealisticAgeSystem.NativeAgeDeathDue(actor))
        {
            Pending.Add((actor, Fate.Age));
            return;
        }
        float infant = InfantMortality(actor);
        if (infant > 0f && EcRandom.value < infant) Pending.Add((actor, Fate.Infant));
    }

    private static float InfantMortality(Person actor)
    {
        int age = actor.Age();
        if (age >= 15) return 0f;
        // 已经即位、立了储的不再掷(同一份反馈"君主超低龄化")：虚拟皇嗣出生时已按幼儿夭折掷过一次(见 ChildDeathChance)，
        // 落成即位后每年再掷，幼主接连早夭、一朝连换几个娃娃皇帝，换到宗室无人
        if (IsRoyal(actor)) return 0f;
        // 父母按族谱认(落成的皇嗣与转成虚拟族人的父母，原版亲子关系接不上)
        PersonalClanIdentity self = actor.GetPersonalIdentity();
        bool royal = IsRoyal(actor) || (actor.GetParents()?.Any(IsRoyal) ?? false) ||
                     self != null && new[] { self.father, self.mother }.Any(id => id > 0 &&
                         SpecificClanManager.getPerson(id) is PersonalClanIdentity parent && KinRoster.OnMap(parent) && IsRoyal(parent._actor));
        if (!royal) return 0f;
        float chance = age < 1 ? 0.12f : age < 5 ? 0.04f : 0.012f;
        if (Has(actor, "industrialization")) chance *= 0.6f;
        if (Has(actor, "electricity")) chance *= 0.6f;
        if (Has(actor, "computing")) chance *= 0.5f;
        return chance;
    }

    private static void RepairSurname(Person actor)
    {
        // 华夏宗族的本宗族人姓本族的姓(见 SurnameInheritanceSystem.EnforceClanSurname)
        if (SurnameInheritanceSystem.EnforceClanSurname(actor.GetPersonalIdentity())) return;
        string clan = actor.GetPersonalIdentity()?._specificClan?.name;
        if (string.IsNullOrWhiteSpace(clan)) return;
        Name name = actor.GetModName();
        if (name == null || name.hasFamilyName(actor) || !name.hasFirstName(actor)) return;
        actor.SetFamilyName(clan);
        name.SetName(actor);
    }

    #endregion

    #region 生育

    #region 婚配与添丁(无小人、纯净地图模式)

    private const int RoyalMarryAge = 16, RoyalMarryLateAge = 22, RoyalMarryMaxAge = 55, ConsortMaxAge = 40, RoyalBirthAgeMax = 45,
        RoyalFatherAgeMax = 60;
    // 每年添丁的机会；虚拟子嗣只有老死一种死法，出生时就按古代幼儿夭折掷一次(约三分之一活不到成年，
    // 工业化、电气、计算机逐级降低，同 InfantMortality)：一位君主平均成年子女四五个
    private const float RoyalBirthChance = 0.25f, ChildhoodDeath = 0.34f;
    // 后宫每位妃嫔每年添丁的机会；有后宫的君主在世子女上限
    private const float HaremBirthChance = 0.2f;
    private const int HaremMaxChildren = 40, HeirlessAge = 30;

    private static void RoyalFamily(Realm kingdom)
    {
        if (kingdom?.Record == null || kingdom.IsGone() || !kingdom.HasRulerPerson() ||
            !EmpireCraft.Core.RegimeManager.IsMonarchy(kingdom.GetRegime()?.type)) return;
        // 君主没有实体的(君主改纯数据，见 KingdomRulers)：同没有实体的储君，按族谱婚配添丁
        Person king = kingdom.RulerBody();
        if (king != null) Tend(kingdom, king);
        else if (kingdom.RulerPerson() is { Virtual: true, Identity: not null } bodiless) TendVirtual(kingdom, bodiless.Identity);
        Person heir = kingdom.HasHeir() ? kingdom.GetHeir() : null;
        if (heir != null && heir != king) Tend(kingdom, heir);
        // 没有实体的储君(立储不落成)：按族谱婚配添丁，不落成(见 TendVirtual)
        else if (heir == null)
        {
            PersonView heirPerson = kingdom.GetHeirPerson();
            if (heirPerson.Virtual && heirPerson.Identity != null) TendVirtual(kingdom, heirPerson.Identity);
            // 名望年入同地图上的储君(见 RenownSystem.YearlyVirtualHeir)
            RenownSystem.YearlyVirtualHeir(kingdom);
        }
    }

    // 君主、储君族谱上在世的正室没有实体(没有实体的储君按族谱娶的，即位落成以后；见 TendVirtual、GentrySystem.WedVirtual)：
    // 要她入宫(婚配添丁、立为皇后)时才落成，落成时与君主接上原版的夫妻关系(见 VirtualGenealogySystem.Realize)；
    // 落成不了、复核不过的并回人口，返回空
    public static Person PresentSpouse(Person royal)
    {
        if (royal?.Record == null || royal.IsGone() || !royal.Alive) return null;
        PersonalClanIdentity self = royal.GetPersonalIdentity();
        PersonalClanIdentity spouse = self != null && self.hasLover() ? SpecificClanManager.getPerson(self.lover.identity) : null;
        // 按族谱对方的正室(正夫)确是这位君主才落成：旧档配偶链接一头记着、一头没有的，落成后复核不过又并回，年年空转
        if (!KinRoster.Virtual(spouse) || spouse.lover.identity != self.id) return null;
        Person actor = KinRoster.RealizeFirst(new[] { spouse }, candidate => candidate.Alive &&
                                                                           (candidate.Spouse == null || candidate.Spouse == royal), 1);
        if (actor == null) return null;
        if (royal.Spouse != actor) royal.becomeLoversWith(actor);
        // 入宫：住到君主身边
        if (royal.Realm != null && actor.Realm != royal.Realm) actor.SetRealm(royal.Realm);
        if (royal.City != null && actor.City != royal.City) actor.JoinCity(royal.City);
        return actor;
    }

    // 没有实体的储君(2026-12-01 立储不落成，即位才落成)：以前婚配添丁只管地图上的人，虚拟储君即位前不婚不育，
    // 嫡长孙承重几乎出不来。照 Tend 的规矩按族谱办、都不落成——成年还没配偶的从京城大族的虚拟族人里挑一位
    // (一个合适的都没有就在京城一家大族里新记一位适龄的入谱)按族谱成婚；添丁记入族谱为虚拟子嗣，配偶的年纪看族谱。
    // 不育、一年半一胎(记在族谱上，即位落成时接过去)、子女上限、出生夭折都照旧
    private static void TendVirtual(Realm kingdom, PersonalClanIdentity royal)
    {
        if (!KinRoster.Virtual(royal) || royal._specificClan == null || EmpireWorld.Current == null) return;
        int age = royal.age;
        PersonalClanIdentity lover = royal.hasLover() ? SpecificClanManager.getPerson(royal.lover.identity) : null;
        if (lover != null && !lover.is_alive) lover = null;
        int from = RoyalMarriageSystem.Applies(kingdom) ? RoyalMarryLateAge : RoyalMarryAge;
        if (lover == null && age >= from && age <= RoyalMarryMaxAge)
        {
            PersonalClanIdentity spouse = FindVirtualConsort(kingdom, royal);
            if (spouse != null && VirtualGenealogySystem.Wed(royal, spouse)) lover = spouse;
        }
        if (age < RoyalMarryAge || lover != null && lover.age < RoyalMarryAge) return;
        bool queen = royal.sex == Sex.Female;
        if (queen ? age > RoyalBirthAgeMax : lover != null ? lover.age > RoyalBirthAgeMax : age > RoyalFatherAgeMax) return;
        float chance = age >= HeirlessAge && LivingChildren(royal) == 0 ? RoyalBirthChance * 2f : RoyalBirthChance;
        if (!CanBirth(royal) || EcRandom.value >= chance) return;
        // 这一胎算数(一年半内不再添丁)；夭折的不入谱
        royal.virtual_last_birth = GameClock.Now;
        if (EcRandom.value < ChildDeathChance(kingdom)) return;
        VirtualGenealogySystem.AddRoyalChild(royal, lover, KinRoster.CityOf(royal) ?? kingdom.Capital);
    }

    // 给没有实体的储君说亲(同 FindConsort 的后一半，不落成)：京城大族里成年未婚、同种族、不是近亲的虚拟族人，声望高的在前；
    // 一个都没有就在京城不是皇族世系的头一家大族里新记一位适龄的入谱
    private static PersonalClanIdentity FindVirtualConsort(Realm kingdom, PersonalClanIdentity royal)
    {
        City capital = kingdom.Capital;
        if (capital?.Record == null || capital.IsGone()) return null;
        List<SpecificClan> magnates = VirtualGenealogySystem.MagnatesOf(capital);
        PersonalClanIdentity best = magnates.SelectMany(clan => clan.LivingPeople)
            .Where(person => KinRoster.Virtual(person) && person.sex != royal.sex && !person.is_concubine &&
                             person.age >= RoyalMarryAge && person.age <= ConsortMaxAge && person.IsFreeToMarry(-2L) &&
                             person.species == royal.species && !KinshipRules.AreCloseKin(royal, person))
            .OrderByDescending(VirtualGenealogySystem.VirtualRenown).ThenBy(person => person.id).FirstOrDefault();
        if (best != null) return best;
        SpecificClan host = magnates.FirstOrDefault(clan => !SpecificClanManager.SameLineage(clan, royal._specificClan));
        if (host == null) return null;
        int oldest = Math.Max(RoyalMarryAge, Math.Min(ConsortMaxAge, royal.age));
        return VirtualGenealogySystem.RecordSpouse(host, capital, royal.sex == Sex.Male ? Sex.Female : Sex.Male,
            EcRandom.Range(RoyalMarryAge, oldest + 1), royal.species);
    }

    private static void Tend(Realm kingdom, Person royal)
    {
        if (royal?.Record == null || royal.IsGone() || !royal.Alive || !royal.IsSapient()) return;
        int age = royal.Age();
        Person lover = royal.Spouse;
        if (lover?.Record == null || lover.IsGone() || !lover.Alive) lover = null;
        // 族谱上在世的正室还没有实体(没有实体的储君按族谱娶的，即位落成后)：这就入宫，落成接上夫妻，不另娶
        if (lover == null) lover = PresentSpouse(royal);
        // 婚配：成年还没配偶的，从本国现有人物里挑一位(不另落成新人)
        int from = RoyalMarriageSystem.Applies(kingdom) ? RoyalMarryLateAge : RoyalMarryAge;
        if (lover == null && age >= from && age <= RoyalMarryMaxAge)
        {
            lover = FindConsort(kingdom, royal);
            if (lover != null) royal.becomeLoversWith(lover);
        }
        // 添丁：记入族谱为虚拟子嗣。生母的年龄：君主是女子看她自己，否则看配偶；没有配偶的按宫人所出，
        // 父亲不过 RoyalFatherAgeMax 岁
        // 后宫各妃嫔自己算，不受正妻年纪、正妻那份间隔的限制
        if (royal.Sex != Sex.Female && age >= RoyalMarryAge) TendHarem(royal, age, lover);
        if (age < RoyalMarryAge || lover != null && lover.Age() < RoyalMarryAge) return;
        bool queen = royal.Sex == Sex.Female;
        if (queen ? age > RoyalBirthAgeMax : lover != null ? lover.Age() > RoyalBirthAgeMax : age > RoyalFatherAgeMax) return;
        // 无子求嗣：三十岁以上还没有在世的子女，添丁的机会加倍
        float chance = age >= HeirlessAge && LivingChildren(royal) == 0 ? RoyalBirthChance * 2f : RoyalBirthChance;
        if (!CanBirth(royal) || lover != null && !CanBirth(lover) || EcRandom.value >= chance) return;
        // 这一胎算数(一年半内不再添丁)；夭折的不入谱
        NoteBirth(royal, lover);
        if (EcRandom.value < ChildDeathChance(royal)) return;
        VirtualGenealogySystem.AddRoyalChild(royal, lover);
    }

    // 古代幼儿夭折(出生时掷一次)，工业化、电气、计算机逐级降低
    private static float ChildDeathChance(Person royal) => ChildDeathChance(royal?.Realm);

    private static float ChildDeathChance(Realm kingdom)
    {
        float death = ChildhoodDeath;
        if (Has(kingdom, "industrialization")) death *= 0.6f;
        if (Has(kingdom, "electricity")) death *= 0.6f;
        if (Has(kingdom, "computing")) death *= 0.5f;
        return death;
    }

    // 后宫添丁：每位妃嫔(活着、女子、16~45 岁、能生育)按自己的一年半一胎、每年 HaremBirthChance；正妻另算(见上)
    private static void TendHarem(Person royal, int age, Person wife)
    {
        // 世界法则关了后宫：妃嫔(含没有实体的)都不再添丁(2026-12-08 用户：世界法则不生效)
        if (!OfficeSelector.HaremAllowed) return;
        if (age > RoyalFatherAgeMax || Infertile(royal)) return;
        PersonalClanIdentity person = royal.GetPersonalIdentity();
        if (person?.concubines == null || person.concubines.Count == 0) return;
        int living = LivingChildren(royal);
        double now = GameClock.Now;
        foreach ((long _, long id) in person.concubines.ToList())
        {
            if (living >= HaremMaxChildren) return;
            PersonalClanIdentity consortPerson = SpecificClanManager.getPerson(id);
            // 妃嫔转成了虚拟族人：在本国的按族谱生育(规矩同下)，不落成(以前为添丁落成一次，之后一直留在地图上)
            if (!KinRoster.OnMap(consortPerson))
            {
                if (KinRoster.Virtual(consortPerson) && KinRoster.KingdomOf(consortPerson) == royal.Realm &&
                    VirtualConsortConceives(royal.Realm, consortPerson, now) &&
                    VirtualGenealogySystem.AddRoyalChild(royal, consortPerson)) living++;
                continue;
            }
            Person consort = consortPerson._actor;
            if (consort?.Record == null || consort.IsGone() || !consort.Alive || consort == wife ||
                consort.Sex != Sex.Female || Infertile(consort)) continue;
            int consortAge = consort.Age();
            if (consortAge < RoyalMarryAge || consortAge > RoyalBirthAgeMax) continue;
            double last = consort.GetOrCreate().last_royal_birth;
            if (last >= 0d && now >= last && GameClock.YearsSince(last) < BirthIntervalYears) continue;
            if (EcRandom.value >= HaremBirthChance) continue;
            consort.GetOrCreate().last_royal_birth = now;
            if (EcRandom.value < ChildDeathChance(royal)) continue;
            if (VirtualGenealogySystem.AddRoyalChild(royal, consort)) living++;
        }
    }

    // 没有实体的妃嫔这一年怀没怀上(按族谱：女子、16~45 岁、能生育、一年半一胎、每年 HaremBirthChance，同 TendHarem)：
    // 怀上了记下时间(记在族谱上)，出生夭折的不算
    private static bool VirtualConsortConceives(Realm kingdom, PersonalClanIdentity consort, double now)
    {
        if (consort.sex != Sex.Female || Infertile(consort)) return false;
        int consortAge = consort.age;
        if (consortAge < RoyalMarryAge || consortAge > RoyalBirthAgeMax) return false;
        double last = consort.virtual_last_birth;
        if (last >= 0d && now >= last && GameClock.YearsSince(last) < BirthIntervalYears) return false;
        if (EcRandom.value >= HaremBirthChance) return false;
        consort.virtual_last_birth = now;
        return EcRandom.value >= ChildDeathChance(kingdom);
    }

    // 约一成二的人不育(按人定，不会每年重掷)
    private static bool Infertile(Person actor) =>
        ((ulong)actor.Key * 0xD6E8FEB86659FD93UL >> 40) % 100UL < InfertilePercent;

    // 没有实体的人按族谱身份定
    private static bool Infertile(PersonalClanIdentity person) =>
        ((ulong)person.id * 0xD6E8FEB86659FD93UL >> 40) % 100UL < InfertilePercent;

    // 在世子女(实体与虚拟子嗣取多的那个)
    private static int LivingChildren(Person parent)
    {
        int living = parent.GetChildren(false)?.Count(child => child?.Record != null && !child.IsGone() && child.Alive) ?? 0;
        PersonalClanIdentity person = parent.GetPersonalIdentity();
        if (person?.children != null)
            living = Math.Max(living, LivingChildren(person));
        return living;
    }

    private static int LivingChildren(PersonalClanIdentity person) =>
        person.children?.Count(id => SpecificClanManager.getPerson(id)?.is_alive == true) ?? 0;

    // 没有实体的储君还能不能添孩子(按族谱，同 CanBirth)
    private static bool CanBirth(PersonalClanIdentity parent)
    {
        if (Infertile(parent)) return false;
        double last = parent.virtual_last_birth;
        if (last >= 0d && GameClock.Now >= last && GameClock.YearsSince(last) < BirthIntervalYears) return false;
        // 关了后宫法则按常数上限(2026-12-08 用户：世界法则不生效)
        bool harem = OfficeSelector.HaremAllowed && parent.concubines?.Count > 0;
        return LivingChildren(parent) < (harem ? HaremMaxChildren : MaxChildren);
    }

    // 本国在世的人物里挑配偶：异性、同种族、成年未婚、非近亲，名望高的优先
    private static Person FindConsort(Realm kingdom, Person royal)
    {
        Person best = null;
        if (kingdom.People == null) return null;
        foreach (Person candidate in kingdom.People)
        {
            if (candidate?.Record == null || candidate == royal || candidate.IsGone() || !candidate.Alive ||
                candidate.IsRulerPerson() || candidate.Spouse != null && !candidate.Spouse.IsGone() && candidate.Spouse.Alive ||
                candidate.Sex == royal.Sex || candidate.Asset != royal.Asset ||
                candidate.Age() < RoyalMarryAge || candidate.Age() > ConsortMaxAge || Kin(royal, candidate)) continue;
            // 族谱上已婚的(配偶没有实体，原版 lover 是空的)、做了妃嫔的不选：纯净地图下地图上多是为办事落成的人，配偶多半并回在人口里
            PersonalClanIdentity married = candidate.GetPersonalIdentity();
            if (married != null && (married.hasLover() || married.is_concubine)) continue;
            if (best == null || candidate.Renown > best.Renown) best = candidate;
        }
        if (best != null) return best;
        // 纯净地图下本国地图上没几个人：京城大族里成年未婚、不是近亲的虚拟族人，声望(并回人口时记下的)高的落成一位
        // (这就成婚入宫：落成后照实体复核，不合格的当场并回人口)
        PersonalClanIdentity self = royal.GetPersonalIdentity();
        IEnumerable<PersonalClanIdentity> pool = VirtualGenealogySystem.MagnatesOf(kingdom.Capital)
            .SelectMany(clan => clan.LivingPeople)
            .Where(person => KinRoster.Virtual(person) && person.sex != royal.Sex && !person.is_concubine &&
                             person.age >= RoyalMarryAge && person.age <= ConsortMaxAge && person.IsFreeToMarry(-2L) &&
                             person.species == royal.Asset?.Id && !KinshipRules.AreCloseKin(self, person))
            .OrderByDescending(VirtualGenealogySystem.VirtualRenown).ThenBy(person => person.id);
        return KinRoster.RealizeFirst(pool, candidate => candidate.Alive && candidate.Spouse == null && !Kin(royal, candidate), 1);
    }

    private static bool Kin(Person a, Person b)
    {
        // 族谱上的近亲(父母转成了虚拟族人时原版 getParents 找不到)
        if (KinshipRules.AreCloseKin(a, b)) return true;
        List<Person> parentsA = a.GetParents()?.Where(parent => parent != null).ToList() ?? new List<Person>();
        List<Person> parentsB = b.GetParents()?.Where(parent => parent != null).ToList() ?? new List<Person>();
        return parentsA.Contains(b) || parentsB.Contains(a) || parentsA.Any(parentsB.Contains);
    }

    #endregion

    // 君主、储君还能不能添孩子：不育的不能，一年半内添过的不能，在世子女满了不能
    public static bool CanBirth(Person parent)
    {
        if (!IsRoyal(parent)) return true;
        if (Infertile(parent)) return false;
        double last = parent.GetOrCreate().last_royal_birth;
        if (last >= 0d && GameClock.Now >= last && GameClock.YearsSince(last) < BirthIntervalYears) return false;
        // 虚拟子嗣也算(见 VirtualGenealogySystem.AddRoyalChild)；有后宫的上限放宽
        // 关了后宫法则按常数上限(2026-12-08 用户：世界法则不生效)
        bool harem = OfficeSelector.HaremAllowed && parent.GetPersonalIdentity()?.concubines?.Count > 0;
        return LivingChildren(parent) < (harem ? HaremMaxChildren : MaxChildren);
    }

    // 添了孩子(BabyHelperPatch.MakeBaby)：记下君主、储君添孩子的时间
    public static void NoteBirth(Person parent1, Person parent2)
    {
        double now = GameClock.Now;
        if (IsRoyal(parent1)) parent1.GetOrCreate().last_royal_birth = now;
        if (IsRoyal(parent2)) parent2.GetOrCreate().last_royal_birth = now;
    }

    #endregion

    #region 每帧调度

#if EC_PENDING
    public static void Tick()
    {
        if (EmpireWorld.Current == null) return;
        if (!ReferenceEquals(_world, EmpireWorld.Current))
        {
            _world = EmpireWorld.Current;
            Pending.Clear();
            _lastMonth = -1d;
            _months = 0;
        }
        Flush();
        double now = GameClock.Now;
        if (_lastMonth >= 0d && now >= _lastMonth && GameClock.MonthsSince(_lastMonth) < 1) return;
        bool first = _lastMonth < 0d;
        _lastMonth = now;
        if (first) return;
        try
        {
            PrinceStruggleSystem.Monthly();
            SuccessionCouncilSystem.Monthly();
            EmpirePartitionSystem.Monthly();
            CityStateService.EnforceOneCity();
            TribalFissionService.EnforceOneCity();
            TribalAssemblySystem.Monthly();
            RoyalMarriageSystem.Monthly();
            // 西方：反霸同盟援战、恶名衰减、共主日久(见 WesternRealm)
            WesternRealm.Monthly();
            WarlordEraSystem.FounderCapitulation();
            if (++_months % 12 != 0) return;
            if (ModClass.EMPIRE_MANAGER != null)
                foreach (Empire empire in ModClass.EMPIRE_MANAGER.ToList())
                {
                    if (empire?.data == null || RepublicSystem.IsRepublic(empire)) continue;
                    Mishap(empire);
                    PrinceStruggleSystem.Yearly(empire);
                    // 宠臣专权(见 FavouriteSystem)
                    FavouriteSystem.Yearly(empire);
                    EmpirePartitionSystem.Yearly(empire);
                    PrinceLineage.GrantPrinces(empire);
                }
            foreach (Realm kingdom in EmpireWorld.Current.LiveRealms.ToList()) Enfeoff(kingdom);
            // 食邑之爵：承袭、除爵、借故夺爵(见 CityPeerageSystem)
            CityPeerageSystem.Yearly();
            // 质子：即位、身故、宗属关系没了(见 HostageSystem)
            HostageSystem.Yearly();
            // 个人恩怨：构陷、复仇、投敌(见 PersonalTieSystem)；志向(见 AmbitionSystem)
            PersonalTieSystem.Yearly();
            AmbitionSystem.Yearly();
            if (CityPopulationSystem.AbstractPopulationEnabled || PureMapMode.Enabled)
                foreach (Realm kingdom in EmpireWorld.Current.LiveRealms.ToList()) RoyalFamily(kingdom);
        }
        catch (Exception exception)
        {
            LogService.LogWarning($"[EmpireCraft][宗室] 结算失败: {exception.Message}");
        }
    }
#endif

    // 过生日时排下的生死，分帧执行(不在原版逐人更新年龄的循环里杀人)
#if EC_PENDING
    private static void Flush()
    {
        int done = 0;
        while (Pending.Count > 0 && done < DeathsPerFrame)
        {
            (Person actor, Fate fate) = Pending[Pending.Count - 1];
            Pending.RemoveAt(Pending.Count - 1);
            if (actor?.Record == null || actor.IsGone() || !actor.Alive) continue;
            done++;
            Empire empire = actor.Realm?.GetEmpire();
            bool emperor = empire?.data != null && KingdomRulers.IsRulerOf(PersonView.Of(actor), empire.CoreKingdom);
            Realm core = emperor ? empire.CoreKingdom : null;
            PersonView heir = core != null ? core.GetHeirPerson() : default;
            bool designated = core != null && core.HasDesignatedHeir();
            if (fate == Fate.Age)
            {
                if (IsRoyal(actor)) RealisticAgeSystem.LogRoyalDeath(actor, "年度检查");
                actor.getHitFullHealth(DeathCause.Age);
                // 寿终而没有册立储君：诸子也可能相争
                if (emperor && !designated && !actor.Alive) PrinceStruggleSystem.QueueContest(empire, 0.6f);
                continue;
            }
            // 夭折：幼帝记入史书，朝局动荡；储君夭折由身故入口记(见 OnHeirDied)
            Empire realm = actor.Realm?.GetEmpire();
            if (emperor && realm?.data != null)
            {
                string text = string.Format(LM.Get("royal_child_emperor_died"), actor.FullName());
                realm.RecordHistory(directContent: text, actorId: actor.Key);
                TranslateHelper.LogEventMessage(text, realm.CoreKingdom);
            }
            BiographySystem.Kill(actor, LM.Get("death_cause_child"));
            if (emperor) Turmoil(empire, heir, designated);
        }
    }
#endif

    // 储君身故(人物身故统一入口 PersonDeath 调，地图上有没有实体都一样；立储不落成以后储君多是虚拟族人)：只记帝国储君
    // (帝国核心国的储君)——记入帝国史书，十五岁以下记"储君某夭折"上屏幕，成年的记"储君某薨"只进史书与日志、不上屏。
    // 封国、独立王国的储君不记(文案没有国名，各国一记就刷屏)。储位由身故入口作废、继承检查另立。
    // 按族谱身份认储君；没有族谱身份的(官员入继)按单位编号
    public static void OnHeirDied(long identityId, long actorId, string name, int age)
    {
        if (identityId <= 0 && actorId <= 0 || ModClass.EMPIRE_MANAGER == null) return;
        foreach (Empire realm in ModClass.EMPIRE_MANAGER)
        {
            Realm core = realm?.data == null || realm.IsArchived() ? null : realm.CoreKingdom;
            if (core?.Record == null || core.IsGone()) continue;
            var data = core.GetOrCreate();
            bool heir = data.heir_identity > 0 ? data.heir_identity == identityId : actorId > 0 && data.HeirID == actorId;
            if (!heir) continue;
            bool infant = age < 15;
            string text = string.Format(LM.Get(infant ? "royal_heir_died" : "royal_heir_died_adult"), name);
            realm.RecordHistory(directContent: text, actorId: actorId);
            if (infant) TranslateHelper.LogEventMessage(text, core);
            else TranslateHelper.LogEventOnly(text, core);
            return;
        }
    }

    #endregion

    #region 意外与动荡

    private static void Mishap(Empire empire)
    {
        // 皇帝按人认：资质、名字读人物视图；真出了意外，有实体的照旧，没有实体的按族谱身故(见 VirtualGenealogySystem.Kill)
        PersonView emperor = empire.EmperorPerson;
        if (!emperor.Alive) return;
        RulerQualitySystem.Grade grade = RulerQualitySystem.Of(emperor);
        string tour = empire.data.tour_kind;
        float chance = MishapBase;
        if (grade is RulerQualitySystem.Grade.Tyrant or RulerQualitySystem.Grade.Dissolute) chance += MishapVice;
        if (tour == EmperorTourSystem.Campaign) chance += MishapCampaign;
        else if (!string.IsNullOrEmpty(tour)) chance += MishapTour;
        if (EcRandom.value >= chance) return;
        var causes = new List<(string key, float weight)> { ("fall", 1f), ("drown", 0.6f), ("illness", 1.2f), ("assassin", 0.5f), ("lightning", 0.15f) };
        if (grade == RulerQualitySystem.Grade.Tyrant) causes.Add(("assassin", 3f));
        if (grade == RulerQualitySystem.Grade.Dissolute) causes.AddRange(new[] { ("elixir", 2f), ("excess", 2f) });
        if (tour == EmperorTourSystem.Campaign) causes.Add(("arrow", 4f));
        float roll = EcRandom.value * causes.Sum(cause => cause.weight);
        string key = causes[causes.Count - 1].key;
        foreach ((string cause, float weight) in causes)
        {
            if (roll < weight) { key = cause; break; }
            roll -= weight;
        }
        Realm core = empire.CoreKingdom;
        PersonView heir = core.GetHeirPerson();
        bool designated = core.HasDesignatedHeir();
        string text = string.Format(LM.Get("emperor_mishap_" + key), emperor.Name);
        empire.RecordHistory(directContent: text, actorId: emperor.Id);
        TranslateHelper.LogEventMessage(text, core);
        if (emperor.Body != null) BiographySystem.Kill(emperor.Body, LM.Get("death_cause_mishap_" + key));
        else if (KinRoster.Virtual(emperor.Identity)) VirtualGenealogySystem.Kill(emperor.Identity, LM.Get("death_cause_mishap_" + key), false, default);
        Turmoil(empire, heir, designated);
    }

    // 骤然驾崩后的动荡：新君年幼、没有册立储君、无人可继时更重。储君按人认(没有实体的虚拟储君也算有储君，岁数看族谱)
    public static void Turmoil(Empire empire, PersonView heir, bool designated)
    {
        if (empire?.data == null) return;
        float severity = 1f;
        var notes = new List<string>();
        if (!heir.Alive)
        {
            severity *= 1.3f;
            notes.Add("emperor_turmoil_no_heir");
        }
        else if (!heir.Adult)
        {
            severity *= 1.5f;
            notes.Add("emperor_turmoil_child");
        }
        if (!designated)
        {
            severity *= 1.4f;
            notes.Add("emperor_turmoil_undesignated");
        }
        empire.AddMandate(-Mathf.RoundToInt(4f * severity));
        Realm core = empire.CoreKingdom;
        foreach (City city in core?.Cities?.ToList() ?? new List<City>())
        {
            CityStabilityData state = city?.Record == null ? null : CityStabilitySystem.State(city);
            if (state != null) state.stability = Mathf.Max(0f, state.stability - 8f * severity);
        }
        empire.data.powerful_minister_progress += Mathf.RoundToInt(3f * severity);
        string text = LM.Get("emperor_turmoil_history") + string.Concat(notes.Select(LM.Get));
        empire.RecordHistory(directContent: text);
        if (!designated) PrinceStruggleSystem.QueueContest(empire, severity);
    }

    #endregion

    #region 诸王就藩

    // 成年：同虚拟族人的口径(族谱十六岁，见 KinRoster.AdultAge)；原版 isAdult 按亚种的成年年龄，与族谱对不上
    private static bool Grown(Person actor) => actor.IsAdult() || actor.Age() >= KinRoster.AdultAge;

    private static void Enfeoff(Realm kingdom)
    {
        // 君主按人认(君主改纯数据后多半没有实体，见 KingdomRulers)：地图上的皇子要君主有实体才数得出(原版亲子关系挂在实体上)，
        // 族谱里的皇子照君主的族谱身份数，君主没有实体也照常就藩
        PersonView ruler = kingdom.RulerPerson();
        Person king = ruler.Body;
        City capital = kingdom?.Capital;
        if (!ruler.Exists || capital?.Record == null || kingdom.Cities == null || kingdom.Cities.Count < 2) return;
        Person heir = kingdom.HasHeir() ? kingdom.GetHeir() : null;
        var princes = king?.Record == null ? new List<Person>() : (king.GetChildren(false) ?? Enumerable.Empty<Person>())
            .Where(son => son?.Record != null && !son.IsGone() && son.Alive && Grown(son) && son != heir &&
                          !son.IsRulerPerson() && !son.IsOnOffice() && son.Realm == kingdom && son.City == capital).ToList();
        foreach (Person prince in princes)
        {
            City fief = Fief(prince, kingdom) ?? kingdom.Cities
                .Where(city => city?.Record != null && !city.IsGone() && city != capital && city.SeatCell() != null)
                .OrderBy(city => city.People?.Count(unit => unit != null && unit.Alive && unit.GetParents().Contains(king)) ?? 0)
                .ThenByDescending(CityPopulationSystem.GetBackgroundTotal).FirstOrDefault();
            if (fief == null) continue;
            prince.JoinCity(fief);
            if (PureMapMode.Enabled) prince.SetCurrentTilePosition(fief.SeatCell());
            else prince.GoTo(fief.SeatCell());
        }
        // 虚拟族人里的成年皇子(纯净地图下多是这样，以前一直记在京城)：族谱上改记到封地，不落成。
        // 封地同上：有爵位封地的(族谱上看不出，留给落成后再走上面那步)以外，挑皇子最少、人口最多的城
        // 储君按人认(立储不落成，没有实体的也是储君)，不就藩
        long heirIdentity = kingdom.GetHeirPerson().Identity?.id ?? -1L;
        List<PersonalClanIdentity> royalChildren = RulerPersonText.Children(ruler);
        List<PersonalClanIdentity> virtualPrinces = royalChildren
            .Where(son => KinRoster.Virtual(son) && son.age >= KinRoster.AdultAge && son.id != heirIdentity &&
                          KinRoster.CityOf(son) == capital).ToList();
        if (virtualPrinces.Count == 0) return;
        var placed = new Dictionary<long, int>();
        foreach (PersonalClanIdentity son in royalChildren)
        {
            City at = KinRoster.CityOf(son);
            if (at?.Record != null) placed[at.Key] = placed.TryGetValue(at.Key, out int n) ? n + 1 : 1;
        }
        foreach (PersonalClanIdentity son in virtualPrinces)
        {
            City fief = kingdom.Cities.Where(city => city?.Record != null && !city.IsGone() && city != capital)
                .OrderBy(city => placed.TryGetValue(city.Key, out int n) ? n : 0)
                .ThenByDescending(CityPopulationSystem.GetBackgroundTotal).FirstOrDefault();
            if (fief == null) return;
            son.virtual_city_id = fief.Key;
            placed[fief.Key] = placed.TryGetValue(fief.Key, out int count) ? count + 1 : 1;
        }
    }

    // 封地：有实封或虚封的爵位，取那块封地的治所(还在本国的)
    private static City Fief(Person prince, Realm kingdom)
    {
        var data = prince.GetOrCreate();
        IEnumerable<long> titles = (prince.GetOwnedTitle() ?? new List<long>()).ToList();
        if (data.virtual_enfeoff) titles = titles.Append(data.virtual_enfeoff_title_id);
        foreach (long id in titles)
        {
            City seat = ModClass.KINGDOM_TITLE_MANAGER?.Get(id)?.title_capital;
            if (seat?.Record != null && !seat.IsGone() && seat.Realm == kingdom && seat != kingdom.Capital) return seat;
        }
        return null;
    }

    #endregion
}
}
