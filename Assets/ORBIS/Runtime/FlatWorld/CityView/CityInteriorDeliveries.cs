using System;

namespace Orbis.Flat
{
    // An observed shift is a view of the existing town stores. This describes
    // one intermediate transfer, never an additional global warehouse.
    internal readonly struct CityFlourReceipt
    {
        internal readonly int Dispatched,Received,Minutes,Metres;
        internal readonly uint Mill;
        internal int InTransit=>Dispatched-Received;
        internal CityFlourReceipt(int sent,int delivered,int minutes,int metres,uint mill)
        { Dispatched=sent;Received=delivered;Minutes=minutes;Metres=metres;Mill=mill; }
    }

    internal static class CityInteriorDeliveries
    {
        // One bakery may mill its own grain, or receive ground flour from a
        // real operating mill's shared dispatch. Adjacent outlets cannot each
        // claim the full cart. An unopened sack is not finished bread.
        internal static CityInteriorShift Bakery(int minute,uint shop,int people,int own,
            uint mill,int sourceGrain,int metres,int order,int destinations,out CityFlourReceipt receipt)
        {
            int t=(minute%1440+1440)%1440;
            var bakery=CityInteriorProgram.Describe(CityInteriorUse.Bakery);
            var source=CityInteriorProgram.Describe(CityInteriorUse.Mill);
            int delay=3+Math.Max(1,(metres+59)/60);
            int period=source.Close-source.Open;
            int batches=people>0?Math.Min(period/source.Minutes,Math.Max(0,sourceGrain)/source.Cost):0;
            int pickup=2+(int)(mill%3);
            int SentBy(int at)
            {
                int done=batches*Math.Min(period,Math.Max(0,at-source.Open))/period;
                int sent=at>=source.Close ? done:done/pickup*pickup;
                return CityInteriorProgram.Share(sent*source.Yield,order,destinations);
            }
            int sent=SentBy(t),delivered=SentBy(t-delay);
            receipt=new CityFlourReceipt(sent,delivered,delay,metres,mill);
            int incoming=(int)Math.Min(int.MaxValue,(long)Math.Max(0,own)+delivered);
            bool open=people>0 && t>=bakery.Open && t<bakery.Close;
            if(people<=0 || incoming==0)return new CityInteriorShift(incoming,0,0,0,open,false,0);
            // Reconstruct only the observed day. At most 29 oven loads. A
            // late cart cannot retrospectively create a morning batch.
            int at=bakery.Open,done=0;
            float progress=0;
            bool working=false;
            for(;at<=t && at+bakery.Minutes<=bakery.Close;at+=bakery.Minutes)
            {
                if(done>=(long)own+SentBy(at-delay))continue;
                if(at+bakery.Minutes>t)
                {
                    progress=(t-at)/(float)bakery.Minutes;
                    working=true;
                    break;
                }
                done++;
            }
            int packing=2+(int)(shop%3);
            int carried=t>=bakery.Close ? done:done/packing*packing;
            return new CityInteriorShift(incoming,done+(working && progress>=.16f?1:0),
                done*bakery.Yield,carried*bakery.Yield,open,working,progress);
        }
    }
}
