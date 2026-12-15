using System;
using System.IO;

namespace EmpireCraft.Core
{
    public static partial class EmpireSave
    {
        // Stock in a warehouse goes in world.orbis. Cargo already checked out to a party,
        // the owner who funded it and which leg has settled travel with that party in core.ecs.
        static void WriteOverland(BinaryWriter b, EmpireWorld world)
        {
            b.Write(world.OverlandDispatches.Count);
            foreach (var d in world.OverlandDispatches)
            {
                b.Write(d.Id); b.Write((byte)d.Kind); b.Write((byte)d.Phase);
                b.Write(d.UsesWagon); b.Write(d.ForwardOnLink);
                b.Write(d.FromSiteKey); b.Write(d.ToSiteKey);
                b.Write(d.FromStockCityId); b.Write(d.ToStockCityId);
                b.Write(d.FromCityId); b.Write(d.ToCityId); b.Write(d.CargoRealmId);
                b.Write(d.FromName ?? ""); b.Write(d.ToName ?? ""); b.Write(d.RealmName ?? "");
                b.Write(d.CultureFamily ?? ""); b.Write(d.LeaderName ?? ""); b.Write(d.DemandReason ?? "");
                b.Write(d.PartySize); b.Write(d.MigrantsCount);
                WriteCargo(b, d.OutboundCargo); WriteCargo(b, d.ReturnCargo);
                b.Write((byte)d.DesiredBuyType); b.Write(d.DesiredBuyAmount);
                b.Write(d.Progress); b.Write(d.TravelDurationSeconds); b.Write(d.RoadSpeedMultiplier);
                // All active parties are either outbound (neither stop settled) or on the return trip
                // (the destination alone settled). Finished parties are removed before saving.
            }
        }

        static void ReadOverland(BinaryReader b, EmpireWorld world)
        {
            long previous = 0;
            int count = Count(b);
            for (int i = 0; i < count; i++)
            {
                var d = new OverlandDispatch
                {
                    Id = b.ReadInt64(), Kind = (OverlandDispatchKind)b.ReadByte(), Phase = (OverlandPhase)b.ReadByte(),
                    UsesWagon = b.ReadBoolean(), ForwardOnLink = b.ReadBoolean(),
                    FromSiteKey = b.ReadInt32(), ToSiteKey = b.ReadInt32(),
                    FromStockCityId = b.ReadInt32(), ToStockCityId = b.ReadInt32(),
                    FromCityId = Ref(b, world.Cities.Count), ToCityId = Ref(b, world.Cities.Count), CargoRealmId = Ref(b, world.Realms.Count),
                    FromName = Text(b), ToName = Text(b), RealmName = Text(b), CultureFamily = Text(b), LeaderName = Text(b),
                    DemandReason = b.ReadString(), PartySize = Count(b), MigrantsCount = Count(b),
                    OutboundCargo = ReadCargo(b), ReturnCargo = ReadCargo(b),
                    DesiredBuyType = (OverlandCargoType)b.ReadByte(), DesiredBuyAmount = Count(b),
                    Progress = b.ReadSingle(), TravelDurationSeconds = b.ReadSingle(), RoadSpeedMultiplier = b.ReadSingle()
                };
                Check(d.Id > previous && d.Id < world.NextRecordId && d.FromSiteKey != d.ToSiteKey &&
                    d.FromStockCityId >= 0 && d.ToStockCityId >= 0 && d.DemandReason.Length <= 4096 &&
                    d.Kind <= OverlandDispatchKind.ReconstructionAid && d.Phase <= OverlandPhase.Returning &&
                    d.DesiredBuyType <= OverlandCargoType.Iron && d.Progress >= 0 && d.Progress <= 1 &&
                    d.TravelDurationSeconds > 0 && !float.IsInfinity(d.TravelDurationSeconds) &&
                    d.RoadSpeedMultiplier > 0 && !float.IsInfinity(d.RoadSpeedMultiplier), "Invalid overland dispatch");
                d.DestinationSettled = d.Phase == OverlandPhase.Returning;
                Check(d.DestinationSettled ? d.OutboundCargo.IsEmpty : d.ReturnCargo.IsEmpty, "Invalid cargo for the saved travel leg");
                if(d.Kind==OverlandDispatchKind.ReconstructionAid)
                    Check(OverlandEconomyDirector.ValidReliefRecord(d,world.Cities.Count),"Invalid reconstruction relief manifest");
                previous = d.Id;
                world.OverlandDispatches.Add(d);
            }
        }

        static void WriteCargo(BinaryWriter b, OverlandCargoBundle cargo)
        {
            for (int i = 1; i <= (int)OverlandCargoType.Iron; i++) b.Write(cargo.Get((OverlandCargoType)i));
        }

        static OverlandCargoBundle ReadCargo(BinaryReader b)
        {
            OverlandCargoBundle cargo = default;
            for (int i = 1; i <= (int)OverlandCargoType.Iron; i++)
            {
                int amount = b.ReadInt32();
                Check(amount >= 0, "Negative overland cargo");
                cargo.Add((OverlandCargoType)i, amount);
            }
            return cargo;
        }
    }
}
