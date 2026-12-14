using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal static Mesh CutawayFoundation()
        {
            var f=new Form(true);
            f.Box(0,0,0,1,.4f,1,0xa19683);
            f.Box(0,.4f,0,.95f,.05f,.95f,0x776457);
            for(int s=-1;s<=1;s+=2)
            {
                f.Box(s*.48f,.4f,0,.04f,.6f,1,0xd0b78f);
                f.Box(0,.4f,s*.48f,.92f,.6f,.04f,0xd0b78f);
            }
            return f.Finish("Neighbouring ground floor");
        }

        // One shared mesh for each small street prop. Coordinates use the same
        // metres and sun/shadow pass as the surrounding houses and walkers.
        internal static Mesh YardModel(CityYardKind kind,bool modern,int variant,bool close)
        {
            var f=new Form(!close);
            uint beam=modern ? 0x454e52u : 0x65422bu;
            uint timber=modern ? 0xa77c55u : 0xb68450u;
            uint cloth=variant==1 ? 0x258384u : 0xb9472eu;
            const uint stone=0xc1af8d,cream=0xf4dfb4;
            void Box(float x,float y,float z,float width,float height,float depth,uint colour) =>
                f.Box(x,y,z,width,height,depth,colour);
            void Clay(float x,float z,float h,uint tint)
            {
                f.Round(x,0,z,h*.29f,h*.29f,h*.59f,1.42f,tint,7);
                f.Round(x,h*.57f,z,h*.42f,h*.42f,h*.33f,.54f,tint,7);
                f.Round(x,h*.88f,z,h*.255f,h*.255f,h*.1f,1.02f,0xe1a269,7);
                if(close) f.Round(x,h*.98f,z,h*.18f,h*.18f,.014f,1,0x4e3527,7);
            }
            switch(kind)
            {
                case CityYardKind.Pots:
                    Clay(-.2f,.07f,.85f,variant==0?0xaf5636u:0xb88765u);
                    Clay(.3f,-.2f,.54f,0xce7544);
                    if(close) Clay(.25f,.27f,.44f,0x8c5437);
                    break;
                case CityYardKind.Garden:
                    Box(0,0,0,2.51f,.16f,2.22f,0x69462f);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(0,.04f,1.12f*s,2.64f,.25f,.13f,timber);
                        Box(1.25f*s,.04f,0,.13f,.25f,2.22f,timber);
                    }
                    for(int row=0;row<4;row++)
                    {
                        float z=-.81f+.53f*row;
                        uint leaf=(row+variant)%2==0 ? 0x508544u : 0x84a548u;
                        if (close)
                        {
                            for(int j=0;j<5;j++)
                            {
                                float x=-.97f+.49f*j;
                                float height=.22f+.055f*((j*5+row+variant)%4);
                                f.Round(x,.15f,z,.24f,.195f,height,.65f,leaf,6);
                                if((row+j)%4==0)
                                    Box(x-.07f,.14f+height,z,.12f,.105f,.14f,variant==1 ? 0xd9572cu : 0xffc33fu);
                            }
                        }
                        else Box(0,.16f,z,2.28f,.26f,.35f,leaf);
                    }
                    break;
                case CityYardKind.Stall:
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(s*1.12f,0,-.62f,.1f,2.53f,.1f,beam);
                        Box(s*1.12f,0,.68f,.1f,2.1f,.1f,beam);
                    }
                    Box(0,0,.32f,2.31f,.72f,.66f,beam);
                    Box(0,.72f,.32f,2.5f,.11f,.92f,timber);
                    for(int i=0;i<7;i++)
                    {
                        float x=(i-3)*.385f;
                        uint dye=i%2==0 ? cloth : cream;
                        f.Beam(new Vector3(x,2.56f,-.83f),new Vector3(x,2.04f,.99f),.389f,.062f,dye);
                        Box(x,1.91f,.97f,.385f,.155f,.05f,dye);
                    }
                    for(int j=0;j<3;j++)
                    {
                        float x=(j-1)*.77f;
                        Box(x,.83f,.3f,.7f,.15f,.63f,0xd0a071);
                        if(close) for(int k=0;k<6;k++)
                            f.Round(x+(k%3-1)*.195f,.964f,.16f+.245f*(k/3),.112f,.109f,.154f,.56f,
                                j==0?0xd95431u:j==1?0xffc353u:0x74a347u,5);
                    }
                    break;
                case CityYardKind.Well:
                    f.Round(0,0,0,1.05f,1.05f,.17f,1,0x9b8d78,10);
                    f.Round(0,.15f,0,.8f,.8f,.56f,1,stone,10);
                    f.Round(0,.68f,0,.88f,.88f,.17f,1,cream,10);
                    f.Round(0,.85f,0,.66f,.66f,.01f,1,0x30454a,10);
                    for(int s=-1;s<=1;s+=2) Box(.8f*s,.68f,0,.13f,1.68f,.15f,beam);
                    Box(0,2.26f,0,1.99f,.18f,.26f,timber);
                    Box(.04f,.85f,.02f,.035f,1.42f,.035f,0x59482a);
                    if(close) f.Round(.05f,1.08f,.02f,.16f,.16f,.31f,1.2f,0x906445,7);
                    break;
                case CityYardKind.Bench:
                    for(int s=-1;s<=1;s+=2)
                    {
                        Box(.68f*s,0,0,.105f,.46f,.46f,beam);
                        Box(.68f*s,.34f,-.24f,.09f,.61f,.08f,beam);
                    }
                    Box(0,.435f,0,1.84f,.086f,.47f,timber);
                    Box(0,.65f,-.23f,1.84f,.23f,.087f,timber);
                    break;
            }
            return f.Finish("Courtyard "+kind);
        }
    }
}
