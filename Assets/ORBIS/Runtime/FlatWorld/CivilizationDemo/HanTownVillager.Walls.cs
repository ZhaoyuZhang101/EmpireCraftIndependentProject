using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        private Bounds[] wallPoseBounds;
        private Vector4 lastWallSample;
        private static readonly int footingId = Shader.PropertyToID("_HanFooting"), northId = Shader.PropertyToID("_HanMapNorth");
        private Vector3 lastFooting, lastNorth;
        internal bool HasWallPose => wallPoseBounds != null;
        internal bool IsClimbingWall { get; private set; }
        internal string CultureFamily => cultureFamily;

        internal void SetMapFooting(Vector3 radial, Vector3 atlasNorth)
        {
            if (radial == lastFooting && atlasNorth == lastNorth) return;
            lastFooting = radial; lastNorth = atlasNorth;
            properties.SetVector(footingId, radial);
            properties.SetVector(northId, atlasNorth);
            body.SetPropertyBlock(properties);
        }

        internal void SetWallPose(bool climbing, float phase)
        {
            if (GuardRole != TownGuardRole.Infantry) return;
            wallPoseBounds ??= assets.AcquireWallPoses(cultureFamily, AppearanceIndex);
            IsClimbingWall = climbing;
            int count = climbing ? assets.ClimbFrames : assets.StrikeFrames;
            int first = climbing ? assets.StrikeFrames : 0;
            float t = climbing ? Mathf.Clamp01(phase) * (count - 1) : Mathf.Repeat(phase, 1) * count;
            int a = Mathf.FloorToInt(t) % count, b = climbing ? Mathf.Min(a + 1, count - 1) : (a + 1) % count;
            var sample = new Vector4(assets.FirstWallFrame + first + a, assets.FirstWallFrame + first + b, t - Mathf.Floor(t), 0);
            if (lastWallSample == sample) return;
            lastWallSample = sample;
            properties.SetVector(PoseId, sample);
            body.SetPropertyBlock(properties);
            // Vertex rows are linearly interpolated by all four passes. The union
            // of adjacent fitted frames contains each intermediate pose as well.
            var bounds = wallPoseBounds[first + a];
            bounds.Encapsulate(wallPoseBounds[first + b]);
            bounds.Expand(.03f);
            body.localBounds = bounds;
        }

        internal void ClearWallPose()
        {
            if (wallPoseBounds == null) return;
            wallPoseBounds = null;
            IsClimbingWall = false;
            lastWallSample = default;
            if (body)
            {
                body.ResetLocalBounds();
                SetPlayback(clip, false);
            }
            assets.ReleaseWallPoses();
        }

        private sealed partial class SharedAssets
        {
            private Texture2D normalGuardAtlas;
            private int wallUsers;
            private Dictionary<(string, int), Bounds[]> wallBounds;
            public int FirstWallFrame => guardFrames;
            public int StrikeFrames { get; private set; }
            public int ClimbFrames { get; private set; }

            public Bounds[] AcquireWallPoses(string family, int look)
            {
                if (wallBounds == null) LoadWallPoses();
                var bounds = wallBounds.TryGetValue((family, look), out var fitted) ? fitted : wallBounds[("Neutral", look)];
                wallUsers++;
                return bounds;
            }

            private void LoadWallPoses()
            {
                if (guardBytes == null) LoadGuardIndex();
                var file = Resources.Load<TextAsset>(ResourcePath + "WallEncounterPoses");
                if (!file) throw new InvalidDataException("Missing wall encounter poses.");
                using var header = new BinaryReader(new MemoryStream(file.bytes, false));
                if (header.ReadUInt32() != 0x32504557u) throw new InvalidDataException("Unknown wall encounter pose format.");
                StrikeFrames = header.ReadUInt16();
                ClimbFrames = header.ReadUInt16();
                int handles = header.ReadUInt16(), entries = header.ReadUInt16(), frames = StrikeFrames + ClimbFrames;
                var ids = new ushort[handles];
                for (int i = 0; i < handles; i++) ids[i] = header.ReadUInt16();
                using var data = new BinaryReader(new BufferedStream(new DeflateStream(header.BaseStream, CompressionMode.Decompress), 32768));
                byte[] compact = data.ReadBytes(checked(frames * handles * 48));
                int stride = (CivilianHandles + extraGuardHandles + 2) * 48;
                var extension = new byte[checked(stride * frames)];
                for (int frame = 0; frame < frames; frame++)
                    for (int i = 0; i < handles; i++)
                        Buffer.BlockCopy(compact, (frame * handles + i) * 48, extension, frame * stride + ids[i] * 48, 48);
                var fits = new Dictionary<(string, int), Bounds[]>(entries);
                for (int i = 0; i < entries; i++)
                {
                    string family = data.ReadString();
                    int look = data.ReadByte();
                    var bounds = new Bounds[frames];
                    for (int f = 0; f < frames; f++) bounds[f].SetMinMax(Read3(data), Read3(data));
                    fits.Add((family, look), bounds);
                }
                var expanded = BuildGuardAtlas(guardBytes, extension);
                normalGuardAtlas = poses;
                poses = expanded;
                Material.SetTexture("_HanAtlas", expanded);
                wallBounds = fits;
            }

            public void ReleaseWallPoses()
            {
                if (--wallUsers != 0) return;
                var expanded = poses;
                poses = normalGuardAtlas;
                normalGuardAtlas = null;
                Material.SetTexture("_HanAtlas", poses);
                Free(expanded);
                wallBounds = null;
            }
        }
    }
}
