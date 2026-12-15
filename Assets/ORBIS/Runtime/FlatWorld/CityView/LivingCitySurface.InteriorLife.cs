using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly Mesh[] interiorProps=new Mesh[(int)Piece.Count];
        readonly float[] roomLit=new float[5];
        internal int ShopAwnings { get; private set; }
        internal int HangingLaundry { get; private set; }
        internal int KitchenPlumes { get; private set; }

        Mesh InteriorProp(Piece piece)
        {
            int i=(int)piece;
            if (!interiorProps[i]) interiorProps[i]=CityInteriorArt.Prop(piece);
            return interiorProps[i];
        }
        void ReleaseInteriorProps()
        {
            for(int i=0;i<interiorProps.Length;i++) DropInteriorMesh(ref interiorProps[i]);
            System.Array.Clear(roomLit,0,roomLit.Length);
        }

        void Put(Piece piece,float x,float y,float z,float scale=1)
        {
            Put(piece,new Vector3(x,y,z),Quaternion.identity,new Vector3(scale,scale,scale));
        }
        void Put(Piece piece,Vector3 at,Quaternion rotation,Vector3 scale)
        {
            Enqueue(InteriorProp(piece),bay*Matrix4x4.TRS(at,rotation,scale));
            InteriorMovingParts++;
        }
        void Link(Piece piece,Vector3 lower,Vector3 upper)
        {
            var v=upper-lower;
            Put(piece,lower,Quaternion.FromToRotation(Vector3.up,v),new Vector3(1,v.magnitude,1));
        }

        // Awnings are attached to the facade and fold over a local-time
        // interval. Cloth ripples around its real rail, not the lot centre.
        void DrawShopfront(CityBuilding b,Vector3 pos,Quaternion rotation,float width,float depth,float height)
        {
            if (b.Landmark!=CityLandmarkKind.None || CityLandmarkPlanner.AdaptedShop(b) || IsSiteWork(b) || width<3.6f || depth<3.4f || height<2.2f) return;
            bool stalls=b.Kind is CityBuildingKind.Market or CityBuildingKind.TradeMarket or CityBuildingKind.Store;
            bool home=b.Kind is CityBuildingKind.House or CityBuildingKind.Rowhouse or CityBuildingKind.Villa or
                CityBuildingKind.Midrise or CityBuildingKind.Slab or CityBuildingKind.Longhouse;
            bool chimney=b.Kind is CityBuildingKind.Kiln or CityBuildingKind.Workshop;
            if(!stalls && !home && !chimney) return;
            uint k=RoomKey(b);
            if(home && (k&3)!=0 && k%9!=0)return;
            int minute=LocalMinute();
            float phase=(k&255)*.086f;
            if(stalls)
            {
                int begin=320+(int)(k%47),end=1115+(int)((k>>6)%52);
                float opened=Ease(begin,begin+23,minute)-Ease(end,end+26,minute);
                var at=pos+rotation*new Vector3(.046f*width,Mathf.Min(2.386f,height*.72f),-.5f*depth+.096f);
                if (frame.Visible(at,2.75f))
                {
                    float pitch=2.77f*Mathf.Sin(streetTime*2.16f+phase);
                    var q=rotation*Quaternion.Euler(-78+64*opened+pitch*opened,0,0);
                    var s=new Vector3(Mathf.Min(1.664f,width*.28f),.75f,.211f+.75f*opened);
                    Enqueue(InteriorProp(k%2==0?Piece.Blind:Piece.Awning),Matrix4x4.TRS(at,q,s));
                    ShopAwnings++;
                }
            }
            else if(home && (k&3)==0 && height>=3.64f && minute>=417 && minute<1110 && StreetRainAmount<.18f)
            {
                float h=Mathf.Min(height*.618f,b.Storeys>1 ? 5.12f:2.745f);
                var at=pos+rotation*new Vector3(-.073f*width,h,-.5f*depth-.263f);
                if(frame.Visible(at,2.12f))
                {
                    var line=Matrix4x4.TRS(at,rotation,Vector3.one);
                    float gust=Mathf.Sin(streetTime*1.72f+phase)*9f+Mathf.Sin(streetTime*2.51f+phase*.6f)*3.1f;
                    Enqueue(InteriorProp(Piece.ClothesRail),line);
                    Enqueue(InteriorProp(Piece.Clothes),line*Matrix4x4.Rotate(Quaternion.Euler(11+gust,0,0)));
                    HangingLaundry++;
                }
            }
            if ((chimney && minute>=360 && minute<1080 || home && k%9==0 && plan.Era<4 &&
                CityInteriorProgram.Day(minute,k)==CityInteriorRoutine.Cook) && frame.PixelsPerMetre>=10)
            {
                var root=pos+rotation*new Vector3(width*.184f,height-.098f,depth*.046f);
                if(!frame.Visible(root,2.84f)) return;
                for(int j=0;j<3;j++)
                {
                    float t=Mathf.Repeat(streetTime*.3f+phase+j/3f,1f);
                    var puff=root+new Vector3(t*t*(.763f+.143f*Mathf.Sin(streetTime+phase)),t*1.854f,.158f*t);
                    var s=Vector3.one*(Mathf.Sin(t*3.14159f)*1.01f+.052f);
                    Enqueue(InteriorProp(Piece.Steam),Matrix4x4.TRS(puff,Quaternion.Euler(0,t*129,-t*32),s));
                }
                KitchenPlumes++;
            }
        }

        partial void DrawUniform(int index,Matrix4x4 model,LabourCycle job)
        {
            var resident=staff[index].Person;
            if (resident.AgeClass!=0 || resident.Record!=null || resident.Outside01>.04f) return;
            bool delivery=(index==1 && interiorUse==CityInteriorUse.Parcel ||
                index==4 && plan.Era>=5 && interiorUse is CityInteriorUse.Restaurant or CityInteriorUse.Coffee or CityInteriorUse.Bakery);
            if (delivery && DispatchRun>.51f)
            {
                Enqueue(InteriorProp(Piece.Pack),model);
                return;
            }
            if (job==LabourCycle.None || LabourPose.Seated(job) || job==LabourCycle.Rest || index>1)return;
            var chest=model*LabourPose.Attachment(resident.Pose,18);
            switch(interiorUse)
            {
                case CityInteriorUse.Bakery:case CityInteriorUse.Coffee:case CityInteriorUse.Restaurant:
                    Enqueue(InteriorProp(Piece.Apron),chest);
                    if(index==0 && plan.Era>=3 && interiorUse!=CityInteriorUse.Coffee)
                        Enqueue(InteriorProp(Piece.Chef),model*LabourPose.Attachment(resident.Pose,34));
                    break;
                case CityInteriorUse.Athletics:
                    Enqueue(InteriorProp(index==0?Piece.JerseyBlue:Piece.JerseyRed),chest);break;
                case CityInteriorUse.Concert:
                    Enqueue(InteriorProp(Piece.EveningSuit),chest);break;
                case CityInteriorUse.Hospital:
                    if(index==0) Enqueue(InteriorProp(Piece.Medic),chest);
                    break;
                case CityInteriorUse.Factory:case CityInteriorUse.Construction:case CityInteriorUse.Parcel:
                    Enqueue(InteriorProp(Piece.Overalls),chest);
                    if(plan.Era>=4 && interiorUse!=CityInteriorUse.Parcel)
                        Enqueue(InteriorProp(Piece.Cap),model*LabourPose.Attachment(resident.Pose,34));
                    break;
                case CityInteriorUse.Forge:case CityInteriorUse.Carpentry:
                    Enqueue(InteriorProp(Piece.Overalls),chest);break;
            }
        }

        void Lamp(int i,bool want,float x,float y,float z,float radius,bool standing=false)
        {
            float t=roomLit[i]=Mathf.MoveTowards(roomLit[i],want ? 1 : 0,streetDelta>0 ? streetDelta*3.4f:1);
            if(t<.02f) return;
            var local=new Vector3(x,y,z);
            bool modern=plan.Era>=4;
            var bulb=standing ? Piece.Candle : modern ? Piece.Pendant:Piece.Amber;
            Put(bulb,local,Quaternion.identity,Vector3.one*(.48f+.52f*t));
            AddLantern(bay.MultiplyPoint3x4(local+Vector3.up*.17f),radius*(.42f+t*.58f));
            InteriorLights++;
        }
        void Steam(float x,float y,float z,float size=1)
        {
            for(int j=0;j<3;j++)
            {
                float t=Mathf.Repeat(streetTime*.471f+j/3f,1);
                float puff=size*Mathf.Max(.025f,Mathf.Sin(Mathf.PI*t));
                var local=new Vector3(x+.181f*size*t*t,y+t*size*.823f,z+size*.093f*Mathf.Sin(2.1f*streetTime+j));
                Put(Piece.Steam,local,Quaternion.Euler(0,t*137,-19*t),Vector3.one*puff);
            }
        }
        void Fire(float x,float y,float z,float scale=1)
        {
            float heat=1+.141f*Mathf.Sin(streetTime*12.13f)+.084f*Mathf.Sin(streetTime*19.04f);
            var local=new Vector3(x,y,z);
            Put(Piece.Flame,local,Quaternion.identity,new Vector3(scale,scale*heat,scale));
            AddLantern(bay.MultiplyPoint3x4(local+Vector3.up*.34f),2.51f*scale*heat);
            InteriorLights++;
        }
        void Spark(float x,float y,float z,float t)
        {
            if(t<=0 || t>=1) return;
            Put(Piece.Sparks,new Vector3(x,y-.38f*t*t,z),Quaternion.Euler(0,t*123,0),Vector3.one*(.241f+1.25f*t));
        }

        void DrawInteriorLife()
        {
            bool night=Town?.IsNight==true || InteriorMinute<360 || InteriorMinute>=1110;
#if UNITY_EDITOR
            if(InteriorMinuteOverride>=0)night=InteriorMinute<360 || InteriorMinute>=1110;
#endif
            bool open=interiorShift.Open && interiorUse!=CityInteriorUse.Residence;
            float leaf=open?72:InteriorDoor*86f;
            Put(Piece.DoorLeaf,new Vector3(-.744f,.028f,-3.884f),Quaternion.Euler(0,-leaf,0),Vector3.one);
            Put(Piece.DoorLeaf,new Vector3(.744f,.028f,-3.884f),Quaternion.Euler(0,180+leaf,0),Vector3.one);
            if (interiorUse==CityInteriorUse.Residence)
            {
                DrawDomestic(night);return;
            }
            Lamp(0,night && open,-2.273f,2.132f,.093f,5.435f);
            Lamp(1,night && open,2.301f,2.134f,1.356f,5.38f);
            DrawProcessing();
        }

        void DrawDomestic(bool night)
        {
            bool kitchen=routine is CityInteriorRoutine.Wash or CityInteriorRoutine.Cook;
            bool dinner=routine is CityInteriorRoutine.Breakfast or CityInteriorRoutine.Dinner;
            bool home=routine is CityInteriorRoutine.Depart or CityInteriorRoutine.Return;
            bool evening=routine==CityInteriorRoutine.Leisure;
            bool sleeping=routine==CityInteriorRoutine.Sleep;
            Lamp(0,night && routine==CityInteriorRoutine.Rise,3.974f,1.066f,3.141f,3.174f,true);
            Lamp(1,night && kitchen,-2.332f,2.142f,1.532f,4.48f);
            Lamp(2,night && (dinner || home),-2.781f,2.103f,-2.155f,4.635f);
            if(plan.Era>=4) Lamp(3,night && evening,2.561f,2.137f,-1.38f,4.331f);
            else Lamp(3,night && evening,3.085f,.901f,-2.611f,4.592f,true);
            Lamp(4,night && home,0,1.973f,-3.609f,3.173f);
            if(sleeping)
            {
                float rise=.997f+.011f*Mathf.Sin(streetTime*1.12f);
                Put(Piece.Quilt,new Vector3(2.51f,.707f,SleeperFoot+.485f/RoomScale.z),
                    Quaternion.identity,new Vector3(1,rise,1/RoomScale.z));
            }
            else if(routine==CityInteriorRoutine.Wash || routine==CityInteriorRoutine.Work && HouseholdMinute<710)
            {
                if(plan.Era>=4)for(int j=0;j<3;j++)
                    Put(Piece.Drop,-1.59f,1.184f-.171f*Mathf.Repeat(streetTime*2.74f+j/3f,1),3.315f,.72f);
            }
            else if(routine==CityInteriorRoutine.Cook)
            {
                Fire(-3.481f,.192f,2.652f,.737f);
                Steam(-3.487f,1.227f,3.113f,.741f);
                Put(Piece.Dough,-3.391f,.886f,.535f,.94f);
            }
            else if(dinner)
            {
                Put(Piece.Meal,-2.837f,.78f,-2.218f,.944f);Steam(-2.832f,.891f,-2.224f,.521f);
            }
            else if(evening)
            {
                if(plan.Era>=4)
                {
                    Put(Piece.Screen,4.166f,.81f,-1.36f);
                    AddLantern(bay.MultiplyPoint3x4(new Vector3(3.944f,1.27f,-1.43f)),1.92f+.176f*Mathf.Sin(streetTime*7));
                    InteriorLights++;
                }
                else Steam(2.778f,.887f,-2.384f,.471f);
            }
        }

        partial void DrawProcessing();
    }
}
