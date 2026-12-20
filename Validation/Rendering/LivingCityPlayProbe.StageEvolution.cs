// -cityMode StageEvolution. Read the panorama's own off-world render target,
// not the unrelated game camera. Reuse the same survey across all chapters.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        sealed class ChronicleBend : ICityGroundLimits
        {
            public bool IsWater(double x,double y)=>Math.Abs(y-430-68*Math.Cos(x/126))<42;
            public bool IsSteep(double x,double y)=>x<-900 && y>150;
            public bool StopRoad(double x,double y)=>IsSteep(x,y);
        }

        static void ChronicleShot(CityViewStage stage,string name)
        {
            var old=RenderTexture.active;
            var rt=stage.Texture;
            var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false,false);
            try
            {
                RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                image.Apply(false);
                var data=image.GetRawTextureData<byte>();
                int magenta=0;
                int high=0,low=255;
                for(int i=0;i+2<data.Length;i+=3*11)
                {
                    high=Math.Max(high,data[i+1]);low=Math.Min(low,data[i+1]);
                    if(data[i]>230 && data[i+1]<21 && data[i+2]>225)magenta++;
                }
                Check(high>low+68 && magenta<12,$"panorama image {name} contrast {high-low} magenta {magenta}");
                File.WriteAllBytes(Path.Combine(Folder,name+".png"),image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=old;
                UnityEngine.Object.Destroy(image);
            }
        }

        static void CheckHomeTowers()
        {
            int models=0;
            foreach(var culture in new[]{"Huaxia","France","Egypt","Zulu","Japan"})
            foreach(int variant in new[]{0,1,2,3,4,5})
            {
                var low=CityStreetHouses.Build(culture,5,CityBuildingKind.House,variant,true);
                float lowY=low.bounds.size.y;
                Check(lowY>2 && lowY<11 && low.bounds.size.x<12 && low.bounds.size.z<12,"invalid single-storey home");
                UnityEngine.Object.Destroy(low);
                models++;
                foreach(int n in new[]{6,14,32})
                foreach(int level in new[]{0,1,2})
                {
                    var plot=new CityBuilding{Kind=CityBuildingKind.House,Storeys=n,Width=32,Depth=16};
                    Check(CityLandmarkSpec.Fits(plot,5),"renewed domestic plot has no upper storeys");
                    var spec=new CityLandmarkSpec(plot,variant,0,level,CityModernModels.StyleOf(culture),false);
                    var mesh=new CityLandmarkGeometry(spec).Build(false);
                    var size=mesh.bounds.size;
                    Check(size.x<=32.1f && size.z<=16.1f && size.y>lowY && size.y>=2.8f*n &&
                        size.y<=spec.MaxHeight+.1f && mesh.vertexCount==mesh.uv.Length,
                        $"invalid {culture} rise n={n} v={variant} level={level} size={size}");
                    UnityEngine.Object.Destroy(mesh);models++;
                }
            }
            Report($"home levels=1/6/14/32 models={models} cultures=5 PASS");
        }

        static async Task CheckStageEvolution()
        {
            const string family="Huaxia";
            var source=new CitySite{Terrain=new ChronicleBend(),HalfExtent=3600,Seed=8521,Form=CityForm.Grid};
            source.AddTrunks(-.37,.88,2.6,-1.55);
            CheckHomeTowers();
            var sizes=CityViewStage.MeasureModels(family);
            var growth=new CityGrowth(CityChronicle.Preview(source,MetropolitanStyle.Imperial));
            using var stage=new CityViewStage(1600,900){ConstructionDuration=1.25f};
            stage.SetGateNation(site,demo);
            CityPoint? original=null;
            int used=0,maxCranes=0,maxScaffolds=0;
            bool craneShot=false;
            for(int chapter=1;chapter<=CityChronicle.StageCount;chapter++)
            {
                var plan=CityChronicle.Plan(chapter);
                var layout=await Task.Run(()=>
                {
                    for(;used<plan.Count;used++)growth.Grow(plan[used].era,plan[used].population);
                    return CityLayout.Build(growth,sizes,new[]{new CityFacility(CityBuildingKind.TownCentre)});
                });
                int before=growth.Graph.Edges.Count;
                int paid=layout.Lots.Sum(l=>l.Buildings.Count(b=>b.Construction>0));
                var timer=System.Diagnostics.Stopwatch.StartNew();
                stage.Load(growth,layout,family,chapter>1);
                double loaded=timer.Elapsed.TotalMilliseconds;
                var seat=growth.Chronicle.Seat;
                if(chapter>=3)
                {
                    original??=seat;
                    Check(seat.HasValue && original.Equals(seat),"protected hall moved");
                    Check(chapter==3 || stage.PreservedBuildings>0,"all historic plots changed");
                }
                Check(chapter==1?!stage.UnderConstruction:
                    stage.UnderConstruction && stage.ConstructionProgress==0 && stage.ConstructionSites>0,
                    "wrong construction trigger at "+chapter);
                var centre=seat??source.Centre;
                stage.Focus(stage.WorkFocus??centre,chapter<3?100:chapter<6?172:325);
                int frames=0,scaffolds=0,cranes=0;
                float p=stage.ConstructionProgress;
                do
                {
                    stage.Tick();
                    Check(stage.ConstructionProgress>=p && stage.ConstructionProgress<=1,"progress reversed");
                    p=stage.ConstructionProgress;
                    scaffolds=Math.Max(scaffolds,stage.ScaffoldsDrawn);
                    cranes=Math.Max(cranes,stage.CranesDrawn);
                    if(chapter>=7 && !craneShot && stage.CranesDrawn>0 && p>=.55f)
                    {
                        ChronicleShot(stage,"skyline-cranes");
                        craneShot=true;
                    }
                    if(chapter==3 && p>=.53f && p<.85f && stage.ScaffoldsDrawn>0 &&
                        !File.Exists(Path.Combine(Folder,"old-town-works.png")))ChronicleShot(stage,"old-town-works");
                    Check(++frames<1800,"construction stalled");
                    await Awaitable.NextFrameAsync();
                } while(stage.UnderConstruction);
                Check(p==1 && stage.ScaffoldsDrawn==0 && stage.CranesDrawn==0,"stale works");
                Check(chapter<6 || stage.HeritageCount==layout.PreservedGates.Count && stage.HeritageCount>0,"lost heritage");
                Check(growth.Graph.Edges.Count==before && source.Style==MetropolitanStyle.Auto &&
                    paid==layout.Lots.Sum(l=>l.Buildings.Count(b=>b.Construction>0)) &&
                    paid==stage.PioneerConstructionCount,"preview mutated live building state");
                Report($"stage={chapter} load={loaded:F1}ms buildings={stage.BuildingCount} sites={stage.ConstructionSites} kept={stage.PreservedBuildings} landmarks={stage.LandmarkCount} gates={stage.HeritageCount} metro={stage.MetroCount} frames={frames} scaffold={scaffolds} cranes={cranes}");
                maxCranes=Math.Max(cranes,maxCranes);
                maxScaffolds=Math.Max(scaffolds,maxScaffolds);
                stage.Focus(centre,chapter<3?210:chapter<=5?440:940);
                stage.Tick();ChronicleShot(stage,$"chapter-{chapter}");
                if(chapter==6 && layout.PreservedGates.Count>0)
                {
                    var gate=layout.PreservedGates[0];
                    stage.Focus(gate.Position,56);
                    stage.Orbit(-17-(float)gate.Along.Angle*Mathf.Rad2Deg,-12);
                    stage.Tick();ChronicleShot(stage,"preserved-gate");
                    CheckFlagPixels(stage.ProbeStandard,site.City,"protected-gate");
                    // FromPlan keeps the yaw of the gate visit above.
                    stage.FromPlan(gate.Position+gate.Along.Perp*6,19);
                    stage.Orbit(9,8);
                    stage.Tick();ChronicleShot(stage,"preserved-standard");
                    stage.Focus(gate.Position,1200);
                    stage.Tick();
                    Check(stage.ProbeDistantStandard(gate.Position),"protected gate lost its flag in the overview");
                }
                if(chapter==8)
                {
                    Check(stage.LandmarkCount>0 && stage.MetroCount>0,"missing urban landmarks or station entrances");
                    stage.Focus(centre,115);
                    stage.Tick();ChronicleShot(stage,"historic-hall");
                    var homes=layout.Lots.SelectMany(x=>x.Buildings).Where(b=>b.Landmark==CityLandmarkKind.None).ToArray();
                    var court=homes.Where(b=>b.Kind==CityBuildingKind.Midrise && b.Width>21 &&
                        b.Storeys>=5 && b.Storeys<=8).OrderBy(b=>b.Centre.Length).FirstOrDefault();
                    var tower=homes.Where(b=>b.Kind==CityBuildingKind.Highrise && b.Storeys>=30)
                        .OrderByDescending(b=>b.Storeys).FirstOrDefault();
                    Check(court!=null && tower!=null,"missing courtyard or ordinary tower");
                    stage.Focus(court.Centre,89);
                    stage.Orbit(-35-(float)court.Axis.Angle*Mathf.Rad2Deg,-7);
                    stage.Tick();ChronicleShot(stage,"housing-court");
                    stage.Focus(tower.Centre,245);
                    stage.Orbit(-40-(float)tower.Axis.Angle*Mathf.Rad2Deg,-15);
                    stage.Tick();ChronicleShot(stage,"housing-highrise");
                    stage.Focus(new CityPoint(0,470),252);
                    stage.Tick();ChronicleShot(stage,"riverbank");
                    stage.Frame(2050);
                    stage.Tick();ChronicleShot(stage,"distant-skyline");
                    stage.Load(growth,layout,family,true);
                    Check(!stage.UnderConstruction && stage.ConstructionProgress==1,"ordinary refresh triggered construction");
                }
            }
            Check(maxScaffolds>0 && maxCranes>0 && craneShot,"missing moving site equipment");
            var prior=new CityGrowth(CityChronicle.Preview(source,MetropolitanStyle.Imperial));
            foreach(var step in CityChronicle.Plan(1))prior.Grow(step.era,step.population);
            stage.Load(prior,CityLayout.Build(prior,sizes),family);
            stage.Tick();
            Check(!stage.UnderConstruction && stage.ConstructionSites==0,"backward jump is not an upgrade");
            Report("StageEvolution PASS 8 stages including ground, real models, distant mesh and construction");
        }
    }
}
#endif
