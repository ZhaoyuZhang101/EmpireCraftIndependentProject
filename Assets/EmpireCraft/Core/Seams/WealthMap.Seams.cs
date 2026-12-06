namespace EmpireCraft.Core
{
    public static partial class WealthMap
    {
        // City keys are local to each world. The economic circles read both these caches.
        internal static void ResetWorldState()
        {
            _scores.Clear();
            _ranked = System.Array.Empty<float>();
            _rankedAt = float.NegativeInfinity;
        }
    }
}
