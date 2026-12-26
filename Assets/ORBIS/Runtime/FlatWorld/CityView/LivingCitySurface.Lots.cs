using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        const int BlockSize = 128;
        readonly Dictionary<Vector2Int,List<CityBuilding>> blocks = new Dictionary<Vector2Int,List<CityBuilding>>();
        Dictionary<(TownBuildingKind,string,int,bool,bool),Mesh> sharedModels => activeArt.Shared;

        const int HouseVariants = CityStreetHouses.DesignCount, HousesPerLevel = 3*HouseVariants;
        Mesh[] houses => activeArt.Houses;
        Mesh[] villageHouses {get=>activeArt.Rural; set=>activeArt.Rural=value;}
        CityStreetHouses.Region region;
        const float DetailExitPpm=2.25f;
        bool finest, primeDetail, drewLots;
        int modelFrame = -1;
        readonly HashSet<Mesh> warmedFacades=new();
        (CityBuilding building,int variant,Mesh coarse) nextFacade;
        static readonly Unity.Profiling.ProfilerMarker primeFacade=new("ORBIS.Street.PrepareFacade");
#if UNITY_EDITOR
        static readonly Unity.Profiling.ProfilerMarker districtSkyline=new("ORBIS.District.Skyline");
        static readonly Unity.Profiling.ProfilerMarker districtHomes=new("ORBIS.District.Homes");
        static readonly Unity.Profiling.ProfilerMarker districtFacilities=new("ORBIS.District.Facilities");
