using EmpireCraft.Core;
using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Unit = EmpireCraft.Core.EeUnitId;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        internal static readonly Vector3 ShieldAxis=new Vector3(-.486f,.038f,.873f).normalized;
        void Shield(float width,float height)
        {
            bool round=light || Nordic || Steppe || Desert || culture==Culture.Aztec;
            bool kite=!round && culture is Culture.Frankish or Culture.Western or Culture.ElfFancy or Culture.Slavonic;
            bool hide=!round && (Woodlands||culture==Culture.Egypt);
            if(round)height=width;
            if(!round&&!kite&&!hide)width*=.949f;
            var normal=ShieldAxis;
            var right=Vector3.Cross(Vector3.up,normal).normalized;
            var up=Vector3.Cross(normal,right);
            var centre=LeftHand+normal*.139f+up*.026f-right*.055f;
            var face=coat;
            var edge=culture==Culture.Roma||Eastern?Brass:Woodlands?Buff:Steel;
            var detail=Nordic?Linen:accent;
            Vector3 At(float x,float y,float d=0)=>centre+right*(width*x)+up*(height*y)+
                normal*(d-(round?.034f:.062f)*x*x-.012f*y*y);
            Vector2 Outline(float a)
            {
                float x=Mathf.Sin(a),y=Mathf.Cos(a);
                if(round||hide)return new Vector2(x,y);
                if(kite)return new Vector2(x*(.86f+.31f*y),y);
                return new Vector2(Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x),.44f),
                    Mathf.Sign(y)*Mathf.Pow(Mathf.Abs(y),.46f));
            }
            const int Count=24;
            var rim=new Vector2[Count+1];
            for(int i=0;i<Count;i++)rim[i]=Outline(i*Tau/Count);
            rim[Count]=rim[0];
            Vector3 On(int i,float scale,float elevation)=>At(rim[i].x*scale,rim[i].y*scale,elevation);
            for(int i=0;i<Count;i++)
            {
                int j=i+1;
                var ink=round&&i/6%2!=0?backing:hide&&i/4%2!=0?Linen:face;
                Stitch(KitPoint(centre,LeftGrip,ink),KitPoint(On(i,.47f,0),LeftGrip,ink),KitPoint(On(j,.47f,0),LeftGrip,ink));
                Patch(LeftGrip,ink,On(i,.47f,0),On(i,.915f,0),On(j,.915f,0),On(j,.47f,0));
                Patch(LeftGrip,edge,On(i,.915f,0),On(i,1,.015f),On(j,1,.015f),On(j,.915f,0));
                Patch(LeftGrip,Strap,On(i,1,.015f),On(i,1,-.022f),On(j,1,-.022f),On(j,1,.015f));
                Stitch(KitPoint(centre-normal*.029f,LeftGrip,Walnut),KitPoint(On(j,1,-.022f),LeftGrip,Walnut),
                    KitPoint(On(i,1,-.022f),LeftGrip,Walnut));
                if((i&1)==0)
                    Rod(LeftGrip,edge,On(i,.858f,-.004f),On(i,.858f,.012f),.009f,.006f,5);
            }
            void Stripe(float x1,float y1,float x2,float y2,float w)
            {
                var offset=new Vector2(y2-y1,x1-x2).normalized*w;
                Patch(LeftGrip,detail,At(x1+offset.x,y1+offset.y,.009f),At(x2+offset.x,y2+offset.y,.009f),
                    At(x2-offset.x,y2-offset.y,.009f),At(x1-offset.x,y1-offset.y,.009f));
            }
            for(int side=-1;side<=1;side+=2)
            {
                if(round)
                {
                    Stripe(0,side*.151f,0,side*.77f,.041f);
                    Stripe(side*.153f,0,side*.77f,0,.041f);
                    Stripe(side*.25f,side*.31f,side*.55f,side*.425f,.034f);
                    Stripe(side*.55f,side*.425f,side*.48f,side*.23f,.032f);
                }
                else if(kite)
                {
                    Stripe(0,.37f,side*.641f,.061f,.063f);
                    Stripe(0,.014f,side*.484f,-.29f,.046f);
                    Stripe(0,-.34f,side*.282f,-.536f,.036f);
                }
                else if(culture==Culture.Roma)
                {
                    for(int k=-1;k<=1;k+=2)
                    {
                        Stripe(side*.106f,k*.13f,side*.54f,k*.412f,.049f);
                        Stripe(side*.54f,k*.412f,side*.279f,k*.418f,.043f);
                        Stripe(side*.279f,k*.418f,side*.665f,k*.747f,.035f);
                    }
                }
                else if(Eastern)
                {
                    for(int k=-1;k<=1;k+=2)
                    {
                        Stripe(0,k*.51f,side*.637f,0,.037f);
                        Stripe(0,k*.697f,side*.619f,k*.697f,.031f);
                        Stripe(side*.619f,k*.697f,side*.617f,k*.497f,.039f);
                        Stripe(side*.634f,k*.5f,side*.433f,k*.5f,.036f);
                    }
                }
                else Stripe(0,side*.67f,0,side*.17f,.08f);
            }
            if(kite)centre+=up*.24f;
            var boss=centre+normal*.014f;
            Rod(LeftGrip,Strap,boss-normal*.008f,boss+normal*.014f,.087f,.084f,12);
            Rod(LeftGrip,edge,boss+normal*.014f,boss+normal*.026f,.077f,.071f,12);
            Rod(LeftGrip,Gunmetal,boss+normal*.026f,boss+normal*.056f,.063f,.038f,10);
            Rod(LeftGrip,Brass,boss+normal*.056f,boss+normal*.063f,.021f,.015f,8);
            Rod(LeftGrip,Walnut,LeftHand-up*.084f,LeftHand+up*.084f,.02f);
            for(int j=-1;j<=1;j+=2)
            {
                var v=LeftHand+up*(.08f*j);
                Rod(LeftGrip,Strap,v,v+normal*.122f,.014f);
            }
        }
    }
}
