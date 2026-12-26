using UnityEngine;
using Culture = Orbis.Flat.TownArchitecture.CultureStyle;
using Screen = Orbis.Flat.ResidentialStyle.Screen;

namespace Orbis.Flat
{
    internal static partial class CityStreetHouses
    {
        sealed partial class House
        {
            readonly ResidentialStyle local;

            static Color32 Mix(int wall,uint local,float weight)=>
                Color32.Lerp(C(wall),C((int)local),weight);

            // The upper relief is above the lintels, shop cloth and window
            // boxes. Only the street face carries individual carved pieces.
            void LocalCornice()
            {
                bool framed=local.Windows is Screen.Slat or Screen.Beam or Screen.Carved or Screen.Lattice;
                var material=framed?wood:trim;
                var w=Side(0);
                float throwZ=Mathf.Min(.275f,.36f*local.Overhang);
                float lip=throwZ+.091f;
                int modules=local.Divisions+1+(joinery%3);
                float spacing=(w.width-.36f)/modules;
                float baseY=eave-.226f;
                Block(w.P(0,baseY,.037f),w.width+.178f,.127f,.18f+throwZ,material,trim,true);
                if(!detail)return;
                for(int j=0;j<=modules;j++)
                {
                    float x=(j-modules*.5f)*spacing;
                    if(framed || era==1)
                    {
                        Block(w.P(x,baseY-.093f,.087f),.126f,.102f,lip+.132f,wood,wood,true);
                        if(era>1 && (east || local.Windows==Screen.Carved))
                            Block(w.P(x,baseY-.047f,.122f),.244f,.087f,lip+.163f,accent,trim);
                    }
                    else if(era==5)
                        Block(w.P(x,baseY+.036f,lip),.105f,.065f,.121f,wood,trim);
                    else
                    {
                        float span=spacing*.21f;
                        Brace(w,x-span,baseY+.068f,x,baseY+.014f,.063f,lip+.006f,accent);
                        Brace(w,x+span,baseY+.068f,x,baseY+.014f,.063f,lip+.006f,accent);
                    }
                }
                if(era>=2 && local.Family is Culture.Xizang or Culture.Aztec or Culture.Persepolis)
                    for(int i=0;i<4;i++)
                        Panel(Side(i),0,eave-.098f,Side(i).width+.018f,.135f,.092f,accent);
            }

