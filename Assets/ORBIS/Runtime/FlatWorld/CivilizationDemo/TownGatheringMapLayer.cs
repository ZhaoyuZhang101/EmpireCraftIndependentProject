using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;
using Unity.Profiling;

namespace Orbis.Flat
{
    // View of the campaign's work trips. The collection/deposit clock runs whether or not this layer exists.
    internal sealed class TownGatheringMapLayer : IDisposable
    {
        static readonly ProfilerMarker gatherSites=new("ORBIS.Gathering.Candidates");
        static readonly ProfilerMarker gatherWorkers=new("ORBIS.Gathering.Workers");
        static readonly ProfilerMarker gatherActor=new("ORBIS.Gathering.Create");
        static readonly ProfilerMarker gatherPerson=new("ORBIS.Gathering.Person");
        static readonly ProfilerMarker gatherLoad=new("ORBIS.Gathering.Cargo");
        static readonly ProfilerMarker gatherAppearance=new("ORBIS.Gathering.Appearance");
        static readonly ProfilerMarker gatherMotion=new("ORBIS.Gathering.Motion");

        internal sealed class Actor
        {
            public Transform Root, Hull, Wake;
            public Renderer Foam;
            public MaterialPropertyBlock Ripples;
            public TownCrowdResident Representative;
            public Mesh HullMesh, LoadMesh;
            public Vector3 DeckAt, LoadAt, LoadScale=Vector3.one;
            public Quaternion Roll=Quaternion.identity, DeckRotation=Quaternion.identity;
            public float Heave, Clock, Walk;
            public bool Loading, InStreet;
            public Vector2 ScreenFoot, ScreenHead;
            public float HoverRadius;
            public LabourCycle Cycle;
            public TownSite Origin;
            public bool AtSea => Hull!=null;
            public void SetStreet(bool street)
            {
                if(InStreet==street)return;
                InStreet=street;
                if(Hull)Hull.gameObject.SetActive(!street);
                else Person.gameObject.SetActive(!street);
            }
            public void SetCourse(float time)
            {
                if(!Hull)return;
                float activity=Cycle==LabourCycle.Row?1.3f:.95f;
                Heave=(.054f*Mathf.Sin(time*2.7f)+.017f*Mathf.Sin(time*3.61f))*activity;
                Roll=Quaternion.Euler(1.19f*Mathf.Sin(time*2.49f),0,3.04f*Mathf.Cos(time*1.83f)*activity);
                Hull.SetLocalPositionAndRotation(new Vector3(0,Heave,0),Roll);
                DeckRotation=Quaternion.Euler(0,Cycle==LabourCycle.Net?77f:5f,0);
                DeckAt=new Vector3(Cycle==LabourCycle.Net?.277f:.052f,TownArchitecture.FishingDeck,.672f);
                Person.transform.SetLocalPositionAndRotation(DeckAt,DeckRotation);
            }
            public HanTownVillager Person;
            public GameObject Load;
            public Bounds HitBounds;
            public GatheringWorkerView Job;
            public string City;
            public bool Visible;
            public float LastSeen;
            public PlanetLocation PreviousFooting;
            public double PreviousDay;
            public int PreviousFrame = -1, OnStreetFrame=-1;
            public float Heading;
            public Vector2 TreeSide, LastViewSide;
            public float StanceScale;
            public int StanceTerrain, StanceTiles;
        }

        readonly Transform root;
        Material wakeMaterial;
        int waterFrame=-1;
        static readonly int waterRadial=Shader.PropertyToID("_WaterRadial");
        static readonly int foamTime=Shader.PropertyToID("_WaveTime");

