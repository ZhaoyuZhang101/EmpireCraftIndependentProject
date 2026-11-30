using System;
using System.Collections.Generic;
using Orbis.Flat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Orbis.Editor
{
    // Read linear radiance from the production building pass. Both patches have
    // the same pigment and geographic footing; only their outward normals differ.
    public static class TownSurfaceLightingRegression
    {
        public static void Run()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            var previous = RenderTexture.active;
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var material = new Material(Resources.Load<Shader>("ORBIS/CivilizationDemo/TownArchitecture"));
            Material resident = null;
            var mesh = new Mesh();
            var target = RenderTexture.GetTemporary(16, 16, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            try
            {
                GameObject ObjectInScene(string name)
                {
                    var go = new GameObject(name);
                    SceneManager.MoveGameObjectToScene(go, scene);
                    return go;
                }

                var camera = ObjectInScene("Lighting probe camera").AddComponent<Camera>();
                camera.scene = scene;
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.targetTexture = target;
                camera.renderingPath = RenderingPath.Forward;
                camera.transform.position = Vector3.back * 2;

                var face = ObjectInScene("Neutral facade");
                face.transform.position = Vector3.forward;
                mesh.vertices = new[] { new Vector3(-1,-1,0), new Vector3(-1,1,0), new Vector3(1,1,0), new Vector3(1,-1,0) };
                mesh.colors32 = new[] { Grey, Grey, Grey, Grey };
                mesh.uv = new Vector2[4];
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                face.AddComponent<MeshFilter>().sharedMesh = mesh;
                face.AddComponent<MeshRenderer>().sharedMaterial = material;
                var otherLight = ObjectInScene("Independent Unity key").AddComponent<Light>();
                otherLight.type = LightType.Directional;
                otherLight.transform.rotation = Quaternion.LookRotation(-Vector3.right);
                otherLight.shadows = LightShadows.None;

                material.SetMatrix("_TownWorldToPlanet", Matrix4x4.identity);
                material.SetVector("_TownChartCenter", new Vector4(0,0,1,0));
                material.SetFloat("_FlatDayNight", 1);
                material.SetFloat("_FlatAtmosphere", 1);
                material.SetFloat("_SkyReady", 1);
                material.SetFloat("_FlatCloudShadows", 1);
                material.SetVector("_OrbisNightParams", new Vector4(1,1,1,1));
                material.SetVector("_OrbisMoonColor", Color.white);
                material.SetVector("_OrbisNightSkyColor", new Vector4(.04f,.055f,.08f,0));
                material.SetVector("_OrbisAirglowColor", Vector4.zero);
                material.SetTexture("_SkyTex", Texture2D.blackTexture);
                ShaderUtil.CompilePass(material, 0, true);

                float Sample(Vector3 normal)
                {
                    mesh.normals = new[] { normal, normal, normal, normal };
                    camera.Render();
                    RenderTexture.active = target;
                    pixel.ReadPixels(new Rect(8,8,1,1), 0, 0);
                    return pixel.GetPixel(0,0).grayscale;
                }
                float Contrast()
                {
                    float east = Sample(Vector3.right), west = Sample(Vector3.left);
                    if (!(east + west > .0001f)) throw new Exception("No lit facade pixels");
                    return (east - west) / (east + west);
                }

                var rising = new Vector3(1,0,.38f).normalized;
                var setting = new Vector3(-1,0,.38f).normalized;
                material.SetVector("_FlatSun", rising);
                float clear = Contrast();
                material.SetVector("_FlatSun", setting);
                float sunset = Contrast();
                material.SetVector("_FlatSun", rising);
                material.SetTexture("_SkyTex", Texture2D.whiteTexture);
                float overcast = Contrast();
                material.SetTexture("_SkyTex", Texture2D.blackTexture);
                material.SetVector("_FlatSun", Vector3.back);
                material.SetVector("_OrbisMoon", new Vector4(setting.x,setting.y,setting.z,.12f));
                float fullMoon = Contrast();
                material.SetVector("_OrbisMoon", Vector4.zero);
                float newMoon = Contrast();
                material.SetFloat("_FlatDayNight", 0);
                float cartographic = Contrast();
                string result = $"east sun={clear:F4}, west sun={sunset:F4}, overcast={overcast:F4}, west moon={fullMoon:F4}, new moon={newMoon:F4}, map key={cartographic:F4}";
                if (!(clear > .10f && sunset < -.10f && Mathf.Abs(overcast) < clear * .50f &&
                      fullMoon < -.02f && Mathf.Abs(newMoon) < .015f && cartographic < -.05f))
                    throw new Exception("Town surface lighting mismatch | " + result);
                Debug.Log("PASS town surface lighting | " + result);

                // Put the same undyed linen pigment on a surveyed facade and on
                // the Han RT skinning pass. Compare actual linear camera pixels.
                var actor = HanTownVillager.Create(face.transform, 0);
                resident = new Material(actor.GetComponent<MeshRenderer>().sharedMaterial);
                actor.gameObject.SetActive(false);
                resident.SetMatrix("_TownWorldToPlanet", Matrix4x4.identity);
                resident.SetVector("_TownChartCenter", new Vector4(0,0,1,0));
                resident.SetVector("_HanPose", new Vector4(0,0,1,0));
                resident.SetVector("_HanLook", new Vector4(2,0,6,0));
                var hemp = new Color32(154,146,127,255); // Pingmin's material row 6, base colour.
                mesh.colors32 = new[] { hemp, hemp, hemp, hemp };
                var swatch = new Vector4(0,6,6,0);
                mesh.SetUVs(0, new List<Vector4> { swatch, swatch, swatch, swatch });
                var probe = face.GetComponent<MeshRenderer>();
                float worst = 0;
                string worstCase = null;
                void Compare(string label, Vector3 solar, Texture cloud, Vector4 lunar, float dayNight)
                {
                    foreach (var shaderMaterial in new[] { material, resident })
                    {
                        shaderMaterial.SetVector("_FlatSun", solar);
                        shaderMaterial.SetVector("_OrbisMoon", lunar);
                        shaderMaterial.SetVector("_OrbisNightParams", Vector4.one);
                        shaderMaterial.SetVector("_OrbisMoonColor", Color.white);
                        shaderMaterial.SetVector("_OrbisNightSkyColor", new Vector4(.04f,.055f,.08f,0));
                        shaderMaterial.SetVector("_OrbisAirglowColor", Vector4.zero);
                        shaderMaterial.SetFloat("_FlatDayNight", dayNight);
                        shaderMaterial.SetFloat("_FlatAtmosphere", 1);
                        shaderMaterial.SetFloat("_SkyReady", 1);
                        shaderMaterial.SetFloat("_FlatCloudShadows", 1);
                        shaderMaterial.SetTexture("_SkyTex", cloud);
                    }
                    foreach (var normal in new[] { Vector3.right, Vector3.left, Vector3.forward })
                    {
                        probe.sharedMaterial = material;
                        Sample(normal);
                        Color facade = pixel.GetPixel(0,0);
                        probe.sharedMaterial = resident;
                        Sample(normal);
                        Color cloth = pixel.GetPixel(0,0);
                        float delta = Mathf.Max(Mathf.Abs(cloth.r - facade.r), Mathf.Abs(cloth.g - facade.g),
                            Mathf.Abs(cloth.b - facade.b)) / Mathf.Max(.0001f, facade.maxColorComponent);
                        if (delta > worst) { worst = delta; worstCase = $"{label} {normal}: cloth={cloth.grayscale:F5}, facade={facade.grayscale:F5}"; }
                    }
                }
                Compare("sunrise", rising, Texture2D.blackTexture, Vector4.zero, 1);
                Compare("sunset", setting, Texture2D.blackTexture, Vector4.zero, 1);
                Compare("overcast", rising, Texture2D.whiteTexture, Vector4.zero, 1);
                Compare("moonlit", Vector3.back, Texture2D.blackTexture, new Vector4(setting.x,setting.y,setting.z,.12f), 1);
                Compare("moonless", Vector3.back, Texture2D.blackTexture, Vector4.zero, 1);
                Compare("map", rising, Texture2D.blackTexture, Vector4.zero, 0);
                if (worst > .035f) throw new Exception($"Resident / facade lighting diverged by {worst:P2} | {worstCase}");
                Debug.Log($"PASS resident / facade radiance | 18 comparisons, max relative RGB difference {worst:P2} | {worstCase}");
            }
            finally
            {
                RenderTexture.active = previous;
                EditorSceneManager.ClosePreviewScene(scene);
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixel);
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(material);
                if (resident) UnityEngine.Object.DestroyImmediate(resident);
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        static readonly Color32 Grey = new Color32(180, 180, 180, 255);
    }
}
