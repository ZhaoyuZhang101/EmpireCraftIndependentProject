using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using EmpireCraft.Presentation;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    // View of the campaign's work trips. The collection/deposit clock runs whether or not this layer exists.
    internal sealed class TownGatheringMapLayer : IDisposable
    {
        sealed class Actor
        {
            public Transform Root;
            public HanTownVillager Person;
            public GameObject Load;
            public Bounds HitBounds;
            public GatheringWorkerView Job;
            public string City;
            public bool Visible;
            public float LastSeen;
            public PlanetLocation PreviousFooting;
            public double PreviousDay;
            public int PreviousFrame = -1;
            public float Heading;
            public Vector2 TreeSide, LastViewSide;
            public float StanceScale;
            public int StanceTerrain, StanceTiles;
        }

        readonly Transform root;
        readonly Dictionary<int, Actor> actors = new();
        readonly List<GatheringWorkerView> jobs = new();
        readonly List<TownSite> candidates = new();
        readonly List<int> expired = new();
        float refreshAt, previousRadius;
        double previousDay;
        PlanetLocation previousCenter;
        public int VisibleCount { get; private set; }

        public TownGatheringMapLayer(Transform parent) => root = TownDemoView.Child(parent, "城外作业队");

        public void Draw(EmpireWorld world, IReadOnlyList<TownSite> sites, FlatScrollNavigator nav, Camera camera,
            PlanetLocation center, float radius, float tileAngle, double calendarDay, bool advancing)
        {
            var runner = EmpireCoreDriver.Instance ? EmpireCoreDriver.Instance.Runner : null;
            double day = (runner?.World == world ? runner.MapMonth(calendarDay) : world.Month) * EmpireRunner.DaysPerMonth;
            float now = Time.unscaledTime;
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            if (now >= refreshAt || Math.Abs(day - previousDay) >= .5 || previousRadius == 0 ||
                radius > previousRadius * 1.25f || TownRoadNetwork.Separation(previousCenter, center) > radius * .25f)
            {
                candidates.Clear();
                foreach (var site in sites)
                {
                    if (site.City == null || site.Village || !site.City.Alive) continue;
                    jobs.Clear();
                    CityGatheringSites.CollectWorkers(site.City, day, jobs);
                    foreach (var job in jobs)
                    {
                        var location = new PlanetLocation(job.Longitude, job.Latitude);
                        if (TownRoadNetwork.Separation(center, location) > radius * 1.5 + tileAngle) continue;
                        candidates.Add(site);
                        break;
                    }
                }
                refreshAt = now + .5f; previousCenter = center; previousRadius = radius; previousDay = day;
            }

            foreach (var a in actors.Values) a.Visible = false;
            VisibleCount = 0;
            var rect = camera.pixelRect;
            foreach (var site in candidates)
            {
                jobs.Clear();
                CityGatheringSites.CollectWorkers(site.City, day, jobs);
                foreach (var job in jobs)
                {
                    var location = new PlanetLocation(job.Longitude, job.Latitude);
                    if (!nav.TryProjectLocationToScreen(location, out var screen) || !rect.Contains(screen)) continue;
                    if (!actors.TryGetValue(job.Id, out var actor))
                    {
                        actor = Create(site, job);
                        actors.Add(job.Id, actor);
                    }
                    float scale = Mathf.Clamp(tileAngle * 8f / Mathf.Max(1, nav.PixelsPerTile),
                        site.Scale, Mathf.Max(site.Scale * 2.1f, tileAngle * .095f));
                    scale = nav.StreetModelScale(scale,tileAngle);
                    if (!TownDemoView.Place(actor.Root, nav, location, scale)) continue;
                    var footing = job.Kind is CityWorkKind.Wood or CityWorkKind.Fruit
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
                    actor.Root.rotation *= Quaternion.Euler(0, actor.Heading, 0);
                    if (actor.Person)
                    {
                        var normal = PlanetCoordinateSystem.SurfaceNormal(location);
                        actor.Person.SetMapFooting(new Vector3((float)normal.X, (float)normal.Y, (float)normal.Z), Vector3.zero);
                        actor.Person.SetMotion(stride, advancing && job.Phase == WorkPhase.Working);
                    }
                    bool laden = !job.Cargo.IsEmpty && job.Phase == WorkPhase.Returning;
                    if (actor.Load.activeSelf != laden) actor.Load.SetActive(laden);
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
                        var p=TreeApproach(tangent,approach,side,scale,step*.5f);
                        double x=PlanetCoordinateSystem.MapU(p)*map.Width,y=PlanetCoordinateSystem.MapV(p)*map.Height;
                        int tile=FlatScrollMath.Tile(x,y,map.Width,map.Height);
                        clear=tile>=0 && world.TileCity[tile]==city.Id && (map.Buildings[tile]==Structure.None || map.Buildings[tile]==Structure.Road)
                            && SettlementGround.DryWorkPoint(map,tile,x,y);
                    }
                    if (clear) { actor.TreeSide=side;break; }
                }
            }
            if (actor.TreeSide==Vector2.zero) return location;
            var stance=TreeApproach(tangent,approach,actor.TreeSide,scale,(float)(distance/scale));
            if (!nav.TryTownSurface(stance,out var ground,out var rotation)) return location;
            actor.Root.SetPositionAndRotation(ground+rotation*(Vector3.up*(scale*.025f)),rotation);
            if (job.Phase==WorkPhase.Working)
                actor.Heading=Mathf.Atan2(-actor.TreeSide.x,-actor.TreeSide.y)*Mathf.Rad2Deg;
            return stance;
        }

        static PlanetLocation TreeApproach(PlanetTangentFrame frame,Vector2 approach,Vector2 side,float scale,float metres)
        {
            float turn=1-Mathf.SmoothStep(0,1,metres/3);
            float angle=(Mathf.Atan2(approach.y,approach.x)*Mathf.Rad2Deg+Vector2.SignedAngle(approach,side)*turn)*Mathf.Deg2Rad;
            double radius=scale*Math.Max(1.05f,metres);
            var direction=frame.East*Math.Cos(angle)+frame.North*Math.Sin(angle);
            return PlanetCoordinateSystem.FromWorld(frame.Up*Math.Cos(radius)+direction*Math.Sin(radius),default,1);
        }

        Actor Create(TownSite site, GatheringWorkerView job)
        {
            var a = new Actor { Root = TownDemoView.Child(root, $"作业队 {job.Id}"), City = site.Name };
            if (job.Kind == CityWorkKind.Fish)
            {
                var boat = TownArchitecture.WorkBoat(a.Root, site.ArchitectureFamily ?? site.Family);
                boat.transform.localRotation = Quaternion.Euler(0, -90f, 0);
                boat.transform.localScale = Vector3.one * .6f;
                a.HitBounds = new Bounds(new Vector3(0,.65f,0), new Vector3(2.2f,1.8f,5.0f));
            }
            else
            {
                a.Person = HanTownVillager.Create(a.Root, job.Id, site.Family, site.Key);
                var trade = job.Kind switch
                {
                    CityWorkKind.Grain or CityWorkKind.Fruit => TownProfession.Farmer,
                    CityWorkKind.Wood => TownProfession.Woodcutter,
                    CityWorkKind.Stone or CityWorkKind.Iron or CityWorkKind.Gold => TownProfession.Stonecutter,
                    _ => TownProfession.Commoner
                };
                a.Person.SetLife(trade, 0);
                a.HitBounds = new Bounds(new Vector3(0,.88f,0), new Vector3(.8f,1.76f,.8f));
            }
            a.Load = TownArchitecture.WorkArt(a.Root, job.Kind == CityWorkKind.Wood ? TownWorkArt.TimberLoad : TownWorkArt.BasketLoad);
            a.Load.SetActive(false);
            return a;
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
                CityWorkKind.Grain => "耕作", CityWorkKind.Fruit => "采果", CityWorkKind.Wood => "伐木",
                CityWorkKind.Hunt => "狩猎", CityWorkKind.Fish => "捕鱼", CityWorkKind.Stone => "采石",
                CityWorkKind.Gold => "采金", _ => "采铁"
            };
            string action = job.Phase switch
            {
                WorkPhase.Outbound => "前往作业点", WorkPhase.Working => "作业中",
                WorkPhase.Packing => job.Cargo.IsEmpty ? "收拾工具" : "备货装运",
                _ => job.Kind == CityWorkKind.Fish ? "载货返港" : job.Cargo.IsEmpty ? "空手回城" : "运货回城"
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
            VisibleCount = 0; previousRadius = 0;
        }

        public void Dispose() { if (root) UnityEngine.Object.Destroy(root.gameObject); }
    }

    public static partial class TownArchitecture
    {
        internal static GameObject WorkBoat(Transform parent, string family) =>
            Instance(parent, "渔船", CityModernModels.Facility(CityBuildingKind.FishingBoat, 1, 0, family));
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
