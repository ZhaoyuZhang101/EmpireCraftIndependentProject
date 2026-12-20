using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    // All locations are geographic radians. The berth and fishing ground are joined
    // by a surveyed water segment. Minerals use only the dry working position.
    public readonly struct GatheringSite
    {
        public readonly int Tile, WaterTile;
        public readonly double Longitude, Latitude, BerthLongitude, BerthLatitude, WaterLongitude, WaterLatitude;
        public readonly bool NearSeat;
        internal GatheringSite(int tile, double lon, double lat, bool near, int water = -1,
            double berthLon = 0, double berthLat = 0, double waterLon = 0, double waterLat = 0)
        {
            Tile = tile; Longitude = lon; Latitude = lat; NearSeat = near; WaterTile = water;
            BerthLongitude = berthLon; BerthLatitude = berthLat; WaterLongitude = waterLon; WaterLatitude = waterLat;
        }
    }

    public enum BoatPhase { Docked, Outbound, Fishing, Returning }

    public readonly struct FishingBoatView
    {
        public readonly double Longitude, Latitude;
        public readonly int Cargo;
        public readonly BoatPhase Phase;
        internal FishingBoatView(double lon, double lat, int cargo, BoatPhase phase)
        { Longitude = lon; Latitude = lat; Cargo = cargo; Phase = phase; }
    }

    public static partial class CityGatheringSites
    {
        const double Tau = 2 * Math.PI;
        sealed class Survey
        {
            public readonly GatheringSite?[] Sites = new GatheringSite?[4];
            public int Terrain, Territory = -1, GroundRevision;
            public FlatTerrainFacts Facts;
            public FlatGeographicSurface Surface;
            public bool LocalCrew;
            public readonly List<int> TerritoryTiles = new List<int>();
        }
        static readonly ConditionalWeakTable<City, Survey> Surveys = new ConditionalWeakTable<City, Survey>();
        static readonly double[] MineralRadii = { 18.7, 23.5, 28.3, 34.5, 40.4 };
        public static void SetLocalCrew(City city, bool active)
        {
            if (city != null) Surveys.GetOrCreateValue(city).LocalCrew = active;
        }

        // Read a complete survey, including negative results, without starting
        // prospecting. A painted district must not choose a mine or a harbour
        // before the economic survey has checked its terrain and routes.
        public static bool TryGetSurvey(City city,out GatheringSite? fishing,out GatheringSite? stone,
            out GatheringSite? gold,out GatheringSite? iron)
        {
            fishing=stone=gold=iron=null;
            var map=city?.World?.Map;
            if(map==null || !city.Alive || !Surveys.TryGetValue(city,out var s) || s.GroundRevision==0 ||
                s.Terrain!=map.EffectiveTerrainRevision || s.Facts!=map.Facts || s.Surface!=map.GeographicSurface)
                return false;
            if(s.Territory!=city.World.TerritoryRevision)
            {
                if(s.TerritoryTiles.Count!=city.Tiles.Count)return false;
                for(int i=0;i<city.Tiles.Count;i++)if(s.TerritoryTiles[i]!=city.Tiles[i])return false;
            }
            fishing=s.Sites[0];stone=s.Sites[1];gold=s.Sites[2];iron=s.Sites[3];
            return true;
        }

        public static bool TryFind(City city, GatheringKind kind, out GatheringSite site)
        {
            site = default;
            if (city?.World == null || !city.Alive || (uint)kind >= 4 || (uint)city.Tile >= city.World.Map.Count) return false;
            var map = city.World.Map;
            var s = Surveys.GetOrCreateValue(city);
            bool changed = false;
            if (s.Territory != city.World.TerritoryRevision)
            {
                s.Territory = city.World.TerritoryRevision;
                changed = s.TerritoryTiles.Count != city.Tiles.Count;
                for (int i = 0; !changed && i < city.Tiles.Count; i++) changed = s.TerritoryTiles[i] != city.Tiles[i];
                if (changed) { s.TerritoryTiles.Clear(); s.TerritoryTiles.AddRange(city.Tiles); }
            }
            if (changed || s.Terrain != map.EffectiveTerrainRevision ||
                s.Facts != map.Facts || s.Surface != map.GeographicSurface)
            {
                Array.Clear(s.Sites, 0, s.Sites.Length);
                s.Terrain = map.EffectiveTerrainRevision; s.Territory = city.World.TerritoryRevision;
                s.Facts = map.Facts; s.Surface = map.GeographicSurface;
                s.GroundRevision++;
                SurveyCity(city, s);
            }
            var found = s.Sites[(int)kind];
            if (!found.HasValue) return false;
            site = found.Value;
            return true;
        }

        static void SurveyCity(City city, Survey s)
        {
            var w = city.World;
            var map = w.Map;
            if (w.TileCity[city.Tile] != city.Id || city.Tiles.Count == 0) return;
            bool rockNearby = false;
            for (int y = -1; y <= 1 && !rockNearby; y++)
            for (int x = -1; x <= 1 && !rockNearby; x++)
            {
                int n = map.Index(city.Tile % map.Width + x,city.Tile / map.Width + y);
                if (n < 0 || w.TileCity[n] != city.Id) continue;
                var terrain = Land.KindOf(map,n); rockNearby = terrain.Rocks || terrain.Mountains;
            }
            bool coastInTerritory=false, rockInTerritory=rockNearby;
            foreach (int t in city.Tiles)
            {
                if (!coastInTerritory) coastInTerritory=MayTouchWater(map,t);
                if (!rockInTerritory) { var k=Land.KindOf(map,t); rockInTerritory=k.Rocks || k.Mountains; }
                if (coastInTerritory && rockInTerritory) break;
            }
            if (!coastInTerritory && !rockInTerritory) return;
            bool iron = CityAnswers.OrePresent(city, GatheringKind.Iron), gold = CityAnswers.OrePresent(city, GatheringKind.Gold);
            // Prefer the producing province while keeping the first reachable
            // alternative. An existing boat keeps its berth across a reload.
            int fishing=coastInTerritory ? ProvincialEconomy.PreferredProvince(city,LivelihoodSystem.Fish) : 0;
            int quarry=rockInTerritory ? ProvincialEconomy.PreferredProvince(city,LivelihoodSystem.Mine) : 0;
            FishingFleet fleet=null;
            if(coastInTerritory && FlatHarvestResources.TryGetExisting(map,out var resources))
                resources.FishingFleets.TryGetValue(city.Id,out fleet);
            bool lookingForDock=fishing>0 || fleet!=null;
            // Walk owned, passable land: an enclave or a deposit on an unbridged
            // island does not create an invisible transport link to the warehouse.
            var queue = new Queue<int>();
            var visited = new HashSet<int> { city.Tile };
            queue.Enqueue(city.Tile);
            while (queue.Count > 0)
            {
                int tile = queue.Dequeue();
                bool near = tile == city.Tile;
                var terrain = Land.KindOf(map, tile);
                bool rocks = terrain.Rocks || terrain.Mountains;
                int province=map.NaturalProvinces?.ProvinceAt(tile) ?? 0;
                bool coast = (!s.Sites[0].HasValue || lookingForDock && (fleet!=null || province==fishing)) && MayTouchWater(map,tile);
                bool localQuarry=quarry>0 && province==quarry;
                bool minerals = rocks && (localQuarry || !s.Sites[1].HasValue || gold && !s.Sites[2].HasValue || iron && !s.Sites[3].HasValue);
                // The seat's work radius can reach an owned rocky neighbour.
                if ((near && rockNearby || coast || minerals) && SettlementGround.TryFooting(map, tile, false, out var origin))
                {
                    if (coast && FindDock(city, origin, near, out var dock))
                    {
                        bool preferred=fleet!=null ? dock.Tile==fleet.DockTile && dock.WaterTile==fleet.WaterTile :
                            fishing>0 && map.NaturalProvinces.ProvinceAt(dock.Tile)==fishing;
                        if(!s.Sites[0].HasValue || preferred)s.Sites[0]=dock;
                        if(preferred)lookingForDock=false;
                    }
                    if (near && rockNearby || minerals)
                    {
                        for (int k = 1; k <= 3; k++)
                        {
                            if (s.Sites[k].HasValue && (!localQuarry || map.NaturalProvinces.ProvinceAt(s.Sites[k].Value.Tile)==quarry)
                                || k == 2 && !gold || k == 3 && !iron) continue;
                            if (FindRock(city, origin, near, k, out var rock) && (!s.Sites[k].HasValue ||
                                map.NaturalProvinces.ProvinceAt(rock.Tile)==quarry)) s.Sites[k] = rock;
                        }
                    }
                }
                bool allMinerals=!rockInTerritory || s.Sites[1].HasValue && (!gold || s.Sites[2].HasValue) && (!iron || s.Sites[3].HasValue);
                if ((!coastInTerritory || s.Sites[0].HasValue) && allMinerals &&
                    (!lookingForDock && (quarry==0 || map.NaturalProvinces.ProvinceAt(s.Sites[1].Value.Tile)==quarry)
                        || visited.Count>96 && fleet==null)) break;
                for (int d = 0; d < 4; d++)
                {
                    int next = map.SphereNeighbor(tile, d);
                    if (w.TileCity[next] == city.Id && !visited.Contains(next) && SettlementGround.RoadTile(map, next) &&
                        SettlementGround.RoadEdge(map, tile, next)) { visited.Add(next); queue.Enqueue(next); }
                }
            }
        }

        static bool MayTouchWater(WorldData map, int tile)
        {
            if (map.GeographicSurface != null && Math.Abs(map.Facts?.ShoreDistance[tile] ?? 0) < 2) return true;
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                int n = map.Index(tile % map.Width + x, tile / map.Width + y);
                if (n >= 0 && FlatTerrainAnalysis.AreaWater(map.Water[n])) return true;
            }
            return false;
        }

        static void Offset(SettlementGround.Footing f, double east, double north, out double lon, out double lat)
        {
            east *= f.Scale; north *= f.Scale;
            double d = Math.Sqrt(east * east + north * north);
            if (d == 0) { lon = f.Longitude; lat = f.Latitude; return; }
            double s = Math.Sin(d) / d, c = Math.Cos(d), cos = Math.Cos(f.Latitude), sin = Math.Sin(f.Latitude);
            lon = f.Longitude + Math.Atan2(east * s, cos * c - sin * north * s);
            lon -= Tau * Math.Floor((lon + Math.PI) / Tau);
            lat = Math.Asin(Math.Max(-1, Math.Min(1, sin * c + cos * north * s)));
        }

        static int TileAt(WorldData map, double lon, double lat, out double x, out double y)
        {
            x = (lon / Tau + .5) * map.Width;
            x -= Math.Floor(x / map.Width) * map.Width;
            y = Math.Max(0, Math.Min(map.Height - .0000001, (lat / Math.PI + .5) * map.Height));
            return map.Index((int)x, (int)y);
        }

        static bool FindRock(City city, SettlementGround.Footing origin, bool near, int kind, out GatheringSite site)
        {
            var map = city.World.Map;
            foreach (double radius in MineralRadii)
            for (int i = 0; i < 16; i++)
            {
                double a = (i + kind * 5 + .3) * Tau / 16;
                Offset(origin, Math.Cos(a) * radius, Math.Sin(a) * radius, out double lon, out double lat);
                int tile = TileAt(map, lon, lat, out double x, out double y);
                if (city.World.TileCity[tile] != city.Id) continue;
                var rock = Land.KindOf(map, tile);
                if (!(rock.Rocks || rock.Mountains) || !SettlementGround.DryWorkPoint(map, tile, x, y)) continue;
                if (!TryGround(city,out var ground) || !Route(city,tile,ground.Door,new Point(lon,lat),out _,out _)) continue;
                site = new GatheringSite(tile, lon, lat, near); return true;
            }
            site = default; return false;
        }

        static bool OpenWater(WorldData map, double lon, double lat, out int tile)
        {
            tile = TileAt(map, lon, lat, out _, out _);
            var kind = FlatGeographicSurface.WaterAt(map, new FlatSeaPoint(lon * 180 / Math.PI, lat * 180 / Math.PI));
            return FlatTerrainAnalysis.AreaWater(kind) && (map.Facts?.GroundedIceMeters[tile] ?? 0) < .12f;
        }

        static bool FindDock(City city, SettlementGround.Footing origin, bool near, out GatheringSite site)
        {
            var map = city.World.Map;
            int originTile=TileAt(map,origin.Longitude,origin.Latitude,out _,out _);
            double heading=0;
            bool found=false;
            for(int dy=-1;dy<=1 && !found;dy++)
            for(int dx=-1;dx<=1 && !found;dx++)
            {
                int t=map.Index(originTile%map.Width+dx,originTile/map.Width+dy);
                if(t<0 || !FlatTerrainAnalysis.AreaWater(map.Water[t]))continue;
                heading=Math.Atan2(dy,dx*Math.Cos(origin.Latitude)); found=true;
            }
            double limit=Math.Max(42,Math.Min(210,1.4*Tau/(map.Width*origin.Scale)));
            for (int dir=0;dir<24;dir++)
            {
                int fan=(dir+1)/2 * (dir%2==0 ? -1 : 1);
                double angle=heading+fan*Tau/24, dx=Math.Cos(angle), dy=Math.Sin(angle);
                for(double step=12;step<=limit+6;step+=6)
                {
                    Offset(origin,dx*step,dy*step,out double bx,out double by);
                    if(!OpenWater(map,bx,by,out _))continue;
                    double low=step-6, high=step;
                    for(int n=0;n<5;n++)
                    {
                        double mid=(low+high)*.5;
                        Offset(origin,dx*mid,dy*mid,out var x,out var y);
                        if(OpenWater(map,x,y,out _)) high=mid; else low=mid;
                    }
                    double berth=high+.75;
                    Offset(origin,dx*berth,dy*berth,out bx,out by);
                    Offset(origin,dx*(berth+6),dy*(berth+6),out double fx,out double fy);
                    if(!WetReach(map,bx,by,fx,fy,out int water))break;
                    for(double gap=.8;gap<=7;gap+=.8)
                    {
                        double bank=low-gap;
                        Offset(origin,dx*bank,dy*bank,out double lon,out double lat);
                        int tile=TileAt(map,lon,lat,out double x,out double y);
                        if(!OwnsBank(city,tile) || !SettlementGround.DryWorkPoint(map,tile,x,y))continue;
                        bool reachable=true;
                        for(double v=0;v<bank;v+=2.5)
                        {
                            Offset(origin,dx*v,dy*v,out var px,out var py);
                            int t=TileAt(map,px,py,out var gx,out var gy);
                            if(!OwnsBank(city,t) || !SettlementGround.DryWorkPoint(map,t,gx,gy)){reachable=false;break;}
                        }
                        if(!reachable)break;
                        site=new GatheringSite(tile,lon,lat,near && bank<=42,water,bx,by,fx,fy);
                        return true;
                    }
                    break;
                }
            }
            site = default; return false;
        }

        static bool OwnsBank(City city,int tile)
        {
            var w=city.World;
            if(w.TileCity[tile]==city.Id)return true;
            // The continuous DEM shore can cross the middle of the neighbour
            // labelled 'sea'. Its dry apron adjoins the owner's coast and is unclaimable.
            if(w.TileCity[tile]>=0 || !FlatTerrainAnalysis.AreaWater(w.Map.Water[tile]))return false;
            for(int i=0;i<4;i++)if(w.TileCity[w.Map.SphereNeighbor(tile,i)]==city.Id)return true;
            return false;
        }

        static double ShortLongitude(double delta) => delta - Tau * Math.Floor((delta + Math.PI) / Tau);
        static double InterpolateLongitude(double from, double to, double fraction) => ShortLongitude(from + ShortLongitude(to-from)*fraction);
        static bool WetReach(WorldData map, double bx, double by, double fx, double fy, out int tile)
        {
            tile = -1;
            for (int n = 0; n <= 12; n++)
                if (!OpenWater(map,InterpolateLongitude(bx,fx,n/12d),by+(fy-by)*n/12d,out tile)) return false;
            return true;
        }

        public static TownCargo TakeMinerals(City city, GatheringKind kind, GatheringSite source, int requested, int month = -1)
        {
            if (requested <= 0 || kind == GatheringKind.Fish || city?.Population < 1 ||
                !TryFind(city,kind,out var actual) || source.Tile != actual.Tile || source.Longitude != actual.Longitude ||
                source.Latitude != actual.Latitude) return default;
            var map = city.World.Map;
            int tile = TileAt(map,actual.Longitude,actual.Latitude,out double x,out double y);
            if (!(Land.KindOf(map,tile).Rocks || Land.KindOf(map,tile).Mountains) || !SettlementGround.DryWorkPoint(map,tile,x,y)) return default;
            var shift = ShiftFor(city,tile,month);
            int capacity = MiningCapacity(city,kind);
            int Take(ref int taken) { int amount = Math.Clamp(capacity - taken, 0, requested); taken += amount; return amount; }
            return kind switch {
                GatheringKind.Stone => new TownCargo { Stone = Take(ref shift.Stone) },
                GatheringKind.Gold => new TownCargo { Gold = Take(ref shift.Gold) },
                GatheringKind.Iron => new TownCargo { Iron = Take(ref shift.Iron) },
                _ => default
            };
        }

        static int MiningCapacity(City city,GatheringKind kind) =>
            Math.Clamp((int)(city.Population/400)+1,1,6) * (kind==GatheringKind.Gold?2:kind==GatheringKind.Iron?3:5);

        public static bool CanMine(City city,GatheringKind kind,GatheringSite site,int month = -1)
        {
            if (city?.World==null || city.Population<1 || kind==GatheringKind.Fish) return false;
            if (month<0) month=city.World.Month;
            if (!FlatHarvestResources.TryGetExisting(city.World.Map,out var state) ||
                !state.GatheringShifts.TryGetValue(site.Tile,out var row) || row.Month!=month) return true;
            int taken=kind==GatheringKind.Gold?row.Gold:kind==GatheringKind.Iron?row.Iron:row.Stone;
            return taken<MiningCapacity(city,kind);
        }

        static GatheringShift ShiftFor(City city, int tile, int month = -1)
        {
            if (month<0) month=city.World.Month;
            var shifts = FlatHarvestResources.Of(city.World.Map).GatheringShifts;
            if (!shifts.TryGetValue(tile,out var shift) || shift.Month != month)
                shifts[tile] = shift = new GatheringShift { Month = month };
            return shift;
        }

    }
}
