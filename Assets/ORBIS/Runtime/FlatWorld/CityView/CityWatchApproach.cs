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
        public CityPoint Point(double station) => Origin+Out*station;

        internal CityWatchApproach(CityPoint origin,CityPoint along,double inner,double outer,double stop)
        {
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

            double Trace(CityPoint origin,CityPoint dir,double maximum)
            {
                var previous=origin;
                double length=0;
                for(int n=1;n*1.38<=maximum;++n)
                {
                    var p=origin+dir*(n*1.38);
                    if(!graph.InPaving(p,-.81) || !Dry(p) || !Dry(p+dir.Perp) || !Dry(p-dir.Perp) ||
                        layout.BridgeHeight(p)>.08 || parcels.Blocked(previous,p,1.11))break;
                    length=n*1.38;
                    previous=p;
                }
                return length;
            }

            void Survey(CityPoint origin,CityPoint dir,double priority)
            {
                double cosine=CityPoint.Dot(dir,gate.Outside);
                if(cosine<.52 || !Dry(origin) || !graph.InPaving(origin,-.81))return;
                double shift=CityPoint.Dot(origin-centre,gate.Along);
                double slope=CityPoint.Dot(dir,gate.Along)/cosine;
                double side=Math.Max(Math.Abs(shift+slope*apron),Math.Abs(shift-slope*3.99));
                if(side>gate.Width*.5-1.44)return;
                double inner=Trace(origin,dir*(-1),19.9);
                if(inner<5.4)return;
                double stop=apron/cosine;
                double outer=Trace(origin,dir,Math.Min(42,stop+22.9));
                if(outer<Math.Max(5.4,stop+.57))return;
                var a=origin-dir*inner; var b=origin+dir*outer;
                foreach(var ring in rings)
                    if(ring.Blocks(a,b,ring.Rank==0?0:15,null))return;
                var candidate=new CityWatchApproach(origin,dir,inner,outer,stop);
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
                Survey(origin,dir,1.24);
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
