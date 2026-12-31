using UnityEngine;

namespace Orbis.Flat
{
    internal enum RainPiece { Umbrella, Hat, Mantle, ClearCanopy }
    internal enum RainCloth { Reed, Flax, Wool, Waxed, Shell }

    public static partial class TownArchitecture
    {
        internal static readonly Vector3 UmbrellaTip=new(-.12f,.89f,-.24f);
        internal const float UmbrellaRadius=.54f;

        internal static RainCloth RainFabric(string family,int era)
        {
            if(era>=5)return RainCloth.Shell;
            if(era==4)return RainCloth.Waxed;
            return family switch
            {
                "Huaxia" or "China" or "Japan" or "Korea" or "Manzhou" or "Shanhai" or "Aosong"
                    or "Aztec" or "Ojibwe" or "Bantu" or "Zulu"=>RainCloth.Reed,
                "Egypt" or "Arab" or "India" or "Kosher" or "Persepolis" or "Swahili"=>RainCloth.Flax,
                _=>RainCloth.Wool
            };
        }

        // A small set of dyed fabrics shared by every instance on this sheet.
        static (uint main,uint light,uint hem) RainColours(RainCloth cloth,int tone) => cloth switch
        {
            RainCloth.Reed=>tone switch
            {
                1=>(0xad8643,0xd8b96a,0x755325), 2=>(0xc69b54,0xebca85,0x79482b),
                3=>(0x958253,0xb6a775,0x575632), _=>(0xb49a5f,0xd6bf89,0x705133)
            },
            RainCloth.Flax=>tone switch
            {
                1=>(0xe6d2ad,0xffefcf,0x236074), 2=>(0x74858c,0x9eb6b6,0xf5cb76),
                3=>(0xb87952,0xd99e6c,0x633843), _=>(0xcfb38d,0xe9d3a4,0x825b39)
            },
            RainCloth.Wool=>tone switch
            {
                1=>(0x633b38,0x995549,0xcb9d72), 2=>(0x4e6864,0x78928a,0xc8ae72),
                3=>(0x65576b,0x8f7184,0xd3ad90), _=>(0x775a43,0x9c7960,0x4d4234)
            },
            RainCloth.Waxed=>tone switch
            {
                1=>(0xb48a42,0xd6a956,0x684736), 2=>(0x354b46,0x597468,0x252f29),
                _=>(0x4d5266,0x737c91,0x292c3c)
            },
            _=>tone switch
            {
                0=>(0x243b60,0x345786,0xcacbd7), 1=>(0xb53f44,0xe16552,0x702b44),
                2=>(0x12787b,0x329d96,0xd4e5c8), 3=>(0xe3a32e,0xffc359,0x75422c),
                5=>(0x9ab5c0,0xe2f4f8,0x436376),
                6=>(0xd98825,0xffb924,0xf6efbe), 7=>(0x275a8f,0x3885ab,0xcbebbf),
                _=>(0x744d80,0x96659e,0xdfb5ad)
            }
        };

        internal static Mesh RainGear(RainPiece part,RainCloth cloth,int tone,bool detailed)
        {
            var f=new Form(!detailed);
            var (body,light,edge)=RainColours(cloth,tone);
            if(part is RainPiece.Umbrella or RainPiece.ClearCanopy)
            {
                if(cloth==RainCloth.Waxed)(body,light,edge)=(0x202431u,0x303541u,0x171b20u);
                if(cloth==RainCloth.Reed && tone==2)(body,light,edge)=(0xac412cu,0xd6643bu,0xe2bb74u);
                Parasol(f,body,light,edge,cloth,cloth==RainCloth.Shell && tone==5,part==RainPiece.ClearCanopy);
            }
            else if(part==RainPiece.Mantle)RainMantle(f,cloth,body,light,edge);
            else if(cloth==RainCloth.Reed)StrawHat(f,body,light,edge);
            else HeadWrap(f,cloth,body,light,edge);
            return f.Finish($"Rain · {part} {cloth} {tone} {(detailed?"close":"street")}");
        }

        static Vector3 FoldAt(float a,float y,float x,float z)=>new(Mathf.Sin(a)*x,y,Mathf.Cos(a)*z);

