using UnityEngine;
using Region=Orbis.Flat.CityStreetHouses.Region;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    // One metre-authored model per visible outpost per LOD. The packet
    // contains its path to the road and both flights up to the watch deck.
    internal static class CityCountryPostArt
    {
        internal static Mesh Build(CountryLookout post,Region region,bool detail)
        {
            var b=new CityStreetCraft();
            int style=CountryLookout.Style(post.Era);
            bool east=region==Region.East || region==Region.Japan;
            bool south=region==Region.Mediterranean || region==Region.Terrace || region==Region.Earth;
            bool timber=style==0,modern=style==2;
            const int oak=0x775039,grain=0xac8050,pine=0x573723,iron=0x434a51;
            int stone=Masonry|(east?0x706e66:south?0xac8767:0x86817c);
            int frame=modern?0x444d51:east&&!timber?0x853e29:pine;
            int roof=modern?0x57706f:timber?0xb48a44:east?0x374959:south?0xa7573e:0x4c5057;
            int path=modern?Masonry|0x908e82:timber?0xad906c:Masonry|0xafa08c;
            float h=(float)CountryLookout.Deck(post.Era);
            // The stairs face the lane. Keep at least a shoe's width of
            // overlap with the verge to absorb tiny height differences.
            b.Box(0,.018f,-6.16f,2.15f,.036f,7.66f,path);
            if(detail)
            {
                for(int i=0;i<10;i++)
                {
                    if(timber && i%3==0)continue;
                    float z=-9.44f+i*.66f;
                    b.Box(timber?Mathf.Sin(i*2)*.23f:0,.055f,z,timber?1.38f:2.11f,.013f,
                        timber?.33f:.595f,modern?0xb5b0a4:timber?0xad946f:0xb7a792);
                }
            }
            b.Box(0,-.09f,0,5.48f,.21f,6.28f,timber?0x83694d:stone,5.28f,6.10f);
            if(timber)
            {
                // Mortised corner posts over four splayed stone footings.
                for(int i=-1;i<=1;i+=2)
                for(int j=-1;j<=1;j+=2)
                {
                    float x=i*1.76f,z=.56f+j*1.51f;
                    b.Box(x,.09f,z,.75f,.39f,.75f,stone,.58f,.58f);
                    b.Beam(new Vector3(x,.33f,z),new Vector3(i*1.48f,h,.56f+j*1.37f),.33f,.33f,oak);
                    if(!detail)continue;
                    b.Beam(new Vector3(x,.77f,z),new Vector3(i*1.5f,h-.64f,.56f-j*1.37f),.13f,.17f,grain);
                    b.Beam(new Vector3(x,.65f,z),new Vector3(-i*1.5f,h-.71f,.56f+j*1.37f),.15f,.15f,oak);
                    b.Box(x,.41f,z,.434f,.165f,.434f,pine);
                }
            }
            else
            {
                int wall=modern?Masonry|0xa7aba5:stone;
                b.Box(0,.13f,.64f,3.92f,h-.44f,3.38f,wall,3.46f,3.04f);
                b.Box(0,.12f,.64f,4.08f,.38f,3.55f,modern?iron:stone,3.95f,3.45f);
                b.Box(0,h-.55f,.64f,3.75f,.32f,3.32f,frame,4.54f,3.56f);
                for(int side=-1;side<=1;side+=2)
                {
                    b.Box(side*1.873f,h*.36f,.57f,.12f,1.07f,.54f,0x252522);
                    b.Box(side*1.96f,h*.36f-.065f,.57f,.25f,.11f,.86f,modern?iron:0xb8a393);
                    if(!detail)continue;
                    b.Box(side*1.922f,h*.36f+.07f,.57f,.095f,.95f,.072f,frame);
                    b.Box(side*1.76f,h*.72f,.57f,.2f,.54f,1.12f,0x373735);
                    if(modern)
                        for(int i=0;i<5;i++)b.Box(side*1.88f,h*.72f+.1f*i,.57f,.06f,.048f,1.14f,0x808788);
                }
                // Street-level door in the side bay, behind the stair.
                b.Box(0,.2f,2.35f,1.02f,2.16f,.16f,frame);
                b.Box(0,.26f,2.45f,.82f,1.98f,.05f,modern?0x6d8186:oak);
                if(detail && !modern)
                    for(int i=1;i<=6;i++)
                        b.Box(0,.42f+i*.57f,.64f,4.025f-i*.061f,.072f,3.47f-i*.056f,0x837763);
            }

            // Paired stairs and a landing at half height, in the same
            // coordinates as the two residents taking over at the bell.
            const float run=2.75f;
            for(int i=0;i<2;i++)
            {
                float sign=i==0?1:-1;
                float y0=i==0?.12f:h*.5f;
                float y1=i==0?h*.5f:h;
                float z=i==0?-2.62f:-1.64f;
                var a=new Vector3(-run*.5f*sign,y0,z);
                var c=new Vector3(run*.5f*sign,y1,z);
                b.Beam(a-Vector3.up*.10f,c-Vector3.up*.10f,.18f,.98f,modern?iron:oak);
                if(detail)
                    for(int j=1;j<=12;j++)
                    {
                        var t=Vector3.Lerp(a,c,(j-.5f)/12f);
                        b.Box(t.x,t.y-.042f,z,run/12+.026f,.108f,.915f,modern?0x98a09b:grain);
                    }
                if(i==0)
                {
                    b.Beam(a+new Vector3(0,.92f,-.44f),c+new Vector3(0,.92f,-.44f),.071f,.076f,frame);
                    for(int j=0;j<=4;j++)
                    {
                        var t=Vector3.Lerp(a,c,j*.25f);
                        b.Box(t.x,t.y-.03f,z-.44f,.068f,1,.068f,frame);
                    }
                }
            }
            b.Box(1.65f,h*.5f-.17f,-2.13f,.95f,.17f,1.96f,frame);
            b.Box(1.96f,.12f,-2.79f,.16f,h*.5f,.16f,frame);
            b.Box(-1.49f,h-.16f,-1.57f,1.18f,.16f,1.00f,modern?iron:oak);
            b.Box(0,h-.29f,.48f,4.93f,.29f,3.88f,modern?0xb8bdbb:oak);
            if(detail&&!modern)
                for(int i=0;i<13;i++)b.Box(0,h,-1.294f+i*.295f,4.85f,.018f,.274f,(i&1)==0?grain:0x9b7045);
            // A recessed shelter leaves the front gallery open to the sky.
            int edge=modern?iron:pine;
            for(int s=-1;s<=1;s+=2)
            {
                for(int j=0;j<=1;j++)
                    b.Box(s*1.39f,h,j*1.85f,.16f,2.31f,.16f,frame);
                b.Box(s*2.36f,h,.48f,.11f,.92f,.15f,edge);
                b.Box(s*2.36f,h+.86f,.48f,.10f,.1f,3.92f,edge);
                b.Box(s*2.36f,h+.39f,.48f,.075f,.074f,3.92f,edge);
                for(int i=-1;i<=1;i+=2)b.Box(s*2.36f,h,.48f+i*1.85f,.115f,.94f,.115f,edge);
            }
            b.Box(.82f,h+.87f,-1.365f,3.06f,.1f,.11f,edge);
            b.Box(0,h+.87f,2.33f,4.78f,.1f,.11f,edge);
            for(int i=0;i<=3;i++)b.Box(-.69f+i*1.007f,h,-1.365f,.094f,.92f,.097f,edge);
            b.Box(0,h,1.87f,2.92f,1.12f,.11f,modern?0x92a3a4:oak);
            if(modern)
            {
                b.Box(0,h+1.12f,1.86f,2.78f,1.02f,.09f,0x487182);
                b.Box(0,h+2.18f,.94f,3.61f,.23f,2.76f,roof);
                b.Box(0,h+2.41f,.94f,3.47f,.095f,2.62f,0xc4cfca);
                b.Box(-.13f,h+2.56f,.81f,1.88f,.105f,1.17f,0x354c61);
                for(int x=-2;x<=2;x++)b.Box(x*.366f-.13f,h+2.67f,.81f,.028f,.018f,1.14f,0x8799a6);
                b.Drum(1.28f,h+2.42f,1.24f,.09f,1.57f,.052f,iron);
                b.Drum(1.28f,h+3.98f,1.24f,.083f,.16f,.066f,0xbe4028);
            }
            else
            {
                b.Box(0,h+2.10f,.95f,3.55f,.18f,2.65f,frame);
                b.Box(0,h+2.255f,.95f,3.89f,.23f,2.92f,roof,3.48f,2.55f);
                if(timber)
                {
                    b.Box(0,h+2.45f,.95f,3.55f,1.22f,2.63f,roof,.66f,.16f);
                    b.Box(0,h+3.618f,.95f,.98f,.12f,.21f,0x87582e,.86f,.16f);
                    if(detail)
                    {
                        // Thatch battens follow the same hip pitch on all
                        // sides and break up the plain, flat-looking canopy.
                        for(int i=1;i<=3;i++)
                        {
                            float w=i*.22f;
                            int tone=i==1?0x967037:0xa47b3e;
                            b.Box(0,h+2.45f+1.22f*w-.024f,.95f,3.675f-w*2.89f,.066f,
                                2.755f-w*2.47f,tone,3.51f-w*2.89f,2.61f-w*2.47f);
                        }
                    }
                }
                else if(east)
                {
                    b.Box(0,h+2.45f,.95f,3.59f,.32f,2.68f,roof,2.46f,1.42f);
                    b.Box(0,h+2.77f,.95f,2.52f,.69f,1.46f,roof,1.72f,.13f);
                    b.Box(0,h+3.45f,.95f,2.16f,.11f,.16f,0x726354);
                }
                else
                {
                    b.Box(0,h+2.45f,.95f,3.48f,1.02f,2.59f,roof,2.9f,.045f);
                    b.Box(0,h+3.46f,.95f,3.16f,.09f,.14f,0x65483b);
                }
                if(detail)
                    for(int k=-1;k<=1;k+=2)
                    {
                        b.Beam(new Vector3(1.39f*k,h+1.53f,.06f),new Vector3(.82f*k,h+2.10f,.06f),.117f,.112f,frame);
                        b.Box(k*.84f,h+.41f,1.2f,.63f,.14f,.41f,oak);
                    }
            }
            b.Drum(-2.28f,h,1.73f,.074f,3.98f,.049f,frame);
            b.Drum(-2.28f,h+3.98f,1.73f,.09f,.15f,.042f,0xc99d54);
            return b.Finish("Country survey · "+style+(detail?" / detail":" / distant"));
        }

        internal static Mesh Flag(uint colour)
        {
            int ink=(int)(colour&0xffffff);
            var b=new CityStreetCraft();
            // Double-sided cloth with shared edges, gently curling round
            // the fly. The inlaid mark follows the same surface exactly.
            Vector3 At(float x,float y)=>new(x,-y-.057f*x,.076f*Mathf.Sin(x*5.90f));
            void Panel(float x,float next,float top,float bottom,int colour)
            {
                var a=At(x,top);var c=At(next,top);
                var u=At(x,bottom);var v=At(next,bottom);
                b.Face(a,c,v,u,colour);b.Face(u,v,c,a,colour);
            }
            Panel(.02f,.14f,0,.82f,0xdbc896);
            Panel(.14f,.34f,0,.82f,ink);
            Panel(.34f,.56f,0,.28f,ink);
            Panel(.34f,.56f,.28f,.5f,0xe2d7aa);
            Panel(.34f,.56f,.5f,.82f,ink);
            for(int i=0;i<6;i++)Panel(.56f+i*.14f,.56f+(i+1)*.14f,0,.82f,ink);
            return b.Finish("Country survey · colours");
        }

        internal static Mesh Lantern(bool modern)
        {
            var b=new CityStreetCraft();
            if(modern)b.Box(0,-.016f,0,.56f,.113f,.20f,LED|0xffe5bd);
            else
            {
                b.Drum(0,-.175f,0,.11f,.31f,.125f,LED|0xffab4b);
                b.Drum(0,.119f,0,.16f,.077f,.095f,0x573626);
                b.Drum(0,-.20f,0,.13f,.048f,.13f,0x6e452d);
            }
            return b.Finish("Country survey · lamp");
        }
    }
}
