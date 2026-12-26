// Full street renderer, D3D11 standalone. Use -cityMode EraRooms -earthWidth 256.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class TownArchitecture
    {
        internal static string[] SectionFamilies()=>Enum.GetNames(typeof(CultureStyle));
    }

    public sealed partial class TownCivilizationDemo
    {
        internal TownSite OtherCouncilSite()=>catalog.Sites.Where(s=>!s.Village && s.Population>500)
            .Where(s=>CityStreetHouses.RegionOf(s.ArchitectureFamily??s.Family)==CityStreetHouses.Region.East)
            .OrderByDescending(s=>s.Population).FirstOrDefault();
    }

    internal sealed partial class LivingCitySurface
    {
        internal CityInteriorUse RoomProgram(CityBuilding b) => ProgramOf(b,1);
        internal void AtHouseTime(int minute) => InteriorMinuteOverride=(minute+(int)(interiorKey%37)-18+1440)%1440;
        internal string SectionInfo => $"{family} {OpenRoom.Kind} E{plan.Era} {roomMesh.name} {InteriorVertices} verts {RoomScale:F2} people={Indoors} sides={OutlineSides} door={doorX:F2} offset={floorOffset:F2}";
        internal int OutlineSides => roundBin?stiltBin?8:12:roomSides;
        internal int RoomAge => roomEra;
        internal string RoomFamily => family;
        internal int AgeOf(CityBuilding b)=>BuildingEra(b);
        internal bool HasSeparateFacade(CityBuilding old,CityBuilding current)
        {
            int v=CityStreetHouses.Variant(old.Centre);
            var house=Model(old,v,true);
            return house && house!=Model(current,v,true) && CityStreetHouses.TryFittings(house,out var details)
                && details.HalfWidth>0 && details.HalfDepth>0;
        }
        internal bool RoomAligned=>Quaternion.Angle(Alignment(OpenRoom.Axis),roomRotation)<.05f;
        internal string RoomMeasurement
        {
            get
            {
                var box=roomMesh.bounds;
                var centre=floorOffset+Vector3.Scale(box.center,RoomScale);
                var size=Vector3.Scale(box.size,RoomScale);
                var angle=Quaternion.Angle(Alignment(OpenRoom.Axis),roomRotation);
                return $"lot={lotSize:F3} occupied={size:F3} centre={centre:F3} angle={angle:F4}";
            }
        }
        internal bool PreservedBase=>foundation && (OpenRoom.Kind!=CityBuildingKind.TownCentre || forecourt);
        internal bool YardActive=>openYard.HasValue;
        internal bool SideEntry(CityBuilding b)=>StreetHouse(b) && CityStreetHouses.TryFittings(
            Model(b,CityStreetHouses.Variant(b.Centre),true),out var f) && Mathf.Abs(f.FrontDoor)>.1f;
        internal bool RoomFits()
        {
            if(roundBin || openYard.HasValue)return true;
            if(roomSides>0 && roomDeck.Sides==0)
            {
                bool Fits(Mesh piece)
                {
                    if(!piece)return true;
                    var b=piece.bounds;
                    var min=floorOffset+Vector3.Scale(b.min,RoomScale);
                    var max=floorOffset+Vector3.Scale(b.max,RoomScale);
                    return Mathf.Max(-min.x,max.x)<=lotSize.x*.5f+.001f &&
                        Mathf.Max(-min.z,max.z)<=lotSize.z*.5f+.001f;
                }
                return Fits(roomMesh) && Fits(lowerStorey) && upperWalls.All(Fits);
            }
            Vector3 size=Vector3.Scale(roomMesh.bounds.size,RoomScale);
            return size.x<=lotSize.x+.15f && size.z<=lotSize.z+.15f;
        }

        // Two adjacent towns can share the broad wall region yet have
        // different roofs and windows. Exercise the real HouseMesh lookup
        // on disposable banks with a deliberately identical address.
        internal string NeighbourFacades()
        {
            var kinds=TownArchitecture.SectionFamilies();
            var home=plan.Layout.Lots.SelectMany(l=>l.Buildings)
                .First(b=>b.Kind==CityBuildingKind.House && StreetHouse(b) && b.RuralEra<=0);
            int v=CityStreetHouses.Variant(home.Centre);
            int design=CityStreetHouses.Design(v,RoomKey(home));
            var root=new LivingCitySurface(this){plan=this.plan};
            var other=new LivingCitySurface(root){plan=this.plan};
            int shared=0,isolated=0,crossed=0;
            string first=null;
            foreach(var f in kinds)
            foreach(bool detail in new[]{false,true})
            {
                root.family=f;
                root.region=CityStreetHouses.RegionOf(f);
                root.activeArt=new ModelBank(f,plan.Era);
                int slot=HouseSlot(home.Kind,design,detail,false);
                var expected=CityStreetHouses.Build(f,plan.Era,home.Kind,design,detail);
                root.houses[slot]=expected;
                try
                {
                    foreach(var g in kinds)
                    {
                        other.region=CityStreetHouses.RegionOf(g);
                        if(other.region!=root.region)continue;
                        other.family=g;
                        other.activeArt=new ModelBank(g,plan.Era);
                        var candidate=other.HouseMesh(home,v,detail);
                        try
                        {
                            if(!candidate || (candidate==expected)!=(f==g) ||
                                other.HouseMesh(home,v,detail)!=candidate)
                            {
                                first??=f+" / "+g;
                                crossed++;
                            }
                            else if(f==g)shared++;
                            else isolated++;
                        }
                        finally { if(candidate && candidate!=expected)UnityEngine.Object.Destroy(candidate); }
                    }
                }
                finally { UnityEngine.Object.Destroy(expected); }
            }
            if(crossed>0 || isolated==0 || shared!=2*kinds.Length)
                throw new InvalidOperationException($"Wrong neighbouring facades={crossed} first={first} shared={shared} isolated={isolated}");
            return $"NEIGHBOURS same style hits={shared} distinct styles in the same wall region={isolated} leaks={crossed}";
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void CheckSectionLibrary()
        {
            int surveyed=0;
            var families=TownArchitecture.SectionFamilies();
            foreach(string family in families)
            {
                var hall=TownArchitecture.StreetMesh(family,TownBuildingKind.Hall,0,false);
                var plinth=TownArchitecture.CouncilBase(family);
                Check(plinth && plinth.vertexCount>500 && plinth.bounds.size.x<=hall.bounds.size.x+.001f &&
                    plinth.bounds.size.z<=hall.bounds.size.z+.001f,"missing exterior foundation "+family);
                UnityEngine.Object.Destroy(plinth);
                for(int v=0;v<3;v++)
                {
                    var cottage=TownArchitecture.StreetMesh(family,TownBuildingKind.Cottage,v,false);
                    var yard=TownArchitecture.CottageYard(family,v);
                    if(yard)
                    {
                        var ext=cottage.bounds;
                        ext.Expand(.012f);
                        Check(yard.vertexCount>0 && ext.Contains(yard.bounds.min) && ext.Contains(yard.bounds.max),
                            $"detached yard or terrace moved {family} v{v}");
                        UnityEngine.Object.Destroy(yard);
                    }
                    else Check(v==2 && (family is "Corporate" or "Aosong" or "China"),"missing wing "+family);
                    bool camp=TownArchitecture.CampWallStyle(family);
                    var mesh=camp?cottage:CityModernModels.Hut(family,v);
                    var shape=camp?TownArchitecture.CottageSection(family,v):CityModernModels.HutSection(CityModernModels.StyleOf(family),v);
                    // With an odd number of sides the negative X extremum
                    // lies on an edge. A circumscribed box is too large.
                    for(int i=0;i<Math.Max(4,shape.Sides);i++)
                    {
                        float angle=i*2*Mathf.PI/Math.Max(1,shape.Sides);
                        float x=shape.Floor.x+.5f*shape.Width*(shape.Sides==0?(i<2?1:-1):Mathf.Cos(angle));
                        float z=shape.Floor.z+.5f*shape.Depth*(shape.Sides==0?(i%2==0?1:-1):Mathf.Sin(angle));
                        Check(x>=mesh.bounds.min.x-.005f && x<=mesh.bounds.max.x+.005f &&
                            z>=mesh.bounds.min.z-.005f && z<=mesh.bounds.max.z+.005f,
                            $"wall outside {family} v{v} {x},{z} {mesh.bounds}");
                    }
                    if(camp?family=="Ojibwe":CityModernModels.StyleOf(family)==CityModernModels.ModernStyle.South)
                        Check(shape.Sides==0,"rectangular lodge misclassified "+family);
                    else Check(shape.Sides>=9,"round cottage misclassified "+family);
                    var kit=new CityInteriorArt(CityInteriorUse.Residence,0,TownArchitecture.ResolveAcademyStyle(family),
                        11,1,1,polygon:shape.Sides,family:family);
                    var floor=kit.Furnish();
                    Check(floor.vertexCount>2000 && floor.bounds.size.x<10.5f && floor.bounds.size.z<8.5f,"hut footprint error");
                    UnityEngine.Object.Destroy(floor);
                    for(int j=0;j<4;j++)
                    {
                        var wall=kit.UpperWall(j);
                        Check(wall && wall.vertexCount>12,"empty wall group "+family);
                        UnityEngine.Object.Destroy(wall);
                    }
                    surveyed++;
                }
            }
            Report($"LIBRARY {surveyed} regional huts, {surveyed} cottage variants, {families.Length} council foundations");
            foreach(var role in new[]{CityLandmarkKind.Stadium,CityLandmarkKind.HelixTower,CityLandmarkKind.Observatory})
            {
                var (w,d,n)=CityLandmarkPlanner.Minimum(role);
                var deck=new CityInteriorDeck(role,w,d,2,n,1);
                var use=role==CityLandmarkKind.Stadium?CityInteriorUse.Athletics:role==CityLandmarkKind.HelixTower?
                    CityInteriorUse.Office:CityInteriorUse.Observation;
                var art=new CityInteriorArt(use,5,TownArchitecture.AcademyStyle.Huaxia,32,2,n,polygon:deck.Sides,venue:deck);
                var floor=art.Furnish();
                Check(floor && floor.bounds.size.x<w && floor.bounds.size.z<d && floor.bounds.size.x>12,"bad deck "+role);
                UnityEngine.Object.Destroy(floor);
                var lower=art.Understorey();
                Check(lower.vertexCount>200,"missing lower gallery");
                UnityEngine.Object.Destroy(lower);
            }
            Report("LIBRARY 3 curved landmark decks");
        }

        static async Task CheckEraRooms()
        {
            app.SetFieldSaveTestPause(true);
            CheckSectionLibrary();
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            float unit=(float)(2*Math.PI/app.World.Width/site.Scale);
            LivingCitySurface street=null;
            async Task Look(CityBuilding b,string name,bool dwelling,int expected=-1)
            {
                street.SetInteriorMode(1);
                var p=new Vector2((float)b.Centre.X,(float)b.Centre.Y);
                float ppm=Mathf.Min(64f,(b.Kind==CityBuildingKind.Hall?625f:800f)/(float)Math.Max(b.Width,b.Depth));
                await CentreOn(site.Offset(p),unit*ppm);
                await Wait(()=>street.StreetsOpaque && street.InteriorReveal<.005f && street.HousesDrawn>0,"closed lot",25);
                await Frames(8);
                Check(street.OpenRoom==null && !street.RoomAt(street.Frame.Viewport.center,out _),"roof opened without switch");
                Shot(name+"-outside");
                street.SetInteriorMode(2);
                if(street.OpenRoom!=b) street.ToggleRoom(b);
                await Wait(()=>street.OpenRoom==b && street.InteriorReveal>.999f,"opening "+name,10);
                await Frames(6);
                Report(name+" "+street.SectionInfo+" "+street.RoomMeasurement);
                Check(street.InteriorVertices>(street.YardActive?100:1000) && street.InteriorSheltered!=street.YardActive,"room or rain cover "+name);
                Check(street.RoomAligned && street.RoomFits(),"incorrect orientation or oversized room "+name+" "+street.RoomMeasurement);
                if(expected>=0)Check(street.RoomAge==expected,"wrong period "+name);
                if(b.Kind is CityBuildingKind.Hall or CityBuildingKind.TownCentre)Check(street.PreservedBase,"lost stone base");
                if(b.Kind==CityBuildingKind.Store)Check(street.OutlineSides==8,"lost octagonal store");
                if(dwelling)
                {
                    foreach(int t in new[]{397,430,730,1240,1390})
                    {
                        street.AtHouseTime(t);
                        await Frames(6);
                        Report($"{t} {street.InteriorPose} {street.InteriorProcess} lights={street.InteriorLights} actors={street.Indoors}");
                        Check(street.Indoors>0,"missing household "+name);
                        if(t==397)Check(street.InteriorPose==LabourCycle.Cook && street.InteriorMovingParts>0,"kitchen not active");
                        if(t==1240)Check(street.InteriorProcess.Contains("电视")== (street.RoomAge==5) && street.InteriorLights>0,"incorrect leisure "+name);
                        if(t==1390)Check(street.InteriorPose==LabourCycle.Rest && street.InteriorLights==0,"rest or lighting "+name);
                        if(t==397 || t==1240)Shot(name+"-"+t);
                    }
                }
                else Shot(name);
                if(street.InteriorFloors>1)
                {
                    Check(street.SelectInteriorFloor(2),"blocked second storey");
                    await Frames(15);
                    if(name=="rowhouse")Shot("rowhouse-upstairs");
                    Check(street.SelectInteriorFloor(1),"blocked ground storey");
                }
                street.InteriorMinuteOverride=720;
                street.SetInteriorMode(1);
                await Wait(()=>street.InteriorReveal==0 && !street.InteriorSheltered,"restoring "+name,10);
            }
            try
            {
                if(FilmOption("-districtStyles",0)>0)
                {
                    CityMapLayer.PreviewEra=2;
                    await CentreOn(site.Location,unit*6);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key &&
                        demo.Streets.Plan?.Era==2 && demo.Streets.Paved && demo.Streets.StreetsOpaque,"neighbour style test",90);
                    Report(demo.Streets.NeighbourFacades());
                    return;
                }
                if(FilmOption("-walkStyles",0)>0)
                {
                    // Hold geography, residents and time of day fixed. Only alter the
                    // QA city's manual architectural style and the roadmap preview.
                    // Go through the normal catalogue and street renderer so a stale
                    // street cache cannot hide behind a freshly built studio mesh.
                    int key=site.Key;
                    var local=EmpireCraft.Core.CityExtension.GetOrCreate(site.City);
                    var original=local.map_style;
                    bool manual=local.map_style_by_hand;
                    int opened=0;
                    try
                    {
                        local.map_style_by_hand=true;
                        foreach(var style in TownArchitecture.SectionFamilies().Skip(FilmOption("-skipStyles",0))
                            .Take(FilmOption("-styleCount",int.MaxValue)))
                        {
                            local.map_style=style;
                            await Wait(()=>demo.FindSiteForCity(key)?.ArchitectureFamily==style,"catalogue "+style,15);
                            site=demo.FindSiteForCity(key);
                            for(int era=0;era<=5;era++)
                            {
                                CityMapLayer.PreviewEra=era;
                                await CentreOn(site.Location,unit*6);
                                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==key &&
                                    demo.Streets.RoomFamily==style && demo.Streets.Plan?.Era==era &&
                                    demo.Streets.Paved && demo.Streets.StreetsOpaque,$"{style} E{era} ready",100);
                                street=demo.Streets;
                                var house=street.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                                    .Where(b=>b.Width>3.15 && b.Depth>3.15 && b.Construction==0 && b.Facility==null &&
                                        b.Kind==(era==0?CityBuildingKind.Hut:CityBuildingKind.House) &&
                                        street.RoomProgram(b)==CityInteriorUse.Residence &&
                                        (era<4 || !street.Plan.City.IsHistoric(b.Centre)))
                                    .OrderBy(b=>b.Centre.Length).FirstOrDefault();
                                Check(house!=null,$"no residential lot {style} E{era}");
                                string label=$"visit-{style}-E{era}";
                                await Look(house,label,true,era);
                                Check(street.RoomFamily==style,"architecture changed during visit "+label);
                                opened++;
                            }
                        }
                        Check(opened>0,"empty style range");
                        Report($"WALK styles={opened/6} homes={opened} captures={opened*3}");
                    }
                    finally
                    {
                        local.map_style=original;
                        local.map_style_by_hand=manual;
                    }
                    return;
                }
                for(int era=0;era<=5;era++)
                {
                    CityMapLayer.PreviewEra=era;
                    await CentreOn(site.Location,unit*6);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Plan?.Era==era &&
                        demo.Streets.Paved && demo.Streets.StreetsOpaque,"plan E"+era,100);
                    street=demo.Streets;
                    var lots=street.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                        .Where(b=>b.Width>3.15 && b.Depth>3.15 && b.Construction==0 && !(b.Facility?.Construction>0))
                        .OrderBy(b=>b.Centre.Length).ToArray();
                    Report($"E{era} surveyed {lots.Length} lots "+string.Join(" ",lots.GroupBy(b=>b.Kind).Select(g=>$"{g.Key}({g.First().Width:F1}x{g.First().Depth:F1})")));
                    var home=lots.FirstOrDefault(b=>b.Facility==null && street.RoomProgram(b)==CityInteriorUse.Residence &&
                        (era==0?b.Kind==CityBuildingKind.Hut:b.Kind==CityBuildingKind.House) && (era<4 || !street.Plan.City.IsHistoric(b.Centre)));
                    Check(home!=null,"no surveyed home E"+era);
                    await Look(home,"home-"+era,true,era);
                    if(era==0)
                    {
                        foreach(var type in new[]{CityBuildingKind.Store,CityBuildingKind.Kiln,CityBuildingKind.Hearth})
                        {
                            var yard=lots.FirstOrDefault(b=>b.Kind==type);
                            if(yard!=null)await Look(yard,"yard-"+type,false);
                        }
                    }
                    if(era==5)
                    {
                        // An unprotected modern lot carrying an older dwelling.
                        // Never alter the live city, its leases or its ledger.
                        for(int vintage=1;vintage<=4;vintage++)
                        {
                            var old=new CityBuilding{Kind=CityBuildingKind.House,Storeys=1,Centre=home.Centre,RuralEra=vintage};
                            Check(street.AgeOf(old)==vintage,"old house inherited city period "+vintage);
                            Check(street.HasSeparateFacade(old,home),"old house lost its facade "+vintage);
                        }
                        Report("E5 preserved rural eras 1..4");
                        var side=lots.FirstOrDefault(b=>b.Kind==CityBuildingKind.House && !street.Plan.City.IsHistoric(b.Centre) &&
                            street.RoomProgram(b)==CityInteriorUse.Residence && street.SideEntry(b));
                        if(side!=null)await Look(side,"side-door",true,5);
                        var historic=lots.FirstOrDefault(b=>b.Kind==CityBuildingKind.House && b.Storeys<3 &&
                            street.RoomProgram(b)==CityInteriorUse.Residence && street.Plan.City.IsHistoric(b.Centre));
                        if(historic!=null)await Look(historic,"old-quarter",true,3);
                        var high=lots.First(b=>b.Storeys>=2 && b.Kind==CityBuildingKind.Rowhouse);
                        await Look(high,"rowhouse",false);
                    }
                    foreach(var kind in new[]{CityBuildingKind.Longhouse,CityBuildingKind.Hall,CityBuildingKind.TownCentre})
                    {
                        if(era!=0 && era!=2)continue;
                        var lot=lots.FirstOrDefault(b=>b.Kind==kind);
                        if(lot!=null)await Look(lot,kind+"-"+era,kind==CityBuildingKind.Longhouse,kind==CityBuildingKind.Longhouse?0:era);
                    }
                }
                var other=demo.OtherCouncilSite();
                if(other!=null)
                {
                    site=other;
                    unit=(float)(2*Math.PI/app.World.Width/site.Scale);
                    noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    foreach(int age in new[]{0,2,3})
                    {
                        CityMapLayer.PreviewEra=age;
                        await CentreOn(site.Location,unit*6);
                        await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Plan?.Era==age &&
                            demo.Streets.Paved && demo.Streets.StreetsOpaque,"second region E"+age,85);
                        street=demo.Streets;
                        var lots=street.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                            .Where(b=>b.Construction==0 && b.Facility==null && b.Width>3.15 && b.Depth>3.15)
                            .OrderBy(b=>b.Centre.Length).ToArray();
                        var house=lots.FirstOrDefault(b=>b.Kind==(age==0?CityBuildingKind.Hut:CityBuildingKind.House)
                            && street.RoomProgram(b)==CityInteriorUse.Residence);
                        if(house!=null)await Look(house,"east-home-"+age,true,age);
                        if(age!=2)continue;
                        var council=lots.FirstOrDefault(b=>b.Kind==CityBuildingKind.Hall);
                        if(council!=null)await Look(council,"east-council",false);
                        // Photograph a second frontage to exercise the reverse
                        // wall cut as well as the staircase and forecourt.
                        var second=street.Plan.Layout.Lots.SelectMany(l=>l.Buildings)
                            .FirstOrDefault(b=>b.Kind==CityBuildingKind.Hall && b!=council && b.Construction==0);
                        if(second!=null)await Look(second,"east-steps",false);
                    }
                }
            }
            finally
            {
                if(street!=null){street.InteriorMinuteOverride=-1;street.SetInteriorMode(1);}
                CityMapLayer.PreviewEra=-1;
            }
        }
    }
}
#endif
