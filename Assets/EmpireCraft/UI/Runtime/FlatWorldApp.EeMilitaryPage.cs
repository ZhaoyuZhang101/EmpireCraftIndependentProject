using System;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        /// <summary>
        /// Lacquer-styled Empire Earth All-Arms Evolution & City Military Building Auto-Production Page:
        ///   - Displays Realm Epoch (1..11), Intra-Epoch Metallurgy/Doctrine Refit Bonuses, and One-Click Force Refit
        ///   - Lists all 6 City Military Building Slots (Barracks, Range, Stable/Factory, Siege/Foundry, Dockyard, Airbase)
        ///     with AI construction counts, building Epoch tiers, and continuous AI production progress
        ///   - Renders all 9 Empire Earth Unit Progression Chains (Melee, Ranged/AT-SAM, Cavalry/Armor, Siege/Artillery,
        ///     Naval Escort, Naval Capital/Shore-Bombard, Naval Strike/Carrier, Air Fighter, Air Bomber/Gunship)
        /// </summary>
        void BuildStateMilitaryEeV5(EmpireWorld w, Realm r, VisualElement page, ArchiveWindow win)
        {
            var sum = EeCityMilitarySystem.BuildSummary(w, r);
            var refitChip = Arc.Chip("一键全军换装升级", true, () =>
            {
                EeCityMilitarySystem.UpgradeRealmForcesNow(w, r);
                win?.Go(win.Page);
            });
            page.Add(Arc.Head("军备建筑与兵种演进", $"{r.Name} · {sum.EpochName}（第 {sum.EpochTier} 代）", refitChip));

            page.Add(Arc.KpiRow(
                ("军工时代", sum.EpochName, "y", true),
                ("陆战军团", $"{sum.TotalLandCorps} 军 · {Arc.Count(sum.TotalLandSoldiers)}", "r", false),
                ("水师舰队", $"{sum.TotalFleets} 支 · {sum.TotalWarships} 舰", "c", false),
                ("同代精研", $"攻+{Math.Round((sum.RefitBonus.AttackMul - 1f) * 100f)}% 甲+{Math.Round((sum.RefitBonus.ArmorMul - 1f) * 100f)}%", "g", false)));

            var grid = Arc.Grid(2);

            // Card 1: City Military Buildings & AI Auto-Production Status
            var bCard = Arc.InfoCard("城池军事建筑 · AI自动营建与募兵", "place_city", Arc.Badge($"辖 {r.Cities.Count} 城", "y"));
            var bList = Arc.ListBlock();
            for (int k = 0; k < 6; k++)
            {
                var kind = (EeMilitaryBuildingKind)k;
                int built = sum.BuiltCounts[k];
                int maxLv = sum.MaxLevels[k];
                int progPct = (int)Math.Round(sum.AvgTrainProgress[k] * 100f);
                string bName = EeUnitCatalog.BuildingName(kind, Math.Max(1, maxLv > 0 ? maxLv : sum.EpochTier));
                var badge = built > 0 ? Arc.Badge($"Lv.{maxLv}", "g") : Arc.Badge("待解锁", "m");
                string rightText = built > 0 ? $"{built} 座 · 排产 {progPct}%" : "0 座";
                Arc.ListRow(bList, bName, badge, rightText);
            }
            bCard.Add(bList);
            bCard.Add(Arc.Verdict(sum.BuiltCounts[(int)EeMilitaryBuildingKind.NavalDockyard] > 0
                ? $"沿海船坞已自动投产战舰并派出 {sum.TotalFleets} 支舰队巡弋外海"
                : "内陆城池正由 AI 自动升级兵营、靶场、马厩与攻城火炮作坊"));
            Arc.GridAdd(grid, bCard);

            // Card 2: Cross-Domain Counter Matrix Summary (Land / Sea / Air / Littoral)
            var cCard = Arc.InfoCard("陆海空全战克制法则", "TabWarfare", Arc.Badge("EE克制链", "r"));
            var cList = Arc.ListBlock();
            Arc.ListRow(cList, "步骑弓炮（陆战）", Arc.Badge("1.5~1.8x", "y"), "长枪反坦>骑坦>弓炮>步阵");
            Arc.ListRow(cList, "驱潜战航（海战）", Arc.Badge("1.6~1.9x", "c"), "驱逐护卫>潜艇>战列航母");
            Arc.ListRow(cList, "岸轰抢滩（陆vs海）", Arc.Badge("跨海对射", "o"), "战列舰岸轰 · 岸炮反击敌舰");
            Arc.ListRow(cList, "制空轰炸（空战）", Arc.Badge("2.1x制空", "g"), "战机猎杀轰炸 · 轰炸毁伤坦舰");
            cCard.Add(cList);
            cCard.Add(Arc.Verdict("大地图后台数值自动推演；点任意陆战/海战/陆海战徽标即切入3D实时全战模式"));
            Arc.GridAdd(grid, cCard);

            page.Add(grid);

            // Full-width Card 3: 9 Empire Earth Unit Progression Chains (Stone Age -> Nano Space Age)
            var uCard = Arc.InfoCard("九大兵种谱系跨时代升级树（随民族科技自动解锁换装）", "TabMilitary", Arc.Badge($"{sum.EpochName}", "y"));
            var uList = Arc.ListBlock();

            for (int lineIdx = 0; lineIdx <= (int)EeUnitLine.AirStrike; lineIdx++)
            {
                var line = (EeUnitLine)lineIdx;
                bool unlocked = EeUnitCatalog.TryResolveBestInLine(sum.Culture, line, sum.EpochTier, out var cur, out var next);
                string statInline = unlocked && cur != null
                    ? $" [攻{Math.Round(cur.BaseAttack * sum.RefitBonus.AttackMul):0}/甲{Math.Round(cur.BaseArmor * sum.RefitBonus.ArmorMul):0}/距{cur.Range:0}]"
                    : "";
                string curText = unlocked && cur != null
                    ? $"{EeUnitCatalog.LineName(line)}：{cur.Name}{statInline} · {cur.CounterSummary}"
                    : $"{EeUnitCatalog.LineName(line)}：尚未列装 · 需研发对应时代前置科技";
                var tag = unlocked && cur != null
                    ? Arc.Badge($"T{cur.EpochTier}·{(cur.Domain == EeDomain.Sea ? "海" : cur.Domain == EeDomain.Air ? "空" : "陆")}", cur.Domain == EeDomain.Sea ? "c" : cur.Domain == EeDomain.Air ? "g" : "y")
                    : Arc.Badge("未解锁", "m");
                string nextCol = next != null
                    ? $"下一代 → {next.Name} (T{next.EpochTier})"
                    : "已达终极代际";
                Arc.ListRow(uList, curText, tag, nextCol);
            }
            uCard.Add(uList);
            uCard.Add(Arc.Verdict("各城军备建筑随文化科技突破自动换产新一代兵种，旧军团与舰队逐批自动换装"));
            page.Add(uCard);
        }
    }
}
