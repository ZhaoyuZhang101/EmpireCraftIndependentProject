using UnityEngine;

namespace Orbis.Flat
{
    internal enum CityPlazaPart : byte
    {
        Market, Groceries, Cover, Canvas, Valance, Patio, Coffee, Parasol, Fountain, Ice,
        Jets, Wake, Spray, Pigeon, Flight, Wing, Laundry, Rail, LaundryEnd, CornerSign, CornerLamp
    }

    // All moving parts are instanced alongside street furniture, including
    // their cast shadows. No GameObject, material or animator per stall.
    internal static partial class CityPlazaArt
    {
        const int Mahogany=0x704936, Cedar=0xa57149, Pine=0xc48e5a, Cream=0xffedc9,
            Stone=0xcebb9e, Bronze=0xb68e53, Pot=0xb15537, Mint=0x517052, Iron=0x354348,
            Chalk=0xf8f2de, Gold=0xe9b451, Jade=0x2b837d, Glass=0x96c7cd;
        internal static int Paint(int dye) => dye switch
        {
            1=>0x217c71, 2=>0xbb7c29, 3=>0x406899,_=>0xb94030
        };
        internal static Mesh Build(CityPlazaPart part,int era,int dye,bool detail)=>
            Upload(Prepare(part,era,dye,detail),part);

        internal static Mesh Upload(CityStreetCraft draft,CityPlazaPart part)=>draft.Finish("Plaza · "+part);

        internal static CityStreetCraft Prepare(CityPlazaPart part,int era,int dye,bool detail)
        {
            var p=new CityStreetCraft();
            int paint=Paint(dye);
            switch(part)
            {
                case CityPlazaPart.Market: Market(p,era,paint,detail);break;
                case CityPlazaPart.Groceries: Produce(p,detail);break;
                case CityPlazaPart.Cover:
                    for(int j=-3;j<=3;j++)
                        p.Box(j*.334f,-.024f,0,.329f,.058f,.758f,(j&1)==0?Pine:Cedar);
                    p.Box(0,.026f,0,2.356f,.032f,.061f,Mahogany);
                    break;
                case CityPlazaPart.Canvas: case CityPlazaPart.Valance:
                    Canopy(p,era,paint,part==CityPlazaPart.Valance);break;
                case CityPlazaPart.Patio: Terrace(p,era,paint,detail);break;
                case CityPlazaPart.Coffee: Cups(p,era,detail);break;
                case CityPlazaPart.Parasol: Parasol(p,era,paint,detail);break;
                case CityPlazaPart.Fountain: Basin(p,era,detail);break;
                case CityPlazaPart.Ice: Ice(p);break;
                case CityPlazaPart.Jets: case CityPlazaPart.Wake: case CityPlazaPart.Spray:
                    Water(p,part,detail);break;
                case CityPlazaPart.Flight: case CityPlazaPart.Pigeon: case CityPlazaPart.Wing:
                    Bird(p,part,dye,detail);break;
                case CityPlazaPart.Laundry: case CityPlazaPart.Rail:
                case CityPlazaPart.LaundryEnd: case CityPlazaPart.CornerSign: case CityPlazaPart.CornerLamp:
                    Facade(p,part,era,paint,detail);break;
            }
            return p;
        }

