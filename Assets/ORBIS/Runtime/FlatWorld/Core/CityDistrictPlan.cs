using System;
using System.Collections.Generic;
using System.IO;

namespace Orbis.Flat
{
    public enum DistrictPolicy : byte { Inherit, Historic, Finance, Relocate, Eco }
    public enum CivicUse : byte { Homes, Flats, Towers, Shops, Commerce, Industry, Farming, Office, Heritage, Park, Civic }
    public enum CityTheme : byte { Streets, Zoning, Traffic, Value, Safety, Pollution, Noise, History }

    // Districts belong to their settlement. A later stamp supersedes earlier
    // ones for whole lots whose centres it contains. World tiles are unchanged.
    public readonly struct CityDistrict
    {
        public readonly CityPoint Centre;
        public readonly double Radius, Work;
        public readonly DistrictPolicy Policy;
        // First municipal shift already in progress when this order was
        // signed. A later application must not reopen a completed address.
        internal const byte BeforeRenewal=255,WithdrawnBeforeRenewal=254;
        internal readonly byte IssuedAt;
        public long Permit
        {
            get
            {
                if(Policy==DistrictPolicy.Inherit)return -1;
                long h=unchecked((long)CityRng.Hash((ulong)BitConverter.DoubleToInt64Bits(Radius)+(uint)Policy,
                    BitConverter.DoubleToInt64Bits(Centre.X),BitConverter.DoubleToInt64Bits(Centre.Y)));
                return (h&long.MaxValue)|1;
            }
        }
        public CityDistrict(CityPoint centre,double radius,DistrictPolicy policy,double work)
            :this(centre,radius,policy,work,BeforeRenewal){}
        internal CityDistrict(CityPoint centre,double radius,DistrictPolicy policy,double work,byte issuedAt)
        {
            if(!(centre.Length<=8192 && radius>=30 && radius<=1600 && work>=0 && work<=CityDistrictPlan.Complete)
                || policy<=DistrictPolicy.Inherit || policy>DistrictPolicy.Eco)
                throw new InvalidDataException("Invalid municipal district");
            Centre=centre;Radius=radius;Policy=policy;Work=work;IssuedAt=issuedAt;
        }
        internal CityDistrict WithWork(double days)=>new CityDistrict(Centre,Radius,Policy,days,IssuedAt);
        internal CityDistrict WithIssue(byte issue)=>new CityDistrict(Centre,Radius,Policy,Work,issue);
        public bool Includes(CityPoint point)
        {
            var delta=point-Centre;
            return CityPoint.Dot(delta,delta)<=Radius*Radius;
        }
    }

    // Snapshots are read by raster jobs and never modified after publication.
    // Only a change of work phase invalidates the city's retained meshes.
    public sealed partial class CityDistrictPlan
    {
        public const int Complete=160,Limit=32;
        public const int Header=0x31545a44; // DZT1
        public const int RenewalHeader=0x32545a44; // DZT2, includes municipal renewal
        public const int OrderedHeader=0x34545a44; // DZT4, interleaved and interrupted work orders
        public static bool IsRecord(int tag)=>tag==Header || tag==RenewalHeader || tag==HistoricalHeader || tag==OrderedHeader;
        public static readonly CityDistrictPlan Empty=new CityDistrictPlan(Array.Empty<CityDistrict>());
        readonly CityDistrict[] zones;
        public int Count=>zones.Length;
        public CityDistrict this[int i]=>zones[i];
        public readonly long Signature;
        public readonly bool Pending;
        public readonly double AutomaticWork, Remaining;
        public readonly bool Renewal;
        public bool HasOrders=>Renewal || zones.Length>0 || archive.Length>0;
        public CityDistrictPlan BeginRenewal()=>Renewal ? this : new CityDistrictPlan(zones,true,0,archive);

