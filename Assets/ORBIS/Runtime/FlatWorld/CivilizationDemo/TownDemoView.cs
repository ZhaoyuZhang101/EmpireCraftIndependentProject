using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    // A settlement has one geographic layout. Each building and resident stands on
    // the sampled terrain triangle even while the chart moves under the camera.
    internal sealed class TownDemoView
    {
        sealed class Plot
        {
            public Transform Root;
            public PlanetLocation Location;
            public Vector3 Radial;
            public TownBuildingShadows.Caster BuildingShadow, ScaffoldShadow;
            public GameObject Regional, Compact, Detailed, Scaffold;
            public float LastProgress = -1, LastBlend = -1, LastScale = -1;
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
        Transform people;
        TownWorksiteView worksite;

        // Surveyed plot half-sizes, street half-length, and south street length, in settlement metres.
        internal static Vector4 GroundLayout(bool village)
        {
            var extent = EmpireCraft.Core.SettlementGround.PlotHalfExtents(village);
            return new Vector4((float)extent.East, (float)extent.North, village ? 8f : 12f, village ? 6.5f : 8.4f);
        }

        public TownDemoView(Transform parent, TownSite site, TownSettlement state, WorldData world)
        {
            Town = state;
            Site = site;
            Root = Child(parent, site.Name);
            float angle = Mathf.PI * 2 / world.Width;
            tilesPerMetre = site.Scale / angle;
            float halfWidth = .63f * site.Scale / angle;
            var layout = GroundLayout(site.Village);
            var crossStreet = new[] { site.Offset(new Vector2(-layout.z, -1)), site.Offset(new Vector2(0, -1.5f)), site.Offset(new Vector2(layout.z, -1)) };
            var hallStreet = new[] { site.Offset(new Vector2(0, -layout.w)), site.Offset(new Vector2(0, -1.5f)), site.Offset(new Vector2(0, 1.8f)) };
            streets = new[] { new TownMapRoad(Root, world, crossStreet, angle, halfWidth), new TownMapRoad(Root, world, hallStreet, angle, halfWidth) };
            plots = new Plot[state.Lots.Length];
            for (int i = 0; i < plots.Length; i++)
            {
                var lot = state.Lots[i];
                var holder = Child(Root, lot.Name);
                var location = site.Offset(lot.Position);
                var up = PlanetCoordinateSystem.SurfaceNormal(location);
                plots[i] = new Plot { Root = holder, Location = location, Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z) };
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
            if (!SameGround(Site, next)) return false;
            Site = next; Root.name = next.Name;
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
            for (int i = 0; i < Actors.Length; i++)
            {
                Actors[i] = HanTownVillager.Create(people, i);
                Actors[i].gameObject.name = Town.People[i].Name;
            }
        }

        public void Refresh(FlatScrollNavigator nav, bool detailed, bool running, TownBuildingShadows shadows)
        {
            InDetail = detailed;
            foreach (var street in streets) street.Refresh(nav);
            if (detailed && Actors == null) CreateResidents();
            if (people && people.gameObject.activeSelf != detailed) people.gameObject.SetActive(detailed);
            float pixelsPerMetre = nav.PixelsPerTile * tilesPerMetre;
            float compactBlend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.55f, 2.35f, pixelsPerMetre));
            float regionalScale = Mathf.Clamp(.70f / Mathf.Max(.001f, pixelsPerMetre), 1, 3.5f);
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                var lot = Town.Lots[i];
                if (i > Town.Completed || (i == Town.Completed && !detailed && lot.Progress <= 0))
                {
                    if (plot.Root.gameObject.activeSelf) plot.Root.gameObject.SetActive(false);
                    continue;
                }
                if (!Place(plot.Root, nav, plot.Location, Site.Scale)) continue;
                // The compact mesh preserves the exact rising construction cut at every scale.
                float blend = detailed || lot.Progress < 1 ? 1 : compactBlend;
                if (blend < 1 && !plot.Regional)
                {
                    plot.Regional = TownArchitecture.RegionalRoof(plot.Root, lot.Kind, plot.Location);
                    plot.LastBlend = plot.LastScale = -1;
                    if (!plot.Regional) blend = 1;
                }
                if (!detailed && blend > 0 && lot.Progress > 0 && !plot.Compact)
                {
                    plot.Compact = TownArchitecture.Building(plot.Root, lot.Kind, true);
                    plot.LastBlend = plot.LastScale = plot.LastProgress = -1;
                }
                if (detailed && !plot.Detailed)
                {
                    plot.Detailed = TownArchitecture.Building(plot.Root, lot.Kind, false);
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
            for (int i = 0; i < Actors.Length; i++)
            {
                var person = Town.People[i];
                var actor = Actors[i];
                if (person.HiddenInside) { Show(actor.gameObject, false); continue; }
                if (!Place(actor.transform, nav, Site.Offset(person.Position), Site.Scale)) continue;
                if (person.Facing.sqrMagnitude > .0001f)
                    actor.transform.rotation *= Quaternion.Euler(0, Mathf.Atan2(person.Facing.x, person.Facing.y) * Mathf.Rad2Deg, 0);
                actor.SetMotion(running && person.Walking ? 1f : 0f, running && person.Working);
            }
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
            for (int i = 0; i < Actors.Length; i++)
            {
                var t = Actors[i].transform;
                if (!t.gameObject.activeInHierarchy) continue;
                Vector3 feet = camera.WorldToScreenPoint(t.position), head = camera.WorldToScreenPoint(t.TransformPoint(Vector3.up * 1.8f));
                if (feet.z <= 0 || feet.z >= nearestDepth) continue;
                // The touchscreen-sized minimum also makes the first detail notch usable.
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

        public void Dispose() { worksite?.Dispose(); foreach (var street in streets) street.Dispose(); if (Root) { Root.gameObject.SetActive(false); Object.Destroy(Root.gameObject); } }
    }
}
