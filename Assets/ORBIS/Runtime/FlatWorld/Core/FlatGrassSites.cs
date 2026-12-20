using System;
using System.Collections.Generic;

namespace Orbis.Flat
{
    public readonly struct FlatGrassSite
    {
        public readonly int Tile;
        public readonly double Longitude, Latitude;
        public readonly float Variation, LodRank;
        public readonly int Bands;
        public readonly bool Sedge, Bank;

        internal FlatGrassSite(int tile, double longitude, double latitude, float variation, float lodRank, int bands, bool sedge, bool bank=false)
        {
            Tile = tile;
            Longitude = longitude;
            Latitude = latitude;
            Variation = variation;
            LodRank = lodRank;
            Bands = bands;
            Sedge = sedge;
            Bank = bank;
        }
    }

    public static class FlatGrassSites
    {
        const double Tau = 2 * Math.PI;
        // The traditional regional ruler spans about 59 m per tile. Denser
        // street projections use nested layers without moving these roots.
        public const int BandsPerTile = 40;
        public const int MaxBands = BandsPerTile * 128;
        public const int MaxLocalSites = 12288;

        // Jittered geographic bands have fewer sites near the poles. The camera only
        // selects a cap from this fixed population; it never seeds or reorients it.
        public static void Collect(WorldData world, double longitude, double latitude, double radius, List<FlatGrassSite> sites, float maxLodRank = 1)
        {
            sites.Clear();
            CollectBand(world, longitude, latitude, radius, sites, maxLodRank, BandsPerTile, int.MaxValue);
        }

        // A wide screen can see several tiles while only a few percent of the coarse
        // roots are admitted. Expand that cap without enabling any finer layer.
        public static double LocalRadiusInTiles(int finestBands, float maxLodRank)
        {
            double density = finestBands == BandsPerTile ? Math.Sqrt(Math.Max(.25, maxLodRank)) : 1;
            return Math.Min(8, 140.0 / (Math.Max(BandsPerTile, finestBands) * density));
        }

        // One per active camera. Only terrain/land-use eligibility is cached.
        // The full geographical address is compared on every hit, so colliding
        // hash slots can only cost a resurvey and cannot move or hide a tuft.
        public sealed class RootSurvey
        {
            internal struct Entry
            {
                internal int Row,Column;
                internal ushort Spacing;
                internal byte Kind; // 1 excluded, 2 grass, 3 sedge, 4 lower bank, 5 upper bank
            }
            internal readonly Entry[] Cells=new Entry[32768];

            // A moving camera usually asks for a subset of the previous
            // coarse rows. Store only columns admitted by their stable rank.
            // Water levels, draw order and visibility still belong to the
            // complete survey. Overflow or a wider window just costs a rescan.
            internal sealed class Approach
            {
                internal struct Row
                {
                    internal int Latitude,First,Count,Start,End;
                    internal float Rank;
                }
                internal struct Column
                {
                    internal ushort Offset,Channel;
                }
                struct Channel
                {
                    internal FlatRiverSample Mapped;
                    internal bool? AboveShore;
                }
                readonly Row[] rows=new Row[512];
                internal readonly Column[] Columns=new Column[16384];
                Channel[] channels;
                int stored,water;

                internal void Reset()
                {
                    stored=water=0;
                    Array.Clear(rows,0,rows.Length);
                }

                internal void Start(int row,int first,int count,float rank)
                {
                    rows[row%rows.Length]=new Row{Latitude=row,First=first,Count=count,Rank=rank,Start=stored};
                }

                internal int Add(int offset)
                {
                    if(stored>=Columns.Length || offset>ushort.MaxValue)return -1;
                    Columns[stored]=new Column{Offset=(ushort)offset};
                    return stored++;
                }

                internal void Finish(int row)
                {
                    ref var span=ref rows[row%rows.Length];
                    if(stored==Columns.Length || span.Count>ushort.MaxValue)span=default;
                    else span.End=stored;
                }

                internal bool Covers(int row,int first,int count,int columns,float rank,out Row span)
                {
                    span=rows[row%rows.Length];
                    return span.Latitude==row && span.Rank>=rank && span.Count>=count &&
                        FMath.Wrap(first-span.First,columns)<=span.Count-count;
                }

