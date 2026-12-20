using System;

namespace Orbis.Flat
{
    // The reservation covers the measured court, drawbridge and door leaf.
    // People already inside clear the same side before the motor can move.
    internal readonly struct GatePassage
    {
        internal readonly CityPoint Centre,Axis;
        readonly double half,outside,inside;
        internal readonly int Bit;
        internal GatePassage(CityPoint centre,CityPoint outward,int face,double width,double reach)
        {
            Centre=centre;
            Axis=outward;
            inside=1.25;
            half=width*.5+.15;
            outside=Math.Max(1.25,reach);
            Bit=1<<face;
        }

        // A shared street has one active walker graph. Scale the whole
        // threshold into that chart, including the two safety margins.
        internal GatePassage(GatePassage door,CityPoint centre,CityPoint tip)
        {
            Bit=door.Bit;
            Centre=centre;
            var delta=tip-centre;
            double scale=delta.Length;
            Axis=delta.Normalized;
            inside=door.inside*scale;
            outside=door.outside*scale;
            half=door.half*scale;
        }

        internal bool Inside(CityPoint p,double radius)
        {
            var d=p-Centre;
            double depth=CityPoint.Dot(d,Axis);
            return depth> -inside-radius && depth<outside+radius &&
                Math.Abs(CityPoint.Cross(d,Axis))<half+radius;
        }

        internal bool Entering(CityPoint start,CityPoint finish,double radius)
        {
            var a=start-Centre;
            double x=CityPoint.Dot(a,Axis),y=CityPoint.Cross(a,Axis);
            double left=-inside-radius,right=outside+radius,side=half+radius;
            if(x>left && x<right && Math.Abs(y)<side)return false;
            var b=finish-Centre;
            double u=CityPoint.Dot(b,Axis),v=CityPoint.Cross(b,Axis);
            if(x<=left && u<=left || x>=right && u>=right || y<=-side && v<=-side || y>=side && v>=side)
                return false;
            // Clip the whole step, including short oblique cuts through
            // a corner with both feet outside the doorway.
            double first=0,last=1;
            return Clip(x,u,left,right,ref first,ref last) && Clip(y,v,-side,side,ref first,ref last);
        }

        static bool Clip(double from,double to,double min,double max,ref double first,ref double last)
        {
            if(from==to)return from>min && from<max;
            double a=(min-from)/(to-from),b=(max-from)/(to-from);
            first=Math.Max(first,Math.Min(a,b));
            last=Math.Min(last,Math.Max(a,b));
            return first<last;
        }
    }
}