            // The original glass and its lighting key survive behind each
            // screen. Individual slats are omitted on the district model.
            void LocalWindow(Wall wall,float u,float y,float width,float height,float pitch)
            {
                float edge=width*.5f;
                float top=y+height;
                float projection=.156f+local.Overhang*.133f;
                float beam=Mathf.Min(.13f,(pitch-width)*.18f);
                int divisions=local.Divisions+(joinery==2?1:0);
                var frame=era==5?Tone(wood,1.18f):wood;
                if(era==1)
                {
                    if(detail)
                    {
                        Block(wall.P(u,top+.066f,.105f),width+.348f,.091f,.24f,wood,wood);
                        for(int i=1;i<divisions;i++)
                            Panel(wall,u+width*(i/(float)divisions-.5f),y+.011f,.054f,height,.165f,frame);
                    }
                    return;
                }
                bool bay=local.Family is Culture.Arab or Culture.Swahili && floors>1;
                if(!detail && !bay && local.Windows!=Screen.Arch)return;
                switch(local.Windows)
                {
                    case Screen.Arch:
                        // A fanlight is contained between the existing
                        // jambs. The masonry doesn't intrude into the door.
                        int steps=detail?10:5;
                        float rise=Mathf.Min(.45f,width*.29f);
                        Vector3 Arc(int n,float t)
                        {
                            float a=n*Mathf.PI/steps;
                            float arch=Mathf.Sin(a);
                            if(local.Family==Culture.Persepolis)arch=1-Mathf.Abs(Mathf.Cos(a))*.69f-
                                .31f*Mathf.Pow(Mathf.Cos(a),2);
                            if(local.Family==Culture.India && detail)arch+=.091f*Mathf.Abs(Mathf.Sin(a*5));
                            return wall.P(u+Mathf.Cos(a)*(edge+t),top-.133f+arch*(rise+t),.184f);
                        }
                        for(int j=0;j<steps;j++)
                        {
                            Tri(wall.P(u,top-.133f,.177f),Arc(j,0),Arc(j+1,0),wall.normal,Tone(frame,.68f));
                            Face(Arc(j,0),Arc(j+1,0),Arc(j+1,beam),Arc(j,beam),wall.normal,
                                j%2==0?trim:Tone(stone,1.12f));
                        }
                        if(detail)for(int s=-1;s<=1;s+=2)
                            Block(wall.P(u+s*(edge+.043f),y,.11f),beam,height-.13f,.164f,trim,trim);
                        break;
                    case Screen.Lattice:
                    case Screen.Slat:
                    case Screen.Chequer:
                        if(bay)projection+=.19f;
                        for(int sign=-1;sign<=1;sign+=2)
                            Block(wall.P(u+sign*(edge+.034f),y,.5f*projection),.073f,height,projection,frame,frame);
                        for(int j=0;j<2;j++)
                            Block(wall.P(u,y-.042f+j*height,.5f*projection),width+.258f,.101f,projection+.116f,frame,accent,true);
                        if(!detail)break;
                        for(int i=1;i<divisions;i++)
                            Panel(wall,u+width*(i/(float)divisions-.5f),y,.038f,height,projection,frame);
                        int rails=local.Windows==Screen.Slat?1:local.Windows==Screen.Chequer?2:4;
                        for(int i=1;i<=rails;i++)
                            Panel(wall,u,y+height*i/(rails+1),width,.043f,projection+.007f,frame);
                        if(bay)
                            for(int j=0;j<3;j++)
                                Block(wall.P(u+(j-1)*width*.38f,y-.20f,.5f*projection),.103f,.173f,projection,wood,wood,true);
                        break;
                    case Screen.Carved:
                        Block(wall.P(u,top+.031f,.134f),width+.27f,.124f,.227f,accent,frame,true);
                        for(int i=0;i<divisions;i++)
                        {
                            float a=u-edge+width*i/divisions,b=a+width/divisions;
                            float point=top+.157f+(i%2==0?.067f:.106f);
                            Tri(wall.P(a,top+.145f,.246f),wall.P((a+b)*.5f,point,.246f),
                                wall.P(b,top+.145f,.246f),wall.normal,trim);
                        }
                        for(int s=-1;s<=1;s+=2)
                            Panel(wall,u+s*(edge+.06f),y-.09f,.093f,height+.146f,.18f,accent);
                        break;
                    case Screen.Shutter:
                    case Screen.Mat:
                        float wing=Mathf.Min(.312f,(pitch-width)*.315f);
                        for(int s=-1;s<=1;s+=2)
                        {
                            float c=u+s*(edge+wing*.5f+.091f);
                            Block(wall.P(c,y,.142f),wing,height,.067f,accent,frame);
                            for(int i=1;i<divisions+1;i++)
                                Panel(wall,c,y+i*height/(divisions+1),wing,.062f,.183f,Tone(frame,1.3f));
                        }
                        break;
                    case Screen.Beam:
                        for(int s=-1;s<=1;s+=2)
                        {
                            float a=u+s*(edge+.091f);
                            Brace(wall,a,y+.253f,u+s*(pitch*.45f),y-.214f,.092f,.112f,frame);
                            Block(wall.P(a,y,.091f),.107f,height+.103f,.171f,frame,trim);
                        }
                        break;
                    case Screen.Glazing:
                        for(int i=0;i<divisions;i++)
                            Block(wall.P(u,top+.053f+i*.075f,.116f),width+.188f,.033f,
                                .474f-.05f*i,era<4?wood:accent,trim,true);
                        break;
                }
            }

