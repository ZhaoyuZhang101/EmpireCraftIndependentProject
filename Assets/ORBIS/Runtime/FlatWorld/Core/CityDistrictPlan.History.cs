using System;
using System.Collections.Generic;
using System.IO;

namespace Orbis.Flat
{
    public sealed partial class CityDistrictPlan
    {
        // Withdrawing a policy removes its legal effects now. Existing houses
        // stay in place and crews finish only the shells already started.
        // One 34-byte record can represent hundreds of affected addresses.
        public const int HistoricalHeader=0x33545A44; // DZT3 with retired permits
        const int MaxHistory=256;
        readonly PriorOrder[] archive;
        internal readonly int LastStart;
        readonly struct PriorOrder
        {
            internal readonly CityDistrict Area;
            internal readonly int LastStart;
            internal PriorOrder(CityDistrict area,int cutoff)
            {
                if(cutoff<10 || cutoff>area.Work || cutoff%10!=0)
                    throw new InvalidDataException("Invalid last approved building phase");
                Area=area;
                LastStart=cutoff;
            }
        }
        static void WriteArea(BinaryWriter w,CityDistrict z)
        {
            w.Write(z.Centre.X);w.Write(z.Centre.Y);w.Write(z.Radius);
            w.Write((byte)z.Policy);w.Write(z.Work);
        }
        static CityDistrict ReadArea(BinaryReader r)=>
            new CityDistrict(new CityPoint(r.ReadDouble(),r.ReadDouble()),r.ReadDouble(),(DistrictPolicy)r.ReadByte(),r.ReadDouble());

        PriorOrder[] Retire(CityDistrict z)
        {
            int end=(int)z.Work/10*10;
            var list=new List<PriorOrder>(archive);
            // Repeatedly lifting the same completed height rule does not
            // accumulate duplicate bills. Do not merge factory transfers.
            if(z.Policy!=DistrictPolicy.Relocate && list.Count>0)
            {
                var last=list[list.Count-1];
                if(last.Area.Permit==z.Permit && last.Area.Work==Complete && last.LastStart==Complete)
                    return archive;
            }
            if(list.Count>=MaxHistory)throw new InvalidOperationException("本城已达到改划记录上限。");
            list.Add(new PriorOrder(z,end));
            return list.ToArray();
        }

        public long CurrentPermit
        {
            get
            {
                foreach(var order in archive)if(order.Area.Work<Complete)return order.Area.Permit;
                foreach(var area in zones)if(area.Work<Complete)return area.Permit;
                return Renewal && AutomaticWork<Complete?-1:0;
            }
        }
        public double CurrentWork
        {
            get
            {
                foreach(var order in archive)if(order.Area.Work<Complete)return order.Area.Work;
                foreach(var area in zones)if(area.Work<Complete)return area.Work;
                return Renewal?AutomaticWork:0;
            }
        }

        // Pre-existing builds are applied to the actual street addresses
        // before quoting a replacement. The current policy map is separate.
        internal IEnumerable<CityDistrictPlan> EarlierWorks()
        {
            if(AutomaticWork>0 && (zones.Length!=0 || archive.Length!=0))
                yield return new CityDistrictPlan(Array.Empty<CityDistrict>(),true,AutomaticWork);
            foreach(var old in archive)
                yield return new CityDistrictPlan(new[]{old.Area},false,0,null,old.LastStart);
        }
        internal bool ApplyAutomaticHere=>Renewal && zones.Length==0 && archive.Length==0;
        internal bool HasEarlierWorks=>archive.Length>0 || AutomaticWork>0 && zones.Length>0;

        // A delivery covers exactly four ten-day phases. Work itself is
        // the receipt, so unloading and reloading cannot charge it twice.
        public const int Batch=40;
        public static int TimberFor(double cursor)=>cursor<Batch?2:1;
        public static int StoneFor(double cursor)=>cursor<Batch?0:1;
        public static bool NeedsSupply(double work)=>work<Complete && work%Batch==0;

        // Leave sub-phase work in the caller's small calendar accumulator.
        // Most frames do not allocate a new zoning snapshot or touch a stockpile.
        public CityDistrictPlan Build(double days,ref double partial,Func<int,int,bool> supply,out double used)
        {
            used=0;
            var current=this;
            if(!Pending || !(days>0) || double.IsInfinity(days))return current;
            if(!(partial>=0 && partial<10))throw new ArgumentOutOfRangeException(nameof(partial));
            while(current.Pending && days>1e-10)
            {
                double written=current.CurrentWork;
                double at=written+partial;
                if(NeedsSupply(at) && (supply==null || !supply(TimberFor(at),StoneFor(at))))break;
                double boundary=(Math.Floor(at/Batch)+1)*Batch;
                double delta=Math.Min(days,boundary-at);
                if(!(delta>0))break;
                partial+=delta;days-=delta;used+=delta;
                double next=written+partial;
                double step=Math.Round(next/10)*10;
                if(Math.Abs(next-step)<1e-9)next=step;
                if(Math.Floor(next/10)==Math.Floor(written/10))break;
                current=current.Advance(next-written);
                partial=0;
            }
            return current;
        }
    }
}
