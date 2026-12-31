using System;

namespace EmpireCraft.Core
{
    public enum FieldPlan : byte { Automatic, LeftHook, CentrePush, RightHook, Counter }
    public enum FieldStage : byte { Form, Fix, Strike, Exploit }
    public enum FieldTask : byte { None, Pin, Sweep, RollUp, Fire, Brace, Reserve, Commit, Pierce }

    public sealed partial class RtsUnit
    {
        public FieldTask Mission { get; internal set; }
        public bool HasObjective => Mission != FieldTask.None && IsCombatCapable &&
            !HasManualMoveOrder && ManualTargetUnitId<0 && !OrderOverride.HasValue;
        public float ObjectiveX { get; internal set; }
        public float ObjectiveZ { get; internal set; }
        public int ObjectiveUnit { get; internal set; }=-1;
        public string Assignment => Mission switch
        {
            FieldTask.Pin => "正面牵制",
            FieldTask.Sweep => "外翼迂回",
            FieldTask.RollUp => "卷击后阵",
            FieldTask.Fire => "集中压制",
            FieldTask.Brace => "守住阵线",
            FieldTask.Reserve => "预备队待命",
            FieldTask.Commit => "预备队出击",
            FieldTask.Pierce => "突入中路",
            _ => ""
        };
    }

    // Coordinates are battle metres. The attacker advances along +X so the
    // left of its line is +Z. No formation is moved by issuing an order.
    public sealed partial class RtsFieldBattleSim
    {
        sealed class Maneuver
        {
            public FieldPlan Plan;
            public FieldStage Stage;
            public RtsUnit Wing,Reserve;
            public float Started,FirstClash,Outside,Depth;
            public int Turn,Sign;
            public bool Released;
            public string Reason;
        }

        readonly Maneuver[] maneuvers={ new Maneuver(), new Maneuver() };
        public FieldPlan RequestedPlan { get; private set; }
        public FieldPlan Plan(int side)=>maneuvers[side].Plan;
        public FieldStage Stage(int side)=>maneuvers[side].Stage;
        public string PlanReason(int side)=>maneuvers[side].Reason??"";
        public static string PlanName(FieldPlan plan)=>plan switch
        {
            FieldPlan.LeftHook=>"左翼迂回",
            FieldPlan.RightHook=>"右翼迂回",
            FieldPlan.CentrePush=>"中路突破",
            FieldPlan.Counter=>"坚守反击",
            _=>"自动布阵"
        };
        public string StageName(int side)
        {
            var m=maneuvers[side];
            bool hook=m.Wing!=null, guard=m.Plan==FieldPlan.Counter;
            return m.Stage switch
            {
                FieldStage.Form=>hook?"展开外翼":guard?"列阵待敌":"集结锋线",
                FieldStage.Fix=>hook?"中军牵制":guard?"前排拒敌":"压制中军",
                FieldStage.Strike=>hook?"侧后合击":guard?"预备队反击":"梯次突击",
                _=>"扩大战果"
            };
        }

        static bool FieldUnit(RtsUnit unit)=>unit.IsCombatCapable && unit.Domain==EeDomain.Land;
        static bool MobileWing(RtsUnit unit)=>unit.Arm==RtsArmType.Cavalry;
        static bool LineUnit(RtsUnit unit)=>unit.Arm==RtsArmType.Infantry ||
            unit.Arm==RtsArmType.Archer && unit.EeSpec!=null && unit.EeSpec.EpochTier>=6;

        public bool CanPlan(FieldPlan order)
        {
            if(Theater!=EeBattleTheater.Land || WinnerSide>=0 || (byte)order>(byte)FieldPlan.Counter)return false;
            int count=0;
            bool wing=false,line=false;
            foreach(var u in Units)
            {
                if(!FieldUnit(u) || u.Side!=0)continue;
                count++;
                wing|=MobileWing(u);
                line|=LineUnit(u);
            }
            return count>=2 && line && (wing || order is not (FieldPlan.LeftHook or FieldPlan.RightHook));
        }

        // Called once at deployment, including when the game opens paused.
        public void PreparePlans()
        {
            if(Theater==EeBattleTheater.Land && PlansIssued==0)RefreshPlan();
        }

