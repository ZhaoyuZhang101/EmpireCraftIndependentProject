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
                if(n<=0 || indices<=0 || low.y>=high.y || controls!=CivilianHandles ||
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
                var sewn=new ResidentPattern("Huaxia",0,true);
                if(!mesh || mesh.vertexCount!=sewn.Points.Length || mesh.GetIndexCount(0)!=sewn.Faces.Length ||
                    mesh.vertexCount==n || !Array.TrueForAll(sewn.Points,mesh.bounds.Contains))
                    throw new InvalidDataException("wrong sewn model after first use");
                // Use one face in both views concurrently, as when entering a shop.
                // A lease for the higher detail level must never replace its street mesh.
                const int look=3;
                IdentityLease street=null, portrait=null, repeat=null;
                try
                {
                    street=AcquireIdentity("Huaxia",look,TownGuardRole.Civilian);
                    portrait=AcquireIdentity("Huaxia",look,TownGuardRole.Civilian,portrait:true);
                    repeat=AcquireIdentity("Huaxia",look,TownGuardRole.Civilian,portrait:true);
                    var expected=new ResidentPattern("Huaxia",look,true,portrait:true);
                    if(!street.Mesh || !portrait.Mesh || street.Mesh==portrait.Mesh ||
                        portrait!=repeat || portrait.Users<2 ||
                        portrait.Mesh.vertexCount<=street.Mesh.vertexCount ||
                        portrait.Mesh.vertexCount!=expected.Points.Length ||
                        portrait.Mesh.GetIndexCount(0)!=expected.Faces.Length ||
                        !Array.TrueForAll(expected.Points,portrait.Mesh.bounds.Contains))
                        throw new InvalidDataException("resident detail levels share an invalid mesh or lease");
                    return $"base={mesh.vertexCount}/{mesh.GetIndexCount(0)} sockets={sockets.Length} portrait={portrait.Mesh.vertexCount}";
                }
                finally
                {
                    ReturnIdentity(repeat);
                    ReturnIdentity(portrait);
                    ReturnIdentity(street);
                }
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
                // No runtime path decompresses legacy heads or garments.
                // Verify the archive directory independently, then compare
                // the retained bounds against the same source bytes.
                var all=IdentityFile().bytes;
                using var input=new BinaryReader(new MemoryStream(all,false));
                input.ReadInt32();
                int entries=input.ReadInt32(),bands=input.ReadInt32();
                input.BaseStream.Position+=bands*19*4;
                if(entries==0 || entries!=identityOutfits.Count || bands!=shapeHeights.Length)
                    throw new InvalidDataException("wrong garment directory size");
                for(int i=0;i<entries;i++)
                {
                    var item=identityOutfits[(input.ReadString(),input.ReadByte())];
                    for(int k=0;k<2;k++)
                    {
                        int offset=input.ReadInt32(),length=input.ReadInt32();
                        if(offset<0 || length<=0 || offset>all.Length-length)
                            throw new InvalidDataException("invalid garment archive range");
                    }
                    foreach(var b in item.UniformBounds)
                    {
                        var lo=Read3(input);var hi=Read3(input);
                        if(b.center!=(lo+hi)*.5f || b.size!=hi-lo)
                            throw new InvalidDataException("wrong military attachment envelope");
                    }
                }
                return $"identity records={entries} bands={bands} file={all.Length} {CheckBaseModel()}";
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
