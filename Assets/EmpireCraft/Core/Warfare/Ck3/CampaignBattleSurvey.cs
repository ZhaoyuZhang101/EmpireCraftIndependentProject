using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public sealed partial class CampaignBattleBook
    {
        // Reuse the tile buckets. Only nearby opponents are compared, even in a global war.
        readonly Dictionary<int,int> land=new Dictionary<int,int>();
        readonly Dictionary<int,int> sea=new Dictionary<int,int>();
        readonly List<Force> ground=new List<Force>();
        readonly List<Force> fleets=new List<Force>();

        readonly struct Force
        {
            internal readonly Realm Realm;
            internal readonly CorpsData Corps;
            internal readonly FleetData Fleet;
            internal readonly int Tile, Previous;
            internal long Id => Corps?.id ?? Fleet.id;
            internal bool Free => Corps!=null ? !Corps.InContact : Fleet.localBattle==null;
            internal Force(Realm realm, CorpsData corps, FleetData fleet, int tile, int previous)
            {
                Realm=realm; Corps=corps; Fleet=fleet; Tile=tile; Previous=previous;
            }

            internal (string name,int skill) Commander()
            {
                if (Corps==null) return ($"{Realm.Name}水师提督",Realm.Ruler?.Warfare ?? 12);
                var command=CorpsSystem.GeneralView(Corps);
                if (command.Alive) return (command.Name,(int)Math.Round((double)command.Stat("warfare")));
                var ruler=Realm.Ruler;
                return ruler!=null ? (ruler.FullName(),ruler.Warfare) : ($"{Realm.Name}第{Math.Max(1,Corps.serial)}军统帅",10);
            }
        }

        public static bool Besieging(EmpireWorld world, Realm realm, CorpsData c, out City city)
        {
            city=null;
            if (c==null || c.InContact || c.task!="attack" || c.embarked || c.strength<1) return false;
            int t=c.target_zone_id>=0 ? c.target_zone_id : c.zone_id;
            if ((uint)t>=(uint)world.Map.Count || (uint)c.zone_id>=(uint)world.Map.Count) return false;
            city=world.CityByKey(world.TileCity[t]);
            if (city?.Realm==null || city.Tile!=t || city.Realm==realm || !realm.IsAtWarWith(city.Realm)) return false;
            return Nearby(world.Map,c.zone_id,t,1);
        }

        static bool Nearby(WorldData map,int a,int b,int radius)
        {
            int dx=Math.Abs(a%map.Width-b%map.Width);
            return Math.Min(dx,map.Width-dx)<=radius && Math.Abs(a/map.Width-b/map.Width)<=radius;
        }

        // Can also be called after a scenario has injected armies at a paused date.
        public void Survey(EmpireWorld world)
        {
            if (world?.FieldBattles!=this || !ReferenceEquals(EmpireWorld.Current,world)) return;
            if (lastDay<0)
            {
                clock=lastDay=Math.Max(0,world.Month*30);
            }
            lastSurvey=lastDay;
            land.Clear(); sea.Clear(); ground.Clear(); fleets.Clear();
            if (world.LiveWars.Count==0) return;
            var map=world.Map;
            foreach (var (realm,c) in CorpsSystem.All())
            {
                if (c==null || c.strength<1 || c.embarked || c.InContact || c.task=="retreat" ||
                    (uint)c.zone_id>=(uint)map.Count || Besieging(world,realm,c,out _)) continue;
                int t=c.zone_id;
                int prev=land.TryGetValue(t,out int i) ? i : -1;
                land[t]=ground.Count;
                ground.Add(new Force(realm,c,null,t,prev));
            }
            foreach (var (realm,f,t) in EeCityMilitarySystem.AllActiveFleets(world))
            {
                if (f.localBattle!=null || f.task=="retreat" || (uint)t>=(uint)map.Count) continue;
                int prev=sea.TryGetValue(t,out int i) ? i : -1;
                sea[t]=fleets.Count;
                fleets.Add(new Force(realm,null,f,t,prev));
            }
            foreach (var unit in ground) if (unit.Free) Match(world,unit,ground,land,EeBattleTheater.Land);
            foreach (var ship in fleets) if (ship.Free) Match(world,ship,fleets,sea,EeBattleTheater.Naval);
            foreach (var ship in fleets) if (ship.Free) Match(world,ship,ground,land,EeBattleTheater.Littoral);
        }

        void Match(EmpireWorld world,Force unit,List<Force> candidates,Dictionary<int,int> index,EeBattleTheater theater)
        {
            if (index.Count==0) return;
            var map=world.Map;
            bool field=theater==EeBattleTheater.Land;
            int r=field ? 1 : 2, nearest=100;
            int x=unit.Tile%map.Width,y=unit.Tile/map.Width;
            Force enemy=default;
            for (int dy=-r;dy<=r;dy++)
            for (int dx=-r;dx<=r;dx++)
            {
                int d=dx*dx+dy*dy;
                if (d>nearest || d>5 || !index.TryGetValue(map.Index(x+dx,y+dy),out int i)) continue;
                for (;i>=0;i=candidates[i].Previous)
                {
                    var other=candidates[i];
                    if (!other.Free || other.Realm==unit.Realm || (d==nearest && other.Id>=enemy.Id) ||
                        !unit.Realm.IsAtWarWith(other.Realm)) continue;
                    if (field)
                    {
                        if (d>0 && unit.Corps.task!="attack" && other.Corps.task!="attack") continue;
                        if (d==2 && !map.Walkable(map.Index(x+dx,y)) && !map.Walkable(map.Index(x,y+dy))) continue;
                    }
                    else if (theater==EeBattleTheater.Naval ? !EeCityMilitarySystem.SharesApproach(map,unit.Tile,other.Tile)
                        : !EeCityMilitarySystem.CanEngageShore(map,unit.Tile,other.Tile)) continue;
                    nearest=d;
                    enemy=other;
                }
            }
            if (nearest==100) return;
            if (field && unit.Corps.task!="attack" && enemy.Corps.task=="attack") (unit,enemy)=(enemy,unit);
            int tile=theater==EeBattleTheater.Naval ? unit.Tile : enemy.Tile;
            bool crossing=false;
            var terrain=field ? Terrain(map,tile,unit.Tile,out crossing)
                : theater==EeBattleTheater.Naval ? Ck3TerrainType.OpenSea : Ck3TerrainType.CoastLittoral;
            var a=unit.Commander();
            var b=enemy.Commander();
            var sim=Ck3BattleSimulation.CreateEeTheaterBattle(world,Key(unit.Id,enemy.Id,theater),tile,terrain,crossing,theater,
                unit.Realm,unit.Realm.Color&0xffffffu,unit.Corps,unit.Fleet,a.name,a.skill,
                enemy.Realm,enemy.Realm.Color&0xffffffu,enemy.Corps,enemy.Fleet,b.name,b.skill);
            sim.RefreshConditions(world,unit.Corps,enemy.Corps,Math.Max(0,lastDay));
            if (!sim.TryClaimFleets(unit.Fleet,enemy.Fleet)) return;
            active.Add(new CampaignEncounter(sim,unit.Realm,unit.Corps,unit.Fleet,unit.Tile,
                enemy.Realm,enemy.Corps,enemy.Fleet,enemy.Tile));
            Revision++;
        }

        static long Key(long a,long b,EeBattleTheater theater)
        {
            if (theater!=EeBattleTheater.Littoral && a>b) (a,b)=(b,a);
            long pair=unchecked(a*1315423911L ^ b*2654435761L) & 0x0fffffffffffffffL;
            return pair | ((long)theater << 60);
        }

        static Ck3TerrainType Terrain(WorldData map,int t,int from,out bool crossing)
        {
            crossing=map.Water[t]==WaterKind.River || map.Water[from]==WaterKind.River;
            if (map.Elevation[t]>=1800) return Ck3TerrainType.Mountains;
            if (map.Elevation[t]>=900) return Ck3TerrainType.Hills;
            return map.Biomes[t] switch
            {
                Biome.Woodland or Biome.Taiga => Ck3TerrainType.Forest,
                Biome.Rainforest => Ck3TerrainType.Jungle,
                Biome.Desert => Ck3TerrainType.Desert,
                Biome.Wetland => Ck3TerrainType.Wetlands,
                Biome.Alpine or Biome.Snow => Ck3TerrainType.Mountains,
                _ => Ck3TerrainType.Plains
            };
        }
    }
}
