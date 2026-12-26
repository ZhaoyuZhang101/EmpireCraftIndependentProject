using System;
using Orbis.Planet;
using UnityEngine;

namespace Orbis.Flat
{
    public sealed partial class FlatScrollNavigator
    {
        internal bool BattlefieldVisible { get; set; }
        internal float TownResolutionScale => (float)EmpireCraft.Core.DistrictFootprint.ResolutionScale(world);
        // Scale the height above the terrain as well as the width. Otherwise a
        // raised road ends several pixels beyond its flat street in oblique views.
        internal float TownReferenceTileAngle => TileScale * TownResolutionScale;

        // The first jump is clamped before a street has published its own
        // zoom limit. Preserve the same metres on screen even on a small Earth.
        float BaseTownLimit => 2000f / TownResolutionScale;
        // Allow the full outdoor worker view on the same metre scale. The final
        // stop is independent of the number of buildings or available coastline.
        internal float StreetClose => Mathf.Clamp(viewCamera ? viewCamera.pixelHeight/900f : 1f,.75f,2f)*69;
        float streetLimit;
        // A field file is only a metre across. Keep the street and planet
        // stops intact outside an encounter, even when both occupy one tile.
        bool fieldClose;
        internal float BattleClose=>StreetClose*2.08f;
#if UNITY_EDITOR
        // Off-screen depth comparisons can inspect the paper alone at the
        // optical scale of a street. The normal input path leaves this at zero.
        internal float PaperLimitForValidation;
        float TownPixelLimit => Mathf.Max(PaperLimitForValidation,Mathf.Max(BaseTownLimit,streetLimit));
#else
        float TownPixelLimit => Mathf.Max(BaseTownLimit,streetLimit);
#endif
        internal PlanetLocation ChartCentre => projection.Center;
        internal bool ReturningFromTown => townZoomReturning;
        internal float StreetTilt => townOblique ? TownTilt : 0f;
        internal float StreetZoomOutRatio => !atlasMode && targetZoom>zoom ? Mathf.Exp((targetZoom-zoom)*ZoomRate) : 1f;
        internal float CityMetresPerTile { get; private set; }
        internal Func<PlanetLocation,float,float> EntryMetresPerTile;
        bool entryRuler;

        void CancelEntryRuler()
        {
            if(!entryRuler)return;
            entryRuler=false;
            CityMetresPerTile=0;
        }

        // A regional wildlife or meadow symbol may be enlarged to remain
        // readable. A surveyed street always uses its own physical metre.
        internal const float RegionalMetre=(float)EmpireCraft.Core.SettlementGround.MetreInTiles;
        internal float GroundMetre => (float)EmpireCraft.Core.DistrictFootprint.TilesPerMetre(world);

        // Transition from minimum-size transport symbols to the same physical metre
        // as the houses. A full-size worker is already on this scale.
        internal float StreetScaleBlend => CityMetresPerTile <= 0 ? 0 :
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(.035f,.43f,PixelsPerTile / CityMetresPerTile));
        internal float StreetModelScale(float regional, float tileAngle, float trueScale=1)
        {
            if (CityMetresPerTile <= 0 || regional <= 0) return regional;
            float target = trueScale*tileAngle/CityMetresPerTile;
            return regional*Mathf.Pow(target/regional,StreetScaleBlend);
        }

        // Keep the ordinary zoom spring and geographic cursor anchor. Only a surveyed city
        // unlocks the final stops. Cropped/high-latitude footprints can have a smaller scale.
        internal void SetStreetScale(float tilesPerMetre,bool inBattle=false)
        {
            entryRuler=false;
            float oldLimit = TownPixelLimit;
            CityMetresPerTile = tilesPerMetre > 0 ? 1f / tilesPerMetre : 0;
            fieldClose=inBattle && CityMetresPerTile>0;
            streetLimit = Mathf.Min(3000000f, CityMetresPerTile * (fieldClose?BattleClose:StreetClose));
            if (oldLimit <= TownPixelLimit || !TownZoomAvailable || world == null || !viewCamera) return;
            targetZoom = Mathf.Max(targetZoom, MinZoom);
            if (zoom < MinZoom)
            {
                townZoomReturning = true;
                zoomVelocity = Mathf.Max(0, zoomVelocity);
            }
        }
        // Compress the long distance between town footprint and doorway in wheel space.
        // An equal movement in reverse must return to the same chart zoom. The spring
        // still animates the optical zoom continuously, including through the boundary.
        float StreetWheel(float delta)
        {
            if (CityMetresPerTile<=0 || !IsFlat || !TownZoomAvailable) return delta;
            float stop=ZoomForPixels(Mathf.Max(EntryPixels,CityMetresPerTile*1.4f));
            float start=delta*(targetZoom-zoom)<0 ? zoom : targetZoom;
            const float gain=1.48f;
            float at=start-stop;
            float end=(at<0 ? at/gain : at)+delta;
            return Mathf.Clamp(stop+(end<0 ? end*gain : end)-start,-24,24);
        }

