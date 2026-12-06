#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public static partial class EeWarfarePlayValidation
    {
        static readonly List<GatheringWorkerView> sampleWorkers = new();
        static City workCity;
        static GatheringTrip trip;
        static int workerId, openingStock, openingTrees, delivered;
        static int hoverFrames;
        static CityWorkKind kind;
        static PlanetLocation departed;
        static double EmpireDay(FlatWorldApp app) =>
            EmpireCoreDriver.Instance.Runner.MapMonth(app.CalendarDay) * EmpireRunner.DaysPerMonth;

        static void BeginWorkCheck(FlatWorldApp app, TownCivilizationDemo demo, EmpireWorld core, FlatScrollNavigator nav)
        {
            var state = FlatHarvestResources.Of(core.Map);
            CityGatheringSites.AdvanceWorld(core, EmpireDay(app));
            foreach (var city in core.Cities)
            {
                if (!city.Alive || demo.FindSiteForCity(city.Id) is not { Scale: > 0 }) continue;
                CityGatheringSites.CollectWorkers(city, EmpireDay(app), sampleWorkers);
                foreach (var job in sampleWorkers)
                {
                    if (job.Phase != WorkPhase.Outbound ||
                        job.Kind != CityWorkKind.Wood) continue;
                    var candidate = state.GatheringTrips[job.Id];
                    if (candidate.ReturnDay >= (core.Month+1)*EmpireRunner.DaysPerMonth-1) continue;
                    workCity = city; workerId = job.Id; kind = job.Kind; trip = candidate;
                    openingStock = Stock(state.CityStock(city.Id));
                    openingTrees = state.StandingWood[trip.SourceTile];
                    SetTravelDay(app, nav, trip.Started + .42 * (trip.WorkDay-trip.Started));
                    return;
                }
            }
            throw new InvalidOperationException("No dispatched hauling crew in the generated campaign");
        }

        static int Stock(HarvestStockpile pile) => kind switch
        {
            CityWorkKind.Wood => pile.Wood, CityWorkKind.Stone => pile.Stone,
            CityWorkKind.Gold => pile.Gold, _ => pile.Iron
        };
        static int Load(TownCargo cargo) => kind switch
        {
            CityWorkKind.Wood => cargo.Wood, CityWorkKind.Stone => cargo.Stone,
            CityWorkKind.Gold => cargo.Gold, _ => cargo.Iron
        };
        static void SetTravelDay(FlatWorldApp app, FlatScrollNavigator nav, double day)
        {
            app.World.Day += day - EmpireDay(app);
            CityGatheringSites.AdvanceWorld(workCity.World, EmpireDay(app));
            CityGatheringSites.CollectWorkers(workCity, EmpireDay(app), sampleWorkers);
            var job = sampleWorkers.FirstOrDefault(j => j.Id == workerId);
            nav.BeginTownView(job.Count > 0 ? new PlanetLocation(job.Longitude,job.Latitude) :
                new PlanetLocation(trip.HomeLon,trip.HomeLat), 1820f, app.CalendarDay);
        }

        static void MovePointer(FlatWorldApp app, Vector2 screen)
        {
            var panelRoot = Get<VisualElement>(app,"root");
            var size = panelRoot.contentRect.size;
            var at = panelRoot.LocalToWorld(new Vector2(screen.x * size.x / Screen.width,
                (1f - screen.y / Screen.height)*size.y));
            var hit = panelRoot.panel.Pick(at) ?? panelRoot;
            using var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = at });
            move.target = hit;
            hit.SendEvent(move);
        }

        static void CheckWorkPhase(string output, FlatWorldApp app, TownCivilizationDemo demo,
            EmpireWorld core, Camera camera, FlatScrollNavigator nav)
        {
            if (--waitFrames > 0) return;
            var state = FlatHarvestResources.Of(core.Map);
            var layer = Get<TownGatheringMapLayer>(demo, "gathering");
            var root = demo.transform.Find($"城外作业队/作业队 {workerId}");
            var ui = demo.BattleHud.Root;
            bool TipVisible() => ui.Q<Label>("outdoorWorkTooltip") is Label tip && tip.style.display == DisplayStyle.Flex;
            if (stage <= 52)
            {
                CityGatheringSites.CollectWorkers(workCity, EmpireDay(app), sampleWorkers);
                var job = sampleWorkers.Single(j => j.Id == workerId);
                if (!root || !root.gameObject.activeInHierarchy) throw new InvalidOperationException(
                    $"Crew {workerId} is invisible at {nav.PixelsPerTile:F0}px/tile; region={demo.RegionVisible}, drawn={layer.VisibleCount}");
                var screen3 = camera.WorldToScreenPoint(root.TransformPoint(new Vector3(0,.85f,0)));
                Vector2 screen = screen3;
                MovePointer(app, screen);
                if (hoverFrames++ < 3) return;
                hoverFrames = 0;
                Check(root.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.gameObject.activeInHierarchy)
                    && screen3.z > 0 && camera.pixelRect.Contains(screen), $"Rendered {kind} worker {workerId} at {job.Phase} ({nav.PixelsPerTile:F0} px/tile)");
                Check(TipVisible() && ui.Q<Label>("outdoorWorkTooltip").text.Contains(workCity.Name), "Pointer over the model shows the work tooltip");
                var now = new PlanetLocation(job.Longitude,job.Latitude);
                if (stage == 50)
                {
                    departed = now;
                    Check(job.Phase == WorkPhase.Outbound && job.Cargo.IsEmpty, "Crew leaves empty-handed");
                    SetTravelDay(app,nav,Math.Ceiling(trip.WorkDay)+.25);
                }
                else if (stage == 51)
                {
                    Check(job.Phase == WorkPhase.Working && TownRoadNetwork.Separation(now,departed)>1e-8 &&
                        TownRoadNetwork.Separation(now,new PlanetLocation(trip.SourceLon,trip.SourceLat))<1e-7,
                        "Same crew reaches and works at the surveyed source");
                    if (!CheckWorkerTree(output,app,camera,nav,trip,kind,root)) return;
                    if (!nav.TryTownSurface(new PlanetLocation(trip.SourceLon,trip.SourceLat),out var trunk,out _))
                        throw new InvalidOperationException("Could not place the working logger beside the tree");
                    var target=root.InverseTransformPoint(trunk);
                    Check(Math.Abs(target.x)<.25f && target.z>.65f && target.z<1.45f,
                        $"The worker faces the trunk at arm's reach ({target.z:F2} model metres ahead)");
                    CaptureComposite(app,camera,nav,Path.Combine(output,"04_outdoor_worker_source.png"));
                    SetTravelDay(app,nav,Math.Ceiling(trip.FetchDay)+.35*(trip.ReturnDay-Math.Ceiling(trip.FetchDay)));
                }
                else
                {
                    if (trip.SourceTile >= 0)
                    {
                        bool found=FlatPhysicalTrees.TryGet(core.Map,trip.SourceTile,trip.Target,out var tree);
                        Check(found && tree.IsStump && state.StandingWood[trip.SourceTile]==openingTrees-job.Cargo.Wood,
                            $"The felled source leaves stump {trip.SourceTile}/{trip.Target}, standing timber {openingTrees} to {state.StandingWood[trip.SourceTile]}");
                    }
                    delivered = Load(job.Cargo);
                    Check(job.Phase==WorkPhase.Returning && delivered>0 && Stock(state.CityStock(workCity.Id))==openingStock,
                        $"Same crew carries {delivered}; warehouse uncredited during return");
                    var bundle=root.Find(TownWorkArt.TimberLoad.ToString());
                    Check(bundle && bundle.gameObject.activeInHierarchy && bundle.GetComponentInChildren<Renderer>() is { enabled: true },
                        "The returning logger carries the visible bundle of logs");
                    if (!grassCamera)
                    {
                        CheckRoadsidePixels(output,app,camera);
                        CaptureComposite(app,camera,nav,Path.Combine(output,"05_outdoor_worker_return.png"));
                    }
                    if (!CheckGrassPixels(output,app,camera,nav)) return;
                    bool missed = false;
                    for (int y=1;y<6 && !missed;y++)
                    for (int x=1;x<6 && !missed;x++)
                    {
                        Vector2 empty = camera.ViewportToScreenPoint(new Vector3(x/6f,y/6f,0));
                        if (layer.TryHover(camera,empty,out _)) continue;
                        MovePointer(app,empty);
                        missed = true;
                    }
                    Check(missed, "Found an empty terrain point outside every worker");
                    SetTravelDay(app,nav,Math.Ceiling(trip.ReturnDay)+.1);
                }
            }
            else if (stage == 53)
            {
                if(grassHabitat==0)
                {
                    Check(!TipVisible(), "Moving the pointer away hides work text");
                    Check(Stock(state.CityStock(workCity.Id)) == openingStock + delivered &&
                        (!root || !root.gameObject.activeInHierarchy), "Arrival deposits the carried amount once and closes that journey");
                }
                if(!CheckGrassHabitats(output,app,demo,nav,camera)){waitFrames=7;return;}
                nav.GoGlobe(app.CalendarDay);
            }
            else
            {
                Check(layer.VisibleCount==0 && !TipVisible(), "Globe view releases workers and hides the tooltip");
            }
            stage++; waitFrames = stage==54 ? 45 : 5;
        }

        static void CheckRoadsidePixels(string output,FlatWorldApp app,Camera camera)
        {
            // Compare the built road and its cartographic mark independently in the same game frame.
            var rt=RenderTexture.GetTemporary(Width,Height,24,RenderTextureFormat.ARGB32);
            var previous=camera.targetTexture;
            var active=RenderTexture.active;
            var info=Get<FlatMapRenderer>(app,"map").InfoTexture;
            var saved=info.GetPixels32();
            var renderers=UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            var roads=renderers.Where(r=>r.enabled && r.sharedMaterial && r.sharedMaterial.shader.name=="ORBIS/FlatWorld/TownMapRoad").ToArray();
            var local=renderers.First(r=>r.enabled && r.sharedMaterial && r.sharedMaterial.shader.name=="ORBIS/FlatWorld/LocalSurface").sharedMaterial;
            var footprint=local.GetVector("_TownFootprint");
            var trees=Get<FlatTreePresenter>(app,"trees");
            try
            {
                camera.targetTexture=rt;
                Color32[] Shot(string name)
                {
                    camera.Render();
                    var frame=ReadBack(rt);
                    try
                    {
                        File.WriteAllBytes(Path.Combine(output,name),frame.EncodeToPNG());
                        return frame.GetPixels32();
                    }
                    finally {UnityEngine.Object.DestroyImmediate(frame);}
                }
                var normal=Shot("06a_roadside_game.png");
                trees.SuppressGrassForValidation=true;
                var fallback=Shot("06h_street_fallback.png");
                local.SetVector("_TownFootprint",Vector4.zero);
                var largeReeds=Shot("06d_regional_reeds_at_street_zoom.png");
                var humanScale=footprint;
                if(humanScale.w<=0)humanScale.w=(float)(app.World.Width/(2*Math.PI*SettlementGround.MetreInTiles));
                local.SetVector("_TownFootprint",humanScale);
                var stalks=Shot("06e_street_scale_reeds.png");
                local.SetVector("_TownFootprint",footprint);
                trees.SuppressGrassForValidation=false;
                int coarsePlants=0,wrongPlants=0;
                for(int i=0;i<normal.Length;i++)
                {
                    if(Difference(largeReeds[i],stalks[i])>14)coarsePlants++;
                    if(Difference(fallback[i],stalks[i])>14)wrongPlants++;
                }
                Check(coarsePlants>5000 && wrongPlants<coarsePlants*.05,
                    $"Roadside uses worker-scale plants: {wrongPlants} mismatches; regional reed control changes {coarsePlants} pixels");
                var withoutInk=(Color32[])saved.Clone();
                var regionalInk=(Color32[])saved.Clone();
                int projectedTiles=0;
                for(int i=0;i<withoutInk.Length;i++)
                    if(app.World.Buildings[i]==Structure.Road)
                    {
                        if(saved[i].b==FlatMapRenderer.ProjectedRoadCode) projectedTiles++;
                        withoutInk[i].b=0;
                        regionalInk[i].b=(byte)Structure.Road;
                    }
                Check(projectedTiles>0,$"Zoomed-in built roads publish physical road coverage on {projectedTiles} road tiles");
                info.SetPixels32(regionalInk);info.Apply(false,false);
                var roadSymbol=Shot("06f_regional_road_at_street_zoom.png");
                info.SetPixels32(withoutInk); info.Apply(false,false);
                var roadOnly=Shot("06b_roadside_without_map_marks.png");
                foreach(var road in roads)road.enabled=false;
                var ground=Shot("06c_roadside_without_roads.png");
                int blocks=0,strip=0,coarseRoad=0;
                for(int i=0;i<normal.Length;i++)
                {
                    if(Difference(normal[i],roadOnly[i])>18)blocks++;
                    if(Difference(roadOnly[i],ground[i])>18)strip++;
                    if(Difference(roadSymbol[i],roadOnly[i])>18)coarseRoad++;
                }
                Check(strip>1000 && blocks<strip*.1 && coarseRoad>strip,
                    $"Close terrain keeps the built road ({strip} pixels), residual regional road ink={blocks}, positive control={coarseRoad}");
            }
            finally
            {
                local.SetVector("_TownFootprint",footprint);
                trees.SuppressGrassForValidation=false;
                info.SetPixels32(saved);info.Apply(false,false);
                foreach(var road in roads)road.enabled=true;
                camera.targetTexture=previous;RenderTexture.active=active;RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
#endif
