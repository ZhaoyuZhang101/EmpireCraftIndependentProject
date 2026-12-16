// -cityMode BridgeMouths. Reproduce the daylight benchmark on a newly
// generated city. Record the exact graph as well as the inputs to its growth.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckBridgeMouths()
        {
            if(site.Key!=66)
            {
                var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
                site=catalog.Sites.First(s=>s.Key==66);
            }
            CityMapLayer.PreviewEra=5;
            try
            {
                app.SetFieldSaveTestPause(true);
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                nav.BeginTownView(site.Location,ppt*2.35f,app.CalendarDay);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==66 && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque && demo.Streets.Plan.Era==5,"66 daylight bridges",90);
                app.SetFieldSaveTestPause(false);
                await Frames(48);
                var owner=demo.Streets.Site;
                var plan=demo.Streets.Plan;
                var g=plan.City.Graph;
                Shot("mouths-66");
                WriteCase(owner,plan);
                File.WriteAllBytes(Path.Combine(Folder,"graph-66.bin"),g.Encode());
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
                int near=Nearest(920,520),far=Nearest(1295,732);
                Report($"MOUTHS #{owner.Key} E{plan.Era} population={plan.Population} edges={g.Edges.Count} bridges={plan.Layout.Bridges.Count} screen={cam.pixelWidth}x{cam.pixelHeight} near={near}:{g.P(near)} far={far}:{g.P(far)}");
                using(var file=new StreamWriter(Path.Combine(Folder,"audit-66.tsv")))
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
                using(var file=new StreamWriter(Path.Combine(Folder,"bridges-66.tsv")))
                {
                    file.WriteLine("id\tclass\tkind\tbays\tx0\ty0\tx1\ty1\tux\tuy\tlength\twet\thalf\trise\tmarine");
                    foreach(var d in plan.Layout.Bridges)
                        file.WriteLine(FormattableString.Invariant($"{d.Edge}\t{d.Class}\t{d.Kind}\t{d.Bays}\t{d.Start.X:R}\t{d.Start.Y:R}\t{d.End.X:R}\t{d.End.Y:R}\t{d.Axis.X:R}\t{d.Axis.Y:R}\t{d.Length:R}\t{d.WaterLength:R}\t{d.Half:R}\t{d.Rise:R}\t{d.Marine}"));
                }
                using(var plots=new StreamWriter(Path.Combine(Folder,"plots-66.tsv")))
                using(var sites=new StreamWriter(Path.Combine(Folder,"buildings-66.tsv")))
                {
                    sites.WriteLine("kind\tx\ty\tux\tuy\twidth\tdepth\tlandmark\tcontract\tworks\tconstruction\tpx\tpy");
                    foreach(var b in plan.Layout.Lots.SelectMany(l=>l.Buildings).Concat(plan.Layout.Facilities).Distinct())
                    {
                        plots.WriteLine(b.Kind+"\t"+string.Join("\t",b.Footprint.Select(q=>FormattableString.Invariant($"{q.X:R}\t{q.Y:R}"))));
                        var p=Screen(b.Centre);
                        sites.WriteLine(FormattableString.Invariant($"{b.Kind}\t{b.Centre.X:R}\t{b.Centre.Y:R}\t{b.Axis.X:R}\t{b.Axis.Y:R}\t{b.Width:R}\t{b.Depth:R}\t{b.Landmark}\t{b.ContractIndex}\t{b.DistrictWorks}\t{b.Construction}\t{p.x:R}\t{p.y:R}"));
                    }
                }
                using(var file=new StreamWriter(Path.Combine(Folder,"walls-66.tsv")))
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
                using(var chart=new BinaryWriter(File.Create(Path.Combine(Folder,"coast-66.bin"))))
                {
                    const int radius=420;
                    chart.Write(radius);
                    for(int y=-radius;y<=radius;y++)
                    for(int x=-radius;x<=radius;x++)
                        chart.Write((byte)(ground.IsWater(x,y)?(sea?.IsSea(x,y)==true?1:3):ground.IsSteep(x,y)?2:0));
                }
                var centre=(g.P(near)+g.P(far))*.5;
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
                    await CentreOn(owner.Offset(Metres(g.P(node))),ppt*8);
                    await Frames(48);
                    Shot(node==near?"mouths-near":"mouths-far");
                }
                await CentreOn(owner.Location,ppt*13);
                await Frames(48);
                Shot("mouths-centre");

                // Anchor on surveyed places, not generation-order edge IDs.
                // A delivery must reach each end by car without ever taking
                // a walking lane. Both ring roads still carry the bridge.
                var deck=plan.Layout.Bridges.Single(d=>
                    ((d.Start+d.End)*.5-new CityPoint(135,-49)).Length<1);
                var crossing=g.Edges[deck.Edge];
                Check(crossing.Alive && crossing.Bridge && crossing.Class==StreetClass.Arterial &&
                    deck.Half==g.PavedHalfWidth(StreetClass.Arterial),"the bridge itself lost its lanes");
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
            finally {CityMapLayer.PreviewEra=-1;app.SetFieldSaveTestPause(false);}
        }
    }
}
#endif
