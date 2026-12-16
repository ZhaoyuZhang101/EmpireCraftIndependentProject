#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Resolve the submitted matrix, not an independent request for a
        // model of the same type. This also detects accidental batch splits.
        internal IEnumerable<(CityBuilding lot,Mesh mesh,Matrix4x4 matrix)> ProbeWorksLots()
        {
            foreach(var lot in plan.Layout.Lots)
            foreach(var b in lot.Buildings)
            {
                if(StreetHouse(b) || !frame.Viewport.Contains(frame.Screen(P(b.Centre))))continue;
                var mesh=Model(b,CityStreetHouses.Variant(b.Centre));
                if(!mesh || !groups.TryGetValue(mesh,out var draws))continue;
                foreach(var m in draws)
                {
                    var q=m.MultiplyPoint3x4(mesh.bounds.center)-P(b.Centre);
                    if(q.x*q.x+q.z*q.z>.001f)continue;
                    yield return (b,mesh,m);
                    break;
                }
            }
        }
    }

    public static partial class LivingCityPlayProbe
    {
        static async Task CheckWorksFaces()
        {
            var previous=site;
            var catalogue=new TownSiteCatalog(site.City.World);
            catalogue.Refresh();
            CityMapLayer.PreviewEra=5;
            try
            {
                site=catalogue.Sites.First(s=>s.Key==48);
                var baseline=new Dictionary<(double,double),Matrix4x4>();
                int mirrored=0,regular=0,crossChecks=0;
                var errors=new List<string>();
                foreach(float ppm in new[]{2.15f,7.5f,19f})
                {
                    await CentreOn(site.Location,Mathf.PI*2/app.World.Width/site.Scale*ppm);
                    await Wait(()=>demo.InStreets && demo.Streets.Site.Key==site.Key && demo.Streets.Paved &&
                        demo.Streets.StreetsOpaque && demo.Streets.Plan.Era==5,"industrial frontages");
                    await Frames(18);
                    var view=demo.Streets;
                    var lots=view.ProbeWorksLots().ToList();
                    Check(lots.Count>0,"no matching street submissions");
                    Report($"WORKS ppm={ppm:F2} lots={lots.Count} groups={lots.Select(e=>e.mesh).Distinct().Count()} street={view.Batches}");
                    bool atlas=ppm<3;
                    var groups=new Dictionary<CityBuildingKind,Mesh>();
                    foreach(var e in lots)
                    {
                        var b=e.lot;
                        var m=e.matrix;
                        int variant=CityStreetHouses.Variant(b.Centre);
                        var p=view.Frame.Screen(e.matrix.MultiplyPoint3x4(e.mesh.bounds.center));
                        Report($"LOT screen={p.x:F0},{cam.pixelHeight-p.y:F0} kind={b.Kind} mesh={e.mesh.name} " +
                            $"variant={variant} xy={b.Centre.X:F2},{b.Centre.Y:F2} mirror={m.determinant<0} " +
                            $"size={b.Width:F2},{b.Depth:F2} verts={e.mesh.vertexCount} bounds={e.mesh.bounds.size:F3}");
                        bool loft=e.mesh.name.StartsWith("Modern Workshop B",StringComparison.Ordinal);
                        bool hall=e.mesh.name.StartsWith("Germanic Hall",StringComparison.Ordinal);
                        bool depot=e.mesh.name.StartsWith("Modern Granary C",StringComparison.Ordinal);
                        if(!(loft || hall || depot))continue;
                        var label=$"{b.Kind} at {b.Centre.X:F2},{b.Centre.Y:F2}";
                        if(groups.TryGetValue(b.Kind,out var old) && old!=e.mesh)errors.Add($"{label} split batch");
                        groups[b.Kind]=e.mesh;
                        int budget=loft?(atlas?608:1544):hall?(atlas?734:1094):(atlas?240:920);
                        if(e.mesh.vertexCount>budget || depot && e.mesh.vertexCount!=budget)errors.Add($"{label} vertex budget");
                        var bounds=e.mesh.bounds.size;
                        var target=loft?new Vector3(3.08f,5.30f,2.075f):hall?
                            new Vector3(6.55f,2.933f,4.478f):new Vector3(3.4f,2.6f,2.84f);
                        if((bounds-target).magnitude>.001f ||
                            Math.Abs(m.MultiplyVector(Vector3.right).magnitude*bounds.x-b.Width)>.001 ||
                            Math.Abs(m.MultiplyVector(Vector3.forward).magnitude*bounds.z-b.Depth)>.001)
                            errors.Add($"{label} footprint");
                        if((m.determinant<0)!=(!depot && (variant is 0 or 1 or 3)))errors.Add($"{label} orientation");
                        if(loft){if(m.determinant<0)mirrored++;else regular++;}
                        var key=((double)b.Centre.X,(double)b.Centre.Y);
                        if(atlas)baseline[key]=m;
                        else if(baseline.TryGetValue(key,out var wide))
                        {
                            var socket=loft?TownArchitecture.BrickLoftFlue:Vector3.zero;
                            if((m.MultiplyPoint3x4(socket)-wide.MultiplyPoint3x4(socket)).magnitude>.001f)
                                errors.Add($"{label} LOD socket drift");
                            crossChecks++;
                        }
                    }
                    if(!groups.ContainsKey(CityBuildingKind.Workshop) || !groups.ContainsKey(CityBuildingKind.Granary) ||
                        ppm<10 && !groups.ContainsKey(CityBuildingKind.Hall))errors.Add($"missing samples at {ppm}");
                    Shot(ppm>10?"works-detail":ppm>3?"works-near":"works-wide");
                }
                Report($"WORKS mirrored={mirrored} regular={regular} crossLOD={crossChecks} errors={errors.Count}");
                Check(mirrored>0 && regular>0 && crossChecks>=8,"insufficient frontage coverage");
                Check(errors.Count==0,string.Join(", ",errors.Distinct().Take(5)));
            }
            finally { site=previous; CityMapLayer.PreviewEra=4; }
        }
    }
}
#endif
