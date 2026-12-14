using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        // Just two rigged meshes are resident for a detailed street, with individual
        // clothing pigments, poses and phase offsets delivered in the instance block.
        internal sealed partial class StreetArt : IDisposable
        {
            sealed class Batch
            {
                internal Mesh Mesh;
                internal int Count, Triangles;
                internal readonly Matrix4x4[] Matrices = new Matrix4x4[TownCrowdPopulation.Capacity];
                internal readonly Vector4[] Poses = new Vector4[TownCrowdPopulation.Capacity];
                internal readonly Vector4[] Looks = new Vector4[TownCrowdPopulation.Capacity];
                internal readonly Vector4[] Ids = new Vector4[TownCrowdPopulation.Capacity];
                internal readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
                internal readonly MaterialPropertyBlock Picking = new MaterialPropertyBlock();
            }

            readonly Batch[] batches = { new Batch(), new Batch() };
            readonly Vector4[,] looks = new Vector4[2, 6];
            readonly MaterialPropertyBlock single = new MaterialPropertyBlock();
            readonly CommandBuffer draws = new CommandBuffer { name = "Animated street residents" };
            Camera drawCamera;
            readonly Vector4[] radialValues = new Vector4[TownCrowdPopulation.Capacity], northValues = new Vector4[TownCrowdPopulation.Capacity];
            readonly bool instanced = SystemInfo.supportsInstancing;
            Vector3 lastRadial, lastNorth;
            internal int Submissions { get; private set; }
            internal int Triangles { get; private set; }
            internal int Limit => instanced ? TownCrowdPopulation.Capacity : 18;
#if UNITY_EDITOR
            Material pixelIds;
            internal Material PixelIds
            {
                get => pixelIds;
                set
                {
                    pixelIds = value;
                    foreach (var batch in batches) batch.Properties.Clear();
                    single.Clear(); lastNorth = new Vector3(float.PositiveInfinity, 0, 0);
                }
            }
#endif
            internal static readonly int IdColor = Shader.PropertyToID("_TownReadbackId");
            // 18 x 16 = 288 unique linear readback IDs (supports 240 street crowd + 12 work crew = 252)
            // with 14/15-step channel separation for clean silhouette picking without rounding collisions.
            internal const int ReadbackCols = 18;
            internal static Color32 ReadbackColor(int id) => new Color32(
                (byte)(8 + (id % ReadbackCols) * 14),
                (byte)(12 + (id / ReadbackCols) * 15), 253, 255);

            internal static bool TryDecodeReadbackId(Color32 c, int maxId, int tolerance, out int id)
            {
                id = -1;
                if (Math.Abs(c.b - 253) > tolerance) return false;
                int col = Mathf.RoundToInt((c.r - 8) / 14f);
                int row = Mathf.RoundToInt((c.g - 12) / 15f);
                int candidate = row * ReadbackCols + col;
                if ((uint)col >= ReadbackCols || row < 0 || (uint)candidate >= maxId) return false;
                Color32 expected = ReadbackColor(candidate);
                if (Math.Abs(c.r - expected.r) > tolerance || Math.Abs(c.g - expected.g) > tolerance) return false;
                id = candidate;
                return true;
            }

            internal StreetArt(string family)
            {
                assets ??= new SharedAssets();
                RetainCache();
                try
                {
                    assets.Model(family, 0, false, out _, out _, out string name);
                    string normalized = name == "Han RT" ? "Huaxia" : name;
                    wardrobeFamily=normalized;
                    Load(normalized);
                    for (int style = 0; style < 6; style++)
                    {
                        assets.Model(family, style, false, out _, out var look, out _);
                        looks[0, style] = look;
                        look.y = 0;
                        looks[1, style] = look;
                    }
                }
                catch { Dispose(); throw; }
            }

            void Load(string family)
            {
                var file = Resources.Load<TextAsset>(ResourcePath + "TownCrowdLod");
                if (!file) throw new InvalidDataException("Missing street resident meshes");
                var bytes = file.bytes;
                Resources.UnloadAsset(file);
                using var index = new BinaryReader(new MemoryStream(bytes, false));
                if (index.ReadUInt32() != 0x31445243u) throw new InvalidDataException("Unknown street resident mesh format");
                int count = index.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    string name = index.ReadString();
                    int look = index.ReadByte(), at = index.ReadInt32(), size = index.ReadInt32();
                    if (name != family) continue;
                    var batch = batches[look & 1];
                    using var stream = new MemoryStream(bytes, at, size, false);
                    using var reader = new BinaryReader(new BufferedStream(new DeflateStream(stream, CompressionMode.Decompress), 16384));
                    int vertices = reader.ReadInt32(), indices = reader.ReadInt32();
                    Vector3 V3() => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    Vector4 V4() => new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    var lo = V3(); var hi = V3();
                    var points = new Vector3[vertices]; var normals = new Vector3[vertices];
                    var parts = new Vector4[vertices]; var fabrics = new Vector4[vertices];
                    for (int v = 0; v < vertices; v++)
                    {
                        points[v] = V3(); normals[v] = V3(); parts[v] = V4(); fabrics[v] = V4();
                    }
                    var faces = new int[indices];
                    for (int f = 0; f < indices; f++) faces[f] = reader.ReadUInt16();
                    var mesh = batch.Mesh = new Mesh { name = name + " · street " + look, vertices = points, normals = normals };
                    mesh.SetUVs(0, parts); mesh.SetUVs(1, fabrics);
                    mesh.SetTriangles(faces, 0, false);
                    mesh.bounds = new Bounds((lo + hi) * .5f, hi - lo + Vector3.one * .04f);
                    mesh.UploadMeshData(true);
                    batch.Triangles = indices / 3;
                }
                if (!batches[0].Mesh || !batches[1].Mesh) throw new InvalidDataException("Missing street outfit for " + family);
            }

            internal void Begin()
            {
                BeginStreetPass();
                Submissions = Triangles = 0;
                foreach (var batch in batches) batch.Count = 0;
            }

            /// <summary>Modern metropolis: pedestrians wear contemporary clothing.</summary>
            internal bool Modern;

            internal void Add(TownCrowdResident person, int slot, Matrix4x4 matrix, float clock, LabourCycle job=LabourCycle.None)
            {
                int sex = person.Female ? 1 : 0;
                var batch = DetailBatch(sex,person) ?? batches[sex];
                if (job!=LabourCycle.None)
                    batch=WorkBatch(batch,sex,person);
                if(batch.Count>=batch.Matrices.Length)return;
                int i = batch.Count++;
                if(job!=LabourCycle.None)
                {
                    PoseWork(person,matrix,job,clock);
                    batch.Poses[i]=person.Pose;
                    person.ResetAnimationBlend();
                }
                else
                {
                    var clip = assets.Clips[(int)person.Motion].Playback(1, person.AnimationTime(clock));
                    float sample = clip.x + Mathf.Floor(clip.y * clip.w);
                    batch.Poses[i] = person.BlendPose(sample, clock);
                }
                var look = looks[sex, person.Style];
                // Occupation garment pigment & props, then pack life stage (child proportions) and running lean.
                int row = GarmentRow(person.Profession, person.Style);
                if (row >= 0) look.z = row;
                float hat = ProfessionHat(person.Profession, look.w);
                bool special=person.IsOfficial || person.IsRoyal || person.IsScholar || person.Roaming;
                if (person.Record!=null)
                {
                    // A person keeps skin and beard on migration. Their clothes
                    // follow local tailoring and, when appropriate, their office.
                    if (person.Skin>=0) look.x=person.Skin;
                    if (!person.Female && person.AgeClass==0) look.y=person.Style%3;
                }
                if (special && person.AgeClass==0)
                {
                    hat=0;
                    look.z=person.IsRoyal ? ((person.Roles&EmpireCraft.Core.LifeRole.Ruler)!=0 ? 17 : 14) :
                        person.IsOfficial ? 12 : person.IsScholar ? 16 : 13;
                }
                if (Modern)
                {
                    // Contemporary street wardrobe; carried loads read as shopping bags.
                    look.y = Mathf.Repeat(look.y, 10f) + ModernOutfitFor(person.Profession, (person.Record?.Id ?? slot) * 31 + person.Style) * 10f;
                    hat = 0f;
                }
                if (person.HasBasket && hat < 2f) hat += 2f;
                look.w = PackLookW(hat, person.AgeClass, person.Running);
                batch.Looks[i] = look;
                batch.Matrices[i] = matrix;
                batch.Ids[i] = (Color)ReadbackColor(slot);
                if (special && detailed && person.AgeClass==0 && GearQueue!=null && job is LabourCycle.None or LabourCycle.Converse)
                    Dress(person,matrix,sex+2*(person.Style%3),job==LabourCycle.Converse);
            }

            internal void Draw(Camera camera, int layer, Vector3 radial, Vector3 north)
            {
                Material material = assets.Material;
                if (drawCamera != camera)
                {
                    if (drawCamera) drawCamera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, draws);
                    drawCamera = camera;
                    drawCamera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, draws);
                }
                draws.Clear();
                if ((camera.cullingMask & (1 << layer)) == 0) return;
                if (instanced && (radial != lastRadial || north != lastNorth))
                {
                    Array.Fill(radialValues, (Vector4)radial); Array.Fill(northValues, (Vector4)north);
                    foreach (var batch in batches)
                    {
                        batch.Properties.SetVectorArray(footingId, radialValues);
                        batch.Properties.SetVectorArray(northId, northValues);
                    }
                    lastRadial = radial; lastNorth = north;
                }
