// Ported from the EmpireCraft mod: Scripts/Data/RuralSettlement.cs @ e770dbbe. Body kept line-for-line for three-way sync;
// see Port/manifest.json and Tools/PortTool.
namespace EmpireCraft.Core
{

// 城郊的一处镇或村(见 RuralSettlementSystem)：钉在 (x, y) 那一格上，归落在谁的地上的城
public sealed class RuralSettlement
{
    public int id;
    public int x, y;
    public bool town;
    // 镇的大小(格)、有没有矮墙；村不用；关城的等级(1~3)
    public int size;
    // 关城、军城(用户 2026-10-17 "城=关城/军城"：只有城墙、驻军，不住百姓，见 RuralSettlementSystem.FortFactor)
    public bool fort;
    public bool walled;
    // 毡帐村镇(游牧营地的城立的，见 RuralSettlementSystem.YurtGround)：AI 只立在旱地上、只放牧，画成一圈圈毡帐；
    // 随地易主后照旧是毡帐(钉在地上的是这些人家，不随新主人改样)；手动的不限地形、生计，小窗口里可与普通村镇互换
    public bool yurt;
    // 村镇小窗口里手动换的样式(见 RuralSettlementSystem.SetStyle)：style 是画法照哪一系文化(见 CityStyleSystem.Family；空 = 随所在的城)，
    // style_by_hand 记着换过(换成毡帐的不再锁死放牧)
    public string style = "";
    public bool style_by_hand;
    public string name = "";
    public string name_stem = "", name_origin = "";
    // 名字是手改的(改名后不再按文化重起)；按文化起名的版本(0 = 旧版写死的词库，读档时改按文化重起，见 SettlementNaming)
    public bool named_by_hand;
    public int naming_version;
    public double founded = -1d;
    // 毁于兵火的时间(-1 = 完好)
    public double ruined_at = -1d;
    // 布局种子(0 = 按位置；「换个样子」换一个，见 SettlementWindow)
    public long seed;
    // 彻底抹去了(见 RuralSettlementSystem.Erase)：不画、不算数、不重建，只留着占住原处，城郊不再在这里另建
    public bool cleared;
    // 生计(见 LivelihoodSystem：0 农、1 林、2 矿、3 牧、4 渔；-1 = 还没定，按四周地形补定)
    public int trade = -1;
    // 生计是在窗口里手动改的(之后不再按规则自动改)；按第几版规则定的(旧档 0，见 LivelihoodSystem.RulesVersion)
    public bool trade_manual;
    public int trade_rules;
    // 官营(国库出钱建的，见 EnterpriseSystem.Fund)；民营为 false
    public bool state;
    // 下辖聚落成长阶段(-1 = 旧档按 town/walled/size 推算；0 聚落、1 村庄、2 小镇、3 小城/县城、4 大城)
    public int stage = -1;
    // 迁出母城并在此落户的人口，与背景人口份额分开。旧档未记录时为 0。
    public int settled_migrants;
    [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
    public System.Collections.Generic.List<PopGroup> founding_families;
    // 村庄增建次序，每个建址占三位。旧存档无此项按原有屋式恢复。
    [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
    public long building_periods;

    // 赶集路最初两头的方位和第一段的勘界步数。后建的远城不能让老村的田垄转向。
    public sealed class MarketRoad
    {
        public long seed;
        public double first, second;
        public int steps;
        // 第一次丈量时的聚落规模，以及升格前已经给出去的各期宅基地数。
        public int origin = -1, hamlet_sites, village_sites;
        public bool Matches(long layoutSeed) => seed == layoutSeed && steps >= -1 && steps <= 128 &&
            origin >= -1 && origin <= 2 && (uint)hamlet_sites <= 9 && (uint)village_sites <= 15 &&
            System.Math.Abs(first) < 7 && System.Math.Abs(second) < 10;
    }
    [Newtonsoft.Json.JsonProperty(DefaultValueHandling=Newtonsoft.Json.DefaultValueHandling.Ignore)]
    public MarketRoad market_road;

    // 村民自筹的小船随聚落存档。船上的渔获尚未进入任何仓库。
    [Newtonsoft.Json.JsonProperty(NullValueHandling=Newtonsoft.Json.NullValueHandling.Ignore)]
    public Orbis.Flat.FishingFleet fishing_boat;
}
}
