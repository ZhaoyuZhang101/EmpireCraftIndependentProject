using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>
    /// The towns on the world map as flat street maps (the look of an online map) instead of enlarged models:
    /// each visible town's grown street plan is painted to a picture and laid on the terrain over the ground the
    /// town covers. Both resolutions preserve the same rooftops and streets. Mips handle the distance.
    /// Growing and painting run on worker threads; a town shows once its picture is ready.
    /// A town under attack is drawn the same way with the siege marked on it: the besiegers' lines, the battered
    /// and breached stretches of the wall fought over, the outer walls already lost. While the siege lasts the
    /// grown town is kept, so each change is only painted again, not grown again.
    /// </summary>
    internal sealed partial class CityMapLayer : IDisposable
    {
        // One reusable local detail window supplements the near pictures for the closest town.
        const int FarSize = CityMapRaster.OverviewSize, NearSize = 2048, Grid = 24, MaxNear = 4, MaxTasks = 2;
        const int PioneerFarSize = 96, PioneerNearSize = 256;
        static readonly long SurveyBudgetTicks = Math.Max(1L, System.Diagnostics.Stopwatch.Frequency * 2 / 1000);
        const float NearFrom = .10f, NearFull = .22f;   // pixels per city metre at which the near picture fades in

        sealed class Painted { public CitySite SurveyedSite; public bool NearOnly; public int Built = -1, Building = -1; public CityStreetAccess Access; public CityParcelIndex Paving; public byte[] Far, Near; public int FarPixels = FarSize; public float Half; public int Era, Step, NearSize; public long Siege, Works; public List<(CityPoint at, float half, byte[] rgba)> Outposts; public CityViewResult Result; public Exception Error; }

        // One writer. Survey publishes the immutable road graph, parcels and
        // version keys to a speculative CPU bake. Ready additionally publishes
        // the first raster. Only Finish may read the large near raster.
        sealed class FirstSheet { public volatile Painted Survey,Ready; }

        // A finished upload relinquishes its CPU image. One spare per common
        // resolution bounds idle storage to 27.25 MiB, shared with the moving window.
        // Workers take exclusive ownership; an in-flight strip never returns here.
        sealed class RasterBuffers
        {
            byte[] far, blocks, district, near;

            public byte[] Take(int size)
            {
                if (size == NearSize) return Interlocked.Exchange(ref near, null);
                if (size == FarSize) return Interlocked.Exchange(ref far, null);
                if (size == CityMapRaster.BlockSize) return Interlocked.Exchange(ref blocks, null);
                if (size == CityMapRaster.DistrictSize) return Interlocked.Exchange(ref district, null);
                return null;
            }

            public void Return(byte[] pixels)
            {
                if (pixels == null) return;
                if (pixels.Length == NearSize * NearSize * 4) Interlocked.CompareExchange(ref near, pixels, null);
                else if (pixels.Length == FarSize * FarSize * 4) Interlocked.CompareExchange(ref far, pixels, null);
                else if (pixels.Length == CityMapRaster.BlockSize * CityMapRaster.BlockSize * 4) Interlocked.CompareExchange(ref blocks, pixels, null);
                else if (pixels.Length == CityMapRaster.DistrictSize * CityMapRaster.DistrictSize * 4) Interlocked.CompareExchange(ref district, pixels, null);
            }

            public void Clear()
            {
                Interlocked.Exchange(ref near, null);
                Interlocked.Exchange(ref far, null);
                Interlocked.Exchange(ref blocks, null);
                Interlocked.Exchange(ref district, null);
            }
        }

        readonly RasterBuffers buffers = new RasterBuffers();

        // One spare plan for the town just outside the four near sheets. A worker
        // writes only its own slot. Replacing the slot also releases a superseded
        // result, even if its completed map stays offscreen until eviction.
        sealed class EdgePlan { public CityViewResult Result; }
        EdgePlan edgePlan;
        Entry edgeTown;

        EdgePlan ReserveEdge(Entry e, CityViewResult plan = null)
        {
            edgeTown = e;
            return edgePlan = new EdgePlan { Result = plan };
        }

        void ClearEdge()
        {
            edgeTown = null;
            edgePlan = null;
        }

#if UNITY_EDITOR
        // Optional wall-clock breakdown for a single publication. Keep the
        // token private to its own worker if a terrain revision supersedes it.
        internal static bool MeasurePublications {get;set;}
        sealed class Publication
        {
            readonly System.Diagnostics.Stopwatch watch=System.Diagnostics.Stopwatch.StartNew();
            internal double Age=>watch.Elapsed.TotalMilliseconds;
            internal double Survey,Ground,Launch,Worker,Layout,Index,First,Paint,Publish;
            internal double RailStart,RailEnd,RailCpu,RailPeak;
            internal int RailChecks,SiteBuilds,ModelBatches;
            internal double ModelCpu,ModelPeak;
            internal bool ModelStart;
            internal EmpireCraft.Core.PolityFlags.Picture Flag;
            internal double FlagMs;
        }
#endif

        sealed class Entry
        {
#if UNITY_EDITOR
            public Publication Pending,Last;
#endif
            public CityStreetAccess Access, Registered;
            public CityParcelIndex Paving;
            public CityRoadCover Cover;
            public TownSite Site; public int Era = -1, Step = -1; public bool WantNear;
            public bool Capital, TaskCapital;
            public Task<Painted> Task; public int TaskEra, TaskStep; public int LiveEra, ShownEra = -1; public int NearSize, TaskNearSize;
            public Texture2D Far;
            public Texture Near;
            public CityMapTextureUpload Upload;
            public FirstSheet Initial;
            public bool PublishedFirstFar;
            public float RetryAfter;
            public float Half, BoundHalf;
            public GameObject Go; public MeshFilter Filter; public FlatScrollNavigator.CityDrape Terrain; public Mesh Mesh; public Material Mat;
            public MeshRenderer Renderer;
            public float SceneryWeight = 1, PaperWeight = 1, Blend, StreetFade = -1;
            public int Revision = -1; public DrapeGrid Grid; public float LastSeen, NextCheck; public bool Failed;
            public int[] History;
            public int UpgradeRevision=-1, WorksPhase, PostStamp;
            public UrbanSurvey? PublicSurvey;
            public CityUpgradeDrawing Blueprints;
            public CitySiegeMarks Marks; public long Siege, TaskSiege, ShownSiege;
            public CityViewResult Kept; public int KeptEra, KeptStep;
            public FarmSheet Fields,TaskFields,ShownFields;
            public CityPoint[] OpenOutlets,TaskOutlets,ShownOutlets;
            public int LastPreview=int.MinValue;
            public CityFacilitySnapshot Facilities; public long TaskWorks, ShownWorks, KeptWorks;
            public CityViewTerrain.Survey Survey;
            public CitySite SurveyedSite;
            public List<Entry> Outposts; public CityPoint? Centre;
            public bool PioneerMode;
            public int LastPaid = -1, LastPaidSites = -1;
            public PioneerCityFootprint Pioneer;
            public int PioneerRevision = -1, PioneerBuildings = -1, PioneerConstruction = -1;
        }

        // Geographic coordinates, UVs and lighting normals belong to the town. Only the
        // projected positions and the faces touching the edge of the map follow the camera.
        sealed class DrapeGrid
        {
            public readonly float Half;
            public readonly int Cells;
            public readonly PlanetVector[] Directions;
            public readonly Vector3[] Vertices, Normals;
            public readonly Vector2[] UV;
            public readonly bool[] Valid;
            public readonly List<int> Triangles;

            public DrapeGrid(Entry entry, int cells)
            {
                Half = entry.Half;
                Cells = cells;
                int width = cells + 1, count = width * width;
                Directions = new PlanetVector[count];
                Vertices = new Vector3[count];
                Normals = new Vector3[count];
                UV = new Vector2[count];
                Valid = new bool[count];
                Triangles = new List<int>(cells * cells * 6);
                var centre = entry.Centre ?? default;
                for (int y = 0; y < width; y++)
                for (int x = 0; x < width; x++)
                {
                    int k = y * width + x;
                    var metres = new Vector2((float)centre.X - Half + 2 * Half * x / cells,
                        (float)centre.Y - Half + 2 * Half * y / cells) * CityViewTerrain.TownMetresPerCityMetre;
                    var direction = PlanetCoordinateSystem.SurfaceNormal(entry.Site.Offset(metres));
                    Directions[k] = direction;
                    Normals[k] = new Vector3((float)direction.X, (float)direction.Y, (float)direction.Z);
                    UV[k] = new Vector2((float)x / cells, (float)y / cells);
                }
            }

            public void UpdateTriangles()
            {
                Triangles.Clear();
                for (int y = 0; y < Cells; y++)
                for (int x = 0; x < Cells; x++)
                {
                    int a = y * (Cells + 1) + x, b = a + 1, c = a + Cells + 1, d = c + 1;
                    if (!Valid[a] || !Valid[b] || !Valid[c] || !Valid[d]) continue;
                    Triangles.Add(a); Triangles.Add(c); Triangles.Add(d);
                    Triangles.Add(a); Triangles.Add(d); Triangles.Add(b);
                }
            }
        }

        readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        readonly Dictionary<string, CitySizes> sizes = new Dictionary<string, CitySizes>();
        readonly Dictionary<string, CityViewStage.ModelSurvey> measurements = new();
        readonly Transform parent;
        readonly Shader shader;
        readonly List<int> evict = new List<int>();
        readonly List<Entry> sheets = new List<Entry>();
        static readonly int FarId = Shader.PropertyToID("_Far"), NearId = Shader.PropertyToID("_Near"), BlendId = Shader.PropertyToID("_Blend");
        static readonly int SceneryWeightId = Shader.PropertyToID("_ParchmentSceneryWeight");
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
        // A click on an actual siege may occur between cartographic
        // surveys. Refresh the live wall ledger even if an older sheet is
        // still being painted. Normal sheet invalidation handles the rest.
        internal void RefreshSiege(int siteKey,CitySiegeMarks marks)
        {
            if(!entries.TryGetValue(siteKey,out var entry))return;
            entry.Marks=marks;
            entry.Siege=marks?.Signature??0;
            entry.NextCheck=0;
        }

        internal CitySiegeMarks SiegeOf(int siteKey) => entries.TryGetValue(siteKey, out var e) ? e.Marks : null;
        internal int ShownEra(int siteKey) => entries.TryGetValue(siteKey, out var e) && e.Far ? e.ShownEra : -1;

        internal bool Ready(int siteKey) => entries.TryGetValue(siteKey, out var e) && e.Far && e.Go && e.Go.activeInHierarchy &&
            e.Filter && e.Filter.sharedMesh && e.Filter.sharedMesh.subMeshCount > 0 && e.Filter.sharedMesh.GetIndexCount(0) > 0;
        internal bool HasNear(int siteKey) => Ready(siteKey) && NearSizeOf(siteKey) != 0 && entries[siteKey].Task == null;
        internal int NearSizeOf(int siteKey)
        {
            if (!entries.TryGetValue(siteKey, out var e) || !e.Go || !e.Go.activeInHierarchy) return 0;
            if (e.PioneerMode) return e.Far && e.Far.width >= PioneerNearSize ? e.Far.width : 0;
            return e.Near ? e.NearSize : 0;
        }
        internal int Count => entries.Count;
        internal int StreetRevision { get; private set; }

        internal void Surroundings(PlanetLocation centre,double angle,
            List<(TownSite site, CityStreetAccess access)> result)
        {
            foreach (var e in entries.Values)
            {
                var access=e.Access;
                if(access==null || e.Site.Scale<=0) continue;
                if (TownRoadNetwork.Separation(centre,e.Site.Location)>angle+access.ObstacleRadius*e.Site.Scale) continue;
                bool found=false;
                foreach(var old in result)
                    if (old.site.Key==e.Site.Key) { found=true; break; }
                if (!found) result.Add((e.Site,access));
            }
        }
        internal bool HasPublishedStreets(int key) => entries.TryGetValue(key, out var e) &&
            !e.PioneerMode && (e.Failed || e.Far && e.ShownEra >= 0 && e.Access?.Pioneer == false);
        internal CityStreetAccess Access(int key) =>
            entries.TryGetValue(key,out var e) ? e.Access : null;
        internal float StreetRadius(int key) =>
            entries.TryGetValue(key,out var e) && !e.PioneerMode && e.Half>0 ? 1.25f*e.Half : 0;

        // This is deliberately separate from StreetPlan. A worker may start
        // on buffers, but must not put anything on screen or change the town
        // until the paper map publishes this same layout and access index.
        internal CityViewResult PendingStreets(int key,out CityParcelIndex parcels)
        {
            parcels=null;
            if(!entries.TryGetValue(key,out var e) || e.PioneerMode || e.Far ||
               e.Initial?.Survey is not Painted p || !MatchesDrawing(e,p))return null;
            if(p.Era>=5)parcels=p.Access.Parcels;
            return p.Result;
        }

        // The drawing and the 3D renderer share this exact completed survey. Never expose a
        // worker's partly grown streets, nor the next preview behind an older map picture.
        internal CityViewResult StreetPlan(int key)
        {
            if (!entries.TryGetValue(key, out var e) || e.PioneerMode || !e.Far || !e.Go ||
                !e.Go.activeSelf || e.Kept == null || e.ShownEra != e.KeptEra || e.ShownWorks != e.KeptWorks) return null;
            return e.Kept;
        }

        // A township at the edge of a close-up shares the same depth and lighting
        // pass. Limit these static neighbours to the plans already in the near cache.
        internal void Neighbours(int focus, List<TownSite> output)
        {
            output.Clear();
            foreach(var e in entries.Values)
                if (e.Site.Key!=focus && e.WantNear && StreetPlan(e.Site.Key)!=null) output.Add(e.Site);
        }

        // This frame's actual street draw, independent of parchment opacity.
        // Zero is a visible paper-only sheet. An absent or superseded survey
        // has no claim on a junction still using its old frontage.
        internal float StreetFade(int key, CityStreetAccess survey) =>
            survey != null && entries.TryGetValue(key, out var e) && e.Access == survey ? e.StreetFade : -1;

        internal void SetPaperOpacity(int key, float opacity, FlatScrollNavigator nav)
        {
            if (!entries.TryGetValue(key, out var entry) || !entry.Mat) return;
            float paper = Mathf.Clamp01(opacity);
            entry.StreetFade = 1 - paper;
            entry.PaperWeight = paper * nav.ParchmentSceneryWeight;
        }
        internal int PioneerBuildingCount(int siteKey) => entries.TryGetValue(siteKey, out var e) ? e.PioneerBuildings : -1;
        internal int PioneerConstructionCount(int siteKey) => entries.TryGetValue(siteKey, out var e) ? e.PioneerConstruction : -1;

        // Prioritise the first map of a visible connecting station over
        // distant background repaints. Keep all four closest towns, the
        // near-resolution threshold and the spare edge plan at their own
        // ranks. This only changes queue order, never the surveyed route.
        readonly List<int> distantOrder = new();

        void RankConnections(IReadOnlyList<TownSite> visible, int count)
        {
            distantOrder.Clear();
            if (count <= MaxNear + 1) return;
            var station = RegionalPassengerService.RecentStop(visible[0]);
            if (station == null) return;
            for (int i = MaxNear; i < count; i++)
            {
                var site = visible[i];
                if (site.Village || entries.TryGetValue(site.Key,out var e) && (e.Access != null || e.Failed)) continue;
                for (int j = 0; j < station.Degree; j++)
                {
                    if (station.Services[j].Other(station.CityId) != site.Key) continue;
                    distantOrder.Add(i);
                    break;
                }
            }
            int priority = distantOrder.Count;
            if (priority == 0) return;
            for (int i = MaxNear; i < count; i++)
                if (distantOrder.IndexOf(i,0,priority) < 0) distantOrder.Add(i);
        }

        // How many screen pixels one city metre takes at this zoom.
        public static float PixelsPerMetre(FlatScrollNavigator nav, TownSite site, float tileAngle) =>
            nav.PixelsPerTile * CityViewTerrain.TownMetresPerCityMetre * site.Scale / tileAngle;

        static readonly Unity.Profiling.ProfilerMarker measureSheets=new("ORBIS.City.Sheets");
        public void Draw(FlatScrollNavigator nav, IReadOnlyList<TownSite> visible, Func<TownSite, TownSettlement> state, IReadOnlyList<TownSite> all,
            Func<TownSite, bool> hidden, Func<TownSite, CitySiegeMarks> siege, float tileAngle, float now)
        {
            using var zone=measureSheets.Auto();
            workers.RemoveAll(task => task.IsCompleted);
            Entry detailCandidate = null;
            float detailPpm = 0;
            bool fullyPrinted = nav.ParchmentSceneryWeight <= 0;
            int visibleCount = fullyPrinted ? 0 : visible.Count;
            bool usedSurveyBudget = false, usedUploadBudget = false, usedFirstSheet = false;
            RankConnections(visible, visibleCount);
            for (int index = 0; index < visibleCount; index++)
            {
                int rank = index < MaxNear || distantOrder.Count == 0 ? index : distantOrder[index-MaxNear];
                var site = visible[rank];
                if (site.Scale <= 0) continue;
                var town = state(site);
                bool pioneer = town.UsesPioneerCamp && PreviewEra < 0;
                entries.TryGetValue(site.Key, out var e);
                if (e != null && e.PioneerMode && !pioneer)
                {
                    // Hold the existing camp sheet until the asynchronously grown junction is ready.
                    e.PioneerMode = false; e.Pioneer = null; e.ShownEra = -1; e.NextCheck = 0;
                }
                if (e == null || e.PioneerMode != pioneer ||
                    (e.Site?.District!=null && !e.Site.District.Matches(site.City)))
                {
                    if (e != null) Release(e);
                    entries[site.Key] = e = new Entry { Site = site, PioneerMode = pioneer };
                }
                if (e.Site != site && !TownDemoView.SameGround(e.Site, site))
                {
                    e.Grid = null; e.Revision = -1;
                    Register(e, null);
                    if (e.Outposts != null)
                        foreach (var outpost in e.Outposts) { outpost.Site = site; outpost.Grid = null; outpost.Revision = -1; }
                }
                e.Site = site; e.LastSeen = now;
                if (e.Near is RenderTexture rt && !rt.IsCreated())
                {
                    UnityEngine.Object.Destroy(rt); e.Near = null; e.WantNear = false;
                    if (e.Mat) e.Mat.SetTexture(NearId, e.Far);
                }
                float ppm = PixelsPerMetre(nav, site, tileAngle);
                bool wantNear = rank < MaxNear && ppm > NearFrom * .7f;
                bool atEdge = rank == MaxNear && ppm > NearFrom * .7f;
                if (e == edgeTown && !wantNear && !atEdge) ClearEdge();
                if (pioneer)
                {
                    e.Marks = PreviewSiege ?? siege?.Invoke(site);
                    if (e.Access==null || !e.Access.Pioneer || e.Access.PioneerRevision!=CityStreetAccess.FrontierRevision(town))
                    {
                        e.Access=new CityStreetAccess(town);
                        e.Paving=new CityParcelIndex();
                        foreach(var street in town.ActiveCrowdStreets())
                        {
                            if(!town.PioneerStreetVisible(street) || street.Use==TownDistrict.CropSoil)continue;
                            for(int i=1;i<street.Points.Length;i++)
                            {
                                var a=street.Points[i-1]; var b=street.Points[i];
                                e.Paving.Strip(new CityPoint(a.x,a.y),new CityPoint(b.x,b.y),1.5,120);
                            }
                        }
                        StreetRevision++;
                    }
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
                    BindCityLighting(nav, e);
                    continue;
                }
                int nearSize = NearSize;

                // what stage and size is the town at now? (asked every couple of seconds; it also records its history)
                bool paidStreets = town.UsesPaidStreets && PreviewEra < 0;
                var order=PreviewEra<0 && !paidStreets?town.UpgradeSchedule:null;
                // Finish one immutable sheet even if several calendar ticks
                // elapsed in flight. On the next frame catch up to the most
                // recent invoice, without starving publication on fast-forward.
                bool nextInvoice=e.Task==null && order!=null && e.UpgradeRevision!=town.UpgradeRevision;
                if ((now >= e.NextCheck && (order==null || e.Task==null)) || nextInvoice ||
                    e.LastPreview!=PreviewEra || paidStreets &&
                    (e.LastPaid != town.Completed || e.LastPaidSites != town.MaterializedLotCount))
                {
                    e.LastPreview=PreviewEra;
                    e.LastPaid = town.Completed; e.LastPaidSites = town.MaterializedLotCount;
                    e.NextCheck = now + (paidStreets && wantNear ? .45f : 2f + (site.Key & 7) * .13f);
                    e.Capital = !site.Village && site.City!=null && site.City.IsCapital();
                    e.LiveEra = CityViewBuilder.StreetEra(site, town);
                    e.Era = PreviewEra >= 0 ? Mathf.Max(e.LiveEra, PreviewEra) : e.LiveEra;
                    e.History = CityViewBuilder.History(site, e.LiveEra);
                    e.Step = e.History[6];
                    e.UpgradeRevision=order==null?-1:town.UpgradeRevision;
                    e.WorksPhase=order?.Pending==true?order.Phase:CityUpgradeSchedule.Steps;
                    e.PublicSurvey=null;
                    if(order!=null)
                    {
                        var survey=CityUpgradeDrawing.PublicStreets(order);
                        e.PublicSurvey=survey;
                        e.Capital=survey.Capital;
                        e.LiveEra=e.Era=survey.Era;
                        e.Step=unchecked(((survey.Step*397^order.Completed)*397^e.UpgradeRevision)*397^e.WorksPhase);
                    }
                    else if(site.Rural!=null)
                    {
                        int trade=EmpireCraft.Core.LivelihoodSystem.Of(site.Rural);
                        // Match the infill thresholds in SettleVillage. Farms keep
                        // their permanent survey while new households move in.
                        if(site.RuralStage<=2)
                        {
                            int age=EmpireCraft.Core.ProvinceSettlementSystem.RuralPeriod(site.City);
                            int population=site.Population;
                            long periods=EmpireCraft.Core.ProvinceSettlementSystem.Periods(site.Rural,population,age);
                            // Keep the growth index bounded for history and
                            // invalidate both views when the works retool.
                            e.Step=Math.Min(32,Math.Max(0,population)/130);
                            e.Step=unchecked((e.Step+64*age)*397^periods.GetHashCode());
                        }
                        e.Step=unchecked((e.Step+64*(1+site.RuralStage)+512*(1+trade))*397 ^ site.Rural.seed.GetHashCode());
                    }
                    e.Marks = PreviewSiege ?? siege?.Invoke(site);
                    e.PostStamp=CountryPostSurvey.Stamp(site);
                    e.Step=unchecked(e.Step*397 ^ e.PostStamp);
                    if(order?.Pending!=true)e.Blueprints=null;
                    e.Siege = e.Marks?.Signature ?? 0;
                    e.Facilities = e.Era == e.LiveEra ? CityFacilitySnapshot.Capture(site, town, false) : null;
                    e.Fields=e.Era==e.LiveEra?town.Cropland?.Map(town.DevelopmentDay):null;
                    if (!wantNear && e.Marks == null && e.Task == null && e.ShownSiege == 0 && town.Cropland?.Plots.Count is not >0)
                    {
                        if (atEdge && e.Kept != null && edgeTown == null) ReserveEdge(e, e.Kept);
                        e.Kept = null;
                    }
                }
                if (e.Facilities?.Contracts is CityConstructionBook book)
                    nearSize = book.Count <= 2 ? 512 : book.Count <= 24 ? 1024 : NearSize;
                if (e.Survey != null && !e.Survey.Matches(town))
                {
                    // The detached worker only owns its old snapshot and still counts against MaxTasks.
                    // Keep displaying the previous picture until the replacement is complete.
                    DiscardUpload(e);
                    if (edgeTown == e) ClearEdge();
                    e.Survey = null; e.SurveyedSite = null; e.Task = null; e.Kept = null; e.Blueprints=null;
#if UNITY_EDITOR
                    e.Pending=null;
#endif
                    e.TaskStep = e.KeptStep = -1; e.Failed = false;
                }
                if (e.Task != null && e.Task.IsCompleted) Finish(e, ref usedUploadBudget);
                // A large near picture need not hold back the first surveyed
                // streets and station. One early sheet at most per frame.
                // Never change the upload budget for the 2048 detail view.
                if (!usedFirstSheet && e.Task != null && !e.Far && e.Initial?.Ready is Painted first &&
                    MatchesDrawing(e,first))
                {
                    usedFirstSheet = true;
                    e.Initial = null;
                    try { PublishFirstSheet(e, first); }
                    catch (Exception ex)
                    {
                        // Finish still owns the task and the buffers. Leave
                        // them intact so the regular upload can retry.
                        Debug.LogWarning($"City map preview of {e.Site.Name} deferred: {ex.Message}");
                    }
                }
                // Only read a worker's slot after its matching far map was published.
                if (e == edgeTown && e.Task == null)
                {
                    if (e.Failed || !e.Far || e.Capital != e.TaskCapital || e.KeptEra != e.Era ||
                        e.KeptStep != e.Step || e.KeptWorks != (e.Facilities?.Signature ?? 0) || e.ShownSiege != e.Siege)
                        ClearEdge();
                    else if (wantNear && e.Near && e.NearSize >= nearSize)
                    {
                        e.Kept = edgePlan.Result;
                        ClearEdge();
                    }
                }
                bool revised=e.Capital!=e.TaskCapital || e.TaskEra!=e.Era || e.TaskStep!=e.Step ||
                    e.TaskSiege!=e.Siege || e.TaskWorks!=(e.Facilities?.Signature ?? 0);
                bool stale=NeedsPrint(e,wantNear,nearSize,revised,now);
#if UNITY_EDITOR
                if (MeasurePublications && e.Task==null && stale && e.History!=null)
                    e.Pending??=new Publication();
#endif
                if (e.Task == null && stale && e.History != null && workers.Count < MaxTasks && !usedSurveyBudget)
                {
                    usedSurveyBudget = true;
#if UNITY_EDITOR
                    if(e.Pending!=null && e.Pending.Survey==0)e.Pending.Survey=e.Pending.Age;
#endif
                    e.Survey ??= new CityViewTerrain.Survey(town, CityViewTerrain.MapHalfExtent, all);
                    long started=System.Diagnostics.Stopwatch.GetTimestamp();
                    long deadline=started+SurveyBudgetTicks;
                    var footprints=MeasureFootprints(e,started+SurveyBudgetTicks/2);
                    if (e.Survey.Advance(deadline) && footprints!=null)
                    {
#if UNITY_EDITOR
                        if(e.Pending!=null && e.Pending.Ground==0)e.Pending.Ground=e.Pending.Age;
#endif
                        bool direct=rank==0 && !e.Far && wantNear && ppm>=LivingCitySurface.StartPpm &&
                            nav.IsFlat && !nav.IsAtlas && !nav.IsPointerDragging && !nav.IsZoomMoving &&
                            Time.unscaledDeltaTime<=.018f;
                        Start(e, town, all, wantNear, nearSize, atEdge, direct?deadline:0, footprints);
                    }
                }
                if (!e.Far || hidden != null && hidden(site)) { if (e.Go && e.Go.activeSelf) e.Go.SetActive(false); continue; }
                // StreetPlan needs an active sheet, including on a first publication.
                // Reprojection of an existing sheet waits for this frame's street opacity.
                if (!e.Go) EnsureMesh(e, nav, tileAngle);
                if (!e.Go.activeSelf) e.Go.SetActive(true);
                float blend = e.Near ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(NearFrom, NearFull, ppm)) : 0;
                if (e.Blend != blend) { e.Blend = blend; e.Mat.SetFloat(BlendId, blend); }
                if (wantNear && detailCandidate==null && e.Kept!=null && e.Near && e.SceneryWeight>.05f &&
                    ppm*2*e.Half > e.NearSize*1.32f && !nav.IsAtlas)
                {
                    detailCandidate=e;
                    detailPpm=ppm;
                }
            }
            FocusWindow(nav,detailCandidate,detailPpm,ref usedUploadBudget);
            // forget towns long out of view, and the near pictures of all but the closest few
            evict.Clear();
            sheets.Clear();
            int near = 0, plans = 0;
            foreach (var pair in entries)
            {
                var e = pair.Value;
                if (now - e.LastSeen > 20f && (e.Task == null || e.Task.IsCompleted)) { evict.Add(pair.Key); continue; }
                if ((fullyPrinted || now - e.LastSeen > .5f) && e.Go && e.Go.activeSelf) e.Go.SetActive(false);
                bool active = e.Go && e.Go.activeSelf;
                Register(e, active ? nav.StreetCover : null);
                e.StreetFade = active && !e.PioneerMode ? 0 : -1;
                if (active && !e.PioneerMode)
                {
                    e.PaperWeight = nav.ParchmentSceneryWeight;
                    sheets.Add(e);
                }
                if (e.Near) near++;
                if (e.Kept != null) plans++;
            }
            foreach (int key in evict) { Release(entries[key]); entries.Remove(key); }
            if (edgeTown != null && (fullyPrinted || now - edgeTown.LastSeen > .5f || plans >= MaxNear + 2))
                ClearEdge();
            if (near > MaxNear + 2)
                foreach (var e in entries.Values)
                    if (e.Near && now - e.LastSeen > 1f) { UnityEngine.Object.Destroy(e.Near); e.Near = null; e.WantNear = false; if (e.Mat) e.Mat.SetTexture(NearId, e.Far); }
        }

        // Commit the street and satellite fades once. An invisible full-screen map
        // still costs all its terrain vertex and texture samples at zero alpha.
        // Keep its object active for picking, coverage and the shared street plan.
        internal void FinishDraw(FlatScrollNavigator nav, float tileAngle)
        {
            foreach (var sheet in sheets)
            {
                Present(sheet, sheet.PaperWeight, null);
                if (sheet.Outposts == null) continue;
                foreach (var outpost in sheet.Outposts)
                    Present(outpost, sheet.PaperWeight, sheet.Go.transform);
            }

            void Present(Entry e, float weight, Transform owner)
            {
                if (weight > 0)
                {
                    EnsureMesh(e, nav, tileAngle, owner);
                    FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial, e.Mat);
                }
                if (!e.Renderer || e.SceneryWeight == weight) return;
                if ((e.SceneryWeight > 0) != (weight > 0)) e.Renderer.enabled = weight > 0;
                e.SceneryWeight = weight;
                e.Mat.SetFloat(SceneryWeightId, weight);
            }
        }

        static partial void ReadStationSurvey(TownSite site,TownSettlement town,CitySite plan,bool live);

        // While the terrain is sampled, reuse part of its two-millisecond
        // allowance. A cancelled visit can leave useful work for another
        // settlement of the same culture, never a half-published size table.
        CitySizes MeasureFootprints(Entry e,long deadline)
        {
            string family=e.Site.ArchitectureFamily??e.Site.Family??"";
            if(sizes.TryGetValue(family,out var ready))return ready;
#if UNITY_EDITOR
            double before=e.Pending?.Age??0;
#endif
            if(!measurements.TryGetValue(family,out var scan))
            {
                measurements[family]=scan=new CityViewStage.ModelSurvey(family);
#if UNITY_EDITOR
                if(e.Pending!=null)e.Pending.ModelStart=true;
#endif
            }
            ready=scan.Advance(deadline,2);
            if(ready!=null)
            {
                measurements.Remove(family);
                sizes[family]=ready;
            }
#if UNITY_EDITOR
            if(e.Pending is { } print)
            {
                double cost=print.Age-before;
                print.ModelBatches++;
                print.ModelCpu+=cost;
                print.ModelPeak=Math.Max(print.ModelPeak,cost);
            }
#endif
            return ready;
        }

        void Start(Entry e, TownSettlement town, IReadOnlyList<TownSite> all, bool wantNear, int nearSize, bool atEdge,
            long surveyDeadline, CitySizes modelSizes)
        {
            e.TaskNearSize = wantNear ? nearSize : 0;
            var site = e.Site;
            int era = e.Era, step = e.Step; string name = site.Name;
            var phase=e.WorksPhase;
            CityUpgradeDrawing drawings=null;
            CitySite citySite;
            List<(int era,int population)> plan=null;
            if(phase<CityUpgradeSchedule.Steps && e.PublicSurvey.HasValue)
            {
                drawings=e.Blueprints;
                if(drawings==null || !drawings.Matches(town.UpgradeSchedule,e.Facilities,e.PostStamp))
                {
                    drawings=CityUpgradeDrawing.Capture(site,town,all,e.Survey.Terrain,e.History,modelSizes,e.Facilities,e.PostStamp,false);
                    if(drawings==null)return;
                    ReadStationSurvey(site,town,drawings.Prior,true);
                    ReadStationSurvey(site,town,drawings.Next,true);
                    e.Blueprints=drawings;
                }
                citySite=phase<CityLayout.OpenUpgradeRoads?drawings.Prior:drawings.Next;
            }
            else
            {
                // The railway can still be surveying for many frames after
                // the ground is ready. Capture the live site only once the
                // shared timetable is available. Never keep a partial plan.
                if(era>=4 && !site.Village)
                {
#if UNITY_EDITOR
                    double before=e.Pending?.Age??0;
#endif
                    bool ready=RegionalPassengerService.CorridorsReady(site,surveyDeadline);
#if UNITY_EDITOR
                    if(e.Pending is { } p)
                    {
                        if(p.RailChecks++==0)p.RailStart=before;
                        p.RailEnd=p.Age;
                        p.RailCpu+=p.RailEnd-before;
                        p.RailPeak=Math.Max(p.RailPeak,p.RailEnd-before);
                    }
#endif
                    if(!ready)return;
                }
#if UNITY_EDITOR
                if(e.Pending!=null)e.Pending.SiteBuilds++;
#endif
                citySite=CityViewBuilder.MakeSite(site,town,all,e.Survey.Terrain,era,e.PublicSurvey);
                if(era>=4 && !RegionalPassengerService.BindCorridors(citySite,site))return;
                plan=e.PublicSurvey.HasValue?CityUpgradeDrawing.Plan(e.History,e.PublicSurvey.Value):citySite.UnwalledVillage
                    ? new List<(int era,int population)> { (era,Math.Max(0,site.Population)) }
                    : CityViewBuilder.Plan(e.History,e.LiveEra,era);
                ReadStationSurvey(site,town,citySite,e.Era==e.LiveEra);
            }
            e.Failed=false;
            e.TaskCapital = citySite.IsCapital;
            e.TaskEra = era; e.TaskStep = step; e.WantNear = wantNear; e.TaskSiege = e.Siege;
            var marks = e.Marks; long signature = e.Siege;
            var fields=e.TaskFields=e.Fields;
            var outlets=e.TaskOutlets=e.OpenOutlets;
            var facilities = e.Facilities;
            long works = e.TaskWorks = facilities?.Signature ?? 0;
            var candidate = e.Kept ?? (edgeTown == e ? edgePlan.Result : null);
            if (edgeTown == e) ClearEdge();
            var kept = candidate != null && candidate.City.Site.IsCapital == citySite.IsCapital &&
                e.KeptEra == era && e.KeptStep == step && e.KeptWorks == works ? candidate : null;
            var spare = atEdge && marks == null ? ReserveEdge(e) : null;
            bool sameGeometry=kept!=null && e.Far && e.Access!=null && e.ShownEra==era &&
                e.ShownWorks==works;
            // Repair progress repaints both maps without changing parcel access
            // or paving. Do not invalidate routes on every new course of brick.
            bool dense=wantNear && nearSize==NearSize && citySite.District!=null && !citySite.UnwalledVillage;
            bool nearOnly=wantNear && sameGeometry && fields==e.ShownFields && outlets==e.ShownOutlets && e.ShownSiege==signature &&
                (!dense || e.Far.width==CityMapRaster.FirstSheetSize(kept.Layout,e.Half));
            var access=sameGeometry?e.Access:null;
            var paving=sameGeometry?e.Paving:null;
            bool retain=town.Cropland?.Plots.Count>0;
            var pixels = buffers;
            var initial = e.Initial = !e.Far && wantNear && CityMapTextureUpload.Supported ? new FirstSheet() : null;
            var standard=wantNear && !e.Near ? CityGateStandard.Survey(site.City) : null;
#if UNITY_EDITOR
            var timing=e.Pending;
            if(timing!=null)timing.Launch=timing.Age;
#endif
            e.Task = Task.Run(() =>
            {
#if UNITY_EDITOR
                if(timing!=null)timing.Worker=timing.Age;
#endif
                var painted = new Painted { NearOnly = nearOnly, Era = era, Step = step, NearSize = nearSize, Siege = signature, Works = works };
                try
                {
                    if(standard!=null)
                    {
                        // Index the kit and rasterize once, before the first
                        // street sheet can expose a gate or a country post.
                        var flag=EmpireCraft.Core.PolityFlags.FlagOf(standard);
#if UNITY_EDITOR
                        if(timing!=null)
                        {
                            timing.Flag=flag;
                            timing.FlagMs=timing.Age-timing.Worker;
                        }
#endif
                    }
                    var result = kept ?? drawings?.Paint(phase) ?? CityFacilitySnapshot.Publish(
                        CityViewBuilder.Grow(citySite, name, plan, modelSizes, facilities?.Plots, contracts: facilities?.Contracts,
                            planning: facilities?.Districts?.HasOrders==true ? facilities.Districts : null, market: facilities?.Market ?? default),facilities);
                    if (result.Error != null) throw result.Error;
                    painted.SurveyedSite=result.City.Site;
#if UNITY_EDITOR
                    if(timing!=null)timing.Layout=timing.Age;
#endif
                    if (wantNear || marks != null || retain) painted.Result = result;
                    double half = CityMapRaster.Extent(result.City,result.Layout);
                    if (!nearOnly)
                    {
                        painted.Half = (float)half;
                        painted.Access = access??new CityStreetAccess(result.City,result.Layout,half);
                        painted.Paving = paving??CityParcelIndex.Paving(result.City,half);
                        if(paving==null)CityRoadCover.AddBridgeBases(painted.Paving,result.Layout);
                        if(initial!=null)initial.Survey=painted;
#if UNITY_EDITOR
                        if(timing!=null)timing.Index=timing.Age;
#endif
                        if (result.City.Contracts != null)
                        {
                            painted.Built = painted.Building = 0;
                            foreach (var b in result.City.Frontages)
                                if (b.Construction > 0) painted.Building++; else painted.Built++;
                        }
                        foreach (var work in result.Layout.Facilities)
                        {
                            if (Math.Max(Math.Abs(work.Centre.X), Math.Abs(work.Centre.Y)) + work.Width < half) continue;
                            painted.Outposts ??= new List<(CityPoint, float, byte[])>();
                            float radius = (float)Math.Max(work.Width, work.Depth);
                            painted.Outposts.Add((work.Centre, radius,
                                Premultiply(CityMapRaster.Render(result.City, result.Layout, 96, radius, true, outpost: work))));
                        }
                        // Only a close town needs a denser first sheet. The distant
                        // catalogue, small grants and villages retain their 512px budget.
                        int size=painted.FarPixels=dense?CityMapRaster.FirstSheetSize(result.Layout,half):FarSize;
                        painted.Far = Premultiply(CityMapRaster.Render(result.City, result.Layout, size, half, true, marks,
                            reuse: pixels.Take(size),fields:fields,openOutlets:outlets));
                        if (initial != null) initial.Ready = painted;
                    }
                    if (wantNear) painted.Near = nearSize == painted.FarPixels && painted.Far != null ? painted.Far :
                        Premultiply(CityMapRaster.Render(result.City, result.Layout, nearSize, half, true, marks,
                            reuse: pixels.Take(nearSize),fields:fields,openOutlets:outlets));
                    if (spare != null) spare.Result = result;
#if UNITY_EDITOR
                    if(timing!=null)timing.Paint=timing.Age;
#endif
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
                if (a == 0) { rgba[k] = rgba[k + 1] = rgba[k + 2] = 0; continue; }
                rgba[k] = (byte)(rgba[k] * a / 255); rgba[k + 1] = (byte)(rgba[k + 1] * a / 255); rgba[k + 2] = (byte)(rgba[k + 2] * a / 255);
            }
            return rgba;
        }

        static bool MatchesDrawing(Entry e, Painted p) =>
            e.TaskCapital == e.Capital && p.Era == e.Era && p.Step == e.Step && p.Siege == e.Siege &&
            p.Works == (e.Facilities?.Signature ?? 0);

        void PublishFirstSheet(Entry e, Painted p)
        {
            e.Far = Upload(null, p.Far, p.FarPixels, e.Site.Name + " far");
            e.Half = p.Half;
            e.Access = p.Access; e.Paving = p.Paving;
            // The first sheet is already drawn from the completed layout.
            // Only its higher resolution pixels are outstanding. Hand over
            // that exact layout now so street paving overlaps rasterisation.
            if(p.Result!=null)
            {
                e.SurveyedSite=p.SurveyedSite;
                e.ShownFields=e.TaskFields;
                e.ShownOutlets=e.TaskOutlets;
                e.ShownEra=e.KeptEra=p.Era;
                e.ShownWorks=e.KeptWorks=p.Works;
                e.ShownSiege=p.Siege;
                e.KeptStep=p.Step;
                e.Kept=p.Result;
            }
            StreetRevision++;
            e.PublishedFirstFar = true;
#if UNITY_EDITOR
            if (e.Pending != null) e.Pending.First = e.Pending.Age;
#endif
        }

        static bool NeedsPrint(Entry e,bool wantNear,int nearSize,bool revised,float now)
        {
            // A lost detail upload must never freeze a city on its first
            // sheet. Retry the same drawing slowly, a new invoice immediately.
            if(e.Failed)return revised || now>=e.RetryAfter;
            return !e.Far || revised || (e.TaskFields!=e.Fields || e.OpenOutlets!=e.TaskOutlets) && e.SceneryWeight>.05f ||
                wantNear && (!e.Near && !e.WantNear || nearSize>e.TaskNearSize || e.Kept==null);
        }

        void PrintFailed(Entry e)
        {
            if(e==edgeTown)ClearEdge();
            e.Task=null;
            DiscardUpload(e);
            e.Failed=true;
            e.RetryAfter=Time.unscaledTime+5;
        }

        void Finish(Entry e, ref bool usedUploadBudget)
        {
            var task = e.Task;
            var painted = task.Status == TaskStatus.RanToCompletion ? task.Result : new Painted { Error = task.Exception };
            try
            {
                if (painted.Error != null || (painted.NearOnly ? painted.Near == null : painted.Far == null))
                {
                    PrintFailed(e);
                    Debug.LogWarning($"City map of {e.Site.Name} could not be drawn: {painted.Error?.GetBaseException().Message}");
                    return;
                }
                if (painted.NearOnly && !e.Far || !MatchesDrawing(e, painted))
                {
                    if (e == edgeTown) ClearEdge();
                    e.Task = null;
                    DiscardUpload(e);
                    return;
                }
                if (painted.Near != null && CityMapTextureUpload.Supported)
                {
                    if (usedUploadBudget) return;
                    usedUploadBudget = true;
                    e.Upload ??= new CityMapTextureUpload(painted.NearSize, "City map " + e.Site.Name + " near");
                    if (!e.Far) PublishFirstSheet(e, painted);
                    if (!e.Upload.Advance(painted.Near)) return;
                }
                e.Task = null;
                if (!painted.NearOnly)
                {
                    // A far-only repaint can also follow a new capital or terrain survey.
                    // Never pair the replacement with a near map from the old layout.
                    if (e.Near && painted.Near == null)
                    { UnityEngine.Object.Destroy(e.Near); e.Near = null; e.WantNear = false; }
                    e.SurveyedSite=painted.SurveyedSite;
                    e.ShownFields=e.TaskFields;
                    e.ShownOutlets=e.TaskOutlets;
                    e.ShownEra = painted.Era; e.ShownSiege = painted.Siege; e.ShownWorks = e.KeptWorks = painted.Works;
                    if (e.Outposts != null) { foreach (var patch in e.Outposts) Release(patch); e.Outposts.Clear(); }
                    if (painted.Outposts != null)
                        foreach (var source in painted.Outposts)
                        {
                            e.Outposts ??= new List<Entry>();
                            e.Outposts.Add(new Entry { Site = e.Site, Centre = source.at, Half = source.half,
                                Far = Upload(null, source.rgba, 96, e.Site.Name + " worksite") });
                        }
                    if (e.Access != painted.Access) StreetRevision++;
                    e.Access = painted.Access; e.Paving = painted.Paving;
                    e.PioneerBuildings = painted.Built;
                    e.PioneerConstruction = painted.Building;
                    e.KeptEra = painted.Era; e.KeptStep = painted.Step;
                    e.Half = painted.Half;
                    if (!e.PublishedFirstFar) e.Far = Upload(e.Far, painted.Far, painted.FarPixels, e.Site.Name + " far");
                }
                e.Kept = painted.Result;
                if (painted.Near != null)
                {
                    if (e.Upload != null)
                    {
                        if (e.Near) UnityEngine.Object.Destroy(e.Near);
                        e.Near = e.Upload.Take();
                        DiscardUpload(e);
                    }
                    else e.Near = Upload(e.Near as Texture2D, painted.Near, painted.NearSize, e.Site.Name + " near");
                    e.NearSize = painted.NearSize;
                }
                if (e.Mat) { e.Mat.SetTexture(FarId, e.Far); e.Mat.SetTexture(NearId, e.Near ? e.Near : e.Far); }
#if UNITY_EDITOR
                if(e.Pending!=null)
                {
                    e.Pending.Publish=e.Pending.Age;
                    e.Last=e.Pending;
                }
#endif
            }
            catch (Exception ex)
            {
                PrintFailed(e);
                Debug.LogWarning($"City map of {e.Site.Name} could not be shown: {ex.Message}");
            }
            finally
            {
                if (e.Task != task)
                {
                    e.Initial = null;
#if UNITY_EDITOR
                    e.Pending=null;
#endif
                    buffers.Return(painted.Far);
                    if (!ReferenceEquals(painted.Far, painted.Near)) buffers.Return(painted.Near);
                    painted.Far = painted.Near = null;
                }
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
                e.Filter = e.Go.GetComponent<MeshFilter>();
                e.Filter.sharedMesh = e.Mesh;
                e.Blend = 0;
                e.SceneryWeight = 1;
                var renderer = e.Renderer = e.Go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = e.Mat; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                e.Revision = -1;
            }
            if (!nav.IsAtlas)
            {
                if (e.Revision == nav.TownSurfaceRevision && e.BoundHalf == e.Half && e.Terrain != null) return;
                e.BoundHalf = e.Half;
                e.Revision = nav.TownSurfaceRevision;
                e.Terrain ??= new FlatScrollNavigator.CityDrape();
                var centre = e.Centre ?? default;
                nav.BindCityDrape(e.Mat, e.Site, centre, e.Half);
                e.Terrain.Project(nav, e.Site, centre, e.Half, e.Filter, e.Mesh);
                return;
            }
            if (e.Terrain != null)
            {
                e.Mat.SetVector("_CitySheet", Vector4.zero);
                e.Filter.sharedMesh = e.Mesh;
                e.Grid = null; e.Terrain = null;
            }
            int cells = e.Centre.HasValue ? 3 : e.Pioneer == null ? Grid : Mathf.Clamp(Mathf.CeilToInt(e.Pioneer.HalfExtent / 3), 3, Grid);
            bool newGrid = e.Grid == null || e.Grid.Cells != cells || !Mathf.Approximately(e.Grid.Half, e.Half);
            if (!newGrid && e.Revision == nav.TownSurfaceRevision) return;
            e.Revision = nav.TownSurfaceRevision;
            if (newGrid) e.Grid = new DrapeGrid(e, cells);
            var grid = e.Grid;
            var inverse = parent.worldToLocalMatrix;
            float lift = Mathf.Clamp(tileAngle * nav.TownResolutionScale * .0016f, 1.0e-6f, .00009f);
            bool facesChanged = newGrid;
            for (int k = 0; k < grid.Vertices.Length; k++)
            {
                bool valid = nav.TryDrapeCityVertex(grid.Directions[k], lift, out var ground);
                facesChanged |= grid.Valid[k] != valid;
                grid.Valid[k] = valid;
                grid.Vertices[k] = valid ? inverse.MultiplyPoint3x4(ground) : default;
            }
            if (newGrid) e.Mesh.Clear();
            e.Mesh.vertices = grid.Vertices;
            if (newGrid) { e.Mesh.normals = grid.Normals; e.Mesh.uv = grid.UV; }
            if (facesChanged)
            {
                grid.UpdateTriangles();
                e.Mesh.SetTriangles(grid.Triangles, 0, false);
            }
            e.Mesh.RecalculateBounds();
        }

        static void BindCityLighting(FlatScrollNavigator nav, Entry entry)
        {
            FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial, entry.Mat);
            float weight=nav.ParchmentSceneryWeight;
            if (entry.SceneryWeight==weight) return;
            entry.Mat.SetFloat(SceneryWeightId, weight);
            entry.SceneryWeight=weight;
        }

        static void Register(Entry e,CityRoadCover cover)
        {
            if(cover==e.Cover && (cover==null || e.Registered==e.Access))return;
            e.Cover?.RemoveDistrict(e);
            e.Cover=cover;
            e.Registered=cover==null?null:e.Access;
            if(e.Access!=null)
                cover?.AddDistrict(e,e.Site.Location,e.Site.Scale*CityViewTerrain.TownMetresPerCityMetre,
                    e.Access.Parcels,e.Paving);
        }

        public void Hide()
        {
            sheets.Clear();
            ClearEdge();
            buffers.Clear();
            ClearFocus();
            foreach (var e in entries.Values)
            {
                Register(e,null);
                if (e.Go && e.Go.activeSelf) e.Go.SetActive(false);
            }
        }

        static void DiscardUpload(Entry e)
        {
            e.Initial = null;
            e.Upload?.Dispose();
            e.Upload = null;
            e.PublishedFirstFar = false;
        }

        void Release(Entry e)
        {
            if (edgeTown == e) ClearEdge();
            Register(e,null);
            DiscardUpload(e);
            if (e.Outposts != null) foreach (var patch in e.Outposts) Release(patch);
            if (e.Go) { e.Go.SetActive(false); UnityEngine.Object.Destroy(e.Go); }
            if (e.Mesh) UnityEngine.Object.Destroy(e.Mesh);
            if (e.Mat) UnityEngine.Object.Destroy(e.Mat);
            if (e.Far) UnityEngine.Object.Destroy(e.Far);
            if (e.Near) UnityEngine.Object.Destroy(e.Near);
        }

        public void Dispose()
        {
            ClearFocus();
            windowUpload?.Dispose();
            foreach (var e in entries.Values) Release(e);
            entries.Clear();
            sheets.Clear();
            workers.Clear();
            ClearEdge();
            buffers.Clear();
        }
    }
}
