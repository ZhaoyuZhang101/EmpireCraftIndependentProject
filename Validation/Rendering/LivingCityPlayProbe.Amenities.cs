#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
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
            Report(CityLeisureRegression.Run());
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
