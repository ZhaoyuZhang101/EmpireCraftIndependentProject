#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal FlatMapRenderer RuralMapForProbe=>mapRenderer;
    }

    public static partial class LivingCityPlayProbe
    {
        // Use the live post-research island rather than upgrading only the map style.
        static async Task CheckDeltaMarkets()
        {
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_DELTA_SLOT"),false);
            site=demo.FindSiteForCity(53);
            int[] keys={5,28,53};
            TechnologySystem.ForceResearchAll(TechnologySystem.GetCultureOf(site.City));
            CityMapLayer.PreviewEra=5;
            try
            {
                await CentreOn(site.Location,84);
                await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"live timetable",120);
                await Wait(()=>keys.All(k=>demo.CityMaps?.Access(k)?.Railway!=null),"live island platforms",140);
                await Frames(30);
                app.SetFieldSaveTestPause(true);
                double day=.5-site.Location.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=day-Math.Floor(day);
                var catalogue=new TownSiteCatalog(demo.Empire);
                catalogue.Refresh();
                var farms=catalogue.Sites.Where(t=>t.Scale>0 && t.Village && t.City!=null &&
                    keys.Contains(t.City.Id)).ToArray();
                foreach(var place in catalogue.Sites.Where(t=>t.Scale>0 && (keys.Contains(t.Key) ||
                    farms.Contains(t) || site.LocalMetres(t.Location).magnitude<360)))
                {
                    var access=demo.CityMaps?.Access(place.Key);
                    Report($"PLACE {place.Key} at={site.LocalMetres(place.Location)} owner={place.City?.Id} scale={place.Scale:R} "+
                        $"tile={place.Tile} population={place.Population} stored={place.Rural?.market_road?.steps} "+
                        $"era={access?.Era} roadless={CityStyleSystem.Roadless(place.City)} pending={demo.Roads.NeedsDiscovery(place)}");
                }
                await Frames(35);
                Shot("delta-market-arrival");
                DeltaSurvey(catalogue,keys,farms);
                var pending=demo.Roads.Links.Where(l=>l.Construction!=null && l.Building &&
                    farms.Any(f=>l.A.Key==f.Key || l.B.Key==f.Key)).ToArray();
                int ghosts=0;
                if(pending.Length>0)
                {
                    foreach(int pct in new[]{38,65,86,100})
                    {
                        app.SetFieldSaveTestPause(false);
                        await Wait(()=>pending.All(l=>l.Open && !l.Building || pct<100 && l.WorkFraction>=pct*.01f),
                            "island rural roads "+pct,110);
                        app.SetFieldSaveTestPause(true);
                        await Frames(16);
                        ghosts+=SurveyVillageStamps(pending,"front-"+pct);
                    }
                }
                await Frames(76);
                Shot("delta-market-complete");
                var summary=DeltaSurvey(catalogue,keys,farms);
                Report($"ISLAND branches={summary.farms}/{farms.Length} city pairs={summary.cities}/3 crews={pending.Length}");
                Check(ghosts==0,"duplicate fallback ink along a paid village approach");
                var old=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
                if(!string.IsNullOrWhiteSpace(old))await ControlMarkets(old);
                Check(farms.Length>0 && farms.Length==summary.farms && summary.cities==3,
                    "orphan village or road on live island");
            }
            finally { CityMapLayer.PreviewEra=-1; }
        }

        // A rural project stamps coarse tile centres in work order. Its
        // actual entrance may now sit several tiles farther down a street.
        // Keep both the regional fallback and the rendered strip observable.
        static int SurveyVillageStamps(TownRoadNetwork.Link[] jobs,string tag)
        {
            var map=demo.Roads.RuralMapForProbe;
            var shown=new HashSet<int>();
            int stamped=0;
            foreach(var link in jobs)
            {
                var job=link.Construction;
                var ink=new List<string>();
                for(int i=0;i<job.Tiles.Length;i++)
                {
                    int tile=job.Tiles[i];
                    var code=map.InfoTexture.GetPixelData<Color32>(0)[tile].b;
                    ink.Add($"{tile}:{code}");
                    if(app.World.Buildings[tile]!=Structure.Road ||
                        i>Mathf.FloorToInt(job.Progress*(job.Tiles.Length-1)))continue;
                    stamped++;
                    if(!map.HasProjectedRoad(tile) || code!=(byte)FlatMapRenderer.ProjectedRoadCode)shown.Add(tile);
                }
                Report($"STAMP {tag} {link.A.Key}/{link.B.Key} work={job.Progress:F3} covering={link.Road.ValidationMapInk.enabled} "+
                    $"rows={link.Road.SurveyRows} fixed={link.Road.PaidVillageStreet} tiles={string.Join(" ",ink)}");
            }
            var before=Shot(tag,true);
            int delta=0;
            if(shown.Count>0)
            {
                try
                {
                    foreach(int tile in shown)map.ChangeRoadCoverage(tile,true);
                    map.FlushRoadSymbols();
                    var after=Shot(tag+"-bare",true);
                    for(int i=0;i<before.Length;i++)
                    {
                        var a=before[i];var b=after[i];
                        if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>28)delta++;
                    }
                }
                finally
                {
                    foreach(int tile in shown)map.ChangeRoadCoverage(tile,false);
                    map.FlushRoadSymbols();
                }
            }
            Report($"STAMP {tag} built={stamped} duplicate={shown.Count} visiblePixels={delta} cells={string.Join(",",shown)}");
            return shown.Count;
        }

        // A separate campaign with a dense former stockade and a farming
        // district. A long route may have bridge rights or a mountain pass.
        // Audit these as paid freight roads, not as neighbourhood walks.
        static async Task ControlMarkets(string slot)
        {
            CityMapLayer.PreviewEra=-1;
            await RestoreCampaign(slot);
            int visible=0,blocked=0,shortWalks=0;
            var chart=new TownSiteCatalog(demo.Empire);chart.Refresh();
            int county=chart.Sites.Where(t=>t.Scale>0 && t.Village && t.Rural!=null && t.RuralStage<=2 &&
                t.City!=null && t.City.Id!=25 && !CityStyleSystem.Roadless(t.City) &&
                LivelihoodSystem.Of(t.Rural)==LivelihoodSystem.Farm)
                .GroupBy(t=>t.City.Id).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key)
                .Select(g=>g.Key).DefaultIfEmpty(19).First();
            foreach(int key in new[]{25,county})
            {
                site=chart.Sites.First(t=>t.Key==key);
                var match=chart.Sites.Where(t=>t.Village && t.City?.Id==key)
                    .OrderBy(t=>site.LocalMetres(t.Location).magnitude).First();
                TechnologySystem.ForceResearchAll(TechnologySystem.GetCultureOf(site.City));
                CityMapLayer.PreviewEra=5;
                app.SetFieldSaveTestPause(true);
                double day=.5-site.Location.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=day-Math.Floor(day);
                var mid=site.Offset(site.LocalMetres(match.Location)*.5f);
                float tile=Mathf.PI*2/app.World.Width;
                await CentreOn(mid,tile/site.Scale*1.55f);
                await Wait(()=>demo.CityMaps?.Access(key)?.Era==5,"survey modernised controls",135);
                await Frames(120);
                var catalogue=new TownSiteCatalog(demo.Empire);catalogue.Refresh();
                var farms=catalogue.Sites.Where(t=>t.Scale>0 && t.Village && t.City?.Id==key).ToArray();
                foreach(var farm in farms)
                    Report($"CONTROL {key}->{farm.Key} at={site.LocalMetres(farm.Location)} stage={farm.RuralStage} "+
                        $"road={farm.Rural.market_road?.steps} era={demo.CityMaps?.Access(farm.Key)?.Era} "+
                        $"pending={demo.Roads.NeedsDiscovery(farm)}");
                var work=demo.Roads.Links.Where(l=>l.Construction!=null &&
                    farms.Any(f=>l.A.Key==key && l.B.Key==f.Key || l.B.Key==key && l.A.Key==f.Key)).ToArray();
                if(work.Any(l=>l.Building))
                {
                    app.SetFieldSaveTestPause(false);
                    await Wait(()=>work.All(l=>l.Open && !l.Building),"control crews",120);
                    app.SetFieldSaveTestPause(true);
                }
                await Frames(44);
                Shot($"control-market-{key}");
                var state=DeltaSurvey(catalogue,new[]{key},farms);
                shortWalks+=state.farms;
                foreach(var job in work)
                {
                    visible++;
                    if(job.RejectedA!=null || job.RejectedB!=null || !job.Road.HasContinuousGround() ||
                        !job.Open || job.Building)blocked++;
                }
            }
            Report($"CONTROLS projects={visible} blocked={blocked} local walks={shortWalks}");
            Check(visible>0 && blocked==0,"missing or obstructed control approach");
        }

        static (int farms,int cities) DeltaSurvey(TownSiteCatalog catalogue,int[] keys,TownSite[] farms)
        {
            int connected=0,joined=0;
            var roads=demo.Roads;
            foreach(var town in catalogue.Sites.Where(t=>keys.Contains(t.Key)))
            foreach(var peer in catalogue.Sites.Where(t=>keys.Contains(t.Key) && t.Key>town.Key ||
                farms.Contains(t) && t.City?.Id==town.Key))
            {
                var a=demo.CityMaps?.Access(town.Key);
                var b=demo.CityMaps?.Access(peer.Key);
                bool ready=roads.LinkedStreet(town.Key,peer.Key,out var description);
                var link=roads.Links.FirstOrDefault(l=>l.A.Key==town.Key && l.B.Key==peer.Key ||
                    l.B.Key==town.Key && l.A.Key==peer.Key);
                var survey=a==null || b==null ? "missing access" : roads.SurveyOf(town,peer);
                Report($"PAIR {town.Key} {peer.Key} {survey} linked={ready} {description}");
                if(!peer.Village && ready)joined++;
                if(link==null)continue;
                var road=link.Road;
                bool bad=link.RejectedA!=null || link.RejectedB!=null;
                bool clear=road.HasPath && road.HasContinuousGround() && !bad;
                bool seam=road.StreetJoin?.Passable==true;
                if(peer.Village && link.Open && !link.Building && clear && seam)connected++;
                Report($"PROJECT {link.A.Key}->{link.B.Key} open={link.Open} work={link.WorkFraction:F3} crew={link.Workers?.Length} "+
                    $"walk={seam} inward={link.DriveA?.Length}/{link.DriveB?.Length} printed={road.IsPrinted} ink={road.ValidationMapInk?.enabled} "+
                    $"dry={clear} reject={bad} fixed={road.PaidVillageStreet} steps={link.Construction?.Tiles.Length} pass={link.Construction?.UsesMountainPass} "+
                    $"length={road.TotalLength/site.Scale:F1} ends={site.LocalMetres(road.At(0))}/{site.LocalMetres(road.At(1))}");
                if(!peer.Village || !link.Open || seam || a==null || b==null)continue;
                foreach(var tip in b.Ends)
                {
                    var to=tip.World(peer);
                    if(!a.Join(town,to,out var arm))continue;
                    var origin=arm.World(town);
                    var u=PortalLocal(town,to);var v=PortalLocal(peer,origin);
                    bool city=a.FreeMouth(arm.Point,(u-arm.Point).Normalized);
                    bool farm=b.FreeMouth(tip.Point,(v-tip.Point).Normalized);
                    Report($"  END {arm.Kind} {arm.Point} -> {tip.Kind} {u} gap={(u-arm.Point).Length:F1} "+
                        $"mouth={city}/{farm} apron={a.EmptyApron(town,arm,to)}/{b.EmptyApron(peer,tip,origin)} "+
                        $"rail={roads.ConflictsWithRail(town,arm.Point,u,2.1)}");
                }
            }
            return(connected,joined);
        }
    }
}
#endif
