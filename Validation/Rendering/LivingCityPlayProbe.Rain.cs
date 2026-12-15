// Controlled optical test. Restrict weather inputs to the temporary material
// for one synchronous render. Restore the live column before advancing time.
#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static (int count,int blocks) RainFootprint(Color32[] a,Color32[] b,int width)
        {
            // A long diagonal streak is fine. A solid eight-pixel square
            // means its diameter already exceeds a pedestrian's head at 12 px/m.
            int count=0,broad=0;
            int[] previous=new int[width+1],current=new int[width+1];
            for(int k=0;k<a.Length;k+=width)
            {
                for(int i=0;i<width;i++)
                {
                    var x=a[k+i];var y=b[k+i];
                    int delta=Math.Max(Math.Abs(x.g-y.g),Math.Max(Math.Abs(x.b-y.b),Math.Abs(x.r-y.r)));
                    if(delta<15){current[i+1]=0;continue;}
                    int span=Math.Min(current[i],Math.Min(previous[i],previous[i+1]))+1;
                    current[i+1]=span;
                    if(span>=8)broad++;
                    count++;
                }
                (current,previous)=(previous,current);
            }
            return(count,broad);
        }

        static (int count,int broad) SampleWeather(string name,float rain,float snow)
        {
            Material material=nav.SurfaceMaterial;
            var column=material.GetTexture("_SkyTex");
            var forcing=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var colour=new Color(1,0,snow,rain);
            forcing.SetPixels(new[]{colour,colour,colour,colour});
            forcing.Apply();
            string[] fields={"_SkyReady","_FlatClouds","_FlatRain","_FlatLightning","_FlatCloudShadows","_SkyClock"};
            var values=Array.ConvertAll(fields,n=>material.GetFloat(n));
            int pixels=0,large=0;
            try
            {
                material.SetTexture("_SkyTex",forcing);
                material.SetFloat("_SkyReady",1);
                material.SetFloat("_FlatClouds",1);
                material.SetFloat("_FlatRain",1);
                material.SetFloat("_FlatLightning",0);
                material.SetFloat("_FlatCloudShadows",0);
                material.SetFloat("_SkyClock",37.5f);
                var first=Shot(name,true);
                for(int i=1;i<=5;i++)
                {
                    material.SetFloat("_SkyClock",37.5f+i*.117f);
                    var now=Shot(null,true);
                    var (count,blocks)=RainFootprint(first,now,cam.pixelWidth);
                    pixels+=count;large+=blocks;
                    first=now;
                }
                var same=RainFootprint(first,Shot(null,true),cam.pixelWidth);
                Report($"WEATHER {name} dynamic={pixels} solid8={large} still={same.count}");
                Check(same.count==0,"camera not stable during synchronous comparison");
            }
            finally
            {
                for(int i=0;i<fields.Length;i++)material.SetFloat(fields[i],values[i]);
                material.SetTexture("_SkyTex",column);
                UnityEngine.Object.Destroy(forcing);
            }
            return (pixels,large);
        }

        static async Task CheckStreetWeather()
        {
            var (middle,bank,span)=await OpenDeltaBank();
            int thick=0,absent=0;
            Shot("live");
            foreach(int zoom in new[]{118,240,600})
            {
                await CentreOn(zoom==118?middle:bank,zoom*.1f*span);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"street rain");
                await Frames(16);
                var dry=SampleWeather("dry-"+zoom,0,0);
                var wet=SampleWeather("rain-"+zoom,1,0);
                var ice=SampleWeather("snow-"+zoom,0,1);
                if(wet.count<=dry.count+100 || ice.count<=dry.count+100)absent++;
                thick+=Math.Max(0,wet.broad-dry.broad)+Math.Max(0,ice.broad-dry.broad);
            }
            Report($"WEATHER spikes={thick} absent={absent}");
            Check(absent==0 && thick<24,"giant, static or missing surface precipitation");
        }
    }
}
#endif
