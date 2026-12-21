#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class TownSettlement
    {
        // Seed the late-era atlas fixture with delivered works. Unlocking
        // research alone must no longer grant any roads, houses or stations.
        // This controlled calendar advances only the public works ledger,
        // leaving the player's first district order for the UI test below.
        internal double ConstructAtlasBaseline()
        {
            RegisterSurvey();
            double daylight=-1;
            return UpgradeShift(0,720,1,ref daylight,0);
        }
    }

    internal sealed partial class CityMapLayer
    {
        internal string DescribeAtlas(TownSite focus,CityViewResult window)
        {
            if(!entries.TryGetValue(focus.Key,out var e))return "out of range";
            string Plan(CityViewResult plan)
            {
                if(plan?.City==null)return "far";
                var s=plan.City.Site;
                return $"{plan.Name} seed={s.Seed:X} era={plan.Era} pop={plan.Population} graph={plan.City.Graph.Encode().Length} stop={plan.City.Station} axis={s.Form} trunks={string.Join(",",s.Trunks.Select(path=>path.Length))} approaches={string.Join(",",s.PassengerCorridors??Array.Empty<CityPoint>())}";
            }
            return $"catalog={e.Site.Name} same-site={focus==e.Site} live={e.LiveEra}/{e.Era}/{e.ShownEra} history={string.Join(",",e.History)} WORKS {e.ShownWorks} saved={e.KeptWorks} WORLD {Plan(e.Kept)} WINDOW {Plan(window)}";
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // In a foreshortened atlas view a new avenue can appear to run
        // through the houses along an older road. Measure the two surveyed
        // centrelines against the actual roof polygons, including the space
        // occupied by the ink and the full pavement in the street scene.
        static void SurveyAtlasEaves(int key,CityViewResult plan,List<string> findings)
        {
            var g=plan.City.Graph;
            var roofs=new CityParcelIndex();
            int count=0;
            foreach(var b in plan.Layout.Lots.SelectMany(l=>l.Buildings).Concat(plan.Layout.Facilities))
            {
                if(b.Footprint==null || b.Footprint.Length<3 || b.Kind==CityBuildingKind.FishingBoat)continue;
                roofs.Add(b.Footprint);count++;
            }
            foreach(var group in g.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail)
                .GroupBy(e=>(e.Era,major:e.Class>=StreetClass.Arterial)))
            {
                int edges=0,ink=0,paved=0,nearest=-1;
                double clear=50;
                foreach(var e in group)
                {
                    edges++;
                    var a=g.PA(e);var b=g.PB(e);
                    double half=g.PavedHalfWidth(e.Class);
                    if(roofs.Blocked(a,b,CityStreetInk.Radius(e.Class,g.RoadHalfWidth(e.Class))))ink++;
                    if(roofs.Blocked(a,b,half))
                    {
                        if(++paved<=3)findings.Add($"street overlaps roof #{key} E{e.Era} {e.Class} {e.Id} {a} to {b}");
                    }
                    if(!roofs.Blocked(a,b,clear))continue;
                    nearest=e.Id;
                    double lo=0;
                    for(int i=0;i<17;i++)
                    {
                        double mid=(lo+clear)*.5;
                        if(roofs.Blocked(a,b,mid))clear=mid;else lo=mid;
                    }
                }
                Report($"STREET EAVES #{key} E{group.Key.Era} major={group.Key.major} edges={edges} roofs={count} "+
                    $"ink={ink} paving={paved} nearest={nearest} centre-distance={(nearest<0?">=":"")}{clear:F3}m");
            }
        }

        // Compare the live, cropped neighbouring sheet with the saved
        // centreline. Its unbuilt remainder is neither a field driveway
        // nor a destination for an arriving market cart.
        static void SurveyFarmApproach(TownSite source,CityViewResult plan)
        {
            var g=plan.City.Graph;
            var original=g.Encode();
            var access=demo.CityMaps.Access(source.Key);
            Check(access!=null,$"village {source.Key} missing its published roads");
            var sheet=new CityAtlasRegion(source.Key);
            access.ProjectInto(sheet,source,source);
            demo.Roads.ExportRoads(source,sheet,true);
            var opened=access.ActiveOutlets(sheet.OpenEnds,null);
            bool Open(CityPoint tip)=>opened!=null && opened.Contains(tip);
            double main=0,field=0,reserved=0;
            int count=0;
            foreach(var edge in g.Edges)
            {
                if(!edge.Alive || edge.Class!=StreetClass.Trunk || edge.Bridge)continue;
                var a=g.PA(edge);var b=g.PB(edge);
                if(!plan.Layout.PrintedOutlet(edge.Id,a,b,out var run) || Open(run.Tip))
                {main+=(b-a).Length;continue;}
                double d=(run.Door-run.Start).Length,f=(run.Field-run.Door).Length,s=(run.End-run.Field).Length;
                Check(Math.Abs(d+f+s-(b-a).Length)<1e-5,"market street lost its heading");
                main+=d;field+=f;reserved+=s;
            }
            CityPoint Project(CityPoint p)
            {
                var point=source.LocalMetres(source.Offset(new Vector2((float)p.X,(float)p.Y)));
                return new CityPoint(point.x,point.y);
            }
            foreach(var segment in sheet.Streets)
            {
                if(segment.Intercity || segment.Farm==CityAtlasRegion.FarmRoad.None)continue;
                bool Matches(StreetEdge e)
                {
                    if(!e.Alive || e.Bridge || e.Class!=StreetClass.Trunk ||
                        !plan.Layout.PrintedOutlet(e.Id,g.PA(e),g.PB(e),out var run))return false;
                    bool farm=segment.Farm==CityAtlasRegion.FarmRoad.Service;
                    var a=Project(farm?run.Door:run.Field);var b=Project(farm?run.Field:run.End);
                    return CityGeometry.SegmentDistance(segment.A,a,b,out _)<=.12 &&
                        CityGeometry.SegmentDistance(segment.B,a,b,out _)<=.12;
                }
                Check(g.Edges.Any(Matches),$"#{source.Key} projected farm road left its street at {segment.A}");
                count++;
            }
            Check(original.SequenceEqual(g.Encode()),"map projection changed a village street");
            Report($"MARKET #{source.Key} E{plan.Era} full={main:F1}m field={field:F1}m surveyed={reserved:F1}m "+
                $"projected={count} active={opened?.Length??0}");
            if(plan.Era>=4)SurveyMarketFork(source,plan.Era);
        }

        // Compare the routes actually used by the carts, independently of
        // their tile lists or how the two surfaces are drawn on the map.
        static void SurveyMarketFork(TownSite village,int era)
        {
            foreach(var main in demo.Roads.Links)
            {
                if(main.Construction==null || !main.Open ||
                   main.A.Key!=village.Key && main.B.Key!=village.Key)continue;
                var hub=main.A.Village?main.B:main.A;
                if(hub.Village || hub.Scale<=0)continue;
                bool first=main.A.Village;
                var access=first?main.AccessA:main.AccessB;
                double length=main.Road.TotalLength/village.Scale;
                if(access!=null && length>120 && access.VillageLaneEnd(village,main.Road.At(first?0:1),out var lane))
                {
                    var q=village.LocalMetres(main.Road.At((float)(first?4/length:1-4/length)));
                    var direction=(new CityPoint(q.x,q.y)-lane.Point).Normalized;
                    double turn=Math.Acos(Math.Clamp(CityPoint.Dot(lane.Out,direction),-1,1))*180/Math.PI;
                    double half=main.Road.TrafficRadius/village.Scale;
                    Report($"MARKET MOUTH #{village.Key} E{era} lane={lane.Point} turn={turn:F2}deg "+
                        $"approach={half:F2}m lane-half={access.HalfWidth(lane.Kind):F2}m");
                    Check(half>0 && half<=access.HalfWidth(lane.Kind)+.01 && turn<10,
                        $"hard or oversized market lane arrival #{village.Key} E{era}");
                }
                foreach(var route in demo.Roads.Links)
                {
                    if(route.Construction==null || !route.Open ||
                       route.Construction.Tiles.Length<=main.Construction.Tiles.Length ||
                       route.A.Key!=hub.Key && route.B.Key!=hub.Key)continue;
                    var peer=route.A.Key==hub.Key?route.B:route.A;
                    if(!peer.Village || peer.City!=village.City)continue;
                    double end=Math.Min(main.Road.TotalLength,route.Road.TotalLength)/hub.Scale;
                    double Gap(double metres)
                    {
                        Orbis.Planet.PlanetLocation Point(TownRoadNetwork.Link link)
                        {
                            float t=(float)(metres*hub.Scale/link.Road.TotalLength);
                            return link.Road.At(link.A.Key==hub.Key?t:1-t);
                        }
                        return TownRoadNetwork.Separation(Point(main),Point(route))/hub.Scale;
                    }
                    if(Gap(0)>.08)continue;
                    double shared=0,near=0,apart=0;
                    for(double m=.5;m<=end;m+=.5)
                    {
                        double distance=Gap(m);
                        if(shared==0 && distance>.1)shared=m;
                        if(near==0 && distance>2)near=m;
                        if(distance>50){apart=m;break;}
                    }
                    if(shared<128 || apart==0)continue;
                    Report($"MARKET TURN #{hub.Key} to {village.Key}/{peer.Key} E{era} shared={shared:F1}m "+
                        $"2-50m={apart-near:F1}m paid={main.Road.BuiltProgress:F3}/{route.Road.BuiltProgress:F3}");
                    Check(apart-near<120 && main.Road.BuiltProgress>=.99999f && route.Road.BuiltProgress>=.99999f &&
                        main.Road.HasContinuousGround() && route.Road.HasContinuousGround(),
                        $"long parallel market approaches or a missing paid section #{hub.Key} E{era}");
                }
            }
        }

        // Keep the projected street survey beside the connecting chart. A
        // short white stroke can be a disconnected street, a connected road
        // whose linking lane was hidden at this zoom, or part of a symbol.
        static void SurveyAtlasStreets(CityPanoramaWindow win,VisualElement canvas,IEnumerable<int> sites)
        {
            using var file=new StreamWriter(Path.Combine(Folder,"atlas-streets.tsv"));
            file.WriteLine("town\tedge\tclass\tera\tpart\tdisplayedPart\treserved\tax\tay\tbx\tby\tmetres");
            var root=canvas.panel.visualTree.worldBound;
            var viewport=win.WindowView;
            CityPoint Pixel(CityPoint p)
            {
                var pos=viewport.Pixel(p);
                var w=canvas.LocalToWorld(new Vector2((float)pos.X,(float)pos.Y));
                return new CityPoint((w.x-root.x)*Screen.width/root.width,(w.y-root.y)*Screen.height/root.height);
            }
            void Line(int key,int id,string name,int age,int part,int shown,bool proposed,CityPoint a,CityPoint b)
            {
                var pa=Pixel(a);var pb=Pixel(b);
                file.WriteLine(FormattableString.Invariant($"{key}\t{id}\t{name}\t{age}\t{part}\t{shown}\t{proposed}\t{pa.X:F2}\t{pa.Y:F2}\t{pb.X:F2}\t{pb.Y:F2}\t{(a-b).Length:F2}"));
            }
            var region=demo.Roads.CaptureChart(site,true)?.Project();
            if(region!=null)
            {
                foreach(var rail in region.Rails)
                    for(int k=1;k<rail.Points.Length;k++)
                        Line(-1,k,rail.Tunnel?"Tunnel":"Rail",-1,-1,-1,false,rail.Points[k-1],rail.Points[k]);
                foreach(var road in region.Streets)
                    if(road.Intercity)Line(-1,-1,"Highway",-1,-1,-1,false,road.A,road.B);
            }
            foreach(var label in win.Sheet.Labels)
                Line(label.StationKey,-1,"Sign."+label.Role,-1,-1,-1,false,label.Point,label.Point);
            foreach(int key in sites)
            {
                var owner=demo.FindSiteForCity(key);
                var plan=key==site.Key?win.Shown:demo.CityMaps.StreetPlan(key);
                if(plan==null)
                {
                    var local=new CityAtlasRegion();
                    demo.CityMaps.Access(key)?.ProjectInto(local,site,owner);
                    for(int i=0;i<local.Streets.Count;i++)
                    {
                        var road=local.Streets[i];
                        Line(key,i,road.Kind.ToString(),-1,-1,-1,local.OutletTips.ContainsKey(i),road.A,road.B);
                    }
                    Report($"ATLAS STREETS #{key} far-only streets={local.Streets.Count}");
                    continue;
                }
                var g=plan.City.Graph;
                var bytes=g.Encode();
                File.WriteAllBytes(Path.Combine(Folder,$"atlas-graph-{key}.bin"),bytes);
                CityPoint Project(CityPoint p)
                {
                    if(key==site.Key)return p;
                    var v=site.LocalMetres(owner.Offset(new Vector2((float)p.X,(float)p.Y)));
                    return new CityPoint(v.x,v.y);
                }
                var pending=new HashSet<int>();
                var connectors=CityStreetInk.ConnectingLanes(g);
                var open=new HashSet<CityPoint>();
                foreach(var e in g.Edges)
                {
                    if(!e.Alive || !plan.Layout.SurveyedOutlet(e.Id,out var tip))continue;
                    if(region!=null && region.OpenEnds.Any(point=>(point-Project(tip)).Length<=2 ||
                        CityGeometry.SegmentDistance(point,Project(g.PA(e)),Project(g.PB(e)),out _)<=2))open.Add(tip);
                }
                foreach(var e in g.Edges)
                    if(e.Alive && plan.Layout.SurveyedOutlet(e.Id,out var tip) && !open.Contains(tip))pending.Add(e.Id);
                int[] Components(bool visible,out int count,out int outside)
                {
                    var parts=new List<List<int>>();
                    var visited=new HashSet<int>();
                    var queue=new Queue<int>();
                    foreach(var n in g.Nodes)
                    {
                        if(!visited.Add(n.Id))continue;
                        var component=new List<int>();
                        queue.Enqueue(n.Id);
                        while(queue.Count>0)
                        {
                            int id=queue.Dequeue();
                            foreach(int edge in g.Nodes[id].Edges)
                            {
                                var e=g.Edges[edge];
                                if(!e.Alive || e.Class==StreetClass.Rail || visible &&
                                   (pending.Contains(edge) && viewport.Scale<.16 ||
                                    e.Class==StreetClass.Lane && viewport.Scale<(key==site.Key?.125:.16) &&
                                    connectors?.Contains(e.Id)!=true))continue;
                                if(e.A==id)component.Add(edge);
                                int other=e.A==id?e.B:e.A;
                                if(visited.Add(other))queue.Enqueue(other);
                            }
                        }
                        if(component.Count>0)parts.Add(component);
                    }
                    var labels=new int[g.Edges.Count];
                    parts.Sort((a,b)=>b.Count.CompareTo(a.Count));
                    count=parts.Count;outside=0;
                    for(int i=0;i<parts.Count;i++)
                    {
                        foreach(int id in parts[i])labels[id]=i+1;
                        if(i!=0)outside+=parts[i].Count;
                    }
                    return labels;
                }
                var all=Components(false,out int count,out int loose);
                var display=Components(true,out int shown,out int hidden);
                foreach(var e in g.Edges)
                    if(e.Alive)Line(key,e.Id,e.Class.ToString(),e.Era,all[e.Id],display[e.Id],pending.Contains(e.Id),
                        Project(g.PA(e)),Project(g.PB(e)));
                Report($"ATLAS STREETS #{key} graph={bytes.Length} components={count} outside={loose} visible={shown} outside-visible={hidden} pending={pending.Count} paid={open.Count} twins={plan.City.Site.Twins.Length}");
                Check(bytes.SequenceEqual(g.Encode()),"atlas street trace changed the published plan");
                Check(count==1 && loose==0,$"#{key} has {loose} streets outside the main road network");
                Check(shown==1 && hidden==0,$"#{key} lost a street connection at scale {viewport.Scale:F4}, {hidden} roads isolated");
            }
        }

        // Replay the wheel at both input boundaries. Calling ZoomCity
        // directly misses events consumed by the Editor's Game dock.
        static async Task CheckPanoramaWheel()
        {
            app.SetFieldSaveTestPause(true);
            var archive=new TownSiteCatalog(demo.Empire);archive.Refresh();
            site=demo.FindSiteForCity(15);
            var town=demo.DevelopmentAt(site.Key);
            var ui=app.GetComponentInChildren<UIDocument>();
            var panel=ui.panelSettings;
            var previous=panel.targetTexture;
            bool clear=panel.clearColor;var colour=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            try
            {
                await CentreOn(site.Location,68);await Frames(24);
                app.OpenCityPanorama(site,town,archive.Sites);
                var win=app.CityPanorama;
                await Wait(()=>win.Showing(0),"tribal city overview",120);
                var root=win.Root;
                var handle=root.Q("city-canvas");
                await Frames(6);
                Press(root.Q("city-mode-1"));
                Press(root.Q("city-theme-3"));
                await Wait(()=>win.MapReady,"land value atlas",90);
                var game=EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
                game.Focus();await Frames(8);
                var bounds=game.GetType().GetProperty("targetInParent",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic);
                var anchor=handle.contentRect.size*.5f+new Vector2(68,-44);
                var start=win.WindowView;
                var picked=start.Ground(anchor.x,anchor.y);
                var ppt=nav.PixelsPerTile;
                int dockCount=0,uiCount=0;
                double drift=0;
                Report($"WINDOW #{site.Key} {site.Name} {win.Facts} scale={start.Scale:F6} theme={win.Theme} game={bounds?.GetValue(game)}");
                async Task Save(string name)
                {
                    await Wait(()=>!win.PlanVisible || win.MapReady,name,90);
                    panel.targetTexture=target;panel.clearColor=true;panel.colorClearValue=Color.clear;
                    await Frames(5);
                    FlatPlayViewCapture.SavePng(Path.Combine(Folder,name+".png"),cam,target);
                    panel.targetTexture=previous;panel.clearColor=clear;panel.colorClearValue=colour;
                    await Frames(4);
                }
                void Dock(Vector2 point,float amount)
                {
                    var screen=handle.panel.visualTree.worldBound;
                    var position=Rect.NormalizedToPoint((Rect)bounds.GetValue(game),Rect.PointToNormalized(screen,point));
                    game.SendEvent(new Event{type=EventType.ScrollWheel,mousePosition=position,delta=new Vector2(0,amount)});
                }
                void Wheel(float amount,bool editor=true)
                {
                    var point=handle.LocalToWorld(handle.contentRect.min+anchor);
                    var hit=handle.panel.Pick(point);
                    Check(hit==handle || hit!=null && handle.Contains(hit),"wheel did not reach city canvas");
                    if(editor){Dock(point,amount);dockCount++;return;}
                    using var wheel=WheelEvent.GetPooled(new Event{type=EventType.ScrollWheel,mousePosition=point,delta=new Vector2(0,amount)});
                    wheel.target=hit;hit.SendEvent(wheel);uiCount++;
                }
                void Stable(string where)
                {
                    var view=win.WindowView;
                    double delta=(view.Ground(anchor.x,anchor.y)-picked).Length*view.Scale;
                    drift=Math.Max(drift,delta);
                    Check(delta<.08,where+" lost its cursor "+delta);
                }
                await Save("wheel-start");
                foreach(bool editor in new[]{true,false})
                {
                    foreach(float d in new[]{-3f,-1f,-.1f,3f,1f,.1f})
                    {
                        var scale=win.WindowView.Scale;
                        Wheel(d,editor);await Frames(3);
                        double ratio=win.WindowView.Scale/scale;
                        Check(d<0 ? ratio>1.03 && ratio<1.15 : ratio<.97 && ratio>.86,
                            $"missing or doubled wheel {editor}/{d}: {ratio:F6}");
                        Stable("single step");
                    }
                    await Wait(()=>win.MapReady,"wheel settled",70);
                    Check(Math.Abs(win.WindowView.Scale-start.Scale)<1e-6,"wheel round trip changed scale");
                    Report($"INPUT {(editor?"game dock":"runtime canvas")} in/out 0.1, 1, 3 complete. anchor={drift:F6}px");
                }
                for(int i=0;i<8;i++){Wheel(-3);Stable("zoom in");await Frames(1);}
                await Save("wheel-near");
                double near=win.WindowView.Scale;
                for(int i=0;i<8;i++){Wheel(3);Stable("zoom out");await Frames(1);}
                await Save("wheel-return");
                for(int i=0;i<20;i++)Wheel(-3);
                var limit=win.WindowView;
                Wheel(-3);Wheel(-3);
                Check(Math.Abs(limit.Scale-9)<1e-6 && (limit.Centre-win.WindowView.Centre).Length<1e-6,
                    "upper zoom limit panned the map");
                Stable("at maximum");
                for(int i=0;i<95;i++)Wheel(3);
                var far=win.WindowView;
                Wheel(3);Wheel(3);
                Check(far.Scale<start.Scale && (far.Centre-win.WindowView.Centre).Length<1e-6,
                    "lower zoom limit panned the map");
                Press(root.Q("city-overview"));
                await Wait(()=>win.MapReady,"whole city",75);
                Press(root.Q("city-zoom-in"));await Frames(2);
                Check(win.WindowView.Scale>start.Scale,"zoom in button");
                Press(root.Q("city-zoom-out"));await Frames(2);
                Check(Math.Abs(win.WindowView.Scale-start.Scale)<.00001,"zoom out button");
                var before=win.WindowView;
                Dock(root.Q("city-mode-1").worldBound.center,-3);await Frames(2);
                Check(win.WindowView.Scale==before.Scale,"toolbar zoomed the city");
                var parcel=root.Q("city-parcel");
                foreach(var lot in win.Shown.Assessment.Parcels)
                {
                    var uv=win.WindowView.Pixel(lot.Centre);
                    win.InspectAt(new Vector2((float)uv.X,(float)uv.Y));
                    if(parcel.style.display.value==DisplayStyle.Flex)break;
                }
                await Frames(4);
                Check(parcel.resolvedStyle.display==DisplayStyle.Flex,"missing parcel card");
                Dock(parcel.worldBound.center,-3);await Frames(3);
                Check(win.WindowView.Scale==before.Scale,"zoomed behind the inspector");
                win.CloseInspector();
                // Closing and re-expanding the actual pill must not lose a
                // scroll event or add another callback to the Game dock.
                for(int cycle=0;cycle<2;cycle++)
                {
                    Press(root.Q(className:"ec-win-min"));await Frames(5);
                    Check(win.IsCollapsed && win.Floating.Pill.panel!=null,"city did not collapse");
                    Press(win.Floating.Pill);game.Focus();await Frames(8);
                    Check(!win.IsCollapsed && Math.Abs(win.WindowView.Scale-before.Scale)<.00001,
                        "restoring the city changed its zoom");
                    Wheel(-3);await Frames(3);
                    Check(Math.Abs(win.WindowView.Scale-before.Scale/.88)<.00001,"restored map lost or doubled wheel");
                    Stable("restored map");
                    Wheel(3);await Frames(3);
                    Check(Math.Abs(win.WindowView.Scale-before.Scale)<.00001,"restored map lost zoom out");
                }
                Report("DOCK city minimised, restored and scrolled twice");
                Press(root.Q("city-mode-2"));await Frames(9);
                float stage=win.Stage.Distance;
                Wheel(-3);await Frames(3);
                Check(win.Stage.Distance<stage,"3D wheel did not move");
                Wheel(3);await Frames(4);
                Check(Math.Abs(win.Stage.Distance-stage)<.001,"3D wheel drift");
                Press(root.Q("city-mode-0"));
                for(int i=0;i<15;i++)Wheel(3);
                await Wait(()=>win.PlanVisible && win.MapReady,"automatic overhead plan",60);
                for(int i=0;i<35;i++)Wheel(-3);
                await Frames(6);
                Check(!win.PlanVisible && win.Stage.Distance<stage,"automatic street zoom blocked");
                Check(Math.Abs(nav.PixelsPerTile-ppt)<.01,"wheel also zoomed the planet");
                Report($"WHEEL game={dockCount} runtime={uiCount} scale={start.Scale:F6}->{near:F6}->{before.Scale:F6} " +
                    $"maxDrift={drift:F6}px limits={far.Scale:F6}..{limit.Scale:F2} underlying={ppt:F4}->{nav.PixelsPerTile:F4} 3D={stage:F2} auto=both");
                Press(root.Q(className:"ec-win-close"));await Frames(5);
                Check(app.CityPanorama==null,"closed city kept its window");
            }
            finally
            {
                panel.targetTexture=previous;panel.clearColor=clear;panel.colorClearValue=colour;
                target.Release();UnityEngine.Object.Destroy(target);
            }
        }

        static async Task CheckPanoramaAtlas()
        {
            bool island=Mode=="AtlasRail",film=Mode=="AtlasScript",renew=Mode=="AtlasRenew";
            if(island)await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_DELTA_SLOT"),false);
            app.SetFieldSaveTestPause(true);
            var archive=new TownSiteCatalog(demo.Empire);archive.Refresh();
            site=island?demo.FindSiteForCity(53):archive.Sites
                .Where(s=>!s.Village && s.City?.Alive==true && s.Scale>0 && s.City.PioneerMotherRealmId<0)
                .OrderByDescending(s=>s.Population).Select(s=>demo.FindSiteForCity(s.Key)).First(s=>s!=null);
            var town=demo.DevelopmentAt(site.Key);
            double baseline=site.City.Population;
            if(renew)
            {
                // Accelerate the census in an isolated player. Use the real
                // urban terrain, roads and funding ledger, not a showcase plan.
                site.City.Population=186000;
            }
            EC.TechnologySystem.ForceResearchAll(EC.TechnologySystem.GetCultureOf(site.City));
            int era=CityViewBuilder.StreetEra(site,town);
            Check(era==5,"technology did not advance");
            var depot=FlatHarvestResources.Of(app.World).CityStock(site.City.Id);
            FlatHarvestResources.StoreCargo(app.World,site.City.Realm.Id,site.City.Id,
                new TownCargo{Wood=256,Stone=128});
            int supplied=depot.Wood;
            double paid=town.ConstructAtlasBaseline();
            Report($"BASELINE age={town.UpgradeSchedule?.Built.Era} ledgerSeconds={paid:F2} timber={supplied}->{depot.Wood}");
            Check(paid>0 && town.UpgradeSchedule?.Built.Era==5 && !town.UpgradeSchedule.Pending && depot.Wood<supplied,
                "modern street survey not paid for");
            if(island)CityMapLayer.PreviewEra=5;
            var ui=app.GetComponentInChildren<UIDocument>();
            var panel=ui.panelSettings;
            var previous=panel.targetTexture;
            bool clear=panel.clearColor;var colour=panel.colorClearValue;
            var target=new RenderTexture(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            void Save(string name)=>FlatPlayViewCapture.SavePng(Path.Combine(Folder,name+".png"),cam,target);
            try
            {
                panel.targetTexture=target;panel.clearColor=true;panel.colorClearValue=Color.clear;
                await CentreOn(site.Location,island?84:68);
                await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"regional timetables",100);
                if(island)
                {
                    await Wait(()=>demo.CityMaps?.Access(site.Key)?.Railway!=null,"real station",140);
                    await Wait(()=>demo.Roads.CityApproaches(site).Length!=0,"published lines",80);
                }
                await Frames(24);
                var stamp=EditorApplication.timeSinceStartup;
                app.OpenCityPanorama(site,town,archive.Sites);
                var win=app.CityPanorama;
                await Wait(()=>win.Showing(5),"open city window",140);
                var root=win.Root;
                await Frames(8);
                Report($"WINDOW {site.Name} #{site.Key} live={site.Population} {win.Facts} elapsed={EditorApplication.timeSinceStartup-stamp:F2}s");
                Save("atlas-opening");
                var handle=root.Q("city-canvas");
                var centre=handle.contentRect.center;
                Check(win.Shown.Assessment!=null && win.Shown.Era==5 && win.Shown.City.Era==5,
                    "unassessed or premature modern chart");
                var real=win.Shown.City;
                Report(demo.CityMaps?.DescribeAtlas(site,win.Shown)??"NO ATLAS");
                byte[] original=real.Graph.Encode();
                var before=town.CaptureWork();
                var population=site.City.Population;
                if(film)
                {
                    var picker=root.Q<DropdownField>("city-timeline");
                    // Interrupt a pending request twice. Shared-era chapters
                    // must not resurrect a discarded earlier model.
                    picker.index=3;
                    win.SelectStory(MetropolitanStyle.Manhattan,7);
                    win.SelectStory(MetropolitanStyle.Imperial,4);
                    await Wait(()=>win.Chapter==4,"queued script",120);
                    Check(win.Shown.City.Site.Style==MetropolitanStyle.Imperial,"late script overrode selection");
                    Press(root.Q("city-mode-2"));
                    picker.index=2;
                    await Wait(()=>win.Chapter==1,"chapter one",120);
                    await Frames(3);
                    Press(root.Q("city-play"));
                    Check(win.Playing,"play toggle had no effect");
                    for(int index=1;index<=8;index++)
                    {
                        await Wait(()=>win.Chapter==index,"playback "+index,145);
                        Check(win.Shown.Era==CityChronicle.EraFor(index) && !win.CanEdit &&
                            win.Shown.City.Site.Style==MetropolitanStyle.Boulevards,"wrong chapter or live controls");
                        if(index==2)
                        {
                            Press(root.Q("city-play"));await Frames(4);
                            Check(!win.Playing && win.Chapter==2,"pause moved the playhead");Press(root.Q("city-play"));
                        }
                        var stage=win.Stage;
                        if(stage.UnderConstruction)
                        {
                            await Wait(()=>stage.ConstructionProgress>.4f,"construction",55);
                            if(index>=6)Save("atlas-building-"+index);
                        }
                        await Wait(()=>!stage.UnderConstruction,"handover",55);
                        await Frames(3);
                        Save("atlas-stage-"+index);
                        Report($"CHAPTER {index} {CityChronicle.StageName(index)} {win.Shown.Population} buildings={stage.BuildingCount} preserved={stage.PreservedBuildings} works={stage.ConstructionSites} historic={stage.HeritageCount} metro={stage.MetroCount} landmarks={stage.LandmarkCount}");
                    }
                    await Wait(()=>!win.Playing,"end of film",20);
                    Press(root.Q("city-mode-1"));
                    await Wait(()=>win.MapReady,"last city chart",140);
                    await Frames(5);Save("atlas-last");
                    Check(!win.ApplyOrder(),"fictional chapter edited the campaign");
                    picker.index=0;
                    await Wait(()=>win.Showing(5) && win.IsCurrent,"live town restored",125);
                    Check(population==site.City.Population && original.SequenceEqual(win.Shown.City.Graph.Encode()) &&
                        before.SequenceEqual(town.CaptureWork()),"scenario changed original city or labour tape");
                    Report("SCRIPT restored census, road bytes and complete work ledger. Pause, replay and collisions OK");
                    return;
                }
                Press(root.Q("city-mode-1"));
                await Wait(()=>win.MapReady,"open plan",120);
                await Frames(5);Save("atlas-streets");
                if(island)
                {
                    var served=demo.CityMaps.Access(site.Key).Railway.Stop;
                    var marker=win.Shown.City.Station;
                    Report($"STATION world={served} panorama={marker} tracks={win.RailPaths} labels={win.Sheet.Labels.Count}");
                    Check(marker.HasValue && CityPoint.Distance(marker.Value,served)<.02 && win.RailPaths>0,"window changed the regional platform");
                    var published=demo.CityMaps.StreetPlan(site.Key);
                    if(published!=null)
                    {
                        Check(original.SequenceEqual(published.City.Graph.Encode()),"the live chart changed the town street graph");
                        Report($"Shared regional graph {original.Length} bytes, station offset={(served-marker.Value).Length:F6}m");
                    }
                    var adjacent=new[]{5,28};
                    // Opening the chart must still frame the home district.
                    // The 658 m regional tile puts these two platforms well
                    // beyond it. Reach them with the ordinary wheel and drag.
                    if(demo.Empire.Map.NaturalProvinces!=null)
                    {
                        await Wait(()=>win.MapReady && adjacent.All(id=>win.Sheet.Stations.Any(s=>s.Key==id)),
                            "both adjacent surveyed platforms",100);
                        var stops=win.Sheet.Stations.Where(s=>s.Key==site.Key || adjacent.Contains(s.Key)).ToArray();
                        var railCentre=new CityPoint((stops.Min(s=>s.Point.X)+stops.Max(s=>s.Point.X))*.5,
                            (stops.Min(s=>s.Point.Y)+stops.Max(s=>s.Point.Y))*.5);
                        double initial=win.WindowView.Scale;
                        win.ZoomCity(-22,centre);
                        var cursor=win.WindowView.Pixel(railCentre);
                        win.MoveAtlas(centre-new Vector2((float)cursor.X,(float)cursor.Y));
                        await Wait(()=>win.MapReady,"connecting passenger chart",100);
                        await Frames(5);
                        Report($"CONNECTING chart scale {initial:F4} -> {win.WindowView.Scale:F4}, centre={win.WindowView.Centre}");
                        Save("atlas-connections");
                        SurveyAtlasStreets(win,handle,adjacent.Append(site.Key));
                        Check(win.PrintedRailSurvey!=null,"atlas has no printed passenger lines");
                        VerifyDistrictTrunks(demo.Roads,true,win.PrintedRailSurvey);
                    }
                    foreach(int key in adjacent)
                    {
                        var targetTown=demo.FindSiteForCity(key);
                        var platform=demo.CityMaps.Access(key)?.Railway;
                        Check(targetTown!=null && platform!=null,"missing destination "+key);
                        var offset=site.LocalMetres(targetTown.Offset(new Vector2((float)platform.Stop.X,(float)platform.Stop.Y)));
                        var p=new CityPoint(offset.x,offset.y);
                        var pin=win.Sheet.Labels.FirstOrDefault(x=>x.Role==AtlasSymbol.Rail && (x.Point-p).Length<.02);
                        Check(pin.Text!=null && pin.Text.Contains(targetTown.Name),"missing connecting station "+key);
                        Report($"NEIGHBOUR #{key} {pin.Text} error={(p-pin.Point).Length:F6}m");
                    }
                    await CheckChartService(win,site,Save,before);
                    var screen=win.WindowView.Pixel(served);
                    win.MoveAtlas(centre-new Vector2((float)screen.X,(float)screen.Y));
                    win.ZoomCity(6,centre);
                    await Wait(()=>win.MapReady,"station close",100);
                    Check(win.Sheet.Labels.Any(p=>p.Role==AtlasSymbol.Rail && (p.Point-served).Length<.02),"no caption on selected station");
                    await Frames(5);Save("atlas-rail");
                    return;
                }
                if(!renew)
                {
                    var checks=new HashSet<int>();
                    for(int i=0;i<8;i++)
                    {
                        var now=EditorApplication.timeSinceStartup;
                        Press(root.Q("city-theme-"+i));
                        await Wait(()=>win.MapReady && (int)win.Theme==i,"theme "+i,120);
                        await Frames(3);
                        var sheet=win.Sheet;int hash=31;
                        for(int k=0;k<sheet.Pixels.Length;k+=17)hash=unchecked(hash*37+sheet.Pixels[k]);
                        Check(checks.Add(hash),"identical game map "+i);
                        for(int j=0;j<sheet.Labels.Count;j++)
                            for(int k=0;k<j;k++)Check(!sheet.Labels[k].Overlaps(sheet.Labels[j]),"occluded label");
                        Report($"PLATE {sheet.Theme} ms={(EditorApplication.timeSinceStartup-now)*1000:0} labels={sheet.Labels.Count} pixels={sheet.View.Width}x{sheet.View.Height}");
                        Save("atlas-"+sheet.Theme);
                    }
                    var anchor=centre+new Vector2(67,-43);
                    var at=win.WindowView.Ground(anchor.x,anchor.y);
                    win.ZoomCity(2.7f,anchor);
                    Check((win.WindowView.Ground(anchor.x,anchor.y)-at).Length<1e-5,"lost zoom anchor");
                    int printed=win.Printed;
                    for(int i=0;i<12;i++)
                    {
                        win.MoveAtlas(new Vector2(2,-1));
                        await Frames(1);
                    }
                    await Wait(()=>win.MapReady,"settle map",75);
                    Check(win.Printed-printed<5,"drag rebuilt the whole plan every frame");
                    Report($"GESTURE 12 moves, {win.Printed-printed} redraws");
                    Press(root.Q("city-mode-2"));await Frames(8);
                    Press(root.Q("city-mode-0"));win.ZoomCity(-35,centre);
                    await Wait(()=>win.MapReady,"three to two",100);
                    win.ZoomCity(38,centre);await Frames(8);
                    Check(!win.PlanVisible && win.Stage.Distance<1200,"two to three");
                    Check(before.SequenceEqual(town.CaptureWork()) && original.SequenceEqual(win.Shown.City.Graph.Encode()),"exploration advanced settlement");
                    Report("ATLAS 2D / 3D matched. No work or graph changed");
                    return;
                }
                Press(root.Q("city-theme-1"));
                await Wait(()=>win.MapReady && win.Theme==CityTheme.Zoning,"zoning",125);
                var survey=win.Shown.Assessment;
                var candidates=survey.Parcels.Where(p=>p.CanRebuild &&
                    p.Lot.Buildings.Any(b=>b.Kind is CityBuildingKind.Midrise or CityBuildingKind.Villa or CityBuildingKind.Slab or CityBuildingKind.Rowhouse && b.Storeys<=4) &&
                    CityGeometry.Contains(p.Lot.Outline,p.Centre)).OrderByDescending(p=>p.Value).ToArray();
                Report($"REGISTRY lots={survey.Parcels.Length} modifiable={survey.Parcels.Count(p=>p.CanRebuild)} young={candidates.Length}");
                Check(candidates.Length>0,"no modernizable neighbourhood");
                var place=candidates[0].Centre;
                var position=win.WindowView.Pixel(place);
                win.MoveAtlas(centre-new Vector2((float)position.X,(float)position.Y));
                win.ZoomCity(8,centre);
                await Wait(()=>win.MapReady,"focus district",125);
                await Frames(5);
                Press(handle);
                await Frames(4);
                Check(win.Picked>=0 && win.CanEdit,"pointer did not reach lot inspector");
                root.Q<DropdownField>("city-policy").index=(int)DistrictPolicy.Finance;
                root.Q<DropdownField>("city-radius").index=2;
                await Frames(5);Save("atlas-order");
                int covered=win.Affected;
                Press(root.Q("city-assign"));
                Check(town.Districts.Count>0 && town.Districts.At(place).Policy==DistrictPolicy.Finance,"policy not posted");
                await Wait(()=>win.Shown.Assessment.Districts.At(place).Policy==DistrictPolicy.Finance && win.MapReady,"order visible",140);
                var pending=win.Shown.Assessment;
                Check(pending.Approved>0 && pending.Enhanced==0,"unfunded tower or empty order");
                int delivered=depot.Wood,stone=depot.Stone;
                depot.Wood=0;
                Check(town.DoDistrictShift(0,60,1)==0 && town.Districts.At(place).Work==0 &&
                    town.OwesDistrictSupply,"district worked without its initial timber");
                depot.Wood=delivered;depot.Stone=0;
                town.DoDistrictShift(60,128,1);
                Check(town.Districts.At(place).Work==40 && town.OwesDistrictSupply && depot.Wood==delivered-2,
                    "no stop at second material delivery");
                await Wait(()=>win.Shown.Assessment.Districts.At(place).Work==40 && win.MapReady,"district stopped for stone",150);
                var paused=win.Shown.Layout.Lots.SelectMany(l=>l.Buildings).Where(b=>b.Renovation!=null).ToArray();
                Check(paused.Length>0 && paused.All(b=>town.TryConstructionOrder(b,out _,out var hands,out _,out _,out _) &&
                    hands==0),"unpaid district was still employing workers");
                Save("atlas-stone");
                depot.Stone=stone;
                town.DoDistrictShift(128,130,1);
                Check(depot.Stone==stone-1 && depot.Wood==delivered-3 && !town.OwesDistrictSupply,
                    "no payment on new delivery");
                var next=paused[0];
                Check(town.TryConstructionOrder(next,out long job,out int crew,out float progress,out var product,out int floors) &&
                    job==next.Renovation.Job && crew>0 && progress>0 && product==next.Renovation.Target &&
                    floors==next.Renovation.To,"resumed crew detached from the approved address");
                var invoice=town.CaptureWork();
                town.RestoreWork(invoice);
                town.DoDistrictShift(130,131,8);
                Check(depot.Stone==stone-1 && depot.Wood==delivered-3,"district billed again on reload");
                Report($"REZONE cash=0 held=40 workers=0->{crew} active={paused.Length} order={job} target={product}/{floors}");
                town.DoDistrictShift(131,551,1);
                await Wait(()=>win.Shown.Assessment.Districts.At(place).Work==160 &&
                    !win.Shown.Assessment.Districts.Pending && win.Shown.Assessment.Enhanced>0 && win.MapReady,"funded renewal",125);
                await Frames(5);Save("atlas-completed");
                var ready=win.Shown.Assessment;
                var copy=town.DistrictFixture();
                var bytes=town.CaptureWork();copy.RestoreWork(bytes);
                Check(bytes.SequenceEqual(copy.CaptureWork()) && original.SequenceEqual(win.Shown.City.Graph.Encode()),"renewal changed road alignment or ledger");
                Report($"RENEW area={covered} approved={pending.Approved} enhanced={ready.Enhanced} industry={ready.Relocated} time={town.Districts.At(place).Work} saved={bytes.Length}");
                Check(depot.Wood==delivered-10 && depot.Stone==stone-6 && town.Districts.AutomaticWork==160,
                    "incorrect final district and general programme costs");
                string[] Heights()=>win.Shown.Layout.Lots.SelectMany(l=>l.Buildings).Select(b=>$"{b.Centre}/{b.Kind}/{b.Storeys}").ToArray();
                var accepted=Heights();
                Check(town.AssignDistrict(place,260,DistrictPolicy.Inherit),"unable to withdraw policy after acceptance");
                await Wait(()=>win.Shown.Assessment.Districts.At(place).Policy==DistrictPolicy.Inherit && win.MapReady,
                    "map reflects lifted policy",150);
                Check(accepted.SequenceEqual(Heights()),"removing zoning erased completed homes");
                var historic=town.CaptureWork();
                copy.RestoreWork(historic);
                Check(historic.SequenceEqual(copy.CaptureWork()),"retired district not carried through a town save");
                Report($"REZONE retired={accepted.Length} timber={delivered}->{depot.Wood} stone={stone}->{depot.Stone} saved={historic.Length}");
                Save("atlas-retired");
            }
            finally
            {
                site.City.Population=baseline;
                CityMapLayer.PreviewEra=-1;
                panel.targetTexture=previous;panel.clearColor=clear;panel.colorClearValue=colour;
                target.Release();UnityEngine.Object.Destroy(target);
            }
        }
    }
}
#endif
