using System;
using UnityEngine;

namespace Orbis.Flat
{
    internal sealed partial class LivingCitySurface
    {
        // Full roofs are the default. A direct visit (court, scripted tour)
        // can expose a single house without enabling automatic cuts.
        internal int InteriorMode { get; private set; } = 1;
        internal int InteriorFloor => OpenRoom==null ? 0 : roomLevel;
        internal int InteriorFloors => OpenRoom==null ? 0 : FloorCount(OpenRoom);
        internal string InteriorCaption => OpenRoom==null ? (InteriorMode==1 ? "完整屋顶" : "选取一栋建筑") : interiorCaption;
        internal string InteriorActivity => OpenRoom==null ? "" :
            stagedInterior && interiorShift.Producing && interiorUse!=CityInteriorUse.Residence &&
            !InteriorWorking ? "等待工作人员到岗" : interiorStatus;
        internal string InteriorProcess => OpenRoom==null ? "" : interiorProcess;
        internal float InteriorReveal => roomReveal;
        internal CityInteriorUse InteriorUse => interiorUse;
        internal CityInteriorShift InteriorShift => interiorShift;
        internal int InteriorLights {get; private set;}
        internal int InteriorMovingParts {get; private set;}
        internal int InteriorMinute {get; private set;}
        internal int InteriorVertices => roomMesh ? roomMesh.vertexCount : 0;

        int roomLevel=1;
        CityBuilding closingRoom, autoCandidate, dismissedRoom;
        bool automaticRoom, stagedInterior;
        float candidateTime, roomReveal, currentRise;
        const float AutoEnter=42f, AutoLeave=31f;
        readonly float[] upperScale=new float[4];
        readonly Mesh[] upperWalls=new Mesh[4];
        Mesh lowerStorey, inspectionLanding;
        Matrix4x4 bay;
        TownArchitecture.AcademyStyle interiorStyle;
        uint interiorKey;
        static int FloorCount(CityBuilding b) => b.Kind==CityBuildingKind.Palace || IsSiteWork(b) ? 1 : Math.Max(1,b.Storeys);
        static bool IsSiteWork(CityBuilding b) => b.Construction>0 || b.Facility?.Construction>0;

        internal bool SetInteriorMode(int mode)
        {
            if ((uint)mode>2) return false;
            InteriorMode=mode;
            automaticRoom=false;
            autoCandidate=dismissedRoom=null;
            candidateTime=0;
            if (mode==1) CloseRoom();
            else if (mode==2 && OpenRoom==null && RoomAt(frame.Viewport.center,out var hit)) ToggleRoom(hit);
            return true;
        }

        internal bool SelectInteriorFloor(int oneBased)
        {
            if (OpenRoom==null || oneBased<1 || oneBased>InteriorFloors) return false;
            if (oneBased==roomLevel) return true;
            ClearIndoorStaff();
            RoomResident=null;
            roomLevel=oneBased;
            BuildInteriorBay(OpenRoom);
            return true;
        }

        void DetectCloseup(float dt)
        {
            if (InteriorMode!=0 || districtOwner!=null) return;
            if (frame.PixelsPerMetre<AutoLeave)
            {
                if (automaticRoom) CloseRoom();
                autoCandidate=dismissedRoom=null;
                candidateTime=0;
                return;
            }
            if (OpenRoom!=null && !automaticRoom || frame.PixelsPerMetre<AutoEnter) return;
            RoomAt(frame.Viewport.center,out var hit);
            if (autoCandidate!=hit) { autoCandidate=hit; candidateTime=0; }
            if (dismissedRoom!=hit) dismissedRoom=null;
            candidateTime+=dt;
            if (hit==OpenRoom || hit!=null && hit==dismissedRoom || candidateTime<.27f) return;
            if (hit==null) CloseRoom();
            else { ToggleRoom(hit); automaticRoom=true; }
        }

