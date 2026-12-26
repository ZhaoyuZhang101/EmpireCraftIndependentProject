// Copy the LivingCityPlayProbe*.cs files into CityView in an isolated QA project.
// Unity.exe -batchmode -quit -executeMethod Orbis.Flat.BuildCityProbe.Windows -cityBinary <path.exe>
// <path.exe> -force-d3d11 -screen-fullscreen 0 -screen-width 1600 -screen-height 900
//            -cityReport <output directory> -cityMode Drive
// Coverage uses the same 1600x900 resolution. For CoverageNight, pass
// -screen-width 1365 -screen-height 767 so the viewport fits the odd target.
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
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.Rendering;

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
        static async Task Wait(Func<bool> ok,string phase,int timeout=160)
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
        // Hidden desktop windows can tick hundreds of times a second
        // without ever drawing the world. Keep the automatic Game camera,
        // the normal depth buffer, MSAA and the complete street command
        // buffer. Count actual camera renders in every measured interval.
        static RenderTexture view;
        static int rendered;
        static void CountCamera(Camera c)
        {
            if(c==cam && c.targetTexture==view)rendered++;
        }

        static void Shot(string name)
        {
            // Outside the sample window. Read the last completed frame
            // without forcing an extra camera render or sampling the desktop.
            var active=RenderTexture.active;
            var image=new Texture2D(view.width,view.height,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active=view;
                image.ReadPixels(new Rect(0,0,view.width,view.height),0,0,false);
                image.Apply(false);
                var pixels=image.GetRawTextureData<Color32>();
                int lo=765,hi=0,lit=0;
                for(int i=0;i<pixels.Length;i+=31)
                {
                    var c=pixels[i];
                    int sum=c.r+c.g+c.b;
                    lo=Math.Min(lo,sum);
                    hi=Math.Max(hi,sum);
                    if(sum>18)lit++;
                }
                Report($"CAMERA {name} range={lo}..{hi} lit={lit} renders={rendered}");
                Check(hi-lo>30 && lit>pixels.Length/310,"blank camera target at "+name);
                File.WriteAllBytes(Path.Combine(Folder,name+".png"),image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=active;
                UnityEngine.Object.Destroy(image);
            }
        }

        // A hidden Windows Player may suppress all automatic camera passes
        // even with runInBackground. Do one real render after LateUpdate in
        // that case, never a second pass inside the timed gesture.
        static AsyncGPUReadbackRequest tail;
        static bool queued;
        static void RenderGameView()
        {
            // A hidden window never presents. Submit this frame before
            // waiting for the previous one so the CPU and GPU can overlap,
            // but never carry more than one unfinished frame into the next tick.
            cam.Render();
            var next=AsyncGPUReadback.Request(view,0,0,1,0,1,0,1);
            if(queued)
            {
                if(!tail.done)tail.WaitForCompletion();
                if(tail.hasError)error??="GPU frame readback failed";
            }
            tail=next;
            queued=true;
        }

        static void InstallGamePass()
        {
            var loop=PlayerLoop.GetCurrentPlayerLoop();
            var groups=loop.subSystemList;
            for(int i=0;i<groups.Length;i++)
            {
                if(groups[i].type!=typeof(PostLateUpdate))continue;
                var items=groups[i].subSystemList;
                int at=Array.FindIndex(items,s=>s.type==typeof(PostLateUpdate.FinishFrameRendering));
                Check(at>=0,"Unity frame rendering stage not found");
                var patched=new PlayerLoopSystem[items.Length+1];
                Array.Copy(items,patched,at);
                patched[at]=new PlayerLoopSystem{type=typeof(LivingCityPlayProbe),updateDelegate=RenderGameView};
                Array.Copy(items,at,patched,at+1,items.Length-at);
                groups[i].subSystemList=patched;
                PlayerLoop.SetPlayerLoop(loop);
                return;
            }
            throw new InvalidOperationException("PostLateUpdate not found");
        }

        // A lost INSTANCING_ON variant silently collapses repeated houses
        // into one spot. Compare two real street caster draws with the same
        // transforms submitted by one batch, in the actual stripped Player.
        static void CheckStreetInstances()
        {
            const int n=128;
            var old=RenderTexture.active;
            var target=RenderTexture.GetTemporary(n,n,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var image=new Texture2D(n,n,TextureFormat.RGBA32,false,true);
            var slab=new Mesh {
                vertices=new[]{new Vector3(-1,0,-1),new Vector3(-1,0,1),
                    new Vector3(1,0,1),new Vector3(1,0,-1)},
                triangles=new[]{0,1,2,0,2,3}
            };
            var mat=new Material(Resources.Load<Shader>("ORBIS/CityStreet")){enableInstancing=true};
            using var cmd=new CommandBuffer();
            try
            {
                mat.SetVector("_CityShadowGrid",new Vector4(0,0,.1f,n));
                mat.SetVector("_CityRadial",Vector3.forward);
                mat.SetVector("_FlatSun",Vector3.forward);
                var poses=new[]{Matrix4x4.Translate(new Vector3(-2.5f,.2f,0)),
                    Matrix4x4.Translate(new Vector3(2.5f,.2f,0))};
                Color32[] Draw(bool instanced)
                {
                    cmd.Clear();
                    cmd.SetRenderTarget(target);
                    cmd.ClearRenderTarget(false,true,Color.clear);
                    if(instanced)cmd.DrawMeshInstanced(slab,0,mat,1,poses,poses.Length);
                    else foreach(var m in poses)cmd.DrawMesh(slab,m,mat,0,1);
                    Graphics.ExecuteCommandBuffer(cmd);
                    RenderTexture.active=target;
                    image.ReadPixels(new Rect(0,0,n,n),0,0,false);
                    return image.GetPixels32();
                }
                var individual=Draw(false);
                var grouped=Draw(true);
                int left=0,right=0,diff=0;
                for(int i=0;i<individual.Length;i++)
                {
                    if(individual[i].r>0){if(i%n<n/2)left++;else right++;}
                    if(individual[i].r!=grouped[i].r)diff++;
                }
                Report($"STREET-INSTANCES left={left} right={right} changed={diff}");
                Check(left>400 && right>400 && diff==0,"missing or displaced instanced street geometry");
            }
            finally
            {
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(slab);
                UnityEngine.Object.Destroy(mat);
                UnityEngine.Object.Destroy(image);
            }
        }

        // EarthScale uses the same six menu sizes as the Editor test. Passing
        // -earthWidth also allows the existing Drive and Bench modes to use Earth.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void SelectBenchmarkMap()
        {
            var args=Environment.GetCommandLineArgs();
            int mode=Array.IndexOf(args,"-cityMode");
            if(mode>=0 && mode+1<args.Length && Array.IndexOf(args,"-cityReport")>=0 &&
                (args[mode+1] is "EarthScale" or "Sound" || Array.IndexOf(args,"-earthWidth")>=0))
                ConfigureEarth(args);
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
                Check(Mode is "EarthScale" or "Drive" or "Bench" or "DayBench" or "TraceDrive" or "LayerCost" or "Coverage" or "CoverageNight" or "GateFlags" or "Sound" or "Battle" or "RoadClearance" or "EraRooms" or "CityYears" or "CityOutlook" or "ResidentVariants" or "ArchitectureVariants" or "MotionAudit","unknown benchmark");
                CheckStreetInstances();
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
                var previous=cam.targetTexture;
                var loop=PlayerLoop.GetCurrentPlayerLoop();
                bool manual=false,enabled=cam.enabled;
                int samples=cam.allowMSAA?Math.Max(1,QualitySettings.antiAliasing):1;
                int width=Mode=="CoverageNight"?1365:1600, height=Mode=="CoverageNight"?767:900;
                if(Mode=="Battle"){width=Screen.width;height=Screen.height;}
                view=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,
                    RenderTextureReadWrite.Default,samples);
                cam.targetTexture=view;
                Camera.onPostRender+=CountCamera;
                try
                {
                    await Frames(8);
                    Report($"CAMERA automatic={rendered} MSAA={view.antiAliasing} target={view.width}x{view.height}");
                    if(rendered==0)
                    {
                        Check(SystemInfo.supportsAsyncGPUReadback,"no way to fence hidden frames");
                        manual=true;
                        cam.enabled=false;
                        InstallGamePass();
                        await Frames(8);
                        Report($"CAMERA manual={rendered} stage=PostLateUpdate frames-in-flight=1");
                    }
                    Check(rendered>=6 && cam.cameraType==CameraType.Game,"Game camera was skipped");
                    if(Mode=="RoadClearance")await CheckRoadClearance();
                    else if(Mode=="CityYears")await CheckCityYears();
                    else if(Mode=="CityOutlook")await CheckCityOutlook();
                    else if(Mode=="ResidentVariants")await CheckResidentVariants();
                    else if(Mode=="ArchitectureVariants")await CheckArchitectureVariants();
                    else if(Mode=="MotionAudit")await CheckMotionAudit();
                    else if(Mode=="EraRooms")await CheckEraRooms();
                    else if(Mode=="Sound")await CheckSound();
                    else if(Mode=="Battle")await CheckBattlePlay();
                    else if(Mode=="EarthScale")await CheckEarthScale();
                    else if(Mode=="GateFlags")await CheckPlayerGate();
                    else await Measure();
                    await Frames(8);
                    Check(cam.pixelWidth==width && cam.pixelHeight==height,"benchmark frame size changed");
                }
                finally
                {
                    if(manual)
                    {
                        PlayerLoop.SetPlayerLoop(loop);
                        if(queued && !tail.done)tail.WaitForCompletion();
                        queued=false;
                        cam.enabled=enabled;
                    }
                    Camera.onPostRender-=CountCamera;
                    cam.targetTexture=previous;
                    RenderTexture.ReleaseTemporary(view);
                }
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
