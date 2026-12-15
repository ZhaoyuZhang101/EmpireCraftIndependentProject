using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    // One invoice buys a single step on one parcel. Repeated damage cannot move
    // a paid contract to another street, reset its clock or charge it twice.
    public readonly struct TownRepairOrder
    {
        public readonly int Ring, Section, Stage, Timber, Stone, Grain, Seconds;
        public readonly bool District;
        internal TownRepairOrder(int index, int stage)
        {
            District = index >= 60;
            Section = index % 20;
            Ring = (index / 20) % 3 + 1;
            Stage = stage;
            Timber = District ? 6 : Ring == 1 ? 6 : 3;
            Stone = District ? 2 : Ring == 1 ? 1 : 2 * Ring;
            Grain = District ? 2 : Ring;
            Seconds = District ? 44 : 32 + Ring * 12;
        }
    }

    public enum TownRepairState : byte { Waiting, Alarm, NoHands, ShortStock, Working }

    // Only damaged settlements have a register. Each 40-bit entry mirrors the
    // campaign's 20 two-bit sectors. Civilian and wall damage are retired
    // independently. No generated mesh identifiers or view state enter the save.
    [JsonObject(MemberSerialization.OptIn)]
    public sealed class TownReconstruction
    {
        [JsonProperty] ulong inner, middle, outer, homesInner, homesMiddle, homesOuter;
        [JsonProperty] int paid = -1;
        [JsonProperty] public double Work { get; private set; }
        [JsonProperty] public double Labour { get; private set; }
        [JsonProperty] public int SpentWood { get; private set; }
        [JsonProperty] public int SpentStone { get; private set; }
        [JsonProperty] public int SpentGrain { get; private set; }
        [JsonProperty] public double FireSeconds { get; private set; }
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)]
        public bool FireContained { get; private set; }
        [JsonProperty] public int LastRing { get; private set; }
        [JsonProperty] public int LastSection { get; private set; }
        public const int FireDuration=69, SmokeDuration=139;

        // Keep the latest entry in the original save fields. Additional
        // incidents are sparse, in chronological order, one per affected
        // street. A new incident on one street cannot put a different one out.
        [JsonObject(MemberSerialization.OptIn)]
        struct Incident
        {
            [JsonProperty] public int Site;
            [JsonProperty] public double Age;
            [JsonProperty] public bool Contained;
        }
        [JsonProperty(NullValueHandling=NullValueHandling.Ignore)]
        List<Incident> earlier;
        int Latest => LastRing*20+LastSection;
        public int EmergencySite
        {
            get
            {
                if (LastRing>0 && !FireContained && FireSeconds<FireDuration) return Latest;
                for(int i=(earlier?.Count??0)-1;i>=0;--i)
                {
                    var e=earlier[i];
                    if (e.Age>=FireDuration) break;
                    if (!e.Contained) return e.Site;
                }
                return 0;
            }
        }

        public bool IncidentAt(int ring,int section,out double age,out bool contained)
        {
            age=0; contained=false;
            if (ring<1 || ring>3 || (uint)section>=20) return false;
            int key=ring*20+section;
            if (key==Latest)
            {
                age=FireSeconds; contained=FireContained;
                return age<SmokeDuration;
            }
            for(int i=(earlier?.Count??0)-1;i>=0;--i)
            {
                var e=earlier[i];
                if(e.Site!=key)continue;
                age=e.Age; contained=e.Contained;
                return age<SmokeDuration;
            }
            return false;
        }

        void Ignite(int ring,int section)
        {
            int key=ring*20+section;
            if (Latest!=key)
            {
                for (int i=(earlier?.Count??0)-1;i>=0;--i)
                    if (earlier[i].Site==key) { earlier.RemoveAt(i); break; }
                if (LastRing>0 && FireSeconds<SmokeDuration)
                    (earlier??=new List<Incident>(3)).Add(new Incident
                        { Site=Latest, Age=FireSeconds, Contained=FireContained });
            }
            LastSection=section; LastRing=ring; FireSeconds=0; FireContained=false;
        }

        void AgeIncidents(double elapsed)
        {
            if (!(elapsed>0) || double.IsInfinity(elapsed)) return;
            FireSeconds=Math.Min(360,FireSeconds+elapsed);
            if (earlier==null)return;
            for(int i=earlier.Count-1;i>=0;--i)
            {
                var e=earlier[i];
                e.Age+=elapsed;
                if (e.Age>=SmokeDuration) { earlier.RemoveRange(0,i+1); break; }
                earlier[i]=e;
            }
            if(earlier.Count==0) earlier=null;
        }

        void Secure(int key)
        {
            if (key==Latest) { FireContained=true; return; }
            for(int i=(earlier?.Count??0)-1;i>=0;--i)
            {
                var e=earlier[i];
                if (e.Site!=key) continue;
                e.Contained=true;
                earlier[i]=e;
                return;
            }
        }
        public TownRepairState State { get; private set; }
        public int Workers { get; private set; }
        public bool Funded => paid >= 0;
        public bool HasLoss => (inner | middle | outer | homesInner | homesMiddle | homesOuter) != 0;
        public ulong Wall(int ring) => ring switch { 1 => inner, 2 => middle, 3 => outer, _ => 0 };
        public ulong District(int ring) => ring switch { 1 => homesInner, 2 => homesMiddle, 3 => homesOuter, _ => 0 };

        public int DistrictStage(int section) => (uint)section >= 20 ? 0 :
            Math.Max(Stage(homesInner,section),Math.Max(Stage(homesMiddle,section),Stage(homesOuter,section)));

        public int Outstanding
        {
            get
            {
                int units = 0;
                for (int i=0; i<6; ++i)
                    for (ulong q=Entry(i); q!=0; q>>=2)
                        units += (int)(q & 3);
                return units;
            }
        }

        public TownRepairOrder Order
        {
            get
            {
                int index = paid >= 0 ? paid : Next();
                return (uint)index < 120 ? new TownRepairOrder(index,Stage(Entry(index / 20),index % 20)) : default;
            }
        }

        // Read the same per-step prices as Advance. A paid invoice removes
        // materials once, while its unfinished labour still belongs to this
        // street. Computing only when observed keeps intact cities free of
        // forecast state and avoids stale totals after another loss.
        public (int Homes,int Walls,int Timber,int Stone,int Food,double Seconds) RemainingCosts()
        {
            int homes=0,walls=0,timber=0,stone=0,food=0;
            double seconds=0;
            for(int n=0;n<6;n++)
            {
                ulong bits=Entry(n);
                for(int slot=0;bits!=0 && slot<20;slot++,bits>>=2)
                {
                    int index=20*n+slot,stage=(int)(bits&3);
                    for(int step=stage;step>0;step--)
                    {
                        var order=new TownRepairOrder(index,step);
                        if(order.District)homes++; else walls++;
                        if(index==paid && step==stage)
                        {
                            seconds+=Math.Max(0,order.Seconds-Work);
                            continue;
                        }
                        seconds+=order.Seconds;
                        timber+=order.Timber;
                        stone+=order.Stone;
                        food+=order.Grain;
                    }
                }
            }
            return (homes,walls,timber,stone,food,seconds);
        }

        static int Stage(ulong bits,int section) => (int)((bits >> (section*2)) & 3);
        ulong Entry(int n) => n < 3 ? Wall(n+1) : District(n-2);

        void Put(int n, int section, int level)
        {
            int bit = 2*section;
            ulong value = (Entry(n) & ~(3UL << bit)) | ((ulong)level << bit);
            switch (n)
            {
                case 0: inner=value; break;
                case 1: middle=value; break;
                case 2: outer=value; break;
                case 3: homesInner=value; break;
                case 4: homesMiddle=value; break;
                case 5: homesOuter=value; break;
            }
        }

        internal void Record(int ring, int section, int severity, bool recent)
        {
            if (ring<1 || ring>3 || (uint)section>=20 || severity<=0) return;
            Put(ring-1,section,Math.Max(Stage(Wall(ring),section),severity));
            Put(ring+2,section,Math.Max(Stage(District(ring),section),severity));
            if (!recent) return;
            Ignite(ring,section);
        }

        // A deliberately dismantled wall no longer needs masonry. Keep the
        // neighbouring homes and any invoice already issued for those homes.
        internal void Decommission(int mask)
        {
            if ((mask & 1)==0) inner=0;
            if ((mask & 2)==0) middle=0;
            if ((mask & 4)==0) outer=0;
            if (paid>=0 && paid<60 && (mask & (1 << (paid/20)))==0)
            {
                paid=-1;
                Work=0;
                State=TownRepairState.Waiting;
                Workers=0;
            }
        }

        // First stabilise the most damaged sectors. For ties shelter comes
        // first; equal contracts are settled in a fixed, reproducible order.
        int Next()
        {
            int best=-1, worst=0;
            for (int n=5;n>=0;--n)
            {
                ulong bits=Entry(n);
                for (int slot=0;bits!=0 && slot<20;++slot,bits>>=2)
                {
                    int severity=(int)(bits & 3);
                    if (severity<=worst) continue;
                    best=n*20+slot;
                    worst=severity;
                    if (severity==3) return best;
                }
            }
            return best;
        }

        internal double Advance(City city,double daylight,int hands,bool alarm,double elapsed)
        {
            AgeIncidents(elapsed);
            Workers=0;
            if (alarm) { State=TownRepairState.Alarm; return 0; }
            if (hands<=0) { State=TownRepairState.NoHands; return 0; }
            if (!(daylight>0) || double.IsInfinity(daylight)) { State=TownRepairState.Waiting; return 0; }
            double used=0;
            while (daylight-used>1e-9 && HasLoss)
            {
                int index=paid>=0 ? paid : Next();
                if ((uint)index>=120) break;
                var order=new TownRepairOrder(index,Stage(Entry(index/20),index%20));
                if (order.Stage==0) break;
                if (!Funded)
                {
                    if (!EeCityWorks.TrySpend(city,order.Timber,order.Grain,order.Stone,0))
                    {
                        State=TownRepairState.ShortStock;
                        Workers=0;
                        break;
                    }
                    paid=index;
                    SpentWood+=order.Timber;
                    SpentStone+=order.Stone;
                    SpentGrain+=order.Grain;
                }
                // An active crew clears its own site first, including when
                // it returns to a paid order after a renewed interruption.
                Secure(order.Ring*20+order.Section);
                State=TownRepairState.Working;
                Workers=hands;
                double units=Math.Min((daylight-used)*hands,order.Seconds-Work);
                Work+=units;
                Labour+=units;
                used+=units/hands;
                if (Work+1e-9<order.Seconds) break;
                Put(index/20,index%20,order.Stage-1);
                Work=0;
                paid=-1;
                Workers=0;
                State=TownRepairState.Waiting;
            }
            return used;
        }
    }

    public static partial class TownWallDefense
    {
        static CityExtension.TownWallPost RecoveryPost(City city,int siteKey,int tile)
        {
            if (city==null || !ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city,out var data) ||
                data.town_wall_posts==null || !data.town_wall_posts.TryGetValue(tile,out var post) ||
                post==null || post.site_key!=siteKey || !IsSite(EmpireWorld.Current,city,siteKey,tile)) return null;
            return post;
        }

        public static TownReconstruction RecoveryAt(City city,int siteKey,int tile) =>
            RecoveryPost(city,siteKey,tile)?.recovery;

        public static bool NeedsRecovery(City city,int siteKey,int tile)
        {
            var post=RecoveryPost(city,siteKey,tile);
            return post!=null && (post.recovery!=null || post.damage!=0);
        }

        static int RingAtFront(CityExtension.TownWallPost post)
        {
            int standing=EffectiveStandingMask(post);
            int open=standing & ~post.captured_rings_mask;
            if (open==0) return (standing & 1)!=0 ? 1 : (standing & 2)!=0 ? 2 : (standing & 4)!=0 ? 3 : 0;
            return (open & 4)!=0 ? 3 : (open & 2)!=0 ? 2 : 1;
        }

        internal static void RecordLoss(CityExtension.TownWallPost post,int section)
        {
            if ((uint)section>=20 || post.damage==0) return;
            var ledger=post.recovery ??= new TownReconstruction();
            ledger.Record(RingAtFront(post),section,Stage(post.damage,section),true);
        }

        static void AdoptLoss(CityExtension.TownWallPost post)
        {
            if (post.damage==0 || post.recovery!=null || post.tier<=0) return;
            var ledger=post.recovery=new TownReconstruction();
            int era=RingAtFront(post);
            for (int i=0;i<20;++i) ledger.Record(era,i,Stage(post.damage,i),false);
        }

        static void ResumeStandingWall(CityExtension.TownWallPost post)
        {
            if (post.recovery!=null) post.damage=post.recovery.Wall(RingAtFront(post));
        }

        // Returns the time actually occupied by the public works shift, so the
        // same people cannot simultaneously build an extension somewhere else.
        public static double AdvanceRecovery(City city,int siteKey,int tile,double daylight,int hands,bool alarm,
            double elapsed=-1)
        {
            var post=RecoveryPost(city,siteKey,tile);
            if (post==null || double.IsNaN(daylight) || double.IsInfinity(daylight) || daylight<0) return 0;
            AdoptLoss(post);
            var ledger=post.recovery;
            if (ledger==null) return 0;
            int crew=Math.Min(Math.Min(3,hands),city.PopulationCount());
            ulong before=post.damage;
            double used=ledger.Advance(city,daylight,crew,alarm,elapsed<0 ? daylight : elapsed);
            ResumeStandingWall(post);
            if (before!=post.damage) FrontSystem.MarkTerritoryChanged();
            if (!ledger.HasLoss) post.recovery=null;
            return used;
        }
    }
}
