namespace EmpireCraft.Core
{
    // Hand-written halves of the war plots. The mod lets independent realms declare war through a plot that asks the base
    // game for a target and everyone else through its own (empirecraft_war); its standalone core (EC_SERVER), with no base
    // game to ask, gives the second to all of them. So does this.
    public static partial class DiplomacySchemes
    {
        private static Realm Independent(SchemeContext ctx) => null;
    }

    public static partial class EmpireCraftPlotsAddition
    {
        private static bool DeclaresWarElsewhere(Realm kingdom) => false;
    }
}
