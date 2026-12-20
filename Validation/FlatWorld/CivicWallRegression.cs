using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;
using Kind=Orbis.Flat.CityBuildingKind;

// An old building lost to a wall is invisible in a final-frame intersection
// test. Keep a copy of the original deeds across all later surveys.
internal static class CivicWallRegression
{
    sealed class Bank:ICityGroundLimits
    {
        public int Shape;
        public bool IsWater(double x,double y)=>Shape switch
        {
            0=>Math.Abs(y+.07*x)>32,
            1=>Math.Abs(y+.07*x)>53,
            2=>Math.Abs(x)>155 || Math.Abs(y)>88,
            3=>y< -75 || x>165 && y>185 || x< -195 && y>145 || x< -185 || x>265,
            4=>Math.Abs(x)>93 || Math.Abs(y)>55,
            5=>(Math.Abs(x)>.8*Math.Abs(y)+49 && y>-125) || y< -217,
            _=>Math.Abs(x)<88 && y>120 || x< -179 && y>30 || x>210 || y< -136
        };
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>IsWater(x,y);
    }

    internal static void Run()
    {
        var census=new[]{600,1800,6000,9000,12500};
        var deeds=new[]{Kind.TownCentre,Kind.FarmGranary,Kind.TimberYard,Kind.TradeMarket,Kind.Academy,Kind.Watchtower};
        var grants=new[]{new CityFacility(Kind.TownCentre),new CityFacility(Kind.FarmGranary),
            new CityFacility(Kind.TimberYard),new CityFacility(Kind.TradeMarket,localLot:4),
            new CityFacility(Kind.Watchtower,localLot:5),new CityFacility(Kind.House,localLot:6),
            new CityFacility(Kind.House,localLot:7),new CityFacility(Kind.Academy)}.Reverse().ToArray();
        int samples=0,retained=0,roofs=0,shoulders=0,piers=0,shifts=0;
        foreach(var (seed,shape,form) in new[]{(274,0,CityForm.Grid),(274,0,CityForm.Radial),
            (274,0,CityForm.Organic),(274,1,CityForm.Grid),(274,2,CityForm.Radial),
            (3865,3,CityForm.Grid),(274,4,CityForm.Grid),(274,5,CityForm.Grid),(274,6,CityForm.Radial)})
        {
            var saved=new Dictionary<Kind,CityBuilding>();
            CityGrowth previous=null;
            CityLayout before=null;
            CityParcelIndex oldWalls=null;
            for(int era=0;era<census.Length;era++)
            {
                var site=new CitySite{Seed=(ulong)seed,Form=form,HalfExtent=era==0?720:1200,
                    Terrain=new Bank{Shape=shape},IsCapital=true,FoundingSizes=CitySizes.Default};
                site.AddTrunks(.02,1.64,3.20,4.77);
                var city=new CityGrowth(site);
                for(int i=0;i<=era;i++)city.Grow(i,census[i]);
                string id=$"Civic clearance seed={seed} shape={shape} {form} E{era}";
                void Check(bool ok,string why)
                {
                    if(!ok)throw new InvalidOperationException(id+" "+why);
                }
                var graph=city.Graph;
                var streets=graph.Encode();
                var chart=CityLayout.Build(city,null,grants);
                Check(streets.SequenceEqual(graph.Encode()),"changed the street network");
                chart.FinishApproaches(city);
                var homes=chart.Lots.SelectMany(x=>x.Buildings).ToArray();
                if(era==0)
                {
                    foreach(var kind in deeds)
                    {
                        var b=chart.Facilities.SingleOrDefault(x=>x.Kind==kind);
                        Check(b!=null,"lost "+kind);
                        saved[kind]=b;
                    }
                    var first=homes.FirstOrDefault(b=>b.Kind==Kind.Longhouse);
                    if(first!=null)saved[Kind.Longhouse]=first;
                }
                else
                {
                    CheckDeeds(chart,CityUpgradeSchedule.Steps);
                    retained+=saved.Count;
                }
                void CheckDeeds(CityLayout layout,int phase)
                {
                    foreach(var (kind,old) in saved)
                    {
                        var b=kind==Kind.Longhouse?layout.Lots.SelectMany(l=>l.Buildings)
                            .FirstOrDefault(x=>x.Kind==kind && old.Centre.Equals(x.Centre)):
                            layout.Facilities.SingleOrDefault(x=>x.Kind==kind);
                        Check(b!=null && old.Centre.Equals(b.Centre) && old.Axis.Equals(b.Axis) &&
                            old.Footprint.SequenceEqual(b.Footprint),$"lost or moved {kind} in shift {phase}");
                    }
                }
                var occupied=new CityParcelIndex();
                var rings=CityStreetWallPlan.Build(city);
                if(era<4)
                {
                    Check(rings.Count>0 && rings[0].Rank==0 && rings[0].Portals.Count>0,"missing enclosure");
                    Check(rings[0].Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(city)),"map and street doors differ");
                }
                foreach(var ring in rings)
                {
                    foreach(var span in ring.Spans.Where(s=>s.Gate<0))
                    {
                        double inside=ring.Timber?1.3:ring.Wall.Era==2?1.88:2.28;
                        double outside=ring.Timber?.39:inside;
                        int n=span.SurfaceSteps(inside,true);
                        for(int t=0;t<n;t++)occupied.Add(new[]{span.Trace((double)t/n,-inside),span.Trace((double)t/n,outside),
                            span.Trace((t+1d)/n,outside),span.Trace((t+1d)/n,-inside)});
                    }
                    foreach(var gate in ring.Portals)
                    {
                        Check(gate.Width>=2,"squeezed gateway "+gate.Centre);
                        double stretch=gate.Width/5.5;
                        double offset=ring.Timber?.49*stretch:gate.Compact?.63:2.46;
                        double half=ring.Timber?.45*stretch:gate.Compact?.60:2.4;
                        double depth=ring.Timber?.93:gate.Compact?1.775:ring.Wall.Era>=3?3.735:3.335;
                        for(int sign=-1;sign<=1;sign+=2)
                            occupied.Add(CityGeometry.Quad(gate.Centre+gate.Along*(sign*(gate.Width*.5+offset)),
                                gate.Along,half,depth));
                        piers+=2;
                    }
                    foreach(var edge in graph.Edges.Where(e=>e.Alive && e.Class<StreetClass.Expressway))
                    {
                        var a=graph.PA(edge);var b=graph.PB(edge);
                        var side=(b-a).Normalized.Perp*(graph.PavedHalfWidth(edge.Class)*.98);
                        Check(!ring.Blocks(a,b,0,null) && !ring.Blocks(a+side,b+side,0,null) &&
                            !ring.Blocks(a-side,b-side,0,null),"obstructed road "+edge.Id);
                        shoulders++;
                    }
                }
                foreach(var b in homes)
                {
                    Check(!occupied.Occupies(b.Footprint),"masonry under "+b.Kind+" at "+b.Centre);
                    roofs++;
                }
                foreach(var edge in graph.Edges.Where(e=>e.Alive && e.Class<StreetClass.Expressway))
                {
                    var a=graph.PA(edge);var b=graph.PB(edge);
                    var paved=CityGeometry.Quad((a+b)*.5,(b-a).Normalized,(b-a).Length*.5,graph.PavedHalfWidth(edge.Class)*.98);
                    Check(!occupied.Occupies(paved),"street under a footing "+edge.Id);
                }
                // Before the handover a new foundation can cut into an old
                // gate. Afterwards a late demolition can cover a new footing.
                if(previous!=null)
                    for(int phase=1;phase<CityUpgradeSchedule.Steps;phase++)
                    {
                        var frame=CityLayout.StageUpgrade(previous,before,city,chart,phase,CityUpgradeSchedule.Steps);
                        var walls=phase<CityLayout.OpenUpgradeRoads?oldWalls:occupied;
                        CheckDeeds(frame.layout,phase);
                        foreach(var b in frame.layout.Lots.SelectMany(l=>l.Buildings))
                            if(walls.Occupies(b.Footprint))
                                Check(false,$"shift {phase} intersects masonry under {b.Kind} at {b.Centre}");
                        shifts++;
                    }
                previous=city;before=chart;oldWalls=occupied;
                samples++;
            }
        }
        Console.WriteLine($"Civic walls: {samples} maps, {shifts} shifts, {retained} original addresses, {roofs} roofs, {piers} piers, {shoulders} open streets");
    }
}
