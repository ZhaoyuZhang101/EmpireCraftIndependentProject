// -cityMode ResidentVariants -lookbook 1. In-game meshes, dyes and poses.
// Compare the working and standing silhouettes at the same projection.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckLookbook()
        {
            app.SetFieldSaveTestPause(true);
            bool quick=FilmOption("-quick",0)!=0;
            var silhouettes=new HashSet<ulong>();
            const int w=1800,h=960;
            const float ppm=222;
            var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var frame=new CityStreetFrame(nav,cam,site,ppm);
            var image=new Texture2D(w,h,TextureFormat.RGBAHalf,false,true);
            var output=new Texture2D(w,h,TextureFormat.RGB24,false);
            float x=w/(2*ppm),y=h/(2*ppm);
            var projection=GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-x,x,-y,y,.1f,44),true);
            var eye=Quaternion.Euler(9,0,0);
            var view=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.TRS(Vector3.zero,eye,Vector3.one).inverse;
            view.m23=-18;
            var old=RenderTexture.active;
            using var cmd=new CommandBuffer();
            cam.AddCommandBuffer(CameraEvent.AfterEverything,cmd);
            var actions=new[]{LabourCycle.SitRest,LabourCycle.SitMeal,LabourCycle.SitRead,
                LabourCycle.SitWrite,LabourCycle.SitKeys,LabourCycle.SitPulse,
                LabourCycle.ForgeHammer,LabourCycle.Till,LabourCycle.Cook,LabourCycle.PotStir,LabourCycle.Reap,LabourCycle.Pick};
            int galleries=0;
            try
            {
                foreach(var family in TownArchitecture.SectionFamilies())
                {
                    if(quick && family!="Huaxia")continue;
                    using var actors=new HanTownVillager.StreetArt(family);
                    for(int sheet=-1;sheet<(family=="Huaxia"?6:1);sheet++)
                    {
                        bool outdoor=sheet<0;
                        bool walk=sheet==1,work=sheet==2 || sheet==3,staff=sheet>=4;
                        int era=sheet==3 || sheet==5?5:sheet==4?3:2;
                        actors.RainEra=era;
                        actors.BeginStreets(ppm,era>=4);
                        actors.PrepareStreets(nav.SurfaceMaterial,frame);
                        var mat=actors.StreetMaterial;
                        mat.SetMatrix("_CityClip",projection*view);
                        mat.SetVector("_StreetEye",-(eye*Vector3.forward));
                        mat.SetVector("_CityRadial",Vector3.forward);
                        mat.SetVector("_FlatSun",new Vector3(.42f,-.36f,.81f).normalized);
                        mat.SetFloat("_FlatDayNight",1);
                        mat.SetFloat("_FlatCloudShadows",0);
                        mat.SetVector("_CityShadowGrid",Vector4.zero);
                        for(int i=0;i<12;i++)
                        {
                            bool woman=(i/6>0)^(work && i%2==0);
                            uint seed=(uint)(1351+19*i);
                            int design=work || walk?new[]{0,1,4,2,9,14,5,1,2,12,8,16}[i]:(i*7+3)%20;
                            while(seed<9000 && HanTownVillager.TailoringFor(seed)!=design)seed++;
                            Check(seed<9000,"missing pattern seed");
                            var role=(i%6) switch {0=>TownProfession.Merchant,1=>TownProfession.Commoner,2=>TownProfession.Scholar,
                                3=>TownProfession.Farmer,4=>TownProfession.Weaver,_=>TownProfession.Smith};
                            if(work || walk)role=i<6?TownProfession.Merchant:TownProfession.Farmer;
                            var r=new TownCrowdResident("test",seed,role,woman);
                            if(walk)r.Motion=TownStreetMotion.Walk;
                            var at=eye*new Vector3((i%6-2.5f)*1.337f,i<6?1.081f:-1.081f,0)-Vector3.up*(work && i<6?.597f:.827f);
                            var pose=work?actions[i]:LabourCycle.None;
                            var rot=Quaternion.Euler(0,walk || work?92+33*(i%6):164+11*(i%4),0);
                            var uniform=staff?(ResidentUniform)(1+i%6):default;
                            actors.Add(r,i,Matrix4x4.TRS(at,rot,Vector3.one),.32f+.217f*i,
                                pose,indoor:!outdoor,uniformCut:uniform);
                        }
                        cmd.Clear();
                        cmd.SetRenderTarget(rt);
                        cmd.ClearRenderTarget(true,true,new Color(.42f,.437f,.431f,1));
                        int calls=actors.SubmitStreet(cmd,false,true);
                        cmd.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                        await Frames(2);
                        cmd.Clear();
                        Check(calls<=12 && actors.SubmittedPeople==12,"batch count "+calls);
                        RenderTexture.active=rt;
                        image.ReadPixels(new Rect(0,0,w,h),0,0,false);
                        RenderTexture.active=old;
                        var pixels=image.GetPixels();
                        for(int i=0;i<pixels.Length;i++)pixels[i]=pixels[i].gamma;
                        output.SetPixels(pixels);output.Apply(false);
                        var name=outdoor?"outside-"+family:walk?"stride":work?"bending-"+era:staff?"uniform-"+era:"culture-"+family;
                        if(sheet==0)
                        {
                            ulong hash=14695981039346656037UL;
                            for(int x0=0;x0<pixels.Length;x0+=13)
                            {
                                Color32 px=pixels[x0];
                                hash=unchecked((hash^(uint)(px.r+px.g*256+px.b*65536))*1099511628211UL);
                            }
                            Check(silhouettes.Add(hash),"duplicate wardrobe for "+family);
                        }
                        File.WriteAllBytes(Path.Combine(Folder,name+".png"),output.EncodeToPNG());
                        for(int i=0;i<12;i++)
                        {
                            int count=0;
                            for(int a=0;a<480;a+=3)for(int b=22;b<278;b+=3)
                            {
                                var p=pixels[(i/6*480+a)*w+i%6*300+b];
                                if(Mathf.Abs(p.grayscale-pixels[0].grayscale)>.05f)count++;
                                Check(!(p.r>.94 && p.b>.94 && p.g<.12),"broken shader "+name);
                            }
                            Check(count>520,"missing "+name+" slot "+i);
                        }
                        Report($"DRESS {name} people=12 submissions={calls}");
                        galleries++;
                    }
                }
                Check(galleries==(quick?7:2*TownArchitecture.SectionFamilies().Length+5),"missing dress studies");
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