        // Local +Z is the customer's side. The base, opening roller and
        // counter all fit inside the pre-surveyed 2.90 m clear rectangle.
        static void Market(CityStreetCraft p,int era,int accent,bool detail)
        {
            int post=era>=4 ? Iron:Mahogany;
            p.Box(0,0,.32f,2.21f,.732f,.629f,era>=5 ? accent:Mahogany);
            p.Box(0,.717f,.32f,2.416f,.104f,.826f,era>=5 ? Cream:Pine);
            p.Box(0,.046f,.642f,2.27f,.082f,.054f,post);
            for(int i=-1;i<=1;i+=2)
            {
                p.Box(i*1.185f,0,-.798f,.097f,2.56f,.097f,post);
                p.Box(i*1.185f,0, .889f,.097f,2.19f,.097f,post);
                p.Beam(new Vector3(i*1.185f,2.557f,-.81f),new Vector3(i*1.185f,2.171f,.91f),.068f,.084f,post);
                if(!detail)continue;
                p.Beam(new Vector3(i*1.174f,2.033f,-.798f),new Vector3(i*1.174f,2.402f,-.216f),.066f,.066f,post);
                p.Box(i*1.185f,.019f,-.798f,.155f,.163f,.155f,Bronze);
                p.Box(i*1.185f,.019f,.889f,.155f,.163f,.155f,Bronze);
            }
            p.Box(0,2.515f,-.796f,2.574f,.101f,.113f,post);
            if(!detail)return;
            for(int i=-5;i<=5;i++)
                p.Box(i*.195f,.135f,.656f,.186f,.568f,.047f,era>=4 ? accent:(i&1)==0?Cedar:Pine);
            p.Box(0,.344f,.706f,.947f,.239f,.057f,era>=4?Iron:Mahogany);
            for(int i=-2;i<=2;i++)p.Box(i*.145f,.422f,.746f,.114f,.064f,.039f,Cream);
            // Empty produce boxes turn over beneath the table at closing.
            p.Box(-.879f,0,-.354f,.445f,.447f,.512f,Pine);
            for(int j=0;j<3;j++)p.Box(-.88f,.062f+.146f*j,-.357f,.469f,.043f,.54f,Mahogany);
        }

        static void Produce(CityStreetCraft p,bool detail)
        {
            for(int i=-1;i<=1;i++)
            {
                float x=i*.758f;
                int fruit=i<0?0xd45834:i>0?0x749539:0xe8b542;
                p.Box(x,0,0,.688f,.134f,.594f,Cedar,.72f,.628f);
                if(!detail){p.Box(x,.11f,0,.665f,.135f,.568f,fruit,.448f,.32f);continue;}
                for(int k=-1;k<=1;k++)
                for(int z=-1;z<=1;z++)
                    p.Drum(x+k*.199f,.125f,z*.174f,.109f,.142f,.058f,fruit,6,fruit-0x110c08);
                for(int j=-1;j<=1;j+=2)
                    p.Drum(x+j*.118f,.236f,0,.108f,.127f,.072f,fruit,6);
                p.Box(x,.132f,.27f,.043f,.24f,.029f,Pine);
                p.Box(x,.321f,.266f,.266f,.157f,.061f,Iron);
                for(int j=-1;j<=1;j++)
                    p.Box(x+j*.061f,.363f,.301f,.026f,j==1?.043f:.071f,.022f,Chalk);
            }
        }

        // Hinge at the rear rail. The vertical valance has its own rigid
        // drop so it does not become a two-millimetre sheet when rolled up.
        static void Canopy(CityStreetCraft p,int era,int accent,bool valance)
        {
            for(int i=-4;i<=4;i++)
            {
                int color=era==1 ? (i&1)==0?0xc29451:0xd3b372 : (i&1)==0 ? accent : Cream;
                float x=i*.296f;
                if(!valance)p.Box(x,0,.5f,.296f,.046f,1,color);
                else
                {
                    p.Box(x,-.147f,.002f,.296f,.177f,.036f,color);
                    p.Box(x,-.204f,.002f,.18f,.059f,.036f,color,.295f,.036f);
                }
            }
            if(valance)p.Box(0,.019f,0,2.729f,.052f,.048f,era>=4 ? Iron:Cedar);
        }

