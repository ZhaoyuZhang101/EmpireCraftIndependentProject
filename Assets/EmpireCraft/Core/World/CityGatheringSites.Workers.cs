using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Orbis.Flat;

namespace EmpireCraft.Core
{
    public enum CityWorkKind : byte { Grain, Fruit, Wood, Hunt, Fish, Stone, Gold, Iron }
    public enum WorkPhase : byte { Outbound, Working, Returning, Packing }

    public struct GatheringWorkerView
    {
        public int Id, Count, SourceTile, Target;
        // Read-only view data. The map and the street camera consume the same trip.
        public double JourneyFraction, WorkFraction;
        public bool Harvesting;
        public CityWorkKind Kind;
        public WorkPhase Phase;
        public double Longitude, Latitude, HomeLongitude, HomeLatitude, SourceLongitude, SourceLatitude;
        public TownCargo Cargo;
    }

    public static partial class CityGatheringSites
    {
        public const double WalkingMetresPerSecond = 1.5;
        public const double HaulingMetresPerSecond = 1.15;
        readonly struct Point
        {
            public readonly double Lon, Lat;
            public Point(double lon,double lat) { Lon=lon; Lat=lat; }
        }
        sealed class WorkGround
        {
            public bool Registered, Tried;
            public int Tile=-1,Terrain;
            public FlatTerrainFacts Facts;
            public float MetreRadians;
            public Point Door, Granary;
            public readonly Point[] Beds = new Point[3];
            public readonly List<(double Distance,int Tile)> Stands = new List<(double,int)>();
        }
        static readonly ConditionalWeakTable<City,WorkGround> Grounds = new ConditionalWeakTable<City,WorkGround>();
        static int CrewId(City city,CityWorkKind kind) => city.Id * 8 + (int)kind;
        public static bool HasParty(City city,CityWorkKind kind) => city?.World != null &&
            FlatHarvestResources.TryGetExisting(city.World.Map,out var stock) &&
            stock.GatheringTrips.TryGetValue(CrewId(city,kind),out var trip) && trip.SourceTile >= 0;

        public static void SetWorkGeometry(City city,double homeLon,double homeLat,double granaryLon,double granaryLat,int bed,double lon,double lat,float metreRadians = 0)
        {
            if (city?.World == null || (uint)bed >= 3) return;
            var g = Grounds.GetOrCreateValue(city);
            g.Tile=city.Tile; g.Terrain=city.World.Map.EffectiveTerrainRevision; g.Facts=city.World.Map.Facts;
            g.Registered=true; g.Tried=true;
            if (metreRadians > 0) g.MetreRadians = metreRadians;
            g.Door=new Point(homeLon,homeLat); g.Granary=new Point(granaryLon,granaryLat); g.Beds[bed]=new Point(lon,lat);
            if (!FlatHarvestResources.TryGetExisting(city.World.Map,out var stores)) return;
            for (int i=0;i<8;i++)
            {
                var kind=(CityWorkKind)i;
                if (kind==CityWorkKind.Fish ||
                    !stores.GatheringTrips.TryGetValue(CrewId(city,kind),out var trip) || trip.SourceTile<0) continue;
                var home=kind==CityWorkKind.Grain?g.Granary:g.Door;
                var target=kind==CityWorkKind.Grain && trip.Target==bed?g.Beds[bed]:new Point(trip.SourceLon,trip.SourceLat);
                if (Math.Abs(home.Lon-trip.HomeLon)+Math.Abs(home.Lat-trip.HomeLat)+Math.Abs(target.Lon-trip.SourceLon)+Math.Abs(target.Lat-trip.SourceLat)<1e-9)continue;
                if (!Route(city,trip.SourceTile,home,target,out var road,out var length))continue;
                trip.HomeLon=home.Lon; trip.HomeLat=home.Lat; trip.SourceLon=target.Lon; trip.SourceLat=target.Lat; trip.Road=road;
                AllowTravel(city,trip,length);
            }
        }

        // Foreground farm beds and the map crews work the same sowing calendar.
        public static GatheringFarm Farm(City city)
        {
            if (city?.World == null) return null;
            var farms = FlatHarvestResources.Of(city.World.Map).GatheringFarms;
            if (!farms.TryGetValue(city.Id,out var f)) farms.Add(city.Id,f = new GatheringFarm());
            return f;
        }

