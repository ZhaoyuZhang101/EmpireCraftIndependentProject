using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    [Flags]
    public enum LifeRole : ushort
    {
        None=0, Ruler=1, Heir=2, Royal=4, Governor=8, Noble=16, Officer=32,
        Commander=64, Historical=128, Scholar=256, Adventurer=512, Commoner=1024,
        Family=2048, Renowned=4096
    }

    public enum LifeMoment : byte
    {
        Recorded, Recognised, Departed, Arrived, Returned, Met, Befriended, Married,
        Expecting, ChildBorn, Widowed, Died, Settled, Born, Promoted
    }

    public readonly struct LifeEvent
    {
        public readonly int Month, Place, Other;
        public readonly LifeMoment Kind;
        internal LifeEvent(int month,LifeMoment kind,int place,int other)
        { Month=month;Kind=kind;Place=place;Other=other; }
    }

    // A life record points into EmpireWorld.People. It never owns a second
    // copy of the name, spouse, parents, children, title, wealth or city.
    public sealed class NotableLife
    {
        internal const int HistoryLimit=32;
        internal readonly List<LifeEvent> History=new List<LifeEvent>(4);
        public IReadOnlyList<LifeEvent> Events=>History;
        public int PersonId { get; internal set; }
        public int Home { get; internal set; }
        public string AppearanceOrigin { get; internal set; }
        public int Guide { get; internal set; }=-1;
        public int City { get; internal set; }
        public int Destination { get; internal set; }=-1;
        public int Departure { get; internal set; }=-1;
        public int Arrival { get; internal set; }=-1;
        public int Moves { get; internal set; }
        public int Expected { get; internal set; }=-1;
        public int Father { get; internal set; }=-1;
        public int LastBirth { get; internal set; }=-100;
        public int Friend { get; internal set; }=-1;
        public int LastContact { get; internal set; }=-1;
        public int Rapport { get; internal set; }
        public int UnionMonth { get; internal set; }=-1;
        public LifeRole Roles { get; internal set; }
        public LifeRole Remembered { get; internal set; }
        public bool Has(LifeRole role)=>(Roles&role)!=0;
        public bool OnRoad=>Destination>=0;
        public bool MayReadTree=>(Remembered&~(LifeRole.Commoner|LifeRole.Adventurer))!=0;
        public bool Wandering=>Has(LifeRole.Adventurer) && !Has(LifeRole.Family);
        public string Title=>Has(LifeRole.Ruler)?"在位君主":Has(LifeRole.Heir)?"继承人":Has(LifeRole.Governor)?"城主":
            Has(LifeRole.Historical)?"历史人物":Has(LifeRole.Commander)?"将领":Has(LifeRole.Scholar)?"学派宗师":
            Has(LifeRole.Officer)?"在任官员":Has(LifeRole.Noble)?"贵族":Has(LifeRole.Royal)?"王室成员":
            Has(LifeRole.Renowned)?"名士":Wandering?"无地冒险者":Has(LifeRole.Family)?"家族成员":
            Has(LifeRole.Commoner)?"平民":"旧臣";

        internal void Note(int month,LifeMoment kind,int at,int other=-1)
        {
            if(History.Count==HistoryLimit) History.RemoveAt(0);
            History.Add(new LifeEvent(month,kind,at,other));
        }
        internal void EndTrip(){ Destination=Departure=Arrival=Guide=-1; }
        internal void EndTerm(){ Expected=Father=-1; }
    }

    public sealed partial class NotableLives
    {
        const uint Stream=0x4c495645;
        const LifeRole Duty=LifeRole.Ruler|LifeRole.Heir|LifeRole.Governor|LifeRole.Commander|LifeRole.Officer;
        const LifeRole Origin=LifeRole.Commoner|LifeRole.Adventurer|LifeRole.Family;
        readonly EmpireWorld w;
        internal readonly Dictionary<int,NotableLife> records=new Dictionary<int,NotableLife>();
        readonly Dictionary<int,LifeRole> roles=new Dictionary<int,LifeRole>();
        readonly List<int> retired=new List<int>();
        internal int LastMonth=-1;
        public int Count=>records.Count;
        public int Revision { get; private set; }
        internal NotableLives(EmpireWorld world){ w=world; }
        public NotableLife For(Person person)=>Belongs(person) && records.TryGetValue(person.Id,out var r)?r:null;
        bool Belongs(Person p)=>p!=null && (uint)p.Id<(uint)w.People.Count && w.People[p.Id]==p;
        bool Owns(City city)=>city!=null && city.Alive && city.World==w && (uint)city.Id<(uint)w.Cities.Count && w.Cities[city.Id]==city;
        bool Live(Person p)=>Belongs(p) && p.Alive;
        bool Adult(Person p)=>Live(p) && w.AgeOf(p)>=18;
        bool AcademyTrip(Person p)=>w.AW3.Schools.Memberships.TryGetValue(p.Id,out var m) && m!=null && m.Active && m.InTransit;
        public bool InTransit(Person p)=>Live(p) && (For(p)?.OnRoad==true || AcademyTrip(p) ||
            freight.Count>0 && freight.ContainsKey(p.Id));
        public bool IsPresent(Person p,City city)=>Owns(city) && Live(p) && p.City==city && !InTransit(p);
        public bool Protected(Person p)
        {
            if(!Live(p))return false;
            if(records.TryGetValue(p.Id,out var r) && (r.Remembered!=LifeRole.Commoner || r.OnRoad ||
                r.Expected>=0 || r.LastContact>=w.Month-36))return true;
            // Annual arrivals happen after the census. Population folding runs before
            // the next census can record the historical master and any ongoing trip.
            var schools=w.AW3.Schools;
            return schools.Memberships.TryGetValue(p.Id,out var member) && member?.Active==true &&
                member.PersonId==p.Id && !string.IsNullOrEmpty(member.CanonicalMasterId) &&
                schools.SpawnedCanonicalMasters.TryGetValue(member.CanonicalMasterId,out int id) && id==p.Id;
        }

        // Appearance is a function of the person's immutable key, including
        // before the first month of an old save. Moving never rerolls a face.
        public uint Appearance(Person p)
        {
            if(!Belongs(p)) return 0;
            unchecked
            {
                uint x=(uint)w.Seed^(uint)(w.Seed>>32)^((uint)p.Id*0x9e3779b9U)^0xcaf1328bU;
                x=(x^(x>>16))*0x7feb352dU;
                x=(x^(x>>15))*0x846ca68bU;
                return x^(x>>16);
            }
        }

        NotableLife Register(Person p,LifeRole role,LifeMoment first=LifeMoment.Recorded)
        {
            if(!records.TryGetValue(p.Id,out var r))
            {
                int city=p.City?.Id??-1;
                records.Add(p.Id,r=new NotableLife{PersonId=p.Id,Home=city,City=city,AppearanceOrigin=p.Culture?.Family??Names.PeopleOf(p.City)??"",Roles=role,Remembered=role});
                r.Note(w.Month,first,city);
                Revision++;
            }
            else if((role&~r.Roles)!=0)
            {
                if((role&~r.Remembered&~Origin)!=0) r.Note(w.Month,LifeMoment.Promoted,r.City);
                r.Roles|=role;
                r.Remembered|=role;
                Revision++;
            }
            return r;
        }

        void Tag(Person p,LifeRole role)
        {
            if(!Live(p)) return;
            roles.TryGetValue(p.Id,out var prior);
            roles[p.Id]=prior|role;
        }

        void Household(Person p,LifeRole position)
        {
            if(!Live(p))return;
            Tag(p,position);
            Tag(p.Father,LifeRole.Royal);
            Tag(p.Mother,LifeRole.Royal);
            Tag(p.Spouse,LifeRole.Royal);
            foreach(var c in p.Children)Tag(c,LifeRole.Royal);
        }

        void Offices()
        {
            roles.Clear();
            bool active=EmpireWorld.Current==w;
            foreach(var realm in w.LiveRealms)
            {
                if(!realm.Alive)continue;
                Household(realm.Ruler,LifeRole.Ruler);
                if(active && realm.GetOrCreate(true)?.HeirID>=0) Household(realm.GetHeir(),LifeRole.Heir);
            }
            foreach(var c in w.Cities) if(c.Alive)Tag(c.Leader,LifeRole.Governor);
            foreach(var id in w.AW3.Schools.SpawnedCanonicalMasters.Values)Tag(w.PersonByKey(id),LifeRole.Historical);
            foreach(var school in w.AW3.Schools.Schools.Values)
                if(school!=null)Tag(w.PersonByKey(school.CurrentMasterPersonId),LifeRole.Scholar);
            foreach(var post in w.AW3.Court.Careers.Values)
            {
                if(post==null)continue;
                var p=w.PersonByKey(post.PersonId);
                if(post.NobleRank>0)Tag(p,LifeRole.Noble);
                if(post.Active && !string.IsNullOrEmpty(post.CurrentOfficeId)) Tag(p,LifeRole.Officer);
            }
            foreach(var seat in w.AW3.Court.HaremSeats)
                if(seat!=null && seat.Active)Tag(w.PersonByKey(seat.ConsortPersonId),LifeRole.Royal);
            if(!active)return;
            foreach(var p in w.Living)
            {
                if(ScenarioEventSystem.IsScripted(p))Tag(p,LifeRole.Historical);
                if(CorpsSystem.IsGeneral(p))Tag(p,LifeRole.Commander);
                if(FamousTalentSystem.IsFamous(p))Tag(p,LifeRole.Renowned);
                var data=p.GetOrCreate(true);
                if(data==null)continue;
                if(data.is_on_office && p.IsOnOffice())Tag(p,LifeRole.Officer);
                if(data.owned_title?.Count>0 || data.virtual_enfeoff || !string.IsNullOrEmpty(data.honorary_peerage_key))
                    Tag(p,LifeRole.Noble);
            }
        }

        public void Refresh()
        {
            Offices();
            moving.Clear();
            // A delivery appends to Living, so capture the current count.
            int limit=w.Living.Count;
            for(int i=0;i<limit;i++)
            {
                var p=w.Living[i];
                var r=For(p);
                if(roles.TryGetValue(p.Id,out var role))
                {
                    if((role&(Duty|LifeRole.Royal|LifeRole.Historical|LifeRole.Scholar))!=0)ReplaceCaptain(p);
                    r=Register(p,role);
                    if((role&Duty)!=0 && r.Has(LifeRole.Adventurer) && !r.Has(LifeRole.Family))
                        r.Note(w.Month,LifeMoment.Settled,p.City?.Id??-1);
                }
                if(r==null) continue;
                var next=role|(r.Roles&Origin);
                if((role&Duty)!=0)next&=~LifeRole.Adventurer;
                if(r.Roles!=next) { r.Roles=next; Revision++; }
                if (r.OnRoad) moving.Add(r); else HandleTransfer(p,r);
                if(r.Expected>=0 && w.Month>=r.Expected) Deliver(p,r);
                if(r.Remembered==LifeRole.Commoner && r.LastContact<w.Month-36 && !r.OnRoad && r.Expected<0)
                    retired.Add(p.Id);
            }
            AdvanceHouseholds();
            foreach(int id in retired)records.Remove(id);
            if(retired.Count>0){ retired.Clear();Revision++; }
        }

        internal void OnDeath(Person p)
        {
            ReplaceCaptain(p);
            var r=For(p);
            if(r!=null)
            {
                if (r.OnRoad) Recall(r.Guide);
                r.Note(w.Month,LifeMoment.Died,p.City?.Id??-1);
                r.EndTerm();
                r.EndTrip();
                Revision++;
            }
            For(p.Spouse)?.Note(w.Month,LifeMoment.Widowed,p.Spouse.City?.Id??-1,p.Id);
        }
    }
}
