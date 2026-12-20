using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // A new industrial grid must acquire its approach before the next
        // ring road is laid across it and before a builder can buy a lot.
        // Only the current, unpublished survey can be deferred here.
        internal void ConnectNewDistricts()
        {
            if(Era<4 || Site.FoundingSizes==null || Site.UnwalledVillage || Site.Twins.Length!=0 ||
               Graph.Survey==null || Walls.Count==0 || Contracts!=null)return;
            foreach(var wall in Walls)if(!wall.Demolished)return;
            RemoveBeltOverlays();
            CityLayout.SurveyNewDistricts(this);
        }

        // Work backwards from a physical street tip. A row of split edges
        // at a bend is a single branch, not a series of expendable stubs.
        internal int PruneConnectedStubs(CityParcelIndex property=null,bool extend=true)
        {
            var g=Graph;
            int changes=0;
            var chain=new List<int>();
            var tips=new Queue<int>();
            for(int i=0;i<g.Nodes.Count;i++)
                if(g.StreetDegree(i)==1)tips.Enqueue(i);
            while(tips.Count>0)
            {
                int leaf=tips.Dequeue();
                if(g.StreetDegree(leaf)!=1)continue;
                StreetEdge arm=null;
                foreach(int id in g.Nodes[leaf].Edges)
                    if(g.Edges[id].Alive && g.Edges[id].Class!=StreetClass.Rail){arm=g.Edges[id];break;}
                if(arm==null || arm.Bridge || arm.Class<StreetClass.Street || arm.Class>=StreetClass.Expressway)continue;
                chain.Clear();
                double length=g.ReachLength(arm,leaf,out int hub,chain);
                if(g.StreetDegree(hub)<2)continue;
                // Preserve the centreline of inherited streets and the
                // surveyed landing of a neighbouring settlement.
                bool shared=false;
                foreach(var twin in Site.Twins)
                    if(CityPoint.Distance(twin.Centre,g.P(leaf))<.25){shared=true;break;}
                if(!shared && extend && ExtendStub(arm,leaf,property)){changes++;continue;}
                if(length>=75 || arm.Class==StreetClass.Street)continue;
                bool served=shared;
                double reach=g.PavedHalfWidth(arm.Class)+11;
                foreach(int id in chain)
                {
                    var e=g.Edges[id];var a=g.PA(e);var b=g.PB(e);
                    if(e.Era<4 || e.Born!=g.Generation || g.Reserves?.Blocked(a,b,reach)==true ||
                       property?.Blocked(a,b,reach)==true || CityGeometry.SegmentDistance(C,a,b,out _)<24 ||
                       Station.HasValue && CityGeometry.SegmentDistance(Station.Value,a,b,out _)<48 ||
                       g.PassengerTerminal!=null && CityGeometry.SegmentDistance(g.PassengerTerminal.Entrance,a,b,out _)<25)
                        served=true;
                    foreach(int crossing in g.Nodes[e.A].Edges)
                        if(g.Edges[crossing].Alive && g.Edges[crossing].Bridge)served=true;
                    foreach(int crossing in g.Nodes[e.B].Edges)
                        if(g.Edges[crossing].Alive && g.Edges[crossing].Bridge)served=true;
                }
                foreach(int id in chain)
                {
                    if(served)g.Edges[id].Class=StreetClass.Street;
                    else g.Edges[id].Alive=false;
                    changes++;
                }
                if(!served && g.StreetDegree(hub)==1)tips.Enqueue(hub);
            }
            return changes;
        }

        bool ExtendStub(StreetEdge arm,int leaf,CityParcelIndex property)
        {
            var g=Graph;
            var tip=g.P(leaf);int parent=arm.A==leaf?arm.B:arm.A;
            var axis=(tip-g.P(parent)).Normalized;
            var probe=tip+axis*45;
            double distance=45.0001;
            StreetEdge target=null;
            var join=default(CityPoint);
            foreach(int id in g.EdgesNear(tip,probe,1))
            {
                var e=g.Edges[id];
                if(e==arm || e.A==leaf || e.B==leaf ||
                   !CityGeometry.Intersect(tip,probe,g.PA(e),g.PB(e),out double t,out _) ||
                   t*45>=distance)continue;
                distance=t*45;target=e;join=tip+axis*distance;
            }
            // Never jump over the first obstruction to reach a better one.
            if(target==null || distance<1 || target.Bridge || target.Class>=StreetClass.Expressway ||
               target.A==parent || target.B==parent || target.Class==StreetClass.Lane && arm.Class>StreetClass.Street)
                return false;
            double minAngle=(target.Class>=StreetClass.Street && arm.Class>=StreetClass.Street?60:55)*Math.PI/180;
            if(CityGeometry.AngleBetween(g.PB(target)-g.PA(target),axis,false)<minAngle-1e-8)return false;
            double half=g.PavedHalfWidth(arm.Class);
            int end=g.FindNode(join,CityStreetGraph.NodeEps);
            if(end>=0)
            {
                join=g.P(end);
                if(g.StreetDegree(end)>2 || g.Connected(leaf,end))return false;
                foreach(int id in g.Nodes[end].Edges)
                {
                    var arm2=g.Edges[id];
                    if(!arm2.Alive)continue;
                    if(arm2.Bridge || arm2.Class>=StreetClass.Expressway ||
                       CityGeometry.AngleBetween(g.P(arm2.A==end?arm2.B:arm2.A)-join,tip-join,true)<minAngle-1e-8)
                        return false;
                }
            }
            else if(Math.Min((g.PA(target)-join).Length,(g.PB(target)-join).Length)<half+.5)return false;
            if(property?.Blocked(tip,join,half+.42)==true || g.Reserves?.Blocked(tip,join,half+.42)==true ||
               !DryLine(tip,join,half+.25) ||
               g.Survey!=null && !CityAvenueConnections.DryShoulders(g,tip,join,arm.Class))return false;
            return g.Insert(tip,join,arm.Class,(byte)Era).Count>0;
        }
    }

    public sealed partial class CityLayout
    {
        // A clipped grid can leave a T by itself. A remnant of a rural
        // winding lane can even have several bends before reaching a rail
        // crossing. The number of junctions doesn't prove either has access.
        // Finish at publication time, after the bridge and address surveys.
        internal static void SurveyNewDistricts(CityGrowth city)
        {
            var draft=new CityLayout();
            draft.RetireDetachedStreets(city,new CityParcelIndex(),out _,true);
        }

        int RetireDetachedStreets(CityGrowth city,CityParcelIndex property,out bool unjoined,bool draft=false)
        {
            unjoined=false;
            if(city.Site.Twins.Length!=0)return 0;
            var g=city.Graph;
            var district=new int[g.Nodes.Count];
            int main=0,largest=0,retained=0;
            var nodes=new List<int>();
            var parts=new List<int>(8);
            int retired=0;
            foreach(var first in g.Edges)
            {
                if(!first.Alive || first.Class==StreetClass.Rail || district[first.A]!=0)continue;
                nodes.Clear();parts.Clear();
                int label=first.A+1;
                district[first.A]=label;nodes.Add(first.A);
                bool keep=draft,newGrid=true;
                double length=0;
                for(int i=0;i<nodes.Count;i++)
                {
                    int n=nodes[i];
                    foreach(int id in g.Nodes[n].Edges)
                    {
                        var e=g.Edges[id];
                        if(!e.Alive || e.Class==StreetClass.Rail)continue;
                        int next=e.A==n?e.B:e.A;
                        if(district[next]==0){district[next]=label;nodes.Add(next);}
                        if(keep || e.A!=n)continue;
                        // Leave founded axes, historical wards, through
                        // roads, spans and large separate districts intact.
                        if(e.Bridge || e.Class>=StreetClass.Trunk || parts.Count==8 ||
                           !(e.Era>=4 || e.Era==1 && e.Class<=StreetClass.Street))
                        {keep=true;continue;}
                        length+=CityPoint.Distance(g.PA(e),g.PB(e));
                        // A new suburban loop may include four sides
                        // and two approaches. Never retire an older block.
                        newGrid&=e.Era==5;
                        if(length>(newGrid?6:2)*WardReach){keep=true;continue;}
                        parts.Add(id);
                    }
                }
                // A modern loop with no address, public space or
                // transport link is a proposal, not a completed boulevard.
                bool loop=parts.Count==nodes.Count;
                if(!keep && (parts.Count<nodes.Count || loop && newGrid && !HasInterior()))
                {
                    foreach(int id in parts)
                        if(Serves(g.Edges[id])){keep=true;break;}
                    if(!keep)
                    {
                        if(loop)Ground.RemoveAll(PartOfLoop);
                        foreach(int id in parts)g.Edges[id].Alive=false;
                        foreach(int n in nodes)district[n]=0;
                        retired+=parts.Count;
                        continue;
                    }
                }
                retained++;
                if(nodes.Count>largest){largest=nodes.Count;main=label;}

                bool PartOfLoop(List<CityPoint> face)
                {
                    if(face.Count==0)return false;
                    int n=g.FindNode(face[0],CityStreetGraph.NodeEps);
                    return n>=0 && district[n]==label;
                }

                bool HasInterior()
                {
                    // Even a deep courtyard or a central park set back from
                    // the street has to keep its complete enclosing block.
                    double x0=double.MaxValue,y0=x0,x1=double.MinValue,y1=x1;
                    foreach(int n in nodes)
                    {
                        var p=g.P(n);
                        x0=System.Math.Min(x0,p.X);x1=System.Math.Max(x1,p.X);
                        y0=System.Math.Min(y0,p.Y);y1=System.Math.Max(y1,p.Y);
                    }
                    bool Inside(CityPoint p)=>p.X>=x0 && p.X<=x1 && p.Y>=y0 && p.Y<=y1;
                    foreach(var lot in Lots)
                    {
                        if(lot.Outline!=null && lot.Zone is CityZone.Park or CityZone.Palace or CityZone.Field)
                            foreach(var p in lot.Outline)if(Inside(p))return true;
                        foreach(var b in lot.Buildings)if(Inside(b.Centre))return true;
                    }
                    foreach(var b in Facilities)if(Inside(b.Centre))return true;
                    return false;
                }
            }
            if(retained>1 && (draft || largest>=3))
            {
                // A dense new grid is sometimes larger than the previous
                // settlement. Use the nearest established approach as the
                // origin, independent of proposal size or insertion order.
                if(draft)
                {
                    double nearest=double.MaxValue;
                    foreach(var e in g.Edges)
                    {
                        if(!e.Alive || e.Class==StreetClass.Rail ||
                           e.Era>=4 && e.Born==g.Generation)continue;
                        double d=CityGeometry.SegmentDistance(city.Site.Centre,g.PA(e),g.PB(e),out _);
                        if(d>=nearest)continue;
                        main=district[e.A];nearest=d;
                        if(nearest<CityStreetGraph.NodeEps)break;
                    }
                }
                int joined=ConnectOccupiedWards(city,property,district,main,draft);
                unjoined=joined<retained-1;
                return retired+joined;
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
                    // Preserve a pending industrial entrance even when a
                    // crossing is refused. Its free end must actually face
                    // the ring and fit the approach surveyed for this class.
                    if(e.Class==StreetClass.Arterial && e.Era==4 && wall.RingStreet!=null &&
                       (b-a).Length>=g.PavedHalfWidth(e.Class)*3)
                    {
                        bool AimedAt(CityPoint p,CityPoint tip,CityPoint hub)
                        {
                            var span=p-tip;
                            return span.Length<=142 &&
                                CityPoint.Dot((tip-hub).Normalized,span.Normalized)>=.76;
                        }
                        foreach(var p in wall.RingStreet)
                            if(g.Degree(e.A)==1 && AimedAt(p,a,b) ||
                               g.Degree(e.B)==1 && AimedAt(p,b,a))return true;
                    }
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
