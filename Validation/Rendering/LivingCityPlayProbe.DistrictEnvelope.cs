#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using EmpireCraft.Core;
using Orbis.Planet;

namespace Orbis.Flat
{
    public sealed partial class TownMapRoad
    {
        internal (int pending,int overlapped) SurveyCounts()
        {
            int count=0,overlap=0;
            if(surveyMask!=null)
                for(int i=1;i<surveyMask.Length;i++)
                {
                    if(surveyMask[i]==0)continue;
                    count++;
                    if(stripMask[i]!=0 || rows[i].Distance<=length*builtProgress)overlap++;
                }
            return(count,overlap);
        }

        internal string TraceDoor(TownSite site,CityStreetAccess access)
        {
            if(access==null||rows.Length<2)return "-";
            CityPoint Local(PlanetLocation p)
            {
                var q=site.LocalMetres(p);return new CityPoint(q.x,q.y);
            }
            var a=Local(rows[0].Center);
            for(int i=1;i<rows.Length;i++)
            {
                var b=Local(rows[i].Center);
                double r=tileAngle*Math.Max(rows[i-1].HalfTiles,rows[i].HalfTiles)/site.Scale+.12;
                string block=access.Parcels.Blocked(a,b,r)?"lot":access.Curtains?.Blocked(a,b,r)==true?"wall":
                    access.Crops?.Blocked(a,b,r+CityLayout.FieldVerge)==true?"field":null;
                if(block!=null)return $"{block} {a.X:F0},{a.Y:F0}..{b.X:F0},{b.Y:F0} r{r:F2}";
                a=b;
            }
            return "clear";
        }
    }

    internal sealed partial class TownRoadNetwork
    {
        internal string DoorReport(Link link)
        {
            var a=link.RejectedA;var b=link.RejectedB;
            var tiles=link.Construction?.Tiles??link.Plan?.tiles.ToArray();
            if(tiles==null)return "no plan";
            var (line,_,_)=Approach(link,tiles,a,b);
            float w=RegionalHalfWidth(link.A,link.B,true,a,b);
            using var road=new TownMapRoad(root,map,line,angle,null,tiles,w,empireCorridor:link.Plan!=null);
            var others=new List<(TownSite site,CityStreetAccess access)>();
            StreetMaps?.Surroundings(road.At(.5f),road.TotalLength*.5+angle,others);
            string intruders=string.Join(" ",others.Where(z=>z.site.Key!=link.A.Key && z.site.Key!=link.B.Key &&
                road.CrossesParcels(z.site,z.access)).Select(z=>$"#{z.site.Key} {road.TraceDoor(z.site,z.access)}"));
            return $"obstacles={intruders} tiles={tiles.Length} points={line.Length} gates={a?.MeasuredGates}/{b?.MeasuredGates} " +
                $"ground={road.HasContinuousGround()} A={road.TraceDoor(link.A,a)} B={road.TraceDoor(link.B,b)} " +
                $"head={string.Join(" ",line.Take(6).Select(p=>link.A.LocalMetres(p).ToString("F0")))}";
        }
    }

