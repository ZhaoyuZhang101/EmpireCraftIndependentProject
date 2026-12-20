using System;

namespace Orbis.Flat
{
    // The schedule and batch ledger are functions of local solar time, lot identity
    // and the campaign's existing supplies. Inspecting a room must never spend, or
    // mint, world resources. The display ledger tracks batches on the shop floor.
    internal enum CityInteriorUse : byte
    {
        Residence, Mill, Bakery, Restaurant, Coffee, Forge, Weave, Carpentry,
        Factory, TeaHouse, Bazaar, Supermarket, Office, Academy, School,
        Apothecary, Hospital, Harbour, Station, Metro, Parcel, Construction,
        Granary, Civic, Palace, Pottery, Farm, Depot, Concert, Athletics, Observation,
        StoneYard, FishShop
    }

    internal enum CityInteriorRoutine : byte
    {
        Sleep, Rise, Wash, Cook, Breakfast, Depart, Work, Return, Dinner, Leisure
    }

    internal enum CityInteriorInput : byte { People, Grain, Produce, Wood, Iron, Pelts, Stone, Fish }

    internal readonly struct CityInteriorRecipe
    {
        internal readonly string Name, Job, Input, Prepare, Process, Finish, Output;
        internal readonly CityInteriorInput Commodity;
        internal readonly int Open, Close, Minutes, Cost, Yield;
        internal CityInteriorRecipe(string name,string job,CityInteriorInput commodity,string input,
            string prepare,string process,string finish,string output,int open,int close,int minutes=30,
            int cost=1,int yield=1)
        {
            Name=name; Job=job; Commodity=commodity; Input=input;
            Prepare=prepare; Process=process; Finish=finish; Output=output;
            Open=open; Close=close; Minutes=minutes; Cost=cost; Yield=yield;
        }
    }

    // Accounting invariants: Used <= Inbound, Shipped <= Made; in-process
    // material leaves the input rack once and is never counted as finished stock.
    internal readonly struct CityInteriorShift
    {
        internal readonly int Inbound, Used, Made, Shipped;
        internal readonly bool Open, Producing;
        internal readonly float Progress;
        internal int Awaiting => Made-Shipped;
        internal int Left => Inbound-Used;
        internal CityInteriorShift(int input,int used,int made,int shipped,bool open,bool producing,float progress)
        {
            Inbound=input; Used=used; Made=made; Shipped=shipped;
            Open=open; Producing=producing; Progress=progress;
        }
    }

    internal static class CityInteriorProgram
    {
        // Ordinary upper floors are homes or workplaces with no physical
        // feedstock. The remaining cases have warehouses, production areas
        // or an upstairs cafe that must get its own share of town inventory.
        internal static bool UpperSupplies(CityBuildingKind kind,CityLandmarkKind landmark) =>
            kind is CityBuildingKind.Warehouse or CityBuildingKind.Granary or CityBuildingKind.FarmGranary or CityBuildingKind.Factory ||
            landmark is CityLandmarkKind.Stadium or CityLandmarkKind.OperaHouse or
                CityLandmarkKind.CornerScreen or CityLandmarkKind.Observatory;

        static readonly CityInteriorInput[] inputs=RecipeInputs();
        static CityInteriorInput[] RecipeInputs()
        {
            var list=new CityInteriorInput[(int)CityInteriorUse.FishShop+1];
            for(int i=0;i<list.Length;i++)list[i]=Describe((CityInteriorUse)i).Commodity;
            return list;
        }
        internal static CityInteriorInput Input(CityInteriorUse use)=>inputs[(int)use];

