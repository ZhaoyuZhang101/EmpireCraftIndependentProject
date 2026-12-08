using System;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    public static void EeCityFacilities()
    {
        checks = 0;
        GameData.Folder = DataFolder();
        RuleData.Load(); WorldLaws.Reset(); PortedSystems.Reset(); PortedSystems.Enabled = true;
        var map = FlatGenerator.Generate(128, 64, "EE-CITY-WORKS", TerrainPreset.Continents, default);
        CheckFacilityTrade(map);
        var w = Start(map);
        w.Activate();
        var city = w.LiveRealms[0].Capital;
        var profile = EeCityMilitarySystem.GetOrSyncCityProfile(w, city);
        Check(profile.Slots.All(s => s.Level == 0 && s.BuildProgress == 0),
            "reading an unprovisioned city must not found six military establishments");
        EeCityMilitarySystem.Month(w);
        Check(profile.Slots.All(s => s.Level == 0 && s.BuildProgress == 0 && s.TrainProgress == 0),
            "empty warehouses cannot construct or train");
        var realm = city.Realm;
        var stock = FlatHarvestResources.Of(w.Map);
        var local = stock.CityStock(city.Id);
        CheckFacilityStock(city, stock);
        void Supply(TownCargo cargo) => FlatHarvestResources.StoreCargo(w.Map, realm.Id, city.Id, cargo);
        void Month() { w.Month++; EeCityMilitarySystem.Month(w); }
        var barracks = profile.Slot(EeMilitaryBuildingKind.Barracks);
        var tiny = new CorpsData { home_city_id = city.Key, kingdom_id = realm.Key, strength = 3 };
        var levy = EeCityMilitarySystem.BuildLandForceRoster(w, realm, tiny, 300);
        Check(levy.Sum(row => row.Count) == 3 && levy.All(row => row.Spec.Id == EeUnitId.Clubman),
            "three unenrolled specialists cannot create a sixty-person combined arms force");
        Supply(new TownCargo { Wood = 8 });
        Month();
        Check(barracks.Level == 0 && barracks.BuildTarget == 1 && barracks.BuildProgress > 0 && barracks.Workers > 0 &&
            local.Wood == 0 && stock.RealmStock(realm.Id).Wood == 0 && stock.Camp.Wood == 0,
            "founding a barracks reserves real timber and occupies a local crew before opening");
        float progress = barracks.BuildProgress;
        EeCityMilitarySystem.Month(w);
        Check(barracks.BuildProgress == progress && local.Wood == 0, "the same month cannot consume labour or stock twice");

        byte[] empireBytes = EmpireSave.Encode(w);
        var mapAgain = FlatSave.Decode(FlatSave.Encode(w.Map)); FlatTerrainAnalysis.Build(mapAgain,default,false);
        var loaded = EmpireSave.Decode(empireBytes, mapAgain); loaded.Activate();
        city = loaded.Cities[city.Id]; w = loaded; realm = city.Realm; stock = FlatHarvestResources.Of(mapAgain); local = stock.CityStock(city.Id);
        profile = EeCityMilitarySystem.GetOrSyncCityProfile(w, city);
        barracks = profile.Slot(EeMilitaryBuildingKind.Barracks);
        EeCityMilitarySystem.Month(w);
        Check(barracks.BuildProgress == progress && barracks.BuildTarget == 1 && local.Wood == 0,
            "paid project, construction crew and monthly guard survive the real save and load");
        for (int i = 0; i < 8 && barracks.Level == 0; i++) Month();
        Check(barracks.Level == 1 && barracks.BuildTarget == 0 && barracks.ProducedBatches == 0,
            "a staffed, fully paid building opens after its work is performed");
        double before = city.Population;
        Supply(new TownCargo { Wood = 1, Fish = 2 });
        for (int i = 0; i < 9 && barracks.ProducedBatches == 0; i++) Month();
        var trained = CorpsSystem.Of(realm).SingleOrDefault(c => c.home_city_id == city.Key && c.manual && c.strength == 1);
        Check(barracks.ProducedBatches == 1 && trained != null && city.Population == before - 1 &&
            LegionPopulationRules.Total(trained.population) == 1 && local.Fish == 0 && local.Wood == 0,
            $"training must outfit one real home recruit and consume the issued local food (made {barracks.ProducedBatches}, pop {city.Population}/{before})");
        for (int i = 0; i < 6; i++) Month();
        Check(barracks.ProducedBatches == 1 && trained.strength == 1 && barracks.TrainProgress == 0,
            "an empty barracks cannot manufacture a second person");
        var census = CityPopulationSystem.Get(city);
        var group = census.groups.First(g => g.Background >= 1);
        var savedClass = group.social_class;
        foreach (var residentGroup in census.groups) residentGroup.social_class = SocialClass.Slave;
        Supply(new TownCargo { Wood = 1, Grain = 2 });
        for (int i = 0; i < 4; i++) Month();
        Check(local.Grain == 2 && local.Wood == 1 && trained.strength == 1 && barracks.ProducedBatches == 1,
            "an ineligible workforce cannot consume training kits when the muster fails");
        group.social_class = savedClass;

        var technology = EeUnitCatalog.Technology;
        try
        {
            EeUnitCatalog.Technology = new FacilityTechnology();
            Supply(new TownCargo { Wood = 500, Stone = 100, Grain = 100, Iron = 80, Gold = 30 });
            bool sawUpgrade = false;
            for (int i = 0; i < 30 && barracks.Level == 1; i++) { Month(); sawUpgrade |= barracks.BuildTarget == 2; }
            Check(sawUpgrade && barracks.Level == 2, "later technology requires another paid project and advances one tier");
            Check(profile.Slot(EeMilitaryBuildingKind.Airbase).Level == 0, "airfields require the aviation era and its research");
            var dedicated = EeCityMilitarySystem.BuildLandForceRoster(w, realm, trained, 100);
            Check(dedicated.Count == 1 && dedicated[0].Spec.Id == EeUnitId.Clubman &&
                dedicated[0].Count == (int)trained.strength, "a trained company retains its own issued design after a barracks upgrade");

            City port = w.Cities.FirstOrDefault(c => c.Alive && c.Realm?.Alive == true && CityGatheringSites.TryFind(c, GatheringKind.Fish, out _));
            Check(port != null, "campaign fixture has a real surveyed shoreline");
            FlatHarvestResources.StoreCargo(w.Map,port.Realm.Id,port.Id,new TownCargo { Wood=1000, Grain=500, Stone=200, Iron=100, Gold=40 });
            CityGatheringSites.AdvanceFishing(port, w.Map.Day + 1, false);
            Check(CityGatheringSites.HasDock(port) && CityGatheringSites.TryFind(port,GatheringKind.Fish,out var berth) &&
                EeCityMilitarySystem.FindPortSeaTile(w,port)==berth.WaterTile, "a paid fishing pier supplies its surveyed berth to military shipping");
            var portProfile = EeCityMilitarySystem.GetOrSyncCityProfile(w, port);
            var naval = portProfile.Slot(EeMilitaryBuildingKind.NavalDockyard);
            for(int i=0; i<80 && naval.ProducedBatches==0; i++) Month();
            var fleets = NavySystem.Of(port.Realm).Where(f => f.home_city_id==port.Key && f.warships>0).ToList();
            Check(naval.ProducedBatches == 1 && fleets.Sum(f=>f.warships) == 1 && fleets.All(f=>f.id>=0 && EeCityMilitarySystem.IsSeaTile(w.Map,f.zone_id)),
                $"the staffed military yard launches exactly one real registered hull (tier {naval.Level}, batches {naval.ProducedBatches}, fleets {fleets.Count})");
        }
        finally { EeUnitCatalog.Technology = technology; }
        CheckFacilityPlans();
        Console.WriteLine("PASS campaign city facilities (" + checks + " checks)");
    }

    static void CheckFacilityTrade(WorldData map)
    {
        var cases = new (TownCargo supply, Func<HarvestStockpile,int> count)[]
        {
            (new TownCargo { Fish = 36 }, s => s.Fish), (new TownCargo { Stone = 36 }, s => s.Stone),
            (new TownCargo { Iron = 36 }, s => s.Iron), (new TownCargo { Gold = 36 }, s => s.Gold)
        };
        foreach (var (goods, count) in cases)
        {
            var world = Start(map);
            City seller = world.LiveRealms[0].Capital, buyer = world.LiveRealms[1].Capital;
            var stocks = FlatHarvestResources.Of(world.Map);
            FlatHarvestResources.StoreCargo(world.Map, seller.Realm.Id, seller.Id, goods);
            FlatHarvestResources.StoreCargo(world.Map, buyer.Realm.Id, buyer.Id, new TownCargo { Grain = 30 });
            var sale = stocks.CityStock(seller.Id); var purchase = stocks.CityStock(buyer.Id);
            var exporter = stocks.RealmStock(seller.Realm.Id); var importer = stocks.RealmStock(buyer.Realm.Id);
            OverlandDispatch Depart() => OverlandEconomyDirector.TryCreateDemandDispatch(world,
                seller.Id, false, seller.Name, seller.Id, seller.Realm.Name, "Huaxia",
                buyer.Id, false, buyer.Name, buyer.Id, buyer.Realm.Name, "Huaxia", 16f);
            var trip = Depart();
            Check(trip?.Kind == OverlandDispatchKind.InterCityCaravan && trip.FromCityId == seller.Id &&
                trip.OutboundCargo.TotalUnits == 36 - count(sale) && count(sale) < 36 && count(purchase) == 0,
                "a fish or mineral surplus must leave the producing warehouse as real trade cargo");
            OverlandEconomyDirector.AbortForSiegeBlockade(world, trip);
            OverlandEconomyDirector.AbortForSiegeBlockade(world, trip);
            Check(count(sale) == 36 && count(exporter) == 36 && count(purchase) == 0 && count(stocks.Camp) == 36,
                "recalling an intercepted shipment twice returns the goods once");
            trip = Depart();
            int sent = trip.OutboundCargo.TotalUnits;
            byte[] atDeparture = EmpireSave.Encode(world);
            OverlandEconomyDirector.TickDispatch(world, trip, 2, 1);
            Check(!atDeparture.SequenceEqual(EmpireSave.Encode(world)),
                "a normal core save records a caravan's progress while its cargo is between warehouses");
            Check(EmpireSave.Decode(EmpireSave.Encode(world, 11), world.Map).OverlandDispatches.Count == 0,
                "older core layouts open with no road parties");
            void ReloadLeg()
            {
                var before = trip;
                byte[] coreBytes = EmpireSave.Encode(world);
                byte[] terrainBytes = FlatSave.Encode(world.Map);
                var restoredMap = FlatSave.Decode(terrainBytes);
                if (restoredMap.Facts == null) FlatTerrainAnalysis.Build(restoredMap, default, false);
                world = EmpireSave.Decode(coreBytes, restoredMap);
                Check(EmpireSave.Encode(world).SequenceEqual(coreBytes) && FlatSave.Encode(restoredMap).SequenceEqual(terrainBytes),
                    "the two slot files round trip before play advances");
                world.Activate();
                seller = world.Cities[seller.Id]; buyer = world.Cities[buyer.Id];
                stocks = FlatHarvestResources.Of(restoredMap);
                sale = stocks.CityStock(seller.Id); purchase = stocks.CityStock(buyer.Id);
                exporter = stocks.RealmStock(seller.Realm.Id); importer = stocks.RealmStock(buyer.Realm.Id);
                trip = world.OverlandDispatches.Single();
                Check(trip != before && trip.Id == before.Id && trip.Progress == before.Progress && trip.Phase == before.Phase &&
                    trip.FromSiteKey == before.FromSiteKey && trip.ToSiteKey == before.ToSiteKey && trip.CargoRealmId == before.CargoRealmId &&
                    trip.OutboundCargo.Equals(before.OutboundCargo) && trip.ReturnCargo.Equals(before.ReturnCargo) &&
                    trip.DestinationSettled == before.DestinationSettled,
                    "the reloaded road party keeps its endpoints, owner, cargo, travel progress and settled leg");
            }
            ReloadLeg();
            Check(count(sale) + count(purchase) + trip.OutboundCargo.TotalUnits == 36 && count(exporter) == 36 &&
                count(importer) == 0 && count(stocks.Camp) == 36, "stock and outbound cargo balance on load");
            OverlandEconomyDirector.TickDispatch(world, trip, 30, 1);
            OverlandEconomyDirector.TickDispatch(world, trip, 2, 1);
            ReloadLeg();
            Check(trip.DestinationSettled && trip.ReturnCargo.Grain > 0 && count(purchase) == sent && count(importer) == sent &&
                sale.Grain + purchase.Grain + trip.ReturnCargo.Grain == 30, "the return load retains the payment after the shipment has settled once");
            for (int i = 0; i < 200 && !trip.IsFinished; i++)
                OverlandEconomyDirector.TickDispatch(world, trip, .25f, 1);
            Check(trip.IsFinished && world.OverlandDispatches.Count == 0 && count(purchase) == sent && count(importer) == sent &&
                count(exporter) == 36 - sent && count(sale) == 36 - sent && count(stocks.Camp) == 36 &&
                sale.Grain > 0 && exporter.Grain == sale.Grain && importer.Grain == purchase.Grain,
                "cross-border delivery and the return payment transfer ownership without creating global stock");
        }
    }

    static void CheckFacilityStock(City city, FlatHarvestState stock)
    {
        FlatHarvestResources.StoreCargo(city.World.Map, city.Realm.Id, city.Id,
            new TownCargo { Wood = 3, Grain = 1, Fish = 1, Meat = 1, Fruit = 1, Stone = 1, Iron = 1, Gold = 2 });
        var stores = new[] { stock.CityStock(city.Id), stock.RealmStock(city.Realm.Id), stock.Camp };
        foreach (var store in stores)
        {
            store.Iron = 0;
            byte[] before = FlatSave.Encode(city.World.Map);
            Check(!EeCityWorks.TrySpend(city, 3, 4, 1, 1, 2) && FlatSave.Encode(city.World.Map).SequenceEqual(before),
                "a shortfall in any one warehouse account must leave every account intact");
            store.Iron = 1;
        }
        byte[] funded = FlatSave.Encode(city.World.Map);
        Check(!EeCityWorks.TrySpend(city, -1, 4, 1, 1, 2) && FlatSave.Encode(city.World.Map).SequenceEqual(funded),
            "a negative bill cannot credit or partially debit a city");
        Check(EeCityWorks.TrySpend(city, 3, 4, 1, 1, 2) && stores.All(s =>
            (s.Wood, s.Grain, s.Fish, s.Meat, s.Fruit, s.Stone, s.Iron, s.Gold) == (0, 0, 0, 0, 0, 0, 0, 0)),
            "one stocked kit uses four food sources and debits local, national and camp views exactly once");
    }

    sealed class FacilityTechnology : IMilitaryTechnology
    {
        public int EpochOf(string culture) => 4;
        public bool CanTrain(string culture, EeUnitSpec unit) => unit.EpochTier <= 4;
    }

    sealed class FacilityShore : ICityTerrain
    {
        public bool IsWater(double x, double y) => y < -148;
        public bool IsSteep(double x, double y) => false;
    }

    public static void CheckFacilityPlans()
    {
        var site = new CitySite { Seed = 611, HalfExtent = 740, Form = CityForm.Grid, Terrain = new FacilityShore() };
        site.AddTrunks(.1, 1.69, 3.12, 4.65);
        var city = new CityGrowth(site);
        city.Grow(0, 600); city.Grow(1, 1500); city.Grow(2, 3000);
        var orders = new[] { new CityFacility(CityBuildingKind.Barracks, construction: 1), new CityFacility(CityBuildingKind.FarmGranary),
            new CityFacility(CityBuildingKind.NavalDockyard,survey:new CityPoint(-145,-148)), new CityFacility(CityBuildingKind.Quarry,survey:new CityPoint(175,110)) };
        var empty = CityLayout.Build(city);
        var layout = CityLayout.Build(city, facilities:orders);
        var expanded = CityLayout.Build(city, facilities:orders.Reverse().Append(new CityFacility(CityBuildingKind.StableFactory)).ToArray());
        Check(layout.Facilities.Count == orders.Length && expanded.Facilities.Count == orders.Length + 1, "every actual order produces a distinct parcel; got " + string.Join(",", layout.Facilities.Select(b=>b.Kind)) + " expanded " + string.Join(",", expanded.Facilities.Select(b=>b.Kind)));
        foreach (var b in layout.Facilities)
        {
            Check(expanded.Facilities.Single(other=>other.Kind==b.Kind).Centre.Equals(b.Centre),
                "starting a second project does not move an older parcel: " + b.Kind);
            Check(!CityLayout.OnWall(city,b.Footprint) && !CityLayout.OnRoad(city.Graph,b.Footprint) &&
                layout.Lots.SelectMany(l=>l.Buildings).All(other=>other==b || !CityGeometry.ConvexOverlap(b.Footprint,other.Footprint)),
                "facility does not intersect streets, walls or another building: " + b.Kind);
        }
        foreach(bool detailed in new[]{false,true})
        {
            var before=CityMapRaster.Render(city,empty,480,240,detailed);
            var during=CityMapRaster.Render(city,layout,480,240,detailed);
            var open=CityLayout.Build(city, facilities:new[]{new CityFacility(CityBuildingKind.Barracks)}.Concat(orders.Skip(1)).ToArray());
            Check(!during.SequenceEqual(before) && !during.SequenceEqual(CityMapRaster.Render(city,open,480,240,detailed)),
                "actual earthworks and completed buildings are distinct at " + (detailed?"near":"far") + " map scale");
        }
    }
}
