using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    // Two short-range, unshadowed sources for the active street camera. The
    // custom forward shaders already perform the map's diffuse lighting.
    internal static class TownWatchLighting
    {
        static readonly int lightA = Shader.PropertyToID("_TownWatchLightA");
        static readonly int lightB = Shader.PropertyToID("_TownWatchLightB");
        static readonly List<Vector4> extraLights = new List<Vector4>(48);
        static Vector4 previousA, previousB;

        internal static void Bind(TownDemoView view, Camera camera)
        {
            Vector4 a = Vector4.zero, b = Vector4.zero;
            float first = float.MaxValue, second = float.MaxValue;
            if (view != null && view.Town.IsNight && camera)
            {
                void Consider(Vector4 light)
                {
                    var pixel = camera.WorldToViewportPoint(new Vector3(light.x, light.y, light.z));
                    if (pixel.z <= 0) return;
                    float distance = ((Vector2)pixel - new Vector2(.5f, .5f)).sqrMagnitude;
                    if (distance >= second) return;
                    if (distance < first)
                    {
                        second = first;
                        b = a;
                        first = distance;
                        a = light;
                    }
                    else
                    {
                        second = distance;
                        b = light;
                    }
                }

                if (view.Actors != null)
                {
                    foreach (var actor in view.Actors)
                    {
                        if (!actor.TryWatchFlame(out var point)) continue;
                        float scale = actor.transform.lossyScale.y;
                        Consider(new Vector4(point.x, point.y, point.z, 1 / (4.4f * Mathf.Max(1e-5f, scale))));
                    }
                }

                extraLights.Clear();
                view.CollectNightLifeLights(extraLights);
                for (int i = 0; i < extraLights.Count; i++) Consider(extraLights[i]);
            }
            Set(a, b);
        }

        internal static void Clear() => Set(Vector4.zero, Vector4.zero);

        static void Set(Vector4 a, Vector4 b)
        {
            if (!previousA.Equals(a)) Shader.SetGlobalVector(lightA, previousA = a);
            if (!previousB.Equals(b)) Shader.SetGlobalVector(lightB, previousB = b);
        }
    }
}
