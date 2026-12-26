using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        private sealed class IdentityLease
        {
            public (string, int, TownGuardRole) Key;
            public Mesh Mesh;
            public int Users;
            public LinkedListNode<IdentityLease> IdleNode;
        }

        private sealed partial class SharedAssets
        {
            // A street view owns at most twelve residents. Keep two former crews'
            // unused meshes warm; active civilian and uniform meshes always remain live.
            const int SpareIdentityMeshes = 24;
            TextAsset identityFile;
            byte[] identitySlice;
            private float[] shapeHeights;
            private Vector3[][] bodyShapes;
            private Dictionary<(string, int), IdentityOutfit> identityOutfits;
            private Dictionary<(string, int, TownGuardRole), IdentityLease> identityCache;
            private LinkedList<IdentityLease> unusedIdentities;

            private sealed class IdentityOutfit
            {
                public int ClothingOffset, ClothingSize, HairOffset, HairSize;
                public readonly Bounds[] UniformBounds = new Bounds[4];
            }

            private sealed class HairMesh
            {
                public readonly Vertex[] Points;
                public readonly ushort[] Faces;
                public HairMesh(BinaryReader data)
                {
                    Points = new Vertex[data.ReadInt32()];
                    Faces = new ushort[data.ReadInt32()];
                    for (int i = 0; i < Points.Length; i++) Points[i] = new Vertex(data);
                    for (int i = 0; i < Faces.Length; i++) Faces[i] = data.ReadUInt16();
                }
            }

            // A distant crowd needs the six tailoring curves to align hands
            // and headwear, without copying all the detailed costumes.
            internal void PrepareShapes()
            {
                if(bodyShapes!=null)return;
                var file=Resources.Load<TextAsset>(ResourcePath+"ResidentIdentities");
                if(!file)throw new InvalidOperationException("Missing town resident identity wardrobe.");
                try
                {
                    var source=file.GetData<byte>();
                    byte[] header=new byte[12];
                    Unity.Collections.NativeArray<byte>.Copy(source,header,header.Length);
                    int bands=BitConverter.ToInt32(header,8);
                    int length=checked(12+bands*(1+6*3)*sizeof(float));
                    if(bands<2 || length>source.Length)throw new InvalidDataException("Invalid tailoring curve.");
                    byte[] curves=new byte[length];
                    Unity.Collections.NativeArray<byte>.Copy(source,curves,length);
                    using var reader=new BinaryReader(new MemoryStream(curves,false));
                    ReadShapes(reader);
                }
                finally { Resources.UnloadAsset(file); }
            }

            int ReadShapes(BinaryReader reader)
            {
                if (reader.ReadUInt32() != 0x31504952u) throw new InvalidDataException("Unknown resident identity format.");
                int count = reader.ReadInt32(), bands = reader.ReadInt32();
                shapeHeights = new float[bands];
                for (int i = 0; i < bands; i++) shapeHeights[i] = reader.ReadSingle();
                bodyShapes = new Vector3[6][];
                for (int look = 0; look < bodyShapes.Length; look++)
                {
                    var curve = bodyShapes[look] = new Vector3[bands];
                    for (int i = 0; i < bands; i++) curve[i] = Read3(reader);
                }
                return count;
            }

            TextAsset IdentityFile()
            {
                if(!identityFile)identityFile=Resources.Load<TextAsset>(ResourcePath+"ResidentIdentities");
                if(!identityFile)throw new InvalidOperationException("Missing town resident identity wardrobe.");
                return identityFile;
            }

            private void LoadIdentities()
            {
                // The variable-length directory is only 18 KiB in the
                // current wardrobe. Keep the native source, without also
                // retaining a managed copy of every family's geometry.
                using var timing=loadDirectory.Auto();
                var source=IdentityFile().GetData<byte>();
                int window=Math.Min(32768,source.Length);
                for(;;)
                {
                    var header=new byte[window];
                    Unity.Collections.NativeArray<byte>.Copy(source,header,window);
                    try
                    {
                        using var reader=new BinaryReader(new MemoryStream(header,false));
                        ReadIdentities(reader);
                        return;
                    }
                    catch(EndOfStreamException) when(window<source.Length)
                    {
                        window=Math.Min(source.Length,window*2);
                    }
                }
            }

            void ReadIdentities(BinaryReader reader)
            {
                int count=ReadShapes(reader);
                var records = new Dictionary<(string, int), IdentityOutfit>(count);
                for (int i = 0; i < count; i++)
                {
                    string family = reader.ReadString();
                    int look = reader.ReadByte();
                    var outfit = new IdentityOutfit { ClothingOffset = reader.ReadInt32(), ClothingSize = reader.ReadInt32(),
                        HairOffset = reader.ReadInt32(), HairSize = reader.ReadInt32() };
                    for (int arm = 0; arm < outfit.UniformBounds.Length; arm++)
                    {
                        var lower = Read3(reader);
                        var upper = Read3(reader);
                        outfit.UniformBounds[arm] = new Bounds((lower + upper) * .5f, upper - lower);
                    }
                    records.Add((family, look), outfit);
                }
                identityOutfits = records;
                identityCache = new Dictionary<(string, int, TownGuardRole), IdentityLease>();
                unusedIdentities = new LinkedList<IdentityLease>();
            }

            public IdentityLease AcquireIdentity(string family, int look, TownGuardRole role)
            {
                using var timing=fitBody.Auto();
                if (identityCache == null) LoadIdentities();
                var key = (family, look, role);
                if (!identityCache.TryGetValue(key, out var lease))
                {
                    var outfit = identityOutfits[(family, look)];
                    Mesh mesh;
                    if (role == TownGuardRole.Civilian)
                    {
                        using var data = IdentityData(outfit.ClothingOffset, outfit.ClothingSize);
                        int v = data.ReadInt32(), i = data.ReadInt32();
                        var lower = Read3(data);
                        var upper = Read3(data);
                        mesh = ReadMesh(data, v, i, lower, upper, family + " · resident " + look, data.ReadBytes(35), false, look,tailored:true);
                    }
                    else
                    {
                        using var data = IdentityData(outfit.HairOffset, outfit.HairSize);
                        mesh = BuildGuardModel(family, role, look, new HairMesh(data), outfit.UniformBounds[(int)role-1]);
                    }
                    lease = new IdentityLease { Key = key, Mesh = mesh };
                    lease.IdleNode = new LinkedListNode<IdentityLease>(lease);
                    identityCache.Add(key, lease);
                }
                else if (lease.Users == 0) unusedIdentities.Remove(lease.IdleNode);
                lease.Users++;
                return lease;
            }

            // As with geometryBatch, readers run serially during main
            // thread mesh creation. Reuse the largest single packed range.
            byte[] ReadIdentityRange(int offset,int length)
            {
                var source=IdentityFile().GetData<byte>();
                if(offset<0 || length<=0 || offset>source.Length-length)
                    throw new InvalidDataException("Truncated resident wardrobe.");
                if(identitySlice==null || identitySlice.Length<length)
                    identitySlice=new byte[Math.Max(65536,length)];
                Unity.Collections.NativeArray<byte>.Copy(source,offset,identitySlice,0,length);
                return identitySlice;
            }

            private BinaryReader IdentityData(int offset, int length)
            {
                var stream = new MemoryStream(ReadIdentityRange(offset,length),0,length,false);
                return new BinaryReader(new BufferedStream(new DeflateStream(stream, CompressionMode.Decompress), 32768));
            }

            public void ReturnIdentity(IdentityLease lease)
            {
                if (lease == null || --lease.Users != 0) return;
                unusedIdentities.AddLast(lease.IdleNode);
                if (unusedIdentities.Count <= SpareIdentityMeshes) return;
                var oldest = unusedIdentities.First.Value;
                unusedIdentities.RemoveFirst();
                identityCache.Remove(oldest.Key);
                Free(oldest.Mesh);
            }

            private void ReleaseIdentities()
            {
                if (identityCache == null) return;
                foreach (var lease in identityCache.Values) Free(lease.Mesh);
            }

            private void ShapeVertex(ref Vertex vertex, int look)
            {
                // The same bind-space shape is applied to skin, clothes, hair and
                // armour once at mesh construction. Adjust normals by the inverse
                // transposed Jacobian so cheek and cloth lighting follow the shape.
                var p = vertex.Position;
                var curve = bodyShapes[look];
                int upper = Array.BinarySearch(shapeHeights, p.y);
                upper = upper < 0 ? ~upper : upper;
                upper = Mathf.Clamp(upper, 1, curve.Length - 1);
                int lower = upper - 1;
                float span = shapeHeights[upper] - shapeHeights[lower];
                float t = Mathf.Clamp01((p.y - shapeHeights[lower]) / span);
                Vector3 slope = p.y < shapeHeights[0] || p.y > shapeHeights[curve.Length-1] ?
                    Vector3.zero : (curve[upper] - curve[lower]) / span;
                Vector3 bands = Vector3.LerpUnclamped(curve[lower], curve[upper], t);
                const float center = .026f;
                vertex.Position = new Vector3(center + (p.x-center) * bands.x, p.y + bands.z, p.z * bands.y);
                var n = vertex.Normal;
                n.x /= bands.x;
                n.z /= bands.y;
                n.y = (n.y - (p.x-center) * slope.x * n.x - p.z * slope.y * n.z) / (1 + slope.z);
                vertex.Normal = n.normalized;
            }
        }
    }
}
