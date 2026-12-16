// Copy the LivingCityPlayProbe*.cs files into CityView in an isolated QA project.
// Unity.exe -batchmode -quit -executeMethod Orbis.Flat.BuildCityProbe.Windows -cityBinary <path.exe>
// <path.exe> -force-d3d11 -screen-fullscreen 0 -screen-width 1600 -screen-height 900
//            -cityReport <output directory> -cityMode Drive
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build.Reporting;
using System;
using System.IO;
using UnityEngine;

namespace Orbis.Flat
{
    public static class BuildCityProbe
    {
        public static void Windows()
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Use a disposable project.");
            var args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-cityBinary");
            if(index<0 || index+1>=args.Length)throw new ArgumentException("Missing -cityBinary");
            string exe=Path.GetFullPath(args[index+1]);
            Directory.CreateDirectory(Path.GetDirectoryName(exe));
            string name=PlayerSettings.productName;
            bool timing=PlayerSettings.enableFrameTimingStats;
            try
            {
                // Avoid reading or changing the normal game's saves and preferences.
                PlayerSettings.productName="ORBIS City Performance Test";
                PlayerSettings.enableFrameTimingStats=true;
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    target=BuildTarget.StandaloneWindows64,
                    locationPathName=exe,
                    options=BuildOptions.None,
                    scenes=new[]{"Assets/ORBIS/Scenes/Orbis2DWorld.unity"},
                    extraScriptingDefines=new[]{"ORBIS_CITY_PLAYER_TEST"}
                });
                var s=report.summary;
                Debug.Log($"CITY BUILD {s.result} errors={s.totalErrors} warnings={s.totalWarnings} bytes={s.totalSize} seconds={s.totalTime.TotalSeconds:F1}");
                if(s.result!=BuildResult.Succeeded || s.totalErrors!=0)throw new InvalidOperationException("City player build failed");
            }
            finally
            {
                PlayerSettings.productName=name;
                PlayerSettings.enableFrameTimingStats=timing;
            }
        }
    }
}
#elif ORBIS_CITY_PLAYER_TEST
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        internal void SetFieldSaveTestPause(bool value)
        {
            paused=value;
            if(value)solarClock.Flush(simulationStep);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static string Folder,Mode,error;
        static FlatWorldApp app;
        static FlatScrollNavigator nav;
        static Camera cam;
        static TownCivilizationDemo demo;
        static TownSite site;

        static void Report(string s)=>File.AppendAllText(Path.Combine(Folder,"report.txt"),s+"\n");
        static void Check(bool ok,string message)
        {
            if(!ok || error!=null)throw new InvalidOperationException(error??message);
        }
        static async Task Wait(Func<bool> ok,string phase,int timeout)
        {
            double limit=Time.realtimeSinceStartupAsDouble+timeout;
            while(!ok())
            {
                Check(Time.realtimeSinceStartupAsDouble<limit,"timeout "+phase);
                await Awaitable.NextFrameAsync();
            }
        }
        static async Task Frames(int count)
        {
            while(count-->0){Check(true,"frame");await Awaitable.NextFrameAsync();}
        }
        static void Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(Folder,name+".png"));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void StartBenchmark()
        {
            var args=Environment.GetCommandLineArgs();
            int dst=Array.IndexOf(args,"-cityReport"),action=Array.IndexOf(args,"-cityMode");
            if(dst<0 || dst+1>=args.Length)return;
            Folder=Path.GetFullPath(args[dst+1]);
            Mode=action>=0 && action+1<args.Length?args[action+1]:"Drive";
            int code=1;
            try
            {
                Application.runInBackground=true;
                Application.logMessageReceived+=(message,trace,type)=>
                {
                    if(type is LogType.Exception or LogType.Assert or LogType.Error)error??=message+"\n"+trace;
                };
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Path.Combine(Folder,"report.txt"),$"Player {Mode} Unity {Application.unityVersion} {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}\n");
                Check(Mode is "Drive" or "Bench" or "TraceDrive","unknown benchmark");
                await Wait(()=>(app=UnityEngine.Object.FindFirstObjectByType<FlatWorldApp>()) && app.World!=null && !app.Busy &&
                    (demo=UnityEngine.Object.FindFirstObjectByType<TownCivilizationDemo>()) && demo.DemonstrationSite!=null,"world",420);
                nav=app.Navigation;
                cam=Camera.main;
                site=demo.DemonstrationSite;
                Report($"world={app.World.Width} ready={Time.realtimeSinceStartupAsDouble:F2}s site={site.Key} population={site.Population}");
                var root=app.GetComponentInChildren<UIDocument>().rootVisualElement;
                root.RegisterCallback<WheelEvent>(e=>e.StopImmediatePropagation(),TrickleDown.TrickleDown);
                root.Q<DropdownField>("layer").index=(int)MapLayer.Natural;
                foreach(var id in new[]{"grid","contours"})
                    if(root.Q<Toggle>(id) is Toggle toggle)toggle.value=false;
                app.GetComponentInChildren<FlatMapRenderer>().CompleteLayerWarmup();
                await Measure();
                await Frames(8);
                Check(cam.pixelWidth==1600 && cam.pixelHeight==900,"benchmark frame size changed");
                Report("PASS");
                code=0;
            }
            catch(Exception ex)
            {
                Debug.LogException(ex);
                if(Directory.Exists(Folder))Report("FAIL "+ex);
            }
            finally {Application.Quit(code);}
        }
    }
}
#endif
