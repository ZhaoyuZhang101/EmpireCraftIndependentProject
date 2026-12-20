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
            // This settlement has one construction worker. Stop precisely
            // after the last roof; a longer batch could start its wall.
            int roofShifts=town.Lots.Sum(lot=>Mathf.CeilToInt(lot.Work/(.625f*.25f)));
            while(town.Current!=null && roofShifts-->0)town.AdvanceDevelopment(.25,home.Population);
            Check(town.Current==null,$"unfinished core after roof budget: {town.Completed} wood={local.Wood}");
            Check(!town.FortificationsStarted,"walls spent the core housing stock");
            CheckPioneerWall(town,parcel);
            town.AdvanceDevelopment(2600,home.Population);
            Quote(second,0,false);
            Check(town.Completed==town.Lots.Length && town.UrbanExpansionTier==0 &&
                town.FortificationWork>=TownFortifications.TotalWork,"core, wall or demand");
            Report($"PAID core={town.Completed} original={core} wood={local.Wood} idle visitors={town.People.Length}");
            var coreState=town.CaptureWork();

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
            for(int i=0;i<100 && town.ActiveFarmsteadCount==0;i++)town.AdvanceUrbanGrowth(.5f,home.Population);
            var farm=Sheet(CityContractLedger.Farmstead);
            int farmIndex=farm.ContractSource.Slot;
            float FarmProgress()=>town.FarmsteadProgress(town.Farmsteads[farmIndex]);
            long farmhouse=Quote(farm,FarmProgress(),true);
            Check(farmhouse!=job && farmhouse!=street && town.ActiveFarmsteadCount<=town.ConstructionShift(home.Population) &&
                Sheet(CityContractLedger.Modern,0).Centre.Equals(tower.Centre),"farm occupied a commissioned site");
            var saved=town.CaptureWork();
            int wood=local.Wood;
            town=Create();town.RestoreWork(saved);
            town.ModernStageOverride=(int)TownModernStage.Metropolis;
            Check(saved.SequenceEqual(town.CaptureWork()) && local.Wood==wood &&
                job==Quote(Sheet(CityContractLedger.Modern,0),town.ActiveModernSites[0].Progress,true),
                "paid tower reloaded incorrectly");
            var farmAgain=Sheet(CityContractLedger.Farmstead,farmIndex);
            Check(farmAgain.Centre.Equals(farm.Centre) && farmAgain.FrontageSlot==farm.FrontageSlot,
                $"farm slot {farm.FrontageSlot}->{farmAgain.FrontageSlot} centre {farm.Centre}->{farmAgain.Centre}");
            Check(farmhouse==Quote(farmAgain,FarmProgress(),true),"farm receipt changed on reload");
            Check(Sheet(CityContractLedger.Modern,0).Centre.Equals(tower.Centre),"tower moved on reload");
            town.ModernStageOverride=(int)TownModernStage.Historic;
            Quote(updated,0,false);
            Check(Sheet(CityContractLedger.Farmstead,farmIndex).Centre.Equals(farm.Centre),
                "removing cranes moved a farm");
            town.AdvanceUrbanGrowth(30,home.Population);
            var nextFarm=Sheet(CityContractLedger.Farmstead,farmIndex);
            Check(nextFarm.Construction>farm.Construction && farmhouse==Quote(nextFarm,FarmProgress(),true),
                "farm did not reach its next stage");
            Quote(farm,0,false);
            Report($"PAID farm={farmhouse} slot={farmIndex} phases={farm.Construction}->{nextFarm.Construction} progress={FarmProgress():F3} reload stable");
            Report($"PAID tower={job} address={tower.ContractIndex}->{updated.ContractIndex} paid=10 reload={saved.Length} wood={wood}");
            town.AdvanceUrbanGrowth(1500,home.Population);
            Quote(nextFarm,0,false);
            Check(FarmProgress()==1,"farm not finished");
            Quote(ring,0,false);
            Check(town.InnerWallDemolished || town.TryDemolishInnerWall(1),"inner wall not released");
            Check(!town.TryUpgradeFortifications(),"dismantled inner wall accepted an upgrade");
            if(!town.InnerWallCleared)
            {
                var stripping=CityGrowth.FromContracts(parcel,town.CapturePaidStreets(),2);
                var layer=CityLayout.Build(stripping);
                var work=layer.Fortification;
                Check(work.Removing && work.Active && layer.WallWorks.Values.Any(w=>w.Circuit==0 &&
                    w.Order?.Demolishing==true) && town.TryFortificationOrder(0,work.Section,out long removal,
                    out int hands,out _,out _) && hands==1 && removal==work.Job,"missing demolition crew");
                Report($"WALL dismantle section={work.Section} tier={work.TargetTier} workers=1 upgrade refused");
            }
            for(int i=0;i<200 && !town.InnerWallCleared;i++)town.AdvanceUrbanGrowth(.25f,home.Population);
            var cleared=CityGrowth.FromContracts(parcel,town.CapturePaidStreets(),2);
            Check(cleared.Walls.All(w=>w.PioneerRing!=0) && cleared.Walls.Any(w=>w.PioneerRing==1) &&
                !town.TryUpgradeFortifications(),"clearing the inner wall removed the middle circuit");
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

            // The same founder takes the other path. Allow the historic belt
            // to finish before the era change. No renderer or manual plan.
            town=Create();town.RestoreWork(coreState);
            CheckExpansionCircuits(town,parcel);
            Check(town.ActiveFarmsteadCount>0 && town.ModernPlannedBlockCount==0 && town.People.Length==0,
                "historic farm belt or premature tower");
            CityBuilding BuiltFarm()=>CityGrowth.FromContracts(parcel,town.CapturePaidStreets(),5).Frontages.First(b=>
                b.ContractSource.Job==farmhouse && b.Construction==0);
            var priorFarm=BuiltFarm();
            Check(EeCityWorks.TrySpend(city,local.Wood,0,0,0) && local.Wood==0,"empty local timber yard");
            var blocked=Create();blocked.RestoreWork(coreState);
            blocked.ModernStageOverride=(int)TownModernStage.Metropolis;
            blocked.TerrainProbeOverride=p=>p.sqrMagnitude>900 ? UrbanTerrainKind.SeaWater : UrbanTerrainKind.DryFlat;
            blocked.AdvanceModernConstruction(6000,home.Population,false);
            Check(blocked.ModernPlannedBlockCount==0,"island commissioned an offshore tower");
            blocked.TerrainProbeOverride=null;
            blocked.AdvanceModernConstruction(.25f,home.Population,false);
            Check(blocked.ModernPlannedBlockCount>0 && blocked.ActiveModernSites.Count==0,
                "ground change did not release a blocked survey");

            town.ModernStageOverride=(int)TownModernStage.Metropolis;
            town.AdvanceTo(20,1);town.AdvanceTo(25,1);
            Check(town.ModernPlannedBlockCount>0 && town.ModernCompletedBlocks==0 && town.ActiveModernSites.Count==0 &&
                local.Wood==0 && town.People.Length==0,"calendar survey charged an unfunded shift");
            FlatHarvestResources.StoreCargo(map,realm.Id,city.Id,new TownCargo{Wood=10});
            town.AdvanceTo(25.5,1);town.AdvanceTo(26,1);
            Check(town.ActiveModernSites.Count==1 && town.ModernCompletedBlocks==0 && local.Wood==0 &&
                stores.Camp.Wood==0 && stores.RealmStock(realm.Id).Wood==0,"automatic survey did not issue a single timber kit");
            var autoTower=Sheet(CityContractLedger.Modern,0);
            var autoSite=town.ActiveModernSites[0];
            float first=autoSite.Progress;
            Check(first>.08f && first<.5f && BuiltFarm().Centre.Equals(priorFarm.Centre),
                $"unpaid backlog or relocated farm after modernisation: first={first}");
            long receipt=Quote(autoTower,first,true);
            var data=town.CaptureWork();
            town=Create();town.RestoreWork(data);town.ModernStageOverride=(int)TownModernStage.Metropolis;
            Check(data.SequenceEqual(town.CaptureWork()) && town.ModernPlanPositions[0]==autoSite.LocalPos &&
                receipt==Quote(Sheet(CityContractLedger.Modern,0),first,true),"automatic work not restored");
            int phases=1<<autoTower.Construction;
            for(int day=27;day<65 && town.ActiveModernSites.Count>0;day++)
            {
                town.AdvanceTo(day,1);
                if(town.ActiveModernSites.Count==0)break;
                var rise=Sheet(CityContractLedger.Modern,0);
                phases|=1<<rise.Construction;
                Check(rise.Centre.Equals(autoTower.Centre) && receipt==Quote(rise,town.ActiveModernSites[0].Progress,true),
                    "active tower changed address or receipt while unattended");
            }
            Quote(autoTower,0,false);
            Check(town.ModernCompletedBlocks==1 && town.ActiveModernSites.Count==0 && town.People.Length==0 &&
                local.Wood==0 && phases==14 && BuiltFarm().Centre.Equals(priorFarm.Centre),
                $"automatic offscreen completion, stages={phases} done={town.ModernCompletedBlocks}");
            Report($"PAID automatic dry={town.ModernPlannedBlockCount} offshore=0 timber=10 stages=1,2,3,done first={first:F3} finished=1 farm stable visitors=0");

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
            CheckWallReinforcement(world,realm.Capital);
        }
    }
}
#endif
