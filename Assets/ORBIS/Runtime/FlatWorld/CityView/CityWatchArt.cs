using System.Collections.Generic;
using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal enum WatchPiece
    {
        Scorched, Shell, Ruin, Scaffold, Materials, Hearth,
        Grille, Windlass, Bell, Bridge, Chain, Pier, Arcade, Passage, Moat, GuardLanding, WaterGate,
        Cresset, Bastion, Keep, BeaconPlinth, DrainArch, SalvagePlanks, WatchFire,
        Pole, Lamp, Lantern, Clapper, Lighter, PatrolTrim, Headlamps, TailLamps, Beacons, Neon, Foundry, RoofLight,
        Derrick, Sheave, Cable, Sling, Plank, Ashlar, Ration, Course, Hod, Rushes, LooseDebris, FallenFooting
    }

    internal static partial class CityWatchArt
    {
        const int Soot=0x342b27, Charred=0x504135, Hide=0x977049, Wood=0x764932,
            Bronze=0xb48446, Iron=0x413e39, Slate=0x494850, Limestone=0xc8b99e|Masonry;

        internal static Mesh Build(WatchPiece piece,int variation, Region region,bool close)
        {
            var b=new CityStreetCraft();
            switch(piece)
            {
                case WatchPiece.Scorched:
                case WatchPiece.Shell:
                case WatchPiece.Ruin:
                    Wreckage(b,(int)piece+1,variation,region,close);
                    break;
                case WatchPiece.Scaffold: Staging(b,close); break;
                case WatchPiece.Materials: Supplies(b); break;
                case WatchPiece.Hearth:
                    b.Drum(0,0,0,.52f,.095f,.43f,0x3c2822,9,0x5a3629);
                    b.Drum(0,.085f,0,.39f,.047f,.25f,0xec6820|LED,7,0xba3c0a|LED);
                    for (int n=0;n<3;n++)
                    {
                        float t=n*2.094395f;
                        b.Beam(new Vector3(Mathf.Cos(t)*.53f,.085f,Mathf.Sin(t)*.53f),
                            new Vector3(Mathf.Cos(t+.7f)*.08f,.29f,Mathf.Sin(t+.7f)*.08f),.127f,.115f,Charred);
                    }
                    break;
            }
            if(piece>=WatchPiece.Grille && piece<=WatchPiece.WatchFire)
                Fortification(b,piece,variation,region,close);
            else if(piece==WatchPiece.LooseDebris)
                LooseDebris(b,variation,region,close);
            else if(piece==WatchPiece.FallenFooting)
                FallenFooting(b,variation,region,close);
            else if (piece==WatchPiece.Rushes)
                RiverRushes(b,variation);
            else if (piece>=WatchPiece.Derrick)
                Reconstruction(b,piece,variation,region,close);
            else if (piece>=WatchPiece.Pole)
                Lighting(b,piece,variation,region,close);
            if((piece<=WatchPiece.Ruin || piece==WatchPiece.LooseDebris) && (variation&32)!=0)
                b.MirrorLocalX();
            return b.Finish("Town · "+piece+" · "+variation);
        }

        static void Wreckage(CityStreetCraft b,int stage,int pattern,Region region,bool close)
        {
            int style=pattern&7,lot=(pattern>>3)&3;
            bool timber=style==0, concrete=style>=4;
            bool eastern=region is Region.East or Region.Japan;
            int brick=timber?0x775335 : concrete?Masonry|0x918a83 :
                region is Region.Terrace or Region.Earth ? Masonry|0x9d7656 :
                region==Region.Mediterranean ? Masonry|0xaa7151 : Masonry|0x85766a;
            int frame=concrete?0x413e40:0x614735;
            int tile=timber ? 0x967443 : concrete ? 0x686966 : eastern?0x353e49:
                region is Region.Mediterranean or Region.Terrace ? 0x985c43:0x534e49;
            // An intact footprint and the same sill positions are shared between
            // all stages. Keep a dry path between the front posts for the crew.
            b.Box(0,0,0,9.84f,.18f,8.8f,0x655c52,9.65f,8.62f);
            b.Box(0,.18f,0,9.54f,.09f,8.53f,0x473d36);
            if(close)BurntFloor(b,lot,stage);
            int bays=close ? 9 : 5;
            for(int i=0;i<bays;i++)
            {
                float u=(i+.5f)/bays;
                float x=9.4f*(u-.5f);
                float noise=(i*7+3+lot*3)%5*.144f;
                float back=stage==1?3.9f:stage==2?3.8f-u*2.35f+noise:2.3f*(1-u)+noise;
                b.Box(x,.27f,4.12f,9.41f/bays,back,.39f,i%3==1?brick:timber?Wood:brick,9.36f/bays,.31f);
                if(Mathf.Abs(x)-4.71f/bays<.81f)continue;
                float front=stage==1 ? (u<.4f?3.8f:1f+noise) : stage==2?Mathf.Max(.23f,1.71f-u*2+noise):.28f+noise*.32f;
                b.Box(x,.27f,-4.07f,9.41f/bays,front,.37f,i%2==1 && u>.4f ? Charred:brick,9.28f/bays,.29f);
                if(front>2.5f && close)
                {
                    b.Box(x,1.68f,-4.28f,.71f,1.1f,.12f,Soot);
                    b.Box(x,1.63f,-4.33f,.84f,.09f,.2f,frame);
                    b.Box(x,1.75f,-4.37f,.06f,.75f,.05f,Wood);
                }
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                float h=sign<0?stage==1?3.87f:stage==2?2.25f:.91f:stage==1?1.25f:.47f;
                b.Box(sign*4.59f,.25f,0,.38f,h,8.13f,brick,.31f,7.85f);
                for (int n=0;n<=2;n++)
                {
                    float postHeight=stage==1 ? 4.08f :
                        sign<0 && n>0 ? (stage==2?3.98f:2.49f) : .95f+.61f*((n*3+sign+2)%4);
                    b.Box(sign*4.48f,.28f,n*3.91f-3.91f,.23f,postHeight,.26f,frame);
                }
            }
            if(stage<=2)
            {
                b.Beam(new Vector3(-4.72f,4.28f,4.03f),new Vector3(4.58f,stage==1?4.21f:1.67f,3.74f),.24f,.3f,frame);
                b.Beam(new Vector3(-4.64f,4.26f,-4),new Vector3(1.28f,stage==1?3.92f:.48f,-3.6f),.29f,.33f,Charred);
                float remaining=stage==1?4.34f:1.81f;
                // Surviving roof courses end at different lengths. The exposed
                // rafters and missing ridge make the damage visible from above.
                for(int sign=-1;sign<=1;sign+=2)
                {
                    int rows=close?9:4;
                    for(int i=0;i<rows;i++)
                    {
                        float d=4.47f/rows;
                        // Mirror the half-course, never the whole ridge strip.
                        // The old pair of coplanar boards flickered in motion.
                        float len=remaining+.347f*((i*3+sign+7+lot)%4);
                        RoofCourse(b,sign>0?i*d:-(i+1)*d,d,len,concrete,(i+lot)%4==1?Charred:tile);
                    }
                    for(int i=0;i<4;i++)
                    {
                        float x=-4.42f+i*2.61f;
                        float y=i<2||stage==1?4.15f:1.72f;
                        b.Beam(new Vector3(x,y+(concrete?0:1.45f),0),
                            new Vector3(x+(i>1?.4f:0),i>1 && sign<0?.6f:y,4.1f*sign),.23f,.19f,i<2?frame:Soot);
                    }
                }
            }
            // The diagonal lintel lands inside the side room. The middle of
            // the street door stays clear in both detail levels.
            b.Beam(new Vector3(-4.42f,stage==3?2.53f:3.94f,3.74f),
                new Vector3(.46f+lot*.294f,.393f,1.17f+.32f*lot),.33f,.31f,Soot);
            b.Beam(FallenBeam(lot,0),FallenBeam(lot,1),.3f,.21f,Charred);
            float partition=-2.67f+.383f*lot;
            for(int i=0;i<(close?5:2);i++)
            {
                float step=close?.593f:1.481f;
                float height=.173f+(i*3+lot)%4*.111f+(3-stage)*.245f;
                b.Box(partition,.27f,.955f+(i+.5f)*step,.225f,height,step,brick,.154f,step*.95f);
            }
            b.Box(-3.06f,.27f,-1.21f,2.813f,.284f+(3-stage)*.494f,.19f,brick);
            if(close)
            {
                float x=lot%2==0?-3.62f:-2.718f;
                // A hearth, its pot rim and half of a fallen shelf, still on
                // the old section of the floor after the crew clears the ash.
                b.Box(x,.264f,-2.19f,1.298f,.619f,1.103f,brick,1.175f,.981f);
                b.Box(x,.878f,-2.19f,1.195f,.069f,1.012f,Charred);
                b.Drum(x,.934f,-2.208f,.313f,.119f,.344f,Soot,9);
                b.Drum(x,1.043f,-2.208f,.349f,.037f,.311f,Iron,9);
                b.Box(x,.373f,-2.742f,.467f,.34f,.039f,Soot);
                for(int s=-1;s<=1;s+=2)
                    b.Beam(new(2.79f+s*.738f,.323f,3.15f),new(2.097f+s*.738f,1.22f,3.942f),
                        .096f,.093f,concrete?Iron:Soot);
                for(int i=0;i<3;i++)
                    b.Box(2.782f-i*.29f,.318f+i*.37f,3.149f+i*.337f,1.56f,.072f,.349f,
                        concrete?Slate:Charred);
            }
        }

        static void RoofCourse(CityStreetCraft b,float z,float step,float length,bool concrete,int color)
        {
            // Match both elevations along a pitch. A stack of horizontal
            // beams leaves daylight between rows when the far mesh has
            // fewer courses. The broken edge is cut back at either scale.
            Vector3 Point(float d)=>new(-4.89f,4.292f+(concrete?0:1.42f*(1-Mathf.Abs(d)/4.47f)),d);
            var a=Point(z);var c=Point(z+step);
            var edge=Vector3.right*length;
            var t=Vector3.up*(concrete?.161f:.143f);
            var p=a+edge;var q=c+edge;
            b.Face(a,c,q,p,color);
            b.Face(a-t,p-t,q-t,c-t,Charred);
            b.Face(a,p,p-t,a-t,color);
            b.Face(p,q,q-t,p-t,Charred);
            b.Face(q,c,c-t,q-t,color);
            b.Face(c,a,a-t,c-t,color);
        }

        internal static Vector3 FallenBeam(int lot,float phase) => Vector3.Lerp(
            new Vector3(1.31f+.286f*lot,.392f,-2.87f),new Vector3(4.54f,.612f+.136f*lot,.31f),phase);

        internal static Vector3 BurnMark(int lot,int k) => new(
            (k==0?-1.88f:2.08f)+.16f*(lot-1),.276f+k*.002f,(k==0?-.08f:1.064f)+.254f*Mathf.Sin(lot+k));

        static void BurntFloor(CityStreetCraft b,int lot,int stage)
        {
            // Flat facets are part of the foundation mesh, so they take the
            // same sun, cloud and night lighting as the bricks around them.
            for(int k=0;k<2;k++)
            {
                var root=BurnMark(lot,k);
                Vector3 Tip(int i)
                {
                    float a=(i%11)*.571198664f+.611f*lot;
                    float r=.928f+stage*.207f+.424f*Mathf.Sin(a*5+lot);
                    return root+new Vector3(r*Mathf.Cos(a),0,1.285f*r*Mathf.Sin(a));
                }
                for(int i=0;i<11;i++)
                {
                    var a=Tip(i);var c=Tip(i+1);
                    var p=Vector3.Lerp(root,a,.597f);var q=Vector3.Lerp(root,c,.597f);
                    b.Face(root,q,p,p,0x28211f);
                    b.Face(p,q,c,a,i%3==0?0x3a312b:0x372f29);
                }
            }
        }

        // A separate instanced pile can settle away as paid workers clear
        // a lot. Keep the same bricks and bearings as the zoom changes.
        static void LooseDebris(CityStreetCraft b,int pattern,Region region,bool close)
        {
            int style=pattern&7,lot=(pattern>>3)&3;
            var (stone,dark,_)=CityStreetRampartArt.Palette(region);
            int rubble=style==0?Wood:style>=4?Masonry|0x8d8d88:stone;
            int roof=style==0?Hide:style>=4?Iron:region is Region.East or Region.Japan?
                0x555459:region is Region.Mediterranean or Region.Terrace?0xa96144:0x855538;
            int stones=close?39:16;
            for(int i=0;i<stones;i++)
            {
                int k=(i*19+lot*11)%59;
                float a=k*2.459f+lot*.19f;
                float x=3.932f*Mathf.Cos(a)*(.56f+.44f*(k%5)*.25f);
                float z=3.474f*Mathf.Sin(k*3.705f+lot);
                if(z<-.692f && Mathf.Abs(x)<1.319f)continue;
                float size=(i<16?.423f:.19f)+(k%5)*.081f;
                int col=i%5==0?Soot:i%3==0?roof:i%2==1?rubble:style==0?Charred:dark;
                float h=size*(.34f+.119f*(k%6));
                b.Box(x,0,z,size,h,size*.769f,col,size*.759f,size*.54f);
                if(!close || i%2!=0)continue;
                var centre=new Vector3(x,h+.051f,z);
                var edge=new Vector3(size*.46f*Mathf.Cos(a),0,size*.36f*Mathf.Sin(a));
                b.Beam(centre-edge,centre+edge,.103f,size*.42f,i%4==0?roof:Charred);
            }
            for(int i=0;i<(close?7:3);i++)
            {
                float z=-1.403f+i*.737f;
                var a=new Vector3(-3.829f+.293f*(i%3),.069f,z);
                var c=new Vector3(-1.31f+.087f*lot,.41f+.11f*(i%2),z+.573f*Mathf.Sin(i+lot));
                b.Beam(a,c,.132f,.158f,i%3==0?Charred:Soot);
            }
        }

        // A collapsed wall leaves its original footing and two fans of
        // broken masonry. The centre is ground-level soot that walkers can
        // cross. The whole pile settles as one instance on the paid clock.
        static void FallenFooting(CityStreetCraft b,int pattern,Region region,bool close)
        {
            int tier=pattern&7,shape=(pattern>>3)&3;
            bool wood=tier==1,sand=region is Region.Earth or Region.Terrace;
            float depth=CityStreetRampartArt.Width(tier);
            var (stone,baseStone,cap)=CityStreetRampartArt.Palette(region);
            int dust=wood?0x624d3a:sand?0x926c4a:0x756757;
            int coal=wood?0x35251e:sand?0x533828:0x443832;
            var root=new Vector3((shape-1.5f)*.133f,.016f,.051f);
            Vector3 Shore(int index)
            {
                float a=index%20*(Mathf.PI*.1f);
                float r=.947f+.051f*Mathf.Sin(9*a+shape*.81f);
                return new Vector3(4.89f*r*Mathf.Cos(a),-.009f,
                    (depth*.55f+.203f)*r*Mathf.Sin(a)+.087f*Mathf.Sin(5*a+shape));
            }
            for(int i=0;i<20;i++)
            {
                var a=Shore(i);var c=Shore(i+1);
                var p=Vector3.Lerp(root,a,.66f);var q=Vector3.Lerp(root,c,.66f);
                b.Face(root,q,p,p,(i+shape)%5==0?Charred:coal);
                b.Face(p,q,c,a,(i+shape)%4==0?Charred:dust);
            }
            // Narrow spans and gate thresholds have no spare shoulder.
            if((pattern&32)!=0)return;
            for(int side=-1;side<=1;side+=2)
            {
                float bias=(shape+side+2)%3-.86f;
                float lean=(shape%2==0?1:-1)*side;
                b.Drum(side*3.54f,-.013f,bias*.131f,.966f,.448f,.42f,coal,7,dust);
                for(int j=0;j<(close?16:6);j++)
                {
                    int k=(j*7+shape*5+side*3+21)%29;
                    float a=k*2.39f;
                    float x=side*(2.71f+.266f*(k%6));
                    float z=Mathf.Sin(a)*(depth*.405f+.32f);
                    float r=(j<6?.285f:.114f)+(k%4)*.047f;
                    float rise=(j<6?.38f:.11f)+.047f*(k%5);
                    int colour=wood?k%3==0?Wood:Charred:k%3==0?stone:k%3==1?baseStone:cap;
                    b.Drum(x,-.014f,z,r,rise,r*.71f,colour,5,k%2==0?dust:coal);
                    if(j<6)
                    {
                        var p=new Vector3(x,rise+.028f,z);
                        var axis=new Vector3(.247f*Mathf.Cos(a),.034f,.28f*Mathf.Sin(a));
                        b.Beam(p-axis,p+axis,.137f,.218f,colour);
                    }
                }
                b.Beam(new Vector3(side*4.012f,.68f+.055f*bias,-depth*.268f*lean),
                    new Vector3(side*2.53f,.133f,depth*.49f*lean),.185f,.187f,Soot);
                if(!close)continue;
                b.Beam(new Vector3(side*3.71f,.52f,-depth*.387f*lean),
                    new Vector3(side*2.496f,.124f,-depth*.401f*lean),.14f,.113f,Charred);
            }
        }

        static void Staging(CityStreetCraft b,bool close)
        {
            for(int n=-2;n<=2;n++)
            {
                float x=n*2.15f;
                b.Box(x,.02f,0,.113f,4.8f,.13f,Hide);
                b.Box(x,.02f,1.09f,.113f,4.8f,.13f,Wood);
                if(n<2)
                {
                    b.Beam(new Vector3(x,.23f,0),new Vector3(x+2.15f,2.46f,0),.09f,.08f,Wood);
                    b.Beam(new Vector3(x,2.46f,0),new Vector3(x+2.15f,4.67f,0),.09f,.08f,Wood);
                }
                if (!close) continue;
                for(int s=1;s<=2;s++)
                    b.Box(x,s*1.77f-.15f,.54f,.15f,.12f,1.39f,Charred);
            }
            for(int level=1;level<=2;level++)
            {
                b.Box(0,level*1.77f,0.54f,8.94f,.16f,1.25f,0xae8862);
                b.Box(0,level*1.77f+1f,0,8.85f,.11f,.11f,Hide);
            }
            if(!close)return;
            for(int sign=-1;sign<=1;sign+=2)
                b.Beam(new Vector3(-3.35f+sign*.35f,.06f,-.97f),new Vector3(-3.35f+sign*.35f,3.92f,-.03f),.1f,.08f,Wood);
            for(int i=1;i<13;i++)b.Box(-3.35f,i*.30f,-.98f+.072f*i,.79f,.08f,.075f,Hide);
        }

        static void Supplies(CityStreetCraft b)
        {
            for(int i=0;i<5;i++)b.Box(.04f*(i%2),.05f+i*.13f,0,1.63f,.112f,.46f,i%2==1?0xb68b5e:Hide);
            for(int s=-1;s<=1;s+=2)b.Box(s*.45f,.045f,0,.086f,.69f,.49f,Charred);
            for(int j=0;j<3;j++)for(int i=0;i<3-j;i++)
                b.Box((i-1+j*.5f)*.43f,.03f+j*.24f,.53f,.412f,.224f,.41f,Limestone);
        }
    }

    internal sealed partial class LivingCitySurface
    {
        readonly Dictionary<int,Mesh> watchArt=new();
        Mesh WatchModel(WatchPiece piece,int variation=0,bool detail=false)
        {
            var cache=districtOwner!=null && districtOwner.region==region ? districtOwner.watchArt : watchArt;
            int key=(((int)piece<<8)+variation)*2+(detail?1:0);
            if (!cache.TryGetValue(key,out var mesh) || !mesh)
            {
                BuiltModel();
                cache[key]=mesh=CityWatchArt.Build(piece,variation,region,detail);
            }
            return mesh;
        }
        void ReleaseWatchArt()
        {
            foreach(var mesh in watchArt.Values)ReleaseModel(mesh);
            watchArt.Clear();
        }
    }
}
