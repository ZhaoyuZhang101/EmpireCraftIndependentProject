// Generated from the EmpireCraft mod: Scripts/GeneralSystems/Succession/PersonalUnionService.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

// 共主联盟(西方古典共和城邦 + 西方封建制)：一个人可以同时是好几个王国的君主。
//   · 同一君主名下、都不在帝国里的王国自动结成原版联盟，以盟主国的名字命名(帝国和联盟不兼容，
//     帝国里的王国只共用君主、不结盟)；
//   · 城邦：分割继承法解锁前，只有影响力达到200的子嗣能续任共主，否则各城邦另立本地君主；
//     解锁后，其余入盟城邦跟随盟主城邦选出的新君主；
//   · 封建：共主去世后按长幼每人一国(不分男女)，长子女得最主要的王国，王国比子女多时多出的归长子女；
//   · 封建王国的继承人本就是别国君主时，不再把两国合并，而是由他兼领(共主)；
//   · 这两种政体下都不能用"统合治下王国"决议把几个王国并成一个。
public static class PersonalUnionService
{
    public static bool IsUnionRegime(Realm kingdom) =>
        kingdom != null && !kingdom.IsGone() &&
        kingdom.GetRegime()?.type is RegimeType.Feudalism or RegimeType.ClassicalRepublic;

    private static bool IsFeudal(Realm kingdom) => kingdom?.GetRegime()?.type == RegimeType.Feudalism;

    public static bool AllowsFemaleSuccession(Realm kingdom) => IsFeudal(kingdom);

    public static List<Realm> GetRealms(Person ruler)
    {
        if (ruler == null) return new List<Realm>();
        List<Realm> realms = EmpireWorld.Current.LiveRealms.Where(kingdom => kingdom != null && !kingdom.IsGone() && kingdom.Ruler == ruler)
            .ToList();
        // 君主改纯数据的国(原版 king 留空，见 KingdomRulers)：按人认，他落成的实体君临的各国也算
        if (KingdomRulers.Active)
            foreach (Realm realm in KingdomRulers.RealmsOf(ruler))
                if (!realms.Contains(realm)) realms.Add(realm);
        return realms;
    }

    // 按人(没有实体的君主君临的各国)
    public static List<Realm> GetRealms(PersonView ruler) =>
        ruler.Body != null ? GetRealms(ruler.Body) : KingdomRulers.RealmsOf(ruler);

    public static bool IsAtFeudalRealmLimit(PersonView ruler)
    {
        if (ruler.Body != null) return IsAtFeudalRealmLimit(ruler.Body);
        Realm home = KingdomRulers.RealmOf(ruler);
        return home != null && IsFeudal(home) &&
               InstitutionSystem.IsEnacted(CultureService.GetInstitutionCulture(home), "western_feudalization") &&
               GetRealms(ruler).Count(IsFeudal) >= ModClass.FEUDAL_UNION_REALM_LIMIT;
    }

    public static bool IsAtFeudalRealmLimit(Person ruler) => ruler != null &&
        IsFeudal(ruler.Realm) &&
        InstitutionSystem.IsEnacted(CultureService.GetInstitutionCulture(ruler.Realm), "western_feudalization") &&
        GetRealms(ruler).Count(IsFeudal) >= ModClass.FEUDAL_UNION_REALM_LIMIT;

    public static bool CrownLocalVassal(Realm realm, Realm overlord)
    {
        Person local = (realm?.People ?? new List<Person>()).ToList()
            .Where(actor => actor != null && !actor.IsGone() && actor.Alive && actor.IsAdult() &&
                            !actor.IsRulerPerson() && actor.IsFitToRule())
            .OrderByDescending(actor => actor.Renown).FirstOrDefault();
        if (local == null && realm?.Capital != null && KingdomRulers.DataMode(realm))
        {
            // 纯净地图(君主改纯数据的国)：藩国里没有合适的实体，从其都城人口记一位新人入谱，按人立为藩君(不从人口生成实体，见 RoleRecruit)
            if (!FeudalVassalService.CanBind(overlord, realm)) return false;
            PersonView recruit = RoleRecruit.Record(realm.Capital);
            if (!recruit.Exists || !KingdomRulers.Appoint(realm, recruit)) return false;
            return KingdomRulers.IsRulerOf(PersonView.Of(recruit.Identity), realm) && FeudalVassalService.Bind(overlord, realm);
        }
        // 无小人模式：藩国里没有合适的实体，从其都城人口中生成一人
        if (local == null && realm?.Capital != null) local = CityPopulationSystem.SpawnOfficial(realm.Capital, realm);
        if (local == null || !FeudalVassalService.CanBind(overlord, realm)) return false;
        GraceEdictService.Crown(realm, local);
        return KingdomRulers.IsRulerOf(PersonView.Of(local), realm) && FeudalVassalService.Bind(overlord, realm);
    }

