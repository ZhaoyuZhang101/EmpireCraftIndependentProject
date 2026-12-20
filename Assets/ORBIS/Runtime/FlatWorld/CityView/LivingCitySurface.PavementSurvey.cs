using System;
using System.Collections.Generic;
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
            readonly uint[] water;
            readonly CityStreetPaths.PavementDraft draft;
            int ready;

            internal PavementSurvey(LivingCitySurface view)
            {
                city=view.plan;
                segments=view.ownWalks;
                ground=new CityViewTerrain.GroundRevision(view.Town);
                water=new uint[Math.Min(segments.Count,24576)];
                // A dense district can now exceed 10,000 clipped walks. Match
                // the shore prefix rather than discarding all precomputed welds
                // at 8193 rows. A* still creates only its live local nodes.
                if(water.Length>=512)draft=new CityStreetPaths.PavementDraft(water.Length);
            }

            internal bool Matches(LivingCitySurface view) =>
                city==view.plan && segments==view.ownWalks && view.Town!=null && ground.Matches(view.Town);

            internal void Advance(LivingCitySurface view,bool stationary)
            {
                if(ready==water.Length)return;
                using var section=measureShore.Auto();
                // A stable view has time to survey dense multi-lane kerbs.
                // On a moving wheel keep the shorter original time slice.
                bool stable=stationary && water.Length>8192;
                long deadline=Clock.GetTimestamp()+Clock.Frequency/(stable?1200:1800);
                int end=Math.Min(ready+(stable?640:384),water.Length);
                while(ready<end)
                {
                    var (a,b,_)=segments[ready];
                    int n=CityStreetPaths.PavementSteps(a,b);
                    // The high bit marks a row actually surveyed. Very long
                    // spans and an unfinished suffix use the live predicate.
                    if(n<=31)
                    {
                        uint bits=CityStreetPaths.KnownShore;
                        bool keep=draft!=null && draft.BeginRow(ready,n);
                        var last=a;
                        for(int j=1;j<=n;j++)
                        {
                            var p=CityPoint.Lerp(a,b,j/(double)n);
                            bool wet=view.FootpathWater(last,p);
                            if(wet)bits|=1u<<(j-1);
                            if(keep)draft.Append(last,p,!wet);
                            last=p;
                        }
                        water[ready]=bits;
                    }
                    if((++ready&15)==0 && Clock.GetTimestamp()>=deadline)break;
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
                if(draft?.Rows>0)prepared=draft;
                return water;
            }
        }

        static readonly Unity.Profiling.ProfilerMarker measureShore=new("ORBIS.Footpaths.Shore");
        PavementSurvey upcomingPavement;
        float previousWalkScale;

        void StagePavement()
        {
            var ppm=frame.PixelsPerMetre;
            bool leaving=ppm<previousWalkScale;
            bool stable=ppm==previousWalkScale;
            previousWalkScale=ppm;
            if(Town==null || plan.Era<4 || ownWalks==null || ppm<2.25f ||
                Town.TerrainProbeOverride!=null || routes!=null)
            {
                upcomingPavement=null;
                return;
            }
            if(ppm>=3.2f || leaving)return;
            if(upcomingPavement==null || !upcomingPavement.Matches(this))
                upcomingPavement=new PavementSurvey(this);
            upcomingPavement.Advance(this,stable);
        }
    }
}
