using System;
using System.Linq;
using EmpireCraft.Core;

public static partial class RulesChecks
{
    static void ManeuverChecks()
    {
        RtsFieldBattleSim Drill(RtsFieldExercise x=RtsFieldExercise.Combined) =>
            RtsFieldBattleSim.CreateExercise(x,null,0x3461a6,null,0xab3d22);
        foreach(var lesson in new[]{RtsFieldExercise.Combined,RtsFieldExercise.Spears,RtsFieldExercise.Powder})
        {
            foreach(var plan in new[]{FieldPlan.LeftHook,FieldPlan.RightHook,FieldPlan.CentrePush,FieldPlan.Counter})
            {
                var sim=Drill(lesson);
                var initial=sim.Units.Select(u=>(u.X,u.Z,u.Hp)).ToArray();
                Check(sim.OrderPlan(plan) && sim.Plan(0)==plan,"tactical plan selection");
                Check(initial.SequenceEqual(sim.Units.Select(u=>(u.X,u.Z,u.Hp))) && sim.Elapsed==0 && sim.ContactSerial==0,
                    "Planning must not advance time or relocate troops");
                bool hook=plan==FieldPlan.LeftHook || plan==FieldPlan.RightHook;
                int sign=plan==FieldPlan.RightHook?-1:1;
                var own=sim.Units.Where(u=>u.Side==0).ToArray();
                var wing=own.FirstOrDefault(u=>u.Mission==FieldTask.Sweep);
                Check(!hook || wing!=null && wing.Mounted && wing.HasObjective && sign*wing.ObjectiveZ>6.5f,"wrong approach lane");
                var spare=own.FirstOrDefault(u=>u.Mission==FieldTask.Reserve);
                Check(hook || spare!=null,"order requires a reserve");
                float widest=0,outerAtLine=0,minStand=float.MaxValue;
                bool released=false,advanced=false,contact=false,intercepted=false;
                int stages=0;
                for(int i=0;i<1500 && sim.WinnerSide<0;i++)
                {
                    sim.Tick(.05f);
                    stages|=1<<(int)sim.Stage(0);
                    if(wing!=null && wing.IsCombatCapable)
                    {
                        if(wing.Mission==FieldTask.Sweep && sim.Units.Any(e=>e.Side==1 && e.IsCombatCapable &&
                            e.Mounted && Math.Abs(e.X-wing.X)<2.15f && Math.Abs(e.Z-wing.Z)<2.15f))intercepted=true;
                        widest=Math.Max(widest,sign*wing.Z);
                        if(wing.X>-.6f)outerAtLine=Math.Max(outerAtLine,sign*wing.Z);
                        if(wing.X>2 && wing.Mission==FieldTask.RollUp)advanced=true;
                    }
                    if(spare!=null && spare.IsCombatCapable)
                    {
                        if(i<12)minStand=Math.Min(minStand,Math.Abs(spare.X));
                        if(spare.Mission==FieldTask.Commit || spare.BattleDuty==BattleDuty.Intercept)released=true;
                    }
                    if(i==22 && plan==FieldPlan.Counter)
                        Check(own.Where(u=>u.Arm==RtsArmType.Infantry).All(u=>u.X<=u.HomeX+.8f),"defense charged before contact");
                    if(sim.TotalMeleeHits+sim.TotalArrowVolleys+sim.TotalCannonSalvos>0 || sim.ContactSerial>0) contact=true;
                }
                Console.WriteLine($"   {lesson} {plan} lane={widest:F1} crossing={outerAtLine:F1} roll={advanced} intercepted={intercepted} reserve={released} stages={stages} flank={sim.TotalFlankHits} elapsed={sim.Elapsed:F1} winner={sim.WinnerSide}");
                Check((stages&(stages-1))!=0 && contact && sim.Units.Any(u=>u.Hp<u.MaxHp),"plan must progress and fight");
                if(hook)Check(widest>=8 && (outerAtLine>=7 && advanced || intercepted && wing.Hp<wing.MaxHp),
                    "the wing must cross outside the line or encounter mounted opposition");
                else Check(minStand>5 && released,"second wave did not wait or did not commit");
                Check(sim.Units.All(u=>Math.Abs(u.X)<=sim.ArenaHalfX && Math.Abs(u.Z)<=sim.ArenaHalfZ),"formation left bounds");
            }
        }
        var live=Drill();
        live.OrderPlan(FieldPlan.LeftHook);
        var horse=live.Units.First(u=>u.Side==0 && u.Mounted);
        live.IssueRegimentOrder(horse.UnitId,RtsTacticalOrder.Hold);
        var origin=(horse.X,horse.Z);
        live.OrderPlan(FieldPlan.CentrePush);
        for(int j=0;j<30;j++)live.Tick(.05f);
        Check(!horse.HasObjective && horse.Mission==FieldTask.None && (horse.X,horse.Z)==origin,"global orders displaced local hold");
        live.IssueMoveOrder(horse.UnitId,horse.X-5,horse.Z);
        live.OrderPlan(FieldPlan.Counter);
        live.Tick(.05f);
        Check(horse.X<origin.X && horse.HasManualMoveOrder,"tactics overwrote manual move");
        live.RestoreCommand();
        live.Tick(.05f);
        Check(!horse.HasManualMoveOrder && live.RequestedPlan==FieldPlan.Automatic,"reset command");
        var solo=Drill();
        solo.Units.RemoveAll(u=>u.Arm!=RtsArmType.Infantry);
        Check(!solo.OrderPlan(FieldPlan.LeftHook) && solo.OrderPlan(FieldPlan.CentrePush),"cannot flank without wing");
        for(int j=0;j<500;j++)solo.Tick(.05f);
        Check(solo.TotalMeleeHits>0,"no melee after losing all support");
        Check(!Drill(RtsFieldExercise.Fleet).OrderPlan(FieldPlan.LeftHook) &&
            !Drill(RtsFieldExercise.Landing).OrderPlan(FieldPlan.Counter),"land commands in wrong theater");
    }
}
