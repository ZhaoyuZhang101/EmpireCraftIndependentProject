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
            internal readonly int LastStart,Position;
            internal PriorOrder(CityDistrict area,int cutoff,int position)
            {
                if(cutoff<10 || cutoff>area.Work || cutoff%10!=0)
                    throw new InvalidDataException("Invalid last approved building phase");
                Area=area;
                Position=position;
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

        PriorOrder[] Retire(CityDistrict z,int active)
        {
            // Change its legal status without moving its physical project
            // ahead of another completed (possibly overlapping) address.
            int position=active,index=0;
            while(index<archive.Length && archive[index].Position<=position){position++;index++;}
            int end=(int)z.Work/10*10;
            if(AutomaticWork==0)z=z.WithIssue(CityDistrict.WithdrawnBeforeRenewal);
            bool duplicate=false;
            if(index>0 && z.Policy!=DistrictPolicy.Relocate && end==Complete)
            {
                var last=archive[index-1];
                duplicate=last.Position==position-1 && last.Area.Permit==z.Permit &&
                    last.LastStart==Complete && last.Area.IssuedAt==z.IssuedAt;
            }
            if(end==0 || duplicate)
            {
                if(index==archive.Length)return archive;
                var compact=(PriorOrder[])archive.Clone();
                for(int i=index;i<compact.Length;i++)
                {
                    var other=compact[i];
                    compact[i]=new PriorOrder(other.Area,other.LastStart,other.Position-1);
                }
                return compact;
            }
            if(archive.Length>=MaxHistory)throw new InvalidOperationException("本城已达到改划记录上限。");
            var list=new List<PriorOrder>(archive);
            list.Insert(index,new PriorOrder(z,end,position));
            return list.ToArray();
        }

        bool NeedsOrderTable
        {
            get
            {
                if(AutomaticWork>0 && (zones.Length>0 || archive.Length>0))return true;
                for(int i=0;i<archive.Length;i++)if(archive[i].Position!=i)return true;
                return false;
            }
        }
        static void ReadOrderTable(BinaryReader order,PriorOrder[] prior,CityDistrict[] live,double automatic)
        {
            // DZT1-3 applied any funded municipal programme before the manual
            // orders, then all retired permits, then the current policies.
            byte legacy=automatic>0?(byte)((int)automatic/10*10):CityDistrict.BeforeRenewal;
            int previous=-1;
            for(int i=0;i<prior.Length;i++)
            {
                var item=prior[i];
                int index=order!=null?order.ReadUInt16():i;
                if(index<=previous || index>live.Length+i)throw new InvalidDataException("Invalid retired permit position");
                previous=index;
                byte stamp=order!=null?order.ReadByte():automatic>0?legacy:CityDistrict.WithdrawnBeforeRenewal;
                prior[i]=new PriorOrder(item.Area.WithIssue(stamp),item.LastStart,index);
            }
            for(int i=0;i<live.Length;i++)live[i]=live[i].WithIssue(order!=null?order.ReadByte():legacy);
            if(order==null)return;
            int last=-1,old=0;
            for(int i=0;i<prior.Length+live.Length;i++)
            {
                bool retired=old<prior.Length && prior[old].Position==i;
                int issue=retired?prior[old++].Area.IssuedAt:live[i-old].IssuedAt;
                if(issue==CityDistrict.BeforeRenewal || retired && issue==CityDistrict.WithdrawnBeforeRenewal)
                    issue=-1;
                else if(automatic<=0 || issue>automatic || issue%10!=0)
                    throw new InvalidDataException("Invalid municipal permit date");
                if(issue<last)throw new InvalidDataException("Out of order municipal permit");
                last=issue;
            }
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

        // Replay the signed work in order, independently of the current
        // policy overlay. Only the single active bill can add scaffolding.
        internal bool SeparateWorks=>archive.Length>0 || zones.Length>1 || AutomaticWork>0 && zones.Length>0;
        internal IEnumerable<CityDistrictPlan> OrderedWorks()
        {
            bool citywide=AutomaticWork>0;
            int old=0;
            for(int i=0;i<zones.Length+archive.Length;i++)
            {
                bool retired=old<archive.Length && archive[old].Position==i;
                int last=retired?archive[old].LastStart:Complete;
                var area=retired?archive[old++].Area:zones[i-old];
                if(citywide && area.IssuedAt<=Complete)
                {
                    yield return new CityDistrictPlan(Array.Empty<CityDistrict>(),true,AutomaticWork);
                    citywide=false;
                }
                if(area.Work>=10 || !retired && area.Permit==CurrentPermit)
                    yield return new CityDistrictPlan(new[]{area},false,0,null,last);
            }
            if(citywide)yield return new CityDistrictPlan(Array.Empty<CityDistrict>(),true,AutomaticWork);
        }

        // A municipal tender never claims a parcel with an earlier mandate.
        // A later paid permit stops new municipal starts in its area without
        // withdrawing a site that already had a crew on the ground.
        internal int LastMunicipalStart(CityPoint point)
        {
            int until=Complete;
            void LimitTo(CityDistrict z)
            {
                if(z.Work<10 || z.IssuedAt==CityDistrict.WithdrawnBeforeRenewal || !z.Includes(point))return;
                until=Math.Min(until,z.IssuedAt==CityDistrict.BeforeRenewal?0:z.IssuedAt);
            }
            foreach(var d in zones)LimitTo(d);
            foreach(var order in archive)LimitTo(order.Area);
            return until;
        }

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
