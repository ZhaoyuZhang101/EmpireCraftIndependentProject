#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using EmpireCraft.Core;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static class EeUnitArtValidation
    {
        [MenuItem("Tools/ORBIS/Civilization/Validate epoch unit miniatures")]
        public static void Run()
        {
            var root = new GameObject("Catalog miniature review");
            var pictures = new List<Texture2D>();
            using var bank = new EeUnitMeshBank();
            using var studio = new RtsUnitPortraitStage(180);
            var previous = RenderTexture.active;
            var resolved = RenderTexture.GetTemporary(180, 180, 0, RenderTextureFormat.ARGB32);
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            const uint dye = 0x953F35;
            try
            {
                var actor = HanTownVillager.Create(root.transform, 0, "Huaxia");
                var other = HanTownVillager.Create(root.transform, 0, "Roma");
                var hashes = new HashSet<int>();
                var pixelHashes = new HashSet<int>();
                var output = Path.GetFullPath("ValidationOutput/EeUnits");
                Directory.CreateDirectory(output);
                var corps = new CorpsData { arm = (int)CorpsArmSystem.Arm.Tank };
                Check(TownArmyMapLayer.MapCorpsOrder(corps).Id == EeUnitId.BattleTank && corps.ee_equipment == null,
                    "Reading a legacy tank formation changed its equipment");
                corps.ee_equipment = new int[9];
                corps.ee_equipment[(int)EeUnitLine.CavalryArmor] = (int)EeUnitId.ModernMbt + 1;
                Check(TownArmyMapLayer.MapCorpsOrder(corps).Id == EeUnitId.ModernMbt &&
                    Array.FindAll(corps.ee_equipment, n => n != 0).Length == 1, "Reading issued tanks changed their equipment");
                foreach (var unit in EeUnitCatalog.All)
                {
                    var arm = EeBattlefieldModels.ArmFor(unit);
                    if (EeBattlefieldModels.UsesVehicleOrShipMesh(unit))
                    {
                        var mesh = bank.Get(unit, dye, false);
                        var low = bank.Get(unit, dye, true);
                        Check(mesh && low && mesh != low && low.vertexCount < mesh.vertexCount &&
                            mesh.vertexCount < 18000 && mesh.bounds.size.sqrMagnitude > 1, "LOD or bounds " + unit.Id);
                        Check(bank.Get(unit, dye, false) == mesh, "Repeated mesh allocation " + unit.Id);
                        int h = 17;
                        foreach (var p in mesh.vertices) h = unchecked(h * 31 + p.GetHashCode());
                        Check(hashes.Add(h), "Two catalog machines have identical geometry " + unit.Id);
                    }
                    else
                    {
                        actor.SetEpochUniform(unit); other.SetEpochUniform(unit);
                        Check(actor.PoseMesh != other.PoseMesh && actor.PoseMesh.name.Contains(unit.Id.ToString()) &&
                            actor.LocalModelBounds.size.y > 1.15f, "Fitted cultural model " + unit.Id);
                    }
                    studio.SyncAndRender(arm, dye, false, 0, "Huaxia", unit);
                    Graphics.Blit(studio.Texture, resolved);
                    RenderTexture.active = resolved;
                    var image = new Texture2D(180, 180, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(0,0,180,180),0,0); image.Apply();
                    pictures.Add(image);
                    int visible = 13, minLuma = 765, maxLuma = 0, shaderErrors = 0;
                    var pixels = image.GetPixels32();
                    for (int i = 0; i < pixels.Length; i += 19)
                    {
                        var p = pixels[i];
                        int luma = p.r + p.g + p.b;
                        minLuma = Math.Min(minLuma, luma);
                        maxLuma = Math.Max(maxLuma, luma);
                        if (p.r > 200 && p.b > 200 && p.g < 45) shaderErrors++;
                        visible = unchecked(visible * 31 + p.GetHashCode());
                    }
                    Check(maxLuma - minLuma > 80 && shaderErrors < 15, "Empty or invalid render " + unit.Id);
                    Check(pixelHashes.Add(visible), "Identical catalog portraits " + unit.Id);
                }
                Check(pictures.Count == 54 && hashes.Count == 33, "Catalog art coverage");
                const int columns = 9;
                int rows = (pictures.Count + columns - 1) / columns;
                var gallery = new Texture2D(columns*180, rows*180, TextureFormat.RGB24, false);
                try
                {
                    for (int i=0; i<pictures.Count; i++)
                        gallery.SetPixels(i%columns*180, (rows-1-i/columns)*180, 180, 180, pictures[i].GetPixels());
                    gallery.Apply();
                    File.WriteAllBytes(Path.Combine(output,"catalog.png"),gallery.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(gallery); }
                Debug.Log($"PASS epoch miniatures: {pictures.Count} live catalog portraits, fitted clothing and two machine LODs. {output}");
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(resolved);
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
                foreach (var tex in pictures) UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static void Check(bool ok,string reason) { if (!ok) throw new InvalidOperationException(reason); }
    }
}
#endif
