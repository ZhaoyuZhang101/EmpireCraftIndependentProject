// -cityMode RainLock. Compare the submitted accessories of each actual actor,
// including while crossing, accelerating, passing peers and switching LOD.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal IEnumerable<(TownCrowdResident person,Vector3 grip,Vector3 top)> SubmittedRain => actors.RainSubjects;
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckRainLock()
        {
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            site=catalogue.Sites.First(s=>s.Key==5);
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            CityMapLayer.PreviewEra=5;
            float angle=Mathf.PI*2/app.World.Width;
            await CentreOn(site.Location,angle/site.Scale*6.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==5 && demo.Streets.Plan?.Era==5 &&
                demo.Streets.Paved && demo.Streets.StreetsOpaque,"rain lock streets",70);
            var view=demo.Streets;
            try
            {
                view.OpticClock=36;
                view.Column(new Color(1,.4f,0,.94f));
                await Wait(()=>view.Moisture.x>.9f && view.RainGearDrawn>0,"rain on pedestrians",20);
                await Frames(80);
                var seen=new Dictionary<uint,bool>();
                int swaps=0,observations=0,umbrellas=0,capes=0;
                for(int n=0;n<600;n++)
                {
                    if(n==180 || n==440)await CentreOn(site.Location,angle/site.Scale*(n==180 ? 12f:6.5f));
                    if(n%80==0)view.Column(new Color(1,.4f,0,n%160==0?.94f:.39f));
                    view.OpticClock+=.1f;
                    view.Tick(nav,demo.CityMaps,site,angle,.1f,view.Town,.1f);
                    foreach(var (person,grip,top) in view.SubmittedRain)
                    {
                        bool open=top!=default;
                        uint id=person.Appearance;
                        if(seen.TryGetValue(id,out bool last) && last!=open)
                        {
                            swaps++;
                            if(swaps<=5)Report($"RAIN_SWAP t={n*.1f} id={id} umbrella={open} job={person.Profession} at={person.Feet}");
                        }
                        seen[id]=open;
                        if(open)umbrellas++;else capes++;
                        observations++;
                    }
                    if(n%12==0)await Frames(1);
                    if(n==48 || n==300)Shot("street-lock-"+n);
                }
                Report($"RAIN_LOCK seconds=60 id={seen.Count} samples={observations} umbrella={umbrellas} capes={capes} kindChanges={swaps}");
                Check(seen.Count>8 && umbrellas>100 && capes>100 && swaps==0,"umbrella/coat swaps or missing pedestrians");
            }
            finally
            {
                if(view.WeatherFixture){UnityEngine.Object.Destroy(view.WeatherFixture);view.WeatherFixture=null;}
            }
        }
    }
}
#endif
