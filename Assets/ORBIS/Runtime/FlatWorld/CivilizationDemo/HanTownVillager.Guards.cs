using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using EmpireCraft.Core;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        static readonly int LiveryId=Shader.PropertyToID("_HanLivery");
        RtsFieldBattleSim fieldClock;
        internal void SetLivery(Color cloth,RtsFieldBattleSim battle)
        {
            if(!body || properties==null) return;
            properties.SetVector(LiveryId,cloth);
            fieldClock=battle;
            clockStart=battle.Elapsed;
            SetPlayback(clip,false);
        }

        public TownGuardRole GuardRole { get; private set; }
        public Bounds LocalModelBounds => HasWallPose || holdingWatchTorch ? body.localBounds : bodyMesh ? bodyMesh.sharedMesh.bounds : default;

        public void SetGuardRole(TownGuardRole role)
        {
            if ((role == GuardRole && epochLease == null) || !bodyMesh) return;
            if ((byte)role > (byte)TownGuardRole.Artillery) role = TownGuardRole.Civilian;
            EndLabour();
            SetNightWatchTorch(false);
            ClearWallPose();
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
            assets.ReturnEpoch(epochLease);
            epochLease = null;
            assets.ReturnIdentity(dutyLease);
            dutyLease = next;
            GuardRole = role;
            ChangeArms(EeUnitId.CompositeArcher,role!=TownGuardRole.Archer);
            // Leave all civilian tailoring behind on duty, then restore
            // the same pattern when the resident returns to their trade.
            if(residentEra>=0)ApplyLifeLook();
            SetMotion(travelSpeed, requestedWork);
        }

        private sealed partial class SharedAssets
        {
            private const int CivilianHandles = 245;
            private byte[] guardBytes;
            private int guardPoseOffset, guardPoseLength, extraGuardHandles, guardFrames;
            private Dictionary<(string, TownGuardRole), GuardKit> guardKits;

            private sealed class GuardKit
            {
                public int Offset, Length;
                public Mesh Mesh;
            }

            public Mesh GuardModel(string family, TownGuardRole role) => BuildGuardModel(family, role, 0, default);

            private Mesh BuildGuardModel(string family, TownGuardRole role, int appearance, Bounds identityBounds)
            {
                family=EquipmentFamily(family);
                if (guardBytes == null) LoadGuardIndex();
                if (!guardKits.TryGetValue((family, role), out var kit)) kit = guardKits[("Neutral", role)];
                if (appearance == 0 && kit.Mesh) return kit.Mesh;
                using var packed = new MemoryStream(guardBytes, kit.Offset, kit.Length, false);
                using var data = new BinaryReader(new BufferedStream(new DeflateStream(packed, CompressionMode.Decompress), 32768));
                int v = data.ReadInt32(), i = data.ReadInt32();
                Vector3 lower = Read3(data), upper = Read3(data);
                if (appearance != 0) { lower = identityBounds.min; upper = identityBounds.max; }
                var regiment=role switch
                {
                    TownGuardRole.Archer=>EeUnitId.CompositeArcher,
                    TownGuardRole.Cavalry=>EeUnitId.HeavyCataphract,
                    TownGuardRole.Artillery=>EeUnitId.HandCannoneer,
                    _=>EeUnitId.IronSwordsman
                };
                var mesh=Uniform(family,appearance,data,v,i,lower,upper,regiment,role.ToString(),
                    freeHands:role==TownGuardRole.Artillery,carriage:role==TownGuardRole.Artillery);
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
                guardPoseLength = data.ReadInt32();
                guardPoseOffset = (int)data.BaseStream.Position;
                extraGuardHandles = extraHandles;
                guardFrames = frames;
                data.BaseStream.Position += guardPoseLength;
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
                var newPoses = BuildGuardAtlas(bytes, null);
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

            private Texture2D BuildGuardAtlas(byte[] kit, byte[] wallFrames)
            {
                int originalStride = CivilianHandles * 48, extraStride = extraGuardHandles * 48;
                int stride = originalStride + extraStride + 2 * 48;
                using var packed = new MemoryStream(kit, guardPoseOffset, guardPoseLength, false);
                using var reader = new BinaryReader(new DeflateStream(packed, CompressionMode.Decompress));
                byte[] additional = reader.ReadBytes(checked(extraStride * guardFrames));
                byte[] civilian = Resources.Load<TextAsset>(ResourcePath + "Pingmin").bytes;
                int offset = civilian.Length - originalStride * guardFrames;
                var atlas = new byte[checked(stride * guardFrames + (wallFrames?.Length ?? 0))];
                for (int frame = 0; frame < guardFrames; frame++)
                {
                    Buffer.BlockCopy(civilian, offset + frame * originalStride, atlas, frame * stride, originalStride);
                    Buffer.BlockCopy(additional, frame * extraStride, atlas, frame * stride + originalStride, extraStride);
                    int props = frame * stride + originalStride + extraStride;
                    Buffer.BlockCopy(civilian, offset + frame * originalStride + 27 * 48, atlas, props, 48);
                    Buffer.BlockCopy(civilian, offset + frame * originalStride + 32 * 48, atlas, props + 48, 48);
                }
                ResidentPattern.FitMountedGait(atlas,stride,Clips[(int)Motion.Walk].First,Clips[(int)Motion.Work].First,guardFrames);
                FitWorkReach(atlas,stride);
                wallFrames?.CopyTo(atlas, stride * guardFrames);
                return Texture(stride / 16, atlas.Length / stride, TextureFormat.RGBAFloat, atlas,
                    wallFrames == null ? "Town people and mounts" : "Town people, mounts and wall encounters");
            }

            private void ReleaseGuardMeshes()
            {
                if (guardKits != null)
                    foreach (var kit in guardKits.Values) if (kit.Mesh) Free(kit.Mesh);
            }
        }
    }
}
