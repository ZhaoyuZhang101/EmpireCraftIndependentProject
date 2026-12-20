using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    // One independently disposable mesh. Only CreateMesh touches Unity objects.
    internal sealed partial class CityStreetPaving
    {
        // TEXCOORD0 = metres. TEXCOORD1 = surface, signed distance from kerb (or asphalt half-length).
        // Keep the surface numbers in sync with CityStreetPaving.cginc.
        enum Surface
        {
            Plain, Earth, Grass, Crops, Setts, Flags, Brick, Concrete, Track,
            Planks, Macadam, Asphalt, Avenue, Motorway, Ballast
        }

        const float RoadY = .056f, WalkY = .101f, BallastY = .043f;
        const double Lip = .068; // fraction of a pavement occupied by its bevel
        const double Eps = 1e-8, CornerReach = 6;
        static Color32 C(byte r, byte g, byte b) => new Color32(r, g, b, 255);
        static Color32 Tint(Color32 a, Color32 b, double mix) =>
            C((byte)(a.r + (b.r - a.r) * mix), (byte)(a.g + (b.g - a.g) * mix), (byte)(a.b + (b.b - a.b) * mix));
        static Vector3 V(CityPoint p, float y) => new Vector3((float)p.X, y, (float)p.Y);
        static Vector2 UV(CityPoint p, CityPoint u) => new Vector2((float)CityPoint.Dot(p, u), (float)CityPoint.Dot(p, u.Perp));

        // Walk links are cut out of the same clipped polygons as the visible kerb.
        // A centreline offset cannot follow the outside of a bend or a chamfer.
        internal readonly List<(CityPoint a, CityPoint b, float room)> Footways = new();
        readonly List<Vector3> vertices, normals;
        // Pack the material fields once on the baker. The renderer can then
        // copy each stream directly, without re-interleaving the entire mesh
        // after each extra attribute. Positions stay available to bridge casts.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        internal struct PavingInk
        {
            internal Color32 Colour;
            internal Vector2 UV,Data;
        }
        readonly List<PavingInk> ink;
        static VertexAttributeDescriptor[] Layout(bool marked)
        {
            var channels=new VertexAttributeDescriptor[marked?6:5];
            channels[0]=new(VertexAttribute.Position,VertexAttributeFormat.Float32,3,0);
            channels[1]=new(VertexAttribute.Normal,VertexAttributeFormat.Float32,3,1);
            channels[2]=new(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4,2);
            channels[3]=new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2,2);
            channels[4]=new(VertexAttribute.TexCoord1,VertexAttributeFormat.Float32,2,2);
            if(marked)channels[5]=new(VertexAttribute.TexCoord2,VertexAttributeFormat.Float32,4,3);
            return channels;
        }
        static readonly VertexAttributeDescriptor[] plainLayout=Layout(false),markedLayout=Layout(true);
        readonly List<int> triangles;
        bool lowDetail;

        CityStreetPaving(int capacity,StagingPool storage=null)
        {
            owner=storage;
            buffers=storage?.Take(capacity)??new Staging();
            buffers.Begin(capacity);
            vertices=buffers.Vertices;
            normals=buffers.Normals;
            ink=buffers.Ink;
            triangles=buffers.Triangles;
        }

        internal Mesh CreateMesh()=>CreateMesh(new Mesh());

        // A speculative caller owns the shell even if a buffer copy fails.
        internal Mesh CreateMesh(Mesh mesh)
        {
            mesh.name = "City streets and courtyards";
            mesh.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            int n=vertices.Count;
            if(n==0)return mesh;
            mesh.SetVertexBufferParams(n,markings==null?plainLayout:markedLayout);
            mesh.SetVertexBufferData(vertices,0,0,n,0);
            mesh.SetVertexBufferData(normals,0,0,n,1);
            mesh.SetVertexBufferData(ink,0,0,n,2);
            if(markings!=null)mesh.SetVertexBufferData(markings,0,0,n,3);
            mesh.SetTriangles(triangles, 0, true);
            return mesh;
        }

        void Vertex(Vector3 position, Vector3 normal, Color32 colour, Vector2 tex, Surface surface, float detail)
        {
            vertices.Add(position); normals.Add(normal);
            ink.Add(new PavingInk{Colour=colour,UV=tex,Data=new Vector2((int)surface,detail)});
        }

        void Triangle(int a, int b, int c)
        {
            Vector3 cross = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            float facing = Vector3.Dot(cross, normals[a]);
            if (Math.Abs(facing) < 1e-7f || facing * facing < cross.sqrMagnitude * .995f) return; // corners which collapsed during conversion to float
            triangles.Add(a);
            triangles.Add(facing > 0 ? b : c);
            triangles.Add(facing > 0 ? c : b);
        }

        internal List<CityYard> Yards { get; private set; }
        // True only if this immutable plan had no spatial omissions. A vertex
        // count is not a coverage test: two disjoint sheets can have the same size.
        internal bool WholePlan { get; private set; }

        internal static CityStreetPaving Bake(CityGrowth city, CityLayout layout, CityPoint centre, double halfExtent,
            CityStreetJoin[] joins=null,int key=0,StagingPool storage=null,CityParcelIndex parcels=null,bool lowDetail=false,
            int plannedVertices=0,Action<IReadOnlyList<CityYard>> surveyedYards=null)
        {
            if (city == null || layout == null || halfExtent <= 0) return new CityStreetPaving(0);
            var g = city.Graph;
            var corner = new CityPoint(halfExtent, halfExtent);
            var roads = new Dictionary<int, Road>();
            var visible = new List<Road>();
            var soil = C(city.Site.Soil.r, city.Site.Soil.g, city.Site.Soil.b);
            double widest = CityStreetGraph.HalfWidth(StreetClass.Expressway) + .5;

            Road GetRoad(StreetEdge e)
            {
                if (!roads.TryGetValue(e.Id, out var r))
                {
                    if(joins==null || joins.Length==0 || e.Class!=StreetClass.Trunk || e.Bridge)
                    {
                        roads.Add(e.Id,r=new Road(g,e,city.Era,soil));
                        return r;
                    }
                    var a=g.PA(e);var b=g.PB(e);
                    foreach(var join in joins)
                    {
                        a=join.Trim(key,a);
                        b=join.Trim(key,b);
                    }
                    roads.Add(e.Id,r=new Road(e.Id,a,b,e.Class,g.PavedHalfWidth(e.Class),
                        e.Bridge,e.Era,city.Era,soil,false,g));
                }
                return r;
            }

            foreach (int id in g.EdgesNear(centre - corner, centre + corner, widest))
            {
                var r = GetRoad(g.Edges[id]);
                if (r.Length > .001 && r.InView(centre, halfExtent)) visible.Add(r);
            }
            int localCount=visible.Count;
            var border = joins?.Length > 0 ? BorderRoads(joins,key,soil,centre,halfExtent,visible) : null;
            // Bridge members are additional to the road surface. Reserve their
            // main span here to avoid doubling every vertex stream at the end.
            // Modern bevels and sidewalks average about 135 vertices per
            // street here. The coarse sheet omits the separate kerb panel.
            int capacity=visible.Count*(city.Era<=1?70:city.Era>=4 && !lowDetail?142:105);
            foreach(var span in layout.Bridges)
            {
                var mid=(span.Start+span.End)*.5;
                if(Math.Max(Math.Abs(mid.X-centre.X),Math.Abs(mid.Y-centre.Y))<=halfExtent+span.Length*.5+span.Half)
                    capacity+=BridgePanels(span.Length,lowDetail)*(lowDetail?168:216)+560;
            }
            capacity+=FrontageVertices(layout,centre,halfExtent,lowDetail);
            var mesh = new CityStreetPaving(Math.Max(capacity,plannedVertices),storage) { lowDetail=lowDetail };
            int streetCount=0;
            foreach(var e in g.Edges)if(e.Alive)streetCount++;
            mesh.WholePlan=streetCount==localCount;
            if(mesh.WholePlan && joins!=null)
            {
                int total=localCount;
                foreach(var link in joins)
                    if(link.A==key)total+=link.PathA.Length-1;
                mesh.WholePlan=visible.Count==total;
            }
            mesh.Ground(city, layout, centre, halfExtent, soil);
            mesh.Yards=CityStreetYards.Survey(city,layout,centre,halfExtent);
            // The receiver copies value data now. Later viaduct clearances
            // may still remove pitches before this sheet can be drawn.
            surveyedYards?.Invoke(mesh.Yards);
            mesh.SurveyRoads(city,visible,border,GetRoad,soil);
            if(city.Era>=5)mesh.ResolveCrossings(g,layout,parcels);
            if(border!=null && city.Era>=5)mesh.MarkJoinedCrossings(border);
            mesh.PaveGreenways(city,layout,centre,halfExtent);
            if(city.Era>=4)mesh.PaveIslands(g,visible);
            mesh.bridgeStart=mesh.vertices.Count;
            mesh.bridgeIndex=mesh.triangles.Count;
            foreach(var span in layout.Bridges)
            {
                var mid=(span.Start+span.End)*.5;
                if (Math.Max(Math.Abs(mid.X-centre.X),Math.Abs(mid.Y-centre.Y)) > halfExtent+span.Length*.5+span.Half)
                {
                    mesh.WholePlan=false;
                    continue;
                }
                mesh.CrossingDeck(span,GetRoad(g.Edges[span.Edge]),city.Era);
            }
            mesh.bridgeEnd=mesh.vertices.Count;
            mesh.bridgeIndexEnd=mesh.triangles.Count;
            if(city.Era>=5)mesh.FinishSignals(city,layout,parcels);
            mesh.SeatViaduct(city,layout,joins,key,parcels,centre,halfExtent);
            if(mesh.Clearances!=null)mesh.Yards.RemoveAll(y=>mesh.Clearances.Blocked(y.Centre,y.Centre,y.Radius));
            mesh.FillMarkings();
            return mesh;
        }

        void SurveyRoads(CityGrowth city,List<Road> visible,List<Road> border,Func<StreetEdge,Road> getRoad,Color32 soil)
        {
            var g=city.Graph;
            double widest = CityStreetGraph.HalfWidth(StreetClass.Expressway) + .5;
            var neighbours = new List<Road>();
            var nearby = new List<Road>();
            foreach (var r in visible)
            {
                // The upper carriageway is drawn by CrossingDeck only.
                // A ground duplicate would cut holes in the lower sidewalks.
                if (r.Flyover) continue;
                if (r.Rail) { Railway(r, city.Era); continue; }
                // Include outside neighbours of a visible edge. A camera pan must not alter a junction.
                neighbours.Clear(); nearby.Clear();
                double left = Math.Min(r.A.X, r.B.X), right = Math.Max(r.A.X, r.B.X);
                double bottom = Math.Min(r.A.Y, r.B.Y), top = Math.Max(r.A.Y, r.B.Y);
                foreach (int id in g.EdgesNear(r.A, r.B, widest + r.Half + CornerReach))
                {
                    var e = g.Edges[id];
                    if (id == r.Id || e.Class == StreetClass.Rail) continue;
                    var other = getRoad(e);
                    if (other.Flyover || other.Length <= .001) continue;
                    // Grid cells extend well beyond the clipped street. Only
                    // reject disjoint bounds, keeping the exact distance test
                    // and original order for all possible corner contacts.
                    double pad = r.Half + other.Half + CornerReach + Eps;
                    var a = other.A; var b = other.B;
                    if (a.X < left-pad && b.X < left-pad || a.X > right+pad && b.X > right+pad ||
                        a.Y < bottom-pad && b.Y < bottom-pad || a.Y > top+pad && b.Y > top+pad) continue;
                    if (r.Touches(other)) neighbours.Add(other);
                    else if (!r.Touches(other, CornerReach)) continue;
                    nearby.Add(other);
                }
                if(border!=null) AddBorderCuts(r,border,neighbours,nearby);
                PaveStreet(g,r,neighbours,nearby,city.Era,soil);
            }
        }

        // A capsule made of straight facets. On a facet the distance from the outer edge,
        // measured in pavement widths, is affine. Its maximum over the facets describes the
        // whole road: -1 is the kerb, 0 is the outside of the walk.
        readonly struct Plane
        {
            public readonly CityPoint N;
            public readonly double Offset;
            public Plane(CityPoint n, double offset) { N = n; Offset = offset; }
            public double At(CityPoint p) => p.X*N.X + p.Y*N.Y + Offset;
            public static Plane operator -(Plane a, Plane b) => new Plane(a.N - b.N, a.Offset - b.Offset);
            public Plane Level(double h) => new Plane(N, Offset - h);
            public Plane Bisect(Plane other) => new Plane((N + other.N) * .5, (Offset + other.Offset) * .5);
            public Plane Mix(Plane other,double blend,double trim) =>
                new Plane(N+(other.N-N)*blend,Offset+(other.Offset-Offset)*blend-trim);
        }

        const int Cap = 4;
        sealed class Road
        {
            public readonly int Id;
            public readonly CityPoint A, B, U, L, Mid;
            public readonly double Half, Length, Walk;
            public readonly Surface Finish;
            public readonly Color32 Stone;
            public readonly bool Rail, Bridge, Tracks, Motorway, Flyover;
            public bool Guide => !Motorway && Kind!=StreetClass.Lane && Finish>=Surface.Asphalt && Walk>=.81;
            public readonly CityPoint[] Rim;
            public readonly Plane[] Planes;
            public readonly Bend Start,End;
            public readonly int Side,Sectors;
            public Stripe Pitch;

            public readonly bool Join;
            public readonly StreetClass Kind;
            public bool StartMouth,EndMouth,OpenStart,OpenEnd;
            public double ChainAt,ChainLength,StartSlope,EndSlope,RailA,RailB;
            public JoinedPaint Curve;

            public Road(CityStreetGraph graph, StreetEdge e, int era, Color32 soil)
                : this(e.Id,graph.PA(e),graph.PB(e),e.Class,graph.PavedHalfWidth(e.Class),e.Bridge,e.Era,era,soil,false,graph) { }

            public Road(int id,CityPoint start,CityPoint end,StreetClass kind,double half,bool bridge,
                int built,int era,Color32 soil,bool join,CityStreetGraph graph=null,
                double unit=1,Bend tipA=default,Bend tipB=default)
            {
                Kind=kind;
                Join=join;
                Motorway = kind == StreetClass.Expressway;
                Id = id; Bridge = bridge; Rail = kind == StreetClass.Rail;
                Flyover=Motorway && bridge && !join && graph!=null && CityBridgeSurvey.IsFlyover(graph,graph.Edges[id]);
                A = start; B = end; Mid = (A + B) * .5;
                Length = (B - A).Length; U = (B - A).Normalized; L = U.Perp;
                Tracks = era <= 1;
                Half = half;
                ChainLength=Length;
                if (Rail || Length <= .001) return;
                Walk = Tracks ? Half : .32 * unit + Half * .163;
                bool lane = kind == StreetClass.Lane, local = kind == StreetClass.Street;
                if (Tracks)
                {
                    Finish = Surface.Track;
                    Stone = Tint(soil, C(233, 214, 180), kind == StreetClass.Trunk ? .57 : .41);
                }
                else if (era <= 3 || lane && built <= 3 || era == 4 && local && built <= 3)
                {
                    Finish = lane || local ? Surface.Setts : Surface.Flags;
                    Stone = lane ? Tint(soil, C(190, 173, 147), .72)
                        : local ? C(191, 176, 152) : kind == StreetClass.Arterial ? C(209, 192, 163) : C(201, 182, 154);
                }
                else if (era == 4)
                {
                    Finish = local || lane ? Surface.Brick : Surface.Macadam;
                    Stone = local || lane ? C(158, 132, 111) : C(141, 134, 121);
                }
                else
                {
                    Finish = kind == StreetClass.Expressway ? Surface.Motorway : lane || local ? Surface.Asphalt : Surface.Avenue;
                    Stone = lane || local ? C(133, 130, 122) : C(105, 105, 101);
                }
                // Only a bend's exposed arc needs extra facets. The buried side of
                // each cap keeps its original four clipping planes. At most 30
                // facets per road, including both sides (see Subtract's bitset).
                Start=graph==null ? tipA : InspectBend(graph,this,false);
                End=graph==null ? tipB : InspectBend(graph,this,true);
                Side=End.Count+1;
                Sectors=Side+Start.Count+1;
                Rim = new CityPoint[Sectors]; Planes = new Plane[Sectors];
                AddEnd(0,End,B,U);
                AddEnd(Side,Start,A,U*-1);
                for (int i = 0; i < Sectors; i++)
                {
                    var normal = (Rim[i] - Rim[(i + 1) % Sectors]).Normalized.Perp;
                    if(i==0 || i==Side)normal*=1/Walk;
                    else
                    {
                        // The cap can have unequal angular steps. Its affine
                        // radial distance has to reach zero at the same axis.
                        double chord=CityPoint.Dot(normal,Rim[i]-(i<Side?B:A));
                        normal*=Half/(Walk*chord);
                    }
                    Planes[i] = new Plane(normal, -CityPoint.Dot(Rim[i], normal));
                }

                void AddEnd(int first,Bend bend,CityPoint centre,CityPoint axis)
                {
                    for(int k=0;k<=bend.Count;k++)
                    {
                        double t=bend.Bearing(k);
                        var offset=bend.Offset(axis,t)*Half;
                        Rim[(first+1+k)%Sectors]=centre+offset;
                    }
                }
            }

            public bool Spans(CityPoint p)
            {
                double d = CityPoint.Dot(p - A, U);
                return d > .005 && d < Length - .005;
            }

            public bool InView(CityPoint p, double h)
            {
                // Separating axes of the square and the buffered line segment.
                return Math.Abs(p.X - Mid.X) <= h + Half + Math.Abs(B.X - A.X) * .5 &&
                    Math.Abs(p.Y - Mid.Y) <= h + Half + Math.Abs(B.Y - A.Y) * .5 &&
                    Math.Abs(CityPoint.Dot(p - Mid, L)) <= h * (Math.Abs(L.X) + Math.Abs(L.Y)) + Half;
            }

            public bool Touches(Road r, double extra = 0)
            {
                // The street graph is planar; every crossing has already been split at a shared node.
                double reach = Half + r.Half + extra;
                return CityGeometry.SegmentDistance(r.A, A, B, out _) < reach ||
                    CityGeometry.SegmentDistance(r.B, A, B, out _) < reach ||
                    CityGeometry.SegmentDistance(A, r.A, r.B, out _) < reach ||
                    CityGeometry.SegmentDistance(B, r.A, r.B, out _) < reach;
            }
        }

        // Intersect the lower envelope of the roads on the CPU. Only one road owns any
        // piece of pavement, even at acute junctions or on a link shorter than a street is wide.
        // Pool the scratch polygons per bake rather than allocating per cut.
        readonly Stack<List<CityPoint>> pool = new Stack<List<CityPoint>>();
        readonly List<List<CityPoint>> pieces = new List<List<CityPoint>>();
        List<CityPoint> Rent() => pool.Count > 0 ? pool.Pop() : new List<CityPoint>(10);
        void Return(List<CityPoint> p) { p.Clear(); pool.Push(p); }

        static void Split(List<CityPoint> polygon, Plane plane, List<CityPoint> below, List<CityPoint> above)
        {
            var a = polygon[polygon.Count - 1];
            double da = plane.At(a);
            for (int i = 0; i < polygon.Count; i++)
            {
                var b = polygon[i];
                double db = plane.At(b);
                if (da < -Eps && db > Eps || da > Eps && db < -Eps)
                {
                    var hit = CityPoint.Lerp(a, b, da / (da - db));
                    below.Add(hit); above.Add(hit);
                }
                if (db <= Eps) below.Add(b);
                if (db >= -Eps) above.Add(b);
                a = b; da = db;
            }
        }

        void Subtract(List<CityPoint> polygon, Plane face, Road owner, Road neighbour)
        {
            // The portion where every neighbour plane lies below this facet is convex.
            // Test separation first so distant caps don't split a long straight street.
            int cuts = 0, count = polygon.Count;
            // Keep the common triangle/quad in locals while testing every
            // plane of a neighbour. Collapsed clips still take the full loop.
            CityPoint v0 = default, v1 = default, v2 = default, v3 = default;
            if (count >= 3) { v0 = polygon[0]; v1 = polygon[1]; v2 = polygon[2]; }
            if (count >= 4) v3 = polygon[3];
            for (int k = 0; k < neighbour.Sectors; k++)
            {
                // Check both long sides first. The mask still refers to the
                // original rim order, which determines every actual split.
                int i = k == 1 ? neighbour.Side : k == neighbour.Side ? 1 : k;
                ref readonly var plane = ref neighbour.Planes[i];
                double x = plane.N.X - face.N.X, y = plane.N.Y - face.N.Y;
                double c = plane.Offset - face.Offset;
                bool pos = false, neg = false;
                int j = 0;
                if (count >= 3)
                {
                    double d0 = v0.X*x + v0.Y*y + c;
                    double d1 = v1.X*x + v1.Y*y + c;
                    double d2 = v2.X*x + v2.Y*y + c;
                    pos = (d0 > Eps) | (d1 > Eps) | (d2 > Eps);
                    neg = (d0 < -Eps) | (d1 < -Eps) | (d2 < -Eps);
                    j = 3;
                    if (count >= 4)
                    {
                        double d3 = v3.X*x + v3.Y*y + c;
                        pos |= d3 > Eps; neg |= d3 < -Eps;
                        j = 4;
                    }
                }
                for (; j < count && !(pos && neg); j++)
                {
                    var p = polygon[j];
                    double d = p.X*x + p.Y*y + c;
                    pos |= d > Eps; neg |= d < -Eps;
                }
                if (!neg && (pos || owner.Id < neighbour.Id)) { pieces.Add(polygon); return; }
                if (pos) cuts |= 1 << i;
            }
            int start = pieces.Count;
            var rest = polygon;
            for (int i = 0; i < neighbour.Sectors && rest.Count >= 3; i++)
            {
                if ((cuts & (1 << i)) == 0) continue;
                var inside = Rent(); var outside = Rent();
                Split(rest, neighbour.Planes[i] - face, inside, outside);
                if (rest != polygon) Return(rest);
                if (outside.Count >= 3) pieces.Add(outside); else Return(outside);
                rest = inside;
            }
            if (rest.Count < 3)
            {
                // Separated by a corner. Reuse the intact polygon, not a collection of slivers.
                for (int i = start; i < pieces.Count; i++) Return(pieces[i]);
                pieces.RemoveRange(start, pieces.Count - start);
                pieces.Add(polygon);
            }
            else Return(polygon);
            if (rest != polygon) Return(rest);
        }

        // At a gentle bend the two end caps meet partway along their first
        // chords, cutting a notch in both kerbs. Move each visible half to
        // the same circular bisector. Keep the survey intact for walk links.
        static readonly double CapSlope = Math.Tan(.5 * Math.PI / Cap);
        static readonly double CapCos = Math.Cos(Math.PI / Cap);
        readonly struct RoundCap
        {
            readonly CityPoint centre, forward, shift, across;
            readonly double inner;
            internal readonly CityPoint Normal, RimNormal;

            internal RoundCap(Road road, CityPoint centre, CityPoint forward,
                CityPoint outside, CityPoint mid, double sine, double gain)
            {
                this.centre = centre;
                this.forward = forward;
                shift = mid * gain;
                across = forward - mid * sine;

                // Even at the bisector the existing walk centre and both
                // passing lanes must stay clear of the raised lip. On narrow
                // streets allow less motion there than at the outside edge.
                double full = (TownCrowdRoute.LaneWidth + .005) * Math.Sqrt(1 + CapSlope * CapSlope);
                double spare = (.51 - Lip) * road.Walk - full;
                double path = road.Half - .49 * road.Walk;
                inner = Math.Clamp(spare / ((path - spare) * gain * sine), 0, 1);
                double slope = (CapSlope - gain * inner * CityPoint.Dot(outside, mid)) / (1 + gain * inner * sine);
                Normal = (outside + forward * slope) * (1 / road.Walk);
                RimNormal = (outside + forward * (CapSlope - gain)).Normalized;
            }

            internal bool Active => forward.X != 0 || forward.Y != 0;

            // The far end of a short neighbour may expose a second fragment
            // of this same facet beyond the bisector. Leave that tip alone.
            internal bool Owns(List<CityPoint> part)
            {
                foreach (var p in part)
                    if (CityPoint.Dot(p - centre, across) > 1e-6) return false;
                return true;
            }

            internal CityPoint Apply(CityPoint p, double d)
            {
                double weight = inner + (1 - inner) * Math.Clamp((d - Lip) / (1 - Lip), 0, 1);
                return p + shift * (CityPoint.Dot(p - centre, forward) * weight);
            }
        }

        static RoundCap RoundBend(Road road, int sector, List<Road> near)
        {
            if (road.Tracks || road.Bridge) return default;
            bool end = sector < road.Side;
            var at = end ? road.B : road.A;
            var along = end ? road.U : road.U * -1;
            foreach (var other in near)
            {
                if (other.Tracks || other.Bridge || other.Half != road.Half || road.Join != other.Join) continue;
                CityPoint next;
                if (other.A.Equals(at) && !other.OpenStart) next = other.U;
                else if (other.B.Equals(at) && !other.OpenEnd) next = other.U * -1;
                else continue;
                double turn = CityPoint.Cross(along, next);
                if (CityPoint.Dot(along, next) <= CapCos + 1e-6 || Math.Abs(turn) < .001 ||
                    (turn > 0) != (sector == (end ? 1 : road.Side + 1))) continue;
                int side = turn > 0 ? -1 : 1;
                var a = along.Perp * side;
                var b = next.Perp * side;
                var mid = (a + b).Normalized;
                double sine = CityPoint.Dot(along, mid);
                double gain = CapSlope - sine / (1 + CityPoint.Dot(a, mid));
                double oldHalf = road.Half / (1 + gain * sine);
                var tip = at + mid * road.Half;
                // Require a clear wedge on both arms. A supporting tangent of
                // each third capsule has to separate it from the old and new
                // tips, the two side corners and the tapered inner cuts.
                foreach (var cut in near)
                {
                    if (cut == other) continue;
                    if (cut.A.Equals(at) || cut.B.Equals(at)) return default;
                    double distance = CityGeometry.SegmentDistance(tip, cut.A, cut.B, out double t);
                    if (distance <= cut.Half + .001) return default;
                    var n = (tip - CityPoint.Lerp(cut.A, cut.B, t)) * (1 / distance);
                    double origin = CityPoint.Dot(at - tip, n) + distance;
                    double limit = cut.Half > road.Half ? 1 : road.Half / road.Walk;
                    if (origin < cut.Half - cut.Walk * limit + .001 ||
                        origin + oldHalf * CityPoint.Dot(mid, n) <= cut.Half + .001 ||
                        origin + road.Half * Math.Min(CityPoint.Dot(a, n), CityPoint.Dot(b, n)) <= cut.Half + .001)
                        return default;
                }
                return new RoundCap(road, at, along, a, mid, sine, gain);
            }
            return default;
        }

        void Street(Road road, List<Road> neighbours, int era, List<Road> nearby)
        {
            int Side=road.Side,Sectors=road.Sectors;
            for (int i = 0; i < Sectors; i++)
            {
                // A marking break inside a straight street is not a new
                // cul-de-sac. Its two rectangular arms share a flush edge.
                if(i!=0 && i!=Side && (i<Side ? road.OpenEnd : road.OpenStart))continue;
                Plane plane = road.Planes[i];
                int first=i<Side?0:Side;
                var bend=i<Side?road.End:road.Start;
                var cap = bend.Count==Cap && (i-first==1 || i-first==Cap) ? RoundBend(road, i, nearby) : default;
                var poly = Rent();
                if (i == 0) poly.Add(road.A);
                else if (i == Side) poly.Add(road.B);
                poly.Add(road.Rim[i]); poly.Add(road.Rim[(i + 1) % Sectors]);
                poly.Add(i < Side ? road.B : road.A);
                if (!road.Tracks)
                {
                    var body = Rent(); var walk = Rent();
                    Split(poly, plane.Level(-1), body, walk);
                    Return(poly);
                    ClipRoad(body, road, plane, neighbours, true);
                    foreach (var part in pieces)
                    {
                        Panel(part, plane, road, 0, era, cap.Active && cap.Owns(part) ? cap : default);
                        Return(part);
                    }
                    pieces.Clear();
                    poly = walk;
                }
                // Dirt lanes have no separate sidewalk. Give the trunk the
                // full crossing so a farm lane cannot cut a triangular point
                // halfway through the main road.
                ClipRoad(poly, road, plane, neighbours, road.Tracks);
                bool straight = i == 0 || i == Side;
                foreach (var part in pieces)
                {
                    // Only dry grade here. Each surveyed channel gets its own
                    // raised abutments, piers and rails after all streets are joined.
                    bool round = cap.Active && cap.Owns(part);
                    var a = part[part.Count - 1];
                    foreach (var b in part)
                    {
                        if (Math.Abs(plane.At(a)) < Eps && Math.Abs(plane.At(b)) < Eps)
                        {
                            if (round) Wall(cap.Apply(a, 1), cap.Apply(b, 1), -.006f, WalkY,
                                V(cap.RimNormal, 0), C(183, 163, 135));
                            else Wall(a,b,-.006f,road.Tracks ? RoadY : WalkY,V(plane.N.Normalized,0),C(183,163,135));
                        }
                        a = b;
                    }
                    if (road.Tracks) Panel(part, plane, road, 0, era);
                    else if (round) Kerb(part, road, plane, era, cap);
                    else Sidewalk(part, road, plane, era, neighbours, straight, nearby);
                    Return(part);
                }
                pieces.Clear();


            }
        }

        void ClipRoad(List<CityPoint> shape, Road road, Plane plane, List<Road> neighbours, bool carriageway)
        {
            pieces.Add(shape);
            foreach (var other in neighbours)
            {
                int count = pieces.Count;
                if (count == 0) break;
                // Let the main carriageway pass through a crossing uninterrupted. Walks and
                // roads of equal rank still meet at their shared mitre.
                double tolerance=road.Tracks?.01:0;
                if (carriageway && other.Half < road.Half-tolerance) continue;
                Plane test = carriageway && other.Half > road.Half+tolerance ?
                    new Plane(default,road.Tracks?0:-1) : plane;
                for (int n = 0; n < count; n++) Subtract(pieces[n], test, road, other);
                pieces.RemoveRange(0, count);
            }
        }

        void Sidewalk(List<CityPoint> polygon, Road road, Plane plane, int era, List<Road> neighbours, bool straight, List<Road> nearby)
        {
            // Clip off the point of a pavement corner. Both adjoining walks construct the
            // same bevel from their two distance planes, including at an oblique junction.
            var rest = polygon;
            const double bevel = .43;
            if (straight)
            {
                foreach (var other in neighbours)
                {
                    if (Math.Abs(CityPoint.Dot(road.U, other.U)) > .9) continue;
                    bool primary=era>=5 && Math.Max(road.Half,other.Half)>=7;
                    for (int i = 0; i <= other.Side && rest.Count >= 3; i += other.Side)
                    {
                        Plane side = other.Planes[i], gap = side - plane;
                        // Locate the full corner before testing this clipped piece: cuts by
                        // a third road may leave just half a bevel in a given polygon.
                        double det = CityPoint.Cross(plane.N, side.N);
                        var ds = side.N.Perp * (-1 / det);
                        var dt = plane.N.Perp * (1 / det);
                        var corner = road.A - ds * plane.At(road.A) - dt * side.At(road.A);
                        var foot = corner - ds - dt;
                        double cosine=CityPoint.Dot(plane.N,side.N)*road.Walk*other.Walk;
                        double radius=primary?0:LocalCornerRadius(road,other,era,cosine);
                        double leftGap=radius>0?radius*(1-cosine)/road.Walk:bevel*2;
                        double rightGap=radius>0?radius*(1-cosine)/other.Walk:bevel*2;
                        var left = corner + ds * leftGap;
                        var right = corner + dt * rightGap;
                        if (!road.Spans(foot) || !road.Spans(left) || !road.Spans(right)
                            || !other.Spans(foot) || !other.Spans(left) || !other.Spans(right)) continue;
                        bool touches = false;
                        foreach (var q in rest)
                        {
                            if (gap.At(q) < -Eps) { touches = false; break; }
                            if (gap.At(q) < rightGap) touches = true;
                        }
                        if (!touches) continue;

                        // Keep a conventional mitre in a three-way overlap. Both sides use
                        // the same clearance test, so they always meet at the same height.
                        double reach = Math.Max((foot - corner).Length, Math.Max((left - corner).Length, (right - corner).Length));
                        if (reach > CornerReach) continue;
                        foreach (var blocker in nearby)
                        {
                            if (blocker == other) continue;
                            if((primary || radius>0) &&
                               (CoveredEnd(road,blocker) || CoveredEnd(other,blocker)))continue;
                            double d = CityGeometry.SegmentDistance(corner, blocker.A, blocker.B, out double t);
                            if (d >= reach + blocker.Half) continue;
                            var away = (corner - CityPoint.Lerp(blocker.A, blocker.B, t)).Normalized;
                            double nearest = Math.Min(CityPoint.Dot(foot - corner, away),
                                Math.Min(CityPoint.Dot(left - corner, away), CityPoint.Dot(right - corner, away)));
                            if (d + nearest <= blocker.Half + .001) { touches = false; break; }
                        }
                        if (!touches) continue;
                        var bend = Rent(); var strip = Rent();
                        Split(rest, gap.Level(rightGap), bend, strip);
                        if (rest != polygon) Return(rest);
                        rest = strip;
                        if (bend.Count >= 3)
                        {
                            if(primary || radius>0)
                            {
                                KeepClear(foot+dt*rightGap);
                                if(primary)RoundedCorner(bend,road,plane,side,gap,era,rightGap);
                                else LocalCorner(bend,road,plane,side,gap,era,radius,other.Walk,cosine);
                            }
                            else CornerPanel(bend,road,plane.Bisect(side).Level(bevel),era);
                        }
                        Return(bend);
                    }
                }
            }
            Kerb(rest, road, plane, era);
            if (rest != polygon) Return(rest);
        }

        void Kerb(List<CityPoint> edge, Road road, Plane plane, int era, in RoundCap cap = default,
            Plane? centreline=null)
        {
            if (edge.Count < 3) return;
            var riser = Rent(); var walk = Rent();
            Split(edge, plane.Level(-1 + Lip), riser, walk);
            // Preserve the exact clipped walk for navigation at either scale.
            // At distance a single shallow incline meets both carriageway and rim.
            if (lowDetail) Panel(edge, plane, road, 2, era, cap);
            else
            {
                Panel(riser, plane, road, 1, era, cap);
                Panel(walk, plane, road, 2, era, cap);
            }
            if (era >= 4 && !road.Motorway && walk.Count >= 3)
            {
                // One connected centreline on each pavement. The clipped polygon
                // determines how much room is left for opposing foot traffic.
                TraceWalk(walk, (centreline??plane).Level(-.49));
            }
            Return(riser); Return(walk);
        }

        void TraceWalk(List<CityPoint> part, Plane level)
        {
            var a = part[part.Count - 1];
            double da = level.At(a);
            CityPoint start = default;
            bool found = false;
            foreach (var b in part)
            {
                double db = level.At(b);
                if ((da < 0) != (db < 0))
                {
                    var hit = CityPoint.Lerp(a,b,da/(da-db));
                    if (!found) { start = hit; found = true; }
                    else
                    {
                        if (CityPoint.Distance(start, hit) > .0001) Footways.Add((start,hit,PassingRoom(part,start,hit)));
                        break;
                    }
                }
                a = b;
                da = db;
            }
        }

        // In a convex cell clearance to any edge is affine along the track.
        // At distance d from the nearer end its lower bound is
        // min(a,b)+abs(a-b)*d/length. Store the safe lateral gain over one
        // FootwayTaper. Splitting at a zebra can only reduce d.
        static float PassingRoom(List<CityPoint> cell, CityPoint start, CityPoint end)
        {
            const double lane=TownCrowdRoute.LaneWidth, margin=.005, full=lane+margin;
            double room=lane;
            var u=end-start;
            double length=u.Length;
            var last=cell[cell.Count-1];
            foreach (var p in cell)
            {
                var edge=p-last;
                double dot=Math.Abs(CityPoint.Dot(u,edge));
                if (dot>1e-10)
                {
                    var n=edge.Perp;
                    double a=Math.Abs(CityPoint.Dot(start-last,n))*length/dot;
                    double b=Math.Abs(CityPoint.Dot(end-last,n))*length/dot;
                    double low=Math.Min(a,b);
                    if (low<full)
                    {
                        // Open to full width where the nearer edge first allows
                        // it. For a tighter cell, open up to its midpoint only.
                        double gain=(a+b)*.5<full ? a+b-2*margin : lane*Math.Abs(a-b)/(full-low);
                        room=Math.Min(room,TownCrowdRoute.FootwayTaper*gain/length);
                    }
                }
                last=p;
            }
            return (float)Math.Max(0,room);
        }

        void Panel(List<CityPoint> part, Plane plane, Road r, int band, int era, in RoundCap cap = default)
        {
            if (part.Count < 3) return;
            int start = vertices.Count;
            Color32 colour = band == 0 ? r.Stone : band == 1 ? C(159, 144, 118)
                : era <= 3 ? C(212, 195, 167) : C(196, 189, 175);
            var surface = band == 0 ? r.Finish : band == 1 ? Surface.Plain : era <= 3 ? Surface.Flags : Surface.Concrete;
            bool slope = band == 1 || (band == 2 && lowDetail);
            double width = band == 1 ? Lip : 1;
            var normal = slope ? V((cap.Active ? cap.Normal : plane.N) * ((RoadY - WalkY) / width), 1).normalized : Vector3.up;
            // Keep longitudinal coordinates on the kerb bevel too. Its footprint
            // belongs to the crossing but its concrete remains unpainted.
            bool marked = band <= 1 && r.Finish >= Surface.Asphalt;
            // The guide strip shares the crossing station but still needs its
            // own signed kerb distance. Leave older courts and alleys untouched.
            bool guide = band == 2 && r.Guide;
            foreach (var q in part)
            {
                double d = plane.At(q) + (r.Tracks ? 0 : 1);
                var p = cap.Active ? cap.Apply(q, d) : q;
                float y = band == 0 ? RoadY : slope ? RoadY + (WalkY - RoadY) * (float)(d / width) : WalkY;
                var tex = UV(p - r.Mid, r.U);
                // Setts continue across collinear splits. Paint is local to the link so it
                // can stop short of a crossing. Both origins belong to the survey, never the view.
                if (!marked && !guide) tex.x = (float)CityPoint.Dot(p, r.U);
                else if(marked && ((tex.x < -r.Length*.5-.00001 && r.Start.Through) ||
                    (tex.x > r.Length*.5+.00001 && r.End.Through)))
                {
                    // An outer lane follows the radius of the exposed arc,
                    // rather than the projection on the incoming road axis.
                    tex.y=(float)(Math.Sign(tex.y)*Math.Max(0,r.Half+(d-1)*r.Walk));
                }
                else if(r.Join)
                {
                    // Both sides of a bend assign the same station to the
                    // bisector. The edge line must not restart on each facet.
                    double from=tex.y*r.StartSlope, to=r.Length+tex.y*r.EndSlope;
                    double t=(tex.x+r.Length*.5-from)/Math.Max(.001,to-from);
                    tex.x=(float)(r.ChainAt+Math.Min(1,Math.Max(0,t))*r.Length-r.ChainLength*.5);
                }
                Vertex(V(p, y), normal, colour, tex, surface, (float)(marked ? r.ChainLength * .5 : d * r.Walk));
            }
            Fan(start);
        }

        void Fan(int start)
        {
            for (int i = start + 2; i < vertices.Count; i++) Triangle(start, i - 1, i);
        }

        void Wall(CityPoint a, CityPoint b, float low, float high, Vector3 normal, Color32 colour)
        {
            int n = vertices.Count;
            Vertex(V(a, low), normal, colour, default, Surface.Plain, 0);
            Vertex(V(b, low), normal, colour, default, Surface.Plain, 0);
            Vertex(V(b, high), normal, colour, default, Surface.Plain, 0);
            Vertex(V(a, high), normal, colour, default, Surface.Plain, 0);
            Fan(n);
        }

        // Longitudinal beam. The underside is hidden in a deck or seen from above.
        void Beam(CityPoint a, CityPoint u, double length, double width, float low, float high,
            Color32 face, Color32 top, bool ends = true)
        {
            var side = u.Perp * (width * .5);
            var b = a + u * length;
            Wall(a + side, b + side, low, high, V(u.Perp, 0), face);
            Wall(a - side, b - side, low, high, V(u.Perp * -1, 0), face);
            if (ends)
            {
                Wall(a - side, a + side, low, high, V(u * -1, 0), face);
                Wall(b - side, b + side, low, high, V(u, 0), face);
            }
            int n = vertices.Count;
            Vertex(V(a + side, high), Vector3.up, top, default, Surface.Plain, 0);
            Vertex(V(b + side, high), Vector3.up, top, default, Surface.Plain, 0);
            Vertex(V(b - side, high), Vector3.up, top, default, Surface.Plain, 0);
            Vertex(V(a - side, high), Vector3.up, top, default, Surface.Plain, 0);
            Fan(n);
        }

        void Railway(Road r, int era)
        {
            // Ballast and sleepers run below road level at crossings. Rail heads continue through.
            int n = vertices.Count;
            var s = r.L * r.Half;
            void Bed(CityPoint p, float v)
            {
                var tex = new Vector2((float)CityPoint.Dot(p, r.U), v);
                Vertex(V(p, BallastY), Vector3.up, C(120, 112, 101), tex, Surface.Ballast, 0);
            }
            Bed(r.A + s, (float)r.Half); Bed(r.B + s, (float)r.Half);
            Bed(r.B - s, -(float)r.Half); Bed(r.A - s, -(float)r.Half);
            Fan(n);
            for (int side = -1; side <= 1; side += 2)
            {
                Beam(r.A + r.L * (.75 * side), r.U, r.Length, .105, .039f, .117f,
                    C(76, 58, 48), C(180, 173, 156), false);
            }
        }

        void Ground(CityGrowth city, CityLayout layout, CityPoint centre, double extent, Color32 soil)
        {
            var earth = Tint(soil, city.Era < 4 ? C(190, 167, 132) : C(184, 175, 157), .68);
            var east = new CityPoint(1, 0);
            var field = city.Field;
            bool Visible(List<CityPoint> shape)
            {
                if (shape == null || shape.Count < 3) return false;
                double loX = shape[0].X, hiX = loX, loY = shape[0].Y, hiY = loY;
                foreach (var p in shape)
                {
                    loX = Math.Min(loX, p.X); hiX = Math.Max(hiX, p.X);
                    loY = Math.Min(loY, p.Y); hiY = Math.Max(hiY, p.Y);
                }
                bool included=hiX >= centre.X - extent && loX <= centre.X + extent &&
                    hiY >= centre.Y - extent && loY <= centre.Y + extent;
                if(!included)WholePlan=false;
                return included;
            }

            bool Dry(List<CityPoint> shape)
            {
                // A graph face may contain an entire stretch of river between two bridges.
                // Leave that face open and let its individual dry parcels provide the ground.
                if (!CityLayout.GroundOnBank(city,shape)) return false;
                var c = CityGeometry.Centroid(shape);
                double radius = 0;
                foreach (var p in shape) radius = Math.Max(radius, CityPoint.Distance(c, p));
                if (field.WaterDistanceAt(c) > radius * 1.1 + field.Cell) return true;
                foreach (var p in shape) if (field.IsWater(p)) return false;
                int i0 = Math.Max(0, (int)((c.X - radius - field.MinX) / field.Cell));
                int j0 = Math.Max(0, (int)((c.Y - radius - field.MinY) / field.Cell));
                int i1 = Math.Min(field.W - 1, (int)((c.X + radius - field.MinX) / field.Cell));
                int j1 = Math.Min(field.H - 1, (int)((c.Y + radius - field.MinY) / field.Cell));
                for (int y = j0; y <= j1; y++)
                    for (int x = i0; x <= i1; x++)
                    {
                        int k = y * field.W + x;
                        if (field.Water[k] && CityGeometry.Contains(shape, field.CentreOf(k))) return false;
                    }
                return true;
            }

            foreach (var face in layout.Ground)
                if (Visible(face) && Dry(face)) Floor(face, .017f, earth, Surface.Earth, east);
            foreach (var lot in layout.Lots)
            {
                // Include the full yard halo, even on off-centre plots.
                if(WholePlan)
                    foreach(var b in lot.Buildings)
                        if(Math.Max(Math.Abs(b.Centre.X-centre.X),Math.Abs(b.Centre.Y-centre.Y))
                            + b.Width+b.Depth+20>extent){WholePlan=false;break;}
                var shape = lot.Outline;
                if (!CityLayout.HasYard(lot) || !Visible(shape) || lot.Buildings.Count == 1 && lot.Buildings[0].Facility != null || !Dry(shape)) continue;
                var axis = (shape[1] - shape[0]).Normalized;
                if (axis.Length < .9) axis = east;
                switch (lot.Zone)
                {
                    case CityZone.Park:
                        Floor(shape, .028f, C(117, 135, 78), Surface.Grass, east); break;
                    case CityZone.Field:
                        // LivingCitySurface follows the paid clearance and crop ledger.
                        break;
                    case CityZone.Tribe:
                        var court=layout.Doorstep(lot);
                        if(court!=null)Farmyard(lot.Buildings[0],court,Tint(soil,C(179,151,112),.64));
                        else Floor(shape, .026f, Tint(soil, C(221, 188, 141), .48), Surface.Earth, east);
                        break;
                    case CityZone.Palace:
                        Floor(shape, .03f, C(189, 171, 143), Surface.Flags, axis); break;
                    case CityZone.Industry:
                    case CityZone.Cbd:
                        Floor(shape, .028f, lot.Zone == CityZone.Cbd ? C(176, 172, 161) : C(153, 146, 132), Surface.Concrete, axis); break;
                    case CityZone.Suburb:
                    case CityZone.Slab:
                        Floor(shape, .028f, C(133, 143, 96), Surface.Grass, east); break;
                    case CityZone.Grid:
                    case CityZone.Mid:
                        Floor(shape, .028f, C(165, 144, 122), Surface.Brick, axis); break;
                    default:
                        Floor(shape, .026f, Tint(earth, C(197, 170, 138), .21), Surface.Earth, east);
                        foreach (var b in lot.Buildings)
                        {
                            if (b.Kind != CityBuildingKind.Market && b.Kind != CityBuildingKind.Hall) continue;
                            // A flagstone apron at the market or hall, clipped inside its own lot.
                            var yard = shape;
                            foreach (int sign in new[] { -1, 1 })
                            {
                                yard = CityGeometry.ClipHalfPlane(yard, b.Centre, b.Axis * sign, -b.Width * .5 - 1.6);
                                yard = CityGeometry.ClipHalfPlane(yard, b.Centre, b.Axis.Perp * sign, -b.Depth * .5 - 2.2);
                                double bevel = -(b.Width + b.Depth) * .5 - 2.5;
                                yard = CityGeometry.ClipHalfPlane(yard, b.Centre, (b.Axis + b.Axis.Perp) * sign, bevel);
                                yard = CityGeometry.ClipHalfPlane(yard, b.Centre, (b.Axis - b.Axis.Perp) * sign, bevel);
                            }
                            foreach (var other in lot.Buildings)
                                if (b != other && (other.Kind == CityBuildingKind.Market || other.Kind == CityBuildingKind.Hall))
                                    yard = CityGeometry.ClipHalfPlane(yard, (b.Centre + other.Centre) * .5, b.Centre - other.Centre);
                            if (yard.Count >= 3) Floor(yard, .035f, C(185, 168, 141), Surface.Flags, b.Axis);
                        }
                        break;
                }
            }
        }

        void Floor(List<CityPoint> outline, float y, Color32 colour, Surface finish, CityPoint axis)
        {
            int start = vertices.Count;
            foreach (var p in outline) Vertex(V(p, y), Vector3.up, colour, UV(p, axis), finish, -10);
            var t = CityGeometry.Triangulate(outline);
            for (int i = 0; i < t.Count; i += 3) Triangle(start + t[i], start + t[i + 1], start + t[i + 2]);
        }
    }
}
