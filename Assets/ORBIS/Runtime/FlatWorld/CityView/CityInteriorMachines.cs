using UnityEngine;
using Drive=Orbis.Flat.CityInteriorMotion.MillDrive;
using Loom=Orbis.Flat.CityInteriorMotion.Loom;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        static partial void Machines(CityStreetCraft m,CityInteriorPart part)
        {
            void B(float x,float y,float z,float w,float h,float d,int c)=>m.Box(x,y,z,w,h,d,c);
            void Line(float x,float y,float z,float a,float b,float c,float size,int color) =>
                m.Beam(new Vector3(x,y,z),new Vector3(a,b,c),size,size,color);
            switch(part)
            {
                case CityInteriorPart.WaterWheel:
                case CityInteriorPart.WindWheel:
                    for(int i=0;i<20;i++)
                    {
                        float start=i*Mathf.PI*.1f;
                        var a=new Vector3(Mathf.Sin(start),Mathf.Cos(start),0);
                        var b=new Vector3(Mathf.Sin(start+.31416f),Mathf.Cos(start+.31416f),0);
                        if(part==CityInteriorPart.WaterWheel)
                        {
                            for(int s=-1;s<=1;s+=2)
                            {
                                var z=Vector3.forward*(s*.241f);
                                m.Beam(a*1.006f+z,b*1.006f+z,.112f,.109f,Oak);
                                if(i%2==0)m.Beam(z,a+z,.073f,.078f,Pine);
                            }
                            // Span the two rims along the axle, leaving an
                            // open gap between the leading faces of the blades.
                            m.Beam(a*.868f,a*Drive.Paddle,.091f,.513f,i%2==0?Pine:Oak);
                        }
                        else if(i%5==0)
                        {
                            var edge=new Vector3(a.y,-a.x,0)*.376f;
                            m.Beam(Vector3.zero,a*1.339f,.082f,.086f,Walnut);
                            var c=a*.343f;var d=a*1.318f;
                            m.Face(c,d,d+edge,c+edge*.5f,Canvas);
                            m.Face(c,c+edge*.5f,d+edge,d,Canvas);
                            for(int j=0;j<4;j++)
                            {
                                float t=j/3f;
                                var cross=Vector3.Lerp(c,d,t);
                                m.Beam(cross,cross+edge*(.5f+t*.5f),.047f,.055f,Oak);
                            }
                        }
                    }
                    B(0,-.175f,0,.35f,.35f,.72f,Walnut);
                    B(0,-.085f,-.381f,.17f,.17f,.078f,Bronze);break;
                case CityInteriorPart.MillPulley:
                    for(int i=0;i<20;i++)
                    {
                        float t=i*(Mathf.PI*.1f);
                        var a=new Vector3(Mathf.Sin(t),Mathf.Cos(t),0);
                        var b=new Vector3(Mathf.Sin(t+.314159f),Mathf.Cos(t+.314159f),0);
                        m.Beam(a*.931f,b*.931f,.153f,.119f,Oak);
                        if(i%4==0)m.Beam(Vector3.zero,a*.96f,.145f,.069f,i==0?Bronze:Pine);
                    }
                    B(0,-.164f,0,.328f,.328f,.176f,Bronze);
                    B(0,-.082f,-.099f,.164f,.164f,.031f,Rail);break;
                case CityInteriorPart.MillCog:
                    m.Drum(0,-.061f,0,.171f,.069f,.157f,Walnut,12,Oak);
                    m.Drum(0,-.028f,0,.088f,.057f,.063f,Bronze,8);
                    for(int i=0;i<12;i++)
                    {
                        var tooth=Quaternion.Euler(0,i*30,0)*Vector3.forward;
                        m.Beam(tooth*.134f,tooth*(Drive.Cog+.019f),.046f,.051f,i%3==0?Pine:Oak);
                    }
                    break;
                case CityInteriorPart.BeltStitch:
                    B(0,-.023f,0,.062f,.046f,.123f,Bronze);
                    B(0,-.014f,-.065f,.023f,.028f,.017f,Canvas);break;
                case CityInteriorPart.RaceFoam:
                    B(0,0,0,.338f,.014f,.041f,0xa9d9da);
                    B(.118f,0,.08f,.137f,.014f,.032f,0x82c2c8);
                    B(-.156f,0,-.076f,.088f,.014f,.046f,0xc6e9df);break;
                case CityInteriorPart.Millstone:
                    m.Drum(0,0,0,.817f,.211f,.827f,0x90908a,16,0x848580);
                    for(int i=0;i<8;i++)
                    {
                        float t=i*Mathf.PI*.25f,x=Mathf.Sin(t),z=Mathf.Cos(t);
                        Line(.172f*x,.211f,.172f*z,.794f*x,.211f,.794f*z,.029f,0xb2afa5);
                    }
                    m.Drum(0,.212f,0,.176f,.106f,.161f,Walnut);break;
                case CityInteriorPart.Bellows:
                    for(int i=0;i<4;i++)
                        m.Box(0,i*.118f,0,.471f,.118f,.569f,i%2==0?Oak:Walnut,.608f,.642f);
                    B(0,.477f,0,.669f,.093f,.669f,Pine);
                    Line(0,.514f,-.161f,0,.527f,-.71f,.078f,Oak);break;
                case CityInteriorPart.Shuttle:
                    m.Box(0,-.053f,0,.244f,.081f,.098f,Oak,.224f,.107f);
                    B(0,.019f,0,.159f,.034f,.078f,Terra);
                    B(0,.024f,0,.052f,.034f,.08f,Canvas);break;
                case CityInteriorPart.LightWarp:case CityInteriorPart.IndigoWarp:
                    // Each draw stretches a whole bank, never an object per thread.
                    bool light=part==CityInteriorPart.LightWarp;
                    for(int i=0;i<11;i++)
                        B((2*i+(light?0:1)-10.5f)*Loom.Pitch,0,0,.034f,1,.027f,light?Canvas:InkBlue);
                    break;
                case CityInteriorPart.Heddle:
                    B(0,-.024f,0,2.182f,.048f,.052f,Oak);
                    for(int i=0;i<11;i++)
                        B((2*i-10)*Loom.Pitch,-.178f,0,.018f,.179f,.023f,Straw);
                    break;
                case CityInteriorPart.Reed:
                    for(int side=-1;side<=1;side+=2)
                        B(0,side*.283f-.029f,0,1.893f,.058f,.063f,Walnut);
                    for(int i=-11;i<=11;i++)
                        B(i*Loom.Pitch,-.265f,0,.015f,.533f,.021f,0xb18952);
                    for(int side=-1;side<=1;side+=2)
                        B(side*.914f,-.289f,0,.058f,.598f,.061f,Pine);
                    break;
                case CityInteriorPart.Batten:
                    B(0,-.031f,0,1.858f,.062f,.075f,Pine);
                    for(int side=-1;side<=1;side+=2)B(side*.905f,-.039f,0,.049f,.083f,.092f,Bronze);
                    break;
                case CityInteriorPart.ReedArm:
                    B(0,0,0,.058f,1,.059f,Oak);break;
                case CityInteriorPart.WovenPanel:
                    B(0,-1,0,1.681f,1,.033f,InkBlue);
                    for(int i=-4;i<=4;i++)B(.176f*i,-1,-.022f,.068f,1,.022f,(i&1)==0?Teal:Canvas);
                    for(int i=0;i<3;i++)B(0,-.937f+i*.067f,-.043f,1.687f,.038f,.025f,i==1?Terra:Straw);
                    break;
                case CityInteriorPart.Pot:
                    m.Drum(0,0,0,.215f,.207f,.319f,Terra,12,0xb76848);
                    m.Drum(0,.202f,0,.319f,.148f,.221f,Terra,12,0xb76848);
                    m.Rim(0,.359f,0,.227f,.059f,.062f,0xc4784b);break;
                case CityInteriorPart.Robot:
                    B(0,.014f,0,.17f,.971f,.214f,0xdc9233);
                    B(0,.192f,-.112f,.096f,.601f,.041f,InkBlue);
                    for(int i=-1;i<=1;i+=2)B(i*.107f,.087f,0,.048f,.842f,.088f,Steel);break;
                case CityInteriorPart.Joint:
                    m.Drum(0,-.14f,0,.171f,.273f,.166f,InkBlue,10,Steel);break;
                case CityInteriorPart.WeldTip:
                    m.Drum(0,-.241f,0,.028f,.121f,.081f,Bronze);
                    m.Drum(0,-.124f,0,.077f,.129f,.11f,Rail);break;
                case CityInteriorPart.WeldGlow:
                    m.Drum(0,-.05f,0,.049f,.101f,.059f,CityStreetCraft.LED|0xd4f5ff,8);break;
                case CityInteriorPart.Belt:
                    B(0,0,0,.316f,.037f,.863f,0x54616a);break;
                case CityInteriorPart.Scale:
                    B(0,-.033f,0,1.124f,.054f,.059f,Bronze);
                    m.Drum(0,-.071f,0,.078f,.143f,.081f,Oak);
                    for(int s=-1;s<=1;s+=2)
                    for(int j=-1;j<=1;j+=2)Line(s*.499f,0,0,s*.499f+j*.14f,-.423f,0,.016f,Walnut);
                    break;
                case CityInteriorPart.ScaleBowl:
                    m.Drum(0,-.041f,0,.123f,.069f,.196f,Bronze,10);break;
                case CityInteriorPart.Escalator:
                    B(0,-.16f,0,1.137f,.157f,.269f,Rail);
                    B(0,0,-.113f,1.137f,.008f,.042f,0xe8bd5c);
                    for(int j=-5;j<=5;j++) B(j*.099f,-.004f,.018f,.032f,.013f,.177f,Steel);
                    break;
                case CityInteriorPart.Scanner:
                    B(0,0,0,.028f,.046f,.97f,CityStreetCraft.LED|0xff5a46);break;
                case CityInteriorPart.QueueCart:
                    for(int s=-1;s<=1;s+=2)
                    {
                        Line(s*.248f,.27f,-.285f,s*.248f,.952f,-.442f,.04f,Steel);
                        Line(s*.248f,.269f,-.293f,s*.248f,.269f,.337f,.042f,Steel);
                        for(int end=-1;end<=1;end+=2)
                            B(.246f*s,.048f,end*.286f,.089f,.199f,.148f,Rail);
                        B(s*.258f,.45f,0,.042f,.343f,.713f,Steel);
                        B(0,.436f,s*.345f,.532f,.369f,.046f,Steel);
                    }
                    B(0,.903f,-.428f,.573f,.079f,.076f,Terra);
                    B(0,.378f,0,.572f,.098f,.734f,InkBlue);break;
                case CityInteriorPart.Brick:
                    B(0,0,0,.644f,.28f,.387f,Terra); break;
                case CityInteriorPart.Sling:
                    for(int s=-1;s<=1;s+=2)Line(s*.329f,0,0,0,.45f,0,.032f,Walnut);
                    B(0,-.091f,0,.8f,.093f,.513f,Oak);
                    B(0,.393f,0,.04f,.609f,.037f,Walnut);break;
                case CityInteriorPart.Hoist:
                    m.Drum(0,-.084f,0,.239f,.166f,.241f,Oak,10);
                    for(int s=-1;s<=1;s+=2)m.Drum(0,.08f*s-.018f,0,.291f,.033f,.29f,Rail,10);
                    B(-.139f,.088f,0,.109f,.052f,.086f,Bronze);break;
            }
        }
    }
}
