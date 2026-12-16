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

        // Run against the actual sheet captured in roofs-near. A painted
        // junction or a road on the opposite side of a bay is not access.
        static async Task CheckCoastalCaps(Func<PlanetLocation,float,Task> focus)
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