            // A beam with a rectangular cross-section along an arbitrary
            // ridge, used for purlins, crossed gables and swept eaves.
            void Timber(Vector3 start,Vector3 end,Vector3 lateral,float w,float h,Color32 paint)
            {
                var a=lateral*(w*.5f);
                var b=Vector3.Cross(end-start,lateral).normalized*(h*.5f);
                Face(start-a-b,start+a-b,end+a-b,end-a-b,-b,paint);
                Face(start+a+b,start-a+b,end-a+b,end+a+b, b,Tone(paint,1.08f));
                Face(start-a-b,start-a+b,end-a+b,end-a-b,-a,paint);
                Face(start+a+b,start+a-b,end+a-b,end+a+b, a,paint);
                Face(end-a-b,end+a-b,end+a+b,end-a+b,end-start,paint);
            }

            void RegionalRidge(Vector3 origin,Vector3 axis,Vector3 cross,float rise,float ridge,float span,bool hip)
            {
                var peak=origin+Up*rise;
                bool old=era<4;
                Color32 cap=era==1?wood:accent;
                switch(local.Family)
                {
                    case Culture.Huaxia:
                    case Culture.Shanhai:
                    case Culture.China:
                    case Culture.ElfFancy:
                        for(int s=-1;s<=1;s+=2)
                        {
                            float jump=local.Family==Culture.Shanhai?.72f:local.Family==Culture.ElfFancy?.84f:
                                local.Family==Culture.China?.21f:.44f;
                            jump*=old?1:.61f;
                            var root=peak+axis*s*(ridge-.411f);
                            var knee=peak+axis*s*(ridge+.034f)+Up*.21f;
                            var tip=peak+axis*s*(ridge+.197f)+Up*(jump+.164f);
                            Timber(root,knee,cross,.208f,.149f,roof);
                            Timber(knee,tip,cross,.163f,.115f,cap);
                            if(detail && era>=2)
                            {
                                for(int j=0;j<=joinery%3;j++)
                                {
                                    Vector3 at=peak+axis*(s*(ridge-.224f-.177f*j))+Up*.163f;
                                    Block(at,.095f,.126f+.043f*j,.112f,cap,trim);
                                }
                            }
                        }
                        break;
                    case Culture.Japan:
                    case Culture.Manzhou:
                        int n=local.Family==Culture.Japan?4:2;
                        for(int j=0;j<n;j++)
                        {
                            var p=peak+axis*((j/(n-1f)-.5f)*1.638f*ridge)+Up*.139f;
                            Timber(p-cross*.218f,p+cross*.218f,axis,.157f,.138f,wood);
                        }
                        if(local.Family==Culture.Manzhou)
                            Chimney(origin+axis*(ridge*.41f)-cross*(span*.331f),rise,.425f,stone);
                        break;
                    case Culture.Viking:
                    case Culture.Germanic:
                    case Culture.Ojibwe:
                        for(int s=-1;s<=1;s+=2)
                        {
                            var p=peak+axis*s*(ridge-.108f);
                            for(int t=-1;t<=1;t+=2)
                            {
                                var r=cross*t;
                                float up=local.Family==Culture.Viking?.613f:local.Family==Culture.Ojibwe?.322f:.192f;
                                Timber(p-r*.554f-Up*(.55f*rise/span),p+r*up*.683f+Up*up,axis,.163f,.124f,wood);
                            }
                        }
                        break;
                    case Culture.Bantu:
                    case Culture.Zulu:
                    case Culture.Youmu:
                    case Culture.WinterCamp:
                    case Culture.Aosong:
                        float r0=local.Family==Culture.Zulu?.394f:local.Family==Culture.Youmu?.592f:.47f;
                        if(local.Family==Culture.WinterCamp)Chimney(origin,rise,.57f,stone);
                        else
                        {
                            Block(peak-Up*.368f,r0*1.38f,.576f,r0*1.38f,wood,Shadow);
                            Block(peak+Up*.207f,r0*1.61f,.217f,r0*1.61f,Shadow,Shadow);
                            Turret(peak+Up*.42f,r0*1.32f,.413f,local.Family==Culture.Bantu?5:8,roof);
                        }
                        break;
                    case Culture.Roma:
                        int brackets=detail?7+joinery:5;
                        for(int i=0;i<brackets;i++)
                        {
                            var x=axis*(((i+.5f)/brackets-.5f)*1.82f*(hip?hx+local.Overhang:ridge));
                            for(int s=-1;s<=1;s+=2)
                            {
                                var p=origin+x+cross*(s*span);
                                Tri(p-axis*.128f,p+axis*.128f,p+Up*.198f,cross*s,Tone(roof,1.31f));
                            }
                        }
                        break;
                    case Culture.Slavonic:
                    case Culture.Frankish:
                    case Culture.Emperor:
                        if(local.Family==Culture.Frankish || era>=4)
                            Chimney(origin-axis*.13f*ridge-cross*(span*.21f),rise,.793f,stone);
                        else
                            for(int i=-1;i<=1;i+=2)
                                Turret(peak+axis*(i*ridge*.734f)+Up*.074f,.221f,.43f,6,cap);
                        break;
                }
            }

