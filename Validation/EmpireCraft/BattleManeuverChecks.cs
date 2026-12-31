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
        CheckFieldResponses();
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

    static void CheckFieldResponses()
    {
        for(int n=1;n<=32;n++)
        {
            var sides=new int[4];
            var places=new (float x,float z)[n];
            float closest=float.MaxValue;
            for(int i=0;i<n;i++)
            {
                int face=RtsFormationSpec.SquareSlot(i,n,out float x,out float z,out float yaw);
                sides[face]++;
                float angle=yaw*(float)Math.PI/180;
                Check(z*Math.Cos(angle)-x*Math.Sin(angle)>.6,"square must face outward");
                for(int j=0;j<i;j++)
                {
                    float a=x-places[j].x,b=z-places[j].z;
                    closest=Math.Min(closest,a*a+b*b);
                }
                places[i]=(x,z);
            }
            Check(sides.Max()-sides.Min()<=1 && closest>=.67f*.67f,"empty or overlapping square face after losses");
        }

        RtsFieldBattleSim Duel(EeUnitId left,EeUnitId right,out RtsUnit defender,out RtsUnit attacker)
        {
            var battle=RtsFieldBattleSim.CreateExercise(RtsFieldExercise.Spears,null,0,null,1);
            battle.Units.RemoveAll(u=>u.EeSpec.Id!=(u.Side==0?left:right));
            defender=battle.Units.Single(u=>u.Side==0);
            attacker=battle.Units.Single(u=>u.Side==1);
            defender.X=defender.Z=attacker.Z=0;
            attacker.X=4;
            return battle;
        }
        foreach(int approach in new[]{-1,0,1})
        {
            var battle=Duel(EeUnitId.BronzeSpearman,EeUnitId.ScoutOutrider,out var spear,out var rider);
            rider.Action=RtsUnitAction.Flanking;
            rider.FacingX=approach;
            rider.FacingZ=approach==0?1:0;
            battle.Tick(.04f);
            Check((spear.Formation==RtsFormation.Square)==(approach<0),"brace only against incoming cavalry");
            if(approach>=0)continue;
            rider.X=1.94f;
            rider.Action=RtsUnitAction.Charging;
            rider.FacingX=-1;
            rider.FacingZ=0;
            rider.ChargeMomentum=1;
            float hp=rider.Hp;
            battle.Tick(.04f);
            Check(spear.Formation==RtsFormation.Square && rider.Hp<hp && spear.X>=-.01f,
                "spear square must survive until charge resolves and repel the rider");
        }
        var relief=RtsFieldBattleSim.CreateExercise(RtsFieldExercise.Spears,null,0,null,1);
        var rear=relief.Units.Single(u=>u.Side==0 && u.EeSpec.Id==EeUnitId.StoneSlinger);
        var raider=relief.Units.Single(u=>u.Side==1 && u.Mounted);
        var pikes=relief.Units.Single(u=>u.Side==0 && u.EeSpec.Id==EeUnitId.BronzeSpearman);
        var axe=relief.Units.Single(u=>u.Side==0 && u.EeSpec.Id==EeUnitId.CopperAxeman);
        raider.X=rear.X+3;
        raider.Z=rear.Z;
        pikes.X=axe.X=raider.X;
        axe.Z=raider.Z+4;
        pikes.Z=raider.Z-5;
        relief.PreparePlans();
        Check(pikes.BattleDuty==BattleDuty.Intercept && pikes.PriorityTarget==raider.UnitId &&
            axe.BattleDuty!=BattleDuty.Intercept,"a nearby spear company takes the mounted interception");
        relief.IssueRegimentOrder(pikes.UnitId,RtsTacticalOrder.Hold);
        relief.Tick(.05f);
        Check(axe.BattleDuty==BattleDuty.Intercept,"a player-held screen leaves interception to its neighbour");

        var edge=Duel(EeUnitId.StoneSlinger,EeUnitId.CopperAxeman,out var bow,out var foe);
        bow.X=-edge.ArenaHalfX;
        foe.X=bow.X+4;
        bow.ReloadTimer=0;
        edge.Tick(.05f);
        Check(bow.Action==RtsUnitAction.Skirmishing && Math.Abs(bow.Z)>.001f,
            "skirmishers use the open side at the field boundary");
        bow.ReloadTimer=bow.ReloadSeconds-.01f;
        edge.Tick(.05f);
        Check(edge.TotalArrowVolleys==1,"a ready skirmisher stops to shoot");
        edge.IssueRegimentOrder(bow.UnitId,RtsTacticalOrder.Hold);
        var start=(bow.X,bow.Z);
        edge.Tick(.05f);
        Check(start==(bow.X,bow.Z) && bow.Action!=RtsUnitAction.Skirmishing,"hold disables evasion");

        var cover=RtsFieldBattleSim.CreateExercise(RtsFieldExercise.Spears,null,0,null,1);
        cover.Units.RemoveAll(u=>u.Side==0 ? u.EeSpec.Id is not (EeUnitId.BronzeSpearman or EeUnitId.StoneSlinger) :
            u.EeSpec.Id!=EeUnitId.CopperAxeman);
        foreach(var u in cover.Units)
        {
            u.X=u.Side==1 ? 4 : u.EeSpec.Id==EeUnitId.BronzeSpearman ? 2 : 0;
            u.Z=0;
            u.ReloadTimer=0;
        }
        cover.Tick(.05f);
        var protectedBow=cover.Units.Single(u=>u.EeSpec.Id==EeUnitId.StoneSlinger);
        Check(protectedBow.X==0 && protectedBow.ReloadTimer>0 && protectedBow.Action!=RtsUnitAction.Skirmishing,
            "archers keep shooting from behind their infantry");
    }
}
