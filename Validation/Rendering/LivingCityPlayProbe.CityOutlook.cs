// Separate from CityYears. These are camera moves through the user's
// existing future plans, never measurements of naturally completed work.
#if ORBIS_CITY_PLAYER_TEST && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckCityOutlook()
        {
            app.SetFieldSaveTestPause(true);
            site=demo.FindSiteForCity(FilmOption("-seat",18));
            Check(site!=null && site.Scale>0,"missing camera site");
            int people=site.Population;
            int old=CityMapLayer.PreviewEra;
            float unit=(float)(2*Math.PI/app.World.Width/site.Scale);
            float capture=Time.captureDeltaTime;
            double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
            app.Simulation.Step((float)(noon-Math.Floor(noon)+1e-5));
            var frame=new Texture2D(view.width,view.height,TextureFormat.RGB24,false);
            int n=FilmOption("-frames",96);
            Report($"PREVIEW ONLY site={site.Name} key={site.Key} frames={n} per plan");
            try
            {
                for(int era=0;era<=5;era++)
                {
                    CityMapLayer.PreviewEra=era;
                    await CentreOn(site.Location,unit*2.4f);
                    await Wait(()=>demo.InStreets && demo.Streets.Site?.Key==site.Key && demo.Streets.Paved &&
                        demo.Streets.StreetsOpaque && demo.Streets.Plan.Era==era && demo.Streets.HousesDrawn>0,
                        "outlook "+era,150);
                    var street=demo.Streets;
                    var blocks=street.Plan.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
                    var aim=blocks.Where(b=>b.Centre.Length>34 && b.Centre.Length<(era<2?205:490))
                        .OrderByDescending(b=>b.Storeys).ThenBy(b=>Math.Abs(b.Centre.Length-(era==0?65:era==1?170:245)))
                        .FirstOrDefault();
                    var centre=aim==null?Vector2.zero:new Vector2((float)aim.Centre.X,(float)aim.Centre.Y);
                    Report($"OUTLOOK {era} buildings={blocks.Length} streets={street.Plan.City.Graph.Edges.Count(e=>e.Alive)} height={blocks.Max(b=>b.Storeys)} at={centre}");
                    await Frames(30);
                    void RecordPlanting(string viewName)
                    {
                        var plots=street.Plan.Layout.Courtyards;
                        string counts=string.Join(",",plots.GroupBy(g=>g.Kind).Select(g=>$"{g.Key}={g.Count()}"));
                        Report($"GARDEN {viewName}-{era} planned={plots.Count} roots={plots.Sum(g=>g.TreeCount)} visible={street.PlantedCourtsDrawn} trees={street.PlantedTreesDrawn} {counts}");
                    }
                    RecordPlanting("plan");
                    Shot($"plan-{era}");
                    await CentreOn(site.Location,unit*(era<=1?.98f:era<=3?.45f:.28f));
                    await Frames(36);
                    Shot($"chart-{era}");
                    await CentreOn(site.Location,unit*2.4f);
                    await Wait(()=>street.Paved && street.StreetsOpaque && street.HousesDrawn>0 &&
                        street.Plan.Era==era,"return to street",120);
                    await Frames(22);
                    float close=era==0?10f:era==1?7.8f:era==5?4.3f:6f;
                    Time.captureDeltaTime=1f/25;
                    // Only the lens moves. At slow readback rates even a short
                    // unpaused shot can cross a census tick on a fast clock.
                    for(int k=0;k<n+1;k++)
                    {
                        float a=Mathf.SmoothStep(0,1,Mathf.Clamp01((float)k/Math.Max(1,n-1)));
                        var at=site.Offset(centre*a);
                        nav.BeginTownView(at,unit*Mathf.Lerp(2.4f,close,a),app.CalendarDay);
                        await Frames(1);
                        if(k==0)continue;
                        Check(street.Site?.Key==site.Key && street.Plan?.Era==era && street.StreetsOpaque,"lost street "+era+" frame "+k);
                        var previous=RenderTexture.active;
                        try
                        {
                            RenderTexture.active=view;
                            frame.ReadPixels(new Rect(0,0,view.width,view.height),0,0,false);
                            frame.Apply(false);
                            File.WriteAllBytes(Path.Combine(Folder,$"preview-{era}-{k-1:D3}.jpg"),frame.EncodeToJPG(96));
                        }
                        finally{RenderTexture.active=previous;}
                    }
                    Time.captureDeltaTime=capture;
                    RecordPlanting("quarter");
                    Shot($"quarter-{era}");
                    Check(site.Population==people && demo.Empire.Month==0,
                        $"camera preview changed census: {people}->{site.Population} month={demo.Empire.Month}");
                }
            }
            finally
            {
                Time.captureDeltaTime=capture;
                CityMapLayer.PreviewEra=old;
                UnityEngine.Object.Destroy(frame);
            }
        }
    }
}
#endif