        void AdvanceInteriors(float dt)
        {
            InteriorLights=InteriorMovingParts=ShopAwnings=HangingLaundry=KitchenPlumes=0;
            stagedInterior=false;
            InteriorEffects=InteriorFinishedPacks=InteriorInputPacks=staffVisible=0;
            InteriorPose=LabourCycle.None;
            for(int i=0;i<staffCount;i++)staff[i].Present=false;
            if (districtOwner!=null) return;
            // Camera transitions are allowed while the game calendar is paused.
            float t=Mathf.Min(.10f,dt>0?dt:Time.unscaledDeltaTime);
            DetectCloseup(t);
            if (OpenRoom==null && closingRoom==null) return;
            roomReveal=Mathf.MoveTowards(roomReveal,OpenRoom!=null?1:0,t*3.7f);
            if (closingRoom!=null && (roomReveal<=0 || frame.PixelsPerMetre<7))
            {
                roomReveal=0;
                closingRoom=null;
                ClearRoomArt();
                return;
            }
            if (OpenRoom!=null)
            {
                int level=Math.Min(roomLevel,InteriorFloors);
                if (level!=roomLevel || ProgramOf(OpenRoom,level)!=interiorUse || roomEra!=BuildingEra(OpenRoom))
                {
                    roomLevel=level;
                    BuildInteriorBay(OpenRoom);
                }
                // The station runs after DrawRail, before casting riders.
                if(!InConcourse)AdvanceShift();
            }
            // At most the two storeys below the selected one remain in the
            // section. This keeps high floors on screen at street-camera zoom.
            float targetRise=2.96f*Mathf.Min(2,roomLevel-1);
            currentRise=Mathf.MoveTowards(currentRise,targetRise,t*14.3f);
            var f=Quaternion.Inverse(roomRotation)*frame.Forward;
            for(int i=0;i<4;i++)
            {
                float facing=i switch { 0=>f.z, 1=>-f.x, 2=>-f.z, _=>f.x };
                // Keep side choice stable as a cardinal camera drifts past zero.
                float near=facing>.025f ? 1 : facing<-.025f ? 0 :
                    Mathf.Abs(facing)<.001f ? (i<2?1:0) : upperScale[i]<.5f ? 1:0;
                upperScale[i]=Mathf.MoveTowards(upperScale[i],1-roomReveal*near,t*5f);
            }
        }

        void BeginRoofReturn()
        {
            if (roomReveal>0 && frame.PixelsPerMetre>=7 && attached) closingRoom=OpenRoom;
            else
            {
                roomReveal=0;
                closingRoom=null;
                ClearRoomArt();
            }
        }

        void ReleaseInteriors()
        {
            ClearRoomArt();
            ReleaseInteriorProps();
            for(int i=0;i<foldedRoofs.Length;i++)DropInteriorMesh(ref foldedRoofs[i]);
            ClearBusinesses();
            closingRoom=autoCandidate=dismissedRoom=null;
            automaticRoom=false;
            roomLevel=1;
            roomReveal=candidateTime=currentRise=0;
            InteriorLights=InteriorMovingParts=0;
        }

        void DropInteriorMesh(ref Mesh mesh)
        {
            if (mesh) { groups.Remove(mesh); ReleaseModel(mesh); }
            mesh=null;
        }

        CityInteriorAisles aisles;
        void ClearInteriorBay()
        {
            if(aisles!=null)
            {
                aisles.Dispose();
                aisles=null;
                for(int i=0;i<staffCount;i++)staff[i].Trip=null;
            }
            // Every inspected room, including the address-specific audience
            // hall, belongs to this bay. Portrait backdrops are separate.
            DropInteriorMesh(ref roomMesh);
            DropInteriorMesh(ref lowerStorey);
            DropInteriorMesh(ref inspectionLanding);
            DropInteriorMesh(ref foundation);
            DropInteriorMesh(ref forecourt);
            for(int i=0;i<upperWalls.Length;i++)DropInteriorMesh(ref upperWalls[i]);
        }

        void BeginInterior(CityBuilding b,TownArchitecture.AcademyStyle style,float width,float depth)
        {
            interiorStyle=style;
            lotSize=new Vector3(width,3.2f,depth);
            currentRise=InteriorDoor=0;
            System.Array.Clear(roomLit,0,roomLit.Length);
            for(int i=0;i<upperScale.Length;i++)upperScale[i]=1f;
            BuildInteriorBay(b);
        }

        ResidentialPlan homePlan;

