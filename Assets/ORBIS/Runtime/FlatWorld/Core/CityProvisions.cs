using System;
using System.IO;

namespace Orbis.Flat
{
    // A municipal bread and soup order. Raw goods leave the warehouse once,
    // at opening time. Intermediate goods stay in the order until a household
    // takes a meal. Neither the camera nor a room visit can change the ledger.
    public sealed class CityProvisions
    {
        public const int Magic=0x314e544b; // KTN1, optional entry of a town work record
        public const int Opening=330, ShiftMinutes=780, TransitMinutes=18;
        public const int GrainReserve=24, FreshReserve=6, MaxGrain=8, MaxFresh=16;
        const int Day=1440;
        public readonly int Grain,Fruit,Meat,Fish;
        public readonly int IssueDay;
        public int Produce=>Fruit+Meat+Fish;
        public int Worked {get;private set;}
        public long Through {get;private set;}
        public bool Complete=>Worked==ShiftMinutes;
        int previousServings;
        public int ServiceDay=>(int)Math.Floor(Through/(double)Day);
        public int ServedToday=>Served-previousServings;

        CityProvisions(int date,int grain,int fruit,int meat,int fish)
        {
            IssueDay=date; Grain=grain; Fruit=fruit; Meat=meat; Fish=fish;
            Through=(long)date*Day+Opening;
        }

        public enum Station : byte { Mill, Oven, Kitchen }
        public readonly struct Batch
        {
            public readonly int Input,Used,Made,Sent;
            public readonly float Phase;
            public readonly bool Working;
            internal Batch(int input,int used,int made,int sent,int progress,int duration)
            {
                Input=input; Used=used; Made=made; Sent=sent;
                Working=progress>=0 && progress<duration;
                Phase=Working?progress/(float)duration:0;
            }
        }

        // Each milling yields two flour sacks. The carter has eighteen
        // minutes between the mill and the oven. No oven can use a sack
        // still in transit. Fresh food takes the second, independent line.
        public Batch At(Station station)=>Sample(station,Worked);
        Batch Sample(Station station,int elapsed)
        {
            bool mill=station==Station.Mill;
            bool oven=station==Station.Oven;
            int start=mill?0:oven?28+TransitMinutes:45;
            int cycle=mill?90:45;
            int duration=mill?28:oven?30:20;
            int yield=mill?2:oven?4:3;
            int inputs=mill?Grain:oven?2*Math.Min(Grain,Finished(elapsed,28+TransitMinutes,90)):Produce;
            int made=Math.Min(inputs,Finished(elapsed,start+duration,cycle));
            int phase=made<inputs?elapsed-start-made*cycle:-1;
            int used=made+(phase>=duration*.16f?1:0);
            // The counters serve breakfast, lunch and supper. Flour leaves
            // the mill immediately, prepared meals stay on trays until service.
            int bell=elapsed>=780?780:elapsed>=390?390:elapsed>=120?120:0;
            int sent=mill?made:Math.Min(made,Finished(bell,start+duration,cycle));
            return new Batch(inputs,used,made*yield,sent*yield,phase,duration);
        }
        static int Finished(int elapsed,int first,int interval)=>elapsed<first?0:1+(elapsed-first)/interval;
        public int Served=>At(Station.Oven).Sent+At(Station.Kitchen).Sent;
        public int InTransit=>At(Station.Mill).Sent-At(Station.Oven).Input;

        // An interrupted order carries forward into the next working morning.
        // Store an absolute watermark so loading or stepping backwards cannot
        // withdraw the same ingredients or feed a household twice.
        static long WorkClock(long minute)
        {
            long date=(long)Math.Floor((minute-Opening)/(double)Day);
            return date*ShiftMinutes+Math.Min(ShiftMinutes,minute-Opening-date*Day);
        }
        void Advance(long now,bool staffed)
        {
            if(now<=Through)return;
            long midnight=(long)Math.Floor(now/(double)Day)*Day;
            if(midnight>Through)
            {
                int prior=Worked;
                if(staffed)prior+=(int)Math.Min(ShiftMinutes-prior,WorkClock(midnight)-WorkClock(Through));
                previousServings=Sample(Station.Oven,prior).Sent+Sample(Station.Kitchen,prior).Sent;
            }
            if(staffed)Worked+=(int)Math.Min(ShiftMinutes-Worked,WorkClock(now)-WorkClock(Through));
            Through=now;
        }

