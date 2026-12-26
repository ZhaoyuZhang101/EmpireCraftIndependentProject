using System;
using System.IO;

namespace EmpireCraft.Core
{
    // Only campaign data crosses the save boundary. In particular the live
    // renderer, projectile list, unit pointers and catalog objects never do.
    public readonly partial struct CampaignBattleDay
    {
        internal CampaignBattleDay(BinaryReader r)
        {
            Day=r.ReadInt32(); AttackLoss=r.ReadInt32(); DefenseLoss=r.ReadInt32();
            Advantage=r.ReadInt32(); Phase=(Ck3BattlePhase)r.ReadByte();
            AttackPlan=r.ReadString(); DefensePlan=r.ReadString();
            if(Day<1 || AttackLoss<0 || DefenseLoss<0 || Phase>Ck3BattlePhase.Finished)
                throw new InvalidDataException("Invalid battle report");
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(Day); w.Write(AttackLoss); w.Write(DefenseLoss); w.Write(Advantage);
            w.Write((byte)Phase); w.Write(AttackPlan); w.Write(DefensePlan);
        }
    }

    public sealed partial class Ck3BattleSimulation
    {
        internal void WriteSnapshot(BinaryWriter w)
        {
            if(activeField==null) { WriteState(w);return; }
            // Import onto an isolated copy. Saving while observing must not
            // detach the observer, spend another day or pay casualties twice.
            using var bytes=new MemoryStream();
            using var writer=new BinaryWriter(bytes);
            WriteState(writer);
            writer.Flush();
            bytes.Position=0;
            using var reader=new BinaryReader(bytes);
            var copy=new Ck3BattleSimulation(reader)
            {
                activeField=activeField, attackerFieldUnits=attackerFieldUnits, defenderFieldUnits=defenderFieldUnits
            };
            copy.ImportFromRtsSim(activeField);
            copy.WriteState(w);
        }

        void WriteState(BinaryWriter w)
        {
            w.Write(Key); w.Write(Tile); w.Write((byte)Terrain); w.Write(RiverCrossing); w.Write((byte)Theater);
            w.Write((byte)Phase); w.Write(BattleDay); w.Write(PursuitDaysLeft); w.Write(CombatWidth);
            w.Write(NetAdvantage); w.Write(WinnerSide); w.Write(LastEventLog??"");
            w.Write(dayTimer); w.Write(rngState); w.Write(earlyDefeat);
            w.Write(ClimateStrain); w.Write(Conditions??"");
            w.Write((byte)ReportCount);
            for(int i=ReportCount-1;i>=0;i--)Report(i).Write(w);
            Attacker.WriteSide(w);
            Defender.WriteSide(w);
        }

        internal Ck3BattleSimulation(BinaryReader r)
        {
            // Do not call the new encounter constructor. It would choose a
            // new formation, re-apply terrain modifiers and reset the dice.
            Key=r.ReadInt64(); Tile=r.ReadInt32(); Terrain=(Ck3TerrainType)r.ReadByte();
            RiverCrossing=r.ReadBoolean(); Theater=(EeBattleTheater)r.ReadByte();
            Phase=(Ck3BattlePhase)r.ReadByte(); BattleDay=r.ReadInt32(); PursuitDaysLeft=r.ReadInt32();
            CombatWidth=r.ReadInt32(); NetAdvantage=r.ReadInt32(); WinnerSide=r.ReadInt32();
            LastEventLog=r.ReadString(); dayTimer=r.ReadSingle(); rngState=r.ReadUInt32(); earlyDefeat=r.ReadBoolean();
            ClimateStrain=r.ReadSingle(); Conditions=r.ReadString();
            reports=r.ReadByte();
            if(reports>journal.Length || BattleDay<1 || Terrain>Ck3TerrainType.CoastLittoral ||
                Theater>EeBattleTheater.Littoral || Phase>Ck3BattlePhase.Finished || WinnerSide< -1 || WinnerSide>1 ||
                PursuitDaysLeft<0 || PursuitDaysLeft>PursuitDurationDays || !(dayTimer>=0 && dayTimer<float.MaxValue) ||
                !(ClimateStrain>=0 && ClimateStrain<=2)) throw new InvalidDataException("Invalid battle header");
            for(int i=0;i<reports;i++)journal[i]=new CampaignBattleDay(r);
            Attacker=Ck3BattleSide.ReadSide(r,0);
            Defender=Ck3BattleSide.ReadSide(r,1);
            if(Attacker.RealmId==Defender.RealmId || (Theater==EeBattleTheater.Land &&
                (Attacker.IsNavalForce || Defender.IsNavalForce)) || (Theater==EeBattleTheater.Naval &&
                (!Attacker.IsNavalForce || !Defender.IsNavalForce)) || (Theater==EeBattleTheater.Littoral &&
                Attacker.IsNavalForce==Defender.IsNavalForce)) throw new InvalidDataException("Wrong theater for battle roster");
        }
    }