        // Presentation must never create a farm, reseed a bed, or change its
        // date. Return the same site the daily dispatch code will visit.
        public static bool FieldLocation(City city,int bed,out double lon,out double lat)
        {
            lon=lat=0;
            if(city?.World==null || (uint)bed>=3 || !TryGround(city,out var g))return false;
            lon=g.Beds[bed].Lon;lat=g.Beds[bed].Lat;
            return true;
        }

        static bool TryGround(City city,out WorkGround g)
        {
            g = Grounds.GetOrCreateValue(city);
            var map=city.World.Map;
            if (g.Tried && g.Tile==city.Tile && g.Terrain==map.EffectiveTerrainRevision && g.Facts==map.Facts)return g.Registered;
            g.Tile=city.Tile; g.Terrain=map.EffectiveTerrainRevision; g.Facts=map.Facts;
            g.Tried=true; g.Registered=false;
            if (!SettlementGround.TryFooting(map,city.Tile,false,out var foot))return false;
            // The land survey reserves a wide dry buffer. Warehouse doors,
            // fields and walking speeds all use the district's street metres.
            foot = DistrictFootprint.Project(map,foot);
            g.MetreRadians = foot.Scale;
            double hand=OpeningLayoutPlan(city.Id)==1?1:-1;
            // The procedural plot without a view uses the same granary lane and
            // three farm doors. A rendered city's authored street plan registers its exact positions.
            Offset(foot,-5.9*hand-.825,1.07,out var lon,out var lat); g.Door = new Point(lon,lat);
            Offset(foot,5.28*hand,2.4,out lon,out lat); g.Granary = new Point(lon,lat);
            for (int i=0;i<3;i++)
            {
                Offset(foot,-9.25*hand+(i-1)*1.3,8.46,out lon,out lat); g.Beds[i] = new Point(lon,lat);
            }
            g.Registered = true;
            return true;
        }

        public static byte OpeningLayoutPlan(int settlementKey)
        {
            uint key=unchecked((uint)settlementKey*2654435761u);
            return (byte)(1+((key^(key>>16))&1));
        }

        static Point Center(WorldData m,int t) => new Point(((t % m.Width + .5)/m.Width-.5)*Tau,((t/m.Width+.5)/m.Height-.5)*Math.PI);
        static double Distance(WorldData m,Point a,Point b)
        {
            double x=ShortLongitude(b.Lon-a.Lon)*Math.Cos((a.Lat+b.Lat)*.5),y=b.Lat-a.Lat;
            return Math.Sqrt(x*x+y*y)*m.Width/Tau;
        }
        static Point Lerp(Point a,Point b,double t) => new Point(InterpolateLongitude(a.Lon,b.Lon,t),a.Lat+(b.Lat-a.Lat)*t);

        static bool DryLine(City city,Point a,Point b)
        {
            var m=city.World.Map;
            int steps=Math.Max(1,(int)Math.Ceiling(Distance(m,a,b)/.045));
            int last=-1;
            for (int i=0;i<=steps;i++)
            {
                var p=Lerp(a,b,i/(double)steps);
                int t=TileAt(m,p.Lon,p.Lat,out var x,out var y);
                if (city.World.TileCity[t]!=city.Id || !SettlementGround.DryWorkPoint(m,t,x,y) ||
                    last>=0 && last!=t && SettlementGround.RoadGrade(m,last,t)>.45) return false;
                last=t;
            }
            return true;
        }

