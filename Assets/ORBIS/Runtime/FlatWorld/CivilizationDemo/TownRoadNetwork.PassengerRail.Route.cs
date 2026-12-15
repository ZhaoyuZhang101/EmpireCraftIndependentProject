using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        // Survey distance is the timetable. A published station throat can be
        // several cells from the original city centre. Changing the last mile
        // must never move a paused train hundreds of km down the trunk.
        float[] railChainage;
        internal void MarkPassengerKilometres(IntercityRailLink line)
        {
            int last=line.Tiles.Count-1;
            if(last<3 || rows.Length<3)return;
            var marks=railChainage=new float[last+1];
            marks[last]=1;
            int previous=0;
            // The centre of a rounded bend is no longer a row. Find the
            // nearest point of the actual ribbon in each surveyed cell.
            int row=1;
            for(int i=1;i<last;i++)
            {
                int tile=line.Tiles[i];
                int k=row;
                while(k<rows.Length-1 && TileAt(rows[k].Center)!=tile)k++;
                if(k>=rows.Length-1)continue;
                var target=PlanetCoordinateSystem.FromMapUV((tile%world.Width+.5)/world.Width,
                    (tile/world.Width+.5)/world.Height);
                double best=double.MaxValue;
                int nearest=k;
                do
                {
                    double error=TownRoadNetwork.Separation(rows[k].Center,target);
                    if(error<best){best=error;nearest=k;}
                    k++;
                }
                while(k<rows.Length-1 && TileAt(rows[k].Center)==tile);
                marks[i]=(float)(rows[nearest].Distance/length);
                row=k;
                Fill(previous,i);previous=i;
            }
            Fill(previous,last);

            void Fill(int start,int end)
            {
                for(int i=start+1;i<end;i++)
                    marks[i]=Mathf.Lerp(marks[start],marks[end],
                        (float)((line.DistanceKm[i]-line.DistanceKm[start])/
                            Math.Max(1e-8,line.DistanceKm[end]-line.DistanceKm[start])));
            }
        }

        internal float PassengerChainage(IntercityRailRun run,float margin)
        {
            if(railChainage==null)
                return Mathf.Lerp(margin,1-margin,run.Reverse?1-run.Progress:run.Progress);
            var km=run.Link.DistanceKm;
            int left=0,right=km.Count-1;
            double at=run.KmFromA;
            while(left+1<right)
            {
                int middle=(left+right)>>1;
                if(km[middle]<=at)left=middle;else right=middle;
            }
            // Only the terminal segment takes a consist's stopping allowance.
            float a=Mathf.Clamp(railChainage[left],margin,1-margin);
            float b=Mathf.Clamp(railChainage[right],margin,1-margin);
            return Mathf.Lerp(a,b,(float)((at-km[left])/Math.Max(1e-8,km[right]-km[left])));
        }
    }
}
