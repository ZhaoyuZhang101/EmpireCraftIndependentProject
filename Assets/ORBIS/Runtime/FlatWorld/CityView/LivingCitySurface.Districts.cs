using System.Collections.Generic;
using Unity.Profiling;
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
        int lastWideningFrame=-2;
        float nextDistrictStretch;
        CityLandmarkSpec nextDistrictModel;
        internal int AdjacentSites { get; private set; }

        // Keep neighbour work separate from the focus city's timings. Each
        // sample is a child of Street.Adjacent, summed over visible districts.
        static readonly ProfilerMarker districtSurvey=new("ORBIS.District.Survey");
        static readonly ProfilerMarker districtIndex=new("ORBIS.District.Index");
        static readonly ProfilerMarker districtPaving=new("ORBIS.District.Paving");
        static readonly ProfilerMarker districtParcels=new("ORBIS.District.Parcels");
        static readonly ProfilerMarker districtLots=new("ORBIS.District.Lots");
        static readonly ProfilerMarker districtWalls=new("ORBIS.District.Walls");
        static readonly ProfilerMarker districtHeritage=new("ORBIS.District.Heritage");
        static readonly ProfilerMarker districtJoins=new("ORBIS.District.Joins");

        // Geometry only. There is one camera buffer, one shadow target and one
        // active A* graph, regardless of the number of satellite villages.
        LivingCitySurface(LivingCitySurface owner)
        {
            districtOwner=owner;
            camera=owner.camera;
        }

        // Rank culled lots by the first zoom at which the existing bounds
        // enter view. Never queue a draw, a hit box or a shadow in advance.
        void ConsiderDistrictTower(CityBuilding b,Vector3 centre,float radius)
        {
            if(!IsSkyline(b))return;
            var delta=centre-frame.Centre;
            float entry=2*frame.PixelsPerMetre*Mathf.Max(
                (Mathf.Abs(Vector3.Dot(delta,frame.Right))-radius)/frame.Viewport.width,
                (Mathf.Abs(Vector3.Dot(delta,frame.Up))-radius)/frame.Viewport.height);
            if(entry>=districtOwner.nextDistrictStretch)return;
            var spec=SkylineSpec(b,CityStreetHouses.Variant(b.Centre),0);
            if(districtOwner.skylineModels.ContainsKey(spec.Key))return;
            districtOwner.nextDistrictStretch=entry;
            districtOwner.nextDistrictModel=spec;
        }

        void DrawNeighbours(FlatScrollNavigator nav, CityMapLayer maps,float tileAngle,float dt)
        {
            AdjacentSites=0;
            using (districtSurvey.Auto())
            {
                maps.Neighbours(site.Key,neighbours);
                foreach(var n in adjoining) n.drawing=false;
                for (int i=adjoining.Count-1;i>=0;i--)
                {
                    var n=adjoining[i];
                    if(ReferenceEquals(maps.StreetPlan(n.site.Key),n.plan) && n.site.Key!=site.Key) continue;
                    n.ResetPlan();
                    adjoining.RemoveAt(i);
                }
            }
            // While the focus still has pedestrians the clipped sidewalks are
            // inputs to its A* window. Only anticipate an outward zoom below it.
            float stretch=frame.PixelsPerMetre<2.8f && neighbours.Count>0 ?
                Mathf.Min(nav.StreetZoomOutRatio,frame.PixelsPerMetre/StartPpm) : 1f;
            int now=Time.frameCount;
            bool startedEarly=false;
            nextDistrictStretch=skylineBytes<SkylineBudget ? Mathf.Min(1.3f,stretch) : 1f;
            nextDistrictModel=default;
            foreach(var adjacent in neighbours)
            {
                var p=maps.StreetPlan(adjacent.Key);
                if(p==null) continue;
                float ppm=CityMapLayer.PixelsPerMetre(nav,adjacent,tileAngle);
                var local=new CityStreetFrame(nav,camera,adjacent,ppm);
                if(local.Centre.magnitude>maps.StreetRadius(adjacent.Key)*1.3f+local.Radius+24) continue;
                LivingCitySurface n=null;
                foreach(var candidate in adjoining) if(candidate.site.Key==adjacent.Key){n=candidate;break;}
                // A hand-picked style can change without a new road survey.
                // Dispose the old district's meshes before its next submission.
                string architecture=adjacent.ArchitectureFamily??adjacent.Family??"";
                if(n!=null && (n.family!=architecture || n.site.City!=adjacent.City))
                {
                    n.ResetPlan();
                    adjoining.Remove(n);
                    n=null;
                }
                if(n==null)
                {
                    if(adjoining.Count>=4) continue;
                    using var index=districtIndex.Auto();
                    n=new LivingCitySurface(this)
                    {
                        site=adjacent, family=architecture, plan=p
                    };
                    n.IndexLots();
                    adjoining.Add(n);
                }
                else n.site=adjacent;
                bool widening=stretch>1 && local.PixelsPerMetre<n.frame.PixelsPerMetre &&
                    local.Radius>n.frame.Radius && local.Viewport==n.frame.Viewport;
                // Even a nadir view at the requested zoom must outgrow the
                // current sheet. Don't speculate on tilt, a pan or one tick.
                float promised=widening && n.lastWideningFrame==now-1 &&
                    ((!startedEarly && n.baking==null) || n.earlyDistrictBed) && n.streetBed && !n.wholePlan ?
                    .5f*local.Viewport.size.magnitude*stretch/ppm : 0;
                n.lastWideningFrame=widening?now:-2;
                n.frame=local;
                bool pending=n.baking!=null;
                using (districtPaving.Auto()) n.PrepareStreets(promised);
                if(!pending && n.earlyDistrictBed)startedEarly=true;
                if(!n.streetBed) continue;
                float k=ppm/frame.PixelsPerMetre;
                var orientation=Quaternion.FromToRotation(local.ChartEast,frame.ChartEast);
                n.placement=Matrix4x4.TRS(frame.Centre-orientation*local.Centre*k,orientation,Vector3.one*k);
                n.drawing=true;
                using (districtParcels.Auto()) n.DrawParcels(Roads?.SettlementOf?.Invoke(adjacent));
                using (districtLots.Auto()) n.DrawLots();
                using (districtWalls.Auto()) n.DrawWalls(maps.SiegeOf(adjacent.Key),dt);
                using (districtHeritage.Auto()) n.DrawHeritage();
                maps.SetPaperOpacity(adjacent.Key,1-fade,nav);
                AdjacentSites++;
            }
            // Give visible detail priority on both existing workers. At most
            // one missing base mesh can use a spare slot per camera frame.
            if(nextDistrictModel.Key!=0 && !skylineModels.ContainsKey(nextDistrictModel.Key))
                RefineModel(nextDistrictModel,frame.PixelsPerMetre);
            using (districtJoins.Auto()) JoinFootways();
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