        CityDistrictPlan(CityDistrict[] input,bool renewal=false,double automaticWork=0,
            PriorOrder[] prior=null,int lastStart=Complete)
        {
            if(!(automaticWork>=0 && automaticWork<=Complete))throw new InvalidDataException("Invalid redevelopment progress");
            Renewal=renewal;
            AutomaticWork=automaticWork;
            Remaining=renewal ? Complete-automaticWork : 0;
            zones=input;
            archive=prior??Array.Empty<PriorOrder>();
            LastStart=lastStart;
            long key=0;
            void Add(long v)=>key=unchecked(key*1000033+v);
            if(archive.Length!=0)
            {
                Add(HistoricalHeader);
                foreach(var order in archive)
                {
                    Add(order.Area.Permit);Add(order.LastStart);Add((int)order.Area.Work/10);
                    Add(order.Position);Add(order.Area.IssuedAt);
                    Remaining+=Complete-order.Area.Work;
                }
            }
            if(renewal){Add(RenewalHeader);Add((int)automaticWork/10);}
            foreach(var z in zones)
            {
                Add(BitConverter.DoubleToInt64Bits(z.Centre.X));Add(BitConverter.DoubleToInt64Bits(z.Centre.Y));
                Add(BitConverter.DoubleToInt64Bits(z.Radius));Add((int)z.Policy);Add((int)z.Work/10);
                Add(z.IssuedAt);
                Remaining+=Complete-z.Work;
            }
            Pending=Remaining>0;
            Signature=key;
        }
        public CityDistrict At(CityPoint centre)
        {
            for(int i=zones.Length-1;i>=0;i--)if(zones[i].Includes(centre))return zones[i];
            return default;
        }
        public CityDistrictPlan Assign(CityPoint centre,double radius,DistrictPolicy policy)
        {
            var next=new List<CityDistrict>(zones);
            var retained=archive;
            for(int i=next.Count-1;i>=0;i--)
            {
                var d=next[i];
                if(!d.Includes(centre))continue;
                if(policy!=DistrictPolicy.Inherit)
                {
                    if((centre-d.Centre).Length>2)break;
                    if(d.Radius==radius && d.Policy==policy)return this;
                }
                retained=Retire(d,i);
                next.RemoveAt(i);break;
            }
            if(policy!=DistrictPolicy.Inherit)
            {
                if(next.Count>=Limit)throw new InvalidOperationException("片区已满，可先撤销一处政策。");
                byte issue=AutomaticWork>0?(byte)((int)AutomaticWork/10*10):CityDistrict.BeforeRenewal;
                next.Add(new CityDistrict(centre,radius,policy,0,issue));
            }
            return next.Count==0 && !Renewal && retained.Length==0 ? Empty :
                new CityDistrictPlan(next.ToArray(),Renewal,AutomaticWork,retained);
        }
        public CityDistrictPlan Advance(double labourDays)
        {
            if(!Pending || !(labourDays>0) || double.IsInfinity(labourDays))return this;
            var historic=archive;
            for(int i=0;i<historic.Length && labourDays>0;i++)
            {
                var earlier=historic[i];
                double delta=Math.Min(Complete-earlier.Area.Work,labourDays);
                if(delta<=0)continue;
                if(ReferenceEquals(historic,archive))historic=(PriorOrder[])archive.Clone();
                var z=earlier.Area;
                historic[i]=new PriorOrder(z.WithWork(z.Work+delta),earlier.LastStart,earlier.Position);
                labourDays-=delta;
            }
            var next=zones.Length==0 ? zones : (CityDistrict[])zones.Clone();
            // Work orders are funded in chronological order. Finishing one
            // batch gives its unused fraction to the next, never to all at once.
            for(int i=0;i<next.Length && labourDays>0;i++)
            {
                var z=next[i];
                double delta=Math.Min(Complete-z.Work,labourDays);
                if(delta<=0)continue;
                next[i]=z.WithWork(z.Work+delta);labourDays-=delta;
            }
            double resumed=Renewal ? Math.Min(Complete,AutomaticWork+labourDays) : 0;
            return new CityDistrictPlan(next,Renewal,resumed,historic);
        }
        public void Write(BinaryWriter w)
        {
            // Keep the old payload for simple records. DZT4 extends it with
            // the compact order table only when chronology is ambiguous.
            bool ordered=NeedsOrderTable;
            if(ordered)w.Write(OrderedHeader);
            if(archive.Length!=0)
            {
                w.Write(HistoricalHeader);
                w.Write((ushort)archive.Length);
                foreach(var item in archive)
                {
                    WriteArea(w,item.Area);
                    w.Write((byte)item.LastStart);
                }
            }
            w.Write(Renewal ? RenewalHeader : Header);
            if(Renewal)w.Write(AutomaticWork);
            w.Write((byte)zones.Length);
            foreach(var z in zones)WriteArea(w,z);
            if(ordered)
            {
                foreach(var item in archive){w.Write((ushort)item.Position);w.Write(item.Area.IssuedAt);}
                foreach(var z in zones)w.Write(z.IssuedAt);
            }
        }
        public static CityDistrictPlan Read(BinaryReader r)
        {
            int tag=r.ReadInt32();
            bool ordered=tag==OrderedHeader;
            if(ordered)tag=r.ReadInt32();
            PriorOrder[] prior=Array.Empty<PriorOrder>();
            if(tag==HistoricalHeader)
            {
                int count=r.ReadUInt16();
                if(count<1 || count>MaxHistory)throw new InvalidDataException("Invalid zoning archive size");
                prior=new PriorOrder[count];
                for(int i=0;i<count;i++)prior[i]=new PriorOrder(ReadArea(r),r.ReadByte(),i);
                tag=r.ReadInt32();
            }
            if(tag!=Header && tag!=RenewalHeader)throw new InvalidDataException("Unknown district data");
            bool renewal=tag==RenewalHeader;
            double automaticWork=renewal ? r.ReadDouble() : 0;
            int n=r.ReadByte();
            if(n>Limit)throw new InvalidDataException("Excess municipal districts");
            var zones=new CityDistrict[n];
            for(int i=0;i<n;i++)
                zones[i]=ReadArea(r);
            ReadOrderTable(ordered?r:null,prior,zones,automaticWork);
            return n==0 && !renewal && prior.Length==0 ? Empty : new CityDistrictPlan(zones,renewal,automaticWork,prior);
        }
    }
}
