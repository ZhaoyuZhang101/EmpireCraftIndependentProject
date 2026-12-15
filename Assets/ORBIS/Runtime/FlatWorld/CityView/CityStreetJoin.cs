using System;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetAccess
    {
        readonly double[] widths;
        internal double HalfWidth(StreetClass kind) => widths[(int)kind];
        // A short paid road may already run from one stone gate to another.
        // Only pave an existing entrance, never a new opening in a curtain.
        internal bool StoneMouth(TownSite site, PlanetLocation at, out StreetClass kind, out double half)
        {
            kind=default;half=0;
            if(widths==null || !StoneGates)return false;
            var local=site.LocalMetres(at);
            var p=new CityPoint(local.x,local.y);
            foreach(var gate in gates)
            {
                if(CityPoint.Distance(gate.Point,p)>.035 || gate.Kind>=StreetClass.Expressway)continue;
                kind=gate.Kind;
                half=Math.Min(2.92,widths[(int)kind]);
                return half>0;
            }
            return false;
        }

        internal bool Mouth(TownSite site, PlanetLocation at, out StreetClass kind, out double half)
        {
            kind=default;
            half=0;
            if(widths==null || Era<4 || gates.Count!=0)return false;
            var local=site.LocalMetres(at);
            var p=new CityPoint(local.x,local.y);
            if(!Nearest(p,true,out var match,.03) || CityPoint.Distance(match.Point,p)>.03 ||
                match.Kind>=StreetClass.Expressway)return false;
            kind=match.Kind;
            half=widths[(int)kind];
            return half>0;
        }
    }

    // A detached survey of an existing, fully open connection. It has no
    // construction state, ownership or pathfinding rights of its own.
    internal sealed class CityStreetJoin
    {
        internal readonly int A, B, Era;
        internal readonly CityStreetAccess Left, Right;
        internal readonly StreetClass Kind;
        internal readonly double HalfA, HalfB;
        internal readonly CityPoint[] PathA, PathB;
        internal readonly Transform IntoA, IntoB;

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
            StreetClass kind,double halfAngle,CityPoint[] path,CityPoint firstB,CityPoint lastB)
        {
            A=a.Key; B=b.Key;
            Left=left; Right=right;
            Era=Math.Min(left.Era,right.Era);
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
    }
}