#endif

        // One extra build per camera frame across all visible districts.
        // A required build also consumes that allowance.
        void BuiltModel()
        {
            (districtOwner ?? this).modelFrame = Time.frameCount;
            primeDetail = false;
        }

        static Vector3 P(CityPoint p, float y = 0) => new Vector3((float)p.X, y, (float)p.Y);
        static int Block(float n) => Mathf.FloorToInt(n/BlockSize);
        static Quaternion Alignment(CityPoint axis) => Quaternion.LookRotation(P(axis.Perp), Vector3.up);

        void IndexLots()
        {
            BindSkylineCache();
            AdoptEntranceBlocks();
            SelectArt();
            region = CityStreetHouses.RegionOf(family);
            foreach (var lot in plan.Layout.Lots)
            foreach (var b in lot.Buildings)
            {
                var k = new Vector2Int(Block((float)b.Centre.X),Block((float)b.Centre.Y));
                if (!blocks.TryGetValue(k,out var list)) blocks.Add(k,list=new List<CityBuilding>());
                list.Add(b);
                IndexSkyline(b);
                if(IsSiteWork(b))workOrders.Add(b);
            }
            IndexWorks();
        }

        // While the first paving job runs, prepare one visible base mesh.
        // Never tick a worker, attach a batch or wait for a mesh here. The
        // first visible frame still builds any missing model synchronously.
        IEnumerator<CityBuilding> entranceLots;
        readonly HashSet<(CityBuildingKind kind,int variant)> entranceTypes=new();
        bool entranceDone;
        static readonly Unity.Profiling.ProfilerMarker prepareEntrance=new("ORBIS.Street.EntranceModel");

        IEnumerable<CityBuilding> EntranceBlocks()
        {
            // The first view is often ready in only a few frames. Scan
            // out from the camera instead of using those frames on the
            // empty corners of the expanded search rectangle.
            var at=frame.Centre;
            float r=frame.Radius+160;
            int cx=Block(at.x),cz=Block(at.z);
            int minX=Block(at.x-r),maxX=Block(at.x+r),minZ=Block(at.z-r),maxZ=Block(at.z+r);
            int last=Math.Max(Math.Max(cx-minX,maxX-cx),Math.Max(cz-minZ,maxZ-cz));
            for(int d=0;d<=last;d++)
            for(int iz=Math.Max(minZ,cz-d);iz<=Math.Min(maxZ,cz+d);iz++)
            for(int ix=Math.Max(minX,cx-d);ix<=Math.Min(maxX,cx+d);ix++)
            {
                if(Math.Abs(iz-cz)!=d && Math.Abs(ix-cx)!=d)continue;
                if(blocks.TryGetValue(new Vector2Int(ix,iz),out var lots))
                    foreach(var b in lots)yield return b;
            }
        }

        void PrepareEntrance(CityMapLayer maps)
        {
            if(entranceDone || drewLots || districtOwner!=null || modelFrame==Time.frameCount ||
               frame.PixelsPerMetre<2.15f || frame.PixelsPerMetre>2.65f)return;
            using var cost=prepareEntrance.Auto();
            if(plan.City.Walls.Count!=0 && maps.SiegeOf(site.Key)==null && PrepareEntranceWall())return;
            entranceLots??=EntranceBlocks().GetEnumerator();
            for(int i=0;i<96;i++)
            {
                if(!entranceLots.MoveNext()){FinishEntrance();entranceDone=true;return;}
                var b=entranceLots.Current;
                if(IsSkyline(b) || b.Construction>0 || b.Facility?.Construction>0)continue;
                float h=SkylineHeight(b);
                if(!frame.Visible(P(b.Centre,.10f+.5f*h),((float)b.Width+(float)b.Depth+h)*.6f))continue;
                int v=CityStreetHouses.Variant(b.Centre);
                if(b.VillageWork==CountryTrade.None && StreetHouse(b))
                {
                    HouseMesh(b,v,false);
                    if(modelFrame==Time.frameCount)return;
                }
                else if(entranceTypes.Add((b.Kind,CityAmenities.Is(b.Kind)?CityAmenities.Variant(b):v)))
                {
                    BuiltModel();
                    Model(b,v,false);
                    return;
                }
            }
        }

        void FinishEntrance()
        {
            entranceLots?.Dispose();
            entranceLots=null;
            entranceTypes.Clear();
            entranceDone=false;
        }

        Mesh LotModel(CityBuilding b,Vector3 pos,float h,int variant)
        {
            if(!IsSiteWork(b) && plan.Era>=4 && CastOffscreenSkyline(b,pos,h,variant))return null;
            return Model(b,variant);
        }

        // Houses, walls, neighbouring blocks and public transport get
        // first choice of the frame's one spare model upload. At 2.65 px/m
        // shops and civic buildings switch to their detailed models too.
        void PrepareFacade()
        {
            if(nextFacade.coarse && primeDetail && modelFrame!=Time.frameCount)
            {
                using var section=primeFacade.Auto();
                BuiltModel();
                Model(nextFacade.building,nextFacade.variant,true);
                warmedFacades.Add(nextFacade.coarse);
            }
            nextFacade=default;
        }

        // Implemented by the play probe only. No calls in the player.
        enum LotPhase { Begin,Ready,Request,Resolved,Placed,Done,End }
        partial void TraceFirstLot(LotPhase phase,CityBuilding building);

        void DrawLots()
        {
            bool entering=!drewLots;
            if(entering)TraceFirstLot(LotPhase.Begin,null);
            if(entering)FinishEntrance();
            BeginRecoveryLots();
            DrawRoadWorks();
            lotsInFront.Clear();
            scaffoldHits.Clear();
            ForegroundRoofs=0;
            if (OpenRoom!=null && (frame.PixelsPerMetre<7 ||
                !frame.Visible(P(OpenRoom.Centre),(float)(OpenRoom.Width+OpenRoom.Depth)))) CloseRoom();
            // Use the same variant and envelope on both sides of the switch. Hysteresis
            // keeps roof detail from blinking when the wheel spring comes to rest.
            finest = frame.PixelsPerMetre > (finest ? DetailExitPpm : 2.65f);
            var owner = districtOwner ?? this;
            // The opacity ramp is time based. Waiting for 100% can leave a
            // fast camera no spare frames to prepare the bends behind the
            // houses. Use idle slots after the first street pass instead.
            // Neighbouring sheets still wait for the focus to finish fading.
            primeDetail = drewLots && !finest && frame.PixelsPerMetre >= 2.15f &&
                (districtOwner == null || owner.fade >= .999f) && owner.modelFrame != Time.frameCount;
            drewLots = true;
            float r = SkylineRadius();
            if(entering)TraceFirstLot(LotPhase.Ready,null);
            var at = frame.Centre;
            bool approaching=districtOwner!=null && districtOwner.nextDistrictStretch>1 &&
                lastWideningFrame==Time.frameCount && skylineRise>0;
            for (int iz=Block(at.z-r); iz<=Block(at.z+r); ++iz)
            for (int ix=Block(at.x-r); ix<=Block(at.x+r); ++ix)
            {
                if (!blocks.TryGetValue(new Vector2Int(ix,iz), out var lots)) continue;
                foreach (var b in lots)
                {
                    float width = (float)b.Width, depth = (float)b.Depth;
                    var pos = P(b.Centre, .10f);
                    float h = SkylineHeight(b);
                    var centre=pos+Vector3.up*(.5f*h);
                    float radius=(width+depth+h)*.6f;
                    if (!frame.Visible(centre,radius))
                    {
                        if(approaching)ConsiderDistrictTower(b,centre,radius);
                        continue;
                    }
                    if (DrawRecoveryLot(b,pos)) { HousesDrawn++; continue; }
                    if (b==OpenRoom || b==closingRoom)
                    {
                        DrawRoom(b,pos);
                        HousesDrawn++;
                        continue;
                    }
                    int variant = CityStreetHouses.Variant(b.Centre);
                    Mesh mesh;
                    if(entering)TraceFirstLot(LotPhase.Request,b);
#if UNITY_EDITOR
                    if(districtOwner!=null)
                    {
                        var group=IsSkyline(b)?districtSkyline:StreetHouse(b)?districtHomes:districtFacilities;
                        using(group.Auto()) mesh=LotModel(b,pos,h,variant);
                    }
                    else
#endif
                        mesh=LotModel(b,pos,h,variant);
                    if(entering)TraceFirstLot(LotPhase.Resolved,b);
                    if (!mesh) continue;
                    if(entering)TraceEntrance(site.Key,"used",mesh,0);
                    var bounds = mesh.bounds;
                    // The local model origin need not be the lot centre (notably animal pens and kilns).
                    float x = width / Mathf.Max(.001f,bounds.size.x);
                    float z = depth / Mathf.Max(.001f,bounds.size.z);
                    float y = b.Facility != null || b.Construction > 0 || IsSkyline(b) || CityAmenities.Is(b.Kind) ? 1 : Mathf.Min(x,z);
                    bool house = StreetHouse(b);
                    if (house) y = Mathf.Clamp(y,.90f,1.13f);
                    var scale = new Vector3(x,y,z);
                    var rotation = Alignment(b.Axis);
                    if (OpenRoom!=null && MasksFloor(pos,bounds.size.y*y,width,depth,b.Axis) ||
                        MasksTrackedWagon(pos,bounds.size.y*y,width,depth,b.Axis))
                    {
                        LowerForeground(b,pos,rotation);
                        continue;
                    }
                    var foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                    // Mirror only the asymmetric guild shutters / loft stair.
                    // Both LODs share the lot key and one mesh per type. Keep
                    // picking extents positive and the door facing the street.
                    var drawScale=scale;
                    if((variant is 0 or 1 or 3) && (b.Kind==CityBuildingKind.Workshop && TownArchitecture.IsBrickLoft(mesh,!finest)
                        || b.Kind==CityBuildingKind.Hall && TownArchitecture.IsGuildHall(mesh,!finest)))
                        drawScale.x=-drawScale.x;
                    var anchor = pos - rotation * Vector3.Scale(foot,drawScale);
                    if (b.Kind==CityBuildingKind.Palace && !IsSiteWork(b))
                    {
                        var court=TownArchitecture.PalaceCourtMesh(family);
                        if(entering)TraceEntrance(site.Key,"used",court,0);
                        var box=court.bounds;
                        var garden=new Vector3(width/box.size.x,1,depth/box.size.z);
                        garden.y=Mathf.Clamp(Mathf.Min(garden.x,garden.z)*.82f,1.6f,2.85f);
                        var basePoint=new Vector3(box.center.x,box.min.y,box.center.z);
                        PlaceStructure(court,pos-rotation*Vector3.Scale(basePoint,garden),rotation,garden);
                        // Reserve the gatehouse and two banner courts, keeping the
                        // main building on the raised rear portion of the lot.
                        scale.x*=.815f;
                        scale.z*=.595f;
                        scale.y=Mathf.Clamp(Mathf.Min(scale.x,scale.z),1.65f,3.35f);
                        drawScale=scale;
                        anchor=pos+rotation*(new Vector3(0,0,depth*.157f)-Vector3.Scale(foot,scale));
                    }
                    PlaceStructure(mesh,anchor,rotation,drawScale);
                    if(finest && frame.PixelsPerMetre>=6f)DrawLotDetails(b,mesh,anchor,rotation,drawScale);
                    if(entering)TraceFirstLot(LotPhase.Placed,b);
                    if(!CityAmenities.Is(b.Kind) && !IsSiteWork(b) && Town?.IsNight==true && plan.Era>=4) DrawNightFrontage(b,pos,rotation,width,depth,bounds.size.y*scale.y);
                    if(!CityAmenities.Is(b.Kind) && !IsSiteWork(b) && (frame.PixelsPerMetre>=6f || house && finest))
                        DrawShopfront(b,pos,rotation,width,depth,bounds.size.y*scale.y,mesh,anchor,drawScale);
                    if (primeDetail && house) HouseMesh(b,variant,true);
                    else if(primeDetail && districtOwner==null && plan.Era>=4 && frame.PixelsPerMetre>=2.25f &&
                        !nextFacade.coarse && !IsSkyline(b) && !warmedFacades.Contains(mesh) &&
                        (b.Construction>0 || b.Facility!=null || b.VillageWork!=CountryTrade.None ||
                         b.Kind is not (CityBuildingKind.Highrise or CityBuildingKind.Midrise or CityBuildingKind.Slab
                             or CityBuildingKind.Factory or CityBuildingKind.Rowhouse or CityBuildingKind.Villa)))
                        nextFacade=(b,variant,mesh);
                    if (frame.PixelsPerMetre >= 1.5f)
                    {
                        if(b.Construction>0 || b.Facility?.Construction>0)
                            scaffoldHits.Add((b,mesh,Matrix4x4.TRS(anchor,rotation,drawScale).inverse));
                        else if(plan.Era>=5 && b.Kind==CityBuildingKind.Granary &&
                            b.Facility==null && b.VillageWork==CountryTrade.None)
                            DepotHits(b,anchor,rotation,scale);
                        else lotsInFront.Add(new LotHit(b,pos,rotation,Vector3.Scale(bounds.size,scale)));
                        if(entering)TraceFirstLot(LotPhase.Done,b);
                    }
                    HousesDrawn++;
                }
            }
            if(entering)TraceFirstLot(LotPhase.End,null);
        }

        Mesh Shared(TownBuildingKind kind,bool detail,int variant=0)
        {
            // A working granary becomes a delivery depot, never a parking
            // garage. Courts and gate towers retain their local architecture.
            bool modern=(plan.Era>=5 && kind is TownBuildingKind.Market or TownBuildingKind.Granary) ||
                (plan.Era>=4 && kind==TownBuildingKind.Workshop);
            if (modern)
                variant=kind==TownBuildingKind.Workshop ? 1 : kind==TownBuildingKind.Granary ? 2 : variant%4;
            var key=(kind,family,variant,modern,detail);
            if (!sharedModels.TryGetValue(key,out var mesh) || !mesh)
                sharedModels[key]=mesh=modern ? TownArchitecture.ModernMesh(kind,!detail,variant) :
                    TownArchitecture.StreetMesh(family,kind,variant,!detail);
            return mesh;
        }

        bool StreetHouse(CityBuilding b)=>StreetHouse(b,plan.Era);
        static bool StreetHouse(CityBuilding b,int era) => (era>=1 || b.RuralEra>=1) && b.Facility==null && b.Construction==0 &&
            !CityLandmarkPlanner.AdaptedShop(b) && !CityLandmarkSpec.Fits(b,era) &&
            (b.Kind == CityBuildingKind.House || b.Kind == CityBuildingKind.Rowhouse || b.Kind == CityBuildingKind.Villa);

        Mesh Model(CityBuilding b,int v)=>Model(b,v,finest);
        Mesh Model(CityBuilding b,int v,bool detail)
        {
            if(IsSiteWork(b))return WorkModel(b,detail);
            if(CityAmenities.Is(b.Kind))
            {
                int style=CityAmenityArt.Style(plan.Era);
                int version=CityAmenities.Variant(b);
                var code=(b.Kind,style,version,detail);
                if(!activeArt.Amenities.TryGetValue(code,out var item) || !item)
                {
                    activeArt.Amenities[code]=item=CityAmenityArt.Build(b,version,style,detail);
                    BuiltModel();
                }
                return item;
            }
            if(b.VillageWork!=CountryTrade.None)
                return TownArchitecture.RuralWork(b.VillageWork,b.Kind==CityBuildingKind.Store,
                    Math.Max(plan.Era,b.RuralEra),family,detail);
            if (StreetHouse(b)) return HouseMesh(b,v,detail);
            if (IsSkyline(b)) return CitySkylineModel(b,v);
            if (b.Facility != null) return CityModernModels.Facility(b.Kind,b.Facility.Tier,b.Facility.Construction,
                family,detail,b.Kind==CityBuildingKind.House?ResidentialStyle.Interior(RoomKey(b),1):0);
            switch (b.Kind)
            {
                case CityBuildingKind.House: return TownArchitecture.Homestead(family,ResidentialStyle.Interior(RoomKey(b),1),!detail);
                case CityBuildingKind.Hall: return Shared(TownBuildingKind.Hall,detail);
                case CityBuildingKind.Palace: return TownArchitecture.PalaceResidence(family,!detail);
                case CityBuildingKind.Market: return Shared(TownBuildingKind.Market,detail,plan.Era>=5?v:0);
                case CityBuildingKind.Workshop: return Shared(TownBuildingKind.Workshop,detail);
                case CityBuildingKind.Watchtower: return Shared(TownBuildingKind.Watchtower,detail);
                case CityBuildingKind.Granary: return Shared(TownBuildingKind.Granary,detail);
                case CityBuildingKind.Hut:
                    int hut=CityModernModels.HutDesign(v%3,RoomKey(b));
                    return TownArchitecture.CampWallStyle(family)
                        ? TownArchitecture.CampLodge(family,hut,!detail) : CityModernModels.Hut(family,hut);
                case CityBuildingKind.Longhouse: return CityModernModels.Longhouse(family,RoomKey(b),detail);
                case CityBuildingKind.Kiln: return CityModernModels.Kiln(detail);
                case CityBuildingKind.Store: return CityModernModels.Store(detail);
                case CityBuildingKind.Hearth: return CityModernModels.Hearth(detail);
                case CityBuildingKind.Pen: return CityModernModels.Pen(detail);
                case CityBuildingKind.Totem: return CityModernModels.Totem(detail);
                case CityBuildingKind.Warehouse:
                case CityBuildingKind.Factory:
                    return CityModernModels.Get(b.Kind,(float)b.Width,(float)b.Depth,b.Storeys,
                        CityStreetHouses.Design(v,RoomKey(b)),family,detail);
                default: return CityModernModels.Get(b.Kind,(float)b.Width,(float)b.Depth,b.Storeys,v,family,detail);
            }
        }

        static int HouseSlot(CityBuildingKind kind,int variant,bool detail,bool historic)
        {
            int style=kind==CityBuildingKind.House ? 0 : kind==CityBuildingKind.Rowhouse ? 1 : 2;
            return style*HouseVariants+variant+(detail?HousesPerLevel:0)+(historic?2*HousesPerLevel:0);
        }

        int HouseEra(CityBuilding b)
        {
            if(b.Kind==CityBuildingKind.House && b.RuralEra>0 && b.RuralEra!=plan.Era)return b.RuralEra;
            return plan.Era>=4 && plan.City.IsHistoric(b.Centre) ? 3 : plan.Era;
        }

        Mesh HouseMesh(CityBuilding b,int variant,bool detail)
        {
            variant=CityStreetHouses.Design(variant,RoomKey(b));
            var kind=b.Kind;
            int age=HouseEra(b);
            bool protectedBlock=age!=plan.Era;
            if ((uint)variant >= HouseVariants) return null;
            // Distinct generations can share a street. Keep these models
            // separate by rural era and variant inside the current style.
            if(b.RuralEra>0 && b.RuralEra!=plan.Era && kind==CityBuildingKind.House)
            {
                villageHouses??=new Mesh[5*HouseVariants*2];
                int slot=((b.RuralEra-1)*2+(detail?1:0))*HouseVariants+variant;
                if(!villageHouses[slot])
                {
                    villageHouses[slot]=CityStreetHouses.Build(family,b.RuralEra,kind,variant,detail);
                    BuiltModel();
                }
                return villageHouses[slot];
            }
            // The regional wall style covers many distinct roofs, doors
            // and window grammars. Share only the exact architectural bank.
            var cache = districtOwner?.activeArt?.Matches(family,plan.Era)==true
                ? districtOwner.houses : houses;
            int key=HouseSlot(kind,variant,detail,protectedBlock);
            if (!cache[key])
            {
                cache[key] = CityStreetHouses.Build(family,age,kind,variant,detail);
                BuiltModel();
            }
            return cache[key];
        }
    }
}
