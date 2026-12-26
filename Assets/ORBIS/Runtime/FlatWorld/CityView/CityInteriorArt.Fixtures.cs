using UnityEngine;

namespace Orbis.Flat
{
    // Fittings shared by shops and institutions. Small differences in the
    // envelope must not move the work surface, change a chair's seat height
    // or enlarge the obstruction used for indoor navigation.
    internal sealed partial class CityInteriorArt
    {
        void WorkSurface(float x,float z,float w,float d,float h,int col)
        {
            bool sterile=use==CityInteriorUse.Hospital;
            int field=sterile?Porcelain:Dye(col,region.Paint.wall,Suite*.070f);
            int lip=sterile?Steel:modern?InkBlue:trim;
            int inlay=sterile?Glass:modern?accent:Straw;
            switch(Partition)
            {
                case 0:
                    // An eased lip under a flush worktop.
                    m.Box(x,h-.082f,z,w-.08f,.055f,d-.08f,lip,w,d);
                    Box(x,h-.027f,z,w,.027f,d,field);
                    break;
                case 1:
                    // Edge-to-edge breadboard ends. Nothing sits proud of
                    // the surface where a book or bowl can be placed.
                    float cap=Mathf.Min(.134f,.139f*w);
                    Box(x,h-.082f,z,w-2*cap,.082f,d,field);
                    for(int s=-1;s<=1;s+=2)
                        Box(x+s*(w-cap)*.5f,h-.082f,z,cap,.082f,d,lip);
                    break;
                case 2:
                    // Raised centre with a chamfer and an inset apron.
                    Box(x,h-.082f,z,w,.044f,d,lip);
                    m.Box(x,h-.038f,z,w,.038f,d,field,w-.069f,d-.069f);
                    for(int s=-1;s<=1;s+=2)
                        Box(x,h-.15f,z+s*(d*.5f-.049f),w-.194f,.068f,.058f,inlay);
                    break;
                default:
                    // Framed counter with a central writing panel.
                    float rim=Mathf.Min(.107f,.14f*d);
                    Box(x,h-.082f,z,w,.057f,d,lip);
                    Box(x,h-.025f,z,w-2*rim,.025f,d-2*rim,field);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(x,h-.025f,z+s*(d-rim)*.5f,w,.025f,rim,lip);
                        Box(x+s*(w-rim)*.5f,h-.025f,z,rim,.025f,d-2*rim,inlay);
                    }
                    break;
            }
        }

        void ChairBack(float x,float z,bool side)
        {
            void RailAt(float u,float y,float w,float h,int color)
            {
                if(side)Box(x,y,z+u,.074f,h,w,color);
                else Box(x+u,y,z,w,h,.066f,color);
            }
            int frame=modern?InkBlue:trim;
            float top=.885f+Suite*.052f;
            if(side)
                for(int s=-1;s<=1;s+=2)RailAt(s*.215f,.412f,.066f,top-.389f,frame);
            RailAt(0,top-.048f,side?.503f:.461f,.079f,frame);
            if(Partition==0 || Partition==3)
                RailAt(0,.511f,.354f,top-.557f,Suite==1 || Suite==4?textile:accent);
            else if(Partition==1)
                for(int j=-1;j<=1;j++)RailAt(j*.108f,.426f,.052f,top-.466f,frame);
            else
                for(int i=0;i<3;i++)RailAt(0,.557f+i*(top-.657f)*.5f,.401f,.067f,i==1?accent:frame);
            if(Partition==3)RailAt(0,top+.031f,.269f,.053f,modern?Steel:Bronze);
        }

        // All rack signs stay at the rear of the top shelf. Shipments are
        // rendered separately from live inventories, right up to the top row.
        void CaseHead(float x,float y,float z,float w,float depth)
        {
            int frame=modern?InkBlue:trim;
            int edge=modern?Steel:Bronze;
            float rise=.096f+.041f*Partition;
            float span=w-.14f;
            Box(x,y,z,w,.058f,depth,frame);
            switch(Suite)
            {
                case 0:
                    for(int s=-1;s<=1;s+=2)
                        Bar(x+s*span*.5f,y+.067f,z,x,y+.095f+rise,z,.073f,accent);
                    break;
                case 1:
                    m.Box(x,y+.058f,z,span,rise,depth*.78f,accent,span*.716f,depth*.85f);
                    Box(x,y+.058f+rise,z,span*.767f,.048f,depth,frame);
                    break;
                case 2:
                    for(int j=-1;j<=1;j++)
                        Box(x+j*w*.292f,y+.058f,z,w*.246f,rise+(j==0?.064f:0),depth*.78f,j==0?accent:edge);
                    break;
                case 3:
                    int n=region.Divisions;
                    for(int i=0;i<=n;i++)
                        Box(x+span*((float)i/n-.5f),y+.058f,z,.049f,rise,depth*.81f,frame);
                    Box(x,y+.058f+rise,z,span+.061f,.055f,depth,accent);
                    break;
                default:
                    Box(x,y+.058f,z,span,rise,depth*.66f,frame);
                    for(int s=-1;s<=1;s+=2)
                        Box(x+s*span*.414f,y+.057f,z,span*.105f,rise+.03f,depth*.89f,edge);
                    Box(x,y+.058f+rise,z,span+.093f,.044f,depth,accent);
                    break;
            }
        }

