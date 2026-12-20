using System;
using System.IO;

namespace Orbis.Flat
{
    // One municipal plot for each of the five facilities in CityFacility.Place.
    // Town contracts, military slots, district plans and vessels have their own
    // owners. They cannot accidentally open a second invoice here.
    public sealed class CityFacilityWorks
    {
        public const int Magic=0x31574643; // CFW1, optional TownWork record
        const int Count=5, SurveyBit=1<<Count;
        const CityBuildingKind First=CityBuildingKind.Academy;
        public static bool Manages(CityBuildingKind kind)=>(uint)(kind-First)<Count;

        public struct Order
        {
            public CityBuildingKind Kind { get; internal set; }
            public long Identity { get; internal set; }
            public int Built { get; internal set; }
            public int Wanted { get; internal set; }
            public int Paid { get; internal set; }
            public double Work { get; internal set; }
            public bool Pending=>Wanted>Built;
            public int Tier=>Pending ? Built+1 : Built;
            // Deliveries cover foundations, framing and fitting out.
            public int DaysPerDelivery=>Kind==First ? 4+Tier*2 : Kind==CityBuildingKind.FishingDock ? 3 : 4;
            public float Progress=>Pending ? (float)(Work/(3*DaysPerDelivery)) : 1;
            public bool Funded=>Pending && Work<Paid*DaysPerDelivery;
            public long Job=>!Pending ? 0 : unchecked(Identity*6364136223846793005L+
                ((long)Kind*4+Tier)*1442695040888963407L)|1L;
            // The fleet already paid the entire quay invoice in AdvancePort.
            public bool Prepaid=>Kind==CityBuildingKind.FishingDock;
            public int Phase=>Paid>0 ? Paid : Pending && Prepaid ? 1 : 0;
            public int VisibleTier=>Phase>0 ? Tier : Built;
            internal int Wood=>Kind==First ? (Paid==1 ? Tier+2 : 1) : Paid==1 ? 2 : 1;
            // Quarries must be able to open before there is a local stone supply.
            internal int Stone=>Paid!=0 || Kind==CityBuildingKind.Quarry ? 0 : Kind==First ? Tier : 1;
        }

        Order[] plots;
        int pending;
        public bool Pending=>pending!=0;
        public int Revision { get; private set; }
        // An opening city's first economic survey may arrive after its first
        // picture or even its first save. Only that first survey is inherited.
        public bool InheritMinerals { get; private set; }
        public CityFacilityWorks(bool inheritMinerals=false) { InheritMinerals=inheritMinerals; }
        public void FinishSurvey() => InheritMinerals=false;

        public bool TryGet(CityBuildingKind kind,out Order order)
        {
            order=plots!=null && Manages(kind)?plots[kind-First]:default;
            return order.Wanted>0;
        }

        // A higher school level queues another storey after the current bill,
        // without tearing down a paid shell. A new deposit cannot inherit the
        // scaffolding, labour or lumber of a different location.
        public void Request(CityBuildingKind kind,long identity,int tier=1,bool inherited=false)
        {
            if(!Manages(kind) || tier<0 || tier>(kind==First?3:1))
                throw new ArgumentOutOfRangeException(nameof(kind));
            if(plots==null && tier==0)return;
            plots??=new Order[Count];
            int index=kind-First;
            ref var order=ref plots[index];
            if(tier==0)
            {
                if(order.Wanted==0)return;
                order=default;
            }
            else if(order.Wanted==0 || order.Identity!=identity)
                order=new Order{Kind=kind,Identity=identity,Built=inherited?tier:0,Wanted=tier};
            else if(tier>order.Wanted)order.Wanted=tier;
            else return;
            if(order.Pending)pending|=1<<index;
            else pending&=~(1<<index);
            Revision++;
        }

        // Only one crew draws on this budget. Preserve a funded shift when
        // a new site opens. If the next delivery is short, a prepaid dock or
        // affordable quarry can still be worked rather than idling the town.
        public double Advance(double workerDays,Func<int,int,bool> supply)
        {
            if(!Pending || !(workerDays>0) || double.IsInfinity(workerDays))return 0;
            int blocked=0;
            double used=0;
            while(workerDays>1e-12 && (pending&~blocked)!=0)
            {
                int index=-1;
                for(int i=0;i<Count;i++)
                {
                    if(((pending&~blocked)&(1<<i))==0)continue;
                    if(plots[i].Funded){index=i;break;}
                    if(index<0 || plots[i].Prepaid)index=i;
                }
                ref var order=ref plots[index];
                if(!order.Funded)
                {
                    if(!order.Prepaid && (supply==null || !supply(order.Wood,order.Stone)))
                    { blocked|=1<<index;continue; }
                    order.Paid++;
                    Revision++;
                }
                double boundary=order.Paid*order.DaysPerDelivery;
                double spent=Math.Min(workerDays,boundary-order.Work);
                order.Work+=spent;workerDays-=spent;used+=spent;
                if(order.Work+1e-10<boundary)break;
                order.Work=boundary;
                if(order.Paid!=3)continue;
                order.Built++;
                order.Paid=0;order.Work=0;
                if(!order.Pending)pending&=~(1<<index);
                Revision++;
            }
            return used;
        }

        public void Write(BinaryWriter writer)
        {
            writer.Write(Magic);
            int mask=InheritMinerals?SurveyBit:0;
            if(plots!=null)
                for(int i=0;i<Count;i++)if(plots[i].Wanted>0)mask|=1<<i;
            writer.Write((byte)mask);
            for(int i=0;i<Count;i++)
            {
                if((mask&(1<<i))==0)continue;
                var order=plots[i];
                writer.Write(order.Identity);
                writer.Write((byte)order.Built);writer.Write((byte)order.Wanted);
                if(!order.Pending)continue;
                writer.Write((byte)order.Paid);
                writer.Write(order.Work);
            }
        }

        public static CityFacilityWorks Read(BinaryReader reader)
        {
            if(reader.ReadInt32()!=Magic)throw new InvalidDataException("Invalid facility works header");
            int mask=reader.ReadByte();
            if(mask>=2*SurveyBit)throw new InvalidDataException("Invalid facility mask");
            var works=new CityFacilityWorks((mask&SurveyBit)!=0);
            bool active=false;
            for(int i=0;i<Count;i++)
            {
                if((mask&(1<<i))==0)continue;
                works.plots??=new Order[Count];
                ref var order=ref works.plots[i];
                order.Kind=(CityBuildingKind)((int)First+i);
                order.Identity=reader.ReadInt64();
                order.Built=reader.ReadByte();order.Wanted=reader.ReadByte();
                if(order.Wanted==0 || order.Wanted>(i==0?3:1) || order.Built>order.Wanted)
                    throw new InvalidDataException("Invalid facility tier");
                if(!order.Pending)continue;
                order.Paid=reader.ReadByte();order.Work=reader.ReadDouble();
                double boundary=order.Paid*order.DaysPerDelivery;
                if(order.Paid>3 || !(order.Work>=0 && order.Work<=boundary) ||
                    order.Paid>0 && order.Work<=boundary-order.DaysPerDelivery ||
                    order.Paid==3 && order.Work==boundary || active && order.Funded)
                    throw new InvalidDataException("Invalid facility delivery");
                works.pending|=1<<i;
                active|=order.Funded;
            }
            return works;
        }
    }
}
