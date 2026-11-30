using UnityEngine;

namespace Orbis.Flat
{
    // Presentation timing is shared with the garrison so a sentry meets the
    // opposing figure only once it actually reaches that sentry's parapet.
    internal static class TownWallEncounter
    {
        internal const float ApproachSeconds = 1.05f, ClimbSeconds = 2.10f, ExchangeSeconds = 1.50f;
        internal static float LocalSeconds(float seconds, int slot) => seconds - slot * .36f;
        internal static bool AtParapet(float seconds, int slot) => LocalSeconds(seconds, slot) >= ApproachSeconds + ClimbSeconds;
        internal static float StrikePhase(float seconds, int slot) =>
            Mathf.Repeat(Mathf.Max(0, LocalSeconds(seconds, slot) - ApproachSeconds - ClimbSeconds) / ExchangeSeconds, 1);
    }
}