        // Direct neighboring approaches are checked on the continuous shore.
        // Longer trips follow the owned four-neighbour road graph, including real bridges.
        static bool Route(City city,int target,Point home,Point work,out int[] road,out double distance)
        {
            var m=city.World.Map;
            road=Array.Empty<int>(); distance=Distance(m,home,work);
            if (distance<1.75 && DryLine(city,home,work)) return true;
            var prev=new Dictionary<int,int> { [city.Tile]=-1 };
            var queue=new Queue<int>(); queue.Enqueue(city.Tile);
            while (queue.Count>0 && !prev.ContainsKey(target))
            {
                int a=queue.Dequeue();
                for(int d=0;d<4;d++)
                {
                    int b=m.SphereNeighbor(a,d);
                    if (city.World.TileCity[b]!=city.Id || prev.ContainsKey(b) || !SettlementGround.RoadTile(m,b) || !SettlementGround.RoadEdge(m,a,b)) continue;
                    prev.Add(b,a); queue.Enqueue(b);
                }
            }
            if(!prev.ContainsKey(target))return false;
            var cells=new List<int>();
            for(int t=target;t>=0;t=prev[t])cells.Add(t);
            cells.Reverse();
            if(!DryLine(city,home,Center(m,cells[0])) || !DryLine(city,Center(m,cells[cells.Count-1]),work)) return false;
            road=cells.ToArray(); distance=RouteLength(m,home,work,road); return true;
        }

        static double RouteLength(WorldData map, Point home, Point work, int[] road)
        {
            double length = 0;
            foreach (int tile in road)
            {
                var next = Center(map,tile);
                length += Distance(map,home,next);
                home = next;
            }
            return length + Distance(map,home,work);
        }

        static double RouteMetres(City city,double length)
        {
            var map=city.World.Map;
            double scale=TryGround(city,out var ground) && ground.MetreRadians>0
                ? ground.MetreRadians*map.Width/Tau
                : map.NaturalProvinces!=null ? DistrictFootprint.TilesPerMetre : SettlementGround.MetreInTiles;
            return length/scale;
        }

        // The shift includes loading and rest. Its old twelve-day ceiling
        // cannot limit time spent walking through a large province. The store
        // hands out a load on whole days only, even for fractional work shifts.
        static void AllowTravel(City city,GatheringTrip trip,double length)
        {
            double metres=RouteMetres(city,length);
            const double seconds=FlatSolarClock.SecondsPerDayAtNormalSpeed;
            if(!trip.Fetched)
            {
                trip.WorkDay=Math.Max(trip.WorkDay,trip.Started+metres/(WalkingMetresPerSecond*seconds));
                trip.FetchDay=Math.Max(trip.FetchDay,trip.WorkDay+2);
            }
            trip.ReturnDay=Math.Max(trip.ReturnDay,Math.Ceiling(trip.FetchDay)+metres/(HaulingMetresPerSecond*seconds));
        }

        static Point Along(WorldData m,GatheringTrip t,Point home,Point source,double fraction,double length)
        {
            if (fraction <= 0) return home;
            if (fraction >= 1) return source;
            if (t.Road.Length==0)return Lerp(home,source,fraction);
            double left=length*fraction; var from=home;
            for(int i=0;i<=t.Road.Length;i++)
            {
                var to=i==t.Road.Length?source:Center(m,t.Road[i]); double d=Distance(m,from,to);
                if(d>0 && left<=d)return Lerp(from,to,left/d);
                left-=d; from=to;
            }
            return source;
        }

