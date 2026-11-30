using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        public TownGuardRole GuardRole { get; private set; }
        public Bounds LocalModelBounds => bodyMesh ? bodyMesh.sharedMesh.bounds : default;

        public void SetGuardRole(TownGuardRole role)
        {
            if (role == GuardRole || !bodyMesh) return;
            if ((byte)role > (byte)TownGuardRole.Artillery) role = TownGuardRole.Civilian;
            IdentityLease next = null;
            Mesh model = civilianMesh;
            if (role != TownGuardRole.Civilian)
            {
                if (AppearanceIndex == 0) model = assets.GuardModel(cultureFamily, role);
                else
                {
                    next = assets.AcquireIdentity(cultureFamily, AppearanceIndex, role);
                    model = next.Mesh;
                }
            }
            bodyMesh.sharedMesh = model;
            assets.ReturnIdentity(dutyLease);
            dutyLease = next;
            GuardRole = role;
            SetMotion(travelSpeed, requestedWork);
        }

        private sealed partial class SharedAssets
        {
            private const int CivilianHandles = 245;
            private byte[] guardBytes;
            private Dictionary<(string, TownGuardRole), GuardKit> guardKits;

            private sealed class GuardKit
            {
                public int Offset, Length;
                public Mesh Mesh;
            }

            public Mesh GuardModel(string family, TownGuardRole role) => BuildGuardModel(family, role, 0, null, default);

            private Mesh BuildGuardModel(string family, TownGuardRole role, int appearance, HairMesh hair, Bounds identityBounds)
            {
                if (guardBytes == null) LoadGuardIndex();
                if (!guardKits.TryGetValue((family, role), out var kit)) kit = guardKits[("Neutral", role)];
                if (appearance == 0 && kit.Mesh) return kit.Mesh;
                using var packed = new MemoryStream(guardBytes, kit.Offset, kit.Length, false);
                using var data = new BinaryReader(new BufferedStream(new DeflateStream(packed, CompressionMode.Decompress), 32768));
                int v = data.ReadInt32(), i = data.ReadInt32();
                Vector3 lower = Read3(data), upper = Read3(data);
                if (appearance != 0) { lower = identityBounds.min; upper = identityBounds.max; }
                var mesh = ReadMesh(data, v, i, lower, upper, family + " · " + role, data.ReadBytes(35),
                    role == TownGuardRole.Cavalry, appearance, hair);
                if (appearance == 0) kit.Mesh = mesh;
                return mesh;
            }

            private void LoadGuardIndex()
            {
                var file = Resources.Load<TextAsset>(ResourcePath + "TownGuardKit");
                if (!file) throw new InvalidOperationException("Missing town guard art.");
                byte[] bytes = file.bytes;
                using var data = new BinaryReader(new MemoryStream(bytes, false));
                if (data.ReadUInt32() != 0x31445247u) throw new InvalidDataException("Unknown town guard art version.");
                int extraHandles = data.ReadInt32(), frames = data.ReadInt32();
                int rows = data.ReadInt32(), kits = data.ReadInt32();
                if (frames != poses.height || poses.width != CivilianHandles * 3)
                    throw new InvalidDataException("Town guard and civilian animation assets differ.");
                var palette = new byte[civilianPalette.Length + checked(rows * 16)];
                civilianPalette.CopyTo(palette, 0);
                data.ReadBytes(rows * 16).CopyTo(palette, civilianPalette.Length);
                int packedSize = data.ReadInt32();
                byte[] additional;
                using (var packed = new MemoryStream(bytes, (int)data.BaseStream.Position, packedSize, false))
                using (var posesReader = new BinaryReader(new DeflateStream(packed, CompressionMode.Decompress)))
                    additional = posesReader.ReadBytes(checked(extraHandles * 3 * frames * 16));
                data.BaseStream.Position += packedSize;
                var records = new Dictionary<(string, TownGuardRole), GuardKit>();
                for (int n = 0; n < kits; n++)
                {
                    string culture = data.ReadString();
                    var role = (TownGuardRole)data.ReadByte();
                    records.Add((culture, role), new GuardKit { Offset = data.ReadInt32(), Length = data.ReadInt32() });
                }

                // The civilian rows stay at their original indices. The actor shader,
                // ink outline and shadow caster can address the seated/horse/cart
                // channels in precisely the same texture and instancing batch.
                byte[] civilian = Resources.Load<TextAsset>(ResourcePath + "Pingmin").bytes;
                int baseStride = poses.width * 16, extraStride = extraHandles * 3 * 16;
                int stride = baseStride + extraStride, offset = civilian.Length - baseStride * frames;
                var atlas = new byte[checked(stride * frames)];
                for (int frame = 0; frame < frames; frame++)
                {
                    Buffer.BlockCopy(civilian, offset + frame * baseStride, atlas, frame * stride, baseStride);
                    Buffer.BlockCopy(additional, frame * extraStride, atlas, frame * stride + baseStride, extraStride);
                }
                var newPoses = Texture((CivilianHandles + extraHandles) * 3, frames, TextureFormat.RGBAFloat, atlas, "Town people and mounts");
                var newRamps = Texture(4, palette.Length / 16, TextureFormat.RGBA32, palette, "Town civilian and duty pigments");
                Material.SetTexture("_HanAtlas", newPoses);
                Material.SetTexture("_HanPalette", newRamps);
                Free(poses);
                Free(ramps);
                poses = newPoses;
                ramps = newRamps;
                guardKits = records;
                guardBytes = bytes;
            }

            private void ReleaseGuardMeshes()
            {
                if (guardKits != null)
                    foreach (var kit in guardKits.Values) if (kit.Mesh) Free(kit.Mesh);
            }
        }
    }
}
