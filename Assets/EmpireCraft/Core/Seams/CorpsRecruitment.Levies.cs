using System;
using System.Collections.Generic;
using System.Linq;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;
using Mathf = EmpireCraft.Core.EcMath;

namespace EmpireCraft.Core
{
// Port/seams.json retains the original mod methods in the generated source.
public static partial class CorpsSystem
{
    public static CorpsData RaiseLanding(Realm kingdom, City home, float people, CorpsArmSystem.Arm arm)
    {
        if (!Enabled || kingdom == null || home == null) return null;
        return Raise(kingdom, home, LegionsPerCorps, people, GameClock.Now, manual: true,
            formation: FormationSystem.Fubo, specifiedArm: arm);
    }

    private static CorpsData Raise(Realm kingdom, City home, int legions, float people, double now, bool militia = false,
        bool manual = false, string formation = null, long orderId = -1L, Arm? specifiedArm = null)
    {
        if (specifiedArm.HasValue && NeedsEquipment(specifiedArm.Value) && EquipmentQuote(home,specifiedArm.Value).Capacity < 1)
            return null;
        var corps = new CorpsData
        {
            id = RecordIds.Next(), serial = militia ? 0 : NextSerial(kingdom),
            kingdom_id = kingdom.Key, home_city_id = home.Key, legions = Mathf.Max(1, legions), full = people,
            post = (int)CityPopulationSystem.PostOf(home, CityPopulationSystem.DoctrineOf(kingdom)),
            zone_id = home.SeatCell()?.Zone?.Index ?? -1, raised_at = now, militia = militia, manual = manual, order_id = orderId
        };
        // 建制先定，兵源资格要看它；番号等成了军再编，成不了军不占号
        corps.formation = formation ?? FormationSystem.Resolve(kingdom, corps);
        Arm chosen = specifiedArm ?? CorpsArmSystem.PlannedArm(corps);
        if (!specifiedArm.HasValue && NeedsEquipment(chosen) && EquipmentQuote(home,chosen).Capacity < 1)
            chosen = CorpsArmSystem.UnfundedArm(corps);
        corps.arm = (int)chosen;
        Reinforce(kingdom, corps, people, militia ? home : null);
        if (corps.strength < 1f) return null;
        Of(kingdom).Add(corps);
        FormationSystem.Ensure(kingdom, corps);
        return corps;
    }

