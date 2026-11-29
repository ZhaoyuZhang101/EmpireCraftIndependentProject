using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        internal static string CargoLabel(TownCargo cargo)
        {
            var parts = new List<string>(5);
            if (cargo.Wood > 0) parts.Add("木材 " + cargo.Wood);
            if (cargo.Grain > 0) parts.Add("谷物 " + cargo.Grain);
            if (cargo.Fruit > 0) parts.Add("果实 " + cargo.Fruit);
            if (cargo.Meat > 0) parts.Add("肉 " + cargo.Meat);
            if (cargo.Pelts > 0) parts.Add("皮革 " + cargo.Pelts);
            return string.Join("、", parts);
        }

        // The world host stores this payload by real settlement key. Paths and
        // graphics are reconstructed. Standing resources and warehouse stock live
        // in the world's resource ledger; only undelivered cargo belongs here.
        public byte[] CaptureWork()
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(0x31574E54); w.Write(Village); w.Write(observedSun); w.Write(IsNight); w.Write(GameDay);
            w.Write(Completed); w.Write(Lots.Length);
            foreach (var lot in Lots) w.Write(lot.Done);
            w.Write(Beds.Length);
            foreach (var bed in Beds) w.Write(bed.SownDay);
            w.Write(People.Length);
            foreach (var p in People)
            {
                w.Write((byte)p.Task); w.Write(p.Position.x); w.Write(p.Position.y);
                w.Write(p.Facing.x); w.Write(p.Facing.y); w.Write(p.Remaining);
                w.Write(p.Loads); w.Write(p.Visits); w.Write(p.JobCycle); w.Write(p.Destination);
                w.Write(p.Bed); w.Write(p.TreeTile); w.Write(p.TreeSlot); w.Write(p.PreyId);
                w.Write(p.WorkPoint.x); w.Write(p.WorkPoint.y); w.Write(p.WorkingAtSource);
                w.Write(p.Carrying.Wood); w.Write(p.Carrying.Grain); w.Write(p.Carrying.Fruit);
                w.Write(p.Carrying.Meat); w.Write(p.Carrying.Pelts);
            }
            w.Flush(); return stream.ToArray();
        }

        public void RestoreWork(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 16384) return;
            using var stream = new MemoryStream(data, false);
            using var r = new BinaryReader(stream);
            try
            {
                if (r.ReadInt32() != 0x31574E54 || r.ReadBoolean() != Village) return;
                bool hadSun = r.ReadBoolean(), night = r.ReadBoolean();
                double day = r.ReadDouble();
                int completed = r.ReadInt32();
                if (double.IsNaN(day) || double.IsInfinity(day) || completed < 1 || completed > Lots.Length || r.ReadInt32() != Lots.Length) return;
                var progress = new float[Lots.Length];
                for (int i = 0; i < progress.Length; i++)
                {
                    progress[i] = r.ReadSingle();
                    if (!FMath.Finite(progress[i]) || progress[i] < 0 || progress[i] > Lots[i].Work || i < completed && progress[i] < Lots[i].Work) return;
                }
                if (r.ReadInt32() != Beds.Length) return;
                var sowing = new double[Beds.Length];
                for (int i = 0; i < sowing.Length; i++) { sowing[i] = r.ReadDouble(); if (double.IsInfinity(sowing[i])) return; }
                if (r.ReadInt32() != People.Length) return;
                var back = new Resident[People.Length];
                for (int i = 0; i < back.Length; i++)
                {
                    var actor = People[i];
                    var p = new Resident(actor.Name, actor.Trade, actor.Age, i) {
                        Task = (Activity)r.ReadByte(), Position = ReadPoint(r), Facing = ReadPoint(r), Remaining = r.ReadSingle(),
                        Loads = r.ReadInt32(), Visits = r.ReadInt32(), JobCycle = r.ReadInt32(), Destination = r.ReadInt32(),
                        Bed = r.ReadInt32(), TreeTile = r.ReadInt32(), TreeSlot = r.ReadInt32(), PreyId = r.ReadInt32(),
                        WorkPoint = ReadPoint(r), WorkingAtSource = r.ReadBoolean(),
                        Carrying = new TownCargo { Wood = r.ReadInt32(), Grain = r.ReadInt32(), Fruit = r.ReadInt32(),
                            Meat = r.ReadInt32(), Pelts = r.ReadInt32() }
                    };
                    if (p.Task < Activity.Collect || p.Task > Activity.Unload || !ValidPoint(p.Position) || !ValidPoint(p.Facing) ||
                        !ValidPoint(p.WorkPoint) || !FMath.Finite(p.Remaining) || p.Loads < 0 || p.Visits < 0 || p.JobCycle < 0 ||
                        (uint)p.Destination >= Lots.Length || (uint)p.Bed >= Beds.Length || p.Carrying.Wood < 0 ||
                        p.Carrying.Grain < 0 || p.Carrying.Fruit < 0 || p.Carrying.Meat < 0 || p.Carrying.Pelts < 0) return;
                    if (!p.Carrying.IsEmpty && p.Task != Activity.Sleep && p.Task != Activity.GoHome) p.Task = Activity.Unload;
                    back[i] = p;
                }
                if (stream.Position != stream.Length) return;
                for (int i = 0; i < Lots.Length; i++) Lots[i].Done = progress[i];
                for (int i = 0; i < Beds.Length; i++) Beds[i].SownDay = sowing[i];
                for (int i = 0; i < People.Length; i++) People[i] = back[i];
                observedSun = hadSun; IsNight = night; GameDay = day; Completed = completed;
            }
            catch (EndOfStreamException) { }
        }

        static Vector2 ReadPoint(BinaryReader r) => new Vector2(r.ReadSingle(), r.ReadSingle());
        static bool ValidPoint(Vector2 p) => FMath.Finite(p.x) && FMath.Finite(p.y) && Mathf.Abs(p.x) <= GatheringRadius+3 && Mathf.Abs(p.y) <= GatheringRadius+3;
    }
}
