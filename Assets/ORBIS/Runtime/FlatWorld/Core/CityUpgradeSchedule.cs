using System;
using System.IO;

namespace Orbis.Flat
{
    // The parcel generator starts with the ordered bearings to neighbours.
    // Recomputing them after a change of parent can rotate occupied streets
    // even when every building seed and the town centre stayed the same.
    public sealed class SurveyRoads
    {
        readonly double[] bearings;
        readonly int origin,hamlets,villages,steps;

        public SurveyRoads(double[] angles,int origin=-1,int hamlets=0,int villages=0,int steps=0)
        {
            if(angles==null || angles.Length>5 || origin< -1 || origin>2 || (uint)hamlets>9 ||
                (uint)villages>15 || steps< -1 || steps>128)throw new InvalidDataException("Invalid street directions");
            bearings=(double[])angles.Clone();
            foreach(double angle in bearings)
                if(!(Math.Abs(angle)<10))throw new InvalidDataException("Invalid street bearing");
            this.origin=origin; this.hamlets=hamlets; this.villages=villages; this.steps=steps;
        }

        public void Apply(CitySite site)
        {
            if(site.UnwalledVillage)
            {
                site.FirstVillageStage=origin; site.HamletSites=hamlets;
                site.VillageSites=villages; site.MarketSteps=steps;
            }
            site.AddTrunks(bearings);
        }

        internal static void Write(BinaryWriter w,SurveyRoads roads)
        {
            if(roads==null){w.Write(byte.MaxValue);return;}
            w.Write((byte)roads.bearings.Length);
            foreach(var angle in roads.bearings)w.Write(angle);
            w.Write((sbyte)roads.origin); w.Write((byte)roads.hamlets);
            w.Write((byte)roads.villages); w.Write((short)roads.steps);
        }
        internal static SurveyRoads Read(BinaryReader r)
        {
            int count=r.ReadByte();
            if(count==byte.MaxValue)return null;
            if(count>5)throw new InvalidDataException("Invalid street count");
            var angles=new double[count];
            for(int k=0;k<count;k++)angles[k]=r.ReadDouble();
            return new SurveyRoads(angles,r.ReadSByte(),r.ReadByte(),r.ReadByte(),r.ReadInt16());
        }
    }

