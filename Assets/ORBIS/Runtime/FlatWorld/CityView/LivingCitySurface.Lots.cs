using System;
using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        const int BlockSize = 128;
        readonly Dictionary<Vector2Int,List<CityBuilding>> blocks = new Dictionary<Vector2Int,List<CityBuilding>>();
        readonly Dictionary<(TownBuildingKind,string,int,bool,bool),Mesh> sharedModels = new();

        // House, rowhouse and villa each have six variants at two detail levels.
        const int HouseVariants = 6, HousesPerLevel = 3*HouseVariants;
        readonly Mesh[] houses = new Mesh[4*HousesPerLevel];
        Mesh[] villageHouses;
        CityStreetHouses.Region region;
        bool finest, primeDetail, drewLots;
        int modelFrame = -1;
#if UNITY_EDITOR
        static readonly Unity.Profiling.ProfilerMarker districtSkyline=new("ORBIS.District.Skyline");
        static readonly Unity.Profiling.ProfilerMarker districtHomes=new("ORBIS.District.Homes");
        static readonly Unity.Profiling.ProfilerMarker districtFacilities=new("ORBIS.District.Facilities");
#endif

        // One extra build per camera frame across all visible districts. A required
        // build also consumes that allowance, so cold entry does no speculative work.
        void BuiltModel()
        {
            (districtOwner ?? this).modelFrame = Time.frameCount;
            primeDetail = false;
        }

        void ReleaseModel(Mesh mesh)
        {
            if (!mesh) return;
            districtOwner?.groups.Remove(mesh);
            UnityEngine.Object.Destroy(mesh);
        }

        void ReleaseHouses()
        {
            drewLots = false;
            foreach (var mesh in houses) ReleaseModel(mesh);
            Array.Clear(houses,0,houses.Length);
            if(villageHouses!=null)
            {
                foreach(var mesh in villageHouses)ReleaseModel(mesh);
                villageHouses=null;
            }
        }

        static Vector3 P(CityPoint p, float y = 0) => new Vector3((float)p.X, y, (float)p.Y);
        static int Block(float n) => Mathf.FloorToInt(n/BlockSize);
        static Quaternion Alignment(CityPoint axis) => Quaternion.LookRotation(P(axis.Perp), Vector3.up);

        void IndexLots()
        {
            region = CityStreetHouses.RegionOf(family);
            foreach (var lot in plan.Layout.Lots)
            foreach (var b in lot.Buildings)
            {
                var k = new Vector2Int(Block((float)b.Centre.X),Block((float)b.Centre.Y));
                if (!blocks.TryGetValue(k,out var list)) blocks.Add(k,list=new List<CityBuilding>());
                list.Add(b);
                IndexSkyline(b);
                if(b.Construction>0 || b.Facility?.Construction>0) workOrders.Add(b);
            }
        }

        Mesh LotModel(CityBuilding b,Vector3 pos,float h,int variant)
        {
            if(plan.Era>=4 && CastOffscreenSkyline(b,pos,h,variant))return null;
            return Model(b,variant);
        }

        void DrawLots()
        {
            BeginRecoveryLots();
            lotsInFront.Clear();
            scaffoldHits.Clear();
            ForegroundRoofs=0;
            if (OpenRoom!=null && (frame.PixelsPerMetre<7 ||
                !frame.Visible(P(OpenRoom.Centre),(float)(OpenRoom.Width+OpenRoom.Depth)))) CloseRoom();
            // Use the same variant and envelope on both sides of the switch. Hysteresis
            // keeps roof detail from blinking when the wheel spring comes to rest.
            finest = frame.PixelsPerMetre > (finest ? 2.25f : 2.65f);
            var owner = districtOwner ?? this;
            // The opacity ramp is time based. Waiting for 100% can leave a
            // fast camera no spare frames to prepare the bends behind the
            // houses. Use idle slots after the first street pass instead.
            // Neighbouring sheets still wait for the focus to finish fading.
            primeDetail = drewLots && !finest && frame.PixelsPerMetre >= 2.15f &&
                (districtOwner == null || owner.fade >= .999f) && owner.modelFrame != Time.frameCount;
            drewLots = true;
            float r = SkylineRadius();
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
#if UNITY_EDITOR
                    if(districtOwner!=null)
                    {
                        var group=IsSkyline(b)?districtSkyline:StreetHouse(b)?districtHomes:districtFacilities;
                        using(group.Auto()) mesh=LotModel(b,pos,h,variant);
                    }
                    else
#endif
                        mesh=LotModel(b,pos,h,variant);
                    if (!mesh) continue;
                    var bounds = mesh.bounds;
                    // The local model origin need not be the lot centre (notably animal pens and kilns).
                    float x = width / Mathf.Max(.001f,bounds.size.x);
                    float z = depth / Mathf.Max(.001f,bounds.size.z);
                    float y = b.Facility != null || b.Construction > 0 || IsSkyline(b) ? 1 : Mathf.Min(x,z);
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
                    if (b.Kind==CityBuildingKind.Palace && b.Construction==0)
                    {
                        var court=TownArchitecture.PalaceCourtMesh(family);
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
                    if(Town?.IsNight==true && plan.Era>=4) DrawNightFrontage(b,pos,rotation,width,depth,bounds.size.y*scale.y);
                    if(frame.PixelsPerMetre>=6f || house && finest)
                        DrawShopfront(b,pos,rotation,width,depth,bounds.size.y*scale.y,mesh,anchor,drawScale);
                    if (primeDetail && house) HouseMesh(b,variant,true);
                    if (frame.PixelsPerMetre >= 1.5f)
                    {
                        if(b.Construction>0 || b.Facility?.Construction>0)
                            scaffoldHits.Add((b,mesh,Matrix4x4.TRS(anchor,rotation,drawScale).inverse));
                        else if(plan.Era>=5 && b.Kind==CityBuildingKind.Granary &&
                            b.Facility==null && b.VillageWork==CountryTrade.None)
                            DepotHits(b,anchor,rotation,scale);
                        else lotsInFront.Add(new LotHit(b,pos,rotation,Vector3.Scale(bounds.size,scale)));
                    }
                    HousesDrawn++;
                }
            }
        }

        Mesh Shared(TownBuildingKind kind, int variant = 0)
        {
            // A working granary becomes a delivery depot, never a parking
            // garage. Courts and gate towers retain their local architecture.
            bool modern=(plan.Era>=5 && kind is TownBuildingKind.Market or TownBuildingKind.Granary) ||
                (plan.Era>=4 && kind==TownBuildingKind.Workshop);
            if (modern)
                variant=kind==TownBuildingKind.Workshop ? 1 : kind==TownBuildingKind.Granary ? 2 : variant%4;
            var key=(kind,family,variant,modern,finest);
            if (!sharedModels.TryGetValue(key,out var mesh) || !mesh)
                sharedModels[key]=mesh=modern ? TownArchitecture.ModernMesh(kind,!finest,variant) :
                    TownArchitecture.StreetMesh(family,kind,variant,!finest);
            return mesh;
        }

        bool StreetHouse(CityBuilding b) => (plan.Era >= 1 || b.RuralEra>=1) && b.Facility == null && b.Construction == 0 &&
            !CityLandmarkPlanner.AdaptedShop(b) && !IsSkyline(b) &&
            (b.Kind == CityBuildingKind.House || b.Kind == CityBuildingKind.Rowhouse || b.Kind == CityBuildingKind.Villa);

        Mesh Model(CityBuilding b, int v)
        {
            if (b.Construction > 0) return CityModernModels.Facility(b.Kind, 1, b.Construction, family,finest);
            if(b.VillageWork!=CountryTrade.None)
                return TownArchitecture.RuralWork(b.VillageWork,b.Kind==CityBuildingKind.Store,
                    Math.Max(plan.Era,b.RuralEra),family,finest);
            if (StreetHouse(b)) return HouseMesh(b,v,finest);
            if (IsSkyline(b)) return CitySkylineModel(b,v);
            if (b.Facility != null) return CityModernModels.Facility(b.Kind,b.Facility.Tier,b.Facility.Construction,family,finest);
            switch (b.Kind)
            {
                case CityBuildingKind.House: return Shared(TownBuildingKind.Cottage, v%3);
                case CityBuildingKind.Hall: return Shared(TownBuildingKind.Hall);
                case CityBuildingKind.Palace: return TownArchitecture.PalaceResidence(family,!finest);
                case CityBuildingKind.Market: return Shared(TownBuildingKind.Market,plan.Era>=5?v:0);
                case CityBuildingKind.Workshop: return Shared(TownBuildingKind.Workshop);
                case CityBuildingKind.Watchtower: return Shared(TownBuildingKind.Watchtower);
                case CityBuildingKind.Granary: return Shared(TownBuildingKind.Granary);
                case CityBuildingKind.Hut: return TownArchitecture.CampWallStyle(family)
                    ? Shared(TownBuildingKind.Cottage,v%3) : CityModernModels.Hut(family,v%3);
                case CityBuildingKind.Longhouse: return CityModernModels.Longhouse(finest);
                case CityBuildingKind.Kiln: return CityModernModels.Kiln(finest);
                case CityBuildingKind.Store: return CityModernModels.Store(finest);
                case CityBuildingKind.Hearth: return CityModernModels.Hearth(finest);
                case CityBuildingKind.Pen: return CityModernModels.Pen(finest);
                case CityBuildingKind.Totem: return CityModernModels.Totem(finest);
                default: return CityModernModels.Get(b.Kind,(float)b.Width,(float)b.Depth,b.Storeys,v,family,finest);
            }
        }

        Mesh HouseMesh(CityBuilding b,int variant,bool detail)
        {
            var kind=b.Kind;
            bool protectedBlock=plan.Era>=4 && plan.City.IsHistoric(b.Centre);
            if ((uint)variant >= HouseVariants) return null;
            // Distinct generations can share a street. Keep these models
            // local to the visible village and dispose them with its lots.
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
            // Borrow only identical geometry. Re-evaluate on lookup because a
            // neighbouring plan can outlive a change of the active city.
            var cache = districtOwner != null && districtOwner.region == region && districtOwner.plan.Era == plan.Era
                ? districtOwner.houses : houses;
            int style = kind == CityBuildingKind.House ? 0 : kind == CityBuildingKind.Rowhouse ? 1 : 2;
            int key = style*HouseVariants + variant + (detail ? HousesPerLevel : 0) + (protectedBlock?2*HousesPerLevel:0);
            if (cache[key] is null)
            {
                cache[key] = CityStreetHouses.Build(family,protectedBlock?3:plan.Era,kind,variant,detail);
                BuiltModel();
            }
            return cache[key];
        }
    }
}
