#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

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
                    foreach(var neighbour in sheets)
                    {
                        if(!neighbour.Site.Village || !neighbour.Plan.City.Site.UnwalledVillage)continue;
                        CityPoint Local(CityPoint point)
                        {
                            var q=sheet.Site.LocalMetres(neighbour.Site.Offset(new Vector2((float)point.X,(float)point.Y)));
                            return new CityPoint(q.x,q.y);
                        }
                        var graph=neighbour.Plan.City.Graph;
                        foreach(var road in graph.Edges)
                        {
                            if(!road.Alive || road.Class>=StreetClass.Expressway)continue;
                            var u=Local(graph.PA(road));var v=Local(graph.PB(road));
                            bool hits=ring.Blocks(u,v,0,null);
                            bool crossing=CityGeometry.Contains(ring.Wall.Outline,u)!=CityGeometry.Contains(ring.Wall.Outline,v);
                            if(!crossing && !hits)continue;
                            bool watches=ring.Blocks(u,v,15,null);
                            rural++;
                            if(hits || !watches)missed++;
                            Report($"  VILLAGE {neighbour.Site.Key} -> {sheet.Site.Key} route {road.Id} {road.Class} {u} to {v} day={!hits} night={watches}");
                        }
                    }
                    if(missed>0)failed++;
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
            Check(failed==0,"missing twin district, displaced joint or unusable internal road");
        }
    }
}
#endif
