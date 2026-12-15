using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // Contents occupy the same sockets as the permanently visible empty
        // containers. One small instanced mesh per variety, never per unit.
        static void Goods(CityStreetCraft p,Piece part)
        {
            switch(part)
            {
                case Piece.Greens:case Piece.Apples:case Piece.Lemons:
                    int skin=part==Piece.Greens?Leaf:part==Piece.Apples?Apple:0xf3b534;
                    int light=part==Piece.Greens?0x93b357:part==Piece.Apples?0xdb6044:0xffda62;
                    for(int i=-1;i<=1;i++)
                    for(int j=-1;j<=1;j++)
                    {
                        float x=i*.251f+j*.018f,z=j*.183f+.016f*i;
                        float y=.153f+.032f*(1-i*i);
                        p.Drum(x,y,z,.081f,.087f,.112f,skin,7);
                        p.Drum(x,y+.086f,z,.112f,.072f,.054f,(i+j)%2==0?skin:light,7);
                        p.Box(x+.016f,y+.148f,z,.073f,.027f,.031f,part==Piece.Greens?light:Leaf);
                    }
                    break;
                case Piece.CartonBlue:case Piece.CartonGreen:case Piece.CartonRed:
                    int printed=part==Piece.CartonBlue?0x447899:part==Piece.CartonGreen?0x52835f:Terra;
                    p.Box(0,0,0,.187f,.268f,.201f,printed);
                    p.Box(0,.269f,0,.187f,.073f,.201f,Cream,.182f,.038f);
                    p.Box(0,.127f,-.1f,.159f,.071f,.018f,Cream);
                    p.Box(0,.084f,-.1f,.113f,.019f,.018f,Cream);break;
                case Piece.GrainSieve:
                    for(int s=-1;s<=1;s+=2)
                    {
                        p.Box(s*.474f,0,0,.057f,.172f,.686f,Walnut);
                        p.Box(0,0,s*.317f,.911f,.172f,.052f,Oak);
                        p.Box(s*.257f,.112f,-.392f,.063f,.053f,.152f,Pine);
                    }
                    for(int j=0;j<13;j++)p.Box(-.404f+j*.067f,.013f,0,.038f,.027f,.592f,Bronze);
                    for(int j=0;j<8;j++)p.Box(0,.042f,-.257f+j*.074f,.894f,.018f,.041f,Pine);
                    break;
                case Piece.SiftedGrain:
                    p.Box(0,0,0,.862f,.057f,.531f,Straw,.711f,.431f);
                    for(int j=0;j<17;j++)
                        p.Box(Mathf.Cos(j*2.39f)*.318f,.056f,Mathf.Sin(j*1.821f)*.2f,.055f,
                            .022f+.009f*(j%3),.037f,j%3==0?Flour:0xd39b49);
                    break;
                case Piece.QuarryBlock:
                    // A wedge from the seam. Both faces still have a marked
                    // margin to be removed before the block can be stacked.
                    p.Box(-.019f,0,0,.568f,.159f,.427f,0x7f766a,.607f,.462f);
                    p.Box(-.019f,.158f,0,.607f,.088f,.462f,0x968b7b,.51f,.381f);
                    p.Box(.236f,.027f,.015f,.107f,.124f,.266f,0x8f826f,.083f,.203f);
                    p.Box(-.056f,.245f,-.112f,.407f,.007f,.013f,Cream);
                    p.Box(-.211f,.245f,-.018f,.013f,.007f,.334f,Cream);
                    break;
                case Piece.Ashlar:
                    p.Box(0,0,0,.559f,.186f,.387f,0xb2aa97);
                    p.Box(0,.185f,0,.556f,.022f,.384f,0xc0b9a8,.524f,.352f);
                    for(int j=0;j<6;j++)
                        p.Box(-.166f+.067f*j,.053f,-.195f,.012f,.087f,.008f,0x958e81);
                    break;
                case Piece.StoneChip:
                    p.Box(0,0,0,.064f,.035f,.057f,0xb0a493,.021f,.026f);break;
                case Piece.Timber:
                    p.Box(0,0,0,.232f,2.262f,.121f,Oak);
                    p.Box(-.066f,.175f,-.065f,.021f,1.531f,.009f,Walnut);
                    p.Box(.061f,.761f,-.065f,.023f,1.363f,.009f,Pine);
                    p.Box(0,2.262f,0,.231f,.009f,.12f,Straw);break;
                case Piece.Panel:
                    p.Box(0,0,0,2.748f,.094f,.695f,0xc88f56);
                    for(int j=-1;j<=1;j++)
                    {
                        p.Box(j*.271f,.094f,j*.207f,1.832f,.004f,.021f,0x9f683e);
                        p.Box(j*.148f,.094f,j*.207f+.038f,1.261f,.004f,.013f,0xe0ad71);
                    }
                    break;
                case Piece.WoodCurl:
                    for(int j=0;j<7;j++)
                    {
                        float a=j*.84f,b=(j+1)*.84f;
                        p.Beam(new Vector3(Mathf.Cos(a),Mathf.Sin(a),j*.075f),
                            new Vector3(Mathf.Cos(b),Mathf.Sin(b),(j+1)*.075f),
                            .179f,.792f,0xf0c376);
                    }
                    break;
                case Piece.CarvedDoor:
                    p.Box(0,0,0,1.606f,.076f,.679f,Walnut);
                    for(int s=-1;s<=1;s+=2)
                    {
                        p.Box(s*.751f,.076f,0,.102f,.031f,.673f,Oak);
                        p.Box(0,.076f,s*.283f,1.5f,.031f,.102f,Oak);
                        p.Box(s*.349f,.076f,0,.608f,.04f,.367f,Pine,.594f,.355f);
                    }
                    p.Drum(-.621f,.103f,.178f,.048f,.032f,.048f,Bronze);
                    break;
                case Piece.Ingot:
                    p.Box(0,0,0,1.418f,.139f,.421f,Rail,1.363f,.382f);
                    p.Box(-.091f,.137f,0,.961f,.01f,.229f,Steel);break;
                case Piece.Spindle:
                    p.Drum(0,.012f,0,.158f,.036f,.156f,Walnut,10);
                    p.Drum(0,.046f,0,.128f,.421f,.137f,Teal,10);
                    for(int j=0;j<3;j++)p.Drum(0,.157f+j*.055f,0,.141f,.021f,.141f,Canvas,10);
                    p.Drum(0,.465f,0,.163f,.028f,.16f,Pine,10);
                    p.Drum(0,.493f,0,.045f,.081f,.045f,Oak,8);break;
                case Piece.Roll:
                    p.Drum(0,0,0,.143f,.101f,.123f,0xda9750);
                    p.Drum(0,.094f,0,.096f,.025f,.071f,Cream);
                    p.Drum(0,.119f,0,.038f,.048f,.024f,Apple);break;
                case Piece.FlourSack:case Piece.CoffeeBag:
                    int material=part==Piece.FlourSack?Flour:0x995831;
                    p.Box(0,0,0,.316f,.291f,.314f,material,.365f,.339f);
                    p.Box(0,.291f,0,.365f,.123f,.339f,material,.277f,.094f);
                    p.Box(0,.398f,0,.311f,.038f,.068f,Oak);
                    p.Box(0,.107f,-.167f,.227f,.097f,.021f,part==Piece.FlourSack?Teal:Straw);
                    p.Box(0,.129f,-.183f,.124f,.044f,.014f,material);
                    break;
                case Piece.Booster:
                    p.Box(0,0,0,.431f,.35f,.413f,Oak);
                    p.Box(0,.346f,0,.436f,.105f,.421f,Teal);
                    break;
                case Piece.Chalk:p.Box(0,0,0,1,1,1,Porcelain);break;
                case Piece.Ink:p.Box(0,0,0,1,1,1,InkBlue);break;
                case Piece.ScreenRow:p.Box(0,0,0,1,1,1,CityStreetCraft.LED|0x95ead0);break;
                case Piece.Hawser:p.Box(0,0,0,.027f,1,.027f,Walnut);break;
                case Piece.FishBasket:case Piece.MeatBasket:case Piece.ProduceBasket:
                    p.Box(0,0,0,.531f,.143f,.427f,Oak,.597f,.471f);
                    for(int s=-1;s<=1;s+=2)
                    {
                        p.Box(s*.285f,.134f,0,.042f,.082f,.492f,Pine);
                        p.Box(0,.134f,s*.227f,.548f,.079f,.035f,Pine);
                    }
                    if(part==Piece.ProduceBasket)
                    {
                        for(int j=-1;j<=1;j++)
                        for(int k=-1;k<=1;k++)
                        {
                            float x=j*.159f+.012f*k,z=k*.119f;
                            p.Drum(x,.139f,z,.058f,.058f,.078f,j==0?Leaf:k==0?Apple:0xd89336,7);
                            p.Box(x+.011f,.195f,z,.064f,.012f,.026f,0x94a850);
                        }
                        break;
                    }
                    if(part==Piece.MeatBasket)
                    {
                        // Tied cuts on a cloth liner.
                        p.Box(0,.142f,0,.511f,.014f,.406f,Cream);
                        for(int j=-1;j<=1;j++)
                        {
                            float x=j*.159f;
                            p.Box(x,.155f,0,.137f,.039f,.323f,0xaf5848,.103f,.275f);
                            p.Box(x,.194f,.047f,.104f,.008f,.063f,0xe4bb87);
                            p.Box(x,.199f,-.061f,.105f,.006f,.021f,Canvas);
                        }
                        break;
                    }
                    for(int j=-1;j<=1;j++)
                    {
                        float z=j*.125f;
                        int tone=j==0?0x78a5a9:0x917f7e;
                        p.Box(0,.141f,z,.316f,.083f,.117f,tone,.184f,.082f);
                        p.Box(.176f,.152f,z,.083f,.057f,.09f,0xb5c8c4,.064f,.052f);
                        p.Box(-.161f,.151f,z,.085f,.064f,.045f,0xb9c3bc);
                        p.Box(-.216f,.163f,z,.039f,.067f,.114f,0x78919c);
                        p.Box(.157f,.208f,z,.027f,.016f,.019f,Coal);
                    }
                    break;
                case Piece.Takeaway:
                    p.Drum(0,0,0,.068f,.207f,.089f,Porcelain,9);
                    p.Drum(0,.059f,0,.079f,.087f,.089f,Teal,9);
                    p.Drum(0,.205f,0,.096f,.051f,.083f,Walnut,9);
                    p.Box(0,.252f,-.054f,.046f,.009f,.027f,Coal);
                    break;
            }
        }
    }
}
