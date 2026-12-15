using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Additional rights of way can cross a village's administrative boundary.
    // Take their chart-space snapshots before the background survey starts.
    public sealed partial class CitySite
    {
        List<(CityPoint a,CityPoint b,double radius)> restrictions;

        public void ReserveRightOfWay(CityPoint a,CityPoint b,double halfWidth)
        {
            if(!(halfWidth>0) || double.IsInfinity(a.X+a.Y+b.X+b.Y+halfWidth) || double.IsNaN(a.X+a.Y+b.X+b.Y+halfWidth))return;
            (restrictions??=new List<(CityPoint,CityPoint,double)>()).Add((a,b,halfWidth));
        }

        public bool Interferes(CityPoint[] outline)
        {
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
