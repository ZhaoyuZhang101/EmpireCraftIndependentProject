#if UNITY_EDITOR || ORBIS_CITY_PLAYER_TEST
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // This is a separate diagnostic pass. Bench and Drive take their
        // wall-clock samples without counters, profiler or per-frame I/O.
        sealed class FrameCounters : IDisposable
        {
            readonly int city;
            readonly string transition;
            readonly FrameTiming[] latest=new FrameTiming[1];
            readonly List<(string name,ProfilerRecorder recorder,double scale)> metrics=new();
            double[,] samples;
            readonly string[] timing={"totalCPU","logicCPU","presentCPU","renderCPU","frameGPU"};
            readonly bool canTime=FrameTimingManager.IsFeatureEnabled();

            public FrameCounters(int n,int key,string phase=null)
            {
                transition=phase;
                // The path graph can first become visible halfway through the drive.
                // Register its markers before enumerating counters for the first city.
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityStreetPaths).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(TownGatheringMapLayer).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(HanTownVillager).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(TownMapRoad).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(TownAstarNavigation).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(FlatWildlifePresenter).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(FlatWildlifeModel).TypeHandle);
                city=key;
                var wanted=new HashSet<string>{
                    "PlayerLoop","Main Thread","Render Thread","EditorLoop","Camera.Render","Camera.RenderSkybox",
                    "Update.ScriptRunBehaviourUpdate","PreLateUpdate.ScriptRunBehaviourLateUpdate",
                    "PostLateUpdate.FinishFrameRendering","PreLateUpdate.UIElementsUpdatePanels",
                    "EarlyUpdate.UpdateInputManager","WaitForTargetFPS","Application.WaitForTargetFPS",
                    "TimeUpdate.WaitForLastPresentationAndUpdateTime","Gfx.WaitForPresentOnGfxThread",
                    "Gfx.WaitForCommands","Gfx.WaitForGfxCommandsFromMainThread","Gfx.PresentFrame",
                    "Gfx.ProcessCommands","Gfx.WaitForRenderThread","Gfx.WaitForGPU","GfxDeviceD3D11.WaitForLastPresent",
                    "Gfx.FinishRendering","Gfx.InitializeBuffer","Gfx.CreateBufferResource","Gfx.UpdateBufferRanges",
                    "Gfx.UploadTexture","Gfx.UploadTextureData","BufferD3D11.UpdateBuffer","WaitForRenderJobs",
                    "GfxDeviceD3D11.WaitForQueuedPresentsToComplete","GfxDeviceD3D11.PopEventQuery",
                    "DXGI.WaitOnSwapChain","IDXGISwapChain::Present","GfxTask_Present","Camera.ImageEffects",
                    "Shader.ParseMainThread","Shader.ParseThreaded","Render.Prepare","Shadows.RenderShadowMap",
                    "Mono.JIT","GC.Alloc","GC.Collect","GC.Incremental","GarbageCollector.CollectIncremental",
                    "GC Allocated In Frame","GC Used Memory","GC Reserved Memory",
                    "Draw Calls Count","SetPass Calls Count","Batches Count","Vertices Count","Triangles Count",
                    "Total Used Memory","System Used Memory","GPU Frame Time","CPU Total Frame Time",
                    "CPU Main Thread Frame Time","CPU Render Thread Frame Time","CPU Wait For Present Time",
                    "Canvas.BuildBatch","UIElements.UpdatePanels","UIElements.DrawChain","UIElements.UpdateRuntimePanels",
                    "Render.OpaqueGeometry","Render.TransparentGeometry","Shader.CreateGPUProgram","JobHandle.Complete",
                    "BehaviourUpdate","CullScriptable","RenderImage","Camera.FireOnPreCull","Camera.FireOnPreRender",
                    "Update","EarlyUpdate","FixedUpdate","PreLateUpdate","PostLateUpdate","WaitForJobGroupID"
                };
                var handles=new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                var all=new List<string>();
                foreach(var h in handles)
                {
                    var d=ProfilerRecorderHandle.GetDescription(h);
                    string name=d.Name;
                    all.Add(name);
                    if(!wanted.Remove(name) && !name.StartsWith("ORBIS.",StringComparison.Ordinal))continue;
                    var r=new ProfilerRecorder(h,2,ProfilerRecorderOptions.Default|ProfilerRecorderOptions.StartImmediately);
                    if(r.Valid)metrics.Add((name,r,d.UnitType==ProfilerMarkerDataUnit.TimeNanoseconds?1e-6:1));
                    else r.Dispose();
                }
                if(transition==null)File.WriteAllLines(Path.Combine(Folder,$"markers-{city}.txt"),all);
                samples=new double[n,metrics.Count+timing.Length];
                Report($"COUNTERS {key} selected {metrics.Count}/{all.Count} frame timing={canTime}");
            }

            public void Record(int frame)
            {
                if(frame>=samples.GetLength(0))
                {
                    var more=new double[frame*2,samples.GetLength(1)];
                    Array.Copy(samples,more,samples.Length);
                    samples=more;
                }
                int k=0;
                if(canTime)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    if(FrameTimingManager.GetLatestTimings(1,latest)>0)
                    {
                        samples[frame,k++]=latest[0].cpuFrameTime;
                        samples[frame,k++]=latest[0].cpuMainThreadFrameTime;
                        samples[frame,k++]=latest[0].cpuMainThreadPresentWaitTime;
                        samples[frame,k++]=latest[0].cpuRenderThreadFrameTime;
                        samples[frame,k]=latest[0].gpuFrameTime;
                    }
                }
                k=timing.Length;
                for(int i=0;i<metrics.Count;i++)
                {
                    var m=metrics[i];
                    samples[frame,k+i]=m.recorder.LastValue*m.scale;
                }
            }

            public void Save(double[] wall)
            {
                var names=timing.Concat(metrics.Select(x=>x.name.Replace(',','_'))).ToArray();
                var data=new double[wall.Length];
                var csv=new System.Text.StringBuilder("frame,ms,"+string.Join(",",names)+"\n");
                for(int i=0;i<wall.Length;i++)
                {
                    csv.Append(i).Append(',').Append(wall[i].ToString("F3",CultureInfo.InvariantCulture));
                    for(int j=0;j<names.Length;j++)csv.Append(',').Append(samples[i,j].ToString("0.###",CultureInfo.InvariantCulture));
                    csv.AppendLine();
                }
                if(transition!=null)
                {
                    File.WriteAllText(Path.Combine(Folder,$"metrics-transition-{city}-{transition}.csv"),csv.ToString());
                    return;
                }
                File.WriteAllText(Path.Combine(Folder,$"metrics-{city}.csv"),csv.ToString());
                for(int j=0;j<names.Length;j++)
                {
                    for(int i=0;i<data.Length;i++)data[i]=samples[i,j];
                    Array.Sort(data);
                    if(data[data.Length-1]<.1)continue;
                    Report($"MARKER {city} {names[j]} median={data[data.Length/2]:F3} p95={data[data.Length*95/100]:F3} max={data[data.Length-1]:F3}");
                }
            }
            public void Dispose()
            {
                foreach(var metric in metrics)metric.recorder.Dispose();
            }
        }
    }
}
#endif
