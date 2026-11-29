using System;
using System.Diagnostics;
using System.Threading;

namespace Orbis.Flat
{
    /// <summary>
    /// Thread-safe, zero-allocation progress channel for background world generation and terrain rebuilds.
    /// </summary>
    public static class FlatGenerationProgress
    {
        static int active;
        static int permille;
        static int workers = 1;
        static long startTimestamp;
        static volatile string stageText = string.Empty;

        public static bool IsActive => Volatile.Read(ref active) != 0;

        public static void Begin(string initialStage, int workerThreads) => Begin(initialStage, workerThreads, false);

        public static void Begin(string initialStage, int workerThreads, bool continueLoading)
        {
            if (!continueLoading || Interlocked.Read(ref startTimestamp) == 0)
            {
                Interlocked.Exchange(ref startTimestamp, Stopwatch.GetTimestamp());
                Volatile.Write(ref permille, 15);
            }
            else Volatile.Write(ref permille, 890);
            Volatile.Write(ref workers, Math.Max(1, workerThreads));
            stageText = initialStage ?? string.Empty;
            Volatile.Write(ref active, 1);
        }

        public static void Report(float fraction, string stage = null)
        {
            if (Volatile.Read(ref active) == 0) return;
            int target = Math.Max(0, Math.Min(1000, (int)Math.Round(fraction * 1000f)));
            int current = Volatile.Read(ref permille);
            if (target > current) Volatile.Write(ref permille, target);
            if (!string.IsNullOrEmpty(stage)) stageText = stage;
        }

        public static void End()
        {
            Volatile.Write(ref permille, 1000);
            Volatile.Write(ref active, 0);
        }

        public static void Snapshot(out float fraction, out string stage, out double elapsedSeconds, out int workerCount)
        {
            fraction = Volatile.Read(ref permille) * 0.001f;
            stage = stageText ?? string.Empty;
            workerCount = Math.Max(1, Volatile.Read(ref workers));
            long start = Volatile.Read(ref startTimestamp);
            elapsedSeconds = start > 0 ? Math.Max(0.0, (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency) : 0.0;
        }
    }
}
