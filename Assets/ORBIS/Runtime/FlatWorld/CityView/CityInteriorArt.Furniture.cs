using UnityEngine;
using Finish=Orbis.Flat.ResidentialStyle.Finish;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // Rectangular, round, octagonal, trestle and plate-and-plank dining
        // tables reuse the same seat centres. Deeper round tables are clipped
        // into an oval to leave the kneewell open.
        void DiningTable(float x,float z,bool small=false)
        {
            float w=small?1.827f:1.91f;
            float d=small?.754f:.914f;
            int top=modern?Dye(Porcelain,region.Paint.wall,.24f):era<=1?Pine:trim;
            int leg=modern?Rail:Oak;
            int style=Suite;
            if(style==0)
            {
                Table(x,z,w,d,.77f,top);
                if(!small)Box(x,.769f,z,.398f,.007f,d+.013f,accent);
                return;
            }
            if(style==1 || style==2)
            {
                bool round=style==1;
                int facets=round?16:8;
                if(round)
                {
                    m.Drum(x,.008f,z,.353f,.104f,.254f,leg);
                    m.Drum(x,.112f,z,.167f,.414f,.117f,leg);
                    m.Drum(x,.526f,z,.117f,.148f,.339f,leg);
                }
                else for(int s=-1;s<=1;s+=2)
                {
                    Box(x+s*.591f,.009f,z,.206f,.055f,.61f,leg);
                    m.Box(x+s*.591f,.064f,z,.149f,.613f,.449f,leg,.115f,.535f);
                }
                Oval(x,.67f,z,w*.512f,d*.593f,.066f,leg,facets);
                Oval(x,.736f,z,w*.513f,d*.594f,.034f,top,facets);
                if(!small)Oval(x,.77f,z,.311f,.28f,.008f,style==1?accent:Canvas,facets);
                return;
            }
            for(int s=-1;s<=1;s+=2)
            {
                float a=x+s*.68f;
                if(style==3)
                {
                    for(int j=-1;j<=1;j+=2)
                        Bar(a,.043f,z+j*(d*.37f),a,.684f,z-j*(d*.31f),.081f,leg);
                    Box(a,.618f,z,.098f,.074f,d*.823f,leg);
                }
                else
                {
                    m.Drum(a,.012f,z,.237f,.079f,.19f,leg);
                    m.Drum(a,.088f,z,.135f,.417f,.082f,leg);
                    m.Drum(a,.502f,z,.091f,.185f,.219f,leg);
                }
            }
            if(style==3)Box(x,.323f,z,1.49f,.084f,.066f,leg);
            Box(x,.672f,z,w-.042f,.048f,d-.031f,leg);
            int boards=3+(region.Divisions&1);
            for(int j=0;j<boards;j++)Box(x,.72f,z+((j+.5f)/boards-.5f)*d,
                w,.05f,d/boards-.008f,j%2==0?top:Dye(top,region.Paint.wall,.21f));
            if(style==4)for(int s=-1;s<=1;s+=2)Box(x+s*.546f,.77f,z,.426f,.006f,d*.926f,textile);
        }

        void Oval(float x,float y,float z,float a,float b,float h,int color,int steps)
        {
            var c=new Vector3(x,y,z);
            var up=new Vector3(0,h,0);
            var last=c+Vector3.right*a;
            for(int i=1;i<=steps;i++)
            {
                float t=i*Mathf.PI*2/steps;
                var next=c+new Vector3(Mathf.Cos(t)*a,0,Mathf.Sin(t)*b);
                m.Face(last,last+up,next+up,next,color);
                m.Face(c+up,next+up,last+up,c+up,color);
                m.Face(c,last,next,c,color);
                last=next;
            }
        }

        void DiningSeat(float x,float z)
        {
            int c=modern?Rail:Oak;
            if(Suite==0 || Suite==3)
            {
                Stool(x,z,era<=2?0:1);
                return;
            }
            if(Suite==1)
            {
                m.Drum(x,.006f,z,.241f,.047f,.19f,c);
                m.Drum(x,.052f,z,.125f,.311f,.102f,c);
                m.Drum(x,.361f,z,.253f,.072f,.246f,modern?textile:Pine,10);
                return;
            }
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
                Bar(x+i*.192f,.012f,z+j*.196f,x+i*.151f,.374f,z+j*.139f,.066f,c);
            Box(x,.351f,z,.518f,.082f,.481f,era<=1?Straw:accent);
            if(era<=1)return;
            for(int s=-1;s<=1;s+=2)
                Bar(x+s*.202f,.387f,z-.21f,x+s*.203f,1.041f,z-.25f,.057f,c);
            Box(x,.962f,z-.25f,.488f,.083f,.086f,c);
            if(Suite==2)Box(x,.719f,z-.239f,.39f,.251f,.044f,textile);
            else for(int i=-1;i<=1;i++)Box(x+i*.114f,.41f,z-.227f,.044f,.574f,.049f,trim);
        }

        void HomeMat(float x,float z,float w,float d,int col,bool study=false)
        {
            var style=FinishStyle;
            int ink=modern?Cream:Straw;
            int shape=(Suite+(study?2:0)+Partition)%5;
            int n=region.Divisions;
            if(style==Finish.Paper && era>0 || shape==3)
            {
                // Bound mats are individually oriented and sewn.
                float dx=w*.5f;
                for(int i=-1;i<=1;i+=2)
                {
                    int count=i<0?2:3;
                    for(int j=0;j<count;j++)
                    {
                        float xx=x+i*.5f*dx, zz=z+((j+.5f)/count-.5f)*d;
                        Box(xx,.002f,zz,dx,.017f,d/count,trim);
                        Box(xx,.019f,zz,dx-.071f,.012f,d/count-.064f,
                            style==Finish.Paper?(i<0?0xbab886:0xd8cd96):i<0?Canvas:ink);
                    }
                }
                return;
            }
            if(shape==1 || style is Finish.Stone or Finish.Inlay && shape==0)
            {
                int steps=style is Finish.Stone or Finish.Inlay?8:16;
                Oval(x,.003f,z,w*.5f,d*.5f,.013f,col,steps);
                Oval(x,.016f,z,w*.456f,d*.452f,.007f,Canvas,steps);
                Oval(x,.023f,z,w*.43f,d*.419f,.008f,col,steps);
                for(int i=0;i<n*2;i++)
                {
                    float t=i*Mathf.PI/n;
                    m.Drum(x+.37f*w*Mathf.Cos(t),.031f,z+.36f*d*Mathf.Sin(t),.063f,.006f,.057f,
                        i%2==0?ink:body,4);
                }
                return;
            }
            if(shape==4)
            {
                Box(x,.002f,z,w*.92f,.018f,d,trim);
                for(int i=0;i<n;i++)
                {
                    float u=x+((i+.5f)/n-.5f)*w*.91f;
                    Box(u,.02f,z,.903f*w/n,.008f,d-.053f,i%2==0?col:Dye(col,region.Paint.wall,.41f));
                }
                for(int s=-1;s<=1;s+=2)Box(x,.028f,z+s*(d*.5f-.161f),w*.935f,.006f,.063f,ink);
                return;
            }
            Rug(x,z,w,d,col);
            if(style is Finish.Weave or Finish.Felt or Finish.Inlay || shape==2)
            {
                int bands=style==Finish.Inlay?3:2;
                for(int j=-1;j<=1;j+=2)
                for(int i=0;i<bands;i++)
                {
                    float u=x+((i+.5f)/bands-.5f)*(w-.291f);
                    float v=z+j*(d*.5f-.319f);
                    m.Drum(u,.029f,v,.142f,.008f,.141f,ink,4);
                    m.Drum(u,.037f,v,.079f,.006f,.079f,accent,4);
                }
            }
        }

        void CoffeeTable(float x,float z)
        {
            if(Suite==0 || Suite==4)
                Table(x,z,.655f,1.15f,.448f,Suite==0?Canvas:Glass);
            else if(Suite==3)
            {
                m.Box(x,.031f,z,.314f,.349f,.648f,trim,.431f,.71f);
                Box(x,.377f,z,.684f,.071f,1.105f,body);
            }
            else
            {
                m.Drum(x,0,z,.241f,.069f,.179f,trim,10);
                m.Drum(x,.069f,z,.084f,.319f,.108f,Steel,8);
                Oval(x,.387f,z,.379f,.609f,.061f,Suite==1?Glass:Oak,Suite==1?14:8);
            }
            Book(x-.038f,.449f,z-.195f,accent);
            Cup(x+.084f,.449f,z+.214f);
        }

        void MediaCabinet()
        {
            // Keep the display aligned with the animated screen and lamp.
            // Its back abuts the window sill. The lowest shelf stops short
            // of the stair landing even on a mirrored floor.
            const float x=4.325f,z=-1.337f;
            int frame=Suite switch {0=>Oak,1=>body,2=>Coal,3=>Pine,_=>trim};
            Box(x,.112f,z,.628f,.051f,1.926f,frame);
            for(int i=-1;i<=1;i+=2)
            {
                Box(x,0,z+i*.87f,.464f,.128f,.106f,trim);
                Box(x,.149f,z+i*.924f,.642f,.347f,.084f,frame);
                if(Suite==0 || Suite==3)
                {
                    Box(x,.151f,z+i*.576f,.631f,.335f,.593f,frame);
                    Box(x-.342f,.336f,z+i*.576f,.068f,.032f,.207f,Steel);
                }
                else
                {
                    int n=2+Suite;
                    for(int j=0;j<n;j++)
                        Box(x,.16f,z+i*(.817f-.09f*j),.431f,.237f+.033f*((j+Suite)%3),.081f,
                            vols[(j+Suite)%vols.Length]);
                }
            }
            Box(x,.491f,z,.701f,.092f,1.979f,frame);
            Box(4.33f,.583f,z,.163f,.152f,.435f,Coal);
            Box(4.29f,.732f,z,.142f,1.022f,1.668f,Coal);
            Box(4.207f,.79f,z,.037f,.909f,1.539f,InkBlue);
            if(Suite==2 || Suite==4)
            {
                int divisions=region.Divisions+4;
                for(int j=0;j<divisions;j++)
                    Box(4.597f,.582f,z+((j+.5f)/divisions-.5f)*1.96f,.096f,1.34f,1.81f/divisions,frame);
                Box(4.499f,1.913f,z,.402f,.076f,1.996f,frame);
            }
        }

        void KitchenJoinery()
        {
            // The refrigerator and worktop use adjacent bays, never a pot
            // or a shelf hidden inside an appliance.
            int panel=Suite switch {0=>body,1=>accent,2=>Steel,3=>Pine,_=>trim};
            int doors=Suite is 0 or 2?3:4;
            for(int i=0;i<doors;i++)
            {
                float x=-3.341f+2.121f*((i+.5f)/doors-.5f);
                Box(x,.038f,.545f,2.101f/doors-.013f,.624f,.59f,panel);
                Box(x,.578f,.866f,.204f,.023f,.051f,Suite==1?Bronze:Rail);
            }
            // A narrow trim return between refrigerator and range.
            Box(-4.466f,0,2.322f,.407f,.862f,.488f,panel);
            Box(-4.471f,.855f,2.322f,.428f,.062f,.483f,Porcelain);
            if(Suite==0 || Suite==4)Plant(-4.476f,.917f,2.307f,.127f);
            else
            {
                m.Drum(-4.464f,.914f,2.316f,.147f,.217f,.155f,Steel,10);
                m.Drum(-4.464f,1.13f,2.316f,.154f,.067f,.057f,trim,10);
            }
        }

        // Props against the walls have no independent renderers. The
        // cooking surface, working height and the volume by the door stay free.
        void DryLarder()
        {
            const float x=-3.78f,z=-.34f;
            if(era==1)
            {
                for(int j=0;j<3;j++)Basket(x+(j-1)*.614f,.009f,z-.095f,.273f);
                return;
            }
            if(Suite==0 || Suite==4){Books(x,.008f,z,1.684f,Suite==0?2:3);return;}
            float height=Suite==1?.625f:Suite==2?1.01f:1.35f;
            int n=Suite+1;
            for(int j=-1;j<=1;j+=2)Box(x+j*.851f,.009f,z,.068f,height,.411f,trim);
            Box(x,.015f,z+.154f,1.71f,height,.075f,body);
            for(int i=0;i<=n;i++)
            {
                float y=.028f+height*i/n;
                Box(x,y,z,1.816f,.053f,.451f,modern?body:Oak);
                if(i==n)break;
                for(int j=-2;j<=2;j++)
                {
                    float u=x+j*.318f;
                    int c=(i+j+5)%3==0?accent:j%2==0?Cream:Terra;
                    m.Drum(u,y+.052f,z,.108f,.154f,.123f,c,7);
                    m.Drum(u,y+.206f,z,.122f,.043f,.068f,c,7);
                    m.Drum(u,y+.249f,z,.076f,.034f,.08f,trim,7);
                }
            }
            if(Suite==1)Plant(x-.38f,height+.081f,z,.149f);
        }
    }
}
