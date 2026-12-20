// -cityMode PaidWorks. A disposable expedition, calendar and warehouse.
// Only the military stale-snapshot cases below substitute slot data.
#if UNITY_EDITOR
using System;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static void CheckPaidWorks()
        {
            app.SetFieldSaveTestPause(true);
            var map=new WorldData(64,32,"paid works",TerrainPreset.Continents);
            for(int i=0;i<map.Count;i++)
            {
                map.DrainOrder[i]=i;map.Biomes[i]=Biome.Grassland;
                map.Climates[i]=Koppen.Cfb;map.Elevation[i]=map.WaterLevel[i]=100;
            }
            var world=new EmpireWorld(map,731);
            var clan=WorldOps.NewClan(world,"陆");
            var chief=WorldOps.Birth(world,"宁",Sex.Female,clan,null,ageYears:29);
            var realm=WorldOps.FoundRealmAt(world,"母国",0xff774422,map.Index(16,16),"母城",chief);
            int tile=map.Index(32,16);
            var city=WorldOps.FoundCity(world,tile,realm,"拓荒地",90);
            city.PioneerMotherRealmId=realm.Id;
            Check(SettlementGround.TryFooting(map,tile,false,out var ground),"paid test site");
            var home=new TownSite(city.Id,tile,city.Name,realm.Name,false,1,ground,city);
            TownSettlement Create()
            {
                var state=new TownSettlement(home.Name,Vector2.zero,true,false,home.Key,pioneerFounded:true);
                state.BindWorksite(map,home,realm.Id,city.Id);
                state.ModernStageOverride=(int)TownModernStage.Historic;
                return state;
            }
            var town=Create();
            var stores=FlatHarvestResources.Of(map);
            var local=stores.CityStock(city.Id);
            var parcel=new CitySite{Seed=731,HalfExtent=560,Terrain=new CityViewTerrain(town,560)};
            CityBuilding Sheet(CityContractLedger ledger,int slot=-1)
            {
                var book=town.CapturePaidStreets();
                var plan=CityGrowth.FromContracts(parcel,book,5);
                var lot=plan.Frontages.FirstOrDefault(b=>b.Construction>0 && b.ContractSource.Ledger==ledger &&
                    (slot<0 || b.ContractSource.Slot==slot));
                Check(lot!=null,$"missing {ledger} {slot}, paid={book.Count} visible={plan.Frontages.Count}");
                return lot;
            }
            long Quote(CityBuilding lot,float expected,bool active)
            {
                int prior=local.Wood;
                bool found=town.TryConstructionOrder(lot,out long id,out int hands,out float done,out _,out _);
                Check(found && local.Wood==prior && (active?hands>0 && Mathf.Abs(done-expected)<1e-5f:hands==0),
                    $"quote {lot.Kind}/{lot.ContractSource.Ledger} active={active} workers={hands} work={done}/{expected}");
                return id;
            }
            town.AdvanceDevelopment(5,home.Population);
            Check(town.MaterializedLotCount==0 && !town.PioneerLotFunded,"unfunded roof");
            FlatHarvestResources.StoreCargo(map,realm.Id,city.Id,new TownCargo{Wood=4800});
            int shifts=0;
            while(town.Completed<1 && shifts++<2000)town.AdvanceDevelopment(.25,home.Population);
            town.AdvanceDevelopment(.25,home.Population);
            var second=Sheet(CityContractLedger.Core,1);
            long core=Quote(second,town.Current.Progress,true);
            town.AdvanceDevelopment(2600,home.Population);
            Quote(second,0,false);
            Check(town.Completed==town.Lots.Length && town.UrbanExpansionTier==0 &&
                town.FortificationWork>=TownFortifications.TotalWork,"core, wall or demand");
            Report($"PAID core={town.Completed} original={core} wood={local.Wood} idle visitors={town.People.Length}");

            city.Population=6000;
            town.ModernStageOverride=(int)TownModernStage.Metropolis;
            town.RegisterModernMasterplan(new[]{new Vector2(20,20)},new[]{1700f});
            int opening=local.Wood;
            town.AdvanceModernConstruction(.25f,home.Population,false);
            Check(local.Wood==opening-10 && town.ActiveModernSites.Count==1,"missing tower receipt");
            var tower=Sheet(CityContractLedger.Modern,0);
            long job=Quote(tower,town.ActiveModernSites[0].Progress,true);
            Check(town.TriggerNextUrbanExpansion(),"ring demand");
            town.AdvanceUrbanGrowth(.5f,home.Population);
            var ring=Sheet(CityContractLedger.Expansion);
            var middle=town.ExpansionLots[ring.ContractSource.Slot];
            long street=Quote(ring,middle.Progress,true);
            var updated=Sheet(CityContractLedger.Modern,0);
            Check(tower.ContractIndex<updated.ContractIndex && tower.Centre.Equals(updated.Centre) &&
                job!=street && job==Quote(updated,town.ActiveModernSites[0].Progress,true) &&
                job==Quote(tower,town.ActiveModernSites[0].Progress,true),"infill reassigned the tower");
            var saved=town.CaptureWork();
            int wood=local.Wood;
            town=Create();town.RestoreWork(saved);
            town.ModernStageOverride=(int)TownModernStage.Metropolis;
            Check(saved.SequenceEqual(town.CaptureWork()) && local.Wood==wood &&
                job==Quote(Sheet(CityContractLedger.Modern,0),town.ActiveModernSites[0].Progress,true),
                "paid tower reloaded incorrectly");
            town.ModernStageOverride=(int)TownModernStage.Historic;
            Quote(updated,0,false);
            Report($"PAID tower={job} address={tower.ContractIndex}->{updated.ContractIndex} paid=10 reload={saved.Length} wood={wood}");
            town.AdvanceUrbanGrowth(1500,home.Population);
            Quote(ring,0,false);
            Check(town.InnerWallDemolished || town.TryDemolishInnerWall(1),"inner wall not released");
            for(int i=0;i<200 && !town.InnerWallCleared;i++)town.AdvanceUrbanGrowth(.25f,home.Population);
            town.AdvanceUrbanGrowth(.25f,home.Population);
            var infill=Sheet(CityContractLedger.Reclaimed);
            var rebuild=town.ReclaimedLots[infill.ContractSource.Slot];
            long reclaimed=Quote(infill,rebuild.Progress,true);
            Check(street!=reclaimed && reclaimed!=job,"infill job collision");
            town.AdvanceUrbanGrowth(90,home.Population);
            Quote(infill,0,false);
            town.ModernStageOverride=(int)TownModernStage.Metropolis;
            town.AdvanceModernConstruction(4500,home.Population,false);
            Quote(updated,0,false);
            Check(town.ModernCompletedBlocks==1 && town.People.Length==0,"unobserved tower work");
            Report($"PAID ring={street} reclamation={reclaimed} completed={town.CountCompletedReclaimedLots()} tower=1 wood={local.Wood}");

            // Simulate a newly posted grade, a paused project, a changed
            // target and an opening for each of the six production slots.
            var profile=new EeCityMilitaryProfile(city.Id);
            city.GetOrCreate().ee_facilities=profile;
            int prior=local.Wood;
            foreach(var slot in profile.Slots)
            {
                var kind=(CityBuildingKind)((int)CityBuildingKind.Barracks+(int)slot.Kind);
                slot.BuildTarget=4;slot.BuildProgress=.43f;slot.Workers=2;
                var old=new CityBuilding{Kind=kind,Facility=new CityFacility(kind,4,2,workers:3)};
                long id=Quote(old,slot.BuildProgress,true);
                Check(town.TryConstructionOrder(old,out _,out int assigned,out _,out _,out _) && assigned==2,
                    "military workforce exceeded the live payroll");
                slot.Workers=0;
                Quote(old,0,false);
                slot.Workers=3;slot.BuildProgress=.83f;
                Quote(old,0,false);
                slot.BuildProgress=.45f;slot.BuildTarget=5;
                Quote(old,0,false);
                var next=new CityBuilding{Kind=kind,Facility=new CityFacility(kind,5,2,workers:3)};
                Check(id!=Quote(next,slot.BuildProgress,true),"military job reused after upgrade");
                slot.Level=5;slot.BuildTarget=0;slot.BuildProgress=0;
                Quote(next,0,false);
            }
            Check(prior==local.Wood && stores.Camp.Wood==prior && stores.RealmStock(realm.Id).Wood==prior,
                "quoting slots changed a warehouse");
            Report($"PAID military fixture slots={profile.Slots.Length} stale=24 duplicate debits=0");
        }
    }
}
#endif
