using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Derived, world-local and ordered like EmpireWorld.Living. City transfers
    // include appointments, conquest, marriages and script moves, so observe
    // the authoritative City assignment rather than polling every map frame.
    public sealed class ResidentIndex
    {
        readonly EmpireWorld world;
        sealed class District
        {
            internal readonly List<Person> People=new List<Person>();
            internal int Revision;
        }
        readonly Dictionary<int,District> byCity=new Dictionary<int,District>();

        internal ResidentIndex(EmpireWorld owner) { world=owner; }

        public IReadOnlyList<Person> In(City city) => city?.World==world && byCity.TryGetValue(city.Id,out var d)
            ? d.People : Array.Empty<Person>();
        public int Revision(City city) => city?.World==world && byCity.TryGetValue(city.Id,out var d) ? d.Revision : 0;

        internal void RefreshPresence(City city)
        {
            if(city?.World==world && byCity.TryGetValue(city.Id,out var d))d.Revision++;
        }

        internal void Add(Person p)
        {
            p.ResidentBook=this;
            Move(p,null,p.City);
        }
        internal void Remove(Person p)
        {
            Move(p,p.City,null);
            p.ResidentBook=null;
        }
        static int Place(List<Person> people,int id)
        {
            int lo=0,hi=people.Count;
            if(hi==0 || people[hi-1].Id<id) return hi;
            while(lo<hi)
            {
                int mid=lo+(hi-lo)/2;
                if(people[mid].Id<id) lo=mid+1; else hi=mid;
            }
            return lo;
        }
        internal void Move(Person p,City before,City after)
        {
            if(before==after) return;
            if(before?.World==world && byCity.TryGetValue(before.Id,out var old))
            {
                world.Lives.ReplaceCaptain(p);
                int at=Place(old.People,p.Id);
                if(at<old.People.Count && old.People[at]==p) { old.People.RemoveAt(at); old.Revision++; }
            }
            if(after?.World!=world || !p.Alive) return;
            if(!byCity.TryGetValue(after.Id,out var district)) byCity.Add(after.Id,district=new District());
            var list=district.People;
            int index=Place(list,p.Id);
            if(index<list.Count && list[index]==p) return;
            list.Insert(index,p);
            district.Revision++;
        }
    }
}
