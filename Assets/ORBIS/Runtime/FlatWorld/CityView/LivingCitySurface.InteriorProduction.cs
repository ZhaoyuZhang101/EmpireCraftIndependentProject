using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;
using Drive=Orbis.Flat.CityInteriorMotion.MillDrive;
using Clinic=Orbis.Flat.CityInteriorMotion.Clinic;
using Loom=Orbis.Flat.CityInteriorMotion.Loom;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int InteriorInputPacks {get;private set;}
        internal int InteriorFinishedPacks {get;private set;}
        internal int InteriorEffects {get;private set;}
        internal bool InteriorWorking => OpenRoom!=null && interiorShift.Producing && AtPost(0);
        internal bool PanelOnBench {get;private set;}
        bool AtPost(int slot) => !commuters && slot<staffCount && staff[slot].Present;
        bool OnTask(int slot,LabourCycle job) => AtPost(slot) && LabourPose.Stationary(staff[slot].Task)==job;
        bool waterMill;
        float millSeconds;
        bool MillLoaded=>interiorShift.Used*interiorRecipe.Yield>interiorShift.Made*interiorRecipe.Cost;
        bool ForkDispatch => interiorShift.Producing && interiorShift.Awaiting>0 && staffCount>=4;
        float ForkPosition => ForkDispatch?new CityInteriorMotion.Lift(DispatchRun).Cab:CityInteriorMotion.Lift.Park;

        void StorageRack(bool dispatch,float x,float z,int n,int moving=0)
        {
            var item=dispatch ? interiorUse switch
            {
                CityInteriorUse.Weave=>Piece.Cloth, CityInteriorUse.Mill=>Piece.FlourSack,
                CityInteriorUse.StoneYard=>Piece.Ashlar,
                CityInteriorUse.Forge or CityInteriorUse.Factory=>Piece.Metal, CityInteriorUse.Pottery=>Piece.Pot,
                CityInteriorUse.Parcel=>Piece.Parcel, CityInteriorUse.Construction=>Piece.Brick, _=>Piece.Crate
            } : interiorRecipe.Commodity switch
            {
                CityInteriorInput.Grain=>Piece.Bag,CityInteriorInput.Iron=>Piece.Metal,
                CityInteriorInput.Stone when interiorUse==CityInteriorUse.StoneYard=>Piece.QuarryBlock,
                CityInteriorInput.Pelts=>Piece.Cloth,CityInteriorInput.Stone=>Piece.Brick,_=>Piece.Crate
            };
            int pending=dispatch ? interiorShift.Awaiting:interiorShift.Left;
            int stocked=dispatch?InteriorFinishedPacks:InteriorInputPacks;
            for(int i=0;i<Mathf.Min(pending-moving-stocked,n*2);i++)
            {
                float dx=(i%n-.5f*(n-1))*.541f;
                Put(item,x+dx,.169f+(i/n)*.552f,z,n==3?.813f:.732f);
                if(dispatch) InteriorFinishedPacks++;else InteriorInputPacks++;
            }
        }

        partial void DrawProcessing()
        {
            InteriorEffects=InteriorFinishedPacks=InteriorInputPacks=0;
            PanelOnBench=false;
            bool active=InteriorWorking;
            float t=active ? streetTime : 0;
            int before=InteriorMovingParts;
            switch(interiorUse)
            {
                case CityInteriorUse.Mill:case CityInteriorUse.Forge:case CityInteriorUse.Weave:
                case CityInteriorUse.Factory:case CityInteriorUse.Pottery:case CityInteriorUse.Carpentry:
                case CityInteriorUse.Construction:case CityInteriorUse.StoneYard:
                    switch(interiorUse)
                    {
                        case CityInteriorUse.Carpentry:CarpenterStock();break;
                        case CityInteriorUse.Forge:
                            for(int j=0;j<4;j++)Inbound(Piece.Ingot,3.169f,.074f+j*.194f,3.29f);
                            break;
                        case CityInteriorUse.Weave:
                            for(int j=0;j<4;j++)Inbound(Piece.Spindle,2.666f+j*.39f,.778f,2.485f);
                            for(int j=0;j<2;j++)Outbound(Piece.Cloth,2.911f+j*.621f,.774f,1.989f,.887f);
                            break;
                        case CityInteriorUse.Pottery:
                            for(int j=0;j<9;j++)
                                Outbound(Piece.Pot,2.537f+(j%3)*.59f,.165f+j/3*.553f,2.896f,.766f);
                            break;
                    }
                    StorageRack(false,-3.61f,-2.781f,3);
                    bool loading=interiorUse==CityInteriorUse.Factory && active && ForkDispatch && OnTask(3,LabourCycle.SitRest);
                    StorageRack(true,3.18f,-3.027f,3,loading?1:0);
                    DrawWorkshopMotion(active,t);break;
                case CityInteriorUse.Bakery:case CityInteriorUse.Restaurant:case CityInteriorUse.Coffee:
                case CityInteriorUse.Bazaar:case CityInteriorUse.TeaHouse:case CityInteriorUse.Supermarket:
                    DrawServiceMotion(active,t);break;
                case CityInteriorUse.Concert:case CityInteriorUse.Athletics:case CityInteriorUse.Observation:
                    DrawVenueMotion(active,t);break;
                default: DrawPublicMotion(active,t);break;
            }
            InteriorEffects=active ? Mathf.Max(0,InteriorMovingParts-before-InteriorFinishedPacks-InteriorInputPacks):0;
        }

        void DrawWorkshopMotion(bool active,float t)
        {
            switch(interiorUse)
            {
                case CityInteriorUse.Mill:
                    DriveMill(active,t);
                    break;
                case CityInteriorUse.Forge:
                    Put(Piece.Bellows,new Vector3(-3.879f,.428f,2.425f),Quaternion.identity,
                        new Vector3(1,.876f+.223f*Mathf.Sin(t*2.991f),1));
                    if (!active)break;
                    Fire(-2.258f,.681f,2.14f,1.451f);
                    Steam(-2.22f,3.163f,2.722f,.888f);
                    if(OnTask(0,LabourCycle.Build))
                    {
                        Put(Piece.WeldGlow,new Vector3(.149f,1.066f,.978f),Quaternion.identity,new Vector3(4.1f,.81f,2.046f));
                        float hit=Mathf.Repeat(t/LabourPose.Period(LabourCycle.Build)-.537f,1f);
                        Spark(.102f,1.174f,.94f,hit/.237f);
                    }
                    if(OnTask(0,LabourCycle.Sort) && RoomBeat>.763f)Steam(2.046f,.763f,1.461f);
                    break;
                case CityInteriorUse.Weave:
                    DrawLoom(t);
                    break;
                case CityInteriorUse.Factory:
                    AnimateAssemblyLine(active,t);break;
                case CityInteriorUse.StoneYard:
                    DressStone(active,t);break;
                case CityInteriorUse.Pottery:
                    if(!active)break;
                    Fire(-2.972f,.164f,1.192f,.966f);
                    Put(Piece.Pot,new Vector3(.009f,.81f,1.045f),Quaternion.Euler(0,t*128,0),
                        new Vector3(1+.097f*Mathf.Sin(3.1f*t),1.391f+.345f*Mathf.Sin(3.37f*t),1));
                    break;
                case CityInteriorUse.Carpentry:
                    // A partially worked panel stays at the bench through a
                    // stoppage. Only a worker actually planing it sheds curls.
                    if(!active && !(MakingFrames && interiorShift.Used>interiorShift.Made))break;
                    Put(Piece.Panel,0,.823f,.931f);
                    PanelOnBench=true;
                    if(active && OnTask(0,LabourCycle.Plane))PlanePanel(t);
                    break;
                case CityInteriorUse.Construction:
                    float rise=active ? Bounce(DispatchRun):0;
                    Put(Piece.Hoist,new Vector3(-2.359f,2.733f,1.286f),Quaternion.Euler(90,0,rise*727),Vector3.one);
                    float y=.229f+1.481f*rise;
                    Put(Piece.Sling,new Vector3(-2.354f,y,1.296f),Quaternion.identity,new Vector3(1,2.72f-y,1));
                    if(active)Put(Piece.Brick,-2.357f,y,1.293f,.92f);
                    if(plan.Era>=4 && active)Spark(-.522f,.937f,1.019f,Mathf.Repeat(t*2.83f,1));
                    break;
            }
        }

        internal bool LoomTurning=>interiorUse==CityInteriorUse.Weave && InteriorWorking &&
            interiorShift.Used>interiorShift.Made && OnTask(0,LabourCycle.BeatWeft);
        internal float LoomCloth=>interiorUse==CityInteriorUse.Weave && interiorShift.Used>interiorShift.Made?
            (.048f+.736f*Ease(.26f,.76f,BatchProgress))*(1-Ease(.875f,.991f,BatchProgress)):0;

        void DrawLoom(float seconds)
        {
            // A paired stroke and a single pick use the same clock as the
            // existing civilian rig. No supply, no shuttle travelling alone.
            float t=LoomTurning?seconds:0;
            var cycle=new Loom(Mathf.Repeat(t/Loom.Period,1));
            var front=new Vector3(0,Loom.Fell,Loom.Front);
            var rear=new Vector3(0,Loom.Rear,Loom.Back);
            for(int side=-1;side<=1;side+=2)
            {
                var piece=side>0?Piece.LightWarp:Piece.IndigoWarp;
                var eye=new Vector3(0,Loom.Height(Loom.Harness)+side*cycle.Shed,Loom.Harness);
                Link(piece,front,eye);
                Link(piece,eye,rear);
                Put(Piece.Heddle,eye+new Vector3(-.5f*side*Loom.Pitch,.177f,side*.042f),Quaternion.identity,Vector3.one);
            }
            Put(Piece.Shuttle,cycle.Shuttle,Loom.Height(Loom.Race),Loom.Race);
            var reed=new Vector3(0,Loom.Height(cycle.Reed),cycle.Reed);
            Put(Piece.Reed,reed,Quaternion.identity,Vector3.one);
            const LabourCycle action=LabourCycle.BeatWeft;
            LabourPose.Grip(action,LabourPose.Playback(action,t),out var hand,out _);
            var handle=new Vector3(0,.012f+hand.y,Loom.Handle+(hand.z-Loom.Reach)/RoomScale.z);
            Put(Piece.Batten,handle,Quaternion.identity,Vector3.one);
            for(int side=-1;side<=1;side+=2)
                Link(Piece.ReedArm,handle+Vector3.right*(side*.905f),
                    reed+new Vector3(side*.914f,.282f,0));
            float cloth=LoomCloth;
            if(cloth>.001f)Put(Piece.WovenPanel,new Vector3(0,.922f,.742f),Quaternion.identity,new Vector3(1,cloth,1));
        }

        void DressStone(bool active,float seconds)
        {
            if(interiorShift.Used<=interiorShift.Made)return;
            bool cut=BatchProgress>=.76f;
            Put(cut?Piece.Ashlar:Piece.QuarryBlock,new Vector3(.15f,.518f,1.054f),
                Quaternion.identity,new Vector3(1.21f,.596f,1.18f));
            if(!active || cut || !OnTask(0,LabourCycle.Build))return;
            // Ballistic chips, never sparks. Release once at the downstroke
            // of the actual hammer clip and settle on the timber bench.
            float period=LabourPose.Period(LabourCycle.Build);
            float age=Mathf.Repeat(seconds/period-.571f,1)*period;
            for(int i=0;i<5;i++)
            {
                float y=.666f+age*(1.047f+i*.132f-4.905f*age);
                if(y<.492f)continue;
                float side=(i%2==0?1:-1)*age*(1.812f+i*.159f);
                var at=new Vector3(.15f+side,y,1.052f+(i-2)*.472f*age);
                Put(Piece.StoneChip,at,Quaternion.Euler(i*45,side*204,age*811),Vector3.one*.886f);
            }
        }

        void CarpenterStock()
        {
            for(int i=0;i<Mathf.Min(5,interiorShift.Left);i++)
            {
                Put(Piece.Timber,new Vector3(-4.291f+i*.301f,.017f,2.752f),
                    Quaternion.Euler(19,i%2==0?4:-3,0),Vector3.one);
                InteriorInputPacks++;
            }
            for(int i=0;i<4;i++)Outbound(Piece.CarvedDoor,3.156f,.772f+i*.141f,2.85f);
        }

        void DriveMill(bool active,float seconds)
        {
            // Keep the drive in the same notch when work stops or resumes.
            // The sacks and grain stream below use the ledger separately.
            if(active)millSeconds+=streetDelta;
            var drive=new Drive(millSeconds,waterMill);
            var slow=Quaternion.Euler(0,0,drive.WheelAngle);
            var fast=Quaternion.Euler(0,0,drive.StoneAngle);
            Put(waterMill?Piece.WaterWheel:Piece.WindWheel,new Vector3(Drive.Wheel,Drive.Height,2.741f),slow,Vector3.one);
            Put(Piece.MillPulley,new Vector3(Drive.Wheel,Drive.Height,Drive.BeltZ),slow,
                new Vector3(Drive.Large,Drive.Large,1));
            Put(Piece.MillPulley,new Vector3(Drive.Runner,Drive.Height,Drive.BeltZ),fast,
                new Vector3(Drive.Small,Drive.Small,1));
            Put(Piece.MillCog,new Vector3(Drive.Runner,Drive.Height,Drive.StoneZ+Drive.Cog),
                fast*Quaternion.Euler(-90,0,0),Vector3.one);
            Put(Piece.MillCog,new Vector3(Drive.Runner,Drive.Height-Drive.Cog,Drive.StoneZ),
                Quaternion.Euler(0,drive.StoneAngle+15,0),Vector3.one);
            Put(Piece.Millstone,new Vector3(Drive.Runner,.841f,Drive.StoneZ),
                Quaternion.Euler(0,drive.StoneAngle,0),Vector3.one);
            for(int s=-1;s<=1;s+=2)
            {
                float at=Mathf.Repeat((s<0?.59f:.16f)*Drive.BeltLength-s*drive.Travel,Drive.BeltLength);
                Put(Piece.BeltStitch,new Vector3(Drive.TangentX(at),Drive.TangentY(at,s),Drive.BeltZ),
                    Quaternion.Euler(0,0,-s*Mathf.Rad2Deg*Mathf.Asin(Drive.NormalX)),Vector3.one);
            }
            if(waterMill)
            {
                float distance=drive.Travel*Drive.Paddle/Drive.Large;
                for(int j=0;j<7;j++)
                {
                    float along=Mathf.Repeat(j*.432f-distance,3.229f);
                    float fade=Mathf.Clamp01(Mathf.Min(along,3.229f-along)*4);
                    if(fade>.01f)Put(Piece.RaceFoam,Drive.Wheel+1.617f-along,Drive.Race+.006f,
                        2.741f+((j*5)%7-3)*.111f,fade);
                }
            }
            if(!active || !MillLoaded)return;
            Put(Piece.SiftedGrain,new Vector3(Drive.HopperX,Drive.ThroatY-.019f,Drive.HopperZ),
                Quaternion.identity,new Vector3(.66f,.51f,.855f));
            if(OnTask(0,LabourCycle.Pour))
            {
                // Follow the actual Han sack between the two sampled rig
                // frames. Neither hands nor falling grain stretch with the lot.
                float flow=MillMouth(seconds,staff[0].At,staff[0].Yaw,RoomScale,out var top);
                float bottom=Drive.ThroatY+.018f+.009f*Mathf.Sin(seconds*27);
                if(flow>.02f && top.y>bottom)
                    Put(Piece.Grain,new Vector3(top.x,bottom,top.z),Quaternion.Euler(0,seconds*224,0),
                        new Vector3(.555f*flow/RoomScale.x,(top.y-bottom)/.467f,.555f*flow/RoomScale.z));
            }
            Put(Piece.FlourStream,new Vector3(Drive.Runner,.334f,.269f),Quaternion.Euler(0,seconds*264,0),
                new Vector3(.489f,.529f,.489f));
            Put(Piece.SiftedGrain,new Vector3(Drive.Runner,.326f,.267f),Quaternion.identity,
                new Vector3(.328f,Mathf.Max(.01f,BatchProgress),.389f));
        }

        internal static float MillMouth(float seconds,Vector3 feet,float yaw,Vector3 scale,out Vector3 top)
        {
            var pose=LabourPose.Playback(LabourCycle.Pour,seconds);
            LabourPose.Grip(LabourCycle.Pour,pose,out var hand,out var rotation);
            var axis=rotation*Vector3.up;
            var mouth=Quaternion.Euler(0,yaw,0)*(hand+axis*.301f);
            top=feet+new Vector3(mouth.x/scale.x,mouth.y,mouth.z/scale.z);
            if(Mathf.Abs(top.x-Drive.HopperX)>.282f || Mathf.Abs(top.z-Drive.HopperZ)>.231f)return 0;
            return Ease(.817f,.94f,axis.z);
        }

        void PlanePanel(float seconds)
        {
            const LabourCycle tool=LabourCycle.Plane;
            var phase=LabourPose.Playback(tool,seconds);
            LabourPose.Grip(tool,phase,out var hand,out _);
            var at=staff[0].At;
            // Chips start at the mouth of the same hand plane the actor
            // holds. No particle systems run on idle benches or offscreen.
            for(int i=0;i<4;i++)
            {
                float u=Mathf.Repeat(seconds/LabourPose.Period(tool)-.056f-i*.108f,1)*3.741f;
                if(u>=1)continue;
                var curl=new Vector3((hand.x+.039f+u*.374f)/RoomScale.x,hand.y+.039f+
                    .186f*4*u*(1-u)-.115f*u,(hand.z+.07f+.261f*u)/RoomScale.z);
                Put(Piece.WoodCurl,at+curl,Quaternion.Euler(369*u,39+i*19,178*u),
                    Vector3.one*(.037f*Mathf.Sin(Mathf.PI*u)));
            }
        }

        void AnimateAssemblyLine(bool active,float t)
        {
            // The two links meet at the solved elbow; the weld head always
            // follows a moving workpiece until the arm returns to pick-up.
            float u=Mathf.Repeat(t*.34f,1);
            var weld=new CityInteriorMotion.Weld(u);
            for(int i=0;i<19;i++)
                Put(Piece.Belt,-3.37f+CityInteriorMotion.Weld.Link*(i+Mathf.Repeat(u*5,1)),.863f,1.339f);
            if(active)
            {
                // The workpiece being processed is already off the input rack.
                // Sparse orders do not populate a whole line with identical stock.
                int reserve=Mathf.Min(2,interiorShift.Left);
                for(int i=-reserve;i<=Mathf.Min(2,interiorShift.Awaiting);i++)
                {
                    float x=weld.Workpiece+i*CityInteriorMotion.Weld.Pitch;
                    if(Mathf.Abs(x)<=3.294f)Put(Piece.Metal,x,.888f,1.332f);
                }
            }
            var shoulder=new Vector3(0,.887f,2.944f);
            var tip=new Vector3(active?weld.TipX:0,active?weld.TipY:1.714f,1.385f);
            var line=tip-shoulder;
            float half=line.magnitude*.5f;
            var bend=Vector3.ProjectOnPlane(Vector3.up,line).normalized;
            var elbow=(shoulder+tip)*.5f+bend*Mathf.Sqrt(Mathf.Max(.035f,1.215f*1.215f-half*half));
            Link(Piece.Robot,shoulder,elbow);Link(Piece.Robot,elbow,tip);
            Put(Piece.Joint,elbow,Quaternion.Euler(0,0,90),Vector3.one);
            Put(Piece.WeldTip,tip.x,tip.y,tip.z);
            if(active && weld.Contact)
            {
                Put(Piece.WeldGlow,tip.x,1.164f,tip.z,.975f);
                Spark(tip.x,1.167f,tip.z,Mathf.Repeat(t*4.526f,1));
            }
            var side=Quaternion.Euler(0,-90,0);
            bool loading=active && ForkDispatch && OnTask(3,LabourCycle.SitRest);
            var lift=new CityInteriorMotion.Lift(loading?DispatchRun:0);
            if(roomLevel==1)Put(Piece.Truck,new Vector3(-2.371f,.031f,-1.384f),side,Vector3.one);
            Put(Piece.Forklift,new Vector3(lift.Cab,.031f,-1.389f),side,Vector3.one);
            Put(Piece.Fork,new Vector3(lift.Cab-.731f,lift.Fork,-1.389f),side,Vector3.one);
            if(loading && lift.Visible)Put(Piece.Crate,lift.LoadX,lift.LoadY,lift.LoadZ,1.096f);
        }

        void DrawServiceMotion(bool active,float t)
        {
            if(interiorUse==CityInteriorUse.Supermarket)
            {
                for(int i=0;i<15;i++)
                {
                    float q=(i+Mathf.Repeat(t*.997f,1))/15;
                    Put(Piece.Escalator,3.546f,.109f+2.031f*q,-.562f+3.71f*q);
                }
                if(active && OnTask(2,LabourCycle.Push))
                {
                    var order=new CityInteriorMotion.Checkout(TrolleyRun);
                    Put(Piece.QueueCart,CityInteriorMotion.Checkout.Centre,.004f,order.CartZ);
                    if(interiorShift.Left>0)
                    {
                        Inbound(Piece.Packet,order.X,order.Y,order.Z,.818f);
                        if(order.Scan && OnTask(0,LabourCycle.Sort))
                            Put(Piece.Scanner,CityInteriorMotion.Checkout.Beam,1.208f,1.166f,.512f);
                    }
                }
                ShopShelves();
                return;
            }
            ShopShelves();
            if(interiorUse==CityInteriorUse.Bazaar || plan.Era<4)
            {
                bool weighing=active && interiorUse==CityInteriorUse.Bazaar && OnTask(0,LabourCycle.Sort);
                float degree=weighing ? 9.67f*Mathf.Sin(t*2.17f):0;
                var q=Quaternion.Euler(0,0,degree);
                var pivot=new Vector3(1.194f,1.733f,.781f);
                Put(Piece.Scale,pivot,q,Vector3.one);
                for(int i=-1;i<=1;i+=2)
                {
                    var bowl=pivot+q*new Vector3(i*.499f,-.426f,0);
                    Put(Piece.ScaleBowl,bowl,Quaternion.identity,Vector3.one);
                    if(weighing)Put(i<0?Piece.Apples:Piece.Metal,bowl+Vector3.up*(i<0?-.018f:.031f),
                        Quaternion.identity,Vector3.one*(i<0?.311f:.429f));
                }
            }
            if(!active) return;
            switch(interiorUse)
            {
                case CityInteriorUse.Bakery:
                    if(OnTask(0,LabourCycle.Knead))
                    {
                        float pulse=Mathf.Cos(t*2*Mathf.PI/LabourPose.Period(LabourCycle.Knead));
                        Put(Piece.Dough,new Vector3(.011f,.867f,2.739f),Quaternion.identity,
                            new Vector3(.96f-.162f*pulse,.81f+.238f*pulse,1.115f));
                    }
                    Fire(-2.756f,.741f,2.305f,1.094f);
                    if(FoodRun>.58f)
                    {
                        float draw=Ease(.756f,.902f,FoodRun);
                        Put(FoodRun<.715f?Piece.Dough:Piece.Bread,-2.781f,.855f,2.381f-.312f*draw);
                        if(draw>.05f)Steam(-2.843f,1.039f,2.236f-.19f*draw,.691f);
                    }
                    break;
                case CityInteriorUse.Restaurant:
                    Fire(-2.445f,.179f,2.503f,.789f); Steam(-2.435f,1.222f,3.003f,.863f);

                    break;
                case CityInteriorUse.Coffee:
                    float q=Mathf.Repeat(t*.391f,1);
                    if(q>.23f && q<.791f)Put(Piece.Drop,-1.704f,1.261f-.112f*q,2.786f);
                    Steam(-1.102f,1.197f,2.759f,.52f);

                    break;
                case CityInteriorUse.TeaHouse:
                    Steam(1.667f,.948f,3.216f,.517f);
                    if(TeaKitchen)
                    {
                        Fire(-.384f,.179f,2.539f,.789f);
                        Steam(-.384f,1.222f,3.041f,.863f);
                    }
                    else Put(Piece.Tureen,-1.839f,.938f,.712f);
                    break;
            }
        }


        void DrawPublicMotion(bool active,float t)
        {
            switch(interiorUse)
            {
                case CityInteriorUse.Academy:case CityInteriorUse.School:
                    if(active)StudyMotion(t);
                    break;
                case CityInteriorUse.Office:
                    if(active)OfficeMotion(t);
                    break;
                case CityInteriorUse.Apothecary:
                    float draw=active && OnTask(0,LabourCycle.OpenDrawer)?DrawerPull(t):0;
                    Put(Piece.MedicineDrawer,Clinic.DrawerX,Clinic.DrawerHeight,Clinic.DrawerZ-draw/RoomScale.z);
                    for(int j=0;j<3;j++)Outbound(Piece.Packet,-3.51f+j*.65f,.777f,-1.873f,.8f);
                    if(active && (OnTask(0,LabourCycle.Cook) || OnTask(2,LabourCycle.Cook)))
                    {
                        Steam(3.036f,1.189f,3.112f,.832f);
                        Fire(3.04f,.181f,2.578f,.659f);
                    }
                    break;
                case CityInteriorUse.Hospital:
                    if(active)WardMonitors(t);
                    if(roomLevel!=1)break;
                    // The slide, doors and wheels keep moving while the
                    // porter changes from guiding to taking the handles.
                    bool responding=active && AtPost(4);
                    var visit=new CityInteriorMotion.Emergency(responding?MedicalRun:0);
                    var trolley=new Vector3(visit.TrolleyX,.017f,visit.TrolleyZ);
                    var heading=Quaternion.Euler(0,visit.Yaw,0);
                    Put(Piece.Stretcher,trolley,heading,Vector3.one);
                    if(visit.Wheels>.002f)
                        Put(Piece.StretcherLegs,trolley+Vector3.up*(.693f*(1-visit.Wheels)),heading,
                            new Vector3(1,visit.Wheels,1));
                    var van=new Vector3(visit.Van,.016f,CityInteriorMotion.Emergency.Entrance);
                    var face=Quaternion.Euler(0,90,0);
                    Put(Piece.Ambulance,van,face,Vector3.one);
                    for(int side=-1;side<=1;side+=2)
                    {
                        var hinge=van+face*new Vector3(side*.772f,1.083f,-1.914f);
                        float yaw=(side>0?180:0)-side*visit.Doors*84;
                        Put(Piece.MedicDoor,hinge,face*Quaternion.Euler(0,yaw,0),Vector3.one);
                    }
                    if(responding && visit.Flash)
                    {
                        int lamp=Mathf.Repeat(t*4,1)<.5f?1:-1;
                        Put(lamp>0?Piece.FlashRed:Piece.FlashBlue,van+face*new Vector3(.362f*lamp,2.045f,1.169f),
                            face,Vector3.one);
                    }
                    break;
                case CityInteriorUse.Harbour:
                    DrawHarbour(active,t);
                    break;
                case CityInteriorUse.FishShop:
                    WeighFish(active,t);
                    break;
                case CityInteriorUse.Parcel:
                    for(int j=0;j<16;j++)
                    {
                        float x=-3.209f+.394f*(j+Mathf.Repeat(t*1.72f,1));
                        Put(Piece.Belt,x,.726f,.951f);
                    }
                    if(active)
                    {
                        for(int k=0;k<4 && InteriorInputPacks<interiorShift.Left;k++)
                        {
                            float x=-3.07f+5.97f*Mathf.Repeat(t*.121f+k*.25f,1);
                            Inbound(Piece.Parcel,x,.766f,.953f);
                            if(Mathf.Abs(x-.051f)<.223f)Put(Piece.Scanner,.051f,1.174f,.951f);
                        }
                    }
                    StorageRack(false,-2.932f,-3.127f,2);StorageRack(true,2.932f,-3.127f,2,OrdersInHand);
                    break;
                case CityInteriorUse.Granary:
                    if(roundBin)DrawBinGoods(active,t);else WinnowGrain(active,t);
                    break;
                case CityInteriorUse.Depot:
                    StorageRack(false,-2.932f,-3.127f,2);
                    DrawStoreDispatch(Piece.Crate);
                    if(active && interiorShift.Used>interiorShift.Made)Put(Piece.Crate,-3.089f,.145f,.269f);
                    break;
                case CityInteriorUse.Farm:
                    StorageRack(false,-3.193f,-2.638f,3);
                    break;
                case CityInteriorUse.Station:case CityInteriorUse.Metro:
                    DrawConcourse();break;
            }
        }

        void WinnowGrain(bool active,float seconds)
        {
            StorageRack(false,-2.932f,-3.127f,2);
            // Fill the rear bins only from stock left after the receiving rack.
            for(int j=0;j<9;j++)
                Inbound(Piece.Bag,-3.283f+.656f*(j%3-1),.166f+j/3*.553f,2.963f,.937f);
            bool paid=interiorShift.Used>interiorShift.Made;
            bool moving=paid && active && OnTask(0,LabourCycle.Sort);
            float shake=moving?.132f*Mathf.Sin(2*Mathf.PI*seconds/LabourPose.Period(LabourCycle.Sort)):0;
            float progress=BatchProgress;
            var sieve=new Vector3(-2.912f+shake,.824f,.996f);
            Put(Piece.GrainSieve,sieve,Quaternion.identity,Vector3.one);
            if(paid)
            {
                float clean=Ease(.238f,.788f,progress);
                if(clean<.999f)Put(Piece.SiftedGrain,sieve+Vector3.up*.064f,Quaternion.identity,new Vector3(1,1-clean,1));
                if(moving && progress<.785f)
                    Put(Piece.Grain,-2.912f,.236f+.023f*Mathf.Sin(seconds*18),.996f,.377f);
                if(clean>.001f)
                    Put(Piece.SiftedGrain,new Vector3(-2.912f,.108f,.996f),Quaternion.identity,
                        new Vector3(.582f,clean*1.92f,.693f));
            }
            DrawStoreDispatch(Piece.Bag);
        }

        void DrawStoreDispatch(Piece cargo)
        {
            // Reserve the newest item before drawing the older ones. The
            // destination stays in precisely the same socket on handoff.
            int count=Mathf.Min(4,interiorShift.Awaiting);
            if(count==0)return;
            bool carried=OrdersInHand>0;
            Vector3 Shelf(int i)=>new(CityInteriorMotion.StorePorter.RackX(i),
                CityInteriorMotion.StorePorter.RackY(i),CityInteriorMotion.StorePorter.Dispatch);
            for(int i=0;i<count-(carried?1:0);i++)
            {
                Put(cargo,Shelf(i),Quaternion.identity,Vector3.one*.79f);
                InteriorFinishedPacks++;
            }
            if(!carried)return;
            ref var carrier=ref staff[2];
            var lift=new CityInteriorMotion.StorePorter(BatchProgress);
            var start=new Vector3(CityInteriorMotion.StorePorter.X,.721f,CityInteriorMotion.StorePorter.Stack);
            var end=Shelf(count-1);
            LabourPose.Grip(carrier.Task,LabourPose.Playback(carrier.Task,carrier.Stride),out var grip,out _);
            var palm=Quaternion.Euler(0,carrier.Yaw,0)*grip;
            var hands=carrier.At+new Vector3(palm.x/RoomScale.x,palm.y-.173f,palm.z/RoomScale.z);
            var at=Vector3.Lerp(start,hands,lift.Pickup);
            // Set down at the shelf height before reaching past the timber lip.
            var receiving=end;
            receiving.z+=.69f;
            at=Vector3.Lerp(at,receiving,Ease(0,.65f,lift.PutDown));
            at=Vector3.Lerp(at,end,Ease(.65f,1,lift.PutDown));
            Put(cargo,at,Quaternion.identity,Vector3.one*.79f);
        }

        void WeighFish(bool active,float seconds)
        {
            for(int j=0;j<6;j++)
                Inbound(Piece.FishBasket,-3.321f+(j%3-1)*.637f,.169f+j/3*.553f,-2.92f,.928f);
            StorageRack(true,3.273f,-2.92f,3);
            bool paid=interiorShift.Used>interiorShift.Made;
            var tray=new CityInteriorMotion.FishTray(BatchProgress);
            float weight=paid?tray.Weight:0;
            float sway=active && OnTask(0,LabourCycle.Sort)?3.2f*Mathf.Sin(seconds*3.1f):0;
            var q=Quaternion.Euler(0,0,weight*(5.93f+sway));
            var pivot=new Vector3(CityInteriorMotion.FishTray.PivotX,CityInteriorMotion.FishTray.PivotY,
                CityInteriorMotion.FishTray.PivotZ);
            Put(Piece.Scale,pivot,q,Vector3.one);
            for(int s=-1;s<=1;s+=2)
            {
                var offset=new Vector3(s*.499f,-.426f,0);
                var bowl=pivot+q*offset;
                Put(Piece.ScaleBowl,bowl,Quaternion.identity,Vector3.one);
                if(!paid)continue;
                if(s>0)
                {
                    Put(Piece.Metal,bowl+Vector3.up*.032f,Quaternion.identity,Vector3.one*.41f);
                    continue;
                }
                var load=new Vector3(tray.X,tray.Y,tray.Z)+(q*offset-offset);
                Put(Piece.FishBasket,load,Quaternion.identity,Vector3.one*.534f);
            }
        }
    }
}
