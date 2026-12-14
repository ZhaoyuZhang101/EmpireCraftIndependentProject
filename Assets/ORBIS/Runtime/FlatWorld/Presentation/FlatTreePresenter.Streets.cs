using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class FlatTreePresenter
    {
        LivingCitySurface street;
        CityViewResult treePlan;
        Material streetCrown,streetCaster;
        bool streetOpaque;
        int treeNeighbours;

        // One set of species meshes, harvest identities, weather and motion
        // parameters. Only the final transform changes at street magnification.
        internal void TickStreets(LivingCitySurface view)
        {
            if (disposed) return;
            if (street!=view || treePlan!=view.Plan || streetOpaque!=view.StreetsOpaque ||
                treeNeighbours!=view.AdjacentSites) hasView=false;
            street=view;
            treePlan=view.Plan;
            streetOpaque=view.StreetsOpaque;
            treeNeighbours=view.AdjacentSites;
            vegetationRequested=true;
            PrepareView(true);
            if (!IsDrawingModels) return;
            if (!streetCrown)
            {
                streetCrown=new Material(material){name="Street canopy",hideFlags=HideFlags.DontSave};
                streetCrown.EnableKeyword("CITY_CANOPY");
                streetCaster=new Material(material){name="Street leaf shadows",hideFlags=HideFlags.DontSave};
                streetCaster.EnableKeyword("CITY_HEIGHT");
                streetCaster.SetFloat("_TreeZWrite",0);
                streetCaster.SetInt("_TreeBlendOp",(int)BlendOp.Max);
            }
            var frame=view.Frame;
            Set(streetCrown);
            Set(streetCaster);
            void Set(Material m)
            {
                FlatSkyRenderer.CopySurfaceLighting(nav.SurfaceMaterial,m);
                m.SetMatrix("_CityClip",frame.Clip);
                m.SetVector("_CityRadial",frame.Radial);
                m.SetFloat(ClockId,timeDrawn);
                m.SetFloat(SceneryWeightId,1);
            }
        }

        internal void BindStreetShadow(Vector4 grid,float unit)
        {
            if (!streetCrown) return;
            streetCrown.SetVector("_CityShadowGrid",grid);
            streetCrown.SetFloat("_CityShadowUnit",unit);
            streetCaster.SetVector("_CityShadowGrid",grid);
        }

        internal int SubmitStreets(CommandBuffer buffer,bool shadows)
        {
            if (street==null || !IsDrawingModels || !streetCrown) return 0;
            var m=shadows?streetCaster:streetCrown;
            int calls=0;
            foreach (var group in groups.Values)
                foreach (var batch in group.Batches)
                {
                    if (batch.Count==0 || batch.Street==null) continue;
                    Record(group,batch,m,buffer);
                    calls+=SystemInfo.supportsInstancing ? 1 : batch.Count;
                }
            return calls;
        }

        internal void LeaveStreets(LivingCitySurface view)
        {
            if (street!=view) return;
            street=null;
            treePlan=null;
            streetOpaque=false;
            hasView=false;
        }
    }
}
