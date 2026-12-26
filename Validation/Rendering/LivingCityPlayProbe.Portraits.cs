// -cityMode ResidentVariants -portraits 1. Same instancing and render target as the player.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckStreetPortraits()
        {
            app.SetFieldSaveTestPause(true);
            const int w=1600,h=900;
            const float ppm=800;
            var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var image=new Texture2D(w,h,TextureFormat.RGBAHalf,false,true);
            var output=new Texture2D(w,h,TextureFormat.RGB24,false);
            var frame=new CityStreetFrame(nav,cam,site,ppm);
            var projection=GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-1,1,-.5625f,.5625f,.1f,40),true);
            var eye=Quaternion.Euler(6,0,0);
            var view=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.TRS(Vector3.zero,eye,Vector3.one).inverse;
            view.m23=-18;
            var old=RenderTexture.active;
            using var cmd=new CommandBuffer();
            cam.AddCommandBuffer(CameraEvent.AfterEverything,cmd);
            int worst=0;
            try
            {
                foreach(var family in new[]{"Huaxia","Bantu","Roma","Japan","Arab","Viking"})
                {
                    using var actors=new HanTownVillager.StreetArt(family);
                    for(int sheet=0;sheet<(family=="Huaxia"?6:2);sheet++)
                    {
                        bool female=(sheet&1)!=0;
                        int era=sheet>=2 && sheet<=3 ? 5 : 2;
                        actors.RainEra=era;
                        actors.BeginStreets(ppm,era>=4);
                        actors.PrepareStreets(nav.SurfaceMaterial,frame);
                        var mat=actors.StreetMaterial;
                        mat.SetMatrix("_CityClip",projection*view);
                        mat.SetVector("_StreetEye",-(eye*Vector3.forward));
                        mat.SetVector("_CityRadial",Vector3.forward);
                        mat.SetVector("_FlatSun",new Vector3(.32f,-.50f,.83f).normalized);
                        mat.SetFloat("_FlatDayNight",1);
                        mat.SetFloat("_FlatCloudShadows",0);
                        mat.SetVector("_CityShadowGrid",Vector4.zero);
                        if(sheet>=4)mat.SetFloat("_StreetPpm",54);
                        for(int i=0;i<3;i++)
                        {
                            uint seed=1;
                            while(seed<10000 && (TownCrowdResident.Hash(seed+3)%6!=i || HanTownVillager.TailoringFor(seed)!=i*6+1))seed++;
                            Check(seed<10000,"missing portrait identity");
                            var person=new TownCrowdResident("test",seed,TownProfession.Merchant,female);
                            var at=eye*new Vector3((i-1)*2/3f,0,0)-Vector3.up*1.29f;
                            actors.Add(person,i,Matrix4x4.TRS(at,Quaternion.Euler(0,180+(i==0?0:i==1?25:-42),0),Vector3.one),.45f,indoor:true);
                        }
                        cmd.Clear();
                        cmd.SetRenderTarget(rt);
                        cmd.ClearRenderTarget(true,true,new Color(.22f,.263f,.263f,1));
                        int draws=actors.SubmitStreet(cmd,false,true);
                        cmd.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                        await Frames(2);
                        cmd.Clear();
                        Check(draws==6 && actors.SubmittedPeople==3,"portrait batches changed");
                        RenderTexture.active=rt;
                        image.ReadPixels(new Rect(0,0,w,h),0,0,false);
                        RenderTexture.active=old;
                        var pixels=image.GetPixels();
                        for(int i=0;i<pixels.Length;i++)pixels[i]=pixels[i].gamma;
                        output.SetPixels(pixels);output.Apply(false);
                        string name=$"portrait-{family}-{sheet}";
                        File.WriteAllBytes(Path.Combine(Folder,name+".png"),output.EncodeToPNG());
                        // A dark isolated pixel surrounded by much lighter skin on
                        // every side indicates a flipped or extrapolated sample.
                        int spots=0,edgeHits=0;
                        float Y(int i)=>pixels[i].grayscale;
                        for(int y=520;y<755;y++)
                        for(int x=174;x<1425;x++)
                        {
                            if(Math.Abs(x-(x*3/w*2+1)*w/6)>96)continue;
                            int k=y*w+x;
                            float hi=Y(k)+.126f;
                            if(Y(k-1)>hi && Y(k+1)>hi && Y(k-w)>hi && Y(k+w)>hi)
                            {
                                // Thin ink strokes along a diagonal jaw or
                                // ear are connected through corner pixels.
                                if(Y(k-w-1)>hi && Y(k-w+1)>hi && Y(k+w-1)>hi && Y(k+w+1)>hi)spots++;
                                else edgeHits++;
                            }
                        }
                        if(sheet<4)worst=Math.Max(worst,spots);
                        Report($"{name} isolated dark samples={spots} diagonally connected={edgeHits} submissions={draws}");
                    }
                }
                Check(worst<6,"isolated high-contrast face pixels "+worst);
            }
            finally
            {
                cam.RemoveCommandBuffer(CameraEvent.AfterEverything,cmd);
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(output);
            }
        }
    }
}
#endif
