using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatTreePresenter
    {
        // The geographic tangent basis is independent of the camera and
        // terrain. A rolling slot verifies both doubles on every use, even
        // after grass ranks change, a tree is harvested or a survey reorders.
        // The active lattice still resolves depth and orientation every time.
        struct RootFrame
        {
            internal double Lon,Lat;
            internal bool Ready;
            internal PlanetTangentFrame Frame;
        }
        readonly RootFrame[] treeBasisCache=new RootFrame[4096],grassBasisCache=new RootFrame[4096];

        static ref readonly PlanetTangentFrame Basis(RootFrame[] cache,int source,PlanetLocation root)
        {
            ref var item=ref cache[source&(cache.Length-1)];
            if(!item.Ready || item.Lon!=root.Longitude || item.Lat!=root.Latitude)
            {
                item.Lon=root.Longitude;
                item.Lat=root.Latitude;
                item.Frame=PlanetCoordinateSystem.LocalFrame(root,default,1);
                item.Ready=true;
            }
            return ref item.Frame;
        }

        bool ProjectRoot(RootFrame[] cache,int index,PlanetLocation root,Camera viewer,Rect viewport,float margin,
            out Vector3 position,out Quaternion rotation)
        {
#if UNITY_EDITOR
            if(unfilteredWindow)index=-1; // independent full-projection reference
#endif
            if(index<0)return nav.TryTownSurface(root,viewer,viewport,margin,out position,out rotation);
            ref readonly var axes=ref Basis(cache,index,root);
            return nav.TryTownSurface(root,in axes,viewer,viewport,margin,out position,out rotation);
        }

        const int MaxFill=NearSurfaceLod.MaxFill;
        internal int UnderstoreyLimit {get;set;}=MaxFill;
        int builtLimit;
        bool streetClipChanged,streetWindow;
        float streetOverscan,builtStature,detailFloor,detailCeiling;
        CityStreetFrame builtFrame;
        HashSet<int> detailedLast=new(),detailedNow=new();

        // Positions and harvest-independent variations are fixed for a survey.
        // Keep the clearance at the exact tested size. A newly surveyed riverbank,
        // farm, settlement or terrain invalidates every admission at once.
        struct Sapling
        {
            internal int Survey;
            internal double Longitude,Latitude;
            internal float Growth,Variation,Height;
            internal bool Allowed;
        }
        Sapling[] grove=Array.Empty<Sapling>();
        int groveSurvey;

        void ScatterGrove(int index,FlatTreeInstance tree,float fill,float stature,bool clipMap,Vector2 window,
            float pixels,Rect rect)
        {
            if(grove.Length<candidates.Count*MaxFill)
                grove=new Sapling[Mathf.NextPowerOfTwo(candidates.Count*MaxFill)];
            for(int i=0;i<Mathf.CeilToInt(fill);i++)
            {
                ref var slot=ref grove[index*MaxFill+i];
                if(slot.Survey!=groveSurvey)
                {
                    uint seed=FMath.Hash(unchecked((uint)tree.Tile*9u+(uint)tree.Slot)^0x51ed27u);
                    uint id=FMath.Hash(seed+(uint)i*0x9e3779b9u);
                    double reach=tree.RadiusInTiles*(.30+.70*Math.Sqrt((i+.5+.6*FMath.Unit(id^0x7a3u))/MaxFill));
                    double turn=i*2.39996323+tree.Variation*Math.PI*2+.4*FMath.Unit(id^0x1f9u);
                    slot=new Sapling
                    {
                        Survey=groveSurvey, Growth=.62f+.5f*FMath.Unit(id^0x2c1bu), Variation=FMath.Unit(id^0x63d5u),
                        Latitude=tree.Latitude+reach*Math.Sin(turn)*tileAngle,
                        Longitude=tree.Longitude+reach*Math.Cos(turn)*tileAngle/Math.Max(.05,Math.Cos(tree.Latitude))
                    };
                }
                var root=new PlanetLocation(slot.Longitude,slot.Latitude);
                if(clipMap && !nav.InTownBounds(root,window))continue;
                float grow=Mathf.Clamp01(fill-i)*slot.Growth;
                float height=tree.HeightInTiles*stature*grow;
                if(height!=slot.Height)
                {
                    slot.Height=height;
                    slot.Allowed=FlatPhysicalTrees.AllowsUnderstorey(world,slot.Longitude,slot.Latitude,height,
                        tree.RadiusInTiles*stature*grow) && !FlatPhysicalTrees.Cultivated(world,slot.Longitude,slot.Latitude);
                }
                if(slot.Allowed)Place(tree,slot.Longitude,slot.Latitude,height,slot.Variation,true,pixels,rect);
            }
        }

        // One worker and about 1 MiB of immutable arrays per play session.
        // Sharing across world swaps is safe: there are no scene references.
        static class StartingTrees
        {
            static FlatTreeModels.FirstForms shared;

            internal static FlatTreeModels.FirstForms Open(bool districts)
            {
#if UNITY_EDITOR || UNITY_STANDALONE
                if(!districts || !Application.isPlaying || Application.isMobilePlatform ||
                    !SystemInfo.supportsInstancing || SystemInfo.processorCount<6 ||
                    SystemInfo.systemMemorySize<8192)return null;
                if(shared==null)
                {
                    shared=new FlatTreeModels.FirstForms();
                    Application.quitting+=Reset;
                }
                return shared;
#else
                return null;
#endif
            }

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            static void Reset()
            {
                if(shared==null)return;
                Application.quitting-=Reset;
                shared.Stop();
                shared=null;
            }
        }

        FlatTreeModels.FirstForms firstForms;
        internal void PrepareDistrictTrees()=>firstForms=StartingTrees.Open(world.NaturalProvinces!=null);

        readonly Dictionary<int,(TreeSpecies species,int variant,bool stump,bool street,bool needed)> futureTrees=new();
        int mapTreeFrame=-1;

        Group BuildTreeGroup(int key,TreeSpecies species,int variant,bool detailed,bool stump,bool compact)
        {
            using var measure=buildTreeMesh.Auto();
            bool physical=(key&256)!=0;
            var shape=firstForms?.Find(species,variant,detailed,stump,physical,compact) ??
                (compact ? FlatTreeModels.BuildRegional(species,stump) :
                FlatTreeModels.Build(species,variant,detailed,stump,physical));
            var mesh=shape.Upload(stump?"Harvested tree stump":species+(compact?" regional tree":" geographic tree"));
            mesh.bounds=new Bounds(new Vector3(0,.5f,0),new Vector3(ShadowReach*2,1.28f,ShadowReach*2));
            var group=new Group{Shape=shape,Mesh=mesh};
            groups.Add(key,group);
            return group;
        }

        // Warm visible forms only. A required upload wins over a speculative
        // one and triggers a single resubmission even at a stationary camera.
        bool WarmTreeDetail()
        {
            if(futureTrees.Count==0 || !hasView || mapTreeFrame==Time.frameCount)return false;
            int key=-1;
            foreach(var pair in futureTrees)
            {
                if(pair.Value.street!=(street!=null))continue;
                key=pair.Key;
                if(pair.Value.needed)break;
            }
            if(key<0 || street!=null && !street.ClaimDetail())return false;
            var request=futureTrees[key];
            futureTrees.Remove(key);
            mapTreeFrame=Time.frameCount;
            BuildTreeGroup(key,request.species,request.variant,true,request.stump,false);
            return request.needed;
        }

        void BeginTreeWindow(float stature)
        {
            streetWindow=street!=null && streetOpaque && streetReceives;
            streetOverscan=0;
            if(streetWindow)
            {
                builtFrame=street.Frame;
                streetOverscan=.125f*Mathf.Min(builtFrame.Viewport.width,builtFrame.Viewport.height)/
                    builtFrame.PixelsPerMetre;
            }
            builtStature=stature;
            builtLimit=Mathf.Clamp(UnderstoreyLimit,0,MaxFill);
            detailFloor=0;
            detailCeiling=float.PositiveInfinity;
            (detailedLast,detailedNow)=(detailedNow,detailedLast);
            detailedNow.Clear();
        }

        bool CanReuseStreetWindow(float pixels,float stature)
        {
            // A dual-projection cross-fade still samples the real relief mesh.
            // Only the opaque metre-space transforms survive a chart revision.
            if(!streetWindow || street==null || !streetOpaque || !streetReceives ||
                streetPoseChanged || !hasView || builtLimit!=Mathf.Clamp(UnderstoreyLimit,0,MaxFill) ||
                builtStature!=stature || pixels<detailFloor || pixels>=detailCeiling ||
                lastCityMetres!=nav.CityMetresPerTile || lastCullingMask!=camera.cullingMask)return false;
            var now=street.Frame;
            if(now.Viewport!=builtFrame.Viewport || now.PixelsPerMetre>builtFrame.PixelsPerMetre*1.22f)return false;

            // Bound the footprint of all four ground corners in the old basis.
            // At oblique angles the projection of a raised tree can also enter
            // through the edge. Rebuild whenever the view direction tilts.
            if((now.Forward-builtFrame.Forward).sqrMagnitude>1e-8f)return false;
            float x=builtFrame.Viewport.width*.5f/builtFrame.PixelsPerMetre+streetOverscan-.1f;
            float y=builtFrame.Viewport.height*.5f/builtFrame.PixelsPerMetre+streetOverscan-.1f;
            for(int i=0;i<4;i++)
            {
                var pixel=new Vector2((i&1)==0 ? now.Viewport.xMin : now.Viewport.xMax,
                    (i&2)==0 ? now.Viewport.yMin : now.Viewport.yMax);
                var d=now.Ground(pixel)-builtFrame.Centre;
                if(Mathf.Abs(Vector3.Dot(d,builtFrame.Right))>x ||
                   Mathf.Abs(Vector3.Dot(d,builtFrame.Up))>y)return false;
            }
            return true;
        }

        bool CrownDetail(FlatTreeInstance tree,bool fill,float height,float pixels)
        {
            if(fill || height<=0)return false;
            int key=tree.Tile*FlatPhysicalTrees.SlotsPerTile+tree.Slot;
            bool detailed=NearSurfaceLod.DetailedTree(false,detailedLast.Contains(key),height*pixels);
            if(detailed)
            {
                detailedNow.Add(key);
                detailFloor=Mathf.Max(detailFloor,NearSurfaceLod.RetainTree/height);
            }
            else detailCeiling=Mathf.Min(detailCeiling,NearSurfaceLod.PromoteTree/height);
            return detailed;
        }
    }
}