        public static void CollectWorkers(City city,double empireDay,List<GatheringWorkerView> output)
        {
            output.Clear();
            if (city?.World==null || !city.Alive || !FlatHarvestResources.TryGetExisting(city.World.Map,out var state))return;
            CollectVillageBoats(city,empireDay,output);
            for(int i=0;i<8;i++)
            {
                var kind=(CityWorkKind)i; int id=CrewId(city,kind);
                if (kind==CityWorkKind.Fish)
                {
                    if(!FishingBoatAt(city,empireDay,out var boat) || boat.Phase==BoatPhase.Docked || !TryFind(city,GatheringKind.Fish,out var dock))continue;
                    output.Add(new GatheringWorkerView{ Id=id,Count=1,Kind=kind,Phase=boat.Phase==BoatPhase.Returning?WorkPhase.Returning:boat.Phase==BoatPhase.Fishing?WorkPhase.Working:WorkPhase.Outbound,
                        SourceTile=dock.WaterTile,Target=-1,
                        Longitude=boat.Longitude,Latitude=boat.Latitude,HomeLongitude=dock.BerthLongitude,HomeLatitude=dock.BerthLatitude,
                        SourceLongitude=dock.WaterLongitude,SourceLatitude=dock.WaterLatitude,Cargo=new TownCargo{Fish=boat.Cargo} });
                    continue;
                }
                if(!state.GatheringTrips.TryGetValue(id,out var t)||t.SourceTile<0 || empireDay<t.Started)continue;
                var map = city.World.Map;
                var home = new Point(t.HomeLon,t.HomeLat);
                var source = new Point(t.SourceLon,t.SourceLat);
                double length = RouteLength(map,home,source,t.Road);
                double metres = RouteMetres(city,length);
                // The daily ledger reserves a whole shift, including work and packing.
                // Walk only the measured route. The loaded leg ends on the tick that credits the warehouse.
                double arrive = Math.Min(t.WorkDay,t.Started + metres / (WalkingMetresPerSecond * FlatSolarClock.SecondsPerDayAtNormalSpeed));
                double deliver = Math.Ceiling(t.ReturnDay);
                double depart = Math.Max(Math.Ceiling(t.FetchDay),deliver - metres / (HaulingMetresPerSecond * FlatSolarClock.SecondsPerDayAtNormalSpeed));
                var phase = WorkPhase.Working;
                double fraction=1;
                var p = source;
                if (empireDay < arrive)
                {
                    phase = WorkPhase.Outbound;
                    fraction=Math.Clamp((empireDay-t.Started)/(arrive-t.Started),0,1);
                    p = Along(map,t,home,source,fraction,length);
                }
                else if (t.Fetched)
                {
                    phase = WorkPhase.Packing;
                    if (empireDay >= depart)
                    {
                        phase = WorkPhase.Returning;
                        double remaining = deliver > depart ? (deliver-empireDay)/(deliver-depart) : 0;
                        fraction=Math.Clamp(remaining,0,1);
                        p = Along(map,t,home,source,fraction,length);
                    }
                }
                output.Add(new GatheringWorkerView{Id=id,Count=t.Count,Kind=kind,Phase=phase,Longitude=p.Lon,Latitude=p.Lat,HomeLongitude=t.HomeLon,
                    HomeLatitude=t.HomeLat,SourceLongitude=t.SourceLon,SourceLatitude=t.SourceLat,Cargo=t.Cargo,
                    SourceTile=t.SourceTile, Target=t.Target, JourneyFraction=fraction,
                    WorkFraction=Math.Clamp((empireDay-arrive)/Math.Max(.001,t.FetchDay-arrive),0,1),
                    Harvesting=kind==CityWorkKind.Grain && (t.Fetched ? t.Cargo.Grain>0 :
                        state.GatheringFarms.TryGetValue(city.Id,out var farm) && (uint)t.Target<farm.Sown.Length &&
                        !double.IsNaN(farm.Sown[t.Target]))});
            }
        }

        // Called by the core monthly runner and by the live map between month boundaries.
        // Both use the same persistent departure, pickup and delivery times.
        public static void AdvanceWorld(EmpireWorld world,double empireDay)
        {
            if (world?.Map?.Facts==null || double.IsNaN(empireDay) || double.IsInfinity(empireDay) || empireDay<0)return;
            var state=FlatHarvestResources.Of(world.Map);
            if(state.LastSettledCoreMonth<world.Month)
            {
                if (state.LastSettledCoreMonth>=0)
                    FlatHarvestResources.StepMonthlyEcology(world.Map,world.Month,t=>world.TileCity[t]>=0 && world.Cities[world.TileCity[t]].Population>2500);
                CityLivestock.Settle(world,state);
                state.LastSettledCoreMonth=world.Month;
            }
            double next=state.LastGatherDay<0 ? Math.Floor(empireDay) : Math.Floor(state.LastGatherDay)+1;
            // A month advanced by the engine visits the same workdays as a displayed month.
            for (double day=next; day<=Math.Floor(empireDay); day++)
            {
                foreach(var c in world.Cities)
                {
                    if(!c.Alive || c.Realm?.Alive!=true || c.Tiles.Count==0)continue;
                    bool blocked=OverlandEconomyDirector.IsCityUnderAttack(world,c);
                    AdvanceFishing(c,day,blocked);
                    AdvanceCrews(c,state,day,blocked);
                }
                state.LastGatherDay=day;
            }
            state.LastGatherDay=Math.Max(state.LastGatherDay,empireDay);
        }

