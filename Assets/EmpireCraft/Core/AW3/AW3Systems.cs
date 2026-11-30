using System;

namespace EmpireCraft.Core
{
    // Master scheduler and toggle for AncientWarfare 3.0 (AW3) fusion systems running inside
    // EmpireCraft.Core. Invoked cleanly from PortedSystems.Month under fault isolation &
    // per-slot timing, keeping bare-skeleton worlds and determinism 100% intact.
    public static class AW3Systems
    {
        public static bool Enabled = true;

        // Monthly pass (Phases 1–3 adapters register here in deterministic order).
        public static void Month(EmpireWorld w)
        {
            if (!Enabled || w == null || w.AW3 == null) return;
            // Phase 0 intentionally keeps Monthly a deterministic zero-allocation no-op until
            // Phase 1A (Hundred Schools) & Phase 1B (Court/Exams/Bureaus/Harem) plug in.
        }

        // Yearly pass (invoked when w.Month % 12 == 0).
        public static void Year(EmpireWorld w)
        {
            if (!Enabled || w == null || w.AW3 == null) return;
            // Phase 1A+ annual school/exam/unrest ticks attach here.
        }
    }
}
