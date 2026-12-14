using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal enum StockPart : byte { Torso, Head, Fore, Hind, Tail, Ears, Fold, Distant }

    // Joint coordinates are authored in a common ox-sized space. Breed scale
    // changes the whole skeleton together. Feet stay at y=0 on a planted stride.
    public static partial class TownArchitecture
    {
        static readonly Mesh[,] livestockMesh=new Mesh[5,8];
        internal static float Withers(FarmAnimal a) => a switch
        {
            FarmAnimal.Sheep=>.64f, FarmAnimal.Goat=>.57f,
            FarmAnimal.Horse=>1.08f, FarmAnimal.Hen=>.335f, _=>1f
        };

        internal static Vector3 FarmPivot(FarmAnimal a,StockPart part,int side=1)
        {
            bool hen=a==FarmAnimal.Hen;
            return part switch
            {
                StockPart.Head=>hen?P(0,.81f,.225f):P(0,1.033f,.484f),
                StockPart.Ears=>hen?P(0,.53f,.43f):P(0,.334f,.577f),
                StockPart.Fore=>P(side*.211f,.822f,.409f),
                StockPart.Hind=>hen?P(side*.123f,.513f,-.04f):P(side*.213f,.822f,-.441f),
                StockPart.Tail=>hen?P(0,.766f,-.31f):P(0,1.089f,-.716f),
                _=>Vector3.zero
            };
        }

        internal static Mesh StockModel(FarmAnimal a,StockPart part)
        {
            if(part==StockPart.Fold)a=FarmAnimal.Cattle;
            var keep=livestockMesh[(int)a,(int)part];
            if(keep)return keep;
            if(part==StockPart.Distant)
            {
                var pieces=new System.Collections.Generic.List<CombineInstance>();
                void Part(StockPart node,Vector3 at) =>
                    pieces.Add(new CombineInstance{mesh=StockModel(a,node), transform=Matrix4x4.Translate(at)});
                Part(StockPart.Torso,Vector3.zero);
                var head=FarmPivot(a,StockPart.Head);
                Part(StockPart.Head,head);
                Part(StockPart.Ears,head+FarmPivot(a,StockPart.Ears));
                Part(StockPart.Tail,FarmPivot(a,StockPart.Tail));
                for(int sign=-1;sign<=1;sign+=2)
                {
                    if(a!=FarmAnimal.Hen)Part(StockPart.Fore,FarmPivot(a,StockPart.Fore,sign));
                    Part(StockPart.Hind,FarmPivot(a,StockPart.Hind,sign));
                }
                var closed=new Mesh { name="Fold / "+a, hideFlags=HideFlags.DontSave };
                closed.CombineMeshes(pieces.ToArray());
                return livestockMesh[(int)a,(int)part]=closed;
            }
            const uint ink=0x302725,cream=0xf2ddb2,hoof=0x4c3930,rope=0xc58f4d,
                ebony=0x352925,white=0xf1ead6,rose=0xbd7866,horn=0xe8cca0,collar=0x9c4531;
            bool sheep=a==FarmAnimal.Sheep, bull=a==FarmAnimal.Cattle, hen=a==FarmAnimal.Hen,
                goat=a==FarmAnimal.Goat, horse=a==FarmAnimal.Horse;
            uint coat=horse?0x9a5137u:sheep?0xe1d1adu:goat?0xc5a17eu:hen?0xb45c2du:0xb36b40u;
            uint face=sheep?0x64473bu:goat?0x785039u:coat;
            var f=new Form(false);
            void Block(float x,float y,float z,float dx,float dy,float dz,uint c) =>
                f.Box(x,y-dy*.5f,z,dx,dy,dz,c);
            void Span(Vector3 p,Vector3 q,float width,float depth,uint c)=>f.Beam(p,q,width,depth,c);
            void Oval(float x,float y,float z,float rx,float ry,float rz,uint c)
            {
                f.Round(x,y-ry,z,rx*.59f,rz*.58f,ry*.68f,1.695f,Shade(c,-10),8);
                f.Round(x,y-ry*.32f,z,rx,rz,ry*.81f,.934f,c,8);
                f.Round(x,y+ry*.49f,z,rx*.934f,rz*.934f,ry*.51f,.62f,Shade(c,7),8);
            }
            switch(part)
            {
                case StockPart.Fold: Paddock(f); break;
                case StockPart.Torso:
                    if(hen)
                    {
                        Oval(0,.637f,0,.326f,.343f,.474f,coat);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Oval(.243f*s,.665f,-.063f,.129f,.214f,.309f,0x8e492e);
                            for(int k=0;k<3;k++)Block(.345f*s,.76f-.073f*k,-.147f,.062f,.041f,.31f,Shade(0xd08a49,k*7));
                        }
                        break;
                    }
                    Oval(0,.945f,-.021f,horse?.32f:.382f,horse?.329f:.37f,.758f,coat);
                    Oval(0,1.021f,-.474f,.342f,.321f,.315f,Shade(coat,-9));
                    Oval(0,1.018f,.387f,.334f,.315f,.341f,coat);
                    if(sheep)
                    {
                        for(int k=0;k<5;k++)
                        {
                            float z=(k-2)*.268f;
                            Oval(0,1.259f,z,.237f,.157f,.194f,Shade(0xede2c4,k*2));
                            for(int s=-1;s<=1;s+=2)
                                Oval(.296f*s,1.06f+.031f*(k&1),z,.134f,.246f,.195f,Shade(coat,k*3));
                        }
                    }
                    if(bull)
                    {
                        Oval(0,.634f,-.284f,.18f,.134f,.221f,rose);
                        for(int s=-1;s<=1;s+=2)
                        {
                            float z=s>0?.198f:-.223f;
                            Block(.341f*s,.985f,z,.091f,.334f,.283f,white);
                            Block(.295f*s,1.153f,z-.038f,.127f,.186f,.331f,white);
                            Block(.284f*s,.942f,-1.7f*z,.146f,.223f,.166f,0x5e3a2c);
                        }
                    }
                    if(goat)Block(0,1.292f,0,.115f,.063f,1.215f,0x654735);
                    break;
                case StockPart.Head:
                    if(hen)
                    {
                        Span(Vector3.zero,P(0,.315f,.212f),.259f,.241f,rope);
                        Oval(0,.347f,.34f,.211f,.201f,.226f,0xd59449);
                        Block(0,.32f,.599f,.151f,.091f,.161f,0xf1bb47);
                        Block(0,.158f,.497f,.093f,.141f,.103f,0xb93828);
                        for(int s=-1;s<=1;s+=2)Block(s*.182f,.388f,.4f,.08f,.064f,.054f,ink);
                        break;
                    }
                    Span(P(0,.012f,0),P(0,.232f,.493f),horse?.296f:.384f,horse?.44f:.334f,coat);
                    if(horse)Span(P(0,.248f,-.066f),P(0,.473f,.455f),.11f,.136f,ebony);
                    if(!horse)
                    {
                        Block(0,.098f,.299f,.406f,.401f,.058f,collar);
                        Block(0,-.144f,.308f,.108f,.103f,.08f,0xd7a24e);
                        Block(0,-.203f,.308f,.133f,.038f,.105f,rope);
                    }
                    Oval(0,.172f,.604f,.218f,.212f,.23f,face);
                    Span(P(0,.136f,.693f),P(0,horse?-.108f:-.019f,.908f),.253f,.218f,face);
                    Block(0,.185f,.818f,.085f,.211f,.047f,cream);
                    float y=horse?-.129f:-.045f;
                    Oval(0,y,.924f,.202f,.115f,.122f,bull?rose:hoof);
                    for(int s=-1;s<=1;s+=2)
                    {
                        Block(s*.105f,y+.018f,1.038f,.047f,.034f,.026f,ink);
                        Block(s*.185f,.206f,.713f,.043f,.062f,.071f,ink);
                        Block(s*.207f,.214f,.727f,.011f,.019f,.019f,white);
                        if(horse||sheep)continue;
                        var root=P(s*.134f,.316f,.581f);
                        var turn=P(s*(goat?.201f:.323f),.421f,goat?.489f:.569f);
                        Span(root,turn,.086f,.096f,horn);
                        Span(turn,P(s*(goat?.213f:.361f),goat?.595f:.512f,goat?.264f:.632f),.053f,.058f,cream);
                    }
                    if(goat)Span(P(0,-.039f,.83f),P(0,-.306f,.781f),.092f,.086f,ebony);
                    break;
                case StockPart.Ears:
                    if(hen)
                    {
                        for(int k=0;k<3;k++)Block(0,.022f-.024f*Mathf.Abs(k-1),.08f-.101f*k,.074f,.155f,.09f,0xd83927);
                        break;
                    }
                    for(int s=-1;s<=1;s+=2)
                    {
                        var root=P(s*.126f,-.061f,-.042f);
                        var tip=P(s*(horse?.176f:.356f),horse?.21f:-.113f,-.093f);
                        Span(root,tip,.117f,.074f,face);
                        Span(root+Vector3.forward*.04f,tip+Vector3.forward*.04f,.052f,.038f,rose);
                    }
                    break;
                case StockPart.Fore:
                case StockPart.Hind:
                    if(hen)
                    {
                        Span(Vector3.zero,P(0,-.263f,-.032f),.055f,.074f,0xc99637);
                        Span(P(0,-.263f,-.032f),P(0,-.483f,.041f),.056f,.055f,0xe4ad45);
                        for(int k=-1;k<=1;k++)Span(P(0,-.481f,0),P(.107f*k,-.489f,.178f),.038f,.036f,0xc99637);
                        break;
                    }
                    var knee=P(0,-.391f,part==StockPart.Fore?.018f:-.101f);
                    Span(P(0,.146f,0),knee,.202f,part==StockPart.Fore?.211f:.246f,part==StockPart.Fore?coat:Shade(coat,-8));
                    Span(knee,P(0,-.738f,0),.113f,.118f,sheep?face:Shade(coat,-22));
                    if(!sheep)Block(0,-.655f,-.014f,.128f,.181f,.138f,white);
                    Block(0,-.768f,.034f,.142f,.108f,.178f,hoof);
                    break;
                case StockPart.Tail:
                    if(hen || goat)
                    {
                        for(int k=-1;k<=1;k++)
                            Span(Vector3.zero,P(k*.126f,.263f,-.343f+.089f*k),.088f,.147f,hen?(k==0?0x1e3c3cu:0x795031u):face);
                        break;
                    }
                    float end=sheep?-.23f:-.67f;
                    Span(Vector3.zero,P(0,end*.42f,-.147f),horse?.178f:.063f,horse?.145f:.072f,horse?ebony:coat);
                    Span(P(0,end*.42f,-.147f),P(0,end,-.234f),horse?.155f:.055f,horse?.161f:.057f,horse?ebony:coat);
                    Block(0,end,-.228f,.112f,.137f,.097f,sheep?cream:ebony);
                    break;
            }
            return livestockMesh[(int)a,(int)part]=f.Finish("Farm / "+a+" / "+part);
        }

        // The small basin is fed by the high one. Aim the underside of the
        // muzzle at the water, using the same hinge as the head mesh.
        internal const float LowTroughRadius=.223f;
        internal static readonly Vector3 MuzzleLip=new(0,-.145f,.924f);
        internal static Vector3 StockWater(FarmAnimal a) =>
            a==FarmAnimal.Cattle ? P(5.701f,.406f,4.578f) : P(4.918f,.221f,3.969f);
        internal static Vector3 DrinkingStand(FarmAnimal a,float size,out float dip)
        {
            var hinge=FarmPivot(a,StockPart.Head);
            var water=StockWater(a);
            float drop=hinge.y-water.y/size;
            dip=(Mathf.Asin(Mathf.Clamp(drop/MuzzleLip.magnitude,-1,1))-
                 Mathf.Atan2(-MuzzleLip.y,MuzzleLip.z))*Mathf.Rad2Deg;
            var lip=hinge+Quaternion.Euler(dip,0,0)*MuzzleLip;
            return P(water.x,0,water.z-lip.z*size);
        }

        // Low, open railings leave sight lines to the stock. A tied gate,
        // shaded water trough and a small hayrick are outside the walking runs.
        static void Paddock(Form f)
        {
            const uint pole=0x805638, cap=0xdaa46d, oak=0xa37242, shade=0x5e402d;
            const uint straw=0xd2ac52, dry=0xb19248, roof=0xaf8955, water=0x549596;
            void Bar(Vector3 p,Vector3 q,float d,uint c)=>f.Beam(p,q,d,d,c);
            void Post(float x,float z,float h)
            {
                f.Box(x,-.016f,z,.115f,h,.122f,pole);
                f.Box(x,h-.045f,z,.136f,.044f,.136f,cap);
                f.Box(x,.012f,z,.142f,.196f,.152f,shade);
            }
            for(int s=-1;s<=1;s+=2)
            {
                float z=s*5.45f;
                for(int j=0;j<=7;j++)Post((j-3.5f)*1.94f,z,1.09f+.032f*Mathf.Sin(j*14));
                for(int i=1;i<=4;i++)Post(s*6.79f,(i-2.5f)*2.18f,1.096f);
                for(int tier=0;tier<2;tier++)
                {
                    float y=.392f+.434f*tier;
                    f.Box(s*6.79f,y,0,.07f,.119f,10.89f,oak);
                    if(s>0)f.Box(0,y,z,13.56f,.119f,.076f,oak);
                    else
                    {
                        f.Box(3.88f,y,z,5.8f,.119f,.076f,oak);
                        f.Box(-3.88f,y,z,5.8f,.119f,.076f,oak);
                        f.Box(0,y,z-.072f,1.78f,.101f,.065f,cap);
                    }
                }
                f.Box(.83f*s,.208f,-5.524f,.109f,.846f,.086f,oak);
                f.Box(.913f*s,.82f,-5.55f,.265f,.069f,.101f,shade);
            }
            Bar(P(-.789f,.344f,-5.55f),P(.81f,.912f,-5.55f),.079f,oak);
            for(int j=0;j<2;j++)
            {
                float x=4.35f+j*1.93f;
                Post(x,4.078f,2.318f);
                Post(x,5.265f,2.318f);
                Bar(P(x,2.26f,3.938f),P(x,2.699f,4.696f),.108f,pole);
                Bar(P(x,2.699f,4.696f),P(x,2.26f,5.45f),.108f,pole);
            }
            for(int n=0;n<13;n++)
            {
                float x=4.136f+.197f*n;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var start=P(x,2.697f,4.696f);
                    var end=P(x,2.238f,4.696f+sign*.812f);
                    f.Beam(start,end,.214f,.109f,Shade(roof,n%3*6));
                }
            }
            f.Box(5.312f,2.703f,4.696f,2.658f,.163f,.144f,pole);
            for(int j=0;j<2;j++)
            {
                f.Box(5.31f,0,4.33f+j*.668f,2.24f,.484f,.068f,pole);
                f.Box(4.214f+j*2.188f,0,4.665f,.07f,.484f,.72f,pole);
            }
            f.Box(5.322f,.344f,4.666f,2.12f,.062f,.591f,water);
            var low=StockWater(FarmAnimal.Goat);
            for(int side=-1;side<=1;side+=2)
            {
                f.Box(low.x,0,low.z+side*(LowTroughRadius-.0245f),1.017f,.259f,.049f,oak);
                f.Box(low.x+side*.486f,0,low.z,.049f,.259f,.385f,pole);
            }
            f.Box(low.x,low.y-.037f,low.z,.938f,.037f,.349f,water);
            f.Box(low.x,.288f,4.214f,.133f,.073f,.284f,shade);
            for(int j=0;j<4;j++)
            {
                float x=-5.94f+(j<3?j*.803f:.431f),y=j<3?0:.577f;
                f.Box(x,y,4.763f,.788f,.571f,.992f,j%2==0?dry:straw);
                for(int k=0;k<4;k++)f.Box(x,y+.101f+.131f*k,4.766f,.811f,.049f,1,Shade(straw,k*6));
                for(int k=-1;k<=1;k+=2) f.Box(x+.206f*k,y,4.76f,.033f,.591f,1.034f,shade);
            }
            // Uneven clumps, not a second rectangular lawn over the landscape.
            for(int i=1;i<=76;i++)
            {
                float x=Mathf.Sin(i*8.31417f)*6.311f,z=Mathf.Cos(i*18.771f)*5.18f;
                for(int k=0;k<5;k++)
                {
                    float s=Mathf.Sin(i+k*38.66f), v=Mathf.Cos(k*5.937f);
                    var a=P(x+s*.18f,.009f,z+.124f*v);
                    var b=a+P(.079f*v,0,.084f*s);
                    var t=a+P(.086f*s,.218f-.076f*v,.154f*v);
                    uint leaf=k%2==0?0x91843du:0x88944bu;
                    f.Tri(a,b,t,Vector3.up,leaf);f.Tri(a,t,b,Vector3.down,leaf);
                }
            }
        }
    }
}
