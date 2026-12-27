using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class ResidentPattern
    {
        const int Horse=285,FrontLeg=286,Withers=298,Muzzle=299,Tail=300;

        void Destrier()
        {
            // Bay, liver chestnut, dun, iron grey. Dark points and occasional
            // stockings keep the legs distinct under a broad caparison.
            int colour=(shape+2*(int)culture)%6;
            var hide=new Surface(colour switch
            {
                0=>0xb9653b,1=>0x83503b,2=>0xc2a684,3=>0x93614a,4=>0xd2c8b5,_=>0x735149
            },Felt);
            var mane=new Surface(colour==4?0x5a504a:colour==0?0x542e24:0x302629,Felt);

            // Longitudinal sections. Shorten the underside at the flank,
            // widen the rib cage and carry the point of the shoulder forward.
            int[] trunk=null;
            void Spine(float z,float floor,float top,float w,float sweep=0)
            {
                var row=new int[16];
                for(int i=0;i<row.Length;i++)
                {
                    float a=Tau*i/row.Length,c=Mathf.Cos(a);
                    var p=new Vector3(w*Ease(Mathf.Sin(a),.075f)*(1+.08f*c),
                        Mathf.Lerp(floor,top,.5f-.5f*Ease(c,.12f)),z+sweep*c);
                    row[i]=KitPoint(p,Horse,hide);
                }
                if(trunk==null)Close(row,false);else Join(trunk,row);
                trunk=row;
            }
            Spine(-.837f,1.085f,1.327f,.117f,-.006f);
            Spine(-.77f,.980f,1.412f,.227f,-.015f);
            Spine(-.608f,.873f,1.456f,.286f,-.025f);
            Spine(-.467f,.876f,1.445f,.278f);
            Spine(-.343f,.895f,1.399f,.249f);
            Spine(-.187f,.849f,1.376f,.239f);
            Spine(-.037f,.797f,1.387f,.259f);
            Spine(.161f,.770f,1.431f,.273f);
            Spine(.309f,.804f,1.481f,.265f,-.041f);
            Spine(.444f,.875f,1.469f,.228f,-.051f);
            Spine(.551f,.976f,1.366f,.176f,-.041f);
            Spine(.607f,1.083f,1.273f,.096f,-.002f);
            Close(trunk,true);
            for(int leg=0;leg<4;leg++)HorseLeg(leg,hide,mane);
            HorseCrest(hide,mane);
            HorseHead(hide,mane,colour);
            HorseTail(mane);
            HorseTack();
        }

        void HorseLeg(int leg,Surface hide,Surface mane)
        {
            int control=FrontLeg+leg*3,side=leg%2==0?-1:1;
            bool fore=leg<2;
            float axis=fore?.175f:.181f;
            bool sock=shape==1 && (leg==0||leg==3) || shape==2 && leg==2;
            var hoof=new Surface(sock?0x715c48:0x382e2b,Leather);
            var stocking=sock?Linen.Finish(Felt):mane.Tint(1.23f);
            int[] section=null;
            // The lower hind channel bends at the hock; the front one at
            // the fetlock. The uppermost loop is carried by the barrel.
            void Ring(float y,float z,float w,float d,int segment,float mix=0,float outwards=0)
            {
                var dye=y<.102f?hoof:y<(fore?.43f:.39f)?stocking:hide;
                section=Hoop(10,control+segment,dye,new Vector3(side*(axis+outwards),y,z),w,d,
                    section,segment==0?Horse:control+segment-1,mix,.085f);
            }
            float toe=fore?.399f:-.474f;
            Ring(.007f,toe,.064f,.081f,2);
            Close(section,false);
            Ring(.033f,toe-.003f,.066f,.081f,2);
            Ring(.090f,toe-.018f,.055f,.062f,2);
            Ring(.111f,toe-.022f,.050f,.054f,2);
            Ring(.144f,toe-.045f,.039f,.045f,2);
            Ring(.191f,toe-.064f,.047f,.053f,2,fore?.38f:0);
            Ring(.224f,toe-.058f,.044f,.045f,2,fore?.86f:0);
            if(fore)
            {
                Ring(.312f,.343f,.034f,.037f,1);
                Ring(.466f,.352f,.035f,.041f,1);
                Ring(.534f,.351f,.045f,.050f,1,.20f);
                Ring(.568f,.353f,.050f,.054f,1,.52f);
                Ring(.608f,.350f,.047f,.053f,1,.86f);
                Ring(.735f,.327f,.059f,.075f,0);
                Ring(.859f,.302f,.083f,.103f,0,.08f);
                Ring(.955f,.321f,.097f,.140f,0,.31f);
                Ring(1.091f,.382f,.113f,.157f,0,.69f,-.017f);
                Ring(1.223f,.347f,.104f,.155f,0,.92f,-.029f);
                Ring(1.342f,.292f,.070f,.112f,0,1,-.047f);
            }
            else
            {
                Ring(.324f,-.548f,.035f,.040f,2);
                Ring(.410f,-.559f,.045f,.054f,2,.13f);
                Ring(.466f,-.571f,.055f,.074f,2,.39f);
                Ring(.517f,-.558f,.054f,.077f,2,.73f);
                Ring(.585f,-.517f,.061f,.084f,1);
                Ring(.690f,-.456f,.082f,.108f,1,.17f);
                Ring(.810f,-.422f,.100f,.147f,1,.61f);
                Ring(.913f,-.484f,.116f,.191f,0,.11f);
                Ring(1.021f,-.554f,.131f,.225f,0,.38f,-.004f);
                Ring(1.164f,-.582f,.141f,.225f,0,.78f,-.012f);
                Ring(1.291f,-.592f,.118f,.180f,0,.95f,-.031f);
                Ring(1.385f,-.579f,.081f,.133f,0,1,-.073f);
            }
            Close(section,true);
        }

        void HorseCrest(Surface hide,Surface mane)
        {
            // Each row is shared by the arch, the mane root and the optional
            // neck defence. The latter follows the throat, clear of the jaw.
            int[] last=null,guard=null;
            int left=-1,ridge=-1,right=-1,nearLock=-1,farLock=-1;
            int n=0;
            void NeckRow(float y,float z,float w,float d,float blend,float length)
            {
                int second=blend<0?Horse:Muzzle;
                float mix=Mathf.Abs(blend);
                last=Hoop(16,Withers,hide,new Vector3(0,y,z),w,d,last,second,mix,.075f);
                if(heavy && n<7)
                {
                    var row=new int[13];
                    for(int j=0;j<row.Length;j++)
                    {
                        float a=(j-6)*Tau/16;
                        float r=1.045f+.026f*(n%2);
                        var p=new Vector3(w*Ease(Mathf.Sin(a),.075f)*r,
                            y-.027f*Mathf.Cos(a),z+d*Ease(Mathf.Cos(a),.075f)*r+.013f);
                        row[j]=KitPoint(p,Withers,n==0?trim:panels.Finish(Lames),second,mix);
                        if(guard!=null && j>0)Panel(guard[j-1],guard[j],row[j],row[j-1]);
                    }
                    guard=row;
                }
                if(length>0)
                {
                    // End the first row under the withers. A full-width
                    // row here would poke through the shoulder on the nod.
                    float anchor=n==2?.60f:1;
                    int Strand(float x,float dy,float dz,Surface dye)=>KitPoint(
                        new Vector3(x*anchor,y+dy,z-d+dz+(n==2?.049f:0)),Withers,dye,second,mix);
                    int a=Strand(-w*.54f,.004f,d*.054f,mane);
                    int b=Strand(-.012f,.026f,-length,mane.Tint(1.22f));
                    int c=Strand(w*.57f,.004f,d*.048f,mane);
                    // A swept fringe falls over the crest on both sides.
                    // Longer locks tuck under the next fold toward the neck.
                    float fall=n<4?.061f:n==9?.045f:.084f;
                    int e=Strand(-w*.92f,-fall*.19f,d*.25f-.008f,mane);
                    int f=Strand(w*.94f,-fall*.20f,d*.33f-.009f,mane);
                    if(left>=0)
                    {
                        Panel(left,a,b,ridge);Panel(ridge,b,c,right);
                        Panel(farLock,e,a,left);Panel(right,c,f,nearLock);
                        if(n>3 && n<9)
                        {
                            int tip=Strand(w*1.15f,-fall-.046f,d*.31f-.018f,mane);
                            int crest=Strand(w*.97f,-fall*.58f,d*.24f-.010f,mane.Tint(1.40f));
                            Stitch(nearLock,crest,tip);Stitch(crest,f,tip);
                        }
                    }
                    left=a;ridge=b;right=c;farLock=e;nearLock=f;
                }
                n++;
            }
            NeckRow(1.135f,.431f,.196f,.184f,-.91f,0);
            NeckRow(1.255f,.421f,.208f,.228f,-.59f,0);
            NeckRow(1.378f,.443f,.194f,.241f,-.30f,.032f);
            NeckRow(1.491f,.483f,.166f,.227f,-.08f,.057f);
            NeckRow(1.595f,.525f,.133f,.196f,0,.064f);
            NeckRow(1.694f,.576f,.113f,.166f,.04f,.069f);
            NeckRow(1.779f,.623f,.099f,.144f,.14f,.059f);
            NeckRow(1.844f,.666f,.093f,.122f,.42f,.044f);
            NeckRow(1.889f,.706f,.073f,.084f,.77f,.032f);
            NeckRow(1.905f,.737f,.046f,.059f,.93f,.009f);
            Close(last,true);
        }

        void HorseHead(Surface hide,Surface mane,int colour)
        {
            // Sweep from lip to poll in the plane normal to the bridge
            // of the nose. Deep jowls, hollow throat latch and flatter brow.
            var nose=new Surface(colour==4?0x796966:0x553b33,Felt);
            int[] row=null;
            Vector3 Face(float y,float z,float width,float front,float jaw,float angle)
            {
                float c=Mathf.Cos(angle),r=(c>0?front:jaw)*Ease(c,.074f);
                return new Vector3(width*Ease(Mathf.Sin(angle),.085f),y+.61f*r,z+.792f*r);
            }
            void Level(float y,float z,float w,float f,float jaw,Surface dye)
            {
                var ring=new int[16];
                for(int i=0;i<ring.Length;i++)
                    ring[i]=KitPoint(Face(y,z,w,f,jaw,Tau*i/16),Muzzle,dye);
                if(row==null)Close(ring,false);else Join(row,ring);
                row=ring;
            }
            Level(1.469f,1.018f,.059f,.047f,.064f,nose);
            Level(1.489f,1.009f,.081f,.077f,.087f,nose);
            Level(1.532f,.981f,.090f,.087f,.088f,nose.Tint(1.13f));
            Level(1.575f,.949f,.080f,.080f,.089f,hide);
            Level(1.645f,.898f,.081f,.084f,.097f,hide);
            Level(1.720f,.841f,.104f,.094f,.135f,hide);
            Level(1.776f,.799f,.129f,.108f,.155f,hide);
            Level(1.831f,.762f,.121f,.105f,.128f,hide);
            Level(1.877f,.731f,.102f,.085f,.092f,hide);
            Level(1.909f,.714f,.069f,.051f,.060f,hide);
            Close(row,true);

            void Bridle(float y,float z,float w,float depth,float jaw,float h,Surface leather)
            {
                var a=new int[16];var b=new int[16];
                for(int i=0;i<16;i++)
                {
                    var p=Face(y,z,w,depth,jaw,Tau*i/16);
                    var offset=new Vector3(0,.79f,-.61f)*h;
                    a[i]=KitPoint(p-offset,Muzzle,leather);
                    b[i]=KitPoint(p+offset,Muzzle,leather);
                }
                Join(a,b);
            }
            Bridle(1.586f,.941f,.086f,.089f,.101f,.016f,Strap);
            Bridle(1.598f,.932f,.088f,.093f,.104f,.004f,Buff);
            Bridle(1.870f,.736f,.119f,.107f,.130f,.018f,heavy?trim:Hide);
            if(heavy || colour is 0 or 3 or 5)
            {
                // A narrow blaze or a broad, ridged metal chamfron. Leave
                // the eyes, nostrils and lower muzzle uncovered.
                var blaze=heavy?panels.Finish(Metal):Linen.Finish(Felt);
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 F(float x,float y,float z)=>new(side*x,y,z);
                    Vector3 p=F(0,1.902f,.844f),q=F(0,1.793f,.926f),r=F(0,1.656f,1.008f);
                    var a=heavy?F(.082f,1.884f,.814f):F(.032f,1.895f,.838f);
                    var b=heavy?F(.052f,1.782f,.907f):F(.016f,1.790f,.919f);
                    var c=heavy?F(.039f,1.645f,.993f):F(.012f,1.651f,1.003f);
                    Patch(Muzzle,blaze,p,a,b,q);Patch(Muzzle,blaze,q,b,c,r);
                    if(heavy)RibbonStrip(Muzzle,trim,Vector3.right*.006f,a,b,c);
                }
            }
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 F(float x,float y,float z)=>new(side*x,y,z);
                // Cupped pinna with a dark inset, tilted out from the poll.
                float z=side>0?.735f:.699f;
                var ear=Hoop(7,Muzzle,hide,F(.074f,1.869f,.696f),.031f,.044f);
                ear=Hoop(7,Muzzle,hide,F(.088f,1.935f,.698f),.035f,.041f,ear);
                ear=Hoop(7,Muzzle,hide,F(.108f,1.994f,z),.023f,.028f,ear);
                ear=Hoop(7,Muzzle,mane,F(.117f,2.024f,z+.016f),.006f,.010f,ear);
                Close(ear,true);
                Patch(Muzzle,mane,F(.090f,1.922f,.740f),F(.073f,1.957f,.737f),
                    F(.117f,2.014f,z+.031f),F(.113f,1.961f,.738f));

                // Almond-shaped eye rim and a single catchlight large
                // enough to survive the pixel pass on a mounted portrait.
                void Mark(Vector3 centre,Vector3 along,Vector3 up,Surface dye)
                {
                    var outline=new int[8];
                    for(int i=0;i<8;i++)
                    {
                        float a=Tau*i/8;
                        outline[i]=KitPoint(centre+along*Mathf.Cos(a)+up*Mathf.Sin(a),Muzzle,dye);
                    }
                    Close(outline,side<0);
                }
                var eye=F(.119f,1.823f,.820f);
                Mark(eye,F(-.013f,-.009f,.033f),F(.001f,.024f,.004f),mane);
                Mark(eye+F(.004f,0,.002f),F(-.011f,-.007f,.026f),F(.001f,.017f,.004f),Black);
                Mark(eye+F(.006f,.005f,.009f),F(-.003f,0,.007f),F(0,.007f,0),Linen);
                Mark(F(.075f,1.547f,1.030f),F(-.012f,-.020f,.011f),F(-.010f,.011f,.012f),Black);
                RibbonStrip(Muzzle,mane,Vector3.up*.005f,F(.082f,1.515f,.940f),
                    F(.080f,1.486f,.986f),F(.056f,1.463f,1.016f));

                var bit=F(.095f,1.528f,.946f);
                var boss=F(.133f,1.771f,.792f);
                RibbonStrip(Muzzle,Strap,Vector3.forward*.016f,
                    F(.096f,1.908f,.713f),F(.123f,1.834f,.753f),boss,
                    F(.117f,1.708f,.836f),F(.089f,1.626f,.905f),bit);
                RibbonStrip(Muzzle,Strap,Vector3.up*.014f,boss,
                    F(.134f,1.747f,.761f),F(.096f,1.690f,.692f),F(.047f,1.682f,.682f));
                Rod(Muzzle,Brass,boss-F(.008f,0,0),boss+F(.008f,0,0),.023f,.021f,8);
                Rod(Muzzle,Brass,bit-F(.017f,0,0),bit+F(.018f,0,0),.027f,.025f,9);
                Rod(Muzzle,Strap,bit+F(.018f,0,0),bit+F(.021f,0,0),.015f,.014f,7);

                // Seat -> withers -> bit, with two-weight bends at the
                // turning points. The bit end stays on the moving muzzle.
                int lo=-1,hi=-1;
                void Rein(Vector3 p,int joint,int other=0,float weight=0)
                {
                    var r=F(.003f,.010f,0);
                    int a=KitPoint(p-r,joint,Strap,other,weight);
                    int b=KitPoint(p+r,joint,Strap,other,weight);
                    if(lo>=0)Panel(lo,hi,b,a);
                    lo=a;hi=b;
                }
                Rein(F(.156f,1.578f,.184f),Horse);
                Rein(F(.188f,1.524f,.360f),Horse,Withers,.36f);
                Rein(F(.206f,1.454f,.550f),Withers,Horse,.25f);
                Rein(F(.180f,1.431f,.707f),Withers,Muzzle,.51f);
                Rein(F(.147f,1.461f,.833f),Muzzle,Withers,.19f);
                Rein(bit+F(.018f,0,0),Muzzle);
            }
            RibbonStrip(Muzzle,mane,Vector3.right*.038f,
                new Vector3(0,1.886f,.668f),new Vector3(0,1.924f,.726f),
                new Vector3(.012f,1.925f,.772f),new Vector3(.021f,1.899f,.818f));
        }

        void HorseTail(Surface mane)
        {
            // The dock is seated in the croup. A gradual change of weight
            // along the fall leaves the root still while the ends sweep.
            int[] section=null;
            void Lock(float x,float y,float z,float w,float d,float anchored)
            {
                var row=new int[12];
                for(int i=0;i<12;i++)
                {
                    float a=Tau*i/12,loosen=(i%2==0?1f:.83f);
                    var p=new Vector3(x+w*loosen*Mathf.Sin(a),
                        y-(1-anchored)*.033f*Mathf.Cos(3*a),z+d*loosen*Mathf.Cos(a));
                    row[i]=KitPoint(p,Tail,i%3==0?mane.Tint(1.19f):mane,Horse,anchored);
                }
                if(section==null)Close(row,false);else Join(section,row);
                section=row;
            }
            Lock(-.034f,.326f,-1.094f,.016f,.023f,0);
            Lock(-.021f,.417f,-1.038f,.056f,.052f,.02f);
            Lock(.006f,.585f,-.985f,.081f,.078f,.09f);
            Lock(.024f,.790f,-.956f,.091f,.096f,.18f);
            Lock(.025f,1.031f,-.954f,.085f,.091f,.39f);
            Lock(.009f,1.203f,-.918f,.073f,.074f,.62f);
            Lock(0,1.301f,-.858f,.066f,.061f,.84f);
            Lock(0,1.344f,-.779f,.043f,.063f,1);
            Close(section,true);
            // Tapered locks break up the lower silhouette. Follow the
            // same dock weights as the core so the swish stays connected.
            for(int side=-1;side<=1;side+=2)
            {
                int[] bundle=null;
                void Strand(float x,float y,float z,float w,float mix)
                {
                    bundle=Hoop(5,Tail,mane.Tint(side>0?1.29f:1.12f),
                        new Vector3(side*x,y,z),w,w*1.71f,bundle,Horse,mix);
                }
                Strand(.017f,.364f+.038f*side,-1.016f+.041f*side,.004f,0);
                Close(bundle,false);
                Strand(.047f,.507f,-.992f+.052f*side,.024f,.05f);
                Strand(.049f,.726f,-.963f+.058f*side,.033f,.16f);
                Strand(.048f,.963f,-.952f+.033f*side,.026f,.33f);
                Strand(.031f,1.165f,-.926f,.012f,.58f);
                Close(bundle,true);
            }
        }

        void HorseTack()
        {
            var clothColour=early?Buff:coat;
            var edging=early?Linen:accent;
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 At(float x,float y,float z)=>new(side*x,y,z);
                // Follow the croup and tuck the cloth under the rider's
                // knees. Consecutive stations share a single shaped hem.
                int[] previous=null;
                void Drape(float z,float top,float width,float hem)
                {
                    int V(float x,float y,Surface s)=>KitPoint(At(x,y,z),Horse,s);
                    int[] row={
                        V(0,top,clothColour),V(width*.50f,top-.034f,clothColour),
                        V(width*.83f,top-.108f,clothColour),V(width,.5f*(1.323f+hem)+.056f,clothColour),
                        V(width+.007f,hem+.064f,clothColour),
                        V(width+.008f,hem+.046f,edging),V(width+.009f,hem+.019f,backing),
                        V(width+.010f,hem,trim)
                    };
                    if(previous!=null)
                        for(int k=1;k<row.Length;k++)
                        {
                            if(side==1)Panel(previous[k-1],row[k-1],row[k],previous[k]);
                            else Panel(previous[k-1],previous[k],row[k],row[k-1]);
                        }
                    previous=row;
                }
                Drape(-.670f,1.467f,.312f,1.178f);
                Drape(-.604f,1.481f,.324f,1.031f);
                Drape(-.518f,1.476f,.321f,.941f);
                Drape(-.425f,1.454f,.311f,.979f);
                Drape(-.324f,1.420f,.306f,1.018f);
                Drape(-.224f,1.398f,.301f,1.021f);
                Drape(-.099f,1.399f,.285f,1.018f);
                Drape(.027f,1.416f,.278f,.977f);
                Drape(.117f,1.443f,.288f,1.018f);
                Drape(.183f,1.466f,.291f,1.125f);

                if(heavy)
                {
                    for(int k=0;k<3;k++)
                    {
                        float y=1.296f-.092f*k;
                        var lamella=panels.Finish(Lames).Tint(1-.051f*k);
                        RibbonStrip(Horse,lamella,Vector3.up*.055f,
                            At(.315f+.005f*k,y+.019f,-.632f+.014f*k),
                            At(.334f+.004f*k,y,-.505f),At(.324f+.004f*k,y,-.358f),
                            At(.313f+.004f*k,y+.014f,-.205f));
                    }
                }
                else if(!early)
                {
                    Pouch(Horse,At(.319f,1.202f,-.426f),.214f,.177f,Hide,90*side);
                }
                if(!early)
                {
                    Rod(Horse,backing,At(.279f,1.362f,-.590f),At(.253f,1.362f,-.310f),.060f,0,10);
                    for(int k=0;k<2;k++)
                        Rod(Horse,Strap,At(.274f-.014f*k,1.362f,-.557f+.162f*k),
                            At(.271f-.014f*k,1.362f,-.526f+.162f*k),.064f);
                }

                // Breastplate, girth, stirrup leather and a closed iron bow.
                float rim=heavy?.032f:0;
                RibbonStrip(Horse,Hide,Vector3.up*.039f,At(.225f,1.378f,.120f),
                    At(.263f,1.306f,.271f),At(.286f,1.225f,.394f),
                    At(.236f,1.163f,.511f+rim),At(.166f,1.122f,.588f+rim),
                    At(.090f,1.094f,.622f+rim),At(0,1.087f,.634f+rim));
                RibbonStrip(Horse,trim,Vector3.up*.008f,At(.267f,1.306f,.277f),
                    At(.291f,1.225f,.399f),At(.241f,1.163f,.517f+rim),
                    At(.170f,1.122f,.594f+rim),At(.093f,1.094f,.628f+rim),At(0,1.087f,.640f+rim));
                Rod(Horse,Brass,At(.272f,1.226f,.395f),At(.304f,1.226f,.400f),.037f,.032f,8);
                RibbonStrip(Horse,Strap,Vector3.forward*.034f,At(.224f,1.286f,.107f),
                    At(.288f,1.079f,.104f),At(.289f,.991f,.101f),At(.264f,.905f,.096f),
                    At(.220f,.832f,.092f),At(.156f,.790f,.089f),At(.082f,.766f,.086f),At(0,.759f,.084f));
                RibbonStrip(Horse,Strap,Vector3.forward*.021f,At(.202f,1.425f,-.036f),
                    At(.318f,1.148f,.011f),At(.336f,.911f,.018f));
                Rod(Horse,Brass,At(.265f,.764f,.021f),At(.408f,.764f,.021f),.014f);
                Rod(Horse,Brass,At(.402f,.766f,.021f),At(.386f,.875f,.020f),.011f);
                Rod(Horse,Brass,At(.386f,.875f,.020f),At(.335f,.924f,.018f),.011f);
                Rod(Horse,Brass,At(.270f,.764f,.021f),At(.299f,.894f,.018f),.011f);
            }
            var clasp=new Vector3(0,1.087f,heavy?.676f:.644f);
            Rod(Horse,Brass,clasp-Vector3.forward*.027f,clasp,.070f,.064f,10);
            Rod(Horse,heavy?panels:edging,clasp,clasp+Vector3.forward*.011f,.050f,.045f,8);
            Rod(Horse,Brass,clasp+Vector3.forward*.011f,clasp+Vector3.forward*.020f,.025f,.018f,8);

            int[] seat=null;
            void Saddle(float z,float y,float w,float depth)
            {
                var row=new int[12];
                for(int i=0;i<12;i++)
                {
                    float a=Tau*i/12;
                    row[i]=KitPoint(new Vector3(w*Ease(Mathf.Sin(a),.16f),
                        y-depth*Ease(Mathf.Cos(a),.23f),z),Horse,Hide);
                }
                if(seat==null)Close(row,false);else Join(seat,row);
                seat=row;
            }
            Saddle(-.345f,1.481f,.181f,.071f);
            Saddle(-.289f,1.463f,.203f,.082f);
            Saddle(-.174f,1.418f,.199f,.050f);
            Saddle(-.046f,1.416f,.171f,.050f);
            Saddle(.057f,1.448f,.157f,.065f);
            Saddle(.102f,1.477f,.141f,.061f);
            Close(seat,true);
        }
    }
}
