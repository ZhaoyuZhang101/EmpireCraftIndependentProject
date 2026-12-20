using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Orbis.Flat
{
    public readonly struct FlatTreeFootprint
    {
        public readonly double Longitude, Latitude, Radius, RadiansPerMetre;
        public FlatTreeFootprint(double longitude, double latitude, double radius,double radiansPerMetre=0)
        { Longitude = longitude; Latitude = latitude; Radius = radius; RadiansPerMetre=radiansPerMetre; }
    }

    public struct FlatTreeInstance
    {
        public int Tile { get; internal set; }
        public int Slot { get; internal set; }
        public TreeSpecies Species { get; internal set; }
        public double Longitude { get; internal set; }
        public double Latitude { get; internal set; }
        public float HeightInTiles { get; internal set; }
        public float RadiusInTiles { get; internal set; }
        // The atlas symbol represents a stand. Street clearance follows the
        // individual tree, including in the months before anyone zooms in.
        public const float MetresPerReferenceTile=60f;
        public float RadiusMetres => RadiusInTiles*MetresPerReferenceTile;
        public float HeightMetres => HeightInTiles*MetresPerReferenceTile;
        public float Variation { get; internal set; }
        public bool BearsFruit { get; internal set; }
        public bool FruitReady { get; internal set; }
        public bool IsStump { get; internal set; }
    }

    /// <summary>Procedural standing trees have stable geographic addresses. Only harvest dates enter a save.</summary>
    public static partial class FlatPhysicalTrees
    {
        public const int SlotsPerTile = 9;
        public const float CartRoadHalfWidthInTiles = .019f;
        const double Tau = 2 * Math.PI;
        static readonly ConditionalWeakTable<WorldData, State> Worlds = new ConditionalWeakTable<WorldData, State>();
        static readonly FlatTreeInstance[] Empty = Array.Empty<FlatTreeInstance>();
        static readonly double[] BearingSin = new double[8], BearingCos = new double[8];
        const int StandBatchSize = 1024;
        static readonly ParallelOptions Workers = FlatWorkerPolicy.Options(default);
        static FlatPhysicalTrees()
        {
            for (int i=0;i<8;i++)
            {
                BearingSin[i]=Math.Sin(i*Tau/8);
                BearingCos[i]=Math.Cos(i*Tau/8);
            }
        }
        struct Dates { public double Regrow, Fruit; }
        sealed class Stand
        {
            public int Tile, RoadArms;
            public Structure Structure;
            public WaterKind Water;
            public float Canopy;
            public TreeSpecies Species;
            public VegetationCover Cover;
            public FlatTreeInstance[] Trees;
        }
        sealed class State
        {
            public HashSet<int> Collected;
            public readonly Dictionary<int,List<FarmPlot>> Fields=new();
            public readonly Dictionary<int, Dates> Dates = new Dictionary<int, Dates>();
            public readonly Dictionary<int, List<FlatTreeFootprint>> Towns = new Dictionary<int, List<FlatTreeFootprint>>();
            public readonly Dictionary<int, Stand> Stands = new Dictionary<int, Stand>();
            public readonly Queue<int> Oldest = new Queue<int>();
            public readonly List<FlatTreeInstance> Search = new List<FlatTreeInstance>();
            public readonly List<Stand> Visited = new List<Stand>(), Missing = new List<Stand>();
            public int Revision, Terrain = int.MinValue;
            public uint Seed;
            public FlatTerrainFacts Facts;
            public FlatGeographicSurface Survey;
            public State(WorldData w) { Seed = FMath.Seed(w.Seed); }
            public void ClearStands() { Stands.Clear(); Oldest.Clear(); }
        }

        static State Of(WorldData w) => Worlds.GetValue(w, world => new State(world));
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static bool Valid(double lon, double lat) => Finite(lon) && Finite(lat) && Math.Abs(lat) <= Math.PI * .5;
        static double Wrap(double x) => x - Math.Floor((x + Math.PI) / Tau) * Tau;
        static double CosDistance(double lon, double lat, double otherLon, double otherLat) =>
            Math.Sin(lat)*Math.Sin(otherLat) + Math.Cos(lat)*Math.Cos(otherLat)*Math.Cos(lon-otherLon);
        public static int Revision(WorldData w) => w != null && Worlds.TryGetValue(w, out var state) ? state.Revision : 0;

        public static void RoadBuilt(WorldData world)
        {
            if (world != null && Worlds.TryGetValue(world,out var state))
                lock (state) state.Revision++;
        }

        // Include every tile intersecting a spherical cap, with each longitude visited at most once.
        static void VisitTiles(WorldData w, double lon, double lat, double radius, Action<int> visit)
        {
            double tileAngle = Tau / w.Width, padded = Math.Min(Math.PI, radius + tileAngle * .72);
            int lo = Math.Max(0,(int)Math.Floor((lat - padded + Math.PI*.5)/tileAngle));
            int hi = Math.Min(w.Height-1,(int)Math.Floor((lat + padded + Math.PI*.5)/tileAngle));
            int cx = (int)Math.Floor((Wrap(lon) + Math.PI)/tileAngle);
            double cap = Math.Cos(padded), sin = Math.Sin(lat), cos = Math.Cos(lat);
            for (int y = lo; y <= hi; y++)
            {
                double row = (y + .5)*tileAngle - Math.PI*.5, den = cos*Math.Cos(row);
                double limit = den > 1e-14 ? (cap - sin*Math.Sin(row))/den : -1;
                if (limit > 1) continue;
                int half = limit <= -1 ? w.Width : (int)Math.Ceiling(Math.Acos(limit)/tileAngle) + 1;
                int count = Math.Min(w.Width, 2*half+1), x = FMath.Wrap(cx-half, w.Width);
                for (int j = 0; j < count; j++) { visit(y*w.Width+x); if (++x == w.Width) x=0; }
            }
        }

        public static void SetTownFootprints(WorldData w, FlatTreeFootprint[] footprints)
        {
            if (w == null) return;
            var state = Of(w);
            lock (state)
            {
                state.Towns.Clear();
                if (footprints != null)
                    foreach (var f in footprints)
                    {
                        if (!Valid(f.Longitude, f.Latitude) || !Finite(f.Radius) || f.Radius <= 0) continue;
                        VisitTiles(w, f.Longitude, f.Latitude, f.Radius + .18*Tau/w.Width, tile => {
                            if (!state.Towns.TryGetValue(tile,out var list)) state.Towns[tile] = list = new List<FlatTreeFootprint>();
                            list.Add(f);
                        });
                    }
                state.ClearStands();
                state.Revision++;
            }
        }

        public static bool TryGet(WorldData w, int tile, int slot, out FlatTreeInstance tree)
        {
            tree = default;
            if (w?.Facts == null || (uint)tile >= (uint)w.Count || (uint)slot >= SlotsPerTile) return false;
            var state = Of(w);
            lock (state)
            {
                FlatHarvestResources.TryGetExisting(w, out var stock);
                CheckTerrain(w,state);
                var stand = StandAt(w,state,stock,tile);
                if(stand.Trees==null)stand.Trees=MakeStand(w,state,stand);
                var trees=stand.Trees;
                foreach (var t in trees)
                    if (t.Slot == slot) { tree = t; return Resolve(w, state, stock, trees, ref tree); }
                return false;
            }
        }

        public static void CollectNear(WorldData w, double lon, double lat, double radius, List<FlatTreeInstance> output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            output.Clear();
            if (w?.Facts == null || !Valid(lon,lat) || !Finite(radius) || radius < 0) return;
            var state = Of(w);
            lock (state) Collect(w, state, lon, lat, Math.Min(Math.PI,radius), output);
        }

        static void Collect(WorldData w, State state, double lon, double lat, double radius, List<FlatTreeInstance> output)
        {
            double cap=Math.Cos(radius), sin=Math.Sin(lat), cos=Math.Cos(lat);
            FlatHarvestResources.TryGetExisting(w,out var stock);
            CheckTerrain(w,state);
            var visited=state.Visited;
            var missing=state.Missing;
            void FinishBatch()
            {
                // The caller retains the world tree lock. Workers read terrain and footprints,
                // write only their own stand and join before any harvest state is resolved.
                if(missing.Count>=64 && Workers.MaxDegreeOfParallelism>1)
                    Parallel.For(0,missing.Count,Workers,i => {
                        var stand=missing[i];
                        stand.Trees=MakeStand(w,state,stand);
                    });
                else foreach(var stand in missing)stand.Trees=MakeStand(w,state,stand);
                // Preserve geographic row/slot order, including nearest-tree ties.
                foreach(var stand in visited)
                    foreach(var source in stand.Trees)
                    {
                        var tree=source;
                        double distance=sin*Math.Sin(tree.Latitude)+cos*Math.Cos(tree.Latitude)*Math.Cos(lon-tree.Longitude);
                        if(distance+1e-15>=cap && Resolve(w,state,stock,stand.Trees,ref tree))output.Add(tree);
                    }
                visited.Clear();
                missing.Clear();
            }
            try
            {
                VisitTiles(w,lon,lat,radius,tile => {
                    var stand=StandAt(w,state,stock,tile);
                    if(stand.Trees==Empty)return;
                    visited.Add(stand);
                    if(stand.Trees==null)missing.Add(stand);
                    if(visited.Count==StandBatchSize)FinishBatch();
                });
                FinishBatch();
            }
            finally
            {
                visited.Clear();
                missing.Clear();
            }
        }

        public static bool TryFindNear(WorldData w, double longitude, double latitude, double maxRadiusRadians,
            bool fruitOnly, out FlatTreeInstance tree)
        {
            tree = default;
            if (w?.Facts == null || !Valid(longitude,latitude) || !Finite(maxRadiusRadians) || maxRadiusRadians < 0) return false;
            var state = Of(w);
            lock (state)
            {
                state.Search.Clear();
                Collect(w, state, longitude, latitude, Math.Min(Math.PI,maxRadiusRadians), state.Search);
                double best = -2;
                foreach (var t in state.Search)
                {
                    if (t.IsStump || (fruitOnly && !t.FruitReady)) continue;
                    double closeness = CosDistance(longitude, latitude, t.Longitude, t.Latitude);
                    if (closeness > best) { best = closeness; tree = t; }
                }
                return best > -2;
            }
        }

        static void CheckTerrain(WorldData w, State s)
        {
            var f=w.Facts;
            if (!ReferenceEquals(s.Facts,f) || !ReferenceEquals(s.Survey,w.GeographicSurface) || s.Terrain != w.EffectiveTerrainRevision)
            {
                s.ClearStands(); s.Facts=f; s.Survey=w.GeographicSurface; s.Terrain=w.EffectiveTerrainRevision;
            }
        }

        static Stand StandAt(WorldData w,State s,FlatHarvestState stock,int tile)
        {
            var f=w.Facts;
            float canopy = stock != null && stock.MaxWood[tile] != 0 ? stock.BaseCanopy[tile] : f.Canopy[tile];
            var structure=w.Buildings[tile];
            int roadArms=structure==Structure.Road ? ConnectedRoadArms(w,tile) : 0;
            if (s.Stands.TryGetValue(tile,out var stand) && stand.Structure == w.Buildings[tile] && stand.Water == w.Water[tile] &&
                stand.RoadArms == roadArms && stand.Canopy == canopy && stand.Species == f.Trees[tile] && stand.Cover == f.Vegetation[tile]) return stand;
            if (stand == null)
            {
                if (s.Oldest.Count >= 8192) s.Stands.Remove(s.Oldest.Dequeue());
                s.Oldest.Enqueue(tile);
            }
            stand = new Stand { Tile=tile, Structure=structure, RoadArms=roadArms, Water=w.Water[tile], Canopy=canopy, Species=f.Trees[tile], Cover=f.Vegetation[tile] };
            if ((structure!=Structure.None && structure!=Structure.Road) || FlatTerrainAnalysis.AreaWater(stand.Water) || stand.Canopy < .18f ||
                stand.Cover == VegetationCover.Bare || stand.Cover == VegetationCover.Ice) stand.Trees=Empty;
            s.Stands[tile]=stand;
            return stand;
        }

        static int ConnectedRoadArms(WorldData w,int tile)
        {
            int arms=0;
            for (int dir=0;dir<4;dir++)
            {
                var next=w.Buildings[w.SphereNeighbor(tile,dir)];
                if (next==Structure.Road || next==Structure.Bridge) arms |= 1<<dir;
            }
            // An unconnected road uses the map's north/south alignment.
            return arms==0 ? 12 : arms;
        }

        // Where a road turns inside a tile, TownMapRoad bends it from this fraction of a tile
        // before the tile centre to the same fraction after it (a quadratic through the centre).
        public const double CornerTrim = .48;

        static bool RoadCoversTrunk(int arms,double east,double north,float treeHeight,double cosLatitude)
        {
            // Trees may overhang a cart road, but their trunk bases must clear its travelled strip.
            double clearance=CartRoadHalfWidthInTiles + .11*treeHeight;
            if (east*east+north*north<=clearance*clearance) return true;
            if (Math.Abs(north)<=clearance && (arms & (east<0 ? 1 : 2))!=0 ||
                Math.Abs(east)<=clearance && (arms & (north<0 ? 4 : 8))!=0) return true;
            int eastWest=arms&3, northSouth=arms&12;
            if (eastWest==0 || eastWest==3 || northSouth==0 || northSouth==12) return false;
            // A turn: also clear the bend the road is actually drawn along. Staircase steps are one
            // tile long, so the trim is measured along the east-west leg (narrower away from the equator).
            double trim=CornerTrim*Math.Min(1,cosLatitude);
            double ax=eastWest==1 ? -trim : trim, by=northSouth==4 ? -trim : trim;
            double px=ax, py=0;
            for (int k=1;k<=12;k++)
            {
                double t=k/12.0, s=1-t;
                double qx=ax*s*s, qy=by*t*t; // control point at the tile centre
                if (SegmentDistance(east,north,px,py,qx,qy)<=clearance) return true;
                px=qx; py=qy;
            }
            return false;
        }

        static double SegmentDistance(double x,double y,double ax,double ay,double bx,double by)
        {
            double dx=bx-ax, dy=by-ay, length=dx*dx+dy*dy;
            double t=length>0 ? Math.Max(0,Math.Min(1,((x-ax)*dx+(y-ay)*dy)/length)) : 0;
            double ex=x-(ax+t*dx), ey=y-(ay+t*dy);
            return Math.Sqrt(ex*ex+ey*ey);
        }

        // Ground-cover roots use the same measured road width, river curves,
        // surveyed banks and settlement clearings as the standing timber.
        internal static bool AllowsGrass(WorldData w,int tile,double x,double y,double lon,double lat)
        {
            float riverDistance=float.PositiveInfinity;
            return AllowsGrass(w,tile,x,y,lon,lat,ref riverDistance);
        }

        const float GrassMargin = .006f;

        internal static bool GrassAboveShore(WorldData w,double x,double y,double lon,double lat) =>
            InlandBounds(w,x,y,x,y,GrassMargin) || DryCrown(w,lon,lat,GrassMargin);

        // The ground-cover pass may already have sampled the static shore.
        // Only reuse the river distance within the same water stage.
        internal static bool AllowsGrass(WorldData w,int tile,double x,double y,double lon,double lat,ref float riverDistance,
            bool? aboveShore=null)
        {
            const float margin = GrassMargin;
            var structure = w.Buildings[tile];
            if ((structure != Structure.None && structure != Structure.Road) || FlatTerrainAnalysis.AreaWater(w.Water[tile])) return false;
            double fx = x - (tile % w.Width), fy = y - (tile / w.Width);
            if (structure == Structure.Road && RoadCoversTrunk(ConnectedRoadArms(w,tile),(fx - .5)*Math.Cos(lat),fy - .5,.04f,Math.Cos(lat))) return false;
            var rivers = w.Facts.RiverCurves;
            if (rivers == null || rivers.SegmentCount == 0 || rivers.TileSegmentCount(tile) > 0)
            {
                if(float.IsPositiveInfinity(riverDistance))
                    riverDistance=FlatWaterGeometry.RiverDistance(w,tile,(float)fx,(float)fy);
                if(riverDistance<=margin)return false;
            }
            if (!(aboveShore ?? GrassAboveShore(w,x,y,lon,lat))) return false;
            if (Worlds.TryGetValue(w,out var state)) lock (state)
            {
                if (InsideTown(state,tile,lon,lat,margin*Tau/w.Width)) return false;
            }
            return true;
        }

        /// <summary>
        /// Whether a close-up fill-in tree (drawn only, never harvested or saved) may stand here: the
        /// same road strip, river curves, surveyed coast and settlement clearings as the standing timber.
        /// Height and crown radius are in tiles.
        /// </summary>
        public static bool AllowsUnderstorey(WorldData w,double lon,double lat,float height,float radius)
        {
            if (w?.Facts == null || !Valid(lon,lat)) return false;
            double x = (Wrap(lon)/Tau + .5)*w.Width, y = (lat/Math.PI + .5)*w.Height;
            int col = Math.Min(w.Width-1,Math.Max(0,(int)Math.Floor(x))), row = (int)Math.Floor(y);
            if (row < 0 || row >= w.Height) return false;
            int tile = row*w.Width + col;
            var structure = w.Buildings[tile];
            if ((structure != Structure.None && structure != Structure.Road) || FlatTerrainAnalysis.AreaWater(w.Water[tile])) return false;
            double fx = x - col, fy = y - row, cos = Math.Cos(lat);
            if (structure == Structure.Road && RoadCoversTrunk(ConnectedRoadArms(w,tile),(fx - .5)*cos,fy - .5,height,cos)) return false;
            var rivers = w.Facts.RiverCurves;
            if ((rivers == null || rivers.SegmentCount == 0 || rivers.TileSegmentCount(tile) > 0) &&
                FlatWaterGeometry.RiverDistance(w,tile,(float)fx,(float)fy) <= radius + .008f) return false;
            if (!InlandBounds(w,x,y,x,y,radius + .008) && !DryCrown(w,lon,lat,radius)) return false;
            if (Worlds.TryGetValue(w,out var state)) lock (state)
            {
                if (InsideTown(state,tile,lon,lat,radius*Tau/w.Width)) return false;
            }
            return true;
        }

        static bool InsideTown(State state,int tile,double lon,double lat,double margin,double crownMetres=0)
        {
            if (state.Towns.TryGetValue(tile,out var towns)) foreach (var town in towns)
            {
                double pad=town.RadiansPerMetre>0 && crownMetres>0 ? crownMetres*town.RadiansPerMetre : margin;
                if (CosDistance(lon,lat,town.Longitude,town.Latitude) >= Math.Cos(Math.Min(Math.PI,town.Radius+pad))) return true;
            }
            return false;
        }

        static FlatTreeInstance[] MakeStand(WorldData w,State state,Stand stand)
        {
            int tile=stand.Tile, col=tile%w.Width, row=tile/w.Width;
            double angle = Tau / w.Width;
            double latitude = ((row+.5)/w.Height-.5)*Math.PI;
            float density = FMath.Clamp((stand.Canopy-.15f)*1.38f,0,1) * (float)Math.Max(.035,Math.Cos(latitude));
            switch (stand.Cover)
            {
                case VegetationCover.Grassland: case VegetationCover.AlpineMeadow: case VegetationCover.Tundra: density *= .22f; break;
                case VegetationCover.DrySteppe: density *= .13f; break;
                case VegetationCover.Savanna: density *= .65f; break;
                case VegetationCover.Shrubland: density *= .79f; break;
            }
            // A stand is its climate's dominant tree mixed with that tree's usual companion, and
            // forest edges and clearings carry scrub.
            var companion=FlatEcology.Companion(stand.Species,w.Climates[tile]);
            bool forest=stand.Cover>=VegetationCover.SeasonalForest&&stand.Cover<=VegetationCover.TropicalRainforest;
            double maxReach=Math.Max(Reach(stand.Species),Math.Max(Reach(companion),forest?Reach(TreeSpecies.Shrub):0));
            bool inland=InlandBounds(w,col,row,col+1,row+1,maxReach);
            var rivers=w.Facts.RiverCurves;
            bool checkRiver=rivers==null || rivers.SegmentCount==0 || rivers.TileSegmentCount(tile)>0;
            List<FlatTreeInstance> result = null;
            for (int slot = 0; slot < SlotsPerTile; slot++)
            {
                uint id = FMath.Hash(state.Seed ^ unchecked((uint)tile * 0x9e3779b9u + (uint)slot * 0x6a09e667u));
                double x = col + (slot%3 + .14 + .72*FMath.Unit(id^0x19a3u))/3;
                double y = row + (slot/3 + .14 + .72*FMath.Unit(id^0x6c37u))/3;
                double lon=(x/w.Width-.5)*Tau,lat=(y/w.Height-.5)*Math.PI;
                // Groves and clearings: a broad and a fine octave, continuous across tiles,
                // stretched so the same mean density gathers into patches instead of an even scatter.
                float grove=FMath.Clamp(.5f+(.65f*FlatEcology.TreePatch(w,lon,lat,2.6f,state.Seed^0x3b1f5e2du)+
                    .35f*FlatEcology.TreePatch(w,lon,lat,.8f,state.Seed^0x91c47a3bu)-.5f)*3.2f,0,1);
                if (FMath.Unit(id ^ 0x7719u) >= density*2*grove) continue;
                var species=stand.Species;
                if(FlatEcology.TreePatch(w,lon,lat,1.3f,state.Seed^0x5e83d10fu)>.62f)species=companion; // about a quarter of the stand
                if(forest&&grove<.3f&&FMath.Unit(id^0x2d4bu)<.6f)species=TreeSpecies.Shrub;
                Shape(species,out float baseHeight,out float crownRatio);
                float variation=FMath.Unit(id^0xbf67u), stature=.86f+.27f*FMath.Unit(id^0xe729u);
                float height=baseHeight*stature, radius=height*crownRatio;
                if(stand.RoadArms!=0 && RoadCoversTrunk(stand.RoadArms,(x-col-.5)*Math.Cos(lat),y-row-.5,height,Math.Cos(lat)))continue;
                if(checkRiver && FlatWaterGeometry.RiverDistance(w,tile,(float)(x-col),(float)(y-row))<=radius+.008f)continue;
                if(!inland && !InlandBounds(w,x,y,x,y,radius+.008) && !DryCrown(w,lon,lat,radius))continue;
                if (InsideTown(state,tile,lon,lat,radius*angle,radius*FlatTreeInstance.MetresPerReferenceTile)) continue;
                float fruit=FMath.Unit(id^0xe77bu);
                bool bearing=species==TreeSpecies.Palm || species==TreeSpecies.Tropical ||
                    (species==TreeSpecies.Broadleaf && fruit<.68f) || (species==TreeSpecies.Shrub && fruit<.58f) ||
                    (species==TreeSpecies.Acacia && fruit<.35f);
                if(result==null)result=new List<FlatTreeInstance>();
                result.Add(new FlatTreeInstance{ Tile=tile,Slot=slot,Species=species,Longitude=lon,Latitude=lat,
                    HeightInTiles=height,RadiusInTiles=radius,Variation=variation,BearsFruit=bearing });
            }
            return result==null ? Empty : result.ToArray();
        }

        static void Shape(TreeSpecies species,out float baseHeight,out float crownRatio)
        {
            baseHeight=species==TreeSpecies.Shrub?.064f:species==TreeSpecies.Tropical?.205f:
                species==TreeSpecies.Pine?.186f:species==TreeSpecies.Acacia?.136f:.163f;
            // Covers the widest mesh variant, outlying leaf clusters and wind movement.
            crownRatio=species==TreeSpecies.Acacia||species==TreeSpecies.Shrub?.73f:
                species==TreeSpecies.Pine?.39f:species==TreeSpecies.Birch?.48f:.64f;
        }
        static double Reach(TreeSpecies species)
        {
            Shape(species,out float baseHeight,out float crownRatio);
            return baseHeight*(.86f+.27f)*crownRatio+.008;
        }

        // A 2:1 map has equal latitude and longitude tile angles. Bound the whole
        // spherical crown, including float map-coordinate rounding at the largest map size.
        static bool InlandBounds(WorldData w,double x0,double y0,double x1,double y1,double reach)
        {
            double marginY=reach+.001;
            y0-=marginY; y1+=marginY;
            double latitude=Math.Max(Math.Abs(y0/w.Height-.5),Math.Abs(y1/w.Height-.5))*Math.PI;
            if(latitude>=Math.PI*.5)return false;
            double marginX=reach/Math.Cos(latitude)+.001;
            if(marginX>4)return false; // Near a pole the exact eight samples are cheaper.
            x0-=marginX; x1+=marginX;
            int col0=(int)Math.Floor(x0-.5),col1=(int)Math.Floor(x1-.5)+1;
            int row0=Math.Max(0,(int)Math.Floor(y0-.5)),row1=Math.Min(w.Height-1,(int)Math.Floor(y1-.5)+1);
            // Minmod interpolation is bounded by the enclosing four cell centres.
            // Procedural shore detail can add at most .045 cells.
            var atlas=w.GeographicSurface;
            for(int row=row0;row<=row1;row++)
                for(int col=col0;col<=col1;col++)
                    if(w.Facts.ShoreDistance[w.Index(col,row)]>=-.10f)return false;
            return atlas==null || atlas.DrySurveyBounds(w,x0,y0,x1,y1);
        }

        static bool DryCrown(WorldData w,double lon,double lat,float radius)
        {
            var point = new FlatSeaPoint(lon*180/Math.PI,lat*180/Math.PI);
            if (!FlatGeographicSurface.IsGroundAt(w,point)) return false;
            // On surveyed coasts the true bank may lie wholly inside a coarse land cell.
            double step = (radius+.008)*Tau/w.Width, sn=Math.Sin(step), cs=Math.Cos(step), sl=Math.Sin(lat), cl=Math.Cos(lat);
            for (int i=0;i<8;i++)
            {
                double targetLat=Math.Asin(Math.Max(-1,Math.Min(1,sl*cs+cl*sn*BearingCos[i])));
                double targetLon=Wrap(lon+Math.Atan2(BearingSin[i]*sn*cl,cs-sl*Math.Sin(targetLat)));
                if (!FlatGeographicSurface.IsGroundAt(w,new FlatSeaPoint(targetLon*180/Math.PI,targetLat*180/Math.PI))) return false;
            }
            return true;
        }

        static bool Resolve(WorldData w,State s,FlatHarvestState stock,FlatTreeInstance[] stand,ref FlatTreeInstance tree)
        {
            int key=tree.Tile*SlotsPerTile+tree.Slot;
            if(InField(s,tree,key))return false;
            s.Dates.TryGetValue(key,out var dates);
            tree.IsStump=dates.Regrow>w.Day;
            if (!tree.IsStump && stock!=null && stock.MaxWood[tree.Tile]>0)
            {
                // Tile-wide forestry can remove other stems. Explicit cuts already account for
                // their share of the depleted stock and must not remove a second standing tree.
                int maxLive=(int)Math.Ceiling((double)stand.Length*stock.StandingWood[tree.Tile]/stock.MaxWood[tree.Tile]);
                if (maxLive<stand.Length)
                {
                    int rank=0;
                    foreach (var peer in stand)
                    {
                        if(peer.Slot==tree.Slot)break;
                        if(!s.Dates.TryGetValue(peer.Tile*SlotsPerTile+peer.Slot,out var cut)||cut.Regrow<=w.Day)rank++;
                    }
                    if(rank>=maxLive)return false;
                }
            }
            if (tree.IsStump || !tree.BearsFruit || dates.Fruit>w.Day) return true;
            int month=(int)(Math.Floor(w.Day/30)%12+12)%12, harvestMonth=(month+(tree.Latitude<0?6:0))%12;
            bool warmFruit=tree.Species==TreeSpecies.Tropical||tree.Species==TreeSpecies.Palm;
            tree.FruitReady=w.Temperature[tree.Tile*12+month]>(warmFruit?8:1) &&
                (warmFruit || (harvestMonth>=6 && harvestMonth<=10));
            return true;
        }

        public static bool TryCut(WorldData w,int tile,int slot,out int wood)
        {
            wood=0;
            if(w?.Facts==null)return false;
            var state=Of(w);
            lock(state)
            {
                if(!TryGet(w,tile,slot,out var tree)||tree.IsStump)return false;
                int request=Math.Max(3,(int)Math.Round(tree.HeightInTiles*(tree.Species==TreeSpecies.Palm?95:146)));
                wood=FlatHarvestResources.TakeStandingWood(w,tile,request);
                if(wood<=0)return false;
                int key=tile*SlotsPerTile+slot;
                double regrow=w.Day+(tree.Species==TreeSpecies.Shrub?160:420)+Math.Round(tree.Variation*230);
                state.Dates[key]=new Dates{Regrow=regrow,Fruit=regrow+42};
                state.Revision++;
                return true;
            }
        }

        public static bool TryGatherFruit(WorldData w,int tile,int slot,out int fruit)
        {
            fruit=0;
            if(w?.Facts==null)return false;
            var state=Of(w);
            lock(state)
            {
                if(!TryGet(w,tile,slot,out var tree)||!tree.FruitReady)return false;
                fruit=2+(int)Math.Round(tree.Variation*(tree.Species==TreeSpecies.Tropical?9:6));
                int key=tile*SlotsPerTile+slot;
                state.Dates.TryGetValue(key,out var dates);
                dates.Fruit=w.Day+(tree.Species==TreeSpecies.Palm||tree.Species==TreeSpecies.Tropical?65:150)+Math.Round(tree.Variation*35);
                state.Dates[key]=dates;state.Revision++;
                return true;
            }
        }

        public static bool HasChanges(WorldData w)
        {
            if(w==null||!Worlds.TryGetValue(w,out var s))return false;
            lock(s)foreach(var d in s.Dates.Values)if(d.Regrow>w.Day||d.Fruit>w.Day)return true;
            return false;
        }

        public static void Write(BinaryWriter writer,WorldData w)
        {
            if(writer==null||w==null)throw new ArgumentNullException();
            if(!Worlds.TryGetValue(w,out var s)){writer.Write(0);return;}
            lock(s)
            {
                var keys=new List<int>();
                foreach(var pair in s.Dates)if(pair.Value.Regrow>w.Day||pair.Value.Fruit>w.Day)keys.Add(pair.Key);
                keys.Sort();writer.Write(keys.Count);
                foreach(int key in keys){writer.Write(key);writer.Write(s.Dates[key].Regrow);writer.Write(s.Dates[key].Fruit);}
            }
        }

        public static void Read(BinaryReader reader,WorldData w)
        {
            if(reader==null||w==null)throw new ArgumentNullException();
            int count=reader.ReadInt32();
            if(count<0||count>(long)w.Count*SlotsPerTile||
                (reader.BaseStream.CanSeek&&(reader.BaseStream.Length-reader.BaseStream.Position)/20<count))
                throw new InvalidDataException("Invalid individual tree harvest count.");
            var records=new Dictionary<int,Dates>();
            for(int i=0;i<count;i++)
            {
                int key=reader.ReadInt32();double regrow=reader.ReadDouble(),fruit=reader.ReadDouble();
                if((uint)key>=(uint)(w.Count*SlotsPerTile)||!Finite(regrow)||!Finite(fruit)||regrow<0||fruit<0||records.ContainsKey(key))
                    throw new InvalidDataException("Invalid individual tree harvest record.");
                records.Add(key,new Dates{Regrow=regrow,Fruit=fruit});
            }
            var s=Of(w);
            lock(s){s.Dates.Clear();foreach(var pair in records)s.Dates.Add(pair.Key,pair.Value);s.Revision++;}
        }

        public static void Copy(WorldData source,WorldData destination)
        {
            if(source==null||destination==null||ReferenceEquals(source,destination))return;
            if(source.Width!=destination.Width||source.Height!=destination.Height||source.Seed!=destination.Seed)
                throw new ArgumentException("A forest can only be copied into the same geographic world.");
            if(!Worlds.TryGetValue(source,out var s))
            {
                if(Worlds.TryGetValue(destination,out var empty))lock(empty){empty.Dates.Clear();empty.Collected=null;empty.Revision++;}
                return;
            }
            Dictionary<int,Dates> copy;
            HashSet<int> rock;
            lock(s){copy=new Dictionary<int,Dates>(s.Dates);rock=s.Collected==null?null:new HashSet<int>(s.Collected);}
            var target=Of(destination);
            lock(target){target.Collected=rock;target.Dates.Clear();foreach(var pair in copy)target.Dates.Add(pair.Key,pair.Value);target.Revision++;}
        }
    }
}
