using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public readonly struct HouseholdJourney
    {
        public readonly int Leader,Count,From,To,Departure,Arrival;
        internal HouseholdJourney(NotableLife head,int count)
        {
            Leader=head.PersonId;Count=count;From=head.City;To=head.Destination;
            Departure=head.Departure;Arrival=head.Arrival;
        }

        public float Progress(double month)=> (float)Math.Max(0,Math.Min(1,(month-Departure)/Math.Max(1,Arrival-Departure)));
    }

    public sealed partial class NotableLives
    {
        readonly List<NotableLife> moving=new List<NotableLife>();
        readonly List<Person> household=new List<Person>(8);
        readonly Dictionary<int,int> partySizes=new Dictionary<int,int>();

        bool CanLeave(Person p)
        {
            if(!Adult(p) || !Owns(p.City) || p.IsRuler() || p.IsCityLeader() ||
                AcademyTrip(p) || FreightDuty(p)!=null || Reserved(p) || p.Health<35)return false;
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
            if (OverlandEconomyDirector.IsCityUnderAttack(w,a) || OverlandEconomyDirector.IsCityUnderAttack(w,b)) return false;
            foreach(var war in w.LiveWars)
                if(war.Alive && war.IsInWarWith(a.Realm,b.Realm))return false;
            return true;
        }

        // Survey each pair in stable order. On a peninsula the same bounded
        // search can exhaust its budget from one end only. Try the other bank
        // in that case, and walk the very same corridor in either direction.
        public int[] Route(City a,City b)
        {
            if(!Safe(a,b))return Array.Empty<int>();
            int first=Math.Min(a.Tile,b.Tile),last=Math.Max(a.Tile,b.Tile);
            var map=w.Map;
            if(first==last || !Passable(first) || !Passable(last))return Array.Empty<int>();
            var path=new AW3ScholarRoute(w,first,last,AW3TravelTransportMode.FootRetinue);
            path.Step(1024);
            if(!path.Finished)
            {
                path=new AW3ScholarRoute(w,last,first,AW3TravelTransportMode.FootRetinue);
                path.Step(1024);
            }
            var tiles=path.Tiles;
            if(tiles==null || tiles.Length<2)return Array.Empty<int>();
            for(int i=1;i<tiles.Length;i++)
                if(!SettlementGround.RoadEdge(map,tiles[i],tiles[i-1]))return Array.Empty<int>();
            if(tiles[0]!=a.Tile)Array.Reverse(tiles);
            return tiles;

            bool Passable(int t) => (uint)t<(uint)map.Count &&
                (map.Water[t]==Orbis.Flat.WaterKind.Land ||
                map.Water[t]==Orbis.Flat.WaterKind.River && map.Buildings[t]==Orbis.Flat.Structure.Bridge);
        }
        public void CollectJourneys(List<HouseholdJourney> result)
        {
            result.Clear();
            partySizes.Clear();
            foreach(var r in records.Values)
            {
                if(!r.OnRoad)continue;
                partySizes.TryGetValue(r.Guide,out var n);
                partySizes[r.Guide]=n+1;
            }
            foreach(var pair in partySizes)result.Add(new HouseholdJourney(records[pair.Key],pair.Value));
            result.Sort((a,b)=>a.Leader.CompareTo(b.Leader));
        }

        public bool Travel(Person p,City destination)
        {
            var lead=For(p);
            if(lead==null || lead.OnRoad || !CanLeave(p) || !Safe(p.City,destination) ||
                lead.City!=p.City.Id)return false;
            var spouse=p.Spouse;
            var origin=p.City;
            household.Clear();
            household.Add(p);
            if(spouse!=null && spouse.City!=destination)
            {
                if(!IsPresent(spouse,origin) || !CanLeave(spouse))return false;
                household.Add(spouse);
            }
            bool Dependents(Person parent)
            {
                if (parent==null)return true;
                foreach(var child in parent.Children)
                {
                    if(!Live(child) || child.City!=origin || Adult(child) || household.Contains(child))continue;
                    if(!AccompaniedChild(child) || InTransit(child)) return false;
                    household.Add(child);
                }
                return true;
            }
            if(!Dependents(p) || !Dependents(spouse))return false;
            var tiles=Route(origin,destination);
            if(tiles.Length<2)return false;
            int due=w.Month+Math.Max(1,(tiles.Length+7)/9);
            foreach(var member in household)
            {
                var r=For(member)??Register(member,LifeRole.Family);
                r.Guide=p.Id;
                r.City=origin.Id;
                r.Destination=destination.Id;
                r.Departure=w.Month;
                r.Arrival=due;
                r.Note(w.Month,LifeMoment.Departed,r.City,destination.Id);
            }
            Revision++;
            return true;
        }

        bool AccompaniedChild(Person p)=>Live(p) && !Adult(p) && !p.IsRuler() && !p.IsCityLeader() &&
            !Reserved(p) && !AcademyTrip(p) && p.Health>=35 && For(p)?.Has(Duty)!=true;

        // An appointment, death, closed crossing or declaration of war cannot
        // strand a child. The entire party remains at the last safe residence.
        void Recall(int guide)
        {
            foreach(var r in records.Values)
            {
                if(!r.OnRoad || r.Guide!=guide)continue;
                r.Note(w.Month,LifeMoment.Returned,r.City);
                r.EndTrip();
                Revision++;
            }
        }

        void AdvanceHouseholds()
        {
            foreach(var lead in moving)
            {
                int key=lead.Guide;
                if(!lead.OnRoad || key!=lead.PersonId)continue;
                var from=w.CityByKey(lead.City);
                var to=w.CityByKey(lead.Destination);
                bool valid=Safe(from,to);
                foreach(var r in moving)
                {
                    if(!valid || r.Guide!=key)continue;
                    var p=w.PersonByKey(r.PersonId);
                    valid=p!=null && p.City==from && (CanLeave(p) || r!=lead && AccompaniedChild(p));
                }
                if(valid && w.Month<lead.Arrival)continue;
                if(!valid || Route(from,to).Length<2){ Recall(key);continue; }
                recount.Add(from); recount.Add(to);
                foreach(var r in moving)if(r.Guide==key)
                {
                    w.People[r.PersonId].City=to;
                    r.EndTrip();
                }
            }
            foreach(var r in moving)if(!r.OnRoad)HandleTransfer(w.People[r.PersonId],r);
        }

        // An official sent elsewhere by the realm owns their posting.
        // An eligible partner may join them, never by changing City from UI.
        void Reunite()
        {
            int budget=2;
            foreach(var p in w.Living)
            {
                if (budget==0) break;
                if(p.Spouse==null || p.City==p.Spouse.City || (p.Id+w.Month)%3!=0)continue;
                var life=For(p);
                var partner=p.Spouse;
                if(life==null || life.OnRoad || !IsPresent(partner,partner.City) || !CanLeave(p))continue;
                if(CanLeave(partner) && (p.City.Population>partner.City.Population ||
                    p.City.Population==partner.City.Population && p.Id<partner.Id))continue;
                budget--;
                Travel(p,partner.City);
            }
        }

        void HandleTransfer(Person p,NotableLife r)
        {
            int current=p.City?.Id??-1;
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
