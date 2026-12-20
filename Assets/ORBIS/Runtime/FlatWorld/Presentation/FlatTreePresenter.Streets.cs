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
        bool streetOpaque,streetReceives;
        TownSite treeSite;
        PlanetTangentFrame treeBasis;
        static readonly int TreeSunId=Shader.PropertyToID("_FlatSun"),TreeDayId=Shader.PropertyToID("_FlatDayNight");

        // Rounded-up maximum wood radius (below 0.1 height) across both
        // street meshes and all variants. Buttress roots and bark rings must
        // already reserve their space before the 44 px detail transition.
        internal static float StreetRootRatio(TreeSpecies species,bool stump) => stump ? .151f : species switch
        {
            TreeSpecies.Tropical => .122f,
            TreeSpecies.Shrub => .081f,
            TreeSpecies.Birch => .029f,
            TreeSpecies.Palm or TreeSpecies.Pine => .034f,
            _ => .035f
        };

        // CITY_HEIGHT permits a 2.96:1 solar projection. The tallest wind-blown
        // tips reach 4.14 model heights including their horizontal offset.
        internal const float StreetShadowReach=4.2f;
        // Maximum horizontal tip, including the wind envelope of PhysicalTrees.
        // These dimensions are independent of whether the high LOD is loaded.
        internal static float StreetCrownRatio(TreeSpecies species) => species switch
        {
            TreeSpecies.Pine => .44f, TreeSpecies.Birch => .63f,
            TreeSpecies.Palm => .65f, TreeSpecies.Acacia => .87f,
            TreeSpecies.Willow => .72f, TreeSpecies.Shrub => .82f,
            TreeSpecies.Tropical => .77f, _ => .75f
        };

        float GeographicNorth(PlanetLocation where)
        {
            var geo=PlanetCoordinateSystem.LocalFrame(where,default,1);
            var north=FlatScrollNavigator.ChartNorth(geo,treeBasis);
            return Mathf.Atan2(north.x,north.y);
        }

        // A camera pan or detail change does not move a surveyed trunk.
        // Keep only fixed geography and published road/parcel occupancy here.
        // Stations, work plots, rooms and other live exclusions are still
        // checked through the current street view at every placement.
        struct StreetFooting
        {
            internal Vector3 Point;
            internal float North,Radius;
            internal Vector4 WallA,WallB;
            internal bool Surveyed,Blocked,Trimmed;
            internal int Revision,SightRevision;
        }
        readonly Dictionary<int,StreetFooting> streetRoots=new();

        readonly List<(CityPoint offset,PlanetTangentFrame chart)> nearbyWalls=new(8);
        static readonly int WallAId=Shader.PropertyToID("_TreeWallA"),WallBId=Shader.PropertyToID("_TreeWallB");

        // A line through the closest point of a convex eave separates the
        // trunk from the whole building. Express the line in the original
        // local coordinates of the tree so both detail meshes use it.
        internal static void FitStreetCrown(CityRoadCover cover,PlanetLocation root,float heightInTiles,
            float reach,float yaw,List<(CityPoint offset,PlanetTangentFrame chart)> walls,out Vector4 a,out Vector4 b)
        {
            a=b=default;
            cover.CrownWalls(root,heightInTiles*reach,walls);
            if(walls.Count==0)return;
            var geo=PlanetCoordinateSystem.LocalFrame(root,default,1);
            Vector2 first=default,second=default,third=default;
            float extra=0;
            foreach(var wall in walls)
            {
                var north=FlatScrollNavigator.ChartNorth(geo,wall.chart);
                double d2=CityPoint.Dot(wall.offset,wall.offset);
                if(d2<1e-20)continue;
                var normal=wall.offset.Rotate(yaw+Mathf.Atan2(north.x,north.y))*(heightInTiles/d2);
                var q=new Vector2((float)normal.X,(float)normal.Y);
                // Reserve the three closest faces. In a tight courtyard the
                // fourth and more distant roofs bound only the outermost tips.
                if(q.sqrMagnitude>first.sqrMagnitude)(first,q)=(q,first);
                if(q.sqrMagnitude>second.sqrMagnitude)(second,q)=(q,second);
                if(q.sqrMagnitude>third.sqrMagnitude)(third,q)=(q,third);
                extra=Mathf.Max(extra,q.sqrMagnitude);
            }
            a=new Vector4(first.x,first.y,second.x,second.y);
            b=new Vector4(third.x,third.y,Mathf.Sqrt(extra),1);
        }

        // Mirror PhysicalTrees after seasonal expansion and wind. Ease only
        // the tips approaching a wall and keep the stem, height and far side.
        internal static Vector3 FitStreetTip(Vector3 p,Vector4 a,Vector4 b)
        {
            if(b.w==0 || p.y<=.1f)return p;
            float q=Mathf.Max(p.x*a.x+p.z*a.y,p.x*a.z+p.z*a.w);
            q=Mathf.Max(q,p.x*b.x+p.z*b.y);
            if(b.z>0)q=Mathf.Max(q,b.z*Mathf.Sqrt(p.x*p.x+p.z*p.z));
            if(q>.78f)
            {
                float k=(1-.0484f/(q-.56f))/q;
                p.x*=k;
                p.z*=k;
            }
            return p;
        }

        bool StreetPlant(FlatTreeInstance tree,PlanetLocation where,float height,float variation,bool fill,out StreetFooting footing)
        {
            int key=tree.Tile*FlatPhysicalTrees.SlotsPerTile+tree.Slot;
            bool cache=!fill && (uint)tree.Slot<FlatPhysicalTrees.SlotsPerTile;
            float radius=.09f+height*StreetRootRatio(tree.Species,tree.IsStump);
            bool update=false;
            footing=default;
            bool known=cache && streetRoots.TryGetValue(key,out footing);
            if(!known)footing=new StreetFooting { Point=street.TreeRoot(where) };
            if(!street.Frame.Visible(footing.Point,height*StreetShadowReach+1+streetOverscan))
            {
                // Keep the chart projection of nearby offscreen trunks as the
                // camera travels. Do not evict surveyed roots for the fringe.
                if(!known && cache && streetRoots.Count<4096)streetRoots[key]=footing;
                return false;
            }
            // Include hidden trunks as well. Removing the obstruction before
            // culling can uncover one. The site chart is azimuthal equidistant,
            // so its distance to the origin bounds the spherical chord.
            float reachMetres=Mathf.Max(radius,height*StreetCrownRatio(tree.Species));
            streetRootReach=Mathf.Max(streetRootReach,footing.Point.magnitude+reachMetres);
            // A new road in a distant district cannot change this trunk or its
            // eaves. Include the full wind envelope, beyond the root margin.
            if(!footing.Surveyed || footing.Radius!=radius ||
                (footing.Revision!=roadRevision && roadCover!=null && roadCover.ChangedNear(where,
                    Mathf.Max(radius/streetMetres,height/streetMetres*StreetCrownRatio(tree.Species)),footing.Revision)))
            {
                footing=new StreetFooting { Point=footing.Point,Radius=radius,Surveyed=true };
                ProfileFirstPlant(FirstPlant.Clearance,true);
                footing.Blocked=roadCover?.Covers(where,footing.Radius/streetMetres)==true;
                if(!footing.Blocked)
                {
                    footing.North=GeographicNorth(where);
                    if(!tree.IsStump && roadCover!=null)
                        FitStreetCrown(roadCover,where,height/streetMetres,StreetCrownRatio(tree.Species),
                            variation*Mathf.PI*2,nearbyWalls,out footing.WallA,out footing.WallB);
                }
                ProfileFirstPlant(FirstPlant.Clearance,false);
                update=true;
            }
            else if(footing.Revision!=roadRevision)update=true;
            if(!footing.Blocked && !tree.IsStump && footing.SightRevision!=treeSights)
            {
                // Recover the original eave limits only where a previous
                // street fixture actually cut the canopy. A light cycle never
                // invalidates the survey, even at a stationary camera.
                float reach=StreetCrownRatio(tree.Species),yaw=variation*Mathf.PI*2;
                if(footing.Trimmed)
                {
                    footing.WallA=footing.WallB=default;
                    if(roadCover!=null)FitStreetCrown(roadCover,where,height/streetMetres,reach,
                        yaw,nearbyWalls,out footing.WallA,out footing.WallB);
                }
                ProfileFirstPlant(FirstPlant.Signals,true);
                footing.Trimmed=street.FitStreetSight(footing.Point,height,height*reach,yaw+footing.North,
                    ref footing.WallA,ref footing.WallB);
                ProfileFirstPlant(FirstPlant.Signals,false);
                footing.SightRevision=treeSights;
                update=true;
            }
            if(update && cache)
            {
                footing.Revision=roadRevision;
                if(streetRoots.Count>=8192)streetRoots.Clear();
                streetRoots[key]=footing;
            }
            if(footing.Blocked)return false;
            ProfileFirstPlant(FirstPlant.Ground,true);
            bool clear=street.CanRoot(where,footing.Point,footing.Radius,height) &&
                !street.MasksFloor(footing.Point,height,height*.62f,height*.62f,new CityPoint(1,0));
            ProfileFirstPlant(FirstPlant.Ground,false);
            return clear;
        }

        int treeNeighbours,workRoots,treeSights;
        bool streetPoseChanged,fallingTree,streetSubmissionDirty;
        float streetRootReach;

        // One set of species meshes, harvest identities, weather and motion
        // parameters. Only the final transform changes at street magnification.
        internal void TickStreets(LivingCitySurface view)
        {
            if (disposed) return;
            // A new street plane, harvest location or shadow receiver needs new
            // transforms, but does not invalidate the padded geographic survey.
            int sights=view.RefreshTreeSights();
            bool moving=view.FieldLumberInMotion;
            streetClipChanged=!treeClip.Equals(view.Frame.Clip);
            streetPoseChanged=streetSubmissionDirty || moving || fallingTree || treeSights!=sights || street!=view || treeSite!=view.Site || treeRoom!=view.OpenRoom || treePlan!=view.Plan ||
                streetOpaque!=view.StreetsOpaque || streetReceives!=view.ReceivesStreetShadows ||
                treeNeighbours!=view.AdjacentSites || workRoots!=view.RootRevision;
            treeSights=sights;
            fallingTree=moving;
            streetReceives=view.ReceivesStreetShadows;
            if(treeSite!=view.Site || treePlan!=view.Plan || workRoots!=view.RootRevision)streetRoots.Clear();
            if(treeSite!=view.Site)
            {
                treeBasis=PlanetCoordinateSystem.LocalFrame(view.Site.Location,default,1);
                yardSurvey.Clear();
            }
            treeSite=view.Site;
            treeClip=view.Frame.Clip;
            workRoots=view.RootRevision;
            street=view;
            treePlan=view.Plan;
            treeRoom=view.OpenRoom;
            streetOpaque=view.StreetsOpaque;
            treeNeighbours=view.AdjacentSites;
            vegetationRequested=true;
            PrepareView(true);
            streetPoseChanged=streetClipChanged=streetSubmissionDirty=false;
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
            if(!shadows)street.BindFieldSight(m);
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
        readonly Dictionary<(double,double),(float eaves,float north,int revision,int sights,Vector4 a,Vector4 b,double limit)> yardSurvey=new();
        CityRoadCover yardCover;
        int yardRevision,plantingRevision;
        Vector3 courtyardShadow;

        // Lazy per-draw spatial index: one copy of each street-space root.
        // The canopy may overhang a booth without touching its footprint.
        readonly Dictionary<Vector2Int,int> yardBins=new();
        readonly List<(Vector3 root,int next)> yardRoots=new();
        bool yardIndexed;
        Vector3 onlyYardRoot;
        float yardPadding;
        static int RootBin(float x)=>Mathf.FloorToInt(x*.125f);
        static Vector3 YardFoot(in Drawn d)
        {
            var m=d.Batch.Street[d.BatchIndex];
            float wood=.105f+d.Scale*StreetRootRatio(d.Tree.Species,d.Tree.IsStump);
            return new Vector3(m.m03,wood,m.m23);
        }
        void IndexYardRoots()
        {
            yardBins.Clear();
            yardRoots.Clear();
            yardPadding=0;
            foreach(var d in drawn)
            {
                if(d.Batch.Street==null)continue;
                var root=YardFoot(d);
                var key=new Vector2Int(RootBin(root.x),RootBin(root.z));
                yardBins.TryGetValue(key,out int head);
                yardRoots.Add((root,head));
                yardBins[key]=yardRoots.Count;
                yardPadding=Mathf.Max(root.y,yardPadding);
            }
            yardIndexed=true;
        }

        internal bool FitYardRoots(Vector3 centre,float radius,ref Vector3 at,ref float scale)
        {
            if(street==null || !IsDrawingModels || drawn.Count==0)return true;
            if(drawn.Count>1)return FitYardGrid(centre,radius,ref at,ref scale);

            // A tightly built district can have hundreds of garden trees
            // but just one geographic trunk. Apply the same cell bounds and
            // two passes directly without constructing a one-entry grid.
            if(!yardIndexed)
            {
                var d=drawn[0];
                onlyYardRoot=d.Batch.Street==null ? default : YardFoot(d);
                yardIndexed=true;
            }
            var root=onlyYardRoot;
            if(root.y==0)return true;
            float extent=radius+root.y;
            int x=RootBin(root.x),z=RootBin(root.z);
            if(x<RootBin(centre.x-extent) || x>RootBin(centre.x+extent) ||
               z<RootBin(centre.z-extent) || z>RootBin(centre.z+extent))return true;
            return FitAtRoot(root,centre,radius,ref at,ref scale,0) &&
                (scale>=1 || FitAtRoot(root,centre,radius,ref at,ref scale,1));
        }

        static bool FitAtRoot(Vector3 root,Vector3 centre,float radius,ref Vector3 at,ref float scale,int pass)
        {
            float dx=at.x-root.x,dz=at.z-root.z;
            float reach=radius*scale+root.y;
            if(dx*dx+dz*dz>=reach*reach)return true;
            // A second trunk can invalidate a shift made for the first.
            if(pass!=0)return false;
            float x=centre.x-root.x,z=centre.z-root.z;
            float r=Mathf.Sqrt(x*x+z*z);
            if(r<.001f)return false;
            float fit=Mathf.Min(scale,(radius+r-root.y-.03f)/(2*radius));
            if(fit<.5f)return false;
            float move=(1-fit)*radius/r;
            at=centre+new Vector3(x*move,0,z*move);
            scale=fit;
            return true;
        }

        bool FitYardGrid(Vector3 centre,float radius,ref Vector3 at,ref float scale)
        {
            if(!yardIndexed)IndexYardRoots();
            // All possible placements remain in the original reserved disc.
            float extent=radius+yardPadding;
            int x0=RootBin(centre.x-extent),x1=RootBin(centre.x+extent);
            int z0=RootBin(centre.z-extent),z1=RootBin(centre.z+extent);
            for(int pass=0;pass<2;pass++)
            {
                for(int i=x0;i<=x1;i++)
                for(int j=z0;j<=z1;j++)
                {
                    if(!yardBins.TryGetValue(new Vector2Int(i,j),out var head))continue;
                    while(head!=0)
                    {
                        var entry=yardRoots[head-1];
                        head=entry.next;
                        if(!FitAtRoot(entry.root,centre,radius,ref at,ref scale,pass))return false;
                    }
                }
                if(scale>=1)return true;
            }
            return true;
        }

        internal void BeginCourtyardTrees()
        {
            yardIndexed=false;
            // Match CITY_HEIGHT's local sun and minimum solar elevation. Test
            // the projected shadow only on the side it can actually reach.
            var ground=nav.SurfaceMaterial;
            if(ground)
            {
                var light=ground.GetVector(TreeSunId);
                var local=treeBasis.DirectionToLocal(new PlanetVector(light.x,light.y+1e-7,light.z));
                var sun=new Vector3((float)local.X,(float)local.Z,(float)local.Y).normalized;
                var key=new Vector3(-.45f,.75f,.60f).normalized;
                var ray=Vector3.LerpUnclamped(key,sun,ground.GetFloat(TreeDayId)).normalized;
                courtyardShadow=ray.y>.012f ? new Vector3(-ray.x,0,-ray.z)/Mathf.Max(.32f,ray.y) : Vector3.zero;
            }
            else courtyardShadow=Vector3.zero;
            foreach(var group in courtyardTrees.Values)
            {
                group.Count=0;
                foreach(var batch in group.Batches)batch.Count=0;
            }
        }

        static float YardHeight(TreeSpecies species,uint hash)
        {
            float metres=species==TreeSpecies.Shrub ? 1.6f : species==TreeSpecies.Palm ? 5.8f : 4.1f;
            return metres*(.9f+.22f*((hash&65535)/65536f));
        }

        // Every crown fits inside one tree height. Eight metres covers
        // all ordinary saplings. A neighbouring district can use a larger
        // scale, so revisit a cached search if its reach no longer suffices.
        // Retain the original .08 tile cap at every map resolution.
        static double YardEaveLimit(float height,float metresPerTile) =>
            metresPerTile>0 ? System.Math.Min(.08,System.Math.Max(8.0,height)/metresPerTile) : .08;

        internal bool CourtyardVisible(int tile,Vector3 position,float scale,uint hash)
        {
            if(street==null || !IsDrawingModels || (uint)tile>=world.Count)return false;
            var species=world.Facts.Trees[tile];
            float height=YardHeight(species,hash)*scale;
            var frame=street.Frame;
            if(frame.Visible(position,1.5f*height+.2f))return true;
            if(courtyardShadow==Vector3.zero)return false;
            // Bounds of a swept vertical stem in the ground plane. The colour
            // and shadow submissions share this list, even off the screen edge.
            var half=courtyardShadow*((position.y+1.21f*height)*.5f);
            var delta=position+half-frame.Centre;
            float pad=height*StreetCrownRatio(species)+.5f;
            return Mathf.Abs(Vector3.Dot(delta,frame.Right)) <= frame.Viewport.width*.5f/frame.PixelsPerMetre+
                       pad+Mathf.Abs(Vector3.Dot(half,frame.Right)) &&
                   Mathf.Abs(Vector3.Dot(delta,frame.Up)) <= frame.Viewport.height*.5f/frame.PixelsPerMetre+
                       pad+Mathf.Abs(Vector3.Dot(half,frame.Up));
        }

        internal int CourtyardRoadVersion
        {
            get
            {
                var cover=nav.StreetCover;
                int version=cover?.Revision ?? -1;
                if(cover!=yardCover || version!=yardRevision)
                {
                    if(cover!=yardCover)yardSurvey.Clear();
                    yardCover=cover;
                    yardRevision=version;
                    unchecked { plantingRevision++; }
                }
                return plantingRevision;
            }
        }
        internal bool CourtyardOnRoad(PlanetLocation where,float radians) =>
            nav.StreetCover?.Covers(where,radians/tileAngle)==true;

        internal bool CourtyardTree(int tile,PlanetLocation where,Vector3 position,float scale,uint hash)
        {
            if (!IsDrawingModels || !streetCrown || (uint)tile>=world.Count)return false;
            var species=world.Facts.Trees[tile];
            float phase=(hash&65535)/65536f;
            float height=YardHeight(species,hash)*scale;
            // A decorative sapling keeps its roots and entire mesh. Only its
            // mature size is limited by a nearby eave, never by the pavement.
            _=CourtyardRoadVersion;
            var address=(where.Longitude,where.Latitude);
            double limit=YardEaveLimit(height,streetMetres);
            if(!yardSurvey.TryGetValue(address,out var survey) || survey.limit<limit ||
                (survey.revision!=yardRevision && yardCover?.ChangedNear(where,.08,survey.revision)==true))
            {
                ProfileFirstPlant(FirstPlant.YardEaves,true);
                survey=((float)(yardCover?.RoofClearance(where,limit) ?? limit),GeographicNorth(where),
                    yardRevision,0,default,default,limit);
                ProfileFirstPlant(FirstPlant.YardEaves,false);
                if(yardSurvey.Count>=4096)yardSurvey.Clear();
                yardSurvey[address]=survey;
            }
            else if(survey.revision!=yardRevision)
            {
                survey.revision=yardRevision;
                yardSurvey[address]=survey;
            }
            height=Mathf.Min(height,survey.eaves*streetMetres/StreetCrownRatio(species));
            if(height<=0)return false;
            float pixels=height*street.Frame.PixelsPerMetre;
            int variant=(int)(hash>>19)%2;
            int first=4*(int)species+variant*2;
            if(pixels>=32 && !courtyardTrees.ContainsKey(first+1) && street.ClaimDetail())
            {
                var high=FlatTreeModels.Build(species,variant,true,false,true);
                courtyardTrees.Add(first+1,new Group { Shape=high,Mesh=high.Upload(species+" courtyard close") });
            }
            bool close=pixels>=NearSurfaceLod.PromoteTree && courtyardTrees.ContainsKey(first+1);
            int key=first+(close?1:0);
            if (!courtyardTrees.TryGetValue(key,out var group))
            {
                ProfileFirstPlant(FirstPlant.YardMesh,true);
                var shape=firstForms?.Find(species,variant,close,false,true,false) ??
                    FlatTreeModels.Build(species,variant,close,false,true);
                group=new Group { Shape=shape,Mesh=shape.Upload(species+" courtyard") };
                courtyardTrees.Add(key,group);
                ProfileFirstPlant(FirstPlant.YardMesh,false);
            }
            int k=group.Count/BatchSize,i=group.Count%BatchSize;
            if(k==group.Batches.Count)group.Batches.Add(new Batch {Street=new Matrix4x4[BatchSize]});
            var set=group.Batches[k];
            float yaw=phase*Mathf.PI*2;
            if(survey.sights!=treeSights)
            {
                survey.a=survey.b=default;
                street.FitStreetSight(position,height,height*StreetCrownRatio(species),yaw+survey.north,
                    ref survey.a,ref survey.b);
                survey.sights=treeSights;
                yardSurvey[address]=survey;
            }
            if(survey.b.w!=0 || set.WallA!=null)
            {
                set.WallA??=new Vector4[BatchSize];
                set.WallB??=new Vector4[BatchSize];
                set.WallA[i]=survey.a;
                set.WallB[i]=survey.b;
            }
            set.Street[i]=Matrix4x4.TRS(position,Quaternion.Euler(0,(yaw+survey.north)*Mathf.Rad2Deg,0),Vector3.one*height);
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
                        if(batch.WallA!=null)
                        {
                            batch.Properties.SetVectorArray(WallAId,batch.WallA);
                            batch.Properties.SetVectorArray(WallBId,batch.WallB);
                        }
                    }
        }

        internal void LeaveStreets(LivingCitySurface view)
        {
            if (street!=view) return;
            street=null;
            treePlan=null;
            treeRoom=null;
            treeSite=null;
            streetRoots.Clear();
            yardSurvey.Clear();
            streetOpaque=streetReceives=streetSubmissionDirty=false;
            hasView=false;
        }
    }
}
