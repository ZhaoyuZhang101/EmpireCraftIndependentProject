using UnityEngine;
using static Orbis.Flat.CityStreetCraft;

namespace Orbis.Flat
{
    internal static partial class CityAmenityArt
    {
        static void Recreation(CityStreetCraft p,int variant,int era,bool detail)
        {
            if(variant==0)Court(p,era,detail);
            else if(variant==1)Playground(p,era,detail);
            else Bandstand(p,era,detail);
            for(int s=-1;s<=1;s+=2)
            {
                Lamp(p,s*8.562f,-5.843f,era,detail);
                if(variant==0)
                {
                    Bench(p,s*4.9f,-6.439f,3.05f,1,detail);
                    Bench(p,s*4.9f,6.461f,3.05f,-1,detail);
                }
                else Tree(p,s*7.641f,5.48f,.923f,s+8,detail);
            }
        }

        // A short neighbourhood court with a clear lane behind both goals.
        // The older square hosts ball games on packed earth instead.
        static void Court(CityStreetCraft p,int era,bool detail)
        {
            bool old=era<4;
            int paint=old?0xe6d4a1:0xf5edd0;
            int rim=old?0xb38b55:era==4?0x8f4c34:0x20595b;
            int surface=old?0xcbad73:era==4?0xb66548:0x32827b;
            p.Box(0,.042f,0,17.248f,.014f,11.482f,rim);
            Tile(p,0,.056f,0,15.713f,10.214f,surface);
            Tile(p,0,.067f,0,.083f,10.214f,paint);
            Arc(p,V(0,.072f,0),1.295f,.084f,paint,detail?28:16);
            for(int s=-1;s<=1;s+=2)
            {
                Tile(p,s*7.854f,.068f,0,.089f,10.287f,paint);
                Tile(p,0,.068f,s*5.107f,15.719f,.09f,paint);
                if(old)
                {
                    Arc(p,V(s*7.599f,.07f,0),2.926f,.079f,paint,18,s>0?Mathf.PI*.5f:-Mathf.PI*.5f,Mathf.PI);
                    for(int j=-1;j<=1;j+=2)
                    {
                        p.Drum(s*7.6f,.05f,j*1.554f,.126f,2.657f,.098f,Timber,7);
                        p.Drum(s*7.6f,2.68f,j*1.554f,.122f,.137f,.032f,Brass,6);
                        p.Box(s*7.61f,1.619f,j*1.574f,.221f,.468f,.228f,Red);
                    }
                    p.Box(s*7.6f,2.178f,0,.156f,.124f,3.873f,Oak);
                    if(detail)
                    {
                        for(int j=-3;j<=3;j++)p.Box(s*7.705f,.074f,j*.391f,.029f,2.108f,.028f,Honey);
                        for(int j=1;j<=5;j++)p.Box(s*7.702f,j*.368f,0,.038f,.032f,3.118f,Honey);
                    }
                    continue;
                }
                float x=s*4.139f;
                Tile(p,s*6,.064f,0,3.713f,3.284f,era==5?0xc96d4b:0x8c4634);
                Tile(p,x,.069f,0,.077f,3.334f,paint);
                for(int j=-1;j<=1;j+=2)Tile(p,s*5.998f,.069f,j*1.64f,3.778f,.079f,paint);
                Arc(p,V(x,.073f,0),1.641f,.081f,paint,detail?28:16);
                Arc(p,V(s*6.902f,.071f,0),4.453f,.082f,paint,detail?24:14,
                    s>0?Mathf.PI*.5f:-Mathf.PI*.5f,Mathf.PI);
                for(int j=-1;j<=1;j+=2)Tile(p,s*7.37f,.071f,j*4.454f,1.018f,.082f,paint);
                Hoop(p,s,era,detail);
                // Ball stop nets leave the long edges open for spectators.
                for(int j=-2;j<=2;j++)
                {
                    p.Box(s*8.766f,.049f,j*2.307f,.069f,3.487f,.075f,Steel);
                }
                for(int k=-1;k<=1;k++)
                    p.Box(s*8.766f,1.767f+k*1.685f,0,.061f,.058f,9.337f,Steel);
                if(!detail)continue;
                for(int j=-15;j<=15;j++)if(j%8!=0)
                    p.Box(s*8.769f,.085f,j*.288f,.016f,3.369f,.015f,0x7d9188);
                for(int j=1;j<=11;j++)if(j!=6)
                    p.Box(s*8.768f,.083f+j*.281f,0,.014f,.015f,9.228f,0x7d9188);
            }
        }

