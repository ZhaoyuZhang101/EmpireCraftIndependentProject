#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckCountry()
        {
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            var towns=catalogue.Sites;
            Report($"SETTLEMENTS surveyed={towns.Count} rural={towns.Count(s=>s.Village)} farming={towns.Count(s=>s.Rural?.trade==EC.LivelihoodSystem.Farm)}");
            async Task<LivingCitySurface> Enter(TownSite town,int era,float ppm,string label)
            {
                site=town;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                CityMapLayer.PreviewEra=era;
                var scale=Mathf.PI*2/app.World.Width/site.Scale;
                await CentreOn(site.Location,scale*ppm);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque,"country "+site.Key,70);
                var v=demo.Streets;
                await Frames(75);
                Shot(label);
                Report($"COUNTRY {label} key={site.Key} {site.Name} era={v.Plan.Era} population={site.Population} layoutPop={v.Plan.Population} rural={site.RuralStage} neighbours={v.AdjacentSites} walls={v.Plan.City.Walls.Count(w=>!w.Demolished)} fields={v.Plan.Layout.Lots.Count(l=>l.Zone==CityZone.Field)} buildings={v.Plan.Layout.Lots.Sum(l=>l.Buildings.Count)}");
                foreach(var n in catalogue.Sites.Where(n=>n.Key!=town.Key).OrderBy(s=>site.LocalMetres(s.Location).magnitude).Take(5))
                {
                    var other=demo.CityMaps.StreetPlan(n.Key);
                    Report($"   near={n.Key} {n.Name} trade={n.Rural?.trade} local={site.LocalMetres(n.Location)} era={other?.Era} walls={other?.City.Walls.Count(w=>!w.Demolished)} fields={other?.Layout.Lots.Count(l=>l.Zone==CityZone.Field)}");
                }
                return v;
            }
            await Enter(towns.First(s=>s.Key==5),1,4.2f,"banks");
            TownSite farm=towns.Where(s=>s.Village && s.Rural?.trade==EC.LivelihoodSystem.Farm && s.RuralStage<=1)
                .OrderByDescending(s=>towns.Where(t=>s.Key!=t.Key).Min(t=>s.LocalMetres(t.Location).sqrMagnitude)).FirstOrDefault();
            if(farm==null)
            {
                int width=app.World.Width;
                var centre=towns.First(t=>t.Key==5);
                int chosen=-1; float clearance=0;
                for(int tile=0;tile<app.World.Count;tile++)
                {
                    if(demo.Empire.CityAt(tile)!=centre.City || tile==centre.Tile ||
                        EC.RuralSettlementSystem.At(tile%width,tile/width)!=null ||
                        !EC.SettlementGround.TryFooting(app.World,tile,true,out var at))continue;
                    var p=new Orbis.Planet.PlanetLocation(at.Longitude,at.Latitude);
                    float d=towns.Min(t=>t.LocalMetres(p).magnitude);
                    if(d>clearance){clearance=d;chosen=tile;}
                }
                Check(chosen>=0,"no dry agricultural site");
                var rural=EC.RuralSettlementSystem.Add(chosen%width,chosen/width,false,1,false);
                rural.name="麦陂村";
                rural.trade=EC.LivelihoodSystem.Farm;
                rural.trade_manual=true;
                EC.ProvinceSettlementSystem.SetStage(rural,EC.SubordinateSettlementStage.Village);
                catalogue.Refresh();
                farm=catalogue.Sites.First(s=>s.Key==-rural.id);
                Report($"FIXTURE new village at {chosen} clearance={clearance:F1}");
                // Advance the production catalogue refresh, leaving the economy paused.
                await Frames(80);
            }
            var view=await Enter(farm,-1,5.2f,"agrarian");
            var fields=view.Plan.Layout.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
            double area=fields.Sum(l=>Math.Abs(CityGeometry.SignedArea(l.Outline)));
            int occupied=view.Plan.Layout.Lots.Sum(l=>l.Buildings.Count);
            var wallCount=view.Plan.City.Walls.Count(w=>!w.Demolished);
            Report($"VILLAGE fields={fields.Length} cultivated={area:F0}m2 houses={occupied} rings={wallCount}");
            Check(wallCount==0 && occupied>=2 && fields.Length>=3 && area>650,
                "agricultural village received urban walls or lacks farmland");
            var atField=CityGeometry.Centroid(fields.OrderByDescending(l=>Math.Abs(CityGeometry.SignedArea(l.Outline))).First().Outline);
            await CentreOn(site.Offset(new Vector2((float)atField.X,(float)atField.Y)),Mathf.PI*2/app.World.Width/site.Scale*14);
            await Frames(25);
            Shot("harvest");
        }
    }
}
#endif