#if UNITY_EDITOR
                if (PixelIds) material = PixelIds;
#endif
                foreach (var batch in batches)
                {
                    if (batch.Count == 0) continue;
                    Triangles += batch.Triangles * batch.Count;
                    if (instanced)
                    {
                        var block = batch.Properties;
                        block.SetVectorArray(PoseId, batch.Poses); block.SetVectorArray(LookId, batch.Looks);
#if UNITY_EDITOR
                        if (PixelIds) block.SetVectorArray(IdColor, batch.Ids);
#endif
                        // HanPixel: pass 0 is the ink shell, pass 1 the body drawn over it (a picking material has one pass).
                        if (material == assets.Material)
                            draws.DrawMeshInstanced(batch.Mesh, 0, material, 0, batch.Matrices, batch.Count, block);
                        draws.DrawMeshInstanced(batch.Mesh, 0, material, material == assets.Material ? 1 : 0, batch.Matrices, batch.Count, block);
                        Submissions += material == assets.Material ? 2 : 1;
                    }
                    else
                    {
                        single.SetVector(footingId, radial); single.SetVector(northId, north);
                        for (int i = 0; i < batch.Count; i++)
                        {
                            single.SetVector(PoseId, batch.Poses[i]); single.SetVector(LookId, batch.Looks[i]);
#if UNITY_EDITOR
                            if (PixelIds) single.SetVector(IdColor, batch.Ids[i]);
#endif
                            if (material == assets.Material) draws.DrawMesh(batch.Mesh, batch.Matrices[i], material, 0, 0, single);
                            draws.DrawMesh(batch.Mesh, batch.Matrices[i], material, 0, material == assets.Material ? 1 : 0, single);
                        }
                        Submissions += batch.Count * (material == assets.Material ? 2 : 1);
                    }
                }
            }

            internal void AppendPicking(CommandBuffer command, Material idMaterial)
            {
                foreach (var batch in batches)
                {
                    if (batch.Count == 0) continue;
                    var props = batch.Picking;
                    if (instanced)
                    {
                        props.SetVectorArray(PoseId, batch.Poses);
                        props.SetVectorArray(LookId, batch.Looks);
                        props.SetVectorArray(IdColor, batch.Ids);
                        command.DrawMeshInstanced(batch.Mesh, 0, idMaterial, 0, batch.Matrices, batch.Count, props);
                    }
                    else for (int i = 0; i < batch.Count; i++)
                    {
                        props.SetVector(PoseId, batch.Poses[i]); props.SetVector(LookId, batch.Looks[i]);
                        props.SetVector(IdColor, batch.Ids[i]);
                        command.DrawMesh(batch.Mesh, batch.Matrices[i], idMaterial, 0, 0, props);
                    }
                }
            }

            public void Dispose()
            {
                if (drawCamera) drawCamera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, draws);
                draws.Release();
                ReleaseStreetPass();
                foreach (var batch in batches)
                    if (batch.Mesh) UnityEngine.Object.Destroy(batch.Mesh);
                ReleaseCache();
            }
        }
    }
}
