// -cityMode Portals. Check both banks in the actual game camera, including
// roads from neighbouring charts and the two reported historical viewpoints.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal IEnumerable<LivingCitySurface> PortalDistricts()
        {
            yield return this;
            foreach(var other in adjoining)if(other.drawing && other.rings!=null)yield return other;
        }

        internal int PortalBatches()
        {
            int count=0;
            var owner=districtOwner??this;
            foreach(var list in wallJoins.Values)
            foreach(var batch in list)
            {
                var mesh=batch.Models[finest?1:0];
                if(mesh && owner.groups.TryGetValue(mesh,out var matrices) && matrices.Count>0)count++;
            }
            return count;
        }


        internal IReadOnlyList<CityStreetJoin> PortalSeams=>surveyed;
        internal int TrunkPaths=>routes?.JoinedWalks??0;
        internal int ThroughTrips
        {
            get
            {
                if(routes==null)return 0;
                int count=0;
                foreach(var walk in trunkWalks)
                {
                    if(walk.Path.Length<2)continue;
                    var entrance=walk.Path[0];
                    var exit=walk.Path[walk.Path.Length-1];
                    foreach(var route in routes.Routes)
                    {
                        bool here=false,there=false;
                        for(int i=0;i<route.StopCount;i++)
                        {
                            var point=route.Stop(i).at;
                            var at=new CityPoint(point.x,point.y);
                            if(CityPoint.Distance(at,entrance)<.03)here=true;
                            if(CityPoint.Distance(at,exit)<.03)there=true;
                        }
                        if(here && there)count++;
                    }
                }
                return count;
            }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static void AuditPortals(LivingCitySurface view,ref int errors)
        {
            var graph=view.Plan.City.Graph;
            int blocked=0,closed=0,narrow=0,bridges=0,crossed=0,turns=0;
            foreach(var ring in view.Rings)
            {
                if(ring.Rank==0)Check(ring.Portals.SequenceEqual(CityStreetWallPlan.OuterPortals(view.Plan.City)),
                    "3D gate differs from regional survey at "+view.Site.Key);
                for(int i=0;i<ring.Spans.Count;i++)
                {
                    var a=ring.Spans[i];var b=ring.Spans[(i+1)%ring.Spans.Count];
                    Check(CityPoint.Distance(a.B,b.A)<1e-4,"unjoined wall centreline");
                    if(a.Gate>=0 || b.Gate>=0 || !a.Bends)continue;
                    turns++;
                    foreach(double z in new[]{-2.28,-1.3,0,1.3,2.28})
                        Check(CityPoint.Distance(a.Trace(1,z),b.Trace(0,z))<.0001,"wall course split at "+a.B);
                }
                foreach(var gate in ring.Portals)
                {
                    var a=gate.Centre-gate.Outside*.24;var b=gate.Centre+gate.Outside*.24;
                    if(ring.Blocks(a,b,0,null) || !ring.Blocks(a,b,1<<gate.Face,null))
                    {
                        errors++;
                        Report($"INVALID threshold city={view.Site.Key} p={gate.Centre} width={gate.Width:F2}");
                    }
                }
                // Streets change the built course around historic plots and
                // bridge piers. Test the joined ring used for movement, not
                // the initial perimeter before the mason set the thresholds.
                var outline=ring.Spans.Select(s=>s.A).ToArray();
                for(int i=0;i<outline.Length;i++)
                {
                    var p=outline[i];var q=outline[(i+1)%outline.Length];
                    foreach(int id in graph.EdgesNear(p,q,.05))
                    {
                        var e=graph.Edges[id];
                        if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                        var a=graph.PA(e);var b=graph.PB(e);
                        if(!CityGeometry.Intersect(a,b,p,q,out var t,out _))continue;
                        var d=(b-a).Normalized;
                        var x=CityPoint.Lerp(a,b,t);
                        if(Math.Min(t,1-t)*(b-a).Length<.01 ||
                            CityGeometry.Contains(outline,x-d*.01)==CityGeometry.Contains(outline,x+d*.01))continue;
                        crossed++;
                        if(e.Bridge)bridges++;
                        bool shut=ring.Blocks(a,b,0,null);
                        bool leak=!ring.Blocks(a,b,15,null);
                        if(shut)blocked++;
                        if(leak)closed++;
                        double clearance=-100;
                        foreach(var gate in ring.Portals)
                        {
                            if(CityPoint.Distance(x,gate.Centre)>gate.HalfArc+3)continue;
                            double cosine=CityPoint.Dot(d,gate.Outside);
                            if(Math.Abs(cosine)<.0001)continue;
                            double offset=CityPoint.Dot(gate.Centre-x,gate.Outside)/cosine;
                            double lateral=Math.Abs(CityPoint.Dot(x+d*offset-gate.Centre,gate.Along));
                            clearance=Math.Max(clearance,(gate.Width*.5-lateral)*Math.Abs(cosine));
                        }
                        var half=graph.PavedHalfWidth(e.Class);
                        var side=d.Perp*half;
                        bool tight=clearance+.01<half ||
                            ring.Blocks(a+side,b+side,0,null) || ring.Blocks(a-side,b-side,0,null);
                        if(tight)narrow++;
                        if(shut || leak || tight || e.Bridge)
                            Report($"CROSS city={view.Site.Key} rank={ring.Rank} edge={id} {e.Class} bridge={e.Bridge} at={x} " +
                                $"road={a}->{b} blocked={shut} leak={leak} half={half:F4} clear={clearance:F4}");
                        if(shut || leak || tight)
                        {
                            var closest=ring.Portals.OrderBy(g=>CityPoint.Distance(g.Centre,x)).FirstOrDefault();
                            Report($"    WALL {p}->{q} skew={Math.Abs(CityPoint.Cross(d,(q-p).Normalized)):F6} " +
                                $"near={closest.Centre} width={closest.Width:F3} arc={closest.HalfArc*2:F3} outside={closest.Outside}");
                            foreach(var span in ring.Spans)
                                if(CityGeometry.SegmentDistance(x,span.A,span.B,out _)<=19)
                                    Report($"    CURTAIN {span.A}->{span.B} gate={span.Gate}");
                            foreach(var edge in graph.EdgesNear(x,x,20))
                            {
                                var road=graph.Edges[edge];
                                if(CityGeometry.SegmentDistance(x,graph.PA(road),graph.PB(road),out _)<=18)
                                    Report($"    ROAD {road.Id} {road.Class} {graph.PA(road)}->{graph.PB(road)}");
                            }
                        }
                    }
                }
            }
            Report($"PORTALS city={view.Site.Key} E{view.Plan.Era} rings={view.Rings.Count} doors={view.Rings.Sum(r=>r.Portals.Count)} " +
                $"drawn={view.PortalsDrawn} bends={turns} batches={view.PortalBatches()} crossings={crossed} bridges={bridges} " +
                $"blocked={blocked} leak={closed} narrow={narrow} A*={view.RoutedPaths}/{view.RouteSearches} walkers={view.WalkersDrawn}");
            errors+=blocked+closed+narrow;
        }

        static CityPoint PortalLocal(TownSite town,PlanetLocation location)
        {
            var p=town.LocalMetres(location);
            return new CityPoint(p.x,p.y);
        }

        static int PortalNeighbours(LivingCitySurface view)
        {
            int conflicts=0,regional=0;
            var districts=view.PortalDistricts().ToArray();
            foreach(var target in districts)
            {
                var town=target.Site;
                foreach(var source in districts)
                {
                    if(target==source)continue;
                    var graph=source.Plan.City.Graph;
                    CityPoint Project(CityPoint p)=>PortalLocal(town,source.Site.Offset(new Vector2((float)p.X,(float)p.Y)));
                    foreach(var e in graph.Edges)
                    {
                        if(!e.Alive || e.Class>=StreetClass.Expressway)continue;
                        var a=Project(graph.PA(e));var b=Project(graph.PB(e));
                        foreach(var ring in target.Rings)
                            if(ring.Blocks(a,b,0,null) && conflicts++<10)
                                Report($"FOREIGN {source.Site.Key}->{town.Key} edge={e.Id} bridge={e.Bridge} {a}->{b}");
                    }
                }
                foreach(var link in demo.Roads.Links)
                {
                    if(link.Road==null || link.A.Key!=town.Key && link.B.Key!=town.Key)continue;
                    var road=link.Road;
                    var mouth=PortalLocal(town,road.At(link.A.Key==town.Key?0:1));
                    double gap=target.Rings.SelectMany(r=>r.Portals).Select(g=>CityPoint.Distance(g.Centre,mouth)).DefaultIfEmpty(-1).Min();
                    bool hit=false;
                    for(int i=1;i<road.SurveyRows && !hit;i++)
                    {
                        var a=road.StripAt(i-1);var b=road.StripAt(i);
                        foreach(var ring in target.Rings)
                            if(ring.Blocks(PortalLocal(town,a.left),PortalLocal(town,b.left),0,null) ||
                               ring.Blocks(PortalLocal(town,a.right),PortalLocal(town,b.right),0,null))
                            {hit=true;break;}
                    }
                    Report($"APPROACH city={town.Key} {link.A.Key}->{link.B.Key} at={mouth} door={gap:F2} blocked={hit} " +
                        $"open={link.Open} building={link.Building} progress={road.BuiltProgress:F3} " +
                        $"rejected={link.RejectedA!=null || link.RejectedB!=null} joined={road.StreetJoin!=null} printed={road.IsPrinted}");
                    if(link.Open && !link.Building && hit && road.IsPrinted && link.RejectedA==null && link.RejectedB==null)regional++;
                }
            }
            Report($"SHEETS count={districts.Length} adjacent={conflicts} regional={regional}");
            return conflicts+regional;
        }

        static TownRoadNetwork.Link VillageLink() =>
            demo.Roads.Links.First(l=>(l.A.Key==55 && l.B.Key==-11)||(l.B.Key==55 && l.A.Key==-11));

        static void CheckVillageSeam(LivingCitySurface view, bool open)
        {
            var peer=view.PortalDistricts().FirstOrDefault(t=>t.Site.Key==55);
            var seam=view.PortalSeams.FirstOrDefault(s=>s.Other(view.Site.Key)==55);
            Check(peer!=null && seam!=null && peer.PortalSeams.Contains(seam),"village and city do not share a surveyed seam");
            var path=seam.Path(view.Site.Key);
            Check(path.Length>=3,"village trunk missing its bend");
            double minCos=1;
            for(int i=1;i<path.Length-1;i++)
                minCos=Math.Min(minCos,CityPoint.Dot((path[i]-path[i-1]).Normalized,(path[i+1]-path[i]).Normalized));
            Report($"SEAM {view.Site.Key}->55 path={path[0]}->{path.Last()} points={path.Length} " +
                $"minCos={minCos:F3} passable={seam.Passable}");
            Check(minCos>.98 && seam.Passable==open,"village trunk bent sharply or ignored funded road progress");
        }

        static void CheckStreetInk(string label,Color32[] pixels)
        {
            var link=VillageLink();
            Check(link.Construction!=null && link.Construction.Completed,"village connection did not finish");
            var surface=(FlatMapRenderer)typeof(FlatWorldApp).GetField("map",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(app);
            int known=0,missing=0;
            foreach(int tile in link.Construction.Tiles)
            {
                if(app.World.Buildings[tile]!=Structure.Road)continue;
                known++;
                byte code=surface.InfoTexture.GetPixelData<Color32>(0)[tile].b;
                bool covered=surface.HasProjectedRoad(tile);
                if(!covered || code!=FlatMapRenderer.ProjectedRoadCode)missing++;
                Report($"STAMP {label} tile={tile} code={code} covered={covered}");
            }
            int ink=0;
            int width=cam.pixelWidth,height=cam.pixelHeight;
            for(int y=0;y<height/4;y++)
            for(int x=0;x<width*4/10;x++)
            {
                var c=pixels[y*width+x];
                if(c.r>210 && c.g>210 && c.b>210 && Math.Abs(c.r-c.g)<6 && Math.Abs(c.g-c.b)<6)ink++;
            }
            Report($"PAPER {label} old-road pixels={ink} stamps={known} uncovered={missing}");
            Check(known>0 && missing==0 && ink<200,"old regional road still printed over the surveyed field and wall");
        }

        static async Task CheckStreetPortals()
        {
            bool legacy=Mode=="PortalsLegacy";
            if(legacy)await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"));
            var original=site;
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            app.SetFieldSaveTestPause(true);
            int errors=0,doors=0,draws=0;
            bool surveyedWorks=false;
            try
            {
                // Spaced province seats changed the generated roster. Keep
                // the old district where available and exercise a river site
                // on every map in addition to the bridge and gate fixtures.
                var river=catalogue.Sites.Where(s=>!s.Village && s.Key!=4 && s.Key!=5 && s.Key!=8)
                    .OrderByDescending(s=>s.RiverScore).ThenBy(s=>s.Key).First();
                var cases=legacy ? new[]{(-11,0),(-11,1)} :
                    new[]{(5,1),(4,2),(5,3),(8,2),(river.Key,2)}.Concat(catalogue.Sites
                        .Where(s=>s.Key==53 && s.Key!=river.Key).Select(s=>(s.Key,2))).ToArray();
                foreach(var (key,era) in cases)
                {
                    site=catalogue.Sites.First(x=>x.Key==key);
                    var label=$"portal-e{era}-city{key}";
                    bool afterOpening=key==-11 && surveyedWorks;
                    if(afterOpening)
                    {
                        app.SetFieldSaveTestPause(false);
                        await Wait(()=>VillageLink().Open && !VillageLink().Building,"village road completion",60);
                        app.SetFieldSaveTestPause(true);
                        label+="-open";
                    }
                    else if(key==-11)surveyedWorks=true;
                    CityMapLayer.PreviewEra=era;
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    float unit=Mathf.PI*2/app.World.Width/site.Scale;
                    await CentreOn(site.Location,unit*(key==-11?5.2f:7.4f));
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==key && demo.Streets.Paved &&
                        demo.Streets.StreetsOpaque && (era<0 || demo.Streets.Plan.Era==era),"gate survey "+label,80);
                    if(key!=-11)app.SetFieldSaveTestPause(false);
                    await Frames(110);
                    app.SetFieldSaveTestPause(true);
                    var view=demo.Streets;
                    Shot(label+"-town");
                    foreach(var district in view.PortalDistricts())
                    {
                        AuditPortals(district,ref errors);
                        doors+=district.PortalsDrawn;
                        draws+=district.PortalBatches();
                    }
                    errors+=PortalNeighbours(view);
                    if(key==53)continue;
                    if(key==-11)
                    {
                        var link=VillageLink();
                        Check(link.Building!=afterOpening && link.Open==afterOpening,"village road not in expected construction state");
                        CheckVillageSeam(view,afterOpening);
                        await CentreOn(site.Offset(new Vector2(44,-21)),unit*19);
                        await Frames(25);
                        var shot=Shot(label+"-seam",true);
                        Report($"PATHS {label} focus={demo.Streets.Site.Key} branches={demo.Streets.TrunkPaths} " +
                            $"trips={demo.Streets.ThroughTrips} routes={demo.Streets.RoutedPaths}");
                        Check(demo.Streets.Site.Key==key && (demo.Streets.TrunkPaths>0)==afterOpening &&
                            (demo.Streets.ThroughTrips>0)==afterOpening,"village routes do not follow construction state");
                        if(afterOpening)
                        {
                            CheckStreetInk(label,shot);
                            var fork=catalogue.Sites.First(t=>t.Key==28);
                            await CentreOn(fork.Offset(new Vector2(-81.38f,54.28f)),unit*23);
                            await Frames(35);
                            Shot(label+"-fork");
                            await CentreOn(site.Location,unit*.82f);
                            await Wait(()=>!demo.InStreets,"map between village visits",55);
                            await CentreOn(site.Location,unit*5.2f);
                            await Wait(()=>demo.InStreets && demo.Streets.Site.Key==key &&
                                demo.Streets.PortalSeams.Any(j=>j.Other(key)==55),"resurvey on return",60);
                            await Frames(48);
                            CheckVillageSeam(demo.Streets,true);
                            Shot(label+"-returned");
                        }
                        continue;
                    }
                    var bridges=view.Plan.Layout.Bridges.OrderBy(b=>((b.Start+b.End)*.5).Length).ToArray();
                    var ring=view.Rings.FirstOrDefault(r=>r.Rank==0);
                    Check(ring!=null && ring.Portals.Count>0,"no visible gates "+label);
                    var gate=ring.Portals.OrderBy(g=>bridges.Length>0 ?
                        CityGeometry.SegmentDistance(g.Centre,bridges[0].Start,bridges[0].End,out _) : g.Centre.Length).First();
                    var centre=bridges.Length>0 ? (bridges[0].Start+bridges[0].End)*.5 : gate.Centre;
                    Report($"DETAIL {label} bridges={bridges.Length} centre={centre} primary={gate.Centre} opening={gate.Width:F2}");
                    async Task Detail(CityPoint at,float ppm,string suffix)
                    {
                        await CentreOn(site.Offset(new Vector2((float)at.X,(float)at.Y)),unit*ppm);
                        await Frames(22);
                        Report($"LOD {label} {ppm:F1}px/m focus={demo.Streets?.Site?.Key} street={demo.InStreets} " +
                            $"drawn={demo.Streets?.PortalsDrawn} sweep={demo.Streets?.PortalBatches()}");
                        Shot(label+"-"+suffix);
                    }
                    await Detail(centre,14,"banks");
                    await Detail(gate.Centre,29,"jamb");
                    var turn=ring.Spans.Where(s=>s.Gate<0 && s.Bends && s.Length>2 &&
                        ring.Portals.All(g=>CityPoint.Distance(g.Centre,s.Centre)>g.Width*.5+9))
                        .OrderByDescending(s=>CityPoint.Distance(s.StartOffset,s.EndOffset)).FirstOrDefault();
                    if(turn.Length>0)await Detail(turn.Centre,36,"bend");
                    if(key==4)await Detail(new CityPoint(4.79,-22.04),38,"reported");
                    if(key==5 && era==3)
                    {
                        await Detail(new CityPoint(-273,-756),6,"spine");
                        await Detail(new CityPoint(-270,-737),18,"wicket");
                    }
                    await Detail(gate.Centre,2.2f,"transition");
                    await Detail(gate.Centre,.94f,"map");
                }
                Report($"GATE TOTAL errors={errors} visible={doors} bends={draws}");
                Check(errors==0 && doors>0 && draws>0,"an approach or gate seam failed");
            }
            finally {app.SetFieldSaveTestPause(true);CityMapLayer.PreviewEra=5;site=original;}
        }
    }
}
#endif
