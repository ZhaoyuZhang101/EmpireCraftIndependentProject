using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityStreetGraph
    {
        // A later frontage can split either tangent centimetres from
        // the turn. Recover its full measured chord across collinear
        // junctions, so a new driveway cannot change the road radius.
        public double BendRadius(int node,StreetEdge first,StreetEdge second)
        {
            CityPoint End(StreetEdge road)
            {
                int at=road.A==node?road.B:road.A;
                var origin=P(node);var dir=(P(at)-origin).Normalized;
                while(true)
                {
                    var next=AlongStreet(road,at);
                    if(next==null || next.Bridge || next.Era!=road.Era)break;
                    int far=next.A==at?next.B:next.A;
                    var v=P(far)-P(at);
                    if(CityPoint.Dot(dir,v)<=0 || Math.Abs(CityPoint.Cross(dir,P(far)-origin))>.001)break;
                    at=far;road=next;
                }
                return P(at);
            }
            return CityBridgeAlignment.Radius(End(first),P(node),End(second));
        }
    }

    public sealed partial class CityGrowth
    {
        // A walk inset behind a short wall tooth can acquire a new acute
        // turn even after the *outer* survey was faired. Round only those
        // teeth before allocating gates. The original curtain and every
        // later generation of street centrelines stay untouched.
        internal List<CityPoint> EaseInnerCourse(List<CityPoint> street,List<CityPoint> curtain)
        {
            if(street.Count<4)return street;
            var line=new List<CityPoint>(street.Count);
            int n=street.Count;
            double Gap(CityPoint p)
            {
                double best=double.MaxValue;
                for(int j=0;j<curtain.Count;j++)
                    best=Math.Min(best,CityGeometry.SegmentDistance(p,curtain[j],curtain[(j+1)%curtain.Count],out _));
                return best;
            }
            for(int k=0;k<n;k++)
            {
                var a=street[(k+n-1)%n];var p=street[k];var b=street[(k+1)%n];
                var u=p-a;var v=b-p;
                double angle=CityGeometry.AngleBetween(u,v,true);
                if(angle<10*Math.PI/180 || Math.Min(u.Length,v.Length)<1.3 || angle>Math.PI-.01)
                {line.Add(p);continue;}
                double turn=Math.Sign(CityPoint.Cross(u,v));
                // Around a concave point an inset chord runs *towards*
                // the wall. Limit its excursion to local available space.
                bool inward=CityPoint.Cross(u,v)>0;
                double gap=inward?0:Math.Min(5.35,Gap(p)*.84);
                if(Fillet(p,false))continue;
                // At a deep re-entrant the wall blocks even the shortened
                // tangent arc. Move the construction vertex a street width
                // into the town before setting out the two new tangents.
                // This is still an empty plot, before streets or gates.
                double room=Math.Min(u.Length,v.Length);
                if(!inward && angle>Math.PI/2 && room>20)
                {
                    var setback=(u.Normalized-v.Normalized).Normalized*Math.Min(8,room*.25);
                    var inset=p+setback;
                    if(CityGeometry.Contains(curtain,inset) && DryLine(a,inset,2) &&
                       DryLine(inset,b,2) && Fillet(inset,true))continue;
                }
                line.Add(p);

                bool Fillet(CityPoint vertex,bool inset)
                {
                    var approach=vertex-a;var departure=b-vertex;
                    double sweep=inset?CityGeometry.AngleBetween(approach,departure,true):angle;
                    double tangent=Math.Tan(sweep*.5);
                    double reach=Math.Min(Math.Min(approach.Length,departure.Length)*.45,tangent*(AvenueMinimum+1));
                    for(int retry=0;retry<5 && reach>.24;retry++,reach*=.63)
                    {
                        double radius=reach/tangent;
                        if(inset && radius<CityStreetGraph.HalfWidth(StreetClass.Street))break;
                        double step=Math.Min(6/radius,2*Math.Acos(Math.Max(-1,1-.118/radius)));
                        int segments=Math.Max(2,(int)Math.Ceiling(sweep/step));
                        var l=vertex-approach.Normalized*reach;var r=vertex+departure.Normalized*reach;
                        var pivot=l+approach.Normalized.Perp*(radius*turn);
                        var arc=new List<CityPoint>(segments+1){l};
                        bool inside=CityGeometry.Contains(curtain,l) && (gap==0 || Gap(l)>=gap);
                        for(int j=1;j<=segments;j++)
                        {
                            var z=j==segments?r:pivot+(l-pivot).Rotate(turn*sweep*j/segments);
                            var last=arc[arc.Count-1];
                            if((z-last).Length<.14 || !DryLine(last,z,2) ||
                               !CityGeometry.Contains(curtain,z) || gap>0 && Gap(z)<gap)
                            {inside=false;break;}
                            arc.Add(z);
                        }
                        if(!inside)continue;
                        line.AddRange(arc);return true;
                    }
                    return false;
                }
            }
            if(line.Count==n || !CityGeometry.Contains(line,C) ||
               CityGeometry.SignedArea(line)<CityGeometry.SignedArea(street)*.96)return street;
            for(int i=0;i<line.Count;i++)
            {
                var a=line[i];var b=line[(i+1)%line.Count];
                if((a-b).Length<.12)return street;
                for(int j=i+2;j<line.Count;j++)
                {
                    if(i==0 && j==line.Count-1)continue;
                    var c=line[j];var d=line[(j+1)%line.Count];
                    if(Math.Min(a.X,b.X)>Math.Max(c.X,d.X) || Math.Max(a.X,b.X)<Math.Min(c.X,d.X) ||
                       Math.Min(a.Y,b.Y)>Math.Max(c.Y,d.Y) || Math.Max(a.Y,b.Y)<Math.Min(c.Y,d.Y))continue;
                    if(CityGeometry.Intersect(a,b,c,d,out _,out _))return street;
                }
            }
            return line;
        }

        // Two newly surveyed grid lines sometimes meet at the last cell of
        // a district. A large circumcircle through their distant ends does
        // not make the right angle between them a driveable curve. Insert a
        // true tangent arc before the street plan is published to builders.
        // Never move an inherited alignment or a published junction.
        internal int EaseNewAvenues()
        {
            var g=Graph;
            if(Era<4 || g.Survey==null)return 0;
            int count=g.Nodes.Count,made=0;
            for(int i=0;i<count;i++)
            {
                if(g.Degree(i)!=2)continue;
                StreetEdge first=null,second=null;
                foreach(int id in g.Nodes[i].Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class!=StreetClass.Arterial || e.Era<4 || e.Era>Era ||
                       e.Born!=g.Generation)continue;
                    if(first==null)first=e;else second=e;
                }
                if(second==null || first.Era!=second.Era)continue;
                int before=first.A==i?first.B:first.A,after=second.A==i?second.B:second.A;
                var a=g.P(before);var p=g.P(i);var b=g.P(after);
                var u=p-a;var v=b-p;
                double dot=CityPoint.Dot(u.Normalized,v.Normalized);
                if(dot>Math.Cos(10*Math.PI/180) || dot<-.5)continue;
                const double radius=AvenueMinimum+1;
                double angle=Math.Acos(dot);
                double reach=radius*Math.Tan(angle*.5);
                double width=g.PavedHalfWidth(first.Class);
                if(Site.PlannedExit(p,width+1) || Protected(before) || Protected(after))continue;
                if(Math.Min(u.Length,v.Length)<reach+width+.5)
                {
                    if(StraightenReturn(i,first,before,second) || StraightenReturn(i,second,after,first))made++;
                    continue;
                }
                bool Protected(int node)
                {
                    foreach(int id in g.Nodes[node].Edges)
                    {
                        var e=g.Edges[id];
                        if(e.Alive && (e.Bridge || g.IsSlipArm(e,node)))return true;
                    }
                    return false;
                }
                double turn=Math.Sign(CityPoint.Cross(u,v));
                var left=p-u.Normalized*reach;
                var right=p+v.Normalized*reach;
                var centre=left+u.Normalized.Perp*(turn*radius);
                int steps=Math.Max(2,(int)Math.Ceiling(angle*radius/6));
                var path=new CityPoint[steps+1];
                path[0]=left;
                bool clear=true;
                for(int k=1;k<=steps && clear;k++)
                {
                    var x=path[k-1];
                    var y=path[k]=k==steps?right:centre+(left-centre).Rotate(turn*angle*k/steps);
                    if(!CityAvenueConnections.DryShoulders(g,x,y,first.Class) ||
                       RimReserved(x,y,width+.25,null,null,null)){clear=false;break;}
                    foreach(int id in g.EdgesNear(x,y,width+20))
                    {
                        if(id==first.Id || id==second.Id)continue;
                        var other=g.Edges[id];
                        var start=g.PA(other);var end=g.PB(other);
                        double gap=width+g.PavedHalfWidth(other.Class)+.25;
                        if(CityGeometry.Intersect(x,y,start,end,out _,out _)){clear=false;break;}
                        if(CityGeometry.SegmentDistance(x,start,end,out _)<gap ||
                           CityGeometry.SegmentDistance(y,start,end,out _)<gap ||
                           CityGeometry.SegmentDistance(start,x,y,out _)<gap ||
                           CityGeometry.SegmentDistance(end,x,y,out _)<gap)
                        {
                            if(FollowsApproach(g,first,before,other,left,gap) ||
                               FollowsApproach(g,second,after,other,right,gap))continue;
                            clear=false;break;
                        }
                    }
                }
                if(!clear)continue;
                first.Alive=second.Alive=false;
                g.InsertSurveyed(a,left,first.Class,first.Era);
                for(int k=1;k<=steps;k++)g.InsertSurveyed(path[k-1],path[k],first.Class,first.Era);
                g.InsertSurveyed(right,b,second.Class,second.Era);
                made++;
            }
            return made;
        }

        // The pavement of a preceding fillet naturally overlaps
        // the straight at its own tangent. Only follow this survey's
        // continuous approach, never another street or a junction.
        static bool FollowsApproach(CityStreetGraph g,StreetEdge stem,int at,StreetEdge check,CityPoint tip,double gap)
        {
            var dir=(g.P(at)-tip).Normalized;
            while((g.P(at)-tip).Length<gap && g.Degree(at)==2)
            {
                StreetEdge next=null;
                foreach(int id in g.Nodes[at].Edges)
                    if(g.Edges[id].Alive && id!=stem.Id){next=g.Edges[id];break;}
                if(next==null || next.Bridge || next.Class!=stem.Class || next.Era!=stem.Era ||
                   next.Born!=g.Generation)return false;
                int n=next.A==at?next.B:next.A;
                if(CityPoint.Dot((g.P(n)-g.P(at)).Normalized,dir)<.9)return false;
                if(next==check)return true;
                stem=next;at=n;
            }
            return false;
        }

        // A clipped avenue may turn sharply towards its former
        // end just to turn straight back along a new access lane.
        // Connect to the same local street on the original heading.
        bool StraightenReturn(int i,StreetEdge stem,int corner,StreetEdge through)
        {
            var g=Graph;
            var p=g.P(i);var q=g.P(corner);
            if((q-p).Length>45 || g.Degree(corner)!=2 || Site.Twins.Length!=0)return false;
            StreetEdge lane=null;
            foreach(int id in g.Nodes[corner].Edges)
                if(id!=stem.Id && g.Edges[id].Alive){lane=g.Edges[id];break;}
            if(lane==null || lane.Bridge || lane.Class!=StreetClass.Lane || lane.Era!=stem.Era ||
               lane.Born!=g.Generation)return false;
            int end=lane.A==corner?lane.B:lane.A;
            var r=g.P(end);var incoming=g.P(through.A==i?through.B:through.A);
            if((r-q).Length>75 || (r-p).Length<24 || (r-p).Length>.75*((p-q).Length+(r-q).Length) ||
               CityPoint.Dot((p-incoming).Normalized,(r-p).Normalized)<.94 ||
               g.Degree(end)<2 || g.Degree(end)>3 || g.Connected(i,end))return false;
            double width=g.PavedHalfWidth(stem.Class),half=g.PavedHalfWidth(StreetClass.Street);
            bool Reserved(CityPoint a,CityPoint b,double clearance)
            {
                if(RimReserved(a,b,clearance+.25,null,null,null))return true;
                int count=Math.Max(1,(int)Math.Ceiling((a-b).Length/clearance));
                for(int k=0;k<=count;k++)
                    if(Site.PlannedExit(CityPoint.Lerp(a,b,(double)k/count),clearance+1))return true;
                return false;
            }
            if(Reserved(p,q,width) || Reserved(q,r,half) || Reserved(p,r,half) ||
               !Site.HoldsLane(p,r,half+.68) || !CityAvenueConnections.DryShoulders(g,p,r,StreetClass.Street))return false;
            foreach(int id in g.EdgesNear(p,r,half+20))
            {
                var other=g.Edges[id];
                if(other==lane || other==stem || other==through)continue;
                if(other.A==end || other.B==end)
                {
                    var next=g.P(other.A==end?other.B:other.A);
                    if(other.Bridge || other.Class>StreetClass.Street ||
                       CityPoint.Dot((p-r).Normalized,(next-r).Normalized)>.5)return false;
                    continue;
                }
                var x=g.PA(other);var y=g.PB(other);
                double gap=half+g.PavedHalfWidth(other.Class)+.25;
                if(CityGeometry.Intersect(x,y,p,r,out _,out _) ||
                   CityGeometry.SegmentDistance(x,p,r,out _)<gap || CityGeometry.SegmentDistance(y,p,r,out _)<gap ||
                   CityGeometry.SegmentDistance(p,x,y,out _)<gap || CityGeometry.SegmentDistance(r,x,y,out _)<gap)return false;
            }
            lane.Alive=stem.Alive=false;
            g.InsertSurveyed(p,r,StreetClass.Street,stem.Era);
            return true;
        }

        // Older streets, including returns too tight for a 40 m fillet,
        // retain their survey and frontage. Only widen a bend when both
        // of its arms can actually carry the proposed road class. Never
        // relabel a slip road, an abutment or a deck as an ordinary bend.
        internal int LimitBends()
        {
            var g=Graph;
            var narrow=new Dictionary<int,StreetClass>();
            foreach(var node in g.Nodes)
            {
                if(g.StreetDegree(node.Id)!=2)continue;
                StreetEdge a=null,b=null;
                foreach(int id in node.Edges)
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Class==StreetClass.Rail)continue;
                    if(a==null)a=e;else b=e;
                }
                if(a.Class!=b.Class || a.Bridge || b.Bridge ||
                   a.Class!=StreetClass.Arterial && a.Class!=StreetClass.Expressway)continue;
                int before=a.A==node.Id?a.B:a.A,after=b.A==node.Id?b.B:b.A;
                bool Protected(int n)
                {
                    foreach(int id in g.Nodes[n].Edges)
                    {
                        var e=g.Edges[id];
                        if(e.Alive && (e.Bridge || g.IsSlipArm(e,n)))return true;
                    }
                    return false;
                }
                double r=g.BendRadius(node.Id,a,b);
                if(r+.0001>=(a.Class==StreetClass.Expressway?BeltMinimum:AvenueMinimum))continue;
                var kind=r+.0001<AvenueMinimum?StreetClass.Street:StreetClass.Arterial;
                // The landing or slip protects its immediate approach.
                // Let the other side of a tight bend resume local width.
                if(!Protected(before))Mark(a.Id);
                if(!Protected(after))Mark(b.Id);
                void Mark(int id){if(!narrow.TryGetValue(id,out var old) || kind<old)narrow[id]=kind;}
            }
            foreach(var item in narrow)g.Edges[item.Key].Class=item.Value;
            return narrow.Count;
        }

        // A flood fill measures developable land, not road curvature. Survey
        // the future boulevard while the old inner walk is still being planned.
        // It is too late to move its centre line when the wall comes down:
        // side streets, plots and surviving gates already use these coordinates.
        List<CityPoint> ShoreBoulevard(List<CityPoint> trace)
        {
            if(trace==null || trace.Count<4 || Graph.Survey==null)return trace;
            double area=CityGeometry.SignedArea(trace);
            if(area<1100)return trace;
            double perimeter=0;
            for(int i=0;i<trace.Count;i++)
                perimeter+=(trace[i]-trace[(i+1)%trace.Count]).Length;
            // A small, already round harbour needs its original shopfronts.
            // A second inset on a compact island loses an entire housing row.
            if(4*Math.PI*area>perimeter*perimeter*.835)return trace;
            double half=Graph.LimitedFrontage ? 5.36 : 11.18;
            double pitch=Graph.LimitedFrontage ? 4.8 : 6.4;
            var line=new List<CityPoint>(trace.Count*2);
            for(int i=0;i<trace.Count;i++)
            {
                var a=trace[i];var b=trace[(i+1)%trace.Count];
                int n=(int)Math.Ceiling((b-a).Length/pitch);
                for(int j=0;j<n;j++)line.Add(CityPoint.Lerp(a,b,(double)j/n));
            }
            if(line.Count<6)return trace;
            // Keep the two shoulders on the same bank. An obstructed shoulder
            // constrains just its local arc, not every bend of the peninsula.
            bool Fits(CityPoint a,CityPoint b,double w)
            {
                int n=Math.Max(1,(int)Math.Ceiling((b-a).Length/1.45));
                var edge=(b-a).Normalized.Perp*w;
                for(int i=0;i<=n;i++)
                {
                    var p=CityPoint.Lerp(a,b,(double)i/n);
                    if(!Dry(p) || !Dry(p+edge) || !Dry(p-edge))return false;
                }
                return true;
            }
            CityPoint Along(int i,int direction,double offset)
            {
                var a=line[i];
                for(int k=1;k<line.Count;k++)
                {
                    i=(i+line.Count+direction)%line.Count;
                    var b=line[i];double d=(b-a).Length;
                    if(d>=offset)return CityPoint.Lerp(a,b,offset/d);
                    offset-=d;a=b;
                }
                return a;
            }
            // Re-sample in metres, not by vertex index. The original shoreline
            // can have forty short survey posts immediately next to one chord.
            void Compact(double threshold)
            {
                if(line.Count<8)return;
                int count=0;
                var retained=new List<CityPoint>();
                for(int i=0;i<line.Count;i++)
                {
                    var a=retained.Count==0?line[line.Count-1]:retained[retained.Count-1];
                    var p=line[i];var b=line[(i+1)%line.Count];
                    double left=(a-p).Length,right=(b-p).Length;
                    if(line.Count-count>8 && (Math.Min(left,right)<threshold ||
                       CityGeometry.SegmentDistance(p,a,b,out _)<.115 && left+right<34) &&
                       DryLine(a,b,2) && CityGeometry.SegmentDistance(C,a,b,out _)>.2)
                    {count++;continue;}
                    retained.Add(p);
                }
                line=retained;
            }
            bool Simple()
            {
                int n=line.Count;
                if(!CityGeometry.Contains(line,C) || CityGeometry.SignedArea(line)<area*.82)return false;
                for(int i=0;i<n;i++)
                {
                    var a=line[i];var b=line[(i+1)%n];
                    if((a-b).Length<.14 || !DryLine(a,b,2))return false;
                    for(int j=i+2;j<n;j++)
                    {
                        if(i==0 && j==n-1)continue;
                        var c=line[j];var d=line[(j+1)%n];
                        if(Math.Min(a.X,b.X)>Math.Max(c.X,d.X) || Math.Max(a.X,b.X)<Math.Min(c.X,d.X) ||
                           Math.Min(a.Y,b.Y)>Math.Max(c.Y,d.Y) || Math.Max(a.Y,b.Y)<Math.Min(c.Y,d.Y))continue;
                        if(CityGeometry.Intersect(a,b,c,d,out _,out _))return false;
                    }
                }
                return true;
            }
            // First remove metre-scale quantisation, then lay out the long
            // approaches. The two directions use the same snapshot so that a
            // change in polygon start does not move a neighbourhood.
            var result=trace;
            double sweep=Math.Min(Math.Sqrt(area)*.092,half*2+9);
            foreach(double spread in new[]{.50,.92,1,.74,.46,.30})
            {
                var next=new List<CityPoint>(line.Count);
                for(int i=0;i<line.Count;i++)
                {
                    int n=line.Count;
                    var a=line[(i+n-1)%n];var p=line[i];var b=line[(i+1)%n];
                    double span=spread*sweep;
                    CityPoint Pair(double d)=>(Along(i,-1,d)+Along(i,1,d))*.5;
                    var target=Pair(span)*.24+Pair(span*.61)*.38+Pair(span*.31)*.38;
                    if((target-p).Length<.025){next.Add(p);continue;}
                    double width=Math.Max(8.85,half+.22);
                    if(!Clear(p,width))width=Clear(p,half+.22)?half+.22:2.05;
                    // Try moving the proposed tangent point without clipping
                    // an isthmus. In a tight inlet a smaller move still helps.
                    for(double weight=1;weight>=.12;weight*=.5)
                    {
                        var q=CityPoint.Lerp(p,target,weight);
                        if(!Clear(q,width) || !DryLine(p,q,2))continue;
                        var prev=next.Count>0?next[next.Count-1]:a;
                        if(!DryLine(prev,q,2) || !DryLine(q,b,2))continue;
                        // Do not allow a single narrow neighbour to freeze
                        // every vertex of a broad bank. Enforce a full-width
                        // ribbon where the old and new shoulders both fit.
                        if(width>=half && (!Fits(prev,q,half) && Fits(prev,line[i],half) ||
                           !Fits(q,b,half) && Fits(line[i],b,half)))continue;
                        p=q;break;
                    }
                    next.Add(p);
                }
                line=next;
                Compact(pitch*.68);
                if(Simple())result=line;
            }
            return result;
        }
    }
}
