// Use -cityMode Verge on the live street test world.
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
        internal string VergeSurvey()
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
            for(int i=12;i<grassGroups.Length;i++)
            {
                if(grassGroups[i]==null)continue;
                if(i%6>=3)bank+=grassGroups[i].Count;
                else green+=grassGroups[i].Count;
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
            return bank;
        }

        static void InspectVerge(string label)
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
                trees.GrassClockForValidation=1.88f;
                var breeze=Shot(label+"-wind",true);
                int visible=0,wind=0,shore=0,water=0,road=0;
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
                Report($"VERGE {label} {trees.VergeSurvey()} drawn={trees.GrassTuftsInView} roots={roots.Count} " +
                    $"sedge={trees.SedgesInView} banks={shore} water={water} road={road} batches={trees.GrassBatchesInView} pixels={visible} wind={wind} calm={motionless}");
                Check(road==0 && trees.GrassTuftsInView<=2048,"grass on registered paving or over budget");
            }
            finally
            {
                trees.GrassClockForValidation=clock;
                trees.HideGrassGeometryForValidation=saved;
                trees.TickStreets(view);
            }
        }

        static async Task CheckStreetVerge()
        {
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            var delta=catalogue.Sites.Where(s=>s.Scale>0 && site.LocalMetres(s.Location).magnitude<500).ToArray();
            var dam=delta.First(s=>s.Key==55);
            var centre=site.Offset(new Vector2(98,-126));
            CityMapLayer.PreviewEra=4;
            await CentreOn(centre,61);
            await Wait(()=>delta.Count(s=>demo.CityMaps?.ShownEra(s.Key)==Math.Max(CityViewBuilder.EraOf(s),4))>=4,"delta survey",50);
            await Frames(142);
            await CentreOn(centre,61);
            await CentreOn(dam.Location,72);
            await Frames(110);
            var link=demo.Roads.Links.First(l=>(l.A.Key==55 && l.B.Key==-11)||(l.B.Key==55 && l.A.Key==-11));
            var middle=link.Road.At(.5f);
            float span=(float)(2*Math.PI/app.World.Width)/dam.Scale;
            await CentreOn(middle,694.5f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.AdjacentSites>0,"joined street",35);
            await Frames(85);
            var bank=SurveyVerge(demo.Streets);
            InspectVerge("approach");
            foreach(int zoom in new[]{85,240,600})
            {
                await CentreOn(zoom==85?middle:bank,zoom*.1f*span);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"bank zoom");
                await Frames(16);
                InspectVerge("bank-"+zoom);
            }
        }
    }
}
#endif
