using UnityEngine;
using Piece=Orbis.Flat.CityInteriorPart;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        int CounterSlot=>interiorUse switch
        {
            CityInteriorUse.Supermarket=>3,
            CityInteriorUse.Bakery or CityInteriorUse.Coffee or CityInteriorUse.Restaurant or CityInteriorUse.Bazaar=>2,
            _=>-1
        };

        int CourierSlot=>interiorUse==CityInteriorUse.Parcel?1:
            plan.Era>=5 && interiorUse is CityInteriorUse.Restaurant or CityInteriorUse.Bakery or CityInteriorUse.Coffee?4:-1;

        bool Staffed(int index)=>index>=0 && index<staffCount && !commuters;
        CityInteriorMotion.Collection Reservations=>new(interiorShift.Awaiting,Staffed(CourierSlot),Staffed(CounterSlot),
            Staffed(1) && interiorUse is CityInteriorUse.Bakery or CityInteriorUse.Coffee or CityInteriorUse.Restaurant);

        internal int OrdersInHand
        {
            get
            {
                int moved=0;
                if(interiorUse is CityInteriorUse.Granary or CityInteriorUse.Depot && interiorShift.Awaiting>0 &&
                    OnTask(2,LabourCycle.Push))moved++;
                if(Staffed(CourierSlot) && OnTask(CourierSlot,LabourCycle.Carry))moved++;
                if(Staffed(CounterSlot) && OnTask(CounterSlot,LabourCycle.Carry))moved++;
                if(interiorUse is CityInteriorUse.Bakery or CityInteriorUse.Coffee or CityInteriorUse.Restaurant &&
                    OnTask(1,LabourCycle.Serve))moved++;
                return moved;
            }
        }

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
            if(InteriorFinishedPacks+OrdersInHand>=interiorShift.Awaiting)return;
            Put(item,x,y,z,size);
            InteriorFinishedPacks++;
        }

        static Piece Produce(int i)=>i==0?Piece.Greens:i==1?Piece.Apples:Piece.Lemons;

        internal (int fish,int meat,int produce) FreshBaskets {get;private set;}
        void StockKitchen(CityProvisions bill)
        {
            // Keep the same withdrawal order as the warehouse. The most
            // perishable fish go first. A paid basket never reappears as
            // generic supplies in the crate on the restaurant counter.
            int fish=0,meat=0,produce=0;
            for(int i=0;i<interiorShift.Left;i++)
            {
                int index=interiorShift.Used+i;
                Piece load;
                if(index<bill.Fish){load=Piece.FishBasket;fish++;}
                else if(index<bill.Fish+bill.Meat){load=Piece.MeatBasket;meat++;}
                else {load=Piece.ProduceBasket;produce++;}
                // Permanent floor sockets, two baskets per stack. Unpack
                // from the top. Taking fish never moves an untouched crate.
                int socket=index/2;
                bool upper=(index&1)==0 && index+1<interiorShift.Inbound;
                Inbound(load,-4.41f+socket%2*.655f,upper?.235f:.019f,.047f+socket/2*.514f);
            }
            FreshBaskets=(fish,meat,produce);
            for(int i=0;i<6;i++)Outbound(Piece.Meal,-2.552f+i*.493f,.938f,.749f,.976f);
        }

        void ShopShelves()
        {
            FreshBaskets=default;
            if(ServingOrder && interiorUse is CityInteriorUse.TeaHouse or CityInteriorUse.Restaurant &&
                Town?.DailyProvisions is CityProvisions bill)
            {
                StockKitchen(bill);
                return;
            }
            switch(interiorUse)
            {
                case CityInteriorUse.Bakery:
                    // Older, locally held grain is opened before fresh mill flour.
                    int flour=Mathf.Min(InteriorFlour.Received,interiorShift.Left);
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
