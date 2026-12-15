using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityPlazaArt
    {
        static void Facade(CityStreetCraft p,CityPlazaPart part,int era,int paint,bool detail)
        {
            int frame=era>=4?Iron:Mahogany;
            if(part==CityPlazaPart.Rail)
            {
                // Width of three metres, brackets extending one metre back
                // into the actual wall surface. Each mounting uses the socket.
                for(int side=-1;side<=1;side+=2)
                {
                    float x=1.438f*side;
                    p.Beam(new Vector3(x,-.063f,1.02f),new Vector3(x,0,-.034f),.059f,.051f,frame);
                    p.Beam(new Vector3(x,-.384f,1.012f),new Vector3(x,-.013f,.043f),.039f,.039f,frame);
                }
                p.Box(0,-.027f,0,3,.042f,.052f,era>=4?Iron:Pine);
                return;
            }
            if(part is CityPlazaPart.Laundry or CityPlazaPart.LaundryEnd)
            {
                for(int i=0;i<3;i++)
                {
                    float x=(i-1)*.477f;
                    int cloth=i==0?Cream:i==1?paint:part==CityPlazaPart.LaundryEnd?0xa3c3cf:0xe0a372;
                    bool sleeves=i==1 || i==2 && part==CityPlazaPart.LaundryEnd;
                    float h=sleeves?era<4?.712f:.527f:i==0?.598f:.429f;
                    p.Box(x,-h,0,.357f,h,.046f,cloth,.333f,.041f);
                    p.Box(x,-h+.031f,-.026f,.353f,.033f,.018f,Chalk);
                    for(int s=-1;s<=1;s+=2)
                    {
                        p.Box(x+.119f*s,-.04f,-.018f,.035f,.082f,.037f,Pine);
                        if(sleeves)
                            p.Box(x+s*.187f,era<4?-.318f:-.192f,0,.108f,era<4?.281f:.157f,.052f,cloth);
                    }
                    if(detail)
                    {
                        if(sleeves)
                        {
                            p.Box(x,-.114f,-.025f,.078f,.072f,.018f,Cream);
                            if(era<4)p.Box(x,-.378f,-.029f,.346f,.043f,.021f,Mahogany);
                        }
                        else p.Box(x,-h+.094f,-.027f,.347f,.024f,.014f,paint);
                    }
                }
                return;
            }
            // A double-sided blade sign at a real junction. The emblem is
            // made of geometry so lettering cannot become a mirrored bitmap.
            bool lit=part==CityPlazaPart.CornerLamp;
            int sign=lit ? CityStreetCraft.LED|0xffdda1:Chalk;
            p.Box(0,0,-.454f,.075f,.11f,1.048f,frame);
            p.Box(0,-.128f,.011f,.159f,.314f,.074f,frame);
            p.Beam(new Vector3(0,.035f,-.862f),new Vector3(0,.32f,.018f),.04f,.043f,frame);
            for(int i=-1;i<=1;i+=2)
                p.Box(0,-.239f,-.614f+i*.224f,.042f,.308f,.036f,Bronze);
            p.Box(0,-.896f,-.614f,.111f,.692f,.73f,frame);
            p.Box(0,-.857f,-.614f,.123f,.613f,.659f,paint);
            for(int i=-1;i<=1;i+=2)
            {
                float x=i*.073f;
                if(era>=4)
                {
                    p.Box(x,-.668f,-.628f,.028f,.201f,.343f,sign,.026f,.404f);
                    p.Box(x,-.723f,-.614f,.028f,.038f,.469f,sign);
                    p.Box(x,-.592f,-.423f,.028f,.094f,.121f,sign);
                    for(int j=-1;j<=1;j+=2)
                        p.Box(x,-.434f,-.638f+j*.053f,.034f,.116f,.036f,sign);
                }
                else
                {
                    p.Box(x,-.719f,-.619f,.027f,.312f,.276f,sign);
                    p.Box(x,-.566f,-.619f,.027f,.211f,.084f,sign);
                    p.Box(x,-.656f,-.619f,.038f,.055f,.373f,Mahogany);
                    p.Box(x,-.735f,-.619f,.038f,.044f,.346f,Mahogany);
                }
            }
        }
    }
}
