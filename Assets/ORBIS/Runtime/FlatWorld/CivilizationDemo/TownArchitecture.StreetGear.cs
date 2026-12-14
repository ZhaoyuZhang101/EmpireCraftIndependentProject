using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Small accessories built in local metres around an animated attachment.
        // No emissive pigments: the normal city light and shadow passes own them.
        internal static Mesh Wearable(StreetGear kind,string family,bool modern)
        {
            var f=new Form(false);
            const uint gold=0xe1ad46, leaf=0xf5d576, leather=0x674332, edge=0x3e3029;
            const uint jade=0x2a8678, lapis=0x195782, carmine=0x943531, felt=0x283540, linen=0xe2d2a8;
            bool delta=family=="Egypt";
            bool court=family=="Huaxia" || family=="Japan" || family=="Korea";
            uint cloth=delta?lapis:court?felt:carmine;
            void Box(float x,float y,float z,float w,float h,float d,uint c)=>f.Box(x,y,z,w,h,d,c);
            void Rib(float x,float y,float z,float a,float b,float c,float w,uint col)=>
                f.Beam(new Vector3(x,y,z),new Vector3(a,b,c),w,w,col);

            switch(kind)
            {
                case StreetGear.Diadem:
                case StreetGear.Tiara:
                {
                    bool sovereign=kind==StreetGear.Diadem;
                    f.Round(0,0,0,.105f,.125f,.035f,1,gold,12);
                    f.Round(0,.032f,0,.106f,.126f,.014f,1,leaf,12);
                    f.Round(0,.043f,0,.099f,.12f,sovereign?.070f:.03f,.86f,cloth,12);
                    if(sovereign && delta)
                    {
                        for(int side=-1;side<=1;side+=2)
                        {
                            for(int i=0;i<7;i++)
                                Box(side*(.10f+i*.005f),-.036f*i,-.001f,.047f,.038f,.165f-i*.009f,(i&1)==0?lapis:gold);
                            Box(side*.134f,-.236f,.02f,.058f,.022f,.134f,leaf);
                        }
                        f.Round(0,.11f,0,.085f,.103f,.065f,.31f,lapis);
                        Rib(0,.048f,.117f,0,.164f,.093f,.024f,gold);
                        Box(0,.133f,.095f,.049f,.046f,.034f,leaf);
                    }
                    else if(sovereign && court)
                    {
                        Box(0,.106f,0,.254f,.022f,.347f,edge);
                        Box(0,.128f,0,.249f,.009f,.339f,gold);
                        for(int i=-2;i<=2;i++)
                        {
                            Rib(i*.044f,.108f,.166f,i*.044f,-.046f,.166f,.006f,gold);
                            for(int j=0;j<3;j++)Box(i*.044f,-.047f+j*.048f,.166f,.013f,.019f,.014f,j==1?jade:linen);
                        }
                    }
                    else
                    {
                        for(int i=0;i<8;i++)
                        {
                            float a=i*Mathf.PI*.25f;
                            float x=.093f*Mathf.Cos(a), z=.111f*Mathf.Sin(a);
                            float top=sovereign?.128f:.081f;
                            Rib(x,.028f,z,x*1.08f,top,z*1.08f,.022f,gold);
                            f.Round(x*1.08f,top,z*1.08f,.018f,.018f,.026f,.42f,leaf,5);
                        }
                    }
                    Box(0,-.005f,.125f,.044f,.047f,.013f,leaf);
                    Box(0,.002f,.135f,.026f,.031f,.011f,jade);
                    break;
                }
                case StreetGear.Collar:
                    f.Round(0,-.047f,0,.208f,.151f,.111f,.62f,cloth,12);
                    f.Round(0,-.058f,0,.211f,.154f,.026f,.93f,gold,12);
                    f.Round(0,.036f,0,.153f,.111f,.019f,.9f,leaf,12);
                    f.Round(0,-.022f,0,.198f,.145f,.016f,.96f,jade,12);
                    Box(0,-.094f,.154f,.075f,.073f,.026f,gold);
                    Box(0,-.086f,.167f,.047f,.052f,.019f,lapis);
                    Box(0,-.392f,-.151f,.341f,.37f,.043f,carmine);
                    Box(0,-.399f,-.152f,.346f,.024f,.048f,gold);
                    break;
                case StreetGear.Sash:
                    Rib(-.177f,.025f,.102f,.147f,-.378f,.14f,.052f,carmine);
                    Rib(-.147f,.036f,.105f,.162f,-.345f,.14f,.017f,gold);
                    Box(.131f,-.078f,.116f,.057f,.064f,.018f,leaf);
                    break;
                case StreetGear.Order:
                    f.Round(0,-.146f,0,.019f,.019f,.565f,1,leather);
                    for(int i=0;i<3;i++)f.Round(0,.215f+.078f*i,0,.022f,.022f,.020f,1,leaf);
                    f.Round(0,.397f,0,.033f,.033f,.046f,1.44f,gold);
                    f.Round(0,.441f,0,.048f,.048f,.057f,.3f,jade);
                    break;
                case StreetGear.Cap:
                    f.Round(0,0,0,.113f,.13f,.103f,.82f,felt);
                    f.Round(0,.012f,0,.118f,.131f,.018f,1,carmine);
                    if(court) Box(0,.026f,-.033f,.465f,.034f,.058f,felt);
                    Box(0,.018f,.133f,.032f,.035f,.009f,gold);
                    break;
                case StreetGear.Pendant:
                    Box(0,0,0,.066f,.034f,.023f,carmine);
                    Box(0,-.035f,0,.042f,.041f,.024f,gold);
                    break;
                case StreetGear.Book:
                    Box(-.054f,-.142f,0,.048f,.237f,.162f,linen);
                    for(int i=-1;i<=1;i+=2)Box(-.054f+i*.029f,-.152f,0,.012f,.254f,.181f,modern?felt:lapis);
                    Box(-.054f,-.152f,-.085f,.072f,.254f,.016f,leather);
                    Box(-.094f,-.012f,.022f,.006f,.082f,.048f,linen);
                    break;
                case StreetGear.Satchel:
                    Box(0,-.225f,0,.096f,.198f,.242f,leather);
                    Box(.03f,-.127f,0,.06f,.094f,.245f,edge);
                    Box(.069f,-.159f,0,.018f,.054f,.039f,gold);
                    break;
                case StreetGear.Pack:
                    Box(0,-.112f,-.08f,.348f,.438f,.211f,modern?felt:0x7a6235u);
                    Box(0,-.09f,-.203f,.237f,.224f,.075f,leather);
                    Box(0,.21f,-.101f,.359f,.115f,.228f,modern?jade:0x966338u);
                    f.Beam(new Vector3(-.23f,.347f,-.11f),new Vector3(.23f,.347f,-.11f),.132f,.133f,linen);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(s*.123f,-.112f,-.244f,.031f,.475f,.027f,edge);
                        Box(s*.123f,.02f,-.264f,.045f,.051f,.019f,gold);
                        Box(s*.123f,.304f,-.096f,.034f,.127f,.213f,leather);
                        Rib(s*.11f,.277f,-.04f,s*.143f,.239f,.224f,.032f,leather);
                    }
                    break;
            }
            return f.Finish("Resident · "+kind);
        }
    }
}
