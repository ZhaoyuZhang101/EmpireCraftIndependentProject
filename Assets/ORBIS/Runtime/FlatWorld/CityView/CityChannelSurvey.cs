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

        sealed partial class ChannelSurvey : ICityCoastalGround, ICityStreetGround
        {
            readonly CityViewTerrain terrain;
            readonly TownSite site;
            readonly FlatRiverCurves curves;

            readonly float[] shore;
            internal ChannelSurvey(CityViewTerrain terrain,TownSite site,FlatRiverCurves curves,float[] shore)
            { this.terrain=terrain; this.site=site; this.curves=curves; this.shore=shore; }

            internal ChannelSurvey Bind(CityViewTerrain ground) => new ChannelSurvey(ground,site,curves,shore);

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
                return FlatSurfaceSampling.SampleShore(shore,curves.Width,curves.Height,sx,sy)>-BankMargin;
            }

            // Cache only negative tests. Roads, lots and raster pixels ask
            // for the same neighbourhood millions of times. A square near
            // either bank still takes the full point sample for that bank.
            const int Side=128,Pitch=8;
            const byte Surveyed=1,NoSea=2,NoRiver=4;
            static readonly float BankMargin=FlatWaterGeometry.SurveyBank;
            byte[] panels,districtPanels,outerPanels;

            byte Panel(double x,double y)
            {
                // The 8 m neighbourhood ends just 512 m from the centre.
                // Bound the suburbs with two more 16 KiB negative caches.
                // Any square near a bank still takes the exact point query.
                double radius=Math.Max(Math.Abs(x),Math.Abs(y));
                if(radius<Side*Pitch*.5)return Lookup(ref panels,Pitch,x,y);
                if(radius<Side*Pitch*2)return Lookup(ref districtPanels,Pitch*4,x,y);
                if(radius<Side*Pitch*8)return Lookup(ref outerPanels,Pitch*16,x,y);
                return 0;
            }

            byte Lookup(ref byte[] cache,int pitch,double x,double y)
            {
                int i=(int)Math.Floor(x/pitch)+Side/2,j=(int)Math.Floor(y/pitch)+Side/2;
                // Lazy allocation leaves an unvisited town's survey small.
                // Races compute the same byte from immutable source data.
                var data=cache??=new byte[Side*Side];
                int index=j*Side+i;
                byte result=data[index];
                if(result!=0)return result;
                result=SurveyPanel((i-Side/2+.5)*pitch,(j-Side/2+.5)*pitch,pitch);
                data[index]=result;
                return result;
            }

            byte SurveyPanel(double x,double y,int pitch)
            {
                Project(x,y,out float u,out float v);
                int w=curves.Width,h=curves.Height;
                // A unit-sphere exponential cannot stretch the half diagonal.
                // Pad float rounding and use the least cosine within that disc
                // to bound all longitudes. Fall back at the poles and seam.
                double radius=pitch*.708*site.Scale+1e-6;
                double latitude=Math.Abs(v/h-.5)*Math.PI+radius+1e-5;
                if(latitude>=1.48)return Surveyed;
                double dx=radius*w/(2*Math.PI*Math.Cos(latitude))+w*1e-6;
                double dy=radius*h/Math.PI+h*1e-6;
                float x0=(float)(u-dx),x1=(float)(u+dx),y0=(float)(v-dy),y1=(float)(v+dy);
                if(x0<.5f || y0<.5f || x1>=w-.5f || y1>=h-.5f)return Surveyed;
                byte result=Surveyed;
                if(curves.CanExcludeBank(x0,y0,x1,y1,BankMargin))result|=NoRiver;
                if(shore==null)return result;
                // Minmod Hermite interpolation stays between adjacent centres.
                // The detail term adds at most .045 before testing the survey margin.
                int top=(int)(y1-.5f)+1,right=(int)(x1-.5f)+1;
                for(int row=(int)(y0-.5f);row<=top;row++)
                    for(int col=(int)(x0-.5f);col<=right;col++)
                        if(shore[row*w+col]>=-.07f)return result;
                return (byte)(result|NoSea);
            }

            public bool IsWater(double x,double y)
            {
                byte panel=Panel(x,y);
                if(shore==null)
                {
                    if(terrain.IsSea(x,y))return true;
                    panel|=NoSea;
                }
                if((panel&(NoSea|NoRiver))==(NoSea|NoRiver))return false;
                Project(x,y,out float sx,out float sy);
                if((panel&NoSea)==0 && Tidal(x,y,sx,sy))return true;
                return (panel&NoRiver)==0 && FlatWaterGeometry.SurveyedRiver(curves,sx,sy);
            }
            public bool IsSea(double x,double y)
            {
                if(shore==null)return terrain.IsSea(x,y);
                if((Panel(x,y)&NoSea)!=0)return false;
                Project(x,y,out float sx,out float sy);
                return Tidal(x,y,sx,sy);
            }
            // IsWater already tests the tidal margin. Avoid projecting the
            // same shore point twice when a side street cannot ford a river.
            public bool BlocksStreet(double x,double y)=>terrain.IsSteep(x,y) || IsWater(x,y);
            public bool IsSteep(double x,double y)=>terrain.IsSteep(x,y);
            public bool StopRoad(double x,double y)=>terrain.IsSteep(x,y) || IsSea(x,y);
        }
    }
}
