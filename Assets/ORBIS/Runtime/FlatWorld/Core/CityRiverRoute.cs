using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // Plan the centreline before inserting roads, assigning frontage or
    // measuring walls. All consumers (including walkers) get the same deck.
    public static class CityRiverRoute
    {
        readonly struct Channel
        {
            public readonly double In, Out;
            public Channel(double enter,double leave){In=enter;Out=leave;}
        }

        // Ground must distinguish a channel from a neighbouring district or
        // the open sea. Search only around crossings of the original route.
        // A paid route can additionally restrict the new deck to its permit.
        public static List<CityPoint> Fit(IReadOnlyList<CityPoint> raw, ICityGroundLimits ground,
            double half, double search=46, Func<CityPoint,bool> permit=null,
            Func<CityPoint,CityPoint,double,bool> blocked=null)
        {
            if(ground==null || raw.Count<2)return null;
            var s=new double[raw.Count];
            List<Channel> bends=null;
            bool Wet(CityPoint p)=>ground.IsWater(p.X,p.Y);
            bool Forbidden(CityPoint p)=>ground.StopRoad(p.X,p.Y) || ground.IsSteep(p.X,p.Y);
            bool wet=Wet(raw[0]);
            double start=-1;
            for(int i=1;i<raw.Count;i++)
            {
                var a=raw[i-1];var b=raw[i];
                double len=CityPoint.Distance(a,b);
                s[i]=s[i-1]+len;
                int samples=Math.Max(1,(int)Math.Ceiling(len/1.2));
                for(int j=1;j<=samples;j++)
                {
                    double t=(double)j/samples;
                    bool hit=Wet(CityPoint.Lerp(a,b,t));
                    if(hit==wet)continue;
                    double lo=t-1d/samples,hi=t;
                    for(int k=0;k<8;k++)
                    {
                        double mid=(lo+hi)*.5;
                        if(Wet(CityPoint.Lerp(a,b,mid))==wet)lo=mid;else hi=mid;
                    }
                    double at=s[i-1]+len*(lo+hi)*.5;
                    if(hit)start=at;
                    else if(start>=0 && at-start>.75)(bends??=new List<Channel>()).Add(new Channel(start,at));
                    wet=hit;
                }
            }
            if(bends==null)return null;
            double total=s[s.Length-1];
            CityPoint At(double t)
            {
                int i=Array.BinarySearch(s,t);
                if(i>=0)return raw[i];
                i=~i;
                if(i<=0)return raw[0];
                if(i==s.Length)return raw[i-1];
                return CityPoint.Lerp(raw[i-1],raw[i],(t-s[i-1])/(s[i]-s[i-1]));
            }
            // Estimate the normal at each bank separately. A disk sample
            // suppresses stair steps from the four-metre ground survey.
            CityPoint Normal(CityPoint bank,double radius)
            {
                CityPoint n=default;
                for(int i=0;i<32;i++)
                {
                    var d=CityPoint.FromAngle((i+.5)*Math.PI/16);
                    if(Wet(bank+d*radius))n+=d;
                    if(Wet(bank+d*(radius*.55)))n+=d;
                }
                return n.Normalized;
            }
            bool Dry(CityPoint a,CityPoint b)
            {
                if(blocked!=null && blocked(a,b,half))return false;
                var across=(b-a).Normalized.Perp*half;
                int n=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/1.5));
                for(int j=0;j<=n;j++)
                {
                    var p=CityPoint.Lerp(a,b,(double)j/n);
                    if(Wet(p) || Forbidden(p) || Wet(p+across) || Wet(p-across) ||
                        Forbidden(p+across) || Forbidden(p-across))return false;
                }
                return true;
            }

            var output=new List<CityPoint>(raw.Count+12);
            void Push(CityPoint p)
            {
                if(output.Count==0 || CityPoint.Distance(output[output.Count-1],p)>.11)output.Add(p);
            }
            double written=-1;
            void Original(double until)
            {
                for(int i=0;i<s.Length;i++)
                    if(s[i]>written && s[i]<=until)Push(raw[i]);
            }
            for(int k=0;k<bends.Count;k++)
            {
                var channel=bends[k];
                var first=At(channel.In);var last=At(channel.Out);
                var centre=(first+last)*.5;
                double wetLength=channel.Out-channel.In;
                double bankRun=Math.Min(65,Math.Max(36,wetLength*.88+half*3));
                double from=Math.Max(channel.In-bankRun,k>0?(channel.In+bends[k-1].Out)*.5:0);
                double to=Math.Min(channel.Out+bankRun,k+1<bends.Count?(channel.Out+bends[k+1].In)*.5:total);
                if(from>channel.In-4 || to<channel.Out+4 || !Wet(centre) || Forbidden(centre))continue;
                var a=At(from);var b=At(to);
                var incident=(last-first).Normalized;
                double radius=Math.Clamp(wetLength*.39,1.3,9);
                var normal=(Normal(first,radius)-Normal(last,radius)).Normalized;
                if(CityPoint.Dot(normal,incident)<.08)continue;
                var tangent=normal.Perp;
                double room=Math.Min(search,.75*Math.Min(channel.In-from,to-channel.Out));
                double best=double.MaxValue;
                CityPoint deckA=default,deckB=default;
                // Measure the actual bank on a ray starting inside the
                // channel. A dry median must not be swallowed by one span.
                double Ray(CityPoint o,CityPoint d)
                {
                    if(!Wet(o))return -1;
                    double max=Math.Min(405,wetLength+12);
                    for(double v=.8;v<=max;v+=.8)
                    {
                        var x=o+d*v;
                        if(Forbidden(x))return -1;
                        if(Wet(x))
                        {
                            if(permit!=null && !permit(x))return -1;
                            continue;
                        }
                        double lo=v-.8,hi=v;
                        for(int j=0;j<7;j++)
                        {
                            double t=(lo+hi)*.5;
                            if(Wet(o+d*t))lo=t;else hi=t;
                        }
                        return (lo+hi)*.5;
                    }
                    return -1;
                }
                void Try(double slide,double turn)
                {
                    var mid=centre+tangent*slide;
                    if(!Wet(mid) || Forbidden(mid) || permit!=null && !permit(mid))return;
                    var dir=normal.Rotate(turn);
                    if(CityPoint.Dot(dir,incident)<.055)return;
                    double l=Ray(mid,dir*(-1)),r=Ray(mid,dir);
                    if(l<0 || r<0 || l+r>wetLength+.35 || l+r<.75)return;
                    double skew=0,L=l,R=r;
                    for(int side=-1;side<=1;side+=2)
                    {
                        var edge=mid+dir.Perp*(side*half);
                        double left=Ray(edge,dir*(-1)),right=Ray(edge,dir);
                        if(left<0 || right<0)return;
                        skew=Math.Max(skew,Math.Max(Math.Abs(left-l),Math.Abs(right-r)));
                        L=Math.Max(L,left);R=Math.Max(R,right);
                    }
                    if(skew>Math.Max(1.1,half*.69))return;
                    double apron=Math.Min(8,Math.Max(3.4,half*1.09));
                    var enter=mid-dir*(L+apron);
                    var exit=mid+dir*(R+apron);
                    var before=enter-a;var after=b-exit;
                    if(before.Length<.5 || after.Length<.5 || CityPoint.Dot(before.Normalized,dir)<.10 ||
                       CityPoint.Dot(after.Normalized,dir)<.10)return;
                    double detour=before.Length+after.Length+CityPoint.Distance(enter,exit);
                    if(detour>(to-from)*1.32+4)return;
                    double score=l+r+skew*3.5+.052*detour+.036*Math.Abs(slide)+.3*Math.Abs(turn);
                    if(score>=best || blocked!=null && blocked(enter,exit,half))return;
                    if(!Dry(a,enter) || !Dry(exit,b))return;
                    // Both abutments must be dry out to the shoulders.
                    for(int side=-1;side<=1;side++)
                    {
                        var edge=dir.Perp*(half*side);
                        var p=enter+edge;var q=exit+edge;
                        if(Wet(p) || Wet(q) || Forbidden(p) || Forbidden(q))return;
                    }
                    best=score;deckA=enter;deckB=exit;
                }
                // Try the original channel centre first; relocate only for
                // a real saving, or when an abutment has failed the survey.
                for(int shift=0;shift<=8;shift++)
                {
                    double slide=room*shift/8;
                    for(int sign=1;sign>=-1;sign-=2)
                    {
                        if(sign==-1 && shift==0)continue;
                        Try(slide*sign,0);
                        Try(slide*sign,.112);Try(slide*sign,-.112);
                    }
                }
                if(best==double.MaxValue)continue;
                var axis=(deckB-deckA).Normalized;
                // Fillet the dry approaches, retaining a straight tangent
                // through both abutments and the entire wet span.
                void Turn(CityPoint approach,CityPoint end,CityPoint dir,bool reverse)
                {
                    int at=output.Count;
                    var leg=(end-approach);
                    double h=Math.Min(8,leg.Length*.3);
                    var ctrl=end-dir*h;
                    var begin=CityPoint.Lerp(approach,ctrl,.62);
                    if(h<1 || CityPoint.Dot(leg.Normalized,dir)>.995 ||
                        !Dry(approach,begin) || !Dry(begin,ctrl) || !Dry(ctrl,end))
                    {
                        Push(approach);Push(end);
                    }
                    else
                    {
                        Push(approach);Push(begin);
                        for(int m=1;m<=4;m++)
                        {
                            double t=m*.25;
                            Push(CityPoint.Lerp(CityPoint.Lerp(begin,ctrl,t),CityPoint.Lerp(ctrl,end,t),t));
                        }
                    }
                    if(reverse)output.Reverse(at,output.Count-at);
                }
                Original(from);
                Turn(a,deckA,axis,false);
                Turn(b,deckB,axis*(-1),true);
                written=to;
            }
            if(written<0)return null;
            Original(total);
            return output;
        }
    }
}
