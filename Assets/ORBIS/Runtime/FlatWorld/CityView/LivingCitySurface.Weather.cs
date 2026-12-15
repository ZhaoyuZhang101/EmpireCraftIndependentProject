using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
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
        void StreetWeather(FlatScrollNavigator nav,float tileAngle)
        {
            var source=nav.SurfaceMaterial;
            FlatSkyRenderer.CopySurfaceLighting(source,composite);
            foreach(int field in stormFields)composite.SetFloat(field,source.GetFloat(field));
            composite.SetVector(stormCentre,source.GetVector(stormCentre));
            if(source.GetFloat(stormFields[0])<=0 || source.GetFloat(stormFields[1])<=0)return;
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
