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
    public sealed partial class FlatTreePresenter
    {
        internal (int fills,int maximum,int detailed) InspectUnderstorey()
        {
            var groupsInDetail=groups.Where(k=>(k.Key&255)<128 && (k.Key&1)!=0).Select(k=>k.Value).ToArray();
            int total=0,largest=0,detailed=0;
            foreach(var source in drawn.Where(d=>d.Fill).GroupBy(d=>(d.Tree.Tile,d.Tree.Slot)))
            {
                largest=Math.Max(largest,source.Count());
                total+=source.Count();
                detailed+=source.Count(d=>groupsInDetail.Contains(d.Group));
            }
            return(total,largest,detailed);
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal int PendingModels=>pendingDestroy.Count;
        internal int ReleaseCount=>releasedThisFrame;
        internal object ArtTicket=>activeArt;
        internal Mesh PavingTicket=>streetBed;
        internal (object walks,object crossings,object yards,object signals) RetainedSurvey =>
            retainedSheet?.Data is CityStreetPaving d ? (d.Footways,d.Crossings,d.Yards,d.Signals) : default;
        internal Mesh SparePavingTicket=>alternateBed;
        internal long StreetPayload=>SpareBytes(streetBed,bridgeCasters);
        internal long StreetSpareBudget=>SpareBudget;
        internal Mesh ReusableShape=>activeArt?.Houses.FirstOrDefault(m=>m) ??
            activeArt?.Walls.Values.FirstOrDefault(m=>m) ?? activeArt?.Yards.Values.FirstOrDefault(m=>m);

        internal bool HasPersistentScene => coveredStreets && coveredStreets.IsCreated() &&
            coveredStreets.format==RenderTextureFormat.ARGBHalf;
        internal bool HasPersistentShadow => streetShadow && streetShadow.IsCreated() &&
            streetShadow.format==RenderTextureFormat.RHalf && streetShadow.width==ShadowResolution;
        internal int SceneSamples => coveredStreets ? coveredStreets.antiAliasing : 0;
        internal bool PavingSettled(bool low)=>streetBed && bedLow==low && baking==null && Matches(surveyed);
        internal uint PavingTris=>streetBed.GetIndexCount(0)/3;
        internal (object walks,object crossings,object yards,object signals) SurveyObjects =>
            (ownWalks,ownStripes,yards,StreetSignals);
        internal Task<CityStreetPaving> ComparePaving(bool low)
        {
            var planCopy=plan;
            var centre=new CityPoint(bedOrigin.x,bedOrigin.z);
            var extent=bedCoverage;
            var links=surveyed;
            var key=site.Key;
            var parcels=Roads?.StreetMaps?.Access(key)?.Parcels;
            return Task.Run(()=>CityStreetPaving.Bake(planCopy.City,planCopy.Layout,centre,extent,links,key,null,parcels,low));
        }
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

        static IEnumerable<(float ppt,int reference,bool extra)> DrapeZooms(TownSite town)
        {
            // Keep all 28 native paper views at their original map zooms.
            foreach(int zoom in new[]{145,610,1280,46})yield return (zoom,zoom,false);
            // Only the diagnostic depth pair needs to isolate the paper at
            // the original physical street resolution. A player's street
            // camera would already cover that sheet with opaque buildings.
            float factor=(float)EmpireCraft.Core.SettlementGround.MetreInTiles*Mathf.PI*2 /
                (app.World.Width*town.Scale*CityViewTerrain.TownMetresPerCityMetre);
            if(factor<1.01f)yield break;
            try
            {
                foreach(int zoom in new[]{610,1280})
                {
                    float requested=zoom*factor;
                    nav.PaperLimitForValidation=requested;
                    yield return (requested,zoom,true);
                }
            }
            finally { nav.PaperLimitForValidation=0; }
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

        static void CheckUnderstorey()
        {
            var world=app.World;
            var trees=app.TerrainTrees;
            // Force the geographic chart, not a physically scaled street.
            // A natural forest has many genuine fill candidates at this zoom.
            nav.SetStreetScale(0);
            nav.BeginTownView(site.Location,151,app.CalendarDay);
            trees.Tick(true);
            int total=0,maximum=0,high=0;
            for(int k=0;k<256 && total<8;k++)
            {
                int tile=(site.Tile+k*12289)%world.Count;
                for(int slot=0;slot<FlatPhysicalTrees.SlotsPerTile;slot++)
                {
                    if(!FlatPhysicalTrees.TryGet(world,tile,slot,out var tree) || tree.IsStump)continue;
                    nav.BeginTownView(new PlanetLocation(tree.Longitude,tree.Latitude),1775,app.CalendarDay);
                    trees.Tick(true);
                    var stats=trees.InspectUnderstorey();
                    total+=stats.fills;
                    high+=stats.detailed;
                    maximum=Math.Max(maximum,stats.maximum);
                    break;
                }
            }
            Report($"UNDERSTOREY instances={total} peakPerSource={maximum} detailed={high}");
            Check(total>0 && maximum<=5 && high==0,"missing understorey sample or high detail on a fill tree");
        }

        static async Task CheckStreetRelease(LivingCitySurface city,float ppt)
        {
            var retired=city.PavingTicket;
            var survey=city.RetainedSurvey;
            int restored=city.RestoredSheets;
            var retained=city.ReusableShape;
            var ticket=city.ArtTicket;
            Check(retired && retained && ticket!=null,"missing paving or cache sample");
            int peak=0,released=0,maxPerFrame=0;
            double last=Time.realtimeSinceStartupAsDouble,slowest=0;
            nav.BeginTownView(site.Location,ppt*.92f,app.CalendarDay);
            for(int n=0;n<600;n++)
            {
                await Awaitable.NextFrameAsync();
                double now=Time.realtimeSinceStartupAsDouble;
                slowest=Math.Max(slowest,(now-last)*1000);
                last=now;
                peak=Math.Max(peak,city.PendingModels);
                maxPerFrame=Math.Max(maxPerFrame,city.ReleaseCount);
                released+=city.ReleaseCount;
                if(n>=11 && city.PendingModels==0)break;
            }
            await Frames(2);
            Report($"RETIRE pendingPeak={peak} released={released} maxPerFrame={maxPerFrame} exitMax={slowest:F3}ms");
            Check(!retired && retained && city.PendingModels==0 && released>0 && maxPerFrame<=6,
                "queued meshes leaked or the shared release budget was exceeded");
            Check(!city.Visible && city.ArtTicket==null && city.SceneReleased && city.CoverageReleased,
                "street targets leaked on exit");
            Check(nav.SurfaceMaterial.GetFloat("_FlatStreetCoverage")==0,"settlement props stayed disabled");
            double start=Time.realtimeSinceStartupAsDouble;
            nav.BeginTownView(site.Location,ppt*2.35f,app.CalendarDay);
            await Wait(()=>demo.InStreets && city.Paved && city.Site.Key==site.Key,"street cache re-entry");
            Check(ReferenceEquals(city.ArtTicket,ticket) && city.ReusableShape==retained,"same-city model cache missed");
            bool reused=city.RestoredSheets>restored;
            if(reused)Check(city.SurveyObjects.Equals(survey),"restored a different district survey");
            Report($"CACHE sameShape=True reentry={Time.realtimeSinceStartupAsDouble-start:F3}s restoredPaving={reused} "+
                $"lookup={city.SheetLookup} bytes={city.SheetBytes}");
            await CentreOn(site.Location,ppt*.92f);
        }

        static void CheckFacilityDetail()
        {
            long low=0,full=0;
            int forms=0;
            void Pair(string name,Mesh shell,Mesh fine)
            {
                Check(shell && fine && shell!=fine && shell.bounds.size.x>0 && shell.bounds.size.y>0 &&
                    shell.bounds.size.z>0,"invalid facility "+name);
                uint a=shell.GetIndexCount(0)/3,b=fine.GetIndexCount(0)/3;
                Report($"MODEL {name} tris={a}/{b} height={shell.bounds.size.y:F2}/{fine.bounds.size.y:F2}");
                Check(a>0 && a<b,"facility LOD did not save triangles "+name);
                low+=a;
                full+=b;
                forms++;
            }
            for(int k=(int)CityBuildingKind.Barracks;k<=(int)CityBuildingKind.FishingBoat;k++)
            {
                var kind=(CityBuildingKind)k;
                var shell=CityModernModels.Facility(kind,8,0,site.Family,false);
                Pair(kind.ToString(),shell,CityModernModels.Facility(kind,8,0,site.Family,true));
                Check(shell==CityModernModels.Facility(kind,8,0,site.Family,false),"uncached facility "+kind);
            }
            for(int stage=1;stage<=3;stage++)
                Pair("construction"+stage,CityModernModels.Facility(CityBuildingKind.House,1,stage,site.Family,false),
                    CityModernModels.Facility(CityBuildingKind.House,1,stage,site.Family));
            Pair("Longhouse",CityModernModels.Longhouse(false),CityModernModels.Longhouse());
            Pair("Kiln",CityModernModels.Kiln(false),CityModernModels.Kiln());
            Pair("Pen",CityModernModels.Pen(false),CityModernModels.Pen());
            Pair("Store",CityModernModels.Store(false),CityModernModels.Store());
            Pair("Hearth",CityModernModels.Hearth(false),CityModernModels.Hearth());
            Pair("Totem",CityModernModels.Totem(false),CityModernModels.Totem());
            Report($"FACILITIES forms={forms} triangles={low}/{full} retained={100.0*low/full:F1}%");
            Check(low<=full*.35,"coarse facilities exceed the triangle budget");
        }

        static async Task CheckPavingDetail(LivingCitySurface city,float ppt)
        {
            await Wait(()=>city.PavingSettled(true),"coarse streets");
            var low=await city.ComparePaving(true);
            var fine=await city.ComparePaving(false);
            Check(low.ValidationSameSurvey(fine) && low.Footways.Count>0,"LOD changed a walk or crossing");
            Report($"PAVING-CHANNELS vertices={low.VerifyUploadedChannels()}/{fine.VerifyUploadedChannels()}");
            var survey=city.SurveyObjects;
            var original=city.PavingTicket;
            var spare=city.SparePavingTicket;
            bool prewarmed=spare!=null;
            long coarseBytes=city.StreetPayload;
            uint triangles=city.PavingTris;
            await CentreOn(site.Location,ppt*4.55f);
            await Wait(()=>city.PavingSettled(false),"fine streets");
            Check(city.SurveyObjects.Equals(survey) && city.PavingTris>triangles,"detail replaced a street survey");
            if(coarseBytes<=city.StreetSpareBudget && city.StreetPayload<=city.StreetSpareBudget)
                Check(prewarmed,"discarded a district pavement within the spare mesh budget");
            if(prewarmed)Check(city.PavingTicket==spare,"prewarmed paving was not reused");
            Report($"PAVING triangles={triangles}/{city.PavingTris} walks={fine.Footways.Count} crossings={fine.Crossings.Count} bridges={fine.BuiltBridges} prewarmed={prewarmed} bytes={coarseBytes}/{city.StreetPayload}");
            await CentreOn(site.Location,ppt*4.45f);
            await Wait(()=>city.PavingSettled(true),"coarse streets on reversal");
            Check(city.SurveyObjects.Equals(survey) && city.PavingTris==triangles,"reversed street detail lost its survey");
            if(prewarmed)Check(city.PavingTicket==original,"prewarmed street lost its coarse mesh");
        }

        static async Task NearSurfaceLodAndDepthChecks()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            float ppt=Mathf.PI*2/app.World.Width/(site.Scale*CityViewTerrain.TownMetresPerCityMetre);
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
            CheckStreetRuler(site,"district",2.35f);
            Shot("near-street");
            // Preserve the exact generated survey behind the screenshot.
            var cameraFrame=city.Frame;
            var rect=cameraFrame.Viewport;
            Report($"NEAR-GROUND site={site.Key} centre={cameraFrame.Centre:F4} ppm={cameraFrame.PixelsPerMetre:F4} "+
                $"tl={cameraFrame.Ground(new Vector2(rect.xMin,rect.yMax)):F4} tr={cameraFrame.Ground(rect.max):F4} "+
                $"bl={cameraFrame.Ground(rect.min):F4} br={cameraFrame.Ground(new Vector2(rect.xMax,rect.yMin)):F4}");
            WriteCase(site,city.Plan);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(Folder,"near-roads.bin"),city.Plan.City.Graph.Encode());
            await CheckPavingDetail(city,ppt);
            CheckFacilityDetail();
            await CentreOn(site.Location,ppt*13);
            Check(city.ShadowResolution==2048 && city.HasPersistentShadow,"doorway shadow upgrade");
            CheckStreetRuler(site,"detail",13f);
            Shot("near-detail");
            var person=city.Residents.Where(r=>r.Drawn && r.Age>=18 && !r.AtCourt && r.AtWork==null)
                .OrderBy(r=>r.Position.sqrMagnitude).FirstOrDefault();
            var location=person==null?site.Location:site.Offset(person.Position*CityViewTerrain.TownMetresPerCityMetre);
            await CentreOn(location,ppt*nav.StreetClose);
            await Frames(12);
            CheckStreetRuler(site,"doorway",nav.StreetClose);
            Shot("near-doorway");
            await CentreOn(site.Location,ppt*1.72f);
            await Frames(20);
            Check(city.HasPersistentScene && city.CoverageReleased && city.StreetOpacity<1,
                "street fade suppressed the terrain");
            Shot("near-blend");
            await Frames(2); // Finish screenshot readback before timing the transition.
            await CheckStreetRelease(city,ppt);
            CheckUnderstorey();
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
