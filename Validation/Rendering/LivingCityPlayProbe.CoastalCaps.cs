#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class CityStreetTransit
    {
        internal int ThroughWard(int edge)
        {
            int directions=0;
            foreach(var lane in entries)
            {
                if(lane.Id!=edge || lane.Node==null)continue;
                bool enter=entries.Any(car=>car.Id!=edge && car.Node!=null && car.B==lane.A &&
                    car.Node.connections?.Any(c=>c.isOutgoing && c.node==lane.Node)==true);
                bool leave=entries.Any(car=>car.Id!=edge && car.Node!=null && car.A==lane.B &&
                    lane.Node.connections?.Any(c=>c.isOutgoing && c.node==car.Node)==true);
                if(enter && leave)directions++;
            }
            return directions;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // These three districts were cut off in the campaign-wide station
        // survey. Check both the printed plan and its walkable street sheet.
        static async Task CheckWardLinks()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            int errors=0;
            foreach(int key in new[]{9,4,24})
            {
                site=demo.FindSiteForCity(key);
                float unit=Mathf.PI*2/app.World.Width/site.Scale;
                double local=.5-site.Location.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=local-Math.Floor(local);
                await CentreOn(site.Location,unit);
                await Wait(()=>demo.CityMaps?.StreetPlan(key)?.Era==5,"ward print "+key,80);
                var plan=demo.CityMaps.StreetPlan(key);
                RecordWardAccess(plan,key);
                var g=plan.City.Graph;
                // In the campaign survey #24 can have the original 430-lot
                // frontage or the larger 901-lot one. Identify the old block
                // by an existing corner, before checking the actual links.
                var expected=key switch
                {
                    9=>new[]{(-840.8696,-495.4596,-787.1682,-435.4471)},
                    4=>new[]{(-695.7538,-244.9046,-610.5215,-145.7087),
                             (-445.7538,-674.9046,-488.0046,-684.9046)},
                    24 when g.FindNode(new CityPoint(-181.0828,676.0958),.15)>=0=>
                        new[]{(-181.0828,676.0958,-132.0421,604.1344),
                              (20.1694,781.7977,-63.6269,759.3446)},
                    _=>new[]{(-193.3058,558.3362,-191.2338,527.7477),
                             (-16.5291,864.5224,-22.7018,829.6035),
                             (57.5321,530.1665,-22.0712,454.1183)}
                };
                if(key==24 && expected.Length==2)
                {
                    var crossing=new CityPoint(-516.15706,767.49901);
                    int hub=g.FindNode(crossing,.15);
                    Check(hub>=0 && g.Degree(hub)==4,"missing peninsula street or local frontage");
                    foreach(int id in g.Nodes[hub].Edges)
                    {
                        var e=g.Edges[id];
                        if(!e.Alive)continue;
                        int next=e.A==hub?e.B:e.A;
                        Report($"PENINSULA street={id} {e.Class} end={g.P(next)} exits={g.Degree(next)}");
                        if(e.Class!=StreetClass.Street || e.Bridge)errors++;
                    }
                }
                var plots=demo.CityMaps.Access(key)?.Parcels;
                var ground=((ICityRoadSurvey)plan.City.Site.Terrain).StreetGround;
                var roads=g.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).ToArray();
                var connected=new HashSet<int>();
                var pending=new Queue<int>();
                int firstNode=roads.OrderBy(e=>(g.PA(e)-plan.City.Site.Centre).Length).First().A;
                pending.Enqueue(firstNode);connected.Add(firstNode);
                while(pending.Count!=0)
                {
                    int n=pending.Dequeue();
                    foreach(int id in g.Nodes[n].Edges)
                    {
                        var e=g.Edges[id];
                        if(!e.Alive || e.Class==StreetClass.Rail)continue;
                        int next=e.A==n?e.B:e.A;
                        if(connected.Add(next))pending.Enqueue(next);
                    }
                }
                var pendingChecks=new List<(int edge,CityPoint place)>();
                foreach(var (atX,atY,endX,endY) in expected)
                {
                    var a=new CityPoint(atX,atY);var b=new CityPoint(endX,endY);
                    int first=g.FindNode(a,.15),last=g.FindNode(b,.15);
                    var link=roads.FirstOrDefault(e=>!e.Bridge && e.Class<=StreetClass.Street &&
                        (e.A==first && e.B==last || e.A==last && e.B==first));
                    bool ok=connected.Contains(first) && connected.Contains(last) &&
                        g.Degree(first)>=2 && g.Degree(last)>=2 && link!=null;
                    if(link?.Class==StreetClass.Street)pendingChecks.Add((link.Id,(a+b)*.5));
                    int wet=0;
                    var verge=(b-a).Normalized.Perp*g.PavedHalfWidth(link?.Class??StreetClass.Lane);
                    for(int i=0;i<=320;i++)
                    for(int j=-1;j<=1;j++)
                    {
                        var p=CityPoint.Lerp(a,b,i/320.0)+verge*j;
                        if(ground.IsWater(p.X,p.Y) || ground.StopRoad(p.X,p.Y))wet++;
                    }
                    bool clear=plots!=null && !plots.Blocked(a,b,verge.Length);
                    if(!ok || wet!=0 || !clear)errors++;
                    Report($"ACCESS {key} {site.Name} ends={first}/{last} joined={ok} clear={clear} wet={wet} length={(b-a).Length:F2} road={link?.Class}");
                }
                if(key==4 && pendingChecks.Count!=1 || key==24 && expected.Length==2 && pendingChecks.Count!=2)
                    errors++;
                var bend=new List<int>();
                if(key==4)
                {
                    // The existing perpendicular avenues on either side of
                    // the inlet must share one continuous dry two-way street.
                    int p=g.FindNode(new CityPoint(-575.60856,-175.60856),.15);
                    int q=g.FindNode(new CityPoint(-540.60856,-185.60856),.15);
                    var region=(ICityGroundLimits)plan.City.Site.Terrain;
                    bool Approach(int n)=>connected.Contains(n) && g.Degree(n)==2 &&
                        g.Nodes[n].Edges.Count(id=>g.Edges[id].Alive && g.Edges[id].Class==StreetClass.Arterial)==1;
                    bool ends=Approach(p) && Approach(q);
                    double half=g.PavedHalfWidth(StreetClass.Street),length=0;
                    int wet=0,blocked=0;
                    bool Unsafe(ICityGroundLimits map,CityPoint pt)=>map.IsWater(pt.X,pt.Y) ||
                        map.IsSteep(pt.X,pt.Y) || map.StopRoad(pt.X,pt.Y);
                    while(ends && p!=q && bend.Count<14 && g.Degree(p)==2)
                    {
                        var choices=g.Nodes[p].Edges.Select(id=>g.Edges[id]).Where(e=>e.Alive &&
                            e.Class==StreetClass.Street && !e.Bridge && !bend.Contains(e.Id)).ToArray();
                        if(choices.Length!=1)break;
                        var e=choices[0];
                        int next=e.A==p?e.B:e.A;
                        var a=g.P(p);var b=g.P(next);
                        var side=(b-a).Normalized.Perp*half;
                        for(int i=0;i<=64;i++)
                        for(int j=-2;j<=2;j++)
                        {
                            var pt=CityPoint.Lerp(a,b,i/64.0)+side*(j*.5);
                            if(Unsafe(ground,pt) || Unsafe(region,pt))wet++;
                        }
                        if(plots==null || plots.Blocked(a,b,half))blocked++;
                        bend.Add(e.Id);
                        length+=(b-a).Length;
                        p=next;
                    }
                    bool joined=ends && p==q && bend.Count>=4;
                    Report($"CORNER #4 east approaches joined={joined} pieces={bend.Count} length={length:F2} wet={wet} blocked={blocked}");
                    if(!joined || wet!=0 || blocked!=0)errors++;
                }
                var (x0,y0,x1,y1)=expected[0];
                var aim=site.Offset(new Vector2((float)((x0+x1)*.5),(float)((y0+y1)*.5)));
                await CentreOn(aim,unit*1.19f);
                await Frames(36);
                Shot($"district-{key}-map");
                await CentreOn(aim,unit*3.4f);
                await Frames(70);
                Shot($"district-{key}-detail");
                var streets=demo.Streets;
                Report($"CLOSE key={streets.Site?.Key} houses={streets.HousesDrawn} opacity={streets.StreetOpacity}");
                if(key==4)
                {
                    var tip=site.Offset(new Vector2(-556,-177));
                    await CentreOn(tip,unit*7.4f);
                    await Frames(60);
                    Shot("east-bend");
                    int bothWays=bend.Count(id=>streets.ValidationTransit?.ThroughWard(id)==2);
                    Report($"CORNER #4 bidirectional={bothWays}/{bend.Count}");
                    if(bothWays!=bend.Count)errors++;
                }
                if(streets.Site?.Key!=key || streets.HousesDrawn==0 || streets.StreetOpacity<.99)errors++;
                foreach(var (edge,point) in pendingChecks)
                {
                    var onRoad=site.Offset(new Vector2((float)point.X,(float)point.Y));
                    await CentreOn(onRoad,unit*4.2f);
                    await Frames(42);
                    int directions=streets.ValidationTransit?.ThroughWard(edge)??0;
                    Report($"MOTORS #{key} street={edge} directions={directions} site={streets.Site?.Key}");
                    if(streets.Site?.Key!=key || directions!=2)errors++;
                }
            }
            Check(errors==0,"disconnected or unsafe occupied district "+errors);
        }

        // Select actual land-use and shore features, not city IDs. A
        // province change may put a remote island in its own municipality.
        // Check both road graphs and the intervening water in that case.
        static async Task CheckCoastalCaps(Func<PlanetLocation,float,Task> focus)
        {
            var view=demo.Streets;
            if(view?.Site?.Key==48 && view.Plan?.Era==5 &&
                view.Plan.City.Graph.FindNode(new CityPoint(-115.61,-1652.31),.15)>=0 &&
                view.Plan.City.Graph.FindNode(new CityPoint(-12.59,-815.21),.15)>=0)
            {await ArchivedCoastalCaps(focus);return;}
            var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
            var towns=catalog.Sites.Where(t=>!t.Village && t.Scale>0)
                .OrderByDescending(t=>t.Population).ThenByDescending(t=>t.RiverScore).ThenBy(t=>t.Key).ToArray();
            float angle=Mathf.PI*2/app.World.Width;
            async Task<CityViewResult> Print(TownSite town)
            {
                site=town;
                await CentreOn(site.Location,angle/site.Scale*1.1f);
                await Wait(()=>demo.CityMaps?.StreetPlan(town.Key)?.Era==5,"coastal print "+town.Key,75);
                return demo.CityMaps.StreetPlan(town.Key);
            }
            int WaterRun(ICityTerrain ground,CityPoint a,CityPoint b)
            {
                var axis=(b-a).Normalized;
                int water=0,longest=0;
                double distance=(b-a).Length;
                for(int i=0;i<distance;i++)
                {
                    var p=a+axis*i;
                    water=ground.IsWater(p.X,p.Y)?water+1:0;
                    longest=Math.Max(longest,water);
                }
                return longest;
            }
            bool industry=false,island=false;
            // Several world seeds put the nearest other municipality
            // outside every loaded district. Replay the recorded island's
            // full history only after testing all live streets. It must pass
            // the same component, occupancy and channel tests below.
            for(int index=0;index<=towns.Length;index++)
            {
                bool replay=index==towns.Length;
                if(replay && (island || !industry))break;
                var owner=replay?null:towns[index];
                int key=replay?42:owner.Key;
                var plan=replay?ReplayHarbour(true):await Print(owner);
                var city=plan.City;var g=city.Graph;
                if(replay)
                {
                    Report($"OFFSHORE REPLAY allRail01 #{key} terrain bands seed={city.Site.Seed} people={city.Population} era={city.Era}");
                    Check(city.Era==5 && plan.Layout.FinishApproaches(city)==0,"archived offshore district changed on reprint");
                }
                var ground=(city.Site.Terrain as ICityRoadSurvey)?.StreetGround??city.Site.Terrain;
                var roads=g.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).ToArray();
                if(roads.Length<10)continue;
                var degree=new int[g.Nodes.Count];
                var parent=Enumerable.Range(0,g.Nodes.Count).ToArray();
                int Root(int i){while(parent[i]!=i)i=parent[i]=parent[parent[i]];return i;}
                foreach(var e in roads)
                {
                    degree[e.A]++;degree[e.B]++;
                    parent[Root(e.B)]=Root(e.A);
                }
                var nodes=g.Nodes.Where(n=>degree[n.Id]>0).ToArray();
                var mainland=Root(nodes.OrderBy(n=>n.P.Length).First().Id);
                var off=nodes.Where(n=>Root(n.Id)!=mainland).GroupBy(n=>Root(n.Id)).ToArray();
                var plots=plan.Layout.Lots.SelectMany(l=>l.Buildings).Distinct().ToArray();
                if(!island && off.Length>0)
                {
                    foreach(var piece in off)
                    {
                        if(piece.Count()<7)continue;
                        var at=piece.OrderBy(n=>n.P.Length).First().P;
                        var shore=nodes.Where(n=>Root(n.Id)==mainland).OrderBy(n=>(n.P-at).Length).First().P;
                        int water=WaterRun(ground,shore,at);
                        if(water<=400)continue;
                        if(!replay)WriteCase(owner,plan);
                        File.WriteAllBytes(Path.Combine(Folder,"offshore-roads.bin"),g.Encode());
                        // Record the metre survey used by CanCross as well
                        // as the coarser historic parcel chart. A single
                        // wet shoulder can disqualify an apparent landing.
                        int radius=(int)Math.Clamp(Math.Ceiling(at.Length+70),440,1040);
                        using(var chart=new BinaryWriter(File.Create(Path.Combine(Folder,$"coast-{key}.bin"))))
                        {
                            chart.Write(radius);
                            for(int y=-radius;y<=radius;y++)
                            for(int x=-radius;x<=radius;x++)
                                chart.Write((byte)(ground.IsWater(x,y)?
                                    ground is ICityCoastalGround sea && sea.IsSea(x,y)?1:3:ground.IsSteep(x,y)?2:0));
                        }
                        int offshore=0;
                        foreach(var group in off)
                        {
                            var point=group.OrderBy(n=>n.P.Length).First().P;
                            var near=nodes.Where(n=>Root(n.Id)==mainland).OrderBy(n=>(n.P-point).Length).First().P;
                            int homes=plots.Count(b=>group.Any(n=>(n.P-b.Centre).Length<60));
                            int gap=WaterRun(ground,near,point);
                            Report($"ISLAND site={key} group={group.Key} size={group.Count()} at={point} near={near} homes={homes} water={gap}");
                            if(gap>400 && homes>0 && group.Count()>=7)offshore++;
                        }
                        Check(offshore==off.Length,
                            "isolated mainland roads beside the island");
                        Check(plots.Any(b=>piece.Any(n=>(n.P-b.Centre).Length<60)),"empty offshore streets");
                        Report($"OFFSHORE site={key} islandNodes={piece.Count()} mainland={nodes.Length-piece.Count()} channel={water}m");
                        island=true;break;
                    }
                }
                if(replay)break;
                if(!industry)
                {
                    var works=plan.Layout.Lots.Where(l=>l.Zone==CityZone.Industry)
                        .SelectMany(l=>l.Buildings).Concat(plots.Where(b=>b.Kind is CityBuildingKind.Factory or CityBuildingKind.Warehouse ||
                           b.Kind==CityBuildingKind.Workshop && city.Field.Has(b.Centre,CityField.Industry))).Distinct().ToArray();
                    bool Main(StreetNode n)=>Root(n.Id)==mainland;
                    bool Local(StreetNode n)=>n.Edges.Any(i=>g.Edges[i].Alive && g.Edges[i].Class<=StreetClass.Street);
                    bool Ring(StreetNode n)=>n.Edges.Count(i=>g.Edges[i].Alive && g.Edges[i].Class==StreetClass.Arterial)==2;
                    var court=nodes.Where(n=>degree[n.Id]==3 && Local(n) && Main(n)).OrderBy(n=>n.P.Length).FirstOrDefault();
                    var ring=nodes.Where(n=>degree[n.Id]==2 && Ring(n) && Main(n)).OrderBy(n=>n.P.Length).FirstOrDefault();
                    // A railway works can stand behind the quays. Require
                    // its real service T and a real waterfront T, connected
                    // by the same road graph even when they are separated.
                    var tees=nodes.Where(n=>degree[n.Id]==3 && Local(n) && n.P.Length<demo.CityMaps.StreetRadius(owner.Key)*.95).ToArray();
                    var junction=tees.Where(n=>works.Any(b=>(b.Centre-n.P).Length<90))
                        .OrderBy(n=>city.Field.WaterDistanceAt(n.P)).ThenByDescending(n=>n.P.Length).FirstOrDefault();
                    var quay=tees.Where(n=>city.Field.WaterDistanceAt(n.P)<150 && Main(n) &&
                        plots.Any(b=>(b.Centre-n.P).Length<65))
                        .OrderBy(n=>junction==null?0:(junction.P-n.P).Length).FirstOrDefault();
                    Report($"SHORE SURVEY site={owner.Key} works={works.Length} tees={tees.Length} court={court?.Id} ring={ring?.Id} industrial={junction?.Id} quay={quay?.Id}");
                    if(court!=null && ring!=null && junction!=null && quay!=null)
                    {
                        var industrial=works.OrderBy(b=>(b.Centre-junction.P).Length).First();
                        var grid=roads.Where(e=>e.Class<=StreetClass.Arterial && !e.Bridge)
                            .OrderBy(e=>CityGeometry.SegmentDistance(industrial.Centre,g.PA(e),g.PB(e),out _)).First();
                        Check(Main(junction) && Root(grid.A)==mainland && Root(grid.B)==mainland,
                            "industrial streets cut off from the coast road");
                        foreach(var n in new[]{court,ring,junction,quay})
                        foreach(int id in n.Edges)
                        {
                            var e=g.Edges[id];
                            if(!e.Alive || e.Class==StreetClass.Rail)continue;
                            int next=e.A==n.Id?e.B:e.A;
                            Check(degree[next]>1 || (n.P-g.P(next)).Length>g.PavedHalfWidth(e.Class)*1.5,
                                "gate apron or blind end still covers a kerb");
                        }
                        Report($"COASTAL site={owner.Key} roads={roads.Length} ring={ring.Id} court={court.Id} industrial={grid.Id} junction={junction.Id}");
                        WriteCase(owner,plan);
                        var link=(g.PA(grid)+g.PB(grid))*.5;
                        await focus(owner.Offset(new Vector2((float)link.X,(float)link.Y)),4.5f);
                        Shot("coast-industry-link");
                        await focus(owner.Offset(new Vector2((float)junction.P.X,(float)junction.P.Y)),9.5f);
                        Shot("coast-industry-end");
                        Check(demo.Streets.Site?.Key==owner.Key && demo.Streets.StreetsOpaque && demo.Streets.HousesDrawn>0,
                            "industrial frontage missing from the street view");
                        if(quay!=junction)
                        {
                            await focus(owner.Offset(new Vector2((float)quay.P.X,(float)quay.P.Y)),7.5f);
                            Shot("coast-quay-end");
                            Check(demo.Streets.Site?.Key==owner.Key && demo.Streets.StreetsOpaque && demo.Streets.HousesDrawn>0,
                                "seafront access missing from the street view");
                        }
                        industry=true;
                    }
                }
                if(!island)
                {
                    // Only test towns inside this chart. A town on the
                    // far side of the world is not a neighbouring island.
                    foreach(var other in towns.Where(t=>t.Key!=owner.Key)
                        .OrderBy(t=>owner.LocalMetres(t.Location).sqrMagnitude))
                    {
                        var delta=owner.LocalMetres(other.Location);
                        if(delta.magnitude>city.Site.HalfExtent)break;
                        if(delta.magnitude<450)continue;
                        var far=new CityPoint(delta.x,delta.y);
                        int channel=WaterRun(ground,default,far);
                        if(channel<=400)continue;
                        var remote=await Print(other);
                        var og=remote.City.Graph;
                        var connected=new HashSet<int>();var pending=new Queue<int>();
                        int start=og.Nodes.Where(n=>og.Degree(n.Id)>0).OrderBy(n=>n.P.Length).First().Id;
                        connected.Add(start);pending.Enqueue(start);
                        while(pending.Count>0)
                        {
                            int at=pending.Dequeue();
                            foreach(int id in og.Nodes[at].Edges)
                            {
                                var e=og.Edges[id];
                                if(!e.Alive || e.Class==StreetClass.Rail)continue;
                                int next=e.A==at?e.B:e.A;
                                if(connected.Add(next))pending.Enqueue(next);
                            }
                        }
                        Check(connected.Count>=7 && remote.Layout.Lots.Any(l=>l.Buildings.Count>0),
                            "lost inhabited offshore neighbourhood");
                        Check(!demo.Roads.Links.Any(l=>l.Open && l.Road?.StreetJoin!=null &&
                            (l.A.Key==owner.Key && l.B.Key==other.Key || l.B.Key==owner.Key && l.A.Key==other.Key)),
                            "unsurveyed street over an open channel");
                        Report($"OFFSHORE towns={owner.Key}/{other.Key} islandNodes={connected.Count} channel={channel}m");
                        island=true;break;
                    }
                }
                if(industry && island)break;
            }
            Check(industry && island,"missing industrial coast, historic ring or inhabited offshore streets");
        }

        static async Task ArchivedCoastalCaps(Func<PlanetLocation,float,Task> focus)
        {
            var view=demo.Streets;
            Check(view.Site.Key==48 && view.Plan.Era==5,"lost the coastal audit town");
            var graph=view.Plan.City.Graph;
            var roads=graph.Edges.Where(e=>e.Alive && e.Class!=StreetClass.Rail).ToArray();
            using(var file=new StreamWriter(Path.Combine(Folder,"coast-links.tsv")))
            {
                file.WriteLine("id\tclass\tera\tbridge\ta\tb\tx0\ty0\tx1\ty1");
                foreach(var e in roads)
                {
                    var p=graph.PA(e);var q=graph.PB(e);
                    file.WriteLine(FormattableString.Invariant($"{e.Id}\t{e.Class}\t{e.Era}\t{e.Bridge}\t{e.A}\t{e.B}\t{p.X:R}\t{p.Y:R}\t{q.X:R}\t{q.Y:R}"));
                }
            }
            using(var land=new StreamWriter(Path.Combine(Folder,"coast-plots.tsv")))
                foreach(var b in view.Plan.Layout.Lots.SelectMany(l=>l.Buildings).Distinct())
                    land.WriteLine(b.Kind+"\t"+string.Join("\t",b.Footprint.Select(q=>FormattableString.Invariant($"{q.X:R}\t{q.Y:R}"))));

            int At(double x,double y)=>graph.FindNode(new CityPoint(x,y),.15);
            var ring=At(49.91,-44.62);
            var court=At(-12.71,65.88);
            var grid=At(-12.59,-815.21);
            var island=At(-115.61,-1652.31);
            Check(ring>=0 && court>=0 && grid>=0 && island>=0,"survey moved away from a test neighbourhood");
            HashSet<int> Reach(int start)
            {
                var seen=new HashSet<int>{start};
                var pending=new Queue<int>();
                pending.Enqueue(start);
                while(pending.Count>0)
                {
                    int at=pending.Dequeue();
                    foreach(var id in graph.Nodes[at].Edges)
                    {
                        var e=graph.Edges[id];
                        if(!e.Alive || e.Class==StreetClass.Rail)continue;
                        int next=at==e.A?e.B:e.A;
                        if(seen.Add(next))pending.Enqueue(next);
                    }
                }
                return seen;
            }
            var mainland=Reach(court);var offshore=Reach(island);
            int water=0,longest=0;
            var ground=((ICityRoadSurvey)view.Plan.City.Site.Terrain).StreetGround;
            for(int y=-950;y>=-1570;y--)
            {
                water=ground.IsWater(-70,y)?water+1:0;
                longest=Math.Max(longest,water);
            }
            Report($"COASTAL 48 streets={roads.Length} court={graph.Degree(court)} ring={graph.Degree(ring)} "+
                $"industrial={mainland.Contains(grid)} offshore={offshore.Count} channel={longest}m");
            Check(graph.Degree(court)==3 && graph.Degree(ring)==2 && mainland.Contains(ring) &&
                At(54.43,-48.65)<0 && At(51.82,-51.82)<0,"old gate apron remains or a courtyard lane was lost");
            Check(mainland.Contains(grid),"industrial streets are still cut off from the coast road");
            Check(longest>400 && !mainland.Contains(island) && offshore.Count>=7 &&
                roads.All(e=>mainland.Contains(e.A) || offshore.Contains(e.A)),"lost island streets or an unsurveyed sea link");
            int junction=At(-44.94,-935.95);
            Check(mainland.Contains(junction) && graph.Degree(junction)==3 && At(-45.75,-938.99)<0,
                "industrial end cap still covers the far kerb or the crossing was lost");
            var owner=view.Site;
            await focus(owner.Offset(new Vector2(11.8f,-704)),4.5f);
            Shot("coast-industry-link");
            await focus(owner.Offset(new Vector2(-44.94f,-935.95f)),9.5f);
            Shot("coast-industry-end");
        }
    }
}
#endif
