// -cityMode BridgeMouths. Reproduce the daylight benchmark on a newly
// generated city. Record the exact graph as well as the inputs to its growth.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // Walk the dry, drivable side of a real bridge. Reaching a
        // separate landing via the river itself cannot pass this check.
        static double DryDelivery(CityStreetGraph graph,StreetEdge deck,int bank)
        {
            int other=deck.A==bank?deck.B:deck.A;
            var pending=new Queue<(int at,int before,double distance)>();
            var seen=new HashSet<int>{bank,other};
            pending.Enqueue((bank,other,0));
            double best=0;
            while(pending.Count>0)
            {
                var (at,before,distance)=pending.Dequeue();
                foreach(int id in graph.Nodes[at].Edges)
                {
                    var arm=graph.Edges[id];
                    if(!arm.Alive || arm.Bridge || arm.Class<StreetClass.Street || arm.Class>StreetClass.Trunk)continue;
                    int next=arm.A==at?arm.B:arm.A;
                    var step=graph.P(next)-graph.P(at);
                    if(CityPoint.Dot((graph.P(at)-graph.P(before)).Normalized,step.Normalized)<-.74 ||
                        !seen.Add(next))continue;
                    double reach=distance+step.Length;
                    best=Math.Max(best,reach);
                    if(reach>=100)return reach;
                    pending.Enqueue((next,at,reach));
                }
            }
            return best;
        }

        static bool ServedBridge(CityViewResult plan,out CityBridge chosen)
        {
            var g=plan.City.Graph;
            chosen=default;
            double best=double.PositiveInfinity;
            foreach(var d in plan.Layout.Bridges)
            {
                var e=g.Edges[d.Edge];
                if(!e.Alive || !e.Bridge || d.Flyover || e.Class!=StreetClass.Arterial ||
                   g.Degree(e.A)>3 || g.Degree(e.B)>3 || d.WaterLength<5 ||
                   DryDelivery(g,e,e.A)<=40 || DryDelivery(g,e,e.B)<=40)continue;
                double distance=(d.Start+d.End).Length*.5;
                if(distance>1200)continue;
                double score=distance+(e.Era<4?150:0)+(d.Marine?200:0);
                if(score>=best)continue;
                best=score;chosen=d;
            }
            return best<double.PositiveInfinity;
        }

        static async Task CheckArchivedMarineCrossing()
        {
            // Rebuild the historical district from land, water and census
            // data. Its sea span is never counted as a current-world bridge.
            var plan=ReplayOffshoreDistrict();
            var g=plan.City.Graph;
            var ground=((ICityRoadSurvey)plan.City.Site.Terrain).StreetGround;
            var coast=(ICityCoastalGround)ground;
            var spans=plan.Layout.Bridges.Where(d=>!d.Flyover && d.Marine).ToArray();
            Check(spans.Length>0,"missing archived sea bridge");
            var deck=spans.OrderByDescending(d=>d.WaterLength).First();
            var edge=g.Edges[deck.Edge];
            var mid=(deck.Start+deck.End)*.5;
            Check(edge.Alive && edge.Bridge && edge.Class==StreetClass.Arterial && deck.WaterLength>=100 &&
                !ground.IsWater(deck.Start.X,deck.Start.Y) && !ground.IsWater(deck.End.X,deck.End.Y) &&
                coast.IsSea(mid.X,mid.Y),"archived sea crossing lost its banks");
            int wet=0;
            for(int i=0;i<deck.Length;i++)
            {
                var p=deck.Start+deck.Axis*i;
                if(coast.IsSea(p.X,p.Y))wet++;
            }
            Check(Math.Abs(wet-deck.WaterLength)<=3,"archived sea width changed");
            double left=DryDelivery(g,edge,edge.A),right=DryDelivery(g,edge,edge.B);
            Check(g.Degree(edge.A)<=3 && g.Degree(edge.B)<=3 && left>40 && right>40,
                "missing archived delivery arm");
            var access=new CityStreetAccess(plan.City,plan.Layout,CityMapRaster.Extent(plan.City,plan.Layout));
            var pavement=CityStreetPaving.Bake(plan.City,plan.Layout,mid,160,parcels:access.Parcels);
            Check(pavement.BuiltBridges>0,"missing archived deck geometry");
            int vertices=pavement.VerifyUploadedChannels();
            var casters=pavement.BridgeCasters();
            int shadows=casters?casters.vertexCount:0;
            if(casters)UnityEngine.Object.Destroy(casters);
            Check(shadows>0,"missing archived bridge shadow mesh");
            Report($"ARCHIVE harbour #15 crossings={spans.Length} wet={wet}/{deck.WaterLength:F2}m dry={left:F1}/{right:F1}m width={deck.Half*2:F2}m vertices={vertices} shadow={shadows}");
            using(var stage=new CityViewStage(1600,900))
            {
                stage.Load(plan.City,plan.Layout);
                stage.FromPlan(mid,68);
                stage.Orbit(10f-(float)deck.Axis.Angle*Mathf.Rad2Deg,-20f);
                stage.Tick();
                ChronicleShot(stage,"bridge-offshore-15");
            }
            await Wait(()=>AstarPath.active!=null,"archived bridge A*");
            using var traffic=new CityStreetTransit(AstarPath.active,plan,access,
                new Vector3((float)mid.X,0,(float)mid.Y),(a,b)=>false,pavement.Footways);
            int routes=traffic.ValidateInterchange(new[]{edge});
            Check(routes==4,"missing two-way archived bridge turns");
            Report($"ARCHIVE harbour #15 bidirectional A* turns={routes}");
        }

        static async Task CheckBridgeMouths()
        {
            var original=site;
            int previousEra=CityMapLayer.PreviewEra;
            double originalDay=app.World.Day;
            var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
            CityMapLayer.PreviewEra=5;
            try
            {
                app.SetFieldSaveTestPause(true);
                bool found=false;
                CityBridge expected=default;
                foreach(var candidate in catalog.Sites.Where(t=>!t.Village && t.Scale>0)
                    .OrderByDescending(t=>t.RiverScore).ThenByDescending(t=>t.Population).ThenBy(t=>t.Key))
                {
                    site=candidate;
                    await CentreOn(site.Location,Mathf.PI*2/app.World.Width/site.Scale*1.1f);
                    await Wait(()=>demo.CityMaps?.StreetPlan(site.Key)?.Era==5,"bridge plan "+site.Key,75);
                    var survey=demo.CityMaps.StreetPlan(site.Key);
                    var graph=survey.City.Graph;
                    foreach(var span in survey.Layout.Bridges.Where(x=>!x.Flyover))
                    {
                        var arm=graph.Edges[span.Edge];
                        Report($"SURVEY #{site.Key} edge={arm.Id} {arm.Class} wet={span.WaterLength:F1}m " +
                            $"radius={(span.Start+span.End).Length*.5:F1}m degree={graph.Degree(arm.A)}/{graph.Degree(arm.B)} " +
                            $"dry={DryDelivery(graph,arm,arm.A):F1}/{DryDelivery(graph,arm,arm.B):F1}m");
                    }
                    if(!ServedBridge(survey,out expected))continue;
                    found=true;break;
                }
                Check(found,"no served four-lane bridge on the current campaign map");
                int key=site.Key;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                // A surveyed crossing may sit well beyond the opening frame.
                // Keep the archived city-centre pixels unchanged for its gate check.
                var targetCentre=(expected.Start+expected.End)*.5;
                var cameraAt=targetCentre.Length<180?site.Location:site.Offset(
                    new Vector2((float)targetCentre.X,(float)targetCentre.Y)*CityViewTerrain.TownMetresPerCityMetre);
                nav.BeginTownView(cameraAt,ppt*2.35f,app.CalendarDay);
                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==key && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque && demo.Streets.Plan.Era==5,"daylight bridges "+key,90);
                app.SetFieldSaveTestPause(false);
                await Frames(48);
                var owner=demo.Streets.Site;
                var plan=demo.Streets.Plan;
                var g=plan.City.Graph;
                Check(ServedBridge(plan,out var deck),"active road sheet lost its bridge");
                Check((deck.Start-expected.Start).Length<.02 && (deck.End-expected.End).Length<.02,
                    "the bridge moved between the map and the street");
                var crossing=g.Edges[deck.Edge];
                Shot("mouths-"+key);
                WriteCase(owner,plan);
                File.WriteAllBytes(Path.Combine(Folder,"graph-"+key+".bin"),g.Encode());
                Vector2 Metres(CityPoint p)=>new Vector2((float)p.X,(float)p.Y)*CityViewTerrain.TownMetresPerCityMetre;
                Vector2 Screen(CityPoint p)
                {
                    nav.TryProjectLocationToScreen(owner.Offset(Metres(p)),out var pixel);
                    return new Vector2(pixel.x,cam.pixelHeight-pixel.y);
                }
                int[] degree=new int[g.Nodes.Count];
                var island=Enumerable.Range(0,g.Nodes.Count).ToArray();
                int Group(int i)
                {
                    while(island[i]!=i)i=island[i]=island[island[i]];
                    return i;
                }
                foreach(var e in g.Edges)
                    if(e.Alive && e.Class!=StreetClass.Rail)
                    {
                        degree[e.A]++;degree[e.B]++;
                        island[Group(e.A)]=Group(e.B);
                    }
                var pixels=g.Nodes.Select(n=>Screen(n.P)).ToArray();
                int Nearest(int x,int y)
                {
                    var target=new Vector2(x*cam.pixelWidth/1600f,y*cam.pixelHeight/900f);
                    return Enumerable.Range(0,pixels.Length).Where(i=>degree[i]>0)
                        .OrderBy(i=>(pixels[i]-target).sqrMagnitude).First();
                }
                bool archived=((deck.Start+deck.End)*.5-new CityPoint(135,-49)).Length<1 &&
                    g.FindNode(new CityPoint(231.72,34.69),.1)>=0;
                int near=archived?Nearest(920,520):crossing.A,far=archived?Nearest(1295,732):crossing.B;
                Report($"MOUTHS #{owner.Key} E{plan.Era} population={plan.Population} edges={g.Edges.Count} bridges={plan.Layout.Bridges.Count} screen={cam.pixelWidth}x{cam.pixelHeight} near={near}:{g.P(near)} far={far}:{g.P(far)}");
                using(var file=new StreamWriter(Path.Combine(Folder,"audit-"+key+".tsv")))
                {
                    file.WriteLine("id\tclass\tera\tbridge\tgroup\ta\tb\tx0\ty0\tx1\ty1\tdegree0\tdegree1\talive\tpx0\tpy0\tpx1\tpy1\thalf");
                    foreach(var e in g.Edges)
                    {
                        var a=g.PA(e);var z=g.PB(e);var p=pixels[e.A];var q=pixels[e.B];
                        file.WriteLine(FormattableString.Invariant($"{e.Id}\t{e.Class}\t{e.Era}\t{e.Bridge}\t{Group(e.A)}\t{e.A}\t{e.B}\t{a.X:R}\t{a.Y:R}\t{z.X:R}\t{z.Y:R}\t{degree[e.A]}\t{degree[e.B]}\t{e.Alive}\t{p.x:R}\t{p.y:R}\t{q.x:R}\t{q.y:R}\t{g.PavedHalfWidth(e.Class):R}"));
                        if(e.Alive && (e.A==near || e.A==far || e.B==near || e.B==far))
                            Report($"LANDING #{e.Id} {e.Class} E{e.Era} {e.A}:{a} -> {e.B}:{z} degree={degree[e.A]}/{degree[e.B]} bridge={e.Bridge}");
                    }
                }
                using(var file=new StreamWriter(Path.Combine(Folder,"bridges-"+key+".tsv")))
                {
                    file.WriteLine("id\tclass\tkind\tbays\tx0\ty0\tx1\ty1\tux\tuy\tlength\twet\thalf\trise\tmarine");
                    foreach(var d in plan.Layout.Bridges)
                        file.WriteLine(FormattableString.Invariant($"{d.Edge}\t{d.Class}\t{d.Kind}\t{d.Bays}\t{d.Start.X:R}\t{d.Start.Y:R}\t{d.End.X:R}\t{d.End.Y:R}\t{d.Axis.X:R}\t{d.Axis.Y:R}\t{d.Length:R}\t{d.WaterLength:R}\t{d.Half:R}\t{d.Rise:R}\t{d.Marine}"));
                }
                using(var plots=new StreamWriter(Path.Combine(Folder,"plots-"+key+".tsv")))
                using(var sites=new StreamWriter(Path.Combine(Folder,"buildings-"+key+".tsv")))
                {
                    sites.WriteLine("kind\tx\ty\tux\tuy\twidth\tdepth\tlandmark\tcontract\tworks\tconstruction\tpx\tpy");
                    foreach(var b in plan.Layout.Lots.SelectMany(l=>l.Buildings).Concat(plan.Layout.Facilities).Distinct())
                    {
                        plots.WriteLine(b.Kind+"\t"+string.Join("\t",b.Footprint.Select(q=>FormattableString.Invariant($"{q.X:R}\t{q.Y:R}"))));
                        var p=Screen(b.Centre);
                        sites.WriteLine(FormattableString.Invariant($"{b.Kind}\t{b.Centre.X:R}\t{b.Centre.Y:R}\t{b.Axis.X:R}\t{b.Axis.Y:R}\t{b.Width:R}\t{b.Depth:R}\t{b.Landmark}\t{b.ContractIndex}\t{b.DistrictWorks}\t{b.Construction}\t{p.x:R}\t{p.y:R}"));
                    }
                }
                using(var file=new StreamWriter(Path.Combine(Folder,"walls-"+key+".tsv")))
                {
                    file.WriteLine("era\ttype\tx\ty\tpx\tpy");
                    void Mark(int era,string type,CityPoint q)
                    {
                        var p=Screen(q);
                        file.WriteLine(FormattableString.Invariant($"{era}\t{type}\t{q.X:R}\t{q.Y:R}\t{p.x:R}\t{p.y:R}"));
                    }
                    foreach(var wall in plan.City.Walls)
                    {
                        foreach(var q in wall.Gates)Mark(wall.Era,wall.Demolished?"former":"gate",q);
                        if(wall.RingStreet!=null)foreach(var q in wall.RingStreet)Mark(wall.Era,"ring",q);
                    }
                    foreach(var gate in plan.Layout.PreservedGates)Mark(plan.Era,"heritage",gate.Position);
                    if(plan.City.Station is CityPoint stop)Mark(plan.Era,"station",stop);
                }
                var ground=((ICityRoadSurvey)plan.City.Site.Terrain).StreetGround;
                var sea=ground as ICityCoastalGround;
                using(var chart=new BinaryWriter(File.Create(Path.Combine(Folder,"coast-"+key+".bin"))))
                {
                    const int radius=420;
                    chart.Write(radius);
                    for(int y=-radius;y<=radius;y++)
                    for(int x=-radius;x<=radius;x++)
                        chart.Write((byte)(ground.IsWater(x,y)?(sea?.IsSea(x,y)==true?1:3):ground.IsSteep(x,y)?2:0));
                }
                var centre=(deck.Start+deck.End)*.5;
                const int size=1280;
                var raster=CityMapRaster.Render(plan.City,plan.Layout,size,205,true,windowCentre:centre);
                var tex=new Texture2D(size,size,TextureFormat.RGBA32,false,false);
                try
                {
                    tex.LoadRawTextureData(raster);tex.Apply();
                    File.WriteAllBytes(Path.Combine(Folder,"mouths-map.png"),tex.EncodeToPNG());
                }
                finally {UnityEngine.Object.Destroy(tex);}
                foreach(int node in new[]{near,far})
                {
                    var mouth=archived?g.P(node):node==near?deck.Start:deck.End;
                    await CentreOn(owner.Offset(Metres(mouth)),ppt*8);
                    await Wait(()=>demo.Streets?.Site?.Key==owner.Key && demo.Streets.Paved &&
                        demo.Streets.DeckCount>0,"surveyed bridge on street mesh",60);
                    await Frames(48);
                    Shot(node==near?"mouths-near":"mouths-far");
                }
                await CentreOn(owner.Location,ppt*13);
                await Frames(48);
                Shot("mouths-centre");

                // Anchor on surveyed places, not generation-order edge IDs.
                // A delivery must reach each end by car without ever taking
                // a walking lane. Both ring roads still carry the bridge.
                Check(crossing.Alive && crossing.Bridge && crossing.Class==StreetClass.Arterial &&
                    deck.Half==g.PavedHalfWidth(StreetClass.Arterial),"the bridge itself lost its lanes");
                foreach(int bank in new[]{crossing.A,crossing.B})
                {
                    double reach=DryDelivery(g,crossing,bank);
                    Check(reach>40 && degree[bank]>=2 && degree[bank]<=3 &&
                        Group(crossing.A)==Group(crossing.B),"no drivable two-sided landing");
                    Report($"DELIVERY bank={bank} metres={reach:F2} degree={degree[bank]} bridge={deck.Edge}");
                }
                if(!archived)return;
                // Retain the exact gate and delivery checks on the original
                // campaign sheet when those historical locations still exist.
                void Delivery(int at)
                {
                    int previous=-1;
                    double length=0;
                    while(at!=crossing.A && at!=crossing.B)
                    {
                        var streets=g.Nodes[at].Edges.Select(id=>g.Edges[id]).Where(e=>
                            e.Alive && e.Id!=previous && e.Class!=StreetClass.Lane).ToArray();
                        Check(streets.Length==1 && streets[0].Class==StreetClass.Street && !streets[0].Bridge,
                            "expected a local delivery street at "+g.P(at));
                        var road=streets[0];
                        previous=road.Id;
                        length+=(g.PA(road)-g.PB(road)).Length;
                        Check(length<100,"delivery route left the bridge district");
                        at=road.A==at?road.B:road.A;
                    }
                    Check(length>40 && g.Nodes[at].Edges.Count(id=>g.Edges[id].Alive &&
                        g.Edges[id].Class==StreetClass.Arterial)==3,"quay or delivery street missing");
                    Report($"DELIVERY bank={at} metres={length:F2} width={2*g.PavedHalfWidth(StreetClass.Street):F2} bridge={deck.Edge}");
                }
                Delivery(near);Delivery(far);
                int coastalGate=g.FindNode(new CityPoint(231.72,34.69),.1);
                Check(coastalGate>=0 && g.Degree(coastalGate)==2 && g.Nodes[coastalGate].Edges.Count(id=>g.Edges[id].Alive &&
                    g.Edges[id].Class==StreetClass.Arterial && g.Edges[id].Era==2)==2,
                    "old waterfront gate must retain the two original ring segments alone");
            }
            finally
            {
                site=original;CityMapLayer.PreviewEra=previousEra;app.World.Day=originalDay;
                app.SetFieldSaveTestPause(false);
            }
        }
    }
}
#endif
