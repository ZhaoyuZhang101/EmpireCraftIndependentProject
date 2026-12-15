using UnityEngine;

namespace Orbis.Flat
{
    internal static partial class CityPlazaArt
    {
        const float BasinLevel=.394f;
        static void Basin(CityStreetCraft p,int era,bool detail)
        {
            int steps=detail?20:10;
            int rim=era>=5?0xa6b4b8:Stone, trim=era>=5?0x535d66:0x9f8059;
            p.Drum(0,0,0,.98f,.086f,.976f,trim,steps);
            p.Drum(0,.081f,0,.918f,.212f,.929f,rim,steps,era>=5?0x96a5aa:0xc0aa8c);
            p.Drum(0,.293f,0,.936f,.061f,.966f,trim,steps);
            p.Drum(0,.349f,0,.911f,BasinLevel-.349f,.898f,CityStreetCraft.Water|0x53999b,steps);
            p.Rim(0,.404f,0,.886f,.163f,.167f,rim,steps);
            if(detail)
            {
                p.Rim(0,.163f,0,.934f,.053f,.057f,trim,steps);
                for(int j=0;j<8;j++)
                {
                    float t=j*Mathf.PI*.25f;
                    p.Drum(.884f*Mathf.Cos(t),.484f,.884f*Mathf.Sin(t),.046f,.016f,.044f,
                        era>=5?0xd8e3df:Bronze,6);
                }
            }
            if(era<5)
            {
                // A gravity-fed bowl on a turned stone pedestal.
                p.Drum(0,.382f,0,.214f,.102f,.164f,rim,10);
                p.Drum(0,.479f,0,.163f,.278f,.106f,trim,10);
                p.Drum(0,.753f,0,.107f,.144f,.34f,rim,12);
                p.Drum(0,.891f,0,.343f,.051f,.362f,trim,12);
                p.Drum(0,.936f,0,.32f,.035f,.326f,CityStreetCraft.Water|0x72b2b2,12);
            }
            else
            {
                p.Drum(0,.378f,0,.153f,.064f,.124f,trim,10);
                p.Drum(0,.436f,0,.092f,.043f,.082f,0xb6cdd5,8);
            }
        }
        static void Ice(CityStreetCraft p)
        {
            p.Drum(0,.391f,0,.794f,.024f,.792f,0xa4c5ce,18);
            for(int j=0;j<8;j++)
            {
                float a=.785398f*j+.13f;
                p.Drum(.654f*Mathf.Sin(a),.414f,.654f*Mathf.Cos(a),.128f,.025f,.112f,
                    j%3==0 ? 0xd3dfe3:0xc3d6dc,6);
            }
        }
        // A single bounded instance draws every stream. Gaps in the arcs let
        // highlights travel through them without ever allocating particles.
        static void Water(CityStreetCraft p,CityPlazaPart part,bool detail)
        {
            bool jets=part==CityPlazaPart.Jets,spray=part==CityPlazaPart.Spray;
            int steps=detail?8:5,count=detail?6:4;
            if(jets)
            {
                p.Drum(0,0,0,.058f,1.24f,.024f,CityStreetCraft.Water|0x9fd5da,7);
                p.Drum(0,1.205f,0,.047f,.109f,.011f,CityStreetCraft.Water|0xc8e8ea,5);
            }
            for(int j=0;j<count;j++)
            {
                float angle=2*Mathf.PI*j/count;
                Vector3 Point(float t)
                {
                    float u=.047f+t*.585f;
                    return new Vector3(u*Mathf.Cos(angle),4*t*(1-t)*(.796f+.045f*(j%2)),u*Mathf.Sin(angle));
                }
                if(spray)
                {
                    for(int k=0;k<3;k++)
                    {
                        float t=.243f+.286f*k+.04f*(j%2);
                        var v=Point(t);
                        p.Drum(v.x,v.y,v.z,.035f,.052f,.019f,CityStreetCraft.Water|0xd8f3f5,5);
                    }
                }
                else if(jets)
                {
                    for(int i=0;i<steps;i++)
                    {
                        float a=i/(float)steps,b=(i+1)/(float)steps;
                        p.Beam(Point(a),Point(b),.03f,.033f,CityStreetCraft.Water|((j+i)%3==0?0xa6d6df:0x7abfcd));
                    }
                }
                else
                {
                    var foot=Point(1);
                    p.Rim(foot.x,0,foot.z,.082f,.024f,.011f,CityStreetCraft.Water|0xc2e1df,7);
                    if(detail)p.Drum(foot.x,.001f,foot.z,.048f,.087f,.008f,CityStreetCraft.Water|0xe2f8ff,5);
                }
            }
        }
    }
}
