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
            const uint jade=0x2a8678, lapis=0x195782, felt=0x283540, linen=0xe2d2a8;
            void Box(float x,float y,float z,float w,float h,float d,uint c)=>f.Box(x,y,z,w,h,d,c);
            void Rib(float x,float y,float z,float a,float b,float c,float w,uint col)=>
                f.Beam(new Vector3(x,y,z),new Vector3(a,b,c),w,w,col);

            var style=family=="Korea" ? CultureStyle.Huaxia : StyleOf(family);
            switch(kind)
            {
                case StreetGear.Diadem:
                case StreetGear.Tiara:
                case StreetGear.Cap:
                    new CourtHeadwear(f, kind, style).Build();
                    break;
                case StreetGear.Collar:
                case StreetGear.Sash:
                case StreetGear.Pendant:
                    new CourtDress(f,style).Build(kind);
                    break;
                case StreetGear.Order:
                    f.Round(0,-.146f,0,.019f,.019f,.565f,1,leather);
                    for(int i=0;i<3;i++)f.Round(0,.215f+.078f*i,0,.022f,.022f,.020f,1,leaf);
                    f.Round(0,.397f,0,.033f,.033f,.046f,1.44f,gold);
                    f.Round(0,.441f,0,.048f,.048f,.057f,.3f,jade);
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
