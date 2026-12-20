using System;
using System.Linq;
using System.Collections.Generic;
using Orbis.Flat;

internal static class CityLightRailRegression
{
    sealed class Bend : ICityTerrain
    {
        public bool IsWater(double x,double y) =>
            Math.Abs(y-295-90*Math.Sin((x+1200)/380-3.16)-40*Math.Sin((x+1200)/150+1))<42;
        public bool IsSteep(double x,double y) =>
            (x-750)*(x-750)/(330*330)+(y+640)*(y+640)/(260*260)<1;
    }

    static int checks;
    static void Check(bool ok,string message)
    {
        checks++;
        if(!ok)throw new InvalidOperationException("Light railway "+message);
    }

    static CitySite Site(ulong seed=7,MetropolitanStyle style=MetropolitanStyle.Manhattan)
    {
        var site=new CitySite { Seed=seed,Form=CityForm.Grid,Style=style,
            Terrain=new Bend(),HalfExtent=3600 };
        site.AddTrunks(-Math.PI/2,Math.PI/2,Math.PI,0,Math.PI*.75);
        return site;
    }

    static void Trip(CityLightRail.Line line)
    {
        var run=new CityLightRail.Run(line);
        var coarse=new CityLightRail.Run(line);
        run.Advance(0);
        run.Advance(-.1);
        Check(run.Pause==CityLightRail.Run.Dwell && run.DoorTravel==0,"paused trip advanced");
        int entered=0,left=0,reversed=0;
        for(int i=1;run.Departures<line.Stops.Count*4;i++)
        {
            double old=run.Metres;
            int riders=run.Passengers,dir=run.Direction;
            run.Advance(.1);
            Check(i<100000 && Math.Abs(run.Metres-old)<=1.8 && run.Metres>=CityLightRail.TrainHalf &&
                run.Metres<=line.Length-CityLightRail.TrainHalf,"jump or track overrun");
            Check(!run.Doors || run.Speed==0 && Math.Abs(run.Platform.Distance-run.Metres)<.001,
                "door open on a moving train");
            Check(run.DoorTravel>=0 && run.DoorTravel<=1 && run.Passengers>=0,"invalid door or load");
            if(run.Passengers!=riders)
            {
                Check(run.DoorTravel==1 && Math.Abs(run.Passengers-riders)==2,"passengers outside boarding window");
                if(run.Passengers>riders)entered++;else left++;
            }
            if(dir!=run.Direction)
            {
                reversed++;
                Check(run.Speed<.14,"train reversed outside a terminal");
            }
            if(i%137==0)
            {
                coarse.Advance(13.7);
                Check(Math.Abs(coarse.Metres-run.Metres)<.00001 && Math.Abs(coarse.Travel-run.Travel)<.00001 &&
                    Math.Abs(coarse.DoorTravel-run.DoorTravel)<.00001 && coarse.Passengers==run.Passengers,
                    "speed-up changed timetable");
            }
        }
        Check(reversed>=3 && entered>1 && left>1,"trip never served both directions");
    }