    // 共主兼领：直接 setKing，不走官职任命(任命会把他迁到对方都城，离开自己的国家)
    public static void CrownInUnion(Realm kingdom, Person ruler)
    {
        if (kingdom == null || kingdom.IsGone() || ruler == null || ruler.IsGone()) return;
        if (KingdomRulers.IsRulerOf(PersonView.Of(ruler), kingdom)) return;
        if (kingdom.HasRulerPerson()) KingdomRulers.Vacate(kingdom);
        KingdomRulers.Appoint(kingdom, ruler);
    }

    // 按人兼领(盟主之君是没有实体的纯数据君主时：只在这国的君位上挂名，见 KingdomRulers.Appoint)
    public static void CrownInUnion(Realm kingdom, PersonView ruler)
    {
        if (ruler.Body != null)
        {
            CrownInUnion(kingdom, ruler.Body);
            return;
        }
        if (kingdom == null || kingdom.IsGone() || !ruler.Alive) return;
        if (KingdomRulers.IsRulerOf(ruler, kingdom)) return;
        if (kingdom.HasRulerPerson()) KingdomRulers.Vacate(kingdom);
        KingdomRulers.Appoint(kingdom, ruler);
    }

    // 某人名下有两个以上不在帝国里的共主政体王国时，保证它们同盟
    public static void OnKingCrowned(Realm kingdom, Person king)
        => OnKingCrowned(kingdom, PersonView.Of(king));

    public static void OnKingCrowned(Realm kingdom, PersonView king)
    {
        if (!IsUnionRegime(kingdom) || !king.Alive) return;
        if (kingdom.HasAlliance())
        {
            Alliance existing = kingdom.GetAlliance();
            if (kingdom.GetOrCreate().union_alliance_leader_kingdom_id < 0)
            {
                foreach (Realm member in existing.MemberSet.ToList())
                {
                    if (member == null || member == kingdom ||
                        member.GetOrCreate().union_alliance_leader_kingdom_id != kingdom.Key || KingdomRulers.IsRulerOf(king, member) ||
                        member.GetOrCreate().union_leader_kingdom_id == kingdom.Key)
                        continue;
                    member.GetOrCreate().union_alliance_leader_kingdom_id = -1L;
                    existing.Leave(member);
                }
            }
            else
            {
                Realm leader = EmpireWorld.Current.RealmByKey(kingdom.GetOrCreate().union_alliance_leader_kingdom_id);
                if (!KingdomRulers.IsRulerOf(king, leader))
                {
                    kingdom.GetOrCreate().union_alliance_leader_kingdom_id = -1L;
                    existing.Leave(kingdom);
                }
            }
        }
        List<Realm> realms = GetRealms(king)
            .Where(realm => IsUnionRegime(realm) && !realm.IsEmpire() && !realm.IsInEmpire()).ToList();
        if (realms.Count < 2) return;
        Realm home = king.Body?.Realm ?? KingdomRulers.RealmOf(king);
        Realm primary = realms.Contains(home) ? home : realms[0];
        foreach (Realm realm in realms.Where(realm => realm != primary)) JoinAlliance(primary, realm);
        NameAllianceAfterLeader(primary);
    }

    // 由 ActorPatch.Die 前缀在君主去世时调用(此时还能查到他名下的王国)
    public static void OnRulerDying(Person ruler)
    {
        if (ruler != null) OnRulerDying(PersonView.Of(ruler));
    }

