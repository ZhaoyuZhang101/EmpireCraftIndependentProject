using System;
using System.Linq;
using EmpireCraft.Core;

public static partial class RulesChecks
{
    public static void BattleTactics()
    {
        checks=0;
        GameData.Folder=DataFolder();
        RuleData.Load();
        RtsFieldBattleSim Make() => new RtsFieldBattleSim("甲","Huaxia",0xd33636,900,1,1,"乙","Huaxia",0x3e61b0,880,2,2);
        foreach (var era in new[]{RtsBattleEra.Classic,RtsBattleEra.LineInfantry,
            RtsBattleEra.AgeOfDiscovery,RtsBattleEra.EastVsWestGunpowder})
        {
            foreach (int n in new[]{0,1,2,5,11,23,37,59,103,181,320,1057,1881,4007})
            {
                var muster=new RtsFieldBattleSim("甲","Huaxia",0xd33636,n,1,1,"乙","Latin",0x3e61b0,n+3,2,2,era);
                muster.Summary(out int a,out int b,out _,out _,out _,out _);
                Check(a==n && b==n+3,$"Muster matches the real {era} armies {a}/{b} expected {n}/{n+3}");
                Check(muster.Units.All(u=>u.SoldiersMax>0 && u.SoldiersMax==u.SoldiersAlive && u.Hp>0 && u.Attack>0),
                    "Unmanned regiments cannot fight or absorb losses");
                if (n==1)
                {
                    var lone=muster.Units.Single(u=>u.Side==0);
                    Check(lone.Arm==RtsArmType.Infantry && lone.MaxHp<10 && lone.Attack<4,
                        "One soldier cannot field cavalry, a battery or a full regiment");
                }
                for(int i=0;i<24;i++)muster.Tick(.05f);
                muster.Summary(out int left,out int right,out _,out _,out _,out _);
                Check(left<=a && right<=b && (n>0 || muster.WinnerSide==1),
                    "Soldiers cannot multiply after deployment, an empty side loses");
            }
        }
        var technology=EeUnitCatalog.Technology;
        foreach(RtsFieldExercise exercise in Enum.GetValues(typeof(RtsFieldExercise)))
        {
            var drill=RtsFieldBattleSim.CreateExercise(exercise,null,0x4096ce,null,0xdf5825);
            Check(drill.Units.Count>=6 && drill.Units.Select(u=>u.UnitId).Distinct().Count()==drill.Units.Count,
                $"Exercise {exercise} requires two independent combined formations");
            Check(drill.Units.All(u=>u.SoldiersAlive>0 && u.IsCombatCapable),"No empty exercise companies");
            if(exercise==RtsFieldExercise.Spears)
                Check(drill.Units.Count(u=>u.EeSpec?.Id==EeUnitId.ScoutOutrider && u.Mounted)==2,
                    "Both outrider wings need cavalry spacing and mounted movement");
            var starting=drill.Units.Sum(u=>u.SoldiersAlive);
            for(int f=0;f<800 && drill.WinnerSide<0;f++)drill.Tick(.05f);
            Check(drill.ContactSerial>0 && drill.Units.Sum(u=>u.SoldiersAlive)<starting,
                $"Exercise {exercise} must engage using normal battle rules");
            Check(drill.Units.All(u=>u.Domain==EeDomain.Air || drill.OverWater(u.X)==(u.Domain==EeDomain.Sea)),
                $"Exercise {exercise} cannot put ships on land or soldiers offshore");
            Check(ReferenceEquals(technology,EeUnitCatalog.Technology),"An exercise cannot replace research");
        }
        ManeuverChecks();
        var first=Make();
        var second=Make();
        int received=0, launches=0, hits=0, melee=0, braces=0;
        long cursor=0;
        for(int i=0;i<1800 && first.WinnerSide<0;i++)
        {
            first.Tick(.05f); second.Tick(.05f);
            while(first.ReadContact(ref cursor,out var signal))
            {
                received++;
                if(signal.Kind==BattleContactKind.Shot) launches++;
                if(signal.Kind==BattleContactKind.Impact) hits++;
                if(signal.IsMelee) melee++;
                if(signal.Kind is BattleContactKind.Parry or BattleContactKind.GuardBreak) braces++;
            }
        }
        Check(launches>0 && hits>0 && melee>0 && braces>0, $"Battle contact stream contains shots {launches}, impacts {hits}, melee {melee} and guards {braces}");
        Check(received==first.ContactSerial && !first.ReadContact(ref cursor,out _),"A consumer reads each event once");
        Check(first.TotalMeleeHits==second.TotalMeleeHits && first.WinnerSide==second.WinnerSide &&
            first.Units.Zip(second.Units,(a,b)=>a.Hp==b.Hp && a.Morale==b.Morale && a.X==b.X && a.Z==b.Z).All(x=>x),
            "Consuming effects cannot alter tactical decisions, random sequence or losses");
        Check(first.Units.Any(u=>u.Stamina<u.MaxStamina),"Fighting and charging expend stamina");
        Check(first.PlansIssued>2 && first.TacticalReassignments>0,"The commander responds to changing threats");
        foreach (var u in first.Units) Check(u.Stamina>=0 && u.Stamina<=u.MaxStamina, "Stamina remains bounded");
        foreach(int side in new[]{0,1})
        {
            int kills=first.Units.Where(x=>x.Side==side).Sum(x=>x.Kills);
            int lost=first.Units.Where(x=>x.Side!=side).Sum(x=>x.SoldiersMax-x.SoldiersAlive);
            Check(kills<=lost,$"No side receives credit for phantom casualties {kills}/{lost}");
        }
        var fallen=first.GroundMarks.Where(m=>m.Kind==RtsGroundMarkKind.FallenCasualty).ToList();
        Check(fallen.Count>0 && fallen.Count<=32,"Casualty markers are bounded and present after a clash");
        Check(fallen.All(a=>fallen.All(b=>a==b || (a.X-b.X)*(a.X-b.X)+(a.Z-b.Z)*(a.Z-b.Z)>=1.55f*1.55f)),
            "Fallen models keep enough space even where two ranks repeatedly clash");
        long replay=0;
        int retained=0;
        while(first.ReadContact(ref replay,out _))retained++;
        Check(retained==Math.Min(first.ContactSerial,RtsFieldBattleSim.EventCapacity),"Late observers get only the bounded live event window");
        var duel=Make();
        var striker=duel.Units.First(u=>u.Side==0 && u.Arm==RtsArmType.Infantry);
        var shield=duel.Units.First(u=>u.Side==1 && u.Arm==RtsArmType.Infantry);
        duel.Units.RemoveAll(u=>u!=striker && u!=shield);
        striker.X=-.75f; shield.X=.75f; striker.Z=shield.Z=0;
        shield.Action=RtsUnitAction.Bracing;shield.FacingX=-1;shield.FacingZ=0;
        shield.AttackCooldown=5;
        duel.Tick(.04f);
        long read=0;
        Check(duel.ReadContact(ref read,out var block) && block.Kind==BattleContactKind.Parry && block.Source==striker && block.Target==shield,
            "A fresh braced defender can block a frontal strike");
        striker.AttackCooldown=0;
        shield.Stamina=1f;shield.GuardDelay=0;shield.Action=RtsUnitAction.Bracing;
        duel.Tick(.04f);
        Check(duel.ReadContact(ref read,out var broken) && broken.Kind==BattleContactKind.GuardBreak,
            "A depleted guard breaks under the next strike");
        var screen=Make();
        var rear=screen.Units.First(u=>u.Side==0 && u.Arm==RtsArmType.Artillery);
        var raider=screen.Units.First(u=>u.Side==1 && u.Arm==RtsArmType.Cavalry);
        raider.X=rear.X+3f; raider.Z=rear.Z;
        screen.Tick(.05f);
        Check(screen.Units.Count(u=>u.Side==0 && u.BattleDuty==BattleDuty.Intercept)==1,
            "One nearby reserve, not the entire line, peels off to defend a threatened battery");
        var selected=screen.Units.First(u=>u.BattleDuty==BattleDuty.Intercept && u.Side==0);
        screen.IssueMoveOrder(selected.UnitId,selected.X,selected.Z+6f);
        float z=selected.Z;
        for(int i=0;i<6;i++)screen.Tick(.05f);
        Check(selected.Z>z && selected.HasManualMoveOrder,"Personal orders override automated screening");
        Check(screen.PlayerAiAutoControl,"A local move order leaves the rest of the wing under AI command");
        Check(!screen.IssueRegimentOrder(raider.UnitId,RtsTacticalOrder.Recall),"Enemy commands are rejected");
        Check(screen.IssueRegimentOrder(selected.UnitId,RtsTacticalOrder.Hold) && !selected.HasManualMoveOrder,
            "Hold supersedes a pending move");
        var hold=selected.Z;
        for(int i=0;i<6;i++)screen.Tick(.05f);
        Check(hold==selected.Z,"An anchored reserve cannot chase");
        screen.IssueTargetOrder(selected.UnitId,raider.UnitId);
        Check(!selected.OrderOverride.HasValue && selected.ManualTargetUnitId==raider.UnitId,"Focus supersedes hold");
        screen.RestoreCommand();
        Check(screen.PlayerAiAutoControl && !screen.Units.Any(x=>x.Side==0 && (x.HasManualMoveOrder ||
            x.ManualTargetUnitId>=0 || x.OrderOverride.HasValue)),"Automation clears remaining personal commands");
        Console.WriteLine($"Battle tactics: {checks} checks passed; {received} signals, {melee} blows, {braces} defenses, {first.PlansIssued} plans");
    }
}
