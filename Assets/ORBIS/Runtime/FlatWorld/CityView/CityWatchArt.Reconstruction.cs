using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal static partial class CityWatchArt
    {
        // The same pin is used by the two cheeks, the turning sheave and
        // the line to the sling. The jib can reach over different frontages.
        internal const float PinY=1.82f, Radius=.274f, SlingHeight=.871f;
        static void Reconstruction(CityStreetCraft b,WatchPiece part,int v,Region style,bool close)
        {
            const int line=0xc5a471, honey=0xbb844f, strap=0x513e31;
            bool steel=v==1;
            int frame=steel?0x4c565a:Wood,trim=steel?0xc88733:honey;
            var (stone,_,cap)=CityStreetRampartArt.Palette(style);
            switch(part)
            {
                case WatchPiece.Derrick:
                    b.Box(0,0,0,.233f,PinY+.12f,.22f,frame);
                    b.Box(0,.018f,0,.46f,.083f,.39f,Iron);
                    b.Beam(new(0,.31f,0),new(0,PinY-.16f,.85f),.144f,.136f,trim);
                    for(int s=-1;s<=1;s+=2)
                    {
                        float x=s*.139f;
                        b.Box(x,PinY-.077f,.49f,.096f,.16f,1.25f,frame);
                        b.Beam(new(x,PinY-.27f,.86f),new(x,PinY,.996f),.09f,.082f,trim);
                        b.Beam(new(s*.39f,.02f,0),new(0,.92f,0),.085f,.092f,frame);
                        if(!close)continue;
                        b.Box(x,PinY-.113f,1,.142f,.235f,.21f,Iron);
                        b.Box(s*.218f,PinY-.051f,1,.05f,.115f,.096f,Bronze);
                    }
                    b.Beam(new(-.21f,PinY,1),new(.21f,PinY,1),.087f,.098f,Iron);
                    b.Box(0,.84f,0,.31f,.116f,.24f,Iron);
                    b.Box(0,PinY-.115f,0,.364f,.25f,.245f,Iron);
                    // Dead end at the winch, live end hangs vertically
                    // from the opposite tangent of the rotating wheel.
                    b.Beam(new(0,.93f,-.04f),new(0,PinY+.221f,.84f),.044f,.041f,steel?Slate:line);
                    if(close)
                    {
                        for(int n=0;n<4;n++)
                            b.Box(0,.49f+n*.054f,0,.24f,.037f,.24f,steel?trim:line);
                        b.Box(0,.917f,-.078f,.314f,.162f,.112f,Iron);
                        b.Beam(new(.161f,.965f,-.112f),new(.161f,.772f,-.18f),.04f,.042f,trim);
                        b.Box(.234f,.745f,-.18f,.178f,.055f,.049f,strap);
                    }
                    break;
                case WatchPiece.Sheave:
                    b.Rim(0,0,0,Radius,.05f,.108f,steel?Iron:Bronze,close?16:10);
                    b.Drum(0,-.087f,0,.096f,.174f,.096f,Iron,8);
                    for(int i=0;i<3;i++)
                    {
                        float a=i*Mathf.PI/3;
                        var axis=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*Radius;
                        b.Beam(-axis,axis,.041f,.063f,i==0?trim:frame);
                    }
                    break;
                case WatchPiece.Cable:
                    b.Box(0,0,0,.046f,1,.045f,steel?Slate:line);
                    break;
                case WatchPiece.Sling:
                    b.Box(0,.02f,0,.91f,.092f,.557f,frame);
                    for(int s=-1;s<=1;s+=2)
                    {
                        b.Box(s*.433f,.11f,0,.056f,.121f,.559f,trim);
                        b.Box(0,.104f,s*.252f,.811f,.068f,.044f,trim);
                        for(int z=-1;z<=1;z+=2)
                            b.Beam(new(s*.398f,.076f,z*.216f),new(0,SlingHeight,0),.032f,.033f,steel?Slate:line);
                    }
                    b.Drum(0,SlingHeight-.082f,0,.073f,.105f,.057f,Iron,6);
                    break;
                case WatchPiece.Plank:
                    b.Box(0,.006f,0,1.49f,.126f,.354f,honey);
                    if(close)
                    {
                        b.Box(.054f,.01f,.115f,1.48f,.132f,.139f,0xdca569);
                        for(int s=-1;s<=1;s+=2)b.Box(s*.476f,.001f,0,.049f,.145f,.385f,strap);
                    }
                    break;
                case WatchPiece.Ashlar:
                    b.Box(0,.006f,0,.403f,.233f,.382f,stone,.392f,.362f);
                    if(close)b.Box(0,.239f,0,.391f,.017f,.36f,cap,.354f,.324f);
                    break;
                case WatchPiece.Ration:
                    b.Drum(0,.007f,0,.158f,.276f,.213f,0xbba478,8,0xcdba90);
                    b.Drum(0,.283f,0,.213f,.137f,.056f,0xd3bc90,8,0xbdab84);
                    b.Drum(0,.419f,0,.058f,.055f,.115f,0xd1b68a,7);
                    b.Drum(0,.394f,0,.08f,.034f,.075f,0x8e4a36,8);
                    break;
                case WatchPiece.Hod:
                    // A shoulder hod occupies the same hand-free carry pose
                    // as the timber bundle. The stone sits inside its lip.
                    b.Box(0,.731f,-.227f,.297f,.282f,.216f,Wood,.412f,.289f);
                    b.Box(0,.988f,-.227f,.448f,.034f,.312f,Hide);
                    b.Box(.057f,1.022f,-.251f,.21f,.13f,.182f,stone,.133f,.111f);
                    b.Box(-.111f,1.022f,-.219f,.121f,.077f,.16f,cap,.117f,.109f);
                    for(int s=-1;s<=1;s+=2)
                        b.Beam(new(s*.139f,.768f,-.319f),new(s*.151f,1.165f,.037f),.028f,.033f,line);
                    break;
                case WatchPiece.Course:
                    // A unit course, stacked in running bond. A half stone
                    // on alternating courses preserves both end faces.
                    if(v==2)
                    {
                        b.Box(0,0,0,.996f,.98f,.912f,honey);
                        for(int s=-1;s<=1;s+=2)b.Box(s*.39f,0,0,.061f,1,1,Wood);
                        break;
                    }
                    b.Box(0,.024f,0,.983f,.976f,.925f,cap);
                    for(int k=0;k<=3;k++)
                    {
                        float left=Mathf.Max(0,(k-v*.5f)/3f),right=Mathf.Min(1,(k+1-v*.5f)/3f);
                        if(left>=right)continue;
                        b.Box((left+right)*.5f-.5f,0,0,right-left-.009f,.916f,1,(k+v)%3==0?Limestone:stone);
                    }
                    break;
            }
        }
    }
}