        // The street depth pass works in the tangent plane. The float triangle picked
        // on the globe can be several screen pixels off at door scale, especially on
        // larger worlds. Reconstruct the east/north point analytically for wheel and pan.
        bool InStreetPlane => CityMetresPerTile>0 && pixels/CityMetresPerTile>.51f && townOblique;
        // Look 22 degrees west of north. At street zoom align the horizon to
        // the ground plane, otherwise the old north-up reference rolls every
        // vertical (trees, people and facades) sideways by almost 30 degrees.
        // The game camera, street buffer and inverse wheel/drag all use this basis.
        internal void TownAxes(Vector3 eastAxis,Vector3 northAxis,Vector3 vertical,float tilt,
            out Vector3 forward,out Vector3 right,out Vector3 up)
            => TownAxesAtScale(eastAxis,northAxis,vertical,tilt,CityMetresPerTile<=0 ? 0 : pixels/CityMetresPerTile,
                out forward,out right,out up);

        internal const float TownLevelPpm=4.2f;

        internal static void TownAxesAtScale(Vector3 eastAxis,Vector3 northAxis,Vector3 vertical,float tilt,
            float ppm,out Vector3 forward,out Vector3 right,out Vector3 up)
        {
            var bearing=northAxis*.92718385f-eastAxis*.3746066f;
            forward=(bearing*Mathf.Sin(tilt)-vertical*Mathf.Cos(tilt)).normalized;
            float level=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,TownLevelPpm,ppm));
            var reference=Vector3.LerpUnclamped(northAxis,bearing,level);
            right=Vector3.Cross(reference,forward).normalized;
            up=Vector3.Cross(forward,right);
        }

        Vector2 StreetPoint(Vector2 screen)
        {
            var xy=(screen-viewCamera.pixelRect.center)/pixels;
            TownAxes(Vector3.right,Vector3.forward,Vector3.up,TownTilt,out var forward,out var right,out var up);
            var p=right*xy.x+up*xy.y;
            p-=forward*(p.y/forward.y);
            return new Vector2(p.x,p.z);
        }
        const float TownTiltDegrees = 32;
        bool townView, townAvailable, townZoomReturning, townOblique;
        PlanetLocalProjection townFocusPath;
        internal long MovingShipment {get;private set;}
        internal int MovingResident {get;private set;}=-1;
        internal bool TrackingParty=>MovingShipment!=0 || MovingResident>=0;

        internal void TrackResident(int id,PlanetLocation at,float pixelsPerTile,double day)
        {
            FocusTownView(at,pixelsPerTile,day);
            if (townFocusPath!=null) MovingResident=id;
        }

        internal void MoveResident(PlanetLocation position)
        {
            if (MovingResident>=0 && townFocusPath!=null)
                townFocusDelta=townFocusPath.Log(PlanetCoordinateSystem.SurfaceNormal(position));
        }

        internal void TrackShipment(long id,PlanetLocation at,float pixelsPerTile,double day)
        {
            FocusTownView(at,pixelsPerTile,day);
            if(townFocusPath!=null)MovingShipment=id;
        }

        internal void MoveShipment(long id,PlanetLocation position)
        {
            if(id!=0 && id==MovingShipment && townFocusPath!=null)
                townFocusDelta=townFocusPath.Log(PlanetCoordinateSystem.SurfaceNormal(position));
        }
        internal void EndPartyTracking()
        {
            if(TrackingParty)CancelTownFocus();
        }
        PlanetVector townFocusDelta;
        float townFocusTime, townFocusDuration;
        float townSurfaceRadius;
        Vector4 townSurfaceRelief;
        Vector3 sampleNormal,sampleEast;
        float sampleSpin,sampleMorph,sampleFoldWeight,sampleParchment;
        int sampleTerrainRevision,samplePublishedRevision;
        internal int TownSurfaceRevision { get; private set; }
        PlanetTangentFrame sampledFrame;
        internal int TownShapeRevision { get; private set; }
        internal Quaternion TownRotation => Spin;
        Vector4 townFootprint, townGroundPlot;
        Vector4 townGroundEast;
        Texture2D townPaving;
        internal Texture2D TownPavingMask => townPaving;
        static readonly int townFootprintId = Shader.PropertyToID("_TownFootprint");
        static readonly int townBankDetailId = Shader.PropertyToID("_TownBankDetail");
        static readonly int bankMetresId = Shader.PropertyToID("_TownBankMetresPerTile");
        static readonly int townGroundPlotId = Shader.PropertyToID("_TownGroundPlot");
        static readonly int townGroundEastId = Shader.PropertyToID("_TownGroundEast");
        static readonly int townPavingId = Shader.PropertyToID("_TownPaving");
        struct TownVertexSample
        {
            public int Revision;
            public Vector4 Position;
        }
        TownVertexSample[] townVertices;

        public bool TownViewActive => townView;
        public bool TownZoomAvailable => townAvailable || townFocusPath != null;
        public float NativeMaximumPixelsPerTile => Mathf.Max(96, EntryPixels * 4);
        internal bool ObliqueTownMap => townOblique && !atlasMode && morph >= 1;

        /// <summary>Set the default town footprint from its angular radius, or pass zero to clear it.</summary>
        public void SetTownFootprint(PlanetLocation center, float angularRadius) =>
            SetTownFootprint(center, angularRadius / 16f, angularRadius > 0 ? TownDemoView.GroundLayout(false) : Vector4.zero);

        internal void SetTownFootprint(PlanetLocation center, float radiansPerMetre, Vector4 layout, Texture2D paving = null)
        {
            Vector4 next = Vector4.zero, eastBasis = Vector4.zero;
            if (radiansPerMetre > 0 && FMath.Finite(radiansPerMetre))
            {
                var frame = PlanetCoordinateSystem.LocalFrame(center, default, 1);
                Vector3 radial = V(frame.Up);
                next = new Vector4(radial.x, radial.y, radial.z, 1f / radiansPerMetre);
                eastBasis = new Vector4((float)frame.East.X, 0, (float)frame.East.Z, paving ? 1 : 0);
            }
            if (next.Equals(townFootprint) && layout.Equals(townGroundPlot) && eastBasis.Equals(townGroundEast) && paving == townPaving) return;
            townFootprint = next;
            townGroundPlot = layout;
            townGroundEast = eastBasis;
            townPaving = paving;
            if (surface) BindTownGround(surface);
            if (terrain && terrain.sharedMaterial && terrain.sharedMaterial != surface)
                BindTownGround(terrain.sharedMaterial);
        }

        void BindTownGround(Material material)
        {
            var groundScale = townFootprint;
            // Outside a street plan the empty footprint still has a metre scale.
            // Otherwise each pixel of a regional reed symbol grows as large as a worker.
            if (groundScale.w == 0 && pixels > 96 && world != null)
                groundScale.w = (float)(world.Width / (2 * Math.PI * GroundMetre));
            // SyncMaterials copies the regional map's values first. Rebind
            // local-only artwork just like the plot and its metre scale.
            material.SetFloat(townBankDetailId,1f);
            material.SetFloat(bankMetresId,1/GroundMetre);
            material.SetVector(townFootprintId, groundScale);
            material.SetVector(townGroundPlotId, townGroundPlot);
            material.SetVector(townGroundEastId, townGroundEast);
            material.SetTexture(townPavingId, townPaving);
        }

        public void SetTownZoomAvailable(bool available)
        {
            if (townAvailable == available) return;
            if (!available) SetStreetScale(0);
            townAvailable = available;
            if (available) townZoomReturning = false;
            else ReturnToNativeRange();
        }

        void ReturnToNativeRange()
        {
            if (TownZoomAvailable || world == null || !viewCamera || atlasMode) return;
            float limit = MinZoom;
            townZoomReturning = zoom < limit;
            targetZoom = Mathf.Max(targetZoom, limit);
            if (townZoomReturning && zoomVelocity < 0) zoomVelocity = 0;
        }

        public void BeginTownView(PlanetLocation loc, float pixelsPerTile, double day)
        {
            if (world == null || !viewCamera) return;
            if (atlasMode) SetStrategicSurface(false);
            detailFromAtlas = atlasAligning = atlasEnterPending = atlasExitPending = false;
            CancelEntryRuler();
            townView = true;
            townAvailable = true;
            townZoomReturning = false;
            townFocusPath = null;
            MovingShipment=0;
            MovingResident=-1;
            zoomAnchor = false;
            hasCenterHeight = false;
            projection = new PlanetLocalProjection(loc);
            lockDay = day;
            locked = true;
            spin = TargetSpin(day);
            Frame();
            orbitRotation = Quaternion.LookRotation(-normal, north);
            zoom = targetZoom = TownZoom(pixelsPerTile);
            zoomVelocity = 0;
            // Between a raw jump and the first town tick, keep the same
            // physical scale and pitch as the destination. This never
            // unlocks another zoom stop or overwrites a visit's own scale.
            if(CityMetresPerTile<=0 && EntryMetresPerTile!=null && FMath.Finite(pixelsPerTile))
            {
                CityMetresPerTile=EntryMetresPerTile(loc,Mathf.Min(pixelsPerTile,TownPixelLimit));
                entryRuler=CityMetresPerTile>0;
            }
            Tick(0, day);
            SyncMaterials();
        }

        public void FocusTownView(PlanetLocation loc, float pixelsPerTile, double day)
        {
            if (world == null || !viewCamera) return;
            if (atlasMode)
            {
                var center = atlas.CenterTile;
                var start = PlanetCoordinateSystem.FromMapUV(center.x / world.Width, center.y / world.Height);
                BeginTownView(start, Mathf.Max(EntryPixels, atlas.PixelsPerTile), day);
            }
            townView = townAvailable = true;
            townZoomReturning = false;
            if (!locked) Capture(viewCamera.pixelRect.center, day);
            zoomAnchor = false;
            MovingShipment=0;
            MovingResident=-1;
            townFocusPath = new PlanetLocalProjection(projection.Center);
            townFocusDelta = townFocusPath.Log(PlanetCoordinateSystem.SurfaceNormal(loc));
            double arc = Math.Sqrt(PlanetVector.Dot(townFocusDelta, townFocusDelta));
            townFocusTime = 0;
            townFocusDuration = Mathf.Clamp(.28f + (float)arc * 1.3f, .28f, .8f);
            targetZoom = TownZoom(pixelsPerTile);
            zoomVelocity = 0;
        }

        public void EndTownView()
        {
            CancelEntryRuler();
            SetTownFootprint(default, 0);
            if (!townView && !TownZoomAvailable) return;
            townView = false;
            townAvailable = false;
            townFocusPath = null;
            MovingShipment=0;
            MovingResident=-1;
            ReturnToNativeRange();
        }

        void CancelTownFocus()
        {
            CancelEntryRuler();
            if (townFocusPath == null) return;
            townFocusPath = null;
            MovingShipment=0;
            MovingResident=-1;
            ReturnToNativeRange();
        }

        float TownZoom(float requestedPixels)
        {
            float requested = FMath.Finite(requestedPixels) ? requestedPixels : 600;
            return Mathf.Clamp(ZoomForPixels(Mathf.Clamp(requested, .01f, TownPixelLimit)), MinZoom, MaxZoom);
        }

        void AdvanceTownFocus(float dt)
        {
            if (dt <= 0) return;
            townFocusTime = Mathf.Min(townFocusDuration, townFocusTime + dt);
            float t = Mathf.SmoothStep(0, 1, townFocusTime / townFocusDuration);
            var next = townFocusPath.Exp(townFocusDelta.X * t, townFocusDelta.Y * t);
            var offset = projection.Log(next);
            Quaternion previous = Quaternion.LookRotation(-normal, north);
            projection.Move(offset.X, offset.Y);
            Frame();
            if (!IsFlat) orbitRotation = Quaternion.LookRotation(-normal, north) * Quaternion.Inverse(previous) * orbitRotation;
            if (townFocusTime >= townFocusDuration && !TrackingParty) CancelTownFocus();
        }

        // The fold starts in the native overhead pose. Only the additional local zoom
        // changes the viewing angle, so crossing into and out of the fold is continuous.
        float TownTilt
        {
            get
            {
                float start = Mathf.Max(128, NativeMaximumPixelsPerTile);
                float full = Mathf.Max(start + 1, Mathf.Min(BaseTownLimit, Mathf.Max(320, start * 2)));
                float street = CityMetresPerTile <= 0 ? 0 :
                    Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,4.2f,pixels / CityMetresPerTile));
                float ordinary=Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,full,pixels));
                float urban=CityMetresPerTile>0 ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(
                    Mathf.Max(EntryPixels,CityMetresPerTile*1.2f),Mathf.Max(EntryPixels*2,CityMetresPerTile*7.5f),pixels)) : 0;
                float field=fieldClose?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.63f,1.82f,
                    pixels/Mathf.Max(1,CityMetresPerTile*StreetClose))):0;
                return (TownTiltDegrees + 13f * street + 11f * field) * Mathf.Deg2Rad * Mathf.Max(ordinary,urban);
            }
        }

        bool PlaceTownCamera()
        {
            float angle = TownTilt;
            if (angle <= .00001f) return false;
            var relief = ReliefParameters;
            Vector3 ground = FlatGlobeGeometry.ReliefPosition(Vector2.zero, SampleTargetCenterHeight(), relief);
            Vector3 aim = normal * (1 + ground.z) + east * ground.x + north * ground.y;
            TownAxes(east,north,normal,angle,out var forward,out _,out var up);
            viewCamera.transform.SetPositionAndRotation(aim - forward * EndGap, Quaternion.LookRotation(forward, up));
            return true;
        }

        void IncludeTownCameraFootprint(ref float size, ref float reliefTilt)
        {
            float angle = TownTilt;
            size /= Mathf.Cos(angle);
            reliefTilt += Mathf.Tan(angle);
        }

        bool TryTownDrag(Vector2 delta, out Vector2 movement)
        {
            movement = default;
            Vector2 center = viewCamera.pixelRect.center;
            if (InStreetPlane)
            {
                movement=StreetPoint(center-delta);
                return true;
            }
            if (!TryProjectionPoint(center, out var start) || !TryProjectionPoint(center - delta, out var end)) return false;
            movement = end - start;
            return true;
        }

        Rect TownPickBounds(Vector2 projected, Vector4 relief, Ray ray, float minMetres, float maxMetres)
        {
            // A tilted ray meets each possible terrain height at a different point on the
            // chart. Bound the inverse relief transform at both ends before testing cells.
            Vector2 direction = new Vector2(Vector3.Dot(ray.direction, east), Vector3.Dot(ray.direction, north))
                / Vector3.Dot(ray.direction, normal);
            float lo = minMetres * FlatGlobeGeometry.HeightScale * relief.w;
            float hi = maxMetres * FlatGlobeGeometry.HeightScale * relief.w;
            Rect a = FlatGlobeGeometry.ReliefBounds(projected + direction * lo, relief, minMetres, maxMetres);
            Rect b = FlatGlobeGeometry.ReliefBounds(projected + direction * hi, relief, minMetres, maxMetres);
            return Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin),
                Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
        }

        // Inverse window for a large group of trees. The rendered terrain
        // triangle lies within a slab normal to the local chart. Intersect the
        // padded viewport rays with its near and far faces, including the fold.
        internal bool TryTownBounds(Camera viewer,Rect viewport,float margin,out Vector2 half)
        {
            half=default;
            if(viewer!=viewCamera || !viewer || morph<.7f || atlasMode || townSurfaceRadius<=0)return false;
            if(viewport!=viewer.pixelRect || viewport.width<=0 || viewport.height<=0)return false;
            // The fold mixes orthographic and perspective matrices. Intersect
            // the actual clip planes, without assuming a pinhole projection.
            var vp=viewer.projectionMatrix*viewer.worldToCameraMatrix;
            var w=vp.GetRow(3);
            float edgeX=1+2*margin/viewport.width,edgeY=1+2*margin/viewport.height;
            float radius=townSurfaceRadius;
            float low=HeightBands.MinimumBed*FlatGlobeGeometry.HeightScale;
            float high=HeightBands.MaximumBed*FlatGlobeGeometry.HeightScale;
            // A flat chart uses only the bilinear height field under its
            // lattice. During the fold the coarser spherical field can also
            // contribute, so retain the global bounds until the fold ends.
            bool local=false;
            for(int pass=0;pass<2;pass++)
            {
                if(!local && morph>=1 && FlatGlobeGeometry.TryLocalHeightRange(world,projection.Center,
                    radius+2e-5,poles,out var metres))
                {
                    low=metres.x*FlatGlobeGeometry.HeightScale;
                    high=metres.y*FlatGlobeGeometry.HeightScale;
                    local=true;
                }
                half=default;
                float angle=radius*(1-morph)+2*morph*Mathf.Atan(radius*.5f);
                float cosine=Mathf.Cos(angle);
                float globeMin=cosine*(1+(cosine<0 ? high : low));
                var relief=townSurfaceRelief;
                float near=Mathf.Lerp(1+high,1+high*relief.w,morph)+1e-5f;
                float far=Mathf.Lerp(globeMin,1+low*relief.w,morph)-1e-5f;
                float sign=0;
                for(int corner=0;corner<4;corner++)
                {
                    float x=(corner&1)==0 ? -edgeX : edgeX;
                    float y=(corner&2)==0 ? -edgeY : edgeY;
                    var a=vp.GetRow(0)-w*x;
                    var b=vp.GetRow(1)-w*y;
                    float ax=Vector3.Dot(a,east),ay=Vector3.Dot(a,north),az=Vector3.Dot(a,normal);
                    float bx=Vector3.Dot(b,east),by=Vector3.Dot(b,north),bz=Vector3.Dot(b,normal);
                    float det=ax*by-ay*bx;
                    if(Mathf.Abs(det)<1e-6f || det*sign<0)return false;
                    sign=det;
                    for(int side=0;side<2;side++)
                    {
                        float height=side==0 ? near : far;
                        float u=-a.w-height*az,v=-b.w-height*bz;
                        float right=(by*u-ay*v)/det,up=(ax*v-bx*u)/det;
                        if(Vector3.Dot(w,normal*height+east*right+north*up)+w.w<=0)return false;
                        half.x=Mathf.Max(half.x,Mathf.Abs(right));
                        half.y=Mathf.Max(half.y,Mathf.Abs(up));
                    }
                }
                // Along either chart axis the spherical scale is sin(theta)/r,
                // decreasing to the last ring. The flat part has positive relief
                // perspective and an extra northward displacement.
                // The smoothed centre height can lag behind a quick pan.
                float reliefSpan=Mathf.Max(Mathf.Abs(high-relief.y),Mathf.Abs(low-relief.y))*relief.w;
                float ratio=reliefSpan/FlatGlobeGeometry.ReliefCameraHeight;
                float minimum=Mathf.Lerp((1+low)*Mathf.Sin(angle)/radius,1/(1+ratio),morph);
                if(!(minimum>.1f))return false;
                half.y+=morph*reliefSpan*Mathf.Abs(relief.z)/(1-ratio);
                float cell=townSurfaceRadius/Rings+radius*Tau/Sectors+1e-5f;
                float maximum=Mathf.Lerp(1+high,1/(1-ratio),morph);
                // Clip-W reweights each corner. Subtract the midpoint of
                // the coefficient range: the original weighted offsets to
                // the root sum to zero. The remainder is bounded by half
                // the spread times the longest edge, divided by the minimum.
                float spread=maximum*(1+ratio*morph)/(minimum*(1-ratio*morph))-1;
                half=half/minimum+Vector2.one*(cell*Mathf.Min(1,.5f*spread)+1e-5f);
                // A visible triangle can now be no farther out than the
                // rectangle's extreme corner plus one neighbouring edge.
                float next=half.magnitude+cell;
                if(next>=radius*.8f)break;
                radius=next;
            }
            return half.x>0 && half.y>0;
        }

        internal bool InTownBounds(PlanetLocation location,Vector2 half) =>
            InTownBounds(PlanetCoordinateSystem.SurfaceNormal(location),half);

        internal bool InTownBounds(PlanetVector root,Vector2 half)
        {
            // sin(theta) <= chart radius. This cheap conservative test avoids
            // the iterative chart inverse for offscreen trees during the fold.
            var frame=projection.Frame;
            return Math.Abs(PlanetVector.Dot(root,frame.East))<=half.x &&
                   Math.Abs(PlanetVector.Dot(root,frame.North))<=half.y;
        }

        void BindTownSurface(float radius, Vector4 relief)
        {
            // The sampled vertices are in world space. A changing sky does not move them,
            // but a new chart, rotation, terrain edit or asynchronously published fold field does.
            int currentTerrain=world.EffectiveTerrainRevision, published=maps.PublishedTerrainRevision;
            // Daytime can rotate an otherwise unchanged folded chart. Keep
            // the terrain sample revision, but record whether a previously
            // draped strip can follow that exact rigid rotation. Geodetic
            // axes are doubles: do not merge a sub-pixel pan with a spin.
            var frame=projection.Frame;
            static bool Same(PlanetVector a,PlanetVector b)=>a.X==b.X && a.Y==b.Y && a.Z==b.Z;
            bool sameShape=townSurfaceRadius==radius && townSurfaceRelief.Equals(relief)
                && morph==sampleMorph && foldHeightWeight==sampleFoldWeight && parchmentProjection.y==sampleParchment
                && currentTerrain==sampleTerrainRevision && published==samplePublishedRevision
                && Same(frame.Up,sampledFrame.Up) && Same(frame.East,sampledFrame.East) && Same(frame.North,sampledFrame.North);
            if(sameShape && normal.Equals(sampleNormal) && east.Equals(sampleEast) && spin==sampleSpin)return;
            if(!sameShape)
            {
                sampledFrame=frame;
                unchecked { TownShapeRevision++; }
            }
            townSurfaceRadius = radius;
            townSurfaceRelief = relief;
            sampleNormal=normal;sampleEast=east;sampleSpin=spin;sampleMorph=morph;sampleFoldWeight=foldHeightWeight;
            sampleParchment=parchmentProjection.y;
            sampleTerrainRevision=currentTerrain;samplePublishedRevision=published;
            unchecked { TownSurfaceRevision++; }
            if (TownSurfaceRevision == 0)
            {
                if (townVertices != null) Array.Clear(townVertices, 0, townVertices.Length);
                TownSurfaceRevision = 1;
            }
        }

        Vector4 TownVertex(int index, Vector2 point)
        {
            if (townVertices == null) townVertices = new TownVertexSample[fullDisc.Coordinates.Length];
            ref var vertex = ref townVertices[index];
            if (vertex.Revision != TownSurfaceRevision)
            {
                vertex.Position = ProjectedVertex(point, townSurfaceRelief);
                vertex.Revision = TownSurfaceRevision;
            }
            return vertex.Position;
        }

        /// <summary>Position on the drawn terrain triangle. Local X is east, Y is surface up and Z is north.</summary>
        public bool TryTownSurface(PlanetLocation loc, out Vector3 position, out Quaternion rotation)
            => TryTownSurface(loc,null,default,0,out position,out rotation);

        // The chord from the pole is bounded by its central angle, which
        // in turn is bounded by the distance on every intermediate chart:
        // theta=(1-morph)*r + morph*2*atan(r/2) <= r. Work on the sphere
        // to avoid a longitude seam or singular polar longitude. The exact
        // lattice clip still decides points on or near the outer ring.
        internal bool TryDrapeDisc(out PlanetVector pole,out double squaredChord)
        {
            pole=default;squaredChord=double.PositiveInfinity;
            if(world==null || !viewCamera || projection==null)return false;
            if(atlasMode || townSurfaceRadius<=0)return true;
            pole=projection.Frame.Up;
            double outer=townSurfaceRadius/projection.Radius+1e-6;
            squaredChord=outer*outer;
            return true;
        }

        // A street-map vertex only needs the surface normal for its depth bias. Residents also
        // need geographic north, which costs two more chart inversions and a rotation.
        internal bool TryDrapeCityVertex(PlanetVector direction, float lift, out Vector3 position)
        {
            if (atlasMode)
            {
                var loc = PlanetCoordinateSystem.FromWorld(direction, default, 1);
                if (!TryTownSurface(loc, out position, out var orientation)) return false;
                position += orientation * (Vector3.up * lift);
                return true;
            }
            bool cached = townSurfaceRadius > 0;
            if (!TryRenderedSurface(LocalPoint(direction), cached ? townSurfaceRelief : ReliefParameters,
                true, out position, out var axisX, out var axisY, cached)) return false;
            var up = Vector3.Cross(axisY, axisX);
            float lengthSquared = up.sqrMagnitude;
            if (lengthSquared < 1e-10f) return false;
            position += up * (lift / Mathf.Sqrt(lengthSquared));
            return true;
        }

        // In the unfolded chart x=2R(east·u)/(1+up·u), and similarly for y.
        // Differentiate along geographic north. The positive common factor
        // cancels when LookRotation normalizes the forward vector.
        internal static Vector2 ChartNorth(PlanetTangentFrame geo,PlanetTangentFrame chart)
        {
            double lean=PlanetVector.Dot(geo.North,chart.Up)/(1+PlanetVector.Dot(geo.Up,chart.Up));
            var tangent=geo.North-geo.Up*lean;
            return new Vector2((float)PlanetVector.Dot(tangent,chart.East),(float)PlanetVector.Dot(tangent,chart.North));
        }

        internal bool TryTownSurface(PlanetLocation loc,Camera visibilityCamera,Rect viewport,float margin,
            out Vector3 position,out Quaternion rotation)
        {
            var geographic=PlanetCoordinateSystem.LocalFrame(loc,default,1);
            return TryTownSurface(loc,in geographic,visibilityCamera,viewport,margin,out position,out rotation);
        }

        internal bool TryTownSurface(PlanetLocation loc,in PlanetTangentFrame geographic,
            Camera visibilityCamera,Rect viewport,float margin,out Vector3 position,out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (world == null || !viewCamera || projection == null) return false;
            if (atlasMode) return TryAtlasTownSurface(loc, geographic, out position, out rotation) &&
                (!visibilityCamera || InViewport(visibilityCamera,viewport,margin,position));

            bool cached = townSurfaceRadius > 0;
            var point = LocalPoint(geographic.Up);
            var relief = cached ? townSurfaceRelief : ReliefParameters;
            if (!TryRenderedSurface(point, relief, true, out position, out var axisX, out var axisY, cached)) return false;
            // Trees supply their full crown/shadow margin. Only visible roots need
            // the two neighbouring chart inversions that orient the crown.
            if (visibilityCamera && !InViewport(visibilityCamera,viewport,margin,position)) return false;
            // The source sphere is reflected in Z on its way into Unity world space.
            // Chart north cross east is the visible outward normal after that reflection.
            Vector3 up = Vector3.Cross(axisY, axisX);
            Vector3 forward;
            if (morph>=1 && PlanetVector.Dot(geographic.Up,projection.Frame.Up)>-.9999)
            {
                var direction=ChartNorth(geographic,projection.Frame);
                forward=axisX*direction.x+axisY*direction.y;
            }
            else
            {
                const double step = .0001;
                var plus = projection.LocalLog(geographic.Up + geographic.North * step, morph);
                var minus = projection.LocalLog(geographic.Up - geographic.North * step, morph);
                forward=axisX*(float)((plus.X-minus.X)/(2*step))+axisY*(float)((plus.Y-minus.Y)/(2*step));
            }
            if (up.sqrMagnitude < 1e-10f || forward.sqrMagnitude < 1e-10f) return false;
            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        static bool InViewport(Camera camera,Rect viewport,float margin,Vector3 position)
        {
            var s=camera.WorldToScreenPoint(position);
            return !(s.z<=0 || s.x<viewport.xMin-margin || s.x>viewport.xMax+margin ||
                     s.y<viewport.yMin-margin || s.y>viewport.yMax+margin);
        }

        bool TryAtlasTownSurface(PlanetLocation loc, PlanetTangentFrame frame, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (!atlas || !atlas.TrySurfaceWorldPosition(loc, out position)) return false;
            const double step = .0001;
            var across = PlanetCoordinateSystem.FromWorld(frame.Up + frame.East * step, default, 1);
            var along = PlanetCoordinateSystem.FromWorld(frame.Up + frame.North * step, default, 1);
            if (!atlas.TrySurfaceWorldPosition(across, out var ex) || !atlas.TrySurfaceWorldPosition(along, out var ny)) return false;
            Vector3 forward = (ny - position) / (float)step;
            Vector3 up = Vector3.Cross(forward, (ex - position) / (float)step);
            if (up.sqrMagnitude < 1e-10f || forward.sqrMagnitude < 1e-10f) return false;
            rotation = Quaternion.LookRotation(forward, up);
            // The atlas helper includes a small outward bias for its map markers.
            position += viewCamera.transform.forward * .00015f;
            return true;
        }
    }
}
