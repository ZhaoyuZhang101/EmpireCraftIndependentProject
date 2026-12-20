using System;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal CityFacilityWorks FacilityWorks { get; private set; }
        int facilityMonth=-1, academyCount=-1, facilityHands;
        double facilityDay=double.NaN;
        bool legacyFacilities;

        // Match the one campus reserved in the street plan. A renamed
        // school is the same order, and a future foundation is not a plot.
        internal static AW3AcademyRecord StreetAcademy(City city)
        {
            if(AW3Systems.Enabled && city.World.AW3?.Schools?.Academies!=null)
                foreach(var academy in city.World.AW3.Schools.Academies)
                    if(academy!=null && academy.CityId==city.Id && academy.FoundedMonth<=city.World.Month)
                        return academy;
            return null;
        }

        internal static long MineIdentity(in GatheringSite site) =>
            unchecked(((long)site.Tile*397^(long)Math.Round(site.Longitude*1e9))*1000000007L^
                (long)Math.Round(site.Latitude*1e9));
        internal static long DockIdentity(int tile,int water)=>((long)tile<<32)|(uint)water;

        bool OwnsFacilities=>!Village && Site?.City?.Alive==true && WorkWorld!=null &&
            Site.City.World?.Map==WorkWorld && Site.Rural==null;

        void InstallFacilityWorks(CityFacilityWorks incoming)
        {
            legacyFacilities=incoming==null;
            FacilityWorks=incoming;
            facilityMonth=-1;facilityDay=double.NaN;
            facilityHands=OwnsFacilities && incoming?.Pending==true ? RecoveryHands(Site.Population) : 0;
            if(incoming!=null)UpgradeRevision++;
        }

        internal void RegisterFacilityWorks()
        {
            if(!OwnsFacilities)return;
            var city=Site.City;
            // A pre-extension save already owns its municipal buildings.
            // Newly founded seats, including pioneer camps, start from zero.
            bool inherited=FacilityWorks==null && (legacyFacilities ||
                !PioneerFounded && (city.FoundedMonth<=0 || city.FoundedMonth<city.World.Month));
            FacilityWorks??=new CityFacilityWorks(inherited);
            SurveyFacilities(city,true,inherited);
        }

        void SurveyFacilities(City city,bool schools,bool inherited)
        {
            var work=FacilityWorks;
            int prior=work.Revision;
            facilityMonth=city.World.Month;
            facilityDay=Math.Floor(DevelopmentDay);
            if(schools)
            {
                academyCount=city.World.AW3?.Schools?.Academies?.Count??0;
                var academy=StreetAcademy(city);
                work.Request(CityBuildingKind.Academy,academy?.AcademyId??0,
                    academy==null ? 0 : Math.Clamp(academy.Level,1,3),inherited);
            }
            // The fleet is already paid. Its two tile keys survive even if
            // the terrain survey is not available on the first frame of a save.
            if(FlatHarvestResources.TryGetExisting(WorkWorld,out var stores) &&
                stores.FishingFleets.TryGetValue(city.Id,out var fleet))
                work.Request(CityBuildingKind.FishingDock,DockIdentity(fleet.DockTile,fleet.WaterTile),1,inherited);
            else work.Request(CityBuildingKind.FishingDock,0,0);

            if(CityGatheringSites.TryGetSurvey(city,out _,out var stone,out var gold,out var iron))
            {
                RegisterMine(CityBuildingKind.Quarry,stone);
                RegisterMine(CityBuildingKind.GoldMine,gold);
                RegisterMine(CityBuildingKind.IronMine,iron);
                work.FinishSurvey();
            }
            if(prior!=work.Revision)UpgradeRevision++;

            void RegisterMine(CityBuildingKind kind,GatheringSite? source)
            {
                if(source.HasValue)work.Request(kind,MineIdentity(source.Value),1,work.InheritMinerals);
                else work.Request(kind,0,0);
            }
        }

        double FacilityShift(double from,double day,int rate,ref double daylight,double diverted)
        {
            var work=FacilityWorks;
            if(work==null || !OwnsFacilities || rate<=0 || day<=from)return 0;
            var city=Site.City;
            int revision=work.Revision;
            bool schools=facilityMonth!=city.World.Month ||
                academyCount!=(city.World.AW3?.Schools?.Academies?.Count??0);
            if(schools || facilityDay!=Math.Floor(day))SurveyFacilities(city,schools,false);
            // Do not credit time prior to discovery, or build a mine on
            // yesterday's lost territory before reading a fresh survey.
            facilityHands=0;
            if(revision!=work.Revision || !work.Pending || Site.Population<=0 ||
                UnderSiegeBlockade || TownWallDefense.TryGetContact(city,Site.Key,Site.Tile,out _))return 0;
            int hands=RecoveryHands(Site.Population);
            if(hands==0)return 0;
            double scale=FlatWorldApp.CalendarSecondsPerDay*(double)rate;
            if(daylight<0)daylight=DaylightDays(from,day,Site.Location.Longitude,Site.Location.Latitude)*scale;
            double available=Math.Max(0,daylight-diverted);
            double unit=scale*.5/hands;
            double used=work.Advance(available*.5/unit,supplyUpgrade??=IssueUpgrade);
            if(used>0 && work.Pending)facilityHands=hands;
            if(revision!=work.Revision)UpgradeRevision++;
            return used*unit;
        }

        bool TryFacilityOrder(CityFacility facility,out long jobId,out int assigned,out float progress)
        {
            jobId=facility.WorkId;assigned=0;progress=(facility.Construction-.5f)/3;
            if(!CityFacilityWorks.Manages(facility.Kind))return false;
            // An asynchronous map can still be showing the predecessor's
            // scaffold. Never send today's workers to yesterday's address.
            if(FacilityWorks==null || !FacilityWorks.TryGet(facility.Kind,out var order) ||
                jobId==0 || order.Job!=jobId || order.Phase!=facility.Construction)return true;
            progress=order.Progress;
            if(order.Funded && facilityHands>0 && !UnderSiegeBlockade &&
                !TownWallDefense.TryGetContact(Site.City,Site.Key,Site.Tile,out _))
                assigned=Math.Min(facilityHands,RecoveryHands(Site.Population));
            return true;
        }
    }
}
