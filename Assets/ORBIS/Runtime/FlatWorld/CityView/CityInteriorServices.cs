using UnityEngine;
using Clinic=Orbis.Flat.CityInteriorMotion.Clinic;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        void Computer(float x,float z,float h)
        {
            Box(x,h,z+.147f,.271f,.053f,.231f,InkBlue);
            Box(x,h+.038f,z+.147f,.103f,.231f,.073f,Rail);
            Box(x,h+.193f,z+.14f,.678f,.437f,.073f,Coal);
            Box(x,h+.231f,z+.099f,.612f,.362f,.024f,0x77a9b6);
            Box(x,h+.024f,z-.164f,.571f,.034f,.184f,InkBlue);
            for(int row=0;row<3;row++) Box(x,h+.057f,z-.204f+row*.048f,.485f,.014f,.021f,Steel);
        }
        void Desks(bool screen)
        {
            for(int row=0;row<2;row++)
            for(int n=0;n<3;n++)
            {
                if(n==2 && row==1)continue;
                bool court=use==CityInteriorUse.School;
                float x=court?-3.558f+n*2.406f:-3.061f+n*2.764f;
                float z=.114f-row*1.998f;
                Table(x,z,1.862f,.763f,.756f,modern?Canvas:Pine);
                if(screen)
                {
                    Computer(x-.126f,z,.757f);
                    Box(x,.767f,z+.37f,1.859f,.63f,.062f,accent);
                    Box(x-.911f,.773f,z-.199f,.056f,.628f,1.114f,accent);
                }
                else
                {
                    Book(x-.442f,.757f,z+.028f,vols[(n+row)%8]);
                    Box(x+.172f,.758f,z,.584f,.018f,.34f,Cream);
                    m.Drum(x+.592f,.764f,z+.15f,.076f,.068f,.069f,Coal);
                    if(!modern)Box(x+.592f,.819f,z+.15f,.026f,.292f,.026f,Pine);
                }
                Stool(x+.037f,z-.843f,1);
            }
        }

        void ConsultDesk(float width,float depth)
        {
            float x=Clinic.PositionX(width),z=Clinic.CushionZ;
            Table(x,z,1.18f/width,.556f/depth);
            Book(x+.313f/width,.771f,z+.079f/depth,accent);
            Box(Clinic.CushionX,.771f,z-.066f/depth,.276f/width,.06f,.232f/depth,Teal);
            Box(Clinic.CushionX,.831f,z-.066f/depth,.255f/width,.012f,.204f/depth,Canvas);
            Stool(x,Clinic.PatientZ(depth),1);
            Table(-2.855f,-1.873f,2.468f,.836f,.777f);
            Rug(-2.855f,-2.704f,2.578f,.705f,textile);
            Plant(-4.158f,.004f,-2.948f,.28f);
            for(int i=0;i<3;i++)Stool(-4.016f+i*.703f,-.758f);
        }

        void Services(float widthScale,float depthScale)
        {
            switch(use)
            {
                case CityInteriorUse.Academy: case CityInteriorUse.School:
                    Desks(false);
                    if (use==CityInteriorUse.School)
                    {
                        Box(-.719f,.86f,3.677f,5.026f,1.325f,.168f,Oak);
                        Box(-.719f,.94f,3.581f,4.869f,1.152f,.083f,0x275853);
                        Box(-.719f,.81f,3.454f,4.978f,.109f,.285f,Canvas);
                        for(int r=0;r<3;r++)
                        for(int c=0;c<7;c++)
                        {
                            float x=-2.79f+c*.6f;
                            if((r+c)%5==0 || c>=1 && c<=3)continue;
                            Box(x,1.812f-r*.283f,3.522f,.174f+.042f*((c+r)%6),.035f,.027f,Porcelain);
                        }
                        // The sports strip has its own surface beyond the desks.
                        // No hoop, backboard or dribble lane intersects a stool.
                        Box(3.537f,.002f,.342f,2.403f,.016f,5.609f,0x668b80);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Box(3.537f+s*1.095f,.019f,.351f,.042f,.005f,5.411f,Canvas);
                            Box(3.537f,.019f,.349f+s*2.682f,2.173f,.005f,.053f,Canvas);
                            Box(3.537f+s*.718f,.019f,1.787f,.042f,.005f,2.461f,Canvas);
                        }
                        Box(3.537f,.019f,.567f,1.478f,.005f,.045f,Canvas);
                        m.Rim(3.537f,.022f,.571f,.537f,.042f,.004f,Canvas,16);
                        Box(3.537f,.017f,3.179f,.421f,.918f,.512f,accent);
                        Bar(3.537f,.104f,3.192f,3.537f,2.462f,3.148f,.095f,Steel);
                        Box(3.537f,1.966f,2.819f,1.142f,.791f,.088f,Porcelain);
                        Bar(3.537f,2.361f,2.849f,3.537f,2.327f,3.142f,.087f,Steel);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Box(3.537f+s*.261f,2.12f,2.772f,.031f,.356f,.039f,Terra);
                            Box(3.537f,2.287f+s*.164f,2.772f,.552f,.038f,.038f,Terra);
                        }
                        m.Rim(3.537f,2.123f,2.496f,.248f,.042f,.034f,Terra);
                        for(int n=0;n<8;n++)
                        {
                            float u=n*.785398f;
                            float c=Mathf.Cos(u),s=Mathf.Sin(u);
                            Bar(3.537f+.246f*c,2.112f,2.496f+.246f*s,3.537f+.159f*c,1.881f,
                                2.496f+.159f*s,.017f,Canvas);
                        }
                    }
                    else
                    {
                        Books(-3.511f,0,3.492f,1.815f,4); Books(2.923f,0,3.452f,1.997f,4);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Box(s*.668f,.6f,3.608f,.568f,1.724f,.067f,accent);
                            Box(s*.668f,.74f,3.567f,.404f,1.443f,.035f,Canvas);
                            for(int i=0;i<4;i++)Box(s*.668f,1.018f+i*.29f,3.534f,.203f,.096f,.038f,InkBlue);
                        }
                    }
                    Table(-.734f,1.547f,1.672f,.669f,.863f);
                    Book(-.843f,.867f,1.61f,0x304863);Cup(-.164f,.871f,1.636f);
                    break;

                case CityInteriorUse.Apothecary:
                    for(int i=0;i<9;i++)
                    for(int row=0;row<5;row++)
                    {
                        float x=-3.851f+i*.555f,y=.036f+row*.337f;
                        Box(x,y,3.322f,.551f,.332f,.813f,Walnut);
                        if(i==5 && row==3)continue; // Working drawer, brass pull and herbs travel together.
                        Box(x,y+.031f,2.89f,.49f,.262f,.128f,Oak);
                        Box(x,y+.094f,2.815f,.194f,.114f,.038f,Cream);
                        Box(x,y+.04f,2.793f,.061f,.055f,.054f,Bronze);
                    }
                    Table(-1.412f,.831f,4.103f,.844f,.844f);
                    m.Drum(Clinic.MortarX,.844f,Clinic.MortarZ,.184f,.173f,.237f,Steel);
                    m.Drum(Clinic.MortarX,1.017f,Clinic.MortarZ,.187f,.019f,.194f,0x849638);
                    for(int i=0;i<3;i++)Pot(-2.979f+i*.476f,.843f,.871f,.184f,vols[1+i]);
                    Stove(3.039f,3.104f);
                    ConsultDesk(Mathf.Max(widthScale,.48f),Mathf.Max(depthScale,.51f));
                    break;

                case CityInteriorUse.Hospital:
                    Mattress(-3.246f,2.264f,1.239f,true);
                    Mattress(CityInteriorMotion.Emergency.BedX,CityInteriorMotion.Emergency.BedZ,1.241f,true);
                    for (int side=-1;side<=1;side+=2)
                    {
                        float x=side<0?-1.839f:3.731f;
                        Post(x,2.719f,2.129f,Steel,.054f);
                        Box(x,2.081f,2.71f,.424f,.056f,.059f,Rail);
                        Box(x-side*.16f,1.604f,2.711f,.184f,.466f,.07f,Porcelain);
                        Box(x-side*.16f,1.615f,2.665f,.17f,.235f,.02f,Glass);
                        Bar(x-side*.16f,1.605f,2.71f,x-.417f,.702f,2.147f,.018f,Steel);
                    }
                    Box(-.102f,.621f,3.702f,1.444f,1.57f,.122f,Porcelain);
                    Box(-.102f,.866f,3.611f,.306f,1.052f,.042f,0x3e9189);
                    Box(-.102f,1.265f,3.61f,1.051f,.301f,.043f,0x3e9189);
                    if(floor>1)
                    {
                        Table(3.214f,-1.961f,2.023f,.953f,.821f,Porcelain);
                        for(int n=0;n<5;n++)
                        {
                            float x=2.523f+n*.351f;
                            m.Drum(x,.824f,-1.934f,.111f,.222f,.111f,(n&1)==0?Teal:Terra,8);
                            m.Drum(x,1.046f,-1.934f,.072f,.071f,.071f,Cream,8);
                        }
                        Stool(1.054f,-2.812f,1);
                        Plant(4.139f,.004f,-1.1f,.291f);
                    }
                    Table(-3.711f,-.018f,1.712f,.718f,.813f,Porcelain);
                    Computer(-3.914f,-.011f,.82f);
                    for(int i=0;i<2;i++)
                    {
                        float x=i==0?-3.251f:2.766f;
                        WardHeadwall(x);
                        Box(x,1.299f,3.673f,1.167f,.609f,.136f,InkBlue);
                        Box(x,1.413f,3.593f,1.022f,.386f,.035f,0x223c42);
                        Box(x-.32f,1.35f,3.591f,.141f,.039f,.037f,Teal);
                    }
                    break;

                case CityInteriorUse.Office:
                    Desks(true);
                    Table(.065f,2.482f,3.246f,.961f,.802f,Oak);
                    for(int i=-1;i<=1;i++)
                    {
                        Stool(i*1.064f,3.357f,-1);
                        Book(i*1.072f,.811f,2.656f,Teal);Cup(i*1.043f,.807f,2.306f);
                    }
                    Plant(-4.329f,0,3.174f,.353f);Books(3.321f,0,3.36f,2.259f,4);
                    break;

                default:
                    CouncilChamber();
                    break;
            }
        }

        void CouncilChamber()
        {
            if(era<=1)
            {
                // Early councils sit around a banked fire. The speaker's
                // table carries clay tallies and the household grain measure.
                m.Drum(0,.012f,-.66f,.748f,.076f,.719f,Coal,12);
                for(int i=0;i<12;i++)
                {
                    float a=i*Mathf.PI/6;
                    m.Drum(.728f*Mathf.Cos(a),.012f,-.66f+.728f*Mathf.Sin(a),.151f,.207f,.119f,
                        i%2==0?0x84664a:0xa28c71,6);
                }
                for(int i=-1;i<=1;i++)
                    Bar(-.514f,.124f,-.66f+i*.25f,.514f,.192f,-.66f-i*.25f,.104f,Oak);
                Table(0,1.371f,2.51f,.804f,.85f,Oak);
                for(int i=0;i<8;i++)m.Drum(-.887f+i*.159f,.852f,1.432f,.063f,.071f,.049f,i<5?Straw:Terra,6);
                Basket(.824f,.852f,1.38f,.211f);
                for(int s=-1;s<=1;s+=2)
                {
                    for(int j=0;j<3;j++)
                    {
                        float z=.256f-j*1.24f;
                        m.Drum(s*2.875f,0,z,.327f,.394f,.291f,Oak,8);
                        m.Drum(s*2.875f,.394f,z,.342f,.047f,.331f,j==0?textile:Straw,8);
                    }
                    Pot(s*3.234f,.017f,1.39f,.411f,Terra);
                    Basket(s*2.629f,.017f,1.985f,.378f);
                    Post(s*1.44f,2.838f,1.849f,Walnut,.128f);
                    Box(s*1.44f,1.736f,2.842f,.753f,.074f,.166f,Oak);
                    for(int j=-2;j<=2;j++)
                    {
                        float x=s*1.44f+j*.127f;
                        float h=.875f-.095f*Mathf.Abs(j);
                        Box(x,1.744f-h,2.761f,.119f,h,.054f,j%2==0?Straw:accent);
                    }
                }
                return;
            }
            // The public benches face each other. Keep both the processional
            // aisle and the space behind the clerk's desk free for actors.
            Rug(0,-1.014f,2.1f,5.048f,textile);
            CouncilWeave();
            int frame=modern?Rail:Walnut;
            Table(0,1.411f,3.316f,.857f,.916f,modern?Pine:Oak);
            Box(0,.217f,1.011f,3.012f,.584f,.094f,frame);
            for(int i=-1;i<=1;i++)
            {
                Box(i*.966f,.274f,.958f,.864f,.459f,.044f,accent);
                Box(i*.966f,.331f,.931f,.731f,.344f,.017f,modern?Steel:Oak);
            }
            if(modern)Computer(-.923f,1.396f,.919f);
            else for(int i=0;i<4;i++)Book(-1.08f,.922f+.059f*i,1.327f,vols[i]);
            Box(.137f,.918f,1.411f,.922f,.016f,.53f,Cream);
            Cup(.882f,.921f,1.282f);
            float sill=sides==0?.865f:RoundSill;
            Box(0,.007f,3.298f,2.897f,sill,.135f,frame);
            for(int s=-1;s<=1;s+=2)
            {
                if(sides==0)Books(s*3.181f,0,3.337f,2.354f,4);
                else Books(s*3.503f,0,1.85f,1.011f,3);
                float u=s*(sides==0?1.757f:1.61f);
                Post(u,2.847f,sill,frame,.111f);
                for(int j=0;j<3;j++)
                {
                    float z=.256f-j*1.24f;
                    Stool(s*2.875f,z);
                    ChairBack(s*3.11f,z,true);
                    Box(s*2.863f,.433f,z,.466f,.039f,.435f,textile);
                }
                if(sides==0)
                {
                    Plant(s*4.081f,0,-2.826f,.371f);
                    Table(s*4.294f,-.528f,.648f,2.558f,.858f,Oak);
                    for(int j=0;j<4;j++)Book(s*4.295f,.861f,-1.415f+.523f*j,vols[3-j]);
                }
            }
        }

        // Batch the high backboard and both standards into the retractable
        // rear wall. From behind the hall they must not hide the speaker.
        void CouncilDisplay(CityStreetCraft wall)
        {
            if(use!=CityInteriorUse.Civic || era<=1)return;
            int frame=modern?Rail:Walnut;
            float sill=sides==0?.865f:RoundSill;
            Vector3 Local(float x,float y,float z)=>sides==0?new Vector3(-x,y-sill,3.89f-z):new Vector3(x,y-sill,z);
            void Panel(float x,float y,float z,float w,float h,float d,int color)
            {
                var p=Local(x,y,z);
                wall.Box(p.x,p.y,p.z,w,h,d,color);
            }
            Panel(0,sill,3.298f,2.897f,2.495f-sill,.135f,frame);
            Panel(0,.907f,3.214f,2.758f,1.456f,.045f,Bronze);
            Panel(0,.991f,3.181f,2.592f,1.283f,.029f,modern?0xacc7b8:Canvas);
            for(int i=0;i<7;i++)
            {
                float x=-1.144f+i*.325f;
                float y=i is 2 or 3?1.821f:1.618f;
                float next=i is 1 or 2?1.821f:1.618f;
                wall.Beam(Local(x,y,3.143f),Local(x+.326f,next,3.143f),.079f,.079f,Teal);
                wall.Beam(Local(x,1.095f+i*.127f,3.108f),Local(x+.33f,1.222f+i*.127f,3.108f),.042f,.042f,Terra);
                if((i&1)==0)Panel(x,1.053f+i*.127f,3.074f,.086f,.093f,.077f,Walnut);
            }
            for(int s=-1;s<=1;s+=2)
            {
                float u=s*(sides==0?1.757f:1.61f);
                Panel(u,sill,2.847f,.111f,2.444f-sill,.111f,frame);
                Panel(u,2.281f,2.823f,.588f,.067f,.108f,Bronze);
                Panel(u,.872f,2.767f,.473f,1.41f,.041f,accent);
                Panel(u,.958f,2.731f,.472f,.06f,.055f,Straw);
            }
        }

        void Distribution()
        {
            switch(use)
            {
                case CityInteriorUse.Station: case CityInteriorUse.Metro:
                    // The concourse faces the platform. Doors open on the
                    // platform side only, using the same dwell clock as rail.
                    if(floor==1)
                    {
                        Box(0,.004f,2.734f,9.608f,.085f,1.996f,Rail);
                        for(int i=-1;i<=1;i+=2) Box(0,.089f,2.723f+i*.629f,9.591f,.044f,.101f,Steel);
                    }
                    else
                    {
                        // The gallery overlooks the two stair heads. There
                        // is only one train, never a second track upstairs.
                        for(int side=-1;side<=1;side+=2)
                        {
                            float x=side*1.879f;
                            Box(x,.013f,3.037f,1.737f,2.519f,1.046f,InkBlue);
                            Box(x,.013f,2.484f,1.321f,2.273f,.092f,Coal);
                            Box(x,2.277f,2.398f,1.778f,.28f,.219f,accent);
                            for(int n=0;n<5;n++)
                            {
                                float z=1.451f+n*.209f;
                                Box(x,.008f,z,1.387f,.097f*(1+n),.212f,Steel);
                                Box(x,.103f+n*.097f,z-.079f,1.368f,.009f,.042f,0xfcd876);
                            }
                            for(int hand=-1;hand<=1;hand+=2)
                            {
                                float edge=x+hand*.711f;
                                Post(edge,1.422f,.956f,Rail,.075f);
                                Post(edge,2.391f,1.379f,Rail,.075f);
                                Bar(edge,.948f,1.386f,edge,1.386f,2.442f,.074f,Rail);
                                Bar(x,2.349f,2.267f,x+hand*.128f,2.459f,2.267f,.043f,Cream);
                            }
                        }
                    }
                    Box(0,.021f,1.308f,9.571f,.024f,.313f,0xeaad43);
                    for(int i=-4;i<=4;i++)Box(i*1.052f,.045f,1.301f,.724f,.008f,.079f,0xffda85);
                    for(int i=-2;i<=2;i++)
                    {
                        Box(i*1.167f,.018f,-.949f,.273f,.953f,.872f,Steel);
                        Box(i*1.167f,.97f,-.948f,.279f,.09f,.911f,InkBlue);
                        Box(i*1.167f,1.06f,-1.151f,.182f,.025f,.171f,Teal);
                    }
                    Box(-3.668f,.023f,-1.457f,1.248f,1.081f,.993f,accent);
                    Box(-3.668f,1.088f,-1.462f,1.314f,.087f,1.063f,Steel);
                    Box(-3.668f,1.18f,-1.397f,.665f,.352f,.135f,InkBlue);
                    TicketWindow();
                    for(int i=-1;i<=1;i+=2)
                    {
                        Post(i*2.91f,.591f,2.52f,InkBlue,.092f);
                        Box(i*2.91f,2.091f,.578f,1.726f,.469f,.13f,accent);
                        for(int j=-2;j<=2;j++)Box(i*2.91f+j*.313f,2.247f,.497f,.186f,.104f,.038f,Cream);
                    }
                    break;
                case CityInteriorUse.FishShop:
                    // Inland sales counter, never the open water or ferry
                    // used at a wharf. A balance hangs over the left tray.
                    Rack(-3.321f,-2.92f,2.146f,2);
                    Rack(3.273f,-2.92f,2.14f,2);
                    Table(0,1.128f,5.582f,1.117f,.813f,modern?Steel:Pine);
                    Box(-1.509f,.813f,1.27f,.728f,.064f,.497f,Walnut);
                    Box(-1.509f,.851f,1.367f,.084f,.936f,.086f,Bronze);
                    Bar(-1.509f,1.753f,1.368f,-1.509f,1.753f,.956f,.068f,Bronze);
                    Box(1.333f,.814f,1.052f,1.844f,.032f,.78f,Walnut);
                    for(int i=0;i<2;i++)
                    {
                        float x=2.533f+i*.886f;
                        m.Drum(x,0,2.877f,.349f,.816f,.431f,Oak,12,Pine);
                        for(int band=0;band<2;band++)
                            m.Rim(x,.14f+band*.484f,2.877f,.37f+.048f*band,.035f,.059f,Rail,12);
                        m.Drum(x,.817f,2.877f,.392f,.052f,.309f,Cream,12);
                    }
                    // Draining boards and hanging baskets dry at the back.
                    for(int s=-1;s<=1;s+=2)
                    {
                        Post(-2.78f+1.481f*s,3.139f,1.916f,Oak,.115f);
                        Bar(-2.78f+1.481f*s,1.462f,3.139f,-2.78f+1.117f*s,1.855f,3.139f,.079f,Oak);
                    }
                    Box(-2.78f,1.81f,3.139f,3.189f,.112f,.112f,Walnut);
                    for(int i=0;i<4;i++)
                    {
                        float x=-3.841f+i*.707f;
                        Box(x,1.438f,3.121f,.034f,.393f,.034f,Walnut);
                        m.Drum(x,1.281f,3.119f,.143f,.189f,.281f,Pine,10,Oak);
                        m.Drum(x,1.466f,3.119f,.289f,.031f,.29f,Straw,10);
                    }
                    for(int i=0;i<9;i++)Box(-3.968f+.311f*i,.015f,3.112f,.273f,.096f,.939f,Pine);
                    break;
                case CityInteriorUse.Harbour:
                    // A recessed berth, edge bollards, timber deck and
                    // crate trolley. Water never extends beyond this lot.
                    Box(0,.011f,2.41f,9.572f,.018f,2.655f,CityStreetCraft.Water|0x5e9da9);
                    for(int i=-7;i<=7;i++)Box(i*.639f,.008f,.733f,.62f,.171f,.777f,Pine);
                    for(int i=-2;i<=2;i++)m.Drum(i*1.783f,.081f,1.173f,.121f,.46f,.112f,Walnut);
                    Table(-2.961f,-1.019f,2.222f,.971f);
                    Rack(2.772f,-2.846f,1.728f,2);
                    break;
                case CityInteriorUse.Farm:
                    for(int i=-1;i<=1;i+=2)
                    {
                        for(int n=0;n<4;n++)Post(i*(1.373f+n*1.051f),1.764f,1.214f,Oak);
                        for(int n=0;n<3;n++)Box(i*2.966f,.213f+n*.389f,1.764f,3.205f,.115f,.093f,Pine);
                        m.Box(i*2.719f,.012f,.97f,2.133f,.517f,.534f,Oak,2.316f,.691f);
                        Box(i*2.719f,.529f,.971f,2.126f,.026f,.536f,i<0?Straw:Glass);
                    }
                    Rack(-3.196f,-2.645f,2.217f,2);
                    break;
                default:
                    for(int i=-1;i<=1;i+=2)
                    {
                        Rack(i*3.283f,2.963f,2.497f,3);
                        Rack(i*2.929f,-3.137f,1.445f,2);
                    }
                    if(use==CityInteriorUse.Parcel)
                    {
                        Box(-.126f,.067f,.951f,6.718f,.66f,1.078f,InkBlue);
                        for(int i=-1;i<=1;i+=2)
                        {
                            Box(-.126f,.733f,.954f+i*.525f,6.789f,.168f,.092f,Steel);
                            Post(.051f,.95f+i*.621f,1.961f,0x488b90,.13f);
                        }
                        Box(.052f,1.87f,.947f,.428f,.148f,1.407f,accent);
                    }
                    else if(use==CityInteriorUse.Granary)
                    {
                        LedgerTable(.161f,1.118f);
                        Stool(.126f,.299f,1);
                        // A slatted sieve slides on timber rails over a tapered
                        // hopper. A clear aisle leads to the outbound racks.
                        int frame=modern?Rail:Walnut;
                        for(int s=-1;s<=1;s+=2)
                        {
                            Post(-2.912f+s*.747f,.598f,.823f,frame,.102f);
                            Post(-2.912f+s*.747f,1.394f,.823f,frame,.102f);
                            Box(-2.912f,.762f,.996f+s*.251f,1.691f,.061f,.083f,frame);
                            Box(-2.912f+s*.764f,.823f,.996f,.092f,.173f,.795f,Pine);
                        }
                        m.Box(-2.912f,.452f,.996f,.272f,.302f,.203f,modern?Steel:Oak,1.251f,.672f);
                        Box(-2.912f,.752f,.996f,1.162f,.006f,.536f,Coal);
                        Box(-2.912f,.405f,.996f,.241f,.051f,.182f,Rail);
                        m.Drum(-2.912f,.014f,.996f,.351f,.093f,.355f,Oak,10);
                        m.Rim(-2.912f,.105f,.996f,.353f,.042f,.158f,Pine,10);
                    }
                    else
                    {
                        LedgerTable(.161f,1.118f);
                        m.Drum(-3.083f,.006f,.271f,.577f,.123f,.586f,Steel);
                    }
                    break;
            }
        }
    }
}
