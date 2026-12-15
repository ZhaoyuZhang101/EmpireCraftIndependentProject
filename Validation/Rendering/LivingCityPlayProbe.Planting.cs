// Run alongside LivingCityPlayProbe.cs in the isolated street test project.
#if UNITY_EDITOR
using System;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static void CheckPlantingCover()
        {
            const int width=512;
            const double metre=.017,scale=metre*2*Math.PI/width;
            int samples=0;
            foreach(double latitude in new[]{0,1.25,-1.51})
            {
                var origin=new PlanetLocation(Math.PI,latitude);
                var chart=new PlanetLocalProjection(origin);
                var cover=new CityRoadCover(width);
                PlanetLocation At(double x,double y) =>
                    PlanetCoordinateSystem.FromWorld(chart.Exp(x*scale,y*scale),default,1);
                var owner=new object();
                for(int x=-128;x<=128;x++)
                {
                    var a=At(x,-4);
                    var b=At(x,4);
                    cover.Change(owner,x,a,b,1.7*metre,true);
                    Check(cover.Covers(At(x+1.75,0),.10*metre) && !cover.Covers(At(x+1.85,0),.10*metre),
                        "lost kerb or hid a free verge");
                    Check(cover.Covers(At(x+10.5,0),9.13*metre) && !cover.Covers(At(x+11,0),9.13*metre),
                        "wide footprint lost the edge across a road bin");
                    cover.Change(owner,x,a,b,1.7*metre,false);
                    Check(cover.CellCount==0 && !cover.Covers(At(x,0),9.13*metre),"stale strip after demolition");
                    samples++;
                }
                var lots=new CityParcelIndex();
                lots.Add(CityGeometry.Quad(new CityPoint(4,0),new CityPoint(1,0),1,6));
                lots.Add(CityGeometry.Quad(new CityPoint(-2.2,0),new CityPoint(1,0),.5,6));
                var paving=new CityParcelIndex();
                paving.Strip(new CityPoint(-7,1.5),new CityPoint(7,1.5),.75,150);
                cover.AddDistrict(owner,origin,scale,lots,paving);
                Check(!cover.Covers(origin,.5*metre) && cover.Covers(At(0,1),.5*metre),"street/roof exclusion");
                Check(Math.Abs(cover.RoofClearance(origin,5*metre)/metre-1.7)<.0001 &&
                      Math.Abs(cover.RoofClearance(At(0,1),5*metre)/metre-1.7)<.0001 &&
                      cover.RoofClearance(At(4,0),5*metre)==0,"near roof missed or pavement clipped the crown");
                cover.RemoveDistrict(owner);
                Check(cover.RoofClearance(origin,5*metre)==5*metre,"stale roof exclusion");
            }
            Report($"PLANTING {samples} date-line/latitude roadside checks and nearest roof clearance passed");
        }

        static async Task CheckStreetPlanting()
        {
            CheckPlantingCover();
            float angle=Mathf.PI*2/app.World.Width;
            float span=angle/site.Scale;
            CityMapLayer.PreviewEra=4;
            await CentreOn(site.Location,span*2.75f);
            await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque &&
                demo.Streets.Site.Key==site.Key && demo.Streets.Plan.Era>=4,"planting survey");
            await Frames(45);
            var view=demo.Streets;
            var trees=app.TerrainTrees;
            var cover=nav.StreetCover;
            const float h=8;
            const int slot=988;
            // A real clear verge, away from buildings and dynamic farm reservations.
            Vector2 seed=default;
            bool found=false;
            for(int step=0;step<1500;step++)
            {
                float a=step*2.3999632f;
                var p=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*Mathf.Sqrt(step)*2.2f;
                var loc=site.Offset(p);
                if(cover.Covers(loc,4.9/span) || !view.CanRoot(loc,view.TreeRoot(loc),1.25f,h) ||
                    view.Plan.City.Site.Terrain.IsWater(p.x,p.y) || view.Plan.City.Site.Terrain.IsSteep(p.x,p.y))continue;
                seed=p;
                found=true;
                break;
            }
            Check(found,"no clear surveyed verge");
            var root=site.Offset(seed);
            var row=new object();
            var a0=site.Offset(seed+new Vector2(1.25f,-2));
            var a1=site.Offset(seed+new Vector2(1.25f,2));
            object specimen=new FlatTreeInstance();
            void Set(string key,object value)=>typeof(FlatTreeInstance).GetProperty(key).SetValue(specimen,value);
            Set("Tile",site.Tile); Set("Slot",slot); Set("Species",TreeSpecies.Tropical);
            Set("Longitude",root.Longitude); Set("Latitude",root.Latitude); Set("Variation",.4f);
            Set("HeightInTiles",h/60); Set("RadiusInTiles",h*.64f/60);
            bool added=false;
            bool Draw()
            {
                view=demo.Streets;
                view.Tick(nav,demo.CityMaps,view.Site,angle,0,view.Town,0);
                return trees.ProjectsModel(site.Tile,slot);
            }
            bool savedGrass=trees.SuppressGrassForValidation;
            bool savedReceiver=view.SkipOpenGround;
            try
            {
                trees.SuppressGrassForValidation=true;
                trees.ProbeTree=(FlatTreeInstance)specimen;
                Check(Draw(),"clear tree missing before construction");
                var forest=cam.GetCommandBuffers(CameraEvent.BeforeForwardAlpha)
                    .Single(b=>b.name=="Geographic tree crowns and contact shadows");
                Check(view.ReceivesStreetShadows,"no street ground receiver");
                int street=forest.sizeInBytes;
                view.SkipOpenGround=true;
                Check(Draw(),"tree lost with map-shadow fallback");
                int fallback=forest.sizeInBytes;
                view.SkipOpenGround=false;
                Check(Draw(),"tree lost after restoring ground receiver");
                int restored=forest.sizeInBytes;
                Report($"SHADOW map command bytes opaque={street}, fallback={fallback}, restored={restored}");
                // The lip lies .75 m from this trunk, between its two uncorrected LOD radii.
                cover.Change(row,0,a0,a1,.50/span,true);
                added=true;
                bool far=Draw();
                float farPixels=view.Frame.PixelsPerMetre*h;
                await CentreOn(site.Location,span*5.5f);
                await Wait(()=>demo.InStreets && demo.Streets.Paved && demo.Streets.StreetsOpaque,"planting close");
                bool near=Draw();
                float nearPixels=view.Frame.PixelsPerMetre*h;
                cover.Change(row,0,a0,a1,.50/span,false);
                added=false;
                bool released=Draw();
                Report($"ROOT at {seed:F2} h={h}m, beside strip={far}/{near} ({farPixels:F1}/{nearPixels:F1}px), after removal={released}");
                Shot("verge-restored");
                Check(farPixels<32 && nearPixels>=32 && !far && !near && released,"trunk crossed the kerb when LOD changed");
                Check(street==0 && fallback>0 && restored==0,"duplicate terrain shadow or missing fallback");
            }
            finally
            {
                if(added)cover.Change(row,0,a0,a1,.50/span,false);
                trees.ProbeTree=null;
                trees.SuppressGrassForValidation=savedGrass;
                view.SkipOpenGround=savedReceiver;
                Draw();
            }
        }
    }
}
#endif
