using System;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        CityDistrictPlan districtPlan=CityDistrictPlan.Empty;
        double districtWork, nextDistrictPhase;

        // Fractional shifts are saved even between mesh phases. In steady
        // state no district array is allocated on a simulation tick.
        internal CityDistrictPlan Districts=>districtWork>0?districtPlan.Advance(districtWork):districtPlan;
        internal CityDistrictPlan PublishedDistricts=>districtPlan;
        internal bool CanPlanDistricts=>Site?.City?.Alive==true && !Village && !PioneerFounded;

        void InstallDistricts(CityDistrictPlan next)
        {
            districtPlan=next??CityDistrictPlan.Empty;
            districtWork=0;
            double cursor=districtPlan.AutomaticWork;
            for(int i=0;i<districtPlan.Count;i++)
                if(districtPlan[i].Work<CityDistrictPlan.Complete){cursor=districtPlan[i].Work;break;}
            nextDistrictPhase=10-cursor%10;
        }

        internal bool AssignDistrict(CityPoint point,double radius,DistrictPolicy policy)
        {
            if(!CanPlanDistricts)return false;
            if((policy==DistrictPolicy.Finance || policy==DistrictPolicy.Relocate) && CityViewBuilder.EraOf(Site)<4)return false;
            var previous=Districts;
            var next=previous.Assign(point,radius,policy);
            if(ReferenceEquals(previous,next) || previous.Signature==next.Signature)return false;
            InstallDistricts(next);
            return true;
        }

        // Recovery has first claim. Spend a share of the remaining shift
        // so a municipal order cannot starve normal housing or field work.
        // One worker-day is twelve hours of daylight. Catch-up, pausing
        // and time acceleration use the same calendar, never camera time.
        double DistrictShift(double from,double day,int rate,ref double daylight,double recovery)
        {
            if(rate<=0 || !CanPlanDistricts || Site.Population<=0 || day<=from)return 0;
            if(!districtPlan.Renewal && Site.Population>=6000 && CityViewBuilder.EraOf(Site)>=(Site.District==null?5:2))
                InstallDistricts(Districts.BeginRenewal());
            if(!districtPlan.Pending || UnderSiegeBlockade ||
               TownWallDefense.TryGetContact(Site.City,Site.Key,Site.Tile,out _))return 0;
            int hands=RecoveryHands(Site.Population);
            if(hands<1)return 0;
            double shift=FlatWorldApp.CalendarSecondsPerDay*(double)rate;
            if(daylight<0)daylight=DaylightDays(from,day,Site.Location.Longitude,Site.Location.Latitude)*shift;
            double available=Math.Max(0,daylight-recovery);
            if(available==0)return 0;
            double unit=shift*.5/hands;
            double used=Math.Min(districtPlan.Remaining-districtWork,available*.5/unit);
            districtWork+=used;
            if(districtWork+1e-9>=nextDistrictPhase)
            {
                // Place an exact boundary on the same side of the phase when
                // several sub-frame operations round a few ulps below it.
                double boundary=Math.Round((districtWork-nextDistrictPhase)/10)*10+nextDistrictPhase;
                InstallDistricts(districtPlan.Advance(Math.Abs(boundary-districtWork)<1e-9?boundary:districtWork));
            }
            return used*unit;
        }
    }
}
