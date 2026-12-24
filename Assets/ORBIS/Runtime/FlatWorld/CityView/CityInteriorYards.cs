using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // These three sites have no inhabited roof. The kiln opens at the
        // firing chamber, the other two retain their existing street models.
        internal Mesh Yard(CityBuildingKind kind)
        {
            if(kind==CityBuildingKind.Kiln)
            {
                m.Drum(0,0,0,1.7f,.172f,1.7f,0x985c42,8);
                m.Drum(0,.172f,0,1.426f,.034f,1.42f,Coal,8);
                for(int i=0;i<8;i++)
                {
                    float a=i*Mathf.PI/4,b=(i+1)*Mathf.PI/4;
                    var p=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var q=new Vector3(Mathf.Cos(b),0,Mathf.Sin(b));
                    for(int row=0;row<(i is 5 or 6?1:4);row++)
                    {
                        var t=Vector3.up*(.181f+row*.223f);
                        var v=t+Vector3.up*.218f;
                        m.Face(p*1.70f+t,p*1.70f+v,q*1.70f+v,q*1.70f+t,((row+i)&1)==0?0xbe7452:0xb06548);
                        m.Face(p*1.38f+t,q*1.38f+t,q*1.38f+v,p*1.38f+v,0x744131);
                        m.Face(p*1.38f+v,q*1.38f+v,q*1.70f+v,p*1.70f+v,0xcf895e);
                    }
                    if(i is 5 or 7)m.Beam(p*1.38f+Vector3.up*.746f,p*1.70f+Vector3.up*.746f,.11f,.676f,0x965237);
                    m.Beam(p*.408f+Vector3.up*.236f,p*1.201f+Vector3.up*.261f,.136f,.129f,Walnut);
                }
                for(int i=0;i<3;i++)
                for(int j=0;j<4;j++)
                    Bar(1.947f+j*.241f,.132f+i*.239f,-.103f,1.947f+j*.241f,.132f+i*.239f,1.314f,.217f,
                        ((i+j)&1)==0?Pine:Oak);
                m.Drum(-2.128f,0,.136f,.393f,.076f,.397f,Oak,12);
                m.Drum(-2.128f,.071f,.136f,.141f,.626f,.153f,Walnut);
                m.Drum(-2.128f,.686f,.136f,.417f,.118f,.417f,Pine,12);
                Table(-2.088f,1.201f,1.173f,.702f,.661f,Oak);
                Basket(2.368f,.004f,-.671f,.299f);
            }
            else if(kind==CityBuildingKind.Hearth)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    Bar(s*1.079f,.12f,0,0,1.943f,0,.088f,Oak);
                    Basket(3.197f*s,0,-.694f,.354f);
                    Pot(2.413f*s,.005f,-1.081f,.289f,Terra);
                }
                Bar(0,1.892f,0,0,1.302f,0,.052f,Walnut);
                m.Drum(0,.914f,0,.351f,.383f,.493f,Walnut,10);
                m.Drum(0,1.292f,0,.469f,.056f,.456f,Straw,10);
            }
            else
            {
                for(int s=-1;s<=1;s+=2)
                {
                    Box(s*3,.013f,.635f,2.71f,.425f,.854f,Oak);
                    Box(s*3,.438f,.635f,2.51f,.07f,.696f,s==1?Glass:Straw);
                    for(int k=-1;k<=1;k+=2)Box(s*3,.409f,.635f+k*.408f,2.803f,.154f,.097f,Pine);
                }
                for(int i=0;i<4;i++)Basket(6.723f,0,-3.518f+i*.938f,.453f);
            }
            return m.Finish("City / "+kind+" work yard");
        }
    }

    internal sealed partial class LivingCitySurface
    {
        CityBuildingKind? openYard;
        bool BuildYard(CityBuilding b)
        {
            if(b.Kind is not (CityBuildingKind.Kiln or CityBuildingKind.Hearth or CityBuildingKind.Pen) ||
                b.VillageWork!=CountryTrade.None || IsSiteWork(b) || b.Facility!=null)return false;
            openYard=b.Kind;
            var box=Model(b,0,true).bounds;
            RoomScale=new Vector3(lotSize.x/box.size.x,1,lotSize.z/box.size.z);
            floorOffset=-Vector3.Scale(new Vector3(box.center.x,box.min.y,box.center.z),RoomScale);
            roomMesh=new CityInteriorArt(interiorUse,roomEra,interiorStyle,interiorKey,1,1).Yard(b.Kind);
            return true;
        }

        Chore YardTask(int i)
        {
            bool active=interiorShift.Producing;
            if(openYard==CityBuildingKind.Kiln)
                return i==0 ? new(-2.128f,.136f-.69f/RoomScale.z,0,active?LabourCycle.Knead:LabourCycle.Inspect,
                    active?"转轮拉坯":"检视陶轮") : new(1.847f,-.664f,0,LabourCycle.Sort,"整理窑柴");
            if(openYard==CityBuildingKind.Pen)
                return i==0?new(-3,-.207f,0,LabourCycle.Fodder,"整理草料"):new(3,-.207f,0,LabourCycle.Water,"添水清槽");
            if(i==0)return new(0,-1.079f,0,active?LabourCycle.Cook:LabourCycle.Inspect,active?"照看陶釜":"检查火塘");
            return new((i%2==0?-1:1)*(i<=2?2.634f:3.514f),1.21f,180,
                active?LabourCycle.SitMeal:LabourCycle.SitRest,active?"围炉进食":"等候分食");
        }

        void YardLife()
        {
            int start=InteriorMovingParts;
            if(openYard==CityBuildingKind.Kiln)
            {
                Inbound(Piece.Brick,2.357f,.338f,-.71f,.58f);
                for(int i=-1;i<=1;i++)Outbound(Piece.Pot,-2.088f+i*.349f,.662f,1.193f,.472f);
                if(InteriorWorking)
                {
                    Fire(0,.262f,0,1.034f);
                    Steam(.037f,1.022f,0,.61f);
                    Put(Piece.Pot,new Vector3(-2.128f,.811f,.136f),Quaternion.Euler(0,streetTime*108,0),
                        new Vector3(.76f,1+.151f*Mathf.Sin(streetTime*2),.76f));
                }
            }
            else if(openYard==CityBuildingKind.Hearth)
            {
                Fire(0,.427f,0,.754f);
                if(InteriorWorking)Steam(0,1.351f,0,.82f);
            }
            else for(int i=0;i<3;i++)Inbound(Piece.Bag,5.716f,.037f,-3.5f+i*.936f);
            InteriorEffects=Mathf.Max(0,InteriorMovingParts-start-InteriorInputPacks-InteriorFinishedPacks);
        }
    }
}
