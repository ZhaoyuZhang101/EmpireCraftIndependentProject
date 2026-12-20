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
            if(Inside(start,radius))return false;
            if(Inside(finish,radius))return true;
            // Also stop an unusually long step that traverses both edges.
            if(Math.Abs(finish.X-start.X)+Math.Abs(finish.Y-start.Y)<2.5)return false;
            var arm=axis.Perp*(half+radius);
            var edge=centre-axis*(1.25+radius);
            return CityGeometry.Intersect(start,finish,edge-arm,edge+arm,out _,out _);
        }
    }
}