        // Eight fabric gores, each with a curved crown and a scalloped lip.
        // The origin is the fist. The shaft inclines towards the head while
        // the top stays level, leaving the eyes visible under its rim.
        static void Parasol(Form f,uint body,uint light,uint edge,RainCloth cloth,bool vinyl,bool glazing)
        {
            bool paper=cloth==RainCloth.Reed;
            uint metal=paper ? 0x86572bu : 0x344152u;
            const uint handle=0x6c4936;
            var peak=UmbrellaTip;
            var pole=peak.normalized;
            if(!glazing)f.Beam(-pole*.08f,peak,.019f,.019f,metal);
            Vector3 Hook(int i)
            {
                float angle=i*Mathf.PI/6;
                return -pole*(.089f+.045f*Mathf.Sin(angle))+Vector3.right*(.045f*(1-Mathf.Cos(angle)));
            }
            if(!f.simple && !glazing)
            {
                f.Beam(-pole*.095f,pole*.088f,.034f,.034f,handle);
                f.Beam(pole*.083f,pole*.105f,.036f,.036f,0xd6ae70);
                f.Beam(peak*.49f,peak*.54f,.036f,.036f,metal);
                if(!paper)for(int i=0;i<6;i++)f.Beam(Hook(i),Hook(i+1),.027f,.027f,handle);
                if(paper || cloth==RainCloth.Waxed)f.Beam(-pole*.24f,-pole*.08f,.024f,.024f,handle);
            }

            Vector3 Fabric(int i,float radius,float drop)
            {
                bool seam=(i&1)==0;
                return peak+FoldAt(i*(Mathf.PI/8),paper?-.30f*radius:-drop+(seam?0:.014f),radius,radius);
            }
            var under=Vector3.down*.007f;
            for(int i=0;i<16;i++)
            {
                uint colour=(i&2)==0 ? body : light;
                var a=Fabric(i,.30f,.063f);
                var b=Fabric(i+1,.30f,.063f);
                var c=Fabric(i,.507f,.182f);
                var d=Fabric(i+1,.507f,.182f);
                var l=Fabric(i,UmbrellaRadius,.214f);
                var r=Fabric(i+1,UmbrellaRadius,.214f);
                if(!vinyl || glazing)
                {
                    f.Tri(peak,a,b,Vector3.up,colour);
                    f.Quad(a,b,d,c,Vector3.up,colour);
                }
                if(glazing)continue;
                f.Quad(c,d,r,l,Vector3.up,edge);
                // From street distance retain the curved profile, contrasting
                // panels and hem. The ribs and handle occupy less than a pixel.
                if(f.simple)continue;
                f.Quad(l,r,r+under,l+under,l-peak,edge);
                if(!vinyl)
                {
                    f.Tri(peak+under,a+under,b+under,Vector3.down,body);
                    f.Quad(a+under,b+under,r+under,l+under,Vector3.down,body);
                }
                if(!paper && (i&1)==1)continue;
                f.Beam(peak+under,a+under,.012f,.012f,metal);
                f.Beam(a+under,l+under,.012f,.012f,metal);
                f.Beam(peak*.515f,a+under,.009f,.009f,metal);
            }
            if(!glazing && !f.simple)f.Round(peak.x,peak.y-.007f,peak.z,.031f,.031f,.041f,.52f,metal);
        }

        static void StrawHat(Form f,uint body,uint light,uint edge)
        {
            // A rain cape has its own shoulder socket. Only the lining, split
            // bamboo, bound rim and the tie under the chin follow the head.
            int sides=f.simple?8:32;
            for(int i=0;i<sides;i++)
            {
                float a=i*2*Mathf.PI/sides,b=(i+1)*2*Mathf.PI/sides;
                Vector3 Straw(float angle,float h,float r)
                {
                    float c=Mathf.Cos(angle);
                    float lift=.012f*c*(1-Mathf.Clamp01((r-.10f)*7))*Mathf.Clamp01(r*13);
                    float curl=.011f*(1-c*c)*Mathf.Clamp01((r-.12f)*8);
                    return FoldAt(angle,h+lift+curl,r,r*.947f);
                }
                var l=Straw(a,-.019f,.077f);
                var r=Straw(b,-.019f,.077f);
                void Weave(float h,float radius,uint dye)
                {
                    var u=Straw(a,h,radius);var v=Straw(b,h,radius);
                    f.Quad(l,r,v,u,Vector3.zero,dye);
                    l=u;r=v;
                }
                // Recess the split-cane panels behind concentric bindings.
                uint cane=(i%4)==0?light:body;
                if(!f.simple)Weave(.006f,.119f,edge);
                Weave(-.013f,.244f,body);
                Weave(-.005f,.248f,edge);
                if(!f.simple)Weave(.001f,.243f,light);
                if(!f.simple)
                {
                    Weave(.009f,.227f,body);
                    Weave(.012f,.224f,i%2==0?light:edge);
                }
                Weave(.028f,.183f,cane);
                if(!f.simple)
                {
                    Weave(.034f,.177f,edge);
                    Weave(.038f,.171f,light);
                }
                Weave(.084f,.102f,cane);
                if(!f.simple)
                {
                    Weave(.087f,.100f,edge);
                    Weave(.095f,.092f,body);
                    Weave(.142f,.030f,i%4==2?light:body);
                }
                f.Tri(Vector3.up*.164f,l,r,Vector3.up,cane);
            }
            if(f.simple)return;
            f.Round(0,.149f,0,.025f,.025f,.017f,.55f,edge,10);
            for(int side=-1;side<=1;side+=2)
            {
                var a=new Vector3(side*.106f,.011f,.037f);
                var b=new Vector3(side*.076f,-.105f,.072f);
                var c=new Vector3(0,-.165f,.056f);
                f.Beam(a,b,.005f,.005f,edge);
                f.Beam(b,c,.005f,.005f,edge);
            }
            f.Round(0,-.172f,.056f,.008f,.008f,.014f,1,edge,6);
        }

