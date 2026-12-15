// Generated from the EmpireCraft mod: Scripts/Layer/KingdomTitleRelationResolver.cs. Do not edit by hand: Tools/PortTool/members.py rewrites it;
// see Port/manifest.json and Tools/PortTool.
using System.Collections.Generic;
using System.Linq;

namespace EmpireCraft.Core
{

public sealed class KingdomTitleHolderRelation
{
    public Empire Empire;
    public Person Holder;
    // 持有人按人(2026-12-02 头衔按人)：君主没有实体时 Holder 为空、这里有人；显示请读它
    public EmpireCraft.Core.PersonView Person;
    public bool Unlanded;
}

public static class KingdomTitleRelationResolver
{
    public static List<KingdomTitleHolderRelation> ResolveCurrentHolders(KingdomTitle title)
    {
        var result = new List<KingdomTitleHolderRelation>();
        if (title == null || title.IsGone()) return result;

        EmpireCore core = title.title_capital?.GetEmpireCore();
        if (core != null)
        {
            foreach (Empire empire in EmpireCoreManager.GetEmpires(core)
                         .Where(empire => empire != null && !empire.IsArchived())
                         .OrderBy(empire => empire.GetEmpireName()))
            {
                Person holder = empire.GetLegalPeerageHolder(title);
                Realm landedKingdom = empire.GetLandedLegalTitleKingdom(title);
                // 有封地的：封国之君(按人认，没有实体也列)；虚封的：受封的实体
                var person = landedKingdom != null ? landedKingdom.RulerPerson()
                    : holder != null && !holder.IsGone() ? EmpireCraft.Core.PersonView.Of(holder) : default;
                if (!person.Exists) continue;
                result.Add(new KingdomTitleHolderRelation
                {
                    Empire = empire,
                    Holder = person.Body,
                    Person = person,
                    Unlanded = landedKingdom == null
                });
            }
        }

        bool hasMain = title.main_kingdom != null && !title.main_kingdom.IsGone();
        var direct = hasMain ? title.main_kingdom.RulerPerson() : title.OwnerPerson();
        if (direct.Exists && !result.Any(view => EmpireCraft.Core.TitleHolders.Same(view.Person, direct)))
        {
            Realm directRealm = hasMain ? title.main_kingdom
                : EmpireCraft.Core.KingdomRulers.RealmOf(direct) ?? direct.Realm;
            Empire directEmpire = directRealm?.GetEmpire() ?? directRealm?.GetTakenAllianceEmpire();
            result.Add(new KingdomTitleHolderRelation
            {
                Empire = directEmpire,
                Holder = direct.Body,
                Person = direct,
                Unlanded = !hasMain
            });
        }

        return result;
    }

    public static List<Realm> FindCurrentAdministrations(KingdomTitle title)
    {
        if (title == null || title.IsGone()) return new List<Realm>();
        return (title.city_list ?? new List<City>())
            .Where(city => city != null && !city.IsGone() && city.Realm != null)
            .Select(city => city.Realm)
            .Distinct()
            .Where(kingdom => !kingdom.IsGone() && kingdom.GetAdministrativeTitle() == title)
            .OrderBy(kingdom => kingdom.Key)
            .ToList();
    }
}
}
