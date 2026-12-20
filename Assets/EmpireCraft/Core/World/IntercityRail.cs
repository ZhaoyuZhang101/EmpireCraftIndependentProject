using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    /// <summary>
    /// Passenger-only rail access. The operating company follows the road
    /// rights and city eras of the active campaign. No stock, migration,
    /// tech unlocks or buildings are written when a map asks for a service.
    /// </summary>
    public static class IntercityRail
    {
        // Keep the plans for the two preview periods separate from the live
        // network. Static ported road and diplomacy APIs must see this world.
        static readonly ConditionalWeakTable<EmpireWorld,RailRegistry> registries=new();

        public static IntercityRailNetwork For(EmpireWorld world,int previewEra=-1) =>
            Lookup(world,previewEra,long.MaxValue);

        // Main-thread rendering should never force a continental survey on a
        // single frame. Return false with an empty board while the new survey
        // is pending, particularly on border or city ownership changes.
        public static bool Poll(EmpireWorld world,int previewEra,out IntercityRailNetwork network,
            double milliseconds=.55)
        {
            long deadline=Stopwatch.GetTimestamp()+Math.Max(1L,
                (long)(Stopwatch.Frequency*Math.Clamp(milliseconds,0,100)/1000));
            network=Lookup(world,previewEra,deadline);
            if(network!=null)return true;
            network=IntercityRailNetwork.Empty;
            return false;
        }

        static IntercityRailNetwork Lookup(EmpireWorld world,int previewEra,long deadline)
        {
            if(world?.Map==null || !ReferenceEquals(EmpireWorld.Current,world))return IntercityRailNetwork.Empty;
            if(!registries.TryGetValue(world,out var registry))
                registries.Add(world,registry=new RailRegistry());
            return registry.Get(world,previewEra<4?-1:Math.Min(previewEra,5),deadline);
        }

        // For loading custom scenarios which replace the tile arrays without
        // incrementing a map revision. Ordinary paint tools use the revisions.
        public static void Invalidate(EmpireWorld world)
        {
            if(world!=null)registries.Remove(world);
        }

        internal static long Pair(int a,int b)=>((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);

        sealed class RailRegistry
        {
            readonly RailwayCache live=new(),steam=new(),electric=new();
            public IntercityRailNetwork Get(EmpireWorld world,int era,long deadline)=>
                (era==5?electric:era==4?steam:live).Get(world,era,deadline);
        }

        sealed class RailwayCache
        {
            WorldData map;
            long stamp,riders;
            IntercityRailSurvey pending;
            IEnumerator<bool> work;
            IntercityRailNetwork prior;
            readonly List<(City town,int era,bool open)> candidates=new();
            readonly Dictionary<int,(int era,bool open,string family)> policy=new();

            internal IntercityRailNetwork Get(EmpireWorld w,int preview,long deadline)
            {
                candidates.Clear();policy.Clear();
                long id=1469598103934665603,demand=id;
                void Mix(long value)=>id=unchecked((id^value)*1099511628211L);
                Mix(w.TerritoryRevision);
                Mix(w.Map.EffectiveTerrainRevision);Mix(w.Map.TileRevision);
                // Background surveys of hypothetical roads do not change an
                // operating railway. Maintained links, grades and actual
                // closures are hashed below, plus terrain and ownership above.
                foreach(var city in w.Cities)
                {
                    if(city?.Alive!=true || city.Realm?.Alive!=true || city.Realm.IsWild ||
                        (uint)city.Tile>=(uint)w.Map.Count || city.Population<1)continue;
                    int realm=city.Realm.Id;
                    if(!policy.TryGetValue(realm,out var state))
                    {
                        string culture=IntercityRailPolicy.Culture(city.Realm);
                        int era=preview==5?5:Math.Max(preview,IntercityRailPolicy.Era(culture));
                        state=(era,era>=4 && IntercityRailPolicy.Open(city.Realm,culture),
                            era>=4?CityStyleSystem.Family(culture):"");
                        policy.Add(realm,state);
                    }
                    if(state.era<4)continue;
                    // Established() stamps an unstyled city on first use. Read
                    // the stored family or resolve its culture without writing.
                    string family=city.GetOrCreate(true)?.map_style;
                    if((string.IsNullOrEmpty(family)?state.family:family)=="nomad")
                        continue;
                    if(w.LiveWars.Count>0 && OverlandEconomyDirector.IsCityUnderAttack(w,city))continue;
                    Mix(city.Id);Mix(city.Tile);Mix(realm);
                    demand=unchecked((demand^(city.IsCapital()?-city.PopulationCount():city.PopulationCount()))*1099511628211L);
                    Mix(state.open?state.era:-state.era);
                    candidates.Add((city,state.era,state.open));
                }
                if(candidates.Count<2)
                {
                    work?.Dispose();work=null;pending=null;prior=null;
                    return IntercityRailNetwork.Empty;
                }
                foreach(var war in w.LiveWars)
                {
                    if(!war.Alive)continue;
                    Mix(war.Id);
                    foreach(var a in war.Attackers)Mix(a.Id+1);
                    foreach(var b in war.Defenders)Mix(-1-b.Id);
                }
                // A road can be downgraded or washed out without a topology
                // rebuild. Do not reinstate it as an unsurveyed shortcut.
                foreach(var pair in RoadBuildingSystem.All)
                {
                    var link=pair.Value;
                    Mix(pair.Key.Item1);Mix(pair.Key.Item2);
                    Mix(link.condition>0?link.grade:-1);
                }
                var permissions=RoadTreatySystem.Save()?.treaties;
                if(permissions!=null)
                    foreach(var pair in permissions)Mix(pair.Key.GetHashCode());
                if(map!=w.Map || id!=stamp)
                {
                    work?.Dispose();work=null;pending=null;
                    map=w.Map; stamp=id; riders=demand; prior=null;
                    // Computing the policy and checking every road can already
                    // consume the first slice. Never expose a stale board while
                    // waiting. An unchanged poll must advance even at budget 0.
                    if(deadline!=long.MaxValue && Stopwatch.GetTimestamp()>=deadline)return null;
                }
                if(prior==null && work==null)
                {
                    riders=demand;
                    pending=Begin(w);
                    work=pending.Build().GetEnumerator();
                    // Verifying station ground is separate from route search.
                    if(deadline!=long.MaxValue && Stopwatch.GetTimestamp()>=deadline)return null;
                }
                if(work!=null)
                {
                    while(work.MoveNext())
                        if(deadline!=long.MaxValue && Stopwatch.GetTimestamp()>=deadline)return null;
                    work.Dispose();work=null;
                    prior=pending.Result;pending=null;
                }
                // Population growth affects passenger numbers and frequency,
                // never the immutable terrain path. Avoid re-running A*.
                if(demand!=riders)
                {
                    prior=prior.Retime(w);
                    riders=demand;
                }
                return prior;
            }

            IntercityRailSurvey Begin(EmpireWorld w)
            {
                var wars=new HashSet<long>();
                foreach(var war in w.LiveWars)
                {
                    if(!war.Alive)continue;
                    foreach(var a in war.Attackers)
                    foreach(var b in war.Defenders)wars.Add(Pair(a.Id,b.Id));
                }
                var survey=new IntercityRailSurvey(w,wars);
                foreach(var candidate in candidates)
                    survey.Add(candidate.town,candidate.era,candidate.open);
                return survey;
            }
        }
    }

    // Unity 6000's .NET Standard surface does not have PriorityQueue.
    // Ties go to the smaller id so replay and save-load agree exactly.
    internal sealed class RailHeap
    {
        readonly List<(int id,double key)> items=new();
        static bool First((int id,double key) a,(int id,double key) b)=>
            a.key<b.key || a.key==b.key && a.id<b.id;

        internal void Clear()=>items.Clear();

        internal void Add(int id,double key)
        {
            int i=items.Count;
            var entry=(id,key);
            items.Add(entry);
            while(i>0)
            {
                int parent=(i-1)/2;
                if(!First(entry,items[parent]))break;
                items[i]=items[parent];
                i=parent;
            }
            items[i]=entry;
        }

        internal bool Take(out int id,out double key)
        {
            int n=items.Count-1;
            if(n<0){id=-1; key=0; return false;}
            (id,key)=items[0];
            var tail=items[n];
            items.RemoveAt(n);
            if(n==0)return true;
            int i=0;
            while(2*i+1<n)
            {
                int child=2*i+1;
                if(child+1<n && First(items[child+1],items[child]))child++;
                if(!First(items[child],tail))break;
                items[i]=items[child]; i=child;
            }
            items[i]=tail;
            return true;
        }
    }
}
