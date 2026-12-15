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
                    var arm=ProjectArm(id,e,peer.Era,soil,projection,from,to,half);
                    if(arm.Length>.001)border.Add(arm);
                }
            }
            return border;
        }

        // A similarity transform preserves signed cap angles. Keeping them
        // through the projection prevents a tiny second pavement sliver at
        // the outside of a bend. A withdrawn tip is no longer a native cap.
        static Road ProjectArm(int id,CityStreetAccess.Edge e,int era,Color32 soil,
            CityStreetJoin.Transform projection,CityPoint from,CityPoint to,double half)
        {
            return new Road(id,projection.Apply(from),projection.Apply(to),e.Kind,half,false,era,era,soil,false,
                unit:projection.Scale,
                tipA:CityPoint.Distance(e.A,from)<=.0001?e.StartCap:default,
                tipB:CityPoint.Distance(e.B,to)<=.0001?e.EndCap:default);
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
