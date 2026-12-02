using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>Shares the baked hulls between copies of the same order, livery and LOD within a view.</summary>
    internal sealed class EeUnitMeshBank : IDisposable
    {
        static byte[] archive;
        static Dictionary<(EeUnitId, bool), (int Offset, int Length)> records;
        readonly Dictionary<(EeUnitId, uint, bool), Mesh> meshes = new Dictionary<(EeUnitId, uint, bool), Mesh>();

        static void OpenArchive()
        {
            var resource = Resources.Load<TextAsset>("ORBIS/CivilizationDemo/EpochMiniatures");
            if (!resource) throw new InvalidOperationException("Missing epoch miniatures.");
            var bytes = resource.bytes;
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            if (reader.ReadUInt32() != 0x31554D45u) throw new InvalidDataException("Unknown epoch miniature format.");
            int count = reader.ReadInt32();
            var index = new Dictionary<(EeUnitId, bool), (int, int)>(count);
            for (int i = 0; i < count; i++)
                index.Add(((EeUnitId)reader.ReadByte(), reader.ReadBoolean()), (reader.ReadInt32(), reader.ReadInt32()));
            archive = bytes;
            records = index;
        }

        public Mesh Get(EeUnitSpec spec, uint teamRgb, bool compact)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            var key = (spec.Id, teamRgb & 0xffffffu, compact);
            if (meshes.TryGetValue(key, out var mesh)) return mesh;
            if (records == null) OpenArchive();
            if (!records.TryGetValue((spec.Id, compact), out var record))
                throw new InvalidDataException($"No miniature for {spec.Id}, compact={compact}.");
            using var packed = new MemoryStream(archive, record.Offset, record.Length, false);
            using var data = new BinaryReader(new BufferedStream(new DeflateStream(packed, CompressionMode.Decompress), 32768));
            int vertexCount = data.ReadInt32(), indexCount = data.ReadInt32();
            var vertices = new Vector3[vertexCount];
            var colors = new Color32[vertexCount];
            var indices = new int[indexCount];
            for (int i = 0; i < vertexCount; i++)
                vertices[i] = new Vector3(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
            var dye = new Color32((byte)(teamRgb >> 16), (byte)(teamRgb >> 8), (byte)teamRgb, 255);
            for (int i = 0; i < vertexCount; i++)
            {
                var pigment = new Color32(data.ReadByte(), data.ReadByte(), data.ReadByte(), 255);
                colors[i] = Color32.Lerp(pigment, dye, data.ReadByte() / 255f);
            }
            for (int i = 0; i < indexCount; i++) indices[i] = data.ReadUInt16();
            mesh = new Mesh { name = $"{spec.Id} · {teamRgb:X6}{(compact ? " compact" : "")}",
                hideFlags = HideFlags.DontSave, vertices = vertices, colors32 = colors, triangles = indices };
            mesh.RecalculateNormals();
            meshes.Add(key, mesh);
            return mesh;
        }

        public void Dispose()
        {
            foreach (var mesh in meshes.Values)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
                else UnityEngine.Object.DestroyImmediate(mesh);
            }
            meshes.Clear();
        }
    }
}