        static void Hoop(CityStreetCraft p,int side,int era,bool detail)
        {
            int post=era==5?Steel:0x46624f;
            float x=side*8.188f;
            p.Box(x,.057f,0,.213f,3.568f,.194f,post);
            p.Box(x,.058f,0,.393f,1.786f,.399f,era==5?0x2f5e87:Timber);
            p.Beam(V(x,2.385f,0),V(side*7.301f,3.308f,0),.119f,.144f,post);
            p.Box(side*7.752f,3.447f,0,1.021f,.147f,.163f,post);
            p.Box(side*7.301f,2.998f,0,.098f,1.116f,1.84f,Chalk);
            p.Box(side*7.238f,3.088f,0,.031f,.958f,1.692f,era==5?0x94bfc6:0xc9ae89);
            for(int j=-1;j<=1;j+=2)
            {
                p.Box(side*7.208f,3.125f,j*.307f,.034f,.486f,.057f,Red);
                p.Box(side*7.208f,3.338f+j*.207f,0,.034f,.058f,.631f,Red);
            }
            p.Box(side*7.149f,3.087f,0,.235f,.058f,.127f,Red);
            p.Rim(side*6.9f,3.114f,0,.238f,.036f,.041f,0xe55828,detail?12:8);
            if(!detail)return;
            var c=V(side*6.9f,3.1f,0);
            for(int i=0;i<10;i++)
            {
                var a=c+Radial(Tau*i/10,.232f);
                var b=c+Radial(Tau*(i+.5f)/10,.164f)-Vector3.up*.373f;
                p.Beam(a,b,.011f,.011f,Chalk);
                p.Beam(b,c+Radial(Tau*(i+1)/10,.232f),.011f,.011f,Chalk);
            }
        }

        static void Playground(CityStreetCraft p,int era,bool detail)
        {
            bool modern=era>=5;
            int frame=modern?0x38636d:Timber;
            int cover=modern?0x2e9097:era==4?0x57816b:0xa04c32;
            Tile(p,0,.057f,0,17.265f,12.66f,Grass|0x859e63);
            p.Box(0,.054f,.113f,14.174f,.011f,10.97f,0xdec18b);
            p.Drum(-3.401f,.064f,.192f,3.584f,.012f,3.582f,modern?0xcd7851:0xc8a875,20);
            p.Drum(4.233f,.064f,1.152f,2.754f,.011f,2.754f,modern?0x689899:0xbc9768,18);
            for(int i=0;i<2;i++)
            {
                float x=-5.013f+i*3.163f;
                int roof=i==0?cover:modern?0xe2a039:0x965138;
                for(int u=-1;u<=1;u+=2)
                for(int w=-1;w<=1;w+=2)
                    p.Box(x+u*.843f,.068f,1.685f+w*.843f,.135f,3.436f,.135f,frame);
                p.Box(x,1.716f,1.685f,1.911f,.176f,1.907f,Oak);
                p.Box(x,3.412f,1.685f,2.36f,.121f,2.364f,frame);
                p.Box(x,3.528f,1.685f,2.373f,.918f,2.372f,roof,.082f,.082f);
                p.Box(x-.608f,1.871f,.835f,.483f,.871f,.119f,roof);
                p.Box(x+.617f,1.871f,.835f,.465f,.871f,.119f,roof);
                p.Box(x+(i==0?-.843f:.843f),2.707f,1.685f,.108f,.116f,1.84f,frame);
                if(detail)
                {
                    for(int k=-2;k<=2;k++)
                        p.Box(x+(i==0?-.843f:.843f),1.865f,1.685f+k*.298f,.07f,.857f,.061f,Honey);
                    p.Drum(x,4.41f,1.685f,.087f,.433f,.032f,Brass,6);
                    p.Face(V(x,4.839f,1.685f),V(x+.72f,4.684f,1.685f),V(x,4.558f,1.685f),
                        V(x,4.558f,1.685f),i==0?Red:cover);
                }
                else p.Box(x,4.41f,1.685f,.087f,.433f,.087f,Brass);
                Slide(p,x,modern?(i==0?0xeeba39:0xe5523b):Honey,detail);
                // A stair up the far side leaves the slide exits unobstructed.
                int steps=detail?9:5;
                for(int j=0;j<steps;j++)
                    p.Box(x,.079f+(steps-j-1)*1.803f/steps,2.602f+(j+.5f)*2.09f/steps,
                        1.143f,1.803f/steps,2.09f/steps+.006f,Oak);
                for(int j=-1;j<=1;j+=2)
                {
                    p.Beam(V(x+j*.535f,1.711f,2.554f),V(x+j*.535f,.169f,4.659f),.138f,.112f,frame);
                    p.Beam(V(x+j*.535f,2.607f,2.554f),V(x+j*.535f,.953f,4.659f),.088f,.082f,frame);
                    p.Box(x+j*.534f,.076f,4.65f,.091f,.902f,.091f,frame);
                }
            }
            p.Box(-3.429f,1.744f,1.682f,1.41f,.128f,1.423f,Honey);
            for(int s=-1;s<=1;s+=2)
            {
                p.Box(-3.429f,2.658f,1.685f+s*.781f,1.553f,.096f,.104f,frame);
                for(int i=-2;i<=2;i++)
                    p.Box(-3.429f+i*.239f,1.843f,1.685f+s*.78f,.051f,.841f,.049f,Oak);
            }
            // Both rope pairs terminate on a physical top beam.
            for(int i=-1;i<=1;i+=2)
            {
                float x=4.212f+i*2.071f;
                for(int j=-1;j<=1;j+=2)
                    p.Beam(V(x,.087f,1.208f+j*1.338f),V(x,3.132f,1.208f),.149f,.143f,frame);
                p.Box(x,1.219f,1.208f,.13f,.125f,1.732f,frame);
                // The map and far LOD have no moving attachments. Closer
                // batches receive these same pieces once, at the hinge.
                if(!detail)SwingSeat(p,i,SwingPin(i));
            }
            p.Box(4.212f,3.035f,1.208f,4.648f,.176f,.163f,frame);
            p.Box(3.873f,.061f,-3.314f,.634f,.708f,.72f,cover,.39f,.61f);
            p.Beam(V(1.437f,.327f,-3.314f),V(6.309f,1.131f,-3.314f),.128f,.388f,Oak);
            for(int s=-1;s<=1;s+=2)
            {
                p.Box(3.873f+s*2.106f,.79f+s*.349f,-3.314f,.596f,.089f,.431f,s==1?Red:Jade);
                p.Box(3.873f+s*1.68f,.77f+s*.277f,-3.314f,.068f,.43f,.068f,frame);
                p.Box(3.873f+s*1.68f,1.16f+s*.277f,-3.314f,.086f,.075f,.483f,frame);
                Bench(p,s*4.425f,-6.474f,2.441f,1,detail);
            }
        }

