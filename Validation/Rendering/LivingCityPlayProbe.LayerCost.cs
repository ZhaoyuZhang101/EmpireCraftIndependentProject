// Diagnostic control in the isolated Windows build only. Comparing the same
// frozen render several times separates GPU surface cost from game tick time.
#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class FlatScrollNavigator
    {
        internal Renderer ProbeTerrain => terrain;
    }

    internal sealed partial class LivingCitySurface
    {
        internal bool EarlyPassActive=>attached && early && coveredStreets && coveredStreets.IsCreated();
        internal bool CoverageReleased=>!early && Shader.GetGlobalVector(CoverageId)==Vector4.zero;
        internal bool SceneReleased=>!coveredStreets && !streetShadow;
#if UNITY_EDITOR
        // The street RT is persistent. Replay its real resolved pixels
        // without rerasterizing metres of vegetation or changing its MSAA.
        // The normal composite resets both globals, including on replay.
        internal void CompareResolvedStreet(Action<bool> sample)
        {
            using var mask=new CommandBuffer{name="QA / replay street coverage"};
            mask.SetGlobalTexture(SceneId,coveredStreets);
            mask.SetGlobalVector(CoverageId,new Vector4(coveredStreets.width,coveredStreets.height,0,0));
            camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque,commands);
            camera.RemoveCommandBuffer(Event,commands);
            try
            {
                sample(false);
                camera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque,mask);
                sample(true);
                camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque,mask);
                sample(false);
            }
            finally
            {
                camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque,mask);
                ProbeEarlyPass(true);
            }
        }
