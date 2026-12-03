#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class RoadEconomyAndLabelsValidation
    {
        const string TradeSlotFlag = "RoadEconVal.TradeSlot";
        static EmpireWorld savedWorld;
        static OverlandDispatch savedTrip;
        static int[] savedStocks;

        public static void RunTradeSlot()
        {
            SessionState.SetBool(TradeSlotFlag, true);
            Run();
        }

        static void CheckTradeSlot(string directory, FlatWorldApp app, TownCivilizationDemo towns, EmpireWorld world)
        {
            if (!ReferenceEquals(towns.Empire, world)) return;
            if (stage == 0)
            {
                app.SetFieldSaveTestPause(true);
                var sellers = world.LiveRealms.Select(r => r.Capital).Where(city => city?.Alive == true &&
                    !OverlandEconomyDirector.IsCityUnderAttack(world, city)).ToArray();
                var seller = sellers[0];
                var buyer = sellers.First(city => city.Realm != seller.Realm && !city.Realm.IsAtWarWith(seller.Realm));
                FlatHarvestResources.StoreCargo(world.Map, seller.Realm.Id, seller.Id, new TownCargo { Iron = 4000 });
                FlatHarvestResources.StoreCargo(world.Map, buyer.Realm.Id, buyer.Id, new TownCargo { Fish = 3000 });
                savedTrip = OverlandEconomyDirector.TryCreateDemandDispatch(world,
                    seller.Id, false, seller.Name, seller.Id, seller.Realm.Name, seller.Culture?.Family,
                    buyer.Id, false, buyer.Name, buyer.Id, buyer.Realm.Name, buyer.Culture?.Family, 16);
                if (savedTrip == null || savedTrip.OutboundCargo.Iron <= 0 || savedTrip.DesiredBuyType != OverlandCargoType.Fish)
                    throw new InvalidOperationException("The funded cross-border shipment did not depart with iron for fish");
                OverlandEconomyDirector.TickDispatch(world, savedTrip, 2, 1);
            }
            else
            {
                if (ReferenceEquals(savedWorld, world)) return;
                var trip = world.OverlandDispatches.Single(d => d.Id == savedTrip.Id);
                Check(EmpireCoreDriver.Instance.Restored && trip.Progress == savedTrip.Progress && trip.Phase == savedTrip.Phase &&
                    trip.CargoRealmId == savedTrip.CargoRealmId && trip.FromSiteKey == savedTrip.FromSiteKey && trip.ToSiteKey == savedTrip.ToSiteKey &&
                    trip.OutboundCargo.Equals(savedTrip.OutboundCargo) && trip.ReturnCargo.Equals(savedTrip.ReturnCargo) &&
                    savedStocks.SequenceEqual(TradeStocks(world, trip)), "WriteSlot and LoadSlot restored " + trip.Phase + " cargo, travel, and three warehouse ledgers");
                savedTrip = trip;
                if (stage == 1)
                {
                    int iron = trip.OutboundCargo.Iron;
                    OverlandEconomyDirector.TickDispatch(world, trip, 30, 1);
                    OverlandEconomyDirector.TickDispatch(world, trip, 2, 1);
                    var balances = TradeStocks(world, trip);
                    Check(trip.ReturnCargo.Fish > 0 && trip.DestinationSettled && balances[1] == savedStocks[1] + iron &&
                        balances[3] == savedStocks[3] + iron && balances[4] == savedStocks[4], "loaded iron reached the buyer once and fish left for the return leg");
                }
                else
                {
                    int fish = trip.ReturnCargo.Fish;
                    OverlandEconomyDirector.TickDispatch(world, trip, 30, 1);
                    OverlandEconomyDirector.TickDispatch(world, trip, 30, 1);
                    var balances = TradeStocks(world, trip);
                    Check(trip.IsFinished && !world.OverlandDispatches.Contains(trip) && balances[5] == savedStocks[5] + fish &&
                        balances[7] == savedStocks[7] + fish && balances[8] == savedStocks[8] - fish &&
                        balances[4] == savedStocks[4] && balances[9] == savedStocks[9], "fish returned once after the second slot reload and both global balances held");
                    Finish(directory, failures == 0 && unityErrors == 0 ? 0 : 1);
                    return;
                }
            }
            savedWorld = world;
            savedStocks = TradeStocks(world, savedTrip);
            stage++;
            app.RoundTripValidationSlot(directory, "在途货运回归");
        }

        static int[] TradeStocks(EmpireWorld world, OverlandDispatch trip)
        {
            var stock = FlatHarvestResources.Of(world.Map);
            var from = stock.CityStock(trip.FromStockCityId);
            var to = stock.CityStock(trip.ToStockCityId);
            var exporter = stock.RealmStock(world.Cities[trip.FromCityId].Realm.Id);
            var importer = stock.RealmStock(world.Cities[trip.ToCityId].Realm.Id);
            return new[] {from.Iron, to.Iron, exporter.Iron, importer.Iron, stock.Camp.Iron,
                from.Fish, to.Fish, exporter.Fish, importer.Fish, stock.Camp.Fish};
        }
    }

    public sealed partial class FlatWorldApp
    {
        public void RoundTripValidationSlot(string directory, string name)
        {
            string path = NewSlotPath(directory, false);
            string error = WriteSlot(name, false, path);
            if (error != null) throw new InvalidOperationException(error);
            var slot = new Slot { dir = path, meta = JsonUtility.FromJson<SlotMeta>(File.ReadAllText(Path.Combine(path, "meta.json"))) };
            LoadSlot(slot);
        }
    }
}
#endif
