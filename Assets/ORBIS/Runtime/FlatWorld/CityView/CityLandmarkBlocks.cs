using UnityEngine;
using Style=Orbis.Flat.CityModernModels.ModernStyle;

namespace Orbis.Flat
{
    internal sealed partial class CityLandmarkGeometry
    {
        void Ordinary()
        {
            bool high=spec.Kind==CityBuildingKind.Highrise;
            bool slab=spec.Kind==CityBuildingKind.Slab;
            float thickness=high?3.72f:slab?2.974f:3.159f;
            float rise=thickness+(variant%4)*.047f+Rhythm*.042f;
            float width=w-2.31f,depth=d-2.868f;
            float baseHeight=(high?4.113f:3.423f)+.087f*(variant%5)+Profile*.076f;
            bool arcade=variant%3==0 || high;
            bool corner=spec.Corner>0 && !high;
            float bevel=corner?Mathf.Min(3.334f,Mathf.Min(width,depth)*.251f):0;
            int body=spec.Industrial ? brick[variant%6]:wallTones[variant%6];
            if (!spec.Industrial && spec.Style is Style.South or Style.Earth)body=Fade(body,.993f);
            if(spec.Style==Style.Earth && !high && variant%3==1)body=brick[(variant+1)%6];
            int glass=glazing[(variant+1)%6],trim=variant%2==0?Cream:SteelLight;
            body=Tint(body,local.Paint.wall,spec.Industrial?59:119);
            trim=Tint(trim,local.Paint.baseStone,91);
            bool curtain=high || !spec.Industrial && variant%6==4;
            float ground=.102f;
            Wing(0,ground,0,width,depth,1,baseHeight,arcade?Slate:Fade(body,.817f),glass,false,true,bevel);
            if(spec.Metro)MetroExit(corner?-width*.157f:0,ground,-depth*.5f,Mathf.Min(4.95f,width*.482f));
            else Porch(corner?-width*.157f:0,ground,-depth*.5f,Mathf.Min(5.298f,width*.488f),
                1.235f,Accent,arcade);
            if(arcade && medium && width>10)
            {
                int n=Mathf.FloorToInt((width-bevel)/3.393f);
                for(int i=0;i<=n;i++)
                {
                    float x=-.5f*width+.263f+i*(width-bevel-.526f)/n;
                    if(Mathf.Abs(x+(corner?width*.157f:0))<2.81f)continue;
                    Box(x,ground,-depth*.5f-.772f,.256f,baseHeight-.07f,.259f,trim);
                    if(near)
                    {
                        Box(x,ground,-depth*.5f-.772f,.409f,.289f,.409f,Granite);
                        Box(x,ground+baseHeight-.392f,-depth*.5f-.772f,.444f,.216f,.427f,Coping);
                    }
                }
                Box(-bevel*.5f,ground+baseHeight-.163f,-depth*.5f-.537f,width-bevel,.157f,1.104f,trim);
            }
            float y=ground+baseHeight;
            if(high)
            {
                TowerBlock(width,depth,y,rise,body,glass);
                return;
            }
            if(ResidentialCourt(width,depth,y,rise,body,glass,trim))return;
            int penthouse=floors>=5 && variant%4==1 && !corner ? 1:0;
            int levels=Mathf.Max(0,floors-1-penthouse);
            Wing(0,y,0,width,depth,levels,rise,body,glass,curtain,false,bevel);
            StairHall(-width*.5f,-1,y,0,depth,levels,rise,trim);
            float roof=y+rise*levels;
            if(corner)
            {
                // The public entry is on the diagonal return. Stone jambs
                // and a rounded projecting balcony turn with the crossing.
                float x=width*.5f-bevel*.5f,z=-depth*.5f+bevel*.5f;
                float reach=bevel*.419f;
                var c=new Vector3(x,ground,z);
                var edge=new Vector3(1,0,1).normalized;
                var outwards=new Vector3(1,0,-1).normalized;
                Block(c+outwards*.092f,edge*(reach*.89f),Vector3.up*2.522f,outwards*.066f,
                    DeepGlass,SteelLight,Pane(31,true));
                for(int i=-1;i<=1;i+=2)
                {
                    var a=c+edge*(reach*i);
                    Beam(a,a+Vector3.up*(roof-ground),.263f,trim);
                }
                for(int i=0;i<=levels;i++)
                {
                    float at=y+i*rise;
                    Drum(x,at-.168f,z,reach,.168f,reach,i==levels?Accent:trim,medium?12:6);
                    if(i==levels || !medium)continue;
                    for(int j=0;j<6;j++)
                    {
                        float angle=(j/5f-.5f)*Mathf.PI-.25f*Mathf.PI;
                        var basePoint=new Vector3(x,at,z)+Ring(angle,reach*.879f,0,reach*.879f);
                        Beam(basePoint,basePoint+Vector3.up*.865f,.057f,Slate);
                        if(j==5)continue;
                        var next=new Vector3(x,at+.878f,z)+Ring(angle+.2f*Mathf.PI,reach*.879f,0,reach*.879f);
                        Beam(basePoint+Vector3.up*.878f,next,.073f,Slate);
                    }
                }
            }
            if (medium && width>=9)
            {
                int bays=Mathf.Clamp(Mathf.FloorToInt((width-bevel)/4.41f),1,9);
                float period=(width-bevel)/bays;
                for(int i=0;i<levels;i++)
                {
                    float at=y+i*rise;
                    for(int k=0;k<bays;k++)
                    {
                        int key=k*13+i+variant;
                        if(key%4==0 || spec.Industrial && key%3!=0)continue;
                        float x=-.5f*width+period*(k+.5f);
                        float length=Mathf.Min(period-.422f,3.762f);
                        int side=slab || key%3==1 ? -1:1;
                        Balcony(x,at,depth*.5f*side,length*(1-.058f*Mathf.Abs(Profile)),side,trim,key);
                    }
                }
                if(near && !spec.Industrial)
                {
                    for(int j=-1;j<=1;j+=2)
                    {
                        float x=j*(width*.5f+.083f);
                        Beam(new Vector3(x,.178f,.273f*depth),new Vector3(x,roof,.273f*depth),.097f,Granite);
                    }
                }
            }
            if(penthouse>0)
            {
                width*=.712f+.18f*(local.Opening-1f);
                depth*=.797f-.138f*local.Overhang;
                Wing(0,roof,0,width,depth,1,rise,trim,Glass,true);
                roof+=rise;
            }
            bool pitched=!slab && (spec.Style is Style.West or Style.East) && (variant%4<2 || spec.Industrial);
            if(pitched)
            {
                float top=roof+Mathf.Min(2.688f,depth*.236f)*local.Pitch;
                float ridge=Mathf.Max(.387f,width*.5f-depth*.301f);
                float cut=corner?bevel:0;
                var a=new Vector3(-width*.5f-.159f,roof,-depth*.5f-.159f);
                var b=new Vector3(width*.5f+.159f-cut,roof,a.z);var c=new Vector3(width*.5f+.159f,roof,a.z+cut);
                var e=new Vector3(c.x,roof,-a.z);var f=new Vector3(a.x,roof,-a.z);
                var l=new Vector3(-ridge,top,0);var r=new Vector3(ridge,top,0);
                int col=spec.Style==Style.East?Slate:variant%2==0?Clay:Granite;
                Panel(a,l,r,b,col,Vector3.up);
                if(corner)Panel(b,r,c,c,col,Vector3.up);
                Panel(c,r,e,e,col,Vector3.up);
                Panel(e,r,l,f,col,Vector3.up);
                Panel(f,l,a,a,col,Vector3.up);
                if(medium)Beam(l,r,.182f,Fade(col,1.128f));
                if(near)
                {
                    float x=-.216f*width;
                    Box(x,top-.863f,.664f,.522f,1.35f,.592f,brick[variant%6]);
                    Box(x,top+.457f,.664f,.623f,.117f,.694f,Slate);
                }
            }
            else
            {
                float face=-depth*.5f;
                Box(-bevel*.5f,roof,face,width-bevel,.342f,.225f,trim);
                Box(0,roof,-face,width,.342f,.225f,trim);
                Box(-width*.5f,roof,0,.223f,.342f,depth,trim);
                Box(width*.5f,roof,bevel*.5f,.223f,.342f,depth-bevel,trim);
                if(corner)Beam(new Vector3(width*.5f-bevel,roof+.162f,face),
                    new Vector3(width*.5f,roof+.162f,face+bevel),.284f,trim);
                Machinery(0,roof,.066f*depth,width*.361f,depth*.43f,1.684f,Fade(body,.912f));
                if(variant%2==0 && medium)
                {
                    for(int j=0;j<4;j++)
                        Planter(width*(-.348f+j*.133f),roof,-depth*.359f,.484f,1.157f,j+variant);
                }
                if(!spec.Industrial && medium && width>11)
                {
                    for(int j=0;j<3;j++)
                    {
                        var a=new Vector3(.265f*width,roof+.209f,(j-1.45f)*1.051f);
                        var b=a+Vector3.right*(width*.178f);var r=new Vector3(0,.288f,.944f);
                        Panel(a,b,b+r,a+r,DeepGlass,Vector3.up);
                        if(near)
                        {
                            Beam(a,b,.041f,SteelLight);Beam(a+r,b+r,.041f,SteelLight);
                            Beam(a+r,a+r-Vector3.up*.484f,.073f,Granite);
                        }
                    }
                }
            }
        }

