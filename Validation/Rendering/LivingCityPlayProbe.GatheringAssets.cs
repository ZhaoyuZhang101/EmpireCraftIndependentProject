// -cityMode Labour. Compare every half-float in the work atlas with the
// authored rig and check both compressed ranges of every resident outfit.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Orbis.Flat
{
    internal readonly partial struct LabourPose
    {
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
                return $"identity ranges={ranges} longest={max} scratch={identitySlice.Length} file={all.Length}";
            }
        }

        internal static string CheckFieldWardrobe()
        {
            RetainCache();
            try { return (assets??=new SharedAssets()).CheckWardrobeRanges(); }
            finally { ReleaseCache(); }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static string ValidateGatheringAssets()=>
            $"GATHERING {LabourPose.CheckAtlasRows()} {HanTownVillager.CheckFieldWardrobe()}";
    }
}
#endif
