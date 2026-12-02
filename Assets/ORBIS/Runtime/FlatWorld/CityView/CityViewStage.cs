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

        readonly GameObject root;
        readonly Camera stageCam;
        readonly RenderTexture renderTexture;
        readonly Material material;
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
            stageCam.backgroundColor = new Color(.80f, .87f, .93f, 1f);
            stageCam.cullingMask = 1 << StageLayer;
            stageCam.fieldOfView = 34f;
            stageCam.targetTexture = renderTexture;
            material = new Material(Resources.Load<Shader>("ORBIS/CityView")) { hideFlags = HideFlags.DontSave };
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

        public void Load(CityGrowth city, CityLayout layout)
        {
            Clear();
            if (city == null || layout == null) return;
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
            foreach (var block in layout.Blocks) flats.Poly(block, .1f, Urban);
            foreach (var lot in layout.Lots)
            {
                if (lot.Zone == CityZone.Park) flats.Poly(lot.Outline, .18f, Park);
                else if (lot.Frontage) flats.Poly(lot.Outline, .1f, Urban);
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
                var (body, casing, y) = RoadStyle(e.Class);
                float hw = (float)CityStreetGraph.HalfWidth(e.Class);
                if (e.Class != StreetClass.Lane) Strip(flats, a, b, side, hw + 2.2f, y - .08f, casing);
                Strip(flats, a, b, side, hw, y, body);
                foreach (int node in new[] { e.A, e.B })
                    if (!nodeClass.TryGetValue(node, out var have) || Rank(e.Class) > Rank(have)) nodeClass[node] = e.Class;
            }
            foreach (var kv in nodeClass)
            {
                if (kv.Value == StreetClass.Lane) continue;
                var (body, _, y) = RoadStyle(kv.Value);
                float r = (float)CityStreetGraph.HalfWidth(kv.Value);
                Vector3 c = P(g.P(kv.Key), y + .01f); int i0 = flats.V.Count;
                flats.V.Add(c); flats.C.Add(body);
                for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4; flats.V.Add(c + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)); flats.C.Add(body); }
                for (int k = 0; k < 8; k++) { flats.T.Add(i0); flats.T.Add(i0 + 1 + k); flats.T.Add(i0 + 1 + (k + 1) % 8); }
            }
            Add(flats, "BlocksAndStreets");

            // houses: roof in the zone colour, walls shaded by which way they face
            var houses = new Batch(); int count = 0;
            var sun = new Vector2(-.55f, -.83f);
            foreach (var lot in layout.Lots)
            {
                Color32 baseCol = ZoneColour(lot.Zone);
                foreach (var b in lot.Buildings)
                {
                    var fp = b.Footprint; if (fp == null || fp.Length < 3) continue;
                    count++;
                    float tint = .96f + (((uint)count * 2654435761u >> 24) & 31) / 31f * .07f;
                    float h = Mathf.Max(1, b.Storeys) * StoreyHeight + (lot.Zone == CityZone.Old ? 1.2f : 0f);
                    houses.Poly(fp, h, Shade(baseCol, tint));
                    bool ccw = CityGeometry.SignedArea(fp) > 0;
                    for (int i = 0; i < fp.Length; i++)
                    {
                        CityPoint p = fp[i], q = fp[(i + 1) % fp.Length];
                        CityPoint outward = (q - p).Normalized.Perp * (ccw ? -1 : 1);
                        float facing = Mathf.Max(0, (float)(outward.X * sun.x + outward.Y * sun.y));
                        houses.Quad(P(p, 0), P(q, 0), P(q, h), P(p, h), Shade(baseCol, tint * (.66f + .22f * facing)));
                    }
                }
            }
            BuildingCount = count;
            Add(houses, "Houses");

            // standing walls with gaps at the gates, and the station
            var extras = new Batch();
            foreach (var wall in city.Walls)
            {
                if (wall.Demolished || wall.Outline == null) continue;
                for (int i = 0; i < wall.Outline.Count; i++)
                {
                    CityPoint a = wall.Outline[i], b = wall.Outline[(i + 1) % wall.Outline.Count];
                    double len = CityPoint.Distance(a, b); if (len < .5) continue;
                    CityPoint dir = (b - a).Normalized, side = dir.Perp;
                    for (double s = 0; s < len; s += 12)
                    {
                        CityPoint p = a + dir * s, q = a + dir * Math.Min(len, s + 12), mid = CityPoint.Lerp(p, q, .5);
                        bool gate = false; foreach (var gatePoint in wall.Gates) gate |= CityPoint.Distance(mid, gatePoint) < 16;
                        bool water = field.IsWater(mid);
                        if (gate || water) continue;
                        const float hw = 3f, top = 9f;
                        Vector3 p0 = P(p - side * hw, 0), p1 = P(p + side * hw, 0), q0 = P(q - side * hw, 0), q1 = P(q + side * hw, 0), up = Vector3.up * top;
                        extras.Quad(p0 + up, p1 + up, q1 + up, q0 + up, WallTop);
                        extras.Quad(p0, q0, q0 + up, p0 + up, WallSide);
                        extras.Quad(p1, q1, q1 + up, p1 + up, Shade(WallSide, .86f));
                        extras.Quad(p0, p1, p1 + up, p0 + up, WallSide);
                        extras.Quad(q0, q1, q1 + up, q0 + up, WallSide);
                    }
                }
            }
            if (city.Station.HasValue)
            {
                var quad = CityGeometry.Quad(city.Station.Value, CityPoint.FromAngle(double.IsNaN(city.RailBearing) ? 0 : city.RailBearing + Math.PI / 2), 60, 14);
                extras.Poly(quad, 9, StationCol);
                for (int i = 0; i < 4; i++) extras.Quad(P(quad[i], 0), P(quad[(i + 1) % 4], 0), P(quad[(i + 1) % 4], 9), P(quad[i], 9), Shade(StationCol, .8f));
            }
            Add(extras, "WallsAndStation");

            // start looking at the whole built-up area
            float reach = 300;
            foreach (var e in g.Edges)
                if (e.Alive && e.Class <= StreetClass.Arterial) reach = Mathf.Max(reach, (float)CityPoint.Distance(g.PA(e), city.Site.Centre));
            Frame(Mathf.Min(reach, extent));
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
            foreach (var go in parts) UnityEngine.Object.Destroy(go);
            foreach (var mesh in meshes) UnityEngine.Object.Destroy(mesh);
            parts.Clear(); meshes.Clear(); BuildingCount = 0; VertexCount = 0;
        }

        // ------------------------------------------------------------ camera

        public void Frame(float radius)
        {
            target = Vector2.zero; yaw = 0; pitch = 58f;
            distance = Mathf.Clamp(radius * 2.9f, 250f, 14000f);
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

        public void Zoom(float steps) => distance = Mathf.Clamp(distance * Mathf.Pow(.88f, steps), 120f, 14000f);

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
            stageCam.Render();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Clear();
            if (renderTexture) { renderTexture.Release(); UnityEngine.Object.Destroy(renderTexture); }
            if (material) UnityEngine.Object.Destroy(material);
            if (root) UnityEngine.Object.Destroy(root);
        }
    }
}
