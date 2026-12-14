using System;

namespace EmpireCraft.Core
{
    public sealed partial class NotableLives
    {
        bool CanLeave(Person p)
        {
            if(!Adult(p) || !Owns(p.City) || p.IsRuler() || p.IsCityLeader() ||
                AcademyTrip(p) || Reserved(p) || p.Health<35)return false;
            var life=For(p);
            return life?.Expected is not >=0 && life?.Has(Duty|LifeRole.Noble)!=true;
        }
        public bool BeginAdventure(Person p)
        {
            if(!CanLeave(p) || p.Spouse!=null || p.Children.Count>0 || InTransit(p) ||
                For(p)?.Has(LifeRole.Historical|LifeRole.Royal|LifeRole.Scholar|LifeRole.Family)==true)return false;
            Register(p,LifeRole.Adventurer);
            return true;
        }
        bool Safe(City a,City b)
        {
            if(!Owns(a) || !Owns(b) || a==b || a.Realm==null || b.Realm==null ||
                !a.Realm.Alive || !b.Realm.Alive)return false;
            foreach(var war in w.LiveWars)
                if(war.Alive && war.IsInWarWith(a.Realm,b.Realm))return false;
            return true;
        }

        // The same terrain and built-bridge checks as a travelling scholar.
        // If the bounded local search cannot reach the city, stay at home.
        internal int[] Route(City a,City b)
        {
            if(!Safe(a,b))return Array.Empty<int>();
            var path=new AW3ScholarRoute(w,a.Tile,b.Tile,AW3TravelTransportMode.FootRetinue);
            path.Step(1024);
            return path.Tiles??Array.Empty<int>();
        }
        public bool Travel(Person p,City destination)
        {
            var life=For(p);
            if(life==null || life.OnRoad || !CanLeave(p) || !Safe(p.City,destination))return false;
            var tiles=Route(p.City,destination);
            if(tiles.Length<2)return false;
            life.Destination=destination.Id;
            life.Departure=w.Month;
            life.Arrival=w.Month+Math.Max(1,(tiles.Length+7)/9);
            life.Note(w.Month,LifeMoment.Departed,life.City,destination.Id);
            Revision++;
            return true;
        }

        void HandleTransfer(Person p,NotableLife r)
        {
            int current=p.City?.Id??-1;
            // Appointments and AW3 study journeys own their final residence.
            // Discard an obsolete itinerary if either system has moved the person.
            if(r.OnRoad && r.City==current)
            {
                var next=w.CityByKey(r.Destination);
                if (!CanLeave(p) || !Safe(p.City,next) || w.Month>=r.Arrival && Route(p.City,next).Length<2)
                {
                    r.Note(w.Month,LifeMoment.Returned,current);
                    r.EndTrip();
                    Revision++;
                }
                else if(w.Month>=r.Arrival)
                {
                    r.EndTrip();
                    recount.Add(p.City);recount.Add(next);
                    p.City=next;
                    current=next.Id;
                }
            }
            if(current==r.City)return;
            r.EndTrip();
            int previous=r.City;
            r.City=current;
            if(current>=0)
            {
                r.Note(w.Month,LifeMoment.Arrived,current,previous);
                r.Moves++;
            }
            else r.Note(w.Month,LifeMoment.Departed,previous);
            Revision++;
        }
    }
}
