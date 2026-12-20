using UnityEngine;
using static Orbis.Flat.CityStreetCraft;
using Region = Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal static partial class CityWatchArt
    {
        static void Fortification(CityStreetCraft b,WatchPiece piece,int tier,Region region,bool close)
        {
            bool east=region is Region.East or Region.Japan;
            bool clay=region is Region.Terrace or Region.Earth;
            int stone=(clay?0xb58761:east?0x898887:0xaa9f91)|Masonry;
            int baseStone=(clay?0x8f6340:east?0x5e5a59:0x796e62)|Masonry;
            int cap=clay?0xd8b68a:east?0xc2b6a4:0xc9c1b2;
            int tile=east?0x344553:clay?0x277c73:region==Region.Mediterranean?0x874438:0x4a4b52;
            int timber=east?0x864128:0x724524;
            float height=CityStreetRampartArt.Height(tier);

            switch(piece)
            {
                case WatchPiece.Grille:
                    for(int i=-7;i<=7;i++)
                    {
                        float x=i*.578f;
                        b.Box(x,.19f,0,.12f,5.23f,.14f,Iron);
                        b.Box(x,0,0,.025f,.24f,.026f,Iron,.16f,.16f);
                        if(close && i%2==0)for(int j=1;j<=4;++j)
                            b.Box(x,j*1.15f,-.129f,.11f,.10f,.057f,Bronze);
                    }
                    for(int i=0;i<=4;i++)
                        b.Box(0,i*1.15f+.07f,0,8.32f,.134f,.21f,Iron);
                    b.Box(0,5.28f,0,8.36f,.19f,.21f,Charred);
                    break;
                case WatchPiece.Windlass:
                    b.Beam(new Vector3(-1.66f,0,0),new Vector3(1.66f,0,0),.31f,.31f,timber);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        for(int j=0;j<6;++j)
                        {
                            float x=sign*(.63f+j*.105f);
                            b.Beam(new Vector3(x,0,0),new Vector3(x+sign*.10f,0,0),.44f,.44f,j%2==0 ? Hide:Wood);
                        }
                        Vector3 previous=Vector3.zero;
                        for(int j=0;j<=10;j++)
                        {
                            float a=j*Mathf.PI*.2f;
                            var tip=new Vector3(sign*1.32f,Mathf.Cos(a)*.58f,Mathf.Sin(a)*.58f);
                            if(j!=0)b.Beam(previous,tip,.087f,.084f,Iron);
                            if(j%2==0)b.Beam(new Vector3(sign*1.32f,0,0),tip,.096f,.09f,Bronze);
                            previous=tip;
                        }
                        b.Beam(previous,new Vector3(sign*1.66f,.58f,0),.11f,.11f,timber);
                    }
                    break;
                case WatchPiece.Bell:
                    b.Box(0,-.15f,0,.16f,.21f,.13f,Iron);
                    b.Drum(0,-.73f,0,.35f,.59f,.2f,Bronze,10,0x957034);
                    b.Drum(0,-.81f,0,.44f,.10f,.35f,0xa98448,10,0xcb9c58);
                    b.Drum(0,-.97f,0,.09f,.21f,.085f,Iron,6);
                    b.Box(0,-.05f,0,1.04f,.085f,.18f,timber);
                    break;
                case WatchPiece.Bridge:
                    // Hinge at z=0, the end of the movable deck is at -6.2m.
                    int planks=close?22:11;
                    for(int i=0;i<planks;i++)
                    {
                        float depth=6.2f/planks;
                        b.Box(0,0,-(i+.5f)*depth,8.28f,.172f,depth-.009f,i%3==0?0x9b7952:i%3==1?0xa9855b:0x886347);
                    }
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        b.Box(sign*3.91f,.16f,-3.1f,.28f,.11f,6.22f,timber);
                        b.Box(sign*3.74f,.17f,-3.1f,.13f,.036f,6.22f,Iron);
                        if (close)for(int j=0;j<12;j++)
                            b.Drum(sign*3.73f,.19f,-.26f-j*.509f,.064f,.049f,.051f,0x797065,6);
                        b.Box(sign*3.82f,.20f,-5.88f,.34f,.23f,.38f,Iron);
                    }
                    break;
                case WatchPiece.Chain:
                    b.Box(0,0,0,.049f,1,.053f,Iron);
                    if(close)
                    for(int i=0;i<17;++i)
                    {
                        float x=i%2==0?.093f:.064f;
                        b.Box(0,i/17f,0,x,.042f,.090f,i%2==0?0x6e675e:0x544b44);
                    }
                    break;
                case WatchPiece.Pier:
                    b.Box(0,0,0,1.16f,height+1.35f,3.38f,stone,1.05f,3.12f);
                    b.Box(0,height+.62f,0,1.27f,.19f,3.24f,cap);
                    b.Box(0,.15f,0,1.2f,1.27f,3.55f,baseStone,1.16f,3.39f);
                    break;
                case WatchPiece.Arcade:
                    for(int side=-1;side<=1;side+=2)
                    {
                        b.Box(side*4.62f,0,0,.98f,height+.96f,2.56f,stone);
                        for(int i=0;i<3;i++)
                            b.Box(side*(4.15f-i*.14f),height-.18f+.28f*i,0,.45f+i*.27f,.29f,2.63f,i==1?cap:stone);
                    }
                    b.Box(0,height+.49f,0,9.4f,.79f,2.66f,stone);
                    b.Box(0,height+1.26f,0,9.76f,.17f,3.12f,cap);
                    if(east)
                    {
                        b.Box(0,height+1.42f,0,10.56f,.21f,3.98f,tile,9.32f,3.55f);
                        b.Box(0,height+1.61f,0,9.32f,1.28f,3.55f,tile,7.15f,.14f);
                    }
                    else for(int i=-5;i<=5;i++)
                        b.Box(i*.83f,height+1.41f,-1.11f,.56f,.63f,.53f,stone);
                    break;
                case WatchPiece.Passage:
                    b.Box(0,.03f,0,2.21f,height-.11f,11.92f,stone,1.64f,11.92f);
                    b.Box(0,height-.19f,0,1.85f,.27f,11.96f,cap);
                    for(int i=0;i<9;i++)
                        for(int sign=-1;sign<=1;sign+=2)
                            b.Box(sign*.71f,height+.07f,(i-4)*1.38f,.39f,.62f,.83f,stone);
                    break;
                case WatchPiece.GuardLanding:
                    // The fixed abutment, raised clear of the tidal water.
                    // Its rear edge connects to the sill, beside the chains.
                    b.Box(0,.025f,.05f,1.88f,.31f,2.94f,baseStone,1.73f,2.82f);
                    b.Box(0,.335f,.05f,1.92f,.135f,2.9f,cap);
                    b.Box(0,.47f,-1.26f,1.92f,.34f,.32f,stone);
                    b.Box(0,.81f,-1.26f,1.99f,.09f,.38f,cap);
                    for(int s=-1;s<=1;s+=2)
                    {
                        b.Box(s*.78f,.47f,-1.22f,.33f,.72f,.36f,baseStone);
                        b.Box(s*.78f,1.19f,-1.22f,.39f,.105f,.41f,cap);
                        if(close)b.Box(s*.78f,.48f,-.22f,.26f,.18f,1.63f,stone);
                    }
                    // A narrow postern into the tower gives the lookout a
                    // route back indoors when the deck is raised.
                    b.Box(0,.465f,1.56f,1.17f,2.14f,.47f,baseStone);
                    b.Box(0,.47f,1.308f,.91f,1.99f,.065f,timber);
                    b.Box(0,2.58f,1.56f,1.37f,.23f,.58f,cap);
                    if(close)
                    {
                        for(int j=-1;j<=1;j++)b.Box(j*.21f,.47f,1.26f,.023f,1.97f,.04f,Charred);
                        for(int j=0;j<2;j++)b.Box(0,.74f+j*1.42f,1.249f,.86f,.08f,.055f,Iron);
                        b.Box(.26f,1.38f,1.21f,.095f,.15f,.12f,Bronze);
                    }
                    break;
                case WatchPiece.Moat:
                    // Stone edging, pinched banks at the ends and a darker lip
                    // under the lifting deck. Authored in the same street plane.
                    // The raised kerb is 0.101 m. Keep the whole water surface
                    // above it, below the 0.241 m deck and inside both sills.
                    b.Box(0,.048f,0,15.8f,.091f,5.96f,0x3c706f|Water,15.44f,5.89f);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        b.Box(0,.044f,sign*2.94f,15.91f,.141f,.29f,baseStone,15.75f,.25f);
                        b.Box(0,.13f,sign*2.53f,14.9f,.015f,.59f,0x4c7c78|Water);
                        b.Box(sign*7.66f,.04f,0,.63f,.19f,6.01f,baseStone,.5f,5.99f);
                        b.Box(sign*7.83f,.23f,0,.96f,.22f,6.03f,cap);
                        b.Box(sign*6.96f,.13f,0,.84f,.016f,5.71f,0x58817a|Water);
                        if(!close)continue;
                        for(int j=-2;j<=2;j++)
                        {
                            // The inner shore sits under the fixed bays.
                            if(tier!=0 && j>=0)continue;
                            float n=j*1.1f+sign*(j%3)*.09f;
                            float x=sign*(7.01f+Mathf.Sin(j*13+sign)*.14f);
                            b.Box(x,.121f,n,.46f,.13f+.07f*Mathf.Cos(j*11),.38f,0x716c56,.27f,.24f);
                            if ((j+sign)%3==0)continue;
                            for(int k=-1;k<=1;++k)
                            {
                                float reach=.27f+.32f*Mathf.Abs(Mathf.Sin(5*j+7*k+sign));
                                var foot=new Vector3(x-sign*(.18f+.07f*k),.134f,n+k*.086f);
                                b.Beam(foot,foot+new Vector3(-sign*.11f,reach,.18f*k),.043f,.08f,
                                    (k==0?0x8f9655:0x6f8449)|Leaves);
                            }
                        }
                    }
                    break;
                case WatchPiece.DrainArch:
                    b.Box(0,.084f,-.74f,3.09f,.038f,2.19f,Water|0x477877);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        b.Box(sign*1.81f,.027f,-.56f,.74f,2.78f,2.68f,stone,.62f,2.61f);
                        b.Box(sign*1.81f,2.8f,-.56f,.84f,.18f,2.83f,cap);
                        b.Box(sign*1.49f,2.07f,0,.34f,.4f,1.24f,baseStone);
                        b.Box(sign*1.26f,2.41f,0,.61f,.36f,1.22f,stone);
                    }
                    b.Box(0,2.74f,0,4.16f,.49f,1.48f,baseStone);
                    b.Box(0,3.18f,0,4.5f,.19f,1.6f,cap);
                    b.Box(0,3.36f,0,4.41f,.49f,1.54f,Slate,3.71f,.11f);
                    break;
                case WatchPiece.SalvagePlanks:
                    for(int n=-4;n<=4;++n)
                        b.Box(n*.3f,.015f,0,.288f,.085f,5.43f+(n%3)*.12f,n%2==0?0x644c35:0x856441);
                    break;
                case WatchPiece.WaterGate:
                    b.Box(0,.38f,0,8.35f,.24f,.54f,Iron);
                    b.Box(0,3.15f,0,8.35f,.23f,.54f,Iron);
                    for(int i=0;i<17;i++)
                        b.Box((i-8)*.47f,.05f,0,.15f,4.15f,.19f,0x3c3d38);
                    break;
                case WatchPiece.Cresset:
                    b.Box(0,-.14f,.39f,1.06f,.14f,1.85f,baseStone);
                    for (int sign=-1;sign<=1;sign+=2)
                        b.Beam(new Vector3(sign*.27f,-1.06f,1.35f),new Vector3(sign*.27f,-.15f,-.17f),.17f,.23f,Iron);
                    b.Drum(0,0,0,.33f,.17f,.28f,baseStone);
                    b.Drum(0,.17f,0,.16f,.43f,.19f,Iron,8);
                    b.Drum(0,.58f,0,.27f,.31f,.48f,Iron,10,Bronze);
                    b.Rim(0,.91f,0,.47f,.1f,.12f,Bronze,10);
                    break;
                case WatchPiece.Bastion:
                    // A compact five-sided extension fits the surveyed chord.
                    var outline=new[]{new Vector3(-3.3f,0,1.24f),new Vector3(-4.71f,0,-2.9f),
                        new Vector3(0,0,-7.4f),new Vector3(4.71f,0,-2.9f),new Vector3(3.3f,0,1.24f)};
                    var heart=new Vector3(0,height,-1.3f);
                    for(int i=0;i<outline.Length;i++)
                    {
                        var a=outline[i];var c=outline[(i+1)%outline.Length];
                        var u=a*.83f+Vector3.up*height;var v=c*.83f+Vector3.up*height;
                        b.Face(a,u,v,c,stone);
                        b.Face(u,heart,v,v,0x816c53);
                        b.Beam(u,v,.51f,.38f,cap);
                        b.Beam(a+Vector3.up*.53f,c+Vector3.up*.53f,.39f,.72f,baseStone);
                        int merlons=Mathf.Max(2,Mathf.FloorToInt((u-v).magnitude/1.43f));
                        for(int j=0;j<merlons;j++)
                        {
                            var foot=Vector3.Lerp(u,v,(j+.5f)/merlons);
                            b.Box(foot.x,height+.11f,foot.z,.71f,.61f,.71f,stone);
                        }
                    }
                    break;
                case WatchPiece.Keep:
                    if(east)
                    {
                        b.Box(0,0,0,8.94f,height+.2f,7.67f,baseStone,6.8f,5.74f);
                        for(int level=0;level<3;++level)
                        {
                            float y=height+.18f+2.36f*level,w=6.87f-level*1.21f,d=5.66f-level*.98f;
                            b.Box(0,y,0,w,1.92f,d,0xddd0b3|Masonry,w-.31f,d-.31f);
                            b.Box(0,y+.17f,0,w+.11f,.22f,d+.09f,timber);
                            for(int j=0;j<4;++j)
                            for(int sign=-1;sign<=1;sign+=2)
                                b.Box((j-1.5f)*w*.219f,y+.69f,sign*(d*.5f-.02f),.38f,.59f,.12f,Charred);
                            b.Box(0,y+1.76f,0,w+1.23f,.24f,d+1.09f,tile,w+.18f,d+.22f);
                            b.Box(0,y+2,0,w+.16f,level==2?1.47f:.59f,d+.22f,tile,w*.73f,level==2?.15f:d*.68f);
                            for (int i=-1;i<=1;i+=2)
                            for (int sign=-1;sign<=1;sign+=2)
                                b.Beam(new Vector3(i*w*.46f,y+1.84f,sign*d*.47f),
                                    new Vector3(i*(w*.5f+.78f),y+2.26f,sign*(d*.5f+.7f)),.13f,.21f,tile);
                        }
                    }
                    else
                    {
                        b.Box(0,0,0,7.79f,height+3.28f,6.54f,stone,6.88f,5.88f);
                        for(int i=-1;i<=1;i+=2)
                        for(int j=-1;j<=1;j+=2)
                        {
                            float x=i*3.17f,z=j*2.42f;
                            b.Drum(x,0,z,1.62f,height+1.86f,1.34f,baseStone,10,stone);
                            b.Drum(x,height+1.82f,z,1.52f,.45f,1.57f,cap,10);
                            b.Drum(x,height+2.27f,z,1.66f,2.86f,.05f,tile,10,Slate);
                            b.Drum(x,height+5.11f,z,.10f,.62f,.019f,Bronze,6);
                        }
                        b.Box(0,height+3.21f,0,7.42f,.42f,6.13f,cap);
                        for(int i=-2;i<=2;i++)
                        for(int sign=-1;sign<=1;sign+=2)
                        {
                            b.Box(i*1.43f,height+3.6f,sign*2.82f,.89f,.86f,.52f,stone);
                            b.Box(i*.87f,height+.77f,sign*3.05f,.26f,1.1f,.11f,Charred);
                        }
                    }
                    break;
                case WatchPiece.BeaconPlinth:
                    b.Box(0,0,0,5.44f,height+1.08f,5.03f,baseStone,4.53f,4.27f);
                    b.Box(0,height+1.08f,0,4.94f,.19f,4.71f,cap);
                    for(int sign=-1;sign<=1;sign+=2)
                    for(int i=-1;i<=1;i++)
                    {
                        b.Box(i*1.48f,height+1.26f,2*sign,.82f,.66f,.48f,stone);
                        b.Box(sign*2.15f,height+1.26f,i*1.36f,.48f,.66f,.82f,stone);
                    }
                    break;
                case WatchPiece.WatchFire:
                    b.Drum(0,0,0,.91f,1.09f,.84f,baseStone,9,stone);
                    b.Drum(0,1.09f,0,1.18f,.24f,1.08f,cap,9);
                    for(int i=0;i<4;i++)
                        b.Box(0,1.33f+.18f*i,0,i%2==0?.94f:1.63f,.18f,i%2==0?1.63f:.94f,Charred);
                    break;
            }
        }
    }
}
