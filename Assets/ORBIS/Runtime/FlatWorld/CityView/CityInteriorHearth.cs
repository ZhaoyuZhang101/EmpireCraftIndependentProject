using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    // A single room with a clear central aisle. Props, poses and the opening
    // of the door use the same stations, including in the elongated clan hall.
    internal static class HearthPlan
    {
        internal static float SeatingShift(float entry)=>entry>0?-1.16f:0;
        internal const float BedX=2.02f,BedZ=1.05f,PotX=-1.41f,PotZ=1.42f,
            MealX=-2.075f,MealZ=-1.393f,SeatZ=-2.205f,MatTop=.276f,RackZ=2.828f;
    }

    internal sealed partial class CityInteriorArt
    {
        void Basket(float x,float y,float z,float radius)
        {
            m.Drum(x,y,z,radius*.77f,radius*1.33f,radius,0xad713e,10,0xc1884a);
            for(int i=0;i<4;i++)m.Rim(x,y+(.24f+.34f*i)*radius,z,radius*(.81f+.052f*i),.043f,.039f,Straw,10);
            m.Drum(x,y+1.326f*radius,z,radius*.89f,.038f,radius*.764f,Flour,9);
        }

        void HearthDwelling()
        {
            const float x=HearthPlan.PotX,z=HearthPlan.PotZ;
            // A banked fire pit, blackened tripod and suspended clay pot.
            m.Drum(x,.007f,z,.829f,.052f,.807f,0x594238,12);
            for(int i=0;i<11;i++)
            {
                float a=i*(Mathf.PI*2/11);
                if(Mathf.Sin(a)<-.82f)continue; // leave the cook a clear stance
                m.Drum(x+.713f*Mathf.Cos(a),.021f,z+.713f*Mathf.Sin(a),.209f,.175f+(i%3)*.033f,.152f,
                    i%2==0?0x827362:0xa0917a,6);
            }
            for(int j=0;j<3;j++)
            {
                float a=j*2*Mathf.PI/3+Mathf.PI*.5f;
                float dx=Mathf.Cos(a),dz=Mathf.Sin(a);
                Bar(x-dx*.462f,.126f+j*.043f,z-dz*.462f,x+dx*.462f,.166f+j*.043f,z+dz*.462f,.126f,Walnut);
                Bar(x+dx*.751f,.175f,z+dz*.751f,x-dx*.16f,1.884f,z-dz*.16f,.071f,Oak);
            }
            Bar(x,.99f,z,x,1.773f,z,.035f,Coal);
            for(int j=-1;j<=1;j+=2)
                Bar(x,1.162f,z,x+j*.326f,.875f,z,.041f,Coal);
            m.Drum(x,.523f,z,.208f,.261f,.361f,0x543a2c,11);
            m.Drum(x,.784f,z,.358f,.145f,.281f,0x924e31,11);
            m.Drum(x,.926f,z,.243f,.016f,.225f,0xd19644,11);

            // Hand-bound reed mat with stitched hides and rolled headrests.
            const float bx=HearthPlan.BedX,bz=HearthPlan.BedZ;
            Box(bx,.022f,bz,2.176f,.111f,2.719f,Oak);
            for(int row=0;row<13;row++)Box(bx,.133f,bz+(row-6)*.203f,2.17f,.063f,.194f,row%2==0?Straw:Pine);
            for(int j=-1;j<=1;j+=2)
            {
                Box(bx+j*.813f,.194f,bz,.081f,.018f,2.61f,Walnut);
                Box(bx+j*.484f,.192f,bz-.13f,.969f,.084f,1.93f,j<0?0xd7b278:0xb77c51);
                Bar(bx+j*.446f-.359f,.29f,bz+.954f,bx+j*.446f+.359f,.29f,bz+.954f,.19f,Canvas);
            }
            HearthTextiles();
            // Work ledge with a carved basin, grain and hanging bundles.
            Table(-3.574f,.24f,1.059f,1.875f,.768f,Oak);
            m.Drum(-3.52f,.77f,.618f,.3f,.206f,.415f,Terra,9);
            m.Drum(-3.52f,.976f,.618f,.332f,.009f,.334f,Glass,9);
            Basket(-3.594f,.769f,-.299f,.265f);
            // Inside the apothem of the shortest wall, including the
            // corner opposite the door when the furniture is mirrored.
            const float rack=HearthPlan.RackZ;
            Table(-1.461f,rack,1.837f,.422f,.786f,Pine);
            for(int side=-1;side<=1;side+=2)Post(-1.461f+side*.867f,rack,1.79f,Oak,.087f);
            Box(-1.461f,1.707f,rack,1.936f,.099f,.117f,Walnut);
            for(int i=0;i<6;i++)
            {
                float u=-2.17f+i*.28f;
                Box(u,1.345f,rack,.029f,.37f,.027f,Canvas);
                m.Drum(u,1.068f,rack,.129f,.344f,.064f,i%3==0?Terra:i%3==1?Leaf:Straw,6);
            }
            const float tx=HearthPlan.MealX,tz=HearthPlan.MealZ;
            DiningTable(tx,tz,true);
            for(int s=-1;s<=1;s+=2)
            {
                DiningSeat(tx+s*.492f,HearthPlan.SeatZ);
                Bowl(tx+s*.493f,.77f,tz,s<0?Straw:Apple);
            }
            float shift=HearthPlan.SeatingShift(entry);
            HomeMat(1.928f+shift,-1.793f,2.04f,1.636f,textile,true);
            Stool(1.445f+shift,-2.137f);Stool(2.495f+shift,-2.137f);
            m.Drum(1.954f+shift,.051f,-1.27f,.371f,.407f,.312f,Walnut,9);
            Bowl(1.954f+shift,.459f,-1.27f,Apple);
            Pot(3.83f,0,.527f,.389f,Terra);Basket(3.685f,0,-.551f,.35f);
            if(longHall)
            {
                // Sleeping platforms in the end bays, with storage below.
                for(int s=-1;s<=1;s+=2)
                {
                    for(int i=-1;i<=1;i+=2)
                    {
                        Post(s*3.11f,i*3.34f,2.183f,Oak,.171f);
                        Box(s*3.11f,1.49f,i*3.34f,.186f,.205f,.192f,Terra);
                        Box(s*3.97f,0,i*2.55f,1.392f,.307f,2.047f,Oak);
                        Box(s*3.97f,.307f,i*2.55f,1.34f,.119f,1.986f,Straw);
                        Box(s*3.97f,.427f,i*2.211f,1.313f,.076f,1.047f,textile);
                        Box(s*3.97f,.427f,i*3.217f,.838f,.108f,.271f,Canvas);
                    }
                }
            }
        }
    }

    internal sealed partial class LivingCitySurface
    {
        float HearthFoot=>HearthPlan.BedZ+.955f-1.53f/RoomScale.z;

        Chore HearthTask(int i)
        {
            float side=i==0?-1:1;
            switch(routine)
            {
                case CityInteriorRoutine.Sleep:
                    return new(HearthPlan.BedX+side*.419f,HearthFoot,0,LabourCycle.Rest,"铺席 · 就寝",HearthPlan.MatTop+.15f);
                case CityInteriorRoutine.Rise:
                    return new(1.435f+i*1.1f,-.671f,0,LabourCycle.Sort,"收拾铺席");
                case CityInteriorRoutine.Cook:
                    return i==0?new(HearthPlan.PotX,HearthPlan.PotZ-.743f/RoomScale.z,0,LabourCycle.PotStir,"火塘 · 搅拌陶釜"):
                        new(-1.921f,HearthPlan.RackZ-.618f/RoomScale.z,0,LabourCycle.Knead,"和面备粮");
                case CityInteriorRoutine.Wash:case CityInteriorRoutine.Work:
                    return i==0?new(-2.811f,.622f,-90,LabourCycle.Wash,"陶盆 · 打水洗涤"):
                        new(-2.769f,-.266f,-90,LabourCycle.Sort,"挑拣谷物");
                case CityInteriorRoutine.Breakfast:case CityInteriorRoutine.Dinner:
                    return new(HearthPlan.MealX+side*.492f,HearthPlan.SeatZ,0,LabourCycle.SitMeal,"木案 · 分食");
                case CityInteriorRoutine.Depart:case CityInteriorRoutine.Return:
                    if(i==0 && staffCount>1)return new(-1.371f,-.678f,180,LabourCycle.Sort,"收拾陶碗");
                    return AcrossThreshold();
                default:
                    return new(1.97f+side*.525f+HearthPlan.SeatingShift(doorX),-2.137f,0,LabourCycle.SitRest,"火塘边 · 闲谈");
            }
        }

        void DrawHearthLife(bool night)
        {
            const float x=HearthPlan.PotX,z=HearthPlan.PotZ;
            bool cook=routine==CityInteriorRoutine.Cook;
            if(routine==CityInteriorRoutine.Sleep)
            {
                Put(Piece.Quilt,new Vector3(HearthPlan.BedX,HearthPlan.MatTop,HearthFoot+.481f/RoomScale.z),
                    Quaternion.identity,new Vector3(1,.91f+.012f*Mathf.Sin(streetTime),1/RoomScale.z));
                return;
            }
            if(cook || night || routine==CityInteriorRoutine.Leisure)Fire(x,.218f,z,cook?.777f:.48f);
            if(cook)
            {
                Steam(x,.942f,z,.78f);
                Put(Piece.Dough,-1.918f,.81f,HearthPlan.RackZ-.014f,.68f);
            }
            if(routine is CityInteriorRoutine.Breakfast or CityInteriorRoutine.Dinner)
            {
                Put(Piece.Meal,HearthPlan.MealX,.784f,HearthPlan.MealZ,.81f);
                Steam(HearthPlan.MealX,.86f,HearthPlan.MealZ,.441f);
            }
        }
    }
}
