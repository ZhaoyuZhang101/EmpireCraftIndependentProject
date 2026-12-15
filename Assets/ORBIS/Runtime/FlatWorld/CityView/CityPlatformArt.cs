using UnityEngine;

namespace Orbis.Flat
{
    internal enum PlatformPiece : byte { Shelter,Seat,KerbBay,Wiper,Count }

    // Authored in metres. The roof and supports sit behind the walk, the
    // daylight sign faces arriving traffic, and the road stays level.
    internal static class CityPlatformArt
    {
        const int Teal=0x216777,Frame=0x354550,Silver=0xa8b2b2,Glass=0x719ca7,Dark=0x1d303b;
        const int Pearl=0xeceadb,Ochre=0xeab43d,Oak=0xa16637,Ice=0xc2e4ea,Glow=CityStreetCraft.LED;
        internal static Mesh Build(PlatformPiece kind,bool close)
        {
            var c=new CityStreetCraft();
            switch(kind)
            {
                case PlatformPiece.Shelter:
                    Shelter(c,close);
                    break;
                case PlatformPiece.Seat:
                    for(int i=-1;i<=1;i+=2)
                    {
                        c.Box(-.224f,-.074f,i*.662f,.322f,.46f,.109f,Frame);
                        c.Box(-.224f,.332f,i*.662f,.46f,.072f,.133f,Silver);
                    }
                    for(int i=0;i<4;i++)c.Box(-.1f-i*.112f,.42f,0,.095f,.061f,1.861f,Oak);
                    for(int i=0;i<3;i++)c.Box(-.097f,.646f+i*.122f,0,.063f,.094f,1.861f,Oak);
                    if(close)for(int i=-1;i<=1;i++)
                    {
                        c.Box(-.31f,.438f,.88f*i,.052f,.215f,.056f,Frame);
                        c.Box(-.28f,.648f,.88f*i,.349f,.049f,.056f,Silver);
                    }
                    break;
                case PlatformPiece.KerbBay:
                    // Single-sided paint, never a free-floating raised pad.
                    void Dash(float x,float z,float width,float length,int col)
                    {
                        float l=x-width*.5f,r=x+width*.5f,a=z-length*.5f,b=z+length*.5f;
                        c.Face(new Vector3(l,0,a),new Vector3(l,0,b),new Vector3(r,0,b),new Vector3(r,0,a),col);
                    }
                    for(int i=-1;i<=1;i+=2)
                    {
                        Dash(0,i*3.515f,2.44f,.113f,Ochre);
                        for(int j=-3;j<=3;j++)Dash(i*1.162f,j,.112f,.643f,Ochre);
                    }
                    if(close)
                    {
                        // A kerbside bus pictogram leaves space for the wheels
                        // and the raised boarding table beside the cycle strip.
                        for(int i=-1;i<=1;i+=2)
                        {
                            Dash(i*.46f,.136f,.09f,1.16f,Pearl);
                            Dash(i*.315f,-.54f,.167f,.16f,Pearl);
                            Dash(i*.63f,.293f,.133f,.309f,Pearl);
                            Dash(i*.282f,-.113f,.102f,.103f,Pearl);
                        }
                        Dash(0,.68f,.84f,.109f,Pearl);
                        Dash(0,.113f,.84f,.087f,Pearl);
                        Dash(0,-.369f,.84f,.155f,Pearl);
                    }
                    break;
                case PlatformPiece.Wiper:
                    c.Box(0,0,0,.024f,.51f,.021f,Dark);
                    c.Box(0,.34f,.012f,.044f,.441f,.025f,Frame);
                    c.Box(0,.357f,.03f,.023f,.409f,.012f,Silver);
                    break;
            }
            return c.Finish("Street service · "+kind+(close?" · detail":""));
        }

        static void Shelter(CityStreetCraft c,bool close)
        {
            // X points away from the bus. Z follows the vehicle direction.
            // Only the cantilever reaches over the pedestrian path.
            for(int i=-1;i<=1;i+=2)
            {
                float z=i*1.206f;
                c.Box(0,-.098f,z,.185f,.205f,.199f,Frame);
                c.Box(0,.10f,z,.106f,2.533f,.117f,Silver);
                c.Beam(new Vector3(0,2.04f,z),new Vector3(-.553f,2.54f,z),.073f,.077f,Frame);
                c.Beam(new Vector3(.121f,2.5f,z),new Vector3(-1.146f,2.673f,z),.075f,.113f,Frame);
            }
            c.Box(.013f,.234f,0,.032f,2.123f,2.316f,Glass);
            c.Box(-.013f,.907f,0,.059f,.049f,2.357f,Ice);
            c.Box(.014f,2.339f,0,.089f,.122f,2.44f,Teal);
            int strips=close?9:3;
            for(int j=0;j<strips;j++)
            {
                float t=(j+.5f)/strips;
                c.Box(.131f-t*1.309f,2.536f+t*.176f,0,1.339f/strips,.087f,2.784f,
                    j==0?Silver:j==strips-1?Teal:0x698d9d);
            }
            c.Box(-1.146f,2.552f,0,.09f,.181f,2.744f,Teal);
            c.Box(-1.196f,2.572f,0,.012f,.042f,2.748f,Ochre);
            c.Box(-.757f,2.588f,0,.156f,.047f,1.995f,Ice|Glow);
            if(!close)return;
            for(int i=-2;i<=2;i++)
            {
                float z=i*.641f;
                c.Beam(new Vector3(.137f,2.62f,z),new Vector3(-1.174f,2.791f,z),.031f,.062f,Silver);
            }
            // Laminated route diagram, colour key and a timetable inset.
            for(int side=-1;side<=1;side+=2)
            {
                c.Box(side*.051f,1.108f,0,.063f,.983f,1.856f,Teal);
                c.Box(side*.087f,1.18f,0,.019f,.739f,1.751f,Pearl);
                c.Box(side*.103f,1.496f,-.278f,.018f,.034f,1.051f,Teal);
                c.Box(side*.103f,1.619f,-.154f,.018f,.034f,.822f,0xc95741);
                c.Box(side*.103f,1.514f,.239f,.018f,.13f,.032f,0xc95741);
                for(int k=-3;k<=3;k++)c.Box(side*.116f,1.471f,-.26f+k*.149f,.02f,.08f,.057f,Dark);
                for(int k=0;k<7;k++)c.Box(side*.109f,1.274f+k*.088f,.546f,.019f,.02f,.396f,Frame);
            }
        }
    }
}
