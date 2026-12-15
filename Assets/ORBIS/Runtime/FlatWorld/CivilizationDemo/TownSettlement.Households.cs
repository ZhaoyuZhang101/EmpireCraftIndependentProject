using System;
using System.IO;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal sealed partial class Resident
        {
            internal int Health = 100, Nutrition = 100, Satiety = 100, SpouseIndex = -1;
        }

        internal sealed class StreetPerson
        {
            internal int Id, Age, Health, Nutrition, Satiety, SpouseIndex = -1;
            internal string Name, Trade;
            internal bool Female;
        }

        // Only visited settlements allocate this bounded sample. Names and household
        // links outlive a change of culture, travel offscreen, and population shrinkage.
        StreetPerson[] streetRegister;
        int districtHealth = 100, districtNutrition = 100;
        internal StreetPerson StreetRecord(int id) => streetRegister != null && (uint)(id - MaxCrew) < streetRegister.Length ?
            streetRegister[id - MaxCrew] : null;

        internal StreetPerson RegisterStreetResident(int id, string name, int age, bool female, string trade = null)
        {
            int slot = id - MaxCrew;
            if ((uint)slot >= TownCrowdPopulation.Capacity) throw new ArgumentOutOfRangeException(nameof(id));
            streetRegister ??= new StreetPerson[TownCrowdPopulation.Capacity];
            return streetRegister[slot] ??= new StreetPerson { Id = id, Name = name, Age = age, Female = female,
                Trade = trade ?? "居民", Health = districtHealth, Nutrition = districtNutrition,
                Satiety = HouseholdMeal(id, districtNutrition, LocalHour(DevelopmentDay)) };
        }

        internal void RegisterStreetHouseholds()
        {
            if (streetRegister == null) return;
            for (int slot = 0; slot + 1 < streetRegister.Length; slot += 2)
            {
                if (slot % 6 == 4) continue;
                var a = streetRegister[slot]; var b = streetRegister[slot + 1];
                if (a == null || b == null || a.Age < Person.AdultAge || b.Age < Person.AdultAge || a.Female == b.Female ||
                    a.SpouseIndex >= 0 || b.SpouseIndex >= 0) continue;
                a.SpouseIndex = b.Id;
                b.SpouseIndex = a.Id;
            }
        }

        void RegisterHousehold(int index)
        {
            var newcomer = roster[index];
            newcomer.Health = districtHealth;
            newcomer.Nutrition = districtNutrition;
            newcomer.Satiety = HouseholdMeal(index, newcomer.Nutrition, LocalHour(DevelopmentDay));
            // The founding population includes a married couple for every four new
            // workers. Register both partners once, independently of their names or lot.
            if ((index & 3) != 1 || Site?.City == null) return;
            var partner = roster[index - 1];
            if (partner.SpouseIndex >= 0 || partner.Age < Person.AdultAge || newcomer.Age < Person.AdultAge) return;
            partner.SpouseIndex = index;
            newcomer.SpouseIndex = index - 1;
        }

        internal Resident LocalRecord(int index) => (uint)index < roster.Length ? roster[index] : null;

        internal void FeedHouseholds(int months)
        {
            int food = PersonalVitals.FoodPercent(Site?.City);
            PersonalVitals.Advance(ref districtHealth, ref districtNutrition, food, months);
            foreach (var p in roster) PersonalVitals.Advance(ref p.Health, ref p.Nutrition, food, months);
            if (streetRegister != null)
                foreach (var p in streetRegister)
                    if (p != null) PersonalVitals.Advance(ref p.Health, ref p.Nutrition, food, months);
        }

        double LocalHour(double day)
        {
            if (double.IsNaN(day)) return 12;
            // Use the same last settled quarter for an existing household,
            // a new arrival and a calendar jump ending in the same minute.
            long minute = MealMinute(day) % 1440;
            if (minute < 0) minute += 1440;
            return (minute / 15) * .25;
        }

        static int AfterMeals(int id, int nutrition, double hour)
        {
            // The three local meals are staggered across household/work shifts. Satiety
            // falls between meals, while its attainable level follows the food supply.
            hour -= (id % 7 - 3) * .25;
            double since = hour >= 18.5 ? hour - 18.5 : hour >= 12 ? hour - 12 : hour >= 6.5 ? hour - 6.5 : 5.5 + hour;
            return Math.Max(0, nutrition - (int)Math.Floor(since * (2 + id % 3 * .25)));
        }

        void ServeMeals(double from, double day, bool changed)
        {
            if (roster.Length == 0 && streetRegister == null) return;
            if (!changed && Math.Floor(MealMinute(from)/15d) == Math.Floor(MealMinute(day)/15d)) return;
            double hour = LocalHour(day);
            var queue = CurrentServings();
            foreach (var p in roster) p.Satiety = HouseholdMeal(p.Index, p.Nutrition, hour, queue);
            if (streetRegister != null)
                foreach (var p in streetRegister) if (p != null) p.Satiety = HouseholdMeal(p.Id, p.Nutrition, hour, queue);
        }

        internal bool NeedsExtendedStreetRegister
        {
            get
            {
                if (streetRegister == null) return false;
                for (int i = 0; i < streetRegister.Length; i++)
                {
                    var p = streetRegister[i];
                    if (p != null && (p.Id > 127 || p.SpouseIndex > 127)) return true;
                }
                return false;
            }
        }

        void WriteStreetRegister(BinaryWriter writer)
        {
            int n = streetRegister == null ? 0 : Array.FindAll(streetRegister, p => p != null).Length;
            writer.Write((byte)n);
            if (streetRegister == null) return;
            foreach (var p in streetRegister)
            {
                if (p == null) continue;
                writer.Write((byte)p.Id); writer.Write(p.Name); writer.Write(p.Trade); writer.Write((byte)p.Age); writer.Write(p.Female);
                writer.Write((byte)p.Health); writer.Write((byte)p.Nutrition); writer.Write((byte)p.Satiety); writer.Write((sbyte)p.SpouseIndex);
            }
        }

        void WriteStreetRegisterV7(BinaryWriter writer)
        {
            int n = streetRegister == null ? 0 : Array.FindAll(streetRegister, p => p != null).Length;
            writer.Write((ushort)n);
            if (streetRegister == null) return;
            foreach (var p in streetRegister)
            {
                if (p == null) continue;
                writer.Write((ushort)p.Id); writer.Write(p.Name); writer.Write(p.Trade); writer.Write((byte)p.Age); writer.Write(p.Female);
                writer.Write((byte)p.Health); writer.Write((byte)p.Nutrition); writer.Write((byte)p.Satiety); writer.Write((short)p.SpouseIndex);
            }
        }

        static bool ReadStreetRegister(BinaryReader reader, out StreetPerson[] people)
        {
            people = null;
            int count = reader.ReadByte();
            if (count == 0) return true;
            if (count > TownCrowdPopulation.Capacity) return false;
            people = new StreetPerson[TownCrowdPopulation.Capacity];
            for (int i=0;i<count;i++)
            {
                var p = new StreetPerson { Id = reader.ReadByte(), Name = reader.ReadString(), Trade = reader.ReadString(),
                    Age = reader.ReadByte(), Female = reader.ReadBoolean(), Health = reader.ReadByte(), Nutrition = reader.ReadByte(),
                    Satiety = reader.ReadByte(), SpouseIndex = reader.ReadSByte() };
                int slot = p.Id - MaxCrew;
                if ((uint)slot >= people.Length || people[slot] != null || p.Name.Length > 512 || p.Trade.Length > 128 ||
                    p.Age > 150 || p.Health > 100 || p.Nutrition > 100 || p.Satiety > 100 || p.SpouseIndex == p.Id) return false;
                people[slot] = p;
            }
            foreach (var p in people)
                if (p != null && p.SpouseIndex != -1 && ((uint)(p.SpouseIndex - MaxCrew) >= people.Length ||
                    people[p.SpouseIndex - MaxCrew]?.SpouseIndex != p.Id)) return false;
            return true;
        }

        static bool ReadStreetRegisterV7(BinaryReader reader, out StreetPerson[] people)
        {
            people = null;
            int count = reader.ReadUInt16();
            if (count == 0) return true;
            if (count > TownCrowdPopulation.Capacity) return false;
            people = new StreetPerson[TownCrowdPopulation.Capacity];
            for (int i = 0; i < count; i++)
            {
                var p = new StreetPerson
                {
                    Id = reader.ReadUInt16(), Name = reader.ReadString(), Trade = reader.ReadString(),
                    Age = reader.ReadByte(), Female = reader.ReadBoolean(), Health = reader.ReadByte(), Nutrition = reader.ReadByte(),
                    Satiety = reader.ReadByte(), SpouseIndex = reader.ReadInt16()
                };
                int slot = p.Id - MaxCrew;
                if ((uint)slot >= people.Length || people[slot] != null || p.Name.Length > 512 || p.Trade.Length > 128 ||
                    p.Age > 150 || p.Health > 100 || p.Nutrition > 100 || p.Satiety > 100 || p.SpouseIndex == p.Id) return false;
                people[slot] = p;
            }
            foreach (var p in people)
                if (p != null && p.SpouseIndex != -1 && ((uint)(p.SpouseIndex - MaxCrew) >= people.Length ||
                    people[p.SpouseIndex - MaxCrew]?.SpouseIndex != p.Id)) return false;
            return true;
        }
    }
}
