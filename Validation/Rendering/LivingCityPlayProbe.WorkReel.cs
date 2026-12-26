// Player-only motion study: real game rigs, poses, tools and rendering passes.
// The four fixed testing stations are separate from the simulated city timeline.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal static Mesh StudyStand(LabourCycle work)
        {
            var f=new Form(false);
            bool field=work==LabourCycle.Till;
            f.Box(.02f,-.115f,.51f,1.46f,.11f,2.58f,field?0x89633au:0x746655u);
            for(int i=-3;i<=3;i++)
                f.Box(i*.2f,-.01f,.51f,.194f,.01f,2.56f,field?0xb08851u:i%2==0?0xb6a68fu:0xb1a089u);
            f.Round(0,.001f,0,.43f,.28f,.001f,1,field?0x77502au:0x716251u,14);
            if(work==LabourCycle.ForgeHammer)
            {
                f.Round(.16f,0,.74f,.39f,.34f,.68f,.86f,0x795137,12);
                f.Box(.16f,.678f,.74f,.59f,.115f,.385f,0x353331);
                f.Box(.16f,.792f,.74f,.382f,.156f,.252f,0x535451);
                f.Box(.16f,.947f,.74f,.783f,.108f,.374f,0x81838a);
                f.Box(.07f,1.054f,.704f,.51f,.041f,.116f,0xef8135);
            }
            else if(work==LabourCycle.DressStone)
            {
                f.Box(.16f,0,.78f,.92f,.5f,.62f,0x806449);
                f.Box(.16f,.499f,.78f,.96f,.154f,.55f,0xbbbab0);
            }
            else
                for(int i=0;i<19;i++)
                    f.Round(.53f*Mathf.Cos(2.83f*i),0,1.2f+.41f*Mathf.Sin(2.83f*i),
                        .075f,.068f,.047f+.012f*(i%3),.42f,field?0x83522au:0x787776u,6);
            return f.Finish("Work contact study");
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task RecordWorkReel()
        {
            const int w=1600,h=900,rate=24,count=rate*10;
            const float ppm=147f;
            var jobs=new[]{LabourCycle.Till,LabourCycle.Quarry,LabourCycle.ForgeHammer,LabourCycle.DressStone};
            var roles=new[]{TownProfession.Farmer,TownProfession.Stonecutter,TownProfession.Smith,TownProfession.Mason};
            var residents=new TownCrowdResident[4];
            var stands=new Mesh[4];
            using var actors=new HanTownVillager.StreetArt("Huaxia");
            var prop=new Material(Resources.Load<Shader>("ORBIS/CityStreet"));
            var frame=new CityStreetFrame(nav,cam,site,ppm);
            var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var image=new Texture2D(w,h,TextureFormat.RGBAHalf,false,true);
            var video=new Texture2D(w,h,TextureFormat.RGB24,false);
            var projection=GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-w/(2*ppm),w/(2*ppm),-h/(2*ppm),h/(2*ppm),.1f,80),true);
            var eye=Quaternion.Euler(11,0,0);
            var view=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.TRS(Vector3.zero,eye,Vector3.one).inverse;
            view.m23=-18;
            void Light(Material mat)
            {
                mat.SetMatrix("_CityClip",projection*view);
                mat.SetVector("_CityRadial",Vector3.forward);
                mat.SetVector("_FlatSun",new Vector3(.32f,-.50f,.83f).normalized);
                mat.SetFloat("_FlatDayNight",1);
                mat.SetFloat("_FlatCloudShadows",0);
                mat.SetVector("_CityShadowGrid",Vector4.zero);
            }
            using var cmd=new CommandBuffer();
            var old=RenderTexture.active;
            cam.AddCommandBuffer(CameraEvent.AfterEverything,cmd);
            try
            {
                for(int i=0;i<4;i++)
                {
                    residents[i]=new TownCrowdResident("work",33u+17u*(uint)i,roles[i],i==0||i==3);
                    stands[i]=TownArchitecture.StudyStand(jobs[i]);
                }
                actors.RainEra=2;
                int tools=0;
                actors.GearQueue=(mesh,matrix)=>{cmd.DrawMesh(mesh,matrix,prop,0,0);tools++;};
                Light(prop);
                for(int k=0;k<count;k++)
                {
                    actors.BeginStreets(ppm,false);
                    actors.PrepareStreets(nav.SurfaceMaterial,frame);
                    Light(actors.StreetMaterial);
                    actors.StreetMaterial.SetVector("_StreetEye",-(eye*Vector3.forward));
                    cmd.Clear();
                    cmd.SetRenderTarget(rt);
                    cmd.ClearRenderTarget(true,true,new Color(.17f,.23f,.235f,1));
                    float t=k/(float)rate;
                    tools=0;
                    for(int i=0;i<4;i++)
                    {
                        var at=eye*new Vector3(((i%2)-.5f)*w/(2*ppm)-.35f,(.5f-i/2)*h/(2*ppm)-.972f,0);
                        var rotation=Quaternion.Euler(0,116+18*Mathf.Sin(t*.6283185f),0);
                        var model=Matrix4x4.TRS(at,rotation,Vector3.one);
                        cmd.DrawMesh(stands[i],model,prop,0,0);
                        actors.Add(residents[i],i,model,t+i*.36f,jobs[i]);
                    }
                    actors.SubmitStreet(cmd,false,true);
                    Check(actors.SubmittedPeople==4 && tools==4,"work reel subjects");
                    cmd.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                    await Frames(k==0?3:1);
                    cmd.Clear();
                    RenderTexture.active=rt;
                    image.ReadPixels(new Rect(0,0,w,h),0,0,false);
                    RenderTexture.active=old;
                    // The two street passes write linear light, even in the legacy
                    // gamma project. Encode once, matching the portrait stills.
                    var pixels=image.GetPixels();
                    for(int j=0;j<pixels.Length;j++)pixels[j]=pixels[j].gamma;
                    video.SetPixels(pixels);video.Apply(false);
                    File.WriteAllBytes(Path.Combine(Folder,$"work-{k:000}.jpg"),video.EncodeToJPG(98));
                    if(k%48==0)Report($"WORK frame={k} jobs=4 tools={tools} fps={rate}");
                }
                Report($"WORK frames={count} 4 residents: till, quarry, forge, dress stone");
            }
            finally
            {
                cam.RemoveCommandBuffer(CameraEvent.AfterEverything,cmd);
                RenderTexture.active=old;
                foreach(var mesh in stands)if(mesh)UnityEngine.Object.Destroy(mesh);
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(video);
                UnityEngine.Object.Destroy(prop);
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
#endif
