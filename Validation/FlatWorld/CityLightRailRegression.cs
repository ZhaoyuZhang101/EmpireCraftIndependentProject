using System;
using System.Linq;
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

    public static void Run()
    {
        checks=0;
        ApproachClearance();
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
