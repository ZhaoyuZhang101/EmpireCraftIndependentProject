// -cityMode Verge, Banks, Rain and StreetRain share the archived farmday03
// river campaign (ORBIS_QA_SLOT). RainLock uses its own live pedestrian world.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatTreePresenter
    {
        // Keep the same stone meshes and their shadows in both shots.
        // Only the grass contact pass changes within this frame.
        internal void VergeContact(bool enabled)
        {
            if(!streetOpaque || !streetReceives)throw new InvalidOperationException("street shadow handoff incomplete");
            forest.Clear();
            if(enabled && grassCastsShadows)RecordGrass(grassShadow);
            RecordStones(grassShadow);
            RecordGrass(grassMaterial);
            RecordStones(grassMaterial);
        }

        internal string VergeSurvey(float span,out int fringe,out int reeds,out int upper)
        {
            GrassLayers(nav.PixelsPerTile,camera.pixelRect,out int bands,out float admitted,out float ramp,out _);
            int ranked=0,blocked=0,marsh=0;
            for(int i=0;i<grassSites.Count;i++)
            {
                var site=grassSites[i];
                if(site.Bands==bands && site.LodRank>=admitted+ramp)continue;
                ranked++;
                if(site.Sedge)marsh++;
                if(grassRoadMask[i]==1)blocked++;
            }
            int bank=0,green=0;
            fringe=reeds=upper=0;
            for(int i=12;i<grassGroups.Length;i++)
            {
                if(grassGroups[i]==null)continue;
                if(i%6>=3)bank+=grassGroups[i].Count;
                else green+=grassGroups[i].Count;
                foreach(var batch in grassGroups[i].Batches)
                    for(int n=0;n<batch.Count;n++)
                    {
                        var site=grassSites[(int)batch.Flow[n].z];
                        if(nav.StreetCover.Covers(new PlanetLocation(site.Longitude,site.Latitude),.519/span))fringe++;
                        if(site.Bank)
                        {
                            if(site.Sedge)reeds++;
                            else upper++;
                        }
                    }
            }
            return $"sites={grassSites.Count} accepted={ranked} sedges={marsh} blocked={blocked} weight={grassWeight:F2} clumps={green}/{bank}";
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static float VergeWater(PlanetLocation loc,out int tile)
        {
            var w=app.World;
            float x=(float)(PlanetCoordinateSystem.MapU(loc)*w.Width);
            float y=(float)(PlanetCoordinateSystem.MapV(loc)*w.Height);
            int col=(int)Math.Floor(x),row=(int)Math.Floor(y);
            tile=w.Index(col,row);
            return Mathf.Min(-FlatSurfaceSampling.SampleShore(w,x,y),
                FlatWaterGeometry.RiverDistance(w,tile,x-col,y-row));
        }

        // Locate the nearest open strip of actual dry shoreline, independent
        // of the presence of grass. This also works before the new planting.
        static PlanetLocation SurveyVerge(LivingCitySurface view)
        {
            var f=view.Frame;
            var w=app.World;
            float span=(float)(2*Math.PI/w.Width)/view.Site.Scale;
            var bank=nav.ChartCentre;
            float best=float.PositiveInfinity;
            var tiles=new HashSet<int>();
            int wet=0,dry=0,road=0,near=0;
            for(int y=8;y<cam.pixelHeight;y+=16)
            for(int x=8;x<cam.pixelWidth;x+=16)
            {
                var pixel=new Vector2(x,y);
                var p=f.Ground(pixel);
                var where=view.Site.Offset(new Vector2(p.x,p.z));
                float margin=VergeWater(where,out int tile)*span;
                if(margin<=0){wet++;continue;}
                if(nav.StreetCover.Covers(where,.12/span)){road++;continue;}
                dry++;tiles.Add(tile);
                if(margin<.6f || margin>7)continue;
                near++;
                float score=Mathf.Abs(margin-2.8f)*1.9f+(pixel-f.Viewport.center).magnitude/f.PixelsPerMetre;
                if(score>=best || nav.StreetCover.Covers(where,1.65/span))continue;
                best=score;
                bank=where;
            }
            Report($"COAST water={wet} free={dry} banks={near} roads={road} nearest={best:F2}m " +
                string.Join(" ",tiles.OrderBy(i=>i).Take(18).Select(i=>$"{i}:{w.Facts.Vegetation[i]}/{w.Water[i]}/{w.Buildings[i]}")));
            Check(wet>0 && dry>0 && road>0 && !float.IsPositiveInfinity(best),
                "no open, dry strip between mapped water and published paving");
            return bank;
        }

        static HashSet<(double lon,double lat)> InspectVerge(string label,bool expectContact)
        {
            var trees=app.TerrainTrees;
            var view=demo.Streets;
            float span=(float)(2*Math.PI/app.World.Width)/view.Site.Scale;
            bool saved=trees.HideGrassGeometryForValidation;
            float? clock=trees.GrassClockForValidation;
            try
            {
                // Keep the camera, roads, people, water, sun and precipitation
                // fixed within one frame. Only the grass clock advances here.
                trees.GrassClockForValidation=1.23f;
                trees.HideGrassGeometryForValidation=true;
                trees.TickStreets(view);
                var bare=Shot(label+"-bare",true);
                trees.HideGrassGeometryForValidation=false;
                trees.TickStreets(view);
                var still=Shot(label,true);
                Color32[] unshaded;
                trees.VergeContact(false);
                try { unshaded=Shot(null,true); }
                finally { trees.VergeContact(true); }
                trees.GrassClockForValidation=1.88f;
                var breeze=Shot(label+"-wind",true);
                int visible=0,wind=0,shore=0,water=0,road=0,contact=0,leaves=0;
                var calm=trees.GrassWindForValidation;
                int motionless=0;
                try
                {
                    trees.GrassWindForValidation=Vector2.zero;
                    trees.TickStreets(view);
                    var frozen=Shot(null,true);
                    trees.GrassClockForValidation=2.6f;
                    var later=Shot(null,true);
                    for(int i=0;i<later.Length;i++)if(Math.Abs(frozen[i].g-later[i].g)>=2)motionless++;
                }
                finally { trees.GrassWindForValidation=calm;trees.TickStreets(view); }
                for(int i=0;i<still.Length;i++)
                {
                    if(unshaded[i].g-still[i].g>=2)contact++;
                    if(Math.Abs(bare[i].g-unshaded[i].g)>=6)leaves++;
                    if(Math.Abs(bare[i].g-still[i].g)<6)continue;
                    visible++;
                    if(Math.Abs(breeze[i].g-still[i].g)>=2)wind++;
                }
                var roots=trees.ProbePlantingGrass();
                foreach(var p in roots)
                {
                    var at=new PlanetLocation(p.lon,p.lat);
                    float dist=VergeWater(at,out _)*span;
                    if(dist<=0)water++;
                    else if(dist<=7)shore++;
                    if(nav.StreetCover.Covers(at,.119/span))road++;
                }
                var survey=trees.VergeSurvey(span,out int fringe,out int reeds,out int upper);
                Report($"VERGE {label} {survey} drawn={trees.GrassTuftsInView} roots={roots.Count} " +
                    $"sedge={trees.SedgesInView} banks={shore} water={water} road={road} batches={trees.GrassBatchesInView} pixels={visible} wind={wind} calm={motionless} " +
                    $"contact={contact} leaves={leaves} fringe={fringe} lower={reeds} upper={upper}");
                Check(road==0 && fringe==0 && water==0,"grass on registered paving or open water");
                Check(roots.Count==trees.GrassTuftsInView && roots.Count<=2048,"grass duplicated or over budget");
                Check(reeds>0 && upper>0 && shore>0,"missing wet or dry bank");
                Check(motionless==0 && leaves>=20 && wind>0,"missing blades, wind or calm");
                // RebuildGrass omits the contact draw for its simple mesh.
                // Verify both the cutover and real darkening on the full mesh.
                Check((view.Frame.PixelsPerMetre>=15)==expectContact,"unexpected grass detail level");
                if(expectContact)Check(contact>0,"missing grass contact shadow");
                else Check(contact==0,"unexpected distant grass contact pass");
                return roots;
            }
            finally
            {
                trees.GrassClockForValidation=clock;
                trees.HideGrassGeometryForValidation=saved;
                trees.TickStreets(view);
            }
        }

        static void CheckVergeModels()
        {
            float maxRoot=0,maxReach=0;
            int lowTips=0,blooms=0;
            float maxLow=0;
            void CheckDryForm(Mesh mesh,int variant,bool simple)
            {
                int maxVertices=simple?(variant==0?119:124):(variant==0?170:172);
                int maxTriangles=simple?(variant==0?102:104):(variant==0?170:168);
                Check(mesh.vertexCount<=maxVertices && mesh.GetIndexCount(0)<=maxTriangles*3,
                    "dry grass exceeded its original mesh budget");
                var vertices=mesh.vertices;
                var colours=mesh.colors32;
                var margins=new List<Vector4>();
                mesh.GetUVs(0,margins);
                int tips=0,flower=-1,petals=0;
                for(int i=0;i<vertices.Length;i++)
                {
                    var p=vertices[i];
                    if(p.y>0 && p.y<.055f)
                    {
                        float r=Mathf.Sqrt(p.x*p.x+p.z*p.z);
                        maxLow=Mathf.Max(maxLow,1.09f*(r+p.y*.684f*Mathf.Clamp01(p.y*margins[i].z)));
                        if(r>.23f)tips++;
                    }
                    if(Math.Abs(colours[i].a-128)>2)continue;
                    if(flower<0)flower=i;
                    else
                    {
                        Check(margins[flower].z==margins[i].z && margins[flower].w==margins[i].w,
                            "petal separated from its stem in wind");
                        petals++;
                    }
                }
                Check(tips>0 && maxLow<=.52f,"missing old outer leaf or leaf crossed kerb");
                lowTips+=tips;
                if(variant!=2){Check(flower<0,"unexpected flowering grass");return;}
                Check(flower>=0 && petals==10,"seasonal flower missing");
                int attached=0;
                for(int i=0;i<flower-1;i++)
                    if(margins[i].z==margins[flower].z && margins[i].w==margins[flower].w &&
                       ((vertices[i]+vertices[i+1])*.5f-vertices[flower]).sqrMagnitude<1e-10f)attached++;
                Check(attached==2,"flower does not share both stem faces");
                blooms++;
            }

            foreach(bool marsh in new[]{false,true})
            {
                float[] heights=new float[3];
                for(int variant=0;variant<3;variant++)
                {
                    var far=FlatGrassModels.Build(marsh,variant,true,true);
                    var near=FlatGrassModels.Build(marsh,variant,false,true);
                    try
                    {
                        if(!marsh)
                        {
                            CheckDryForm(far,variant,true);
                            CheckDryForm(near,variant,false);
                            var a=far.colors32;var b=near.colors32;
                            Check(far.vertices.Where((_,i)=>Math.Abs(a[i].a-128)<=2).SequenceEqual(
                                  near.vertices.Where((_,i)=>Math.Abs(b[i].a-128)<=2)),"flower moved across detail levels");
                        }
                        var roots=near.vertices.Where(p=>p.y==0);
                        Check(roots.SequenceEqual(far.vertices.Where(p=>p.y==0)),"verge root moved with zoom");
                        Check(far.vertexCount<near.vertexCount && near.vertexCount<=240,"verge mesh budget");
                        foreach(var mesh in new[]{near,far})
                        foreach(var v in mesh.vertices)
                        {
                            float r=Mathf.Sqrt(v.x*v.x+v.z*v.z);
                            if(v.y==0)maxRoot=Mathf.Max(maxRoot,r*1.09f);
                            heights[variant]=Mathf.Max(heights[variant],v.y);
                            // PhysicalGrass wind envelope and minimum sun slope.
                            maxReach=Mathf.Max(maxReach,(r+v.y*(.684f+1/.46f))*1.09f);
                        }
                    }
                    finally
                    {
                        UnityEngine.Object.Destroy(far);
                        UnityEngine.Object.Destroy(near);
                    }
                }
                Array.Sort(heights);
                Check(heights[1]-heights[0]>.07f && heights[2]-heights[1]>.07f && heights[2]<=1.10f,
                    "verge growth forms indistinguishable or out of bounds");
                Report($"VERGE-MODELS marsh={marsh} heights={heights[0]:F3}/{heights[1]:F3}/{heights[2]:F3} root<={maxRoot:F3}m cast<={maxReach:F3}m");
            }
            Report($"VERGE-DRY low tips={lowTips} max low reach={maxLow:F3}m flowering meshes={blooms}");
            Check(maxRoot<=.52f && maxReach<=4.4f,"verge exceeds road or culling margin");
        }

        // Run the four optical checks at the scale at which the river villages
        // were surveyed. At modern district scale the same tiles are 11x wider
        // and an upper bank no longer fits beside the water at 60 pixels/metre.
        static async Task OpenDeltaBank(Func<PlanetLocation,PlanetLocation,float,TownRoadNetwork.Link,Task> inspect)
        {
            string path=Environment.GetEnvironmentVariable("ORBIS_QA_SLOT");
            Check(!string.IsNullOrWhiteSpace(path),"set ORBIS_QA_SLOT to the farmday03 river campaign");
            bool historical=TownSiteCatalog.HistoricalRailScale;
            int preview=CityMapLayer.PreviewEra;
            try
            {
                TownSiteCatalog.HistoricalRailScale=true;
                await RestoreCampaign(path);
                var catalogue=new TownSiteCatalog(demo.Empire);
                catalogue.Refresh();
                // This is the archive's survey origin, independent of which
                // capital the current game first shows. No fixed road ID.
                Check(catalogue.Records.TryGetValue(5,out var origin) && origin.Scale>0 &&
                    origin.District==null,"missing historical river survey");
                site=origin;
                float span=(float)(2*Math.PI/app.World.Width)/origin.Scale;
                var delta=catalogue.Sites.Where(s=>s.Scale>0 && origin.LocalMetres(s.Location).magnitude<500)
                    .OrderBy(s=>s.Key).ToDictionary(s=>s.Key);
                Report($"VERGE delta={string.Join(",",delta.Keys)} metres-per-tile={span:F3}");
                Check(delta.Count>=4,"missing river villages");
                CityMapLayer.PreviewEra=4;
                app.SetFieldSaveTestPause(false);
                var centre=origin.Offset(new Vector2(98,-126));
                await CentreOn(centre,61);
                await Wait(()=>delta.Values.Count(s=>demo.CityMaps?.ShownEra(s.Key)==Math.Max(CityViewBuilder.EraOf(s),4))>=4,
                    "four published delta sheets",60);
                await Frames(142);
                await CentreOn(centre,61);
                var waterside=delta.Values.Where(s=>!s.Village)
                    .OrderBy(s=>Math.Abs(VergeWater(s.Location,out _))).FirstOrDefault();
                Check(waterside!=null,"no town in the river campaign");
                await CentreOn(waterside.Location,72);
                await Frames(110);

                // Completed connections can be replaced when a new street
                // survey is published. Resolve the current ribbon every time.
                TownRoadNetwork.Link Ready()=>demo.Roads.Links
                    .Where(l=>delta.ContainsKey(l.A.Key) && delta.ContainsKey(l.B.Key) &&
                        l.Open && !l.Building && l.Road?.HasPath==true && l.Road.IsPrinted && l.Road.StreetJoin!=null &&
                        l.AccessA!=null && l.AccessB!=null)
                    .OrderBy(l=>Math.Abs(VergeWater(l.Road.At(.5f),out _)))
                    .ThenBy(l=>l.A.Key).ThenBy(l=>l.B.Key).FirstOrDefault();
                await Wait(()=>Ready()!=null,"completed delta road and both published ends",60);
                var chosen=Ready();
                int a=chosen.A.Key,b=chosen.B.Key;
                TownRoadNetwork.Link Current()=>VergeLink(a,b);
                app.SetFieldSaveTestPause(true);
                double noon=.5-origin.Location.Longitude/(2*Math.PI)-app.CalendarDay;
                app.World.Day+=noon-Math.Floor(noon);
                await CentreOn(chosen.Road.At(.5f),694.5f);
                bool Both()
                {
                    var join=Current()?.Road?.StreetJoin;
                    var view=demo.Streets;
                    return join!=null && demo.InStreets && view.Paved && view.StreetsOpaque &&
                        view.AdjacentSites>0 && view.ValidationSheet(a)?.ValidationJoined(join)==true &&
                        view.ValidationSheet(b)?.ValidationJoined(join)==true;
                }
                await Wait(Both,"both ends of a joined street",70);
                await Frames(85);
                Check(Both(),"published road lost during handoff");
                var ribbon=Current();
                var middle=ribbon.Road.At(.5f);
                Report($"VERGE road={a}/{b} open={ribbon.Open} adjacent={demo.Streets.AdjacentSites} " +
                    $"length={ribbon.Road.TotalLength/origin.Scale:F2}m water={VergeWater(middle,out _)*span:F2}m");

                // A real road may now terminate inland. Keep the shared road
                // for the rain/ribbon test, and follow one of its two published
                // plans to a shoreline street for the bank tests.
                var approach=VergeApproach(ribbon,middle,span);
                await CentreOn(approach,694.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque &&
                    (demo.Streets.ValidationSheet(a)!=null || demo.Streets.ValidationSheet(b)!=null),
                    "shoreline street on a connected plan",55);
                await Frames(24);
                site=demo.Streets.Site;
                var bank=SurveyVerge(demo.Streets);
                await inspect(approach,bank,span,ribbon);
            }
            finally
            {
                CityMapLayer.PreviewEra=preview;
                TownSiteCatalog.HistoricalRailScale=historical;
            }
        }

        static TownRoadNetwork.Link VergeLink(int a,int b)=>demo.Roads.Links.FirstOrDefault(l=>
            (l.A.Key==a && l.B.Key==b || l.A.Key==b && l.B.Key==a) &&
            l.Open && !l.Building && l.Road?.StreetJoin!=null);

        static PlanetLocation VergeApproach(TownRoadNetwork.Link link,PlanetLocation middle,float span)
        {
            float mid=VergeWater(middle,out _)*span;
            if(mid>0 && mid<14)return middle;
            var coast=middle;
            float best=float.PositiveInfinity;
            foreach(var town in new[]{link.A,link.B})
            {
                var graph=demo.CityMaps.StreetPlan(town.Key)?.City.Graph;
                if(graph==null)continue;
                foreach(var edge in graph.Edges)
                {
                    if(!edge.Alive || edge.Bridge || edge.Class==StreetClass.Rail)continue;
                    var p=(graph.PA(edge)+graph.PB(edge))*.5;
                    var where=town.Offset(new Vector2((float)p.X,(float)p.Y));
                    float water=VergeWater(where,out int tile)*span;
                    if(!(water>graph.PavedHalfWidth(edge.Class)+3 && water<25) ||
                       app.World.Biomes[tile]==Biome.Desert)continue;
                    float score=Mathf.Abs(water-11)+.015f*town.LocalMetres(where).magnitude;
                    if(score>=best)continue;
                    best=score;
                    coast=where;
                }
            }
            Report($"VERGE shore approach water={VergeWater(coast,out _)*span:F2}m");
            return coast;
        }

        static Task CheckStreetVerge()
        {
            CheckVergeModels();
            return OpenDeltaBank(async (middle,bank,span,road)=>
            {
                var approach=InspectVerge("approach",false);
                HashSet<(double lon,double lat)> distant=null;
                // Keep both wide views and cover the same stretch with the
                // full mesh/contact pass just inside the near LOD as well.
                foreach(int zoom in new[]{85,155,180,240,600})
                {
                    await CentreOn(zoom<=180?middle:bank,zoom*.1f*span);
                    await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"bank zoom");
                    await Frames(16);
                    var roots=InspectVerge("bank-"+zoom,zoom>=150);
                    if(zoom==85)distant=roots;
                    if(zoom==155)Check(roots.Overlaps(distant),"bank roots shifted at contact transition");
                    if(zoom==180)Check(roots.Overlaps(approach),"approach roots shifted at contact transition");
                }
            });
        }
    }
}
#endif
