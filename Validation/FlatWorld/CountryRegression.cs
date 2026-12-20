using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;

internal static class CountryRegression
{
    sealed class Plain : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }
    sealed class Shore : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>y< -74+.16*x || x>131 && x<143;
        public bool IsSteep(double x,double y)=>x< -125-.45*y;
        public bool StopRoad(double x,double y)=>y< -74+.16*x || IsSteep(x,y);
    }
    sealed class FarRidge : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>x>510 && Math.Abs(y)<160 && x<1160;
        public bool StopRoad(double x,double y)=>IsSteep(x,y);
    }
    public static void Enclosures(string[] args)
    {
        int count=args.Length>1?int.Parse(args[1]):48;
        int walls=0,lots=0,baseCuts=0,yards=0,houses=0,farms=0,fieldErrors=0;
        for(int seed=0;seed<count;seed++)
        {
            var site=new CitySite { Seed=(uint)(seed*887+11),HalfExtent=850,
                Terrain=(seed&1)==0?new Plain():new Shore(), Form=(CityForm)(seed%3) };
            double a=seed*.042;
            site.AddTrunks(a,a+1.63,a+3.19,a+4.4);
            var city=new CityGrowth(site);
            city.Grow(0,600);
            for(int era=0;era<=2;era++)
            {
                if(era>0)city.Grow(era,era==1?7200:16000);
                if(!city.Walls.Any(w=>!w.Demolished))continue;
                var map=CityLayout.Build(city);
                walls+=city.Walls.Count(w=>!w.Demolished);
                foreach(var poly in map.Ground)if(CityLayout.OnWall(city,poly))baseCuts++;
                foreach(var l in map.Lots)
                {
                    lots++;
                    houses+=l.Buildings.Count;
                    if(l.Buildings.Count>0 && CityLayout.OnWall(city,l.Outline))yards++;
                    if(l.Zone!=CityZone.Field)continue;
                    farms++;
                    if(CityLayout.OnWall(city,l.Outline)||CityLayout.OnRoad(city.Graph,l.Outline.ToArray())||
                        !CityLayout.OnLand(city,CityGeometry.Centroid(l.Outline),l.Outline)||
                        map.Lots.Any(o=>o.Buildings.Any(q=>CityGeometry.ConvexOverlap(q.Footprint,l.Outline))))fieldErrors++;
                }
            }
        }
        Console.WriteLine($"Enclosures settlements={count} standing={walls} lots={lots} buildings={houses} farms={farms} yardsCut={yards} groundCut={baseCuts} badFields={fieldErrors}");
        if(yards!=0 || baseCuts!=0 || fieldErrors!=0 || houses<count*12 || walls<count || farms==0)throw new Exception("enclosure easements");
    }

    sealed class Holding : ICityDistrict
    {
        public CityPoint Hole=new CityPoint(260,420);
        public double Limit=109;
        public bool Contains(double east,double north)=>ContainsDisc(east,north,0);
        public bool ContainsDisc(double east,double north,double radius)=>
            Math.Max(Math.Abs(east),Math.Abs(north))+radius<=Limit &&
            (new CityPoint(east,north)-Hole).Length>radius+.26;
        public double RadiusAt(int era)=>Limit;
    }

    static void CheckDeeds()
    {
        var land=new Holding();
        var x=new CityPoint(1,0);
        var site=new CitySite {HalfExtent=330,Seed=74,RuralStage=1,Trade=CountryTrade.Grain,
            Terrain=new Plain(),District=land};
        site.Trunks.Add(new[]{default(CityPoint),x*150});
        site.Trunks.Add(new[]{default(CityPoint),x*(-150)});
        land.Hole=new CityPoint(11.32,19.23);
        if(!site.Interferes(CityGeometry.Quad(default,x,36,28)) ||
           site.Interferes(CityGeometry.Quad(x*94,x,14,57)))
            throw new Exception("missed an enclosed foreign parcel or rejected a legal edge terrace");
        land.Hole=new CityPoint(42.43,18.64);
        var city=new CityGrowth(site);city.Grow(1,1240);
        var map=CityLayout.Build(city);map.FinishApproaches(city);
        int crops=0,houses=0;
        void Held(IReadOnlyList<CityPoint> poly,string role)
        {
            if(poly==null)return;
            if(CityGeometry.Contains(poly,land.Hole) || poly.Any(p=>!land.Contains(p.X,p.Y)))
                throw new Exception(role+" crossed a boundary");
        }
        foreach(var lot in map.Lots)
        {
            Held(lot.Outline,"village");
            Held(map.Doorstep(lot)?.Lane,"front walk");
            Held(map.Doorstep(lot)?.Rim,"court");
            if(lot.Zone==CityZone.Field)crops++;
            foreach(var house in lot.Buildings){Held(house.Footprint,"home");houses++;}
        }
        var g=city.Graph;
        foreach(var edge in g.Edges.Where(e=>e.Alive))
            Held(CityGeometry.Quad((g.PA(edge)+g.PB(edge))*.5,(g.PA(edge)-g.PB(edge)).Normalized,
                (g.PA(edge)-g.PB(edge)).Length*.5,g.PavedHalfWidth(edge.Class)),"road");
        var permit=new CountryPostClaim(7,4,0,322,1,_=>7);
        map.SurveyCountryPost(city,permit);
        var post=map.CountryPost;
        if(crops<4 || houses<5 || post==null)throw new Exception($"lost working village {crops} {houses} {post!=null}");
        Held(post.Footprint,"watch platform");
        Held(CityGeometry.Quad((post.Centre+post.Road)*.5,(post.Centre-post.Road).Normalized,
             (post.Centre-post.Road).Length*.5,1),"post walk");
        land.Hole=post.Centre+post.Axis*2.12+post.Axis.Perp*.63;
        map.SurveyCountryPost(city,permit);
        if(map.CountryPost==null || post.Centre.Equals(map.CountryPost.Centre))
            throw new Exception("tower missed a change of land inside the platform");
        Held(map.CountryPost.Footprint,"reassigned post");
        var tower=map.CountryPost;
        var exclave=(tower.Road+tower.Centre)*.5+tower.Axis*.67;
        var province=new CountryPostClaim(7,4,0,322,1,_=>7,(p,r)=>(p-exclave).Length>r+.08);
        map.SurveyCountryPost(city,province);
        if(map.CountryPost==null || map.CountryPost.Centre.Equals(tower.Centre))
            throw new Exception("post path crossed a separate province");
        var farm=new CityFarm(new FarmChart(.5,.25,1e-5),default,map);
        var departing=farm.Plots[0];var held=farm.Plots[1];
        held.Cleared=true;held.Plant(4);
        departing.Worker=0;departing.Task=FarmTask.Harvest;departing.Tilled=departing.Cleared=true;
        departing.Set(FarmPhase.Returning,18);departing.Elapsed=7;departing.Cargo.Grain=5;
        land.Hole=departing.Centre;
        var oldSheet=farm.Map(7);
        if(farm.ReleaseForeignPlots(land)!=1 || farm.ReleaseForeignPlots(land)!=0 || farm.Map(7)==oldSheet ||
           farm.Find(held.Key)!=held || !held.Planted || farm.Find(departing.Key)!=null ||
           !farm.Returning || farm.OrderCount!=crops)throw new Exception("a title change lost crops or freight");
        using(var bytes=new System.IO.MemoryStream())
        {
            farm.Write(new System.IO.BinaryWriter(bytes));
            bytes.Position=0;
            var copy=CityFarm.Read(new System.IO.BinaryReader(bytes));
            var load=copy.OrderAt(copy.OrderCount-1);
            if(!copy.Returning || copy.Find(held.Key)?.Sown!=4 || load.Cargo.Grain!=5 ||
               load.Worker!=0 || load.Elapsed!=7 || load.Duration!=18)
                throw new Exception("field transfer changed on reload");
        }
        var plots=new CityLayout();
        var works=new[]{new CityFacility(CityBuildingKind.GoldMine,survey:x*480),
            new CityFacility(CityBuildingKind.IronMine,survey:x*(-480)),
            new CityFacility(CityBuildingKind.FishingBoat,survey:x*681)};
        land.Hole=x*480;land.Limit=550;
        CityFacility.Place(city,plots,works);
        if(plots.Facilities.Count!=3)throw new Exception("lost working mine or moving boat");
        foreach(var p in plots.Facilities)if(p.Kind!=CityBuildingKind.FishingBoat)Held(p.Footprint,"mine");
        Console.WriteLine($"District farm lots={crops} homes={houses} towers=1 distant works={plots.Facilities.Count-1}");
    }

    public static void Run(string[] args)
    {
        CheckDeeds();
        int count=args.Length>1 ? int.Parse(args[1]):64;
        int checks=0,fail=0,fields=0,homes=0,lanes=0;
        double acres=0;
        void Check(bool ok,string why)
        {
            checks++;
            if(ok)return;
            if(++fail<18)Console.WriteLine(why);
        }
        int served=0,ruralAddresses=0,doors=0,backwards=0;
        int paths=0,courts=0,surveyedTails=0,partialTails=0;
        double unbuilt=0,fieldMetres=0;
        int fieldArms=0;
        void CheckFrontages(CityGrowth city,CityLayout layout)
        {
            var g=city.Graph;
            foreach(var lot in layout.Lots)
            foreach(var home in lot.Buildings)
            {
                // All town meshes face local -Z. A parallel lane behind
                // a house must not count as a street in front of its door.
                doors++;
                bool found=false;
                foreach(var e in g.Edges)
                {
                    if(!e.Alive || e.Bridge || e.Class==StreetClass.Rail)continue;
                    var a=g.PA(e);var b=g.PB(e);
                    if(layout.PrintedOutlet(e.Id,a,b,out var run))
                    {
                        // A farm branch, like a survey, cannot substitute
                        // for the full-width street serving the last home.
                        a=run.Start;b=run.Door;
                        if(a.Equals(b))continue;
                    }
                    if(Math.Abs(CityPoint.Dot(home.Axis,(b-a).Normalized))<.9999)continue;
                    double d=CityGeometry.SegmentDistance(home.Centre,a,b,out double t);
                    var foot=CityPoint.Lerp(a,b,t);
                    if(d>home.Depth*.5+g.PavedHalfWidth(e.Class)+4.6 ||
                       CityPoint.Dot(home.Centre-foot,home.Axis.Perp)<d*.97)continue;
                    found=true;break;
                }
                if(!found)backwards++;
                var court=layout.Doorstep(lot);
                Check(court!=null,"missing village forecourt");
                if(court==null)continue;
                courts++;
                var rim=court.Rim;
                Check(rim.Length>=12 && CityGeometry.Contains(lot.Outline,home.Centre) &&
                    rim.All(p=>CityGeometry.Contains(lot.Outline,p)),"village forecourt exceeds grant");
                Check(Math.Abs(CityGeometry.SignedArea(rim))<Math.Abs(CityGeometry.SignedArea(lot.Outline))*.94,
                    "square earth tile under home");
                if(court.Lane==null)continue;
                paths++;
                var point=CityGeometry.Centroid(court.Lane);
                Check(CityLayout.OnLand(city,point,court.Lane) && CityLayout.GroundOnBank(city,court.Lane) &&
                    !city.Site.Interferes(court.Lane),"path over an unbuildable bank");
                Check(!layout.Lots.Any(other=>other!=lot && CityGeometry.ConvexOverlap(court.Lane,other.Outline)),
                    "doorway path runs into a neighbouring field or house");
                Check(CityPoint.Dot(point-home.Centre,home.Axis.Perp)<0,"path behind home");
                Check(g.Edges.Any(e=>e.Alive && !e.Bridge && e.Class!=StreetClass.Rail &&
                    CityGeometry.SegmentDistance(court.End,g.PA(e),g.PB(e),out _)<=g.PavedHalfWidth(e.Class)+.01),
                    "village alley falls short of the road");
            }
        }
        foreach(var trade in new[]{CountryTrade.Grain,CountryTrade.Pasture,CountryTrade.Forest,CountryTrade.Fish,CountryTrade.Mine})
        for(int k=0;k<6;k++)
        {
            var site=new CitySite{HalfExtent=350,Terrain=k%2==0?new Plain():new Shore(),
                Seed=(ulong)(541+k),RuralStage=k%3,Trade=trade};
            site.AddTrunks(.08+k*.16,Math.PI-.02+k*.16);
            var village=new CityGrowth(site);
            village.Grow(1,1000);
            var plan=CityLayout.Build(village);
            ZoningAndLandValueEngine Read(int transport,double tilled)=>
                ZoningAndLandValueEngine.Survey(village,plan,market:new CountryMarket(transport,tilled));
            var empty=Read(0,0);var ready=Read(0,1);var far=Read(39,1);var near=Read(5,1);
            CheckFrontages(village,plan);
            var job=near.Parcels.Single(p=>p.Lot.Buildings.Any(b=>b.VillageWork==trade));
            var use=trade switch { CountryTrade.Grain or CountryTrade.Pasture=>CivicUse.Farming,
                CountryTrade.Forest or CountryTrade.Mine=>CivicUse.Industry, _=>CivicUse.Shops };
            string label="rural census "+trade+" "+k;
            Check(job.Use==use && !job.CanRebuild,label+" lost professional premises");
            Check(near.MeanValue>far.MeanValue && far.MeanValue>ready.MeanValue,label+" freight distance ignored");
            Check(ready.Parcels.All(p=>p.Freight==0) && near.Parcels.Any(p=>p.Freight>50),
                label+" invisible or nonexistent market road");
            Check(near.Parcels.Select(p=>p.Value).Distinct().Count()>=4,label+" grid census erased differences");
            Check(near.Parcels.All(p=>!p.CanRebuild),label+" village rights not reserved");
            Check(near.Parcels.All(p=>p.Pollution<=100 && p.Value<=100 && p.Noise<=100),label+" unbounded");
            if(trade==CountryTrade.Grain)
                Check(ready.MeanValue>empty.MeanValue,label+" worked acreage has no benefit");
            if(trade==CountryTrade.Mine)
                Check(job.Noise>=40 && job.Pollution>=40,label+" mine not affecting its own yard");
            if(trade==CountryTrade.Pasture)
                Check(!near.Parcels.Any(p=>p.Lot.Zone==CityZone.Park && p.Use!=CivicUse.Farming),label+" paddock is a city park");
            Check(village.Graph.Edges.Any(e=>e.Alive && near.Congestion(e.Id,8)>ready.Congestion(e.Id,8)),
                label+" working freight road had no traffic");
            served++;ruralAddresses+=near.Parcels.Length;
        }
        Console.WriteLine($"Country appraisals settlements={served} parcels={ruralAddresses}");
        // A terrain edit on the way to market must not roll a fresh set of
        // bends on the opposite road and evict the entire working farm.
        foreach(int turns in new[]{0,1,7,168,539,896})
        {
            var old=new CityRng(ulong.MaxValue);
            var jumped=new CityRng(ulong.MaxValue);
            for(int i=0;i<turns;i++)old.Gauss(.04);
            jumped.SkipGaussians(turns);
            Check(old.Next()==jumped.Next(),$"lost the existing market road after {turns} turns");
        }
        int detours=0;
        for(int seed=0;seed<24;seed++)
        {
            CitySite Survey(bool edited,int steps=0)
            {
                var s=new CitySite {Seed=(ulong)seed*439+3,HalfExtent=3600,
                    Terrain=edited?new FarRidge():new Plain(),RuralStage=1,Trade=CountryTrade.Grain,MarketSteps=steps};
                s.AddTrunks(.007,Math.PI+.11);
                return s;
            }
            var a=Survey(false);
            var b=Survey(true);
            if(a.Trunks[0].Length==b.Trunks[0].Length)continue;
            detours++;
            Check(a.Trunks[1].SequenceEqual(b.Trunks[1]),$"{seed} a distant ridge rotated the opposite road");
            var legacy=Survey(false,-1);
            var restored=Survey(true,legacy.MarketSteps);
            Check(legacy.MarketSteps==legacy.Trunks[0].Length-1 &&
                legacy.Trunks[1].SequenceEqual(restored.Trunks[1]),$"{seed} original farm survey was not retained");
            ulong[] Fields(CitySite site)
            {
                var town=new CityGrowth(site);town.Grow(0,650);
                return CityLayout.Build(town).Lots.Where(l=>l.Zone==CityZone.Field)
                    .Select(l=>FarmPlot.KeyOf(l.Outline)).ToArray();
            }
            var before=Fields(a);
            var after=Fields(b);
            Check(before.Length>4 && before.SequenceEqual(after),
                $"{seed} a remote detour evicted {before.Except(after).Count()}/{before.Length} farm grants");
        }
        Check(detours>=3,"remote terrain did not actually change three routes");
        // A white line beyond the last actual farm or workshop is a future
        // reservation. Inspect the published street graph, not just the raster.
        int villages=0,edits=0,unsupported=0,saved=0,loops=0,fieldsChecked=0,intrusions=0;
        double beforeMetres=0,afterMetres=0;
        for(int seed=0;seed<Math.Max(16,count);seed++)
        foreach(var trade in new[]{CountryTrade.Grain,CountryTrade.Pasture,CountryTrade.Fish,CountryTrade.Forest,CountryTrade.Mine})
        {
            var site=new CitySite{Seed=(uint)(seed*1543+41),HalfExtent=490,Terrain=(seed&1)==0?new Plain():new Shore(),
                RuralStage=seed%3,Trade=trade,RuralYears=VillageHistory.Register(0,seed%3,1620,1),RuralTechnology=5};
            site.AddTrunks(seed*.042,seed*.042+Math.PI-.12);
            var city=new CityGrowth(site);
            int era=seed%4==0?seed/4%4:5;
            city.Grow(era,1620);
            var map=CityLayout.Build(city);
            var g=city.Graph;
            var protectedRoads=g.Edges.Where(e=>e.Alive && (e.Class!=StreetClass.Lane || e.Bridge) &&
                (era>=4 || e.Class!=StreetClass.Trunk)).ToArray();
            var lots=map.Lots.SelectMany(l=>l.Outline).ToArray();
            StreetEdge[] Lanes()=>g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Lane && !e.Bridge).ToArray();
            double Metres()=>Lanes().Sum(e=>(g.PB(e)-g.PA(e)).Length);
            int CircuitRank()=>g.Edges.Count(e=>e.Alive)-g.Nodes.Count(n=>g.Degree(n.Id)>0);
            int rank=CircuitRank();
            var surveyed=Lanes();
            int original=g.Edges.Count;
            double start=Metres();
            beforeMetres+=start;
            // Catch any lost headland, including the short access to a
            // constrained terrace where there is no room for a farm lane.
            double Distance(CityPoint p)=>g.Edges.Where(e=>e.Alive && !e.Bridge)
                .Select(e=>CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)-g.PavedHalfWidth(e.Class))
                .DefaultIfEmpty(double.MaxValue).Min();
            var fieldsAt=map.Lots.Where(l=>l.Zone==CityZone.Field || l.Zone==CityZone.Park)
                .Select(l=>(l.Outline,d:l.Outline.Min(Distance))).ToArray();
            int changed=map.FinishApproaches(city);
            foreach(var e in g.Edges)
            {
                if(e.Alive && map.PrintedOutlet(e.Id,g.PA(e),g.PB(e),out var run))
                {
                    double market=(run.Door-run.Start).Length;
                    double farm=(run.Field-run.Door).Length;
                    double survey=(run.End-run.Field).Length;
                    Check(Math.Abs(market+farm+survey-(g.PA(e)-g.PB(e)).Length)<1e-6 &&
                        map.PrintedOutlet(e.Id,g.PB(e),g.PA(e),out var mirrored) &&
                        (mirrored.Door-run.Door).Length<1e-6 && (mirrored.Field-run.Field).Length<1e-6,
                        "reversed approach created a gap or duplicate section");
                    if(farm>.001)
                    {
                        fieldArms++;fieldMetres+=farm;
                        Check(e.Era==0 && e.Class==StreetClass.Trunk && !e.Bridge &&
                            map.FarmApproach(e.Id,out var tip) && tip.Equals(run.Tip),"lost field arm identity");
                    }
                }
                if(!e.Alive || !map.OutletSegment(e.Id,g.PA(e),g.PB(e),out _,out var startPoint,out var endPoint))continue;
                Check(e.Class==StreetClass.Trunk && !e.Bridge && e.Era==0,"survey swallowed a lane or bridge");
                surveyedTails++;unbuilt+=(endPoint-startPoint).Length;
                if(!startPoint.Equals(g.PA(e)) || !endPoint.Equals(g.PB(e)))partialTails++;
            }
            edits+=changed;
            villages++;
            string tag=$"published village {trade}/{seed}";
            Check(protectedRoads.All(e=>e.Alive),tag+" removed a crossing or public road");
            Check(map.Lots.SelectMany(l=>l.Outline).SequenceEqual(lots),tag+" moved a land grant");
            foreach(var (outline,d) in fieldsAt)
            {
                Check(outline.Min(Distance)<=d+.06,tag+" severed access to the field");
                fieldsChecked++;
                var shape=outline.ToArray();
                if(g.Edges.Any(e=>e.Alive && CityGeometry.TouchesParcel(g.PA(e),g.PB(e),g.PavedHalfWidth(e.Class),shape)))
                    intrusions++;
            }
            CheckFrontages(city,map);
            Check(changed==0 || city.ReshapedFrontage,tag+" reused a retired arm for a new grant");
            loops+=CircuitRank()-rank;
            if(CircuitRank()>rank)
            {
                Check(CircuitRank()-rank==1 && site.RuralStage==2 && fieldsAt.Length==0,
                    tag+" unexpected shortcut around the village");
                foreach(var e in Lanes().Where(e=>e.Id>=original))
                {
                    var a=g.PA(e);var b=g.PB(e);
                    if(surveyed.Any(o=>CityGeometry.SegmentDistance(a,g.PA(o),g.PB(o),out _)<=.01 &&
                        CityGeometry.SegmentDistance(b,g.PA(o),g.PB(o),out _)<=.01))continue;
                    Check(!map.Lots.Any(l=>CityGeometry.TouchesParcel(a,b,g.PavedHalfWidth(e.Class),l.Outline.ToArray())),
                        tag+" new service road across property");
                    Check(!g.Survey.StopRoad((a.X+b.X)/2,(a.Y+b.Y)/2),tag+" new service road in water");
                }
            }
            double end=Metres();afterMetres+=end;
            if(start-end>20)saved++;
            foreach(var lane in Lanes())
            {
                foreach(var tip in new[]{lane.A,lane.B})
                {
                    if(g.Degree(tip)!=1 || g.ReachLength(lane,tip,out _)<21 || (g.P(tip)-site.Centre).Length<24)continue;
                    if(map.Lots.Any(l=>l.Outline.Any(p=>(g.P(tip)-p).Length<27)))continue;
                    unsupported++;
                }
            }
            Check(map.FinishApproaches(city)==0 && Math.Abs(Metres()-end)<.01,tag+" second finish changed the graph");
        }
        Console.WriteLine($"Village lanes in {villages} surveys revised={edits}, metres={beforeMetres:F0}->{afterMetres:F0} shortened={saved} unsupported={unsupported} new loops={loops}");
        Console.WriteLine($"Published field and pasture grants checked={fieldsChecked} road intrusions={intrusions}");
        Console.WriteLine($"Reserved market approaches={surveyedTails} partial={partialTails} metres={unbuilt:F1}");
        Console.WriteLine($"Field access arms={fieldArms} metres={fieldMetres:F1}");
        Check(fieldArms>0 && fieldMetres>100,"field-only approaches still look like through roads");
        Check(surveyedTails>villages && partialTails>0 && unbuilt>villages*100,"unserved market trunk shown as a through road");
        Check(fieldsChecked>villages && intrusions==0,"published road runs through a cultivated strip");
        Check(loops>0,"no court ever closed behind a mature row of houses");
        Check(unsupported==0 && saved>=villages/2 && afterMetres<beforeMetres*.68,"unsupported lane ends beyond working holdings");

        // An upgrade issues new lots along the existing lanes. Retain the
        // numbered doors and every cultivated parcel, including small ones
        // on confined banks. Test both new hamlets and established villages.
        int upgrades=0,observed=0,lost=0,oldHouses=0,lostHouses=0,infill=0,extra=0;
        for(int origin=0;origin<=1;origin++)
        for(int seed=0;seed<64;seed++)
        {
            int first=seed%3==0?5:9,second=seed%3==0?11:15;
            CityLayout Survey(int stage)
            {
                var s=new CitySite {Seed=(ulong)seed*439+3,HalfExtent=600,
                    Terrain=seed%2==0?new Shore():new Plain(),RuralStage=stage,Trade=CountryTrade.Grain,
                    FirstVillageStage=origin,HamletSites=first,VillageSites=second};
                s.AddTrunks(seed*.031,Math.PI+seed*.031+.11);
                var town=new CityGrowth(s);
                int slots=stage==0?first:stage==1?second:21;
                town.Grow(0,(slots-VillageHistory.Founding(stage))*130);
                var map=CityLayout.Build(town);
                map.FinishApproaches(town);
                return map;
            }
            var current=Survey(origin);
            for(int stage=origin+1;stage<=2;stage++)
            {
                var next=Survey(stage);
                ulong[] Keys(CityLayout map)=>map.Lots.Where(l=>l.Zone==CityZone.Field)
                    .Select(l=>FarmPlot.KeyOf(l.Outline)).ToArray();
                var before=Keys(current);var after=Keys(next);
                int displaced=before.Except(after).Count();
                var h=current.Lots.SelectMany(l=>l.Buildings).ToArray();
                var k=next.Lots.SelectMany(l=>l.Buildings).ToArray();
                int removed=h.Where((b,i)=>i>=k.Length || b.Kind!=k[i].Kind || !b.Footprint.SequenceEqual(k[i].Footprint)).Count();
                upgrades++;observed+=before.Length;lost+=displaced;oldHouses+=h.Length;lostHouses+=removed;
                if(k.Length>h.Length)infill++;
                extra+=after.Except(before).Count();
                Check(displaced==0 && removed==0,$"{seed} stage {stage} displaced {displaced}/{before.Length} fields and {removed}/{h.Length} homes");
                current=next;
            }
        }
        Console.WriteLine($"Growth promotions={upgrades} fields={observed} lost={lost} additional={extra} houses={oldHouses} moved={lostHouses} infill={infill}");
        Check(infill>=upgrades*.90 && extra>=upgrades*3,"farmstead growth added too little usable frontage");
        for(int seed=0;seed<count;seed++)
        {
            CityGrowth Village(CountryTrade trade)
            {
                var site=new CitySite { Seed=(uint)(seed*12883+1),HalfExtent=600,
                    RuralStage=seed%3, Trade=trade, Terrain=(seed&1)==0?new Plain():new Shore() };
                double a=Math.PI*seed*.0581;
                site.AddTrunks(a,a+Math.PI-.14);
                var city=new CityGrowth(site);
                city.Grow(0,360);
                city.Grow(1,720);
                return city;
            }
            var city=Village(CountryTrade.Grain);
            var map=CityLayout.Build(city);
            CheckFrontages(city,map);
            if(seed<40)
            {
                var site=city.Site;
                // A technology advance must not move the fence or reroll an
                // established house. New dwellings use the current materials.
                var old=new CityGrowth(site);
                old.Grow(0,0);
                var first=CityLayout.Build(old);
                first.FinishApproaches(old);
                CheckFrontages(old,first);
                site.RuralYears=VillageHistory.Register(0,site.RuralStage,0,0);
                site.RuralTechnology=5;
                site.RuralYears=VillageHistory.Register(site.RuralYears,site.RuralStage,1040,5);
                var now=new CityGrowth(site);
                now.Grow(1,1040);
                var next=CityLayout.Build(now);
                next.FinishApproaches(now);
                CheckFrontages(now,next);
                var oldPlots=first.Lots.Where(l=>l.Zone==CityZone.Field).Select(l=>FarmPlot.KeyOf(l.Outline));
                var newPlots=next.Lots.Where(l=>l.Zone==CityZone.Field).Select(l=>FarmPlot.KeyOf(l.Outline));
                Check(oldPlots.SequenceEqual(newPlots),$"{seed} technology moved a registered field");
                var before=first.Lots.SelectMany(l=>l.Buildings).ToArray();
                var after=next.Lots.SelectMany(l=>l.Buildings).ToArray();
                Check(before.Length<=after.Length && before.Select((b,i)=>b.Footprint.SequenceEqual(after[i].Footprint)).All(x=>x),
                    $"{seed} change of materials displaced the original farmhouses");
                Check(after[0].RuralEra==5 && after.Skip(1).Take(before.Length-1).All(b=>b.RuralEra==0),
                    $"{seed} wholesale refit of the old village");
                Check(after.Skip(VillageHistory.Budget(site.RuralStage,0)).All(b=>b.RuralEra==5),
                    $"{seed} new farmhouses did not adopt local technology");
                site.RuralYears=0;
                site.RuralTechnology=-1;
            }
            if(seed<24)
            {
                // Reopen the survey with an oblique road and a second town's
                // curtain across a previously occupied field. No camera needed.
                var home=map.Lots.First(l=>l.Zone==CityZone.Field).Outline;
                var middle=(home[0]+home[2])*.5;
                var offset=CityPoint.FromAngle(.41*seed,64);
                city.Site.ReserveRightOfWay(middle-offset,middle+offset,3.2);
                city.Site.ReserveRightOfWay(middle-offset.Perp*.38,middle+offset.Perp*.38,1.4);
                var next=CityLayout.Build(city);
                var beds=next.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
                Check(beds.Length>=3,$"{seed} lost the village when a shared gate opened");
                foreach(var field in beds)
                    Check(!city.Site.Interferes(field.Outline.ToArray()),$"{seed} field reissued across the neighbouring gate");
            }
            Check(city.Stockade==null && city.Walls.Count==0,$"{seed} unexpected city walls");
            var crops=map.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
            var rows=map.Lots.SelectMany(l=>l.Buildings).ToArray();
            Check(crops.Length>=4,$"{seed} too few farm strips {crops.Length}");
            Check(rows.Length>=3 && rows.All(r=>r.Storeys<=2),$"{seed} no houses or wrong density {rows.Length}");
            Check(rows.Any(b=>b.Kind is CityBuildingKind.Granary or CityBuildingKind.Store),$"{seed} missing grain store");
            Check(city.Graph.Edges.Any(e=>e.Alive && e.Class==StreetClass.Lane),$"{seed} lacks lanes");
            double area=0;
            foreach(var a in crops)
            {
                var poly=a.Outline;
                Check(poly.Count==4 && CityGeometry.SignedArea(poly)>90,$"{seed} invalid cultivated area");
                Check(!CityLayout.OnRoad(city.Graph,poly.ToArray(),.8),$"{seed} planted on road shoulder");
                Check(CityLayout.OnLand(city,CityGeometry.Centroid(poly),poly),$"{seed} planted on water");
                foreach(var b in rows)Check(!CityGeometry.ConvexOverlap(poly,b.Footprint),$"{seed} field hits a home");
                foreach(var other in crops)if(other!=a)Check(!CityGeometry.ConvexOverlap(poly,other.Outline),$"{seed} overlapping crops");
                area+=CityGeometry.SignedArea(poly);
            }
            Check(area>2000 && area>rows.Sum(r=>r.Width*r.Depth)*1.5,$"{seed} urban bias {area:F0} m2");
            var rebuild=CityLayout.Build(Village(CountryTrade.Grain));
            Check(map.Lots.SelectMany(l=>l.Outline).SequenceEqual(rebuild.Lots.SelectMany(l=>l.Outline)),$"{seed} non deterministic");
            double half=CityMapRaster.Extent(city,map);
            Check(map.Lots.SelectMany(l=>l.Outline).All(p=>Math.Max(Math.Abs(p.X),Math.Abs(p.Y))<half-2),
                $"village survey cropped a field {seed} limit={half:F1}");
            if(seed<3)
            {
                var granary=rows.Single(item=>item.VillageWork==CountryTrade.Grain);
                var big=crops.OrderByDescending(l=>CityGeometry.SignedArea(l.Outline)).First();
                var farm=new CityFarm(new FarmChart(.49,-.3,1e-6),granary.Centre,map);
                var parcel=farm.Find(FarmPlot.KeyOf(big.Outline));
                parcel.Plant(6);
                var ripe=farm.Map(6+CityFarm.CropDays);
                foreach(bool near in new[]{false,true})
                {
                    const int n=512;
                    int Sample(CityPoint p)
                    {
                        int Col(double at)=>Math.Clamp((int)((at+half)*(n/(2*half))),0,n-1);
                        return (Col(p.X)+n*Col(p.Y))*4;
                    }
                    var empty=CityMapRaster.Render(city,map,n,half,near);
                    var grown=CityMapRaster.Render(city,map,n,half,near,fields:ripe);
                    int centre=Sample(parcel.Centre);
                    Check(empty[centre+3]==0 && grown[centre+3]>180 && grown[centre]>grown[centre+2],
                        $"{seed} field appears before work, or never ripens, detail={near}");
                    int marked=0;
                    foreach(var corner in big.Outline)
                        if(empty[Sample(corner)+3]>100)marked++;
                    Check(marked>=3,$"{seed} missing survey pegs, detail={near}");
                    granary.VillageWork=CountryTrade.None;
                    var plain=CityMapRaster.Render(city,map,n,half,near);
                    granary.VillageWork=CountryTrade.Grain;
                    Check(!empty.SequenceEqual(plain),$"{seed} invisible granary, detail={near}");
                    Check(empty.SequenceEqual(CityMapRaster.Render(city,map,n,half,near,reuse:plain)),
                        $"{seed} stale field art on recycled tile, detail={near}");
                }
            }
            var herd=CityLayout.Build(Village(CountryTrade.Pasture));
            Check(herd.Lots.All(l=>l.Zone!=CityZone.Field),$"{seed} pasture turned into crops");
            foreach(var job in new[]{CountryTrade.Grain,CountryTrade.Pasture,CountryTrade.Forest,CountryTrade.Mine,CountryTrade.Fish})
            {
                var village=job==CountryTrade.Grain?map:job==CountryTrade.Pasture?herd:CityLayout.Build(Village(job));
                var yards=village.Lots.SelectMany(l=>l.Buildings).Where(b=>b.VillageWork!=CountryTrade.None).ToArray();
                Check(yards.Length==1 && yards[0].VillageWork==job,$"{seed} wrong founding workplace in {job} village");
            }
            fields+=crops.Length;homes+=rows.Length;acres+=area;
            lanes+=city.Graph.Edges.Count(e=>e.Alive && e.Class==StreetClass.Lane);
        }
        Console.WriteLine($"Country villages={count} fields={fields} buildings={homes} lanes={lanes} total={acres/10000:F1} ha checks={checks} errors={fail}");
        Console.WriteLine($"Front doors surveyed={doors}, facing away from street={backwards}");
        Check(doors>0 && backwards==0,"backwards garden entrances");
        Console.WriteLine($"Farmyards fitted={courts} connected={paths}/{doors}");
        Check(courts==doors && paths>doors*.95,"missing rural entries");
        if(fail!=0)throw new Exception("country layout");
    }
}
