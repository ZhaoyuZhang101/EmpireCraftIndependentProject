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
    public sealed partial class CityViewStage : IDisposable
    {
        const int StageLayer = 28;
        static readonly Vector3 StageOrigin = new Vector3(0f, -30000f, 0f);
        const float StoreyHeight = 3.3f;

        static readonly Color32 Land = new Color32(244, 243, 239, 255), Urban = new Color32(234, 232, 225, 255), Water = new Color32(170, 218, 255, 255),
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
            List<Vector4> curves;
            public void Stamp(int first,Vector4 curve)
            {
                if(curve.y<=0)return;
                curves??=new List<Vector4>();
                while(curves.Count<first)curves.Add(default);
                while(curves.Count<V.Count)curves.Add(curve);
            }
            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(V); mesh.SetNormals(N); mesh.SetColors(C); mesh.SetTriangles(T, 0, true);
                if(curves!=null)
                {
                    while(curves.Count<V.Count)curves.Add(default);
                    mesh.SetUVs(1,curves);
                }
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        // A patch of the city: its buildings as instanced game models when the camera is near, as one cheap
        // mesh of plain blocks when it is far.
        sealed class Bucket
        {
            public Vector3 Centre; public GameObject Proxy; public LitBatch ProxyBatch = new LitBatch();
            public readonly Dictionary<Mesh,DrawGroup> Models=new();
            public readonly List<(Mesh mesh,Matrix4x4[] matrices,MaterialPropertyBlock timing,bool hero)> Draws=new();
            internal LitBatch Retiring;
            internal Mesh Past;
            internal Lift? Crane;
            internal Bounds Survey;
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
            PreparePreviewMaterial();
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
            Clear(city!=null && layout!=null);
            if (city == null || layout == null) return;
            family = string.IsNullOrEmpty(architectureFamily) ? "Huaxia" : architectureFamily;
            extent = (float)city.Site.HalfExtent;
            var field = city.Field; var g = city.Graph;
            StartPreview(city,layout);
            shade=new Silhouettes();

            // ground: one vertex every 20 m, coloured from the 10 m field
            var ground = new Batch();
            const float step = 20f; int n = Mathf.RoundToInt(extent * 2 / step) + 1;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    var p = new CityPoint(-extent + i * step, -extent + j * step);
                    int k = field.Index(new CityPoint(Math.Min(extent - 1, Math.Max(-extent + 1, p.X)), Math.Min(extent - 1, Math.Max(-extent + 1, p.Y))));
                    bool steep = k >= 0 && field.Steep[k];
                    ground.V.Add(P(p,0)); ground.C.Add(steep ? Hill : Land);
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
            bool grazing=city.Site.UnwalledVillage && city.Site.Trade==CountryTrade.Pasture;
            foreach (var face in layout.Ground) flats.Poly(face, .07f, Urban);
            foreach (var block in layout.Blocks) if(layout.PaveBlock(block))flats.Poly(block, .1f, Urban);
            foreach (var lot in layout.Lots)
            {
                if (lot.Zone == CityZone.Park)
                    flats.Poly(lot.Outline, .18f, grazing?new Color32(153,182,104,255):Park);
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
            var gravel=new Color32(228,214,181,255);
            foreach(var lawn in layout.Commons)
            {
                flats.Poly(lawn.Bound,.18f,Park);
                for(int i=1;i<lawn.Circuit.Length;i++)
                {
                    var a=lawn.Circuit[i-1];var b=lawn.Circuit[i];var u=(b-a).Normalized;
                    Strip(flats,a-u*.18,b+u*.18,u.Perp,.94f,.189f,gravel);
                }
                if(lawn.Pavilion is CityPoint roof)
                    Strip(flats,lawn.Centre,roof,lawn.Axis.Perp,.91f,.19f,gravel);
            }
            foreach(var path in layout.Greenways)
            for(int i=1;i<path.Length;i++)
            {
                var side=(path[i]-path[i-1]).Normalized.Perp;
                if(layout.IsResidentialWalk(path))
                    Strip(flats,path[i-1],path[i],side,3.8f,.174f,Park);
                Strip(flats,path[i-1],path[i],side,1.29f,.19f,gravel);
            }
            foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)
                if(b.FrontDoorReady)
                    Strip(flats,b.EntryKerb,b.FrontStep,b.Axis*-1,(float)b.EntryHalfWidth,.196f,gravel);
            Waterfront(flats,city);
            // A ditch and its openings follow the same measured bends as the
            // stockade. A daughter settlement has its own outward normals.
            var enclosures=CityStreetWallPlan.Build(city);
            foreach(var ring in enclosures)
                if(ring.Timber)
                    foreach(var s in ring.Spans)
                    {
                        if(s.Gate>=0 || layout.WallAt(s.Centre).TierOf(1)!=1)continue;
                        flats.Quad(P(s.Trace(0,1.5),.13f),P(s.Trace(1,1.5),.13f),
                            P(s.Trace(1,5),.13f),P(s.Trace(0,5),.13f),Ditch);
                    }
            // before the town is founded the roads are trodden tracks
            bool tracks = city.Era <= 1 && city.Contracts==null;

            // Fire lanes and traffic use the accepted graph. The brown
            // alignments beneath it are uncommissioned rights of way.
            foreach(var road in layout.UpgradeRoads)
            {
                var v=road.GradedEnd-road.A;
                if(v.Length<.1 || road.HalfWidth<=0)continue;
                bool compacted=road.Progress>=67;
                var colour=road.Bridge?new Color32(139,104,73,255):compacted?
                    new Color32(170,151,128,255):new Color32(199,170,129,255);
                Strip(flats,road.A,road.GradedEnd,v.Normalized.Perp,
                    (float)road.HalfWidth*(road.Bridge?.48f:compacted?.93f:.72f),road.Bridge?.55f:.19f,colour);
            }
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
                var (body, casing, y) = StreetPalette(e.Class,city.Era);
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
                var (body, _, y) = StreetPalette(kv.Value,city.Era);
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
                    int phase=Math.Max(b.Construction,b.Facility?.Construction??0);
                    if (phase > 0) paidSites++;
                    else if (city.Contracts == null || b.ContractIndex >= 0) count++;
                    var bucket = BucketAt(b.Centre);
                    Vector3 pos = P(b.Centre, 0);
                    var rot = Quaternion.LookRotation(new Vector3((float)-b.Axis.Y, 0, (float)b.Axis.X), Vector3.up);
                    if(phase>0 && b.Facility==null)
                    {
                        // Bucket the temporary storeys too. A whole district
                        // under renovation must not issue a draw per scaffold.
                        var job=b.Renovation;
                        var kind=job?.Target??b.Kind;
                        int levels=CityModernModels.WorkLevels(kind,job==null?b.Storeys:job.Floors(job.Published));
                        int section=job==null?LivingCitySurface.WorkSection(phase,(phase-.5f)/3,b.Demolishing):
                            job.Section(job.Published);
                        int era=b.UpgradeEra<0?city.Era:b.UpgradeEra;
                        var shell=CityModernModels.WorkShell(kind,levels,section,era>=4,true);
                        var sizes=new Vector3((float)b.Width/12,1,(float)b.Depth/10);
                        var basePoint=pos+Vector3.up*.12f;
                        AddModel(bucket,shell,basePoint,rot,sizes);
                        var bounds=Vector3.Scale(shell.bounds.size,sizes);
                        shade.Plot(basePoint,rot,bounds,default);
                        var tint=b.Demolishing?new Color32(155,119,97,255):new Color32(197,148,89,255);
                        bucket.ProxyBatch.Block(Matrix4x4.TRS(StageOrigin+basePoint,rot,Vector3.one),Vector3.zero,
                            bounds,false,tint,new Color32(190,181,168,255));
                        continue;
                    }
                    if (b.Facility != null)
                    {
                        var mesh = CityModernModels.Facility(b.Kind, b.Facility?.Tier ?? 1,
                            b.Facility?.Construction ?? b.Construction, family,
                            design:b.Kind==CityBuildingKind.House?
                                ResidentialStyle.Interior(CityLandmarkPlanner.DoorKey(city.Site.Seed,b.Centre),1):0);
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
                    FurnishPlot(city,bucket,b,rot);
                }
                if (lot.Zone == CityZone.Park && !grazing) Trees(lot,city,layout);
            }
            FurnishHeritage(city,layout);
            SealPreview();
            BuildingCount = count;

            FurnishEnclosures(enclosures,layout);
            FurnishRail();
            SealGroundShadows();
            foreach (var bucket in buckets.Values)
            {
                if (bucket.ProxyBatch.V.Count > 0)
                {
                    var mesh = bucket.ProxyBatch.ToMesh("CityView_Far"); meshes.Add(mesh); VertexCount += bucket.ProxyBatch.V.Count;
                    // vertices are already in world space, so the stand-in is not parented under the stage root
                    bucket.Proxy = new GameObject("CityViewFar") { layer = StageLayer, hideFlags = HideFlags.DontSave };
                    bucket.Proxy.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = bucket.Proxy.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = archive; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                    parts.Add(bucket.Proxy);
                }
                bucket.ProxyBatch = null;
                SealBucket(bucket);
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

        // Both detail levels and their ground shadows read the same ledger as
        // the live street. A single enclosure can have three different tiers.
        void FurnishEnclosures(List<CityStreetWallPlan> rings,CityLayout layout)
        {
            if(rings.Count==0)return;
            var region=CityStreetHouses.RegionOf(family);
            var (stone,baseStone,cap)=CityStreetRampartArt.Palette(region);
            var parts=new Dictionary<(WallPart? part,int tier),Mesh>();
            // A compact stone gate reuses the watch pier instead of a tower.
            Mesh GatePart(WallPart? part,int tier)
            {
                if(parts.TryGetValue((part,tier),out var mesh))return mesh;
                mesh=part.HasValue ? CityStreetRampartArt.Make(part.Value,tier,region,true) :
                    CityWatchArt.Build(WatchPiece.Pier,tier,region,true);
                meshes.Add(mesh);
                return parts[(part,tier)]=mesh;
            }
            foreach(var ring in rings)
            {
                int rated=ring.Timber?1:ring.Wall.Era>=3?3:2;
                var sweeps=new Dictionary<Bucket,CityWallSweep>();
                int n=ring.Spans.Count;
                for(int i=0;i<n;i++)
                {
                    var span=ring.Spans[i];
                    if(span.Gate>=0)continue;
                    var bucket=BucketAt(span.Centre);
                    if(!sweeps.TryGetValue(bucket,out var sweep))
                        sweeps.Add(bucket,sweep=new CityWallSweep(rated,region,true));
                    var course=layout.WallAt(span.Centre);
                    int tier=course.TierOf(rated);
                    bool Seal(CityStreetWallPlan.Span neighbour)
                    {
                        if(neighbour.Gate>=0)return true;
                        var adjacent=layout.WallAt(neighbour.Centre);
                        return adjacent.TierOf(rated)!=tier || adjacent.Height<course.Height;
                    }
                    bool start=Seal(ring.Spans[(i+n-1)%n]),end=Seal(ring.Spans[(i+1)%n]);
                    sweep.Add(ring.Spans,i,start,end,course);
                    float height=CityStreetRampartArt.Height(tier)*course.Height;
                    float half=tier==1?.31f:CityStreetRampartArt.Width(tier)*.5f;
                    var wallCol=CityStreetCraft.Ink(tier==1?0x795236:height<1.075f?baseStone:stone);
                    var topCol=CityStreetCraft.Ink(tier==1?0xb88853:cap);
                    var p0=StageOrigin+P(span.Trace(0,-half),0);
                    var p1=StageOrigin+P(span.Trace(0,half),0);
                    var q0=StageOrigin+P(span.Trace(1,-half),0);
                    var q1=StageOrigin+P(span.Trace(1,half),0);
                    var up=Vector3.up*height;
                    var outward=P(span.Outside,0);
                    var along=P(span.B-span.A,0);
                    shade.Project(P(span.A,0),P(span.B,0),height,default);
                    var proxy=bucket.ProxyBatch;
                    proxy.Face(p0+up,p1+up,q1+up,q0+up,Vector3.up,topCol);
                    proxy.Face(p0,q0,q0+up,p0+up,-outward,wallCol);
                    proxy.Face(p1,q1,q1+up,p1+up,outward,wallCol);
                    if(start)proxy.Face(p0,p1,p1+up,p0+up,-along,wallCol);
                    if(end)proxy.Face(q0,q1,q1+up,q0+up,along,wallCol);
                }
                foreach(var pair in sweeps)
                {
                    var mesh=pair.Value.Finish();
                    meshes.Add(mesh);
                    AddModel(pair.Key,mesh,Vector3.zero,Quaternion.identity,1f);
                }
                foreach(var gate in ring.Portals)
                {
                    var bucket=BucketAt(gate.Centre);
                    var at=P(gate.Centre,(float)layout.BridgeHeight(gate.Centre));
                    var rot=Quaternion.LookRotation(-P(gate.Outside,0),Vector3.up);
                    var course=layout.WallAt(gate.Centre);
                    int tier=course.TierOf(rated);
                    bool wood=tier==1,frame=course.FramedGate;
                    float height=CityStreetRampartArt.Height(tier),depth=CityStreetRampartArt.Width(tier);
                    float width=(float)gate.Width,stretch=width/(wood?5.5f:8.4f);
                    var gateway=GatePart(frame?WallPart.GateFrame:WallPart.Gate,tier);
                    AddModel(bucket,gateway,at,rot,new Vector3(stretch,1,1));
                    if(!frame && gateNation?.City!=null)
                        AddGateStandard(bucket,GatePart(WallPart.Standard,tier),at,rot,tier,region);
                    var timber=CityStreetCraft.Ink(0x795236);
                    var board=CityStreetCraft.Ink(0xb88853);
                    var wallCol=wood?timber:CityStreetCraft.Ink(frame?baseStone:stone);
                    var topCol=wood?board:CityStreetCraft.Ink(cap);
                    // The temporary gantry supports the full-clearance lintel
                    // independently of the stone courses under construction.
                    float lintel=wood?(frame?4.42f:4.33f):height+(frame?1.14f:1.1f);
                    if(frame)
                    {
                        for(int side=-1;side<=1;side+=2)
                        for(int face=-1;face<=1;face+=2)
                        {
                            var foot=at+rot*new Vector3(side*(width*.5f+.31f*stretch),0,face*(depth*.5f+.195f));
                            var size=new Vector3(.37f*stretch,lintel+.57f,.32f);
                            Block(foot,size,false,timber,board);
                            shade.Plot(foot,rot,size,default);
                        }
                        Block(at+Vector3.up*lintel,new Vector3(width+1.88f*stretch,.62f,depth+1.01f),false,timber,board);
                    }
                    else
                    {
                        Block(at+Vector3.up*lintel,new Vector3(width+.7f,gateway.bounds.max.y-lintel,
                            wood?2.4f:depth+.8f),true,wallCol,topCol);
                        shade.Plot(at,rot,new Vector3(width,gateway.bounds.max.y,depth+.6f),default);
                    }
                    if(wood && frame)continue;
                    var pier=wood?null:GatePart(frame?WallPart.GatePierCourse:gate.Compact?(WallPart?)null:WallPart.GateTower,tier);
                    float half=wood?.49f*stretch:gate.Compact?.63f:2.46f;
                    float rise=wood?4.9f:frame?(height+1.55f)*course.Height:pier.bounds.max.y;
                    var pierSize=new Vector3(2*half,rise,wood?1.86f:gate.Compact?3.5f:depth+3);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var foot=at+rot*(Vector3.right*(sign*(width*.5f+half)));
                        if(!wood)AddModel(bucket,pier,foot,rot,frame?pierSize:Vector3.one);
                        Block(foot,pierSize,false,wallCol,topCol);
                        shade.Plot(foot,rot,pierSize,default);
                    }
                    void Block(Vector3 foot,Vector3 size,bool gabled,Color32 side,Color32 top)=>
                        bucket.ProxyBatch.Block(Matrix4x4.TRS(StageOrigin+foot,rot,Vector3.one),
                            Vector3.zero,size,gabled,side,top);
                }
            }
        }

        Bucket BucketAt(CityPoint p)
        {
            int i = Mathf.FloorToInt((float)p.X / BucketSize), j = Mathf.FloorToInt((float)p.Y / BucketSize);
            long key = ((long)i << 32) ^ (uint)j;
            if (!buckets.TryGetValue(key, out var b))
            {
                Vector3 at=StageOrigin+new Vector3((i+.5f)*BucketSize,0,(j+.5f)*BucketSize);
                buckets[key]=b=new Bucket{Centre=at,Survey=new Bounds(at+Vector3.up*14,new Vector3(BucketSize+34,35,BucketSize+34))};
            }
            return b;
        }

        void AddModel(Bucket bucket, Mesh mesh, Vector3 position, Quaternion rotation, float scale) => AddModel(bucket, mesh, position, rotation, Vector3.one * scale);

        // The colours a model shows from afar: its walls and its roof, averaged by area.
        (Color32 wall, Color32 roof) ColoursOf(Mesh mesh)
        {
            if (meshColours.TryGetValue(mesh, out var have)) return have;
            if(!mesh.isReadable)return meshColours[mesh]=(new Color32(195,185,167,255),new Color32(111,110,107,255));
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

        void AddModel(Bucket bucket,Mesh mesh,Vector3 position,Quaternion rotation,Vector3 scale,Vector4 curve=default)
        {
            if(!mesh)return;
            if(!bucket.Models.TryGetValue(mesh,out var group))bucket.Models[mesh]=group=new DrawGroup();
            var matrix=Matrix4x4.TRS(StageOrigin+position,rotation,scale);
            group.Push(matrix,curve);
            if(mesh==siteKit)return;
            var box=mesh.bounds;
            var size=Vector3.Scale(box.size,scale);
            float radial=Mathf.Sqrt(size.x*size.x+size.z*size.z);
            float allowance=curve.y>0?24:0;
            bucket.Survey.Encapsulate(new Bounds(matrix.MultiplyPoint3x4(box.center),
                new Vector3(radial+allowance,size.y+allowance*2,radial+allowance)));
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

        // Layout workers must only see complete tables. One step touches one
        // Unity prototype on the main thread, including the eaves and porches.
        internal sealed class ModelSurvey
        {
            readonly CitySizes sizes=new CitySizes();
            readonly IEnumerator<(CityBuildingKind kind, Mesh mesh, float scale)> models;
            CityBuildingKind? group;
            float width,depth;

            internal ModelSurvey(string family) => models=Prototypes(family);

            static IEnumerator<(CityBuildingKind,Mesh,float)> Prototypes(string family)
            {
                for(int i=0;i<3;i++)
                    yield return (CityBuildingKind.House,GameMeshOf(TownBuildingKind.Cottage,family,i),ModelScale);
                yield return (CityBuildingKind.Hall,GameMeshOf(TownBuildingKind.Hall,family,0),ModelScale);
                yield return (CityBuildingKind.Market,GameMeshOf(TownBuildingKind.Market,family,0),ModelScale);
                yield return (CityBuildingKind.Workshop,GameMeshOf(TownBuildingKind.Workshop,family,0),ModelScale);
                yield return (CityBuildingKind.Granary,GameMeshOf(TownBuildingKind.Granary,family,0),ModelScale);
                yield return (CityBuildingKind.Watchtower,GameMeshOf(TownBuildingKind.Watchtower,family,0),ModelScale);
                bool camp=TownArchitecture.CampWallStyle(family);
                for(int i=0;i<3;i++)
                    yield return camp ? (CityBuildingKind.Hut,GameMeshOf(TownBuildingKind.Cottage,family,i),ModelScale)
                                      : (CityBuildingKind.Hut,CityModernModels.Hut(family,i),1f);
                yield return (CityBuildingKind.Longhouse,CityModernModels.Longhouse(family,0,false),1f);
                yield return (CityBuildingKind.Kiln,CityModernModels.Kiln(),1f);
                yield return (CityBuildingKind.Pen,CityModernModels.Pen(),1f);
                yield return (CityBuildingKind.Store,CityModernModels.Store(),1f);
                yield return (CityBuildingKind.Hearth,CityModernModels.Hearth(),1f);
                yield return (CityBuildingKind.Totem,CityModernModels.Totem(),1f);
            }

            internal CitySizes Advance(long deadline,int limit)
            {
                do
                {
                    if(!models.MoveNext())
                    {
                        models.Dispose();
                        return sizes;
                    }
                    var (kind,mesh,scale)=models.Current;
                    if(kind!=group){group=kind;width=depth=0;}
                    if(mesh)
                    {
                        var span=mesh.bounds.size;
                        width=Mathf.Max(width,span.x*scale);
                        depth=Mathf.Max(depth,span.z*scale);
                        if(width>0 && depth>0)sizes.Set(kind,width+.3,depth+.3);
                    }
                }while(--limit>0 && System.Diagnostics.Stopwatch.GetTimestamp()<deadline);
                return null;
            }
        }

        internal static CitySizes MeasureModels(string family)
            => new ModelSurvey(family).Advance(long.MaxValue,int.MaxValue);

        // Park trees on a jittered grid inside the lot.
        void Trees(CityLot lot,CityGrowth city,CityLayout layout)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var p in lot.Outline) { minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
            const double step = 15;
            for (double y = Math.Floor(minY / step) * step; y <= maxY; y += step)
                for (double x = Math.Floor(minX / step) * step; x <= maxX; x += step)
                {
                    ulong h = CityRng.Hash(77, (long)Math.Round(x), (long)Math.Round(y));
                    var p = new CityPoint(x + ((h & 255) / 255.0 - .5) * 9, y + (((h >> 8) & 255) / 255.0 - .5) * 9);
                    if (((h >> 16) & 7) < 2 || !CityGeometry.Contains(lot.Outline, p) ||
                        layout.HeritageObstructs(p,2) || city.Graph.InPaving(p,2) ||
                        railway?.TreeConflict(new Vector2((float)p.X,(float)p.Y),7)==true) continue;
                    float size = .8f + ((h >> 20) & 15) / 15f * .5f;
                    var bucket = BucketAt(p); var tree = CityModernModels.Tree((int)((h >> 24) % 3));
                    AddModel(bucket, tree, P(p, 0), Quaternion.Euler(0, (h >> 28) % 360, 0), size);
                    shade.Plot(P(p,0),Quaternion.identity,new Vector3(3.4f,tree.bounds.size.y,3.4f)*size,default);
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

        void Clear(bool keepHistory=false)
        {
            ForgetPreview(keepHistory);
            gateStandard=null;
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

        public void Zoom(float steps) => distance = Mathf.Clamp(distance * Mathf.Pow(.88f, steps), pioneer == null ? 46f : 20f, 14000f);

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
            GeometryUtility.CalculateFrustumPlanes(stageCam,planes);
            AdvancePreview();
            UpdateGateStandards();
            foreach(var bucket in buckets.Values)LandscapePass(bucket,eye,ref detailed);
            FlushCranes();
            PanoramaTrain();
            foreach (var draw in facilityDraws)
                Graphics.DrawMeshInstanced(draw.mesh, 0, modelMaterial, draw.matrix, 1, instanceBlock, ShadowCastingMode.Off, false, StageLayer, stageCam);
            if (pioneer != null) DrawPioneer();
            DetailedBuckets = detailed;
            // A panorama is nested in the world/UI pass. Blit changes the
            // active target, including when this preview closes in this tick.
            var previous=RenderTexture.active;
            try
            {
                stageCam.Render();
                Graphics.Blit(sceneTexture, renderTexture, resolveMaterial);
            }
            finally { RenderTexture.active=previous; }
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
            if(stageCam)stageCam.targetTexture=null;
            if(RenderTexture.active==renderTexture || RenderTexture.active==sceneTexture)RenderTexture.active=null;
            if (renderTexture) { renderTexture.Release(); Free(renderTexture); }
            if (sceneTexture) { sceneTexture.Release(); Free(sceneTexture); }
            if (material) Free(material);
            if (modelMaterial) Free(modelMaterial);
            if(panorama)Free(panorama);
            if(shadowInk)Free(shadowInk);
            if(archive)Free(archive);
            if(scaffold)Free(scaffold);
            if (resolveMaterial) Free(resolveMaterial);
            if (root) Free(root);
        }
    }
}
