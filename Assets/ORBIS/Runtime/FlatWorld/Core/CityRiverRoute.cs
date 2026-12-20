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

        // The founding lattice may call a short offshore tail dry. When
        // the detailed survey shows open sea under its last point, retreat
        // along that same preliminary bearing to a dry, full-width head.
        // No graph, frontage or bridge is laid until this retry is over.
        internal static void TrimTidalEnd(List<CityPoint> raw,ICityGroundLimits founding)
        {
            if(raw.Count<2 || founding is not ICityRoadSurvey survey ||
               survey.StreetGround is not ICityCoastalGround coast || coast==founding)return;
            var tip=raw[raw.Count-1];
            if(!coast.IsSea(tip.X,tip.Y))return;
            var future=new CityStreetGraph{Survey=coast,Water=coast.IsWater};
            for(int i=raw.Count-1;i>=1;i--)
            {
                var a=raw[i-1];var b=raw[i];
                int n=(int)Math.Ceiling((b-a).Length);
                for(int j=n-1;j>0;j--)
                {
                    var p=CityPoint.Lerp(a,b,(double)j/n);
                    if(coast.IsWater(p.X,p.Y) || coast.StopRoad(p.X,p.Y) || founding.StopRoad(p.X,p.Y) ||
                       !CityAvenueConnections.DryHead(future,a,p,StreetClass.Trunk))continue;
                    raw[i]=p;
                    raw.RemoveRange(i+1,raw.Count-i-1);
                    return;
                }
            }
            raw.RemoveRange(1,raw.Count-1);
        }

        // A founding road clipped by the open sea can end at the very
        // last dry sample. A round approach cannot reach that point with
        // both shoulders dry. Only this provisional tip may retreat, never
        // the terminal of a funded road or a through street. Reserve enough
        // for the eventual ring road on the more precise industrial survey.
        internal static List<CityPoint> FitClippedTrunk(List<CityPoint> raw,ICityGroundLimits founding)
        {
            if(raw.Count<3 || founding is not ICityRoadSurvey survey || survey.StreetGround==null)return null;
            var shore=survey.StreetGround;
            int last=raw.Count-1;
            var back=raw[last-1]-raw[last];
            // Straight crossings are already measured by CityBridgeSurvey.
            // Replan only a bend with a control point stranded in the river.
            bool submerged=false;
            for(int i=1;i<last;i++)
                if(shore.IsWater(raw[i].X,raw[i].Y)){submerged=true;break;}
            if(!submerged)return null;
            var future=new CityStreetGraph{Survey=shore,Water=shore.IsWater};
            double half=future.PavedHalfWidth(StreetClass.Expressway);
            if(back.Length<2*half)return null;
            var shorter=new List<CityPoint>(raw);
            shorter[last]+=back.Normalized*half;
            var fit=Fit(shorter,shore,half);
            if(fit==null)return null;
            int crossings=0;
            for(int i=1;i<fit.Count;i++)
            {
                var a=fit[i-1];var b=fit[i];
                if(shore.IsWater(a.X,a.Y) || shore.IsWater(b.X,b.Y))return null;
                bool wet=false;
                int n=Math.Max(1,(int)Math.Ceiling((b-a).Length));
                for(int j=0;j<=n;j++)
                {
                    var p=CityPoint.Lerp(a,b,(double)j/n);
                    if(founding.StopRoad(p.X,p.Y) || shore.StopRoad(p.X,p.Y))return null;
                    wet|=shore.IsWater(p.X,p.Y);
                }
                if(!wet)continue;
                if(!CityBridgeSurvey.CanCross(future,a,b,StreetClass.Expressway,5))return null;
                crossings++;
            }
            return crossings>0?fit:null;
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
                double bankRun=Math.Min(96,Math.Max(56,wetLength*.88+half*4));
                double from=Math.Max(channel.In-bankRun,k>0?(channel.In+bends[k-1].Out)*.5:0);
                double to=Math.Min(channel.Out+bankRun,k+1<bends.Count?(channel.Out+bends[k+1].In)*.5:total);
                if(from>channel.In-4 || to<channel.Out+4 || !Wet(centre) || Forbidden(centre))continue;
                var a=At(from);var b=At(to);
                double room=Math.Min(search,.75*Math.Min(channel.In-from,to-channel.Out));
                double Cost(CityBridgeAlignment.Span candidate)
                {
                    double run=(candidate.A-a).Length+(b-candidate.B).Length+(candidate.B-candidate.A).Length;
                    if(run>(to-from)*1.32+4 || blocked!=null && blocked(candidate.A,candidate.B,half))
                        return double.PositiveInfinity;
                    if(CityBridgeAlignment.Approach(candidate.A,candidate.Axis*(-1),a,half,Dry)==null ||
                       CityBridgeAlignment.Approach(candidate.B,candidate.Axis,b,half,Dry)==null)
                        return double.PositiveInfinity;
                    return run*.052;
                }
                if(!CityBridgeAlignment.FindOrthogonalSpan(ground,first,last,half,out var span,room,Cost,permit))continue;
                var incoming=CityBridgeAlignment.Approach(span.A,span.Axis*(-1),a,half,Dry);
                var outgoing=CityBridgeAlignment.Approach(span.B,span.Axis,b,half,Dry);
                Original(from);
                for(int i=incoming.Length-1;i>=0;i--)Push(incoming[i]);
                foreach(var p in outgoing)Push(p);
                written=to;
            }
            if(written<0)return null;
            Original(total);
            return output;
        }
    }
}
