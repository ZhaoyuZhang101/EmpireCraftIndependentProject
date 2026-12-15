#if UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;
using EC = EmpireCraft.Core;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // The two steepest coastal basins of the rail atlas. Capture actual
        // altitude and grade, separately from the slope vote of the city grid.
        static async Task CheckValleys()
        {
            app.SetFieldSaveTestPause(true);
            CityMapLayer.PreviewEra=5;
            var map=demo.Empire.Map;
            try
            {
                int valid=0,totalWet=0,totalRoads=0;
                foreach(int key in new[]{58,59})
                {
                    site=demo.FindSiteForCity(key);
                    Check(site!=null,"mountain town absent "+key);
                    double day=.52-site.Location.Longitude/(Math.PI*2)-app.CalendarDay;
                    app.World.Day+=day-Math.Floor(day);
                    float unit=Mathf.PI*2/map.Width/site.Scale;
                    await CentreOn(site.Location,unit*1.71f);
                    await Wait(()=>demo.CityMaps?.StreetPlan(key)?.Era==5,"valley street plan",120);
                    await Frames(80);
                    var access=demo.CityMaps.Access(key);
                    var plan=demo.CityMaps.StreetPlan(key);
                    int centre=site.Tile;
                    Report($"BASIN {site.Key} {site.Name} tile={centre} elevation={map.Elevation[centre]} homes={access.Structures} edges={plan.City.Graph.Edges.Count(e=>e.Alive)} rail={access.Railway!=null}");
                    for(int y=3;y>=-3;y--)
                    {
                        string row="";
                        for(int x=-3;x<=3;x++)
                        {
                            int t=map.Index((centre%map.Width+x+map.Width)%map.Width,Math.Clamp(centre/map.Width+y,0,map.Height-1));
                            row+=map.Water[t]!=WaterKind.Land?"       ~~":$" {map.Elevation[t]-map.Elevation[centre],5}/{EC.SettlementGround.RoadGrade(map,centre,t)*100,3:F1}";
                        }
                        Report(row);
                    }
                    WriteCase(site,plan);
                    Shot($"valley-{key}");
                    var banks=((ICityRoadSurvey)plan.City.Site.Terrain).StreetGround;
                    const int radius=640;
                    using(var file=new BinaryWriter(File.Create(Path.Combine(Folder,$"coast-{key}.bin"))))
                    {
                        file.Write(radius);
                        for(int y=-radius;y<=radius;y++)
                        for(int x=-radius;x<=radius;x++)
                            file.Write((byte)(banks.IsWater(x,y) ? banks is ICityCoastalGround o && o.IsSea(x,y)?1:3 : banks.IsSteep(x,y)?2:0));
                    }
                    int wet=0,links=0,samples=0;
                    var g=plan.City.Graph;
                    foreach(var edge in g.Edges)
                    {
                        if(!edge.Alive || edge.Class==StreetClass.Rail)continue;
                        links++;
                        var a=g.PA(edge);var b=g.PB(edge);
                        int count=Math.Max(1,(int)Math.Ceiling((b-a).Length/.75));
                        for(int j=0;j<=count;j++)
                        {
                            var q=CityPoint.Lerp(a,b,(double)j/count);samples++;
                            if(!banks.IsWater(q.X,q.Y) || plan.Layout.BridgeHeight(q)>0)continue;
                            if(wet++<15)Report($"WET {key}:{edge.Id} E{edge.Era} {edge.Class} {a}->{b} at={q} deck={edge.Bridge}");
                            break;
                        }
                    }
                    totalWet+=wet;totalRoads+=links;
                    var rings=plan.City.Walls.Where(w=>w.Era>=2).Select(w=>w.RingStreet).ToArray();
                    Check(rings.Length>0,"missing the original basin streets in "+key);
                    for(int i=0;i<rings.Length;i++)
                    {
                        var outer=rings[i];
                        Check(outer!=null && outer.Count>=3,"empty basin ring "+key);
                        for(int j=0;j<i;j++)
                        {
                            var inner=rings[j];
                            foreach(var point in inner)
                                Check(CityGeometry.Contains(outer,point),"basin core escaped the later wall "+key);
                            for(int a=0;a<outer.Count;a++)
                            for(int b=0;b<inner.Count;b++)
                            {
                                var p=outer[a];var q=outer[(a+1)%outer.Count];
                                var u=inner[b];var w=inner[(b+1)%inner.Count];
                                Check(!CityGeometry.Intersect(p,q,u,w,out _,out _) &&
                                    CityGeometry.SegmentDistance(p,u,w,out _)>1 &&
                                    CityGeometry.SegmentDistance(u,p,q,out _)>1,"overlapping waterfront rings "+key);
                            }
                        }
                    }
                    Report($"BANK {key} roads={links} rings={rings.Length} samples={samples} unsupported={wet}");
                    await CentreOn(site.Location,unit);
                    await Frames(28);Shot($"valley-{key}-area");
                    await CentreOn(site.Location,unit*2.35f);
                    await Frames(48);Shot($"valley-{key}-street");
                    if(access.Structures>=8)valid++;
                }
                Check(totalRoads>100 && totalWet==0,"an approach reached unbridged water in a coastal basin");
                Check(valid==2,"steep upland sites have roads but no viable neighbourhoods");
            }
            finally{CityMapLayer.PreviewEra=-1;}
        }
    }
}
#endif
