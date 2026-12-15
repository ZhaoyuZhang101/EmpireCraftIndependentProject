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
                    // Real load space above the deck, from the rear threshold
                    // to the cab partition. No body box across the stretcher.
                    B(0,.556f,0,1.618f,ambulance?.091f:.216f,3.72f,paint);
                    if(ambulance)B(0,.645f,1.142f,1.612f,.49f,1.434f,paint);
                    else B(0,.769f,1.171f,1.612f,.365f,1.371f,paint);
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
                        B(0,.647f,.483f,1.614f,1.453f,.141f,Porcelain);
                        B(0,2.104f,-.666f,1.522f,.091f,2.321f,Porcelain);
                        B(0,1.951f,1.181f,1.069f,.094f,.262f,InkBlue);
                        for(int s=-1;s<=1;s+=2)
                        {
                            B(s*.814f,.853f,-.212f,.027f,.216f,3.162f,0x31898c);
                            B(s*.811f,1.286f,-.072f,.052f,.578f,.167f,0x31898c);
                            B(s*.811f,1.491f,-.072f,.052f,.171f,.649f,0x31898c);
                            B(s*.812f,1.307f,-1.204f,.045f,.47f,.877f,Glass);
                            B(s*.762f,.647f,-.663f,.091f,1.453f,2.421f,Porcelain);
                            B(s*.248f,.646f,-.725f,.091f,.036f,2.235f,Steel);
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
                    B(.379f,-.418f,0,.757f,1.435f,.067f,Porcelain);
                    B(.379f,.188f,0,.683f,.474f,.104f,0x69909c);
                    B(.38f,.771f,0,.759f,.109f,.088f,Teal);
                    B(.653f,.058f,0,.081f,.096f,.094f,Steel);
                    break;
                case CityInteriorPart.StretcherLegs:
                    for(int s=-1;s<=1;s+=2)
                        for(int j=-1;j<=1;j+=2)
                        {
                            B(s*.279f,.027f,j*.623f,.103f,.124f,.138f,InkBlue);
                            Line(s*.279f,.134f,j*.629f,s*.279f,.693f,-j*.666f,.056f,Steel);
                        }
                    break;
                case CityInteriorPart.Stretcher:
                    for(int s=-1;s<=1;s+=2)
                    {
                        B(s*.326f,.686f,-.083f,.064f,.068f,2.036f,Steel);
                        B(s*.326f,.718f,-1.067f,.048f,.249f,.047f,Steel);
                    }
                    B(0,.923f,-1.067f,.687f,.054f,.071f,Rail);
                    B(0,.696f,0,.731f,.111f,1.891f,Teal);
                    B(0,.803f,0,.734f,.09f,1.884f,Porcelain);
                    B(0,.881f,.721f,.571f,.149f,.303f,Cream);break;
                case CityInteriorPart.Carriage:case CityInteriorPart.CarVestibule:case CityInteriorPart.CarCab:
                    // Cross sections are trimmed at the two portal jambs. A
                    // real gap remains behind both pairs of sliding doors.
                    B(0,.009f,0,1,.128f,1.474f,InkBlue);
                    B(0,.128f,0,1,.062f,1.492f,Rail);
                    B(0,.181f,.712f,1,1.756f,.101f,Porcelain);
                    B(0,1.912f,0,1,.146f,1.566f,Teal);
                    B(0,1.837f,-.725f,1,.102f,.136f,InkBlue);
                    if(part==CityInteriorPart.CarVestibule)
                    {
                        B(0,.166f,-.71f,1,.039f,.107f,0xf7c049);
                        B(0,.857f,.653f,.712f,.738f,.057f,Glass);
                        break;
                    }
                    B(0,.169f,-.714f,1,1.695f,.104f,Porcelain);
                    B(0,.49f,-.767f,1,.138f,.031f,Teal);
                    B(0,.877f,-.773f,.884f,.791f,.052f,InkBlue);
                    B(0,.949f,-.809f,.793f,.638f,.029f,Glass);
                    if(part==CityInteriorPart.CarCab)
                    {
                        B(0,.178f,0,1,1.704f,1.42f,InkBlue);
                        B(0,.911f,0,1,.682f,1.438f,Glass);
                        B(0,.647f,-.736f,.422f,.132f,.067f,Bulb);
                    }
                    break;
                case CityInteriorPart.SlidingDoor:
                    B(0,0,0,1,1.674f,.063f,Steel);
                    B(0,.756f,-.044f,.716f,.684f,.048f,Glass);
                    B(0,.322f,-.043f,.997f,.132f,.038f,Teal);break;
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
