using System;

namespace EmpireCraft.Core
{
    public enum BattleDuty : byte { Line, Intercept, TurnFlank, FireSupport, Breakthrough, Reform, Escort, Interdict }

    public sealed partial class RtsUnit
    {
        public BattleDuty BattleDuty { get; internal set; }
        internal int PriorityTarget=-1, PressuredBy;
        internal float RestoreUntil, RecoverAfter;
        public string DutyLabel => HasManualMoveOrder ? "指定行军" : ManualTargetUnitId>=0 ? "指定集火" :
            OrderOverride==RtsTacticalOrder.Hold ? "就地坚守" : OrderOverride==RtsTacticalOrder.Recall ? "退回初始阵地" :
            OrderOverride==RtsTacticalOrder.Charge ? "主动出击" : OrderOverride.HasValue ? "遵令" : HasObjective ? Assignment : BattleDuty switch
            {
                BattleDuty.Intercept => "回援后阵",
                BattleDuty.TurnFlank => "绕击侧翼",
                BattleDuty.FireSupport => "远程压制",
                BattleDuty.Breakthrough => "突破追击",
                BattleDuty.Reform => "轮换整队",
                BattleDuty.Escort => "近卫护航",
                BattleDuty.Interdict => "拦截突击",
                _ => "维持战线"
            };
    }

    public sealed partial class RtsFieldBattleSim
    {
        public int PlansIssued { get; private set; }
        public int TacticalReassignments { get; private set; }
        public string AttackerPlan { get; private set; } = "展开战线";
        public string DefenderPlan { get; private set; } = "展开战线";
        float nextPlan;
        readonly int[] commandSkill={12,12};
        internal void CommandRating(int side,int skill) => commandSkill[side]=Math.Clamp(skill,6,32);

        bool Autonomous(RtsUnit u) => (u.Side!=0 || PlayerAiAutoControl) && !u.HasManualMoveOrder &&
            u.ManualTargetUnitId<0 && !u.OrderOverride.HasValue;

        void RefreshPlan()
        {
            if (Elapsed<nextPlan || WinnerSide>=0) return;
            nextPlan=Elapsed+.45f;
            PlansIssued++;
            foreach (var unit in Units) unit.PressuredBy=0;
            foreach (var unit in Units)
            {
                if (!unit.IsCombatCapable || unit.TargetUnitId<0) continue;
                var victim=FindUnit(unit.TargetUnitId);
                if (victim!=null && victim.Side!=unit.Side) victim.PressuredBy++;
            }
            AttackerPlan=CoordinateLine(0,DirectWing(0));
            DefenderPlan=CoordinateLine(1,DirectWing(1));
        }

        static bool Screened(RtsUnit u) => u.Arm is RtsArmType.Archer or RtsArmType.Artillery ||
            u.EeSpec?.Line==EeUnitLine.NavalCapital;
        static bool IsScreen(RtsUnit u) => u.Arm==RtsArmType.Infantry || u.EeSpec?.Line==EeUnitLine.NavalEscort;
        static bool SteelFront(RtsUnit u) => u.Action==RtsUnitAction.Bracing || u.HasPalisade ||
            u.Formation is RtsFormation.Square or RtsFormation.Tercio || u.EeSpec?.AntiCavalryArmor==true;

