using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        void Opera()
        {
            float width=w*.849f,depth=d*.631f;
            Plaza(width,depth,0xbbad96);
            int levels=Mathf.Max(1,floors-2);
            float rise=4.383f;
            Wing(0,.397f,0,width,depth,levels,rise,Granite,DeepGlass,true,true);
            Porch(0,.397f,-depth*.5f,6.95f,2.164f,Gold,true);
            float baseY=.397f+levels*rise;
            Box(0,baseY-.534f,0,width+.795f,.561f,depth+1.943f,Marble);
            Box(0,baseY-.637f,-depth*.5f-.632f,width+.51f,.107f,.355f,Brass,0,NightAccent);
            // A row of fluted columns supports the gallery and copper fascia.
            int pillars=medium?12:6;
            for(int i=0;i<=pillars;i++)
            {
                float x=width*(i/(float)pillars-.5f);
                if(Mathf.Abs(x)<3.15f)continue;
                Drum(x,.114f,-depth*.5f-.626f,.231f,baseY-.622f,.312f,Marble,medium?8:5);
            }
            // Three shells sweep towards the water. Their ridges curve along
            // both axes; the glazed tympana and seam ribs follow the same grid.
            int along=medium?11:5,across=near?18:medium?12:8;
            for(int shell=-1;shell<=1;shell++)
            {
                float size=shell==0?1:shell<0?.653f+Profile*.107f:.811f+Rhythm*.09f;
                float cx=shell*w*.287f;
                float crest=15.647f*size;
                Vector3 Sail(int i,int j)
                {
                    float u=i/(float)across,v=j/(float)along;
                    float arc=Mathf.Sin(Mathf.PI*u);
                    float span=(.193f-.061f*v)*w;
                    float x=cx+(u*2-1)*span*(shell==0?.901f:.844f)-v*cx*.169f;
                    float y=baseY+.092f+arc*crest*(1-v*.78f)+2.963f*Mathf.Sin(v*Mathf.PI);
                    float z=(v-.5f)*depth*.983f-depth*.116f*arc*(1-v)+.039f*d*Mathf.Abs(shell);
                    return new Vector3(x,y,z);
                }
                for(int i=0;i<across;i++)
                {
                    for(int j=0;j<along;j++)
                    {
                        var a=Sail(i,j);var b=Sail(i+1,j);
                        var c=Sail(i+1,j+1);var e=Sail(i,j+1);
                        int paint=(i%4) switch {0=>0xd4d8d3,1=>Marble,2=>0xf8f8ee,_=>0xe8e6d9};
                        Panel(a,b,c,e,paint,Vector3.up);
                        if(near && i%2==0)Beam(a,e,.068f,SteelLight);
                    }
                    for(int side=0;side<=1;side++)
                    {
                        var a=Sail(i,side*along);var b=Sail(i+1,side*along);
                        var l=new Vector3(a.x,baseY,a.z);var r=new Vector3(b.x,baseY,b.z);
                        var face=side==0 ? Vector3.back:Vector3.forward;
                        Panel(l,a,b,r,i%3==0?Glass:DeepGlass,face,Pane(23+shell*37+i,true));
                        Beam(a,b,.237f,Marble);
                        if(medium)
                        {
                            Beam(l,a,.129f,SteelLight);
                            if(i%3==0)Beam(Vector3.Lerp(l,a,.13f),Vector3.Lerp(l,a,.935f),.164f,
                                Brass,NightAccent);
                        }
                    }
                }
                for(int end=0;end<=across;end+=across)
                for(int j=0;j<along;j++)
                {
                    var a=Sail(end,j);var b=Sail(end,j+1);
                    var l=new Vector3(a.x,baseY,a.z);var r=new Vector3(b.x,baseY,b.z);
                    Panel(l,a,b,r,Steel,end==0?Vector3.left:Vector3.right);
                }
            }
            // A shallow reflecting basin flanks the audience entrance.
            if(!medium)return;
            float pool=d*.069f;
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*w*.247f,z=-d*.431f;
                Box(x,.103f,z,w*.153f,.17f,pool+.295f,Coping);
                Box(x,.273f,z,w*.143f,.019f,pool,LightGlass);
                for(int j=-1;j<=1;j++)
                    Drum(x+j*w*.049f,.29f,z,.097f,j==0?1.054f:.68f,.042f,Ice,6,NightAccent);
            }
        }

        void Arena()
        {
            float rx=w*.449f,rz=d*.429f;
            int steps=medium?48:24;
            int tiers=near?13:medium?9:5;
            float height=floors*3.398f+1.891f;
            // Rows of seats rise from the pitch to an open canopy. The bowl
            // is hollow, so changing camera pitch really reveals the field.
            Vector3 Oval(int i,float r,float y)=>Ring(i*Tau/steps,rx*r,y,rz*r);
            void RingBand(float r0,float y0,float r1,float y1,int paint,bool inner=false,int token=0)
            {
                for(int i=0;i<steps;i++)
                {
                    var a=Oval(i,r0,y0);var b=Oval(i,r1,y1);
                    var c=Oval(i+1,r1,y1);var e=Oval(i+1,r0,y0);
                    Vector3 normal=Mathf.Abs(y1-y0)<.003f?Vector3.up:
                        new Vector3(a.x,0,a.z)*(inner?-1:1);
                    if(Mathf.Abs(r1-r0)>.05f && y1!=y0)normal=Vector3.up;
                    Panel(a,b,c,e,paint,normal,token);
                }
            }
            // Public concourse with four arcades and translucent mezzanine.
            RingBand(.932f,.098f,.943f,3.427f,Granite);
            RingBand(.943f,3.427f,.982f,height-.816f,DeepGlass,false,Pane(32,true));
            RingBand(.982f,height-.816f,1,height,Cream);
            for(int i=0;i<steps;i++)
            {
                var leg=Oval(i,.953f,.111f);
                var top=Oval(i,1,height+.537f);
                Beam(leg,top,medium?.291f:.459f,SteelLight);
                if(medium)
                {
                    var diag=Oval(i+1,1,height+.537f);
                    Beam(leg,diag,.162f,Cream);
                }
                if(i%(steps/4)==0 || i%(steps/4)==steps/4-1)
                {
                    var a=Oval(i,.974f,.102f);var b=Oval(i+1,.974f,.102f);
                    Band(a,b,3.013f,Night,Pane(i,true));
                    Beam(a+Vector3.up*3.19f,b+Vector3.up*3.19f,.24f,Ice,NightAccent);
                }
            }
            for(int j=0;j<tiers;j++)
            {
                float a=(float)j/tiers,b=(float)(j+1)/tiers;
                float lower=.681f+a*.279f,upper=.681f+b*.279f;
                float y=.898f+a*(height-1.195f),top=.898f+b*(height-1.195f);
                RingBand(lower,y,lower,top,j%4==0?Granite:0x4b6d8b,true);
                RingBand(lower,top,upper,top,j%3==1?0xc9603c:0xb45337);
            }
            RingBand(.681f,.106f,.681f,.9f,0x6fa5ba,true,NightAccent);
            RingBand(.961f,height-.31f,1,height,Cream);
            // Cable-supported roof over the upper bowl and four distinct
            // groups of floodlights. At night the existing clock drives both.
            for(int i=0;i<steps;i++)
            {
                Vector3 Canopy(int k,float r)=>Oval(k,r,height+1.68f+(.89f+Profile*.181f)*Mathf.Cos(2*Tau*k/steps)+
                    (r-.744f)*(4.215f+Rhythm*1.34f));
                var a=Canopy(i,.752f);var b=Canopy(i,1.063f);
                var c=Canopy(i+1,1.063f);var e=Canopy(i+1,.752f);
                Panel(a,b,c,e,i%6==1?LightGlass:i%2==1?Marble:0xd3dddf,Vector3.up);
                Beam(Oval(i,.994f,height-.46f),b,.277f,SteelLight);
                Beam(a,e,.186f,Ice,NightAccent);
                if(medium)Beam(a,b,.149f,Steel);
                if(i%(steps/4)!=steps/8)continue;
                var mast=Oval(i,1,height+8.597f);
                Beam(Oval(i,1,height),mast,.345f,Steel);
                Beam(mast,a,.109f,SteelLight);
                var edge=(c-b).normalized;
                Block(mast,edge*1.94f,Vector3.up*1.492f,Vector3.Cross(edge,Vector3.up)*.282f,Slate,Slate);
                for(int j=-2;j<=2;j++)
                for(int row=0;row<2;row++)
                {
                    var p=mast+edge*(j*.726f)+Vector3.up*(.151f+row*.684f);
                    Block(p,edge*.313f,Vector3.up*.534f,Vector3.Cross(edge,Vector3.up)*.329f,
                        Foam,Foam,NightAccent);
                }
            }
            Pitch(rx,rz);
        }

        void Pitch(float rx,float rz)
        {
            Drum(0,.101f,0,rx*.686f,.086f,rx*.686f,0x588051,medium?48:24,0,rz/rx);
            float halfX=rx*.512f,halfZ=rz*.386f;
            for(int i=0;i<9;i++)
            {
                float width=2*halfX/9;
                Box(-halfX+width*(i+.5f),.184f,0,width,.034f,halfZ*2,i%2==0?0x649554:0x6ca45d);
            }
            float thick=near?.123f:.209f;
            Box(0,.219f,0,thick,.01f,halfZ*2,Foam);
            int segments=medium?24:12;
            for(int k=0;k<segments;k++)
            {
                float a=Tau*k/segments,b=Tau*(k+1)/segments,r=halfZ*.281f;
                Panel(Ring(a,r,.231f,r),Ring(b,r,.231f,r),Ring(b,r+thick,.231f,r+thick),
                    Ring(a,r+thick,.231f,r+thick),Foam,Vector3.up);
            }
            for(int side=-1;side<=1;side+=2)
            {
                float goal=halfX*side;
                Box(0,.216f,halfZ*side,halfX*2,.024f,thick,Foam);
                Box(goal,.216f,0,thick,.024f,halfZ*2,Foam);
                Box(goal*.715f,.219f,0,thick,.023f,halfZ*1.19f,Foam);
                for(int j=-1;j<=1;j+=2)
                {
                    Box(goal*.852f,.219f,halfZ*j*.597f,halfX*.287f,.021f,thick,Foam);
                    Box(goal,.232f,halfZ*j*.176f,.124f,1.315f,.128f,Foam);
                }
                Box(goal,1.523f,0,.129f,.143f,halfZ*.36f,Foam);
            }
        }
    }
}
