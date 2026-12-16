using System;
using System.Collections.Generic;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // A snapshot of outstanding invoices, not a second stock ledger. All
    // subordinate settlements pay EeCityWorks through the same parent city.
    public struct RecoverySupply
    {
        internal int Timber,Stone,Food,FirstTimber,FirstStone,FirstFood,ReservedTimber;
        internal TownReconstruction Priority;
        public int NeedTimber { get; internal set; }
        public int NeedStone { get; internal set; }
        public int NeedFood { get; internal set; }
        public int ArrivingTimber { get; internal set; }
        public int ArrivingStone { get; internal set; }
        public int ArrivingFood { get; internal set; }
        public int Deliveries { get; internal set; }
        public bool Active => Timber>0 || Stone>0 || Food>0;
        public bool Short => NeedTimber>0 || NeedStone>0 || NeedFood>0;

        // Housing expansion can use real surplus. A repair crew can also use
        // its own reserved share, leaving the next more urgent shift intact.
        internal bool CanIssue(HarvestStockpile stock,int heldWood,int wood,int stone,int food,TownReconstruction crew)
        {
            if(!Active || crew!=null && (Priority==null || Priority==crew))return true;
            return (wood==0 || stock.Wood-heldWood-wood>=(crew==null?Timber:FirstTimber)) &&
                (stone==0 || stock.Stone-stone>=(crew==null?Stone:FirstStone)) &&
                (food==0 || (long)stock.Grain+stock.Fruit+stock.Fish+stock.Meat-food>=(crew==null?Food:FirstFood));
        }

        // Do not sell an unissued local invoice to a passing trader. Any
        // combination of the four edible goods can provide a worker's ration.
        internal int Keep(HarvestStockpile pile,OverlandCargoType kind)
        {
            if(kind==OverlandCargoType.Wood)return (int)Math.Min(int.MaxValue,(long)Timber+ReservedTimber);
            if(kind==OverlandCargoType.Stone)return Stone;
            if(Food<=0 || kind is not (OverlandCargoType.Grain or OverlandCargoType.Fruit or
                OverlandCargoType.Fish or OverlandCargoType.Meat))return 0;
            int held=kind switch
            {
                OverlandCargoType.Grain=>pile.Grain,
                OverlandCargoType.Fish=>pile.Fish,
                OverlandCargoType.Meat=>pile.Meat,
                _=>pile.Fruit
            };
            long other=(long)pile.Grain+pile.Fruit+pile.Fish+pile.Meat-held;
            return (int)Math.Max(0,Food-other);
        }
    }

    public static partial class OverlandEconomyDirector
    {
        internal const int ReliefCapacity=18;
        [ThreadStatic] static FreightService reliefLanes;

        internal static RecoverySupply RepairInvoices(City city)
        {
            RecoverySupply result=default;
            var world=city?.World;
            if(world==null || city.Realm==null || !city.Alive)return result;
            // New settlements reserve their next building before they even
            // have a wall ledger. This hold never creates a relief request.
            result.ReservedTimber=Math.Max(0,city.PioneerTimberReserve);
            if(world!=EmpireWorld.Current ||
                !ExtensionManager<City,CityExtension.CityExtraData>._table.TryGetValue(city,out var data) ||
                data.town_wall_posts==null)return result;
            int first=int.MinValue,highest=-1;
            foreach(var pair in data.town_wall_posts)
            {
                var post=pair.Value;
                var ledger=post?.recovery;
                if(ledger?.HasLoss!=true || TownWallDefense.RecoveryAt(city,post.site_key,pair.Key)!=ledger)continue;
                var bill=ledger.RemainingCosts();
                result.Timber+=bill.Timber;
                result.Stone+=bill.Stone;
                result.Food+=bill.Food;
                // A ready crew handling a live fire goes first. Compare the
                // same severity and shelter rules as the individual stake,
                // using the seat and oldest hamlet as deterministic tie breaks.
                if(ledger.Funded)continue;
                var due=ledger.Order;
                int rank=(ledger.State is TownRepairState.Alarm or TownRepairState.NoHands?0:16)+
                    (ledger.EmergencySite>0?8:0)+due.Stage*2+(due.District?1:0);
                if(rank<highest || rank==highest && post.site_key<=first)continue;
                first=post.site_key;
                highest=rank;
                result.Priority=ledger;
                result.FirstTimber=due.Timber;
                result.FirstStone=due.Stone;
                result.FirstFood=due.Grain;
            }
            return result;
        }

        public static RecoverySupply SurveyRepairs(City city)
        {
            var result=RepairInvoices(city);
            if(!result.Active)return result;
            var world=city.World;
            HarvestStockpile stock=null;
            if(FlatHarvestResources.TryGetExisting(world.Map,out var h))h.Cities.TryGetValue(city.Id,out stock);
            long timber=0,stone=0,food=0;
            // Count both ordinary sales and dedicated relief that are already
            // in transit. Return cargo belongs to the party's original town.
            foreach(var d in world.OverlandDispatches)
            {
                if(!d.IsFreight || d.IsFinished || d.Payload.IsEmpty ||
                    (d.Returning ? d.FromStockCityId : d.ToStockCityId)!=city.Id)continue;
                var goods=d.Payload;
                if(goods.Wood==0 && goods.Stone==0 && goods.Fruit==0 && goods.Grain==0 && goods.Meat==0 && goods.Fish==0)continue;
                result.Deliveries++;
                timber+=goods.Wood;
                stone+=goods.Stone;
                food+=(long)goods.Grain+goods.Fish+goods.Fruit+goods.Meat;
            }
            result.ArrivingTimber=(int)Math.Min(int.MaxValue,timber);
            result.ArrivingStone=(int)Math.Min(int.MaxValue,stone);
            result.ArrivingFood=(int)Math.Min(int.MaxValue,food);
            timber=Math.Max(0,timber+(stock?.Wood??0)-result.ReservedTimber);
            stone+=stock?.Stone??0;
            food+=TotalFood(stock);
            result.NeedTimber=(int)Math.Max(0,result.Timber-timber);
            result.NeedStone=(int)Math.Max(0,result.Stone-stone);
            result.NeedFood=(int)Math.Max(0,result.Food-food);
            result.FirstTimber=(int)Math.Max(0,result.FirstTimber-timber);
            result.FirstStone=(int)Math.Max(0,result.FirstStone-stone);
            result.FirstFood=(int)Math.Max(0,result.FirstFood-food);
            return result;
        }

        static bool AidRoute(EmpireWorld world,City a,City b,RuralSettlement rural)
        {
            if(world!=EmpireWorld.Current || a?.Alive!=true || b?.Alive!=true ||
                a.Realm?.Alive!=true || a.Realm!=b.Realm || CityStyleSystem.Roadless(a) || CityStyleSystem.Roadless(b))return false;
            if(rural!=null)return a==b && ProvincialEconomy.Active(world,rural) && RuralSettlementSystem.CityOf(rural)==a &&
                (reliefLanes??=new FreightService()).RouteLength(world,rural,a)>0;
            var key=a.Key<b.Key ? (a.Key,b.Key) : (b.Key,a.Key);
            return a!=b && RoadBuildingSystem.Get(key)?.grade>0 && RoadNetwork.PlanOf(key)?.tiles.Count>=2;
        }

        // Try neighbours before drawing from a second market. Every leg is
        // an ordinary one-way relief manifest with a real drop-off and an
        // empty return. No cargo or invoice is duplicated in a relay table.
        internal static OverlandDispatch PrioritizeRepairs(EmpireWorld world,City target,RecoverySupply need,
            Dictionary<int,List<int>> routes,HashSet<(int,int)> busy)
        {
            if(!world.DispatchReady || !routes.TryGetValue(target.Id,out var near) ||
                IsCityUnderAttack(world,target))return null;
            var stores=FlatHarvestResources.Of(world.Map);
            (int,int) Key(City a,City b)=>a.Id<b.Id ? (a.Id,b.Id) : (b.Id,a.Id);
            bool Open(City a,City b)=>a!=null && !busy.Contains(Key(a,b)) &&
                AidRoute(world,a,b,null) && !IsCityUnderAttack(world,a);
            OverlandDispatch Load(City from,City to,RecoverySupply invoice)
            {
                if(!stores.Cities.TryGetValue(from.Id,out var stock))return null;
                var duration=Math.Max(18f,(RoadNetwork.PlanOf((Math.Min(from.Key,to.Key),Math.Max(from.Key,to.Key))).tiles.Count-1)*7.5f);
                return PackAid(world,from,from.Id,from.Name,Names.PeopleOf(from)??"Huaxia",
                    stock,RepairInvoices(from),to,to.Name,invoice,from.Id<to.Id,duration);
            }
            foreach(int id in near)
            {
                var via=world.CityByKey(id);
                if(!Open(via,target))continue;
                var direct=Load(via,target,need);
                if(direct!=null)return BookDispatch(world,direct);
            }
            // Wait for a real inbound cart before requesting the same goods
            // a second time. A closed two-hop corridor cannot reserve a load.
            foreach(var d in world.OverlandDispatches)
            {
                if(d.Kind!=OverlandDispatchKind.ReconstructionAid || d.Returning || d.IsFinished ||
                    near.BinarySearch(d.ToCityId)<0)continue;
                var via=world.CityByKey(d.ToCityId);
                if(!Open(via,target))continue;
                busy.Add(Key(via,target));
                return null;
            }
            foreach(int id in near)
            {
                var via=world.CityByKey(id);
                if(!Open(via,target) || RepairInvoices(via).Active)continue;
                var depot=stores.CityStock(id);
                // Replace only a genuine shortage, respecting the depot's
                // household rations and its first-house timber allocation.
                int AtHub(int due,int have,long keep)=>due<=0 ? 0 :
                    (int)Math.Clamp(due+keep-have,0,int.MaxValue);
                long wood=6L+Math.Max(0,via.PioneerTimberReserve);
                int food=TotalFood(depot);
                var request=new RecoverySupply {
                    NeedTimber=AtHub(need.NeedTimber,depot.Wood,wood),
                    NeedStone=AtHub(need.NeedStone,depot.Stone,2),
                    NeedFood=AtHub(need.NeedFood,food,12),
                    FirstTimber=AtHub(need.FirstTimber,depot.Wood,wood),
                    FirstStone=AtHub(need.FirstStone,depot.Stone,2),
                    FirstFood=AtHub(need.FirstFood,food,12)
                };
                if(!request.Short)continue;
                foreach(int source in routes[id])
                {
                    var donor=world.CityByKey(source);
                    if(source==target.Id || !Open(donor,via) || AidRoute(world,donor,target,null))continue;
                    var first=Load(donor,via,request);
                    if(first==null)continue;
                    first.DemandReason=$"{donor.Name}支援{target.Name}重建 · 经{via.Name}换车 · {first.Payload.Summary()}";
                    busy.Add(Key(via,target));
                    return BookDispatch(world,first);
                }
            }
            return null;
        }

        static OverlandDispatch PackAid(EmpireWorld world,City donor,int key,string name,string family,
            HarvestStockpile source,RecoverySupply own,City recipient,string destination,RecoverySupply need,
            bool forward,float seconds)
        {
            int freeTimber=Math.Max(0,source.Wood-(key<0 ? 0 : Math.Max(0,donor.PioneerTimberReserve)));
            freeTimber=Math.Max(0,freeTimber-Math.Max(6,own.Timber));
            int freeStone=Math.Max(0,source.Stone-Math.Max(2,own.Stone));
            int freeFood=Math.Max(0,TotalFood(source)-Math.Max(12,own.Food));
            int load=ReliefCapacity,wood=0,stone=0,food=0;
            void Pack(ref int n,int available,int wanted)
            {
                int count=Math.Min(load,Math.Min(available,wanted)-n);
                if(count<=0)return;
                load-=count;
                n+=count;
            }
            // Pack a complete currently payable step before loading reserves.
            // A donor with a single surplus may still make a partial shipment.
            Pack(ref wood,freeTimber,need.FirstTimber);
            Pack(ref stone,freeStone,need.FirstStone);
            Pack(ref food,freeFood,need.FirstFood);
            Pack(ref wood,freeTimber,need.NeedTimber);
            Pack(ref stone,freeStone,need.NeedStone);
            Pack(ref food,freeFood,need.NeedFood);
            if(load==ReliefCapacity)return null;
            OverlandCargoBundle cargo=default;
            cargo.Wood=TakeStock(source,OverlandCargoType.Wood,wood);
            cargo.Stone=TakeStock(source,OverlandCargoType.Stone,stone);
            cargo.Grain=TakeStock(source,OverlandCargoType.Grain,food);
            cargo.Fish=TakeStock(source,OverlandCargoType.Fish,food-cargo.Grain);
            cargo.Meat=TakeStock(source,OverlandCargoType.Meat,food-cargo.Grain-cargo.Fish);
            cargo.Fruit=TakeStock(source,OverlandCargoType.Fruit,food-cargo.Grain-cargo.Fish-cargo.Meat);
            return new OverlandDispatch
            {
                Kind=OverlandDispatchKind.ReconstructionAid,ForwardOnLink=forward,UsesWagon=cargo.TotalUnits>=8,
                FromSiteKey=key,ToSiteKey=recipient.Id,FromCityId=donor.Id,ToCityId=recipient.Id,
                FromStockCityId=StockIdForSite(key,key<0),ToStockCityId=recipient.Id,
                FromName=name,ToName=destination,RealmName=donor.Realm.Name,CultureFamily=family,
                PartySize=cargo.TotalUnits>=8?6:3,
                OutboundCargo=cargo,CargoRealmId=donor.Realm.Id,
                DemandReason=$"{name}支援{destination}战后重建 · {cargo.Summary()} · 卸货后空车回程",
                TravelDurationSeconds=Math.Max(16,seconds)
            };
        }

        // Keep the v12 waybill layout. Inactive cargo, invalid destinations
        // and phantom return purchases have no valid representation as aid.
        internal static bool ValidReliefRecord(OverlandDispatch trip,int cities)
        {
            var goods=trip.OutboundCargo;
            bool village=trip.FromSiteKey<0;
            return trip.ToSiteKey>=0 && trip.ToSiteKey==trip.ToCityId && trip.ToStockCityId==trip.ToCityId &&
                trip.FromSiteKey!=int.MinValue && (village ? trip.FromCityId==trip.ToCityId && trip.FromStockCityId>=cities :
                    trip.FromSiteKey==trip.FromCityId) && trip.FromStockCityId==StockIdForSite(trip.FromSiteKey,village) &&
                trip.PartySize>0 && trip.MigrantsCount==0 && trip.ReturnCargo.IsEmpty &&
                trip.DesiredBuyType==OverlandCargoType.None && trip.DesiredBuyAmount==0 &&
                goods.Pelts==0 && goods.Gold==0 && goods.Iron==0 && goods.TotalUnits<=ReliefCapacity &&
                (trip.Returning ? goods.IsEmpty : !goods.IsEmpty && trip.CargoRealmId>=0);
        }

        static bool ReadyToUnloadAid(EmpireWorld world,OverlandDispatch trip)
        {
            var from=world.CityByKey(trip.FromCityId);
            var to=world.CityByKey(trip.ToCityId);
            bool village=trip.FromSiteKey<0;
            var rural=village ? RuralSettlementSystem.ById(-trip.FromSiteKey) : null;
            if(from?.Realm?.Id==trip.CargoRealmId && to?.Realm==from.Realm &&
                !IsCityUnderAttack(world,from) && !IsCityUnderAttack(world,to) && (!village || rural!=null))
            {
                if(AidRoute(world,from,to,rural))return true;
                // The first frames after loading a save may not have
                // republished the regional graph yet. Hold the same cargo.
                if(!village && !RoadNetwork.RoadPlansComplete &&
                    RoadNetwork.PlanOf(from.Key<to.Key ? (from.Key,to.Key) : (to.Key,from.Key))==null)return false;
            }
            AbortForSiegeBlockade(world,trip);
            return false;
        }

        static void RefundAid(EmpireWorld world,OverlandDispatch trip)
        {
            int store=trip.FromStockCityId;
            var home=world.CityByKey(trip.FromCityId);
            if(home?.Alive!=true || home.Realm?.Id!=trip.CargoRealmId)
            {
                var substitute=world.RealmByKey(trip.CargoRealmId)?.Capital;
                if(substitute?.Alive==true){home=substitute;store=home.Id;}
            }
            else if(trip.FromSiteKey<0)
            {
                var rural=RuralSettlementSystem.ById(-trip.FromSiteKey);
                if(rural==null || !ProvincialEconomy.Active(world,rural) ||
                    RuralSettlementSystem.CityOf(rural)!=home)store=home.Id;
            }
            Deliver(world,store,home?.Id??trip.FromCityId,trip.CargoRealmId,trip.OutboundCargo);
        }
    }
}
