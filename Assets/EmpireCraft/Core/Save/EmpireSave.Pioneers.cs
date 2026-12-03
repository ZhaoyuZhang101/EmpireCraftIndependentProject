using System;
using System.Collections.Generic;
using System.IO;

namespace EmpireCraft.Core
{
    public static partial class EmpireSave
    {
        // File limits are independent of the current era and recruitment tuning.
        const int MaxSavedPioneerPopulation = 1_000_000;

        static void WritePioneerFrontiers(BinaryWriter writer, EmpireWorld world)
        {
            writer.Write(world.PioneerFrontierMonth);
            writer.Write(world.PioneerFrontiers.Count);
            foreach (var link in world.PioneerFrontiers)
            {
                writer.Write(link.ColonyId);
                writer.Write(link.SourceId);
                writer.Write(link.LastSurveyMonth);
            }
        }

        static void ReadPioneerFrontiers(BinaryReader reader, EmpireWorld world)
        {
            int month = reader.ReadInt32(), count = Count(reader);
            Check(month >= -1 && month <= world.Month && count <= world.Cities.Count, "Invalid pioneer frontier schedule");
            world.PioneerFrontierMonth = month;
            var seen = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                int colony = Id(reader, world.Cities.Count), source = Ref(reader, world.Cities.Count);
                int survey = reader.ReadInt32();
                var city = world.Cities[colony];
                Check(city.PioneerMotherRealmId >= 0 && seen.Add(colony) && source < colony &&
                    survey >= city.FoundedMonth && survey <= world.Month, "Invalid pioneer frontier");
                PioneerFrontier.Start(world, city, source, survey);
            }
        }

        static void WritePioneerTimber(BinaryWriter writer, EmpireWorld world)
        {
            foreach (var city in world.Cities)
            {
                if (city.PioneerMotherRealmId < 0) continue;
                writer.Write(city.PioneerTimberBalance);
                writer.Write(city.PioneerTimberReserve);
            }
            foreach (var party in world.Pioneers) writer.Write(party.Timber);
        }

        static void ReadPioneerTimber(BinaryReader reader, EmpireWorld world)
        {
            foreach (var city in world.Cities)
            {
                if (city.PioneerMotherRealmId < 0) continue;
                int balance = reader.ReadInt32();
                Check(balance >= -1 && balance <= PioneerSettlementSystem.FoundingTimber, "Invalid pioneer site timber");
                city.PioneerTimberBalance = balance;
                city.PioneerTimberReserve = Count(reader);
            }
            foreach (var party in world.Pioneers)
            {
                int timber = reader.ReadInt32();
                Check(timber >= 0 && timber <= PioneerSettlementSystem.FoundingTimber, "Invalid pioneer timber cargo");
                party.Timber = timber;
            }
        }

        static void WritePioneers(BinaryWriter writer, EmpireWorld world)
        {
            foreach (var city in world.Cities) writer.Write(city.PioneerMotherRealmId);
            writer.Write(world.Pioneers.Count);
            foreach (var party in world.Pioneers)
            {
                writer.Write(party.SourceCityId);
                writer.Write(party.RealmId);
                writer.Write(party.DepartureMonth);
                writer.Write(party.TravelMonths);
                writer.Write(party.Route.Length);
                foreach (int tile in party.Route) writer.Write(tile);
                writer.Write(party.Families.Count);
                foreach (var group in party.Families)
                {
                    writer.Write((int)group.size);
                    writer.Write((int)group.social_class);
                    writer.Write(group.culture ?? "");
                    writer.Write(group.species ?? "");
                    writer.Write((int)group.ideology);
                }
            }
        }

        static void ReadPioneers(BinaryReader reader, EmpireWorld world)
        {
            foreach (var city in world.Cities) city.PioneerMotherRealmId = Ref(reader, world.Realms.Count);
            int count = Count(reader);
            Check(count <= world.Cities.Count, "Too many pioneer parties");
            var sources = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                var party = new PioneerExpedition
                {
                    SourceCityId = Id(reader, world.Cities.Count), RealmId = Id(reader, world.Realms.Count),
                    DepartureMonth = reader.ReadInt32(), TravelMonths = reader.ReadInt32()
                };
                int length = Count(reader);
                Check(length >= 2 && length <= 256 && party.DepartureMonth >= 0 && party.DepartureMonth <= world.Month &&
                    party.TravelMonths >= 1 && party.TravelMonths <= 256 && sources.Add(party.SourceCityId), "Invalid pioneer journey");
                party.Route = new int[length];
                for (int step = 0; step < length; step++)
                {
                    int tile = party.Route[step] = Id(reader, world.Map.Count);
                    if (step == 0) Check(tile == world.Cities[party.SourceCityId].Tile, "Invalid pioneer origin");
                    else
                    {
                        int prev = party.Route[step - 1];
                        bool adjacent = false;
                        for (int d = 0; d < 4; d++) adjacent |= world.Map.Neighbor(prev, d) == tile;
                        Check(adjacent && prev != tile, "Broken pioneer route");
                    }
                }
                Check(!world.PioneerDestinations.Contains(party.DestinationTile), "Duplicate pioneer destination");
                int groups = Count(reader);
                Check(groups > 0 && groups <= 4096, "Invalid pioneer cohort count");
                for (int g = 0; g < groups; g++)
                {
                    int people = Count(reader);
                    var group = new PopGroup { size = people, social_class = (SocialClass)reader.ReadInt32(),
                        culture = Text(reader), species = Text(reader), ideology = (PartyIdeology)reader.ReadInt32() };
                    Check(people >= 1 && people <= MaxSavedPioneerPopulation - party.Population &&
                        Enum.IsDefined(typeof(SocialClass), group.social_class) &&
                        Enum.IsDefined(typeof(PartyIdeology), group.ideology), "Invalid pioneer households");
                    party.Population += people;
                    party.Families.Add(group);
                }
                world.AddPioneer(party);
            }
        }
    }
}