            void Chimney(Vector3 bottom,float h,float extension,Color32 brick)
            {
                var top=bottom+Up*(h+extension);
                Block(bottom+Up*h*.21f,.462f,h*.79f+extension,.507f,brick,Shadow);
                Block(top-Up*.104f,.578f,.112f,.645f,trim,wood);
                if(detail)Block(top+Up*.009f,.278f,.016f,.314f,Shadow,Shadow);
            }

            void Turret(Vector3 centre,float radius,float height,int sides,Color32 tile)
            {
                Vector3 Rim(int j)=>new Vector3(Mathf.Sin(j*Mathf.PI*2/sides),0,Mathf.Cos(j*Mathf.PI*2/sides));
                for(int i=0;i<sides;i++)
                {
                    var a=centre+Rim(i)*radius;
                    var b=centre+Rim(i+1)*radius;
                    Tri(a,b,centre+Up*height,Up,Tone(tile,(i&1)==0?1.12f:1));
                    Face(a,b,b-Up*.071f,a-Up*.071f,Rim(i)+Rim(i+1),wood);
                }
            }

            void WindTower(Vector3 p,float w,float h)
            {
                // Open wind shafts framed with brick dividers. Multiple
                // towers leave a gap between their projecting stone caps.
                float r=w*.5f,band=h*.24f;
                Block(p,w,h,w,plaster,wood);
                for(int k=0;k<4;k++)
                {
                    var dir=k==0?Vector3.back:k==1?Vector3.left:k==2?Vector3.forward:Vector3.right;
                    var wall=new Wall(p+dir*r,dir,w);
                    Panel(wall,0,band,w*.845f,h*.681f,.009f,Shadow);
                    int n=detail && w>.74f?3:1;
                    for(int j=0;j<n;j++)
                        Panel(wall,(j-(n-1)*.5f)*w*.242f,band,w*.064f,h*.702f,.028f,trim);
                }
                Block(p+Up*(h-.019f),w*1.23f,.142f,w*1.23f,accent,trim,true);
            }

