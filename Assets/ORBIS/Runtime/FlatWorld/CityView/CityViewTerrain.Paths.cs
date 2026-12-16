using System;

namespace Orbis.Flat
{
    internal sealed partial class CityViewTerrain
    {
        // The three walking lanes use the same terrain as Ground. If none
        // of the four bilinear voters anywhere in their bounds can be wet,
        // the entire pavement is dry. A single possible wet vote falls back
        // to the full point/deck test. This does not decide wall clearance.
        internal bool DryPavement(CityPoint a,CityPoint b,double margin)
        {
            margin+=.001;
            double left=Math.Min(a.X,b.X)-margin,right=Math.Max(a.X,b.X)+margin;
            double bottom=Math.Min(a.Y,b.Y)-margin,top=Math.Max(a.Y,b.Y)+margin;
            for(int k=bands.Length-1;k>=0;k--)
            {
                var band=bands[k];
                double limit=band.Half-.5*band.Pitch;
                if(k!=0 && (left>=limit || right<=-limit || bottom>=limit || top<=-limit))continue;

                // Match Band.Sample exactly, including its clamped outer edge.
                int last=band.N-1;
                int x0=Math.Clamp((int)Math.Floor((left+band.Half)/band.Pitch-.5),0,last);
                int x1=Math.Clamp((int)Math.Floor((right+band.Half)/band.Pitch-.5)+1,0,last);
                int y0=Math.Clamp((int)Math.Floor((bottom+band.Half)/band.Pitch-.5),0,last);
                int y1=Math.Clamp((int)Math.Floor((top+band.Half)/band.Pitch-.5)+1,0,last);
                for(int j=y0;j<=y1;j++)
                {
                    int start=j*band.N;
                    for(int i=x0;i<=x1;i++)
                        if(band.Kind[start+i] is Sea or River)return false;
                }
                if(left>-limit && right<limit && bottom>-limit && top<limit)break;
            }
            return true;
        }
    }
}
