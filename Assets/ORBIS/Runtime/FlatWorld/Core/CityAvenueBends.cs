using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityLayout
    {
        // A narrow industrial grid can clip BOTH ends of a proposed
        // avenue, leaving one short bar across a local street. No through
        // movement uses the bar. Keep access to actual addresses at the
        // collector width. Run after all opportunities for a real junction.
        int FitCroppedCrossStreets(CityGrowth city,CityParcelIndex property)
        {
            if(city.Site.Twins.Length!=0 || city.Walls.Count==0)return 0;
            foreach(var wall in city.Walls)if(!wall.Demolished)return 0;
            var g=city.Graph;
            double width=g.PavedHalfWidth(StreetClass.Arterial);
            int changes=0;
            foreach(var arm in g.Edges)
            {
                if(!arm.Alive || arm.Bridge || arm.Era!=4 || arm.Class!=StreetClass.Arterial)continue;
                int hub=g.Degree(arm.A)==1?arm.B:arm.A;
                int end=arm.A==hub?arm.B:arm.A;
                if(g.Degree(end)!=1 || g.Degree(hub)!=4)continue;
                var a=g.P(hub);var b=g.P(end);var u=(b-a).Normalized;
                bool left=false,right=false;
                StreetEdge opposite=null;
                foreach(int id in g.Nodes[hub].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e==arm || e.Bridge || e.Era!=4)continue;
                    int peer=e.A==hub?e.B:e.A;
                    var v=g.P(peer)-a;
                    double dot=CityPoint.Dot(u,v.Normalized);
                    if(e.Class==StreetClass.Arterial && id>arm.Id && g.Degree(peer)==1 && dot<-.9999)
                        opposite=e;
                    if(e.Class!=StreetClass.Street || v.Length<width*2 || Math.Abs(dot)>.01)continue;
                    if(CityPoint.Cross(u,v)>0)left=true;else right=true;
                }
                if(opposite==null || !left || !right)continue;
                var c=g.P(opposite.A==hub?opposite.B:opposite.A);
                if((c-b).Length>96 || Protected(b,c))continue;
                Fit(arm,b);
                Fit(opposite,c);
                changes++;
                void Fit(StreetEdge edge,CityPoint tip)
                {
                    // Do not let an eave behind the junction reserve the
                    // opposite side of the cross street.
                    if(property.LastAddress(a,tip,width+11)>0)edge.Class=StreetClass.Street;
                    else edge.Alive=false;
                }
            }
            return changes;

            bool Protected(CityPoint a,CityPoint b)
            {
                bool Near(CityPoint p,double margin=24)=>CityGeometry.SegmentDistance(p,a,b,out _)<margin;
                bool CloseTo(CityPoint x,CityPoint y,double margin=24)=>Near(x,margin) || Near(y,margin) ||
                    CityGeometry.Intersect(a,b,x,y,out _,out _) ||
                    CityGeometry.SegmentDistance(a,x,y,out _)<margin ||
                    CityGeometry.SegmentDistance(b,x,y,out _)<margin;
                if(g.Reserves?.Blocked(a,b,width+4)==true || heritageIndex?.Blocked(a,b,width+4)==true ||
                   city.Station.HasValue && Near(city.Station.Value,57))return true;
                foreach(var wall in city.Walls)
                {
                    foreach(var gate in wall.Gates)if(Near(gate))return true;
                    foreach(var path in wall.VillageRoads)
                        if(CloseTo(path.A,path.B,24+path.HalfWidth))return true;
                }
                foreach(var gate in PreservedGates)if(Near(gate.Position) || Near(gate.Origin))return true;
                foreach(var trunk in city.Site.Trunks)
                    for(int i=0;i<trunk.Length;i++)
                        if(i==0 ? Near(trunk[i]) : CloseTo(trunk[i-1],trunk[i]))return true;
                if(city.Site.PassengerCorridors!=null)
                    foreach(var p in city.Site.PassengerCorridors)if(Near(p))return true;
                foreach(int id in g.EdgesNear(a,b,24))
                {
                    var e=g.Edges[id];
                    if(!e.Bridge && e.Class<StreetClass.Trunk)continue;
                    if(CloseTo(g.PA(e),g.PB(e)))return true;
                }
                return false;
            }
        }

        // Two founding axes sometimes cross just before both are stopped
        // by the municipal survey. Only an unoccupied, unpromised pair of
        // short overruns can give way to a single through avenue. Preserve
        // the two approaches up to their real tangencies, including age.
        int RoundFoundingCorners(CityGrowth city,CityParcelIndex built)
        {
            var g=city.Graph;
            if(g.Survey==null || city.Site.Twins.Length!=0 || city.Walls.Count==0)return 0;
            foreach(var wall in city.Walls)if(!wall.Demolished)return 0;
            const StreetClass kind=StreetClass.Arterial;
            double half=g.PavedHalfWidth(kind);
            int made=0,original=g.Nodes.Count;
            CityParcelIndex parcels=null;
            for(int hub=0;hub<original;hub++)
            {
                if(g.Degree(hub)!=4 || (g.P(hub)-city.Site.Centre).Length<115)continue;
                StreetEdge first=null,second=null,tip=null,other=null;
                foreach(int id in g.Nodes[hub].Edges)
                {
                    var e=g.Edges[id];
                    if(!Inherited(e))continue;
                    if(e.Class==kind)
                    {
                        if(first==null)first=e;else second=e;
                    }
                    else if(e.Class==StreetClass.Street && g.Degree(Far(e,hub))==1 &&
                        (g.PA(e)-g.PB(e)).Length<=half*2)
                    {
                        if(tip==null)tip=e;else other=e;
                    }
                }
                if(second==null || other==null)continue;
                var h=g.P(hub);
                int i=Far(first,hub),j=Far(second,hub);
                var left=Continuation(first,i);var right=Continuation(second,j);
                if(left==null || right==null || left==right)continue;
                var a=g.P(i);var b=g.P(j);
                var p=g.P(Far(left,i));var q=g.P(Far(right,j));
                var u=(p-a).Normalized;var v=(q-b).Normalized;
                var x=g.P(Far(tip,hub));var y=g.P(Far(other,hub));
                if(Math.Abs(CityPoint.Dot(u,v))>.20 || CityPoint.Dot((a-h).Normalized,u)<.99 ||
                   CityPoint.Dot((b-h).Normalized,v)<.99)continue;
                if(CityPoint.Dot((x-h).Normalized,u)>-.99)(x,y)=(y,x);
                if(CityPoint.Dot((x-h).Normalized,u)>-.99 || CityPoint.Dot((y-h).Normalized,v)>-.99)continue;
                double cross=CityPoint.Cross(u,v);
                var corner=a+u*(CityPoint.Cross(b-a,v)/cross);
                const double radius=CityGrowth.AvenueMinimum+1;
                double angle=Math.Acos(-CityPoint.Dot(u,v)),reach=radius*Math.Tan(angle*.5);
                var start=corner+u*reach;var end=corner+v*reach;
                if((corner-h).Length>3 || CityPoint.Dot(start-a,u)<1 || CityPoint.Dot(end-b,v)<1 ||
                   CityPoint.Dot(p-start,u)<2*half+1 || CityPoint.Dot(q-end,v)<2*half+1)continue;
                if(Reserved(h,x,half+11) || Reserved(h,y,half+11) || Reserved(h,a,half+11) ||
                   Reserved(h,b,half+11) || Reserved(a,start,g.PavedHalfWidth(left.Class)+11) ||
                   Reserved(b,end,g.PavedHalfWidth(right.Class)+11))continue;
                int sign=-Math.Sign(cross);
                var centre=start-u.Perp*(sign*radius);
                int steps=(int)Math.Ceiling(radius*angle/6);
                var line=new CityPoint[steps+1];
                line[0]=start;
                for(int k=1;k<=steps;k++)
                    line[k]=k==steps?end:centre+(start-centre).Rotate(sign*angle*k/steps);
                if(!ClearAvenueBend(city,built,ref parcels,line,kind,
                    e=>e==first || e==second || e==tip || e==other || e==left || e==right,Reserved))continue;
                Trim(left,i,start);Trim(right,j,end);
                first.Alive=second.Alive=tip.Alive=other.Alive=false;
                for(int k=1;k<=steps;k++)g.InsertSurveyed(line[k-1],line[k],kind,5);
                made++;
            }
            return made;

            bool Inherited(StreetEdge e)=>e.Alive && e.Era==0 && !e.Bridge &&
                g.GateApproaches?.Contains(e.Id)!=true && !SurveyedOutlet(e.Id,out _);
            int Far(StreetEdge e,int n)=>e.A==n?e.B:e.A;
            StreetEdge Continuation(StreetEdge arm,int at)
            {
                if(g.Degree(at)!=2)return null;
                foreach(int id in g.Nodes[at].Edges)
                {
                    var e=g.Edges[id];
                    if(e!=arm && Inherited(e) && e.Class>=kind && e.Class<StreetClass.Rail)return e;
                }
                return null;
            }
            bool Reserved(CityPoint a,CityPoint b,double width)
            {
                if(city.RimReserved(a,b,width,built,heritageIndex,this) ||
                   city.Site.Interferes(CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,width)))return true;
                parcels??=AvenueParcels();
                return parcels.Blocked(a,b,width);
            }
            void Trim(StreetEdge stem,int inside,CityPoint at)
            {
                int cut=g.Split(stem.Id,at);
                foreach(int id in g.Nodes[cut].Edges)
                    if(Far(g.Edges[id],cut)==inside)g.Edges[id].Alive=false;
            }
        }

        CityParcelIndex AvenueParcels()
        {
            var index=new CityParcelIndex();
            foreach(var plot in Lots)if(plot.Outline?.Count>=3)index.Add(plot.Outline.ToArray());
            return index;
        }

        // A bay or a change of planning grid can clip both avenues
        // before the same corner. Round the turn wherever it fits. A
        // narrow strip of dry bank can instead carry a two-lane street.
        int CompleteAvenueBends(CityGrowth city,CityParcelIndex built)
        {
            var g=city.Graph;
            if(g.Survey==null || city.Site.Twins.Length!=0 || city.Walls.Count==0)return 0;
            foreach(var wall in city.Walls)if(!wall.Demolished)return 0;
            const StreetClass kind=StreetClass.Arterial;
            double half=g.PavedHalfWidth(kind);
            const double reach=72;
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
                    var line=Round(a,b,u,v,x,y,out bool full);
                    if(Free(line,stem,peer,kind))width=full?kind:StreetClass.Street;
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
            bool Eligible(StreetEdge e,int end)
            {
                if(e.Class!=kind || e.Era<4 || e.Bridge)return false;
                // A train line can add a node but cannot feed an avenue.
                foreach(int id in g.Nodes[e.A==end?e.B:e.A].Edges)
                    if(id!=e.Id && g.Edges[id].Alive && g.Edges[id].Class!=StreetClass.Rail)return true;
                return false;
            }

            CityPoint[] Round(CityPoint a,CityPoint b,CityPoint u,CityPoint v,double x,double y,out bool full)
            {
                // Keep both published ends fixed. Allow the largest tangent
                // arc up to the standard avenue fillet, with no sub-metre
                // leads. A tighter corner serves the same doors as a street.
                double angle=Math.Acos(-CityPoint.Dot(u,v));
                double tangent=Math.Tan(angle*.5);
                double trim=Math.Min(Math.Min(x,y),(CityGrowth.AvenueMinimum+1)*tangent);
                double longer=Math.Max(x,y),shorter=Math.Min(x,y);
                if(longer-trim>1e-6 && longer-trim<1.01)trim=longer-1.01;
                if(shorter-trim>1e-6 && shorter-trim<1.01)trim=shorter-1.01;
                double radius=trim/tangent;
                full=radius>=CityGrowth.AvenueMinimum;
                double sign=-Math.Sign(CityPoint.Cross(u,v));
                var p=x-trim>1e-6?a+u*(x-trim):a;
                var q=y-trim>1e-6?b+v*(y-trim):b;
                var centre=p+u.Perp*(sign*radius);
                double step=Math.Min(6/radius,2*Math.Acos(1-.118/radius));
                int n=Math.Max(6,(int)Math.Ceiling(angle/step));
                var line=new List<CityPoint>(n+3){a};
                if(!p.Equals(a))line.Add(p);
                for(int j=1;j<n;j++)line.Add(centre+(p-centre).Rotate(sign*angle*j/n));
                line.Add(q);
                if(!q.Equals(b))line.Add(b);
                return line.ToArray();
            }

            bool NearWater(CityPoint[] turn)
            {
                var shore=(g.Survey as ICityRoadSurvey)?.StreetGround??g.Survey;
                // A centreline may be dry while its sidewalk is in the
                // inlet. Only a bank obstruction permits a narrower turn.
                bool Wet(CityPoint p)=>shore.IsWater(p.X,p.Y) || g.Survey.IsWater(p.X,p.Y) ||
                    city.Site.Terrain?.IsWater(p.X,p.Y)==true;
                for(int i=1;i<turn.Length;i++)
                {
                    var a=turn[i-1];var b=turn[i];
                    var edge=(b-a).Normalized.Perp*(half+.68);
                    int n=Math.Max(1,(int)Math.Ceiling((b-a).Length));
                    for(int j=0;j<=n;j++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)j/n);
                        if(Wet(p) || Wet(p-edge) || Wet(p+edge))return true;
                    }
                }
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

            bool Free(CityPoint[] line,StreetEdge stem,StreetEdge peer,StreetClass paving)=>
                ClearAvenueBend(city,built,ref parcels,line,paving,e=>e==stem || e==peer);
        }

        bool ClearAvenueBend(CityGrowth city,CityParcelIndex built,ref CityParcelIndex parcels,
            CityPoint[] line,StreetClass paving,Predicate<StreetEdge> follows,
            Func<CityPoint,CityPoint,double,bool> reserved=null)
        {
            var g=city.Graph;
            parcels??=AvenueParcels();
            double verge=g.PavedHalfWidth(paving)+.55;
            for(int j=1;j<line.Length;j++)
            {
                var a=line[j-1];var b=line[j];
                if(reserved?.Invoke(a,b,verge)==true || built.Blocked(a,b,verge) || parcels.Blocked(a,b,verge) ||
                    g.Reserves?.Blocked(a,b,verge)==true || heritageIndex?.Blocked(a,b,verge)==true ||
                    city.Station.HasValue && CityGeometry.SegmentDistance(city.Station.Value,a,b,out _)<30 ||
                    !CityAvenueConnections.DryShoulders(g,a,b,paving))return false;
                foreach(int id in g.EdgesNear(a,b,verge+18))
                {
                    var e=g.Edges[id];
                    if(follows(e))continue;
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

            bool Dry(ICityGroundLimits map,CityPoint at)=>!map.StopRoad(at.X,at.Y) &&
                !map.IsWater(at.X,at.Y) && !map.IsSteep(at.X,at.Y);
        }
    }
}
