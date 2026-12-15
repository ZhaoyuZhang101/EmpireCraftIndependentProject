// Editor play validation only. A second, disposable camera and city layer
// keep the large test plan separate from the actual world and its residents.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class CityMapLayer
    {
        internal void BindLandmarkSurvey(TownSite town,CityViewResult survey)
        {
            double extent=CityMapRaster.Extent(survey.City);
            entries.Add(town.Key,new Entry
            {
                Site=town,Kept=survey,KeptEra=survey.Era,ShownEra=survey.Era,
                Far=new Texture2D(1,1),Go=new GameObject("Fixture / publication"),
                Access=new CityStreetAccess(survey.City,survey.Layout,extent)
            });
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal TownAstarNavigation ValidationAstarForLandmarks=>navigation;
        internal Material ValidationStreetPaint=>surface;
        internal int ValidationSkylineModels=>skylineModels.Count;
        internal (int broad,int exact,int missed) ValidationSkylineCull()
        {
            int broad=0,exact=0,missed=0;
            foreach(var lot in plan.Layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(!IsSkyline(b))continue;
                var pos=P(b.Centre,.1f);
                float h=SkylineHeight(b);
                if(frame.Visible(pos+Vector3.up*(.5f*h),.6f*((float)(b.Width+b.Depth)+h)))broad++;
                if(SkylineInView(frame,b,pos,h)){exact++;continue;}
                foreach(var corner in b.Footprint)
                    if(frame.Viewport.Contains(frame.Screen(P(corner,.1f))) ||
                        frame.Viewport.Contains(frame.Screen(P(corner,h+.1f))))missed++;
            }
            return(broad,exact,missed);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        sealed class LandscapeFixture:ICityTerrain
        {
            public bool IsWater(double x,double y) =>
                Math.Abs(y-295-90*Math.Sin((x+1200)/380-3.16)-40*Math.Sin((x+1200)/150+1))<42;
            public bool IsSteep(double x,double y) =>
                (x-750)*(x-750)/(330*330)+(y+640)*(y+640)/(260*260)<1;
        }

        static CityViewResult MakeLandmarkSurvey()
        {
            var terrain=new LandscapeFixture();
            var input=new CitySite{Seed=7,Form=CityForm.Grid,Style=MetropolitanStyle.Manhattan,
                Terrain=terrain,HalfExtent=3600};
            input.AddTrunks(-Math.PI/2,Math.PI/2,Math.PI,0,Math.PI*.75);
            var jobs=new System.Collections.Generic.List<(int era,int population)>();
            int[] population={400,1500,16000,60000,160000,420000};
            for(int e=0;e<6;e++) jobs.Add((e,population[e]));
            return CityViewBuilder.Grow(input,"Fixture / river bend",jobs);
        }

        static CityBuilding[] SurveyLandmarks(CityViewResult result,bool full)
        {
            if(result.Error!=null)throw result.Error;
            var city=result.City;
            var buildings=result.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
            var marks=buildings.Where(b=>b.Landmark!=CityLandmarkKind.None).OrderBy(b=>b.Landmark).ToArray();
            Report($"{(full?"FIXTURE":"GAME")} {result.Name} population={result.Population} buildings={buildings.Length} "+
                $"landmarks={marks.Length} {string.Join(",",marks.Select(b=>b.Landmark))}");
            if(full)Check(marks.Select(b=>b.Landmark).Distinct().Count()==9,"incomplete landmark fixture");
            else
            {
                var retail=buildings.Where(CityLandmarkPlanner.AdaptedShop).ToArray();
                foreach(var b in retail)
                {
                    var key=CityLandmarkPlanner.DoorKey(city.Site.Seed,b.Centre);
                    var programme=CityInteriorProgram.Choose(b.Kind,result.Era,key,1);
                    Check(programme!=CityInteriorUse.Residence,"non-commercial shop front");
                    if(city.Field.Has(b.Centre,CityField.Core))
                        Check(b.Storeys<=5,"protected district height limit");
                    Check(!CityLayout.OnRoad(city.Graph,b.Footprint) && !CityLayout.OnWall(city,b.Footprint),"renewal overlap");
                    Check(CityLandmarkSpec.Fits(b,5),"invalid shop model");
                }
                Report($"RETAIL rebuilt={retail.Length} floors={string.Join(",",retail.Select(b=>b.Storeys))}");
                foreach(var group in result.Layout.Lots.GroupBy(l=>(l.Zone,l.Frontage)))
                {
                    var lots=group.ToArray();
                    int valid=lots.Count(l=>!city.Field.Has(CityGeometry.Centroid(l.Outline),CityField.Core|CityField.Park));
                    var stock=lots.SelectMany(l=>l.Buildings).GroupBy(b=>b.Kind).Select(g=>g.Key+"="+g.Count());
                    var empty=lots.Where(l=>l.Buildings.Count==0).Select(l=>Math.Abs(CityGeometry.SignedArea(l.Outline))).ToArray();
                    Report($"INVENTORY zone={group.Key} total={lots.Length} unprotected={valid} empty={empty.Length} "+
                        $"maxEmptyArea={(empty.Length==0?0:empty.Max()):F1} {string.Join(",",stock)}");
                }
            }
            foreach(var b in marks)
            {
                string name=b.Landmark.ToString();
                Check(CityLandmarkSpec.Fits(b,5) && !CityLandmarkSpec.Fits(b,2),"era or size leak "+name);
                Check(!CityLayout.OnRoad(city.Graph,b.Footprint) && !CityLayout.OnWall(city,b.Footprint),"road or wall overlap "+name);
                Check(!buildings.Any(other=>other!=b && Math.Abs(b.Centre.X-other.Centre.X)<170 &&
                    Math.Abs(b.Centre.Y-other.Centre.Y)<170 && CityGeometry.ConvexOverlap(b.Footprint,other.Footprint)),
                    "overlap with existing building "+name);
                if(b.Landmark==CityLandmarkKind.RailHall)Check(city.Station.HasValue &&
                    (b.Centre-city.Station.Value).Length<=185,"disconnected rail station");
                for(int i=-4;i<=4;i++)
                for(int j=-4;j<=4;j++)
                {
                    var p=b.Centre+b.Axis*(i*b.Width/8)+b.Axis.Perp*(j*b.Depth/8);
                    Check(!city.Site.Terrain.IsWater(p.X,p.Y) && !city.Site.Terrain.IsSteep(p.X,p.Y),"siting violation "+name);
                }
            }
            return marks;
        }

        static void CheckLandmarkModels(LivingCitySurface scene,CityBuilding[] marks)
        {
            var models=new Mesh[marks.Length];
            int total=0;
            var keys=new System.Collections.Generic.HashSet<ulong>();
            try
            {
                for(int i=0;i<marks.Length;i++)
                {
                    var b=marks[i];
                    var faces=new int[3];
                    for(int level=0;level<=2;level++)
                    {
                        var spec=new CityLandmarkSpec(b,i%6,1,level,CityModernModels.ModernStyle.West,false);
                        Check(keys.Add(spec.Key),"duplicate landmark mesh key");
                        var model=new CityLandmarkGeometry(spec).Build(false);
                        if(level==2)models[i]=model;
                        try
                        {
                            var size=model.bounds.size;
                            var uv=model.uv;
                            int n=(int)model.GetIndexCount(0)/3;
                            faces[level]=n;
                            total+=n;
                            Check(model.bounds.min.y>=-.05f && model.bounds.max.y<=spec.MaxHeight+.11f &&
                                size.x<=spec.Width+.12f && size.z<=spec.Depth+.12f && n>35 && n<=65000,
                                "landmark bounds or triangle budget "+model.name);
                            Check(model.vertexCount==uv.Length,"lost facade tags "+model.name);
                            if(b.Landmark==CityLandmarkKind.CornerScreen)
                                Check(uv.Count(p=>p.y==-226)==6 && uv.Count(p=>p.y==-225)==6,"broken media fold");
                            if(b.Landmark==CityLandmarkKind.Stadium)
                                Check(uv.Any(p=>p.y==-192),"missing stadium lights");
                            if(b.Landmark==CityLandmarkKind.RailHall && level==2)
                                Check(uv.Count(p=>p.y==-212)==2,"missing station clock");
                        }
                        finally{if(level<2)UnityEngine.Object.Destroy(model);}
                    }
                    Report($"MESH {b.Landmark} metres={b.Width}×{b.Depth}, floors={b.Storeys}, triangles={string.Join("/",faces)}");
                    Check(faces[0]<=faces[1] && faces[1]<=faces[2],"LOD triangle inversion "+b.Landmark);
                }
                Report($"LANDMARK MODELS {keys.Count} sections, {total} triangles");
                LandmarkStudio(scene,models,"fixture-models-day",false);
                LandmarkStudio(scene,models,"fixture-models-night",true);
                int screen=Array.FindIndex(marks,b=>b.Landmark==CityLandmarkKind.CornerScreen);
                var film=new[]{models[screen]};
                var p=LandmarkStudio(scene,film,"fixture-media-t0",false,0);
                var q=LandmarkStudio(scene,film,"fixture-media-t1",false,1.85f);
                int changed=0;
                for(int j=0;j<p.Length;j++)if(Math.Abs(p[j].g-q[j].g)>=12)changed++;
                Report($"SCREEN {changed}/{p.Length} changing pixels with fixed light and camera");
                Check(changed>275,"folded display did not animate");
            }
            finally{foreach(var model in models)if(model)UnityEngine.Object.Destroy(model);}
        }

        // Orthographic asset proof sheet. All meshes and shaders are the actual
        // game assets. Each tile fits a model separately and is not to scale.
        static Color32[] LandmarkStudio(LivingCitySurface scene,Mesh[] models,string name,bool night,float time=.54f,
            Vector3? entrance=null)
        {
            int grid=models.Length==1?1:3, edge=grid==1?1152:640, size=grid*edge;
            var target=RenderTexture.GetTemporary(size,size,24,RenderTextureFormat.ARGB32);
            var previous=RenderTexture.active;
            var copy=new Texture2D(size,size,TextureFormat.RGBA32,false);
            var paint=new Material(scene.ValidationStreetPaint);
            var rt=new CommandBuffer{name="Fixture / architectural models"};
            try
            {
                var radial=scene.Frame.Radial;
                var east=Vector3.Cross(radial,Vector3.up).normalized;
                paint.DisableKeyword("CITY_PAVING");
                paint.SetFloat("_FlatDayNight",1);
                paint.SetFloat("_SkyReady",0);
                paint.SetVector("_FlatSun",night ? -radial:(radial*.78f-east*.473f).normalized);
                paint.SetVector("_CityRadial",radial);
                paint.SetVector("_CityRain",Vector4.zero);
                paint.SetVector("_CityShadowGrid",Vector4.zero);
                paint.SetInt("_CityLightCount",0);
                paint.SetVector("_CityWindowLight",new Vector4(.67f,.87f,.41f,1));
                paint.SetVector("_CityDialHands",new Vector4(.889f,.459f,-.87f,.493f));
                paint.SetFloat("_CityClock",time);
                rt.SetRenderTarget(target);
                rt.ClearRenderTarget(true,true,night?new Color(.018f,.027f,.045f,0):new Color(.777f,.821f,.843f,0));
                static Vector4 At(Vector3 v,Vector3 p) => new Vector4(v.x,v.y,v.z,-Vector3.Dot(v,p));
                var block=new MaterialPropertyBlock();
                for(int i=0;i<models.Length;i++)
                {
                    var mesh=models[i];
                    var centre=entrance??mesh.bounds.center;
                    float elevation=i==5?.85f:grid==1?.226f:.454f;
                    var forward=new Vector3(-.616f,-elevation,.787f).normalized;
                    var right=Vector3.Cross(Vector3.up,forward).normalized;
                    var up=Vector3.Cross(forward,right);
                    float reach=0;
                    foreach(var v in mesh.vertices)
                    {
                        var d=v-centre;
                        reach=Mathf.Max(reach,Mathf.Max(Mathf.Abs(Vector3.Dot(d,right)),Mathf.Abs(Vector3.Dot(d,up))));
                    }
                    reach=entrance.HasValue?4.55f:reach*1.111f;
                    var view=Matrix4x4.identity;
                    view.SetRow(0,At(right,centre));
                    view.SetRow(1,At(up,centre));
                    view.SetRow(2,At(-forward,centre)-new Vector4(0,0,0,12000));
                    var clip=GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-reach,reach,-reach,reach,1,24000),true);
                    block.SetMatrix("_CityClip",clip*view);
                    block.SetVector("_CityLandmarkEye",-forward);
                    rt.SetViewport(new Rect(i%grid*edge,(grid-i/grid-1)*edge,edge,edge));
                    rt.DrawMesh(mesh,Matrix4x4.identity,paint,0,0,block);
                }
                Graphics.ExecuteCommandBuffer(rt);
                RenderTexture.active=target;
                copy.ReadPixels(new Rect(0,0,size,size),0,0);
                copy.Apply(false);
                var data=copy.GetPixels32();
                for(int i=0;i<models.Length;i++)
                {
                    int pixels=0;
                    for(int y=0;y<edge;y++)
                    for(int x=0;x<edge;x++)
                        if(data[(y+i/grid*edge)*size+x+i%grid*edge].a!=0)pixels++;
                    Check(pixels>1300,"empty landmark cell "+i);
                }
                File.WriteAllBytes(Path.Combine(Folder,name+".png"),copy.EncodeToPNG());
                Report($"{name} {size}x{size} D3D11 model validation, separate orthographic scales");
                return data;
            }
            finally
            {
                rt.Release(); RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(copy);UnityEngine.Object.Destroy(paint);
            }
        }

        static async Task CheckLandmarks()
        {
            int previous=CityMapLayer.PreviewEra;
            app.SetFieldSaveTestPause(true);
            try
            {
                CityMapLayer.PreviewEra=5;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                var task=Task.Run(MakeLandmarkSurvey);
                await CentreOn(site.Location,ppt*6);
                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Plan.Era==5 &&
                    demo.Streets.Paved && demo.Streets.StreetsOpaque,"modern district",90);
                var live=demo.Streets;
                var natural=SurveyLandmarks(live.Plan,false);
                Report($"GAME visible buildings={live.HousesDrawn} skyline meshes={live.ValidationSkylineModels}");
                Shot("game-district-E5");
                var shop=live.Plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(CityLandmarkPlanner.AdaptedShop)
                    .OrderByDescending(b=>b.Landmark==CityLandmarkKind.CornerScreen)
                    .ThenBy(b=>b.Centre.Length).FirstOrDefault();
                if(shop!=null)
                {
                    var at=shop.Centre;
                    var goal=site.Offset(new Vector2((float)at.X,(float)at.Y));
                    await CentreOn(goal,ppt*21);
                    await Frames(19);
                    if(live.Site?.Key==site.Key && live.Plan.Era==5)
                    {
                        Report($"RETAIL ACTIVE key={site.Key} sites={live.ValidationSkylineModels}, kind={shop.Kind} {shop.Landmark}");
                        Shot("game-commercial-extension");
                    }
                }
                var result=await task;
                var marks=SurveyLandmarks(result,true);
                CheckLandmarkModels(live,marks);
                await ShowLandmarkDistrict(live,result,marks,ppt);
                Report($"COMPLETE game={natural.Length} fixture={marks.Length}");
            }
            finally{CityMapLayer.PreviewEra=previous;}
        }
    }
}
#endif
