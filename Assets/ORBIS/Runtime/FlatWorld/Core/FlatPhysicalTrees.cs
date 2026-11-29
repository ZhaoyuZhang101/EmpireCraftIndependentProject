using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;

namespace Orbis.Flat
{
    public readonly struct FlatTreeFootprint
    {
        public readonly double Longitude, Latitude, Radius;
        public FlatTreeFootprint(double longitude, double latitude, double radius)
        { Longitude = longitude; Latitude = latitude; Radius = radius; }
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
        public float Variation { get; internal set; }
        public bool BearsFruit { get; internal set; }
        public bool FruitReady { get; internal set; }
        public bool IsStump { get; internal set; }
    }

    /// <summary>Procedural standing trees have stable geographic addresses. Only harvest dates enter a save.</summary>
    public static class FlatPhysicalTrees
    {
        public const int SlotsPerTile = 9;
        const double Tau = 2 * Math.PI;
        static readonly ConditionalWeakTable<WorldData, State> Worlds = new ConditionalWeakTable<WorldData, State>();
        static readonly FlatTreeInstance[] Empty = Array.Empty<FlatTreeInstance>();
        struct Dates { public double Regrow, Fruit; }
        sealed class Stand
        {
            public Structure Structure;
            public WaterKind Water;
            public float Canopy;
            public TreeSpecies Species;
            public VegetationCover Cover;
            public FlatTreeInstance[] Trees;
        }
        sealed class State
        {
            public readonly Dictionary<int, Dates> Dates = new Dictionary<int, Dates>();
            public readonly Dictionary<int, List<FlatTreeFootprint>> Towns = new Dictionary<int, List<FlatTreeFootprint>>();
            public readonly Dictionary<int, Stand> Stands = new Dictionary<int, Stand>();
            public readonly Queue<int> Oldest = new Queue<int>();
            public readonly List<FlatTreeInstance> Search = new List<FlatTreeInstance>();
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
                var trees = StandAt(w, state, stock, tile);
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
            double cap = Math.Cos(radius);
            FlatHarvestResources.TryGetExisting(w, out var stock);
            VisitTiles(w, lon, lat, radius, tile => {
                var trees = StandAt(w, state, stock, tile);
                foreach (var source in trees)
                {
                    var tree = source;
                    if (CosDistance(lon, lat, tree.Longitude, tree.Latitude) + 1e-15 >= cap &&
                        Resolve(w, state, stock, trees, ref tree)) output.Add(tree);
                }
            });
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

        static FlatTreeInstance[] StandAt(WorldData w, State s, FlatHarvestState stock, int tile)
        {
            var f = w.Facts;
            if (!ReferenceEquals(s.Facts,f) || !ReferenceEquals(s.Survey,w.GeographicSurface) || s.Terrain != w.EffectiveTerrainRevision)
            {
                s.ClearStands(); s.Facts=f; s.Survey=w.GeographicSurface; s.Terrain=w.EffectiveTerrainRevision;
            }
            float canopy = stock != null && stock.MaxWood[tile] != 0 ? stock.BaseCanopy[tile] : f.Canopy[tile];
            if (s.Stands.TryGetValue(tile,out var stand) && stand.Structure == w.Buildings[tile] && stand.Water == w.Water[tile] &&
                stand.Canopy == canopy && stand.Species == f.Trees[tile] && stand.Cover == f.Vegetation[tile]) return stand.Trees;
            if (stand == null)
            {
                if (s.Oldest.Count >= 8192) s.Stands.Remove(s.Oldest.Dequeue());
                s.Oldest.Enqueue(tile);
            }
            stand = new Stand { Structure=w.Buildings[tile], Water=w.Water[tile], Canopy=canopy, Species=f.Trees[tile], Cover=f.Vegetation[tile] };
            stand.Trees = MakeStand(w, s, tile, stand);
            s.Stands[tile] = stand;
            return stand.Trees;
        }

