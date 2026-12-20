using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Additional rights of way can cross a village's administrative boundary.
    // Take their chart-space snapshots before the background survey starts.
    public sealed partial class CitySite
    {
        List<(CityPoint a,CityPoint b,double radius)> restrictions;

        // A rotated field can surround an unowned tile even when all four
        // corners belong to the farm. Prove coverage with enclosing discs.
        // Only split boxes near a boundary, along the longer side first.
        internal static bool HoldsRectangle(ICityDistrict district,CityPoint centre,CityPoint u,CityPoint v,
            Func<CityPoint,double,bool> province=null)
        {
            if(district==null && province==null)return true;
            double extent=Math.Max((u+v).Length,(u-v).Length);
            if(double.IsNaN(extent) || double.IsInfinity(extent))return false;
            if(district?.ContainsDisc(centre.X,centre.Y,extent+.03)!=false &&
               province?.Invoke(centre,extent+.03)!=false)return true;
            if(extent<.18 || district?.Contains(centre.X,centre.Y)==false ||
               province?.Invoke(centre,0)==false)return false;
            if(CityPoint.Dot(v,v)>CityPoint.Dot(u,u))(u,v)=(v,u);
            var half=u*.5;
            return HoldsRectangle(district,centre-half,half,v,province) &&
                   HoldsRectangle(district,centre+half,half,v,province);
        }

        internal bool HoldsParcel(CityPoint[] shape)=>District==null ||
            shape is {Length:4} &&
            HoldsRectangle(District,(shape[0]+shape[2])*.5,(shape[1]-shape[0])*.5,(shape[3]-shape[0])*.5);

        internal bool HoldsLane(CityPoint a,CityPoint b,double width)=>District==null ||
            HoldsRectangle(District,(a+b)*.5,(b-a)*.5,(b-a).Normalized.Perp*width);

        public void ReserveRightOfWay(CityPoint a,CityPoint b,double halfWidth)
        {
            if(!(halfWidth>0) || double.IsInfinity(a.X+a.Y+b.X+b.Y+halfWidth) || double.IsNaN(a.X+a.Y+b.X+b.Y+halfWidth))return;
            (restrictions??=new List<(CityPoint,CityPoint,double)>()).Add((a,b,halfWidth));
        }

        // A station on a planned market road can fall inside a long chord,
        // well before its far endpoint. Honour funded approaches and shared
        // openings even when a neighbouring sheet has not yet been printed.
        internal bool PlannedExit(CityPoint tip,double clearance)
        {
            if(District?.ContainsDisc(tip.X,tip.Y,clearance)==false)return true;
            foreach(var twin in Twins)
                if((twin.Centre-tip).Length<clearance+12)return true;
            if(restrictions!=null)
                foreach(var (a,b,radius) in restrictions)
                    if(CityGeometry.SegmentDistance(tip,a,b,out _)<radius+clearance)return true;
            foreach(var path in Trunks)
                for(int i=1;i<path.Length;i++)
                    if(CityGeometry.SegmentDistance(tip,path[i-1],path[i],out _)<clearance+5)return true;
            return false;
        }

        public bool Interferes(CityPoint[] outline)
        {
            if(!HoldsParcel(outline))return true;
            if(restrictions==null)return false;
            double left=double.MaxValue,right=double.MinValue,bottom=double.MaxValue,top=double.MinValue;
            foreach(var p in outline)
            {
                left=Math.Min(left,p.X); right=Math.Max(right,p.X);
                bottom=Math.Min(bottom,p.Y); top=Math.Max(top,p.Y);
            }
            foreach(var (a,b,radius) in restrictions)
            {
                double r=radius+CityLayout.FieldVerge;
                if(Math.Max(a.X,b.X)<left-r || Math.Max(a.Y,b.Y)<bottom-r ||
                    Math.Min(a.X,b.X)>right+r || Math.Min(a.Y,b.Y)>top+r)continue;
                if(CityGeometry.TouchesParcel(a,b,r,outline))return true;
            }
            return false;
        }
    }

    public sealed partial class CityLayout
    {
        static bool FieldAccess(CityGrowth city,CityPoint[] outline)
        {
            if(city.Site.Interferes(outline) || OnRoad(city.Graph,outline,FieldVerge))return false;
            // A bridge's handrails, raised landing and waiting area extend
            // outside an ordinary strip of pavement, even at an oblique ford.
            foreach(var edge in city.Graph.Edges)
            {
                if(!edge.Alive || !edge.Bridge)continue;
                var a=city.Graph.PA(edge); var b=city.Graph.PB(edge);
                var v=(b-a).Normalized*2.5;
                if(CityGeometry.TouchesParcel(a-v,b+v,city.Graph.PavedHalfWidth(edge.Class)+1.45,outline))return false;
            }
            foreach(var wall in city.Walls)
            {
                if(wall.Demolished)continue;
                double radius=wall.Era<=1?5.4:7;
                foreach(var gate in wall.Gates)
                    if(CityGeometry.TouchesParcel(gate,gate,radius,outline))return false;
            }
            return true;
        }
    }
}
