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

        internal void SetEpochUniform(EeUnitSpec spec, bool freeHands=false, bool gunner=false)
        {
            if (spec == null || (epochLease != null && epochLease.Key.Item2 == spec.Id && epochLease.Key.Item4==freeHands && (GuardRole==TownGuardRole.Artillery)==gunner)) return;
            EndLabour();
            SetNightWatchTorch(false);
            ClearWallPose();
            var next = assets.AcquireEpoch(cultureFamily, spec, AppearanceIndex,freeHands);
            bodyMesh.sharedMesh = next.Mesh;
            assets.ReturnEpoch(epochLease);
            epochLease = next;
            assets.ReturnIdentity(dutyLease);
            dutyLease = null;
            GuardRole = gunner ? TownGuardRole.Artillery : spec.Line == EeUnitLine.CavalryArmor ? TownGuardRole.Cavalry
                : spec.Line == EeUnitLine.RangedAntiArmor ? TownGuardRole.Archer : TownGuardRole.Infantry;
            ChangeArms(spec.Id,freeHands);
            if(residentEra>=0)ApplyLifeLook();
            SetMotion(travelSpeed, requestedWork);
        }

        sealed class EpochLease
        {
            public (string, EeUnitId, int, bool) Key;
            public Mesh Mesh;
            public int Users;
        }

        private sealed partial class SharedAssets
        {
            byte[] epochWardrobe;
            Dictionary<(string, EeUnitId), (int Offset, int Length)> epochRecords;
            readonly Dictionary<(string, EeUnitId, int, bool), EpochLease> epochMeshes = new Dictionary<(string, EeUnitId, int, bool), EpochLease>();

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

            public EpochLease AcquireEpoch(string family, EeUnitSpec spec, int appearance,bool freeHands)
            {
                family=EquipmentFamily(family);
                if (guardBytes == null) LoadGuardIndex();
                if (epochWardrobe == null) OpenEpochWardrobe();
                if (!epochRecords.TryGetValue((family, spec.Id), out var record))
                {
                    family = "Neutral";
                    record = epochRecords[(family, spec.Id)];
                }
                var key = (family, spec.Id, appearance,freeHands);
                if (!epochMeshes.TryGetValue(key, out var lease))
                {
                    using var packed = new MemoryStream(epochWardrobe, record.Offset, record.Length, false);
                    using var data = new BinaryReader(new BufferedStream(new DeflateStream(packed, CompressionMode.Decompress), 32768));
                    int vertices = data.ReadInt32(), indices = data.ReadInt32();
                    Vector3 lower = Read3(data), upper = Read3(data);
                    if (appearance!=0 && identityCache==null) LoadIdentities();
                    var mesh=Uniform(family,appearance,data,vertices,indices,lower,upper,
                        spec.Id,spec.Id.ToString(),freeHands);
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
