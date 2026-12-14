using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public sealed partial class NotableLives
    {
        // Calendars and travel are authoritative even with no town rendered.
        // One invite per city per quarter; only actual adults in that place
        // can meet. A village carrying only abstract population is never
        // expanded into thousands of Person instances for this pass.
        const int MonthlyJourneys=6, MonthlyNewResidents=3;
        readonly HashSet<City> recount=new HashSet<City>();
        readonly List<City> ordered=new List<City>();

        public void Month()
        {
            if(LastMonth==w.Month || EmpireWorld.Current!=w)return;
            LastMonth=w.Month;
            Refresh();
            Reunite();
            int travel=MonthlyJourneys, immigrants=MonthlyNewResidents;
            int towns=w.Cities.Count;
            for(int i=0;i<towns;i++)
            {
                var city=w.Cities[(i+w.Month*7%towns)%towns];
                if(!city.Alive || city.Realm==null || !city.Realm.Alive)continue;
                int phase=(w.Month+city.Id*7)%12;
                if(phase%3==0)Visitors(city,phase,ref travel,ref immigrants);
            }
            for(int i=0,n=w.Living.Count;i<n;i++)
            {
                var p=w.Living[i];
                if(p.Sex!=Sex.Female || p.Spouse==null || (p.Id+w.Month)%3!=0)continue;
                var r=For(p);
                if(r==null || r.UnionMonth<0 || r.Expected>=0 || r.UnionMonth>=w.Month)continue;
                int age=w.AgeOf(p);
                double chance=(age<=31?.115:age<=36?.079:.035)*Math.Min(1,p.Nutrition/80.0);
                if(w.Chance(Stream,p.Id,41)<chance)ExpectChild(p,p.Spouse);
            }
            if(recount.Count>0)
            {
                ordered.Clear();
                foreach(var town in recount)if(town.Alive)ordered.Add(town);
                ordered.Sort((a,b)=>a.Id.CompareTo(b.Id));
                if(PortedSystems.Enabled && CityPopulationSystem.AbstractPopulationEnabled)
                    foreach(var c in ordered)
                        CityPopulationSystem.Census(c,CityPopulationSystem.Get(c),true,true);
                recount.Clear();
            }
        }

        void Visitors(City city,int phase,ref int travel,ref int immigrants)
        {
            var here=w.Residents.In(city);
            Person wanderer=null,available=null,host=null;
            int familiars=0;
            int start=w.Pick(Stream,city.Id,here.Count,9);
            for(int k=0;k<here.Count;k++)
            {
                var p=here[(k+start)%here.Count];
                if(!Adult(p) || InTransit(p))continue;
                var r=For(p);
                if(r==null)
                {
                    if(available==null && p.Spouse==null && p.Children.Count==0 && w.AgeOf(p)<=44 &&
                        p.IsProfessionCitizen && !Reserved(p)) available=p;
                    continue;
                }
                if(r.Wandering) wanderer=p;
                if(r.Has(LifeRole.Commoner|LifeRole.Adventurer))familiars++;
                if(r.MayReadTree && !r.Has(LifeRole.Family) && r.LastContact<w.Month &&
                   (host==null || host.Spouse!=null && p.Spouse==null))host=p;
            }

            // Mature towns occasionally send an unattached resident out to seek
            // opportunity. Materialising one worker debits one real cohort and
            // transfers that worker's per-capita reserve through the existing seam.
            if(phase==0 && city.Population>=450 && wanderer==null && familiars<3 && w.Chance(Stream,city.Id,11)<.36)
            {
                if(available==null && immigrants>0 && PortedSystems.Enabled && CityPopulationSystem.AbstractPopulationEnabled &&
                    CityPopulationSystem.BackgroundOfClass(city,SocialClass.Peasant)>=80)
                {
                    available=CityPopulationSystem.SpawnCivilianOfClass(city,SocialClass.Peasant);
                    if(available!=null){ recount.Add(city);immigrants--; }
                }
                if(available!=null && BeginAdventure(available)) wanderer=available;
            }
            if(wanderer!=null && travel>0 && phase==0)
            {
                var life=For(wanderer);
                bool newArrival=life.History.Count>0 && life.History[life.History.Count-1].Month>w.Month-8;
                if(life.Moves==0 || !newArrival && w.Chance(Stream,wanderer.Id,13)<.55)
                {
                    City next=null;
                    float cost=float.MaxValue;
                    foreach(var candidate in city.Realm.Cities)
                    {
                        if(candidate==city || !candidate.Alive) continue;
                        float distance=w.Distance(candidate.Tile,city.Tile);
                        if(distance<cost){ cost=distance;next=candidate; }
                    }
                    if(next==null)
                    {
                        int n=w.Cities.Count;
                        for(int k=0;k<Math.Min(n,24);k++)
                        {
                            var candidate=w.Cities[(k+city.Id)%n];
                            if(!Safe(city,candidate))continue;
                            float distance=w.Distance(candidate.Tile,city.Tile);
                            if(distance<cost && distance<=42) { cost=distance; next=candidate; }
                        }
                    }
                    if(next!=null){travel--;Travel(wanderer,next);}
                }
            }
            if(host!=null)Gather(host,here);
            if(wanderer!=null && !InTransit(wanderer) && For(wanderer).LastContact!=w.Month) Gather(wanderer,here);
        }

        void Gather(Person a,IReadOnlyList<Person> here)
        {
            var life=For(a);
            var b=w.PersonByKey(life.Friend);
            var friend=For(b);
            bool steady=b!=null && a.Spouse==null && b.Spouse==null && friend?.Friend==a.Id &&
                w.Month-life.LastContact<=12 && CanMarry(a,b);
            if(!steady)
            {
                b=null;
                int n=here.Count;
                int start=w.Pick(Stream,a.Id,n,17);
                int best=0;
                for(int k=0;k<Math.Min(n,36);k++)
                {
                    var p=here[(start+k)%n];
                    if(!Available(a,p) || a.Spouse==p || a.Father==p || a.Mother==p || p.IsParentOf(a) || a.IsParentOf(p))continue;
                    var rp=For(p);
                    if(rp!=null && (rp.LastContact==w.Month || rp.Friend!=a.Id && rp.Rapport>=2 && rp.LastContact>=w.Month-6))continue;
                    int score=1;
                    if(CanMarry(a,p))score+=5+Math.Max(0,3-Math.Abs(w.AgeOf(p)-w.AgeOf(a))/6);
                    if(rp?.Wandering==true)score+=2;
                    if(score>best){best=score;b=p;}
                }
            }
            if(b==null || !Meet(a,b))return;
            if(life.Rapport>=3 && w.Chance(Stream,a.Id,b.Id+27)<.52) TryMarry(a,b);
        }
    }
}
