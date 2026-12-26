using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    // Architectural pieces are batched into one mesh per exposed storey plus
    // four independently retractable walls. Coordinates are in a 10 x 8 m bay
    // facing local -Z. Only the bay's footprint adapts to its cadastral lot;
    // doors, tables and the original Han rig keep their real-world heights.
    internal sealed partial class CityInteriorArt
    {
        readonly CityStreetCraft m=new();
        readonly CityInteriorUse use;
        readonly uint seed;
        readonly int era, floor, floors;
        readonly int sides;
        readonly float entry;
        readonly bool longHall;
        readonly bool modern, timber, waterMill;
        readonly int trim, body, accent, textile, floorA, floorB;
        const int Pine=0xb27a4b, Oak=0x855336, Walnut=0x53352b, Straw=0xdbac64, InkBlue=0x364953,
            Porcelain=0xe6e5da, Canvas=0xe2cbae, Bronze=0xbf8840, Rail=0x505862, Steel=0x85959b,
            Glass=0x8cb9c5, Coal=0x332e32, Teal=0x407779, Terra=0xb5583f, Cream=0xefe1c5,
            Flour=0xf4dfab, Apple=0xd05239, Leaf=0x58804b, Warm=CityStreetCraft.Light|0xffcd76, Bulb=LED|0xffebbe;
        static readonly int[] vols={0x8e3733,0x345862,0xb37e3a,0x71495c,0x87946b,0x41547c,0xc8a976,0x633539};
        static readonly int[] rugs={0x9f3e36,0x305a71,0x69825f,0x5c3b53,0x237675,0xb96e36};
        static readonly int[] washed={0x8ca795,0x618898,0x497b77,0xc59072,0x6c7894,0xb9a784};
        static readonly int[] cultures={0x9d3827,0x446675,0xa65932,0x9a3530,0x5d455e,0x376780,0x76522e,
            0x29786f,0xaf733b,0x913855,0x4d7270,0x447c78,0xb56239,0x687343};

        internal CityInteriorArt(CityInteriorUse program,int age,TownArchitecture.AcademyStyle style,uint lotSeed,
            int level,int total,bool waterDriven=false,int polygon=0,float door=0,bool communal=false,
            CityInteriorDeck venue=default,string family=null)
        {
            use=program;era=age;seed=lotSeed;floor=level;floors=total;
            waterMill=waterDriven;
            sides=polygon;entry=door;longHall=communal;deck=venue;
            modern=age>=5 || age==4 && program is not (CityInteriorUse.Residence or CityInteriorUse.Civic);
            timber=!modern && style is TownArchitecture.AcademyStyle.Huaxia or TownArchitecture.AcademyStyle.Japan
                or TownArchitecture.AcademyStyle.Viking or TownArchitecture.AcademyStyle.Slavonic;
            trim=modern ? InkBlue : timber ? 0x633e2b : 0x75584b;
            body=modern ? 0xeae5da : age<=1 ? 0xd6b58c : timber ? 0xe6d3ac : 0xe1ccb4;
            accent=modern ? washed[seed%(uint)washed.Length] : cultures[(int)style%cultures.Length];
            textile=rugs[((seed>>8)+(uint)level)%(uint)rugs.Length];
            bool hard=use is CityInteriorUse.Factory or CityInteriorUse.Depot or CityInteriorUse.Hospital
                or CityInteriorUse.StoneYard or CityInteriorUse.FishShop
                or CityInteriorUse.Supermarket or CityInteriorUse.Metro or CityInteriorUse.Station;
            floorA=hard ? 0xb7bfbd : modern ? 0xd9b996 : era switch {0=>0xa98259,1=>0xba905e,2=>0xc8a37d,3=>0xa67c58,_=>0xa27555};
            floorB=hard ? 0xaab2b0 : modern ? 0xd4ae88 : era switch {0=>0x98714c,1=>0xb28755,2=>0xbe9b73,3=>0x967152,_=>0x926748};
            region=ResidentialStyle.For(family??style.ToString());
            homeDesign=ResidentialStyle.Interior(lotSeed,level);
            var p=region.Paint;
            if(program!=CityInteriorUse.Residence)
            {
                trim=Dye(trim,p.beam,modern?.28f:.65f);
                accent=Dye(accent,p.trim,modern?.45f:.73f);
                body=Dye(body,p.wall,modern?.174f:.41f);
                textile=Dye(rugs[(Suite+Partition*3+(int)region.Family)%rugs.Length],p.roof,.18f);
                floorA=Dye(floorA,hard?p.baseStone:p.wall,hard?.24f:.38f);
                floorB=Dye(floorB,hard?p.baseStone:p.beam,.22f);
                uint course=hard?Suite switch {0=>0xa3b4bd,1=>0xd0d5c8,2=>0xb1c5bf,3=>0xc8bdad,_=>0x8c999e}:
                    Suite switch {0=>p.beam,1=>0xcc9966,2=>p.baseStone,3=>0xb67555,_=>0xe0cead};
                floorA=Dye(floorA,course,hard?.35f:.52f);
                floorB=Dye(floorB,course,hard?.39f:.48f);
                return;
            }
            plan=new ResidentialPlan(homeDesign,era,entry);
            trim=Dye(trim,p.beam,modern?.38f:.77f);
            body=Dye(body,p.wall,modern?.26f:.56f);
            accent=Dye(accent,p.trim,modern?.47f:.82f);
            textile=Dye(rugs[(homeDesign+(int)region.Family)%rugs.Length],p.roof,.27f);
            floorA=Dye(floorA,p.wall,.27f);
            floorB=Dye(floorB,p.beam,.15f);
        }

        void Box(float x,float y,float z,float width,float height,float depth,int c) =>
            m.Box(x,y,z,width,height,depth,c);
        void Post(float x,float z,float h,int c,float size=.10f) => Box(x,0,z,size,h,size,c);
        void Bar(float x,float y,float z,float tx,float ty,float tz,float width,int c) =>
            m.Beam(new Vector3(x,y,z),new Vector3(tx,ty,tz),width,width,c);
        void Pot(float x,float y,float z,float r,int color)
        {
            m.Drum(x,y,z,r*.67f,r*.95f,r,color);
            m.Drum(x,y+r*.91f,z,r*1.06f,r*.18f,r*.98f,color);
            m.Drum(x,y+r*1.08f,z,r*.78f,.014f,r*.78f,Walnut);
        }
        void Plant(float x,float y,float z,float size)
        {
            Pot(x,y,z,size,Terra);
            for (int i=0;i<5;i++)
            {
                float a=i*2.4f;
                float vx=Mathf.Sin(a)*size,vz=Mathf.Cos(a)*size;
                var stem=new Vector3(x,y+size,z);
                var leaf=stem+new Vector3(vx,1.18f*size,vz);
                m.Beam(stem,leaf,size*.19f,size*.2f,0x497445);
                m.Beam(leaf,leaf+new Vector3(vx*.67f,size*(.37f+i*.14f),vz*.67f),size*.4f,size*.56f,
                    i%2==0?0x698f4c:0x7d9b5d);
            }
        }
        void Rug(float x,float z,float w,float d,int col)
        {
            Box(x,.003f,z,w,.015f,d,col);
            Box(x,.018f,z,w-.16f,.006f,d-.16f,0xe0ba7c);
            Box(x,.024f,z,w-.23f,.005f,d-.23f,col);
            for(int side=-1;side<=1;side+=2)
            for(int j=0;j<6;j++)
            {
                float xx=x+(j/5f-.5f)*(w-.18f);
                Box(xx,.006f,z+side*(d*.5f+.04f),.08f,.015f,.105f,Canvas);
            }
        }
        void Table(float x,float z,float w,float d,float h=.77f,int col=Pine)
        {
            if(use!=CityInteriorUse.Residence && h>.34f && w>.59f && d>.41f)
            {
                WorkTableBase(x,z,w,d,h);
                WorkSurface(x,z,w,d,h,col);
                return;
            }
            for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                Post(x+i*(w*.5f-.105f),z+j*(d*.5f-.105f),h-.06f,modern?Rail:Oak,.09f);
            Box(x,h-.164f,z,w-.16f,.09f,d-.16f,modern?Steel:Walnut);
            Box(x,h-.082f,z,w,.082f,d,col);
        }
        void Stool(float x,float z,int face=0)
        {
            Table(x,z,.49f,.48f,.433f,modern?accent:Oak);
            if (face==0) return;
            float rise=use==CityInteriorUse.Residence?.52f:.48f+Suite*.052f;
            for(int i=-1;i<=1;i+=2) Box(x+i*.189f,.405f,z-.212f*face,.067f,rise,.07f,trim);
            if(use==CityInteriorUse.Residence)
                Box(x,.711f,z-.212f*face,.452f,.17f,.07f,modern?accent:Oak);
            else ChairBack(x,z-.212f*face,false);
        }
        void Book(float x,float y,float z,int color)
        {
            Box(x,y,z,.32f,.058f,.24f,color);
            Box(x+.02f,y+.01f,z,.31f,.038f,.245f,Cream);
        }
        void Bowl(float x,float y,float z,int food=Straw)
        {
            m.Drum(x,y,z,.092f,.096f,.161f,Porcelain);
            m.Drum(x,y+.096f,z,.149f,.031f,.084f,food,7);
        }
        void Cup(float x,float y,float z,bool empty=false)
        {
            m.Drum(x,y,z,.059f,.134f,.075f,Porcelain,7);
            m.Drum(x,y+.135f,z,.059f,.005f,.059f,empty?0xbab8aa:Walnut,7);
            Box(x+.076f,y+.03f,z,.04f,.063f,.044f,Porcelain);
        }
        void Books(float x,float y,float z,float width,int rows=3)
        {
            float h=rows*.39f+.10f;
            Box(x,y+h*.5f-.03f,z+.15f,width,.07f,.11f,Walnut);
            Box(x,y,z+.117f,width,h,.113f,Walnut);
            for(int i=-1;i<=1;i+=2)Box(x+i*(width*.5f-.035f),y,z,.073f,h,.37f,Oak);
            if(use!=CityInteriorUse.Residence && y+h<2.48f)
                CaseHead(x,y+h,z,width,.34f);
            int n=Mathf.Max(2,Mathf.FloorToInt((width-.18f)/.125f));
            for (int row=0;row<=rows;row++)
            {
                float yy=y+row*.39f;
                Box(x,yy,z,width,.065f,.4f,Pine);
                if(row==rows) break;
                for (int j=0;j<n;j++)
                {
                    int k=(int)((seed+(uint)row*3+(uint)j*13)&7);
                    float xx=x+(j-(n-1)*.5f)*.125f;
                    if(k==5 && !modern)continue;
                    Box(xx,yy+.065f,z-.034f,.108f,.206f+.013f*k,.246f,vols[k]);
                    Box(xx,yy+.11f,z-.158f,.079f,.023f,.008f,Canvas);
                }
            }
        }

        internal int ServiceSide => floor==1 ?
            use==CityInteriorUse.Factory?-1:use==CityInteriorUse.Hospital?1:0 : 0;
        float ServiceGate => use==CityInteriorUse.Hospital?CityInteriorMotion.Emergency.Entrance:-1.384f;
        const float DeliveryWidth=2.254f;

        void Floorboards()
        {
            Box(0,-.176f,0,10,.152f,8,0x765f53);
            if(use==CityInteriorUse.Residence)ResidentialFloor();
            else WorkplaceFloor();
            for (int edge=-1;edge<=1;edge+=2)
            {
                if(ServiceSide==edge)
                {
                    float z=ServiceGate,half=DeliveryWidth*.5f;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        float side=z+sign*half;
                        float centre=(side+4*sign)*.5f;
                        float span=4-sign*side;
                        Box(edge*4.9f,-.05f,centre,.2f,.87f,span,body);
                        Box(edge*4.885f,.795f,centre,.23f,.07f,span,trim);
                        Box(edge*4.884f,.017f,side,.244f,.848f,.087f,Rail);
                        for(int j=0;j<3;j++)Box(edge*4.884f,.142f+j*.268f,side,.249f,.079f,.092f,0xf0b83b);
                        Box(edge*2.894f,.005f,side,3.721f,.013f,.066f,0xeec86a);
                    }
                    Box(edge*4.86f,.002f,z,.276f,.036f,DeliveryWidth,Rail);
                    continue;
                }
                Box(edge*4.9f,-.05f,0,.20f,.87f,8,body);
                Box(edge*4.85f,.004f,0,.18f,.13f,7.81f,trim);
                Box(edge*4.885f,.795f,0,.23f,.07f,8,trim);
            }
            Box(0,-.05f,3.90f,9.64f,.87f,.2f,body);
            Box(0,0,3.85f,9.6f,.115f,.18f,trim);
            Box(0,.795f,3.89f,9.6f,.07f,.23f,trim);
            for (int i=-1;i<=1;i+=2)
            {
                float panel=i*2.81f+entry*.5f,span=4-i*entry;
                Box(panel,-.05f,-3.9f,span,.87f,.2f,body);
                Box(panel,.795f,-3.89f,span,.07f,.23f,trim);
                Box(panel,0,-3.854f,span,.127f,.18f,trim);
                Box(entry+i*.804f,-.05f,-3.9f,.112f,.919f,.219f,trim);
                for(int j=-1;j<=1;j+=2)Box(i*4.876f,0,j*3.882f,.23f,.9f,.227f,trim);
            }
            Box(entry,-.041f,-3.865f,1.5f,.078f,.269f,trim);
            if (floors>1)
            {
                if(use==CityInteriorUse.Residence)fittingsStart=m.IndexCount;
                // Keep the ambulance lane, hoist and dispatch racks clear.
                if(use==CityInteriorUse.Factory)
                {
                    for(int q=0;q<2;q++)Post(4.258f+.436f*q,3.571f,2.77f,InkBlue,.076f);
                    for(int q=0;q<9;q++)Box(4.477f,.091f+q*.301f,3.571f,.503f,.063f,.083f,Steel);
                    return;
                }
                float sign=use==CityInteriorUse.Hospital || entry>0?-1:1;
                for(int i=0;i<5;i++)Box(sign*4.27f,.003f,-3.56f+i*.225f,.91f,.078f+i*.151f,.232f,modern?Steel:Oak);
                Bar(sign*3.82f,.69f,-3.68f,sign*3.82f,1.38f,-2.57f,.059f,trim);
                Post(sign*3.82f,-3.65f,.705f,trim,.06f);Post(sign*3.82f,-2.58f,1.38f,trim,.06f);
                Box(sign*4.28f,.57f,-2.43f,.9f,.25f,.11f,accent);
                int dots=1+(floor-1)%6;
                for(int i=0;i<dots;i++)Box(sign*(3.98f+i*.118f),.616f,-2.496f,.065f,.078f,.032f,Cream);
            }
        }

        int fittingsStart=-1;
        internal int FurnitureStart=>fittingsStart;
        internal CityInteriorAisles Survey(AstarPath engine,Vector3 scale)=>
            m.SurveyRoom(engine,scale,sides,fittingsStart);

        internal Mesh Furnish(float widthScale=1,float depthScale=1,bool keepCpuCopy=false)
        {
            if(deck.Sides>0)GalleryFloor();
            else if(sides>0)RoundFloor();
            else Floorboards();
            if(fittingsStart<0)fittingsStart=m.IndexCount;
            switch (use)
            {
                case CityInteriorUse.Residence:
                    Home();
                    // Never reflect an odd-sided wall. The roof and the
                    // independently rendered window panels keep their phase.
                    if(plan.FlipFront)m.MirrorLocalX(fittingsStart);
                    break;
                case CityInteriorUse.Concert: ConcertHall(); break;
                case CityInteriorUse.Athletics: PracticeCourt(); break;
                case CityInteriorUse.Observation: SkyGallery(); break;
                case CityInteriorUse.StoneYard:
                case CityInteriorUse.Forge: case CityInteriorUse.Weave: case CityInteriorUse.Carpentry:
                case CityInteriorUse.Pottery: case CityInteriorUse.Mill: case CityInteriorUse.Factory:
                case CityInteriorUse.Construction: Workshop(); break;
                case CityInteriorUse.Bakery: case CityInteriorUse.Coffee: case CityInteriorUse.Restaurant:
                case CityInteriorUse.TeaHouse: case CityInteriorUse.Supermarket:
                case CityInteriorUse.Bazaar: Shop();break;
                case CityInteriorUse.Station: case CityInteriorUse.Metro: case CityInteriorUse.Harbour:
                case CityInteriorUse.Parcel: case CityInteriorUse.Depot: case CityInteriorUse.Granary:
                case CityInteriorUse.Farm: case CityInteriorUse.FishShop: Distribution();break;
                default: Services(widthScale,depthScale);break;
            }
            return m.Finish("City / "+use+" E"+era+" · floor "+floor,!keepCpuCopy);
        }

        // The moving part starts on top of the dado. The doors have a real
        // clear opening, so lowering the wall cannot leave a floating lintel.
        internal Mesh UpperWall(int index)
        {
            if(deck.Sides>0)return GalleryWall(index);
            if(sides>0)return RoundWall(index);
            var w=new CityStreetCraft();
            bool across=index%2==0, door=index==0;
            float half=across ? 4.82f : 4.0f;
            void Segment(float x,float width,bool glazed)
            {
                w.Box(x,0,0,width,.17f,.195f,body);
                w.Box(x,1.35f,0,width,.59f,.195f,body);
                if(!glazed)
                {
                    w.Box(x,.167f,0,width,1.19f,.195f,body);
                    return;
                }
                float span=width-.27f;
                for(int i=-1;i<=1;i+=2)
                    w.Box(x+i*(width-.13f)*.5f,.15f,0,.135f,1.24f,.211f,trim);
                if(use==CityInteriorUse.Residence && era<=1)
                {
                    w.Box(x,.161f,0,span,.289f,.14f,body);
                    w.Box(x,1.107f,0,span,.25f,.14f,body);
                    int rails=Mathf.Max(2,Mathf.RoundToInt(span/.265f));
                    for(int j=0;j<rails;j++)
                        w.Box(x+((j+.5f)/rails-.5f)*span,.417f,0,.06f,.73f,.068f,Oak);
                    w.Box(x,.39f,0,width,.103f,.203f,trim);
                    w.Box(x,1.079f,0,width,.094f,.203f,trim);
                    if(era==1)
                    {
                        // Reed blind rolled up above the vent.
                        for(int j=0;j<4;j++)w.Box(x,1.011f+j*.067f,.096f,span,.056f,.081f,Straw);
                        for(int j=-1;j<=1;j+=2)w.Box(x+j*span*.33f,.992f,.154f,.043f,.311f,.047f,Walnut);
                    }
                    return;
                }
                w.Box(x,.164f,0,span,1.19f,.087f,modern?Glass:timber?0xf0d29a:0xbcbda9);
                int panes=Mathf.Clamp(region.Divisions+Partition-2,2,modern?5:8);
                if(era>=2 && span>1.144f)WindowReturn(w,x,span);
                for (int i=1;i<panes;i++)
                    w.Box(x+span*(i/(float)panes-.5f),.164f,0,.046f,1.21f,.135f,trim);
                w.Box(x,.95f,0,span,.051f,.149f,trim);
                w.Box(x,.108f,.014f,width+.05f,.079f,.286f,trim);
                if(era is 2 or 4)w.Box(x,.513f,0,span,.055f,.134f,trim);
                if (use==CityInteriorUse.Residence && era!=2 || use==CityInteriorUse.TeaHouse)
                {
                    for(int i=-1;i<=1;i+=2)
                    {
                        w.Box(x+i*(width*.5f-.16f),.16f,.129f,.23f,1.29f,.081f,accent,.36f,.13f);
                        w.Box(x+i*(width*.5f-.1f),.41f,.196f,.19f,.055f,.074f,Canvas);
                    }
                    w.Box(x,1.413f,.12f,width+.105f,.071f,.108f,trim);
                }
            }
            if(!across && ServiceSide==(index==1?1:-1))
            {
                float centre=ServiceSide*ServiceGate;
                for(int side=-1;side<=1;side+=2)
                {
                    float end=centre+side*DeliveryWidth*.5f;
                    Segment((end+side*half)*.5f,half-side*end,false);
                    w.Box(end,0,0,.117f,1.57f,.244f,Rail);
                }
                w.Box(centre,1.499f,0,DeliveryWidth+.172f,.451f,.222f,body);
                w.Box(centre,1.414f,.023f,DeliveryWidth+.219f,.112f,.279f,trim);
                for(int n=-1;n<=1;n++)w.Box(centre+n*.621f,1.666f,.149f,.399f,.095f,.063f,Bulb);
            }
            else if (door)
            {
                for(int i=-1;i<=1;i+=2)
                {
                    float span=3.96f-entry*i;
                    int count=span>5?2:1;
                    for(int j=0;j<count;j++)Segment(entry+i*(.83f+(j+.5f)*span/count),span/count,span>1);
                    w.Box(entry+i*.804f,0,0,.116f,1.63f,.229f,trim);
                }
                w.Box(entry,1.32f,0,1.62f,.62f,.20f,body);
                w.Box(entry,1.27f,0,1.77f,.136f,.252f,trim);
                w.Box(entry,1.47f,.113f,.88f,.279f,.076f,accent);
            }
            else
            {
                int n=across?4:3;
                float width=2*half/n;
                for (int i=0;i<n;i++) Segment(width*(i+.5f)-half,width-.01f,
                    across ? (i==1 || i==n-2) : i!=1);
            }
            w.Box(0,1.90f,0,2*half,.185f,.221f,trim);
            if(era<=3 && use is CityInteriorUse.Residence or CityInteriorUse.Civic)
            {
                for(int j=-3;j<=3;j++)
                {
                    float u=j*half*.268f;
                    w.Box(u,1.677f,.135f,.133f,.219f,.327f,Oak);
                    if(era==2)w.Box(u,1.808f,.192f,.311f,.093f,.237f,accent);
                }
            }
            w.Box(0,1.804f,.063f,2*half,.102f,.136f,accent);
            for (int i=-1;i<=1;i+=2)w.Box(i*(half-.048f),0,0,.12f,2.05f,.22f,trim);
            if(index==2)CouncilDisplay(w);
            return w.Finish("City / retractable wall "+index);
        }

        internal Mesh Landing(float w,float d,float insideW,float insideD)
        {
            var patio=new CityStreetCraft();
            patio.Box(0,0,0,w,.078f,d,modern?0xa0a6a6:0xa38a6a);
            float gapX=(w-insideW)*.5f,gapZ=(d-insideD)*.5f;
            if (gapX>1.3f)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    float x=side*(w*.5f-gapX*.5f);
                    patio.Box(x,.079f,0,gapX*.53f,.213f,d*.738f,trim);
                    patio.Box(x,.292f,0,gapX*.46f,.046f,d*.715f,0x668151);
                    int n=Mathf.Clamp(Mathf.RoundToInt(d/4.6f),1,9);
                    for(int j=0;j<n;j++)
                    {
                        float z=(j-(n-1)*.5f)*d*.694f/n;
                        patio.Drum(x,.33f,z,.099f,1.291f,.071f,Walnut);
                        patio.Drum(x,1.16f,z,.18f,.71f,Mathf.Min(.753f,gapX*.35f),0x497052,8,0x527857);
                        patio.Drum(x,1.866f,z,Mathf.Min(.753f,gapX*.35f),.78f,.103f,0x69915c,8,0x749459);
                    }
                }
            }
            if(gapZ>1.16f)
            {
                int n=Mathf.Min(12,Mathf.CeilToInt(gapZ/.82f));
                for(int i=0;i<n;i++)patio.Box(0,.079f,-insideD*.5f-(i+.5f)*gapZ/n,
                    2.71f,.058f,gapZ/n-.032f,modern?0xb9b9b2:0xb9a383);
            }
            return patio.Finish("City / atrium walks");
        }

        internal Mesh Understorey()
        {
            if(deck.Sides>0)return GalleryWall(0,true);
            var baseWall=new CityStreetCraft();
            if(sides>0)
            {
                for(int i=0;i<sides;i++)
                {
                    Vector3 a=Corner(i),b=Corner(i+1),u=Vector3.up*2.96f;
                    baseWall.Face(a,a+u,b+u,b,body);
                    baseWall.Beam(a,b,.14f,.109f,trim);
                    baseWall.Beam(a+u,b+u,.138f,.148f,trim);
                    baseWall.Beam(a,a+u,.146f,.148f,Oak);
                }
                return baseWall.Finish("City / lower round storey");
            }
            baseWall.Box(0,0,0,9.86f,2.96f,7.86f,body);
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=-2;i<=2;i++)
                {
                    bool door=i==0 && side<0;
                    baseWall.Box(i*1.88f,door?.02f:.84f,side*3.938f,1.346f,door?2.25f:1.36f,.071f,trim);
                    baseWall.Box(i*1.88f,door?.055f:.96f,side*3.983f,1.119f,door?2.04f:1.12f,.016f,door?accent:Glass);
                    baseWall.Box(i*1.88f,door?.02f:.88f,side*3.987f,.084f,door?2.18f:1.27f,.024f,trim);
                }
                for(int i=-2;i<=2;i++)
                {
                    baseWall.Box(side*4.939f,.838f,i*1.50f,.075f,1.35f,1.05f,trim);
                    baseWall.Box(side*4.981f,.955f,i*1.50f,.035f,1.12f,.88f,Glass);
                }
            }
            baseWall.Box(0,2.795f,0,10,.165f,8,trim);
            return baseWall.Finish("City / lower storey");
        }
    }
}
