// -cityMode Banks. Same camera, terrain, shadows, rain and SW3 clock for both
// samples. Test only the rendered detail, without replacing the hydrology or
// classifying the image by colour (sand and sandstone roofs can look alike).
#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckStreetBanks()
        {
            var (middle,bank,span)=await OpenDeltaBank();
            int missed=0,leaks=0;
            foreach(int zoom in new[]{240,600,118,20})
            {
                await CentreOn(zoom<=118?middle:bank,zoom*.1f*span);
                await Frames(35);
                var view=demo.Streets;
                var f=view.Frame;
                var m=nav.SurfaceMaterial;
                int w=cam.pixelWidth,h=cam.pixelHeight;
                const string parameter="_TownBankDetail";
                Check(m.HasFloat(parameter),"local bank material not bound after map sync");
                float saved=m.GetFloat(parameter);
                Check(saved==1,"unbound near-surface detail");
                Report($"BANKMAT {zoom} shader={m.shader.name} preview={nav.UsingShaderPreview} detail={saved} " +
                    $"natural={m.GetFloat("_Natural")} sw3={m.GetFloat("_VendorWaterReady")} ppt={m.GetFloat("_PixelsPerTile")}");
                Color32[] basis,lit,still;
                try
                {
                    m.SetFloat(parameter,0);
                    Shot(null,true);
                    basis=Shot("bank-base-"+zoom,true);
                    m.SetFloat(parameter,saved);
                    lit=Shot("bank-"+zoom,true);
                    still=Shot(null,true);
                }
                finally { m.SetFloat(parameter,saved); }
                int[] total=new int[4],delta=new int[4],motion=new int[4],high=new int[4];
                double[] rough=new double[4],before=new double[4];
                for(int y=8;y<h-8;y+=4)
                for(int x=8;x<w-8;x+=4)
                {
                    var p=f.Ground(new Vector2(x+.5f,y+.5f));
                    var where=view.Site.Offset(new Vector2(p.x,p.z));
                    float d=VergeWater(where,out _)*span;
                    int band=nav.StreetCover.Covers(where,.015/span) ? 3 : d<-.6f ? 0 : d<6 ? 1 : 2;
                    int k=y*w+x;
                    var a=basis[k];var b=lit[k];var c=still[k];
                    int change=Math.Max(Math.Abs(a.r-b.r),Math.Max(Math.Abs(a.g-b.g),Math.Abs(a.b-b.b)));
                    total[band]++;
                    if(change>=3)delta[band]++;
                    if(change>54)high[band]++;
                    if(Math.Abs(b.r-c.r)+Math.Abs(b.g-c.g)+Math.Abs(b.b-c.b)>4)motion[band]++;
                    rough[band]+=Math.Abs(b.g-lit[k+3].g);
                    before[band]+=Math.Abs(a.g-basis[k+3].g);
                }
                for(int i=0;i<4;i++)
                {
                    int n=total[i];
                    if(n==0)continue;
                    string area=new[]{"water","margin","inland","street"}[i];
                    Report($"BANK {zoom} {area} n={n} changed={delta[i]} peak={high[i]} green3={before[i]/n:F2}->{rough[i]/n:F2} repeated={motion[i]}");
                    if(zoom>=240 && i==1 && (n<200 || delta[i]<n*.16 || rough[i]<=before[i]+n*.40))missed++;
                    if(zoom>=240 && i==0 && n>1000 && delta[i]<n*.04)missed++;
                    if(zoom==20 && delta[i]>0 || high[i]>n*.02 || motion[i]>n*.002)leaks++;
                }
                if(zoom>=240 && total[1]==0)missed++;
            }
            Check(missed==0 && leaks==0,$"unresolved bank detail groups={missed} unstable or leaking groups={leaks}");
        }
    }
}
#endif
