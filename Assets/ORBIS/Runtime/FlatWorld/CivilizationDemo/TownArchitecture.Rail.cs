using UnityEngine;

namespace Orbis.Flat
{
    internal enum RailPart { Boiler, Coach, Motor, Wheel, Rod, Tank, Board, Doors, Buffer, Stairs, Shelter, Semaphore, Apron, HallFront, Clock, Hand, Square,
        Crossbuck, TimberPost, RoadGate, TimberGate, RedLamp, CrossingDeck, StopStripe,
        Underground, SubwayHouse, PortalLeaf, Count }

    public static partial class TownArchitecture
    {
        static readonly Mesh[] rollingStock=new Mesh[(int)RailPart.Count];
        internal static Mesh RailVehicle(RailPart part)
        {
            if(rollingStock[(int)part])return rollingStock[(int)part];
            const uint coal=0x273036, iron=0x434b51, rods=0xb7bdb5, deep=0x23514c, brick=0xad3930, trim=0xbd813d,
                cream=0xf1e1bc, gold=0xe4af53, glass=0x334b55, blue=0x2a547e, sky=0x7796a1, white=0xe3e6df;
            var f=new Form(false);
            void Box(float x,float y,float z,float w,float h,float d,uint c)=>f.Box(x,y,z,w,h,d,c);
            void Rod(float x,float y,float z,float x2,float y2,float z2,float d,uint c)=>
                f.Beam(P(x,y,z),P(x2,y2,z2),d,d,c);
            switch(part)
            {
                case RailPart.Underground:
                case RailPart.SubwayHouse:
                {
                    // Front is the negative X kerb. The double passage is
                    // clear from the ticket machines through the sliding doors.
                    bool modern=part==RailPart.Underground;
                    uint wall=modern?0xc5d2dcu:0xb67552u;
                    uint edge=modern?0x39396d:deep;
                    Box(0,.009f,0,3.84f,.07f,5.67f,0xc5c2b8);
                    Box(-2.09f,.009f,0,.58f,.07f,2.77f,0xc5c2b8);
                    Box(1.69f,.08f,0,.39f,2.73f,5.57f,wall);
                    Box(1.457f,.074f,0,.17f,2.38f,2.32f,0x18212e);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        float z=sign*1.94f;
                        Box(.89f,.08f,z,1.32f,2.56f,1.57f,wall);
                        Box(-.43f,.08f,2.62f*sign,2.75f,.56f,.31f,edge);
                        Box(-.43f,.64f,2.62f*sign,2.66f,1.81f,.14f,glass);
                        for(int j=0;j<3;j++)
                        {
                            float x=-1.65f+.89f*j;
                            Box(x,.632f,sign*2.62f,.081f,1.99f,.218f,edge);
                            Box(x+.39f,.948f,sign*2.62f,.69f,1.42f,.16f,modern?sky:0x607676);
                        }
                        Box(-1.71f,.07f,sign*2.47f,.27f,2.65f,.43f,edge);
                        Box(-1.71f,.07f,sign*2.47f,.36f,.6f,.55f,wall);
                        Box(-1.72f,2.19f,sign*2.47f,.33f,.346f,.52f,cream);
                        Box(-.74f,.08f,z,.82f,1.14f,.64f,edge);
                        Box(-.769f,1.207f,z,.77f,.41f,.57f,wall);
                        Box(-1.165f,1.235f,z,.07f,.31f,.491f,glass);
                        Box(-1.188f,.783f,z,.048f,.092f,.42f,gold);
                        Box(.144f,.08f,sign*1.089f,.22f,2.43f,.176f,edge);
                        Box(-.93f,.077f,sign*1.126f,2.017f,.012f,.103f,0xe2b952);
                    }
                    Box(0,2.566f,0,3.86f,.188f,5.69f,edge);
                    Box(.11f,2.752f,0,3.49f,.16f,5.31f,wall);
                    for(int i=-3;i<=3;i++)
                        Box(.13f,2.904f,.61f*i,2.756f,.075f,.525f,modern?sky:0x607271);
                    Box(-1.816f,2.41f,0,.16f,.66f,3.75f,edge);
                    // Train pictogram and separate direction marks are
                    // readable from either end of the sidewalk.
                    Box(-1.918f,2.465f,0,.042f,.491f,.621f,white);
                    Box(-1.953f,2.68f,0,.032f,.189f,.497f,edge);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        Box(-1.954f,2.525f,.18f*sign,.026f,.092f,.084f,edge);
                        Box(-1.932f,2.674f,1.11f*sign,.043f,.063f,.82f,white);
                        for(int hand=-1;hand<=1;hand+=2)
                            Rod(-1.933f,2.701f,sign*.699f,-1.933f,2.701f+.17f*hand,sign*.955f,.057f,white);
                    }
                    if(!modern)
                    {
                        for(int i=-2;i<=2;i++)
                            Box(.1f,3.02f-Mathf.Abs(i)*.082f,i*1.06f,3.66f,.18f,1.11f,deep);
                        Box(.1f,3.206f,0,3.67f,.09f,.216f,trim);
                    }
                    break;
                }
                case RailPart.PortalLeaf:
                    Box(0,.079f,0,.084f,2.303f,1.009f,iron);
                    Box(-.033f,.714f,0,.041f,1.489f,.88f,sky);
                    Box(-.059f,1.226f,0,.044f,.087f,.91f,cream);
                    break;
                case RailPart.CrossingDeck:
                    // The deck is scaled only along Z. Rail heads stay at
                    // +/- .75 m and their flangeways remain clear of paving.
                    Box(0,.033f,0,1.237f,.075f,1,0x756e62);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        Box(sign*1.148f,.033f,0,.617f,.075f,1,0x857c6c);
                        Box(sign*.61f,.101f,0,.046f,.009f,1,iron);
                        Box(sign*1.455f,.064f,0,.038f,.045f,1,0x51473f);
                    }
                    for(int i=-4;i<=4;i++)Box(0,.108f,i*.109f,1.205f,.004f,.005f,0x473d38);
                    break;
                case RailPart.StopStripe:
                    Box(0,.057f,0,.243f,.009f,1,0xf5f1dd);
                    break;
                case RailPart.Crossbuck:
                case RailPart.TimberPost:
                {
                    bool electric=part==RailPart.Crossbuck;
                    uint mast=electric?iron:0x6c4a32;
                    // Offset the upright behind the rotating barrier. The
                    // driver's sightline is along +X, the arm extends in +Z.
                    Box(-.125f,.083f,0,.53f,.243f,.451f,0x807769);
                    Box(-.226f,.303f,0,.142f,2.924f,.154f,mast);
                    Box(-.061f,.352f,0,.372f,.886f,.346f,electric?gold:trim);
                    Box(-.021f,.527f,0,.31f,.161f,.372f,mast);
                    Box(.046f,.924f,0,.307f,.221f,.22f,iron);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        float x=-.329f+sign*.048f;
                        Rod(x,2.419f,-.609f*sign,x,3.331f,.609f*sign,.137f,cream);
                        for(int end=-1;end<=1;end+=2)
                            Rod(x,2.875f+.296f*end,.395f*end*sign,x,2.875f+.438f*end,.585f*end*sign,.143f,brick);
                        if(!electric)continue;
                        Box(-.253f,1.818f,.241f*sign,.218f,.398f,.409f,coal);
                        Box(-.371f,1.879f,.241f*sign,.054f,.271f,.272f,0x481c23);
                        Box(-.391f,2.182f,.241f*sign,.33f,.04f,.389f,iron);
                    }
                    if(!electric)
                    {
                        Box(-.238f,1.722f,0,.284f,.468f,.302f,iron);
                        Box(-.239f,1.818f,0,.348f,.274f,.332f,glass);
                    }
                    break;
                }
                case RailPart.RedLamp:
                {
                    var lamp=new CityStreetCraft();
                    const int red=CityStreetCraft.LED|0xff2720;
                    lamp.Box(-.408f,1.896f,0,.058f,.242f,.237f,red);
                    lamp.Drum(-.409f,2.222f,0,.125f,.022f,.119f,red,10);
                    var meshLight=lamp.Finish("Railway · warning lamp");
                    meshLight.hideFlags=HideFlags.HideAndDontSave;
                    return rollingStock[(int)part]=meshLight;
                }
                case RailPart.RoadGate:
                case RailPart.TimberGate:
                    // Normalised Z makes one model fit alleys and avenues.
                    Box(0,-.068f,.494f,.135f,.136f,1.012f,part==RailPart.RoadGate?white:0xb28856);
                    for(int i=0;i<5;i++)Box(0,-.072f,.15f+i*.2f,.143f,.144f,.098f,
                        part==RailPart.RoadGate?0xea4130:cream);
                    Box(0,-.124f,-.061f,.22f,.218f,.118f,iron);
                    break;
                case RailPart.Boiler:
                    Box(0,.898f,0,2.27f,.432f,10.66f,coal);
                    Box(0,1.277f,0,2.435f,.127f,10.8f,brick);
                    Box(0,1.39f,-3.193f,2.39f,1.14f,3.914f,deep);
                    Box(0,2.526f,-3.193f,2.332f,1.193f,3.904f,glass);
                    Box(0,3.693f,-3.193f,2.58f,.23f,4.204f,coal);
                    Box(0,3.903f,-3.193f,1.681f,.153f,3.893f,iron);
                    for(int side=-1;side<=1;side+=2)
                    {
                        for(int j=0;j<4;j++)Box(side*1.153f,2.412f,-5.033f+j*1.216f,.148f,1.348f,.216f,deep);
                        Box(side*1.19f,1.67f,-3.207f,.086f,.625f,1,trim);
                        Box(side*1.24f,1.76f,-3.207f,.049f,.469f,.854f,coal);
                        Rod(side*.931f,1.79f,-1.19f,side*.931f,1.79f,4.86f,.128f,rods);
                        Box(side*.845f,.77f,3.64f,.48f,.57f,1.029f,iron);
                        Box(side*.94f,.819f,5.303f,.405f,.391f,.33f,iron);
                    }
                    Box(0,.784f,5.16f,2.54f,.447f,.286f,brick);
                    f.Round(0,2.787f,3.693f,.287f,.435f,1.354f,1,coal,14);
                    f.Round(0,4.074f,3.693f,.461f,.407f,.158f,1,trim,14);
                    f.Round(0,2.91f,1.315f,.378f,.343f,.687f,1,deep,12);
                    f.Round(0,3.568f,1.315f,.336f,.19f,.143f,1,gold,12);
                    Box(0,2.982f,4.695f,.498f,.472f,.333f,trim);
                    Box(0,3.033f,4.884f,.334f,.326f,.041f,cream);
                    break;
                case RailPart.Tank: // local Y becomes the horizontal boiler axis
                    f.Round(0,0,0,.88f,.88f,5.99f,1,deep,18);
                    f.Round(0,5.092f,0,.91f,.91f,1.016f,1,coal,18);
                    f.Round(0,6.101f,0,.832f,.689f,.211f,1,iron,18);
                    f.Round(0,6.289f,0,.625f,.625f,.077f,1,coal,18);
                    f.Round(0,6.351f,0,.143f,.147f,.087f,1,trim,12);
                    for(int j=0;j<6;j++)f.Round(0,j*.972f+.16f,0,.904f,.904f,.075f,1,j==5?iron:trim,16);
                    break;
                case RailPart.Wheel:
                    f.Round(0,-.103f,0,.692f,.692f,.206f,1,coal,20);
                    f.Round(0,-.116f,0,.616f,.616f,.232f,1,rods,20);
                    f.Round(0,-.127f,0,.546f,.546f,.254f,1,iron,16);
                    for(int i=0;i<12;i++)
                    {
                        float angle=i*Mathf.PI/6;
                        f.Beam(Vector3.zero,P(.599f*Mathf.Cos(angle),0,.599f*Mathf.Sin(angle)),.29f,.117f,brick);
                    }
                    f.Round(0,-.184f,0,.174f,.174f,.368f,1,trim,10);
                    break;
                case RailPart.Rod:
                    Box(0,-.055f,0,.085f,.11f,3.131f,rods);
                    foreach(int i in new[]{-1,0,1})Box(0,-.102f,i*1.49f,.132f,.204f,.204f,brick);
                    break;
                case RailPart.Coach:
                case RailPart.Motor:
                {
                    bool motor=part==RailPart.Motor;
                    uint paint=motor?white:deep;
                    Box(0,.696f,0,2.403f,.412f,10.86f,coal);
                    Box(0,1.031f,0,2.65f,.864f,10.915f,paint);
                    Box(0,1.881f,0,2.612f,1.171f,10.904f,glass);
                    Box(0,3.044f,0,2.667f,.36f,10.873f,paint);
                    Box(0,3.328f,0,2.471f,.244f,10.739f,motor?white:iron);
                    Box(0,3.554f,0,1.754f,.129f,10.56f,motor?rods:coal);
                    Box(0,3.661f,.273f,1.543f,.153f,3.37f,motor?iron:trim);
                    Box(0,.674f,-5.517f,.916f,.411f,.469f,iron);
                    Box(0,.721f,5.472f,.617f,.378f,.353f,iron);
                    for(int n=0;n<8;n++)Box(0,3.81f,-.844f+n*.317f,1.228f,.043f,.102f,coal);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Box(side*1.32f,1.297f,0,.05f,motor?.34f:.105f,10.862f,motor?blue:gold);
                        Box(side*1.327f,1.798f,0,.043f,.073f,10.887f,motor?sky:trim);
                        Box(side*1.304f,2.728f,0,.052f,.247f,10.728f,sky);
                        for(int i=0;i<=9;i++) Box(side*1.319f,1.81f,-5.339f+i*1.182f,.068f,1.309f,.154f,paint);
                        Box(0,.408f,side*3.535f,2.174f,.466f,2.48f,iron);
                        Box(side*1.321f,1.006f,-CityStreetRail.DoorInset,.088f,2.102f,1.336f,coal);
                        if(motor)
                        {
                            Box(side*.875f,1.386f,5.468f,.404f,.264f,.074f,cream);
                            Box(side*.987f,2.137f,5.464f,.089f,.958f,.088f,white);
                        }
                    }
                    if(motor)
                    {
                        Box(0,1.158f,5.472f,1.417f,.377f,.076f,blue);
                        Box(0,2.836f,5.47f,1.29f,.135f,.067f,gold);
                        foreach(int side in new[]{-1,1})
                        {
                            Rod(side*.472f,3.67f,-3.54f,side*.472f,4.226f,-2.33f,.059f,coal);
                            Rod(side*.472f,4.226f,-2.33f,side*.472f,4.718f,-3.11f,.059f,coal);
                        }
                        Box(0,4.71f,-3.11f,1.815f,.079f,.097f,iron);
                    }
                    break;
                }
                case RailPart.Doors:
                    Box(0,1.062f,0,.067f,2.007f,.625f,rods);
                    Box(0,1.871f,0,.079f,.912f,.518f,glass);
                    Box(0,1.445f,0,.091f,.105f,.602f,gold);
                    break;
                case RailPart.Buffer:
                    Box(0,.513f,0,2.14f,.459f,.264f,brick);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Rod(side*.72f,.11f,.92f,side*.72f,1.013f,0,.146f,iron);
                        Box(side*.73f,.649f,-.154f,.544f,.236f,.154f,cream);
                    }
                    break;
                case RailPart.Board:
                    Box(0,.032f,0,2.602f,.885f,9.991f,0x998f7d);
                    Box(0,.917f,0,2.645f,.099f,10.007f,0xd9cdb6);
                    Box(1.09f,1.012f,0,.186f,.023f,10.004f,gold);
                    for(int i=0;i<9;i++)Box(0,1.015f,-4+i,2.52f,.014f,.018f,0xb3a994);
                    break;
                case RailPart.Stairs:
                    for(int i=0;i<6;i++)Box(0,0,.224f+i*.409f,2.622f,(6-i)*.17f,.41f,0xe1d6c1);
                    break;
                case RailPart.Shelter:
                    for(int i=-1;i<=1;i+=2)
                    {
                        Box(-.84f,1.015f,i*3.315f,.141f,3.046f,.146f,deep);
                        Rod(-.84f,3.023f,i*3.315f,.704f,3.913f,i*3.315f,.119f,iron);
                    }
                    Box(0,3.903f,0,2.815f,.199f,9.41f,deep);
                    Box(0,4.099f,0,2.766f,.091f,9.367f,rods);
                    Box(-.859f,1.38f,0,.54f,.128f,2.313f,trim);
                    Box(-1.034f,1.063f,0,.174f,.911f,2.28f,trim);
                    Box(-.832f,3.193f,0,.11f,.477f,2.026f,blue);
                    Box(-.766f,3.371f,0,.031f,.097f,1.416f,cream);
                    break;
                case RailPart.Apron:
                    Box(0,.024f,0,1,.047f,1,0xc4b397);
                    Box(.475f,.069f,0,.042f,.018f,1,0xdbcfb7);
                    Box(-.475f,.069f,0,.042f,.018f,1,0xdbcfb7);
                    break;
                case RailPart.Square:
                    // The middle stays open between the main doors and the street.
                    Box(-4.13f,.024f,0,8.34f,.05f,28.28f,0xd4c7af);
                    for(int j=-7;j<=7;j++)Box(-4.13f,.074f,j*1.98f,8.34f,.009f,.057f,0xb8a688);
                    Box(-8.14f,.074f,0,.23f,.027f,28.26f,0x988975);
                    for(int side=-1;side<=1;side+=2)
                    {
                        float s=side*10.15f;
                        Box(-4.13f,.074f,side*1.41f,8.3f,.018f,.164f,0xe9dbc2);
                        Box(-6.28f,.078f,s,1.86f,.47f,3.09f,iron);
                        Box(-6.28f,.549f,s,1.96f,.086f,3.18f,0xe0d2b9);
                        for(int j=-1;j<=1;j++)
                            f.Round(-6.28f,.63f,s+j*.958f,.84f,.56f,.519f,.82f,
                                j==0?0x447645u:0x6b8a51u,7);
                        for(int j=-1;j<=1;j+=2)
                            Box(-6.21f,.089f,6.59f*side+j*.73f,.5f,.383f,.112f,iron);
                        for(int j=0;j<3;j++)Box(-6.442f+.235f*j,.467f,6.59f*side,.206f,.082f,2.24f,trim);
                        Box(-6.52f,.537f,6.59f*side,.087f,.437f,2.24f,0x936a42);
                        float light=side*4.37f;
                        f.Round(-6.4f,.08f,light,.205f,.205f,.31f,1,iron,8);
                        f.Round(-6.4f,.389f,light,.081f,.081f,2.676f,1,deep,8);
                        f.Round(-6.4f,3.067f,light,.209f,.209f,.51f,.94f,cream,8);
                        f.Round(-6.4f,3.582f,light,.288f,.288f,.137f,.48f,deep,8);
                    }
                    // A roofed timetable case faces arrivals from the doors.
                    for(int i=-1;i<=1;i+=2)Box(-3.1f,.079f,-4.09f+i*.76f,.094f,1.94f,.093f,deep);
                    Box(-3.1f,1.01f,-4.09f,.217f,1.16f,1.8f,deep);
                    Box(-2.981f,1.084f,-4.09f,.036f,.879f,1.615f,cream);
                    for(int j=0;j<4;j++)Box(-2.96f,1.21f+j*.189f,-4.09f,.028f,.048f,1.34f,blue);
                    Box(-3.023f,2.174f,-4.09f,.71f,.089f,2.037f,deep);
                    break;
                case RailPart.HallFront:
                    // Platform side is at +X. A covered entrance, masonry
                    // piers, copper gutters and baggage cart face the town.
                    Box(-2.27f,.31f,0,.37f,.272f,21.15f,iron);
                    Box(-2.15f,4.18f,0,.303f,.215f,21.29f,deep);
                    Box(-2.11f,4.49f,0,.177f,.082f,21.16f,trim);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Box(-3.329f,.085f,side*1.19f,.592f,3.352f,.278f,deep);
                        Box(-3.378f,.088f,side*.378f,.152f,2.418f,.716f,glass);
                        Box(-3.461f,1.617f,side*.377f,.071f,.076f,.765f,trim);
                        Box(-3.361f,.104f,side*1.19f,.748f,.546f,.478f,cream);
                        for(int i=0;i<5;i++)
                        {
                            float z=side*(2.212f+i*1.993f);
                            Box(-2.145f,.14f,z,.243f,4.162f,.138f,cream);
                            Box(-2.194f,.15f,z,.335f,.784f,.279f,rods);
                        }
                        Box(-2.698f,6.13f,side*.577f,1.46f,6.569f,.104f,deep);
                    }
                    Box(-2.65f,9.571f,0,1.72f,.237f,1.664f,deep);
                    Box(-2.65f,12.05f,0,1.709f,.206f,1.649f,trim);
                    Box(-3.403f,3.174f,0,1.159f,.227f,3.893f,deep);
                    Box(-3.351f,3.358f,0,1.034f,.095f,3.812f,trim);
                    Box(-3.457f,2.573f,0,.134f,.479f,1.633f,deep);
                    Box(-3.539f,2.752f,0,.063f,.143f,1.312f,cream);
                    Box(-3.331f,.094f,0,1.535f,.174f,2.659f,rods);
                    Box(-3.169f,.258f,0,.912f,.153f,2.499f,cream);
                    Box(-3.101f,.556f,5,.91f,.096f,1.881f,iron);
                    for(int i=0;i<3;i++)
                    {
                        Box(-3.167f,.633f,4.451f+i*.53f,.66f,.49f,.51f,i==1?trim:brick);
                        Box(-3.167f,1.107f,4.451f+i*.53f,.094f,.046f,.505f,gold);
                    }
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(-3.095f,.145f,5+s*.617f,.848f,.446f,.337f,coal);
                        Box(-3.095f,.599f,5+s*.96f,.791f,.741f,.082f,iron);
                    }
                    break;
                case RailPart.Clock:
                    f.Round(0,0,0,1.077f,1.077f,.16f,1,deep,18);
                    f.Round(0,.151f,0,.942f,.942f,.072f,1,trim,18);
                    f.Round(0,.209f,0,.877f,.877f,.061f,1,cream,18);
                    for(int i=0;i<12;i++)
                    {
                        float angle=i*Mathf.PI/6;
                        Box(.726f*Mathf.Sin(angle),.267f,.726f*Mathf.Cos(angle),.081f,.043f,.081f,coal);
                    }
                    break;
                case RailPart.Hand:
                    Box(0,-.141f,0,.058f,.951f,.093f,deep);
                    break;
                case RailPart.Semaphore:
                    Box(0,.114f,0,.137f,2.973f,.137f,iron);
                    Box(0,2.55f,0,.238f,.823f,.44f,coal);
                    Box(0,2.959f,0,.261f,.251f,.252f,brick);
                    break;
            }
            var mesh=f.Finish("Railway · "+part);
            mesh.hideFlags=HideFlags.HideAndDontSave;
            return rollingStock[(int)part]=mesh;
        }
    }
}
