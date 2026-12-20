using System;
using System.Linq;
using Orbis.Flat;
using Arm = EmpireCraft.Core.CorpsArmSystem.Arm;

namespace EmpireCraft.Core
{
    public static partial class CorpsSystem
    {
        public readonly struct RecruitQuote
        {
            public readonly int Gold, Grain, Wood, Pelts, Funds, GrainStock, WoodStock, PeltStock;
            public readonly string Reason;
            public bool CanRecruit => Reason == "";

            internal RecruitQuote(Arm arm, City city, bool localEnlistment, string reason = "")
            {
                (Gold, Grain, Wood, Pelts) = arm switch
                {
                    Arm.Archer when localEnlistment => (1, 1, 2, 0),
                    Arm.Cavalry => (3, 6, 2, 1),
                    Arm.Artillery => (6, 3, 6, 0),
                    Arm.HeavyArtillery => (9, 4, 9, 0),
                    _ => (0, 0, 0, 0)
                };
                Funds = city?.Realm?.GetMoney() ?? 0;
                GrainStock = WoodStock = PeltStock = 0;
                if (Stores(city, out var local, out var realm, out var camp))
                {
                    GrainStock = Math.Min(local.Grain, Math.Min(realm.Grain, camp.Grain));
                    WoodStock = Math.Min(local.Wood, Math.Min(realm.Wood, camp.Wood));
                    PeltStock = Math.Min(local.Pelts, Math.Min(realm.Pelts, camp.Pelts));
                }
                Reason = reason;
                if (reason.Length != 0) return;
                if (Funds < Gold) Reason = "国库不足";
                else if (GrainStock < Grain) Reason = "本城粮食不足";
                else if (WoodStock < Wood) Reason = "本城木材不足";
                else if (PeltStock < Pelts) Reason = "本城皮毛不足";
            }

            internal int Capacity
            {
                get
                {
                    if (!CanRecruit) return 0;
                    int n = Gold == 0 ? int.MaxValue : Funds/Gold;
                    if (Grain > 0) n = Math.Min(n, GrainStock/Grain);
                    if (Wood > 0) n = Math.Min(n, WoodStock/Wood);
                    if (Pelts > 0) n = Math.Min(n, PeltStock/Pelts);
                    return n;
                }
            }
        }

        // StoreCargo credits city, realm and global totals with the same haul.
        // A recruit consumes one local kit; the other two ledgers mirror that issue.
        static bool Stores(City city, out HarvestStockpile local, out HarvestStockpile realm, out HarvestStockpile camp)
        {
            local = realm = camp = null;
            if (city?.Realm == null || !FlatHarvestResources.TryGetExisting(city.World?.Map,out var state) ||
                !state.Cities.TryGetValue(city.Id,out local) || !state.Realms.TryGetValue(city.Realm.Id,out realm)) return false;
            camp = state.Camp;
            return true;
        }

        internal static bool NeedsEquipment(Arm arm) =>
            arm == Arm.Cavalry || arm == Arm.Artillery || arm == Arm.HeavyArtillery;

        static string EquipmentBlocker(Realm realm, Arm arm)
        {
            if (!NeedsEquipment(arm)) return "";
            string tech = arm == Arm.Cavalry ? "ironworking" : arm == Arm.Artillery ? "gunpowder" : CorpsArmSystem.HeavyCannonTech;
            if (!TechnologySystem.IsActiveFor(TechnologySystem.GetCultureOf(realm)) || !TechnologySystem.RealmHasTech(realm,tech))
                return arm == Arm.Cavalry ? "尚未掌握冶铁" : arm == Arm.Artillery ? "尚未掌握火药" : "尚未掌握红夷大炮";
            return CommodityMarketSystem.CanEquip(realm,arm.ToString()) ? "" : "军械市场缺货";
        }

        internal static RecruitQuote EquipmentQuote(City city, Arm arm) =>
            new RecruitQuote(arm, city, false, city?.Realm == null ? "没有驻地" : EquipmentBlocker(city.Realm,arm));

