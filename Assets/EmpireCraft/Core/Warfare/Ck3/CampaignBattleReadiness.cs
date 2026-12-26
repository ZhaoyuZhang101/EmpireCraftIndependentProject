using System;

namespace EmpireCraft.Core
{
    public enum FieldDisposition : byte { Deploy, Screen, Hold, Envelop, Press, Regroup, Pursue, Rearguard }

    public sealed partial class Ck3BattleSide
    {
        public float Supply { get; internal set; } = 1f;
        public float Entrenchment { get; internal set; }
        public float Fatigue { get; internal set; }
        public int Committed { get; internal set; }
        public int Reserves => Math.Max(0,AliveSoldiers-Committed);
        public FieldDisposition Disposition { get; internal set; }
        public string Doctrine => Disposition switch
        {
            FieldDisposition.Screen => IsNavalForce ? "远距齐射" : "散兵掩护",
            FieldDisposition.Hold => IsNavalForce ? "护航列阵" : "据险固守",
            FieldDisposition.Envelop => IsNavalForce ? "截断航线" : "侧翼迂回",
            FieldDisposition.Press => IsNavalForce ? "集中舷炮" : "集中突破",
            FieldDisposition.Regroup => "轮换整队",
            FieldDisposition.Pursue => "追歼",
            FieldDisposition.Rearguard => "断后",
            _ => "展开"
        };

        internal float Readiness => Math.Clamp(.72f+.28f*Supply-.0032f*Fatigue, .40f,1f);
        internal float Strain => (1f-Supply)*1.15f+Math.Max(0f,Fatigue-55f)*.024f;

        internal void ChooseTactic(Ck3BattlePhase phase,int winner,int width,Ck3TerrainType terrain,Ck3BattleSide enemy)
        {
            Committed=Math.Min(width,AliveSoldiers);
            if (phase==Ck3BattlePhase.Maneuver) { Disposition=FieldDisposition.Deploy; return; }
            if (phase==Ck3BattlePhase.Pursuit) { Disposition=winner==Side ? FieldDisposition.Pursue : FieldDisposition.Rearguard; return; }
            if ((Fatigue>=56f || Morale<38f) && Reserves>0 && CommanderMartial>=9)
            { Disposition=FieldDisposition.Regroup; return; }
            if (Side==1 && (Entrenchment>=.12f || TerrainAdvantage>=5) && enemy.Morale>38f)
            { Disposition=FieldDisposition.Hold; return; }
            int ranged=0, mobile=0;
            foreach (var unit in Regiments)
            {
                if (unit.Arm is RtsArmType.Archer or RtsArmType.Artillery) ranged+=unit.Count;
                if (unit.Arm==RtsArmType.Cavalry || unit.EeSpec?.Domain==EeDomain.Sea) mobile+=unit.Count;
            }
            bool open=terrain is Ck3TerrainType.Plains or Ck3TerrainType.Desert or Ck3TerrainType.OpenSea;
            if (phase==Ck3BattlePhase.EarlyBattle && ranged>=AliveSoldiers*.2f) Disposition=FieldDisposition.Screen;
            else if (open && mobile>=AliveSoldiers*.2f && CommanderMartial>=10 && Fatigue<62f) Disposition=FieldDisposition.Envelop;
            else Disposition=FieldDisposition.Press;
        }

        internal float FormationAttack(RtsArmType arm) => Disposition switch
        {
            FieldDisposition.Hold => .92f,
            FieldDisposition.Screen => arm is RtsArmType.Archer or RtsArmType.Artillery ? 1.24f : .87f,
            FieldDisposition.Envelop => arm==RtsArmType.Cavalry || IsNavalForce ? 1.19f : .98f,
            FieldDisposition.Press => 1.08f,
            FieldDisposition.Regroup => .80f,
            _ => 1f
        };

        internal void Exert(float climate)
        {
            float use=Committed/(float)Math.Max(1,AliveSoldiers);
            float cost=Disposition switch
            {
                FieldDisposition.Hold => 1.4f,
                FieldDisposition.Regroup => -4.5f,
                FieldDisposition.Press or FieldDisposition.Envelop => 3.3f,
                _ => 2.1f
            };
            Fatigue=Math.Clamp(Fatigue+cost*use+(1f-Supply)*3.5f+climate-(1f-use)*1.8f,0f,100f);
        }
    }

    public readonly partial struct CampaignBattleDay
    {
        public readonly int Day, AttackLoss, DefenseLoss, Advantage;
        public readonly Ck3BattlePhase Phase;
        public readonly string AttackPlan, DefensePlan;
        public CampaignBattleDay(Ck3BattleSimulation sim,int a,int d)
        {
            Day=sim.BattleDay; AttackLoss=a; DefenseLoss=d; Advantage=sim.NetAdvantage; Phase=sim.Phase;
            AttackPlan=sim.Attacker.Doctrine; DefensePlan=sim.Defender.Doctrine;
        }
    }

    public sealed partial class Ck3BattleSimulation
    {
        readonly CampaignBattleDay[] journal=new CampaignBattleDay[8];
        int reports;
        public int ReportCount => Math.Min(reports,journal.Length);
        public CampaignBattleDay Report(int daysAgo) => daysAgo<0 || daysAgo>=ReportCount ? default :
            journal[(reports-1-daysAgo)%journal.Length];
        public float ClimateStrain { get; private set; }
        public string Conditions { get; private set; } = "温和";

        internal void RefreshConditions(EmpireWorld world, CorpsData a, CorpsData d, int day)
        {
            Attacker.Supply=Math.Clamp(a?.supply ?? 1f,0f,1f);
            Defender.Supply=Math.Clamp(d?.supply ?? 1f,0f,1f);
            Defender.Entrenchment=Math.Clamp(d?.entrench ?? 0f,0f,.3f);
            // Seasonal ground conditions are taken from this tile's monthly climatology.
            // Do not read the camera's frame weather or draw from the world's random stream.
            if (world?.Map==null || (uint)Tile>=(uint)world.Map.Count || Theater==EeBattleTheater.Naval) return;
            int index=Tile*12+(day/30)%12;
            float temp=world.Map.Temperature[index], rain=world.Map.Precipitation[index];
            float cold=Math.Clamp((-temp-4f)/18f,0f,1f);
            float heat=Math.Clamp((temp-28f)/12f,0f,1f);
            float wet=Math.Clamp((rain-110f)/180f,0f,1f);
            ClimateStrain=Math.Max(cold,heat)+wet*.65f;
            Conditions=cold>.3f ? "严寒" : heat>.35f ? "酷热" : wet>.25f ? "湿季泥泞" : "温和";
        }

        void LogDay(int attackersLost,int defendersLost)
        {
            journal[reports++%journal.Length]=new CampaignBattleDay(this,attackersLost,defendersLost);
        }
    }
}
