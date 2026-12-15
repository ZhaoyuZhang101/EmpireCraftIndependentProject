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
            int sides=f.simple?8:16;
            for(int i=0;i<sides;i++)
            {
                float a=i*2*Mathf.PI/sides,b=(i+1)*2*Mathf.PI/sides;
                var p=FoldAt(a,.123f,.184f,.184f);
                var q=FoldAt(b,.123f,.184f,.184f);
                var r=FoldAt(a,.023f,.351f,.351f);
                var s=FoldAt(b,.023f,.351f,.351f);
                var tip=Vector3.up*.226f;
                uint cane=(i&1)==0 ? body : light;
                f.Tri(tip,p,q,Vector3.up,cane);
                f.Quad(p,q,s,r,Vector3.up,cane);
                f.Quad(r,s,s-Vector3.up*.018f,r-Vector3.up*.018f,r+s,edge);
                if(f.simple)continue;
                f.Tri(tip-Vector3.up*.015f,r-Vector3.up*.018f,s-Vector3.up*.018f,Vector3.down,body);
                f.Quad(FoldAt(a,.077f,.268f,.268f),FoldAt(b,.077f,.268f,.268f),
                    FoldAt(b,.068f,.285f,.285f),FoldAt(a,.068f,.285f,.285f),Vector3.up,edge);
            }
            if(f.simple)return;
            f.Round(0,.208f,0,.039f,.039f,.024f,.62f,edge);
            for(int side=-1;side<=1;side+=2)
                f.Beam(new Vector3(side*.13f,.073f,0),new Vector3(0,-.157f,.082f),.008f,.008f,edge);
        }

        // Leave a face opening. The brow shades the forehead, while the
        // two side panels hang behind the jaw instead of covering the eyes.
        static void HeadWrap(Form f,RainCloth cloth,uint body,uint light,uint edge)
        {
            bool linen=cloth==RainCloth.Flax;
            float depth=linen?.143f:.171f;
            int sides=f.simple?8:12;
            f.Round(0,.006f,0,.137f,depth,.073f,.95f,body,sides);
            f.Round(0,.079f,0,.131f,depth*.95f,.046f,.61f,light,sides);
            f.Round(0,.012f,.008f,.141f,depth+.011f,.018f,1,edge,sides);
            if(!f.simple)
            {
                f.Round(0,.125f,0,.080f,depth*.58f,.012f,.32f,body);
                if(linen)f.Round(0,.049f,0,.141f,depth,.016f,1,light,12);
            }
            Vector3 Drape(int i,float t)
            {
                float a=.80f+(2*Mathf.PI-1.6f)*i/sides;
                float length=linen?.286f:.212f;
                var p=FoldAt(a,.034f-t*length,.133f+t*.028f,depth+t*.024f);
                p.z-=t*.037f;
                return p;
            }
            for(int i=0;i<sides;i++)
            {
                var a=Drape(i,0);var b=Drape(i+1,0);
                var c=Drape(i,.90f);var d=Drape(i+1,.90f);
                f.Quad(a,b,d,c,a+b,linen && (i&1)==0?light:body);
                f.Quad(c,d,Drape(i+1,1),Drape(i,1),a+b,edge);
            }
            if(f.simple)return;
            for(int side=0;side<=sides;side+=sides)
                f.Beam(Drape(side,0),Drape(side,1),.016f,.016f,edge);
        }

        static void RainMantle(Form f,RainCloth cloth,uint body,uint light,uint edge)
        {
            bool straw=cloth==RainCloth.Reed;
            int sides=f.simple?8:16;
            Vector3 Panel(int i,float t)
            {
                float a=.21f+(2*Mathf.PI-.42f)*i/sides;
                float back=.5f*(1-Mathf.Cos(a));
                float drop=cloth switch
                {
                    RainCloth.Waxed=>.78f+.11f*back,
                    RainCloth.Shell=>.44f+.11f*back,
                    _=>.16f+.37f*back*back
                };
                float fold=(i&1)==0 ? .019f : 0;
                var p=FoldAt(a,.023f-t*drop,.286f+t*(.033f+fold),.165f+t*(.042f+fold));
                p.z-=t*.064f;
                return p;
            }
            Vector3 Collar(int i)=>FoldAt(.21f+(2*Mathf.PI-.42f)*i/sides,.139f,.119f,.116f);
            for(int i=0;i<sides;i++)
            {
                var a=Panel(i,0);var b=Panel(i+1,0);
                var c=Panel(i,.91f);var d=Panel(i+1,.91f);
                var e=Panel(i,1);var g=Panel(i+1,1);
                var shade=(i&1)==0?light:body;
                f.Quad(Collar(i),Collar(i+1),b,a,Vector3.up,shade);
                f.Quad(a,b,d,c,a+b,body);
                f.Quad(c,d,g,e,a+b,edge);
                if(cloth==RainCloth.Shell && edge is 0xf6efbe or 0xcbebbf)
                    f.Quad(Panel(i,.31f)*1.015f,Panel(i+1,.31f)*1.015f,Panel(i+1,.41f)*1.015f,
                        Panel(i,.41f)*1.015f,a+b,edge);
                if(straw)
                {
                    var tip=(e+g)*.5f+Vector3.down*((i&1)==0?.077f:.046f);
                    f.Tri(e,g,tip,a+b,shade);
                    if(!f.simple)f.Beam(a,e,.013f,.013f,shade);
                }
            }
            if(f.simple)return;
            f.Beam(Collar(0),Panel(0,0),.018f,.018f,edge);
            f.Beam(Collar(sides),Panel(sides,0),.018f,.018f,edge);
            f.Beam(Panel(0,0),Panel(sides,0),.019f,.019f,edge);
            f.Box(0,.013f,.17f,.045f,.027f,.017f,cloth==RainCloth.Shell?0xecebe4u:0xc69856u);
        }
    }
}
