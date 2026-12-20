// -cityMode CivicSurvey. Replay the campaign's actual shoreline, civic
// dimensions and railway rights of way across each of its six eras.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckCivicSurvey()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            try{await InspectCharters();}
            finally{CityMapLayer.PreviewEra=-1;}
        }

        static async Task InspectCharters()
        {
            await Wait(()=>RegionalPassengerService.Query(demo.Empire,out var map) && map.Stations.Count>0,
                "regional charter survey",120);
            RegionalPassengerService.Query(demo.Empire,out var network);
            var findings=new List<string>();
            int checkedPlots=0,seats=0,centres=0,municipal=0,checks=0,cities=0;
            var plots=new[]{new CityFacility(CityBuildingKind.TownCentre),new CityFacility(CityBuildingKind.FarmGranary),
                new CityFacility(CityBuildingKind.TimberYard),new CityFacility(CityBuildingKind.TradeMarket,localLot:4),
                new CityFacility(CityBuildingKind.Watchtower,localLot:5),new CityFacility(CityBuildingKind.House,localLot:6),
                new CityFacility(CityBuildingKind.House,localLot:7),new CityFacility(CityBuildingKind.Academy),
                new CityFacility(CityBuildingKind.Barracks),new CityFacility(CityBuildingKind.ArcheryRange),
                new CityFacility(CityBuildingKind.StableFactory),new CityFacility(CityBuildingKind.SiegeFoundry)};
            foreach(var station in network.Stations.OrderBy(s=>s.CityId))
            {
                int key=station.CityId;
                var place=demo.FindSiteForCity(key);
                Check(place!=null && place.Scale>0,"missing civic survey settlement "+key);
                var local=demo.DevelopmentAt(place.Key);
                var sizes=CityViewStage.MeasureModels(place.ArchitectureFamily??place.Family);
                var terrain=new CityViewTerrain(local,CityViewTerrain.MapHalfExtent,demo.ChartSites);
                var baseline=CityViewBuilder.Census(place);
                var deeds=new Dictionary<CityBuildingKind,CityBuilding>();
                int failures=findings.Count;
                cities++;
                // Construct new planners, without sharing a chart or a cached
                // building identity across eras. Keep the opening bearings.
                foreach(int stage in new[]{1,2,3,4,5,6,7,8})
                {
                    int era=CityChronicle.EraFor(stage);
                    var survey=CityViewBuilder.MakeSite(place,local,demo.ChartSites,terrain,era,baseline);
                    if(era>=4)Check(RegionalPassengerService.BindCorridors(survey,place),"missing charter rail "+key);
                    var plan=CityChronicle.Plan(stage);
                    var result=await Task.Run(()=>CityViewBuilder.Grow(survey,place.Name,plan,sizes,plots));
                    if(result.Error!=null)throw result.Error;
                    var city=result.City;
                    bool Owned(CityBuilding b)=>city.Site.District==null ||
                        b.Footprint.Append(b.Centre).All(p=>city.Site.District.Contains(p.X,p.Y));
                    var publicLots=result.Layout.Facilities.Where(b=>b.Kind!=CityBuildingKind.House)
                        .Concat(result.Layout.Lots.Where(l=>l.Zone==CityZone.Palace).SelectMany(l=>l.Buildings)
                            .Where(b=>b.Kind==CityBuildingKind.Palace || b.Kind==CityBuildingKind.Hall))
                        .Concat(result.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Kind==CityBuildingKind.Longhouse))
                        .ToArray();
                    if(!publicLots.Any(b=>b.Kind==CityBuildingKind.TownCentre))
                        findings.Add($"missing centre #{key} stage={stage}");
                    if(era>=2 && !publicLots.Any(b=>b.Kind==CityBuildingKind.Palace || b.Kind==CityBuildingKind.Hall))
                        findings.Add($"missing civic seat #{key} stage={stage}");
                    foreach(var b in publicLots)
                    {
                        if(!deeds.ContainsKey(b.Kind))deeds.Add(b.Kind,b);
                        if(CityLayout.OnRoad(city.Graph,b.Footprint) || CityLayout.OnWall(city,b.Footprint) ||
                            !Owned(b))
                            findings.Add($"occupied #{key} stage={stage} {b.Kind} {b.Centre}");
                        checkedPlots++;
                    }
                    foreach(var b in deeds.Values)
                    {
                        var same=publicLots.Where(n=>n.Kind==b.Kind).ToArray();
                        if(same.Length!=1 || !same[0].Centre.Equals(b.Centre) || !same[0].Axis.Equals(b.Axis) ||
                            !same[0].Footprint.SequenceEqual(b.Footprint))
                        {
                            foreach(int id in city.Graph.EdgesNear(b.Centre,b.Centre,65))
                            {
                                var e=city.Graph.Edges[id];
                                var from=city.Graph.PA(e);
                                var to=city.Graph.PB(e);
                                if(!e.Alive || !CityGeometry.TouchesParcel(from,to,city.Graph.PavedHalfWidth(e.Class)+.12,b.Footprint))continue;
                                Report($"CROSSING #{key} stage={stage} {b.Kind} {b.Centre} footprint={string.Join(",",b.Footprint)} "+
                                    $"street={e.Id} E{e.Era} {e.Class} ({from} {to})");
                            }
                            string position=string.Join(", ",same.Select(a=>a.Centre.ToString()));
                            findings.Add($"changed #{key} stage={stage} {b.Kind} {b.Centre}->{position} "+
                                $"road={CityLayout.OnRoad(city.Graph,b.Footprint)} wall={CityLayout.OnWall(city,b.Footprint)} "+
                                $"owned={Owned(b)}");
                        }
                        if(b.Kind is CityBuildingKind.Palace or CityBuildingKind.Hall)seats++;
                        if(b.Kind==CityBuildingKind.TownCentre)centres++;
                        checks++;
                    }
                    if(stage==1)municipal+=publicLots.Length;
                    await Frames(1);
                }
                Report($"CHARTER #{key} {place.Name} {baseline.Form} deeds={deeds.Count} errors={findings.Count-failures}");
            }
            foreach(var problem in findings.Take(100))Report("REVIEW "+problem);
            Report($"CHARTER cities={cities} opening={municipal} standing={checkedPlots} comparisons={checks} "+
                $"centres={centres} seats={seats} errors={findings.Count}");
            Check(cities>0 && cities==network.Stations.Count && centres==cities*8 && seats>=cities*6 &&
                findings.Count==0,"civic address change or missing government building");
        }
    }
}
#endif