    private static void Reinforce(Realm kingdom, CorpsData corps, float amount, City only = null)
    {
        if (corps.InContact) return;
        // 缺额够一个人就至少补一个：以前按满编的成数算不到一人就不补，满编十几二十人的小军永远补不上(8/22 一挂好多年)
        float deficit = Deficit(kingdom, corps);
        if (deficit < 1f || amount <= 0f) return;
        float need = Mathf.Min(Mathf.Max(1f, amount), deficit);
        Arm arm = CorpsArmSystem.Of(corps);
        bool outfitted = NeedsEquipment(arm);
        City supplier = null;
        RecruitQuote kit = default;
        if (outfitted)
        {
            supplier = Home(corps);
            if (supplier?.Realm != kingdom) return;
            kit = EquipmentQuote(supplier,arm);
            if (kit.Capacity <= 0) return;
            need = Mathf.Min(need,kit.Capacity);
        }
        float taken = 0f;
        Cell at = Zone(corps);
        List<City> nearby = only != null || at == null ? new List<City>() : NearestCities(kingdom, at, NearbySources);
        if (nearby.Count > 0)
        {
            float distance = ZoneDistance(nearby[0].SeatCell().Zone, at);
            need = Mathf.Max(1f, need * ReinforceDistanceHalf / (ReinforceDistanceHalf + distance));
        }
        bool near = only == null && WarScopeSystem.InScope(Home(corps) ?? EmpireWorld.Current.CityByKey(corps.home_city_id));
        // 只收受过训的合格军人(见 FormationSystem、NaturalizationSystem)；花钱募来的登记后入伍，不走这道
        bool trained = only == null && FormationSystem.TrainedSource(corps);
        bool bannerCorps = FormationSystem.BannerSource(corps);
        string ruling = bannerCorps ? BannerSystem.RulingCulture(kingdom) : null;
        for (int attempt = 0; taken < need && attempt < 12; attempt++)
        {
            // 就近的几座城抽完了：只从动员范围里的城再抽；举国总动员、奉诏出征才从全国抽(不再远距离征召)
            City source = only ?? (attempt < nearby.Count ? nearby[attempt]
                : FormationSystem.LocalSource(corps) ? null
                : near ? CityPopulationSystem.DrawKingdomCity(kingdom, WarScopeSystem.InScope)
                : WarScopeSystem.Unbounded(kingdom) ? CityPopulationSystem.DrawKingdomCity(kingdom) : null);
            PopGroup group = source == null ? null
                : CityPopulationSystem.DrawBackground(source, candidate => SlaverySystem.CanRecruit(candidate, corps.militia) &&
                                                                           !(trained && candidate.social_class == SocialClass.Noble) &&
                                                                           BannerSystem.MayRecruit(bannerCorps, ruling, candidate) &&
                                                                           EthnicRankSystem.MayRecruit(kingdom, corps, source, candidate));
            // 最近一城可能只有奴隶，继续找下一座，不能因此挡住邻城的自由民补员。
            if (group == null) continue;
            float want = need - taken;
            if (trained)
            {
                want = Mathf.Min(want, NaturalizationSystem.Available(source));
                if (want <= 0f) continue;
            }
            // A paid kit is issued to a whole new soldier. Fractional population
            // growth stays in its source group until it can provide a person.
            if (outfitted)
            {
                want = Mathf.Floor(Mathf.Min(want,group.Background));
                if (want < 1f) continue;
            }
            float contribution = CityPopulationSystem.RemoveBackground(group, want);
            if (contribution <= 0f) break;
            if (outfitted || arm == Arm.Archer) PopulationBridge.PublishTransfer(source,-contribution);
            NaturalizationSystem.Drafted(source, contribution, trained);
            LegionPopulationRules.Add(corps.population, source.Key, group, contribution, trained ? 1f : 0f);
            taken += contribution;
        }
        // 新兵冲淡老兵(见 CorpsVeterancy)
        CorpsVeterancy.Dilute(corps, corps.strength, taken);
        corps.strength += taken;
        if (outfitted && taken >= 1f) IssueEquipment(supplier,kit,(int)taken,kit.Gold*(int)taken);
        if (taken > 0f) CityPopulationSystem.InvalidateHouseholdCaches();
    }

    private static void Demobilize(Realm kingdom, CorpsData corps, float amount)
    {
        amount = Mathf.Min(amount, corps.strength);
        if (amount <= 0f) return;
        bool fieldCompany = NeedsEquipment(CorpsArmSystem.PlannedArm(corps)) || corps.arm == (int)Arm.Archer;
        float total = LegionPopulationRules.Total(corps.population);
        if (total > 0f)
        {
            float ratio = Mathf.Clamp01(amount / total);
            foreach (LegionPopulationContribution origin in corps.population)
            {
                if (origin == null || origin.size <= 0f) continue;
                float back = origin.size * ratio;
                origin.size -= back;
                // 来源城还在本国就还回那座城(按编号直接取，不再逐个兵源把全国的城扫一遍)，否则还回驻地
                City destination = EmpireWorld.Current.CityByKey(origin.city_id) is City source && source.Record != null &&
                                   !source.IsGone() && source.Realm == kingdom
                    ? source
                    : Home(corps);
                if (destination == null) continue;
                CityPopulationSystem.AddBackground(destination, origin.social_class == SocialClass.Army
                    ? SocialClass.Peasant : origin.social_class, origin.culture, origin.species, origin.ideology, back);
                if (fieldCompany) PopulationBridge.PublishTransfer(destination,back);
                NaturalizationSystem.Returned(destination, back, origin.trained);
            }
            corps.population.RemoveAll(origin => origin == null || origin.size <= 0.01f);
        }
        corps.strength = Mathf.Max(0f, corps.strength - amount);
        CityPopulationSystem.InvalidateHouseholdCaches();
    }

