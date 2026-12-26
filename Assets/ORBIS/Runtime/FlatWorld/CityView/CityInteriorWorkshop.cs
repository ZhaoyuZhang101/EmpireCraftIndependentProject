using UnityEngine;
using Drive=Orbis.Flat.CityInteriorMotion.MillDrive;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // Input and dispatch racks leave the middle lane open all the way to
        // the street. Bags, workpieces and shipments are populated by the ledger.
        void Rack(float x,float z,float width,int levels)
        {
            int frame=modern?InkBlue:trim;
            for (int s=-1;s<=1;s+=2)for(int j=-1;j<=1;j+=2)
                Post(x+s*(width*.5f-.052f),z+j*.388f,.16f+levels*.553f,frame,.09f);
            for(int i=0;i<=levels;i++)
            {
                float at=.102f+i*.553f;
                Box(x,at,z,width,.062f,.844f,modern?Steel:Pine);
                if(Suite==1 || Suite==4)
                    Box(x,at+.015f,z-.423f,width-.11f,.038f,.022f,accent);
                if(Suite==2 || Suite==3)
                {
                    int slots=region.Divisions;
                    for(int j=0;j<slots;j++)
                        Box(x+width*((j+.5f)/slots-.5f),at+.007f,z-.425f,.098f,.047f,.016f,
                            j==i?accent:Canvas);
                }
            }
            for(int s=-1;s<=1;s+=2)
                Bar(x+s*(width*.5f-.065f),.163f,z+.421f,x,.092f+levels*.546f,z+.421f,.063f,frame);
            CaseHead(x,.164f+levels*.553f,z+.342f,width,.127f);
        }

        void LedgerTable(float x,float z)
        {
            Table(x,z,1.89f,.77f);
            Book(x+.45f,.775f,z,accent);Book(x+.469f,.834f,z+.05f,Teal);
            if(modern) Computer(x-.3f,z,.77f);
            else
            {
                Box(x-.342f,.773f,z,.643f,.014f,.433f,Walnut);
                for(int i=0;i<6;i++)
                {
                    float xx=x-.59f+i*.093f;
                    Box(xx,.792f,z,.015f,.012f,.405f,Bronze);
                    for(int j=0;j<3;j++)Box(xx,.803f,z-.136f+j*.083f+(i%3)*.046f,.082f,.049f,.052f,Straw);
                }
                Cup(x+.083f,.773f,z+.212f);
            }
        }

        void FurnishMill()
        {
            const float x=Drive.Wheel, y=Drive.Height, z=Drive.BeltZ;
            const float runner=Drive.Runner, stone=Drive.StoneZ;
            // An undershot wheel sits inside the headrace. An inland
            // sailshaft rests on dry timber sleepers with no water tray.
            for(int side=-1;side<=1;side+=2)
            {
                float post=x+1.241f*side;
                Post(post,3.237f,y,Oak,.202f);
                Bar(post,1.411f,3.237f,x+side*.504f,.251f,3.237f,.115f,Walnut);
                if(waterMill)
                {
                    Box(x,.012f,2.741f+side*.552f,3.853f,.495f,.174f,0x73695f);
                    for(int i=0;i<8;i++)
                        Box(x+(i-3.5f)*.479f,.508f,2.741f+side*.552f,.465f,.066f,.202f,
                            i%2==0?0xa69785:0x908672);
                }
                else Box(post,.013f,2.812f,.324f,.12f,1.3f,Walnut);
                float span=Drive.BeltLength;
                m.Beam(new Vector3(Drive.TangentX(0),Drive.TangentY(0,side),z),
                    new Vector3(Drive.TangentX(span),Drive.TangentY(span,side),z),.032f,.098f,Coal);
            }
            if(waterMill)
            {
                Box(x,.013f,2.741f,3.796f,Drive.Race-.013f,.953f,CityStreetCraft.Water|0x548b97);
                for(int side=-1;side<=1;side+=2)
                {
                    float end=x+side*1.821f;
                    Box(end,.012f,2.741f,.146f,.585f,.951f,Walnut);
                    for(int i=-3;i<=3;i++)
                        Box(end-side*.086f,.316f,2.741f+i*.121f,.042f,.258f,.051f,Pine);
                }
            }
            Box(x,y-.061f,3.237f,2.63f,.125f,.134f,Oak);
            Box(x,y-.064f,2.697f,.127f,.128f,1.183f,Rail);
            Box(x,y-.169f,3.237f,.339f,.338f,.212f,Bronze);
            Box(runner,y-.048f,1.979f,.096f,.096f,.692f,Rail);
            Post(runner,2.321f,1.562f,Oak,.144f);
            Box(runner,y-.087f,2.318f,.192f,.173f,.144f,Bronze);
            m.Drum(runner,.01f,stone,.871f,.653f,.808f,0x8c7054,12,0x907858);
            m.Rim(runner,.173f,stone,.858f,.056f,.046f,Rail);
            m.Rim(runner,.539f,stone,.824f,.056f,.046f,Rail);
            m.Drum(runner,.661f,stone,.885f,.173f,.884f,0x878984,16);
            m.Drum(runner,1.145f,stone,.057f,.184f,.057f,Bronze);
            // The hopper is beside the crown wheel, with a short wooden
            // shoe to feed the central eye of the stone.
            const float hx=Drive.HopperX,hz=Drive.HopperZ,lip=Drive.ThroatY;
            for(int side=-1;side<=1;side+=2)
            {
                Post(-.991f,hz+side*.254f,lip,Oak,.093f);
                Box(hx-.017f,lip-.059f,hz+side*.291f,.838f,.066f,.066f,Walnut);
                Box(hx+side*.335f,lip-.059f,hz,.064f,.066f,.529f,Oak);
            }
            m.Box(hx,1.126f,hz,.184f,lip-1.154f,.169f,Pine,.665f,.551f);
            Box(hx,lip-.025f,hz,.577f,.008f,.479f,Walnut);
            Bar(hx,1.154f,hz,-.123f,1.105f,1.336f,.092f,Oak);
            // The flour spout sits above an open receiving sack.
            Box(runner,.573f,.506f,.322f,.108f,.549f,Oak);
            for(int side=-1;side<=1;side+=2)
                Box(runner+side*.151f,.681f,.506f,.039f,.094f,.549f,Pine);
            m.Drum(runner,.013f,.267f,.184f,.237f,.227f,Canvas,10,Straw);
            m.Drum(runner,.249f,.267f,.227f,.073f,.191f,Canvas,10,Straw);
            m.Rim(runner,.322f,.267f,.194f,.024f,.037f,Walnut,10);
            m.Drum(runner,.319f,.267f,.179f,.006f,.178f,Walnut,10);
            LedgerTable(3.204f,2.809f);Stool(3.19f,2.011f,1);
        }

        // A fitted joiner's shop. These are fixtures in the floor mesh:
        // saleable boards and doors only exist in CarpenterStock, which
        // reads the order. The central aisle and assembly top stay clear.
        void JoineryFittings()
        {
            int frame=modern?InkBlue:Walnut,rule=modern?Steel:Straw;
            // A freestanding tool rail against the solid bay beside the
            // window. Do not attach tools to an independently lowered wall.
            for(int s=-1;s<=1;s+=2)
                Post(3.258f+s*.816f,3.574f,2.169f,frame,.11f);
            Box(3.258f,.816f,3.491f,1.732f,1.322f,.128f,modern?Teal:Oak);
            Box(3.258f,2.126f,3.47f,1.858f,.086f,.251f,frame);
            Box(3.273f,1.488f,3.361f,1.625f,.101f,.157f,Walnut);
            for(int i=0;i<4;i++)
            {
                float x=2.602f+i*.194f;
                Box(x,1.168f+i*.053f,3.351f,.061f+i*.013f,.387f-i*.053f,.044f,Steel);
                m.Drum(x,1.566f,3.351f,.055f,.301f,.072f,(i&1)==0?Pine:Straw,6);
                m.Drum(x,1.571f,3.351f,.065f,.045f,.062f,Bronze,6);
            }
            // Wooden mallet, marking square and the graduated bench edge.
            Box(3.474f,1.169f,3.34f,.071f,.654f,.071f,Pine);
            Box(3.474f,1.718f,3.34f,.318f,.175f,.161f,Straw);
            Box(3.955f,1.157f,3.347f,.072f,.735f,.045f,rule);
            Box(3.838f,1.153f,3.347f,.296f,.077f,.083f,frame);
            Box(0,.823f,1.536f,2.654f,.018f,.098f,rule);
            for(int i=-9;i<=9;i++)
                Box(i*.135f,.841f,1.516f,.012f,.006f,i%3==0?.073f:.036f,Coal);
            for(int s=-1;s<=1;s+=2)
            {
                Box(s*.678f,.332f,1.092f,1.334f,.332f,.872f,Oak);
                Box(s*.678f,.368f,.642f,1.264f,.24f,.051f,Pine);
                Box(s*.678f,.465f,.592f,.327f,.062f,.078f,frame);
            }
            // Window drafting desk. Draw the stiles and rails on a rolled
            // pattern in pre-industrial shops or a blueprint in later eras.
            Table(-.196f,3.259f,3.418f,.855f,.789f,modern?InkBlue:Oak);
            int paper=modern?0x386484:Cream,ink=modern?Porcelain:Walnut;
            Box(-.338f,.789f,3.254f,1.834f,.014f,.68f,paper);
            for(int s=-1;s<=1;s+=2)
            {
                Box(-.338f+s*.713f,.803f,3.254f,.047f,.005f,.552f,ink);
                Box(-.338f,.803f,3.254f+s*.252f,1.413f,.005f,.046f,ink);
                if(!modern)Box(-.338f+s*.897f,.809f,3.254f,.072f,.065f,.727f,Canvas);
            }
            Box(-.338f,.803f,3.254f,.046f,.005f,.456f,ink);
            Book(-1.561f,.791f,3.187f,Terra);
            Cup(.961f,.789f,3.339f,true);
            for(int i=-1;i<=1;i++)
                Bar(.961f,.865f,3.339f,.958f+i*.056f,1.098f+i*.036f,3.308f,.026f,i==0?Coal:Straw);
            // A shallow offcut basket and brush sit beside the clamp,
            // outside the worker's stance and the route to the doorway.
            m.Drum(-2.163f,0,1.159f,.231f,.442f,.333f,Oak,10,Pine);
            m.Rim(-2.163f,.113f,1.159f,.261f,.036f,.051f,frame,10);
            m.Rim(-2.163f,.438f,1.159f,.334f,.039f,.065f,Straw,10);
            m.Drum(-2.163f,.443f,1.159f,.308f,.007f,.308f,Walnut,10);
            Bar(-2.211f,.454f,1.111f,-2.358f,.826f,1.224f,.058f,Pine);
            Box(-2.184f,.451f,1.099f,.247f,.084f,.102f,Canvas);
            // Tag the two empty racks without faking warehouse contents.
            for(int side=-1;side<=1;side+=2)
            {
                float x=side<0?-3.608f:3.167f,z=side<0?-2.766f:-3.017f;
                int label=side<0?Terra:Teal;
                Box(x,1.271f,z,.797f,.014f,.512f,label);
                Box(x,1.286f,z,.562f,.008f,.347f,Cream);
                for(int i=0;i<3;i++)Box(x-.047f,1.294f,z+(i-1)*.082f,.342f-.053f*i,.006f,.024f,Walnut);
                Book(x+.564f,1.271f,z+.104f,label);
            }
        }

        void Workshop()
        {
            Rack(-3.608f,-2.766f,1.996f,2);
            Rack(3.167f,-3.017f,1.805f,2);
            if(modern)
            {
                for(int s=-1;s<=1;s+=2)
                for(int i=0;i<6;i++) Box(s*1.452f,.011f,-3.435f+i*.64f,.062f,.011f,.395f,0xeeb84a);
            }
            switch(use)
            {
                case CityInteriorUse.StoneYard:
                    // A low stone bed receives the impact below the worker's
                    // knuckles. The measuring square stays on the free end.
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(s*.865f,.018f,1.081f,.379f,.351f,1.042f,Walnut);
                        Box(s*.865f,.032f,1.081f,.384f,.065f,1.053f,Rail);
                        Box(s*.865f,.293f,1.081f,.384f,.057f,1.053f,Rail);
                    }
                    Box(0,.366f,1.081f,2.89f,.126f,1.046f,Oak);
                    Box(.15f,.492f,1.054f,1.176f,.026f,.781f,Walnut);
                    Box(-1.284f,.493f,1.071f,.063f,.032f,.82f,Rail);
                    Box(-.993f,.493f,.692f,.542f,.032f,.064f,Steel);
                    for(int j=0;j<6;j++)Box(-1.263f,.525f,.786f+j*.111f,.04f,.008f,.016f,Canvas);
                    // A rack of graduated points and contrasting wood grips.
                    Table(-3.109f,2.994f,2.643f,.769f);
                    Box(-3.109f,.772f,3.21f,2.444f,1.201f,.081f,Walnut);
                    for(int j=0;j<7;j++)
                    {
                        float x=-3.988f+.292f*j,h=.379f+j*.037f;
                        Box(x,.966f,3.104f,.072f,h,.087f,Steel);
                        m.Drum(x,.962f+h,3.104f,.072f,.208f,.061f,(j&1)==0?Pine:Oak,7);
                        m.Drum(x,1.167f+h,3.104f,.066f,.031f,.063f,Rail,7);
                    }
                    Box(-3.107f,1.074f,3.018f,2.333f,.089f,.081f,Pine);
                    LedgerTable(3.204f,2.809f);Stool(3.19f,2.011f,1);
                    break;

                case CityInteriorUse.Mill:
                    FurnishMill();
                    break;

                case CityInteriorUse.Forge:
                    Box(-2.261f,.02f,2.75f,2.454f,.691f,1.589f,0x86564a);
                    for(int n=-1;n<=1;n+=2)Box(-2.261f+n*1.043f,.693f,2.75f,.328f,1.112f,1.565f,0x67483f);
                    Box(-2.261f,.693f,3.318f,1.789f,1.035f,.354f,Coal);
                    ForgeCowl();
                    m.Drum(.121f,.024f,1.018f,.393f,.68f,.354f,Oak);
                    Box(.121f,.687f,1.018f,.591f,.114f,.385f,Coal);
                    Box(.121f,.792f,1.018f,.382f,.16f,.252f,Rail);
                    Box(.121f,.948f,1.018f,.783f,.121f,.374f,Steel);
                    m.Drum(2.022f,0,1.445f,.462f,.764f,.513f,Pine,12,Oak);
                    m.Rim(2.022f,.66f,1.445f,.516f,.036f,.057f,Rail);
                    m.Drum(2.022f,.752f,1.445f,.459f,.007f,.46f,Glass);
                    for(int s=-1;s<=1;s+=2)
                        Post(3.169f+s*.814f,3.295f,.907f,Oak,.116f);
                    for(int i=0;i<4;i++)Box(3.169f,.031f+i*.194f,3.29f,1.679f,.041f,.568f,Oak);
                    SmithingTools();
                    break;

                case CityInteriorUse.Weave:
                    for(int i=-1;i<=1;i+=2)
                    {
                        Post(i*1.248f,.851f,1.86f,Oak,.121f);
                        Post(i*1.248f,2.402f,2.12f,Oak,.131f);
                        Bar(i*1.248f,1.77f,.851f,i*1.248f,2.053f,2.402f,.12f,Walnut);
                        Box(i*1.248f,.158f,1.56f,.165f,.126f,2.236f,Oak);
                    }
                    Box(0,1.904f,2.394f,2.649f,.157f,.161f,Oak);
                    Box(0,.839f,.825f,2.659f,.176f,.148f,Pine);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Post(side*1.115f,1.592f,2.036f,Walnut,.093f);
                        Box(side*1.114f,1.151f,1.269f,.189f,.041f,.302f,Oak);
                        Box(side*1.115f,1.194f,1.269f,.185f,.382f,.113f,0x553b22);
                        Box(side*1.114f,1.937f,1.592f,.139f,.159f,.122f,Bronze);
                    }
                    Box(0,1.962f,1.592f,2.317f,.104f,.103f,Oak);
                    // Folded patterns and a measuring stick hang next to the
                    // loom. The cloth on the breast beam is the live batch.
                    Box(-3.12f,1.951f,3.511f,2.317f,.081f,.08f,Oak);
                    for(int i=0;i<3;i++)
                    {
                        float x=-3.81f+i*.682f;
                        Box(x,.788f,3.501f,.524f,1.213f,.047f,i==0?textile:i==1?Teal:Terra);
                        for(int j=0;j<3;j++)Box(x,.844f+.063f*j,3.468f,.522f,.028f,.024f,Canvas);
                    }
                    Table(3.257f,2.258f,1.93f,1.041f);
                    Box(4.052f,.772f,2.188f,.112f,.019f,.786f,Oak);
                    for(int n=0;n<7;n++)Box(4.036f,.792f,1.859f+n*.112f,.074f,.007f,.021f,Canvas);
                    for(int i=0;i<4;i++)m.Drum(2.666f+i*.39f,.778f,2.485f,.028f,.57f,.026f,Oak);
                    break;

                case CityInteriorUse.Factory:
                    for(int i=-2;i<=2;i++)
                        for(int s=-1;s<=1;s+=2) Post(i*1.608f,1.331f+.526f*s,.862f,Rail,.097f);
                    Box(0,.677f,1.331f,7.126f,.157f,1.237f,InkBlue);
                    for(int i=-1;i<=1;i+=2)Box(0,.814f,1.331f+.578f*i,7.282f,.169f,.09f,Steel);
                    for(int i=0;i<26;i++)Box(-3.323f+i*.266f,.832f,1.33f,.164f,.033f,1.045f,Rail);
                    m.Drum(0,.013f,2.947f,.438f,.627f,.432f,InkBlue);
                    m.Drum(0,.628f,2.947f,.411f,.259f,.314f,0xe8a441);
                    Box(-3.473f,0,3.189f,1.899f,1.331f,.653f,Steel);
                    Box(-3.656f,.738f,2.839f,.898f,.474f,.089f,InkBlue);
                    for(int i=0;i<3;i++)Box(-2.952f,.893f+i*.12f,2.813f,.217f,.061f,.073f,i==0?Terra:Leaf);
                    for(int i=0;i<5;i++)Box(3.71f,.011f,-1.996f+i*.429f,1.354f,.015f,.12f,0xd9b55b);
                    if(floor>1)
                    {
                        // Upper workshops load a goods lift at the same sill
                        // height, never a truck marooned between floors.
                        Box(-2.371f,.011f,-1.384f,3.721f,.875f,1.656f,InkBlue);
                        Box(-2.732f,.885f,-1.384f,2.755f,1.584f,1.659f,Steel);
                        Box(-1.363f,.887f,-1.384f,.031f,1.473f,1.351f,Coal);
                        Box(-1.325f,1.513f,-1.384f,.129f,.907f,1.454f,Steel);
                        for(int i=0;i<5;i++)Box(-.682f-.151f*i,.885f,-1.384f,.129f,.009f,1.348f,Rail);
                        for(int i=-1;i<=1;i+=2)Box(-2.735f,1.381f,-1.384f+i*.833f,2.776f,.211f,.052f,0xe8af46);
                    }
                    // A low roller spur feeds the forks. Its side rails leave
                    // channels for the tines at their lowered height.
                    Box(1.685f,.026f,-.667f,.829f,.118f,2.136f,Rail);
                    for(int i=-1;i<=1;i++)
                        Box(1.685f,.137f,-1.389f+i*.347f,.829f,.152f,.083f,Steel);
                    for(int i=0;i<6;i++)Box(1.685f,.144f,-.951f+i*.224f,.827f,.145f,.133f,Steel);
                    break;

                case CityInteriorUse.Pottery:
                    m.Drum(-2.981f,0,2.419f,1.108f,1.361f,1.087f,0x99654e,12,0x905e4a);
                    m.Drum(-2.981f,1.348f,2.419f,1.088f,.978f,.348f,0x99654e,12,0x905e4a);
                    m.Drum(-2.981f,2.326f,2.419f,.364f,.549f,.359f,Rail,10);
                    Box(-2.981f,.127f,1.348f,.926f,.784f,.181f,Coal);
                    m.Drum(0,.005f,1.045f,.362f,.741f,.291f,Walnut);
                    m.Drum(0,.74f,1.045f,.546f,.07f,.549f,Oak);
                    Rack(3.127f,2.869f,2.155f,3);
                    break;

                case CityInteriorUse.Construction:
                    for(int j=0;j<2;j++)
                    for(int i=-1;i<=1;i+=2)
                    {
                        float z=1.488f+j*.973f;
                        Post(i*2.924f,z,2.915f,trim,.151f);
                        Bar(i*2.91f,.128f,z,-i*2.913f,2.55f,z,.084f,Oak);
                    }
                    Box(0,2.477f,2.001f,6.047f,.134f,1.193f,Oak);
                    for(int i=-2;i<=2;i++)
                    for(int j=0;j<3;j++)Box(i*.657f+(j%2)*.302f,j*.29f,1.006f,.643f,.278f,.387f,modern?Steel:Terra);
                    break;

                case CityInteriorUse.Carpentry:
                    Table(0,1.088f,3.28f,1.1f,.822f);
                    for(int i=-1;i<=1;i+=2)Box(i*1.466f,.824f,1.274f,.211f,.188f,.494f,Walnut);
                    // Bench dogs and screw stops hold a panel, not a
                    // permanently painted stockpile behind the carpenter.
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(s*1.453f,.823f,.739f,.139f,.14f,.247f,Coal);
                        Bar(s*1.448f,.804f,.763f,s*1.448f,.804f,.381f,.058f,Steel);
                        Box(s*1.448f,.652f,.389f,.038f,.309f,.044f,Pine);
                        Post(-3.691f+s*.928f,3.405f,1.773f,Walnut,.113f);
                    }
                    Box(-3.691f,1.537f,3.405f,1.918f,.173f,.092f,Walnut);
                    Table(3.14f,2.839f,1.98f,1.049f);
                    JoineryFittings();
                    break;
            }
        }
    }
}