        // Project the existing SW3 crest into the water pass, underneath the
        // street depth composite. The boat is the only owner of its wake.
        void UpdateWater(Actor a,FlatScrollNavigator nav,PlanetLocation loc)
        {
            bool rowing=a.Cycle==LabourCycle.Row;
            if(!a.Wake)
            {
                if(!wakeMaterial)
                {
                    var shader=Resources.Load<Shader>("ORBIS/CivilizationDemo/BattleWater");
                    if(!shader || !shader.isSupported)return;
                    wakeMaterial=new Material(shader){name="SW3 · 渔舟水迹",hideFlags=HideFlags.DontSave};
                    OrbisAssetVisuals.BindWater(wakeMaterial);
                }
                a.Wake=TownDemoView.Child(a.Root,"船尾水迹");
                a.Wake.gameObject.AddComponent<MeshFilter>().sharedMesh=EeBattlefieldModels.WakeMesh;
                a.Foam=a.Wake.gameObject.AddComponent<MeshRenderer>();
                a.Foam.sharedMaterial=wakeMaterial;
                a.Foam.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                a.Foam.receiveShadows=false;
                a.Ripples=new MaterialPropertyBlock();
            }
            if(waterFrame!=Time.frameCount)
            {
                waterFrame=Time.frameCount;
                TownArchitecture.ApplyMapLighting(wakeMaterial,nav.SurfaceMaterial);
            }
            var up=PlanetCoordinateSystem.SurfaceNormal(loc);
            a.Ripples.SetVector(waterRadial,new Vector4((float)up.X,(float)up.Y,(float)up.Z,0));
            a.Ripples.SetFloat(foamTime,a.Clock);
            a.Foam.SetPropertyBlock(a.Ripples);
            float pull=Mathf.Sin(2*Mathf.PI*a.Clock/LabourPose.Period(a.Cycle));
            a.Wake.localPosition=new Vector3(0,.048f,rowing?.98f:.3f);
            a.Wake.localScale=rowing?new Vector3(1.93f,1,1.56f+.144f*pull):new Vector3(1.34f,1,.77f+.053f*pull);
        }
        readonly Dictionary<int, Actor> actors = new();
        readonly Dictionary<int,TownSite> fishingVillages=new();
        readonly List<GatheringWorkerView> jobs = new();
        readonly List<(TownSite site,int era)> candidates = new();
        readonly List<int> expired = new();
        internal readonly List<Actor> VisibleActors = new();
        internal void EndFrame(LivingCitySurface streets)
        {
            foreach(var actor in VisibleActors)
            {
                bool overlaid=streets!=null && streets.Visible && actor.OnStreetFrame==Time.frameCount;
                actor.SetStreet(overlaid);
                bool drawLoad=actor.Loading && !overlaid;
                if(actor.Load && actor.Load.activeSelf!=drawLoad)actor.Load.SetActive(drawLoad);
            }
        }
        float refreshAt, previousRadius;
        double previousDay;
        PlanetLocation previousCenter;
        public int VisibleCount { get; private set; }
        internal LivingCitySurface Streets;
        internal double Day {get;private set;}
        int previousStreet=int.MinValue,previousPreview=-1;

        // The parent city owns the work shift and its technology. Rural sites
        // deliberately have smaller footprints even in an industrial country.
        void AddCandidate(TownSite site)=>candidates.Add((site,Math.Max(CityViewBuilder.EraOf(site),CityMapLayer.PreviewEra)));

        public TownGatheringMapLayer(Transform parent)
        {
            root=TownDemoView.Child(parent,"城外作业队");
            LabourPose.Stage();
        }