        static void AdvanceCrews(City city,FlatHarvestState state,double day,bool blocked)
        {
            bool local=Surveys.GetOrCreateValue(city).LocalCrew;
            int month=(int)(day/EmpireRunner.DaysPerMonth);
            int available=(int)Math.Clamp(city.Population,0,int.MaxValue);
            for(int i=0;i<8;i++)
                if(state.GatheringTrips.TryGetValue(CrewId(city,(CityWorkKind)i),out var busy) && busy.SourceTile>=0)available-=busy.Count;
            for(int i=0;i<8;i++)
            {
                var kind=(CityWorkKind)i;
                if (kind==CityWorkKind.Fish)continue;
                int id=CrewId(city,kind);
                state.GatheringTrips.TryGetValue(id,out var trip);
                if(trip!=null && trip.SourceTile>=0)
                {
                    if(!trip.Fetched && blocked) {available+=trip.Count; trip.SourceTile=-1; continue;}
                    if(kind==CityWorkKind.Hunt && !trip.Fetched && day<trip.ReturnDay) FollowPrey(city,trip);
                    if(day>=trip.FetchDay && !trip.Fetched)
                    {
                        trip.Cargo=Acquire(city,kind,trip);
                        trip.Fetched=true;
                        // A cleared or already harvested tree can be surveyed again once its crew comes home.
                        if ((kind==CityWorkKind.Wood || kind==CityWorkKind.Fruit) && trip.Cargo.IsEmpty) trip.Month=-1;
                    }
                    if(day<trip.ReturnDay)continue;
                    ProvincialEconomy.Receive(city,trip.SourceTile,trip.Cargo);
                    available+=trip.Count; trip.Cargo=default; trip.SourceTile=-1; trip.Road=Array.Empty<int>();
                }
                bool repeats = kind==CityWorkKind.Grain || kind>=CityWorkKind.Stone;
                if (blocked || available<1 || trip?.Month==month && (!repeats || trip.ReturnDay<=0 || day<trip.ReturnDay+1))continue;
                if(kind==CityWorkKind.Hunt && (city.Id+month)%6!=0) continue;
                trip ??=new GatheringTrip();
                state.GatheringTrips[id]=trip; trip.Month=month; trip.ReturnDay=kind==CityWorkKind.Grain ? day+3 : 0;
                if (!TryGround(city,out var g) || !SelectSource(city,kind,g,day,out int tile,out int target,out var p)) continue;
                var home=kind==CityWorkKind.Grain?g.Granary:g.Door;
                if(local && (kind==CityWorkKind.Grain || IsNearLocalCrew(city,p)))
                {
                    // The close simulation can release the next dispatch in this month.
                    trip.Month=-1;
                    continue;
                }
                if(!Route(city,tile,home,p,out var road,out double length))continue;
                trip.Started=day; trip.WorkDay=day+Math.Clamp(2+length*1.5,2,12); trip.FetchDay=trip.WorkDay+2;
                trip.ReturnDay=trip.FetchDay+(trip.WorkDay-trip.Started);
                trip.HomeLon=home.Lon; trip.HomeLat=home.Lat; trip.SourceLon=p.Lon; trip.SourceLat=p.Lat;
                trip.SourceTile=tile; trip.Target=target; trip.Road=road; trip.Fetched=false; trip.Cargo=default;
                AllowTravel(city,trip,length);
                trip.Count=kind==CityWorkKind.Grain?1:Math.Min(available,Math.Clamp((int)(city.Population/700)+1,1,kind>=CityWorkKind.Stone?6:3));
                available-=trip.Count;
            }
        }

        static bool IsNearLocalCrew(City city,Point point)
        {
            var map=city.World.Map;
            return SettlementGround.TryFooting(map,city.Tile,false,out var f) &&
                Distance(map,new Point(f.Longitude,f.Latitude),point)*Tau/map.Width<=42*DistrictFootprint.Project(map,f).Scale;
        }