        public bool OrderPlan(FieldPlan order)
        {
            if(!CanPlan(order))return false;
            PlayerAiAutoControl=true;
            RequestedPlan=order;
            maneuvers[0].Plan=FieldPlan.Automatic;
            nextPlan=0;
            RefreshPlan();
            LastTacticalEvent=PlanName(Plan(0))+" · "+PlanReason(0);
            return true;
        }

        static void ClearMission(RtsUnit u)
        {
            u.Mission=FieldTask.None;
            u.ObjectiveUnit=-1;
        }

        // Keep the selected wing and the second echelon stable between command
        // pulses. A new order may be given during a fight or on deployment.
        void FormLine(int side,Maneuver m,int lineCount,int mobile,int enemyPikes)
        {
            int dir=side==0?1:-1;
            var order=side==0?RequestedPlan:FieldPlan.Automatic;
            m.Wing=null;
            m.Reserve=null;
            m.Turn=0;
            m.FirstClash=-1;
            m.Started=Elapsed;
            m.Released=false;
            m.Stage=FieldStage.Form;
            bool choose=order==FieldPlan.Automatic;
            float high=0,low=0;
            foreach(var u in Units)
            {
                if(!FieldUnit(u))continue;
                float pressure=u.Side==side ? (MobileWing(u) && Autonomous(u)?-1.9f:0) :
                    MobileWing(u)?1.25f:SteelFront(u)?1.4f:Screened(u)?-.75f:.45f;
                if(u.Z>0)high+=pressure; else low+=pressure;
            }
            if(choose)
            {
                if(side==1 && (enemyPikes>0 || lineCount>1 && mobile<=1 || mobile==0))
                    order=FieldPlan.Counter;
                else if(mobile!=0 && lineCount!=0)
                    order=(high<low || high==low && side==0)==(side==0)?FieldPlan.LeftHook:FieldPlan.RightHook;
                else order=FieldPlan.CentrePush;
            }
            m.Sign=dir*(order==FieldPlan.RightHook?-1:1);
            if(order is FieldPlan.LeftHook or FieldPlan.RightHook)
            {
                float best=float.NegativeInfinity;
                foreach(var u in Units)
                {
                    if(!FieldUnit(u)||u.Side!=side||!MobileWing(u)||!Autonomous(u))continue;
                    float merit=u.Z*m.Sign+u.Endurance*3;
                    if(merit>best){m.Wing=u;best=merit;}
                }
                if(m.Wing==null)order=FieldPlan.CentrePush;
            }
            m.Plan=order;
            if(m.Wing!=null)
            {
                float outer=0,depth=0;
                foreach(var enemy in Units)
                {
                    if(!FieldUnit(enemy) || enemy.Side==side) continue;
                    outer=Math.Max(outer,m.Sign*enemy.Z);
                    if(LineUnit(enemy))depth=Math.Max(depth,dir*enemy.X);
                }
                m.Outside=m.Sign*Math.Min(ArenaHalfZ-2.2f,Math.Max(ArenaHalfZ*.59f,outer+5.5f));
                m.Depth=dir*Math.Min(ArenaHalfX-3,Math.Max(3.5f,depth+.7f));
                m.Reason=choose?"从较弱一翼绕向后阵":"步兵牵制，机动队绕后";
            }
            else m.Reason=order==FieldPlan.Counter?"稳住前排，留队反击":"火力集中，分批突入";
            // Prefer a fresh mobile reserve, otherwise the deepest spare file.
            float score=float.NegativeInfinity;
            foreach(var u in Units)
            {
                if(!FieldUnit(u) || u.Side!=side || !Autonomous(u) || u==m.Wing ||
                    !MobileWing(u) && (!LineUnit(u) || lineCount<=1 || m.Wing!=null && lineCount<3))continue;
                float merit=(MobileWing(u)?50:0)-dir*u.X+u.Endurance*3+(SteelFront(u)?-5:0)-
                    (u.Action==RtsUnitAction.Melee?30:0);
                if(merit>score){score=merit;m.Reserve=u;}
            }
        }

