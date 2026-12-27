// -cityMode Battle -battleMotion. Track individual files through live orders,
// collisions, casualties and a tactical pause in the standalone player.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        internal bool FixedReviewClock,InjectStall;
        internal int InjectedStalls;
        internal float PeakStep;
        partial void SampleReviewClock(ref float seconds)
        {
            if(FixedReviewClock)seconds=Time.captureDeltaTime;
            if(InjectStall)
            {
                InjectStall=false;
                seconds=.10f;
                InjectedStalls++;
            }
        }
        internal sealed class MotionReview
        {
            struct Sample
            {
                internal Vector2 Place,Velocity;
                internal float Direction,At;
                internal Vector4 Pose;
                internal int Frame;
            }

            readonly Dictionary<int,Sample> previous=new();
            readonly Dictionary<int,(Vector3 p,float t,int f)> anchors=new();
            int flags,tools,unsteady,backwards,walks,badRows;
            float flagPeak,toolPeak,rootPeak;
            void Track(Transform tr,float scale,float at,int type)
            {
                if(!tr.gameObject.activeInHierarchy)return;
                int id=tr.GetInstanceID();
                if(anchors.TryGetValue(id,out var prior) && frame==prior.f+1 && at>prior.t)
                {
                    float speed=Vector3.Distance(tr.position,prior.p)/(scale*(at-prior.t));
                    if(type==0){flagPeak=Mathf.Max(speed,flagPeak);if(speed>11.5f)flags++;}
                    else if(type==1){toolPeak=Mathf.Max(speed,toolPeak);if(speed>11.5f)tools++;}
                    else {rootPeak=Mathf.Max(speed,rootPeak);if(speed>11.5f)unsteady++;}
                }
                anchors[id]=(tr.position,at,frame);
            }
            readonly MaterialPropertyBlock pose=new();
            int frame,tracked,still,steps,turns,jerks,pausedMotion,blended,legs,crowded,peakPairs;
            float longest,fastest,largest,peakTurn;
            string where;

            internal void Observe(TownBattlefieldView battle)
            {
                frame++;
                float at=battle.Sim.Elapsed;
                int pairs=battle.CountCompressedPairs();
                crowded+=pairs;
                peakPairs=Math.Max(peakPairs,pairs);
                foreach(var row in battle.regiments.Values)
                {
                    var unit=row.Unit;
                    if(!unit.IsAlive)continue;
                    if(row.BannerGo)Track(row.BannerGo.transform,battle.scale,at,0);
                    if(row.UsesVehicles)
                    {
                        if(unit.Domain==EeDomain.Land)
                            foreach(var vehicle in row.Vehicles)Track(vehicle.transform,battle.scale,at,1);
                        continue;
                    }
                    for(int n=0;n<unit.VisualModels;n++)
                    {
                        var actor=row.Soldiers[n];
                        if(!actor.gameObject.activeInHierarchy)continue;
                        var file=row.Stations[n];
                        Track(actor.transform,battle.scale,at,2);
                        int id=actor.GetInstanceID();
                        actor.GetComponent<MeshRenderer>().GetPropertyBlock(pose);
                        var now=new Sample{At=at,Place=file.Position,Direction=row.File[n].Yaw,
                            Pose=pose.GetVector("_HanPose"),Frame=frame};
                        if(now.Pose.w==0 && (now.Pose.x>=HanTownVillager.PoseAtlas.height ||
                            now.Pose.y>=HanTownVillager.PoseAtlas.height))badRows++;
                        if(previous.TryGetValue(id,out var last) && last.Frame==frame-1)
                        {
                            float dt=at-last.At;
                            Vector2 move=now.Place-last.Place;
                            float metres=move.magnitude;
                            float degrees=Mathf.Abs(Mathf.DeltaAngle(last.Direction,now.Direction));
                            if(dt<=0)
                            {
                                still++;
                                if(metres>.0001f || degrees>.003f || last.Pose!=now.Pose)pausedMotion++;
                            }
                            else
                            {
                                tracked++;
                                now.Velocity=move/dt;
                                float speed=metres/dt;
                                float turn=degrees/dt;
                                float limit=unit.Mounted ? 10f : unit.IsHeavyArtillery ? 4.2f : 6.9f;
                                if(speed>1.25f && unit.Action is RtsUnitAction.Marching or RtsUnitAction.Flanking or
                                    RtsUnitAction.Charging or RtsUnitAction.Routing)
                                {
                                    walks++;
                                    float a=now.Direction*Mathf.Deg2Rad;
                                    if(Vector2.Dot(new Vector2(Mathf.Sin(a),Mathf.Cos(a)),now.Velocity)<-speed*.5f)backwards++;
                                }
                                if(speed>limit+.05f)steps++;
                                if(turn>425)turns++;
                                if(speed>1 && Vector2.Dot(now.Velocity,last.Velocity)<-1f)jerks++;
                                if(speed>.65f && !actor.HasWallPose && !unit.IsHeavyArtillery)
                                {
                                    legs++;
                                    if(now.Pose.w==0 && now.Pose.z>.001f && now.Pose.z<.999f)blended++;
                                }
                                if(speed>fastest)
                                    where=$"{unit.UnitId}/{n}/{unit.Action}@{at:F3} {last.Place}->{now.Place}";
                                longest=Mathf.Max(longest,metres);
                                fastest=Mathf.Max(fastest,speed);
                                largest=Mathf.Max(largest,degrees);
                                peakTurn=Mathf.Max(peakTurn,turn);
                            }
                        }
                        previous[id]=now;
                    }
                }
            }

            internal string Summary=>$"samples={tracked} paused={still} pauseDrift={pausedMotion} maxMetres={longest:F4} maxSpeed={fastest:F2} maxYaw={largest:F2} yawRate={peakTurn:F1} overspeed={steps} spins={turns} reversals={jerks} interpolated={blended}/{legs} collisions={crowded} peakPairs={peakPairs} roots={unsteady}/{rootPeak:F2} flags={flags}/{flagPeak:F2} equipment={tools}/{toolPeak:F2} backpedal={backwards}/{walks} missingRows={badRows} at={where}";
            internal bool Passed=>tracked>10000 && still>50 && pausedMotion==0 && steps==0 && turns==0 &&
                flags==0 && tools==0 && unsteady==0 && badRows==0 && peakPairs==0 &&
                walks>0 && backwards<walks*.035f && jerks==0 && legs>1000 && blended>legs*.92f;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckFormationMotion(TownSite peer)
        {
            int clockCases=0;
            foreach(int fps in new[]{30,60,120})
            foreach(float rate in new[]{.25f,.5f,1f,2f,3f})
            {
                var clock=new TownBattlefieldView.BattleTimeline();
                float dt=1f/fps,step=rate*dt;
                for(int i=0;i<20;i++)Check(Mathf.Abs(clock.Advance(dt,rate,true)-step)<.00001f,"steady clock drift");
                float total=clock.Advance(.1f,rate,true),peak=total;
                for(int i=0;i<2*fps;i++)
                {
                    float t=clock.Advance(dt,rate,true);
                    peak=Mathf.Max(peak,t);
                    total+=t;
                }
                Check(peak<=step*1.55f && Mathf.Abs(total-(2*rate+Mathf.Min(.16f,.1f*rate)))<.0001f,"hitch made battle skip time");
                clock.Advance(.10f,rate,true);
                Check(clock.Advance(.1f,rate,false)==0 && Mathf.Abs(clock.Advance(dt,rate,true)-step)<.0001f,"catch-up after pause");
                clockCases++;
            }
            Report($"BATTLE-CLOCK stalled=100ms rates=30/60/120 cases={clockCases} timeRecovered=true pauseDebt=0");
            int hz=60;
            var args=Environment.GetCommandLineArgs();
            int hzArg=Array.IndexOf(args,"-motionHz");
            if(hzArg>=0)hz=Mathf.Clamp(int.Parse(args[hzArg+1]),15,120);
            Time.captureFramerate=hz;
            Application.targetFrameRate=hz;
            app.SetFieldSaveTestPause(true);
            bool passed=true;
            bool stallTest=Array.IndexOf(args,"-motionHitches")>=0;
            foreach(var lesson in new[]{RtsFieldExercise.Combined,RtsFieldExercise.Powder,RtsFieldExercise.Spears})
            {
                var field=new TownArmyMapLayer.FieldBattleEncounter{
                    Tile=site.Tile,Location=site.Location,AttackerRealm=peer.City.Realm,DefenderRealm=site.City.Realm,
                    Exercise=lesson,Theater=EeBattleTheater.Land};
                demo.OpenFieldBattle(field);
                try
                {
                    var battle=demo.ActiveFieldBattle;
                    var sim=battle.Sim;
                    var audit=new TownBattlefieldView.MotionReview();
                    battle.FixedReviewClock=Array.IndexOf(args,"-motionLive")<0;
                    var unit=sim.Units.First(u=>u.Side==0 && u.Arm==RtsArmType.Infantry);
                    float pixels=Mathf.PI*2/app.World.Width/battle.RadiansPerMetre;
                    float x=unit.X,z=unit.Z;
                    bool combined=lesson==RtsFieldExercise.Combined;
                    await CentreOn(battle.OffsetMetres(combined?x+4:0,combined?z:0),pixels*(combined?54:lesson==RtsFieldExercise.Powder?20:42));
                    battle.SpeedMultiplier=1;
                    battle.Paused=false;
                    int f=0;
                    float priorTime=sim.Elapsed;
                    bool Advance()
                    {
                        audit.Observe(battle);
                        battle.PeakStep=Mathf.Max(battle.PeakStep,sim.Elapsed-priorTime);
                        priorTime=sim.Elapsed;
                        if(stallTest && (f==hz || f==hz*3 || f==hz*5 || f==hz*10 || f==hz*11))
                            battle.InjectStall=true;
                        if(combined)
                        {
                            if(f==0)sim.IssueMoveOrder(unit.UnitId,x+10,z);
                            if(f==hz*2)sim.IssueMoveOrder(unit.UnitId,x-2,z+2);
                            if(f==hz*3)sim.IssueMoveOrder(unit.UnitId,x+8,z-3);
                        }
                        if(f==hz*4)battle.Paused=true;
                        if(f==hz*4+hz/3)battle.Paused=false;
                        if(f==hz*9)battle.SpeedMultiplier=2;
                        f++;
                        return false;
                    }
                    if(hz==30)await RecordSound("motion-"+lesson,hz*13,Advance);
                    else while(f<hz*13)
                    {
                        await Awaitable.NextFrameAsync();
                        Check(true,"motion capture");
                        CaptureBattleFrame("motion-"+lesson,f);
                        Advance();
                    }
                    Report($"MOTION {lesson} hz={hz} time={sim.Elapsed:F3} contacts={sim.ContactSerial} "+audit.Summary);
                    if(stallTest)
                    {
                        Report($"STALL {lesson} count={battle.InjectedStalls} peakSimulatedStep={battle.PeakStep:F5}s");
                        Check(battle.InjectedStalls==5 && battle.PeakStep<=3.1f/hz,"stalled frame consumed multiple strides");
                    }
                    Shot("motion-"+lesson);
                    passed&=audit.Passed;
                }
                finally {demo.CloseFieldBattle(false);}
                await Frames(4);
            }
            Check(passed,"soldier motion discontinuity or unblended walking pose");
        }
    }
}
#endif