    public sealed partial class Ck3BattleSide
    {
        internal void WriteSide(BinaryWriter w)
        {
            w.Write(CorpsId); w.Write(FleetId); w.Write(IsNavalForce); w.Write(EpochTier); w.Write(InitialWarships);
            w.Write(RealmId); w.Write(RealmName??""); w.Write(CultureFamily??""); w.Write(TeamRgb);
            w.Write(CommanderName??""); w.Write(CommanderMartial); w.Write(CommanderTrait??""); w.Write(CommanderTraitAdvantage);
            w.Write(InitialSoldiers); w.Write(Killed); w.Write(Routed); w.Write(Deserters); w.Write(Morale);
            w.Write(TerrainAdvantage); w.Write(CrossingPenalty); w.Write(DiceRoll); w.Write(TotalAdvantage);
            w.Write(CombatWidthFactor); w.Write(AvgCounterEfficiency); w.Write(DailyDamageOutput);
            w.Write(EffectiveToughness); w.Write(TotalPursuit); w.Write(TotalScreen);
            w.Write(Supply); w.Write(Entrenchment); w.Write(Fatigue); w.Write(Committed); w.Write((byte)Disposition);
            w.Write(Regiments.Count);
            foreach(var v in Regiments)
            {
                w.Write((byte)v.Arm); w.Write(v.EeSpec==null ? -1 : (int)v.EeSpec.Id);
                w.Write(v.RawUnits); w.Write(v.ReportedHullLosses); w.Write(v.Label??"");
                w.Write(v.InitialCount); w.Write(v.Count); w.Write(v.Killed); w.Write(v.Routed);
                w.Write(v.BaseDamage); w.Write(v.BaseToughness); w.Write(v.BasePursuit); w.Write(v.BaseScreen);
                w.Write(v.CounterEfficiency); w.Write(v.TerrainDamageMul); w.Write(v.TerrainToughnessMul);
            }
            w.Write(Knights.Count);
            foreach(var k in Knights)
            {
                w.Write(k.Name??""); w.Write(k.Prowess); w.Write(k.Kills);
                w.Write(k.Wounded); w.Write(k.Slain); w.Write(k.Captured);
            }
        }

