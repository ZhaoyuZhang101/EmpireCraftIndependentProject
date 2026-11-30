using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Both LODs cut the same silhouette. Detail affects the number of logs, stones and chips.
        static readonly float[] fractureX = { -1, -.78f, -.48f, -.26f, -.09f, .13f, .35f, .61f, .85f, 1 };
        static readonly float[] crackedY = { 1, .97f, .87f, .89f, .73f, .76f, .89f, .86f, .96f, 1 };
        static readonly float[] brokenY = { 1, .81f, .64f, .67f, .40f, .43f, .62f, .58f, .84f, 1 };

        static void ShoulderCourse(Form a, float length, float gap, float y, float z, float height, float depth, uint color)
        {
            float span = length*.5f-gap, centre = gap+span*.5f;
            a.Box(-centre,y,z,span,height,depth,color);
            a.Box(centre,y,z,span,height,depth,color);
        }

        // Closed masonry block with a sloping fracture face and a lighter exposed core.
        static void BrokenBlock(Form a, float x0, float x1, float bottom, float top0, float top1,
            float z, float depth, uint face, uint core)
        {
            float front = z-depth*.5f;
            var f0 = P(x0,bottom,front); var f1 = P(x1,bottom,front);
            var f2 = P(x1,top1,front); var f3 = P(x0,top0,front);
            var dz = Vector3.forward*depth;
            a.Quad(f0,f1,f2,f3,Vector3.back,face);
            a.Quad(f0+dz,f1+dz,f2+dz,f3+dz,Vector3.forward,face);
            a.Quad(f0,f3,f3+dz,f0+dz,Vector3.left,face);
            a.Quad(f1,f2,f2+dz,f1+dz,Vector3.right,face);
            a.Quad(f3,f2,f2+dz,f3+dz,Vector3.up,core);
            a.Quad(f0,f1,f1+dz,f0+dz,Vector3.down,face);
        }

        static void FracturedCurtain(Form a, Pigments p, float length, float height, float depth, float skin,
            float wound, float entry, bool timber, int tier, int damage)
        {
            var profile = damage == 1 ? crackedY : brokenY;
            float half = length*.5f;
            if (timber)
            {
                int count = Mathf.CeilToInt(length/(a.simple ? .55f : .35f));
                float step = length/count;
                for (int i=0;i<count;i++)
                {
                    float x = -half+(i+.5f)*step;
                    uint wood = Shade(p.beam,i%4*6-5);
                    float intact = Mathf.Abs(x-entry) < step*.51f+.26f ? height-.27f : height+(i%3)*.055f;
                    if (Mathf.Abs(x) >= wound)
                    {
                        a.Round(x,-.12f,skin,step*.57f,depth*.42f,intact+.12f,1,wood,a.simple?4:7);
                        a.Round(x,intact,skin,step*.57f,depth*.42f,.24f,.04f,Shade(wood,17),a.simple?4:7);
                        continue;
                    }
                    float u = x/wound;
                    int k = 1;
                    while (fractureX[k] < u) k++;
                    float f = Mathf.InverseLerp(fractureX[k-1],fractureX[k],u);
                    float top = Mathf.Min(intact,height*Mathf.Lerp(profile[k-1],profile[k],f));
                    // An even row puts the fracture between two logs. Snap both bordering
                    // logs at the core so a coarser LOD cannot cover the missing crown.
                    if (Mathf.Abs(x)<step*.57f) top=Mathf.Min(top,height*profile[4]);
                    a.Round(x,-.12f,skin,step*.57f,depth*.42f,top+.12f,1,wood,a.simple?4:7);
                    float shortEdge = top+.026f, tallEdge = top+.11f+(i%3)*.032f;
                    BrokenBlock(a,x-step*.24f,x+step*.24f,top-.025f,(i&1)==0?tallEdge:shortEdge,
                        (i&1)==0?shortEdge:tallEdge,skin,depth*.57f,wood,Shade(wood,35));
                }
                a.Box(0,.45f,skin+.09f,length,.14f,.06f,Shade(p.beam,-12));
                ShoulderCourse(a,length,wound,height-.36f,skin+.09f,.15f,.06f,Shade(p.beam,-12));
                if (tier>=2) a.Box(0,-.10f,skin,length,tier==2?.55f:.94f,depth,p.baseStone);
            }
            else
            {
                BrokenBlock(a,-half,-wound,-.14f,height,height,skin,depth,Shade(p.wall,-9),p.baseStone);
                BrokenBlock(a,wound,half,-.14f,height,height,skin,depth,Shade(p.wall,-9),p.baseStone);
                for (int i=1;i<fractureX.Length;i++)
                {
                    float x0 = fractureX[i-1]*wound, x1 = fractureX[i]*wound;
                    float y0 = height*profile[i-1], y1 = height*profile[i];
                    BrokenBlock(a,x0,x1,-.13f,y0,y1,skin,depth,Shade(p.wall,-9),Shade(p.baseStone,21));
                    // Displaced facing exposes a jagged band of aggregate beneath the broken coping.
                    BrokenBlock(a,x0,x1,Mathf.Min(y0,y1)-.10f,y0+.018f,y1+.018f,skin,
                        depth+.016f,Shade(p.baseStone,i%3*8-13),Shade(p.baseStone,24));
                }
                a.Box(0,-.12f,skin,length,.48f,depth+.025f,p.baseStone);
                float front = skin-depth*.5f-.006f;
                if (!a.simple)
                {
                    int courses=3+tier, blocks=Mathf.Max(2,Mathf.RoundToInt(length/1.10f));
                    for (int j=0;j<courses;j++)
                    {
                        float y=.46f+(height-.54f)*j/courses;
                        if (y<height*profile[4]-.06f) a.Box(0,y,front,length,.027f,.018f,Shade(p.wall,-29));
                        else ShoulderCourse(a,length,wound,y,front,.027f,.018f,Shade(p.wall,-29));
                        for (int i=0;i<blocks;i++)
                        {
                            float x=length*((i+.22f+.43f*(j&1))/blocks-.5f);
                            if (Mathf.Abs(x)>wound)
                                a.Box(x,y,front,.025f,(height-.54f)/courses,.018f,Shade(p.wall,-23));
                        }
                    }
                }
                // The fissure continues down through the facing in both LODs.
                float baseY=damage==1?height*.39f:.32f, lip=height*profile[4];
                Vector3 a0=P(-.09f*wound,lip,front-.014f), a1=P(.065f*wound,Mathf.Lerp(lip,baseY,.4f),front-.014f);
                Vector3 a2=P(-.14f*wound,Mathf.Lerp(lip,baseY,.65f),front-.014f), a3=P(-.06f*wound,baseY,front-.014f);
                uint dark=Shade(p.wall,-51);
                a.Beam(a0,a1,.050f,.013f,dark); a.Beam(a1,a2,.045f,.013f,dark); a.Beam(a2,a3,.026f,.013f,dark);
            }
        }

        static void BreachRemains(Form a, Pigments p, CultureStyle style, float length, bool timber, bool village, int tier)
        {
            float half = length*.5f, width = TownFortifications.BreachEndWidth(length);
            float depth = TownFortifications.CurtainHalfDepth(village);
            for (int hand=-1;hand<=1;hand+=2)
            {
                float X(float fromEnd) => hand*(half-width*fromEnd);
                float variation = ((int)style*7+tier*3+(hand+1)*3)%13/12f;
                float outer = .32f+tier*.057f+variation*.085f, inner = .13f+.045f*(1-variation);
                void Piece(float start,float end,float bottom,float topA,float topB,float z,float thickness,uint face,uint core)
                {
                    float x0=X(start), x1=X(end);
                    if (x0<x1) BrokenBlock(a,x0,x1,bottom,topA,topB,z,thickness,face,core);
                    else BrokenBlock(a,x1,x0,bottom,topB,topA,z,thickness,face,core);
                }
                uint baseColor = timber && tier==1 ? Shade(p.beam,-18) : p.baseStone;
                Piece(0,1,-.10f,outer*.62f,inner,0,2*depth,baseColor,Shade(baseColor,16));
                if (timber)
                {
                    for (int j=0;j<3;j++)
                    {
                        float at=(j+.52f)/3, z=(j%2==0?-.38f:.32f)*depth;
                        float h=Mathf.Lerp(outer,inner,at)+.21f*(1-at);
                        uint bark=Shade(p.beam,7*j-10);
                        a.Round(X(at),.07f,z,width*.13f,depth*.35f,h,1,bark,a.simple?5:7);
                        Piece(at-.085f,at+.07f,h+.045f,h+.165f,h+.075f,z,depth*.41f,bark,Shade(p.beam,34));
                    }
                }
                else
                {
                    Piece(.015f,.61f,outer*.41f,outer+.075f,outer-.032f,-depth*.16f,depth*1.48f,
                        p.wall,Shade(p.baseStone,20));
                    Piece(.64f,.94f,inner*.77f,outer*.63f,inner+.054f,depth*.17f,depth*1.12f,
                        Shade(p.wall,-13),p.baseStone);
                    if (tier>1)
                        Piece(.05f,.39f,outer-.02f,outer+.16f,outer+.077f,depth*.33f,depth*.73f,
                            p.trim,Shade(p.trim,13));
                }
                if (!a.simple)
                {
                    Piece(.52f,.76f,inner*.6f,inner+.065f,inner+.03f,-depth*.75f,depth*.36f,p.baseStone,Shade(p.baseStone,23));
                    Piece(.76f,.96f,inner*.55f,inner+.045f,inner+.012f,depth*.74f,depth*.40f,Shade(p.baseStone,-10),p.baseStone);
                }
            }
        }
    }
}
