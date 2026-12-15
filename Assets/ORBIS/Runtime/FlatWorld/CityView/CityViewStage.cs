using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// The city at real scale (metres), drawn off-planet on its own layer into a RenderTexture, like the
    /// interior stages. Ground, water, blocks, streets by class, houses raised by their storeys, standing
    /// walls and the railway, in the flat colours of a street map. City x is east, city y is north;
    /// on the stage that is Unity x and z.
    /// </summary>
    public sealed class CityViewStage : IDisposable
    {
        const int StageLayer = 28;
        static readonly Vector3 StageOrigin = new Vector3(0f, -30000f, 0f);
        const float StoreyHeight = 3.3f;

        static readonly Color32 Land = new Color32(245, 244, 240, 255), Urban = new Color32(238, 235, 229, 255), Water = new Color32(170, 211, 245, 255),
            Hill = new Color32(205, 228, 196, 255), Park = new Color32(197, 231, 201, 255), Rail = new Color32(150, 150, 150, 255),
            Earth = new Color32(226, 211, 182, 255), Track = new Color32(203, 184, 146, 255), Path = new Color32(214, 198, 165, 255), Ditch = new Color32(156, 140, 112, 255),
            WallTop = new Color32(170, 138, 116, 255), WallSide = new Color32(138, 108, 90, 255), StationCol = new Color32(214, 216, 222, 255);

        sealed class Batch
        {
            public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Color32> C = new List<Color32>(); public readonly List<int> T = new List<int>();
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 col)
            {
                int i = V.Count; V.Add(a); V.Add(b); V.Add(c); V.Add(d); C.Add(col); C.Add(col); C.Add(col); C.Add(col);
                T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
            }
            public void Poly(IReadOnlyList<CityPoint> poly, float y, Color32 col)
            {
                var tris = CityGeometry.Triangulate(poly); int i = V.Count;
                for (int k = 0; k < poly.Count; k++) { V.Add(P(poly[k], y)); C.Add(col); }
                foreach (int t in tris) T.Add(i + t);
            }
            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(V); mesh.SetColors(C); mesh.SetTriangles(T, 0, true);
                return mesh;
            }
        }

        static Vector3 P(CityPoint p, float y) => new Vector3((float)p.X, y, (float)p.Y);

        // The game's building models are in "town metres"; a cottage three of them wide is a nine metre house.
        public const float ModelScale = 3f;
        const float BucketSize = 250f, DetailRange = 1600f;

        // Far stand-ins: a few faces per building with normals, drawn with the buildings' own shader so the
        // light on them matches the models they replace.
        sealed class LitBatch
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Color32> C = new List<Color32>(); public readonly List<int> T = new List<int>();
            public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color32 col)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(normal, outward) < 0) { var s = b; b = d; d = s; normal = -normal; }
                int i = V.Count; V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                for (int k = 0; k < 4; k++) { N.Add(normal); C.Add(col); }
                T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
            }
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color32 col)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(normal, outward) < 0) { var s = b; b = c; c = s; normal = -normal; }
                int i = V.Count; V.Add(a); V.Add(b); V.Add(c);
                for (int k = 0; k < 3; k++) { N.Add(normal); C.Add(col); }
                T.Add(i); T.Add(i + 1); T.Add(i + 2);
            }
            // A box, or a house with a pitched roof (ridge along its width), in the frame of a model matrix.
            public void Block(Matrix4x4 m, Vector3 centre, Vector3 size, bool gabled, Color32 wall, Color32 roof)
            {
                float hx = size.x / 2, hz = size.z / 2, eave = gabled ? size.y * .56f : size.y;
                Vector3 P(float x, float y, float z) => m.MultiplyPoint3x4(new Vector3(centre.x + x, y, centre.z + z));
                Vector3 D(float x, float y, float z) => m.MultiplyVector(new Vector3(x, y, z));
                Face(P(-hx, 0, -hz), P(hx, 0, -hz), P(hx, eave, -hz), P(-hx, eave, -hz), D(0, 0, -1), wall);
                Face(P(-hx, 0, hz), P(hx, 0, hz), P(hx, eave, hz), P(-hx, eave, hz), D(0, 0, 1), wall);
                Face(P(-hx, 0, -hz), P(-hx, 0, hz), P(-hx, eave, hz), P(-hx, eave, -hz), D(-1, 0, 0), wall);
                Face(P(hx, 0, -hz), P(hx, 0, hz), P(hx, eave, hz), P(hx, eave, -hz), D(1, 0, 0), wall);
                if (!gabled) { Face(P(-hx, eave, -hz), P(hx, eave, -hz), P(hx, eave, hz), P(-hx, eave, hz), D(0, 1, 0), roof); return; }
                float ridge = size.y, over = Mathf.Min(hx, hz) * .08f;
                Face(P(-hx - over, eave, -hz - over), P(hx + over, eave, -hz - over), P(hx + over, ridge, 0), P(-hx - over, ridge, 0), D(0, .7f, -1), roof);
                Face(P(-hx - over, eave, hz + over), P(hx + over, eave, hz + over), P(hx + over, ridge, 0), P(-hx - over, ridge, 0), D(0, .7f, 1), roof);
                Tri(P(-hx, eave, -hz), P(-hx, eave, hz), P(-hx, ridge, 0), D(-1, 0, 0), wall);
                Tri(P(hx, eave, -hz), P(hx, eave, hz), P(hx, ridge, 0), D(1, 0, 0), wall);
            }
            public void Cone(Vector3 foot, float radius, float height, Color32 col)
            {
                Vector3 apex = foot + Vector3.up * height;
                for (int i = 0; i < 4; i++)
                {
                    float a0 = i * Mathf.PI / 2, a1 = (i + 1) * Mathf.PI / 2, mid = (a0 + a1) / 2;
                    Tri(foot + new Vector3(Mathf.Cos(a0) * radius, height * .2f, Mathf.Sin(a0) * radius), foot + new Vector3(Mathf.Cos(a1) * radius, height * .2f, Mathf.Sin(a1) * radius), apex, new Vector3(Mathf.Cos(mid), .6f, Mathf.Sin(mid)), col);
                }
            }
            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetColors(C); mesh.SetTriangles(T, 0, true);
                return mesh;
            }
        }

        // A patch of the city: its buildings as instanced game models when the camera is near, as one cheap
        // mesh of plain blocks when it is far.
        sealed class Bucket
        {
            public Vector3 Centre; public GameObject Proxy; public LitBatch ProxyBatch = new LitBatch();
            public readonly Dictionary<Mesh, List<Matrix4x4>> Models = new Dictionary<Mesh, List<Matrix4x4>>();
            public readonly List<(Mesh mesh, Matrix4x4[] matrices)> Draws = new List<(Mesh, Matrix4x4[])>();
        }

        readonly GameObject root;
        readonly Camera stageCam;
        readonly RenderTexture renderTexture, sceneTexture;
        readonly Material material, modelMaterial, resolveMaterial;
        readonly MaterialPropertyBlock instanceBlock = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock pioneerProperties = new MaterialPropertyBlock();
        PioneerCityFootprint pioneer;
        Mesh pioneerLane;
        int paidSites;
        internal int PioneerConstructionCount => pioneer?.Construction ?? paidSites;
        readonly Dictionary<long, Bucket> buckets = new Dictionary<long, Bucket>();
        readonly Dictionary<(TownBuildingKind, int), Mesh> gameMeshes = new Dictionary<(TownBuildingKind, int), Mesh>();
        readonly Dictionary<Mesh, (Color32 wall, Color32 roof)> meshColours = new Dictionary<Mesh, (Color32, Color32)>();
        readonly List<(Mesh mesh, Matrix4x4[] matrix)> facilityDraws = new();
        string family = "Huaxia";
        public int ModelCount { get; private set; }
        public int DetailedBuckets { get; private set; }
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<GameObject> parts = new List<GameObject>();
        Vector2 target; float distance = 2400f, yaw, pitch = 58f, extent = 3600f;
        bool disposed;

        public RenderTexture Texture => renderTexture;
        public int BuildingCount { get; private set; }
        public int VertexCount { get; private set; }

        public CityViewStage(int width = 1280, int height = 720)
        {
            root = new GameObject("CityViewStage") { hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild, layer = StageLayer };
            root.transform.position = StageOrigin;
            renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            { name = "CityViewRT", antiAliasing = 4, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild };
            renderTexture.Create();
            var camGo = new GameObject("CityViewCam") { layer = StageLayer };
            camGo.transform.SetParent(root.transform, false);
            stageCam = camGo.AddComponent<Camera>();
            stageCam.enabled = false;
            stageCam.clearFlags = CameraClearFlags.SolidColor;
            // The town shaders light in linear values (the map view converts on display), so the stage renders
            // into a half-float picture and converts once at the end.
            sceneTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf)
            { name = "CityViewSceneRT", antiAliasing = 4, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild };
            sceneTexture.Create();
            stageCam.backgroundColor = new Color(.80f, .87f, .93f, 1f).linear;
            stageCam.cullingMask = 1 << StageLayer;
            stageCam.fieldOfView = 34f;
            stageCam.allowHDR = false;
            stageCam.targetTexture = sceneTexture;
            material = new Material(Resources.Load<Shader>("ORBIS/CityView")) { hideFlags = HideFlags.DontSave };
            resolveMaterial = new Material(Resources.Load<Shader>("ORBIS/CityViewResolve")) { hideFlags = HideFlags.DontSave };
            // an own copy of the building material: the shared one carries the planet's lighting frame, while
            // a zero chart centre switches the shader to its stand-alone key light
            modelMaterial = new Material(Resources.Load<Shader>("ORBIS/CivilizationDemo/TownArchitecture")) { hideFlags = HideFlags.DontSave, enableInstancing = true };
            modelMaterial.SetFloat("_BuildProgress", 1); modelMaterial.SetFloat("_RegionalModelFraction", 1);
            modelMaterial.SetVector("_TownChartCenter", Vector4.zero);
            var ones = new float[1023]; for (int i = 0; i < ones.Length; i++) ones[i] = 1;
            instanceBlock.SetFloatArray("_BuildProgress", ones); instanceBlock.SetFloatArray("_RegionalModelFraction", ones);
        }

        public static Color32 ZoneColour(CityZone z) => z switch
        {
            CityZone.Old => new Color32(225, 214, 199, 255), CityZone.Palace => new Color32(214, 186, 150, 255),
            CityZone.Slab => new Color32(206, 205, 218, 255), CityZone.Cbd => new Color32(176, 172, 194, 255),
            CityZone.Industry => new Color32(226, 218, 232, 255), _ => new Color32(222, 217, 208, 255)
        };

        static (Color32 body, Color32 casing, float y) RoadStyle(StreetClass c) => c switch
        {
            StreetClass.Expressway => (new Color32(251, 191, 119, 255), new Color32(226, 150, 74, 255), .9f),
            StreetClass.Arterial => (new Color32(255, 236, 168, 255), new Color32(236, 198, 110, 255), .7f),
            StreetClass.Trunk => (new Color32(255, 236, 168, 255), new Color32(236, 198, 110, 255), .6f),
            StreetClass.Street => (new Color32(255, 255, 255, 255), new Color32(214, 214, 214, 255), .5f),
            _ => (new Color32(255, 255, 255, 255), new Color32(226, 226, 226, 255), .4f)
        };

        static Color32 Shade(Color32 c, float k) => new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), 255);

        internal void LoadPioneer(TownSettlement town)
        {
            var footprint = PioneerCityFootprint.For(town);
            bool first = pioneer != footprint;
            if (first || footprint.HalfExtent * ModelScale * 1.3f > extent)
            {
                Clear();
                extent = Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Max(24, footprint.HalfExtent * 1.6f))) * ModelScale;
                var terrain = new Batch();
                const int cells = 32;
                float width = 2 * extent / cells;
                for (int j = 0; j < cells; j++)
                for (int i = 0; i < cells; i++)
                {
                    float x = i * width - extent, z = j * width - extent;
                    var sample = town.SampleUrbanTerrain(new Vector2(x + width * .5f, z + width * .5f) / ModelScale);
                    Color32 color = sample == UrbanTerrainKind.River || sample == UrbanTerrainKind.SeaWater ? Water :
                        sample == UrbanTerrainKind.SteepSlope ? Hill : Land;
                    terrain.Quad(new Vector3(x, 0, z), new Vector3(x, 0, z + width),
                        new Vector3(x + width, 0, z + width), new Vector3(x + width, 0, z), color);
                }
                Add(terrain, "聚落地形");
                var lane = new Batch();
                lane.Quad(new Vector3(-.5f, 0, -.5f), new Vector3(-.5f, 0, .5f),
                    new Vector3(.5f, 0, .5f), new Vector3(.5f, 0, -.5f), Path);
                pioneerLane = lane.ToMesh("聚落道路"); meshes.Add(pioneerLane);
                if (first)
                {
                    Frame(footprint.HalfExtent * ModelScale);
                    target = town.Completed <= 1 ? town.Lots[0].Position * ModelScale : Vector2.zero;
                    distance = Mathf.Max(38, (footprint.HalfExtent + 2) * ModelScale * 3);
                }
            }
            pioneer = footprint;
            BuildingCount = footprint.Buildings;
            ModelCount = footprint.Buildings + footprint.Construction;
        }

        void DrawPioneer()
        {
            foreach (var part in pioneer.Parts)
            {
                bool street = part.Use == PioneerCityFootprint.Kind.Street;
                var at = StageOrigin + new Vector3(part.At.x * ModelScale, street ? .08f : .1f, part.At.y * ModelScale);
                var rotation = Quaternion.Euler(0, part.Yaw, 0);
                if (street)
                {
                    var matrix = Matrix4x4.TRS(at, rotation, new Vector3(part.Size.x, 1, part.Size.y) * ModelScale);
                    Graphics.DrawMesh(pioneerLane, matrix, material, StageLayer, stageCam, 0, null, ShadowCastingMode.Off, false);
                    continue;
                }
                var pose = Matrix4x4.TRS(at, rotation, part.Scale * ModelScale);
                if (part.Progress > 0)
                {
                    pioneerProperties.SetFloat("_BuildProgress", part.Progress);
                    Graphics.DrawMesh(part.Mesh, pose, modelMaterial, StageLayer, stageCam, 0, pioneerProperties, ShadowCastingMode.Off, false);
                }
                if (part.Scaffold)
                {
                    pioneerProperties.SetFloat("_BuildProgress", 1);
                    Graphics.DrawMesh(part.Scaffold, pose, modelMaterial, StageLayer, stageCam, 0, pioneerProperties, ShadowCastingMode.Off, false);
                }
            }
        }

        public void Load(CityGrowth city, CityLayout layout, string architectureFamily = null, bool keepCamera = false, FarmSheet fields = null)
        {
            Clear();
            if (city == null || layout == null) return;
            family = string.IsNullOrEmpty(architectureFamily) ? "Huaxia" : architectureFamily;
            extent = (float)city.Site.HalfExtent;
            var field = city.Field; var g = city.Graph;

            // ground: one vertex every 20 m, coloured from the 10 m field
            var ground = new Batch();
            const float step = 20f; int n = Mathf.RoundToInt(extent * 2 / step) + 1;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var p = new CityPoint(-extent + i * step, -extent + j * step);
                    int k = field.Index(new CityPoint(Math.Min(extent - 1, Math.Max(-extent + 1, p.X)), Math.Min(extent - 1, Math.Max(-extent + 1, p.Y))));
                    bool water = k >= 0 && field.Water[k], steep = k >= 0 && field.Steep[k];
                    ground.V.Add(P(p, water ? -1.2f : 0f)); ground.C.Add(water ? Water : steep ? Hill : Land);
                }
            for (int j = 0; j + 1 < n; j++)
                for (int i = 0; i + 1 < n; i++)
                {
                    int a = j * n + i;
                    ground.T.Add(a); ground.T.Add(a + n); ground.T.Add(a + n + 1); ground.T.Add(a); ground.T.Add(a + n + 1); ground.T.Add(a + 1);
                }
            Add(ground, "Ground");

            // blocks and parks
            var flats = new Batch();
            foreach (var face in layout.Ground) flats.Poly(face, .07f, Urban);
            foreach (var block in layout.Blocks) if(layout.PaveBlock(block))flats.Poly(block, .1f, Urban);
            foreach (var lot in layout.Lots)
            {
                if (lot.Zone == CityZone.Park) flats.Poly(lot.Outline, .18f, Park);
                else if (lot.Zone == CityZone.Tribe) flats.Poly(lot.Outline, .12f, Earth);          // trodden ground inside the fence, and the pens
                else if (lot.Zone == CityZone.Field)
                {
                    var cover=fields?.Get(lot)??FarmCover.Survey;
                    if(cover==FarmCover.Survey)continue;
                    var rgb=FarmSheet.Colour(cover,(FarmPlot.KeyOf(lot.Outline)&1)==0);
                    flats.Poly(lot.Outline,.12f,new Color32(rgb.r,rgb.g,rgb.b,255));
                }
                else if (lot.Frontage) flats.Poly(lot.Outline, .1f, Urban);
            }
            // the ditch outside a stockade
            foreach (var wall in city.Walls)
                if (wall.Era == 0 && !wall.Demolished)
                    for (int i = 0; i < wall.Outline.Count; i++)
                    {
                        CityPoint a = wall.Outline[i], b = wall.Outline[(i + 1) % wall.Outline.Count];
                        CityPoint outA = a + (a - city.Site.Centre).Normalized * 5, outB = b + (b - city.Site.Centre).Normalized * 5;
                        bool gate = false; foreach (var gatePoint in wall.Gates) gate |= CityPoint.Distance(CityPoint.Lerp(a, b, .5), gatePoint) < 6;
                        if (!gate) flats.Quad(P(a + (a - city.Site.Centre).Normalized * 1.5, .13f), P(b + (b - city.Site.Centre).Normalized * 1.5, .13f), P(outB, .13f), P(outA, .13f), Ditch);
                    }
            // before the town is founded the roads are trodden tracks
            bool tracks = city.Era <= 1 && city.Contracts==null;

            // streets: casing below, body on top, a small disc on every junction of streets and above
            var nodeClass = new Dictionary<int, StreetClass>();
            foreach (var e in g.Edges)
            {
                if (!e.Alive) continue;
                CityPoint a = g.PA(e), b = g.PB(e);
                CityPoint dir = (b - a).Normalized, side = dir.Perp;
                if (e.Class == StreetClass.Rail)
                {
                    Strip(flats, a, b, side, 2.2f, .8f, Rail);
                    continue;
                }
                var (body, casing, y) = RoadStyle(e.Class);
                float hw = (float)g.RoadHalfWidth(e.Class);
                if (tracks) { Strip(flats, a, b, side, e.Class == StreetClass.Trunk ? 3.2f : 1.5f, y, e.Class == StreetClass.Trunk ? Track : Path); continue; }
                if (e.Class != StreetClass.Lane) Strip(flats, a, b, side, hw + (city.Era <= 3 ? .55f : 1.4f), y - .08f, casing);
                Strip(flats, a, b, side, hw, y, body);
                foreach (int node in new[] { e.A, e.B })
                    if (!nodeClass.TryGetValue(node, out var have) || Rank(e.Class) > Rank(have)) nodeClass[node] = e.Class;
            }
            foreach (var kv in nodeClass)
            {
                if (kv.Value == StreetClass.Lane) continue;
                var (body, _, y) = RoadStyle(kv.Value);
                float r = (float)g.RoadHalfWidth(kv.Value);
                Vector3 c = P(g.P(kv.Key), y + .01f); int i0 = flats.V.Count;
                flats.V.Add(c); flats.C.Add(body);
                for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4; flats.V.Add(c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)); flats.C.Add(body); }
                for (int k = 0; k < 8; k++) { flats.T.Add(i0); flats.T.Add(i0 + 1 + k); flats.T.Add(i0 + 1 + (k + 1) % 8); }
            }
            CityStreetPaving.PanoramaBridges(city,layout,flats.V,flats.T,flats.C);
            Add(flats, "BlocksAndStreets");

            // buildings: the game's culture models and the modern ones, bucketed for level of detail
            int count = 0;
            foreach (var lot in layout.Lots)
            {
                foreach (var b in lot.Buildings)
                {
                    if (b.Construction > 0) paidSites++;
                    else if (city.Contracts == null || b.ContractIndex >= 0) count++;
                    uint hash = (uint)count * 2654435761u;
                    var bucket = BucketAt(b.Centre);
                    Vector3 pos = P(b.Centre, 0);
                    var rot = Quaternion.LookRotation(new Vector3((float)-b.Axis.Y, 0, (float)b.Axis.X), Vector3.up);
                    if (b.Construction > 0 || b.Facility != null)
                    {
                        var mesh = CityModernModels.Facility(b.Kind, b.Facility?.Tier ?? 1,
                            b.Facility?.Construction ?? b.Construction, family);
                        var size = CityFacility.Size(b.Kind);
                        var scale = new Vector3((float)(b.Width / size.width),1,(float)(b.Depth / size.depth));
                        facilityDraws.Add((mesh, new[] { Matrix4x4.TRS(StageOrigin + pos, rot, scale) }));
                        // Large territorial outposts can lie beyond the urban terrain window. Keep the surveyed
                        // working ground under the installation when a player focuses it.
                        if (field.Index(b.Centre) < 0)
                        {
                            var patch = new Batch();
                            bool port = CityFacility.Waterfront(b.Kind);
                            var quad = CityGeometry.Quad(b.Centre, b.Axis, 105, 85);
                            patch.Poly(quad, -.95f, port ? Water : Hill);
                            if (port && b.Kind != CityBuildingKind.FishingBoat)
                                patch.Poly(CityGeometry.Quad(b.Centre + b.Axis.Perp * 44, b.Axis, 105, 41), -.46f, Land);
                            Add(patch, "Surveyed worksite");
                        }
                        continue;
                    }
                    switch (b.Kind)
                    {
                        case CityBuildingKind.House: AddBuilding(bucket, GameMesh(TownBuildingKind.Cottage, (int)(hash >> 8) % 3), pos, rot, ModelScale, true); break;
                        case CityBuildingKind.Hall: AddBuilding(bucket, GameMesh(TownBuildingKind.Hall, 0), pos, rot, ModelScale, true); break;
                        case CityBuildingKind.Market: AddBuilding(bucket, GameMesh(TownBuildingKind.Market, 0), pos, rot, ModelScale, true); break;
                        case CityBuildingKind.Workshop: AddBuilding(bucket, GameMesh(TownBuildingKind.Workshop, 0), pos, rot, ModelScale, true); break;
                        case CityBuildingKind.Watchtower: AddBuilding(bucket, GameMesh(TownBuildingKind.Watchtower, 0), pos, rot, ModelScale, true); break;
                        case CityBuildingKind.Granary: AddBuilding(bucket, GameMesh(TownBuildingKind.Granary, 0), pos, rot, ModelScale, true); break;
                        case CityBuildingKind.Hut:
                            // the camp cultures' dwellings in the town art are already tents and huts
                            if (TownArchitecture.CampWallStyle(family)) AddBuilding(bucket, GameMesh(TownBuildingKind.Cottage, (int)(hash >> 8) % 3), pos, rot, ModelScale, false);
                            else AddBuilding(bucket, CityModernModels.Hut(family, (int)(hash >> 8) % 3), pos, rot, 1f, false);
                            break;
                        case CityBuildingKind.Longhouse: AddBuilding(bucket, CityModernModels.Longhouse(), pos, rot, 1f, true); break;
                        case CityBuildingKind.Kiln: AddBuilding(bucket, CityModernModels.Kiln(), pos, rot, 1f, false); break;
                        case CityBuildingKind.Pen: { var pen = CityModernModels.Pen(); AddModel(bucket, pen, pos - rot * new Vector3(pen.bounds.center.x, 0, pen.bounds.center.z), rot, 1f); break; }
                        case CityBuildingKind.Store: AddBuilding(bucket, CityModernModels.Store(), pos, rot, 1f, false); break;
                        case CityBuildingKind.Hearth: { var fire = CityModernModels.Hearth(); AddModel(bucket, fire, pos - rot * new Vector3(fire.bounds.center.x, 0, fire.bounds.center.z), rot, 1f); break; }
                        case CityBuildingKind.Totem: AddBuilding(bucket, CityModernModels.Totem(), pos, rot, 1f, false); break;
                        case CityBuildingKind.Palace:
                        {
                            // the great hall in its court, two lesser halls behind
                            float k = Mathf.Clamp((float)Math.Min(b.Width, b.Depth) / 34f, 1.2f, 2.2f) * ModelScale;
                            AddBuilding(bucket, TownArchitecture.PalaceResidence(family,true), pos, rot, k, true);
                            var court = TownArchitecture.PalaceCourt(root.transform, family);
                            court.transform.SetLocalPositionAndRotation(pos, rot); court.transform.localScale = Vector3.one * k;
                            foreach (var t in court.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = StageLayer;
                            foreach (var r in court.GetComponentsInChildren<MeshRenderer>(true)) { r.sharedMaterial = modelMaterial; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
                            parts.Add(court);
                            Vector3 back = rot * Vector3.forward * (k * 6.2f), sideways = rot * Vector3.right * (k * 4.4f);
                            AddBuilding(bucket, GameMesh(TownBuildingKind.Hall, 0), pos + back - sideways, rot, k * .6f, true);
                            AddBuilding(bucket, GameMesh(TownBuildingKind.Hall, 0), pos + back + sideways, rot, k * .6f, true);
                            break;
                        }
                        default:
                        {
                            bool gabled = b.Kind == CityBuildingKind.Rowhouse || b.Kind == CityBuildingKind.Villa || b.Kind == CityBuildingKind.Warehouse;
                            AddBuilding(bucket, CityModernModels.Get(b.Kind, (float)b.Width, (float)b.Depth, b.Storeys, (int)(hash >> 10) % 11, family), pos, rot, 1f, gabled,
                                b.Kind == CityBuildingKind.Highrise || b.Kind == CityBuildingKind.Factory ? CityModernModels.HeightOf(b.Kind, b.Storeys) : 0);
                            break;
                        }
                    }
                }
                if (lot.Zone == CityZone.Park) Trees(lot);
            }
            BuildingCount = count;

            // standing walls from the game's curtain and gatehouse pieces, with a plain ribbon for the far view
            foreach (var wall in city.Walls)
            {
                if (wall.Demolished || wall.Outline == null) continue;
                // a tribe's stockade is its own model in metres; town walls are the game's pieces scaled up
                bool stockade = wall.Era == 0;
                int tier = wall.Era <= 2 ? 2 : 1;
                float unit = stockade ? 1f : ModelScale;
                float piece = stockade ? CityModernModels.StockadePiece : 10f * ModelScale, gateClear = stockade ? 4.6f : TownFortifications.GateHalf * ModelScale + 2f;
                Mesh curtain = stockade ? CityModernModels.Stockade() : TownArchitecture.FortMesh(family, false, TownArchitecture.FortPart.Curtain, 10f, true, tier);
                Mesh gatehouse = stockade ? CityModernModels.StockadeGate() : TownArchitecture.FortMesh(family, false, TownArchitecture.FortPart.Gatehouse, TownFortifications.GateHalf * 2, true, tier);
                float wallHeight = stockade ? 3.2f : (tier == 2 ? 3.6f : 3.2f) * ModelScale;
                foreach (var gate in wall.Gates)
                {
                    // the gatehouse stands across the wall line where the road passes
                    CityPoint nearest = gate, along = new CityPoint(1, 0); double best = double.MaxValue;
                    for (int i = 0; i < wall.Outline.Count; i++)
                    {
                        CityPoint a = wall.Outline[i], b = wall.Outline[(i + 1) % wall.Outline.Count];
                        double dd = CityGeometry.SegmentDistance(gate, a, b, out double t);
                        if (dd < best && CityPoint.Distance(a, b) > .1) { best = dd; nearest = CityPoint.Lerp(a, b, t); along = (b - a).Normalized; }
                    }
                    if (field.IsWater(nearest)) continue;
                    AddBuilding(BucketAt(nearest), gatehouse, P(nearest, 0), FacingInward(nearest, along, city.Site.Centre), unit, false);
                }
                for (int i = 0; i < wall.Outline.Count; i++)
                {
                    CityPoint a = wall.Outline[i], b = wall.Outline[(i + 1) % wall.Outline.Count];
                    double len = CityPoint.Distance(a, b); if (len < .5) continue;
                    CityPoint dir = (b - a).Normalized, side = dir.Perp;
                    int pieces = Math.Max(1, (int)Math.Round(len / piece));
                    for (int k = 0; k < pieces; k++)
                    {
                        CityPoint p = CityPoint.Lerp(a, b, (double)k / pieces), q = CityPoint.Lerp(a, b, (double)(k + 1) / pieces), mid = CityPoint.Lerp(p, q, .5);
                        bool gate = false; foreach (var gatePoint in wall.Gates) gate |= CityPoint.Distance(mid, gatePoint) < gateClear;
                        if (gate || field.IsWater(mid)) continue;
                        var bucket = BucketAt(mid);
                        float stretch = (float)(CityPoint.Distance(p, q) / piece);
                        AddModel(bucket, curtain, P(mid, 0), FacingInward(mid, dir, city.Site.Centre), new Vector3(unit * stretch, unit, unit));
                        float hw = stockade ? .3f : 2f;
                        var (wallCol, topCol) = ColoursOf(curtain);
                        Vector3 o = StageOrigin, p0 = o + P(p - side * hw, 0), p1 = o + P(p + side * hw, 0), q0 = o + P(q - side * hw, 0), q1 = o + P(q + side * hw, 0), up = Vector3.up * wallHeight;
                        Vector3 sideDir = new Vector3((float)side.X, 0, (float)side.Y);
                        bucket.ProxyBatch.Face(p0 + up, p1 + up, q1 + up, q0 + up, Vector3.up, topCol);
                        bucket.ProxyBatch.Face(p0, q0, q0 + up, p0 + up, -sideDir, wallCol);
                        bucket.ProxyBatch.Face(p1, q1, q1 + up, p1 + up, sideDir, wallCol);
                    }
                }
            }
            if (city.Station.HasValue)
            {
                double bearing = double.IsNaN(city.RailBearing) ? 0 : city.RailBearing;
                // the hall lies along the track, its entrance towards the town
                CityPoint along = CityPoint.FromAngle(bearing + Math.PI / 2), toTown = CityPoint.FromAngle(bearing + Math.PI);
                CityPoint at = city.Station.Value + toTown * 22;
                var bucket = BucketAt(at);
                var rot = Quaternion.LookRotation(new Vector3((float)-toTown.X, 0, (float)-toTown.Y), Vector3.up);
                AddBuilding(bucket, CityModernModels.Station(), P(at, 0), rot, 1f, false, 13);
            }
            foreach (var bucket in buckets.Values)
            {
                if (bucket.ProxyBatch.V.Count > 0)
                {
                    var mesh = bucket.ProxyBatch.ToMesh("CityView_Far"); meshes.Add(mesh); VertexCount += bucket.ProxyBatch.V.Count;
                    // vertices are already in world space, so the stand-in is not parented under the stage root
                    bucket.Proxy = new GameObject("CityViewFar") { layer = StageLayer, hideFlags = HideFlags.DontSave };
                    bucket.Proxy.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = bucket.Proxy.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = modelMaterial; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                    parts.Add(bucket.Proxy);
                }
                bucket.ProxyBatch = null;
                foreach (var kv in bucket.Models)
                    for (int i = 0; i < kv.Value.Count; i += 1023)
                    {
                        var chunk = new Matrix4x4[Math.Min(1023, kv.Value.Count - i)];
                        kv.Value.CopyTo(i, chunk, 0, chunk.Length);
                        bucket.Draws.Add((kv.Key, chunk)); ModelCount += chunk.Length;
                    }
                bucket.Models.Clear();
            }

            // start looking at the whole built-up area
            float reach = 300;
            foreach (var e in g.Edges)
                if (e.Alive && e.Class <= StreetClass.Arterial) reach = Mathf.Max(reach, (float)CityPoint.Distance(g.PA(e), city.Site.Centre));
            if (!keepCamera)
            {
                if (city.Contracts == null) Frame(Mathf.Min(reach, extent));
                else
                {
                    Frame((float)city.FrontageRadius);
                    distance = Mathf.Max(65f, (float)city.FrontageRadius * 3.85f);
                }
            }
            ModelCount += facilityDraws.Count;
        }

        Bucket BucketAt(CityPoint p)
        {
            int i = Mathf.FloorToInt((float)p.X / BucketSize), j = Mathf.FloorToInt((float)p.Y / BucketSize);
            long key = ((long)i << 32) ^ (uint)j;
            if (!buckets.TryGetValue(key, out var b))
                buckets[key] = b = new Bucket { Centre = StageOrigin + new Vector3((i + .5f) * BucketSize, 0, (j + .5f) * BucketSize) };
            return b;
        }

        void AddModel(Bucket bucket, Mesh mesh, Vector3 position, Quaternion rotation, float scale) => AddModel(bucket, mesh, position, rotation, Vector3.one * scale);

        // A model near the camera and its stand-in far away: same place, size and colours.
        void AddBuilding(Bucket bucket, Mesh mesh, Vector3 position, Quaternion rotation, float scale, bool gabled, float height = 0)
        {
            if (!mesh) return;
            var bounds = mesh.bounds; var (wall, roof) = ColoursOf(mesh);
            // models with a size of their own (the game's and the tribe's) are not all centred on their pivot:
            // stand the middle of what they cover on the spot the layout measured out for them
            if (height <= 0) position -= rotation * new Vector3(bounds.center.x, 0, bounds.center.z) * scale;
            AddModel(bucket, mesh, position, rotation, scale);
            var size = new Vector3(bounds.size.x * .94f, height > 0 ? height / scale : bounds.size.y * .94f, bounds.size.z * .94f);
            bucket.ProxyBatch.Block(Matrix4x4.TRS(StageOrigin + position, rotation, Vector3.one * scale), new Vector3(bounds.center.x, 0, bounds.center.z), size, gabled, wall, roof);
        }

        // The colours a model shows from afar: its walls and its roof, averaged by area.
        (Color32 wall, Color32 roof) ColoursOf(Mesh mesh)
        {
            if (meshColours.TryGetValue(mesh, out var have)) return have;
            var v = mesh.vertices; var c = mesh.colors32; var t = mesh.triangles;
            Vector3 wallSum = Vector3.zero, roofSum = Vector3.zero; float wallArea = 0, roofArea = 0;
            for (int i = 0; i + 2 < t.Length && c.Length == v.Length; i += 3)
            {
                Vector3 cross = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]); float area = cross.magnitude;
                if (area < 1e-8f) continue;
                Color32 col = c[t[i]]; var rgb = new Vector3(col.r, col.g, col.b);
                if (Mathf.Abs(cross.y) / area > .35f) { roofSum += rgb * area; roofArea += area; } else { wallSum += rgb * area; wallArea += area; }
            }
            Color32 Mean(Vector3 sum, float area, Color32 fallback) => area < 1e-6f ? fallback : new Color32((byte)(sum.x / area), (byte)(sum.y / area), (byte)(sum.z / area), 255);
            var wallCol = Mean(wallSum, wallArea, new Color32(200, 190, 175, 255));
            return meshColours[mesh] = (wallCol, Mean(roofSum, roofArea, wallCol));
        }

        void AddModel(Bucket bucket, Mesh mesh, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (!mesh) return;
            if (!bucket.Models.TryGetValue(mesh, out var list)) bucket.Models[mesh] = list = new List<Matrix4x4>();
            list.Add(Matrix4x4.TRS(StageOrigin + position, rotation, scale));
        }

        // One of the game's own building meshes for this city's culture (the simplified form, shared by every instance).
        Mesh GameMesh(TownBuildingKind kind, int variant)
        {
            if (kind != TownBuildingKind.Cottage) variant = 0;
            if (gameMeshes.TryGetValue((kind, variant), out var mesh) && mesh) return mesh;
            return gameMeshes[(kind, variant)] = GameMeshOf(kind, family, variant);
        }

        internal static Mesh GameMeshOf(TownBuildingKind kind, string family, int variant)
        {
            return TownArchitecture.StreetMesh(family,kind,kind == TownBuildingKind.Cottage ? variant : 0,true);
        }

        // The ground each model of this culture really covers, measured from the meshes (eaves, porches and all),
        // so the layout can set buildings out without one standing in another. Main thread only.
        internal static CitySizes MeasureModels(string family)
        {
            var sizes = new CitySizes();
            void Measure(CityBuildingKind kind, float scale, params Mesh[] meshes)
            {
                float w = 0, d = 0;
                foreach (var mesh in meshes) if (mesh) { w = Mathf.Max(w, mesh.bounds.size.x * scale); d = Mathf.Max(d, mesh.bounds.size.z * scale); }
                if (w > 0 && d > 0) sizes.Set(kind, w + .3, d + .3);
            }
            Mesh[] cottages = { GameMeshOf(TownBuildingKind.Cottage, family, 0), GameMeshOf(TownBuildingKind.Cottage, family, 1), GameMeshOf(TownBuildingKind.Cottage, family, 2) };
            Measure(CityBuildingKind.House, ModelScale, cottages);
            Measure(CityBuildingKind.Hall, ModelScale, GameMeshOf(TownBuildingKind.Hall, family, 0));
            Measure(CityBuildingKind.Market, ModelScale, GameMeshOf(TownBuildingKind.Market, family, 0));
            Measure(CityBuildingKind.Workshop, ModelScale, GameMeshOf(TownBuildingKind.Workshop, family, 0));
            Measure(CityBuildingKind.Granary, ModelScale, GameMeshOf(TownBuildingKind.Granary, family, 0));
            Measure(CityBuildingKind.Watchtower, ModelScale, GameMeshOf(TownBuildingKind.Watchtower, family, 0));
            if (TownArchitecture.CampWallStyle(family)) Measure(CityBuildingKind.Hut, ModelScale, cottages);
            else Measure(CityBuildingKind.Hut, 1, CityModernModels.Hut(family, 0), CityModernModels.Hut(family, 1), CityModernModels.Hut(family, 2));
            Measure(CityBuildingKind.Longhouse, 1, CityModernModels.Longhouse()); Measure(CityBuildingKind.Kiln, 1, CityModernModels.Kiln());
            Measure(CityBuildingKind.Pen, 1, CityModernModels.Pen()); Measure(CityBuildingKind.Store, 1, CityModernModels.Store());
            Measure(CityBuildingKind.Hearth, 1, CityModernModels.Hearth()); Measure(CityBuildingKind.Totem, 1, CityModernModels.Totem());
            return sizes;
        }

        // Wall pieces run along X with their outer face towards -Z: turn that face away from the city centre.
        static Quaternion FacingInward(CityPoint at, CityPoint along, CityPoint centre)
        {
            CityPoint inward = along.Perp;
            if (CityPoint.Dot(inward, centre - at) < 0) inward = inward * -1;
            return Quaternion.LookRotation(new Vector3((float)inward.X, 0, (float)inward.Y), Vector3.up);
        }

        // Park trees on a jittered grid inside the lot.
        void Trees(CityLot lot)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var p in lot.Outline) { minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
            const double step = 15;
            for (double y = Math.Floor(minY / step) * step; y <= maxY; y += step)
                for (double x = Math.Floor(minX / step) * step; x <= maxX; x += step)
                {
                    ulong h = CityRng.Hash(77, (long)Math.Round(x), (long)Math.Round(y));
                    var p = new CityPoint(x + ((h & 255) / 255.0 - .5) * 9, y + (((h >> 8) & 255) / 255.0 - .5) * 9);
                    if (((h >> 16) & 7) < 2 || !CityGeometry.Contains(lot.Outline, p)) continue;
                    float size = .8f + ((h >> 20) & 15) / 15f * .5f;
                    var bucket = BucketAt(p); var tree = CityModernModels.Tree((int)((h >> 24) % 3));
                    AddModel(bucket, tree, P(p, 0), Quaternion.Euler(0, (h >> 28) % 360, 0), size);
                    bucket.ProxyBatch.Cone(StageOrigin + P(p, 0), 2.6f * size, tree.bounds.size.y * size, ColoursOf(tree).roof);
                }
        }

        static int Rank(StreetClass c) => c == StreetClass.Expressway ? 4 : c == StreetClass.Arterial ? 3 : c == StreetClass.Trunk ? 2 : c == StreetClass.Street ? 1 : 0;

        static void Strip(Batch b, CityPoint from, CityPoint to, CityPoint side, float halfWidth, float y, Color32 col)
        {
            CityPoint o = side * halfWidth;
            b.Quad(P(from - o, y), P(from + o, y), P(to + o, y), P(to - o, y), col);
        }

        void Add(Batch batch, string name)
        {
            if (batch.V.Count == 0) return;
            var mesh = batch.ToMesh("CityView_" + name); meshes.Add(mesh); VertexCount += batch.V.Count;
            var go = new GameObject(name) { layer = StageLayer, hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            parts.Add(go);
        }

        void Clear()
        {
            foreach (var go in parts) { go.SetActive(false); Free(go); }
            foreach (var mesh in meshes) Free(mesh);
            pioneer = null; pioneerLane = null; paidSites = 0;
            facilityDraws.Clear(); parts.Clear(); meshes.Clear(); buckets.Clear(); gameMeshes.Clear(); meshColours.Clear(); BuildingCount = 0; VertexCount = 0; ModelCount = 0;
        }

        // ------------------------------------------------------------ camera

        public void Frame(float radius)
        {
            target = Vector2.zero; yaw = 0; pitch = 58f;
            distance = Mathf.Clamp(radius * 2.9f, 250f, 14000f);
        }

        public void Focus(CityBuilding building)
        {
            if (building == null) return;
            target = new Vector2((float)building.Centre.X, (float)building.Centre.Y);
            distance = Mathf.Clamp((float)Math.Max(building.Width, building.Depth) * 2.45f, 46, 195);
            yaw = 18f - (float)building.Axis.Angle * Mathf.Rad2Deg; pitch = 39f;
        }

        public void Orbit(float yawDegrees, float pitchDegrees)
        {
            yaw += yawDegrees; pitch = Mathf.Clamp(pitch + pitchDegrees, 18f, 89f);
        }

        // Drag the ground under the pointer: pixels are in render-texture pixels.
        public void Pan(Vector2 pixels)
        {
            float metresPerPixel = 2f * distance * Mathf.Tan(stageCam.fieldOfView * .5f * Mathf.Deg2Rad) / Mathf.Max(1, renderTexture.height);
            var rot = Quaternion.Euler(0, yaw, 0);
            Vector3 move = rot * new Vector3(-pixels.x, 0, pixels.y / Mathf.Max(.3f, Mathf.Sin(pitch * Mathf.Deg2Rad))) * metresPerPixel;
            target = new Vector2(Mathf.Clamp(target.x + move.x, -extent, extent), Mathf.Clamp(target.y + move.z, -extent, extent));
        }

        public void Zoom(float steps) => distance = Mathf.Clamp(distance * Mathf.Pow(.88f, steps), pioneer == null ? 120f : 20f, 14000f);

        public float Distance => distance;

        public void Tick()
        {
            if (disposed) return;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            Vector3 focus = StageOrigin + new Vector3(target.x, 0, target.y);
            stageCam.transform.SetPositionAndRotation(focus - rot * Vector3.forward * distance, rot);
            // keep the depth range tight so flat layers a few decimetres apart never flicker
            stageCam.nearClipPlane = Mathf.Max(2f, distance * .08f);
            stageCam.farClipPlane = distance * 4f + extent * 3f;
            // near the camera the real models, farther off the plain blocks
            Vector3 eye = stageCam.transform.position; int detailed = 0;
            foreach (var bucket in buckets.Values)
            {
                bool near = (bucket.Centre - eye).magnitude < DetailRange;
                if (bucket.Proxy && bucket.Proxy.activeSelf == near) bucket.Proxy.SetActive(!near);
                if (!near) continue;
                detailed++;
                foreach (var (mesh, matrices) in bucket.Draws)
                    Graphics.DrawMeshInstanced(mesh, 0, modelMaterial, matrices, matrices.Length, instanceBlock, ShadowCastingMode.Off, false, StageLayer, stageCam);
            }
            foreach (var draw in facilityDraws)
                Graphics.DrawMeshInstanced(draw.mesh, 0, modelMaterial, draw.matrix, 1, instanceBlock, ShadowCastingMode.Off, false, StageLayer, stageCam);
            if (pioneer != null) DrawPioneer();
            DetailedBuckets = detailed;
            stageCam.Render();
            Graphics.Blit(sceneTexture, renderTexture, resolveMaterial);
        }

        internal static void Free(UnityEngine.Object item)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(item);
            else UnityEngine.Object.DestroyImmediate(item);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Clear();
            if (renderTexture) { renderTexture.Release(); Free(renderTexture); }
            if (sceneTexture) { sceneTexture.Release(); Free(sceneTexture); }
            if (material) Free(material);
            if (modelMaterial) Free(modelMaterial);
            if (resolveMaterial) Free(resolveMaterial);
            if (root) Free(root);
        }
    }
}
