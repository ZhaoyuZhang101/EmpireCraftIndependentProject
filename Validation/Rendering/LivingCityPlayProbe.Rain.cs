// Controlled optical test. Restrict weather inputs to the temporary material
// for one synchronous render. Restore the live column before advancing time.
#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal float ValidationStreetInk(float alpha)
        {
            float previous=composite.GetFloat(OpacityId);
            composite.SetFloat(OpacityId,alpha);
            return previous;
        }

        internal void ValidationWeather(Material source)
        {
            if(!composite || !composite.HasProperty("_FlatRain"))return;
            composite.SetTexture("_SkyTex",source.GetTexture("_SkyTex"));
            foreach(string n in new[]{"_SkyReady","_FlatClouds","_FlatRain","_SkyClock","_FlatCloudShadows"})
                composite.SetFloat(n,source.GetFloat(n));
        }
    }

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
                demo.Streets.ValidationWeather(material);
                var first=Shot(name,true);
                for(int i=1;i<=5;i++)
                {
                    material.SetFloat("_SkyClock",37.5f+i*.117f);
                    demo.Streets.ValidationWeather(material);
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
                demo.Streets.ValidationWeather(material);
                UnityEngine.Object.Destroy(forcing);
            }
            return (pixels,large);
        }

        static Task CheckStreetRain()=>OpenDeltaBank(async (approach,bank,span,road)=>
        {
            int a=road.A.Key,b=road.B.Key;
            var join=VergeLink(a,b)?.Road;
            Check(join!=null,"lost the surveyed road before the shower");
            await CentreOn(join.At(.5f),span*38);
            await Frames(35);
            var view=demo.Streets;
            Check(view.StreetsOpaque && view.Paved,"street overlay not opaque");
            Shot("street-live");
            var pt=view.Frame;
            int rx=(int)(pt.PixelsPerMetre*2.5f),ry=(int)(rx*Math.Abs(pt.Forward.y));
            var m=nav.SurfaceMaterial;
            var column=m.GetTexture("_SkyTex");
            string[] fields={"_SkyReady","_FlatClouds","_FlatRain","_FlatLightning","_FlatCloudShadows","_SkyClock"};
            var old=Array.ConvertAll(fields,n=>m.GetFloat(n));
            int w=cam.pixelWidth,h=cam.pixelHeight;
            // The regional fallback ribbon under the finished paving also
            // writes colour. Switch off both layers just for the reference.
            var ribbon=VergeLink(a,b)?.Road;
            Check(ribbon?.StreetJoin!=null && view.ValidationJoined(ribbon.StreetJoin) &&
                nav.StreetCover.Covers(nav.ChartCentre,.015/span),"rain focus missed the published road");
            var overlay=ribbon.ValidationMapInk;
            Check(overlay,"missing fallback ribbon");
            var source=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            int hits=0,matched=0,mirrored=0;
            int Dynamic(string label,Color c,bool enabled)
            {
                source.SetPixels(new[]{c,c,c,c});
                source.Apply();
                m.SetFloat("_FlatRain",enabled?1:0);
                int count=0;
                Color32[] previous=null,land=null;
                for(int t=0;t<=6;t++)
                {
                    m.SetFloat("_SkyClock",37.5f+t*.117f);
                    view.ValidationWeather(m);
                    var next=Shot(t==0?label:null,true);
                    if(previous!=null)
                    for(int y=h/2-ry;y<h/2+ry;y++)
                    for(int x=w/2-rx;x<w/2+rx;x++)
                    {
                        int k=y*w+x;
                        if(Math.Abs(previous[k].g-next[k].g)>13)count++;
                    }
                    // Same geographic rain under and over the actual street
                    // layer. A swapped RT Y convention can pass the size test
                    // yet rain would blow in opposite directions on asphalt.
                    if(label=="shower")
                    {
                        var oldAlpha=view.ValidationStreetInk(0);
                        Color32[] bare;
                        bool show=overlay.enabled;
                        try
                        {
                            // At full opacity the early street pass skips
                            // covered terrain quads. Draw the soil first for
                            // this exposure or there is no rain underneath.
                            view.ProbeEarlyPass(false);
                            overlay.enabled=false;
                            bare=Shot(t==0?"shower-uncovered":null,true);
                        }
                        finally
                        {
                            overlay.enabled=show;
                            view.ValidationStreetInk(oldAlpha);
                            view.ProbeEarlyPass(true);
                        }
                        Check(Shader.GetGlobalVector("_OrbisStreetCoverage")==Vector4.zero,
                            "road coverage escaped the rain exposure");
                        if(previous!=null)
                        {
                            bool Near(int x,int y)
                            {
                                for(int row=y-2;row<=y+2;row++)
                                for(int j=row*w+x-2;j<=row*w+x+2;j++)
                                    if(Math.Abs(land[j].g-bare[j].g)>11)return true;
                                return false;
                            }
                            for(int y=h/2-ry;y<h/2+ry;y++)
                            for(int x=w/2-rx;x<w/2+rx;x++)
                            {
                                int k=y*w+x;
                                if(Math.Abs(previous[k].g-next[k].g)<25)continue;
                                hits++;
                                if(Near(x,y))matched++;
                                if(Near(x,h-1-y))mirrored++;
                            }
                        }
                        land=bare;
                    }
                    previous=next;
                }
                Report($"CENTRAL {label} sky pixels inside {2*rx}x{2*ry} road={count}");
                return count;
            }
            try
            {
                m.SetTexture("_SkyTex",source);
                m.SetFloat("_SkyReady",1);
                m.SetFloat("_FlatClouds",1);
                m.SetFloat("_FlatLightning",0);
                m.SetFloat("_FlatCloudShadows",0);
                var dry=Dynamic("dry",new Color(1,0,0,0),true);
                var off=Dynamic("disabled",new Color(1,0,0,1),false);
                var wet=Dynamic("shower",new Color(1,0,0,1),true);
                var snow=Dynamic("flakes",new Color(1,0,1,0),true);
                Report($"ALIGN road rain={hits} ground={matched} mirrored={mirrored}");
                Check(hits>=100 && matched>hits*.78 && matched>mirrored*2,"city rain reversed or slides across ground");
                Check(dry==0 && off==0 && wet>100 && snow>100,"precipitation missing on native streets or leaking into clear weather");
            }
            finally
            {
                m.SetTexture("_SkyTex",column);
                for(int i=0;i<fields.Length;i++)m.SetFloat(fields[i],old[i]);
                view.ValidationWeather(m);
                UnityEngine.Object.Destroy(source);
            }
        });

        static Task CheckStreetWeather()=>OpenDeltaBank(async (middle,bank,span,ribbon)=>
        {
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
        });
    }
}
#endif
