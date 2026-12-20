using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;
using Timer=System.Diagnostics.Stopwatch;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal CityFarm Cropland { get; private set; }
        internal int FarmVersion {get;private set;}
        internal long FieldSurveyKey;
        internal DistrictFootprint SurveyedFields;
        DistrictFootprint occupiedFields;
        internal bool FieldPending;
        internal bool ManagedBeds=>Village && (FieldPending || Cropland?.Plots.Count>0);
        int FieldRosterSize => CrewSize(Village,Site?.Population??0);
        internal int FieldHands => FieldHandsFor(FieldRosterSize);

        int FieldHandsFor(int count)
        {
            if(count==0 || Site.Scale<=0 || UnderSiegeBlockade)return 0;
            int limit=Village?CityFarm.MaxCrew:2,n=0;
            for(int i=0;i<roster.Length && i<count && n<limit;i++)
                if(FitWorker(roster[i]))n++;
            return n;
        }
        internal Resident FarmResident(int slot)
        {
            int count=Math.Min(roster.Length,FieldRosterSize);
            for(int i=0;i<count;i++)
                if(FitWorker(roster[i]) && slot--==0)return roster[i];
            return null;
        }
        void PrepareGrowers(int count)
        {
            if(count==0 || roster.Length>=count)return;
            int first=roster.Length;
            Array.Resize(ref roster,count);
            for(int i=first;i<count;i++){roster[i]=NewResident(i);RegisterHousehold(i);}
        }

        internal void RegisterFarm(CityFarm next,bool preserve)
        {
            if(next==Cropland)return;
            if(preserve && next!=null)next.Inherit(Cropland);
            else Cropland?.Release(WorkWorld);
            Cropland=next;
            occupiedFields=null;
            if(next!=null && (next.Plots.Count>0 || next.Returning) && Site!=null)PrepareGrowers(FieldRosterSize);
            if(ConfirmFields())Cropland?.Rebind(WorkWorld);
            FarmVersion++;
        }

        // The field worker and the visible street map use the same title.
        // Check a changed deed once, not once per plot and calendar tick.
        bool ConfirmFields()
        {
            var district=Site?.District;
            if(district==null || Cropland==null || Cropland.Plots.Count==0)return true;
            if(!district.Matches(Site.City) || !CityFarmSurvey.SameChart(Cropland,Site))return false;
            if(occupiedFields==district)return true;
            occupiedFields=district;
            if(Cropland.ReleaseForeignPlots(district)>0)FarmVersion++;
            return true;
        }

        internal void FieldShift(double from,double until,int rate,ref double daylight)
        {
            if(Cropland==null || Site==null || !ConfirmFields() ||
               (Cropland.Plots.Count==0 && !Cropland.Returning))return;
            if(daylight<0)daylight=DaylightDays(from,until,Site.Location.Longitude,Site.Location.Latitude)
                *FlatWorldApp.CalendarSecondsPerDay*rate;
            if(daylight<=0)return;
            // Reoccupying an empty village need not invalidate its land survey.
            // Grow its saved roster when people return, even off camera.
            int count=FieldRosterSize;
            PrepareGrowers(count);
            int hands=FieldHandsFor(count);
            if(hands==0)return;
            int stock=OverlandEconomyDirector.StockIdForSite(Site.Key,Village);
            var owner=Site.City?.World?.CityAt(Site.Tile)??Site.City;
            int old=Cropland.Revision;
            int realm=owner?.Realm?.Id??RealmId;
            float yield=owner==null?1:DisasterSystem.HarvestFactor(owner);
            if(until>from)
                Cropland.AdvanceCalendar(WorkWorld,from,until,FlatWorldApp.CalendarSecondsPerDay*rate,hands,realm,stock,yield);
            else Cropland.Advance(WorkWorld,until,daylight,hands,realm,stock,yield);
            if(old!=Cropland.Revision)FarmVersion++;
        }

    }

    public sealed partial class TownCivilizationDemo
    {
        // Survey the same lots independently of the camera. Load one immutable
        // chart at a time under a frame budget, then replay growth off-thread.
        // Opening, hovering or closing a window does not generate a harvest.
        sealed class FieldSurvey
        {
            public TownSettlement Town;
            public TownSite Site;
            public int Era,Population;
            public long Key;
            public CityViewTerrain.Survey Terrain;
            public Task<CityFarm> Layout;
        }
        readonly Queue<FieldSurvey> fieldQueue=new(),villageQueue=new();
        readonly Dictionary<string,CitySizes> farmSizes=new();
        FieldSurvey measuring;
        bool fieldSurveyUsed;
        int consecutiveFields;
        int nextFarmReview;
        double reviewDay=double.NaN;

        void ReviewFields(TownSettlement town)
        {
            var s=town.Site;
            int era=CityViewBuilder.StreetEra(s,town);
            if(s.Rural!=null)CityViewBuilder.RegisterMarket(s,catalog.Sites);
            bool rural=s.Village && s.Rural!=null && s.RuralStage<=2 && LivelihoodSystem.Of(s.Rural)==LivelihoodSystem.Farm;
            bool active=s.Scale>0 && (rural || !s.Village && era<2 && !town.UsesPaidStreets && !town.UsesPioneerCamp);
            if(!active)
            {
                if(town.FieldSurveyKey!=0 || town.Cropland?.Plots.Count>0)
                {
                    town.FieldSurveyKey=0;town.FieldPending=false;town.SurveyedFields=null;
                    if(town.Cropland!=null)
                    {
                        var empty=new CityFarm(town.Cropland.Chart,town.Cropland.Depot,new CityLayout());
                        town.RegisterFarm(empty,true);
                        if(!empty.Returning)town.RegisterFarm(null,false);
                    }
                }
                return;
            }
            int pop=s.Population;
            long key=unchecked((((long)s.Tile*1511+town.NeighborRevision)*31+s.RuralStage)*7+era);
            key=unchecked((key*397+town.WorkWorld.EffectiveTerrainRevision)*397+(s.Rural?.seed??0));
            key=unchecked((key*397+(rural?0:CityViewBuilder.StepOf(pop)))*397+
                (s.ArchitectureFamily??s.Family??"").GetHashCode());
            if(key==0)key=1;
            if(key==town.FieldSurveyKey &&
               (town.SurveyedFields==null?s.District==null:town.SurveyedFields.Matches(s.City)))return;
            town.FieldSurveyKey=key;
            town.SurveyedFields=s.District;
            town.FieldPending=true;
            (rural?villageQueue:fieldQueue).Enqueue(new FieldSurvey{Town=town,Site=s,Era=era,Population=pop,Key=key});
        }

        void SurveyFields()
        {
            var sites=catalog.Sites;
            if(sites.Count==0)return;
            if(nextFarmReview>=sites.Count)
            {
                if(!double.IsNaN(reviewDay) && Math.Abs(host.CalendarDay-reviewDay)<1)return;
                nextFarmReview=0;
            }
            if(nextFarmReview==0)reviewDay=host.CalendarDay;
            for(int i=0;i<3 && nextFarmReview<sites.Count;i++)
                ReviewFields(states[sites[nextFarmReview++].Key]);
        }

        void AdvanceSurveys()
        {
            fieldSurveyUsed=false;
            SurveyFields();
            // The two offices share a single layout worker. A stale result
            // still occupies that slot until the detached calculation ends.
            if(checkingHomes?.Job?.IsCompleted==false)return;
            if(measuring==null)
            {
                if(villageQueue.Count==0 && fieldQueue.Count==0)return;
                measuring=villageQueue.Count>0?villageQueue.Dequeue():fieldQueue.Dequeue();
            }
            var item=measuring;var s=item.Site;var town=item.Town;
            fieldSurveyUsed=item.Layout!=null;
            if(item.Layout!=null && !item.Layout.IsCompleted)return;
            if(item.Key!=town.FieldSurveyKey || !states.TryGetValue(s.Key,out var live) || live!=town)
            {measuring=null;return;}
            if(s.District!=null && !s.District.Matches(town.Site?.City) ||
               item.Terrain!=null && !item.Terrain.Matches(town) ||
               !ReferenceEquals(s,town.Site) && !TownDemoView.SameGround(s,town.Site))
            {
                measuring=null;town.FieldSurveyKey=0;ReviewFields(town);return;
            }
            if(item.Layout!=null)
            {
                measuring=null;town.FieldPending=false;
                if(item.Layout.IsCanceled)
                {
                    town.FieldSurveyKey=0;ReviewFields(town);
                    return;
                }
                if(item.Layout.IsFaulted)
                {
                    town.FieldSurveyKey=0;
                    Debug.LogException(item.Layout.Exception.GetBaseException());
                    return;
                }
                var farm=item.Layout.Result;
                town.RegisterFarm(farm,true);
                return;
            }
            // During a continuous backlog leave every third terrain slice
            // for a selected register. Keep both deadlines independent and
            // spend only one of them per frame, even on a paused calendar.
            if(checkingHomes!=null && !EmpireSimulation.InMonth(empire))
            {
                if(consecutiveFields==2)return;
                consecutiveFields++;
            }
            fieldSurveyUsed=true;
            long deadline=Timer.GetTimestamp()+Math.Max(1L,Timer.Frequency/1200);
            item.Terrain??=new CityViewTerrain.Survey(town,CityViewTerrain.MapHalfExtent,catalog.Sites);
            if(!item.Terrain.Advance(deadline))return;
            string family=s.ArchitectureFamily??s.Family??"";
            if(!farmSizes.TryGetValue(family,out var sizes))farmSizes[family]=sizes=CityViewStage.MeasureModels(family);
            // A promoted district's farm must deliver to the same warehouse
            // and approach as the published streets, even on a cold load.
            UrbanSurvey? original=s.PromotedSeat && town.UpgradeSchedule is CityUpgradeSchedule order?
                CityUpgradeDrawing.PublicStreets(order):null;
            var entry=CityViewBuilder.MakeSite(s,town,catalog.Sites,item.Terrain.Terrain,item.Era,original);
            if(entry.UnwalledVillage && s.Rural?.market_road is RuralSettlement.MarketRoad record &&
               record.steps<0 && record.Matches(s.Rural.seed))record.steps=entry.MarketSteps;
            var plan=original.HasValue?CityUpgradeDrawing.Plan(CityViewBuilder.History(s,item.Era),original.Value):
                entry.UnwalledVillage ? new List<(int era,int population)>{(item.Era,Math.Max(0,item.Population))}
                : CityViewBuilder.Plan(CityViewBuilder.History(s,item.Era),item.Era,item.Era);
            var facilities=entry.UnwalledVillage?null:CityFacilitySnapshot.Capture(s,town,false);
            var chart=new FarmChart(s.Location.Longitude,s.Location.Latitude,s.Scale);
            item.Layout=Task.Run(()=>
            {
                var result=CityViewBuilder.Grow(entry,s.Name,plan,sizes,facilities?.Plots);
                if(result.Error!=null)throw result.Error;
                var depot=default(CityPoint);
                int rank=-1;
                foreach(var lot in result.Layout.Lots)
                foreach(var building in lot.Buildings)
                {
                    int priority=building.Kind switch
                    {
                        CityBuildingKind.FarmGranary=>4, CityBuildingKind.Granary=>3,CityBuildingKind.Store=>2,
                        CityBuildingKind.Longhouse=>1,_=>0
                    };
                    if(priority<=rank)continue;
                    rank=priority;
                    depot=building.Centre-building.Axis.Perp*(building.Depth*.5+.82);
                }
                return new CityFarm(chart,depot,result.Layout);
            });
        }
    }
}
