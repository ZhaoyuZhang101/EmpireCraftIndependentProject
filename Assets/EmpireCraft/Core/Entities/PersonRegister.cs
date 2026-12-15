using System;
using System.Collections.Generic;
using System.Text;

namespace EmpireCraft.Core
{
    // A read-only view of the actual register. Opening an old save, asking for
    // a card or zooming a camera must never instantiate a new historical person.
    public static class PersonRegister
    {
        public static LifeRole Roles(EmpireWorld world, Person p)
        {
            if (world == null || p == null) return LifeRole.None;
            var life = world.Lives.For(p);
            var value = life?.Roles ?? LifeRole.None;
            if (!p.Alive) return value;
            if (p.Throne?.Ruler == p) value |= LifeRole.Ruler;
            if (p.City?.Leader == p) value |= LifeRole.Governor;
            // Before the first month of a legacy save the palace is already occupied.
            if (p.Spouse?.IsRuler() == true || p.Father?.IsRuler() == true || p.Mother?.IsRuler() == true)
                value |= LifeRole.Royal;
            return value;
        }

        static int Order(LifeRole role)
        {
            if ((role & LifeRole.Ruler) != 0) return 0;
            if ((role & LifeRole.Heir) != 0) return 1;
            if ((role & LifeRole.Historical) != 0) return 2;
            if ((role & LifeRole.Governor) != 0) return 3;
            if ((role & LifeRole.Scholar) != 0) return 4;
            if ((role & LifeRole.Commander) != 0) return 5;
            if ((role & LifeRole.Royal) != 0) return 6;
            if ((role & LifeRole.Adventurer) != 0) return 7;
            if ((role & (LifeRole.Noble | LifeRole.Renowned | LifeRole.Officer)) != 0) return 8;
            return 9;
        }

        public static void Collect(EmpireWorld world, City city, List<Person> result)
        {
            result.Clear();
            if (city == null || world == null || city.World != world || !city.Alive) return;
            var here = world.Residents.In(city);
            for (int i=0;i<here.Count;i++)
            {
                var person = here[i];
                if (!world.Lives.IsPresent(person,city)) continue;
                if ((Roles(world,person) & ~LifeRole.Commoner) != 0 ||
                    world.Lives.For(person)?.MayReadTree == true) result.Add(person);
            }
            result.Sort((a,b) =>
            {
                int diff = Order(Roles(world,a)) - Order(Roles(world,b));
                return diff != 0 ? diff : a.Id.CompareTo(b.Id);
            });
        }

        public static string Date(EmpireWorld world, int month)
        {
            int year=world.StartYear + month / 12;
            int part=month%12;
            if (part<0){ part+=12; year--; }
            return (year<0 ? "前"+(-year) : year.ToString())+"年"+(part+1)+"月";
        }

        public static string Place(EmpireWorld world,int key) =>
            (uint)key<world.Cities.Count && world.Cities[key]!=null ? world.Cities[key].Name : "异地";

        public static string Where(EmpireWorld world, Person p)
        {
            if (!p.Alive) return Date(world,p.DeathMonth)+"离世";
            var r=world.Lives.For(p);
            if (r?.OnRoad==true)
                return Place(world,r.City)+" → "+Place(world,r.Destination)+"　预计"+Date(world,r.Arrival)+"抵达";
            if (world.Lives.FreightDuty(p) is OverlandDispatch trip)
                return trip.KindTitle()+"领队　"+(trip.Returning?trip.ToName:trip.FromName)+" → "+trip.Destination;
            if (world.Lives.InTransit(p)) return "随学派游历途中";
            if (p.City?.Alive!=true) return "暂无定居地";
            string text="现居"+p.City.Name;
            if (r==null) return text;
            if (r.Moves!=0) text+="　迁居 "+r.Moves+" 次";
            if (r.Expected>=0) text+="\n预计"+Date(world,r.Expected)+"分娩";
            return text;
        }

        public static string History(EmpireWorld world, Person p)
        {
            var life=world.Lives.For(p);
            if(life==null) return string.Empty;
            var text=new StringBuilder(256);
            for (int i=life.Events.Count-1;i>=0;i--)
            {
                var e=life.Events[i];
                if (text.Length>0) text.Append('\n');
                text.Append(Date(world,e.Month)).Append("　");
                if (e.Place>=0) text.Append(Place(world,e.Place)).Append(" · ");
                // Departure/arrival refer to a city key, all relationships to
                // real person keys including deceased relatives and spouses.
                string name=(uint)e.Other<world.People.Count ? world.People[e.Other]?.Name ?? "佚名" : "佚名";
                switch(e.Kind)
                {
                    case LifeMoment.Recorded: text.Append("初次入册"); break;
                    case LifeMoment.Recognised: text.Append("声名渐起"); break;
                    case LifeMoment.Departed: text.Append(e.Other<0?"离城":"启程前往"+Place(world,e.Other)); break;
                    case LifeMoment.Arrived: text.Append(e.Other<0?"定居":"从"+Place(world,e.Other)+"迁入"); break;
                    case LifeMoment.Returned: text.Append("取消行程，返乡"); break;
                    case LifeMoment.Met: text.Append("结识").Append(name); break;
                    case LifeMoment.Befriended: text.Append("与").Append(name).Append("成为挚友"); break;
                    case LifeMoment.Married: text.Append("与").Append(name).Append("成婚"); break;
                    case LifeMoment.Expecting: text.Append("即将迎来新生儿"); break;
                    case LifeMoment.ChildBorn: text.Append("孩子").Append(name).Append("出生"); break;
                    case LifeMoment.Widowed: text.Append("丧偶，").Append(name).Append("离世"); break;
                    case LifeMoment.Died: text.Append("离世"); break;
                    case LifeMoment.Settled: text.Append("结束漂泊，定居于此"); break;
                    case LifeMoment.Born: text.Append("出生"); break;
                    case LifeMoment.Promoted: text.Append("获授新的身份"); break;
                }
            }
            return text.ToString();
        }
    }
}
