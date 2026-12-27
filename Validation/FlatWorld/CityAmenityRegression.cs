using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;

internal static class CityAmenityRegression
{
    sealed class Land : ICityGroundLimits
    {
        public bool Stream;
        public bool IsWater(double x,double y)=>Stream && Math.Abs(x)<.64;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
    }

    sealed class Creek : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>Math.Abs(x-23)<.64;
        public bool IsSteep(double x,double y)=>Math.Abs(y+31)<1.55;
        public bool StopRoad(double x,double y)=>IsWater(x,y);
    }

    static void Check(bool pass,string reason)
    {
        if(!pass)throw new InvalidOperationException("Public spaces: "+reason);
    }

    static CityGrowth Grow(int era,bool metropolis=false)
    {
        var site=new CitySite{Terrain=new Land(),Seed=37,Form=CityForm.Grid,HalfExtent=920,IsCapital=true};
        site.AddTrunks(.04,Math.PI*.5,Math.PI,Math.PI*1.5);
        var town=new CityGrowth(site);
        int[] populations={170,670,1800,4500,8600,15200};
        if(metropolis)populations[5]=162000;
        for(int i=0;i<=era;i++)town.Grow(i,populations[i]);
        return town;
    }

    static void Housing()
    {
        var unit=new CityBuilding{Kind=CityBuildingKind.House,Infill=true,Storeys=1,Width=9.4,Depth=9.6};
        Check(CityAmenities.Residents(unit)==4,"a courtyard home must accommodate a household");
        unit.Infill=false;
        Check(CityAmenities.Residents(unit)==0,"original residents counted twice");
        unit.Infill=true;
        foreach(var kind in new[]{CityBuildingKind.PublicToilet,CityBuildingKind.PocketPark,
            CityBuildingKind.Eatery,CityBuildingKind.Recreation,CityBuildingKind.Highrise,CityBuildingKind.Warehouse})
        {
            unit.Kind=kind;
            Check(CityAmenities.Residents(unit)==0,"non-residential beds at "+kind);
        }
        unit.Kind=CityBuildingKind.Midrise;
        unit.Width=16;unit.Depth=12;unit.Storeys=5;
        unit.Centre=default;
        Check(CityAmenities.GroundShop(unit) && CityAmenities.Residents(unit)==24,"exclude the ground shop");
        unit.Storeys=4;
        Check(CityAmenities.Residents(unit)==18,"fourth floor");
        unit.Construction=1;
        Check(CityAmenities.Residents(unit)==0,"construction granted new residents");
        unit.Construction=0;unit.Demolishing=true;
        Check(CityAmenities.Residents(unit)==0,"a demolition order granted residents");
        unit.Demolishing=false;unit.UpgradeJob=123;
        Check(CityAmenities.Residents(unit)==0,"unaccepted housing order");
        unit.UpgradeJob=0;unit.ContractIndex=2;
        Check(CityAmenities.Residents(unit)==0,"contract double credit");
    }

    static void CheckCommon(CityLayout district,CityCommon lawn)
    {
        var loop=lawn.Circuit;
        Check(loop.Length>=17 && loop[0].Equals(loop.Last()) && lawn.Walk.Length>=3 &&
            lawn.Walk[1].Equals(loop[0]) && lawn.Walk.Last().Equals(lawn.Centre),
            "broken garden circuit at "+lawn.Centre);
        var art=district.GardenParts.Where(t=>CityGeometry.Contains(lawn.Bound,t.Position)).ToList();
        Check(art.Count(t=>t.Kind==CityGardenKind.ParkSeat)==2 &&
            art.Count(t=>t.Kind==CityGardenKind.FlowerBed)>=2,"unfurnished green");
        for(int i=1;i<loop.Length;i++)
        {
            var a=loop[i-1];var b=loop[i];
            Check((b-a).Length>.5 && CityGeometry.Contains(lawn.Bound,a),"short or escaped path");
            for(int j=0;j<lawn.Bound.Length;j++)
                Check(CityGeometry.SegmentDistance(a,lawn.Bound[j],lawn.Bound[(j+1)%lawn.Bound.Length],out _)>1.16,
                    "lawn edging off title");
            foreach(var part in art)
                Check(CityGeometry.SegmentDistance(part.Position,a,b,out _)>=1.02+Math.Min(1.2,part.Radius),
                    "garden promenade crosses "+part.Kind+" "+part.Position);
        }
        Check(lawn.Entrances.Length>0 && lawn.Entrances[0]==lawn.Walk &&
            art.Count(t=>t.Kind==CityGardenKind.Pavilion)<=1,"ambiguous centre");
        foreach(var path in lawn.Entrances)
        {
            Check(loop.Contains(path[1]) && district.Greenways.Count(line=>line==path)==1 && district.IsCommonWalk(path),
                "park path is not attached to the circuit");
            foreach(var part in art)
                for(int i=1;i<path.Length;i++)
                    Check(CityGeometry.SegmentDistance(part.Position,path[i-1],path[i],out _)>=1.37+Math.Min(1.2,part.Radius),
                        "garden entrance crosses "+part.Kind);
        }
    }

    // An existing house and the end of a lane are inside the convex hull
    // of the four gardens. They must survive the consolidation unchanged.
    static void ParkBlocks()
    {
        static CityCommon Plot(double x,double y,double dx,double dy)
        {
            var p=new CityPoint(x,y);
            var outwards=new CityPoint(dx,dy);
            return new CityCommon{Centre=p,Kerb=p+outwards*28,Walk=new[]{p+outwards*31,p},
                Bound=CityGeometry.Quad(p,new CityPoint(1,0),20,20)};
        }
        static CityGrowth Town()=>new(new CitySite{Terrain=new Land(),Seed=51,HalfExtent=240});
        CityLayout Plan()
        {
            var city=Town();
            var sheet=new CityLayout();
            var plots=new List<CityCommon>{Plot(0,0,0,1),Plot(42,0,1,0),Plot(-42,0,-1,0),
                Plot(0,-42,0,-1),Plot(0,58,0,1)};
            var house=CityGeometry.Quad(new CityPoint(-32,-31),new CityPoint(1,0),5,5);
            var busy=new CityParcelIndex();
            busy.Add(house);
            city.Graph.Insert(new CityPoint(35,-88),new CityPoint(35,-30),StreetClass.Street,3);
            CityAmenities.PublishGardens(city,sheet,busy,new CityParcelIndex(),plots);
            Check(sheet.Commons.Count==2,"a connected block should share one park and the distant park stay independent");
            var park=sheet.Commons.Single(g=>g.Entrances.Length==4);
            Check(!busy.Occupies(park.Bound) && !CityLayout.OnRoad(city.Graph,park.Bound),"new lawn swallowed a house or a lane");
            Check(CityGeometry.SignedArea(park.Bound)>=6400 && park.Pavilion!=null,"lost usable space or the park shelter");
            foreach(var g in plots.Take(4))
                Check(CityGeometry.Contains(park.Bound,g.Centre) && park.Entrances.Any(e=>e[0].Equals(g.Walk[0])),
                    "old lawn or access lost");
            foreach(var g in sheet.Commons)CheckCommon(sheet,g);
            // Both arms of every T and the last steps to the pavilion
            // have to stay pale when the green entrance casing is drawn.
            var viewport=new CityMapViewport(park.Centre,680,680,5);
            var paper=new GoogleMaps2DRenderer(city,sheet,null).Draw(viewport,CityTheme.Streets);
            bool Paved(CityPoint location)
            {
                var p=viewport.Pixel(location);
                int index=4*((viewport.Height-1-(int)p.Y)*viewport.Width+(int)p.X);
                return paper.Pixels[index]>231 && paper.Pixels[index+1]>229;
            }
            Check(Paved(park.Centre+park.Axis*2.56),"paper map omits the walk to the pavilion");
            foreach(var path in park.Entrances)
            {
                int k=Array.IndexOf(park.Circuit,path[1]);
                var next=park.Circuit[k+1];
                Check(Paved(path[1]+(next-path[1]).Normalized*1.07),"entrance casing interrupts the printed loop");
            }
            return sheet;
        }
        var first=Plan().Commons[0];var second=Plan().Commons[0];
        Check(first.Bound.SequenceEqual(second.Bound) && first.Circuit.SequenceEqual(second.Circuit),
            "non-deterministic park outline");
        var barrier=new CityParcelIndex();
        barrier.Add(CityGeometry.Quad(default,new CityPoint(1,0),.7,28));
        var separate=new CityLayout();
        CityAmenities.PublishGardens(Town(),separate,barrier,new CityParcelIndex(),
            new List<CityCommon>{Plot(-21,0,-1,0),Plot(21,0,1,0)});
        Check(separate.Commons.Count==2,"park across protected land");
        var stream=new CityGrowth(new CitySite{Terrain=new Land{Stream=true},Seed=51,HalfExtent=240});
        var banks=new CityLayout();
        CityAmenities.PublishGardens(stream,banks,new CityParcelIndex(),new CityParcelIndex(),
            new List<CityCommon>{Plot(-21,0,-1,0),Plot(21,0,1,0)});
        Check(banks.Commons.Count==2,"joined greens across a narrow stream");
        var alley=Town();
        alley.Graph.Insert(new CityPoint(0,-50),new CityPoint(0,50),StreetClass.Lane,3);
        var street=new CityLayout();
        CityAmenities.PublishGardens(alley,street,new CityParcelIndex(),new CityParcelIndex(),
            new List<CityCommon>{Plot(-21.96,0,-1,0),Plot(21.96,0,1,0)});
        Check(street.Commons.Count==2,"joined gardens on opposite sides of a lane");
        // The same reserve can be surveyed in either direction and far
        // from the local origin. All welds must survive those rotations.
        int entries=0;
        for(int sample=0;sample<20;sample++)
        {
            double angle=sample*.71;
            var offset=new CityPoint(28,-33);
            var plots=new List<CityCommon>();
            int count=2+sample%5;
            for(int i=0;i<count;i++)
            {
                var p=Plot((i-(count-1)*.5)*(40.5+sample%4),0,0,(i%2)*2-1);
                CityPoint Rotate(CityPoint at)=>offset+at.Rotate(angle);
                p.Centre=Rotate(p.Centre);p.Kerb=Rotate(p.Kerb);
                p.Bound=p.Bound.Select(Rotate).ToArray();p.Walk=p.Walk.Select(Rotate).ToArray();
                plots.Add(p);
            }
            if((sample&1)!=0)plots.Reverse();
            var sheet=new CityLayout();
            CityAmenities.PublishGardens(Town(),sheet,new CityParcelIndex(),new CityParcelIndex(),plots);
            Check(sheet.Commons.Count==1 && sheet.Commons[0].Entrances.Length==count,"broken chain "+sample);
            var g=sheet.Commons[0];
            CheckCommon(sheet,g);
            Check(g.LawnInset.Length>=4 && g.LawnInset.All(p=>CityGeometry.Contains(g.Bound,p)) &&
                g.Bound.All(p=>(p-g.Centre).Length<=g.Radius),"clipped or inverted grass border");
            entries+=count;
        }
        Console.WriteLine($"PASS shared parks, {entries} rotated entrances, retained house, lane, stream and isolated park");
    }

    static void StreetCheck()
    {
        int sites=0,works=0,walks=0,commons=0;
        var start=Grow(1);
        var first=CityLayout.Build(start);
        first.FinishApproaches(start);
        CityAmenities.Place(start,first);
        Check(!first.Lots.Any(l=>l.Buildings.Any(b=>b.Infill)),"primitive streets acquired modern works");
        CityGrowth previous=start;
        CityLayout before=first;
        for(int stage=2;stage<=6;stage++)
        {
            var city=Grow(Math.Min(5,stage),stage==6);
            var sheet=CityLayout.Build(city);
            sheet.FinishApproaches(city);
            var roads=city.Graph.Encode();
            var old=sheet.Lots.SelectMany(l=>l.Buildings).Select(b=>(b,b.Centre,b.Axis,b.Kind,b.Storeys)).ToArray();
            CityAmenities.Place(city,sheet);
            Check(roads.SequenceEqual(city.Graph.Encode()) &&
                old.SequenceEqual(sheet.Lots.SelectMany(l=>l.Buildings).Where(b=>!b.Infill)
                    .Select(b=>(b,b.Centre,b.Axis,b.Kind,b.Storeys))),"new walk moved a street or older building");
            var clear=new CityParcelIndex();
            foreach(var lot in sheet.Lots)
            {
                if(lot.Zone==CityZone.Field)clear.Add(lot.Outline.ToArray());
                foreach(var b in lot.Buildings)if(!b.Infill)clear.Add(b.Footprint);
            }
            foreach(var gate in sheet.PreservedGates)clear.Add(gate.Shape);
            if(city.PassengerTerminal is CityRailTerminal rail)
            {
                clear.Add(rail.Plot);
                clear.Add(rail.Walk);
            }
            foreach(var b in sheet.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Infill))
            {
                Check(!CityLayout.OnRoad(city.Graph,b.Footprint) && !CityLayout.OnWall(city,b.Footprint) &&
                    CityLayout.GroundOnBank(city,b.Footprint) && !city.Site.Interferes(b.Footprint) &&
                    !clear.Occupies(b.Footprint),"infill collision "+b.Kind+" "+b.Centre);
                Check(b.EntryRun>=1.18 && b.EntryRun<=5.5,"front path missing or too long "+b.Kind);
                var door=b.Centre-b.Axis.Perp*(b.Depth*.5);
                var link=door-b.Axis.Perp*b.EntryRun+b.Axis*b.EntryShift;
                Check(b.FrontStep.Equals(door) && b.EntryKerb.Equals(link),"front step changed");
                var path=b.EntryStrip(.035);
                Check(Math.Abs(CityGeometry.SignedArea(path)-(b.EntryRun-.035)*2*(b.EntryHalfWidth+.13))<.00001,
                    "path omits its kerbstone");
                Check(!clear.Occupies(path) && !CityLayout.OnRoad(city.Graph,path,.02) &&
                    !CityLayout.OnWall(city,path) && !city.Site.Interferes(path) &&
                    CityLayout.GroundOnBank(city,path),"blocked threshold "+b.Kind+" "+b.Centre);
                bool joined=city.Graph.InPaving(link,.10);
                if(!joined)foreach(var lane in sheet.Greenways)
                    if(sheet.IsResidentialWalk(lane) && CityGeometry.SegmentDistance(link,lane[0],lane[1],out _)<=1.32)
                    { joined=true;walks++;break; }
                Check(joined,"disconnected step at "+b.Centre);
                clear.Add(b.Footprint);
                sites++;
            }
            foreach(var garden in sheet.Commons)
            {
                Check(!clear.Occupies(garden.Bound) && !CityLayout.OnRoad(city.Graph,garden.Bound) &&
                    !CityLayout.OnWall(city,garden.Bound) && !city.Site.Interferes(garden.Bound) &&
                    CityLayout.GroundOnBank(city,garden.Bound),"unsafe garden at "+garden.Centre);
                Check(city.Graph.InPaving(garden.Kerb,.04) && sheet.Greenways.Contains(garden.Walk) &&
                    CityGeometry.Contains(garden.Bound,garden.Centre) && sheet.HeritageObstructs(garden.Centre,1),
                    "garden needs a protected centre and an entrance at the street");
                var link=CityGeometry.Quad((garden.Centre+garden.Kerb)*.5,(garden.Centre-garden.Kerb).Normalized,
                    (garden.Centre-garden.Kerb).Length*.5-.18,1.4);
                Check(!clear.Occupies(link) && !CityLayout.OnRoad(city.Graph,link,.01) &&
                    !CityLayout.OnWall(city,link) && !city.Site.Interferes(link) &&
                    CityLayout.GroundOnBank(city,link),"obstructed garden entrance at "+garden.Kerb);
                CheckCommon(sheet,garden);
                clear.Add(garden.Bound);
                commons++;
            }
            int phases=CityUpgradeSchedule.Steps;
            var sitesUnderContract=new HashSet<(CityPoint,CityBuildingKind)>();
            for(int i=1;i<phases;i++)
            {
                var staged=CityLayout.StageUpgrade(previous,before,city,sheet,i,phases);
                foreach(var b in staged.layout.Lots.SelectMany(l=>l.Buildings))
                {
                    if(!b.Infill || b.UpgradeJob==0)continue;
                    Check(b.Construction>0 && CityAmenities.Residents(b)==0 && !b.FrontDoorReady,
                        "early handover during construction");
                    if(!b.Demolishing)sitesUnderContract.Add((b.Centre,b.Kind));
                    works++;
                }
            }
            foreach(var b in sheet.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Infill))
                Check(b.FrontDoorReady && (sitesUnderContract.Contains((b.Centre,b.Kind)) ||
                    before.Lots.Any(l=>l.Buildings.Any(a=>a.Centre.Equals(b.Centre) && a.Kind==b.Kind))),
                    "door opened before its tender "+b.Centre);
            previous=city;before=sheet;
        }
        // A long block with a street ending between a hall and the farm.
        // A garden can only be entered from the rounded end. Its lawn
        // must yield the occupied frontage and the farm on both sides.
        var cap=new CityGrowth(new CitySite{Terrain=new Land(),Seed=115,HalfExtent=180}){Era=5,Population=4500};
        cap.Field.FillPolygon(CityField.Core|CityField.Urban,
            CityGeometry.Quad(default,new CityPoint(1,0),120,82));
        cap.Graph.Insert(new CityPoint(-95,0),new CityPoint(-21,0),StreetClass.Street,5);
        var district=new CityLayout();
        var fieldOutline=CityGeometry.Quad(new CityPoint(40,0),new CityPoint(1,0),10,81);
        district.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=fieldOutline.ToList()});
        var hall=new CityBuilding{Kind=CityBuildingKind.Hall,Axis=new CityPoint(1,0),
            Centre=new CityPoint(8,43),Width=23,Depth=16,Storeys=1};
        hall.Footprint=CityGeometry.Quad(hall.Centre,hall.Axis,hall.Width*.5,hall.Depth*.5);
        var hallLot=new CityLot{Zone=CityZone.Old,Outline=hall.Footprint.ToList()};
        hallLot.Buildings.Add(hall);
        district.Lots.Add(hallLot);
        var busy=new CityParcelIndex();
        busy.Add(fieldOutline);
        busy.Add(hall.Footprint);
        CityAmenities.Place(cap,district);
        foreach(var b in district.Lots.SelectMany(l=>l.Buildings))busy.Add(b.Footprint);
        var court=district.Commons.FirstOrDefault(g=>g.Walk[0].Equals(new CityPoint(-21,0)));
        Check(court!=null && CityGeometry.Contains(court.Bound,court.Centre) &&
            district.GardenParts.Any(part=>CityGeometry.Contains(court.Bound,part.Position)),
            "empty cul-de-sac behind a hall never got a planted court");
        foreach(var lawn in district.Commons)
        {
            Check(!busy.Occupies(lawn.Bound) && !CityLayout.OnRoad(cap.Graph,lawn.Bound) &&
                cap.Graph.InPaving(lawn.Kerb,.04) && district.Greenways.Contains(lawn.Walk) &&
                district.IsCommonWalk(lawn.Walk) && district.HeritageObstructs(lawn.Centre,1),
                "unsafe court or missing entrance");
            CheckCommon(district,lawn);
            busy.Add(lawn.Bound);
            commons++;
        }
        int beforeCount=district.Commons.Count;
        CityAmenities.Place(cap,district);
        Check(district.Commons.Count==beforeCount,"duplicate planted court on replay");
        Check(sites>0 && works>0 && walks>0 && commons>0,$"missing samples: {sites} frontage, {works} works, {commons} gardens, {walks} courts");
        Console.WriteLine($"PASS street frontages {sites}, court doors {walks}, shared gardens {commons}, active checks {works}");
    }

    static int InspectCourtyards(CityGrowth city,CityLayout layout,bool work)
    {
        var busy=new CityParcelIndex();
        foreach(var lot in layout.Lots)
        {
            if(lot.Zone==CityZone.Field)busy.Add(lot.Outline.ToArray());
            foreach(var b in lot.Buildings)
            {
                busy.Add(b.Footprint);
                if(b.Infill)busy.Add(b.EntryStrip());
                if(!work && !b.Infill && b.Width>=1 && b.Depth>=1)
                    busy.Add(CityGeometry.Quad(b.FrontStep-b.Axis.Perp*1.6,b.Axis,1.25,1.6));
            }
        }
        foreach(var gate in layout.PreservedGates)busy.Add(gate.Shape);
        foreach(var lawn in layout.Commons)busy.Add(lawn.Bound);
        foreach(var lane in layout.Greenways)
            for(int i=1;i<lane.Length;i++)busy.Strip(lane[i-1],lane[i],2,double.PositiveInfinity);
        foreach(var road in layout.UpgradeRoads)
            busy.Strip(road.A,road.B,road.HalfWidth,double.PositiveInfinity);
        if(layout.UpgradeTerminal!=null)
        {
            busy.Add(layout.UpgradeTerminal.Plot);
            busy.Add(layout.UpgradeTerminal.Walk);
        }
        foreach(var feature in layout.Courtyards)
        {
            double r=feature.Radius;
            var p=feature.Centre;
            var quad=CityGeometry.Quad(p,feature.Axis,r,r);
            Check(feature.Planted && layout.InCourtyard(p,.01),"unreserved planting");
            Check(!busy.Occupies(quad),"garden on occupied land at "+p+" "+feature.Kind+" era="+city.Era+" work="+work);
            Check(!CityLayout.OnRoad(city.Graph,quad) && !CityLayout.OnWall(city,quad) &&
                !city.Site.Interferes(quad) && CityLayout.GroundOnBank(city,quad) &&
                CityLayout.OnLand(city,p,quad),"unsafe planting at "+p+" "+feature.Kind);
            for(int k=0;k<feature.TreeCount;k++)
            {
                var (q,size,seed)=feature.TreeAt(k);
                var delta=q-p;
                // 5.8 m palms at 1.12 maximum height and .65 wind
                // envelope have the broadest supported crown.
                double reach=Math.Max(Math.Abs(CityPoint.Dot(delta,feature.Axis)),
                    Math.Abs(CityPoint.Cross(delta,feature.Axis)))+size*5.8*1.12*.65;
                Check(reach<=r,"tree canopy leaves its surveyed plot, seed "+seed);
            }
            busy.Add(quad);
        }
        return layout.Courtyards.Count;
    }

    static void Courtyards()
    {
        var kinds=new HashSet<CityYardKind>();
        int total=0,staged=0;
        CityLayout previous=null;
        CityGrowth old=null;
        for(int era=0;era<=5;era++)
        {
            var town=Grow(era,era==5);
            var plan=CityLayout.Build(town);
            plan.FinishApproaches(town);
            var road=town.Graph.Encode();
            var timer=System.Diagnostics.Stopwatch.StartNew();
            CityAmenities.Place(town,plan);
            timer.Stop();
            Check(road.SequenceEqual(town.Graph.Encode()),"courtyard changed the street graph");
            int count=InspectCourtyards(town,plan,false);
            var spots=plan.Courtyards.ToArray();
            int roots=spots.Sum(g=>g.TreeCount);
            int large=spots.Count(g=>g.Radius>=6);
            Console.WriteLine($"courtyards {era}: {count}, large {large}, trees {roots}, all amenities {timer.Elapsed.TotalMilliseconds:F1} ms");
            foreach(var spot in spots)kinds.Add(spot.Kind);
            Check(count<=1900 && (era<2 || roots>0),"empty or excessive planting in era "+era);
            Check(era>=2 || !spots.Any(g=>g.Kind==CityYardKind.FountainCourt),"modern fountain in early town");
            CityAmenities.Place(town,plan);
            Check(spots.SequenceEqual(plan.Courtyards),"repeated survey changed planting");
            var near=CityStreetYards.Survey(town,plan,new CityPoint(11,-8),72);
            var far=CityStreetYards.Survey(town,plan,default,230);
            Check(near.Where(g=>g.Planted).All(g=>far.Contains(g)),"planting changed on pan");
            foreach(var spot in far)
                if(!spot.Planted)Check(!plan.InCourtyard(spot.Centre,spot.Radius),"doorstep item on a tree");
            total+=count;
            if(previous!=null)
            {
                foreach(int phase in new[]{1,CityLayout.OpenUpgradeRoads-1,CityLayout.OpenUpgradeRoads,CityUpgradeSchedule.Steps-1})
                {
                    var step=CityLayout.StageUpgrade(old,previous,town,plan,phase,CityUpgradeSchedule.Steps);
                    staged+=InspectCourtyards(step.city,step.layout,true);
                }
            }
            old=town;
            previous=plan;
        }
        // An open residential block cut by an off-centre creek, a steep
        // bank, a railway, a working field and a future right of way.
        for(int era=1;era<=5;era+=2)
        for(int run=0;run<8;run++)
        {
            var site=new CitySite{Seed=(ulong)(run+511),Terrain=new Creek(),HalfExtent=220};
            site.ReserveRightOfWay(new CityPoint(-82,-122),new CityPoint(-82,128),4.2);
            var town=new CityGrowth(site){Era=era,Population=520};
            town.Graph.Insert(new CityPoint(58,-127),new CityPoint(58,127),StreetClass.Rail,(byte)era);
            CityLayout Build()
            {
                var plan=new CityLayout();
                var u=CityPoint.FromAngle(run*.261);
                var lot=new CityLot{Zone=CityZone.Old,Outline=CityGeometry.Quad(default,u,110,108).ToList()};
                var hall=new CityBuilding{Centre=new CityPoint(-46,18),Kind=CityBuildingKind.Hall,
                    Axis=u,Width=20,Depth=12,Storeys=1};
                hall.Footprint=CityGeometry.Quad(hall.Centre,u,10,6);
                lot.Buildings.Add(hall);
                plan.Lots.Add(lot);
                plan.Lots.Add(new CityLot{Zone=CityZone.Field,Outline=
                    CityGeometry.Quad(new CityPoint(-6,60),u,21,13).ToList()});
                CityAmenities.Place(town,plan);
                return plan;
            }
            var first=Build();
            Check(first.Courtyards.SequenceEqual(Build().Courtyards),"non-deterministic courtyard placement");
            int count=InspectCourtyards(town,first,false);
            Check(count>=10,"large vacant block still barren");
            foreach(var item in first.Courtyards)
            {
                kinds.Add(item.Kind);
                var p=item.Centre;
                double projection=item.Radius*(Math.Abs(item.Axis.X)+Math.Abs(item.Axis.Y));
                Check(Math.Abs(p.X-23)>projection+.64 && Math.Abs(p.Y+31)>projection+1.55,
                    "planting spans narrow water or steep bank: "+p);
            }
            total+=count;
        }
        Check(kinds.Count==7 && staged>0,"missing composition or construction samples "+string.Join(",",kinds));
        Console.WriteLine($"PASS planting {total} plots, {staged} active work checks, {kinds.Count} compositions");
    }

    internal static void Run()
    {
        Housing();
        Courtyards();
        ParkBlocks();
        StreetCheck();
        var city=Grow(5);
        var plan=CityLayout.Build(city);
        plan.FinishApproaches(city);
        CityAmenities.Place(city,plan);
        var facilities=plan.Lots.SelectMany(l=>l.Buildings).Where(b=>CityAmenities.Is(b.Kind)).ToList();
        foreach(var kind in new[]{CityBuildingKind.PocketPark,CityBuildingKind.PublicToilet,
            CityBuildingKind.Recreation,CityBuildingKind.Eatery})
            Check(facilities.Any(b=>b.Kind==kind),"no "+kind+" in a mature city with vacant streets");
        var homes=plan.Lots.SelectMany(l=>l.Buildings).Where(b=>CityAmenities.Residents(b)>0).ToArray();
        var survey=CityAmenities.Housing(city,plan);
        Check(homes.Length>0 && survey.addresses==homes.Length && survey.residents==homes.Sum(CityAmenities.Residents),
            "actual completed housing count");
        CityAmenities.Place(city,plan);
        Check(CityAmenities.Housing(city,plan)==survey,"repeat survey duplicated homes");
        Console.WriteLine($"PASS amenities {facilities.Count}, homes {survey.addresses} residents +{survey.residents}");
    }
}