        string CoordinateLine(int side,string fallback)
        {
            var m=maneuvers[side];
            int line=0,mobile=0,pikes=0,foes=0,foot=0,unsteady=0;
            float gap=float.MaxValue;
            int dir=side==0?1:-1;
            RtsUnit pressure=null;
            foreach(var u in Units)
            {
                if(u.Side==side)ClearMission(u);
                if(!FieldUnit(u))continue;
                if(u.Side!=side)
                {
                    foes++;
                    if(u.EeSpec?.AntiCavalryArmor==true || u.Formation==RtsFormation.Tercio)pikes++;
                    if(u.IsDisrupted||u.IsWavering)unsteady++;
                    continue;
                }
                foot++;
                if(!Autonomous(u))continue;
                if(MobileWing(u))mobile++;
                if(!LineUnit(u))continue;
                line++;
                foreach(var enemy in Units)
                {
                    if(!FieldUnit(enemy)||enemy.Side==side)continue;
                    float d=Distance(u,enemy);
                    if(d<gap){gap=d;pressure=enemy;}
                }
            }
            if(Theater!=EeBattleTheater.Land || foes==0 || foot<2 || side==0 && !PlayerAiAutoControl ||
                line==0 && m.Plan==FieldPlan.Automatic)
            {
                m.Plan=FieldPlan.Automatic;
                return fallback;
            }
            if(m.Plan==FieldPlan.Automatic)FormLine(side,m,line,mobile,pikes);
            float age=Elapsed-m.Started;
            if(m.Wing!=null && (!m.Wing.IsCombatCapable || !Autonomous(m.Wing)))
            {
                m.Wing=null;
                m.Released=true;
                m.Reason="外翼脱离，中军接应";
            }
            if(m.Reserve!=null && (!m.Reserve.IsCombatCapable || !Autonomous(m.Reserve)))m.Reserve=null;
            bool guns=Era!=RtsBattleEra.Classic;
            float contact=guns?13.5f:3.6f;
            if(m.FirstClash<0 && (gap<contact || line==0))m.FirstClash=Elapsed;
            bool threatened=m.Reserve?.BattleDuty==BattleDuty.Intercept;
            bool weakness=unsteady>0 && unsteady*2>=foes;
            if(m.Wing!=null && m.Turn<2)
            {
                // Cross to the ordered side behind friendly ranks first. Keep
                // the outboard waypoint fixed even if the target changes.
                if(m.Turn==0 && (m.Sign*m.Wing.Z>=Math.Abs(m.Outside)-1.4f ||
                    m.Sign*m.Wing.Z>Math.Abs(m.Outside)-2.5f && dir*m.Wing.X>=-2.5f))m.Turn=1;
                if(m.Turn==1 && dir*m.Wing.X>=dir*m.Depth-1.6f || age>16f ||
                    m.Wing.Action==RtsUnitAction.Melee)m.Turn=2;
            }
            if(!m.Released && (weakness || threatened || m.FirstClash>=0 &&
                Elapsed-m.FirstClash>=Math.Max(.3f,1.5f-commandSkill[side]*.05f) ||
                age>=(m.Plan==FieldPlan.Counter?9.5f:5.8f)))
            {
                m.Released=true;
                if(m.Wing==null)m.Reason=threatened?"后阵受袭，截击来敌":
                    weakness?"敌阵动摇，趁势推进":m.FirstClash>=0?"前军接战，投入第二梯队":"结束待机，向前接敌";
            }
            var stage=weakness && age>3?FieldStage.Exploit:
                (m.Wing!=null?m.Turn==2:m.Released)?FieldStage.Strike:
                (age>1.5f || m.FirstClash>=0)?FieldStage.Fix:FieldStage.Form;
            if(stage>m.Stage)m.Stage=stage;
            if(m.Wing!=null && m.Turn==2)m.Reason="机动队切入，中军压上";
            var focus=FindObjective(side,m,false);
            var rear=m.Wing!=null?FindObjective(side,m,true):null;
            foreach(var u in Units)
            {
                if(u.Side!=side||!FieldUnit(u)||!Autonomous(u)||u.BattleDuty==BattleDuty.Reform)continue;
                if(u.BattleDuty==BattleDuty.Intercept && !IsPinned(u))
                    continue;
                if(u==m.Wing && m.Turn<2)
                {
                    float x=m.Turn==1?m.Depth:m.Sign*u.Z<0?dir*Math.Min(-6f,dir*u.X):
                        dir*Math.Min(-2.2f,dir*u.X+Math.Max(1f,Math.Abs(m.Outside-u.Z)*.8f));
                    Assign(u,FieldTask.Sweep,null,x,m.Outside);
                }
                else if(u==m.Reserve && !m.Released)
                    Assign(u,FieldTask.Reserve,null,u.X,u.Z);
                else if(u==m.Wing && rear!=null)
                    Assign(u,FieldTask.RollUp,rear,rear.X,rear.Z);
                else if(u==m.Reserve && (pressure??focus) is RtsUnit victim)
                    Assign(u,FieldTask.Commit,victim,victim.X,victim.Z);
                else if(LineUnit(u))
                {
                    bool holding=m.Plan==FieldPlan.Counter && !m.Released;
                    bool pushing=m.Plan==FieldPlan.CentrePush;
                    var enemy=pushing?focus:EnemyInFile(u);
                    if(enemy==null)continue;
                    float z=pushing?Math.Clamp(u.HomeZ*.58f,-2.4f,2.4f):u.HomeZ;
                    float x=dir*Math.Min(dir*enemy.X-1.5f,1.3f);
                    Assign(u,holding?FieldTask.Brace:pushing?FieldTask.Pierce:FieldTask.Pin,enemy,
                        holding?u.X:x,holding?u.Z:z);
                }
                else if(Screened(u) && focus!=null)
                    Assign(u,FieldTask.Fire,focus,focus.X,focus.Z);
            }
            return PlanName(m.Plan);
        }