            void RoofLantern(Vector3 p,float height,bool glass)
            {
                var baseStone=glass?C(0x4f6066):stone;
                var panel=glass?C(0x6e9eac):Tone(roof,1.13f);
                var frame=glass?C(0x9ba4a3):wood;
                Block(p,1.955f,.153f,1.651f,baseStone,frame);
                p+=Up*.153f;
                for(int s=-1;s<=1;s+=2)
                {
                    var a=p+new Vector3(s*.903f,0,-.753f);
                    var b=p+new Vector3(0,height,-.753f);
                    var axis=Vector3.forward*1.506f;
                    Face(a,a+axis,b+axis,b,Up,s<0?panel:Tone(panel,.814f));
                    var end=p+Vector3.forward*(s*.753f);
                    Tri(end-Vector3.right*.903f,end+Up*height,end+Vector3.right*.903f,Vector3.forward*s,
                        glass?baseStone:plaster);
                    if(!detail)continue;
                    for(int j=0;j<5;j++)
                    {
                        var pad=axis*(j*.25f)+Up*.012f;
                        Face(a+pad,b+pad,b+pad+axis*.027f,a+pad+axis*.027f,Up,frame);
                    }
                }
                Block(p+Up*(height-.024f),.146f,.093f,1.725f,frame,trim);
            }

            void ShadeFrame(Vector3 p,float h,bool cloth)
            {
                for(int i=-1;i<=1;i+=2)
                {
                    for(int k=-1;k<=1;k+=2)
                        Block(p+new Vector3(i*.796f,0,k*.768f),.124f,h,.125f,wood,trim);
                    Block(p+new Vector3(0,h,i*.768f),2.043f,.127f,.14f,wood,trim,true);
                }
                if(cloth)
                {
                    int strips=detail?7:3;
                    for(int i=0;i<strips;i++)
                    {
                        var start=p+new Vector3(1.85f*(i/(float)strips-.5f),h+.136f,0);
                        var wide=Vector3.right*(1.85f/strips);
                        for(int s=-1;s<=1;s+=2)
                        {
                            var outer=start+new Vector3(0,0,s*.897f);
                            var mid=start-Up*.174f;
                            Face(outer,outer+wide,mid+wide,mid,Up,(i&1)==0?accent:Linen);
                            Face(outer,outer+wide,mid+wide,mid,Vector3.down,Tone(wood,1.12f));
                        }
                    }
                }
                else for(int j=0;j<local.Divisions;j++)
                    Block(p+new Vector3((j/(local.Divisions-1f)-.5f)*1.916f,h+.122f,0),
                        .108f,.086f,1.992f,wood,Tone(wood,1.23f),true);
            }

