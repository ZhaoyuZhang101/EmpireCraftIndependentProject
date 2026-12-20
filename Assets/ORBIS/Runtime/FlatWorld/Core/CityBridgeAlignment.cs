using System;

namespace Orbis.Flat
{
    // A sight line only locates the water. The two banks and both edges of
    // the finished carriageway determine the actual axis and abutments.
    public static class CityBridgeAlignment
    {
        // For two shoulders separated by 2h, an along-deck displacement
        // of 2h tan(24°) gives the shallowest permitted 66° bank crossing.
        // Rounding the multiplier up to .9 admits a 65.77° crossing.
        internal static readonly double MaximumBankSkew=2*Math.Tan(24*Math.PI/180);

        public readonly struct Span
        {
            public readonly CityPoint First,Last,A,B;
            public CityPoint Axis=>(B-A).Normalized;
            internal Span(CityPoint first,CityPoint last,CityPoint a,CityPoint b)
            { First=first; Last=last; A=a; B=b; }
        }

        // Unsurveyed historical scenarios use the same planning field as
        // CityGrowth. Its blocked bit includes water as well as dry slopes.
        sealed class FieldLimits : ICityGroundLimits
        {
            readonly CityStreetGraph graph;
            internal FieldLimits(CityStreetGraph g){graph=g;}
            public bool IsWater(double x,double y)=>graph.Water(x,y);
            public bool IsSteep(double x,double y)=>graph.Blocked(x,y) && !graph.Water(x,y);
            public bool StopRoad(double x,double y)=>IsSteep(x,y);
        }
        internal static ICityGroundLimits Ground(CityStreetGraph graph)=>graph.Survey??new FieldLimits(graph);

        // price can veto a candidate by returning infinity. Route permits,
        // dry turning room and municipal limits are checked before accepting
        // the optimum. Never mutate the road graph during the search.
        public static bool FindOrthogonalSpan(ICityGroundLimits ground,CityPoint first,CityPoint last,
            double half,out Span result,double search=32,Func<Span,double> price=null,
            Func<CityPoint,bool> permit=null,bool allowSea=false)
        {
            result=default;
            if(ground==null || half<=0)return false;
            double length=(last-first).Length;
            var centre=(first+last)*.5;
            var coast=allowSea?ground as ICityCoastalGround:null;
            bool Wet(CityPoint p)=>ground.IsWater(p.X,p.Y);
            bool Forbidden(CityPoint p)=>ground.IsSteep(p.X,p.Y) ||
                ground.StopRoad(p.X,p.Y) && !(coast?.IsSea(p.X,p.Y)??false);
            if(length<.75 || !Wet(centre) || Forbidden(centre))return false;
            var incident=(last-first).Normalized;
            // Re-find the shore when the search ray sampled every 3 metres.
            // Starting at a dry island must not silently merge two channels.
            double Ray(CityPoint origin,CityPoint axis)
            {
                if(!Wet(origin) || Forbidden(origin) || permit!=null && !permit(origin))return -1;
                double limit=Math.Min(405,length+12);
                for(double v=.8;v<=limit;v+=.8)
                {
                    var p=origin+axis*v;
                    if(Forbidden(p))return -1;
                    if(Wet(p))
                    {
                        if(permit!=null && !permit(p))return -1;
                        continue;
                    }
                    double lo=v-.8,hi=v;
                    for(int i=0;i<9;i++)
                    {
                        double mid=(lo+hi)*.5;
                        if(Wet(origin+axis*mid))lo=mid;else hi=mid;
                    }
                    return (lo+hi)*.5;
                }
                return -1;
            }
            double left=Ray(centre,incident*(-1)),right=Ray(centre,incident);
            if(left<=0 || right<=0 || Math.Abs(left+right-length)>6.1)return false;
            double radius=Math.Clamp((left+right)*.39,1.3,10);
            CityPoint Normal(CityPoint bank)
            {
                CityPoint sum=default;
                for(int i=0;i<32;i++)
                {
                    var d=CityPoint.FromAngle((i+.5)*Math.PI/16);
                    if(Wet(bank+d*radius))sum+=d;
                    if(Wet(bank+d*(radius*.55)))sum+=d;
                }
                return sum.Normalized;
            }
            var normal=(Normal(centre-incident*left)-Normal(centre+incident*right)).Normalized;
            if(CityPoint.Dot(normal,incident)<.08)return false;
            double best=double.PositiveInfinity;
            var winner=default(Span);
            void Try(double slide,double turn)
            {
                var mid=centre+normal.Perp*slide;
                var dir=normal.Rotate(turn);
                if(CityPoint.Dot(dir,incident)<.055)return;
                double l=Ray(mid,dir*(-1)),r=Ray(mid,dir);
                if(l<=0 || r<=0 || l+r>left+right+.35 || l+r<.75)return;
                double skew=0,L=l,R=r,west=0,east=0;
                for(int side=-1;side<=1;side+=2)
                {
                    var edge=mid+dir.Perp*(side*half);
                    double a=Ray(edge,dir*(-1)),b=Ray(edge,dir);
                    if(a<=0 || b<=0)return;
                    if(side<0){west=a;east=b;}
                    else if(Math.Max(Math.Abs(a-west),Math.Abs(b-east))>MaximumBankSkew*half)return;
                    skew=Math.Max(skew,Math.Max(Math.Abs(a-l),Math.Abs(b-r)));
                    L=Math.Max(L,a);R=Math.Max(R,b);
                }
                if(skew>Math.Max(1.1,half*.69))return;
                double score=l+r+skew*3.5+.036*Math.Abs(slide)+.3*Math.Abs(turn);
                if(score>=best)return;
                var span=new Span(mid-dir*l,mid+dir*r,mid-dir*(L+6.02),mid+dir*(R+6.02));
                for(int side=-1;side<=1;side++)
                {
                    var shoulder=dir.Perp*(side*half);
                    var p=span.A+shoulder;var q=span.B+shoulder;
                    if(Wet(p) || Wet(q) || Forbidden(p) || Forbidden(q))return;
                }
                if(price!=null)score+=price(span);
                if(!(score<best))return;
                best=score;winner=span;
            }
            for(int shift=0;shift<=(search>0?8:0);shift++)
            for(int sign=1;sign>=-1;sign-=2)
            {
                if(sign<0 && shift==0)continue;
                double slide=search*shift*sign/8;
                Try(slide,0);
                Try(slide,.112);Try(slide,-.112);
            }
            result=winner;
            return best<double.PositiveInfinity;
        }

