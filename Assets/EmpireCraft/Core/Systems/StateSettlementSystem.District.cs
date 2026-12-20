using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public static partial class StateSettlementSystem
    {
        static bool HasDistrictCapacity(City source, StateSettlementProject project)
        {
            bool booked = project.zone >= 0 && project.source == source.Key &&
                FundingRealm(source.Realm)?.GetOrCreate(true)?.settlement?.project == project;
            return CityExpansionPatch.CanExtendProvince(source,project) &&
                ProvinceSettlementSystem.SlotsUsed(source) - (booked ? 1 : 0) < ProvinceSettlementSystem.DependencyLimit;
        }

        // The old founding search needed four rings of empty ground around a
        // new sovereign city. A district must instead share a passable border.
        static bool DistrictSite(Cell zone,City source,Subspecies species,bool overseas,Cell landfall,StateSettlementProject project=null)
        {
            var world=source.World;
            var map=world.Map;
            if (zone?.Center==null || zone.City!=null || !world.Settleable(zone.Index) ||
                map.Buildings[zone.Index]!=Structure.None || world.Distance(zone.Index,source.Tile)<1.8f ||
                species!=null && !zone.CheckCanSettleInThisBiomes(species) ||
                !SettlementGround.RoadTile(map,zone.Index) ||
                RuralSettlementSystem.At(zone.Index%map.Width,zone.Index/map.Width)!=null) return false;
            if (!WorldOps.CanClaimDistrict(source,zone.Index,overseas,project)) return false;
            if (overseas)
            {
                if (landfall==null || !zone.Center.IsSameIsland(landfall) || !zone.Center.ReachableFrom(landfall)) return false;
            }
            else if (!ProvinceSettlementSystem.ReachablePlot(source,zone.Index)) return false;
            return SettlementSpacing.Village(world,zone.Index,SubordinateSettlementStage.Hamlet,source.Id);
        }

        static bool OpenDistrict(StateSettlementData state,City source,Cell target)
        {
            var world=source.World;
            var project=state.project;
            // A sponsored project pays for building materials as cargo. A
            // spontaneous project carries its first house from the local yard.
            int timber=PioneerSettlementSystem.FoundingTimber;
            foreach(var cargo in project.cargo)
                if (cargo.resource=="wood") timber=Math.Max(0,timber-cargo.amount);
            if (timber>0 && !EeCityWorks.TrySpend(source,timber,0,0,0))
            { state.status="materials"; return false; }
            if (!WorldOps.ClaimDistrict(source,project))
            {
                if (timber>0) PioneerSettlementSystem.ReturnTimber(source,timber);
                Cancel(FundingRealm(source.Realm),state,"land");
                return false;
            }
            // Replace this reservation atomically with the built town.
            project.committing=true;
            var seat=ProvinceSettlementSystem.FoundSubordinateInCapital(world,source,target.Index,out _,
                supplyFromCapital:false);
            if (seat==null)
            {
                WorldOps.ReleaseTile(world,source,target.Index);
                if (timber>0) PioneerSettlementSystem.ReturnTimber(source,timber);
                Cancel(FundingRealm(source.Realm),state,"land");
                return false;
            }
            project.district=seat.id;
            project.timber_due=PioneerSettlementSystem.FoundingTimber-timber;
            source.GetOrCreate().settle_again_month=world.Month+12;
            FiscalDiagnostics.Count(project.overseas ? "跨海设村" : "移民设村");
            return true;
        }

        static float SendHouseholds(City from,RuralSettlement seat,float amount)
        {
            float total=CityPopulationSystem.CivilianBackground(from);
            if (amount<=0 || total<=0) return 0;
            PopulationParallelSystem.Discard(from);
            float share=Math.Min(1f,amount/total), moved=0;
            foreach(var group in CityPopulationSystem.Get(from).groups)
            {
                if (group==null || group.social_class is SocialClass.Army or SocialClass.Officer) continue;
                float taken=CityPopulationSystem.RemoveBackground(group,group.Background*share);
                if (taken<=0) continue;
                (seat.founding_families??=new List<PopGroup>()).Add(new PopGroup {
                    size=taken,species=group.species,social_class=group.social_class,
                    culture=group.culture,ideology=group.ideology });
                moved+=taken;
            }
            seat.settled_migrants+=(int)Math.Round(moved);
            PopulationBridge.PublishTransfer(from,-moved);
            CityPopulationSystem.InvalidateHouseholdCaches();
            return moved;
        }

        static readonly string[] DistrictFood = { "grain","fruit","fish","meat" };
        static OverlandCargoType FreightKind(string resource) => resource switch
        {
            "wood" => OverlandCargoType.Wood,
            "stone" => OverlandCargoType.Stone,
            "gold" => OverlandCargoType.Gold,
            "fruit" => OverlandCargoType.Fruit,
            "fish" => OverlandCargoType.Fish,
            "meat" => OverlandCargoType.Meat,
            _ => OverlandCargoType.Grain
        };

        // City.GetResourcesAmount/TakeResource are historical host stubs.
        // Districts share the live overland ledger, including repair reserves.
        static int Available(City city,string resource)
        {
            var map=city.World.Map;
            if (map.NaturalProvinces==null) return city.GetResourcesAmount(resource);
            if (!FlatHarvestResources.TryGetExisting(map,out var stores) ||
                !stores.Cities.TryGetValue(city.Id,out var local) ||
                !stores.Realms.TryGetValue(city.Realm.Id,out var realm)) return 0;
            var kind=FreightKind(resource);
            int kept=OverlandEconomyDirector.RepairInvoices(city).Keep(local,kind);
            if (kind==OverlandCargoType.Wood) kept=Math.Max(kept,city.PioneerTimberReserve);
            return Math.Max(0,Math.Min(OverlandEconomyDirector.ReadStock(local,kind)-kept,
                Math.Min(OverlandEconomyDirector.ReadStock(realm,kind),OverlandEconomyDirector.ReadStock(stores.Camp,kind))));
        }

        static int LoadShipment(City donor,string resource,int count)
        {
            var stores=FlatHarvestResources.Of(donor.World.Map);
            var kind=FreightKind(resource);
            lock(donor.World.Ledger)
            {
                int load=Math.Min(count,Available(donor,resource));
                if (load<=0) return 0;
                OverlandEconomyDirector.TakeStock(stores.CityStock(donor.Id),kind,load);
                OverlandEconomyDirector.TakeStock(stores.RealmStock(donor.Realm.Id),kind,load);
                OverlandEconomyDirector.TakeStock(stores.Camp,kind,load);
                return load;
            }
        }

        static void DeliverToDistrict(City source,RuralSettlement district,string resource,int amount)
        {
            if (amount<=0) return;
            var stock=FlatHarvestResources.Of(source.World.Map);
            var crate=new OverlandCargoBundle();
            crate.Add(FreightKind(resource),amount);
            OverlandEconomyDirector.DepositBundle(stock.CityStock(OverlandEconomyDirector.StockIdForSite(-district.id,true)),crate);
            OverlandEconomyDirector.DepositBundle(stock.RealmStock(source.Realm.Id),crate);
            OverlandEconomyDirector.DepositBundle(stock.Camp,crate);
        }

        static void FinishDistrict(Realm payer,StateSettlementData state,City source,Realm owner)
        {
            var project=state.project;
            var seat=RuralSettlementSystem.ById(project.district);
            if (!ValidCity(source) || source.Realm!=owner || seat==null || RuralSettlementSystem.CityOf(seat)!=source)
            { Cancel(payer,state,"changed"); return; }
            if (!DeliverProject(payer,state,owner,source,null,seat)) return;
            if (!project.spontaneous) { state.last_completed=GameClock.Now; state.last_city=-1; }
            state.project=null;
            state.status=project.spontaneous?"spontaneous_done":"cooldown";
            string key="state_settlement_"+(project.spontaneous?"spontaneous_":"")+(project.overseas?"sea_history":"history");
            string content=string.Format(LM.Get(key),payer.GetKingdomName(),source.GetCityName(),
                (int)Math.Round(project.people),seat.name,project.gold,
                project.spontaneous?LM.Get("state_settlement_cause_"+project.cause):"");
            LogService.LogInfo(content);
            payer.GetEmpire()?.RecordHistory(directContent:content,kingdomId:payer.Key);
        }
    }
}
