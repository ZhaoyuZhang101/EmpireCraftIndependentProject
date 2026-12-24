using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        // Both the closed hall and its live section use the same plinth,
        // including the original footprint and first/last stair elevations.
        internal static Mesh CouncilBase(string family)
        {
            var form=new Form(false);
            var style=StyleOf(family);
            CouncilBase(form,style);
            if(style==CultureStyle.Huaxia)
                for(int side=-1;side<=1;side+=2)
                {
                    // Keep the column shoes when the portico is cut away.
                    form.Round(side*1.22f,.47f,-1.48f,.168f,.168f,.14f,.88f,StoneCap,8);
                    form.Round(side*3.10f,.47f,-1.48f,.19f,.19f,.14f,.88f,StoneCap,8);
                    form.Round(side*3.10f,.47f,1.79f,.19f,.19f,.14f,.88f,StoneCap,8);
                }
            return form.Finish("City / cutaway council terrace");
        }

        static void CouncilPaving(Form a,bool east,float w,float d,float h,float stair,uint coping)
        {
            // Only the exposed gallery gets individual stones. One top face
            // per slab avoids hidden boxes beneath the furnished room.
            float edge=w*.5f-.09f,front=.27f-d*.5f,rear=.09f+d*.5f;
            float flank=east?2.8f:2.62f,door=east?-.798f:-1.144f;
            float path=stair*.44f,y=h+.005f;
            void Tile(float x0,float x1,float z0,float z1,uint c)
            {
                a.Quad(P(x0,y,z0),P(x0,y,z1),P(x1,y,z1),P(x1,y,z0),Vector3.up,c);
            }
            int rows=east?3:2;
            void Pave(float left,float right,float start,float end,int count,int courses)
            {
                float dx=(right-left)/count,dz=(end-start)/courses;
                for(int i=0;i<count;i++)
                for(int j=0;j<courses;j++)
                {
                    float x=left+i*dx,z=start+j*dz;
                    Tile(x+.007f,x+dx-.007f,z+.007f,z+dz-.007f,Shade(coping,-10-(i*3+j*7)%13));
                }
            }
            Pave(-path,path,front,door,3,rows);
            for(int s=-1;s<=1;s+=2)
            {
                float left=s<0?-edge:flank,right=s<0?-flank:edge;
                Pave(left,right,front,rear,2,10);
                Pave(s<0?-flank:path+.089f,s<0?-path-.089f:flank,front,door,4,rows);
                Tile(s*path,s*(path+.084f),front,door,east?Slate:Shade(coping,-53));
                // Return the front handrail along the side of the landing.
                float x=s*(edge-.1f);
                for(int j=1;j<=2;j++)
                {
                    float z=front+.01f+j*.552f;
                    a.Box(x,h,z,.104f,.32f,.107f,Stone);
                    a.Box(x,h+.31f,z,.135f,.087f,.141f,coping);
                    a.Box(x,h+.391f,z,.084f,.055f,.084f,Stone);
                }
                a.Box(x,h+.106f,front+.562f,.088f,.065f,1.104f,Stone);
                a.Box(x,h+.292f,front+.562f,.083f,.064f,1.104f,coping);
            }
        }

        static void CouncilBase(Form a,CultureStyle s)
        {
            bool east=s==CultureStyle.Huaxia,oval=LightFrame(s);
            float w=east?7.32f:6.55f,d=east?4.12f:3.75f,h=east?.47f:.25f;
            float front=east?-1.85f:-1.64f,run=east?1.11f:.78f,stair=east?2.14f:1.52f;
            uint stone=east?Stone:Palette(s).baseStone;
            uint coping=east?StoneCap:Shade(stone,27);
            if(east)
                for(int side=-1;side<=1;side+=2)
                {
                    float standard = side * 1.60f, flag = standard + side * .21f;
                    a.Box(standard, 0, -2.14f, .24f, .18f, .24f, Stone);
                    a.Box(standard, .16f, -2.14f, .085f, 1.63f, .085f, Lacquer);
                    a.Box(flag, 1.66f, -2.14f, .59f, .055f, .065f, Timber);
                    a.Round(standard, 1.77f, -2.14f, .067f, .067f, .12f, .15f, Gold, 6);
                    Banner(a, flag, 1.63f, -2.15f, .39f, .73f, RedCloth);
                }
            if(a.simple)
            {
                if(oval)a.Round(0,0,.18f,3.33f,1.90f,.22f,.98f,stone,12);
                else if(east)
                {
                    a.Box(0,0,.18f,7.10f,.34f,3.96f,stone);
                    a.Box(0,.30f,.18f,w,.17f,d,coping);
                }
                else a.Box(0,0,.18f,w,h,d,stone);
                Steps(a,0,front,h,stair,run,east?3:2);
                return;
            }

            if(oval)
            {
                a.Round(0,0,.18f,3.33f,1.90f,.09f,.98f,Shade(stone,-21),12);
                a.Round(0,.088f,.18f,3.18f,1.80f,.09f,1,stone,12);
                a.Round(0,.176f,.18f,3.29f,1.88f,.074f,1,coping,12);
                for(int j=0;j<12;j++)
                {
                    float t=j*Mathf.PI/6;
                    a.Round(3.197f*Mathf.Cos(t),.08f,.18f+1.806f*Mathf.Sin(t),.066f,.055f,.108f,1,stone,6);
                }
            }
            else
            {
                // A recessed, staggered masonry face between two continuous stone courses.
                a.Box(0,0,.18f,w-.05f,h*.22f,d-.04f,Shade(stone,-14));
                a.Box(0,h*.20f,.18f,w-.19f,h*.58f,d-.17f,Shade(stone,-34));
                a.Box(0,h*.755f,.18f,w-.052f,h*.105f,d-.052f,stone);
                a.Box(0,h*.845f,.18f,w,h*.155f,d,coping);
                CouncilPaving(a,east,w,d,h,stair,coping);
                for(int edge=0;edge<4;edge++)
                {
                    bool along=(edge&1)==0;
                    float sign=edge<2?-1:1,length=(along?w:d)-.119f;
                    int n=along?10:6,rows=east?2:1;
                    for(int row=0;row<rows;row++)
                    for(int i=0;i<n+row;i++)
                    {
                        float from=Mathf.Max(0,i-row*.5f),to=Mathf.Min(n,i+1-row*.5f);
                        float u=((from+to)/(2*n)-.5f)*length;
                        float span=(to-from)*length/n-.012f;
                        float y=h*(.218f+.54f*row/rows);
                        a.Box(along?u:sign*(w*.5f-.085f),y,.18f+(along?sign*(d*.5f-.079f):u),
                            along?span:.072f,h*.51f/rows,along?.072f:span,Shade(stone,((i*7+edge+row*3)%5-2)*5));
                    }
                }
            }
            int steps=east?6:4;
            Steps(a,0,front,h,stair,run,steps);
            for(int j=0;j<steps;j++)
                a.Box(0,(j+1)*h/steps-.023f,front-run+run*j/steps+.008f,stair+.025f,.027f,.047f,coping);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*(stair*.5f+.078f);
                a.Beam(P(x,.068f,front-run+.041f),P(x,h+.048f,front),.14f,.119f,stone);
                a.Beam(P(x,.276f,front-run+.041f),P(x,h+.265f,front),.077f,.078f,coping);
                for(int j=0;j<3;j++)
                {
                    float z=front-(run-.041f)*j*.5f,top=h*(1-j*.5f)+.29f;
                    a.Box(x,0,z,.118f,top,.119f,stone);
                    a.Box(x,top,z,.15f,.062f,.15f,coping);
                    a.Round(x,top+.061f,z,.069f,.069f,.096f,.49f,coping,8);
                }
                // Door lanterns and a balustrade outside the actual entrance.
                if(oval)continue;
                float z0=.28f-d*.5f,first=stair*.5f+.32f,last=w*.5f-.19f;
                for(int j=0;j<=4;j++)
                {
                    float u=side*Mathf.Lerp(first,last,j/4f);
                    a.Box(u,h,z0,.104f,.32f,.107f,stone);
                    a.Box(u,h+.31f,z0,.135f,.087f,.141f,coping);
                    a.Box(u,h+.391f,z0,.084f,.055f,.084f,stone);
                }
                a.Box(side*(first+last)*.5f,h+.106f,z0,last-first,.065f,.088f,stone);
                a.Box(side*(first+last)*.5f,h+.292f,z0,last-first,.064f,.083f,coping);
                float lx=side*last;
                a.Box(lx,h+.443f,z0,.085f,.241f,.085f,DarkWood);
                a.Box(lx,h+.67f,z0,.228f,.054f,.22f,DarkWood);
                a.Round(lx,h+.722f,z0,.093f,.093f,.222f,1,east?RedCloth:Linen,8);
                a.Round(lx,h+.944f,z0,.17f,.17f,.095f,.32f,east?Slate:Shade(stone,-29),8);
                a.Round(lx,h+1.03f,z0,.04f,.04f,.073f,.36f,Gold,6);
            }
        }
    }
}