        internal static CityInteriorUse Choose(CityBuildingKind kind,int era,uint key,int floor,
            CityLandmarkKind landmark=CityLandmarkKind.None,CountryTrade work=CountryTrade.None)
        {
            // The first rural workplace can fit in a small store when the
            // full-size workshop cannot. Keep its recorded trade, even when
            // the generic shell or the number of neighbouring houses changes.
            if(floor==1 && work!=CountryTrade.None)
            {
                switch(work)
                {
                    case CountryTrade.Grain:return CityInteriorUse.Granary;
                    case CountryTrade.Forest:return CityInteriorUse.Carpentry;
                    case CountryTrade.Mine:return CityInteriorUse.StoneYard;
                    case CountryTrade.Pasture:return CityInteriorUse.Farm;
                    case CountryTrade.Fish:return CityInteriorUse.FishShop;
                }
            }
            bool modern=era>=4;
            if(modern && landmark!=CityLandmarkKind.None)
            {
                switch(landmark)
                {
                    case CityLandmarkKind.DecoTower:
                        return floor==1?CityInteriorUse.Restaurant:CityInteriorUse.Office;
                    case CityLandmarkKind.OperaHouse:
                        return floor>2?CityInteriorUse.Coffee:CityInteriorUse.Concert;
                    case CityLandmarkKind.HelixTower when era>=5:
                        return floor==1?CityInteriorUse.Coffee:floor%17==0?CityInteriorUse.Observation:CityInteriorUse.Office;
                    case CityLandmarkKind.SkyBridge when era>=5:
                        return floor==1?CityInteriorUse.Coffee:CityInteriorUse.Office;
                    case CityLandmarkKind.ForestTower when era>=5:
                        return floor==1?CityInteriorUse.Bakery:CityInteriorUse.Residence;
                    case CityLandmarkKind.Stadium when era>=5:
                        return floor==1?CityInteriorUse.Athletics:floor==2?CityInteriorUse.Hospital:CityInteriorUse.Restaurant;
                    case CityLandmarkKind.Observatory when era>=5:
                        return floor==2?CityInteriorUse.Coffee:CityInteriorUse.Observation;
                    case CityLandmarkKind.CornerScreen when era>=5:
                        return floor<=2?CityInteriorUse.Supermarket:floor==3?CityInteriorUse.Restaurant:CityInteriorUse.Office;
                    case CityLandmarkKind.RailHall when era>=5:
                        return floor<=2?CityInteriorUse.Station:CityInteriorUse.Parcel;
                }
            }
            // Upper floors share the same stair core. Street-level shops,
            // schools and clinics need a public entrance, never a random roof.
            if (floor>1)
            {
                if (kind==CityBuildingKind.Highrise && modern)
                    return floor%4==1 ? CityInteriorUse.Residence : CityInteriorUse.Office;
                if (kind==CityBuildingKind.Factory && modern)
                    return floor%3==0 ? CityInteriorUse.Office : CityInteriorUse.Factory;
                if (kind==CityBuildingKind.Midrise && modern && key%8==0)
                    return CityInteriorUse.Hospital;
                if (kind==CityBuildingKind.Academy) return modern ? CityInteriorUse.School : CityInteriorUse.Academy;
                if (kind is CityBuildingKind.Hall or CityBuildingKind.TownCentre) return modern ? CityInteriorUse.Office : CityInteriorUse.Civic;
                if (kind is CityBuildingKind.Warehouse or CityBuildingKind.Granary or CityBuildingKind.FarmGranary) return CityInteriorUse.Depot;
                return CityInteriorUse.Residence;
            }
            return kind switch
            {
                CityBuildingKind.Hall or CityBuildingKind.TownCentre => CityInteriorUse.Civic,
                CityBuildingKind.Academy => modern ? CityInteriorUse.School : CityInteriorUse.Academy,
                CityBuildingKind.Palace => CityInteriorUse.Palace,
                CityBuildingKind.FishingDock or CityBuildingKind.FishingBoat or CityBuildingKind.NavalDockyard => CityInteriorUse.Harbour,
                CityBuildingKind.FarmGranary => CityInteriorUse.Mill,
                CityBuildingKind.Granary => key%2==0 ? CityInteriorUse.Granary : CityInteriorUse.Mill,
                CityBuildingKind.Market or CityBuildingKind.TradeMarket or CityBuildingKind.Store =>
                    (key%6) switch
                    {
                        0 => CityInteriorUse.Bakery, 1 => CityInteriorUse.Restaurant,
                        2 => modern ? CityInteriorUse.Coffee : CityInteriorUse.TeaHouse,
                        3 => modern ? CityInteriorUse.Supermarket : CityInteriorUse.Bazaar,
                        4 => modern ? CityInteriorUse.Parcel : CityInteriorUse.Apothecary,
                        _ => CityInteriorUse.Bazaar
                    },
                CityBuildingKind.Workshop or CityBuildingKind.Factory when modern => CityInteriorUse.Factory,
                CityBuildingKind.Workshop or CityBuildingKind.Factory => (key%5) switch
                {
                    0 => CityInteriorUse.Carpentry, 1 => CityInteriorUse.Weave,
                    2 => CityInteriorUse.Pottery, 3 => CityInteriorUse.Mill, _ => CityInteriorUse.Forge
                },
                CityBuildingKind.TimberYard => CityInteriorUse.Carpentry,
                CityBuildingKind.IronMine or CityBuildingKind.SiegeFoundry => CityInteriorUse.Forge,
                CityBuildingKind.Quarry or CityBuildingKind.Kiln => CityInteriorUse.Pottery,
                CityBuildingKind.Pen => CityInteriorUse.Farm,
                CityBuildingKind.Hearth => CityInteriorUse.Restaurant,
                CityBuildingKind.Eatery => key%2==0 ? CityInteriorUse.Restaurant :
                    modern ? CityInteriorUse.Coffee : CityInteriorUse.TeaHouse,
                CityBuildingKind.Warehouse when modern => key%2==0 ? CityInteriorUse.Parcel : CityInteriorUse.Depot,
                CityBuildingKind.Warehouse or CityBuildingKind.Airbase or CityBuildingKind.GoldMine => CityInteriorUse.Depot,
                CityBuildingKind.Rowhouse when key%3==0 => modern ? CityInteriorUse.Coffee : CityInteriorUse.TeaHouse,
                CityBuildingKind.Rowhouse when modern => (key%17) switch
                {
                    0 => CityInteriorUse.Hospital, 1 => CityInteriorUse.School, 2 => CityInteriorUse.Office,
                    3 => CityInteriorUse.Supermarket, 4 => CityInteriorUse.Restaurant,
                    5 => CityInteriorUse.Bakery, _ => CityInteriorUse.Residence
                },
                CityBuildingKind.Rowhouse when key%5==0 => CityInteriorUse.Bakery,
                CityBuildingKind.Midrise when modern => (key%8) switch
                {
                    0 => CityInteriorUse.Hospital, 1 => CityInteriorUse.School,
                    2 => CityInteriorUse.Supermarket, 3 => CityInteriorUse.Restaurant,
                    4 => CityInteriorUse.Coffee, _ => CityInteriorUse.Residence
                },
                CityBuildingKind.Highrise when modern => (key%5) switch
                {
                    0 when era>=5 => CityInteriorUse.Metro,
                    1 => CityInteriorUse.Station, 2 => CityInteriorUse.Supermarket,
                    _ => CityInteriorUse.Office
                },
                CityBuildingKind.Barracks or CityBuildingKind.ArcheryRange or CityBuildingKind.Watchtower => CityInteriorUse.Civic,
                CityBuildingKind.StableFactory => CityInteriorUse.Farm,
                _ => CityInteriorUse.Residence
            };
        }

