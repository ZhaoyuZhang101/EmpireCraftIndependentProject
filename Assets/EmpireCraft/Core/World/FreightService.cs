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
        public bool IsFreight => Kind<=OverlandDispatchKind.CityProcurement || Kind==OverlandDispatchKind.ReconstructionAid;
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
            return manifest??=$"{cargo}\n领队 {LeaderName} · {RealmName}\n{DemandReason}";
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
        Dictionary<int,List<int>> repairRoutes;
        readonly HashSet<int> surveyed=new HashSet<int>();
        // Rural roads are player-visible construction projects, not diplomatic
        // plans. Only completed stamped roads can run unsupervised. Reuse the
        // small search scratch and time-slice long lists of provincial villages.
        readonly Queue<(int Tile,int Steps)> frontier=new Queue<(int,int)>();
        readonly HashSet<int> reached=new HashSet<int>();
        Dictionary<int,int> predecessor;
        List<RuralSettlement> villages;
        int villageVersion=-1, villageNext;
        int version=-1, next;
        float untilPoll;
        EmpireWorld owner;

        public void Poll(EmpireWorld world,float seconds,List<OverlandDispatch> discovered)
        {
            if (world==null || !ReferenceEquals(world,EmpireWorld.Current) ||
                !(seconds>0f) || float.IsInfinity(seconds)) return;
            if(!ReferenceEquals(owner,world))
            {
                owner=world; version=-1; next=0; untilPoll=0; roads.Clear(); repairRoutes=null;
                villageVersion=-1; villageNext=0; villages=null;
            }
            if((untilPoll-=seconds)>0f) return;
            untilPoll=.5f;
            var links=RoadBuildingSystem.All;
            if(villages==null || villageVersion!=RuralSettlementSystem.Revision)
            {
                villageVersion=RuralSettlementSystem.Revision;
                villages=RuralSettlementSystem.Save();
                if(villageNext>=villages.Count)villageNext=0;
            }
            if(links.Count==0 && villages.Count==0) {roads.Clear(); repairRoutes=null; next=0;return;}
            if(version!=RoadNetwork.Version || roads.Count!=links.Count)
            {
                version=RoadNetwork.Version;
                repairRoutes=null;
                roads.Clear();
                foreach(var key in links.Keys) roads.Add(key);
                if(next>=roads.Count) next=0;
            }
            busy.Clear();
            foreach(var d in world.OverlandDispatches)
                if(!d.IsFinished) busy.Add(Pair(d.FromSiteKey,d.ToSiteKey));
            for(int i=0;i<Math.Min(6,villages.Count);i++)
            {
                var rural=villages[villageNext++];
                if(villageNext==villages.Count)villageNext=0;
                if(!ProvincialEconomy.Active(world,rural))continue;
                var parent=world.CityAt(world.Map.Index(rural.x,rural.y));
                if(parent?.Alive!=true || parent.Realm?.Alive!=true || busy.Contains(Pair(-rural.id,parent.Id)))continue;
                int steps=RouteLength(world,rural,parent);
                if(steps<1 || CityStyleSystem.Roadless(parent))continue;
                string family=Names.PeopleOf(parent)??"Huaxia", realm=parent.Realm.Name;
                var trip=OverlandEconomyDirector.TryCreateDemandDispatch(world,
                    parent.Id,false,parent.Name,parent.Id,realm,family,
                    -rural.id,true,RuralSettlementSystem.Label(rural),parent.Id,realm,family,
                    Math.Max(18f,steps*7.5f),freightOnly:true);
                if(trip==null)continue;
                busy.Add(Pair(-rural.id,parent.Id));
                discovered?.Add(trip);
            }
            int count=Math.Min(ChecksPerPulse,roads.Count);
            // A normal outbound sale can empty a transfer depot before its
            // downstream neighbour has a chance to place a repair order.
            // Survey exactly the same window before opening general trade.
            surveyed.Clear();
            for(int i=0;i<count;i++)
            {
                var edge=roads[(next+i)%roads.Count];
                if(!links.TryGetValue(edge,out var road) || road.grade<=0)continue;
                Relief(world.CityByKey(edge.Item1));
                Relief(world.CityByKey(edge.Item2));
            }
            void Relief(City target)
            {
                if(target==null || !surveyed.Add(target.Id))return;
                var need=OverlandEconomyDirector.SurveyRepairs(target);
                if(!need.Short || need.Deliveries>0)return;
                repairRoutes??=RepairRoutes(world);
                var trip=OverlandEconomyDirector.PrioritizeRepairs(world,target,need,repairRoutes,busy);
                if(trip==null)return;
                busy.Add(Pair(trip.FromSiteKey,trip.ToSiteKey));
                discovered?.Add(trip);
            }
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

        // Lazily materialised only in a damaged district. Grades, closures
        // and actual road plans are checked again when each load is booked.
        Dictionary<int,List<int>> RepairRoutes(EmpireWorld world)
        {
            var neighbors=new Dictionary<int,List<int>>();
            void Add(int a,int b)
            {
                if(!neighbors.TryGetValue(a,out var row))neighbors.Add(a,row=new List<int>());
                row.Add(b);
            }
            foreach(var (a,b) in roads)
            {
                if(a<0 || b<0 || a>=world.Cities.Count || b>=world.Cities.Count || a==b)continue;
                Add((int)a,(int)b); Add((int)b,(int)a);
            }
            foreach(var row in neighbors.Values)row.Sort();
            return neighbors;
        }

        // Used by the settlement survey as well as the freight scheduler. Caller must have a live rural settlement and its parent.
        public int RouteLength(EmpireWorld world,RuralSettlement rural,City parent)=>TraceLane(world,rural,parent,null);

        // Only a camera following a remote load asks for geometry. Keep the
        // scheduler's normal reachability check free of predecessor records.
        public int TraceLane(EmpireWorld world,RuralSettlement rural,City parent,List<int> route)
        {
            route?.Clear();
            if(world?.Map==null || rural==null || parent?.World!=world || !parent.Alive)return 0;
            var map=world.Map;
            int start=map.Index(rural.x,rural.y), end=parent.Tile;
            if(start==end || map.Buildings[start] is not (Orbis.Flat.Structure.Road or Orbis.Flat.Structure.Bridge) ||
                !SettlementGround.RoadTile(map,start) || !SettlementGround.RoadTile(map,end))return 0;
            frontier.Clear(); reached.Clear();
            if(route!=null)(predecessor??=new Dictionary<int,int>()).Clear();
            reached.Add(start);
            frontier.Enqueue((start,0));
            while(frontier.Count>0 && reached.Count<=256)
            {
                var (here,steps)=frontier.Dequeue();
                if(steps>=48)continue;
                for(int d=0;d<4;d++)
                {
                    int tile=map.SphereNeighbor(here,d);
                    if(reached.Contains(tile) || tile!=end && map.Buildings[tile] is not (Orbis.Flat.Structure.Road or Orbis.Flat.Structure.Bridge) ||
                        world.TileCity[tile]>=0 && world.RealmAt(tile)!=parent.Realm ||
                        !SettlementGround.RoadTile(map,tile) || !SettlementGround.RoadEdge(map,here,tile))continue;
                    if(tile==end)
                    {
                        if(route!=null)
                        {
                            route.Add(end);
                            for(int at=here;at!=start;at=predecessor[at])route.Add(at);
                            route.Add(start);
                            route.Reverse();
                        }
                        return steps+1;
                    }
                    if(route!=null)predecessor[tile]=here;
                    reached.Add(tile);
                    frontier.Enqueue((tile,steps+1));
                }
            }
            return 0;
        }

        static (int,int) Pair(int a,int b) => a<b ? (a,b) : (b,a);
    }
}