        bool IsPinned(RtsUnit u) => u.Action==RtsUnitAction.Melee && HasEnemyWithin(u,2.15f);

        RtsUnit FindObjective(int side,Maneuver m,bool behind)
        {
            RtsUnit selected=null;
            float best=float.PositiveInfinity;
            foreach(var e in Units)
            {
                if(e.Side==side || !FieldUnit(e))continue;
                float cost=behind?
                    (Screened(e)?-10:SteelFront(e)?7:0)+Distance(m.Wing,e)*.55f-m.Sign*e.Z*.33f :
                    Math.Abs(e.Z)*.65f+(side==0?e.X:-e.X)*.65f+(MobileWing(e)?3:0)-
                    (e.IsDisrupted?3:0)-(e.IsWavering?2:0);
                if(cost<best){best=cost;selected=e;}
            }
            return selected;
        }

        RtsUnit EnemyInFile(RtsUnit u)
        {
            RtsUnit selected=null;
            float best=float.PositiveInfinity;
            foreach(var e in Units)
            {
                if(e.Side==u.Side || !FieldUnit(e))continue;
                float cost=Distance(u,e)+.65f*Math.Abs(e.Z-u.Z)+(MobileWing(e)?3:0);
                if(cost<best){best=cost;selected=e;}
            }
            return selected;
        }

        void Assign(RtsUnit u,FieldTask task,RtsUnit target,float x,float z)
        {
            u.Mission=task;
            u.ObjectiveUnit=target?.UnitId??-1;
            u.ObjectiveX=ClampDomainX(u,x);
            u.ObjectiveZ=ClampArenaZ(z);
        }

        // The same ordered polyline drives simulation and the player's deployment overlay.
        public int Waypoints(RtsUnit u,out float x2,out float z2,out float x3,out float z3)
        {
            x2=z2=x3=z3=0;
            if(!u.HasObjective)return 0;
            if(u.Mission!=FieldTask.Sweep)return 1;
            var m=maneuvers[u.Side];
            var rear=FindObjective(u.Side,m,true);
            if(rear==null)return 1;
            if(m.Turn==1){x2=rear.X;z2=rear.Z;return 2;}
            x2=m.Depth;z2=m.Outside;x3=rear.X;z3=rear.Z;
            return 3;
        }

