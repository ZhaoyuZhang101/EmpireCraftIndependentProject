// -cityMode Census exercises local population growth without advancing the
// clock. A remote family event must not restart this street's foot traffic.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal void ValidationRefreshHouseholds()
        {
            livesRevision=unchecked(livesRevision-1);
            Census();
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckCensusChanges()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            float span=Mathf.PI*2/app.World.Width/site.Scale;
            double midday=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=midday-Math.Floor(midday);
            await CentreOn(site.Location,span*8.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Plan.Era==5 && demo.Streets.ResidentCount>100,
                "census district",55);
            await Frames(130);
            var street=demo.Streets;
            var city=street.Site.City;
            Check(street.Site.Key==site.Key && !street.Site.Village && street.WalkersDrawn>12,"census street not visible");
            double population=city.Population;
            var before=street.Residents.ToArray();
            int n=before.Length;
            var locals=before.Where(p=>p.Record==null).ToArray();
            Check(locals.Length>=30,"no sampled local households");
            var stalled=locals.First(p=>p.Drawn);
            stalled.TrafficWait=1.75f;
            int retained=0;
            for(int j=0;j<8;j++)
            {
                street.ValidationRefreshHouseholds();
                retained+=street.Residents.Count(p=>p.Record==null && Array.IndexOf(locals,p)>=0);
            }
            int present=0,restored=0;
            try
            {
                city.Population=Math.Floor(Math.Pow((n-1)/4d,2));
                street.ValidationRefreshHouseholds();
                Check(street.ResidentCount==n-1,"shrink did not remove the last sampled resident");
                for(int i=0;i<n-1;i++)if(street.Residents[i]==before[i])present++;
            }
            finally
            {
                city.Population=population;
                street.ValidationRefreshHouseholds();
            }
            for(int i=0;i<n-1;i++)if(street.Residents[i]==before[i])restored++;
            var match=street.Residents.FirstOrDefault(p=>p.Person==stalled.Person);
            Report($"CENSUS remote={retained}/{locals.Length*8} shrink={present}/{n-1} restore={restored}/{n-1} wait={match?.TrafficWait:F2}");
            Check(retained==locals.Length*8 && present==n-1 && restored==n-1 && match==stalled && match.TrafficWait==1.75f,
                "a minor census revision reset walkers or their queue delay");
            Check(street.ResidentCount==n && before[n-1].Household==street.Residents[n-1].Household,
                "a returning household lost its existing identity");
        }
    }
}
#endif
