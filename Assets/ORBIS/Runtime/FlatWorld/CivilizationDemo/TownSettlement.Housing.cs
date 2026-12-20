using System;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;
using Timer=System.Diagnostics.Stopwatch;

namespace Orbis.Flat
{
    public sealed partial class TownCivilizationDemo
    {
        // This office serves the whole world. Only a delivered plan can become
        // a register. The map and the panorama may be playing another century.
        sealed class HousingSurvey
        {
            public TownSettlement Town;
            public TownSite Site;
            public UrbanSurvey Built;
            public long Stamp;
            public CityViewTerrain.Survey Land;
            public Task<(int addresses,int residents)> Job;
        }

        int nextRegister;
        HousingSurvey checkingHomes;

        static long HousingKey(TownSettlement town,in UrbanSurvey built)
        {
            var s=town.Site;
            // The deed, origin and original bearings survive a change of
            // government. No frame numbers, time of day or process string hash.
            ulong h=CityRng.Hash(built.Seed,s.Tile,((long)built.Step<<12)+
                (built.Era<<8)+((int)built.Form<<4)+(built.Capital?8:0)+built.RuralStage+1);
            h=CityRng.Hash(h,(long)(s.District?.DeedSignature??0),town.WorkWorld.EffectiveTerrainRevision);
            foreach(char c in s.ArchitectureFamily??s.Family??"")h=unchecked(h*397+c);
            h=CityRng.Hash(h,town.Completed,town.NeighborRevision);
            var rules=town.PublishedDistricts;
            h=CityRng.Hash(h,rules.Signature,town.FacilityWorks?.Revision??0);
            var repair=town.Recovery;
            if(repair?.HasLoss==true)
            {
                h=CityRng.Hash(h,(long)repair.District(1),(long)repair.District(2));
                h=CityRng.Hash(h,(long)repair.District(3),0);
            }
            return unchecked((long)h)|1L;
        }

        bool HasTitle(TownSettlement town,TownSite s) =>
            s!=null && !s.Village && town.Site==s && !town.PioneerFounded && s.Scale>0 &&
            s.City?.Alive==true && s.City.World==empire && town.WorkWorld==empire.Map &&
            empire.CityAt(s.Tile)==s.City && (s.District==null || s.District.Matches(s.City));

        bool CurrentTitle(HousingSurvey item)
        {
            var s=item.Site;
            return states.TryGetValue(s.Key,out var town) && town==item.Town && HasTitle(town,s) &&
                item.Land.Matches(town) && town.UpgradeSchedule is CityUpgradeSchedule schedule &&
                schedule.Built.SamePlan(item.Built) && HousingKey(town,item.Built)==item.Stamp;
        }

        void ReviewHomes()
        {
            var sites=catalog.Sites;
            for(int i=0;i<Math.Min(3,sites.Count);i++)
            {
                if(nextRegister>=sites.Count)nextRegister=0;
                var s=sites[nextRegister++];
                if(s.Village || !states.TryGetValue(s.Key,out var town) ||
                    town.UpgradeSchedule is not CityUpgradeSchedule schedule)continue;
                var built=schedule.Built;
                if(built.Vacant || built.Rural || built.Era<2)
                {
                    if(s.City.InfillResidents()>0 && HasTitle(town,s))s.City.AcceptHousing(1,0,0);
                    continue;
                }
                if(!HasTitle(town,s))continue;
                long stamp=HousingKey(town,built);
                if(s.City.HasHousingSurvey(stamp))continue;
                checkingHomes=new HousingSurvey{Site=s,Town=town,Built=built,Stamp=stamp,
                    Land=new CityViewTerrain.Survey(town,CityViewTerrain.MapHalfExtent,sites)};
                break;
            }
        }

        void AdvanceHousing()
        {
            if(EmpireSimulation.InMonth(empire))return;
            // Farms take first use of the single survey budget. A finished
            // worker can be collected even if a new rural survey is waiting.
            if(checkingHomes==null)
            {
                if(measuring==null && fieldQueue.Count==0 && villageQueue.Count==0)ReviewHomes();
                return;
            }
            var item=checkingHomes;
            if(item.Job!=null)
            {
                if(!item.Job.IsCompleted)return;
                checkingHomes=null;
                if(item.Job.IsFaulted){Debug.LogException(item.Job.Exception.GetBaseException());return;}
                if(item.Job.IsCanceled || !CurrentTitle(item))return;
                var census=item.Job.Result;
                item.Site.City.AcceptHousing(item.Stamp,census.addresses,census.residents);
                return;
            }
            if(measuring!=null || fieldQueue.Count!=0 || villageQueue.Count!=0)return;
            if(!CurrentTitle(item)){checkingHomes=null;return;}
            if(!item.Land.Advance(Timer.GetTimestamp()+Math.Max(1L,Timer.Frequency/2000)))return;
            var town=item.Town;var s=item.Site;var built=item.Built;
            var plot=CityViewBuilder.MakeSite(s,town,catalog.Sites,item.Land.Terrain,built.Era,built);
            if(built.Era>=4 && !RegionalPassengerService.BindCorridors(plot,s,actual:true))return;
            string family=s.ArchitectureFamily??s.Family??"";
            if(!farmSizes.TryGetValue(family,out var sizes))farmSizes[family]=sizes=CityViewStage.MeasureModels(family);
            var plan=CityUpgradeDrawing.Plan(CityViewBuilder.History(s,built.Era,record:false),built);
            var facilities=CityFacilitySnapshot.Capture(s,town,false);
            var zoning=facilities.Districts?.HasOrders==true?facilities.Districts:null;
            var repair=town.Recovery?.HasLoss==true?SiegeMarks(s)?.Reconstruction:null;
            string name=s.Name;
            // The worker holds immutable inputs only. Do not retain the
            // resulting graph, textures, people or a reference to the world.
            item.Job=Task.Run(()=>
            {
                var result=CityViewBuilder.Grow(plot,name,plan,sizes,facilities.Plots,
                    planning:zoning,market:facilities.Market);
                if(result.Error!=null)throw result.Error;
                return CityAmenities.Housing(result.City,result.Layout,repair);
            });
        }
    }
}
