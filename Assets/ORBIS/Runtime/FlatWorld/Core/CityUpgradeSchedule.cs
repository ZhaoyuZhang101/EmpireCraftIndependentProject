using System;
using System.IO;

namespace Orbis.Flat
{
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
        public bool Rural => RuralStage >= 0 && RuralStage <= 2;
        public int Houses => Rural ? Math.Max(VillageHistory.Admitted(Periods,RuralStage),
            VillageHistory.Budget(RuralStage,Population)) : 0;

        public UrbanSurvey(ulong seed,int era,int step,int ruralStage,int population,int period,long periods,
            CountryTrade trade,CityForm form,bool capital,bool vacant=false)
        {
            if ((uint)era>5 || (uint)step>40 || ruralStage < -1 || ruralStage>4 || population<0 ||
                period < -1 || period>5 || periods<0 || trade<CountryTrade.None || trade>CountryTrade.Fish ||
                form>CityForm.Organic) throw new InvalidDataException("Invalid town survey");
            Seed=seed;Era=era;Step=step;RuralStage=ruralStage;Population=population;
            Period=period;Periods=periods;Trade=trade;Form=form;Capital=capital;Vacant=vacant;
        }

        public bool SamePlan(in UrbanSurvey other) =>
            Vacant==other.Vacant && Seed==other.Seed && Era==other.Era && Form==other.Form &&
            RuralStage==other.RuralStage && Trade==other.Trade && Capital==other.Capital &&
            (Rural ? Periods==other.Periods && Houses==other.Houses && Period==other.Period : Step==other.Step);

        public UrbanSurvey EmptySite() => new UrbanSurvey(Seed,Era,Step,RuralStage,0,Period,0,Trade,Form,Capital,true);

        // Population loss may leave empty houses, but cannot unbuild them.
        internal UrbanSurvey Retain(in UrbanSurvey peak)
        {
            if(peak.Vacant || RuralStage!=peak.RuralStage || peak.Seed!=Seed ||
                Step>=peak.Step && Population>=peak.Population) return this;
            return new UrbanSurvey(Seed,Era,Math.Max(Step,peak.Step),RuralStage,Math.Max(Population,peak.Population),
                Period,Periods,Trade,Form,Capital);
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Seed); w.Write((byte)Era); w.Write((byte)Step); w.Write((sbyte)RuralStage);
            w.Write(Population); w.Write((sbyte)Period); w.Write(Periods); w.Write((sbyte)Trade);
            w.Write((byte)Form); w.Write(Capital); w.Write(Vacant);
        }
        internal static UrbanSurvey Read(BinaryReader r) =>
            new UrbanSurvey(r.ReadUInt64(),r.ReadByte(),r.ReadByte(),r.ReadSByte(),r.ReadInt32(),
                r.ReadSByte(),r.ReadInt64(),(CountryTrade)r.ReadSByte(),(CityForm)r.ReadByte(),r.ReadBoolean(),r.ReadBoolean());
    }

    // Calendar-owned public works. No meshes, per-building records or camera
    // queries are needed in a sleeping town. Work is measured in worker-days.
    // Paint jobs receive a copy of the two surveys and a discrete phase.
    public sealed class CityUpgradeSchedule
    {
        public const int Magic=0x31505755; // UWP1, optional TownWork record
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

        public void Request(in UrbanSurvey demand)
        {
            if(demand.Vacant)throw new ArgumentException("An upgrade needs a destination",nameof(demand));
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

        static double Price(in UrbanSurvey old,in UrbanSurvey next)
        {
            if(old.SamePlan(next))return 0;
            if(next.Rural)
                return 12+3*Math.Max(1,next.Houses-(old.Vacant?0:old.Houses))+
                    (old.Vacant || old.RuralStage!=next.RuralStage?12:0);
            int growth=Math.Max(1,next.Step-old.Step);
            int shifts=42+6*next.Step+9*growth+(old.Era!=next.Era?42:0)+
                (old.RuralStage!=next.RuralStage || old.Capital!=next.Capital?36:0);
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
            w.Write(Work); w.Write((byte)paidUntil);
        }
        public static CityUpgradeSchedule Read(BinaryReader r)
        {
            if(r.ReadInt32()!=Magic)throw new InvalidDataException("Invalid town works header");
            var live=new CityUpgradeSchedule(UrbanSurvey.Read(r)){Completed=r.ReadInt32()};
            if(live.Completed<0)throw new InvalidDataException("Invalid number of deliveries");
            if(!r.ReadBoolean())return live;
            live.Target=UrbanSurvey.Read(r); live.Requested=UrbanSurvey.Read(r);
            live.Work=r.ReadDouble(); live.paidUntil=r.ReadByte();
            live.TotalWork=Price(live.Built,live.Target);
            if(live.Target.Vacant || live.Requested.Vacant || !(live.Work>=0 && live.Work<live.TotalWork) ||
                live.paidUntil>Steps || live.paidUntil%Delivery!=0 ||
                live.Work>live.TotalWork*live.paidUntil/Steps ||
                live.paidUntil>0 && live.Work<=live.TotalWork*(live.paidUntil-Delivery)/Steps)
                throw new InvalidDataException("Invalid town works bill");
            live.Phase=Math.Min(live.paidUntil,(int)Math.Floor(live.Work*Steps/live.TotalWork+1e-9));
            return live;
        }
    }
}
