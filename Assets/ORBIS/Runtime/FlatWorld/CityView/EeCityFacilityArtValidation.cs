#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Orbis.Flat
{
    public static class EeCityFacilityArtValidation
    {
        sealed class Shore : ICityTerrain
        {
            public bool IsWater(double x, double y) => y < -148;
            public bool IsSteep(double x, double y) => false;
        }

        [MenuItem("Tools/ORBIS/Civilization/Validate city facility art")]
        public static void Run()
        {
            string output = Path.GetFullPath("ValidationOutput/EeCityFacilities");
            Directory.CreateDirectory(output);
            var site = new CitySite { Seed = 611, Form = CityForm.Grid, HalfExtent = 740, Terrain = new Shore() };
            site.AddTrunks(.1, 1.69, 3.12, 4.65);
            var city = new CityGrowth(site);
            city.Grow(0, 600); city.Grow(1, 1500); city.Grow(2, 3000);
            var works = new List<CityFacility>();
            for (var k = CityBuildingKind.Barracks; k <= CityBuildingKind.FishingBoat; k++)
            {
                CityPoint? at = k switch
                {
                    CityBuildingKind.FishingDock => new CityPoint(-90,-149),
                    CityBuildingKind.NavalDockyard => new CityPoint(-145,-148),
                    CityBuildingKind.FishingBoat => new CityPoint(-90,-184),
                    CityBuildingKind.Quarry => new CityPoint(175,110),
                    CityBuildingKind.GoldMine => new CityPoint(210,90),
                    CityBuildingKind.IronMine => new CityPoint(174,63),
                    _ => null
                };
                works.Add(new CityFacility(k, k == CityBuildingKind.Airbase ? 8 : 3, survey: at));
            }
            const int width = 408, height = 256;
            var gallery = new Texture2D(width * 4, height * 4, TextureFormat.RGB24, false);
            var hashes = new HashSet<int>();
            var previous = RenderTexture.active;
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                using var stage = new CityViewStage(width, height);
                var layout = CityLayout.Build(city, CityViewStage.MeasureModels("Huaxia"), works.ToArray());
                Require(layout.Facilities.Count == works.Count, "Missing facility parcel");
                stage.Load(city, layout, "Huaxia");
                for (int i = 0; i < layout.Facilities.Count; i++)
                {
                    var b = layout.Facilities[i];
                    var mesh = CityModernModels.Facility(b.Kind, b.Facility.Tier, 0, "Huaxia");
                    Require(mesh.vertexCount > 30 && mesh.bounds.size.sqrMagnitude > 7, "Empty mesh " + b.Kind);
                    stage.Focus(b); stage.Tick();
                    var shot = Read(stage.Texture);
                    try
                    {
                        var pixels = shot.GetPixels32();
                        int hash = 17, magenta = 0; var colours = new HashSet<Color32>();
                        for (int j = 0; j < pixels.Length; j += 17)
                        {
                            var px = pixels[j]; hash = unchecked(hash * 31 + px.GetHashCode()); colours.Add(px);
                            if (px.r > 240 && px.g < 25 && px.b > 235) magenta++;
                        }
                        Require(hashes.Add(hash) && colours.Count > 12 && magenta < 16, "Unresolved facility render " + b.Kind);
                        gallery.SetPixels(i % 4 * width, (3 - i / 4) * height, width, height, shot.GetPixels());
                        if (b.Kind == CityBuildingKind.Barracks || b.Kind == CityBuildingKind.NavalDockyard || b.Kind == CityBuildingKind.FarmGranary)
                            File.WriteAllBytes(Path.Combine(output, "panorama-" + b.Kind + ".png"), shot.EncodeToPNG());
                    }
                    finally { CityViewStage.Free(shot); }
                }
                var barracks = layout.Facilities.First(b => b.Kind == CityBuildingKind.Barracks);
                stage.Load(city, layout, "Roma"); stage.Focus(barracks); stage.Tick();
                var roman = Read(stage.Texture);
                File.WriteAllBytes(Path.Combine(output, "panorama-barracks-roma.png"), roman.EncodeToPNG());
                CityViewStage.Free(roman);
                var chineseMesh = CityModernModels.Facility(CityBuildingKind.Barracks, 3, 0, "Huaxia");
                var romanMesh = CityModernModels.Facility(CityBuildingKind.Barracks, 3, 0, "Roma");
                Require(!chineseMesh.vertices.SequenceEqual(romanMesh.vertices), "Distinct cultural architecture");
                gallery.Apply();
                File.WriteAllBytes(Path.Combine(output, "panorama-gallery.png"), gallery.EncodeToPNG());
                foreach (bool near in new[] { false, true })
                {
                    var map = new Texture2D(768, 768, TextureFormat.RGBA32, false);
                    map.LoadRawTextureData(CityMapRaster.Render(city, layout, 768, 280, near)); map.Apply();
                    File.WriteAllBytes(Path.Combine(output, near ? "street-map.png" : "street-map-far.png"), map.EncodeToPNG());
                    CityViewStage.Free(map);
                }
                string report = "PASS " + layout.Facilities.Count + " distinct facility renders, cultural barracks and two city map levels.";
                File.WriteAllText(Path.Combine(output, "report.txt"), report);
                Debug.Log(report);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
                RenderTexture.active = previous; CityViewStage.Free(gallery);
            }
        }

        static Texture2D Read(RenderTexture target)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply();
            RenderTexture.active = previous;
            return texture;
        }

        static void Require(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); }
    }
}
#endif
