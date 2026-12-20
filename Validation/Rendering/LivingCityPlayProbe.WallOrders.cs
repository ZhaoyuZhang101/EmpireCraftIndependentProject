// Part of -cityMode PaidWorks. All timber, maps, residents and files are
// isolated from the running campaign and the player's save directory.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static byte[] WallChart(CityGrowth city,CityLayout layout,string name)
        {
            int size=900;
            double half=CityMapRaster.Extent(city,layout);
            byte[] raw=CityMapRaster.Render(city,layout,size,half,true);
            var tex=new Texture2D(size,size,TextureFormat.RGBA32,false,false);
            try
            {
                tex.LoadRawTextureData(raw);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(Folder,name+".png"),tex.EncodeToPNG());
            }
            finally { UnityEngine.Object.Destroy(tex); }
            return raw;
        }

        static void WallPanorama(CityGrowth city,CityLayout layout,string family,string name,
            bool distant=false,CityStreetWallPlan.Portal? gate=null)
        {
            // Use a separate camera per view. Instanced draw commands submitted
            // for a previous view remain alive until the Unity frame ends.
            using var stage=new CityViewStage(1600,900);
            stage.Load(city,layout,family);
            if(gate.HasValue)
            {
                var door=gate.Value;
                stage.FromPlan(door.Centre,17);
                stage.Orbit(18+(float)Math.Atan2(-door.Outside.X,-door.Outside.Y)*Mathf.Rad2Deg,-29);
            }
            else if(distant)stage.Frame(735);
            else
            {
                stage.FromPlan(city.Site.Centre,Math.Max(62,city.FrontageRadius*1.28));
                stage.Orbit(32,-18);
            }
            stage.Tick();
            Check(distant ? stage.DetailedBuckets==0 : stage.DetailedBuckets>0,"incorrect panorama detail "+name);
            ChronicleShot(stage,name);
            Report($"WALL {name} distance={stage.Distance:F1} nearBuckets={stage.DetailedBuckets} vertices={stage.VertexCount}");
        }

        static void CheckPioneerWall(TownSettlement town,CitySite parcel)
        {
            var site=town.Site;
            var city=site.City;
            var yard=FlatHarvestResources.Of(town.WorkWorld).CityStock(city.Id);
            int opening=yard.Wood;
            town.AdvanceDevelopment(.25,site.Population);
            Check(opening-yard.Wood==12 && town.FortificationWork==.25f &&
                town.TryFortificationOrder(0,out _,out int count,out float progress,out int tier) &&
                count==1 && tier==1 && Mathf.Abs(progress-1f/24)<1e-5f,"first wall kit or worker");
            var start=town.CapturePaidStreets();
            var first=CityGrowth.FromContracts(parcel,start,2);
            var future=CityGrowth.FromContracts(parcel,start,5);
            Check(first.Frontages.Count==start.Count && future.Frontages.Count==start.Count &&
                first.Frontages.All(a=>future.Frontages.Any(b=>a.ContractSource.Job==b.ContractSource.Job &&
                    a.Centre.Equals(b.Centre) && a.Axis.Equals(b.Axis) && a.Footprint.SequenceEqual(b.Footprint))),
                "later planning displaced a paid house");
            Report($"WALL core addresses unchanged era=2->5 count={start.Count}");
            var layout=CityLayout.Build(first);
            int unfinished=layout.WallWorks.Values.Count(x=>x.Fortifying && x.Unfinished);
            Check(start.WallTier==0 && start.Fortification.NewCircuit && layout.Fortification.NewCircuit &&
                layout.WallWorks.Values.Count(x=>x.Order!=null)==1 && unfinished>1 &&
                layout.WallWorks.Values.All(x=>x.Height<1f),"first hammer raised the entire perimeter");
            var early=WallChart(first,layout,"wall-first-kit");
            var gate=CityStreetWallPlan.Build(first)[0].Portals.First(p=>!p.WaterGate);
            Check(layout.WallAt(gate.Centre).FramedGate,"missing temporary gate frame");
            WallPanorama(first,layout,site.ArchitectureFamily,"wall-panorama-first");
            WallPanorama(first,layout,site.ArchitectureFamily,"wall-proxy-first",true);
            WallPanorama(first,layout,site.ArchitectureFamily,"wall-gate-first",gate:gate);
            town.AdvanceDevelopment(1,site.Population);
            Check(start.Signature==town.CapturePaidStreets().Signature && !town.StartFortifications(),
                "wall republished each frame or accepted a duplicate");
            town.AdvanceDevelopment(60,site.Population);
            var middle=town.CapturePaidStreets();
            var second=CityGrowth.FromContracts(parcel,middle,2);
            var partial=CityLayout.Build(second);
            var half=WallChart(second,partial,"wall-halfway");
            WallPanorama(second,partial,site.ArchitectureFamily,"wall-panorama-halfway");
            Check(middle.Signature!=start.Signature && middle.Fortification.Section==10 &&
                !town.TryFortificationOrder(0,out _,out _,out _,out _) &&
                partial.WallWorks.Values.Count(x=>x.Unfinished)<unfinished &&
                first.Graph.Encode().SequenceEqual(second.Graph.Encode()) && !early.SequenceEqual(half),
                "wall erection changed the street or retained an expired work face");
            StoreWallSlot(town,"wall-pioneer","开拓地 · 首圈城墙施工", "wall-halfway");
            town.AdvanceDevelopment(TownFortifications.TotalWork-town.FortificationWork,site.Population);
            var complete=town.CapturePaidStreets();
            var built=CityGrowth.FromContracts(parcel,complete,2);
            var end=CityLayout.Build(built);
            var after=WallChart(built,end,"wall-complete");
            WallPanorama(built,end,site.ArchitectureFamily,"wall-panorama-finished");
            WallPanorama(built,end,site.ArchitectureFamily,"wall-proxy-finished",true);
            WallPanorama(built,end,site.ArchitectureFamily,"wall-gate-finished",gate:gate);
            foreach(string level in new[]{"wall-proxy","wall-panorama","wall-gate"})
                Check(!File.ReadAllBytes(Path.Combine(Folder,level+"-first.png"))
                    .SequenceEqual(File.ReadAllBytes(Path.Combine(Folder,level+"-finished.png"))),
                    level+" unchanged on completion");
            Check(!complete.Fortification.Active && complete.Fortification.PreviousTier==1 &&
                end.WallWorks.Values.All(x=>!x.Unfinished && x.Order==null) && !after.SequenceEqual(half) &&
                opening-yard.Wood==12 && town.People.Length==0,"unattended starter wall did not finish once");
            Report($"WALL pioneer timber=12 sections=0,10,20 low={unfinished} street stable workers=1 visitors=0");
        }

        static void CheckExpansionCircuits(TownSettlement town,CitySite parcel)
        {
            var home=town.Site;
            var stock=FlatHarvestResources.Of(town.WorkWorld).CityStock(home.City.Id);
            int elapsed=0;
            CityGrowth Chart()=>CityGrowth.FromContracts(parcel,town.CapturePaidStreets(),2);
            var founding=Chart();
            var core=founding.Walls.Single(w=>w.PioneerRing==0);
            var original=founding.Frontages.ToArray();
            Check(founding.Walls.Count==1,"unpaid expansion walls appeared");
            for(int i=1;i<=2;i++)
            {
                var ring=town.ExpansionRings[i-1];
                while((!ring.Started || ring.BuildingSection<8) && elapsed<4400)
                {
                    town.AdvanceDevelopment(.5,home.Population);
                    elapsed++;
                }
                var city=Chart();
                var bill=city.Contracts.WallOrder(i);
                var layout=CityLayout.Build(city);
                var moving=layout.WallWorks.Values.Where(w=>w.Order!=null && w.Circuit==i).ToArray();
                Check(bill.Active && bill.Section==ring.BuildingSection && moving.Length==1 &&
                    Math.Abs(bill.Progress-ring.SectionProgress(bill.Section))<1e-5f &&
                    town.TryFortificationOrder(i,bill.Section,out long job,out int hands,out _,out int tier) &&
                    job==bill.Job && hands==1 && tier==i+1,"missing paid ring or labour "+i);
                Check(city.Walls.Count==i+1 && city.Walls.Single(w=>w.PioneerRing==0).Outline.SequenceEqual(core.Outline) &&
                    original.All(b=>city.Frontages.Any(n=>b.ContractSource.Job==n.ContractSource.Job &&
                        b.Footprint.SequenceEqual(n.Footprint))),"expansion displaced the founder");
                Check(city.Frontages.Count==city.Contracts.Count && city.Frontages.All(b=>!CityLayout.OnWall(city,b.Footprint) &&
                    !CityLayout.OnRoad(city.Graph,b.Footprint)),"ring through a paid roof");
                foreach(var line in CityStreetWallPlan.Build(city))
                {
                    Check(line.Portals.Count>0,"sealed ring");
                    foreach(var e in city.Graph.Edges.Where(e=>e.Alive))
                    {
                        var a=city.Graph.PA(e);var b=city.Graph.PB(e);
                        var verge=(b-a).Normalized.Perp*(city.Graph.PavedHalfWidth(e.Class)*.98);
                        Check(!line.Blocks(a,b,0,null) && !line.Blocks(a+verge,b+verge,0,null) &&
                            !line.Blocks(a-verge,b-verge,0,null),"ring obstructs an accepted street");
                    }
                }
                int before=stock.Wood;
                var save=town.CaptureWork();
                town.RestoreWork(save);
                Check(stock.Wood==before && town.CapturePaidStreets().Signature==city.Contracts.Signature &&
                    town.TryFortificationOrder(i,bill.Section,out long restored,out _,out float progress,out _) &&
                    restored==bill.Job && progress==bill.Progress,"expansion receipt lost after town reload");
                WallPanorama(city,layout,home.ArchitectureFamily,"wall-expansion-"+i);
                Report($"WALL expansion={i} tier={bill.TargetTier} section={bill.Section} progress={bill.Progress:F3} job={bill.Job} "+
                    $"workers=1 roofs={city.Frontages.Count} address=stable open=clear reload={save.Length} debit=0");
            }
            town.AdvanceDevelopment(5600-elapsed*.5,home.Population);
            var full=Chart();
            Check(full.Walls.Count==3 && full.Contracts.WallOrder(2).PreviousTier==3 &&
                CityLayout.Build(full).WallWorks.Values.All(w=>!w.Unfinished && w.Order==null),"unfinished expansion lines");
            WallPanorama(full,CityLayout.Build(full),home.ArchitectureFamily,"wall-expansion-complete");
        }

        static void StoreWallSlot(TownSettlement town,string dir,string label,string image)
        {
            var site=town.Site;
            var world=site.City.World;
            var map=world.Map;
            var data=town.CaptureWork();
            map.TownWork[site.Key]=data;
            string folder=Directory.CreateDirectory(Path.Combine(Folder,dir)).FullName;
            string core=Path.Combine(folder,"core.ecs"),path=Path.Combine(folder,"world.orbis");
            File.WriteAllBytes(core,EmpireSave.Encode(world));
            FlatSave.WriteAtomic(path,map);
            File.Copy(Path.Combine(Folder,image+".png"),Path.Combine(folder,"thumb.png"),true);
            var loaded=FlatSave.Read(path);
            var restored=EmpireSave.Decode(File.ReadAllBytes(core),loaded);
            Check(loaded.TownWork[site.Key].SequenceEqual(data) && restored.Cities[site.City.Id].Tile==site.Tile &&
                FlatHarvestResources.Of(loaded).CityStock(site.City.Id).Wood==FlatHarvestResources.Of(map).CityStock(site.City.Id).Wood,
                "wall save did not retain its site and warehouse");
            File.WriteAllText(Path.Combine(folder,"meta.json"),FlatWorldApp.WallProbeMetadata(label,world));
            Report($"WALL checkpoint={dir} city={site.Key} bytes={data.Length} tier={town.FortificationTargetTier} section={town.FortificationBuildingSection}");
        }

        static void CheckWallReinforcement(EmpireWorld world,City seat)
        {
            var map=world.Map;
            var city=seat;
            Check(SettlementGround.TryFooting(map,city.Tile,false,out var ground),"wall test seat");
            var home=new TownSite(city.Id,city.Tile,city.Name,city.Realm.Name,false,1,ground,city);
            var resources=FlatHarvestResources.Of(map);
            var yard=resources.CityStock(city.Id);
            TownSettlement Create()
            {
                var state=new TownSettlement(home.Name,Vector2.zero,true,false,home.Key);
                state.BindWorksite(map,home,city.Realm.Id,city.Id);
                state.ModernStageOverride=(int)TownModernStage.Historic;
                return state;
            }
            var town=Create();
            void Timber(int count)=>FlatHarvestResources.StoreCargo(map,city.Realm.Id,city.Id,new TownCargo{Wood=count});
            Check(yard.Wood==0 && !town.StartFortifications(),"unpaid wall at an empty warehouse");
            Timber(11);
            Check(!town.StartFortifications() && yard.Wood==11,"partial timber payment");
            Timber(1);
            Check(town.StartFortifications() && !town.StartFortifications() && yard.Wood==0,"double wall foundation");
            float homeWork=town.Current.Done;
            town.AdvanceDevelopment(120,home.Population);
            Check(town.CompletedFortificationTier==1 && town.Current.Done==homeWork &&
                !town.TryUpgradeFortifications(),"wall shift was spent twice or reinforcement was free");
            Timber(24);
            Check(town.TryUpgradeFortifications() && !town.TryUpgradeFortifications() && yard.Wood==12,
                "duplicate second-tier deposit");
            var pending=town.CaptureWork();
            town=Create();town.RestoreWork(pending);
            Check(pending.SequenceEqual(town.CaptureWork()) && !town.TryUpgradeFortifications() && yard.Wood==12,
                "first strike charged twice after reload");
            town.AdvanceDevelopment(22.5,home.Population);
            var current=town.CaptureFortification();
            Check(current.Active && !current.Pioneer && !current.NewCircuit &&
                current.PreviousTier==1 && current.TargetTier==2 && current.Section==2 && current.Progress==.5f &&
                town.TryFortificationOrder(2,out long job,out int workers,out _,out _) &&
                workers==1 && current.Job==job && town.Current.Done==homeWork,"second-tier gate labour");
            var site=new CitySite{Seed=731,HalfExtent=680,Terrain=new CityViewTerrain(town,680)};
            var chart=new CityGrowth(site);
            chart.Grow(1,1000);chart.Grow(2,9600);
            CityLayout Sheet()
            {
                var snap=CityFacilitySnapshot.Capture(home,town,false);
                var layer=CityLayout.Build(chart);
                CityFacilitySnapshot.Publish(new CityViewResult{City=chart,Layout=layer},snap);
                Check(layer.Fortification.Signature==town.CaptureFortification().Signature &&
                    layer.WallWorks.Values.Count(x=>x.Order!=null)==1,"reinforcement did not resolve one standing work face");
                return layer;
            }
            var active=Sheet();
            WallChart(chart,active,"wall-reinforcement");
            StoreWallSlot(town,"wall-manual","母城 · 二级城门加固","wall-reinforcement");
            var data=town.CaptureWork();
            town=Create();town.RestoreWork(data);
            Check(data.SequenceEqual(town.CaptureWork()) && current.Job==town.CaptureFortification().Job &&
                !town.TryUpgradeFortifications() && yard.Wood==12,"active wall reload lost the gate");
            double people=city.Population;
            city.Population=0;
            town.AdvanceDevelopment(30,home.Population);
            Check(town.FortificationUpgradeWork==22.5f && town.TryFortificationOrder(2,out _,out workers,out _,out _) &&
                workers==0,"absent workers credited masonry");
            city.Population=people;
            town.AdvanceDevelopment(157.5,home.Population);
            Check(town.CompletedFortificationTier==2 && !town.TryFortificationOrder(2,out _,out _,out _,out _) &&
                town.TryUpgradeFortifications() && !town.TryUpgradeFortifications() && yard.Wood==0,
                "expired job or missing final deposit");
            town.AdvanceDevelopment(126,home.Population);
            Check(town.FortificationSectionTier(9)==3 && town.FortificationSectionTier(10)==2 &&
                town.CaptureFortification().Progress==.5f,"third-tier courses");
            var third=Sheet();
            WallChart(chart,third,"wall-third-tier");
            var span=third.WallWorks.Values.Single(x=>x.Order!=null);
            using(var stage=new CityViewStage(1600,900))
            {
                stage.Load(chart,third,home.ArchitectureFamily);
                stage.FromPlan(span.Order.Centre,23);
                stage.Orbit(27+(float)Math.Atan2(-span.Outside.X,-span.Outside.Y)*Mathf.Rad2Deg,-22);
                stage.Tick();
                ChronicleShot(stage,"wall-panorama-third-tier");
            }
            town.AdvanceDevelopment(114,home.Population);
            Check(town.CompletedFortificationTier==3 && !town.TryUpgradeFortifications() &&
                town.Current.Done==homeWork && town.People.Length==0 &&
                yard.Wood==0 && resources.Camp.Wood==0 && resources.RealmStock(city.Realm.Id).Wood==0,
                "completed or paused wall charged a duplicate shift");
            Report("WALL manual kits=12+12+12 work=120+180+240 gate=2@0.50 tier3=10@0.50 empty+pause+reload+max passed duplicate=0 sharedHouseWork=0");
        }
    }

    public sealed partial class FlatWorldApp
    {
        internal static string WallProbeMetadata(string title,EmpireWorld world)
        {
            return JsonUtility.ToJson(new SlotMeta
            {
                name=title,seed=world.Map.Seed,savedAt=DateTime.Now.Ticks,
                year=world.Year,month=world.Month%12,realms=world.LiveRealms.Count,
                biggest=world.LiveRealms.First().Name,width=world.Map.Width,height=world.Map.Height,
                auto=false,core=true
            });
        }
    }
}
#endif
