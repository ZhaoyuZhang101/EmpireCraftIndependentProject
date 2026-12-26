using System;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        void BuildMilitaryForces(EmpireWorld world, Realm realm, VisualElement page)
        {
            var summary = EeCityMilitarySystem.BuildSummary(world, realm);
            int open = 0, contested = 0, closed = 0;
            var ports = Arc.ListBlock();
            foreach (var city in realm.Cities)
            {
                var state = EeCityMilitarySystem.PortAccess(world, city);
                if (state == EePortAccess.Inland) continue;
                if (state == EePortAccess.Blockaded) closed++;
                else if (state == EePortAccess.Contested) contested++;
                else open++;
                string label = state == EePortAccess.Blockaded ? "遭封锁" : state == EePortAccess.Contested ? "争夺中" : "畅通";
                Arc.ListRow(ports, city.Name, Arc.Badge(label,
                    state == EePortAccess.Blockaded ? "r" : state == EePortAccess.Contested ? "y" : "g"), "");
            }
            page.Add(Arc.Head("驻军与港防", realm.Name + " · " + summary.EpochName));
            page.Add(Arc.KpiRow(
                ("陆军", $"{summary.TotalLandCorps} 军 · {Arc.Count(summary.TotalLandSoldiers)} 人", "r", false),
                ("舰队", $"{summary.TotalFleets} 支 · {summary.TotalWarships} 艘", "c", false),
                ("港口", $"{open + contested + closed} 处", "y", false),
                ("遭封锁", $"{closed} 处", closed > 0 ? "r" : "g", false)));

            var drill = Arc.InfoCard("演武场", "TabWarfare", Arc.Badge("独立兵力 · 不计战损","g"));
            var lessons = Arc.Row();
            lessons.style.flexWrap=Wrap.Wrap;
            foreach (RtsFieldExercise lesson in Enum.GetValues(typeof(RtsFieldExercise)))
            {
                var go=Arc.Button(TownCivilizationDemo.ExerciseName(lesson), null, Arc.ButtonKind.Plain,
                    () => RequestExercise(realm,lesson));
                go.style.flexGrow=1;
                go.style.marginRight=4;
                go.name="field-drill-"+lesson;
                go.tooltip="使用演练编制，不征召士兵、不消耗装备、不改变科技。";
                lessons.Add(go);
            }
            drill.Add(lessons);
            page.Add(drill);
            var grid = Arc.Grid(2);
            var buildings = Arc.InfoCard("军事建筑与训练", "place_city");
            var rows = Arc.ListBlock();
            for (int i = 0; i < summary.BuiltCounts.Length; i++)
            {
                int count = summary.BuiltCounts[i];
                int tier = summary.MaxLevels[i];
                string name = EeUnitCatalog.BuildingName((EeMilitaryBuildingKind)i, tier > 0 ? tier : summary.EpochTier);
                Arc.ListRow(rows, name, Arc.Badge(count > 0 ? $"{count} 座" : "未建成", count > 0 ? "g" : "m"),
                    count > 0 ? $"平均训练进度 {Math.Round(100 * summary.AvgTrainProgress[i])}%" : "");
            }
            buildings.Add(rows);
            Arc.GridAdd(grid, buildings);
            var access = Arc.InfoCard("沿岸通航", "TabWarfare");
            if (open + contested + closed == 0) Arc.ListRow(ports, "内陆城邦", Arc.Badge("无海港", "m"), "");
            access.Add(ports);
            Arc.GridAdd(grid, access);
            page.Add(grid);
        }
    }
}