    static void Inspect(CityGrowth city,CityLayout layout)
    {
        bool elevated=city.Era>=5;
        var network=layout.LightRail(city);
        Check(ReferenceEquals(layout.PublishedLightRail,network) &&
            ReferenceEquals(layout.LightRail(city),network),"atlas and street view have different routes");
        Check(network.Lines.Count>0 && network.Lines.Count<=(elevated?3:1),"missing or excess lines");
        var lots=new CityParcelIndex();
        foreach(var lot in layout.Lots)
            foreach(var b in lot.Buildings)lots.Add(b.Footprint);
        var g=city.Graph;
        int transfers=0;
        foreach(var line in network.Lines)
        {
            Check(line.Elevated==elevated && line.Stops.Count>=2 &&
                line.Stations.SequenceEqual(line.Stops.Select(s=>s.Point)),"unmatched atlas stop");
            foreach(var stop in line.Stops)
            {
                Check(CityPoint.Distance(line.At(stop.Distance),stop.Point)<.02 &&
                    !lots.Blocked(stop.Point,stop.Access,1.43) &&
                    !layout.HeritageObstructs(stop.Access,1.5),"access blocked");
                Check(!elevated || network.Occupied(stop.Access,stop.Access,0) &&
                    !g.InPaving(stop.Access,1.81),"lift blocks traffic");
                foreach(int sign in new[]{1,-1})
                {
                    double offset=CityLightRail.PlatformHalf*sign;
                    Check(CityPoint.Distance(line.At(stop.Distance+offset),stop.Point+stop.Along*offset)<.035,
                        "platform over a bend");
                }
                if(stop.Interchange==0)continue;
                transfers++;
                Check(stop.Interchange<=city.Chronicle.Transit.Count &&
                    city.Chronicle.Transit[stop.Interchange-1].Any(p=>CityPoint.Distance(p,stop.Access)<126),
                    "unserved transfer");
            }
            double last=0;
            foreach(double span in line.Supports)
            {
                Check(span>last && span-last<=46,"unsupported span");
                var p=line.At(span);
                foreach(int id in g.EdgesNear(p,p,21))
                {
                    var e=g.Edges[id];
                    if(e.Class==StreetClass.Arterial &&
                        Math.Abs(CityPoint.Dot(line.Along(span),(g.PA(e)-g.PB(e)).Normalized))>.925)continue;
                    Check(CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)>=g.PavedHalfWidth(e.Class)+4.45,
                        "support in a crossing");
                }
                last=span;
            }
            Check(last>0 && line.Length-last<=9,"cantilevered terminus");
            for(double d=0;d<line.Length;d+=1.6)
            {
                var p=line.At(d);
                Check(g.InPaving(p,-4.2) && !city.IsHistoric(p) && !layout.HeritageObstructs(p,4.1) &&
                    !lots.Blocked(p,p,4.1) && !city.Site.Terrain.IsWater(p.X,p.Y),"illegal right of way");
            }
            if(elevated)ValidateSeats(line,g,lots,network,new List<(CityPoint,CityPoint)>(),null);
            Trip(line);
        }
        Check(!elevated || transfers>0,"metro walk unreachable");
        Console.WriteLine($"Light railway era={city.Era} lines={network.Lines.Count} stops={network.Lines.Sum(l=>l.Stops.Count)} transfers={transfers} span={network.Lines.Sum(l=>l.Length):F0}m");
    }

    // A new long suburban corridor must not displace every working
    // interchange. In the same terrain with no subway, advertise none.
    static void TransferCoverage(int[] population)
    {
        int connected=0;
        foreach(var style in new[]{MetropolitanStyle.Manhattan,MetropolitanStyle.CastleRail,
            MetropolitanStyle.Boulevards,MetropolitanStyle.Imperial,MetropolitanStyle.Auto})
        {
            var city=new CityGrowth(Site(5,style));
            for(int era=0;era<population.Length;era++)city.Grow(era,population[era]);
            var layout=CityLayout.Build(city);
            var rail=layout.LightRail(city);
            var occupied=new CityParcelIndex();
            foreach(var lot in layout.Lots)foreach(var b in lot.Buildings)occupied.Add(b.Footprint);
            foreach(var line in rail.Lines)SurveyClearances(city,line,occupied,rail);
            var transit=city.Chronicle.Transit;
            var links=rail.Lines.SelectMany(l=>l.Stops).Where(s=>s.Interchange>0).ToArray();
            Check(rail.Lines.Count>0 && (transit.Count>0)==(style!=MetropolitanStyle.Auto),"fixture "+style);
            Check((links.Length>0)==(transit.Count>0),"interchange coverage "+style);
            foreach(var stop in links)
            {
                Check(stop.Interchange<=transit.Count && transit[stop.Interchange-1].Any(p=>
                {
                    double d=CityPoint.Distance(stop.Access,p);
                    if(d>=126)return false;
                    for(double t=2;t<d;t+=3)
                    {
                        var q=CityPoint.Lerp(stop.Access,p,t/d);
                        if(city.Site.Terrain.IsWater(q.X,q.Y) || city.Site.Terrain.IsSteep(q.X,q.Y))return false;
                    }
                    return true;
                }),"unreachable platform "+style);
            }
            if(links.Length>0)connected++;
        }
        Console.WriteLine($"Light railway linked metropolitan styles={connected}/4, false transfer count=0");
    }

    static void ApproachClearance()
    {
        // Short collectors next to an above-ground switch need lateral
        // space, even a few metres beyond the district track reservation.
        foreach(double angle in new[]{.0,1.39,-2.77})
        foreach(int sign in new[]{-1,1})
        {
            var normal=CityPoint.FromAngle(angle);
            var start=new CityPoint(137,-58);
            var stop=new CityRailTerminal(start,normal,4,true){PositiveReach=116,NegativeReach=103};
            var fresh=new CityRailTerminal(start,normal,4,true){PositiveReach=116,NegativeReach=103};
            Check(CityRailTerminal.SameApproach(stop,fresh) && CityRailTerminal.SameApproach(null,null)
                && !CityRailTerminal.SameApproach(stop,null) && !CityRailTerminal.SameApproach(null,fresh),
                "a fresh station sheet spuriously changed its approach");
            fresh.PositiveReach-=.8;
            Check(!CityRailTerminal.SameApproach(stop,fresh),"shorter eastbound throat still uses old trace");
            fresh.PositiveReach=116;
            fresh.NegativeReach-=1;
            Check(!CityRailTerminal.SameApproach(stop,fresh),"shorter westbound throat still uses old trace");
            fresh.NegativeReach=103;
            var turned=new CityRailTerminal(stop.Stop,normal.Perp,0,true){PositiveReach=116,NegativeReach=103};
            var shifted=new CityRailTerminal(start+normal*.1,normal,4,true){PositiveReach=116,NegativeReach=103};
            Check(!CityRailTerminal.SameApproach(stop,turned) && !CityRailTerminal.SameApproach(shifted,stop) &&
                  !CityRailTerminal.SameApproach(stop,new CityRailTerminal(stop.Stop-normal*2.34,normal)),
                "rotated, moved or buried station still uses old trace");
            var lead=stop.Axis*sign;
            var p=stop.Stop+lead*(sign>0?116:103);
            var from=p-lead*5+normal*6;
            var to=from+lead*32+normal;
            var parallel=stop.RoadApproachCost(from,to,3.25);
            Check(parallel>15 && Math.Abs(parallel-stop.RoadApproachCost(to,from,3.25))<.0001,
                "direction dependent road hidden under a turnout");
            Check(stop.RoadApproachCost(p-normal*14,p+normal*14,3.25)==0 &&
                stop.RoadApproachCost(from+normal*22,to+normal*22,3.25)==0 &&
                stop.RoadApproachCost(from+lead*110,to+lead*110,3.25)==0,
                "penalised a crossing, remote road or genuine parallel boulevard");
            if(sign>0)stop.PositiveTerminus=true;else stop.NegativeTerminus=true;
            Check(!CityRailTerminal.SameApproach(stop,fresh),"one-way closure reused a through curve");
            Check(stop.RoadApproachCost(from,to,3.25)==0 &&
                  new CityRailTerminal(start,normal).RoadApproachCost(from,to,3.25)==0,
                  "imaginary surface track after a buffer stop or subway");
        }
    }

    static CityLightRailPiers ValidateSeats(CityLightRail.Line line,CityStreetGraph graph,CityParcelIndex parcels,
        CityLightRail rail,List<(CityPoint a,CityPoint b)> stripes,CityParcelIndex joins,
        List<(CityPoint a,CityPoint b)> bars=null,CityLightRailPiers prior=null)
    {
        var fit=CityLightRailPiers.Fit(line,graph,stripes,joins,parcels,bars,rail,prior);
        Check(fit.Seats.Length>0 && fit.Seats[0].Metres<=9 && line.Length-fit.Seats[^1].Metres<=9,
            $"unsupported terminal on {line.Number}, length {line.Length:F2}");
        double previous=-1;
        foreach(var seat in fit.Seats)
        {
            double d=seat.Metres,span=d-previous,stock=seat.NominalSpan;
            Check(previous<0 || span>=.78*stock && span<=1.28*stock && span<=46,
                $"span {span} out of limits");
            Check(Math.Abs(seat.Foot-d)<=CityLightRailPiers.MaxBracket,"excessive cantilever");
            var p=line.At(seat.Foot);
            if(!seat.Portal)
                Check(fit.Medians.Any(m=>seat.Foot>=m.Start+CityLightRailPiers.FootRadius && seat.Foot<=m.End-CityLightRailPiers.FootRadius),
                    "shaft without a median");
            else Check(seat.Half>=graph.PavedHalfWidth(StreetClass.Arterial),"portal inside the walk");
            foreach(int side in seat.Portal?new[]{-1,1}:new[]{0})
            {
                var foot=p+seat.Wing(line.Along(seat.Foot))*side;
                foreach(var stripe in stripes)
                    Check(CityGeometry.SegmentDistance(foot,stripe.a,stripe.b,out _)-1.4-CityLightRailPiers.FootRadius>=4.8,
                        "edge of a foundation blocks the zebra");
                if(bars!=null)foreach(var bar in bars)
                    Check(CityGeometry.SegmentDistance(foot,bar.a,bar.b,out _)-.18-CityLightRailPiers.FootRadius>=2.5,
                        "edge of a foundation blocks the stop line");
                Check(!parcels.Blocked(foot,foot,CityLightRailPiers.FootRadius) &&
                    joins?.Blocked(foot,foot,CityLightRailPiers.FootRadius)!=true &&
                    rail?.Occupied(foot,foot,CityLightRailPiers.FootRadius)!=true,
                    "a footing blocks a shop, approach or platform");
                foreach(int id in graph.EdgesNear(foot,foot,21))
                {
                    var e=graph.Edges[id];
                    if(!seat.Portal && e.Class==StreetClass.Arterial && !e.Bridge &&
                        Math.Abs(CityPoint.Dot(line.Along(seat.Foot),(graph.PA(e)-graph.PB(e)).Normalized))>.925)continue;
                    Check(CityGeometry.SegmentDistance(foot,graph.PA(e),graph.PB(e),out _)>=
                        graph.PavedHalfWidth(e.Class)+CityLightRailPiers.FootRadius,"anchor slipped into a junction");
                }
            }
            previous=d;
        }
        foreach(var m in fit.Medians)
        for(double d=m.Start;d<=m.End;d=Math.Min(m.End,d+1))
        {
            foreach(var stripe in stripes)
                Check(CityGeometry.SegmentDistance(line.At(d),stripe.a,stripe.b,out _)>=3+1.4,"median at the zebra");
            if(d==m.End)break;
        }
        Console.WriteLine($"Light rail supports {line.Number}: n={fit.Seats.Length}, portals={fit.Seats.Count(s=>s.Portal)}, " +
            $"median strips={fit.Medians.Length}, nominal={fit.NominalSpan:F1}");
        return fit;
    }

    // Simulate one busy primary corridor on each generated street graph.
    // The Unity probe repeats the same edge-distance checks with actual
    // crossings and signal stops selected by the street paving worker.
    static void SurveyClearances(CityGrowth city,CityLightRail.Line line,CityParcelIndex occupied,CityLightRail network)
    {
        var stripes=new List<(CityPoint,CityPoint)>();
        var stops=new List<(CityPoint,CityPoint)>();
        var graph=city.Graph;
        double previous=-64;
        for(double d=1;d<line.Length;d+=1)
        {
            if(d-previous<60)continue;
            var p=line.At(d);
            int id=graph.FindNode(p,1);
            if(id>=0 && graph.Degree(id)>=3)
            {
                double width=0;
                foreach(int eid in graph.Nodes[id].Edges)
                {
                    var e=graph.Edges[eid];
                    if(!e.Alive || Math.Abs(CityPoint.Dot((graph.PA(e)-graph.PB(e)).Normalized,line.Along(d)))>.925)continue;
                    width=Math.Max(width,graph.PavedHalfWidth(e.Class));
                }
                if(width<3 || d+width+3>line.Length)continue;
                previous=d+width+1.8;
                var u=line.Along(previous);
                var at=line.At(previous);
                stripes.Add((at-u.Perp*10,at+u.Perp*10));
                stops.Add((at+u*2.3,at+u*2.3+u.Perp*9));
            }
        }
        ValidateSeats(line,graph,occupied,network,stripes,null,stops);
    }

    static void LightRailPierCrosswalkClearance()
    {
        var line=new CityLightRail.Line(1,true);
        line.Add(new CityPoint(0,0));line.Add(new CityPoint(253,0));
        for(double d=3;d<=250;d+=25)line.Supports.Add(d);
        var g=new CityStreetGraph();
        g.Insert(line.Points[0],line.Points[1],StreetClass.Arterial,5);
        g.Insert(new CityPoint(78,-76),new CityPoint(78,76),StreetClass.Arterial,5);
        var stripes=new List<(CityPoint,CityPoint)>{(new CityPoint(103,-10),new CityPoint(103,10))};
        var bars=new List<(CityPoint,CityPoint)>{(new CityPoint(105.3,0),new CityPoint(105.3,9)),
            (new CityPoint(151,0),new CityPoint(151,9))};
        var lots=new CityParcelIndex();
        lots.Add(CityGeometry.Quad(new CityPoint(183,11.7),new CityPoint(1,0),3,1));
        var fit=ValidateSeats(line,g,lots,null,stripes,null,bars);
        Check(fit.Seats.All(s=>s.Metres!=78 && s.Metres!=103),"unsafe original anchor accepted");
        Check(fit.Seats.Any(s=>!s.Portal),"no central piers on an unobstructed avenue");
        var same=ValidateSeats(line,g,lots,null,stripes,null,bars,fit);
        Check(same.Seats.SequenceEqual(fit.Seats),"unchanged crossing survey moved a footing");
        var old=fit.Seats.First(s=>!s.Portal && s.Foot>110 && s.Foot<220);
        var revised=new List<(CityPoint,CityPoint)>(stripes)
            {(new CityPoint(old.Foot,-10),new CityPoint(old.Foot,10))};
        var adjusted=ValidateSeats(line,g,lots,null,revised,null,bars,fit);
        Check(!adjusted.Seats.Any(s=>!s.Portal && s.Foot==old.Foot),"cached pier at a new zebra");
        // A protected service strip occupies the centre for more than one
        // maximum span. Both legs of the transverse frame must be surveyed.
        var joins=new CityParcelIndex();
        joins.Strip(new CityPoint(165,0),new CityPoint(219,0),1.4,300);
        var portal=ValidateSeats(line,g,lots,null,stripes,joins,bars);
        Check(portal.Seats.Any(s=>s.Portal && s.Metres>165 && s.Metres<219),"no portal over the obstruction");
        // Opposing approach aprons overlap longitudinally. No perpendicular
        // frame fits anywhere in this 60 m gap. Both legs must clear the
        // aprons, and the cap must still pass through the centre of the track.
        joins.Strip(new CityPoint(160,12),new CityPoint(194,12),2,300);
        joins.Strip(new CityPoint(190,-12),new CityPoint(220,-12),2,300);
        var staggered=ValidateSeats(line,g,lots,null,stripes,joins,bars);
        Check(staggered.Seats.Any(s=>s.Portal && s.Metres>165 && s.Metres<219 &&
            Math.Abs(s.Skew)>2 && Math.Abs(s.Skew)<=11.5),"no skew portal on staggered approaches");
        var skew=staggered.Seats.First(s=>s.Portal && Math.Abs(s.Skew)>2);
        var left=line.At(skew.Foot)+skew.Wing(line.Along(skew.Foot));
        var blocked=new List<(CityPoint,CityPoint)>(bars){(left,left+new CityPoint(0,3))};
        var reseated=ValidateSeats(line,g,lots,null,stripes,joins,blocked,staggered);
        Check(!reseated.Seats.Contains(skew),"cached portal leg at a new stop line");
        // Full-width protected aprons bound the terminal and a 54 m
        // double junction. The two actual bases must remain off the apron,
        // including when a short bracket carries the end of a girder.
        var wide=new CityParcelIndex();
        wide.Add(CityGeometry.Quad(new CityPoint(-5.5,0),new CityPoint(1,0),18.5,15));
        wide.Add(CityGeometry.Quad(new CityPoint(188,0),new CityPoint(1,0),27,15));
        var cantilever=ValidateSeats(line,g,lots,null,stripes,wide,bars);
        Check(cantilever.Seats[0].Foot>=13+CityLightRailPiers.FootRadius &&
            cantilever.Seats[0].Metres<=9,"unseated terminal bearing");
        Check(cantilever.Seats.Any(s=>s.Metres>=161 && s.Metres<=215 && s.Metres!=s.Foot),
            "no bracket over the double junction");
    }

    static void ObliqueRailPenalty()
    {
        var city=new CityGrowth(new CitySite{Seed=88,HalfExtent=400,Terrain=new Bend()});
        var graph=city.Graph;
        var east=new CityPoint(1,0);
        void Road(double x,double angle,StreetClass kind,bool cut=false)
        {
            var p=east*x;
            var u=CityPoint.FromAngle(angle*Math.PI/180)*12;
            int id=graph.Insert(p-u,p+u,kind,4).Single();
            if(cut)graph.Split(id,p);
        }
        double Cost()=>city.ObliqueRailCost(default,east);
        Road(-112,24,StreetClass.Arterial);Road(-80,66,StreetClass.Street);
        Road(-48,90,StreetClass.Arterial);Road(-16,45,StreetClass.Lane);
        Check(Cost()==0,"parallel, near-normal or lane crossing charged");
        Road(16,25,StreetClass.Arterial,true);
        double first=Cost();
        Check(first>=100,"no penalty at shallow threshold");
        Road(48,155,StreetClass.Arterial);
        Check(Cost()==2*first,"split or reversed avenue counted twice");
        Road(80,65,StreetClass.Street);
        Check(Cost()>=2*first+80 && Cost()==city.ObliqueRailCost(default,east*-1),"direction-dependent crossing cost");
        // There is no track beyond an impassable reserve.
        graph.Reserves=new CityParcelIndex();
        graph.Reserves.Add(CityGeometry.Quad(east*64,east,4,4));
        Check(Cost()==2*first,"charged a road beyond an impassable reserve");

        // Even a lane will carry cars if the modern network promotes it.
        // Use the actual, finite surface lead; its extension may be buried.
        graph.Reserves=null;
        Road(116,8,StreetClass.Lane,true);
        var a=east*92;var b=east*136;
        Check(city.SharesRailBed(a,b) && city.SharesRailBed(b,a),"unprotected shallow lane under a train");
        Check(!city.SharesRailBed(a,east*110) && !city.SharesRailBed(east*-130,east*-88),
            "outside the siding or ordinary 24 degree approach deferred");
        int shared=graph.Insert(east*160,east*189,StreetClass.Street,4).Single();
        Check(city.SharesRailBed(east*151,east*169) && !city.SharesRailBed(east*149,east*160),
            "collinear running lane or a street at the stop block");
        graph.Edges[shared].Bridge=true;
        Check(!city.SharesRailBed(east*151,east*169),"elevated road penalised as street running");
    }

    public static void Run()
    {
        checks=0;
        ApproachClearance();
        ObliqueRailPenalty();
        LightRailPierCrosswalkClearance();
        var city=new CityGrowth(Site());
        int[] population={400,1500,16000,60000,160000,420000};
        for(int era=0;era<population.Length;era++)
        {
            city.Grow(era,population[era]);
            if(era<3)continue;
            var layout=CityLayout.Build(city);
            if(era==3)Check(layout.LightRail(city).Lines.Count==0,"preindustrial service");
            else Inspect(city,layout);
        }
        var countryside=Site();
        countryside.RuralStage=2;
        var village=new CityGrowth(countryside);
        village.Grow(5,12000);
        Check(CityLayout.Build(village).LightRail(village).Lines.Count==0,"rural service");
        TransferCoverage(population);
        Console.WriteLine($"Light railway checks={checks} failures=0");
    }
}
