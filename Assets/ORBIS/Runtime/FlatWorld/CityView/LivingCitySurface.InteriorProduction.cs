using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal int InteriorInputPacks {get;private set;}
        internal int InteriorFinishedPacks {get;private set;}
        internal int InteriorEffects {get;private set;}
        internal bool InteriorWorking => interiorShift.Producing && staffCount>0 && !commuters;
        bool OnTask(int slot,LabourCycle job) => slot<staffCount && staff[slot].Person.Drawn && staff[slot].Person.Motion!=TownStreetMotion.Walk &&
            (slot!=0 || InteriorPose==job);
        bool WetMill => plan.City.Field.WaterDistanceAt(OpenRoom.Centre)<128f;
        bool ForkLoaded => DispatchRun<.56f;
        float ForkPosition => 2.91f-2.186f*(Ease(.14f,.46f,DispatchRun)-Ease(.62f,.92f,DispatchRun));

        void StorageRack(bool dispatch,float x,float z,int n)
        {
            var item=dispatch ? interiorUse switch
            {
                CityInteriorUse.Weave=>Piece.Cloth, CityInteriorUse.Mill=>Piece.Bag,
                CityInteriorUse.Forge or CityInteriorUse.Factory=>Piece.Metal, CityInteriorUse.Pottery=>Piece.Pot,
                CityInteriorUse.Parcel=>Piece.Parcel, CityInteriorUse.Construction=>Piece.Brick, _=>Piece.Crate
            } : interiorRecipe.Commodity switch
            {
                CityInteriorInput.Grain=>Piece.Bag,CityInteriorInput.Iron=>Piece.Metal,
                CityInteriorInput.Pelts=>Piece.Cloth,CityInteriorInput.Stone=>Piece.Brick,_=>Piece.Crate
            };
            int pending=dispatch ? interiorShift.Awaiting:interiorShift.Left;
            for(int i=0;i<Mathf.Min(pending,n*2);i++)
            {
                float dx=(i%n-.5f*(n-1))*.541f;
                Put(item,x+dx,.169f+(i/n)*.552f,z,n==3?.813f:.732f);
                if(dispatch) InteriorFinishedPacks++;else InteriorInputPacks++;
            }
        }

        partial void DrawProcessing()
        {
            InteriorEffects=InteriorFinishedPacks=InteriorInputPacks=0;
            bool active=InteriorWorking;
            float t=active ? streetTime : 0;
            int before=InteriorMovingParts;
            switch(interiorUse)
            {
                case CityInteriorUse.Mill:case CityInteriorUse.Forge:case CityInteriorUse.Weave:
                case CityInteriorUse.Factory:case CityInteriorUse.Pottery:case CityInteriorUse.Carpentry:
                case CityInteriorUse.Construction:
                    StorageRack(false,-3.61f,-2.781f,3); StorageRack(true,3.18f,-3.027f,3);
                    DrawWorkshopMotion(active,t);break;
                case CityInteriorUse.Bakery:case CityInteriorUse.Restaurant:case CityInteriorUse.Coffee:
                case CityInteriorUse.Bazaar:case CityInteriorUse.TeaHouse:case CityInteriorUse.Supermarket:
                    DrawServiceMotion(active,t);break;
                case CityInteriorUse.Concert:case CityInteriorUse.Athletics:case CityInteriorUse.Observation:
                    DrawVenueMotion(active,t);break;
                default: DrawPublicMotion(active,t);break;
            }
            InteriorEffects=InteriorMovingParts-before-InteriorFinishedPacks-InteriorInputPacks;
        }

        void DrawWorkshopMotion(bool active,float t)
        {
            switch(interiorUse)
            {
                case CityInteriorUse.Mill:
                    float angle=(WetMill ? -33.4f:47.2f)*t;
                    Put(WetMill?Piece.WaterWheel:Piece.WindWheel,new Vector3(-2.766f,1.528f,2.741f),
                        Quaternion.Euler(0,0,angle),Vector3.one);
                    Put(Piece.Millstone,new Vector3(.013f,.841f,1.426f),Quaternion.Euler(0,-angle*2.65f,0),Vector3.one);
                    if (!active)break;
                    if(OnTask(0,LabourCycle.Pour))
                        Put(Piece.Grain,-.383f,1.509f+.12f*Mathf.Sin(t*14),1.238f,.87f);
                    Put(Piece.Grain,.019f,.131f+.048f*Mathf.Sin(t*24.71f),.281f,.702f);
                    Put(Piece.Bag,.06f,.018f,.25f,.674f);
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
                    if(RoomBeat>.763f) Steam(2.046f,.763f,1.461f);
                    break;
                case CityInteriorUse.Weave:
                    Put(Piece.Shuttle,new Vector3(.919f*Mathf.Sin(2*Mathf.PI*t/1.026f),1.108f,1.069f),
                        Quaternion.Euler(0,0,3.1f*Mathf.Sin(t*6.1f)),Vector3.one);
                    if(active)Put(Piece.Cloth,3.357f,.778f,2.373f,.824f);
                    break;
                case CityInteriorUse.Factory:
                    AnimateAssemblyLine(active,t);break;
                case CityInteriorUse.Pottery:
                    if(!active)break;
                    Fire(-2.972f,.164f,1.192f,.966f);
                    Put(Piece.Pot,new Vector3(.009f,.81f,1.045f),Quaternion.Euler(0,t*128,0),
                        new Vector3(1+.097f*Mathf.Sin(3.1f*t),1.391f+.345f*Mathf.Sin(3.37f*t),1));
                    break;
                case CityInteriorUse.Carpentry:
                    if (active && OnTask(0,LabourCycle.Build))
                        Put(Piece.Grain,.455f,.952f,.759f,.41f+.239f*Mathf.Sin(t*7.41f));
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

        void AnimateAssemblyLine(bool active,float t)
        {
            // The two links meet at the solved elbow; the weld head always
            // follows a moving workpiece until the arm returns to pick-up.
            float u=Mathf.Repeat(t*.34f,1);
            float along=(u-.5f)*1.701f;
            for(int i=0;i<19;i++)Put(Piece.Belt,-3.37f+.356f*(i+Mathf.Repeat(u*5,1)),.849f,1.339f);
            if(active)
            {
                for(int i=-2;i<=2;i++)
                {
                    float x=along+i*1.701f;
                    if(Mathf.Abs(x)<=3.294f) Put(Piece.Metal,x,.888f,1.332f);
                }
            }
            var shoulder=new Vector3(0,.887f,2.944f);
            float recovering=Ease(.68f,.819f,u)*(1-Ease(.897f,1,u));
            var tip=new Vector3(along*(1-recovering),active?1.399f+.399f*recovering:1.714f,1.341f);
            var line=tip-shoulder;
            float half=line.magnitude*.5f;
            var bend=Vector3.ProjectOnPlane(Vector3.up,line).normalized;
            var elbow=(shoulder+tip)*.5f+bend*Mathf.Sqrt(Mathf.Max(.035f,1.215f*1.215f-half*half));
            Link(Piece.Robot,shoulder,elbow);Link(Piece.Robot,elbow,tip);
            Put(Piece.Joint,elbow,Quaternion.Euler(0,0,90),Vector3.one);
            Put(Piece.WeldTip,tip.x,tip.y,tip.z);
            if(active && u>.266f && u<.62f)
            {
                Put(Piece.WeldGlow,tip.x,1.164f,tip.z,.975f);
                Spark(tip.x,1.167f,tip.z,Mathf.Repeat(t*4.526f,1));
            }
            var side=Quaternion.Euler(0,-90,0);
            float xFork=active?ForkPosition:2.913f;
            Put(Piece.Truck,new Vector3(-2.371f,.031f,-1.384f),side,Vector3.one);
            Put(Piece.Forklift,new Vector3(xFork,.031f,-1.389f),side,Vector3.one);
            float y=active?.254f+.925f*(Ease(0,.264f,DispatchRun)-Ease(.655f,.898f,DispatchRun)):.171f;
            Put(Piece.Fork,new Vector3(xFork-.731f,y,-1.389f),side,Vector3.one);
            if(active)
            {
                if(ForkLoaded) Put(Piece.Crate,xFork-1.225f,y+.074f,-1.389f,1.096f);
                else Put(Piece.Crate,-.971f,1.178f,-1.389f,1.096f);
            }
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
                if(active)
                {
                    Put(Piece.QueueCart,-1.436f,.004f,CartZ()+.936f);
                    Put(Piece.Packet,-.883f+1.311f*Mathf.Repeat(t*.293f,1),.968f,1.005f);
                    if(Mathf.Repeat(t*.293f,1)>.692f)Put(Piece.Scanner,.071f,1.202f,1.018f,.61f);
                }
                return;
            }
            if(interiorUse==CityInteriorUse.Bazaar || plan.Era<4)
            {
                float degree=active ? 9.67f*Mathf.Sin(t*2.17f):0;
                var q=Quaternion.Euler(0,0,degree);
                var pivot=new Vector3(1.194f,1.733f,.781f);
                Put(Piece.Scale,pivot,q,Vector3.one);
                for(int i=-1;i<=1;i+=2)
                    Put(Piece.ScaleBowl,pivot+q*new Vector3(i*.499f,-.426f,0),Quaternion.identity,Vector3.one);
            }
            if(!active) return;
            switch(interiorUse)
            {
                case CityInteriorUse.Bakery:
                    float pulse=Mathf.Cos(t*2*Mathf.PI/LabourPose.Period(LabourCycle.Knead));
                    Put(Piece.Dough,new Vector3(.011f,.867f,2.739f),Quaternion.identity,
                        new Vector3(.96f-.162f*pulse,.81f+.238f*pulse,1.115f));
                    Fire(-2.756f,.741f,2.265f,1.094f);
                    Put(Piece.Bread,-2.781f,.855f,2.107f);
                    if(FoodRun>.72f) Steam(-2.843f,1.039f,2.162f,.691f);
                    break;
                case CityInteriorUse.Restaurant:
                    Fire(-2.445f,.179f,2.503f,.789f); Steam(-2.435f,1.222f,3.003f,.863f);
                    Put(Piece.Meal,.468f,.949f,.753f);
                    break;
                case CityInteriorUse.Coffee:
                    float q=Mathf.Repeat(t*.391f,1);
                    if(q>.23f && q<.791f)Put(Piece.Drop,-1.704f,1.261f-.112f*q,2.786f);
                    Steam(-1.102f,1.197f,2.759f,.52f);
                    Put(Piece.Tureen,.269f,.94f,.697f,.82f);
                    break;
                case CityInteriorUse.TeaHouse:
                    Steam(1.667f,.948f,3.216f,.517f);
                    Put(Piece.Tureen,-1.839f,.938f,.712f);
                    break;
            }
        }

        float CartZ()=>Mathf.Lerp(-3.33f,-.589f,Bounce(TrolleyRun));

        void DrawPublicMotion(bool active,float t)
        {
            switch(interiorUse)
            {
                case CityInteriorUse.Academy:
                    if(active)Put(Piece.Paper,-.922f,.923f,1.566f);
                    break;
                case CityInteriorUse.School:
                    if(active && SchoolRun>.72f)
                    {
                        float u=Mathf.Repeat(t*.677f,1);
                        float arc=4*u*(1-u);
                        Put(Piece.CourtBall,3.326f+.751f*Bounce(u),1.109f+1.236f*arc,.052f);
                    }
                    break;
                case CityInteriorUse.Apothecary:
                    if(active)
                    {
                        Steam(3.036f,1.189f,3.112f,.832f);
                        Fire(3.04f,.181f,2.578f,.659f);
                    }
                    break;
                case CityInteriorUse.Hospital:
                    float z=StretcherZ();
                    Put(Piece.Stretcher,0,.017f,z);
                    float at=-2.107f+.454f*(Ease(.05f,.263f,MedicalRun)-Ease(.78f,.98f,MedicalRun));
                    Put(Piece.Ambulance,2.803f,.016f,at);
                    if(active && (MedicalRun<.323f || MedicalRun>.77f))
                    {
                        int side=Mathf.Repeat(t*4,1)<.5f?1:-1;
                        Put(side>0?Piece.FlashRed:Piece.FlashBlue,2.802f+.362f*side,2.061f,at+1.169f);
                    }
                    break;
                case CityInteriorUse.Harbour:
                    float moor=active?Ease(.08f,.379f,DispatchRun)-Ease(.726f,.962f,DispatchRun):1;
                    var ferry=new Vector3(Mathf.Lerp(-2.63f,-.517f,moor),.118f+.033f*Mathf.Sin(t*2.3f),2.292f-.285f*moor);
                    Put(Piece.Ferry,ferry,Quaternion.Euler(1.68f*Mathf.Sin(t*2.16f),0,0),Vector3.one);
                    for(int n=0;n<4;n++) Put(Piece.Wake,-3.168f+1.902f*n,.061f,3.326f+.156f*Mathf.Sin(t*2.03f+n));
                    if(active) Put(Piece.Crate,ferry.x+.15f,ferry.y+.531f,ferry.z,.786f);
                    break;
                case CityInteriorUse.Parcel:
                    for(int j=0;j<16;j++)
                    {
                        float x=-3.209f+.394f*(j+Mathf.Repeat(t*1.72f,1));
                        Put(Piece.Belt,x,.726f,.951f);
                    }
                    if(active)
                    {
                        for(int k=0;k<4;k++) Put(Piece.Parcel,-3.07f+5.97f*Mathf.Repeat(t*.121f+k*.25f,1),.766f,.953f);
                        Put(Piece.Scanner,.051f,1.242f,.951f);
                    }
                    StorageRack(false,-2.932f,-3.127f,2);StorageRack(true,2.932f,-3.127f,2);
                    break;
                case CityInteriorUse.Granary:case CityInteriorUse.Depot:
                    StorageRack(false,-2.932f,-3.127f,2);StorageRack(true,2.932f,-3.127f,2);
                    if(active)Put(interiorUse==CityInteriorUse.Granary?Piece.Bag:Piece.Crate,-3.089f,.145f,.269f);
                    break;
                case CityInteriorUse.Farm:
                    StorageRack(false,-3.193f,-2.638f,3);
                    break;
                case CityInteriorUse.Station:case CityInteriorUse.Metro:
                    if(ServingRail && rail.Travel<CityStreetRail.HalfTrain)
                    {
                        float travel=.442f*(rail.Centre-rail.Platform)/CityStreetRail.HalfTrain;
                        var atTrain=new Vector3(travel,.137f,2.674f);
                        Put(Piece.Carriage,atTrain,Quaternion.identity,Vector3.one);
                        float slide=rail.Doors?Ease(0,.876f,rail.Pause)-Ease(6.124f,7,rail.Pause):0;
                        for(int door=-1;door<=1;door+=2)
                        for(int s=-1;s<=1;s+=2)
                            Put(Piece.SlidingDoor,travel+1.879f*door+s*(.263f+.515f*slide),.603f,1.83f);
                    }
                    break;
            }
        }
    }
}
