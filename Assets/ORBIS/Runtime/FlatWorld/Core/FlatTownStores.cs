using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Orbis.Flat
{
    // Optional, checksum-protected payload in the existing world file. The old terrain
    // baseline is encoded independently, including for procedural and edited Earth maps.
    internal static partial class FlatTownStores
    {
        internal const int MaxBytes = 128 * 1024 * 1024;
        const int MaxWorkBytes = 65536;

        internal static byte[] Capture(WorldData w)
        {
            if (w.PendingTownStores != null) return w.PendingTownStores;
            FlatHarvestResources.TryGetExisting(w, out var state);
            int affected = 0;
            if (state != null)
                for (int i = 0; i < w.Count; i++)
                    if (state.StandingWood[i] < state.MaxWood[i]) affected++;
            bool gathering = state != null && (state.GatheringShifts.Count > 0 || state.FishingFleets.Count > 0 ||
                state.GatheringTrips.Count > 0 || state.GatheringFarms.Count > 0 || state.LastGatherDay>=0 ||
                HasNewStock(state.Camp) || state.Realms.Values.Any(HasNewStock) || state.Cities.Values.Any(HasNewStock));
            bool inventory = state != null && (gathering || affected != 0 || state.LastSettledCoreMonth >= 0
                || HasStock(state.Camp) || state.Realms.Values.Any(HasStock) || state.Cities.Values.Any(HasStock));
            bool trees = FlatPhysicalTrees.HasChanges(w);
            var stones=FlatPhysicalTrees.CollectedStones(w);
            if (stones.Length==0 && !inventory && !trees && w.TownWork.Count == 0 && w.HabitatSurveyDay.Count == 0) return null;
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            // The rock trailer is absent from unmodified town saves.
            writer.Write((byte)((gathering ? 2 : inventory ? 1 : 0) | (stones.Length>0?4:0)));
            if (inventory)
            {
                writer.Write(state.LastSettledCoreMonth);
                writer.Write(state.NextSpawnedActorId);
                WriteStock(writer, state.Camp, gathering);
                WriteStocks(writer, state.Realms, gathering);
                WriteStocks(writer, state.Cities, gathering);
                writer.Write(affected);
                for (int i = 0; i < w.Count; i++)
                {
                    if (state.StandingWood[i] >= state.MaxWood[i]) continue;
                    writer.Write(i); writer.Write(state.MaxWood[i]); writer.Write(state.StandingWood[i]); writer.Write(state.BaseCanopy[i]);
                }
            }
            if (gathering) WriteGathering(writer,state);
            writer.Write(trees);
            if (trees) FlatPhysicalTrees.Write(writer, w);
            writer.Write(w.TownWork.Count);
            foreach (var key in w.TownWork.Keys.OrderBy(k => k))
            {
                var bytes = w.TownWork[key];
                Require(bytes != null && bytes.Length > 0 && bytes.Length <= MaxWorkBytes, "Invalid town work record");
                writer.Write(key); writer.Write(bytes.Length); writer.Write(bytes);
            }
            writer.Write(w.HabitatSurveyDay.Count);
            foreach (int key in w.HabitatSurveyDay.Keys.OrderBy(k => k))
            {
                writer.Write(key); writer.Write(w.HabitatSurveyDay[key]);
            }
            if(stones.Length>0)
            {
                writer.Write(stones.Length);
                foreach(int key in stones)writer.Write(key);
            }
            writer.Flush();
            Require(stream.Length <= MaxBytes, "Town save exceeds size limit");
            return stream.ToArray();
        }

        static bool HasNewStock(HarvestStockpile s) => s.Fish!=0 || s.Stone!=0 || s.Gold!=0 || s.Iron!=0;

        static bool HasStock(HarvestStockpile s) => HasNewStock(s) || s.Wood != 0 || s.Meat != 0 || s.Pelts != 0 || s.Grain != 0
            || s.Fruit != 0 || s.LastMonthWood != 0 || s.LastMonthMeat != 0 || s.TotalWoodHarvested != 0 || s.TotalMeatHunted != 0;

        static void WriteStock(BinaryWriter b, HarvestStockpile s, bool gathering)
        {
            b.Write(s.Wood); b.Write(s.Meat); b.Write(s.Pelts); b.Write(s.Grain); b.Write(s.Fruit);
            b.Write(s.LastMonthWood); b.Write(s.LastMonthMeat); b.Write(s.TotalWoodHarvested); b.Write(s.TotalMeatHunted);
            if (gathering) { b.Write(s.Fish); b.Write(s.Stone); b.Write(s.Gold); b.Write(s.Iron); }
        }

        static void WriteStocks(BinaryWriter b, Dictionary<int,HarvestStockpile> stocks, bool gathering)
        {
            b.Write(stocks.Values.Count(HasStock));
            foreach (var key in stocks.Keys.OrderBy(k => k))
            {
                if (!HasStock(stocks[key])) continue;
                b.Write(key); WriteStock(b, stocks[key], gathering);
            }
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }

        static int Amount(BinaryReader b, int max = int.MaxValue)
        {
            int value = b.ReadInt32();
            Require(value >= 0 && value <= max, "Invalid inventory count");
            return value;
        }

        static void ReadStock(BinaryReader b, HarvestStockpile s, bool gathering)
        {
            s.Wood = Amount(b); s.Meat = Amount(b); s.Pelts = Amount(b); s.Grain = Amount(b); s.Fruit = Amount(b);
            s.LastMonthWood = Amount(b); s.LastMonthMeat = Amount(b);
            s.TotalWoodHarvested = b.ReadInt64(); s.TotalMeatHunted = b.ReadInt64();
            if (gathering) { s.Fish=Amount(b); s.Stone=Amount(b); s.Gold=Amount(b); s.Iron=Amount(b); }
            Require(s.TotalWoodHarvested >= 0 && s.TotalMeatHunted >= 0, "Invalid stock totals");
        }

        static void ReadStocks(BinaryReader b, Dictionary<int,HarvestStockpile> stocks, int max, bool gathering)
        {
            int count = Amount(b, max);
            for (int i = 0; i < count; i++)
            {
                int id = Amount(b);
                var stock = new HarvestStockpile(); ReadStock(b, stock, gathering);
                Require(stocks.TryAdd(id, stock), "Duplicate stock owner");
            }
        }

        internal static void Copy(WorldData source, WorldData destination)
        {
            destination.PendingTownStores = Capture(source);
            if (destination.Facts != null) Restore(destination);
        }

        internal static void Restore(WorldData w)
        {
            byte[] data = w.PendingTownStores;
            if (data == null || w.Facts == null) return;
            using var stream = new MemoryStream(data, false);
            using var reader = new BinaryReader(stream);
            byte schema=reader.ReadByte();
            bool stones=(schema&4)!=0;
            schema=(byte)(schema&~4);
            Require(schema<=2,"Unknown town stock schema");
            bool gathering=schema==2;
            if (schema!=0)
            {
                var state = FlatHarvestResources.Of(w);
                state.LastSettledCoreMonth = reader.ReadInt32();
                int nextId = reader.ReadInt32();
                Require(state.LastSettledCoreMonth >= -1 && nextId >= 10000, "Invalid ecology clock or wildlife sequence");
                state.NextSpawnedActorId = Math.Max(nextId, state.NextSpawnedActorId);
                ReadStock(reader, state.Camp, gathering);
                ReadStocks(reader, state.Realms, w.Count, gathering); ReadStocks(reader, state.Cities, w.Count * 2, gathering);
                int previous = -1;
                for (int k = 0, count = Amount(reader, w.Count); k < count; k++)
                {
                    int tile = Amount(reader, w.Count - 1);
                    int max = reader.ReadUInt16(), wood = reader.ReadUInt16(); float canopy = reader.ReadSingle();
                    Require(tile > previous && max > 0 && wood < max && canopy >= 0 && canopy <= 1, "Invalid standing timber");
                    previous = tile;
                    if (FlatTerrainAnalysis.AreaWater(w.Water[tile])) continue;
                    state.MaxWood[tile] = (ushort)max; state.StandingWood[tile] = (ushort)wood;
                    state.BaseCanopy[tile] = canopy; FlatHarvestResources.SyncTileCanopyVisual(w, state, tile);
                }
            }
            if (gathering) ReadGathering(reader,w,FlatHarvestResources.Of(w));
            if (reader.ReadBoolean()) FlatPhysicalTrees.Read(reader, w);
            for (int i = 0, count = Amount(reader, w.Count * 2); i < count; i++)
            {
                int key = reader.ReadInt32(), length = Amount(reader, MaxWorkBytes);
                var work = reader.ReadBytes(length);
                Require(length > 0 && length == work.Length && w.TownWork.TryAdd(key, work), "Invalid or repeated town work");
            }
            for (int i = 0, count = Amount(reader, w.Count * 2); i < count; i++)
            {
                int key = reader.ReadInt32(), day = Amount(reader);
                Require(w.HabitatSurveyDay.TryAdd(key, day), "Duplicate habitat survey");
            }
            if(stones)FlatPhysicalTrees.RestoreStones(w,reader);
            Require(stream.Position == stream.Length, "Unexpected town data");
            w.PendingTownStores = null;
        }
    }
}