        internal static Ck3BattleSide ReadSide(BinaryReader r,int side)
        {
            float ReadValue()
            {
                float f=r.ReadSingle();
                if(float.IsNaN(f) || float.IsInfinity(f))throw new InvalidDataException("Invalid battle attribute");
                return f;
            }
            var s=new Ck3BattleSide
            {
                Side=side, CorpsId=r.ReadInt64(), FleetId=r.ReadInt64(), IsNavalForce=r.ReadBoolean(),
                EpochTier=r.ReadInt32(), InitialWarships=r.ReadInt32(), RealmId=r.ReadInt32(),
                RealmName=r.ReadString(), CultureFamily=r.ReadString(), TeamRgb=r.ReadUInt32(),
                CommanderName=r.ReadString(), CommanderMartial=r.ReadInt32(), CommanderTrait=r.ReadString(),
                CommanderTraitAdvantage=r.ReadInt32(), InitialSoldiers=r.ReadInt32(),
                Killed=r.ReadInt32(), Routed=r.ReadInt32(), Deserters=r.ReadInt32(), Morale=ReadValue(),
                TerrainAdvantage=r.ReadInt32(), CrossingPenalty=r.ReadInt32(), DiceRoll=r.ReadInt32(), TotalAdvantage=r.ReadInt32(),
                CombatWidthFactor=ReadValue(), AvgCounterEfficiency=ReadValue(), DailyDamageOutput=ReadValue(),
                EffectiveToughness=ReadValue(), TotalPursuit=ReadValue(), TotalScreen=ReadValue(),
                Supply=ReadValue(), Entrenchment=ReadValue(), Fatigue=ReadValue(),
                Committed=r.ReadInt32(), Disposition=(FieldDisposition)r.ReadByte()
            };
            int groups=r.ReadInt32();
            if(groups<1 || groups>1024 || s.RealmId<0 || s.InitialSoldiers<0 || s.Killed<0 || s.Routed<0 || s.Deserters<0 ||
                s.Fatigue<0 || s.Fatigue>100 || s.Supply<0 || s.Supply>1 || s.Disposition>FieldDisposition.Rearguard ||
                (s.IsNavalForce ? s.FleetId<0 || s.CorpsId>=0 : s.CorpsId<0 || s.FleetId>=0))
                throw new InvalidDataException("Invalid campaign force");
            long initial=0;
            for(int i=0;i<groups;i++)
            {
                var arm=(RtsArmType)r.ReadByte();
                int id=r.ReadInt32();
                if(arm>RtsArmType.Artillery || id<0 || id>=EeUnitCatalog.All.Count || EeUnitCatalog.All[id]==null)
                    throw new InvalidDataException("Invalid regiment type");
                var unit=new Ck3RegimentStats
                {
                    Arm=arm, EeSpec=EeUnitCatalog.Get((EeUnitId)id),
                    RawUnits=r.ReadInt32(), ReportedHullLosses=r.ReadInt32(), Label=r.ReadString(),
                    InitialCount=r.ReadInt32(), Count=r.ReadInt32(), Killed=r.ReadInt32(), Routed=r.ReadInt32(),
                    BaseDamage=ReadValue(), BaseToughness=ReadValue(), BasePursuit=ReadValue(), BaseScreen=ReadValue(),
                    CounterEfficiency=ReadValue(), TerrainDamageMul=ReadValue(), TerrainToughnessMul=ReadValue()
                };
                if(unit.InitialCount<0 || unit.Count<0 || unit.Killed<0 || unit.Routed<0 ||
                   unit.Count+(long)unit.Killed+unit.Routed!=unit.InitialCount || unit.ReportedHullLosses<0 ||
                   unit.ReportedHullLosses>unit.RawUnits)throw new InvalidDataException("Invalid regiment balance");
                initial+=unit.InitialCount;
                s.Regiments.Add(unit);
            }
            int knights=r.ReadInt32();
            if(knights<0 || knights>256)throw new InvalidDataException("Invalid officer count");
            for(int i=0;i<knights;i++)s.Knights.Add(new Ck3Knight
            {
                Name=r.ReadString(), Prowess=r.ReadInt32(), Kills=r.ReadInt32(),
                Wounded=r.ReadBoolean(), Slain=r.ReadBoolean(), Captured=r.ReadBoolean()
            });
            s.RecountSoldiers();
            if(initial!=s.InitialSoldiers || s.AliveSoldiers+(long)s.Killed+s.Routed+s.Deserters!=initial)
                throw new InvalidDataException("Unbalanced campaign ledger");
            return s;
        }
    }
}
