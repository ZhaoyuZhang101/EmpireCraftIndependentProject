namespace Orbis.Flat
{
    // Sight of an already recorded strategic volley establishes a baseline.
    // Only a later event observed in the same close view starts a performance.
    internal struct TownVolleyCue
    {
        internal const float Flash = .78f, Impact = 1.43f, End = 2.47f;
        int month;
        bool observing;
        internal bool Observe(int current)
        {
            bool fresh = observing && current >= 0 && current > month;
            month = current; observing = true;
            return fresh;
        }
        internal void Reset() { observing = false; month = -1; }
        internal static int Phase(float age) => age < 0 || age >= End ? 0 : age < Flash ? 1 :
            age < Flash + .13f ? 2 : age < Impact ? 3 : 4;
    }
}
