#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetPaving
    {
        // Check the actual two pavements across the bevel. A centreline
        // can be connected while both corners of the entrance are floating.
        internal int CheckParkLip(CityCommon garden)=>CheckParkLip(garden.Kerb,garden.Axis);
        internal int CheckParkLip(CityPoint kerb,CityPoint u)
        {
            var v=u.Perp;
            int misses=0;
            for(int across=-8;across<=8;across++)
            for(int along=-20;along<=10;along++)
            {
                var q=kerb+u*(along*.10)+v*(across*.16);
                bool hit=false;
                static double Side(Vector3 a,Vector3 b,CityPoint p)=>
                    (b.x-a.x)*(p.Y-a.z)-(b.z-a.z)*(p.X-a.x);
                for(int i=0;i<triangles.Count;i+=3)
                {
                    int k=triangles[i];
                    var a=vertices[k];
                    if(a.y<.05f || normals[k].y<.65f)continue;
                    var b=vertices[triangles[i+1]];var c=vertices[triangles[i+2]];
                    if(q.X<Math.Min(a.x,Math.Min(b.x,c.x)) || q.X>Math.Max(a.x,Math.Max(b.x,c.x)) ||
                        q.Y<Math.Min(a.z,Math.Min(b.z,c.z)) || q.Y>Math.Max(a.z,Math.Max(b.z,c.z)))continue;
                    if(Side(a,b,q)>1e-5 || Side(b,c,q)>1e-5 || Side(c,a,q)>1e-5)continue;
                    hit=true;break;
                }
                if(!hit)misses++;
            }
            return misses;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task InspectNeighbourhood(float unit,float angle,bool details)
        {
            var view=demo.Streets;var plan=view.Plan;var layout=plan.Layout;
            var additions=layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Infill).ToArray();
            var uses=additions.Where(b=>CityAmenities.Is(b.Kind)).OrderBy(b=>b.Centre.Length).ToArray();
            var homes=additions.Where(b=>!CityAmenities.Is(b.Kind)).ToArray();
            int walks=layout.Greenways.Count(p=>layout.IsResidentialWalk(p));
            int key=site.Key;
            Report($"INFILL #{key} homes={homes.Length} walks={walks} greens={layout.GardenParts.Count} "+
                string.Join(" ",uses.GroupBy(b=>b.Kind).Select(g=>$"{g.Key}={g.Count()}")));
            Check(uses.GroupBy(b=>b.Kind).Count()==4 && homes.Length>0,"missing service or home");
            Check(homes.Any(b=>b.Centre.Length<180) && uses.Any(b=>b.Centre.Length<180),"vacant centre");
            var parcels=new CityParcelIndex();
            foreach(var lot in layout.Lots)
            {
                if(lot.Zone==CityZone.Field)parcels.Add(lot.Outline.ToArray());
                foreach(var b in lot.Buildings)if(!b.Infill)parcels.Add(b.Footprint);
            }
            foreach(var b in additions)
            {
                Check(!CityLayout.OnRoad(plan.City.Graph,b.Footprint) && !CityLayout.OnWall(plan.City,b.Footprint)
                    && CityLayout.GroundOnBank(plan.City,b.Footprint) && !plan.City.Site.Interferes(b.Footprint),
                    "encroachment "+b.Kind+" at "+b.Centre);
                for(int i=0;i<4;i++)
                    Check(!parcels.Blocked(b.Footprint[i],b.Footprint[(i+1)%4],.03),"roof crosses "+b.Centre);
                parcels.Add(b.Footprint);
            }
            int verifiedDoors=0;
            foreach(var b in additions)
            {
                Check(b.FrontDoorReady && b.EntryRun>0 && layout.HeritageObstructs((b.EntryKerb+b.FrontStep)*.5,.1),
                    "missing reserved doorstep "+b.Centre);
                var walk=b.EntryStrip(.035);
                Check(plan.City.Graph.InPaving(b.EntryKerb,.04) ||
                    layout.Greenways.Any(l=>layout.IsResidentialWalk(l) &&
                        CityGeometry.SegmentDistance(b.EntryKerb,l[0],l[1],out _)<=1.30),"disconnected doorstep "+b.Centre);
                Check(!CityLayout.OnWall(plan.City,walk) && !CityLayout.OnRoad(plan.City.Graph,walk,.02) &&
                    !plan.City.Site.Interferes(walk) && CityLayout.GroundOnBank(plan.City,walk),
                    "threshold conflict "+b.Centre);
                verifiedDoors++;
            }
            Report($"APPROACH #{key} doors={verifiedDoors} angled={additions.Count(b=>b.EntryShift!=0)} shared gardens={layout.Commons.Count}");
            void Dry(string caption)
            {
                var wet=view.Moisture;var origin=view.Frame.Centre;
                view.ClearCartWeather(nav.SurfaceMaterial,
                    ()=>view.Tick(nav,demo.CityMaps,site,angle,0,view.Town,0),
                    ()=>Shot(caption));
                Check(view.Frame.Centre==origin && view.Moisture==wet,"weather inspection did not restore");
            }
            Dry($"day-{key}");
            if(!details)return;
            var green=layout.Commons.OrderBy(g=>g.Centre.Length).FirstOrDefault();
            Report(CityLeisureRegression.Run(green));
            var census=CityAmenities.Housing(plan.City,layout);
            Report($"RESIDENTIAL #{key} buildings={census.addresses} residents={census.residents}");
            Check(census.addresses>0 && census.residents>=3*census.addresses,"no residential space");
            async Task Focus(CityPoint at,float ppm,string caption)
            {
                await CentreOn(site.Offset(new Vector2((float)at.X,(float)at.Y)*CityViewTerrain.TownMetresPerCityMetre),unit*ppm);
                await Wait(()=>view.Plan==plan && view.HousesDrawn>0 && view.LampSurveyReady,"street details "+caption,30);
                await Frames(15);
                Shot(caption);
            }
            await Wait(()=>view.LampSurveyReady,"street lighting survey",20);
            Report(view.CheckStreetFurniture());
            Check(view.StreetBins>0 && view.StreetBenches>0 && view.ModernLampFittings>0,"missing street furniture");
            var chair=view.FirstStreetBench;var bin=view.FirstStreetBin;
            await Frames(80);
            int visits=0,seats=0;
            view.ClearCartWeather(nav.SurfaceMaterial,
                ()=>view.Tick(nav,demo.CityMaps,site,angle,0,view.Town,0),
                ()=>
                {
                    for(int i=0;i<176;i++)
                    {
                        view.Tick(nav,demo.CityMaps,site,angle,.12f,view.Town,.12f);
                        var summary=view.CheckLeisureVisits();
                        if(view.ActiveLeisureVisits>visits || view.SeatedVisitors>seats)
                        {
                            Report($"DAY {i} {summary}");
                            if(view.SeatedVisitors>0 && seats==0)Shot("visitors");
                        }
                        visits=Math.Max(visits,view.ActiveLeisureVisits);
                        seats=Math.Max(seats,view.SeatedVisitors);
                    }
                });
            Report($"VISITS #{key} visible={visits} seated={seats}");
            Check(visits>0 && seats>0,"no resident reached a neighbourhood seat in clear weather");
            foreach(var group in uses.GroupBy(b=>(b.Kind,CityAmenities.Variant(b))))
            {
                var first=group.First();
                Report($"SAMPLE {first.Kind} {group.Key.Item2} {first.Centre}");
                await Focus(first.Centre,24,$"amenity-{first.Kind}-{group.Key.Item2}");
                CheckAmenityLife(view,first,angle);
            }
            Check(green!=null && green.Centre.Length<130,"empty residential core by the palace");
            var planted=layout.GardenParts.Where(t=>CityGeometry.Contains(green.Bound,t.Position)).ToList();
            var trees=planted.Count(t=>t.Kind is CityGardenKind.Avenue or CityGardenKind.Grove);
            Check(planted.Count(t=>t.Kind==CityGardenKind.ParkSeat)==2 && green.Pavilion.HasValue &&
                planted.Count(t=>t.Kind==CityGardenKind.FlowerBed)>=2,"large civic garden unfurnished");
            int unpaved=0;
            foreach(bool coarse in new[]{true,false})
            {
                var sheet=CityStreetPaving.Bake(plan.City,layout,green.Centre,130,lowDetail:coarse);
                unpaved+=sheet.CheckParkLip(green);
                Report($"GREEN court={green.Centre} area={CityGeometry.SignedArea(green.Bound):F1} trees={trees} "+
                    $"coarse={coarse} paths={sheet.FrontPaths} lawns={sheet.CommonLawns} links={sheet.ParkConnections}");
                for(int k=1;k<green.Circuit.Length;k++)
                    Check(sheet.Footways.Any(edge=>edge.a.Equals(green.Circuit[k-1]) && edge.b.Equals(green.Circuit[k])),
                        "broken walk on circuit "+k);
                Check(sheet.FrontPaths>0 && sheet.CommonLawns>0 && trees>1 &&
                    sheet.Footways.Any(edge=>edge.b.Equals(green.Centre)),
                    "green cut off from the pedestrian network");
            }
            Report($"PARK LIP missing={unpaved}/1054 street={green.Walk[0]} kerb={green.Kerb}");
            await Focus(green.Centre,13,"neighbourhood-green");
            int seen=0,sitting=0,back=0;
            CityAmenityVisit firstGuest=null;
            TownCrowdResident who=null;
            bool rejoined=false;
            view.ClearCartWeather(nav.SurfaceMaterial,
                ()=>view.Tick(nav,demo.CityMaps,site,angle,0,view.Town,0),
                ()=>
                {
                    for(int i=0;i<1250;i++)
                    {
                        view.Tick(nav,demo.CityMaps,site,angle,.14f,view.Town,.14f);
                        var guests=view.GardenGuests(green);
                        if(guests.at>0)view.CheckLeisureVisits();
                        if(guests.sitting>0 && sitting==0)
                        {
                            firstGuest=view.SeatedInGarden(green);
                            who=firstGuest.Person;
                            Shot("garden-visitor");
                        }
                        seen=Math.Max(seen,guests.at);
                        sitting=Math.Max(sitting,guests.sitting);
                        back=Math.Max(back,guests.away);
                        if(firstGuest==null)continue;
                        Check(firstGuest.Person==who,"garden visitor reassigned before returning");
                        if(!firstGuest.Back)continue;
                        rejoined=who.Position==new Vector2(firstGuest.Path[0].x,firstGuest.Path[0].z);
                        break;
                    }
                });
            Report($"GUESTS garden visits={seen} sat={sitting} returning={back} rejoined={rejoined}");
            Check(seen>0 && sitting>0 && back>0 && rejoined,"no live garden visit and return");
            if(green.Pavilion is CityPoint arbour)
                await Focus((green.Centre+arbour)*.5,45,"garden-arbour");
            await Focus(green.Kerb,51,"garden-threshold");
            Check(unpaved==0,"garden walk stops short of the rounded street end");
            var border=planted.Where(t=>t.Kind==CityGardenKind.FlowerBed && (t.Position-green.Centre).Length>5).ToList();
            Report($"PARK BORDER {border.Count} boxes, palettes={border.Select(t=>t.Variant%2).Distinct().Count()}");
            Check(border.Count>=9 && border.Select(t=>t.Variant%2).Distinct().Count()==2 &&
                border.Any(a=>border.Any(b=>CityPoint.Distance(a.Position,b.Position) is >2.2 and <3.1)),
                "large common has only single or single-colour flower boxes");
            if(walks>0)
            {
                var lane=layout.Greenways.Where(p=>layout.IsResidentialWalk(p)).OrderBy(p=>p.Last().Length).First();
                await Focus((lane.First()+lane.Last())*.5,10,"court");
            }
            await Focus(new CityPoint(chair.x,chair.z),46,"bench");
            await Focus(new CityPoint(bin.x,bin.z),56,"bin");
            // The address must remain legible under a closed roof. The
            // shop below a flat does not change profession when viewing
            // the upstairs living quarters.
            async Task InspectUse(CityBuilding b,string label,bool upstairs)
            {
                await Focus(b.Centre,31,label+"-outside");
                Check(view.InteriorMode==1 && view.OpenRoom==null,"street entry opened a roof");
                var spot=view.Frame.Screen(new Vector3((float)b.Centre.X,1.6f,(float)b.Centre.Y));
                Check(view.HouseAt(spot,out _)==b,"missed street address "+label);
                Check(view.TryAmenityTip(spot,out string tip) && !view.RoomAt(spot,out _),
                    "intact roof lost its public tooltip or admitted a click "+label);
                try
                {
                    Check(view.SetInteriorMode(2) && view.RoomAt(spot,out var hit) && hit==b,"disabled cutaway "+label);
                    if(view.OpenRoom!=b)view.ToggleRoom(b);
                    await Wait(()=>view.InteriorReveal>.999f,"open "+label,5);
                    await Frames(6);
                    var business=view.InteriorUse;
                    string name=CityInteriorProgram.Describe(business).Name;
                    Report($"INSPECT {label} ground={business} exterior={tip}");
                    Check(business!=CityInteriorUse.Residence && tip.Contains(name),"shop mismatches facade "+label);
                    Shot(label+"-business");
                    if(!upstairs)
                    {
                        var expected=CityAmenities.Variant(b)==0?CityInteriorUse.Restaurant:CityInteriorUse.Coffee;
                        Check(business==expected,"wrong eatery "+label);
                        return;
                    }
                    int beds=CityAmenities.Residents(b);
                    Check(beds>=3 && tip.Contains("可住 "+beds+" 人") && view.SelectInteriorFloor(2),
                        "home tooltip differs from the residential register");
                    await Frames(12);
                    Check(view.InteriorUse==CityInteriorUse.Residence && view.InteriorVertices>0,
                        "household missing above shop");
                    Shot(label+"-residence");
                    Check(view.TryAmenityTip(spot,out var upper) && upper.Contains("一层"+name),
                        "viewing the flat changed the business name: "+upper);
                }
                finally {view.SetInteriorMode(1);}
                Check(view.OpenRoom==null,"roof control did not close "+label);
            }
            foreach(var shop in uses.Where(b=>b.Kind==CityBuildingKind.Eatery)
                .GroupBy(b=>CityAmenities.Variant(b)).Select(g=>g.First()))
                await InspectUse(shop,"food-"+CityAmenities.Variant(shop),false);
            var mixed=homes.Where(b=>CityAmenities.GroundShop(b)).OrderBy(b=>b.Centre.Length).First();
            await InspectUse(mixed,"mixed-home",true);
            await CentreOn(site.Location,unit*5f);
            await Frames(8);
        }
    }
}
#endif
