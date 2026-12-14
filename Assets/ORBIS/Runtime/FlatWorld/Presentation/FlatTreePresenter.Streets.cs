using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;
using UnityEngine.Rendering;

namespace Orbis.Flat
{
    public sealed partial class FlatTreePresenter
    {
        LivingCitySurface street;
        CityViewResult treePlan;
        CityBuilding treeRoom;
        Matrix4x4 treeClip;
#if UNITY_EDITOR
        internal float StreetStatureError(out int count)
        {
            float worst=0;
            count=0;
            foreach(var d in drawn)
            {
                if(d.Fill)continue;
                count++;
                worst=Mathf.Max(worst,Mathf.Abs(d.Scale-d.Tree.HeightInTiles*60f));
            }
            return worst;
        }
#endif
        Material streetCrown,streetCaster;
        bool streetOpaque;
        int treeNeighbours,workRoots;
        bool streetPoseChanged;

        // One set of species meshes, harvest identities, weather and motion
        // parameters. Only the final transform changes at street magnification.
        internal void TickStreets(LivingCitySurface view)
        {
            if (disposed) return;
            if (street!=view || treeRoom!=view.OpenRoom || treePlan!=view.Plan || streetOpaque!=view.StreetsOpaque ||
                treeNeighbours!=view.AdjacentSites || workRoots!=view.RootRevision)hasView=false;
            // A changing street matrix needs fresh instance transforms. It
            // does not invalidate the padded spherical candidate survey.
            streetPoseChanged=!treeClip.Equals(view.Frame.Clip);
            treeClip=view.Frame.Clip;
            workRoots=view.RootRevision;
            street=view;
            treePlan=view.Plan;
            treeRoom=view.OpenRoom;
            streetOpaque=view.StreetsOpaque;
            treeNeighbours=view.AdjacentSites;
            vegetationRequested=true;
            PrepareView(true);
            streetPoseChanged=false;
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
            foreach (var group in courtyardTrees.Values)
                foreach (var batch in group.Batches)
                {
                    if (batch.Count==0) continue;
                    Record(group,batch,m,buffer);
                    calls+=SystemInfo.supportsInstancing ? 1 : batch.Count;
                }
            return calls;
        }

        // A planted sapling is scenery. Keep it out of the geographic harvest
        // and picking lists, but use the same wind, seasons, mesh and shadows.
        readonly Dictionary<int,Group> courtyardTrees=new();

        internal void BeginCourtyardTrees()
        {
            foreach(var group in courtyardTrees.Values)
            {
                group.Count=0;
                foreach(var batch in group.Batches)batch.Count=0;
            }
        }

        internal int CourtyardRoadVersion => nav.StreetCover?.Revision ?? -1;
        internal bool CourtyardOnRoad(PlanetLocation where,float radians) =>
            nav.StreetCover?.Covers(where,radians/tileAngle)==true;

        internal bool CourtyardTree(int tile,PlanetLocation where,Vector3 position,float scale,uint hash)
        {
            if (!IsDrawingModels || !streetCrown || (uint)tile>=world.Count)return false;
            var species=world.Facts.Trees[tile];
            float phase=(hash&65535)/65536f;
            float metres=species==TreeSpecies.Shrub ? 1.6f : species==TreeSpecies.Palm ? 5.8f : 4.1f;
            float height=metres*(.9f+.22f*phase)*scale;
            bool close=height*street.Frame.PixelsPerMetre>=32;
            int variant=(int)(hash>>19)%2;
            int key=4*(int)species+variant*2+(close?1:0);
            if (!courtyardTrees.TryGetValue(key,out var group))
            {
                var shape=FlatTreeModels.Build(species,variant,close,false,true);
                group=new Group { Shape=shape,Mesh=shape.Upload(species+" courtyard") };
                courtyardTrees.Add(key,group);
            }
            int k=group.Count/BatchSize,i=group.Count%BatchSize;
            if(k==group.Batches.Count)group.Batches.Add(new Batch {Street=new Matrix4x4[BatchSize]});
            var set=group.Batches[k];
            float yaw=phase*Mathf.PI*2;
            set.Street[i]=Matrix4x4.TRS(position,Quaternion.Euler(0,yaw*Mathf.Rad2Deg,0),Vector3.one*height);
            var climate=Weather(tile);
            var wind=LocalWind(tile,yaw)*.10f;
            set.Life[i]=new Vector4(climate.x,climate.y,0,phase);
            set.Geo[i]=new Vector4((float)where.Longitude,(float)where.Latitude,yaw,(int)species);
            set.Flow[i]=new Vector4(wind.x,wind.y,.32f,0);
            set.Count++;
            group.Count++;
            return true;
        }

        internal void FinishCourtyardTrees()
        {
            foreach(var group in courtyardTrees.Values)
                foreach(var batch in group.Batches)
                    if(batch.Count!=0)
                    {
                        batch.Properties.SetVectorArray(LifeId,batch.Life);
                        batch.Properties.SetVectorArray(GeoId,batch.Geo);
                        batch.Properties.SetVectorArray(FlowId,batch.Flow);
                    }
        }

        internal void LeaveStreets(LivingCitySurface view)
        {
            if (street!=view) return;
            street=null;
            treePlan=null;
            treeRoom=null;
            streetOpaque=false;
            hasView=false;
        }
    }
}
