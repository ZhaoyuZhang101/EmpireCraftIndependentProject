using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    // Multi-light real-time physical night illumination for close-up 3D settlements:
    // Drives up to 24 simultaneous dynamic point lights across ground paving (LocalSurface),
    // 3D buildings/walls/stalls (TownArchitecture), roads (TownMapRoad), and walking citizens (HanPixel).
    internal static class TownWatchLighting
    {
        internal const int MaxPointLights = 24;

        internal struct PointLight
        {
            public Vector4 PosInvRadius;    // xyz = world position, w = 1 / radiusWorld
            public Vector4 LinearColorCone; // rgb = linear radiance, w = downward hood cone strength (0 = omni, 0.5 = streetlamp)
            public float FlickerAmp;
            public float Phase;
            public float PriorityBias;      // slightly prioritizes street lamps & market stalls near center
        }

        static readonly int lightAId = Shader.PropertyToID("_TownWatchLightA");
        static readonly int lightBId = Shader.PropertyToID("_TownWatchLightB");
        static readonly int surfaceUpId = Shader.PropertyToID("_TownWatchSurfaceUp");
        static readonly int lightCountId = Shader.PropertyToID("_TownPointLightCount");
        static readonly int lightsArrayId = Shader.PropertyToID("_TownPointLights");
        static readonly int colorsArrayId = Shader.PropertyToID("_TownPointLightColors");

        static readonly List<PointLight> candidates = new List<PointLight>(64);
        static readonly List<(float score, int index)> ranked = new List<(float, int)>(64);
        static readonly Vector4[] gpuPositions = new Vector4[MaxPointLights];
        static readonly Vector4[] gpuColors = new Vector4[MaxPointLights];

        static Vector4 previousA, previousB, previousUp;
        static int previousCount = -1;

        internal static void Bind(TownDemoView view, Camera camera)
        {
            candidates.Clear();
            ranked.Clear();

            Vector3 surfaceUp = Vector3.up;
            if (view != null && view.Town.IsNight && camera)
            {
                surfaceUp = view.SurfaceUp();
                if (view.Actors != null)
                {
                    for (int i = 0; i < view.Actors.Length; i++)
                    {
                        var actor = view.Actors[i];
                        if (!actor || !actor.TryWatchFlame(out var point)) continue;
                        float scale = actor.transform.lossyScale.y;
                        candidates.Add(new PointLight
                        {
                            PosInvRadius = new Vector4(point.x, point.y, point.z, 1f / (5.2f * Mathf.Max(1e-5f, scale))),
                            LinearColorCone = new Vector4(0.64f, 0.23f, 0.052f, 0f),
                            FlickerAmp = 0.09f,
                            Phase = i * 2.13f,
                            PriorityBias = 0.015f
                        });
                    }
                }

                view.CollectNightLifeLights(candidates);

                for (int i = 0; i < candidates.Count; i++)
                {
                    var p = candidates[i].PosInvRadius;
                    var vp = camera.WorldToViewportPoint(new Vector3(p.x, p.y, p.z));
                    if (vp.z <= 0f || vp.x < -0.35f || vp.x > 1.35f || vp.y < -0.35f || vp.y > 1.35f) continue;
                    float dx = vp.x - 0.5f;
                    float dy = vp.y - 0.5f;
                    ranked.Add((dx * dx + dy * dy - candidates[i].PriorityBias, i));
                }

                ranked.Sort((x, y) => x.score.CompareTo(y.score));
            }

            int count = Mathf.Min(MaxPointLights, ranked.Count);
            float t = Time.time;
            for (int i = 0; i < count; i++)
            {
                var c = candidates[ranked[i].index];
                float flicker = c.FlickerAmp > 0.0001f
                    ? 1f + c.FlickerAmp * (0.65f * Mathf.Sin(t * 7.8f + c.Phase) + 0.35f * Mathf.Cos(t * 13.1f + c.Phase * 1.7f))
                    : 1f;
                gpuPositions[i] = c.PosInvRadius;
                gpuColors[i] = new Vector4(
                    c.LinearColorCone.x * flicker,
                    c.LinearColorCone.y * flicker,
                    c.LinearColorCone.z * flicker,
                    c.LinearColorCone.w);
            }
            for (int i = count; i < MaxPointLights; i++)
            {
                gpuPositions[i] = Vector4.zero;
                gpuColors[i] = Vector4.zero;
            }

            Vector4 a = count > 0 ? gpuPositions[0] : Vector4.zero;
            Vector4 b = count > 1 ? gpuPositions[1] : Vector4.zero;
            Vector4 up4 = new Vector4(surfaceUp.x, surfaceUp.y, surfaceUp.z, 0f);

            if (!previousA.Equals(a)) Shader.SetGlobalVector(lightAId, previousA = a);
            if (!previousB.Equals(b)) Shader.SetGlobalVector(lightBId, previousB = b);
            if (!previousUp.Equals(up4)) Shader.SetGlobalVector(surfaceUpId, previousUp = up4);
            if (previousCount != count) Shader.SetGlobalFloat(lightCountId, previousCount = count);
            if (count > 0)
            {
                Shader.SetGlobalVectorArray(lightsArrayId, gpuPositions);
                Shader.SetGlobalVectorArray(colorsArrayId, gpuColors);
            }
        }

        internal static void Clear()
        {
            if (!previousA.Equals(Vector4.zero)) Shader.SetGlobalVector(lightAId, previousA = Vector4.zero);
            if (!previousB.Equals(Vector4.zero)) Shader.SetGlobalVector(lightBId, previousB = Vector4.zero);
            if (previousCount != 0) Shader.SetGlobalFloat(lightCountId, previousCount = 0);
        }
    }
}