        void BuildInteriorBay(CityBuilding b)
        {
            ClearInteriorBay();
            homePlan=default;
            interiorKey=RoomKey(b);
            roomEra=BuildingEra(b);
            roomSides=0;doorX=0;roomDeck=default;openYard=null;
            BeginShift(b);
            stiltBin=RaisedStore(b);
            roundBin=interiorUse==CityInteriorUse.Granary && (b.VillageWork==CountryTrade.Grain || stiltBin) &&
                b.Kind==CityBuildingKind.Store;
            if(roundBin){BuildGrainBin(b);return;}
            if(BuildYard(b))return;
            if (b.Kind==CityBuildingKind.Palace) return;
            // A large ward or station contains a walkable human-scale bay,
            // rather than giant beds and doors stretched to the entire lot.
            bool venue=interiorUse is CityInteriorUse.Concert or CityInteriorUse.Athletics or CityInteriorUse.Observation;
            bool surveyed=FitSection(b);
            if(!surveyed)RoomScale=new Vector3(Mathf.Min(venue?1:1.34f,lotSize.x/10),1,Mathf.Min(venue?1:1.32f,lotSize.z/8));
            millSeconds=0;
            waterMill=interiorUse==CityInteriorUse.Mill && plan.City.Field.WaterDistanceAt(b.Centre)<128f;
            var art=new CityInteriorArt(interiorUse,roomEra,interiorStyle,interiorKey,roomLevel,FloorCount(b),waterMill,
                roomSides,doorX,b.Kind==CityBuildingKind.Longhouse,roomDeck,family);
            homePlan=art.Plan;
            roomMesh=art.Furnish(RoomScale.x,RoomScale.z);
            int sections=art.ServiceSide!=0 || roomSides!=0?4:3;
            for(int i=0;i<sections;i++)upperWalls[i]=art.UpperWall(i);
            if (FloorCount(b)>1)lowerStorey=art.Understorey();
            if(roomSides>0 && roomDeck.Sides==0)FitRoundEnvelope();
            // Trains, moving trolleys, stretcher teams etc. already have
            // scheduled paths. Only route changes between fixed stations.
            if(navigation!=null && interiorUse is CityInteriorUse.Residence or CityInteriorUse.Forge or
                CityInteriorUse.Carpentry or CityInteriorUse.Mill or CityInteriorUse.StoneYard or CityInteriorUse.Weave)
                aisles=art.Survey(navigation.Engine,RoomScale);
            if (!surveyed && (lotSize.x>RoomScale.x*10+.25f || lotSize.z>RoomScale.z*8+.25f))
                inspectionLanding=art.Landing(lotSize.x,lotSize.z,RoomScale.x*10,RoomScale.z*8);
        }

        // On a thatched pavilion the eave can end at the wall centreline.
        // Posts, jambs and rails still have thickness. Bound all four arcs
        // in the exterior's local frame, including the off-centre floor of
        // odd polygons. Retain the aspect ratio and the authored anchor.
        void FitRoundEnvelope()
        {
            var box=roomMesh.bounds;
            foreach(var wall in upperWalls)if(wall)box.Encapsulate(wall.bounds);
            if(lowerStorey)box.Encapsulate(lowerStorey.bounds);
            var lo=Vector3.Scale(box.min,RoomScale);
            var hi=Vector3.Scale(box.max,RoomScale);
            var half=lotSize*.5f;
            float fit=1;
            void Limit(float distance,float space)
            {
                if(distance>space && space>.001f)fit=Mathf.Min(fit,space/distance);
            }
            Limit(hi.x,half.x-floorOffset.x);
            Limit(-lo.x,half.x+floorOffset.x);
            Limit(hi.z,half.z-floorOffset.z);
            Limit(-lo.z,half.z+floorOffset.z);
            if(fit<1)RoomScale=new Vector3(RoomScale.x*fit,RoomScale.y,RoomScale.z*fit);
        }

