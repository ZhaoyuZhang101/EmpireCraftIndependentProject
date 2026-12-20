using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal readonly struct Bend
        {
            internal readonly bool Through;
            internal readonly int Extra;
            internal readonly double Split;
            internal readonly byte Trim;
            internal int Count=>Cap+Extra;

            internal Bend(int sectors,bool through=false,double halfTurn=0,byte trim=0)
            {
                Extra=sectors-Cap;
                Through=through;
                Split=halfTurn;
                Trim=trim;
            }

            // The same rim defines the mesh, its clipping planes and the
            // walk graph. Keep the two kerb ends intact on a flattened tip.
            internal CityPoint Offset(CityPoint axis,double angle)
            {
                double depth=Trim==1?.45:Trim==2?.74:1;
                // Intersect an oblique fork with a short, rounded bevel.
                // Bound the mitre along the bisector even at acute angles.
                double x=Math.Sin(angle),y=Math.Cos(angle);
                double reach=Trim==2?Math.Min(1.25,1/Math.Pow(x*x*x*x*x*x+y*y*y*y*y*y,1.0/6)):1;
                return (axis*(x*depth)-axis.Perp*y)*reach;
            }

            // The two visible halves meet on exactly the same bisector. Every
            // chord beyond it lies inside the continuing arm, so a short bend
            // does not pay the cost of a second finely tessellated semicircle.
            internal double Bearing(int i)
            {
                if(Split==0)return i*(Math.PI/Count);
                int j=Split<0?Count-i:i;
                double half=Math.Abs(Split);
                double angle=j<=Extra?half*j/Extra:half+(Math.PI-half)*(j-Extra)/Cap;
                return Split<0?Math.PI-angle:angle;
            }
        }

        static int EndFacets(double half)=>half>=14?14:half>=7?12:8;

        static Bend InspectBend(CityStreetGraph graph,Road road,bool end)
        {
            if(graph==null || road.Tracks)return default;
            var edge=graph.Edges[road.Id];
            int node=end?edge.B:edge.A;
            if(CityPoint.Distance(graph.P(node),end?road.B:road.A)>.0001)return default;
            return InspectBend(graph,edge,end,road.Half);
        }

        // A neighbouring sheet needs the exact same clipping planes, even
        // after the source graph has been evicted from the near cache.
        internal static Bend InspectBend(CityStreetGraph graph,StreetEdge edge,bool end,double half)
        {
            int node=end?edge.B:edge.A;
            int degree=graph.Degree(node);
            int facets=EndFacets(half);
            if(degree==1 && !edge.Bridge)return new Bend(6,trim:1);
            if(edge.Class==StreetClass.Lane)return default;
            if(degree==2 || degree==3)
            {
                var next=Continuation(graph,edge,node,out double bend);
                if(next!=null)
                {
                    if(Math.Abs(bend)<.001 || edge.Bridge || next.Bridge)return new Bend(Cap,true);
                    int extra=Math.Max(1,(int)Math.Ceiling(Math.Abs(bend)*facets*.68/Math.PI));
                    return new Bend(Cap+extra,true,bend*.5);
                }
            }
            if(half<7 || edge.Bridge)return default;
            // A through avenue already covers the whole cap at a T or a
            // crossroads. Refine just the open knuckle of an oblique fork.
            var along=(graph.P(node)-graph.P(end?edge.A:edge.B)).Normalized;
            foreach(int i in graph.Nodes[node].Edges)
            {
                var other=graph.Edges[i];
                if(i==edge.Id || !other.Alive || other.Class==StreetClass.Rail ||
                    graph.PavedHalfWidth(other.Class)+.01<half)continue;
                var outgoing=graph.P(other.A==node?other.B:other.A)-graph.P(node);
                if(CityPoint.Dot(along,outgoing.Normalized)>.95)return default;
            }
            return new Bend(8,trim:2);
        }

        static StreetEdge Continuation(CityStreetGraph graph,StreetEdge edge,int node,out double angle)
        {
            angle=0;
            int degree=graph.Degree(node);
            if(degree!=2 && (degree!=3 || Branch(graph,edge,node)==null))return null;
            foreach(int id in graph.Nodes[node].Edges)
            {
                var next=graph.Edges[id];
                if(id==edge.Id || !next.Alive || next.Class!=edge.Class)continue;
                var a=graph.P(node)-graph.P(edge.A==node?edge.B:edge.A);
                var b=graph.P(next.A==node?next.B:next.A)-graph.P(node);
                if(a.Length<.001 || b.Length<.001)return null;
                a=a.Normalized;b=b.Normalized;
                double dot=CityPoint.Dot(a,b);
                // Keep bridge decks on their surveyed axis. Do not draw
                // parallel lanes through a retraced spur or hairpin.
                if(dot < (edge.Bridge || next.Bridge ? .96 : -.34))return null;
                if(degree==3 && dot<.60)return null;
                angle=Math.Atan2(CityPoint.Cross(a,b),dot);
                return next;
            }
            return null;
        }

        // Distinguish a narrow driveway from a fork of equal roads. A
        // lane only interrupts the adjoining verge, never the centre paint.
        static StreetEdge Branch(CityStreetGraph graph,StreetEdge edge,int node)
        {
            if(edge.Class is not (StreetClass.Arterial or StreetClass.Trunk or StreetClass.Expressway) ||
                edge.Bridge && !CityBridgeSurvey.IsFlyover(graph,edge))return null;
            StreetEdge arm=null,spur=null;
            foreach(int id in graph.Nodes[node].Edges)
            {
                var next=graph.Edges[id];
                if(id==edge.Id || !next.Alive)continue;
                if(next.Bridge && !CityBridgeSurvey.IsFlyover(graph,next))return null;
                if(next.Class==edge.Class && arm==null)arm=next;
                else if(next.Class<=StreetClass.Street && spur==null)spur=next;
                else return null;
            }
            if(arm==null || spur==null)return null;
            return edge.Class!=StreetClass.Expressway || graph.IsSlipArm(spur,node)?spur:null;
        }

        static float SideOpening(CityStreetGraph graph,Road road,int node,bool end)
        {
            var branch=Branch(graph,graph.Edges[road.Id],node);
            if(branch==null)return -1;
            var axis=graph.P(branch.A==node?branch.B:branch.A)-graph.P(node);
            double half=graph.PavedHalfWidth(branch.Class);
            bool ramp=graph.IsSlipArm(branch,node);
            if(!ramp && Math.Abs(CityPoint.Dot(axis,road.L))+half<road.Half-road.Walk)return -1;
            axis=axis.Normalized;
            double side=CityPoint.Dot(axis,road.L);
            if(Math.Abs(side)<.22)return 0;
            double skew=CityPoint.Dot(axis,end?road.U*-1:road.U);
            double along=((road.Half-road.Walk)*skew+half+.28)/Math.Abs(side);
            if(along<=0)return -1;
            if(along>22 && !ramp)return 0;
            along=Math.Min(22,along);
            // Between the uninterrupted (-1) and signal-only (< -1.5)
            // sentinels, reserve 0.25 for each side and .01 per metre.
            return (float)(-1.01-(side>0 ? .25 : 0)-along*.01);
        }

        internal readonly struct Stripe
        {
            internal readonly double Mid,Scale,From,To,Total;
            internal Stripe(double mid,double scale,double from,double to,double total)
            {
                Mid=Math.IEEERemainder(mid,6.4);
                Scale=scale;From=from;To=to;Total=total;
            }
        }

        // Cache per bake, not per frame. Follow both directions past the
        // crop boundary and choose a canonical origin even for closed rings.
        internal sealed class StreetMeasure
        {
            readonly Dictionary<int,Stripe> pitch=new();
            readonly List<(int id,int sign,double length)> segments=new();

            internal void Clear()=>pitch.Clear();

            internal Stripe Get(CityStreetGraph graph,StreetEdge edge)
            {
                if(pitch.TryGetValue(edge.Id,out var cached))return cached;
                int node=edge.A;
                var start=edge;
                var least=edge;
                bool closed=false;
                while(true)
                {
                    var previous=Continuation(graph,start,node,out _);
                    if(previous==null)break;
                    if(previous.Id==edge.Id)
                    {
                        closed=true;start=least;node=Math.Min(least.A,least.B);
                        break;
                    }
                    if(previous.Id<least.Id)least=previous;
                    node=previous.A==node?previous.B:previous.A;
                    start=previous;
                }
                int origin=node;
                double total=0;
                var e=start;
                segments.Clear();
                do
                {
                    int sign=e.A==node?1:-1;
                    double length=CityPoint.Distance(graph.PA(e),graph.PB(e));
                    segments.Add((e.Id,sign,length));
                    total+=length;
                    node=sign>0?e.B:e.A;
                    e=Continuation(graph,e,node,out _);
                }
                while(e!=null && e.Id!=start.Id);
                // Fit an integer number of dashes on closed lengths; open
                // lengths retain the 6.4 m pitch, regardless of orientation.
                double scale=closed && total>=6.4?6.4*Math.Round(total/6.4)/total:1;
                double station=!closed && node<origin?-total:0;
                foreach(var arm in segments)
                {
                    double u=Math.Abs(station),v=Math.Abs(station+arm.length);
                    pitch[arm.id]=new Stripe(arm.sign*(station+arm.length*.5)*scale,scale,
                        arm.sign>0?u:v,arm.sign>0?v:u,total);
                    station+=arm.length;
                }
                return pitch[edge.Id];
            }
        }

        StreetMeasure measure;
        void AssignPitch(CityStreetGraph graph,StreetEdge edge,Road road)
        {
            road.Pitch=(measure??=new()).Get(graph,edge);
            // A funded T may split this link in two after the street graph
            // was serialized. The remaining end still meets its next bend.
            if(road.OpenStart || road.OpenEnd)
            {
                var q=road.Pitch;
                var baseMid=(graph.PA(edge)+graph.PB(edge))*.5;
                double shift=CityPoint.Dot(road.Mid-baseMid,road.U);
                road.Pitch=new Stripe(q.Mid+shift*q.Scale,q.Scale,q.From,q.To,q.Total);
            }
            road.StartSlope=-Math.Tan(road.Start.Split);
            road.EndSlope=-Math.Tan(road.End.Split);
        }

        float StripePitch(Road road,int vertex)
        {
            // The perpendicular projection on each arm has a different
            // length on a corner's inside and outside. Interpolate the
            // corrections to the two mitres independently for each edge.
            // Keep UV.x untouched: zebra and stop bars are world distances.
            double x=ink[vertex].UV.x,offset=x+road.Length*.5;
            var p=vertices[vertex];
            double y=(p.x-road.Mid.X)*road.L.X+(p.z-road.Mid.Y)*road.L.Y;
            double a=y*road.StartSlope,b=y*road.EndSlope;
            double from=Math.Max(0,a),to=road.Length+Math.Min(0,b);
            double t=Math.Clamp((offset-from)/Math.Max(.001,to-from),0,1);
            double station=road.Pitch.Mid+(x-a-(b-a)*t)*road.Pitch.Scale;
            // Store the signed phase correction in W's unused 0.00..0.10
            // fraction. A bridge uses 0.25 and a guide uses its own range.
            return (float)((32+Math.Clamp(station-x,-30,30))/1024);
        }

        // Spans() has already established that this corner lies strictly
        // inside the two arms. Their opposite continuations are completely
        // covered here, even if a narrow side road crosses a wide avenue.
        static bool CoveredEnd(Road arm,Road candidate)
        {
            if(candidate.Half>arm.Half || candidate.Bridge || arm.Bridge ||
                candidate.Join!=arm.Join)return false;
            double dot=CityPoint.Dot(arm.U,candidate.U);
            if(dot>.99999999)return arm.A.Equals(candidate.B) || arm.B.Equals(candidate.A);
            if(dot<-.99999999)return arm.A.Equals(candidate.A) || arm.B.Equals(candidate.B);
            return false;
        }

        // Each crossing corner is shared by two independent road cuts.
        // Work in their normalized pavement widths to obtain the same
        // ellipse and height from either side, even on unequal approaches.
        // Split each half at 22.5 degrees. These normalized chord slopes
        // are independent of road width and the angle between the streets.
        static readonly double SplitGap=Math.Cos(Math.PI/8)-Math.Sin(Math.PI/8);
        static readonly double SplitInset=1-Math.Cos(Math.PI/8);
        static readonly double MidInset=1-Math.Sqrt(.5);
        static readonly double OuterSlope=SplitInset/(1-SplitGap);
        static readonly double InnerSlope=(MidInset-SplitInset)/SplitGap;

        void RoundedCorner(List<CityPoint> polygon,Road road,Plane face,Plane side,
            Plane gap,int era,double radius)
        {
            var inside=Rent();var outside=Rent();
            Split(polygon,gap.Level(radius*SplitGap),inside,outside);
            if(outside.Count>=3)CornerPanel(outside,road,face.Mix(side,OuterSlope,radius*OuterSlope),era);
            if(inside.Count>=3)CornerPanel(inside,road,face.Mix(side,InnerSlope,radius*MidInset),era);
            Return(outside);Return(inside);
        }

        static double LocalCornerRadius(Road a,Road b,int era,double cosine)
        {
            double half=Math.Min(a.Half,b.Half);
            if(era<4 || half<1.8)return 0;
            bool lane=a.Kind==StreetClass.Lane || b.Kind==StreetClass.Lane;
            if(!lane && (era<5 || half<3 ||
                a.Kind!=StreetClass.Street && b.Kind!=StreetClass.Street))return 0;
            double minimum=lane?.75:1.6;
            double preferred=lane?(half<2.25?.75:.95):(half<4?1.6:1.9);
            // At the shared bisector the curb must leave a walkable strip
            // on both sides of the A* trace. Try the tighter standard radius
            // before retaining a bevel at an extremely acute unsurveyable tip.
            double reach=(a.Walk+b.Walk+Math.Sqrt(2*a.Walk*b.Walk*(1+cosine)))/(1-cosine);
            double limit=reach*(1-Lip/.51-.01);
            return preferred<=limit?preferred:minimum<=limit?minimum:0;
        }

        // At angle t from the first inward normal the circular fillet is
        // R*(1-cos(t)) from that kerb. Each face stops at the SAME point
        // where the two normalized displacements agree. This keeps a true
        // metre radius even between a lane and a wider oblique street.
        void LocalCorner(List<CityPoint> polygon,Road road,Plane face,Plane side,Plane gap,
            int era,double radius,double otherWalk,double cosine)
        {
            double phi=Math.Acos(cosine);
            double ratio=Math.Sqrt(otherWalk/road.Walk);
            double turn=2*Math.Atan2(Math.Sin(phi*.5),ratio+Math.Cos(phi*.5));
            int steps=Math.Max(2,(int)Math.Ceiling(turn/(Math.PI/12)-1e-7));
            double start=0,prior=radius*(1-cosine)/otherWalk;
            var rest=polygon;
            for(int i=1;i<=steps && rest.Count>=3;i++)
            {
                double t=turn*i/steps;
                double end=radius*(1-Math.Cos(t))/road.Walk;
                double next=i==steps?0:radius*(1-Math.Cos(phi-t))/otherWalk-end;
                double slope=(end-start)/(prior-next);
                var lip=face.Mix(side,slope,start+slope*prior);
                // The walk must stay halfway across the remaining width,
                // including where an acute return has a very narrow wedge.
                var trace=face.Mix(lip,.49,0);
                if(i==steps)CornerPanel(rest,road,lip,era,trace);
                else
                {
                    var inside=Rent();var outside=Rent();
                    Split(rest,gap.Level(next),inside,outside);
                    if(outside.Count>=3)CornerPanel(outside,road,lip,era,trace);
                    Return(outside);
                    if(rest!=polygon)Return(rest);
                    rest=inside;
                }
                start=end;prior=next;
            }
            if(rest!=polygon)Return(rest);
        }

        void CornerPanel(List<CityPoint> corner,Road road,Plane chamfer,int era,Plane? centreline=null)
        {
            var lane=Rent();var walk=Rent();
            Split(corner,chamfer.Level(-1),lane,walk);
            Panel(lane,chamfer,road,0,era);
            Kerb(walk,road,chamfer,era,centreline:centreline);
            Return(lane);Return(walk);
        }
    }
}
