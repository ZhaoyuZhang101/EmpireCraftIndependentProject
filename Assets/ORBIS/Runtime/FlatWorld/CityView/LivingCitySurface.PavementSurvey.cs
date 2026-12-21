using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Clock=System.Diagnostics.Stopwatch;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // No graph, passengers or path requests on the district map. Use a
        // small slice of a visible street frame to classify the shore under
        // each kerb. A live gate or a damaged wall is always checked later.
        sealed class PavementSurvey
        {
            readonly CityViewTerrain.GroundRevision ground;
            readonly CityViewResult city;
            readonly List<(CityPoint a,CityPoint b,float room)> segments;
            readonly List<(CityPoint a,CityPoint b)> stripes;
            readonly uint[] water;
            readonly CityStreetPaths.PavementDraft draft;
            int ready,striped;

            internal PavementSurvey(LivingCitySurface view,CityStreetPaving restored=null) :
                this(view,restored,view.plan,view.Town,view.frame.Centre) { }

            internal PavementSurvey(LivingCitySurface view,CityStreetPaving restored,
                CityViewResult map,TownSettlement town,Vector3 centre)
            {
                city=map;
                segments=restored?.Footways??view.ownWalks;
                stripes=restored?.Crossings??view.ownStripes;
                ground=new CityViewTerrain.GroundRevision(town);
                water=new uint[Math.Min(segments.Count,32768)];
                // A dense district can now exceed 10,000 clipped walks. Match
                // the shore prefix rather than discarding all precomputed welds
                // at 8193 rows. A* still creates only its live local nodes.
                if(water.Length>=512)
                {
                    // Only one survey can be active on the camera. A new
                    // survey always rechecks water and starts with no rows.
                    CityStreetPaths.PavementScratch storage=null;
                    if(water.Length>=8192 && view.retainedSheet?.Data.Footways==segments)
                    {
                        if(view.walkScratch?.Fits(water.Length)==true)
                        {
                            view.walkScratch.Clear();
#if UNITY_EDITOR
                            view.ReusedWalkBuffers++;
#endif
                        }
                        else view.walkScratch=view.TakeWalkScratch(water.Length);
                        storage=view.walkScratch;
                    }
                    draft=new CityStreetPaths.PavementDraft(water.Length,
                        new CityPoint(centre.x,centre.z),stripes?.Count??0,storage);
                }
            }

            internal void ReserveShells()=>draft?.ReserveShells();

            // An idle regional camera can approach the full street scale
            // in one tick. Only reserve empty, unregistered objects here.
            // Local weld order, closures and all A* work wait for activation.
            internal void ReserveRegionalWalks()
            {
                if(draft==null || water.Length<8192 || ready<512)return;
                draft.ReserveShells(regional:true);
                if(ready==water.Length && striped==draft.CrossingShore.Length)
                    draft.ReserveTripTable();
            }

            internal bool Matches(LivingCitySurface view) =>
                city==view.plan && segments==view.ownWalks && stripes==view.ownStripes &&
                view.Town!=null && ground.Matches(view.Town);

            internal void Advance(LivingCitySurface view,bool stationary,TownSettlement approach=null)
            {
                var town=approach??view.Town;
                int crossings=draft?.CrossingShore.Length??0;
                if(ready==water.Length && striped==crossings)
                {
                    if(stationary && water.Length>=8192)draft?.ReserveTripTable(view.workStarts!=null);
                    return;
                }
                using var section=measureShore.Auto();
                // A stable view has time to survey dense multi-lane kerbs.
                // On a moving wheel keep the shorter original time slice.
                bool stable=stationary && water.Length>8192;
                long deadline=Clock.GetTimestamp()+Clock.Frequency/(stable?750:1800);
                int end=Math.Min(ready+(stable?960:384),water.Length);
                while(ready<end)
                {
                    var (a,b,_)=segments[ready];
                    int n=CityStreetPaths.PavementSteps(a,b);
                    // The high bit marks a row actually surveyed. Very long
                    // spans and an unfinished suffix use the live predicate.
                    if(n<=31)
                    {
                        uint bits=CityStreetPaths.KnownShore;
                        bool keep=draft!=null && draft.BeginRow(ready,n,a,b);
                        var last=a;
                        for(int j=1;j<=n;j++)
                        {
                            var p=CityPoint.Lerp(a,b,j/(double)n);
                            bool wet=view.FootpathWater(last,p,city,town);
                            if(wet)bits|=1u<<(j-1);
                            if(keep)draft.Append(last,p,!wet);
                            last=p;
                        }
                        water[ready]=bits;
                    }
                    if((++ready&15)==0 && Clock.GetTimestamp()>=deadline)return;
                }
                while(ready==water.Length && striped<crossings)
                {
                    var (a,b)=stripes[striped];
                    draft.CrossingShore[striped]=view.FootpathWater(a,b,city,town)?(byte)2:(byte)1;
                    if((++striped&15)==0 && Clock.GetTimestamp()>=deadline)return;
                }
            }

            internal uint[] Consume(LivingCitySurface view,out CityStreetPaths.PavementDraft prepared)
            {
                prepared=null;
                if(!Matches(view) || ready==0)return null;
                // Joined neighbours are appended after the exact ownWalks
                // prefix. Never reuse a row against a different sheet.
                if(view.footways!=segments && (view.footways!=view.combinedWalks ||
                   view.footways==null || view.footways.Count<segments.Count || view.localWalksChanged))return null;
                if(striped!=0 && view.crossings!=stripes && (view.crossings!=view.combinedStripes ||
                   view.crossings==null || view.crossings.Count<stripes.Count || view.localWalksChanged))return null;
                if(draft?.Rows>0)prepared=draft;
                return water;
            }
        }

        static readonly Unity.Profiling.ProfilerMarker measureShore=new("ORBIS.Footpaths.Shore");
        PavementSurvey upcomingPavement;
        CityStreetPaths.PavementScratch walkScratch;
