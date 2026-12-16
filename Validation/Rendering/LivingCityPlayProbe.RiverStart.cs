// -cityMode RiverStart exercises the automatic rainy-city path on an
// isolated local renderer, without changing the player's camera or terrain.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using Clock=System.Diagnostics.Stopwatch;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckRiverArrival()
        {
            app.SetFieldSaveTestPause(true);
            var map=app.World.Clone();
            // Same calendar instant and wet valley observed while rolling
            // into the first market. Resolve the actual weather trigger.
            map.Day=.812;
            double day=map.Day;
            var uv=site.Location;
            float x=(float)(Orbis.Planet.PlanetCoordinateSystem.MapU(uv)*map.Width);
            float y=(float)(Orbis.Planet.PlanetCoordinateSystem.MapV(uv)*map.Height);
            Check(FlatWaterHazardSession.TryDetectLiveWeatherHazard(map,x,y,true,out var kind,out int target) &&
                kind==FlatHazardKind.RainFlood,"no wet-season river by the city");
            var obj=new GameObject("ORBIS QA · riverside");
            var material=new Material(Resources.Load<Shader>("ORBIS/FlatWorld/FlatMap"));
            var water=obj.AddComponent<FlatLocalWater>();
            var handle=typeof(FlatLocalWater).GetField("pending",BindingFlags.NonPublic|BindingFlags.Instance);
            Task Job()=>handle?.GetValue(water) as Task;
            try
            {
                water.Initialize(map,material);
                void Pump()=>water.Tick(0,x+40,y-9,true,false,day);
                void Trigger()
                {
                    water.AutoWeatherEvents=true;
                    var timer=Clock.StartNew();
                    water.Tick(1.01f,x,y,true,true,day);
                    timer.Stop();
                    Report($"RIVER trigger={target} wall={timer.Elapsed.TotalMilliseconds:F3}ms active={water.HasActiveHazard} queued={Job()!=null}");
                    Check(!water.HasActiveHazard && Job()!=null,"automatic flood still builds the whole solver on the wheel frame");
                }
                async Task Drain()
                {
                    await Wait(()=>Job()==null || Job().IsCompleted,"initial river patch",15);
                    Pump();
                }
                Trigger();
                await Drain();
                var expected=FlatWaterHazardSession.Create(map,kind,target,true,true,day);
                var half=new ushort[expected.Resolution*expected.Resolution*4];
                expected.PackHalfRgba(half);
                var tex=(Texture2D)material.GetTexture("_SWEState");
                Check(water.HasActiveHazard && water.ActiveKind==kind && water.ActiveFocusTile==expected.FocusTile &&
                    water.LastSampledCalendarDay==day && water.LastPrecipitationStep==expected.LastPrecipitationTick &&
                    water.LastSurfacePrecipKgM2Per6h==expected.LastSurfacePrecipKgM2Per6h &&
                    water.LastMetrics.InitialVolumeM3==expected.Solver.InitialVolume &&
                    water.LastMetrics.SimSeconds==0 && material.GetFloat("_SWEReady")==1 &&
                    tex.format==TextureFormat.RGBAHalf && tex.GetPixelData<ushort>(0).ToArray().SequenceEqual(half),
                    "automatic rain changed the initial water, clock, rain budget or upload");
                Report($"RIVER focus={water.ActiveFocusTile} half={half.Length} tick={water.LastPrecipitationStep} worker={water.LastWorkerStepMs:F2}ms");
                water.ClearHazard();
                // Trigger a second event after the weather cooldown. Local
                // edits, clear and explicit scenarios all pre-empt old work.
                foreach(string action in new[]{"edit","clear","rewind","manual"})
                {
                    day+=1;
                    Trigger();
                    if(action=="edit")map.MarkLocalTerrainEdited();
                    else if(action=="clear")water.ClearHazard();
                    else if(action=="rewind")day-=.2;
                    else
                    {
                        water.StartHazard(FlatHazardKind.Tsunami,target);
                        water.StepHazardSynchronous(.1,day);
                    }
                    await Drain();
                    Check(action=="manual"?water.ActiveKind==FlatHazardKind.Tsunami:!water.HasActiveHazard,
                        "stale river upload after "+action);
                    Report($"RIVER {action} active={water.ActiveKind}");
                    water.ClearHazard();
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(obj);
                UnityEngine.Object.Destroy(material);
            }
        }
    }
}
#endif
