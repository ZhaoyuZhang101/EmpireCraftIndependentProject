// -cityMode FacilityWorks. Only the disposable replay receives a charter
// and a cargo. All work and payments use the ordinary campaign simulation.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckFacilityWorks()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=-1;
            int models=0;
            foreach(var kind in new[]{CityBuildingKind.NavalDockyard,CityBuildingKind.FishingDock,
                CityBuildingKind.Quarry,CityBuildingKind.IronMine,CityBuildingKind.GoldMine})
            {
                bool shoreline=CityModernModels.QuayWorks(kind);
                var size=CityFacility.Size(kind);
                for(int i=1;i<=9;i++)
                {
                    var shell=CityModernModels.WorkShell(kind,1,i,false,true);
                    float deck=CityModernModels.SiteDeck(kind,1,i);
                    Check(shell.vertices.Count(v=>Mathf.Abs(v.y-deck)<.001f &&
                        (shoreline ? v.z>3 : v.z< -3))>=4,"missing scaffold "+kind+" "+i);
                    if(i%3==2)
                    {
                        var window=CityModernModels.Facility(kind,1,i/3+1,site.Family,true);
                        Check(Math.Abs(window.bounds.size.x-size.width)<.01 &&
                            Math.Abs(window.bounds.size.z-size.depth)<.01,"shifted facility footprint "+kind);
                        models++;
                    }
                    models++;
                }
            }
            Report($"FACILITY models={models} supported shore and mine decks");
            var store=FlatHarvestResources.Of(app.World);
            var seats=demo.ChartSites.Where(s=>!s.Village && s.Rural==null && s.Scale>0 &&
                s.City?.Alive==true && s.Population>200 && demo.DevelopmentAt(s.Key)?.FacilityWorks!=null)
                .OrderByDescending(s=>s.Key==site.Key).ThenBy(s=>s.Key).ToArray();
            bool Surveyed(TownSite home)=>EC.CityGatheringSites.TryGetSurvey(home.City,out _,out _,out _,out _);
            int openings=0,unsurveyed=0;
            foreach(var home in seats)
            {
                bool before=Surveyed(home);
                var state=demo.DevelopmentAt(home.Key);
                CityFacilitySnapshot.Capture(home,state,false);
                Check(before==Surveyed(home),"camera started prospecting in "+home.Key);
                if(!before)unsurveyed++;
                foreach(var kind in new[]{CityBuildingKind.Quarry,CityBuildingKind.GoldMine,CityBuildingKind.IronMine})
                    if(state.FacilityWorks.TryGet(kind,out var mine))
                    {
                        Check(mine.Built==1 && !mine.Pending,"opening mine was charged again");
                        openings++;
                    }
            }
            Report($"FACILITY seats={seats.Length} unsurveyed={unsurveyed} extra surveys=0 opening mines={openings}");
            var seat=seats.First(s=>TownSettlement.StreetAcademy(s.City)==null);
            var town=demo.DevelopmentAt(seat.Key);
            var city=seat.City;
            SupplyCivicWorks(town);
            var world=city.World;
            var local=store.CityStock(city.Id);
            var country=store.RealmStock(city.Realm.Id);
            const CityBuildingKind campus=CityBuildingKind.Academy,dock=CityBuildingKind.FishingDock;
            float ppt=Mathf.PI*2/app.World.Width/seat.Scale;
            double midday=.5-seat.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            await CentreOn(seat.Location,ppt*.72f);
            await Wait(()=>demo.CityMaps?.SurveyCurrent(town)==true,"opening campus district",100);
            double day=app.CalendarDay;
            void SupplyCivicWorks(TownSettlement state)
            {
                SupplyRemainingLots(state);
                // Non-camp towns automatically commission their first wall
                // on the next shift after completing the municipal queue.
                // Account for this kit before taking the facility baseline.
                var home=state.Site;
                if(state.FortificationsStarted || home.Village || state.CampFortifications(home.ArchitectureFamily))return;
                var balance=store.CityStock(home.City.Id);
                int before=balance.Wood,kit=state.WallTimber;
                FlatHarvestResources.StoreCargo(app.World,home.City.Realm.Id,home.City.Id,new TownCargo{Wood=kit});
                state.AdvanceDevelopment(.25,home.Population);
                Check(state.FortificationTargetTier==1 && state.FortificationWork>0 && balance.Wood==before,
                    $"first wall payment #{home.Key} stock={before}+{kit} -> {balance.Wood}");
                Report($"CIVIC #{home.Key} automatic wall kit={kit} net warehouse={balance.Wood-before}");
            }
            void Advance(TownSettlement state,double interval)
            {
                state.AdvanceTo(day,0);
                day+=interval;
                state.AdvanceTo(day,1);
            }
            CityFacilityWorks.Order Get(TownSettlement state,CityBuildingKind kind)
            {
                Check(state.FacilityWorks.TryGet(kind,out var order),"no facility order "+kind);
                return order;
            }
            void ToStage(TownSettlement state,CityBuildingKind kind,int phase)
            {
                for(int i=0;i<200;i++)
                {
                    var order=Get(state,kind);
                    if(phase==0 ? !order.Pending : order.Phase==phase && order.Funded)return;
                    Advance(state,.29);
                }
                var stalled=Get(state,kind);
                Check(false,$"stalled {kind} phase={stalled.Phase} work={stalled.Work} paid={stalled.Paid}");
            }
            CityBuilding School()=>demo.CityMaps?.StreetPlan(seat.Key)?.Layout.Facilities.SingleOrDefault(b=>b.Kind==campus);
            async Task<CityBuilding> Publish(int tier,int phase,string label)
            {
                await Wait(()=>demo.CityMaps?.SurveyCurrent(town)==true &&
                    School()?.Facility?.Tier==tier && School().Facility.Construction==phase,
                    "street publication "+label,100);
                await Frames(8);
                var b=School();
                Check(!demo.InStreets && b.Facility.WorkId==Get(town,campus).Job,"wrong published charter");
                Report($"CAMPUS {label} level={tier} phase={phase} at={b.Centre} job={b.Facility.WorkId} "+
                    $"work={Get(town,campus).Work:F4} stock={local.Wood}/{local.Stone}");
                Shot("facility-"+label);
                return b;
            }

            Check(EC.AW3Systems.Enabled && world.AW3?.Schools!=null,"AW3 schools unavailable");
            var record=new EC.AW3AcademyRecord{AcademyId=world.AW3.TakeId(),SchoolId="facilities-probe",
                Name=seat.Name+"书院",CityId=city.Id,RealmId=city.Realm.Id,Level=1,FoundedMonth=world.Month};
            world.AW3.Schools.Academies.Add(record);
            town.RegisterFacilityWorks();
            int oldWood=local.Wood;
            local.Wood=0;
            Advance(town,1);
            Check(Get(town,campus).Work==0 &&
                !CityFacilitySnapshot.Capture(seat,town,false).Plots.Any(p=>p.Kind==campus),"unfunded campus appeared");
            local.Wood=oldWood;
            FlatHarvestResources.StoreCargo(app.World,city.Realm.Id,city.Id,new TownCargo{Wood=40,Stone=30,Grain=160});
            int timber=local.Wood,stone=local.Stone,realmWood=country.Wood,campWood=store.Camp.Wood;
            ToStage(town,campus,1);
            Check(local.Wood==timber-1 && local.Stone==stone-1 && country.Wood==realmWood-1 &&
                store.Camp.Wood==campWood-1,"school foundation bill");
            var start=await Publish(1,1,"foundations");
            var checkpoint=town.CaptureWork();
            var prior=Get(town,campus);
            var book=town.FacilityWorks;
            town.RestoreWork(checkpoint);
            var resumed=Get(town,campus);
            Check(book!=town.FacilityWorks && prior.Job==resumed.Job && prior.Work==resumed.Work && resumed.Funded,
                "facility bill did not survive a town reload");
            Advance(town,.25);
            Check(local.Wood==timber-1 && local.Stone==stone-1,"duplicate invoice after reload");
            ToStage(town,campus,2);
            var frame=await Publish(1,2,"frame");
            Check((frame.Centre-start.Centre).Length<.01,"moved site on reload");
            var centre=seat.Offset(new Vector2((float)frame.Centre.X,(float)frame.Centre.Y));
            await CentreOn(centre,ppt*15);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==seat.Key &&
                demo.Streets.Residents.Any(r=>r.Drawn && r.AtWork?.Facility?.WorkId==prior.Job),
                "chartered school crew",80);
            var people=demo.Streets.Residents.Where(r=>r.Drawn && r.AtWork?.Facility?.WorkId==prior.Job).ToArray();
            var visible=people[0].AtWork;
            Check(town.TryConstructionOrder(visible,out long job,out int hands,out float progress,out _,out _) &&
                prior.Job==job && people.Length<=hands && people.All(r=>r.Age>=18 && r.Age<=64),
                "unaccounted school workers");
            Report($"CAMPUS crew={people.Length}/{hands} job={job} progress={progress:F4}");
            Shot("facility-carpenters");
            await CentreOn(seat.Offset(people[0].Position),ppt*44);
            await Frames(24);
            Shot("facility-workbench");
            await CentreOn(seat.Location,ppt*.72f);
            ToStage(town,campus,3);
            await Publish(1,3,"roof");
            ToStage(town,campus,0);
            await Publish(1,0,"open");
            Check(local.Wood==timber-5 && local.Stone==stone-1,"incorrect school totals");
            record.Level=2;
            town.RegisterFacilityWorks();
            var priorCampus=CityFacilitySnapshot.Capture(seat,town,false).Plots.Single(p=>p.Kind==campus);
            Check(priorCampus.Tier==1 && priorCampus.Construction==0,"unpaid second campus level");
            ToStage(town,campus,1);
            await Publish(2,1,"extension");
            ToStage(town,campus,0);
            await Publish(2,0,"college");
            Check(local.Wood==timber-11 && local.Stone==stone-3,"incorrect college totals");

            var bank=seats.First(s=>s.City!=city && !store.FishingFleets.ContainsKey(s.City.Id) &&
                EC.CityGatheringSites.TryFind(s.City,GatheringKind.Fish,out _));
            var port=demo.DevelopmentAt(bank.Key);
            var harbour=bank.City;
            SupplyCivicWorks(port);
            var stock=store.CityStock(harbour.Id);
            FlatHarvestResources.StoreCargo(app.World,harbour.Realm.Id,harbour.Id,new TownCargo{Wood=60,Grain=90});
            int startWood=stock.Wood;
            double today=Math.Ceiling(Math.Max(store.LastGatherDay,world.Month*EC.EmpireRunner.DaysPerMonth));
            EC.CityGatheringSites.AdvanceFishing(harbour,today,false);
            EC.CityGatheringSites.AdvanceFishing(harbour,today+1,false);
            port.RegisterFacilityWorks();
            var fishing=CityFacilitySnapshot.Capture(bank,port,true);
            Check(stock.Wood==startWood-20 && fishing.Plots.Single(p=>p.Kind==dock).Construction==1 &&
                fishing.Plots.Single(p=>p.Kind==CityBuildingKind.FishingBoat).Construction==0,
                "paid quay and launch are not separate");
            ToStage(port,dock,2);
            Check(CityFacilitySnapshot.Capture(bank,port,false).Plots.Single(p=>p.Kind==dock).Construction==2,
                "quay skipped framing");
            ToStage(port,dock,3);
            ToStage(port,dock,0);
            Check(stock.Wood==startWood-20,$"duplicate harbour charge #{bank.Key} paid={startWood-stock.Wood} expected=20");
            Check(CityFacilitySnapshot.Capture(bank,port,false).Plots.Single(p=>p.Kind==dock).Construction==0,
                "completed quay is still under construction");
            Report($"QUAY #{bank.Key} first={startWood} dock=12 boat=8 final={stock.Wood} labour=9 stages=1,2,3,0");
        }
    }
}
#endif
