using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public sealed class PioneerExpedition
    {
        public int SourceCityId, RealmId, DepartureMonth, TravelMonths, Population;
        public int Timber { get; internal set; }
        public int[] Route;
        public int DestinationTile => Route[Route.Length - 1];
        internal readonly List<PopGroup> Families = new List<PopGroup>();

        public double RoutePosition(double mapMonth) =>
            Math.Clamp((mapMonth - DepartureMonth) / TravelMonths, 0d, 1d) * (Route.Length - 1);
    }

    // Local overland expansion. StateSettlementSystem still owns state-funded,
    // emergency and overseas projects. A traveling party holds its own census.
    public static class PioneerSettlementSystem
    {
        const int EarlyPopulation = 1200, LaterPopulation = 3000;
        const int EarlyInterval = 24, LaterIntervalMultiplier = 4;
        const int MaxSurveysPerMonth = 8;
        internal const int MinTravelers = 60, MaxTravelers = 180;
        public const int FoundingTimber = 6;

        public static void Month(EmpireWorld world)
        {
            bool expansion = WorldLaws.KingdomExpansion.IsEnabled() && !WorldLaws.FixedSettlements.IsEnabled();
            for (int i = world.Pioneers.Count - 1; i >= 0; i--)
                Advance(world, i, expansion);
            if (world.Month < 1 || !expansion) return;
            if (!CityTerritoryProtection.BordersFixed) PioneerFrontier.AdvanceMonth(world);
            if (!CityPopulationSystem.AbstractPopulationEnabled) return;

            // Every city gets its own calendar slot. Large worlds stretch the
            // cycle instead of spending a frame testing all their frontiers.
            const int citiesPerCycle = EarlyInterval * MaxSurveysPerMonth;
            int cityCount = world.Cities.Count;
            int interval = EarlyInterval * Math.Max(1, (cityCount + citiesPerCycle - 1) / citiesPerCycle);
            int month = world.Month - 1;
            for (int id = month % interval; id < cityCount; id += interval)
            {
                var city = world.Cities[id];
                var realm = city.Realm;
                if (!city.Alive || realm == null || !realm.Alive || realm.IsWild ||
                    city.GetOrCreate(true)?.OccupiedStatus?.Count > 0 || city.HasPioneerFrontier || HasParty(world, city.Id)) continue;
                string culture = TechnologySystem.GetCultureOf(realm);
                int era = string.IsNullOrEmpty(culture) ? 1 : Math.Max(1, TechnologySystem.GetEraTier(culture));
                int laterInterval = interval * LaterIntervalMultiplier;
                if (era > 6 || (era > 4 && month % laterInterval != id % laterInterval)) continue;
                if (CityPopulationSystem.GetTotal(city) < (era <= 4 ? EarlyPopulation : LaterPopulation)) continue;
                if (!FlatHarvestResources.TryGetExisting(world.Map, out var timber) ||
                    !timber.Cities.TryGetValue(city.Id, out var store) || store.Wood < FoundingTimber) continue;
                var groups = CityPopulationSystem.Get(city).groups;
                long available = 0;
                foreach (var group in groups) available += EligiblePeople(group);
                int travelers = (int)Math.Min(MaxTravelers, available / 10);
                if (travelers < MinTravelers) continue;
                int[] route;
                bool ready = world.Map.NaturalProvinces == null
                    ? PioneerLand.TryPlan(world,city,out route)
                    : ProvinceSettlementSystem.TryFrontierPlot(world,city,out route);
                if (ready)
                    Depart(world, city, route, groups, travelers, available);
            }
        }

        internal static bool CanSendCounty(City city) =>
            CityPopulationSystem.AbstractPopulationEnabled && WorldLaws.KingdomExpansion.IsEnabled() &&
            !CityTerritoryProtection.BordersLocked && !HasParty(city.World,city.Id) &&
            FlatHarvestResources.TryGetExisting(city.World.Map,out var timber) &&
            timber.Cities.TryGetValue(city.Id,out var store) && store.Wood>=FoundingTimber;

        internal static void SendCounty(City city,int[] route)
        {
            if(route==null || !CanSendCounty(city))return;
            var groups=CityPopulationSystem.Get(city).groups;
            long available=0;
            foreach(var group in groups)available+=EligiblePeople(group);
            if(available<450)return;
            int travelers=(int)Math.Clamp(available/10,MinTravelers,MaxTravelers);
            Depart(city.World,city,route,groups,travelers,available);
        }

        static bool HasParty(EmpireWorld world, int sourceId)
        {
            for (int i = 0; i < world.Pioneers.Count; i++)
                if (world.Pioneers[i].SourceCityId == sourceId) return true;
            return false;
        }

        static int EligiblePeople(PopGroup group)
        {
            if (group == null || group.social_class is SocialClass.Army or SocialClass.Officer or SocialClass.Slave)
                return 0;
            return (int)Math.Min(int.MaxValue, Math.Floor((double)group.Background));
        }

        static void Depart(EmpireWorld world, City city, int[] route, List<PopGroup> groups, int travelers, long available)
        {
            if (!EeCityWorks.TrySpend(city, FoundingTimber, 0, 0, 0)) return;
            var party = new PioneerExpedition
            {
                SourceCityId = city.Id, RealmId = city.Realm.Id, Route = route, DepartureMonth = world.Month,
                TravelMonths = Math.Max(2, (route.Length - 1 + 2) / 3), Population = travelers, Timber = FoundingTimber
            };
            // Apportion whole residents proportionally. Preserve each traveling
            // cohort's class, species, culture and ideology until it settles.
            PopulationParallelSystem.Discard(city);
            long eligible = 0;
            int assigned = 0;
            foreach (var group in groups)
            {
                eligible += EligiblePeople(group);
                int cumulative = (int)(eligible * travelers / available);
                int take = cumulative - assigned;
                if (take == 0) continue;
                CityPopulationSystem.RemoveBackground(group, take);
                party.Families.Add(new PopGroup { social_class = group.social_class, culture = group.culture,
                    species = group.species, ideology = group.ideology, size = take });
                assigned = cumulative;
            }
            PopulationBridge.PublishTransfer(city, -travelers);
            CityPopulationSystem.InvalidateHouseholdCaches();
            world.AddPioneer(party);
        }

        static void Advance(EmpireWorld world, int index, bool expansion)
        {
            var party = world.Pioneers[index];
            var source = world.CityByKey(party.SourceCityId);
            var mother = world.RealmByKey(party.RealmId);
            bool traveling = expansion && mother != null && source != null && source.Realm == mother &&
                (world.TileCity[party.DestinationTile] < 0 || world.Map.NaturalProvinces!=null &&
                    world.TileCity[party.DestinationTile]==source.Id) && CurrentLegOpen(world, party);
            bool released = false;
            bool provincial = world.Map.NaturalProvinces != null;
            if (provincial && traveling && (CityTerritoryProtection.BordersLocked || source.HasOccupiedZones() ||
                mother.HasEnemies())) traveling = false;
            if (traveling)
            {
                if (world.Month - party.DepartureMonth < party.TravelMonths) return;
                if (provincial)
                {
                    // Revalidate against today's land and release only this
                    // party's reservation. A failed claim refunds the cohort.
                    world.RemovePioneer(index);
                    released = true;
                    if (SettleProvince(world,source,party)) return;
                }
                else if (PioneerLand.ValidDestination(world, party.DestinationTile, party.SourceCityId))
                {
                    string culture = CultureService.GetMainCulture(source, initialize: false);
                    string name = Names.Place(world, party.DestinationTile, Names.PeopleOf(source));
                    var city = WorldOps.FoundCity(world, party.DestinationTile, mother, name, initialPopulation: 0);
                    city.PioneerMotherRealmId = mother.Id;
                    city.PioneerTimberBalance = party.Timber;
                    Deposit(city, party);
                    PioneerFrontier.Start(world, city, source.Id, world.Month);
                    world.RemovePioneer(index);
                    city.SetCulture(source.Culture ?? mother.Culture);
                    city.SetReligion(source.Religion ?? mother.Religion);
                    CityPopulationSystem.Get(city).spontaneous_settlement = true;
                    CultureService.SetCityMainCulture(city, culture);
                    return;
                }
            }
            // A captured source cannot found on behalf of its conqueror. If it
            // falls, its families can still return to a surviving mother-country city.
            var refuge = source != null && source.Realm == mother ? source : mother?.Capital ?? source;
            if (refuge == null || !refuge.Alive || refuge.Realm == null)
                refuge = world.Cities.Find(city => city.Alive && city.Realm != null);
            if (refuge == null) return; // keep the cohort in the save until it has somewhere to live
            Deposit(refuge, party);
            ReturnTimber(refuge, party.Timber);
            if (!released) world.RemovePioneer(index);
        }

        static bool SettleProvince(EmpireWorld world,City source,PioneerExpedition party)
        {
            var map=world.Map;
            int tile=party.DestinationTile;
            bool county=world.TileCity[tile]==source.Id;
            if (party.Timber<FoundingTimber ||
                ProvinceSettlementSystem.SlotsUsed(source)>=ProvinceSettlementSystem.DependencyLimit ||
                !county && (!CityExpansionPatch.CanExtendProvince(source) || !WorldOps.CanClaim(world,source,tile) ||
                    !EmpireBootstrap.CanSupportSettlement(world,tile) || map.Buildings[tile]!=Structure.None) ||
                map.Water[tile]!=WaterKind.Land || !world.Settleable(tile) ||
                RuralSettlementSystem.At(tile%map.Width,tile/map.Width)!=null ||
                !(county ? new SettlementSpacing.VillageSurvey(world).Hamlet(tile) :
                    SettlementSpacing.Village(world,tile,SubordinateSettlementStage.Hamlet,source.Id)))return false;
            int province=map.NaturalProvinces.ProvinceAt(tile);
            for(int i=0;i<party.Route.Length;i++)
            {
                int at=party.Route[i];
                if ((world.TileCity[at]!=source.Id && (county || world.TileCity[at]>=0 || map.NaturalProvinces.ProvinceAt(at)!=province)) ||
                    !CanPass(world,party,at) ||
                    i>0 && !SettlementGround.RoadEdge(map,party.Route[i-1],at))return false;
            }
            if(!county)WorldOps.ClaimTile(world,source,tile);
            var settlement=ProvinceSettlementSystem.FoundSubordinateInCapital(world,source,tile,out _,
                supplyFromCapital:false);
            if (settlement==null) return false;
            // The first house consumes the six logs issued on departure,
            // without a second draw on the mother city's warehouse.
            settlement.settled_migrants=party.Population;
            settlement.founding_families=party.Families;
            ProvinceSettlementSystem.RecordFounding(source);
            return true;
        }

        public static bool TryIssueFoundingTimber(City city)
        {
            if (city?.World == null || !city.Alive || city.PioneerMotherRealmId < 0) return false;
            lock (city.World.Ledger)
            {
                if (city.PioneerTimberBalance < 0) return true;
                // A legacy party or a town rebuilding a demolished cottage covers its shortfall locally.
                int missing = FoundingTimber - city.PioneerTimberBalance;
                if (missing > 0 && !EeCityWorks.TrySpendPioneerBuilding(city, missing)) return false;
                city.PioneerTimberBalance = -1;
                return true;
            }
        }

        public static void DiscardFoundingTimberReceipt(City city)
        {
            if (city?.World == null || city.PioneerMotherRealmId < 0) return;
            lock (city.World.Ledger)
            {
                // Demolition retires the receipt for that house. Timber still waiting in the yard stays there.
                if (city.PioneerTimberBalance < 0) city.PioneerTimberBalance = 0;
            }
        }

        internal static void ReturnTimber(City city, int amount)
        {
            if (amount <= 0) return;
            var state = FlatHarvestResources.Of(city.World.Map);
            lock (city.World.Ledger)
            {
                var local = state.CityStock(city.Id);
                var realm = state.RealmStock(city.Realm.Id);
                int credit = Math.Min(amount, int.MaxValue - Math.Max(local.Wood, Math.Max(realm.Wood, state.Camp.Wood)));
                local.Wood += credit;
                realm.Wood += credit;
                state.Camp.Wood += credit;
            }
        }

        static bool CanPass(EmpireWorld world,PioneerExpedition party,int tile)
        {
            var map=world.Map;
            if(map.NaturalProvinces!=null && world.TileCity[party.DestinationTile]==party.SourceCityId)
                return world.TileCity[tile]==party.SourceCityId &&
                    (map.Habitable(tile) || map.Buildings[tile]==Structure.Bridge) && SettlementGround.RoadTile(map,tile);
            return PioneerLand.CanTraverse(world,tile,party.RealmId);
        }

        static bool CurrentLegOpen(EmpireWorld world, PioneerExpedition party)
        {
            int from = (int)Math.Floor(party.RoutePosition(world.Month - 1d));
            int to = (int)Math.Ceiling(party.RoutePosition(world.Month));
            if (!CanPass(world, party, party.Route[from])) return false;
            for (int i = from + 1; i <= to; i++)
                if (!CanPass(world, party, party.Route[i]) ||
                    !SettlementGround.RoadEdge(world.Map, party.Route[i - 1], party.Route[i])) return false;
            return true;
        }

        static void Deposit(City city, PioneerExpedition party)
        {
            PopulationParallelSystem.Discard(city);
            foreach (var group in party.Families)
                CityPopulationSystem.AddBackground(city, group.social_class, group.culture, group.species, group.ideology, group.size);
            PopulationBridge.PublishTransfer(city, party.Population);
            CityPopulationSystem.InvalidateHouseholdCaches();
        }
    }
}
