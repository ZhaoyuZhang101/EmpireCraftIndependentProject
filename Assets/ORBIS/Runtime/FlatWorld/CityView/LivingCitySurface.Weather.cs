using System;
using UnityEngine;
using UnityEngine.Rendering;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // Retain the event across plan rebuilds and detail transitions. We
        // never accrue unobserved dry time from a missing GPU result.
        internal CityRainSession StreetShower;
    }

    internal sealed partial class LivingCitySurface
    {
        // A single transparent surface mesh for the visible detail level.
        // Draw after Han characters so the clear vinyl can reveal their faces.
        Mesh clearRainMesh;
        readonly System.Collections.Generic.List<Matrix4x4> clearCanopies=new();
        void QueueClearRain(Mesh mesh,Matrix4x4 matrix)
        {
            clearRainMesh=mesh;
            clearCanopies.Add(matrix);
        }
        void SubmitClearRain()
        {
            if(clearCanopies.Count==0 || !clearRainMesh)return;
            if(!surface.enableInstancing)
            {
                foreach(var m in clearCanopies)commands.DrawMesh(clearRainMesh,m,surface,0,2);
                Batches+=clearCanopies.Count;
                return;
            }
            for(int i=0;i<clearCanopies.Count;i+=instances.Length)
            {
                int n=Math.Min(instances.Length,clearCanopies.Count-i);
                clearCanopies.CopyTo(i,instances,0,n);
                commands.DrawMeshInstanced(clearRainMesh,0,surface,2,instances,n);
                Batches++;
            }
        }

        // Liquid at the active street sheet, independent of snow and fog.
        internal float StreetRainAmount {get;private set;}
        static readonly int rainState=Shader.PropertyToID("_CityRain");
        static readonly int reflectedShift=Shader.PropertyToID("_CityRainShift");
        float streetFilm,streetPools,nextColumn;
        int rainVersion;
        bool columnBusy,gotColumn;
        int columnFailures;
        FlatSkyRenderer fallbackWeather;

        // Sample the same HP cloud column as the streaks. One pending pixel
        // at most. A late GPU result must not put umbrellas into another city.
        void ResetStreetWeather()
        {
            rainVersion++;
            gotColumn=false;
            streetFilm=streetPools=StreetRainAmount=nextColumn=0;
        }

        void ReadStreetColumn(FlatScrollNavigator nav)
        {
            if(columnBusy || Time.unscaledTime<nextColumn)return;
            nextColumn=Time.unscaledTime+.24f;
            if(!SystemInfo.supportsAsyncGPUReadback || columnFailures>=3)
            {
                // Some mobile backends cannot read the column asynchronously.
                // Use the regional rain reaching the surface, excluding ice.
                if(!fallbackWeather)fallbackWeather=nav.GetComponent<FlatSkyRenderer>();
                var at=nav.ChartCentre;
                StreetRainAmount=fallbackWeather && fallbackWeather.TrySampleRegionalPrecipitation(
                    PlanetCoordinateSystem.MapU(at),PlanetCoordinateSystem.MapV(at),out var d)
                    ? Mathf.Clamp01((1-d.HighIceFalloutShare)*d.SurfacePrecipKgM2Per6h/8f) : 0;
                gotColumn=true;
                return;
            }
            int version=rainVersion;
            // Preserve the 0.10 threshold. UNorm8 rounds it up to 26/255.
            bool precise=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat);
            var pixel=RenderTexture.GetTemporary(1,1,0,precise?RenderTextureFormat.RFloat:
                RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var previous=RenderTexture.active;
            bool write=GL.sRGBWrite;
            try
            {
                GL.sRGBWrite=false;
                Graphics.Blit(null,pixel,composite,1);
                columnBusy=true;
                AsyncGPUReadback.Request(pixel,0,r=>
                {
                    columnBusy=false;
                    try
                    {
                        if(version!=rainVersion)return;
                        if(r.hasError){columnFailures++;return;}
                        columnFailures=0;
                        if(precise)StreetRainAmount=Mathf.Clamp01(r.GetData<float>()[0]);
                        else
                        {
                            byte value=r.GetData<Color32>()[0].r;
                            StreetRainAmount=value==26 ? CityRainSession.Drizzle : value/255f;
                        }
                        // A sheet first seen during a shower is already damp.
                        if(!gotColumn)
                        {
                            streetFilm=StreetRainAmount*.72f;
                            streetPools=StreetRainAmount*.35f;
                        }
                        gotColumn=true;
                    }
                    finally {RenderTexture.ReleaseTemporary(pixel);}
                });
            }
            catch
            {
                columnBusy=false;
                RenderTexture.ReleaseTemporary(pixel);
                throw;
            }
            finally {RenderTexture.active=previous; GL.sRGBWrite=write;}
        }

        // Film appears before puddles. The latter drain first. These are
        // visual reservoirs in street time, never sources for the flood solver.
        void WetStreetMaterials(float seconds)
        {
            if(Town!=null && gotColumn)Town.StreetShower.Advance(StreetRainAmount,seconds);
            float dt=Mathf.Clamp(seconds,0,.16f);
            float film=Mathf.Clamp01(StreetRainAmount*2.1f);
            float pools=Mathf.Clamp01((StreetRainAmount-.055f)*1.32f);
            streetFilm=Mathf.MoveTowards(streetFilm,film,dt*(film>streetFilm?.87f:.036f));
            streetPools=Mathf.MoveTowards(streetPools,pools,dt*(pools>streetPools?.24f:.066f));
            var wet=new Vector4(StreetRainAmount,streetFilm,Mathf.Min(streetFilm,streetPools),
                composite.GetFloat("_SkyClock"));
            surface.SetVector(rainState,wet);
            paving.SetVector(rainState,wet);
            composite.SetVector(rainState,wet);
            composite.SetVector(reflectedShift,new Vector4(2*frame.PixelsPerMetre*frame.Right.y/frame.Viewport.width,
                2*frame.PixelsPerMetre*frame.Up.y/frame.Viewport.height,frame.PixelsPerMetre,0));
        }

#if UNITY_EDITOR
        partial void ProbeWeatherColumn(Material material);
#endif
        static readonly int[] stormFields=Array.ConvertAll(new[]
        {
            "_FlatRain","_FlatClouds","_VegetationWindReady","_VegetationWindBlend"
        },Shader.PropertyToID);
        static readonly int stormWind=Shader.PropertyToID("_VegetationWindTex");
        static readonly int stormA=Shader.PropertyToID("_CycloneNorth"),stormB=Shader.PropertyToID("_CycloneSouth");
        static readonly int stormCentre=Shader.PropertyToID("_LocalCenter");
        static readonly int stormExtent=Shader.PropertyToID("_MapSize");
        static readonly int stormPitch=Shader.PropertyToID("_PixelsPerTile");
        static readonly int stormRight=Shader.PropertyToID("_StormRight"),stormUp=Shader.PropertyToID("_StormUp");

        // Derive a ground ray per screen axis in the navigator's current
        // spherical chart. Rain does not restart at the edge of a city sheet.
        void StreetWeather(FlatScrollNavigator nav,float tileAngle,float seconds)
        {
            var source=nav.SurfaceMaterial;
            FlatSkyRenderer.CopySurfaceLighting(source,composite);
            foreach(int field in stormFields)composite.SetFloat(field,source.GetFloat(field));
            composite.SetVector(stormCentre,source.GetVector(stormCentre));
#if UNITY_EDITOR
            ProbeWeatherColumn(composite);
#endif
            if(composite.GetFloat(stormFields[0])<=0 || composite.GetFloat(stormFields[1])<=0 ||
                composite.GetFloat("_SkyReady")<=0)
            {
                if(gotColumn || nextColumn!=0)ResetStreetWeather();
                if(Town!=null && composite.GetFloat("_SkyReady")>0)
                    Town.StreetShower.Advance(0,seconds);
                WetStreetMaterials(0);
                return;
            }
            ReadStreetColumn(nav);
            WetStreetMaterials(seconds);
            composite.SetVector(stormExtent,source.GetVector(stormExtent));
            composite.SetVector(stormA,source.GetVector(stormA));
            composite.SetVector(stormB,source.GetVector(stormB));
            composite.SetTexture(stormWind,source.GetTexture(stormWind));
            composite.SetFloat(stormPitch,nav.PixelsPerTile);
            var chart=nav.LocalFrame;
            var east=new Vector3((float)chart.East.X,(float)chart.East.Y,(float)chart.East.Z);
            var north=new Vector3((float)chart.North.X,(float)chart.North.Y,(float)chart.North.Z);
            var u=frame.ChartEast;
            var v=Vector3.Cross(u,Vector3.up);
            Vector3 Gradient(Vector3 axis,float length)
            {
                var ground=axis-frame.Forward*(axis.y/frame.Forward.y);
                return (east*Vector3.Dot(ground,u)+north*Vector3.Dot(ground,v))*(length*tileAngle/nav.PixelsPerTile);
            }
            composite.SetVector(stormRight,Gradient(frame.Right,frame.Viewport.width));
            composite.SetVector(stormUp,Gradient(frame.Up,frame.Viewport.height));
        }
    }
}
