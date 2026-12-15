#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal bool ShowsWorkplace(CityBuilding b)=>
            Model(b,CityStreetHouses.Variant(b.Centre))==
            TownArchitecture.RuralWork(b.VillageWork,b.Kind==CityBuildingKind.Store,Math.Max(plan.Era,b.RuralEra),family,finest);
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckVillageArt()
        {
            app.SetFieldSaveTestPause(true);
            int variants=0,maxVertices=0;
            foreach(var role in new[]{CountryTrade.Grain,CountryTrade.Forest,CountryTrade.Mine,CountryTrade.Fish,CountryTrade.Pasture})
            foreach(var era in new[]{0,2,5})
            foreach(string family in new[]{"Huaxia","Viking","Arab"})
            foreach(bool small in new[]{false,true})
            {
                var near=TownArchitecture.RuralWork(role,small,era,family,true);
                var far=TownArchitecture.RuralWork(role,small,era,family,false);
                var size=near.bounds.size;
                Check(near && far && near!=far && near.subMeshCount==1 && far.subMeshCount==1 &&
                    near.vertexCount>far.vertexCount && far.vertexCount>=120 && near.vertexCount<=10000 &&
                    near.vertexCount==near.normals.Length && near.vertexCount==near.colors32.Length &&
                    near.vertexCount==near.uv.Length && size.y>=1.6 && size.y<12 && size.x>=3 && size.z>=3 &&
                    (size-far.bounds.size).magnitude<.29f && Mathf.Abs(near.bounds.min.y)<.03f &&
                    near==TownArchitecture.RuralWork(role,small,era,family,true),
                    $"workplace {role} {family} era={era} compact={small} vertices={near.vertexCount}/{far.vertexCount} bounds={size}/{far.bounds.size}");
                variants++;maxVertices=Math.Max(maxVertices,near.vertexCount);
            }
            Report($"ART roles=5 families=3 eras=3 compact/full cases={variants} peakVertices={maxVertices}");
            var catalog=new TownSiteCatalog(demo.Empire);
            catalog.Refresh();
            var growers=catalog.Sites.Where(s=>s.Village && s.Rural!=null && s.RuralStage<=2 &&
                EC.LivelihoodSystem.Of(s.Rural)==EC.LivelihoodSystem.Farm).ToArray();
            Check(growers.Length>0,"no existing farming settlement");
            await Wait(()=>growers.All(s=>demo.DevelopmentAt(s.Key)?.Cropland!=null),"registered farms",125);
            site=growers.OrderByDescending(s=>demo.DevelopmentAt(s.Key).Cropland.Plots.Sum(p=>p.Area)).ThenBy(s=>s.Key).First();
            int key=site.Key;
            var town=demo.DevelopmentAt(key);
            var farm=town.Cropland;
            Check(farm.Plots.Count>2 && town.FieldHands>0,"no valid village orders");
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            var scale=Mathf.PI*2/app.World.Width/site.Scale;
            await CentreOn(site.Location,scale*.93f);
            await Wait(()=>!demo.InStreets && demo.CityMaps.HasNear(key),"rural atlas",65);
            await Frames(32);
            void ReportSurvey(string stage)
            {
                var now=demo.CityMaps.StreetPlan(key);
                var country=now?.City.Site;
                var fields=now?.Layout.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
                var roads=country==null?"":string.Join(" / ",country.Trunks.Select(r=>$"{r[1]} ({r.Length})"));
                var close=new TownSiteCatalog(demo.Empire);
                close.Refresh();
                Report("NEIGHBOURS "+string.Join(" | ",close.Sites.Where(s=>s.Key!=key)
                    .Select(s=>(s,offset:site.LocalMetres(s.Location))).OrderBy(q=>q.offset.magnitude).Take(5)
                    .Select(q=>$"{q.s.Key} {q.s.Name} {q.offset:F2} {q.offset.magnitude:F1}m")));
                Report($"BEARINGS {stage} key={key} month={demo.Empire.Month} seed={country?.Seed} pop={now?.Population} period={country?.RuralYears:X} era={country?.RuralTechnology} rural={country?.RuralStage} neighbours={town.NeighborRevision} ground={app.World.EffectiveTerrainRevision} chart={town.FieldSurveyKey:X} version={town.FarmVersion} liveSame={town.Cropland==farm} matches={fields?.Count(l=>town.Cropland.Find(FarmPlot.KeyOf(l.Outline))!=null)}/{fields?.Length} road={roads}");
            }
            ReportSurvey("before");
            var firstKeys=town.Cropland.Plots.Select(p=>p.Key).ToArray();
            Shot("village-survey");
            Report($"SURVEY {site.Name} key={key} farm={farm.Plots.Count} planted={farm.Plots.Count(p=>p.Planted)} area={farm.Plots.Sum(p=>p.Area):F0}m2 workers={town.FieldHands}");
            app.World.Day+=52;
            app.World.Cyclones.AdvanceTo(app.World,app.World.Day);
            await Wait(()=>town.DevelopmentDay>=app.CalendarDay-.00001,"paid work",50);
            await Wait(()=>demo.CityMaps.HasNear(key) && demo.CityMaps.ObservedFields(key)!=null &&
                demo.CityMaps.ObservedFields(key)==town.Cropland.Map(town.DevelopmentDay),"harvest atlas",90);
            await Frames(33);
            var early=demo.CityMaps.StreetPlan(key);
            var observed=demo.CityMaps.ObservedFields(key);
            Report($"FARM MAP key={key} day={app.CalendarDay:F5}/{town.DevelopmentDay:F5} hands={town.FieldHands} ready={town.Cropland.ReadyCount} planted={town.Cropland.Plots.Count(p=>p.Planted)} paid={town.Cropland.Plots.Count(p=>p.Tilled)} held={early?.Layout.Lots.Count(l=>l.Zone==CityZone.Field && observed.Get(l)!=FarmCover.Survey)}");
            Report("FIELD SNAP "+string.Join(" | ",town.Cropland.Plots.Select(p=>$"{p.Key:X} {p.Phase} {p.Sown:F2}")));
            ReportSurvey("after");
            Shot("village-cropland");
            var sheet=demo.CityMaps.ObservedFields(key);
            await CentreOn(site.Location,scale*5.2f);
            await Frames(70);
            var arrived=demo.Streets;
            Report($"FARM STREET key={arrived?.Site?.Key} streets={demo.InStreets} opaque={arrived?.StreetsOpaque} fields={arrived?.PlannedParcels} planted={arrived?.PlantedParcels} local={site.LocalMetres(nav.ChartCentre)} ppm={arrived?.Frame.PixelsPerMetre} night={town.IsNight}");
            if(arrived?.Plan!=null)Report("LOT SNAP "+string.Join(",",arrived.Plan.Layout.Lots.Where(l=>l.Zone==CityZone.Field).Select(l=>FarmPlot.KeyOf(l.Outline).ToString("X"))));
            Shot("village-arrive");
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.StreetsOpaque,"working village",50);
            await Frames(40);
            var surface=demo.Streets;
            var plan=surface.Plan;
            int walls=PortalNeighbours(surface);
            foreach(var district in surface.PortalDistricts())AuditPortals(district,ref walls);
            Report($"FARM DOORS blocked={walls}");
            var fields=plan.Layout.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
            var shops=plan.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.VillageWork!=CountryTrade.None).ToArray();
            Check(plan.City.Site.UnwalledVillage && fields.Length==town.Cropland.Plots.Count && shops.Length==1 &&
                shops[0].VillageWork==CountryTrade.Grain && surface.ShowsWorkplace(shops[0]),"village grain store missing");
            Check(surface.ValidationUse(shops[0])==CityInteriorUse.Granary,"working grain store has an unrelated interior");
            foreach(var field in fields)
            {
                var plot=town.Cropland.Find(FarmPlot.KeyOf(field.Outline));
                Check(plot!=null && (sheet.Get(field)>=FarmCover.Seed)==plot.Planted,"regional / street crop mismatch");
            }
            Shot("village-streets");
            int planted=surface.PlantedParcels;
            var grain=shops[0];
            var centre=grain.Centre;
            await CentreOn(site.Offset(new Vector2((float)centre.X,(float)centre.Y)),scale*48);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.StreetsOpaque &&
                demo.Streets.Frame.PixelsPerMetre>35,"inspect the village store",50);
            await Frames(38);
            Shot("village-granary");
            int kept=firstKeys.Count(id=>town.Cropland.Find(id)!=null);
            Report($"LEDGER RIGHTS same={kept}/{firstKeys.Length} steps={site.Rural.market_road?.steps} pending={town.FieldPending}");
            Check(kept==firstKeys.Length && planted>0 && town.Cropland.Plots.Any(p=>p.Planted),"working village displaced its crops");
            Check(walls==0,"approach blocks a village road");
            Report($"VILLAGE ART key={key} buildings={plan.Layout.Lots.Sum(l=>l.Buildings.Count)} fields={fields.Length} sown={town.Cropland.Plots.Count(p=>p.Planted)} storage={grain.Kind}/{grain.VillageWork}/{surface.ValidationUse(grain)} centre={centre} footprint={grain.Width:F2}x{grain.Depth:F2}");
            await CheckFarmGateProgress(key,scale);
        }

        static async Task CheckFarmGateProgress(int key,float scale)
        {
            var found=demo.Roads.Links.Where(l=>l.Construction!=null && (l.A.Key==key || l.B.Key==key))
                .OrderBy(l=>TownRoadNetwork.Separation(l.A.Location,l.B.Location)).FirstOrDefault();
            Check(found!=null && found.Building && !found.Open,"no village road works at the initial survey");
            int other=found.A.Key==key?found.B.Key:found.A.Key;
            var destination=found.A.Key==key?found.B:found.A;
            TownRoadNetwork.Link Find()=>demo.Roads.Links.First(l=>l.A.Key==found.A.Key && l.B.Key==found.B.Key);
            var look=site.Offset(site.LocalMetres(destination.Location)*.48f);
            await CentreOn(look,scale*8.2f);
            await Frames(54);
            bool Joined()=>demo.Streets.PortalDistricts().Any(s=>s.Site.Key==key &&
                s.PortalSeams.Any(j=>j.Other(key)==other && j.Passable));
            Check(!Joined(),"a crew appeared on an already passable route");
            var early=CityFacilitySnapshot.Capture(site,demo.DevelopmentAt(key),false).Market;
            app.SetFieldSaveTestPause(false);
            await Wait(()=>Find().Road.BuiltProgress>.41f,"work reaches village crossing",65);
            app.SetFieldSaveTestPause(true);
            await Frames(32);
            var partial=Find();
            int working=partial.Workers?.Count(w=>w && w.gameObject.activeInHierarchy)??0;
            Report($"CREW {key}->{other} head={site.LocalMetres(partial.Road.At(partial.Roadhead))} progress={partial.Road.BuiltProgress:F3} workers={working} passable={Joined()}");
            Shot("village-roadworks");
            Check(working>0 && !Joined() && partial.Building && !partial.Open,"workers or closure missing before completion");
            app.SetFieldSaveTestPause(false);
            await Wait(()=>Find().Open && !Find().Building,"village mouth completion",65);
            app.SetFieldSaveTestPause(true);
            await Frames(95);
            var link=Find();
            int blocked=PortalNeighbours(demo.Streets);
            bool rejected=link.RejectedA!=null || link.RejectedB!=null;
            bool visible=link.Road.ValidationMapInk.enabled || Joined();
            Report($"ROAD OPEN {key}->{other} {link.Road.TotalLength/site.Scale:F2}m from={site.LocalMetres(link.Road.At(0))} to={site.LocalMetres(link.Road.At(1))} passable={Joined()} blocked={blocked} rejected={rejected} shown={visible}");
            Shot("village-market-gate");
            Check(!rejected && blocked==0 && visible && Joined() && link.Road.HasContinuousGround(),
                "completed village road must reach a proper gate and enter the walking graph");
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.World.Day+=noon-Math.Floor(noon);
            var villageEnd=link.A.Key==key ? link.Road.At(.10f) : link.Road.At(.90f);
            await CentreOn(villageEnd,scale*16);
            await Frames(60);
            var sheet=demo.Streets;
            Report($"FARM PATHS {sheet.Site.Key} branches={sheet.TrunkPaths} trips={sheet.ThroughTrips} routes={sheet.RoutedPaths} night={demo.DevelopmentAt(key).IsNight}");
            Shot("village-gate-walk");
            Check(sheet.Site.Key==key && sheet.TrunkPaths>0 && sheet.ThroughTrips>0,
                "village road opens without workers and pedestrians being able to use it");
            await CentreOn(look,scale*.94f);
            await Wait(()=>!demo.InStreets && demo.CityMaps.HasNear(key) && demo.CityMaps.HasNear(other),
                "both street plans on the regional sheet",65);
            await Frames(36);
            Shot("village-gate-region");
            var mapRenderer=(FlatMapRenderer)typeof(FlatWorldApp).GetField("map",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(app);
            int marked=0,missing=0;
            foreach(int tile in Find().Construction.Tiles)
            {
                if(app.World.Buildings[tile]!=Structure.Road)continue;
                marked++;
                if(!mapRenderer.HasProjectedRoad(tile) ||
                    mapRenderer.InfoTexture.GetPixelData<Color32>(0)[tile].b!=FlatMapRenderer.ProjectedRoadCode)missing++;
            }
            Report($"REGION {key} -> {other} originalTiles={marked} exposed={missing}");
            Check(marked>0 && missing==0,"coarse survey remained visible over village fields");
            await CentreOn(villageEnd,scale*16);
            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key && Joined(),"village walk after zoom",65);
            await Frames(34);
            Shot("village-gate-return");
            Check(demo.Streets.TrunkPaths>0 && demo.Streets.ThroughTrips>0,"zoom discarded the village road");
            var live=demo.DevelopmentAt(key);
            var after=CityFacilitySnapshot.Capture(site,live,false).Market;
            var plans=demo.Streets.Plan;
            int prior=ZoningAndLandValueEngine.Survey(plans.City,plans.Layout,market:early).MeanValue;
            int served=ZoningAndLandValueEngine.Survey(plans.City,plans.Layout,market:after).MeanValue;
            Report($"MARKET {key} paid={early.Steps}/{after.Steps} cultivated={after.TilledQuarters}/4 land={prior}/{served}");
            await CheckMarketFork(destination,scale);
            await CheckVillageGrant(live,plans,scale);
            Check(early.Measured && after.Measured && early.Steps==0 && after.Steps>0 && served>prior,
                "funded market road does not reach the freight scheduler and appraisal");
        }

        static async Task CheckMarketFork(TownSite parent,float scale)
        {
            var links=demo.Roads.Links.Where(l=>l.Construction!=null &&
                (l.A.Key==parent.Key || l.B.Key==parent.Key) &&
                TownRoadNetwork.Separation(l.A.Location,l.B.Location)<parent.Scale*270).ToArray();
            Check(links.Length>=3,"no shared rural gateway");
            await CentreOn(parent.Location,scale*3.2f);
            await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==parent.Key,"return to market",60);
            app.SetFieldSaveTestPause(false);
            await Wait(()=>links.All(l=>l.Open && !l.Building),"both sides of the fork complete",60);
            app.SetFieldSaveTestPause(true);
            await Frames(95);
            Shot("market-family");
            int accepted=0;
            foreach(var l in links)
            {
                var peer=l.A.Key==parent.Key?l.B:l.A;
                var join=l.Road.StreetJoin;
                Report($"BRANCH {parent.Key}->{peer.Key} width={join?.HalfA:F2} length={l.Road.TotalLength/parent.Scale:F2} linked={join?.Passable} rejected={l.RejectedA!=null || l.RejectedB!=null} ends={l.AccessA?.Ends.Count}/{l.AccessB?.Ends.Count} special={l.Road.FarmMouth!=null}");
                if(join?.Passable==true && l.RejectedA==null && l.RejectedB==null)accepted++;
            }
            var group=links.Where(l=>l.Road.StreetJoin!=null)
                .GroupBy(l=>l.A.Key==parent.Key?l.Road.StreetJoin.TipA:l.Road.StreetJoin.TipB)
                .OrderByDescending(g=>g.Count()).FirstOrDefault();
            var junction=group?.Key;
            if(junction.HasValue)
            {
                var p=junction.Value;
                await CentreOn(parent.Offset(new Vector2((float)p.X,(float)p.Y)),scale*7.8f);
                await Frames(100);
                Shot("market-fork");
            }
            var current=demo.Streets;
            int barriers=PortalNeighbours(current);
            Report($"MARKET FORK served={accepted}/{links.Length} sameTip={group?.Count()} focus={current.Site.Key} astar={current.TrunkPaths} trips={current.ThroughTrips} blocked={barriers}");
            Check(accepted==links.Length && group?.Count()>=2 && current.Site.Key==parent.Key &&
                current.TrunkPaths>=2 && current.ThroughTrips>0 && barriers==0,
                "a completed branch or the shared village gate is missing");
        }

        static async Task CheckVillageGrant(TownSettlement town,CityViewResult before,float scale)
        {
            var rural=town.Site.Rural;
            var record=rural.market_road;
            int key=town.Site.Key;
            int prior=town.Site.RuralStage;
            if(prior>=2)return;
            var old=town.Cropland;
            long chart=town.FieldSurveyKey;
            var rights=old.Plots.Select(f=>(f.Key,f.Tilled)).ToArray();
            var houses=before.Layout.Lots.SelectMany(l=>l.Buildings).Select(b=>b.Centre).ToArray();
            EC.ProvinceSettlementSystem.SetStage(rural,(EC.SubordinateSettlementStage)(prior+1));
            app.World.Day+=1.1;
            await CentreOn(town.Site.Location,scale*4.6f);
            await Wait(()=>town.FieldSurveyKey!=chart && !town.FieldPending && town.Cropland!=old &&
                demo.InStreets && demo.Streets.Site.Key==key && demo.Streets.Plan.City.Site.RuralStage==prior+1,
                "village estate promotion",85);
            await Frames(60);
            var next=demo.Streets.Plan;
            int kept=rights.Count(f=>town.Cropland.Find(f.Key) is FarmPlot plot && (!f.Tilled || plot.Tilled));
            var plots=next.Layout.Lots.SelectMany(l=>l.Buildings).ToList();
            int stayed=houses.Count(p=>plots.Any(b=>(b.Centre-p).Length<.01));
            Report($"PROMOTION {key} {prior}->{town.Site.RuralStage} grants={kept}/{rights.Length} all={town.Cropland.Plots.Count} houses={stayed}/{houses.Length} all={plots.Count} ledger={record.origin}/{record.village_sites}");
            Shot("village-promoted");
            Check(kept==rights.Length && stayed==houses.Length && record==rural.market_road,
                "village promotion moved old farmland or homes");
        }
    }
}
#endif