        internal static Vector3 SwingPin(int side)=>V(4.212f+side*.955f,3.086f,1.208f);

        static void SwingSeat(CityStreetCraft p,int side,Vector3 pin)
        {
            for(int j=-1;j<=1;j+=2)
                p.Beam(pin+V(.333f*j,0,0),pin+V(.326f*j,-2.497f,side*.19f),.034f,.036f,Steel);
            p.Box(pin.x,pin.y-2.569f,pin.z+side*.19f,.741f,.092f,.387f,side==1?Red:Honey);
        }

        internal static Mesh SwingMesh(int side)
        {
            var p=new CityStreetCraft();
            SwingSeat(p,side,Vector3.zero);
            return p.Finish(side>0?"Park swing red":"Park swing honey");
        }

        static void Slide(CityStreetCraft p,float x,int colour,bool detail)
        {
            int n=detail?9:5;
            Vector3 Point(float t)=>V(x,1.897f-1.584f*t*t*(3-2*t),.889f-3.893f*t);
            var width=Vector3.right*.406f;
            for(int j=0;j<n;j++)
            {
                var a=Point(j/(float)n);var b=Point((j+1)/(float)n);
                p.Face(a-width,a+width,b+width,b-width,colour);
                for(int s=-1;s<=1;s+=2)
                {
                    var u=a+s*width;var v=b+s*width;
                    p.Face(u,v,v+Vector3.up*.169f,u+Vector3.up*.169f,colour);
                    p.Beam(u+Vector3.up*.163f,v+Vector3.up*.163f,.067f,.069f,colour);
                }
            }
            p.Box(x,.057f,-2.863f,.713f,.264f,.297f,Steel);
        }

