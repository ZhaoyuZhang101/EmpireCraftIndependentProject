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
        internal bool NeighbourProbe(TownSite farm,TownSite peer,out string description)
        {
            var rural=StreetMaps.Access(farm.Key);var urban=StreetMaps.Access(peer.Key);
            bool paid=FindLink(farm.Key,farm.City.Id)?.Open==true;
            bool permitted=rural!=null && urban!=null && NeighbourReady(farm,peer,rural,urban);
            bool trade=FindLink(farm.Key,peer.Key)!=null;
            junctions.TryGetValue(Pair(farm.Key,peer.Key),out var joint);
            var path=joint?.Neighbour==true?joint.Surfaces.SingleOrDefault():null;
            var seam=path?.StreetJoin;
            bool built=seam?.Passable==true && path.HasContinuousGround();
            description=$"{farm.Key}/{peer.Key} paid={paid} allowed={permitted} visible={built} freight={trade} "+
                $"length={path?.TotalLength/farm.Scale:F2} width={seam?.HalfA*2:F2}m";
            if(!built && permitted)
            foreach(var tip in rural.Ends)
            {
                var loc=tip.World(farm);
                if(!urban.Join(peer,loc,out var near,58))continue;
                var end=near.World(peer);
                var x=AtSite(farm,end)-tip.Point;
                var y=AtSite(peer,loc)-near.Point;
                description+=$" [{tip.Kind} {tip.Point}->{near.Kind} d={x.Length:F2} "+
                    $"face={CityPoint.Dot(tip.Out,x.Normalized):F2}/{CityPoint.Dot(near.Out,y.Normalized):F2} "+
                    $"mouth={rural.FreeMouth(tip.Point,x.Normalized)}/{urban.FreeMouth(near.Point,y.Normalized)} "+
                    $"apron={rural.EmptyApron(farm,tip,end)}/{urban.EmptyApron(peer,near,loc)} "+
                    $"rail={ConflictsWithRail(peer,near.Point+y,near.Point,1.94)}]";
            }
            if(trade || built && (!paid || !permitted || path.TotalLength>24*Math.Min(farm.Scale,peer.Scale) ||
                seam.Kind!=StreetClass.Lane || seam.HalfA>1.95 || path.PaidVillageStreet))
                throw new InvalidOperationException("illegal free village route "+description);
            return built;
        }

        internal (int checkedPairs,int lanes) InspectNeighbourLanes(TownSiteCatalog chart)
        {
            int pairs=0,lanes=0;
            foreach(var farm in chart.Sites)
            {
                if(!farm.Village || farm.City==null || StreetMaps.Access(farm.Key)==null)continue;
                foreach(var town in chart.Sites)
                {
                    if(town.Village || town.City==farm.City || StreetMaps.Access(town.Key)==null ||
                        Separation(farm.Location,town.Location)>angle*15)continue;
                    pairs++;
                    if(junctions.TryGetValue(Pair(farm.Key,town.Key),out var joint) && joint.Neighbour &&
                        joint.Surfaces.Count>0)
                    {
                        if(!NeighbourProbe(farm,town,out var details))
                            throw new InvalidOperationException("stale neighbour walk "+details);
                        lanes++;
                    }
                }
            }
            return(pairs,lanes);
        }

        internal int SharedMarketCars(Link link)
        {
            if(!modernLinks.TryGetValue(link,out var m))return 0;
            return m.Highway==null && m.TrafficRoad==link.Road ? m.HighwayTraffic.Count : -1;
        }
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
            CityMapLayer.PreviewEra=-1;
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
                int Neighbours(string tag)
                {
                    int found=0;
                    foreach(var (farm,town) in new[]{(-16,28),(-17,5)})
                    {
                        bool ready=demo.Roads.NeighbourProbe(farms.Single(s=>s.Key==farm),
                            catalogue.Sites.Single(s=>s.Key==town),out var info);
                        Report($"NEIGHBOUR {tag} {info}");
                        if(ready)found++;
                    }
                    return found;
                }
                Shot("delta-market-arrival");
                int initial=Neighbours("arrival");
                foreach(var farm in farms)SurveyCountryLanes(farm,"arrival");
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
                        Neighbours("front-"+pct);
                    }
                }
                await Frames(76);
                var complete=Shot("delta-market-complete",true);
                int settled=Neighbours("complete");
                foreach(var farm in farms)SurveyCountryLanes(farm,"built");
                SurveyMarketWidths(complete,farms);
                var summary=DeltaSurvey(catalogue,keys,farms);
                Report($"ISLAND branches={summary.farms}/{farms.Length} city pairs={summary.cities}/3 crews={pending.Length}");
                Check(ghosts==0,"duplicate fallback ink along a paid village approach");
                foreach(int zoom in new[]{52,109,84})
                {
                    await CentreOn(zoom==84?site.Location:site.Offset(new Vector2(-63,125)),zoom);
                    await Frames(24);
                    int connected=Neighbours($"zoom-{zoom}");
                    Check(connected==2,$"lost neighbour lane at {zoom} ppt");
                }
                var after=DeltaSurvey(catalogue,keys,farms);
                Check(after.farms==summary.farms && after.cities==summary.cities,"zoom changed paid network");
                // A forced presentation era builds wider streets and used to
                // hide a broken approach on a real modernised settlement.
                Check(farms.All(f=>demo.CityMaps.Access(f.Key)?.Era<=1),"rural land survey was silently replaced");
                CityMapLayer.PreviewEra=5;
                await Wait(()=>farms.All(f=>demo.CityMaps.Access(f.Key)?.Era==5),"alternate regional atlas",130);
                await Frames(55);
                int alternate=Neighbours("preview");
                var preview=DeltaSurvey(catalogue,keys,farms);
                Report($"PREVIEW branches={preview.farms}/{farms.Length} city pairs={preview.cities}/3");
                SurveyMarketWidths(Shot("delta-market-preview",true),farms);
                Check(preview.farms==farms.Length && preview.cities==3,"orphan in the presentation atlas");
                var old=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
                if(!string.IsNullOrWhiteSpace(old))await ControlMarkets(old);
                Check(initial==0 && settled==2 && alternate==2,
                    $"neighbour lane arrival={initial} actual={settled} preview={alternate}");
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

        // Capture the same frame twice with only these surveyed meshes
        // toggled. Measure the painted width across the centre, clear of
        // roofs, junction caps and the brief final taper into the farm.
        static void SurveyMarketWidths(Color32[] chart,TownSite[] farms)
        {
            var work=demo.Roads.Links.Where(l=>l.Open && !l.Building && l.Construction!=null &&
                farms.Any(f=>f.Key==l.A.Key || f.Key==l.B.Key)).ToArray();
            var shown=work.Select(l=>l.Road.ValidationMapInk).Where(r=>r && r.enabled).ToArray();
            Color32[] bare;
            try
            {
                foreach(var r in shown)r.enabled=false;
                bare=Shot(null,true);
            }
            finally { foreach(var r in shown)r.enabled=true; }
            var width=cam.pixelWidth;var height=cam.pixelHeight;
            bool Changed(Vector2 q)
            {
                int x=Mathf.FloorToInt(q.x),y=Mathf.FloorToInt(q.y);
                if(x<0 || y<0 || x>=width || y>=height)return false;
                int index=y*width+x;
                var a=chart[index];var b=bare[index];
                return Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>30;
            }
            int cars=0;
            foreach(var link in work)
            {
                var road=link.Road;
                var values=new List<float>();
                float Pixels(float t)
                {
                    if(!nav.TryProjectLocationToScreen(road.At(t-.008f),out var a) ||
                        !nav.TryProjectLocationToScreen(road.At(t+.008f),out var b))return 0;
                    Vector2 mid=(a+b)*.5f;
                    Vector2 axis=((Vector2)(b-a)).normalized;
                    var normal=new Vector2(axis.y,-axis.x);
                    float sum=0;
                    for(int i=-48;i<48;i++)if(Changed(mid+normal*((i+.5f)*.25f)))sum+=.25f;
                    return sum;
                }
                for(int i=-8;i<=8;i++)values.Add(Pixels(.5f+.016f*i));
                values.Sort();
                float pixels=values[8];
                int onStreet=demo.Roads.SharedMarketCars(link);
                var ink=road.ValidationMapInk.sharedMaterial.GetVector("_MarketInk");
                float metres=Mathf.PI*2/(app.World.Width*link.A.Scale);
                Report($"STROKE {link.A.Key}/{link.B.Key} cars={onStreet} ink={ink.x*metres:F2}/{ink.z*metres:F2}/{ink.y*metres:F2}m "+
                    $"width={pixels:F2}px ends={Pixels(.075f):F2}/{Pixels(.925f):F2}px peak={values[16]:F2}");
                Check(onStreet>=0 && ink.w>0 && ink.z*metres<=2.26 && pixels>=3 && pixels<8,
                    "overprinted, missing or oversized village approach "+link.A.Key+"/"+link.B.Key);
                cars+=onStreet;
            }
            Check(work.Length==farms.Length && shown.Length==farms.Length && cars>0,
                "missing drawn rural links or local traffic");
        }

        static void SurveyCountryLanes(TownSite farm,string tag)
        {
            var map=demo.CityMaps?.Access(farm.Key);
            if(map==null){Report($"LANES {tag}/{farm.Key} missing access");return;}
            var list=map.PublicRoads.Where(e=>e.Kind==StreetClass.Lane).ToArray();
            var tips=list.SelectMany(e=>e.TipA?new[]{e.A}:e.TipB?new[]{e.B}:Array.Empty<CityPoint>()).ToArray();
            var live=demo.CityMaps.StreetPlan(farm.Key);
            Report($"LANES {tag}/{farm.Key} work={LivelihoodSystem.Of(farm.Rural)} structures={map.Structures} "+
                $"stage={farm.RuralStage} count={list.Length} length={list.Sum(e=>(e.A-e.B).Length):F1} "+
                $"tips={string.Join(" ",tips.Select(p=>$"({p.X:F1},{p.Y:F1})"))} live={live!=null}");
            if(live==null)return;
            var g=live.City.Graph;
            double metres=g.Edges.Where(e=>e.Alive && e.Class==StreetClass.Lane).Sum(e=>(g.PA(e)-g.PB(e)).Length);
            var jobs=live.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.VillageWork!=CountryTrade.None).ToArray();
            var steps=live.Layout.Lots.Select(l=>live.Layout.Doorstep(l)).Where(c=>c?.Lane!=null).ToArray();
            int disconnected=steps.Count(s=>!map.PublicRoads.Any(e=>
                CityGeometry.SegmentDistance(s.End,e.A,e.B,out _)<=g.PavedHalfWidth(e.Kind)+.01));
            Report($"  PARCEL {farm.Key} lanes={metres:F1} jobs={jobs.Length} paths={steps.Length} disconnected={disconnected}");
            Check(jobs.Length==1 && disconnected==0 && steps.Length>0,"broken village workshop entrance "+farm.Key);
        }

        // A separate campaign with a dense former stockade and a farming
        // district. A long route may have bridge rights or a mountain pass.
        // Audit these as paid freight roads, not as neighbourhood walks.
        static async Task ControlMarkets(string slot)
        {
            CityMapLayer.PreviewEra=-1;
            await RestoreCampaign(slot);
            int visible=0,blocked=0,shortWalks=0;
            for(int round=0;round<2;round++)
            {
                // The first county's research and road work advance the world.
                // The second must still have a live nearby working village.
                var chart=new TownSiteCatalog(demo.Empire);chart.Refresh();
                int key=round==0?25:chart.Sites.Where(t=>t.Scale>0 && t.Village && t.Rural!=null && t.RuralStage<=2 &&
                    t.City!=null && t.City.Id!=25 && !CityStyleSystem.Roadless(t.City) &&
                    LivelihoodSystem.Of(t.Rural)==LivelihoodSystem.Farm &&
                    chart.Sites.Any(owner=>owner.Key==t.City.Id && owner.LocalMetres(t.Location).magnitude<345))
                    .GroupBy(t=>t.City.Id).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key)
                    .Select(g=>g.Key).DefaultIfEmpty(19).First();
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
                catalogue.Refresh();
                var review=demo.Roads.InspectNeighbourLanes(catalogue);
                Report($"CONTROL neighbours {key} checked={review.checkedPairs} accepted={review.lanes}");
                foreach(var farm in farms)SurveyCountryLanes(farm,"control");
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
