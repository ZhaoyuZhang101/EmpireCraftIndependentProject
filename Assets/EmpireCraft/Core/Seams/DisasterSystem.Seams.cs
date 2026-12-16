namespace EmpireCraft.Core
{
    // Hand-written half of DisasterSystem. The mod spoils a stricken city's stored food only where townsfolk are units on
    // the map; with a counted population the harvest itself falls (HarvestFactor), and that is always the case here.
    public static partial class DisasterSystem
    {
        private static void SpoilStock(City city) { }
    }
}
