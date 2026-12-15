using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // Input and dispatch racks leave the middle lane open all the way to
        // the street. Bags, workpieces and shipments are populated by the ledger.
        void Rack(float x,float z,float width,int levels)
        {
            int frame=modern?InkBlue:Walnut;
            for (int s=-1;s<=1;s+=2)for(int j=-1;j<=1;j+=2)
                Post(x+s*(width*.5f-.052f),z+j*.388f,.16f+levels*.553f,frame,.09f);
            for(int i=0;i<=levels;i++)
                Box(x,.102f+i*.553f,z,width,.062f,.844f,modern?Steel:Pine);
            for(int s=-1;s<=1;s+=2)
                Bar(x+s*(width*.5f-.065f),.163f,z+.421f,x,.092f+levels*.546f,z+.421f,.063f,frame);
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
                    // Overshot water wheel or a timber windmill transmission.
                    for(int i=-1;i<=1;i+=2)
                    {
                        Post(-2.764f+1.241f*i,3.179f,1.545f,Oak,.202f);
                        Bar(-2.764f+i*1.19f,1.485f,3.179f,-2.761f,1.489f,3.178f,.137f,Walnut);
                    }
                    Box(-2.769f,.01f,2.845f,3.265f,.183f,1.204f,0x5c8490);
                    m.Drum(.015f,.01f,1.431f,.871f,.653f,.808f,0x8c7054,12,0x907858);
                    m.Drum(.015f,.661f,1.431f,.885f,.173f,.884f,0x878984,16);
                    for(int i=-1;i<=1;i+=2)Post(.015f+.877f*i,1.421f,1.871f,Oak,.118f);
                    Box(.015f,1.777f,1.421f,1.901f,.121f,.131f,Walnut);
                    m.Box(.015f,1.181f,1.616f,.19f,.613f,.173f,Pine,.981f,.73f);
                    Box(.015f,1.796f,1.616f,.82f,.017f,.565f,Straw);
                    Box(.027f,.292f,.542f,.452f,.174f,.538f,Oak);
                    LedgerTable(3.204f,2.809f);Stool(3.19f,2.011f,1);
                    break;

                case CityInteriorUse.Forge:
                    Box(-2.261f,.02f,2.75f,2.454f,.691f,1.589f,0x86564a);
                    for(int n=-1;n<=1;n+=2)Box(-2.261f+n*1.043f,.693f,2.75f,.328f,1.112f,1.565f,0x67483f);
                    Box(-2.261f,.693f,3.318f,1.789f,1.035f,.354f,Coal);
                    m.Box(-2.261f,1.72f,2.745f,2.425f,.857f,1.586f,0x6f4d43,.836f,.668f);
                    Box(-2.261f,2.566f,2.745f,.837f,.545f,.672f,0x795446);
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
                    for(int i=0;i<26;i++)
                    {
                        float x=(i-12.5f)*.084f;
                        Bar(x,.947f,.838f,x,1.857f,2.325f,.027f,(i%6)<2?textile:Canvas);
                    }
                    for(int i=0;i<7;i++)Box((i-3)*.287f,.202f,.742f,.291f,.667f,.057f,(i&1)==0?textile:Canvas);
                    Table(3.257f,2.258f,1.93f,1.041f);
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

                default:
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
                    break;
            }
        }
    }
}