        static void HeadWrap(Form f,RainCloth cloth,uint body,uint light,uint edge)
        {
            bool linen=cloth==RainCloth.Flax;
            bool waxed=cloth==RainCloth.Waxed;
            bool shell=cloth==RainCloth.Shell;
            bool hood=waxed || shell;
            int sides=f.simple?8:24;
            float lip=f.simple?(hood?.041f:.012f):shell?.048f:waxed?.037f:linen?.015f:.009f;
            Vector3 Hood(float angle,float h,float width,float depth,float pitch,float brow)
            {
                float c=Mathf.Cos(angle);
                float peak=brow*Mathf.Clamp01((c-.28f)*1.79f);
                return new Vector3(width*Mathf.Sin(angle),h+pitch*c-peak*.17f,
                    depth*c+peak-.008f);
            }
            for(int i=0;i<sides;i++)
            {
                float a=i*2*Mathf.PI/sides,b=(i+1)*2*Mathf.PI/sides;
                var l=Hood(a,-.017f,.078f,.093f,.012f,0);
                var r=Hood(b,-.017f,.078f,.093f,.012f,0);
                void Fold(float h,float width,float depth,float pitch,float brow,uint dye,float tilt=0)
                {
                    var u=Hood(a,h,width,depth,pitch,brow);
                    var v=Hood(b,h,width,depth,pitch,brow);
                    u.y+=tilt*Mathf.Sin(a);v.y+=tilt*Mathf.Sin(b);
                    f.Quad(l,r,v,u,Vector3.zero,dye);
                    l=u;r=v;
                }
                Fold(-.015f,.118f,.134f,.015f,lip,body);
                Fold(-.004f,.121f,.137f,.015f,lip,edge);
                int k=Mathf.Min(i,sides-1-i);
                uint seam=shell && k==2?light:body;
                if(f.simple)
                {
                    Fold(.044f,.117f,.131f,.008f,0,body);
                    Fold(.082f,.094f,.104f,.001f,0,body);
                }
                else if(linen)
                {
                    // A separate rolled band crosses over the front fold.
                    Fold(.004f,.124f,.138f,.014f,.008f,light);
                    Fold(.019f,.124f,.138f,.011f,.004f,body,.012f);
                    Fold(.025f,.119f,.133f,.011f,.002f,light,.012f);
                    Fold(.029f,.125f,.139f,.009f,0,body,.011f);
                    Fold(.048f,.123f,.136f,.008f,0,body,-.005f);
                    Fold(.053f,.115f,.131f,.006f,0,light,-.005f);
                    Fold(.078f,.100f,.113f,.003f,0,body);
                }
                else if(hood)
                {
                    // A shell has a stiff peak and two welded side seams.
                    // The waxed hood rolls into a broader, sloping brim.
                    Fold(.001f,.122f,.138f,.013f,lip*.99f,light);
                    Fold(.014f,.117f,.134f,.016f,lip*(shell?.42f:.65f),body);
                    Fold(.031f,.115f,.131f,.014f,0,seam);
                    Fold(.061f,.107f,.121f,.005f,0,seam);
                    Fold(.085f,.091f,.105f,0,0,seam);
                }
                else
                {
                    // A doubled, turned wool hem and a long peaked back.
                    Fold(.003f,.125f,.139f,.014f,0,light);
                    Fold(.021f,.125f,.139f,.012f,0,body);
                    Fold(.028f,.120f,.134f,.011f,0,light);
                    Fold(.032f,.115f,.131f,.011f,0,edge);
                    Fold(.060f,.110f,.123f,.002f,0,body);
                    Fold(.092f,.084f,.104f,-.009f,0,body);
                }
                bool wool=cloth==RainCloth.Wool && !f.simple;
                if(!f.simple)Fold(wool?.121f:.105f,.055f,.069f,wool?-.011f:0,0,seam);
                f.Tri(new Vector3(0,wool?.137f:.117f,wool?-.039f:-.017f),l,r,Vector3.up,body);
            }

            // The open rim, curtain and raised piping share their edge
            // stations. The folds gather behind the ears, not over the eyes.
            int opening=sides/8;
            Vector3 Drape(int i,float t)
            {
                float a=i*2*Mathf.PI/sides,c=Mathf.Cos(a),s=Mathf.Sin(a);
                float reach=(linen?.236f:.194f)+.018f*c*c;
                var p=Hood(a,-.015f,.118f,.134f,.015f,lip*(1-t));
                float fold=(i%3==0?.009f:0)*t;
                float sway=0;
                if(!f.simple)
                {
                    float arc=t*(1-t)*4;
                    fold+=(i%2==0?.009f:-.004f)*arc;
                    sway=(hood?.023f:linen?.012f:.008f)*arc;
                    float back=Mathf.Max(0,-c);
                    reach=(linen?.216f:hood?.207f:.214f)-.030f*c+.024f*back*back+.008f*t*Mathf.Cos(6*a);
                    p.x+=s*t*t*t*(linen?.053f:.043f);
                    p.z+=.012f*t*t*c;
                }
                p.x+=s*(.031f*t*t+fold-sway*.42f);
                p.y+=(.024f-p.y-reach)*t;
                p.z+=c*(.028f*t+fold)-t*.037f+sway;
                return p;
            }
            for(int i=opening;i<sides-opening;i++)
            {
                var a=Drape(i,0);var b=Drape(i+1,0);
                void Course(float t,uint dye)
                {
                    var c=Drape(i,t);var d=Drape(i+1,t);
                    f.Quad(a,b,d,c,new Vector3(a.x,0,a.z),dye);
                    a=c;b=d;
                }
                uint panel=linen && i%4==0?light:body;
                if(!f.simple)
                {
                    Course(.24f,panel);
                    Course(.58f,panel);
                    Course(.87f,panel);
                    Course(.908f,shell?light:panel);
                }
                Course(f.simple?.93f:.95f,panel);
                Course(1,edge);
            }
            if(f.simple)return;
            for(int side=opening;side<=sides-opening;side+=sides-2*opening)
            {
                var p=Drape(side,0);
                void Bind(float t)
                {
                    var q=Drape(side,t);
                    f.Beam(p,q,.010f,.010f,edge);
                    p=q;
                }
                Bind(.24f);Bind(.58f);Bind(.87f);Bind(1);
                if(!hood)continue;
                // A cord emerges from each edge channel. Its toggle sits
                // in front of the opening and stays clear of the chin.
                var start=Drape(side,.58f);
                var tip=start+new Vector3(start.x<0?-.006f:.006f,-.055f,.008f);
                f.Beam(start,tip,.004f,.004f,light);
                f.Round(tip.x,tip.y-.004f,tip.z,.007f,.007f,.015f,.85f,edge,6);
            }
        }

