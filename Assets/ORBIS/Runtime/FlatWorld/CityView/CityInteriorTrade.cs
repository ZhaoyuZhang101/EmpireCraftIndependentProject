using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // Only the empty crate belongs to the furniture. Contents come from
        // that outlet's remaining allotment and disappear on depletion.
        void FruitBin(float x,float y,float z)
        {
            Box(x,y,z,.959f,.158f,.67f,Oak);
            for(int r=-1;r<=1;r+=2)
            {
                Box(x+r*.445f,y+.127f,z,.063f,.132f,.671f,Pine);
                Box(x,y+.134f,z+r*.317f,.866f,.088f,.039f,Pine);
            }
        }

        void Till(float x,float z)
        {
            if(modern)
            {
                m.Box(x,.925f,z,.628f,.191f,.438f,InkBlue,.566f,.30f);
                Box(x,1.123f,z+.099f,.527f,.279f,.081f,Rail);
                Box(x,1.176f,z+.045f,.473f,.152f,.04f,0x83c5bf);
                Box(x,1.083f,z-.121f,.43f,.038f,.133f,Porcelain);
            }
            else
            {
                m.Drum(x,.935f,z,.164f,.159f,.102f,Bronze);
                Box(x,1.091f,z,.059f,.659f,.054f,Bronze);
            }
        }

        void Seats()
        {
            for(int side=-1;side<=1;side+=2)
            {
                float xx=side*3.064f,zz=-1.944f;
                Table(xx,zz,1.223f,.782f);
                Stool(xx-.071f,zz+.817f,-1);Stool(xx-.071f,zz-.819f,1);
                m.Drum(xx-.331f,.779f,zz+.084f,.092f,.096f,.161f,Porcelain);
                Cup(xx+.359f,.774f,zz-.128f,true);
                Cup(xx+.189f,.774f,zz+.14f,true);
                Box(xx-.143f,.78f,zz-.146f,.283f,.019f,.052f,Walnut);
            }
        }

        void Shop()
        {
            if(use==CityInteriorUse.Supermarket)
            {
                // Customer circulation wraps around the gondolas. The
                // escalator's tread run ends at the shared landing.
                for(int i=0;i<2;i++)
                {
                    float x=-3.98f+i*1.72f;
                    Rack(x,2.993f,1.529f,3);
                }
                for(int i=0;i<3;i++)FruitBin(-3.634f,.014f,-2.242f+i*1.241f);
                for(int j=-1;j<=1;j+=2)
                {
                    float x=3.546f+.649f*j;
                    Bar(x,.071f,-.584f,x,2.133f,3.111f,.089f,Steel);
                    Bar(x,.816f,-.584f,x,2.879f,3.111f,.116f,InkBlue);
                    for(int i=0;i<=7;i++)
                    {
                        float t=i/7f;
                        Box(x,.073f+2.061f*t,-.581f+3.696f*t,.049f,.706f,.131f,Glass);
                    }
                }
                Box(3.546f,2.043f,3.393f,1.723f,.126f,.722f,InkBlue);
                Box(.157f,.022f,1.008f,2.865f,.839f,.805f,accent);
                Box(.157f,.842f,1.008f,2.933f,.088f,.871f,Porcelain);
                Box(-.356f,.93f,1.008f,1.584f,.031f,.61f,Rail);
                Till(.968f,1.012f);
                return;
            }

            Box(-.478f,.009f,.774f,4.713f,.834f,.62f,modern?accent:Oak);
            Box(-.478f,.841f,.766f,4.858f,.094f,.731f,modern?Porcelain:Pine);
            Box(-.478f,.102f,.459f,4.721f,.087f,.065f,trim);
            for(int j=0;j<7;j++) Box(-2.79f+j*.772f,.137f,.455f,.066f,.636f,.054f,trim);
            Till(1.196f,.781f);
            if(use==CityInteriorUse.Bazaar)
            {
                for(int i=0;i<3;i++)
                {
                    FruitBin(-2.132f+1.01f*i,.943f,.758f);
                    FruitBin(-3.916f,.014f,-1.955f+i*1.122f);
                }
                Rack(-2.751f,2.995f,2.568f,2);
                Rack(3.294f,2.793f,2.129f,2);
                for(int i=-1;i<=1;i++)Pot(3.298f+i*.613f,.174f,2.831f,.243f,vols[i+4]);
                Table(3.064f,-1.934f,1.133f,.689f);
                Pot(3.149f,.773f,-1.919f,.187f,Terra);
                return;
            }
            Seats();
            switch (use)
            {
                case CityInteriorUse.Bakery:
                    Box(-2.802f,.004f,3.043f,2.272f,.663f,1.18f,0x95664a);
                    m.Box(-2.802f,.662f,3.043f,2.264f,1.457f,1.172f,modern?Rail:0xb77d57,modern?2.26f:1.226f,.971f);
                    Box(-2.802f,.756f,2.48f,1.492f,.686f,.189f,Coal);
                    Box(-2.802f,.682f,2.261f,1.647f,.151f,.482f,InkBlue);
                    Box(-2.802f,2.106f,3.05f,.755f,.709f,.61f,Coal);
                    Table(.111f,2.86f,2.056f,.967f,.861f);
                    m.Drum(-.531f,.867f,2.951f,.092f,.096f,.161f,Porcelain);
                    Rack(3.173f,2.966f,2.437f,3);
                    Rack(-4.224f,1.067f,1.041f,2);
                    break;
                case CityInteriorUse.Restaurant:
                    Stove(-2.434f,3.005f);
                    Sink(-.737f,3.061f);
                    Table(2.024f,3.119f,2.966f,.895f,.924f);
                    FruitBin(1.398f,.925f,3.139f);
                    Box(2.771f,.925f,3.107f,.84f,.053f,.59f,Straw);

                    break;
                case CityInteriorUse.Coffee:
                    Box(-1.073f,.003f,3.042f,3.189f,.883f,1.028f,Oak);
                    Box(-1.073f,.885f,3.042f,3.255f,.067f,1.082f,Cream);
                    Box(-1.405f,.955f,3.179f,1.272f,.839f,.413f,InkBlue);
                    Box(-1.405f,1.527f,2.916f,1.312f,.291f,.676f,Steel);
                    for(int i=-1;i<=1;i+=2)
                    {
                        m.Drum(-1.39f+i*.299f,1.379f,2.811f,.076f,.16f,.093f,Rail);
                        Cup(-1.39f+i*.299f,.951f,2.798f,true);
                    }
                    m.Drum(-.096f,.952f,3.134f,.218f,.67f,.213f,Steel);
                    m.Drum(-.096f,1.62f,3.134f,.158f,.374f,.247f,Walnut);
                    Rack(2.091f,3.167f,1.917f,2);
                    Plant(3.869f,.014f,3.023f,.352f);
                    break;
                case CityInteriorUse.TeaHouse:
                    // Leave the stage to the left and the serving aisle to
                    // the right. The central hearth can also prepare meals.
                    Stove(-.384f,3.041f);
                    Box(-2.801f,.004f,2.796f,2.817f,.179f,1.86f,Oak);
                    Box(-2.801f,.176f,3.55f,2.765f,1.844f,.082f,accent);
                    Box(-2.801f,.58f,3.496f,.731f,1.296f,.042f,Cream);
                    for(int i=0;i<4;i++)Box(-2.801f,.756f+i*.258f,3.453f,.342f,.083f,.031f,Walnut);
                    Table(1.946f,3.043f,2.618f,.862f);
                    for(int i=0;i<5;i++) Cup(1.236f+i*.391f,.773f,2.904f);
                    Pot(1.662f,.777f,3.296f,.171f,Teal);
                    break;
            }
        }
    }
}
