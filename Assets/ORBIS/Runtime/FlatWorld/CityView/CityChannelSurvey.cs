using System;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain : ICityRoadSurvey
    {
        ICityGroundLimits streetGround;
        public ICityGroundLimits StreetGround => streetGround ?? this;

        // Capture only immutable projection parameters and the published
        // river geometry. A growth worker must never inspect the live town.
        void CaptureChannels(TownSettlement town)
        {
            if(town?.Site==null || town.TerrainProbeOverride!=null || town.Site.Scale<=0 ||
               !(town.WorkWorld?.Facts?.RiverCurves is FlatRiverCurves curves) || curves.SegmentCount==0)return;
            var world=town.WorkWorld;
            streetGround=new ChannelSurvey(this,town.Site,curves,world.GeographicSurface==null ? world.Facts.ShoreDistance : null);
        }

        sealed class ChannelSurvey : ICityCoastalGround
        {
            readonly CityViewTerrain terrain;
            readonly TownSite site;
            readonly FlatRiverCurves curves;

            readonly float[] shore;
            internal ChannelSurvey(CityViewTerrain terrain,TownSite site,FlatRiverCurves curves,float[] shore)
            { this.terrain=terrain; this.site=site; this.curves=curves; this.shore=shore; }

            void Project(double x,double y,out float sx,out float sy)
            {
                var loc=site.Offset(new Vector2((float)x,(float)y));
                double u=PlanetCoordinateSystem.MapU(loc);
                sx=(float)((u-Math.Floor(u))*curves.Width);
                sy=(float)Math.Clamp(PlanetCoordinateSystem.MapV(loc)*curves.Height,0,curves.Height-1e-6);
            }

            // Match SurveyTerrain's coastal threshold. Earth additionally
            // uses the detailed archipelago atlas from the original survey.
            bool Tidal(double x,double y,float sx,float sy)
            {
                if(shore==null)return terrain.IsSea(x,y);
                int i=Math.Min(curves.Width-1,(int)sx),j=Math.Min(curves.Height-1,(int)sy);
                float d=shore[j*curves.Width+i];
                if(Math.Abs(d)>2)return d>0;
                return FlatSurfaceSampling.SampleShore(shore,curves.Width,curves.Height,sx,sy)>-.015f;
            }
            public bool IsWater(double x,double y)
            {
                // The 40 m outer survey can both miss a narrow river and
                // invent a forty-metre wet square. Resolve both directions.
                Project(x,y,out float sx,out float sy);
                if(Tidal(x,y,sx,sy))return true;
                const float bank=.012f;
                return !curves.CanExcludeBank(sx,sy,bank) && curves.SampleMap(sx,sy).Distance<=bank;
            }
            public bool IsSea(double x,double y)
            {
                Project(x,y,out float sx,out float sy);
                return Tidal(x,y,sx,sy);
            }
            public bool IsSteep(double x,double y)=>terrain.IsSteep(x,y);
            public bool StopRoad(double x,double y)=>terrain.IsSteep(x,y) || IsSea(x,y);
        }
    }
}
