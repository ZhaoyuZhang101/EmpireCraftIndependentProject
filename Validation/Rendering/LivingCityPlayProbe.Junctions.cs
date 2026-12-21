// Copy beside LivingCityPlayProbe.cs, then run -cityMode Junctions.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal IEnumerable<(int a,int b,TownMapRoad strip,bool paid)> ValidationApproaches()
        {
            foreach(var l in links)
                if(l.Open && !l.Building && l.Road.HasPath)yield return (l.A.Key,l.B.Key,l.Road,true);
            foreach(var pair in junctions)
                foreach(var road in pair.Value.Surfaces)yield return (pair.Key.Item1,pair.Key.Item2,road,false);
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal LivingCitySurface ValidationSheet(int key)
        {
            if(site.Key==key)return this;
            return adjoining.Find(n=>n.site.Key==key && n.drawing);
        }

        internal bool ValidationJoined(CityStreetJoin join) => Array.IndexOf(surveyed,join)>=0;

        internal CityStreetPaving ValidationBake(CityPoint point) =>
            CityStreetPaving.Bake(plan.City,plan.Layout,point,72,surveyed,site.Key);

        internal Mesh ValidationWalkSurface()
        {
            CityStreetPaving BakeSheet(LivingCitySurface s) =>
                CityStreetPaving.Bake(s.plan.City,s.plan.Layout,new CityPoint(s.bedOrigin.x,s.bedOrigin.z),
                    s.bedCoverage,s.surveyed,s.site.Key);
            var mesh=BakeSheet(this);
            foreach(var (other,_) in walkSheets)
                mesh.ValidationAppend(BakeSheet(other),other.placement);
            return mesh.CreateMesh();
        }

        // Use the same millimetre quantization as the existing A* plugin.
        // Count each curb only when it is joined to both city sheets.
        internal (int count,int imported,int links) ValidationPortal(CityStreetJoin join,Action<string> trace=null)
        {
            var next=new Dictionary<Pathfinding.Int3,List<int>>();
            var path=join.Path(site.Key);
            double half=join.A==site.Key?join.HalfA:join.HalfB;
            int k=(path.Length-1)/2;
            var forward=(path[k+1]-path[k]).Normalized;
            var mid=CityPoint.Lerp(path[k],path[k+1],.5);
            Pathfinding.Int3 At(CityPoint p)=>(Pathfinding.Int3)new Vector3((float)p.X,0,(float)p.Y);
            void Wire(CityPoint p,int id)
            {
                var node=At(p);
                if(!next.TryGetValue(node,out var edges))next.Add(node,edges=new());
                edges.Add(id);
            }
            for(int i=0;i<footways.Count;i++)
            {
                Wire(footways[i].a,i);
                Wire(footways[i].b,i);
            }
            int sidewalks=0;
            string XY(CityPoint p)=>$"({p.X:F6},{p.Y:F6})";
            foreach(int side in new[]{-1,1})
            {
                var aim=mid+forward.Perp*(side*(half-(.32+half*.163)*.49));
                int seed=-1;
                double gap=.65;
                for(int i=0;i<footways.Count;i++)
                {
                    double d=CityGeometry.SegmentDistance(aim,footways[i].a,footways[i].b,out _);
                    if(d<gap){seed=i;gap=d;}
                }
                trace?.Invoke($"CURB {side} aim={XY(aim)} seed={seed} gap={gap:F5} local={ownWalks.Count} edge={XY(path[k])}->{XY(path[k+1])}");
                if(seed<0)
                {
                    if(trace!=null)
                        for(int i=0;i<footways.Count;i++)
                            if(CityGeometry.SegmentDistance(aim,footways[i].a,footways[i].b,out _)<3)
                                trace($"CURB MISSING {i} {XY(footways[i].a)}->{XY(footways[i].b)}");
                    continue;
                }
                bool left=false,right=false;
                var stack=new Stack<int>();stack.Push(seed);
                var seen=new HashSet<int>();
                while(stack.Count>0 && !(left && right))
                {
                    int i=stack.Pop();
                    if(!seen.Add(i))continue;
                    if(i<ownWalks.Count)left=true;else right=true;
                    foreach(int j in next[At(footways[i].a)])stack.Push(j);
                    foreach(int j in next[At(footways[i].b)])stack.Push(j);
                }
                if(left && right)sidewalks++;
                trace?.Invoke($"CURB result {side} cells={seen.Count} local={left} imported={right}");
                if(trace==null || left && right)continue;
                foreach(var i in seen)
                {
                    var (a,b,room)=footways[i];
                    if(CityGeometry.SegmentDistance(aim,a,b,out _)>24)continue;
                    trace($"CURB LINK {i} {XY(a)}->{XY(b)} room={room:F3}");
                    foreach(var p in new[]{a,b})
                    {
                        if(next[At(p)].Count>1)continue;
                        double nearest=20;
                        int candidate=-1;
                        CityPoint snap=default;
                        for(int j=0;j<footways.Count;j++)
                        {
                            if(seen.Contains(j))continue;
                            var q=footways[j];
                            double d=CityGeometry.SegmentDistance(p,q.a,q.b,out double u);
                            if(d>=nearest)continue;
                            nearest=d;candidate=j;snap=CityPoint.Lerp(q.a,q.b,u);
                        }
                        if(candidate<0)continue;
                        var f=footways[candidate];
                        trace($"CURB DANGLING {XY(p)} key={At(p)} nearest={nearest:F6} -> {candidate} {XY(f.a)}->{XY(f.b)} closest={XY(snap)} key={At(snap)}");
                    }
                }
            }
            return (sidewalks,footways.Count-ownWalks.Count,walkSheets.Count);
        }
    }

    internal sealed partial class CityStreetPaving
    {
        // Build the footfall oracle from the districts that were actually
        // drawn, including their 3D placement, independently of A* coordinates.
        internal void ValidationAppend(CityStreetPaving peer,Matrix4x4 placement)
        {
            int start=vertices.Count;
            foreach(var p in peer.vertices)
            {
                var q=placement.MultiplyPoint3x4(p);
                q.y=p.y;
                vertices.Add(q);
            }
            normals.AddRange(peer.normals);
            ink.AddRange(peer.ink);
            if(peer.markings!=null)
            {
                markings??=new List<Vector4>();
                while(markings.Count<start)markings.Add(default);
                markings.AddRange(peer.markings);
            }
            FillMarkings();
            foreach(int index in peer.triangles)triangles.Add(start+index);
        }

        // Inspect the baked triangles, independent of the terrain material,
        // road colour, shadows, agents and anti-aliasing on the camera pass.
        internal int ValidationRoad(CityPoint point)
        {
            float x=(float)point.X,z=(float)point.Y;
            static float Side(Vector3 p,Vector3 q,float x,float z)=>
                (q.x-p.x)*(z-p.z)-(q.z-p.z)*(x-p.x);
            for(int i=0;i<bridgeIndex;i+=3)
            {
                int k=triangles[i];
                var a=vertices[k];
                if(a.y<RoadY-.0001f)continue;
                var b=vertices[triangles[i+1]];
                var c=vertices[triangles[i+2]];
                if(x<Mathf.Min(a.x,Mathf.Min(b.x,c.x)) || x>Mathf.Max(a.x,Mathf.Max(b.x,c.x)) ||
                    z<Mathf.Min(a.z,Mathf.Min(b.z,c.z)) || z>Mathf.Max(a.z,Mathf.Max(b.z,c.z)))continue;
                if(Side(a,b,x,z)>1e-5f || Side(b,c,x,z)>1e-5f || Side(c,a,x,z)>1e-5f)continue;
                return a.y>RoadY+.0001f || b.y>RoadY+.0001f || c.y>RoadY+.0001f ? 2 : 1;
            }
            return 0;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // -cityMode MarketLaneView. Keep the real map, material and 5% work front.
        // Use a separate, paused project to lock the surveyed route and its direction.
        static async Task MarketLaneView()
        {
            RegionalCamera();
            var chart=demo.ChartSites;
            var seat=chart.Single(s=>s.Key==17);
            site=chart.Single(s=>s.Key==-58);
            var route=new[]{59793,59794,60306,60307,60308,60309,60821,60822,60823,60824,61336,61337,61849};
            Check(app.World.Width==512 && seat.Tile==route[0] && site.Tile==route[12] &&
                site.Village && seat.City==site.City,"wrong market lane world");
            using var maps=new CityMapLayer(null);
            foreach(int key in new[]{-41,-18,17,-58})
            {
                var town=chart.Single(s=>s.Key==key);
                int era=CityMapLayer.PreviewEra=key==-41 || key==-18 ? 0 : 2;
                await CentreOn(town.Location,town.Village ? 1320 : 630);
                await Wait(()=>demo.CityMaps?.ShownEra(key)==era && demo.CityMaps.Access(key)?.Era==era &&
                    demo.CityMaps.StreetPlan(key)!=null,"market lane map "+key,120);
                var access=demo.CityMaps.Access(key);
                maps.ValidationMarketSheet(town,access);
                Report($"MARKET-VIEW #{key} E{era} measured={access.MeasuredGates} structures={access.Structures}");
            }
            Check(maps.Access(-58).Structures==14 && maps.Access(17).StoneGates,"missing market street");
            float tile=Mathf.PI*2/app.World.Width;
            using var roads=new TownRoadNetwork(null,app.World,null,null){StreetMaps=maps};
            var link=roads.ValidationMarketLane(seat,site,route);
            var job=link.Construction;
            int workers=job.WorkerCount;
            Report("MARKET-VIEW 17->-58 tiles="+string.Join(",",route));
            async Task Picture(string tag,Vector2 metres,float ppt)
            {
                var at=site.Offset(metres);
                await CentreOn(at,ppt);
                await Wait(()=>demo.CityMaps.HasNear(-58) && demo.CityMaps.StreetPlan(-58)?.Era==2,
                    "village detail "+tag,90);
                await Frames(16);
                roads.Draw(nav,at,tile*2,0,cam,null,false,false,advancing:false);
                var road=link.Road;
                var ink=road.ValidationMapInk;
                var same=demo.Roads.Links.Where(l=>l.A.Key==17 && l.B.Key==-58 || l.B.Key==17 && l.A.Key==-58)
                    .Select(l=>l.Road.ValidationMapInk).Where(r=>r && r.enabled).ToArray();
                Check(ink && ink.enabled && road.ShowSurvey && road.IsPrinted &&
                    link.AccessA==maps.Access(17) && link.AccessB==maps.Access(-58) &&
                    link.AccessA.StoneMouth(seat,road.At(0),out _,out _) &&
                    link.AccessB.VillageMouth(site,road.At(1),out _,out _),"unpublished market survey "+tag);
                Check(job==link.Construction && job.WorkerCount==workers && job.Tiles.SequenceEqual(route) &&
                    job.Progress==.05f && road.BuiltProgress==job.Progress && link.Building && !link.Open,
                    "market road work changed "+tag);
                Check(nav.TryProjectLocationToScreen(road.At(1),out var mouth) && cam.pixelRect.Contains(mouth),
                    "village mouth outside picture "+tag);
                int hits=RoadContacts(road,site,demo.CityMaps.StreetPlan(-58),tag);
                int pixels=0;
                try
                {
                    // A rediscovered copy could cover this same line. Hide only that pair.
                    foreach(var r in same)r.enabled=false;
                    var shown=Shot(tag,true);
                    ink.enabled=false;
                    var bare=Shot(tag+"-bare",true);
                    for(int i=0;i<shown.Length;i++)
                    {
                        var a=shown[i];var b=bare[i];
                        if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>30)pixels++;
                    }
                }
                finally
                {
                    ink.enabled=true;
                    foreach(var r in same)r.enabled=true;
                }
                Report($"MARKET-VIEW {tag} mouth={site.LocalMetres(road.At(1))} screen={mouth} rows={road.SurveyRows} "+
                    $"hits={hits} progress={job.Progress:R} workers={workers} changed={pixels} duplicates={same.Length}");
                Check(hits==0 && pixels>=100,"market stroke missing or crossing a roof "+tag);
            }
            // The standard paper zoom shows the two original roofs and the village turn.
            await Picture("market-17-to-58-village",new Vector2(69,-40),1880);
            try
            {
                // The same editor-only paper magnification used by the bridge probe.
                nav.PaperLimitForValidation=4380;
                await Picture("market-17-to-58-mouth",new Vector2(157,-57),4380);
            }
            finally { nav.PaperLimitForValidation=0; }
        }

        static partial void TryAdditionalSuite(string name,ref Task test)
        {
            if(name=="MarketLaneView")test=MarketLaneView();
            if(name=="TwinWalls")test=CheckTwinWalls();
            if(name=="CountryPost")test=CheckCountryPost();
            if(name=="StreetBends")test=CheckStreetBends();
            if(name=="CoastalWalk" || name=="CoastalCaps")test=CheckCoastalDistrict(name=="CoastalWalk");
            if(name=="LightRail")test=CheckLightRail();
            if(name=="Delta66")test=CheckDeltaRoads();
            if(name=="BridgeMouths")test=CheckBridgeMouths();
            if(name=="Interchanges")test=CheckInterchanges();
            if(name=="Curtain66")test=CheckCurtain66();
            if(name=="FieldRoads")test=CheckFieldRoads();
            if(name=="ArchiveOpening")test=ArchiveOpening();
            if(name=="DeltaFresh")test=CheckDeltaRoads();
            if(name=="IntercityRail")test=CheckIntercityRail();
            if(name=="Boulevards" || name=="BoulevardLegacy")test=CheckBoulevards(name=="BoulevardLegacy");
            if(name=="RoadWeb" || name=="RoadWebLegacy")test=CheckRoadWeb();
            if(name=="IslandAudit" || name=="IslandGrowthRoads")test=CheckIslandAudit();
            if(name=="IslandRoads" || name=="IslandStreets" || name=="IslandInk")test=CheckIslandRoads();
            if(name=="RailDelta")test=CheckRailDelta();
            if(name=="RailDeltaArchive")test=CheckArchivedRailDelta();
            if(name=="DeltaMarkets")test=CheckDeltaMarkets();
            if(name=="TwinLight")test=CheckTwinLight();
            if(name=="RailAtlas")test=CheckRailAtlas();
            if(name=="WardLinks")test=CheckWardLinks();
            if(name=="Valley")test=CheckValleys();
            if(name=="PaidBridges")test=CheckPaidBridges();
            if(name=="VillageMarkets")test=CheckVillageMarkets();
            if(name=="MarketRoads" || name=="MarketWalks")test=CheckRoadWeb();
            if(name=="Districts")test=CheckDistricts();
            if(name=="VillageArt")test=CheckVillageArt();
            if(name=="VillageRooms")test=CheckVillageRooms();
            if(name=="PanoramaWheel")test=CheckPanoramaWheel();
            if(name=="Atlas" || name=="AtlasRail" || name=="AtlasScript" || name=="AtlasRenew")test=CheckPanoramaAtlas();
            if(name=="Junctions")test=CheckStreetJunctions();
            if(name=="Stream")test=CheckStreetStreaming();
            if(name=="Haul")test=CheckHaul();
            if(name=="HaulArchive")test=CheckArchivedHaul();
            if(name=="DeltaHaul")test=CheckDeltaHaul();
            if(name=="Travellers")test=CheckTravellers();
            if(name=="MapCache")test=CheckMapCache();
            if(name=="Lanes")test=CheckLaneLinks();
            if(name=="LaneSurvey")test=CheckLaneSurvey();
            if(name=="Frontages")test=CheckFrontages();
            if(name=="Wayposts")test=CheckWayposts();
            if(name=="EraStreets")test=CheckEraStreets();
            if(name=="EraTraffic")test=CheckEraTraffic();
            if(name=="Stones")test=CheckStones();
            if(name=="Watch")test=CheckWatch();
            if(name=="WatchRoutes")test=CheckWatchRoutes();
            if(name=="StreetTransit")test=CheckStreetTransit();
            if(name=="Landmarks")test=CheckLandmarks();
            if(name=="Production")test=CheckProduction();
            if(name=="Concourse")test=CheckConcourse();
            if(name=="StageEvolution")test=CheckStageEvolution();
            if(name=="StreetLife")test=CheckStreetLife();
            if(name=="Portals" || name=="PortalsLegacy")test=CheckStreetPortals();
            if(name=="Country"||name=="Clearing"||name=="FarmFilm"||name=="FarmCalendar")test=CheckCountry();
            if(name=="UrbanControls")test=CheckUrbanControls();
            if(name=="Interiors")test=CheckInteriors();
            if(name=="CoverageWeather")test=CheckStreetCoverage();
            if(name=="RainLock")test=CheckRainLock();
            if(name=="Showers")test=CheckStreetShowers();
            if(name=="WeatherReel")test=RecordShowers();
            if(name=="WalkingLights")test=CheckWalkingLights();
            if(name=="Signals")test=CheckSignals();
            if(name=="Census")test=CheckCensusChanges();
            if(name=="Banks")test=CheckStreetBanks();
            if(name=="Rain")test=CheckStreetWeather();
            if(name=="StreetRain")test=CheckStreetRain();
            if(name=="CrossTown")test=CheckModernJunctions();
            if(name=="Verge")test=CheckStreetVerge();
            if(name=="Crowd")test=CheckJunctionCrowd();
            if(name=="Planting")test=CheckStreetPlanting();
            if(name=="WorksFaces")test=CheckWorksFaces();
        }

        static void CheckSurfacePair(LivingCitySurface view,TownMapRoad road)
        {
            var join=road.StreetJoin;
            Check(join!=null,"no survey");
            var a=view.ValidationSheet(join.A);
            var b=view.ValidationSheet(join.B);
            Check(a!=null && b!=null && a.ValidationJoined(join) && b.ValidationJoined(join),
                "joint not shared by both visible street meshes");
            var p=a.Site.LocalMetres(road.At(.5f));
            var local=new CityPoint(p.x,p.y);
            var first=a.ValidationBake(local);
            var second=b.ValidationBake(join.IntoB.Apply(local));
            int gaps=0,kerb=0,overlap=0,samples=0;
            for(int j=0;j<=80;j++)
            {
                var pos=a.Site.LocalMetres(road.At(j/80f));
                var heading=(a.Site.LocalMetres(road.At((j+.15f)/80f))-a.Site.LocalMetres(road.At((j-.15f)/80f))).normalized;
                var dir=new CityPoint(heading.x,heading.y);
                for(int i=-2;i<=2;i++)
                {
                    var q=new CityPoint(pos.x,pos.y)+dir.Perp*(i*.275*join.HalfA);
                    int one=first.ValidationRoad(q),two=second.ValidationRoad(join.IntoB.Apply(q));
                    if(one==0 && two==0)gaps++;
                    if(one==2 || two==2)kerb++;
                    if(one==1 && two==1)overlap++;
                    samples++;
                }
            }
            Report($"BED {join.A}/{join.B} E{join.Era} native={a.JoinedSpans}/{b.JoinedSpans} " +
                $"samples={samples} gaps={gaps} blockedByKerb={kerb} overlap={overlap}");
            Check(first.JoinedSpans>0 && gaps==0 && kerb==0,"pavement gap or blocked carriageway");
        }

        static async Task CheckStreetJunctions()
        {
            // This test checks the original, densely populated delta including
            // the saved -11/55 village project, regardless of new world spacing.
            string fixture=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
            if(!string.IsNullOrEmpty(fixture))
            {
                await RestoreCampaign(fixture);
                site=demo.DemonstrationSite;
                app.SetFieldSaveTestPause(false);
            }
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var delta=catalogue.Sites.Where(s=>s.Scale>0 && site.LocalMetres(s.Location).magnitude<500)
                .OrderBy(s=>s.Key).ToDictionary(s=>s.Key);
            var centre=site.Offset(new Vector2(98,-126));
            var dam=delta[55];
            CityMapLayer.PreviewEra=4;
            await CentreOn(centre,61);
            await Wait(()=>delta.Values.Count(s=>demo.CityMaps?.ShownEra(s.Key)==Math.Max(CityViewBuilder.EraOf(s),4))>=4,
                "delta 4",50);
            await Frames(142);
            await CentreOn(centre,61);
            await CentreOn(dam.Location,72);
            await Frames(110);
            var reference=demo.Roads.Links.First(l=>(l.A.Key==55 && l.B.Key==-11)||(l.B.Key==55 && l.A.Key==-11));
            Report($"LOOK {nav.PixelsPerTile}, orientation={nav.StreetTilt}, dam at {dam.LocalMetres(nav.ChartCentre)}");
            var all=demo.Roads.ValidationApproaches()
                .Where(j=>delta.ContainsKey(j.a) && delta.ContainsKey(j.b)).ToArray();
            Report($"INVENTORY {all.Length}");
            foreach(var j in all)
            {
                var ctr=dam.LocalMetres(j.strip.At(.5f));
                var d=dam.LocalMetres(j.strip.At(1))-dam.LocalMetres(j.strip.At(0));
                Report($"LINK {j.a}/{j.b} paid={j.paid} centre={ctr:F2} vector={d:F2} length={j.strip.TotalLength/dam.Scale:F2}");
            }
            await CentreOn(reference.Road.At(.5f),694.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.AdjacentSites>0,"survey focus",35);
            await Frames(85);
            Check(demo.InStreets && demo.Streets.Paved,"missing surveyed street surfaces");
            var image=Shot("approach",true);
            var view=demo.Streets;
            var frame=view.Frame;
            var focus=view.Site;
            Vector2 Screen(PlanetLocation loc)
            {
                var pos=focus.LocalMetres(loc);
                return frame.Screen(new Vector3(pos.x,.056f,pos.y));
            }
            string Description(int key,PlanetLocation loc)
            {
                var plan=demo.CityMaps.StreetPlan(key);
                if(!delta.TryGetValue(key,out var s) || plan==null)return key+" other";
                var g=plan.City.Graph;
                var v=s.LocalMetres(loc);
                var p=new CityPoint(v.x,v.y);
                var e=g.Edges.Where(r=>r.Alive && r.Class!=StreetClass.Rail)
                    .OrderBy(r=>CityGeometry.SegmentDistance(p,g.PA(r),g.PB(r),out _)).First();
                var gap=CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out var where);
                return $"{s.Name} {v:F2} {e.Class}#{e.Id} half={g.PavedHalfWidth(e.Class):F2} t={where:F3} " +
                    $"gap={gap:F3}deg={g.Degree(e.A)}/{g.Degree(e.B)} bearing={(g.PB(e)-g.PA(e)).Normalized.X:F2},{(g.PB(e)-g.PA(e)).Normalized.Y:F2}";
            }
            Report($"CAM focus={focus.Key} scale={focus.Scale:E4} adjacent={view.AdjacentSites} ppm={frame.PixelsPerMetre:F3}");
            var pixel=new Vector2(cam.pixelWidth*.5f,cam.pixelHeight*.5f);
            var candidates=demo.Roads.ValidationApproaches()
                .Where(p=>delta.ContainsKey(p.a) || delta.ContainsKey(p.b))
                .Select(j=>(j,distance:Enumerable.Range(0,33).Min(i=>Vector2.Distance(pixel,Screen(j.strip.At(i/32f))))))
                .OrderBy(p=>p.distance).ToArray();
            foreach(var item in candidates.Take(10))
            {
                var j=item.j;
                var road=j.strip;
                var lr=road.StripAt(road.SurveyRows/2);
                double span=TownRoadNetwork.Separation(lr.left,lr.right)/focus.Scale;
                Report($"SEAM {j.a}/{j.b} paid={j.paid} style={road.Style} d={item.distance:F1}px span={span:F2}m " +
                    $"len={road.TotalLength/focus.Scale:F2}m path={Screen(road.At(0)):F1} {Screen(road.At(.5f)):F1} {Screen(road.At(1)):F1}");
                Report(Description(j.a,road.At(0))+" -> "+Description(j.b,road.At(1)));
                var join=road.StreetJoin;
                if(join!=null && delta.ContainsKey(j.a))
                {
                    Report($"JOIN {j.a}/{j.b} E{join.Era} {join.Kind} halves={join.HalfA:F2}/{join.HalfB:F2}m segments={join.PathA.Length-1}");
                    Check(!road.CrossesParcels(delta[j.a],join.Left) && road.HasContinuousGround(),"widening through terrain or facade");
                    if(delta.TryGetValue(j.b,out var peer))Check(!road.CrossesParcels(peer,join.Right),"right facade overlap");
                }
            }
            Check(candidates.Length>0 && candidates[0].distance<25,"photo site did not match");
            var hit=candidates[0].j;
            var overlay=(MeshRenderer)typeof(TownMapRoad).GetField("renderer",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(hit.strip);
            Check(overlay,"road not projected");
            bool was=overlay.enabled;
            Color32[] bare;
            try
            {
                overlay.enabled=false;
                bare=Shot("without-map-ribbon",true);
            }
            finally { overlay.enabled=was; }
            int changed=0, count=0,peak=0;
            for(int i=1;i<80;i++)
            {
                var road=hit.strip;
                float p=i/80f;
                Vector2 at=Screen(road.At(p));
                var dir=(Screen(road.At(p+.002f))-Screen(road.At(p-.002f))).normalized;
                for(int offset=-6;offset<=6;offset++)
                {
                    var sample=at+new Vector2(dir.y,-dir.x)*offset;
                    if(!cam.pixelRect.Contains(sample))continue;
                    int index=(int)sample.x+(int)sample.y*cam.pixelWidth;
                    var a=image[index];var b=bare[index];
                    int d=Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
                    if(d>20)changed++;
                    peak=Math.Max(peak,d);
                    count++;
                }
            }
            Report($"RIBBON {hit.a}/{hit.b} changed={changed}/{count} channelSumMax={peak}");
            Check(hit.strip.StreetJoin is { HalfA: >=4.5 } && hit.strip.Style==TownMapRoad.SurfaceStyle.UrbanCollector,
                "street classification/width lost at a funded road");
            CheckSurfacePair(view,hit.strip);
            var portal=view.ValidationPortal(hit.strip.StreetJoin,s=>Report(s));
            Report($"WALK JOIN {hit.a}/{hit.b} sides={portal.count}/2 imported={portal.imported} walked neighbours={portal.links}");
            Check(portal.count==2,"not both pavements continue on foot into the next city");
            Check(count>=900 && changed<=count/100,"a terrain ribbon still fills the space between two clipped street sheets");
            await CheckPavingBuffers(view,hit.strip.StreetJoin);
        }
    }
}
#endif
