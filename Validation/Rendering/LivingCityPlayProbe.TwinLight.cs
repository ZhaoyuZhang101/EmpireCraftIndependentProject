#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal bool SoftCorners=>surface.IsKeywordEnabled("CITY_SOFT_SHADOW") && paving.IsKeywordEnabled("CITY_SOFT_SHADOW");
        internal void SetSoftCorners(bool enabled)
        {
            foreach(var material in new[]{surface,paving})
                if(enabled)material.EnableKeyword("CITY_SOFT_SHADOW");
                else material.DisableKeyword("CITY_SOFT_SHADOW");
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Compare both PCF paths on the same projected wall and winter
        // court without advancing the walkers, weather or simulation time.
        static async Task CheckTwinLight()
        {
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"));
            var catalogue=new TownSiteCatalog(demo.Empire);catalogue.Refresh();
            site=catalogue.Sites.First(t=>t.Key==2);
            var next=catalogue.Sites.First(t=>t.Key==25);
            app.SetFieldSaveTestPause(true);
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            float tile=Mathf.PI*2/app.World.Width,unit=tile/site.Scale;
            var mid=site.Offset(site.LocalMetres(next.Location)*.5f);
            await CentreOn(mid,unit*4.1f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque &&
                demo.CityMaps?.Access(2)?.TwinPorts?.Length>0,"twin court",85);
            await Frames(120);
            var corner=demo.CityMaps.Access(2).TwinPorts.First(t=>t.OtherKey==25).End;
            await CentreOn(site.Offset(new Vector2((float)corner.X,(float)corner.Y)),unit*24);
            await Frames(78);
            var city=demo.Streets;
            var current=city.Site;
            void Refresh()=>city.Tick(nav,demo.CityMaps,current,tile,0);
            Report($"LIGHT focus={current.Key} sun={nav.SurfaceMaterial.GetVector("_FlatSun")} clock={app.CalendarDay:R}");
            var full=Shot("bend-solar",true);
            CheckRoofSnow(city,full);
            bool advanced=city.SoftCorners;
            Report($"LIGHT pcf={advanced} shader={SystemInfo.graphicsShaderLevel} colour={QualitySettings.activeColorSpace}");
            try
            {
                Check(advanced || SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11 ||
                    SystemInfo.graphicsShaderLevel<45,"missing hardware sun variant");
                city.SetSoftCorners(false);
                Refresh();
                var sharp=Shot("bend-hard",true);
                city.SetSoftCorners(advanced);
                city.SkipOpenGround=true;
                Refresh();
                Shot("bend-bed");
                city.SkipOpenGround=false;
                city.SkipShadows=true;
                Refresh();
                var bare=Shot("bend-bare",true);
                int count=0;
                for(int i=0;i<bare.Length;i++)if(bare[i].g-full[i].g>12)count++;
                long delta=0;
                int changed=0,hard=0;
                for(int i=0;i<full.Length;i++)
                {
                    int d=Math.Abs(full[i].g-sharp[i].g);
                    if(d>2)changed++;
                    if(bare[i].g-sharp[i].g>12)hard++;
                    delta+=d;
                }
                Report($"LIGHT cast pixels={count}/{bare.Length} hard={hard} changed={changed} mean={delta/(double)full.Length:F3}");
                Check(!advanced || (changed>100 && Math.Abs(hard-count)<bare.Length*.03),
                    "hardware shadow filter lost the original footprint");
                Check(count>500,"no midday shade");
            }
            finally
            {
                city.SetSoftCorners(advanced);
                city.SkipShadows=false;
                city.SkipOpenGround=false;
                Refresh();
            }
        }
    }
}
#endif
