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
