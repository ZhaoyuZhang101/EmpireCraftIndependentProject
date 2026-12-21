using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
namespace Orbis.Flat
{
    // A surveyed exclusion (a neighbouring plot or the end of this
    // district's grant) is distinct from a natural bank or hillside.
    public interface ICitySurveyMargin
    {
        bool Excluded(double x,double y);
    }

    // The city as a flat street map (the look of an online map): built-up ground, streets by class, building
    // outlines, walls, rail. Painted into RGBA with alpha 0 where nothing is built, so it can be laid over the
    // terrain. Two levels: the far one shows the built-up area and main roads, the near one every street and house.
    // What a siege has done to a town's walls, as the campaign keeps it: damage to the wall now being fought
    // over (four faces of five stretches, two bits each: 0 whole, 1 battered, 2 crumbling, 3 breached; faces
    // 0 south, 1 east, 2 north, 3 west), how many of the outer walls have already fallen and how many still hold.
    public sealed class CitySiegeMarks
    {
        public ulong Damage; public int FallenWalls, Remaining; public bool UnderAttack;
        public CityDamageSurvey Reconstruction;
        public long Signature => unchecked((long)Damage * 31 + FallenWalls * 7 + Remaining * 3 +
            (UnderAttack ? 1 : 0) + (Reconstruction?.Signature ?? 0));
        public int Stage(int face, int stretch) => (int)(Damage >> ((face * 5 + stretch) * 2)) & 3;
        public int Worst(int face) { int w = 0; for (int i = 0; i < 5; i++) w = Math.Max(w, Stage(face, i)); return w; }

        // Which face and stretch of a wall a point lies on: the wall's bounding box is cut by its diagonals into
        // four faces, and each face into five equal stretches (the middle one holds the gate).
        public static void Locate(IReadOnlyList<CityPoint> wall, CityPoint p, out int face, out int stretch)
        {
            double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
            foreach (var q in wall) { x0 = Math.Min(x0, q.X); x1 = Math.Max(x1, q.X); y0 = Math.Min(y0, q.Y); y1 = Math.Max(y1, q.Y); }
            Locate((x0 + x1) * .5, (y0 + y1) * .5, Math.Max(1, (x1 - x0) * .5), Math.Max(1, (y1 - y0) * .5), p, out face, out stretch);
        }

        public static void Locate(double cx, double cy, double halfWidth, double halfHeight, CityPoint p, out int face, out int stretch)
        {
            double u = (p.X - cx) / halfWidth, v = (p.Y - cy) / halfHeight, along;
            if (Math.Abs(u) > Math.Abs(v)) { face = u > 0 ? 1 : 3; along = v / Math.Abs(u); }
            else { face = v > 0 ? 2 : 0; along = Math.Abs(v) < 1e-9 ? 0 : u / Math.Abs(v); }
            stretch = Math.Max(0, Math.Min(4, (int)((along + 1) * 2.5)));
        }
    }

    public static partial class CityMapRaster
    {
        static readonly (byte r, byte g, byte b) Park = (197, 231, 201), Wall = (150, 118, 98), Stockade = (110, 84, 60);

        public static (byte r, byte g, byte b) BuildingColour(CityBuildingKind kind) => kind switch
        {
            CityBuildingKind.Hut or CityBuildingKind.Longhouse or CityBuildingKind.Store => (188, 152, 84),
            CityBuildingKind.Kiln => (190, 120, 84), CityBuildingKind.Pen => (214, 196, 160), CityBuildingKind.Hearth or CityBuildingKind.Totem => (150, 110, 80),
            CityBuildingKind.House or CityBuildingKind.Market or CityBuildingKind.Workshop or CityBuildingKind.Granary => (208, 190, 166),
            CityBuildingKind.Hall or CityBuildingKind.Palace => (198, 164, 122),
            CityBuildingKind.Barracks => (163, 83, 64), CityBuildingKind.ArcheryRange => (153, 125, 76),
            CityBuildingKind.StableFactory => (144, 117, 77), CityBuildingKind.SiegeFoundry => (119, 98, 97),
            CityBuildingKind.Airbase => (104, 124, 134), CityBuildingKind.NavalDockyard => (96, 126, 138),
            CityBuildingKind.FishingDock => (153, 118, 78), CityBuildingKind.FishingBoat => (115, 78, 48),
            CityBuildingKind.FarmGranary => (160, 162, 88), CityBuildingKind.TradeMarket => (184, 112, 70),
            CityBuildingKind.TownCentre or CityBuildingKind.Academy => (179, 135, 95), CityBuildingKind.TimberYard => (158, 119, 75),
            CityBuildingKind.Quarry => (153, 153, 141), CityBuildingKind.GoldMine => (183, 147, 73), CityBuildingKind.IronMine => (145, 107, 89),
            CityBuildingKind.Highrise => (172, 170, 196), CityBuildingKind.Slab => (190, 190, 208),
            CityBuildingKind.Factory or CityBuildingKind.Warehouse => (204, 192, 214),
            CityBuildingKind.PocketPark => (141, 166, 100), CityBuildingKind.PublicToilet => (71, 126, 146),
            CityBuildingKind.Recreation => (50, 130, 123), CityBuildingKind.Eatery => (173, 73, 54),
            _ => (206, 198, 186)
        };

        // The ground round a building, in the colours the terrain shader gives a town's yards
        // (TownGroundDetail.cginc): beaten earth round houses, flagstones round halls and markets, gravel round
        // workshops, brick paving and concrete in a modern town. False where the ground is left as it is.
        static bool Yard(CityBuildingKind kind, out (byte, byte, byte) colour, out double margin, out int alpha)
        {
            alpha = 228;
            switch (kind)
            {
                case CityBuildingKind.Hall: case CityBuildingKind.Palace: colour = (170, 167, 149); margin = 4.2; return true;       // flagstones
                case CityBuildingKind.Market: colour = (170, 167, 149); margin = 3.4; return true;
                case CityBuildingKind.Workshop: case CityBuildingKind.Granary: colour = (154, 145, 121); margin = 2.6; return true;   // gravel
                case CityBuildingKind.House: colour = (166, 141, 98); margin = 2.2; alpha = 212; return true;                         // beaten earth
                case CityBuildingKind.Hut: case CityBuildingKind.Longhouse: case CityBuildingKind.Store: case CityBuildingKind.Kiln:
                    colour = (160, 134, 92); margin = 1.6; alpha = 205; return true;
                case CityBuildingKind.Rowhouse: case CityBuildingKind.Midrise: colour = (172, 132, 100); margin = 3.0; return true;   // brick paving
                case CityBuildingKind.Slab: case CityBuildingKind.Highrise: colour = (192, 190, 184); margin = 6.0; return true;      // concrete
                case CityBuildingKind.Factory: case CityBuildingKind.Warehouse: colour = (168, 166, 162); margin = 7.5; return true;  // a hard yard
                default: colour = default; margin = 0; return false;
            }
        }

        static (byte, byte, byte) Mix((byte r, byte g, byte b) a, (byte r, byte g, byte b) b, double t) =>
            ((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t));

        // Positive cells are painted, negative cells are bare. An opposite
        // neighbour has distance zero in this cell's field. Both sides of the
        // edge can therefore use one signed grid and the same two passes.
        // Equal-length neighbours can be compared before adding their step.
        // Opposite signs always mean a zero-distance neighbour. A missing
        // neighbour starts at the current value, so it cannot shorten it.
        static void Chamfer(float[] dist, int n, float cell, int left, int right, int bottom, int top)
        {
            float d1 = cell, d2 = cell * 1.41421356f;
            for (int pass = 0; pass < 2; ++pass)
            {
                int step = pass == 0 ? 1 : -1;
                int first = pass == 0 ? left : right, end = (pass == 0 ? right : left) + step;
                int row = pass == 0 ? bottom : top, stop = (pass == 0 ? top : bottom) + step;
                for (int j = row; j != stop; j += step)
                for (int i = first; i != end; i += step)
                {
                    int k = j * n + i;
                    float sign = dist[k] > 0 ? 1f : -1f;
                    float v = dist[k] * sign;
                    float straight = v, diagonal = v;
                    if (i != first) straight = dist[k - step] * sign;
                    if (j != row)
                    {
                        int above = k - n * step;
                        float candidate = dist[above] * sign;
                        if (candidate < straight) straight = candidate;
                        if (i != first) diagonal = dist[above - step] * sign;
                        if (i + step != end)
                        {
                            candidate = dist[above + step] * sign;
                            if (candidate < diagonal) diagonal = candidate;
                        }
                    }
                    float axis = straight > 0 ? straight + d1 : d1;
                    float corner = diagonal > 0 ? diagonal + d2 : d2;
                    if (axis < v) v = axis;
                    if (corner < v) v = corner;
                    dist[k] = v * sign;
                }
            }
        }

        // The normal soil feather extends into unused ground. A neighbouring
        // holding forbids that extension and can leave a straight opaque cut.
        // At a confirmed survey limit taper only the last few metres inside
        // the existing stain. Neither a window edge nor a bank is such a limit.
        static void FadeSurveyEdge(byte[] image,int size,ICitySurveyMargin margin,Grain grain,
            double ox,double oy,double mpp,uint[] rejected,int words)
        {
            int stride=size*4,last=size-1;
            for(int n=0;n<words;n++)
            {
                uint bits=rejected[n];
                for(int p=n*32;bits!=0;bits>>=1,p++)
                {
                    if((bits&1)==0)continue;
                    int y=p/size,x=p-y*size,k=p*4+3;
                    bool west=x>0 && image[k-4]!=0, east=x<last && image[k+4]!=0;
                    bool south=y>0 && image[k-stride]!=0, north=y<last && image[k+stride]!=0;
                    if(!(west || east || north || south) || !margin.Excluded(ox+(x+.5)*mpp,oy+(y+.5)*mpp))continue;
                    double step=mpp/(12+6*grain.Sample(4,x,y));
                    if(west)Taper(image,k,-4,x,step);
                    if(east)Taper(image,k,4,last-x,step);
                    if(south)Taper(image,k,-stride,y,step);
                    if(north)Taper(image,k,stride,last-y,step);
                }
            }

            static void Taper(byte[] image,int k,int stride,int count,double step)
            {
                double t=step*.5;
                for(int i=0;i<count && t<1;i++,t+=step)
                {
                    k+=stride;
                    if(image[k]==0)break;
                    // Keep the weakest layer across both axes. A faint first
                    // pixel keeps this pass from creating new edges as it goes.
                    int cap=Math.Max(1,(int)(255*t*t*(3-2*t)));
                    if(image[k]>cap)image[k]=(byte)cap;
                }
            }
        }

