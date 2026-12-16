using System;
using System.Collections.Generic;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Orbis.Flat
{
    // The width of a cartographic line is measured in display pixels. Its centre follows
    // the same geographic projection as terrain and picking, throughout the sphere-to-chart fold.
    internal sealed class EmpireRoadOverlay : IDisposable
    {
        const CameraEvent DrawEvent = CameraEvent.AfterForwardAlpha;
        static readonly float[] HalfWidths = { 0, .74f, .92f, 1.05f, 1.2f, 1.4f, 1.9f, .95f, .68f, .8f };
        readonly Camera camera;
        readonly Material material;
        readonly Mesh mesh;
        readonly CommandBuffer draw;
        readonly EmpireRoadChart chart = new EmpireRoadChart();
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector4> distances = new List<Vector4>();
        readonly List<Vector2> outlines = new List<Vector2>();
        readonly List<Color32> colours = new List<Color32>();
        readonly List<int> indices = new List<int>();
        Vector2[] projected = Array.Empty<Vector2>();
        int[] projectionStamps = Array.Empty<int>();
        int generation, networkVersion, territoryVersion, wildernessVersion;
        EmpireWorld chartWorld;
        EmpireWorld activeWorld;
        FlatMapRenderer activeMap;
        FlatScrollNavigator activeNav;
        bool activeAll, activeEditing;
        FlatScrollNavigator lastNavigator;
        int lastSurface, lastCoverage;
        bool lastAll, attached, viewValid;
        float lastSpin, lastPixels, lastMorph, nextTerritoryRefresh;
        Matrix4x4 lastView, lastProjection;
        Rect lastRect;
        Vector2 lastCentre;
        internal int ProjectionBuilds { get; private set; }

        internal EmpireRoadOverlay(Camera camera)
        {
            this.camera = camera;
            var shader = Resources.Load<Shader>("EmpireCraft/Shaders/EmpireRoadOverlay");
            if (!shader) throw new InvalidOperationException("Missing EmpireCraft road overlay shader.");
            material = new Material(shader) { name = "EmpireCraft road map ink", hideFlags = HideFlags.DontSave };
            mesh = new Mesh { name = "EmpireCraft projected roads", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            draw = new CommandBuffer { name = "EmpireCraft road overlay" };
            Camera.onPreCull += BeforeCamera;
        }

        internal void Show(EmpireWorld w, FlatMapRenderer map, FlatScrollNavigator nav, bool allRoads, bool editing = false)
        {
            if (w == null || w != EmpireWorld.Current || (map.InSettlementDetail && !editing)) { Hide(); return; }
            activeWorld = w; activeMap = map; activeNav = nav; activeAll = allRoads; activeEditing = editing;
            float now = Time.unscaledTime;
            bool wildChanged = RoadNetwork.TrailTileIds.Count != 0 && !EmpireSimulation.InMonth(w) &&
                (territoryVersion != w.TerritoryRevision || wildernessVersion != WildernessSystem.Version) && now >= nextTerritoryRefresh;
            if (chartWorld != w || networkVersion != RoadNetwork.Version || wildChanged)
            {
                chart.Collect(w);
                chartWorld = w; networkVersion = RoadNetwork.Version;
                territoryVersion = w.TerritoryRevision; wildernessVersion = WildernessSystem.Version;
                nextTerritoryRefresh = now + 2f;
                if (chart.Points.Count > projected.Length)
                {
                    projected = new Vector2[chart.Points.Count];
                    projectionStamps = new int[projected.Length];
                }
                viewValid = false;
            }
            var rect = camera.pixelRect;
            var view = camera.worldToCameraMatrix; var projection = camera.projectionMatrix;
            var centre = nav.CenterTile;
            if (!viewValid || lastNavigator != nav || lastSurface != nav.TownSurfaceRevision ||
                lastCoverage != map.RoadCoverageRevision || lastAll != allRoads || !lastView.Equals(view) ||
                !lastProjection.Equals(projection) || lastRect != rect || !lastCentre.Equals(centre) ||
                lastSpin != nav.DisplaySpin || lastPixels != nav.PixelsPerTile || lastMorph != nav.Morph)
            {
                lastNavigator = nav; lastSurface = nav.TownSurfaceRevision; lastCoverage = map.RoadCoverageRevision;
                lastAll = allRoads; lastView = view; lastProjection = projection; lastRect = rect; lastCentre = centre;
                lastSpin = nav.DisplaySpin; lastPixels = nav.PixelsPerTile; lastMorph = nav.Morph;
                Project(w, map, nav, rect, allRoads);
                viewValid = true;
            }
            if (indices.Count == 0) { Detach(); return; }
            if (!attached) { camera.AddCommandBuffer(DrawEvent, draw); attached = true; }
        }

        void BeforeCamera(Camera drawing)
        {
            // A capture, resized viewport or second render can bind a different projection
            // after the game update. The normal cached view makes this check allocation-free.
            if (drawing == camera && activeWorld != null && activeMap && activeNav)
                Show(activeWorld,activeMap,activeNav,activeAll,activeEditing);
        }

        internal void Hide()
        {
            activeWorld = null; activeMap = null; activeNav = null;
            Detach();
        }

        void Detach()
        {
            if (attached && camera) camera.RemoveCommandBuffer(DrawEvent, draw);
            attached = false;
        }

        void Project(EmpireWorld w, FlatMapRenderer map, FlatScrollNavigator nav, Rect rect, bool allRoads)
        {
            vertices.Clear(); distances.Clear(); outlines.Clear(); colours.Clear(); indices.Clear();
            if (++generation == 0) { Array.Clear(projectionStamps,0,projectionStamps.Length); generation = 1; }
            float scale = nav.PixelsPerTile;
            float minor = allRoads ? 1 : Mathf.SmoothStep(0,1,Mathf.InverseLerp(5,12,scale));
            float weight = Mathf.Lerp(.9f,1.08f,Mathf.InverseLerp(5,45,scale));
            // Clip distant blocks before projecting any individual vertex on a local chart.
            // The oblique camera, relief displacement and the entire block get a conservative margin.
            double radius = .10 + chart.MaxBlockRadius + rect.size.magnitude * 2 * Math.PI / (w.Width * Math.Max(1,scale));
            if (nav.IsGlobe) radius = Math.PI*.5 + chart.MaxBlockRadius;
            bool cull = !nav.IsAtlas && !nav.IsTransitioning && radius < Math.PI;
            double limit = Math.Cos(Math.Min(Math.PI,radius));
            var up = nav.IsGlobe ? nav.GlobeViewerDirection : nav.LocalFrame.Up;
            foreach (var block in chart.Blocks)
            {
                if (cull && PlanetVector.Dot(block.Centre,up) < limit) continue;
                foreach (var stroke in block.Strokes)
                {
                    // Coverage belongs only to spans which really projected a physical mesh.
                    // Its owner releases it in the same frame that the mesh disappears.
                    if (map.HasProjectedRoad(stroke.Tile)) continue;
                    float opacity = EmpireRoadChart.Major(stroke.Kind) ? 1 : minor;
                    if (opacity < .015f) continue;
                    Vector2 a = ScreenPoint(stroke.A,nav); Vector2 b = ScreenPoint(stroke.B,nav);
                    if (!FMath.Finite(a.x) || !FMath.Finite(b.x)) continue;
                    if (Mathf.Max(a.x,b.x) < rect.xMin-5 || Mathf.Min(a.x,b.x) > rect.xMax+5 ||
                        Mathf.Max(a.y,b.y) < rect.yMin-5 || Mathf.Min(a.y,b.y) > rect.yMax+5) continue;
                    // The atlas chooses the nearest copy of each coordinate. Never connect
                    // endpoints on opposite copies across a wrapped sheet.
                    if (nav.IsAtlas && (b-a).sqrMagnitude > scale*scale*16) continue;
                    var ink = EmpireRoadChart.Colours[(int)stroke.Kind];
                    ink.a = (byte)Mathf.RoundToInt(ink.a * opacity);
                    float half = HalfWidths[(int)stroke.Kind] * weight;
                    float casing = stroke.Kind >= EmpireRoadInk.Post && stroke.Kind <= EmpireRoadInk.Silk ? .62f : 0;
                    // 丝路画成紫边、中间一道素绢色的绸带(用户 2026-12-10 "丝绸之路的颜色真的好容易和战线搞混")
                    AddStroke(a,b,rect,half,casing,ink,stroke.Kind == EmpireRoadInk.Silk ? 1 : 0);
                }
            }
            mesh.Clear();
            draw.Clear();
            if (indices.Count != 0)
            {
                mesh.SetVertices(vertices); mesh.SetColors(colours);
                mesh.SetUVs(0,distances); mesh.SetUVs(1,outlines);
                mesh.SetTriangles(indices,0,false);
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 8);
                // All casings precede all fills, including at junctions or changes of grade.
                draw.DrawMesh(mesh,Matrix4x4.identity,material,0,0);
                draw.DrawMesh(mesh,Matrix4x4.identity,material,0,1);
            }
            ProjectionBuilds++;
        }

        Vector2 ScreenPoint(int point, FlatScrollNavigator nav)
        {
            if (projectionStamps[point] == generation) return projected[point];
            var place = chart.Points[point];
            Vector2 result;
            // Labels stay away from the limb. Roads terminate at the horizon on the same
            // displaced triangles as the ground, including during the globe-to-flat transition.
            if (nav.TryProjectLocationToWorld(place,out var p,.012f))
            {
                Vector3 screen = camera.WorldToScreenPoint(p);
                result = screen.z > 0 && FMath.Finite(screen.x) && FMath.Finite(screen.y)
                    ? new Vector2(screen.x,screen.y) : new Vector2(float.NaN,0);
            }
            else result = new Vector2(float.NaN,0);
            projectionStamps[point] = generation;
            return projected[point] = result;
        }

        void AddStroke(Vector2 a, Vector2 b, Rect rect, float half, float casing, Color32 ink, float ribbon = 0)
        {
            Vector2 direction = b-a;
            float length = direction.magnitude;
            direction = length > .001f ? direction/length : Vector2.right;
            var normal = new Vector2(-direction.y, direction.x);
            float margin = half+casing+1;
            int first = vertices.Count;
            void Corner(float along, float side)
            {
                var p = a + direction*along + normal*side;
                vertices.Add(new Vector3((p.x-rect.xMin)*2/rect.width-1,(p.y-rect.yMin)*2/rect.height-1,0));
                distances.Add(new Vector4(along,side,length,half));
                outlines.Add(new Vector2(casing,ribbon));
                colours.Add(ink);
            }
            Corner(-margin,-margin); Corner(length+margin,-margin);
            Corner(-margin,margin); Corner(length+margin,margin);
            indices.Add(first); indices.Add(first+1); indices.Add(first+2);
            indices.Add(first+2); indices.Add(first+1); indices.Add(first+3);
        }

        public void Dispose()
        {
            Camera.onPreCull -= BeforeCamera;
            Hide();
            draw.Release();
            if (Application.isPlaying) { Object.Destroy(mesh); Object.Destroy(material); }
            else { Object.DestroyImmediate(mesh); Object.DestroyImmediate(material); }
        }
    }
}