        static void RainMantle(Form f,RainCloth cloth,uint body,uint light,uint edge)
        {
            bool straw=cloth==RainCloth.Reed, shell=cloth==RainCloth.Shell;
            bool reflective=shell && edge is 0xf6efbe or 0xcbebbf;
            int sides=f.simple?8:straw?32:24;
            float opening=f.simple?.21f:straw?.141f:.109f;
            float Angle(int i)=>opening+(2*Mathf.PI-2*opening)*i/sides;
            Vector3 Panel(int i,float t)
            {
                float a=Angle(i);
                float back=.5f*(1-Mathf.Cos(a));
                float drop=cloth switch
                {
                    RainCloth.Waxed=>.78f+.11f*back,
                    RainCloth.Shell=>.44f+.11f*back,
                    _=>.16f+.37f*back*back
                };
                float fold=(i&1)==0?.019f:0;
                float bow=0;
                if(!f.simple)
                {
                    float arc=4*t*(1-t);
                    bow=.018f*arc;
                    fold+=(i%3==0?.015f:-.008f)*arc;
                    drop+=.015f*Mathf.Sin(6*a+t);
                }
                var p=FoldAt(a,.023f-t*drop,.286f+bow+t*(.033f+fold),.165f+bow+t*(.042f+fold));
                p.z-=t*.064f;
                return p;
            }
            // A turned collar and a curved yoke carry the folds out over
            // the shoulders. Both sides of the front opening finish at the clasp.
            Vector3 Collar(int i)=>FoldAt(Angle(i),.139f,.119f,.116f);
            Vector3 Shoulder(int i)
            {
                float a=Angle(i);
                float flute=(i&1)==0?.009f:0;
                return FoldAt(a,.079f+.004f*Mathf.Abs(Mathf.Sin(a)),.237f+flute,.159f+flute);
            }
            Vector3 Yoke(int i)
            {
                float a=Angle(i);
                float flute=(i%2==0?.006f:0);
                return FoldAt(a,.112f,.178f+flute,.146f+flute);
            }
            for(int i=0;i<sides;i++)
            {
                var a=Panel(i,0);var b=Panel(i+1,0);
                var c=Panel(i,.91f);var d=Panel(i+1,.91f);
                var e=Panel(i,1);var g=Panel(i+1,1);
                uint shade=(i&1)==0?light:body;
                if(f.simple)
                {
                    f.Quad(Collar(i),Collar(i+1),b,a,Vector3.up,shade);
                    f.Quad(a,b,d,c,a+b,body);
                }
                else
                {
                    var u=Collar(i);var v=Collar(i+1);
                    var l=Shoulder(i);var r=Shoulder(i+1);
                    uint facing=straw && i%4==0 ? light:body;
                    f.Quad(FoldAt(Angle(i),.131f,.086f,.089f),
                        FoldAt(Angle(i+1),.131f,.086f,.089f),v,u,Vector3.up,edge);
                    f.Quad(u,v,Yoke(i+1),Yoke(i),Vector3.up,facing);
                    f.Quad(Yoke(i),Yoke(i+1),r,l,Vector3.up,facing);
                    f.Quad(l,r,b,a,Vector3.up,facing);
                    var p=a;var q=b;
                    void Run(float t,uint dye)
                    {
                        var x=Panel(i,t);var y=Panel(i+1,t);
                        f.Quad(p,q,y,x,a+b,dye);
                        p=x;q=y;
                    }
                    Run(.31f,body);
                    if(reflective)Run(.41f,edge);
                    Run(.66f,straw?shade:body);
                    Run(.91f,body);
                    if(!straw)
                    {
                        p=Panel(i,.966f);q=Panel(i+1,.966f);
                        f.Quad(c,d,q,p,a+b,light);
                        c=p;d=q;
                    }
                }
                f.Quad(c,d,g,e,a+b,edge);
                if(f.simple && reflective)
                    f.Quad(Panel(i,.31f)*1.015f,Panel(i+1,.31f)*1.015f,Panel(i+1,.41f)*1.015f,
                        Panel(i,.41f)*1.015f,a+b,edge);
                if(straw)
                {
                    var tip=(e+g)*.5f+Vector3.down*((i&1)==0?.077f:.046f);
                    f.Tri(e,g,tip,a+b,shade);
                    if(!f.simple && i%2==0)
                    {
                        f.Beam(Shoulder(i),a,.007f,.007f,light);
                        f.Beam(a,Panel(i,.31f),.007f,.007f,light);
                    }
                }
            }
            if(f.simple)return;
            for(int i=0;i<=sides;i+=sides)
            {
                var a=Collar(i);var b=Shoulder(i);var c=Panel(i,0);
                f.Beam(a,Yoke(i),.011f,.012f,edge);
                f.Beam(Yoke(i),b,.011f,.012f,edge);
                f.Beam(b,c,.012f,.013f,edge);
                f.Beam(c,Panel(i,.31f),.010f,.011f,edge);
                f.Beam(Panel(i,.31f),Panel(i,.66f),.010f,.011f,edge);
                f.Beam(Panel(i,.66f),Panel(i,1),.010f,.011f,edge);
            }
            f.Beam(Panel(0,0),Panel(sides,0),.018f,.022f,edge);
            uint clasp=shell?0xecebe4u:0xc69856u;
            f.Box(0,.010f,.173f,.036f,.027f,.012f,clasp);
            f.Box(0,.016f,.179f,.021f,.015f,.006f,edge);
        }
    }
}
