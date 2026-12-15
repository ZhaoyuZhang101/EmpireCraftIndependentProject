namespace EmpireCraft.Core
{
    // Economy getters also perform migrations and bootstrap new cultures.
    // A timetable, especially a future-era preview, must not do either.
    // Read only cultures already bound by the simulation and laws already
    // enacted. Reuse the engine's own feature aggregation and era thresholds.
    public static partial class TechnologySystem
    {
        internal static int ExistingRailTier(string culture)=>
            !string.IsNullOrEmpty(culture) && _states.ContainsKey(culture)?GetEraTier(culture):0;
    }

    public static partial class InstitutionSystem
    {
        internal static bool RailClosedByLaw(string culture)=>
            !string.IsNullOrEmpty(culture) && _cultureStates.TryGetValue(culture,out var state) &&
            state.enacted_node_ids!=null && ComputeFeature(state.enacted_node_ids,"closed_country")>0;
    }

    internal static class IntercityRailPolicy
    {
        internal static string Culture(Realm realm)
        {
            string family=realm.GetOrCreate(true)?.realm_culture;
            return !string.IsNullOrEmpty(family)?family:Cultures.FamilyOf(realm.Culture);
        }

        internal static int Era(string culture)
        {
            // Same timetable eligibility as CityViewBuilder.EraOf. The core
            // assembly has no dependency on street meshes or Unity classes.
            int tier=TechnologySystem.ExistingRailTier(culture);
            return tier>=8?5:tier>=6?4:0;
        }

        internal static bool Open(Realm realm,string culture)
        {
            // Same order as TradeRouteSystem.Closed: treaties take precedence
            // over local law, then the market leader sets the common tariff.
            var data=realm.GetOrCreate(true);
            if(data!=null && TradeRouteSystem.TreatyPartner(realm)!=null)return true;
            if(InstitutionSystem.RailClosedByLaw(culture))return false;
            if(data==null)return true;
            var market=CommodityMarketSystem.RootOf(realm);
            var leader=market?.GetOrCreate(true);
            if(leader==null || TradeRouteSystem.TreatyPartner(market)!=null)return true;
            return (TradePolicy)leader.market_policy!=TradePolicy.Closed &&
                (market==realm || !InstitutionSystem.RailClosedByLaw(Culture(market)));
        }
    }
}
