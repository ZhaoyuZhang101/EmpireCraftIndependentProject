using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public sealed partial class CityGrowth
    {
        // A tributary missed by the ten metre growth lattice can intersect
        // two adjacent curtain segments. A bridge cannot rest on that wet
        // joint. Move only the affected arc inland before cutting any gates.
        internal static List<CityPoint> DryCircuit(List<CityPoint> ring,CityPoint centre,
            ICityGroundLimits fine,ICityTerrain coarse=null)
        {
            if(fine==null || ring.Count<3)return ring;
            double initial=CityGeometry.SignedArea(ring);
            bool Dry(CityPoint p)=>!fine.IsWater(p.X,p.Y) && !fine.IsSteep(p.X,p.Y) &&
                (coarse==null || !(coarse.IsWater(p.X,p.Y) || coarse.IsSteep(p.X,p.Y)));
            bool Clear(CityPoint a,CityPoint b)
            {
                int count=Math.Max(1,(int)Math.Ceiling((b-a).Length/.95));
                var offset=(b-a).Normalized.Perp*2.7;
                for(int j=0;j<=count;j++)
                {
                    var p=CityPoint.Lerp(a,b,(double)j/count);
                    if(!Dry(p) || !Dry(p+offset) || !Dry(p-offset))return false;
                }
                return true;
            }
            int remaining=6;
            for(int i=0;i<ring.Count && remaining>0;i++)
            {
                int next=(i+1)%ring.Count;
                var a=ring[i];var b=ring[next];
                int samples=Math.Max(1,(int)Math.Ceiling((b-a).Length/.85));
                for(int j=0;j<=samples;j++)
                {
                    var point=CityPoint.Lerp(a,b,(double)j/samples);
                    if(!fine.IsWater(point.X,point.Y))continue;
                    remaining--;
                    var adjusted=Detour(point,i);
                    if(adjusted!=null){ring=adjusted;i=-1;}
                    break;
                }
            }
            return ring;

            List<CityPoint> Detour(CityPoint point,int edge)
            {
                int n=ring.Count;
                CityPoint Walk(int direction,double distance,out int end)
                {
                    int k=direction<0?edge:(edge+1)%n;
                    var prev=point;
                    for(int i=0;i<n;i++)
                    {
                        double length=(ring[k]-prev).Length;
                        if(length>distance+1)
                        {
                            end=k;
                            return CityPoint.Lerp(prev,ring[k],distance/length);
                        }
                        distance=Math.Max(0,distance-length);
                        prev=ring[k];k=(k+n+direction)%n;
                    }
                    end=-1;
                    return point;
                }

                foreach(double reach in new[]{9d,17,28,44,62,85,110})
                {
                    var a=Walk(-1,reach,out int left);
                    var b=Walk(1,reach,out int right);
                    if(left<0 || right<0 || left==right || !Dry(a) || !Dry(b))continue;
                    var u=(b-a).Normalized;
                    var normal=u.Perp*Math.Sign(initial);
                    // Test a chord first. Around a longer tributary use a
                    // smooth inward cove with the original tangents at its
                    // ends. Every proposed road has two dry shoulders.
                    for(double offset=0;offset<=Math.Min(56,reach*.80);offset+=3)
                    {
                        int parts=offset==0?1:Math.Clamp((int)Math.Ceiling(reach*.33),6,22);
                        var arc=new List<CityPoint>(parts+1){a};
                        bool ok=true;
                        for(int j=1;j<=parts;j++)
                        {
                            double t=(double)j/parts;
                            double wave=Math.Sin(Math.PI*t);
                            var q=CityPoint.Lerp(a,b,t)+normal*(wave*wave*offset);
                            var p=arc[arc.Count-1];
                            if((q-p).Length<.27 || !Clear(p,q)){ok=false;break;}
                            for(int k=right;k!=left;k=(k+1)%n)
                                if(CityGeometry.Intersect(p,q,ring[k],ring[(k+1)%n],out _,out _)){ok=false;break;}
                            if(!ok)break;
                            arc.Add(q);
                        }
                        if(!ok)continue;
                        for(int k=right;;k=(k+1)%n)
                        {
                            arc.Add(ring[k]);
                            if(k==left)break;
                        }
                        double ratio=CityGeometry.SignedArea(arc)/initial;
                        if(ratio<.88 || ratio>1.001 || !CityGeometry.Contains(arc,centre))continue;
                        return arc;
                    }
                }
                return null;
            }
        }
    }
}