    // Inputs needed to reproduce a town's last delivered street survey.
    // A census update within the same allotment is not a demolition order.
    public readonly struct UrbanSurvey
    {
        public readonly ulong Seed;
        public readonly int Era, Step, RuralStage, Population, Period;
        public readonly long Periods;
        public readonly CountryTrade Trade;
        public readonly CityForm Form;
        public readonly bool Capital, Vacant;
        public readonly SurveyRoads Roads;
        public bool Rural => RuralStage >= 0 && RuralStage <= 2;
        public int Houses => Rural ? Math.Max(VillageHistory.Admitted(Periods,RuralStage),
            VillageHistory.Budget(RuralStage,Population)) : 0;

        public UrbanSurvey(ulong seed,int era,int step,int ruralStage,int population,int period,long periods,
            CountryTrade trade,CityForm form,bool capital,bool vacant=false,SurveyRoads roads=null)
        {
            if ((uint)era>5 || (uint)step>40 || ruralStage < -1 || ruralStage>4 || population<0 ||
                period < -1 || period>5 || periods<0 || trade<CountryTrade.None || trade>CountryTrade.Fish ||
                form>CityForm.Organic) throw new InvalidDataException("Invalid town survey");
            Seed=seed;Era=era;Step=step;RuralStage=ruralStage;Population=population;
            Period=period;Periods=periods;Trade=trade;Form=form;Capital=capital;Vacant=vacant;Roads=roads;
        }

        // A new neighbour alone does not commission a new street plan.
        public bool SamePlan(in UrbanSurvey other) =>
            Vacant==other.Vacant && Seed==other.Seed && Era==other.Era && Form==other.Form &&
            RuralStage==other.RuralStage && Trade==other.Trade && Capital==other.Capital &&
            (Rural ? Periods==other.Periods && Houses==other.Houses && Period==other.Period : Step==other.Step);

        public UrbanSurvey EmptySite() => new UrbanSurvey(Seed,Era,Step,RuralStage,0,Period,0,Trade,Form,Capital,true,Roads);

        // Early ledgers did not store bearings. Capture the matching address
        // at registration, before a prefecture can change its key or parent.
        internal UrbanSurvey RegisterRoads(in UrbanSurvey current) =>
            Roads!=null || current.Roads==null || Seed!=current.Seed || Rural!=current.Rural ? this :
                new UrbanSurvey(Seed,Era,Step,RuralStage,Population,Period,Periods,Trade,Form,Capital,Vacant,current.Roads);

        // The administrative key and census can change while the old
        // district's address, founding pattern and bearings remain in force.
        internal UrbanSurvey AtSeat(in UrbanSurvey title) =>
            new UrbanSurvey(title.Seed,Era,Step,RuralStage,Population,Period,Periods,Trade,
                title.Form,Capital,Vacant,title.Roads??Roads);

        // Population loss may leave empty houses, but cannot unbuild them.
        internal UrbanSurvey Retain(in UrbanSurvey peak)
        {
            if(peak.Vacant || peak.Seed!=Seed || peak.Rural!=Rural)return this;
            // Regional traffic can gain destinations after another village
            // opens. Its approach is joined outside the occupied centre.
            // The original street bearings remain part of its title deed.
            var bearings=Rural?Roads:peak.Roads??Roads;
            int step=RuralStage!=peak.RuralStage?Step:Math.Max(Step,peak.Step);
            int people=RuralStage!=peak.RuralStage?Population:Math.Max(Population,peak.Population);
            if(step==Step && people==Population && bearings==Roads)return this;
            return new UrbanSurvey(Seed,Era,step,RuralStage,people,
                Period,Periods,Trade,Form,Capital,Vacant,bearings);
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Seed); w.Write((byte)Era); w.Write((byte)Step); w.Write((sbyte)RuralStage);
            w.Write(Population); w.Write((sbyte)Period); w.Write(Periods); w.Write((sbyte)Trade);
            w.Write((byte)Form); w.Write(Capital); w.Write(Vacant);
            SurveyRoads.Write(w,Roads);
        }
        internal static UrbanSurvey Read(BinaryReader r,bool legacy) =>
            new UrbanSurvey(r.ReadUInt64(),r.ReadByte(),r.ReadByte(),r.ReadSByte(),r.ReadInt32(),
                r.ReadSByte(),r.ReadInt64(),(CountryTrade)r.ReadSByte(),(CityForm)r.ReadByte(),r.ReadBoolean(),r.ReadBoolean(),legacy?null:SurveyRoads.Read(r));
    }

    // Calendar-owned public works. No meshes, per-building records or camera
    // queries are needed in a sleeping town. Work is measured in worker-days.
    // Paint jobs receive a copy of the two surveys and a discrete phase.
    public sealed class CityUpgradeSchedule
    {
        public const int LegacyMagic=0x31505755; // UWP1
        public const int Magic=0x32505755; // UWP2, includes bearings and signed price
        public const int Steps=24;
        const int Delivery=6;
        // Household jobs can staff one site. A large municipal programme
        // can schedule several crews in parallel, subject to real turnout.
        public static int PublicCrewLimit(int people,bool village)
        {
            if(people<=0)return 0;
            if(village || people<100)return 1;
            if(people<1000)return 2;
            return Math.Min(12,2+people/1000);
        }
        public UrbanSurvey Built { get; private set; }
        public UrbanSurvey Target { get; private set; }
        public UrbanSurvey Requested { get; private set; }
        public int Phase { get; private set; }
        public int Completed { get; private set; }
        public double Work { get; private set; }
        public double TotalWork { get; private set; }
        public bool Pending => TotalWork>0;
        public bool Funded => Phase<paidUntil;
        public float Progress => !Pending ? 1 : (float)(Work/TotalWork);
        int paidUntil;
        public int Timber => !Pending || Funded ? 0 : Target.Rural ? 1 : 1+Target.Step/9;
        public int Stone => !Pending || Funded || Target.Era<2 || Target.Rural || Phase<Delivery ? 0 : 1+Target.Era/4;

        public CityUpgradeSchedule(UrbanSurvey existing)
        {
            Built=Target=Requested=existing;
        }

        // Called only for an administrative seat raised on the original
        // settlement. Carry its survey through subsequent censuses and cold
        // loads. Old UWP2 saves can still hold a signed offer using the new
        // key: repair the bearing without cancelling a paid delivery.
        public void RequestAtSeat(in UrbanSurvey demand)
        {
            if(demand.RuralStage!=-1 || demand.Vacant)throw new ArgumentException("Expected an occupied seat",nameof(demand));
            var title=!Built.Vacant && !Built.Rural?Built:!Target.Vacant && !Target.Rural?Target:Requested;
            if(title.Vacant || title.Rural){Request(demand);return;}
            if(Built.RuralStage>=3 && Pending)
            {
                if(Target.RuralStage<0)Target=Target.AtSeat(title);
                if(Requested.RuralStage<0)Requested=Requested.AtSeat(title);
            }
            Request(demand.AtSeat(title));
        }

        public void Request(in UrbanSurvey demand)
        {
            if(demand.Vacant)throw new ArgumentException("An upgrade needs a destination",nameof(demand));
            Built=Built.RegisterRoads(demand);
            Target=Target.RegisterRoads(demand);
            Requested=Requested.RegisterRoads(demand);
            var next=demand.Retain(Requested);
            if(Requested.SamePlan(next))return;
            Requested=next;
            // An unfunded tender may be revised. Once work starts, keep its
            // identity and its paid materials, then build the next order.
            if(!Pending || Work==0 && paidUntil==0) Start();
        }

        void Start()
        {
            Work=0; paidUntil=Phase=0;
            Target=Requested;
            TotalWork=Price(Built,Target);
        }

        static double Price(in UrbanSurvey old,in UrbanSurvey next,bool original=false)
        {
            if(old.SamePlan(next))return 0;
            if(next.Rural)
                return 12+3*Math.Max(1,next.Houses-(old.Vacant?0:old.Houses))+
                    (old.Vacant || old.RuralStage!=next.RuralStage?12:0);
            int growth=Math.Max(1,next.Step-old.Step);
            int shifts=42+6*next.Step+9*growth+(old.Era!=next.Era?42:0)+
                (old.RuralStage!=next.RuralStage || old.Capital!=next.Capital?36:0);
            if(original)return shifts;
            // Bigger cities take on more shifts, not faster working hours.
            int staffing=PublicCrewLimit(next.Population,next.RuralStage>=0);
            return shifts*Math.Max(3,staffing)/3.0;
        }

        // Pay each delivery once, never borrow from an unfinished job. A
        // single accelerated update can finish several deliveries, but no
        // unused labour is banked across a blockade or a material shortage.
        public double Advance(double workerDays,Func<int,int,bool> supply)
        {
            if(!Pending || !(workerDays>0) || double.IsInfinity(workerDays) || supply==null)return 0;
            double used=0;
            while(Pending && workerDays>1e-12)
            {
                if(!Funded)
                {
                    if(!supply(Timber,Stone))break;
                    paidUntil=Phase+Delivery;
                }
                double boundary=TotalWork*paidUntil/Steps;
                double amount=Math.Min(workerDays,boundary-Work);
                used+=amount;
                workerDays-=amount;
                Work+=amount;
                if(Work+1e-9<boundary)
                {
                    Phase=Math.Min(paidUntil-1,(int)Math.Floor(Work*Steps/TotalWork+1e-9));
                    break;
                }
                Work=boundary;Phase=paidUntil;
                if(Phase==Steps)
                {
                    Built=Target;
                    Completed++;
                    Start();
                }
            }
            return used;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Magic);
            Built.Write(w);
            w.Write(Completed);
            w.Write(Pending);
            if(!Pending)return;
            Target.Write(w); Requested.Write(w);
            w.Write(Work); w.Write((byte)paidUntil); w.Write(TotalWork);
        }
        bool ValidInvoice(double price) => Work>=0 && Work<price && paidUntil<=Steps && paidUntil%Delivery==0 &&
            Work<=price*paidUntil/Steps && (paidUntil==0 || Work>price*(paidUntil-Delivery)/Steps);

        public static CityUpgradeSchedule Read(BinaryReader r)
        {
            int tag=r.ReadInt32();
            bool legacy=tag==LegacyMagic;
            if(!legacy && tag!=Magic)throw new InvalidDataException("Invalid town works header");
            var live=new CityUpgradeSchedule(UrbanSurvey.Read(r,legacy)){Completed=r.ReadInt32()};
            if(live.Completed<0)throw new InvalidDataException("Invalid number of deliveries");
            if(!r.ReadBoolean())return live;
            live.Target=UrbanSurvey.Read(r,legacy); live.Requested=UrbanSurvey.Read(r,legacy);
            live.Work=r.ReadDouble(); live.paidUntil=r.ReadByte();
            double first=Price(live.Built,live.Target,true),current=Price(live.Built,live.Target);
            // Two UWP1 builds used different crew prices. The paid delivery
            // bounds the original quote. If both fit, prefer the earlier one
            // so a funded project never loses progress on a version change.
            live.TotalWork=legacy?(live.ValidInvoice(first)?first:current):r.ReadDouble();
            if(live.Target.Vacant || live.Requested.Vacant ||
                live.TotalWork!=first && live.TotalWork!=current || !live.ValidInvoice(live.TotalWork))
                throw new InvalidDataException("Invalid town works bill");
            live.Phase=Math.Min(live.paidUntil,(int)Math.Floor(live.Work*Steps/live.TotalWork+1e-9));
            return live;
        }
    }
}
