using System;
using System.Threading.Tasks;
using Jint;
using Jint.Native;
using UnityEngine;

namespace Orbis.Flat
{
    // A duel owns its two original JS controllers. The shared interpreter is used on one
    // worker at a time. Only the main thread loads Unity resources or touches scene objects.
    internal sealed class TownHanDuel
    {
        const string Path = "ORBIS/CivilizationDemo/Han/";
        const double Rate = 60;
        const int BatchLimit = 8;
        static Task<Runtime> runtime;
        static readonly object interpreterLock = new object();
#if UNITY_EDITOR
        internal static double StartupMilliseconds => runtime?.Status == TaskStatus.RanToCompletion ? runtime.Result.StartupMilliseconds : 0;
#endif

        sealed class Runtime
        {
            internal readonly Engine Engine = new Engine();
            internal readonly JsValue Create, Step;
#if UNITY_EDITOR
            internal readonly double StartupMilliseconds;
#endif
            internal Runtime(string source, string host)
            {
#if UNITY_EDITOR
                var timer = System.Diagnostics.Stopwatch.StartNew();
#endif
                Engine.Execute(source, "han-mmo");
                Engine.Execute(host, "TownDuel");
                var api = Engine.GetValue("OrbisTownCombat");
                Create = api.Get("create");
                Step = api.Get("step");
#if UNITY_EDITOR
                StartupMilliseconds = timer.Elapsed.TotalMilliseconds;
#endif
            }
        }

        internal readonly struct Pose
        {
            internal readonly string Name;
            internal readonly float Seconds;
            internal Pose(string name, float seconds) { Name = name; Seconds = seconds; }
        }

        internal sealed class Frame
        {
            internal Pose Guard, Enemy;
            internal int[] Events;
        }

        internal static void Warm()
        {
            if (runtime != null) return;
            string source = Resources.Load<TextAsset>(Path + "CombatModule").text;
            string adapter = Resources.Load<TextAsset>(Path + "TownDuel").text;
            runtime = Task.Run(() => new Runtime(source, adapter));
        }

        readonly int seed;
        readonly JsValue[] arguments = new JsValue[6];
        JsValue handle;
        Task<Frame> pending;
        double accumulated;
        float lastClock;
        internal Frame Current { get; private set; }
        internal TownHanDuel(int seed, float clock) { this.seed = seed; lastClock = clock; }

        // A stalled/cold worker must never replay seconds of old contact on the resumed camera.
        // Retain a short substep backlog, and consume the published events exactly once.
        internal int[] Advance(float clock, float separation, float guardYaw, float enemyYaw)
        {
            float elapsed = clock - lastClock;
            lastClock = clock;
            if (elapsed <= 0) return null;
            accumulated = Math.Min(BatchLimit, accumulated + elapsed * Rate);
            int[] events = null;
            if (pending != null)
            {
                if (!pending.IsCompleted) return null;
                Current = pending.GetAwaiter().GetResult();
                pending = null;
                events = Current.Events;
            }

            int ticks = (int)accumulated;
            if (ticks > 0 && runtime.IsCompleted)
            {
                var vm = runtime.GetAwaiter().GetResult();
                accumulated -= ticks;
                pending = Task.Run(() => Run(vm, ticks, separation, guardYaw, enemyYaw));
            }
            return events;
        }

        Frame Run(Runtime vm, int ticks, float separation, float guardYaw, float enemyYaw)
        {
            lock (interpreterLock)
            {
                handle ??= vm.Engine.Call(vm.Create, (JsValue)seed);
                arguments[0] = handle;
                arguments[1] = ticks;
                arguments[2] = separation;
                arguments[3] = guardYaw;
                arguments[4] = enemyYaw;
                arguments[5] = -1; // let the encounter AI provide the original buttons
                var output = vm.Engine.Call(vm.Step, arguments).AsArray();
                int count = (int)output.Length - 4;
                var frame = new Frame {
                    Guard = new Pose(output[0].AsString(), (float)output[1].AsNumber()),
                    Enemy = new Pose(output[2].AsString(), (float)output[3].AsNumber())
                };
                if (count > 0)
                {
                    frame.Events = new int[count];
                    for (int i = 0; i < count; i++) frame.Events[i] = (int)output[i + 4].AsNumber();
                }
                return frame;
            }
        }
    }
}
