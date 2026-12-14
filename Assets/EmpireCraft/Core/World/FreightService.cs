using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public enum FreightStop : byte { OnRoad, Loading, Unloading }

    public sealed partial class OverlandDispatch
    {
        // The clock already persisted since save v12 includes both stops. The money,
        // reservations and stock transfers still belong exclusively to the director.
        public bool Returning => Phase == OverlandPhase.Returning;
        public bool IsFreight => Kind <= OverlandDispatchKind.CityProcurement;
        public OverlandCargoBundle Payload => Returning ? ReturnCargo : OutboundCargo;
        public string Destination => Returning ? FromName : ToName;
        public float HandlingFraction => Payload.IsEmpty || IsFinished ? 0f :
            Math.Min(.12f, (1.6f + .05f*Math.Min(24,Payload.TotalUnits)) / Math.Max(4f,TravelDurationSeconds));
        public float RoadProgress
        {
            get
            {
                float stop=HandlingFraction;
                return Math.Max(0f,Math.Min(1f,(Progress-stop)/(1f-2f*stop)));
            }
        }
        public FreightStop Stop
        {
            get
            {
                float t=Returning ? 1f-Progress : Progress, stop=HandlingFraction;
                return t<stop ? FreightStop.Loading : t>1f-stop ? FreightStop.Unloading : FreightStop.OnRoad;
            }
        }
        public float LoadFraction
        {
            get
            {
                float stop=HandlingFraction;
                return stop<=0f ? 0f : Math.Max(0f,Math.Min(1f,Math.Min(Progress,1f-Progress)/stop));
            }
        }
        public OverlandCargoType PrincipalGood
        {
            get
            {
                var cargo=Payload;
                int best=0;
                var type=OverlandCargoType.None;
                for(int i=1;i<=(int)OverlandCargoType.Iron;i++)
                {
                    int count=cargo.Get((OverlandCargoType)i);
                    if(count>best) {best=count;type=(OverlandCargoType)i;}
                }
                return type;
            }
        }

        string caption, manifest;
        FreightStop captionStop;
        OverlandPhase captionPhase;

        public string MapCaption()
        {
            // A manifest only changes when a leg settles. Avoid formatting the same
            // names, cargo lists and counts on every rendered frame.
            var stop=Stop;
            if (caption!=null && stop==captionStop && Phase==captionPhase) return caption;
            manifest=null;
            captionStop=stop;
            captionPhase=Phase;
            string title=KindTitle();
            string head=$"{title} · {(IsFreight?PartySize:MigrantsCount)}人";
            if(!IsFreight) return caption=$"{head}\n{FromName}→{ToName}";
            string cargo=Payload.IsEmpty ? (Returning?"空车返程":"采买"+OverlandCargoBundle.NameOf(DesiredBuyType)) :
                (stop==FreightStop.Loading ? "装货 " : stop==FreightStop.Unloading ? "卸货 " : Returning ? "载回 " : "运 ")+Payload.Summary();
            return caption=$"{head} · {Destination}\n{cargo}";
        }

        public string Manifest()
        {
            string cargo=MapCaption();
            return manifest??=$"{cargo}\n{LeaderName} · {RealmName}\n{DemandReason}";
        }
    }

    /// <summary>
    /// Samples the funded road graph independently of map visibility. No tile scan
    /// or visual objects. The saved party is the only reservation for a corridor.
    /// An empty road can request a new dispatch after its previous one returns.
    /// </summary>
    public sealed class FreightService
    {
        const int ChecksPerPulse=24;
        readonly List<(long,long)> roads=new List<(long,long)>();
        readonly HashSet<(int,int)> busy=new HashSet<(int,int)>();
        int version=-1, next;
        float untilPoll;
        EmpireWorld owner;

        public void Poll(EmpireWorld world,float seconds,List<OverlandDispatch> discovered)
        {
            if (world==null || !ReferenceEquals(world,EmpireWorld.Current) ||
                !(seconds>0f) || float.IsInfinity(seconds)) return;
            if(!ReferenceEquals(owner,world))
            {
                owner=world; version=-1; next=0; untilPoll=0; roads.Clear();
            }
            if((untilPoll-=seconds)>0f) return;
            untilPoll=.5f;
            var links=RoadBuildingSystem.All;
            if(links.Count==0) {roads.Clear(); next=0;return;}
            if(version!=RoadNetwork.Version || roads.Count!=links.Count)
            {
                version=RoadNetwork.Version;
                roads.Clear();
                foreach(var key in links.Keys) roads.Add(key);
                if(next>=roads.Count) next=0;
            }
            busy.Clear();
            foreach(var d in world.OverlandDispatches)
                if(!d.IsFinished) busy.Add(Pair(d.FromSiteKey,d.ToSiteKey));
            int count=Math.Min(ChecksPerPulse,roads.Count);
            for (int i=0;i<count;i++)
            {
                var key=roads[next++];
                if(next==roads.Count) next=0;
                if(!links.TryGetValue(key,out var link) || link.grade<=0 ||
                    key.Item1<0 || key.Item2<0 || key.Item1>=world.Cities.Count || key.Item2>=world.Cities.Count) continue;
                var pair=Pair((int)key.Item1,(int)key.Item2);
                if(busy.Contains(pair)) continue;
                var plan=RoadNetwork.PlanOf(key);
                if(plan==null || plan.tiles.Count<2) continue;
                var a=world.Cities[(int)key.Item1];
                var b=world.Cities[(int)key.Item2];
                if(!a.Alive || !b.Alive || a.Realm==null || b.Realm==null || a==b) continue;
                var trip=OverlandEconomyDirector.TryCreateDemandDispatch(world,
                    a.Id,false,a.Name,a.Id,a.Realm.Name,Names.PeopleOf(a)??"Huaxia",
                    b.Id,false,b.Name,b.Id,b.Realm.Name,Names.PeopleOf(b)??"Huaxia",
                    Math.Max(18f,(plan.tiles.Count-1)*7.5f));
                if(trip==null) continue;
                busy.Add(pair);
                discovered?.Add(trip);
            }
        }

        static (int,int) Pair(int a,int b) => a<b ? (a,b) : (b,a);
    }
}
