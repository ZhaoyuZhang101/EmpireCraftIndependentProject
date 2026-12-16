using System;

namespace EmpireCraft.Core
{
    // Hand-written half of NomadRaidSystem: when the steppe's year is settled and what presses its peoples to ride out.
    //
    // In the mod a base-game world age (an ice age, an age of dark) bore hardest on them. This world has seasons instead:
    // the hardship is the winter at a realm's capital, from the map's own monthly temperatures, and it lifts again in
    // spring. The yearly round (pressure, feuds over pasture, leagues and raids) therefore falls in midwinter: January
    // for the realms north of the equator, July for those south of it. Winter comes every year, so it is not announced.
    //
    // The herds the mod counts animal by animal are not kept here: a city's herds are full, less what a drought, flood,
    // hail or locust year takes (DisasterSystem, the same share as of the harvest). The rest is the mod's own reckoning.
    public static partial class NomadRaidSystem
    {
        private const int NorthernMidwinter = 1, SouthernMidwinter = 7;
        // A month this far below freezing is as hard as a winter gets.
        private const float BitterColdCelsius = 25f;

        public static void TryMonthlyScan()
        {
            EmpireWorld world = EmpireWorld.Current;
            if (world?.LiveRealms == null || ModClass.IS_CLEAR) return;
            if (!ReferenceEquals(_world, world))
            {
                _world = world;
                _lastMonth = -1d;
            }
            double now = GameClock.Now;
            if (_lastMonth >= 0d && now >= _lastMonth && GameClock.MonthsSince(_lastMonth) < 1) return;
            _lastMonth = now;
            try
            {
                TurnSeason(world);
                MonthTick();
            }
            catch (Exception exception)
            {
                LogService.LogWarning($"{LogTag} 月度结算失败: {exception.Message}");
            }
            int month = GameClock.Month;
            // A world's first winter passes before anyone rides.
            if (month != NorthernMidwinter && month != SouthernMidwinter || world.Month < 12) return;
            YearSlices.Start(() =>
            {
                ClearYear();
                _yearNow = now;
                foreach (Realm kingdom in world.LiveRealms)
                    if (Alive(kingdom) && Midwinter(world, kingdom) == month) YearCandidates.Add(kingdom);
            }, StepYear);
        }

        private static int Midwinter(EmpireWorld world, Realm kingdom) =>
            world.Map.Latitude(kingdom.Capital.Tile) >= 0f ? NorthernMidwinter : SouthernMidwinter;

        // How hard this month is on the herds of a nomad realm (0 unless its capital freezes).
        private static float SeasonHardship(EmpireWorld world, Realm kingdom, bool nomad)
        {
            float celsius = world.Map.Temperature[kingdom.Capital.Tile * 12 + GameClock.Month - 1];
            return SteppeRules.Era(nomad, celsius < 0f, true, -celsius / BitterColdCelsius);
        }

        // The winter's share of the pressure follows the months between two yearly rounds.
        private static void TurnSeason(EmpireWorld world)
        {
            foreach (Realm kingdom in world.LiveRealms)
            {
                SteppeState state = kingdom?.Record == null ? null : kingdom.GetOrCreate().steppe;
                if (state == null || state.pressure_at < 0d || !Alive(kingdom)) continue;
                state.era = SeasonHardship(world, kingdom, IsNomad(kingdom));
                state.pressure = SteppeRules.Total(state.era, state.herd, state.treasury, state.market);
            }
        }

        private static void Assess(Realm kingdom, double now)
        {
            SteppeState state = State(kingdom);
            if (state.watch_since < 0d) state.watch_since = now;
            bool nomad = IsNomad(kingdom);
            state.era = SeasonHardship(EmpireWorld.Current, kingdom, nomad);
            int cities = 0, famine = 0;
            float herds = 0f;
            foreach (City city in kingdom.Cities)
            {
                if (city?.Record == null || city.IsGone()) continue;
                cities++;
                if (FamineUnrestSystem.InFamine(city)) famine++;
                herds += DisasterSystem.HarvestFactor(city);
            }
            state.herd = SteppeRules.Herd(nomad, cities > 0 ? famine / (float)cities : 0f, cities > 0 ? herds / cities : 1f);
            if (TreasurySystem.Enabled(kingdom))
            {
                long reserve = TreasurySystem.SafetyReserve(kingdom);
                float ratio = reserve > 0 ? (float)kingdom.GetTreasuryBalance() / reserve : 1f;
                TreasuryReport report = TreasurySystem.Report(kingdom);
                state.treasury = SteppeRules.Treasury(CorpsSystem.Unpaid(kingdom), ratio, report.months >= 3 && report.operating_balance < 0);
                if (SteppeOrderSystem.Gifted(state)) state.treasury *= 0.5f;
            }
            else state.treasury = 0f;
            TrackTribute(kingdom, state, now);
            state.market = SteppeRules.Market(nomad, TributeCut(state) != null, MarketCut(state), SteppeOrderSystem.GiftCut(state) != null);
            state.pressure = SteppeRules.Total(state.era, state.herd, state.treasury, state.market);
            state.pressure_at = now;
        }
    }
}
