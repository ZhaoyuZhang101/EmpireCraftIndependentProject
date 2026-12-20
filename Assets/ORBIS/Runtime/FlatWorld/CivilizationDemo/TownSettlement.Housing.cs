using System;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;
using Timer=System.Diagnostics.Stopwatch;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // Session-only hints. A load or a catalogue change must validate the
        // saved receipt against the actual plots before using this shortcut.
        internal long HousingReviewed, HousingReceipt, HousingNextCheck;
    }

    public sealed partial class TownCivilizationDemo
    {
        // This office serves the whole world. Only a delivered plan can become
        // a register. The map and the panorama may be playing another century.
        sealed class HousingSurvey
        {
            public TownSettlement Town;
            public TownSite Site;
            public UrbanSurvey Built;
            public long Plan,Stamp,Borders;
            public int Catalogue;
            public CitySite Railway;
            public CityViewTerrain.Survey Land;
            public bool Sampled;
            public Task<(int addresses,int residents)> Job;
        }

        int nextRegister;
        HousingSurvey checkingHomes;

        static long HousingKey(TownSettlement town,in UrbanSurvey built)
        {
            var s=town.Site;
            // The deed, origin and original bearings survive a change of
            // government. No frame numbers, time of day or process string hash.
            long h=unchecked((long)built.Seed);
            void Add(long value)=>h=unchecked((h^value)*1099511628211L);
            Add(s.Tile);Add(built.Step);Add(built.Era);Add((int)built.Form);Add(built.Capital?1:0);
            Add(built.RuralStage);Add((int)built.Trade);Add(built.Roads!=null?1:0);
            Add(BitConverter.DoubleToInt64Bits(s.Location.Longitude));
            Add(BitConverter.DoubleToInt64Bits(s.Location.Latitude));
            Add(BitConverter.DoubleToInt64Bits(s.Scale));
            Add((long)(s.District?.DeedSignature??0));Add(town.WorkWorld.EffectiveTerrainRevision);
            foreach(char c in s.ArchitectureFamily??s.Family??"")Add(c);
            var history=s.City.GetGrowthSteps();
            if(history?.Length==7)
                for(int i=1;i<=built.Era;i++)Add(Math.Min(history[i],built.Step));
            Add(town.PublishedDistricts.Signature);
            var repair=town.Recovery;
            if(repair?.HasLoss==true)
            {
                Add((long)repair.District(1));Add((long)repair.District(2));Add((long)repair.District(3));
            }
            return h;
        }

        bool HasTitle(TownSettlement town,TownSite s) =>
            s!=null && !s.Village && !town.PioneerFounded && s.Scale>0 &&
            (town.Site==s || town.Site?.Key==s.Key && TownDemoView.SameGround(s,town.Site)) &&
            s.City?.Alive==true && s.City.World==empire && town.WorkWorld==empire.Map &&
            empire.CityAt(s.Tile)==s.City && (s.District==null || s.District.Matches(s.City));

        // Reproduce the urban border test in CityViewTerrain. A counter is
        // local to one load, and nearby villages can clip a chart beyond the
        // distance at which the town renderer lists its neighbours.
        long HousingBorders(TownSite site)
        {
            const double half=CityViewTerrain.MapHalfExtent;
            long borders=0;
            foreach(var other in catalog.Sites)
            {
                if(other.Key==site.Key || other.Scale<=0)continue;
                var v=site.LocalMetres(other.Location);
                double d=v.magnitude;
                if(!(d>.1 && d<half*4) || d*(other.Village?.62f:.5f)>1.42*half)continue;
                borders=unchecked(borders+(long)CityRng.Hash(other.Village?1UL:0,
                    BitConverter.DoubleToInt64Bits(v.x),BitConverter.DoubleToInt64Bits(v.y)));
            }
            return borders;
        }

        bool CurrentTitle(HousingSurvey item)
        {
            var s=item.Site;
            if(!states.TryGetValue(s.Key,out var town) || town!=item.Town || !HasTitle(town,s) ||
                item.Land?.Matches(town)==false || town.UpgradeSchedule is not CityUpgradeSchedule schedule ||
                !schedule.Built.SamePlan(item.Built) || schedule.Built.Roads!=item.Built.Roads ||
                HousingKey(town,item.Built)!=item.Plan)return false;
            if(item.Catalogue!=catalog.Revision)
            {
                long borders=HousingBorders(s);
                if(item.Land!=null && borders!=item.Borders)return false;
                item.Borders=borders;item.Catalogue=catalog.Revision;
            }
            return true;
        }

        bool HousingInputs(HousingSurvey item,out CityFacilitySnapshot facilities,out long stamp)
        {
            var town=item.Town;var s=town.Site;
            facilities=null;stamp=0;
            long h=item.Plan;
            void Add(long value)=>h=unchecked((h^value)*1099511628211L);
            void Point(CityPoint p){Add(BitConverter.DoubleToInt64Bits(p.X));Add(BitConverter.DoubleToInt64Bits(p.Y));}
            Add(item.Borders);
            if(item.Built.Era>=4)
            {
                // Poll only the actual railway. Keep the pending request
                // separate from the completed street chart owned by Grow.
                item.Railway??=new CitySite();
                if(!RegionalPassengerService.BindCorridors(item.Railway,s,actual:true))return false;
                var lines=item.Railway.PassengerCorridors;
                Add(lines.Length);
                foreach(var line in lines)Point(line);
            }
            facilities=CityFacilitySnapshot.Capture(s,town,false);
            // Include the public and military plots actually supplied to
            // Grow. Crew counts and translated labels cannot displace a home.
            foreach(var plot in facilities.Plots)
            {
                Add((int)plot.Kind);Add(plot.Tier);Add(plot.Construction);Add(plot.LocalLot);
                if(plot.Survey.HasValue){Point(plot.Survey.Value);Point(plot.Axis);}
            }
            stamp=h|1L;
            return true;
        }

        long ReviewKey(TownSettlement town,long plan) => unchecked(
            (((plan*397+town.NeighborRevision)*397+catalog.Revision)*397+town.Completed)*397+
            (town.FacilityWorks?.Revision??0));

        void RememberHousing(HousingSurvey item,long stamp)
        {
            var town=item.Town;
            town.HousingReviewed=ReviewKey(town,item.Plan);
            town.HousingReceipt=stamp;
            // Rail redirects, new military plots and finished prospecting
            // do not all increment a municipal order revision.
            town.HousingNextCheck=Timer.GetTimestamp()+5*Timer.Frequency;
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
                long plan=HousingKey(town,built);
                if(town.HousingReviewed==ReviewKey(town,plan) && Timer.GetTimestamp()<town.HousingNextCheck &&
                    s.City.HasHousingSurvey(town.HousingReceipt))continue;
                checkingHomes=new HousingSurvey{Site=s,Town=town,Built=built,Plan=plan,Catalogue=-1};
                break;
            }
        }

        void AdvanceHousing()
        {
            if(EmpireSimulation.InMonth(empire))return;
            // The cheap catalogue cursor can run while the field queue is
            // full. Sampling, railway polls and layout work take turns.
            if(checkingHomes==null){consecutiveFields=0;ReviewHomes();return;}
            if(fieldSurveyUsed)return;
            consecutiveFields=0;
            var item=checkingHomes;
            if(item.Job?.IsCompleted==false)return;
            if(item.Job?.IsFaulted==true)
            {
                checkingHomes=null;
                Debug.LogException(item.Job.Exception.GetBaseException());
                return;
            }
            if(item.Job?.IsCanceled==true || !CurrentTitle(item)){checkingHomes=null;return;}
            if(item.Land!=null && !item.Sampled)
            {
                item.Sampled=item.Land.Advance(Timer.GetTimestamp()+Math.Max(1L,Timer.Frequency/2000));
                return;
            }
            if(!HousingInputs(item,out var facilities,out long stamp))return;
            var town=item.Town;var s=town.Site;var built=item.Built;
            if(s.City.HasHousingSurvey(stamp))
            {
                RememberHousing(item,stamp);checkingHomes=null;
                return;
            }
            if(item.Job!=null)
            {
                checkingHomes=null;
                if(item.Stamp!=stamp)return;
                var census=item.Job.Result;
                s.City.AcceptHousing(stamp,census.addresses,census.residents);
                RememberHousing(item,stamp);
                return;
            }
            if(item.Land==null)
            {
                item.Land=new CityViewTerrain.Survey(town,CityViewTerrain.MapHalfExtent,catalog.Sites);
                return;
            }
            item.Stamp=stamp;
            var plot=CityViewBuilder.MakeSite(s,town,catalog.Sites,item.Land.Terrain,built.Era,built);
            plot.PassengerCorridors=item.Railway?.PassengerCorridors;
            string family=s.ArchitectureFamily??s.Family??"";
            if(!farmSizes.TryGetValue(family,out var sizes))farmSizes[family]=sizes=CityViewStage.MeasureModels(family);
            var plan=CityUpgradeDrawing.Plan(CityViewBuilder.History(s,built.Era,record:false),built);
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
