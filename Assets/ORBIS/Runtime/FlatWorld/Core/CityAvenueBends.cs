using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // A bay or a change of planning grid can clip both avenues
        // before the same corner. Round the turn wherever it fits. A
        // narrow strip of dry bank can instead carry a two-lane street.
        int CompleteAvenueBends(CityGrowth city,CityParcelIndex built)
        {
            var g=city.Graph;
            if(g.Survey==null || city.Site.Twins.Length!=0 || city.Walls.Count==0)return 0;
            foreach(var wall in city.Walls)if(!wall.Demolished)return 0;
            const StreetClass kind=StreetClass.Arterial;
            double half=g.PavedHalfWidth(kind),reach=Math.Min(72,half*9);
            CityParcelIndex parcels=null;
            int count=0,original=g.Nodes.Count;
            for(int start=0;start<original;start++)
            {
                if(g.Degree(start)!=1)continue;
                StreetEdge stem=null;
                foreach(int id in g.Nodes[start].Edges)
                    if(g.Edges[id].Alive){stem=g.Edges[id];break;}
                if(stem==null || !Eligible(stem,start))continue;
                var a=g.P(start);var u=(a-Back(stem,start)).Normalized;
                CityPoint[] chosen=null;
                StreetClass width=kind;
                double best=reach;
                foreach(int id in g.EdgesNear(a,a,reach))
                {
                    var peer=g.Edges[id];
                    if(peer==stem || peer.Class!=kind || peer.Era<4 || peer.Bridge)continue;
                    int end=g.Degree(peer.A)==1?peer.A:peer.B;
                    if(end<=start || g.Degree(end)!=1 || !Eligible(peer,end))continue;
                    var b=g.P(end);var v=(b-Back(peer,end)).Normalized;
                    double distance=(b-a).Length;
                    if(distance>=best || Math.Abs(CityPoint.Dot(u,v))>.18)continue;
                    double cross=CityPoint.Cross(u,v);
                    double x=CityPoint.Cross(b-a,v)/cross;
                    double y=CityPoint.Cross(b-a,u)/cross;
                    if(Math.Min(x,y)<half*1.55)continue;
                    var line=Round(a,b,u,v,x,y);
                    if(Free(line,stem,peer,kind))width=kind;
                    else
                    {
                        if(!NearWater(line))continue;
                        line=FollowBank(a,b,u,v,stem,peer);
                        if(line==null)continue;
                        width=StreetClass.Street;
                    }
                    chosen=line;best=distance;
                }
                if(chosen!=null && g.JoinAvenues(chosen,width,(byte)city.Era))count++;
            }
            return count;

            CityPoint Back(StreetEdge e,int end)=>g.P(e.A==end?e.B:e.A);
            bool Eligible(StreetEdge e,int end)=>e.Class==kind && e.Era>=4 && !e.Bridge &&
                g.Degree(e.A==end?e.B:e.A)>=2;

            CityPoint[] Round(CityPoint a,CityPoint b,CityPoint u,CityPoint v,double x,double y)
            {
                // Use the same setback on each side, with a straight lead
                // on the longer arm. Six chords leave no visible sharp kink.
                double r=Math.Min(Math.Min(x,y),half*3);
                var p=x-r>1?a+u*(x-r):a;
                var q=y-r>1?b+v*(y-r):b;
                var line=new List<CityPoint>(9){a};
                if(x-r>1)line.Add(p);
                double angle=Math.Acos(-CityPoint.Dot(u,v));
                double control=r*(4.0/3)*Math.Tan(angle*.25)/Math.Tan(angle*.5);
                var c=p+u*control;var d=q+v*control;
                for(int j=1;j<6;j++)
                {
                    double t=j/6.0,s=1-t;
                    line.Add(p*(s*s*s)+c*(3*t*s*s)+d*(3*s*t*t)+q*(t*t*t));
                }
                line.Add(q);
                if(y-r>1)line.Add(b);
                return line.ToArray();
            }

            bool NearWater(CityPoint[] turn)
            {
                var shore=(g.Survey as ICityRoadSurvey)?.StreetGround??g.Survey;
                foreach(var p in turn)
                    if(shore.IsWater(p.X,p.Y) || g.Survey.IsWater(p.X,p.Y) ||
                        city.Site.Terrain?.IsWater(p.X,p.Y)==true)return true;
                return false;
            }

            CityPoint[] FollowBank(CityPoint a,CityPoint b,CityPoint u,CityPoint v,StreetEdge stem,StreetEdge peer)
            {
                const StreetClass local=StreetClass.Street;
                var normal=(b-a).Normalized.Perp;
                if(CityPoint.Dot(u,normal)>0)normal*= -1;
                int steps=Math.Max(4,(int)Math.Ceiling((b-a).Length/6));
                var line=new CityPoint[steps+1];
                for(int i=0;i<=8;i++)
                {
                    var lift=normal*(i*.125*g.PavedHalfWidth(local));
                    for(int k=0;k<=steps;k++)
                    {
                        double t=k/(double)steps;
                        line[k]=CityPoint.Lerp(a,b,t)+lift*(4*t*(1-t));
                    }
                    if(CityPoint.Dot((line[1]-a).Normalized,u)<-.06 ||
                       CityPoint.Dot((line[steps-1]-b).Normalized,v)<-.06)break;
                    if(Free(line,stem,peer,local))return line;
                }
                return null;
            }

            bool Free(CityPoint[] line,StreetEdge stem,StreetEdge peer,StreetClass paving)
            {
                if(parcels==null)
                {
                    parcels=new CityParcelIndex();
                    foreach(var plot in Lots)if(plot.Outline?.Count>=3)parcels.Add(plot.Outline.ToArray());
                }
                double verge=g.PavedHalfWidth(paving)+.55;
                for(int j=1;j<line.Length;j++)
                {
                    var a=line[j-1];var b=line[j];
                    if(built.Blocked(a,b,verge) || parcels.Blocked(a,b,verge) ||
                        g.Reserves?.Blocked(a,b,verge)==true || heritageIndex?.Blocked(a,b,verge)==true ||
                        city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<30 ||
                        !CityAvenueConnections.DryShoulders(g,a,b,paving))return false;
                    foreach(int id in g.EdgesNear(a,b,verge+18))
                    {
                        var e=g.Edges[id];
                        if(e==stem || e==peer)continue;
                        var left=g.PA(e);var right=g.PB(e);
                        double gap=verge+g.PavedHalfWidth(e.Class);
                        if(CityGeometry.Intersect(a,b,left,right,out _,out _) ||
                            CityGeometry.SegmentDistance(left,a,b,out _)<gap ||
                            CityGeometry.SegmentDistance(right,a,b,out _)<gap ||
                            CityGeometry.SegmentDistance(a,left,right,out _)<gap ||
                            CityGeometry.SegmentDistance(b,left,right,out _)<gap)return false;
                    }
                    var edge=(b-a).Normalized.Perp*verge;
                    int steps=(int)Math.Ceiling((b-a).Length);
                    for(int k=0;k<=steps;k++)
                    for(int side=-2;side<=2;side++)
                    {
                        var at=CityPoint.Lerp(a,b,(double)k/steps)+edge*(.5*side);
                        if(!city.Field.Inside(at) || !Dry(g.Survey,at) ||
                           city.Site.Terrain is ICityGroundLimits region && region!=g.Survey && !Dry(region,at) ||
                           g.Survey is ICityRoadSurvey detail && detail.StreetGround!=null &&
                           detail.StreetGround!=g.Survey && !Dry(detail.StreetGround,at))return false;
                    }
                }
                return true;
            }

            bool Dry(ICityGroundLimits map,CityPoint at)=>!map.StopRoad(at.X,at.Y) &&
                !map.IsWater(at.X,at.Y) && !map.IsSteep(at.X,at.Y);
        }
    }
}