        // All minutes are local. Inter-house variation is stable across floors,
        // path rebuilds and reloads, with a full 24 h wrap at the ends of the day.
        internal static CityInteriorRoutine Day(int minute,uint key)
        {
            int t=((minute-(int)(key%37)+18)%1440+1440)%1440;
            if (t<335 || t>=1310+(int)((key>>5)%67)) return CityInteriorRoutine.Sleep;
            if (t<352) return CityInteriorRoutine.Rise;
            if (t<375) return CityInteriorRoutine.Wash;
            if (t<415) return CityInteriorRoutine.Cook;
            if (t<451) return CityInteriorRoutine.Breakfast;
            if (t<481) return CityInteriorRoutine.Depart;
            if (t<1050) return CityInteriorRoutine.Work;
            if (t<1080) return CityInteriorRoutine.Return;
            if (t<1125) return CityInteriorRoutine.Cook;
            return t<1175 ? CityInteriorRoutine.Dinner : CityInteriorRoutine.Leisure;
        }

        internal static int Share(int units,int rank,int count)
        {
            if (units<=0 || count<1 || (uint)rank>=(uint)count) return 0;
            return units/count+(rank<units%count ? 1 : 0);
        }

        static int Limit(long value) => value<0 ? 0 : (int)Math.Min(int.MaxValue,value);
        internal static int Available(CityInteriorInput material,TownCargo cargo,int people) => material switch
        {
            CityInteriorInput.Grain => cargo.Grain,
            CityInteriorInput.Produce => Limit((long)cargo.Fruit+cargo.Meat),
            CityInteriorInput.Wood => cargo.Wood,
            CityInteriorInput.Iron => cargo.Iron,
            CityInteriorInput.Pelts => cargo.Pelts,
            CityInteriorInput.Stone => cargo.Stone,
            CityInteriorInput.Fish => cargo.Fish,
            _ => people
        };

