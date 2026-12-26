#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
using System;
using System.Diagnostics;
using System.Text;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        struct FirstLotCost
        {
            internal int Count,Skyline,Facilities;
            internal long Models,Place,Front,Peak;
        }
        FirstLotCost[] firstLotCosts;
        long lotLast,lotBegin,lotSetup,lotDuration;
        int lotUploads,lotQueries,lotWork,preloadedModels;

        partial void TraceFirstLot(LotPhase phase,CityBuilding building)
        {
            if(districtOwner!=null)return;
            long now=Stopwatch.GetTimestamp(),elapsed=now-lotLast;
            lotLast=now;
            if(phase==LotPhase.Begin)
            {
                if(firstLotCosts==null)firstLotCosts=new FirstLotCost[64];
                else Array.Clear(firstLotCosts,0,firstLotCosts.Length);
                lotQueries=lotWork=0;
                preloadedModels=skylineModels.Count;
                lotBegin=lotLast=Stopwatch.GetTimestamp();
                return;
            }
            if(phase==LotPhase.Ready){lotSetup=elapsed;return;}
            if(phase==LotPhase.End){lotDuration=now-lotBegin;lotUploads=SkylineUploads;return;}
            if(phase==LotPhase.Request)return;
            ref var cost=ref firstLotCosts[(int)building.Kind];
            if(phase==LotPhase.Resolved)
            {
                cost.Count++;lotQueries++;
                cost.Models+=elapsed;
                if(elapsed>cost.Peak)cost.Peak=elapsed;
                if(IsSkyline(building))cost.Skyline++;
                if(building.Facility!=null)cost.Facilities++;
                if(IsSiteWork(building))lotWork++;
            }
            if(phase==LotPhase.Placed)cost.Place+=elapsed;
            if(phase==LotPhase.Done)cost.Front+=elapsed;
        }

        internal string CheckLotArrival()
        {
            if(firstLotCosts==null || lotQueries==0)return "ENTRY LOT no active sample";
            static double Ms(long value)=>value*1000.0/Stopwatch.Frequency;
            var breakdown=new StringBuilder();
            long models=0,place=0,front=0;
            for(int i=0;i<firstLotCosts.Length;i++)
            {
                ref var c=ref firstLotCosts[i];
                if(c.Count==0)continue;
                models+=c.Models;place+=c.Place;front+=c.Front;
                breakdown.Append($" {(CityBuildingKind)i}={c.Count}/{c.Skyline}/{c.Facilities}:"+
                    $"{Ms(c.Models):F2}/{Ms(c.Peak):F2}/{Ms(c.Place):F2}/{Ms(c.Front):F2}");
            }
            return $"ENTRY LOT #{site.Key} requests={lotQueries} liveWork={lotWork} skylineUploads={lotUploads} preloaded={preloadedModels} "+
                $"total={Ms(lotDuration):F2} setup={Ms(lotSetup):F2} models={Ms(models):F2} "+
                $"place={Ms(place):F2} front={Ms(front):F2} other={Ms(lotDuration-lotSetup-models-place-front):F2} "+
                "kind=lots/sky/facility:model/peak/place/front"+breakdown;
        }
    }
}
#endif
