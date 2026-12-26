// Windows player only. -cityMode ArchitectureVariants -earthWidth 256.
// Draw the actual game meshes in separate orthographic cells, not a city save.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Kind=Orbis.Flat.CityBuildingKind;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal Material ArchitecturePaint=>surface;

        internal string StreetArchitectureSample()
        {
            // Use the pick list produced by DrawLots. Only count the meshes
            // already submitted by a *normal* street pass, before the studio.
            var ids=new HashSet<int>();
            int observed=0;
            bool camp=TownArchitecture.CampWallStyle(family);
            foreach(var hit in lotsInFront)
            {
                var b=hit.Building;
                if(IsSiteWork(b) || b.VillageWork!=CountryTrade.None || b.Kind!=Kind.Hut)continue;
                int v=CityStreetHouses.Variant(b.Centre);
                if(!camp || TownArchitecture.LodgeStyle(family))
                {
                    int design=CityModernModels.HutDesign(v%3,RoomKey(b));
                    var mesh=Model(b,v,true);
                    var expected=camp?TownArchitecture.CampLodge(family,design,false):CityModernModels.Hut(family,design);
                    if(mesh!=expected)
                        throw new InvalidOperationException("Hut and street address disagree");
                    ids.Add(design);
                }
                else
                {
                    int design=(int)(RoomKey(b)%CityBuildingDetails.Designs);
                    if(activeArt.Details.ContainsKey((CityBuildingDetails.Part.Reeds,design,BuildingEra(b)>=4)))
                        ids.Add(design);
                }
                observed++;
            }
            return $"Street {family} {frame.PixelsPerMetre:F2}px/m lots={lotsInFront.Count} huts={observed} "+
                   $"hut designs={ids.Count} detail meshes={activeArt.Details.Count}";
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Hash positions only. A name, a recolour, a light key or another
        // material may never count as an additional geometric variation.
        static ulong BuildingSignature(Mesh mesh)
        {
            ulong code=14695981039346656037UL;
            foreach(var p in mesh.vertices)
            {
                if(!float.IsFinite(p.x+p.y+p.z))throw new InvalidOperationException("NaN "+mesh.name);
                Mix(p.x);Mix(p.y);Mix(p.z);
            }
            return code;
            void Mix(float n)=>code=unchecked((code^(uint)Mathf.RoundToInt(n*1000))*1099511628211UL);
        }

        static async Task CheckArchitectureVariants()
        {
            app.SetFieldSaveTestPause(true);
            var houseIds=new HashSet<int>();var skylineIds=new HashSet<int>();var hutIds=new HashSet<int>();
            for(int k=0;k<4096;k++)
            {
                var p=new CityPoint(k*.541,k*2.771);
                int baseType=CityStreetHouses.Variant(p);
                uint key=CityLandmarkPlanner.DoorKey(1234,p);
                int cottage=CityStreetHouses.Design(baseType,key),sky=CityLandmarkSpec.Design(baseType,key);
                int hut=CityModernModels.HutDesign(baseType%3,key);
                Check(cottage%6==baseType && sky%6==baseType && hut%3==baseType%3,"building use changed");
                houseIds.Add(cottage);skylineIds.Add(sky);hutIds.Add(hut);
            }
            Check(houseIds.Count==26 && skylineIds.Count==32 && hutIds.Count==23,"unreachable variation");
            Report($"Address stability houses={houseIds.Count}, towers={skylineIds.Count}, huts={hutIds.Count}");
            float unit=(float)(2*Math.PI/app.World.Width/site.Scale);
            await CentreOn(site.Location,unit*14f);
            await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key &&
                demo.Streets.Paved && demo.Streets.StreetsOpaque,"street paint ready", 90);
            await Frames(6);
            Shot("game-street");
            Report(demo.Streets.StreetArchitectureSample());
            if(FilmOption("-venueDesigns",0)!=0)
            {
                await CheckVenueFurnishings();
                return;
            }
            if(FilmOption("-tradeDesigns",0)!=0)
            {
                await CheckRegionalWorkplaces();
                return;
            }
            if(FilmOption("-homesteads",0)!=0)
            {
                await CheckHomesteads();
                return;
            }
            if(FilmOption("-regionalTowers",0)!=0)
            {
                await CheckRegionalTowers();
                return;
            }
            if(FilmOption("-interiorDesigns",0)!=0)
            {
                await CheckRegionalRooms();
                return;
            }
            if(FilmOption("-cultures",0)!=0)
            {
                await CheckRegionalDwellings();
                return;
            }
            int groups=0;
            void Series(string label,Func<int,Mesh> factory,bool owned,bool photograph=false)
            {
                var distinct=new HashSet<ulong>();
                var models=new Mesh[20];
                int worst=0;
                try
                {
                    for(int i=0;i<models.Length;i++)
                    {
                        var m=models[i]=factory(i);
                        Check(m && m.vertexCount>0,"missing "+label+" "+i);
                        Check(distinct.Add(BuildingSignature(m)),"duplicate geometry "+label+" "+i);
                        worst=Math.Max(worst,(int)m.GetIndexCount(0)/3);
                    }
                    if(photograph)ArchitectureStudio(models,label);
                    Report($"{label} 20 distinct geometries, peak {worst} triangles");
                    groups++;
                }
                finally
                {
                    if(owned)foreach(var model in models)if(model)UnityEngine.Object.Destroy(model);
                }
            }
            foreach(string culture in new[]{"Huaxia","Egypt","France","Aztec"})
                Series("hut-"+culture,i=>CityModernModels.Hut(culture,3+i),false,culture=="Huaxia");
            foreach(string culture in new[]{"Bantu","Zulu","Ojibwe","Youmu","WinterCamp"})
            {
                Series("camp-"+culture,i=>
                {
                    var before=TownArchitecture.StreetMesh(culture,TownBuildingKind.Cottage,i%3,false).bounds;
                    var model=TownArchitecture.CampLodge(culture,3+i,false);
                    var delta=model.bounds.size-before.size;
                    Check(Mathf.Abs(delta.x)<.05f && Mathf.Abs(delta.z)<.05f,"camp apron changed "+model.name);
                    return model;
                },false,culture=="Bantu" || culture=="Youmu");
                await Frames(1);
            }
            for(int era=1;era<=5;era++)
            {
                foreach(var kind in new[]{Kind.House,Kind.Rowhouse,Kind.Villa})
                foreach(string country in new[]{"Huaxia","France","Egypt"})
                    Series($"E{era}-{country}-{kind}",i=>
                    {
                        var m=CityStreetHouses.Build(country,era,kind,6+i,true);
                        Check(CityStreetHouses.TryFittings(m,out var rig) && Mathf.Abs(rig.FrontDoor)+.5f*rig.DoorWidth<=rig.HalfWidth,
                            "entrance outside frontage "+m.name);
                        Check(m.GetIndexCount(0)/3<4200 && m.bounds.size.x<12 && m.bounds.size.z<12,"house cost "+m.name);
                        return m;
                    },true,kind==Kind.House && (country=="France" && era==3 || country=="Huaxia" && era==2 || country=="Egypt" && era==5));
                await Frames(1);
            }
            foreach(var kind in new[]{Kind.Factory,Kind.Warehouse})
                Series(kind.ToString(),i=>CityModernModels.Get(kind,28,22,2,6+i,"France",true),false);
            foreach(CityBuildingDetails.Part part in Enum.GetValues(typeof(CityBuildingDetails.Part)))
                Series("detail-"+part,i=>CityBuildingDetails.Prepare(part,i,false).Finish("fittings",false),true);
            foreach(var kind in new[]{Kind.Hall,Kind.Watchtower,Kind.Market,Kind.Workshop,Kind.Granary,Kind.Palace})
            {
                var b=new CityBuilding {Kind=kind};
                foreach(string family in TownArchitecture.SectionFamilies())
                {
                    var mesh=kind==Kind.Palace?TownArchitecture.PalaceResidence(family,false):
                        TownArchitecture.StreetMesh(family,(TownBuildingKind)Enum.Parse(typeof(TownBuildingKind),kind.ToString()),0,false);
                    var seat=CityBuildingDetails.Locate(b,mesh,3,false);
                    var box=mesh.bounds;
                    Check(seat.Width>0 && Mathf.Abs(seat.Point.x-box.center.x)+seat.Width*.5f<=box.extents.x+.001f &&
                        Mathf.Abs(seat.Point.z-box.center.z)+seat.Width*.342f<=box.extents.z+.001f,
                        $"roof outside envelope {kind} {family}, {seat.Width} at {seat.Point}");
                }
                await Frames(1);
            }
            Report("Roof seats verified for six public types and all mapped cultures");
            void Skyline(Kind kind,CityLandmarkKind role,int width,int depth,int storeys,bool photo)
            {
                var site=new CityBuilding{Kind=kind,Landmark=role,Width=width,Depth=depth,Storeys=storeys};
                var keys=new HashSet<ulong>();
                Series("city-"+kind+"-"+role,i=>
                {
                    var spec=new CityLandmarkSpec(site,12+i,0,2,CityModernModels.ModernStyle.West,false);
                    for(int level=0;level<=2;level++)
                    {
                        var lower=new CityLandmarkSpec(site,12+i,0,level,spec.Style,false);
                        Check(spec.Lower(level).Key==lower.Key && keys.Add(lower.Key),"invalid LOD switch");
                    }
                    var model=new CityLandmarkGeometry(spec).Build(false);
                    var s=model.bounds.size;
                    Check(s.x<width+.14f && s.z<depth+.14f && s.y<=spec.MaxHeight+.11f,
                        $"outside parcel {model.name} {s}");
                    return model;
                },true,photo);
            }
            foreach(var kind in new[]{Kind.Midrise,Kind.Slab,Kind.Highrise,Kind.Rowhouse})
            {
                Skyline(kind,CityLandmarkKind.None,26,17,kind==Kind.Highrise?31:8,kind==Kind.Midrise);
                await Frames(1);
            }
            foreach(CityLandmarkKind role in Enum.GetValues(typeof(CityLandmarkKind)))
            {
                if(role==CityLandmarkKind.None)continue;
                var (w,d,h)=CityLandmarkPlanner.Minimum(role);
                Skyline(Kind.Highrise,role,w+9,d+10,h+3,role==CityLandmarkKind.HelixTower);
                await Frames(1);
            }
            Report($"{groups} sets × 20 meshes checked by vertex position");
        }

        static void ArchitectureStudio(Mesh[] models,string label,bool rooms=false)
        {
            const int cols=5,rows=4,edge=420,width=cols*edge,height=rows*edge;
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var active=RenderTexture.active;
            var copy=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
            var scene=demo.Streets;
            var paint=new Material(scene.ArchitecturePaint);
            var cmd=new CommandBuffer{name="Fixture / architectural variants"};
            try
            {
                var radial=scene.Frame.Radial;
                var east=Vector3.Cross(radial,Vector3.up).normalized;
                paint.DisableKeyword("CITY_PAVING");
                paint.SetFloat("_FlatDayNight",1);
                paint.SetFloat("_SkyReady",0);
                paint.SetVector("_FlatSun",(radial*.78f-east*.473f).normalized);
                paint.SetVector("_CityRadial",radial);
                paint.SetVector("_CityRain",Vector4.zero);
                paint.SetVector("_CityShadowGrid",Vector4.zero);
                paint.SetInt("_CityLightCount",0);
                paint.SetFloat("_CityClock",.54f);
                cmd.SetRenderTarget(target);
                cmd.ClearRenderTarget(true,true,new Color(.873f,.856f,.795f,0));
                static Vector4 At(Vector3 v,Vector3 p)=>new Vector4(v.x,v.y,v.z,-Vector3.Dot(v,p));
                var properties=new MaterialPropertyBlock();
                var forward=rooms?new Vector3(-.318f,-1.67f,.82f).normalized:
                    new Vector3(-.58f,-.632f,.822f).normalized;
                var right=Vector3.Cross(Vector3.up,forward).normalized;
                var up=Vector3.Cross(forward,right);
                for(int i=0;i<models.Length;i++)
                {
                    var mesh=models[i];var centre=mesh.bounds.center;
                    float reach=0;
                    foreach(var v in mesh.vertices)
                    {
                        var p=v-centre;
                        reach=Mathf.Max(reach,Mathf.Max(Mathf.Abs(Vector3.Dot(p,right)),Mathf.Abs(Vector3.Dot(p,up))));
                    }
                    reach*=1.11f;
                    var view=Matrix4x4.identity;
                    view.SetRow(0,At(right,centre));
                    view.SetRow(1,At(up,centre));
                    view.SetRow(2,At(-forward,centre)-new Vector4(0,0,0,12000));
                    var clip=GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-reach,reach,-reach,reach,1,24000),true);
                    properties.SetMatrix("_CityClip",clip*view);
                    properties.SetVector("_CityLandmarkEye",-forward);
                    cmd.SetViewport(new Rect(i%cols*edge,(rows-i/cols-1)*edge,edge,edge));
                    cmd.DrawMesh(mesh,Matrix4x4.identity,paint,0,0,properties);
                }
                Graphics.ExecuteCommandBuffer(cmd);
                RenderTexture.active=target;
                copy.ReadPixels(new Rect(0,0,width,height),0,0);
                var data=copy.GetRawTextureData<Color32>();
                // CityStreet writes linear radiance. The player normally
                // resolves it to sRGB in CityViewResolve after compositing.
                // Preserve the separate sRGB paper colour on the clear pixels.
                var gamma=new byte[256];
                for(int i=0;i<256;i++)
                    gamma[i]=(byte)Mathf.RoundToInt(255*Mathf.LinearToGammaSpace(i/255f));
                for(int i=0;i<models.Length;i++)
                {
                    int pixels=0;
                    for(int y=0;y<edge;y++)
                    for(int x=0;x<edge;x++)
                    {
                        int index=(y+i/cols*edge)*width+x+i%cols*edge;
                        var p=data[index];
                        if(p.a!=0)
                        {
                            pixels++;
                            data[index]=new Color32(gamma[p.r],gamma[p.g],gamma[p.b],255);
                        }
                        else data[index]=new Color32(p.r,p.g,p.b,255);
                    }
                    Check(pixels>800,"empty model cell "+i+" "+label);
                }
                File.WriteAllBytes(Path.Combine(Folder,label+".png"),copy.EncodeToPNG());
                Report($"{label} {width}×{height} D3D11 separate orthographic scales");
            }
            finally
            {
                cmd.Release();RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(copy);UnityEngine.Object.Destroy(paint);
            }
        }
    }
}
#endif
