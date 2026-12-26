using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    public enum RtsFieldExercise : byte { Spears, Combined, Powder, Fleet, Landing }

    public sealed partial class RtsFieldBattleSim
    {
        public static EeBattleTheater ExerciseTheater(RtsFieldExercise lesson) => lesson switch
        {
            RtsFieldExercise.Fleet => EeBattleTheater.Naval,
            RtsFieldExercise.Landing => EeBattleTheater.Littoral,
            _ => EeBattleTheater.Land
        };

        // The exercise supplies only the starting roster. Movement, contacts,
        // command, routing and victory all run through the live tactical system.
        // Never ask a capital for facilities or construct a real levy/ship here.
        public static RtsFieldBattleSim CreateExercise(RtsFieldExercise lesson,
            Realm a, uint colourA, Realm b, uint colourB)
        {
            string left=a?.Name??"左军", right=b?.Name??"右军";
            if(lesson==RtsFieldExercise.Powder)
                return new RtsFieldBattleSim(left,a==null?"Huaxia":Names.PeopleOf(a),colourA,1850,-1,a?.Id??-1,
                    right,b==null?"Latin":Names.PeopleOf(b),colourB,1850,-1,b?.Id??-1,RtsBattleEra.EastVsWestGunpowder);

            var theater=ExerciseTheater(lesson);
            var first=ExerciseCompany(lesson,0,out int eraA);
            var second=ExerciseCompany(lesson,1,out int eraB);
            var sim=new RtsFieldBattleSim(theater,true,eraA,eraB,left,colourA,right,colourB,
                0x732ab42u+(uint)lesson);
            sim.DeployEeSide(null,0,a,"",eraA,colourA,null,null,theater!=EeBattleTheater.Land,0,null,first);
            sim.DeployEeSide(null,1,b,"",eraB,colourB,null,null,theater==EeBattleTheater.Naval,0,null,second);
            return sim;
        }

        static List<EeForceRegimentEntry> ExerciseCompany(RtsFieldExercise lesson,int side,out int era)
        {
            var rows=new List<EeForceRegimentEntry>(6);
            int highest=1;
            void Add(EeUnitId id,int strength,int crew=1)
            {
                var spec=EeUnitCatalog.Get(id);
                highest=Math.Max(highest,spec.EpochTier);
                rows.Add(new EeForceRegimentEntry {Spec=spec,RawUnits=strength,Count=strength*crew});
            }
            switch(lesson)
            {
                case RtsFieldExercise.Spears:
                    Add(EeUnitId.BronzeSpearman,176);
                    Add(EeUnitId.CopperAxeman,164);
                    Add(side==0?EeUnitId.StoneSlinger:EeUnitId.SimpleBowman,108);
                    Add(EeUnitId.ScoutOutrider,65);
                    break;
                case RtsFieldExercise.Combined:
                    Add(side==0?EeUnitId.IronSwordsman:EeUnitId.SteelPikeman,268);
                    Add(EeUnitId.IronSwordsman,216);
                    Add(side==0?EeUnitId.HeavyCrossbow:EeUnitId.CompositeArcher,186);
                    Add(side==0?EeUnitId.HeavyCataphract:EeUnitId.LightHorseman,124);
                    Add(EeUnitId.TorsionCatapult,5,8);
                    break;
                case RtsFieldExercise.Landing when side==1:
                    Add(EeUnitId.ModernAssault,310);
                    Add(EeUnitId.AtgmSamSquad,108);
                    Add(EeUnitId.BattleTank,16,6);
                    Add(EeUnitId.HeavyHowitzer,8,8);
                    Add(EeUnitId.TacticalBomber,5,12);
                    break;
                case RtsFieldExercise.Landing:
                case RtsFieldExercise.Fleet:
                    Add(EeUnitId.FleetDestroyer,6,60);
                    Add(EeUnitId.MissileBattlecruiser,3,80);
                    Add(EeUnitId.AircraftCarrier,1,70);
                    Add(EeUnitId.PropFighter,4,12);
                    if(lesson==RtsFieldExercise.Landing)Add(EeUnitId.ModernAssault,144);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(lesson));
            }
            era=highest;
            return rows;
        }
    }
}