        void Balcony(float x,float y,float face,float length,int side,int trim,int key)
        {
            float front=face+side*.998f;
            Box(x,y-.132f,face+side*.515f,length,.176f,1.059f,trim);
            Box(x,y+.113f,front,length,.638f,.092f,key%3==1?Steel:LightGlass);
            if(!near)return;
            Box(x,y+.813f,front,length+.046f,.084f,.086f,Granite);
            for(int j=-1;j<=1;j+=2)
            {
                Box(x+j*length*.485f,y+.051f,front,.066f,.771f,.068f,Granite);
                Box(x+j*length*.485f,y+.809f,front-.478f*side,.066f,.077f,.979f,Granite);
            }
            if(key%3==2)
            {
                float a=x-length*.236f;
                Box(a,y+.738f,front,.745f,.229f,.324f,Clay);
                Box(a,y+.966f,front,.778f,.137f,.32f,Moss);
            }
        }

        void TowerBlock(float width,float depth,float y,float rise,int wall,int glass)
        {
            int baseCount=floors>=8 ? 2:0;
            int topCount=floors>=10 ? 1+variant%4:0;
            int bodyCount=Mathf.Max(0,floors-baseCount-topCount-1);
            Wing(0,y,0,width,depth,baseCount,rise,wall,glass);
            StairHall(-width*.5f,-1,y,0,depth,baseCount,rise,wall);
            y+=rise*baseCount;
            int plan=WingPlan;
            width*=(plan==4?.89f:plan==2?.756f:.787f)+(variant%4)*.023f+.22f*(local.Opening-1);
            depth*=.788f+(variant%3)*.062f-.122f*local.Overhang;
            if(bodyCount>=11 && width>=8 && depth>=7 && (plan==1 || plan==3 || plan==4))
            {
                // Step back along the long axis, the avenue or both. Split
                // the shaft, so the planted terrace is a real exposed slab.
                int lower=bodyCount*(plan==1?2:plan==3?3:4)/6;
                Wing(0,y,0,width,depth,lower,rise,wall,glass,plan==3);
                TowerEnvelope(width,depth,y,rise,lower,wall);
                if(variant%4!=3 || spec.Industrial)
                    StairHall(-width*.5f,-1,y,0,depth,lower,rise,wall);
                bodyCount-=lower;
                y+=lower*rise;
                Box(0,y-.17f,0,width+.62f,.306f,depth+.59f,wall,SteelLight);
                if(!spec.Industrial)
                {
                    if(plan!=3)
                        for(int j=-1;j<=1;j+=2)
                            Box(j*.455f*width,y+.126f,0,.094f*width,.642f,.894f*depth,Spruce,Moss);
                    if(plan!=1)
                        for(int j=-1;j<=1;j+=2)
                            Box(0,y+.141f,j*.456f*depth,width*.781f,.631f,.091f*depth,Spruce,Lime);
                }
                width*=plan==3?.926f:plan==4?.702f:.751f;
                depth*=plan==1?.926f:plan==4?.738f:.663f;
            }
            Wing(0,y,0,width,depth,bodyCount,rise,variant%2==1?Steel:Slate,glass,true);
            TowerEnvelope(width,depth,y,rise,bodyCount,wall);
            if(variant%4!=3 || spec.Industrial)
                StairHall(-width*.5f,-1,y,0,depth,bodyCount,rise,wall);
            float crown=y+rise*bodyCount;
            for(int i=-1;i<=1;i+=2)
            for(int j=-1;j<=1;j+=2)
            {
                Box(i*width*.495f,y,j*depth*.494f,.472f,crown-y+.216f,.484f,wall);
                if(near && j==-1)
                {
                    for(int post=1;post<=2;post++)
                        Box(i*width*(.5f-.121f*post),y,j*depth*.5f,.154f,crown-y,.32f,SteelLight);
                }
            }
            if(bodyCount>10)
            {
                float band=y+rise*(bodyCount/2);
                Box(0,band-.177f,0,width+.482f,.337f,depth+.463f,Coping);
            }
            float x=width*(.744f+.073f*local.Pitch),z=depth*(.818f-.112f*local.Overhang);
            Wing(0,crown,0,x,z,topCount,rise,Steel,DeepGlass,true);
            crown+=rise*topCount;
            Box(0,crown,0,x+.356f,.54f,z+.356f,wall);
            if(!spec.Industrial && x>=5.2f && z>=4.7f)
                CommunalRoof(0,crown+.54f,0,x,z,Steel,CrownPlan);
            else Machinery(0,crown+.54f,0,x*.624f,z*.647f,2.614f,Granite);
            if(CrownPlan==1)
            {
                float at=-x*.425f;
                Drum(at,crown+.507f,0,.314f,5.681f,.149f,SteelLight);
                Drum(at,crown+6.187f,0,.154f,1.264f,.056f,Slate);
            }
            else if(CrownPlan==3 && x>5)
            {
                for(int sign=-1;sign<=1;sign+=2)
                {
                    float xx=x*.471f*sign;
                    Box(xx,crown+.54f,0,.277f,3.683f,z,wall);
                    Box(xx,crown+4.21f,0,.304f,.32f,z+.23f,SteelLight);
                }
                Box(0,crown+4.19f,z*.288f,x,.313f,.298f,Accent);
            }
        }
    }
}
