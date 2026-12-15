using System.Collections.Generic;
using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal enum WatchPiece
    {
        Scorched, Shell, Ruin, Scaffold, Materials, Hearth,
        Grille, Windlass, Bell, Bridge, Chain, Pier, Arcade, Passage, Moat, WaterGate,
        Cresset, Bastion, Keep, BeaconPlinth, DrainArch, SalvagePlanks, WatchFire,
        Pole, Lamp, Lantern, Clapper, Lighter, PatrolTrim, Headlamps, TailLamps, Beacons, Neon, Foundry, RoofLight,
        Derrick, Sheave, Cable, Sling, Plank, Ashlar, Ration, Course, Hod, Rushes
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
            else if (piece==WatchPiece.Rushes)
                RiverRushes(b,variation);
            else if (piece>=WatchPiece.Derrick)
                Reconstruction(b,piece,variation,region,close);
            else if (piece>=WatchPiece.Pole)
                Lighting(b,piece,variation,region,close);
            return b.Finish("Town · "+piece+" · "+variation);
        }

        static void Wreckage(CityStreetCraft b,int stage,int style,Region region,bool close)
        {
            bool timber=style==0, concrete=style>=4;
            bool eastern=region is Region.East or Region.Japan;
            int brick=timber?0x775335 : concrete?Masonry|0x918a83 :
                region is Region.Terrace or Region.Earth ? Masonry|0x9d7656 :
                region==Region.Mediterranean ? Masonry|0xaa7151 : Masonry|0x85766a;
            int frame=concrete?0x413e40:0x614735;
            int tile=timber ? 0x967443 : eastern?0x353e49:region==Region.Mediterranean?0x985c43:0x534e49;
            // An intact footprint and the same sill positions are shared between
            // all stages. Keep a dry path between the front posts for the crew.
            b.Box(0,0,0,9.84f,.18f,8.8f,0x655c52,9.65f,8.62f);
            b.Box(0,.18f,0,9.54f,.09f,8.53f,0x473d36);
            int bays=close ? 9 : 5;
            for(int i=0;i<bays;i++)
            {
                float u=(i+.5f)/bays;
                float x=9.4f*(u-.5f);
                float noise=(i*7+3)%5*.144f;
                float back=stage==1?3.9f:stage==2?3.8f-u*2.35f+noise:2.3f*(1-u)+noise;
                b.Box(x,.27f,4.12f,9.41f/bays,back,.39f,i%3==1?brick:timber?Wood:brick,9.36f/bays,.31f);
                if (u>.39f && u<.64f) continue;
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
                        float z=i*d;
                        float h=4.21f+(concrete?0:1.42f*(1-z/4.47f));
                        float len=remaining+.37f*((i*3+sign+7)%4);
                        var a=new Vector3(-4.89f,h,z*sign);
                        var c=a+Vector3.right*len;
                        b.Beam(a,c,.115f,d+.068f,i%4==1 ? Charred:tile);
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
            b.Beam(new Vector3(-4.42f,stage==3?2.53f:3.94f,3.74f),new Vector3(.8f,.51f,1.47f),.33f,.31f,Soot);
            b.Beam(new Vector3(.3f,.55f,-2.96f),new Vector3(4.59f,1.39f,.31f),.3f,.21f,Charred);
            int stones=close ? 18+stage*15 : 9+stage*5;
            for(int i=0;i<stones;i++)
            {
                int k=i*19%59;
                float x=3.99f*Mathf.Cos(k*2.49f), z=3.77f*Mathf.Sin(k*3.7f);
                if (z<-.8f && Mathf.Abs(x)<.8f) continue;
                float size=.28f+(k%5)*.117f;
                int col=i%5==0?Soot:i%3==0?0x907864:i%2==1?brick:0x55483d;
                b.Box(x,.26f,z,size,.19f+((i*3)%7)*.114f,size*.89f,col,size*.48f,size*.58f);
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
