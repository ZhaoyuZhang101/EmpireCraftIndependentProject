using System;
using System.Collections.Generic;
using System.Linq;
using Orbis.Flat;

internal static class CityAmenityRegression
{
    sealed class Land : ICityGroundLimits
    {
        public bool IsWater(double x,double y)=>false;
        public bool IsSteep(double x,double y)=>false;
        public bool StopRoad(double x,double y)=>false;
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
        foreach(var part in art)
            for(int i=1;i<lawn.Walk.Length;i++)
                Check(CityGeometry.SegmentDistance(part.Position,lawn.Walk[i-1],lawn.Walk[i],out _)>=1.37+Math.Min(1.2,part.Radius),
                    "garden entrance crosses "+part.Kind);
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

    internal static void Run()
    {
        Housing();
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
