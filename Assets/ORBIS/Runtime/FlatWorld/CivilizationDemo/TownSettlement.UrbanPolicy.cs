using System;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        CityDistrictPlan districtPlan=CityDistrictPlan.Empty;
        double districtWork;
        internal int AcceptedEra=>UpgradeSchedule?.Built.Era??CityViewBuilder.EraOf(Site);

        // Fractional shifts are saved even between mesh phases. In steady
        // state no district array is allocated on a simulation tick.
        internal CityDistrictPlan Districts=>districtWork>0?districtPlan.Advance(districtWork):districtPlan;
        internal CityDistrictPlan PublishedDistricts=>districtPlan;
        internal bool CanPlanDistricts=>Site?.City?.Alive==true && !Village && !PioneerFounded;

        void InstallDistricts(CityDistrictPlan next)
        {
            var updated=next??CityDistrictPlan.Empty;
            if(districtPlan.Signature!=updated.Signature && UpgradeSchedule!=null)UpgradeRevision++;
            districtPlan=updated;
            districtWork=0;
        }

        internal bool AssignDistrict(CityPoint point,double radius,DistrictPolicy policy)
        {
            if(!CanPlanDistricts)return false;
            if((policy==DistrictPolicy.Finance || policy==DistrictPolicy.Relocate) && AcceptedEra<4)return false;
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
            if(UpgradeSchedule?.Pending==true)return 0;
            if(!districtPlan.Renewal && Site.Population>=6000 && AcceptedEra>=(Site.District==null?5:2))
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
            var deliver=supplyUpgrade??=IssueUpgrade;
            var next=districtPlan.Build(available*.5/unit,ref districtWork,deliver,out double used);
            if(!ReferenceEquals(districtPlan,next))
            {
                districtPlan=next;
                UpgradeRevision++;
            }
            return used*unit;
        }

        internal bool OwesDistrictSupply=>districtPlan.Pending &&
            CityDistrictPlan.NeedsSupply(districtPlan.CurrentWork+districtWork);
        bool RenovationOrder(CityRenovation job,out int assigned,out float progress)
        {
            assigned=0;progress=job.Published;
            if(districtPlan.CurrentPermit!=job.Permit || UpgradeSchedule?.Pending==true ||
                Site.Population<1 || UnderSiegeBlockade ||
                TownWallDefense.TryGetContact(Site.City,Site.Key,Site.Tile,out _))return false;
            double current=districtPlan.CurrentWork+districtWork;
            if(current<=job.Start || current>=job.Finish)return false;
            progress=job.Progress(current);
            if(!OwesDistrictSupply)assigned=RecoveryHands(Site.Population);
            return true;
        }
    }
}
