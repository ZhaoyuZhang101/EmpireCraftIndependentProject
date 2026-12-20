// -cityMode Boulevards / BoulevardLegacy. Measure actual modern arterials
// where old walled streets round the head of a narrow creek.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // Preserve the exact pre-expansion coastal district even when a
        // new campaign assigns the same key to an inland settlement.
        static async Task CheckCurtain66()
        {
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"),false);
            var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
            site=catalog.Sites.Single(s=>s.Key==66);
            int old=CityMapLayer.PreviewEra;
            CityMapLayer.PreviewEra=2;
            try
            {
                float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                await CentreOn(site.Location,ppt*6);
                await Wait(()=>demo.CityMaps?.StreetPlan(site.Key)!=null && demo.CityMaps.ShownEra(site.Key)==2 &&
                    demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Rings?.Count>0,"legacy curtain",90);
                var plan=demo.CityMaps.StreetPlan(site.Key);
                WriteCase(site,plan);
                var city=plan.City;var ground=city.Site.Terrain;
                var ring=demo.Streets.Rings.Single(r=>r.Rank==0);
                Check(city.Site.Form==CityForm.Radial && city.Core?.Count>120 && ring.Spans.Count>120 &&
                    ring.Portals.Count>0,"different town loaded at legacy coastal #66");
                int samples=0,wet=0;
                CityPoint focus=ring.Portals[0].Centre;
                foreach(var s in ring.Spans)
                {
                    int count=2*Math.Max(1,(int)Math.Ceiling(s.Length*2));
                    for(int i=0;i<=count;i++)
                    {
                        var at=CityPoint.Lerp(s.A,s.B,(double)i/count);
                        samples++;
                        if(!ground.IsWater(at.X,at.Y) && !ground.IsSteep(at.X,at.Y))continue;
                        if(wet++>=12)continue;
                        focus=at;
                        Report($"CURTAIN66 shore at={at} from={s.A} to={s.B} gate={s.Gate} section={s.Section} wet={ground.IsWater(at.X,at.Y)}");
                    }
                }
                Report($"CURTAIN66 core={city.Core.Count} spans={ring.Spans.Count} portals={ring.Portals.Count} samples={samples} obstructed={wet}");
                await CentreOn(site.Offset(new Vector2((float)focus.X,(float)focus.Y)),ppt*12);
                await Frames(24);
                Shot("legacy-curtain-66");
                Check(wet==0,"legacy #66 curtain crosses water or an occupied hillside");
            }
            finally{CityMapLayer.PreviewEra=old;}
        }

        static async Task CheckBoulevards(bool legacy)
        {
            if(legacy) await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"));
            var catalog=new TownSiteCatalog(demo.Empire);catalog.Refresh();
            int old=CityMapLayer.PreviewEra;
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            try
            {
                int straight=0,sharp=0,measured=0,narrow=0,photos=0;
                var candidates=new List<(int key,CityPoint at,double score)>();
                foreach(int key in new[]{4,5,27,53,28,66,51,38,15,25,55,16,12,70,6,33})
                {
                    site=catalog.Sites.FirstOrDefault(s=>s.Key==key);
                    if(site==null)continue;
                    await CentreOn(site.Location,93);
                    await Wait(()=>demo.CityMaps?.StreetPlan(key)!=null && demo.CityMaps.ShownEra(key)==5,"boulevard "+site.Name,75);
                    var plan=demo.CityMaps.StreetPlan(key);
                    WriteCase(site,plan);
                    var graph=plan.City.Graph;
                    int count=0,hard=0,hairpins=0,shortTips=0;
                    double maxAngle=0,maxScore=-1;
                    CityPoint at=default;
                    foreach(var wall in plan.City.Walls)
                    {
                        var loop=wall.RingStreet;
                        if(loop==null || loop.Count<3)continue;
                        double half=graph.PavedHalfWidth(StreetClass.Arterial);
                        for(int i=0;i<loop.Count;i++)
                        {
                            var a=loop[(i+loop.Count-1)%loop.Count];
                            var b=loop[i];var c=loop[(i+1)%loop.Count];
                            var d=b-a;var e=c-b;
                            if(d.Length<.12 || e.Length<.12)continue;
                            double rad=Math.Acos(Math.Clamp(CityPoint.Dot(d.Normalized,e.Normalized),-1,1));
                            double angle=rad*180/Math.PI;
                            double radius=(d.Length+e.Length)/(4*Math.Max(.0001,Math.Sin(.5*rad)));
                            double score=angle+Math.Min(2,half/radius)*35;
                            if(b.Length<demo.CityMaps.StreetRadius(key)*.9 && score>maxScore)
                            {maxScore=score;at=b;}
                            maxAngle=Math.Max(maxAngle,angle);
                            if(angle>32)hard++;
                            if(angle>25 && radius<half*1.35)hairpins++;
                            if(angle<12)straight++;
                            count++;
                        }
                    }
                    foreach(var e in graph.Edges)
                        if(e.Alive && e.Class>=StreetClass.Arterial && e.Class<StreetClass.Rail && !e.Bridge &&
                           (graph.Degree(e.A)==1 || graph.Degree(e.B)==1) &&
                           (graph.PB(e)-graph.PA(e)).Length<graph.PavedHalfWidth(e.Class)*1.52)shortTips++;
                    Report($"AVENUE {key} walls={plan.City.Walls.Count} vertices={count} gt32={hard} pinch={hairpins} max={maxAngle:F1} tips={shortTips} at={at} half={graph.PavedHalfWidth(StreetClass.Arterial):F2}");
                    sharp+=hard;narrow+=hairpins;measured+=count;
                    if(maxScore>0)candidates.Add((key,at,maxScore));
                }
                foreach(var sample in candidates.OrderByDescending(x=>x.score).Take(6))
                {
                    site=catalog.Sites.First(s=>s.Key==sample.key);
                    double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                    app.World.Day+=noon-Math.Floor(noon);
                    float ppt=Mathf.PI*2/app.World.Width/site.Scale;
                    var spot=site.Offset(new Vector2((float)sample.at.X,(float)sample.at.Y));
                    await CentreOn(spot,ppt*5);
                    await Wait(()=>demo.CityMaps?.StreetPlan(site.Key)!=null && demo.CityMaps.ShownEra(site.Key)==5 &&
                        demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"street view",90);
                    await Frames(82);
                    Shot("avenue-"+site.Key);
                    await CentreOn(spot,ppt*10);
                    await Frames(38);
                    Shot("bend-"+site.Key);photos++;
                }
                Report($"RINGS corners={measured} shallow={straight} gt32={sharp} tight={narrow} cameras={photos}");
                Check(measured>100 && photos>=3,"no modern waterfront avenues surveyed");
                Check(sharp<measured*.065 && narrow<measured*.023,
                    "real waterfront districts still exhibit clipped ends or acute bends");
            }
            finally{CityMapLayer.PreviewEra=old;}
        }
    }
}
#endif
