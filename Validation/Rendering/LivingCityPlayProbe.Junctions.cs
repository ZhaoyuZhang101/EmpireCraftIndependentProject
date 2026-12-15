// Copy beside LivingCityPlayProbe.cs, then run -cityMode Junctions.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class TownRoadNetwork
    {
        internal IEnumerable<(int a,int b,TownMapRoad strip,bool paid)> ValidationApproaches()
        {
            foreach(var l in links)
                if(l.Open && !l.Building && l.Road.HasPath)yield return (l.A.Key,l.B.Key,l.Road,true);
            foreach(var pair in junctions)
                foreach(var road in pair.Value.Surfaces)yield return (pair.Key.Item1,pair.Key.Item2,road,false);
        }
    }

    internal sealed partial class LivingCitySurface
    {
        internal LivingCitySurface ValidationSheet(int key)
        {
            if(site.Key==key)return this;
            return adjoining.Find(n=>n.site.Key==key && n.drawing);
        }

        internal bool ValidationJoined(CityStreetJoin join) => Array.IndexOf(surveyed,join)>=0;

        internal CityStreetPaving ValidationBake(CityPoint point) =>
            CityStreetPaving.Bake(plan.City,plan.Layout,point,72,surveyed,site.Key);
    }

    internal sealed partial class CityStreetPaving
    {
        // Inspect the baked triangles, independent of the terrain material,
        // road colour, shadows, agents and anti-aliasing on the camera pass.
        internal int ValidationRoad(CityPoint point)
        {
            float x=(float)point.X,z=(float)point.Y;
            static float Side(Vector3 p,Vector3 q,float x,float z)=>
                (q.x-p.x)*(z-p.z)-(q.z-p.z)*(x-p.x);
            for(int i=0;i<bridgeIndex;i+=3)
            {
                int k=triangles[i];
                var a=vertices[k];
                if(a.y<RoadY-.0001f)continue;
                var b=vertices[triangles[i+1]];
                var c=vertices[triangles[i+2]];
                if(x<Mathf.Min(a.x,Mathf.Min(b.x,c.x)) || x>Mathf.Max(a.x,Mathf.Max(b.x,c.x)) ||
                    z<Mathf.Min(a.z,Mathf.Min(b.z,c.z)) || z>Mathf.Max(a.z,Mathf.Max(b.z,c.z)))continue;
                if(Side(a,b,x,z)>1e-5f || Side(b,c,x,z)>1e-5f || Side(c,a,x,z)>1e-5f)continue;
                return a.y>RoadY+.0001f || b.y>RoadY+.0001f || c.y>RoadY+.0001f ? 2 : 1;
            }
            return 0;
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static partial void TryAdditionalSuite(string name,ref Task test)
        {
            if(name=="Junctions")test=CheckStreetJunctions();
            if(name=="Crowd")test=CheckJunctionCrowd();
            if(name=="Planting")test=CheckStreetPlanting();
        }

        static void CheckSurfacePair(LivingCitySurface view,TownMapRoad road)
        {
            var join=road.StreetJoin;
            Check(join!=null,"no survey");
            var a=view.ValidationSheet(join.A);
            var b=view.ValidationSheet(join.B);
            Check(a!=null && b!=null && a.ValidationJoined(join) && b.ValidationJoined(join),
                "joint not shared by both visible street meshes");
            var p=a.Site.LocalMetres(road.At(.5f));
            var local=new CityPoint(p.x,p.y);
            var first=a.ValidationBake(local);
            var second=b.ValidationBake(join.IntoB.Apply(local));
            int gaps=0,kerb=0,overlap=0,samples=0;
            for(int j=0;j<=80;j++)
            {
                var pos=a.Site.LocalMetres(road.At(j/80f));
                var heading=(a.Site.LocalMetres(road.At((j+.15f)/80f))-a.Site.LocalMetres(road.At((j-.15f)/80f))).normalized;
                var dir=new CityPoint(heading.x,heading.y);
                for(int i=-2;i<=2;i++)
                {
                    var q=new CityPoint(pos.x,pos.y)+dir.Perp*(i*.275*join.HalfA);
                    int one=first.ValidationRoad(q),two=second.ValidationRoad(join.IntoB.Apply(q));
                    if(one==0 && two==0)gaps++;
                    if(one==2 || two==2)kerb++;
                    if(one==1 && two==1)overlap++;
                    samples++;
                }
            }
            Report($"BED {join.A}/{join.B} E{join.Era} native={a.JoinedSpans}/{b.JoinedSpans} " +
                $"samples={samples} gaps={gaps} blockedByKerb={kerb} overlap={overlap}");
            Check(first.JoinedSpans>0 && gaps==0 && kerb==0,"pavement gap or blocked carriageway");
        }

        static async Task CheckStreetJunctions()
        {
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var delta=catalogue.Sites.Where(s=>s.Scale>0 && site.LocalMetres(s.Location).magnitude<500)
                .OrderBy(s=>s.Key).ToDictionary(s=>s.Key);
            var centre=site.Offset(new Vector2(98,-126));
            var dam=delta[55];
            CityMapLayer.PreviewEra=4;
            await CentreOn(centre,61);
            await Wait(()=>delta.Values.Count(s=>demo.CityMaps?.ShownEra(s.Key)==Math.Max(CityViewBuilder.EraOf(s),4))>=4,
                "delta 4",50);
            await Frames(142);
            await CentreOn(centre,61);
            await CentreOn(dam.Location,72);
            await Frames(110);
            var reference=demo.Roads.Links.First(l=>(l.A.Key==55 && l.B.Key==-11)||(l.B.Key==55 && l.A.Key==-11));
            Report($"LOOK {nav.PixelsPerTile}, orientation={nav.StreetTilt}, dam at {dam.LocalMetres(nav.ChartCentre)}");
            var all=demo.Roads.ValidationApproaches()
                .Where(j=>delta.ContainsKey(j.a) && delta.ContainsKey(j.b)).ToArray();
            Report($"INVENTORY {all.Length}");
            foreach(var j in all)
            {
                var ctr=dam.LocalMetres(j.strip.At(.5f));
                var d=dam.LocalMetres(j.strip.At(1))-dam.LocalMetres(j.strip.At(0));
                Report($"LINK {j.a}/{j.b} paid={j.paid} centre={ctr:F2} vector={d:F2} length={j.strip.TotalLength/dam.Scale:F2}");
            }
            await CentreOn(reference.Road.At(.5f),694.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.AdjacentSites>0,"survey focus",35);
            await Frames(85);
            Check(demo.InStreets && demo.Streets.Paved,"missing surveyed street surfaces");
            var image=Shot("approach",true);
            var view=demo.Streets;
            var frame=view.Frame;
            var focus=view.Site;
            Vector2 Screen(PlanetLocation loc)
            {
                var pos=focus.LocalMetres(loc);
                return frame.Screen(new Vector3(pos.x,.056f,pos.y));
            }
            string Description(int key,PlanetLocation loc)
            {
                var plan=demo.CityMaps.StreetPlan(key);
                if(!delta.TryGetValue(key,out var s) || plan==null)return key+" other";
                var g=plan.City.Graph;
                var v=s.LocalMetres(loc);
                var p=new CityPoint(v.x,v.y);
                var e=g.Edges.Where(r=>r.Alive && r.Class!=StreetClass.Rail)
                    .OrderBy(r=>CityGeometry.SegmentDistance(p,g.PA(r),g.PB(r),out _)).First();
                var gap=CityGeometry.SegmentDistance(p,g.PA(e),g.PB(e),out var where);
                return $"{s.Name} {v:F2} {e.Class}#{e.Id} half={g.PavedHalfWidth(e.Class):F2} t={where:F3} " +
                    $"gap={gap:F3}deg={g.Degree(e.A)}/{g.Degree(e.B)} bearing={(g.PB(e)-g.PA(e)).Normalized.X:F2},{(g.PB(e)-g.PA(e)).Normalized.Y:F2}";
            }
            Report($"CAM focus={focus.Key} scale={focus.Scale:E4} adjacent={view.AdjacentSites} ppm={frame.PixelsPerMetre:F3}");
            var pixel=new Vector2(cam.pixelWidth*.5f,cam.pixelHeight*.5f);
            var candidates=demo.Roads.ValidationApproaches()
                .Where(p=>delta.ContainsKey(p.a) || delta.ContainsKey(p.b))
                .Select(j=>(j,distance:Enumerable.Range(0,33).Min(i=>Vector2.Distance(pixel,Screen(j.strip.At(i/32f))))))
                .OrderBy(p=>p.distance).ToArray();
            foreach(var item in candidates.Take(10))
            {
                var j=item.j;
                var road=j.strip;
                var lr=road.StripAt(road.SurveyRows/2);
                double span=TownRoadNetwork.Separation(lr.left,lr.right)/focus.Scale;
                Report($"SEAM {j.a}/{j.b} paid={j.paid} style={road.Style} d={item.distance:F1}px span={span:F2}m " +
                    $"len={road.TotalLength/focus.Scale:F2}m path={Screen(road.At(0)):F1} {Screen(road.At(.5f)):F1} {Screen(road.At(1)):F1}");
                Report(Description(j.a,road.At(0))+" -> "+Description(j.b,road.At(1)));
                var join=road.StreetJoin;
                if(join!=null && delta.ContainsKey(j.a))
                {
                    Report($"JOIN {j.a}/{j.b} E{join.Era} {join.Kind} halves={join.HalfA:F2}/{join.HalfB:F2}m segments={join.PathA.Length-1}");
                    Check(!road.CrossesParcels(delta[j.a],join.Left) && road.HasContinuousGround(),"widening through terrain or facade");
                    if(delta.TryGetValue(j.b,out var peer))Check(!road.CrossesParcels(peer,join.Right),"right facade overlap");
                }
            }
            Check(candidates.Length>0 && candidates[0].distance<25,"photo site did not match");
            var hit=candidates[0].j;
            var overlay=(MeshRenderer)typeof(TownMapRoad).GetField("renderer",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(hit.strip);
            Check(overlay,"road not projected");
            bool was=overlay.enabled;
            Color32[] bare;
            try
            {
                overlay.enabled=false;
                bare=Shot("without-map-ribbon",true);
            }
            finally { overlay.enabled=was; }
            int changed=0, count=0,peak=0;
            for(int i=1;i<80;i++)
            {
                var road=hit.strip;
                float p=i/80f;
                Vector2 at=Screen(road.At(p));
                var dir=(Screen(road.At(p+.002f))-Screen(road.At(p-.002f))).normalized;
                for(int offset=-6;offset<=6;offset++)
                {
                    var sample=at+new Vector2(dir.y,-dir.x)*offset;
                    if(!cam.pixelRect.Contains(sample))continue;
                    int index=(int)sample.x+(int)sample.y*cam.pixelWidth;
                    var a=image[index];var b=bare[index];
                    int d=Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
                    if(d>20)changed++;
                    peak=Math.Max(peak,d);
                    count++;
                }
            }
            Report($"RIBBON {hit.a}/{hit.b} changed={changed}/{count} channelSumMax={peak}");
            Check(hit.strip.StreetJoin is { HalfA: >=4.5 } && hit.strip.Style==TownMapRoad.SurfaceStyle.UrbanCollector,
                "street classification/width lost at a funded road");
            CheckSurfacePair(view,hit.strip);
            Check(count>=900 && changed<=count/100,"a terrain ribbon still fills the space between two clipped street sheets");
        }
    }
}
#endif