        internal static double Radius(CityPoint a,CityPoint b,CityPoint c)
        {
            var p=b-a;var q=c-b;
            double cross=Math.Abs(CityPoint.Cross(p,q));
            return cross<1e-9?double.PositiveInfinity:p.Length*q.Length*(c-a).Length/(2*cross);
        }

        // Trace a circular lead from the abutment, with its exact tangent
        // parallel to the deck. Reject the whole curve if even one chord
        // would hit a driveway, protected lot, slope or channel.
        internal static CityPoint[] Approach(CityPoint start,CityPoint dir,CityPoint end,double half,
            Func<CityPoint,CityPoint,bool> dry)
        {
            var v=end-start;
            double depth=CityPoint.Dot(v,dir),side=CityPoint.Cross(dir,v);
            if(depth<.5)return null;
            if(Math.Abs(side)<.05)return dry(start,end)?new[]{start,end}:null;
            double r=CityPoint.Dot(v,v)/(2*side);
            if(Math.Abs(r)<Math.Max(24,half*2.5))return null;
            double turn=2*Math.Atan2(side,depth);
            int n=Math.Clamp((int)Math.Ceiling(Math.Abs(turn)/.34),4,6);
            if(Math.Abs(turn)/n>=24*Math.PI/180)return null;
            var points=new CityPoint[n+1];points[0]=start;
            for(int i=1;i<=n;i++)
            {
                double a=turn*i/n;
                points[i]=i==n?end:start+dir*(r*Math.Sin(a))+dir.Perp*(r*(1-Math.Cos(a)));
                if((points[i]-points[i-1]).Length<.25 || !dry(points[i-1],points[i]))return null;
            }
            return points;
        }
    }
}
