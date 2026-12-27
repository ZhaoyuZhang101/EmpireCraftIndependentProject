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
            bool japan=culture==Culture.Japan&&!round;
            bool rome=culture==Culture.Roma&&!round;
            if(round){width*=Nordic?1.16f:1.067f;height=width;}
            if(kite)height*=1.085f;
            if(!round&&!kite&&!hide)width*=.949f;
            var normal=ShieldAxis;
            var right=Vector3.Cross(Vector3.up,normal).normalized;
            var up=Vector3.Cross(normal,right);
            var centre=LeftHand+normal*.139f+up*.026f-right*.055f;
            var face=coat;
            var edge=culture==Culture.Roma||Eastern?Brass:Woodlands?Buff:Steel;
            var detail=Nordic||kite?Linen:accent;
            Vector3 At(float x,float y,float d=0)=>centre+right*(width*x)+up*(height*y)+
                normal*(d-(round?.034f:.062f)*x*x-.012f*y*y);
            Vector2 Outline(float a)
            {
                float x=Mathf.Sin(a),y=Mathf.Cos(a);
                if(round||hide)return new Vector2(x,y);
                if(kite)return new Vector2(x*(.867f+.403f*y),y>0?y*(.94f-.117f*y):y);
                if(japan)return new Vector2(Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x),.39f)*.898f,
                    Mathf.Sign(y)*Mathf.Pow(Mathf.Abs(y),.365f));
                if(Eastern)
                {
                    float span=Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x),.503f);
                    float peak=Mathf.Sign(y)*Mathf.Pow(Mathf.Abs(y),.385f);
                    return new Vector2(span*(1-.105f*Mathf.Abs(peak)),
                        peak*(1.041f-.237f*Mathf.Abs(span)));
                }
                return new Vector2(Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x),.44f),
                    Mathf.Sign(y)*Mathf.Pow(Mathf.Abs(y),.46f));
            }
            const int Count=24;
            var rim=new Vector2[Count+1];
            for(int i=0;i<Count;i++)rim[i]=Outline(i*Tau/Count);
            rim[Count]=rim[0];
            Vector3 On(int i,float scale,float elevation)=>At(rim[i].x*scale,rim[i].y*scale,elevation);
            // Curved boards front and back share their edge vertices.
            // Split the rim at a material change to keep its bevel crisp.
            int[] Ring(Surface dye,float radius,float h)
            {
                var row=new int[Count];
                for(int i=0;i<Count;i++)row[i]=KitPoint(On(i,radius,h),LeftGrip,dye);
                return row;
            }
            var inside=Ring(Walnut.Tint(1.19f),1,-.027f);
            var inner=Ring(Walnut.Tint(1.19f),.46f,-.027f);
            int heart=KitPoint(centre-normal*.027f,LeftGrip,Walnut.Tint(1.19f));
            var border=Ring(edge,.916f,0);
            var rimFront=Ring(edge,1,.011f);
            var lip=Ring(rome||Eastern?Bronze:Strap,1,.011f);
            var lipBack=Ring(rome||Eastern?Bronze:Strap,1,-.027f);
            Join(border,rimFront);
            Join(lip,lipBack);
            Join(inside,inner);
            for(int i=0;i<Count;i++)
            {
                int j=(i+1)%Count;
                var ink=round&&i/3%2!=0?backing:hide&&i/4%2!=0?Linen:face;
                Stitch(KitPoint(centre,LeftGrip,ink),KitPoint(On(j,.47f,0),LeftGrip,ink),KitPoint(On(i,.47f,0),LeftGrip,ink));
                Patch(LeftGrip,ink,On(j,.47f,0),On(j,.916f,0),On(i,.916f,0),On(i,.47f,0));
                Stitch(heart,inner[i],inner[j]);
                if((i&1)==0)
                    Rod(LeftGrip,edge,On(i,.854f,-.002f),On(i,.854f,.011f),.011f,.006f,5);
            }
            // Timber braces on the reverse hold the handgrip. Narrow cross
            // straps sit against the bent shell instead of spanning thin air.
            for(int k=-1;k<=1;k+=2)
            {
                var y=.397f*k;
                float span=kite&&k<0?.537f:.704f;
                RibbonStrip(LeftGrip,coat,up*.03f,At(-span,y,-.036f),At(-.31f,y,-.035f),
                    At(0,y,-.035f),At(.31f,y,-.035f),At(span,y,-.036f));
                for(int side=-1;side<=1;side+=2)
                {
                    var anchor=At(side*(span-.048f),y,-.036f);
                    Rod(LeftGrip,edge,anchor,anchor-normal*.008f,.013f,.009f,6);
                }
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
                    for(int quarter=0;quarter<2;quarter++)
                    {
                        float x=quarter==0?side:0,y=quarter!=0?side:0;
                        Stripe(.171f*x,.171f*y,.74f*x,.74f*y,.044f);
                        Stripe(.741f*x,.741f*y,.541f*x+.296f*y,.541f*y-.296f*x,.046f);
                        Stripe(.54f*x+.296f*y,.54f*y-.296f*x,.371f*x+.274f*y,.371f*y-.274f*x,.042f);
                    }
                }
                else if(kite)
                {
                    Stripe(0,.201f,side*.724f,.446f,.077f);
                    Stripe(0,-.146f,side*.597f,.089f,.052f);
                    Stripe(0,-.429f,side*.345f,-.281f,.042f);
                }
                else if(rome)
                {
                    for(int k=-1;k<=1;k+=2)
                    {
                        Stripe(side*.106f,k*.13f,side*.54f,k*.412f,.052f);
                        Stripe(side*.54f,k*.412f,side*.279f,k*.418f,.046f);
                        Stripe(side*.279f,k*.418f,side*.665f,k*.747f,.041f);
                        Stripe(side*.074f,k*.305f,side*.158f,k*.704f,.029f);
                    }
                    for(int j=0;j<3;j++)
                        Stripe(side*.328f,-.117f+.11f*j,side*(.744f-.041f*j),-.041f+.133f*j,.033f);
                }
                else if(japan)
                {
                    for(int j=0;j<3;j++)
                        Stripe(side*.185f,.297f+j*.137f,side*.624f,.173f+j*.138f,.038f);
                    Stripe(side*.674f,-.19f,0,-.662f,.057f);
                    Stripe(side*.362f,-.186f,0,-.421f,.038f);
                }
                else if(Eastern)
                {
                    for(int k=-1;k<=1;k+=2)
                    {
                        Stripe(0,k*.711f,side*.624f,k*.176f,.049f);
                        Stripe(side*.623f,k*.174f,side*.488f,k*.096f,.039f);
                        Stripe(side*.633f,k*.563f,side*.27f,k*.585f,.041f);
                        Stripe(side*.633f,k*.559f,side*.492f,k*.437f,.039f);
                        Stripe(0,k*.499f,side*.324f,k*.228f,.034f);
                    }
                }
                else Stripe(0,side*.67f,0,side*.17f,.08f);
            }
            if(kite)centre+=up*.155f;
            var boss=centre+normal*.014f;
            Rod(LeftGrip,Strap,boss-normal*.008f,boss+normal*.014f,.087f,.084f,12);
            Rod(LeftGrip,edge,boss+normal*.014f,boss+normal*.026f,.077f,.071f,12);
            Rod(LeftGrip,Gunmetal,boss+normal*.026f,boss+normal*.056f,.063f,.038f,Eastern?4:10);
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
