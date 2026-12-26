// Player-only wardrobe sheet. Runs against the shipped meshes, pose atlas,
// instancing, ink and body passes without adding or advancing any citizens.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        internal sealed partial class StreetArt
        {
            internal void CheckTailoring(TownCrowdResident r,int variation,int era,bool basket,bool working=false)
            {
                int fit=(r.Female?1:0)+2*(r.Style%3);
                var body=working?labour[fit]:near[fit];
                if(body==null || body.Count<1 || body.Mesh!=near[fit].Mesh)
                    throw new InvalidOperationException("The detailed resident fell back to a different rig.");
                var look=body.Looks[body.Count-1];
                int ticket=(int)look.z>>8;
                if((ticket&31)!=variation+1 || ((ticket>>5)&7)!=era ||
                    ((ticket>>8)&15)!=(int)r.Profession || ((ticket&4096)!=0)!=r.Female ||
                    (Mathf.Repeat(look.w,10)>=2)!=basket)
                    throw new InvalidOperationException($"Unexpected look for {r.Profession}, {variation}, E{era}: {look}.");
            }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckResidentVariants()
        {
            if(FilmOption("-turntable",0)!=0){await RecordResidentTurntable();return;}
            if(FilmOption("-lookbook",0)!=0){await CheckLookbook();return;}
            if(FilmOption("-fittings",0)!=0){await CheckResidentFittings();return;}
            if(FilmOption("-portraits",0)!=0)
            {
                await CheckStreetPortraits();
                return;
            }
            if(FilmOption("-motionFilm",0)==1){await RecordWorkReel();return;}
            CheckResidentSeams();
            const int n=HanTownVillager.TailoringCount;
            uint[] seeds=new uint[n];
            for(uint i=1;i<2048;i++)seeds[HanTownVillager.TailoringFor(i)]=i;
            Check(Array.TrueForAll(seeds,x=>x!=0),"unreachable resident cut");
            var jobs=(TownProfession[])Enum.GetValues(typeof(TownProfession));
            var all=new HashSet<float>();
            using var actors=new HanTownVillager.StreetArt("Huaxia");
            for(int era=0;era<6;era++)
            {
                actors.RainEra=era;
                for(int sex=0;sex<2;sex++)
                foreach(var trade in jobs)
                {
                    actors.BeginStreets(180,era>=4);
                    for(int i=0;i<n;i++)
                    {
                        var person=new TownCrowdResident("resident",seeds[i],trade,sex!=0);
                        float ticket=HanTownVillager.TailoringTicket(6,person,era);
                        Check(all.Add(ticket),"non-unique tailoring ticket");
                        actors.Add(person,i,Matrix4x4.identity,.45f);
                        actors.CheckTailoring(person,i,era,false);
                        person.Carrying=true;
                        actors.Add(person,i,Matrix4x4.identity,.93f);
                        actors.CheckTailoring(person,i,era,true);
                        person.Carrying=false;
                        actors.Add(person,i,Matrix4x4.identity,1.2f,LabourCycle.SitRead,indoor:true);
                        actors.CheckTailoring(person,i,era,false,true);
                    }
                }
            }
            Report($"WARDROBE {all.Count} distinct tickets ({jobs.Length} trades, 2 sexes, 6 periods, {n} variants). Same rig indoors, carrying and empty-handed.");

            // Fixed orthographic inspection lighting and two rows, twenty
            // individual people per sheet. Real in-city footage is separate.
            const int width=1600,height=900;
            const float ppm=183;
            // This private target bypasses the final screen conversion.
            // Keep the Han shader's linear values until the PNG is encoded.
            var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var image=new Texture2D(width,height,TextureFormat.RGBAHalf,false,true);
            var printable=new Texture2D(width,height,TextureFormat.RGB24,false);
            var frame=new CityStreetFrame(nav,cam,site,ppm);
            float halfWidth=width/(2*ppm),halfHeight=height/(2*ppm);
            var perspective=GL.GetGPUProjectionMatrix(
                Matrix4x4.Ortho(-halfWidth,halfWidth,-halfHeight,halfHeight,.1f,80),true);
            var eye=Quaternion.Euler(9,0,0);
            var camera=Matrix4x4.Scale(new Vector3(1,1,-1))*
                Matrix4x4.TRS(Vector3.zero,eye,Vector3.one).inverse;
            camera.m23=-18;
            var old=RenderTexture.active;
            using var cmd=new CommandBuffer();
            // Han's pixel and ink passes read _ScreenParams: execute from
            // the Game camera, not a stand-alone buffer between camera ticks.
            cam.AddCommandBuffer(CameraEvent.AfterEverything,cmd);
            try
            {
                for(int sheet=0;sheet<8;sheet++)
                {
                    bool singleTrade=sheet>=6;
                    int era=singleTrade?2:sheet;
                    actors.RainEra=era;
                    actors.BeginStreets(ppm,era>=4);
                    actors.PrepareStreets(nav.SurfaceMaterial,frame);
                    var mat=actors.StreetMaterial;
                    mat.SetMatrix("_CityClip",perspective*camera);
                    mat.SetVector("_StreetEye",-(eye*Vector3.forward));
                    mat.SetVector("_CityRadial",Vector3.forward);
                    mat.SetVector("_FlatSun",new Vector3(.32f,-.50f,.83f).normalized);
                    mat.SetFloat("_FlatDayNight",1);
                    mat.SetFloat("_FlatCloudShadows",0);
                    mat.SetVector("_CityShadowGrid",Vector4.zero);
                    for(int i=0;i<n;i++)
                    {
                        // The same civilian trade and same shape on the last
                        // two sheets isolate the contribution of the cuts.
                        bool female=singleTrade?sheet==7:i>=10;
                        uint seed=seeds[i];
                        if(singleTrade)
                        {
                            for(seed=1;seed<10000;seed++)
                                if(HanTownVillager.TailoringFor(seed)==i && TownCrowdResident.Hash(seed+3)%6==2)break;
                            Check(seed<10000,"missing same-shape reference");
                        }
                        var job=singleTrade?TownProfession.Merchant:jobs[i%(jobs.Length-1)];
                        var r=new TownCrowdResident("resident",seed,job,female);
                        var at=eye*new Vector3((i%10-4.5f)*.86f,i<10?1.2f:-1.2f,0)-Vector3.up*.84f;
                        var rot=Quaternion.Euler(0,singleTrade?197:167+(i%5)*8,0);
                        actors.Add(r,i,Matrix4x4.TRS(at,rot,Vector3.one),.25f);
                        actors.CheckTailoring(r,i,era,false);
                    }
                    cmd.Clear();
                    cmd.SetRenderTarget(rt);
                    cmd.ClearRenderTarget(true,true,new Color(.42f,.44f,.43f,1));
                    int draws=actors.SubmitStreet(cmd,false,true);
                    Check(actors.SubmittedPeople==n && draws>0 && draws<=12,"broken resident instancing");
                    cmd.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                    await Frames(2);
                    cmd.Clear();
                    RenderTexture.active=rt;
                    image.ReadPixels(new Rect(0,0,width,height),0,0,false);
                    image.Apply(false);
                    RenderTexture.active=old;
                    var linear=image.GetPixels();
                    for(int i=0;i<linear.Length;i++)linear[i]=linear[i].gamma;
                    printable.SetPixels(linear);
                    printable.Apply(false);
                    var pixels=printable.GetPixels32();
                    Color32 back=pixels[0];
                    int min=width*height;
                    for(int i=0;i<n;i++)
                    {
                        int count=0;
                        for(int y=i/10*450+25;y<i/10*450+425;y++)
                        for(int x=i%10*160+15;x<i%10*160+145;x++)
                        {
                            Color32 c=pixels[y*width+x];
                            if(Math.Abs(c.r-back.r)+Math.Abs(c.g-back.g)+Math.Abs(c.b-back.b)>18)count++;
                        }
                        min=Math.Min(min,count);
                    }
                    if(sheet==5)
                    {
                        // Hair / skin samples on the dark-haired near-camera
                        // sheet. Check both mirror parts and the low brush cut.
                        int worst=0;
                        for(int j=0;j<10;j++)
                        {
                            int cx=80+j*160,top=0,exposed=0;
                            for(int y=height-1;y>=height-165 && top==0;y--)
                            for(int x=cx-39;x<cx+39;x++)
                            {
                                var p=pixels[y*width+x];
                                if(Math.Abs(p.r-back.r)+Math.Abs(p.g-back.g)+Math.Abs(p.b-back.b)>30)
                                {top=y;break;}
                            }
                            Check(top>0,"empty portrait "+j);
                            for(int y=top-11;y<=top-2;y++)
                            for(int x=cx-39;x<cx+39;x++)
                            {
                                var p=pixels[y*width+x];
                                if(p.r>100 && p.r>p.b*1.45f && p.r>p.g+15)exposed++;
                            }
                            worst=Math.Max(worst,exposed);
                        }
                        Report($"CROWN 10 dark-haired residents, peak skin pixels={worst}");
                        Check(worst<8,"visible scalp on a modern resident");
                    }
                    string name=sheet==6?"residents-20-male":sheet==7?"residents-20-female":"residents-era"+era;
                    File.WriteAllBytes(Path.Combine(Folder,name+".png"),printable.EncodeToPNG());
                    Report($"{name} D3D11 Han street renderer: {n} bodies, {draws} submissions, min pixels/slot={min}");
                    Check(min>2600,"empty resident slot "+name);
                    await Frames(1);
                }
            }
            finally
            {
                cam.RemoveCommandBuffer(CameraEvent.AfterEverything,cmd);
                RenderTexture.active=old;
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(printable);
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
#endif
