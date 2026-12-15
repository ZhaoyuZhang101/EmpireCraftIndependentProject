using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        static partial void Transport(CityStreetCraft m,CityInteriorPart part)
        {
            void B(float x,float y,float z,float w,float h,float d,int c)=>m.Box(x,y,z,w,h,d,c);
            void Line(float x,float y,float z,float a,float b,float c,float size,int color) =>
                m.Beam(new Vector3(x,y,z),new Vector3(a,b,c),size,size,color);
            void Wheel(float x,float z,float radius)
            {
                for(int i=0;i<10;i++)
                {
                    float a=i*.6283185f,b=a+.6283185f;
                    var o=new Vector3(x,radius, z);
                    var p=o+new Vector3(0,Mathf.Cos(a),Mathf.Sin(a))*radius*.804f;
                    var q=o+new Vector3(0,Mathf.Cos(b),Mathf.Sin(b))*radius*.804f;
                    m.Beam(p,q,radius*.48f,radius*.54f,Coal);
                    m.Beam(o,p,radius*.22f,radius*.426f,Steel);
                }
                B(x,radius*.746f,z,radius*.71f,radius*.51f,radius*.523f,Rail);
            }
            switch(part)
            {
                case CityInteriorPart.Forklift:
                    B(0,.19f,0,.86f,.423f,1.365f,0xecaa39);
                    B(0,.56f,-.491f,.834f,.313f,.481f,0xdf9030);
                    B(0,.641f,-.037f,.494f,.089f,.456f,Coal);
                    B(0,.71f,-.292f,.483f,.372f,.108f,Rail);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Wheel(s*.41f,-.467f,.205f); Wheel(s*.412f,.476f,.23f);
                        for(int side=-1;side<=1;side+=2)
                            B(s*.372f,.631f,side*.497f,.064f,.996f,.062f,Rail);
                        B(s*.251f,.082f,.736f,.072f,1.714f,.081f,InkBlue);
                    }
                    B(0,1.608f,0,.903f,.11f,1.151f,0xe49e32);
                    B(0,1.687f,-.442f,.152f,.114f,.137f,Bronze);break;
                case CityInteriorPart.Fork:
                    B(0,0,0,.697f,.142f,.118f,Rail);
                    for(int s=-1;s<=1;s+=2) B(s*.21f,0,.423f,.099f,.064f,.858f,Steel);
                    break;
                case CityInteriorPart.Truck:
                case CityInteriorPart.Ambulance:
                    bool ambulance=part==CityInteriorPart.Ambulance;
                    int paint=ambulance ? Porcelain:Teal;
                    B(0,.306f,0,1.566f,.317f,3.718f,InkBlue);
                    B(0,.556f,0,1.618f,ambulance?.579f:.216f,3.72f,paint);
                    if(!ambulance)B(0,.769f,1.171f,1.612f,.365f,1.371f,paint);
                    m.Box(0,1.074f,1.185f,1.629f,.746f,1.22f,Glass,1.442f,.904f);
                    B(0,1.813f,1.153f,1.503f,.142f,.973f,paint);
                    B(0,1.127f,1.624f,.067f,.686f,.117f,InkBlue);
                    B(0,.672f,1.861f,.783f,.303f,.038f,InkBlue);
                    B(0,.386f,1.893f,1.551f,.135f,.116f,Rail);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Wheel(s*.783f,-1.14f,.349f);Wheel(s*.783f,1.142f,.349f);
                        B(s*.598f,.742f,1.864f,.303f,.172f,.058f,Bulb);
                        B(s*.625f,.693f,-1.872f,.233f,.134f,.047f,Terra);
                        B(s*.855f,1.245f,1.034f,.132f,.193f,.08f,Rail);
                    }
                    if (ambulance)
                    {
                        B(0,1.038f,.483f,1.614f,1.062f,.141f,Porcelain);
                        B(0,2.104f,-.666f,1.522f,.091f,2.321f,Porcelain);
                        B(0,1.951f,1.181f,1.069f,.094f,.262f,InkBlue);
                        for(int s=-1;s<=1;s+=2)
                        {
                            B(s*.814f,.853f,-.212f,.027f,.216f,3.162f,0x31898c);
                            B(s*.811f,1.286f,-.072f,.052f,.578f,.167f,0x31898c);
                            B(s*.811f,1.491f,-.072f,.052f,.171f,.649f,0x31898c);
                            B(s*.812f,1.307f,-1.204f,.045f,.47f,.877f,Glass);
                            B(s*.762f,1.038f,-.663f,.091f,1.062f,2.421f,Porcelain);
                        }
                    }
                    else
                    {
                        B(0,.781f,-.69f,1.512f,.082f,2.289f,Walnut);
                        // Forward canvas and slatted rollers under the loading bay.
                        for(int j=0;j<11;j++)B(0,.856f,-1.731f+.199f*j,1.328f,.009f,.076f,Steel);
                        for(int s=-1;s<=1;s+=2)B(s*.701f,1.274f,-.207f,.076f,.477f,1.394f,0x4b706b);
                        B(0,1.731f,-.207f,1.554f,.089f,1.444f,0x5f857a);
                        B(0,.882f,.419f,1.329f,.886f,.091f,0x456964);
                        for (int s=-1;s<=1;s+=2)
                            B(s*.744f,.874f,-.68f,.128f,.533f,2.321f,Teal);
                    }
                    break;
                case CityInteriorPart.MedicDoor:
                    B(.379f,0,0,.757f,1.017f,.067f,Porcelain);
                    B(.379f,.188f,0,.683f,.474f,.104f,0x69909c);
                    B(.38f,.771f,0,.759f,.109f,.088f,Teal);
                    B(.653f,.058f,0,.081f,.096f,.094f,Steel);
                    break;
                case CityInteriorPart.Stretcher:
                    for(int s=-1;s<=1;s+=2)
                    {
                        for(int j=-1;j<=1;j+=2)
                        {
                            B(s*.279f,.027f,j*.623f,.103f,.124f,.138f,InkBlue);
                            Line(s*.279f,.134f,j*.629f,s*.279f,.693f,-j*.666f,.056f,Steel);
                        }
                        B(s*.326f,.686f,-.083f,.064f,.068f,2.036f,Steel);
                        B(s*.326f,.718f,-1.067f,.048f,.249f,.047f,Steel);
                    }
                    B(0,.923f,-1.067f,.687f,.054f,.071f,Rail);
                    B(0,.696f,0,.731f,.111f,1.891f,Teal);
                    B(0,.803f,0,.734f,.09f,1.884f,Porcelain);
                    B(0,.881f,.721f,.571f,.149f,.303f,Cream);break;
                case CityInteriorPart.Carriage:
                    B(0,.115f,0,8.62f,.333f,1.474f,InkBlue);
                    B(0,.441f,0,8.794f,1.33f,1.521f,Porcelain);
                    B(0,1.759f,0,8.842f,.133f,1.566f,Teal);
                    B(0,.665f,-.777f,8.723f,.133f,.054f,Teal);
                    for (int j=-4;j<=4;j++)
                    {
                        if(Mathf.Abs(j)==2)continue;
                        B(j*.94f,1.051f,-.778f,.777f,.514f,.057f,InkBlue);
                        B(j*.94f,1.089f,-.808f,.679f,.434f,.044f,Glass);
                    }
                    for(int s=-1;s<=1;s+=2)
                    {
                        B(s*1.881f,.465f,-.79f,1.044f,1.222f,.073f,InkBlue);
                        B(s*4.414f,.913f,.001f,.065f,.665f,1.356f,Glass);
                        B(s*4.431f,.649f,-.416f,.059f,.115f,.199f,Bulb);
                        B(s*2.671f,1.887f,0,1.299f,.158f,.814f,Steel);
                    }
                    break;
                case CityInteriorPart.SlidingDoor:
                    B(0,0,0,.525f,1.229f,.062f,Steel);
                    B(0,.577f,-.043f,.365f,.494f,.049f,Glass);
                    B(0,.219f,-.038f,.523f,.117f,.037f,Teal);break;
                case CityInteriorPart.Ferry:
                    m.Box(0,0,0,3.231f,.49f,.914f,Oak,4.114f,1.352f);
                    B(0,.478f,0,3.697f,.054f,1.137f,Pine);
                    for(int s=-1;s<=1;s+=2)
                    {
                        B(0,.446f,s*.662f,4.073f,.183f,.079f,Walnut);
                        B(s*1.034f,.513f,0,.303f,.102f,1.292f,Walnut);
                        for(int j=-1;j<=1;j+=2) B(s*.942f,.532f,j*.531f,.071f,1.128f,.063f,Oak);
                    }
                    for(int i=-1;i<=1;i++)
                        B(0,1.659f-Mathf.Abs(i)*.101f,i*.498f,2.297f,.149f,.521f,Canvas);
                    break;
                case CityInteriorPart.Wake:
                    for(int j=-1;j<=1;j+=2)
                        Line(-.731f,.005f,.056f*j,.65f,.015f,j*.166f,.033f,0xb5d9dd);
                    break;
                case CityInteriorPart.CourtBall:
                    m.Drum(0,-.128f,0,.069f,.092f,.125f,Terra,9);
                    m.Drum(0,-.037f,0,.127f,.127f,.084f,0xcd6a33,9);
                    m.Drum(0,.087f,0,.084f,.041f,.038f,Terra,9);break;
            }
        }
    }
}
