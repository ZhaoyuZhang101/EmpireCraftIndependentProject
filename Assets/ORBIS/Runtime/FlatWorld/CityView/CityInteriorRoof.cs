using UnityEngine;
using Region=Orbis.Flat.CityStreetHouses.Region;

namespace Orbis.Flat
{
    internal sealed partial class CityInteriorArt
    {
        // Neighbours occluding a selected room or wagon retain a low relief
        // of their roof plan. All detail stays inside its .34 m picking box.
        internal static Mesh FoldedRoof(Region region,int era,int variant)
        {
            var p=new CityStreetCraft();
            bool terrace=region is Region.Earth or Region.Terrace;
            bool tile=region is Region.East or Region.Japan;
            bool city=era>=4;
            bool modern=era>=5;
            bool workshop=variant==3;
            int wall=city?0xb2a999:terrace?0xc4a276:0xb79a79;
            int trim=city?0xc9c2ae:0xc4a576;
            int roof=region switch
            {
                Region.Mediterranean=>0xa85b41,Region.East=>0x526568,
                Region.Japan=>0x455762,Region.North=>0x6e5d54,Region.Steppe=>0x987451,
                _=>0x8d6851
            };
            p.Box(0,0,0,9.94f,.114f,7.94f,wall);
            if(variant==5)
            {
                // An open yard remains a yard. Keep the paths, planting strip
                // and fence posts instead of putting a flat roof over a pen.
                p.Box(0,.112f,0,9.81f,.026f,7.84f,0x998155);
                for(int i=-2;i<=2;i++)p.Box(i*1.734f,.136f,.681f,1.501f,.018f,5.261f,(i&1)==0?0x736941:0x757945);
                for(int i=-1;i<=1;i+=2)
                {
                    p.Box(i*4.843f,.132f,0,.126f,.153f,7.8f,Pine);
                    p.Box(0,.132f,i*3.836f,9.552f,.153f,.121f,Oak);
                    for(int j=-3;j<=3;j++)p.Box(j*1.524f,.131f,i*3.836f,.183f,.192f,.182f,Oak);
                }
                return p.Finish("庭院 · 低剖面");
            }
            if(!city && !terrace || !modern && !workshop && variant==1)
            {
                // Tile courses step up to the hip ridge. Country roofs have
                // broad gables. The two endcaps stay within the original lot.
                float cut=tile?4.9f:2.724f;
                for(int i=0;i<8;i++)
                {
                    float q=i*.125f;
                    float w=9.927f-q*cut,d=7.924f-q*7.677f;
                    int tone=roof+(i%2==0?0x050504:0);
                    p.Box(0,.115f+i*.021f,0,w,.024f,d,tone,w-cut*.125f,d-7.677f*.125f);
                }
                p.Box(0,.284f,0,9.93f-cut,.052f,.269f,tile?0x657679:0xa67d59);
                for(int end=-1;end<=1;end+=2)
                {
                    p.Box(0,.115f,3.913f*end,9.948f,.029f,.124f,Walnut);
                    for(int face=-1;face<=1;face+=2)
                        p.Beam(new Vector3(4.907f*end,.136f,3.887f*face),
                            new Vector3((4.929f-.5f*cut)*end,.291f,.134f*face),.061f,.092f,tile?0x67757a:0x79594b);
                }
                return p.Finish("坡顶 · 低剖面");
            }
            int deck=city?(workshop?0x777c7c:0x959184):0xb19670;
            p.Box(0,.11f,0,9.916f,.041f,7.931f,deck);
            for(int n=-2;n<=2;n++)
            {
                p.Box(n*1.856f,.151f,0,.032f,.006f,7.781f,city?0x747472:0x95764f);
                p.Box(0,.151f,n*1.524f,9.773f,.006f,.032f,city?0x747472:0x95764f);
            }
            for(int s=-1;s<=1;s+=2)
            {
                p.Box(s*4.834f,.146f,0,.263f,.117f,7.931f,trim);
                p.Box(0,.146f,s*3.845f,9.444f,.117f,.234f,trim);
            }
            float side=(variant&1)==0?-1:1;
            p.Box(3.289f*side,.156f,2.221f,2.049f,.116f,2.087f,wall);
            p.Box(3.289f*side,.268f,2.221f,2.138f,.038f,2.156f,trim);
            p.Box(3.289f*side,.304f,2.221f,1.246f,.017f,.907f,deck);
            if(city && workshop)
            {
                for(int i=-1;i<=1;i++)for(int j=0;j<3;j++)
                {
                    float x=-3.528f+j*1.577f,z=i*1.762f;
                    p.Box(x,.154f,z,1.43f,.104f,1.132f,InkBlue);
                    p.Box(x,.254f,z,1.29f,.051f,1.004f,0x80999c);
                    p.Box(x,.301f,z,.053f,.031f,1.001f,Steel);
                }
            }
            else if(city)
            {
                float x=-2.763f*side;
                p.Box(x,.155f,1.871f,3.169f,.09f,1.693f,Rail);
                for(int j=-1;j<=1;j++)
                {
                    p.Drum(x+.963f*j,.246f,1.87f,.431f,.037f,.431f,Steel,10);
                    p.Drum(x+.963f*j,.281f,1.87f,.339f,.032f,.331f,InkBlue,10);
                }
                for(int row=0;row<2;row++)
                {
                    float z=-2.631f+row*1.367f;
                    if(variant==2 || !modern)
                    {
                        p.Box(1.181f*side,.164f,z,4.851f,.052f,.881f,trim);
                        p.Box(1.181f*side,.215f,z,4.588f,.094f,.749f,variant==2?0x6e875b:0x789094);
                    }
                    else for(int col=-2;col<=2;col++)
                    {
                        p.Box(col*1.571f,.159f,z,1.536f,.063f,1.247f,Steel);
                        p.Box(col*1.571f,.219f,z,1.467f,.047f,1.186f,0x415a68);
                        p.Box(col*1.571f,.265f,z,.032f,.012f,1.164f,0x87959a);
                    }
                }
            }
            else
            {
                for(int j=0;j<3;j++)
                {
                    float x=(2.197f+.688f*j)*-side;
                    p.Drum(x,.158f,2.451f,.319f,.109f,.283f,Terra,9);
                    p.Drum(x,.264f,2.451f,.281f,.042f,.196f,Oak,9);
                }
                p.Box(-.712f*side,.163f,-1.436f,4.623f,.016f,2.554f,0x8c4d3c);
                p.Box(-.712f*side,.179f,-1.436f,4.332f,.009f,2.289f,0xc4905a);
                for(int n=-2;n<=2;n++)p.Box(-.712f*side+n*.712f,.187f,-1.436f,.193f,.009f,2.202f,0x855043);
            }
            return p.Finish("退台 · 低剖面");
        }
    }
}
