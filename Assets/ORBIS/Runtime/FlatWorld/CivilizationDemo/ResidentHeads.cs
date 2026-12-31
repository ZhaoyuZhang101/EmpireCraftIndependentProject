using System;
using System.IO;
using UnityEngine;

namespace Orbis.Flat
{
    // Immutable, rig-local heads. One topology per LOD is shared across builds.
    // Read once on the main thread before the street pattern worker starts.
    internal static class ResidentHeads
    {
        const string Folder = "ORBIS/CivilizationDemo/Han/";
        static volatile Head[] cache, portraits;

        internal readonly struct Sample
        {
            internal readonly Vector3 Position, Normal, Pigment;
            internal readonly int Piece;

            internal Sample(BinaryReader r)
            {
                // The quantized centre is 1.55 metres above the ground.
                Position = new Vector3(r.ReadInt16()/128000f,1.55f+r.ReadInt16()/128000f,r.ReadInt16()/128000f);
                Normal = new Vector3(r.ReadInt16(),r.ReadInt16(),r.ReadInt16())/8192f;
                Pigment = new Vector3(r.ReadInt16(),r.ReadInt16(),r.ReadInt16())/8192f;
                Piece = r.ReadInt16();
                if (Piece<0 || Piece>2 || Mathf.Abs(Normal.sqrMagnitude-1)>.002f)
                    throw new InvalidDataException("Invalid resident face sample.");
            }
        }

        internal sealed class Head
        {
            internal readonly Sample[] Vertices;
            internal readonly ushort[] Indices;
            internal Head(BinaryReader reader,int count,ushort[] indices)
            {
                Indices=indices;
                Vertices=new Sample[count];
                for(int i=0;i<count;i++) Vertices[i]=new Sample(reader);
            }
        }

        internal static Head Get(int fit,bool close,bool portrait=false)
        {
            // The crowd worker only reads the prewarmed small pair of LODs.
            if(portrait)
            {
                if(portraits==null)portraits=Load(true);
                return portraits[fit];
            }
            if(cache==null)cache=Load(false);
            return cache[close ? fit : 6+(fit&1)];
        }

        static Head[] Load(bool portrait)
        {
            string name=portrait?"ResidentPortraits":"ResidentHeads";
            var file=Resources.Load<TextAsset>(Folder+name);
            if(!file) throw new InvalidOperationException("Missing resident meshes: "+name);
            try { return Read(file.bytes,portrait); }
            finally { Resources.UnloadAsset(file); }
        }

        static Head[] Read(byte[] data,bool portrait)
        {
            using var reader=new BinaryReader(new MemoryStream(data,false));
            uint version=portrait?0x31504852u:0x31444852u; // RHP1 / RHD1
            if(reader.ReadUInt32()!=version) throw new InvalidDataException("Unknown resident head version.");
            var heads=new Head[portrait?6:8];
            ReadDetail(0,6);
            if(!portrait)ReadDetail(6,8);
            if(reader.BaseStream.Position!=data.Length) throw new InvalidDataException("Unexpected resident head data.");
            return heads;

            void ReadDetail(int first,int end)
            {
                int count=reader.ReadUInt16(),faces=reader.ReadUInt16();
                if(count==0 || faces==0 || count>(portrait?4096:1024) || faces>(portrait?8192:1600))
                    throw new InvalidDataException("Invalid resident head dimensions.");
                var indices=new ushort[faces*3];
                for(int i=0;i<indices.Length;i++)
                {
                    indices[i]=reader.ReadUInt16();
                    if(indices[i]>=count) throw new InvalidDataException("Invalid resident head index.");
                }
                for(int i=first;i<end;i++) heads[i]=new Head(reader,count,indices);
            }
        }
    }
}
