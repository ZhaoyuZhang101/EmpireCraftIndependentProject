using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Count rendered receiving cases and outbound trays separately. No
        // output on display before the first batch, or after dispatch.
        void Inbound(Piece item,float x,float y,float z,float size=1)
        {
            if(InteriorInputPacks>=interiorShift.Left)return;
            Put(item,x,y,z,size);
            InteriorInputPacks++;
        }

        void Outbound(Piece item,float x,float y,float z,float size=1)
        {
            if(InteriorFinishedPacks>=interiorShift.Awaiting)return;
            Put(item,x,y,z,size);
            InteriorFinishedPacks++;
        }

        static Piece Produce(int i)=>i==0?Piece.Greens:i==1?Piece.Apples:Piece.Lemons;

        void ShopShelves()
        {
            switch(interiorUse)
            {
                case CityInteriorUse.Bakery:
                    int flour=Mathf.Max(0,InteriorFlour.Received-interiorShift.Used);
                    for(int i=0;i<4;i++)
                        Inbound(i<flour?Piece.FlourSack:Piece.Bag,-4.431f+.398f*(i%2),.165f+i/2*.553f,1.034f,.86f);
                    for(int i=0;i<12;i++)
                        Outbound(i/4==1?Piece.Roll:Piece.Bread,2.434f+(i%4)*.49f,.165f+i/4*.553f,2.774f);
                    break;
                case CityInteriorUse.Coffee:
                    for(int i=0;i<8;i++)
                        Inbound(Piece.CoffeeBag,1.48f+(i%4)*.408f,.165f+i/4*.553f,3.062f,.866f);
                    for(int i=0;i<6;i++)Outbound(Piece.Takeaway,-2.339f+i*.341f,.937f,.776f);
                    break;
                case CityInteriorUse.Restaurant:
                    Inbound(Piece.Greens,1.398f,.925f,3.139f);
                    for(int i=0;i<5;i++)Outbound(Piece.Meal,-2.315f+i*.53f,.938f,.749f,.979f);
                    break;
                case CityInteriorUse.Bazaar:
                    for(int i=0;i<3;i++)
                    {
                        Inbound(Produce(i),-2.132f+1.01f*i,.943f,.758f);
                        Inbound(Produce(2-i),-3.916f,.014f,-1.955f+i*1.122f);
                    }
                    for(int i=0;i<2;i++)Outbound(Piece.Crate,-3.294f+.637f*i,.164f,2.917f);
                    break;
                case CityInteriorUse.Supermarket:
                    for(int i=0;i<3;i++)Inbound(Produce(i),-3.634f,.014f,-2.242f+i*1.241f);
                    for(int i=0;i<30 && InteriorInputPacks<interiorShift.Left;i++)
                    {
                        float x=-3.98f+1.72f*(i%2)+((i/2)%5-2)*.249f;
                        Inbound((Piece)((int)Piece.CartonBlue+(i/5)%3),x,.165f+.553f*(i/10),2.863f);
                    }
                    break;
            }
        }
    }
}
