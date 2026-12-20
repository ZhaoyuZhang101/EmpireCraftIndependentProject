// Test-only large-city camera. It shares the real map's renderer, camera
// projection, actor catalogue and A* engine. It does not replace any live
// plan, copy its image into the world or advance the save's calendar.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task ShowLandmarkDistrict(LivingCitySurface live,CityViewResult result,CityBuilding[] buildings,float ppt)
        {
            var town=live.Town;
            var anchor=site;
            Check(EmpireCraft.Core.SettlementGround.TryFooting(app.World,site.Tile,site.Village,out var survey),
                "fixture settlement ground");
            var ground=EmpireCraft.Core.DistrictFootprint.Project(app.World,survey);
            Check(Mathf.Abs(ground.Scale-site.Scale)<1e-7f,"fixture footing");
            var root=new GameObject("Fixture / independent district");
            var c=root.AddComponent<Camera>();
            c.enabled=false;
            c.clearFlags=CameraClearFlags.SolidColor;
            c.backgroundColor=new Color(.224f,.26f,.192f);
            c.cullingMask=0;
            const int width=1600,height=900;
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32);
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            c.targetTexture=target;
            float tile=Mathf.PI*2/app.World.Width;
            try
            {
                using var maps=new CityMapLayer(root.transform);
                maps.BindLandmarkSurvey(site,result);
                using var v=new LivingCitySurface(c,live.ValidationAstarForLandmarks,null);
                v.InteriorMinuteOverride=720;
                double lastTick=0;
                async Task Tick(float seconds=.04f)
                {
                    await Frames(1);
                    var start=System.Diagnostics.Stopwatch.GetTimestamp();
                    v.Tick(nav,maps,anchor,tile,1/30f,town,seconds);
                    lastTick=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                }

                async Task AimAt(CityBuilding b,float ppm)
                {
                    v.SetInteriorMode(1);
                    var mid=new Vector2((float)b.Centre.X,(float)b.Centre.Y);
                    // The live navigator will not zoom into an empty ocean tile.
                    // Leave it over the actual surveyed town and solve for this
                    // independent chart's origin using the game's spherical log.
                    await CentreOn(site.Location,ppt*ppm);
                    anchor=site;
                    for(int k=0;k<24;k++)
                    {
                        var error=anchor.LocalMetres(nav.ChartCentre)-mid;
                        if(error.sqrMagnitude<.0001f)break;
                        anchor=new TownSite(site.Key,site.Tile,site.Name,site.Realm,site.Village,site.Strength,
                            ground,site.City,site.Family,site.ArchitectureFamily,anchor.Offset(error),site.Rural);
                    }
                    double enter=Time.realtimeSinceStartupAsDouble,deadline=enter+70;
                    double first=-1,opaque=-1,peak=0;
                    int before=v.ValidationSkylineModels, countAtEntry=0, entryUploads=0,maxUploads=0;
                    do
                    {
                        await Tick();
                        peak=Math.Max(peak,lastTick);
                        if(v.Paved && v.Visible && v.HousesDrawn>0)
                        {
                            if(first<0)
                            {
                                first=(Time.realtimeSinceStartupAsDouble-enter)*1000;
                                countAtEntry=v.HousesDrawn;
                                entryUploads=v.SkylineUploads;
                            }
                            maxUploads=Math.Max(v.SkylineUploads,maxUploads);
                            if(opaque<0 && v.StreetsOpaque)opaque=(Time.realtimeSinceStartupAsDouble-enter)*1000;
                        }
                        Check(Time.realtimeSinceStartupAsDouble<deadline,"fixture not ready "+b.Landmark);
                    }while(!v.Paved || !v.StreetsOpaque || v.InteriorReveal>.001f || ppm>=12 && v.ResidentCount<8);
                    int warm=0;
                    do{await Tick();warm++;}while(warm<5 || v.SkylineWaits!=0 && warm<60);
                    var count=v.ValidationSkylineCull();
                    Report($"ARRIVE {b.Landmark} ppm={ppm} first={first:F1} opaque={opaque:F1} tickPeak={peak:F1} "+
                        $"roofs={countAtEntry} cached={before} firstUploads={entryUploads} peakUploads={maxUploads} final={v.ValidationSkylineModels}");
                    Check(first>=0 && opaque>=first,"no complete district on approach");
                    Report($"STREAM {b.Landmark} ppm={ppm} candidates={count.broad} visible={count.exact} "+
                        $"missed={count.missed} warm={warm} waiting={v.SkylineWaits} MB={v.SkylineMemory/1048576f:F1}");
                    Check(count.missed==0 && v.SkylineWaits==0,"skyline clipping or stalled worker");
                    var centre=v.Frame.Centre;
                    Check((new Vector2(centre.x,centre.z)-mid).sqrMagnitude<1,"camera missed fixture "+b.Landmark);
                }

                Color32[] Capture(string file,bool compare=false)
                {
                    var previous=RenderTexture.active;
                    try
                    {
                        c.Render();
                        RenderTexture.active=target;
                        image.ReadPixels(new Rect(0,0,width,height),0,0);
                        image.Apply(false);
                        File.WriteAllBytes(Path.Combine(Folder,file+".png"),image.EncodeToPNG());
                        Report($"{file} fixture camera, {width}×{height}, {v.Frame.PixelsPerMetre:F2}px/m, "+
                            $"buildings={v.HousesDrawn}, batches={v.Batches}, models={v.ValidationSkylineModels}, "+
                            $"people={v.HanSubmitted}, {v.InteriorCaption}, cast={v.Indoors}, pose={v.InteriorPose}, FX={v.InteriorEffects}");
                        return compare?image.GetPixels32():null;
                    }
                    finally{RenderTexture.active=previous;}
                }

                if(Mode=="LightRail")
                {
                    await ObserveLightRail(v,result,AimAt,Tick,file=>Capture(file,true));
                    return;
                }
                if(Mode=="Concourse")
                {
                    await ObserveConcourse(v,result,AimAt,Tick,file=>Capture(file,true));
                    return;
                }
                await AimAt(buildings.First(b=>b.Landmark==CityLandmarkKind.DecoTower),5.4f);
                Check(v.HousesDrawn>0 && v.ValidationSkylineModels>0,"no model submitted in financial district");
                Capture("fixture-district");
                int roofs=v.HousesDrawn,models=v.ValidationSkylineModels;
                v.Hide();
                Check(!v.Visible && !v.ValidationFootpaths && v.Plan==null,"left active actors on the regional map");
                await AimAt(buildings.First(b=>b.Landmark==CityLandmarkKind.DecoTower),5.4f);
                Report($"RETURN roofs={roofs}->{v.HousesDrawn} models={models}->{v.ValidationSkylineModels}");
                Check(v.HousesDrawn==roofs,"district shrank on second visit");
                Capture("fixture-return");
                var milliseconds=new double[36];
                for(int i=0;i<milliseconds.Length;i++)
                {
                    await Tick();
                    milliseconds[i]=lastTick;
                    Check(v.SkylineUploads==0,"stationary skyline rebuilt");
                }
                Array.Sort(milliseconds);
                Report($"STREAM CITY CPU Tick only, 36 frames: median={milliseconds[18]:F3} ms p95={milliseconds[34]:F3} ms");
                foreach(var use in new[]{CityLandmarkKind.OperaHouse,CityLandmarkKind.Observatory,CityLandmarkKind.Stadium})
                {
                    var b=buildings.First(x=>x.Landmark==use);
                    await AimAt(b,use==CityLandmarkKind.Observatory?5:11);
                    Capture("fixture-street-"+use);
                    await AimAt(b,62);
                    v.SetInteriorMode(2);
                    if(v.OpenRoom!=b)v.ToggleRoom(b);
                    for(int i=0;i<40;i++)await Tick();
                    Check(v.OpenRoom==b && v.InteriorVertices>1000 && v.InteriorWorking,"no venue "+use);
                    Check(v.Indoors>=2 && v.InteriorEffects>0,"no cast or props "+use);
                    Check(v.InteriorPose==(use==CityLandmarkKind.OperaHouse?LabourCycle.Conduct:
                        use==CityLandmarkKind.Stadium?LabourCycle.SetShot:LabourCycle.Teach),"incorrect duty "+use);
                    var a=Capture("fixture-venue-"+use,true);
                    for(int i=0;i<13;i++)await Tick();
                    var next=Capture("fixture-venue-"+use+"-move",true);
                    int moving=0;
                    for(int y=height/3;y<2*height/3;y++)
                    for(int x=width/3;x<2*width/3;x++)
                    {
                        int k=y*width+x;
                        if(Math.Abs(next[k].g-a[k].g)>9)moving++;
                    }
                    Report($"VENUE {use} centre movement={moving}");
                    Check(moving>18,"frozen venue "+use);
                }
            }
            finally
            {
                c.targetTexture=null;
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(image);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
#endif
