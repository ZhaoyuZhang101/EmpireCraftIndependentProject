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
        public CityDistrict(CityPoint centre,double radius,DistrictPolicy policy,double work)
        {
            if(!(centre.Length<=8192 && radius>=30 && radius<=1600 && work>=0 && work<=CityDistrictPlan.Complete)
                || policy<=DistrictPolicy.Inherit || policy>DistrictPolicy.Eco)
                throw new InvalidDataException("Invalid municipal district");
            Centre=centre;Radius=radius;Policy=policy;Work=work;
        }
        public bool Includes(CityPoint point)
        {
            var delta=point-Centre;
            return CityPoint.Dot(delta,delta)<=Radius*Radius;
        }
    }

    // Snapshots are read by raster jobs and never modified after publication.
    // Only a change of work phase invalidates the city's retained meshes.
    public sealed class CityDistrictPlan
    {
        public const int Complete=160,Limit=32;
        public const int Header=0x31545a44; // DZT1
        public const int RenewalHeader=0x32545a44; // DZT2, includes municipal renewal
        public static readonly CityDistrictPlan Empty=new CityDistrictPlan(Array.Empty<CityDistrict>());
        readonly CityDistrict[] zones;
        public int Count=>zones.Length;
        public CityDistrict this[int i]=>zones[i];
        public readonly long Signature;
        public readonly bool Pending;
        public readonly double AutomaticWork, Remaining;
        public readonly bool Renewal;
        public bool HasOrders=>Renewal || zones.Length>0;
        public CityDistrictPlan BeginRenewal()=>Renewal ? this : new CityDistrictPlan(zones,true,0);

        CityDistrictPlan(CityDistrict[] input,bool renewal=false,double automaticWork=0)
        {
            if(!(automaticWork>=0 && automaticWork<=Complete))throw new InvalidDataException("Invalid redevelopment progress");
            Renewal=renewal;
            AutomaticWork=automaticWork;
            Remaining=renewal ? Complete-automaticWork : 0;
            zones=input;
            long key=0;
            void Add(long v)=>key=unchecked(key*1000033+v);
            if(renewal){Add(RenewalHeader);Add((int)automaticWork/10);}
            foreach(var z in zones)
            {
                Add(BitConverter.DoubleToInt64Bits(z.Centre.X));Add(BitConverter.DoubleToInt64Bits(z.Centre.Y));
                Add(BitConverter.DoubleToInt64Bits(z.Radius));Add((int)z.Policy);Add((int)z.Work/10);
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
            for(int i=next.Count-1;i>=0;i--)
            {
                var d=next[i];
                if(!d.Includes(centre))continue;
                if(policy==DistrictPolicy.Inherit){next.RemoveAt(i);break;}
                if((centre-d.Centre).Length>2)break;
                if(d.Radius==radius && d.Policy==policy)return this;
                next.RemoveAt(i);break;
            }
            if(policy!=DistrictPolicy.Inherit)
            {
                if(next.Count>=Limit)throw new InvalidOperationException("片区已满，可先撤销一处政策。");
                next.Add(new CityDistrict(centre,radius,policy,0));
            }
            return next.Count==0 && !Renewal ? Empty : new CityDistrictPlan(next.ToArray(),Renewal,AutomaticWork);
        }
        public CityDistrictPlan Advance(double labourDays)
        {
            if(!Pending || !(labourDays>0) || double.IsInfinity(labourDays))return this;
            var next=zones.Length==0 ? zones : (CityDistrict[])zones.Clone();
            // Work orders are funded in chronological order. Finishing one
            // batch gives its unused fraction to the next, never to all at once.
            for(int i=0;i<next.Length && labourDays>0;i++)
            {
                var z=next[i];
                double delta=Math.Min(Complete-z.Work,labourDays);
                if(delta<=0)continue;
                next[i]=new CityDistrict(z.Centre,z.Radius,z.Policy,z.Work+delta);labourDays-=delta;
            }
            double resumed=Renewal ? Math.Min(Complete,AutomaticWork+labourDays) : 0;
            return new CityDistrictPlan(next,Renewal,resumed);
        }
        public void Write(BinaryWriter w)
        {
            w.Write(Renewal ? RenewalHeader : Header);
            if(Renewal)w.Write(AutomaticWork);
            w.Write((byte)zones.Length);
            foreach(var z in zones)
            {
                w.Write(z.Centre.X);w.Write(z.Centre.Y);w.Write(z.Radius);
                w.Write((byte)z.Policy);w.Write(z.Work);
            }
        }
        public static CityDistrictPlan Read(BinaryReader r)
        {
            int tag=r.ReadInt32();
            if(tag!=Header && tag!=RenewalHeader)throw new InvalidDataException("Unknown district data");
            bool renewal=tag==RenewalHeader;
            double automaticWork=renewal ? r.ReadDouble() : 0;
            int n=r.ReadByte();
            if(n>Limit)throw new InvalidDataException("Excess municipal districts");
            var zones=new CityDistrict[n];
            for(int i=0;i<n;i++)
                zones[i]=new CityDistrict(new CityPoint(r.ReadDouble(),r.ReadDouble()),r.ReadDouble(),(DistrictPolicy)r.ReadByte(),r.ReadDouble());
            return n==0 && !renewal ? Empty : new CityDistrictPlan(zones,renewal,automaticWork);
        }
    }
}
