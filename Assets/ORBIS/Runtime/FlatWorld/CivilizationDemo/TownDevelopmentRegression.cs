#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal static class TownDevelopmentRegression
    {
        internal static void CheckCityStyle(TownSite site)
        {
            var data = EmpireCraft.Core.CityExtension.GetOrCreate(site.City);
            string saved = data.map_style;
            bool manual = data.map_style_by_hand;
            int camp = data.map_style_camp;
            try
            {
                data.map_style_by_hand = false;
                data.map_style = "huaxia";
                Check(TownSiteCatalog.ArchitectureFor(site.City, null, "Xizang") == "Xizang", "Specific culture lost to broad style");
                Check(TownSiteCatalog.ArchitectureFor(site.City, null, "Arab") == "huaxia", "Conquest changed an established architectural style");
                data.map_style_by_hand = true;
                Check(TownSiteCatalog.ArchitectureFor(site.City, null, "Manzhou") == "huaxia", "Manual urban style ignored");
                data.map_style = "nomad"; data.map_style_camp = 2;
                Check(TownSiteCatalog.ArchitectureFor(site.City, null, "Youmu") == "nomad_winter", "Winter camp override lost");
                var village = new EmpireCraft.Core.RuralSettlement { style = "persia", style_by_hand = true };
                Check(TownSiteCatalog.ArchitectureFor(site.City, village, "Arab") == "persia", "Manual rural style ignored");
                village.yurt = true;
                Check(TownSiteCatalog.ArchitectureFor(site.City, village, "Arab") == "yurt", "Yurt settlement lost its model");
            }
            finally { data.map_style = saved; data.map_style_by_hand = manual; data.map_style_camp = camp; }
        }

        internal static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal static void Run()
        {
            Check(TownSettlement.DaylightDays(0, .25, 0, 0) == 0, "Greenwich midnight is dark");
            Check(TownSettlement.DaylightDays(.25, .75, 0, 0) == .5, "Equatorial daylight");
            Check(Math.Abs(TownSettlement.DaylightDays(0, .25, Math.PI, 0) - .25) < 1e-6, "Dateline daylight");
            Check(TownSettlement.DaylightDays(170, 171, 1, 1.55) == 1 && TownSettlement.DaylightDays(350, 351, 1, 1.55) == 0, "Polar day and night");
            double all = TownSettlement.DaylightDays(121.37, 493.88, .8, 1.09), split = 0;
            for (double d = 121.37; d < 493.88; d += .373)
                split += TownSettlement.DaylightDays(d, Math.Min(493.88, d + .373), .8, 1.09);
            Check(Math.Abs(all - split) < 1e-8, "Daylight scheduling depends on batch boundaries");
            CheckBackgroundFields();
            var root = new GameObject("Town development regression");
            try
            {
                using var nav = new TownAstarNavigation(root.transform);
                CheckPioneerConstruction(nav);
                CheckFieldHandoff(nav);
                var near = new TownSettlement("观察", Vector2.zero, false);
                var far = new TownSettlement("未查看", Vector2.zero, false);
                nav.BindTown(near);
                var firstLot = near.Current;
                near.AdvanceDevelopment(5, 1000);
                Check(firstLot.Done == 0, "Observed construction advanced with every worker still at the depot");
                nav.BeginResidentFrame(0);
                for (int i = 0; i < 40; i++) near.Tick(.05f);
                Check(firstLot.Done == 0 && near.BuildersAtSite == 0, "A blocked worker built before finding a route");
                int workingFrames = 0;
                for (int frame = 0; frame < 1600; frame++)
                {
                    var lot = near.Current;
                    float done = lot?.Done ?? 0;
                    bool workersPresent = near.BuildersAtSite > 0;
                    nav.BeginResidentFrame(2);
                    near.Tick(.05f, frame / 2400d, 1);
                    if (lot != null && lot.Done > done)
                    {
                        Check(workersPresent, "A building grew before a real worker reached the construction parcel");
                        workingFrames++;
                    }
                    Check(nav.ResidentSearchesThisFrame <= nav.ResidentRequestsThisFrame && nav.ResidentRequestsThisFrame <= 2,
                        "Resident A* request cap exceeded");
                }
                far.AdvanceDevelopment(80, 1000);
                Check(far.People.Length == 0 && far.Completed > 1 && near.Completed > 1 && workingFrames > 20,
                    "Expected both visible construction and offscreen development");
                var beforeNight = near.Lots.Select(lot => lot.Done).ToArray();
                float wallBeforeNight = near.FortificationWork;
                near.Tick(0, 1, -1);
                for (int i = 0; i < 40; i++)
                {
                    nav.BeginResidentFrame(2);
                    near.Tick(.05f, 1, -1);
                }
                Check(beforeNight.SequenceEqual(near.Lots.Select(lot => lot.Done)) && wallBeforeNight == near.FortificationWork,
                    "Construction continued after the crew went home");
                nav.UnbindTown(near);
                CheckWallLabor(nav);
                var recovered = new TownSettlement("重建", Vector2.zero, false);
                recovered.RestoreWork(far.CaptureWork());
                Check(recovered.People.Length == 0 && recovered.CaptureWork().SequenceEqual(far.CaptureWork()), "Unvisited save round trip");
                var legacy = new TownSettlement("旧档", Vector2.zero, true);
                legacy.RestoreWork(LegacySix());
                Check(legacy.Completed == 1 && !legacy.FortificationsStarted && legacy.People.Length == 0, "Legacy construction migration");
                Check(legacy.Lots[1].Position.x == -7 && legacy.Lots[2].Position.x == 8, "New-city legacy street plan flipped after a month boundary");
                nav.BindTown(legacy);
                var carrier = legacy.People[5];
                Check(carrier.Name == "陶安" && carrier.Age == 18 && carrier.Carrying.Wood == 7 && carrier.Task == TownSettlement.Activity.Unload,
                    "V1 carrier lost when current settlement template has four workers");
                nav.UnbindTown(legacy);
                legacy.AdvanceDevelopment(400, 5000);
                Check(legacy.SetGateClosed(0, true), "Gate save setup");
                byte[] payload = legacy.CaptureWork();
                recovered.RestoreWork(payload);
                Check(recovered.CaptureWork().SequenceEqual(payload), "Fortifications or resident identity changed on load");
                recovered.RestoreWork(payload.Take(payload.Length - 3).ToArray());
                Check(recovered.CaptureWork().SequenceEqual(payload), "Partial save applied");
                nav.BindTown(recovered);
                Check(recovered.People[5].Name == carrier.Name && recovered.People[5].Carrying.Wood == 7 &&
                    recovered.GateClosed(0), "Re-entering lost carried cargo or closed gate");
                nav.UnbindTown(recovered);
                CheckGuardRecords(nav);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("Town development PASS | workers arrived before lot and wall progress, nighttime halt, offscreen development, bounded A*, legacy crew and cargo");
            Debug.Log("Town field harvest PASS | unvisited harvest 24, active carrier 7 plus offscreen 17, save restored once, drought and rural livelihoods, 12000-day stagger");
        }

        internal static void CheckPioneerConstruction(TownAstarNavigation nav)
        {
            var map = FieldFixture().WorkWorld;
            var world = new EmpireWorld(map, 731);
            var clan = WorldOps.NewClan(world, "陆");
            var chief = WorldOps.Birth(world, "宁", Sex.Female, clan, null, ageYears: 29);
            var realm = WorldOps.FoundRealmAt(world, "母国", 0xff774422, map.Index(16, 16), "母城", chief);
            int tile = map.Index(32, 16);
            var city = WorldOps.FoundCity(world, tile, realm, "拓荒地", 90);
            city.PioneerMotherRealmId = realm.Id;
            Check(SettlementGround.TryFooting(map, tile, false, out var ground), "No footing for pioneer cottage");
            var site = new TownSite(city.Id, tile, city.Name, realm.Name, false, 1, ground, city);
            TownSettlement NewOutpost()
            {
                var town = new TownSettlement(site.Name, Vector2.zero, true, false, site.Key, pioneerFounded: true);
                town.BindWorksite(map, site, realm.Id, city.Id);
                return town;
            }
            var founders = NewOutpost();
            world.Month = 36;
            founders.SeedUrbanHistory();
            Check(founders.Completed == 0 && founders.Current.Kind == TownBuildingKind.Cottage &&
                !founders.FortificationsStarted && !founders.HasCompletedTownHall && founders.People.Length == 0,
                "Pioneers arrived on land with a completed civic building or prebuilt walls");
            Check(founders.HasTentCamp && founders.PioneerGrowth.Stage == PioneerStage.Camp &&
                founders.PioneerRank == "新营地", "The expedition did not settle in a temporary camp");
            Check((founders.Depot(0) - TownSettlement.Door(founders.Current, 0)).sqrMagnitude > 4f,
                "The builder could pick up and deliver timber without leaving the first house site");
            // A version-13 city predates transported kits and must pay for its first house locally.
            FlatHarvestResources.StoreCargo(map, realm.Id, city.Id, new TownCargo { Wood = PioneerSettlementSystem.FoundingTimber });
            nav.BindTown(founders);
            try
            {
                var tent = founders.Lots[founders.HallLotIndex].Position;
                Check(!nav.CanWorkAt(founders,tent,tent) && nav.CanWorkAt(founders,founders.Depot(0),founders.Depot(0)),
                    "The shelter must block its own parcel and leave the timber handoff clear");
                var parcel = founders.Current.Position;
                var footprint = TownAstarNavigation.Footprint(founders.Current);
                nav.BeginResidentFrame(4);
                Check(nav.CanWorkAt(founders, parcel, parcel) && nav.TryFindLocal(founders, founders.Depot(0), parcel, out _),
                    "Empty pioneer land is blocked by a future cottage");
                var crossing = founders.People[4];
                var inside = founders.People[5];
                crossing.Task = inside.Task = TownSettlement.Activity.Rest;
                crossing.Remaining = inside.Remaining = 180f;
                crossing.Route = new[] { parcel };
                crossing.HasGoal = true;
                inside.Position = parcel;
                nav.BeginResidentFrame(0);
                for (int frame = 0; frame < 25; frame++) founders.Tick(.05f, 0, 1);
                Check(founders.Current.Done == 0, "The first cottage grew with no builder at its door");
                for (int frame = 0; frame < 3600 && founders.Current.Done == 0; frame++)
                {
                    bool atDoor = founders.BuildersAtSite > 0;
                    nav.BeginResidentFrame(4);
                    founders.Tick(.05f, .5, 1);
                    if (founders.Current.Done > 0) Check(atDoor, "The first cottage grew before a builder finished delivery");
                }
                Check(founders.Completed == 0 && founders.Current.Done > 0 && FlatHarvestResources.Of(map).CityStock(city.Id).Wood == 0,
                    "A real builder did not spend the local kit and start the first legacy pioneer cottage");
                Check(!nav.CanWorkAt(founders, parcel, parcel) && !footprint.Contains(inside.Position) && crossing.Route == null &&
                    nav.CanWorkAt(founders, inside.Position, inside.Position),
                    "A new scaffold left a walker inside its footprint or let a cached route cross the construction site");
                float dayWork = founders.Current.Done;
                for (int frame = 0; frame < 60; frame++) { nav.BeginResidentFrame(2); founders.Tick(.05f, 1, -1); }
                Check(founders.Current.Done == dayWork, "The cottage grew at night");
            }
            finally { nav.UnbindTown(founders); }
            var saved = founders.CaptureWork();
            var resumed = NewOutpost();
            resumed.RestoreWork(saved);
            Check(resumed.People.Length == 0 && resumed.CaptureWork().SequenceEqual(saved), "Part-built cottage lost its delivery or labor on reload");
            resumed.AdvanceDevelopment(1200, 90);
            Check(resumed.Completed == 1 && resumed.Current.Done == 0 && !resumed.HasCompletedTownHall &&
                resumed.MaterializedLotCount == 1, "A later building appeared before local logs were supplied");
            Check(!resumed.HasTentCamp && resumed.PioneerGrowth.Stage==PioneerStage.Settlement,
                "First roof neither retired the tents nor established a settlement");
            var stores = FlatHarvestResources.Of(map);
            int bill = resumed.CurrentTimberCost;
            FlatHarvestResources.StoreCargo(map, realm.Id, city.Id, new TownCargo { Wood = bill });
            Check(!EeCityWorks.TrySpend(city, 1, 0, 0, 0), "Military spending consumed the wood set aside for the next civilian building");
            resumed.AdvanceDevelopment(.5, 90);
            Check(resumed.Current.Done > 0 && stores.CityStock(city.Id).Wood == 0 && stores.RealmStock(realm.Id).Wood == 0 &&
                stores.Camp.Wood == 0 && resumed.MaterializedLotCount == 2,
                "The next local delivery did not fund exactly one construction site");
            Vector2 storeRack = resumed.GranaryRack;
            nav.BindTown(resumed);
            try { Check(nav.CanWorkAt(resumed, storeRack, storeRack), "The unbuilt granary's rack already blocks the lane"); }
            finally { nav.UnbindTown(resumed); }
            saved = resumed.CaptureWork();
            var reopened = NewOutpost();
            reopened.RestoreWork(saved);
            reopened.AdvanceDevelopment(1200, 90);
            Check(reopened.Completed == 2 && !reopened.FortificationsStarted && reopened.People.Length == 0,
                "Offscreen paid work was billed twice or furnished an entire city");
            nav.BindTown(reopened);
            try { Check(!nav.CanWorkAt(reopened, storeRack, storeRack), "The completed granary's rack left its lane passable"); }
            finally { nav.UnbindTown(reopened); }
            while (reopened.Current != null)
            {
                var lot = reopened.Current;
                FlatHarvestResources.StoreCargo(map, realm.Id, city.Id, new TownCargo { Wood = reopened.CurrentTimberCost });
                reopened.AdvanceDevelopment(Math.Ceiling(lot.Work / .625 * 4) / 4, 90);
                Check(reopened.Current != lot, "A supplied town parcel never finished its daylight work");
                var rank=reopened.Completed switch
                {
                    3 => PioneerStage.Hamlet,
                    4 or 5 => PioneerStage.Village,
                    _ => PioneerStage.MarketTown
                };
                Check(reopened.PioneerGrowth.Stage==rank && reopened.PioneerRank==PioneerProgress.Label(rank),
                    "A paid landmark did not agree with the map pin: "+reopened.Completed);
            }
            Check(reopened.HasCompletedTownHall && city.PioneerTimberReserve == 0, "Completed core kept reserving another civic bill");
            Check(!reopened.TriggerNextUrbanExpansion() && reopened.PioneerGrowth.NextPlots==3,
                "A small frontier town opened a vacant district or failed to count future lots");
            reopened.ModernStageOverride = (int)TownModernStage.Metropolis;
            reopened.RegisterModernMasterplan(new[] { new Vector2(20, 20), new Vector2(-24, 20) }, new[] { 47f, 51f });
            Check(reopened.ModernCompletedBlocks == 0 && reopened.ActiveModernSites.Count == 0,
                "Surveying a pioneer metropolis created modern buildings without timber or labor");
            FlatHarvestResources.StoreCargo(map, realm.Id, city.Id, new TownCargo { Wood = 10 });
            reopened.AdvanceModernConstruction(2, 90, false);
            Check(reopened.ActiveModernSites.Count == 1 && stores.CityStock(city.Id).Wood == 0,
                "One paid modern building started twice");
            saved = reopened.CaptureWork();
            var mature = NewOutpost();
            mature.RestoreWork(saved);
            Check(mature.CaptureWork().SequenceEqual(saved) && mature.ActiveModernSites.Count == 1 &&
                mature.ModernPlanPositions[0] == new Vector2(20, 20), "Reload discarded a paid modern plot or changed its position");
            mature.ModernStageOverride=(int)TownModernStage.Metropolis;
            var modern=mature.CapturePaidStreets();
            var tower=modern[modern.Count-1];
            Check(tower.Kind==CityBuildingKind.Highrise && tower.Construction>0,"The paid building site lost its own block index");
            mature.ModernStageOverride=(int)TownModernStage.Historic;
            Check(mature.CapturePaidStreets().Count==modern.Count-1 && mature.CaptureWork().SequenceEqual(saved),
                "The historical view must not place or cancel the paid tower crane");
            mature.ModernStageOverride=(int)TownModernStage.Metropolis;
            Check(mature.CapturePaidStreets().Signature==modern.Signature,"Modern site failed to return at the same stage");
            mature.RestartFromHall();
            FlatHarvestResources.StoreCargo(map, realm.Id, city.Id, new TownCargo { Wood = PioneerSettlementSystem.FoundingTimber - 1 });
            mature.AdvanceDevelopment(1200, 90);
            Check(mature.MaterializedLotCount == 0 && mature.Current.Done == 0 &&
                stores.CityStock(city.Id).Wood == PioneerSettlementSystem.FoundingTimber - 1,
                "Manually rebuilding a pioneer town reused the demolished cottage's paid receipt");
            FlatHarvestResources.StoreCargo(map, realm.Id, city.Id, new TownCargo { Wood = 1 });
            mature.AdvanceDevelopment(.5, 90);
            Check(mature.PioneerLotFunded && mature.Current.Done > 0 && stores.CityStock(city.Id).Wood == 0 &&
                stores.RealmStock(realm.Id).Wood == 0 && stores.Camp.Wood == 0,
                "Rebuilding the cottage did not debit exactly one new set of six local logs");
            var legacy = NewOutpost();
            legacy.RestoreWork(LegacySix());
            Check(legacy.PioneerFounded && !legacy.HasPioneerMilestones && legacy.Completed == 1 && legacy.Lots[0].Kind == TownBuildingKind.Hall,
                "Loading an older hall-first city erased its established buildings");
            legacy.RestartFromHall();
            Check(legacy.Completed == 1 && legacy.HasCompletedTownHall && PioneerSettlementSystem.TryIssueFoundingTimber(city),
                "Restarting a legacy hall-first layout reset the founding receipt or removed its hall");

            // Isolated accelerated fixture. Change only the census and supply,
            // never the building counts, lot progress or the displayed rank.
            FlatHarvestResources.StoreCargo(map,realm.Id,city.Id,new TownCargo { Wood = 4800 });
            reopened.ModernStageOverride=(int)TownModernStage.Historic;
            reopened.AdvanceDevelopment(4800,site.Population);
            Check(reopened.UrbanExpansionTier==0 && reopened.PioneerRank=="集镇",
                "An idle market town spent stock on vacant city blocks");
            var district=new CitySite { Seed=731, HalfExtent=560, Terrain=new CityViewTerrain(reopened,560) };
            CityGrowth previous=null;
            foreach(var (population,stage) in new[] { (550,PioneerStage.SmallCity),
                (1600,PioneerStage.LargeCity),(5000,PioneerStage.Metropolis) })
            {
                city.Population=population;
                int previousWood=stores.CityStock(city.Id).Wood;
                reopened.AdvanceDevelopment(5600,site.Population);
                var progress=reopened.PioneerGrowth;
                Check(progress.Stage==stage && progress.Name==reopened.PioneerRank &&
                    stores.CityStock(city.Id).Wood<previousWood && progress.FinishedLots<=PioneerProgress.GrowthLimit(population),
                    $"Pioneer district at {population}: {progress.Name}, finished={progress.FinishedLots}/{progress.AvailableLots}, expected={stage}");
                var mapEntrance=new CityStreetAccess(reopened);
                var walls=reopened.ExpansionRings[reopened.UrbanExpansionTier-1].Layout;
                for(int side=0;side<TownFortifications.Sides;side++)
                {
                    var gate=walls.Sections[TownFortifications.GateSection(side)];
                    Check(mapEntrance.Join(site,site.Offset(gate.Center*1.8f),out var end) &&
                        CityPoint.Distance(end.Point,new CityPoint(gate.Center.x,gate.Center.y))<.05 &&
                        mapEntrance.Inward(site,end.World(site)).Length>0,"An expanded frontier road no longer meets its outer gate");
                }
                byte[] state=reopened.CaptureWork();
                var reload=NewOutpost();
                reload.RestoreWork(state);
                Check(state.SequenceEqual(reload.CaptureWork()) && reload.PioneerRank==progress.Name &&
                    reload.PioneerGrowth.FinishedLots==progress.FinishedLots && reload.People.Length==0,
                    "Reload dropped completed expansion lots or spawned an offscreen crowd");
                var order=reopened.CapturePaidStreets();
                var streets=CityGrowth.FromContracts(district,order,2);
                var published=CityLayout.Build(streets);
                reload.ModernStageOverride=(int)TownModernStage.Historic;
                var loaded=CityGrowth.FromContracts(district,reload.CapturePaidStreets(),2);
                var doors=new CityStreetAccess(streets,published,district.HalfExtent);
                Check(order.Count==streets.Frontages.Count && order.Count==published.Lots.Sum(l=>l.Buildings.Count)
                    && loaded.Frontages.Count==order.Count && streets.Graph.Encode().SequenceEqual(loaded.Graph.Encode()),
                    $"Published lots {streets.Frontages.Count}/{order.Count} or road graph changed on reload at {population}");
                for (int i=0;i<order.Count;i++)
                {
                    var home=streets.Frontages[i];
                    Check(home.ContractIndex==i && home.Kind==order[i].Kind && home.Centre.Equals(loaded.Frontages[i].Centre)
                        && home.FrontageSlot==loaded.Frontages[i].FrontageSlot,
                        $"Paid frontage {i} changed on reload at {population}");
                }
                if (previous!=null)
                foreach(var old in previous.Frontages)
                {
                    var home=streets.Frontages.SingleOrDefault(x=>x.FrontageSlot==old.FrontageSlot);
                    Check(home!=null && home.Kind==old.Kind && home.Centre.Equals(old.Centre) && home.Axis.Equals(old.Axis),
                        $"Paid slot {old.FrontageSlot} moved during expansion to {population}");
                }
                Check(doors.Join(site,site.Offset(new Vector2(560,0)),out var endPoint) &&
                    doors.Inward(site,endPoint.World(site)).Length>0,"New district lost its road entrance");
                previous=streets;
                Debug.Log($"PIONEER DISTRICT PASS {population} {progress.Name} paid lots={progress.FinishedLots}, published={order.Count} byte-identical reload");
            }
        }

        static void CheckWallLabor(TownAstarNavigation nav)
        {
            var town = new TownSettlement("城墙工地", Vector2.zero, true);
            town.StartFortifications();
            nav.BindTown(town);
            try
            {
                town.AdvanceDevelopment(120, 600);
                Check(town.FortificationWork == 0, "Observed wall advanced without builders");
                for (int i = 0; i < 1800 && town.FortificationWork < TownFortifications.SecondsPerSection; i++)
                {
                    float before = town.FortificationWork;
                    int section = town.FortificationBuildingSection;
                    bool loaderArrived = town.People.Any(p => p.HammeringWall && p.WallSection == section);
                    nav.BeginResidentFrame(2);
                    town.Tick(.05f);
                    if (town.FortificationWork > before)
                        Check(loaderArrived && town.FortificationWork <= (section + 1) * TownFortifications.SecondsPerSection,
                            "Wall section advanced without a mason at its scaffold");
                }
                Check(town.FortificationWork == TownFortifications.SecondsPerSection, "Wall builder could not finish the first section");
            }
            finally { nav.UnbindTown(town); }
        }

        static TownSettlement FieldFixture(RuralSettlement rural = null, bool offCenter = false)
        {
            var map = new WorldData(64, 32, "town crops", TerrainPreset.Continents);
            int tile = map.Index(32, 16);
            for (int i = 0; i < map.Count; i++)
            {
                map.DrainOrder[i] = i;
                map.Biomes[i] = Biome.Grassland;
                map.Climates[i] = Koppen.Cfb;
                map.Elevation[i] = map.WaterLevel[i] = 100;
            }
            bool village = rural != null;
            Check(SettlementGround.TryFooting(map, tile, village, out var ground), "No test farmland");
            var city = new City { Id = 3, Tile = tile, Population = 20 };
            // The second surveyed footing in a riverside tile sits at 0.34 of its width.
            Orbis.Planet.PlanetLocation? offset = offCenter ? Orbis.Planet.PlanetCoordinateSystem.FromMapUV(
                (32 + .34) / map.Width, (16 + .5) / map.Height) : (Orbis.Planet.PlanetLocation?)null;
            var site = new TownSite(village ? -7 : city.Id, tile, "田畦", "农业", village, 1, ground, city, unsurveyed: offset, rural: rural);
            var town = new TownSettlement(site.Name, Vector2.zero, true, village, site.Key);
            town.BindWorksite(map, site, 2, city.Id);
            town.DevelopmentDay = 0;
            return town;
        }

        // Uses an isolated warehouse and never binds a street graph or creates a worker.
        internal static void CheckBackgroundFields()
        {
            var town = FieldFixture();
            var site = town.Site;
            var city = site.City;
            var map = town.WorkWorld;
            var stores = FlatHarvestResources.Of(map);
            var local = stores.CityStock(city.Id);
            town.AdvanceTo(6, 1);
            Check(town.People.Length == 0 && town.Beds.All(b => b.Sown) && local.Grain == 0,
                "An unvisited, populated seat did not sow its surveyed beds before harvesting");
            town.AdvanceTo(24, 1);
            Check(local.Grain == 24 && stores.RealmStock(2).Grain == 24 && stores.Camp.Grain == 24 &&
                town.Beds.All(b => !b.Sown), "Ripe unvisited beds did not deliver their exact local harvest");
            map.Day = 24;
            map.TownWork[site.Key] = town.CaptureWork();
            var loaded = FlatSave.Decode(FlatSave.Encode(map));
            FlatTerrainAnalysis.Build(loaded, default, false);
            var restored = new TownSettlement(site.Name, Vector2.zero, true, false, site.Key);
            restored.BindWorksite(loaded, site, 2, city.Id);
            restored.RestoreWork(loaded.TownWork[site.Key]);
            restored.DevelopmentDay = loaded.Day;
            local = FlatHarvestResources.Of(loaded).CityStock(city.Id);
            restored.AdvanceTo(24, 1);
            restored.AdvanceTo(30, 1);
            Check(local.Grain == 24 && restored.Beds.All(b => b.Sown), "Loading or resowing paid a crop twice");
            city.Population = 0;
            restored.AdvanceTo(60, 1);
            Check(local.Grain == 24 && restored.People.Length == 0, "An empty town harvested without workers");
            city.Population = 1;
            var previous = EmpireWorld.Current;
            try
            {
                if (previous == null) EmpireWorld.Current = new EmpireWorld(loaded, 1);
                var record = city.GetOrCreate();
                record.disaster_kind = "drought"; record.disaster_level = DisasterSystem.Major;
                record.disaster_until = GameClock.Now + 36;
                restored.AdvanceTo(66, 1);
                Check(local.Grain == 26 && restored.Beds.Count(b => b.Sown) == 2, "Drought or the one-worker limit was ignored");
            }
            finally { EmpireWorld.Current = previous; }
            loaded.Biomes[site.Tile] = Biome.Desert;
            restored.AdvanceTo(120, 1);
            Check(local.Grain == 26, "Non-arable ground produced a crop");
            var rural = new RuralSettlement { id = 7, trade = LivelihoodSystem.Pasture, trade_manual = true };
            var village = FieldFixture(rural);
            village.AdvanceTo(60, 1);
            Check(village.Beds.All(b => !b.Sown), "A pastoral village was counted as farmland");
            rural.trade = LivelihoodSystem.Farm;
            village.AdvanceTo(84, 1);
            var ruralStores = FlatHarvestResources.Of(village.WorkWorld);
            int villageKey = OverlandEconomyDirector.StockIdForSite(village.Site.Key, true);
            Check(ruralStores.CityStock(villageKey).Grain == 24 && ruralStores.CityStock(city.Id).Grain == 0 &&
                ruralStores.Camp.Grain == 24 && ruralStores.RealmStock(2).Grain == 24,
                "A village crop bypassed its own granary or the trip to the parent");
            village.WorkWorld.Day = 84;
            village.WorkWorld.TownWork[village.Site.Key] = village.CaptureWork();
            var ruralMap = FlatSave.Decode(FlatSave.Encode(village.WorkWorld));
            FlatTerrainAnalysis.Build(ruralMap, default, false);
            var reopened = new TownSettlement(village.Site.Name, Vector2.zero, true, true, village.Site.Key);
            reopened.BindWorksite(ruralMap, village.Site, 2, city.Id);
            reopened.RestoreWork(ruralMap.TownWork[village.Site.Key]);
            reopened.DevelopmentDay = ruralMap.Day;
            reopened.AdvanceTo(84, 1);
            var savedStores = FlatHarvestResources.Of(ruralMap);
            Check(savedStores.CityStock(villageKey).Grain == 24 && savedStores.CityStock(city.Id).Grain == 0,
                "Village stock was paid twice or moved to the parent on load");
            reopened.AdvanceTo(108, 1);
            Check(savedStores.CityStock(villageKey).Grain == 48 && savedStores.Camp.Grain == 48 &&
                savedStores.RealmStock(2).Grain == 48 && savedStores.CityStock(city.Id).Grain == 0,
                "The next village harvest did not resume locally exactly once");
            var jumped = FieldFixture(offCenter: true);
            var staggered = FieldFixture(offCenter: true);
            jumped.AdvanceTo(12000, 1);
            for (double day = .75; day <= 12000; day += .75) staggered.AdvanceTo(day, 1);
            Check(FlatHarvestResources.Of(jumped.WorkWorld).Camp.Grain == 12000 &&
                FlatHarvestResources.Of(staggered.WorkWorld).Camp.Grain == 12000 &&
                jumped.Beds.Select(b => b.SownDay).SequenceEqual(staggered.Beds.Select(b => b.SownDay)),
                "Batch boundaries changed accumulated crops");
            var capped = FieldFixture();
            var filled = FlatHarvestResources.Of(capped.WorkWorld);
            filled.Camp.Grain = int.MaxValue - 9;
            capped.AdvanceTo(48, 1);
            Check(filled.Camp.Grain == int.MaxValue && filled.CityStock(capped.CityId).Grain == 9 &&
                filled.RealmStock(capped.RealmId).Grain == 9, "Large background harvest overflowed or broke warehouse totals");
        }

        static void CheckFieldHandoff(TownAstarNavigation nav)
        {
            var town = FieldFixture();
            var stock = FlatHarvestResources.Of(town.WorkWorld).CityStock(town.CityId);
            town.AdvanceTo(6, 1);
            nav.BindTown(town);
            try
            {
                town.AdvanceTo(30, 1);
                Check(stock.Grain == 0 && town.Beds.All(b => b.Sown), "Background hands harvested from an active town");
                var farmer = town.People[1];
                farmer.Task = TownSettlement.Activity.Farm; farmer.Bed = 0;
                farmer.WorkingAtSource = true; farmer.Remaining = 0;
                nav.BeginResidentFrame(0);
                town.Tick(.05f, 30, 1);
                Check(stock.Grain == 0 && farmer.Carrying.Grain == 7 && !town.Beds[0].Sown, "Foreground harvest did not stay with its carrier");
            }
            finally { nav.UnbindTown(town); }
            town.AdvanceTo(36, 1);
            Check(stock.Grain == 17 && town.People.Length == 0, "The background collected the carrier's grain a second time");
            town.RestoreWork(town.CaptureWork());
            nav.BindTown(town);
            try
            {
                var farmer = town.People[1];
                Check(farmer.Carrying.Grain == 7, "Switching views or restoring lost carried grain");
                farmer.Position = town.WarehouseDoor(farmer.Index);
                for (int i = 0; i < 50 && farmer.Carrying.Grain > 0; i++)
                {
                    nav.BeginResidentFrame(2);
                    town.Tick(.1f, 36, 1);
                }
                Check(stock.Grain == 24 && farmer.Carrying.IsEmpty, "The returning carrier did not unload exactly once");
            }
            finally { nav.UnbindTown(town); }
        }

        static void CheckGuardRecords(TownAstarNavigation nav)
        {
            var town = new TownSettlement("守门值班", Vector2.zero, false);
            town.RestoreWork(LegacyWatchRecord());
            Check(town.LayoutPlan == 0 && town.Lots[1].Position.x == 7 &&
                town.CompletedFortificationTier == 1 && town.GateClosed(1), "V2 lost its established street plan or closed gate");
            nav.BindTown(town);
            var person = town.People[0];
            Check(person.Name == "旧城木匠" && person.GuardRole == TownGuardRole.Civilian, "V2 civilian migration");
            Check(!town.AssignGuard(0, TownGuardRole.Artillery) && !town.AssignGuard(0, TownGuardRole.Cavalry) &&
                !town.AssignGuard(0, TownGuardRole.Archer), "A non-infantry arm was assigned to a gate shift");
            Check(town.AssignGuard(0, TownGuardRole.Infantry), "Cannot assign a resident to the infantry watch");
            Check(!person.NightShift && town.ChangeWatchShift(0) && person.NightShift, "Cannot change the new guard's shift");
            Check(person.Trade == "木匠" && person.Carrying.Wood == 3 && person.Task == TownSettlement.Activity.Unload,
                "Guard assignment lost the original trade or undelivered cargo");
            Check(town.TryUpgradeFortifications(), "Cannot upgrade a migrated wall");
            nav.UnbindTown(town);
            town.AdvanceDevelopment(49, 800);
            var payload = town.CaptureWork();
            var loaded = new TownSettlement("已读", Vector2.zero, false);
            loaded.RestoreWork(payload);
            Check(loaded.CaptureWork().SequenceEqual(payload) && loaded.People.Length == 0 &&
                loaded.FortificationTargetTier == 2 && loaded.CompletedFortificationTier == 1, "Infantry and unfinished upgrade round trip");
            foreach (int trim in new[] {1, 6, 13, payload.Length / 2})
            {
                loaded.RestoreWork(payload.Take(payload.Length - trim).ToArray());
                Check(loaded.CaptureWork().SequenceEqual(payload), "Truncated guard record partially mutated the town");
            }
            nav.BindTown(loaded);
            Check(loaded.People[0].GuardRole == TownGuardRole.Infantry && loaded.People[0].NightShift && loaded.AssignGuard(0, TownGuardRole.Civilian) &&
                loaded.People[0].Name == person.Name && loaded.People[0].Trade == person.Trade &&
                loaded.People[0].Carrying.Wood == 3, "Retiring the guard replaced the citizen or its cargo");
            nav.UnbindTown(loaded);
            foreach (var oldRole in new[] { TownGuardRole.Archer, TownGuardRole.Cavalry, TownGuardRole.Artillery })
            {
                var veteran = new TownSettlement("旧城值班", Vector2.zero, false);
                veteran.RestoreWork(LegacyWatchRecord(oldRole));
                nav.BindTown(veteran);
                var worker = veteran.People[0];
                Check(worker.Name == "旧城木匠" && worker.Age == 30 && worker.Carrying.Wood == 3 &&
                    worker.GuardRole == TownGuardRole.Civilian && !worker.NightShift && veteran.GateClosed(1) &&
                    veteran.Recruited(oldRole) == 0, "A V3 specialist watchman lost cargo or became a free field unit");
                nav.UnbindTown(veteran);
            }
        }

        // Both shipped layouts store one named carrier here. V3 adds the unpaid watch assignment.
        internal static byte[] LegacyWatchRecord(TownGuardRole? v3Watch = null, bool village = false)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(v3Watch.HasValue ? 0x33574E54 : 0x32574E54); w.Write(village); w.Write(true); w.Write(false); w.Write(20.5);
            int lots = village ? 4 : 8;
            w.Write(1); w.Write(lots);
            for (int i = 0; i < lots; i++) w.Write(i == 0 ? 1f : 0f);
            w.Write(3); for (int i = 0; i < 3; i++) w.Write(double.NaN);
            w.Write(1); w.Write("旧城木匠"); w.Write("木匠"); w.Write(30);
            w.Write((byte)(v3Watch.HasValue ? TownSettlement.Activity.Guard : TownSettlement.Activity.Unload));
            for (int k = 0; k < 5; k++) w.Write(0f);
            for (int k = 0; k < 8; k++) w.Write(0);
            w.Write(0f); w.Write(0f); w.Write(false);
            w.Write(3); w.Write(v3Watch.HasValue ? 4 : 0); for (int k = 0; k < 3; k++) w.Write(0);
            if (v3Watch.HasValue) { w.Write((byte)v3Watch.Value); w.Write(true); w.Write((byte)0); }
            w.Write(true); w.Write(120f); w.Write((byte)2); w.Write(0d); w.Write(true);
            if (v3Watch.HasValue) { w.Write((byte)0); w.Write((byte)1); w.Write(0f); }
            return stream.ToArray();
        }

        // The shipped V1 payload did not write identities or wall state. Build it
        // independently of today's serializer to exercise a real migration boundary.
        static byte[] LegacySix()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(0x31574E54); w.Write(false); w.Write(true); w.Write(false); w.Write(12.5);
            w.Write(1); w.Write(8);
            for (int i = 0; i < 8; i++) w.Write(i == 0 ? 1f : 0f);
            w.Write(3); for (int i = 0; i < 3; i++) w.Write(double.NaN);
            w.Write(6);
            for (int i = 0; i < 6; i++)
            {
                w.Write((byte)TownSettlement.Activity.Collect);
                for (int k = 0; k < 5; k++) w.Write(0f);
                for (int k = 0; k < 8; k++) w.Write(0);
                w.Write(0f); w.Write(0f); w.Write(false);
                w.Write(i == 5 ? 7 : 0); for (int k = 0; k < 4; k++) w.Write(0);
            }
            return stream.ToArray();
        }
    }
}
#endif
