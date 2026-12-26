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
        private Vector4 lastWallSample, lastImpact;
        private static readonly int impactId = Shader.PropertyToID("_HanImpact");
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
            var clip = assets.EncounterClip(climbing ? "climb" : "atk1");
            ApplyEncounterPose(clip, climbing ? Mathf.Clamp01(phase) : Mathf.Repeat(phase, 1), Vector4.zero);
        }

        // sourceSeconds is the Han character's action clock, including its tempo
        // changes and hitstop. Each actor uploads a block only when its pose changes.
        internal void SetHanCombatPose(string action, float sourceSeconds) =>
            SetHanCombatPose(action, sourceSeconds, 0, 1, Vector2.zero);

        internal void SetHanCombatPose(string action, float sourceSeconds, float recoil, float recoilSide, Vector2 localShudder)
        {
            if (GuardRole != TownGuardRole.Infantry) return;
            if (action == "climb") { SetWallPose(true, sourceSeconds); return; }
            wallPoseBounds ??= assets.AcquireWallPoses(cultureFamily, AppearanceIndex);
            IsClimbingWall = false;
            if (action == "guardBreak") { action = "hurt"; sourceSeconds += .075f; }
            if (action == "parry") action = "guard";
            var clip = assets.EncounterClip(action);
            float phase = Mathf.Max(0, sourceSeconds) / clip.Duration;
            var impact = new Vector4(Mathf.Clamp(recoil, -.60f, 1.20f), recoil != 0 && recoilSide > 0 ? 1 : 0,
                localShudder.x, localShudder.y);
            ApplyEncounterPose(clip, clip.Loop ? Mathf.Repeat(phase, 1) : Mathf.Clamp01(phase), impact);
        }

        private void ApplyEncounterPose(EncounterAnimation clip, float phase, Vector4 impact)
        {
            float t = phase * (clip.Count - 1);
            int index = Mathf.FloorToInt(t);
            int a = clip.First + index, b = clip.First + Mathf.Min(index + 1, clip.Count - 1);
            var sample = new Vector4(assets.FirstWallFrame + a, assets.FirstWallFrame + b, t - index, 0);
            if (lastWallSample == sample && lastImpact.Equals(impact)) return;
            lastWallSample = sample;
            properties.SetVector(PoseId, sample);
            if (!lastImpact.Equals(impact)) properties.SetVector(impactId, impact);
            lastImpact = impact;
            body.SetPropertyBlock(properties);
            // Vertex rows are linearly interpolated by all four passes. The union
            // of adjacent fitted frames contains each intermediate pose as well.
            var bounds = wallPoseBounds[a];
            bounds.Encapsulate(wallPoseBounds[b]);
            if (epochLease != null) bounds.Encapsulate(epochLease.Mesh.bounds);
            if (!impact.Equals(Vector4.zero))
            {
                Vector3 pad = Vector3.Max(assets.RecoilPadding(a), assets.RecoilPadding(b)) * Mathf.Abs(impact.x);
                pad.x += Mathf.Abs(impact.z); pad.z += Mathf.Abs(impact.w);
                bounds.Expand(pad * 2);
            }
            bounds.Expand(.03f);
            body.localBounds = bounds;
        }

        internal void ClearWallPose()
        {
            if (wallPoseBounds == null) return;
            wallPoseBounds = null;
            IsClimbingWall = false;
            lastWallSample = default;
            if (!lastImpact.Equals(Vector4.zero)) properties.SetVector(impactId, Vector4.zero);
            lastImpact = default;
            if (body)
            {
                body.ResetLocalBounds();
                SetPlayback(clip, false);
            }
            assets.ReleaseWallPoses();
        }

        private readonly struct EncounterAnimation
        {
            public readonly int First, Count;
            public readonly float Duration;
            public readonly bool Loop;

            public EncounterAnimation(BinaryReader header, int first)
            {
                First = first;
                Duration = header.ReadSingle();
                Count = header.ReadUInt16();
                Loop = header.ReadBoolean();
                if (Count < 2 || !(Duration > 0)) throw new InvalidDataException("Invalid encounter animation.");
            }
        }

        private sealed partial class SharedAssets
        {
            private Texture2D normalGuardAtlas;
            private int wallUsers;
            private Dictionary<(string, int), Bounds[]> wallBounds;
            private Dictionary<string, EncounterAnimation> encounterClips;
            private Vector3[] recoilPadding;
            public Vector3 RecoilPadding(int frame) => recoilPadding[frame];
            public int FirstWallFrame => guardFrames;
            public EncounterAnimation EncounterClip(string action) =>
                action != null && encounterClips.TryGetValue(action, out var clip) ? clip : encounterClips["idleCombat"];

            public Bounds[] AcquireWallPoses(string family, int look)
            {
                family=EquipmentFamily(family);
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
                if (header.ReadUInt32() != 0x34504557u) throw new InvalidDataException("Unknown wall encounter pose format.");
                int count = header.ReadUInt16(), handles = header.ReadUInt16(), entries = header.ReadUInt16(), frames = 0;
                var clips = new Dictionary<string, EncounterAnimation>(count, StringComparer.Ordinal);
                for (int i = 0; i < count; i++)
                {
                    var name = header.ReadString();
                    var clip = new EncounterAnimation(header, frames);
                    clips.Add(name, clip);
                    frames += clip.Count;
                }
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
                // On infantry frames only handles 0..34, 242..244 and 301..302
                // are used. Put the six source recoil variants in unused columns.
                int combatFrames = clips["climb"].First, impactStride = handles * 6 * 48;
                var pads = new Vector3[combatFrames];
                for (int frame = 0; frame < combatFrames; frame++) pads[frame] = Read3(data);
                var variant = new byte[impactStride];
                const int firstSpan = (242 - 35) * 48;
                for (int frame = 0; frame < combatFrames; frame++)
                {
                    for (int offset = 0; offset < impactStride;)
                    {
                        int read = data.Read(variant, offset, impactStride - offset);
                        if (read == 0) throw new EndOfStreamException();
                        offset += read;
                    }
                    Buffer.BlockCopy(variant, 0, extension, frame * stride + 35 * 48, firstSpan);
                    Buffer.BlockCopy(variant, firstSpan, extension, frame * stride + 245 * 48, impactStride - firstSpan);
                }
                var expanded = BuildGuardAtlas(guardBytes, extension);
                normalGuardAtlas = poses;
                poses = expanded;
                Material.SetTexture("_HanAtlas", expanded);
                encounterClips = clips;
                recoilPadding = pads;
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
                encounterClips = null;
                recoilPadding = null;
            }
        }
    }
}
