#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckCoastalDistrict(bool walk)
        {
            var original=site;
            var previous=CityMapLayer.PreviewEra;
            var day=app.World.Day;
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            float angle=Mathf.PI*2/app.World.Width;
            async Task Focus(PlanetLocation at,float ppm)
            {
                await CentreOn(at,angle/site.Scale*ppm);
                await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque && demo.Streets.Plan?.Era==5,"coastal streets "+site.Key,75);
                await Frames(30);
            }
            try
            {
                if(!walk){await CheckCoastalCaps(Focus);return;}
                var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
                foreach(var target in catalog.Sites.Where(s=>!s.Village && s.Scale>0)
                    .OrderByDescending(s=>s.RiverScore).ThenByDescending(s=>s.Population).ThenBy(s=>s.Key))
                {
                    site=target;
                    await CentreOn(target.Location,angle/target.Scale*1.1f);
                    await Wait(()=>demo.CityMaps?.StreetPlan(target.Key)?.Era==5,"shore survey "+target.Key,75);
                    var plan=demo.CityMaps.StreetPlan(target.Key);
                    if(!FindCoastalWalk(plan,out int gate,out _))continue;
                    var p=plan.City.Graph.P(gate);
                    double noon=.5-site.Location.Longitude/(2*System.Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-System.Math.Floor(noon);
                    await Focus(target.Offset(new Vector2((float)p.X,(float)p.Y)),8);
                    await Wait(()=>demo.Streets.RoutedPaths>0 && demo.Streets.ResidentCount>0,"active coastal walkers",55);
                    CheckCoastalWalk();
                    Shot("coastal-walk-street");
                    return;
                }
                Check(false,"no occupied seafront lane or collector in the campaign");
            }
            finally{site=original;CityMapLayer.PreviewEra=previous;app.World.Day=day;}
        }

        static bool FindCoastalWalk(CityViewResult plan,out int gate,out int landing)
        {
            var city=plan.City;var g=city.Graph;
            gate=landing=-1;
            double best=double.MaxValue;
            foreach(var n in g.Nodes)
            {
                if(g.Degree(n.Id)!=3 || city.Field.WaterDistanceAt(n.P)>105)continue;
                var roads=n.Edges.Select(i=>g.Edges[i]).Where(e=>e.Alive && !e.Bridge).ToArray();
                if(roads.Length!=3 || roads.Count(e=>e.Class==StreetClass.Arterial)!=2)continue;
                var lane=roads.FirstOrDefault(e=>e.Class<=StreetClass.Street);
                if(lane==null)continue;
                int to=lane.A==n.Id?lane.B:lane.A;
                if(g.Degree(to)!=3 || (n.P-g.P(to)).Length>120)continue;
                var arms=g.Nodes[to].Edges.Select(i=>g.Edges[i]).Where(e=>e.Alive).ToArray();
                if(arms.Any(e=>e.Bridge || e.Class>StreetClass.Street) || arms.All(e=>e.Class!=StreetClass.Lane))continue;
                double score=arms.Count(e=>e.Class!=StreetClass.Lane)*5000+city.Field.WaterDistanceAt(n.P)+n.P.Length*.08;
                if(score>=best)continue;
                best=score;gate=n.Id;landing=to;
            }
            return gate>=0;
        }

        // This entrance is not a dead end. The footpath curves both ways
        // between the old gate and the bay in the archived crowd scenario.
        static void CheckCoastalWalk()
        {
            var view=demo.Streets;
            var plan=view.Plan;
            WriteCase(view.Site,plan);
            var g=plan.City.Graph;
            int gate=g.FindNode(new CityPoint(4.09,16.80),.12),landing=g.FindNode(new CityPoint(5.99,24.61),.12);
            bool archived=view.Site.Key==55 && gate>=0 && landing>=0;
            Check((archived || FindCoastalWalk(plan,out gate,out landing)) &&
                g.Degree(gate)==3 && g.Degree(landing)==3 && g.Connected(gate,landing),
                "lost a walking junction on the seafront");
            var paths=g.Nodes[landing].Edges.Select(i=>g.Edges[i]).Where(e=>e.Alive).ToArray();
            int avenues=g.Nodes[gate].Edges.Count(i=>g.Edges[i].Alive && g.Edges[i].Class==StreetClass.Arterial);
            Report($"SEA WALK two-way {string.Join(",",paths.Select(e=>e.Id+"="+e.Class))} ring={avenues}");
            Check(paths.All(e=>!e.Bridge && (archived?e.Class==StreetClass.Lane:e.Class<=StreetClass.Street)) &&
                paths.Any(e=>e.Class==StreetClass.Lane) && avenues==2,
                "a full avenue stub still covers a seafront lane");
            // Test the real two-way A* edges after water, deck and kerb
            // clipping. Two nearby but disconnected paths are not a route.
            var links=new Dictionary<Vector2,List<Vector2>>();
            void Connect(Vector2 a,Vector2 b)
            {
                if(!links.TryGetValue(a,out var next))links[a]=next=new();
                next.Add(b);
            }
            foreach(var (a,b) in view.ValidationPedestrianPaths.ValidationWalkEdges())
            {Connect(a,b);Connect(b,a);}
            var start=g.P(gate);var end=g.P(landing);
            var direction=(end-start).Normalized;
            var stop=end+direction*4;
            var seen=new HashSet<Vector2>();
            var queue=new Queue<Vector2>();
            foreach(var v in links.Keys)
                if((new CityPoint(v.x,v.y)-start).Length<=g.PavedHalfWidth(StreetClass.Arterial)+5 &&
                   CityPoint.Dot(new CityPoint(v.x,v.y)-start,direction)<g.PavedHalfWidth(StreetClass.Arterial))
                {seen.Add(v);queue.Enqueue(v);}
            int origins=seen.Count;
            while(queue.Count>0)
            {
                var here=queue.Dequeue();
                foreach(var next in links[here])if(seen.Add(next))queue.Enqueue(next);
            }
            bool connected=seen.Any(v=>(new CityPoint(v.x,v.y)-stop).Length<8 &&
                CityPoint.Dot(new CityPoint(v.x,v.y)-end,direction)>0);
            Report($"COAST WALK site={view.Site.Key} gate={start} landing={end} welded={links.Count} origins={origins} reachable={seen.Count}");
            using(var stream=new StreamWriter(Path.Combine(Folder,"shore-walk.tsv")))
            {
                stream.WriteLine("aX\taY\tbX\tbY\treachable");
                foreach(var (a,b) in view.ValidationPedestrianPaths.ValidationWalkEdges())
                    if(CityGeometry.SegmentDistance(new CityPoint(a.x,a.y),start,end,out _)<60 ||
                       CityGeometry.SegmentDistance(new CityPoint(b.x,b.y),start,end,out _)<60)
                        stream.WriteLine(System.FormattableString.Invariant($"{a.x:R}\t{a.y:R}\t{b.x:R}\t{b.y:R}\t{seen.Contains(a)}"));
            }
            File.WriteAllBytes(Path.Combine(Folder,"shore-roads.bin"),g.Encode());
            foreach(var e in paths)
                Report($"SHORE ARM #{e.Id} {g.PA(e)}->{g.PB(e)}");
            Check(origins>0 && connected && seen.Count>origins,"two-way pedestrian route lost at the shore");
            const int size=640;
            var map=CityMapRaster.Render(plan.City,plan.Layout,size,51,true,windowCentre:g.P(gate));
            var t=new Texture2D(size,size,TextureFormat.RGBA32,false,false);
            try
            {
                t.LoadRawTextureData(map);t.Apply();
                File.WriteAllBytes(Path.Combine(Folder,"coastal-walk-map.png"),t.EncodeToPNG());
            }
            finally {Object.Destroy(t);}
        }
    }
}
#endif
