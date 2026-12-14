using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum FreightPart
    {
        Cart, Truck, CartWheel, Tyre, DraftHorse, NearLeg, FarLeg, Tail, Timber, Grain, Ore,
        Fruit, Fish, Leather, Food, CartIcon, TruckIcon, LoadedCartIcon, LoadedTruckIcon, Pallet, Stone, Gold, Iron
    }

    // Every part is a shared mesh in metres. +Z is the front. Tyres and the
    // horse use local pivots so turning or tilting on a bridge preserves stance.
    public static partial class TownArchitecture
    {
        static readonly Dictionary<FreightPart,Mesh> transport=new();
        internal static GameObject SupplyVehicle(Transform parent, bool truck) =>
            Instance(parent,truck?"短驳货车":"驮马板车",CarrierIcon(truck,false));

        internal static Mesh CarrierIcon(bool truck,bool loaded) => Carrier(
            truck ? loaded?FreightPart.LoadedTruckIcon:FreightPart.TruckIcon :
                loaded?FreightPart.LoadedCartIcon:FreightPart.CartIcon);

        internal static FreightPart Package(OverlandCargoType cargo) => cargo switch
        {
            OverlandCargoType.Wood=>FreightPart.Timber,
            OverlandCargoType.Fruit=>FreightPart.Fruit,
            OverlandCargoType.Meat=>FreightPart.Food,
            OverlandCargoType.Pelts=>FreightPart.Leather,
            OverlandCargoType.Fish=>FreightPart.Fish,
            OverlandCargoType.Stone=>FreightPart.Stone,
            OverlandCargoType.Gold=>FreightPart.Gold,
            OverlandCargoType.Iron=>FreightPart.Iron,
            _=>FreightPart.Grain
        };

        internal static Mesh Carrier(FreightPart part)
        {
            if(transport.TryGetValue(part,out var old) && old)return old;
            var f=new Form(false);
            const uint pine=0xb57c43,oak=0x78472c,birch=0xd79e59,band=0x45352a,stripe=0xffbf45;
            const uint iron=0x4e5559,rim=0xb3b5a8,rubber=0x252629,ice=0xd3e5da,shade=0x253742;
            const uint white=0xe5dec5, teal=0x276467, dark=0x183f4a, red=0xbb4937, glass=0x396378;
            const uint hide=0x9a5834, sock=0xe5d4aa,hair=0x372828, muzzle=0x594036;
            void Box(float x,float y,float z,float w,float h,float d,uint c)=>f.Box(x,y,z,w,h,d,c);
            void Rod(float x,float y,float z,float x2,float y2,float z2,float r,uint c)=>
                f.Beam(P(x,y,z),P(x2,y2,z2),r,r,c);
            void IronBand(float y,float w,float d,float z,uint color)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    Box(side*w*.5f,y,z,.026f,.046f,d+.03f,color);
                    Box(0,y,z+side*d*.5f,w,.046f,.026f,color);
                }
            }
            void WoodenTray()
            {
                Box(0,0,0,.54f,.047f,.65f,oak);
                for(int side=-1;side<=1;side+=2)
                {
                    for(int j=0;j<3;j++)
                    {
                        Box(side*.263f,.046f+j*.091f,0,.032f,.078f,.66f,j==2?birch:pine);
                        Box(0,.046f+j*.091f,side*.315f,.49f,.078f,.035f,j==2?birch:pine);
                    }
                    foreach(int z in new[]{-1,1}) Box(side*.243f,0,z*.29f,.047f,.324f,.046f,oak);
                }
            }
            switch(part)
            {
                case FreightPart.CartIcon:
                case FreightPart.LoadedCartIcon:
                case FreightPart.TruckIcon:
                case FreightPart.LoadedTruckIcon:
                {
                    bool auto=part==FreightPart.TruckIcon || part==FreightPart.LoadedTruckIcon;
                    bool load=part==FreightPart.LoadedTruckIcon || part==FreightPart.LoadedCartIcon;
                    Box(0,.47f,-.56f,1.6f,.46f,2.56f,auto?teal:oak);
                    Box(0,.94f,-.56f,1.56f,.18f,2.51f,auto?ice:pine);
                    if(load)Box(0,1.10f,-.56f,1.42f,.61f,2.32f,auto?stripe:birch);
                    if(auto)
                    {
                        Box(0,.54f,1.36f,1.7f,.78f,1.25f,teal);
                        Box(0,1.32f,1.36f,1.65f,.57f,1.24f,shade);
                        Box(0,1.88f,1.36f,1.82f,.16f,1.37f,white);
                        Box(0,.84f,2,1.6f,.14f,.06f,ice);
                    }
                    else
                    {
                        Box(0,.68f,1.59f,.76f,.67f,1.6f,hide);
                        Box(0,1.27f,2.23f,.47f,.63f,.73f,hide);
                    }
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(.8f*s,.02f,-1.15f,.24f,.81f,.76f,rubber);
                        if(auto)Box(.8f*s,.02f,1.33f,.24f,.81f,.76f,rubber);
                        else foreach(float z in new[]{1.07f,2.12f}) Box(.23f*s,0,z,.18f,.84f,.17f,hair);
                    }
                    break;
                }
                case FreightPart.Truck:
                    Box(0,.45f,-.04f,1.44f,.23f,4.56f,iron);
                    Box(0,.68f,-.78f,1.96f,.15f,3.28f,dark);
                    for(int n=0;n<7;n++) Box(0,.83f,-2.14f+.455f*n,1.87f,.026f,.44f,pine);
                    Box(0,.72f,1.62f,1.93f,.82f,1.49f,teal);
                    Box(0,1.48f,1.58f,1.81f,.78f,1.35f,shade);
                    Box(0,1.48f,2.26f,1.72f,.68f,.048f,glass);
                    Box(0,2.2f,1.60f,1.99f,.145f,1.53f,white);
                    Box(0,2.1f,2.35f,1.86f,.1f,.18f,dark);
                    Box(0,.54f,2.37f,2.02f,.22f,.18f,rim);
                    Box(0,.79f,2.39f,.94f,.44f,.05f,shade);
                    for(int n=0;n<4;n++)Box(0,.846f+n*.095f,2.425f,.88f,.026f,.021f,rim);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(s*.929f,1.48f,1.62f,.041f,.64f,1.15f,glass);
                        Box(s*.902f,1.41f,1.07f,.12f,.81f,.23f,teal);
                        Box(s*.929f,1.42f,2.23f,.07f,.83f,.09f,white);
                        Box(s*.969f,1.29f,1.38f,.042f,.052f,.21f,rim);
                        Box(s*.978f,1.14f,1.63f,.024f,.076f,1.41f,stripe);
                        Rod(s*.92f,1.55f,2.06f,s*1.12f,1.7f,2.12f,.036f,iron);
                        Box(s*1.13f,1.65f,2.15f,.12f,.254f,.069f,shade);
                        Box(s*.682f,.87f,2.372f,.28f,.204f,.08f,ice);
                        Box(s*.887f,.87f,2.372f,.116f,.204f,.08f,stripe);
                        Box(s*.84f,.49f,-2.376f,.262f,.157f,.06f,red);
                        Box(s*.86f,.4f,-1.89f,.36f,.43f,.073f,rubber);
                        Box(s*.957f,.86f,-.78f,.061f,.51f,3.27f,teal);
                        Box(s*.958f,1.359f,-.78f,.089f,.06f,3.30f,white);
                        for(int j=0;j<6;j++)
                            Box(s*.997f,.84f,-2.356f+.632f*j,.06f,.553f,.066f,dark);
                        Box(s*.15f,1.392f,2.28f,.054f,.073f,.152f,iron);
                        Box(0,.84f,-.78f+s*1.608f,1.88f,.54f,.09f,teal);
                        Box(0,1.36f,-.78f+s*1.608f,1.94f,.053f,.1f,white);
                    }
                    Box(0,.58f,-2.422f,.419f,.118f,.028f,stripe);
                    Box(0,2.34f,1.58f,.71f,.055f,.28f,teal);
                    break;
                case FreightPart.Cart:
                    for(int i=0;i<9;i++)Box((i-4)*.166f,.73f,-.83f,.157f,.081f,2.16f,(i&1)==0?birch:pine);
                    Box(0,.483f,-.83f,1.89f,.132f,.147f,band);
                    Box(0,.678f,.417f,1.19f,.079f,.401f,oak);
                    Box(0,.751f,.455f,1.18f,.022f,.28f,birch);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(s*.48f,.582f,.07f,.11f,.142f,4.32f,oak);
                        for(int n=0;n<4;n++) Box(s*.73f,.797f,-1.805f+n*.676f,.086f,.52f,.082f,oak);
                        for(int n=0;n<3;n++)
                        {
                            Box(s*.75f,.876f+n*.198f,-.83f,.068f,.089f,2.194f,n==0?oak:pine);
                            Box(0,.876f+n*.198f,-.83f+s*1.032f,1.46f,.089f,.068f,n==0?oak:pine);
                        }
                        for(int n=0;n<4;n++)Box(s*.75f,1.275f,-1.805f+n*.676f,.115f,.065f,.106f,band);
                        Rod(s*.48f,.68f,2.19f,s*.392f,1.12f,1.862f,.065f,band);
                        Rod(s*.305f,1.588f,.398f,s*.184f,1.51f,2.449f,.019f,band);
                    }
                    break;
                case FreightPart.Tyre:
                    f.Round(0,-.136f,0,.408f,.408f,.272f,1,rubber,16);
                    f.Round(0,-.146f,0,.264f,.264f,.292f,1,rim,12);
                    f.Round(0,-.158f,0,.187f,.187f,.316f,1,iron,12);
                    f.Round(0,-.182f,0,.094f,.094f,.364f,1,dark,8);
                    for(int i=0;i<6;i++) f.Round(.142f*Mathf.Cos(i*1.0472f),-.17f,.142f*Mathf.Sin(i*1.0472f),.022f,.022f,.34f,1,rim,5);
                    break;
                case FreightPart.CartWheel:
                    for(int i=0;i<16;i++)
                    {
                        float a=i*Mathf.PI/8, b=(i+1)*Mathf.PI/8;
                        float x=Mathf.Cos(a),z=Mathf.Sin(a), x2=Mathf.Cos(b),z2=Mathf.Sin(b);
                        Rod(.502f*x,0,.502f*z,.502f*x2,0,.502f*z2,.103f,oak);
                        Rod(.552f*x,0,.552f*z,.552f*x2,0,.552f*z2,.042f,iron);
                        if((i&1)==0)Rod(0,0,0,x*.505f,0,z*.505f,.059f,birch);
                    }
                    f.Round(0,-.106f,0,.121f,.121f,.212f,1,oak);
                    f.Round(0,-.154f,0,.08f,.08f,.308f,1,iron);
                    break;
                case FreightPart.DraftHorse:
                    // Local origin on ground between the fore and hind legs.
                    f.Round(0,.806f,0,.282f,.686f,.39f,1.22f,hide,10);
                    f.Round(0,1.196f,0,.345f,.837f,.27f,.702f,hide,10);
                    f.Round(0,.781f,-.52f,.317f,.36f,.55f,.91f,hide);
                    f.Round(0,1.33f,-.5f,.285f,.318f,.164f,.585f,hide);
                    f.Beam(P(0,1.1f,.5f),P(0,1.786f,.827f),.378f,.485f,hide);
                    f.Beam(P(0,1.88f,.821f),P(0,1.5f,1.35f),.303f,.32f,hide);
                    f.Beam(P(0,1.58f,1.224f),P(0,1.436f,1.416f),.278f,.251f,muzzle);
                    f.Beam(P(0,1.95f,.93f),P(0,1.63f,1.38f),.081f,.062f,sock);
                    f.Beam(P(0,1.895f,.706f),P(0,1.437f,.248f),.14f,.15f,hair);
                    Box(0,1.41f,-.075f,.606f,.093f,.712f,teal);
                    Box(0,1.502f,-.075f,.614f,.029f,.712f,stripe);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Rod(s*.09f,1.92f,.81f,s*.14f,2.16f,.73f,.095f,hide);
                        Box(s*.158f,1.779f,1.081f,.037f,.055f,.073f,hair);
                        Box(s*.177f,1.805f,1.106f,.013f,.022f,.021f,ice);
                        Rod(s*.17f,1.922f,.824f,s*.14f,1.495f,1.268f,.034f,band);
                        Rod(s*.158f,1.854f,1.067f,s*.31f,1.1f,.53f,.027f,oak);
                        Box(s*.301f,1.032f,-.047f,.105f,.472f,.68f,teal);
                        Box(s*.308f,1.011f,-.047f,.11f,.058f,.69f,stripe);
                        Box(s*.344f,.934f,.042f,.071f,.574f,.107f,band);
                        Box(s*.379f,1.192f,.04f,.049f,.104f,.122f,birch);
                    }
                    break;
                case FreightPart.NearLeg:
                case FreightPart.FarLeg:
                    bool fore=part==FreightPart.NearLeg;
                    float bend=fore?.052f:-.133f;
                    f.Beam(P(0,.03f,0),P(0,-.43f,bend),fore?.151f:.206f,fore?.184f:.219f,hide);
                    Rod(0,-.398f,bend,0,-.798f,-.033f,.112f,hide);
                    Box(0,-.875f,-.03f,.137f,.166f,.142f,sock);
                    Box(0,-.962f,0,.163f,.118f,.224f,hair);
                    break;
                case FreightPart.Tail:
                    Rod(0,.043f,0,0,-.258f,-.181f,.13f,hair);
                    f.Beam(P(0,-.237f,-.16f),P(0,-.78f,-.24f),.153f,.122f,hair);
                    break;
                case FreightPart.Pallet:
                    for(int j=-1;j<=1;j++) Box(j*.29f,0,0,.082f,.109f,.884f,oak);
                    for(int j=-2;j<=2;j++)Box(0,.109f,.174f*j,.76f,.046f,.158f,pine);
                    break;
                case FreightPart.Timber:
                    for(int n=0;n<5;n++)
                    {
                        float x=n<3?(n-1)*.187f:(n-3.5f)*.187f,y=n<3?.11f:.28f;
                        f.Beam(P(x,y,-.374f),P(x,y,.374f),.169f,.171f,oak);
                        f.Beam(P(x,y,-.382f),P(x,y,.382f),.144f,.142f,birch);
                    }
                    IronBand(.096f,.57f,.48f,0,band);
                    for(int s=-1;s<=1;s+=2) Box(0,.341f,.188f*s,.375f,.035f,.042f,band);
                    break;
                case FreightPart.Grain:
                    f.Round(0,0,0,.237f,.238f,.201f,1.18f,0xc7a16c,10);
                    f.Round(0,.2f,0,.278f,.281f,.229f,.391f,0xe5cc95,10);
                    f.Round(0,.411f,0,.11f,.107f,.06f,.86f,oak);
                    f.Round(0,.464f,0,.098f,.1f,.064f,1.38f,0xe5cc95,9);
                    Box(0,.087f,.253f,.099f,.186f,.036f,teal);
                    break;
                case FreightPart.Leather:
                    for(int j=0;j<4;j++)Box((j&1)*.039f,j*.09f,0,.536f,.091f,.666f,(j&1)==0?oak:0x9e5737);
                    for(int j=-1;j<=1;j+=2) Box(j*.162f,0,0,.05f,.377f,.678f,band);
                    break;
                case FreightPart.Stone:
                    // Squared masonry, timber bearers and two binding straps.
                    for(int s=-1;s<=1;s+=2) Box(s*.17f,0,0,.098f,.064f,.74f,oak);
                    for(int row=0;row<2;row++)
                    for(int k=0;k<3;k++)
                        Box(0,.064f+row*.163f,(k-1)*.234f,.54f,.155f,.219f,
                            (k+row)%2==0?0xa49889u:0xb7aea1u);
                    for(int s=-1;s<=1;s+=2)
                        Box(.174f*s,.043f,0,.034f,.354f,.726f,band);
                    break;
                case FreightPart.Gold:
                case FreightPart.Iron:
                    // These are ore shipments, not refined ingots. Differently
                    // coloured veins and crate seals identify the mineral.
                    WoodenTray();
                    bool gold=part==FreightPart.Gold;
                    for(int row=0;row<3;row++)
                    for(int k=0;k<3;k++)
                    {
                        float x=(k-1)*.15f, z=(row-1)*.186f;
                        float top=.337f+((row*3+k*5)%4)*.024f;
                        f.Round(x,.192f,z,.091f,.096f,top-.192f,.57f,
                            gold ? (k==1?0x796550u:0x635447u) : (row==1?0x663f36u:0x563d35u),5);
                        if((k+row)%2==0)
                            Rod(x-.045f,top-.006f,z-.038f,x+.041f,top+.004f,z+.032f,.028f,
                                gold?0xe6af3cu:0xc7663cu);
                    }
                    Box(0,.136f,-.343f,.177f,.125f,.018f,gold?0xe5b24bu:0x8b3723u);
                    break;
                case FreightPart.Fish:
                    WoodenTray();
                    for(int k=0;k<4;k++)
                    {
                        float x=(k-1.5f)*.116f;
                        int flip=(k&1)==0?1:-1;
                        f.Round(x,.249f,.036f*flip,.058f,.194f,.111f,.73f,
                            k<2?0xaac1c1u:0x829ea9u,7);
                        Box(x,.331f,.046f*flip,.054f,.037f,.246f,0x577581);
                        Box(x,.334f,.154f*flip,.028f,.037f,.031f,shade);
                        for(int j=-1;j<=1;j+=2)
                            Rod(x,.306f,-.127f*flip,x+j*.046f,.32f,-.248f*flip,.038f,0x476576);
                    }
                    break;
                case FreightPart.Food:
                    WoodenTray();
                    for(int k=-1;k<=1;k++)
                    {
                        float z=k*.174f;
                        Box(0,.195f,z,.417f,.157f,.137f,k==0?0x973e36u:red);
                        Box(-.072f,.336f,z,.027f,.023f,.14f,0xf2c59e);
                        Box(.091f,.33f,z,.042f,.027f,.14f,0xe6ae92);
                    }
                    break;
                default:
                    WoodenTray();
                    for(int row=0;row<3;row++)
                    for(int col=0;col<3;col++)
                    {
                        float x=(col-1)*.157f,z=(row-1)*.188f;
                        int k=col+3*row;
                        uint pigment=part==FreightPart.Fruit ? k%3==0?0xd99731u:0xb84123u :
                            k%2==0?0x656368u:0x807e79u;
                        f.Round(x,.198f,z,.081f,.104f,.153f+(k%3)*.023f,.61f,pigment,6);
                    }
                    break;
            }
            var mesh=f.Finish("Transit · "+part);
            mesh.hideFlags=HideFlags.HideAndDontSave;
            return transport[part]=mesh;
        }
    }
}
