#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EC=EmpireCraft.Core;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        internal void ReportEnclosure(Action<string> log)
        {
            void District(LivingCitySurface n)
            {
                var l=n.plan.Layout;
                var c=n.plan.City;
                var left=n.frame.Ground(new Vector2(118,Screen.height-692),0);
                var point=new CityPoint(left.x,left.z);
                int hits=0,yards=0,baseHits=0;
                foreach(var lot in l.Lots)
                {
                    if(lot.Buildings.Count==0)continue;
                    var near=CityGeometry.Centroid(lot.Outline);
                    bool wall=CityLayout.OnWall(c,lot.Outline);
                    if(wall)yards++;
                    foreach(var b in lot.Buildings)if(CityLayout.OnWall(c,b.Footprint))hits++;
                    if((near-point).Length<36)log($"LOT {n.site.Key} zone={lot.Zone} at={near} w={wall} building={string.Join(",",lot.Buildings.Select(b=>b.Kind))}");
                }
                foreach(var ground in l.Ground)if(CityLayout.OnWall(c,ground))baseHits++;
                if(l.Lots.Any(q=>q.Buildings.Count!=0 && CityLayout.OnWall(c,q.Outline)) || hits!=0 || baseHits!=0)
                    throw new InvalidOperationException($"cross-wall paving {n.site.Key} buildings={hits}, yards={yards}, base={baseHits}");
                log($"SEAM site={n.site.Key} near={point} housing={hits} yards={yards} base={baseHits} ground={l.Ground.Count} lots={l.Lots.Count}");
                foreach(var w in c.Walls.Where(w=>!w.Demolished))
                {
                    double gap=1e9;
                    var closest=default(CityPoint);
                    for(int i=0;i<w.Outline.Count;i++)
                    {
                        var a=w.Outline[i];var b=w.Outline[(i+1)%w.Outline.Count];
                        double d=CityGeometry.SegmentDistance(point,a,b,out var t);
                        if(d<gap){gap=d;closest=CityPoint.Lerp(a,b,t);}
                    }
                    log($"WALL {n.site.Key} {closest} d={gap:F1} year={w.Era}");
                }
            }
            District(this);
            foreach(var n in adjoining)if(n.drawing)District(n);
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckCountry()
        {
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(demo.Empire);
            catalogue.Refresh();
            var towns=catalogue.Sites;
            Report($"SETTLEMENTS surveyed={towns.Count} rural={towns.Count(s=>s.Village)} farming={towns.Count(s=>s.Village && s.Rural!=null && EC.LivelihoodSystem.Of(s.Rural)==EC.LivelihoodSystem.Farm)}");
            async Task<LivingCitySurface> Enter(TownSite town,int era,float ppm,string label)
            {
                site=town;
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                // Set the local observation hour without advancing a paid
                // shift. Only explicit calendar steps should clear ground.
                app.World.Day+=noon-Math.Floor(noon);
                if(Mode!="Country")
                {
                    var measured=demo.DevelopmentAt(site.Key);
                    measured.DevelopmentDay=app.CalendarDay;
                    Report($"BEFORE {site.Key} day={app.World.Day:F5} clock={app.CalendarDay:F5} orders={measured.Cropland?.ReadyCount} workers={measured.FieldHands}");
                }
                CityMapLayer.PreviewEra=era;
                var scale=Mathf.PI*2/app.World.Width/site.Scale;
                await CentreOn(site.Location,scale*ppm);
                await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Paved &&
                    demo.Streets.StreetsOpaque,"country "+site.Key,70);
                await Frames(75);
                if(!demo.InStreets || demo.Streets.Site.Key!=site.Key || !demo.Streets.StreetsOpaque)
                {
                    await CentreOn(site.Location,scale*ppm);
                    await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.StreetsOpaque &&
                        demo.Streets.Plan!=null,"country settle "+site.Key,50);
                }
                var v=demo.Streets;
                Shot(label);
                v.ReportEnclosure(Report);
                Report($"COUNTRY {label} key={site.Key} {site.Name} era={v.Plan.Era} population={site.Population} layoutPop={v.Plan.Population} rural={site.RuralStage} neighbours={v.AdjacentSites} walls={v.Plan.City.Walls.Count(w=>!w.Demolished)} fields={v.Plan.Layout.Lots.Count(l=>l.Zone==CityZone.Field)} buildings={v.Plan.Layout.Lots.Sum(l=>l.Buildings.Count)}");
                foreach(var n in catalogue.Sites.Where(n=>n.Key!=town.Key).OrderBy(s=>site.LocalMetres(s.Location).magnitude).Take(5))
                {
                    var other=demo.CityMaps.StreetPlan(n.Key);
                    Report($"   near={n.Key} {n.Name} trade={n.Rural?.trade} local={site.LocalMetres(n.Location)} era={other?.Era} walls={other?.City.Walls.Count(w=>!w.Demolished)} fields={other?.Layout.Lots.Count(l=>l.Zone==CityZone.Field)}");
                }
                return v;
            }
            if(Mode=="Country")await Enter(towns.First(s=>s.Key==5),1,4.2f,"banks");
            TownSite farm=towns.FirstOrDefault(s=>s.Key==-11 && EC.LivelihoodSystem.Of(s.Rural)==EC.LivelihoodSystem.Farm)
                ??towns.Where(s=>s.Village && EC.LivelihoodSystem.Of(s.Rural)==EC.LivelihoodSystem.Farm && s.RuralStage<=1)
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
            if(Mode!="Country")
            {
                // The geography of a new campaign can change. Inspect the
                // registered fields of existing villages before choosing one.
                var growers=towns.Where(s=>s.Village && s.RuralStage<=2 &&
                    EC.LivelihoodSystem.Of(s.Rural)==EC.LivelihoodSystem.Farm).OrderBy(s=>s.Key).ToArray();
                await Wait(()=>growers.All(s=>demo.DevelopmentAt(s.Key)?.Cropland!=null),"campaign fields",125);
                var trees=new System.Collections.Generic.List<FlatTreeInstance>();
                var rocks=new System.Collections.Generic.List<SurfaceStone>();
                int best=0;
                foreach(var s in growers)
                {
                    var holding=demo.DevelopmentAt(s.Key).Cropland;
                    FlatPhysicalTrees.CollectNear(app.World,s.Location.Longitude,s.Location.Latitude,325*s.Scale,trees);
                    FlatPhysicalTrees.CollectStones(app.World,s.Location.Longitude,s.Location.Latitude,325*s.Scale,rocks);
                    bool In(double lon,double lat)=>holding.Plots.Any(z=>z.Contains(holding.Chart.Local(lon,lat)));
                    int trunks=trees.Count(t=>In(t.Longitude,t.Latitude));
                    int resources=rocks.Where(t=>In(t.Longitude,t.Latitude)).Sum(t=>t.Units);
                    double size=holding.Plots.Sum(z=>z.Area);
                    Report($"FIND {s.Key} {s.Name} plots={holding.Plots.Count} area={size:F0} wood={trunks} stone={resources}");
                    if(size<650 || holding.Plots.Count<3 || trunks==0 || resources==0 && Mode=="Clearing")continue;
                    int early=trees.Count(t=>holding.Plots.Take(3).Any(z=>z.Contains(holding.Chart.Local(t.Longitude,t.Latitude))));
                    int rank=Math.Min(8,trunks)*10+Math.Min(resources,4)*3+(s.RuralStage<=1?15:0)+(early>0?30:0);
                    if(rank>best){farm=s;best=rank;}
                }
                Check(best>0,"no working village includes the required harvest");
            }
            var view=await Enter(farm,-1,5.2f,"agrarian");
            var fields=view.Plan.Layout.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
            double area=fields.Sum(l=>Math.Abs(CityGeometry.SignedArea(l.Outline)));
            int occupied=view.Plan.Layout.Lots.Sum(l=>l.Buildings.Count);
            var wallCount=view.Plan.City.Walls.Count(w=>!w.Demolished);
            Report($"VILLAGE fields={fields.Length} cultivated={area:F0}m2 houses={occupied} rings={wallCount}");
            Check(wallCount==0 && occupied>=2 && fields.Length>=3 && area>650,
                "agricultural village received urban walls or lacks farmland");
            if(Mode=="Clearing"){await CheckClearing(farm);return;}
            if(Mode=="FarmFilm"){await FieldFilm(farm);return;}
            if(Mode=="FarmCalendar"){await FarmCampaign(farm);return;}
            var atField=CityGeometry.Centroid(fields.OrderByDescending(l=>Math.Abs(CityGeometry.SignedArea(l.Outline))).First().Outline);
            await CentreOn(site.Offset(new Vector2((float)atField.X,(float)atField.Y)),Mathf.PI*2/app.World.Width/site.Scale*14);
            await Frames(25);
            Shot("harvest");
        }
    }
}
#endif
