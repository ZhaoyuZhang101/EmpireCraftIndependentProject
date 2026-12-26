using UnityEngine;
using Style=Orbis.Flat.CityModernModels.ModernStyle;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        // A constrained commercial plot retains its street wall and the
        // original three-storey cornice. New floors step back above it.
        // All dimensions include the shopfront, plaque and roof equipment.
        void ShopHouse()
        {
            bool folded=spec.Landmark==CityLandmarkKind.CornerScreen;
            float width=w-.892f,depth=d-1.559f,front=-.5f*depth,side=.5f*width;
            float bevel=folded?Mathf.Min(width,depth)*.251f:0;
            float centre=-bevel*.5f;
            float opening=width-bevel;
            const float ground=.148f;
            float shop=3.674f+Profile*.087f,domestic=3.127f+Rhythm*.115f;
            int plaster=spec.Style switch
            {
                Style.Earth=>variant%2==0?0xd2b688:0xc3976a,
                Style.East=>variant%2==0?0xe8dfcc:0xd2c5af,
                Style.South=>variant%2==0?0xc68a58:0xb9714f,
                _=>brick[variant%6]
            };
            int trim=spec.Style==Style.East?Slate:Marble;
            plaster=Tint(plaster,local.Paint.wall,121);
            trim=Tint(trim,local.Paint.trim,100);
            Box(0,.091f,0,width+.484f,.057f,depth+.575f,Granite);
            Wing(0,ground,0,width,depth,1,shop,plaster,Glass,false,true,bevel);
            float entry=centre-opening*.191f;
            Box(entry,ground,front-.178f,1.562f,2.321f,.137f,Slate);
            Box(entry,ground+.081f,front-.257f,1.339f,2.174f,.071f,DeepGlass,0,Pane(32,true));
            Box(entry,ground,front-.414f,1.818f,.113f,.536f,Marble);
            Box(entry,ground+.112f,front-.317f,1.694f,.092f,.386f,Coping);
            if(medium)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    Box(entry+j*.064f,ground+.876f,front-.331f,.038f,.621f,.034f,Brass);
                    Box(centre+j*(opening*.5f-.156f),ground,front-.097f,.228f,3.416f,.223f,trim);
                }
                Box(entry,ground+.216f,front-.305f,.039f,2.169f,.042f,SteelLight);
            }
            if(folded)
            {
                // A fascia over the doors wraps the splayed corner. The
                // dwellings above retain their windows, even on a 6 m lot.
                float length=Mathf.Min(opening*.519f,2.311f);
                float top=ground+shop-.339f;
                float y=top-1.126f;
                var a=new Vector3(side-bevel-length,y,front-.253f);
                var b=new Vector3(side-bevel+.049f,y,a.z);
                var c=new Vector3(side+.253f,y,front+bevel-.049f);
                var e=new Vector3(c.x,y,Mathf.Min(-front-.13f,front+bevel+length));
                float ab=Vector3.Distance(a,b),bc=Vector3.Distance(b,c),ce=Vector3.Distance(c,e);
                float total=ab+bc+ce;
                void Screen(Vector3 p,Vector3 q,float u,float v)
                {
                    var rise=Vector3.up*(top-y);
                    var outward=Vector3.Cross(Vector3.up,q-p).normalized;
                    Panel(p,p+rise,q+rise,q,DeepGlass,outward,MediaWall,u,v);
                    Beam(p,q,.101f,Slate);
                    Beam(p+rise,q+rise,.113f,Steel);
                }
                Screen(a,b,0,ab/total);
                Screen(b,c,ab/total,(ab+bc)/total);
                Screen(c,e,(ab+bc)/total,1);
            }
            else
            {
                float length=Mathf.Min(opening*.761f,4.711f);
                Box(centre,2.639f,front-.284f,length,.143f,.757f,Accent,Fade(Accent,1.13f));
                Box(centre,2.523f,front-.624f,length,.177f,.071f,Accent);
                Box(centre,2.887f,front-.114f,length*.836f,.513f,.117f,Slate);
                if(medium)for(int j=-3;j<=3;j++)
                    Box(centre+j*length*.088f,3.012f,front-.185f,length*.051f,.239f,.037f,j==0?Amber:Cream,0,NightAccent);
            }
            float at=ground+shop;
            Wing(0,at,0,width,depth,2,domestic,plaster,glazing[variant%6],false,false,bevel);
            if(!folded)StairHall(-side,-1,at,0,depth,2,domestic,trim);
            for(int floor=0;floor<=2;floor++)
            {
                float y=at+floor*domestic-.183f;
                Box(centre,y,front-.096f,opening+.211f,.169f,.276f,trim);
                Box(side+.077f,y,bevel*.5f,.259f,.171f,depth-bevel+.202f,trim);
                if(folded)
                    Beam(new Vector3(side-bevel,y+.086f,front-.077f),
                        new Vector3(side+.077f,y+.086f,front+bevel),.212f,trim);
                if(!medium || floor>=2)continue;
                float reach=Mathf.Min(.429f*opening,1.63f+.13f*local.Divisions);
                Box(centre,y+.328f,front-.224f,reach*1.81f,.127f,.489f,Granite);
                Box(centre,y+1.059f,front-.436f,reach*1.81f,.052f,.055f,Ink);
                for(int j=-2;j<=2;j++)
                    Box(centre+reach*.414f*j,y+.442f,front-.434f,.044f,.631f,.044f,Ink);
                if(near)Planter(centre+reach*.521f,y+.458f,front-.24f,.198f,.518f,variant+floor);
            }
            at+=2*domestic;
            float topWidth=width-.893f+Rhythm*.237f+.34f*(local.Opening-1);
            float topDepth=depth-.923f-Profile*.161f-.54f*local.Overhang;
            int upper=floors-3;
            Box(0,at-.092f,0,width+.137f,.13f,depth+.129f,Coping);
            Wing(0,at+.036f,.064f,topWidth,topDepth,upper,3.004f,SteelLight,Glass,true);
            if(medium)
            {
                for(int k=-1;k<=1;k++)
                    Planter(k*topWidth*.311f,at+.039f,front+.247f,.211f,.993f,variant+3+k);
                for(int i=0;i<upper;i++)
                    Box(0,at+i*3.004f,front+.661f,topWidth,.118f,.107f,Steel);
            }
            float roof=at+.04f+upper*3.004f;
            Machinery(.181f*topWidth,roof,.119f*topDepth,topWidth*.411f,topDepth*.373f,1.063f,Granite);
            Box(0,roof,-.5f*topDepth,topWidth,.306f,.151f,Coping);
            Box(0,roof,.5f*topDepth+.067f,topWidth,.296f,.145f,Coping);
            if(!medium)return;
            for(int j=-1;j<=1;j++)Planter(-topWidth*.339f,roof,j*topDepth*.236f,.337f,.849f+j*.188f,j+5);
            if(near)
            {
                float x=.096f*topWidth;
                for(int j=-1;j<=1;j++)
                    Box(x+j*topWidth*.146f,roof+.094f,-topDepth*.29f,topWidth*.129f,.143f,topDepth*.173f,DeepGlass);
            }
        }
    }
}