#endif
        // Replay the same drawing commands and the same frame. Moving
        // both buffers after the soil reproduces the original ordering.
        internal void ProbeEarlyPass(bool useCoverage)
        {
            if(!attached || !early)return;
            camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque,commands);
            camera.RemoveCommandBuffer(Event,commands);
            camera.RemoveCommandBuffer(Event,present);
            camera.AddCommandBuffer(useCoverage?CameraEvent.BeforeForwardOpaque:Event,commands);
            camera.AddCommandBuffer(Event,present);
        }
    }

    public static partial class LivingCityPlayProbe
    {
#if UNITY_EDITOR
        static async System.Threading.Tasks.Task CheckStreetCoverage()
        {
            app.SetFieldSaveTestPause(true);
            var current=demo.Streets;
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            CityMapLayer.PreviewEra=5;
            void CheckPair(string stage)
            {
                Check(current.EarlyPassActive && current.HousesDrawn>0,"no opaque street in "+stage);
                // Independently rendering the same canopy can change a
                // few 8-bit samples even with the original draw order. For
                // each real ordering compare its own MSAA layer with the
                // terrain mask off, on, and off again. No pixel tolerance.
                int range=0;
                static bool Same(Color32 x,Color32 y)=>x.r==y.r && x.g==y.g && x.b==y.b;
                static int Difference(Color32[] a,Color32[] b)
                {
                    int count=0;
                    for(int k=0;k<a.Length;k++)
                    {
                        if(!Same(a[k],b[k]))count++;
                    }
                    return count;
                }
                Color32[] RenderPair(bool early)
                {
                    current.ProbeEarlyPass(early);
                    var original=Shot(early?stage:null,true);
                    foreach(var x in original)range=Math.Max(range,x.r+x.g+x.b);
                    int off=0,on=0;
                    current.CompareResolvedStreet(mask=>
                    {
                        var pixels=Shot(null,true);
                        int diff=Difference(original,pixels);
                        if(mask)on+=diff;else off+=diff;
                        Check(Shader.GetGlobalVector("_OrbisStreetCoverage")==Vector4.zero,"coverage escaped composite");
                    });
                    Report($"COVERAGE {stage} early={early} changed={on}/{original.Length} control={off} light={range} houses={current.HousesDrawn} wet={current.Moisture}");
                    Check(off==0 && on==0 && range>30,"mask changed the resolved picture in "+stage);
                    return original;
                }
                try
                {
                    var a=RenderPair(false);
                    current.ProbeEarlyPass(false);
                    var before=Shot(null,true);
                    var b=RenderPair(true);
                    current.ProbeEarlyPass(false);
                    var after=Shot(null,true);
                    // Guard changes to the street pass itself as well.
                    // Each pixel must have an exact match in an ordinary
                    // draw of this frame. Never allow a screen-wide epsilon.
                    int mismatch=0;
                    for(int k=0;k<a.Length;k++)
                        if(!Same(b[k],a[k]) && !Same(b[k],before[k]) && !Same(b[k],after[k]))mismatch++;
                    Report($"RASTER {stage} separate draws={Difference(a,b)} control={Difference(a,before)}/{Difference(a,after)} unexplained={mismatch}");
                    Check(mismatch==0,"street pass changed pixels in "+stage);
                }
                finally { current.ProbeEarlyPass(true); }
            }
            foreach(bool dark in new[]{false,true})
            {
                string label=dark?"night":"day";
                double clock=(dark?0:.5)-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=clock-Math.Floor(clock);
                nav.BeginTownView(site.Location,ppt*2.35f,app.CalendarDay);
                await Wait(()=>demo.InStreets && demo.Streets.Plan.Era==5 && demo.Streets.Paved &&
                    demo.Streets.EarlyPassActive,"street composite",80);
                current=demo.Streets;
                current.OpticClock=47.6f;
                current.Column(new Color(1,.4f,0,.94f));
                await Wait(()=>current.StreetRainAmount>.9f,"wet foreground",12);
                current.ProbeAdvanceFilm(6);
                await Frames(36);
                CheckPair(label+"-wet-edge");
                nav.BeginTownView(site.Location,ppt*12.1f,app.CalendarDay);
                await Frames(30);
                for(int j=0;j<8;j++)nav.Drag(new Vector2(32.8f,-17.3f));
                await Frames(6);
                CheckPair(label+"-wet-pan");
                nav.BeginTownView(site.Location,ppt*1.72f,app.CalendarDay);
                await Frames(30);
                Check(current.Visible && current.StreetOpacity>0 && current.StreetOpacity<1 &&
                    current.CoverageReleased && !current.SceneReleased,"ground suppressed during blend");
                Shot(label+"-blend");
                Report($"BLEND opacity={current.StreetOpacity:F3} released={current.CoverageReleased}");
                nav.BeginTownView(site.Location,ppt*.92f,app.CalendarDay);
                await Frames(12);
                Check(!current.Visible && current.CoverageReleased && current.SceneReleased &&
                    Shader.GetGlobalVector("_OrbisStreetCoverage")==Vector4.zero,"stale suppression on regional map");
                Shot(label+"-regional");
            }
        }
#else
        static void ProbeLayerCost(int key,float ppm)
        {
            var soil=nav.ProbeTerrain;
            Check(soil && soil.enabled && !soil.forceRenderingOff,"no terrain to measure");
            bool coverage=Mode=="Coverage" || Mode=="CoverageNight";
            var streets=demo.Streets;
            var previous=RenderTexture.active;
            var old=soil.forceRenderingOff;
            try
            {
                const int amount=8;
                if(coverage)Check(streets.EarlyPassActive,"missing early pass at "+key+" / "+ppm);
                void Select(bool draw)
                {
                    if(coverage)streets.ProbeEarlyPass(!draw);
                    else soil.forceRenderingOff=!draw;
                }
                void Fence()
                {
                    var request=AsyncGPUReadback.Request(view,0,0,1,0,1,0,1);
                    request.WaitForCompletion();
                    Check(!request.hasError,"GPU fence");
                }
                double Cost(bool draw)
                {
                    Select(draw);
                    cam.Render();
                    Fence();
                    double stamp=Time.realtimeSinceStartupAsDouble;
                    for(int j=0;j<amount;j++)cam.Render();
                    Fence();
                    return (Time.realtimeSinceStartupAsDouble-stamp)*1000/amount;
                }
                Color32[] Snapshot(bool draw)
                {
                    Select(draw);
                    cam.Render();
                    var read=AsyncGPUReadback.Request(view,0,TextureFormat.RGBA32);
                    read.WaitForCompletion();
                    Check(!read.hasError,"comparison readback");
                    return read.GetData<Color32>().ToArray();
                }
                double[] normal=new double[4],bare=new double[4];
                for(int i=0;i<normal.Length;i++)
                    if((i&1)==0){normal[i]=Cost(true);bare[i]=Cost(false);}
                    else {bare[i]=Cost(false);normal[i]=Cost(true);}
                var a=Snapshot(true);
                var b=Snapshot(false);
                var c=Snapshot(true);
                int diff=0,drift=0,max=0;
                long error=0;
                for(int i=0;i<a.Length;i++)
                {
                    Color32 x=a[i],y=b[i],z=c[i];
                    int d=Math.Max(Math.Abs(x.r-y.r),Math.Max(Math.Abs(x.g-y.g),Math.Abs(x.b-y.b)));
                    if(d>0)diff++;
                    max=Math.Max(max,d);error+=d;
                    if(x.r!=z.r || x.g!=z.g || x.b!=z.b)drift++;
                }
                Array.Sort(normal);
                Array.Sort(bare);
                double full=(normal[1]+normal[2])*.5,off=(bare[1]+bare[2])*.5;
                var label=coverage?"COVERAGE":"LAYERS";
                Report($"{label} city={key} ppm={ppm:F2} shader={soil.sharedMaterial.shader.name} median-full={full:F3} other={off:F3} delta-ms={full-off:F3} changed={diff}/{a.Length} peak={max} error={error} repeat-drift={drift} opacity={streets.StreetOpacity:F3}");
                if(coverage)
                {
                    if(diff>drift)
                    {
                        void Save(Color32[] data,string title)
                        {
                            var image=new Texture2D(view.width,view.height,TextureFormat.RGBA32,false);
                            image.SetPixels32(data);image.Apply(false);
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(Folder,$"{key}-{ppm:F2}-{title}.png"),image.EncodeToPNG());
                            UnityEngine.Object.Destroy(image);
                        }
                        Save(a,"reference");Save(b,"candidate");
                    }
                    Check(diff==0 && drift==0,"street occlusion changed picture");
                }
            }
            finally
            {
                if(coverage)streets.ProbeEarlyPass(true);
                soil.forceRenderingOff=old;
                RenderTexture.active=previous;
            }
        }
#endif
    }
}
#endif
