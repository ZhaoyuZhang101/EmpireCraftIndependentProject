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
        sealed class RankStation
        {
            internal RtsUnit Unit;
            internal Vector2 Desired,Position,Axis;
            internal float Radius,HalfLength,Yaw;
            internal int Rank,Platoon,Next;
            internal bool Pike,Fixed;
        }
        readonly List<RankStation> fieldRanks=new(192);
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
            float returnWeight=Mathf.Exp(-6f*played);
            foreach(var u in Sim.Units)
            {
                if(!u.IsAlive || !regiments.TryGetValue(u.UnitId,out var rv) || rv.UsesVehicles)continue;
                Vector2 fwd = new Vector2(u.FacingX, u.FacingZ);
                if (fwd.sqrMagnitude < 1e-4f) fwd = u.Side == 0 ? Vector2.right : Vector2.left;
                fwd.Normalize();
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
                        spec.SlotOffset(s, out lat, out dep);
                        if (u.Formation == RtsFormation.Square && u.Arm == RtsArmType.Infantry)
                        {
                            lat *= 0.82f;
                            dep *= 0.82f;
                            if (dep < -0.15f) extraYaw = lat < 0f ? -110f : (lat > 0f ? 110f : 180f);
                            else if (Mathf.Abs(lat) > 0.65f) extraYaw = lat > 0f ? 42f : -42f;
                        }
                    }

                    if(!u.IsGunpowderUnit && u.Formation!=RtsFormation.Square && u.Arm!=RtsArmType.Artillery)
                    {
                        lat*=u.Mounted ? 1.12f : 1.32f;
                        dep*=u.Mounted ? 1.55f : 1.20f;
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
                    file.Yaw=extraYaw;
                    file.Fixed=u.IsHeavyArtillery || (u.Arm==RtsArmType.Artillery && s==0);
                    file.Radius=u.Mounted?.42f:.335f;
                    file.HalfLength=u.Mounted?.60f:0;
                    float angle=extraYaw*Mathf.Deg2Rad;
                    file.Axis=u.Mounted ? fwd*Mathf.Cos(angle)-right*Mathf.Sin(angle) : fwd;
                    if(Encounter.Shore!=null)pos.x=Sim.ClampDomainX(u,pos.x);
                    // Carry only the local give, never the former world
                    // position of a wheel, formation change or casualty.
                    var residual=file.Position-file.Desired;
                    file.Desired=pos;
                    file.Position=file.Fixed ? pos : pos+residual*returnWeight;
                    if(Encounter.Shore!=null)file.Position.x=Sim.ClampDomainX(u,file.Position.x);
                    fieldRanks.Add(file);
                }
            }
            SeparateRanks();
        }

        static int RankBin(int x,int y) => (x&(RankBins-1))+((y&(RankBins-1))*RankBins);

        void SeparateRanks()
        {
            if(fieldRanks.Count<2)return;
            // Linked grid. An alias in a very wide battlefield only adds a
            // distance test. Reverse sweep direction to avoid one-sided drift.
            // The ends of two crossing mounts can still displace the
            // rider between them. Give torso clearance the last word in
            // a saturated scrum. Clean grids leave on the first pass.
            const int bodyPasses=10;
            for(int pass=0;pass<bodyPasses+4;pass++)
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
                            if(TrySeparate(file,other,i<j,pass>=bodyPasses))moved=true;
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

        bool TrySeparate(RankStation a,RankStation b,bool first,bool coreOnly)
        {
            if(a.Fixed && b.Fixed)return false;
            Vector2 delta=a.Position-b.Position;
            float clearance=a.Radius+b.Radius;
            if(coreOnly)clearance-=.032f;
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
            float share=a.Fixed ? 0 : b.Fixed ? 1 : .5f;
            // If a bank or the edge of the formation stops one soldier
            // short, hand the remaining distance to its neighbour.
            float left=a.Fixed?0:YieldRank(a,normal,shift*share);
            float right=b.Fixed?0:YieldRank(b,-normal,shift-left);
            if(!a.Fixed && right+.001f<shift-left && !b.Fixed)
                YieldRank(a,normal,shift-left-right);
            return true;
        }

        float YieldRank(RankStation file,Vector2 axis,float amount)
        {
            var before=file.Position;
            Vector2 displacement=before+axis*amount-file.Desired;
            file.Position=file.Desired+Vector2.ClampMagnitude(displacement,file.HalfLength>0?1.87f:1.62f);
            if(Encounter.Shore!=null)file.Position.x=Sim.ClampDomainX(file.Unit,file.Position.x);
            return Mathf.Clamp(Vector2.Dot(file.Position-before,axis),0,amount);
        }
    }
}
