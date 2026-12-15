using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Orbis.Flat;

// Explicit scripts on the SAME survey. An identical road graph with four
// different names or landmark palettes must fail this test.
internal static class CityChronicleRegression
{
    sealed class Bend : ICityGroundLimits
    {
        public bool IsWater(double x,double y) => Math.Abs(y-430-68*Math.Cos(x/126))<42;
        public bool IsSteep(double x,double y) => x<-900 && y>150;
        public bool StopRoad(double x,double y) => IsSteep(x,y);
    }

    sealed class Spit : ICityGroundLimits
    {
        public bool IsWater(double x,double y) => Math.Abs(y-.29*x)>68 || Math.Abs(x)>248;
        public bool IsSteep(double x,double y) => x>140 && y<28;
        public bool StopRoad(double x,double y) => IsWater(x,y) || IsSteep(x,y);
    }

    static int checks,errors;
    static void Check(bool ok,string detail)
    {
        checks++;
        if(ok)return;
        if(errors++<30)Console.WriteLine("FAIL "+detail);
    }

    static CitySite Site(ICityTerrain terrain,int half=3600)
    {
        var site=new CitySite { Terrain=terrain, HalfExtent=half, Seed=8521, Form=CityForm.Grid };
        site.AddTrunks(-.37,.88,2.6,-1.55);
        return site;
    }

    static bool OnStreet(CityStreetGraph graph,CityPoint p,byte age)
    {
        foreach(int i in graph.EdgesNear(p,p,.16))
        {
            var e=graph.Edges[i];
            if(e.Era<=age && CityGeometry.SegmentDistance(p,graph.PA(e),graph.PB(e),out _)<.16)return true;
        }
        return false;
    }

    static void Inspect(CityGrowth c,CityLayout l,string label)
    {
        var t=c.Site.Terrain;
        bool Dry(CityPoint p)=>!t.IsWater(p.X,p.Y) && !t.IsSteep(p.X,p.Y);
        var plots=new CityParcelIndex();
        foreach(var lot in l.Lots)
            foreach(var b in lot.Buildings)plots.Add(b.Footprint);
        foreach(var gate in l.PreservedGates)
        {
            Check(c.Chronicle.Heritage.Contains(gate.Origin) && (gate.Origin-gate.Position).Length<=51,
                label+" invented gate");
            Check(gate.Shape.All(Dry) && !CityLayout.OnRoad(c.Graph,gate.Shape),label+" gate in carriageway or sea");
            Check(!plots.Blocked(gate.Position-gate.Along*(gate.Compact?5.45:10),
                gate.Position+gate.Along*(gate.Compact?5.45:10),gate.Compact?3.45:4.6),label+" gate covers roof");
            Check(l.HeritageObstructs(gate.Position,.1),label+" no reserved gate footprint");
            plots.Add(gate.Shape);
        }
        foreach(var garden in l.GardenParts)
        {
            var p=garden.Position;
            Check(Dry(p) && !c.Graph.InPaving(p,garden.Radius+1.4),label+" garden blocks pavement");
            Check(!plots.Blocked(p,p,garden.Radius),label+" garden covers roof");
        }
        foreach(var line in c.Chronicle.Transit)
        {
            Check(line.Count>=2,label+" orphan station");
            for(int i=0;i<line.Count;i++)
            {
                var p=line[i];
                int n=c.Graph.FindNode(p,.1);
                Check(n>=0 && c.Graph.Degree(n)>=3 && Dry(p) && c.Chronicle.Stops.Contains(p),
                    label+" platform missing access at "+p);
                if(i>0)Check((line[i-1]-p).Length>1,label+" duplicate station");
            }
        }
        foreach(var centre in c.Chronicle.Centres)
            Check(c.Chronicle.Stops.Contains(centre) && c.IsBusinessCentre(centre),label+" unserved CBD");
    }

