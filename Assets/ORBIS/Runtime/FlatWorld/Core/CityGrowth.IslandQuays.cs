using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        bool inspectedIslandQuays;

        // A radial survey can miss a short strait entirely when its normal
        // points away from town. At the start of the last era, also look
        // from real streets of an established, disconnected factory grid.
        // This runs before subdivision, never over published house plots.
        internal bool JoinIslandQuays()
        {
            var g=Graph;
            if(inspectedIslandQuays || Era!=5 || Site.Twins.Length!=0 ||
               Site.Terrain is not ICityRoadSurvey || g.Survey is not ICityCoastalGround coast)return false;
            inspectedIslandQuays=true;
            var district=new int[g.Nodes.Count];
            int home=-1;
            double nearest=double.PositiveInfinity;
            foreach(var n in g.Nodes)
            {
                int i=district[n.Id]=n.Id;
                if(g.StreetDegree(i)==0 || (n.P-C).Length>=nearest)continue;
                home=i;nearest=(n.P-C).Length;
            }
            if(home<0)return false;
            int Root(int n)
            {
                while(district[n]!=n)n=district[n]=district[district[n]];
                return n;
            }
            foreach(var e in g.Edges)
                if(e.Alive && e.Class!=StreetClass.Rail)district[Root(e.A)]=Root(e.B);
            int main=Root(home);
            const StreetClass kind=StreetClass.Arterial;
            double half=g.PavedHalfWidth(kind),spacing=CityBridgeLandings.Spacing(g);
            double best=double.PositiveInfinity;
            CityPoint from=default,to=default;
            bool Clear(CityPoint a,CityPoint b)
            {
                if(g.Reserves?.Blocked(a,b,half+.5)==true ||
                   Station.HasValue && CityGeometry.SegmentDistance(Station.Value,a,b,out _)<40)return false;
                foreach(int id in g.EdgesNear(a,b,spacing))
                {
                    var e=g.Edges[id];var u=g.PA(e);var v=g.PB(e);
                    if(e.Bridge && (CityGeometry.SegmentDistance(a,u,v,out _)<spacing ||
                       CityGeometry.SegmentDistance(b,u,v,out _)<spacing))return false;
                    if(CityGeometry.Intersect(a,b,u,v,out double s,out _) && s>.0001 && s<.9999 ||
                       CityGeometry.SegmentDistance(u,a,b,out s)<CityStreetGraph.NodeEps && s>.0001 && s<.9999 ||
                       CityGeometry.SegmentDistance(v,a,b,out s)<CityStreetGraph.NodeEps && s>.0001 && s<.9999)
                        return false;
                }
                return true;
            }

            foreach(var e in g.Edges)
            {
                if(!e.Alive || e.Era!=4 || e.Bridge || e.Class!=StreetClass.Street ||
                   Root(e.A)==main || g.StreetDegree(e.A)<3 && g.StreetDegree(e.B)<3)continue;
                var a=g.PA(e);var b=g.PB(e);var quay=(b-a).Normalized;
                double len=(b-a).Length,neck=half+g.PavedHalfWidth(e.Class)+5;
                if(len<Math.Max(80,2*neck))continue;
                foreach(int id in g.EdgesNear(a,b,394))
                {
                    var road=g.Edges[id];
                    if(road.Class!=kind || road.Bridge || Root(road.A)!=main)continue;
                    Offer(road.A);Offer(road.B);
                    void Offer(int node)
                    {
                        if(g.Degree(node)!=2 || g.StreetDegree(node)!=2)return;
                        var p=g.P(node);
                        double d=CityGeometry.SegmentDistance(p,a,b,out double t);
                        if(d>394 || d>=best || d<36)return;
                        double station=Math.Clamp(t*len,neck,len-neck);
                        for(int k=0;k<=6;k++)
                        {
                            double shift=(k+1)/2*(k%2==0?-6:6);
                            if(station+shift<neck || station+shift>len-neck)continue;
                            var q=a+quay*(station+shift);
                            double distance=(p-q).Length;
                            var axis=(q-p).Normalized;
                            double cost=distance+Math.Abs(CityPoint.Dot(axis,quay))*24;
                            if(cost>=best || distance>394 ||
                               !CityBridgeLandings.Accepts(g,node,default,axis,true) ||
                               !CityBridgeLandings.Accepts(g,-1,quay,axis*(-1),true))continue;
                            // Ignore dry gaps and landings without a single
                            // continuous marine channel between the streets.
                            double start=-1,end=-1;
                            for(double at=2;at<distance;at+=2)
                            {
                                var z=p+axis*at;
                                if(!coast.IsSea(z.X,z.Y))continue;
                                if(start<0)start=at;
                                end=at;
                            }
                            if(start<0 || end-start<12 || end-start>320 || !Clear(p,q) ||
                               !CityBridgeSurvey.CanCross(g,p,q,kind,5))continue;
                            if(!CityBridgeAlignment.FindOrthogonalSpan(coast,p+axis*start,p+axis*end,
                                half,out var span,allowSea:true) || CityPoint.Dot(span.Axis,axis)<.966)continue;
                            best=cost;from=p;to=q;
                        }
                    }
                }
            }
            return !double.IsInfinity(best) && g.InsertBridge(from,to,kind,5).Count!=0;
        }
    }
}
