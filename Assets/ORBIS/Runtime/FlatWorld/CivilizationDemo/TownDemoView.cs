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
            public GameObject Regional, Compact, Detailed, Scaffold, Glow;
            public float LastProgress = -1, LastBlend = -1, LastScale = -1;
            public int SurfaceRevision = -1;
            public bool Placed;
        }

        public readonly TownSettlement Town;
        public TownSite Site { get; private set; }
        public readonly Transform Root;
        public HanTownVillager[] Actors { get; private set; }
        public bool InDetail { get; private set; }
        internal int ActiveFarmCount => expansion?.ActiveFarmCount ?? 0;
        internal int VisibleFarmerCount => expansion?.VisibleFarmerCount ?? 0;
        internal int StreetLampCount => nightLife?.StreetLampCount ?? 0;
        internal int LitStreetLampCount => nightLife?.LitStreetLampCount ?? 0;
        internal int ActiveNightMarketStallCount => nightLife?.ActiveNightMarketStallCount ?? 0;
        internal int ActivePatrolGuardCount => nightLife?.ActivePatrolGuardCount ?? 0;
        internal int ExteriorPosts => Town.Represented(TownGuardRole.Infantry) + Town.DrillSlots +
            (nightLife?.AssignedPatrolGuardCount ?? 0);
        internal void CollectNightLifeLights(System.Collections.Generic.List<TownWatchLighting.PointLight> target) => nightLife?.CollectDynamicLights(target);
        internal Vector3 SurfaceUp()
        {
            if (plots != null)
                for (int i = 0; i < plots.Length; i++)
                    if (plots[i].Placed && plots[i].Root) return plots[i].Root.up;
            return Root ? Root.up : Vector3.up;
        }
        readonly Plot[] plots;
        readonly float tilesPerMetre;
        TownMapRoad[] streets;
        TownStreet[] streetPlan;
        readonly TownFortificationView fortifications;
        readonly TownExpansionView expansion;
        readonly TownNightLifeView nightLife;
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

        internal static Vector4 GroundLayout(TownSettlement town) =>
            town == null ? GroundLayout(false) : town.UrbanGroundLayout();

        public TownDemoView(Transform parent, TownSite site, TownSettlement state, WorldData world)
        {
            Town = state;
            Site = site;
            Root = Child(parent, site.Name);
            fortifications = new TownFortificationView(Root, Town, Site);
            expansion = new TownExpansionView(Root, Town, Site, world);
            nightLife = new TownNightLifeView(Root, Town, Site);
            float angle = Mathf.PI * 2 / world.Width;
            tilesPerMetre = site.Scale / angle;
            SetStreetPlan(state.Streets);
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
            venueWorld=world; venueAngle=angle;
        }

        void SetStreetPlan(TownStreet[] plan)
        {
            if (streets != null) foreach (var road in streets) road?.Dispose();
            streetPlan = plan;
            streets = new TownMapRoad[plan.Length];
        }

        void RefreshStreets(FlatScrollNavigator nav)
        {
            // Completing the granary changes the unloading lane from the camp to its permanent door.
            if (!builtModern && streetPlan != Town.Streets) SetStreetPlan(Town.Streets);
            for (int i = 0; i < streetPlan.Length; i++)
            {
                var street = streetPlan[i];
                if (!Town.PioneerStreetVisible(street)) { streets[i]?.Refresh(null); continue; }
                if (streets[i] == null)
                {
                    var road = new TownMapRoad(Root, venueWorld, System.Array.ConvertAll(street.Points, Site.Offset),
                        venueAngle, Town.StreetVisualHalfWidth(street, i) * tilesPerMetre);
                    road.SetDistrict(street.Use);
                    if (builtModern)
                        road.SetSurfaceStyle(street.Use is TownDistrict.MainStreet or TownDistrict.Civic or TownDistrict.Trade
                            ? TownMapRoad.SurfaceStyle.CityAsphalt : TownMapRoad.SurfaceStyle.UrbanCollector);
                    streets[i] = road;
                }
                streets[i].Refresh(nav);
            }
        }

        public bool Rebind(TownSite next)
        {
            if (!SameGround(Site, next) || Site.ArchitectureFamily != next.ArchitectureFamily || Site.Family != next.Family) return false;
            Site = next; Root.name = next.Name;
            fortifications.Rebind(next);
            expansion.Rebind(next);
            nightLife.Rebind(next);
            RebindHistoricCity(next);
            return true;
        }

        internal static bool SameGround(TownSite a, TownSite b) => a.Tile == b.Tile && a.Village == b.Village &&
            a.City==b.City && (a.District==null || a.District.Matches(b.City)) &&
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
            PlaceAtSurface(root,ground,orientation,scale);
            return true;
        }

        internal static void PlaceAtSurface(Transform root,Vector3 ground,Quaternion orientation,float scale)
        {
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
            root.SetPositionAndRotation(ground + orientation * (Vector3.up * (scale * .025f)), orientation);
            root.localScale = Vector3.one * scale;
        }

        void CreateResidents()
        {
            // Census changes append or park the tail of the roster. Keep the
            // surviving actors, their strides and the ongoing siege intact.
            if (!people) people = Child(Root, "居民");
            var actors = Actors;
            int oldCount = actors?.Length ?? 0, count = Town.People.Length;
            for (int i = count; i < oldCount; i++)
            {
                actors[i].ClearWallPose();
                Show(actors[i].gameObject, false);
                Object.Destroy(actors[i].gameObject);
            }
            System.Array.Resize(ref actors, count);
            Actors = actors;
            System.Array.Resize(ref residentShadows, count);
            System.Array.Resize(ref guardSteps, count);
            worksite?.Dispose(); worksite = null;
            for (int i = oldCount; i < count; i++)
            {
                Actors[i] = HanTownVillager.Create(people, Town.People[i].Index, Site.Family, Site.Key);
                Actors[i].gameObject.name = Town.People[i].Name;
                // Occupation garments, props & work rhythm follow each resident's trade.
                Actors[i].SetLife(HanTownVillager.ProfessionOf(Town.People[i].Trade, Town.People[i].Index), 0, Town.AcceptedEra);
            }
        }

        internal void ReleaseResidents(bool keepCrowd = false)
        {
            InDetail = false;
            ReleaseNotableFamilies();
            ReleasePalace();
            if (!keepCrowd) ReleaseCrowd();
            ReleaseCombat();
            ReleaseWallOpponents();
            ReleaseBreachOpponents();
            ReleaseSiegeSortie();
            EndVolley();
            volleyCue.Reset(); observedResident = null;
            if (people)
            {
                foreach (var actor in Actors) actor.ClearWallPose();
                people.gameObject.SetActive(false);
                Object.Destroy(people.gameObject);
            }
            people = null; Actors = null; residentShadows = null; guardSteps = null;
            worksite?.Dispose(); worksite = null;
        }

        float labourClock;
        LabourCycle TaskAt(TownSettlement.Resident person)
        {
            if(person.HammeringWall)return LabourCycle.Build;
            return person.Task switch
            {
                TownSettlement.Activity.Build => LabourCycle.Build,
                TownSettlement.Activity.Farm when (uint)person.Bed<Town.Beds.Length && Town.Beds[person.Bed].Sown => LabourCycle.Reap,
                TownSettlement.Activity.Farm => person.Remaining>.96f ? LabourCycle.Till : LabourCycle.Sow,
                TownSettlement.Activity.Forage => LabourCycle.Pick,
                TownSettlement.Activity.Fell => LabourCycle.Fell,
                TownSettlement.Activity.Hunt => LabourCycle.Track,
                TownSettlement.Activity.MineIron or TownSettlement.Activity.Quarry => LabourCycle.Quarry,
                TownSettlement.Activity.MineGold => LabourCycle.Pan,
                _ => LabourCycle.Sort
            };
        }

        public void Refresh(FlatScrollNavigator nav, bool detailed, bool running, TownBuildingShadows shadows, Camera camera, float tickRemainder,
            float crowdDelta = 0)
        {
            if (Actors != null && (!detailed || observedResident != null && Town.People.Length > 0 &&
                observedResident != Town.People[0])) ReleaseResidents(detailed);
            InDetail = detailed;
            // The district advances A* at 20 Hz. Its fractional clock keeps HanRT's 60 Hz
            // poses and the cannon flight in phase between district updates, including pause.
            combatClock = detailed && Town.WallContactActive ? Town.WallContactSeconds + tickRemainder : 0;
            int awaitingImpact = detailed ? PrepareVolley(running) : -1;
            fortifications.Refresh(nav, detailed, shadows, awaitingImpact);
            expansion.Refresh(nav, detailed, shadows);
            bool civicLife = !Town.PioneerFounded || Town.HasCompletedTownHall;
            nightLife.Refresh(nav, detailed && civicLife, running, shadows, crowdDelta);
            if (detailed && (Actors == null || Actors.Length != Town.People.Length)) CreateResidents();
            if (people && people.gameObject.activeSelf != detailed) people.gameObject.SetActive(detailed);
            float pixelsPerMetre = nav.PixelsPerTile * tilesPerMetre;
            float compactBlend = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.55f, 2.35f, pixelsPerMetre));
            float regionalScale = Mathf.Clamp(.70f / Mathf.Max(.001f, pixelsPerMetre), 1, 3.5f);
            var frame = Root.localToWorldMatrix;
            if (lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas)
                foreach (var plot in plots) plot.SurfaceRevision = -1;
            lastChart = nav; lastFrame = frame;
            SyncModernAge();
            RefreshStreets(nav);
            modernCoreParcels = 0;
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                var lot = Town.Lots[i];
                bool modernPlot = builtModern && !TownArchitecture.IsHeritageKind(lot.Kind);
                if (modernPlot && lot.Progress > 0) modernCoreParcels++;
                int modernVariant = TownExpansionView.ModernVariantFor(i + 211, 0, lot.Kind);
                if (i >= Town.MaterializedLotCount || (i == Town.Completed && !detailed && lot.Progress <= 0))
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
                float blend = detailed || lot.Progress < 1 || modernPlot ? 1 : compactBlend;
                if (blend < 1 && !plot.Regional)
                {
                    plot.Regional = TownArchitecture.RegionalRoof(plot.Root, lot.Kind, plot.Location, Site.ArchitectureFamily, plot.HouseVariant);
                    plot.LastBlend = plot.LastScale = -1;
                    if (!plot.Regional) blend = 1;
                }
                if (!detailed && blend > 0 && lot.Progress > 0 && !plot.Compact)
                {
                    plot.Compact = modernPlot
                        ? TownArchitecture.ModernBuilding(plot.Root, lot.Kind, true, modernVariant, Town.Village)
                        : TownArchitecture.Building(plot.Root, lot.Kind, true, Site.ArchitectureFamily, plot.HouseVariant);
                    plot.LastBlend = plot.LastScale = plot.LastProgress = -1;
                }
                if (detailed && !plot.Detailed)
                {
                    plot.Detailed = modernPlot
                        ? TownArchitecture.ModernBuilding(plot.Root, lot.Kind, false, modernVariant, Town.Village)
                        : TownArchitecture.Building(plot.Root, lot.Kind, false, Site.ArchitectureFamily, plot.HouseVariant);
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
                    float rs = modernPlot ? Mathf.Min(regionalScale, 1.6f) : regionalScale;
                    var size = modernPlot ? new Vector3(rs, 1f + (rs - 1f) * .3f, rs) : Vector3.one * regionalScale;
                    if (plot.Regional) plot.Regional.transform.localScale = size;
                    if (plot.Compact) plot.Compact.transform.localScale = size;
                    plot.LastScale = regionalScale;
                }
                bool glowing = modernPlot && detailed && lot.Progress >= 1 && Town.IsNight;
                if (glowing && !plot.Glow) plot.Glow = TownArchitecture.ModernGlowObject(plot.Root, lot.Kind, modernVariant, Town.Village);
                Show(plot.Glow, glowing);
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
            RefreshModernTransit(nav, detailed, running, shadows, running ? crowdDelta : 0f);
            RefreshAcademyPlot(nav, detailed, shadows);
            if (detailed) RefreshPalace(nav, running, shadows);
            if (detailed && civicLife) RefreshNotableFamilies(nav, running, shadows);
            if (detailed && worksite == null) worksite = new TownWorksiteView(Root, Town);
            worksite?.SetVisible(detailed);
            if (!detailed) return;
            if (running) labourClock += crowdDelta;
            float guardDelta = running ? Mathf.Min(.2f, crowdDelta) : 0;
            guardClock += guardDelta;
            for (int i = 0; i < Actors.Length; i++)
            {
                var p = Town.People[i];
                if (Actors[i].GuardRole != p.DisplayGuardRole) Actors[i].SetGuardRole(p.DisplayGuardRole);
                if (p.HiddenInside || p.DisplayGuardRole == TownGuardRole.Civilian) { guardSteps[i] = default; continue; }
                guardSteps[i].Sample(new Vector3(p.Position.x, p.WallHeight, p.Position.y), p.Facing, guardDelta, tickRemainder);
            }
            ResolveCrewDisplayPositions();
            if (civicLife) DrawCrowd(nav, camera, running ? crowdDelta : 0);
            worksite.Draw(nav);
            DrawVolley(nav, shadows, camera);
            DrawSiegeSortie(nav, running, shadows, camera);
            int atBreach = DrawBreachOpponents(nav, guardDelta, tickRemainder, shadows);
            int atParapet = DrawWallOpponents(nav, shadows);
            for (int i = 0; i < Actors.Length; i++)
            {
                var person = Town.People[i];
                var actor = Actors[i];
                if (person.HiddenInside) { actor.ClearWallPose(); Show(actor.gameObject, false); continue; }
                bool guard = actor.GuardRole != TownGuardRole.Civilian;
                bool raised = person.WallGuardSection >= 0;
                Vector2 chart = guard ? guardSteps[i].Chart : !raised && crewDisplayActive[i] ? crewDisplayPos[i] : person.Position;
                var location = Site.Offset(chart);
                Vector3 ground = default;
                Quaternion survey = default;
                bool surveyed = raised && nav.TryTownSurface(location, out ground, out survey);
                if (raised)
                {
                    float height = guard ? guardSteps[i].Foot.y : person.WallHeight;
                    if (!fortifications.TryWallPoint(person.WallGuardSection, chart, height, out var feet, out var wallFrame))
                    {
                        actor.ClearWallPose(); Show(actor.gameObject, false); continue;
                    }
                    // The street follows terrain triangles while the stair
                    // uses the wall's foundation. Join both at the first tread.
                    if (surveyed && height < .38f)
                    {
                        float rise = Mathf.SmoothStep(0, 1, height / .38f);
                        var street = ground + survey * Vector3.up * ((.025f + height) * Site.Scale);
                        feet = Vector3.Lerp(street, feet, rise);
                        wallFrame = Quaternion.Slerp(survey, wallFrame, rise);
                    }
                    SetFooting(actor.transform, feet, wallFrame);
                }
                else if (!Place(actor.transform, nav, location, Site.Scale)) continue;
                var frameNorth = actor.transform.forward;
                if (guard || person.Facing.sqrMagnitude > .0001f)
                    actor.transform.rotation *= Quaternion.Euler(0, guard ? guardSteps[i].Yaw : Bearing(person.Facing), 0);
                bool contact = person.WallFighting && person.WallSide == Town.WallContactSide &&
                    (uint)person.WallSlot < TownWallWalk.SlotsPerSide && (atParapet & 1 << person.WallSlot) != 0;
                bool breach = person.BreachFighting && (uint)person.BreachPost < TownBreachApproach.Slots && (atBreach & 1 << person.BreachPost) != 0;
                if (!breach && !contact)
                {
                    if (guard) actor.SetMarch(person.Walking || guardSteps[i].InTransit ? 1f : 0f, guardClock);
                    else if (person.Working && !person.Walking && person.Age>=16)
                        actor.SetLabour(TaskAt(person),labourClock+i*.379f);
                    else actor.SetMotion(running && person.Walking ? 1f : 0f, false);
                }
                actor.SetNightWatchTorch(Town.IsNight && person.GuardRole == TownGuardRole.Infantry &&
                    person.Task == TownSettlement.Activity.Guard && person.AtPost && !person.WallFighting && !person.BreachFighting);
                var radial = GeographicUp(location);
                actor.SetMapFooting(raised || nav.IsAtlas ? radial : Vector3.zero, nav.IsAtlas ? frameNorth : Vector3.zero);
                if (surveyed)
                    shadows.DrawResident(ref residentShadows[i], actor, radial, TownBuildingShadows.TerrainPlane(actor.transform, ground, survey * Vector3.up, Site.Scale));
                else if (!raised) shadows.DrawResident(ref residentShadows[i], actor, radial);
            }
            FinishCombatFrame(camera);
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

        public void Dispose() { ReleaseAcademies(); ReleaseResidents(); DisposeModernTransit(); fortifications.Dispose(); expansion.Dispose(); nightLife.Dispose(); if (streets != null) foreach (var street in streets) street?.Dispose(); if (Root) { Root.gameObject.SetActive(false); Object.Destroy(Root.gameObject); } }
    }
}
