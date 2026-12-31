using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    /// <summary>
    /// Renders the suburban farmstead belt (城郊农庄): farmhouses rising with the construction reveal,
    /// fenced wheat fields / flooded rice paddies / vegetable gardens / orchards whose crops grow & ripen
    /// through a seasonal cycle, haystacks, dry-land ring lanes & spur lanes, plus farmers and farm children
    /// working the rows in the close-up view.
    /// </summary>
    internal sealed class TownFarmsteadView : IDisposable
    {
        sealed class FarmNode
        {
            public Transform Root, FieldRoot, HouseRoot;
            public GameObject Ground, Crop, Ripe, House, HouseCompact;
            public HanTownVillager Farmer, Helper;
            public TownBuildingShadows.Caster HouseShadow, FarmerShadow, HelperShadow;
            public TownMapRoad Spur;
            public PlanetLocation FieldLoc, HouseLoc;
            public Vector3 Radial;
            public float LastProgress = -1f;
            public bool Placed;
            public int SurfaceRevision = -1;
        }

        readonly Transform parent;
        readonly TownSettlement town;
        readonly WorldData world;
        readonly float angle, tilesPerMetre;
        TownSite site;
        Transform root;
        FarmNode[] nodes;
        readonly List<TownMapRoad> ringLanes = new List<TownMapRoad>();
        int builtLayoutGeneration = -1;
        int builtFarmShiftRev = -1;
        bool builtModern;
        bool builtHistoricSuppressedLanes;
        Matrix4x4 lastFrame;
        FlatScrollNavigator lastChart;
        bool disposed;

        internal int ActiveFarmCount { get; private set; }
        internal int VisibleFarmerCount { get; private set; }

        internal TownFarmsteadView(Transform parent, TownSettlement town, TownSite site, WorldData world)
        {
            this.parent = parent;
            this.town = town;
            this.site = site;
            this.world = world;
            angle = Mathf.PI * 2f / world.Width;
            tilesPerMetre = site.Scale / angle;
        }

        internal void Rebind(TownSite next)
        {
            if (site.ArchitectureFamily != next.ArchitectureFamily || site.Family != next.Family) ResetVisuals();
            site = next;
        }

        internal void Refresh(FlatScrollNavigator nav, bool detailed, TownBuildingShadows shadows)
        {
            if (disposed) return;
            // In a modern metropolis the inner suburban farmland outside the ancient walls is urbanised into CBD & outer districts.
            if (town.IsModernMetropolis) { ActiveFarmCount = VisibleFarmerCount = 0; Hide(); return; }
            var farms = town.Farmsteads;
            if (farms.Length == 0 || town.UrbanExpansionTier <= 0) { Hide(); return; }

            bool modernNow = town.IsModernMetropolis;
            bool suppressLanes = town.HasHistoricGreatCityFabric && town.HistoricWardCount > 0;
            if (builtLayoutGeneration != town.ExpansionLayoutGeneration || builtModern != modernNow
                || builtFarmShiftRev != town.HistoricFarmShiftRevision || builtHistoricSuppressedLanes != suppressLanes)
            {
                ResetVisuals();
                builtLayoutGeneration = town.ExpansionLayoutGeneration;
                builtModern = modernNow;
                builtFarmShiftRev = town.HistoricFarmShiftRevision;
                builtHistoricSuppressedLanes = suppressLanes;
            }
            if (!root) root = TownDemoView.Child(parent, "城郊农庄");
            if (nodes == null || nodes.Length != farms.Length) { ClearNodes(); nodes = new FarmNode[farms.Length]; }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

            var frame = parent.localToWorldMatrix;
            if (lastChart != nav || !lastFrame.Equals(frame) || nav.IsAtlas)
            {
                for (int i = 0; i < nodes.Length; i++)
                    if (nodes[i] != null) nodes[i].SurfaceRevision = -1;
                lastChart = nav;
                lastFrame = frame;
            }

            ActiveFarmCount = 0;
            VisibleFarmerCount = 0;
            float clock = Time.timeSinceLevelLoad;
            float day = (float)town.GameDay;

            for (int i = 0; i < farms.Length; i++)
            {
                var farm = farms[i];
                float progress = town.FarmsteadProgress(farm);
                var node = nodes[i];
                if (progress <= 0f)
                {
                    if (node != null && node.Root && node.Root.gameObject.activeSelf) node.Root.gameObject.SetActive(false);
                    continue;
                }
                ActiveFarmCount++;
                if (node == null) node = nodes[i] = CreateNode(farm);
                if (!node.Root.gameObject.activeSelf) node.Root.gameObject.SetActive(true);

                if (node.SurfaceRevision != nav.TownSurfaceRevision)
                {
                    var yaw = Quaternion.Euler(0f, farm.YawDeg, 0f);
                    bool a = TownDemoView.Place(node.FieldRoot, nav, node.FieldLoc, site.Scale);
                    if (a) node.FieldRoot.rotation *= yaw;
                    bool b = TownDemoView.Place(node.HouseRoot, nav, node.HouseLoc, site.Scale);
                    if (b) node.HouseRoot.rotation *= yaw;
                    node.Placed = a && b;
                    node.SurfaceRevision = nav.TownSurfaceRevision;
                }
                if (!node.Placed) continue;

                // Founding: farmhouse rises first via course-by-course reveal, then the field is plowed & sown
                float houseP = Mathf.Clamp01(progress / .6f);
                float fieldP = Mathf.Clamp01((progress - .35f) / .65f);
                if (Mathf.Abs(node.LastProgress - progress) > 1e-4f)
                {
                    if (!node.House && detailed)
                        node.House = builtModern
                            ? TownArchitecture.ModernBuilding(node.HouseRoot, TownBuildingKind.Cottage, false, farm.HouseVariant, suburban: true)
                            : TownArchitecture.Building(node.HouseRoot, TownBuildingKind.Cottage, false, site.ArchitectureFamily, farm.HouseVariant);
                    TownArchitecture.SetBuildProgress(node.House, houseP, node.Radial);
                    TownArchitecture.SetBuildProgress(node.HouseCompact, houseP, node.Radial);
                    node.LastProgress = progress;
                }
                if (detailed && !node.House)
                {
                    node.House = builtModern
                        ? TownArchitecture.ModernBuilding(node.HouseRoot, TownBuildingKind.Cottage, false, farm.HouseVariant, suburban: true)
                        : TownArchitecture.Building(node.HouseRoot, TownBuildingKind.Cottage, false, site.ArchitectureFamily, farm.HouseVariant);
                    TownArchitecture.SetBuildProgress(node.House, houseP, node.Radial);
                }
                Show(node.House, detailed);
                Show(node.HouseCompact, !detailed);
                shadows?.Draw(ref node.HouseShadow, detailed ? node.House : node.HouseCompact, node.Radial, houseP, 1f);

                // Seasonal crop cycle: sprout -> grow -> ripen (golden ears / fruit) -> harvest & re-sprout
                float season = Mathf.Repeat(day / 90f + farm.Phase, 1f);
                float growth = fieldP < 1f ? Mathf.Max(.18f, fieldP * .45f) : season < .88f ? Mathf.SmoothStep(.28f, 1f, season / .88f) : .26f;
                bool ripe = fieldP >= 1f && season > .48f && season < .88f;
                Show(node.Ground, fieldP > 0f);
                Show(node.Crop, fieldP > 0f && growth > .1f);
                Show(node.Ripe, ripe);
                if (node.Crop) node.Crop.transform.localScale = new Vector3(1f, Mathf.Max(.05f, growth), 1f);

                if (node.Spur == null && fieldP > 0f && farm.SpurPoints != null && farm.SpurPoints.Length >= 2)
                {
                    node.Spur = new TownMapRoad(root, world, Array.ConvertAll(farm.SpurPoints, site.Offset), angle, .30f * tilesPerMetre);
                    node.Spur.SetDistrict(TownDistrict.Farming);
                    node.Spur.SetSurfaceStyle(builtModern ? TownMapRoad.SurfaceStyle.CityAsphalt : TownMapRoad.SurfaceStyle.Historic);
                }
                node.Spur?.Refresh(nav);

                // Farm family at work in the rows (close-up only)
                bool showPeople = detailed && fieldP >= 1f;
                if (showPeople && !node.Farmer)
                {
                    node.Farmer = HanTownVillager.Create(node.Root, 9000 + i * 2, site.Family, site.Key ^ (7717 + i * 131));
                    var prof = farm.Crop == FarmCrop.Orchard ? TownProfession.Woodcutter : TownProfession.Farmer;
                    node.Farmer.SetLife(prof, 0, town.WardrobeEra);
                    if (builtModern) node.Farmer.SetModernOutfit(HanTownVillager.ModernOutfitFor(prof, 9000 + i * 2));
                    if (i % 3 == 1)
                    {
                        node.Helper = HanTownVillager.Create(node.Root, 9001 + i * 2, site.Family, site.Key ^ (9119 + i * 37));
                        node.Helper.SetLife(TownProfession.Child, 1, town.WardrobeEra);
                        if (builtModern) node.Helper.SetModernOutfit(HanTownVillager.ModernOutfitFor(TownProfession.Child, 9001 + i * 2));
                    }
                }
                if (node.Farmer) Show(node.Farmer.gameObject, showPeople);
                if (node.Helper) Show(node.Helper.gameObject, showPeople);
                if (showPeople)
                {
                    DriveWorker(node.Farmer, ref node.FarmerShadow, farm, nav, shadows, clock, farm.Phase * 13f, false);
                    if (node.Helper) DriveWorker(node.Helper, ref node.HelperShadow, farm, nav, shadows, clock, farm.Phase * 7f + 3f, true);
                    VisibleFarmerCount += node.Helper ? 2 : 1;
                }
            }

            // Dry-land ring lane arcs appear with the first farmstead (suppressed inside a grand historic outer city)
            if (!suppressLanes && ActiveFarmCount > 0 && ringLanes.Count == 0 && town.FarmRingLanes != null)
            {
                for (int q = 0; q < town.FarmRingLanes.Length; q++)
                {
                    var lane = town.FarmRingLanes[q];
                    if (lane.Points == null || lane.Points.Length < 2) continue;
                    var road = new TownMapRoad(root, world, Array.ConvertAll(lane.Points, site.Offset), angle, lane.HalfWidth * tilesPerMetre);
                    road.SetDistrict(TownDistrict.Farming);
                    road.SetSurfaceStyle(builtModern ? TownMapRoad.SurfaceStyle.CityAsphalt : TownMapRoad.SurfaceStyle.Historic);
                    ringLanes.Add(road);
                }
            }
            for (int q = 0; q < ringLanes.Count; q++) ringLanes[q].Refresh(nav);
        }

        // Work a spot in the rows, then walk (child: run) to the next spot along the furrow.
        void DriveWorker(HanTownVillager actor, ref TownBuildingShadows.Caster shadow, TownSettlement.Farmstead farm,
            FlatScrollNavigator nav, TownBuildingShadows shadows, float clock, float offset, bool child)
        {
            float cycle = child ? 6f : 11f;
            float t = (clock + offset) / cycle;
            int leg = Mathf.FloorToInt(t);
            float u = t - leg;
            float yawRad = -farm.YawDeg * Mathf.Deg2Rad;
            var across = new Vector2(Mathf.Cos(yawRad), Mathf.Sin(yawRad));     // local +X (field width)
            var depthAxis = new Vector2(-across.y, across.x);                    // local +Z (toward city)
            float Spot(int n) => (Mathf.PingPong(n * .37f + farm.Phase, 1f) - .5f) * (farm.FieldWidth - 1.4f);
            float Row(int n) => (Mathf.PingPong(n * .23f + farm.Phase * 2f, 1f) - .5f) * (farm.FieldDepth - 1.2f);
            Vector2 a = farm.Field + across * Spot(leg) + depthAxis * Row(leg);
            Vector2 b = farm.Field + across * Spot(leg + 1) + depthAxis * Row(leg + 1);
            float workShare = child ? .45f : .62f;
            bool walking = u > workShare;
            float w = walking ? Mathf.SmoothStep(0f, 1f, (u - workShare) / (1f - workShare)) : 0f;
            var pos = Vector2.Lerp(a, b, w);
            var loc = site.Offset(pos);
            if (!TownDemoView.Place(actor.transform, nav, loc, site.Scale)) return;
            var north = actor.transform.forward;
            var face = walking ? b - a : depthAxis;
            if (face.sqrMagnitude > 1e-4f) actor.transform.rotation *= Quaternion.Euler(0f, Mathf.Atan2(face.x, face.y) * Mathf.Rad2Deg, 0f);
            actor.SetWardrobeEra(town.WardrobeEra);
            actor.SetMotion(walking ? (child ? 1.6f : .8f) : 0f, !walking);
            var up = PlanetCoordinateSystem.SurfaceNormal(loc);
            var radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z);
            actor.SetMapFooting(radial, nav.IsAtlas ? north : Vector3.zero);
            shadows?.DrawResident(ref shadow, actor, radial);
        }

        FarmNode CreateNode(TownSettlement.Farmstead farm)
        {
            var holder = TownDemoView.Child(root, $"农庄{farm.Index + 1} · {CropName(farm.Crop)}");
            var node = new FarmNode
            {
                Root = holder,
                FieldRoot = TownDemoView.Child(holder, "田地"),
                HouseRoot = TownDemoView.Child(holder, "农舍"),
                FieldLoc = site.Offset(farm.Field),
                HouseLoc = site.Offset(farm.House)
            };
            var up = PlanetCoordinateSystem.SurfaceNormal(node.HouseLoc);
            node.Radial = new Vector3((float)up.X, (float)up.Y, (float)up.Z);
            node.Ground = Model(node.FieldRoot, TownArchitecture.FarmFieldMesh(farm.Crop, farm.FieldWidth, farm.FieldDepth, 0), "田垄");
            node.Crop = Model(node.FieldRoot, TownArchitecture.FarmFieldMesh(farm.Crop, farm.FieldWidth, farm.FieldDepth, 1), "作物");
            node.Ripe = Model(node.FieldRoot, TownArchitecture.FarmFieldMesh(farm.Crop, farm.FieldWidth, farm.FieldDepth, 2), "成熟");
            node.HouseCompact = builtModern
                ? TownArchitecture.ModernBuilding(node.HouseRoot, TownBuildingKind.Cottage, true, farm.HouseVariant, suburban: true)
                : TownArchitecture.Building(node.HouseRoot, TownBuildingKind.Cottage, true, site.ArchitectureFamily, farm.HouseVariant);
            return node;
        }

        static GameObject Model(Transform parent, Mesh mesh, string name) =>
            TownArchitecture.FortModel(parent, name, mesh);

        internal static string CropName(FarmCrop crop) => crop switch
        {
            FarmCrop.RicePaddy => "水稻田", FarmCrop.Vegetables => "菜园", FarmCrop.Orchard => "果园", _ => "麦田"
        };

        static void Show(GameObject go, bool on) { if (go && go.activeSelf != on) go.SetActive(on); }

        void Hide() { if (root && root.gameObject.activeSelf) root.gameObject.SetActive(false); }

        void ClearNodes()
        {
            if (nodes == null) return;
            foreach (var n in nodes)
            {
                if (n == null) continue;
                n.Spur?.Dispose();
                if (n.Root) UnityEngine.Object.Destroy(n.Root.gameObject);
            }
            nodes = null;
        }

        internal void ResetVisuals()
        {
            ClearNodes();
            foreach (var r in ringLanes) r.Dispose();
            ringLanes.Clear();
            ActiveFarmCount = 0;
            VisibleFarmerCount = 0;
            lastChart = null;
            if (root)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
            root = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ResetVisuals();
        }
    }
}
