#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // Count the real uploaded geometry, including battlements and
        // jambs. The same old campaign is used for both levels of detail.
        static void CheckWallSweep(CityStreetWallPlan ring,int key)
        {
            var spans=ring.Spans;
            int n=spans.Count;
            var scratch=new CityStreetCraft();
            foreach(bool detail in new[]{false,true})
            {
                var clock=System.Diagnostics.Stopwatch.StartNew();
                var sweep=new CityWallSweep(ring.Timber?1:3,CityStreetHouses.Region.East,detail,scratch);
                for(int i=0;i<n;i++)
                {
                    if(spans[i].Gate>=0)continue;
                    sweep.Add(spans,i,spans[(i+n-1)%n].Gate>=0,spans[(i+1)%n].Gate>=0);
                }
                var mesh=sweep.Finish();
                clock.Stop();
                try
                {
                    Check(mesh && mesh.vertexCount>0 && mesh.GetIndexCount(0)>0,"empty swept rampart");
                    Report($"  SWEEP city={key} detail={detail} spans={n} vertices={mesh.vertexCount} triangles={mesh.GetIndexCount(0)/3} buildMs={clock.Elapsed.TotalMilliseconds:F3}");
                }
                finally { if(mesh)UnityEngine.Object.Destroy(mesh); }
            }
        }

        // Use the old campaign; a new opening deliberately places cities
        // farther apart. Check both ends of the chain 2--25--50 as well.
        static async Task CheckTwinWalls()
        {
            // Restore the survey before the campaign creates its live catalogue.
            // A modern province projection separates these four historical pairs
            // by kilometres, leaving the camera between independent settlements.
            bool previous=TownSiteCatalog.HistoricalRailScale;
            TownSiteCatalog.HistoricalRailScale=true;
            // The hidden editor may forward the desktop wheel to the
            // runtime viewport. Only this scripted survey owns the camera.
            var root=app.GetComponentInChildren<UIDocument>().rootVisualElement;
            int blocked=0;
            void IgnoreWheel(WheelEvent e){blocked++;e.StopImmediatePropagation();}
            root.RegisterCallback<WheelEvent>(IgnoreWheel,TrickleDown.TrickleDown);
            try
            {
                await CheckArchivedTwinWalls();
                Report($"COURT wheel isolation ignored={blocked}");
                Check(blocked>0,"fixed courtyard camera was never challenged");
            }
            finally
            {
                root.UnregisterCallback<WheelEvent>(IgnoreWheel,TrickleDown.TrickleDown);
                TownSiteCatalog.HistoricalRailScale=previous;
            }
        }

        static async Task CheckArchivedTwinWalls()
        {
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"));
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=-1;
            int failed=0,joined=0;
            foreach(var pair in new[]{(15,38),(2,25),(25,50),(38,70)})
            {
                var a=site=catalogue.Sites.First(t=>t.Key==pair.Item1);
                var b=catalogue.Sites.First(t=>t.Key==pair.Item2);
                string label=$"twin-{a.Key}-{b.Key}";
                double noon=.5-a.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float unit=Mathf.PI*2/app.World.Width/site.Scale;
                double distance=a.LocalMetres(b.Location).magnitude;
                double reach=2*Math.Sqrt(CityGrowth.TargetArea(0,600)/Math.PI)+65;
                Report($"{label} archived metres/tile={unit:F3} distance={distance:F2}m reach={reach:F2}m");
                Check(a.District==null && b.District==null && a.Scale>0 && b.Scale>0 &&
                    demo.FindSiteForCity(a.Key)?.Scale==a.Scale && demo.FindSiteForCity(b.Key)?.Scale==b.Scale &&
                    distance>=120 && distance<=reach,label+" outside the historical twin survey");
                var mid=a.Offset(a.LocalMetres(b.Location)*.5f);
                await CentreOn(mid,unit*1.48f);
                await Wait(()=>demo.CityMaps.Access(a.Key)!=null && demo.CityMaps.Access(b.Key)!=null,"twin map",85);
                await Frames(55);
                var ma=demo.CityMaps.Access(a.Key);
                var mb=demo.CityMaps.Access(b.Key);
                Report($"{label} map A={string.Join(",",ma.TwinKeys)} B={string.Join(",",mb.TwinKeys)} dist={a.LocalMetres(b.Location).magnitude:F2}");
                Shot(label+"-map");
                await CentreOn(mid,unit*4.1f);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"twin street",85);
                await Frames(120);
                Shot(label+"-street");
                var sheets=demo.Streets.PortalDistricts().ToArray();
                var va=sheets.FirstOrDefault(s=>s.Site.Key==a.Key);
                var vb=sheets.FirstOrDefault(s=>s.Site.Key==b.Key);
                Report($"{label} sheets {string.Join(",",sheets.Select(s=>s.Site.Key))}");
                var ra=va?.Rings.FirstOrDefault(r=>r.Rank==0);
                var rb=vb?.Rings.FirstOrDefault(r=>r.Rank==0);
                Report($"{label} planned A={va?.Plan.City.Site.Twins.Length}, B={vb?.Plan.City.Site.Twins.Length}");
                var x=ra?.Wall.Twins.FirstOrDefault(t=>t.OtherKey==b.Key);
                var y=rb?.Wall.Twins.FirstOrDefault(t=>t.OtherKey==a.Key);
                if(x==null || y==null)
                {
                    Report($"{label} absent A={x==null} B={y==null}");
                    failed++;
                    continue;
                }
                if(!ma.TwinKeys.Contains(b.Key) || !mb.TwinKeys.Contains(a.Key))failed++;
                var at=a.Offset(new Vector2((float)x.Centre.X,(float)x.Centre.Y));
                CityPoint InB(CityPoint p)
                {
                    var q=b.LocalMetres(a.Offset(new Vector2((float)p.X,(float)p.Y)));
                    return new CityPoint(q.x,q.y);
                }
                double gap=CityPoint.Distance(InB(x.Centre),y.Centre);
                double tip=Math.Max(CityPoint.Distance(InB(x.Start),y.End),CityPoint.Distance(InB(x.End),y.Start));
                if(gap>.075 || tip>.075)failed++;
                Report($"{label} joint at {x.Centre}/{y.Centre} length={(x.End-x.Start).Length:F2} gap={gap:F4} corners={tip:F4}");
                foreach(var (sheet,ring,join) in new[]{(va,ra,x),(vb,rb,y)})
                {
                    if(pair.Item1==2 || pair.Item1==15)CheckWallSweep(ring,sheet.Site.Key);
                    var g=sheet.Plan.City.Graph;
                    var p=join.Centre;
                    int node=g.FindNode(p,.060);
                    int doors=ring.Portals.Count(e=>(e.Centre-p).Length<.06);
                    var before=p-join.Across*5;var after=p+join.Across*5;
                    bool open=!ring.Blocks(before,after,0,null);
                    bool shut=ring.Blocks(before,after,15,null);
                    var corners=new[]{join.Start,join.End}.Count(t=>ring.Spans.Any(s=>(s.A-t).Length<.06));
                    double Turn(CityPoint corner,int sign)
                    {
                        int i=ring.Spans.FindIndex(s=>(s.A-corner).Length<.001);
                        if(i<0)return 180;
                        var next=ring.Spans[(i+ring.Spans.Count+sign)%ring.Spans.Count].A;
                        return Math.Acos(Math.Clamp(CityPoint.Dot(join.Across,(corner-next).Normalized),-1,1))*180/Math.PI;
                    }
                    double left=Turn(join.Start,-1),right=Turn(join.End,1);
                    Report($"  TANGENT {sheet.Site.Key}->{join.OtherKey} start={left:F2} end={right:F2} deg");
                    if(left>10 || right>10)failed++;
                    double bend=0;
                    var line=join.Divider;
                    for(int i=1;i+1<line.Length;i++)
                    {
                        var u=(line[i]-line[i-1]).Normalized;
                        var v=(line[i+1]-line[i]).Normalized;
                        bend=Math.Max(bend,Math.Abs(Math.Atan2(CityPoint.Cross(u,v),CityPoint.Dot(u,v)))*180/Math.PI);
                    }
                    Report($"  DIVIDER {sheet.Site.Key}->{join.OtherKey} knots={line.Length} max={bend:F2} deg");
                    if(bend>6)failed++;
                    int conflicts=0;
                    foreach(var lot in sheet.Plan.Layout.Lots)
                    foreach(var house in lot.Buildings)
                    {
                        var f=house.Footprint;
                        foreach(var span in ring.Spans)
                        {
                            if((span.Centre-house.Centre).Length>24 || span.Gate>=0 || !join.OnDivider(span.Centre))continue;
                            for(int i=0;i<f.Length;i++)
                                if(CityGeometry.Intersect(f[i],f[(i+1)%f.Length],span.A,span.B,out _,out _))conflicts++;
                        }
                    }
                    int rural=0,missed=0;
                    bool yard=false;
                    foreach(var neighbour in sheets)
                    {
                        if(!neighbour.Site.Village || !neighbour.Plan.City.Site.UnwalledVillage)continue;
                        CityPoint Local(CityPoint point)
                        {
                            var q=sheet.Site.LocalMetres(neighbour.Site.Offset(new Vector2((float)point.X,(float)point.Y)));
                            return new CityPoint(q.x,q.y);
                        }
                        var graph=neighbour.Plan.City.Graph;
                        if(sheet.Site.Key==2 && neighbour.Site.Key==-5)
                        {
                            int courts=0;
                            double worst=double.NegativeInfinity;
                            foreach(var lot in neighbour.Plan.Layout.Lots)
                            {
                                var court=neighbour.Plan.Layout.Doorstep(lot);
                                if(court?.Lane==null)continue;
                                double gapToRoad=graph.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).Min(e=>
                                    CityGeometry.SegmentDistance(court.End,graph.PA(e),graph.PB(e),out _)-graph.PavedHalfWidth(e.Class));
                                courts++;
                                worst=Math.Max(worst,gapToRoad);
                            }
                            Report($"  COURTS {neighbour.Site.Key} served={courts} largest-gap={worst:F2}m");
                            if(courts<10 || worst>.01)failed++;
                            Report($"  CENSUS {neighbour.Site.Key} residents={neighbour.Site.Population} plan={neighbour.Plan.City.Population}");
                            if(neighbour.Site.Population!=neighbour.Plan.City.Population)failed++;
                        }
                        foreach(var road in graph.Edges)
                        {
                            if(!road.Alive || road.Class>=StreetClass.Expressway)continue;
                            var u=Local(graph.PA(road));var v=Local(graph.PB(road));
                            if(sheet.Site.Key==2 && neighbour.Site.Key==-5 && road.Class==StreetClass.Lane)
                            {
                                // Follow the original bearing through the last
                                // pair of doors. The ungranted part of this lane
                                // is no longer a street after the frontage survey.
                                var laneEnd=new CityPoint(-87,-41);
                                bool first=graph.Degree(road.A)==1;
                                var end=first?u:v;
                                var axis=(end-(first?v:u)).Normalized;
                                double run=CityPoint.Dot(laneEnd-end,axis);
                                if((first || graph.Degree(road.B)==1) && run>=-1 && run<=15 &&
                                   Math.Abs(CityPoint.Cross(laneEnd-end,axis))<1)
                                {
                                    int doorsServed=neighbour.Plan.Layout.Lots.Select(neighbour.Plan.Layout.Doorstep)
                                        .Count(c=>c?.Lane!=null && CityGeometry.SegmentDistance(c.End,graph.PA(road),
                                            graph.PB(road),out _)<=graph.PavedHalfWidth(road.Class)+.01);
                                    yard=doorsServed>=2;
                                    double clear=ring.Spans.Min(s=>CityGeometry.SegmentDistance(end,s.A,s.B,out _));
                                    Report($"  YARD {neighbour.Site.Key} tip={end} doors={doorsServed} clear={clear:F2} metres");
                                    if(clear<5)failed++;
                                }
                            }
                            bool hits=ring.Blocks(u,v,0,null);
                            bool crossing=CityGeometry.Contains(ring.Wall.Outline,u)!=CityGeometry.Contains(ring.Wall.Outline,v);
                            if(!crossing && !hits)continue;
                            bool watches=ring.Blocks(u,v,15,null);
                            rural++;
                            if(hits || !watches)missed++;
                            Report($"  VILLAGE {neighbour.Site.Key} -> {sheet.Site.Key} route {road.Id} {road.Class} {u} to {v} day={!hits} night={watches}");
                        }
                    }
                    if(missed>0 || sheet.Site.Key==2 && !yard)failed++;
                    Report($"  SITE {sheet.Site.Key} node={node} doors={doors} corners={corners} crosses={conflicts} rural={rural} missed={missed} guestEdges={ring.Wall.VillageRoads.Length} day={open} night={shut} gates={sheet.PortalsDrawn} batches={sheet.PortalBatches()}");
                    if(node<0 || doors!=1 || corners!=2 || !open || !shut || conflicts>0)failed++;
                }
                joined++;
                await CentreOn(at,unit*18);
                await Frames(55);
                Shot(label+"-gate");
                Report($"{label} focus={demo.Streets.Site.Key} through A*={demo.Streets.TrunkPaths} completed routes={demo.Streets.ThroughTrips}");
                if(demo.Streets.TrunkPaths==0)failed++;
                if(pair.Item1==15)
                {
                    await CentreOn(a.Offset(new Vector2((float)x.Start.X,(float)x.Start.Y)),unit*27);
                    await Frames(35);
                    Shot(label+"-corner");
                }
                if(pair.Item1==2)
                {
                    foreach(var (point,name) in new[]{(x.Start,"inlet"),(x.End,"bend")})
                    {
                        await CentreOn(a.Offset(new Vector2((float)point.X,(float)point.Y)),unit*24);
                        await Frames(48);
                        Shot(label+"-"+name);
                    }
                }
            }
            Report($"TWIN TOTAL joined={joined} failures={failed}");
            Check(joined==4 && failed==0,"missing twin district, displaced joint or unusable internal road");
            await CheckInnerMarket(catalogue);
        }

        // In this save the enclosing stockade grew around a working village.
        // The nearest arm of the radial town already meets its ring lane.
        static async Task CheckInnerMarket(TownSiteCatalog catalogue)
        {
            site=catalogue.Sites.First(s=>s.Key==25);
            var farm=catalogue.Sites.First(s=>s.Key==-5);
            Check(farm.Village && farm.District==null && farm.Scale>0 &&
                demo.FindSiteForRural(5)?.Scale==farm.Scale,"lost the original enclosed village");
            var unit=Mathf.PI*2/app.World.Width/site.Scale;
            var mid=site.Offset(site.LocalMetres(farm.Location)*.47f);
            TownRoadNetwork.Link Find()=>demo.Roads.Links.SingleOrDefault(l=>
                l.A.Key==25 && l.B.Key==-5 || l.A.Key==-5 && l.B.Key==25);
            await CentreOn(mid,unit*5.1f);
            await Wait(()=>demo.InStreets && demo.Streets.PortalDistricts().Count(t=>t.Site.Key is 25 or -5)==2 &&
                Find()?.Road?.IsPrinted==true,"walled village",80);
            await Frames(85);
            var link=Find();
            var left=link.A.Key==25?link.AccessA:link.AccessB;
            var outline=left.TwinPerimeter;
            bool inside=CityGeometry.Contains(outline,PortalLocal(site,farm.Location));
            var road=link.Road;
            for(int i=0;i<road.SurveyRows;i++)
            {
                var row=road.StripAt(i);
                if(!CityGeometry.Contains(outline,PortalLocal(site,row.left)) ||
                    !CityGeometry.Contains(outline,PortalLocal(site,row.right)))inside=false;
            }
            Report($"COURT planned={road.FarmMouth!=null} inside={inside} open={link.Open} villages={link.A.Key}/{link.B.Key} length={road.TotalLength/site.Scale:F2} ends={PortalLocal(site,road.At(0))}/{PortalLocal(site,road.At(1))}");
            Shot("inner-market-before");
            Check(inside && road.FarmMouth!=null && !link.Open && link.Building && road.StreetJoin==null,
                "a village inside the compound should use its unfinished local lane, not the outer gate");
            Check(Mathf.Abs(nav.PixelsPerTile-unit*5.1f)<.25f,"courtyard camera left the market before work");
            await CentreOn(road.At(.50f),unit*13);
            // Challenge the fixed camera while the workmen are standing
            // on the lane. A stray scroll would otherwise change the list
            // of visible courtyards before the joint is measured.
            var viewport=app.GetComponentInChildren<UIDocument>().rootVisualElement.Q("viewport");
            var nudge=new Event {type=EventType.ScrollWheel,mousePosition=viewport.worldBound.center,delta=new Vector2(0,-3)};
            using(var scroll=WheelEvent.GetPooled(nudge))
            {
                scroll.target=viewport;
                viewport.SendEvent(scroll);
            }
            await Frames(12);
            Report($"COURT challenged {nav.PixelsPerTile/unit:F4} px/m requested=13");
            Check(Mathf.Abs(nav.PixelsPerTile-unit*13)<.25f,"market camera accepted a desktop wheel");
            app.SetFieldSaveTestPause(false);
            await Wait(()=>Find()?.Road?.BuiltProgress>.38,"enclosed village crew",70);
            app.SetFieldSaveTestPause(true);
            await Frames(32);
            link=Find();
            int workers=link.Workers?.Count(w=>w && w.gameObject.activeInHierarchy)??0;
            Report($"COURT crew={workers} work={link.WorkFraction:F3} walk={link.Road.StreetJoin!=null}");
            Shot("inner-market-work");
            Check(workers>0 && link.Building && !link.Open && link.Road.StreetJoin==null,
                "the market lane opened before its crew finished");
            app.SetFieldSaveTestPause(false);
            await Wait(()=>Find()?.Open==true && !Find().Building,"enclosed village connected",75);
            app.SetFieldSaveTestPause(true);
            await Frames(86);
            link=Find();
            Check(Mathf.Abs(nav.PixelsPerTile-unit*13)<.25f && demo.InStreets &&
                demo.Streets.PortalDistricts().Count(t=>t.Site?.Key is 25 or -5)==2,
                "lost the market or its enclosing city before checking the completed lane");
            int conflicts=PortalNeighbours(demo.Streets);
            var seam=link.Road.StreetJoin;
            var peers=demo.Streets.PortalDistricts().Where(t=>t.Site.Key is 25 or -5).ToArray();
            int joined=peers.Count(v=>v.PortalSeams.Contains(seam));
            Report($"COURT complete joined={joined} vehicles={link.DriveA?.Length}/{link.DriveB?.Length} through={demo.Streets.TrunkPaths} trips={demo.Streets.ThroughTrips} conflicts={conflicts}");
            Shot("inner-market-open");
            Check(joined==2 && seam?.Passable==true && conflicts==0 &&
                link.DriveA?.Length>0 && link.DriveB?.Length>0 && demo.Streets.TrunkPaths>0 && demo.Streets.ThroughTrips>0,
                "enclosed farm has no continuous local walking and freight approach");
            await CentreOn(mid,unit*4.1f);
            await Frames(70);
            Shot("inner-market-district");
        }
    }
}
#endif
