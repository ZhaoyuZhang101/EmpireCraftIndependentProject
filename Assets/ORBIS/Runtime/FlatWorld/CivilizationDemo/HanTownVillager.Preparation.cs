using Unity.Profiling;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class HanTownVillager
    {
        // A single small kit for the active world. Loading it never creates a
        // person, requests a route, or picks an outfit. Meshes, weapons and
        // family dress stay lazy. An immediate teleport is allowed to use the
        // ordinary constructor, including on machines without spare memory.
        internal sealed class Preparation
        {
            static readonly ProfilerMarker prepare=new("ORBIS.Resident.Prepare");
            readonly ResourceRequest body,cloth,shader,directory;
            int last=-1,step;

            Preparation()
            {
                body=Resources.LoadAsync<TextAsset>(ResourcePath+"Pingmin");
                cloth=Resources.LoadAsync<TextAsset>(ResourcePath+"ResidentWardrobe");
                shader=Resources.LoadAsync<Shader>(ResourcePath+"HanPixel");
                directory=Resources.LoadAsync<TextAsset>(ResourcePath+"ResidentIdentities");
            }

            internal static Preparation Begin()
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                if(SystemInfo.processorCount>=6 && SystemInfo.systemMemorySize>=8192 &&
                    SystemInfo.graphicsMemorySize>=2048 && assets==null)
                    return new Preparation();
#endif
                return null;
            }

            // Pumped from the owning world's main-thread tick. A late load
            // never has a callback into a disposed world. Do not touch asset
            // until isDone as that would turn a cold read into a blocking one.
            internal bool Advance()
            {
                int frame=Time.frameCount;
                if(frame==last)return false;
                last=frame;
                using var time=prepare.Auto();
                if(owners==0)return true;
                if(step==0)
                {
                    if(assets==null)
                    {
                        if(!body.isDone || !cloth.isDone || !shader.isDone)return false;
                        var rig=body.asset as TextAsset;
                        var wardrobe=cloth.asset as TextAsset;
                        var pixel=shader.asset as Shader;
                        if(!rig || !wardrobe || !pixel)return true;
                        assets=new SharedAssets(rig,pixel,wardrobe);
                    }
                    step++;
                    return false;
                }
                if(assets==null)return true;
                if(step==1)
                {
                    if(!directory.isDone)return false;
                    assets.PrepareIdentities(directory.asset as TextAsset);
                    step++;
                    return false;
                }
                if(assets.HasLabour)return true;
                if(!LabourPose.Prepared)return false;
                using(prepareMotion.Auto())_ = assets.Labour;
                return true;
            }
        }

        private sealed partial class SharedAssets
        {
            internal bool HasLabour => labourAtlas;
            internal void PrepareIdentities(TextAsset file)
            {
                if(identityCache!=null || !file)return;
                identityFile=file;
                LoadIdentities();
            }
        }
    }
}
