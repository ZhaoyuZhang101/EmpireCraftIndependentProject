namespace EmpireCraft.Core
{
    public static partial class TranslateHelper
    {
        // Messages are throttled for three years of this campaign's own calendar.
        internal static void ResetWorldState() => LastLogged.Clear();
    }
}
