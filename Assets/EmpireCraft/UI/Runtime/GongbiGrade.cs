using UnityEngine;

namespace EmpireCraft.UI
{
    // 工笔设色 grade on the world camera (EmpireCraft/GongbiGrade), kept last in the camera's image-effect chain
    // (after the atmosphere and clouds) by FlatWorldApp. Settings (界面与布局 page): on/off, 淡/中/浓, ink lines.
    // On the political map the realm colours keep most of their own colour; ink and paper still apply.
    [RequireComponent(typeof(Camera))]
    public sealed class GongbiGrade : MonoBehaviour
    {
        const string EnabledKey = "EmpireCraft.ArtGongbi", LevelKey = "EmpireCraft.ArtGongbi.Level", InkKey = "EmpireCraft.ArtGongbi.Ink";
        public static readonly string[] LevelNames = { "淡", "中", "浓" };
        static readonly float[] Levels = { .55f, .8f, 1f };
        public static bool PoliticalView;
        // 星球视图里深度墨线只会在圆边上断断续续描出一截黑，不画
        public static bool GlobeView;
        // Stage cameras (interiors, the court, portraits) never show the political map.
        public bool followMapLayer = true;
        Material material;

        public static bool Enabled { get => PlayerPrefs.GetInt(EnabledKey, 1) != 0; set => PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0); }
        public static int Level { get => Mathf.Clamp(PlayerPrefs.GetInt(LevelKey, 2), 0, 2); set => PlayerPrefs.SetInt(LevelKey, Mathf.Clamp(value, 0, 2)); }
        public static bool Ink { get => PlayerPrefs.GetInt(InkKey, 1) != 0; set => PlayerPrefs.SetInt(InkKey, value ? 1 : 0); }

        // The same grade for any other camera that draws the world (interiors, the court).
        public static void Apply(RenderTexture source, RenderTexture destination, ref Material material, bool political = false, bool globe = false)
        {
            if (!material)
            {
                var shader = Resources.Load<Shader>("EmpireCraft/Shaders/GongbiGrade");
                if (shader && shader.isSupported) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            Shader.SetGlobalFloat("_GongbiModels", Enabled ? Levels[Level] : 0f);
            // Character ink shells (HanPixel, HanStudio) switch to ink with the same 墨线 setting.
            Shader.SetGlobalFloat("_GongbiInkLine", Enabled && Ink ? 1f : 0f);
            if (!material || !Enabled) { Graphics.Blit(source, destination); return; }
            float strength = Levels[Level];
            material.SetFloat("_GongbiStrength", strength);
            material.SetFloat("_GongbiColour", political ? .3f : 1f);
            material.SetFloat("_GongbiInk", Ink && !globe ? .75f : 0f);
            material.SetFloat("_GongbiGrain", .045f);
            Graphics.Blit(source, destination, material);
        }

        void OnEnable() => GetComponent<Camera>().depthTextureMode |= DepthTextureMode.Depth;
        void OnRenderImage(RenderTexture source, RenderTexture destination) => Apply(source, destination, ref material, followMapLayer && PoliticalView, followMapLayer && GlobeView);
        void OnDestroy()
        {
            if (!material) return;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
    }
}