        void ForgeCowl()
        {
            const float x=-2.261f, z=2.745f, baseY=1.72f;
            int clay=Dye(0x795446,region.Paint.roof,.29f);
            int stone=Dye(0x735343,region.Paint.baseStone,.38f);
            int band=modern?Steel:Suite==3?Bronze:Coal;
            float lip=baseY+.081f+.038f*Partition;
            Box(x,baseY,z,2.437f,lip-baseY,1.589f,band);
            float throat=2.583f;
            switch(Suite)
            {
                case 0:
                    m.Box(x,lip,z,2.426f,throat-lip,1.583f,clay,.836f,.668f);
                    break;
                case 1:
                case 4:
                    int n=Suite==1?3:5;
                    for(int i=0;i<n;i++)
                    {
                        float y=lip+i*(throat-lip)/n;
                        Box(x,y,z,2.411f-1.56f*i/n,(throat-lip)/n,1.582f-.886f*i/n,
                            i%2==0?stone:Suite==4?band:clay);
                    }
                    break;
                case 2:
                    Box(x,lip,z,2.331f,.214f,1.514f,stone);
                    m.Box(x,lip+.214f,z,2.268f,throat-lip-.214f,1.478f,clay,1.187f,.826f);
                    for(int i=-3;i<=3;i++)
                        Box(x+i*.291f,lip+.033f,1.983f,.161f,.108f,.055f,Coal);
                    break;
                default:
                    m.Box(x,lip,z,2.328f,throat-lip,1.476f,stone,.874f,.694f);
                    for(int i=-1;i<=1;i++)
                        Bar(x+i*.852f,lip,1.993f,x+i*.332f,throat,2.388f,.081f,band);
                    break;
            }
            Box(x,throat,z,.837f,.528f,.672f,clay);
            Box(x,throat+.037f,z,.953f,.094f,.756f,band);
        }

        void SmithingTools()
        {
            const float x=3.169f;
            for(int s=-1;s<=1;s+=2)Box(x+s*.814f,.869f,3.321f,.092f,1.025f,.103f,trim);
            Box(x,1.697f,3.312f,1.697f,.169f,.127f,trim);
            int n=3+Partition;
            for(int i=0;i<n;i++)
            {
                float u=x+1.438f*((i+.5f)/n-.5f);
                Box(u,1.733f,3.203f,.042f,.041f,.157f,Rail);
                if((i+Suite)%2==0)
                {
                    float length=.472f+.058f*(i%3);
                    Box(u,1.764f-length,3.175f,.052f,length,.056f,Pine);
                    Box(u,1.752f,3.171f,.197f,.089f,.103f,Steel);
                }
                else
                {
                    for(int s=-1;s<=1;s+=2)
                        Bar(u+s*.083f,1.762f,3.156f,u-s*.055f,1.168f,3.155f,.037f,Rail);
                    Box(u,1.347f,3.139f,.069f,.064f,.062f,Bronze);
                }
            }
        }

        // Woven motifs are coplanar within each band, just above the rug.
        // No additional collider or obstruction across the central aisle.
        void CouncilWeave()
        {
            int n=3+Partition;
            float pitch=4.018f/n;
            const float y=.032f;
            for(int j=0;j<n;j++)
            {
                float z=-3.176f+pitch*(j+.5f);
                int c=(j&1)==0?Canvas:Straw;
                void Diamond(float x,float w,float d,int color,float h=y)
                {
                    m.Face(new Vector3(x-w,h,z),new Vector3(x,h,z+d),
                        new Vector3(x+w,h,z),new Vector3(x,h,z-d),color);
                }
                switch(Suite)
                {
                    case 0:
                        Diamond(0,.588f,pitch*.397f,c);
                        Diamond(0,.322f,pitch*.207f,textile,y+.002f);
                        break;
                    case 1:
                        for(int i=-1;i<=1;i++)Diamond(i*.487f,.197f,pitch*(i==0?.421f:.263f),c);
                        break;
                    case 2:
                        for(int s=-1;s<=1;s+=2)Box(0,y,z+s*.18f*pitch,1.498f,.004f,.068f,c);
                        break;
                    case 3:
                        Diamond(0,.425f,pitch*.375f,c);
                        for(int s=-1;s<=1;s+=2)Box(s*.626f,y,z,.118f,.004f,pitch*.757f,c);
                        break;
                    default:
                        for(int s=-1;s<=1;s+=2)Diamond(s*.36f,.317f,pitch*.268f,c);
                        Box(0,y,z,.045f,.005f,pitch*.986f,c);
                        break;
                }
            }
        }

