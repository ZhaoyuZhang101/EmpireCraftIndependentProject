// Included only in the disposable siege player. All positions are the same
// local metre-space samples used by the art and picking passes.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal sealed class WatchAudit
        {
            internal readonly HashSet<(int,long,int,int)> Seen=new();
            internal int Samples,Drill,Campaign,Gate,Climbs,Entries,Paused;
            internal float Speed,Turn,MaxStep;
            internal string Error;
        }
        internal WatchAudit WatchProbe;

        internal IEnumerable<CityPoint> WatchPosts=>gatePosts.Keys;

        partial void ObserveWatch()
        {
            var audit=WatchProbe;
            if(audit==null)return;
            audit.Seen.Clear();
            foreach(var figure in militaryFigures)
            {
                var id=figure.soldier.Identity;
                if(!audit.Seen.Add(id) || figure.soldier.Slot>=figure.soldier.Present)
                    audit.Error??="duplicate or departed soldier "+id;
                if(!currentWatch.TryGetValue(id,out var next) || Vector3.Distance(figure.feet,next.Feet)>.0005f)
                    audit.Error??="rendered guard differs from tracked feet "+id;
                if(!previousWatch.TryGetValue(id,out var prior) || prior.Duty!=next.Duty || prior.Station!=next.Station)continue;
                float step=Vector3.Distance(figure.feet,prior.Feet);
                float turn=Mathf.Abs(Mathf.DeltaAngle(prior.Yaw,next.Yaw));
                if(!(step<=streetDelta*3.91f+.0005f && turn<=streetDelta*360.1f+.002f))
                    audit.Error??=$"guard jump {id} {next.Duty} from={prior.Feet} to={figure.feet} yaw={turn} dt={streetDelta}";
                if(streetDelta<=0)
                {
                    audit.Paused++;
                    if(step!=0 || turn>.0001f || prior.Walk!=next.Walk)audit.Error??="guard advanced on pause "+id;
                }
                else
                {
                    audit.Speed=Mathf.Max(audit.Speed,step/streetDelta);
                    audit.Turn=Mathf.Max(audit.Turn,turn/streetDelta);
                }
                float cycles=Mathf.Repeat(next.Walk-prior.Walk,1);
                if(Mathf.Abs(Mathf.DeltaAngle(360*cycles,360*step/GuardStride))>.2f)
                    audit.Error??="guard gait drift "+id;
                if(next.Duty==WatchDuty.Gate)
                {
                    audit.Gate++;
                    if(step>.0001f)audit.Error??="sentry slid at gate "+id;
                }
                if(next.Duty==WatchDuty.Wall || next.Duty==WatchDuty.Storm)
                {
                    if(prior.File!=next.File)audit.Error??="guard changed stair or ladder "+id;
                    if(Exercising)audit.Drill++;
                    else audit.Campaign++;
                    if(next.Feet.y>prior.Feet.y+.001f)audit.Climbs++;
                    if(next.InPassage && !prior.InPassage)audit.Entries++;
                    if(lastStage<3 && front!=null)
                    {
                        var course=lastStage==0?plan.Layout.WallAt(contact.Centre):default;
                        int tier=course.TierOf(Tier(front));
                        float wall=CityStreetRampartArt.Width(tier)*.5f;
                        float side=Vector3.Dot(next.Feet-next.Station,P(contact.Outside));
                        float height=CityStreetRampartArt.Height(tier)*course.Height;
                        if(next.Feet.y<height-.01f && (next.Duty==WatchDuty.Wall?side> -wall:side<wall))
                            audit.Error??=$"soldier inside masonry {id} {next.Duty} depth={side} height={next.Feet.y}";
                    }
                }
                audit.Samples++;
                audit.MaxStep=Mathf.Max(audit.MaxStep,step);
            }
        }

        // A detached watch follows the real patrol and gate code. Reserve the
        // portal before crossing, release it, then request closure mid-step.
        // Repeat at several presentation rates and insist on a full reversal.
        internal string CheckWatchSteps()
        {
            var roll=new List<TownSoldier>();
            TownWallDefense.PresentInfantry(site.City,site.Key,site.Tile,roll,8);
            if(roll.Count<3)throw new InvalidOperationException("guard fixture needs a live roll");
            int samples=0,turns=0,waits=0,freezes=0;
            float fastest=0;
            foreach(int hz in new[]{15,30,60,144})
            {
                var test=new LivingCitySurface(this){site=site,plan=plan};
                var door=new GatePassage(default,new CityPoint(0,1),0,5.5,6.7);
                test.reservationsAtGates.Add(door);
                test.closedSides=door.Bit;
                var path=new TownCrowdRoute(new[]{new Vector2(0,-4),new Vector2(0,10)},TownDistrict.Housing,0,0,null,false);
                var arriving=new GuardTrack{Duty=WatchDuty.Patrol,Route=path,Travel=4};
                if(!test.PatrolStep(ref arriving,false,out var safe,out _) || safe.z>= -1.64f)
                    throw new InvalidOperationException("patrol spawned inside a closed gate");
                var watch=new GuardTrack{Duty=WatchDuty.Patrol,Route=path};
                bool entered=false,exited=false,released=false,reversed=false;
                int still=0;
                for(int n=0;n<hz*23;n++)
                {
                    float dt=test.streetDelta=n%37==0?0:1f/hz;
                    var before=watch;
                    if(!test.PatrolStep(ref watch,false,out var goal,out var facing))
                        throw new InvalidOperationException("lost night patrol");
                    test.PlaceWatch(roll[0],ref watch,goal,facing,1.65f);
                    if(!before.Placed)continue;
                    var point=new CityPoint(watch.Feet.x,watch.Feet.z);
                    float step=Vector3.Distance(watch.Feet,before.Feet);
                    float turn=Mathf.Abs(Mathf.DeltaAngle(before.Yaw,watch.Yaw));
                    if(step>dt*1.651f+.00001f || turn>360.1f*dt+.001f)
                        throw new InvalidOperationException($"patrol jump at {hz} Hz, {step} m, {turn} degrees");
                    if(dt==0)
                    {
                        if(step!=0 || turn>.0001f || watch.Walk!=before.Walk)
                            throw new InvalidOperationException("paused patrol moved");
                        freezes++;
                    }
                    else fastest=Mathf.Max(fastest,step/dt);
                    if(!released)
                    {
                        if(door.Inside(point,.39f))throw new InvalidOperationException("patrol crossed a closed gate");
                        if(dt>0 && step<.00001f && ++still>=hz/2){test.closedSides=0;released=true;waits++;}
                    }
                    else if(!entered && door.Inside(point,.39f)){test.closedSides=door.Bit;entered=true;}
                    else if(entered && !door.Inside(point,.39f) && point.Y>0)exited=true;
                    if(exited && point.Y<7.5 && watch.Travel>path.Length){turns++;reversed=true;break;}
                    samples++;
                }
                if(!reversed)throw new InvalidOperationException($"patrol stuck at {hz} Hz");
                // A disappearing first company must not transfer its motion
                // or renumber a surviving post. The reserve fills the vacancy.
                test.BeginWatchFrame();
                test.duty.AddRange(roll);
                var oldFile=new GuardTrack{Duty=WatchDuty.Storm,File=2};
                test.previousWatch[roll[2].Identity]=oldFile;
                test.besiegers.Add(roll[0]);
                test.besiegers.Add(roll[2]);
                test.MatchWallFiles(test.besiegers,2,WatchDuty.Storm,Vector3.zero,test.ladderFiles,4);
                if(test.ladderFiles[2]!=1)throw new InvalidOperationException("casualty displaced a climbing unit");
                test.ClaimWatch(WatchDuty.Gate,default,0);
                var survivor=test.ClaimWatch(WatchDuty.Gate,default,1);
                test.BeginWatchFrame();
                test.duty.RemoveAt(0);
                test.nextGuard=0;
                var fresh=test.ClaimWatch(WatchDuty.Gate,default,0);
                if(test.ClaimWatch(WatchDuty.Gate,default,1).Identity!=survivor.Identity ||
                    test.WatchTrack(fresh,WatchDuty.Patrol,default).Placed)
                    throw new InvalidOperationException("lost guard post or inherited withdrawn soldier");
            }
            return $"PATROL rates=15,30,60,144 samples={samples} maxSpeed={fastest:F3} waits={waits} turns={turns} paused={freezes}";
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void BeginGuardMotion(LivingCitySurface town)
        {
            Report(town.CheckWatchSteps());
            town.WatchProbe=new LivingCitySurface.WatchAudit();
        }

        static void EndGuardMotion(LivingCitySurface town)
        {
            var a=town.WatchProbe;
            town.WatchProbe=null;
            Report($"GUARDS samples={a.Samples} drill={a.Drill} campaign={a.Campaign} sentries={a.Gate} climbing={a.Climbs} "+
                $"entries={a.Entries} maxStep={a.MaxStep:F4}m maxSpeed={a.Speed:F3}m/s maxTurn={a.Turn:F2}deg/s paused={a.Paused}");
            Check(a.Error==null,a.Error);
            Check(a.Drill>0 && a.Campaign>0 && a.Climbs>0 && a.Entries>0,"missing observed siege motion");
        }
    }
}
#endif
