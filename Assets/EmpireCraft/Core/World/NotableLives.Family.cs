using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public sealed partial class NotableLives
    {
        bool Available(Person a,Person b) => a!=b && Adult(a) && Adult(b) && IsPresent(a,a.City) && IsPresent(b,a.City);
        bool Reserved(Person p)
        {
            if(EmpireWorld.Current==w && ScenarioEventSystem.IsReserved(p))return true;
            foreach(var s in w.AW3.Court.HaremSeats)
                if(s!=null && s.Active && (s.ConsortPersonId==p.Id || s.RulerPersonId==p.Id))return true;
            return false;
        }
        // The mate search runs on a shortlist. Reject ancestors, siblings,
        // aunts/uncles, cousins and half-relations on BOTH parental lines.
        static bool Related(Person a,Person b)
        {
            if(a.Clan==b.Clan)return true;
            bool Shared(Person x,Person y,int m,int n)
            {
                if(x==null || y==null)return false;
                if(x==y)return true;
                if(n>0 && (Shared(x,y.Father,0,n-1) || Shared(x,y.Mother,0,n-1)))return true;
                return m>0 && (Shared(x.Father,y,m-1,n) || Shared(x.Mother,y,m-1,n));
            }
            return Shared(a,b,4,4);
        }

        public bool CanMarry(Person a,Person b)
        {
            if(!Available(a,b) || a.Spouse!=null || b.Spouse!=null || a.Sex==b.Sex || a.Clan==null || b.Clan==null ||
                Reserved(a) || Reserved(b) || Related(a,b))return false;
            return For(a)?.Expected is not >=0 && For(b)?.Expected is not >=0;
        }

        public bool Meet(Person a,Person b)
        {
            if(!Available(a,b) || For(a)==null && For(b)==null)return false;
            var first=For(a);var second=For(b);
            if(first?.LastContact==w.Month || second?.LastContact==w.Month)return false;
            void Talk(Person host,Person guest)
            {
                var r=For(host)??Register(host,LifeRole.Commoner);
                if(r.Friend!=guest.Id)
                {
                    r.Friend=guest.Id;
                    r.Rapport=0;
                    r.Note(w.Month,LifeMoment.Met,r.City,guest.Id);
                }
                r.LastContact=w.Month;
                r.Rapport=Math.Min(12,r.Rapport+1);
                if(r.Rapport==3) r.Note(w.Month,LifeMoment.Befriended,r.City,guest.Id);
            }
            Talk(a,b);Talk(b,a);
            Revision++;
            return true;
        }

        public bool TryMarry(Person a,Person b)
        {
            if(!CanMarry(a,b))return false;
            var x=For(a);var y=For(b);
            if(x==null || y==null || x.Friend!=b.Id || y.Friend!=a.Id || Math.Min(x.Rapport,y.Rapport)<3 ||
                w.Month-Math.Min(x.LastContact,y.LastContact)>12)return false;
            WorldOps.Marry(w,a,b);
            return true;
        }

        internal void OnMarriage(Person a,Person b)
        {
            if(For(a)==null && For(b)==null)return;
            void Remember(Person p,Person spouse)
            {
                var r=Register(p,LifeRole.Family);
                r.UnionMonth=w.Month;
                r.Note(w.Month,LifeMoment.Married,p.City?.Id??-1,spouse.Id);
                if(r.Has(LifeRole.Adventurer))r.Note(w.Month,LifeMoment.Settled,p.City?.Id??-1);
            }
            Remember(a,b);Remember(b,a);
            Revision++;
        }

        internal void OnBirth(Person child)
        {
            if(child.BirthMonth!=w.Month || child.Father==null && child.Mother==null)return;
            var mother=For(child.Mother);
            var father=For(child.Father);
            if(mother==null && father==null)return;
            if(mother!=null)
            {
                mother.LastBirth=w.Month;
                mother.EndTerm();
                mother.Note(w.Month,LifeMoment.ChildBorn,child.City?.Id??-1,child.Id);
            }
            father?.Note(w.Month,LifeMoment.ChildBorn,child.City?.Id??-1,child.Id);
            Register(child,LifeRole.Family,LifeMoment.Born);
        }

        bool CanExpect(Person mother,Person father)
        {
            if(!Available(mother,father) || mother.Sex!=Sex.Female || father.Sex!=Sex.Male ||
                mother.Spouse!=father || father.Spouse!=mother || Related(mother,father) ||
                w.AgeOf(mother)>41 || w.AgeOf(father)>67 || mother.Health<40 || mother.Nutrition<40 ||
                father.Health<40 || Reserved(mother) || Reserved(father) || mother.Children.Count>=5)return false;
            var r=For(mother);
            if (r==null || For(father)==null || r.Expected>=0 || w.Month-r.LastBirth<18)return false;
            foreach(var child in mother.Children) if(w.Month-child.BirthMonth<18)return false;
            return true;
        }

        public bool ExpectChild(Person mother,Person father)
        {
            if(!CanExpect(mother,father))return false;
            var r=For(mother);
            r.Father=father.Id;
            r.Expected=w.Month+9;
            r.Note(w.Month,LifeMoment.Expecting,r.City,father.Id);
            For(father).Note(w.Month,LifeMoment.Expecting,r.City,mother.Id);
            Revision++;
            return true;
        }

        void Deliver(Person mother,NotableLife r)
        {
            int id=r.Father;
            if(!Owns(mother.City) || InTransit(mother))return;
            r.EndTerm();
            if((uint)id>=(uint)w.People.Count || !Adult(mother) || mother.Sex!=Sex.Female || w.Month-r.LastBirth<9)return;
            var father=w.People[id];
            if (father.Sex!=Sex.Male || father==mother || father.Clan==null)return;
            Sex sex=w.Pick(Stream,mother.Id,2,father.Id)==0 ? Sex.Female:Sex.Male;
            var people=Names.PeopleOf(mother.City);
            string given=Names.Given(w,sex,mother.Id*31+w.Month,people);
            var child=WorldOps.Birth(w,given,sex,father.Clan,mother.City,father,mother);
            recount.Add(mother.City);
            child.SetCulture(mother.Culture??father.Culture??mother.City.Culture);
            child.SetReligion(mother.Religion??father.Religion??mother.City.Religion);
        }

        // An accepted union with a dated family record has one fertility
        // clock. The older yearly pass still handles all other houses.
        internal bool HasFamilyClock(Person p)=>For(p)?.UnionMonth>=0 || For(p)?.Expected>=0;
    }
}