                // Cache the mean river geometry and the land-only shore test,
                // never the waterline from an earlier calendar tick.
                internal void PrimeChannel(int index,WorldData world,int tile,double x,double y,double lon,double lat,bool native)
                {
                    if(index<0)return;
                    channels??=new Channel[2048];
                    if(water==channels.Length)return;
                    // Match FlatWaterGeometry.RiverDistance, including its
                    // conversion to float before adding the tile coordinates.
                    float px=tile%world.Width+(float)(x-Math.Floor(x)), py=tile/world.Width+(float)(y-Math.Floor(y));
                    channels[water]=new Channel
                    {
                        Mapped=world.Facts.RiverCurves.SampleMap(px,py),
                        AboveShore=native && !FlatTerrainAnalysis.AreaWater(world.Water[tile])
                            ? FlatPhysicalTrees.GrassAboveShore(world,x,y,lon,lat) : (bool?)null
                    };
                    Columns[index].Channel=(ushort)++water;
                }

                internal void AtDay(int index,WorldData world,int tile,double x,double y,ref float distance,ref bool? aboveShore)
                {
                    int saved=Columns[index].Channel;
                    if(saved==0)return;
                    ref var channel=ref channels[saved-1];
                    float px=tile%world.Width+(float)(x-Math.Floor(x)), py=tile/world.Width+(float)(y-Math.Floor(y));
                    distance=world.Facts.RiverCurves.MapDistanceAtDay(channel.Mapped,px,py,world.Day);
                    aboveShore=channel.AboveShore;
                }
            }
            internal Approach Warm;
            FlatRiverCurves curves;
            FlatTerrainFacts facts;
            FlatGeographicSurface ground;
            string seed;
            // Only a street renderer with a registered parcel/road overlay can
            // plant on the dry part of a mixed water or settlement cell.
            public bool StreetBanks { get; set; }
            bool sampledBanks;
            double bankSeason;
            WorldData world;
            int land,terrain,forest;
            internal int Hits;
            internal void Begin(WorldData next)
            {
                Hits=0;
                int version=FlatPhysicalTrees.Revision(next);
                var rivers=next.Facts?.RiverCurves;
                double stage=StreetBanks && rivers?.Seasons!=null ? Math.Floor(next.Day*2) : 0;
                bool sameTerrain=world==next && terrain==next.EffectiveTerrainRevision && land==next.TileRevision &&
                    facts==next.Facts && ground==next.GeographicSurface && curves==rivers && seed==next.Seed;
                if(sameTerrain && forest==version &&
                    sampledBanks==StreetBanks && bankSeason==stage)return;
                if(!sameTerrain)Warm?.Reset();
                curves=rivers;
                facts=next.Facts;
                ground=next.GeographicSurface;
                seed=next.Seed;
                sampledBanks=StreetBanks;
                bankSeason=stage;
                world=next; land=next.TileRevision; terrain=next.EffectiveTerrainRevision; forest=version;
                Array.Clear(Cells,0,Cells.Length);
            }
        }

        // Nested geographic layers add detail only in the visible cap. A layer never moves its roots
        // when another layer fades in. These samples have no harvest slots, objects or save records.
        public static void CollectLocal(WorldData world, double longitude, double latitude, double radius,
            List<FlatGrassSite> sites, int finestBands, float maxLodRank) =>
            CollectLocal(world,longitude,latitude,radius,sites,finestBands,maxLodRank,null);

        public static void CollectLocal(WorldData world, double longitude, double latitude, double radius,
            List<FlatGrassSite> sites, int finestBands, float maxLodRank,RootSurvey survey)
        {
            sites.Clear();
            if (world?.Facts == null || !(radius > 0)) return;
            survey?.Begin(world);
            finestBands = Math.Min(MaxBands, Math.Max(BandsPerTile, finestBands));
            double tileAngle = Tau / world.Width;
            // Even a bad camera inverse cannot request a planet's worth of metre-scale decoration.
            radius = Math.Min(radius, tileAngle * LocalRadiusInTiles(finestBands, maxLodRank));
            for (int bands = BandsPerTile; bands <= finestBands; bands *= 2)
            {
                CollectBand(world, longitude, latitude, radius, sites, bands == finestBands ? maxLodRank : 1,
                    bands, MaxLocalSites,survey);
                if (sites.Count >= MaxLocalSites) break;
            }
        }