        string DirectWing(int side)
        {
            RtsUnit attacker=null, escort=null;
            float danger=6.4f;
            int fighters=0;
            bool counterattack=false, flanking=false;
            foreach (var ally in Units)
            {
                if (ally.Side!=side || !ally.IsCombatCapable) continue;
                fighters++;
                if (!Screened(ally)) continue;
                foreach (var hostile in Units)
                {
                    if (hostile.Side==side || !hostile.IsCombatCapable || hostile.Domain!=ally.Domain) continue;
                    float d=Distance(hostile,ally);
                    if (d<danger) { danger=d; attacker=hostile; }
                }
            }
            if (attacker!=null)
            {
                float best=12f+commandSkill[side]*.2f;
                foreach (var ally in Units)
                {
                    if (ally.Side!=side || !ally.IsCombatCapable || !Autonomous(ally) || !IsScreen(ally) ||
                        ally.Domain!=attacker.Domain || ally.Morale<33f) continue;
                    float cost=Distance(ally,attacker)+(ally.Action==RtsUnitAction.Melee ? 3f : 0f)
                        -(ally.BattleDuty==BattleDuty.Intercept ? 2.5f : 0f);
                    // Prefer a formed spear screen to a slightly nearer sword
                    // company, but never pull a distant pike block across the field.
                    if (attacker.Mounted && ally.EeSpec?.AntiCavalryArmor==true && ally.Cohesion>=48f)
                        cost-=2f;
                    if (cost<best) { best=cost; escort=ally; }
                }
            }
            bool rotating=false;
            foreach (var u in Units)
            {
                if (u.Side!=side || !u.IsCombatCapable) continue;
                var duty=BattleDuty.Line;
                int priority=-1;
                if (Autonomous(u))
                {
                    if (u==escort)
                    {
                        duty=u.Domain==EeDomain.Sea ? BattleDuty.Escort : BattleDuty.Intercept;
                        priority=attacker.UnitId;
                    }
                    else if (u.Domain==EeDomain.Land && (u.Mounted || u.Arm==RtsArmType.Infantry) && fighters>=3 &&
                        (Elapsed<u.RestoreUntil || !rotating && Elapsed>u.RecoverAfter && u.Endurance<.19f && u.Morale>30))
                    {
                        if (Elapsed>=u.RestoreUntil) { u.RestoreUntil=Elapsed+3.4f; u.RecoverAfter=Elapsed+14; }
                        duty=BattleDuty.Reform;
                        rotating=true;
                    }
                    else if (u.Domain==EeDomain.Air) duty=BattleDuty.Interdict;
                    else if (Screened(u)) duty=BattleDuty.FireSupport;
                    else if (u.Mounted)
                    {
                        float best=80;
                        foreach (var e in Units)
                        {
                            if (e.Side==side || !e.IsCombatCapable || e.Domain!=EeDomain.Land) continue;
                            float score=Distance(u,e)+(SteelFront(e)?12:0)-(Screened(e)?7:0)-(e.IsWavering?4:0);
                            if (score>=best) continue;
                            priority=e.UnitId; best=score;
                            duty=SteelFront(e) || Distance(u,e)>6f ? BattleDuty.TurnFlank : BattleDuty.Breakthrough;
                        }
                        flanking|=duty==BattleDuty.TurnFlank;
                    }
                    else if (u.Endurance>.42f && u.Cohesion>45f)
                    {
                        foreach (var e in Units)
                        {
                            if (e.Side==side || !e.IsCombatCapable || e.Domain!=u.Domain || !e.IsWavering || Distance(u,e)>6.2f) continue;
                            duty=BattleDuty.Breakthrough;
                            priority=e.UnitId;
                            counterattack=true;
                            break;
                        }
                    }
                }
                if (u.BattleDuty!=duty || u.PriorityTarget!=priority) TacticalReassignments++;
                u.BattleDuty=duty;
                u.PriorityTarget=priority;
            }
            return escort!=null ? (escort.Domain==EeDomain.Sea ? "护航拦截" : "回援后阵") :
                counterattack ? "突破动摇部" : rotating ? "掩护轮换" : flanking ? "迂回侧击" :
                Theater==EeBattleTheater.Naval ? "列阵交射" : "协同推进";
        }

        RtsTacticalOrder ComputeAiCommanderOrder(RtsUnit u) => u.BattleDuty switch
        {
            BattleDuty.TurnFlank => RtsTacticalOrder.Flank,
            BattleDuty.Breakthrough or BattleDuty.Intercept => RtsTacticalOrder.Charge,
            _ => RtsTacticalOrder.Advance
        };

        float Priority(RtsUnit source,RtsUnit candidate,float distance)
        {
            if (!Autonomous(source)) return 1f;
            if (source.HasObjective)return MissionScore(source,candidate,distance);
            if (candidate.UnitId==source.PriorityTarget)
                return source.BattleDuty is BattleDuty.Intercept or BattleDuty.Escort ? .08f : .52f;
            if (distance<2.1f && !Screened(source)) return .6f;
            float score=source.TargetUnitId==candidate.UnitId ? .86f : 1f;
            int already=candidate.PressuredBy-(source.TargetUnitId==candidate.UnitId ? 1 : 0);
            if (already>1 && !candidate.IsWavering) score*=1f+Math.Min(.8f,(already-1)*.2f);
            if (source.Mounted && SteelFront(candidate)) score*=1.65f;
            if (source.Arm==RtsArmType.Artillery && candidate.Cohesion>=72) score*=.86f;
            return score;
        }