        static CityProvisions Issue(FlatHarvestState stores,int city,int realm,int date,int hands)
        {
            if(stores==null || !stores.Cities.TryGetValue(city,out var s))return null;
            int grain=Math.Min(Math.Max(0,s.Grain-GrainReserve),Math.Min(MaxGrain,hands*2));
            int fresh=Math.Min(MaxFresh,hands*4);
            int fish=Math.Min(fresh,Math.Max(0,s.Fish-FreshReserve));
            int meat=Math.Min(fresh-fish,Math.Max(0,s.Meat-FreshReserve));
            int fruit=Math.Min(fresh-fish-meat,Math.Max(0,s.Fruit-FreshReserve));
            if(grain+fish+meat+fruit==0)return null;
            void Take(HarvestStockpile bin)
            {
                bin.Grain=Math.Max(0,bin.Grain-grain);
                bin.Fish=Math.Max(0,bin.Fish-fish);
                bin.Meat=Math.Max(0,bin.Meat-meat);
                bin.Fruit=Math.Max(0,bin.Fruit-fruit);
            }
            Take(s);
            // Older and transferred stores may not have a matching realm total.
            if(stores.Realms.TryGetValue(realm,out var shared))Take(shared);
            Take(stores.Camp);
            return new CityProvisions(date,grain,fruit,meat,fish);
        }

        public static CityProvisions Settle(CityProvisions order,FlatHarvestState stores,int city,int realm,
            long from,long until,int hands)
        {
            if(order!=null)from=Math.Max(from,order.Through);
            if(from>=until)return order;
            if(hands<=0)
            {
                order?.Advance(until,false);
                return order;
            }
            // Step openings only, including after accelerating several days.
            // No stock means no subsequent issue until another delivery.
            long start=(long)Math.Floor((from-Opening)/(double)Day)+1;
            long end=(long)Math.Floor((until-Opening)/(double)Day);
            for(long d=start;d<=end;d++)
            {
                order?.Advance(d*Day+Opening,true);
                if(order!=null && !order.Complete)continue;
                var next=Issue(stores,city,realm,(int)d,Math.Min(4,hands));
                if(next==null)break;
                order=next;
            }
            order?.Advance(until,true);
            return order;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Magic);w.Write(IssueDay);w.Write(Through);w.Write((ushort)Worked);
            w.Write((byte)Grain);w.Write((byte)Fruit);w.Write((byte)Meat);w.Write((byte)Fish);
            w.Write((byte)previousServings);
        }
        public static CityProvisions Read(BinaryReader r)
        {
            if(r.ReadInt32()!=Magic)throw new InvalidDataException("Expected a provision order");
            int day=r.ReadInt32(); long through=r.ReadInt64(); int work=r.ReadUInt16();
            int grain=r.ReadByte(),fruit=r.ReadByte(),meat=r.ReadByte(),fish=r.ReadByte();
            int previous=r.ReadByte();
            if(day< -1 || through<(long)day*Day+Opening || through>(long)int.MaxValue*Day ||
                work>ShiftMinutes || work>WorkClock(through)-(long)day*ShiftMinutes ||
                grain>MaxGrain || fruit+meat+fish>MaxFresh || grain+fruit+meat+fish==0)
                throw new InvalidDataException("Invalid provision order");
            var value=new CityProvisions(day,grain,fruit,meat,fish){Through=through,Worked=work,previousServings=previous};
            if(previous>value.Served || day==value.ServiceDay && previous>0)
                throw new InvalidDataException("Invalid meal receipts");
            return value;
        }
    }
}
