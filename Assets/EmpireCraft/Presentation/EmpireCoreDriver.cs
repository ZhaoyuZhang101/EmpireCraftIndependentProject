using System;
using System.IO;
using EmpireCraft.Core;
using Orbis.Flat;
using UnityEngine;

namespace EmpireCraft.Presentation
{
    // Runs the EmpireCraft core beside the ORBIS world: whenever FlatWorldApp shows a
    // world, an EmpireWorld is opened on it and stepped with the ORBIS calendar, one
    // frame at a time, inside the shared frame budget. Nothing is drawn here; windows
    // and map layers read EmpireCoreDriver.Instance.World.
    //
    // Saves: the HUD's save slots write the core beside the ORBIS world (EncodeCore) and,
    // before loading one, hand its bytes back here (PendingCore); the next world that opens
    // takes them if they belong to its map, otherwise it opens afresh. EncodeCore/DecodeCore
    // are the base EmpireSave section for now; the ported systems' own state plugs in there.
    public sealed class EmpireCoreDriver : MonoBehaviour
    {
        public static EmpireCoreDriver Instance { get; private set; }
        // Set false before the scene loads to keep the core out of a session.
        public static bool Enabled = true;
        // How much of a month is settled in one frame (see EmpireRunner.SliceMilliseconds).
        const double MonthSliceMilliseconds = 5d;
        public EmpireWorld World { get { return runner != null ? runner.World : null; } }
        public EmpireRunner Runner { get { return runner; } }

        // A saved core waiting for its map (set just before that map is loaded).
        public static byte[] PendingCore;
        public static Func<EmpireWorld, byte[]> EncodeCore = w => EmpireSave.Encode(w);
        public static Func<byte[], WorldData, EmpireWorld> DecodeCore = EmpireSave.Decode;
        // True when the world on screen came from a save rather than a fresh opening.
        public bool Restored { get; private set; }

        FlatWorldApp app; WorldData map; EmpireRunner runner;
        static bool hostReady;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Enabled || Instance) return;
            var host = new GameObject("EmpireCraft Core");
            DontDestroyOnLoad(host);
            Instance = host.AddComponent<EmpireCoreDriver>();
        }

        // Rule data sits in Assets/EmpireCraft/Data in the editor. A player build has
        // to ship a copy (StreamingAssets/EmpireCraft/Data) before it can load any.
        public static string DataFolder
        {
            get
            {
                string shipped = Path.Combine(Application.streamingAssetsPath, "EmpireCraft", "Data");
                return Directory.Exists(shipped) ? shipped : Path.Combine(Application.dataPath, "EmpireCraft", "Data");
            }
        }

        // Log sink, data folder and rule data. Safe to call again.
        public static void PrepareHost()
        {
            if (hostReady) return;
            hostReady = true;
            LogService.Sink = (level, message) =>
            {
                if (level == LogLevel.Error) Debug.LogError(message);
                else if (level == LogLevel.Warning) Debug.LogWarning(message);
            };
            GameData.Folder = DataFolder;
            // Bind before any crown succession. Indexing remains lazy.
            PolityFlags.KitPath = Path.Combine(Application.streamingAssetsPath, "flagkit", "FlagKit.bin");
            // The game's text is Simplified Chinese: the mod's "cz" tables (its "ch" ones are
            // Traditional, and most peoples carry only a "cz" name).
            LM.Language = "cz";
            if (!Directory.Exists(GameData.Folder)) { Debug.LogWarning("[EmpireCraft] rule data folder missing: " + GameData.Folder); return; }
            // Texts, word lists, the peoples' rules, institution trees, regime templates and their titles, factions, laws
            // (see RuleData); realms take their regime from their people when a world opens.
            try { RuleData.Load(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void Update()
        {
            FrameClock.Advance(Time.unscaledDeltaTime);
            if (!app) app = FindFirstObjectByType<FlatWorldApp>();
            if (!app || app.World == null || app.Busy) return;
            if (!ReferenceEquals(app.World, map)) Open(app.World);
            if (runner == null) return;
            try { runner.Frame(app.World.Day); }
            catch (Exception e)
            {
                // A broken step must not take the map down with it; stop the core and say so.
                Debug.LogException(e);
                Debug.LogError("[EmpireCraft] core stopped at " + runner.World.Year + "年" + runner.World.MonthOfYear + "月 after the error above.");
                runner = null;
            }
        }

        public bool TryInstallRebuiltTerrain(WorldData source, WorldData rebuilt, out string reason)
        {
            reason = null;
            if (runner == null) return true;
            if (!ReferenceEquals(map, source) || !ReferenceEquals(runner.World.Map, source))
            {
                reason = "文明所属地图已切换，已保留原有城市与国家。";
                return false;
            }
            if (!runner.World.TryRebindTerrain(rebuilt, out reason)) return false;
            map = rebuilt;
            return true;
        }

        void Open(WorldData world)
        {
            map = world; runner = null;
            PrepareHost();
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var selectedScenario = app.TakeRoadScenario(world);
                var pending = PendingCore; PendingCore = null;
                EmpireWorld empire = null; Restored = false;
                if (pending != null)
                {
                    try
                    {
                        var saved = DecodeCore(pending, world);
                        // Restore the saved rural and political records before the first map frame, even while paused.
                        saved?.Activate();
                        empire = saved;
                        Restored = empire != null;
                    }
                    catch (Exception e) { Debug.LogWarning("[EmpireCraft] saved core not used, opening afresh: " + e.Message); }
                }
                if (empire == null) empire = EmpireRunner.Open(world, FMath.Seed(world.Seed), selectedScenario);
                runner = new EmpireRunner(empire, world.Day) { SliceMilliseconds = MonthSliceMilliseconds };
                int realms = 0; foreach (var realm in empire.Realms) if (realm.Alive) realms++;
                Debug.Log("[EmpireCraft] core " + (Restored ? "restored" : "opened") + " on " + world.Width + "x" + world.Height + " world \"" + world.Seed + "\": " +
                          realms + " realms, " + empire.Cities.Count + " cities, " + empire.Living.Count + " people (" + clock.ElapsedMilliseconds + " ms).");
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        void OnDestroy() { if (Instance == this) Instance = null; }
    }
}