        public void Draw(EmpireWorld world, IReadOnlyList<TownSite> sites, FlatScrollNavigator nav, Camera camera,
            PlanetLocation center, float radius, float tileAngle, double calendarDay, bool advancing)
        {
            var runner = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.Runner : null;
            double day = (runner?.World == world ? runner.MapMonth(calendarDay) : world.Month) * EmpireRunner.DaysPerMonth;
            Day=day;
            float now = Time.unscaledTime;
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            int street=Streets?.Visible==true?Streets.Site.Key:int.MinValue;
            if (previousStreet!=street || previousPreview!=CityMapLayer.PreviewEra ||
                now >= refreshAt || Math.Abs(day - previousDay) >= .5 || previousRadius == 0 ||
                radius > previousRadius * 1.25f || TownRoadNetwork.Separation(previousCenter, center) > radius * .25f)
            {
                using var survey=gatherSites.Auto();
                candidates.Clear();
                fishingVillages.Clear();
                foreach (var site in sites)
                {
                    if(site.Rural?.fishing_boat?.HasBoat==true)fishingVillages[site.Rural.id]=site;
                    if (site.City == null || site.Village || !site.City.Alive) continue;
                    if(street==site.Key){AddCandidate(site);continue;}
                    jobs.Clear();
                    CityGatheringSites.CollectWorkers(site.City, day, jobs);
                    foreach (var job in jobs)
                    {
                        var location = new PlanetLocation(job.Longitude, job.Latitude);
                        if (TownRoadNetwork.Separation(center, location) > radius * 1.5 + tileAngle) continue;
                        AddCandidate(site);
                        break;
                    }
                }
                previousStreet=street;
                previousPreview=CityMapLayer.PreviewEra;
                refreshAt = now + .5f; previousCenter = center; previousRadius = radius; previousDay = day;
            }

            VisibleActors.Clear();
            foreach (var a in actors.Values) a.Visible = false;
            VisibleCount = 0;
            var rect = camera.pixelRect;
            foreach (var (site,era) in candidates)
            {
                jobs.Clear();
                using(gatherWorkers.Auto())CityGatheringSites.CollectWorkers(site.City, day, jobs);
                foreach (var record in jobs)
                {
                    var job=record;
                    float heading=0;
                    bool local=street==site.Key && Streets.GroundTrip(site,ref job,day,out heading);
                    var location = new PlanetLocation(job.Longitude, job.Latitude);
                    // Cartographic pins are lifted above the map. At street scale
                    // that bias can put the pin outside the view with the person
                    // at its centre. Cull on the actual feet and reuse the pose.
                    bool streetBody=local && Streets.Frame.PixelsPerMetre>=2.8f;
                    if(streetBody && !Streets.Frame.Visible(Streets.TreeRoot(location),2.2f))continue;
                    float margin=Mathf.Max(8f,nav.PixelsPerTile*nav.GroundMetre*(job.Kind==CityWorkKind.Fish?3.75f:2.2f));
                    if(!nav.TryTownSurface(location,streetBody?null:camera,rect,margin,out var ground,out var rotation))continue;
                    var source=job.Kind==CityWorkKind.Fish && job.Target>0 &&
                        fishingVillages.TryGetValue(job.Target,out var village)?village:site;
                    if (!actors.TryGetValue(job.Id, out var actor) || actor.Origin.Key!=source.Key || actor.Job.Kind!=job.Kind)
                    {
                        if(actor!=null) UnityEngine.Object.Destroy(actor.Root.gameObject);
                        actor = Create(source, job);
                        actors[job.Id]=actor;
                    }
                    using(gatherAppearance.Auto())actor.Person.SetFieldEra(actor.Representative,era);
                    float scale = Mathf.Clamp(tileAngle * 8f / Mathf.Max(1, nav.PixelsPerTile),
                        source.Scale, Mathf.Max(source.Scale * 2.1f, tileAngle * .095f));
                    scale = nav.StreetModelScale(scale,tileAngle);
                    TownDemoView.PlaceAtSurface(actor.Root,ground,rotation,scale);
                    var footing = !local && job.Kind is (CityWorkKind.Wood or CityWorkKind.Fruit)
                        ? PlaceAtTree(world,site.City,nav,camera,actor,job,location,scale) : location;
                    bool travelling = job.Phase == WorkPhase.Outbound || job.Phase == WorkPhase.Returning;
                    float stride = 0;
                    if (travelling)
                    {
                        bool continuous = actor.PreviousFrame == Time.frameCount - 1 && actor.Job.Phase == job.Phase;
                        var facing = job.Phase == WorkPhase.Returning
                            ? new PlanetLocation(job.HomeLongitude, job.HomeLatitude) : new PlanetLocation(job.SourceLongitude, job.SourceLatitude);
                        var from = continuous ? actor.PreviousFooting : footing;
                        var to = continuous ? footing : facing;
                        double east = PlanetCoordinateSystem.NearestOffset(to.Longitude - from.Longitude, 2*Math.PI) * Math.Cos((to.Latitude + from.Latitude)*.5);
                        double north = to.Latitude - from.Latitude;
                        double distance = Math.Sqrt(east*east + north*north);
                        if (distance > 1e-12) actor.Heading = (float)(Math.Atan2(east,north)*Mathf.Rad2Deg);
                        if (advancing && continuous && day > actor.PreviousDay && Time.unscaledDeltaTime > 0)
                        {
                            double normalStep = scale * Time.unscaledDeltaTime * CityGatheringSites.WalkingMetresPerSecond;
                            // Small numerical variations should not upload a new animation speed every frame.
                            stride = Mathf.Round(Mathf.Clamp((float)(distance / normalStep), 0, 2) * 16f) / 16f;
                        }
                    }
                    if(local)actor.Heading=heading;
                    bool moving=advancing && day>actor.PreviousDay && actor.PreviousFrame==Time.frameCount-1;
                    if(moving) actor.Clock+=Mathf.Min(.1f,Time.unscaledDeltaTime);
                    actor.Cycle=TradeAt(job);
                    actor.Walk=stride;
                    if(actor.AtSea)
                    {
                        actor.SetCourse(actor.Clock+job.Id*.093f);
                        UpdateWater(actor,nav,footing);
                    }
                    actor.Root.rotation *= Quaternion.Euler(0, actor.Heading, 0);
                    if (actor.Person)
                    {
                        using var pose=gatherMotion.Auto();
                        var normal = PlanetCoordinateSystem.SurfaceNormal(location);
                        actor.Person.SetMapFooting(new Vector3((float)normal.X, (float)normal.Y, (float)normal.Z), Vector3.zero);
                        if(actor.Cycle==LabourCycle.None)actor.Person.SetMotion(stride,false);
                        else actor.Person.SetLabour(actor.Cycle,actor.Clock);
                    }
                    actor.Loading=!job.Cargo.IsEmpty && job.Phase==WorkPhase.Returning;
                    if(actor.Loading && !actor.LoadMesh)AttachLoad(actor,job.Kind);
                    VisibleActors.Add(actor);
                    actor.Job = job; actor.Visible = true; actor.LastSeen = now;
                    actor.PreviousFooting = footing; actor.PreviousDay = day; actor.PreviousFrame = Time.frameCount;
                    VisibleCount++;
                }
            }
            expired.Clear();
            foreach (var pair in actors)
            {
                if (pair.Value.Visible) continue;
                if (pair.Value.Root.gameObject.activeSelf) pair.Value.Root.gameObject.SetActive(false);
                if (now - pair.Value.LastSeen > 3f) expired.Add(pair.Key);
            }
            foreach (int id in expired) { UnityEngine.Object.Destroy(actors[id].Root.gameObject); actors.Remove(id); }
        }

