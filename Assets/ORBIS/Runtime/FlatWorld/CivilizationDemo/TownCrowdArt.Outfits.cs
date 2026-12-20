using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        internal sealed partial class StreetArt
        {
            internal sealed class OutfitData
            {
                internal readonly int Look;
                internal readonly Vector3 Lo,Hi;
                internal readonly Vector3[] Points,Normals;
                internal readonly Vector4[] Parts,Fabrics;
                internal readonly int[] Faces;

                internal OutfitData(int look,byte[] compressed)
                {
                    using var stream=new MemoryStream(compressed,false);
                    using var reader=new BinaryReader(new BufferedStream(new DeflateStream(stream,CompressionMode.Decompress),16384));
                    int vertices=reader.ReadInt32(),indices=reader.ReadInt32();
                    if(vertices<1 || vertices>65535 || indices<3 || indices>3000000 || indices%3!=0)
                        throw new InvalidDataException("Invalid crowd mesh dimensions");
                    Vector3 V3()=>new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    Vector4 V4()=>new Vector4(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    Look=look;
                    Lo=V3();Hi=V3();
                    Points=new Vector3[vertices];Normals=new Vector3[vertices];
                    Parts=new Vector4[vertices];Fabrics=new Vector4[vertices];
                    for(int i=0;i<vertices;i++)
                    {
                        Points[i]=V3();Normals[i]=V3();Parts[i]=V4();Fabrics[i]=V4();
                    }
                    Faces=new int[indices];
                    for(int i=0;i<indices;i++)Faces[i]=reader.ReadUInt16();
                }
            }

            // A view can disappear while loading. No completion callback holds
            // its owner or modifies another city's wardrobe on a late return.
            internal sealed class Outfits
            {
                internal readonly string Family;
                readonly Task<OutfitData[]> task;
                readonly OutfitData[] immediate;

                internal Outfits(string family,bool background=true)
                {
                    var file=Resources.Load<TextAsset>(ResourcePath+"TownCrowdLod");
                    if(!file)throw new InvalidDataException("Missing street resident meshes");
                    try
                    {
                        var bytes=file.GetData<byte>();
                        var (name,first,second)=Select(bytes,family?.Trim());
                        Family=name;
                        OutfitData[] Unpack()=>new[]{new OutfitData(first.look,first.data),new OutfitData(second.look,second.data)};
                        if(background)task=Task.Run(Unpack);
                        else immediate=Unpack();
                    }
                    finally { Resources.UnloadAsset(file); }
                }

                internal bool Ready=>immediate!=null || task.IsCompletedSuccessfully;
                internal OutfitData[] Result()=>immediate??task.GetAwaiter().GetResult();

                // Inspect the little CRD1 directory without copying all cultures
                // into managed memory. Grow past the usual 1 KiB only when needed.
                static (string name,(int look,byte[] data) a,(int look,byte[] data) b)
                    Select(NativeArray<byte> source,string family)
                {
                    int window=Math.Min(1024,source.Length);
                    for(;;)
                    {
                        byte[] header=new byte[window];
                        NativeArray<byte>.Copy(source,0,header,0,window);
                        using var index=new BinaryReader(new MemoryStream(header,false));
                        try
                        {
                            if(index.ReadUInt32()!=0x31445243u)throw new InvalidDataException("Unknown street resident mesh format");
                            int count=index.ReadInt32();
                            string selected=null;
                            (int look,int at,int size) first=default,second=default;
                            for(int i=0;i<count;i++)
                            {
                                string name=index.ReadString();
                                int look=index.ReadByte(),at=index.ReadInt32(),size=index.ReadInt32();
                                if(!string.Equals(name,family,StringComparison.OrdinalIgnoreCase) &&
                                   (name!="Neutral" || selected!=null && selected!="Neutral"))continue;
                                if(selected!=name)
                                {
                                    selected=name;
                                    first=second=default;
                                }
                                if(first.size==0)first=(look,at,size);
                                else second=(look,at,size);
                            }
                            if(first.size<=0 || second.size<=0 || (first.look&1)==(second.look&1))
                                throw new InvalidDataException("Missing street outfit for "+family);
                            (int,byte[]) Copy((int look,int at,int size) part)
                            {
                                if(part.at<index.BaseStream.Position || part.at>source.Length-part.size)
                                    throw new InvalidDataException("Truncated street outfit data");
                                var packed=new byte[part.size];
                                NativeArray<byte>.Copy(source,part.at,packed,0,part.size);
                                return (part.look,packed);
                            }
                            return (selected,Copy(first),Copy(second));
                        }
                        catch(EndOfStreamException) when(window<source.Length)
                        {
                            window=Math.Min(window*2,source.Length);
                        }
                    }
                }
            }
        }
    }
}
