// Invoke in a disposable Play project with -cityMode IslandAudit and ORBIS_DELTA_SLOT.
// The three valleys have different road histories in a forced preview and an
// actual research advance. The latter exposed both a clipped bypass and old roads.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using EmpireCraft.Core;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckIslandAudit()
        {
            var slot=Environment.GetEnvironmentVariable("ORBIS_DELTA_SLOT");
            await RestoreCampaign(slot,false);
            site=demo.FindSiteForCity(53);
            int[] towns={5,28,53};
            var mid=site.Offset(new Vector2(-63,125));
            TechnologySystem.ForceResearchAll(TechnologySystem.GetCultureOf(site.City));
            CityMapLayer.PreviewEra=Mode=="IslandGrowthRoads"?-1:5;
            try
            {
                await CentreOn(mid,84);
                await Wait(()=>RegionalPassengerService.Query(demo.Empire,out _),"live timetable",120);
                await Wait(()=>towns.All(k=>demo.CityMaps?.Access(k)?.Railway!=null),"live island platforms",140);
                await Wait(()=>towns.All(k=>demo.CityMaps.StreetPlan(k)?.Era==5),"live maps",140);
                app.SetFieldSaveTestPause(true);
                double day=.46-mid.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=day-Math.Floor(day);
                var cat=new TownSiteCatalog(demo.Empire);cat.Refresh();
                var all=cat.Sites.Where(t=>t.Scale>0 && (towns.Contains(t.Key) ||
                    t.Village && t.City!=null && towns.Contains(t.City.Id))).OrderBy(t=>t.Key).ToArray();
                await Frames(25);
                Shot("island-arrival");
                Report("Market state "+string.Join(" ",demo.Roads.Links.Where(l=>
                    all.Any(t=>t.Key==l.A.Key) && all.Any(t=>t.Key==l.B.Key)).Select(l=>
                    $"{l.A.Key}/{l.B.Key} open={l.Open} building={l.Building}")));
                // Only four full resolutions are resident by design. Take
                // the remaining neighbourhoods in turn, without enlarging
                // the player cache or substituting a fresh synthetic plan.
                int detached=0,total=0,blind=0,measured=0;
                foreach(var owner in all.OrderBy(t=>demo.CityMaps.StreetPlan(t.Key)==null).ToArray())
                {
                    var plan=demo.CityMaps.StreetPlan(owner.Key);
                    if(plan==null)
                    {
                        await CentreOn(owner.Location,84);
                        await Wait(()=>demo.CityMaps.StreetPlan(owner.Key)!=null,"arrive "+owner.Key,100);
                        plan=demo.CityMaps.StreetPlan(owner.Key);
                    }
                    measured++;
                    WriteCase(owner,plan);
                    int id=owner.Key;
                    var g=plan.City.Graph;
                    var blocks=plan.Layout.Lots.SelectMany(l=>l.Buildings).Distinct().ToArray();
                    var root=site.LocalMetres(owner.Location);
                    var edges=g.Edges.Where(s=>s.Alive && s.Class!=StreetClass.Rail).ToArray();
                    var parents=Enumerable.Range(0,g.Nodes.Count).ToArray();
                    int Find(int node)
                    {
                        while(parents[node]!=node)node=parents[node]=parents[parents[node]];
                        return node;
                    }
                    foreach(var e in edges)parents[Find(e.B)]=Find(e.A);
                    var parts=edges.GroupBy(e=>Find(e.A)).OrderByDescending(k=>k.Sum(e=>(g.PB(e)-g.PA(e)).Length)).ToArray();
                    var chart=Path.Combine(Folder,$"audit-{id}.tsv");
                    using var file=new StreamWriter(chart);
                    file.WriteLine("id\tclass\tera\tbridge\tgroup\ta\tb\tx0\ty0\tx1\ty1\tdegree0\tdegree1");
                    Report($"PLAN {id} at={root} population={plan.Population} blocks={blocks.Length} edges={edges.Length} components={parts.Length}");
                    total+=edges.Length;
                    var degree=new int[g.Nodes.Count];
                    foreach(var e in edges){degree[e.A]++;degree[e.B]++;}
                    blind+=edges.Count(e=>e.Class==StreetClass.Expressway && e.Era==5 &&
                        (degree[e.A]==1 || degree[e.B]==1));
                    foreach(var deck in plan.Layout.Bridges)
                        Check(g.Edges[deck.Edge].Alive,"a retired crossing still has a deck");
                    if(id==5)
                    {
                        var yards=blocks.Where(b=>b.Kind==CityBuildingKind.TimberYard).ToArray();
                        int local=yards.Count(b=>edges.Any(e=>e.Class==StreetClass.Street && b.Footprint.Any(p=>
                            CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out _)<12)));
                        Report($"WEST decks={plan.Layout.Bridges.Count} mills={yards.Length} local={local}");
                        Check(plan.Layout.Bridges.Count==1 && yards.Length==1 && local==1 &&
                           !CityLayout.OnRoad(g,yards[0].Footprint),"no local service to the west yard or redundant bridge");
                    }
                    for(int i=0;i<parts.Length;i++)
                    {
                        var group=parts[i];
                        double length=group.Sum(e=>(g.PB(e)-g.PA(e)).Length);
                        if(i>0)
                        {
                            detached++;
                            double nearest=group.Min(e=>blocks.Select(b=>CityGeometry.SegmentDistance(b.Centre,g.PA(e),g.PB(e),out _)).DefaultIfEmpty(9999).Min());
                            Report($"DISJOINT {id}/{i} roads={group.Count()} length={length:F1} nearest building={nearest:F2} classes={string.Join(",",group.Select(e=>e.Class).Distinct())}");
                        }
                        foreach(var e in group)
                        {
                            var a=g.PA(e);var z=g.PB(e);
                            int da=g.Degree(e.A),dz=g.Degree(e.B);
                            file.WriteLine(FormattableString.Invariant($"{e.Id}\t{e.Class}\t{e.Era}\t{e.Bridge}\t{i}\t{e.A}\t{e.B}\t{a.X:R}\t{a.Y:R}\t{z.X:R}\t{z.Y:R}\t{da}\t{dz}"));
                            if(i>0 || e.Class==StreetClass.Expressway || e.Bridge || da==1 && e.Class>=StreetClass.Arterial || dz==1 && e.Class>=StreetClass.Arterial)
                                Report($"ROAD {id}:{e.Id} {e.Class} E{e.Era} group={i} degree={da}/{dz} {a}->{z} length={(z-a).Length:F1} bridge={e.Bridge}");
                        }
                    }
                    using var land=new StreamWriter(Path.Combine(Folder,$"plots-{id}.tsv"));
                    foreach(var b in blocks)
                        land.WriteLine(b.Kind+"\t"+string.Join("\t",b.Footprint.Select(q=>FormattableString.Invariant($"{q.X:R}\t{q.Y:R}"))));
                }
                await CentreOn(mid,84);await Frames(74);
                var work=demo.Roads.Links.Where(l=>l.Building && l.Construction!=null &&
                    all.Any(t=>t.Key==l.A.Key) && all.Any(t=>t.Key==l.B.Key)).ToArray();
                if(work.Length>0)
                {
                    app.SetFieldSaveTestPause(false);
                    await Wait(()=>work.All(l=>l.Open && !l.Building),"complete village routes",150);
                    app.SetFieldSaveTestPause(true);
                }
                int narrow=0;
                var villages=all.Where(t=>t.Village).Select(t=>t.Key).ToArray();
                Check(villages.Length==3,"archived coastal map lost a village");
                bool inspected=false;
                foreach(var level in new[]{84,52,109,84})
                {
                    await CentreOn(mid,level);await Frames(44);
                    var image=Shot(!inspected?"island-opened-84":"island-network-"+level,true);
                    if(!inspected)
                    {
                        // Works can finish between the first street survey and
                        // the picture. Audit the sheets actually on screen too.
                        foreach(var key in towns)
                            CheckFinishedStreets(demo.FindSiteForCity(key),demo.CityMaps.StreetPlan(key));
                        inspected=true;
                    }
                    SurveyStreetEnds(all,level,image);
                    if(level<=84 && !IslandStreetExposed(towns,villages,level,image))narrow++;
                }
                Report($"AUDIT sites={measured} streets={total} detached={detached} blind-expressways={blind} completed={work.Length}");
                Check(measured>=6 && blind==0,"missing sites or an avenue with no second exit");
                Check(total>150 && detached==0,"independent street components on the live island");
                Check(narrow==0,"a city connection is lost beneath another map line");
            }
            finally {CityMapLayer.PreviewEra=-1;}
        }

        static void CheckFinishedStreets(TownSite owner,CityViewResult plan)
        {
            Check(plan!=null,"no final street sheet for "+owner.Key);
            var where=Directory.CreateDirectory(Path.Combine(Folder,"opened")).FullName;
            WriteCase(owner,plan,where);
            var g=plan.City.Graph;
            var degree=new int[g.Nodes.Count];
            var neighbours=new List<int>[g.Nodes.Count];
            int start=-1,total=0,blind=0;
            foreach(var e in g.Edges)
            {
                if(!e.Alive || e.Class==StreetClass.Rail)continue;
                degree[e.A]++; degree[e.B]++;
                (neighbours[e.A]??=new()).Add(e.B);
                (neighbours[e.B]??=new()).Add(e.A);
                total++;
                start=e.A;
            }
            var pending=new Queue<int>();
            var seen=new HashSet<int>();
            if(start>=0){pending.Enqueue(start);seen.Add(start);}
            while(pending.Count!=0)
                foreach(int k in neighbours[pending.Dequeue()])
                    if(seen.Add(k))pending.Enqueue(k);
            string key=owner.Key.ToString();
            using var file=new StreamWriter(Path.Combine(where,"audit-"+key+".tsv"));
            file.WriteLine("id	class	era	bridge	group	a	b	x0	y0	x1	y1	degree0	degree1	alive	px0	py0	px1	py1");
            Vector2 Screen(CityPoint p)
            {
                var world=owner.Offset(new Vector2((float)p.X,(float)p.Y)*CityViewTerrain.TownMetresPerCityMetre);
                nav.TryProjectLocationToScreen(world,out var pixel);
                return new Vector2(pixel.x,cam.pixelHeight-pixel.y);
            }
            foreach(var e in g.Edges)
            {
                var a=g.PA(e);var z=g.PB(e);var p=Screen(a);var q=Screen(z);
                if(e.Alive && e.Class==StreetClass.Expressway && e.Era==5 &&
                    (degree[e.A]==1 || degree[e.B]==1))blind++;
                file.WriteLine(FormattableString.Invariant($"{e.Id}	{e.Class}	{e.Era}	{e.Bridge}	{(seen.Contains(e.A)?0:1)}	{e.A}	{e.B}	{a.X:R}	{a.Y:R}	{z.X:R}	{z.Y:R}	{degree[e.A]}	{degree[e.B]}	{e.Alive}	{p.x:R}	{p.y:R}	{q.x:R}	{q.y:R}"));
            }
            using var land=new StreamWriter(Path.Combine(where,"plots-"+key+".tsv"));
            foreach(var b in plan.Layout.Lots.SelectMany(l=>l.Buildings).Distinct())
                land.WriteLine(b.Kind+"	"+string.Join("	",b.Footprint.Select(q=>FormattableString.Invariant($"{q.X:R}	{q.Y:R}"))));
            int loose=degree.Count(n=>n>0)-seen.Count;
            Report($"OPENED #{key} population={plan.Population} streets={total} detached-nodes={loose} blind-expressways={blind}");
            Check(total>0 && loose==0 && blind==0,"disconnected street after works in "+key);
            // The trade market is inside the west town. Replacing a house
            // with its plot must not grow a new cap outside the old wall.
            if(owner.Key==28)
            {
                int spurs=g.Edges.Count(e=>e.Alive && !e.Bridge && e.Class==StreetClass.Arterial &&
                    e.Era==0 && (degree[e.A]==1 || degree[e.B]==1) && (g.PA(e)-g.PB(e)).Length<8.5);
                Report($"WEST MARKET former radial caps={spurs}");
                Check(spurs==0,"a short founding radial came back after the west market opened");
            }
        }

        // Verify the actual coloured road pixels with trains, tunnel mouths
        // and daylight active. Two matching graph ends alone cannot show
        // whether a railway has covered the entire connecting carriageway.
        static bool IslandStreetExposed(int[] towns,int[] villages,int level,Color32[] composite)
        {
            // The map has three city-to-city links and a paid approach for
            // each village. A free walk to a second town cannot mask the
            // loss of the route that brought its construction crew.
            var connections=demo.Roads.ValidationApproaches().Where(r=>
                towns.Contains(r.a) && towns.Contains(r.b) && r.strip.StreetJoin!=null ||
                r.paid && (villages.Contains(r.a) && towns.Contains(r.b) ||
                           villages.Contains(r.b) && towns.Contains(r.a))).ToArray();
            int w=cam.pixelWidth,h=cam.pixelHeight;
            var shown=new HashSet<(int,int)>();
            var reached=new HashSet<int>();
            foreach(var line in connections)
            {
                var renderer=line.strip.ValidationMapInk;
                if(!renderer || !renderer.enabled)continue;
                Color32[] bare;
                try
                {
                    renderer.enabled=false;
                    bare=Shot(null,true);
                }
                finally {renderer.enabled=true;}
                bool Changed(int x,int y)
                {
                    if(x<0 || x>=w || y<0 || y>=h)return false;
                    var a=composite[y*w+x];var b=bare[y*w+x];
                    return Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>32;
                }
                const int samples=32;
                int exposed=0,streak=0,longest=0;
                float reach=0;
                Vector2 first=default,last=default;
                for(int j=0;j<samples;j++)
                {
                    float t=(j+.5f)/samples;
                    if(!nav.TryProjectLocationToScreen(line.strip.At(t),out var pixel))continue;
                    if(j==0)first=pixel;
                    else reach+=Vector2.Distance(last,pixel);
                    last=pixel;
                    int x=Mathf.FloorToInt(pixel.x),y=Mathf.FloorToInt(pixel.y);
                    bool road=false;
                    for(int k=-1;k<=1;k++)
                    for(int m=-1;m<=1;m++)road|=Changed(x+k,y+m);
                    if(road){exposed++;streak=0;}
                    else longest=Math.Max(longest,++streak);
                }
                Report($"EXPOSURE {level} {line.a}/{line.b} {first}->{last} length={reach:F1}px visible={exposed}/{samples} longest-cover={longest}");
                int farm=villages.Contains(line.a)?line.a:villages.Contains(line.b)?line.b:0;
                if(farm!=0)
                {
                    // Payment lives on the persistent link. PaidVillageStreet
                    // only raises the length limit for a replacement collector.
                    bool continuous=line.strip.HasContinuousGround();
                    bool walk=line.strip.StreetJoin?.Passable==true;
                    Report($"VILLAGE {level} {farm} funded={line.paid} collector={line.strip.PaidVillageStreet} "+
                           $"printed={line.strip.IsPrinted} continuous={continuous} passable={walk}");
                    Check(line.paid && line.strip.IsPrinted && continuous && walk,
                        "broken paid village approach to "+farm);
                    if(reach>=14 && exposed>=3*samples/4 && longest<=6)reached.Add(farm);
                    continue;
                }
                if(level==84)
                {
                    var b=demo.FindSiteForCity(line.b);
                    var left=b.LocalMetres(line.strip.At(0));var right=b.LocalMetres(line.strip.At(1));
                    var stop=demo.CityMaps.Access(line.b)?.Railway;
                    Report($"ALIGN {line.a}/{line.b} {left}->{right} station={stop?.Stop} axis={stop?.Axis} reach={stop?.NegativeReach:F1}/{stop?.PositiveReach:F1}");
                }
                // Allow a normal crossing and train at a signal. A long
                // parallel overlap at the turnout hides half the road.
                if(reach>=14 && exposed>=3*samples/4 && longest<=6)shown.Add((Math.Min(line.a,line.b),Math.Max(line.a,line.b)));
            }
            Report($"CONNECTED {level} cities={shown.Count}/3 villages={reached.Count}/{villages.Length}");
            return shown.Count==3 && reached.SetEquals(villages);
        }
    }
}
#endif
