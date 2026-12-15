using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        readonly struct Bend
        {
            internal readonly bool Through;
            internal readonly int Extra;
            internal readonly double Split;
            internal int Count=>Cap+Extra;

            internal Bend(int sectors,bool through=false,double halfTurn=0)
            {
                Extra=sectors-Cap;
                Through=through;
                Split=halfTurn;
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

        static Bend InspectBend(CityStreetGraph graph,Road road,bool end)
        {
            if(graph==null || road.Tracks || road.Kind==StreetClass.Lane)return default;
            var edge=graph.Edges[road.Id];
            int node=end?edge.B:edge.A;
            if(CityPoint.Distance(graph.P(node),end?road.B:road.A)>.0001)return default;
            int degree=graph.Degree(node);
            int facets=road.Half>=14?14:road.Half>=7?12:8;
            if(degree==1 && !road.Bridge)return new Bend(facets);
            if(degree==2)
            {
                var next=Continuation(graph,edge,node,out double bend);
                if(next!=null)
                {
                    if(Math.Abs(bend)<.001 || road.Bridge || next.Bridge)return new Bend(Cap,true);
                    int extra=Math.Max(1,(int)Math.Ceiling(Math.Abs(bend)*facets*.68/Math.PI));
                    return new Bend(Cap+extra,true,bend*.5);
                }
            }
            if(road.Half<7 || road.Bridge)return default;
            // A through avenue already covers the whole cap at a T or a
            // crossroads. Refine just the open knuckle of an oblique fork.
            var along=road.U*(end?1:-1);
            foreach(int i in graph.Nodes[node].Edges)
            {
                var other=graph.Edges[i];
                if(i==edge.Id || !other.Alive || other.Class==StreetClass.Rail ||
                    graph.PavedHalfWidth(other.Class)+.01<road.Half)continue;
                var outgoing=graph.P(other.A==node?other.B:other.A)-graph.P(node);
                if(CityPoint.Dot(along,outgoing.Normalized)>.95)return default;
            }
            return new Bend(Math.Min(9,facets));
        }

        static StreetEdge Continuation(CityStreetGraph graph,StreetEdge edge,int node,out double angle)
        {
            angle=0;
            if(graph.Degree(node)!=2)return null;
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
                angle=Math.Atan2(CityPoint.Cross(a,b),dot);
                return next;
            }
            return null;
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
            double x=uv[vertex].x,offset=x+road.Length*.5;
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
    }
}
