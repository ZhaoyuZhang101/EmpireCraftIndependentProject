using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownBattlefieldView
    {
        // A company has one tactical anchor. Files have individual footprints
        // in the tangent plane. They yield to neighbours without pushing that
        // anchor, interfering with ballistics or advancing the simulation RNG.
        // Standards and engine crews occupy their own place in the ranks.
        // A change of file count or attack order must not move the pole or
        // the siege engine several metres in one rendered frame.
        struct GroundTrack
        {
            Vector2 at;
            bool ready;
            public Vector2 Follow(Vector2 target,float dt,float speed)
            {
                if(!ready){ready=true;at=target;}
                else if(dt>0)
                    at+=Vector2.ClampMagnitude((target-at)*(1-Mathf.Exp(-12*dt)),speed*dt);
                return at;
            }
        }

        // Turn the front gradually even when the AI changes target by 180
        // degrees. Heading is measured in the local plane before projection.
        static Vector2 Wheel(Vector2 previous,Vector2 desired,float rate,float seconds)
        {
            if(previous.sqrMagnitude<.5f)return desired;
            if(seconds<=0)return previous;
            float bearing=Mathf.Atan2(previous.x,previous.y)*Mathf.Rad2Deg;
            float target=Mathf.Atan2(desired.x,desired.y)*Mathf.Rad2Deg;
            float delta=Mathf.DeltaAngle(bearing,target)*(1-Mathf.Exp(-11*seconds));
            float a=(bearing+Mathf.Clamp(delta,-rate*seconds,rate*seconds))*Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a),Mathf.Cos(a));
        }

        sealed class RankStation
        {
            internal RtsUnit Unit;
            internal Vector2 Desired,Position,Axis;
            internal float Radius,HalfLength,Yaw;
            // Positions are in the battlefield tangent plane, never camera space.
            internal Vector2 Previous,Velocity,Foot,Display,Origin;
            internal float Heading,TargetHeading,StepLimit,Pace,Detour,Priority,Top;
            internal Vector2 Stride,LastMotion;
            internal bool InGuard;
            internal bool Placed;
            internal int Rank,Platoon,Next;
            internal bool Pike,Fixed;

            // Below 0.4 m/s relax the constraint so tiny adjustments settle.
            internal Vector2 Brake(Vector2 next)
            {
                float back=Vector2.Dot(next-Origin,LastMotion);
                return back<0 ? next-LastMotion*(back/Mathf.Max(.16f,LastMotion.sqrMagnitude)) : next;
            }
        }
        readonly List<RankStation> fieldRanks=new(192);
        readonly List<RankStation> fixedGuns=new(16);
        const int RankBins=32;
        const float RankStride=2.12f; // exceeds two horse half-lengths including radii
        readonly int[] rankHeads=new int[RankBins*RankBins];
        float lastRankTime=-1;

        void PrepareRanks(float played)
        {
            // A camera orbit or a pause must not relax the formation.
            if(lastRankTime==Sim.Elapsed)return;
            lastRankTime=Sim.Elapsed;
            fieldRanks.Clear();
            fixedGuns.Clear();
            foreach(var u in Sim.Units)
            {
                if(!u.IsAlive || !regiments.TryGetValue(u.UnitId,out var rv) || rv.UsesVehicles)continue;
                Vector2 fwd = new Vector2(u.FacingX, u.FacingZ);
                if (fwd.sqrMagnitude < 1e-4f) fwd = u.Side == 0 ? Vector2.right : Vector2.left;
                fwd.Normalize();
                fwd=Wheel(rv.Ahead,fwd,u.IsHeavyArtillery?58:u.Mounted?126:155,played);
                Vector2 right = new Vector2(-fwd.y, fwd.x);
                float yaw = FieldBearing(fwd.x, fwd.y, u.Z);

                // Preserve the tactical frontage when removing casualties.
                var spec = RtsFormationSpec.ForRegiment(u.SoldiersAlive, u.Arm);
                int aliveVis=SurvivingModels(rv,u,spec);
                // Re-centre the partial rear rank when a model leaves the
                // line. Keep the stride and the cavalry wedge of this tier.
                if(!u.IsGunpowderUnit && spec.ModelCount!=aliveVis)
                    spec=new RtsFormationSpec(spec.Tier,spec.Arm,spec.Columns,spec.Rows,aliveVis,
                        spec.LateralSpacing,spec.DepthSpacing,spec.DisplayName);
                AccountForDepartures(rv,u,aliveVis);
                u.VisualModels = aliveVis;
                PrepareFront(rv,u,spec,aliveVis);
                rv.Ahead=fwd;
                rv.RegimentYaw=yaw;
                rv.Layout=spec;
                // Resolve recoil and broken ranks before testing footprints.
                float disorder = u.Action == RtsUnitAction.Routing
                    ? 1.0f
                    : Mathf.Clamp01((1f - u.CohesionRatio) * 1.18f);
                float shockWave = u.RecentShockAge < 0.85f
                    ? Mathf.Sin(Mathf.Clamp01(u.RecentShockAge / 0.85f) * Mathf.PI)
                    : 0f;
                Vector2 shockVec = new Vector2(u.ShockDirX, u.ShockDirZ);
                if (shockVec.sqrMagnitude < 1e-4f) shockVec = -fwd;
                else shockVec.Normalize();

                for (int s = 0; s < aliveVis; s++)
                {
                    float lat, dep, extraYaw = 0f;
                    int rank = 0, platoon = 0;
                    bool isPikeSlot = false;
                    if (u.IsGunpowderUnit)
                    {
                        RtsGunpowderFormationLayout.SlotOffset(u, s, aliveVis, out lat, out dep, out rank, out platoon, out isPikeSlot, out extraYaw);
                    }
                    else
                    {
                        if (u.Formation == RtsFormation.Square && u.Arm == RtsArmType.Infantry)
                            RtsFormationSpec.SquareSlot(s, aliveVis, out lat, out dep, out extraYaw);
                        else
                        {
                            spec.SlotOffset(s, out lat, out dep);
                            if (u.Arm != RtsArmType.Artillery)
                            {
                                lat *= u.Mounted ? 1.12f : 1.32f;
                                dep *= u.Mounted ? 1.55f : 1.20f;
                            }
                            if (u.Arm == RtsArmType.Archer && !u.Mounted && aliveVis > 2)
                            {
                                // Offset successive ranks so the rear has firing lanes.
                                lat += (s / spec.Columns % 2 == 0 ? -.25f : .25f) * spec.LateralSpacing * 1.32f;
                                if (u.Action == RtsUnitAction.Skirmishing) lat *= 1.22f;
                            }
                        }
                    }
                    Vector2 pos = new Vector2(u.X, u.Z) + right * lat + fwd * dep;

                    // Seed the scatter from the company and file. Never re-roll on camera changes.
                    if ((disorder > 0.06f || shockWave > 0.01f) && !(u.Arm == RtsArmType.Artillery && (s == 0 || u.IsHeavyArtillery)))
                    {
                        uint h = (uint)(u.UnitId * 73856093 ^ (s + 1) * 19349663);
                        float r1 = ((h & 0x3FFu) / 1023f) * 2f - 1f;
                        float r2 = (((h >> 10) & 0x3FFu) / 1023f) * 2f - 1f;
                        float r3 = ((h >> 20) & 0x3FFu) / 1023f;
                        float weave = Mathf.Sin(Sim.Elapsed * (2.6f + r3 * 2.2f) + s * 1.9f + u.UnitId) * 0.24f;
                        float spread = u.Action == RtsUnitAction.Routing ? 1.75f : 1.28f;
                        float dAmt = disorder * disorder;
                        pos += right * ((r1 * spread + weave) * dAmt)
                             + fwd * ((r2 * spread * 0.88f - dAmt * 0.25f) * dAmt);
                        if (shockWave > 0.01f)
                            pos += shockVec * (shockWave * (0.48f + r3 * 0.68f));

                        if (u.Action == RtsUnitAction.Routing)
                        {
                            extraYaw += r1 * 24f + weave * 32f;
                        }
                        else if (disorder > 0.14f)
                        {
                            extraYaw += (r1 * 48f + weave * 36f) * disorder;
                        }
                    }

                    AlignFront(rv,u,s,fwd,right,ref pos,ref extraYaw);
                    var file=rv.Stations[s]??=new RankStation();
                    file.Unit=u;
                    file.Rank=rank;
                    file.Platoon=platoon;
                    file.Pike=isPikeSlot;
                    file.Fixed=u.IsHeavyArtillery || (u.Arm==RtsArmType.Artillery && s==0);
                    file.Radius=u.Mounted?.42f:.335f;
                    file.HalfLength=u.Mounted?.60f:0;
                    if(Encounter.Shore!=null)pos.x=Sim.ClampDomainX(u,pos.x);
                    file.Desired=pos;
                    if(file.Fixed)fixedGuns.Add(file);
                    file.TargetHeading=yaw+extraYaw;
                    if(!file.Placed)
                    {
                        file.Top=u.IsHeavyArtillery ? 3.35f : u.Mounted ? 9.45f : 6.25f;
                        file.Heading=file.TargetHeading;
                        file.Position=file.Foot=pos;
                    }
                    else file.Position=file.Foot;
                    file.Origin=file.Display;
                    file.Yaw=Mathf.DeltaAngle(yaw,file.Heading);
                    float angle=file.Yaw*Mathf.Deg2Rad;
                    file.Axis=u.Mounted ? fwd*Mathf.Cos(angle)-right*Mathf.Sin(angle) : fwd;
                    fieldRanks.Add(file);
                }
            }
            int substeps=Mathf.Max(1,Mathf.CeilToInt(played*40-.001f));
            float dt=played/substeps;
            for(int k=0;k<substeps;k++)StepFiles(dt);
            foreach(var file in fieldRanks)
            {
                var u=file.Unit;
                file.Position=file.Display;
                file.Previous=file.Origin;
                // A reversal inside a single frame skips the planted foot at
                // the turn. Brake along the previous direction for one step,
                // keeping the sideways component and rechecking clearance.
                if(played>0)
                {
                    file.Position=file.Brake(file.Position);
                    if(Encounter.Shore!=null)file.Position.x=Sim.ClampDomainX(file.Unit,file.Position.x);
                }
                file.StepLimit=played*file.Top;
                // The wheels of a formation have different paths. Face the
                // actual march while moving, then reform towards the target.
                float face=file.TargetHeading;
                if(!file.Fixed && file.Stride.sqrMagnitude>.64f &&
                    u.Action is RtsUnitAction.Marching or RtsUnitAction.Flanking or
                        RtsUnitAction.Charging or RtsUnitAction.Routing or RtsUnitAction.Pursuing or
                        RtsUnitAction.SortieFallback or RtsUnitAction.CaracoleAdvance or RtsUnitAction.CaracoleWheelBack)
                    face=FieldBearing(file.Stride.x,file.Stride.y,file.Position.y);
                float rate=u.IsHeavyArtillery?68f:u.Mounted?285f:360f;
                float delta=Mathf.DeltaAngle(file.Heading,face)*(1-Mathf.Exp(-18*played));
                file.Heading+=Mathf.Clamp(delta,-rate*played,rate*played);
                file.Yaw=Mathf.DeltaAngle(regiments[u.UnitId].RegimentYaw,file.Heading);
            }
            // The chord between two valid positions can still clip another
            // file on a tight turn. Check the bodies at the displayed feet.
            if(played>0)SeparateRanks(true);
            foreach(var file in fieldRanks)
            {
                if(played>0)file.LastMotion=(file.Position-file.Origin)/played;
                file.Display=file.Position;
            }
        }

        void StepFiles(float dt)
        {
            float response=1-Mathf.Exp(-16f*dt);
            float follow=1-Mathf.Exp(-10.5f*dt);
            float strideRate=1-Mathf.Exp(-28*dt);
            foreach(var file in fieldRanks)
            {
                if(!file.Placed)continue;
                file.Previous=file.Position;
                float top=file.Top;
                file.StepLimit=dt*top;
                // Ease towards the requested post. Movement and avoidance
                // spend the same distance budget, even during a rout.
                Vector2 correction=file.Desired-file.Position;
                float pressure=Mathf.InverseLerp(.36f,4f,correction.sqrMagnitude);
                file.Priority=1+pressure*5;
                if(file.Unit.Mounted)file.HalfLength=.6f*(1-pressure);
                Vector2 target=Vector2.ClampMagnitude(correction/(.070f+dt),top*.9f);
                if(!file.Fixed && correction.sqrMagnitude>1)
                    target=DodgeGuns(file,correction,target);
                else file.Detour=0;
                file.Velocity=Vector2.Lerp(file.Velocity,target,response);
                file.Position+=file.Velocity*dt;
                if(Encounter.Shore!=null)file.Position.x=Sim.ClampDomainX(file.Unit,file.Position.x);
            }
            SeparateRanks();
            foreach(var file in fieldRanks)
            {
                if(file.Placed && dt>0)
                {
                    Vector2 velocity=(file.Position-file.Previous)/dt;
                    file.Velocity=Vector2.Lerp(file.Velocity,velocity,.55f);
                    // Multiple separation passes can recommend opposite
                    // sidesteps for a file in contact. Do not play every solver
                    // correction as an instantaneous change of direction.
                    Vector2 move=Vector2.ClampMagnitude((file.Position-file.Display)*follow,file.StepLimit);
                    file.Display+=move;
                    file.Stride=Vector2.Lerp(file.Stride,move/dt,strideRate);
                    float pace=move.magnitude/(dt*(file.Unit.Mounted?3.35f:1.96f));
                    file.Pace=Mathf.Lerp(file.Pace,Mathf.Min(2,pace),response);
                }
                else file.Origin=file.Display=file.Position;
                file.Foot=file.Position;
                file.Placed=true;
            }
        }

        // A gun and its loader can form a concave corner. Pick a clear
        // approach around the crew as a whole, including a backward step
        // out of a pocket. Keep the chosen side until the lane reopens.
        Vector2 DodgeGuns(RankStation file,Vector2 goal,Vector2 target)
        {
            if(fixedGuns.Count==0)return target;
            float length=Mathf.Min(2.8f,goal.magnitude);
            float clearance=file.Radius+.38f;
            Vector2 along=goal.normalized;
            if(GunLane(file.Position,along,length,clearance))
            {
                file.Detour=0;
                return target;
            }
            Vector2 side=new Vector2(-along.y,along.x);
            float sign=file.Detour==0 ? 1 : file.Detour;
            float x=1,y=0;
            for(int i=1;i<=10;i++)
            {
                // Recur by 15 degrees, with no per-file trig or allocations.
                float cosine=x*.9659258f-y*.258819f;
                y=y*.9659258f+x*.258819f;
                x=cosine;
                for(int sense=0;sense<2;sense++)
                {
                    float turn=sense==0?sign:-sign;
                    if(file.Detour!=0 && sense==1 && i<6)continue;
                    var direction=along*x+side*(y*turn);
                    if(!GunLane(file.Position,direction,length,clearance))continue;
                    file.Detour=turn;
                    return direction*target.magnitude;
                }
            }
            // Crowded on all tested headings: step back to re-enter a lane.
            return -target*.55f;
        }

        bool GunLane(Vector2 start,Vector2 direction,float length,float clearance)
        {
            foreach(var gun in fixedGuns)
            {
                Vector2 offset=gun.Position-start;
                float along=Vector2.Dot(offset,direction);
                if(along<=0)continue;
                Vector2 closest=offset-direction*Mathf.Min(length,along);
                if(closest.sqrMagnitude<clearance*clearance)return false;
            }
            return true;
        }

        static int RankBin(int x,int y) => (x&(RankBins-1))+((y&(RankBins-1))*RankBins);

        void SeparateRanks(bool display=false)
        {
            if(fieldRanks.Count<2)return;
            // Linked grid. An alias in a very wide battlefield only adds a
            // distance test. Reverse sweep direction to avoid one-sided drift.
            // The ends of two crossing mounts can still displace the
            // rider between them. Give torso clearance the last word in
            // a saturated scrum. Clean grids leave on the first pass.
            const int bodyPasses=10;
            int passes=display?3:bodyPasses+4;
            for(int pass=0;pass<passes;pass++)
            {
                bool moved=false;
                Array.Clear(rankHeads,0,rankHeads.Length);
                for(int n=0;n<fieldRanks.Count;n++)
                {
                    int i=(pass&1)==0?n:fieldRanks.Count-1-n;
                    var file=fieldRanks[i];
                    int x=Mathf.FloorToInt(file.Position.x/RankStride);
                    int y=Mathf.FloorToInt(file.Position.y/RankStride);
                    for(int row=y-1;row<=y+1;row++)
                    for(int col=x-1;col<=x+1;col++)
                    {
                        int j=rankHeads[RankBin(col,row)]-1;
                        while(j>=0)
                        {
                            var other=fieldRanks[j];
                            if(TrySeparate(file,other,i<j,display || pass>=bodyPasses,display))moved=true;
                            j=other.Next;
                        }
                    }
                    int bin=RankBin(Mathf.FloorToInt(file.Position.x/RankStride),
                                    Mathf.FloorToInt(file.Position.y/RankStride));
                    file.Next=rankHeads[bin]-1;
                    rankHeads[bin]=i+1;
                }
                if(!moved)break;
            }
        }

        bool TrySeparate(RankStation a,RankStation b,bool first,bool coreOnly,bool display)
        {
            if(a.Fixed && b.Fixed)return false;
            Vector2 delta=a.Position-b.Position;
            float clearance=a.Radius+b.Radius;
            if(display)clearance=(a.Unit.Mounted?.385f:.245f)+(b.Unit.Mounted?.385f:.245f);
            else if(coreOnly)clearance-=.032f;
            float reach=clearance+(coreOnly?0:a.HalfLength+b.HalfLength);
            if(delta.sqrMagnitude>=reach*reach)return false;
            // A foot soldier is a disc, a mount a capsule along its actual
            // facing. Find the closest pair on the two centre segments.
            Vector2 normal=delta;
            if(!coreOnly && a.HalfLength+b.HalfLength>0)
            {
                float projectionA=Vector2.Dot(delta,a.Axis);
                float projectionB=Vector2.Dot(delta,b.Axis);
                float dot=Vector2.Dot(a.Axis,b.Axis);
                float denom=1-dot*dot;
                float t=denom>1e-5f ? Mathf.Clamp((projectionB-dot*projectionA)/denom,-b.HalfLength,b.HalfLength) : 0;
                float s=Mathf.Clamp(t*dot-projectionA,-a.HalfLength,a.HalfLength);
                t=Mathf.Clamp(s*dot+projectionB,-b.HalfLength,b.HalfLength);
                normal+=a.Axis*s-b.Axis*t;
            }
            float sq=normal.sqrMagnitude;
            if(sq>=clearance*clearance)return false;
            float distance=Mathf.Sqrt(sq);
            if(distance>.0001f)normal/=distance;
            else
            {
                // Even a pair of exactly coincident files must choose the
                // same sidestep on both sweeps.
                Vector2 axis=a.HalfLength>b.HalfLength || a.HalfLength==b.HalfLength && first?a.Axis:b.Axis;
                normal=new Vector2(-axis.y,axis.x);
                float side=Vector2.Dot(normal,delta);
                if(side<0 || side==0 && !first)normal=-normal;
            }
            float shift=clearance-distance+.004f;
            float share=a.Fixed ? 0 : b.Fixed ? 1 : a.Priority+b.Priority>0 ?
                b.Priority/(a.Priority+b.Priority) : .5f;
            // If a bank or the edge of the formation stops one soldier
            // short, hand the remaining distance to its neighbour.
            float left=a.Fixed?0:YieldRank(a,normal,shift*share,display);
            float right=b.Fixed?0:YieldRank(b,-normal,shift-left,display);
            if(!a.Fixed && right+.001f<shift-left && !b.Fixed)
                YieldRank(a,normal,shift-left-right,display);
            return true;
        }

        float YieldRank(RankStation file,Vector2 axis,float amount,bool display)
        {
            var before=file.Position;
            Vector2 centre=file.Placed ? file.Previous : file.Desired;
            float range=file.Placed ? file.StepLimit : file.HalfLength>0?1.87f:1.62f;
            file.Position=centre+Vector2.ClampMagnitude(before+axis*amount-centre,range);
            if(display)file.Position=file.Brake(file.Position);
            if(Encounter.Shore!=null)file.Position.x=Sim.ClampDomainX(file.Unit,file.Position.x);
            return Mathf.Clamp(Vector2.Dot(file.Position-before,axis),0,amount);
        }
    }
}
