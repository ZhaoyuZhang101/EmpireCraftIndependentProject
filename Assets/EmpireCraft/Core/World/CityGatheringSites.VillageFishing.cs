using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public static partial class CityGatheringSites
    {
        const int SlipTimber=4, FishStorage=36;

        // City crews use nonnegative ids. Each village has at most one boat
        // of its own. The existing capital boat can already serve one landing.
        sealed class VillageLanding
        {
            internal RuralSettlement Home;
            internal int Origin;
            internal GatheringSite Site;
            internal bool Available,Idle;
        }

        sealed class FishingGrounds
        {
            internal int Settlements=-1,Territory=-1,Terrain=-1,GroundRevision=-1;
            internal NaturalProvinceMap Provinces;
            internal FlatTerrainFacts Facts;
            internal FlatGeographicSurface Surface;
            internal readonly List<VillageLanding> Sites=new();
        }
        static readonly ConditionalWeakTable<City,FishingGrounds> GroundsByPort=new();

        static List<VillageLanding> LocalFishers(City city)
        {
            var world=city.World;
            if(!ReferenceEquals(world,EmpireWorld.Current) || world.Map.NaturalProvinces==null)return null;
            var map=world.Map;
            var entry=GroundsByPort.GetOrCreateValue(city);
            if(entry.Settlements==RuralSettlementSystem.Revision &&
                entry.Terrain==map.EffectiveTerrainRevision && entry.Facts==map.Facts &&
                entry.Surface==map.GeographicSurface && entry.Provinces==map.NaturalProvinces)
            {
                if(entry.Territory==world.TerritoryRevision)return entry.Sites;
                // Checking the harbour compares this city's claimed cells.
                // Avoid rebuilding its zone index when only a peer expanded.
                if(entry.GroundRevision>=0)
                {
                    TryFind(city,GatheringKind.Fish,out _);
                    if(Surveys.TryGetValue(city,out var local) && local.GroundRevision==entry.GroundRevision)
                    {
                        entry.Territory=world.TerritoryRevision;
                        return entry.Sites;
                    }
                }
            }
            entry.Settlements=RuralSettlementSystem.Revision;
            entry.Territory=world.TerritoryRevision;
            entry.Terrain=map.EffectiveTerrainRevision;
            entry.Facts=map.Facts;
            entry.Surface=map.GeographicSurface;
            // Regional notices are global, but a distant change doesn't move
            // this shore. Reuse a survey only for the same holding and origin
            // on the same graph of owned ground and province boundaries.
            bool surveyed=false,reuse=entry.Provinces==map.NaturalProvinces;
            entry.Provinces=map.NaturalProvinces;
            int count=0;
            RuralSettlement served=null;
            foreach(var village in RuralSettlementSystem.InCityShared(city))
            {
                if(village.id<=0 || int.MaxValue-village.id<world.Cities.Count ||
                    village.trade!=LivelihoodSystem.Fish && village.fishing_boat==null)continue;
                if(!surveyed)
                {
                    if(TryFind(city,GatheringKind.Fish,out var main))
                        served=ProvincialEconomy.Recipient(city,main.Tile,new TownCargo{Fish=1});
                    int revision=Surveys.TryGetValue(city,out var parent) ? parent.GroundRevision : -1;
                    reuse&=revision>=0 && entry.GroundRevision==revision;
                    entry.GroundRevision=revision;
                    surveyed=true;
                }
                // A skiff paid for before the central harbour moved remains
                // its village's property and keeps its outstanding cargo.
                if(served==village && village.fishing_boat==null)continue;
                int tile=map.Index(village.x,village.y);
                if(tile<0 || world.TileCity[tile]!=city.Id)continue;
                if(count==entry.Sites.Count)entry.Sites.Add(new VillageLanding());
                var berth=entry.Sites[count++];
                berth.Idle=OverlandEconomyDirector.GetSuburbanPopulation(world,village,city)<1;
                if(reuse && berth.Home==village && berth.Origin==tile)continue;
                berth.Home=village;
                berth.Origin=tile;
                berth.Available=false;
                if(!MayTouchWater(map,tile) || !SettlementGround.TryFooting(map,tile,true,out var foot) ||
                    !FindDock(city,foot,true,out berth.Site))continue;
                // The rendered shoreline can include a tiny dry apron inside
                // an unclaimable marine tile. FindDock has walked the entire
                // approach on owned ground and checked the open-water leg.
                var shore=berth.Site.Tile;
                berth.Available=world.TileCity[shore]<0 ||
                    map.NaturalProvinces.ProvinceAt(shore)==map.NaturalProvinces.ProvinceAt(tile);
            }
            if(count<entry.Sites.Count)entry.Sites.RemoveRange(count,entry.Sites.Count-count);
            return entry.Sites;
        }

        static bool CanFish(City city,VillageLanding berth)
        {
            var v=berth.Home;
            if(!berth.Available || v.trade!=LivelihoodSystem.Fish || !ProvincialEconomy.Active(city.World,v))return false;
            var fleet=v.fishing_boat;
            return fleet==null || fleet.DockTile==berth.Site.Tile && fleet.WaterTile==berth.Site.WaterTile &&
                fleet.VoyageDays>=0 && fleet.VoyageDays<VoyageLength && fleet.LastDay>=0 &&
                !double.IsInfinity(fleet.LastDay) && (uint)fleet.Cargo<=8 &&
                (fleet.HasBoat || fleet.VoyageDays==0 && fleet.Cargo==0) && (fleet.Cargo==0 || fleet.VoyageDays>=CatchDay);
        }

        // A new landing and the skiff are paid in separate shifts. Do not
        // sell the second shift's timber to the very next market visitor.
        internal static int LaunchTimber(City city,RuralSettlement v)
        {
            if(city==null || city.Population<1 || v?.trade!=LivelihoodSystem.Fish || v.fishing_boat?.HasBoat==true)return 0;
            var places=LocalFishers(city);
            if(places!=null)
                foreach(var p in places)
                    if(p.Home==v && !p.Idle && CanFish(city,p))
                        return BoatTimber+(v.fishing_boat==null?SlipTimber:0);
            return 0;
        }

        static void AdvanceVillageBoats(City city,double day,bool blockaded)
        {
            var sites=LocalFishers(city);
            if(sites==null || sites.Count==0)return;
            var world=city.World;
            var stocks=FlatHarvestResources.Of(world.Map);
            foreach(var p in sites)
            {
                var village=p.Home;
                var fleet=village.fishing_boat;
                if(fleet!=null && fleet.LastDay>=day)continue;
                int people=!blockaded && city.Population>=1 && city.Realm?.Alive==true && CanFish(city,p) ?
                    OverlandEconomyDirector.GetSuburbanPopulation(world,village,city) : 0;
                p.Idle=people<1;
                if(p.Idle)
                {
                    if(fleet!=null)fleet.LastDay=day;
                    continue;
                }
                int key=OverlandEconomyDirector.StockIdForSite(-village.id,true);
                var local=stocks.CityStock(key);
                if(fleet==null)
                {
                    if(Spend(SlipTimber))village.fishing_boat=new FishingFleet {
                        DockTile=p.Site.Tile,WaterTile=p.Site.WaterTile,LastDay=day};
                    continue;
                }
                if(!fleet.HasBoat)
                {
                    if(day-fleet.LastDay>=1 && Spend(BoatTimber)){fleet.HasBoat=true;fleet.LastDay=day;}
                    continue;
                }
                int room=Math.Max(0,FishStorage-local.Fish);
                if(room==0 && fleet.VoyageDays==0){fleet.LastDay=day;continue;}
                int landed=Voyage(city,p.Site,fleet,day,Math.Clamp(3+people/600,3,8),room);
                if(landed>0)FlatHarvestResources.StoreCargo(world.Map,city.Realm.Id,key,new TownCargo{Fish=landed});

                bool Spend(int amount)
                {
                    lock(world.Ledger)
                    {
                        if(local.Wood<amount || stocks.Camp.Wood<amount ||
                            !stocks.Realms.TryGetValue(city.Realm.Id,out var country) || country.Wood<amount)return false;
                        local.Wood-=amount;country.Wood-=amount;stocks.Camp.Wood-=amount;
                        return true;
                    }
                }
            }
        }

        static void CollectVillageBoats(City city,double day,List<GatheringWorkerView> output)
        {
            var sites=LocalFishers(city);
            if(sites==null)return;
            foreach(var p in sites)
            {
                var owner=p.Home;
                if(p.Idle || city.Population<1 || owner.fishing_boat?.HasBoat!=true || !CanFish(city,p))continue;
                var fleet=owner.fishing_boat;
                int key=OverlandEconomyDirector.StockIdForSite(-owner.id,true);
                if(fleet.VoyageDays==0 && FlatHarvestResources.TryGetExisting(city.World.Map,out var stores) &&
                    stores.Cities.TryGetValue(key,out var local) && local.Fish>=FishStorage)continue;
                var boat=BoatView(city,day,fleet,p.Site);
                if(boat.Phase==BoatPhase.Docked)continue;
                output.Add(new GatheringWorkerView { Id=-owner.id,Count=1,Kind=CityWorkKind.Fish,
                    Phase=boat.Phase==BoatPhase.Returning?WorkPhase.Returning:boat.Phase==BoatPhase.Fishing?WorkPhase.Working:WorkPhase.Outbound,
                    SourceTile=p.Site.WaterTile,Target=owner.id,Longitude=boat.Longitude,Latitude=boat.Latitude,
                    HomeLongitude=p.Site.BerthLongitude,HomeLatitude=p.Site.BerthLatitude,
                    SourceLongitude=p.Site.WaterLongitude,SourceLatitude=p.Site.WaterLatitude,
                    Cargo=new TownCargo{Fish=boat.Cargo} });
            }
        }
    }
}