#if UNITY_EDITOR
        internal int ReusedWalkBuffers {get;private set;}
        internal int WorkerWalkBuffers {get;private set;}
#endif
        float previousWalkScale;
        Task<CityStreetPaths.PavementScratch> waitingWalkScratch;

        // The coarse worker now knows the exact number of rows. Reserve
        // plain number arrays while the camera creates the first mesh.
        // No reference to the camera, graph or world enters the callback.
        static CityStreetPaths.PavementScratch NewWalkScratch(Task<CityStreetPaving> sheet)
        {
            if(!sheet.IsCompletedSuccessfully)return null;
            int rows=Math.Min(sheet.Result.Footways.Count,32768);
            return rows>=8192 ? new CityStreetPaths.PavementScratch(rows) : null;
        }

        CityStreetPaths.PavementScratch TakeWalkScratch(int rows)
        {
            var work=waitingWalkScratch;
            waitingWalkScratch=null;
            if(work?.IsCompletedSuccessfully==true && work.Result?.Fits(rows)==true)
            {
#if UNITY_EDITOR
                WorkerWalkBuffers++;
#endif
                return work.Result;
            }
            // Never wait on a reserve. A direct jump, cancellation or a
            // different sheet still gets its original synchronous path.
            return new CityStreetPaths.PavementScratch(rows);
        }

        void EndPavementSurvey()
        {
            upcomingPavement=null;
            if(walkScratch!=null && !walkScratch.Fits(Math.Min(retainedSheet?.Data.Footways.Count??0,32768)))
                walkScratch=null;
        }

        // A retained sheet is already immutable. Reserve the empty value
        // arrays on the restore request, away from the next frame's mesh
        // upload. StagePavement still checks the live plan and ground before
        // the first sample. No graph or A* work item exists on this path.
        void ReserveRestoredPavement(CityStreetPaving restored)
        {
            if(districtOwner!=null || Town==null || Town.TerrainProbeOverride!=null ||
                routes!=null || plan.Era<4 || restored.Footways.Count<8192 ||
                frame.PixelsPerMetre<2.25f || frame.PixelsPerMetre>=3.2f)return;
            upcomingPavement=new PavementSurvey(this,restored);
        }

#if ENABLE_MONO && !ENABLE_IL2CPP && (UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN)
        // The first visit otherwise compiles several substantial methods in
        // the same frames that register the graph, start trips and admit the
        // first households. Resolve one entry per quiet approach frame, once
        // per managed domain. On Windows Mono PrepareMethod is a no-op.
        // Resolving the handle compiles the body without invoking it. No
        // pointer is retained or called, and the regular path works without it.
        static class StreetCode
        {
            static readonly (Type owner,string method)[] steps =
            {
                (typeof(CityStreetPaths),null),
                (typeof(CityStreetPaths),nameof(CityStreetPaths.Step)),
                (typeof(CityStreetPaths),nameof(CityStreetPaths.WorkTo)),
                (typeof(CityStreetTransit),null),
                (typeof(CityStreetTransit),nameof(CityStreetTransit.Step)),
                (typeof(LivingCitySurface),nameof(EnterService)),
                (typeof(LivingCitySurface),nameof(TickCommute)),
                (typeof(LivingCitySurface),nameof(Census)),
                (typeof(LivingCitySurface),nameof(QueueOnStreet)),
                (typeof(TownCrowdResident),null),
                (typeof(TownCrowdResident),nameof(TownCrowdResident.ComputeScheduledState)),
                (typeof(TownCrowdRoute),nameof(TownCrowdRoute.SampleLocal)),
                (typeof(LivingCitySurface),nameof(YieldToTraffic)),
                (typeof(LivingCitySurface),nameof(ApproachCorner)),
                (typeof(LivingCitySurface),nameof(PrepareLeisure))
            };
            static int cursor;
            internal static void Advance()
            {
                if(cursor>=steps.Length)return;
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.DeclaredOnly;
                var (owner,name)=steps[cursor++];
                try
                {
                    if(name==null)
                    {
                        foreach(var ctor in owner.GetConstructors(flags))ctor.MethodHandle.GetFunctionPointer();
                    }
                    else owner.GetMethod(name,flags)?.MethodHandle.GetFunctionPointer();
                }
                catch(Exception ex)
                {
                    cursor=steps.Length;
                    Debug.LogWarning("Street routines will load on demand. "+ex.Message);
                }
            }
        }
#endif

        void StagePavement()
        {
            var ppm=frame.PixelsPerMetre;
            bool leaving=ppm<previousWalkScale;
            bool stable=ppm==previousWalkScale;
            previousWalkScale=ppm;
            if(Town==null || plan.Era<4 || ownWalks==null || ppm<2.25f ||
                Town.TerrainProbeOverride!=null || routes!=null)
            {
                if(upcomingPavement!=null)EndPavementSurvey();
                return;
            }
            if(ppm>=3.2f || leaving)return;
            if(upcomingPavement==null || !upcomingPavement.Matches(this))
                upcomingPavement=new PavementSurvey(this);
            upcomingPavement.Advance(this,stable);
            if(stable && districtOwner==null)
            {
                upcomingPavement.ReserveShells();
#if ENABLE_MONO && !ENABLE_IL2CPP && (UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN)
                if(modelFrame!=Time.frameCount && Time.unscaledDeltaTime<.020f)StreetCode.Advance();
#endif
            }
        }
    }
}
