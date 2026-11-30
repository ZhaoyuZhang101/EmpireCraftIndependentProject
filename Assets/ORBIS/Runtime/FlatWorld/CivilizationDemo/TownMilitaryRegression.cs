#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownMilitaryRegression
    {
        [MenuItem("Tools/ORBIS/Civilization/Validate town watch and old field assignments")]
        public static void Run()
        {
            var root=new GameObject("Town watch and mobilisation checks");
            try
            {
                using var paths=new TownAstarNavigation(root.transform);
                foreach (bool village in new[] { false,true })
                {
                    var town=new TownSettlement("城防与部队",Vector2.zero,true,village);
                    paths.BindTown(town);
                    try { Check(town,paths); } finally { paths.UnbindTown(town); }
                }
                Debug.Log("Town military PASS | voluntary infantry watch, no unpaid specialist slots, no specialist gate shifts and V3 citizen/cargo migration");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void Check(TownSettlement town,TownAstarNavigation paths)
        {
            const int index=1;
            Require(town.AssignGuard(index,TownGuardRole.Infantry),"A new unfunded town cannot assign an existing citizen to the watch");
            var guard=town.People[index];
            if (guard.NightShift) town.ChangeWatchShift(index);
            for (int i=0;i<480 && !guard.AtPost;i++) { paths.BeginResidentFrame(1); town.Tick(.12f,40,1); }
            Require(guard.Task==TownSettlement.Activity.Guard && guard.AtPost && town.ChangeWatchShift(index),
                "Infantry failed to reach its gate or change shifts");
            foreach (var role in new[] {TownGuardRole.Archer,TownGuardRole.Cavalry,TownGuardRole.Artillery})
            {
                Require(!town.AssignGuard(index,role) && !town.AssignFieldTroop(index,role) && !town.Recruit(role) && town.Recruited(role)==0,
                    "An unfunded field specialist bypassed the recruitment desk");
            }
            guard.GuardRole=TownGuardRole.Cavalry; guard.NightShift=true; guard.Task=TownSettlement.Activity.Guard;
            guard.Carrying=new TownCargo {Wood=3,Grain=4};
            var identity=guard.Name; var trade=guard.Trade;
            Require(!town.ChangeWatchShift(index),"A field soldier can take a gate shift");
            var previous=town.CaptureWork();
            // The V3 layout is byte-for-byte the same as V4. Its free assignments imply no enlisted corps.
            previous[3]=0x33;
            town.RestoreWork(previous);
            var restored=town.People[index];
            Require(restored.Name==identity && restored.Trade==trade && restored.Carrying.Wood==3 && restored.Carrying.Grain==4 &&
                restored.GuardRole==TownGuardRole.Civilian && !restored.NightShift && restored.Task==TownSettlement.Activity.Unload,
                "Migration lost an old military citizen, cargo or original job");
        }

        static void Require(bool result,string message)
        {
            if (!result) throw new InvalidOperationException(message);
        }
    }
}
#endif
