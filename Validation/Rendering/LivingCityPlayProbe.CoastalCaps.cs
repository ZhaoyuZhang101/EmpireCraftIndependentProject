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
    public static partial class LivingCityPlayProbe
    {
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