        internal static void IssueEquipment(City city, RecruitQuote quote, int units, int gold)
        {
            if (units <= 0) return;
            if (Stores(city, out var local, out var realm, out var camp))
            {
                void Issue(HarvestStockpile s)
                {
                    s.Grain -= units*quote.Grain;
                    s.Wood -= units*quote.Wood;
                    s.Pelts -= units*quote.Pelts;
                }
                Issue(local); Issue(realm); Issue(camp);
            }
            if (gold > 0) city.Realm.SubMoney(gold,TreasuryCategory.Military);
        }

        static bool CurrentCity(City city) => city?.Realm != null && city.Alive && city.Realm.Alive &&
            city.World != null && ReferenceEquals(city.World,EmpireWorld.Current) &&
            ReferenceEquals(city.World.CityByKey(city.Key),city);

        static bool AtHome(CorpsData corps, City city, int zone) => corps != null && corps.home_city_id == city.Key &&
            corps.kingdom_id == city.Realm.Key && corps.strength >= 1 && !corps.militia && !corps.embarked &&
            corps.parent_id < 0 && corps.order_id < 0 && corps.task == "reserve" && !corps.refusing && corps.pocket_months <= 0 &&
            corps.org > 0 && corps.supply >= .5f &&
            corps.sector_city_id < 0 && zone >= 0 && corps.zone_id == zone && (corps.target_zone_id < 0 || corps.target_zone_id == zone);

        public static int HomeMuster(City city, Arm arm)
        {
            if (!CurrentCity(city)) return 0;
            if (arm == Arm.Infantry) return TownWallDefense.PresentInfantry(city,city.Id,city.Tile);
            int zone = city.SeatCell()?.Zone?.Index ?? -1;
            var list = city.Realm.GetOrCreate().corps;
            if (list == null) return 0;
            double ready = 0;
            foreach (var corps in list)
                if (AtHome(corps,city,zone) && CorpsArmSystem.PlannedArm(corps) == arm)
                    ready += Math.Floor(corps.strength*PalaceArmySystem.RealShare(corps));
            return (int)Math.Min(int.MaxValue, ready);
        }

        static CorpsData LocalCompany(City city, Arm arm, EeUnitSpec issued = null)
        {
            int zone = city.SeatCell()?.Zone?.Index ?? -1;
            var list = city.Realm.GetOrCreate().corps;
            var existing = list?.FirstOrDefault(c => AtHome(c,city,zone) && c.manual && c.phantom == 0 &&
                CorpsArmSystem.PlannedArm(c) == arm && FormationSystem.AllowsArm(c,arm) &&
                (issued == null || c.ee_equipment != null && c.ee_equipment.Length > (int)issued.Line &&
                    c.ee_equipment[(int)issued.Line] == (int)issued.Id + 1));
            if (existing != null) return existing;
            var company = new CorpsData { kingdom_id=city.Realm.Key, home_city_id=city.Key, legions=1,
                manual=true, arm=(int)arm, zone_id=zone, raised_at=GameClock.Now,
                post=(int)CityPopulationSystem.PostOf(city,CityPopulationSystem.DoctrineOf(city.Realm)) };
            company.formation=FormationSystem.Resolve(city.Realm,company);
            return company;
        }

        static PopGroup Candidate(City city, CorpsData company)
        {
            bool banner = FormationSystem.BannerSource(company);
            string ruling = banner ? BannerSystem.RulingCulture(city.Realm) : null;
            bool Eligible(PopGroup g) => g != null && g.Background >= 1 &&
                SlaverySystem.CanRecruit(g) && BannerSystem.MayRecruit(banner,ruling,g) &&
                EthnicRankSystem.MayRecruit(city.Realm,company,city,g);
            var groups = CityPopulationSystem.Get(city).groups;
            if (groups.Count > 0) return groups.FirstOrDefault(Eligible);
            var opening = PopulationBridge.OpeningCohort(city);
            return Eligible(opening) ? opening : null;
        }

