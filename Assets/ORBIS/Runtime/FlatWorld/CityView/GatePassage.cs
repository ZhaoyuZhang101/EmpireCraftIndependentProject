using System;

namespace Orbis.Flat
{
    // The reservation covers the measured court, drawbridge and door leaf.
    // People already inside clear the same side before the motor can move.
    internal readonly struct GatePassage
    {
        readonly CityPoint centre,axis;
        readonly double half,outside;
        internal readonly int Bit;
        internal GatePassage(CityPoint centre,CityPoint outward,int face,double width,double reach)
        {
            this.centre=centre;
            axis=outward;
            half=width*.5+.15;
            outside=Math.Max(1.25,reach);
            Bit=1<<face;
        }

        internal bool Inside(CityPoint p,double radius)
        {
            var d=p-centre;
            double depth=CityPoint.Dot(d,axis);
            return depth> -1.25-radius && depth<outside+radius &&
                Math.Abs(CityPoint.Cross(d,axis))<half+radius;
        }

        internal bool Entering(CityPoint start,CityPoint finish,double radius)
        {
            var a=start-centre;
            double x=CityPoint.Dot(a,axis),y=CityPoint.Cross(a,axis);
            double left=-1.25-radius,right=outside+radius,side=half+radius;
            if(x>left && x<right && Math.Abs(y)<side)return false;
            var b=finish-centre;
            double u=CityPoint.Dot(b,axis),v=CityPoint.Cross(b,axis);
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
