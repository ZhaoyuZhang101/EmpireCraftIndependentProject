using UnityEngine;
using Style=Orbis.Flat.CityModernModels.ModernStyle;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        static readonly int[] wallTones={0xdad1bc,0xc8c7b9,0xcdac89,0xcbcfd0,0xc6c5b7,0xe6d5be};
        static readonly int[] glazing={0x4e768a,0x4d8087,0x516b85,0x485e70,0x638891,0x596c7d};
        static readonly int[] brick={0x9c5343,0x805143,0xb47559,0xa97b62,0x966450,0xae644b};
        static readonly int[] canopies={0x963d38,0x346c63,0xb57e37,0x2f596f,0x566243,0x844854};
        int Accent=>spec.Style switch
        {
            Style.East=>variant%2==0?Vermilion:Slate,
            Style.South=>variant%2==0?Copper:Gold,
            Style.Earth=>variant%2==0?Clay:Spruce,
            _=>canopies[variant%6]
        };

        // Glass panels have stable room numbers across detail levels, and
        // share the time-dependent occupancy used by the street houses.
        void Facade(Vector3 a,Vector3 b,float bottom,int count,float rise,int paint,int glass,
            int index,bool shop,bool curtain)
        {
            Vector3 tangent=(b-a).normalized,outward=Vector3.Cross(Vector3.up,tangent);
            float span=Vector3.Distance(a,b);
            if(span<.25f)return;
            var y=Vector3.up*bottom;
            Band(a+y,b+y,count*rise,paint);
            bool regional=spec.Landmark==CityLandmarkKind.None && !shop;
            float spacing=(shop?3.38f:curtain?3.05f:2.76f)+Rhythm*.223f;
            if(regional)spacing*=.76f+.24f*local.Opening;
            int bays=Mathf.Clamp(Mathf.FloorToInt(span/spacing),1,26);
            float unit=span/bays;
            // At the regional end of the blend one continuous band still
            // indicates every storey. Nearer panes get individual mullions.
            int step=medium?1:bays;
            for(int floor=0;floor<count;floor++)
            {
                float sill=bottom+floor*rise+rise*(shop?.065f:curtain?.139f:.239f);
                float window=rise*((shop?.748f:curtain?.785f:.558f)+Profile*.025f);
                if(regional && !curtain)window*=local.Opening;
                for(int bay=0;bay<bays;bay+=step)
                {
                    float trim=medium?curtain?.045f:shop?.112f:.5f+.074f*(variant%3):.322f;
                    float spanX=unit*step;
                    trim=Mathf.Min(trim,spanX*.192f);
                    var left=a+Vector3.up*sill+outward*.044f+tangent*(unit*bay+trim);
                    var right=left+tangent*(spanX-2*trim);
                    int key=variant*19+index*53+floor*43+bay*17;
                    int c=Fade(glass,.925f+.033f*((key*19)%6));
                    Band(left,right,window,c,Pane(key,shop));
                    if(near && (!curtain || shop) && floor<5)
                    {
                        var post=(left+right)*.5f+outward*.04f;
                        Beam(post,post+Vector3.up*window,.058f,Slate);
                        if(variant>=12 && floor<3 && index==0)
                        {
                            // Caps, intermediate glazing bars and short louvers.
                            // Everything is attached to the recessed glass plane.
                            int bars=(variant-12)/5;
                            for(int l=0;l<=bars;l++)
                            {
                                var rail=outward*.051f+Vector3.up*(window*(.91f-.087f*l));
                                Beam(left+rail,right+rail,.066f,l==0?SteelLight:Slate);
                            }
                        }
                        Beam(left-Vector3.up*.061f,right-Vector3.up*.061f,.148f,Coping);
                        if(!shop && key%4==0 && (!regional || index is 0 or 2))
                        {
                            var box=right+outward*.189f-Vector3.up*.343f-tangent*.35f;
                            Block(box,tangent*.384f,Vector3.up*.31f,outward*.193f,0xc3c9c4,Cream);
                            for(int j=0;j<3;j++)
                            {
                                var line=box+outward*.206f+Vector3.up*(.066f+j*.079f);
                                Band(line+tangent*.298f,line-tangent*.298f,.025f,Granite);
                            }
                        }
                    }
                }
            }
            if(!near)return;
            // Reveal a recessed doorway or continuous shopfront on the base.
            if(shop)
            {
                for(int j=0;j<=bays;j++)
                {
                    Vector3 p=a+tangent*(unit*j)+Vector3.up*bottom+outward*.048f;
                    Beam(p,p+Vector3.up*(rise*.946f),.138f,Slate);
                }
            }
            else if(!curtain)
            {
                var p=a+tangent*.27f+outward*.055f;
                Beam(p+y,p+y+Vector3.up*(count*rise),.112f,Fade(paint,.78f));
            }
        }

        // A clipped corner is real floor area, with its own facade, shade,
        // door and roofline. Unlike a sign, it survives an oblique view.
        void Wing(float x,float y,float z,float width,float depth,int stories,float rise,
            int cladding,int glass,bool curtain=false,bool market=false,float cut=0)
        {
            if(stories<1)return;
            float sx=width*.5f,sz=depth*.5f;
            var a=new Vector3(x-sx,0,z-sz);var b=new Vector3(x+sx-cut,0,z-sz);
            var c=new Vector3(x+sx,0,z-sz+cut);var e=new Vector3(x+sx,0,z+sz);
            var f=new Vector3(x-sx,0,z+sz);
            Facade(a,b,y,stories,rise,cladding,glass,0,market,curtain);
            if(cut>0)Facade(b,c,y,stories,rise,cladding,glass,4,market,curtain);
            Facade(c,e,y,stories,rise,cladding,glass,1,market,curtain);
            Facade(e,f,y,stories,rise,cladding,glass,2,market,curtain);
            Facade(f,a,y,stories,rise,cladding,glass,3,market,curtain);
            Vector3 h=Vector3.up*(y+stories*rise);
            Panel(a+h,b+h,e+h,f+h,Fade(cladding,.847f),Vector3.up);
            if(cut>0)Panel(b+h,c+h,e+h,e+h,Fade(cladding,.847f),Vector3.up);
            if(y>.17f)
            {
                h=Vector3.up*y;
                Panel(a+h,b+h,e+h,f+h,Granite,Vector3.down);
                if(cut>0)Panel(b+h,c+h,e+h,e+h,Granite,Vector3.down);
            }
        }

        void Porch(float x,float y,float face,float width,float reach,int accent,bool stone=false)
        {
            float length=Mathf.Min(width*.5f,2.8f);
            float z=face-.05f;
            Box(x,y,z-.034f,length*1.72f,2.52f,.125f,Slate);
            if(medium)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    float centre=x+j*length*.395f;
                    Box(centre,y+.091f,z-.107f,length*.742f,2.294f,.063f,DeepGlass,0,Pane(j<0?5:6,true));
                    if(!near)continue;
                    Box(x+j*.121f,y+.825f,z-.179f,.044f,.648f,.069f,Brass);
                    Box(x+j*(length-.15f),y,z-reach*.717f,.164f,2.81f,.164f,stone?Cream:Slate);
                }
            }
            Box(x,y+2.67f,z-.37f*reach,length*2,.153f,reach,accent);
            if(near)
            {
                Box(x,y+2.618f,z-.826f*reach,length*1.84f,.047f,.085f,Amber,0,NightAccent);
                Box(x,y+.01f,z-.43f*reach,length*1.98f,.071f,.82f*reach,Granite);
                Box(x,y+.065f,z-.258f*reach,length*1.94f,.065f,.54f*reach,Coping);
                for(int j=-2;j<=2;j++)
                    Box(x+j*length*.298f,y+2.867f,z-.07f,length*.193f,.247f,.112f,j==0?accent:SteelLight);
            }
        }

        // Branches grow from actual raised troughs, so they do not hang
        // under the slab or run into the street on a narrow parcel.
        void Planter(float x,float y,float z,float radius,float h,int key)
        {
            int green=(key%3) switch {0=>Spruce,1=>Moss,_=>Lime};
            if(!medium)
            {
                Box(x,y,z,radius*1.59f,h*.78f,radius*1.61f,green);
                return;
            }
            Box(x,y,z,radius*1.664f,h*.209f,radius*1.67f,Coping,0x614736);
            Box(x,y+h*.172f,z,.108f,h*.451f,.108f,0x624636);
            Drum(x,y+h*.379f,z,radius*.986f,h*.584f,radius*.441f,green,6);
            if(near)
            {
                Drum(x+radius*.459f,y+h*.294f,z+radius*.365f,radius*.451f,h*.413f,radius*.204f,
                    Fade(green,1.119f),5);
                Drum(x-radius*.32f,y+h*.676f,z,radius*.481f,h*.327f,0,Fade(green,1.12f),6);
            }
        }

        void Machinery(float x,float y,float z,float width,float depth,float h,int color)
        {
            Box(x,y,z,width,h,depth,color,Granite);
            Box(x,y+h,z,width+.157f,.17f,depth+.16f,SteelLight);
            if(!medium)return;
            int n=Mathf.Clamp(Mathf.FloorToInt(width/1.6f),1,4);
            for(int i=0;i<n;i++)
            {
                float u=x+width*((i+.5f)/n-.5f);
                float r=Mathf.Min(.503f,Mathf.Min(width/n,depth)*.348f);
                Drum(u,y+h+.17f,z,r,.126f,r,Slate);
                if(near)
                {
                    for(int j=0;j<3;j++)Box(u,y+.29f*h+j*h*.146f,z-.5f*depth-.031f,
                        .74f*width/n,h*.062f,.065f,Slate);
                    for(int j=0;j<4;j++)
                    {
                        var hub=new Vector3(u,y+h+.317f,z);
                        Beam(hub,hub+Ring(j*.5f*Mathf.PI,r*.737f,0,r*.737f),.113f,Steel);
                    }
                }
            }
        }

        void Plaza(float width,float depth,int color=Granite)
        {
            float front=-d*.5f,face=-depth*.5f;
            float setback=face-front;
            for(int i=0;i<3;i++)
            {
                float distance=setback*(.62f-i*.187f);
                Box(0,.098f+i*.098f,face-distance*.5f,width*.59f,.095f,distance,Coping);
            }
            // A central barrier-free ramp and a clear strip to the door.
            var left=new Vector3(-.954f,.106f,front+.04f);
            var right=new Vector3(.954f,.106f,front+.04f);
            var rise=new Vector3(0,.307f,face-front-.06f);
            Panel(left,right,right+rise,left+rise,color,Vector3.up);
            if(!medium)return;
            float r=Mathf.Min(.746f,setback*.358f);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*(width*.421f);
                float z=face-setback*.5f;
                Planter(x,.098f,z,r,2.512f,variant+side+2);
                if(near)
                {
                    float bench=x-side*1.942f;
                    Box(bench,.128f,z,1.844f,.32f,.41f,Granite);
                    for(int j=0;j<3;j++)Box(bench,.444f,z-.19f+.19f*j,1.926f,.056f,.166f,0x996443);
                    Box(x+side*1.217f,.098f,z,.091f,2.872f,.091f,Slate);
                    Box(x+side*1.217f,2.97f,z,.393f,.272f,.393f,Ice,0,NightAccent);
                }
            }
        }
    }
}
