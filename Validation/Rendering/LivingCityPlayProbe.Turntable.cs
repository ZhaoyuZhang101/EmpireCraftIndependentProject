// -cityMode ResidentVariants -turntable 1. Each segment circles a quartet.
// Fixed seed and real street poses. No rendering or gameplay hooks in release.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task RecordResidentTurntable()
        {
            app.SetFieldSaveTestPause(true);
            const int width=1600,height=900,rate=24,frames=rate*4;
            const float ppm=386;
            bool stride=FilmOption("-drapeStages",0)!=0;
            var families=stride?new[]{"Western"}:new[]{"Bantu","Arab","Huaxia","Japan","Viking","Western","WinterCamp","Roma"};
            var roles=new[]{TownProfession.Scholar,TownProfession.Merchant,TownProfession.Commoner,TownProfession.Weaver};
            var frame=new CityStreetFrame(nav,cam,site,ppm);
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var old=RenderTexture.active;
            var image=new Texture2D(width,height,TextureFormat.RGBAHalf,false,true);
            var output=new Texture2D(width,height,TextureFormat.RGB24,false);
            var projection=GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-width/(2*ppm),width/(2*ppm),
                -height/(2*ppm),height/(2*ppm),.1f,52),true);
            var tilt=Quaternion.Euler(stride?0:6,0,0);
            var view=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.TRS(Vector3.zero,tilt,Vector3.one).inverse;
            view.m23=-18;
            using var cmd=new CommandBuffer();
            cam.AddCommandBuffer(CameraEvent.AfterEverything,cmd);
            try
            {
                for(int group=0;group<families.Length;group++)
                {
                    string family=families[group];
                    int era=stride?5:group<6?group:group==6?2:3;
                    using var people=new HanTownVillager.StreetArt(family);
                    people.RainEra=era;
                    var actors=new TownCrowdResident[4];
                    for(int i=0;i<4;i++)
                    {
                        int pattern=stride?8+i:group==5?new[]{7,10,1,18}[i]:(i*5+group*3)%20;
                        uint id=103u+(uint)(i+17*group);
                        while(id<15000 && (HanTownVillager.TailoringFor(id)!=pattern || TownCrowdResident.Hash(id+3)%6!=i))id++;
                        Check(id<15000,"turntable casting");
                        actors[i]=new TownCrowdResident("sample",id,roles[i],stride || (i&1)==1);
                        actors[i].Motion=stride || i<2?TownStreetMotion.Walk:TownStreetMotion.Idle;
                    }
                    int minHem=height,maxHem=0,blueLegs=0;
                    for(int k=0;k<frames;k++)
                    {
                        people.BeginStreets(ppm,era>=4);
                        people.PrepareStreets(nav.SurfaceMaterial,frame);
                        var mat=people.StreetMaterial;
                        mat.SetMatrix("_CityClip",projection*view);
                        mat.SetVector("_CityRadial",Vector3.forward);
                        mat.SetVector("_FlatSun",new Vector3(.38f,-.48f,.84f).normalized);
                        mat.SetVector("_StreetEye",-(tilt*Vector3.forward));
                        mat.SetFloat("_FlatDayNight",1);
                        mat.SetFloat("_FlatCloudShadows",0);
                        mat.SetVector("_CityShadowGrid",Vector4.zero);
                        cmd.Clear();
                        cmd.SetRenderTarget(target);
                        cmd.ClearRenderTarget(true,true,new Color(.227f,.278f,.275f,1));
                        float fraction=k/(float)frames;
                        float yaw=stride?(k<48?180:0):180+360*fraction-18*Mathf.Sin(2*Mathf.PI*fraction);
                        for(int i=0;i<4;i++)
                        {
                            var at=tilt*new Vector3((i-1.5f)*width/(4*ppm),0,0)-Vector3.up*.85f;
                            var model=Matrix4x4.TRS(at,Quaternion.Euler(0,yaw,0),Vector3.one);
                            people.Add(actors[i],i,model,k/(float)rate+.348f*i,indoor:true,uniform:stride?1:0);
                        }
                        int calls=people.SubmitStreet(cmd,false,true);
                        Check(calls>0 && calls<=8 && people.SubmittedPeople==4,"turntable missing people");
                        cmd.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                        await Frames(k==0?3:1);
                        cmd.Clear();
                        RenderTexture.active=target;
                        image.ReadPixels(new Rect(0,0,width,height),0,0,false);
                        RenderTexture.active=old;
                        var pixels=image.GetPixels();
                        for(int i=0;i<pixels.Length;i++)pixels[i]=pixels[i].gamma;
                        output.SetPixels(pixels);
                        output.Apply(false);
                        if(stride)
                        {
                            // The real white-blouse/navy-trouser suit gives an
                            // unambiguous break at the edge of the pleated skirt.
                            // Scan for navy above the protected upper thigh.
                            // Do not count changing highlights on the calf.
                            for(int j=0;j<4;j++)
                            {
                                int peak=0;
                                for(int x=j*400+128;x<j*400+272;x++)
                                {
                                    for(int y=height/2-178;y<height/2-14;y++)
                                    {
                                        var px=pixels[y*width+x];
                                        if(px.b>px.r*1.31f && px.b>px.g*1.06f && px.b>.13f)
                                            peak=y>peak?y:peak;
                                    }
                                }
                                if(peak>0)blueLegs++;
                                minHem=Mathf.Min(peak,minHem);
                                maxHem=Mathf.Max(peak,maxHem);
                            }
                        }
                        if(k%24==0)
                        {
                            for(int i=0;i<4;i++)
                            {
                                int visible=0;
                                for(int y=0;y<height;y+=3)
                                for(int x=i*400;x<(i+1)*400;x+=3)
                                {
                                    var p=pixels[y*width+x];
                                    Check(!(p.r>.95f && p.b>.95f && p.g<.1f),"shader failure");
                                    if(Mathf.Abs(p.grayscale-pixels[0].grayscale)>.052f)visible++;
                                }
                                Check(visible>1990,"collapsed view "+family+" "+i+" "+k);
                            }
                            File.WriteAllBytes(Path.Combine(Folder,$"turn-{family}-{k}.png"),output.EncodeToPNG());
                        }
                        File.WriteAllBytes(Path.Combine(Folder,$"orbit-{group*frames+k:0000}.jpg"),output.EncodeToJPG(97));
                    }
                    if(stride)
                    {
                        Report($"HEMLINE samples={blueLegs} min={minHem} max={maxHem}");
                        Check(blueLegs==frames*4 && minHem>318,"missing legs in stride samples");
                        // 59 px under the neutral framing centre at 386 px/m.
                        Check(maxHem<392,"navy leg reaches above skirt clearance in stride");
                    }
                    Report($"TURNTABLE {family} E{era} frames={frames} subjects=4");
                }
                Report($"TURNTABLE frames={frames*families.Length} rate={rate}");
            }
            finally
            {
                cam.RemoveCommandBuffer(CameraEvent.AfterEverything,cmd);
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(output);
            }
        }
    }
}
#endif
