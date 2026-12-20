using System;
using System.Collections.Generic;

namespace EmpireCraft.Core
{
    // Hand-written half of EmpirePartitionSystem: the colour of an empire split off from another.
    //
    // The mod picks, from the base game's fixed list of realm colours, the free one farthest from the old empire's.
    // There is no list here (Palette works colours out from a key), so a handful of keys of the new empire stand in.
    public static partial class EmpirePartitionSystem
    {
        private const int ColourChoices = 24;

        private static void DistinctColor(Empire source, Empire twin)
        {
            Tint own = source?.GetColor();
            Realm core = twin?.CoreKingdom;
            if (own == null || core == null) return;
            EcColor main = own.Main;
            var taken = new HashSet<uint>();
            foreach (Empire empire in ModClass.EMPIRE_MANAGER)
                if (empire?.data != null && empire != twin && !empire.IsGone() && empire.GetColor() is Tint used) taken.Add(used.Main.Rgb);
            Tint best = null;
            float farthest = -1f;
            for (int i = 0; i < ColourChoices; i++)
            {
                Tint tint = Palette.Realms.ColorFor(unchecked(core.Key * 7919L + i * 104729L));
                EcColor other = tint.Main;
                if (taken.Contains(other.Rgb)) continue;
                float distance = Math.Abs(other.r - main.r) + Math.Abs(other.g - main.g) + Math.Abs(other.b - main.b);
                if (distance <= farthest) continue;
                farthest = distance;
                best = tint;
            }
            if (best == null) return;
            core.UpdateColor(best);
            twin.UpdateColor(best);
        }
    }
}