        static FlatTreeInstance[] MakeStand(WorldData w, State state, int tile, Stand stand)
        {
            if (stand.Structure != Structure.None || FlatTerrainAnalysis.AreaWater(stand.Water) || stand.Canopy < .18f ||
                stand.Cover == VegetationCover.Bare || stand.Cover == VegetationCover.Ice) return Empty;
            double angle = Tau / w.Width;
            double latitude = ((tile/w.Width+.5)/w.Height-.5)*Math.PI;
            float density = FMath.Clamp((stand.Canopy-.15f)*1.38f,0,1) * (float)Math.Max(.035,Math.Cos(latitude));
            switch (stand.Cover)
            {
                case VegetationCover.Grassland: case VegetationCover.AlpineMeadow: case VegetationCover.Tundra: density *= .22f; break;
                case VegetationCover.DrySteppe: density *= .13f; break;
                case VegetationCover.Savanna: density *= .65f; break;
                case VegetationCover.Shrubland: density *= .79f; break;
            }
            List<FlatTreeInstance> result = null;
            state.Towns.TryGetValue(tile,out var towns);
            for (int slot = 0; slot < SlotsPerTile; slot++)
            {
                uint id = FMath.Hash(state.Seed ^ unchecked((uint)tile * 0x9e3779b9u + (uint)slot * 0x6a09e667u));
                if (FMath.Unit(id ^ 0x7719u) >= density) continue;
                double x = tile%w.Width + (slot%3 + .14 + .72*FMath.Unit(id^0x19a3u))/3;
                double y = tile/w.Width + (slot/3 + .14 + .72*FMath.Unit(id^0x6c37u))/3;
                float variation=FMath.Unit(id^0xbf67u), stature=.86f+.27f*FMath.Unit(id^0xe729u);
                float height=(stand.Species==TreeSpecies.Shrub?.064f:stand.Species==TreeSpecies.Tropical?.205f:
                    stand.Species==TreeSpecies.Pine?.186f:stand.Species==TreeSpecies.Acacia?.136f:.163f)*stature;
                // Covers the widest mesh variant, outlying leaf clusters and wind movement.
                float radius=height*(stand.Species==TreeSpecies.Acacia||stand.Species==TreeSpecies.Shrub?.73f:
                    stand.Species==TreeSpecies.Pine?.39f:stand.Species==TreeSpecies.Birch?.48f:.64f);
                double lon=(x/w.Width-.5)*Tau,lat=(y/w.Height-.5)*Math.PI;
                if (!DryCrown(w, tile, x, y, lon, lat, radius)) continue;
                bool occupied=false;
                if (towns!=null) foreach (var town in towns)
                    if (CosDistance(lon,lat,town.Longitude,town.Latitude) >= Math.Cos(Math.Min(Math.PI,town.Radius+radius*angle)))
                    { occupied=true; break; }
                if (occupied) continue;
                float fruit=FMath.Unit(id^0xe77bu);
                bool bearing=stand.Species==TreeSpecies.Palm || stand.Species==TreeSpecies.Tropical ||
                    (stand.Species==TreeSpecies.Broadleaf && fruit<.68f) || (stand.Species==TreeSpecies.Shrub && fruit<.58f) ||
                    (stand.Species==TreeSpecies.Acacia && fruit<.35f);
                if(result==null)result=new List<FlatTreeInstance>();
                result.Add(new FlatTreeInstance{ Tile=tile,Slot=slot,Species=stand.Species,Longitude=lon,Latitude=lat,
                    HeightInTiles=height,RadiusInTiles=radius,Variation=variation,BearsFruit=bearing });
            }
            return result==null ? Empty : result.ToArray();
        }

        static bool DryCrown(WorldData w,int tile,double x,double y,double lon,double lat,float radius)
        {
            var point = new FlatSeaPoint(lon*180/Math.PI,lat*180/Math.PI);
            if (!FlatGeographicSurface.IsGroundAt(w,point)) return false;
            if (FlatWaterGeometry.RiverDistance(w,tile,(float)(x-tile%w.Width),(float)(y-tile/w.Width)) <= radius+.008f) return false;
            // On surveyed coasts the true bank may lie wholly inside a coarse land cell.
            double step = (radius+.008)*Tau/w.Width, sn=Math.Sin(step), cs=Math.Cos(step), sl=Math.Sin(lat), cl=Math.Cos(lat);
            for (int i=0;i<8;i++)
            {
                double bearing=i*Tau/8, targetLat=Math.Asin(Math.Max(-1,Math.Min(1,sl*cs+cl*sn*Math.Cos(bearing))));
                double targetLon=Wrap(lon+Math.Atan2(Math.Sin(bearing)*sn*cl,cs-sl*Math.Sin(targetLat)));
                if (!FlatGeographicSurface.IsGroundAt(w,new FlatSeaPoint(targetLon*180/Math.PI,targetLat*180/Math.PI))) return false;
            }
            return true;
        }

        static bool Resolve(WorldData w,State s,FlatHarvestState stock,FlatTreeInstance[] stand,ref FlatTreeInstance tree)
        {
            int key=tree.Tile*SlotsPerTile+tree.Slot;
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
                if(Worlds.TryGetValue(destination,out var empty))lock(empty){empty.Dates.Clear();empty.Revision++;}
                return;
            }
            Dictionary<int,Dates> copy;
            lock(s)copy=new Dictionary<int,Dates>(s.Dates);
            var target=Of(destination);
            lock(target){target.Dates.Clear();foreach(var pair in copy)target.Dates.Add(pair.Key,pair.Value);target.Revision++;}
        }
    }
}
