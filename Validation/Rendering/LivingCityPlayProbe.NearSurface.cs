#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Orbis.Planet;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal bool HasPersistentScene => coveredStreets && coveredStreets.IsCreated() &&
            coveredStreets.format==RenderTextureFormat.ARGBHalf;
        internal bool HasPersistentShadow => streetShadow && streetShadow.IsCreated() &&
            streetShadow.format==RenderTextureFormat.RHalf && streetShadow.width==ShadowResolution;
        internal int SceneSamples => coveredStreets ? coveredStreets.antiAliasing : 0;
    }

    public static partial class LivingCityPlayProbe
    {
        static IEnumerable<(TownSite town,int era,bool checkWindow)> DrapeSites(TownSiteCatalog catalogue)
        {
            // Preserve the historical route on old maps. Regenerated worlds may
            // renumber capitals, promote a city or turn an old seat into a village.
            var slots=new[]{ (16,2), (25,2), (5,5), (4,5), (70,5), (33,5), (60,5) };
            var seats=catalogue.Sites.Where(s=>!s.Village && s.Scale>0).ToArray();
            var used=new HashSet<int>();
            foreach(var (preferred,era) in slots)
            {
                var target=seats.Where(s=>!used.Contains(s.Key) && CityViewBuilder.EraOf(s)<=era)
                    .OrderByDescending(s=>s.Key==preferred)
                    .ThenBy(s=>slots.Any(slot=>slot.Item1==s.Key))
                    .ThenByDescending(s=>s.Population).ThenBy(s=>s.Key).FirstOrDefault();
                Check(target!=null,$"Drape needs seven distinct seats, including two at era 2. Available={seats.Length}");
                used.Add(target.Key);
                Report($"DRAPE seat={target.Key} requested={preferred} era={era} live={CityViewBuilder.EraOf(target)}");
                yield return (target,era,preferred==33);
            }
        }

        static void CheckCameraState(string stage)
        {
            bool depth=!nav.IsFlat || nav.IsAtlas;
            var wanted=depth ? DepthTextureMode.Depth : DepthTextureMode.None;
            Check(cam.depthTextureMode==wanted,$"{stage} depth={cam.depthTextureMode}, expected {wanted}");
            Check(nav.ProbeTerrain.shadowCastingMode==(depth?ShadowCastingMode.On:ShadowCastingMode.Off),
                stage+" terrain depth caster");
            if(!nav.IsAtlas)
            {
                var terrain=nav.ProbeTerrain.GetComponent<MeshFilter>().sharedMesh;
                Check(terrain.GetIndexCount(0)==nav.TerrainTris*3,"terrain GPU/picker topology differs");
                Check(!depth || nav.TerrainTris==65536,"coarse mesh during fold");
            }
        }

        static void CheckReliefWheel()
        {
            // Test the geographic wheel inversion outside the separately anchored
            // street plane. A short deterministic spring crosses both mesh LODs.
            nav.SetStreetScale(0);
            var centre=site.Location;
            nav.BeginTownView(centre,164,app.CalendarDay);
            for(int i=0;i<24 && nav.TerrainTris!=16384;i++)
            {
                centre=PlanetCoordinateSystem.FromMapUV((i+.5)/24,.5);
                nav.BeginTownView(centre,164,app.CalendarDay);
            }
            Check(nav.TerrainTris==16384,"no low-relief test site switched to the light mesh");
            nav.BeginTownView(centre,151,app.CalendarDay);
            Check(nav.TerrainTris==65536,"premature low relief LOD");
            var cursor=cam.pixelRect.center+new Vector2(-63,34);
            Check(nav.TryGetPlanetLocation(cursor,out var anchor),"initial wheel anchor");
            nav.Wheel(-2,cursor,app.CalendarDay);
            float maxDrift=0,maxError=0;
            int lightFrames=0;
            for(int i=0;i<36;i++)
            {
                nav.Tick(1f/60,app.CalendarDay);
                CheckCameraState("wheel "+i);
                Check(nav.TryProjectLocationToWorld(anchor,out var at),"lost anchor");
                maxDrift=Mathf.Max(maxDrift,((Vector2)cam.WorldToScreenPoint(at)-cursor).magnitude);
                if(nav.TerrainTris!=16384)continue;
                lightFrames++;
                var lattice=nav.SurfaceMaterial.GetVector("_PlantLattice");
                Check(lattice.x==128 && lattice.y==65,"plant receiver uses the wrong terrain lattice");
                foreach(var d in new[]{new Vector2(-241,109),new Vector2(105,132),new Vector2(211,-102),new Vector2(-174,-123)})
                {
                    var pixel=cam.pixelRect.center+d;
                    Check(nav.TryReliefPoint(pixel,out var chart),"missed light disc");
                    var direction=nav.LocalDirection(chart*(Mathf.PI*2/app.World.Width));
                    var loc=PlanetCoordinateSystem.FromWorld(direction,default,1);
                    Check(nav.TryProjectLocationToWorld(loc,out var world),"failed relief reprojection");
                    maxError=Mathf.Max(maxError,((Vector2)cam.WorldToScreenPoint(world)-pixel).magnitude);
                }
            }
            Report($"RELIEF lightFrames={lightFrames} picks={lightFrames*4} error={maxError:F5}px wheel={maxDrift:F5}px");
            Check(lightFrames>0 && maxError<.05f && maxDrift<.05f,"terrain picker or wheel slipped");
        }

        static async Task NearSurfaceLodAndDepthChecks()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            float ppt=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,ppt*2.35f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetOpacity>=1,"opaque street",90);
            var city=demo.Streets;
            await Frames(28);
            CheckCameraState("street");
            Check(nav.TerrainTris==16384 && city.HasPersistentScene && city.HasPersistentShadow,
                "street render targets missing");
            Check(city.ShadowResolution==(nav.FineStreetQuality?2048:1024),"wrong street shadow size");
            Check(nav.SurfaceMaterial.GetFloat("_FlatStreetCoverage")>=.999f,"street prop suppression missing");
            int reused=0,redrawn=0;
            for(int i=0;i<70;i++)
            {
                await Frames(1);
                if(city.ShadowDraws==0)reused++;else redrawn++;
            }
            Report($"STREET triangles={nav.TerrainTris} msaa={city.SceneSamples} shadow={city.ShadowResolution} refreshed={redrawn} reused={reused}");
            Check(reused>0 && redrawn>0,"sun map never reused or never refreshed");
            Shot("near-street");
            await CentreOn(site.Location,ppt*13);
            Check(city.ShadowResolution==2048 && city.HasPersistentShadow,"doorway shadow upgrade");
            Shot("near-detail");
            await CentreOn(site.Location,ppt*1.72f);
            await Frames(20);
            Check(city.HasPersistentScene && city.CoverageReleased && city.StreetOpacity<1,
                "street fade suppressed the terrain");
            Shot("near-blend");
            await CentreOn(site.Location,ppt*.92f);
            Check(!city.Visible && city.SceneReleased && city.CoverageReleased,"street targets leaked on exit");
            Check(nav.SurfaceMaterial.GetFloat("_FlatStreetCoverage")==0,"settlement props stayed disabled");
            CheckReliefWheel();
            nav.OpenAtlas(app.CalendarDay);
            CheckCameraState("atlas");
            nav.CloseStrategic(app.CalendarDay);
            CheckCameraState("atlas return");
            nav.GoGlobe(app.CalendarDay);
            bool folded=false;
            for(int i=0;i<180 && !nav.IsGlobe;i++)
            {
                await Frames(1);
                CheckCameraState("return "+i);
                if(nav.IsTransitioning && !folded)
                {
                    folded=true;
                    Shot("near-fold");
                }
            }
            Check(folded && nav.IsGlobe,"no actual atmosphere fold observed");
            CheckCameraState("globe");
            Shot("near-globe");
            await CentreOn(site.Location,ppt*2.35f);
            CheckCameraState("street return");
        }
    }
}
#endif
