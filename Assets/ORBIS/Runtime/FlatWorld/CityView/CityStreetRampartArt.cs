using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal enum WallPart { Curtain, Tower, Gate, Leaf, Chipped, Ruined, Rubble, Steps, Standard }

    internal static class CityStreetRampartArt
    {
        internal static float Height(int tier) => tier==1 ? 2.85f : tier==2 ? 5.8f : 8.1f;
        internal static float Width(int tier) => tier==1 ? 1.58f : tier==2 ? 3.35f : 4.15f;
        internal static Mesh Make(WallPart kind,int tier,Region style,bool close)
        {
            var b=new CityStreetCraft();
            bool wood=tier==1;
            bool east=style==Region.East || style==Region.Japan;
            bool sand=style==Region.Terrace || style==Region.Earth;
            bool red=style==Region.Mediterranean || style==Region.North;
            int stone=Masonry | (sand ? 0xc49562 : east ? 0x86827c : red ? 0xb29d88 : 0xacaa9d);
            int baseStone=Masonry | (sand ? 0x976539 : east ? 0x585860 : 0x756963);
            int cap=sand ? 0xe0bb7c : east ? 0xb0a390 : 0xd0c3a9;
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
                case WallPart.Ruined:
                    // One module is ten metres long. The renderer fits its exact chord.
                    bool scar=kind!=WallPart.Curtain;
                    bool heavy=kind==WallPart.Ruined;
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
                        b.Box(0,h,face,10.09f,heavy?.26f:.63f,.48f,stone);
                        for (int i=0;i<5;i++)
                        {
                            if (scar && (i==2 || heavy && i!=0)) continue;
                            b.Box((i-2)*2,h+.58f,face,1.12f,.79f,.52f,stone);
                            if(close)b.Box((i-2)*2,h+1.36f,face,1.25f,.11f,.6f,cap);
                        }
                        if (close)
                        {
                            b.Box(-4.71f,.4f,side*(d*.5f),.72f,h-1.13f,.41f,baseStone,.46f,.19f);
                            if (scar) for (int j=0;j<5;j++)
                                b.Box((j%2)*.4f-.3f,1.2f+j*.86f,side*(d*.5f-.03f),heavy?2.4f:.51f,.87f,.32f,0x63483b);
                        }
                    }
                    break;
                case WallPart.Gate:
                    if (wood)
                    {
                        for(int s=-1;s<=1;s+=2)
                            b.Box(s*(gate*.5f+.31f),0,0,.9f,4.9f,1.86f,timber);
                        b.Box(0,4.33f,0,gate+2.1f,.44f,2.4f,0x593724);
                        b.Box(0,4.77f,0,gate+2.2f,1.25f,3.1f,0xad793e,gate+1.2f,.16f);
                        break;
                    }
                    float top=h+1.1f;
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        Bastion(sign*(gate*.5f+2.1f),4.65f,true);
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
                case WallPart.Steps:
                    for(int i=0;i<14;i++)
                        b.Box(0,.01f,3.51f-i*.49f,1.84f,(i+1)*h/14,.505f,wood?timber:stone);
                    break;
                case WallPart.Rubble:
                    for(int i=0;i<30;i++)
                    {
                        int a=(i*17+3)%31;
                        b.Box((i%10-4.5f)*.95f,0,(a%2==0?1:-1)*(.92f+(a%8)*.28f),.48f+.1f*(a%6),
                            .17f+.17f*(a%7),.75f,a%3==0?cap:wood?timber:baseStone,.37f,.45f);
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
