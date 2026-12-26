using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        void Deco()
        {
            float width=w*.847f,depth=d*.819f;
            int stone=variant%2==0?0xd9c5a0:0xd3c7b4;
            float y=.397f;
            Plaza(width,depth);
            Wing(0,y,0,width,depth,1,4.815f,Granite,DeepGlass,false,true);
            Porch(0,y,-depth*.5f,5.9f,1.642f,Gold,true);
            for(int i=-1;i<=1;i+=2)
            for(int j=0;j<3;j++)
            {
                float x=i*(2.977f+j*.475f);
                float h=6.701f-j*.82f;
                Box(x,y,-depth*.5f-.18f+j*.043f,.399f,h,.72f,stone);
                if(medium)Box(x,y+.75f,-depth*.5f-.542f+j*.043f,.151f,h-.955f,.058f,
                    Brass,0,NightAccent);
            }
            y+=4.815f;
            int remaining=floors-1;
            // The stepped coursing, fins and crown all meet actual floor slabs.
            for(int tier=0;tier<4;tier++)
            {
                int count=Mathf.Min(remaining-3+tier,tier switch
                {
                    0=>Mathf.Max(2,floors/7),
                    1=>Mathf.Max(2,floors/6),
                    2=>Mathf.Max(3,floors/2),
                    _=>remaining
                });
                remaining-=count;
                float ww=width*(1-tier*(.147f+Profile*.012f)),dd=depth*(1-tier*(.156f+Rhythm*.011f));
                float height=3.714f*count;
                Wing(0,y,0,ww,dd,count,3.714f,stone,Night);
                int columns=medium?Mathf.Max(2,Mathf.RoundToInt(ww/3.596f)):2;
                for(int k=0;k<=columns;k++)
                {
                    float s=(float)k/columns;
                    float length=height+.54f+.753f*(1-Mathf.Abs(s-.5f)*2);
                    for(int j=-1;j<=1;j+=2)
                    {
                        float x=ww*(s-.5f)*.997f,z=dd*(s-.5f)*.997f;
                        Box(x,y,j*dd*.503f,.344f,length,.645f,Cream);
                        Box(j*ww*.502f,y,z,.641f,length,.377f,Cream);
                        if(medium && k>0 && k<columns)
                        {
                            Box(x,y,j*(dd*.503f+.33f),.092f,length-.046f,.051f,Gold);
                            Box(j*(ww*.502f+.322f),y,z,.057f,length-.046f,.102f,Gold);
                        }
                    }
                }
                y+=height;
                Box(0,y-.328f,0,ww+.771f,.264f,dd+.724f,Coping);
                if(medium)Box(0,y-.163f,0,ww+.813f,.098f,dd+.771f,Brass,0,NightAccent);
            }
            // A four-sided bronze crown over the service penthouse.
            for(int j=0;j<5;j++)
            {
                float size=(.416f-j*.064f)*Mathf.Min(width,depth);
                Box(0,y+j*1.139f,0,size,1.141f,size,j%2==0?Copper:Gold);
                if(medium)
                {
                    Box(0,y+j*1.139f+.846f,0,size+.138f,.112f,size+.141f,Brass,0,NightAccent);
                    for(int i=-1;i<=1;i+=2)
                        Box(i*(size*.5f-.179f),y+j*1.139f,0,.173f,1.561f,size+.05f,Cream);
                }
            }
            y+=5.691f;
            Drum(0,y,0,1.004f,5.283f,.243f,Copper,8);
            Drum(0,y+5.28f,0,.249f,4.962f,.076f,Brass,8);
        }

        internal static float HelixRadius(float radius,float t,float phase)=>
            radius*(.947f-.052f*t-.148f*Mathf.Sin(t*Mathf.PI))*(.901f+.112f*Mathf.Cos(4*phase));
        internal static float HelixSweep(int variant)=>(variant%2==0?1:-1)*
            (variant<12?1.768f:1.17f+((variant-12)%5)*.307f);

        void Helix()
        {
            float baseWidth=w*.884f,baseDepth=d*.836f;
            Plaza(baseWidth,baseDepth);
            Wing(0,.397f,0,baseWidth,baseDepth,1,5.03f,Slate,Glass,true,true);
            Porch(0,.397f,-baseDepth*.5f,5.28f,1.895f,SteelLight);
            int stories=floors-1;
            int sides=medium?24:12;
            const float level=3.923f;
            const float podium=5.427f;
            float radius=Mathf.Min(w,d)*.436f;
            float sweep=HelixSweep(variant);
            Vector3 VertexAt(float storey,float k,float offset=0)
            {
                float t=storey/stories,phase=k*Tau/sides;
                float r=HelixRadius(radius,t,phase);
                return Ring(phase+t*sweep,r+offset,podium+level*storey,r+offset);
            }
            for(int j=0;j<stories;j++)
            for(int k=0;k<sides;k++)
            {
                var a=VertexAt(j,k);var b=VertexAt(j,k+1);
                var c=VertexAt(j+1,k);var e=VertexAt(j+1,k+1);
                var n=new Vector3(a.x,0,a.z);
                int paint=(k%6) switch { 0 or 5=>DeepGlass,1 or 4=>Glass,_=>LightGlass };
                float fraction=near?.914f:.937f;
                var l=Vector3.Lerp(a,c,fraction);var r=Vector3.Lerp(b,e,fraction);
                Panel(a,l,r,b,paint,n,Pane(k*5+j*13));
                Panel(l,c,e,r,(j%9==0?SteelLight:Slate),n);
                if(near && k%2==0)
                    Beam(a,c,.067f,Steel);
                // Two opposing helices link floor edges at real structural
                // joints. Split the ribs at every floor to follow the curve.
                float crossing=medium?.667f:.3335f;
                if(k%(medium?4:2)!=0)continue;
                for(int side=-1;side<=1;side+=2)
                {
                    float u=k+side*crossing*j;
                    var v1=VertexAt(j,u,.11f);
                    var v2=VertexAt(j+1,u+side*crossing,.11f);
                    int metal=side<0?SteelLight:Cream;
                    if(near)Beam(v1,v2,.234f,metal);
                    else
                    {
                        var flat=Vector3.Cross(n,v2-v1).normalized*.171f;
                        Panel(v1-flat,v2-flat,v2+flat,v1+flat,metal,n);
                    }
                    if(near && j%6==0)
                        Box(v1.x,v1.y-.187f,v1.z,.385f,.402f,.343f,Steel);
                }
            }
            float y=podium+level*stories;
            for(int j=0;j<sides;j++)
            {
                var a=VertexAt(stories,j);var b=VertexAt(stories,j+1);
                var centre=Vector3.up*y;
                Panel(a,b,centre,centre,Steel,Vector3.up);
                float frequency=variant<12?1:1+(variant-12)/5;
                var t=a+Vector3.up*(2.139f+1.324f*Mathf.Sin(j*frequency*Tau/sides));
                var r=b+Vector3.up*(2.139f+1.324f*Mathf.Sin((j+1)*frequency*Tau/sides));
                Panel(a,t,r,b,Glass,a-centre);
                Beam(t,r,.16f,Ice,NightAccent);
            }
            Machinery(0,y,0,radius*.828f,radius*.705f,2.97f,Steel);
            Drum(0,y+3.114f,0,.237f,2.381f,.1f,SteelLight);
        }

        void Twins()
        {
            float width=w*.907f,depth=d*.835f;
            Plaza(width,depth);
            Wing(0,.397f,0,width,depth,2,4.081f,SteelLight,Glass,false,true);
            Porch(0,.397f,-depth*.5f,6,1.699f,Slate);
            const float y=8.559f,rise=3.805f;
            float span=width*(.305f+Profile*.018f),centre=width*.283f;
            int shorter=floors-2-Mathf.Max(1,floors/10);
            int linked=Mathf.Min(shorter-3,(int)(floors*(.614f+Rhythm*.092f)));
            for(int i=-1;i<=1;i+=2)
            {
                float x=centre*i,z=depth*i*.057f;
                int n=i<0?floors-2:shorter;
                float top=y+n*rise;
                Wing(x,y,z,span,depth*.731f,n,rise,Steel,i<0?Glass:DeepGlass,true);
                for(int j=-1;j<=1;j+=2)
                {
                    float px=x+j*span*.481f;
                    for(int side=-1;side<=1;side+=2)
                        Box(px,y,z+side*depth*.338f,.561f,n*rise+1.364f,depth*.116f,Marble);
                    Box(x+j*span*.512f,y,z,.393f,n*rise+1.364f,depth*.124f,Marble);
                    if(medium)
                    {
                        Box(px,y,z-depth*.402f,.174f,n*rise+1.371f,.113f,Ice,0,NightAccent);
                        for(int k=1;k<5;k++)
                        {
                            float line=(k-2.5f)*depth*.116f;
                            Box(x+j*span*.502f,y,z+line,.282f,n*rise,.182f,SteelLight);
                        }
                    }
                }
                Box(x,top,z,span,.67f,depth*.735f,Granite);
                Machinery(x,top+.665f,z,span*.776f,depth*.377f,2.314f,Steel);
            }
            float foot=y+linked*rise,halfGap=centre-span*.5f+.071f;
            float bridge=depth*(.366f+Rhythm*.057f);
            Box(0,foot-.517f,0,halfGap*2,.527f,bridge+.318f,Slate);
            Wing(0,foot,0,halfGap*2,bridge,2,rise,SteelLight,LightGlass,true);
            float roof=foot+2*rise;
            Box(0,roof,0,halfGap*2,.372f,bridge+.311f,Slate,Moss);
            for(int side=-1;side<=1;side+=2)
            {
                float z=side*(bridge*.5f+.132f);
                for(int i=0;i<4;i++)
                {
                    float x=-halfGap+2*halfGap*i*.25f;
                    var a=new Vector3(x,foot+(i%2)*rise*2,z);
                    var b=new Vector3(x+.5f*halfGap,roof-(i%2)*rise*2,z);
                    Beam(a,b,.235f,Marble);
                }
                Beam(new Vector3(-halfGap,foot,z),new Vector3(halfGap,foot,z),.142f,Ice,NightAccent);
                if(medium)
                {
                    for(int i=0;i<4;i++)
                        Planter(halfGap*(i*.5f-.75f),roof+.38f,side*bridge*.336f,.553f,1.725f,i+4);
                }
            }
        }

        void Forest()
        {
            float width=w*.839f,depth=d*.822f;
            Plaza(width,depth);
            Wing(0,.397f,0,width,depth,1,4.204f,Granite,DeepGlass,false,true);
            Porch(0,.397f,-depth*.5f,4.83f,1.285f,Copper);
            float rise=3.541f,baseY=4.601f;
            Wing(0,baseY,0,w*.573f,d*.566f,floors-1,rise,Coping,Glass,true);
            for(int i=0;i<floors;i++)
            {
                float y=baseY+i*rise;
                float xShift=((i+variant)%3-1)*(.024f+Profile*.008f)*w;
                float zShift=((i+variant*2)%3-1)*(.024f+Rhythm*.007f)*d;
                float ww=w*(i%2==0?.856f:.894f),dd=d*(i%2==0?.907f:.841f);
                Box(xShift,y-.249f,zShift,ww,.271f,dd,Cream,Coping);
                for(int j=-1;j<=1;j+=2)
                {
                    float x=xShift+j*(ww*.5f-.834f),z=zShift+j*(dd*.5f-.869f);
                    int phase=i*3+j+variant+3;
                    int n=medium?3:2;
                    for(int k=0;k<n;k++)
                    {
                        float row=(k+.5f)/n-.5f;
                        int key=phase+k;
                        float h=1.144f+.761f*(key%3);
                        Planter(xShift+row*ww,y+.018f,z,.937f,h+.228f,key);
                        Planter(x,y+.018f,zShift+row*dd*.738f,.889f,3.427f-.725f*h,key+1);
                    }
                    if(medium)
                    {
                        Box(xShift,y+.184f,z,ww*.99f,.43f,.708f,SteelLight);
                        Box(x,y+.189f,zShift,.756f,.429f,dd*.834f,SteelLight);
                        Box(xShift,y+.584f,z,ww*.956f,.292f,1.167f,i%2==0?Moss:Spruce);
                        Box(x,y+.593f,zShift,1.038f,.283f,dd*.785f,i%2==0?Spruce:Moss);
                        if(near)for(int k=0;k<4;k++)
                        {
                            float t=(k-1.5f)*.243f;
                            if((i+k+j+1)%3==0)continue;
                            float h=.73f+((k*13+i)%5)*.323f;
                            Box(xShift+t*ww,y+.791f-h,zShift+j*(dd*.5f+.079f),.823f,h,.27f,
                                k%2==0?Moss:Spruce);
                        }
                        Box(xShift,y+.941f,zShift+j*(dd*.5f-.169f),ww-.23f,.089f,.121f,Granite);
                        Box(xShift+j*(ww*.5f-.158f),y+.944f,zShift,.114f,.086f,dd-.234f,Granite);
                    }
                    if(near)for(int p=0;p<5;p++)
                    {
                        float t=p/4f-.5f;
                        Box(xShift+t*(ww-.263f),y,zShift+j*(dd*.5f-.177f),.052f,.922f,.061f,Steel);
                        Box(xShift+j*(ww*.5f-.165f),y,zShift+t*(dd-.27f),.064f,.934f,.063f,Steel);
                    }
                }
            }
            Machinery(0,baseY+rise*(floors-1)+.031f,0,w*.294f,d*.286f,2.074f,Coping);
        }

        void Observatory()
        {
            float radius=Mathf.Min(w,d)*.435f;
            float depth=radius*1.634f;
            Plaza(radius*1.778f,depth);
            Wing(0,.397f,0,radius*1.778f,depth,1,4.848f,Steel,DeepGlass,true,true);
            Porch(0,.397f,-depth*.5f,4.829f,1.291f,Granite);
            float podium=5.245f;
            float head=Mathf.Clamp(43.23f+radius*2.43f,59,91);
            Drum(0,podium,0,radius*.326f,head-podium,radius*.159f,Coping,medium?16:8);
            // Concrete tripod, tapered lift shaft and the steel evacuation stair.
            for(int k=0;k<3;k++)
            {
                float angle=(k+.325f+Rhythm*.09f)*Tau/3;
                var a=Ring(angle,radius*.748f,podium,radius*.748f);
                var b=Ring(angle,radius*.203f,head-8.472f,radius*.203f);
                Beam(a,b,1.773f,Marble);
                Beam(a+Ring(angle,1.01f,0,1.01f),b+Ring(angle,.95f,0,.95f),.241f,
                    k==1?Glass:Copper,NightAccent);
            }
            Drum(0,head-8.643f,0,radius*.32f,6.877f,radius*.809f,Steel,medium?24:12);
            Drum(0,head-1.81f,0,radius*.801f,1.837f,radius*.937f,Marble,medium?24:12);
            Drum(0,head,0,radius*.942f,4.247f,radius,DeepGlass,medium?32:16,Pane(56,true));
            Drum(0,head+4.24f,0,radius,1.051f,radius*.942f,SteelLight,medium?32:16);
            Drum(0,head+5.26f,0,radius*.934f,3.66f,radius*.907f,Glass,medium?32:16,Pane(197,true));
            Drum(0,head+8.902f,0,radius*.962f,.364f,radius*.957f,Ice,medium?32:16,NightAccent);
            Drum(0,head+9.246f,0,radius*.965f,3.211f,radius*(.262f+.049f*Profile),SteelLight,medium?32:16);
            if(medium)for(int k=0;k<24;k++)
            {
                float angle=k*Tau/24;
                var a=Ring(angle,.945f*radius,head,.945f*radius);
                var b=Ring(angle,radius,head+4.291f,radius);
                Beam(a,b,.144f,SteelLight);
            }
            float y=head+12.431f;
            for(int j=0;j<9;j++)
            {
                float r=(9-j)*.079f+.124f;
                Drum(0,y+3.482f*j,0,r,3.482f,r-.069f,j%2==0?Vermilion:Foam);
                if(j<4)
                {
                    Drum(0,y+3.482f*j,0,r+.789f,.162f,r+.789f,Slate);
                    if(near)for(int i=0;i<6;i++)
                    {
                        var p=Ring(Tau*i/6,r+.597f,y+j*3.482f+.166f,r+.597f);
                        Box(p.x,p.y,p.z,.292f,1.329f,.299f,SteelLight);
                    }
                }
            }
        }
    }
}