        public bool IssueRegimentOrder(int id,RtsTacticalOrder? order)
        {
            var unit=FindUnit(id);
            if(unit==null || unit.Side!=0 || !unit.IsCombatCapable || WinnerSide>=0)return false;
            ClearMission(unit);
            unit.HasManualMoveOrder=false;
            unit.ManualTargetUnitId=-1;
            unit.OrderOverride=order;
            unit.RestoreUntil=0;
            if(order.HasValue)unit.CycleOutTimer=0;
            unit.PriorityTarget=-1;
            if(order.HasValue) unit.BattleDuty=BattleDuty.Line;
            nextPlan=0;
            LastTacticalEvent=unit.Name+" · "+(order.HasValue ? unit.DutyLabel : "归队听令");
            return true;
        }

        public void RestoreCommand()
        {
            PlayerAiAutoControl=true;
            RequestedPlan=FieldPlan.Automatic;
            maneuvers[0].Plan=FieldPlan.Automatic;
            foreach(var u in Units)
            {
                if(u.Side!=0)continue;
                ClearMission(u);
                u.OrderOverride=null;
                u.HasManualMoveOrder=false;
                u.ManualTargetUnitId=-1;
            }
            nextPlan=0;
            LastTacticalEvent="全军交由统帅指挥";
        }

        bool AdvanceIndependentOrder(RtsUnit u,float dt)
        {
            if (u.HasManualMoveOrder)
            {
                float x=u.TargetX-u.X, z=u.TargetZ-u.Z;
                if (x*x+z*z>.65f*.65f)
                {
                    u.Action=RtsUnitAction.Marching;
                    StepMoveSteered(u,u.TargetX,u.TargetZ,u.Speed*1.12f,dt,.45f);
                    return true;
                }
                u.HasManualMoveOrder=false;
                u.OrderOverride=RtsTacticalOrder.Hold;
            }
            // A file that has been explicitly anchored may fire and defend
            // itself. It may not drift toward a target outside weapon reach.
            if (u.OrderOverride==RtsTacticalOrder.Hold)
            {
                if(!HasEnemyInReach(u))
                {
                    u.Action=u.Domain==EeDomain.Land && u.Arm==RtsArmType.Infantry
                        ? RtsUnitAction.Bracing : RtsUnitAction.Idle;
                    u.ChargeMomentum=0;
                    u.TargetUnitId=-1;
                    return true;
                }
            }
            if (u.BattleDuty!=BattleDuty.Reform || !Autonomous(u) || Elapsed>=u.RestoreUntil) return false;
            u.Action=RtsUnitAction.SortieFallback;
            u.ChargeMomentum=0;
            StepMoveSteered(u,u.HomeX,u.HomeZ,u.Speed*.86f,dt,.8f);
            if (CountEnemiesWithin(u,3)==0) u.Cohesion=Math.Min(u.MaxCohesion,u.Cohesion+dt*6f);
            return true;
        }

        bool HasEnemyInReach(RtsUnit unit)
        {
            float limit=Math.Max(1.9f,unit.Range);
            foreach(var other in Units)
            {
                if(!other.IsCombatCapable || other.Side==unit.Side)continue;
                float dx=unit.X-other.X,dz=unit.Z-other.Z;
                if(dx*dx+dz*dz>limit*limit)continue;
                if(unit.EeSpec!=null && other.EeSpec!=null && EeUnitCatalog.CounterMultiplier(unit.EeSpec,other.EeSpec)<=0f)continue;
                return true;
            }
            return false;
        }

        RtsUnit ManualTarget(RtsUnit u)
        {
            if (u.ManualTargetUnitId<0) return null;
            var target=FindUnit(u.ManualTargetUnitId);
            if (target!=null && target.Side!=u.Side && target.IsCombatCapable) return target;
            u.ManualTargetUnitId=-1;
            return null;
        }
    }
}
