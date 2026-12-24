using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    /// <summary>A road on the current ORBIS terrain. The same geographic polyline drives its traffic.</summary>
    public sealed partial class TownMapRoad : IDisposable
    {
        const double EarthRadius = 1.0;
        const float GroundProbeStep = .018f;
        const int Left = 1, Centre = 2, Right = 4;
        static readonly int ShapeId = Shader.PropertyToID("_RoadShape");
        static readonly int HasBanksId = Shader.PropertyToID("_RoadHasCrossings");
        static readonly int DistrictId = Shader.PropertyToID("_TownDistrict");
        static readonly int MapHalfPixelId = Shader.PropertyToID("_MapHalfPixel");
        static readonly int StreetDepthId = Shader.PropertyToID("_StreetDepthBias");
        static readonly int EmpireGradesId = Shader.PropertyToID("_EmpireRoadGrades");

        static readonly int MapInkId = Shader.PropertyToID("_CityRoadInk");
        static readonly int MapStreetId = Shader.PropertyToID("_CityStreetBlend");
        static readonly int MapBodyId = Shader.PropertyToID("_CityRoadBody");
        static readonly int MapEdgeId = Shader.PropertyToID("_CityRoadRim");
        internal float WorksiteScale;
        static readonly int SurveyInkId=Shader.PropertyToID("_SurveyInk");
        // Surveyed strokes never supersede a map tile, grant surface access
        // or participate in construction accounting. Reuse the draped ribbon
        // and draw-call, retaining the paid mask separately.
        internal bool ShowSurvey;
        byte[] surveyMask;
        bool surveyInMesh;
        Vector4 surveyUniform;
        bool localPaving;
        StreetClass? mapClass;
        internal bool IsPrinted => mapClass.HasValue;

        // Only the regional road network opts into the printed palette. Keep
        // the physical street/rail materials available to standalone 3D views.
        internal void PrintAs(StreetClass? kind)
        {
            if(!material || mapClass==kind)return;
            mapClass=kind;
            material.name=kind.HasValue ? "Surveyed city road" : "Worn stone and gravel road";
            material.SetFloat(MapInkId,kind.HasValue ? 1 : 0);
            if(kind.HasValue)
            {
                Vector4 Paint(bool rim)
                {
                    var c=CityStreetInk.Colour(kind.Value,rim);
                    return new Vector4(c.r/255f,c.g/255f,c.b/255f,1);
                }
                material.SetVector(MapBodyId,Paint(false));
                material.SetVector(MapEdgeId,Paint(true));
            }
            if(rowCentres!=null)material.SetFloat(MapHalfPixelId,kind.HasValue?1.38f:.9f);
        }

        internal enum Alignment { Road, Passenger, TunnelGuide }
        readonly Alignment alignment;
        readonly double approachMetre;
        readonly WorldData world;
        readonly double tileAngle;
        readonly Leg[] legs;
        readonly double length;
        readonly PlanetLocation first;
        readonly Row[] rows;
        readonly PlanetVector[] directions;
        readonly Vector3[] vertices;
        readonly Vector3[] rowCentres;
        readonly byte[] groundMask, stripMask;
        readonly bool[] dryJoin;
        readonly List<int> indices;
        readonly Mesh mesh;
        readonly Material material;
        readonly GameObject root;
        readonly MeshRenderer renderer;
        readonly FlatMapRenderer roadSymbols;
        readonly int[] rowTiles;
        readonly HashSet<int> empireTiles;
        readonly ArraySegment<int> firstPlanTiles, lastPlanTiles;
        // A village crew stamps its A* tiles in order. The final mouth can
        // move inland when surveying a harbour, so a stamped tile need not
        // contain any vertex of the replacement road.
        struct WorkStamp { internal int Tile, Span; internal bool Covered; }
        readonly WorkStamp[] workStamps;
        int paidStamps;
        readonly float[] planBoundaries;
        readonly (long, long)[] empireSpans;
        readonly bool[] sharedSpansHidden;
        Vector4 empireGrades;
        bool replacesRoadSymbols;
        int terrainRevision, tileRevision;
        FlatGeographicSurface groundSurvey;
        FlatTerrainFacts groundFacts;
        bool sampledLand, disposed;
        int projectedRevision;
        int shapeRevision;
        Quaternion drapeRotation;
        Vector3[] spinAnchor;
        bool spinning;
        FlatScrollNavigator projectedChart;
        Matrix4x4 projectedTransform;
        float builtProgress = 1f;
        float projectedBuildProgress = -1f, projectedWidth = 1, projectedLift, streetDepthBias;

        public bool HasPath => legs.Length != 0;
        public float BuiltProgress => builtProgress;
        public double TotalLength => length;

        // EmpireCraft allocates construction effort by ordered tile count. At high
        // latitudes the length of one east-west tile differs from a north-south tile.
        // Convert that effort to the actual strip's arc length before placing its crew.
        internal float PlanFront(float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            if (fraction >= 1f || planBoundaries == null) return fraction;
            float tile = fraction * (planBoundaries.Length - 1);
            int i = Mathf.FloorToInt(tile);
            return Mathf.Lerp(planBoundaries[i], planBoundaries[i + 1], tile - i);
        }

        internal bool SetEmpireGrades(int grade, int building, float front)
        {
            var next = new Vector4(grade, building, (float)(front * length / tileAngle), 1f);
            if (!material || empireGrades.Equals(next)) return false;
            empireGrades = next;
            material.SetVector(EmpireGradesId, next);
            return true;
        }

        // Multiple core plans may reuse a trunk. Only geometrically coincident spans
        // compete, so crossing roads and the different approaches to a junction survive.
        // Compare both ends in either direction at 1/4096 of a map cell.
        long SpanPoint(PlanetLocation point)
        {
            long circumference = world.Width * 4096L;
            long x = (long)Math.Round(PlanetCoordinateSystem.MapU(point) * circumference) % circumference;
            uint y = (uint)Math.Round(PlanetCoordinateSystem.MapV(point) * world.Height * 4096d);
            return x << 32 | y;
        }

        int SurfacePriority(int row, int order)
        {
            if (rows[row].Distance > length * builtProgress + 1e-6) return 0;
            bool worked = empireGrades.y > 0 && rows[row].Distance <= empireGrades.z * tileAngle;
            int grade = (int)(worked ? empireGrades.y : empireGrades.x);
            return grade > 0 ? grade * 128 + (worked ? 0 : 64) + order : 0;
        }

        internal void ClaimSharedSpans(Dictionary<(long, long), int> owners, int order)
        {
            for (int i = 1; i < empireSpans.Length; i++)
            {
                int rank = SurfacePriority(i, order);
                if (rank > 0 && (!owners.TryGetValue(empireSpans[i], out int best) || rank > best)) owners[empireSpans[i]] = rank;
            }
        }

        internal int ApplySharedSpans(Dictionary<(long, long), int> owners, int order)
        {
            int hidden = 0;
            for (int i = 1; i < empireSpans.Length; i++)
            {
                int rank = SurfacePriority(i, order);
                bool covered = rank > 0 && owners.TryGetValue(empireSpans[i], out int best) && rank < best;
                if (covered) hidden++;
                if (covered == sharedSpansHidden[i]) continue;
                sharedSpansHidden[i] = covered;
                projectedChart = null;
            }
            return hidden;
        }

        /// <summary>Sets how much of this road (0..1 from start to end) has been physically constructed by road workers.</summary>
        public void SetBuildProgress(float progress)
        {
            float clamped = Mathf.Clamp01(progress);
            if (Mathf.Abs(clamped - builtProgress) <= 0.0005f) return;
            builtProgress = clamped;
            projectedChart = null;
        }

        internal void SetDistrict(TownDistrict district)
        {
            if (material) material.SetFloat(DistrictId, (int)district);
            if (TownCivilizationDemo.FlatCityMaps && district!=TownDistrict.CropSoil)
            {
                localPaving=true;
                PrintAs(StreetClass.Street);
            }
        }

        /// <summary>Engineered modern surfaces painted by the road shader.</summary>
        internal enum SurfaceStyle { Historic = 0, CityAsphalt = 1, Expressway = 2, Railway = 3, LightRail = 4, UrbanCollector = 5 }
        static readonly int StyleId = Shader.PropertyToID("_RoadStyle");
        internal SurfaceStyle Style { get; private set; }

        /// <summary>Draws an overlay (e.g. tram track laid in a boulevard) after the base street surface.</summary>
        internal void SetRenderQueueOffset(int offset)
        {
            if (material) material.renderQueue = 2008 + offset;
        }

        internal void SetSurfaceStyle(SurfaceStyle style)
        {
            Style = style;
            if (material) material.SetFloat(StyleId, (int)style);
            if (root) root.name = style switch
            {
                SurfaceStyle.CityAsphalt => "城市柏油马路",
                SurfaceStyle.Expressway => "高速公路",
                SurfaceStyle.Railway => "复线铁路",
                SurfaceStyle.LightRail => "城市轻轨",
                SurfaceStyle.UrbanCollector => "城市次干道",
                _ => "城际驿道"
            };
        }

        public TownMapRoad(Transform parent, WorldData w, PlanetLocation[] geographicPath, float tileAngle,
            float halfWidthInTiles = FlatPhysicalTrees.CartRoadHalfWidthInTiles, float? startHalfWidthInTiles = null, float? endHalfWidthInTiles = null)
            : this(parent, w, geographicPath, tileAngle, null, null, halfWidthInTiles, startHalfWidthInTiles, endHalfWidthInTiles) { }

        internal TownMapRoad(Transform parent, WorldData w, PlanetLocation[] geographicPath, float tileAngle,
            FlatMapRenderer roadSymbols, int[] constructionTiles, float halfWidthInTiles = FlatPhysicalTrees.CartRoadHalfWidthInTiles,
            float? startHalfWidthInTiles = null, float? endHalfWidthInTiles = null, bool empireCorridor = false,
            int startPlanCount = 1, int endPlanCount = 1, Alignment alignment = Alignment.Road)
        {
            world = w ?? throw new ArgumentNullException(nameof(w));
            if (!FMath.Finite(tileAngle) || tileAngle <= 0f) throw new ArgumentOutOfRangeException(nameof(tileAngle));
            if (!FMath.Finite(halfWidthInTiles) || halfWidthInTiles <= 0f) throw new ArgumentOutOfRangeException(nameof(halfWidthInTiles));
            float startWidth = startHalfWidthInTiles ?? halfWidthInTiles, endWidth = endHalfWidthInTiles ?? halfWidthInTiles;
            if (!FMath.Finite(startWidth) || startWidth <= 0f) throw new ArgumentOutOfRangeException(nameof(startHalfWidthInTiles));
            if (!FMath.Finite(endWidth) || endWidth <= 0f) throw new ArgumentOutOfRangeException(nameof(endHalfWidthInTiles));
            this.tileAngle = tileAngle;
            this.alignment=alignment;
            if(TownSiteCatalog.DistrictScale(w) && (alignment!=Alignment.Road || constructionTiles!=null))
                approachMetre=tileAngle*TilesPerRoadMetre(w);
            if (constructionTiles?.Length >= 2)
            {
                if (empireCorridor) empireTiles = new HashSet<int>(constructionTiles);
                if (startPlanCount < 1 || endPlanCount < 1 || startPlanCount + endPlanCount > constructionTiles.Length)
                    throw new ArgumentException("Overlapping road approaches.", nameof(constructionTiles));
                if (!empireCorridor && roadSymbols && constructionTiles.Length > 2)
                {
                    startPlanCount = endPlanCount = 1;
                    workStamps = new WorkStamp[constructionTiles.Length - 2];
                }
                firstPlanTiles = new ArraySegment<int>(constructionTiles, 0, startPlanCount);
                lastPlanTiles = new ArraySegment<int>(constructionTiles, constructionTiles.Length - endPlanCount, endPlanCount);
            }
            first = geographicPath != null && geographicPath.Length > 0 ? geographicPath[0] : default;
            var stops = new List<PlanetLocation>();
            if (geographicPath != null)
            {
                for (int i = 0; i < geographicPath.Length; i++)
                {
                    var point = geographicPath[i];
                    if (!Finite(point.Longitude) || !Finite(point.Latitude) || Math.Abs(point.Latitude) > Math.PI * .5 + 1e-12)
                        throw new ArgumentException("Invalid longitude or latitude in road path.", nameof(geographicPath));
                    if (stops.Count == 0 || new Leg(stops[stops.Count - 1], point, 0).Angle > 1e-10) stops.Add(point);
                }
            }
            legs = PreparePath(stops, tileAngle * Math.Max(halfWidthInTiles, Math.Max(startWidth, endWidth)));
            length = legs.Length == 0 ? 0 : legs[legs.Length - 1].End;
            rows = BuildRows(legs, tileAngle, halfWidthInTiles, startWidth, endWidth);
            if ((roadSymbols || empireTiles != null) && constructionTiles != null)
            {
                this.roadSymbols = roadSymbols;
                var corridor = empireTiles ?? new HashSet<int>(constructionTiles);
                rowTiles = new int[rows.Length];
                for (int i = 0; i < rows.Length; i++)
                {
                    int tile = TileAt(rows[i].Center);
                    rowTiles[i] = corridor.Contains(tile) ? tile : -1;
                }
                if (workStamps != null && rows.Length > 1)
                {
                    // At tile i the simulation has paid for i / (N-1) of
                    // the road. Bind that tile to the last complete span
                    // behind the workers, even on a much shorter survey.
                    int span = 1;
                    for (int i = 1; i + 1 < constructionTiles.Length; i++)
                    {
                        double at = length * i / (constructionTiles.Length - 1);
                        while (span + 1 < rows.Length && rows[span + 1].Distance <= at) span++;
                        workStamps[i - 1] = new WorkStamp { Tile = constructionTiles[i], Span = span };
                    }
                }
                if (empireTiles != null)
                {
                    if (length > 0) planBoundaries = PlanBoundaries(constructionTiles);
                    empireSpans = new (long, long)[rows.Length];
                    sharedSpansHidden = new bool[rows.Length];
                    if (rows.Length > 0)
                    {
                        long start = SpanPoint(rows[0].Center);
                        for (int i = 1; i < rows.Length; i++)
                        {
                            long end = SpanPoint(rows[i].Center);
                            empireSpans[i] = start < end ? (start, end) : (end, start);
                            start = end;
                        }
                    }
                }
            }
            groundMask = new byte[rows.Length];
            stripMask = new byte[rows.Length];
            dryJoin = new bool[rows.Length];
            vertices = new Vector3[rows.Length * 3];
            if (this.roadSymbols || alignment==Alignment.TunnelGuide) rowCentres = new Vector3[vertices.Length];
            indices = new List<int>(rows.Length * 12);
            if (!HasPath) return;

            var shader = Resources.Load<Shader>("ORBIS/FlatWorld/TownMapRoad");
            if (!shader) throw new InvalidOperationException("Missing ORBIS/FlatWorld/TownMapRoad shader.");
            try
            {
                root = new GameObject("城际驿道", typeof(MeshFilter), typeof(MeshRenderer));
                root.transform.SetParent(parent, false);
                if (parent) root.layer = parent.gameObject.layer;
                mesh = new Mesh { name = "Geographic cart road", hideFlags = HideFlags.DontSave };
                if (vertices.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.MarkDynamic();
                mesh.vertices = vertices;
                var uv = new Vector2[vertices.Length];
                var geographicUp = new Vector3[vertices.Length];
                // Only cache the final strip. Alternative survey routes never
                // allocate projection data, and retain the same land checks.
                directions = new PlanetVector[vertices.Length];
                for (int i = 0; i < rows.Length; i++)
                {
                    var n = PlanetCoordinateSystem.SurfaceNormal(rows[i].Center);
                    directions[i*3] = PlanetCoordinateSystem.SurfaceNormal(rows[i].LeftEdge);
                    directions[i*3+1] = n;
                    directions[i*3+2] = PlanetCoordinateSystem.SurfaceNormal(rows[i].RightEdge);
                    var radial = new Vector3((float)n.X, (float)n.Y, (float)n.Z);
                    for (int side = 0; side < 3; side++)
                    {
                        uv[i * 3 + side] = new Vector2(side - 1, (float)(rows[i].Distance / tileAngle));
                        geographicUp[i * 3 + side] = radial;
                    }
                }
                mesh.uv = uv;
                // Shader uses canonical geographic normals for the map's day/night terminator.
                mesh.normals = geographicUp;
                material = new Material(shader) { name = "Worn stone and gravel road", hideFlags = HideFlags.DontSave };
                material.SetVector(ShapeId, new Vector4((float)(length / tileAngle), startWidth, endWidth, halfWidthInTiles));
                if (rowCentres != null) material.SetFloat(MapHalfPixelId, .9f);
                root.GetComponent<MeshFilter>().sharedMesh = mesh;
                renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.enabled = false;
            }
            catch { Dispose(); throw; }
        }

        /// <summary>Arc-length progress over the same bounded, rounded route that the road mesh uses.</summary>
        public PlanetLocation At(float progress)
        {
            if (!HasPath || !(progress > 0f)) return first;
            if (progress >= 1f) return legs[legs.Length - 1].B;
            double target = progress * length;
            int lo = 0, hi = legs.Length - 1;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (legs[mid].End < target) lo = mid + 1; else hi = mid;
            }
            var leg = legs[lo];
            return leg.At((target - leg.Start) / leg.Angle);
        }

        /// <summary>Every centreline span, including both settlement approaches, has surveyed ground or a river bridge.</summary>
        public bool HasContinuousGround()
        {
            if (disposed || !HasPath) return false;
            RefreshGroundMask();
            // Each join checks both of its endpoints and the geographic arc between them.
            for (int i = 1; i < dryJoin.Length; i++)
                if (!dryJoin[i]) return false;
            return true;
        }

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        static PlanetVector Cross(PlanetVector a, PlanetVector b) =>
            new PlanetVector(a.Y*b.Z-a.Z*b.Y, a.Z*b.X-a.X*b.Z, a.X*b.Y-a.Y*b.X);
        static double Magnitude(PlanetVector v) => Math.Sqrt(PlanetVector.Dot(v, v));
        static PlanetVector Unit(PlanetVector v) => v * (1.0 / Math.Max(1e-15, Magnitude(v)));
        static PlanetLocation Location(PlanetVector v) =>
            new PlanetLocation(Math.Atan2(v.X, v.Z), Math.Atan2(v.Y, Math.Sqrt(v.X*v.X + v.Z*v.Z)));

        internal readonly struct Leg
        {
            public readonly PlanetLocation A, B;
            public readonly double Angle, Start;
            public double End => Start + Angle;
            readonly PlanetVector origin, tangent;

            public Leg(PlanetLocation a, PlanetLocation b, double start)
            {
                A = a; B = b; Start = start;
                origin = PlanetCoordinateSystem.SurfaceNormal(a);
                var end = PlanetCoordinateSystem.SurfaceNormal(b);
                double dot = PlanetVector.Dot(origin, end);
                var perp = Cross(origin, end);
                double sin = Magnitude(perp);
                Angle = Math.Atan2(sin, dot);
                // Exact antipodes have no preferred great circle. The local east axis is stable at both poles.
                tangent = sin > 1e-14 ? Unit(Cross(perp, origin)) :
                    PlanetCoordinateSystem.LocalFrame(a, default, EarthRadius).East;
            }
            public PlanetLocation At(double t)
            {
                if (t <= 0) return A;
                if (t >= 1) return B;
                double angle = Angle * t;
                var p = Location(origin * Math.Cos(angle) + tangent * Math.Sin(angle));
                p.Altitude = A.Altitude + (B.Altitude - A.Altitude) * t;
                return p;
            }
        }

        // Test the finished ribbon, including its tapered ends, bend smoothing and mitres.
        // Local metres are valid on each town's own chart even at the longitude seam.
        internal bool CrossesParcels(TownSite site, CityStreetAccess access) =>
            CrossesParcels(rows,site,access);

        bool CrossesParcels(Row[] strip,TownSite site,CityStreetAccess access)
        {
            if(site.Scale<=0 || access==null || strip.Length<2) return false;
            var q=site.LocalMetres(strip[0].Center);
            var a=new CityPoint(q.x,q.y);
            for(int i=1;i<strip.Length;i++)
            {
                q=site.LocalMetres(strip[i].Center);
                var b=new CityPoint(q.x,q.y);
                double r=tileAngle*Math.Max(strip[i-1].HalfTiles,strip[i].HalfTiles)/site.Scale+.12;
                if(access.RoadObstacle(a,b,r)!=null || access.Curtains?.Blocked(a,b,r)==true)return true;
                a=b;
            }
            return false;
        }

        internal bool FitsRoute(List<PlanetLocation> stops, float width, float start, float end,
            List<(TownSite site, CityStreetAccess access)> neighbours)
        {
            var path=PreparePath(stops,tileAngle*width);
            if(path.Length==0) return false;
            var candidate=BuildRows(path,tileAngle,width,start,end);
            foreach(var (site,access) in neighbours)
                if(CrossesParcels(candidate,site,access))return false;
            foreach(var leg in path) if(!ClearSpan(leg,-1,0))return false;
            return true;
        }

        internal int SurveyRows => rows.Length;
        internal (PlanetLocation left, PlanetLocation right) StripAt(int i) => (rows[i].LeftEdge, rows[i].RightEdge);

        // The verge at a town can be wider than an ordinary street. Include
        // the far row of the last span, as the ground-cover mask does.
        internal double ApproachRadius(bool start,double reach)
        {
            double half=0;
            for(int n=0;n<rows.Length;n++)
            {
                ref readonly var row=ref rows[start?n:rows.Length-1-n];
                half=Math.Max(half,row.HalfTiles);
                if((start?row.Distance:length-row.Distance)>=reach)break;
            }
            return half*tileAngle;
        }

        internal bool OnPaving(PlanetLocation point,double radius) =>
            roadSymbols && roadSymbols.StreetCover?.Covers(point,radius/tileAngle)==true;

        struct Row
        {
            public PlanetLocation Center, LeftEdge, RightEdge;
            public double Distance, HalfTiles;
        }

        Leg[] PreparePath(List<PlanetLocation> stops, double halfWidth)
        {
            if (stops.Count < 2) return Array.Empty<Leg>();
            // A tunnel guide is a slice of the finished strip. A second
            // corner pass would shift its exits off the measured track.
            if(approachMetre>0 && alignment==Alignment.TunnelGuide)return JoinLegs(stops);
            bool passenger=approachMetre>0 && alignment==Alignment.Passenger;
            var points = new List<PlanetLocation> { stops[0] };
            for (int i = 1; i + 1 < stops.Count; i++)
            {
                var incoming = new Leg(stops[i - 1], stops[i], 0);
                var outgoing = new Leg(stops[i], stops[i + 1], 0);
                var startNormal = PlanetCoordinateSystem.SurfaceNormal(incoming.A);
                var pivot = PlanetCoordinateSystem.SurfaceNormal(incoming.B);
                var endNormal = PlanetCoordinateSystem.SurfaceNormal(outgoing.B);
                double cosine = PlanetVector.Dot(Unit(Cross(startNormal, pivot)), Unit(Cross(pivot, endNormal)));
                int tile = TileAt(stops[i]);
                // A gate can sit a few metres down the outgoing edge. Visiting the cell centre first
                // produces a short U-turn with its two road shoulders crossing at the entrance.
                // A settlement road may begin at the town centre, so its gate is the second stop.
                bool head = i <= 2 && incoming.Angle < Math.Min(.43 * tileAngle, outgoing.Angle * .48);
                bool tail = i >= stops.Count - 3 && outgoing.Angle < Math.Min(.43 * tileAngle, incoming.Angle * .48);
                if (!passenger && cosine < .55 && (head || tail))
                {
                    var a = head ? incoming.A : incoming.At(1 - Math.Min(.38 * incoming.Angle, .38 * tileAngle) / incoming.Angle);
                    var b = tail ? outgoing.B : outgoing.At(Math.Min(.38 * outgoing.Angle, .38 * tileAngle) / outgoing.Angle);
                    if (ClearSpan(new Leg(a, stops[i], 0), tile, 0) && ClearSpan(new Leg(stops[i], b, 0), tile, 0) &&
                        ClearSpan(new Leg(a, b, 0), tile, halfWidth))
                    {
                        points.Add(head ? b : a);
                        continue;
                    }
                }
                if (cosine < .985 && cosine > -.93)
                {
                    // Bend from close to one tile edge to the next, so a straightened staircase of
                    // single-tile steps reads as one continuous curve rather than a zig-zag.
                    double trim = Math.Min(CornerTrim * tileAngle, CornerTrim * Math.Min(incoming.Angle, outgoing.Angle));
                    // Preserve the straight section shared with the station
                    // survey, including the platform and the level crossing.
                    if(passenger)
                    {
                        if(i==1)trim=Math.Min(trim,incoming.Angle-CityRailTerminal.StraightLead*approachMetre);
                        if(i==stops.Count-2)trim=Math.Min(trim,outgoing.Angle-CityRailTerminal.StraightLead*approachMetre);
                        if(trim<=1e-10){points.Add(stops[i]);continue;}
                    }
                    bool rounded = false;
                    for (int attempt = 0; attempt < 2 && !rounded; attempt++, trim *= .5)
                    {
                        var a = incoming.At(1 - trim / incoming.Angle);
                        var b = outgoing.At(trim / outgoing.Angle);
                        rounded = ClearSpan(new Leg(a, stops[i], 0), tile, 0) && ClearSpan(new Leg(stops[i], b, 0), tile, 0) &&
                            TryCorner(points, a, stops[i], b, cosine, tile, halfWidth);
                    }
                    if (rounded) continue;
                }
                points.Add(stops[i]);
            }
            points.Add(stops[stops.Count - 1]);
            return JoinLegs(points);
        }

        static Leg[] JoinLegs(List<PlanetLocation> points)
        {
            var result = new List<Leg>(points.Count - 1);
            double distance = 0;
            for (int i = 1; i < points.Count; i++)
            {
                var leg = new Leg(points[i - 1], points[i], distance);
                if (leg.Angle <= 1e-10) continue;
                result.Add(leg);
                distance = leg.End;
            }
            return result.ToArray();
        }

        // Kept just inside the half tile so the curve's ends stay in the corner tile. Matches
        // FlatPhysicalTrees.CornerTrim, which keeps tree trunks off the same curve.
        const double CornerTrim = FlatPhysicalTrees.CornerTrim;

        bool TryCorner(List<PlanetLocation> points, PlanetLocation entry, PlanetLocation bend, PlanetLocation exit,
            double cosine, int tile, double halfWidth)
        {
            // A short quadratic lies wholly inside the corner's original A* tile. If its full
            // width touches a surveyed bank or the tile boundary, retain the original path.
            int count = Math.Max(3, (int)Math.Ceiling(Math.Acos(Math.Max(-1, Math.Min(1, cosine))) / (Math.PI / 18)));
            var a = PlanetCoordinateSystem.SurfaceNormal(entry);
            var b = PlanetCoordinateSystem.SurfaceNormal(bend);
            var c = PlanetCoordinateSystem.SurfaceNormal(exit);
            int original = points.Count;
            points.Add(entry);
            for (int j = 1; j <= count; j++)
            {
                double t = (double)j / count, s = 1 - t;
                var p = j == count ? exit : Location(a * (s*s) + b * (2*s*t) + c * (t*t));
                p.Altitude = entry.Altitude*s*s + bend.Altitude*2*s*t + exit.Altitude*t*t;
                if (!ClearSpan(new Leg(points[points.Count - 1], p, 0), tile, halfWidth))
                {
                    points.RemoveRange(original, points.Count - original);
                    return false;
                }
                points.Add(p);
            }
            return true;
        }

        static double Smooth01(double ratio)
        {
            double t = Math.Max(0, Math.Min(1, ratio));
            return t * t * (3 - 2 * t);
        }

        bool CrossingTile(PlanetLocation p)
        {
            int cell = TileAt(p);
            return cell >= 0 && (world.Buildings[cell] == Structure.Bridge ||
                empireTiles != null && empireTiles.Contains(cell) &&
                (world.Water[cell] == WaterKind.River || world.Water[cell] == WaterKind.Lake));
        }

        Row[] BuildRows(Leg[] path, double tile, double halfWidthInTiles, double startWidth, double endWidth)
        {
            if (path.Length == 0) return Array.Empty<Row>();
            var result = new List<Row> { new Row { Center = path[0].A } };
            double total=path[path.Length-1].End;
            double reach=approachMetre*(alignment==Alignment.Passenger?512:150);
            double step=approachMetre*(alignment==Alignment.Passenger?8:20);
            foreach (var leg in path)
            {
                int steps = Math.Max(1, (int)Math.Ceiling(leg.Angle / (tile * .16)));
                for (int j = 1; j <= steps; j++)
                {
                    double t = (double)j / steps;
                    var point = leg.At(t);
                    // Subdivide after rounding. Preserve existing span ends
                    // and the bridge quarter points. A 100 m atlas span is too
                    // long to mask a single building beside a station.
                    double span=leg.Angle/steps;
                    int parts=span>tile*.04 && (CrossingTile(result[result.Count-1].Center) || CrossingTile(point))?4:1;
                    if(step>0 && (result[result.Count-1].Distance<reach || total-leg.Start-leg.Angle*t<reach))
                        parts*=(int)Math.Ceiling(span/(step*parts));
                    for(int part=1;part<parts;part++)
                    {
                        double at=(j-1+(double)part/parts)/steps;
                        result.Add(new Row { Center=leg.At(at), Distance=leg.Start+leg.Angle*at });
                    }
                    result.Add(new Row { Center = point, Distance = leg.Start + leg.Angle * t });
                }
            }
            var rows = result.ToArray();
            double length = path[path.Length - 1].End, taper = Math.Min(.38 * tile, length * .45);
            var normals = new PlanetVector[rows.Length];
            for (int i = 0; i < rows.Length; i++) normals[i] = PlanetCoordinateSystem.SurfaceNormal(rows[i].Center);
            for (int i = 0; i < rows.Length; i++)
            {
                var center = normals[i];
                var before = i == 0 ? default : Unit(Cross(normals[i - 1], center));
                var after = i + 1 == rows.Length ? before : Unit(Cross(center, normals[i + 1]));
                if (i == 0) before = after;
                var sum = before + after;
                var across = Magnitude(sum) > 1e-7 ? Unit(sum) : after;
                double width = halfWidthInTiles + (startWidth - halfWidthInTiles) * (1 - Smooth01(rows[i].Distance / taper))
                    + (endWidth - halfWidthInTiles) * (1 - Smooth01((length - rows[i].Distance) / taper));
                // A true reversal that could not be shortened safely pinches here instead of flipping the ribbon.
                double half = PlanetVector.Dot(before, after) < -.93 ? 0 : tile * width / Math.Max(.70, PlanetVector.Dot(across, after));
                var middle = center * Math.Cos(half);
                var offset = across * Math.Sin(half);
                rows[i].HalfTiles = half/tile;
                rows[i].LeftEdge = Location(middle + offset);
                rows[i].RightEdge = Location(middle - offset);
            }
            return rows;
        }

        int TileAt(PlanetLocation p)
        {
            double x = PlanetCoordinateSystem.MapU(p) * world.Width;
            double y = Math.Min(world.Height - 1e-8, PlanetCoordinateSystem.MapV(p) * world.Height);
            return FlatScrollMath.Tile(x, y, world.Width, world.Height);
        }

        float[] PlanBoundaries(int[] tiles)
        {
            var boundaries = new float[tiles.Length + 1];
            int known = 0;
            for (int row = 1; row < rows.Length && known < tiles.Length - 1; row++)
            {
                int tile = rowTiles[row];
                if (tile < 0 || tile == tiles[known]) continue;
                int next = tiles[known + 1] == tile ? known + 1 : Array.IndexOf(tiles, tile, known + 2);
                if (next < 0) continue;
                float at = (float)((rows[row - 1].Distance + rows[row].Distance) * .5 / length);
                for (int i = known + 1; i <= next; i++)
                    boundaries[i] = Mathf.Lerp(boundaries[known], at, (float)(i - known) / (next - known));
                known = next;
            }
            for (int i = known + 1; i <= tiles.Length; i++)
                boundaries[i] = Mathf.Lerp(boundaries[known], 1f, (float)(i - known) / (tiles.Length - known));
            return boundaries;
        }

        WaterKind WaterAt(PlanetLocation p)
        {
            var point = new FlatSeaPoint(PlanetCoordinateSystem.NearestOffset(p.Longitude, PlanetCoordinateSystem.Tau) * (180 / Math.PI),
                Math.Max(-90, Math.Min(90, p.Latitude * (180 / Math.PI))));
            return FlatGeographicSurface.WaterAt(world, point);
        }

        bool IsRoadGround(PlanetLocation p, int requiredTile = -1) =>
            GroundAt(p,requiredTile,false,out _);

        bool GroundAt(PlanetLocation p, int requiredTile, bool survey, out bool deck)
        {
            deck=false;
            double x = PlanetCoordinateSystem.MapU(p) * world.Width;
            double y = Math.Min(world.Height - 1e-8, PlanetCoordinateSystem.MapV(p) * world.Height);
            int tile = FlatScrollMath.Tile(x, y, world.Width, world.Height);
            if (tile < 0 || (requiredTile >= 0 && tile != requiredTile)) return false;
            var kind = WaterAt(p);
            var curves = world.Facts?.RiverCurves;
            // Crossing rights stay with the paid corridor or a player-built
            // bridge. A lake needs a plan, and neither grants ocean passage.
            bool paid=empireTiles!=null && empireTiles.Contains(tile);
            if (kind==WaterKind.Lake) { deck=paid; return paid; }
            if (kind!=WaterKind.Land && kind!=WaterKind.River) return false;
            if (paid || world.Buildings[tile]==Structure.Bridge)
            {
                if (survey)
                {
                    deck=curves!=null && curves.SegmentCount>0
                        ? FlatWaterGeometry.SurveyedRiver(curves,(float)x,(float)y)
                        : kind==WaterKind.River;
                }
                return true;
            }
            // The surveyed margin is wider than half a GroundProbeStep:
            // even a sub-step channel cannot slip between dry probes.
            if(curves==null || curves.SegmentCount==0)return kind==WaterKind.Land;
            return !FlatWaterGeometry.SurveyedRiver(curves,(float)x,(float)y);
        }

        bool ClearSpan(Leg span, int requiredTile, double halfWidth)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(span.Angle / (tileAngle * GroundProbeStep)));
            var across = halfWidth > 0 ? Unit(Cross(PlanetCoordinateSystem.SurfaceNormal(span.A),
                PlanetCoordinateSystem.SurfaceNormal(span.B))) * Math.Sin(halfWidth) : default;
            double radius = Math.Cos(halfWidth);
            for (int j = 0; j <= steps; j++)
            {
                var p = span.At((double)j / steps);
                if (!IsRoadGround(p, requiredTile)) return false;
                if (halfWidth <= 0) continue;
                var middle = PlanetCoordinateSystem.SurfaceNormal(p) * radius;
                if (!IsRoadGround(Location(middle + across), requiredTile) || !IsRoadGround(Location(middle - across), requiredTile)) return false;
            }
            return true;
        }

        // Store distances to the two surveyed abutments, in map cells.
        // Both interpolate linearly even where the entire river is narrower
        // than one normal road segment. Reverse the two components on every
        // other bridge so an interpolated dry gap cannot become another deck.
        Vector2[] banks;
        readonly List<(double from,double to)> crossings=new List<(double,double)>();

        void AddCrossing(double start,double end,double halfWidth,ref double lastBank)
        {
            // Limit the two seats on a dry island to 40% of each side of
            // the actual gap. The island remains dry even for unequal spans.
            double seat=Math.Min(.028,Math.Min(halfWidth*.9,(end-start)*.22));
            double approach=Math.Min(start,seat);
            if (crossings.Count>0)
            {
                double limit=(start-lastBank)*.4;
                var other=crossings[crossings.Count-1];
                crossings[crossings.Count-1]=(other.from,Math.Min(other.to,lastBank+limit));
                approach=Math.Min(approach,limit);
            }
            crossings.Add((start-approach,Math.Min(length/tileAngle,end+seat)));
            lastBank=end;
        }

        void WriteBanks()
        {
            // D3D can supply the primary UV when a mesh has no UV3 stream.
            // Mark the real survey explicitly without allocating a zero stream
            // for every dry lane, rail approach and pavement in the world.
            material.SetFloat(HasBanksId,crossings.Count==0 ? 0 : 1);
            if (crossings.Count==0)
            {
                if (banks!=null) { mesh.uv3=null; banks=null; }
                return;
            }
            banks ??= new Vector2[vertices.Length];
            int k=0;
            for (int i=0;i<rows.Length;i++)
            {
                double d=rows[i].Distance/tileAngle;
                while (k+1<crossings.Count && d>(crossings[k].to+crossings[k+1].from)*.5) k++;
                var crossing=crossings[k];
                var value=new Vector2((float)(d-crossing.from),(float)(crossing.to-d));
                if ((k&1)!=0) value=new Vector2(value.y,value.x);
                banks[3*i]=banks[3*i+1]=banks[3*i+2]=value;
            }
            mesh.uv3=banks;
        }

        void RefreshGroundMask()
        {
            if (sampledLand && terrainRevision == world.EffectiveTerrainRevision && tileRevision == world.TileRevision &&
                ReferenceEquals(groundSurvey, world.GeographicSurface) && ReferenceEquals(groundFacts, world.Facts)) return;
            terrainRevision = world.EffectiveTerrainRevision;
            tileRevision = world.TileRevision;
            groundSurvey = world.GeographicSurface;
            groundFacts = world.Facts;
            sampledLand = true;
            projectedChart = null;
            crossings.Clear();
            double start=-1,lastBank=0;
            bool previousWet=false;
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                int bits = 0;
                if (GroundAt(row.Center,-1,true,out bool wet))
                {
                    bits = Centre;
                    if (IsRoadGround(row.LeftEdge)) bits |= Left;
                    if (IsRoadGround(row.RightEdge)) bits |= Right;
                }
                groundMask[i] = (byte)bits;
                dryJoin[i] = i > 0 && (bits & groundMask[i - 1] & Centre) != 0;
                if (dryJoin[i])
                {
                    // Reuse the permission probes between adjacent rows for
                    // bank detection. Do not resample when the camera moves.
                    var last=rows[i-1];
                    var span=new Leg(last.Center,row.Center,0);
                    int steps=Math.Max(1,(int)Math.Ceiling(span.Angle/(tileAngle*GroundProbeStep)));
                    for (int j=1;j<=steps;j++)
                    {
                        bool hit=wet;
                        if (j<steps && !GroundAt(span.At((double)j/steps),-1,true,out hit))
                        { dryJoin[i]=false; break; }
                        if (hit==previousWet) continue;
                        double lo=(double)(j-1)/steps, hi=(double)j/steps;
                        for (int n=0;n<7;n++)
                        {
                            double mid=(lo+hi)*.5;
                            if (!GroundAt(span.At(mid),-1,true,out bool side)) { dryJoin[i]=false; break; }
                            if (side==previousWet) lo=mid; else hi=mid;
                        }
                        if (!dryJoin[i]) break;
                        double at=(last.Distance+(row.Distance-last.Distance)*(lo+hi)*.5)/tileAngle;
                        if (hit) start=at;
                        else if (start>=0 && at>start)
                        {
                            AddCrossing(start,at,row.HalfTiles,ref lastBank);
                            start=-1;
                        }
                        previousWet=hit;
                    }
                }
                if (!dryJoin[i]) start=-1;
                previousWet=wet;
            }
            WriteBanks();
        }

        void SetRoadSymbolCoverage(bool active)
        {
            if (!roadSymbols || replacesRoadSymbols == active) return;
            replacesRoadSymbols = active;
            for (int i = 1; i < stripMask.Length; i++)
                if (stripMask[i] != 0) ChangeSpanCoverage(i,active);
            UpdateWorkCoverage(true);
        }

        void UpdateWorkCoverage(bool projectionChanged)
        {
            if (workStamps == null) return;
            int paid = replacesRoadSymbols ? Math.Min(workStamps.Length,
                (int)(builtProgress * (workStamps.Length + 1))) : 0;
            if (!projectionChanged && paid == paidStamps) return;
            for (int i = 0; i < Math.Max(paid, paidStamps); i++)
            {
                ref var stamp = ref workStamps[i];
                bool cover = i < paid && stripMask[stamp.Span] != 0;
                if (stamp.Covered == cover) continue;
                roadSymbols.ChangeRoadCoverage(stamp.Tile,cover);
                stamp.Covered = cover;
            }
            paidStamps = paid;
        }

        void ChangeSpanCoverage(int row, bool add)
        {
            var a=rows[row-1]; var b=rows[row];
            roadSymbols.StreetCover?.Change(this,row,a.Center,b.Center,Math.Max(a.HalfTiles,b.HalfTiles),add);
            int start = rowTiles[row - 1], end = rowTiles[row];
            if (start >= 0) roadSymbols.ChangeRoadCoverage(start,add);
            if (end >= 0 && end != start) roadSymbols.ChangeRoadCoverage(end,add);
            // The same rule applies to rural and imperial roads. A gate may
            // replace several waypoints inside its town. Bind the terrain symbols
            // to the visible approach so hiding it restores the exact same set.
            if (row == 1) ReplaceApproach(firstPlanTiles);
            if (row == rowTiles.Length - 1) ReplaceApproach(lastPlanTiles);

            void ReplaceApproach(ArraySegment<int> tiles)
            {
                for (int i = 0; i < tiles.Count; i++)
                {
                    int tile = tiles.Array[tiles.Offset + i];
                    if (tile >= 0 && tile != start && tile != end) roadSymbols.ChangeRoadCoverage(tile, add);
                }
            }
        }

        static readonly Unity.Profiling.ProfilerMarker measureStrip=new("ORBIS.Transport.Ribbons");
        static readonly Unity.Profiling.ProfilerMarker measureDrape=new("ORBIS.Transport.Drape");
        static readonly Unity.Profiling.ProfilerMarker measureSpin=new("ORBIS.Transport.Spin");
        static readonly Unity.Profiling.ProfilerMarker measureMesh=new("ORBIS.Transport.Upload");

        public void Refresh(FlatScrollNavigator nav)
        {
            if (disposed || !renderer) return;
            // Each actually projected, built span owns its tiles at every zoom. Released
            // spans go back to the map in the same frame, including when discovery is deferred.
            if (roadSymbols) SetRoadSymbolCoverage(nav != null);
            if (!nav) { renderer.enabled = false; return; }
            using var zone=measureStrip.Auto();
            RefreshGroundMask();
            FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial,material);
            var worldToLocal = root.transform.worldToLocalMatrix;
            float ppm=nav.CityMetresPerTile>0 ? nav.PixelsPerTile/nav.CityMetresPerTile : 0;
            // Away from a focused street (or when 3D is switched off) the
            // navigator deliberately clears CityMetresPerTile. Zero is then
            // the paper map, where the survey must remain readable.
            bool guide=ShowSurvey && IsPrinted && builtProgress>0 && builtProgress<.9995f &&
                nav.IsDetailed && ppm<2.15f;
            if(guide || surveyInMesh)
            {
                var ink=guide ? new Vector4((float)(length*builtProgress/tileAngle),1-Mathf.SmoothStep(0,1,
                    Mathf.InverseLerp(1.25f,2.15f,ppm)),nav.PixelsPerTile,1) : Vector4.zero;
                if(!surveyUniform.Equals(ink))
                {
                    material.SetVector(SurveyInkId,ink);
                    surveyUniform=ink;
                }
                if(guide)surveyMask??=new byte[rows.Length];
                if(guide!=surveyInMesh){projectedChart=null;surveyInMesh=guide;}
            }
            if(IsPrinted)
            {
                float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.28f,2.15f,ppm));
                if (WorksiteScale>0)
                    blend=Mathf.Max(blend,Mathf.SmoothStep(0,1,Mathf.InverseLerp(4f,10f,WorksiteScale*nav.PixelsPerTile)));
                material.SetFloat(MapStreetId,localPaving ? 1f : blend);
                if(alignment==Alignment.TunnelGuide)RefreshTunnelInk(nav.PixelsPerTile);
            }
            // Only symbols with a legacy, tile-based width need the street
            // transition. Physical carriageways and platform tracks already
            // have the same scale as their buildings, including at a portal.
            bool metric=world.NaturalProvinces!=null || Style==SurfaceStyle.Railway ||
                Style==SurfaceStyle.LightRail || mapClass==StreetClass.Rail;
            float streetBlend = nav.StreetScaleBlend;
            float widthScale = !metric && StreetJoin==null && FarmMouth==null && nav.CityMetresPerTile > 0
                ? Mathf.Pow(Mathf.Clamp(3.8f/(FlatPhysicalTrees.CartRoadHalfWidthInTiles*nav.CityMetresPerTile), .01f,1f),streetBlend)
                : 1f;
            // A tile-sized depth bias can be taller than a cart at street scale.
            // Fade it out with the transport symbols. The shader's depth offset
            // keeps the paving readable with just one centimetre of clearance.
            float tile = (float)tileAngle;
            float metre = nav.CityMetresPerTile > 0 ? tile / nav.CityMetresPerTile : 0;
            float mapLift = Mathf.Clamp(nav.TownReferenceTileAngle * .0025f, 1.5e-6f, .00013f);
            float lift = Mathf.Lerp(mapLift, metre * .01f, streetBlend);
            float bias = metre * .08f * streetBlend;
            if (streetDepthBias != bias)
            {
                material.SetFloat(StreetDepthId, bias);
                streetDepthBias = bias;
            }
            bool sameStrip=!nav.IsAtlas && projectedChart==nav && projectedWidth == widthScale && projectedLift == lift
                && projectedTransform.Equals(worldToLocal) && Mathf.Abs(projectedBuildProgress - builtProgress) <= 0.0005f;
            if (sameStrip && projectedRevision==nav.TownSurfaceRevision)
            {
                renderer.enabled=indices.Count!=0;
                return;
            }
            if (sameStrip && nav.IsTransitioning && shapeRevision==nav.TownShapeRevision &&
                worldToLocal.Equals(Matrix4x4.identity))
            {
                projectedRevision=nav.TownSurfaceRevision;
                if (indices.Count==0) { renderer.enabled=false; return; }
                using(measureSpin.Auto())
                {
                    // Spin both ends of the fold together. Always start
                    // from the surveyed pose, never last frame's floats.
                    if (!spinning)
                    {
                        spinAnchor ??= new Vector3[vertices.Length];
                        Array.Copy(vertices,spinAnchor,vertices.Length);
                        spinning=true;
                    }
                    var delta=nav.TownRotation*Quaternion.Inverse(drapeRotation);
                    var pose=Matrix4x4.Rotate(delta);
                    for(int i=0;i<vertices.Length;i++)vertices[i]=pose.MultiplyPoint3x4(spinAnchor[i]);
                }
                UploadGeometry(true,false);
                return;
            }
            spinning=false;
            shapeRevision=nav.TownShapeRevision;
            drapeRotation=nav.TownRotation;
            projectedChart=nav.IsAtlas?null:nav;
            projectedRevision=nav.TownSurfaceRevision;
            projectedWidth=widthScale;
            projectedLift=lift;
            projectedTransform=worldToLocal;
            projectedBuildProgress=builtProgress;
            double builtCutoff = length * builtProgress + 1e-6;
            float maxHalf = tile * .85f;
            bool positionsChanged = false, topologyChanged = false;
            int previousMask = 0;
            bool ready = nav.TryDrapeDisc(out var pole,out double radiusSquared);
            using(measureDrape.Auto())
            for (int i = 0; i < rows.Length; i++)
            {
                ref readonly var row = ref rows[i];
                int k = i * 3, mask = 0;
                bool builtRow = builtProgress >= 0.9995f || row.Distance <= builtCutoff;
                var centre = directions[k+1];
                var d = centre-pole;
                // A row without either adjacent span cannot contribute a
                // triangle (e.g. underground or jointly printed alignment).
                // Still process its zero mask to release any old coverage.
                if (ready && (builtRow || guide) && (groundMask[i] & Centre) != 0 &&
                    (dryJoin[i] || i+1<rows.Length && dryJoin[i+1]) &&
                    PlanetVector.Dot(d,d)<=radiusSquared &&
                    TryVertex(nav, centre, worldToLocal, lift, k + 1, ref positionsChanged))
                {
                    mask = Centre;
                    var left = directions[k];
                    var right = directions[k+2];
                    if (widthScale < 1)
                    {
                        var middle = centre * (1 - widthScale);
                        left = middle + left * widthScale;
                        right = middle + right * widthScale;
                    }
                    if ((groundMask[i] & Left) != 0 && TryVertex(nav, left, worldToLocal, lift, k, ref positionsChanged) &&
                        (vertices[k] - vertices[k + 1]).sqrMagnitude <= maxHalf * maxHalf) mask |= Left;
                    if ((groundMask[i] & Right) != 0 && TryVertex(nav, right, worldToLocal, lift, k + 2, ref positionsChanged) &&
                        (vertices[k + 2] - vertices[k + 1]).sqrMagnitude <= maxHalf * maxHalf) mask |= Right;
                }
                int join = dryJoin[i] && (sharedSpansHidden == null || !sharedSpansHidden[i]) ? mask & previousMask : 0;
                if ((join & Centre) != 0)
                {
                    // The Markley atlas can wrap a valid neighbor to another sheet. A strip must end at that cut.
                    float maxJump = Mathf.Max(tile * 1.4f, (float)(row.Distance - rows[i - 1].Distance) * 7f);
                    if ((vertices[k + 1] - vertices[k - 2]).sqrMagnitude > maxJump * maxJump) join = 0;
                }
                join = (join & Centre) == 0 ? 0 : join & (Left | Right);
                if(surveyMask!=null)
                {
                    byte pending=guide && !builtRow ? (byte)join : (byte)0;
                    if(surveyMask[i]!=pending){surveyMask[i]=pending;topologyChanged=true;}
                    if(!builtRow)join=0;
                }
                if (stripMask[i] != join)
                {
                    if (replacesRoadSymbols && (stripMask[i] == 0 || join == 0)) ChangeSpanCoverage(i,join != 0);
                    stripMask[i] = (byte)join;
                    topologyChanged = true;
                }
                previousMask = mask;
            }
            UpdateWorkCoverage(topologyChanged);
            UploadGeometry(positionsChanged,topologyChanged);
        }

        void UploadGeometry(bool positionsChanged,bool topologyChanged)
        {
            using var upload=measureMesh.Auto();
            if (positionsChanged)
            {
                mesh.SetVertices(vertices);
                if (rowCentres != null)
                {
                    for (int k = 0; k < vertices.Length; k += 3)
                        rowCentres[k] = rowCentres[k + 1] = rowCentres[k + 2] = vertices[k + 1];
                    mesh.SetUVs(1, rowCentres);
                }
            }
            if (topologyChanged)
            {
                indices.Clear();
                for (int i = 1; i < rows.Length; i++)
                {
                    int start = (i - 1) * 3;
                    int drawn=stripMask[i] | (surveyInMesh ? surveyMask[i] : 0);
                    if ((drawn & Left) != 0) AddHalf(start);
                    if ((drawn & Right) != 0) AddHalf(start + 1);
                }
                mesh.SetTriangles(indices, 0, false);
            }
            if (positionsChanged || topologyChanged) mesh.RecalculateBounds();
            renderer.enabled = indices.Count != 0;
        }

        bool TryVertex(FlatScrollNavigator nav, PlanetVector direction, Matrix4x4 inverse, float lift, int slot, ref bool changed)
        {
            if (!nav.TryDrapeCityVertex(direction, lift, out var ground)) return false;
            var p = inverse.MultiplyPoint3x4(ground);
            // Unity's approximate Vector3 == tolerance is larger than some close-up overlay motions.
            if (!vertices[slot].Equals(p)) { vertices[slot] = p; changed = true; }
            return true;
        }

        void AddHalf(int a)
        {
            indices.Add(a); indices.Add(a + 3); indices.Add(a + 1);
            indices.Add(a + 1); indices.Add(a + 3); indices.Add(a + 4);
        }

        public void Dispose()
        {
            if (disposed) return;
            SetRoadSymbolCoverage(false);
            disposed = true;
            if (renderer) renderer.enabled = false;
            Release(root); Release(mesh); Release(material);
        }

        static void Release(UnityEngine.Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj); else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
