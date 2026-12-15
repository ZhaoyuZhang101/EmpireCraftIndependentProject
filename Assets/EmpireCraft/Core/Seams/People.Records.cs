using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
// Port/seams.json retains the original mod methods in the generated source.
// 人物表与实体之间(mod People)：模组从原版单位(ActorData)抄进人物表、落成时把长相套回去。
// 本作的人就是实体本身，这里按 Person 的字段抄；长相、亚种、语言本作没有，不抄也不套。
public static partial class People
{
    private static void Fill(PersonRecord person, Person actor, PersonalClanIdentity identity)
    {
        double now = GameClock.Now;
        person.name = actor.FullName() ?? person.name ?? "";
        if (!string.IsNullOrEmpty(identity?.given_name)) person.given = identity.given_name;
        person.sex = actor.Sex;
        // 生年：实体记着真实的出生月
        double birth = actor.BirthStamp;
        if (person.birth < 0d || Math.Abs(person.birth - birth) > 60d) person.birth = birth;
        person.death = -1d;
        person.identity = identity?.id ?? -1L;
        person.clan = identity?.specific_clan_id ?? -1L;
        person.father = Relative(identity?.father ?? -1L, actor.ParentKey1);
        person.mother = Relative(identity?.mother ?? -1L, actor.ParentKey2);
        person.spouse = Relative(identity?.lover.identity ?? -1L, actor.Spouse?.Key ?? -1L);
        person.city = actor.City?.Key ?? -1L;
        Realm kingdom = actor.Realm;
        person.kingdom = kingdom != null && !kingdom.IsWild ? kingdom.Key : -1L;
        if (actor.IsRuler()) person.ruled = true;
        if (actor.IsOnOffice()) person.served = true;
        person.renown = actor.Renown;
        person.money = actor.Money;
        person.stewardship = actor.Stewardship;
        person.warfare = actor.Warfare;
        person.intelligence = actor.Intelligence;
        person.diplomacy = actor.Diplomacy;
        person.traits ??= new List<string>();
        person.traits.Clear();
        person.traits.AddRange(actor.Traits);
        person.religion = actor.Religion?.Key ?? -1L;
        person.culture = actor.Culture?.Key ?? -1L;
        person.species = actor.Asset.Id;
        person.dressed = true;
        person.bodied = true;
        if (person.kingdom > 0 && kingdom?.GetColor()?.Id is string color) person.color = color;
    }

    private static void Wear(Person actor, PersonRecord person) { }

    private static void FillOrigin(PersonRecord person, City city) { }
}
}
