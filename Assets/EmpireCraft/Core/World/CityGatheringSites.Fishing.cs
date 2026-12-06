using System;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public static partial class CityGatheringSites
    {
        const int DockTimber = 12, BoatTimber = 8;
        const double VoyageLength = 6, FishingDay = 2, CatchDay = 3;

        public static bool HasDock(City city) => FleetAt(city, out _, out _);

        internal static bool TryGetOceanBerth(City city, out Cell berth)
        {
            berth = null;
            if (!FleetAt(city, out var fleet, out _) || !FlatSeaNavigation.IsMarineCell(city.World.Map, fleet.WaterTile)) return false;
            berth = city.World.CellAt(fleet.WaterTile);
            return true;
        }

        static bool FleetAt(City city, out FishingFleet fleet, out GatheringSite site)
        {
            fleet = null; site = default;
            return city?.World != null && FlatHarvestResources.TryGetExisting(city.World.Map, out var stores) &&
                stores.FishingFleets.TryGetValue(city.Id,out fleet) && TryFind(city,GatheringKind.Fish,out site) &&
                fleet.DockTile == site.Tile && fleet.WaterTile == site.WaterTile;
        }

        public static bool TryGetFishingBoat(City city, out FishingBoatView boat) => FishingBoatAt(city,-1,out boat);

        static bool FishingBoatAt(City city,double day,out FishingBoatView boat)
        {
            boat = default;
            if (!FleetAt(city,out var fleet,out var site) || !fleet.HasBoat) return false;
            double t = fleet.VoyageDays;
            if (day>fleet.LastDay && !OverlandEconomyDirector.IsCityUnderAttack(city.World,city))
            {
                double projected=t+Math.Min(1,day-fleet.LastDay);
                t=Math.Min(t<CatchDay?CatchDay-.000001:VoyageLength,projected);
            }
            var phase = t == 0 ? BoatPhase.Docked : t < FishingDay ? BoatPhase.Outbound : t < CatchDay ? BoatPhase.Fishing : BoatPhase.Returning;
            double distance = t < FishingDay ? t/FishingDay : t < CatchDay ? 1 : (VoyageLength-t)/(VoyageLength-CatchDay);
            boat = new FishingBoatView(InterpolateLongitude(site.BerthLongitude,site.WaterLongitude,distance),
                site.BerthLatitude + (site.WaterLatitude-site.BerthLatitude)*distance,fleet.Cargo,phase);
            return true;
        }

        public static void AdvanceFishing(City city, double day, bool blockaded)
        {
            if (city?.World == null || !city.Alive || (double.IsNaN(day) || double.IsInfinity(day)) || day < 0) return;
            var map = city.World.Map;
            if (!TryFind(city,GatheringKind.Fish,out var site)) return;
            var state = FlatHarvestResources.Of(map);
            bool worked = !blockaded && city.Population >= 1 && city.Realm?.Alive == true;
            if (!state.FishingFleets.TryGetValue(city.Id,out var fleet) || fleet.DockTile != site.Tile || fleet.WaterTile != site.WaterTile)
            {
                if (worked && EeCityWorks.TrySpend(city,DockTimber,0,0,0))
                    state.FishingFleets[city.Id] = new FishingFleet { DockTile = site.Tile, WaterTile = site.WaterTile, LastDay = day };
                return;
            }
            double elapsed = day - fleet.LastDay;
            if (elapsed <= 0) return;
            if (!worked)
            { fleet.LastDay = day; return; }
            if (!fleet.HasBoat)
            {
                if (elapsed >= 1 && EeCityWorks.TrySpend(city,BoatTimber,0,0,0)) { fleet.HasBoat = true; fleet.LastDay = day; }
                return;
            }
            fleet.LastDay = day;
            int catchSize = Math.Clamp((int)(city.Population/600)+3, 3, 8);
            double progress = fleet.VoyageDays + elapsed;
            double trips = Math.Floor(progress / VoyageLength);
            double t = progress % VoyageLength;
            if (trips >= 1)
            {
                int delivered = fleet.Cargo;
                // A saved returning boat already owns its catch. Other completed
                // voyages share the real water tile's remaining fishing allowance.
                double catches = trips - (fleet.VoyageDays >= CatchDay ? 1 : 0);
                delivered += TakeFish((int)Math.Min(int.MaxValue - delivered,catches*catchSize));
                if (delivered > 0) FlatHarvestResources.StoreCargo(map,city.Realm.Id,city.Id,new TownCargo { Fish = delivered });
                fleet.Cargo = 0;
            }
            if (t >= CatchDay && (trips >= 1 || fleet.VoyageDays < CatchDay)) fleet.Cargo = TakeFish(catchSize);
            fleet.VoyageDays = t;

            int TakeFish(int wanted)
            {
                if (wanted <= 0) return 0;
                var shift = ShiftFor(city,site.WaterTile,(int)(day/EmpireRunner.DaysPerMonth));
                int capacity = 32 + (int)(FMath.Hash((uint)site.WaterTile) % 17);
                int take = Math.Min(wanted,Math.Max(0,capacity-shift.Fish));
                shift.Fish += take;
                return take;
            }
        }
    }
}
