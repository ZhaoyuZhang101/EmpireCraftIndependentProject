using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal enum WallPart { Curtain, Tower, Gate, Leaf, Chipped, Ruined, Rubble, Steps, Standard, GateTower, GateFrame, GatePierCourse }

    internal static class CityStreetRampartArt
    {
        internal static float Height(int tier) => tier==1 ? 2.85f : tier==2 ? 5.8f : 8.1f;
        internal static float Width(int tier) => tier==1 ? 1.58f : tier==2 ? 3.35f : 4.15f;
        internal static (int stone,int baseStone,int cap) Palette(Region style)
        {
            bool east=style is Region.East or Region.Japan;
            bool sand=style is Region.Terrace or Region.Earth;
            bool red=style is Region.Mediterranean or Region.North;
            return (Masonry | (sand ? 0xc49562 : east ? 0x86827c : red ? 0xb29d88 : 0xacaa9d),
                Masonry | (sand ? 0x976539 : east ? 0x585860 : 0x756963),
                sand ? 0xe0bb7c : east ? 0xb0a390 : 0xd0c3a9);
        }
        internal static Mesh Make(WallPart kind,int tier,Region style,bool close)
        {
            var b=new CityStreetCraft();
            bool wood=tier==1;
            bool east=style==Region.East || style==Region.Japan;
            bool sand=style==Region.Terrace || style==Region.Earth;
            bool red=style==Region.Mediterranean || style==Region.North;
            var (stone,baseStone,cap)=Palette(style);
            int roof=east ? 0x344653 : sand ? 0x197677 : red ? 0x963c28 : 0x4c4c5d;
            int timber=east ? 0x953e29 : 0x73462b, iron=0x3b332d;
            float h=Height(tier),d=Width(tier);
            float gate=wood ? 5.5f : 8.4f;
            void Brackets(float x,float y,float z,float w,float length)
            {
                if (!close) return;
                for (int i=0;i<=4;i++)
                {
                    float p=x+(i-2)*w*.21f;
                    b.Box(p,y,z,.24f,.32f,length,timber);
                    b.Box(p,y+.30f,z,.46f,.12f,length+.24f,cap);
                }
            }
            void Cover(float x,float y,float w,float depth)
            {
                if (sand)
                {
                    b.Box(x,y,0,w,.32f,depth,cap,w+.38f,depth+.38f);
                    b.Box(x,y+.32f,0,w+.38f,.16f,depth+.38f,roof);
                    for (int i=0;i<5;i++)
                    foreach(int side in new[]{1,-1}) b.Box(x+(i-2)*w*.21f,y+.48f,side*(depth*.5f-.15f),.7f,.7f,.6f,stone,.56f,.52f);
                    return;
                }
                b.Box(x,y,0,w+.65f,.16f,depth+.66f,iron);
                b.Box(x,y+.16f,0,w+.65f,east?.40f:.9f,depth+.66f,roof,w*.80f,depth*.71f);
                b.Box(x,y+(east?.56f:1.06f),0,w*.8f,east?1.72f:1.96f,depth*.71f,roof,w*(east?.73f:.47f),.18f);
                float top=y+(east?2.27f:3.02f);
                b.Box(x,top,0,w*(east?.79f:.48f),.17f,.34f,east?cap:iron);
                if (close)
                {
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        if (east) b.Beam(new Vector3(x+sign*w*.35f,top,0),new Vector3(x+sign*w*.42f,top+.44f,0),.17f,.23f,roof);
                        b.Box(x,y+.13f,sign*(depth*.5f+.33f),w+.74f,.11f,.14f,east?cap:timber);
                    }
                }
            }

            void Bastion(float x,float w,bool gatehouse)
            {
                float top=h+(gatehouse?1.55f:1);
                float depth=d+(gatehouse?3f:2.35f);
                if (wood)
                {
                    for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                        b.Box(x+i*w*.38f,0,j*depth*.38f,.34f,top,.34f,timber);
                    b.Box(x,top-1.2f,0,w,1.2f,depth,0x865938);
                    b.Box(x,top,0,w+.42f,.25f,depth+.42f,0x523626);
                    b.Box(x,top+.25f,0,w+.72f,1.55f,depth+.72f,0xae8141,.8f,.35f);
                    return;
                }
                b.Box(x,.02f,0,w+.15f,.96f,depth+.32f,baseStone);
                b.Box(x,.94f,0,w,top-.96f,depth,stone,w-.53f,depth-.65f);
                foreach (int side in new[]{-1,1})
                {
                    float face=side*(depth*.5f-.17f);
                    for (int i=-1;i<=1;i++)
                        b.Box(x+i*w*.22f,top-2.2f,face,.20f,1.1f,.24f,0x3e2e23);
                    if (sand && gatehouse)
                    {
                        b.Box(x,1,side*(depth*.5f-.07f),w*.25f,top-3.55f,.29f,roof);
                        b.Box(x,2.8f,side*(depth*.5f+.085f),w*.21f,.36f,.08f,cap);
                    }
                }
                b.Box(x,top-.1f,0,w+.28f,.47f,depth+.27f,baseStone);
                b.Box(x,top+.37f,0,w+.38f,.22f,depth+.46f,cap);
                if (east || (!sand && gatehouse))
                {
                    b.Box(x,top+.59f,0,w-.14f,1.65f,depth-.25f,timber);
                    for(int i=0;i<4;i++)
                        for(int s=-1;s<=1;s+=2)
                            b.Box(x+(i-1.5f)*w*.205f,top+.88f,s*(depth*.5f-.08f),w*.135f,.77f,.10f,iron);
                    Brackets(x,top+1.84f,0,w,depth+.36f);
                    Cover(x,top+2.23f,w+.6f,depth+.97f);
                }
                else if(sand) Cover(x,top+.57f,w,depth);
                else
                    for (int i=-1;i<=1;i++)
                        for (int s=-1;s<=1;s+=2)
                        {
                            b.Box(x+i*w*.39f,top+.58f,s*depth*.425f,.95f,1.1f,.62f,stone);
                            if(i==0)b.Box(x+s*w*.42f,top+.58f,0,.63f,1.1f,1.04f,stone);
                        }
            }

            switch(kind)
            {
                case WallPart.Curtain:
                case WallPart.Chipped:
                    // One module is ten metres long. The renderer fits its exact chord.
                    bool scar=kind!=WallPart.Curtain;
                    if (wood)
                    {
                        b.Box(0,.03f,0,10.1f,h-.26f,.48f,0x795236);
                        if (close)
                        {
                            for (int i=0;i<20;i++)
                            {
                                float postX=(i-9.5f)*.5f;
                                float postH=h+.61f+(i*7%5)*.095f - (scar && i%3==1 ? 1.07f : 0);
                                b.Box(postX,.04f,0,.43f,postH,.62f,i%3==0?0x795033:0x976744);
                                b.Box(postX,postH,0,.43f,.48f,.62f,0xc49255,.10f,.12f);
                            }
                        }
                        else b.Box(0,h-.29f,0,10.06f,1.34f,.52f,0x986238);
                        b.Box(0,h-.18f,.54f,10.1f,.18f,1.52f,0xb88853);
                        b.Box(0,.6f,0,10.1f,.17f,.78f,0x4d3022);
                        b.Box(0,h-.4f,0,10.1f,.17f,.78f,0x57351f);
                        break;
                    }
                    b.Box(0,.025f,0,10.16f,1.05f,d+.41f,baseStone,10.16f,d+.12f);
                    b.Box(0,1,0,10.14f,h-1.11f,d+.1f,stone,10.14f,d-.40f);
                    b.Box(0,h-.17f,0,10.16f,.17f,d,cap);
                    foreach (int side in new[]{-1,1})
                    {
                        var face=side*(d*.5f-.25f);
                        b.Box(0,h-.84f,face,10.14f,.20f,.55f,baseStone);
                        b.Box(0,h,face,10.09f,.63f,.48f,stone);
                        for (int i=0;i<5;i++)
                        {
                            if (scar && i==2) continue;
                            b.Box((i-2)*2,h+.58f,face,1.12f,.79f,.52f,stone);
                            if(close)b.Box((i-2)*2,h+1.36f,face,1.25f,.11f,.6f,cap);
                        }
                        if (close)
                        {
                            b.Box(-4.71f,.4f,side*(d*.5f),.72f,h-1.13f,.41f,baseStone,.46f,.19f);
                            if (scar)
                            {
                                var crack=new Vector3(.52f,h+.14f,side*(d*.5f+.004f));
                                for (int j=0;j<7;j++)
                                {
                                    float level=h+.14f-(j+1)*.465f;
                                    var next=new Vector3((j%2)*.51f+.18f-j*.17f,level,
                                        side*(d*.5f-.146f+.25f*(1-level/h)));
                                    b.Beam(crack,next,.093f,.134f,0x463929);
                                    if(j==2 || j==5) b.Beam(next,next+new Vector3(-.46f,-.25f,0),.071f,.121f,0x564838);
                                    crack=next;
                                }
                            }
                        }
                    }
                    break;
                case WallPart.GateFrame:
                {
                    // A temporary outer frame carries the working doors,
                    // grille and winch at full clearance throughout the job.
                    float lintel=wood?4.42f:h+1.14f;
                    float z=d*.5f+.195f;
                    for(int face=-1;face<=1;face+=2)
                    {
                        b.Box(0,lintel,face*z,gate+1.88f,.32f,.37f,0x674126);
                        b.Box(0,lintel+.36f,face*z,gate+1.27f,.17f,.24f,0xa3794f);
                        for(int s=-1;s<=1;s+=2)
                        {
                            float x=s*(gate*.5f+.31f);
                            b.Box(x,0,face*z,.37f,lintel+.57f,.32f,timber);
                            if(close)
                            {
                                b.Beam(new Vector3(x,lintel-.13f,face*z),new Vector3(x-s*1.76f,lintel+.31f,face*z),
                                    .15f,.18f,0x8d5d3a);
                                for(int j=0;j<4;j++)
                                    b.Box(x,.42f+j*lintel*.277f,face*z,.4f,.115f,.36f,iron);
                            }
                        }
                    }
                    for(int s=-2;s<=2;s++)
                        b.Box(gate*.24f*s,lintel+.33f,0,.17f,.16f,d+1.01f,0x9c734c);
                    b.Box(0,lintel+.51f,0,gate+1.01f,.11f,d+.88f,0xb18655);
                    break;
                }
                case WallPart.GatePierCourse:
                    b.Box(0,0,0,1,.89f,1,baseStone,.98f,.98f);
                    b.Box(0,.88f,0,1,.12f,1,stone);
                    break;
                case WallPart.Gate:
                    if (wood)
                    {
                        for(int s=-1;s<=1;s+=2)
                            b.Box(s*(gate*.5f+.49f),0,0,.9f,4.9f,1.86f,timber);
                        b.Box(0,4.33f,0,gate+2.1f,.44f,2.4f,0x593724);
                        b.Box(0,4.77f,0,gate+2.2f,1.25f,3.1f,0xad793e,gate+1.2f,.16f);
                        break;
                    }
                    float top=h+1.1f;
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        // Corbelled arch shoulders leave their actual clear space below.
                        for (int j=0;j<4;j++)
                            b.Box(sign*(gate*.5f-.2f*j),top-1.65f+j*.42f,0,.48f+j*.43f,.44f,d+.30f,j%2==0?cap:stone);
                    }
                    b.Box(0,top,0,gate+.3f,1.55f,d+.36f,stone);
                    b.Box(0,top+1.55f,0,gate+.35f,.24f,d+.78f,cap);
                    for (int s=-1;s<=1;s+=2)
                    {
                        b.Box(0,top+.24f,s*(d*.5f+.21f),3.2f,.93f,.14f,iron);
                        for (int i=-2;i<=2;i++) b.Box(i*.54f,top+.4f,s*(d*.5f+.30f),.26f,.57f,.05f,0xe9b65a);
                    }
                    if(east)
                    {
                        b.Box(0,top+1.79f,0,gate,1.56f,d+.24f,timber);
                        Brackets(0,top+2.96f,0,gate,d+1.4f);
                        Cover(0,top+3.36f,gate+1.2f,d+2.2f);
                    }
                    else Cover(0,top+1.77f,gate,d+.64f);
                    break;
                case WallPart.Leaf:
                    float w=gate*.49f, leaf=wood ? 4.26f : h+1;
                    b.Box(0,.09f,0,w,leaf,.27f,timber);
                    for (int j=0;j<3;j++) b.Box(0,.5f+(leaf-.8f)*j*.5f,0,w+.05f,.18f,.34f,iron);
                    if(close)
                    {
                        for(int i=0;i<6;i++)
                            b.Box(w*(i-2.5f)/6,.35f,0,.047f,leaf-.41f,.30f,0x4c281d);
                        for(int i=-2;i<=2;i++)for(int j=0;j<4;j++)
                            b.Box(i*w*.17f,1+(leaf-1.7f)*j/4,0,.11f,.11f,.35f,0xd4994a);
                    }
                    break;
                case WallPart.Tower:
                    Bastion(0,wood?3.05f:5.05f,false);
                    break;
                case WallPart.GateTower:
                    Bastion(0,4.65f,true);
                    break;
                case WallPart.Steps:
                    for(int i=0;i<14;i++)
                        b.Box(0,.01f,3.51f-i*.49f,1.84f,(i+1)*h/14,.505f,wood?timber:stone);
                    break;
                case WallPart.Ruined:
                    // An exposed inner walk still carries the actors until
                    // the final collapse. The broken outer face recedes below it.
                    if (wood)
                    {
                        int count=close?20:10;
                        float pitch=10f/count;
                        for(int i=0;i<count;++i)
                        {
                            float x=(i+.5f)*pitch-5;
                            float t=Mathf.Abs(x)*.2f;
                            float value=h*(.26f+t*.66f)+(i*13%7)*.13f;
                            if (t>.82f)value=h+.58f+(i%2)*.22f;
                            int tint=t>.73f?0x845735:t>.39f?0x5d402b:0x3b2b24;
                            b.Box(x,.015f,0,pitch*.94f,value,.61f,tint);
                            b.Box(x,value,0,pitch*.94f,.16f+.085f*(i%3),.58f,
                                t>.64f?0xac784a:0x705039,.07f,.09f);
                            if(close && i%3!=0)b.Box(x-.08f,value-.034f,.18f,.08f,.24f,.15f,0x4c3124);
                        }
                        b.Box(0,.61f,0,10.04f,.17f,.81f,0x57371f);
                    }
                    else
                    {
                        b.Box(0,.024f,0,10.13f,.76f,d+.32f,baseStone,10.06f,d+.14f);
                        for(int i=0;i<9;i++)
                        {
                            float x=(i-4)*1.115f;
                            float t=Mathf.Abs(x)*.224f;
                            float ridge=t>.95f?h-.04f:h*(.33f+t*.56f)+(i*7%5)*.113f;
                            b.Box(x,.75f,0,1.123f,ridge-.75f,d+.15f,t>.4f?stone:baseStone,1.114f,d-.25f);
                            b.Box(x,ridge-.03f,0,1.12f,.24f,d-.17f,baseStone,1,d-.34f);
                            if(t>.9f)b.Box(x,ridge+.18f,-d*.33f,.95f,i==0?.92f:.53f,.56f,stone,.66f,.42f);
                            if (!close)continue;
                            for(int k=0;k<3;++k)
                            {
                                float depth=(k-1)*d*.255f;
                                b.Box(x+(k%2)*.18f-.09f,ridge+.16f,depth,
                                    .59f,.15f+((i*11+k)%5)*.083f,.62f,(k+i)%2==0?stone:baseStone,.36f,.49f);
                            }
                        }
                    }
                    b.Box(0,h-.22f,.37f,10.09f,.22f,1.58f,0x71533e);
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        b.Beam(new Vector3(sign*3.67f,h*.44f,.81f),new Vector3(sign*.95f,h-.23f,.81f),.21f,.24f,0x50392a);
                        b.Box(sign*2.27f,.06f,.85f,.26f,h-.3f,.26f,timber);
                        b.Box(sign*2.27f,h-.28f,.85f,.66f,.28f,.39f,0x795236);
                        if (close)for(int j=0;j<8;j++)
                        {
                            float x=sign*(.31f+j*.58f);
                            b.Box(x,h-.028f,.37f,.56f,.066f,1.52f,(j%3==0)?0x926e47:0x846242);
                            b.Box(x,.03f,-d*.53f-.28f-(j%2)*.29f,.47f,.09f+(j*5%7)*.066f,.42f,
                                wood?timber:j%3==0?cap:baseStone,.29f,.33f);
                        }
                    }
                    break;
                case WallPart.Rubble:
                    // Leave low chips across the old footprint. Bake their
                    // scatter once in the shared mesh.
                    // Tall debris must stay clear of the central walking route.
                    uint seed=unchecked(0x9e3779b9u*(uint)(11*tier+(int)style+1));
                    float Fragment()
                    {
                        seed^=seed<<13; seed^=seed>>17; seed^=seed<<5;
                        return (seed&65535u)/65535f;
                    }
                    int dust=wood?0x5f4935:sand?0x947453:0x72655b;
                    int ash=wood?0x362a23:sand?0x6f563e:0x51483e;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        float stump=h*(sign<0?.51f:.37f);
                        if(wood)
                        {
                            for(int j=0;j<3;++j)
                            {
                                float x=sign*(4.77f-j*.44f);
                                float y=stump*(1-j*.28f);
                                b.Box(x,.02f,0,.417f,y,.55f,j==0?0x75492f:0x3e2b23);
                                b.Box(x,y,0,.42f,.23f,.53f,0x9d7042,.07f,.11f);
                            }
                        }
                        else
                        {
                            b.Box(sign*4.30f,.017f,0,1.45f,stump*.57f,d+.24f,baseStone,1.28f,d-.12f);
                            b.Box(sign*4.55f,stump*.54f,0,.91f,stump*.46f,d-.19f,stone,.74f,d-.51f);
                            b.Box(sign*4.69f,stump-.047f,-d*.20f,.65f,.42f,d*.37f,baseStone,.44f,d*.29f);
                        }
                        b.Beam(new Vector3(sign*4.64f,stump*.76f,-.24f),
                            new Vector3(sign*3.74f,.17f,-d*.5f-.82f),.18f,.21f,0x503626);
                        for(int j=0;j<(close?12:5);j++)
                        {
                            float x=sign*(3.76f+1.05f*Fragment());
                            float z=(j%2==0?1:-1)*(d*.41f+.12f+1.05f*Fragment());
                            float r=.19f+.17f*Fragment();
                            b.Drum(x,.018f,z,r,.12f+.43f*Fragment(),r*.68f,
                                wood?j%2==0?0x432e22:timber:j%3==0?cap:baseStone,4,ash);
                        }
                        if (!close)continue;
                        for(int j=0;j<19;++j)
                        {
                            float q=Fragment();
                            float x=sign*(3.61f-3.55f*q*q);
                            float z=(Fragment()-.52f)*(d+.38f+Fragment());
                            float r=.053f+.173f*Fragment();
                            b.Drum(x,.031f,z,r,.012f+.048f*Fragment(),r*.49f,
                                j%3==0?(wood?timber:cap):ash,4,dust);
                        }
                    }
                    break;
                case WallPart.Standard:
                    b.Box(0,0,0,.12f,3.32f,.12f,timber);
                    b.Box(.83f,2,0,1.68f,1.14f,.055f,east?0xa1261e:sand?0x196571:0x273c62);
                    b.Box(.51f,2,0,.14f,1.14f,.067f,0xe6ac47);
                    b.Box(.83f,2.5f,0,1.68f,.14f,.069f,0xe6ac47);
                    b.Drum(0,3.31f,0,.18f,.3f,0,0xdcb76a);
                    break;
            }
            return b.Finish("City · "+kind+" · "+tier);
        }
    }
}