    // 按人(没有实体的共主身故也分国、也记续任的人，由 KingdomRulers.Dying 调)：他所在的国，有实体看实体，没有的看主位
    public static void OnRulerDying(PersonView ruler)
    {
        if (!ruler.Exists) return;
        Realm seat = ruler.Body != null ? ruler.Body.Realm : KingdomRulers.RealmOf(ruler);
        PersonalClanIdentity self = ruler.Identity ?? ruler.Body?.GetPersonalIdentity();
        List<Realm> realms = GetRealms(ruler);
        if (realms.Count < 2) return;
        Realm home = realms.Contains(seat) ? seat : null;

        List<Realm> cityRealms = realms.Where(CityStateService.IsCityState).ToList();
        Realm cityHome = CityStateService.IsCityState(home) ? home : cityRealms.OrderBy(realm => realm.Key).FirstOrDefault();
        if (cityHome != null && cityRealms.Count >= 2)
        {
            bool partitionUnlocked = SuccessionLawSystem.IsSuccessionLawUnlocked(cityHome,
                SuccessionLawType.分割继承法);
            PersonalClanIdentity qualifiedChild = null;
            // 续任共主的影响力门槛 500 → 200：以前子嗣多半够不着，城邦共主一代就散(用户 2026-10-21 选"减少碎片")
            // 按族谱挑、不落成(2026-12-01 第 5 期)：地图上的照实体判，虚拟族人按族谱的名望；即位那一刻才落成复核(见 TryHandleVacancy)
            if (!partitionUnlocked && self is PersonalClanIdentity cityIdentity)
                qualifiedChild = SpecificClanManager.getChildren(cityIdentity)
                    .Select(item => item.Item2)
                    .Where(person => person != null && person.is_alive && KinRoster.Counts(person,
                        virtualPerson => PersonView.Of(virtualPerson).Renown >= 200,
                        child => !child.IsGone() && child.Alive && child.IsFitToRule() && (child.Renown) >= 200))
                    .OrderBy(person => person.rank).FirstOrDefault();

            if (!partitionUnlocked && qualifiedChild == null)
                DissolveCityStateUnion(cityRealms);
            else
            {
                if (qualifiedChild != null)
                {
                    KingdomExtension.KingdomExtraData homeData = cityHome.GetOrCreate();
                    homeData.union_city_state_heir_identity = qualifiedChild.id;
                    homeData.union_city_state_heir_id = KinRoster.OnMap(qualifiedChild) ? qualifiedChild._actor.Key : -1L;
                    homeData.union_heir_parent_identity = self?.id ?? -1L;
                }
                foreach (Realm realm in cityRealms.Where(realm => realm != cityHome))
                    realm.GetOrCreate().union_leader_kingdom_id = cityHome.Key;
            }
        }

        // 封建：施行分割继承法的，按长幼每人一国，不分男女；主要王国(本国，其次城多的)排在前面。
        // 其余继承法由继承人一并继承，各国按各自的继承顺序选出同一人，共主联盟延续(见 TryHandleVacancy、CrownInUnion)
        List<Realm> feudalRealms = realms.Where(IsFeudal)
            .OrderByDescending(realm => realm == home)
            .ThenByDescending(realm => realm.Cities?.Count ?? 0).ThenBy(realm => realm.Key)
            .ToList();
        if (feudalRealms.Count < 2 || feudalRealms[0].GetSuccessionLaw() != SuccessionLawType.分割继承法) return;
        PersonalClanIdentity identity = self;
        if (identity == null) return;
        // 各国的继承人按族谱记、不落成(2026-12-01 第 5 期)：地图上的照实体判，虚拟族人看族谱；
        // 即位那一刻才落成复核，没即位的当场并回人口(见 TryHandleVacancy)。以前子女全部落成、只用前几位，余下的都留在地图上
        List<PersonalClanIdentity> children = SpecificClanManager.getChildren(identity)
            .Select(item => item.Item2)
            .Where(person => person != null && person.is_alive &&
                             KinRoster.Counts(person, null, actor => !actor.IsGone() && actor.Alive && actor.IsFitToRule()))
            .Distinct().OrderBy(person => person.rank).Take(feudalRealms.Count).ToList();
        if (children.Count == 0) return;
        for (int i = 0; i < feudalRealms.Count; i++)
        {
            PersonalClanIdentity heir = i < children.Count ? children[i] : children[0];
            KingdomExtension.KingdomExtraData realmData = feudalRealms[i].GetOrCreate();
            realmData.union_partition_heir_identity = heir.id;
            realmData.union_partition_heir_id = KinRoster.OnMap(heir) ? heir._actor.Key : -1L;
            realmData.union_heir_parent_identity = identity.id;
        }
    }

    // 记下的继承人即位不成(落成复核不过、已不在世)：按先君(union_heir_parent_identity)的子女长幼顺延——
    // 地图上的照 fit 判，虚拟族人按族谱名望先筛、落成复核，至多再试 SuccessorTries 位虚拟族人。
    // minRenown：城邦续任共主要名望 200(同君主去世时挑人)，分割继承不看
    private const int SuccessorTries = 3;