        // A pair of adult-height chairs, deliberately offset from the pole.
        static void Terrace(CityStreetCraft p,int era,int paint,bool detail)
        {
            int frame=era>=4?Iron:Mahogany;
            p.Drum(0,0,0,.384f,.055f,.295f,frame,10);
            p.Drum(0,.048f,0,.116f,.637f,.094f,frame,8);
            p.Drum(0,.66f,0,.5f,.055f,.513f,frame,16);
            p.Drum(0,.707f,0,.513f,.054f,.51f,era>=4?Cream:Pine,16);
            p.Drum(0,0,-.37f,.123f,.063f,.11f,Iron);
            p.Drum(0,.05f,-.37f,.04f,2.398f,.033f,frame);
            for(int i=-1;i<=1;i+=2)
            {
                float x=i*.912f;
                p.Box(x,.407f,0,.48f,.068f,.5f,frame);
                p.Box(x,.463f,0,.448f,.059f,.471f,paint);
                p.Box(x+i*.221f,.826f,0,.067f,.127f,.51f,paint);
                for(int k=-1;k<=1;k+=2)
                {
                    p.Beam(new Vector3(x+i*.249f,0,k*.223f),new Vector3(x+i*.209f,.927f,k*.207f),.055f,.055f,frame);
                    p.Beam(new Vector3(x-i*.224f,0,k*.227f),new Vector3(x-i*.192f,.449f,k*.207f),.052f,.052f,frame);
                }
                if(detail)
                {
                    for(int k=-1;k<=1;k++)
                        p.Box(x+i*.221f,.51f,.102f*k,.052f,.343f,.062f,frame);
                    p.Box(x,.248f,0,.451f,.056f,.058f,frame);
                }
            }
            if(!detail)return;
            // Terracotta planter and flowering herb.
            p.Drum(-1.018f,0,-.773f,.164f,.337f,.209f,Pot);
            for(int j=0;j<7;j++)
            {
                float angle=6.2831853f*j/7;
                float x=-1.018f+.127f*Mathf.Cos(angle),z=-.773f+.127f*Mathf.Sin(angle);
                p.Drum(x,.319f,z,.124f,j%2==0?.257f:.338f,.078f,(j&1)==0?Mint:0x769141,5);
                if(j%2==1)p.Drum(x,.651f,z,.062f,.066f,.042f,0xe5aea3,6);
            }
        }
        static void Cups(CityStreetCraft p,int era,bool detail)
        {
            int colour=era>=4 ? Chalk:Jade;
            for(int i=-1;i<=1;i+=2)
            {
                float x=i*.317f,z=i*.107f;
                p.Drum(x,0,z,.119f,.021f,.134f,colour,10);
                p.Drum(x,.021f,z,.052f,.088f,.072f,colour,10);
                p.Drum(x,.109f,z,.059f,.003f,.058f,era>=4?0x794628:0xa8611e,9);
                if(detail && era>=4)
                {
                    p.Drum(x,.112f,z,.028f,.002f,.027f,0xe0b18a,6);
                    p.Box(x,.048f,z+i*.075f,.039f,.04f,.058f,colour);
                }
            }
            p.Drum(0,0,.147f,.129f,.028f,.157f,Chalk,12);
            p.Drum(0,.022f,.147f,.097f,.078f,.071f,Gold,9);
            p.Drum(.018f,.001f,-.122f,.074f,.153f,.042f,Jade,8);
            p.Box(.018f,.122f,-.122f,.019f,.144f,.021f,Mint);
            p.Drum(.018f,.237f,-.122f,.065f,.063f,.052f,Pot,7);
        }

        static void Parasol(CityStreetCraft p,int era,int accent,bool detail)
        {
            var hub=new Vector3(0,.347f,0);
            int count=era>=4 ? 12:10;
            for(int j=0;j<count;j++)
            {
                Vector3 Rim(float t)=>new Vector3(Mathf.Cos(t*2*Mathf.PI/count)*1.245f,0,
                    Mathf.Sin(t*2*Mathf.PI/count)*1.032f);
                var a=Rim(j);var b=Rim(j+1);
                var mid=Rim(j+.5f)-Vector3.up*.052f;
                int c=(j&1)==0?accent:Cream;
                p.Face(hub,b,mid,mid,c);p.Face(hub,mid,a,a,c);
                p.Face(hub,mid,b,b,c);p.Face(hub,a,mid,mid,c);
                if(detail)
                {
                    p.Beam(hub-Vector3.up*.031f,a,.021f,.021f,era>=4?Iron:Cedar);
                    var l=mid-Vector3.up*.139f;
                    var x=a-Vector3.up*.052f;
                    var z=b-Vector3.up*.052f;
                    p.Face(a,mid,l,x,c);p.Face(mid,b,z,l,c);
                    p.Face(mid,a,x,l,c);p.Face(b,mid,l,z,c);
                }
            }
            p.Drum(0,.321f,0,.064f,.11f,.037f,Bronze);
        }
    }
}
