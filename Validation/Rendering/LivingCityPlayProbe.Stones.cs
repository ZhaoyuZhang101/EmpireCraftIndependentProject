#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public static partial class LivingCityPlayProbe
    {
        static async Task CheckStones()
        {
            app.SetFieldSaveTestPause(true);
            var w=app.World;
            var brush=app.TerrainTrees;
            var seen=new HashSet<int>();
            int changes=0,dark=0;
            bool compare=false;
            bool meadow=false;
            int tried=0;
            int Delta(Color32 a,Color32 b)=>Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b);
            for(int k=0;k<4;k++)
            {
                var mesh=FlatStoneModels.Build(k);
                var dims=mesh.bounds.size;
                Check(mesh.vertexCount>=90 && mesh.vertexCount<=360 && dims.y>.15f && mesh.bounds.min.y<0 &&
                    mesh.normals.Any(n=>n.y>.65f) && mesh.normals.Any(n=>Mathf.Abs(n.y)<.45f),"not a faceted 3D shape");
                Report($"FORM {k} vertices={mesh.vertexCount} bounds={mesh.bounds}");
                UnityEngine.Object.Destroy(mesh);
            }
            try
            {
                for(int iTile=0;iTile<w.Count && (seen.Count<4 || !meadow);iTile++)
                {
                    int tile=(w.Count/3+iTile)%w.Count;
                    if(w.Facts.Vegetation[tile]==VegetationCover.Ice || w.Facts.Canopy[tile]>.45f ||
                        FlatTerrainAnalysis.AreaWater(w.Water[tile]) || w.Buildings[tile]!=Structure.None)continue;
                    bool grasses=!meadow && (w.Facts.Vegetation[tile] is VegetationCover.Grassland or VegetationCover.Savanna);
                    if(!grasses && seen.Count==4)continue;
                    for(int slot=0;slot<16;slot++)
                    {
                        if(!FlatPhysicalTrees.TryStone(w,tile*16+slot,out var pebble) || pebble.Scale<.92f || (!grasses && seen.Contains(pebble.Form)))continue;
                        var location=new PlanetLocation(pebble.Longitude,pebble.Latitude);
                        if(FlatPhysicalTrees.TryFindNear(w,pebble.Longitude,pebble.Latitude,3.5*Math.PI*2/w.Width*.017,false,out _))continue;
                        Check(++tried<=60,"stone culling rejected nearby terrain");
                        nav.SetStreetScale(grasses?.017f:0);
                        nav.BeginTownView(location,3920,app.CalendarDay);
                        nav.SurfaceMaterial.SetFloat("_FlatDayNight",0);
                        brush.GrassClockForValidation=1.23f;
                        brush.Tick(true);
                        if(grasses)Report($"MEADOW {tile} {w.Facts.Vegetation[tile]} {w.Facts.Materials[tile]} rain={w.Facts.AnnualRain[tile]:F0} grass={brush.GrassTuftsInView} ppm={nav.PixelsPerTile*.017f} stones={brush.VisibleStones}");
                        if(brush.VisibleStones<1 || grasses && brush.GrassTuftsInView<20)continue;
                        string key=$"stone-{pebble.Form}";
                        var close=Shot(null,true);
                        brush.HideStonesForValidation=true;brush.Tick(true);
                        var empty=Shot(null,true);
                        brush.HideStonesForValidation=false;brush.Tick(true);
                        var restored=Shot(null,true);
                        int changed=0,darker=0,repeat=0;
                        for(int y=382;y<518;y++)
                        for(int x=732;x<868;x++)
                        {
                            int i=y*1600+x;
                            if(Delta(empty[i],close[i])>9)changed++;
                            if(empty[i].g>close[i].g+5)darker++;
                            if(Delta(restored[i],close[i])>9)repeat++;
                        }
                        if(changed<90 || changed>5000 || darker<10)continue;
                        var range=new HashSet<int>();
                        for(int x=350;x<1250;x+=7)for(int y=220;y<680;y+=7)
                        {
                            var pixel=close[y*1600+x];
                            range.Add((pixel.r<<16)|(pixel.g<<8)|pixel.b);
                        }
                        Check(range.Count>70,"uniform frame instead of terrain");
                        Check(repeat==0,"unstable paused stone");
                        seen.Add(pebble.Form);
                        changes+=changed;dark+=darker;
                        Report($"STONE {pebble.Form} key={pebble.Key} material={w.Facts.Materials[tile]} centre={changed} dark={darker} stable={repeat} count={brush.VisibleStones} batches={brush.StoneDraws}");
                        if(grasses)
                        {
                            Shot("grassland");
                            // Native close inspection through the same lens. No
                            // upsampling or object rescale in the capture.
                            var old=cam.projectionMatrix;
                            try
                            {
                                cam.projectionMatrix=Matrix4x4.Scale(new Vector3(4,4,1))*old;
                                var detail=Shot("grassland-detail",true);
                                Check(detail.Where((pix,i)=>i%121==0).Take(9000).Distinct().Count()>80,"lost close terrain");
                            }
                            finally{cam.projectionMatrix=old;}
                            meadow=true;
                        }
                        else Shot(key);
                        if(!compare && w.Facts.Vegetation[tile]!=VegetationCover.Bare)
                        {
                            compare=true;
                            foreach(float zoom in new[]{90,230,460,1550,3920})
                            {
                                nav.BeginTownView(location,zoom,app.CalendarDay);
                                nav.SurfaceMaterial.SetFloat("_FlatDayNight",0);
                                brush.Tick(true);
                                int count=brush.VisibleStones;
                                Check(zoom!=90 || count==0 && brush.StoneDraws==0,"unresolved distant geometry");
                                Check(FlatPhysicalTrees.TryStone(w,pebble.Key,out var original) && original.Form==pebble.Form && original.Longitude==pebble.Longitude,"zoom changed the landscape");
                                Report($"STONE_ZOOM {zoom} count={count} batches={brush.StoneDraws}");
                                Shot(key+"-zoom-"+(int)zoom);
                            }
                            await Frames(1);
                        }
                        break;
                    }
                }
            }
            finally
            {
                brush.GrassClockForValidation=null;
                brush.HideStonesForValidation=false;
            }
            Report($"STONE GROUPS forms={seen.Count} contrast={changes} darker={dark}");
            Check(seen.Count==4 && compare && meadow && changes>600,"visible rigid stone set incomplete");
        }
    }
}
#endif