        public static RecruitQuote QuoteRecruit(City city, Arm arm) => QuoteRecruit(city,arm,out _,out _);

        static RecruitQuote QuoteRecruit(City city, Arm arm, out CorpsData company, out PopGroup recruit)
        {
            company = null; recruit = null;
            string reason;
            if (!CurrentCity(city) || !Enabled || !PortedSystems.Enabled) reason = "本城尚未开放野战征募";
            else if (arm != Arm.Archer && !NeedsEquipment(arm)) reason = "此兵种不在本城征募";
            else if ((reason = EquipmentBlocker(city.Realm,arm)).Length == 0)
            {
                company = LocalCompany(city,arm);
                if (company.zone_id < 0 || !FormationSystem.AllowsArm(company,arm)) reason = "本城建制不支持该兵种";
                else if ((recruit = Candidate(city,company)) == null) reason = "本城缺少可征兵员";
            }
            return new RecruitQuote(arm,city,true,reason);
        }

        public static bool TryRecruit(City city, Arm arm)
        {
            if (!CurrentCity(city)) return false;
            lock (city.World.Ledger)
            {
                RecruitQuote quote = QuoteRecruit(city,arm,out CorpsData company,out PopGroup recruit);
                if (!quote.CanRecruit) return false;
                IssueEquipment(city,quote,1,quote.Gold);
                EnrollLocal(city, company, recruit);
                return true;
            }
        }

        // The yard has already selected a researched unit. Issue its local kit and a real resident together.
        internal static bool TrainAtFacility(City city, EeUnitSpec spec, int wood, int food, int stone, int iron, int gold)
        {
            if (!CurrentCity(city) || spec == null || !Enabled || !PortedSystems.Enabled) return false;
            lock (city.World.Ledger)
            {
                var arm = EeUnitCatalog.ToLegacyCorpsArm(spec);
                var company = LocalCompany(city, arm, spec);
                if (company.zone_id < 0 || !FormationSystem.AllowsArm(company, arm)) return false;
                var recruit = Candidate(city, company);
                if (recruit == null || !EeCityWorks.TrySpend(city, wood, food, stone, iron, gold)) return false;
                if (company.id < 0)
                {
                    company.ee_equipment = new int[(int)EeUnitLine.AirStrike + 1];
                    Array.Fill(company.ee_equipment, -1);
                    company.ee_equipment[(int)spec.Line] = (int)spec.Id + 1;
                }
                EnrollLocal(city, company, recruit);
                return true;
            }
        }

        static void EnrollLocal(City city, CorpsData company, PopGroup recruit)
        {
            bool newCompany = company.id < 0;
            if (newCompany)
            {
                company.id = RecordIds.Next();
                company.serial = NextSerial(city.Realm);
            }
            var groups = CityPopulationSystem.Get(city).groups;
            if (groups.Count == 0) groups.Add(recruit);
            CityPopulationSystem.RemoveBackground(recruit,1);
            PopulationBridge.PublishTransfer(city,-1);
            NaturalizationSystem.Drafted(city,1,false);
            LegionPopulationRules.Add(company.population,city.Key,recruit,1);
            CorpsVeterancy.Dilute(company,company.strength,1);
            company.strength += 1;
            company.full = Math.Max(company.full,company.strength);
            if (newCompany)
            {
                Of(city.Realm).Add(company);
                FormationSystem.Ensure(city.Realm,company);
            }
            CityPopulationSystem.InvalidateHouseholdCaches();
            RebuildIndex();
        }

        static bool CompatibleEquipment(CorpsData a, CorpsData b)
        {
            Arm left = CorpsArmSystem.PlannedArm(a), right = CorpsArmSystem.PlannedArm(b);
            return left == right || (!NeedsEquipment(left) && !NeedsEquipment(right));
        }
    }
}