        float MissionScore(RtsUnit u,RtsUnit e,float distance)
        {
            if(!u.HasObjective)return 1;
            if(distance<=2.12f)return .045f;
            if(u.Mission==FieldTask.Fire && distance>u.Range)return 1.12f;
            if(e.UnitId!=u.ObjectiveUnit)return 1;
            return u.Mission switch
            {
                FieldTask.RollUp=>.06f,
                FieldTask.Commit or FieldTask.Pierce=>.25f,
                _=>.52f
            };
        }

        bool ExecuteMission(RtsUnit u,float dt,ref RtsTacticalOrder order)
        {
            if(!Autonomous(u) || !u.HasObjective || u.CycleOutTimer>0)return false;
            var task=u.Mission;
            if(task==FieldTask.Fire)return false;
            var near=NearestSurfaceEnemy(u,2.12f);
            if(near!=null)
            {
                // The wing can be intercepted. Gun cavalry cannot do a
                // pistol wheel inside a hostile squadron; draw sabres.
                if(u.IsFirearmCavalry && Distance(u,near)<1.95f)
                {
                    TickCavalry(u,RtsTacticalOrder.Charge,dt);
                    return true;
                }
                // Never route a formation through an enemy it has met.
                if(task==FieldTask.Sweep)order=RtsTacticalOrder.Charge;
                return false;
            }
            if(task==FieldTask.Reserve || task==FieldTask.Brace)
            {
                u.ChargeMomentum=0;
                order=RtsTacticalOrder.Hold;
                if(task==FieldTask.Brace && (u.IsFirearmInfantry || u.EeSpec!=null && u.EeSpec.Trajectory!=EeWeaponTrajectory.Melee))
                    return false;
                // The held front should also be able to form a square.
                // Never release a waiting mobile reserve just to face a rider.
                if (task==FieldTask.Brace && u.Arm==RtsArmType.Infantry &&
                    (u.EeSpec==null || u.EeSpec.AntiCavalryArmor) && FindChargingEnemyCavalry(u,6.2f)!=null)
                    return false;
                if (!u.IsFirearmInfantry && u.Formation==RtsFormation.Square)u.Formation=RtsFormation.Line;
                var e=NearestSurfaceEnemy(u,16f);
                if(e!=null)
                {
                    u.FacingX=e.X-u.X;u.FacingZ=e.Z-u.Z;
                    Normalize(ref u.FacingX,ref u.FacingZ);
                }
                u.TargetUnitId=-1;
                u.Action=u.Mounted?RtsUnitAction.Idle:RtsUnitAction.Bracing;
                return true;
            }
            if(task==FieldTask.Sweep)
            {
                u.Action=RtsUnitAction.Flanking;
                u.TargetUnitId=-1;
                u.ChargeMomentum=Math.Min(1,u.ChargeMomentum+dt*.38f);
                StepMoveSteered(u,u.ObjectiveX,u.ObjectiveZ,u.Speed*1.12f,dt,.3f);
                return true;
            }
            if(task==FieldTask.RollUp || task==FieldTask.Commit)
            {
                order=RtsTacticalOrder.Charge;
                return false;
            }
            var target=FindUnit(u.ObjectiveUnit);
            if(target==null || !target.IsCombatCapable || Distance(u,target)<4.8f || u.IsFirearmInfantry ||
                u.EeSpec!=null && u.EeSpec.Trajectory!=EeWeaponTrajectory.Melee ||
                FindChargingEnemyCavalry(u,5.7f)!=null)return false;
            // When closing the last few metres the normal melee controller
            // takes over. Do not pull a pinned file back to a fixed waypoint.
            float forward=u.Side==0?1:-1;
            if((u.ObjectiveX-u.X)*forward<.8f)return false;
            u.TargetUnitId=target.UnitId;
            if(u.Formation==RtsFormation.Square)u.Formation=RtsFormation.Line;
            u.Action=RtsUnitAction.Marching;
            StepMoveSteered(u,u.ObjectiveX,u.ObjectiveZ,u.Speed*(task==FieldTask.Pierce?1.04f:.94f),dt,.45f);
            return true;
        }
    }
}
