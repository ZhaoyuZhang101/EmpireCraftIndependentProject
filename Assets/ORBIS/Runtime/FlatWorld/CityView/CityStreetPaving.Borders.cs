using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        internal int JoinedSpans { get; private set; }

        // A owns the connection; B trims its own paving at the same surveyed
        // road. Include only a collar of B as cutters in A and vice versa.
        // No satellite renderer, path graph, saved city street or extra pass.
        static List<Road> BorderRoads(CityStreetJoin[] joins,int key,Color32 soil,
            CityPoint centre,double extent,List<Road> visible)
        {
            var border=new List<Road>();
            int segment=int.MinValue;
            var added=new HashSet<(int,int)>();
            foreach(var join in joins)
            {
                bool owns=join.A==key;
                var path=join.Path(key);
                double radius=owns?join.HalfA:join.HalfB;
                var peer=owns?join.Right:join.Left;
                var projection=join.Into(key);
                var pivot=owns?path[path.Length-1]:path[0];
                int farKey=join.Other(key);
                var paint=owns && join.Era>=5 ? new JoinedPaint() : null;
                double chain=0,station=0;
                for(int i=1;i<path.Length;i++)chain+=CityPoint.Distance(path[i-1],path[i]);
                for(int i=1;i<path.Length;i++)
                {
                    var leg=new Road(segment++,path[i-1],path[i],join.Kind,radius,false,join.Era,join.Era,soil,true,
                        unit:owns?1:join.IntoB.Scale);
                    if(leg.Length<=.001)continue;
                    leg.Curve=paint;
                    leg.StartMouth=i==1;
                    leg.EndMouth=i==path.Length-1;
                    leg.ChainAt=station;
                    leg.ChainLength=chain;
                    double Mitre(CityPoint u)=>-CityPoint.Dot(u,leg.L)/Math.Max(.25,1+CityPoint.Dot(leg.U,u));
                    if(i>1)leg.StartSlope=Mitre((path[i-1]-path[i-2]).Normalized);
                    if(i+1<path.Length)leg.EndSlope=Mitre((path[i+1]-path[i]).Normalized);
                    station+=leg.Length;
                    border.Add(leg);
                    if(owns && leg.InView(centre,extent))visible.Add(leg);
                }
                var streets=peer.PublicRoads;
                for(int i=0;i<streets.Count;i++)
                {
                    var e=streets[i];
                    if(e.Kind>=StreetClass.Expressway)continue;
                    var from=join.Trim(farKey,e.A);
                    var to=join.Trim(farKey,e.B);
                    var a=projection.Apply(from);
                    var b=projection.Apply(to);
                    double nativeHalf=peer.HalfWidth(e.Kind);
                    double half=nativeHalf*projection.Scale;
                    if(CityGeometry.SegmentDistance(pivot,a,b,out _)>radius+half+CornerReach ||
                        !added.Add((farKey,i)))continue;
                    // In a collinear overlap the lower town key wins on both
                    // sheets, regardless of which one the camera is tracking.
                    int id=(farKey<key?-1000000000:1000000000)+border.Count;
                    // This clipping arm must be tessellated like its actual
                    // street. A four-sided cutter against an eight-sided cap
                    // leaves the two sidewalk centrelines several cm apart.
                    // A paper crop or a withdrawn road end is not a cul-de-sac.
                    int facets=e.Kind==StreetClass.Lane || peer.Era<=1 ? 0 : EndFacets(nativeHalf);
                    var arm=new Road(id,a,b,e.Kind,half,false,peer.Era,peer.Era,soil,false,
                        unit:projection.Scale,
                        tipA:e.TipA && !e.ClippedA && CityPoint.Distance(e.A,from)<=.0001?facets:0,
                        tipB:e.TipB && !e.ClippedB && CityPoint.Distance(e.B,to)<=.0001?facets:0);
                    if(arm.Length>.001)border.Add(arm);
                }
            }
            return border;
        }

        static void AddBorderCuts(Road r,List<Road> border,List<Road> touching,List<Road> nearby)
        {
            bool meets=r.Join;
            foreach(var leg in border)
            {
                if(!leg.Join || leg==r || !leg.InView(r.Mid,r.Length*.5+r.Half+CornerReach))continue;
                if(!r.Touches(leg,CornerReach) && !CityGeometry.Intersect(r.A,r.B,leg.A,leg.B,out _,out _))continue;
                nearby.Add(leg);
                if(!r.Touches(leg) && !CityGeometry.Intersect(r.A,r.B,leg.A,leg.B,out _,out _))continue;
                touching.Add(leg);
                meets=true;
            }
            if(!meets)return;
            foreach(var other in border)
            {
                if(other.Join || !r.Touches(other,CornerReach))continue;
                nearby.Add(other);
                if(r.Touches(other))touching.Add(other);
            }
        }
    }
}
