using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    // The last few metres of a scheduled market visit. Use the surveyed street
    // through an actual outer gate and keep the entire axle inside its throat.
    // A short alley can admit a runner even when a cart will not fit.
    internal readonly struct CityWatchApproach
    {
        const double AxlePitch=6.39;
        const double SecondsPerHour=FlatSolarClock.SecondsPerDayAtNormalSpeed/24d;
        public readonly CityPoint Origin,Out;
        public readonly double Inner,Outer,Park;
        public readonly int Carts;
        public bool Available => Outer>0;
        // A refitted threshold often meets its old road a few metres beyond
        // the wall. Keep the axle straight in the doorway, then drive a
        // tangent arc onto the original arm, using metres along the route.
        readonly struct Elbow
        {
            public readonly double Begin,Length;
            readonly double radius;
            readonly CityPoint onward;
            public Elbow(double corner,CityPoint dir,CityPoint next,double tangent)
            {
                double angle=Math.Atan2(CityPoint.Cross(dir,next),CityPoint.Dot(dir,next));
                radius=tangent/Math.Tan(angle*.5);
                Begin=corner-tangent; Length=angle*radius; onward=next;
            }
            public CityPoint At(CityPoint dir,double distance)
            {
                if(Length<=0 || distance<=Begin)return dir*distance;
                double a=Math.Min(Length,distance-Begin)/radius;
                return dir*(Begin+radius*Math.Sin(a))+dir.Perp*(radius*(1-Math.Cos(a)))+
                    onward*Math.Max(0,distance-Begin-Length);
            }
        }
        readonly Elbow inbound,outbound;
        bool Turning=>inbound.Length>0 || outbound.Length>0;
        public CityPoint Point(double station)=>Origin+(station<0 ?
            inbound.At(Out*(-1),-station):outbound.At(Out,station));
        public CityPoint Facing(double station)=>Turning ?
            (Point(station+.51)-Point(station-.51)).Normalized:Out;

        internal CityWatchApproach(CityPoint origin,CityPoint along,double inner,double outer,double stop)
            :this(origin,along,inner,outer,stop,default,default) {}

        CityWatchApproach(CityPoint origin,CityPoint along,double inner,double outer,double stop,
            Elbow enter,Elbow leave)
        {
            inbound=enter;outbound=leave;
            Origin=origin; Out=along; Inner=inner; Outer=outer;
            Park=stop+3.41;
            Carts=Math.Max(0,Math.Min(3,1+(int)Math.Floor((outer-2.02-Park)/AxlePitch)));
        }

        // Two nearby gates can share a junction. Stop the new survey short
        // of a lane already in use, before assigning drivers or starting a
        // trip. A waiting cart needs space for its wheels and a full turn.
        internal CityWatchApproach BeforeJunction(CityWatchApproach reserved)
        {
            if(!Available || !reserved.Available)return this;
            var centre=Origin;
            double gap=(Carts>0 ? 2.25 : .55)+(reserved.Carts>0 ? 2.25 : .55);
            if(CityPoint.Distance(centre,reserved.Origin)>
                Math.Max(Inner,Outer)+Math.Max(reserved.Inner,reserved.Outer)+gap)return this;
            var a=reserved.Point(-reserved.Inner);
            var b=reserved.Point(reserved.Outer);
            if(Turning || reserved.Turning)
            {
                var current=this;
                // An arc can leave and then approach the same reserved
                // street again. Walk its chords up to the first conflict.
                bool Touches(CityPoint u,CityPoint v)
                {
                    var left=a;
                    for(double d=-reserved.Inner;d<reserved.Outer;d+=1.38)
                    {
                        var right=reserved.Point(Math.Min(d+1.38,reserved.Outer));
                        if(CityGeometry.Intersect(u,v,left,right,out _,out _) ||
                            CityGeometry.SegmentDistance(u,left,right,out _)<gap ||
                            CityGeometry.SegmentDistance(v,left,right,out _)<gap ||
                            CityGeometry.SegmentDistance(left,u,v,out _)<gap ||
                            CityGeometry.SegmentDistance(right,u,v,out _)<gap)return true;
                        left=right;
                    }
                    return false;
                }
                double Free(double limit,int sign)
                {
                    var from=centre;
                    for(int n=1;n*1.38<=limit+.001;n++)
                    {
                        var to=current.Point(sign*n*1.38);
                        if(Touches(from,to))return (n-1)*1.38;
                        from=to;
                    }
                    return limit;
                }
                double enter=Free(Inner,-1),leave=Free(Outer,1);
                if(enter==Inner && leave==Outer)return this;
                return enter<5.4 || leave<Math.Max(5.4,Park-2.84) ? default :
                    new CityWatchApproach(centre,Out,enter,leave,Park-3.41,inbound,outbound);
            }
            if(CityGeometry.SegmentDistance(centre,a,b,out _)<gap)return default;
            // Keep the same 1.38 m stations used by the street survey below.
            double ClearRun(CityPoint axis,double limit)
            {
                int lo=0,hi=(int)Math.Ceiling(limit/1.38);
                while(lo<hi)
                {
                    int mid=(lo+hi+1)/2;
                    var end=centre+axis*Math.Min(limit,mid*1.38);
                    if(CityGeometry.Intersect(centre,end,a,b,out _,out _) ||
                        CityGeometry.SegmentDistance(end,a,b,out _)<gap ||
                        CityGeometry.SegmentDistance(a,centre,end,out _)<gap ||
                        CityGeometry.SegmentDistance(b,centre,end,out _)<gap)hi=mid-1;
                    else lo=mid;
                }
                return Math.Min(limit,lo*1.38);
            }
            double inner=ClearRun(Out*(-1),Inner),outer=ClearRun(Out,Outer);
            if(inner==Inner && outer==Outer)return this;
            double stop=Park-3.41;
            return inner<5.4 || outer<Math.Max(5.4,stop+.57) ? default :
                new CityWatchApproach(centre,Out,inner,outer,stop);
        }

        internal static CityWatchApproach Measure(CityGrowth city,CityLayout layout,CityParcelIndex parcels,
            List<CityStreetWallPlan> rings,CityStreetWallPlan.Portal gate,double apron)
        {
            if(parcels==null || gate.Width<3.55)return default;
            var graph=city.Graph;
            var terrain=city.Site.Terrain;
            var centre=gate.Centre;
            var half=gate.Along*(gate.Width*.5);
            double best=0;
            CityWatchApproach lane=default;

            bool Dry(CityPoint p)=>terrain==null || !terrain.IsSteep(p.X,p.Y) && !terrain.IsWater(p.X,p.Y);

            double Trace(CityPoint origin,CityPoint dir,double maximum,Elbow turn=default)
            {
                var previous=origin;
                double length=0;
                int parts=turn.Length>0 ? 4:1;
                for(int n=1;n*1.38/parts<=maximum;++n)
                {
                    var p=origin+turn.At(dir,n*1.38/parts);
                    var side=turn.Length>0 ? (p-previous).Normalized.Perp:dir.Perp;
                    if(!graph.InPaving(p,-.81) || !Dry(p) || !Dry(p+side) || !Dry(p-side) ||
                        layout.BridgeHeight(p)>.08 || parcels.Blocked(previous,p,1.11))break;
                    if(turn.Length>0)
                    {
                        bool hit=false;
                        foreach(var ring in rings)
                            if(ring.Blocks(previous,p,ring.Rank==0?0:15,null)){hit=true;break;}
                        if(hit)break;
                    }
                    if(n%parts==0)length=n*1.38/parts;
                    previous=p;
                }
                return length;
            }

            // Extend only a refitted line, and only along its own incident
            // roads. A straight continuation remains the first choice.
            (double span,Elbow turn) Reach(CityPoint origin,CityPoint dir,double maximum,int node,int stem)
            {
                double bestRun=Trace(origin,dir,maximum);
                Elbow turn=default;
                if(node<0 || bestRun+1.38>maximum)return (bestRun,turn);
                var corner=graph.P(node);
                double run=CityPoint.Distance(corner,origin);
                if(run<1.8 || run>=maximum)return (bestRun,turn);
                foreach(int k in graph.Nodes[node].Edges)
                {
                    var arm=graph.Edges[k];
                    if(k==stem || !arm.Alive || arm.Bridge || arm.Class>=StreetClass.Expressway)continue;
                    var v=graph.P(arm.A==node?arm.B:arm.A)-corner;
                    var next=v.Normalized;
                    double cos=CityPoint.Dot(dir,next);
                    if(cos<.15 || cos>.999995)continue;
                    double slope=Math.Sqrt((1-cos)/(1+cos));
                    double tangent=Math.Min(Math.Min(run-1.52,v.Length*.55),6*slope);
                    if(tangent<Math.Max(.08,1.55*slope))continue;
                    var bent=new Elbow(run,dir,next,tangent);
                    double length=Trace(origin,dir,maximum,bent);
                    if(length>bestRun){turn=bent;bestRun=length;}
                }
                return (bestRun,turn);
            }

            void Survey(CityPoint origin,CityPoint dir,double priority,StreetEdge e=null)
            {
                double cosine=CityPoint.Dot(dir,gate.Outside);
                if(cosine<.52 || !Dry(origin) || !graph.InPaving(origin,-.81))return;
                double shift=CityPoint.Dot(origin-centre,gate.Along);
                double slope=CityPoint.Dot(dir,gate.Along)/cosine;
                double side=Math.Max(Math.Abs(shift+slope*apron),Math.Abs(shift-slope*3.99));
                if(side>gate.Width*.5-1.44)return;
                int i=-1,o=-1;
                if(e!=null && cosine>.999999 && graph.HasGateBend(e.Id))
                {
                    i=e.A;o=e.B;
                    if(CityPoint.Dot(graph.PA(e)-origin,dir)>0)(i,o)=(o,i);
                }
                var (inner,enter)=Reach(origin,dir*(-1),19.9,i,e?.Id??-1);
                if(inner<5.4)return;
                double stop=apron/cosine;
                var (outer,leave)=Reach(origin,dir,Math.Min(42,stop+22.9),o,e?.Id??-1);
                if(outer<Math.Max(5.4,stop+.57))return;
                var a=origin-dir*(enter.Length>0 ? 0:inner);
                var b=origin+dir*(leave.Length>0 ? 0:outer);
                foreach(var ring in rings)
                    if(ring.Blocks(a,b,ring.Rank==0?0:15,null))return;
                var candidate=new CityWatchApproach(origin,dir,inner,outer,stop,enter,leave);
                double score=priority+candidate.Carts*7+inner*.12+outer*.11-side*.22;
                if(score<=best)return;
                lane=candidate; best=score;
            }

            foreach(int id in graph.EdgesNear(centre-half,centre+half,1.4))
            {
                var e=graph.Edges[id];
                if(!e.Alive || e.Bridge || e.Class==StreetClass.Rail)continue;
                var a=graph.PA(e); var b=graph.PB(e);
                if(!CityGeometry.Intersect(a,b,centre-half,centre+half,out double t,out _))continue;
                var dir=(b-a).Normalized;
                if(CityPoint.Dot(dir,gate.Outside)<0)dir=dir*(-1);
                var origin=CityPoint.Lerp(a,b,t);
                Survey(origin,dir,1.24,e);
                if(CityPoint.Dot(dir,gate.Outside)<.98)Survey(origin,gate.Outside,.23);
            }
            Survey(centre,gate.Outside,0);
            return lane;
        }

        // The gate controls elapsed trip time, never identity. Freeze the
        // line outside the approach. A traveller already committed to the
        // deck keeps moving until the far end is clear.
        internal struct VisitClock
        {
            double lastHour,phase,turnStart,turnFrom;
            internal double WheelStation=>turnStart>0 ? 2*turnFrom-Last.Distance : Last.Distance;
            bool known;
            internal VisitStep Last {get;private set;}
            internal VisitStep Advance(CityWatchApproach lane,double hour,int slot,bool pass)
            {
                bool fresh=!known || hour<lastHour || hour-lastHour>.75 || (lastHour<14)!=(hour<14);
                bool evening=hour>=14;
                double bell=evening ? 19 : 10;
                if(fresh)turnStart=0;
                // A stopped queue may outlast the opening. Reserve enough
                // time to clear the sill before the bell. If the gate opens
                // too late, turn on the apron and retrace the measured road.
                double speed=evening ? 3.31 : 3.91;
                double remaining=(bell-lastHour)*SecondsPerHour*speed-(evening?1.72:3.19);
                // Short alleys may end before the second waiting place.
                // A companion off the surveyed road cannot enter against
                // a departing queue after the last safe admission.
                if(!fresh && !Last.Visible && remaining<lane.Outer-(evening?.48:2))
                {
                    lastHour=hour;
                    return default;
                }
                if(!fresh && turnStart==0 && Last.Visible && Last.Distance>=lane.Park-.001 &&
                    remaining<Last.Distance)
                {
                    turnStart=lastHour;
                    turnFrom=Last.Distance;
                }
                if(turnStart>0)
                {
                    lastHour=hour;
                    double seconds=(hour-turnStart)*SecondsPerHour;
                    double pivot=evening ? .48 : 1.26;
                    double at=turnFrom+Math.Max(0,seconds-pivot)*speed;
                    return Last=at>lane.Outer-(evening?.48:2) ? default :
                        new VisitStep(at,evening,seconds<pivot,Math.Min(1,seconds/pivot));
                }
                if(hour>=bell && (fresh || !Last.Visible))
                {
                    known=false;
                    return Last=default;
                }
                double next=fresh ? hour : phase+hour-lastHour;
                // Carts keep rolling to their own inspection bay before
                // dawn. The last family member is at the front of the line,
                // so all three pause together with their original spacing.
                double hold=hour<14 ? 6.07+slot*.143 :
                    18.96-(lane.Inner-.62+lane.Park+4.8)/(SecondsPerHour*3.31);
                bool waiting=false;
                if(!pass && next>=hold)
                {
                    if(fresh || phase<=hold) {next=hold;waiting=true;}
                    else if(!Last.Visible || Last.Distance>=lane.Park-.001)
                    {
                        // Never pull back a traveller already past the gate.
                        next=phase;
                        waiting=true;
                    }
                }
                known=true;
                lastHour=hour;
                phase=next;
                var step=lane.Visit(phase,slot,true,6);
                Last=waiting && step.Visible ? new VisitStep(step.Distance,step.Returning,true) : step;
                return Last;
            }

            internal bool Committed(CityWatchApproach lane,double hour) =>
                Last.Visible && !Last.Waiting && hour>=lastHour && hour-lastHour<.5 &&
                (Last.Returning ? hour<19 : hour<=10) &&
                Last.Distance<lane.Park-.001 && Last.Distance>(Last.Returning?-1.72:-3.19);
        }

        internal readonly struct VisitStep
        {
            public readonly bool Visible,Returning,Waiting;
            public readonly double Distance,Turn;
            public VisitStep(double distance,bool returning,bool waiting,double turn=0)
            { Visible=true; Distance=distance; Returning=returning; Waiting=waiting; Turn=turn; }
        }

        internal VisitStep Visit(double hour,int slot,bool pass,double opened)
        {
            if(!Available || (uint)slot>=3)return default;
            if(hour>=14 && hour<19 && pass)
            {
                // The last family clears the inner sill before the evening bell.
                double walk=(18.96-hour)*SecondsPerHour*3.31;
                double at=-Inner+.62+walk-slot*2.4;
                return at>=-Inner+.58 && at<=Outer-.48 ? new VisitStep(at,true,false) : default;
            }
            if(hour<4.4 || hour>10 || slot>=Carts)return default;
            double park=Park+slot*AxlePitch;
            double incoming=Math.Max(0,5.41-hour)*SecondsPerHour*3.53;
            double release=pass ? Math.Max(0,hour-Math.Max(6,opened)-slot*.143-.07)*SecondsPerHour*3.91 : 0;
            double distance=park+incoming-release;
            if(distance>Outer-2 || distance< -Inner+3.21)return default;
            return new VisitStep(distance,false,incoming==0 && release==0);
        }
    }
}
