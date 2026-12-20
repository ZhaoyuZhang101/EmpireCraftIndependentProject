using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using EmpireCraft.Core;
using Orbis.Flat;

public static partial class RulesChecks
{
    sealed class PassengerCoast : ICityGroundLimits,ICityRoadSurvey
    {
        public ICityGroundLimits StreetGround {get;set;}
        public bool IsWater(double x,double y)=>x*x/37000+y*y/17700>1;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>IsWater(x,y);
    }

    // A small inlet is absent on the old planning grid. It is present
    // on the industrial street survey, where an ordinary road may bridge
    // it but the station tracks and their reversing sidings must stay dry.
    sealed class PassengerInlet : ICityGroundLimits
    {
        public CityPoint Centre;
        public bool IsWater(double x,double y)=>(new CityPoint(x,y)-Centre).Length<3.4;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }

    static void CheckPassengerInlet()
    {
        var terrain=new PassengerCoast();
        CityGrowth Survey()
        {
            var site=new CitySite{Seed=777,FoundingScale=2.5,HalfExtent=810,Form=CityForm.Grid,Terrain=terrain,
                PassengerCorridors=new[]{new CityPoint(515,154)}};
            site.AddTrunks(.3,1.8,3.55,4.7);
            var city=new CityGrowth(site);
            int era=0;
            foreach(int population in new[]{550,1000,6000,15000,32000,62000})city.Grow(era++,population);
            return city;
        }
        var initial=Survey().PassengerTerminal;
        Check(initial!=null && !initial.Covered,"inlet fixture requires an original surface platform");
        var inlet=new PassengerInlet {Centre=initial.Crossing+initial.Axis*(initial.Offset>0?-21:21)};
        terrain.StreetGround=inlet;
        var surveyed=Survey();
        var stop=surveyed.PassengerTerminal;
        Check(stop!=null && !stop.Covered,"inlet caused all alternative surface alignments to be lost");
        foreach(var e in surveyed.Graph.Edges.Where(e=>e.Alive && e.Class==StreetClass.Rail))
            Check(!e.Bridge && CityGeometry.SegmentDistance(inlet.Centre,surveyed.Graph.PA(e),surveyed.Graph.PB(e),out _)>5.5,
                "coarse ground admitted a station lead across an unbridged channel");
        Console.WriteLine($"Rail inlet: original crossing={initial.Crossing} surveyed={stop.Crossing}");
    }

    sealed class PassengerDistrict : ICityDistrict
    {
        public bool Contains(double x,double y)=>ContainsDisc(x,y,0);
        public bool ContainsDisc(double x,double y,double radius)=>Math.Sqrt(x*x+y*y)+radius<=1800;
        public double RadiusAt(int era)=>1800;
    }

    // On broad, dry ground, the approach keeps a control tangent for a
    // rounded turnout. Only its straight portion belongs to the town graph.
    static void CheckDistrictPassengerLeads()
    {
        foreach(int routes in new[]{1,2})
        {
            var site=new CitySite{Seed=777,FoundingScale=2.5,HalfExtent=1800,Form=CityForm.Grid,
                District=new PassengerDistrict(),Terrain=new PassengerInlet{Centre=new CityPoint(3300,3300)},
                PassengerCorridors=new[]{new CityPoint(2600,700),new CityPoint(-2600,-700)}.Take(routes).ToArray()};
            site.AddTrunks(.3,1.8,3.55,4.7);
            var city=new CityGrowth(site);
            int era=0;
            foreach(int population in new[]{550,1000,6000,15000,32000,62000})city.Grow(era++,population);
            var layout=CityLayout.Build(city);
            layout.FinishApproaches(city);
            var stop=city.PassengerTerminal;
            var graph=city.Graph;
            Check(stop!=null && !stop.Covered && graph.InPaving(stop.Entrance,.2),
                "the district platform needs a paved public approach");
            var points=graph.Edges.Where(e=>e.Alive && e.Class==StreetClass.Rail)
                .SelectMany(e=>new[]{graph.PA(e),graph.PB(e)}).ToArray();
            Check(points.Length>=2,"missing urban station track");
            foreach(int direction in new[]{-1,1})
            {
                double reach=direction>0?stop.PositiveReach:stop.NegativeReach;
                double tangent=direction>0?stop.PositiveTangent:stop.NegativeTangent;
                double actual=points.Max(p=>CityPoint.Dot(p-stop.Stop,stop.Axis)*direction);
                Check(Math.Abs(actual-reach)<.02,"urban rail continues past the shared track");
                if(direction>0?stop.PositiveTerminus:stop.NegativeTerminus)
                    Check(tangent==0 && reach<=78,"buffer became a regional turnout");
                else
                    Check(Math.Abs(tangent-178)<.01 && Math.Abs(reach-92.56)<.01,
                        "station track should stop at the beginning of the turnout curve");
            }
            Check(site.PassengerCorridors.Select(stop.ExitDirection).Distinct().Count()==routes,
                "opposite passengers need opposite departures");
            Console.WriteLine($"District rail {routes} route(s): reaches={stop.NegativeReach:F2}/{stop.PositiveReach:F2} " +
                $"tangents={stop.NegativeTangent:F2}/{stop.PositiveTangent:F2}m");
        }
    }