            // This pad is directly over the stair bay. The drying yard,
            // water tank and active shop shade retain their original clearances.
            void TerraceCrown(Vector3 p,int deckUse)
            {
                float h=local.Pitch*(.78f+.068f*joinery);
                int shape=design%5;
                if(era==1)
                {
                    if(shape==0){ShadeFrame(p,.64f,false);return;}
                    for(int j=0;j<local.Divisions;j++)
                    {
                        float x=(j/(local.Divisions-1f)-.5f)*1.872f;
                        Block(p+Vector3.right*x,.112f,.11f,2.34f,wood,Tone(wood,1.21f));
                    }
                    if(shape is 2 or 4)
                        Block(p+Up*.118f,1.942f,.088f,2.061f,wood,Tone(roof,1.25f));
                    return;
                }
                if(era==5)
                {
                    if(shape==0){RoofLantern(p,.43f,true);return;}
                    if(shape==1)
                    {
                        for(int i=-1;i<=1;i+=2)Planter(p+Vector3.right*(.568f*i),3);
                        return;
                    }
                    if(shape==2){ShadeFrame(p,1.12f,false);return;}
                    if(shape==3)
                    {
                        // Low mechanical plant in a screened service bay.
                        Block(p,1.92f,.123f,1.686f,stone,trim);
                        for(int k=-1;k<=1;k+=2)
                        {
                            var casing=p+new Vector3(.46f*k,.119f,0);
                            Block(casing,.806f,.527f,1.34f,C(0x828a8d),C(0xbec6c1));
                            var grille=new Wall(casing-Vector3.forward*.67f,Vector3.back,.8f);
                            Panel(grille,0,.077f,.644f,.349f,.012f,C(0x31434a));
                            if(detail)for(int i=0;i<4;i++)Panel(grille,0,.118f+.083f*i,.694f,.029f,.038f,trim);
                        }
                        return;
                    }
                }
                // A separate windcatcher on the open terrace needs no
                // duplicate on the stair. Leave visible, low masonry curbs.
                if(deckUse==3 || shape==0)
                {
                    for(int s=-1;s<=1;s+=2)
                        Block(p+Vector3.right*(s*.926f),.18f,.238f,2.137f,accent,trim);
                    return;
                }
                if(shape==2){ShadeFrame(p,h,local.Family!=Culture.Egypt);return;}
                if(shape==3){RoofLantern(p,.586f*local.Pitch,era>=4);return;}
                switch(local.Family)
                {
                    case Culture.Arab:
                    case Culture.Persepolis:
                        h*=local.Family==Culture.Persepolis?1.84f:1.27f;
                        if(shape==1)WindTower(p,1.141f,h);
                        else for(int k=-1;k<=1;k+=2)WindTower(p+Vector3.right*(k*.528f),.667f,h*.74f);
                        break;
                    case Culture.India:
                        // A columned roof shade with a shallow faceted cap.
                        for(int i=-1;i<=1;i+=2)for(int k=-1;k<=1;k+=2)
                        {
                            var basePoint=p+new Vector3(i*.62f,0,k*.62f);
                            Block(basePoint,.144f,h,.144f,stone,trim);
                            Block(basePoint+Up*(h-.157f),.27f,.168f,.27f,accent,trim);
                        }
                        Block(p+Up*h,1.827f,.114f,1.827f,trim,plaster,true);
                        Turret(p+Up*(h+.115f),1.063f,.63f,8,accent);
                        break;
                    case Culture.Aztec:
                        for(int i=0;i<3;i++)
                            Block(p+Up*(i*.19f),2.083f-i*.44f,.19f,1.86f-i*.416f,i==1?accent:plaster,trim);
                        break;
                    case Culture.Egypt:
                        for(int j=-2;j<=2;j++)
                            Block(p+new Vector3(j*.419f,0,0),.118f,.112f,2.335f,wood,wood);
                        Block(p+Up*.112f,1.906f,.082f,2.141f,wood,Tone(roof,1.23f));
                        break;
                    case Culture.Kosher:
                    case Culture.Swahili:
                    {
                        float c=local.Family==Culture.Swahili?.74f:1;
                        int count=detail?10:6;
                        Vector3 Rib(int j,int s)=>p+new Vector3(.93f*Mathf.Cos(j*Mathf.PI/count),
                            h*c*Mathf.Sin(j*Mathf.PI/count),s*.821f);
                        for(int i=0;i<count;i++)
                        {
                            Face(Rib(i,-1),Rib(i,1),Rib(i+1,1),Rib(i+1,-1),Up,i%2==0?roof:Tone(roof,1.06f));
                            for(int j=-1;j<=1;j+=2)
                                Tri(p+Vector3.forward*(j*.821f),Rib(i,j),Rib(i+1,j),Vector3.forward*j,plaster);
                        }
                        break;
                    }
                    case Culture.Xizang:
                        Block(p,2.112f,.254f,2.129f,accent,stone);
                        for(int j=0;j<2;j++)
                            Block(p+new Vector3(.793f*j-.396f,.252f,-.562f),.269f,.325f,.314f,trim,trim);
                        break;
                    default:
                        // Contemporary roof monitor: a deep reveal, a row
                        // of louvres and a projecting rain cap.
                        Block(p,1.824f,h*.59f,1.291f,plaster,stone);
                        Block(p+Up*(h*.59f),1.728f,.218f,1.22f,Shadow,wood);
                        Block(p+Up*(h*.59f+.218f),1.995f,.11f,1.495f,wood,trim,true);
                        if(detail)for(int j=0;j<local.Divisions;j++)
                            Block(p+new Vector3((j/(local.Divisions-1f)-.5f)*1.61f,h*.58f,-.623f),.058f,.234f,.054f,accent,accent);
                        break;
                }
            }
        }
    }
}