        static void FollowPrey(City city,GatheringTrip trip)
        {
            var map=city.World.Map;
            foreach (var animal in map.Wildlife)
                if (animal.Id==trip.Target)
                {
                    int tile=FlatWildlifeSimulation.Tile(map,animal);
                    if (tile<0 || city.World.TileCity[tile]!=city.Id) return;
                    var pos=new Point((animal.X/map.Width-.5)*Tau,(animal.Y/map.Height-.5)*Math.PI);
                    if (Distance(map,new Point(trip.SourceLon,trip.SourceLat),pos)<.01) return;
                    if (Route(city,tile,new Point(trip.HomeLon,trip.HomeLat),pos,out var road,out var length))
                    {
                        trip.SourceTile=tile; trip.SourceLon=pos.Lon; trip.SourceLat=pos.Lat; trip.Road=road;
                        AllowTravel(city,trip,length);
                    }
                    return;
                }
        }

        static bool SelectSource(City city,CityWorkKind kind,WorkGround ground,double day,out int tile,out int target,out Point point)
        {
            var map=city.World.Map; tile=-1; target=0; point=default;
            if(kind>=CityWorkKind.Stone)
            {
                var ore=(GatheringKind)((int)kind-4);
                if(!TryFind(city,ore,out var site) || !CanMine(city,ore,site,(int)(day/EmpireRunner.DaysPerMonth)))return false;
                tile=site.Tile; point=new Point(site.Longitude,site.Latitude); return true;
            }
            if(kind==CityWorkKind.Grain)
            {
                if(!Land.KindOf(map,city.Tile).CanBeFarm)return false;
                var farm=Farm(city);
                // With one field hand per plot, prioritize mature grain, then seed an empty bed.
                for(int pass=0;pass<2;pass++)for(int i=0;i<Math.Min(farm.Sown.Length,(int)Math.Max(1,city.Population));i++)
                {
                    bool mature=!double.IsNaN(farm.Sown[i]) && day>=farm.Sown[i]+18;
                    if ((pass==0 && !mature) || (pass==1 && !double.IsNaN(farm.Sown[i])))continue;
                    tile=city.Tile; target=i; point=ground.Beds[i]; return true;
                }
                return false;
            }
            if(kind==CityWorkKind.Hunt)
            {
                double best=double.MaxValue;
                foreach(var prey in map.Wildlife)
                {
                    int t=FlatWildlifeSimulation.Tile(map,prey);
                    if(t<0 || city.World.TileCity[t]!=city.Id || !FlatHarvestResources.IsHuntable(prey.Species))continue;
                    var p=new Point((prey.X/map.Width-.5)*Tau,(prey.Y/map.Height-.5)*Math.PI);
                    double dist=Distance(map,ground.Door,p);
                    if (dist<best) { best=dist; tile=t; target=prey.Id; point=p; }
                }
                return tile>=0;
            }
            int forestry=ProvincialEconomy.PreferredProvince(city,LivelihoodSystem.Forest);
            // A tree may still be present in the first stand census before
            // the town's clearing mask reaches the presenter. Do not send a
            // sawyer to that slot and then lose the tree under a roof.
            double occupied=0;
            var centre=ground.Door;
            if(map.NaturalProvinces!=null && !city.HasPioneerFrontier &&
                SettlementGround.TryFooting(map,city.Tile,false,out var origin))
            {
                centre=new Point(origin.Longitude,origin.Latitude);
                int population=Math.Max(800,city.PopulationCount());
                int tier=TechnologySystem.GetEraTier(TechnologySystem.GetCultureOf(city));
                int era=DistrictFootprint.CapitalEra(tier,population);
                occupied=DistrictFootprint.OccupiedRadius(era,population,CityExpansionPatch.ProvinceCount(city))
                    *DistrictFootprint.TilesPerMetre;
            }
            var stock=FlatHarvestResources.Of(map);
            stock.GatheringTrips.TryGetValue(CrewId(city,CityWorkKind.Fruit),out var berries);
            var stands=ground.Stands;
            for(int pass=forestry>0 ? 0 : 1;pass<2;pass++)
            {
                // Tile ownership order changes with conquest, and can start on
                // the opposite side of the district. Search nearer stands first,
                // keeping the forestry holding's first right to supply the town.
                stands.Clear();
                foreach(int t in city.Tiles)
                {
                    if(stock.StandingWood[t]<4 || forestry>0 && (map.NaturalProvinces.ProvinceAt(t)==forestry)!=(pass==0))continue;
                    stands.Add((Distance(map,ground.Door,Center(map,t)),t));
                }
                stands.Sort();
                double best=double.PositiveInfinity;
                // A trunk is within half a tile in each axis. Include the
                // change in the longitude scale in the search margin.
                double margin=.5+(1+Math.PI*.5)*map.Width/(4d*map.Height);
                foreach(var stand in stands)
                {
                    if(stand.Distance>best+margin)break;
                    int t=stand.Tile;
                    for(int slot=0;slot<FlatPhysicalTrees.SlotsPerTile;slot++)
                    {
                        if(kind==CityWorkKind.Wood && berries!=null && berries.SourceTile==t && berries.Target==slot)continue;
                        if(!FlatPhysicalTrees.TryGet(map,t,slot,out var tree) || tree.IsStump ||
                            kind==CityWorkKind.Fruit && !tree.FruitReady ||
                            kind==CityWorkKind.Wood && tree.Species==TreeSpecies.Shrub)continue;
                        var source=new Point(tree.Longitude,tree.Latitude);
                        double fromDoor=Distance(map,ground.Door,source);
                        if(occupied>0 && (fromDoor<96*DistrictFootprint.TilesPerMetre ||
                            Distance(map,centre,source)<occupied+tree.RadiusMetres*DistrictFootprint.TilesPerMetre))continue;
                        if(fromDoor>=best ||
                            !Route(city,t,ground.Door,source,out _,out var length) || length>=best)continue;
                        tile=t; target=slot; point=source; best=length;
                    }
                }
                if(tile>=0)return true;
            }
            return false;
        }

