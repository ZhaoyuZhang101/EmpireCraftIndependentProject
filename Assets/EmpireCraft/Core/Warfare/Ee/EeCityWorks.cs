using System;
using Newtonsoft.Json;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public static partial class CityExtension
    {
        public partial class CityExtraData
        {
            [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
            public EeCityMilitaryProfile ee_facilities;
        }
    }

    public static class EeCityWorks
    {
        // Local, national and camp balances are three views of the same deliveries.
        public static bool TrySpend(City city, int wood, int grain, int stone, int iron, int gold = 0)
            => Stock(city, wood, grain, stone, iron, gold, true);

        public static bool TrySpendPioneerBuilding(City city, int wood) =>
            city != null && city.PioneerMotherRealmId >= 0 && wood > 0 && Stock(city, wood, 0, 0, 0, 0, true, true);

        internal static bool TrySpendRepair(City city,TownReconstruction crew,TownRepairOrder order) =>
            crew!=null && Stock(city,order.Timber,order.Grain,order.Stone,0,0,true,recovery:crew);

        static bool Stock(City city, int wood, int food, int stone, int iron, int gold, bool issue,
            bool pioneerBuilding = false,TownReconstruction recovery=null)
        {
            if (city?.Realm == null || !city.Alive || wood < 0 || food < 0 || stone < 0 || iron < 0 || gold < 0 ||
                !FlatHarvestResources.TryGetExisting(city.World?.Map, out var state)) return false;
            lock (city.World.Ledger)
            {
                if (!state.Cities.TryGetValue(city.Id, out var local) ||
                    !state.Realms.TryGetValue(city.Realm.Id, out var realm)) return false;
                var camp = state.Camp;
                int Common(int a, int b, int c) => Math.Max(0, Math.Min(a, Math.Min(b, c)));
                int reservedWood = pioneerBuilding ? 0 : Math.Min(Math.Max(0, local.Wood), Math.Max(0, city.PioneerTimberReserve));
                if(!pioneerBuilding && (wood>0 || food>0 || stone>0) &&
                    !OverlandEconomyDirector.RepairInvoices(city).CanIssue(local,reservedWood,wood,stone,food,recovery))return false;
                if (Common(local.Wood - reservedWood, realm.Wood, camp.Wood) < wood || Common(local.Stone, realm.Stone, camp.Stone) < stone ||
                    Common(local.Iron, realm.Iron, camp.Iron) < iron || Common(local.Gold, realm.Gold, camp.Gold) < gold) return false;
                int grain = Math.Min(food, Common(local.Grain, realm.Grain, camp.Grain));
                int fish = Math.Min(food - grain, Common(local.Fish, realm.Fish, camp.Fish));
                int meat = Math.Min(food - grain - fish, Common(local.Meat, realm.Meat, camp.Meat));
                int fruit = food - grain - fish - meat;
                if (Common(local.Fruit, realm.Fruit, camp.Fruit) < fruit) return false;
                if (issue) { Debit(local); Debit(realm); Debit(camp); }
                return true;

                void Debit(HarvestStockpile stock)
                {
                    stock.Wood -= wood; stock.Stone -= stone; stock.Iron -= iron; stock.Gold -= gold;
                    stock.Grain -= grain; stock.Fish -= fish; stock.Meat -= meat; stock.Fruit -= fruit;
                }
            }
        }

        static EeUnitLine Line(EeBuildingSlotState slot) => slot.Kind switch
        {
            EeMilitaryBuildingKind.Barracks => EeUnitLine.MeleeInfantry,
            EeMilitaryBuildingKind.ArcheryRange => EeUnitLine.RangedAntiArmor,
            EeMilitaryBuildingKind.StableFactory => EeUnitLine.CavalryArmor,
            EeMilitaryBuildingKind.SiegeFoundry => EeUnitLine.SiegeArtillery,
            EeMilitaryBuildingKind.NavalDockyard => slot.ProducedBatches % 4 == 3 ? EeUnitLine.NavalStrike :
                slot.ProducedBatches % 4 == 1 ? EeUnitLine.NavalCapital : EeUnitLine.NavalEscort,
            _ => slot.ProducedBatches % 3 == 2 ? EeUnitLine.AirStrike : EeUnitLine.AirFighter
        };

        static EeUnitSpec Product(EeBuildingSlotState slot, string culture, int tier)
        {
            if (EeUnitCatalog.TryResolveBestInLine(culture, Line(slot), tier, out var unit, out _)) return unit;
            if (slot.Kind == EeMilitaryBuildingKind.NavalDockyard)
                EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.NavalEscort, tier, out unit, out _);
            else if (slot.Kind == EeMilitaryBuildingKind.Airbase)
                EeUnitCatalog.TryResolveBestInLine(culture, EeUnitLine.AirFighter, tier, out unit, out _);
            return unit;
        }

        internal static void Month(EmpireWorld world, City city, EeCityMilitaryProfile profile, string culture, int era, bool atWar)
        {
            if (profile.LastUpdatedMonth >= world.Month) return;
            profile.LastUpdatedMonth = world.Month;
            profile.IsCoastal = EeCityMilitarySystem.FindPortSeaTile(world, city) >= 0;
            var people = CityPopulationSystem.Get(city).groups;
            double civilians = people.Count == 0 ? city.Population : CityPopulationSystem.GetBackgroundTotal(city);
            // Reserve most hands for food and civilian work; each worker attends only one establishment.
            int workers = Math.Clamp((int)(civilians / 12), 0, 18);
            foreach (var slot in profile.Slots) slot.Workers = 0;
            if (workers == 0) return;
            EeBuildingSlotState project = null;
            foreach (var slot in profile.Slots) if (slot.BuildTarget > 0) { project = slot; break; }
            if (project == null)
            {
                // Establish eligible branches before rebuilding the oldest branch for a new age.
                for (int pass = 0; pass < 2 && project == null; pass++)
                    foreach (var slot in profile.Slots)
                    {
                        if ((slot.Level == 0) != (pass == 0) || slot.Level >= era || !Eligible(slot)) continue;
                        // Facilities introduced in a later epoch first open at their own founding tier.
                        int first = slot.Kind == EeMilitaryBuildingKind.Airbase ? EeUnitCatalog.Get(EeUnitId.BiplaneFighter).EpochTier :
                            slot.Kind == EeMilitaryBuildingKind.SiegeFoundry ? EeUnitCatalog.Get(EeUnitId.BatteringRam).EpochTier : 1;
                        int target = Math.Max(first, slot.Level + 1);
                        if (target > era || Product(slot, culture, target) == null) continue;
                        int kind = (int)slot.Kind;
                        if (!TrySpend(city, 6 + 2 * kind + 2 * target, 0, target >= 2 ? 2 * target : 0,
                            target >= 4 ? target : 0, target >= 7 ? target - 4 : 0)) continue;
                        slot.BuildTarget = target;
                        project = slot;
                        break;
                    }
            }
            if (project != null && Eligible(project) && project.BuildTarget <= era)
            {
                project.Workers = Math.Min(3, workers);
                workers -= project.Workers;
                project.BuildProgress = Math.Min(1, project.BuildProgress + project.Workers / (float)(6 + project.BuildTarget));
                if (project.BuildProgress >= .9999f)
                {
                    project.Level = project.BuildTarget;
                    project.BuildTarget = 0; project.BuildProgress = 0;
                }
            }
            // Rotate the first workshop so a small town can share its remaining hands between branches.
            for (int i = 0; i < profile.Slots.Length && workers > 0; i++)
            {
                var slot = profile.Slots[(world.Month + i) % profile.Slots.Length];
                if (slot.Level == 0 || slot == project || !Eligible(slot)) continue;
                var unit = slot.TrainProgress > 0 ? EeUnitCatalog.Get(slot.ActiveUnit) : Product(slot, culture, slot.Level);
                if (unit == null || !EeUnitCatalog.IsUnlocked(culture, unit)) continue;
                bool ship = unit.Domain == EeDomain.Sea;
                int wood = ship ? 5 + unit.EpochTier : 1 + (slot.Kind == EeMilitaryBuildingKind.SiegeFoundry ? 2 : 0);
                int food = ship ? 3 : 2, iron = unit.EpochTier >= 4 ? (ship ? 3 : 1) : 0;
                int gold = unit.EpochTier >= 7 ? 1 : 0;
                if (!Stock(city, wood, food, 0, iron, gold, false)) continue;
                slot.Workers = Math.Min(workers, atWar ? 3 : 2);
                workers -= slot.Workers;
                slot.ActiveUnit = unit.Id;
                slot.TrainProgress = Math.Min(1, slot.TrainProgress + slot.Workers / (ship ? 6f : 4f));
                if (slot.TrainProgress < .9999f) continue;
                bool trained = ship ? Launch(city, unit, wood, food, iron, gold) :
                    CorpsSystem.TrainAtFacility(city, unit, wood, food, 0, iron, gold);
                if (trained) { slot.ProducedBatches++; slot.TrainProgress = 0; }
            }

            bool Eligible(EeBuildingSlotState slot)
            {
                bool seat = city.IsCapital();
                return slot.Kind switch
                {
                    EeMilitaryBuildingKind.ArcheryRange => seat || civilians >= 100 || atWar,
                    EeMilitaryBuildingKind.StableFactory => seat || civilians >= 180 || atWar,
                    EeMilitaryBuildingKind.SiegeFoundry => seat || civilians >= 260 || atWar,
                    EeMilitaryBuildingKind.NavalDockyard => profile.IsCoastal && CityGatheringSites.HasDock(city),
                    EeMilitaryBuildingKind.Airbase => (seat || civilians >= 500) && EeUnitCatalog.IsUnlocked(culture, EeUnitCatalog.Get(EeUnitId.BiplaneFighter)),
                    _ => true
                };
            }
        }

        static bool Launch(City city, EeUnitSpec unit, int wood, int food, int iron, int gold)
        {
            int sea = EeCityMilitarySystem.FindPortSeaTile(city.World, city);
            if (sea < 0) return false;
            var realm = city.Realm;
            var fleets = NavySystem.Of(realm);
            FleetData fleet = null;
            foreach (var existing in fleets)
                if (existing != null && existing.home_city_id == city.Key &&
                    (existing.warships == 0 || EeCityMilitarySystem.GetFleetSeaTile(city.World, realm, existing) == sea))
                { fleet = existing; break; }
            if (!TrySpend(city, wood, food, 0, iron, gold)) return false;
            if (fleet == null)
            {
                fleet = new FleetData { id = RecordIds.Next(), serial = ++realm.GetOrCreate().fleet_serial,
                    kingdom_id = realm.Key, home_city_id = city.Key, zone_id = sea };
                fleets.Add(fleet);
            }
            if (fleet.warships == 0) fleet.zone_id = sea;
            EeCityMilitarySystem.RegisterCommissionedHull(fleet, unit, realm);
            return true;
        }
    }
}