        // In the last three metres, walk around the trunk to a dry work face. The
        // inward-facing worker keeps the same arm's reach and can be seen under the crown.
        static PlanetLocation PlaceAtTree(EmpireWorld world,City city,FlatScrollNavigator nav,Camera camera,Actor actor,
            GatheringWorkerView job,PlanetLocation location,float scale)
        {
            var trunk=new PlanetLocation(job.SourceLongitude,job.SourceLatitude);
            double distance=TownRoadNetwork.Separation(location,trunk);
            if (distance>=3*scale || !nav.TryTownSurface(trunk,out var at,out var orientation)) return location;
            float reach=1.05f;
            if (FlatPhysicalTrees.TryGet(world.Map,job.SourceTile,job.Target,out var tree))
                reach=Mathf.Clamp(tree.HeightMetres*FlatTreePresenter.StreetRootRatio(tree.Species,tree.IsStump)+.36f,reach,2.5f);
            var tangent=PlanetCoordinateSystem.LocalFrame(trunk,default,1);
            var from=distance>1e-9 ? location : new PlanetLocation(job.HomeLongitude,job.HomeLatitude);
            var local=tangent.DirectionToLocal(PlanetCoordinateSystem.SurfaceNormal(from));
            var approach=new Vector2((float)local.X,(float)local.Y).normalized;
            if (approach.sqrMagnitude<.5f) approach=Vector2.down;
            var towardViewer=Quaternion.Inverse(orientation)*(camera.orthographic ? -camera.transform.forward : camera.transform.position-at);
            var preferred=new Vector2(towardViewer.x,towardViewer.z).normalized;
            if (preferred.sqrMagnitude<.5f) preferred=approach;
            var map=world.Map;
            if (actor.StanceScale!=scale || actor.Job.SourceLongitude!=job.SourceLongitude || actor.Job.SourceLatitude!=job.SourceLatitude ||
                actor.StanceTerrain!=map.EffectiveTerrainRevision || actor.StanceTiles!=map.TileRevision ||
                Vector2.Dot(actor.LastViewSide,preferred)<.92f)
            {
                actor.StanceScale=scale;
                actor.StanceTerrain=map.EffectiveTerrainRevision;
                actor.StanceTiles=map.TileRevision;
                actor.LastViewSide=preferred;
                actor.TreeSide=Vector2.zero;
                for (int k=0;k<8;k++)
                {
                    // Prefer a visible side, testing the nearest alternative on either hand.
                    float yaw=((k+1)/2)*(k%2==0 ? -45f : 45f)*Mathf.Deg2Rad;
                    var side=new Vector2(preferred.x*Mathf.Cos(yaw)-preferred.y*Mathf.Sin(yaw),
                        preferred.y*Mathf.Cos(yaw)+preferred.x*Mathf.Sin(yaw));
                    bool clear=true;
                    for (int step=0;step<=6 && clear;step++)
                    {
                        var p=TreeApproach(tangent,approach,side,scale,step*.5f,reach);
                        double x=PlanetCoordinateSystem.MapU(p)*map.Width,y=PlanetCoordinateSystem.MapV(p)*map.Height;
                        int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                        clear=tile>=0 && world.TileCity[tile]==city.Id && (map.Buildings[tile]==Structure.None || map.Buildings[tile]==Structure.Road)
                            && SettlementGround.DryWorkPoint(map,tile,x,y);
                    }
                    if (clear) { actor.TreeSide=side;break; }
                }
            }
            if (actor.TreeSide==Vector2.zero) return location;
            var stance=TreeApproach(tangent,approach,actor.TreeSide,scale,(float)(distance/scale),reach);
            if (!nav.TryTownSurface(stance,out var ground,out var rotation)) return location;
            actor.Root.SetPositionAndRotation(ground+rotation*(Vector3.up*(scale*.025f)),rotation);
            if (job.Phase==WorkPhase.Working)
                actor.Heading=Mathf.Atan2(-actor.TreeSide.x,-actor.TreeSide.y)*Mathf.Rad2Deg;
            return stance;
        }

