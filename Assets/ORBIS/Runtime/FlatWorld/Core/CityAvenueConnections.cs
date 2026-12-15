using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Preserve the founding survey and the existing parcel layout when a city
    // industrialises. Only the streets, decks and new lots need sub-cell banks.
    public interface ICityRoadSurvey
    {
        ICityGroundLimits StreetGround { get; }
    }

    internal static class CityAvenueConnections
    {
        internal static bool Landing(CityStreetGraph g,CityPoint p,CityPoint axis,StreetClass kind)
        {
            var road=g.Survey;
            var edge=axis.Perp*g.PavedHalfWidth(kind);
            bool Dry(CityPoint v)=>!road.IsWater(v.X,v.Y) && !road.StopRoad(v.X,v.Y);
            return Dry(p) && Dry(p-edge) && Dry(p+edge);
        }

        // Resolve the end of a planned grid line against the next real
        // street before secondary frontages and side streets are assigned.
        // Never construct anything across a municipal boundary or the sea.
        internal static int Weave(CityStreetGraph g,int era)
        {
            if(g.Survey==null || era<4)return 0;
            int initial=g.Edges.Count,made=0;
            var choices=new List<(double score,int id,CityPoint join)>();
            for(int i=0;i<initial;i++)
            {
                var e=g.Edges[i];
                if(!e.Alive || e.Born!=g.Generation || e.Era!=era || e.Class!=StreetClass.Arterial || e.Bridge)continue;
                Join(e,e.A,e.B);
                Join(e,e.B,e.A);
            }
            return made;

            void Join(StreetEdge road,int from,int end)
            {
                if(!road.Alive || g.Degree(end)!=1)return;
                var p=g.P(end);
                var dir=(p-g.P(from)).Normalized;
                double half=g.PavedHalfWidth(road.Class);
                double reach=142;
                var finish=p+dir*reach;
                choices.Clear();
                foreach(int id in g.EdgesNear(p,finish,42))
                {
                    if(id==road.Id)continue;
                    var other=g.Edges[id];
                    if(other.Class<StreetClass.Street || other.Class>StreetClass.Trunk ||
                       other.A==from || other.B==from || other.Bridge)continue;
                    var a=g.PA(other);var b=g.PB(other);
                    var axis=(b-a).Normalized;
                    void Offer(CityPoint point,int node)
                    {
                        var v=point-p;double length=v.Length;
                        if(length<.5 || length>reach)return;
                        double dot=CityPoint.Dot(v.Normalized,dir);
                        if(dot<.76)return;
                        bool opposing=node>=0 && g.Degree(node)==1 &&
                            CityPoint.Dot(((node==other.A?b:a)-point).Normalized,v.Normalized)>.88;
                        double tangent=Math.Abs(CityPoint.Dot(axis,v.Normalized));
                        if(!opposing && tangent>.79)return;
                        if(!opposing && length>94)return;
                        if(node>=0 && !opposing && g.Degree(node)>=4)return;
                        if(node>=0 && !opposing)
                        {
                            foreach(int en in g.Nodes[node].Edges)
                            {
                                var incident=g.Edges[en];
                                if(!incident.Alive)continue;
                                var toward=g.P(incident.A==node?incident.B:incident.A)-point;
                                if(CityPoint.Dot(toward.Normalized,v.Normalized)<-.76)return;
                            }
                        }
                        if(!opposing && other.Class==StreetClass.Street && length>48)return;
                        double cost=length+100*(1-dot)+(opposing?-22:18*tangent)
                            +(other.Class==StreetClass.Street?20:0);
                        choices.Add((cost,id,point));
                    }
                    Offer(a,other.A);Offer(b,other.B);
                    if(!CityGeometry.Intersect(p,finish,a,b,out _,out double u))continue;
                    var meet=CityPoint.Lerp(a,b,u);
                    double near=Math.Max(7,half*1.4);
                    if(((meet-a).Length<near && g.Degree(other.A)!=2) ||
                       ((meet-b).Length<near && g.Degree(other.B)!=2))continue;
                    Offer(meet,-1);
                }
                choices.Sort((a,b)=>a.score!=b.score?a.score.CompareTo(b.score):a.id.CompareTo(b.id));
                foreach(var (_,id,q) in choices)
                {
                    if(Link(g,road,p,q,half,(byte)era)){made++;break;}
                }
            }
        }

        static bool Link(CityStreetGraph g,StreetEdge road,CityPoint a,CityPoint b,double half,byte era)
        {
            if(g.Reserves!=null && g.Reserves.Blocked(a,b,half+.18))return false;
            // An existing road between these two points must become the
            // first junction. Do not drill through it to reach another one.
            foreach(int id in g.EdgesNear(a,b,1))
            {
                var edge=g.Edges[id];
                if(edge==road)continue;
                if(CityGeometry.Intersect(a,b,g.PA(edge),g.PB(edge),out double t,out _) &&
                   t>.001 && t<.999)return false;
            }
            bool wet=false;
            double length=(b-a).Length;
            int steps=(int)Math.Ceiling(length);
            var u=(b-a).Normalized;
            for(int j=0;j<=steps;j++)
            {
                var p=CityPoint.Lerp(a,b,(double)j/steps);
                if(g.Survey.StopRoad(p.X,p.Y))return false;
                if(g.Survey.IsWater(p.X,p.Y))wet=true;
            }
            if(!wet)
            {
                if(length>50)return false;
                for(int j=0;j<=steps;j+=2)
                    if(!Landing(g,CityPoint.Lerp(a,b,(double)j/steps),u,road.Class))return false;
                return g.Insert(a,b,road.Class,era).Count>0;
            }
            if(!CityBridgeSurvey.CanCross(g,a,b,road.Class,era))return false;
            return g.InsertBridge(a,b,road.Class,era).Count>0;
        }
    }
}
