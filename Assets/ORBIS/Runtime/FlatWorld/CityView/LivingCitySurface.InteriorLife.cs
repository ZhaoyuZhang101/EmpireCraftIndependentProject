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

        // Indices address the existing Han modern wardrobe. A physician,
        // orderly and patient remain distinguishable through a camera turn.
        int ShiftUniform(int i) => interiorUse switch
        {
            CityInteriorUse.Hospital=>i==0?1:i>=3?5:0,
            CityInteriorUse.Factory or CityInteriorUse.Construction=>8,
            CityInteriorUse.Parcel=>i==1?8:3,
            CityInteriorUse.Office=>i%2==0?1:5,
            CityInteriorUse.Bakery or CityInteriorUse.Coffee or CityInteriorUse.Restaurant=>
                i==0?1:i==1?3:i==4?8:0,
            CityInteriorUse.Supermarket=>i<2?6:0,
            CityInteriorUse.Station or CityInteriorUse.Metro or CityInteriorUse.School=>i==0?5:0,
            _=>0
        };

        partial void DrawUniform(int index,Matrix4x4 model,LabourCycle job)
        {
            var resident=staff[index].Person;
            if (resident.AgeClass!=0 || resident.Record!=null) return;
            bool delivery=(index==1 && interiorUse==CityInteriorUse.Parcel ||
                index==4 && plan.Era>=5 && interiorUse is CityInteriorUse.Restaurant or CityInteriorUse.Coffee or CityInteriorUse.Bakery);
            if(delivery && plan.Era>=5)
            {
                Enqueue(InteriorProp(Piece.Pack),model*actors.UniformSocket(resident,job));
                return;
            }
            bool orderly=index>=4 && interiorUse==CityInteriorUse.Hospital;
            bool assistant=index==2 && interiorUse==CityInteriorUse.Apothecary;
            if (resident.Outside01>.04f || LabourPose.Seated(job) || job==LabourCycle.Rest || index>1 && !orderly && !assistant)return;
            var chest=model*actors.UniformSocket(resident,job);
            switch(interiorUse)
            {
                case CityInteriorUse.Apothecary when index!=1:
                case CityInteriorUse.FishShop:case CityInteriorUse.TeaHouse when TeaKitchen:
                    Enqueue(InteriorProp(Piece.Apron),chest);
                    break;
                case CityInteriorUse.Bakery:case CityInteriorUse.Coffee:case CityInteriorUse.Restaurant:
                    Enqueue(InteriorProp(Piece.Apron),chest);
                    if(index==0 && plan.Era>=3 && interiorUse!=CityInteriorUse.Coffee)
                        Enqueue(InteriorProp(Piece.Chef),model*actors.UniformSocket(resident,job,true));
                    break;
                case CityInteriorUse.Athletics:
                    Enqueue(InteriorProp(index==0?Piece.JerseyBlue:Piece.JerseyRed),chest);break;
                case CityInteriorUse.Concert:
                    Enqueue(InteriorProp(Piece.EveningSuit),chest);break;
                case CityInteriorUse.Hospital:
                    if(index==0 || orderly)
                    {
                        Enqueue(InteriorProp(Piece.Medic),chest);
                        Enqueue(InteriorProp(Piece.ScrubCap),model*actors.UniformSocket(resident,job,true));
                    }
                    break;
                case CityInteriorUse.Factory:case CityInteriorUse.Construction:case CityInteriorUse.Parcel:
                    Enqueue(InteriorProp(Piece.Overalls),chest);
                    if(plan.Era>=4 && interiorUse!=CityInteriorUse.Parcel)
                        Enqueue(InteriorProp(Piece.Cap),model*actors.UniformSocket(resident,job,true));
                    break;
                case CityInteriorUse.StoneYard:case CityInteriorUse.Forge:case CityInteriorUse.Carpentry:
                    Enqueue(InteriorProp(Piece.Overalls),chest);break;
            }
        }

        void Lamp(int i,bool want,float x,float y,float z,float radius,bool standing=false)
        {
            float t=roomLit[i]=Mathf.MoveTowards(roomLit[i],want ? 1 : 0,streetDelta>0 ? streetDelta*3.4f:1);
            if(t<.02f) return;
            var local=new Vector3(x,y,z);
            bool modern=roomEra>=5 || roomEra==4 && interiorUse is not (CityInteriorUse.Residence or CityInteriorUse.Civic);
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
#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
            if(InteriorMinuteOverride>=0)night=InteriorMinute<360 || InteriorMinute>=1110;
#endif
            bool open=interiorShift.Open && interiorUse!=CityInteriorUse.Residence;
            if(openYard.HasValue){YardLife();return;}
            if(roundBin)
            {
                DrawBinDoors(open,night && open);
                DrawProcessing();
                return;
            }
            if(roomDeck.Sides==0)
            {
                float leaf=open?72:InteriorDoor*86f;
                Put(Piece.DoorLeaf,new Vector3(doorX-.744f,.028f,-3.884f),Quaternion.Euler(0,-leaf,0),Vector3.one);
                Put(Piece.DoorLeaf,new Vector3(doorX+.744f,.028f,-3.884f),Quaternion.Euler(0,180+leaf,0),Vector3.one);
            }
            if (interiorUse==CityInteriorUse.Residence)
            {
                if(HearthHome)DrawHearthLife(night);else DrawDomestic(night);
                return;
            }
            if(interiorUse==CityInteriorUse.Civic && roomEra<=1)
            {
                if(open)Fire(0,.187f,-.66f,.843f);
            }
            else
            {
                Lamp(0,night && open,-2.273f,2.132f,.093f,5.435f);
                Lamp(1,night && open,2.301f,2.134f,1.356f,5.38f);
            }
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
            Lamp(2,night && (dinner || home),DiningX,2.103f,-2.155f,4.635f);
            if(roomEra>=5) Lamp(3,night && evening,2.561f+StudyOffset,2.137f,-1.38f,4.331f);
            else Lamp(3,night && evening,3.085f+StudyOffset,.901f,-2.611f,4.592f,true);
            Lamp(4,night && home,doorX,1.973f,-3.609f,3.173f);
            if(sleeping)
            {
                float rise=.997f+.011f*Mathf.Sin(streetTime*1.12f);
                Put(Piece.Quilt,new Vector3(2.51f,roomEra==1?.511f:.707f,SleeperFoot+.485f/RoomScale.z),
                    Quaternion.identity,new Vector3(1,rise,1/RoomScale.z));
            }
            else if(routine==CityInteriorRoutine.Wash || routine==CityInteriorRoutine.Work && HouseholdMinute<710)
            {
                if(roomEra>=5)for(int j=0;j<3;j++)
                    Put(Piece.Drop,-1.59f,1.184f-.171f*Mathf.Repeat(streetTime*2.74f+j/3f,1),3.315f,.72f);
            }
            else if(routine==CityInteriorRoutine.Cook)
            {
                if(roomEra<5)Fire(-3.481f,.192f,roomEra==1?2.481f:2.652f,.692f);
                Steam(-3.487f,1.227f,3.113f,.741f);
                Put(Piece.Dough,-3.094f,.886f,.575f,.94f);
            }
            else if(dinner)
            {
                Put(Piece.Meal,DiningX,.78f,-2.218f,.944f);Steam(DiningX,.891f,-2.224f,.521f);
            }
            else if(evening)
            {
                if(roomEra>=5)
                {
                    Put(Piece.Screen,4.166f,.81f,-1.36f);
                    AddLantern(bay.MultiplyPoint3x4(new Vector3(3.944f,1.27f,-1.43f)),1.92f+.176f*Mathf.Sin(streetTime*7));
                    InteriorLights++;
                }
                else if(roomEra==1)
                {
                    var loom=new CityInteriorMotion.Loom(Mathf.Repeat(streetTime/CityInteriorMotion.Loom.Period,1));
                    Put(Piece.Shuttle,3.431f+.58f*loom.Shuttle,1.171f,-.623f,.72f);
                }
                else Steam(2.778f+StudyOffset,.887f,-2.384f,.471f);
            }
        }

        partial void DrawProcessing();
    }
}
