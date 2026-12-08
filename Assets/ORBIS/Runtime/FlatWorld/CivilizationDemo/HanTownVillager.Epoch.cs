using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        EpochLease epochLease;

        internal void SetEpochUniform(EeUnitSpec spec)
        {
            if (spec == null || (epochLease != null && epochLease.Key.Item2 == spec.Id)) return;
            SetNightWatchTorch(false);
            ClearWallPose();
            var next = assets.AcquireEpoch(cultureFamily, spec, AppearanceIndex);
            bodyMesh.sharedMesh = next.Mesh;
            assets.ReturnEpoch(epochLease);
            epochLease = next;
            assets.ReturnIdentity(dutyLease);
            dutyLease = null;
            GuardRole = spec.Line == EeUnitLine.CavalryArmor ? TownGuardRole.Cavalry
                : spec.Line == EeUnitLine.RangedAntiArmor ? TownGuardRole.Archer : TownGuardRole.Infantry;
            SetMotion(travelSpeed, requestedWork);
        }

        sealed class EpochLease
        {
            public (string, EeUnitId, int) Key;
            public Mesh Mesh;
            public int Users;
        }

        private sealed partial class SharedAssets
        {
            byte[] epochWardrobe;
            Dictionary<(string, EeUnitId), (int Offset, int Length)> epochRecords;
            readonly Dictionary<(string, EeUnitId, int), EpochLease> epochMeshes = new Dictionary<(string, EeUnitId, int), EpochLease>();

            void OpenEpochWardrobe()
            {
                var resource = Resources.Load<TextAsset>(ResourcePath + "EpochBattleDress");
                if (!resource) throw new InvalidOperationException("Missing epoch military wardrobe.");
                var bytes = resource.bytes;
                using var reader = new BinaryReader(new MemoryStream(bytes, false));
                if (reader.ReadUInt32() != 0x314B5545u) throw new InvalidDataException("Unknown epoch military wardrobe format.");
                int count = reader.ReadInt32();
                var index = new Dictionary<(string, EeUnitId), (int, int)>(count);
                for (int i = 0; i < count; i++)
                    index.Add((reader.ReadString(), (EeUnitId)reader.ReadByte()), (reader.ReadInt32(), reader.ReadInt32()));
                epochRecords = index;
                epochWardrobe = bytes;
            }

            public EpochLease AcquireEpoch(string family, EeUnitSpec spec, int appearance)
            {
                if (guardBytes == null) LoadGuardIndex();
                if (epochWardrobe == null) OpenEpochWardrobe();
                if (!epochRecords.TryGetValue((family, spec.Id), out var record))
                {
                    family = "Neutral";
                    record = epochRecords[(family, spec.Id)];
                }
                var key = (family, spec.Id, appearance);
                if (!epochMeshes.TryGetValue(key, out var lease))
                {
                    using var packed = new MemoryStream(epochWardrobe, record.Offset, record.Length, false);
                    using var data = new BinaryReader(new BufferedStream(new DeflateStream(packed, CompressionMode.Decompress), 32768));
                    int vertices = data.ReadInt32(), indices = data.ReadInt32();
                    Vector3 lower = Read3(data), upper = Read3(data);
                    HairMesh hair = null;
                    if (appearance != 0)
                    {
                        if (identityBytes == null) LoadIdentities();
                        var outfit = identityOutfits[(family, appearance)];
                        using var style = IdentityData(outfit.HairOffset, outfit.HairSize);
                        hair = new HairMesh(style);
                        lower -= Vector3.one * .12f;
                        upper += Vector3.one * .12f;
                    }
                    var mesh = ReadMesh(data, vertices, indices, lower, upper, $"{family} · {spec.Id} · {appearance}",
                        data.ReadBytes(35), spec.Line == EeUnitLine.CavalryArmor, appearance, hair,
                        spec.Line == EeUnitLine.MeleeInfantry);
                    lease = new EpochLease { Key = key, Mesh = mesh };
                    epochMeshes.Add(key, lease);
                }
                lease.Users++;
                return lease;
            }

            public void ReturnEpoch(EpochLease lease)
            {
                if (lease == null || --lease.Users > 0) return;
                epochMeshes.Remove(lease.Key);
                Free(lease.Mesh);
            }
        }
    }
}
