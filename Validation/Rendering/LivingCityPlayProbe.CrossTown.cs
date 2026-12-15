// Include alongside the main editor probe in a disposable validation project.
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
        static async Task CheckModernJunctions()
        {
            string fixture=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
            if(!string.IsNullOrEmpty(fixture))
            {
                await RestoreCampaign(fixture);
                site=demo.DemonstrationSite;
                app.SetFieldSaveTestPause(false);
            }
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var delta=catalogue.Sites.Where(s=>s.Scale>0 && site.LocalMetres(s.Location).magnitude<500)
                .OrderBy(s=>s.Key).ToDictionary(s=>s.Key);
            var centre=site.Offset(new Vector2(98,-126));
            var dam=delta[55];
            TownRoadNetwork.Link Source()=>demo.Roads.Links
                .FirstOrDefault(l=>(l.A.Key==55 && l.B.Key==-11)||(l.B.Key==55 && l.A.Key==-11));
            CityMapLayer.PreviewEra=5;
            await CentreOn(centre,61);
            await Wait(()=>delta.Values.Count(s=>demo.CityMaps?.ShownEra(s.Key)==5)>=4,
                "district E5",60);
            await Frames(142);
            await CentreOn(centre,61);
            Shot("modern-region");
            await CentreOn(dam.Location,72);
            await Frames(110);
            await Wait(()=>Source()?.Road.StreetJoin?.Era==5,
                "completed five-era connection",50);
            var target=Source().Road.At(.5f);
            await CentreOn(target,694.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.AdjacentSites>0 &&
                demo.Streets.ResidentCount>0 && Source()?.Road.StreetJoin is CityStreetJoin joint &&
                demo.Streets.ValidationSheet(joint.A)?.ValidationJoined(joint)==true &&
                demo.Streets.ValidationSheet(joint.B)?.ValidationJoined(joint)==true,"both E5 districts",50);
            await Frames(50);
            var view=demo.Streets;
            var street=Source().Road;
            var link=street.StreetJoin;
            Report($"MODERN E{link.Era} {link.A}/{link.B} focus={view.Site.Key} " +
                $"length={street.TotalLength/dam.Scale:F2} width={link.HalfB*2:F2} pieces={link.PathB.Length-1}");
            Shot("modern-streets");
            CheckSurfacePair(view,street);
            var paths=view.ValidationPortal(link);
            Report($"PAVEMENTS both={paths.count} imported={paths.imported} neighbours={paths.links}");
            Check(paths.count==2,"modern crossing has no continuous sidewalks");
            int suitable=0,painted=0;
            var all=demo.Roads.ValidationApproaches().Select(item=>item.strip)
                .Where(r=>r.StreetJoin?.Era==5).ToArray();
            foreach(var road in all)
            {
                var join=road.StreetJoin;
                foreach(int key in new[]{join.A,join.B})
                {
                    var sheet=view.ValidationSheet(key);
                    if(sheet==null || !sheet.ValidationJoined(join))continue;
                    var line=join.Path(key);
                    var p=key==join.A?line[0]:line[line.Length-1];
                    var dir=(key==join.A?line[1]-p:line[line.Length-2]-p).Normalized;
                    var g=sheet.Plan.City.Graph;
                    var e=g.Edges.FirstOrDefault(edge=>edge.Alive && edge.Class!=StreetClass.Rail &&
                        CityGeometry.SegmentDistance(p,g.PA(edge),g.PB(edge),out _)<=.03);
                    if(e==null || e.Class==StreetClass.Lane || e.Bridge)continue;
                    var u=(g.PB(e)-g.PA(e)).Normalized;
                    if(Math.Abs(CityPoint.Dot(u,dir))>.75)continue;
                    double a=CityPoint.Distance(g.PA(e),p),b=CityPoint.Distance(g.PB(e),p);
                    Report($"MOUTH {join.A}/{join.B} on {key} #{e.Id} {e.Class} arms={a:F2}/{b:F2}");
                    if(Math.Min(a,b)<.04 || Math.Max(a,b)<10)continue;
                    var mesh=sheet.ValidationBake(p);
                    int near=0;
                    foreach(var (x,y) in mesh.Crossings)
                    {
                        var q=(x+y)*.5;
                        if(Math.Abs(CityPoint.Dot(q-p,u.Perp))>.15 ||
                            Math.Abs(CityPoint.Dot((y-x).Normalized,u))>.03 ||
                            CityPoint.Distance(q,p)>18)continue;
                        near++;
                    }
                    suitable++;
                    if(near>0)painted++;
                    Report($"TEE {join.A}/{join.B} on {key} #{e.Id} {e.Class} arms={a:F2}/{b:F2} " +
                        $"mid-edge crosswalks={near}");
                }
            }
            await CentreOn(street.At(.95f),1450);
            await Frames(45);
            Shot("modern-mouth");
            await CentreOn(target,280);
            await Frames(60);
            Shot("modern-context");
            Report($"MODERN T paint={painted}/{suitable}");
            Check(suitable>=2 && painted>=2,"mid-block inlets need marked safe crossings on the actual streets");
        }
    }
}
#endif