        static PlanetLocation TreeApproach(PlanetTangentFrame frame,Vector2 approach,Vector2 side,float scale,float metres,float reach)
        {
            float turn=1-Mathf.SmoothStep(0,1,metres/3);
            float angle=(Mathf.Atan2(approach.y,approach.x)*Mathf.Rad2Deg+Vector2.SignedAngle(approach,side)*turn)*Mathf.Deg2Rad;
            double radius=scale*Math.Max(reach,metres);
            var direction=frame.East*Math.Cos(angle)+frame.North*Math.Sin(angle);
            return PlanetCoordinateSystem.FromWorld(frame.Up*Math.Cos(radius)+direction*Math.Sin(radius),default,1);
        }

        internal static LabourCycle TradeAt(GatheringWorkerView job)
        {
            if(job.Kind==CityWorkKind.Fish)
                return job.Phase==WorkPhase.Working?LabourCycle.Net:LabourCycle.Row;
            if(job.Phase==WorkPhase.Packing)return job.Cargo.IsEmpty?LabourCycle.Sort:LabourCycle.Hoist;
            if(job.Phase!=WorkPhase.Working)return LabourCycle.None;
            return job.Kind switch
            {
                CityWorkKind.Grain when job.Harvesting=>LabourCycle.Reap,
                CityWorkKind.Grain=>job.WorkFraction<.44?LabourCycle.Till:LabourCycle.Sow,
                CityWorkKind.Fruit=>LabourCycle.Pick,
                CityWorkKind.Wood=>LabourCycle.Fell,
                CityWorkKind.Hunt=>LabourCycle.Track,
                CityWorkKind.Gold=>job.WorkFraction<.48?LabourCycle.Quarry:LabourCycle.Pan,
                _=>LabourCycle.Quarry
            };
        }

