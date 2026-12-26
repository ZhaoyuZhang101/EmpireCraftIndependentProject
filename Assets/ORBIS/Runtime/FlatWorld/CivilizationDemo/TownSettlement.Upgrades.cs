using System;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal CityUpgradeSchedule UpgradeSchedule { get; private set; }
        internal int UpgradeRevision { get; private set; }
        int quotedMonth=-1, activeUpgradeHands;
        Func<int,int,bool> supplyUpgrade;

        int MunicipalRoster(int population) => CountWorkers(population,
            CityUpgradeSchedule.PublicCrewLimit(population,Village),true);

        // A single crane/lot still has at most three working positions.
        // Only a funded set of parallel orders can draw additional hands.
        internal int PublicWorksHands
        {
            get
            {
                int population=Site?.Population??0;
                if(population==0 || UnderSiegeBlockade)return 0;
                if(UpgradeSchedule?.Funded==true || UsesPaidStreets && Completed==Lots.Length)
                    return MunicipalRoster(population);
                return ConstructionShift(population);
            }
        }

        // Settlements which started with an expedition already have individual
        // paid contracts, a layout and an independent bill for the first house.
        bool HasSurvey => !PioneerFounded && Site?.City?.Alive==true &&
            Site.City.World?.Map==WorkWorld && Site.Rural?.fort!=true;

        internal void RegisterSurvey(TownSettlement inherited=null)
        {
            RegisterFacilityWorks();
            if(!HasSurvey)return;
            var demand=CityViewBuilder.Census(Site);
            if(UpgradeSchedule==null)
            {
                if(inherited?.UpgradeSchedule!=null && inherited.Village && Site.PromotedSeat &&
                    inherited.Site?.Tile==Site.Tile)
                {
                    UpgradeSchedule=inherited.UpgradeSchedule;
                    InheritCivicLots(inherited);
                }
                else
                {
                    // Opening cities have existing homes. A new colony starts
                    // with an empty building survey, even if the camera never visits.
                    bool newSite=Site.Rural!=null && Site.Rural.founded>0 && Site.Rural.founded==Site.City.World.Month;
                    UpgradeSchedule=new CityUpgradeSchedule(newSite?demand.EmptySite():demand);
                }
                UpgradeRevision++;
            }
            QuoteSurvey(demand);
        }

        void QuoteSurvey(in UrbanSurvey demand)
        {
            quotedMonth=Site.City.World.Month;
            var prior=UpgradeSchedule.Target;
            // An already populous settlement can qualify for the outer ward
            // on the very day it learns bronze casting. Deliver the inner
            // wall first. Both tenders still need hands, timber and stone.
            var quote=demand;
            if(!demand.Rural && !Site.PromotedSeat && demand.Era==3 && UpgradeSchedule.Built.Era<2)
                quote=new UrbanSurvey(demand.Seed,2,demand.Step,demand.RuralStage,demand.Population,
                    demand.Period,demand.Periods,demand.Trade,demand.Form,demand.Capital,demand.Vacant,demand.Roads);
            if(Site.PromotedSeat)UpgradeSchedule.RequestAtSeat(quote);
            else UpgradeSchedule.Request(quote);
            if(!prior.SamePlan(UpgradeSchedule.Target))UpgradeRevision++;
            // Record history on the calendar, independent of visiting a town.
            if(!Site.Village)CityViewBuilder.RecordSurvey(Site,demand);
        }

        bool IssueUpgrade(int wood,int stone)
        {
            City owner=Site.City;
            if(owner?.Realm==null || !owner.Alive || WorkWorld==null ||
                owner.World.Map!=WorkWorld || owner.World.CityAt(Site.Tile)!=owner)return false;
            // The expedition's endowment belongs to the local store. Wood,
            // stone and any later consignments are also on the parent books.
            if(Village && FlatHarvestResources.TryGetExisting(WorkWorld,out var state))
            {
                lock(owner.World.Ledger)
                {
                    int key=OverlandEconomyDirector.StockIdForSite(Site.Key,true);
                    if(state.Cities.TryGetValue(key,out var local) &&
                        state.Realms.TryGetValue(owner.Realm.Id,out var realm) &&
                        Covers(local) && Covers(realm) && Covers(state.Camp))
                    {
                        Debit(local); Debit(realm); Debit(state.Camp);
                        return true;
                    }
                }
            }
            // An outlying ward may also be supplied by the capital. Its
            // repair reservations and pioneering stock take precedence.
            return EeCityWorks.TrySpend(owner,wood,0,stone,0);
            bool Covers(HarvestStockpile s)=>s.Wood>=wood && s.Stone>=stone;
            void Debit(HarvestStockpile s){s.Wood-=wood;s.Stone-=stone;}
        }

        double UpgradeShift(double from,double until,int rate,ref double daylight,double diverted)
        {
            var work=UpgradeSchedule;
            if(work==null || !HasSurvey || rate<=0 || until<=from)return 0;
            double seconds=0;
            activeUpgradeHands=0;
            if(work.Pending && Site.Population>0 && !UnderSiegeBlockade &&
                !TownWallDefense.TryGetContact(Site.City,Site.Key,Site.Tile,out _))
            {
                int hands=MunicipalRoster(Site.Population);
                if(hands>0)
                {
                    double scale=FlatWorldApp.CalendarSecondsPerDay*(double)rate;
                    if(daylight<0)daylight=DaylightDays(from,until,Site.Location.Longitude,Site.Location.Latitude)*scale;
                    double available=Math.Max(0,daylight-diverted);
                    double unit=scale*.5/hands;
                    int prior=work.Phase, completed=work.Completed;
                    bool funded=work.Funded;
                    // Reserve time for house contracts and maintenance. A
                    // higher playback speed does not mint extra work days.
                    double days=work.Advance(available*.75/unit,supplyUpgrade??=IssueUpgrade);
                    seconds=days*unit;
                    if(work.Funded)activeUpgradeHands=Math.Min(3,hands);
                    if(prior!=work.Phase || funded!=work.Funded || completed!=work.Completed)UpgradeRevision++;
                }
            }
            // A demand first seen at month end gets no credit for past work.
            if(quotedMonth!=Site.City.World.Month)QuoteSurvey(CityViewBuilder.Census(Site));
            return seconds;
        }

        internal bool TryRoadConstructionOrder(CityLayout sheet,long jobId,out int assigned,out float progress,
            CityBuilding building=null)
        {
            var work=UpgradeSchedule;
            // Publication can trail the calendar. An unfinished building
            // can keep its team through a course change on the same tender.
            // A delivered street or a superseded plan can no longer hire.
            bool live=jobId!=0 && sheet?.MatchesUpgrade(work)==true &&
                (building!=null?building.UpgradeActive(work.Phase):
                    work.Phase>0 && work.Phase<CityLayout.OpenUpgradeRoads);
            assigned=live && work.Funded && !UnderSiegeBlockade && Site?.Population>0 &&
                !TownWallDefense.TryGetContact(Site.City,Site.Key,Site.Tile,out _)?
                Math.Min(activeUpgradeHands,MunicipalRoster(Site.Population)):0;
            progress=live?work.Progress:0;
            return live;
        }

        // The view borrows residents for these orders. Asking about a site
        // never spends stock, advances its timer or recruits another citizen.
        internal bool TryConstructionOrder(CityBuilding b,out long jobId,out int assigned,out float progress,
            out CityBuildingKind target,out int storeys,CityLayout sheet=null)
        {
            jobId=0; assigned=0; progress=0;
            target=b?.Kind??CityBuildingKind.House;
            storeys=Math.Max(1,b?.Storeys??1);
            if(b==null || Site==null)return false;
            var facility=b.Facility;
            int stage=Math.Max(b.Construction,facility?.Construction??0);
            if(stage<=0)return false;
            progress=(stage-.5f)/3;
            if(b.UpgradeJob!=0)
            {
                jobId=b.UpgradeJob;
                if(!TryRoadConstructionOrder(sheet,jobId,out assigned,out float fraction,b))return false;
                progress=b.UpgradeProgress(fraction);
                return true;
            }
            if(facility!=null && LocalOrder(facility,out jobId,out assigned,out progress))return true;
            if(facility!=null && CityFacilityWorks.Manages(facility.Kind) &&
                TryFacilityOrder(facility,out jobId,out assigned,out progress))return true;
            if(b.ContractIndex>=0)return PaidOrder(b,out jobId,out assigned,out progress);
            if(facility!=null && facility.Kind>=CityBuildingKind.Barracks && facility.Kind<=CityBuildingKind.Airbase)
                return MilitaryOrder(facility,out jobId,out assigned,out progress);
            if(b.Renovation==null)return false;
            var remodel=b.Renovation;
            jobId=remodel.Job;target=remodel.Target;storeys=remodel.To;
            RenovationOrder(remodel,out assigned,out progress);
            return true;
        }
    }
}