        // Seed a disjoint set of latitude bands before the main street survey.
        // Preserve their scan order so colliding terrain addresses behave just
        // like the final pass. Only that pass publishes roots or sets draw order.
        public static void PrimeRows(WorldData world,double longitude,double latitude,double radius,
            float maxLodRank,RootSurvey survey,int slice,int slices) =>
            PrimeRows(world,longitude,latitude,radius,maxLodRank,survey,slice,slices,BandsPerTile);

        public static void PrimeRows(WorldData world,double longitude,double latitude,double radius,
            float maxLodRank,RootSurvey survey,int slice,int slices,int finestBands)
        {
            if(world?.Facts==null || survey==null || slice<0 || slice>=slices)return;
            survey.Begin(world);
            survey.Warm??=new RootSurvey.Approach();
            if(slice==0)survey.Warm.Reset();
            finestBands=Math.Min(MaxBands,Math.Max(BandsPerTile,finestBands));
            radius=Math.Min(radius,Tau/world.Width*LocalRadiusInTiles(finestBands,maxLodRank));
            // At ~658 m/tile the first meadow already spans three nested
            // geographic grids. Prime their masks, preserving the same
            // per-level ranks as the final, strictly ordered CollectLocal.
            for(int level=BandsPerTile;level<=finestBands;level*=2)
                CollectBand(world,longitude,latitude,radius,null,level==finestBands?maxLodRank:1,
                    level,MaxLocalSites,survey,slice,slices);
        }

