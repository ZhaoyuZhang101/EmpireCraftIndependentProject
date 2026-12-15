using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        sealed class JoinedPaint
        {
            internal readonly List<(int start,int end)> Vertices=new();
            internal double Cost=double.PositiveInfinity;
            internal CityPoint Left,Right;
            internal int TrackLeft,TrackRight;
            internal float Station;
        }

        static bool BlocksStripe(Road road, CityPoint left, CityPoint right)
        {
            double gap=road.Half+1.85;
            return CityGeometry.SegmentDistance(left,road.A,road.B,out _)<gap ||
                CityGeometry.SegmentDistance(right,road.A,road.B,out _)<gap ||
                CityGeometry.SegmentDistance(road.A,left,right,out _)<gap ||
                CityGeometry.SegmentDistance(road.B,left,right,out _)<gap ||
                CityGeometry.Intersect(left,right,road.A,road.B,out _,out _);
        }

        // Within a short connection choose at most one real crossing. Its two
        // ends must land on opposite freshly clipped footways, on a straight
        // section clear of other arrivals. Do not stop people inside a bend.
        void SurveyCurve(Road r,List<Road> nearby,int first,int start)
        {
            var curve=r.Curve;
            curve.Vertices.Add((start,vertices.Count));
            Paint(r,start,0,0);
            if(r.ChainLength<13 || r.Length<1.4 || r.Half-r.Walk<1.9)return;
            var offset=r.L*(r.Half-.49*r.Walk);
            for(double d=.45;d<=r.Length-.45;d+=.25)
            {
                double at=r.ChainAt+d;
                double near=Math.Min(at,r.ChainLength-at);
                if(near<6)continue;
                // Prefer long, gently changing tangents near the mouth.
                double bend=Math.Abs(r.StartSlope)+Math.Abs(r.EndSlope);
                double cost=Math.Abs(near-8)+bend*14-Math.Min(2,Math.Min(d,r.Length-d));
                if(cost>=curve.Cost)continue;
                var centre=r.A+r.U*d;
                var left=centre+offset;
                var right=centre-offset;
                bool clear=true;
                foreach(var arm in nearby)
                    if(arm.Curve!=curve && BlocksStripe(arm,left,right)){clear=false;break;}
                if(!clear)continue;
                int i=TrackAt(left,first),j=TrackAt(right,first);
                if(i<0 || j<0 || i==j)continue;
                curve.Cost=cost;
                curve.Station=(float)at;
                curve.TrackLeft=i;curve.TrackRight=j;
                curve.Left=left;curve.Right=right;
            }
        }

        void MarkJoinedCrossings(List<Road> border)
        {
            foreach(var road in border)
            {
                var curve=road.Curve;
                if(!road.StartMouth || curve==null || curve.Station<=0)continue;
                Cut(curve.TrackLeft,curve.Left);
                Cut(curve.TrackRight,curve.Right);
                Crossings.Add((curve.Left,curve.Right));
                foreach(var (start,end) in curve.Vertices)
                    for(int i=start;i<end;i++)
                    {
                        var m=markings[i];
                        if(m.w<=0)continue; // both the painted arm and its tactile warning pads
                        if(curve.Station*2f<road.ChainLength)m.y=curve.Station;
                        else m.z=(float)road.ChainLength-curve.Station;
                        markings[i]=m;
                    }
            }
        }
    }
}
