using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // A settlement has one geographic layout. Each building and resident stands on
    // the sampled terrain triangle even while the chart moves under the camera.
    internal sealed partial class TownDemoView
    {
        sealed class Plot
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector3 Radial;
            public int HouseVariant;
            public TownBuildingShadows.Caster BuildingShadow, ScaffoldShadow;
            public GameObject Regional, Compact, Detailed, Scaffold;
            public float LastProgress = -1, LastBlend = -1, LastScale = -1;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        public readonly TownSettlement Town;
        public TownSite Site { get; private set; }
        public readonly Transform Root;
        public HanTownVillager[] Actors { get; private set; }
        public bool InDetail { get; private set; }
        readonly Plot[] plots;
        readonly Plot academyPlot;
        TownArchitecture.AcademyStyle academyStyle;
        int academyLevel;
        readonly float tilesPerMetre;
        readonly TownMapRoad[] streets;
        readonly TownFortificationView fortifications;
        TownBuildingShadows.Caster[] residentShadows;
        Transform people;
        TownWorksiteView worksite;
        Matrix4x4 lastFrame;
        FlatScrollNavigator lastChart;

        // Surveyed plot half-sizes, street half-length, and south street length, in settlement metres.
        internal static Vector4 GroundLayout(bool village, byte plan = 0)
        {
            var extent = EmpireCraft.Core.SettlementGround.PlotHalfExtents(village);
            return new Vector4((float)extent.East, (float)extent.North, plan == 0 ? (village ? 8f : 12f) : 0f,
                plan == 0 ? (village ? 6.5f : 8.4f) : 0f);
        }

        public TownDemoView(Transform parent, TownSite site, TownSettlement state, WorldData world)
        {
            Town = state;
            Site = site;
            Root = Child(parent, site.Name);
            fortifications = new TownFortificationView(Root, Town, Site);
            float angle = Mathf.PI * 2 / world.Width;
            tilesPerMetre = site.Scale / angle;
            var plan = state.Streets;
            streets = new TownMapRoad[plan.Length];
            for (int i = 0; i < plan.Length; i++)
            {
                var street = plan[i];
                streets[i] = new TownMapRoad(Root, world, System.Array.ConvertAll(street.Points, site.Offset),
                    angle, street.HalfWidth * tilesPerMetre);
                streets[i].SetDistrict(street.Use);
            }
            plots = new Plot[state.Lots.Length];
            int nextCottage = 0;
            for (int i = 0; i < plots.Length; i++)
            {
                var lot = state.Lots[i];
                var holder = Child(Root, lot.Name);
                var location = site.Offset(lot.Position);
                var up = PlanetCoordinateSystem.SurfaceNormal(location);
                plots[i] = new Plot { Root = holder, Location = location, Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z),
                    HouseVariant = lot.Kind == TownBuildingKind.Cottage ? TownArchitecture.HouseVariant(site.Key, nextCottage++) : 0 };
            }
            if (!site.Village)
            {
                var acadHolder = Child(Root, "文明学院");
                var acadLoc = site.Offset(new Vector2(5.4f, 10.6f));
                var acadUp = PlanetCoordinateSystem.SurfaceNormal(acadLoc);
                academyPlot = new Plot { Root = acadHolder, Location = acadLoc, Radial = new Vector3((float)acadUp.X, (float)acadUp.Y, (float)acadUp.Z) };
                acadHolder.gameObject.SetActive(false);
            }
        }

        public bool Rebind(TownSite next)
        {
            if (!SameGround(Site, next) || Site.ArchitectureFamily != next.ArchitectureFamily || Site.Family != next.Family) return false;
            Site = next; Root.name = next.Name;
            fortifications.Rebind(next);
            return true;
        }

        internal static bool SameGround(TownSite a, TownSite b) => a.Tile == b.Tile && a.Village == b.Village &&
            a.Scale == b.Scale && a.Location.Longitude == b.Location.Longitude && a.Location.Latitude == b.Location.Latitude;

        internal static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            if (parent) t.gameObject.layer = parent.gameObject.layer;
            return t;
        }

        internal static bool Place(Transform root, FlatScrollNavigator nav, PlanetLocation loc, float scale)
        {
            if (!nav.TryTownSurface(loc, out var ground, out var orientation))
            {
                if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
                return false;
            }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            root.SetPositionAndRotation(ground + orientation * (Vector3.up * (scale * .025f)), orientation);
            root.localScale = Vector3.one * scale;
            return true;
        }

        void CreateResidents()
        {
            people = Child(Root, "居民");
            Actors = new HanTownVillager[Town.People.Length];
            residentShadows = new TownBuildingShadows.Caster[Actors.Length];
            for (int i = 0; i < Actors.Length; i++)
            {
                Actors[i] = HanTownVillager.Create(people, Town.People[i].Index, Site.Family, Site.Key);
                Actors[i].gameObject.name = Town.People[i].Name;
            }
        }

        internal void ReleaseResidents()
        {
            InDetail = false;
            ReleaseCombat();
            ReleaseWallOpponents();
            ReleaseBreachOpponents();
            EndVolley();
            volleyCue.Reset(); observedResident = null;
            if (people)
            {
                foreach (var actor in Actors) actor.ClearWallPose();
                people.gameObject.SetActive(false);
                Object.Destroy(people.gameObject);
            }
            people = null; Actors = null; residentShadows = null;
            worksite?.Dispose(); worksite = null;
        }

        public void Refresh(FlatScrollNavigator nav, bool detailed, bool running, TownBuildingShadows shadows, Camera camera, float tickRemainder)
        {
            if (Actors != null && (!detailed || Actors.Length != Town.People.Length)) ReleaseResidents();
            InDetail = detailed;
            // The district advances A* at 20 Hz. Its fractional clock keeps HanRT's 60 Hz
            // poses and the cannon flight in phase between district updates, including pause.
            combatClock = detailed && Town.WallContactActive ? Town.WallContactSeconds + tickRemainder : 0;
            int awaitingImpact = detailed ? PrepareVolley(running) : -1;
            fortifications.Refresh(nav, detailed, shadows, awaitingImpact);
            foreach (var street in streets) street.Refresh(nav);
            if (detailed && Actors == null) CreateResidents();
            if (people && people.gameObject.activeSelf != detailed) people.gameObject.SetActive(detailed);
            float pixelsPerMetre = nav.PixelsPerTile * tilesPerMetre;
            float compactBlend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.55f, 2.35f, pixelsPerMetre));
            float regionalScale = Mathf.Clamp(.70f / Mathf.Max(.001f, pixelsPerMetre), 1, 3.5f);
            var frame = Root.localToWorldMatrix;
            if (lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas)
                foreach (var plot in plots) plot.SurfaceRevision = -1;
            lastChart = nav; lastFrame = frame;
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                var lot = Town.Lots[i];
                if (i > Town.Completed || (i == Town.Completed && !detailed && lot.Progress <= 0))
                {
                    if (plot.Root.gameObject.activeSelf) plot.Root.gameObject.SetActive(false);
                    continue;
                }
                if (plot.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    plot.Placed = Place(plot.Root, nav, plot.Location, Site.Scale);
                    plot.SurfaceRevision = nav.TownSurfaceRevision;
                }
                Show(plot.Root.gameObject, plot.Placed);
                if (!plot.Placed) continue;
                // The compact mesh preserves the exact rising construction cut at every scale.
                float blend = detailed || lot.Progress < 1 ? 1 : compactBlend;
                if (blend < 1 && !plot.Regional)
                {
                    plot.Regional = TownArchitecture.RegionalRoof(plot.Root, lot.Kind, plot.Location, Site.ArchitectureFamily, plot.HouseVariant);
                    plot.LastBlend = plot.LastScale = -1;
                    if (!plot.Regional) blend = 1;
                }
                if (!detailed && blend > 0 && lot.Progress > 0 && !plot.Compact)
                {
                    plot.Compact = TownArchitecture.Building(plot.Root, lot.Kind, true, Site.ArchitectureFamily, plot.HouseVariant);
                    plot.LastBlend = plot.LastScale = plot.LastProgress = -1;
                }
                if (detailed && !plot.Detailed)
                {
                    plot.Detailed = TownArchitecture.Building(plot.Root, lot.Kind, false, Site.ArchitectureFamily, plot.HouseVariant);
                    plot.LastProgress = -1;
                }
                if (detailed && i == Town.Completed && !plot.Scaffold)
                    plot.Scaffold = TownArchitecture.Scaffold(plot.Root, lot.Kind);
                Show(plot.Regional, !detailed && blend < 1);
                Show(plot.Compact, !detailed && blend > 0 && lot.Progress > 0);
                if (plot.LastBlend != blend)
                {
                    TownArchitecture.SetRegionBlend(plot.Regional, blend);
                    TownArchitecture.SetRegionBlend(plot.Compact, blend);
                    plot.LastBlend = blend;
                }
                if (plot.LastScale != regionalScale)
                {
                    var size = Vector3.one * regionalScale;
                    if (plot.Regional) plot.Regional.transform.localScale = size;
                    if (plot.Compact) plot.Compact.transform.localScale = size;
                    plot.LastScale = regionalScale;
                }
                Show(plot.Detailed, detailed && lot.Progress > 0);
                Show(plot.Scaffold, detailed && i == Town.Completed);
                if (lot.Progress != plot.LastProgress)
                {
                    TownArchitecture.SetBuildProgress(plot.Compact, lot.Progress, plot.Radial);
                    TownArchitecture.SetBuildProgress(plot.Detailed, lot.Progress, plot.Radial);
                    plot.LastProgress = lot.Progress;
                }
                shadows.Draw(ref plot.BuildingShadow, detailed ? plot.Detailed : plot.Compact, plot.Radial, lot.Progress, blend);
                if (detailed && i == Town.Completed)
                    shadows.Draw(ref plot.ScaffoldShadow, plot.Scaffold, plot.Radial, 1, 1);
            }
            RefreshAcademyPlot(nav, detailed, regionalScale, shadows);
            if (detailed && worksite == null) worksite = new TownWorksiteView(Root, Town);
            worksite?.SetVisible(detailed);
            if (!detailed) return;
            worksite.Draw(nav);
            DrawVolley(nav, shadows);
            int atBreach = DrawBreachOpponents(nav, running, shadows);
            int atParapet = DrawWallOpponents(nav, running, shadows);
            for (int i = 0; i < Actors.Length; i++)
            {
                var person = Town.People[i];
                var actor = Actors[i];
                if (person.HiddenInside) { actor.ClearWallPose(); Show(actor.gameObject, false); continue; }
                var location = Site.Offset(person.Position);
                bool raised = person.WallGuardSection >= 0;
                if (raised)
                {
                    if (!fortifications.TryWallPoint(person.WallGuardSection, person.Position, person.WallHeight, out var feet, out var wallFrame))
                    {
                        actor.ClearWallPose(); Show(actor.gameObject, false); continue;
                    }
                    SetFooting(actor.transform, feet, wallFrame);
                }
                else if (!Place(actor.transform, nav, location, Site.Scale)) continue;
                if (actor.GuardRole != person.DisplayGuardRole) actor.SetGuardRole(person.DisplayGuardRole);
                var frameNorth = actor.transform.forward;
                if (person.Facing.sqrMagnitude > .0001f)
                    actor.transform.rotation *= Quaternion.Euler(0, Mathf.Atan2(person.Facing.x, person.Facing.y) * Mathf.Rad2Deg, 0);
                bool contact = person.WallFighting && person.WallSide == Town.WallContactSide &&
                    (uint)person.WallSlot < TownWallWalk.SlotsPerSide && (atParapet & 1 << person.WallSlot) != 0;
                bool breach = person.BreachFighting && (uint)person.BreachPost < TownBreachApproach.Slots && (atBreach & 1 << person.BreachPost) != 0;
                if (!breach && !contact) actor.SetMotion(running && person.Walking ? 1f : 0f, running && person.Working);
                var radial = GeographicUp(location);
                actor.SetMapFooting(raised || nav.IsAtlas ? radial : Vector3.zero, nav.IsAtlas ? frameNorth : Vector3.zero);
                if (raised && nav.TryTownSurface(location, out var ground, out var survey))
                    shadows.DrawResident(ref residentShadows[i], actor, radial, TownBuildingShadows.TerrainPlane(actor.transform, ground, survey * Vector3.up, Site.Scale));
                else if (!raised) shadows.DrawResident(ref residentShadows[i], actor, radial);
            }
            FinishCombatFrame(camera);
        }

        void RefreshAcademyPlot(FlatScrollNavigator nav, bool detailed, float regionalScale, TownBuildingShadows shadows)
        {
            if (academyPlot == null) return;
            var empire = EmpireWorld.Current;
            var acad = empire != null ? AW3SchoolAdapter.GetCityPrimaryAcademy(empire, Site.Key) : null;
            if (acad == null)
            {
                Show(academyPlot.Root.gameObject, false);
                return;
            }
            if (!Place(academyPlot.Root, nav, academyPlot.Location, Site.Scale)) return;
            var style = TownArchitecture.ResolveAcademyStyle(acad.ArchitectureFamily, acad.CivCircle);
            int level = Mathf.Clamp(acad.Level, 1, TownArchitecture.AcademyTierCount);
            if (academyStyle != style || academyLevel != level)
            {
                if (academyPlot.Compact) { Object.Destroy(academyPlot.Compact); academyPlot.Compact = null; }
                if (academyPlot.Detailed) { Object.Destroy(academyPlot.Detailed); academyPlot.Detailed = null; }
                academyStyle = style;
                academyLevel = level;
                academyPlot.LastScale = -1;
            }
            if (!detailed && !academyPlot.Compact)
            {
                academyPlot.Compact = TownArchitecture.Academy(academyPlot.Root, style, level, true);
                TownArchitecture.SetBuildProgress(academyPlot.Compact, 1f, academyPlot.Radial);
                academyPlot.LastScale = -1;
            }
            if (detailed && !academyPlot.Detailed)
            {
                academyPlot.Detailed = TownArchitecture.Academy(academyPlot.Root, style, level, false);
                TownArchitecture.SetBuildProgress(academyPlot.Detailed, 1f, academyPlot.Radial);
            }
            Show(academyPlot.Compact, !detailed);
            Show(academyPlot.Detailed, detailed);
            if (academyPlot.LastScale != regionalScale)
            {
                if (academyPlot.Compact) academyPlot.Compact.transform.localScale = Vector3.one * regionalScale;
                academyPlot.LastScale = regionalScale;
            }
            shadows.Draw(ref academyPlot.BuildingShadow, detailed ? academyPlot.Detailed : academyPlot.Compact, academyPlot.Radial, 1f, 1f);
        }

        public bool TryGetAcademyLocation(out PlanetLocation location)
        {
            if (academyPlot != null && academyPlot.Root && academyPlot.Root.gameObject.activeSelf)
            {
                location = academyPlot.Location;
                return true;
            }
            location = default;
            return false;
        }

        public bool TryGetAcademyRoofScreenPoint(Camera camera, out Vector2 screen)
        {
            screen = default;
            if (!camera || !InDetail || academyPlot == null || !academyPlot.Root || !academyPlot.Root.gameObject.activeInHierarchy)
                return false;
            if (!academyPlot.Detailed || !academyPlot.Detailed.activeInHierarchy) return false;
            float roofY = academyLevel >= 3 ? 6.8f : academyLevel == 2 ? 5.4f : 4.2f;
            var mf = academyPlot.Detailed.GetComponentInChildren<MeshFilter>();
            if (mf && mf.sharedMesh) roofY = Mathf.Max(2.8f, mf.sharedMesh.bounds.max.y + 0.55f);
            Vector3 worldTop = academyPlot.Root.TransformPoint(new Vector3(0f, roofY, 0f));
            Vector3 pt = camera.WorldToScreenPoint(worldTop);
            if (pt.z <= 0f || !camera.pixelRect.Contains(pt)) return false;
            screen = new Vector2(pt.x, pt.y);
            return true;
        }

        public bool HitAcademy(Camera camera, Vector2 screen)
        {
            if (academyPlot == null || !academyPlot.Root || !academyPlot.Root.gameObject.activeInHierarchy) return false;
            var modelObj = InDetail ? academyPlot.Detailed : academyPlot.Compact;
            if (!modelObj || !modelObj.activeInHierarchy) return false;
            var renderer = modelObj.GetComponentInChildren<MeshRenderer>();
            if (!renderer) return false;
            return renderer.bounds.IntersectRay(camera.ScreenPointToRay(screen));
        }

        static void Show(GameObject obj, bool visible)
        {
            if (obj && obj.activeSelf != visible) obj.SetActive(visible);
        }

        public int Hit(Camera camera, Vector2 screen)
        {
            if (!InDetail || Actors == null) return -1;
            int hit = -1;
            float nearestDepth = float.MaxValue;
            bool exact = false;
            var ray = camera.ScreenPointToRay(screen);
            for (int i = 0; i < Actors.Length; i++)
            {
                var t = Actors[i].transform;
                if (!t.gameObject.activeInHierarchy) continue;
                var bounds = Actors[i].LocalModelBounds;
                var localRay = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformVector(ray.direction).normalized);
                if (bounds.IntersectRay(localRay, out float entry))
                {
                    float depth = camera.WorldToScreenPoint(t.TransformPoint(localRay.GetPoint(entry))).z;
                    if (depth > 0 && (!exact || depth < nearestDepth)) { exact = true; nearestDepth = depth; hit = i; }
                    continue;
                }
                if (exact) continue;
                Vector3 feet = camera.WorldToScreenPoint(t.position),
                    head = camera.WorldToScreenPoint(t.TransformPoint(bounds.center + Vector3.up * bounds.extents.y));
                if (feet.z <= 0 || feet.z >= nearestDepth) continue;
                // Retain a minimum hit target at the first street-level zoom notch.
                Vector2 bottom = feet, axis = (Vector2)head - bottom;
                float height = Mathf.Max(1, axis.sqrMagnitude);
                float along = Mathf.Clamp01(Vector2.Dot(screen - bottom, axis) / height);
                if ((screen - bottom - along * axis).magnitude > Mathf.Clamp(Mathf.Sqrt(height) * .28f, 6, 27)) continue;
                hit = i;
                nearestDepth = feet.z;
            }
            return hit;
        }

        public bool HitWarehouse(Camera camera, Vector2 screen)
        {
            if (!InDetail) return false;
            var ray = camera.ScreenPointToRay(screen);
            for (int i = 0; i < Town.Completed; i++)
            {
                if (Town.Lots[i].Kind != TownBuildingKind.Granary || !plots[i].Detailed) continue;
                var model = plots[i].Detailed.GetComponentInChildren<MeshRenderer>();
                if (model && model.bounds.IntersectRay(ray)) return true;
            }
            return false;
        }

        public void Dispose() { ReleaseResidents(); fortifications.Dispose(); foreach (var street in streets) street.Dispose(); if (Root) { Root.gameObject.SetActive(false); Object.Destroy(Root.gameObject); } }
    }
}
