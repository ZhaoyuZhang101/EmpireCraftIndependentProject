using UnityEngine;
using Drive=Orbis.Flat.CityInteriorMotion.MillDrive;
using Emergency=Orbis.Flat.CityInteriorMotion.Emergency;
using Clinic=Orbis.Flat.CityInteriorMotion.Clinic;
using Loom=Orbis.Flat.CityInteriorMotion.Loom;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        int HouseholdMinute => (InteriorMinute-(int)(interiorKey%37)+1458)%1440;
        float RoomBeat => Mathf.Repeat(streetTime*.08333333f,1f);
        float FoodRun => Mathf.Repeat(streetTime*.05555556f,1f);
        float DispatchRun => Mathf.Repeat(streetTime*.0625f,1f);
        float MedicalRun => Mathf.Repeat(streetTime/36f,1f);
        float SchoolRun => Mathf.Repeat(streetTime*.03333333f,1f);
        float TrolleyRun => Mathf.Repeat(streetTime/13f,1f);
        float BatchProgress => CityInteriorProgram.BatchProgress(interiorRecipe,interiorShift,SolarMinute()-InteriorMinute);
        bool ConcourseArrival() => concourse.Active && concourse.Travel<CityStreetRail.HalfTrain+3.7f;
        static float Ease(float start,float end,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,t));
        static float Bounce(float t) => .5f-.5f*Mathf.Cos(2*Mathf.PI*t);

        // Only the floor plan stretches. The pillow to toe measurement stays
        // in metres, just like the Han skin and the quilt.
        float SleeperFoot => 3.211f-1.532f/RoomScale.z;
        float DiningX=>CityInteriorArt.DiningX(doorX);
        float StudyOffset=>CityInteriorArt.StudyShift(doorX);

        Chore AcrossThreshold()
        {
            bool leave=routine==CityInteriorRoutine.Depart;
            float t=leave ? Mathf.InverseLerp(451,480,HouseholdMinute) : Mathf.InverseLerp(1079,1050,HouseholdMinute);
            return new(doorX,Mathf.Lerp(-.84f,-4.883f,t),leave?180:0,LabourCycle.None,
                leave ? "玄关 · 出门通勤" : "玄关 · 下班回家",.012f,true);
        }

        Chore HouseholdTask(int i)
        {
            if(HearthHome)return HearthTask(i);
            float side=i==0 ? -1 : 1;
            bool commuter=i==1 || staffCount<2;
            switch(routine)
            {
                case CityInteriorRoutine.Sleep:
                    return new(2.51f+(staffCount>1?side*.38f:0),SleeperFoot,0,LabourCycle.Rest,"卧室 · 就寝",roomEra==1?.66f:.856f);
                case CityInteriorRoutine.Rise:
                    return new(1.39f+i*1.47f,.896f,0,LabourCycle.Sort,"卧室 · 整理床铺");
                case CityInteriorRoutine.Wash:
                    if(i==1)return new(-3.094f,PrepStand,180,LabourCycle.Sort,"厨房 · 备菜");
                    return new(-1.599f,BasinStand,0,LabourCycle.Wash,"盥洗台 · 洗漱");
                case CityInteriorRoutine.Cook:
                    if(i==1)return new(-3.094f,PrepStand,180,LabourCycle.Knead,"厨房 · 揉面");
                    return new(-3.481f,3.161f-Mathf.Max(.74f/RoomScale.z,.545f+.19f/RoomScale.z),0,LabourCycle.Cook,"厨房 · 掌勺");
                case CityInteriorRoutine.Breakfast:
                case CityInteriorRoutine.Dinner:
                    return new(DiningX+side*.534f,-3.296f,0,LabourCycle.SitMeal,
                        routine==CityInteriorRoutine.Breakfast?"堂屋 · 用早餐":"堂屋 · 用晚餐");
                case CityInteriorRoutine.Depart:
                case CityInteriorRoutine.Return:
                    if (commuter)return AcrossThreshold();
                    return new(DiningX+.585f,-1.625f,180,LabourCycle.Sort,"堂屋 · 收拾餐具");
                case CityInteriorRoutine.Work:
                    if (HouseholdMinute<710) return new(-1.52f,BasinStand,0,LabourCycle.Wash,"盥洗台 · 清洗餐具");
                    if (HouseholdMinute<843) return new(-3.094f,PrepStand,180,LabourCycle.Knead,"厨房 · 备面");
                    return new(DiningX+.534f,-3.296f,0,roomEra==1?LabourCycle.SitRest:LabourCycle.SitWrite,
                        roomEra==1?"堂屋 · 歇息":"堂屋 · 整理账本");
                default:
                    if (roomEra>=5)
                        return new(1.59f+StudyOffset,-1.884f+side*.405f,90,LabourCycle.SitRest,"客厅 · 看电视",.135f);
                    if(i==1)return new(DiningX+.534f,-3.296f,0,LabourCycle.SitMeal,"堂屋 · 品茶");
                    if(roomEra==1)return new(3.453f,-.61f-Loom.Reach/RoomScale.z,0,LabourCycle.BeatWeft,"木机 · 织布");
                    return new(2.493f+StudyOffset,-3.34f,0,roomEra==4?LabourCycle.SitRest:LabourCycle.SitRead,
                        roomEra==4?"起居室 · 听收音机":"书斋 · 挑灯读书");
            }
        }

        float PrepStand=>.55f+Mathf.Max(.593f/RoomScale.z,.346f+.194f/RoomScale.z);
        float BasinStand=>3.242f-Mathf.Max(.608f/RoomScale.z,.425f+.189f/RoomScale.z);

        internal static float DrawerPull(float time)
        {
            const LabourCycle action=LabourCycle.OpenDrawer;
            LabourPose.Grip(action,LabourPose.Playback(action,time),out var hand,out _);
            return Mathf.Clamp(.557f-hand.z,0,Clinic.Pull);
        }

        // Reach the back of the long grinding table via its open east
        // end. An early clock change can also reverse the walk mid-aisle.
        internal static Vector3 ClinicAisle(Vector3 at,Vector3 target,float width,float depth)
        {
            float x=.64f+.37f/width,z=1.254f+.324f/depth;
            if(at.x<x-.03f && target.x>x && target.z<z ||
               target.x<x-.03f && at.x>x && at.z<z-.03f)
                return new Vector3(x,target.y,z);
            return target;
        }

        Chore ApothecaryTask(int i)
        {
            // Brief consultation, drawers, grinding and decoction advance
            // with the same appointment as the municipal patient ledger.
            float phase=BatchProgress,width=Mathf.Max(.48f,RoomScale.x),depth=Mathf.Max(.51f,RoomScale.z);
            float x=Clinic.PositionX(width);
            bool examining=phase<.26f && staffCount>=2;
            if(i==1)return new(x,Clinic.PatientZ(depth),0,examining?LabourCycle.SitPulse:LabourCycle.SitRest,
                examining?"伸腕候脉":phase<.76f?"候药":"听取医嘱");
            if(i==2 || phase>=.76f && staffCount<3)
                return new(3.027f,2.598f-.304f/depth,0,phase>=.76f?LabourCycle.Cook:LabourCycle.Inspect,
                    phase>=.76f?"煎药分发":"核对药方");
            if(phase<.26f || phase>=.76f)
                return new(x,Clinic.DoctorZ(depth),180,examining?LabourCycle.TakePulse:LabourCycle.Converse,
                    examining?"诊脉问症":phase<.26f?"问诊":"叮嘱用药");
            if(phase<.46f)return new(Clinic.DrawerX-.116f/width,Clinic.DrawerHandle(depth),0,
                LabourCycle.OpenDrawer,"按方抓药");
            return new(Clinic.MortarX+.038f/width,Clinic.MortarZ+.425f/depth,180,LabourCycle.Press,"研磨药材");
        }

        Chore OccupationTask(int i)
        {
            if(roundBin)return BinTask(i);
            if(openYard.HasValue)return YardTask(i);
            if (interiorUse==CityInteriorUse.Palace)return new(0,0,180,LabourCycle.Converse,"接待来客");
            bool opening=RoomBeat<.28f, closing=RoomBeat>.76f;
            if(!interiorShift.Producing)
            {
                if(MakingFrames)
                    return interiorShift.Awaiting>0
                        ? new(3.363f,1.96f,0,LabourCycle.Sort,"清点封装 · 待运往工地")
                        : new(-3.86f,1.32f,0,LabourCycle.Inspect,"核对重建用料");
                if(TeaKitchen)
                    return i==0?new(-.384f,2.19f,0,LabourCycle.Inspect,"核对食材与灶火"):ServiceCounter(i);
                if(interiorUse is CityInteriorUse.Coffee or CityInteriorUse.Bakery or CityInteriorUse.Bazaar
                    or CityInteriorUse.Supermarket or CityInteriorUse.Restaurant)
                    return i==0 ? new(.849f,1.724f,180,LabourCycle.Sort,"清洁柜台 · 等候补给") :
                        new(1.036f,-.103f,0,LabourCycle.Converse,"询价等候");
                return i==0 ? new(-.527f,-.018f,0,LabourCycle.Inspect,"核对来料清单") :
                    new(-3.341f,-1.79f,180,LabourCycle.Sort,"整理空货架");
            }
            if(i==2 && interiorUse is CityInteriorUse.Granary or CityInteriorUse.Depot)
            {
                var porter=new CityInteriorMotion.StorePorter(BatchProgress);
                float end=CityInteriorMotion.StorePorter.Dispatch+.661f/RoomScale.z;
                float start=CityInteriorMotion.StorePorter.Stack-.661f/RoomScale.z;
                if(interiorShift.Awaiting==0)
                    return new(CityInteriorMotion.StorePorter.X,start,0,LabourCycle.Inspect,"检查通风货架");
                return new(CityInteriorMotion.StorePorter.X,Mathf.Lerp(start,end,porter.Travel),porter.Heading,
                    porter.Returning?LabourCycle.None:LabourCycle.PushStep,
                    porter.Returning?"空手返回货架":porter.PutDown>0?"码放出库货物":
                        interiorUse==CityInteriorUse.Granary?"转运粮袋":"转运料箱",
                    walking:porter.Returning && porter.Travel>.001f && porter.Travel<.999f,following:true);
            }
            switch(interiorUse)
            {
                case CityInteriorUse.Concert:case CityInteriorUse.Athletics:case CityInteriorUse.Observation:
                    return VenueTask(i);
                case CityInteriorUse.Mill:
                    if(i>0)return new(3.19f,2.011f,0,LabourCycle.SitWrite,"登记面粉批次");
                    if(opening || !MillLoaded)
                        return new(Drive.HopperX,Drive.HopperZ-Drive.Reach/RoomScale.z,0,
                            MillLoaded?LabourCycle.Pour:LabourCycle.Inspect,MillLoaded?"抬麦袋入斗":"检查进料口");
                    return closing ? new(Drive.Runner,.267f-.493f/RoomScale.z,0,LabourCycle.Hoist,"接粉封袋") :
                        new(-1.332f,.547f,46,LabourCycle.Sort,"查验磨盘与落粉");
                case CityInteriorUse.Carpentry:
                    if(i>0)return new(3.363f,1.96f,0,LabourCycle.Sort,"打磨装配");
                    float centre=opening?-.899f:closing?.796f:-.16f;
                    return new(centre,.882f-.437f/RoomScale.z,0,opening?LabourCycle.Inspect:LabourCycle.Plane,
                        opening?"核对板面尺寸":MakingFrames?"刨制重建门框":"推刨找平门板");
                case CityInteriorUse.StoneYard:
                    if(i>0)return new(3.19f,2.011f,0,plan.Era>=4?LabourCycle.SitKeys:LabourCycle.SitWrite,"登记石料尺寸");
                    if(BatchProgress<.26f)return new(-.71f,.53f-.31f/RoomScale.z,0,LabourCycle.Inspect,"量尺划线");
                    if(BatchProgress>.76f)return new(.15f,.739f-.529f/RoomScale.z,0,LabourCycle.Sort,"检查料石棱角");
                    // Retain the original worker's arm length when a small
                    // rural store replaces a full-sized workshop shell.
                    return new(.15f-.184f/RoomScale.x,1.044f-.779f/RoomScale.z,0,LabourCycle.DressStone,"凿面整形");
                case CityInteriorUse.FishShop:
                    var tray=new CityInteriorMotion.FishTray(BatchProgress);
                    float front=.813f-.478f/RoomScale.z;
                    if(i>0)return new(1.33f,front,0,tray.Slide>.78f?LabourCycle.Sort:LabourCycle.Inspect,
                        tray.Slide>.78f?"抹盐封箱":"核对发货单");
                    if(interiorShift.Used==interiorShift.Made)return new(-2.009f,front,0,LabourCycle.Inspect,"验鲜分拣");
                    return new(Mathf.Min(-.31f,tray.X),front,0,LabourCycle.Sort,
                        tray.Pull>.5f?"送筐到案板":"校秤称鱼");
                case CityInteriorUse.Weave:
                    if(i>0)return new(3.04f,1.91f-.436f/RoomScale.z,0,LabourCycle.Sort,
                        interiorShift.Awaiting>0?"量裁卷布":"整理纱锭");
                    float at=Loom.Handle-Loom.Reach/RoomScale.z;
                    if(BatchProgress<.26f)return new(0,at,0,LabourCycle.Sort,"理线整经");
                    if(BatchProgress>=.76f)return new(0,at,0,LabourCycle.Inspect,"量裁卷布");
                    return new(0,at,0,LabourCycle.BeatWeft,"投梭打纬");
                case CityInteriorUse.Forge:
                    if(i>0)return new(-3.78f,1.373f,0,LabourCycle.Push,"鼓动风箱");
                    if(opening)return new(-2.136f,1.387f,0,LabourCycle.Cook,"翻动炉料");
                    return closing ? new(2.067f,.63f,0,LabourCycle.Sort,"入水淬火") :
                        new(.149f-.184f/RoomScale.x,.978f-.701f/RoomScale.z,0,LabourCycle.ForgeHammer,"锤锻农具");
                case CityInteriorUse.Pottery:
                    if(i>0)return new(3.133f,1.961f,0,LabourCycle.Sort,"整理陶器");
                    return new(0,.314f,0,LabourCycle.Knead,"转轮拉坯");
                case CityInteriorUse.Factory:
                    return i switch
                    {
                        0=>new(-3.447f,2.306f,0,LabourCycle.Sort,"操作焊接工作站"),
                        1=>new(2.494f,.089f,0,LabourCycle.Inspect,"检验出线组件"),
                        2=>new(-3.075f,-.116f,180,LabourCycle.Hoist,"装卸原件"),
                        _=>new(ForkPosition,-1.389f,-90,LabourCycle.SitRest,ForkDispatch?roomLevel>1?"货梯转运":"叉车装车":"叉车等待出库",.216f,following:true)
                    };
                case CityInteriorUse.Bakery:case CityInteriorUse.Restaurant:case CityInteriorUse.Coffee:
                case CityInteriorUse.TeaHouse:case CityInteriorUse.Bazaar:case CityInteriorUse.Supermarket:
                    return ServiceCounter(i);
                case CityInteriorUse.Apothecary:
                    return ApothecaryTask(i);
                case CityInteriorUse.Hospital:
                    return MedicalTask(i);
                case CityInteriorUse.School:case CityInteriorUse.Academy:
                    if(i==0)
                    {
                        if (SchoolRun<.54f && interiorUse==CityInteriorUse.School)
                            return new(-1.776f,3.519f-.798f/RoomScale.z,0,LabourCycle.Teach,"板书讲解");
                        float t=Mathf.Repeat(streetTime/11,1);
                        bool walking=t<.32f || t>.5f && t<.82f;
                        return new(-1.726f+2.589f*(Ease(0,.32f,t)-Ease(.5f,.82f,t)),2.414f,
                            walking?(t<.5f?90:-90):180,walking?LabourCycle.None:LabourCycle.Teach,"踱步授课",.012f,walking);
                    }
                    if(i==3 && interiorUse==CityInteriorUse.School && SchoolRun>.72f)
                        return new(3.537f,-1.845f,0,LabourCycle.SetShot,"课间投篮",.026f);
                    return AtDesk(i,false);
                case CityInteriorUse.Office:
                    if(i<2) return new((i==0?-1:1)*1.064f,3.357f,180,
                        i==0 ? LabourCycle.SitRead:LabourCycle.SitRest,"会议桌 · 讨论方案");
                    return AtDesk(i-1,true);
                case CityInteriorUse.Harbour:
                    return i==0?DockDuty():new(-2.949f,-1.784f,0,LabourCycle.Sort,"分拣鱼筐");
                case CityInteriorUse.Station: case CityInteriorUse.Metro:
                    if(i==0) return new(-3.641f,-.603f,180,LabourCycle.Inspect,"查验车票");
                    return ConcourseTask(i);
                case CityInteriorUse.Farm:
                    return i==0 ? new(-2.788f,.128f,0,LabourCycle.Fodder,"备料投喂") :
                        new(2.701f,.105f,0,LabourCycle.Water,"添水清槽");
                case CityInteriorUse.Granary:
                    if(i==0)
                    {
                        bool sieving=interiorShift.Used>interiorShift.Made && BatchProgress<.782f;
                        return new(-2.912f,.629f-.507f/RoomScale.z,0,
                            sieving?LabourCycle.Sort:LabourCycle.Inspect,sieving?"摇筛除糠":"核验谷物品相");
                    }
                    return new(.126f,.299f,0,plan.Era>=4?LabourCycle.SitKeys:LabourCycle.SitWrite,"登记入仓数量");
                case CityInteriorUse.Construction:
                    if(i==0)return new(-.632f,.168f,0,LabourCycle.Build,"砌筑梁架");
                    if(i==1)return new(-2.984f,-1.674f,180,LabourCycle.Hoist,"搬运建材");
                    return new(1.911f,1.965f,180,LabourCycle.Inspect,"脚手架验收",2.62f);
                case CityInteriorUse.Parcel:
                    return i switch
                    {
                        0=>new(.686f,-.041f,0,LabourCycle.Sort,"扫描分拣"),
                        1=>DeliveryRunner(),
                        _=>new(-2.682f,1.861f,180,LabourCycle.Sort,"放件上带")
                    };
                case CityInteriorUse.Civic:
                    if(i==0)return new(-.123f,2.15f,180,roomEra<=1?LabourCycle.Converse:LabourCycle.Read,"商议公事");
                    return new(i%2==0?-2.875f:2.875f,.256f-(i/2)*1.24f,i%2==0?90:-90,LabourCycle.SitRest,"听议");
                default:
                    if(i==0)return new(.106f,.324f,0,LabourCycle.Sort,"核对货物账本");
                    if(i==1)return new(-3.179f,1.166f,180,LabourCycle.Hoist,"验货过秤");
                    return new(3.046f,2.026f,0,LabourCycle.Carry,"将货物入库");
            }
        }

        Chore AtDesk(int n,bool office)
        {
            float x=interiorUse==CityInteriorUse.School?-3.521f+((n-1)%3)*2.406f:
                -3.023f+((n-1)%3)*2.764f;
            float z=-.729f-((n-1)/3)*1.998f;
            return new(x,z,0,office ? LabourCycle.SitKeys : LabourCycle.SitWrite,
                office ? "录入文案" : interiorUse==CityInteriorUse.Academy?"研墨习字":"随堂笔记");
        }

        Chore ServiceCounter(int i)
        {
            if (i==0)
            {
                switch(interiorUse)
                {
                    case CityInteriorUse.Bakery:
                        return FoodRun<.58f ? new(0,2.104f,0,LabourCycle.Knead,"案前揉面") :
                            new(-2.811f,1.751f,0,LabourCycle.Sort,"查看炉火与面包");
                    case CityInteriorUse.Coffee:return new(-1.378f,2.084f,0,LabourCycle.Sort,"萃取咖啡与打奶");
                    case CityInteriorUse.Restaurant:return new(-2.44f,2.155f,0,LabourCycle.Cook,"翻炒装盘");
                    case CityInteriorUse.TeaHouse:
                        return TeaKitchen?new(-.384f,2.19f,0,LabourCycle.Cook,"茶楼后厨 · 翻炒备餐"):
                            new(-2.756f,2.447f,180,LabourCycle.Converse,"登台说书",.194f);
                    case CityInteriorUse.Supermarket:return new(1.018f,1.796f,180,LabourCycle.Sort,"扫码结账");
                    default:return new(1.195f,1.526f,180,LabourCycle.Sort,"过秤议价");
                }
            }
            if(i==1)
            {
                if(interiorUse==CityInteriorUse.Supermarket)
                    return new(-2.686f,-.745f,-90,LabourCycle.Sort,"整理生鲜货架");
                if(interiorUse==CityInteriorUse.TeaHouse)return TeaService();
                if(interiorUse==CityInteriorUse.Bazaar)
                    return new(-3.697f,1.125f,180,LabourCycle.Hoist,"运送果篮");
                return Reservations.Tray ? new(.714f,1.593f,180,LabourCycle.Serve,"柜台出餐") :
                    new(.714f,1.593f,180,LabourCycle.Sort,"整理柜台");
            }
            if(i==4 && plan.Era>=5 && interiorUse is CityInteriorUse.Restaurant or CityInteriorUse.Coffee or CityInteriorUse.Bakery)
                return DeliveryRunner();
            if(i==2 && interiorUse==CityInteriorUse.TeaHouse)
                return TeaKitchen ? new(-2.756f,2.447f,180,LabourCycle.Converse,"登台说书",.194f) :
                    new(-3.135f,-1.127f,180,LabourCycle.SitRest,"听书候茶");
            if(i>=3 && interiorUse is CityInteriorUse.TeaHouse or CityInteriorUse.Restaurant or CityInteriorUse.Coffee or CityInteriorUse.Bakery)
                return new((i==3?-1:1)*3.064f-.071f,-2.763f,0,interiorShift.Made>0?LabourCycle.SitMeal:LabourCycle.SitRest,
                    interiorShift.Made>0?"就座用餐":"落座等餐");
            if(interiorUse==CityInteriorUse.Supermarket && i==2)
                return new(CityInteriorMotion.Checkout.Centre,new CityInteriorMotion.Checkout(TrolleyRun).CartZ-.428f-.543f/RoomScale.z,
                    0,LabourCycle.PushStep,"推车结账",following:true);
            int rank=interiorUse==CityInteriorUse.Supermarket ? i-3 : i-2;
            bool collect=Reservations.Counter;
            if(rank==0 && collect)return CounterVisit();
            float wave=rank>0 && collect?Ease(.54f,.76f,FoodRun)-Ease(.03f,.26f,FoodRun)+1:0;
            return new(1.377f,-.203f-.982f*rank+.851f*wave,0,LabourCycle.Converse,"排队取货");
        }

        Chore TeaService()
        {
            float t=FoodRun;
            float approach=Ease(.095f,.413f,t)-Ease(.573f,.899f,t);
            float x=2.472f-.381f*Ease(.784f,1,approach);
            float z=2.176f-4.101f*approach;
            float yaw=180-90*Ease(.319f,.436f,t)-90*Ease(.522f,.627f,t)+180*Ease(.907f,.991f,t);
            return new(x,z,yaw,LabourCycle.ServeStep,t<.533f?"端茶到桌":"收盏回台",following:true);
        }

        Chore CounterVisit()
        {
            float phase=FoodRun;
            bool outgoing=phase>.49f;
            float approach=Ease(.042f,.321f,phase)-Ease(.528f,.867f,phase);
            float x=.287f+.493f*Ease(.052f,.992f,approach);
            float z=Mathf.Lerp(-4.882f,-.171f,approach);
            float yaw=180*Ease(.451f,.552f,phase);
            var task=outgoing?LabourCycle.CarryStep:phase<.321f?LabourCycle.None:LabourCycle.Converse;
            return new(x,z,yaw,task,outgoing?"取货离店":"排队点单",.012f,
                phase<.321f,phase<.036f || phase>.886f,true);
        }
        Chore DeliveryRunner()
        {
            float t=DispatchRun;
            if(!Reservations.Courier)return new(-.412f,-.521f,0,LabourCycle.Inspect,"等候派送件");
            bool leaving=t>=.52f;
            float z=Mathf.Lerp(-4.938f,-.248f,Ease(0,.381f,t)-Ease(.52f,.907f,t));
            if(t>.925f)return new(0,z,180,LabourCycle.None,"配送途中",hidden:true);
            float yaw=180*Ease(.451f,.535f,t);
            var job=leaving?LabourCycle.CarryStep:t<.381f?LabourCycle.None:LabourCycle.Carry;
            return new(-.332f,z,yaw,job,leaving?"携货出发送件":"到店取件",.012f,t<.381f,following:true);
        }
        Chore MedicalTask(int i)
        {
            float t=MedicalRun;
            var job=new Emergency(t);
            if(roomLevel>1 && i>=4)
                return i==4?new(2.912f,-1.056f,180,LabourCycle.Sort,"巡房配药"):
                    new(1.054f,-2.812f,0,LabourCycle.SitRest,"陪护等候");
            if(i==0)return t<.461f || t>.541f ?
                new(-2.127f,1.933f,-90,LabourCycle.Inspect,"床边查房") :
                new(.781f,2.268f,90,LabourCycle.Inspect,"接诊检查");
            if(i==1)return new(-3.246f,2.264f-.829f/RoomScale.z,0,LabourCycle.Rest,"病房休养",.856f);
            if(i==3)return new(-3.914f,-.824f,0,LabourCycle.SitKeys,"病历登记");
            if(i==5)return new(3.393f,.403f,0,LabourCycle.Sort,"准备接诊");
            if(i==2)
            {
                float bed=Emergency.BedZ-.829f/RoomScale.z;
                if(roomLevel>1 || staffCount<5)
                    return new(Emergency.BedX,bed,0,LabourCycle.Rest,"留观休养",.856f,following:true);
                if(job.Boarding)
                {
                    var patient=job.AlongBed(RoomScale.x,RoomScale.z,false);
                    float x=Mathf.Lerp(patient.x,Emergency.BedX,job.Admission);
                    float z=Mathf.Lerp(patient.z,bed,job.Admission);
                    float y=Mathf.Lerp(1.026f,.856f,job.Admission)+.29f*job.Admission*(1-job.Admission);
                    return new(x,z,patient.heading,LabourCycle.Rest,job.Unloading?"急诊下车":job.Admission>0?"转入病床":"急诊推床",y,following:true);
                }
                if(t<Emergency.Discharge)
                {
                    float lower=Ease(.61f,1,job.Rise);
                    return new(Mathf.Lerp(Emergency.BedX,job.ExitX,Ease(0,.79f,job.Rise)),
                        Mathf.Lerp(bed,job.ExitZ,job.Rise),-90*job.Rise,LabourCycle.Rest,
                        job.Rise>0?"起身出院":"留观休养",Mathf.Lerp(.856f,.012f,lower),following:true);
                }
                if(job.WalkingOut)return new(job.ExitX,job.ExitZ,job.ExitHeading,LabourCycle.None,"离开留观室",walking:true);
                return new(0,0,0,LabourCycle.None,"院外",hidden:true);
            }
            var porter=job.AlongBed(RoomScale.x,RoomScale.z,true);
            if(!porter.gripping)
            {
                float yaw=90-180*(Ease(.82f,.84f,t)-Ease(.89f,.91f,t));
                return new(porter.x,porter.z,yaw,job.Approaching?LabourCycle.None:LabourCycle.Inspect,
                    job.Unloading?"引导接车":"检查后舱",walking:job.Approaching,following:true);
            }
            return new(porter.x,porter.z,porter.heading,LabourCycle.PushStep,
                job.Unloading?"急诊接车":job.Boarding?"推床前往病房":"空床回位",following:true);
        }
    }
}
