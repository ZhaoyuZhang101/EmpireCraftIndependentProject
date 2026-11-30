#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static class TownStrollingRegression
    {
        [MenuItem("Tools/ORBIS/Civilization/Validate civilian street walks")]
        public static void Run()
        {
            var root = new GameObject("Neighbourhood walking checks");
            try
            {
                using var paths = new TownAstarNavigation(root.transform);
                foreach (bool village in new[] { false, true })
                for (byte plan=0; plan<=2; plan++)
                {
                    var town = new TownSettlement("日间散步",Vector2.zero,true,village);
                    town.RestoreLayout(true,plan);
                    town.Restart();
                    paths.BindTown(town);
                    var parked=town.People[2];
                    try { CheckWorkingDay(town,paths); }
                    finally { paths.UnbindTown(town); }
                    CheckRegional(town,paths,parked);
                    if (!village && plan==1) CheckClosedGate(town,paths);
                }
                Debug.Log("Town civilian strolls PASS | working-day visits, distinct painted courtyards, actual street routes, sleep and resumption, closed-gate recovery and zero regional walkers across six layouts");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void Tick(TownSettlement town,TownAstarNavigation paths,float sun)
        {
            paths.BeginResidentFrame(1);
            town.Tick(.12f,60,sun);
            Require(paths.ResidentRequestsThisFrame<=1,"Courtyard selection exceeded the shared path budget");
        }

        static void CheckWorkingDay(TownSettlement town,TownAstarNavigation paths)
        {
            var person=town.People[2];
            var before=person.Position;
            bool walked=false, travelledStreet=false, reachedYard=false, backAtWork=false;
            for (int i=0;i<1800 && !(walked && travelledStreet && reachedYard && backAtWork);i++)
            {
                Tick(town,paths,1);
                if (person.Task==TownSettlement.Activity.Visit && person.HasGoal)
                {
                    Require(person.Destination<town.Completed && town.TryGetStrollArea(person.Destination,out var area) &&
                        area.Contains(person.RouteGoal),"Daytime route is not bound to its completed courtyard");
                    if (person.Walking && (person.Position-before).sqrMagnitude>.00001f)
                    {
                        walked=true;
                        Require(paths.CanWorkAt(town,before,person.Position),"Walker crossed a solid footprint on the way to the courtyard");
                        travelledStreet |= town.StreetDistance(person.Position)<1.3f;
                    }
                }
                if (person.Task==TownSettlement.Activity.Rest && person.Visits>0)
                    reachedYard=town.TryGetStrollArea(person.Destination,out var area) && area.Contains(person.Position);
                if (reachedYard && person.Task is TownSettlement.Activity.Deliver or TownSettlement.Activity.Build)
                    backAtWork=true;
                before=person.Position;
            }
            Require(walked && travelledStreet && reachedYard && backAtWork,
                $"Civilian did not walk from a working shift to its visible yard and return: village={town.Village}, layout={town.LayoutPlan}");

            for (int i = 0; i < 4200 && town.Completed < town.Lots.Length; i++) Tick(town, paths, 1);
            Require(town.Completed==town.Lots.Length,"Expected finished neighborhoods");
            var seen=new HashSet<TownDistrict>();
            var reached=new HashSet<int>();
            int visits=person.Visits;
            bool AllDistricts() => seen.Contains(TownDistrict.Housing) && seen.Contains(TownDistrict.Production) &&
                seen.Contains(TownDistrict.Trade) && (town.Village || seen.Contains(TownDistrict.Civic));
            for (int i=0;i<2600 && !AllDistricts();i++)
            {
                Tick(town,paths,1);
                if (person.Visits==visits) continue;
                visits=person.Visits;
                int lot=person.Destination;
                Require(town.TryGetStrollArea(lot,out var area) && area.Contains(person.Position) &&
                    paths.CanWorkAt(town,person.Position,person.Position),"Walker stopped off its mapped walkable surface");
                reached.Add(lot);
                seen.Add(TownSettlement.DistrictOf(town.Lots[lot].Kind));
            }
            Require(AllDistricts(),
                $"Visits missed a neighborhood: village={town.Village}, layout={town.LayoutPlan}, lots={string.Join(",",reached)}");

            for (int i=0;i<300 && !(person.Task==TownSettlement.Activity.Visit && person.Walking);i++) Tick(town,paths,1);
            Require(person.Task==TownSettlement.Activity.Visit && person.Walking,"Expected an active walk before sunset");
            visits=person.Visits;
            for (int i=0;i<600 && !person.Sleeping;i++) Tick(town,paths,-1);
            Require(person.Sleeping && person.Visits==visits &&
                (person.Position-TownSettlement.Door(town.Lots[town.HomeLot(person)],person.Index)).sqrMagnitude<.0001f,
                "Dusk did not end strolling at the resident's own accessible home");
            for (int i=0;i<600 && person.Visits==visits;i++) Tick(town,paths,1);
            Require(person.Visits>visits,"Daylight failed to restart courtyard visits");

        }

        static void CheckRegional(TownSettlement town,TownAstarNavigation paths,TownSettlement.Resident person)
        {
            var parked=person.Position;
            int visits=person.Visits;
            for (int i=0;i<50;i++) Tick(town,paths,1);
            Require(town.People.Length==0 && paths.BoundTownCount==0 && paths.ResidentRequestsThisFrame==0 &&
                !person.Walking && person.Visits==visits && person.Position==parked,"Regional simulation advanced a parked walker");
        }

        static void CheckClosedGate(TownSettlement town,TownAstarNavigation paths)
        {
            town.RestoreFortifications(true,TownFortifications.TotalWork,15);
            paths.BindTown(town);
            try
            {
                var resident=town.People[2];
                var gate=town.FortificationLayout.Sections[TownFortifications.GateSection(0)];
                var outside=gate.Center-gate.Inward*2.15f;
                resident.Position=outside;
                resident.Task=TownSettlement.Activity.Visit;
                int visits=resident.Visits;
                for (int i=0;i<60;i++) Tick(town,paths,1);
                Require(resident.Visits==visits && resident.Position==outside,"A stroller entered a closed city");
                Require(town.SetGateClosed(0,false),"Could not open the test gate");
                town.AdvanceGateMotion(2);
                for (int i=0;i<1000 && resident.Visits==visits;i++) Tick(town,paths,1);
                Require(resident.Visits>visits && town.TryGetStrollArea(resident.Destination,out var area) && area.Contains(resident.Position),
                    "Visitor failed to return through the reopened gate");
            }
            finally { paths.UnbindTown(town); }
        }

        static void Require(bool value,string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
#endif