        // Private meals come from the same ration-satisfaction figure used by
        // the household simulation. These are serving equivalents, never extra
        // goods placed in the public warehouse. Keep the two budgets disjoint.
        internal static int MealBudget(CityInteriorUse use,int population,int satisfaction)
        {
            int served=Limit((long)population*Math.Max(0,Math.Min(100,satisfaction))/100);
            int grain=served/3;
            return use switch
            {
                CityInteriorUse.Bakery=>grain,
                CityInteriorUse.Bazaar or CityInteriorUse.Coffee or CityInteriorUse.Restaurant or CityInteriorUse.Supermarket=>served-grain,
                _=>0
            };
        }

        internal static CityInteriorShift Sample(CityInteriorUse use,int minute,uint key,TownCargo cargo,int people,int rank,int count)
        {
            var recipe=Describe(use);
            int t=(minute%1440+1440)%1440;
            bool open=t>=recipe.Open && t<recipe.Close && people>0;
            // A pantry with only meat cannot supply the coffee machine.
            int input=Share(use==CityInteriorUse.Coffee ? cargo.Fruit : Available(recipe.Commodity,cargo,people),rank,count);
            int duration=recipe.Close-recipe.Open;
            int capacity=people<=0 ? 0 : Math.Min(duration/recipe.Minutes,input/recipe.Cost);
            if (capacity<=0) return new CityInteriorShift(input,0,0,0,open,false,0);
            // Spread sparse supply across the shift. A single load takes the
            // morning to prepare instead of being exhausted on the first tick.
            double elapsed=Math.Min(duration,Math.Max(0,t-recipe.Open));
            double batches=capacity*elapsed/duration;
            int complete=(int)Math.Floor(batches);
            float phase=(float)(batches-complete);
            bool active=open && complete<capacity;
            int withdrawn=(complete+(active && phase>=.16f ? 1 : 0))*recipe.Cost;
            int made=complete*recipe.Yield;
            int pickup=2+(int)(key%3);
            int shipped=t>=recipe.Close ? made : complete/pickup*pickup*recipe.Yield;
            return new CityInteriorShift(input,withdrawn,made,shipped,open,active,phase);
        }

        // Only interpolate within the current paid batch. Crossing a minute
        // boundary (or seeking the calendar) always uses the ledger again.
        internal static float BatchProgress(CityInteriorRecipe recipe,CityInteriorShift shift,float fraction)
        {
            if(!shift.Producing)return shift.Progress;
            int duration=recipe.Close-recipe.Open;
            int units=Math.Min(duration/recipe.Minutes,shift.Inbound/recipe.Cost);
            return Math.Min(1,shift.Progress+Math.Clamp(fraction,0f,1f)*units/duration);
        }