    sealed class PassengerValley : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>y>22;
        public bool IsSteep(double x,double y)=>Math.Abs(x)>24 || y< -90;
        public bool StopRoad(double x,double y)=>IsSteep(x,y)||IsWater(x,y);
    }

    static void CheckPassengerValley()
    {
        var terrain=new PassengerValley();
        foreach(bool served in new[]{false,true})
        {
            var site=new CitySite{Seed=777,HalfExtent=810,Form=CityForm.Grid,Terrain=terrain,
                PassengerCorridors=served?new[]{new CityPoint(250,0)}:Array.Empty<CityPoint>()};
            site.AddTrunks(.3,1.8,3.55,4.7);
            var city=new CityGrowth(site);
            int era=0;
            foreach(int population in new[]{550,1000,6000,15000,32000,62000})city.Grow(era++,population);
            var buildings=CityLayout.Build(city).Lots.SelectMany(l=>l.Buildings).ToList();
            var stop=city.PassengerTerminal;
            Check(!city.Graph.Edges.Any(e=>e.Alive && e.Class==StreetClass.Rail),
                "a narrow valley must not receive an exposed railway through the hillside");
            if(!served)
            {
                Check(stop==null && !city.Station.HasValue,"no station entrance without campaign rail");
                continue;
            }
            Check(stop?.Covered==true && city.Station?.Equals(stop.Stop)==true &&
                stop.NegativeReach==0 && stop.PositiveReach==0,"a served valley needs a dry entrance on the street");
            foreach(var corner in stop.Plot.Concat(stop.Walk))
                Check(!terrain.StopRoad(corner.X,corner.Y),"entrance outside valley");
            Check(city.Graph.InPaving(stop.Entrance,.2),"station access must start at an existing kerb");
            foreach(var b in buildings)
                Check(!CityGeometry.ConvexOverlap(stop.Plot,b.Footprint) &&
                    !CityGeometry.ConvexOverlap(stop.Walk,b.Footprint),"station at another building");
            Console.WriteLine($"Rail valley 48x112: stop={stop.Stop} kerb={stop.Entrance} dwellings={buildings.Count}");
        }
    }

    static void CheckPassengerFrontages()
    {
        var shore=new PassengerCoast();
        int stations=0,squares=0;
        foreach(var form in new[]{CityForm.Organic,CityForm.Grid,CityForm.Radial})
        foreach(var corridors in new[]{Array.Empty<CityPoint>(),new[]{new CityPoint(515,154)},
            new[]{new CityPoint(515,154),new CityPoint(-515,-154)}})
        {
            var parcel=new CitySite {Terrain=shore,HalfExtent=810,Form=form,
                Seed=777,FoundingScale=2.5,PassengerCorridors=corridors};
            parcel.AddTrunks(.3,1.8,3.55,4.7);
            var city=new CityGrowth(parcel);
            int era=0;
            foreach(int population in new[]{550,1000,6000,15000,32000,62000})city.Grow(era++,population);
            var stop=city.PassengerTerminal;
            if(corridors.Length==0)
            {
                Check(stop==null && !city.Station.HasValue &&
                    !city.Graph.Edges.Any(e=>e.Alive && e.Class==StreetClass.Rail),
                    "a disconnected island must not grow an unused railway");
                continue;
            }
            if(stop==null)continue;
            stations++;
            Check(city.Station.HasValue && city.Station.Value.Equals(stop.Stop) &&
                stop.NegativeReach>=21 && stop.PositiveReach>=21,
                "the displayed station must share the surveyed door and turnaround");
            var buildings=CityLayout.Build(city).Lots.SelectMany(l=>l.Buildings).ToArray();
            Check(buildings.Any(h=>CityPoint.Distance(h.Centre,stop.Stop)<110),
                "an island station requires nearby occupied streets");
            Check(buildings.All(h=>!CityGeometry.ConvexOverlap(h.Footprint,stop.Walk) &&
                !CityGeometry.ConvexOverlap(h.Footprint,stop.Plot)),"a house blocks the station or its public footpath");
            foreach(var aim in corridors)
            {
                int exit=stop.ExitDirection(aim);
                Check(exit>0?!stop.PositiveTerminus:!stop.NegativeTerminus,
                    "passenger service facing a closed buffer");
            }
            if(stop.Square)
            {
                squares++;
                Check(stop.Hall,"a rural halt cannot own a full headhouse forecourt");
                foreach(var corner in CityGeometry.Quad(stop.Stop-stop.Outward*18.2,stop.Axis,14.14,4.1))
                    Check(CityGeometry.Contains(stop.Plot,corner) && !shore.IsWater(corner.X,corner.Y),
                        "forecourt seating and approach must stay inside reserved dry ground");
            }
            if(corridors.Length==1)
            {
                Check(stop.PositiveTerminus!=stop.NegativeTerminus &&
                    (stop.PositiveTerminus?stop.PositiveReach:stop.NegativeReach)<88,
                    "a terminal route needs a short siding instead of a coast-to-coast spur");
                Check(stop.ExitDirection(stop.Stop+stop.Axis)==stop.ExitDirection(stop.Stop-stop.Axis),
                    "a curve behind a dead-end station must still depart by the open route");
                var buffer=stop.Stop+stop.Axis*(stop.PositiveTerminus?stop.PositiveReach-1:1-stop.NegativeReach);
                foreach(var road in city.Graph.Edges)
                    if(road.Alive && road.Class!=StreetClass.Rail)
                        Check(CityGeometry.SegmentDistance(buffer,city.Graph.PA(road),city.Graph.PB(road),out _)>
                            city.Graph.PavedHalfWidth(road.Class)+1.31,"stop block lands on a sidewalk");
            }
            for(double m=-stop.NegativeReach;m<=stop.PositiveReach;m+=.75)
            {
                var foot=stop.Stop+stop.Axis*m;
                Check(!shore.IsWater(foot.X,foot.Y),"rail ends in open water");
            }
        }
        Check(stations>=4,"too few coastal terminals surveyed");
        Console.WriteLine($"Passenger frontages: {stations}/6 served, 3/3 unserved islands clear, " +
            $"{squares} public squares, station and path fit");
    }

    // dotnet run --project Validation/EmpireCraft -c Release -- --group PassengerRail
    public static void PassengerRail()
    {
        CheckDistrictPassengerLeads();
        CheckPassengerValley();
        CheckPassengerInlet();
        CheckPassengerFrontages();
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        FrameClock.Reset(); FrameJobs.Reset(); SimulationFrameBudget.Reset();
        var map=RoadMap("Night train across the date line");
        const int row=24;
        int Seat(int x)=>map.Index(x,row);
        Array.Fill(map.Water,WaterKind.ShallowOcean);
        for(int x=86;x<=102;x++)map.Water[Seat(x%map.Width)]=WaterKind.Land;
        map.Water[Seat(94)]=WaterKind.River;
        map.Buildings[Seat(94)]=Structure.Bridge;
        map.Water[Seat(12)]=WaterKind.Land;
        var w=new EmpireWorld(map,391);
        w.Activate();
        var west=RoadRealm(w,87,row,"西岭");
        var middle=RoadRealm(w,91,row,"山驿");
        var east=RoadRealm(w,0,row,"东岸");
        City a=west.Capital,b=middle.Capital,c=east.Capital;
        var d=WorldOps.FoundCity(w,Seat(5),east,"海岬");
        var island=WorldOps.FoundCity(w,Seat(12),east,"孤岛");
        foreach(var realm in w.Realms)realm.GetOrCreate().realm_culture="Huaxia";
        foreach(var town in w.Cities)
        {
            town.GetOrCreate().map_style="huaxia";
            town.Population=8500+town.Id*2500;
        }
        void Tier(int tier)
        {
            var ids=TechnologySystem.Config.techs.Where(t=>t.tier<=tier).Select(t=>t.id).ToList();
            TechnologySystem.ImportStates(new Dictionary<string,CultureTechState> {
                ["Huaxia"]=new CultureTechState { researched_techs=ids,bootstrapped=true } });
            Check(TechnologySystem.GetEraTier("Huaxia")==tier,"live era follows campaign research");
        }
        int techEntries=TechnologySystem.ExportStates().Count;
        int laws=InstitutionSystem.ExportCultureStates().Count;
        Check(IntercityRail.For(w).Links.Count==0 && IntercityRail.For(w,5).Links.Count==3 &&
            techEntries==TechnologySystem.ExportStates().Count && laws==InstitutionSystem.ExportCultureStates().Count,
            "an unresearched culture must not be bootstrapped by opening the rail map");
        Tier(5);
        Check(IntercityRail.For(w).Links.Count==0 && IntercityRail.For(w,3).Links.Count==0,
            "rail cannot operate in a preindustrial campaign or preview");
        var stock=FlatHarvestResources.Of(map).CityStock(a.Id);
        stock.Wood=17;stock.Grain=610;
        var snapshot=EmpireSave.Encode(w);
        var steam=IntercityRail.For(w,4);
        var service=IntercityRail.For(w,5);
        Check(steam.Links.Count==3 && service.Links.Count==3 && service.Stations.Count==4,
            $"narrow one-tile mainland yields three consecutive passenger sections, got {steam.Links.Count}/{service.Links.Count} and {service.Stations.Count} stations");
        Check(!service.TryStation(island.Id,out _) && service.Journey(d.Id,island.Id,0)==null,
            "an isolated island cannot be reached over an imaginary line");
        Check(service.TryStation(b.Id,out var hub) && hub.Hub && hub.Degree==2 &&
            service.Links.Count(line=>line.International)==2,"real capitals on a trunk serve as border transfer hubs");
        Check(service.Links.All(line=>line.Minutes<steam.Links.Single(old=>old.A==line.A&&old.B==line.B).Minutes),
            "electric service runs faster than steam on the same surveyed track");
        foreach(var line in service.Links)
        {
            Check(line.Tiles[0]==w.Cities[line.A].Tile && line.Tiles.Last()==w.Cities[line.B].Tile &&
                line.DistanceKm.Count==line.Tiles.Count && line.DistanceKm[0]==0 && line.DistanceKm.Last()==line.Kilometres,
                "mileage and stopping tiles align");
            for(int i=1;i<line.Tiles.Count;i++)
            {
                int u=line.Tiles[i-1],v=line.Tiles[i];
                Check(map.SphereNeighbor(u,0)==v || map.SphereNeighbor(u,1)==v ||
                      map.SphereNeighbor(u,2)==v || map.SphereNeighbor(u,3)==v,"track follows sphere neighbours");
                Check(SettlementGround.RoadTile(map,v) && SettlementGround.RoadEdge(map,u,v) &&
                    line.DistanceKm[i]>line.DistanceKm[i-1],"the surveyed link uses real land or a bridge");
            }
        }
        var seam=service.Links.Single(x=>x.A==b.Id && x.B==c.Id);
        Check(seam.Tiles.Contains(Seat(94)) && seam.Tiles.Contains(Seat(95)) &&
            seam.Kilometres>2000 && seam.Kilometres<2120,
            "bridge and wrapped coast are surveyed by the shorter spherical route");
        var now=new List<IntercityRailRun>();
        var board=new List<IntercityRailRun>();
        void ConfirmTrip(int from,int to,double start)
        {
            var trip=service.Journey(from,to,start);
            Check(trip!=null && trip.Transfers==2 && trip.Legs[0].From==from &&
                trip.Legs.Last().To==to && trip.DepartureDay>=start && trip.ArrivalDay>start+1,
                "journey must cross days, the date line and two real transfer points");
            for(int i=0;i<trip.Legs.Count;i++)
            {
                var leg=trip.Legs[i];
                if(i>0)
                {
                    var prior=trip.Legs[i-1];
                    Check(prior.To==leg.From && service.TryStation(leg.From,out var station) &&
                        (leg.DepartureDay-prior.ArrivalDay)*1440>=station.TransferMinutes-1e-7,
                        "no instantaneous boarding across platforms");
                }
                bool Same(IntercityRailRun x)=>x.From==leg.From && x.To==leg.To && x.DepartureDay==leg.DepartureDay;
                service.Runs(leg.DepartureDay,now);
                Check(now.Count(Same)==1 && now.Single(Same).Progress<1e-5f,
                    "departure is visible exactly once, including the first minute");
                service.Runs(leg.ArrivalDay,now);
                Check(!now.Any(Same),"a run clears at its scheduled arrival");
                double when=.63*leg.DepartureDay+.37*leg.ArrivalDay;
                service.Runs(when,now);
                var moving=now.Single(Same);
                Check(moving.Passengers==leg.Passengers && moving.Passengers>0 &&
                    moving.Passengers<=moving.Link.Capacity && Math.Abs(moving.Progress-.37f)<1e-5,
                    "the same passengers stay aboard on the timetable and the map");
                moving.Position(out int at,out int next,out float fraction);
                int step=moving.Reverse?-1:1;
                int index=Array.IndexOf(moving.Link.Tiles.ToArray(),at);
                Check(moving.Link.Tiles[index+step]==next && fraction>=0 && fraction<=1,
                    "adjacent tiles are returned in travel order in either direction");
                double expected=moving.Link.DistanceKm[index]+fraction*
                    (moving.Link.DistanceKm[index+step]-moving.Link.DistanceKm[index]);
                Check(Math.Abs(expected-moving.KmFromA)<.001,"map interpolation follows cumulative distance");
            }
        }
        ConfirmTrip(a.Id,d.Id,24.83);
        ConfirmTrip(d.Id,a.Id,-.02);
        var departing=service.Journey(a.Id,b.Id,41.13).Legs[0];
        var arriving=service.Journey(b.Id,a.Id,41.13).Legs[0];
        Check(service.CallAt(a.Id,departing.DepartureDay-2.5/1440,out var outbound) &&
            !outbound.Alighting && outbound.Run.Passengers==departing.Passengers &&
            outbound.Run.Progress==0 && Math.Abs(outbound.Phase-.5f)<.001f,
            "departure boards half-way through its pre-trip platform dwell");
        Check(service.CallAt(a.Id,arriving.ArrivalDay+2.5/1440,out var inbound) &&
            inbound.Alighting && inbound.Run.Passengers==arriving.Passengers &&
            inbound.Run.Progress==1 && Math.Abs(inbound.Phase-.5f)<.001f,
            "the same arrival unloads at its destination only after reaching it");
        Check(!service.CallAt(a.Id,departing.DepartureDay,out _) &&
            !service.CallAt(a.Id,arriving.ArrivalDay+5d/1440,out _),
            "rolling trains and platform calls have disjoint half-open intervals");
        service.Departures(b.Id,123.975,board,23);
        Check(board.Count==23 && board.All(run=>run.From==b.Id && run.DepartureDay>=123.975) &&
            board.Select(r=>(r.To,r.DepartureDay)).Distinct().Count()==board.Count &&
            board.Zip(board.Skip(1),(x,y)=>x.DepartureDay<=y.DepartureDay).All(y=>y),
            "a multi-platform departure board includes tomorrow and is globally sorted");
        Check(service.Journey(a.Id,a.Id,0)==null && service.Journey(a.Id,d.Id,double.NaN)==null,
            "invalid timetable queries cannot fabricate a ride");
        service.Departures(a.Id,double.PositiveInfinity,board);
        service.Runs(double.NaN,now);
        Check(board.Count==0 && now.Count==0,"caller-owned buffers are cleared for invalid days");
        Check(snapshot.SequenceEqual(EmpireSave.Encode(w)) && stock.Wood==17 && stock.Grain==610,
            "querying the live or preview board must not change a single save byte or cargo unit");
        Check(ReferenceEquals(service,IntercityRail.For(w,5)) && IntercityRail.For(w).Links.Count==0,
            "opening modern preview does not leak rail into the live early era");
        Tier(6);
        Check(IntercityRail.For(w).Links.Count==3 && IntercityRail.For(w).Links.All(line=>line.Era==4),
            "reaching the industrial tier opens live steam rail");
        Tier(8);
        Check(IntercityRail.For(w).Links.Count==3 && IntercityRail.For(w).Links.All(line=>line.Era==5),
            "modern research upgrades live transport");
        IntercityRailJourney Through()=>IntercityRail.For(w).Journey(a.Id,d.Id,1.5);
        map.Buildings[Seat(94)]=Structure.None;map.Touch(Seat(94));
        Check(Through()==null && IntercityRail.For(w).Links.Count==2,
            "removing the bridge severs the river crossing immediately");
        map.Buildings[Seat(94)]=Structure.Bridge;map.Touch(Seat(94));
        Check(Through()!=null,"the rebuilt crossing serves passengers again");
        var road=new RoadLink {to=c.Key,grade=4};
        b.GetOrCreate().road_links=new List<RoadLink>{road};
        RoadBuildingSystem.Refresh();
        Check(Through()!=null,"an existing maintained road can host the passenger service");
        road.condition=0;
        Check(Through()==null,"a washed-out corridor cannot be drawn again as an unsurveyed shortcut");
        road.condition=1;
        Check(Through()!=null,"repaired road returns to service");
        middle.GetOrCreate().market_policy=(int)TradePolicy.Closed;
        Check(Through()==null && IntercityRail.For(w).Journey(c.Id,d.Id,0)!=null,
            "a closed transit market blocks both borders while domestic travel continues");
        middle.GetOrCreate().market_policy=0;
        Check(Through()!=null,"lifting a market closure restores transfers");
        var dispute=WorldOps.StartWar(w,west,east);
        Check(Through()==null,"a neutral state cannot launder a journey across a closed bilateral border");
        WorldOps.LeaveWar(w,dispute,west);
        Check(Through()!=null,"civilian travel resumes when the dispute ends");
        var original=IntercityRail.For(w);
        c.Population*=3;
        var larger=IntercityRail.For(w);
        Check(!ReferenceEquals(original,larger) && ReferenceEquals(original.Links[0].Tiles,larger.Links[0].Tiles) &&
            larger.TryStation(c.Id,out var enlarged) && enlarged.Population==c.PopulationCount(),
            "demand changes retime service without re-surveying track");
        Check(IntercityRail.For(w,4).Links.All(line=>line.Era==5),
            "preview can accelerate but cannot downgrade an existing modern service");
        // Change the map between the policy, station and route slices. Never
        // publish yesterday's through train, even on a synchronous lookup.
        IntercityRail.Invalidate(w);
        Check(!IntercityRail.Poll(w,-1,out var pendingPolicy,0) && pendingPolicy.Links.Count==0,
            "an expired policy slice must not publish a partial timetable");
        Check(!IntercityRail.Poll(w,-1,out var pendingStops,0) && pendingStops.Stations.Count==0,
            "an expired station slice must not publish stations ahead of their lines");
        map.Buildings[Seat(94)]=Structure.None;map.Touch(Seat(94));
        Check(!IntercityRail.Poll(w,-1,out var reset,0) && reset.Stations.Count==0 &&
            Through()==null && IntercityRail.For(w).Links.Count==2,"a changed crossing invalidates pending station work");
        map.Buildings[Seat(94)]=Structure.Bridge;map.Touch(Seat(94));
        Check(Through()!=null,"a synchronous survey must finish even after the incremental deadline passed");
        IntercityRail.Invalidate(w);
        int passes=0;
        IntercityRailNetwork ready;
        while(!IntercityRail.Poll(w,-1,out ready,0))
        {
            Check(ready.Stations.Count==0 && ++passes<1000,"partial line must not appear during survey");
        }
        Check(passes>1 && ready?.Journey(a.Id,d.Id,8)!=null && ReferenceEquals(ready,IntercityRail.For(w)),
            "budgeted survey publishes the same immutable timetable to simulation and map");
        var first=w.Cities[0];
        first.GetOrCreate().map_style="nomad";
        Check(Through()==null,"a mobile encampment has no permanent station");
        first.GetOrCreate().map_style="huaxia";
        Check(Through()!=null,"the passenger graph refreshes when settlement status changes");
        var alternate=new EmpireWorld(RoadMap("separate campaign"),440);
        alternate.Activate();
        Check(IntercityRail.For(w,5).Links.Count==0 && IntercityRail.For(alternate).Links.Count==0,
            "the inactive world must never inherit the current campaign's road or border rules");
        Console.WriteLine($"PassengerRail: {service.Stations.Count} stations, {service.Links.Count} legs, " +
            $"{service.Links.Count(l=>l.International)} international, {seam.Kilometres:F1} km across the date line; calendar, policy, bridges, transfers OK");
    }

    // Optional, heavier terrain sample. Run independently of the fixture:
    // dotnet run --project Validation/EmpireCraft -c Release -- --group PassengerRailBenchmark
    public static void PassengerRailBenchmark()
    {
        GameData.Folder=DataFolder(); RuleData.Load(); WorldLaws.Reset();
        var widths=(Environment.GetEnvironmentVariable("ORBIS_RAIL_MAPS")??"256,512").Split(',');
        foreach(string value in widths)
        {
            int width=int.Parse(value);
            const string seed="ORBIS-2D-2026";
            var map=FlatGenerator.Generate(width,width/2,seed,TerrainPreset.Continents,default);
            var world=EmpireRunner.Open(map,FMath.Seed(seed));
            var watch=Stopwatch.StartNew();
            var network=IntercityRail.For(world,5);
            double cold=watch.Elapsed.TotalMilliseconds;
            var trains=new List<IntercityRailRun>();
            int peak=0;
            for(int n=0;n<96;n++)
            {
                network.Runs(9+n/96d,trains);
                peak=Math.Max(peak,trains.Count);
            }
            long start=GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            const int frames=1000;
            for(int n=0;n<frames;n++)
            {
                var frame=IntercityRail.For(world,5);
                frame.Runs(9+n/1000d,trains);
                if(!ReferenceEquals(network,frame))throw new Exception("Paused service resurveyed");
            }
            watch.Stop();
            long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
            int maxTransfers=0;
            foreach(var station in network.Stations)
            {
                foreach(var end in network.Stations)
                {
                    var path=network.Journey(station.CityId,end.CityId,7.38);
                    if(path!=null)maxTransfers=Math.Max(path.Transfers,maxTransfers);
                }
            }
            Console.WriteLine($"PassengerRail sample {map.Width}x{map.Height}: {world.Cities.Count} actual cities, " +
                $"{network.Stations.Count} stations, {network.Links.Count} surveyed sections " +
                $"({network.Links.Count(line=>line.International)} international), {network.Stations.Count(s=>s.Hub)} hubs, " +
                $"{maxTransfers} transfers max, peak {peak} simultaneous trains; survey {cold:F2} ms, " +
                $"cached For+Runs {watch.Elapsed.TotalMilliseconds/frames*1000:F2} us, {allocated} B total/{frames} queries.");
            Check(network.Links.Count>0 && peak>0,"generated campaign has usable real-world geometry");
            IntercityRail.Invalidate(world);
            var costs=new List<double>();
            bool ready;
            IntercityRailNetwork rendered;
            do
            {
                watch.Restart();
                ready=IntercityRail.Poll(world,5,out rendered,.78);
                costs.Add(watch.Elapsed.TotalMilliseconds);
                Check(costs.Count<50000,"frame-budgeted survey did not converge");
            }while(!ready);
            costs.Sort();
            Check(rendered.Links.Count==network.Links.Count && rendered.Links.Zip(network.Links,(l,r)=>
                l.A==r.A && l.B==r.B && l.Tiles.SequenceEqual(r.Tiles)).All(same=>same),
                "time slicing changed the final route geometry");
            Console.WriteLine($"PassengerRail incremental {width}: slices={costs.Count}, " +
                $"median={costs[costs.Count/2]:F3} ms p95={costs[(int)(costs.Count*.95)]:F3} ms max={costs.Last():F3} ms.");
            foreach(var link in network.Links)
            {
                var left=world.Cities[link.A];var right=world.Cities[link.B];
                Check(link.Tiles[0]==left.Tile && link.Tiles.Last()==right.Tile,"passenger line skipped its station");
                for(int i=1;i<link.Tiles.Count;i++)
                {
                    int x=link.Tiles[i-1],y=link.Tiles[i];
                    var owner=world.RealmAt(y);
                    Check(owner==null || owner==left.Realm || owner==right.Realm,"third country on a passenger corridor");
                    Check(SettlementGround.RoadTile(map,y) && SettlementGround.RoadEdge(map,x,y) &&
                        SettlementGround.RoadGrade(map,x,y)<=.105 &&
                        (map.SphereNeighbor(x,0)==y || map.SphereNeighbor(x,1)==y ||
                        map.SphereNeighbor(x,2)==y || map.SphereNeighbor(x,3)==y),"generated railway is fully surveyed");
                }
            }
        }
    }
}
