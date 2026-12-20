using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        int lastPioneerSurvey=-1;
        int lastPioneerCorridor, lastPioneerNeighbours;

        // A paid street does not instantiate the old transit renderer. Survey
        // the same 23 m outer grid on a working shift before issuing timber.
        // Keep the plan (including unopened parcels) in the existing save.
        void SurveyPioneerBlocks()
        {
            if(!CanExpandUrbanRings || !UsesPaidStreets || ModernPlannedBlockCount>0 ||
                FortificationWork<TownFortifications.TotalWork)return;
            EnsureExpansionSurvey();
            // A landlocked site may have no legal outer plots. Retry it when
            // the terrain survey, neighbours or regional right of way changes.
            if(lastPioneerSurvey==ExpansionLayoutGeneration && lastPioneerCorridor==ExternalCorridorRevision &&
                lastPioneerNeighbours==NeighborRevision)return;
            lastPioneerSurvey=ExpansionLayoutGeneration;
            lastPioneerCorridor=ExternalCorridorRevision;
            lastPioneerNeighbours=NeighborRevision;

            const float pitch=23, half=9.8f;
            var belt=ExpansionRings[1].Layout;
            var plots=new List<Vector2>();
            for(int x=-4;x<4;x++)
            for(int y=-4;y<4;y++)
            {
                var p=new Vector2((x+.5f)*pitch,(y+.5f)*pitch);
                float a=Mathf.Atan2(p.y,p.x),r=p.magnitude;
                if(r<belt.RadiusAt(a)+16 || r+half>ModernOuterRadiusAt(a) ||
                    PointHitsExternalCorridor(p,half*1.42f) || !IsDryExpansionBox(p,half,half))continue;
                // Reserve the whole farm plot even if it has not been paid yet.
                bool clear=true;
                foreach(var f in Farmsteads)
                    if(f.Dry && ((p-f.Field).sqrMagnitude<400 || (p-f.House).sqrMagnitude<256))
                    { clear=false;break; }
                if(!clear || !IsUrbanDrySegment(Vector2.zero,p))continue;
                plots.Add(p);
            }
            if(plots.Count==0)return;
            plots.Sort((a,b)=>{
                int distance=a.sqrMagnitude.CompareTo(b.sqrMagnitude);
                if(distance!=0)return distance;
                int column=a.x.CompareTo(b.x);
                return column!=0 ? column : a.y.CompareTo(b.y);
            });
            // The detailed demo budgets 18 / 13 units per superblock. In
            // the calendar each unit is a normal daylight shift at the equator.
            var work=new float[plots.Count];
            for(int i=0;i<work.Length;i++)
                work[i]=(TowerKind(i)==CityBuildingKind.Highrise?18:13)*FlatWorldApp.CalendarSecondsPerDay*.5f;
            RegisterModernMasterplan(plots.ToArray(),work);
        }
    }
}