    public static void Run()
    {
        checks=errors=0;
        var basis=Site(new Bend());
        var all=CityChronicle.Plan(8);
        for(int stage=1;stage<=8;stage++)
        {
            var plan=CityChronicle.Plan(stage);
            var end=plan.Last();
            Check(plan.SequenceEqual(all.Take(plan.Count)),stage+" rewritten sequence");
            Check(CityChronicle.EraFor(stage)==end.era &&
                CityChronicle.StageFor(end.era,end.population)==stage,stage+" census boundary");
        }
        var stamps=new HashSet<string>();
        foreach(var style in new[]{MetropolitanStyle.Imperial,MetropolitanStyle.Boulevards,
            MetropolitanStyle.CastleRail,MetropolitanStyle.Manhattan})
        {
            var site=CityChronicle.Preview(basis,style);
            Check(basis.Style==MetropolitanStyle.Auto && site.Terrain==basis.Terrain && site.Seed==basis.Seed &&
                site.Centre.Equals(basis.Centre) && site.Trunks[0].SequenceEqual(basis.Trunks[0]) &&
                !ReferenceEquals(site.Trunks[0],basis.Trunks[0]),style+" altered survey");
            var city=new CityGrowth(site);
            var book=city.Chronicle;
            int used=0;
            var oldRoads=new List<CityPoint>();
            var wallStreets=new List<CityPoint[]>();
            int innerStops=0;
            CityPoint? seat=null;
            CityPreservedGate[] protectedGates=null;
            for(int stage=1;stage<=8;stage++)
            {
                var plan=CityChronicle.Plan(stage);
                for(;used<plan.Count;used++)city.Grow(plan[used].era,plan[used].population);
                var g=city.Graph;
                Check(stage==book.Stage && style==book.Style,style+" wrong chapter "+stage);
                if(stage==1)Check(city.Stockade!=null && city.Walls.Any(w=>!w.Demolished),style+" missing camp");
                if(stage==2)
                {
                    Check(city.Stockade==null && city.Walls.All(w=>w.Demolished),style+" permanent palisade");
                    foreach(var e in g.Edges)
                    {
                        if(!e.Alive || e.Class<StreetClass.Street)continue;
                        var p=(g.PA(e)+g.PB(e))*.5;
                        if((p-site.Centre).Length<550)oldRoads.Add(p);
                    }
                    Check(oldRoads.Count>10,style+" no historic axes");
                }
                if(stage>=3)
                    foreach(var p in oldRoads)Check(OnStreet(g,p,1),style+" lost historic street "+stage+" at "+p);
                if(stage==3 || stage>=6)
                {
                    var survey=CityLayout.Build(city,null,new[]{new CityFacility(CityBuildingKind.TownCentre)});
                    if(stage==6)
                    {
                        protectedGates=survey.PreservedGates.ToArray();
                        Check(protectedGates.Length>0,style+" missing protected gates");
                    }
                    if(stage>6)
                    {
                        foreach(var original in protectedGates)
                            Check(survey.PreservedGates.Any(gate=>gate.Position.Equals(original.Position) &&
                                gate.Origin.Equals(original.Origin) && gate.Compact==original.Compact),
                                style+" lost or shifted ring-road monument "+original.Position+" at "+stage);
                    }
                    var chief=survey.Lots.Where(l=>l.Zone==CityZone.Palace).SelectMany(l=>l.Buildings)
                        .FirstOrDefault(b=>b.Kind==CityBuildingKind.Hall);
                    Check(chief!=null,style+" missing town hall stage "+stage);
                    if(chief!=null)
                    {
                        if(seat.HasValue)Check(chief.Centre.Equals(seat.Value),style+" relocated heritage court "+stage);
                        seat=chief.Centre;
                    }
                }
                if(stage==3)
                {
                    // The live path knows its real approaches, with no preview state.
                    var direct=Site(basis.Terrain);
                    direct.Style=style;
                    var live=new CityGrowth(direct);
                    foreach(var (era,population) in plan)live.Grow(era,population);
                    Check(live.Graph.Encode().SequenceEqual(g.Encode()),style+" live/preview mismatch");
                }
                if(stage==5)
                {
                    Check(book.Port.HasValue && city.Field.WaterDistanceAt(book.Port.Value)<32 &&
                        OnStreet(g,book.Port.Value,3),style+" unserved quay");
                    foreach(var w in city.Walls)
                        if(!w.Demolished && w.RingStreet!=null)wallStreets.Add(w.RingStreet.ToArray());
                    Check(wallStreets.Count>0 && book.Relics.Count>0 && book.Transit.Count==0,style+" preindustrial wall");
                }
                if(stage==6)
                {
                    Check(city.Station.HasValue && g.Edges.Any(e=>e.Alive && e.Class==StreetClass.Rail),
                        style+" missing railway");
                    Check(city.Walls.All(w=>w.Demolished) && wallStreets.Count==book.RingRoads.Count &&
                        wallStreets.All(r=>book.RingRoads.Any(path=>path.SequenceEqual(r))),style+" wall-road drift");
                }
                if(stage==7)innerStops=book.Stops.Count;
            }
            var layout=CityLayout.Build(city);
            layout.SurveyHeritage(city);
            Inspect(city,layout,style.ToString());
            var signature=Convert.ToHexString(SHA256.HashData(city.Graph.Encode())).Substring(0,16);
            stamps.Add(signature);
            Check(innerStops>0 && book.Stops.Count>innerStops && book.Centres.Count>=2,style+" missing TOD");
            Check(layout.PreservedGates.Count>0 && layout.GardenParts.Count>30,style+" heritage survey empty");
            if(style==MetropolitanStyle.CastleRail)
                Check(book.Transit.Any(line=>line.Count>=6 && line[0].Equals(line.Last())),"Tokyo has no ring line");
            if(style==MetropolitanStyle.Manhattan)
            {
                Check(book.Park.Count==4 && layout.GardenParts.Any(p=>p.Kind==CityGardenKind.Fountain),"missing central park");
                if(book.Park.Count==4)
                {
                    Check(!CityLayout.OnRoad(city.Graph,book.Park.ToArray()),"street crosses central park");
                    Check(!layout.Lots.Any(l=>l.Buildings.Any(b=>CityGeometry.Contains(book.Park,b.Centre))),
                        "central park contains a house");
                }
            }
            Console.WriteLine($"{style} {signature} edges={city.Graph.Edges.Count(e=>e.Alive)} rings={book.RingRoads.Count} gates={layout.PreservedGates.Count} garden={layout.GardenParts.Count} metro={book.Transit.Count} stops={book.Stops.Count} CBD={book.Centres.Count}");
            // A small spit has no right to free roads through its neighbouring
            // settlement or to a phantom harbour across an impassable bank.
            var capital=Site(basis.Terrain);
            capital.IsCapital=true;
            capital.Style=style;
            var royal=new CityGrowth(capital);
            CityPoint? palace=null;
            foreach(var era in new[]{0,1,2,3,4,5})
            {
                royal.Grow(era,new[]{600,1000,3500,16000,66000,148000}[era]);
                if(era<2)continue;
                var layout2=CityLayout.Build(royal);
                var palaces=layout2.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Kind==CityBuildingKind.Palace).ToArray();
                Check(palaces.Length==1,style+" missing palace "+era);
                if(palaces.Length==1)
                {
                    var seatAt=palaces[0].Centre;
                    if(palace.HasValue)Check(seatAt.Equals(palace.Value),style+" relocated palace "+era);
                    palace=seatAt;
                }
            }
            var narrow=Site(new Spit(),640);
            var town=new CityGrowth(CityChronicle.Preview(narrow,style));
            foreach(var (era,population) in new[]{(0,600),(1,900),(2,3800),(3,42000),(4,74000),(5,320000)})
                town.Grow(era,population);
            var fitted=CityLayout.Build(town);
            fitted.SurveyHeritage(town);
            Inspect(town,fitted,"spit "+style);
            Check(!town.Graph.Edges.Any(e=>e.Alive &&
                ((Spit)narrow.Terrain).StopRoad(town.Graph.PA(e).X,town.Graph.PA(e).Y)),style+" reached sea or neighbour");
            narrow.RuralStage=1;
            var example=CityChronicle.Preview(narrow,style);
            Check(narrow.UnwalledVillage && !example.UnwalledVillage,style+" preview mutates settlement");
            var paid=CityGrowth.FromContracts(example,new CityConstructionBook(
                new[]{new CityContract(CityBuildingKind.House,2)},7,0),3);
            Check(paid.Site.Style==style && paid.Frontages.Count==1 && paid.Frontages[0].Construction==2 &&
                paid.Chronicle.Transit.Count==0 && paid.Walls.Count==0,style+" granted unpaid assets");
        }
        Check(stamps.Count==4,"identical script road graphs");
        Console.WriteLine($"City chronicle 4x8 checks={checks} failures={errors}");
        if(errors!=0)throw new InvalidOperationException("City chronicle regressions: "+errors);
    }
}
