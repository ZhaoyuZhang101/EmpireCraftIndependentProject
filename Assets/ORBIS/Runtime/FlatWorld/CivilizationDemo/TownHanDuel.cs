using System;
using System.Threading;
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
        sealed class Runtime
        {
            internal readonly Engine Engine;
            internal readonly JsValue Create, Step;
#if UNITY_EDITOR
            internal readonly double StartupMilliseconds;
#endif
            internal Runtime(string source, string host, CancellationToken token)
            {
#if UNITY_EDITOR
                var timer = System.Diagnostics.Stopwatch.StartNew();
#endif
                Engine = new Engine(options => options.CancellationToken(token));
                try
                {
                    Engine.Execute(source, "han-mmo");
                    Engine.Execute(host, "TownDuel");
                    var api = Engine.GetValue("OrbisTownCombat");
                    Create = api.Get("create");
                    Step = api.Get("step");
                }
                catch { Engine.Dispose(); throw; }
#if UNITY_EDITOR
                StartupMilliseconds = timer.Elapsed.TotalMilliseconds;
#endif
            }
        }

        internal readonly struct Pose
        {
            internal readonly string Name;
            internal readonly float Seconds, Recoil, Side;
            internal readonly Vector2 Shudder;
            internal Pose(Jint.Native.Array.ArrayInstance output, int actor)
            {
                Name = output[actor*2].AsString();
                Seconds = (float)output[actor*2+1].AsNumber();
                int offset = 4 + actor*4;
                Recoil = (float)output[offset].AsNumber();
                Side = (float)output[offset+1].AsNumber();
                Shudder = new Vector2((float)output[offset+2].AsNumber(), (float)output[offset+3].AsNumber());
            }
        }

        internal sealed class Frame
        {
            internal Pose Guard, Enemy;
            internal int[] Events;
        }

        internal sealed class Session : IDisposable
        {
            readonly CancellationTokenSource lifetime = new CancellationTokenSource();
            Task<Runtime> runtime;
            int jobs;
#if UNITY_EDITOR
            internal double StartupMilliseconds => runtime?.Status == TaskStatus.RanToCompletion ? runtime.Result.StartupMilliseconds : 0;
            internal bool Retired => runtime == null && Volatile.Read(ref jobs) == 0;
#endif
            internal Session()
            {
                string source = Resources.Load<TextAsset>(Path + "CombatModule").text;
                string adapter = Resources.Load<TextAsset>(Path + "TownDuel").text;
                var token = lifetime.Token;
                runtime = Schedule(() => new Runtime(source, adapter, token));
            }

            Task<T> Schedule<T>(Func<T> work) where T : class
            {
                var token = lifetime.Token;
                Interlocked.Increment(ref jobs);
                return Task.Run(() => {
                    try { return token.IsCancellationRequested ? null : work(); }
                    catch (Exception) when (token.IsCancellationRequested) { return null; }
                    finally { Interlocked.Decrement(ref jobs); }
                });
            }

            internal Task<Frame> Submit(TownHanDuel duel, int ticks, float separation, float guardYaw, float enemyYaw)
            {
                if (runtime == null || !runtime.IsCompleted) return null;
                var vm = runtime.GetAwaiter().GetResult();
                var token = lifetime.Token;
                return Schedule(() => {
                    lock (vm)
                        return token.IsCancellationRequested ? null : duel.Run(vm, ticks, separation, guardYaw, enemyYaw);
                });
            }

            public void Dispose()
            {
                if (runtime == null) return;
                var retiring = runtime;
                runtime = null;
                lifetime.Cancel();
                Interlocked.Increment(ref jobs);
                // Never wait for parsing or a combat substep on the camera thread.
                _ = retiring.ContinueWith(done => {
                    try
                    {
                        if (done.Status == TaskStatus.RanToCompletion && done.Result != null)
                        {
                            var vm = done.Result;
                            lock (vm) vm.Engine.Dispose();
                        }
                        else if (done.IsFaulted) _ = done.Exception;
                    }
                    finally { lifetime.Dispose(); Interlocked.Decrement(ref jobs); }
                }, TaskScheduler.Default);
            }
        }

        readonly int seed;
        readonly Session session;
        readonly JsValue[] arguments = new JsValue[6];
        JsValue handle;
        Task<Frame> pending;
        double accumulated;
        float lastClock;
        internal Frame Current { get; private set; }
        internal TownHanDuel(Session session, int seed, float clock) { this.session = session; this.seed = seed; lastClock = clock; }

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
            if (ticks > 0)
            {
                pending = session.Submit(this, ticks, separation, guardYaw, enemyYaw);
                if (pending != null) accumulated -= ticks;
            }
            return events;
        }

        Frame Run(Runtime vm, int ticks, float separation, float guardYaw, float enemyYaw)
        {
            handle ??= vm.Engine.Call(vm.Create, (JsValue)seed);
            arguments[0] = handle;
            arguments[1] = ticks;
            arguments[2] = separation;
            arguments[3] = guardYaw;
            arguments[4] = enemyYaw;
            arguments[5] = -1; // let the encounter AI provide the original buttons
            var output = vm.Engine.Call(vm.Step, arguments).AsArray();
            const int firstCue = 12;
            int count = (int)output.Length - firstCue;
            var frame = new Frame { Guard = new Pose(output,0), Enemy = new Pose(output,1) };
            if (count > 0)
            {
                frame.Events = new int[count];
                for (int i = 0; i < count; i++) frame.Events[i] = (int)output[i + firstCue].AsNumber();
            }
            return frame;
        }
    }
}