    public static partial class LivingCityPlayProbe
    {
        // Validate the geometry that was actually published by the map
        // worker, independently projecting its corners back to game tiles.
        static async Task CheckDistrictEnvelope()
        {
            RegionalCamera();
            var world=site.City.World;
            var map=world.Map;
            var sites=demo.ChartSites.Where(s=>s.Scale>0 && s.City!=null).ToArray();
            var capitals=sites.Where(s=>!s.Village).OrderByDescending(s=>s.District?.ProvinceCount??0).ThenBy(s=>s.Key).ToArray();
            Check(capitals.Length>1 && capitals.All(s=>s.District!=null),"no administrative surveys");
            var ledger=new HashSet<int>();
            float min=float.PositiveInfinity;
            foreach(var s in sites)
            {
                int pid=map.NaturalProvinces.ProvinceAt(s.Tile);
                if(s.Rural?.fort!=true)
                    Check(pid>0 && ledger.Add(pid) && world.TileCity[s.Tile]==s.City.Id,"duplicate or detached civil seat at "+s.Name);
                Check(s.District!=null && Math.Abs(s.Scale*map.Width/(2*Math.PI)-DistrictFootprint.TilesPerMetre(map))<1e-8,"different metre "+s.Name);
                if(!s.Village)
                    foreach(var b in capitals)if(b.Key!=s.Key)min=Math.Min(min,world.Distance(s.Tile,b.Tile));
            }
            Report($"DISTRICTS cities={capitals.Length} rural={sites.Length-capitals.Length} civil={ledger.Count} min={min:F2} tiles");
            Check(min>=8.5,"founders too close");
            int plots=0,homes=0,walls=0,roads=0,errors=0,oversize=0,ramps=0,obsolete=0,obstructions=0,pending=0;
            var first=capitals[0];
            var sample=new List<(TownSite Town,int Era)>();
            for(int era=0;era<=5;era++)sample.Add((first,era));
            foreach(var c in capitals.Where(s=>s!=first).OrderBy(s=>s.City.Tiles.Count).Take(3))
            {sample.Add((c,0));sample.Add((c,5));}
            foreach(var v in sites.Where(s=>s.Village && s.Rural?.fort!=true).Take(5))sample.Add((v,1));
            foreach(var (target,stage) in sample)
            {
                site=target;
                int era=CityMapLayer.PreviewEra=Math.Max(stage,CityViewBuilder.EraOf(site));
                float zoom=era==0||site.Village?1320:era<=2?630:era==3?340:185;
                await CentreOn(site.Location,zoom);
                await Wait(()=>demo.CityMaps?.ShownEra(site.Key)==era &&
                    demo.CityMaps.StreetPlan(site.Key)?.Era==era,"district "+site.Key+" era "+era,60);
                await Frames(12);
                var plan=demo.CityMaps.StreetPlan(site.Key);
                var graph=plan.City.Graph;
                int buildings=0,fields=0,edges=0,misses=0;
                double max=0,core=0;
                CityBuilding far=null;
                void Point(CityPoint p,string kind)
                {
                    var loc=site.Offset(new Vector2((float)p.X,(float)p.Y));
                    int x=Math.Clamp((int)(PlanetCoordinateSystem.MapU(loc)*map.Width),0,map.Width-1);
                    int y=Math.Clamp((int)(PlanetCoordinateSystem.MapV(loc)*map.Height),0,map.Height-1);
                    int tile=map.Index(x,y);
                    if(world.TileCity[tile]!=site.City.Id)
                    {
                        if(misses++<5)Report($"OUTSIDE site={site.Key} era={era} {kind} at {p.X:F2},{p.Y:F2} -> {x}/{y} owner={world.TileCity[tile]}");
                        errors++;
                    }
                }
                void Line(CityPoint a,CityPoint b,string kind)
                {
                    int count=Math.Max(1,(int)Math.Ceiling(CityPoint.Distance(a,b)/3));
                    for(int i=0;i<=count;i++)Point(CityPoint.Lerp(a,b,i/(double)count),kind);
                }
                void Rim(IReadOnlyList<CityPoint> polygon,string kind)
                {
                    if(polygon==null)return;
                    for(int i=0;i<polygon.Count;i++)Line(polygon[i],polygon[(i+1)%polygon.Count],kind);
                }
                foreach(var edge in graph.Edges)
                {
                    if(!edge.Alive)continue;
                    var pa=graph.PA(edge);var pb=graph.PB(edge);
                    Line(pa,pb,"street");
                    double len=CityPoint.Distance(pa,pb);
                    if(len>.001)
                    {
                        var n=new CityPoint(pa.Y-pb.Y,pb.X-pa.X)*(graph.PavedHalfWidth(edge.Class)/len);
                        Line(pa+n,pb+n,"left kerb"); Line(pa-n,pb-n,"right kerb");
                    }
                    edges++; roads++;
                }
                foreach(var wall in plan.City.Walls)
                {
                    if(wall.Demolished)continue;
                    Rim(wall.Outline,"wall"); walls++;
                }
                foreach(var lot in plan.Layout.Lots)
                    if(lot.Zone==CityZone.Field){Rim(lot.Outline,"farm");fields++;plots++;}
                foreach(var house in plan.Layout.Lots.SelectMany(l=>l.Buildings).Concat(plan.Layout.Facilities).Distinct())
                {
                    Point(house.Centre,"building"); Rim(house.Footprint,"building");
                    double dist=CityPoint.Distance(house.Centre,plan.City.Site.Centre);
                    if(dist>max){max=dist;far=house;}
                    if(house.Facility==null && house.Kind!=CityBuildingKind.Watchtower)core=Math.Max(core,dist);
                    buildings++;homes++;
                }
                if(far!=null)Report($"FARTHEST {site.Key} age={era} kind={far.Kind} at={far.Centre.X:F1},{far.Centre.Y:F1} facility={far.Facility!=null} tower={plan.Layout.CountryPost!=null} urban={core*2*DistrictFootprint.TilesPerMetre(map):F3}");
                foreach(var l in demo.Roads.Links)
                {
                    bool firstEnd=l.A.Key==site.Key;
                    if(!firstEnd && l.B.Key!=site.Key || l.Road.SurveyRows<2)continue;
                    var active=firstEnd?l.AccessA:l.AccessB;
                    var rejected=firstEnd?l.RejectedA:l.RejectedB;
                    var entry=site.LocalMetres(l.Road.At(firstEnd?0:1));
                    double peak=0;
                    for(int i=0;i<l.Road.SurveyRows;i++)
                    {
                        var cut=l.Road.StripAt(i);
                        double metres=Vector2.Distance(site.LocalMetres(cut.left),site.LocalMetres(cut.right));
                        peak=Math.Max(peak,metres);
                    }
                    Report($"PORT {site.Key} age={era} to={(firstEnd?l.B:l.A).Key} built={l.Road.BuiltProgress:F3} printed={l.Road.IsPrinted} accepted={active!=null} rejected={rejected!=null} entry={entry} maxWidth={peak:F2}m");
                    var guide=l.Road.SurveyCounts();
                    Check(guide.overlapped==0 && (guide.pending==0 || l.Building && !l.Open && active!=null && rejected==null),
                        "Unfinished corridors share the paid surface mask or have no survey.");
                    pending+=guide.pending;
                    var actual=demo.CityMaps.Access(site.Key);
                    if(rejected!=null)
                    {
                        Report("REJECTED "+demo.Roads.DoorReport(l));
                        obsolete++;
                    }
                    if(actual!=null && l.Road.CrossesParcels(site,actual))
                    {
                        Report("CONFLICT "+l.Road.TraceDoor(site,actual));
                        obstructions++;
                    }
                    ramps++;
                    if(peak>23.2)oversize++;
                }
                Check(plan.City.Hamlets.Count==0,"unregistered satellites");
                Report($"ENVELOPE {site.Name} #{site.Key} {site.City.Id} e={era} people={plan.Population} provinces={site.District.ProvinceCount} roads={edges} buildings={buildings} fields={fields} span={max*2*DistrictFootprint.TilesPerMetre(map):F3} errors={misses}");
                if(target==first || site.Village && target==sample.First(k=>k.Town.Village).Town || !site.Village && era==5)
                    Shot($"district-{site.Key}-age-{era}");
                Check(buildings>0 && edges>0,"empty settlement "+site.Key+" era "+era);
            }
            Report($"PUBLISHED {sample.Count} districts, {roads} roads, {homes} buildings, {walls} walls, {plots} farms, {errors} outside");
            Report($"CONNECTIONS samples={ramps} oversize={oversize} stale={obsolete} collisions={obstructions} workRows={pending}");
            Check(ramps>0 && oversize==0,"regional road is wider than the broadest mitred trunk");
            Check(obsolete==0 && obstructions==0,"obsolete or blocked approach retained");
            Check(pending>0,"No visual distinction between active survey and uncommissioned routes.");
            Check(plots>0 && walls>0 && roads>0 && homes>0 && errors==0,"published district envelope");
        }
    }
}
#endif