        internal static CityInteriorRecipe Describe(CityInteriorUse use) => use switch
        {
            CityInteriorUse.Mill => new("谷物磨坊","磨工",CityInteriorInput.Grain,"麦袋","扛麦入斗","碾磨筛粉","封袋码放","面粉",330,1080,28,1,2),
            CityInteriorUse.Bakery => new("面包坊","面点师",CityInteriorInput.Grain,"谷物面粉","称粉揉面","烘烤面包","出炉装篮","面包",300,1170,30,1,4),
            CityInteriorUse.Restaurant => new("食肆","厨师",CityInteriorInput.Produce,"生鲜","洗切配菜","翻炒烹煮","装盘送餐","餐食",375,1275,20,1,3),
            CityInteriorUse.Coffee => new("街角咖啡厅","咖啡师",CityInteriorInput.Produce,"饮材","研磨萃取","温奶调饮","递杯封袋","饮品",390,1260,12,1,2),
            CityInteriorUse.Forge => new("铁匠铺","铁匠",CityInteriorInput.Iron,"铁料","鼓风加热","锤锻成形","淬火冷却","农具",360,1080,45),
            CityInteriorUse.Weave => new("织造坊","织工",CityInteriorInput.Pelts,"毛皮纤维","理线整经","投梭织造","量裁卷布","织物",360,1140,45),
            CityInteriorUse.Carpentry => new("木作坊","木匠",CityInteriorInput.Wood,"原木","选料划线","刨削拼接","打磨装配","木器",360,1080,36),
            CityInteriorUse.Factory => new("装配车间","装配工",CityInteriorInput.Iron,"金属坯","上料输送","机械臂焊接","叉车装货","组件",360,1320,24,1,3),
            CityInteriorUse.TeaHouse => new("茶楼","堂倌",CityInteriorInput.People,"茶客","迎客落座","端茶说书","归置碗盏","招待",420,1300,25),
            CityInteriorUse.Bazaar => new("沿街集市","摊商",CityInteriorInput.Produce,"生鲜","开棚理货","过秤议价","装篮交货","果篮",330,1120,20),
            CityInteriorUse.Supermarket => new("商场超市","理货员",CityInteriorInput.Produce,"生鲜","推车补货","分拣陈列","扫码结账","购物袋",390,1350,15),
            CityInteriorUse.Office => new("商务写字楼","文员",CityInteriorInput.People,"来访人次","核验资料","录入会商","交付文书","办结",480,1170,35),
            CityInteriorUse.Academy => new("书院","夫子",CityInteriorInput.People,"学子","研墨温书","讲经论学","批阅习作","课业",390,1035,40),
            CityInteriorUse.School => new("学校","教师",CityInteriorInput.People,"学生","晨读备课","板书授课","课间运动","课次",450,1035,45),
            CityInteriorUse.Apothecary => new("医馆","医师",CityInteriorInput.People,"求诊人次","诊脉问症","称药研磨","煎药分发","诊毕",360,1170,30),
            CityInteriorUse.Hospital => new("综合医院","医师",CityInteriorInput.People,"就诊人次","急诊接车","推床查房","分诊交班","诊毕",0,1440,20),
            CityInteriorUse.Harbour => new("鱼市码头","码头工",CityInteriorInput.Fish,"鲜鱼","缆船收筐","称重分装","挑货离岸","鱼箱",270,1080,30),
            CityInteriorUse.FishShop => new("鱼货铺","鱼贩",CityInteriorInput.Fish,"鱼筐","验鲜分拣","过秤抹盐","封箱装运","鱼箱",270,1050,26),
            CityInteriorUse.StoneYard => new("石作坊","石匠",CityInteriorInput.Stone,"原石","量尺划线","凿面整形","验方码垛","料石",360,1080,45),
            CityInteriorUse.Station => new("铁路客站","站务员",CityInteriorInput.People,"旅客","候车检票","列车进站","引导换乘","乘车人次",300,1380,15),
            CityInteriorUse.Metro => new("轨交换乘厅","站务员",CityInteriorInput.People,"旅客","闸机验票","列车停靠","引导换乘","乘车人次",300,1440,8),
            CityInteriorUse.Parcel => new("快递分拨站","分拣员",CityInteriorInput.People,"寄件人次","收件称重","扫码分拣","装车派送","快件",360,1290,15),
            CityInteriorUse.Construction => new("施工现场","建筑工",CityInteriorInput.Stone,"石料","搬料上架","砌筑加固","收面验收","砌体",360,1080,30),
            CityInteriorUse.Granary => new("粮仓","仓吏",CityInteriorInput.Grain,"谷物","验粮过秤","归垛通风","清点签收","入库",330,1080,30),
            CityInteriorUse.Civic => new("议事厅","主事",CityInteriorInput.People,"来访人次","接待登记","商议公事","记录归档","办结",420,1080,35),
            CityInteriorUse.Palace => new("宫殿","君主",CityInteriorInput.People,"来访人次","朝会列班","接见来访者","议毕退朝","觐见",360,1080,60),
            CityInteriorUse.Pottery => new("陶作窑坊","陶工",CityInteriorInput.Stone,"矿物料","筛料和泥","拉坯上釉","烧成出窑","陶器",330,1080,75,1,2),
            CityInteriorUse.Farm => new("畜棚","饲养员",CityInteriorInput.Grain,"谷物","备料","投喂","清洗槽具","饲喂",300,1110,45),
            CityInteriorUse.Depot => new("中转仓库","搬运工",CityInteriorInput.Wood,"原木","卸车验货","分级堆码","配货出库","料箱",360,1140,30),
            CityInteriorUse.Concert => new("演奏厅","乐团指挥",CityInteriorInput.People,"听众","乐手调音","合奏演出","谢幕离席","观演人次",585,1335,75,12,12),
            CityInteriorUse.Athletics => new("训练馆","教练",CityInteriorInput.People,"学员","热身运球","投篮配合","记录成绩","训练人次",345,1350,35,3,3),
            CityInteriorUse.Observation => new("观景台","讲解员",CityInteriorInput.People,"到访者","讲解方位","观景导览","引导离场","参观人次",510,1330,20,4,4),
            _ => new("民居","住户",CityInteriorInput.People,"家人","整理屋舍","准备餐食","照料家人","起居",0,1440,60)
        };
    }
}
