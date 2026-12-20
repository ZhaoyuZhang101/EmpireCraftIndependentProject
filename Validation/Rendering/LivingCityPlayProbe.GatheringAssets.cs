// -cityMode Labour. Compare every half-float in the work atlas with the
// authored rig and check both compressed ranges of every resident outfit.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using System.Threading.Tasks;

namespace Orbis.Flat
{
    internal readonly partial struct LabourPose
    {
        internal static int CompareWorkTexture(Texture tex)
        {
            var request=AsyncGPUReadback.Request(tex,0);
            request.WaitForCompletion();
            if(request.hasError)throw new InvalidDataException("labour atlas readback failed");
            var gpu=request.GetData<ushort>().AsReadOnlySpan();
            var expected=new Rows[Count*Channels];
            Pack(expected,null);
            var words=MemoryMarshal.Cast<Rows,ushort>(expected.AsSpan());
            if(!gpu.SequenceEqual(words))throw new InvalidDataException("worker texture differs from the authored movement");
            return words.Length;
        }

        internal static string CheckAtlasRows()
        {
            var staged=preparation?.Ready;
            var rows=staged??new Rows[Count*Channels];
            if(staged==null)Pack(rows,null);
            var words=MemoryMarshal.Cast<Rows,ushort>(rows.AsSpan());
            int at=0;
            for(int i=0;i<Count;i++)
            {
                var pose=new LabourPose((LabourCycle)(1+i/Frames),(i%Frames)/(float)Frames);
                for(int handle=0;handle<Channels;handle++)
                {
                    var m=pose.Motor(handle);
                    for(int y=0;y<3;y++)
                    for(int x=0;x<4;x++)
                        if(words[at++]!=Mathf.FloatToHalf(m[y,x]))
                            throw new InvalidDataException($"labour frame={i} handle={handle} row={y} column={x}");
                }
            }
            if(at!=words.Length)throw new InvalidDataException("wrong work atlas dimensions");
            return $"work frames={Count} handles={Channels} halves={at} staged={staged!=null}";
        }
    }

    public sealed partial class HanTownVillager
    {
        private sealed partial class SharedAssets
        {
            string CheckBaseModel()
            {
                var file=Resources.Load<TextAsset>(ResourcePath+"Pingmin");
                using var data=new BinaryReader(new MemoryStream(file.bytes,false));
                if(data.ReadUInt32()!=0x31564e48u)throw new InvalidDataException("wrong body asset");
                int n=data.ReadInt32(),indices=data.ReadInt32(),controls=data.ReadInt32(),frames=data.ReadInt32();
                int palette=data.ReadInt32(),clips=data.ReadInt32();
                var low=Read3(data);var high=Read3(data);
                data.BaseStream.Position+=clips*12+palette*16;
                var at=(int)data.BaseStream.Position;
                int size=n*56+indices*2;
                if(at!=baseOffset || size!=baseBytes || n!=baseVertices || indices!=baseIndices ||
                    data.BaseStream.Length-at-size!=frames*controls*48)
                    throw new InvalidDataException("wrong body or action range");
                for(int i=0;i<sockets.Length;i++)
                {
                    int control=SocketControls[i%SocketControls.Length];
                    data.BaseStream.Position=at+size+(i/SocketControls.Length*controls+control)*48;
                    for(int y=0;y<3;y++)
                    for(int x=0;x<4;x++)
                        if(sockets[i][y,x]!=data.ReadSingle())throw new InvalidDataException("wrong pose socket "+i);
                }
                bool loaded=original;
                Model("Huaxia",0,false,out _,out _,out _);
                if(!loaded && original)throw new InvalidDataException("palette query created a body");
                Model("Huaxia",0,true,out var mesh,out _,out _);
                if(!mesh || mesh.vertexCount!=n || mesh.GetIndexCount(0)!=indices ||
                    mesh.bounds.center!=(high+low)*.5f || mesh.bounds.size!=high-low+Vector3.one*.04f)
                    throw new InvalidDataException("wrong base model after first use");
                return $"base={n}/{indices} sockets={sockets.Length}";
            }

            internal int VerifyStagedArt()
            {
                if(!Material || !poses || !ramps || !labourAtlas || identityCache==null || identityOutfits.Count==0)
                    throw new InvalidDataException("incomplete resident preparation");
                if(original || identityCache.Count!=0)
                    throw new InvalidDataException("kit prepared a resident mesh");
                foreach(var outfit in outfits.Values)
                    if(outfit.Mesh)throw new InvalidDataException("kit prepared family outfits");
                return LabourPose.CompareWorkTexture(labourAtlas);
            }

            internal string CheckWardrobeRanges()
            {
                if(identityCache==null)LoadIdentities();
                var all=IdentityFile().bytes;
                int ranges=0,max=0;
                void Compare(int offset,int length)
                {
                    var slice=ReadIdentityRange(offset,length);
                    if(!slice.AsSpan(0,length).SequenceEqual(all.AsSpan(offset,length)))
                        throw new InvalidDataException($"changed resident payload at {offset}");
                    ranges++;
                    max=Math.Max(max,length);
                }
                foreach(var outfit in identityOutfits.Values)
                {
                    Compare(outfit.ClothingOffset,outfit.ClothingSize);
                    Compare(outfit.HairOffset,outfit.HairSize);
                }
                if(ranges==0 || identitySlice.Length>Math.Max(max,65536))
                    throw new InvalidDataException("unbounded wardrobe scratch storage");
                return $"identity ranges={ranges} longest={max} scratch={identitySlice.Length} file={all.Length} {CheckBaseModel()}";
            }
        }

        internal static int CheckIdleKit()=>assets?.VerifyStagedArt()??-1;

        internal static string CheckFieldWardrobe()
        {
            RetainCache();
            try { return (assets??=new SharedAssets()).CheckWardrobeRanges(); }
            finally { ReleaseCache(); }
        }
    }

    public sealed partial class TownCivilizationDemo
    {
        internal bool PreparingResidents=>residentPreparation!=null;
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckWorkKit()
        {
#if UNITY_EDITOR_WIN
            if(SystemInfo.processorCount<6 || SystemInfo.systemMemorySize<8192 ||
                SystemInfo.graphicsMemorySize<2048 || !SystemInfo.supportsAsyncGPUReadback)return;
            await Wait(()=>!demo.PreparingResidents,"staging of shared resident assets",12);
            int halves=HanTownVillager.CheckIdleKit();
            Check(halves>0 && demo.FieldCrews.VisibleCount==0 && !demo.InStreets,
                "worker or unprepared wardrobe at globe scale");
            Report($"WORK KIT ready, {halves} GPU halves exact, no resident meshes or trips at globe scale");
#endif
        }

        static string ValidateGatheringAssets()=>
            $"GATHERING {LabourPose.CheckAtlasRows()} {HanTownVillager.CheckFieldWardrobe()}";
    }
}
#endif
