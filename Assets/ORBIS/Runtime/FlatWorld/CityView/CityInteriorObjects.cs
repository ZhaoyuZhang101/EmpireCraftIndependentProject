using UnityEngine;

namespace Orbis.Flat
{
    internal enum CityInteriorPart : byte
    {
        DoorLeaf,Candle,Pendant,Amber,Flame,Steam,Sparks,Drop,Quilt,Screen,
        Rug,Crate,Bag,Packet,Cloth,Bread,Meal,Tureen,Paper,Metal,Parcel,Dough,Grain,Chef,
        Cap,Pack,FlashRed,FlashBlue,WindWheel,WaterWheel,Millstone,Bellows,Shuttle,Pot,
        Robot,Joint,WeldTip,WeldGlow,Belt,Scale,ScaleBowl,Escalator,Scanner,QueueCart,
        Forklift,Fork,Truck,Ambulance,Stretcher,Carriage,SlidingDoor,Ferry,Wake,CourtBall,Brick,Sling,Hoist,
        Binocular,StageLamp,DarkLamp,PianoKey,
        Apples,Greens,Lemons,CartonBlue,CartonRed,CartonGreen,Roll,FlourSack,CoffeeBag,Takeaway,MedicDoor,ScrubCap,Booster,Chalk,Ink,ScreenRow,CarVestibule,CarCab,FishBasket,Hawser,
        Timber,Panel,WoodCurl,CarvedDoor,Ingot,Spindle,MeatBasket,ProduceBasket,
        QuarryBlock,Ashlar,StoneChip,GrainSieve,SiftedGrain,
        MillPulley,MillCog,BeltStitch,RaceFoam,FlourStream,StretcherLegs,
        MedicineDrawer, LightWarp, IndigoWarp, Heddle, Reed, Batten, ReedArm, WovenPanel, Count
    }

