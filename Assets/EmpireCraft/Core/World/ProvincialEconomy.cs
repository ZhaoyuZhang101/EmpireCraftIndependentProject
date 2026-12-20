using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // A market or a road junction is a service, not a sixth livelihood. Fields,
    // workshops, the existing enterprise accounts and manual choices keep using
    // the original five saved trade IDs.
    public readonly struct RuralEconomyProfile
    {
        public readonly CountryTrade Primary;
        public readonly int Province;
        public readonly bool Market, Transit;
        public string Label => Primary switch
        {
            CountryTrade.Grain => "农耕", CountryTrade.Forest => "采木",
            CountryTrade.Mine => "采矿", CountryTrade.Pasture => "放牧",
            CountryTrade.Fish => "捕鱼", _ => ""
        };
        public string SupplyLabel => Primary switch
        {
            CountryTrade.Grain => "谷物、果实", CountryTrade.Forest => "木材、林果",
            CountryTrade.Mine => "石料、矿石", CountryTrade.Pasture => "肉食、兽皮",
            CountryTrade.Fish => "渔获", _ => ""
        };

        internal RuralEconomyProfile(CountryTrade primary, int province, bool market, bool transit)
        { Primary=primary; Province=province; Market=market; Transit=transit; }

        internal bool SpecializesIn(OverlandCargoType kind) => Primary switch
        {
            CountryTrade.Grain => kind is OverlandCargoType.Grain or OverlandCargoType.Fruit,
            CountryTrade.Forest => kind is OverlandCargoType.Wood or OverlandCargoType.Fruit,
            CountryTrade.Mine => kind is OverlandCargoType.Stone or OverlandCargoType.Iron or OverlandCargoType.Gold,
            CountryTrade.Pasture => kind is OverlandCargoType.Meat or OverlandCargoType.Pelts,
            CountryTrade.Fish => kind==OverlandCargoType.Fish,
            _=> false
        };
    }

    public static class ProvincialEconomy
    {
        internal static bool Active(EmpireWorld world, RuralSettlement rural) =>
            world!=null && ReferenceEquals(world, EmpireWorld.Current) && rural!=null &&
            !rural.cleared && !rural.fort && rural.ruined_at<0 && (uint)rural.x<(uint)world.Width &&
            (uint)rural.y<(uint)world.Height && RuralSettlementSystem.ById(rural.id)==rural;

        public static RuralEconomyProfile Describe(EmpireWorld world, RuralSettlement rural)
        {
            if(!Active(world,rural))return new RuralEconomyProfile(CountryTrade.None,0,false,false);
            int province=ProvinceSettlementSystem.ProvinceIdOf(world,rural);
            var primary=rural.yurt && !rural.trade_manual && !rural.style_by_hand ? CountryTrade.Pasture :
                (uint)rural.trade<LivelihoodSystem.Count ? (CountryTrade)rural.trade : Survey(world,rural,province);
            bool market=ProvinceSettlementSystem.StageOf(rural)>=SubordinateSettlementStage.Town;
            var map=world.Map;
            int center=map.Index(rural.x,rural.y), branches=0;
            for(int d=0;d<4;d++)
            {
                int tile=map.Neighbor(center,d);
                if(tile>=0 && (map.Buildings[tile] is Structure.Road or Structure.Bridge ||
                    RoadNetwork.RoadTileGrades.ContainsKey(tile)) && SettlementGround.RoadTile(map,tile) &&
                    SettlementGround.RoadEdge(map,center,tile)) branches++;
            }
            return new RuralEconomyProfile(primary,province,market,branches>=2);
        }

        internal static void Restore(EmpireWorld world)
        {
            // Legacy settlements with an explicit trade (including old farms)
            // remain unchanged. The existing save field becomes authoritative.
            foreach(var rural in RuralSettlementSystem.Save()) Assign(world,rural);
        }

        internal static void Assign(EmpireWorld world,RuralSettlement rural)
        {
            if(!Active(world,rural) || rural.trade_manual || (uint)rural.trade<LivelihoodSystem.Count)return;
            int province=ProvinceSettlementSystem.ProvinceIdOf(world,rural);
            if(province<=0)return;
            rural.trade=(int)(rural.yurt && !rural.style_by_hand ? CountryTrade.Pasture : Survey(world,rural,province));
            rural.trade_rules=LivelihoodSystem.RulesVersion;
        }

        // A tightly bounded founding survey. A fertile plain across the river
        // cannot make a barren steppe into farmland, nor can a distant mountain
        // create a mine. Prefer the immediate shore over remote fishing water.
        static CountryTrade Survey(EmpireWorld world,RuralSettlement rural,int province) =>
            Survey(world,world.Map.Index(rural.x,rural.y),province);

        internal static CountryTrade Survey(EmpireWorld world,int seat,int province)
        {
            var map=world.Map;
            var facts=map.Facts;
            int count=0,rocks=0,grazing=0,shore=0;
            float fertility=0,canopy=0;
            bool waterfront=false;
            for(int dy=-2;dy<=2;dy++)
            for(int dx=-2;dx<=2;dx++)
            {
                int tile=map.Index(seat%map.Width+dx,seat/map.Width+dy);
                if(tile<0 || map.Water[tile]!=WaterKind.Land ||
                    province>0 && map.NaturalProvinces.ProvinceAt(tile)!=province)continue;
                int weight=dx==0 && dy==0 ? 4 : Math.Abs(dx)+Math.Abs(dy)==1 ? 2 : 1;
                count+=weight;
                fertility+=map.Fertility[tile]*weight;
                canopy+=(facts?.Canopy[tile] ?? 0)*weight;
                // Rocky access matches Land.KindOf and the actual quarry survey;
                // local relief alone can be high on a fertile valley floor.
                if(map.Elevation[tile]>=Land.HillHeight)rocks+=weight;
                if(map.Biomes[tile] is Biome.Steppe or Biome.Desert or Biome.Tundra ||
                    map.Fertility[tile]<.35f && map.Biomes[tile]==Biome.Grassland) grazing+=weight;
                for(int d=0;d<4;d++)
                {
                    int sea=map.Neighbor(tile,d);
                    if(sea<0 || !FlatTerrainAnalysis.AreaWater(map.Water[sea])) continue;
                    if(weight==4)waterfront=true;
                    if(weight>=2)shore+=weight;
                    break;
                }
            }
            if(count<=0)return CountryTrade.Grain;
            var terrain=Land.KindOf(map,seat);
            bool irrigated=facts!=null && (facts.FreshDistance[seat]<=2 ||
                facts.Forms[seat] is Landform.Floodplain or Landform.Valley);
            if(terrain.CanBeFarm && (map.Buildings[seat]==Structure.Farm ||
                map.Fertility[seat]>=.72f && map.Elevation[seat]<1500 && irrigated ||
                fertility>=.88f*count && canopy<.35f*count))return CountryTrade.Grain;
            if(terrain.Rocks || rocks*3>=count && fertility<.60f*count)return CountryTrade.Mine;
            if(waterfront || shore>=4 && fertility<.64f*count)return CountryTrade.Fish;
            if(canopy>=.58f*count)return CountryTrade.Forest;
            if(!terrain.CanBeFarm || map.Fertility[seat]<.30f || grazing*2>=count && fertility<.55f*count)return CountryTrade.Pasture;
            return CountryTrade.Grain;
        }

        // One walk per eligible parent, shared by all its open counties.
        // No route is funded here. The freight service still requires the
        // actual road and the saved work order to be complete.
        internal sealed class CountySurvey : SettlementSpacing.VillageSurvey
        {
            readonly Dictionary<int,int> steps=new();
            readonly Queue<int> frontier=new();
            City home;
            int supplies;
            bool needsGrain,nomadic;

            internal CountySurvey(EmpireWorld world) : base(world) {}

            // Reuse the scored route rather than searching a second time with
            // different river and bridge rules after the families have left.
            internal int[] RouteTo(int destination)
            {
                if(!steps.TryGetValue(destination,out int n) || n<1 || n>=256)return null;
                var path=new int[n+1];
                int at=destination;
                while(n>0)
                {
                    path[n--]=at;
                    bool found=false;
                    for(int d=0;d<4;d++)
                    {
                        int next=world.Map.Neighbor(at,d);
                        if(next<0 || !steps.TryGetValue(next,out int previous) || previous!=n ||
                            !SettlementGround.RoadEdge(world.Map,next,at)) continue;
                        at=next;
                        found=true;
                        break;
                    }
                    if(!found)return null;
                }
                path[0]=at;
                return at==home.Tile?path:null;
            }

            void Walk(City city,List<RuralSettlement> villages)
            {
                var map=world.Map;
                home=city;
                steps.Clear();
                if(!SettlementGround.RoadTile(map,city.Tile))return;
                frontier.Enqueue(city.Tile);
                steps.Add(city.Tile,0);
                while(frontier.Count!=0)
                {
                    int tile=frontier.Dequeue(),distance=steps[tile]+1;
                    for(int edge=0;edge<4;edge++)
                    {
                        int next=map.Neighbor(tile,edge);
                        if(next<0 || world.TileCity[next]!=city.Id || steps.ContainsKey(next) ||
                            map.Buildings[next]!=Structure.Bridge && !map.Habitable(next) ||
                            !SettlementGround.RoadTile(map,next) || !SettlementGround.RoadEdge(map,tile,next))continue;
                        steps.Add(next,distance);
                        frontier.Enqueue(next);
                    }
                }
                int count=0,farms=0;
                supplies=0;
                foreach(var village in villages)
                {
                    if(!steps.ContainsKey(map.Index(village.x,village.y)))continue;
                    count++;
                    if(village.trade==LivelihoodSystem.Farm)farms++;
                    if((uint)village.trade<LivelihoodSystem.Count)supplies|=1<<village.trade;
                }
                needsGrain=count==0 || farms*5<count*2;
                nomadic=RuralSettlementSystem.YurtCity(city);
            }

            internal float Score(City city,List<RuralSettlement> villages,int tile,int province,float best)
            {
                float site=EmpireBootstrap.SiteScore(world,tile);
                if(site<0)return -1;
                if(home!=city)Walk(city,villages);
                if(!steps.TryGetValue(tile,out var distance) || distance>=256)return -1;
                var map=world.Map;
                float fertility=map.Fertility[tile];
                float score=site+fertility*1.5f-.008f*Math.Min(24,Math.Max(0,distance-4));
                const float food=.52f;
                if(score+food<=best)return -1;
                if(nomadic && RuralSettlementSystem.YurtGround(tile%map.Width,tile/map.Width,false,0))
                    return score+food;
                // If fewer than two in five reachable holdings produce
                // grain, give good arable land first claim. Once supplied,
                // new trades can beat a slightly more fertile duplicate.
                var trade=Survey(world,tile,province);
                if(!nomadic && needsGrain && trade==CountryTrade.Grain && fertility>=.65f)
                    return score+food;
                if((supplies&(1<<(int)trade))!=0)return score;
                bool local=trade switch
                {
                    CountryTrade.Mine=>Land.KindOf(map,tile).Rocks,
                    CountryTrade.Forest=>map.Facts?.Canopy[tile]>=.58f &&
                        (!FlatHarvestResources.TryGetExisting(map,out var stock) || stock.StandingWood[tile]>0),
                    CountryTrade.Fish=>Landing(),
                    CountryTrade.Pasture=>map.Biomes[tile] is Biome.Steppe or Biome.Grassland or Biome.Tundra,
                    _=>false
                };
                return local ? score+(needsGrain?.12f:.35f) : score;

                bool Landing()
                {
                    for(int k=0;k<4;k++)
                        if(FlatTerrainAnalysis.AreaWater(map.Water[map.SphereNeighbor(tile,k)]))return true;
                    return false;
                }
            }
        }

        // The nearest matching holding is a preference for the normal owned
        // land search, never permission to skip its footpath or deposit checks.
        internal static int PreferredProvince(City city,int trade) =>
            ProvinceSettlementSystem.ProvinceIdOf(city.World,PreferredHolding(city,trade));

        internal static RuralSettlement PreferredHolding(City city,int trade)
        {
            var world=city.World;
            if(world.Map.NaturalProvinces==null || !ReferenceEquals(world,EmpireWorld.Current))return null;
            RuralSettlement result=null;
            float best=float.MaxValue;
            foreach(var village in RuralSettlementSystem.InCityShared(city))
            {
                if(village.trade!=trade || !Active(world,village))continue;
                int tile=world.Map.Index(village.x,village.y);
                if(world.TileCity[tile]!=city.Id)continue;
                float distance=world.Distance(city.Tile,tile);
                if(distance>=best)continue;
                best=distance;
                result=village;
            }
            return result;
        }

        // The harbour survey and the warehouse must agree on which single
        // cooperative receives part of a delivery.
        internal static RuralSettlement Recipient(City city,int source,TownCargo load)
        {
            var world=city.World;
            var map=world.Map;
            int province=map.NaturalProvinces?.ProvinceAt(source) ?? 0;
            if(province>0 && ReferenceEquals(world,EmpireWorld.Current) && world.CityAt(source)==city)
            {
                RuralSettlement nearest=null;
                float best=float.MaxValue;
                foreach(var candidate in RuralSettlementSystem.InCityShared(city))
                {
                    if(!Active(world,candidate) || ProvinceSettlementSystem.ProvinceIdOf(world,candidate)!=province ||
                        !Matches(candidate.trade,load))continue;
                    int stop=map.Index(candidate.x,candidate.y);
                    if(world.TileCity[stop]!=city.Id)continue;
                    float distance=world.Distance(source,stop);
                    if(distance>best || distance==best && nearest!=null && candidate.id>nearest.id)continue;
                    nearest=candidate;best=distance;
                }
                return nearest;
            }
            return null;
            static bool Matches(int trade,TownCargo goods) => trade switch
            {
                LivelihoodSystem.Farm=>goods.Grain>0 || goods.Fruit>0,
                LivelihoodSystem.Forest=>goods.Wood>0 || goods.Fruit>0,
                LivelihoodSystem.Mine=>goods.Stone>0 || goods.Iron>0 || goods.Gold>0,
                LivelihoodSystem.Pasture=>goods.Meat>0 || goods.Pelts>0,
                LivelihoodSystem.Fish=>goods.Fish>0,
                _=>false
            };
        }

        // One actual harvest, two potential recipients. The local cooperative
        // keeps up to half at the source, bounded to two cartloads. The city
        // keeps first claim on household food and the first house's timber.
        // No second production clock runs in the visual layer.
        internal static void Receive(City city,int source,TownCargo load,bool herd=false)
        {
            if(load.IsEmpty)return;
            var world=city.World;
            var map=world.Map;
            var stores=FlatHarvestResources.Of(map);
            var nearest=Recipient(city,source,load);
            if(nearest!=null)
            {
                var town=stores.CityStock(city.Id);
                int key=OverlandEconomyDirector.StockIdForSite(-nearest.id,true);
                var village=stores.CityStock(key);
                var share=new TownCargo();
                switch(nearest.trade)
                {
                    case LivelihoodSystem.Farm:
                        share.Grain=Keep(ref load.Grain,village.Grain,Math.Max(0,12-town.Grain));
                        share.Fruit=Keep(ref load.Fruit,village.Fruit);
                        break;
                    case LivelihoodSystem.Forest:
                        share.Wood=Keep(ref load.Wood,village.Wood,Math.Max(0,PioneerSettlementSystem.FoundingTimber-town.Wood));
                        share.Fruit=Keep(ref load.Fruit,village.Fruit);
                        break;
                    case LivelihoodSystem.Mine:
                        share.Stone=Keep(ref load.Stone,village.Stone);
                        share.Gold=Keep(ref load.Gold,village.Gold);
                        share.Iron=Keep(ref load.Iron,village.Iron);
                        break;
                    case LivelihoodSystem.Pasture:
                        share.Meat=Keep(ref load.Meat,village.Meat);
                        share.Pelts=Keep(ref load.Pelts,village.Pelts);
                        break;
                    case LivelihoodSystem.Fish:
                        share.Fish=Keep(ref load.Fish,village.Fish);
                        break;
                }
                Deposit(key,share);
            }
            Deposit(city.Id,load);

            void Deposit(int key,TownCargo goods)
            {
                if(herd)FlatHarvestResources.StoreHerdYield(map,city.Realm.Id,key,goods.Meat,goods.Pelts);
                else FlatHarvestResources.StoreCargo(map,city.Realm.Id,key,goods);
            }
            static int Keep(ref int amount,int stored,int reserve=0)
            {
                int portion=Math.Max(0,Math.Min(36-stored,Math.Min(amount/2,amount-reserve)));
                amount-=portion;
                return portion;
            }
        }

        // Local endowment is an internal transfer. No extra crop, timber, or
        // realm/global harvest credit is created by founding a subordinate seat.
        internal static void Endow(City parent,RuralSettlement rural,int grain,int wood)
        {
            var stores=FlatHarvestResources.Of(parent.World.Map);
            if(!stores.Cities.TryGetValue(parent.Id,out var source))return;
            int food=Math.Clamp(source.Grain-12,0,grain);
            int logs=Math.Clamp(source.Wood-PioneerSettlementSystem.FoundingTimber,0,wood);
            if(food==0 && logs==0)return;
            var place=stores.CityStock(OverlandEconomyDirector.StockIdForSite(-rural.id,true));
            source.Grain-=food; place.Grain+=food;
            source.Wood-=logs; place.Wood+=logs;
        }
    }
}