        static void CollectBand(WorldData world, double longitude, double latitude, double radius,
            List<FlatGrassSite> sites, float maxLodRank, int bandsPerTile, int limit,RootSurvey survey=null,int slice=0,int slices=1)
        {
            if (world?.Facts == null || !(radius > 0 && radius <= Math.PI) ||
                double.IsNaN(longitude) || double.IsInfinity(longitude) || !(Math.Abs(latitude) <= Math.PI * .5)) return;
            double u = longitude / Tau + .5;
            u -= Math.Floor(u);
            int bands = world.Height * bandsPerTile;
            double step = Math.PI / bands;
            int first = Math.Max(0, (int)Math.Floor((latitude - radius + Math.PI * .5) / step));
            int last = Math.Min(bands - 1, (int)Math.Floor((latitude + radius + Math.PI * .5) / step));
            if(slices>1)
            {
                int rows=last-first+1;
                last=first+(int)((long)rows*(slice+1)/slices)-1;
                first+=(int)((long)rows*slice/slices);
            }
            double sin = Math.Sin(latitude), cos = Math.Cos(latitude);
            double innerCap = Math.Cos(Math.Max(0,radius-.55*step))+1e-14;
            double cap = Math.Cos(radius), paddedCap = Math.Cos(Math.Min(Math.PI, radius + step));
            uint seed = FMath.Seed(world.Seed);
            if (bandsPerTile != BandsPerTile) seed ^= FMath.Hash((uint)bandsPerTile ^ 0x7a5193cbu);
            var warm=bandsPerTile==BandsPerTile ? survey?.Warm : null;
            // Only the broadest layer has an optional row index. Finer
            // levels fill the fixed-size terrain memo without storing columns.
            bool prime=sites==null && warm!=null;
            var curves=world.Facts.RiverCurves;
            bool seasonal=prime && curves?.Seasons!=null;
            for (int row = first; row <= last; row++)
            {
                double rowLat = (row + .5) * step - Math.PI * .5;
                double rowCos = Math.Cos(rowLat);
                int columns = Math.Max(1, (int)Math.Round(world.Width * bandsPerTile * rowCos));
                double product=cos*rowCos, baseDot=sin*Math.Sin(rowLat);
                double bound = product > 1e-14 ? (paddedCap - baseDot) / product : -1;
                // A jittered root is at most .42 of a band from its middle
                // latitude. Keep .55 of a band in reserve and one whole column
                // for the unknown longitude within the centre and root cells.
                // Only the fringe, date-line wrap and poles need the exact dot.
                int centre=(int)(u*columns);
                double inner=product>1e-12 ? (innerCap-baseDot)/product : 1;
                int interior=inner>=1 ? -1 : (int)Math.Floor(Math.Acos(Math.Max(-1,inner))*columns/Tau)-1;
                int span = 1 + (int)Math.Ceiling(Math.Acos(Math.Min(1, Math.Max(-1, bound))) * columns / Tau);
                int count = Math.Min(columns, 2 * span + 1);
                int col = FMath.Wrap(centre - span, columns);
                int firstCol=col,start=0,scan=count;
                RootSurvey.Approach.Row cached=default;
                bool reuse=!prime && warm!=null && warm.Covers(row,col,count,columns,maxLodRank,out cached);
                if(prime)
                {
                    // A few spare columns cover the slight drift of the wheel anchor.
                    int pad=Math.Min(3,(columns-count)/2);
                    col=FMath.Wrap(col-pad,columns);
                    start=-pad;
                    scan=count+pad;
                    warm.Start(row,col,count+pad*2,maxLodRank);
                }
                else if(reuse)
                {
                    start=cached.Start;
                    scan=cached.End;
                }
                for (int j=start; j<scan; j++, col=col+1==columns?0:col+1)
                {
                    if(reuse)
                    {
                        col=cached.First+warm.Columns[j].Offset;
                        if(col>=columns)col-=columns;
                        int offset=col-firstCol;
                        if((offset<0?offset+columns:offset)>=count)continue;
                    }
                    uint id = FMath.Hash(seed ^ unchecked((uint)row * 0x85ebca6bu + (uint)col * 0x9e3779b9u));
                    float lodRank = FMath.Unit(id ^ 0x9637u);
                    if (lodRank > maxLodRank) continue;
                    int saved=-1;
                    if(prime)
                    {
                        saved=warm.Add(j-start);
                        if((uint)j>=(uint)count)continue;
                    }
                    double pointU = (col + .08 + .84 * FMath.Unit(id ^ 0x1073u)) / columns;
                    double pointV = (row + .08 + .84 * FMath.Unit(id ^ 0x66a1u)) / bands;
                    double lon = (pointU - .5) * Tau, lat = (pointV - .5) * Math.PI;
                    if (Math.Abs(col-centre)>interior && sin * Math.Sin(lat) + cos * Math.Cos(lat) * Math.Cos(lon - longitude) < cap) continue;
                    double x = pointU * world.Width, y = pointV * world.Height;
                    int tile = (int)y * world.Width + (int)x;
                    float density = Density(world.Facts.Vegetation[tile]);
                    float draw=FMath.Unit(id ^ 0xa3e1u);
                    bool native=draw<density;
                    bool bank=survey?.StreetBanks==true && draw<.72f &&
                        (Math.Abs(world.Facts.ShoreDistance[tile])<1.14f || world.Facts.HalfWidth[tile]>.01f ||
                         world.Facts.RiverCurves?.TileSegmentCount(tile)>0);
                    if(!native && !bank)continue;
                    byte kind;
                    if(survey==null)kind=GroundCover(world,tile,x,y,lon,lat);
                    else
                    {
                        ref var e=ref survey.Cells[id & (uint)(survey.Cells.Length-1)];
                        if(e.Spacing==bandsPerTile && e.Row==row && e.Column==col)
                        {
                            kind=e.Kind;
                            survey.Hits++;
                        }
                        else
                        {
                            // The bank, dry-ground and sedge tests all refer to
                            // this exact root at the same river stage.
                            float riverDistance=float.PositiveInfinity;
                            bool? aboveShore=null;
                            if(seasonal && (world.Facts.HalfWidth[tile]>.01f || curves.TileSegmentCount(tile)>0))
                            {
                                warm.PrimeChannel(saved,world,tile,x,y,lon,lat,native);
                                continue;
                            }
                            if(reuse)warm.AtDay(j,world,tile,x,y,ref riverDistance,ref aboveShore);
                            kind=bank?BankCover(world,tile,x,y,lon,lat,seed,draw,ref riverDistance):(byte)1;
                            if(kind==1 && native)kind=GroundCover(world,tile,x,y,lon,lat,riverDistance,aboveShore);
                            e=new RootSurvey.Entry{Row=row,Column=col,Spacing=(ushort)bandsPerTile,Kind=kind};
                        }
                    }
                    if(kind==1 || sites==null)continue;
                    sites.Add(new FlatGrassSite(tile, lon, lat, FMath.Unit(id ^ 0xb219u), lodRank, bandsPerTile, kind==3 || kind==4, kind>=4));
                    if (sites.Count >= limit) return;
                }
                if(prime)warm.Finish(row);
            }
        }

