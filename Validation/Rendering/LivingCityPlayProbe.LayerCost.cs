// Diagnostic control in the isolated Windows build only. Comparing the same
// frozen render several times separates GPU surface cost from game tick time.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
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

    public static partial class LivingCityPlayProbe
    {
        static void ProbeLayerCost(int key,float ppm)
        {
            var soil=nav.ProbeTerrain;
            Check(soil && soil.enabled && !soil.forceRenderingOff,"no terrain to measure");
            var previous=RenderTexture.active;
            var old=soil.forceRenderingOff;
            try
            {
                const int amount=8;
                void Fence()
                {
                    var request=AsyncGPUReadback.Request(view,0,0,1,0,1,0,1);
                    request.WaitForCompletion();
                    Check(!request.hasError,"GPU fence");
                }
                double Cost(bool draw)
                {
                    soil.forceRenderingOff=!draw;
                    cam.Render();
                    Fence();
                    double stamp=Time.realtimeSinceStartupAsDouble;
                    for(int j=0;j<amount;j++)cam.Render();
                    Fence();
                    return (Time.realtimeSinceStartupAsDouble-stamp)*1000/amount;
                }
                Color32[] Snapshot(bool draw)
                {
                    soil.forceRenderingOff=!draw;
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
                int diff=0,drift=0;
                for(int i=0;i<a.Length;i++)
                {
                    Color32 x=a[i],y=b[i],z=c[i];
                    if(x.r!=y.r || x.g!=y.g || x.b!=y.b)diff++;
                    if(x.r!=z.r || x.g!=z.g || x.b!=z.b)drift++;
                }
                Array.Sort(normal);
                Array.Sort(bare);
                double full=(normal[1]+normal[2])*.5,off=(bare[1]+bare[2])*.5;
                Report($"LAYERS city={key} ppm={ppm:F2} shader={soil.sharedMaterial.shader.name} median-full={full:F3} no-terrain={off:F3} delta-ms={full-off:F3} changed={diff}/{a.Length} repeat-drift={drift} opacity={demo.Streets.StreetOpacity:F3}");
            }
            finally
            {
                soil.forceRenderingOff=old;
                RenderTexture.active=previous;
            }
        }
    }
}
#endif
