using System;
using System.Collections.Generic;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatTreePresenter
    {
        const int MaxGrassTufts = 2048;
        const int MovingGrassTufts = 1024;
        int grassMovedFrame=-2;
        bool movingGrass;
        readonly List<int> grassWindow=new();
        readonly List<int>[] movingBands=new List<int>[16];
        PlanetLocation grassWindowCentre;
        float grassWindowPixels;
        int grassWindowLod;
        Rect grassWindowRect;
        Quaternion grassWindowRotation;

        bool UpdateGrassMotion(bool preCull,float nextWeight)
        {
            if(preCull)return false;
            if(nextWeight>0 && hasView && (nav.IsPointerDragging || nav.CenterTile!=lastCentre || nav.PixelsPerTile!=lastPixels))
                grassMovedFrame=Time.frameCount;
            bool next=nextWeight>0 && Time.frameCount-grassMovedFrame<2;
            bool changed=next!=movingGrass;
            movingGrass=next;
            return changed;
        }
        static readonly int GrassClockId = Shader.PropertyToID("_GrassClock"), GrassGeoId = Shader.PropertyToID("_GrassGeo"),
            GrassLifeId = Shader.PropertyToID("_GrassLife"), GrassFlowId = Shader.PropertyToID("_GrassFlow");
        readonly Group[] grassGroups = new Group[24];
        readonly List<FlatGrassSite> grassSites = new List<FlatGrassSite>();
        readonly Dictionary<int,Vector3> grassSeason = new Dictionary<int,Vector3>();
        Material grassMaterial, grassShadow;
        const string GrassPath = "ORBIS/FlatWorld/PhysicalGrassMaterial";
        ResourceRequest grassRequest;
        PlanetLocation grassCentre;
        double grassRadius;
        float grassWeight, cachedRank;
        // Sites are geographic and retain their order until the next survey.
        // Cache only the answer from the paid road/parcel overlay; screen
        // visibility, blade density, season and wind are always evaluated live.
        byte[] grassRoadMask = Array.Empty<byte>();
        CityRoadCover grassRoads;
        int grassRoadRevision,warmStep,warmRoot,warmSlices,warmFrame=-1;
        float grassRoadMetre;
        bool grassRoadBanks;
        bool StreetBanks => street!=null && nav.StreetCover!=null && !nav.StreetCover.Empty;
        FlatGrassSites.RootSurvey grassSurvey;
        // A zoom step can add a rank band and reorder the site list. Keep the
        // previous terrain addresses as well as the faster per-list mask. A
        // hash collision only costs a fresh survey; both coordinates must match.
        struct GrassBorder
        {
            internal double Lon,Lat;
            internal byte Answer;
            internal int Revision;
            internal bool Patch;
        }
        GrassBorder[] grassBorders;
        byte GrassOnRoad(FlatGrassSite site,PlanetLocation location,float metre)
        {
            grassBorders??=new GrassBorder[8192];
            int index=(int)(site.Variation*grassBorders.Length)&(grassBorders.Length-1);
            ref var entry=ref grassBorders[index];
            // Keep larger colonies together without tying them to the camera.
            uint block = unchecked((uint)(PlanetCoordinateSystem.MapU(location)*world.Width*7)*0x9e3779b9u +
                                   (uint)(PlanetCoordinateSystem.MapV(location)*world.Height*7)*0x85ebca6bu);
            bool patch=grassRoadBanks && (site.Bank || (!site.Sedge && site.LodRank < .18f+.26f*FMath.Unit(block)));
            if(entry.Answer!=0 && entry.Lon==site.Longitude && entry.Lat==site.Latitude && entry.Patch==patch &&
                !grassRoads.ChangedNear(location,(patch?.52:.12)*metre,entry.Revision))
            {
                entry.Revision=grassRoadRevision;
                return entry.Answer;
            }
            entry.Revision=grassRoadRevision;
            entry.Patch=patch;
            entry.Lon=site.Longitude;
            entry.Lat=site.Latitude;
            // Ordinary tufts still fit along tight kerbs. Check the larger
            // rosette only if there is room for a root in the first place.
            if(grassRoads.Covers(location,.12*metre))entry.Answer=1;
            else entry.Answer=patch && !grassRoads.Covers(location,.52*metre)?(byte)3:(byte)2;
            return entry.Answer;
        }
        bool GrassOverlayChanged(float metre) => grassRoadBanks!=StreetBanks || grassRoadMetre!=metre || grassRoads!=nav.StreetCover;
        bool GrassSurveyChanged(float metre) => GrassOverlayChanged(metre) || grassRoadRevision!=(nav.StreetCover?.Revision??0);
        bool SameGrassSurvey(float pixels)
        {
            float metre=GrassMetre(pixels);
            if(GrassOverlayChanged(metre) || grassRadius<=0)return false;
            if(grassRoads==null || grassRoadRevision==grassRoads.Revision)return true;
            if(grassRoads.ChangedNear(grassCentre,grassRadius/tileAngle+.52*metre,grassRoadRevision))return false;
            grassRoadRevision=grassRoads.Revision;
            return true;
        }
        void ClearGrassRoadMask(float metre)
        {
            if(grassRoadMask.Length<grassSites.Count)grassRoadMask=new byte[Mathf.NextPowerOfTwo(grassSites.Count)];
            else Array.Clear(grassRoadMask,0,grassSites.Count);
            if(grassBorders!=null && GrassOverlayChanged(metre))Array.Clear(grassBorders,0,grassBorders.Length);
            warmRoot=0;
            grassWindowPixels=0;
            grassRoadBanks=StreetBanks;
            grassRoadMetre=metre;
            grassRoads=nav.StreetCover;
            grassRoadRevision=grassRoads?.Revision??0;
        }
        int grassCount, cachedBands;
        bool triedGrassMaterial, grassCastsShadows;
        static readonly Unity.Profiling.ProfilerMarker collectGrassSites=new("ORBIS.Plants.GrassSurvey");
        static readonly Unity.Profiling.ProfilerMarker primeGrassSites=new("ORBIS.Plants.GrassPrime");
        static readonly Unity.Profiling.ProfilerMarker warmGrassRoads=new("ORBIS.Plants.GrassRoads");
        static readonly Unity.Profiling.ProfilerMarker placeGrassSites=new("ORBIS.Plants.GrassProject");
        static readonly Unity.Profiling.ProfilerMarker buildGrassMesh=new("ORBIS.Plants.GrassMesh");

#if UNITY_EDITOR
        bool suppressGrass, hideGrass;
        float? validationGrassClock;
        Vector2? validationGrassWind;
        internal int GrassTuftsInView => grassWeight > 0 ? grassCount : 0;
        internal int SedgesInView
        {
            get
            {
                if (grassWeight <= 0) return 0;
                int total = 0;
                for (int i = 0; i < grassGroups.Length; i++)
                    if (i%6 >= 3 && grassGroups[i] != null) total += grassGroups[i].Count;
                return total;
            }
        }
        internal int GrassBatchesInView
        {
            get
            {
                int count = 0;
                if (grassCount > 0)
                    foreach (var group in grassGroups)
                        if (group != null) count += (group.Count + BatchSize - 1) / BatchSize;
                return count;
            }
        }
        internal bool SuppressGrassForValidation
        {
            get => suppressGrass;
            set { if (suppressGrass != value) { suppressGrass = value; hasView = false; } }
        }
        internal bool HideGrassGeometryForValidation
        {
            get => hideGrass;
            set { if (hideGrass != value) { hideGrass = value; hasView = false; } }
        }
        internal float? GrassClockForValidation
        {
            get => validationGrassClock;
            set { validationGrassClock = value; if (grassMaterial) SetGrassClock(timeDrawn); }
        }
        internal Vector2? GrassWindForValidation
        {
            get => validationGrassWind;
            set { if (validationGrassWind != value) { validationGrassWind = value; hasView = false; } }
        }
#endif

        float GrassVisibility(float pixels)
        {
            float pixelsPerMetre = pixels * GrassMetre(pixels);
            if (!IsDrawingModels || !nav.IsFlat || (camera.cullingMask & (1 << layer)) == 0 || !SystemInfo.supportsInstancing)
                return 0;
#if UNITY_EDITOR
            if (suppressGrass) return 0;
#endif
            // Read the material while approaching the streets. The first visible
            // blade need not pay for a disk read, two materials and the survey.
            // A direct jump from orbit still builds the same full first frame.
            if (!triedGrassMaterial && grassRequest==null && pixelsPerMetre<=2.1f)
            {
                if (pixelsPerMetre>1) grassRequest=Resources.LoadAsync<Material>(GrassPath);
                return 0;
            }
            if (!triedGrassMaterial)
            {
                if (pixelsPerMetre<=2.1f && !grassRequest.isDone) return 0;
                var template = grassRequest?.asset as Material ?? Resources.Load<Material>(GrassPath);
                grassRequest=null;
                triedGrassMaterial = true;
                if (template && template.shader && template.shader.isSupported)
                {
                    grassMaterial = new Material(template) { hideFlags = HideFlags.DontSave, enableInstancing = true };
                    grassShadow = new Material(grassMaterial) { hideFlags = HideFlags.DontSave };
                    grassShadow.SetFloat("_GrassContact",1);
                    grassShadow.SetFloat("_GrassZWrite",0);
                }
            }
            if (pixelsPerMetre<=6) return 0;
            // Below two screen pixels per blade the ground colour carries the coverage.
            float weight=grassMaterial ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(6,15,pixelsPerMetre)) : 0;
            // RebuildGrass skips every tuft below this threshold, even at full rank.
            return weight>=.01f ? weight : 0;
        }

        float GrassMetre(float pixels)
        {
            if(street!=null)return 1/streetMetres;
            // Keep the regional symbols outside survey coverage. In a
            // district, hiding the meadow before entry avoids a second
            // 6 px/m transition as the smaller metric ruler takes over.
            if(streetMetres>0 && nav.GroundMetre<FlatScrollNavigator.RegionalMetre)
                return 1/streetMetres;
            return StreetScale(pixels,streetMetres,FlatScrollNavigator.RegionalMetre,1f,.84f);
        }

        // Keep the original sparse meadow and grow successively finer layers at street zoom.
        // A stable per-root rank thins only the last layer, independent of the camera position.
        void GrassLayers(float pixels,Rect rect,out int bands,out float admitted,out float ramp,out float tier)
        {
            float area = Mathf.Max(1,rect.width * rect.height);
            float density = pixels / 1500f * Mathf.Min(1,Mathf.Sqrt(1440f*900f/area));
            bands = FlatGrassSites.BandsPerTile;
            admitted = Mathf.Min(1.08f,density*density);
            if (streetMetres > 0 && pixels > StreetStart)
            {
                float target = Mathf.Min(streetMetres * .66f, density * FlatGrassSites.BandsPerTile);
                while (bands < FlatGrassSites.MaxBands && target > bands * 1.15f) bands *= 2;
                if (bands > FlatGrassSites.BandsPerTile)
                    admitted = 1.08f * Mathf.InverseLerp(.575f,1.15f,target/bands);
            }
            // A fixed rank ramp is wider than the entire lottery on a large display at low zoom.
            // Narrow it there so a dense wetland does not exhaust the draw budget in scanline order.
            ramp = Mathf.Clamp(admitted*.35f,.002f,.08f);
            tier = Mathf.Min(1,Mathf.Ceil((admitted+ramp)*32)/32f);
        }

        void PrepareGrassSurvey()
        {
            grassSurvey??=new FlatGrassSites.RootSurvey();
            grassSurvey.StreetBanks=StreetBanks;
        }

        void CollectGrass(PlanetLocation centre,double radius,int bands,float tier)
        {
            using var measure=collectGrassSites.Auto();
            PrepareGrassSurvey();
            grassWindowPixels=0;
            FlatGrassSites.CollectLocal(world,centre.Longitude,centre.Latitude,radius,grassSites,bands,tier,grassSurvey);
        }

        partial void TraceFirstMeadow(int key);
        Group GrassGroup(int key)
        {
            if(grassGroups[key]!=null)return grassGroups[key];
            using var measure=buildGrassMesh.Auto();
            ProfileFirstPlant(FirstPlant.GrassLookup,true);
            var shape=firstForms?.FirstMeadow(key);
            ProfileFirstPlant(FirstPlant.GrassLookup,false);
            ProfileFirstPlant(FirstPlant.GrassBind,true);
            var mesh=shape?.Upload() ?? FlatGrassModels.Build(key%6>=3,key%3,key%12>=6,key>=12);
            ProfileFirstPlant(FirstPlant.GrassBind,false);
            if(shape!=null)TraceFirstMeadow(key);
            return grassGroups[key]=new Group{Mesh=mesh};
        }

        // Distribute cold mesh uploads over wheel steps. Building a mesh
        // does not admit a root or submit a batch before its normal rank.
        bool WarmGrassShape(bool simple)
        {
            for(int i=0;i<12;i++)
            {
                int key=(simple?6:0)+(i<6?12:0)+i%6;
                if(grassGroups[key]!=null || (key>=12 && !StreetBanks))continue;
                GrassGroup(key);
                return true;
            }
            return false;
        }

        // A pending district has no actors or street geometry. Only a
        // reusable base mesh and the terrain memo belong here. Both are
        // already owned by this presenter and survive a change of site.
        internal bool PrimeEntryGrass(bool shape)
        {
            if(disposed || street!=null || !IsDrawingModels || !nav || !camera || !grassMaterial ||
                grassWeight>0 || streetMetres<=0 || grassSurvey!=null || warmStep!=0 ||
                warmFrame==Time.frameCount)return false;
#if UNITY_EDITOR
            if(suppressGrass)return false;
#endif
            int key=nav.StreetCover?.Empty==false ? FlatGrassModels.SimpleBank : FlatGrassModels.SimpleMeadow;
            if(shape && grassGroups[key]==null)
            {
                warmFrame=Time.frameCount;
                GrassGroup(key);
                return true;
            }
            WarmGrass(nav.ChartCentre,nav.PixelsPerTile,false,true);
            return false;
        }

        // Spread the first cold bank/river survey over approaching wheel frames.
        // Partial surveys seed only the terrain memo. Publish the entire ordered
        // cap at once, and use the normal synchronous path for a direct jump.
        void WarmGrass(PlanetLocation centre,float pixels,bool changedState,bool preview=false)
        {
            if(changedState){grassRadius=0;warmStep=0;}
            // A fully visible but stationary district has spare approach
            // frames. Prime its geographic rows before the wheel also needs
            // footpaths and transit. A late camera pass must not prime twice.
            if((!preview && street==null) || !grassMaterial || pixels<lastPixels || pixels<2.15f*streetMetres ||
                warmFrame==Time.frameCount)return;
            warmFrame=Time.frameCount;
#if UNITY_EDITOR
            if(suppressGrass)return;
#endif
            var rect=camera.pixelRect;
            float first=6.85f*streetMetres;
            GrassLayers(first,rect,out int bands,out _,out _,out float tier);
            // Start the rolling mesh upload with the terrain rows, so the
            // first visible frame never has to build all twelve forms at once.
            // On a settled approach use the remaining frames for detail,
            // still just one upload per frame. These forms stay hidden until
            // 15 px/m and share exactly the same roots as a direct jump.
            if(!preview && !WarmGrassShape(true) && pixels==lastPixels)WarmGrassShape(false);
            double radius=tileAngle*Math.Min(FlatGrassSites.LocalRadiusInTiles(bands,tier),
                .90*rect.size.magnitude/first+4/streetMetres);
            if(grassSurvey?.StreetBanks==StreetBanks && cachedBands==bands && cachedRank>=tier && grassRadius>=radius*.9 &&
                Distance(grassCentre,centre)<radius*.15)
            {
                // The terrain list is complete. Use the remaining approach
                // frames to spread the first road queries over small batches.
                using var measure=warmGrassRoads.Auto();
                float metre=1/streetMetres;
                if(GrassSurveyChanged(metre) && !SameGrassSurvey(pixels))ClearGrassRoadMask(metre);
                if(grassRoads==null || grassRoads.Empty)return;
                int end=Math.Min(grassSites.Count,warmRoot+256);
                for(;warmRoot<end;warmRoot++)
                {
                    if(grassRoadMask[warmRoot]!=0)continue;
                    var site=grassSites[warmRoot];
                    grassRoadMask[warmRoot]=GrassOnRoad(site,new PlanetLocation(site.Longitude,site.Latitude),metre);
                }
                return;
            }
            // Reserve one adjacent rank if the cap and the candidate budget
            // can contain it. Actual visual admission still uses GrassLayers.
            float initial=tier;
            float next=tier+1f/32;
            double cells=radius/tileAngle*bands;
            if(next<=tier*1.6f && Math.PI*cells*cells*next<FlatGrassSites.MaxLocalSites &&
                radius<tileAngle*FlatGrassSites.LocalRadiusInTiles(bands,next))tier=next;
            grassRadius=0;
            // A late harvest/terrain revision can invalidate a completed cap
            // just before the first visible blades. Finish the replacement in
            // the remaining approach frames without publishing a partial cap.
            if(warmStep==0)warmSlices=pixels>=5.3f*streetMetres ? 3 : pixels==lastPixels ? 16 : 10;
            if(++warmStep<warmSlices)
            {
                using var measure=primeGrassSites.Auto();
                // Reserve the common first cap once. Growing from four slots
                // at publication used to copy every preceding buffer too.
                if(grassSites.Capacity<4096)grassSites.Capacity=4096;
                PrepareGrassSurvey();
                // A different overlay, seasonal waterline or terrain edit
                // invalidates the memo in RootSurvey.Begin before reuse.
                if(preview)grassSurvey.StreetBanks=nav.StreetCover?.Empty==false;
                FlatGrassSites.PrimeRows(world,centre.Longitude,centre.Latitude,radius,tier,grassSurvey,warmStep-1,warmSlices,bands);
                return;
            }
            CollectGrass(centre,radius,bands,tier);
            if(tier>initial && grassSites.Count==FlatGrassSites.MaxLocalSites)
            {
                tier=initial;
                CollectGrass(centre,radius,bands,tier);
            }
            warmStep=0;
            grassCentre=centre;
            grassRadius=radius;
            cachedRank=tier;
            cachedBands=bands;
            grassSeason.Clear();
            ClearGrassRoadMask(1/streetMetres);
        }

        void RebuildGrass(PlanetLocation centre,float pixels,bool changedState)
        {
            warmStep=0;
            var rect = camera.pixelRect;
            float metre = GrassMetre(pixels);
            float pixelsPerMetre = pixels * metre;
            bool simple = pixelsPerMetre < 15f;
            grassCastsShadows = !simple;
            if(street!=null && simple && pixelsPerMetre>=8 && pixels>lastPixels)WarmGrassShape(false);
            GrassLayers(pixels,rect,out int bands,out float admitted,out float ramp,out float tier);
            double diagonal = rect.size.magnitude / pixels;
            double viewRadius = tileAngle*(2.65*metre + .55*diagonal);
            var footprint = nav.MinimapProjection();
            for (int y=-1;y<=1;y+=2)
                for (int x=-1;x<=1;x+=2)
                {
                    var uv = footprint.Sample(new Vector2(x,y));
                    var edge = PlanetCoordinateSystem.FromMapUV(uv.x,uv.y);
                    viewRadius = Math.Max(viewRadius,Distance(centre,edge)+tileAngle*2.65*metre);
                }
            // A chart seam can put the nominal corner on another sheet. Cap the query by
            // the projected diagonal as well as by the geographic layer's candidate budget.
            double maxRadius = tileAngle * FlatGrassSites.LocalRadiusInTiles(bands,tier);
            viewRadius = Math.Min(viewRadius,tileAngle * (1.12*diagonal + 2.65*metre));
            if (changedState || grassSurvey?.StreetBanks!=StreetBanks || bands != cachedBands || tier > cachedRank || tier*1.6f < cachedRank ||
                Distance(centre,grassCentre)+Math.Min(viewRadius,maxRadius*.9) >= grassRadius || viewRadius < grassRadius*.50)
            {
                grassCentre = centre;
                grassRadius = Math.Min(maxRadius,viewRadius*1.22 + tileAngle*metre);
                cachedRank = tier;
                cachedBands = bands;
                // The wheel can cross one rank per frame. Survey a few future
                // ranks together only when their cap still spans the whole view.
                // Admission and draw order below stay on the current rank.
                if(street!=null && pixels>lastPixels && bands==FlatGrassSites.BandsPerTile && tier>=.125f && tier<1)
                {
                    float next=Mathf.Min(1,tier+Mathf.Min(.125f,tier*.25f));
                    double cells=grassRadius/tileAngle*bands;
                    if(Math.PI*cells*cells*next<FlatGrassSites.MaxLocalSites &&
                        grassRadius<tileAngle*FlatGrassSites.LocalRadiusInTiles(bands,next))cachedRank=next;
                }
                CollectGrass(centre,grassRadius,bands,cachedRank);
                if(cachedRank>tier && grassSites.Count==FlatGrassSites.MaxLocalSites)
                {
                    // A full list may have lost roots at its far edge.
                    cachedRank=tier;
                    CollectGrass(centre,grassRadius,bands,tier);
                }
                grassSeason.Clear();
                ClearGrassRoadMask(metre);
            }
            else if(GrassSurveyChanged(metre) && !SameGrassSurvey(pixels))
                ClearGrassRoadMask(metre);

            using var placement=placeGrassSites.Auto();
            grassCount = 0;
            foreach (var group in grassGroups)
                if (group != null)
                {
                    group.Count = 0;
                    foreach (var batch in group.Batches) batch.Count = 0;
                }
            // Include the longest projected sedge shadow at the largest instance scale.
            float margin = 3 + 2.56f*pixelsPerMetre;
            float clumpMargin=3+4.4f*pixelsPerMetre;
            // Cache terrain/road admission in a padded geographic window. The
            // selected roots still reproject onto the active terrain triangles
            // each tick, including when the drag crosses a tessellation boundary.
            int lod=nav.TerrainTris;
            float motion=.04f*Mathf.Min(rect.width,rect.height);
            bool reuse=movingGrass && !changedState && pixels==grassWindowPixels &&
                lod==grassWindowLod && rect==grassWindowRect &&
                Quaternion.Angle(camera.transform.rotation,grassWindowRotation)<.05f &&
                Distance(centre,grassWindowCentre)*pixels/tileAngle<=motion;
            if(!reuse)
            {
                grassWindow.Clear();
                grassWindowPixels=pixels;
                grassWindowLod=lod;
                grassWindowRect=rect;
                grassWindowRotation=camera.transform.rotation;
                grassWindowCentre=centre;
                Vector2 window=default;
                bool filter=grassSites.Count>=192 &&
                    nav.TryTownBounds(camera,rect,clumpMargin+motion*1.5f,out window);
#if UNITY_EDITOR
                if(unfilteredWindow)filter=false;
#endif
                bool checkRoads=grassRoads!=null && !grassRoads.Empty;
                for(int candidate=0;candidate<grassSites.Count;candidate++)
                {
                    var root=grassSites[candidate];
                    if(root.Bands==bands && root.LodRank>tier)continue;
                    if(checkRoads && grassRoadMask[candidate]==1)continue;
                    var location=new PlanetLocation(root.Longitude,root.Latitude);
                    if(filter && !nav.InTownBounds(Basis(grassBasisCache,candidate,location).Up,window))continue;
                    if(FlatPhysicalTrees.Cultivated(world,location.Longitude,location.Latitude))continue;
                    if(checkRoads)
                    {
                        if(grassRoadMask[candidate]==0)grassRoadMask[candidate]=GrassOnRoad(root,location,metre);
                        if(grassRoadMask[candidate]==1)continue;
                    }
                    grassWindow.Add(candidate);
                }
                // Roots arrive in latitude order. Spread a saturated moving
                // budget across the whole view using a stable geographic rank.
                if(movingGrass && grassWindow.Count>MovingGrassTufts)
                {
                    foreach(int i in grassWindow)
                    {
                        int rank=(int)(FMath.Hash((uint)(grassSites[i].Variation*16777216))&15);
                        (movingBands[rank]??=new List<int>()).Add(i);
                    }
                    grassWindow.Clear();
                    foreach(var band in movingBands)
                    {
                        if(band==null)continue;
                        grassWindow.AddRange(band);
                        band.Clear();
                    }
                }
            }
            int limit=movingGrass ? MovingGrassTufts : MaxGrassTufts;
            for(int cursor=0;cursor<grassWindow.Count && grassCount<limit;cursor++)
            {
                int i=grassWindow[cursor];
                var site=grassSites[i];
                float weight = grassWeight;
                if (site.Bands == bands)
                    weight *= Mathf.SmoothStep(0,1,Mathf.InverseLerp(site.LodRank-ramp,site.LodRank+ramp,admitted));
                if (weight < .01f) continue;
                var loc = new PlanetLocation(site.Longitude,site.Latitude);
                bool clump=grassRoads!=null && !grassRoads.Empty && grassRoadMask[i]==3;
                float reach=clump ? 3+4.4f*pixelsPerMetre : margin;
                if(!ProjectRoot(grassBasisCache,i,loc,camera,rect,reach,out var at,out var frame))continue;
                // Broad leaves resolve several zoom steps before individual
                // blades. Keep the original admission rank and fade from zero.
                if(clump)weight=Mathf.Max(weight,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.01f,.26f,weight)));
                bool marsh = site.Sedge;
                int variant = Math.Min(2,(int)(site.Variation*3));
                int key = (clump ? 12 : 0)+(simple ? 6 : 0)+(marsh ? 3 : 0)+variant;
                var group = GrassGroup(key);
                int block = group.Count / BatchSize, index = group.Count % BatchSize;
                if (block == group.Batches.Count) group.Batches.Add(new Batch());
                var batch = group.Batches[block];
                float yaw = Mathf.Repeat(site.Variation*7.17f+site.LodRank,1)*2*Mathf.PI;
                float size = clump ? Mathf.Repeat(site.Variation*31.7f+site.LodRank,1) : site.Variation;
                float scale = tileAngle*metre*Mathf.Lerp(.86f,1.09f,size);
                batch.Matrices[index] = Matrix4x4.TRS(at,frame*Quaternion.Euler(0,yaw*Mathf.Rad2Deg,0),Vector3.one*scale);
                if (!grassSeason.TryGetValue(site.Tile,out var season))
                {
                    int soil=site.Tile;
                    // On the land sliver of a mixed coastal cell the centre's
                    // seasonal samples may describe open water. Use its landward
                    // neighbour for the growing season, keeping the local wind.
                    if(site.Bank && FlatTerrainAnalysis.AreaWater(world.Water[soil]))
                        for(int n=0;n<4;n++)
                        {
                            int adj=world.Neighbor(site.Tile,n);
                            if(adj>=0 && !FlatTerrainAnalysis.AreaWater(world.Water[adj]) &&
                                world.Facts.Vegetation[adj] is not (VegetationCover.Bare or VegetationCover.Ice))
                            {soil=adj;break;}
                        }
                    FlatEcology.SampleSurfaceSeason(world,soil,world.Day,out float growth,out _,out float snow,out float wetness);
                    grassSeason[site.Tile] = season = new Vector3(growth,snow,wetness);
                }
                var flow = GrassWind(site.Tile,yaw);
                batch.Life[index] = new Vector4(season.x,season.y,season.z,site.Variation);
                batch.Geo[index] = new Vector4((float)site.Longitude,(float)site.Latitude,yaw,weight);
                batch.Flow[index] = new Vector4(flow.x,flow.y,i,0);
                batch.Count++; group.Count++; grassCount++;
            }
            foreach (var group in grassGroups)
                if (group != null) foreach (var batch in group.Batches)
                    if (batch.Count > 0)
                    {
                        batch.Properties.SetVectorArray(GrassLifeId,batch.Life);
                        batch.Properties.SetVectorArray(GrassGeoId,batch.Geo);
                        batch.Properties.SetVectorArray(GrassFlowId,batch.Flow);
                    }
        }

        static Vector2 RotateWind(Vector2 eastNorth,float yaw)
        {
            float s=Mathf.Sin(yaw), c=Mathf.Cos(yaw);
            return new Vector2(c*eastNorth.x-s*eastNorth.y,s*eastNorth.x+c*eastNorth.y);
        }

        Vector2 GrassWind(int tile,float yaw)
        {
#if UNITY_EDITOR
            if (validationGrassWind.HasValue) return RotateWind(validationGrassWind.Value,yaw);
#endif
            return LocalWind(tile,yaw);
        }

        void RefreshGrassWind()
        {
            foreach (var group in grassGroups)
                if (group != null) foreach (var batch in group.Batches)
                {
                    if (batch.Count == 0) continue;
                    for (int i=0;i<batch.Count;i++)
                    {
                        var site = grassSites[(int)batch.Flow[i].z];
                        var flow = GrassWind(site.Tile,batch.Geo[i].z);
                        batch.Flow[i].x = flow.x; batch.Flow[i].y = flow.y;
                    }
                    batch.Properties.SetVectorArray(GrassFlowId,batch.Flow);
                }
        }

        void SetGrassClock(float clock)
        {
#if UNITY_EDITOR
            clock = validationGrassClock ?? clock;
#endif
            grassMaterial.SetFloat(GrassClockId,clock);
            grassShadow.SetFloat(GrassClockId,clock);
        }

        void RecordGrass(Material drawMaterial)
        {
            if (grassWeight <= 0 || grassCount == 0) return;
#if UNITY_EDITOR
            if (hideGrass) return;
#endif
            if(drawMaterial==grassShadow && !grassCastsShadows)return;
            for(int i=0;i<grassGroups.Length;i++)
            {
                var group=grassGroups[i];
                if (group != null) foreach (var batch in group.Batches)
                    if (batch.Count > 0) forest.DrawMeshInstanced(group.Mesh,0,drawMaterial,0,batch.Matrices,batch.Count,batch.Properties);
            }
        }

        void DisposeGrass()
        {
            foreach (var group in grassGroups) if (group != null) Release(group.Mesh);
            Release(grassShadow);
            Release(grassMaterial);
        }
    }
}