        static TownCargo Acquire(City city,CityWorkKind kind,GatheringTrip trip)
        {
            var map=city.World.Map;
            if (city.World.TileCity[trip.SourceTile]!=city.Id || city.Population<1)return default;
            if(kind>=CityWorkKind.Stone)
            {
                var ore=(GatheringKind)((int)kind-4);
                if(TryFind(city,ore,out var site) && site.Tile==trip.SourceTile && site.Longitude==trip.SourceLon && site.Latitude==trip.SourceLat)
                    return TakeMinerals(city,ore,site,trip.Count*(ore==GatheringKind.Stone?3:2),(int)(trip.FetchDay/EmpireRunner.DaysPerMonth));
                return default;
            }
            var load=new TownCargo();
            if(kind==CityWorkKind.Grain)
            {
                if(!Land.KindOf(map,trip.SourceTile).CanBeFarm || (uint)trip.Target>=3)return default;
                var farm=Farm(city);
                if(double.IsNaN(farm.Sown[trip.Target])) farm.Sown[trip.Target]=trip.FetchDay;
                else if(trip.FetchDay>=farm.Sown[trip.Target]+18)
                {
                    load.Grain=(int)Math.Floor((7+trip.Target)*DisasterSystem.HarvestFactor(city)+.5);
                    farm.Sown[trip.Target]=double.NaN;
                }
            }
            else if(kind==CityWorkKind.Hunt)
            {
                WildlifeActor prey=null;
                foreach(var a in map.Wildlife)if(a.Id==trip.Target){prey=a;break;}
                if(prey!=null && FlatWildlifeSimulation.Tile(map,prey)==trip.SourceTile)
                {
                    var p=new Point((prey.X/map.Width-.5)*Tau,(prey.Y/map.Height-.5)*Math.PI);
                    if(Distance(map,p,new Point(trip.SourceLon,trip.SourceLat))<=.22)FlatHarvestResources.TryTakeGame(map,prey,out load);
                }
            }
            else if(kind==CityWorkKind.Fruit)FlatPhysicalTrees.TryGatherFruit(map,trip.SourceTile,trip.Target,out load.Fruit);
            else if(kind==CityWorkKind.Wood)FlatPhysicalTrees.TryCut(map,trip.SourceTile,trip.Target,out load.Wood);
            return load;
        }
    }
}
