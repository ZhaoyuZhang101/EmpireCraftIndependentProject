using System;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetAccess
    {
        readonly double[] widths;
        internal double HalfWidth(StreetClass kind) => widths[(int)kind];
        // A short paid road can join a walled market to an open village.
        // The village still needs a surveyed street exactly under the landing.
        internal bool VillageMouth(TownSite site,PlanetLocation at,out StreetClass kind,out double half)
        {
            kind=default;half=0;
            if(!site.Village || !OpenVillage || RoadEra<2 || !OpenMouth(site,at,out kind,out half))return false;
            half=Math.Min(2.92,half);
            return true;
        }

        internal bool MeasuredDoor(TownSite site,PlanetLocation at,out Entry entry)
        {
            entry=default;
            if(!MeasuredGates)return false;
            var local=site.LocalMetres(at);
            var p=new CityPoint(local.x,local.y);
            foreach(var gate in gates)
                if((gate.Point-p).Length<=.035 && gate.Kind<StreetClass.Expressway)
                {
                    entry=gate;
                    return true;
                }
            return false;
        }

        // Only pave an existing entrance, never a new opening in a curtain.
        internal bool StoneMouth(TownSite site, PlanetLocation at, out StreetClass kind, out double half)
        {
            kind=default;half=0;
            if(widths==null || !StoneGates || !MeasuredDoor(site,at,out var gate))return false;
            kind=gate.Kind;
            half=Math.Min(2.92,widths[(int)kind]);
            return half>0;
        }

        internal bool Mouth(TownSite site, PlanetLocation at, out StreetClass kind, out double half)
        {
            kind=default;half=0;
            return RoadEra>=4 && OpenMouth(site,at,out kind,out half);
        }

        bool OpenMouth(TownSite site,PlanetLocation at,out StreetClass kind,out double half)
        {
            kind=default;half=0;
            if(widths==null || gates.Count!=0)return false;
            var local=site.LocalMetres(at);
            var p=new CityPoint(local.x,local.y);
            if(!Nearest(p,true,out var match,.03) || CityPoint.Distance(match.Point,p)>.03 ||
                match.Kind>=StreetClass.Expressway)return false;
            kind=match.Kind;
            half=widths[(int)kind];
            return half>0;
        }

        // Do not move a through junction, bridge, house entrance or gate.
        // Only the free end of the final dry length may be drawn back.
        internal double TailLength(Entry end)
        {
            foreach(var e in roads)
            {
                if(e.Kind!=end.Kind || !(e.TipA && e.A.Equals(end.Point)) &&
                    !(e.TipB && e.B.Equals(end.Point)))continue;
                double room=CityPoint.Distance(e.A,e.B)*.72;
                foreach(var gate in gates)
                {
                    double d=CityPoint.Distance(end.Point,gate.Point);
                    if(d<room+4)room=d-4;
                }
                return Math.Max(0,Math.Min(10,room));
            }
            return 0;
        }

        internal bool ThresholdBehind(CityPoint mouth,out Entry entrance)
        {
            entrance=default;
            double best=22;
            foreach(var gate in gates)
            {
                var delta=mouth-gate.Point;
                if(gate.Kind!=StreetClass.Trunk || delta.Length>=best ||
                    CityPoint.Dot(delta,gate.Out)<delta.Length*.7)continue;
                bool same=false;
                foreach(var edge in roads)
                {
                    if(edge.Kind!=gate.Kind ||
                        CityGeometry.SegmentDistance(gate.Point,edge.A,edge.B,out _)>.01 ||
                        CityGeometry.SegmentDistance(mouth,edge.A,edge.B,out _)>.01)continue;
                    same=true;
                    break;
                }
                if(!same)continue;
                entrance=gate;
                best=delta.Length;
            }
            return best<22;
        }
    }

    // A detached survey of an existing connection. Two overlapping road caps
    // can be joined visually before the funded works open to through traffic.
    internal sealed class CityStreetJoin
    {
        internal readonly int A, B, Era;
        internal readonly CityStreetAccess Left, Right;
        internal readonly StreetClass Kind;
        internal readonly double HalfA, HalfB;
        internal readonly CityPoint[] PathA, PathB;
        internal readonly Transform IntoA, IntoB;
        internal readonly CityPoint? TipA,TipB;
        internal readonly bool Passable;

        // Fit the two true mouths, not two projected pixels. A change of chart
        // near a pole or at the date line must not reverse the side of a street.
        internal readonly struct Transform
        {
            readonly CityPoint from, to, axis;
            internal readonly double Scale;
            internal Transform(CityPoint start,CityPoint end,CityPoint a,CityPoint b)
            {
                from=start;
                to=a;
                var u=end-start;
                var v=b-a;
                double d=CityPoint.Dot(u,u);
                axis=new CityPoint(CityPoint.Dot(u,v)/d,CityPoint.Cross(u,v)/d);
                Scale=axis.Length;
            }
            internal CityPoint Apply(CityPoint p)
            {
                p-=from;
                return to+axis*p.X+axis.Perp*p.Y;
            }
        }

        internal CityStreetJoin(TownSite a,TownSite b,CityStreetAccess left,CityStreetAccess right,
            StreetClass kind,double halfAngle,CityPoint[] path,CityPoint firstB,CityPoint lastB,
            CityPoint? tipA=null,CityPoint? tipB=null,bool passable=true,bool neighbourhood=false)
        {
            A=a.Key; B=b.Key;
            TipA=tipA;TipB=tipB;Passable=passable;
            Left=left; Right=right;
            Era=a.Village!=b.Village && a.City!=null && (a.City==b.City || neighbourhood)
                ? Math.Min(left.RoadEra,right.RoadEra) : Math.Min(left.Era,right.Era);
            Kind=kind;
            PathA=path;
            var first=path[0];var last=path[path.Length-1];
            IntoB=new Transform(first,last,firstB,lastB);
            IntoA=new Transform(firstB,lastB,first,last);
            PathB=new CityPoint[path.Length];
            for(int i=0;i<path.Length;i++) PathB[i]=IntoB.Apply(path[i]);
            HalfA=halfAngle/a.Scale;
            HalfB=HalfA*IntoB.Scale;
        }
        internal int Other(int key)=>key==A?B:A;
        internal CityPoint[] Path(int key)=>key==A?PathA:PathB;
        internal Transform Into(int key)=>key==A?IntoA:IntoB;
        internal CityPoint Trim(int key,CityPoint p)
        {
            var tip=key==A?TipA:TipB;
            if(!tip.HasValue || CityPoint.Distance(p,tip.Value)>.0001)return p;
            return key==A?PathA[0]:PathB[PathB.Length-1];
        }
    }
}
