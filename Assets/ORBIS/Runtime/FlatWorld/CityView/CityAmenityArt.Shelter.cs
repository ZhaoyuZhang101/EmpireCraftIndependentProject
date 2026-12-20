using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    internal static partial class CityAmenityArt
    {
        // A timber hip roof, a lower standing-seam roof with a ventilated
        // lantern, or a modern parapet enclosing a tilted solar collector.
        static void Roof(CityStreetCraft p,float w,float d,float y,float z,int era,int colour,bool detail)
        {
            float x=w*.5f,q=d*.5f;
            if(era==5)
            {
                p.Box(0,y,z,w,.182f,d,colour);
                p.Box(0,y+.17f,z,w-.16f,.067f,d-.16f,0xb9c4bd);
                for(int s=-1;s<=1;s+=2)
                {
                    p.Box(0,y+.232f,z+s*(q-.139f),w-.18f,.122f,.102f,0xf0ebd9);
                    p.Box(s*(x-.138f),y+.232f,z,.099f,.122f,d-.387f,0xf0ebd9);
                }
                float l=w*.226f,front=z-d*.233f,back=z+d*.19f;
                p.Box(0,y+.233f,back-.072f,l*1.77f,.341f,.112f,Slate);
                p.Box(0,y+.233f,front+.072f,l*1.77f,.063f,.112f,Slate);
                var a=V(-l,y+.292f,front);var b=V(-l,y+.589f,back);
                var c=V(l,y+.589f,back);var e=V(l,y+.292f,front);
                p.Face(a,b,c,e,0x385967);
                p.Beam(b,c,.032f,.031f,0xbdccca);
                if(detail)
                {
                    for(int i=0;i<=6;i++)
                        p.Beam(Vector3.Lerp(a,e,i/6f),Vector3.Lerp(b,c,i/6f),.028f,.029f,0xbdccca);
                    for(int j=0;j<2;j++)
                        p.Beam(Vector3.Lerp(a,b,j*.5f),Vector3.Lerp(e,c,j*.5f),.032f,.031f,0xbdccca);
                }
                return;
            }
            int frame=era==2?Timber:Slate;
            float ridge=(w-d)*.5f,rise=era==2?d*.274f:d*.184f;
            p.Box(0,y,z,w,.166f,d,frame);
            float lip=y+.163f;
            var fl=V(-x,lip,z-q);var fr=V(x,lip,z-q);
            var bl=V(-x,lip,z+q);var br=V(x,lip,z+q);
            var left=V(-ridge,lip+rise,z);var right=V(ridge,lip+rise,z);
            p.Face(fl,left,right,fr,colour);
            p.Face(fr,right,br,br,colour);
            p.Face(br,right,left,bl,colour);
            p.Face(bl,left,fl,fl,colour);
            p.Box(0,lip+rise-.041f,z,ridge*2+.294f,.141f,.166f,frame);
            if(era==4)
            {
                p.Box(0,lip+rise-.10f,z,ridge*1.56f,.384f,.604f,0x455759);
                p.Box(0,lip+rise+.274f,z,ridge*1.66f,.103f,.793f,colour);
                if(detail)
                    for(int j=-4;j<=4;j++)p.Box(j*ridge*.183f,lip+rise-.027f,z,.052f,.323f,.648f,Ivory);
            }
            for(int s=-1;s<=1;s+=2)
            {
                var tip=s<0?left:right;
                p.Beam(tip,s<0?fl:fr,.082f,.091f,frame);
                p.Beam(tip,s<0?bl:br,.082f,.091f,frame);
                if(era==2)p.Beam(tip,tip+V(s*.302f,.171f,0),.101f,.128f,frame);
                if(!detail)continue;
                for(int j=-4;j<=4;j++)
                    p.Beam(V(j*ridge*.219f,lip,z+s*q),V(j*ridge*.219f,lip+rise,z),.032f,.052f,frame);
            }
        }

        static void Lavatory(CityStreetCraft p,int variant,int era,bool detail)
        {
            int frame=era==2?Timber:era==4?Slate:variant==0?0x224f50:0x393f45;
            int accent=variant==0?0x477e82:era==5?0x9f5438:0x994531;
            int wall=Masonry|(era==2?0xe5c89d:era==4?0xc3815b:0xe2e1d1);
            int awning=era==2?0x455958:accent;
            Tile(p,0,.052f,-1.675f,6.467f,2.32f,era==5?0xe1dcca:0xd7bf9d);
            p.Box(0,.042f,.70f,5.975f,3.06f,2.6f,wall);
            p.Box(0,.045f,.70f,6.013f,.29f,2.647f,frame);
            p.Box(0,2.585f,.70f,6.019f,.449f,2.652f,frame);
            Roof(p,6.538f,3.145f,3.05f,.7f,era,awning,detail);

            // Three separate, flush thresholds. The middle bay keeps a
            // wider sliding door and an uninterrupted chair turning circle.
            for(int s=-1;s<=1;s++)
            {
                float x=s*2,w=s==0?1.36f:1.04f;
                int sign=s<0?0x245472:s>0?0x993f4a:0x226353;
                p.Box(x,.054f,-.658f,w+.173f,2.317f,.146f,frame);
                p.Box(x,.065f,-.747f,w,2.231f,.058f,era==2?Oak:variant==0?0x699894:0xbf9a71);
                p.Box(x,1.155f,-.794f,.768f,.858f,.066f,sign);
                RestroomMark(p,V(x,1.581f,-.833f),s,detail);
                p.Box(x,2.39f,-.626f,1.56f,.194f,.098f,Slate);
                p.Box(x,2.405f,-.681f,1.41f,.052f,.037f,Lantern);
                p.Box(x,2.593f,2.046f,1.67f,.345f,.096f,Glass);
                if(!detail)continue;
                for(int j=0;j<4;j++)
                    p.Box(x,2.594f+j*.089f,2.116f,1.69f,.034f,.111f,0xd3cbb4);
                p.Box(x+w*.38f,.86f,-.822f,.057f,.438f,.071f,Brass);
                for(int j=0;j<4;j++)
                    p.Box(x,.253f+.104f*j,-.783f,w*.725f,.042f,.025f,frame);
                for(int j=-2;j<=2;j++)
                    Tile(p,x+j*.078f,.061f,-1.096f,.044f,.295f,0xd7ac57);
            }
            for(int s=-1;s<=1;s+=2)
            {
                p.Box(s,.049f,-.666f,.161f,2.797f,.136f,frame);
                p.Box(2.923f*s,.052f,-1.778f,.118f,2.545f,.138f,frame);
                p.Box(2.923f*s,.057f,-1.778f,.216f,.266f,.222f,Kerb);
                p.Box(2.992f*s,1.591f,.69f,.068f,.836f,1.82f,Slate);
                int bands=detail?7:3;
                for(int i=0;i<bands;i++)
                    p.Box(s*3.051f,1.621f+i*.78f/bands,.69f,.131f,.53f/bands,1.94f,variant==0?accent:Oak);
                if(detail)
                {
                    p.Beam(V(2.923f*s,2.011f,-1.776f),V(2.923f*s,2.645f,-1.15f),.083f,.082f,frame);
                    p.Box(s*2.891f,.324f,-.673f,.103f,2.184f,.19f,Honey);
                    p.Box(s*2.611f,.759f,-.93f,.452f,.112f,.522f,Ivory);
                    p.Box(s*2.611f,.856f,-.938f,.349f,.021f,.367f,Glass);
                    p.Box(s*2.611f,.823f,-.724f,.046f,.291f,.055f,Steel);
                    p.Box(s*2.611f,1.079f,-.786f,.052f,.043f,.171f,Steel);
                }
            }
            // Front canopy pitched down to an exposed edge, with a paired
            // bronze fascia and a freestanding, legible WC monogram.
            p.Face(V(-3.193f,2.656f,-2.113f),V(-3.193f,2.908f,-.47f),
                V(3.193f,2.908f,-.47f),V(3.193f,2.656f,-2.113f),awning);
            p.Box(0,2.523f,-2.064f,6.402f,.144f,.116f,frame);
            p.Box(0,2.512f,-2.121f,6.404f,.033f,.021f,era==2?Honey:Ivory);
            p.Box(0,2.408f,-2.147f,1.597f,.675f,.101f,frame);
            p.Box(0,2.431f,-2.206f,1.508f,.618f,.036f,accent);
            Vector3 Mark(float x,float y)=>V(x,2.736f+y,-2.239f);
            void Pen(float a,float b,float c,float d)=>Stroke(p,Mark(a,b),Mark(c,d),.073f,Ivory);
            Pen(-.588f,.198f,-.482f,-.20f);Pen(-.482f,-.20f,-.346f,.085f);
            Pen(-.346f,.085f,-.208f,-.20f);Pen(-.208f,-.20f,-.098f,.198f);
            Pen(.494f,.192f,.142f,.192f);Pen(.135f,.215f,.135f,-.213f);Pen(.114f,-.194f,.502f,-.194f);
            if(detail)
            {
                for(int i=-5;i<=5;i++)
                    p.Beam(V(i*.562f,2.659f,-2.1f),V(i*.562f,2.91f,-.5f),.032f,.03f,frame);
                for(int s=-1;s<=1;s+=2)Tile(p,s*1.42f,.058f,-1.784f,.043f,1.99f,Kerb);
            }
        }

        static void RestroomMark(CityStreetCraft p,Vector3 c,int side,bool detail)
        {
            Vector3 P(float x,float y)=>c+V(x,y,0);
            void Pen(float x,float y,float u,float v,float w=.057f)=>
                Stroke(p,P(x,y),P(u,v),w,Chalk);
            if(side==0)
            {
                Medallion(p,P(-.066f,.265f),.066f,Chalk);
                Pen(-.065f,.177f,-.023f,-.04f,.076f);Pen(-.04f,.104f,.119f,.104f);
                Pen(-.049f,-.028f,.119f,-.028f);Pen(.102f,-.014f,.209f,-.212f);
                Pen(.19f,-.206f,.292f,-.188f,.049f);
                int n=detail?14:9;
                for(int i=0;i<n;i++)
                {
                    float a=1.726f+4.106f*i/n,b=1.726f+4.106f*(i+1)/n;
                    Pen(-.088f+.173f*Mathf.Cos(a),-.118f+.173f*Mathf.Sin(a),
                        -.088f+.173f*Mathf.Cos(b),-.118f+.173f*Mathf.Sin(b),.049f);
                }
                return;
            }
            Medallion(p,P(0,.256f),.074f,Chalk);
            if(side<0)p.Face(P(-.088f,-.087f),P(-.088f,.151f),P(.088f,.151f),P(.088f,-.087f),Chalk);
            else p.Face(P(-.167f,-.16f),P(-.067f,.151f),P(.067f,.151f),P(.167f,-.16f),Chalk);
            for(int s=-1;s<=1;s+=2)
            {
                Pen(s*.056f,-.061f,s*.067f,-.318f,.067f);
                Pen(s*.058f,.123f,s*.144f,.076f,.058f);
                Pen(s*.138f,.099f,s*(side<0?.155f:.209f),-.086f,.056f);
            }
        }
    }
}
