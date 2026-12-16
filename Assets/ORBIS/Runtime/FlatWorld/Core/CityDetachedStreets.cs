using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // A clipped grid can leave a T by itself. A remnant of a rural
        // winding lane can even have several bends before reaching a rail
        // crossing. The number of junctions doesn't prove either has access.
        // Finish at publication time, after the bridge and address surveys.
        int RetireDetachedStreets(CityGrowth city,CityParcelIndex property)
        {
            if(city.Site.Twins.Length!=0)return 0;
            var g=city.Graph;
            var seen=new bool[g.Nodes.Count];
            var nodes=new List<int>();
            var parts=new List<int>(8);
            int retired=0;
            foreach(var first in g.Edges)
            {
                if(!first.Alive || first.Class==StreetClass.Rail || seen[first.A])continue;
                nodes.Clear();parts.Clear();
                seen[first.A]=true;nodes.Add(first.A);
                bool keep=false;
                double length=0;
                for(int i=0;i<nodes.Count;i++)
                {
                    int n=nodes[i];
                    foreach(int id in g.Nodes[n].Edges)
                    {
                        var e=g.Edges[id];
                        if(!e.Alive || e.Class==StreetClass.Rail)continue;
                        int next=e.A==n?e.B:e.A;
                        if(!seen[next]){seen[next]=true;nodes.Add(next);}
                        if(keep || e.A!=n)continue;
                        // Leave founded axes, historical wards, through
                        // roads, spans and large separate districts intact.
                        if(e.Bridge || e.Class>=StreetClass.Trunk || parts.Count==8 ||
                           !(e.Era>=4 || e.Era==1 && e.Class==StreetClass.Lane))
                        {keep=true;continue;}
                        length+=CityPoint.Distance(g.PA(e),g.PB(e));
                        if(length>240){keep=true;continue;}
                        parts.Add(id);
                    }
                }
                // A closed circuit bounds a block even before it is built.
                if(keep || parts.Count>=nodes.Count)continue;
                foreach(int id in parts)
                    if(Serves(g.Edges[id])){keep=true;break;}
                if(keep)continue;
                foreach(int id in parts)g.Edges[id].Alive=false;
                retired+=parts.Count;
            }
            return retired;

            bool Serves(StreetEdge e)
            {
                var a=g.PA(e);var b=g.PB(e);
                double reach=g.PavedHalfWidth(e.Class)+11;
                bool Near(CityPoint p,double d)=>CityGeometry.SegmentDistance(p,a,b,out _)<d;
                if(Near(city.Site.Centre,32) || property.Blocked(a,b,reach) ||
                   heritageIndex?.Blocked(a,b,reach)==true || g.Reserves?.Blocked(a,b,reach)==true ||
                   city.Station.HasValue && Near(city.Station.Value,57))return true;
                // Keep the working end of a long narrow shed, even if the
                // short side of the eave falls outside the kerb test. Only
                // tiny detached candidates reach this secondary check.
                foreach(var lot in Lots)
                    foreach(var unit in lot.Buildings)
                        if(Near(unit.Centre,reach+.55*System.Math.Max(unit.Width,unit.Depth)))return true;
                foreach(var gate in PreservedGates)
                    if(Near(gate.Origin,22) || Near(gate.Position,22))return true;
                foreach(var wall in city.Walls)
                {
                    // A detached industrial stem can be aimed at the old
                    // ring but awaiting a legal crossing or a clear plot.
                    // Preserve its entire district within ordinary approach
                    // range, including when the current survey was refused.
                    if(e.Class==StreetClass.Arterial && wall.RingStreet!=null)
                        foreach(var p in wall.RingStreet)if(Near(p,142))return true;
                    if(!wall.Demolished)
                        foreach(var gate in wall.Gates)if(Near(gate,22))return true;
                    foreach(var path in wall.VillageRoads)
                    {
                        double guard=reach+path.HalfWidth;
                        if(Near(path.A,guard) || Near(path.B,guard) ||
                           CityGeometry.SegmentDistance(a,path.A,path.B,out _)<guard ||
                           CityGeometry.SegmentDistance(b,path.A,path.B,out _)<guard ||
                           CityGeometry.Intersect(a,b,path.A,path.B,out _,out _))return true;
                    }
                }
                return false;
            }
        }
    }
}