        // Read the same signed ground field as the map. Coarse area-water
        // cells can contain a strip of real land well above the waterline.
        // The street presenter still tests every root against the actual lot,
        // kerb and bridge footprints. No simulation or harvest mask is changed.
        static byte BankCover(WorldData w,int tile,double x,double y,double lon,double lat,uint seed,float draw,
            ref float riverDistance)
        {
            var facts=w.Facts;
            if(w.Buildings[tile]==Structure.Farm || w.Buildings[tile]==Structure.Bridge ||
                facts.Vegetation[tile]==VegetationCover.Ice || facts.GroundedIceMeters[tile]>0 ||
                w.Biomes[tile]==Biome.Desert)return 1;
            bool river=facts.HalfWidth[tile]>.01f || facts.RiverCurves?.TileSegmentCount(tile)>0;
            float shore=FlatSurfaceSampling.Sample(facts.ShoreDistance,w.Width,w.Height,(float)x,(float)y);
            // ShoreDetail is bounded by .045 tiles. Only evaluate its fine
            // profile when the .019 to .27 tile strip could still reach here.
            if(shore>.027f || (!river && shore<-.316f))return 1;
            float bank=-FlatSurfaceSampling.RefineShore(w,(float)x,(float)y,shore);
            if(bank<.019f)return 1;
            if(river)
            {
                if(float.IsPositiveInfinity(riverDistance))
                    riverDistance=FlatWaterGeometry.RiverDistance(w,tile,(float)(x-Math.Floor(x)),(float)(y-Math.Floor(y)));
                bank=Math.Min(bank,riverDistance);
            }
            if(bank<.019f || bank>.27f)return 1;

            // Vary the moisture line over neighbouring roots. Reed beds give
            // way to smaller grasses before the ordinary inland population.
            uint patch=unchecked((uint)(x*7)*0x9e3779b9u+(uint)(y*7)*0x85ebca6bu);
            bool reeds=bank<=.062f+.087f*FMath.Unit(seed^patch);
            if(!reeds && (bank>.19f+.08f*FMath.Unit(seed^patch^0x720fu) ||
                draw>.25f+.42f*FMath.Unit(seed^patch^0x238fu)))return 1;

            // A dry sliver of a water cell inherits its landward vegetation.
            // A barren or frozen coast has no neighbouring growth to extend.
            if(facts.Vegetation[tile]==VegetationCover.Bare)
            {
                bool adjoining=false;
                for(int n=0;n<4;n++)
                {
                    int adj=w.Neighbor(tile,n);
                    if(adj>=0 && !FlatTerrainAnalysis.AreaWater(w.Water[adj]) && w.Biomes[adj]!=Biome.Desert &&
                        facts.Vegetation[adj]!=VegetationCover.Bare && facts.Vegetation[adj]!=VegetationCover.Ice &&
                        facts.GroundedIceMeters[adj]<=0)
                    {adjoining=true;break;}
                }
                if(!adjoining)return 1;
            }
            if(w.GeographicSurface!=null && !FlatGeographicSurface.IsGroundAt(w,
                new FlatSeaPoint(lon*180/Math.PI,lat*180/Math.PI)))return 1;
            return reeds?(byte)4:(byte)5;
        }

        static byte GroundCover(WorldData world,int tile,double x,double y,double lon,double lat,
            float riverDistance=float.PositiveInfinity,bool? aboveShore=null)
        {
            if (!FlatPhysicalTrees.AllowsGrass(world,tile,x,y,lon,lat,ref riverDistance,aboveShore))return 1;
            if (world.Facts.Vegetation[tile]==VegetationCover.Marsh)return 3;
            var curves=world.Facts.RiverCurves;
            if (world.Facts.HalfWidth[tile]>.01f || (curves!=null && curves.TileSegmentCount(tile)>0))
            {
                if(float.IsPositiveInfinity(riverDistance))
                    riverDistance=FlatWaterGeometry.RiverDistance(world,tile,(float)(x-Math.Floor(x)),(float)(y-Math.Floor(y)));
                if (riverDistance>0 && riverDistance<.055f)return 3;
            }
            return 2;
        }

        static float Density(VegetationCover cover)
        {
            switch (cover)
            {
                case VegetationCover.Grassland: case VegetationCover.Marsh: return .76f;
                case VegetationCover.AlpineMeadow: return .62f;
                case VegetationCover.Savanna: case VegetationCover.Shrubland: return .44f;
                case VegetationCover.DrySteppe: case VegetationCover.Tundra: return .23f;
                case VegetationCover.Bare: case VegetationCover.Ice: return 0;
                default: return .34f;
            }
        }
    }
}
