using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // Opening capitals are dispersed over fertile land. On generated worlds each
    // family's other towns grow out of the places it can actually reach on foot.
    public static class EmpireBootstrap
    {
        const uint Stream=0x5345454Du;
        public static float MinimumCapitalSpacing(WorldData map) => map.Preset == TerrainPreset.Earth ? 4f :
            map.NaturalProvinces == null ? 5f : Math.Clamp(map.Width / 56f, 8.5f, 13f);

        internal static bool CanSupportSettlement(EmpireWorld w,int t) =>
            w.Settleable(t) && w.Map.Elevation[t] <= 2800 && w.Map.Fertility[t] >= .12f;

        public static float SiteScore(EmpireWorld w,int t)
        {
            var m=w.Map;
            if(!CanSupportSettlement(w,t))return -1;
            float score=(float)Math.Pow(m.Fertility[t],1.2);
            bool river=false;
            for(int d=0;d<4;d++){int n=m.Neighbor(t,d);if(n>=0&&(m.Water[n]==WaterKind.River||m.Water[n]==WaterKind.Lake))river=true;}
            if(river)score+=.30f;
            if(m.CoastDistance[t]<=1)score+=.15f;
            return score;
        }

        public static void Seed(EmpireWorld w,int cityCount,int realmCount)
        {
            if(w.Cities.Count>0)throw new InvalidOperationException("World already seeded");
            if(cityCount<=0)return;
            var m=w.Map;var candidates=new List<int>();var score=new float[m.Count];int land=0;
            for(int t=0;t<m.Count;t++){score[t]=SiteScore(w,t);if(score[t]>0){candidates.Add(t);}if(w.Settleable(t))land++;}
            if(candidates.Count==0)return;
            candidates.Sort((a,b)=>score[a]!=score[b]?score[b].CompareTo(score[a]):a.CompareTo(b));
            bool localFounding = m.Preset != TerrainPreset.Earth;
            // Dispersed candidate seats for capitals, or for the original Earth opening.
            var sites=new List<int>();float spacing=(float)Math.Sqrt(land/(cityCount*1.5));
            var taken=new bool[m.Count];
            var seatProvinces = new HashSet<int>();
            var seats = new HashSet<int>();
            // The last pass still needs two founding stockades, a street and
            // room to shift both seats to dry ground within their own cells.
            float minimum = MinimumCapitalSpacing(m);
            bool districtStart = localFounding && m.NaturalProvinces != null;
            var buffer = new HashSet<int>();
            bool reserveValleys=districtStart && cityCount>realmCount;
            while (sites.Count < cityCount)
            {
                float separation = Math.Max(minimum, spacing);
                foreach(int t in candidates)
                {
                    if(sites.Count>=cityCount)break;if(taken[t])continue;
                    int province = m.NaturalProvinces?.ProvinceAt(t) ?? 0;
                    if (province > 0 && (seatProvinces.Contains(province) || buffer.Contains(province))) continue;
                    bool near=false;foreach(int s in sites)if(w.Distance(s,t)<separation){near=true;break;}
                    if(near)continue;
                    taken[t]=true;
                    if(localFounding ? !PioneerLand.ValidDestination(w,t,-1) :
                        !WorldOps.CanFoundAt(w,t) || !SettlementGround.RoadTile(m,t)) continue;
                    // Capitals are sampled before any claims appear in TileCity.
                    // Test the sub-tile positions of already reserved seats too.
                    if(!SettlementGround.TryFooting(m,t,false,out var foot) ||
                        !SettlementSpacing.Town(w,t,foot,seats,null,out bool tight,out double gap))continue;
                    int seat = t;
                    if (tight && province > 0)
                    {
                        int inland = PioneerLand.InlandSeat(w,t,seats,null,seatProvinces,null,gap,out _);
                        // Keep the original capital dispersion even if a nearby
                        // plot looks better against just the closest river bank.
                        if (inland != t)
                        {
                            bool open = true;
                            foreach (int other in sites)
                                if (w.Distance(other,inland) < separation) { open = false; break; }
                            if (open) seat = inland;
                        }
                    }
                    if (reserveValleys && province>0 && !HasValleyExit(w,seat,province))continue;
                    seats.Add(seat);
                    sites.Add(seat);
                    if (province > 0) seatProvinces.Add(province);
                    if (districtStart && province > 0)
                        foreach (int member in m.NaturalProvinces.TilesOf(province))
                        for (int d=0;d<4;d++)
                        {
                            int n=m.Neighbor(member,d);
                            if(n>=0)buffer.Add(m.NaturalProvinces.ProvinceAt(n));
                        }
                }
                if (sites.Count == 0 || separation == minimum)
                {
                    // On a tiny archipelago the whole habitable world may
                    // consist of single-province islands. Keep the settlement
                    // viable without ever waiving the spacing or buffer.
                    if (reserveValleys && sites.Count < Math.Min(cityCount,realmCount))
                    {
                        reserveValleys=false;
                        Array.Clear(taken,0,taken.Length);
                        spacing=minimum;
                        continue;
                    }
                    break;
                }
                spacing*=.85f;
            }
            if(sites.Count==0)return;
            var landmass=Landmasses(w);
            // Capitals: farthest-point sampling weighted by site quality.
            var capitals=new List<int>();
            capitals.Add(0);
            var nearest=new float[sites.Count];for(int i=0;i<sites.Count;i++)nearest[i]=w.Distance(sites[0],sites[i]);
            while(capitals.Count<Math.Min(realmCount,sites.Count))
            {
                int best=-1;float bestValue=-1;
                for(int i=0;i<sites.Count;i++){float v=nearest[i]*(.6f+score[sites[i]]);if(v>bestValue){bestValue=v;best=i;}}
                if(best<0||nearest[best]<=0)break;capitals.Add(best);
                for(int i=0;i<sites.Count;i++)nearest[i]=Math.Min(nearest[i],w.Distance(sites[best],sites[i]));
            }
            // Every landmass with sites but no capital gets one of its own.
            var massHasCapital=new HashSet<int>();foreach(int c in capitals)massHasCapital.Add(landmass[sites[c]]);
            for(int i=0;i<sites.Count;i++)if(massHasCapital.Add(landmass[sites[i]]))capitals.Add(i);
            var realmOfSite=new Realm[sites.Count];
            foreach(int c in capitals)realmOfSite[c]=FoundHouse(w,sites[c]);
            if (localFounding && !districtStart) FoundNearbyCities(w, cityCount, candidates);
            else if (!localFounding)
            {
                for(int i=0;i<sites.Count;i++)
                {
                    if(realmOfSite[i]!=null)continue;
                    int best=-1;float bestDistance=float.MaxValue;
                    foreach(int c in capitals)
                    {
                        if(landmass[sites[c]]!=landmass[sites[i]])continue;
                        float d=w.Distance(sites[c],sites[i]);if(d<bestDistance){bestDistance=d;best=c;}
                    }
                    Realm realm=realmOfSite[best];
                    WorldOps.FoundCity(w,sites[i],realm,Names.Place(w,sites[i]));
                }
            }
            // Initial hinterland (2026-12-01: two four-way rings made every city a diamond that ignored the land):
            // all cities spread at once by terrain cost and each tile goes to the city that reaches it cheapest,
            // so neighbours meet along ridges and rivers. Reach follows the site spacing, so near cities share the
            // land between them and lone ones keep a hinterland of their own.
            // On a partitioned map every founding already secured its own hinterland.
            if (m.NaturalProvinces == null)
                ClaimHinterland(w,Math.Max(2.2f,.55f*(float)Math.Sqrt(land/(cityCount*1.5))));
            foreach(var c in w.Cities)
            {
                // Same scale as the old two-ring hinterland (at most 13 tiles), whatever the land a city got.
                double fertility=0;foreach(int t in c.Tiles)fertility+=m.Fertility[t];
                fertility*=Math.Min(13,c.Tiles.Count)/(double)Math.Max(1,c.Tiles.Count);
                c.Population=Math.Round(600+fertility*900*(.7+.6*w.Chance(Stream,c.Id,7)));
            }
        }

        // A lone rock may have enough dry land for the stockade but no
        // reachable hinterland. Prefer seats on a valley with a second
        // habitable holding. A single-province world must still be playable.
        static bool HasValleyExit(EmpireWorld w,int seat,int province)
        {
            var map=w.Map;
            var provinces=map.NaturalProvinces;
            if(provinces.NextId<=2)return true;
            var clearance=new SettlementSpacing.OpeningSurvey(w,new HashSet<int>{seat});
            var seen=new HashSet<int>{seat};
            var work=new Queue<(int Tile,int Depth)>();
            work.Enqueue((seat,0));
            while(work.Count>0)
            {
                var (tile,depth)=work.Dequeue();
                int from=provinces.ProvinceAt(tile);
                if(depth>=PioneerLand.MaxTravelSteps)continue;
                for(int d=0;d<4;d++)
                {
                    int n=map.Neighbor(tile,d);
                    if(n<0 || seen.Contains(n) || !map.Habitable(n))continue;
                    int pid=provinces.ProvinceAt(n);
                    if(pid<=0 || from!=province && pid!=from ||
                        !SettlementGround.RoadTile(map,n) || !SettlementGround.RoadEdge(map,tile,n))continue;
                    seen.Add(n);
                    if(pid!=province && w.Distance(seat,n)>=1.8f && CanSupportSettlement(w,n) &&
                        clearance.Farm(n,out _,out _) && WorldOps.ProvinceObstacle(w,n,null)==null)return true;
                    work.Enqueue((n,depth+1));
                }
            }
            return false;
        }

        static void FoundNearbyCities(EmpireWorld world, int cityCount, List<int> candidates)
        {
            const float MaxReserve = 10f;
            var frontier = new Queue<City>(world.Cities);
            int nextCandidate = 0;
            while (world.Cities.Count < cityCount)
            {
                if (frontier.Count == 0)
                {
                    // All existing towns are boxed in. A separate habitable valley or island
                    // can found an independent house, just as an unrepresented landmass can.
                    while (nextCandidate < candidates.Count && !PioneerLand.ValidDestination(world, candidates[nextCandidate], -1))
                        nextCandidate++;
                    if (nextCandidate == candidates.Count) break;
                    // Do not seed an isolated valley at the first patch of
                    // admissible ground just across a river. Among comparable
                    // soils prefer a real hinterland on both sides of the seat.
                    int best = nextCandidate;
                    float baseScore = SiteScore(world, candidates[best]), bestRoom = 0;
                    for (int j = best; j < candidates.Count && j < nextCandidate + 32; j++)
                    {
                        int tile = candidates[j];
                        if (SiteScore(world, tile) < baseScore - .02f) break;
                        float room = MaxReserve;
                        foreach (var established in world.Cities)
                            room = Math.Min(room, world.Distance(established.Tile, tile));
                        if (room <= bestRoom + .5f || j != nextCandidate && !PioneerLand.ValidDestination(world, tile, -1)) continue;
                        best = j;
                        bestRoom = room;
                        if (room >= MaxReserve) break;
                    }
                    frontier.Enqueue(FoundHouse(world, candidates[best]).Capital);
                    continue;
                }

                City source = frontier.Dequeue();
                if (!PioneerLand.TryPlan(world, source, out var route)) continue;
                int seat = route[route.Length - 1];
                City town = WorldOps.FoundCity(world, seat, source.Realm, Names.Place(world, seat));
                // Trace the entire known walking route. A winding provincial boundary can
                // enter the same holding twice with another neutral province between.
                var builder = town;
                for (int i = route.Length - 2; i > 0; i--)
                {
                    var holder = world.CityAt(route[i]);
                    if (holder != null) builder = holder;
                    else WorldOps.ClaimTile(world, builder, route[i]);
                }
                frontier.Enqueue(source);
                frontier.Enqueue(town);
            }
        }

        // Multi-source shortest paths from every seat and its secured approach over claimable land, cut at
        // `reach`. A tile waits for its city to hold a side neighbour, as a claim needs.
        static void ClaimHinterland(EmpireWorld w,float reach)
        {
            var m=w.Map;int count=m.Count,width=m.Width;
            var cost=new float[count];var by=new int[count];
            for(int i=0;i<count;i++){cost[i]=float.MaxValue;by[i]=-1;}
            var heap=new MinHeap<int>();
            foreach(var c in w.Cities)foreach(int t in c.Tiles){cost[t]=0;by[t]=c.Id;heap.Push(0,t);}
            var order=new List<int>();
            while(heap.Count>0)
            {
                var (k,t)=heap.Pop();
                if(k>cost[t])continue;
                if(w.TileCity[t]<0)order.Add(t);
                int x=t%width,y=t/width;
                for(int dy=-1;dy<=1;dy++)
                for(int dx=-1;dx<=1;dx++)
                {
                    if(dx==0&&dy==0)continue;
                    int n=m.Index(x+dx,y+dy);
                    if(n<0||!w.Claimable(n)||w.TileCity[n]>=0)continue;
                    bool diagonal=dx!=0&&dy!=0;
                    // No slipping between two water tiles across a corner.
                    if(diagonal&&!w.Claimable(m.Index(x+dx,y))&&!w.Claimable(m.Index(x,y+dy)))continue;
                    float next=k+StepCost(w,t,n,diagonal);
                    if(next>reach||next>=cost[n])continue;
                    cost[n]=next;by[n]=by[t];heap.Push(next,n);
                }
            }
            for(int pass=0;pass<4;pass++)
            {
                bool waiting=false;
                foreach(int t in order)
                {
                    if(w.TileCity[t]>=0)continue;
                    var city=w.Cities[by[t]];
                    bool side=false;
                    for(int d=0;d<4&&!side;d++){int s=m.Neighbor(t,d);side=s>=0&&w.TileCity[s]==city.Id;}
                    if(side)WorldOps.ClaimTile(w,city,t);else waiting=true;
                }
                if(!waiting)break;
            }
        }

        // Plains cost a step; climbing, high ground and barren land cost more; a river is a natural border and
        // costs a day's march to cross. A little per-tile roughness keeps borders from running straight.
        static float StepCost(EmpireWorld w,int from,int to,bool diagonal)
        {
            var m=w.Map;
            float climb=Math.Abs(m.Elevation[to]-m.Elevation[from])/180f;
            float high=Math.Max(0,m.Elevation[to]-1200)/700f;
            float river=m.Water[to]==WaterKind.River?1.6f:0;
            float barren=w.Settleable(to)?0:1.2f;
            float rough=(float)w.Chance(Stream,to,31)*.35f;
            return (diagonal?1.41f:1f)*(1+climb+high)+river+barren+rough;
        }

        // A realm founded at a site with a ruling family: ruler, spouse and children. Named from a people's word lists
        // when it is given (a realm founded once the world runs, see GodOps); the opening names them after (CultureNames).
        internal static Realm FoundHouse(EmpireWorld w,int tile,string people=null,string capitalName=null)
        {
            if (!WorldOps.CanFoundAt(w,tile)) throw new InvalidOperationException("Founding needs a free settleable province");
            Clan clan=WorldOps.NewClan(w,Names.Surname(w,people!=null?w.Clans.Count:tile,people));
            int age=24+w.Pick(Stream,tile,24,1);
            Person ruler=WorldOps.Birth(w,Names.Given(w,Sex.Male,people!=null?w.People.Count:tile*7+1,people),Sex.Male,clan,null,null,null,age);
            clan.Founder=ruler;
            string capital=capitalName??Names.Place(w,tile,people);
            Realm realm=WorldOps.FoundRealmAt(w,Names.RealmOf(capital),Names.Color(w,tile),tile,capital,ruler);
            City city=realm.Capital;ruler.City=city;
            Clan wifeClan=WorldOps.NewClan(w,Names.Surname(w,people!=null?w.Clans.Count:tile*7+2,people));
            Person wife=WorldOps.Birth(w,Names.Given(w,Sex.Female,people!=null?w.People.Count:tile*7+3,people),Sex.Female,wifeClan,city,null,null,Math.Max(16,age-2-w.Pick(Stream,tile,6,2)));
            WorldOps.Marry(w,ruler,wife);
            int children=w.Pick(Stream,tile,4,3);
            for(int k=0;k<children;k++)
            {
                int childAge=Math.Max(0,age-20-k*3);
                if(childAge>w.AgeOf(wife)-15)continue;
                var sex=w.Chance(Stream,tile,10+k)<.5?Sex.Male:Sex.Female;
                WorldOps.Birth(w,Names.Given(w,sex,people!=null?w.People.Count:tile*7+20+k,people),sex,clan,city,ruler,wife,childAge);
            }
            return realm;
        }

        internal static int[] Landmasses(EmpireWorld w)
        {
            var m=w.Map;var id=new int[m.Count];for(int i=0;i<id.Length;i++)id[i]=-1;
            var queue=new Queue<int>();int next=0;
            for(int i=0;i<m.Count;i++)
            {
                if(id[i]>=0||!w.Claimable(i))continue;id[i]=next;queue.Enqueue(i);
                while(queue.Count>0){int c=queue.Dequeue();for(int d=0;d<4;d++){int n=m.SphereNeighbor(c,d);if(n>=0&&id[n]<0&&w.Claimable(n)){id[n]=next;queue.Enqueue(n);}}}
                next++;
            }
            return id;
        }
    }
}
