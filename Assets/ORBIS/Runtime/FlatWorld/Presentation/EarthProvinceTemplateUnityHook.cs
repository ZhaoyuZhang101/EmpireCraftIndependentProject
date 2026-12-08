using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Eagerly loads EarthEurasiaCk3Provinces.bytes on the Unity main thread so worker threads
    /// in FlatGenerator.Generate never touch UnityEngine.Resources off the main thread.
    /// </summary>
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoad]
#endif
    internal static class EarthProvinceTemplateUnityHook
    {
        static EarthProvinceTemplateUnityHook() => Preload();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Preload()
        {
            var asset = Resources.Load<TextAsset>(EarthProvinceTemplate.ResourcePath);
            if (asset != null)
                EarthProvinceTemplate.EnsureLoaded(asset.bytes);
        }
    }
}