        Actor Create(TownSite site, GatheringWorkerView job)
        {
            using var actor=gatherActor.Auto();
            var a = new Actor { Root = TownDemoView.Child(root, $"作业队 {job.Id}"), City = site.Name, Origin=site, Job=job, Clock=job.Id%47*.237f };
            var trade = job.Kind switch
            {
                CityWorkKind.Grain or CityWorkKind.Fruit => TownProfession.Farmer,
                CityWorkKind.Wood => TownProfession.Woodcutter,
                CityWorkKind.Fish => TownProfession.Fisher,
                CityWorkKind.Stone or CityWorkKind.Iron or CityWorkKind.Gold => TownProfession.Stonecutter,
                _ => TownProfession.Commoner
            };
            if (job.Kind == CityWorkKind.Fish)
            {
                string family=site.ArchitectureFamily??site.Family;
                a.Hull = TownArchitecture.WorkBoat(a.Root,family).transform;
                a.HullMesh=TownArchitecture.FishingHull(family);
                a.HitBounds = new Bounds(new Vector3(0,.94f,0), new Vector3(2.18f,2.48f,5.12f));
                a.LoadAt=new Vector3(0,.29f,-1.183f);
            }
            else
            {
                a.HitBounds = new Bounds(new Vector3(0,.88f,0), new Vector3(.84f,1.81f,.89f));
                a.LoadAt=new Vector3(0,.74f,-.324f);
                a.LoadScale=Vector3.one*.65f;
            }
            Transform parent=a.Hull?a.Hull:a.Root;
            var id=new TownResidentIdentity(site.Key,job.Id);
            a.Representative=new TownCrowdResident(site.Name,unchecked((uint)id.Subject*2654435761u),trade,id.Female,handsFree:true);
            using(gatherPerson.Auto())a.Person=HanTownVillager.CreateFieldMember(parent,site.Family,a.Representative);
            // The timber fixture is addressable from the outbound leg.
            // Its mesh and renderer are needed only when wood is aboard.
            if(job.Kind==CityWorkKind.Wood)
            {
                a.LoadAt=Vector3.zero; a.LoadScale=Vector3.one;
                a.Load=TownDemoView.Child(a.Root,nameof(TownWorkArt.TimberLoad)).gameObject;
                a.Load.SetActive(false);
            }
            return a;
        }

        static void AttachLoad(Actor a,CityWorkKind kind)
        {
            using var load=gatherLoad.Auto();
            if(kind==CityWorkKind.Wood)
            {
                a.LoadMesh=TownArchitecture.WorkMesh(TownWorkArt.TimberLoad);
                TownArchitecture.AttachModel(a.Load,a.LoadMesh);
            }
            else
            {
                a.LoadMesh=TownArchitecture.Carrier(kind switch
                {
                    CityWorkKind.Fruit=>FreightPart.Fruit, CityWorkKind.Grain=>FreightPart.Grain,
                    CityWorkKind.Fish=>FreightPart.Fish, CityWorkKind.Hunt=>FreightPart.Leather,
                    CityWorkKind.Stone=>FreightPart.Stone, CityWorkKind.Gold=>FreightPart.Gold,
                    CityWorkKind.Iron=>FreightPart.Iron, _=>FreightPart.Ore
                });
                a.Load=TownArchitecture.PackedGoods(a.Hull?a.Hull:a.Root,a.LoadMesh);
                a.Load.transform.localPosition=a.LoadAt;
                a.Load.transform.localScale=a.LoadScale;
            }
            a.Load.SetActive(false);
        }

        internal bool HasWorkNear(PlanetLocation point, float radius)
        {
            foreach (var actor in actors.Values)
            {
                if (!actor.Visible || !actor.Root.gameObject.activeInHierarchy) continue;
                var job = actor.Job;
                if (TownRoadNetwork.Separation(point, new PlanetLocation(job.Longitude,job.Latitude)) <= radius ||
                    TownRoadNetwork.Separation(point, new PlanetLocation(job.SourceLongitude,job.SourceLatitude)) <= radius) return true;
            }
            return false;
        }