        // A band uses exactly the same world-space hash and interpolation at
        // every zoom. Precompute the two axes once instead of dividing, flooring
        // and smoothing both coordinates again for each overlapping lot.
        readonly struct Grain : IDisposable
        {
            const uint X = 374761393u, Y = 668265263u;
            readonly struct Coord
            {
                public readonly uint XCode, YCode;
                public readonly double Tx, Ty;

                public Coord(double x, double y)
                {
                    double fx = Math.Floor(x), fy = Math.Floor(y);
                    XCode = unchecked((uint)(int)fx * X);
                    YCode = unchecked((uint)(int)fy * Y);
                    double tx = x - fx, ty = y - fy;
                    Tx = tx * tx * (3 - 2 * tx);
                    Ty = ty * ty * (3 - 2 * ty);
                }
            }

            readonly Coord[] axis;
            readonly int size;

            public Grain(int size, double ox, double oy, double mpp)
            {
                this.size = size;
                axis = size > 0 ? ArrayPool<Coord>.Shared.Rent(size * 6) : null;
                for (int i = 0; i < size; ++i)
                {
                    double x = ox + (i + .5) * mpp, y = oy + (i + .5) * mpp;
                    axis[i]          = new Coord(x / 17, y / 17);
                    axis[i + size]   = new Coord(x / 2.3, y / 2.3);
                    axis[i + size*2] = new Coord(x / 26 + 31.7, y / 26 - 12.3);
                    axis[i + size*3] = new Coord(x / 7 - 5.1, y / 7 + 44.9);
                    axis[i + size*4] = new Coord(x / 23 + 7.3, y / 23 - 3.1);
                    axis[i + size*5] = new Coord(x / 6.5 - 9.2, y / 6.5 + 2.4);
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            static double Hash(uint h)
            {
                h = unchecked((h ^ (h >> 13)) * 1274126177u);
                return ((h ^ (h >> 16)) & 0xffff) / 65535.0;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public double Sample(int band, int i, int j)
            {
                int start = band * size;
                ref readonly var x = ref axis[start + i];
                ref readonly var y = ref axis[start + j];
                uint h = unchecked(x.XCode + y.YCode);
                double a = Hash(h), b = Hash(unchecked(h + X)), c = Hash(unchecked(h + Y)), d = Hash(unchecked(h + X + Y));
                return a + (b - a) * x.Tx + (c - a) * y.Ty + (a - b - c + d) * x.Tx * y.Ty;
            }

            public void Dispose()
            {
                if (axis != null) ArrayPool<Coord>.Shared.Return(axis);
            }
        }

        // The square of ground worth painting: the built-up area with a margin, not the whole growth domain.
        public static double Extent(CityGrowth city,CityLayout layout=null)
        {
            if (layout?.UpgradeExtent>0) return layout.UpgradeExtent;
            if (city.Contracts != null) return Math.Min(city.Site.HalfExtent, city.FrontageRadius + 14);
            double reach = 120; var c = city.Site.Centre;
            foreach (var e in city.Graph.Edges)
            {
                if (!e.Alive || e.Class == StreetClass.Trunk || e.Class == StreetClass.Rail || e.Class == StreetClass.Expressway && e.Era < 5) continue;
                void Include(CityPoint p) => reach=Math.Max(reach,Math.Max(Math.Abs(p.X-c.X),Math.Abs(p.Y-c.Y)));
                Include(city.Graph.PA(e)); Include(city.Graph.PB(e));
            }
            if (city.Station is CityPoint at)
                reach=Math.Max(reach,Math.Max(Math.Abs(at.X-c.X),Math.Abs(at.Y-c.Y))+68);
            foreach (var h in city.Hamlets) reach = Math.Max(reach, Math.Max(Math.Abs(h.Centre.X - c.X), Math.Abs(h.Centre.Y - c.Y)) + h.Radius);
            double limit=reach*1.12+60;
            // A rural grant can project beyond the end of the road survey.
            // Use the same measured corners for the atlas and for access.
            if(city.Site.UnwalledVillage && layout!=null)
                foreach(var lot in layout.Lots)
                    foreach(var p in lot.Outline)
                        limit=Math.Max(limit,Math.Max(Math.Abs(p.X-c.X),Math.Abs(p.Y-c.Y))+5);
            return Math.Min(city.Site.HalfExtent,limit);
        }

        // A district can expand without changing the size of a single house.
        // Choose a bounded first sheet from the roofs actually on the plan.
        // Four samples across the short side preserve the fill and two edges.
        public const int OverviewSize=512, BlockSize=1024, DistrictSize=1280;
        public static int FirstSheetSize(CityLayout layout,double half)
        {
            int count=0,overview=0,blocks=0;
            foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(b.Facility!=null || b.Construction>0 || b.Storeys>=4 ||
                    b.Kind is CityBuildingKind.Pen or CityBuildingKind.Hearth)continue;
                count++;
                double width=Math.Min(b.Width,b.Depth);
                if(width*OverviewSize>=8*half)overview++;
                if(width*BlockSize>=8*half)blocks++;
            }
            if(count<24 || overview*2>=count)return OverviewSize;
            return blocks*2>=count?BlockSize:DistrictSize;
        }

        // RGBA32, row 0 at the south edge (y = centre.y - halfExtent), size x size.
        public static byte[] Render(CityGrowth city, CityLayout layout, int size, double halfExtent, bool detail, CitySiegeMarks siege = null, CityBuilding outpost = null,
            CityPoint? windowCentre = null, byte[] reuse = null, FarmSheet fields = null,
            IReadOnlyCollection<CityPoint> openOutlets = null)
        {
            int bytes = checked(size * size * 4);
            var img = reuse != null && reuse.Length == bytes ? reuse : new byte[bytes];
            if (ReferenceEquals(img,reuse)) Array.Clear(img,0,img.Length);
            var c = outpost?.Centre ?? windowCentre ?? city.Site.Centre; double mpp = halfExtent * 2 / size, ox = c.X - halfExtent, oy = c.Y - halfExtent;
            var g = city.Graph;
            void Px(int x, int y, (byte r, byte g, byte b) col, int alpha)
            {
                if (x < 0 || y < 0 || x >= size || y >= size) return;
                int k = (y * size + x) * 4;
                if (alpha >= 255 || img[k + 3] == 0) { img[k] = col.r; img[k + 1] = col.g; img[k + 2] = col.b; img[k + 3] = (byte)Math.Max(alpha, img[k + 3]); return; }
                int a = alpha, ia = 255 - a;
                img[k] = (byte)((col.r * a + img[k] * ia) / 255); img[k + 1] = (byte)((col.g * a + img[k + 1] * ia) / 255); img[k + 2] = (byte)((col.b * a + img[k + 2] * ia) / 255);
                img[k + 3] = (byte)Math.Max(alpha, img[k + 3]);
            }
            var xs = new List<double>();
            using var grain = new Grain(outpost == null ? size : 0, ox, oy, mpp);
            // ground tints go on dry, level land only, so rivers, shores and hillsides keep showing through the town
            var field = city.Field;
            var survey = g.Survey ?? city.Site.Terrain as ICityGroundLimits;
            // Only early twin drives may override a steep (occupied) sample.
            var dry = city.Era > 1 || city.Site.Twins.Length == 0 ? survey as ICityDryGround : null;
            bool Open(int i, int j,bool grading=false)
            {
                var p = new CityPoint(ox + (i + .5) * mpp, oy + (j + .5) * mpp);
                // Prefer the high resolution shore over the growth field's
                // coarser cell mask; otherwise the last land cell leaves a stair step.
                // The old graph remains in service, but its permitted
                // radius can stop hundreds of metres short of a funded
                // extension. Only grade dry ground on the new survey.
                if(grading && layout.GradingField is CityField projected)
                {
                    var ground=layout.GradingSurface;
                    return ground==null?!projected.IsBlocked(p):projected.Inside(p) &&
                        !ground.IsWater(p.X,p.Y) && !ground.IsSteep(p.X,p.Y);
                }
                if (dry != null) return field.Inside(p) && dry.IsDry(p.X,p.Y);
                return survey == null ? !field.IsBlocked(p) :
                    field.Inside(p) && !survey.IsWater(p.X,p.Y) && (!survey.IsSteep(p.X,p.Y) || city.TwinApproach(p,5));
            }
            // ground is never one flat colour: broad stains and a fine grain, the same in the far and near pictures
            (byte, byte, byte) Worn((byte r, byte g, byte b) col, int i, int j)
            {
                double f = 1 + (grain.Sample(0, i, j) - .5) * .15 + (grain.Sample(1, i, j) - .5) * .07;
                return ((byte)Math.Min(255, col.r * f), (byte)Math.Min(255, col.g * f), (byte)Math.Min(255, col.b * f));
            }
            // vacant ground is worn bare in patches, with the land's own cover left between them
            int Patch(int alpha, int i, int j)
            {
                double t = Math.Max(0, Math.Min(1, (grain.Sample(2, i, j) * .65 + grain.Sample(3, i, j) * .35 - .30) / .35));
                return (int)(alpha * (.42 + .58 * t * t * (3 - 2 * t)));
            }
            int soilLeft = size, soilRight = -1, soilBottom = size, soilTop = -1;
            void Fill(IReadOnlyList<CityPoint> poly, (byte, byte, byte) col, int alpha = 255, bool land = false, bool patchy = false, bool grading = false, bool markSoil = false)
            {
                double y0 = double.MaxValue, y1 = double.MinValue;
                double x0 = double.MaxValue, x1 = double.MinValue;
                int count = poly.Count;
                for (int k = 0; k < count; ++k)
                {
                    var pt = poly[k];
                    y0 = Math.Min(y0, pt.Y); y1 = Math.Max(y1, pt.Y);
                    x0 = Math.Min(x0, pt.X); x1 = Math.Max(x1, pt.X);
                }
                if (x1 < ox || x0 > ox + size * mpp) return;
                int j0 = Math.Max(0, (int)((y0 - oy) / mpp)), j1 = Math.Min(size - 1, (int)((y1 - oy) / mpp) + 1);
                for (int j = j0; j <= j1; j++)
                {
                    double y = oy + (j + .5) * mpp; xs.Clear();
                    var q = poly[count - 1];
                    for (int a = 0; a < count; ++a)
                    {
                        var p = poly[a];
                        if ((p.Y > y) != (q.Y > y)) xs.Add(p.X + (y - p.Y) * (q.X - p.X) / (q.Y - p.Y));
                        q = p;
                    }
                    // Most scanlines span a single interval. Avoid the Mono
                    // sort allocation there and retain full sorting for concave faces.
                    if (xs.Count < 2) continue;
                    if (xs.Count > 2) xs.Sort();
                    else if (xs[0].CompareTo(xs[1]) > 0) { double first = xs[0]; xs[0] = xs[1]; xs[1] = first; }
                    for (int n = 0; n + 1 < xs.Count; n += 2)
                    {
                        int lo = Math.Max(0, (int)Math.Ceiling((xs[n] - ox) / mpp - .5));
                        int hi = Math.Min(size - 1, (int)Math.Floor((xs[n + 1] - ox) / mpp - .5));
                        if (markSoil)
                        {
                            if (lo > hi) continue;
                            soilLeft = Math.Min(soilLeft, lo); soilRight = Math.Max(soilRight, hi);
                            soilBottom = Math.Min(soilBottom, j); soilTop = Math.Max(soilTop, j);
                            for (int i = lo; i <= hi; i++) img[(j * size + i) * 4 + 3] = (byte)alpha;
                            continue;
                        }
                        for (int i = lo; i <= hi; i++)
                        {
                            if (!land) Px(i, j, col, alpha);
                            // All ground passes precede buildings and streets. An
                            // earlier tint has already checked this pixel for dry land.
                            else if (img[(j * size + i) * 4 + 3] != 0 || Open(i, j,grading))
                                Px(i, j, Worn(col, i, j), patchy ? Patch(alpha, i, j) : alpha);
                        }
                    }
                }
            }
            void Line(CityPoint a, CityPoint b, double halfMetres, (byte, byte, byte) col, double minPx, int alpha = 255)
            {
                double r = Math.Max(minPx, halfMetres / mpp);
                double ax = (a.X - ox) / mpp, ay = (a.Y - oy) / mpp, bx = (b.X - ox) / mpp, by = (b.Y - oy) / mpp;
                int i0 = (int)Math.Floor(Math.Min(ax, bx) - r), i1 = (int)Math.Ceiling(Math.Max(ax, bx) + r), j0 = (int)Math.Floor(Math.Min(ay, by) - r), j1 = (int)Math.Ceiling(Math.Max(ay, by) + r);
                if (i1 < 0 || j1 < 0 || i0 >= size || j0 >= size) return;
                var pa = new CityPoint(ax, ay); var pb = new CityPoint(bx, by);
                // Intersect long diagonal outlines with the scanline first. Keep
                // the original point-to-segment test at both caps and edges.
                bool diagonal = Math.Abs(bx - ax) > 8 && Math.Abs(by - ay) > 8;
                double slope = diagonal ? (bx - ax) / (by - ay) : 0;
                double pad = diagonal ? r * Math.Sqrt(1 + slope * slope) + 1 : 0;
                i0 = Math.Max(0, i0); i1 = Math.Min(size - 1, i1);
                for (int j = Math.Max(0, j0); j <= Math.Min(size - 1, j1); j++)
                {
                    int lo = i0, hi = i1;
                    if (diagonal)
                    {
                        double centre = ax + (j + .5 - ay) * slope;
                        lo = Math.Max(lo, (int)Math.Floor(centre - pad));
                        hi = Math.Min(hi, (int)Math.Ceiling(centre + pad));
                    }
                    for (int i = lo; i <= hi; i++)
                        if (CityGeometry.SegmentDistance(new CityPoint(i + .5, j + .5), pa, pb, out _) <= r) Px(i, j, col, alpha);
                }
            }
            void Outline(IReadOnlyList<CityPoint> poly, double halfMetres, (byte, byte, byte) col, double minPx)
            {
                for (int i = 0; i < poly.Count; i++) Line(poly[i], poly[(i + 1) % poly.Count], halfMetres, col, minPx);
            }

            void Facility(CityBuilding b)
            {
                if (Math.Abs(b.Centre.X - c.X) > halfExtent + b.Width || Math.Abs(b.Centre.Y - c.Y) > halfExtent + b.Width) return;
                var colour = BuildingColour(b.Kind);
                (byte,byte,byte) edge = ((byte)(colour.r * .65), (byte)(colour.g * .65), (byte)(colour.b * .65));
                var axis = b.Axis; var side = axis.Perp;
                var pale = ((byte)224,(byte)208,(byte)176);
                void Part(double x, double y, double w, double d, (byte,byte,byte) ink)
                {
                    var centre = b.Centre + axis * (x * b.Width) + side * (y * b.Depth);
                    var quad = CityGeometry.Quad(centre, axis, b.Width * w * .5, b.Depth * d * .5);
                    Fill(quad, ink);
                    if (detail && mpp < 1.8 && w > .17 && d > .17) Outline(quad, .22, edge, .4);
                }
                if (!CityFacility.Waterfront(b.Kind)) { Fill(b.Footprint, pale); Outline(b.Footprint, .42, edge, detail ? .65 : .75); }
                void School(int tier)
                {
                    Part(0,.17,.72,.33,colour);
                    Part(0,.20,.65,.05,pale);
                    for(int side=-1;side<=1;side+=2)
                        Part(side*.30,-.15,.16,tier>=2?.35:.18,edge);
                    if(tier>=3)Part(0,-.34,.29,.13,colour);
                }

                int stage=b.Facility.Construction;
                if(stage>0 && b.Kind!=CityBuildingKind.FishingBoat)
                {
                    var timber=((byte)126,(byte)86,(byte)54);
                    var plank=((byte)202,(byte)158,(byte)103);
                    var concrete=((byte)174,(byte)168,(byte)151);
                    if(CityFacility.Waterfront(b.Kind))
                    {
                        // +side is landward. Sink the first piles at the
                        // beach, then lay both arms out towards the berth.
                        // Keep the channel open even on the overview.
                        Part(0,.34,.84,stage==1?.12:.22,stage==3?colour:plank);
                        for(int hand=-1;hand<=1;hand+=2)
                        {
                            double x=hand*.34;
                            double reach=stage==1?.22:stage==2?.57:.79;
                            double width=stage==1?.07:stage==2?.11:.13;
                            Part(x,.42-reach*.5,width,reach,stage==1?timber:plank);
                            for(int j=0;j<=stage+1;j++)
                                Part(x,.32-j*.18,.074,.068,timber);
                        }
                        if(stage>=2)Part(-.12,.34,.34,.14,stage==2?timber:edge);
                        if(stage==3 && b.Kind==CityBuildingKind.NavalDockyard)
                            for(int j=-2;j<=1;j++)Part(0,j*.135,.41,.046,timber);
                        return;
                    }
                    if(b.Kind is CityBuildingKind.Quarry or CityBuildingKind.GoldMine or CityBuildingKind.IronMine)
                    {
                        Part(-.12,.08,.64,.58,stage==1?concrete:colour);
                        if(stage>=2)
                        {
                            Part(-.16,.14,.44,.36,pale);
                            Part(.26,.06,.08,.43,timber);
                        }
                        if(stage>=3)
                        {
                            Part(-.18,.18,.24,.16,edge);
                            Part(.17,-.06,.28,.07,timber);
                        }
                        for(int j=0;j<stage;j++)Part(-.29+j*.14,-.30,.11,.09,colour);
                        return;
                    }
                    if(b.Kind==CityBuildingKind.Airbase)
                    {
                        double length=.28*stage;
                        Part(-.45+length*.5,-.19,length,.27,stage==3?edge:concrete);
                        if(stage>=2)Part(-.18,.23,.32,.28,stage==2?plank:colour);
                        if(stage==3)Part(.18,.23,.25,.28,plank);
                        return;
                    }
                    bool school=b.Kind==CityBuildingKind.Academy;
                    bool extension=school && b.Facility.Tier>1;
                    if(extension)School(b.Facility.Tier-1);
                    else Part(0,.10,.75,.44,concrete);
                    // Previously paid classrooms remain visible as the
                    // new wings go up. Surplus stacks thin out each shift.
                    for(int i=0;i<4-stage;i++)Part(-.13+i*.13,-.33,.095,.10,plank);
                    int bays=school?4:3;
                    for(int i=0;i<=bays;i++)
                    {
                        double x=-.34+i*.68/bays;
                        if(stage==1)
                        {
                            Part(x,-.09,.055,.06,timber);
                            Part(x,.30,.055,.06,timber);
                        }
                        else Part(x,.10,.043,.49,timber);
                    }
                    if(stage>=2)Part(0,.13,.75,.058,timber);
                    if(stage==3)
                    {
                        Part(-.11,.16,.49,.32,colour);
                        Part(-.11,.19,.44,.055,pale);
                        Part(.28,-.18,.16,.19,edge);
                    }
                    return;
                }
                switch (b.Kind)
                {
                    case CityBuildingKind.Academy: School(b.Facility.Tier); break;
                    case CityBuildingKind.Barracks:
                        Part(0,.25,.69,.31,colour); Part(-.33,-.13,.17,.4,colour); Part(.33,-.13,.17,.4,colour); break;
                    case CityBuildingKind.ArcheryRange:
                        Part(-.3,.04,.23,.60,colour);
                        for (int i = -1; i <= 1; i++) { Part(.12+i*.15,-.04,.019,.54,edge); Part(.12+i*.15,.28,.11,.1,colour); } break;
                    case CityBuildingKind.StableFactory:
                        Part(-.03,.25,.70,.31,colour); Part(0,-.18,.68,.35,b.Facility.Tier>=8 ? edge : ((byte)173,(byte)176,(byte)119)); break;
                    case CityBuildingKind.SiegeFoundry:
                        Part(-.15,.12,.53,.39,colour); Part(.3,.24,.18,.19,edge); Part(.08,-.23,.3,.09,edge); break;
                    case CityBuildingKind.Airbase:
                        Part(0,-.19,.93,.29,edge); Part(-.18,.23,.32,.28,colour); Part(.18,.23,.25,.28,colour);
                        for (int i=-3;i<=3;i++) Part(i*.12,-.19,.045,.02,pale); break;
                    case CityBuildingKind.FishingDock: case CityBuildingKind.NavalDockyard:
                        Part(0,.34,.85,.23,colour);
                        Part(-.34,0,.17,.92,colour); Part(.34,0,.17,.92,colour); Part(-.12,.34,.36,.17,edge); break;
                    case CityBuildingKind.FarmGranary:
                        for(int i=-1;i<=1;i++) { Part(-.33,i*.28,.25,.21,colour); Part(.33,i*.28,.25,.21,colour); }
                        Part(0,.03,.29,.27,edge); break;
                    case CityBuildingKind.Quarry: case CityBuildingKind.GoldMine: case CityBuildingKind.IronMine:
                        Part(-.12,.08,.64,.58,colour); Part(-.16,.14,.44,.36,pale); Part(-.18,.18,.27,.2,edge); Part(.27,-.22,.18,.11,colour); break;
                    case CityBuildingKind.TradeMarket:
                        Part(0,.19,.58,.32,colour); for(int i=-1;i<=1;i++)Part(i*.26,-.22,.19,.17,edge); break;
                    case CityBuildingKind.TimberYard:
                        Part(-.1,.16,.58,.32,colour); for(int i=0;i<3;i++)Part(-.17,-.32+i*.06,.38,.033,edge); break;
                    case CityBuildingKind.FishingBoat: Part(0,0,.91,.71,colour); break;
                    default: Part(0,.12,.69,.47,colour); Part(-.3,-.28,.11,.11,edge); Part(.3,-.28,.11,.11,edge); break;
                }
            }
            if (outpost != null) { Facility(outpost); return img; }

            // ground: solid, in the colour of the soil the town stands on (sand in a desert, red earth in a
            // rainforest), never one pale slab. Built blocks are trodden bare; vacant ground between streets is worn
            // bare in patches; a modern town's ground is harder and paler; and round each building lies its yard
            // of beaten earth or hard paving. Water and steep slopes are left to the terrain.
            bool old = city.Era <= 3;
            bool rural=city.Site.UnwalledVillage && city.Contracts==null;
            var soil = city.Site.Soil;
            var veil = old ? soil : Mix(soil, ((byte)198, (byte)194, (byte)184), .55);
            var beaten = Mix(soil, ((byte)236, (byte)222, (byte)190), .22);
            // The map is a survey of the same land as the working 3D village.
            // Stakes alone are visible until the work ledger reports ploughing.
            void CountryParcel(CityLot lot)
            {
                var q=lot.Outline;
                if(q.Count!=4)return;
                bool meadow=lot.Zone==CityZone.Park;
                var state=fields?.Get(lot)??FarmCover.Survey;
                bool marked=!meadow && state==FarmCover.Survey;
                if(meadow)Fill(q,(153,182,104),151,true);
                if(!marked && !meadow)
                {
                    var col=FarmSheet.Colour(state,(FarmPlot.KeyOf(q)&1)==0);
                    Fill(q,col,240,true);
                    // Furrows follow the actual direction of the sowing pass.
                    // Keep them several pixels apart even on the regional map.
                    double d=(q[3]-q[0]).Length;
                    int rows=Math.Clamp((int)(d/Math.Max(2.7,4.7*mpp)),1,36);
                    var earth=Mix(col,(80,66,44),.69);
                    for(int k=1;k<rows;k++)
                    {
                        double s=(double)k/rows;
                        Line(CityPoint.Lerp(q[0],q[3],s),CityPoint.Lerp(q[1],q[2],s),
                            .19,earth,.56,state==FarmCover.Soil?120:81);
                    }
                    // Ditch on the depot side, matching CityFarm.Direction.
                    double bank=CityPoint.Cross(q[1]-q[0],fields.Depot-(q[0]+q[2])*.5)>0?1:0;
                    double inset=(1-2*bank)*Math.Min(.16,Math.Max(1,1.3*mpp)/d);
                    Line(CityPoint.Lerp(q[0],q[3],bank+inset),CityPoint.Lerp(q[1],q[2],bank+inset),
                        .29,(95,115,95),.55,201);
                }
                for(int k=0;k<4;k++)
                {
                    var a=q[k];var b=q[(k+1)%4];
                    if(marked)
                    {
                        int spans=Math.Clamp((int)((b-a).Length/Math.Max(6,6*mpp)),1,20);
                        for(int j=0;j<spans;j++)
                            Line(CityPoint.Lerp(a,b,(double)j/spans),CityPoint.Lerp(a,b,(j+.60)/spans),
                                .075,(219,194,141),.54,171);
                        Line(a,a,.24,(132,93,56),.99,234);
                    }
                    else if(meadow)
                    {
                        // Keep an opening on the headland facing the access road.
                        double gap=Math.Min(.23,1.8/(b-a).Length);
                        if(k==0 || k==2)
                        {
                            Line(a,CityPoint.Lerp(a,b,.5-gap),.16,(128,105,76),.60,195);
                            Line(CityPoint.Lerp(a,b,.5+gap),b,.16,(128,105,76),.60,195);
                        }
                        else Line(a,b,.16,(128,105,76),.60,195);
                    }
                    else Line(a,b,.24,(114,97,65),.60,183);
                }
            }

            // Keep roofs and yard equipment inside the paid parcel. Their
            // separate footprints replace the distant solid urban block tint.
            void CountryRoof(CityBuilding b,int period)
            {
                var q=b.Footprint;
                if(q==null || q.Length!=4)return;
                var role=b.VillageWork;
                var u=b.Axis*b.Width;var v=b.Axis.Perp*b.Depth;
                CityPoint At(double x,double z)=>b.Centre+u*x+v*z;
                void Rect(double x,double z,double w,double d,(byte,byte,byte) col)
                    =>Fill(CityGeometry.Quad(At(x,z),b.Axis,w*b.Width*.5,d*b.Depth*.5),col);
                (byte,byte,byte) timber=(115,83,58),pale=(243,222,174);
                (byte,byte,byte) roof=role switch
                {
                    CountryTrade.Grain=>(207,144,52),
                    CountryTrade.Mine=>(124,118,113),
                    CountryTrade.Fish=>(79,126,141),
                    CountryTrade.Forest=>(143,89,57),
                    CountryTrade.Pasture=>(159,108,61),
                    _=>b.Kind==CityBuildingKind.Hut?((byte)181,(byte)139,(byte)86):
                        (b.RuralEra<0?period<=3:b.RuralEra<=3)?((byte)180,(byte)116,(byte)89):((byte)147,(byte)140,(byte)130)
                };
                double tint=(FarmPlot.KeyOf(q)&3)*.043;
                roof=Mix(roof,pale,tint);
                bool cottage=role==CountryTrade.None &&
                    b.Kind is CityBuildingKind.Hut or CityBuildingKind.House or CityBuildingKind.Longhouse;
                // A dry roof on the 512px survey needs a light body after the
                // eaves and yard are averaged into the same distant mip texel.
                if(cottage)roof=Mix(roof,(248,227,192),.21);
                if(role!=CountryTrade.Pasture)
                    Fill(CityGeometry.Quad(b.Centre+new CityPoint(.72,-.77),b.Axis,b.Width*.5,b.Depth*.5),(68,55,44),126);
                Fill(q,role==CountryTrade.Pasture?((byte)175,(byte)173,(byte)113):roof);
                var edge=Mix(roof,(57,44,35),.60);
                Outline(q,.21,edge,cottage?.39:.53);
                if(Math.Min(b.Width,b.Depth)<mpp*3)return;
                if(role==CountryTrade.None)
                {
                    // Door directions flip across a street. The relief tint on
                    // the paper follows map northwest, like the cast shadow.
                    double light=b.Axis.Perp.Y-b.Axis.Perp.X;
                    double side=light>=0 ? 1 : -1;
                    double sun=Math.Min(1,Math.Abs(light));
                    var bright=Mix(roof,(255,242,209),.36+.26*sun);
                    var dark=Mix(roof,timber,.09+.13*sun);
                    Rect(0,.225*side,.91,.45,bright);
                    Rect(0,-.225*side,.91,.45,dark);
                    if(cottage && Math.Min(b.Width,b.Depth)>mpp*7)
                    {
                        // Hipped ends and ridge, completely inside the deed.
                        for(int end=-1;end<=1;end+=2)
                        {
                            var hip=end*(b.Axis.Y-b.Axis.X)>0 ? Mix(roof,bright,.56) : Mix(dark,timber,.20);
                            Fill(new[]{At(.454*end,.45),At(.454*end,-.45),At(.27*end,0)},hip);
                        }
                        Line(At(-.26,0),At(.26,0),.10,(254,235,191),.42,214);
                    }
                    return;
                }
                if(role==CountryTrade.Grain)
                {
                    // The raised round bin in the hamlet, the silo and
                    // ventilated long store after the village grows.
                    bool small=b.Kind==CityBuildingKind.Store;
                    if(!small)
                    {
                        Rect(-.17,.17,.57,.46,Mix(roof,pale,.47));
                        Rect(-.17,-.24,.57,.28,Mix(roof,timber,.36));
                    }
                    double radius=Math.Min(b.Width,b.Depth)*(small?.42:.217);
                    var centre=small?b.Centre:At(.28,.17);
                    Line(centre,centre,radius,edge,.94);
                    Line(centre,centre,radius*.82,pale,.71);
                    Line(centre,centre,radius*.41,roof,.45);
                    return;
                }
                if(role==CountryTrade.Pasture)
                {
                    Rect(.27,.26,.39,.38,roof);
                    Rect(.27,.35,.39,.14,pale);
                    Rect(-.36,.04,.11,.36,(99,143,149));
                    return;
                }
                Rect(0,.24,.89,.32,Mix(roof,pale,.26));
                if(role==CountryTrade.Mine)
                {
                    Rect(-.05,-.17,.72,.41,Mix(roof,timber,.59));
                    Rect(-.08,-.17,.51,.24,Mix(roof,pale,.48));
                }
                else for(int row=0;row<3;row++)
                    Rect(.01,-.37+.14*row,.76,.065,role==CountryTrade.Fish?pale:timber);
            }

            // Open shop courts have their own entrance and planting strip.
            // Keeping them out of the city-wide soil distance field avoids
            // a large pale square around a lone building in a meadow.
            bool ShopCourt(CityLot lot)=>city.Era==5 && lot.Frontage && lot.Outline?.Count==4 &&
                lot.Buildings.Count==1 && lot.Buildings[0].UpgradeJob==0 && (lot.Buildings[0].Kind==CityBuildingKind.Market ||
                    CityLandmarkPlanner.AdaptedShop(lot.Buildings[0]));

            bool Country(CityLot lot)=>lot.UpgradeVillage??rural;
            const int blockAlpha = 246;
            if(layout.UpgradeBlocks.Count>0)
            {
                // Strip and compact an adjoining block over three shifts.
                // Road opening should not paint an entire district at once.
                var future=layout.FutureEra<=3?soil:Mix(soil,((byte)198,(byte)194,(byte)184),.55);
                foreach(var pad in layout.UpgradeBlocks)
                {
                    int course=layout.UpgradeGrading-pad.Start+1;
                    if(course<1)continue;
                    int density=Math.Min(3,course)*(pad.Paved?blockAlpha:240)/3;
                    Fill(pad.Face,future,density,true,!pad.Paved,true);
                }
            }
            if(city.Era<=1 && city.Site.Twins.Length>0)
                foreach(var wall in city.Walls)
                    if(!wall.Demolished && wall.Twins.Length>0)Fill(wall.Outline,beaten,104,true,true);
            // The bare-soil faces and paved blocks have identical RGB at
            // each pixel. Mark their coverage in alpha, then survey and
            // tint each covered pixel once. A block (246) always replaces
            // the patchy face beneath it (at most 240). Grading and twin
            // walls can mix different colours, so keep the original order.
            bool combineSoil = layout.UpgradeBlocks.Count == 0 && (city.Era > 1 || city.Site.Twins.Length == 0);
            foreach (var face in layout.Ground) Fill(face, veil, 240, true, true, markSoil: combineSoil);
            foreach (var block in layout.Blocks)
                if (layout.PaveBlock(block)) Fill(block, veil, blockAlpha, true, markSoil: combineSoil);
            if (combineSoil)
            {
                for (int j = soilBottom; j <= soilTop; j++)
                for (int i = soilLeft; i <= soilRight; i++)
                {
                    int k = (j * size + i) * 4;
                    int alpha = img[k + 3];
                    if (alpha == 0) continue;
                    if (!Open(i, j)) { img[k + 3] = 0; continue; }
                    var colour = Worn(veil, i, j);
                    img[k] = colour.Item1; img[k + 1] = colour.Item2; img[k + 2] = colour.Item3;
                    if (alpha < blockAlpha) img[k + 3] = (byte)Patch(alpha, i, j);
                }
            }
            foreach (var lot in layout.Lots)
            {
                if(Country(lot) && (lot.Zone==CityZone.Field || lot.Zone==CityZone.Park))CountryParcel(lot);
                else if (lot.Zone == CityZone.Park) Fill(lot.Outline, Park, 236, true);
                else if (lot.Zone == CityZone.Tribe)
                {
                    var court=layout.Doorstep(lot);
                    if(court==null)Fill(lot.Outline,beaten,240,true);
                    else
                    {
                        Fill(court.Rim,beaten,212,true);
                        if(court.Lane!=null)Fill(court.Lane,beaten,218,true);
                    }
                }
                else if (lot.Zone == CityZone.Field)
                {
                    var cover=fields?.Get(lot)??FarmCover.Survey;
                    var q=lot.Outline;
                    if(q.Count!=4)continue;
                    if(cover==FarmCover.Survey)
                    {
                        if(detail && mpp<1.25)
                            for(int k=0;k<4;k++)Line(q[k],q[(k+1)%4],.045,(154,129,87),.42,150);
                        continue;
                    }
                    var colour=FarmSheet.Colour(cover,(FarmPlot.KeyOf(q)&1)==0);
                    Fill(q,colour,238,true);
                    if(!detail || mpp>1.8)continue;
                    int n=Math.Clamp((int)((q[3]-q[0]).Length/Math.Max(2.2,4*mpp)),1,32);
                    for(int k=1;k<n;k++)
                    {
                        double s=(double)k/n;
                        Line(CityPoint.Lerp(q[0],q[3],s),CityPoint.Lerp(q[1],q[2],s),.12,(108,101,70),.43,55);
                    }
                }
                else if (lot.Frontage && CityLayout.HasYard(lot) && !ShopCourt(lot)) Fill(lot.Outline, veil, blockAlpha, true);
            }
            // far away, where single houses are not drawn, built lots read as a denser tone
            if (!detail && (!rural || layout.UpgradeExtent>0))
                foreach (var lot in layout.Lots)
                    if (!Country(lot) && lot.Buildings.Count > 0 && lot.Zone != CityZone.Park && lot.Zone != CityZone.Field && !ShopCourt(lot))
                        Fill(lot.Outline, Mix(veil, old ? ((byte)206, (byte)190, (byte)166) : ((byte)206, (byte)200, (byte)196), .36), 250, true);
            // A village has small measured yards around each farmhouse.
            if (detail && (!rural || layout.UpgradeExtent>0))
            {
                var yard = new CityPoint[4];
                foreach (var lot in layout.Lots)
                    foreach (var b in lot.Buildings)
                    {
                        if (Country(lot) || b.Footprint == null || b.Footprint.Length != 4 || ShopCourt(lot) || !Yard(b.Kind, out var yardColour, out double margin, out int yardAlpha)) continue;
                        // beaten earth is the local soil, packed pale
                        if (b.Kind == CityBuildingKind.House || b.Kind == CityBuildingKind.Hut || b.Kind == CityBuildingKind.Longhouse
                            || b.Kind == CityBuildingKind.Store || b.Kind == CityBuildingKind.Kiln) { yardColour = beaten; yardAlpha = 250; }
                        var mid = (b.Footprint[0] + b.Footprint[1] + b.Footprint[2] + b.Footprint[3]) * .25;
                        for (int k = 0; k < 4; k++)
                        {
                            double reach = Math.Max(.01, CityPoint.Distance(b.Footprint[k], mid));
                            yard[k] = mid + (b.Footprint[k] - mid) * ((reach + margin * 1.41) / reach);
                        }
                        Fill(yard, yardColour, yardAlpha, true,grading:lot.UpgradeEra.HasValue);
                    }
            }
            // the town's edge: trodden ground does not stop at a surveyed line. It thins out into the land around
            // it along a ragged margin, a little inside the outermost lots and a good way beyond them, and likewise
            // towards river banks and slopes inside the town. Never grow
            // this urban halo around an isolated survey peg or crop strip.
            if(!rural)
            {
                int ds = Math.Max(1, size / 1024), m = (size + ds - 1) / ds; float cell = (float)(mpp * ds);
                // Raster jobs own separate scratch buffers. Every used element is initialized
                // before the chamfer passes, so even overlapping cities can reuse the pool.
                var inside = ArrayPool<float>.Shared.Rent(m * m);
                var sample = ArrayPool<double>.Shared.Rent(size);
                uint[] rejected=null;
                try
                {
                    int left = m, right = -1, bottom = m, top = -1, occupied = 0;
                    for (int j = 0; j < m; j++)
                    {
                        int row = Math.Min(size - 1, j * ds + ds / 2) * size * 4 + 3;
                        int first = m, last = -1;
                        for (int i = 0; i < m; i++)
                        {
                            bool on = img[row + Math.Min(size - 1, i * ds + ds / 2) * 4] > 0;
                            inside[j * m + i] = on ? 1e6f : -1e6f;
                            if (!on) continue;
                            if (first == m) first = i;
                            last = i;
                            occupied++;
                        }
                        if (last < 0) continue;
                        left = Math.Min(left, first); right = Math.Max(right, last);
                        bottom = Math.Min(bottom, j); top = j;
                    }
                    bool mixed = occupied > 0 && occupied < m * m;
                    var margin=city.Site.District==null ? null : city.Site.Terrain as ICitySurveyMargin;
                    int words=(size*size+31)/32;
                    if(mixed && margin!=null)
                    {
                        // One bit per blocked sample keeps the second pass
                        // off the untouched map and independent of window alignment.
                        rejected=ArrayPool<uint>.Shared.Rent(words);
                        Array.Clear(rejected,0,words);
                    }
                    double rOut = Math.Max(10, Math.Min(42, (windowCentre.HasValue ? Extent(city) : halfExtent) * .036)), rIn = rOut * .55, ragged = rOut * .6;
                    // A distance step costs at least one cell. Beyond this
                    // border even the longest feather is invisible. Keep an
                    // extra cell for interpolation and one for rounding.
                    int pad = 2 + (int)Math.Ceiling(Math.Min(m, (rOut + ragged) / cell));
                    left = Math.Max(0, left - pad); right = Math.Min(m - 1, right + pad);
                    bottom = Math.Max(0, bottom - pad); top = Math.Min(m - 1, top + pad);
                    if (mixed) Chamfer(inside, m, cell, left, right, bottom, top);
                    for (int i = 0; i < size; ++i)
                        sample[i] = Math.Max(0, Math.Min(m - 1.001, (i + .5) / ds - .5));
                    int endX = Math.Min(size, (right + 1) * ds), endY = Math.Min(size, (top + 1) * ds);
                    for (int j = bottom * ds; mixed && j < endY; j++)
                    {
                        int j0 = (int)sample[j];
                        double ty = sample[j] - j0;
                        int lower = j0 * m, upper = Math.Min(m - 1, j0 + 1) * m;
                        for (int i = left * ds; i < endX; i++)
                        {
                            // The last row and column use the clamped
                            // fractional coordinate even at native resolution.
                            double sd;
                            if (ds == 1 && i + 1 < size && j + 1 < size) sd = inside[lower + i];
                            else
                            {
                                int i0 = (int)sample[i], i1 = Math.Min(m - 1, i0 + 1);
                                double tx = sample[i] - i0;
                                sd = (inside[lower + i0] * (1 - tx) + inside[lower + i1] * tx) * (1 - ty)
                                    + (inside[upper + i0] * (1 - tx) + inside[upper + i1] * tx) * ty;
                            }
                            if (sd > rIn + ragged || sd < -rOut - ragged) continue;
                            double noise = (grain.Sample(4, i, j) * .68 + grain.Sample(5, i, j) * .32 - .5) * 2 * ragged;
                            double t = Math.Max(0, Math.Min(1, (sd + noise + rOut) / (rIn + rOut))), f = t * t * (3 - 2 * t);
                            int k = (j * size + i) * 4;
                            if (img[k + 3] > 0) img[k + 3] = (byte)(img[k + 3] * f);
                            else if (f > .03)
                            {
                                if(!Open(i,j,layout.UpgradeBlocks.Count>0))
                                {
                                    if(rejected!=null)rejected[k>>7]|=1u<<((k>>2)&31);
                                    continue;
                                }
                                var col = Worn(veil, i, j);
                                img[k] = col.Item1; img[k + 1] = col.Item2; img[k + 2] = col.Item3; img[k + 3] = (byte)(236 * f);
                            }
                        }
                    }
                    if(rejected!=null)FadeSurveyEdge(img,size,margin,grain,ox,oy,mpp,rejected,words);
                }
                finally
                {
                    if(rejected!=null)ArrayPool<uint>.Shared.Return(rejected);
                    ArrayPool<double>.Shared.Return(sample);
                    ArrayPool<float>.Shared.Return(inside);
                }
            }
            var repair=siege?.Reconstruction;
            var enclosures=CityStreetWallPlan.Build(city,repair==null && (siege==null || siege.Damage==0));
            CityBuilding restoring=null;
            var losses=repair?.Losses(city,layout,enclosures,out restoring);

            // Grading follows the actual future centreline. It ends at
            // the working face, underneath the current roads and roofs.
            // No road casing, lane stripes or bridge symbol until opening.
            foreach(var work in layout.UpgradeRoads)
            {
                var a=work.A;
                var b=work.GradedEnd;
                var across=(work.B-a).Normalized.Perp;
                double r=Math.Min(work.HalfWidth,CityStreetInk.Radius(work.Kind,work.HalfWidth)*1.36);
                if(work.Kind==StreetClass.Rail)
                {
                    Line(a,b,r,(125,102,81),.83,236);
                    Line(a,b,r*.79,work.Progress<34?((byte)199,(byte)162,(byte)128):
                        ((byte)164,(byte)159,(byte)149),.56,246);
                    if(work.Progress<34)continue;
                    int ties=Math.Clamp((int)((b-a).Length/Math.Max(1.5,2.9*mpp)),1,256);
                    var shoulder=across*1.32;
                    for(int j=0;j<ties;j++)
                    {
                        var tie=CityPoint.Lerp(a,b,(j+.5)/ties);
                        Line(tie-shoulder,tie+shoulder,.13,(111,83,62),.40);
                    }
                    if(work.SteelFraction>0)
                    {
                        var tip=CityPoint.Lerp(a,b,work.SteelFraction);
                        for(int sign=-1;sign<=1;sign+=2)
                        {
                            var offset=across*(sign*.72);
                            Line(a+offset,tip+offset,.13,(72,87,106),.43);
                        }
                    }
                    continue;
                }
                Line(a,b,r,(140,111,81),.76,226);
                Line(a,b,r*.76,work.Progress<55?((byte)213,(byte)167,(byte)107):
                    ((byte)212,(byte)193,(byte)163),.48,248);
                if(!detail || mpp>r*.67)continue;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var shoulder=across*(r*.51*sign);
                    Line(a+shoulder,b+shoulder,.10,(159,132,97),.35,180);
                    Line(b+across*(sign*r*.24),b+across*(sign*r*.78),.24,(255,223,149),.72);
                }
            }

            void BuildingWork(CityBuilding b)
            {
                var corners=b.Footprint;
                int level=b.Demolishing?4-b.Construction:b.Construction;
                // A timber frame, a concrete podium and a stripped roof
                // need different silhouettes at both map resolutions.
                int style=(int)(b.UpgradeJob%11);
                bool steel=b.Storeys>=4 || b.Kind is CityBuildingKind.Factory or CityBuildingKind.Warehouse;
                var timber=b.Demolishing?((byte)129,(byte)72,(byte)50):steel?
                    ((byte)93,(byte)105,(byte)115):((byte)132,(byte)96,(byte)61);
                var raw=steel?((byte)165,(byte)157,(byte)140):((byte)183,(byte)143,(byte)108);
                var shell=steel?((byte)183,(byte)184,(byte)173):((byte)207,(byte)167,(byte)115);
                var roof=BuildingColour(b.Kind);
                var baseCoat=level==1?raw:level==2?shell:Mix(roof,shell,.22);
                var soil=Mix(baseCoat,style<6?((byte)125,(byte)106,(byte)87):((byte)242,(byte)231,(byte)203),
                    .025*Math.Abs(style-5));
                if(b.Demolishing)soil=Mix(soil,(143,87,70),.50);
                Fill(corners,soil);
                if(corners.Length!=4 || Math.Min(b.Width,b.Depth)<2.7*mpp)return;
                Outline(corners,.25,timber,.50);
                CityPoint At(double x,double z)=>corners[0]+(corners[1]-corners[0])*x+
                    (corners[3]-corners[0])*((style&1)==0?z:1-z);
                if(b.Demolishing)
                {
                    if(level>=2)
                    {
                        double end=level==3?.73:.38;
                        Fill(new[]{At(.08,.08),At(.92,.08),At(.92,end-.14),At(.54,end),At(.08,end-.05)},roof);
                        Line(At(.10,.16),At(.89,.16),.25,timber,.45);
                    }
                    Line(At(.15,.65),At(.38,.79),.37,(113,84,72),.49);
                    Line(At(.52,.73),At(.86,.61),.39,(219,180,142),.54);
                    return;
                }
                if(level==1)
                {
                    Line(At(.14,.25),At(.86,.25),.32,(238,208,158),.46);
                    Line(At(.14,.75),At(.86,.75),.32,(238,208,158),.46);
                }
                else
                {
                    var pale=steel?((byte)222,(byte)230,(byte)228):((byte)239,(byte)213,(byte)171);
                    int bays=Math.Clamp((int)(b.Width/3.5),2,5);
                    for(int i=1;i<bays;i++)
                    {
                        double x=(double)i/bays;
                        Line(At(x,.09),At(x,.91),.26,pale,.43);
                    }
                    Line(At(.07,.50),At(.93,.50),.26,timber,.43);
                    if(level==3)
                    {
                        double covered=.49+.034*(style%6);
                        var panel=new[]{At(.08,.08),At(.92,.08),At(.92,covered),At(.08,covered)};
                        Fill(panel,Mix(roof,steel?((byte)107,(byte)123,(byte)139):((byte)158,(byte)98,(byte)69),.32));
                    }
                }
            }

            // Paint isolated commercial forecourts after the terrain feather.
            // A path follows the surveyed perpendicular to the nearest street.
            void Court(CityLot lot)
            {
                var b=lot.Buildings[0];
                double distance=29;
                var door=b.Centre;
                foreach(int id in g.EdgesNear(b.Centre,b.Centre,distance))
                {
                    var e=g.Edges[id];
                    if(!e.Alive || e.Bridge || e.Class>=StreetClass.Expressway)continue;
                    var a=g.PA(e);var z=g.PB(e);
                    double d=CityGeometry.SegmentDistance(b.Centre,a,z,out double t);
                    if(d>=distance)continue;
                    var foot=CityPoint.Lerp(a,z,t);
                    // An adjacent alley at a corner may be nearer but it
                    // cannot move the front door to the side of the shop.
                    if(CityPoint.Dot(b.Centre-foot,b.Axis.Perp)<d*.92 ||
                       d>b.Depth*.5+g.RoadHalfWidth(e.Class)+3.9)continue;
                    distance=d;door=foot;
                }
                Fill(lot.Outline,(178,195,159),183,true);
                if(distance>=29)return;
                var u=(door-b.Centre).Normalized;
                var portico=b.Centre+u*(Math.Min(b.Width,b.Depth)*.43);
                var apron=CityGeometry.Quad((portico+door)*.5,u,(door-portico).Length*.5,2.15);
                var surveyPad=CityGeometry.Quad((portico+door)*.5,u,(door-portico).Length*.5,1.6);
                if(!CityLayout.GroundOnBank(city,apron))return;
                Fill(apron,(212,205,188),248,true);
                Fill(surveyPad,(240,230,213),242,true);
            }

            foreach(var lawn in layout.Commons)
            {
                Fill(lawn.Bound,(167,202,155),236,true);
                if(mpp<2)Outline(lawn.Bound,.48,(133,175,117),.43);
            }
            if(mpp<1.4 && !rural)
                foreach(var lot in layout.Lots)
                foreach(var home in lot.Buildings)
                {
                    if(!home.FrontDoorReady ||
                        Math.Max(Math.Abs(home.Centre.X-c.X),Math.Abs(home.Centre.Y-c.Y))>
                            halfExtent+home.Depth+7)continue;
                    Line(home.EntryKerb,home.FrontStep,home.EntryHalfWidth,(240,230,210),.44,243);
                }

            var shadow=new CityPoint[4];
            if(city.Era>=4 && !rural)
            {
                foreach(var lot in layout.Lots)if(ShopCourt(lot))Court(lot);
                // Low, consistent cartographic relief. Cast onto the ground
                // before painting any roof so adjacent outlines always win.
                foreach(var lot in layout.Lots)
                foreach(var b in lot.Buildings)
                {
                    if(b.Footprint?.Length!=4 || b.Facility!=null || b.Construction>0 || CityAmenities.Is(b.Kind) ||
                       b.Storeys<3 || !detail && !ShopCourt(lot) ||
                       Math.Max(Math.Abs(b.Centre.X-c.X),Math.Abs(b.Centre.Y-c.Y))>halfExtent+b.Width+b.Depth)continue;
                    var offset=new CityPoint(.68,-1)*Math.Min(3.45,.92+b.Storeys*.24);
                    for(int i=0;i<4;i++)shadow[i]=b.Footprint[i]+offset;
                    Fill(shadow,(75,86,97),89,true);
                }
            }

            void UpperFloors(CityBuilding b)
            {
                var fp=b.Footprint;
                var edge=CityLandmarkPlanner.AdaptedShop(b)?((byte)119,(byte)126,(byte)134):((byte)129,(byte)136,(byte)149);
                Fill(fp,edge);
                // At small scales a single, cool inset communicates the
                // parapet. Only draw plant rooms above their sampling limit.
                double trim=Math.Clamp(mpp*.82,.42,1.43);
                double u=b.Width*.5-trim,z=b.Depth*.5-trim;
                if(u<.55 || z<.55)return;
                CityPoint along=b.Axis*u,inside=b.Axis.Perp*z;
                var roof=b.Centre;
                if(!CityGeometry.Contains(fp,roof+along+inside) || !CityGeometry.Contains(fp,roof-along+inside) ||
                    !CityGeometry.Contains(fp,roof+along-inside) || !CityGeometry.Contains(fp,roof-along-inside))return;
                void Panel(double x,double y,double w,double h,(byte,byte,byte) ink)
                {
                    var at=roof+along*x+inside*y;
                    var a=along*w;var b0=inside*h;
                    shadow[0]=at-a-b0;shadow[1]=at+a-b0;
                    shadow[2]=at+a+b0;shadow[3]=at-a+b0;
                    Fill(shadow,ink);
                }
                bool garden=b.Landmark==CityLandmarkKind.ForestTower;
                var tint=garden?((byte)165,(byte)194,(byte)157):b.Landmark!=CityLandmarkKind.None?
                    ((byte)223,(byte)214,(byte)198):((byte)198,(byte)205,(byte)213);
                Panel(0,0,1,1,tint);
                if(Math.Min(u,z)<4.5*mpp)return;
                Panel(-.19,-.09,.48,.46,(165,174,185));
                Panel(-.24,-.02,.45,.41,(232,232,230));
                if(Math.Min(u,z)>=7*mpp)
                {
                    Panel(.58,.37,.19,.30,(139,160,177));
                    Panel(.58,-.33,.19,.25,(151,169,182));
                }
            }

            if(!detail && !rural && city.Era>=5)
                foreach(var lot in layout.Lots)if(ShopCourt(lot))
                {
                    var b=lot.Buildings[0];
                    if(b.Storeys>=4)UpperFloors(b);
                    else Fill(b.Footprint,BuildingColour(b.Kind));
                }

            // Preserve public spaces and isolated farmsteads even on the regional atlas.
            bool showBuildings = detail || rural || layout.UpgradeExtent>0 || layout.HasRenovations;
            foreach (var lot in layout.Lots)
                if (lot.Buildings.Count != 0)
                    foreach (var b in lot.Buildings)
                    {
                        // Keep the survey's original keyline and cast shadow.
                        // Damage is an overprint strictly inside the footprint.
                        if (b.Facility != null) continue;
                        bool amenity = CityAmenities.Is(b.Kind);
                        if (!showBuildings && !amenity) continue;
                        if(b.UpgradeJob!=0 || b.Renovation!=null){BuildingWork(b);continue;}
                        if(!detail && !Country(lot) && !amenity)continue;
                        int era=lot.UpgradeEra??city.Era;
                        if (amenity && b.Construction == 0)
                        {
                            PaintAmenity(b, era, img, size, ox, oy, mpp);
                            continue;
                        }
                        if(Country(lot) && b.Construction==0){CountryRoof(b,era);continue;}
                        if (b.Kind == CityBuildingKind.Pen || b.Kind == CityBuildingKind.Hearth) { Outline(b.Footprint, .3, BuildingColour(b.Kind), .5); continue; }
                        if (b.Construction > 0)
                        {
                            Fill(b.Footprint, (218, 188, 147));
                            Outline(b.Footprint, .55, (130, 92, 62), .65);
                            continue;
                        }
                        if(era>=4 && b.Storeys>=4 && b.Footprint?.Length==4 &&
                           (b.Landmark!=CityLandmarkKind.None || CityLandmarkPlanner.AdaptedShop(b) ||
                            b.Kind is CityBuildingKind.Highrise or CityBuildingKind.Slab or CityBuildingKind.Midrise))
                        {
                            if(Math.Max(Math.Abs(b.Centre.X-c.X),Math.Abs(b.Centre.Y-c.Y))<=halfExtent+b.Width+b.Depth)
                                UpperFloors(b);
                            continue;
                        }
                        var col = BuildingColour(b.Kind);
                        Fill(b.Footprint, col);
                        // A half-pixel stroke on both sides can otherwise
                        // replace the entire roof at regional magnification.
                        if (mpp < 3.2 && Math.Min(b.Width,b.Depth)>=4*mpp) Outline(b.Footprint, .35, ((byte)(col.r * .8), (byte)(col.g * .8), (byte)(col.b * .8)), .5);
                    }
            // Render the exact footprint even on a district overview. Keep the
            // fragmented outline and timberwork inside it so roads remain clear.
            if(losses!=null)
                foreach(var loss in losses)
                {
                    var b=loss.Key; var q=b.Footprint;
                    if(q==null || q.Length<3)continue;
                    int level=loss.Value.Stage;
                    var soot=Mix(BuildingColour(b.Kind),(66,54,49),level*.30);
                    Fill(q,soot);
                    if(!detail || mpp>2.4 || q.Length!=4)continue;
                    double span=Math.Min(b.Width,b.Depth);
                    if(span>=7*mpp && span>=2.7)
                        DamagedRoof(b,level,loss.Value.Mirrored,span);
                    if(b==restoring && span>=3*mpp)
                    {
                        // The paid patch follows the missing end of the front
                        // room. The original street entrance stays visible.
                        var x=b.Axis*(loss.Value.Mirrored?-b.Width:b.Width);
                        var z=b.Axis.Perp*b.Depth;
                        var start=b.Centre+x*.127-z*.466;
                        var end=start+x*.316;
                        Rebuild(start,end,start+z*.159,end+z*.159,city.Era==0);
                    }
                }
            void DamagedRoof(CityBuilding b,int level,bool reverse,double span)
            {
                // Use the same gable, lintel and post bearings as the model.
                // Both eaves are read left to right. Indexing opposite polygon
                // edges in winding order instead would draw a series of Xs.
                var front=b.Axis*(reverse?-b.Width:b.Width);
                var depth=b.Axis.Perp*b.Depth;
                double pad=Math.Max(.047,Math.Max(.29,.54*mpp)/span);
                CityPoint At(double x,double z)=>b.Centre+front*(Math.Clamp(x,pad,1-pad)-.5)
                    +depth*(Math.Clamp(z,pad,1-pad)-.5);
                int pattern=(int)(CityLandmarkPlanner.DoorKey(city.Site.Seed,b.Centre)%4u);
                (byte,byte,byte) timber=(88,62,44), coal=(58,44,38), stone=(175,145,114);
                var tile=Mix(BuildingColour(b.Kind),old?((byte)163,(byte)97,(byte)69):((byte)99,(byte)94,(byte)90),.71);
                Line(At(.04,.03),At(.04,.96),.255,timber,.51);
                Line(At(.04,.94),At(.74-.069*level,.94),.251,stone,.51);
                Line(At(.06,.06),At(.341,.06),.183,stone,.43);
                Line(At(.61,.06),At(.923,.06),.19,timber,.43);
                if(span<13*mpp)return;
                if(level==3)
                {
                    // The outer partition, hearth and collapsed floorboards
                    // remain legible on a fully opened roof at street scale.
                    double split=.233+.0383*pattern;
                    Line(At(split,.607),At(split,.927),.132,stone,.47);
                    Line(At(.057,.365),At(.335,.365),.148,timber,.47);
                    Line(At(pattern%2==0?.138:.228,.251),At(pattern%2==0?.138:.228,.251),
                        Math.Min(.47,.072*span),stone,.61);
                    for(int i=0;i<6;i++)
                    {
                        double z=.344+i*.082;
                        Line(At(.117+.0293*(i%3),z),At(.369+.0087*pattern,z+.0637),
                            i%3==1?.102:.087,i%3==2?timber:coal,.39);
                    }
                }
                Line(At(.058,.916),At(.546+.0294*pattern,.63+.036*pattern),.173,coal,.49);
                Line(At(.631+.0286*pattern,.181),At(.954,.534),.17,timber,.49);
                if(level<3)
                {
                    double surviving=level==1?.445:.192;
                    Line(At(.058,.50),At(.841,.50),.13,coal,.48);
                    for(int k=1;k<4;k++)
                    {
                        double x=.058+.261*k;
                        Line(At(x,.05+.069*((k+pattern)%3)),At(x,.945-.035*((2*k+pattern)%3)),.109,timber,.48);
                    }
                    var row=new CityPoint[4];
                    int bands=span>31*mpp?7:3;
                    for(int sign=-1;sign<=1;sign+=2)
                    for(int i=0;i<bands;++i)
                    {
                        double a=.5+sign*i*.46/bands,end=.5+sign*(i+1)*.46/bands;
                        double length=surviving+.0347*((i*3+sign+7+pattern)%4);
                        row[0]=At(.04,a);row[1]=At(length,a);
                        row[2]=At(length,end);row[3]=At(.04,end);
                        Fill(row,Mix(tile,coal,(i+pattern)%4==1?.44:sign<0?.23:.04));
                    }
                    Line(At(.04,.5),At(surviving,.5),.121,stone,.45);
                }
                if(span<22*mpp)return;
                for(int i=0;i<6+level*2;i++)
                {
                    int n=(i*13+pattern*9)%31;
                    double x=.567+.097*(n%4),z=.147+.127*((n*5)%6);
                    Line(At(x,z),At(x+.033,z+.013),.124,i%3==0?stone:coal,.39);
                }
            }
            void Rebuild(CityPoint a,CityPoint b,CityPoint c,CityPoint d,bool timber)
            {
                // Project the scaffold boards and the installed materials
                // into their surveyed patch. No line caps over the road.
                var panel=new CityPoint[4];
                CityPoint Point(double x,double z)=>CityPoint.Lerp(CityPoint.Lerp(a,b,x),CityPoint.Lerp(c,d,x),z);
                void Piece(double x0,double x1,double z0,double z1,(byte,byte,byte) colour)
                {
                    panel[0]=Point(x0,z0);panel[1]=Point(x1,z0);
                    panel[2]=Point(x1,z1);panel[3]=Point(x0,z1);
                    Fill(panel,colour);
                }
                Piece(0,1,0,1,(76,55,41));
                Piece(.032,.968,.066,.924,(174,126,68));
                if(CityPoint.Distance(a,b)>=9*mpp)
                {
                    Piece(.088,.142,.014,.979,(107,76,46));
                    Piece(.831,.889,.014,.979,(107,76,46));
                    Piece(.04,.961,.421,.512,(106,73,44));
                }
                if(repair.Courses==0)return;
                double step=.927/CityDamageSurvey.Rows;
                Piece(.034,.034+repair.Courses*step,.136,.863,(112,87,60));
                for(int i=0;i<repair.Courses;i++)
                {
                    double at=.034+i*step;
                    Piece(at+.006,at+step-.006,.16,.818,timber?((byte)237,(byte)184,(byte)106):
                        ((byte)225,(byte)210,(byte)178));
                }
            }
            foreach (var facility in layout.Facilities) Facility(facility);
            // Shared line work, with all casings laid down before the centres so a
            // joining street never has a dark bar across its mouth.
            if(mpp<3.5)
                foreach(var trail in layout.Greenways)
                    for(int i=1;i<trail.Length;i++)
                    {
                        Line(trail[i-1],trail[i],layout.IsCommonWalk(trail)?1.59:3.8,(149,186,131),.72,207);
                        Line(trail[i-1],trail[i],1.11,(234,223,198),.46,245);
                    }
            // The coloured margins of entrance paths finish under the loop.
            if(mpp<2)
            foreach(var lawn in layout.Commons)
            {
                Line(lawn.Centre,lawn.Centre,3.0,(234,223,198),.65,255);
                for(int i=1;i<lawn.Circuit.Length;i++)
                    Line(lawn.Circuit[i-1],lawn.Circuit[i],.94,(241,229,201),.56,250);
                if(lawn.Pavilion is CityPoint gazebo)
                {
                    Line(lawn.Centre,gazebo,.92,(241,229,201),.54,250);
                    Line(gazebo,gazebo,3.62,(89,119,105),.7,245);
                }
            }
            CityStreetInk.Paint(city, size, mpp, ox, oy, detail || city.Era>=4 && mpp<1.4, Px,layout,openOutlets);
            foreach (var bridge in layout.Bridges)
            {
                if (!detail && bridge.Class<StreetClass.Arterial)continue;
                double len=bridge.Length;
                double w=Math.Max(1.45*mpp,CityStreetInk.Radius(bridge.Class,g.RoadHalfWidth(bridge.Class)));
                var mid=(bridge.Start+bridge.End)*.5;
                if(Math.Max(Math.Abs(mid.X-c.X),Math.Abs(mid.Y-c.Y))>halfExtent+len*.5+2*w)continue;
                var u=bridge.Axis;var v=u.Perp;
                // Keep the route colour through the crossing. The paired outer strokes,
                // lighter coping and splayed wing walls read as a bridge even zoomed out.
                (byte,byte,byte) outline=(78,85,91), ashlar=(232,227,210);
                var body=CityStreetInk.Colour(bridge.Class,false);
                var rim=CityStreetInk.Colour(bridge.Class,true);
                double kerb=Math.Max(.46*mpp,w*.15);
                if(len>mpp*4)
                    Fill(CityGeometry.Quad(mid+new CityPoint(.25,-.58)*w,u,len*.48,w+kerb), (31,52,62),92);
                Fill(CityGeometry.Quad(mid,u,len*.5,w+kerb),outline);
                Fill(CityGeometry.Quad(mid,u,len*.5,w),ashlar);
                Fill(CityGeometry.Quad(mid,u,len*.5,w*.84),rim);
                Fill(CityGeometry.Quad(mid,u,len*.5,w*.73),body);
                if(len<5*mpp)continue;
                for(int side=-1;side<=1;side+=2)
                {
                    var across=v*side;
                    for(int end=-1;end<=1;end+=2)
                    {
                        var heel=mid+u*(end*len*.5)+across*(w+kerb*.5);
                        var tip=heel+(across+u*end)*Math.Min(w*.45,len*.13);
                        Line(heel,tip,kerb*.72,outline,.62);
                    }
                    if(!detail || len/bridge.Bays<6*mpp)continue;
                    for(int j=1;j<bridge.Bays;j++)
                    {
                        var p=bridge.Start+u*(bridge.PierFraction(j)*len)+across*w;
                        double cap=Math.Min(w*.38,len/bridge.Bays*.17);
                        if(bridge.Kind==CityBridgeKind.CableStayed)
                        {
                            Line(p-u*cap,p-u*(cap*3.3),kerb*.46,outline,.48);
                            Line(p+u*cap,p+u*(cap*3.3),kerb*.46,outline,.48);
                        }
                        Fill(CityGeometry.Quad(p,u,cap,cap*.9),outline);
                        Fill(CityGeometry.Quad(p,u,cap*.56,cap*.48),ashlar);
                    }
                }
            }
            // walls and stockades with gaps at the gates; under siege, the outer walls already taken are drawn
            // broken and faded, and the wall being fought over shows its battered stretches and breaches
            int standing=0;
            foreach(var ring in enclosures) if(ring.Rank>=0)standing++;
            int taken=siege==null ? 0 : Math.Min(siege.FallenWalls,
                siege.Remaining>0 || siege.FallenWalls==0 ? Math.Max(0,standing-1) : standing);
            var ribbon=new CityPoint[4];
            // Use the same mitred footprint as the intact curtain. A round
            // warning stroke spills across the neighbouring road, moat or
            // doorway at both atlas scales. Retire alarms when fighting ends.
            void DamagedSpan(CityStreetWallPlan.Span span,int stage,double inner,double outer)
            {
                CityPoint On(double t,double side)
                {
                    double width=side<0?side*inner:side*outer;
                    return CityPoint.Lerp(span.A+span.StartOffset*width,span.B+span.EndOffset*width,t);
                }
                void Facet(double from,double to,double a,double b,(byte,byte,byte) colour)
                {
                    ribbon[0]=On(from,a);ribbon[1]=On(from,b);
                    ribbon[2]=On(to,b);ribbon[3]=On(to,a);
                    Fill(ribbon,colour);
                }
                if(stage<3)
                {
                    if(siege.UnderAttack)
                        Facet(0,1,-1,1,stage==1?((byte)202,(byte)132,(byte)72):((byte)184,(byte)77,(byte)46));
                    else Facet(0,1,-1,1,stage==1?((byte)139,(byte)97,(byte)72):((byte)107,(byte)71,(byte)56));
                    if(!detail || span.Length<3*mpp)return;
                    Facet(.12,.37,-1,-.5,(89,64,53));
                    Facet(.32,.68,.45,.73,(185,143,103));
                    if(stage==1)return;
                    Facet(.54,.79,-.92,.25,(78,59,49));
                    Facet(.72,.9,.1,.68,(86,67,58));
                    return;
                }
                // Keep the lost centre open. Short shoulders, charred sill
                // and scattered pieces remain in place until funding arrives.
                if(siege.UnderAttack)
                {
                    Facet(0,.31,-1,1,(206,48,36));
                    Facet(.66,1,-1,1,(206,48,36));
                }
                else
                {
                    Facet(0,.18,-1,1,(92,64,49));
                    Facet(.77,1,-1,1,(104,73,57));
                }
                if(!detail || span.Length<3*mpp)return;
                Facet(.16,.31,-.62,.25,(120,87,63));
                Facet(.65,.79,.2,.88,(135,98,73));
                Facet(.27,.43,.45,.75,(149,116,92));
                Facet(.51,.64,-.86,-.56,(111,77,55));
                Facet(.67,.74,-.53,-.3,(167,138,116));
                Facet(.12,.2,.59,.82,(187,148,108));
                Facet(.81,.94,-.79,-.67,(185,143,103));
            }
            int workingRank=repair?.Funded==true && !repair.District && detail && mpp<=2.4 ?
                CityDamageSurvey.Rank(repair.StandingMask,enclosures,repair.Ring) : -2;
            foreach (var ring in enclosures)
            {
                var wall=ring.Wall;
                bool fence=ring.Timber;
                int rank=ring.Rank;
                bool fallen=rank>=0 && rank<taken;
                bool fought=siege!=null && rank==taken && (siege.Damage!=0 || siege.UnderAttack);
                ulong registered=repair?.DamageAt(enclosures,rank)??0;
                var scar=registered!=0 ? new CitySiegeMarks { Damage=registered } : fought ? siege : null;
                double bx0 = double.MaxValue, bx1 = double.MinValue, by0 = double.MaxValue, by1 = double.MinValue;
                if (fought) foreach (var q in wall.Outline) { bx0 = Math.Min(bx0, q.X); bx1 = Math.Max(bx1, q.X); by0 = Math.Min(by0, q.Y); by1 = Math.Max(by1, q.Y); }
                double wcx = (bx0 + bx1) * .5, wcy = (by0 + by1) * .5;
                if (fought && siege.UnderAttack)
                {
                    // the besiegers' lines: a broken red ring a bowshot outside the wall
                    var centre = new CityPoint(wcx, wcy); double stand = fence ? 26 : 60;
                    for (int i = 0; i < wall.Outline.Count; i++)
                    {
                        CityPoint a = wall.Outline[i], b = wall.Outline[(i + 1) % wall.Outline.Count];
                        double da = Math.Max(1, CityPoint.Distance(a, centre)), db = Math.Max(1, CityPoint.Distance(b, centre));
                        a = centre + (a - centre) * ((da + stand) / da); b = centre + (b - centre) * ((db + stand) / db);
                        int n = Math.Max(1, (int)(CityPoint.Distance(a, b) / 14));
                        for (int k = 0; k < n; k++)
                            if ((k + i) % 2 == 0) Line(CityPoint.Lerp(a, b, (double)k / n), CityPoint.Lerp(a, b, (k + .7) / n), fence ? 1.6 : 3.2, (196, 40, 30), detail ? 1.2 : 1.0, 215);
                    }
                }
                for(int i=0;i<ring.Spans.Count;i++)
                {
                    var span=ring.Spans[i];
                    if(span.Gate>=0) continue;
                    var p=span.A; var q=span.B;
                    if(fallen)
                    {
                        if((i&1)==0)Line(p,q,fence?.8:2.6,(132,104,94),fence?.7:1.0);
                        continue;
                    }
                    int stage=scar!=null ? ring.SpanStage(span,scar) : 0;
                    double radius=Math.Max(fence?1:3.5,mpp*(fence?.8:1.3));
                    double outside=wall.AtTwin(span.Centre)==null ? radius : .25*radius;
                    if(stage>0)
                    {
                        DamagedSpan(span,stage,radius,outside);
                        continue;
                    }
                    // Round line ends would protrude back across a narrow gate.
                    // The ribbon shares its mitres and trim with the street mesh.
                    // Two adjoining sheets print the inside half each. Keep a
                    // fractional overlap so mip filtering does not cut a slit
                    // down the middle when both district textures are visible.
                    ribbon[0]=p-span.StartOffset*radius; ribbon[1]=p+span.StartOffset*outside;
                    ribbon[2]=q+span.EndOffset*outside; ribbon[3]=q-span.EndOffset*radius;
                    var work=layout.WallAt(span.Centre);
                    var ink=fence?Stockade:Wall;
                    if(!work.Unfinished){Fill(ribbon,ink);continue;}
                    Fill(ribbon,Mix((199,187,165),ink,work.Height));
                    if(work.Order!=null && span.Length>mpp*1.35)
                    {
                        var dye=work.Order.Demolishing?((byte)163,(byte)100,(byte)73):((byte)220,(byte)159,(byte)80);
                        Line(span.Trace(.14,-radius*.45),span.Trace(.86,-radius*.45),
                            fence?.38:.67,dye,.55);
                    }
                }
                if(!detail || fallen)continue;
                var site=rank>=0 && rank==workingRank ? new CityWatchDamageSite(ring,repair.Section):default;
                if(site.Length>0 && !site.Portal)
                {
                    // Rebuild both shoulders below neighbouring gate posts.
                    // The walkable middle 45% remains open in every row.
                    var cut=ring.HitSpan(repair.Section);
                    double inner=Math.Max(fence?1:3.5,mpp*(fence?.8:1.3));
                    double outer=wall.AtTwin(cut.Centre)==null?inner:inner*.25;
                    CityPoint At(double t,double z)=>CityPoint.Lerp(cut.A+cut.StartOffset*z,cut.B+cut.EndOffset*z,t);
                    void Shoulder(double i,double j)=>Rebuild(At(i,-inner*.584),At(j,-inner*.584),
                        At(i,outer*.279),At(j,outer*.279),fence);
                    Shoulder(.021,.254);
                    Shoulder(.979,.746);
                }
                foreach(var portal in ring.Portals)
                {
                    double jamb=fence?.45:portal.Compact?.64:1.35;
                    if(scar==null || !ring.GateLost(portal,scar))
                    {
                        var work=layout.WallAt(portal.Centre);
                        var jambInk=fence?((byte)95,(byte)70,(byte)46):((byte)120,(byte)87,(byte)67);
                        if(work.Unfinished)jambInk=Mix((221,174,108),jambInk,work.Height);
                        for(int side=-1;side<=1;side+=2)
                        {
                            var at=portal.Centre+portal.Along*(side*(portal.Width*.5+jamb));
                            Fill(CityGeometry.Quad(at,portal.Along,jamb,fence?1.35:3.95),jambInk);
                        }
                    }
                    if(site.Portal && site.Centre.Equals(portal.Centre))
                    {
                        double sign=CityPoint.Dot(portal.Along,site.Outside.Perp)>=0?1:-1;
                        var start=portal.Centre+portal.Along*((portal.Width*.5+jamb*.08)*sign);
                        var end=start+portal.Along*(jamb*1.84*sign);
                        var normal=portal.Along.Perp*(fence?1.18:2.75);
                        Rebuild(start-normal,end-normal,start+normal,end+normal,fence);
                    }
                }
            }
            if(layout.UpgradeStation is CityBuilding station && layout.UpgradeTerminal is CityRailTerminal planned)
            {
                if(layout.UpgradePlatform)
                {
                    double half=station.Construction==1?5:station.Construction==2?11.5:17.5;
                    var pad=CityGeometry.Quad(planned.Stop-planned.Outward*3.09,planned.Axis,half,1.31);
                    Fill(pad,(192,173,148));
                    Outline(pad,.15,(123,98,73),.38);
                }
                BuildingWork(station);
            }
            if (city.PassengerTerminal is CityRailTerminal terminal)
            {
                // Draw the actual platform rather than a 120 m placeholder
                // rectangle which could overwrite an adjoining house.
                var outward=terminal.Outward;
                var axis=terminal.Axis;
                var at=terminal.Stop;
                // A buffer is a stop, not another spur into the sea.
                if(terminal.PositiveTerminus)Buffer(at+axis*(terminal.PositiveReach-1));
                if(terminal.NegativeTerminus)Buffer(at-axis*(terminal.NegativeReach-1));
                void Buffer(CityPoint end)
                {
                    double h=Math.Max(.86,mpp*.65),w=Math.Max(3.36,mpp*1.77);
                    Fill(CityGeometry.Quad(end,axis,h*1.54,w),(64,78,89),land:true);
                    Fill(CityGeometry.Quad(end,axis,h*.72,w*.65),(227,184,139),land:true);
                }
                if(terminal.Covered)
                {
                    Fill(terminal.Walk,(226,223,210),land:true);
                    Fill(terminal.Plot,(91,98,143),land:true);
                    Fill(CityGeometry.Quad(at,axis,2.43,1.52),(200,215,236),land:true);
                    Fill(CityGeometry.Quad(at-outward*.81,axis,1.25,.42),(67,75,124),land:true);
                }
                else if(detail)
                {
                    Fill(terminal.Walk,(222,214,194),land:true);
                    Fill(CityGeometry.Quad(at-outward*3.09,axis,17.7,1.5),(219,214,202),land:true);
                    if(terminal.Hall)
                    {
                        if(terminal.Square)
                        {
                            Fill(CityGeometry.Quad(at-outward*18.2,axis,14.14,4.1),(228,219,200),land:true);
                            for(int side=-1;side<=1;side+=2)
                                Fill(CityGeometry.Quad(at-outward*20.36+axis*(10.15*side),axis,1.56,.94),
                                    (147,183,136),land:true);
                        }
                        Fill(CityGeometry.Quad(at-outward*10.5,axis,13.9,4.19),(132,152,169),land:true);
                        Fill(CityGeometry.Quad(at-outward*10.1,axis,13.54,3.64),(220,230,235),land:true);
                        Fill(CityGeometry.Quad(at-outward*10.1,axis,12.56,1.53),(170,196,211),land:true);
                    }
                }
                // Standalone printouts have no campaign marker layer. In a
                // campaign an independently scaled symbol owns both LODs.
                double x=(at.X-ox)/mpp,y=(at.Y-oy)/mpp;
                double radius=detail?8.7:6.2;
                if(city.Site.PassengerCorridors==null)
                for(int j=Math.Max(0,(int)(y-radius-1));j<=Math.Min(size-1,y+radius+1);j++)
                for(int i=Math.Max(0,(int)(x-radius-1));i<=Math.Min(size-1,x+radius+1);i++)
                {
                    double dx=Math.Abs(i+.5-x)/radius,dy=(j+.5-y)/radius;
                    double d=Math.Sqrt(dx*dx+dy*dy);
                    if(d>1.05 || !Open(i,j))continue;
                    bool body=dy>-.315 && dy<.56 && dx<.485 && dx+Math.Abs(dy-.12)<.822;
                    bool window=dy>.045 && dy<.377 && dx<.31;
                    bool wheel=dy<-.20 && dy>-.57 && Math.Abs(dx+.57*(dy+.20)-.25)<.11;
                    bool pale=d>.861 || body && !window || wheel;
                    Px(i,j,pale?((byte)252,(byte)254,(byte)255):((byte)31,(byte)104,(byte)170),
                        (int)(255*Math.Clamp((1.05-d)*radius,0,1)));
                }
            }
            if(layout.CountryPost is CountryLookout post)
            {
                var centre=post.Centre;
                double radius=Math.Max(3.16,Math.Min(4.5,mpp*1.9));
                Line(post.Road,centre,1.0,(183,158,123),.61,255);
                Fill(CityGeometry.Quad(centre+new CityPoint(.48,-.58),post.Axis,radius,radius),(45,40,34),104);
                Fill(CityGeometry.Quad(centre,post.Axis,radius,radius),(83,71,58));
                Fill(CityGeometry.Quad(centre,post.Axis,radius*.79,radius*.79),(224,203,157));
                var flag=post.Colour;
                Fill(CityGeometry.Quad(centre,post.Axis,radius*.52,radius*.52),((byte)(flag>>16),(byte)(flag>>8),(byte)flag));
            }
            return img;
        }
    }
}
