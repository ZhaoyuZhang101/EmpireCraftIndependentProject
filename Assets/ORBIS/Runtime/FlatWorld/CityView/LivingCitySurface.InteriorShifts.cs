using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        CityInteriorUse interiorUse;
        CityInteriorRecipe interiorRecipe;
        CityInteriorRoutine routine;
        CityInteriorShift interiorShift;
        string interiorCaption="", interiorStatus="", interiorProcess="";
        string supplySource="", lastSource="";
        internal string InteriorStockSource => supplySource;
        int supplyRank, supplyCount, lastMinute=-1, lastUse=-1, lastMade=-1, lastInput=-1;
        int priorReceipt, priorDispatch, priorShipped;
        bool priorOpen, priorProducing, priorSuspension;

#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
        internal int InteriorMinuteOverride = -1;
#endif

        uint RoomKey(CityBuilding b) => CityLandmarkPlanner.DoorKey(plan.City.Site.Seed,b.Centre);

        // Village trading posts and adapted high-street shops retain their jobs.
        bool RaisedStore(CityBuilding b)=>b.Kind==CityBuildingKind.Store && b.VillageWork==CountryTrade.None &&
            b.Facility==null && !site.Village && !IsSkyline(b);

        int BuildingEra(CityBuilding b)
        {
            if(b.VillageWork!=CountryTrade.None)return Math.Max(plan.Era,b.RuralEra);
            if(RaisedStore(b))return 0;
            if(b.Kind is CityBuildingKind.Hut or CityBuildingKind.Longhouse or CityBuildingKind.Hearth or CityBuildingKind.Kiln)return 0;
            // A founding round lodge keeps the communal hearth even when
            // the surrounding streets have been rebuilt as modern housing.
            if(b.Kind==CityBuildingKind.House && b.Facility!=null && TownArchitecture.CottageSection(family,0).Sides>0)return 0;
            if(StreetHouse(b))return HouseEra(b);
            return plan.Era;
        }

        CityInteriorUse ProgramOf(CityBuilding b,int floor,bool includeContract=true)
        {
            if (IsSiteWork(b)) return CityInteriorUse.Construction;
            if(floor==1 && RaisedStore(b))return CityInteriorUse.Granary;
            int era=BuildingEra(b);
            if(b.Infill && b.Kind==CityBuildingKind.Eatery)
                return CityAmenities.Variant(b)==0 ? CityInteriorUse.Restaurant :
                    plan.Era>=4 ? CityInteriorUse.Coffee : CityInteriorUse.TeaHouse;
            if(CityAmenities.Residents(b)>0)
            {
                if(floor!=1 || !CityAmenities.GroundShop(b))return CityInteriorUse.Residence;
                return (RoomKey(b)%4) switch
                {
                    0=>CityInteriorUse.Bakery,1=>CityInteriorUse.Restaurant,
                    2=>era>=4?CityInteriorUse.Supermarket:CityInteriorUse.Bazaar,
                    _=>era>=4?CityInteriorUse.Coffee:CityInteriorUse.TeaHouse
                };
            }
            if(floor==1 && MetroAnnex(b))return CityInteriorUse.Metro;
            if(floor==1 && includeContract && b==joinery && b==RepairJoinery)return CityInteriorUse.Carpentry;
            // Existing shops keep their business and families upstairs after
            // a rooftop extension, including a sign on a corner facade.
            var role=CityLandmarkPlanner.AdaptedShop(b)?CityLandmarkKind.None:b.Landmark;
            var use=CityInteriorProgram.Choose(b.Kind,era,RoomKey(b),floor,role,b.VillageWork);
            if(b.Landmark==CityLandmarkKind.SkyBridge && plan.Era>=5)
            {
                int linked=Math.Min(b.Storeys-5-Math.Max(1,b.Storeys/10),(int)(b.Storeys*.614f))+3;
                if(floor==linked || floor==linked+1)use=CityInteriorUse.Observation;
            }
            if (use is CityInteriorUse.Station or CityInteriorUse.Metro)
            {
                // The mapped entrance wins above. An unrelated tower beside
                // the intercity railway is never a second subway entrance.
                if(use==CityInteriorUse.Metro && plan.City.Chronicle.Transit.Count>0)
                    return CityInteriorUse.Office;
                // A concourse has to connect to an actual transit node.
                if (plan.City.Station is not CityPoint terminal || (b.Centre-terminal).Length>185)
                    return CityInteriorUse.Office;
            }
            return use;
        }

        readonly Dictionary<(CityBuilding,int),(CityInteriorInput material,int rank)> supplyIndex=new();
        readonly int[] businessCounts=new int[(int)CityInteriorInput.Fish+1];

        void ClearBusinesses()
        {
            provisionSurvey=false;
            provisionMill=provisionOven=provisionKitchen=provisionTeahouse=null;
            supplyIndex.Clear();
            ClearFlourRoutes();
            Array.Clear(businessCounts,0,businessCounts.Length);
        }

        void IndexBusinesses()
        {
            // Survey order is deterministic and includes upper floors. This
            // table is built once per published plan, lazily on first trade,
            // rather than scanning a metropolis on every room or floor click.
            ClearBusinesses();
            foreach(var lot in plan.Layout.Lots)
            foreach(var shop in lot.Buildings)
            {
                if(!HasInterior(shop))continue;
                int end=CityInteriorProgram.UpperSupplies(shop.Kind,shop.Landmark)?FloorCount(shop):1;
                for(int floor=1;floor<=end;floor++)
                {
                    // A temporary workbench is paid for by the repair bill.
                    // Never let it change shares of the shops' private stock.
                    var role=ProgramOf(shop,floor,false);
                    if(floor==1 && role==CityInteriorUse.TeaHouse && provisionTeahouse==null)
                        provisionTeahouse=shop;
                    var raw=CityInteriorProgram.Input(role);
                    if(raw==CityInteriorInput.People)continue;
                    if(!supplyIndex.TryAdd((shop,floor),(raw,businessCounts[(int)raw])))continue;
                    businessCounts[(int)raw]++;
                    if(floor==1 && role==CityInteriorUse.Mill)mills.Add(shop);
                    if(floor==1 && role==CityInteriorUse.Bakery)ovens.Add(shop);
                    if(floor==1 && role==CityInteriorUse.Restaurant && provisionKitchen==null)provisionKitchen=shop;
                }
            }
        }

        void BeginShift(CityBuilding b)
        {
            interiorUse=ProgramOf(b,roomLevel);
            interiorRecipe=CityInteriorProgram.Describe(interiorUse);
            string venue=b.Landmark switch
            {
                CityLandmarkKind.DecoTower=>"退台大厦",CityLandmarkKind.HelixTower=>"螺旋大厦",
                CityLandmarkKind.SkyBridge=>"连廊双塔",CityLandmarkKind.ForestTower=>"垂直森林",
                CityLandmarkKind.OperaHouse=>"歌剧院",CityLandmarkKind.Stadium=>"体育场",
                CityLandmarkKind.Observatory=>"电视塔",CityLandmarkKind.CornerScreen=>"巨幕商场",
                CityLandmarkKind.RailHall=>"铁路枢纽",_=>null
            };
            interiorCaption=venue==null?interiorRecipe.Name:venue+" · "+interiorRecipe.Name;
            if(interiorUse==CityInteriorUse.Residence)interiorCaption=HomeTitle(b);
            lastMinute=-1;
            supplyRank=0;
            supplyCount=1;
            if(interiorRecipe.Commodity!=CityInteriorInput.People &&
                (roomLevel!=1 || b!=RepairJoinery || ProgramOf(b,1,false)==CityInteriorUse.Carpentry))
            {
                var key=(b,roomLevel);
                if(!supplyIndex.TryGetValue(key,out var slot) || slot.material!=interiorRecipe.Commodity)
                {
                    IndexBusinesses();
                    supplyIndex.TryGetValue(key,out slot);
                }
                if(slot.material==interiorRecipe.Commodity)
                {
                    supplyRank=slot.rank;
                    supplyCount=businessCounts[(int)slot.material];
                }
            }
            AdvanceShift();
        }

        int LocalMinute() => Mathf.FloorToInt(SolarMinute());

        float SolarMinute()
        {
#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
            if(InteriorMinuteOverride>=0) return InteriorMinuteOverride%1440;
#endif
            if(Town==null || site==null) return 720;
            double day=Town.GameDay+site.Location.Longitude/(2*Math.PI);
            return Mathf.Min(1439.9998f,(float)(1440*(day-Math.Floor(day))));
        }

        static int Goods(Dictionary<string,float> ledger,string resource)
        {
            if (ledger==null || !ledger.TryGetValue(resource,out float volume) || !(volume>=1))return 0;
            return (int)Math.Min(1000000f,volume);
        }

        TownCargo ShopStock(CityInteriorUse use,int rank,int count,int population,out string accountSource)
        {
            // Read both existing ORBIS accounts. Never allocate a stockpile or
            // a PopulationData record as a side effect of selecting a floor.
            var world=Town?.WorkWorld ?? site.City?.World?.Map;
            var source=CityInteriorProgram.Input(use);
            accountSource="城仓";
            int city=OverlandEconomyDirector.StockIdForSite(site.Key,site.Village);
            if(world!=null && FlatHarvestResources.TryGetExisting(world,out var stock) &&
               stock.Cities.TryGetValue(city,out var s))
            {
                var raw=new TownCargo { Wood=s.Wood,Grain=s.Grain,Fruit=s.Fruit,
                    Meat=use==CityInteriorUse.Coffee?0:s.Meat, Pelts=s.Pelts,Fish=s.Fish,Stone=s.Stone,Gold=s.Gold,Iron=s.Iron };
                if(CityInteriorProgram.Share(CityInteriorProgram.Available(source,raw,population),rank,count)>0)
                    return raw;
            }
            if(site.City==null || world==null || Town?.UnderSiegeBlockade==true)return default;
            var account=site.City.GetOrCreate(true)?.population;
            if(!site.Village && account!=null)
            {
                var ledger=account.goods_made_acc ?? account.goods_made;
                var market=new TownCargo
                {
                    Wood=Goods(ledger,"wood"), Grain=Goods(ledger,"wheat")+Goods(ledger,"grain"),
                    Iron=Goods(ledger,"iron"), Stone=Goods(ledger,"stone"),
                    Fruit=Goods(ledger,"berries")+Goods(ledger,"fruit"),
                    Meat=use==CityInteriorUse.Coffee?0:Goods(ledger,"meat"), Pelts=Goods(ledger,"leather"), Fish=Goods(ledger,"fish")
                };
                if(CityInteriorProgram.Share(CityInteriorProgram.Available(source,market,population),rank,count)>0)
                {
                    accountSource="市集产出";
                    return market;
                }
            }
            if(source is not (CityInteriorInput.Grain or CityInteriorInput.Produce))return default;
            int budget=CityInteriorProgram.MealBudget(use,population,PersonalVitals.FoodPercent(site.City));
            if (budget<=0)return default;
            accountSource="民食折算";
            return source==CityInteriorInput.Grain ? new TownCargo{Grain=budget} : new TownCargo{Fruit=budget};
        }

        void AdvanceShift()
        {
            InteriorMinute=LocalMinute();
            routine=CityInteriorProgram.Day(InteriorMinute,interiorKey);
            int population=(int)Math.Min(int.MaxValue,Math.Max(0.0,site.Population));
            supplySource="";
            ServingOrder=false;
            makingFrames=false;
            if(interiorUse is CityInteriorUse.Station or CityInteriorUse.Metro)
            {
                AdvanceConcourse(population);
                return;
            }
            if(!ReadJoinery() && !ReadProvision())
            {
                var supplies=interiorRecipe.Commodity==CityInteriorInput.People ? default :
                    ShopStock(interiorUse,supplyRank,supplyCount,population,out supplySource);
                if(!ReceiveFlour(supplies,population,out interiorShift))
                    interiorShift=CityInteriorProgram.Sample(interiorUse,InteriorMinute,interiorKey,supplies,population,supplyRank,supplyCount);
            }
            bool suspended=ServingOrder && Town.ProvisionPaused;
            if(lastMinute==InteriorMinute && lastUse==interiorShift.Used && lastMade==interiorShift.Made &&
                lastInput==interiorShift.Inbound && lastSource==supplySource &&
                priorShipped==interiorShift.Shipped && priorOpen==interiorShift.Open &&
                priorProducing==interiorShift.Producing && priorSuspension==suspended &&
                priorReceipt==InteriorFlour.Received && priorDispatch==InteriorFlour.Dispatched)return;
            priorOpen=interiorShift.Open;priorShipped=interiorShift.Shipped;
            priorProducing=interiorShift.Producing;priorSuspension=suspended;
            priorReceipt=InteriorFlour.Received;priorDispatch=InteriorFlour.Dispatched;
            lastSource=supplySource;
            lastMinute=InteriorMinute; lastUse=interiorShift.Used; lastMade=interiorShift.Made; lastInput=interiorShift.Inbound;
            string time=$"{InteriorMinute/60:00}:{InteriorMinute%60:00}";
            if(MakingFrames){ShowJoinery(time);return;}
            if (interiorUse==CityInteriorUse.Residence)
            {
                interiorStatus=time+" · "+RoutineText(routine);
                interiorProcess=routine switch
                {
                    CityInteriorRoutine.Sleep=>roomEra<=1?"卧铺 · 熄灯":"卧室 · 熄灯",
                    CityInteriorRoutine.Rise or CityInteriorRoutine.Wash=>roomEra<=1?"铺席 → 水盆":"卧室 → 盥洗台",
                    CityInteriorRoutine.Cook=>roomEra==0?"火塘 · 陶釜煮食":roomEra==1?"陶灶 · 煮粥":roomEra==4?"铸铁炉 · 烹饪":roomEra>=5?"厨房 · 灶台备餐":"厨房 · 生火备餐",
                    CityInteriorRoutine.Breakfast or CityInteriorRoutine.Dinner=>roomEra==0?"火塘边 · 分食":"堂屋 · 围桌用餐",
                    CityInteriorRoutine.Depart or CityInteriorRoutine.Return=>"玄关 · 通勤",
                    CityInteriorRoutine.Work=>"家人外出 · 留守者料理家务",
                    _=>roomEra switch {0=>"火塘 · 围坐闲谈",1=>"灯下 · 木机织布",4=>"起居室 · 听收音机",5=>"客厅 · 看电视与交谈",_=>"书斋 · 品茶读书"}
                };
                return;
            }
            var recipe=CurrentRecipe;
            var shift=interiorShift;
            string task=ServingOrder && !shift.Producing && (shift.Open || suspended) ? OrderTask() :
                !shift.Open ? "歇业" : !shift.Producing ? "待料 · 检修设备" :
                shift.Progress<.26f ? recipe.Prepare : shift.Progress<.76f ? recipe.Process : recipe.Finish;
            interiorStatus=time+" · "+recipe.Job+" · "+task;
            interiorProcess=(supplySource.Length==0?"":supplySource+" · ")+recipe.Input+" "+shift.Used+"/"+shift.Inbound+" → "+recipe.Output+" "+shift.Made+
                (shift.Awaiting>0 ? " · 待取 "+shift.Awaiting : shift.Shipped>0 ? " · 已交 "+shift.Shipped : "");
            if(InteriorFlour.Minutes>0)
                interiorProcess+=(InteriorFlour.Metres>0?" · 磨坊 "+InteriorFlour.Metres+" 米":" · 城仓调拨")+" · 到粉 "+InteriorFlour.Received+
                    (InteriorFlour.InTransit>0?" · 途中 "+InteriorFlour.InTransit:"");
        }

        static string RoutineText(CityInteriorRoutine r) => r switch
        {
            CityInteriorRoutine.Rise=>"起床整理床铺", CityInteriorRoutine.Wash=>"晨起洗漱",
            CityInteriorRoutine.Cook=>"准备早饭", CityInteriorRoutine.Breakfast=>"早餐",
            CityInteriorRoutine.Depart=>"出门上工", CityInteriorRoutine.Work=>"日间作息",
            CityInteriorRoutine.Return=>"傍晚归家", CityInteriorRoutine.Dinner=>"晚餐",
            CityInteriorRoutine.Leisure=>"晚间休憩", _=>"就寝"
        };
    }
}
