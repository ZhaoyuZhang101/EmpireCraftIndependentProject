using System;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Orbis.Flat
{
    // Street frontage faces -Z. All dimensions include the eaves and are in city metres.
    // The caller owns the returned mesh and decides how to instance it.
    internal static partial class CityStreetHouses
    {
        // Animated connections are authored with the wall itself. Roof extents
        // and an asymmetrical porch can move a bounds-based anchor by metres.
        // A weak key lets borrowed district models and their fittings age out together.
        internal sealed class Fittings
        {
            internal Vector3 Cloth,Shade;
            internal float Span,Projection,ShadeWidth;
            internal float HalfWidth,HalfDepth,UpperWidth,UpperDepth,FrontDoor,DoorWidth;
            internal int Stone;
            internal Vector3 FloorCentre;
            internal bool Shop;
        }
        static readonly ConditionalWeakTable<Mesh,Fittings> fittings = new();
        internal static bool TryFittings(Mesh mesh,out Fittings item) => fittings.TryGetValue(mesh,out item);

        internal static int Variant(CityPoint centre) => CityAmenities.Facade(centre);

        // Door position, business type and access routes still use the original
        // six plans. The street index selects a second architectural family
        // for that exact plan without changing its use when the town grows.
        internal const int DesignCount=6+20;
        internal static int Design(int plan,uint address)
            => plan+6*(int)((address>>12)%(plan<2?5u:4u));

        internal static Mesh Build(string family, int era, CityBuildingKind kind, int variant, bool detailed)
        {
            if (era < 1 || era > 5 || (uint)variant >= DesignCount ||
                (kind != CityBuildingKind.House && kind != CityBuildingKind.Rowhouse && kind != CityBuildingKind.Villa))
                return null;
            using var draft=new Draft(family,era,kind,variant,detailed);
            return draft.Upload();
        }

        // A draft owns only the lists and the authored attachment offsets.
        // The caller creates the Mesh on the main thread and always returns
        // the lists, including when the camera has abandoned this drawing.
        internal sealed class Draft : IDisposable
        {
            MeshBuffers storage;
            readonly House house;

            internal Draft(string family,int era,CityBuildingKind kind,int variant,bool detailed)
            {
                storage=MeshBuffers.Rent();
                try
                {
                    house=new House(family,era,kind,variant,detailed,storage);
                    house.Prepare();
                }
                catch { Dispose(); throw; }
            }

            internal Mesh Upload()=>house.Upload();
            public void Dispose()
            {
                storage?.Dispose();
                storage=null;
            }
        }

        // SetVertices/SetTriangles and the other mesh setters copy their input.
        // Keep at most one idle set of staging lists, never a mesh or a city.
        sealed class MeshBuffers : IDisposable
        {
            const int VertexLimit = 4096, IndexLimit = VertexLimit*3/2, PaneLimit = 64;
            static MeshBuffers idle;
            internal readonly List<Vector3> Vertices = new(VertexLimit), Normals = new(VertexLimit);
            internal readonly List<Color32> Colours = new(VertexLimit);
            internal readonly List<Vector2> UV = new(VertexLimit);
            internal readonly List<int> Triangles = new(IndexLimit);
            internal readonly List<(int start,int key)> Panes = new(PaneLimit);

            // Nested builds and concurrent callers always get distinct storage.
            internal static MeshBuffers Rent() => Interlocked.Exchange(ref idle,null) ?? new MeshBuffers();

            public void Dispose()
            {
                if (Vertices.Capacity > VertexLimit || Normals.Capacity > VertexLimit ||
                    Colours.Capacity > VertexLimit || UV.Capacity > VertexLimit ||
                    Triangles.Capacity > IndexLimit || Panes.Capacity > PaneLimit) return;
                Vertices.Clear(); Normals.Clear(); Colours.Clear();
                UV.Clear(); Triangles.Clear(); Panes.Clear();
                Interlocked.CompareExchange(ref idle,this,null);
            }
        }

        internal enum Region { Timber, North, Mediterranean, East, Japan, Terrace, Earth, Steppe }

        // Include the localised names and Culture_ prefix accepted by TownArchitecture.
        internal static Region RegionOf(string family)
        {
            string key = (family ?? "").Trim();
            if (key.StartsWith("Culture_", StringComparison.OrdinalIgnoreCase)) key = key.Substring(8);
            return key.ToLowerInvariant() switch
            {
                "huaxia" or "shanhai" or "china" or "aosong" or "manzhou" or "nvzhen" or "jurchen" or
                "华夏" or "華夏" or "山海经" or "山海經" or "现代中国" or "現代中國" or "澳洲人" or "女真" => Region.East,
                "japan" or "日本" => Region.Japan,
                "roma" or "罗马" or "羅馬" => Region.Mediterranean,
                "arab" or "arabic" or "kosher" or "persepolis" or "persia" or "india" or "egypt" or
                "xizang" or "tibet" or "swahili" or "aztec" or "阿拉伯" or "犹太" or "猶太" or "波斯" or
                "印度" or "埃及" or "青藏" or "斯瓦希里" or "阿兹特克" or "阿茲特克" => Region.Terrace,
                "zulu" or "bantu" or "班图" or "班圖" or "祖鲁" or "祖魯" => Region.Earth,
                "youmu" or "wintercamp" or "nomad" or "nomad_winter" or "yurt" or "游牧" or "遊牧" => Region.Steppe,
                "viking" or "slavonic" or "ojibwe" or "woodland" or "维京" or "維京" or "斯拉夫" or
                "奥吉布瓦" or "奧吉布瓦" => Region.North,
                _ => Region.Timber
            };
        }

        static Color32 C(int rgb, byte alpha = 255) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);
        static Color32 Tone(Color32 c, float value) => new Color32((byte)Mathf.Min(255, c.r * value),
            (byte)Mathf.Min(255, c.g * value), (byte)Mathf.Min(255, c.b * value), c.a);

        // Seen from the street, u grows rightward and positive relief comes out of the wall.
        readonly struct Wall
        {
            internal readonly Vector3 centre, normal, across;
            internal readonly float width;

            internal Wall(Vector3 centre, Vector3 normal, float width)
            {
                this.centre = centre;
                this.normal = normal;
                this.width = width;
                across = Vector3.Cross(normal, Vector3.up);
            }

            internal Vector3 P(float u, float y, float relief = 0) => centre + across * u + Vector3.up * y + normal * relief;
        }

        sealed partial class House
        {
            readonly Fittings brackets=new Fittings();
            readonly List<Vector3> vertices, normals;
            readonly List<Color32> colours;
            readonly List<int> triangles;
            readonly List<(int start,int key)> panes;
            readonly List<Vector2> uv;
            readonly Region region;
            readonly CityBuildingKind kind;
            readonly int era, v, floors, design, profile, joinery;
            readonly bool detail, row, villa, east, timber, terrace, shop;
            readonly float hx, hz, storey, eave;
            readonly Color32 plaster, roof, wood, accent, stone, trim;
            const float Sill = .29f, CentreZ = .16f;
            static readonly Color32 Shadow = C(0x392d2a), Linen = C(0xf2dfb3);
            static readonly Vector3 Up = Vector3.up;

            internal House(string family, int era, CityBuildingKind kind, int variant, bool detailed, MeshBuffers buffers)
            {
                local=ResidentialStyle.For(family);
                region=RegionOf(local.Family.ToString());
                this.kind = kind;
                this.era = era;
                design=variant;
                v=variant%6;
                profile=variant/6;
                joinery=variant<6?0:1+(variant-6)%5;
                detail = detailed;
                row = kind == CityBuildingKind.Rowhouse;
                villa = kind == CityBuildingKind.Villa;
                east = region == Region.East || region == Region.Japan;
                timber = region == Region.Timber || region == Region.North;
                terrace = region == Region.Terrace || (region == Region.Earth && era >= 4) ||
                    (era==5 && !row && (villa?v is 0 or 2 or 4:v is 0 or 4));
                shop = !villa && era >= 2 && (v == 1 || (row && v == 4));
                floors = row ? (era >= 3 ? 3 : 2) : villa ? 2 :
                    era == 1 || era==5 || (era == 2 && v % 2 == 0) || (v == 2 && era < 4) ? 1 : 2;
                storey = (villa ? 3.22f : row ? 3.1f : era == 1 ? 2.85f : 3f) + (v % 3 - 1) * .07f;
                hx = row ? (east ? 3.55f : 3.72f) : villa ? 3.85f :
                    v switch { 0 => 2.78f, 1 => 3.37f, 2 => 3.73f, 3 => 3.08f, 4 => 3.53f, _ => 3.21f };
                hz = row ? 3.18f : villa ? 2.92f : v switch { 0 or 3 => 3.14f, 1 or 4 => 2.84f, _ => 2.62f };
                eave = Sill + floors * storey;
                bool late = era >= 4;
                int wall = v switch { 0 => 0xe0c69d, 1 => 0xdba773, 2 => 0xe9d9b9, 3 => 0xc49372, 4 => 0xe3cfb3, _ => 0xccb18b };
                int tile = v switch { 0 => 0x674838, 1 => 0xa55437, 2 => 0x745341, 3 => 0x46505b, 4 => 0x815342, _ => 0x53433b };
                int paint = v switch { 0 or 4 => 0x43635b, 1 or 3 => 0x9b3d2c, _ => 0x456276 };
                int beam = 0x593829;
                switch (region)
                {
                    case Region.East:
                    case Region.Japan:
                        wall = v % 3 == 0 ? 0xd9c9ab : v % 3 == 1 ? 0xf0e4cb : 0xbdb4a1;
                        tile = v switch { 0 or 5 => 0x3b4648, 1 or 4 => 0x46555d, _ => 0x385853 };
                        paint = region == Region.Japan ? 0x354961 : 0xa73524;
                        beam = region == Region.Japan ? 0x493026 : 0x723927;
                        break;
                    case Region.Mediterranean:
                        tile = v % 3 == 0 ? 0x99432c : v % 3 == 1 ? 0xc5663e : 0xad5234;
                        wall = v % 2 == 0 ? 0xf2dfbf : 0xe1b379;
                        paint = v % 2 == 0 ? 0x32726b : 0x913b27;
                        break;
                    case Region.Terrace:
                        tile = v switch { 0=>0xae855e,1=>0xd1b58a,2=>0xb9a280,3=>0xa76f52,4=>0xb69973,_=>0xceb790 };
                        wall = v switch { 0=>0xe6cc9c,1=>0xcf9169,2=>0xf0e4cb,3=>0xd8b485,4=>0xe4bf95,_=>0xd3c6ae };
                        paint = v switch {0 or 2=>0x287273,1 or 4=>0xac5036,3=>0x466d90,_=>0x58725e};
                        break;
                    case Region.North:
                        wall = v % 2 == 0 ? 0xb58455 : 0xa4623d;
                        tile = v % 2 == 0 ? 0x625144 : 0x556367;
                        break;
                    case Region.Steppe:
                    case Region.Earth:
                        wall = region == Region.Steppe ? 0xd5c3a1 : 0xbc7247;
                        tile = era <= 3 ? 0xac834b : 0x866048;
                        paint = 0x953b27;
                        break;
                    default:
                        if (late && v % 3 == 1) wall = 0xb96e50;
                        if (late && v % 3 == 2) tile = 0x4f565e;
                        break;
                }
                if (era == 1)
                {
                    // Ochre and lime render over earth, roofs of bundled rushes.
                    wall = region == Region.Earth ? 0xb76840 : terrace ? 0xd3ad7e :
                        east ? 0xc6ad87 : region == Region.North ? 0x9b7751 : 0xc9a37a;
                    tile = terrace ? 0xb9956c : (v%3==0 ? 0x846944 : v%3==1 ? 0x927951 : 0xa08a68);
                    paint = v % 2 == 0 ? 0x795032 : 0x995234;
                }
                if (era == 4)
                {
                    wall = east ? (v%2==0 ? 0x878a83 : 0xd4cdb7) :
                        terrace ? (v%2==0 ? 0xc28c62 : 0xd7b58c) :
                        region == Region.Mediterranean ? (v%2==0 ? 0xbb714f : 0xe4c49a) :
                        v%3==0 ? 0x9b5140 : v%3==1 ? 0xb77152 : 0xc6966b;
                    if(!east && !terrace && region!=Region.Mediterranean) tile = v%2==0 ? 0x4f5e67 : 0x605451;
                }

                // Contemporary materials retain regional masonry and roof
                // colours. Historic courts request their original era instead.
                if(era==5 && !row)
                {
                    if(v==0 || v==3)wall=east?0xe7e3d8:terrace?0xe8d5bd:0xdad3c6;
                    if(v==2 || v==5)wall=timber?0xb07b5c:east?0xd1cbbf:0xc9b4a0;
                    if(terrace)tile=east?0x7d898e:0xb0a696;
                    else if(!timber && region!=Region.Mediterranean && v%2==1)tile=0x556575;
                    beam=timber?0x715548:east?0x59483d:0x536066;
                    paint=v%2==0?0x47706b:east?0x8a5344:0x536579;
                }

                // Local materials persist as a district changes period.
                // Only the dyed faces vary; window keys and entry geometry
                // remain address-based and independent of camera distance.
                float patina = .94f + ((v * 3 + era+profile) % 5) * .025f;
                var paintSet=local.Paint;
                float origin=era==1?.29f:era>=4?.37f:.62f;
                var render=Mix(wall,paintSet.wall,origin);
                // Mix in the local limewash, ochre, or brick revealed by
                // wear. A family keeps its material palette across a block.
                if(design>=6)
                    render=joinery switch
                    {
                        1=>Color32.Lerp(render,C(0xf3ead9),.32f),
                        2=>Color32.Lerp(render,C((int)paintSet.baseStone),.22f),
                        3=>Color32.Lerp(render,C(terrace?0xb2613f:timber?0xae684c:0x935a47),.25f),
                        4=>Color32.Lerp(render,C((int)paintSet.trim),.145f),
                        _=>render
                    };
                plaster=Tone(render,patina);
                roof=Tone(Mix(tile,paintSet.roof,era==1?.12f:origin),1.96f-patina);
                wood=Mix(beam,paintSet.beam,origin);
                accent=Mix(paint,paintSet.trim,origin);
                stone=Mix(terrace || region==Region.Mediterranean?0xba9d7b:0x998775,paintSet.baseStone,.62f);
                trim=Mix(terrace?0xf3dbab:0xefd9b5,paintSet.wall,.21f);
                vertices = buffers.Vertices;
                normals = buffers.Normals;
                colours = buffers.Colours;
                triangles = buffers.Triangles;
                panes = buffers.Panes;
                uv = buffers.UV;
            }

            internal void Prepare()
            {
                Facades();
                LocalCornice();
                int roofStart = vertices.Count;
                if (terrace) RoofTerrace();
                else PitchedRoof();
                float peak = 0;
                foreach (var p in vertices) peak = Mathf.Max(peak, p.y);
                float roofTag = era == 1 && !terrace ? CityModernModels.ReedSurface : CityModernModels.RoofSurface;
                for (int i=0; i<vertices.Count; i++)
                    uv.Add(new Vector2(vertices[i].y / peak, i>=roofStart && normals[i].y>.3f ? roofTag : 0));
                // Only the glass quad carries a room key. Use the same keys in
                // both mesh resolutions so the house never changes at a zoom stop.
                foreach (var pane in panes)
                {
                    float bottom=vertices[pane.start].y;
                    for (int i=pane.start;i<pane.start+4;i++)
                        uv[i]=new Vector2(vertices[i].y>bottom ? 1 : 0,-pane.key);
                }
            }

            internal Mesh Upload()
            {
                var mesh = new Mesh { name = $"Street {local.Family} {kind} E{era} V{design} {(detail ? "near" : "mid")}", hideFlags = HideFlags.DontSave };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colours);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0, true);
                if(detail) fittings.Add(mesh,brackets);
                return mesh;
            }

            void Vertex(Vector3 p, Vector3 n, Color32 col)
            {
                vertices.Add(p);
                normals.Add(n);
                colours.Add(col);
            }

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outwards, Color32 col)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(n, outwards) < 0) { (b, d) = (d, b); n = -n; }
                int i = vertices.Count;
                Vertex(a, n, col); Vertex(b, n, col); Vertex(c, n, col); Vertex(d, n, col);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outwards, Color32 col)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(n, outwards) < 0) { (b, c) = (c, b); n = -n; }
                int i = vertices.Count;
                Vertex(a, n, col); Vertex(b, n, col); Vertex(c, n, col);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            }

            // Closed along the four sides. Omit a hidden underside for objects resting on a solid surface.
            void Block(Vector3 bottom, float w, float h, float d, Color32 side, Color32 top, bool underside = false)
            {
                Vector3 x = Vector3.right * (w * .5f), z = Vector3.forward * (d * .5f), y = Up * h;
                Vector3 a = bottom - x - z, b = bottom + x - z, c = bottom + x + z, f = bottom - x + z;
                Face(a, b, b + y, a + y, -z, side);
                Face(b, c, c + y, b + y, x, side);
                Face(c, f, f + y, c + y, z, side);
                Face(f, a, a + y, f + y, -x, side);
                Face(a + y, b + y, c + y, f + y, Up, top);
                if (underside) Face(a, b, c, f, -Up, Tone(side, .72f));
            }

            void Panel(Wall w, float u, float y, float width, float height, float depth, Color32 c)
            {
                Vector3 a = w.P(u - width * .5f, y, depth), b = w.P(u + width * .5f, y, depth);
                Face(a, b, b + Up * height, a + Up * height, w.normal, c);
            }

            void Brace(Wall w, float x0, float y0, float x1, float y1, float thickness, float depth, Color32 colour)
            {
                Vector3 a = w.P(x0, y0, depth), b = w.P(x1, y1, depth);
                Vector3 edge = Vector3.Cross(b - a, w.normal).normalized * (thickness * .5f);
                Face(a - edge, a + edge, b + edge, b - edge, w.normal, colour);
            }

            Wall Side(int side, float recess = 0)
            {
                Vector3 n = side switch { 0 => Vector3.back, 1 => Vector3.right, 2 => Vector3.forward, _ => Vector3.left };
                bool frontOrBack = side % 2 == 0;
                return new Wall(new Vector3(0, 0, CentreZ) + n * ((frontOrBack ? hz : hx) - recess),
                    n, 2 * ((frontOrBack ? hx : hz) - recess));
            }

            void Facades()
            {
                // A small jetty carries the upper floor of a narrow timber house.
                bool jetty = timber && floors > 1 && era < 4;
                float inset = jetty ? .16f : 0;
                Block(new Vector3(0, 0, CentreZ), 2 * (hx - inset) + .16f, Sill, 2 * (hz - inset) + .16f,
                    Tone(stone, .77f), stone);
                if (jetty)
                    Block(new Vector3(0, Sill + storey - .16f, CentreZ), hx * 2 + .08f, .16f, hz * 2 + .08f, wood, wood, true);
                for (int i = 0; i < 4; i++)
                {
                    bool front = i == 0;
                    int bays = front ? 3 : 2;
                    int doorBay = villa || east || v % 3 == 0 ? 1 : v % 3 == 1 ? 0 : 2;
                    for (int level = 0; level < floors; level++)
                    {
                        Wall w = Side(i, level == 0 ? inset : 0);
                        float y = Sill + level * storey;
                        float pitch = w.width / bays;
                        bool framed = east || (timber && (era < 4 || v % 2 == 0));
                        Color32 band = framed ? wood : trim;
                        Color32 wall = Tone(plaster, level == 0 && floors > 1 ? .86f : i == 2 ? .92f : 1);
                        // Existing masonry shader tag, restricted to the bare brick wall.
                        if (era == 4 && (!east || v % 2 == 0 || level == 0))
                            wall = new Color32(wall.r,wall.g,wall.b,220);
                        if (detail || level < 2)
                            Panel(w, 0, y, w.width, !detail && level == 1 ? eave - y : storey, 0, wall);
                        if (level > 0 && (detail || front))
                            Panel(w, 0, y - .015f, w.width, .18f, .064f, band);
                        if (detail || front)
                        {
                            if (detail && level == floors - 1)
                                Panel(w, 0, eave - .49f, w.width, .48f, .017f, Tone(wall, .70f));
                            Color32 post = framed ? wood : trim;
                            for (int j = 0; j <= bays; j++)
                            {
                                bool corner = j == 0 || j == bays;
                                if (!corner && (!framed || !detail)) continue;
                                float u = j * pitch - w.width * .5f + (j == 0 ? .09f : j == bays ? -.09f : 0);
                                Panel(w, u, y, corner ? .18f : .125f, storey, .04f, post);
                                if (!detail) continue;
                                if (corner && !framed)
                                {
                                    for (int k = 0; k < 4; k++)
                                        Panel(w, u + (j == 0 ? .08f : -.08f), y + .25f + k * .68f, .34f, .31f, .055f, trim);
                                }
                                if (corner && framed && !east)
                                {
                                    float direction = j == 0 ? 1 : -1;
                                    Brace(w, u, y + storey - .19f, u + direction * pitch * .33f, y + storey - .78f, .13f, .057f, wood);
                                    if (level > 0) Brace(w, u, y + .85f, u + direction * pitch * .33f, y + .16f, .14f, .055f, wood);
                                }
                            }
                            if (detail)
                            {
                                Panel(w, 0, y + storey - .22f, w.width, .22f, .071f, Tone(band, .8f));
                                Panel(w, 0, y + storey - .26f, w.width, .055f, .075f, Tone(band, 1.2f));
                                if (region == Region.North || (region == Region.Japan && front && level == 0))
                                    for (int j = 1; j < 6; j++)
                                        Panel(w, 0, y + j * .45f, w.width, .035f, .012f, Tone(wall, .73f));
                                if (east && front && level == floors - 1)
                                    for (int j = 0; j <= bays; j++)
                                    {
                                        float u = (j - bays * .5f) * (pitch - .18f);
                                        Block(w.P(u, y + storey - .32f, .12f), .22f, .12f, .32f, wood, accent);
                                        Block(w.P(u, y + storey - .2f, .17f), .37f, .15f, .42f, accent, trim);
                                    }
                            }
                        }
                        for (int bay = 0; bay < bays; bay++)
                        {
                            float u = (bay - (bays - 1) * .5f) * pitch;
                            if (front && level == 0 && bay == doorBay) Entrance(w, u);
                            else
                            {
                                int seed = v * 7 + level * 3 + i * 5 + bay;
                                bool display = shop && front && level == 0;
                                float width = Mathf.Min(display ? 1.75f : east ? 1.54f : villa ? 1.26f : 1.1f, pitch * (display ? .74f : .59f));
                                float height = display ? 1.56f : (east || era == 1) ? 1.12f : 1.36f;
                                float baseY = y + (display ? .69f : .92f);
                                if (era == 1)
                                {
                                    width *= .69f;
                                    height *= .64f;
                                    baseY += .24f;
                                }
                                if(!display && joinery>0)
                                {
                                    width*=joinery switch { 1=>.83f,2=>1.05f,3=>.91f,4=>.97f,_=>1.09f };
                                    float shift=(joinery-3)*.052f;
                                    baseY+=shift;
                                    height-=shift;
                                }
                                if(!display)width=Mathf.Min(width*local.Opening,pitch*.69f);
                                Window(w, u, baseY, width, height, seed, front, display);
                                if(front && !display && level==floors-1)
                                    LocalWindow(w,u,baseY,width,height,pitch);
                                if (era > 1 && detail && front && !display && bay == (doorBay == 0 ? 2 : 0) &&
                                    level == (floors > 1 ? 1 : 0) && (villa || v % 2 == 0))
                                    Flowers(w, u, baseY, width);
                            }
                        }
                        if (front && level==1)
                        {
                            bool balcony=(terrace || region==Region.Mediterranean) && v%3!=0;
                            if(balcony) Balcony(w,y,pitch);
                            brackets.Cloth=w.P(balcony?(v%2==0?1:-1)*pitch*.68f:0,y+1.986f);
                            brackets.Span=Mathf.Min(pitch*(balcony?1.73f:1.41f),3.51f);
                            brackets.Projection=balcony?.763f:.486f;
                        }
                        if (front && level == 0)
                        {
                            brackets.Shop=shop;
                            brackets.HalfWidth=w.width*.5f;
                            brackets.HalfDepth=CentreZ-w.centre.z;
                            brackets.UpperWidth=hx;
                            brackets.UpperDepth=hz;
                            brackets.FloorCentre=new Vector3(0,Sill,CentreZ);
                            brackets.FrontDoor=(doorBay-1)*pitch;
                            brackets.DoorWidth=villa || east ? 1.37f : 1.16f;
                            brackets.Stone=(stone.r<<16)|(stone.g<<8)|stone.b;
                            if (era < 5) PeriodFront(w,pitch,doorBay);
                            if (era <= 2) continue;
                            if (shop) Awning(w, doorBay == 0 ? pitch * .5f : doorBay == 2 ? -pitch * .5f : 0,
                                pitch * (doorBay == 1 ? 2.75f : 1.85f));
                            else if (villa || east || v == 3) Porch(w, (doorBay - 1) * pitch);
                        }
                    }
                }
            }

            // Every period uses the original wall planes, entrance bay and roof envelope.
            // The posts and overhangs fit within the existing doorstep or shop canopy.
            void PeriodFront(Wall w, float pitch, int door)
            {
                float width = w.width - .16f;
                float x = (door - 1) * pitch;
                bool classical = region == Region.Mediterranean;
                if (era == 1)
                {
                    // Lashed sapling lintel, clay sill and reed screen.
                    float span = east || villa ? 1.63f : 1.45f;
                    Block(w.P(x, 2.48f, .13f), span + .24f, .17f, .21f, wood, Tone(wood, 1.24f));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float u = x + s * (span * .5f);
                        Block(w.P(u, 0, .16f), .13f, 2.50f, .15f, wood, stone);
                        if (detail)
                            for (int j = 0; j < 3; j++)
                                Panel(w, u, 2.30f + j * .072f, .165f, .04f, .241f, Linen);
                    }
                    return;
                }
                if (era == 2)
                {
                    // A colonnade in the south, a bracketed timber gallery in the east,
                    // and a low lintelled porch in the colder timber-building regions.
                    float y = Sill + storey - .36f;
                    float depth = shop ? .96f : villa || east || v == 3 ? .97f : .66f;
                    var c = classical ? trim : east ? accent : terrace ? stone : wood;
                    var top = classical ? roof : terrace ? trim : roof;
                    var a = w.P(-width * .5f, y + .23f);
                    var b = w.P(width * .5f, y + .23f);
                    var f = w.P(width * .5f, y, depth);
                    var g = w.P(-width * .5f, y, depth);
                    Face(a,b,f,g,Up,top);
                    Vector3 back = w.normal * (classical ? .012f : 0);
                    Face(g-back,f-back,f-back-Up*.14f,g-back-Up*.14f,w.normal,c);
                    for (int i=0; i<4; i++)
                    {
                        float u=(i-1.5f)*(pitch-.16f);
                        var p=w.P(u,0,depth-.135f);
                        Block(p,.155f,y-.12f,.16f,c,trim);
                        if (!detail)continue;
                        Block(p,.253f,.27f,.237f,stone,trim);
                        Block(p+Up*(y-.37f),.29f,.16f,.264f,c,trim);
                        if (east)
                            Block(p+Up*(y-.225f),.49f,.063f,.23f,wood,accent);
                        else if (classical)
                            Panel(w,u+.04f,.34f,.054f,y-.67f,depth-.05f,Tone(c,.77f));
                    }
                    if (detail && classical)
                        for(int i=0;i<13;i++)
                            Panel(w,(i-6)*width/13,y-.132f,.115f,.118f,depth,accent);
                    return;
                }
                if (era == 3)
                {
                    // Deep brackets under the upper storey, with a suspended
                    // shop board above the canvas clear of the glass below it.
                    float y=Sill+storey;
                    Color32 frame=timber || east ? wood : stone;
                    Block(w.P(0,y-.105f,.084f),width,.135f,.16f,frame,trim);
                    for(int i=0;i<4;i++)
                    {
                        float u=(i-1.5f)*(pitch-.14f);
                        Block(w.P(u,y-.32f,.11f),.155f,.235f,.211f,frame,accent);
                        if(detail)
                            Block(w.P(u,y-.19f,.145f),.258f,.102f,.269f,frame,stone);
                    }
                    if(shop)
                    {
                        float u=door==1 ? 0 : -x*.5f;
                        Block(w.P(u,2.885f,.18f),1.42f,.35f,.135f,wood,trim);
                        Panel(w,u,2.936f,1.31f,.248f,.255f,accent);
                        if(detail)
                            for(int j=-2;j<=2;j++)
                                Panel(w,u+j*.22f,3.008f,.109f,.106f,.262f,Linen);
                    }
                    return;
                }
                // Moulded cornice, dentils and a cast-iron rainwater pipe.
                Color32 iron=C(0x38474b);
                Block(w.P(0,eave-.435f,.09f),width,.132f,.17f,trim,stone);
                Block(w.P(0,eave-.302f,.129f),width+.08f,.082f,.23f,stone,trim);
                float drain=(v%2==0?1:-1)*(width*.5f-.17f);
                Block(w.P(drain,.095f,.143f),.112f,eave-.51f,.105f,iron,iron);
                if(!detail)return;
                for(int j=-7;j<=7;j++)
                    Panel(w,j*(width/15),eave-.537f,.137f,.102f,.166f,Tone(trim,.88f));
                for(int s=0;s<floors;s++)
                    Panel(w,drain,.88f+s*storey,.19f,.069f,.202f,stone);
            }

            void PeriodWindow(Wall w,float x,float y,float width,float height,bool front)
            {
                if(era==1)
                {
                    for(int i=-1;i<=1;i++)
                        Panel(w,x+i*width*.28f,y,.044f,height,.125f,wood);
                    Panel(w,x,y+height*.64f,width,.065f,.137f,Tone(wood,1.24f));
                }
                else if(era==3 && front)
                {
                    if(east)
                        for(int s=-1;s<=1;s+=2)
                            Panel(w,x,y+height*(.46f+.24f*s),width,.043f,.144f,wood);
                    else
                    {
                        Panel(w,x,y+height,width+.24f,.13f,.116f,stone);
                        Panel(w,x,y+height-.06f,.21f,.23f,.13f,trim);
                    }
                }
                else if(era==4)
                {
                    var iron=C(0x34454a);
                    Panel(w,x,y+height*.31f,width,.048f,.148f,iron);
                    Panel(w,x,y+height,width+.28f,.155f,.121f,trim);
                    if(front)
                    {
                        Panel(w,x,y+height-.022f,.21f,.219f,.139f,stone);
                        for(int i=-1;i<=1;i+=2)
                            Panel(w,x+i*width*.255f,y,.038f,height,.154f,iron);
                    }
                }
            }


            void Window(Wall w, float u, float y, float width, float h, int seed, bool front, bool display)
            {
                Color32 frame = east || timber && era < 4 ? wood : trim;
                Color32 glass = seed % 5 == 0 || display && seed % 2 == 0 ? C(0xdca563, 200) :
                    east ? C(seed % 2 == 0 ? 0xb69a72 : 0x624940) : C(seed % 3 == 0 ? 0x48525a : 0x343237);
                if (era == 1) glass = C((seed & 1)==0 ? 0x473324 : 0x58432c,glass.a);
                if (era == 4) frame = C(0x404949);
                if (detail || front) Panel(w, u, y - .085f, width + .18f, h + .17f, .075f, frame);
                panes.Add((vertices.Count,(display ? 512 : 256)+seed));
                Panel(w, u, y, width, h, .092f, glass);
                if (!detail) return;

                if (era < 5) PeriodWindow(w,u,y,width,h,front);
                if (joinery>0 && !display && front) Tracery(w,u,y,width,h,frame);
                if (era == 1) return;
                Panel(w, u, y, width, .065f, .113f, Shadow);
                Panel(w, u, y + h - .12f, width, .12f, .116f, Tone(glass, .6f));
                Panel(w, u, y, .075f, h, .14f, frame);
                Panel(w, u, y + h * (east ? .46f : .61f), width, .072f, .136f, frame);
                if (east || display)
                {
                    Panel(w, u - width * .25f, y, .045f, h, .132f, frame);
                    Panel(w, u + width * .25f, y, .045f, h, .132f, frame);
                }
                float half = width * .5f + .16f;
                Face(w.P(u - half, y - .04f), w.P(u + half, y - .04f), w.P(u + half, y - .08f, .23f),
                    w.P(u - half, y - .08f, .23f), Up, Tone(frame, 1.23f));
                Panel(w, u, y - .17f, half * 2, .09f, .23f, frame);
                if (era == 4 || east || display || !front && seed % 3 != 1 || seed % 4 == 0) return;
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = u + s * (width * .5f + .225f);
                    Panel(w, x, y, .235f, h, .115f, accent);
                    Panel(w, x, y + .145f, .235f, .067f, .128f, Tone(accent, .66f));
                    Panel(w, x, y + h - .21f, .235f, .067f, .128f, Tone(accent, .66f));
                }
            }

            // Thin raised rims sit outside the existing muntins. Keep rain
            // shutters, sills, occupied glass and the shop canopy independent.
            void Tracery(Wall w,float x,float y,float span,float h,Color32 frame)
            {
                float u=span*.416f,m=y+.51f*h,a=h*.31f;
                var colour=era==1?wood:era==4?frame:east?wood:accent;
                const float relief=.166f;
                void Bar(float ax,float ay,float bx,float by)=>
                    Brace(w,x+ax,m+ay,x+bx,m+by,.047f,relief,colour);
                for(int s=-1;s<=1;s+=2)
                {
                    switch(joinery)
                    {
                        case 1: // split chevrons
                            Bar(s*u,-a,0,a*.24f); Bar(0,a*.24f,s*u,a);
                            break;
                        case 2: // paired transom lights
                            Bar(s*u,-a,s*u,a); Bar(0,s*a,s*u,s*a);
                            break;
                        case 3: // diagonal leaded panes
                            Bar(0,a,u*s,0); Bar(0,-a,u*s,0);
                            break;
                        case 4: // upper lattice
                            Bar(s*u,0,0,a); Bar(-u,s*a*.68f,u,s*a*.68f);
                            break;
                        default: // alternating vertical lights
                            Bar(s*u*.82f,-a,s*u*.82f,a);
                            Bar(s*u*.43f,-a,s*u*.43f,a);
                            break;
                    }
                }
            }

            void Entrance(Wall w, float u)
            {
                float width = villa || east ? 1.37f : 1.16f;
                bool arch = era > 1 && (terrace || region == Region.Mediterranean);
                float h = arch ? 1.91f : 2.19f;
                Color32 casing = east || timber && era < 4 ? wood : trim;
                Color32 door = east || terrace ? accent : C(0x75452c);
                Panel(w, u, Sill, width + .32f, h + .16f, .088f, casing);
                Panel(w, u, Sill, width + .08f, h + .05f, .105f, Shadow);
                Panel(w, u, Sill, width, h, .123f, door);
                if (detail)
                {
                    if (arch)
                    {
                        Vector3 centre = w.P(u, Sill + h, .17f);
                        Vector3 Arc(int i, float r)
                        {
                            float a = i * Mathf.PI / 8;
                            return centre + w.across * (Mathf.Cos(a) * r) + Up * (Mathf.Sin(a) * r * .71f);
                        }
                        for (int i = 0; i < 8; i++)
                        {
                            float r = width * .5f;
                            Tri(centre, Arc(i, r), Arc(i + 1, r), w.normal, i % 2 == 0 ? Shadow : wood);
                            Face(Arc(i, r), Arc(i + 1, r), Arc(i + 1, r + .16f), Arc(i, r + .16f), w.normal,
                                i % 2 == 0 ? trim : Tone(trim, .84f));
                        }
                    }
                    for (int i = -2; i <= 2; i++) Panel(w, u + width * i / 6, Sill, i == 0 ? .052f : .025f, h, .139f, Tone(door, .54f));
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Panel(w, u + s * width * .25f, Sill + .24f, width * .43f, .095f, .153f, wood);
                        Panel(w, u + s * width * .25f, Sill + h - .35f, width * .43f, .095f, .153f, wood);
                        Block(w.P(u + s * .12f, Sill + .94f, .17f), .08f, .13f, .075f, C(0xbf873a), Linen);
                    }
                    Block(w.P(u, 0, .44f), width + .67f, .145f, .65f, Tone(stone, .76f), stone);
                    Block(w.P(u, .145f, .28f), width + .46f, .145f, .49f, stone, Tone(stone, 1.17f));
                }
                else Block(w.P(u, 0, .44f), width + .6f, Sill, .65f, stone, Tone(stone, 1.15f));
            }

            void Flowers(Wall w, float u, float y, float width)
            {
                Block(w.P(u, y - .3f, .22f), width + .14f, .23f, .35f, C(0x984b30), C(0x673e2b), true);
                Panel(w, u, y - .13f, width + .18f, .07f, .415f, C(0xde8856));
                for (int i = -2; i <= 2; i++)
                {
                    float x = u + width * i * .196f;
                    float top = y + (i % 2 == 0 ? .11f : .04f);
                    Color32 leaf = i % 2 == 0 ? C(0x587337) : C(0x758d43);
                    Block(w.P(x, y - .1f, .26f), .25f, top - y + .1f, .28f, leaf, Tone(leaf, 1.21f));
                    Block(w.P(x - .035f, top - .025f, .305f), .112f, .095f, .12f, i % 2 == 0 ? C(0xd74732) : C(0xe8b538), Linen);
                }
            }

            void Awning(Wall w, float u, float width)
            {
                if (detail)
                {
                    // The roller and rails remain when the retractable fabric is put away.
                    brackets.Shade=w.P(u,2.85f);
                    brackets.ShadeWidth=width;
                    Block(w.P(u,2.813f,.073f),width+.096f,.104f,.117f,wood,wood,true);
                    Block(w.P(u,2.34f,.86f),width+.13f,.09f,.11f,wood,wood,true);
                    for(int s=-1;s<=1;s+=2)
                    {
                        float x=u+s*(width*.5f-.075f);
                        Block(w.P(x,0,.86f),.095f,2.41f,.095f,wood,wood);
                        Block(w.P(x,2.32f,.945f),.132f,.054f,.044f,wood,accent);
                    }
                    return;
                }
                const int count=3;
                float step = width / count;
                for (int i = 0; i < count; i++)
                {
                    float x = u - width * .5f + step * i;
                    Color32 fabric = (i & 1) == 0 ? accent : Linen;
                    Face(w.P(x, 2.85f), w.P(x + step, 2.85f), w.P(x + step, 2.42f, .96f), w.P(x, 2.42f, .96f), Up, fabric);
                    Panel(w, x + step * .5f, 2.23f, step, .19f, .96f, Tone(fabric, .89f));
                }
            }

            void Porch(Wall w, float u)
            {
                float r = villa ? 1.41f : 1.02f;
                const float depth = .97f;
                float high = villa ? 3.05f : 2.9f;
                Vector3 a = w.P(u - r, high), b = w.P(u + r, high);
                Vector3 c = w.P(u + r, high - .32f, depth), d = w.P(u - r, high - .32f, depth);
                Face(a, b, c, d, Up, roof);
                Face(d, c, c - Up * .16f, d - Up * .16f, w.normal, wood);
                if (detail)
                {
                    Face(a, b, c, d, -Up, Tone(wood, .75f));
                    for (int j = -3; j <= 3; j++)
                    {
                        float x = u + r * j * .28f;
                        Face(w.P(x - .035f, high + .018f), w.P(x + .035f, high + .018f),
                            w.P(x + .035f, high - .302f, depth), w.P(x - .035f, high - .302f, depth), Up, Tone(roof, 1.28f));
                    }
                }
                if (!villa && !detail) return;
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = u + s * (r - .14f);
                    Color32 post = east ? accent : timber ? wood : trim;
                    if (villa)
                    {
                        Block(w.P(x, 0, .8f), .17f, high - .32f, .17f, post, post);
                        if (detail) Block(w.P(x, 0, .8f), .3f, .46f, .3f, stone, trim);
                    }
                    else if (east && region == Region.East)
                    {
                        Block(w.P(x, 2.06f, .54f), .26f, .4f, .26f, C(0xb63a22), C(0x77311e), true);
                        Block(w.P(x, 2.46f, .54f), .075f, .24f, .075f, wood, wood);
                        Block(w.P(x, 1.97f, .54f), .075f, .1f, .075f, C(0xeaa146), wood);
                    }
                }
            }

            void PitchedRoof()
            {
                bool mediterranean = region == Region.Mediterranean;
                bool thatch = region == Region.Earth || region == Region.Steppe;
                bool hip = thatch || (profile==0 ? (villa || east || mediterranean ? v != 0 && v != 3 : v == 4) :
                    profile is 2 or 4 || east && profile==3);
                bool alongX = hip || east || (profile==0 ? v == 2 || v == 5 || (row && v == 1) : profile!=3);
                float overX = row ? Mathf.Min(.392f,local.Overhang) : local.Overhang;
                float overZ = local.Overhang*(.92f+.037f*joinery);
                float length = alongX ? hx + overX : hz + overZ;
                float span = alongX ? hz + overZ : hx + overX;
                float ridge = hip ? length * (thatch ? .31f : east ? (v == 1 || v == 5 ? .68f : .48f) : .54f) : length;
                float rise = span * (mediterranean ? .48f : east ? (v == 0 || v == 5 ? .62f : .49f) : thatch ? .67f :
                    (v == 0 || v == 3) && !villa ? .91f : v == 2 || villa ? .62f : .745f);
                if(profile!=0)
                {
                    if(hip)ridge=length*(profile switch{1=>.266f,2=>.72f,3=>.55f,_=>.182f});
                    rise*=profile switch{1=>1.14f,2=>.854f,3=>1.06f,_=>1.235f};
                }
                rise*=Mathf.Lerp(1,local.Pitch,era==5?.68f:1);
                Vector3 axis = alongX ? Vector3.right : Vector3.forward;
                Vector3 cross = alongX ? Vector3.forward : Vector3.right;
                Vector3 origin = new Vector3(0, eave + .135f, CentreZ);
                Vector3 P(float a, float y, float b) => origin + axis * a + cross * b + Up * y;
                float Height(float t) => rise * t * (east && hip ? .56f + .44f * t : 1);
                float Extent(float t) => length + (ridge - length) * t;
                Vector3 Tile(int side, float t, float fraction) => P(Extent(t) * fraction, Height(t), side * span * (1 - t));
                Vector3 lip = Up * .21f;
                int courses = detail ? (east ? 6 : thatch ? 5 : 10) : east && hip ? 2 : 1;
                for (int s = -1; s <= 1; s += 2)
                {
                    Color32 tile = Tone(roof, s == -1 ? 1.06f : .88f);
                    for (int i = 0; i < courses; i++)
                    {
                        float t0 = (float)i / courses, t1 = (float)(i + 1) / courses;
                        Vector3 a = Tile(s, t0, -1), b = Tile(s, t0, 1), c = Tile(s, t1, 1), d = Tile(s, t1, -1);
                        Color32 band = detail ? Tone(tile, (i + v) % 3 == 0 ? 1.045f : .985f) : tile;
                        if (era == 1) band = Tone(tile,(i+v)%2==0 ? 1.105f : .92f);
                        Face(a, b, c, d, Up, band);
                        if(era==1 && detail && i>0)
                        {
                            // Thick lower lip of each overlapping course of thatch.
                            Face(a,b,b-Up*.085f,a-Up*.085f,cross*s,Tone(band,.69f));
                        }
                        if (hip)
                        {
                            Vector3 p = Tile(-1, t0, s), q = Tile(1, t0, s), r = Tile(1, t1, s), k = Tile(-1, t1, s);
                            Color32 end = Tone(band, s == -1 ? .84f : 1.12f);
                            if (i == courses - 1) Tri(p, q, r, Up, end);
                            else Face(p, q, r, k, Up, end);
                            if (detail)
                            {
                                // Raised ridge tiles run along the four hip seams, including the curved lower course.
                                Vector3 capY = Up * .058f, capX = axis * (.09f * s), capZ = cross * .09f;
                                Face(p + capY - capX, p + capY + capZ, k + capY + capZ, k + capY - capX, Up, Tone(roof, 1.3f));
                                Face(q + capY - capX, q + capY - capZ, r + capY - capZ, r + capY - capX, Up, Tone(roof, 1.3f));
                                if (i + 1 < courses)
                                {
                                    Vector3 h = Up * .014f;
                                    Face(p + h, q + h, Vector3.Lerp(q, r, .105f) + h, Vector3.Lerp(p, k, .105f) + h, Up, Tone(end, .77f));
                                }
                            }
                        }
                        if (!detail) continue;
                        Vector3 off = Up * .018f;
                        Face(a + off, b + off, Vector3.Lerp(b, c, .12f) + off, Vector3.Lerp(a, d, .12f) + off, Up, Tone(band, .7f));
                        if (!east || era==1) continue;
                        for (int j = -3; j <= 3; j++)
                        {
                            float f = j * .24f;
                            Vector3 l = Tile(s, t0, f) + Up * .03f, m = Tile(s, t1, f) + Up * .03f;
                            Face(l - axis * .041f, l + axis * .041f, m + axis * .041f, m - axis * .041f, Up, Tone(tile, 1.22f));
                        }
                    }
                    if (era == 4 && s == -1 && (row || v%2!=0))
                    {
                        // Flush iron-framed roof light on the slope away from
                        // the chimney. The upper frame follows a curved hip.
                        float centre = v%2==0 ? .416f : -.416f;
                        float half = .64f / Extent(.49f);
                        var frame = C(0x35444c);
                        var pane = C(0x829aa2);
                        void Sheet(float x0,float x1,float t0,float t1,float y,Color32 colour)
                        {
                            var lift=Up*y;
                            Face(Tile(s,t0,x0)+lift,Tile(s,t0,x1)+lift,Tile(s,t1,x1)+lift,
                                Tile(s,t1,x0)+lift,Up,colour);
                        }
                        Sheet(centre-half,centre+half,.349f,.647f,.071f,frame);
                        Sheet(centre-half*.879f,centre+half*.879f,.37f,.627f,.09f,pane);
                        if(detail)
                        {
                            Sheet(centre-.011f,centre+.011f,.365f,.633f,.105f,frame);
                            Sheet(centre-half,centre+half,.482f,.502f,.106f,frame);
                        }
                    }
                    if (era == 3 && detail && !east && !mediterranean)
                    {
                        // Two timber battens fix the replaced courses either
                        // side of the dormer. Their ends follow the hip.
                        for(int side=-1;side<=1;side+=2)
                        {
                            var a=Tile(s,.06f,side*.612f)+Up*.062f;
                            var b=Tile(s,.938f,side*.612f)+Up*.062f;
                            var width=axis*.066f;
                            Face(a-width,a+width,b+width,b-width,Up,wood);
                        }
                    }

                    Vector3 left = Tile(s, 0, -1), right = Tile(s, 0, 1);
                    Face(left, right, right - lip, left - lip, cross * s, Tone(roof, .69f));
                    Vector3 e0 = Tile(-1, 0, s), e1 = Tile(1, 0, s), tip = Tile(1, 1, s);
                    if (hip)
                        Face(e0, e1, e1 - lip, e0 - lip, axis * s, Tone(roof, .67f));
                    else
                    {
                        Face(e0, tip, tip - lip, e0 - lip, axis * s, Tone(roof, 1.26f));
                        Face(e1, tip, tip - lip, e1 - lip, axis * s, Tone(roof, 1.26f));
                        Face(left - lip, right - lip, Tile(s, 1, 1) - lip, Tile(s, 1, -1) - lip, -Up, Tone(wood, .68f));
                        Wall underEave = Side(alongX ? (s > 0 ? 2 : 0) : (s > 0 ? 1 : 3));
                        float soffit = rise * (alongX ? overZ : overX) / span - .075f;
                        Panel(underEave, 0, eave, underEave.width, soffit, 0, Tone(wood, .8f));
                        Gable(Side(alongX ? (s > 0 ? 1 : 3) : (s > 0 ? 2 : 0)), span, rise);
                    }
                    if (detail && !east)
                    {
                        int strips = thatch ? 14 : mediterranean ? 15 : 11;
                        for (int i = 1; i < strips; i++)
                        {
                            float f = 2f * i / strips - 1;
                            Vector3 a = Tile(s, 0, f), b = Tile(s, 1, f);
                            Vector3 edge = axis * (mediterranean ? .058f : .041f), crest = Up * .043f;
                            Face(a - edge, b - edge, b + crest, a + crest, Up, Tone(tile, 1.2f));
                            Face(a + edge, b + edge, b + crest, a + crest, Up, Tone(tile, .83f));
                        }
                    }
                }
                if (hip)
                    Face(Tile(-1, 0, -1) - lip, Tile(-1, 0, 1) - lip, Tile(1, 0, 1) - lip, Tile(1, 0, -1) - lip, -Up, Tone(wood, .72f));

                Color32 cap = Tone(roof, 1.26f);
                Block(P(0, rise - .075f, 0), alongX ? ridge * 2 : .225f, east ? .26f : .175f,
                    alongX ? .225f : ridge * 2, roof, cap);
                if (east)
                {
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 p = P(s * (ridge - (hip ? .16f : .36f)), rise + .08f, 0);
                        Vector3 q = P(s * (ridge + (hip ? .2f : 0)), rise + (region == Region.Japan ? .27f : .44f), 0);
                        Vector3 z = cross * .117f;
                        Face(p - z, p + z, q + z, q - z, Up, cap);
                        for (int j = -1; j <= 1; j += 2)
                            Tri(p + z * j, q + z * j, q + z * j - Up * .21f, cross * j, roof);
                    }
                }
                else if (!thatch && (!mediterranean || v % 2 != 0) && (era >= 2 || v % 2 == 0))
                {
                    float at = (v % 2 == 0 ? -.53f : .49f) * ridge;
                    Vector3 chimney = P(at, rise * .47f, span * .27f);
                    float top = origin.y + rise + (v % 3 == 0 ? .51f : .24f);
                    Color32 brick = mediterranean || era == 1 ? stone : C(0x9e5b43);
                    Block(chimney, .61f, top - chimney.y + (detail ? 0 : .044f), .59f, brick, Shadow);
                    if (detail)
                    {
                        Vector3 end = new Vector3(chimney.x, top, chimney.z);
                        Block(end - Up * .29f, .675f, .092f, .655f, Tone(brick, .81f), stone);
                        Block(end - Up * .12f, .75f, .14f, .73f, stone, Tone(stone, 1.15f), true);
                        Block(end + Up * .019f, .45f, .025f, .41f, Shadow, Shadow);
                    }
                }
                RegionalRidge(origin,axis,cross,rise,ridge,span,hip);
                if (era>1 && timber && alongX && !villa && v != 4)
                    Dormer(origin, span, rise);
            }

            void Gable(Wall w, float span, float rise)
            {
                float top = eave + rise - .075f;
                float spring = top - rise * w.width / (2 * span);
                Panel(w, 0, eave, w.width, spring - eave, 0, plaster);
                Tri(w.P(-w.width * .5f, spring), w.P(w.width * .5f, spring), w.P(0, top), w.normal, plaster);
                float y = eave + rise * .225f;
                Panel(w, 0, y, .68f, rise * .315f, .05f, Shadow);
                if (!detail) return;
                Panel(w, 0, eave, w.width, .15f, .073f, wood);
                if (timber)
                {
                    for (int j = -2; j <= 2; j++)
                    {
                        float x = j * w.width * .136f;
                        Panel(w, x, eave + .11f, .115f, top - eave - .14f - rise * Mathf.Abs(x) / span, .033f, wood);
                    }
                    for (int s = -1; s <= 1; s += 2)
                        Brace(w, s * w.width * .335f, eave + .12f, s * w.width * .1f, eave + rise * .66f, .125f, .047f, wood);
                }
                Panel(w, 0, y - .07f, .87f, .092f, .081f, trim);
                Panel(w, 0, y, .065f, rise * .315f, .085f, trim);
            }

            void Dormer(Vector3 origin, float span, float rise)
            {
                float wallH = rise * .355f;
                Vector3 front = origin + Vector3.back * (span * .68f) + Up * (rise * .32f);
                Vector3 x = Vector3.right * .65f, y = Up * wallH;
                Vector3 a = front - x, b = front + x, tip = front + y + Up * (wallH * .61f);
                Face(a, b, b + y, a + y, Vector3.back, plaster);
                Tri(a + y, b + y, tip, Vector3.back, plaster);
                Vector3 end = Vector3.forward * (span * .355f);
                Tri(a, a + y, a + y + end, Vector3.left, wood);
                Tri(b, b + y, b + y + end, Vector3.right, wood);
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 low = front + x * (s * 1.12f) + y - Up * (wallH * .0732f);
                    Vector3 back = Vector3.back * .13f;
                    Face(low + back, tip + back, tip + end * 1.63f, low + end, Up, Tone(roof, s > 0 ? .81f : 1.14f));
                    if (detail) Face(low + back, tip + back, tip + back - Up * .085f, low + back - Up * .085f, Vector3.back, wood);
                }
                var w = new Wall(new Vector3(front.x, 0, front.z), Vector3.back, 1.3f);
                Panel(w, 0, front.y + .105f, .69f, wallH * .75f, .032f, Shadow);
                if (detail) Panel(w, 0, front.y + .105f, .071f, wallH * .75f, .045f, trim);
            }

            void Balcony(Wall w,float y,float pitch)
            {
                float x=(v%2==0?1:-1)*pitch*.68f;
                float span=Mathf.Min(pitch*1.86f,3.9f);
                Block(w.P(x,y+.03f,.4f),span,.17f,.82f,stone,trim,true);
                Block(w.P(x,y+.94f,.744f),span,.105f,.106f,wood,accent,true);
                var c=era>=4?C(0x3e4d4e):wood;
                int posts=detail?11:4;
                for(int i=0;i<posts;i++)
                {
                    float z=x+(i/(float)(posts-1)-.5f)*(span-.127f);
                    Block(w.P(z,y+.171f,.746f),.072f,.808f,.069f,c,wood);
                    if(i==0 || i==posts-1)
                    {
                        Block(w.P(z,y+.947f,.421f),.079f,.079f,.717f,c,wood,true);
                        if(detail)Block(w.P(z,y-.193f,.31f),.158f,.244f,.585f,stone,trim);
                    }
                }
                if(detail && v%2==1)
                {
                    Panel(w,x+.23f,y+.339f,span*.37f,.735f,.81f,accent);
                    Panel(w,x+.23f,y+.45f,span*.37f,.064f,.82f,Linen);
                    Panel(w,x+.23f,y+.561f,span*.37f,.037f,.82f,Linen);
                }
            }

            void Planter(Vector3 origin,int count)
            {
                var clay=C(0x9e533c);
                Block(origin,.59f,.327f,count*.52f,clay,Tone(wood,.73f));
                for(int i=0;i<count;i++)
                {
                    var at=origin+new Vector3(.062f*Mathf.Sin(i*4),.287f,.52f*(i-(count-1)*.5f));
                    Color32 leaves=(i&1)==0?C(0x527442):C(0x77833e);
                    Block(at,.486f,.345f,.443f,leaves,Tone(leaves,1.25f));
                    if(detail)
                    {
                        Block(at+Up*.28f,.306f,.165f+(i%3)*.043f,.265f,leaves,Tone(leaves,1.33f));
                        if(i%3!=1)Block(at+new Vector3(.121f,.447f,.086f),.103f,.108f,.097f,accent,Linen);
                    }
                }
            }

            void RooftopUse(Vector3 o,int kind)
            {
                if(kind==1)
                {
                    // A cloth merchant's shade. Each strip bends across a ridge pole.
                    for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                        Block(o+new Vector3(i*1.07f,0,j*1.41f),.113f,1.807f,.114f,wood,wood);
                    int n=detail?9:5;
                    for(int k=0;k<n;k++)
                    {
                        float a=-1.605f+3.21f*k/n, b=a+3.21f/n;
                        var cloth=(k&1)==0?accent:Linen;
                        for(int side=-1;side<=1;side+=2)
                        {
                            Vector3 p=o+new Vector3(0,2.198f,a),q=o+new Vector3(side*1.157f,1.743f,a);
                            Vector3 d=Vector3.forward*(b-a);
                            Face(p,q,q+d,p+d,Up,cloth);
                            Face(q,q+d,q+d-Up*.199f,q-Up*.199f,Vector3.right*side,Tone(cloth,.82f));
                        }
                    }
                    Block(o+Vector3.forward*.89f,.95f,.29f,.49f,wood,Linen);
                    return;
                }
                if(kind==2)
                {
                    if(era>=5)
                    {
                        // Two tilted roof collectors and the insulated header.
                        var ink=C(0x303f57);
                        for(int i=-1;i<=1;i+=2)
                        {
                            var a=o+new Vector3(.543f*i-.504f,.22f,-1.159f);
                            var w=Vector3.right*1.008f;
                            var t=new Vector3(0,.53f,2.22f);
                            Face(a,a+w,a+w+t,a+t,Up,ink);
                            Block(o+new Vector3(.543f*i,0,.946f),.144f,.745f,.105f,stone,stone);
                            if(detail)for(int j=0;j<=6;j++)
                            {
                                var q=a+t*(j/6f)+Up*.011f;
                                Face(q,q+w,q+w+t*.012f,q+t*.012f,Up,C(0x8396af));
                            }
                        }
                        Block(o+new Vector3(0,.012f,1.27f),1.93f,.737f,.386f,stone,trim);
                    }
                    else
                    {
                        Block(o,.84f,.179f,2.58f,stone,trim);
                        for(int s=-1;s<=1;s+=2)
                            Block(o+new Vector3(s*.643f,.004f,0),.473f,.453f,2.66f,wood,s>0?accent:Linen);
                        for(int i=0;i<4;i++)Block(o+new Vector3(.634f,.441f,-1+i*.66f),.365f,.192f,.448f,stone,(i&1)==0?Linen:accent);
                    }
                    return;
                }
                if(kind==3)
                {
                    if(era==1)
                    {
                        // Sun-dry grain on a raised slatted rack.
                        Block(o,1.746f,.395f,2.618f,wood,trim);
                        for(int k=-1;k<=1;k++)
                            Block(o+new Vector3(0,.396f,k*.832f),1.605f,.128f,.614f,stone,C(0xcf9a4e));
                        return;
                    }
                    // Four-sided windcatcher. The louvers are recessed into a
                    // separate collar to keep the skyline legible at street zoom.
                    var column=o+new Vector3(0,0,.48f);
                    Block(column,1.44f,2.43f,1.38f,Tone(plaster,.93f),trim);
                    Block(column+Up*2.377f,1.66f,.17f,1.62f,accent,trim);
                    Block(column+Up*2.517f,1.38f,1.25f,1.36f,Shadow,Shadow);
                    Block(column+Up*3.719f,1.66f,.166f,1.64f,trim,roof);
                    for(int i=0;i<4;i++)
                    {
                        var normal=Quaternion.Euler(0,90*i,0)*Vector3.forward;
                        var slats=new Wall(column+normal*.707f,normal,1.43f);
                        for(int k=-2;k<=2;k++)
                            if(detail || k%2==0)Block(slats.P(k*.325f,2.52f,.054f),.124f,1.253f,.124f,plaster,trim);
                    }
                    Planter(o-Vector3.forward*1.49f,2);
                    return;
                }
                if(kind==4)
                {
                    Planter(o+Vector3.right*.723f,6);
                    Planter(o-Vector3.right*.717f,6);
                    if(era>=5)
                    {
                        Block(o+Vector3.forward*1.71f,1.91f,.711f,.35f,stone,trim);
                        for(int k=-2;k<=2;k++)
                            Block(o+new Vector3(k*.292f,.557f,1.668f),.13f,.307f,.19f,accent,trim);
                    }
                    return;
                }
                // Low parapet seats, a tile rug and a small table.
                Block(o+Up*.012f,2.35f,.029f,2.756f,accent,accent);
                Block(o+Up*.043f,2.079f,.017f,2.46f,Linen,Linen);
                Block(o+Up*.062f,1.965f,.017f,2.32f,accent,Tone(accent,1.17f));
                Block(o+Up*.082f,1.034f,.404f,.671f,wood,Tone(wood,1.3f));
                for(int i=-1;i<=1;i+=2)
                {
                    Block(o+new Vector3(0,.062f,i*1.076f),1.787f,.385f,.527f,wood,trim);
                    Block(o+new Vector3(0,.445f,i*1.225f),1.811f,.483f,.209f,accent,Linen);
                }
                if(detail)
                {
                    Block(o+new Vector3(.08f,.501f,-.066f),.313f,.147f,.323f,C(0xc89448),C(0x8b4d22));
                    // A full-width bench leaves no room for a planter at its
                    // end. Keep the narrow pots beside the central table.
                    Planter(o+Vector3.right*.896f,2);
                }
            }

            void RoofTerrace()
            {
                Vector3 deck = new Vector3(0, eave, CentreZ);
                Block(deck, hx * 2 + .46f, .19f, hz * 2 + .46f, accent, roof, detail);
                for (int i = 0; i < 4; i++)
                {
                    Wall w = Side(i, .09f);
                    float half = w.width * .5f;
                    const float edge = .105f;
                    Panel(w, 0, eave + .19f, w.width + .21f, .45f, edge, plaster);
                    Vector3 a = w.P(-half - edge, eave + .64f, edge), b = w.P(half + edge, eave + .64f, edge);
                    Vector3 c = w.P(half - edge, eave + .64f, -edge), d = w.P(-half + edge, eave + .64f, -edge);
                    Face(a, b, c, d, Up, trim);
                    Face(c, d, d - Up * .45f, c - Up * .45f, -w.normal, Tone(plaster, .77f));
                    if (detail) Panel(w, 0, eave + .55f, w.width + .22f, .095f, edge + .02f, trim);
                }
                if(era==1)
                {
                    // Timber ends where reed mats meet the earthen parapet.
                    for(int j=-3;j<=3;j++)
                        Block(deck+new Vector3(j*hx*.264f,.01f,-hz-.167f),.132f,.14f,.163f,wood,wood);
                }
                Vector3 stair = deck + new Vector3(hx * (v % 2 == 0 ? .46f : -.46f), .192f, hz * (v==3?.29f:.41f));
                float vault=1.894f+profile*.137f+.52f*(local.Pitch-.66f);
                Block(stair, 2.08f, vault, 2.15f, Tone(plaster, .96f), roof);
                Block(stair + Up * vault, 2.3f, .18f, 2.37f, trim, Tone(roof, 1.18f));
                int terraceUse=v==0?0:profile==0?v:1+(v-1+profile)%5;
                TerraceCrown(stair+Up*(vault+.18f),terraceUse);
                if(profile>0)
                {
                    // A clerestory ventilates the stair room. Louvres stop
                    // short of the side returns and of the door lintel.
                    var upper=new Wall(new Vector3(stair.x,stair.y,stair.z-1.075f),Vector3.back,2.08f);
                    for(int i=0;i<joinery+1;i++)
                    {
                        float pitch=1.78f/(joinery+1);
                        Panel(upper,(i-joinery*.5f)*pitch,1.842f,pitch*.801f,vault-1.888f,.031f,Shadow);
                    }
                }
                var room = new Wall(new Vector3(stair.x, 0, stair.z - 1.075f), Vector3.back, 2.08f);
                Panel(room, 0, stair.y, .89f, 1.61f, .032f, wood);
                if (era == 4)
                {
                    // A banded storage cistern on stone feet beside the stair.
                    // The landing remains the tallest part of the roof.
                    var p=deck+new Vector3(stair.x,.19f,-.98f);
                    var iron=C(0x43565a);
                    Block(p,1.21f,.22f,.844f,stone,stone);
                    Block(p+Up*.219f,1.15f,1.02f,.805f,iron,Tone(iron,1.32f));
                    for(int k=0;k<2;k++)
                        Block(p+Up*(.32f+k*.684f),1.198f,.065f,.843f,C(0x839397),iron);
                    if(detail)
                        Block(p+Up*1.232f,.369f,.097f,.351f,iron,trim);
                }
                else if (era == 2 || era == 3)
                {
                    // Reed lattice in the Bronze Age, a painted clerestory later.
                    var edge = era==2 ? wood : accent;
                    for(int i=-2;i<=2;i++)
                        Panel(room,i*.305f,stair.y+1.658f,.218f,.154f,.068f,edge);
                }

                Vector3 shade = new Vector3(-stair.x, stair.y, CentreZ - .25f);
                if(v!=0)
                {
                    RooftopUse(shade,terraceUse);
                    if(detail)
                    {
                        Panel(room,0,stair.y+1.6f,1.13f,.135f,.053f,accent);
                        if(v==1 || v==5)Planter(deck+new Vector3(stair.x,.192f,-1.626f),2);
                    }
                    return;
                }
                if (!detail)
                {
                    // Keep the rooftop canopy in the middle distance, replacing its individual slats with one sheet.
                    Vector3 a = shade + new Vector3(-1.13f, 1.915f, -1.59f);
                    Vector3 b = a + Vector3.right * 2.26f, z = Vector3.forward * 3.18f;
                    Face(a, b, b + z, a + z, Up, Tone(wood, 1.55f));
                    for (int s = -1; s <= 1; s += 2)
                        for (int j = -1; j <= 1; j += 2)
                        {
                            Vector3 p = shade + new Vector3(s * .94f, 0, j * 1.41f);
                            Vector3 q = p + Vector3.right * .13f, h = Up * 1.915f;
                            Face(p, q, q + h, p + h, Vector3.back, wood);
                            Face(p, q, q + h, p + h, Vector3.forward, wood);
                        }
                    return;
                }
                Panel(room, 0, stair.y + 1.6f, 1.13f, .135f, .053f, accent);
                for (int s = -1; s <= 1; s += 2)
                {
                    for (int j = -1; j <= 1; j += 2)
                        Block(shade + new Vector3(s * .94f, 0, j * 1.41f), .115f, 1.71f, .115f, wood, wood);
                    Block(shade + new Vector3(s * .94f, 1.68f, 0), .14f, .13f, 3.22f, wood, wood, true);
                }
                for (int i = -4; i <= 4; i++)
                    Block(shade + new Vector3(0, 1.81f, .37f * i), 2.26f, .105f, .22f, wood, Tone(wood, 1.46f), true);
            }
        }
    }
}
