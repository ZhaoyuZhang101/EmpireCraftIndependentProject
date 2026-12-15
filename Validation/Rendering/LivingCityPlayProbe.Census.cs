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
        internal int ValidationStaged=>namingSlot;
        internal int ValidationBadNames()
        {
            int wrong=0;
            for(int i=0;i<namingSlot;i++)
            {
                int id=TownSettlement.MaxCrew+i;
                if(Town.StreetRecord(id)!=null)continue;
                if(pendingNames?[i]!=TownCrowdResident.LocalName(site,id))wrong++;
            }
            var world=site.City.World;
            int month=world.Month;
            try
            {
                if(!SameNamingContext())wrong++;
                world.Month++;
                if(SameNamingContext())wrong++;
            }
            finally {world.Month=month;}
            return wrong;
        }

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
            int staged=0,bad=0,slices=0,writes=0;
            await Wait(()=>
            {
                if(!demo.InStreets || demo.Streets.Plan.Era!=5)return false;
                var layer=demo.Streets;
                if(layer.ValidationStaged>staged)
                {
                    Check(layer.ValidationStaged-staged<=32,"unbounded name slice");
                    staged=layer.ValidationStaged;
                    bad+=layer.ValidationBadNames();
                    slices++;
                    for(int i=0;i<staged;i++)if(layer.Town.StreetRecord(TownSettlement.MaxCrew+i)!=null)writes++;
                }
                return layer.ResidentCount>100;
            },"census district",55);
            Report($"NAMES staged={staged} slices={slices} wrong={bad} registeredEarly={writes} released={demo.Streets.ValidationStaged==0}");
            Check(staged>=100 && slices>=4 && bad==0 && writes==0 && demo.Streets.ValidationStaged==0,
                "name preparation changed household data or retained an obsolete word list");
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