    internal sealed partial class CityInteriorArt
    {
        // Rigid shift headwear in the fitted head socket, shared by the
        // kitchen, hospital and construction crews. No separate draw per fold.
        static void WorkHeadwear(CityStreetCraft p,CityInteriorPart part)
        {
            bool chef=part==CityInteriorPart.Chef;
            bool medical=part==CityInteriorPart.ScrubCap;
            int sides=chef?36:medical?28:32;
            var a=new Vector3[sides];
            var b=new Vector3[sides];
            Vector3[] last=null;

            // The two reusable rings follow the lining, hem, band and crown
            // in order. Heights and radii are in millimetres at the socket.
            void Turn(int dye,float y,float w,float d,float pitch=0,float fold=0,
                float peak=0,float ridge=0,float twist=0,int trim=0)
            {
                var row=last==a?b:a;
                for(int i=0;i<sides;i++)
                {
                    float angle=(i+twist)*(2*Mathf.PI/sides);
                    float s=Mathf.Sin(angle),c=Mathf.Cos(angle);
                    float lip=peak*Mathf.Clamp01((c-.43f)*2.3f);
                    float fluting=chef?(i%3==1?-1:i%3==0?.43f:.64f):(i&1)==0?1:-1;
                    float relief=fold*(fluting+.42f*Mathf.Sin(5*angle+.035f*y));
                    float lift=ridge*Mathf.Clamp01(1-Mathf.Abs(s)*3.7f);
                    if(chef)lift+=fold*(.58f*s+.32f*Mathf.Sin(3*angle));
                    row[i]=new Vector3((w+relief)*s,y+pitch*c+lift-lip*.16f,
                        (d+relief)*c+lip)*.001f;
                }
                if(last!=null)
                    for(int i=0;i<sides;i++)
                    {
                        int k=(i+1)%sides;
                        int panel=Mathf.Min(i,sides-1-i);
                        int shade=trim==0?dye:chef ? (i%3==0?trim:dye)
                            : medical ? (panel==2 || panel==10?trim:dye)
                            : (panel is 5 or 7 or 9?trim:dye);
                        p.Face(last[i],last[k],row[k],row[i],shade);
                    }
                last=row;
            }
            void Seal(float y,int dye)
            {
                var tip=Vector3.up*(.001f*y);
                for(int i=0;i<sides;i++)p.Face(tip,last[i],last[(i+1)%sides],tip,dye);
            }
            Turn(InkBlue,-18,76,89,12);
            Turn(chef?Cream:medical?0x235e65:0x775720,-16,104,117,11);
            if(chef)
            {
                // Double-turned cotton band and twelve gathered pleats.
                // Bend the valleys into the seam and fan out the folds at the top.
                const int shadow=0xbcb1a0, linen=0xd7cdc0, white=0xf6f0e1;
                Turn(shadow,-12,109,122,10);
                Turn(white,-6,110,123,10);
                Turn(linen,-3,108,121,9);
                Turn(Porcelain,31,108,121,6);
                Turn(linen,34,109,122,6);
                Turn(white,39,110,123,6);
                Turn(Cream,44,109,122,6);
                Turn(shadow,50,115,129,5,4,twist:-.33f);
                Turn(linen,68,137,147,4,9,twist:-.21f,trim:shadow);
                Turn(Porcelain,99,149,158,3,12,twist:.03f,trim:linen);
                Turn(white,130,142,151,0,10,twist:.21f,trim:Porcelain);
                Turn(white,150,111,121,0,7,twist:.27f);
                Turn(Porcelain,157,64,78,0,5,twist:.34f);
                Seal(154,white);
            }
            else if(medical)
            {
                // The elastic band crosses beneath two stitched side panels.
                Turn(0x328480,-8,109,121,11);
                Turn(0x6cbdb2,-5,110,122,10);
                Turn(0x459a92,5,110,123,9);
                Turn(0x71bcb0,8,109,122,9);
                Turn(0x2e7775,11,107,120,8);
                Turn(0x409596,27,113,127,6,3,trim:0x348782);
                Turn(0x55a6a1,54,106,121,2,3,trim:0x47928e);
                Turn(0x55a6a1,81,82,94,0,2,trim:0x47928e);
                Turn(0x68b4ac,95,43,58);
                Seal(98,0x68b4ac);
                p.Box(0,.038f,.128f,.031f,.009f,.007f,Porcelain);
                p.Box(0,.027f,.128f,.009f,.031f,.009f,Porcelain);
                // Center knot and short folded ties stay above the collar.
                p.Box(0,-.011f,-.122f,.026f,.021f,.018f,0x307c79);
                for(int side=-1;side<=1;side+=2)
                {
                    var start=new Vector3(.007f*side,0,-.127f);
                    var bend=new Vector3(.024f*side,-.023f,-.139f);
                    var end=new Vector3(.019f*side,side<0?-.057f:-.047f,-.136f);
                    p.Beam(start,bend,.014f,.006f,0x58aea3);
                    p.Beam(bend,end,.013f,.006f,0x328480);
                }
            }
            else
            {
                // Moulded ridge, rain gutter, reflective tape and two sets
                // of three dark vents on the flanks of the hard hat.
                Turn(0xbb7820,-11,121,133,10,0,34);
                Turn(0xffc443,-5,124,135,10,0,34);
                Turn(0xffd466,-2,122,134,10,0,34);
                Turn(0xf3b625,2,113,126,9);
                Turn(InkBlue,9,112,125,7);
                Turn(0xf4ae2a,19,114,127,6);
                Turn(Cream,26,114,127,6);
                Turn(0xf4ae2a,41,111,124,4,0,0,3);
                Turn(0xffc140,45,110,123,4,0,0,5,trim:0xb67523);
                Turn(0xffc140,55,106,117,3,0,0,7,trim:0x443828);
                Turn(0xffbe36,60,102,113,2,0,0,8,trim:0xffda72);
                Turn(0xffbe36,79,86,99,0,0,0,10);
                Turn(0xffbe36,97,51,62,0,0,0,11);
                Turn(0xffbe36,103,24,33,0,0,0,10);
                Seal(113,0xffbe36);
            }
        }