        // Above the pillow and behind the foot-to-head transfer. The ECG
        // trace itself is live and uses fixed coordinates at the back wall.
        void WardHeadwall(float x)
        {
            int enamel=Dye(washed[Suite],region.Paint.wall,.196f);
            float width=1.384f+.116f*Partition;
            Box(x,1.029f,3.575f,width,.199f,.188f,enamel);
            Box(x,1.067f,3.465f,width-.068f,.107f,.044f,Porcelain);
            int outlets=3+Suite;
            for(int i=0;i<outlets;i++)
            {
                float port=x-.358f+(width-.683f)*((float)i/(outlets-1)-.5f);
                Box(port,1.085f,3.424f,.068f,.074f,.045f,i==0?Teal:Steel);
            }
            Box(x+width*.374f,1.064f,3.416f,.117f,.109f,.068f,0xd38762);
            float y=2.121f+.074f*Partition;
            for(int side=-1;side<=1;side+=2)
                Box(x+side*.451f,1.909f,3.662f,.065f,y-1.908f,.092f,Steel);
            Box(x,y,3.545f,width,.087f,.355f,Steel);
            Box(x,y-.042f,3.476f,width-.061f,.042f,.195f,Porcelain);
            // Curtains are gathered at the head, clear of the IV stand
            // and ambulance bay. Leave the entire bedside approach open.
            if(Suite==0)return;
            for(int side=-1;side<=1;side+=2)
            {
                if(Suite==1 && side==1 || Suite==3 && side==-1)continue;
                float dx=side*width*.5f;
                Box(x+dx,y,3.168f,.066f,.081f,.75f,Rail);
                int folds=Suite==4?6:4;
                for(int j=0;j<folds;j++)
                {
                    float z=3.427f-j*.084f;
                    Box(x+dx+(j%2)*.048f,.481f,z,.081f,y-.481f,.098f,j%2==0?enamel:0xb0cecd);
                    Box(x+dx+(j%2)*.048f,.421f,z,.081f,.06f,.098f,Porcelain);
                }
            }
        }

        void TicketWindow()
        {
            const float x=-3.668f,z=-1.105f;
            float y=1.994f+.063f*Partition;
            int enamel=use==CityInteriorUse.Metro?Teal:accent;
            for(int s=-1;s<=1;s+=2)
            {
                Box(x+s*.568f,1.173f,z,.079f,y-1.173f,.084f,InkBlue);
                Box(x+s*.568f,1.173f,-1.871f,.079f,y-1.173f,.084f,InkBlue);
                Box(x+s*.568f,y,-1.488f,.081f,.087f,.849f,Steel);
            }
            Box(x,y,z,1.314f,.087f,.172f,Steel);
            Box(x,1.598f,z,1.078f,y-1.602f,.049f,InkBlue);
            // Interchange diagram with clear stops and a coloured branch.
            float branch=x+(Suite-2)*.145f;
            Box(x,1.731f,z-.032f,.907f,.033f,.022f,enamel);
            Bar(branch,1.749f,z-.034f,branch+.133f,1.892f,z-.034f,.027f,Straw);
            for(int i=-3;i<=3;i++)
                Box(x+i*.145f,1.713f,z-.053f,.052f,.066f,.018f,Cream);
            Box(branch+.132f,1.865f,z-.058f,.061f,.061f,.018f,Straw);
            if(Suite==0 || Suite==2)
                m.Box(x,y+.087f,-1.452f,1.309f,.138f,1.004f,enamel,Suite==0?.943f:1.228f,.649f);
            else if(Suite==1 || Suite==3)
            {
                for(int i=0;i<2+Suite;i++)
                    Box(x,y+.086f,-1.208f-i*.149f,1.311f,.078f,.108f,i%2==0?InkBlue:enamel);
            }
            else Box(x,y+.087f,-1.447f,1.285f,.081f,.966f,InkBlue);
        }
    }
}
