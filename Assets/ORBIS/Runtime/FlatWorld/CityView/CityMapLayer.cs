using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// The towns on the world map as flat street maps (the look of an online map) instead of enlarged models:
    /// each visible town's grown street plan is painted to a picture and laid on the terrain over the ground the
    /// town covers. Far away the built-up area and main roads show; close in, every street and house outline.
    /// Growing and painting run on worker threads; a town shows once its picture is ready.
    /// A town under attack is drawn the same way with the siege marked on it: the besiegers' lines, the battered
    /// and breached stretches of the wall fought over, the outer walls already lost. While the siege lasts the
    /// grown town is kept, so each change is only painted again, not grown again.
    /// </summary>
    internal sealed class CityMapLayer : IDisposable
    {
        // the near picture of the closest town is doubled when it is large and the camera is right over it
        const int FarSize = 512, NearSize = 2048, NearSizeClose = 4096, Grid = 24, MaxNear = 4, MaxTasks = 2;
        const int PioneerFarSize = 96, PioneerNearSize = 256;
        static readonly long SurveyBudgetTicks = Math.Max(1L, System.Diagnostics.Stopwatch.Frequency * 2 / 1000);
        const float NearFrom = .10f, NearFull = .22f;   // pixels per city metre at which the near picture fades in

        sealed class Painted { public byte[] Far, Near; public float Half; public int Era, Step, NearSize; public long Siege, Works; public List<(CityPoint at, float half, byte[] rgba)> Outposts; public CityViewResult Result; public Exception Error; }

        sealed class Entry
        {
            public TownSite Site; public int Era = -1, Step = -1; public bool WantNear;
            public Task<Painted> Task; public int TaskEra, TaskStep; public int LiveEra, ShownEra = -1; public int NearSize, TaskNearSize;
            public Texture2D Far, Near; public float Half;
            public GameObject Go; public Mesh Mesh; public Material Mat;
            public int Revision = -1; public float MeshHalf; public float LastSeen, NextCheck; public bool Failed;
            public int[] History;
            public CitySiegeMarks Marks; public long Siege, TaskSiege, ShownSiege;
            public CityViewResult Kept; public int KeptEra, KeptStep;
            public CityFacilitySnapshot Facilities; public long TaskWorks, ShownWorks, KeptWorks;
            public CityViewTerrain.Survey Survey;
            public List<Entry> Outposts; public CityPoint? Centre;
            public bool PioneerMode;
            public PioneerCityFootprint Pioneer;
            public int PioneerRevision = -1, PioneerBuildings = -1, PioneerConstruction = -1;
        }

        readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        readonly Dictionary<string, CitySizes> sizes = new Dictionary<string, CitySizes>();
        readonly Transform parent;
        readonly Shader shader;
        readonly List<int> evict = new List<int>();
        static readonly int FarId = Shader.PropertyToID("_Far"), NearId = Shader.PropertyToID("_Near"), BlendId = Shader.PropertyToID("_Blend");
        readonly List<Task> workers = new(MaxTasks);

        public CityMapLayer(Transform parent)
        {
            this.parent = parent;
            shader = Resources.Load<Shader>("ORBIS/FlatWorld/CityMap");
            if (!shader) throw new InvalidOperationException("Missing ORBIS/FlatWorld/CityMap shader.");
        }

        // For looking ahead in tests and screenshots: draw every town as it would be at this stage (-1 = as it is).
        internal static int PreviewEra = -1;
        // Likewise: draw every town as if under this siege.
        internal static CitySiegeMarks PreviewSiege;
        internal long ShownSiege(int siteKey) => entries.TryGetValue(siteKey, out var e) && e.Far ? e.ShownSiege : 0;
        // What the siege has done to a town in view (null in peace), as last asked.
        internal CitySiegeMarks SiegeOf(int siteKey) => entries.TryGetValue(siteKey, out var e) ? e.Marks : null;
        internal int ShownEra(int siteKey) => entries.TryGetValue(siteKey, out var e) && e.Far ? e.ShownEra : -1;

        internal bool Ready(int siteKey) => entries.TryGetValue(siteKey, out var e) && e.Far && e.Go && e.Go.activeInHierarchy &&
            e.Mesh && e.Mesh.subMeshCount > 0 && e.Mesh.GetIndexCount(0) > 0;
        internal bool HasNear(int siteKey) => Ready(siteKey) && NearSizeOf(siteKey) != 0 && entries[siteKey].Task == null;
        internal int NearSizeOf(int siteKey)
        {
            if (!entries.TryGetValue(siteKey, out var e) || !e.Go || !e.Go.activeInHierarchy) return 0;
            if (e.PioneerMode) return e.Far && e.Far.width >= PioneerNearSize ? e.Far.width : 0;
            return e.Near ? e.NearSize : 0;
        }
        internal int Count => entries.Count;
        internal int PioneerBuildingCount(int siteKey) => entries.TryGetValue(siteKey, out var e) ? e.PioneerBuildings : -1;
        internal int PioneerConstructionCount(int siteKey) => entries.TryGetValue(siteKey, out var e) ? e.PioneerConstruction : -1;

        // How many screen pixels one city metre takes at this zoom.
        public static float PixelsPerMetre(FlatScrollNavigator nav, TownSite site, float tileAngle) =>
            nav.PixelsPerTile * CityViewTerrain.TownMetresPerCityMetre * site.Scale / tileAngle;

        public void Draw(FlatScrollNavigator nav, IReadOnlyList<TownSite> visible, Func<TownSite, TownSettlement> state, IReadOnlyList<TownSite> all,
            Func<TownSite, bool> hidden, Func<TownSite, CitySiegeMarks> siege, float tileAngle, float now)
        {
            workers.RemoveAll(task => task.IsCompleted);
            bool usedSurveyBudget = false;
            for (int rank = 0; rank < visible.Count; rank++)
            {
                var site = visible[rank];
                if (site.Scale <= 0) continue;
                var town = state(site);
                bool pioneer = town.PioneerFounded && PreviewEra < 0;
                if (!entries.TryGetValue(site.Key, out var e) || e.PioneerMode != pioneer)
                {
                    if (e != null) Release(e);
                    entries[site.Key] = e = new Entry { Site = site, PioneerMode = pioneer };
                }
                if (e.Site != site && !TownDemoView.SameGround(e.Site, site)) e.Revision = -1;
                e.Site = site; e.LastSeen = now;
                float ppm = PixelsPerMetre(nav, site, tileAngle);
                bool wantNear = rank < MaxNear && ppm > NearFrom * .7f;
                if (pioneer)
                {
                    e.Marks = PreviewSiege ?? siege?.Invoke(site);
                    if (hidden != null && hidden(site)) { if (e.Go && e.Go.activeSelf) e.Go.SetActive(false); continue; }
                    e.ShownSiege = e.Marks?.Signature ?? 0;
                    e.ShownEra = CityViewBuilder.EraOf(site);
                    var footprint = PioneerCityFootprint.For(town);
                    int size = wantNear ? PioneerNearSize : PioneerFarSize;
                    if (e.Pioneer != footprint || e.PioneerRevision != footprint.MapRevision || !e.Far || e.Far.width < size)
                    {
                        e.Far = Upload(e.Far, footprint.Paint(size), size, site.Name + " 建设地块");
                        e.Pioneer = footprint; e.PioneerRevision = footprint.MapRevision;
                        e.PioneerBuildings = footprint.Buildings;
                        e.PioneerConstruction = footprint.Construction;
                        e.Half = footprint.HalfExtent / CityViewTerrain.TownMetresPerCityMetre;
                        if (e.Mat) { e.Mat.SetTexture(FarId, e.Far); e.Mat.SetTexture(NearId, e.Far); }
                    }
                    EnsureMesh(e, nav, tileAngle);
                    if (!e.Go.activeSelf) e.Go.SetActive(true);
                    e.Mat.SetFloat(BlendId, 0);
                    FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial, e.Mat);
                    continue;
                }
                // more than about two metres to a texel under the camera: paint the closest town finer
                int nearSize = wantNear && rank == 0 && e.Half > 0 && ppm * e.Half * 2 / NearSize > 1.6f ? NearSizeClose : NearSize;

                // what stage and size is the town at now? (asked every couple of seconds; it also records its history)
                if (now >= e.NextCheck)
                {
                    e.NextCheck = now + 2f + (site.Key & 7) * .13f;
                    e.LiveEra = CityViewBuilder.EraOf(site);
                    e.Era = PreviewEra >= 0 ? Mathf.Max(e.LiveEra, PreviewEra) : e.LiveEra;
                    e.History = CityViewBuilder.History(site, e.LiveEra);
                    e.Step = e.History[6];
                    e.Marks = PreviewSiege ?? siege?.Invoke(site);
                    e.Siege = e.Marks?.Signature ?? 0;
                    e.Facilities = e.Era == e.LiveEra ? CityFacilitySnapshot.Capture(site, town, false) : null;
                    if (e.Marks == null && e.Task == null && e.ShownSiege == 0) e.Kept = null;
                }
                if (e.Survey != null && !e.Survey.Matches(town))
                {
                    // The detached worker only owns its old snapshot and still counts against MaxTasks.
                    // Keep displaying the previous picture until the replacement is complete.
                    e.Survey = null; e.Task = null; e.Kept = null;
                    e.TaskStep = e.KeptStep = -1; e.Failed = false;
                }
                if (e.Task != null && e.Task.IsCompleted) Finish(e);
                bool stale = !e.Far || e.TaskEra != e.Era || e.TaskStep != e.Step || e.TaskSiege != e.Siege || e.TaskWorks != (e.Facilities?.Signature ?? 0) || wantNear && !e.Near && !e.WantNear || wantNear && nearSize > e.TaskNearSize;
                if (e.Task == null && stale && !e.Failed && e.History != null && workers.Count < MaxTasks && !usedSurveyBudget)
                {
                    usedSurveyBudget = true;
                    e.Survey ??= new CityViewTerrain.Survey(town, CityViewTerrain.MapHalfExtent);
                    if (e.Survey.Advance(System.Diagnostics.Stopwatch.GetTimestamp() + SurveyBudgetTicks))
                        Start(e, town, all, wantNear, nearSize);
                }
                if (!e.Far || hidden != null && hidden(site)) { if (e.Go && e.Go.activeSelf) e.Go.SetActive(false); continue; }
                EnsureMesh(e, nav, tileAngle);
                if (!e.Go.activeSelf) e.Go.SetActive(true);
                if (e.Outposts != null)
                    foreach (var outpost in e.Outposts)
                    {
                        EnsureMesh(outpost, nav, tileAngle, e.Go.transform);
                        FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial, outpost.Mat);
                    }
                e.Mat.SetFloat(BlendId, e.Near ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(NearFrom, NearFull, ppm)) : 0);
                FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial, e.Mat);
            }
            // forget towns long out of view, and the near pictures of all but the closest few
            evict.Clear();
            int near = 0;
            foreach (var pair in entries)
            {
                var e = pair.Value;
                if (now - e.LastSeen > 20f && (e.Task == null || e.Task.IsCompleted)) { evict.Add(pair.Key); continue; }
                if (now - e.LastSeen > .5f && e.Go && e.Go.activeSelf) e.Go.SetActive(false);
                if (e.Near) near++;
            }
            foreach (int key in evict) { Release(entries[key]); entries.Remove(key); }
            if (near > MaxNear + 2)
                foreach (var e in entries.Values)
                    if (e.Near && now - e.LastSeen > 1f) { UnityEngine.Object.Destroy(e.Near); e.Near = null; e.WantNear = false; if (e.Mat) e.Mat.SetTexture(NearId, e.Far); }
        }

        void Start(Entry e, TownSettlement town, IReadOnlyList<TownSite> all, bool wantNear, int nearSize)
        {
            e.TaskNearSize = wantNear ? nearSize : 0;
            var site = e.Site;
            string family = site.ArchitectureFamily ?? site.Family ?? "";
            if (!sizes.TryGetValue(family, out var modelSizes)) sizes[family] = modelSizes = CityViewStage.MeasureModels(family);
            var citySite = CityViewBuilder.MakeSite(site, town, all, e.Survey.Terrain);
            int era = e.Era, step = e.Step; string name = site.Name;
            var plan = CityViewBuilder.Plan(e.History, e.LiveEra, era);
            e.TaskEra = era; e.TaskStep = step; e.WantNear = wantNear; e.TaskSiege = e.Siege;
            var marks = e.Marks; long signature = e.Siege;
            var facilities = e.Facilities;
            long works = e.TaskWorks = facilities?.Signature ?? 0;
            var kept = e.Kept != null && e.KeptEra == era && e.KeptStep == step && e.KeptWorks == works ? e.Kept : null;
            e.Task = Task.Run(() =>
            {
                var painted = new Painted { Era = era, Step = step, NearSize = nearSize, Siege = signature, Works = works };
                try
                {
                    var result = kept ?? CityViewBuilder.Grow(citySite, name, plan, modelSizes, facilities?.Plots);
                    if (result.Error != null) throw result.Error;
                    if (marks != null) painted.Result = result;
                    double half = CityMapRaster.Extent(result.City);
                    painted.Half = (float)half;
                    foreach (var work in result.Layout.Facilities)
                    {
                        if (Math.Max(Math.Abs(work.Centre.X), Math.Abs(work.Centre.Y)) + work.Width < half) continue;
                        painted.Outposts ??= new List<(CityPoint, float, byte[])>();
                        float radius = (float)Math.Max(work.Width, work.Depth);
                        painted.Outposts.Add((work.Centre, radius,
                            Premultiply(CityMapRaster.Render(result.City, result.Layout, 96, radius, true, outpost: work))));
                    }
                    painted.Far = Premultiply(CityMapRaster.Render(result.City, result.Layout, FarSize, half, false, marks));
                    if (wantNear) painted.Near = Premultiply(CityMapRaster.Render(result.City, result.Layout, nearSize, half, true, marks));
                }
                catch (Exception ex) { painted.Error = ex; }
                return painted;
            });
            workers.Add(e.Task);
        }

        static byte[] Premultiply(byte[] rgba)
        {
            for (int k = 0; k < rgba.Length; k += 4)
            {
                int a = rgba[k + 3];
                if (a == 255) continue;
                rgba[k] = (byte)(rgba[k] * a / 255); rgba[k + 1] = (byte)(rgba[k + 1] * a / 255); rgba[k + 2] = (byte)(rgba[k + 2] * a / 255);
            }
            return rgba;
        }

        void Finish(Entry e)
        {
            var task = e.Task; e.Task = null;
            var painted = task.Status == TaskStatus.RanToCompletion ? task.Result : new Painted { Error = task.Exception };
            if (painted.Error != null || painted.Far == null)
            {
                e.Failed = true;
                Debug.LogWarning($"City map of {e.Site.Name} could not be drawn: {painted.Error?.GetBaseException().Message}");
                return;
            }
            try
            {
                if (painted.Era != e.Era || painted.Step != e.Step || painted.Works != (e.Facilities?.Signature ?? 0)) return;
                if (e.Near && painted.Near == null && (e.ShownEra != painted.Era || e.ShownWorks != painted.Works || e.ShownSiege != painted.Siege || e.KeptStep != painted.Step))
                { UnityEngine.Object.Destroy(e.Near); e.Near = null; e.WantNear = false; }
                e.ShownEra = painted.Era; e.ShownSiege = painted.Siege; e.ShownWorks = e.KeptWorks = painted.Works;
                if (e.Outposts != null) { foreach (var patch in e.Outposts) Release(patch); e.Outposts.Clear(); }
                if (painted.Outposts != null)
                    foreach (var source in painted.Outposts)
                    {
                        e.Outposts ??= new List<Entry>();
                        e.Outposts.Add(new Entry { Site = e.Site, Centre = source.at, Half = source.half,
                            Far = Upload(null, source.rgba, 96, e.Site.Name + " worksite") });
                    }
                e.Kept = painted.Result; e.KeptEra = painted.Era; e.KeptStep = painted.Step;
                e.Half = painted.Half;
                e.Far = Upload(e.Far, painted.Far, FarSize, e.Site.Name + " far");
                if (painted.Near != null) { e.Near = Upload(e.Near, painted.Near, painted.NearSize, e.Site.Name + " near"); e.NearSize = painted.NearSize; }
                if (e.Mat) { e.Mat.SetTexture(FarId, e.Far); e.Mat.SetTexture(NearId, e.Near ? e.Near : e.Far); }
            }
            catch (Exception ex)
            {
                e.Failed = true;
                Debug.LogWarning($"City map of {e.Site.Name} could not be shown: {ex.Message}");
            }
        }

        static Texture2D Upload(Texture2D texture, byte[] rgba, int size, string name)
        {
            if (!texture || texture.width != size)
            {
                if (texture) UnityEngine.Object.Destroy(texture);
                texture = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
                { name = "City map " + name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            }
            // the picture is the top level only; the smaller levels are made from it
            texture.SetPixelData(rgba, 0);
            texture.Apply(true, false);
            return texture;
        }

        // A grid over the ground the picture covers, every vertex set on the drawn terrain.
        void EnsureMesh(Entry e, FlatScrollNavigator nav, float tileAngle, Transform drawParent = null)
        {
            if (!e.Go)
            {
                e.Go = new GameObject("城市平面图 " + e.Site.Name, typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                e.Go.transform.SetParent(drawParent ? drawParent : parent, false);
                e.Go.layer = parent.gameObject.layer;
                e.Mesh = new Mesh { name = "City map " + e.Site.Name, hideFlags = HideFlags.DontSave };
                e.Mesh.MarkDynamic();
                e.Mat = new Material(shader) { name = "City map " + e.Site.Name, hideFlags = HideFlags.DontSave };
                e.Mat.SetTexture(FarId, e.Far); e.Mat.SetTexture(NearId, e.Near ? e.Near : e.Far);
                e.Go.GetComponent<MeshFilter>().sharedMesh = e.Mesh;
                var renderer = e.Go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = e.Mat; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                e.Revision = -1;
            }
            if (e.Revision == nav.TownSurfaceRevision && Mathf.Approximately(e.MeshHalf, e.Half)) return;
            e.Revision = nav.TownSurfaceRevision; e.MeshHalf = e.Half;
            int grid = e.Centre.HasValue ? 3 : e.Pioneer == null ? Grid : Mathf.Clamp(Mathf.CeilToInt(e.Pioneer.HalfExtent / 3), 3, Grid);
            int n = grid + 1;
            var vertices = new Vector3[n * n]; var normals = new Vector3[n * n]; var uv = new Vector2[n * n]; var ok = new bool[n * n];
            var inverse = parent.worldToLocalMatrix;
            float lift = Mathf.Clamp(tileAngle * .0016f, 1.0e-6f, .00009f);
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int k = j * n + i;
                    var centre = e.Centre ?? default;
                    var metres = new Vector2((float)centre.X - e.Half + 2 * e.Half * i / grid,
                        (float)centre.Y - e.Half + 2 * e.Half * j / grid) * CityViewTerrain.TownMetresPerCityMetre;
                    var loc = e.Site.Offset(metres);
                    var radial = PlanetCoordinateSystem.SurfaceNormal(loc);
                    normals[k] = new Vector3((float)radial.X, (float)radial.Y, (float)radial.Z);
                    uv[k] = new Vector2((float)i / grid, (float)j / grid);
                    if (!nav.TryTownSurface(loc, out var ground, out var orientation)) continue;
                    vertices[k] = inverse.MultiplyPoint3x4(ground + orientation * (Vector3.up * lift));
                    ok[k] = true;
                }
            var triangles = new List<int>(grid * grid * 6);
            for (int j = 0; j < grid; j++)
                for (int i = 0; i < grid; i++)
                {
                    int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
                    if (!ok[a] || !ok[b] || !ok[c] || !ok[d]) continue;
                    triangles.Add(a); triangles.Add(c); triangles.Add(d); triangles.Add(a); triangles.Add(d); triangles.Add(b);
                }
            e.Mesh.Clear();
            e.Mesh.vertices = vertices; e.Mesh.normals = normals; e.Mesh.uv = uv;
            e.Mesh.SetTriangles(triangles, 0, true);
        }

        public void Hide()
        {
            foreach (var e in entries.Values) if (e.Go && e.Go.activeSelf) e.Go.SetActive(false);
        }

        static void Release(Entry e)
        {
            if (e.Outposts != null) foreach (var patch in e.Outposts) Release(patch);
            if (e.Go) { e.Go.SetActive(false); UnityEngine.Object.Destroy(e.Go); }
            if (e.Mesh) UnityEngine.Object.Destroy(e.Mesh);
            if (e.Mat) UnityEngine.Object.Destroy(e.Mat);
            if (e.Far) UnityEngine.Object.Destroy(e.Far);
            if (e.Near) UnityEngine.Object.Destroy(e.Near);
        }

        public void Dispose()
        {
            foreach (var e in entries.Values) Release(e);
            entries.Clear();
            workers.Clear();
        }
    }
}
