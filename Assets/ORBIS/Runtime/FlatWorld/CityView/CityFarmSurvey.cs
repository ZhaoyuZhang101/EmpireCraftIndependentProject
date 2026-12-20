using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal static class CityFarmSurvey
    {
        // A saved chart can predate a change of surveying scale. Its local
        // metres cannot be used with a grant having a different origin.
        internal static bool SameChart(CityFarm farm,TownSite site)=>farm!=null && site!=null &&
            farm.Chart.Longitude==site.Location.Longitude && farm.Chart.Latitude==site.Location.Latitude &&
            farm.Chart.Unit==site.Scale;

        // Both the world simulation and the camera build from this same
        // snapshot. Do not make field ownership depend on the order in which
        // nearby 3D meshes happen to finish loading.
        internal static void Bind(CitySite city,TownSite site,TownSettlement town,IReadOnlyList<TownSite> all)
        {
            if(all==null || town==null || site==null || site.Scale<=0 ||
                !city.UnwalledVillage && CityViewBuilder.EraOf(site)>1)return;
            var near=new List<TownSite>(6);
            double limit=2*Math.Sqrt(CityGrowth.TargetArea(0,600)/Math.PI)+65;
            foreach(var s in all)
            {
                if(s==null || s.Key==site.Key || s.Scale<=0 || s.Village || s.City?.Realm==null ||
                   s.City.PioneerMotherRealmId>=0)continue;
                if(site.LocalMetres(s.Location).magnitude>290+limit*s.Scale/site.Scale ||
                   CityViewBuilder.EraOf(s)>1)continue;
                near.Add(s);
            }
            foreach(var a in near)
            foreach(var b in near)
            {
                if(a.Key>=b.Key || a.City.Realm!=b.City.Realm)continue;
                var offset=a.LocalMetres(b.Location);
                if(offset.magnitude<120 || offset.magnitude>limit)continue;
                var seam=CityTwinSurvey.Survey(a,b,town,all);
                if(seam==null)continue;
                CityPoint Local(CityPoint p)
                {
                    var q=site.LocalMetres(a.Offset(new Vector2((float)p.X,(float)p.Y)));
                    return new CityPoint(q.x,q.y);
                }
                var enter=Local(seam.Approach);
                var other=Local(seam.Centre+seam.Across*12);
                var gate=Local(seam.Centre);
                double scale=Math.Max(a.Scale,b.Scale)/site.Scale;
                city.ReserveRightOfWay(Local(default),enter,3.4*scale);
                city.ReserveRightOfWay(enter,other,4.6*scale);
                city.ReserveRightOfWay(other,Local(new CityPoint(offset.x,offset.y)),3.4*scale);
                city.ReserveRightOfWay(gate,gate,7.25*scale);
                var u=Local(seam.Start);var v=Local(seam.End);
                void Trace(TownSite owner,CityPoint[] points)
                {
                    CityPoint At(CityPoint p)
                    {
                        var q=site.LocalMetres(owner.Offset(new Vector2((float)p.X,(float)p.Y)));
                        return new CityPoint(q.x,q.y);
                    }
                    for(int i=1;i<points.Length;i++)
                        city.ReserveRightOfWay(At(points[i-1]),At(points[i]),2.15*scale);
                    // Continue the tangent to the last sheltered frontage.
                    // The first return beyond an embedded village can lie
                    // on the village side of the land-allocation boundary.
                    if(points.Length>=2 && points!=seam.Divider)
                    {
                        var last=At(points[points.Length-1]);
                        var along=(last-At(points[Math.Max(0,points.Length-5)])).Normalized;
                        city.ReserveRightOfWay(last,last+along*(46*scale),4.25*scale);
                    }
                }
                if(seam.Divider.Length<2)city.ReserveRightOfWay(u,v,2.4*scale);
                else Trace(a,seam.Divider);
                Trace(a,seam.StartBank);Trace(a,seam.EndBank);
                var peer=CityTwinSurvey.Survey(b,a,town,all);
                if(peer!=null)
                {
                    Trace(b,peer.StartBank);Trace(b,peer.EndBank);
                }
                // The returns and divider meet in a larger post.
                city.ReserveRightOfWay(u,u,4*scale);
                city.ReserveRightOfWay(v,v,4*scale);
            }
        }
    }
}