        static void Bandstand(CityStreetCraft p,int era,bool detail)
        {
            int frame=era==5?Steel:Timber;
            int roof=era==2?0x835238:era==4?0x995744:0xb34636;
            Tile(p,0,.05f,0,17.689f,13.662f,era==2?0xd4b589:0xc0a883);
            p.Box(0,.05f,3.8f,10.569f,.388f,4.935f,Masonry|0x94735b);
            p.Box(0,.431f,3.8f,10.75f,.119f,5.106f,Oak);
            for(int i=0;i<3;i++)
                p.Box(0,.051f+.163f*i,.363f+.345f*i,3.081f-i*.124f,.165f,.373f,Flagstone);
            for(int row=0;row<3;row++)
            for(int s=-1;s<=1;s+=2)
                Bench(p,s*3.232f,-1.377f-row*1.969f,3.878f,1,detail,false,row==1?Honey:Oak);
            for(int s=-1;s<=1;s+=2)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    float x=s*4.864f,z=3.85f+j*2.139f;
                    p.Box(x,.55f,z,.212f,3.829f,.213f,frame);
                    p.Box(x,.554f,z,.424f,.403f,.429f,Flagstone,.33f,.335f);
                    p.Beam(V(x,3.541f,z),V(x-s*.769f,4.426f,z),.106f,.118f,frame);
                }
                p.Box(s*3.853f,.55f,5.914f,1.887f,3.726f,.17f,Red);
                p.Box(s*4.561f,.56f,5.737f,.428f,3.726f,.404f,roof);
                p.Box(s*4.825f,4.166f,3.869f,.182f,.236f,5.214f,frame);
                if(era>=4)
                {
                    p.Box(s*4.114f,.552f,1.937f,.761f,1.361f,.627f,Steel);
                    p.Box(s*4.114f,.633f,1.58f,.665f,1.183f,.119f,0x232628);
                    if(detail)
                    {
                        Medallion(p,V(s*4.114f,1.018f,1.511f),.263f,0x58636a);
                        Medallion(p,V(s*4.114f,1.018f,1.506f),.112f,Steel);
                        Medallion(p,V(s*4.114f,1.556f,1.511f),.133f,0x899492);
                    }
                }
                else
                {
                    p.Drum(s*3.62f,.55f,2.647f,.387f,.526f,.453f,Timber,8);
                    p.Drum(s*3.62f,1.061f,2.647f,.586f,.769f,.638f,Red,12);
                    p.Drum(s*3.62f,1.826f,2.647f,.648f,.081f,.607f,Ivory,12);
                }
                Planter(p,s*6.887f,-3.082f,.773f,3.153f,0xe99458,detail);
            }
            p.Box(0,.55f,6.058f,6.073f,3.89f,.178f,Timber);
            int n=detail?20:10;
            for(int i=0;i<n;i++)
            {
                float x=-3+(i+.5f)*6/n;
                p.Box(x,.558f,5.913f,5.373f/n,3.867f,.156f,(i&1)==0?Oak:Honey);
            }
            // A ribbed acoustic shell opens towards the audience. The
            // fascia follows the same arch in the far and near meshes.
            Vector3 Eave(int i,float z)
            {
                float x=i/6f;
                return V(x*5.694f,4.213f+(1-x*x)*(era==5?1.37f:1.098f),z);
            }
            for(int i=-6;i<6;i++)
            {
                var a=Eave(i,.966f);var b=Eave(i+1,.966f);
                var c=Eave(i+1,6.711f);var d=Eave(i,6.711f);
                p.Face(a,d,c,b,(i&1)==0?roof:era==5?0xcc5b3f:0xad6846);
                p.Beam(a,b,.153f,.137f,frame);
                p.Beam(c,d,.153f,.142f,frame);
                if(detail||i%2==0)p.Beam(a,d,.069f,.076f,era==5?Ivory:frame);
                if(i%2==0 && i!= -6)
                {
                    p.Box(a.x,a.y-.376f,1.273f,.057f,.375f,.061f,frame);
                    p.Drum(a.x,a.y-.513f,1.273f,.194f,.241f,.13f,Lantern,6);
                }
            }
            if(detail && era>=4)
            {
                p.Drum(.594f,.55f,3.027f,.222f,.046f,.191f,Steel,8);
                p.Box(.594f,.584f,3.027f,.037f,1.268f,.036f,Steel);
                p.Beam(V(.597f,1.742f,3.027f),V(.195f,2.113f,3.271f),.046f,.045f,Steel);
                p.Beam(V(.253f,2.061f,3.24f),V(.166f,2.148f,3.301f),.099f,.096f,Slate);
            }
        }
    }
}
