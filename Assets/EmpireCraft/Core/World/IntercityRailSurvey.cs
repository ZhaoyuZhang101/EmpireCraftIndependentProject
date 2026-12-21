using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // The passenger map never draws a direct line between two seats. A line
    // must have a valid sequence of neighbouring land/bridge tiles. Salt water,
    // surveyed straits and unbridged river banks use the same mask as roads.
    internal sealed class IntercityRailSurvey
    {
        const double Radius=6371.0088;
        const double MaxGrade=.105;
        readonly EmpireWorld world;
        readonly WorldData map;
        readonly HashSet<long> hostile;
        readonly List<IntercityRailStation> stations=new();
        readonly Dictionary<int,int> seats=new();
        readonly List<IntercityRailLink> links=new();
        readonly Dictionary<int,bool> dry=new();
        readonly Dictionary<long,double> slopes=new();
        readonly RailHeap frontier=new();
        readonly Dictionary<int,(double cost,int prev)> labels=new();
        readonly HashSet<int> settled=new();
        readonly List<int> reverse=new();
        readonly double pitch;
        readonly double[] cos,rowKm;

        internal IntercityRailSurvey(EmpireWorld w,HashSet<long> enemies)
        {
            world=w;map=w.Map; hostile=enemies;
            pitch=2*Math.PI*Radius/map.Width;
            cos=new double[map.Height];rowKm=new double[map.Height];
            double half=Math.Sin(Math.PI/map.Width);
            for(int row=0;row<map.Height;row++)
            {
                cos[row]=Math.Cos(((row+.5)/map.Height-.5)*Math.PI);
                rowKm[row]=2*Radius*Math.Asin(cos[row]*half);
            }
        }

        internal void Add(City city,int era,bool open)
        {
            if(!Dry(city.Tile) || !seats.TryAdd(city.Tile,city.Id))return;
            stations.Add(new IntercityRailStation(city,era,open,stations.Count));
        }

        double Direct(int a,int b)
        {
            int width=map.Width,ya=a/width,yb=b/width;
            double y=Math.Sin((ya-yb)*Math.PI/width);
            double x=Math.Sin((a%width-b%width)*Math.PI/width);
            return 2*Radius*Math.Asin(Math.Sqrt(Math.Min(1,y*y+cos[ya]*cos[yb]*x*x)));
        }

        double Step(int a,int b)=>a/map.Width==b/map.Width &&
            Math.Abs(a%map.Width-b%map.Width)!=map.Width/2 ? rowKm[a/map.Width]:pitch;

        bool Dry(int tile)
        {
            if(!dry.TryGetValue(tile,out bool result))dry[tile]=result=SettlementGround.RoadTile(map,tile);
            return result;
        }

        // Int64 hashes XOR the halves. Adjacent tiles share very few XOR
        // values, especially on power-of-two maps. Permute the lesser tile
        // with an odd multiplier, keeping each undirected edge distinct.
        static long SlopeKey(int a,int b) =>
            unchecked((long)((uint)Math.Min(a,b)*0x9E3779B1u)<<32) | (uint)Math.Max(a,b);

        double Slope(int a,int b)
        {
            long key=SlopeKey(a,b);
            if(!slopes.TryGetValue(key,out double cost))
                slopes[key]=cost=SettlementGround.RoadGrade(map,a,b)<=MaxGrade && SettlementGround.RoadEdge(map,a,b)
                    ?SettlementGround.RoadTerrainCost(map,a,b):0;
            return cost;
        }

        bool Paved(int tile)=>map.Buildings[tile] is Structure.Road or Structure.Bridge ||
            RoadNetwork.RoadTileGrades.ContainsKey(tile);

        // Passenger lines stop at intervening stations. A third country cannot
        // be silently crossed by a through service: use its own permitted link.
        bool Admits(int tile,IntercityRailStation a,IntercityRailStation b)
        {
            if(tile==a.Tile || tile==b.Tile)return true;
            if(seats.ContainsKey(tile))return false;
            var realm=world.RealmAt(tile);
            if(realm!=null && realm.Id!=a.RealmId && realm.Id!=b.RealmId)return false;
            if(dry.TryGetValue(tile,out bool surveyed))return surveyed;
            return map.Water[tile]==WaterKind.Land ||
                map.Water[tile]==WaterKind.River && map.Buildings[tile]==Structure.Bridge;
        }

        bool Valid(int[] path,IntercityRailStation a,IntercityRailStation b)
        {
            if(path.Length<2 || path[0]!=a.Tile || path[path.Length-1]!=b.Tile)return false;
            bool ok=true;
            for(int i=1;i<path.Length;i++)
            {
                int x=path[i-1],y=path[i];
                bool adjacent=false;
                for(int direction=0;direction<4;direction++)
                    if(map.SphereNeighbor(x,direction)==y){adjacent=true;break;}
                if(!adjacent || !Admits(y,a,b) || !Dry(y) || Slope(x,y)<=0)ok=false;
            }
            return ok;
        }

        int[] path;
        IEnumerable<bool> Route(IntercityRailStation a,IntercityRailStation b,double straight,RoadNetwork.RoadPlan road)
        {
            path=null;
            // Where an official road already follows the surface, take the
            // established corridor. Incomplete/dashed paint is only a cost cue.
            if(road!=null && road.zones.Count>1)
            {
                var known=road.zones.ToArray();
                if(known[0]==b.Tile)Array.Reverse(known);
                if(Valid(known,a,b)){path=known;yield break;}
            }
            // The detailed coastline and braided-river tests dominate cost.
            // Validate every edge of a proposed route before publishing, then
            // exclude every failed face and seek a detour if necessary.
            for(int attempt=0;attempt<6;attempt++)
            {
                foreach(bool step in Seek(a,b,straight))yield return step;
                if(path==null || Valid(path,a,b))yield break;
                path=null;
            }
        }

        IEnumerable<bool> Seek(IntercityRailStation a,IntercityRailStation b,double straight)
        {
            labels.Clear();frontier.Clear();settled.Clear();
            int start=a.Tile,goal=b.Tile;
            double units=Math.Max(1,straight/pitch);
            int limit=(int)Math.Clamp(48+units*units*2.0,96,6144);
            double ceiling=straight*4.6+pitch*2;
            labels.Add(start,(0,-1));frontier.Add(start,0);
            while(settled.Count<limit && frontier.Take(out int x,out _))
            {
                if(!settled.Add(x))continue;
                if((settled.Count&7)==0)yield return true;
                if(x==goal)
                {
                    reverse.Clear();
                    for(int at=goal;at>=0;at=labels[at].prev)reverse.Add(at);
                    reverse.Reverse();
                    path=reverse.ToArray();
                    yield break;
                }
                double here=labels[x].cost;
                for(int side=0;side<4;side++)
                {
                    int y=map.SphereNeighbor(x,side);
                    if(y<0 || settled.Contains(y) || !Admits(y,a,b))continue;
                    if(!slopes.TryGetValue(SlopeKey(x,y),out double terrain))
                    {
                        if(Math.Abs(map.Elevation[x]-map.Elevation[y])>MaxGrade*Step(x,y)*1000)continue;
                        terrain=SettlementGround.RoadTerrainCost(map,x,y);
                    }
                    if(terrain<=0)continue;
                    double expense=Step(x,y)*terrain*(Paved(x)&&Paved(y)?.69:1);
                    double cost=here+expense;
                    if(cost>ceiling || labels.TryGetValue(y,out var old) && old.cost<=cost)continue;
                    double lower=cost+.69*Direct(y,goal);
                    if(lower>ceiling)continue;
                    labels[y]=(cost,x);
                    frontier.Add(y,lower);
                }
            }
        }

        readonly struct Candidate
        {
            internal readonly IntercityRailStation A,B;
            internal readonly double Straight,Priority;
            internal readonly int Grade;
            internal readonly RoadNetwork.RoadPlan Plan;
            internal Candidate(IntercityRailStation a,IntercityRailStation b,double km,
                RoadNetwork.RoadPlan plan,int grade,bool treaty)
            {
                A=a;B=b;Straight=km;Plan=plan;Grade=grade;
                double favour=grade>0?.50:plan?.zones.Count>0?.76:1;
                Priority=km*favour*(treaty?.8:a.RealmId==b.RealmId?.89:1);
            }
            internal static int Compare(Candidate x,Candidate y)
            {
                int c=x.Priority.CompareTo(y.Priority);
                if(c!=0)return c;
                c=x.A.CityId.CompareTo(y.A.CityId);
                return c!=0?c:x.B.CityId.CompareTo(y.B.CityId);
            }
        }

        internal IntercityRailNetwork Result { get; private set; }

        internal IEnumerable<bool> Build()
        {
            var offers=new List<Candidate>();
            var remote=new List<Candidate>();
            for(int i=0;i<stations.Count;i++)
            for(int j=i+1;j<stations.Count;j++)
            {
                if(((j-i)&63)==1)yield return true;
                var a=stations[i];var b=stations[j];
                bool international=a.RealmId!=b.RealmId;
                if(international && (!a.Open || !b.Open ||
                    hostile.Contains(IntercityRail.Pair(a.RealmId,b.RealmId))))continue;
                var key=((long)a.CityId,(long)b.CityId);
                var built=RoadBuildingSystem.Get(key);
                if(built!=null && (built.condition<=0 || built.grade<=0))continue;
                double km=Direct(a.Tile,b.Tile);
                bool electric=Math.Min(a.Era,b.Era)>=5;
                double reach=Math.Max(12*pitch,electric?2450:1610);
                // Sparse provincial starts can leave an entire mainland without
                // a service. Try a longer journey only for an unserved seat,
                // after all ordinary corridors, within two normal legs. The
                // same terrain, border, gradient and detour tests still apply.
                bool distant=km>reach && (built==null || km>reach*1.7);
                if(distant && (map.NaturalProvinces==null || km>2*reach))continue;
                bool treaty=international && RoadTreatySystem.Has(world.Realms[a.RealmId],world.Realms[b.RealmId]);
                var plan=built!=null?RoadNetwork.PlanOf(key):null;
                (distant?remote:offers).Add(new Candidate(a,b,km,plan,built?.grade??0,treaty));
            }
            offers.Sort(Candidate.Compare);
            remote.Sort(Candidate.Compare);
            int localCount=offers.Count;
            offers.AddRange(remote);

            // Kruskal-style trunks first. Fill selected short feeder loops so
            // a single junction is not the only way into a large conurbation.
            var group=new int[stations.Count];
            var attempts=new int[stations.Count];
            for(int i=0;i<group.Length;i++)group[i]=i;
            int Root(int id)
            {
                while(group[id]!=id){group[id]=group[group[id]];id=group[id];}
                return id;
            }
            for(int i=0;i<offers.Count;i++)
            {
                var option=offers[i];
                var a=option.A;var b=option.B;
                // Do not turn an isolated coast into an all-pairs continental
                // search. Each unserved station gets at most three requests,
                // including the ordinary approaches that already failed.
                if(i>=localCount && (a.Degree>0 || attempts[a.Index]>=3) &&
                    (b.Degree>0 || attempts[b.Index]>=3))continue;
                int x=Root(a.Index),y=Root(b.Index);
                bool redundant=x==y;
                int limit=a.Era>=5 && b.Era>=5?3:2;
                if(option.Grade==0 && redundant &&
                    (a.Degree>=limit && b.Degree>=limit || Math.Max(a.Degree,b.Degree)>limit+1))continue;
                if(option.Grade==0 && attempts[a.Index]>=6 && attempts[b.Index]>=6)continue;
                attempts[a.Index]++;attempts[b.Index]++;
                foreach(bool step in Route(a,b,option.Straight,option.Plan))yield return step;
                yield return true;
                if(path==null)continue;
                double[] distance=new double[path.Length];
                double difficulty=0;
                for(int k=1;k<path.Length;k++)
                {
                    int left=path[k-1],right=path[k];
                    double km=Step(left,right);
                    distance[k]=distance[k-1]+km;
                    difficulty+=km*Slope(left,right);
                }
                double length=distance[path.Length-1];
                if(length<=0 || length>option.Straight*2.45+pitch)continue;
                var edge=new IntercityRailLink(a,b,path,distance,option.Grade,difficulty/length);
                group[y]=x;
                links.Add(edge);
                a.services.Add(edge);b.services.Add(edge);
            }
            Result=new IntercityRailNetwork(stations,links,hostile);
        }
    }
}
