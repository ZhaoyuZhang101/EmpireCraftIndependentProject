namespace EmpireCraft.Core
{
    public static partial class FeudalVassalService
    {
        static int _warPowerMonth = -1;

        internal static void ResetWorldState()
        {
            WarPowerCache.Clear();
            _warPowerMonth = -1;
        }

        public static double GetWarPower(Realm kingdom, bool defending, Realm excluded = null)
        {
            if (kingdom == null || kingdom.IsGone()) return 0d;
            // Multiple simulation months can run in one rendered frame, and realm keys restart on load.
            int month = EmpireWorld.Current?.Month ?? -1;
            if (month != _warPowerMonth)
            {
                WarPowerCache.Clear();
                _warPowerMonth = month;
            }
            var key = (kingdom.Key, defending, excluded?.Key ?? -1L);
            float now = FrameClock.unscaledTime;
            if (WarPowerCache.TryGetValue(key, out var cached) && now >= cached.at && now - cached.at < WarPowerCacheSeconds)
                return cached.power;
            if (WarPowerCache.Count > 4000) WarPowerCache.Clear();
            double power = ComputeWarPower(kingdom, defending, excluded);
            WarPowerCache[key] = (power, now);
            return power;
        }
    }
}
