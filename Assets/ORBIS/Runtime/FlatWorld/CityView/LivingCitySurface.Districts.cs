using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        readonly LivingCitySurface districtOwner;
        readonly List<TownSite> neighbours=new(4);
        readonly List<LivingCitySurface> adjoining=new(4);
        bool drawing;
        Matrix4x4 placement;
        internal int AdjacentSites { get; private set; }

        // Geometry only. There is one camera buffer, one shadow target and one
        // active A* graph, regardless of the number of satellite villages.
        LivingCitySurface(LivingCitySurface owner)
        {
            districtOwner=owner;
            camera=owner.camera;
        }

        void DrawNeighbours(FlatScrollNavigator nav, CityMapLayer maps,float tileAngle,float dt)
        {
            AdjacentSites=0;
            maps.Neighbours(site.Key,neighbours);
            foreach(var n in adjoining) n.drawing=false;
            for (int i=adjoining.Count-1;i>=0;i--)
            {
                var n=adjoining[i];
                if(ReferenceEquals(maps.StreetPlan(n.site.Key),n.plan) && n.site.Key!=site.Key) continue;
                n.ResetPlan();
                adjoining.RemoveAt(i);
            }
            foreach(var adjacent in neighbours)
            {
                var p=maps.StreetPlan(adjacent.Key);
                if(p==null) continue;
                float ppm=CityMapLayer.PixelsPerMetre(nav,adjacent,tileAngle);
                var local=new CityStreetFrame(nav,camera,adjacent,ppm);
                if(local.Centre.magnitude>maps.StreetRadius(adjacent.Key)*1.3f+local.Radius+24) continue;
                LivingCitySurface n=null;
                foreach(var candidate in adjoining) if(candidate.site.Key==adjacent.Key){n=candidate;break;}
                if(n==null)
                {
                    if(adjoining.Count>=4) continue;
                    n=new LivingCitySurface(this)
                    {
                        site=adjacent, family=adjacent.ArchitectureFamily??adjacent.Family??"", plan=p
                    };
                    n.IndexLots();
                    adjoining.Add(n);
                }
                n.frame=local;
                n.PrepareStreets();
                if(!n.streetBed) continue;
                float k=ppm/frame.PixelsPerMetre;
                var orientation=Quaternion.FromToRotation(local.ChartEast,frame.ChartEast);
                n.placement=Matrix4x4.TRS(frame.Centre-orientation*local.Centre*k,orientation,Vector3.one*k);
                n.drawing=true;
                n.DrawParcels(Roads?.SettlementOf?.Invoke(adjacent));
                n.DrawLots();
                n.DrawWalls(maps.SiegeOf(adjacent.Key),dt);
                n.DrawHeritage();
                maps.SetPaperOpacity(adjacent.Key,1-fade,nav);
                AdjacentSites++;
            }
            JoinFootways();
        }

        void ReleaseDistricts()
        {
            foreach(var n in adjoining) n.ResetPlan();
            neighbours.Clear();
            adjoining.Clear();
            AdjacentSites=0;
        }
    }
}
