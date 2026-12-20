using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace EmpireCraft.Core
{
    public static partial class CityExtension
    {
        public partial class CityExtraData
        {
            [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)]
            public int elevation_until;
            // Stay in the founding realm when the monthly city-state and
            // tribe rules run. Realm zero is valid. This is not a frontier
            // camp and has no first-house timber or seasonal survey queue.
            [JsonProperty(NullValueHandling=NullValueHandling.Ignore)]
            public int? elevated_realm;
            [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)]
            public int settle_again_month;
            [JsonProperty(NullValueHandling=NullValueHandling.Ignore)]
            public string former_settlement;
            [JsonProperty(NullValueHandling=NullValueHandling.Ignore)]
            public List<int> incorporated_seats;
            [JsonProperty(NullValueHandling=NullValueHandling.Ignore)]
            public List<string> incorporated_names;
            [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)]
            public bool inherit_village_port;
            [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)]
            public int provincial_survey_month;
        }
    }

    public static partial class ProvinceSettlementSystem
    {
        // Keep the former seat tile, not a mutable province ID: a terrain
        // brush can redraw the district later without moving the old town.
        internal static bool IsIncorporated(City parent,int province)
        {
            var tiles=parent?.GetOrCreate(true)?.incorporated_seats;
            if(tiles==null || parent.World.Map.NaturalProvinces==null)return false;
            foreach(int t in tiles)
                if((uint)t<(uint)parent.World.Map.Count && parent.World.TileCity[t]==parent.Id &&
                    parent.World.Map.NaturalProvinces.ProvinceAt(t)==province)return true;
            return false;
        }

        internal static bool Incorporate(City parent,RuralSettlement s,List<string> names=null)
        {
            if (!CivilSeat(s) || s.ruined_at>=0 || RuralSettlementSystem.CityOf(s)!=parent)return false;
            int tile=parent.World.Map.Index(s.x,s.y);
            var zone=parent.World.CellAt(tile)?.Zone;
            if(zone?.City!=parent)return false;
            string name=RuralSettlementSystem.Label(s);
            var former=parent.GetOrCreate().incorporated_seats ??= new List<int>();
            if(!former.Contains(tile))
            {
                former.Add(tile);
                (parent.GetOrCreate().incorporated_names ??= new List<string>()).Add(name);
            }
            RuralSettlementSystem.Absorb(zone);
            if(names!=null && !string.IsNullOrWhiteSpace(name) && !names.Contains(name))names.Add(name);
            return true;
        }

        public static void ReadIncorporatedNames(City city,List<string> names)
        {
            names.Clear();
            var data=city?.GetOrCreate(true);
            if(data?.incorporated_names==null || data.incorporated_seats==null)return;
            for(int i=0;i<Math.Min(data.incorporated_seats.Count,data.incorporated_names.Count);i++)
            {
                int t=data.incorporated_seats[i];
                if((uint)t<(uint)city.World.Map.Count && city.World.TileCity[t]==city.Id &&
                    !string.IsNullOrWhiteSpace(data.incorporated_names[i]))names.Add(data.incorporated_names[i]);
            }
        }

        public static bool Incorporated(City city,int pid) => IsIncorporated(city,pid);

        public static string DistrictSummary(City city)
        {
            if (city==null || !city.Alive || city.World?.Map?.NaturalProvinces==null) return "";
            int pending=ReservedSlots(city), used=SlotsUsed(city), grace=ProtectionMonths(city);
            return $"首府 {city.Name} · {CityExpansionPatch.ProvinceCount(city)} 个自然省 · 直属 {used}/{DependencyLimit}"+
                (pending>0 ? $"（含 {pending} 队在途）" : "")+
                (grace>0 ? $" · 新设保护 {grace} 个月" : "");
        }

        public static string DistrictProgress(City city,RuralSettlement seat)
        {
            if (!CivilSeat(seat) || city?.World?.Map?.NaturalProvinces==null) return "";
            if (seat.ruined_at>=0) return "战后待重建";
            var world=city.World;
            int tile=world.Map.Index(seat.x,seat.y);
            float distance=IndependentDistance(world);
            if (world.Distance(city.Tile,tile)<distance)
                return RuralPeriod(city)>=4 ? "近郊并区候选" : "近郊村镇";
            int people=RequiredPopulation(city)-OverlandEconomyDirector.GetSuburbanPopulation(world,seat,city);
            if (people>0) return $"升首府还需 {people:N0} 人";
            int age=seat.founded<0 ? 0 : GameClock.MonthsSince(seat.founded);
            int months=(StageOf(seat)==SubordinateSettlementStage.LargeCity ? 96 : (int)SmallToLargeCityYears*12)-age;
            if (months>0) return $"升首府还需 {months} 个月";
            if (StageOf(seat)!=SubordinateSettlementStage.LargeCity) return "待升为地级市";
            foreach(var other in world.Cities)
                if(other.Alive && world.Distance(tile,other.Tile)<distance)return "距其他首府过近";
            if (!ParentStaysConnected(world,city,ProvinceIdOf(world,seat))) return "保留母城通道";
            if (city.HasOccupiedZones() || city.Realm.HasEnemies()) return "战时暂缓";
            if (city.HasPioneerFrontier || ReservedSlots(city)>0) return "待开拓队抵达";
            if (RuralSettlementSystem.Fixed || CityTerritoryProtection.BordersLocked || !WorldLaws.KingdomExpansion.IsEnabled())
                return "疆域已锁定";
            return world.Settleable(tile) && WorldOps.CanFoundAt(world,tile,city) ? "待月结升为首府" : "驻地暂不可用";
        }

        public static float IndependentDistance(EmpireWorld world) => Math.Clamp(world.Width/64f,7f,10f);
        public static int ProtectionMonths(City city) => city==null ? 0 :
            Math.Max(0,(city.GetOrCreate(true)?.elevation_until ?? 0)-city.World.Month);
        public static int RequiredPopulation(City parent)
        {
            int tier=TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(parent));
            return tier<=1 ? 650 : tier==2 ? 800 : 1000;
        }

        static HashSet<string> ExistingNames(EmpireWorld world)
        {
            var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var c in world.Cities) if(c.Alive && !string.IsNullOrWhiteSpace(c.Name)) result.Add(c.Name);
            return result;
        }

        // Follow the original frontier on four-neighbour land only, including
        // map wrapping. Splitting a bridge province would strand the far bank.
        static bool ParentStaysConnected(EmpireWorld world,City parent,int removed)
        {
            var map=world.Map;
            var units=map.NaturalProvinces;
            if (units.ProvinceAt(parent.Tile)==removed) return false;
            var reached=new HashSet<int>{parent.Tile};
            var open=new Queue<int>();
            open.Enqueue(parent.Tile);
            while(open.Count>0)
            {
                int tile=open.Dequeue();
                for(int d=0;d<4;d++)
                {
                    int n=map.Neighbor(tile,d);
                    if(n>=0 && world.TileCity[n]==parent.Id && units.ProvinceAt(n)!=removed && reached.Add(n))
                        open.Enqueue(n);
                }
            }
            return reached.Count + units.TilesOf(removed).Count == parent.Tiles.Count;
        }

        public static bool CanElevate(City parent,RuralSettlement s)
        {
            var world=parent?.World;
            if (world?.Map?.NaturalProvinces==null || !ReferenceEquals(world,EmpireWorld.Current) ||
                !parent.Alive || parent.Realm?.Alive!=true || parent.Realm.IsWild ||
                RuralSettlementSystem.Fixed || CityTerritoryProtection.BordersLocked || !WorldLaws.KingdomExpansion.IsEnabled() ||
                parent.HasOccupiedZones() || parent.Realm.HasEnemies() || parent.HasPioneerFrontier || ReservedSlots(parent)>0 ||
                !CivilSeat(s) || s.ruined_at>=0 || s.founded<0 || world.Month-s.founded<96 ||
                StageOf(s)!=SubordinateSettlementStage.LargeCity || RuralSettlementSystem.At(s.x,s.y)!=s ||
                RuralSettlementSystem.CityOf(s)!=parent ||
                OverlandEconomyDirector.GetSuburbanPopulation(world,s,parent)<RequiredPopulation(parent))return false;
            int pid=ProvinceIdOf(world,s);
            int tile=world.Map.Index(s.x,s.y);
            if(pid<=0 || OwningAdminProvince(world,pid)!=parent || !world.Settleable(tile))return false;
            float distance=IndependentDistance(world);
            foreach(var other in world.Cities)
                if(other.Alive && world.Distance(tile,other.Tile)<distance)return false;
            return ParentStaysConnected(world,parent,pid) && WorldOps.CanFoundAt(world,tile,parent);
        }

        public static City TryPromoteToIndependentCity(EmpireWorld world,City parent,RuralSettlement s)
        {
            if(parent?.World!=world || !CanElevate(parent,s))return null;
            int pid=ProvinceIdOf(world,s);
            int tile=world.Map.Index(s.x,s.y);
            string name=SettlementNaming.PromoteNameForStage(s,parent,StageOf(s),true,ExistingNames(world));
            var child=SplitAdministrativeProvince(world,new[]{pid},tile,name,out _);
            if(child==null)return null;
            child.GetOrCreate().elevation_until=world.Month+120;
            return child;
        }

        // Former districts follow their geographic seat through a change
        // of jurisdiction. Leave the old name and the anti-refounding marker
        // together. A newly selected capital is itself the occupied seat.
        static void MoveNeighborhoods(City from,City to)
        {
            var source=from.GetOrCreate(true);
            if(source?.incorporated_seats==null || source.incorporated_names==null)return;
            var dest=to.GetOrCreate();
            var world=to.World;
            for(int i=Math.Min(source.incorporated_seats.Count,source.incorporated_names.Count)-1;i>=0;i--)
            {
                int tile=source.incorporated_seats[i];
                if((uint)tile>=(uint)world.Map.Count || world.TileCity[tile]!=to.Id)continue;
                var sites=dest.incorporated_seats??=new List<int>();
                if(!sites.Contains(tile))
                {
                    sites.Add(tile);
                    (dest.incorporated_names??=new List<string>()).Add(source.incorporated_names[i]);
                }
                source.incorporated_seats.RemoveAt(i);
                source.incorporated_names.RemoveAt(i);
            }
        }

        static void ReturnSeat(City from,RuralSettlement town,Orbis.Flat.HarvestStockpile priorDepot=null)
        {
            var data=from.GetOrCreate(true);
            if(!string.IsNullOrWhiteSpace(data?.map_style))
            {
                town.style=data.map_style;
                town.style_by_hand=data.map_style_by_hand;
            }
            if(data?.plan_walls>0)town.walled=true;
            else if(priorDepot!=null)town.walled=false;
            var stock=Orbis.Flat.FlatHarvestResources.Of(from.World.Map);
            int villageId=OverlandEconomyDirector.StockIdForSite(-town.id,true);
            OverlandEconomyDirector.TransferWarehouse(priorDepot??stock.CityStock(from.Id),stock.CityStock(villageId));
            if(stock.FishingFleets.TryGetValue(from.Id,out var boat))
            {
                town.fishing_boat=boat;
                stock.FishingFleets.Remove(from.Id);
            }
        }

        static void InheritSeat(City parent,City child,RuralSettlement s)
        {
            var data=child.GetOrCreate();
            if(child!=parent)data.elevated_realm=parent.Realm.Id;
            data.map_style=string.IsNullOrWhiteSpace(s.style) ? CityStyleSystem.Established(parent) : s.style;
            data.map_style_by_hand=s.style_by_hand;
            data.plan_walls=s.walled ? 1 : 0;
            data.former_settlement=s.name;
            if (s.fishing_boat!=null)
            {
                // Keep the paid boat, its catch and voyage clock. The new
                // capital now uses its own port survey instead of a village slip.
                Orbis.Flat.FlatHarvestResources.Of(child.World.Map).FishingFleets[child.Id]=s.fishing_boat;
                data.inherit_village_port=true;
                s.fishing_boat=null;
            }
            data.center_tile_x=s.x;
            data.center_tile_y=s.y;
        }

        // Take each background class in its original proportions, preserving
        // culture, species and ideology. Never duplicate a named resident.
        static void TransferPopulation(City from,City to,int people)
        {
            if(people<=0)return;
            PopulationParallelSystem.Discard(from);
            PopulationParallelSystem.Discard(to);
            var groups=CityPopulationSystem.Get(from).groups;
            float available=0;
            foreach(var g in groups)available+=g.Background;
            if(available<=0)
            {
                if(groups.Count==0)
                {
                    from.Population-=people;
                    CityPopulationSystem.AddBackground(to,SocialClass.Peasant,CultureService.GetMainCulture(from,initialize:false),
                        from.GetSpecies(),IdeologyPopulationSystem.GetDominant(from),people);
                    PopulationBridge.PublishTransfer(to,people);
                }
                return;
            }
            float requested=Math.Min(available,people);
            float moved=0;
            foreach(var group in groups)
            {
                float take=CityPopulationSystem.RemoveBackground(group,group.Background*requested/available);
                if(take<=0)continue;
                CityPopulationSystem.AddBackground(to,group.social_class,group.culture,group.species,group.ideology,take);
                moved+=take;
            }
            PopulationBridge.PublishTransfer(from,-moved);
            PopulationBridge.PublishTransfer(to,moved);
            CityPopulationSystem.InvalidateHouseholdCaches();
        }
    }
}
