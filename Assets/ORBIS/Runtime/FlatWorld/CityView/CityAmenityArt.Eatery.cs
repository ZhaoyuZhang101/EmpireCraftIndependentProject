using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    internal static partial class CityAmenityArt
    {
        static void Eatery(CityStreetCraft p,int variant,int era,bool detail)
        {
            bool cafe=variant==1;
            int frame=era==2?Timber:cafe?0x254a46:0x553a32;
            int accent=cafe?Jade:Red;
            int wall=Masonry|(era==2?0xeac698:era==4?0xb87456:cafe?0xd8dbca:0xdfc6a1);
            int roof=era==2?(cafe?0x3a5658:0x924333):era==4?(cafe?0x386058:0x855049):accent;
            Tile(p,0,.054f,-2.31f,10.426f,4.597f,era==5?0xd9cfbb:0xd4b88f);
            // A central path remains open between the two table settings.
            Tile(p,0,.062f,-2.44f,1.914f,4.83f,era==5?0xbbb7aa:0xbca281);
            if(detail)
                for(int j=0;j<8;j++)Tile(p,0,.069f,-.478f-.55f*j,1.76f,.504f,0xe4d2af);

            p.Box(0,.041f,1.903f,8.943f,3.299f,3.94f,wall);
            p.Box(0,.059f,1.903f,9.011f,.451f,4.017f,frame);
            p.Box(0,2.627f,1.903f,9.058f,.614f,4.039f,frame);
            Roof(p,9.737f,4.453f,3.307f,1.903f,era,roof,detail);
            // Exhaust always leaves the same rear corner, above any ridge.
            float flue=cafe?3.5f:-3.5f;
            p.Box(flue,3.27f,2.7f,.567f,1.744f,.632f,era==5?Slate:Masonry|0xa3593b);
            p.Box(flue,4.969f,2.7f,.732f,.136f,.781f,Flagstone);
            p.Drum(flue,5.09f,2.7f,.197f,.26f,.219f,Steel,8);

            p.Box(0,.073f,-.139f,1.699f,2.502f,.179f,frame);
            p.Box(0,.112f,-.241f,1.413f,2.351f,.055f,cafe?Jade:Oak);
            for(int s=-1;s<=1;s+=2)
            {
                p.Box(s*.332f,.768f,-.284f,.562f,1.512f,.05f,Glass);
                p.Box(s*.082f,1.049f,-.326f,.042f,.327f,.058f,Brass);
                float x=s*2.636f;
                p.Box(x,.598f,-.129f,2.945f,1.896f,.169f,frame);
                p.Box(x,.711f,-.213f,2.767f,1.661f,.056f,Glass);
                p.Box(x,.546f,-.267f,3.014f,.129f,.316f,era==2?Oak:Sandstone);
                p.Box(x,1.946f,-.253f,2.862f,.097f,.055f,frame);
                for(int j=-1;j<=1;j++)
                    p.Box(x+j*.713f,.68f,-.251f,.061f,1.73f,.059f,frame);
                p.Box(s*4.471f,.872f,1.937f,.128f,1.529f,2.659f,frame);
                p.Box(s*4.543f,.961f,1.937f,.047f,1.343f,2.429f,Glass);
                p.Box(s*4.573f,.927f,1.937f,.062f,1.446f,.086f,frame);
                p.Box(s*2.634f,1.28f,3.889f,1.88f,1.088f,.081f,Slate);
                p.Box(s*2.634f,1.398f,3.934f,1.69f,.866f,.068f,Glass);
                if(detail)
                {
                    for(int j=-1;j<=1;j++)
                    {
                        float pin=x+j*.72f+.31f;
                        p.Box(pin,1.718f,-.266f,.027f,.261f,.033f,Brass);
                        p.Drum(pin,1.589f,-.306f,.132f,.145f,.042f,Lantern,6);
                        p.Box(s*4.595f,1.98f,1.93f+j*.8f,.055f,.051f,.746f,Oak);
                    }
                    for(int j=0;j<4;j++)
                        p.Box(s*2.63f,1.44f+.196f*j,3.989f,1.748f,.054f,.064f,Oak);
                }
                ParasolTable(p,s*3,-2.75f,accent,era,detail);
                Planter(p,s*4.872f,-3.124f,.552f,2.214f,cafe?0xecba53:0xeb7c73,detail);
            }
            // Segmented canvas, rolled front hem and valance.
            int panels=cafe?18:14;
            for(int i=0;i<panels;i++)
            {
                float lo=-4.368f+i*(8.736f/panels),hi=lo+8.736f/panels;
                int canvas=(i&1)==0?accent:cafe?Ivory:era==2?0xe9ac61:0xe48357;
                p.Face(V(lo,2.513f,-1.272f),V(lo,2.932f,-.169f),V(hi,2.932f,-.169f),V(hi,2.513f,-1.272f),canvas);
                var a=V(lo,2.516f,-1.276f);var b=V(hi,2.516f,-1.276f);
                p.Face(a-Vector3.up*.173f,a,b,b-Vector3.up*.173f,canvas);
                if(detail)
                {
                    var tip=V((lo+hi)*.5f,2.276f,-1.276f);
                    p.Face(a-Vector3.up*.173f,b-Vector3.up*.173f,tip,tip,canvas);
                }
            }
            for(int s=-1;s<=1;s+=2)
            {
                p.Beam(V(s*4.294f,2.209f,-.08f),V(s*4.294f,2.512f,-1.27f),.068f,.071f,frame);
                p.Box(s*4.216f,.057f,-.172f,.147f,2.8f,.187f,frame);
                p.Box(s*1.023f,1.68f,-.215f,.163f,.393f,.207f,Lantern);
            }
            // Carved bowl or cup over the entrance. A projecting sign is
            // readable as the camera comes down the street from either side.
            p.Box(0,2.724f,-.528f,1.569f,.972f,.167f,frame);
            p.Box(0,2.774f,-.624f,1.446f,.866f,.049f,accent);
            FoodSign(p,V(0,3.164f,-.659f),cafe);
            if(!detail)return;
            float side=cafe?1:-1;
            p.Box(side*4.19f,2.764f,-.98f,.086f,.09f,1.86f,frame);
            p.Box(side*4.19f,2.016f,-1.644f,.143f,.674f,.752f,accent);
            for(int s=-1;s<=1;s+=2)
            {
                p.Box(side*4.19f+s*.084f,2.316f,-1.691f,.03f,.176f,.315f,Ivory);
                p.Box(side*4.19f+s*.088f,2.231f,-1.691f,.035f,.047f,.459f,Honey);
            }
            // A chalkboard on the apron, not in the entrance aisle.
            float bx=side*1.45f;
            for(int s=-1;s<=1;s+=2)
            {
                p.Beam(V(bx+s*.344f,.054f,-1.721f),V(bx+s*.344f,1.236f,-1.46f),.058f,.057f,Oak);
                p.Beam(V(bx+s*.344f,.054f,-1.17f),V(bx+s*.344f,1.236f,-1.46f),.058f,.057f,Oak);
            }
            p.Box(bx,.288f,-1.571f,.697f,.873f,.084f,Oak);
            p.Box(bx,.333f,-1.626f,.605f,.781f,.029f,0x2c4141);
            for(int i=0;i<5;i++)
            {
                p.Box(bx-.068f,.454f+.124f*i,-1.651f,i%2==0?.292f:.35f,.024f,.016f,i==4?Honey:Ivory);
                p.Box(bx+.187f,.454f+.124f*i,-1.651f,.068f,.024f,.016f,Chalk);
            }
        }

        static void FoodSign(CityStreetCraft p,Vector3 c,bool cafe)
        {
            Vector3 P(float x,float y)=>c+V(x,y,0);
            void Mark(float x,float y,float a,float b)=>Stroke(p,P(x,y),P(a,b),.047f,Ivory);
            if(cafe)
            {
                p.Face(P(-.224f,-.213f),P(-.269f,.042f),P(.155f,.042f),P(.109f,-.213f),Ivory);
                Mark(.137f,.009f,.281f,.009f);Mark(.274f,.019f,.274f,-.101f);
                Mark(.277f,-.097f,.103f,-.142f);Mark(-.342f,-.264f,.282f,-.264f);
            }
            else
            {
                p.Face(P(-.142f,-.21f),P(-.409f,.031f),P(.409f,.031f),P(.142f,-.21f),Ivory);
                Mark(-.176f,-.256f,.176f,-.256f);
            }
            for(int i=-1;i<=1;i++)
            {
                float x=i*.143f-(cafe?.056f:0);
                Mark(x,.102f,x+.041f,.193f);Mark(x+.041f,.193f,x,.298f);
            }
        }

        static void ParasolTable(CityStreetCraft p,float x,float z,int accent,int era,bool detail)
        {
            int stem=era==5?Steel:Timber;
            p.Drum(x,.054f,z,.329f,.064f,.291f,stem,8);
            p.Drum(x,.103f,z,.077f,.67f,.063f,stem,6);
            p.Drum(x,.748f,z,.58f,.072f,.58f,era==5?Ivory:Honey,12);
            p.Drum(x,.816f,z,.038f,1.823f,.035f,stem,6);
            for(int s=-1;s<=1;s+=2)
            {
                float u=x+s*.89f;
                p.Box(u,.447f,z,.472f,.073f,.514f,Oak);
                p.Box(u+s*.226f,.597f,z,.063f,.34f,.506f,accent);
                for(int j=-1;j<=1;j+=2)
                {
                    float t=z+j*.201f;
                    p.Beam(V(u+s*.229f,.062f,t),V(u+s*.235f,.946f,t),.047f,.044f,stem);
                    p.Beam(V(u-s*.226f,.062f,t),V(u-s*.181f,.473f,t),.047f,.044f,stem);
                }
                if(!detail)continue;
                p.Drum(x+s*.277f,.821f,z,.156f,.023f,.172f,Chalk,10);
                p.Drum(x+s*.277f,.844f,z,.093f,.063f,.073f,0xd69952,7);
                p.Drum(x+s*.141f,.823f,z+s*.268f,.057f,.104f,.075f,Chalk,8);
                p.Drum(x+s*.141f,.927f,z+s*.268f,.065f,.003f,.065f,Timber,8);
            }
            var crown=V(x,2.651f,z);
            for(int i=0;i<10;i++)
            {
                float a=i*Tau/10,b=(i+1)*Tau/10;
                var lo=V(x,2.214f,z)+Radial(a,1.32f);
                var hi=V(x,2.214f,z)+Radial(b,1.32f);
                int colour=(i&1)==0?accent:Ivory;
                p.Face(lo,crown,hi,hi,colour);
                p.Face(lo-Vector3.up*.108f,lo,hi,hi-Vector3.up*.108f,colour);
                if(detail)p.Beam(crown-Vector3.up*.037f,lo-Vector3.up*.026f,.023f,.031f,stem);
            }
            p.Drum(x,2.627f,z,.094f,.132f,.039f,Brass,6);
        }
    }
}
