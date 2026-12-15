#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using Orbis.Planet;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckFieldRoads()
        {
            await RestoreCampaign(Environment.GetEnvironmentVariable("ORBIS_QA_SLOT"));
            app.SetFieldSaveTestPause(true);
            var catalogue=new TownSiteCatalog(demo.Empire);catalogue.Refresh();
            CityMapLayer.PreviewEra=-1;
            int failed=0,plots=0,studied=0;
            foreach(var pair in new[]{(15,38),(2,25),(25,50),(38,70),(-11,55)})
            {
                site=catalogue.Sites.First(s=>s.Key==pair.Item1);
                var other=catalogue.Sites.First(s=>s.Key==pair.Item2);
                double noon=.5-site.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                float unit=Mathf.PI*2/app.World.Width/site.Scale;
                var mid=site.Offset(site.LocalMetres(other.Location)*.5f);
                await CentreOn(mid,unit*4.2f);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"street",80);
                await Frames(118);
                var group=demo.Streets.PortalDistricts().ToArray();
                string label=$"land-{pair.Item1}-{pair.Item2}";
                Shot(label);
                foreach(var owner in group)
                {
                    var fields=owner.Plan.Layout.Lots.Where(l=>l.Zone==CityZone.Field).ToArray();
                    if(owner.Site.Village && owner.Plan.City.Site.Trade==CountryTrade.Grain)
                    {
                        Report($"PLOTS {owner.Site.Key} count={fields.Length} area={fields.Sum(a=>Math.Abs(CityGeometry.SignedArea(a.Outline))):F1}");
                        Check(fields.Length>0,"farm village lost its last plot");
                    }
                    foreach(var lot in fields)
                    {
                        plots++;
                        var shape=lot.Outline.ToArray();
                        CityPoint Local(PlanetLocation loc)=>PortalLocal(owner.Site,loc);
                        void Clash(string kind,CityPoint a,CityPoint b,double width)
                        {
                            if(!CityGeometry.TouchesParcel(a,b,width+.40,shape))return;
                            if(failed++<145)
                                Report($"CONFLICT {owner.Site.Key} land={shape[0]}/{shape[2]} vs {kind} {a}-{b} width={width:F1}");
                        }
                        foreach(var n in group)
                        {
                            CityPoint Here(CityPoint p)=>owner==n?p:Local(n.Site.Offset(new Vector2((float)p.X,(float)p.Y)));
                            var g=n.Plan.City.Graph;
                            double scale=n.Site.Scale/owner.Site.Scale;
                            foreach(var e in g.Edges)
                            {
                                if(!e.Alive)continue;
                                studied++;
                                Clash($"street {n.Site.Key} #{e.Id}",Here(g.PA(e)),Here(g.PB(e)),g.PavedHalfWidth(e.Class)*scale);
                            }
                            foreach(var w in n.Rings)
                            foreach(var line in w.Spans)
                                Clash($"wall {n.Site.Key}",Here(line.A),Here(line.B),CityLayout.WallClearance(w.Wall)*scale);
                        }
                        foreach(var e in demo.Roads.Links.Where(l=>l.Open && !l.Building))
                        {
                            var r=e.Road;
                            var prev=Local(r.At(0));
                            for(int j=1;j<r.SurveyRows;j++)
                            {
                                var line=r.StripAt(j);
                                var u=Local(line.left);var v=Local(line.right);
                                var p=(u+v)*.5;
                                Clash($"road {e.A.Key}/{e.B.Key}",prev,p,(u-v).Length*.5);
                                prev=p;
                            }
                        }
                    }
                }
                var hall=group.FirstOrDefault(z=>z.Site.Key==site.Key);
                var join=hall?.Rings.SelectMany(z=>z.Wall.Twins).FirstOrDefault(t=>t.OtherKey==other.Key);
                Report($"FARMS {label} survey={string.Join(",",group.Select(x=>x.Site.Key))} inspected={studied} plots={plots} conflicts={failed}");
                if(join!=null)
                {
                    await CentreOn(site.Offset(new Vector2((float)join.Centre.X,(float)join.Centre.Y)),unit*18);
                    await Frames(52);
                    Shot(label+"-gate");
                }
            }
            Check(plots>0 && studied>0 && failed==0,"farm reserves cut through walks, portals or walls");
        }
    }
}
#endif
