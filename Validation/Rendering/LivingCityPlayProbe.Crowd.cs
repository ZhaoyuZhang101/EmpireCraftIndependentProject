// Run with the Junctions and base probes under -cityMode Crowd.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // A geometry-only sheet isolates the test pair from the live census.
        // Exercise both a merge and a simultaneous arrival on a marked lane.
        internal (float close,float moved,int stops) ValidationFollow(bool marked)
        {
            var test=new LivingCitySurface(this){streetDelta=.1f};
            for(int i=0;i<2;i++)
            {
                const float angle=.20943951f; // 12 degrees on each approach
                float join=marked ? 0 : (i==0 ? 20 : -20)*Mathf.Sin(angle);
                var way=new[]{new Vector2(marked ? -20 : -20*Mathf.Cos(angle),join),Vector2.zero,new Vector2(16,0),new Vector2(36,0)};
                var route=new TownCrowdRoute(way,TownDistrict.Housing,0,0,null,true,
                    new[]{false,false,marked,false},new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
                test.residents.Add(new TownCrowdResident(site,i,null,route,marked?88u:32u,false,i,2));
            }
            int near=0,longest=0,stops=0;
            float moved=20;
            for(int step=0;step<=60;step++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                for(int i=0;i<2;i++)
                {
                    var r=test.residents[i];
                    float advance=(step*test.streetDelta-r.TrafficWait)*r.Stride;
                    float at=(marked?22:17-i*.15f)+advance;
                    r.Route.SampleLocal(at,1,out r.Position,out var dir,out _);
                    if(test.walkers[i].Held)stops++;
                    r.Motion=TownStreetMotion.Walk;
                    test.RememberWalker(i,r,dir,at,marked,false,false,1);
                    if(step==60)moved=Mathf.Min(moved,advance);
                }
                float gap=Vector2.Distance(test.residents[0].Position,test.residents[1].Position);
                near=gap<.38f ? near+1 : 0;
                longest=Math.Max(longest,near);
            }
            return (longest*test.streetDelta,moved,stops);
        }

        // Both A* approaches end at one kerb. The lane tapers to its exact
        // graph node, so heading-only queues would put both people there.
        internal (float least,float release,int onRoad) ValidationKerbQueue(bool reverse,int count,bool work)
        {
            var test=new LivingCitySurface(this);
            var times=new[]{.16f,.015f,.04f,.08f};
            var starts=new float[count];
            var last=new float[count];
            for(int i=0;i<count;i++)
            {
                var axis=count==2 && i==1 ? Vector2.up : Vector2.right;
                var way=new[]{-axis*22,Vector2.zero,axis*8,axis*30};
                if(reverse)Array.Reverse(way);
                var route=new TownCrowdRoute(way,TownDistrict.Housing,0,0,null,true,
                    new[]{false,false,true,false},new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
                test.residents.Add(new TownCrowdResident(site,i,null,route,80,false,i,count));
                starts[i]=count==2 ? 1.35f : 1+i*1.82f;
            }
            int step=0,stopped=0;
            const float red=16;
            float time=0,min=20,advance=50;
            while(time<red+16)
            {
                float dt=test.streetDelta=times[step++%times.Length];
                time+=dt;
                test.QueueOnStreet();
                test.ClearWalkers();
                for(int i=0;i<count;i++)
                {
                    var r=test.residents[i];
                    // The second test keeps one stallholder a few centimetres
                    // off the kerb until the nearby queue has settled.
                    if(work && i==1)
                    {
                        if(time>red-3)continue;
                        r.Position=new Vector2(-.08f,-.15f);
                        r.Motion=TownStreetMotion.Work;
                        test.RememberWalker(i,r,Vector2.left,21.85f,false,true,false,0);
                        continue;
                    }
                    float moved=(time-r.TrafficWait)*r.Stride-starts[i];
                    float at=reverse ? 30-moved : 22+moved;
                    bool held=test.walkers[i].Held;
                    r.Motion=held?TownStreetMotion.Idle:TownStreetMotion.Walk;
                    if(!held && time<red)r.WaitAtKerb(last[i],ref at,reverse,dt);
                    last[i]=at;
                    float lane=reverse?-1:1;
                    r.Route.SampleLocal(at,lane,out r.Position,out var dir,out _);
                    bool crossing=r.Route.PavementStop(at,reverse)!=at;
                    if(crossing && r.Motion!=TownStreetMotion.Walk)stopped++;
                    test.RememberWalker(i,r,reverse?-dir:dir,at,crossing,false,reverse,lane);
                }
                if(time>red-5 && time<red && (!work || time<=red-3))
                    for(int i=1;i<count;i++)
                        min=Mathf.Min(min,Vector2.Distance(test.residents[i-1].Position,test.residents[i].Position));
                if(time<red)continue;
                advance=50;
                for(int i=0;i<(work?1:count);i++)advance=Mathf.Min(advance,reverse?30-last[i]:last[i]-22);
                if(advance>=1)break;
            }
            return (min,advance,stopped);
        }

        // Four different route phases land concurrently on one red light.
        // No one may be put onto the stripe or moved after publication.
        internal (float gap,float setback,float released,bool continuous) ValidationSharedCorner(bool returning)
        {
            var test=new LivingCitySurface(this){streetDelta=.1f};
            var route=new TownCrowdRoute(new[]{new Vector2(-36,0),Vector2.zero,new Vector2(8,0),new Vector2(44,0)},
                TownDistrict.Housing,0,0,null,true,new[]{false,false,true,false},
                new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
            float sign=returning?-1:1,edge=returning?44:36;
            float gap=10;
            bool ok=true;
            for(int i=0;i<4;i++)
            {
                var r=new TownCrowdResident(site,i,null,route,80,false,i,4);
                test.residents.Add(r);
                float first=edge-sign*.18f,at=first;
                r.Motion=TownStreetMotion.Idle;
                route.SampleLocal(first,sign,out r.Position,out var dir,out var side);
                bool held=true;
                test.ApproachCorner(r,0,ref at,sign,returning,ref dir,ref side,ref held);
                ok&=route.PavementStop(at,returning)==at &&
                    Mathf.Abs(first-sign*r.TrafficWait*r.Stride-at)<.001f;
                for(int j=0;j<i;j++)gap=Mathf.Min(gap,Vector2.Distance(r.Position,test.residents[j].Position));
                test.RememberWalker(i,r,sign*dir,at,false,false,returning,sign);
                float submitted=at;
                test.ApproachCorner(r,submitted,ref at,sign,returning,ref dir,ref side,ref held);
                ok&=submitted==at;
            }
            var walker=new TownCrowdResident(site,0,null,route,80,false);
            float previous=edge-3*sign,t=0,setback=10;
            var intervals=new[]{.16f,.015f,.04f,.08f};
            for(int i=0;t<13;i++)
            {
                float dt=intervals[i%intervals.Length];
                t+=dt;
                float at=edge+sign*((t-walker.TrafficWait)*walker.Stride-3);
                if(t<8 && walker.SignalApproach(at,returning,out var tip))
                    walker.WaitForSignal(previous,ref at,returning,dt,tip);
                float progress=(at-previous)*sign;
                ok&=progress>=-.001f && progress<=walker.Stride*dt+.001f;
                if(t<8)setback=Mathf.Min(setback,(edge-at)*sign);
                previous=at;
            }
            // A light changing late must hold this point, not pull somebody
            // back to the earlier line. Once in the street, keep walking.
            float last=edge-sign*.3f,travel=last+sign*.04f;
            ok&=walker.SignalApproach(travel,returning,out var limit) &&
                walker.WaitForSignal(last,ref travel,returning,.1f,limit) && travel==last &&
                !walker.SignalApproach(edge+sign*.4f,returning,out _);
            return (gap,setback,(previous-edge)*sign,ok);
        }

        // A customer turning left through the return stream used to halt
        // everyone behind them as soon as a passer-by yielded back. Run a
        // through trip and a second customer turning into the opposite door.
        internal (float entered,float passed,float close) ValidationOpposingDoor(bool both)
        {
            var test=new LivingCitySurface(this){streetDelta=.1f};
            TownCrowdRoute Path(float x)=>new TownCrowdRoute(new[]{new Vector2(x,0),new Vector2(x+40,0)},
                TownDistrict.Housing,0,0,null,true,null,new[]{(0f,0f),(.18f,.18f)});
            TownCrowdResident Walk(int slot,float x)=>new TownCrowdResident(site,slot,null,Path(x),80,false);
            float shop=Walk(0,0).NextStride(40,false),home=Walk(1,0).NextStride(0,true);
            test.residents.Add(Walk(0,-shop));
            test.residents.Add(Walk(1,both ? -home-1.2f : -20));
            float Clock(int slot,float origin)
            {
                var r=test.residents[slot];
                for(float time=0;time<175;time+=.08f)
                {
                    r.ComputeScheduledState(time,out var d,out _,out bool reverse,out bool rest);
                    if(!rest && reverse==(slot==1) && Mathf.Abs(d-origin)<.20f)
                        return time+(origin-d)*(reverse?-1:1)/r.Stride;
                }
                throw new InvalidOperationException("missing turn in the doorway walk");
            }
            var clocks=new[]{Clock(0,shop-1.25f),Clock(1,both ? home+1.25f : 20.05f)};
            float entered=-10,passed=10,near=0,longest=0;
            for(int tick=0;tick<=60;tick++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                for(int i=0;i<2;i++)
                {
                    var r=test.residents[i];
                    r.ComputeScheduledState(clocks[i]+tick*.1f-r.TrafficWait,out var d,out float lane,
                        out bool reverse,out bool rest);
                    r.Route.SampleLocal(d,lane,out r.Position,out var dir,out _);
                    if(test.walkers[i].Held && !rest)r.Motion=TownStreetMotion.Idle;
                    test.RememberWalker(i,r,reverse?-dir:dir,d,false,rest,reverse,lane);
                    if(i==0)entered=Mathf.Max(entered,r.Position.x);
                    else passed=Mathf.Min(passed,r.Position.x);
                }
                near=Vector2.Distance(test.residents[0].Position,test.residents[1].Position)<.38f ? near+.1f : 0;
                longest=Mathf.Max(longest,near);
            }
            return (entered,-passed,longest);
        }

        // Three routes meet on a narrow corner next to a standing queue.
        // Replay the measured approach vectors from the harbour and its
        // mirror. The three pedestrians have already come to rest, so
        // moving their initial spawn would not resolve this conflict.
        internal (float close,float step,float clearance) ValidationTangledQueue(bool mirror)
        {
            var test=new LivingCitySurface(this){streetDelta=.1f};
            var points=new[]{new Vector2(.16f,.45f),new Vector2(-.07f,.37f),new Vector2(.43f,.42f)};
            var dirs=new[]{new Vector2(-.40f,-.92f),new Vector2(-.90f,-.44f),new Vector2(.45f,.89f)};
            for(int i=0;i<3;i++)
            {
                if(mirror){points[i].x*=-1;dirs[i].x*=-1;}
                dirs[i].Normalize();
                var a=points[i];var u=dirs[i];
                var route=new TownCrowdRoute(new[]{a-u*20,a+u*20},TownDistrict.Housing,0,0,
                    null,true,null,new[]{(0f,0f),(0f,0f)});
                test.residents.Add(new TownCrowdResident(site,i,null,route,80,false));
            }
            // A red queue leaves just under a metre of room at each tip.
            for(int i=0;i<3;i++)
                test.residents.Add(new TownCrowdResident(site,i+3,null,test.residents[i].Route,80,false));
            var ages=new int[3];
            float clearance=10,jump=0;
            int longest=0;
            for(int tick=0;tick<=95;tick++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                for(int i=0;i<6;i++)
                {
                    var r=test.residents[i];int k=i%3;
                    float travel=i<3?(tick*.1f-r.TrafficWait)*r.Stride:.96f;
                    var prior=r.Position;
                    r.Position=points[k]+dirs[k]*travel;
                    r.Motion=tick==0 || i>=3 || test.walkers[i].Held?TownStreetMotion.Idle:TownStreetMotion.Walk;
                    test.RememberWalker(i,r,dirs[k],20+travel,false,i>=3,false,1);
                    if(tick>0)jump=Mathf.Max(jump,Vector2.Distance(prior,r.Position));
                }
                for(int i=0;i<3;i++)
                {
                    float d=Vector2.Distance(test.residents[i].Position,test.residents[(i+1)%3].Position);
                    ages[i]=d<.38f?ages[i]+1:0;
                    longest=Math.Max(longest,ages[i]);
                    if(tick>30)clearance=Mathf.Min(clearance,
                        Vector2.Distance(test.residents[i].Position,test.residents[i+3].Position));
                }
            }
            return (longest*.1f,jump,clearance);
        }

        // The same pavement can fold around a corner before a shop queue.
        // On an inside bend a whole stride of path can be just one shoulder
        // width apart in the scene.
        internal (float nearest,float release) ValidationShopBend(bool reverse)
        {
            var test=new LivingCitySurface(this){streetDelta=.10f};
            float angle=-115*Mathf.Deg2Rad;
            var way=new[]{new Vector2(-20,0),Vector2.zero,50*new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))};
            if(reverse)Array.Reverse(way);
            var route=new TownCrowdRoute(way,TownDistrict.Housing,0,0,null,true,null,
                new[]{(0f,0f),(.275f,.275f),(.275f,.275f)});
            for(int i=0;i<3;i++)test.residents.Add(new TownCrowdResident(site,i,null,route,80,false,i,3));
            float nearest=float.MaxValue,release=float.MaxValue;
            for(int tick=0;tick<=170;tick++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                for(int i=0;i<3;i++)
                {
                    var r=test.residents[i];
                    bool lead=i==0 && tick<80;
                    float clock=Mathf.Max(0,tick-(i==0?80:0))*.1f;
                    float station=21.06f-i*2.45f+(clock-r.TrafficWait)*r.Stride;
                    float at=reverse?route.Length-station:station,side=reverse?-1:1;
                    route.SampleLocal(at,side,out r.Position,out var axis,out _);
                    r.Motion=lead || test.walkers[i].Held ? TownStreetMotion.Idle : TownStreetMotion.Walk;
                    test.RememberWalker(i,r,axis*side,at,false,false,reverse,side);
                    if(i>0 && tick<80)
                        nearest=Mathf.Min(nearest,Vector2.Distance(test.residents[i-1].Position,r.Position));
                    if(tick==170)release=Mathf.Min(release,station-20);
                }
            }
            return (nearest,release);
        }

        internal bool ValidationFirstDoor()
        {
            var test=new LivingCitySurface(this);
            var route=new TownCrowdRoute(new[]{new Vector2(-20,0),new Vector2(20,0)},
                TownDistrict.Housing,0,0,null,true,null,new[]{(0f,0f),(.275f,.275f)});
            var owner=new TownCrowdResident(site,1,null,route,80,false){Motion=TownStreetMotion.Idle};
            foreach(bool home in new[]{false,true})
            foreach(bool atWork in new[]{false,true})
            {
                test.ClearWalkers();
                var r=new TownCrowdResident(site,0,null,route,80,false);
                float door=home?r.NextStride(0,true):r.NextStride(route.Length,false);
                bool tested=false,moved=false;
                for(float t=0;t<150;t+=.05f)
                {
                    r.ComputeScheduledState(t,out float d,out float lane,out bool returning,out bool rest);
                    if(!rest){moved=true;continue;}
                    if(!moved || Mathf.Abs(door-d)>.01f)continue;
                    // A final turn may have reached the other lane already,
                    // even though its work animation has not started yet.
                    float clock=atWork ? t : t-.35f/r.Stride;
                    if(!atWork)
                    {
                        r.ComputeScheduledState(clock,out d,out lane,out returning,out rest);
                        if(rest)return false;
                    }
                    route.SampleLocal(d,lane,out r.Position,out _,out _);
                    if(test.DelayOccupiedDoor(r,clock,lane,returning,rest))return false;
                    float side=home?1:-1;
                    route.SampleLocal(door,side,out owner.Position,out var dir,out _);
                    test.RememberWalker(1,owner,dir,door,false,true,false,side);
                    if(!test.DelayOccupiedDoor(r,clock,lane,returning,rest))return false;
                    r.ComputeScheduledState(clock-r.TrafficWait,out d,out lane,out returning,out rest);
                    route.SampleLocal(d,lane,out var after,out _,out _);
                    if(rest || returning!=home || Vector2.Distance(r.Position,after)<1)return false;
                    r.ComputeScheduledState(clock+.1f-r.TrafficWait,out d,out lane,out _,out _);
                    route.SampleLocal(d,lane,out var step,out _,out _);
                    if((step-after).magnitude>r.Stride*.11f)return false;
                    tested=true;
                    break;
                }
                if(!tested)return false;
            }
            return true;
        }

        // Keep both primary endpoints clear of a crossing. The two samples
        // near a kerb must stay distinct even on a small refuge island.
        internal bool ValidationDryDoor()
        {
            TownCrowdRoute Route(float span)=>new TownCrowdRoute(new[]{Vector2.zero,new Vector2(10,0),
                new Vector2(20,0),new Vector2(20+span,0),new Vector2(30+span,0),new Vector2(40+span,0)},
                TownDistrict.Housing,0,0,null,true,new[]{false,false,true,false,true,false},
                new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
            var route=Route(18);
            for(int i=0;i<36;i++)
            {
                var r=new TownCrowdResident(site,i,null,route,(uint)(80+i),false,i,36);
                float a=r.NextStride(0,true),b=r.NextStride(route.Length,false);
                if(a>=b || route.CrossingAhead(a-1.64f,a+1.64f,0,out _,out _) ||
                    route.CrossingAhead(b-1.64f,b+1.64f,0,out _,out _))return false;
            }
            foreach(float width in new[]{1.2f,18f})
            {
                var refuge=Route(width);
                float a=refuge.Doorstep(20.1f,1.65f),b=refuge.Doorstep(20.4f,1.65f);
                if(!(a>20 && b>a && b<20+width) || width>6 && a<21.65f)return false;
            }
            return true;
        }

        // A returning shopper and a second one standing right behind
        // should leave room for the incoming customer's final position.
        internal bool ValidationPressuredDoor()
        {
            var test=new LivingCitySurface(this){streetDelta=.1f};
            var route=new TownCrowdRoute(new[]{Vector2.zero,new Vector2(40,0)},
                TownDistrict.Housing,0,0,null,true,null,new[]{(0f,0f),(.275f,.275f)});
            for(int i=0;i<3;i++)
                test.residents.Add(new TownCrowdResident(site,i,null,route,80,false){Motion=TownStreetMotion.Walk});
            float shop=test.residents[0].NextStride(route.Length,false);
            for(int i=0;i<3;i++)
            {
                var r=test.residents[i];
                float d=shop+(i==0?-.80f:i==1?.52f:1.12f),lane=i==0?.42f:-1;
                route.SampleLocal(d,lane,out r.Position,out var dir,out _);
                test.RememberWalker(i,r,i==0?dir:-dir,d,false,false,i!=0,lane);
            }
            test.QueueOnStreet();
            return !test.walkers[0].Held && test.walkers[1].Held && test.residents[1].TrafficWait>=.099f;
        }

        // A vendor turning back to the pavement can emerge between two
        // paused customers. The queue must leave the doorway usable in
        // either order and recover if a street publication put them close.
        internal (float longest,float forward,float back) ValidationShopQueue(bool busy)
        {
            var test=new LivingCitySurface(this){streetDelta=.1f};
            var route=new TownCrowdRoute(new[]{new Vector2(-20,0),new Vector2(20,0)},TownDistrict.Housing,
                0,0,null,true,null,new[]{(0f,0f),(.275f,.275f)});
            for(int i=0;i<3;i++)test.residents.Add(new TownCrowdResident(site,i,null,route,80,false,i,3));
            var dist=new[]{1.13f,0,busy?-3:-.04f};
            var wait=new float[3];
            float longest=0,span=0,back=0;
            for(int tick=0;tick<180;tick++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                for(int i=0;i<3;i++)
                {
                    var r=test.residents[i];
                    bool atStall=busy && i==1 && tick<60;
                    bool hold=atStall || i==0 && tick<120 || test.walkers[i].Held;
                    if(tick>0 && !hold)dist[i]+=Mathf.Max(0,test.streetDelta-(r.TrafficWait-wait[i]))*r.Stride;
                    wait[i]=r.TrafficWait;
                    r.Position=new Vector2(dist[i],i==1?0:-.25f);
                    r.Motion=atStall?TownStreetMotion.Work:hold?TownStreetMotion.Idle:TownStreetMotion.Walk;
                    test.RememberWalker(i,r,atStall?Vector2.left:Vector2.right,dist[i]+20,false,atStall,false,1);
                }
                float gap=Vector2.Distance(test.residents[1].Position,test.residents[2].Position);
                span=gap<.38f ? span+test.streetDelta : 0;
                longest=Mathf.Max(span,longest);
                if(tick==55)back=dist[2];
            }
            return (longest,dist[2],back);
        }

        internal (int home,int market,float maxStep,bool stripe,float clearance,bool entered) ValidationDoorTurn()
        {
            var route=new TownCrowdRoute(new[]{new Vector2(-22,0),Vector2.zero,new Vector2(8,0),new Vector2(30,0)},
                TownDistrict.Housing,0,0,null,true,new[]{false,false,true,false},
                new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
            var r=new TownCrowdResident(site,0,null,route,80,false);
            int home=0,market=0;
            float jump=0,opening=-1,stop=0;
            Vector2 last=default;
            bool clear=true,wasRest=true;
            for(int i=0;i<4500;i++)
            {
                r.ComputeScheduledState(i*.04f,out float d,out float lane,out bool returning,out bool rest);
                route.SampleLocal(d,lane,out var p,out _,out _);
                if(i>0)jump=Mathf.Max(jump,(p-last).magnitude);
                if(rest && p.y<-.24f)home++;
                if(rest && p.y>.24f)
                {
                    market++;
                    if(!wasRest && opening<0 && i>140){opening=i*.04f;stop=d;}
                }
                wasRest=rest;
                if(route.PavementStop(d,returning)!=d && (rest || lane!=(returning?-1:1)))clear=false;
                last=p;
            }
            // A person already waiting in the departure lane gets to leave
            // before a second walker finishes a turn into that same doorway.
            var test=new LivingCitySurface(this){streetDelta=.1f};
            var waiting=new TownCrowdResident(site,1,null,route,80,false);
            var next=new TownCrowdResident(site,2,null,route,80,false);
            test.residents.Add(r);
            test.residents.Add(waiting);
            test.residents.Add(next);
            route.SampleLocal(stop-.1f,-1,out waiting.Position,out _,out _);
            route.SampleLocal(stop-1.01f,-1,out next.Position,out _,out _);
            waiting.Motion=next.Motion=TownStreetMotion.Idle;
            float clearance=10;
            bool entered=false;
            for(int i=0;i<145;i++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                r.ComputeScheduledState(opening-3+i*.1f-r.TrafficWait,out var at,out var lane,out var back,out var rest);
                route.SampleLocal(at,lane,out r.Position,out var dir,out _);
                if(test.walkers[0].Held && !rest)r.Motion=TownStreetMotion.Idle;
                test.RememberWalker(0,r,back?-dir:dir,at,false,rest,back,lane);
                if(i<80)
                {
                    test.RememberWalker(1,waiting,Vector2.left,stop-.1f,false,false,true,-1);
                    test.RememberWalker(2,next,Vector2.left,stop-1.01f,false,false,true,-1);
                    clearance=Mathf.Min(clearance,Vector2.Distance(waiting.Position,r.Position));
                    clearance=Mathf.Min(clearance,Vector2.Distance(next.Position,r.Position));
                }
                else if(rest && Mathf.Abs(at-stop)<.01f)entered=true;
            }
            return (home,market,jump,clear,clearance,entered);
        }

        // A walker exiting a stripe needs space beyond the final painted
        // centimetre. Another stream waits sideways at the same corner.
        internal (float longest,float ahead,int onRoad) ValidationOccupiedLanding(bool marked)
        {
            var test=new LivingCitySurface(this){streetDelta=.1f};
            var lane=new TownCrowdRoute(new[]{new Vector2(-20,0),new Vector2(-8,0),Vector2.zero,new Vector2(20,0)},
                TownDistrict.Housing,0,0,null,true,new[]{false,false,marked,false},
                new[]{(0f,0f),(.275f,.275f),(.275f,.275f),(.275f,.275f)});
            var cross=new TownCrowdRoute(new[]{new Vector2(0,-20),Vector2.zero,new Vector2(0,8),new Vector2(0,20)},
                TownDistrict.Housing,0,0,null,true,new[]{false,false,true,false},
                new[]{(0f,0f),(.275f,.275f),(.275f,.275f),(.275f,.275f)});
            var r=new TownCrowdResident(site,0,null,lane,80,false);
            var stop=new TownCrowdResident(site,1,null,cross,80,false){Motion=TownStreetMotion.Idle};
            var lead=new TownCrowdResident(site,2,null,lane,80,false){Motion=TownStreetMotion.Idle,Position=new Vector2(1.3f,-.275f)};
            test.residents.Add(r);test.residents.Add(stop);test.residents.Add(lead);
            float longest=0,near=0;
            int onRoad=0;
            for(int i=0;i<165;i++)
            {
                test.QueueOnStreet();
                test.ClearWalkers();
                float at=18+(i*.1f-r.TrafficWait)*r.Stride;
                lane.SampleLocal(at,1,out r.Position,out var axis,out _);
                r.Motion=test.walkers[0].Held?TownStreetMotion.Idle:TownStreetMotion.Walk;
                if(marked && at<20 && r.Motion!=TownStreetMotion.Walk)onRoad++;
                test.RememberWalker(0,r,axis,at,lane.SurfaceHeight(at)<.103f,false,false,1);
                if(i>=90)continue;
                test.RememberWalker(1,stop,Vector2.up,20,false,false,false,1);
                test.RememberWalker(2,lead,Vector2.right,21.3f,false,false,false,1);
                near=r.Position.sqrMagnitude<.38f*.38f ? near+.1f : 0;
                longest=Mathf.Max(longest,near);
            }
            return (longest,r.Position.x,onRoad);
        }

        // Same distance from the driver, opposite directions of travel.
        // Only the receding walker outside the shoulder margin releases
        // the stop bar. The emergency buffer still applies at short range.
        internal bool ValidationReceding(bool mirror)
        {
            var test=new LivingCitySurface(this);
            var bus=new Commuter {Bus=true,Dir=new Vector2(1,0)};
            test.Riders.Add(bus);
            var route=new TownCrowdRoute(new[]{new Vector2(-20,-4),new Vector2(0,-4),
                new Vector2(0,4),new Vector2(20,4)},TownDistrict.Housing,0,0,null,true,
                new[]{false,false,true,false},new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
            var walker=new TownCrowdResident(site,0,null,route,80,false){Motion=TownStreetMotion.Walk};
            bool Blocks(float distance,float margin,bool away)
            {
                bus.At=new Vector2(-distance,0);
                bool returning=mirror==away;
                float lane=returning?-1:1;
                float at=24+(mirror?-1:1)*(bus.Width+margin);
                route.SampleLocal(at,lane,out walker.Position,out var dir,out _);
                test.ClearWalkers();
                test.RememberWalker(0,walker,returning?-dir:dir,at,true,false,returning,lane);
                test.walkers[0].InView=true;
                return test.PedestrianAhead(bus.At,bus.Dir,bus.Half,bus.Width);
            }
            bool keep=Blocks(5,.27f,false) && Blocks(5,.08f,true) && Blocks(3.8f,.27f,true);
            bool release=!Blocks(5,.27f,true);
            test.Riders.Clear();
            return keep && release && !Blocks(5,.27f,false) && test.zebraCount==0;
        }

        internal float ValidationVehicleGap(Vector2 foot)
        {
            float gap=float.MaxValue;
            foreach(var car in Riders)
            {
                var d=foot-car.At;
                float ahead=Mathf.Abs(Vector2.Dot(d,car.Dir))-car.Half;
                float across=Mathf.Abs(d.x*car.Dir.y-d.y*car.Dir.x)-car.Width;
                gap=Mathf.Min(gap,Mathf.Max(ahead,across));
            }
            return gap;
        }

        // A walker can be more than one second away from the far lane.
        // A car may not enter that lane or park on the crossing. An occupied
        // far lane must be visible from the near kerb, in both directions.
        internal (bool held,bool clear,bool released) ValidationFarLane(bool bus,bool reverse)
        {
            var test=new LivingCitySurface(this){streetDelta=.10f};
            var points=new[]{new Vector2(0,-34),new Vector2(0,-14),new Vector2(0,6),new Vector2(0,26)};
            if(reverse)Array.Reverse(points);
            var route=new TownCrowdRoute(points,TownDistrict.Housing,0,0,null,true,
                new[]{false,false,true,false},new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
            var rider=new Commuter{Bus=bus,Dir=Vector2.right,At=Vector2.zero};
            test.Riders.Add(rider);
            var r=new TownCrowdResident(site,0,null,route,80,false){Motion=TownStreetMotion.Walk};
            float sign=reverse?-1:1,edge=reverse?40:20;
            float d=.05f*r.Stride;
            float at=edge+sign*d;
            route.SampleLocal(at,sign,out r.Position,out var dir,out var side);
            bool waiting=false;
            test.YieldToTraffic(r,edge-sign*d,ref at,sign,reverse,ref dir,ref side,ref waiting);
            bool held=waiting && Mathf.Abs(at-edge)<.001f && Mathf.Abs(r.TrafficWait-.05f)<.001f;
            rider.At=new Vector2(-rider.Half-1.8f,0);
            bool MustYield(float distance)
            {
                float location=edge+sign*distance;
                r.Motion=TownStreetMotion.Walk;
                route.SampleLocal(location,sign,out r.Position,out var axis,out _);
                test.ClearWalkers();
                test.RememberWalker(0,r,axis*sign,location,true,false,reverse,sign);
                test.walkers[0].InView=true;
                return test.PedestrianAhead(rider.At,rider.Dir,rider.Half,rider.Width);
            }
            return (held,MustYield(1.5f),!MustYield(17));
        }

        // Exercise the production driver and foot queues in a detached
        // crossing, including a reverse walk and a rotated carriageway.
        internal (float separation,float passed,float held,bool braked,int onRoad,float? stop,int reserved,bool released) ValidationVehicle(
            bool bus,bool returning,float distance)
        {
            // This synthetic crossing is at grade. Give the production
            // height test an explicit empty deck list for the local sheet.
            var test=new LivingCitySurface(this){site=site,plan=new CityViewResult{Layout=new CityLayout()}};
            var axis=returning ? new Vector2(-.8f,.6f) : new Vector2(1,0);
            Vector2 V(float x,float z)=>axis*x+new Vector2(-axis.y,axis.x)*z;
            var line=new CityStreetTransit.Line();
            line.Add(V(-120,0));line.Add(V(120,0));line.Add(V(-120,0));
            float cruise=bus?7.22f:9.56f;
            var car=new Commuter {Line=line,Bus=bus,Paint=2,Speed=cruise,S=120-distance,ToStop=200};
            line.Sample(car.S,out car.At,out car.Dir);
            test.Riders.Add(car);
            var points=new[]{V(-20,-1.79f),V(0,-1.79f),V(0,4.12f),V(20,4.12f)};
            if(returning)Array.Reverse(points);
            var route=new TownCrowdRoute(points,TownDistrict.Housing,0,0,null,true,
                new[]{false,false,true,false},new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
            var r=new TownCrowdResident(site,0,null,route,80,false);
            float lane=returning?-1:1;
            float separation=20,time=0,advance=0;
            bool braked=false;
            int onRoad=0,reserved=0;
            float stop=float.MaxValue;
            bool released=false;
            var steps=new[]{.16f,.015f,.04f,.08f};
            for(int i=0;i<140;i++)
            {
                float dt=test.streetDelta=steps[i%4];
                time+=dt;
                float travel=18.8f+(time-r.TrafficWait)*r.Stride;
                if(returning)travel=route.Length-travel;
                r.Motion=TownStreetMotion.Walk;
                bool stationary=false;
                route.SampleLocal(travel,lane,out r.Position,out var dir,out var side);
                test.YieldToTraffic(r,test.walkers[0].Travel,ref travel,lane,returning,ref dir,ref side,ref stationary);
                bool crossing=route.SurfaceHeight(travel)<.103f;
                if(stationary && crossing)onRoad++;
                test.ClearWalkers();
                test.RememberWalker(0,r,returning?-dir:dir,travel,crossing,false,returning,lane);
                test.walkers[0].InView=true;
                if(test.zebraCount>0)reserved++;
                test.TickCommute(dt);
                if(car.Speed<cruise-.5f)braked=true;
                if(car.Speed<.01f)stop=Mathf.Min(stop,-Vector2.Dot(car.At,axis)-car.Half);
                separation=Mathf.Min(separation,test.ValidationVehicleGap(r.Position));
                advance=(returning?route.Length-travel:travel)-25.91f;
                if(advance>.1f)
                {
                    if(test.zebraCount!=0){released=false;break;}
                    released=true;
                }
                if(Vector2.Dot(car.At,axis)>car.Half+2 && advance>.5f)break;
            }
            return (separation,Mathf.Min(Vector2.Dot(car.At,axis)-car.Half,advance),r.TrafficWait,braked,onRoad,
                stop<float.MaxValue ? stop : (float?)null,reserved,released);
        }

        internal CityStreetPaths ValidationPedestrianPaths=>routes;
        internal float ValidationTravel(int i)=>walkers[i].Travel;
        internal string ValidationStep(int i,float previous)
        {
            var r=residents[i];
            return $"prev={previous:F3}m rail={ServingRail} onRail={ServingRail && rail.Crossing(r.Position,.84f)} " +
                $"bridges={plan.Layout.Bridges.Count} decks={decks.Count} "+ValidationWalker(i);
        }
        internal void ReportQueues(string name,Action<string> report)
        {
            int waiting=0;
            for(int i=0;i<residents.Count;i++)
                if(walkers[i].CanQueue && walkers[i].InView && walkers[i].Waited>3)waiting++;
            report($"PAUSE {name} waiting={waiting} arms={StreetSignals?.Arms.Count??0} yields={TrafficYields}");
        }
        internal string ValidationWalker(int i)
        {
            ref var state=ref walkers[i];
            var r=residents[i];
            return $"#{i} route={routes.Routes.IndexOf(r.Route)} at={state.Travel:F2}m " +
                $"pos={state.Point} dir={state.Direction} stride={r.Stride:F2} wait={r.TrafficWait:F2} " +
                $"motion={r.Motion} crossing={state.Crossing} queue={state.CanQueue} companion={r.Companion!=null} " +
                $"stop={(state.StopDistanceSq<0?"none":state.Door?"door":"kerb")} to={state.Stop}";
        }
    }

    internal sealed partial class CityStreetPaths
    {
        internal IEnumerable<(Vector2 a,Vector2 b)> ValidationWalkEdges()
        {
            foreach(var a in points)
            {
                if(!a.Walkable || a.connections==null)continue;
                foreach(var c in a.connections)
                {
                    var b=c.node;
                    if(c.isOutgoing && a.NodeIndex<b.NodeIndex && b.Walkable && b.ContainsOutgoingConnection(a))
                        yield return (Point(a),Point(b));
                }
            }
        }
    }

    internal sealed partial class CityViewTerrain
    {
        // Exercise inner and outer band boundaries, the last clamped samples,
        // diagonal pavements and both sides of a bridge approach.
        internal static (int total,int dry,int water,int skippedWater) ValidatePavementSurvey()
        {
            var random=new System.Random(311074);
            int total=0,dry=0,water=0,skippedWater=0;
            foreach(double half in new[]{MapHalfExtent,168})
            {
                var ground=new CityViewTerrain(half,null,null);
                foreach(var band in ground.bands)
                {
                    for(int i=0;i<band.Kind.Length;i++)
                    {
                        int n=random.Next(50);
                        band.Kind[i]=n==0?Sea:n==1?River:n==2?Slope:n==3?Occupied:Dry;
                    }
                    // A wet outer rim at a switch to a different resolution.
                    for(int i=0;i<band.N;i+=3)
                        band.Kind[i*band.N+(i%2==0?0:band.N-1)]=i%2==0?River:Sea;
                }
                foreach(var band in ground.bands)
                for(int n=0;n<2400;n++)
                {
                    double edge=band.Half-band.Pitch*.5;
                    double x=n%3==0?edge:(n%3==1?edge+(random.NextDouble()-.5)*32:random.NextDouble()*band.Half);
                    double y=(random.NextDouble()*2-1)*(band.Half+12);
                    if((n&1)!=0)x=-x;
                    if((n&2)!=0)(x,y)=(y,x);
                    double angle=random.NextDouble()*Math.PI*2;
                    var a=new CityPoint(x,y);
                    var b=a+new CityPoint(Math.Cos(angle),Math.Sin(angle))*(random.NextDouble()*23+.01);
                    var side=(b-a).Normalized.Perp*TownCrowdRoute.LaneWidth;
                    bool fast=ground.DryPavement(a,b,TownCrowdRoute.LaneWidth);
                    bool wet=false;
                    int steps=(int)Math.Ceiling(CityPoint.Distance(a,b)/.35);
                    for(int i=0;i<=steps;i++)
                    {
                        var p=CityPoint.Lerp(a,b,(double)i/steps);
                        if(ground.IsWater(p.X,p.Y) || ground.IsWater(p.X+side.X,p.Y+side.Y) ||
                           ground.IsWater(p.X-side.X,p.Y-side.Y)){wet=true;break;}
                    }
                    total++;
                    if(fast)dry++;
                    if(wet)water++;
                    if(wet && fast)skippedWater++;
                }
            }
            return (total,dry,water,skippedWater);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckDoorVisits(LivingCitySurface streets)
        {
            bool arrivals=streets.ValidationFirstDoor(),queue=streets.ValidationPressuredDoor();
            bool landings=streets.ValidationDryDoor();
            Report($"DOOR-ENTRY homeAndShop={arrivals} reservedUnderPressure={queue} clearLandings={landings}");
            Check(arrivals && queue && landings,"a new visit or queue occupied a doorway or zebra landing");
        }

        static async Task CheckJunctionCrowd()
        {
            var drySurvey=CityViewTerrain.ValidatePavementSurvey();
            Report($"FOOTPATH surveyed={drySurvey.total} dry={drySurvey.dry} water={drySurvey.water} skipped-water={drySurvey.skippedWater}");
            Check(drySurvey.skippedWater==0 && drySurvey.water>200 && drySurvey.dry>1800,"pavement water survey");
            // The current opening generator deliberately spaces towns farther
            // apart. Keep the original densely settled delta for the 55/-11
            // stress case, with the same funded crossing as Junctions.
            string slot=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
            if(!string.IsNullOrEmpty(slot))
            {
                await RestoreCampaign(slot);
                site=demo.DemonstrationSite;
            }
            // Let the funded project and its own survey finish before freezing
            // the clock. The renderer may replace either link while we zoom.
            app.SetFieldSaveTestPause(false);
            CheckKerbHolds();
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var dam=catalogue.Sites.First(s=>s.Key==55);
            TownRoadNetwork.Link Current()=>demo.Roads.Links.FirstOrDefault(l=>
                (l.A.Key==55 && l.B.Key==-11)||(l.B.Key==55 && l.A.Key==-11));
            bool Completed()=>Current() is { Open:true, Building:false, Road:{ StreetJoin:not null } };
            void LinkState(string label,TownRoadNetwork.Link before=null,TownMapRoad road=null)
            {
                var l=Current();
                if(l==null) { Report($"LINK {label} missing"); return; }
                Report($"LINK {label} {l.A.Key}/{l.B.Key} open={l.Open} building={l.Building} " +
                    $"work={l.WorkFraction:F6} built={l.Road.BuiltProgress:F6} printed={l.Road.IsPrinted} " +
                    $"access={l.AccessA?.Era}/{l.AccessB?.Era} rejected={l.RejectedA!=null}/{l.RejectedB!=null} " +
                    $"revision={l.StreetRevision} join={l.Road.StreetJoin!=null} " +
                    $"replaced={before!=null && before!=l}/{road!=null && road!=l.Road}");
            }
            float angle=Mathf.PI*2/app.World.Width;
            var centre=site.Offset(new Vector2(98,-126));
            CityMapLayer.PreviewEra=4;
            await CentreOn(centre,61);
            await Wait(()=>catalogue.Sites.Count(s=>s.Scale>0 && site.LocalMetres(s.Location).magnitude<500 &&
                demo.CityMaps?.ShownEra(s.Key)==Math.Max(CityViewBuilder.EraOf(s),4))>=4,"neighbourhood",50);
            await Frames(142);
            await CentreOn(centre,61);
            await CentreOn(dam.Location,72);
            await Frames(110);
            LinkState("approach");
            try { await Wait(Completed,"completed street project and survey",45); }
            finally { LinkState("survey"); }
            var link=Current();
            var road=link.Road;
            await CentreOn(road.At(.5f),694.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==55 && demo.Streets.AdjacentSites>0 &&
                demo.Streets.ResidentCount>0,"junction pedestrians",45);
            await Frames(85);
            LinkState("street",link,road);
            Check(Completed(),"completed project lost its survey at street scale");
            app.SetFieldSaveTestPause(true);
            double noon=.5-dam.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            await Frames(12);
            site=demo.Streets.Site;
            Shot("crowd-approach");
            LinkState("sampling",link,road);
            var join=Current()?.Road.StreetJoin;
            Check(join!=null && demo.Streets.ValidationJoined(join),"completed street absent from active survey");
            foreach(bool marked in new[]{false,true})
            {
                var pair=demo.Streets.ValidationFollow(marked);
                Report($"FOLLOW marked={marked} maxClose={pair.close:F2}s smallerAdvance={pair.moved:F2}m held={pair.stops}");
                Check(pair.close<3 && pair.moved>3 && pair.stops==0,"paired pedestrians stuck or stopped in crossing");
            }
            foreach(bool reverse in new[]{false,true})
            foreach(var (n,work) in new[]{(2,false),(2,true),(6,false)})
            {
                var q=demo.Streets.ValidationKerbQueue(reverse,n,work);
                Report($"KERB QUEUE reverse={reverse} people={n} work={work} least={q.least:F3}m clear={q.release:F2}m onRoad={q.onRoad}");
                Check(q.least>=(n==2?.38f:.95f) && q.release>.5f && q.onRoad==0,
                    "a shared kerb absorbed a walker, blocked its green phase or stopped somebody on a zebra");
            }
            foreach(bool returning in new[]{false,true})
            {
                var q=demo.Streets.ValidationSharedCorner(returning);
                Report($"CORNER returning={returning} initial={q.gap:F2}m setback={q.setback:F2}m released={q.released:F2}m continuous={q.continuous}");
                Check(q.gap>=.48f && q.setback>=1.18f && q.setback<1.60f && q.released>.5f && q.continuous,
                    "a shared corner displaced a published walker or blocked a clear exit");
            }
            foreach(bool both in new[]{false,true})
            {
                var q=demo.Streets.ValidationOpposingDoor(both);
                Report($"OPPOSING both={both} entered={q.entered:F2}m passed={q.passed:F2}m close={q.close:F2}s");
                Check(q.entered>-.05f && q.passed>1 && q.close<1.6f,
                    "the return stream and a doorstep arrival stopped each other");
            }
            CheckDoorVisits(demo.Streets);
            foreach(bool reverse in new[]{false,true})
            {
                var bend=demo.Streets.ValidationShopBend(reverse);
                Report($"SHOP-BEND reverse={reverse} nearest={bend.nearest:F2}m release={bend.release:F2}m");
                Check(bend.nearest>=.65f && bend.release>.5f,"a folded pavement compressed the queue at a bend");
            }
            foreach(bool busy in new[]{false,true})
            {
                var q=demo.Streets.ValidationShopQueue(busy);
                Report($"SHOP QUEUE vendor={busy} near={q.longest:F2}s at5s={q.back:F2}m clear={q.forward:F2}m");
                Check(q.longest<1.6f && q.forward>.4f && (!busy || q.back<-.38f),"a stationary doorstep was double booked");
            }
            var turn=demo.Streets.ValidationDoorTurn();
            Report($"DOOR home={turn.home} market={turn.market} maxStep={turn.maxStep:F3}m stripe={turn.stripe} " +
                $"clearance={turn.clearance:F3}m entered={turn.entered}");
            Check(turn.home>0 && turn.market>0 && turn.maxStep<.13f && turn.stripe && turn.clearance>=.38f && turn.entered,
                "a doorstep blocked both lanes or a turn intruded into a striped crossing");
            foreach(bool marked in new[]{false,true})
            {
                var landing=demo.Streets.ValidationOccupiedLanding(marked);
                Report($"LANDING marked={marked} near={landing.longest:F2}s clear={landing.ahead:F2}m onRoad={landing.onRoad}");
                Check(landing.longest<1.6f && landing.ahead>1 && landing.onRoad==0,"a walker stalled at an occupied landing");
            }
            var gate=new JunctionGate(demo.Streets,join);
            bool junction=SampleFootTraffic("approach",demo.Streets,angle,gate);
            gate.Write();
            Shot("crowd-after");

            CityMapLayer.PreviewEra=5;
            await CentreOn(site.Location,angle/site.Scale*8.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==55 && demo.Streets.Plan.Era==5 &&
                demo.Streets.ResidentCount>0,"urban pedestrians",50);
            var urbanLayer=demo.Streets;
            int gap=0;
            object lastGraph=null;
            for(int i=0;i<90;i++)
            {
                await Frames(1);
                if(urbanLayer.ResidentCount==0 || urbanLayer.WalkersDrawn==0)gap++;
                if(lastGraph==urbanLayer.ValidationRoutes && i!=0 && i!=89)continue;
                lastGraph=urbanLayer.ValidationRoutes;
                Report($"URBAN +{i+1} site={urbanLayer.Site?.Key} era={urbanLayer.Plan?.Era} bed={urbanLayer.ValidationStreetID} neighbours={urbanLayer.ValidationShared} streets={urbanLayer.ValidationOpen} residents={urbanLayer.ResidentCount} drawn={urbanLayer.WalkersDrawn} trips={urbanLayer.RoutedPaths}/{urbanLayer.RouteSearches} gap={gap}");
            }
            Check(gap==0 && urbanLayer.ResidentCount>0 && urbanLayer.RoutedPaths>0,
                "a working urban street lost its pedestrians during neighbour publication");
            bool urban=SampleFootTraffic("urban",demo.Streets,angle);
            Shot("crowd-urban");
            CheckCoastalWalk();
            bool clear=true;
            foreach(bool mirror in new[]{false,true})
            {
                bool released=demo.Streets.ValidationReceding(mirror);
                Report($"RELEASE mirror={mirror} clear={released}");
                clear &= released;
            }
            foreach(bool bus in new[]{false,true})
            foreach(bool reverse in new[]{false,true})
            foreach(float distance in new[]{1.6f,5.5f,38f})
            {
                var test=demo.Streets.ValidationVehicle(bus,reverse,distance);
                Report($"YIELD bus={bus} returning={reverse} approach={distance:F1}m " +
                    $"separation={test.separation:F3}m clear={test.passed:F2}m wait={test.held:F2}s " +
                    $"braked={test.braked} stoppedOnRoad={test.onRoad} " +
                    $"noseAtStop={test.stop?.ToString("F2")??"rolling"} reserved={test.reserved} released={test.released}");
                clear &= test.separation>.2f && test.passed>.45f && test.onRoad==0 &&
                    test.reserved>0 && test.released &&
                    (distance<2 ? test.held>0 : test.held==0 && test.braked==(distance<10)) &&
                    (distance!=5.5f || test.stop.HasValue && test.stop.Value>=2.299f);
            }
            var day=app.World.Day;
            try
            {
                app.World.Day+=.5;
                await Frames(72);
                var view=demo.Streets;
                int seen=0,crossed=0,waiting=0,hits=0;
                for(int i=0;i<180;i++)
                {
                    view.Tick(nav,demo.CityMaps,view.Site,angle,.1f,view.Town,.1f);
                    foreach(var r in view.Residents)
                    {
                        if(!r.Drawn || r.AtWork!=null || r.AtCourt || r==view.Keeper)continue;
                        seen++;
                        if(r.Feet.y>=.103f)continue;
                        crossed++;
                        if(r.Motion!=TownStreetMotion.Walk)waiting++;
                        if(view.ValidationVehicleGap(r.Position)<0)hits++;
                    }
                }
                Report($"NIGHT active={view.Town.IsNight} seen={seen} vehicles={view.Riders.Count} " +
                    $"crossing={crossed} stoppedOnRoad={waiting} inVehicle={hits}");
                Shot("crowd-night");
                clear &= view.Town.IsNight && seen>0 && waiting==0 && hits==0;
            }
            finally { app.World.Day=day; }
            Check(clear,"vehicle and pedestrian conflict or blocked crossing");
            Check(junction && urban,"overlapping, stalled or missing pedestrians, step discontinuity or allocation");
        }

        // Alternate short and long frames. A truck arriving after commitment
        // must not pull someone out of the road, and releasing a queue must
        // never restore the unapplied fraction of a previous frame.
        static void CheckKerbHolds()
        {
            var route=new TownCrowdRoute(new[]
                {
                    new Vector2(-20,0),new Vector2(0,0),new Vector2(0,8),new Vector2(20,8)
                },TownDistrict.Housing,0,0,null,true,
                new[]{false,false,true,false},new[]{(0f,0f),(.275f,.275f),(.27f,.27f),(.275f,.275f)});
            var steps=new[]{.16f,.015f,.04f,.08f};
            Check(Mathf.Abs(route.PavementLength-40)<.001f && route.PavementPosition(21)==29,
                "a crossing occupies a scheduled doorstep");
            route.SampleLocal(15,1,out _,out var direction,out _);
            Check(direction.x>.999f,"a straight approach faces the upcoming turn");
            var block=new TownCrowdRoute(new[]{Vector2.zero,new Vector2(18,0),new Vector2(36,0),new Vector2(36,10)},
                TownDistrict.Housing,0,0,null,true,null,new[]{(0f,0f),(.275f,.275f),(.275f,.275f),(.275f,.275f)},new[]{false,true,false,false});
            block.SampleLocal(18,1,out var first,out _,out _);
            block.SampleLocal(18,-1,out var second,out _,out _);
            Check(Vector2.Distance(first,second)>.54f,"opposing lanes converge at an interior A* sample");
            block.SampleLocal(36,1,out var bend,out _,out _);
            Check(bend==new Vector2(36,0),"cut the corner at a pavement boundary");
            // A skew corner limits how fast the lanes can separate, not
            // how far apart they can be several metres inside the same cell.
            var skew=new TownCrowdRoute(new[]{Vector2.zero,new Vector2(18,0),new Vector2(36,0)},
                TownDistrict.Housing,0,0,null,true,null,new[]{(0f,0f),(.06f,.275f),(.06f,.275f)},
                new[]{false,true,false});
            skew.SampleLocal(TownCrowdRoute.FootwayTaper,1,out var edgeLane,out _,out _);
            skew.SampleLocal(7,1,out var middleLane,out _,out _);
            Check(Mathf.Abs(edgeLane.y+.06f)<.001f && Mathf.Abs(middleLane.y+.275f)<.001f,
                "a skew corner clips a whole block or opens too far at its edge");
            int cases=0;
            foreach(bool returning in new[]{false,true})
            foreach(bool late in new[]{false,true})
            foreach(float delay in new[]{0f,.72f})
            {
                var r=new TownCrowdResident(site,0,null,route,56,false,1,3);
                float sign=returning?-1:1, edge=returning?28:20;
                float time=0, previous=edge-.65f*sign;
                int holds=0;
                for(int i=0;i<90;i++)
                {
                    float dt=steps[i%steps.Length];
                    time+=dt;
                    if(!late && i<57)r.TrafficWait+=dt*delay;
                    float travel=edge+sign*((time-r.TrafficWait)*r.Stride-.65f);
                    if(i<57 && (!late || (previous-edge)*sign>.07f) &&
                        r.WaitAtKerb(previous,ref travel,returning,dt))
                    {
                        Check(travel==edge,"stopped inside a zebra");
                        holds++;
                    }
                    float progress=(travel-previous)*sign;
                    Check(progress>=-.001f && progress<=r.Stride*dt+.001f,"kerb slide or skipped step");
                    previous=travel;
                }
                Check((late ? holds==0 : holds>0) && (previous-edge)*sign>.5f,"invalid hold or blocked exit");
                cases++;
            }
            Report($"KERB {cases} variable timestep approaches, both directions, with and without queueing");
        }

        // Use a transverse cut through the surveyed arc, in the active city's
        // metre coordinates. Check the actual two-way A* edges separately from
        // the selected trips and from observed people walking through the cut.
        sealed class JunctionGate
        {
            readonly CityStreetJoin join;
            readonly CityStreetPaving owner;
            readonly CityPoint centre,axis;
            readonly int[] links=new int[2],trips=new int[2],inbound=new int[2],outbound=new int[2];
            int invalid;

            internal JunctionGate(LivingCitySurface view,CityStreetJoin survey)
            {
                join=survey;
                Check(join.B==view.Site.Key,"gate survey needs the B coordinate frame");
                var path=join.PathB;
                double length=0;
                for(int i=1;i<path.Length;i++)length+=CityPoint.Distance(path[i-1],path[i]);
                CityPoint Along(double d)
                {
                    for(int i=1;i<path.Length;i++)
                    {
                        double span=CityPoint.Distance(path[i-1],path[i]);
                        if(d<=span && span>0)return CityPoint.Lerp(path[i-1],path[i],d/span);
                        d-=span;
                    }
                    return path[path.Length-1];
                }
                centre=Along(length*.5);
                axis=(Along(length*.5+.4)-Along(length*.5-.4)).Normalized;
                owner=view.ValidationSheet(join.A)?.ValidationBake(join.IntoA.Apply(centre));
                Check(owner!=null,"missing owner sheet at pedestrian gate");
                foreach(var (a,b) in view.ValidationPedestrianPaths.ValidationWalkEdges())
                {
                    int side=Side(a,b,out _);
                    if(side>=0)links[side]++;
                }
                const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                var start=typeof(TownCrowdResident).GetField("start",flags);
                var end=typeof(TownCrowdResident).GetField("end",flags);
                foreach(var pathTaken in view.ValidationPedestrianPaths.Routes)
                {
                    int mask=0;
                    pathTaken.SampleLocal(0,0,out var before,out _,out _);
                    for(float d=.2f;d<pathTaken.Length+.2f;d+=.2f)
                    {
                        pathTaken.SampleLocal(Mathf.Min(d,pathTaken.Length),0,out var at,out _,out _);
                        int side=Side(before,at,out _);
                        if(side>=0 && (mask&(1<<side))==0)
                        {
                            mask|=1<<side;
                            int assigned=0,active=0,through=0;
                            float lo=pathTaken.Length,hi=0;
                            foreach(var r in view.Residents)
                            {
                                if(r.Route!=pathTaken)continue;
                                assigned++;
                                if(r.AtWork!=null || r.AtCourt || r==view.Keeper)continue;
                                active++;
                                float a=(float)start.GetValue(r),b=(float)end.GetValue(r);
                                lo=Mathf.Min(lo,Mathf.Min(a,b)); hi=Mathf.Max(hi,Mathf.Max(a,b));
                                if(Mathf.Min(a,b)<d-.1f && Mathf.Max(a,b)>d-.1f)through++;
                            }
                            Report($"TRIP side={side} route={view.ValidationPedestrianPaths.Routes.IndexOf(pathTaken)} " +
                                $"at={d-.1f:F2}/{pathTaken.Length:F2}m assigned={assigned} inStreet={active} " +
                                $"doorsteps={lo:F2}..{hi:F2}m serving={through}");
                        }
                        before=at;
                    }
                    for(int i=0;i<2;i++) if((mask&(1<<i))!=0)trips[i]++;
                }
            }

            int Side(Vector2 a,Vector2 b,out bool towardsB)
            {
                var u=new CityPoint(a.x,a.y)-centre;
                var v=new CityPoint(b.x,b.y)-centre;
                double s=CityPoint.Dot(u,axis),t=CityPoint.Dot(v,axis);
                towardsB=t>s;
                if((s<0)==(t<0))return -1;
                var hit=CityPoint.Lerp(u,v,s/(s-t));
                double offset=CityPoint.Dot(hit,axis.Perp);
                if(Math.Abs(offset)>join.HalfB+.5)return -1;
                if(owner.ValidationRoad(join.IntoA.Apply(centre+hit))!=2){invalid++;return -1;}
                return offset>0?0:1;
            }

            internal void Observe(Vector3 before,Vector3 after)
            {
                int side=Side(new Vector2(before.x,before.z),new Vector2(after.x,after.z),out bool towardsB);
                if(side>=0)(towardsB?inbound:outbound)[side]++;
            }

            internal void Write()
            {
                Report($"GATE {join.A}/{join.B} centreB={centre} axis={axis} half={join.HalfB:F2}m left/right " +
                    $"twoWay={links[0]}/{links[1]} routes={trips[0]}/{trips[1]} toB={inbound[0]}/{inbound[1]} " +
                    $"toA={outbound[0]}/{outbound[1]} offPavement={invalid}");
                Check(links[0]>0 && links[1]>0 && invalid==0,"invalid or disconnected pedestrian link");
            }
        }

        // Sample shared sidewalks once. Count distinct routes in each 4 m cell,
        // without counting a bend in the same route twice.
        static void CountSharedPavement(LivingCitySurface view)
        {
            var uses=new Dictionary<(int,int),int>();
            var cells=new HashSet<(int,int)>();
            int sum=0;
            foreach(var path in view.Residents.Select(r=>r.Route).Distinct())
            {
                cells.Clear();
                for(float s=0;s<path.Length;s+=.5f)
                {
                    path.SampleLocal(s,0,out var at,out _,out _);
                    cells.Add((Mathf.FloorToInt(at.x/4),Mathf.FloorToInt(at.y/4)));
                }
                foreach(var cell in cells)
                {
                    uses.TryGetValue(cell,out int n);
                    uses[cell]=n+1;
                    sum++;
                }
            }
            Report($"ROUTES site={view.Site.Key} E{view.Plan.Era} A*={view.RouteSearches}/{view.RoutedPaths} " +
                $"residents={view.ResidentCount} 4m cells={uses.Count} references={sum} busiest={uses.Values.Max()}");
        }

        static bool SampleFootTraffic(string id,LivingCitySurface view,float angle,JunctionGate gate=null,int expected=240)
        {
            CountSharedPavement(view);
            const int samples=300;
            const float dt=.10f;
            int n=view.ResidentCount;
            var last=new Vector3[n];
            var velocity=new Vector3[n];
            var onScreen=new bool[n];
            var moving=new bool[n];
            var stuck=new int[n];
            var groups=new int[n];
            var together=new int[n*n];
            var previousTravel=new float[n];
            var times=new double[samples];
            int seen=0,walk=0,hits=0,overlap=0,atRest=0,longest=0,longestStop=0,reverse=0;
            int crossed=0,waiting=0,maxGroup=0,overlapRest=0,overlapShared=0,overlapFacing=0;
            int reported=8;
            int pinched=0,continuous=0,inVehicle=0,nearVehicle=0;
            static float Separation(TownCrowdRoute path,float d)
            {
                path.SampleLocal(d,1,out var a,out _,out _);
                path.SampleLocal(d,-1,out var b,out _,out _);
                return Vector2.Distance(a,b);
            }
            float jump=0;
            long bytes=0;
            for(int tick=-30;tick<samples;tick++)
            {
                long mem=GC.GetAllocatedBytesForCurrentThread();
                long start=System.Diagnostics.Stopwatch.GetTimestamp();
                view.Tick(nav,demo.CityMaps,view.Site,angle,dt,view.Town,dt);
                long end=System.Diagnostics.Stopwatch.GetTimestamp();
                if(tick<0)continue;
                bytes+=GC.GetAllocatedBytesForCurrentThread()-mem;
                times[tick]=(end-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                Check(view.ResidentCount==n,"census changed during crowd sample");
                for(int i=0;i<n;i++)
                {
                    var r=view.Residents[i];
                    bool visible=r.Drawn && r.AtWork==null && !r.AtCourt && r!=view.Keeper &&
                        view.Frame.Viewport.Contains(view.Frame.Screen(r.Feet+Vector3.up*.8f));
                    bool walking=r.Motion==TownStreetMotion.Walk;
                    var delta=r.Feet-last[i];
                    bool step=visible && onScreen[i];
                    if(step)
                    {
                        if(delta.sqrMagnitude>=.4f*.4f && delta.magnitude>jump)
                        {
                            Report($"STEP {id} tick={tick} delta={delta.magnitude:F3}m from={last[i]} to={r.Feet} "+
                                view.ValidationStep(i,previousTravel[i]));
                        }
                        jump=Mathf.Max(jump,delta.magnitude);
                        gate?.Observe(last[i],r.Feet);
                        // A right-angle corner is not a reversal.
                        float dot=Vector3.Dot(delta,velocity[i]);
                        if(walking && moving[i] && dot<-.001f &&
                            dot*dot>.64f*delta.sqrMagnitude*velocity[i].sqrMagnitude)reverse++;
                    }
                    stuck[i]=step && walking && delta.sqrMagnitude<.0001f ? stuck[i]+1 : 0;
                    longestStop=Math.Max(longestStop,stuck[i]);
                    previousTravel[i]=view.ValidationTravel(i);
                    last[i]=r.Feet;
                    velocity[i]=step && walking && moving[i] ? delta : default;
                    onScreen[i]=visible;
                    moving[i]=walking;
                    if(!visible)
                    {
                        Array.Clear(together,i*n,i);
                        continue;
                    }
                    seen++;
                    if(walking)walk++;
                    if(r.Feet.y<.103f)
                    {
                        crossed++;
                        if(!walking)waiting++;
                        float gap=view.ValidationVehicleGap(r.Position);
                        if(gap<2)nearVehicle++;
                        if(gap<0)inVehicle++;
                    }
                    groups[i]=1;
                    bool close=false;
                    for(int j=0;j<i;j++)
                    {
                        int key=i*n+j;
                        float d=onScreen[j] ? (r.Feet-last[j]).sqrMagnitude : float.MaxValue;
                        if(d<4f){groups[i]++;maxGroup=Math.Max(maxGroup,++groups[j]);}
                        if(d>=.38f*.38f){together[key]=0;continue;}
                        longest=Math.Max(longest,++together[key]);
                        if(together[key]==20 || together[key]==30)
                            Report($"PAIR {id} tick={tick} span={dt*together[key]:F1}s d={Mathf.Sqrt(d):F3}m " +
                                $"first={view.ValidationWalker(i)} second={view.ValidationWalker(j)}");
                        if(d<.23f*.23f)
                        {
                            overlap++;
                            if(!moving[j] || !walking)overlapRest++;
                            if(r.Route==view.Residents[j].Route)overlapShared++;
                            if(Vector3.Dot(delta,velocity[j])<0)overlapFacing++;
                            float at=view.ValidationTravel(i);
                            if(Separation(r.Route,at)<.23f)
                            {
                                pinched++;
                                if(Separation(r.Route,at-1)<.23f && Separation(r.Route,at+1)<.23f)continuous++;
                            }
                        }
                        if(!moving[j] || !walking)atRest++;
                        close=true;
                    }
                    if(close)hits++;
                    maxGroup=Math.Max(maxGroup,groups[i]);
                }
                if(maxGroup>reported)
                {
                    reported=maxGroup;
                    for(int i=0;i<n;i++)
                    {
                        if(!onScreen[i] || groups[i]!=maxGroup)continue;
                        Report($"QUEUE {id} tick={tick} size={maxGroup} centre={view.ValidationWalker(i)}");
                        break;
                    }
                }
            }
            Array.Sort(times);
            Report($"CROWD {id} seen={seen} average={seen/(float)samples:F1} walk={walk} close={hits} " +
                $"({100.0*hits/Math.Max(1,seen):F2}%) overlapPairs={overlap} stationaryPairs={atRest} " +
                $"maxClose={longest*dt:F1}s maxStillWalk={longestStop*dt:F1}s reverse={reverse} " +
                $"group2m={maxGroup} crossing={crossed} stoppedOnRoad={waiting} maxStep={jump:F3}m/{dt}s " +
                $"tick={times[150]:F3}/{times[285]:F3}ms alloc={bytes}B " +
                $"overlapRest={overlapRest} onSameTrip={overlapShared} headOn={overlapFacing} " +
                $"narrowAtFoot={pinched} narrowBothEnds={continuous} " +
                $"vehicles={view.Riders.Count} nearVehicle={nearVehicle} inVehicle={inVehicle}");
            view.ReportQueues(id,Report);
            return view.RoutedPaths<=22 && n==expected && seen>10*samples && walk>.55f*seen && hits<.022f*seen &&
                overlap<.007f*seen && maxGroup<=8 && longest*dt<3 && longestStop*dt<1.6f &&
                jump<.40f && waiting==0 && inVehicle==0 && (view.Plan.Era<5 || crossed>0) && bytes==0;
        }
    }
}
#endif
