using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;

// Exercise both sides of the background city-map handover. No camera,
// Unity clock or retained stage output participates in the reconstruction.
internal static class CityUpgradeLayoutRegression
{
    const int Steps=CityUpgradeSchedule.Steps;
    sealed class Land : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }

    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException("Upgrade geometry: "+message);
    }

    static IEnumerable<CityBuilding> Houses(CityLayout layout)=>layout.Lots.SelectMany(l=>l.Buildings);

    static (CityGrowth city,CityLayout layout) Plan(int era,int population,bool capital=false,bool village=false)
    {
        var site=new CitySite{Seed=37,Form=CityForm.Grid,HalfExtent=920,Terrain=new Land(),
            FoundingScale=capital?1.5:1,IsCapital=capital,RuralStage=village?1:-1,
            Trade=village?CountryTrade.Forest:CountryTrade.None,RuralYears=village?96:0};
        site.AddTrunks(.04,Math.PI*.5,Math.PI,Math.PI*1.5);
        if(era>=4)site.PassengerCorridors=new[]{new CityPoint(0,2100)};
        var city=new CityGrowth(site);
        if(!village)
        {
            int[] populations={170,670,1800,4500,8600};
            for(int n=0;n<era;n++)city.Grow(n,populations[n]);
        }
        city.Grow(era,population);
        var layout=CityLayout.Build(city);
        layout.FinishApproaches(city);
        return (city,layout);
    }

    static (CityGrowth city,CityLayout layout) Vacant()=>
        (new CityGrowth(new CitySite {Terrain=new Land(),HalfExtent=920,Seed=37}){Era=0},new CityLayout());

    static (CityGrowth city,CityLayout layout) Block(bool next,bool reverse=false)
    {
        var stage=Vacant();var graph=stage.city.Graph;
        stage.city.Era=5;
        graph.Insert(new CityPoint(-115,0),new CityPoint(115,0),StreetClass.Street,5);
        int x=next?0:-48;
        graph.Insert(new CityPoint(x,-100),new CityPoint(x,100),StreetClass.Arterial,5);
        CityBuilding House(int x,int y,int floors=1)
        {
            var p=new CityPoint(x,y);var u=new CityPoint(1,0);
            var b=new CityBuilding{Kind=CityBuildingKind.House,Centre=p,Width=12,Depth=10,Axis=u,
                Footprint=CityGeometry.Quad(p,u,6,5),Storeys=floors};
            var lot=new CityLot{Outline=new List<CityPoint>(b.Footprint),Zone=CityZone.Old};
            lot.Buildings.Add(b);stage.layout.Lots.Add(lot);return b;
        }
        House(30,30);
        House(72,24,next?5:1);
        House(next?-48:0,-40);
        var paid=House(25,-28);paid.ContractIndex=4;paid.Construction=2;
        var grant=House(54,-28);grant.DistrictWorks=true;grant.Construction=3;
        var facility=House(83,-28);facility.Kind=CityBuildingKind.Academy;
        facility.Facility=new CityFacility(facility.Kind,1,1);
        stage.layout.Facilities.Add(facility);
        if(reverse)stage.layout.Lots.Reverse();
        return stage;
    }

    sealed class SmallIsland : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>Math.Abs(x)>93 || Math.Abs(y)>55;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>IsWater(x,y);
    }

    static void CheckIslandCharter()
    {
        var core=new[]{CityBuildingKind.TownCentre,CityBuildingKind.FarmGranary,CityBuildingKind.TimberYard,
            CityBuildingKind.TradeMarket,CityBuildingKind.Academy};
        var grants=core.Select(k=>new CityFacility(k)).ToArray();
        var deeds=new Dictionary<CityBuildingKind,CityBuilding>();
        for(int era=0;era<=5;era++)
        {
            var site=new CitySite{Seed=274,Form=CityForm.Grid,HalfExtent=era==0?720:1200,
                Terrain=new SmallIsland(),IsCapital=true,FoundingSizes=CitySizes.Default};
            site.AddTrunks(.02,1.64,3.20,4.77);
            var city=new CityGrowth(site);
            for(int e=0;e<=era;e++)city.Grow(e,new[]{600,1800,6000,9000,12500,23000}[e]);
            var layout=CityLayout.Build(city,null,grants);
            layout.FinishApproaches(city);
            foreach(var kind in core)
            {
                var b=layout.Facilities.SingleOrDefault(p=>p.Kind==kind);
                if(b==null && deeds.TryGetValue(kind,out var lost))
                    Console.WriteLine($"Lost E{era} {kind} at {lost.Centre} road={CityLayout.OnRoad(city.Graph,lost.Footprint)} wall={CityLayout.OnWall(city,lost.Footprint)}");
                Check(b!=null,$"island E{era} no {kind}");
                if(era==0)deeds.Add(kind,b);
                var original=deeds[kind];
                Check(b.Centre.Equals(original.Centre) && b.Footprint.SequenceEqual(original.Footprint) &&
                    !CityLayout.OnRoad(city.Graph,b.Footprint) && !CityLayout.OnWall(city,b.Footprint) &&
                    b.Footprint.All(p=>!site.Terrain.IsWater(p.X,p.Y)),
                    $"island E{era} {kind} {original.Centre}->{b.Centre}");
            }
        }
        Console.WriteLine("Island 186x110: 5 civic plots in 6 eras");
    }

    // A demolished rampart has room for an avenue on three sides. The
    // fourth side passes an occupied timber yard, 8.7 m from the centreline.
    static void CheckWalledFrontage()
    {
        var (city,_)=Vacant();
        city.Era=3;
        var graph=city.Graph;
        graph.PlanEra=3;
        var ring=new List<CityPoint>{new(-105,-94),new(-105,94),new(105,94),new(105,-94)};
        var fp=CityGeometry.Quad(new CityPoint(-125.2,0),new CityPoint(0,1),13.5,11.5);
        graph.Reserves=new CityParcelIndex();
        graph.Reserves.Add(fp);
        for(int i=0;i<ring.Count;i++)
            graph.Insert(ring[i],ring[(i+1)%ring.Count],StreetClass.Street,2);
        city.Walls.Add(new CityWall{Era=2,RingStreet=ring,Outline=ring});
        Check(!CityLayout.OnRoad(graph,fp),"original ring overlaps the workshop");
        city.Grow(4,9500);
        Check(!CityLayout.OnRoad(graph,fp),"widened wall road displaced the workshop");
        Check(graph.Edges.Any(e=>e.Alive && e.Era==2 && e.Class==StreetClass.Street &&
            CityGeometry.SegmentDistance(new CityPoint(-105,0),graph.PA(e),graph.PB(e),out _) < .01),
            "narrow ring lost its right of way");
        Check(graph.Edges.Any(e=>e.Alive && e.Era==2 && e.Class==StreetClass.Arterial),
            "empty ring frontages did not develop");
    }

    static void CheckOldAddresses()
    {
        var grant=new[]{new CityFacility(CityBuildingKind.TownCentre),new CityFacility(CityBuildingKind.FarmGranary),
            new CityFacility(CityBuildingKind.TimberYard),new CityFacility(CityBuildingKind.TradeMarket,localLot:4),
            new CityFacility(CityBuildingKind.Watchtower,localLot:5),new CityFacility(CityBuildingKind.House,localLot:6),
            new CityFacility(CityBuildingKind.House,localLot:7),new CityFacility(CityBuildingKind.Academy)};
        int measured=0,preserved=0,renewed=0;
        foreach(var form in new[]{CityForm.Grid,CityForm.Radial,CityForm.Organic})
        {
            (CityGrowth city,CityLayout layout) Build(int era,int count,bool capital=true,bool? original=null)
            {
                var site=new CitySite{Seed=274,Form=form,HalfExtent=era==0?720:1200,Terrain=new Land(),
                    IsCapital=capital,FoundingSizes=CitySizes.Default};
                if(original.HasValue)
                {
                    site.CapitalPlot=original.Value;
                    site.FoundingScale=original.Value?2.5:1;
                }
                site.AddTrunks(.02,1.64,3.20,4.77);
                var city=new CityGrowth(site);
                for(int e=0;e<=era;e++)city.Grow(e,new[]{600,1800,6000,9000,12500,23000}[e]);
                var layout=CityLayout.Build(city,null,grant.Take(count).Reverse().ToArray());
                layout.FinishApproaches(city);
                return (city,layout);
            }
            // Replay both losing and gaining a court from the same deed.
            // The institution can change function, never its doors or streets.
            foreach(bool original in new[]{true,false})
            foreach(int age in new[]{2,5})
            {
                var a=Build(age,grant.Length,original,original);
                var b=Build(age,grant.Length,!original,original);
                var palace=Houses(original?a.layout:b.layout).Single(h=>h.Kind==CityBuildingKind.Palace);
                var hall=(original?b.layout:a.layout).Lots.Where(l=>l.Zone==CityZone.Palace).SelectMany(l=>l.Buildings)
                    .FirstOrDefault(h=>h.Kind==CityBuildingKind.Hall && h.Centre.Equals(palace.Centre));
                Check(hall!=null && hall.Axis.Equals(palace.Axis) && hall.Footprint.SequenceEqual(palace.Footprint),
                    $"{form} E{age} council and royal plots disagree at {palace.Centre}");
                Check(a.city.Graph.Encode().SequenceEqual(b.city.Graph.Encode()) &&
                    a.city.Walls.SelectMany(w=>w.Outline).SequenceEqual(b.city.Walls.SelectMany(w=>w.Outline)) &&
                    a.city.Walls.SelectMany(w=>w.Gates).SequenceEqual(b.city.Walls.SelectMany(w=>w.Gates)),
                    $"{form} E{age} change of court altered a street, wall or gate");
            }
            var founded=Build(0,grant.Length);
            Check(founded.layout.Facilities.Count==grant.Length,"incomplete civic address fixture");
            Check(Build(0,3).city.Graph.Encode().SequenceEqual(founded.city.Graph.Encode()),"a municipal permit altered the operating graph");
            var prior=Houses(founded.layout).Where(b=>b.Kind==CityBuildingKind.Longhouse).ToArray();
            var homesites=Houses(founded.layout).Where(b=>b.Kind==CityBuildingKind.Hut || b.Kind==CityBuildingKind.House).ToArray();
            Check(homesites.Length>3,"no original homes");
            CityBuilding seat=null;
            bool Circle(CityGrowth town)=>town.Graph.Edges.Any(e=>e.Alive && e.Era==0 && e.Class==StreetClass.Lane &&
                (town.Graph.PA(e)-town.Site.Centre).Length<founded.city.StockadeRadius*.8 &&
                (town.Graph.PB(e)-town.Site.Centre).Length<founded.city.StockadeRadius*.8);
            Check(Circle(founded.city),"missing stockade lanes");
            for(int era=1;era<=5;era++)
            {
                var (city,chart)=Build(era,grant.Length);
                Check(Circle(city)==(era<2),$"{form} E{era} obsolete stockade rings outlived the street survey");
                foreach(var b in founded.layout.Facilities)
                {
                    if(b.Kind==CityBuildingKind.House)continue;
                    var current=chart.Facilities.SingleOrDefault(n=>n.Kind==b.Kind && n.Facility.LocalLot==b.Facility.LocalLot);
                    Check(current!=null && current.Centre.Equals(b.Centre) && current.Axis.Equals(b.Axis) &&
                        current.Footprint.SequenceEqual(b.Footprint),$"{form} E{era} {b.Kind} relocated {b.Centre} to {current?.Centre}");
                    Check(!CityLayout.OnRoad(city.Graph,b.Footprint) && !CityLayout.OnWall(city,b.Footprint),"paving at the old door");
                    measured++;
                }
                var homes=Houses(chart).ToArray();
                if(era>=2)
                {
                    var palace=homes.SingleOrDefault(b=>b.Kind==CityBuildingKind.Palace);
                    seat??=palace;
                    Check(palace!=null && palace.Centre.Equals(seat.Centre) && palace.Axis.Equals(seat.Axis) &&
                        seat.Footprint.SequenceEqual(palace.Footprint),$"{form} E{era} charter seat moved {seat?.Centre} -> {palace?.Centre}");
                    int replaced=homesites.Count(b=>!homes.Any(n=>n.Kind==b.Kind && n.Centre.Equals(b.Centre)));
                    Check(replaced>homesites.Length/2,"private cottages were chartered as civic sites");
                    renewed+=replaced;
                }
                int remaining=prior.Count(b=>homes.Any(n=>n.Kind==b.Kind && n.Centre.Equals(b.Centre) &&
                    n.Axis.Equals(b.Axis) && n.Footprint.SequenceEqual(b.Footprint)));
                Check(remaining==prior.Length,$"{form} E{era}: council houses {remaining}/{prior.Length}");
                preserved+=remaining;
                foreach(var p in prior)
                    Check(!CityLayout.OnRoad(city.Graph,p.Footprint) && !CityLayout.OnWall(city,p.Footprint),"street under a founding roof");
                if(era==5)
                {
                    var fewer=Build(era,3);
                    Check(fewer.city.Graph.Encode().SequenceEqual(city.Graph.Encode()),"a later permit moved existing streets");
                    foreach(var b in fewer.layout.Facilities)
                        Check(chart.Facilities.Any(n=>n.Kind==b.Kind && n.Centre.Equals(b.Centre)),"later permit moved another institution");
                }
            }
        }
        Console.WriteLine($"Fixed civic addresses {measured}, councils {preserved}, private conversions {renewed}, 3 forms x 5 periods");
    }

    static void CheckWallOrders()
    {
        (CityGrowth city,CityLayout layout) Ward(int span,byte tier)
        {
            var w=Vacant();w.city.Era=tier;
            w.city.Graph.Insert(new CityPoint(-135,0),new CityPoint(135,0),StreetClass.Street,tier);
            w.city.Graph.Insert(new CityPoint(0,-135),new CityPoint(0,135),StreetClass.Lane,tier);
            w.city.Walls.Add(new CityWall{Era=tier,Outline=new List<CityPoint>{
                new(-span,-span),new(span-11,-span),new(span,-span+11),new(span,span),
                new(-span,span),new(-span,21),new(-span,-35)}});
            return w;
        }
        var before=Ward(52,0);var after=Ward(94,2);var same=Ward(52,0);
        var old=CityStreetWallPlan.Build(before.city).Single();
        var next=CityStreetWallPlan.Build(after.city).Single();
        Check(old.Portals.Count>=2 && next.Portals.Count>=2,"missing gate fixture");
        var from=before.city.Graph.Encode();var to=after.city.Graph.Encode();
        foreach(int ticks in new[]{Steps,Steps*4})
        {
            var seen=new Dictionary<CityPoint,(long job,float height,int courses)>();
            var jobs=new HashSet<long>();
            int open=CityLayout.OpenUpgradeRoadsAt(ticks);
            for(int day=1;day<ticks;day++)
            {
                var stage=CityLayout.StageUpgrade(before.city,before.layout,after.city,after.layout,day,ticks);
                Check(stage.city.Graph.Encode().SequenceEqual(day<open?from:to),"wall work changed road access");
                var retained=CityLayout.StageUpgrade(before.city,before.layout,same.city,same.layout,day,ticks);
                Check(retained.layout.WallWorks.Count==0,"an identical wall was demolished");
                bool removing=day<open;
                var ring=removing?old:next;
                foreach(var s in ring.Spans)if(s.Gate<0)Visit(s.Centre,false);
                foreach(var g in ring.Portals)Visit(g.Centre,true);
                void Visit(CityPoint location,bool gate)
                {
                    var work=stage.layout.WallAt(location);
                    float height=work.Height;
                    bool first=!seen.TryGetValue(location,out var prior);
                    if(first)prior=(0,removing?1f:0f,0);
                    Check(height>0 && height<=1 && (removing?height<=prior.height:height>=prior.height),
                        "a wall course reversed or disappeared before acceptance");
                    var b=work.Order;
                    if(b!=null)
                    {
                        Check(work.Gate==gate && b.UpgradeJob>0 && b.Demolishing==removing &&
                            b.Centre.Equals(location) && b.Construction is >=1 and <=3 &&
                            !Houses(stage.layout).Contains(b),"mason job changed the occupied lot census");
                        if(prior.job==0)Check(jobs.Add(b.UpgradeJob),"two wall crews shared a job");
                        else Check(prior.job==b.UpgradeJob,"wall job changed within one contract");
                        prior.job=b.UpgradeJob;
                        prior.courses|=1<<b.Construction;
                    }
                    if(day==open-1 || day==ticks-1)
                        Check(prior.courses==14 && (removing?height<=.14f:height>=.96f),
                            "wall or tower skipped its paid courses");
                    seen[location]=(prior.job,height,prior.courses);
                }
            }
            Check(jobs.Count>old.Portals.Count+next.Portals.Count,"no crews on the curtain");
            Console.WriteLine($"Wall works {ticks} shifts {jobs.Count} jobs on two rings, {old.Portals.Count+next.Portals.Count} gatehouses");
        }
        Check(Houses(after.layout).Count()==0 && Houses(before.layout).Count()==0,"source survey gained proxies");
        for(int level=1;level<=3;level++)
        for(int section=0;section<20;section++)
        {
            var chart=new CityLayout();
            long job=7000+level*20+section;
            chart.BindFortification(after.city,new CityFortificationOrder(level,level-1,section,.5f,job,true));
            var hands=chart.WallWorks.Values.Where(w=>w.Order!=null).ToArray();
            Check(hands.Length==1 && hands[0].Fortifying && hands[0].Order.UpgradeJob==0 &&
                chart.Fortification.Job==job && chart.Fortification.Section==section,
                "one funded hand must have a single reachable wall address");
            foreach(var s in next.Spans)if(s.Gate<0)
            {
                var slice=chart.WallAt(s.Centre);
                if(level==1 && s.Section>section)Check(slice.Height<.15f,"whole ring on first hammer");
                if(s.Section<section)Check(slice.Height>=.99f,"a finished section got dismantled");
                if(level>=2 && s.Section>=section)Check(slice.Height>=.42f,"a wall vanished on reinforcement");
            }
            var historic=new CityLayout();
            historic.BindFortification(after.city,new CityFortificationOrder(level,level-1,section,.3f,job,false));
            Check(next.Spans.Where(s=>s.Gate<0).All(s=>historic.WallAt(s.Centre).Height>=.70f),
                "stone city downgraded to a log fence during a repair");
        }
    }

    static void CheckCottageRenewal()
    {
        (CityGrowth city,CityLayout layout) Permit(int x)
        {
            var plan=Vacant();
            var p=new CityPoint(x,20);var u=new CityPoint(1,0);
            var home=new CityBuilding{Centre=p,Axis=u,Width=14,Depth=11,
                Footprint=CityGeometry.Quad(p,u,7,5.5),Storeys=1,Kind=CityBuildingKind.House,
                Facility=new CityFacility(CityBuildingKind.House,localLot:6)};
            var lot=new CityLot{Outline=home.Footprint.ToList(),Zone=CityZone.Old};
            lot.Buildings.Add(home);
            plan.layout.Lots.Add(lot);
            plan.layout.Facilities.Add(home);
            return plan;
        }
        var old=Permit(-36);var next=Permit(46);
        foreach(int ticks in new[]{Steps,Steps*4})
        {
            var demolition=new HashSet<int>();var construction=new HashSet<int>();
            bool cleared=false;
            for(int i=0;i<=ticks;i++)
            {
                var sheet=CityLayout.StageUpgrade(old.city,old.layout,next.city,next.layout,i,ticks).layout;
                var homes=Houses(sheet).ToArray();
                Check(homes.Length<=1,"both addresses occupied by one paid cottage");
                Check(sheet.Facilities.SequenceEqual(homes.Where(b=>b.Facility!=null)),"retired cottage still painted");
                if(homes.Length==0){cleared=true;continue;}
                var b=homes[0];
                if(b.Centre.X<0)
                {
                    Check(!cleared && construction.Count==0,"old cottage reappeared during redevelopment");
                    if(b.Demolishing)demolition.Add(b.Construction);
                }
                else
                {
                    Check(demolition.Count==3,"a local cottage jumped without demolition");
                    if(b.UpgradeJob!=0)construction.Add(b.Construction);
                    else Check(construction.Count==3,"replacement cottage appeared finished");
                }
            }
            Check(construction.Count==3 && old.layout.Facilities[0].UpgradeJob==0 &&
                next.layout.Facilities[0].UpgradeJob==0,"new cottage never built or early ledger modified");
        }
    }

    static void CheckFieldClearance()
    {
        var old=Block(false);var next=Block(true);
        CityLot Crop(int x,int y)
        {
            var lot=new CityLot{Zone=CityZone.Field,Outline=CityGeometry.Quad(
                new CityPoint(x,y),new CityPoint(1,0),10,10).ToList()};
            old.layout.Lots.Add(lot);
            return lot;
        }
        var affected=Crop(0,-76);var neighbour=Crop(35,-76);
        var outline=affected.Outline.ToArray();
        int cleared=0;
        foreach(int ticks in new[]{Steps,Steps*4,Steps*5})
        {
            bool started=false;
            int active=0;
            for(int i=1;i<CityLayout.OpenUpgradeRoadsAt(ticks);i++)
            {
                var view=CityLayout.StageUpgrade(old.city,old.layout,next.city,next.layout,i,ticks);
                bool grading=view.layout.UpgradeRoads.Any(r=>CityGeometry.TouchesParcel(r.A,r.B,r.HalfWidth,outline));
                Check(!started || grading,"road formation disappeared after the first shift");
                if(grading){started=true;cleared++;}else active++;
                Check(view.layout.Lots.Contains(affected)!=grading,$"field not retired on the grading shift {i}/{ticks}");
                Check(view.layout.Lots.Contains(neighbour),"road gang cleared an adjacent farm");
            }
            Check(started && active>0 && old.layout.Lots.Contains(affected) && affected.Outline.SequenceEqual(outline),
                "road clearance mutated the prior ledger or retired the whole district on day one");
        }
        Console.WriteLine($"Road clearance {cleared} graded shifts with adjacent crops intact");
    }

    static void CheckBlock()
    {
        var old=Block(false);var next=Block(true);
        var back=Block(false,true);var front=Block(true,true);
        var courses=new List<int>();
        var removal=new List<int>();
        var prints=new HashSet<int>();
        int works=0;
        for(int step=0;step<=Steps;step++)
        {
            var phase=CityLayout.StageUpgrade(old.city,old.layout,next.city,next.layout,step,Steps);
            var replay=CityLayout.StageUpgrade(back.city,back.layout,front.city,front.layout,step,Steps);
            var visible=Houses(phase.layout).ToArray();
            var jobs=visible.Select(b=>b.UpgradeJob).OrderBy(k=>k);
            Check(jobs.SequenceEqual(Houses(replay.layout).Select(b=>b.UpgradeJob).OrderBy(k=>k)),
                "reordered lots changed job numbers");
            Check(visible.Single(b=>b.Centre.Equals(new CityPoint(30,30))).UpgradeJob==0,"untouched house under construction");
            var sale=visible.Single(b=>b.ContractIndex==4);
            var grant=visible.Single(b=>b.DistrictWorks);
            var school=visible.Single(b=>b.Facility!=null);
            Check(sale.UpgradeJob==0 && sale.Construction==2 && grant.UpgradeJob==0 && grant.Construction==3 &&
                school.UpgradeJob==0 && school.Facility.Construction==1 && phase.layout.Facilities.Single()==school,
                "a paid contract, district order or public facility was duplicated");
            foreach(var b in visible)
                Check(!CityLayout.OnRoad(phase.city.Graph,b.Footprint),"street under a house or site");
            Check(!visible.Any(b=>b.Centre.X==-48 && step<10 || b.Centre.X==0 && step>=10),
                "road swap cut through an occupied address");
            var lot=visible.Where(b=>b.Centre.Equals(new CityPoint(72,24))).ToList();
            Check(lot.Count<=1,"an extra storey appeared inside the old roof");
            foreach(var b in lot)
                if(b.UpgradeJob!=0)(b.Demolishing?removal:courses).Add(b.Construction);
            foreach(var road in phase.layout.UpgradeRoads)
            {
                Check(road.Kind==StreetClass.Arterial && road.UpgradeJob>0,"resurfaced an unchanged split street");
                works++;
            }
            var img=CityMapRaster.Render(phase.city,phase.layout,192,125,true);
            int hash=17;
            foreach(byte value in img)hash=unchecked(hash*31+value);
            prints.Add(hash);
        }
        Check(removal.SequenceEqual(new[]{1,2,3}) && courses.SequenceEqual(courses.OrderBy(x=>x)) &&
            courses.Distinct().SequenceEqual(removal) && courses.Count>3,"in-place demolition and extended rebuild");
        Check(prints.Count>=9 && works>0,"stagnant map or missing civil works");
        Console.WriteLine($"Upgrade block {prints.Count} distinct maps, {works} road observations, in-place 3+3 courses");
    }

    static void CheckSeries(string name,(CityGrowth city,CityLayout layout) old,
        (CityGrowth city,CityLayout layout) next,bool rail=false)
    {
        var start=old.city.Graph.Encode();var end=next.city.Graph.Encode();
        var from=Houses(old.layout).ToArray();var to=Houses(next.layout).ToArray();
        var prior=new HashSet<CityPoint[]>(from.Select(b=>b.Footprint));
        var destination=new HashSet<CityPoint[]>(to.Select(b=>b.Footprint));
        var original=from.Concat(to).Select(b=>(b,b.Construction,b.Demolishing,b.UpgradeJob)).ToList();
        var progress=new Dictionary<long,(int step,int stage,bool removing)>();
        var grading=new Dictionary<long,int>();
        int distinct=0,build=0,remove=0,ready=0;
        var idle=new HashSet<int>();
        for(int step=0;step<=Steps;step++)
        {
            var phase=CityLayout.StageUpgrade(old.city,old.layout,next.city,next.layout,step,Steps);
            var source=step<10?old:next;
            Check(ReferenceEquals(phase.city,source.city) &&
                  phase.layout.Bridges.SequenceEqual(source.layout.Bridges),name+" detached access or wrong deck IDs");
            if(step==0 || step==Steps)
                Check(ReferenceEquals(phase.layout,source.layout),name+" endpoint differs from the surveyed plan");
            if(rail)Check((phase.city.PassengerTerminal!=null)==(step>=10),name+" station entered service before its track");
            var visible=Houses(phase.layout).ToArray();
            var local=new CityParcelIndex();var occupied=new CityParcelIndex();
            var where=step<10?prior:destination;
            var positions=new HashSet<long>();
            foreach(var b in visible)
            {
                if(where.Contains(b.Footprint))local.Add(b.Footprint);
                occupied.Add(b.Footprint);
                if(b.UpgradeJob==0)continue;
                Check(b.UpgradeJob>0 && positions.Add(b.UpgradeJob) && b.Construction is >=1 and <=3,
                    name+" duplicate or invalid active building order");
                Check((b.Demolishing?prior:destination).Contains(b.Footprint),name+" construction without an address");
                bool active=progress.TryGetValue(b.UpgradeJob,out var previous);
                Check(!active?b.Construction==1:previous.step==step-1 && previous.stage==b.Construction-1 &&
                    previous.removing==b.Demolishing,name+" repeated or skipped construction course");
                progress[b.UpgradeJob]=(step,b.Construction,b.Demolishing);
                if(!active){if(b.Demolishing)remove++;else build++;}
            }
            foreach(var b in visible)
                if(!where.Contains(b.Footprint))
                {
                    Check(!local.Occupies(b.Footprint),name+" old and new roofs overlap");
                    Check(!CityLayout.OnRoad(phase.city.Graph,b.Footprint),name+" imported roof on current road");
                }
            if(step>=10)Check(phase.layout.UpgradeRoads.Count==0,name+" road works after opening");
            foreach(var road in phase.layout.UpgradeRoads)
            {
                Check(positions.Add(road.UpgradeJob) && road.Progress is >0 and <100 &&
                    (!grading.TryGetValue(road.UpgradeJob,out int was) || road.Progress>was),name+" stalled or duplicate road order");
                Check(!occupied.BlocksApproach(road.A,road.B,road.HalfWidth),name+" road under a standing roof");
                grading[road.UpgradeJob]=road.Progress;
            }
            int delivered=visible.Count(b=>destination.Contains(b.Footprint) && b.Construction==0);
            Check(step<10 || delivered>=ready,name+" delivered dwelling disappeared");
            if(step>=10)ready=delivered;
            if(positions.Count>0)distinct++;else idle.Add(step);
        }
        Check(progress.Values.All(p=>p.stage==3) && build>0 && distinct==Steps-1,name+" no progressive building handover");
        Check(start.SequenceEqual(old.city.Graph.Encode()) && end.SequenceEqual(next.city.Graph.Encode()) &&
            Houses(old.layout).SequenceEqual(from) && Houses(next.layout).SequenceEqual(to) &&
            original.All(o=>o.b.Construction==o.Construction && o.b.UpgradeJob==o.UpgradeJob &&
                o.b.Demolishing==o.Demolishing),name+" altered a cached survey");
        Console.WriteLine($"Upgrade {name}: {from.Length}->{to.Length} homes, start={build} removal={remove} streets={grading.Count} "+
            $"working={distinct} idle={string.Join(",",idle)}");
    }

    static void CheckSmallTenders()
    {
        var old=Vacant();var next=Vacant();
        var p=new CityPoint(0,21);var axis=new CityPoint(1,0);
        var house=new CityBuilding{Kind=CityBuildingKind.House,Centre=p,Width=12,Depth=10,Axis=axis,
            Footprint=CityGeometry.Quad(p,axis,6,5)};
        var lot=new CityLot{Zone=CityZone.Old,Outline=house.Footprint.ToList()};
        lot.Buildings.Add(house);next.layout.Lots.Add(lot);
        foreach(int count in new[]{Steps,96,120,Steps})
        {
            float prior=-1;
            for(int day=1;day<count;day++)
            {
                var stage=CityLayout.StageUpgrade(old.city,old.layout,next.city,next.layout,day,count);
                var b=Houses(stage.layout).Single();
                float fraction=b.UpgradeProgress((day+.5f)/count);
                Check(b.UpgradeJob>0 && b.Construction==1+(day-1)*3/(count-1) &&
                    fraction>prior && fraction<1,"single cottage finished between deliveries or repeated a shift");
                prior=fraction;
                Check(ReferenceEquals(stage.city,day<CityLayout.OpenUpgradeRoadsAt(count)?old.city:next.city),
                    "fine clock changed the street handover");
            }
            var final=CityLayout.StageUpgrade(old.city,old.layout,next.city,next.layout,count,count);
            Check(Houses(final.layout).Single()==house && house.Construction==0,"single cottage not delivered");
        }

        var radial=Vacant();
        foreach(int sign in new[]{-1,1})
        {
            var a=new CityPoint(23.47,-9.72)*sign;var b=new CityPoint(24.92,-4.96)*sign;
            radial.city.Graph.Insert(a,b,StreetClass.Lane,1);
        }
        var graph=radial.city.Graph;
        var first=graph.Edges.First(e=>e.Alive);
        graph.Edges.Add(new StreetEdge{Id=graph.Edges.Count,A=first.B,B=first.A,Class=first.Class});
        var roads=CityLayout.StageUpgrade(old.city,old.layout,radial.city,radial.layout,9,Steps).layout.UpgradeRoads;
        Check(roads.Count==2 && roads.Select(r=>r.UpgradeJob).Distinct().Count()==2 &&
            roads.All(r=>(r.GradedEnd-r.B).Length<1e-6),"opposite radial streets shared one crew address or duplicate chords were billed twice");
        Console.WriteLine("Upgrade single cottage 23/95/119 paid shifts, mirrored road orders distinct");
    }

    static void CheckFacilities()
    {
        var town=Vacant();var axis=new CityPoint(1,0);
        int count=0;
        foreach(var kind in new[]{CityBuildingKind.FishingDock,CityBuildingKind.NavalDockyard,
            CityBuildingKind.Quarry,CityBuildingKind.IronMine,CityBuildingKind.GoldMine,CityBuildingKind.Academy,
            CityBuildingKind.Barracks,CityBuildingKind.ArcheryRange,CityBuildingKind.StableFactory,
            CityBuildingKind.SiegeFoundry,CityBuildingKind.Airbase,CityBuildingKind.FishingBoat})
        foreach(bool detail in new[]{false,true})
        {
            var size=CityFacility.Size(kind);
            int px=detail?256:80;
            var b=new CityBuilding{Kind=kind,Axis=axis,Width=size.width,Depth=size.depth,
                Footprint=CityGeometry.Quad(default,axis,size.width*.5+.5,size.depth*.5+.5)};
            byte[] Print(int tier,int stage)
            {
                b.Facility=new CityFacility(kind,tier,stage);
                return CityMapRaster.Render(town.city,town.layout,px,40,detail,outpost:b);
            }
            var phases=new List<byte[]>();
            int prior=0;
            foreach(int stage in new[]{1,2,3,0})
            {
                var rgba=Print(1,stage);
                int covered=0;
                for(int i=3;i<rgba.Length;i+=4)
                    if(rgba[i]>0)covered++;
                Check(covered>0,"empty facility "+kind);
                if(kind==CityBuildingKind.FishingBoat)
                    Check(phases.All(p=>p.SequenceEqual(rgba)),"boat borrowed a dock's scaffolding");
                else
                    Check(!phases.Any(p=>p.SequenceEqual(rgba)),"indistinct delivery "+kind+" stage "+stage);
                if(kind==CityBuildingKind.FishingDock)
                {
                    Check(covered>prior,$"quay shortened during fitting out at {px}px stage {stage} ({prior} to {covered})");
                    Check(rgba[((px/2)*px+px/2)*4+3]==0,"quay closed its channel");
                    prior=covered;
                }
                phases.Add(rgba);
            }
            if(kind==CityBuildingKind.Academy)
            {
                var original=Print(1,0);var second=Print(2,0);var third=Print(3,0);
                Check(!original.SequenceEqual(second) && !third.SequenceEqual(second) &&
                    !Print(2,1).SequenceEqual(Print(1,1)),"academy extension erased delivered wings");
            }
            count++;
        }
        Console.WriteLine($"Upgrade facilities {count} near and distant series, three deliveries, clear berth, vessel unchanged");
    }

    sealed class Extension : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>x>=120 && x<150;
        public bool IsSteep(double x,double y)=>x>=160;
        public bool StopRoad(double x,double y)=>IsWater(x,y) || IsSteep(x,y);
    }

    static void CheckExtension()
    {
        // The old survey clipped all land beyond 60 m. The approved
        // district has a new dry plot, a river and an unowned hillside.
        var previous=new CityGrowth(new CitySite{Terrain=new Land(),HalfExtent=60}){Era=0};
        var target=new CityGrowth(new CitySite{Terrain=new Extension(),HalfExtent=240}){Era=5};
        target.Graph.Insert(new CityPoint(0,0),new CityPoint(98,0),StreetClass.Street,5);
        var old=new CityLayout();var next=new CityLayout();
        next.Ground.Add(CityGeometry.Quad(new CityPoint(117,36),new CityPoint(1,0),68,20).ToList());
        int phase9=0;
        foreach(int step in new[]{0,9,10})
        {
            var frame=CityLayout.StageUpgrade(previous,old,target,next,step,Steps);
            var map=CityMapRaster.Render(frame.city,frame.layout,400,200,true);
            int Alpha(int x)=>map[(236*400+200+x)*4+3];
            Check(Alpha(132)==0 && Alpha(172)==0,"grading spilled onto water or an unowned hillside");
            if(step==0)Check(Alpha(90)==0,"unfunded extension appeared on the map");
            if(step==9){phase9=Alpha(90);Check(phase9>70,"old district clipped an approved roadbed");}
            if(step==10)Check(Alpha(90)==phase9,"ground first appeared on opening day");
        }
    }

    static void CheckStation((CityGrowth city,CityLayout layout) old,(CityGrowth city,CityLayout layout) target)
    {
        var prior=new UrbanSurvey(37,3,12,-1,4500,-1,0,CountryTrade.None,CityForm.Grid,false);
        var next=new UrbanSurvey(37,4,16,-1,8600,-1,0,CountryTrade.None,CityForm.Grid,false);
        var order=new CityUpgradeSchedule(prior);
        order.Request(next);
        long job=0;
        var stages=new List<int>();var images=new HashSet<int>();
        var rails=new Dictionary<long,int>();
        var stop=target.city.PassengerTerminal;
        Check(stop!=null,"station test requires a planned stop");
        for(int phase=0;phase<=CityLayout.OpenUpgradeRoads;phase++)
        {
            var frame=CityLayout.StageUpgrade(old.city,old.layout,target.city,target.layout,phase,Steps,prior,next);
            var layout=frame.layout;
            if(phase>0)Check(layout.MatchesUpgrade(order),"lost the active survey identity");
            var track=layout.UpgradeRoads.Where(r=>r.Kind==StreetClass.Rail);
            foreach(var r in track)
            {
                rails.TryGetValue(r.UpgradeJob,out int seen);
                int course=r.Progress<34?1:r.Progress<67?2:4;
                Check((r.SteelFraction>0)==(course==4) && r.SteelFraction<=1,"floating or incomplete rails");
                rails[r.UpgradeJob]=seen|course;
            }
            var b=layout.UpgradeStation;
            if(phase<6 || phase>=CityLayout.OpenUpgradeRoads)
            {
                Check(b==null && layout.UpgradeTerminal==null,"stale building order after station handover");
                continue;
            }
            Check(b!=null && layout.UpgradeTerminal==stop && b.UpgradeJob>0,"missing station works");
            if(job==0)job=b.UpgradeJob;
            Check(job==b.UpgradeJob && b.UpgradeActive(phase) && !b.UpgradeActive(10) &&
                frame.city.PassengerTerminal==null && !Houses(layout).Contains(b),"premature station service or lost crew");
            Check(!CityLayout.OnRoad(frame.city.Graph,b.Footprint) &&
                Houses(layout).All(other=>!CityGeometry.ConvexOverlap(other.Footprint,b.Footprint)) &&
                b.Footprint.All(q=>CityGeometry.Contains(stop.Plot,q)),"station project outside plot or over road");
            stages.Add(b.Construction);
            var layer=CityMapRaster.Render(frame.city,layout,160,23,true,windowCentre:b.Centre);
            int hash=0;foreach(byte colour in layer)hash=unchecked(hash*31+colour);
            images.Add(hash);
        }
        Check(stages.SequenceEqual(new[]{1,1,2,3}) && images.Count>=3,"missing station course or unchanging map");
        Check(rails.Count>0 && rails.Values.All(n=>n==7),"track skipped ballast, sleepers or steel");
        var replay=CityLayout.StageUpgrade(old.city,old.layout,target.city,target.layout,7,Steps,prior,next);
        order.Advance(order.TotalWork,(w,s)=>true);
        Check(!replay.layout.MatchesUpgrade(order),"completed order received a crew");
        Console.WriteLine($"Upgrade station {rails.Count} track panels with all three lifts, {stages.Count} active shifts");
    }

    internal static void Run()
    {
        CheckWalledFrontage();
        CheckFieldClearance();
        CheckBlock();
        CheckWallOrders();
        CheckOldAddresses();
        CheckIslandCharter();
        CivicWallRegression.Run();
        CheckCottageRenewal();
        CheckExtension();
        CheckFacilities();
        CheckSmallTenders();
        var village=Plan(1,500,village:true);
        var town=Plan(2,1800);
        var expanded=Plan(2,3600);
        var capital=Plan(2,3600,true);
        var walled=Plan(3,4500);
        var railway=Plan(4,8600);
        CheckSeries("settlement",Vacant(),village);
        CheckSeries("village",village,town);
        CheckSeries("expansion",town,expanded);
        CheckSeries("capital",expanded,capital);
        CheckSeries("railway",walled,railway,true);
        CheckStation(walled,railway);
        Console.WriteLine("PASS staged city layouts");
    }
}
