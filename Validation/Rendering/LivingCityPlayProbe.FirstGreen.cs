// StreetEntry keeps observing the same street through its natural fade.
// Read the completed marker samples one frame after each update, including
// the final painted frame of the shorter TraceDrive measurement.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Profiling;
using Clock=System.Diagnostics.Stopwatch;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        partial void TraceEntryBend(string phase,Mesh model,double started)
        {
            var capture=LivingCityPlayProbe.FirstMeasures.Current;
            if(capture==null || districtOwner!=null)return;
            if(phase=="preview" && (plan!=null || activeArt!=null || actors!=null || routes!=null ||
                transit!=null || rings!=null || wallJoins.Count!=0 || modelFrame!=Time.frameCount ||
                districtAhead?.Walls==null || districtAhead.Walls.Saved.Count>WallReserveLimit ||
                districtAhead.Walls.Bytes>WallEntrance.Budget))
                capture.InvalidWallPreview=true;
            capture.Wall(phase,model,started);
        }
    }

    public sealed partial class FlatTreePresenter
    {
        partial void ProfileFirstPlant(FirstPlant field,bool begin)=>
            LivingCityPlayProbe.FirstMeasures.Current?.Mark(field,begin);
    }

    internal sealed partial class TownAstarNavigation
    {
        partial void ProfileRoadQuery(string stage,int destination)
        {
            if(roadGraph==null)return;
            var capture=LivingCityPlayProbe.FirstMeasures.Current;
            if(capture==null || capture.Returned!=0)return;
            long now=Clock.GetTimestamp();
            switch(stage)
            {
                case "survey":
                    int w=roadWorld.Width,dx=Math.Abs(roadStart%w-destination%w);
                    capture.Steps=Math.Min(dx,w-dx)+Math.Abs(roadStart/w-destination/w);
                    capture.Radius=roadRadius;
                    capture.Cells=RoadGraphCells;
                    capture.Nodes=roadNodes.Count;
                    capture.Survey=now;
                    break;
                case "enqueue":capture.Enqueue=now;break;
                case "await":capture.Wait=now;break;
                case "returned":capture.Ready=now;break;
                case "result":
                    capture.Returned=now;
                    capture.Rim=roadTraversal.VisitedRim;
                    break;
            }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        internal sealed class FirstMeasures:IDisposable
        {
            static readonly string[] names={
                "Street.Plants","Plants.Trees","Plants.StreetTrees","Plants.Mesh","Plants.Yards",
                "Plants.YardRoads","Plants.YardTrees","Plants.YardRoots","Plants.YardPlaza","Plants.YardModel",
                "Plants.Grass","Plants.GrassPrime","Plants.GrassMesh","Plants.GrassSurvey","Plants.Stones"
            };
            static readonly int grassMesh=Array.IndexOf(names,"Plants.GrassMesh");
            static readonly int grassRows=Array.IndexOf(names,"Plants.GrassPrime");
            readonly ProfilerRecorder[] counters=new ProfilerRecorder[names.Length];
            readonly double[] plant=new double[names.Length];
            long lastPlants,peak;
            // Wall-clock hooks are synchronous. Trunk includes the next
            // three fields. Count only the first live street frame, and a
            // separate pending-map grass upload if there was one.
            struct Span
            {
                internal long Start,Ticks;
                internal int Count;
            }
            static readonly string[] phases=Enum.GetNames(typeof(FlatTreePresenter.FirstPlant));
            readonly Span[] spans=new Span[phases.Length];
            int rootFrame=-1,bindFrame=-1;
            long firstClock,lookup,bind;
            internal void Mark(FlatTreePresenter.FirstPlant field,bool begin)
            {
                if(rootFrame>=0)return;
                ref var span=ref spans[(int)field];
                long now=Clock.GetTimestamp();
                if(begin)span.Start=now;
                else
                {
                    span.Ticks+=now-span.Start;
                    span.Count++;
                }
            }

            readonly HashSet<Mesh> pendingBends=new();
            int lastBendFrame=-1,previewed,adopted,finished,returned,drawn;
            double wallSurvey,draftPeak,draftTotal,wallPeak,wallTotal;
            internal bool InvalidWallPreview;

            internal void Wall(string phase,Mesh model,double started)
            {
                if(phase=="survey")
                {
                    wallSurvey+=(Time.realtimeSinceStartupAsDouble-started)*1000;
                    return;
                }
                if(phase=="draft")
                {
                    double ms=(Time.realtimeSinceStartupAsDouble-started)*1000;
                    draftPeak=Math.Max(draftPeak,ms);
                    draftTotal+=ms;
                    return;
                }
                if(phase=="draw")
                {
                    if(pendingBends.Remove(model))drawn++;
                    return;
                }
                if(!model || model.vertexCount==0)InvalidWallPreview=true;
                if(phase=="preview")
                {
                    double ms=(Time.realtimeSinceStartupAsDouble-started)*1000;
                    wallPeak=Math.Max(wallPeak,ms);
                    wallTotal+=ms;
                    previewed++;
                    if(lastBendFrame==Time.frameCount)InvalidWallPreview=true;
                    lastBendFrame=Time.frameCount;
                    return;
                }
                if(!pendingBends.Add(model))InvalidWallPreview=true;
                if(phase=="return")returned++;
                else if(phase=="finish")finished++;
                else adopted++;
            }

            double firstShape,firstRows;
            int meshFrame=-1,rowsFrame=-1;
            int index,frame;
            internal static FirstMeasures Current {get;private set;}
            internal int Steps,Radius,Cells,Nodes;
            internal bool Rim;
            internal long Survey,Enqueue,Wait,Ready,Returned;
            static double Ms(long ticks)=>ticks*1000.0/Clock.Frequency;

            internal FirstMeasures()
            {
                for(int i=0;i<names.Length;i++)
                    counters[i]=ProfilerRecorder.StartNew(ProfilerCategory.Scripts,"ORBIS."+names[i],2);
                Current=this;
            }

            internal void Record(LivingCitySurface.StreetTiming sample)
            {
                if(rootFrame<0)
                {
                    if(sample.plants>0)
                    {
                        rootFrame=index;
                        firstClock=sample.plants;
                    }
                    else
                    {
                        long upload=spans[(int)FlatTreePresenter.FirstPlant.GrassBind].Ticks;
                        if(upload>bind)
                        {
                            bindFrame=index;
                            lookup=spans[(int)FlatTreePresenter.FirstPlant.GrassLookup].Ticks;
                            bind=upload;
                        }
                        Array.Clear(spans,0,spans.Length);
                    }
                }
                if(index>0 && lastPlants==0 && peak==0)
                {
                    var mesh=counters[grassMesh];
                    var rows=counters[grassRows];
                    if(mesh.Valid && mesh.LastValue*1e-6>firstShape)
                    {
                        firstShape=mesh.LastValue*1e-6;
                        meshFrame=index-1;
                    }
                    if(rows.Valid && rows.LastValue*1e-6>firstRows)
                    {
                        firstRows=rows.LastValue*1e-6;
                        rowsFrame=index-1;
                    }
                }
                if(lastPlants>peak)
                {
                    peak=lastPlants;
                    frame=index-1;
                    for(int i=0;i<names.Length;i++)plant[i]=counters[i].Valid ? counters[i].LastValue*1e-6 : -1;
                }
                lastPlants=sample.plants;
                index++;
            }

            internal void Publish(int key)
            {
                if(previewed+adopted+returned>0 || draftTotal>0)
                    Report($"ENTRY BENDS #{key} prepared={previewed} adopted={adopted} fromDraft={finished} returned={returned} drawn={drawn} "+
                        $"survey={wallSurvey:F3} draftPeak={draftPeak:F3} drafts={draftTotal:F3} uploadPeak={wallPeak:F3} uploads={wallTotal:F3} ms");
                if(InvalidWallPreview)throw new InvalidOperationException($"Invalid wall preview or duplicate upload #{key}");
                string s=$"ENTRY GREEN #{key} frame={frame} clock={Ms(peak):F3}";
                for(int i=0;i<names.Length;i++)s+=$" {names[i]}={plant[i]:F3}";
                Report(s+$" pendingMesh={firstShape:F3} pendingRows={firstRows:F3} meshFrame={meshFrame} rowsFrame={rowsFrame}");
                string detail=$"ENTRY ROOTS #{key} frame={rootFrame} clock={Ms(firstClock):F3} ms/calls";
                for(int i=0;i<spans.Length;i++)detail+=$" {phases[i]}={Ms(spans[i].Ticks):F3}/{spans[i].Count}";
                Report(detail+$" pendingFrame={bindFrame} pendingLookup={Ms(lookup):F3} pendingBind={Ms(bind):F3}");
                if(Returned!=0)
                    Report($"ENTRY RURAL #{key} steps={Steps} radius={Radius} cells={Cells} nodes={Nodes} rim={Rim} "+
                        $"buildRequest={Ms(Enqueue-Survey):F3} enqueue={Ms(Wait-Enqueue):F3} wait={Ms(Ready-Wait):F3} finish={Ms(Returned-Ready):F3}");
            }

            public void Dispose()
            {
                Current=null;
                foreach(var counter in counters)counter.Dispose();
            }
        }
    }
}
#endif
