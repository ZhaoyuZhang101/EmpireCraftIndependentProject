using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        private sealed class IdentityLease
        {
            public (string, int, TownGuardRole, bool) Key;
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
            private float[] shapeHeights;
            private Vector3[][] bodyShapes;
            private Dictionary<(string, int), IdentityOutfit> identityOutfits;
            private Dictionary<(string, int, TownGuardRole, bool), IdentityLease> identityCache;
            private LinkedList<IdentityLease> unusedIdentities;

            private sealed class IdentityOutfit
            {
                public readonly Bounds[] UniformBounds = new Bounds[4];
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
                    reader.BaseStream.Position+=16; // Legacy mesh offsets. Only the uniform bounds are needed.
                    var outfit = new IdentityOutfit();
                    for (int arm = 0; arm < outfit.UniformBounds.Length; arm++)
                    {
                        var lower = Read3(reader);
                        var upper = Read3(reader);
                        outfit.UniformBounds[arm] = new Bounds((lower + upper) * .5f, upper - lower);
                    }
                    records.Add((family, look), outfit);
                }
                identityOutfits = records;
                identityCache = new Dictionary<(string, int, TownGuardRole, bool), IdentityLease>();
                unusedIdentities = new LinkedList<IdentityLease>();
            }

            public IdentityLease AcquireIdentity(string family, int look, TownGuardRole role, bool portrait=false)
            {
                using var timing=fitBody.Auto();
                if (identityCache == null) LoadIdentities();
                // Studio portraits have their own LOD. Keep the street, studio
                // and uniform leases in the same bounded eviction queue.
                var key = (family, look, role, portrait);
                if (!identityCache.TryGetValue(key, out var lease))
                {
                    Mesh mesh=role==TownGuardRole.Civilian
                        ? Sew(family,look,new ResidentPattern(family,look,true,portrait:portrait))
                        : BuildGuardModel(family,role,look,identityOutfits[(EquipmentFamily(family),look)].UniformBounds[(int)role-1]);
                    lease = new IdentityLease { Key = key, Mesh = mesh };
                    lease.IdleNode = new LinkedListNode<IdentityLease>(lease);
                    identityCache.Add(key, lease);
                }
                else if (lease.Users == 0) unusedIdentities.Remove(lease.IdleNode);
                lease.Users++;
                return lease;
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