        // Moving details are shared by all visible lots. Each mesh is built on
        // first use and submitted through the same instancing and shadow passes.
        internal static Mesh Prop(CityInteriorPart part)
        {
            var p=new CityStreetCraft();
            void B(float x,float y,float z,float w,float h,float d,int c)=>p.Box(x,y,z,w,h,d,c);
            void Rod(float x,float y,float z,float a,float b,float c,float size,int color)=>
                p.Beam(new Vector3(x,y,z),new Vector3(a,b,c),size,size,color);
            switch(part)
            {
                case CityInteriorPart.MedicineDrawer:
                    B(0,.031f,0,.49f,.262f,.128f,Oak);
                    B(0,.094f,-.075f,.194f,.114f,.038f,Cream);
                    B(0,.04f,-.097f,.061f,.055f,.054f,Bronze);
                    B(0,.047f,.267f,.469f,.042f,.422f,Walnut);
                    for(int side=-1;side<=1;side+=2)
                        B(side*.213f,.087f,.267f,.042f,.147f,.414f,Pine);
                    for(int j=0;j<6;j++)
                    {
                        float x=(j%3-1)*.103f,z=.116f+j/3*.092f;
                        p.Drum(x,.092f,z,.066f,.106f+.029f*(j%3),.041f,(j&1)==0?0x849638:Straw,6);
                    }
                    break;
                case CityInteriorPart.DoorLeaf:
                    B(.371f,0,0,.726f,.786f,.093f,Oak);
                    B(.372f,.115f,-.049f,.568f,.556f,.023f,Pine);
                    for(int j=0;j<2;j++) B(.117f,.131f+j*.471f,-.073f,.238f,.061f,.021f,Rail);
                    B(.609f,.573f,-.069f,.071f,.079f,.084f,Bronze);break;
                case CityInteriorPart.Candle:
                    p.Drum(0,0,0,.137f,.058f,.117f,Bronze);
                    p.Drum(0,.052f,0,.049f,.208f,.047f,Canvas);
                    p.Drum(0,.243f,0,.038f,.13f,.006f,Warm,7);break;
                case CityInteriorPart.Pendant:
                    p.Drum(0,0,0,.161f,.119f,.194f,Bulb,12);
                    p.Drum(0,.116f,0,.214f,.131f,.061f,0x517078,12);
                    B(0,.23f,0,.033f,.394f,.03f,Rail);break;
                case CityInteriorPart.Amber:
                    p.Drum(0,0,0,.099f,.054f,.179f,Oak);
                    p.Drum(0,.054f,0,.158f,.243f,.169f,Warm,8);
                    p.Drum(0,.283f,0,.193f,.08f,.128f,Oak);
                    for(int i=0;i<4;i++)
                    {
                        float x=.164f*Mathf.Sin(i*Mathf.PI*.5f),z=.164f*Mathf.Cos(i*Mathf.PI*.5f);
                        B(x,.044f,z,.025f,.253f,.023f,Oak);
                    }
                    break;
                case CityInteriorPart.Flame:
                    for(int j=-2;j<=2;j++)
                    {
                        float x=j*.117f;
                        p.Drum(x,0,.024f*(j&1),.093f,.276f+.111f*(j&1),.014f,Warm,6);
                        p.Drum(x,.028f,-.063f,.071f,.187f,.003f,CityStreetCraft.LED|0xff7733,6);
                    }
                    break;
                case CityInteriorPart.Steam:
                    for(int j=0;j<6;j++)
                    {
                        float x=.071f*Mathf.Sin(j*1.091f),z=.063f*Mathf.Cos(j*1.091f);
                        float a=.071f*Mathf.Sin((j+1)*1.091f),c=.063f*Mathf.Cos((j+1)*1.091f);
                        Rod(x,j*.082f,z,a,(j+1)*.082f,c,.038f-.0045f*j,0xe4e5dd);
                    }
                    break;
                case CityInteriorPart.Sparks:
                    for(int j=0;j<13;j++)
                    {
                        float x=Mathf.Cos(j*2.39996f),z=Mathf.Sin(j*2.39996f);
                        float y=.125f+.087f*(j%5);
                        Rod(x*.267f,y,z*.267f,x*.358f,y+.081f,z*.358f,.021f,
                            CityStreetCraft.LED|((j&1)==0 ? 0xffb32e:0xffe3a3));
                    }
                    break;
                case CityInteriorPart.Drop:
                    p.Drum(0,-.084f,0,.024f,.168f,.013f,0xadd1dc,5);break;
                case CityInteriorPart.Quilt:
                    // The single, draped duvet spans both sides of the bed.
                    // The foot hangs over the mattress and the rolled edge
                    // ends below the shoulders of the unscaled Han sleepers.
                    p.Box(0,0,0,1.859f,.445f,1.583f,Teal,1.521f,1.42f);
                    B(0,.443f,-.584f,1.519f,.013f,.148f,Canvas);
                    B(0,.446f,.635f,1.535f,.024f,.136f,Porcelain);
                    for(int j=-3;j<=3;j++)B(j*.219f,.444f,0,.017f,.008f,1.037f,0x568886);
                    B(0,.059f,-.792f,1.827f,.068f,.032f,0x91b2a8);break;
                case CityInteriorPart.Screen:
                    B(0,0,0,.021f,.874f,1.534f,CityStreetCraft.LED|0x70afc3);
                    B(-.019f,.009f,0,.015f,.251f,1.535f,0x487452);
                    p.Drum(-.024f,.513f,-.324f,.123f,.168f,.112f,CityStreetCraft.LED|0xffdaa2,7);
                    break;
                case CityInteriorPart.Rug:
                    B(0,0,0,.981f,.022f,.922f,Teal);break;
                case CityInteriorPart.Crate:
                    B(0,.021f,0,.569f,.322f,.481f,Pine);
                    for(int i=-1;i<=1;i+=2)
                    {
                        B(i*.235f,.004f,0,.065f,.368f,.503f,Oak);
                        B(0,.287f,.243f*i,.597f,.061f,.027f,Oak);
                    }
                    break;
                case CityInteriorPart.Bag:
                    p.Drum(0,0,0,.197f,.298f,.233f,Canvas,8,Straw);
                    p.Drum(0,.296f,0,.233f,.117f,.072f,Canvas,8,Straw);
                    p.Drum(0,.405f,0,.084f,.052f,.06f,Oak,7);break;
                case CityInteriorPart.Packet:
                    B(0,0,0,.415f,.277f,.307f,Straw);
                    B(0,.017f,-.163f,.139f,.149f,.022f,Cream);
                    B(0,.278f,0,.078f,.013f,.309f,Cream);break;
                case CityInteriorPart.Cloth:
                    for(int j=0;j<3;j++)B(0,j*.108f,.031f*(j&1),.587f,.106f,.49f,j==0 ? Teal:j==1?Canvas:Terra);
                    break;
                case CityInteriorPart.Bread:
                    p.Box(0,0,0,.418f,.146f,.237f,0xcd893d,.361f,.203f);
                    for(int j=-1;j<=1;j++)B(j*.095f,.141f,0,.04f,.012f,.14f,Flour);break;
                case CityInteriorPart.Meal:
                    p.Drum(0,0,0,.206f,.059f,.236f,Porcelain,10);
                    p.Drum(0,.048f,0,.196f,.067f,.14f,0xdfb854);
                    for(int j=-1;j<=1;j++)p.Drum(j*.083f,.113f,.052f*(j&1),.056f,.044f,.051f,j==0?Leaf:Apple,6);
                    break;
                case CityInteriorPart.Tureen:
                    p.Drum(0,0,0,.162f,.192f,.149f,Teal);
                    p.Drum(0,.191f,0,.156f,.067f,.041f,Porcelain);
                    Rod(.083f,.061f,0,.279f,.239f,0,.062f,Teal);break;
                case CityInteriorPart.Paper:
                    B(0,0,0,.379f,.027f,.241f,Cream);
                    for(int j=-1;j<=1;j++)B(0,.028f,j*.05f,.26f,.009f,.018f,Rail);break;
                case CityInteriorPart.Metal:
                    B(0,0,0,.472f,.142f,.331f,Steel);
                    B(0,.132f,.053f,.257f,.14f,.146f,Rail);
                    for(int i=-1;i<=1;i+=2)p.Drum(i*.172f,.127f,-.079f,.047f,.053f,.047f,InkBlue,6);break;
                case CityInteriorPart.Parcel:
                    B(0,0,0,.529f,.409f,.381f,0xbc8450);
                    B(0,-.008f,0,.081f,.426f,.389f,Straw);
                    B(0,.411f,.04f,.537f,.014f,.068f,Straw);
                    B(.112f,.251f,-.202f,.192f,.091f,.022f,Cream);break;
                case CityInteriorPart.Dough:
                    p.Drum(0,0,0,.271f,.16f,.203f,Flour,10);break;
                case CityInteriorPart.Grain:case CityInteriorPart.FlourStream:
                    for(int j=0;j<11;j++)
                    {
                        float y=j*.043f;
                        B(.068f*Mathf.Sin(j*1.614f),y,.05f*Mathf.Cos(j*1.57f),.046f,.037f,.041f,
                            part==CityInteriorPart.Grain?Straw:Flour);
                    }
                    break;
                case CityInteriorPart.Chef:
                case CityInteriorPart.ScrubCap:
                case CityInteriorPart.Cap:
                    WorkHeadwear(p,part);
                    break;
                case CityInteriorPart.Pack:
                    B(.026f,.771f,-.269f,.494f,.503f,.316f,0xf4b73d);
                    B(.026f,1.239f,-.271f,.515f,.061f,.343f,InkBlue);
                    B(.029f,.927f,-.432f,.286f,.13f,.037f,Cream);break;
                case CityInteriorPart.Binocular:
                    p.Drum(0,0,0,.083f,.141f,.079f,Rail);
                    for(int side=-1;side<=1;side+=2)
                    {
                        float x=side*.078f;
                        Rod(x,.121f,-.171f,x,.149f,.233f,.121f,InkBlue);
                        Rod(x,.128f,-.113f,x,.144f,.172f,.139f,Steel);
                        B(x,.114f,.238f,.1f,.09f,.039f,Glass);
                        B(x,.092f,-.165f,.092f,.08f,.04f,Coal);
                        Rod(2*x,.056f,.022f,2*x,.153f,.027f,.038f,Bronze);
                    }
                    break;
                case CityInteriorPart.PianoKey:
                    B(0,0,0,.067f,.033f,.249f,Porcelain);break;
                case CityInteriorPart.DarkLamp:case CityInteriorPart.StageLamp:
                    B(0,-.101f,0,.231f,.202f,.294f,Coal);
                    B(0,-.057f,.149f,.159f,.132f,.032f,part==CityInteriorPart.StageLamp?Bulb:Steel);
                    for(int s=-1;s<=1;s+=2)
                        Rod(.122f*s,.037f,.137f,.175f*s,.041f,.251f,.038f,InkBlue);
                    break;
                case CityInteriorPart.FlashRed:
                case CityInteriorPart.FlashBlue:
                    B(0,0,0,.242f,.132f,.161f,CityStreetCraft.LED|(part==CityInteriorPart.FlashBlue ? 0x69c7ff:0xff3e35));
                    break;
                default: Machines(p,part);Transport(p,part);Goods(p,part);break;
            }
            return p.Finish("City / "+part);
        }

        static partial void Machines(CityStreetCraft m,CityInteriorPart part);
        static partial void Transport(CityStreetCraft m,CityInteriorPart part);
    }
}
