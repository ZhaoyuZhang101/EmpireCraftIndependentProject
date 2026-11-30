using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // A click samples the posed people's actual silhouettes. A separate, unlit
    // camera shares the game projection and writes building depth including open
    // doors and unfinished floors. Nothing is submitted to it between clicks.
    internal sealed class TownCrowdOcclusion : IDisposable
    {
        static readonly int progress = Shader.PropertyToID("_BuildProgress");
        const CameraEvent DrawEvent = CameraEvent.BeforeForwardAlpha;
        readonly Camera picker;
        readonly Material material;
        readonly CommandBuffer commands = new CommandBuffer { name = "Pick visible residents" };
        readonly List<MeshFilter> objects = new List<MeshFilter>();
        readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        RenderTexture target;
        Texture2D pixels;
        int frame = -1;

        internal TownCrowdOcclusion()
        {
            var shader = Resources.Load<Shader>("ORBIS/CivilizationDemo/Han/TownCrowdPicking");
            material = new Material(shader) { enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
            material.SetFloat("_TownRawIds", 1);
            var holder = new GameObject("Street cursor depth") { hideFlags = HideFlags.HideAndDontSave };
            picker = holder.AddComponent<Camera>();
            picker.enabled = false;
            picker.AddCommandBuffer(DrawEvent, commands);
        }

        internal int Pick(Transform root, Camera camera, Vector2 screen, HanTownVillager.StreetArt street, HanTownVillager[] crew)
        {
            if (!camera || !camera.pixelRect.Contains(screen)) return -1;
            if (frame != Time.frameCount)
            {
                int width = camera.targetTexture ? camera.targetTexture.width : camera.pixelWidth;
                int height = camera.targetTexture ? camera.targetTexture.height : camera.pixelHeight;
                float scale = Mathf.Min(1, 1280f / Mathf.Max(1, width), 900f / Mathf.Max(1, height));
                width = Mathf.Max(1, Mathf.RoundToInt(width * scale)); height = Mathf.Max(1, Mathf.RoundToInt(height * scale));
                if (!target || target.width != width || target.height != height)
                {
                    ReleaseTargets();
                    target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                        { name = "Street cursor identity/depth", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
                    target.Create();
                    pixels = new Texture2D(width, height, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
                }
                picker.CopyFrom(camera);
                picker.enabled = false; picker.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
                picker.clearFlags = CameraClearFlags.SolidColor; picker.backgroundColor = Color.clear;
                picker.cullingMask = 0; picker.allowHDR = false; picker.allowMSAA = false;
                picker.targetTexture = target; picker.rect = new Rect(0, 0, 1, 1);
                picker.worldToCameraMatrix = camera.worldToCameraMatrix; picker.projectionMatrix = camera.projectionMatrix;
                material.SetTexture("_HanAtlas", HanTownVillager.PoseAtlas);
                commands.Clear();
                root.GetComponentsInChildren(false, objects);
                foreach (var filter in objects)
                {
                    if (!filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled ||
                        !renderer.sharedMaterial || !renderer.sharedMaterial.HasProperty(progress)) continue;
                    renderer.GetPropertyBlock(properties);
                    commands.DrawMesh(filter.sharedMesh, filter.transform.localToWorldMatrix, material, 0, 1, properties);
                }
                street.AppendPicking(commands, material);
                for (int i = 0; i < crew.Length; i++)
                {
                    var actor = crew[i];
                    if (!actor || !actor.gameObject.activeInHierarchy || !actor.TryGetComponent<MeshRenderer>(out var body) || !body.enabled) continue;
                    body.GetPropertyBlock(properties);
                    properties.SetVector(HanTownVillager.StreetArt.IdColor, (Color)HanTownVillager.StreetArt.ReadbackColor(TownCrowdPopulation.Capacity + i));
                    commands.DrawMesh(actor.PoseMesh, actor.transform.localToWorldMatrix, material, 0, 0, properties);
                }
                var previous = RenderTexture.active;
                try
                {
                    picker.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                }
                finally { RenderTexture.active = previous; }
                frame = Time.frameCount;
            }
            Vector3 uv = camera.ScreenToViewportPoint(screen);
            int x = Mathf.Clamp((int)(uv.x * target.width), 0, target.width - 1), y = Mathf.Clamp((int)(uv.y * target.height), 0, target.height - 1);
            var data = pixels.GetRawTextureData<Color32>();
            int closest = -1, best = int.MaxValue;
            // Permit a two-pixel edge target for an ink outline or antialiasing.
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int d = dx * dx + dy * dy, px = x + dx, py = y + dy;
                if (d >= best || (uint)px >= target.width || (uint)py >= target.height) continue;
                var c = data[py * target.width + px];
                if (c.b < 250 || c.a < 240) continue;
                int col = Mathf.RoundToInt((c.r - 16) / 26f), row = Mathf.RoundToInt((c.g - 12) / 24f);
                int id = row * 9 + col;
                if ((uint)col >= 9 || row < 0 || (uint)id >= TownCrowdPopulation.Capacity + crew.Length) continue;
                best = d; closest = id;
            }
            return closest;
        }

        void ReleaseTargets()
        {
            picker.targetTexture = null;
            if (target) { target.Release(); UnityEngine.Object.Destroy(target); }
            if (pixels) UnityEngine.Object.Destroy(pixels);
        }

        public void Dispose()
        {
            picker.RemoveCommandBuffer(DrawEvent, commands);
            commands.Release(); ReleaseTargets();
            UnityEngine.Object.Destroy(material); UnityEngine.Object.Destroy(picker.gameObject);
        }
    }
}
