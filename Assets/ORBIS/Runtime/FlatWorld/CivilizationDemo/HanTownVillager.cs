using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>A posed Han RT commoner. The returned root faces +Z and stands at ground level.</summary>
    [DisallowMultipleComponent]
    public sealed class HanTownVillager : MonoBehaviour
    {
        private const string ResourcePath = "ORBIS/CivilizationDemo/Han/";
        private const float TransitionSeconds = .16f;
        private static readonly int PoseId = Shader.PropertyToID("_HanPose");
        private static readonly int LookId = Shader.PropertyToID("_HanLook");
        private static SharedAssets assets;
        private static int owners;
        internal static Material SharedMaterial => assets?.Material;

        private enum Motion { Idle, Walk, Work }
        private MeshRenderer body;
        private MaterialPropertyBlock properties;
        private Motion motion, previous;
        private float transition, travelSpeed, phase, walkTime;
        private Vector4 lastPose;

        public static HanTownVillager Create(Transform parent, int variant)
        {
            if (assets == null) assets = new SharedAssets();
            var root = new GameObject("Han RT · 平民");
            root.transform.SetParent(parent, false);
            if (parent) root.layer = parent.gameObject.layer;
            var actor = root.AddComponent<HanTownVillager>();
            actor.body = root.AddComponent<MeshRenderer>();
            root.AddComponent<MeshFilter>().sharedMesh = assets.Mesh;
            actor.body.sharedMaterial = assets.Material;
            actor.body.shadowCastingMode = ShadowCastingMode.On;
            actor.body.receiveShadows = false;
            actor.body.lightProbeUsage = LightProbeUsage.Off;
            actor.body.reflectionProbeUsage = ReflectionProbeUsage.Off;
            actor.properties = new MaterialPropertyBlock();
            uint seed = unchecked((uint)variant * 2654435761u);
            actor.phase = ((seed >> 8) & 65535u) / 65536f * 4f;
            actor.walkTime = actor.phase;
            // The default look is the original hemp and straw costume. Other villagers
            // use the source's complexion and fabric ramps, topknot and beard options.
            int style = (int)((uint)variant % 6u);
            float shirt = style == 2 ? 8f : style == 4 ? 7f : 6f;
            float hat = style == 2 || style == 5 ? 0f : 1f;
            actor.properties.SetVector(LookId, new Vector4((style + 2) % 5, style % 3, shirt, hat));
            actor.transition = TransitionSeconds;
            actor.lastPose = Vector4.negativeInfinity;
            owners++;
            actor.UpdatePose(0);
            return actor;
        }

        public void SetMotion(float walking01, bool working)
        {
            travelSpeed = Mathf.Clamp01(walking01);
            Motion next = travelSpeed > .04f ? Motion.Walk : working ? Motion.Work : Motion.Idle;
            if (next == motion) return;
            previous = motion;
            motion = next;
            transition = 0f;
        }

        private void LateUpdate()
        {
            if (properties != null) UpdatePose(Time.deltaTime);
        }

        private void UpdatePose(float dt)
        {
            transition = Mathf.Min(TransitionSeconds, transition + dt);
            walkTime += dt * Mathf.Lerp(.25f, 1f, travelSpeed);
            float worldTime = Time.time + phase;
            int current = Frame(motion, worldTime);
            int from = transition < TransitionSeconds ? Frame(previous, worldTime) : current;
            var pose = new Vector4(from, current, Mathf.SmoothStep(0f, 1f, transition / TransitionSeconds), 0f);
            if (pose == lastPose) return;
            properties.SetVector(PoseId, pose);
            body.SetPropertyBlock(properties);
            lastPose = pose;
        }

        private int Frame(Motion state, float worldTime)
        {
            return assets.Clips[(int)state].Frame(state == Motion.Walk ? walkTime : worldTime);
        }

        private void OnDestroy()
        {
            if (properties == null || --owners != 0) return;
            assets.Release();
            assets = null;
        }

        private readonly struct Clip
        {
            private readonly int first, count;
            private readonly float duration;

            public Clip(BinaryReader data)
            {
                first = data.ReadInt32();
                count = data.ReadInt32();
                duration = data.ReadSingle();
            }

            public int Frame(float time)
            {
                return first + Mathf.Min(count - 1, (int)(Mathf.Repeat(time, duration) * count / duration));
            }
        }

        // The head, clothes, outlines and all poses share one mesh and material across
        // the town. Each pose atlas entry is a 3x4 transform from the baked rest pose.
        private sealed class SharedAssets
        {
            public readonly Mesh Mesh;
            public readonly Material Material;
            public readonly Clip[] Clips;
            private readonly Texture2D ramps, poses;

            public SharedAssets()
            {
                var source = Resources.Load<TextAsset>(ResourcePath + "Pingmin");
                var shader = Resources.Load<Shader>(ResourcePath + "HanPixel");
                if (!source || !shader) throw new InvalidOperationException("Missing Han RT civilian resources.");
                using var data = new BinaryReader(new MemoryStream(source.bytes, false));
                if (data.ReadUInt32() != 0x31564e48u) throw new InvalidDataException("Unknown Han RT mesh version.");
                int vertices = data.ReadInt32(), indices = data.ReadInt32(), controls = data.ReadInt32();
                int frames = data.ReadInt32(), paletteRows = data.ReadInt32(), clipCount = data.ReadInt32();
                Vector3 lower = Read3(data), upper = Read3(data);
                Clips = new Clip[clipCount];
                for (int i = 0; i < clipCount; i++) Clips[i] = new Clip(data);
                // The shader applies palette accents in authored sRGB before writing scene-linear radiance.
                ramps = ReadTexture(data, 4, paletteRows, TextureFormat.RGBA32, 4, true, "Han RT palette");
                var points = new Vector3[vertices];
                var normals = new Vector3[vertices];
                var parts = new List<Vector4>(vertices);
                var garment = new List<Vector4>(vertices);
                for (int i = 0; i < vertices; i++)
                {
                    points[i] = Read3(data);
                    normals[i] = Read3(data);
                    parts.Add(Read4(data));
                    garment.Add(Read4(data));
                }
                var faces = new int[indices];
                for (int i = 0; i < indices; i++) faces[i] = data.ReadUInt16();
                poses = ReadTexture(data, controls * 3, frames, TextureFormat.RGBAFloat, 16, true, "Han RT pose atlas");
                Mesh = new Mesh { name = "Han RT · Pingmin", vertices = points, normals = normals };
                Mesh.SetUVs(0, parts);
                Mesh.SetUVs(1, garment);
                Mesh.SetTriangles(faces, 0, false);
                Mesh.bounds = new Bounds((lower + upper) * .5f, upper - lower + Vector3.one * .04f);
                Mesh.UploadMeshData(true);
                Material = new Material(shader) { name = "Han RT · 四阶像素", enableInstancing = true };
                Material.SetTexture("_HanAtlas", poses);
                Material.SetTexture("_HanPalette", ramps);
                TownArchitecture.ApplyMapLighting(Material);
            }

            private static Vector3 Read3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            private static Vector4 Read4(BinaryReader r) => new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

            private static Texture2D ReadTexture(BinaryReader r, int width, int height, TextureFormat format,
                int bytesPerPixel, bool linear, string name)
            {
                var bytes = r.ReadBytes(checked(width * height * bytesPerPixel));
                var texture = new Texture2D(width, height, format, false, linear)
                {
                    name = name,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point,
                    anisoLevel = 0
                };
                texture.LoadRawTextureData(bytes);
                texture.Apply(false, true);
                return texture;
            }

            public void Release()
            {
                foreach (UnityEngine.Object item in new UnityEngine.Object[] { Mesh, Material, poses, ramps })
                {
                    if (Application.isPlaying) Destroy(item);
                    else DestroyImmediate(item);
                }
            }
        }
    }
}
