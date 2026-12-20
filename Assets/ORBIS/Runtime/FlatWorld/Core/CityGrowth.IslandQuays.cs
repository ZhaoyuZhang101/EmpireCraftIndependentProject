using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        bool inspectedIslandQuays;
        int surveyedQuayEra;
        bool workingQuay;

        // A scheduled passenger stop is optional in a port. In towns
        // without one, reserve a compact goods yard behind a connected
        // waterfront grid. Leave subdivision and the actual warehouse
        // footprints to the same layout and land checks as railway works.
        internal bool ReserveWorkingQuay()
        {
            if(Era<4 || surveyedQuayEra>=Era || workingQuay || Contracts!=null ||
               !double.IsNaN(RailBearing) || Site.Twins.Length!=0 ||
               Site.Terrain is not ICityRoadSurvey || Graph.Survey is not ICityCoastalGround)return false;
            surveyedQuayEra=Era;
            var g=Graph;
            var main=ConnectedToCentre();
            if(main==null)return false;
            const byte keep=CityField.Core|CityField.Outer|CityField.Park;
            double best=double.PositiveInfinity;
            int anchor=-1;
            foreach(var n in g.Nodes)
            {
                if(!main[n.Id] || !Field.Has(n.P,CityField.Grid) || Field.Has(n.P,keep) ||
                   Field.WaterDistanceAt(n.P)>145 || IsHistoric(n.P))continue;
                int roads=0;
                bool local=false;
                foreach(int id in n.Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class>StreetClass.Arterial)continue;
                    roads++;
                    if(e.Class==StreetClass.Street && e.Era==4)local=true;
                }
                if(!local || roads<3)continue;
                double score=Math.Abs(Field.WaterDistanceAt(n.P)-65)+(n.P-C).Length*.15+(roads==3?0:70);
                if(score>=best || g.Reserves?.Blocked(n.P,n.P,14)==true)continue;
                anchor=n.Id;best=score;
            }
            if(anchor<0)return false;
            var at=g.P(anchor);
            // An island's entire new ward can be just a few hectares.
            // Keep most of its ground available for homes and shops.
            double radius=Math.Min(94,Math.Sqrt(Field.Area(CityField.Grid)*.4/Math.PI));
            if(radius<32)return false;
            int reach=(int)Math.Ceiling(radius/Field.Cell);
            for(int y=-reach;y<=reach;y++)
            for(int x=-reach;x<=reach;x++)
            {
                int k=Field.Index(at+new CityPoint(x,y)*Field.Cell);
                if(k<0 || (Field.Flags[k]&keep)!=0 || (Field.Flags[k]&CityField.Grid)==0 ||
                   Field.Water[k] || Field.Steep[k] || Field.WaterDistance[k]<22)continue;
                var p=Field.CentreOf(k);
                if((p-at).Length>radius || IsHistoric(p) || !DryLine(at,p) ||
                   g.Survey.IsWater(p.X,p.Y) || g.Survey.StopRoad(p.X,p.Y) ||
                   g.Reserves?.Blocked(p,p,Field.Cell*.71)==true)continue;
                Field.Set(k,CityField.Industry);
                workingQuay=true;
            }
            return workingQuay;
        }

        bool[] ConnectedToCentre()
        {
            var g=Graph;
            int home=-1;
            double nearest=double.PositiveInfinity;
            foreach(var n in g.Nodes)
                if((n.P-C).Length<nearest && g.StreetDegree(n.Id)>0)
                {home=n.Id;nearest=(n.P-C).Length;}
            if(home<0)return null;
            var reached=new bool[g.Nodes.Count];
            var pending=new Queue<int>();
            reached[home]=true;pending.Enqueue(home);
            while(pending.Count>0)
            {
                int node=pending.Dequeue();
                foreach(int id in g.Nodes[node].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Class==StreetClass.Rail)continue;
                    int next=e.A==node?e.B:e.A;
                    if(reached[next])continue;
                    reached[next]=true;pending.Enqueue(next);
                }
            }
            return reached;
        }

        // Keep only the unpublished survey of an industrial junction. It
        // cannot serve lots or influence the belt before it has an approach.
        List<List<StreetEdge>> deferredQuays;

        internal void DeferIslandQuay(List<int> nodes)
        {
            var g=Graph;
            if(Era!=4 || nodes.Count<4 || Contracts!=null || Site.Terrain is not ICityRoadSurvey ||
               g.Survey is not ICityCoastalGround)return;
            var roads=new List<StreetEdge>();
            bool landing=false;
            foreach(int n in nodes)
            foreach(int id in g.Nodes[n].Edges)
            {
                var e=g.Edges[id];
                if(!e.Alive || e.A!=n)continue;
                if(e.Bridge || e.Era!=4 || e.Born!=g.Generation || e.Class>StreetClass.Arterial)return;
                roads.Add(e);
                if(e.Class==StreetClass.Street && (g.PA(e)-g.PB(e)).Length>=80 &&
                   (g.StreetDegree(e.A)>=3 || g.StreetDegree(e.B)>=3))landing=true;
            }
            if(landing)(deferredQuays??=new List<List<StreetEdge>>()).Add(roads);
        }

        // The new belt, a station or a purchased right of way may now
        // occupy the survey. Never split or move an intervening street.
        bool QuayStillFree(List<StreetEdge> roads)
        {
            var g=Graph;
            foreach(var e in roads)
            {
                if((uint)e.Id>=(uint)g.Edges.Count || !ReferenceEquals(g.Edges[e.Id],e) ||
                   e.Alive || e.Bridge || e.Era!=4 || e.Class>StreetClass.Arterial)return false;
                var a=g.PA(e);var b=g.PB(e);
                double width=g.PavedHalfWidth(e.Class)+1;
                if(RimReserved(a,b,width,null,null,null) ||
                   Site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,width)) ||
                   !CityAvenueConnections.DryShoulders(g,a,b,e.Class))return false;
                foreach(int id in g.EdgesNear(a,b,width+18))
                {
                    var other=g.Edges[id];
                    var x=g.PA(other);var y=g.PB(other);
                    double margin=width+g.PavedHalfWidth(other.Class);
                    if(CityGeometry.Intersect(a,b,x,y,out _,out _) ||
                       CityGeometry.SegmentDistance(a,x,y,out _)<margin ||
                       CityGeometry.SegmentDistance(b,x,y,out _)<margin ||
                       CityGeometry.SegmentDistance(x,a,b,out _)<margin ||
                       CityGeometry.SegmentDistance(y,a,b,out _)<margin)return false;
                }
            }
            return true;
        }

        // A radial survey can miss a short strait entirely when its normal
        // points away from town. At the start of the last era, also look
        // from real streets of an established, disconnected factory grid.
        // This runs before subdivision, never over published house plots.
        internal bool JoinIslandQuays()
        {
            var g=Graph;
            if(inspectedIslandQuays || Era!=5 || Site.Twins.Length!=0 || Contracts!=null ||
               Site.Terrain is not ICityRoadSurvey || g.Survey is not ICityCoastalGround coast)return false;
            inspectedIslandQuays=true;
            var main=ConnectedToCentre();
            if(main==null)return false;
            var drafts=deferredQuays;
            deferredQuays=null;
            if(TryQuayBridge(g.Edges,main,coast))return true;
            if(drafts==null)return false;
            foreach(var roads in drafts)
            {
                if(!QuayStillFree(roads))continue;
                // Let the normal crossing checks see all arms of this
                // candidate. A failed survey leaves the graph unchanged.
                foreach(var e in roads)e.Alive=true;
                if(TryQuayBridge(roads,main,coast))return true;
                foreach(var e in roads)e.Alive=false;
            }
            return false;
        }

        bool TryQuayBridge(List<StreetEdge> roads,bool[] main,ICityCoastalGround coast)
        {
            var g=Graph;
            const StreetClass kind=StreetClass.Arterial;
            double half=g.PavedHalfWidth(kind),spacing=CityBridgeLandings.Spacing(g);
            double best=double.PositiveInfinity;
            CityPoint from=default,to=default;
            bool Clear(CityPoint a,CityPoint b)
            {
                if(g.Reserves?.Blocked(a,b,half+.5)==true ||
                   Site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,half+.5)) ||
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

            foreach(var e in roads)
            {
                if(!e.Alive || e.Era!=4 || e.Bridge || e.Class!=StreetClass.Street ||
                   main[e.A] || g.StreetDegree(e.A)<3 && g.StreetDegree(e.B)<3)continue;
                var a=g.PA(e);var b=g.PB(e);var quay=(b-a).Normalized;
                double len=(b-a).Length,neck=half+g.PavedHalfWidth(e.Class)+5;
                if(len<Math.Max(80,2*neck))continue;
                foreach(int id in g.EdgesNear(a,b,394))
                {
                    var road=g.Edges[id];
                    if(road.Class!=kind || road.Bridge || !main[road.A])continue;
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