        void DrawSinkingRoof(CityBuilding b,Vector3 pos)
        {
            bool retained=openYard is CityBuildingKind.Hearth or CityBuildingKind.Pen;
            if (roomReveal>=1 && !retained) return;
            int variant=CityStreetHouses.Variant(b.Centre);
            var exterior=Model(b,variant);
            if (!exterior) return;
            var box=exterior.bounds;
            float x=(float)b.Width/Mathf.Max(.001f,box.size.x), z=(float)b.Depth/Mathf.Max(.001f,box.size.z);
            float y=b.Facility!=null || b.Construction>0 ? 1 : Mathf.Min(x,z);
            if (IsSkyline(b) || CityAmenities.Is(b.Kind)) y=1;
            else if (StreetHouse(b)) y=Mathf.Clamp(y,.90f,1.13f);
            var rot=Alignment(b.Axis);
            if (b.Kind==CityBuildingKind.Palace && b.Construction==0)
            {
                x*=.815f; z*=.595f;
                y=Mathf.Clamp(Mathf.Min(x,z),1.65f,3.35f);
                pos+=rot*Vector3.forward*((float)b.Depth*.157f);
            }
            // Collapse toward the existing foundation. The final few
            // centimetres slide below the finish floor, avoiding z-fighting.
            if(!retained)y*=1-Mathf.SmoothStep(0,1,roomReveal);
            if (y<.003f) return;
            if((variant is 0 or 1 or 3) && (b.Kind==CityBuildingKind.Workshop && TownArchitecture.IsBrickLoft(exterior,!finest)
                || b.Kind==CityBuildingKind.Hall && TownArchitecture.IsGuildHall(exterior,!finest)))x=-x;
            var scale=new Vector3(x,y,z);
            var anchor=pos-rot*Vector3.Scale(new Vector3(box.center.x,box.min.y,box.center.z),scale);
            Enqueue(exterior,Matrix4x4.TRS(anchor,rot,scale));
        }

        void DrawInteriorBay(CityBuilding b,Vector3 pos)
        {
            if (!roomMesh) return;
            if (inspectionLanding) Enqueue(inspectionLanding,Matrix4x4.TRS(pos,roomRotation,Vector3.one));
            if(foundation || forecourt)
            {
                var lot=Matrix4x4.TRS(pos,roomRotation,Vector3.one);
                if(forecourt)Enqueue(forecourt,lot*forecourtFit);
                if(foundation)Enqueue(foundation,lot*foundationFit);
            }
            var foot=pos+roomRotation*floorOffset;
            if (lowerStorey && currentRise>.005f)
            {
                for(int i=0;i<2 && currentRise>i*2.96f+.005f;i++)
                {
                    float remaining=currentRise-i*2.96f;
                    var scale=RoomScale; scale.y=Mathf.Min(1,remaining/2.96f);
                    Enqueue(lowerStorey,Matrix4x4.TRS(foot+Vector3.up*(i*2.96f-.176f),roomRotation,scale));
                }
            }
            chamberOrigin=roundBin?pos+roomRotation*binOrigin:foot+Vector3.up*currentRise;
            bay=Matrix4x4.TRS(chamberOrigin,roomRotation,RoomScale);
            Enqueue(roomMesh,bay);
            for (int i=0;i<4;i++)
            {
                if (upperScale[i]<.006f) continue;
                float y=Mathf.SmoothStep(0,1,upperScale[i]);
                if(y<.004f) continue;
                if(roundBin || roomSides!=0)
                {
                    Enqueue(upperWalls[i],bay*Matrix4x4.TRS(Vector3.up*(roundBin?GrainBin.Dado:CityInteriorArt.RoundSill),
                        Quaternion.identity,new Vector3(1,y,1)));
                    continue;
                }
                var rot=Quaternion.Euler(0,-90*i,0);
                var centre=new Vector3(0,.865f,0)+rot*Vector3.back*(i%2==0?3.89f:4.885f);
                Enqueue(upperWalls[i==3 && !upperWalls[3]?1:i],bay*Matrix4x4.TRS(centre,rot,new Vector3(1,y,1)));
            }
            lotSize.y=roundBin?binHeight+binOrigin.y:currentRise+floorOffset.y+2.98f;
            lotsInFront.Add(new LotHit(b,pos,roomRotation,lotSize));
            // Workpiece placement needs this frame's workers and hand poses.
            // The final pass in DrawInside runs after the street census.
            stagedInterior=b==OpenRoom && roomReveal>.08f;
        }
    }
}
