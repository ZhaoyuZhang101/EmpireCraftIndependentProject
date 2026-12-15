#if UNITY_EDITOR
using System;
using System.Linq;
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
                int valid=0;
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
                    if(access.Structures>=8)valid++;
                }
                Check(valid==2,"steep upland sites have roads but no viable neighbourhoods");
            }
            finally{CityMapLayer.PreviewEra=-1;}
        }
    }
}
#endif
