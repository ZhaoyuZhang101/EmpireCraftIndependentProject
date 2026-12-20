// -cityMode Banks. Same camera, terrain, shadows, rain and SW3 clock for both
// samples. Test only the rendered detail, without replacing the hydrology or
// classifying the image by colour (sand and sandstone roofs can look alike).
#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using System.Linq;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckStreetBanks()
        {
            // Check the live province scale first, including an unmodified
            // bank shader binding. Then reproduce the original much larger
            // display metre used by the archived delta.
            var day=app.World.Day;
            int era=CityMapLayer.PreviewEra;
            try
            {
                app.SetFieldSaveTestPause(true);
                CityMapLayer.PreviewEra=2;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float span=Mathf.PI*2/app.World.Width/site.Scale;
                await CentreOn(site.Location,span*4.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era==2 &&
                    demo.Streets.Paved && demo.Streets.Rings?.Count>0,"walled river district",65);
                var view=demo.Streets;
                var forward=view.Frame.Forward;
                var gate=view.Rings.Where(r=>!r.Timber).SelectMany(r=>r.Portals.Where(g=>view.StandardGate(r,g)))
                    .OrderBy(g=>forward.x*g.Outside.X+forward.z*g.Outside.Y).First();
                var middle=site.Offset(new Vector2((float)gate.Centre.X,(float)gate.Centre.Y));
                await CentreOn(middle,span*11.8f);
                await Frames(24);
                Check(site.District!=null && view.Site.Key==site.Key && view.StreetsOpaque,"no province-scale water gate");
                await InspectBankSurface(middle,SurveyVerge(view),span,false);
            }
            finally { app.World.Day=day;CityMapLayer.PreviewEra=era; }
            await OpenDeltaBank((middle,bank,span,_)=>InspectBankSurface(middle,bank,span,true));
        }

        static async Task InspectBankSurface(PlanetLocation middle,PlanetLocation bank,float span,bool archive)
        {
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
                const string metres="_TownBankMetresPerTile";
                float bound=m.GetFloat(metres);
                Check(Mathf.Abs(bound-1/nav.GroundMetre)<.002f && (archive || Mathf.Abs(bound-span)<.002f),
                    "live ground and water bank rulers diverged");
                Report($"BANK RULER world={bound:F3} surveyed={span:F3} archive={archive}");
                string name=archive?"bank-":"district-bank-";
                Color32[] basis,lit,still;
                try
                {
                    // RestoreCampaign rebuilds modern natural provinces even
                    // on this earlier save. Match the archive-only street
                    // projection during both synchronous exposures.
                    if(archive)m.SetFloat(metres,span);
                    m.SetFloat(parameter,0);
                    Shot(null,true);
                    basis=Shot(name+"base-"+zoom,true);
                    m.SetFloat(parameter,saved);
                    lit=Shot(name+zoom,true);
                    still=Shot(null,true);
                }
                finally { m.SetFloat(parameter,saved);m.SetFloat(metres,bound); }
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