    public static CorpsData MergeTarget(Realm kingdom, CorpsData corps)
    {
        if (!Enabled || kingdom?.Record == null || kingdom.IsGone() || !Mergeable(kingdom, corps)) return null;
        Cell at = Zone(corps);
        if (at == null) return null;
        CorpsData best = null;
        float nearest = float.MaxValue;
        foreach (CorpsData other in Of(kingdom))
        {
            if (other == corps || other.manual != corps.manual || !Mergeable(kingdom, other) || !CompatibleEquipment(corps, other)) continue;
            if (!corps.manual && corps.strength + other.strength > Mathf.Max(corps.full, other.full)) continue;
            float distance = ZoneDistance(Zone(other), at);
            if (distance > MergeReach || distance >= nearest) continue;
            best = other;
            nearest = distance;
        }
        return best;
    }

    // 小股自动合并照模组(mod 46b36f3b "小股军团自动合并"，AutoMerge)，挑并进哪支时再加本作的一条：
    // 兵种要配得上装备(见 CompatibleEquipment)，弓弩、火器的军不并进没有那份装备的军。以前的 MergeRemnants 模组已删
    private static bool MergeFits(CorpsData small, CorpsData into)
    {
        if (into.militia != small.militia) return false;
        if (!small.manual && into.manual) return false;
        if (!CompatibleEquipment(small, into)) return false;
        if (Idle(small)) return true;
        return into.task == small.task && into.sector_city_id == small.sector_city_id;
    }

    private static bool MergeIntoSibling(Realm kingdom, CorpsData corps, List<CorpsData> here, int wanted,
        Dictionary<long, float> awayByParent)
    {
        if (!MergeFree(corps, awayByParent) || corps.militia || corps.manual) return false;
        Cell at = Zone(corps);
        if (at == null) return false;
        CorpsData best = null;
        float nearest = float.MaxValue;
        for (int i = 0; i < Mathf.Min(wanted, here.Count); i++)
        {
            CorpsData other = here[i];
            if (other == corps || !MergeFree(other, awayByParent) || other.manual || other.militia || !CompatibleEquipment(corps, other)) continue;
            Cell there = Zone(other);
            if (there == null || !SameLand(at, there)) continue;
            float distance = ZoneDistance(there, at);
            if (distance >= nearest) continue;
            best = other;
            nearest = distance;
        }
        if (best == null) return false;
        MergeInto(kingdom, best, corps);
        return true;
    }

    private static void AbsorbLegacyLegions(Realm kingdom)
    {
        int absorbed = 0;
        foreach (City city in kingdom.Cities.ToList())
        {
            if (city?.People == null || city.IsGone()) continue;
            int guards = NoMilitaryUnits ? 0 : CityStabilitySystem.FundedSlots(city);
            var soldiers = city.People.Where(actor => actor?.Record != null && !actor.IsGone() && actor.Alive &&
                                                     actor.City == city && CityPopulationSystem.IsSoldier(actor) &&
                                                     !CityPopulationSystem.IsVehicle(actor) && !IsGeneral(actor) &&
                                                     !actor.IsRuler() && !actor.IsCityLeader() && !actor.IsFavorite() &&
                                                     actor.GetOrCreate().legion_size > 1f).ToList();
            if (soldiers.Count <= guards) continue;
            CorpsData target = Of(kingdom).Where(corps => !corps.militia && !NeedsEquipment(CorpsArmSystem.PlannedArm(corps)))
                .OrderBy(corps => corps.home_city_id == city.Key ? 0 : 1).FirstOrDefault();
            foreach (Person soldier in soldiers.Skip(guards))
            {
                if (absorbed >= MaxAbsorbPerKingdom) return;
                var extra = soldier.GetOrCreate();
                float alive = CityPopulationSystem.LegionAlive(soldier) - 1f;
                if (target != null && extra.legion_population != null)
                {
                    foreach (LegionPopulationContribution origin in extra.legion_population)
                        if (origin != null && origin.size > 0f)
                            target.AddContribution(origin);
                    target.strength += Mathf.Max(0f, alive);
                    target.full = Mathf.Max(target.full, target.strength);
                    extra.legion_population = null;
                    extra.legion_size = extra.legion_full = 0f;
                    extra.legion_home_city_id = -1L;
                }
                if (CityPopulationSystem.DisbandIntoPopulation(soldier, city)) absorbed++;
            }
        }
    }
}
}