    private static Person TakeUnionSuccessor(KingdomExtension.KingdomExtraData data, ref long actorId, ref long identityId,
        Func<Person, bool> fit, int minRenown, out bool fresh)
    {
        PersonalClanIdentity tried = identityId > 0 ? SpecificClanManager.getPerson(identityId)
            : actorId >= 0 ? SpecificClanManager.PersonByActorId(actorId) : null;
        Person heir = TakeUnionHeir(ref actorId, ref identityId, fit, out fresh);
        if (heir != null)
        {
            data.union_heir_parent_identity = -1L;
            return heir;
        }
        PersonalClanIdentity parent = data.union_heir_parent_identity > 0 ? SpecificClanManager.getPerson(data.union_heir_parent_identity) : null;
        // 用过即清(免得日后即位检查另记的继承人落成不成时，按早年哪位先君的子女顺延)
        data.union_heir_parent_identity = -1L;
        if (parent == null) return null;
        bool FitNext(Person actor) => fit(actor) && (actor.Renown) >= minRenown;
        int tries = 0;
        foreach (PersonalClanIdentity child in SpecificClanManager.getChildren(parent).Select(item => item.Item2)
                     .Where(person => person != null && person.is_alive && person.id != tried?.id &&
                                      KinRoster.Counts(person, virtualPerson => PersonView.Of(virtualPerson).Renown >= minRenown, FitNext))
                     .Distinct().OrderBy(person => person.rank).ToList())
        {
            if (!KinRoster.OnMap(child) && tries++ >= SuccessorTries) continue;
            heir = PersonRef.Take(child, FitNext, out fresh);
            if (heir != null) return heir;
        }
        return null;
    }

    // 记下的共主继承人(取出即清空)：族谱身份优先，旧档与即位检查只记了单位编号的按编号认回族谱身份。
    // 地图上的照 fit 判；虚拟族人即位这一刻才落成复核，不合格的当场并回人口。fresh 为真是刚落成的(没即位要并回，见 PersonRef.Release)
    private static Person TakeUnionHeir(ref long actorId, ref long identityId, Func<Person, bool> fit, out bool fresh)
    {
        fresh = false;
        long storedActor = actorId, storedIdentity = identityId;
        actorId = -1L;
        identityId = -1L;
        PersonalClanIdentity person = storedIdentity > 0 ? SpecificClanManager.getPerson(storedIdentity)
            : storedActor >= 0 ? SpecificClanManager.PersonByActorId(storedActor) : null;
        if (person != null) return PersonRef.Take(person, fit, out fresh);
        Person actor = storedActor >= 0 ? EmpireWorld.Current.PersonByKey(storedActor) : null;
        return actor?.Record != null && !actor.IsGone() && fit(actor) ? actor : null;
    }