        internal bool TryHover(Camera camera, Vector2 screen, out string caption)
        {
            caption = null;
            if (VisibleCount == 0 || !camera.pixelRect.Contains(screen)) return false;
            Ray ray = camera.ScreenPointToRay(screen);
            Actor nearest = null;
            float best = float.MaxValue;
            foreach (var a in actors.Values)
            {
                if (!a.Visible || !a.Root.gameObject.activeInHierarchy) continue;
                if(a.InStreet)
                {
                    var axis=a.ScreenHead-a.ScreenFoot;
                    float t=Mathf.Clamp01(Vector2.Dot(screen-a.ScreenFoot,axis)/Mathf.Max(.001f,axis.sqrMagnitude));
                    float error=(screen-a.ScreenFoot-axis*t).sqrMagnitude;
                    if(error<a.HoverRadius*a.HoverRadius && error<best){nearest=a;best=error;}
                    continue;
                }
                var local = a.Root.worldToLocalMatrix;
                var localRay = new Ray(local.MultiplyPoint3x4(ray.origin), local.MultiplyVector(ray.direction));
                if (!a.HitBounds.IntersectRay(localRay, out float hit)) continue;
                float distance = (a.Root.TransformPoint(localRay.GetPoint(hit)) - ray.origin).sqrMagnitude;
                if (distance < best) { best = distance; nearest = a; }
            }
            if (nearest == null) return false;
            var job = nearest.Job;
            string work = job.Kind switch
            {
                CityWorkKind.Grain => job.Harvesting ? "收割" : nearest.Cycle==LabourCycle.Till ? "翻土" : "播种", CityWorkKind.Fruit => "采果", CityWorkKind.Wood => "伐木",
                CityWorkKind.Hunt => "狩猎", CityWorkKind.Fish => "捕鱼", CityWorkKind.Stone => "采石",
                CityWorkKind.Gold => "采金", _ => "采铁"
            };
            string action = job.Phase switch
            {
                WorkPhase.Outbound => "前往作业点", WorkPhase.Working => "作业中",
                WorkPhase.Packing => job.Cargo.IsEmpty ? "收拾工具" : "备货装运",
                _ => job.Kind == CityWorkKind.Fish ? (job.Cargo.IsEmpty?"空船返港":"载货返港") : job.Cargo.IsEmpty ? "空手回城" : "运货回城"
            };
            caption = $"{nearest.City} · {work}（{job.Count}人）\n{action}";
            var cargo = job.Cargo;
            int amount = cargo.Grain + cargo.Fruit + cargo.Wood + cargo.Meat + cargo.Pelts + cargo.Fish + cargo.Stone + cargo.Iron + cargo.Gold;
            if (amount > 0) caption += $" · 携带 {amount} 份";
            return true;
        }

        public void Hide()
        {
            if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            VisibleActors.Clear(); VisibleCount = 0; previousRadius = 0;
        }

        public void Dispose()
        {
            if (root) UnityEngine.Object.Destroy(root.gameObject);
            if (wakeMaterial) UnityEngine.Object.Destroy(wakeMaterial);
            VisibleActors.Clear();
            actors.Clear();
        }
    }

    public static partial class TownArchitecture
    {
        internal static GameObject WorkBoat(Transform parent, string family) =>
            Instance(parent, "渔船", FishingHull(family));

        internal static GameObject PackedGoods(Transform parent,Mesh mesh) => Instance(parent,"在途货物",mesh);
    }

    internal sealed partial class TownDemoHud
    {
        Label workTip;
        internal void ShowGatheringTip(Vector2 screen, string caption)
        {
            if (caption == null || Root.panel == null)
            {
                if (workTip != null && workTip.style.display != DisplayStyle.None) workTip.style.display = DisplayStyle.None;
                return;
            }
            if (workTip == null)
            {
                workTip = new Label { name = "outdoorWorkTooltip", pickingMode = PickingMode.Ignore };
                workTip.AddToClassList("town-work-tip");
                Root.Add(workTip);
            }
            workTip.style.display = DisplayStyle.Flex;
            if (workTip.text != caption) workTip.text = caption;
            Vector2 at = Local(screen);
            workTip.style.left = Mathf.Clamp(at.x + 12, 2, Mathf.Max(2, Root.layout.width - 186));
            workTip.style.top = Mathf.Clamp(at.y + 12, 2, Mathf.Max(2, Root.layout.height - (float.IsNaN(workTip.layout.height) ? 112f : Mathf.Max(48f,workTip.layout.height+4))));
        }
    }
}
