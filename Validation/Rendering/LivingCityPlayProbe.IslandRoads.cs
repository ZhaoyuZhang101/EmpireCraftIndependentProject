#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        // The same island as RailDelta. Archive the physical ground on a
        // one-metre grid so a geometry failure can be reproduced off-line.
        static async Task CheckIslandRoads()
        {
            string path=Environment.GetEnvironmentVariable("ORBIS_DELTA_SLOT");
            if(!string.IsNullOrEmpty(path))await RestoreCampaign(path,false);
            CityMapLayer.PreviewEra=5;
            try
            {
                var mid=PlanetCoordinateSystem.FromMapUV(360.56/512,124.89/256);
                int[] keys={5,28,53};
                site=demo.FindSiteForCity(5);
                app.SetFieldSaveTestPause(true);
                double day=.43-mid.Longitude/(Math.PI*2)-app.CalendarDay;
                app.World.Day+=day-Math.Floor(day);
                await CentreOn(mid,71);
                await Wait(()=>keys.All(k=>demo.CityMaps?.Access(k)?.Era==5),"island access",125);
                await Frames(112);
                if(Mode=="IslandInk"){await StudyIslandInk(mid);return;}
                Shot("island-area");
                int unsupported=0,marine=0,streets=0,orphan=0,connected=0;
                foreach(int id in keys)
                {
                    var owner=demo.FindSiteForCity(id);
                    var view=demo.CityMaps.StreetPlan(id);
                    WriteCase(owner,view);
                    var town=view.City;
                    var g=town.Graph;
                    var buildings=view.Layout.Lots.SelectMany(l=>l.Buildings).ToArray();
                    var root=site.LocalMetres(owner.Location);
                    Report($"CITY {id} at={root} {view.Population}p {buildings.Length} homes {g.Edges.Count} links");
                    var banks=((ICityRoadSurvey)town.Site.Terrain).StreetGround;
                    const int radius=640;
                    using var writer=new BinaryWriter(File.Create(Path.Combine(Folder,"coast-"+id+".bin")));
                    writer.Write(radius);
                    for(int y=-radius;y<=radius;y++)
                    for(int x=-radius;x<=radius;x++)
                        writer.Write((byte)(banks.IsWater(x,y) ? banks is ICityCoastalGround o && o.IsSea(x,y)?1:3 : banks.IsSteep(x,y)?2:0));
                    var crew=view.Layout.Bridges;
                    double Access(CityPoint p)=>buildings.Select(b=>(b.Centre-p).Length).DefaultIfEmpty(9999).Min();
                    foreach(var d in crew)
                    {
                        if(d.Class==StreetClass.Rail)continue;
                        var link=g.Edges[d.Edge];
                        var a=g.PA(link);var b=g.PB(link);
                        Report($"SPAN {id}:{d.Edge} {d.Class} sea={d.Marine} water={d.WaterLength:F2} deck={d.Length:F2} {d.Start}->{d.End} road={a}->{b} arms={g.Degree(link.A)}:{g.Degree(link.B)} occupied={Access(a):F1}:{Access(b):F1}");
                        if(!d.Marine)continue;
                        marine++;
                        foreach(int n in new[]{link.A,link.B})
                            if(g.Degree(n)<2 && Access(g.P(n))>55)orphan++;
                    }
                    using var log=new StreamWriter(Path.Combine(Folder,"island-"+id+".tsv"));
                    foreach(var e in g.Edges)
                    {
                        if(!e.Alive || e.Class==StreetClass.Rail)continue;
                        streets++;
                        var a=g.PA(e);var b=g.PB(e);
                        var text=$"{id}:{e.Id} {e.Class} E{e.Era} {a}->{b} deg={g.Degree(e.A)}/{g.Degree(e.B)} deck={e.Bridge}";
                        log.WriteLine(text);
                        if(e.Class>=StreetClass.Arterial && (g.Degree(e.A)==1 || g.Degree(e.B)==1))
                            Report("TIP "+text);
                        for(double s=0;s<(b-a).Length;s+=.8)
                        {
                            var q=a+(b-a).Normalized*s;
                            if(!g.Water(q.X,q.Y) || view.Layout.BridgeHeight(q)>0)continue;
                            Report("WET "+text+" at="+q);unsupported++;break;
                        }
                    }
                    foreach(int k in keys)
                        if(k>id)
                        {
                            if(demo.Roads.LinkedStreet(id,k,out var note))connected++;
                            Report($"BETWEEN {id}-{k} "+demo.Roads.SurveyOf(owner,demo.FindSiteForCity(k))+note);
                        }
                }
                foreach(float level in new[]{52f,84f,109f})
                {
                    await CentreOn(mid,level);
                    await Frames(76);
                    Shot($"island-{level:F0}");
                }
                Report($"ISLAND edges={streets} wet={unsupported} marine={marine} orphan={orphan} through={connected}");
                Check(connected>=2,"a district on the continuous island is isolated from the street network");
                Check(streets>120 && unsupported==0 && orphan==0,"road enters water or sea bridge ends on a deserted skerry");
                if(Mode=="IslandStreets")await WalkIsland(keys);
            }
            finally { CityMapLayer.PreviewEra=-1; }
        }

        static async Task StudyIslandInk(PlanetLocation mid)
        {
            var clouds=app.GetComponentInChildren<UnityEngine.UIElements.UIDocument>().rootVisualElement.Q<UnityEngine.UIElements.Toggle>("clouds");
            bool setting=clouds.value;
            clouds.SetValueWithoutNotify(false);
            try
            {
                foreach(var ppt in new[]{71,47,75})
                {
                    await CentreOn(mid,ppt);await Frames(25);
                    var roads=demo.Roads.ValidationApproaches().Where(q=>!q.paid && q.strip.StreetJoin?.Era==5 &&
                        new[]{5,28,53}.Contains(q.a) && new[]{5,28,53}.Contains(q.b)).ToArray();
                    Check(roads.Length==3,"three paved connections expected");
                    var mat=nav.SurfaceMaterial;
                    float rain=mat.GetFloat("_FlatRain");
                    mat.SetFloat("_FlatRain",0);
                    var actual=Shot("district-"+ppt,true);
                    foreach(var r in roads)r.strip.ValidationMapInk.enabled=false;
                    var bare=Shot("district-"+ppt+"-bare",true);
                    int w=cam.pixelWidth,h=cam.pixelHeight;
                    foreach(var r in roads)
                    {
                        var ink=r.strip.ValidationMapInk;
                        ink.enabled=true;
                        var own=Shot(null,true);
                        int blue=0,off=0,body=0;
                        int first=-1;
                        var geom=ink.GetComponent<MeshFilter>().sharedMesh;
                        for(int i=0;i<own.Length;i++)
                        {
                            var a=bare[i];var b=own[i];
                            if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)<19)continue;
                            if(b.b>b.r+19 && b.b>b.g+8 && b.g<147){blue++;if(first<0)first=i;}
                            if(b.r>b.b+12 && b.g>b.b+15)body++;
                            if(!b.Equals(actual[i]))off++;
                        }
                        Report($"INK {ppt} {r.a}/{r.b} yellow={body} blue={blue} overlap={off} first={first%w}/{h-first/w} deck={geom.uv3.Length} ink={ink.sharedMaterial.GetVector("_CityRoadRim")} style={ink.sharedMaterial.GetFloat("_RoadStyle")}");
                        var uv=geom.uv3;
                        if(uv.Length==0)
                        {
                            geom.uv3=new Vector2[geom.vertexCount];
                            try
                            {
                                var zero=Shot(null,true);
                                int changed=0,blueRemoved=0;
                                for(int i=0;i<own.Length;i++)
                                {
                                    var a=own[i];var b=zero[i];
                                    if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)<12)continue;
                                    changed++;
                                    if(a.b>a.r+19 && a.b>a.g+8 && a.g<147 && b.r>b.b+12)blueRemoved++;
                                }
                                Report($"BANKS {r.a}/{r.b} dry deck zeroing affected={changed} blueRemoved={blueRemoved}");
                                Check(blueRemoved==0 && changed<3 && body>24,"UV fallback produced a false bridge parapet on dry road");
                            }
                            finally {geom.uv3=null;}
                        }
                        ink.enabled=false;
                    }
                    foreach(var r in roads)r.strip.ValidationMapInk.enabled=true;
                    mat.SetFloat("_FlatRain",rain);
                }
            }
            finally {clouds.SetValueWithoutNotify(setting);}
        }

        static async Task WalkIsland(int[] keys)
        {
            int feet=0,roads=0;
            foreach(int first in keys)
            foreach(int last in keys)
            {
                if(first>=last)continue;
                TownMapRoad Road()=>demo.Roads.ValidationApproaches().FirstOrDefault(q=>
                    q.a==first && q.b==last && q.strip.StreetJoin?.Era==5).strip;
                if(Road()==null)continue;
                var middle=Road().At(.5f);
                site=demo.FindSiteForCity(first);
                await CentreOn(middle,630);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && Road()?.StreetJoin is CityStreetJoin joint &&
                    demo.Streets.ValidationSheet(first)?.ValidationJoined(joint)==true &&
                    demo.Streets.ValidationSheet(last)?.ValidationJoined(joint)==true,"island seam "+first+"/"+last,90);
                await Frames(85);
                var street=Road();var join=street.StreetJoin;
                var view=demo.Streets;
                Shot($"seam-{first}-{last}");
                Report($"LOCAL {first}/{last} district={view.Site.Key} length={street.TotalLength/site.Scale:F2}m width={join.HalfA*2:F2}");
                CheckSurfacePair(view,street);
                var walk=view.ValidationPortal(join,t=>Report(t));
                Report($"CURBS {first}/{last} pavements={walk.count}/2 paths={walk.imported} neighbours={walk.links}");
                feet+=walk.count;roads++;
            }
            Check(roads>=2 && feet==roads*2,"missing continuous footway beside a city approach");
        }
    }
}
#endif