    // 由 EmpireCraftKingdomBehCheckKing 在王国没有在世国王时调用；返回 true 表示已处理(或需等待)。
    // 注意原版君主死亡时只清空他本国的国王，他兼领的其他王国里仍挂着这位已故君主，所以按"在世"判断。
    public static bool TryHandleVacancy(Realm kingdom)
    {
        if (kingdom == null || kingdom.IsGone()) return false;
        if (kingdom.RulerPerson().Alive) return false;
        KingdomExtension.KingdomExtraData data = kingdom.GetOrCreate();

        if (data.union_city_state_local_succession)
        {
            if (CityStateService.TryCrownLocalRuler(kingdom))
                data.union_city_state_local_succession = false;
            return true;
        }

        if (data.union_city_state_heir_id >= 0 || data.union_city_state_heir_identity > 0)
        {
            Person heir = TakeUnionSuccessor(data, ref data.union_city_state_heir_id, ref data.union_city_state_heir_identity,
                actor => !actor.IsGone() && actor.Alive && actor.IsFitToRule(), 200, out bool fresh);
            if (heir != null)
            {
                if (heir.IsRulerPerson()) CrownInUnion(kingdom, heir);
                else GraceEdictService.Crown(kingdom, heir);
                if (KingdomRulers.IsRulerOf(PersonView.Of(heir), kingdom)) return true;
                PersonRef.Release(heir, fresh);
            }
            DissolveCityStateUnion(EmpireWorld.Current.LiveRealms.Where(realm => realm == kingdom ||
                realm != null && !realm.IsGone() && realm.GetOrCreate().union_leader_kingdom_id == kingdom.Key));
            if (CityStateService.TryCrownLocalRuler(kingdom))
                data.union_city_state_local_succession = false;
            return true;
        }

        if (data.union_partition_heir_id >= 0 || data.union_partition_heir_identity > 0)
        {
            long parentId = data.union_heir_parent_identity;
            Person heir = TakeUnionSuccessor(data, ref data.union_partition_heir_id, ref data.union_partition_heir_identity,
                actor => !actor.IsGone() && actor.Alive && actor.IsFitToRule(), 0, out bool fresh);
            if (heir != null)
            {
                if (IsFeudal(kingdom) && heir.IsRulerPerson() && IsAtFeudalRealmLimit(heir))
                {
                    if (CrownLocalVassal(kingdom, heir.Realm)) return true;
                    data.union_partition_heir_id = heir.Key;
                    data.union_partition_heir_identity = heir.GetPersonalIdentity()?.id ?? -1L;
                    data.union_heir_parent_identity = parentId;
                    return true;
                }
                if (heir.IsRulerPerson()) CrownInUnion(kingdom, heir);
                else GraceEdictService.Crown(kingdom, heir);
                if (KingdomRulers.IsRulerOf(PersonView.Of(heir), kingdom)) return true;
                PersonRef.Release(heir, fresh);
                return false;
            }
        }

        if (data.union_leader_kingdom_id >= 0)
        {
            Realm leader = EmpireWorld.Current.RealmByKey(data.union_leader_kingdom_id);
            if (leader == null || leader.IsGone() || !CityStateService.IsCityState(leader) ||
                !CityStateService.IsCityState(kingdom))
            {
                data.union_leader_kingdom_id = -1L;
                return false;
            }
            // 盟主城邦还没选出新君主：先等着，不自行选举
            if (!leader.RulerPerson().Alive) return true;
            data.union_leader_kingdom_id = -1L;
            CrownInUnion(kingdom, leader.RulerPerson());
            kingdom.UpdateColor(leader.GetColor());
            return true;
        }
        return false;
    }

    private static void DissolveCityStateUnion(IEnumerable<Realm> realms)
    {
        List<Realm> members = realms.Where(CityStateService.IsCityState).Distinct().ToList();
        foreach (Realm realm in members)
        {
            KingdomExtension.KingdomExtraData data = realm.GetOrCreate();
            data.union_leader_kingdom_id = -1L;
            data.union_city_state_heir_id = -1L;
            data.union_city_state_heir_identity = -1L;
            data.union_city_state_local_succession = true;
            data.union_alliance_leader_kingdom_id = -1L;
        }
        foreach (Realm realm in members)
        {
            if (realm.HasAlliance()) realm.GetAlliance().Leave(realm);
            realm.generateColor();
        }
    }

    // 西方封建制"一法理一国"：索取到的法理不并进获胜国，而是在法理首府另立一国(该法理原属战败国的城市
    // 一并划入)，由获胜国君主兼领。首府已在获胜国手里的法理无法另立，返回在 remaining 里交给原逻辑处理。
    public static List<KingdomTitle> InheritTitlesAsUnion(Realm successor, Realm defeated,
        IEnumerable<long> titleIds, out List<long> remaining)
    {
        var inherited = new List<KingdomTitle>();
        remaining = new List<long>();
        PersonView ruler = successor.RulerPerson();
        // 施行中央集权(直辖治理)后能容纳多个法理与城市：索取的法理照常并入获胜国
        if (!IsFeudal(successor) || FeudalVassalService.HasDirectAdministration(successor) || !ruler.Alive ||
            titleIds == null)
        {
            remaining.AddRange(titleIds ?? Enumerable.Empty<long>());
            return inherited;
        }
        foreach (long titleId in titleIds.Distinct().ToList())
        {
            KingdomTitle title = ModClass.KINGDOM_TITLE_MANAGER.Get(titleId);
            City seat = title?.title_capital;
            if (title == null || title.IsGone() || seat == null || seat.IsGone() || seat.Realm == null ||
                seat.Realm == successor)
            {
                remaining.Add(titleId);
                continue;
            }
            Realm holder = seat.Realm;
            bool atLimit = IsAtFeudalRealmLimit(ruler);
            // 纯数据君主的世界里不在上限内：胜者之君本人出面立国、直接兼领，不先立一位过渡之君再撤下(见 KingdomFounding.FoundInUnion)
            if (!atLimit && KingdomFounding.Available(seat))
            {
                if (!KingdomRulers.DataMode(holder) && holder.RulerBody()?.City == seat) holder.KingFledCity();
                Realm union = SecessionGate.Sanctioned(() => KingdomFounding.FoundInUnion(seat, ruler));
                if (union == null)
                {
                    remaining.Add(titleId);
                    continue;
                }
                foreach (City city in title.GetCities().ToList())
                    if (city != null && !city.IsGone() && city != seat && city.Realm == holder)
                        city.JoinRealm(union);
                union.SetRegimeType(RegimeType.Feudalism);
                union.LoadRegime();
                union.InheritRealmTitles(holder, new[] { titleId });
                // 兜底：没挂上(任官门槛……)的照旧补一次兼领
                CrownInUnion(union, ruler);
                inherited.Add(title);
                continue;
            }
            Person founder = (seat.People ?? new List<Person>()).ToList()
                .Where(actor => actor != null && !actor.IsGone() && actor.Alive &&
                                actor.IsAdult() && !actor.IsRulerPerson() && actor.IsFitToRule())
                .OrderByDescending(actor => actor.Renown).FirstOrDefault();
            // 城里没有合用的实体(纯净地图的常态)：到了上限要立本地藩君的，纯数据君主的世界里由城主这个人或记一位新人出面立国，
            // 不落成(见 KingdomFounding.Found)；没启用的照旧交原逻辑并入
            if (founder == null && !KingdomFounding.Available(seat))
            {
                remaining.Add(titleId);
                continue;
            }
            // (原版 kingFledCity 只认原版 king；纯数据君主不在城里，不用逃)
            if (!KingdomRulers.DataMode(holder) && holder.RulerBody()?.City == seat) holder.KingFledCity();
            // 索取的法理另立一国由胜者兼领(战果)：不许自立的闸放行(见 SecessionGate)
            Realm realm = SecessionGate.Sanctioned(() =>
                KingdomFounding.Found(seat, founder != null ? PersonView.Of(founder) : default));

            if (realm == null)
            {
                remaining.Add(titleId);
                continue;
            }
            foreach (City city in title.GetCities().ToList())
                if (city != null && !city.IsGone() && city != seat && city.Realm == holder)
                    city.JoinRealm(realm);
            realm.SetRegimeType(RegimeType.Feudalism);
            realm.LoadRegime();
            realm.InheritRealmTitles(holder, new[] { titleId });
            if (atLimit)
            {
                FeudalVassalService.Bind(successor, realm);
                inherited.Add(title);
                continue;
            }
            CrownInUnion(realm, ruler);
            inherited.Add(title);
        }
        return inherited;
    }

    public static void JoinAlliance(Realm leader, Realm member)
    {
        if (leader == null || member == null || leader == member ||
            leader.IsInEmpire() || member.IsInEmpire() ||
            FeudalVassalService.GetOverlord(member) == leader ||
            !FeudalVassalService.CanJoinAlliance(member, leader.HasAlliance() ? leader.GetAlliance() : null)) return;
        Alliance leaderAlliance = leader.HasAlliance() ? leader.GetAlliance() : null;
        if (member.HasAlliance())
        {
            if (member.GetAlliance() == leaderAlliance)
            {
                if (leader.HasRulerPerson() && leader.RulerPerson().Id == member.RulerPerson().Id)
                    member.GetOrCreate().union_alliance_leader_kingdom_id = leader.Key;
                return;
            }
            // 世界法则「禁止AI结盟」：不退旧盟也不入共主之盟
            if (DiplomacyLaws.AllianceBlocked) return;
            member.GetAlliance().Leave(member);
        }
        if (DiplomacyLaws.AllianceBlocked) return;
        if (leaderAlliance != null) leaderAlliance.Join(member, true, true);
        else leaderAlliance = EmpireWorld.Current.NewAlliance(leader, member);
        ModAllianceService.Mark(leaderAlliance);
        if (leader.HasRulerPerson() && leader.RulerPerson().Id == member.RulerPerson().Id)
            member.GetOrCreate().union_alliance_leader_kingdom_id = leader.Key;
    }

    // 同盟直接以盟主国的名字命名(城邦即主城名)，不带"城邦"等后缀
    public static void NameAllianceAfterLeader(Realm leader)
    {
        Alliance alliance = leader != null && leader.HasAlliance() ? leader.GetAlliance() : null;
        if (alliance == null) return;
        string name = CityStateService.IsCityState(leader) && leader.Capital != null && !leader.Capital.IsGone()
            ? leader.Capital.GetCityName()
            : leader.Name;
        if (!string.IsNullOrWhiteSpace(name)) alliance.SetName(name);
    }
}
}
